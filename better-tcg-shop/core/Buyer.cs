using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace BetterTcgShop.Core
{
    /// <summary>Alles, was sich der Lager Chef (frueher: Einkaeufer) merkt. Gehoert zum Spielstand und wird nur zusammen mit ihm gespeichert.</summary>
    public sealed class BuyerState
    {
        public const int KeepNotes = 12;
        public const double MaxLimit = 1000000;

        [JsonProperty("eingestellt")] public bool Hired;
        [JsonProperty("lohn")] public double Salary;
        [JsonProperty("bestellt")] public bool Buys = true;
        [JsonProperty("packtUm")] public bool Repacks = true;
        [JsonProperty("raeumtEin")] public bool Collects = true;
        [JsonProperty("oeffnet")] public bool Opens = true;
        [JsonProperty("schliesst")] public bool Closes = true;
        [JsonProperty("licht")] public bool Lights = true;
        /// <summary>Gilt auch, wenn der Spieler den Tag selbst beendet.</summary>
        [JsonProperty("ohneBericht")] public bool SkipsReport = true;
        [JsonProperty("rechnungen")] public bool PaysBills = true;
        [JsonProperty("preise")] public bool SetsPrices = true;
        /// <summary>Wofuer die Preise zuletzt gesetzt wurden, siehe Repricing.</summary>
        [JsonProperty("preiseStand")] public string Priced;
        /// <summary>Sicherheitsweste und Klemmbrett statt der Kleidung eines Angestellten.</summary>
        [JsonProperty("arbeitskleidung")] public bool Uniform = true;
        [JsonProperty("tageslimit")] public double Limit = 10000;
        /// <summary>Name der Liste, die er im Lager vorraetig haelt; null, wenn nur die Mindestbestaende gelten.</summary>
        [JsonProperty("liste")] public string List;
        [JsonProperty("tag")] public int Day;
        [JsonProperty("ausgegeben")] public double Spent;
        [JsonProperty("notizen")] public List<string> Notes = new List<string>();

        public double LeftOn(int day) => Math.Max(0, Limit - (day == Day ? Spent : 0));

        public void Pay(int day, double amount)
        {
            if (day != Day) { Day = day; Spent = 0; }
            Spent += amount;
        }

        public void ChangeLimit(double by) => Limit = Math.Max(0, Math.Min(MaxLimit, Limit + by));

        /// <summary>false, wenn das schon zuletzt dort stand.</summary>
        public bool Note(string text)
        {
            if (Notes.Count > 0 && Notes[0] == text) return false;
            Notes.Insert(0, text);
            if (Notes.Count > KeepNotes) Notes.RemoveRange(KeepNotes, Notes.Count - KeepNotes);
            return true;
        }
    }

    /// <summary>
    /// Einmal am Tag und wenn sich Aufschlag oder Rundung aendern. Dazwischen bleiben von Hand gesetzte Preise stehen.
    /// </summary>
    public sealed class Repricing
    {
        private string _seen;

        /// <summary>Erst faellig, wenn zweimal hintereinander dasselbe gilt: So wartet er, bis jemand mit dem Einstellen fertig ist.</summary>
        public bool Due(BuyerState state, Settings settings, int day)
        {
            string now = FormattableString.Invariant($"{day}/{settings.Markup}/{settings.Rounding}");
            bool settled = now == _seen;
            _seen = now;
            return settled && now != state.Priced;
        }

        /// <summary>Setzt die Preise. null, wenn alles schon passt.</summary>
        public string Apply(BuyerState state, IWares shop, Settings settings)
        {
            var old = Pricing.Apply(shop, settings);
            state.Priced = _seen;
            if (old.Count == 0) return null;
            int up = shop.Wares.Count(w => old.TryGetValue(w.Key, out double was) && w.SalePrice > was);
            return "hat Preise angepasst: " + up + " rauf, " + (old.Count - up) + " runter (Marktpreis " + Pricing.Label(settings) + ")";
        }
    }

    public sealed class BuyPlan
    {
        public readonly List<KeyValuePair<Product, int>> Items = new List<KeyValuePair<Product, int>>();
        public double Total;
        /// <summary>Kartons, die fehlen, aber nicht mehr ins Geld passen.</summary>
        public int Waiting;
        public int Boxes => Items.Sum(i => i.Value);
    }

    public static class Buying
    {
        /// <summary>
        /// Was gerade fehlt: Mindestbestaende zaehlen Regal und Lager zusammen und runden auf ganze Kartons auf. Eine Liste beschreibt dagegen,
        /// wie viele Kartons im Lager liegen sollen; nachbestellt wird erst, wenn dort ein ganzer Karton fehlt. Das Knappste kommt zuerst.
        /// </summary>
        public static BuyPlan Plan(IReadOnlyList<Ware> wares, Settings settings, ShoppingList list, IShop shop, double budget)
        {
            var need = new List<(Product Product, int Boxes, double Filled)>();
            var ordered = new Dictionary<string, int>();
            if (list != null)
            {
                var stored = new Dictionary<string, int>();
                foreach (var w in wares) stored[w.Key] = w.Storage;
                foreach (var e in list.Entries)
                {
                    var p = shop.Find(e.Key);
                    if (p == null || !p.Unlocked || p.UnitsPerBox <= 0 || p.WareKey == null) continue;
                    stored.TryGetValue(p.WareKey, out int have);
                    int want = e.Boxes * p.UnitsPerBox;
                    // Dieselbe Ware kann in zwei Kartongroessen auf der Liste stehen.
                    stored[p.WareKey] = Math.Max(0, have - want);
                    int n = Math.Max(0, want - have) / p.UnitsPerBox;
                    if (n == 0) continue;
                    ordered.TryGetValue(p.WareKey, out int already);
                    ordered[p.WareKey] = already + n * p.UnitsPerBox;
                    need.Add((p, n, (double)have / want));
                }
            }
            foreach (var w in Restock.Scarce(wares, settings))
            {
                var p = w.OrderKey == null ? null : shop.Find(w.OrderKey);
                if (p == null || !p.Unlocked || p.UnitsPerBox <= 0) continue;
                int min = settings.MinimumOf(w.Key);
                ordered.TryGetValue(w.Key, out int coming);
                int missing = min - w.Total - coming;
                if (missing > 0) need.Add((p, (missing + p.UnitsPerBox - 1) / p.UnitsPerBox, (double)w.Total / min));
            }

            var plan = new BuyPlan();
            foreach (var n in need.OrderBy(x => x.Filled))
            {
                int boxes = n.Boxes;
                for (; boxes > 0; boxes--)
                {
                    var items = With(plan.Items, n.Product, boxes);
                    double total = items.Sum(i => i.Key.Price * i.Value) + shop.DeliveryFee(items);
                    if (total > budget) continue;
                    plan.Items.Clear();
                    plan.Items.AddRange(items);
                    plan.Total = total;
                    break;
                }
                plan.Waiting += n.Boxes - boxes;
            }
            return plan;
        }

        private static List<KeyValuePair<Product, int>> With(List<KeyValuePair<Product, int>> items, Product p, int boxes)
        {
            var copy = items.ToList();
            int at = copy.FindIndex(i => i.Key == p);
            if (at < 0) copy.Add(new KeyValuePair<Product, int>(p, boxes));
            else copy[at] = new KeyValuePair<Product, int>(p, copy[at].Value + boxes);
            return copy;
        }
    }

    /// <summary>
    /// Merkt sich, was seit einer Weile unbewegt herumsteht. So nimmt er keine Kiste weg, die der Spieler nur kurz abgestellt hat.
    /// </summary>
    public sealed class Resting<T>
    {
        public const double Wait = 20, Still = 0.1;

        private Dictionary<T, (double X, double Y, double Z, double Since)> _seen = new Dictionary<T, (double, double, double, double)>();

        public int Count => _seen.Count;
        public void Clear() => _seen.Clear();

        /// <summary>Was in now fehlt, ist weg oder in Benutzung und faengt beim naechsten Mal von vorn an.</summary>
        public void Update(double time, IEnumerable<(T Item, double X, double Y, double Z)> now)
        {
            var next = new Dictionary<T, (double, double, double, double)>();
            foreach (var (item, x, y, z) in now)
            {
                bool same = _seen.TryGetValue(item, out var old) && Math.Abs(old.X - x) < Still && Math.Abs(old.Y - y) < Still && Math.Abs(old.Z - z) < Still;
                next[item] = same ? old : (x, y, z, time);
            }
            _seen = next;
        }

        public List<T> Ready(double time) => _seen.Where(s => time - s.Value.Since >= Wait).Select(s => s.Key).ToList();
    }

    /// <summary>Welche offenen Rechnungen das Geld hergibt.</summary>
    public static class Bills
    {
        /// <param name="due">Offene Betraege, das Wichtigste zuerst.</param>
        /// <returns>Die Stellen in due, die jetzt ganz bezahlt werden koennen. Was nicht reicht, wird uebersprungen.</returns>
        public static List<int> Affordable(IReadOnlyList<double> due, double money)
        {
            var pay = new List<int>();
            for (int i = 0; i < due.Count; i++)
            {
                if (due[i] <= 0 || due[i] > money) continue;
                money -= due[i];
                pay.Add(i);
            }
            return pay;
        }
    }

    /// <summary>Wann abends das Licht an muss. Einmal am Tag: Macht der Spieler es danach aus, bleibt es aus.</summary>
    public sealed class Dusk
    {
        /// <summary>Ab 16 Uhr wird es im Spiel dunkler, ab 18 Uhr stoeren sich die Kunden an fehlendem Licht.</summary>
        public const int Hour = 16;

        private int _litDay = -1;

        public void Reset() => _litDay = -1;

        public bool NeedsLight(int day, int hour, bool on)
        {
            if (hour < Hour) return false;
            if (on) _litDay = day;
            return _litDay != day;
        }
    }

    /// <summary>Wann der Tag nach Ladenschluss beendet werden darf.</summary>
    public sealed class Closing
    {
        /// <summary>Wer bezahlt hat und trotzdem nicht hinausfindet, haelt den Laden nur so lange auf.</summary>
        public const double Patience = 60;
        /// <summary>So lange kann der Spieler noch abbrechen.</summary>
        public const double Notice = 10;

        private double _waited, _left = Notice;

        /// <summary>Alle Kunden sind gegangen.</summary>
        public bool Empty { get; private set; }
        /// <summary>Sekunden bis zum Tagesende, null solange nichts laeuft.</summary>
        public double? Left { get; private set; }

        public void Reset() { _waited = 0; Empty = false; Stop(); }
        public void Stop() { _left = Notice; Left = null; }

        /// <param name="shopping">Jemand kauft, spielt oder steht an der Kasse.</param>
        /// <param name="leaving">Jemand hat bezahlt und ist auf dem Weg hinaus.</param>
        public void Watch(double dt, bool shopping, bool leaving)
        {
            _waited = shopping || !leaving ? 0 : _waited + dt;
            Empty = !shopping && (!leaving || _waited >= Patience);
            if (!Empty) Stop();
        }

        /// <summary>Zaehlt herunter und ist true, wenn es so weit ist. Hat der Spieler die Haende nicht frei, beginnt es von vorn.</summary>
        public bool Count(double dt, bool free)
        {
            if (!Empty || !free) { Stop(); return false; }
            _left -= dt;
            Left = Math.Max(0, _left);
            return _left <= 0;
        }
    }

    /// <summary>Ein eingelagerter Karton.</summary>
    public sealed class StoredBox
    {
        public string Ware;
        /// <summary>Lagerfach, in dem er steht.</summary>
        public object Place;
        public bool Big;
        public int Units, Max;
        public bool Partial => Units > 0 && Units < Max;
        public double Filled => (double)Units / Max;
    }

    public sealed class RepackMove
    {
        public StoredBox From, To;
        public int Units => Math.Min(From.Units, To.Max - To.Units);
    }

    public static class Repacking
    {
        /// <summary>
        /// Schuettet den leersten angebrochenen Karton einer Ware in den vollsten. Jeder Schritt leert den einen oder fuellt den anderen,
        /// am Ende bleibt je Ware hoechstens ein angebrochener. null, wenn nichts zu tun ist.
        /// </summary>
        public static RepackMove Next(IEnumerable<StoredBox> boxes)
        {
            foreach (var group in boxes.Where(b => b.Partial).GroupBy(b => b.Ware))
            {
                var open = group.OrderBy(b => b.Filled).ToList();
                if (open.Count < 2) continue;
                var from = open[0];
                double best = open[open.Count - 1].Filled;
                // Bei gleich vollen lieber im selben Fach bleiben.
                var to = open.Skip(1).Where(b => b.Filled == best).OrderBy(b => b.Place == from.Place ? 0 : 1).First();
                return new RepackMove { From = from, To = to };
            }
            return null;
        }

        /// <summary>Angebrochene Kartons, die sich noch auf andere verteilen lassen.</summary>
        public static int Open(IEnumerable<StoredBox> boxes) => boxes.Where(b => b.Partial).GroupBy(b => b.Ware).Sum(g => g.Count() - 1);
    }
}

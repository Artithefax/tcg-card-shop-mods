using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Verkaufsstatistik: beste Waren je Tag, Woche und Monat, Verlauf und Ladenhueter.</summary>
    public sealed class StatsPage : IPage
    {
        private const int Rows = 13;
        private static readonly string[] Spans = { "Tag", "Woche", "Monat" };
        private static readonly int[] Lengths = { 1, 7, 30 };
        private static readonly string[] Views = { "Meistverkauft", "Umsatz", "Gewinn", "Ladenhüter", "Kunden" };
        private const int SlowView = 3, GuestView = 4;
        private static readonly string[] Counts = { "Besucher", "Einkäufer", "An Tischen gespielt", "Ohne Kauf und Spiel" };
        private static readonly Func<Guests, double>[] CountOf = { g => g.Visited, g => g.Bought, g => g.Played, g => g.Nothing };
        private static readonly Rgba Bar = new Rgba(0x3E83AD), BarHot = new Rgba(0x6DB3DC);

        private readonly SalesLog _log; private readonly IWares _wares; private readonly Func<int> _today; private readonly Func<double, string> _money;
        private int _span, _view, _to, _top, _count;
        private string _key;
        private float _age;
        private readonly Action _hang, _takeDown; private readonly Func<bool> _hung;
        // Einmal je Sekunde gerechnet, gezeichnet wird mehrmals je Bild.
        private Period _period; private List<StatLine> _lines; private List<SlowLine> _slow; private Dictionary<string, int> _stock;
        private GuestPeriod _guests; private double[] _bars; private int _barsFrom;

        public StatsPage(SalesLog log, IWares wares, Func<int> today, Func<double, string> money, Action hang = null, Action takeDown = null, Func<bool> hung = null) { _hang = hang; _takeDown = takeDown; _hung = hung; _log = log; _wares = wares; _today = today; _money = money; _to = today(); }

        public string Title => "Statistik";
        public void Tick(float dt) { if ((_age += dt) > 1) _period = null; }
        public void Leave() { _to = _today(); _top = 0; _key = null; _period = null; }
        public bool Back() => false;

        private int Length => Lengths[_span];

        private void Read(int today)
        {
            _age = 0;
            _period = SalesStats.Of(_log, _to, Length, today);
            Func<StatLine, double> by = _view == 1 ? l => l.Revenue : _view == 2 ? l => l.Profit : (Func<StatLine, double>)(l => l.Units);
            _lines = _period.Lines.OrderByDescending(by).ThenByDescending(l => l.Revenue).ToList();
            _slow = _view == SlowView ? SalesStats.Slow(_log, _wares.Wares, today, Length) : null;
            _stock = new Dictionary<string, int>();
            foreach (var w in _wares.Wares) _stock[w.Key] = w.Total;
            int shown = Math.Max(7, Length);
            _barsFrom = _to - shown + 1;
            _guests = GuestStats.Of(_log, _to, Length, today);
            _bars = _view == GuestView ? GuestStats.PerDay(_log, _barsFrom, _to, CountOf[_count]) : SalesStats.PerDay(_log, _barsFrom, _to, _key, Value());
        }

        /// <summary>Der Verlauf zeigt, wonach sortiert ist; bei Ladenhuetern die Stueckzahl.</summary>
        private Func<Sale, double> Value() => _view == 1 ? s => s.Revenue : _view == 2 ? s => s.Profit : (Func<Sale, double>)(s => s.Units);
        private string Show(double v) => _view == 1 || _view == 2 ? _money(v) : Math.Round(v) + (_view == GuestView ? "" : " Stück");

        public void Draw(ICanvas c)
        {
            Action todo = null;
            int today = _today();
            if (_to > today) _to = today;
            if (_period == null) Read(today);
            c.Fill(new Box(50, 100, 1820, 954), Panel);

            for (int i = 0; i < Spans.Length; i++)
            {
                int n = i;
                if (Choice(c, new Box(70 + i * 116, 112, 110, 50), Spans[i], _span == i)) todo = () => { _span = n; _top = 0; };
            }
            bool slow = _view == SlowView, guests = _view == GuestView;
            if (!slow)
            {
                int first = First(today);
                if (Button(c, new Box(440, 112, 50, 50), "‹", Row, RowHot, _to - Length >= first)) todo = () => { _to -= Length; _top = 0; };
                if (Button(c, new Box(890, 112, 50, 50), "›", Row, RowHot, _to < today)) todo = () => { _to = Math.Min(today, _to + Length); _top = 0; };
            }
            int from = guests ? _guests.From : _period.From;
            string range = from == _to ? "Tag " + _to : "Tag " + from + " bis " + _to;
            c.Text(new Box(495, 112, 390, 50), _to == today ? (Length == 1 ? "Heute (" + range + ")" : range + " (heute)") : range, 22, Gold, Align.Center, true);
            for (int i = 0; i < Views.Length; i++)
            {
                int n = i;
                if (Choice(c, new Box(980 + i * 174, 112, 168, 50), Views[i], _view == i)) todo = () => { _view = n; _top = 0; _key = null; if (n == SlowView) _to = today; };
            }

            if (slow) DrawSlow(c, ref todo); else if (guests) DrawGuests(c, ref todo); else DrawBest(c, ref todo);
            DrawSide(c, today, ref todo);
            if (_hang != null)
            {
                bool hung = _hung();
                if (Button(c, new Box(1296, 1019, hung ? 340 : 554, 32), hung ? "Wandtafel umhängen" : "Als Tafel an die Wand hängen", Green, GreenHot, true, 18)) todo = _hang;
                if (hung && Button(c, new Box(1644, 1019, 206, 32), "Abnehmen", Row, RowHot, true, 18)) todo = _takeDown;
            }
            if (todo != null) { todo(); _period = null; }
        }

        private int First(int today) => _view == GuestView ? GuestStats.FirstDay(_log, today) : SalesStats.FirstDay(_log, today);

        private static bool Choice(ICanvas c, Box b, string label, bool on)
        {
            bool click = Button(c, b, label, on ? RowHot : Row, RowHot, true, 20);
            if (on) c.Fill(new Box(b.X, b.Y + b.H - 4, b.W, 4), Gold);
            return click;
        }

        private bool Line(ICanvas c, float y, string key)
        {
            var b = new Box(70, y, 1186, 51);
            c.Fill(b, _key == key || c.Hover(b) ? RowHot : Row);
            if (_key == key) c.Fill(new Box(70, y, 4, 51), Gold);
            return c.Click(b);
        }

        private void DrawBest(ICanvas c, ref Action todo)
        {
            Cell(c, 84, 172, 400, "Ware", Muted, false, Align.Left);
            Cell(c, 590, 172, 100, "Verkauft", Muted); Cell(c, 696, 172, 110, "Trend", Muted); Cell(c, 812, 172, 160, "Umsatz", Muted); Cell(c, 978, 172, 160, "Gewinn", Muted); Cell(c, 1144, 172, 100, "Bestand", Muted);
            Scroll(c, new Box(70, 226, 1204, Rows * 57), ref _top, _lines.Count, Rows);
            if (_lines.Count == 0) Cell(c, 84, 226, 900, "In diesem Zeitraum wurde nichts verkauft.", Muted, false, Align.Left);
            for (int i = 0; i < Rows && _top + i < _lines.Count; i++)
            {
                var l = _lines[_top + i];
                float y = 226 + i * 57;
                if (Line(c, y, l.Key)) todo = () => _key = _key == l.Key ? null : l.Key;
                Cell(c, 80, y, 44, (_top + i + 1) + ".", _top + i < 3 ? Gold : Muted, true);
                Cell(c, 136, y, 450, l.Name, White, true, Align.Left);
                Cell(c, 590, y, 100, l.Units.ToString(), White, _view == 0);
                Cell(c, 696, y, 110, l.Fresh ? "neu" : Percent(l.Trend), l.Trend > 0 || l.Fresh ? GreenHot : l.Trend < 0 ? Red : Off);
                Cell(c, 812, y, 160, _money(l.Revenue), White, _view == 1);
                Cell(c, 978, y, 160, _money(l.Profit), l.Profit < 0 ? Red : GreenHot, _view == 2);
                bool known = _stock.TryGetValue(l.Key, out int stock);
                Cell(c, 1144, y, 100, known ? stock.ToString() : "–", known && stock == 0 ? Red : Muted);
            }
            c.Text(new Box(70, 984, 1186, 50), "Trend: Verkauf pro Tag gegenüber dem Zeitraum davor, ohne den laufenden Tag. Klick auf eine Ware zeigt ihren Verlauf.", 18, Muted);
        }

        private static string Percent(int? t) => t == null ? "–" : (t > 0 ? "+" : t < 0 ? "−" : "") + Math.Abs(t.Value) + " %";

        private void DrawSlow(ICanvas c, ref Action todo)
        {
            Cell(c, 84, 172, 400, "Ware", Muted, false, Align.Left);
            Cell(c, 560, 172, 100, "Regal", Muted); Cell(c, 666, 172, 100, "Lager", Muted); Cell(c, 772, 172, 110, "Verkauft", Muted); Cell(c, 888, 172, 160, "Gebunden", Muted); Cell(c, 1054, 172, 190, "Bestand reicht", Muted);
            Scroll(c, new Box(70, 226, 1204, Rows * 57), ref _top, _slow.Count, Rows);
            if (_slow.Count == 0) Cell(c, 84, 226, 900, "Keine Ladenhüter gefunden.", Muted, false, Align.Left);
            for (int i = 0; i < Rows && _top + i < _slow.Count; i++)
            {
                var l = _slow[_top + i];
                float y = 226 + i * 57;
                if (Line(c, y, l.Ware.Key)) todo = () => _key = _key == l.Ware.Key ? null : l.Ware.Key;
                Cell(c, 84, y, 470, l.Ware.Name, l.New ? Muted : White, true, Align.Left);
                Cell(c, 560, y, 100, l.Ware.Shelf.ToString(), White); Cell(c, 666, y, 100, l.Ware.Storage.ToString(), White);
                Cell(c, 772, y, 110, l.Units.ToString(), White); Cell(c, 888, y, 160, _money(l.Tied), White);
                string hint = l.New ? "zu neu" : l.Ware.Shelf == 0 && l.Units == 0 ? "nicht im Regal" : l.Reach == null ? "kein Verkauf" : l.Reach > 999 ? "über 999 Tage" : l.Reach + " Tage";
                Cell(c, 1054, y, 190, hint, l.New ? Muted : l.Ware.Shelf == 0 && l.Units == 0 ? Gold : Red, true);
            }
            c.Text(new Box(70, 984, 1186, 50), "Waren, deren Bestand länger als " + SalesStats.SlowReach + " Tage reicht. Gebunden: Einkaufswert des Bestands.", 18, Muted);
        }

        /// <summary>Ein Tag je Zeile, der neueste oben.</summary>
        private void DrawGuests(ICanvas c, ref Action todo)
        {
            Cell(c, 84, 172, 200, "Tag", Muted, false, Align.Left);
            Cell(c, 220, 172, 130, "Besucher", Muted); Cell(c, 370, 172, 130, "Einkäufer", Muted); Cell(c, 520, 172, 130, "Kaufquote", Muted);
            Cell(c, 670, 172, 130, "Gespielt", Muted); Cell(c, 820, 172, 190, "Tischeinnahmen", Muted); Cell(c, 1030, 172, 214, "Ohne Kauf und Spiel", Muted);
            var days = _log.Guests.Where(d => d.Key >= _barsFrom && d.Key <= _to).Reverse().ToList();
            Scroll(c, new Box(70, 226, 1204, Rows * 57), ref _top, days.Count, Rows);
            if (days.Count == 0) Cell(c, 84, 226, 900, "Noch keine Kunden gezählt.", Muted, false, Align.Left);
            for (int i = 0; i < Rows && _top + i < days.Count; i++)
            {
                int day = days[_top + i].Key; var g = days[_top + i].Value;
                float y = 226 + i * 57;
                if (Line(c, y, "")) todo = () => { _span = 0; _to = day; _top = 0; };
                // Bei "Tag" stehen die Tage davor nur zum Vergleich da.
                bool inside = day > _to - Length;
                Cell(c, 84, y, 200, "Tag " + day, inside ? Gold : Muted, true, Align.Left);
                Cell(c, 220, y, 130, g.Visited.ToString(), White, true); Cell(c, 370, y, 130, g.Bought.ToString(), White); Cell(c, 520, y, 130, g.BuyRate == null ? "–" : g.BuyRate + " %", Muted);
                Cell(c, 670, y, 130, g.Played.ToString(), White); Cell(c, 820, y, 190, _money(g.TableIncome), Muted); Cell(c, 1030, y, 214, g.Nothing.ToString(), White);
            }
            c.Text(new Box(70, 984, 1186, 50), "Einkäufer zählen beim Hinausgehen. Beim Turnier zählen Anmeldung und jede Runde einzeln als gespielt.", 18, Muted);
        }

        private void DrawSide(ICanvas c, int today, ref Action todo)
        {
            const float x = 1296, w = 554;
            if (_view == SlowView)
            {
                var old = _slow.Where(l => !l.New).ToList();
                Tile(c, x, 176, "Ladenhüter", old.Count.ToString()); Tile(c, x + 282, 176, "Darin gebunden", _money(old.Sum(l => l.Tied)));
                Tile(c, x, 270, "Ohne Verkauf", old.Count(l => l.Units == 0).ToString()); Tile(c, x + 282, 270, "Nicht im Regal", old.Count(l => l.Ware.Shelf == 0).ToString());
            }
            else if (_view == GuestView)
            {
                // Ein Klick auf eine Zahl zeigt ihren Verlauf.
                for (int i = 0; i < Counts.Length; i++)
                {
                    int n = i;
                    var b = new Box(x + i % 2 * 282, 176 + i / 2 * 94, 272, 84);
                    Tile(c, b.X, b.Y, Counts[i], CountOf[i](_guests.Sum).ToString());
                    if (_count == i) c.Fill(new Box(b.X, b.Y + 80, b.W, 4), Gold); else if (c.Hover(b)) c.Frame(b, Line2, 2);
                    if (c.Click(b)) todo = () => _count = n;
                }
            }
            else
            {
                Tile(c, x, 176, "Umsatz", _money(_period.Revenue)); Tile(c, x + 282, 176, "Gewinn", _money(_period.Profit));
                Tile(c, x, 270, "Verkaufte Stück", _period.Units.ToString());
                int days = Math.Max(1, _period.To - _period.From + 1);
                Tile(c, x + 282, 270, "Umsatz pro Tag", _money(_period.Revenue / days));
            }

            // Verlauf: eine Reihe, ein Klick auf einen Balken oeffnet den Tag.
            c.Fill(new Box(x, 370, w, 440), Row);
            string name = _view == GuestView ? Counts[_count] : _key == null ? "Alle Waren" : _lines.FirstOrDefault(l => l.Key == _key)?.Name ?? _wares.Wares.FirstOrDefault(v => v.Key == _key)?.Name ?? _key;
            c.Text(new Box(x + 16, 378, w - 32, 34), name, 20, White, Align.Left, true);
            string what = _view == GuestView ? "Kunden" : _view == 1 ? "Umsatz" : _view == 2 ? "Gewinn" : "Verkaufte Stück";
            int hot = -1;
            float slot = (w - 32) / _bars.Length, top = 470, height = 290;
            double max = Math.Max(0, _bars.Max()), min = Math.Min(0, _bars.Min()), range = max - min;
            float zero = top + (range > 0 ? (float)(height * max / range) : height);
            for (int i = 0; i < _bars.Length; i++)
            {
                int day = _barsFrom + i;
                var hit = new Box(x + 16 + i * slot, top, slot, height + 34);
                bool over = c.Hover(hit), now = day >= _to - Length + 1;
                if (over) hot = i;
                float h = range > 0 ? (float)(height * Math.Abs(_bars[i]) / range) : 0;
                float bw = Math.Min(40, slot - 2);
                if (h > 0) c.Fill(new Box(hit.X + (slot - bw) / 2, _bars[i] >= 0 ? zero - Math.Max(2, h) : zero, bw, Math.Max(2, h)), over ? White : now ? BarHot : Bar);
                if (day >= 1 && (_bars.Length <= 7 || i % 5 == 4)) c.Text(new Box(hit.X + slot / 2 - 35, top + height + 4, 70, 28), day.ToString(), 16, Muted, Align.Center);
                if (c.Click(hit) && _view != SlowView && day >= First(today)) { todo = () => { _span = 0; _to = day; _top = 0; }; }
            }
            c.Fill(new Box(x + 16, zero, w - 32, 1), Line2);
            int best = Array.IndexOf(_bars, _bars.Max());
            string line = hot >= 0 ? "Tag " + (_barsFrom + hot) + ": " + Show(_bars[hot]) : _bars[best] > 0 ? "Bester Tag: " + (_barsFrom + best) + " mit " + Show(_bars[best]) : _view == GuestView ? "Noch keine" : "Keine Verkäufe";
            c.Text(new Box(x + 16, 410, w - 32, 30), what + " je Tag. " + line, 18, Muted);

            if (_view == GuestView)
            {
                Fact(c, x, 826, "Besucher pro Tag", _guests.PerDay.ToString("0"), _guests.Trend == null ? "" : Percent(_guests.Trend) + " zum Zeitraum davor", _guests.Trend < 0 ? Red : GreenHot);
                Fact(c, x, 926, "Umsatz je Einkäufer", _guests.Sum.Bought == 0 ? "–" : _money(SpentPerBuyer()), _guests.Sum.BuyRate == null ? "" : _guests.Sum.BuyRate + " % der Besucher kaufen", Muted);
                return;
            }
            // Ab zehn Stueck, sonst gewinnt immer eine Ware, die von 1 auf 3 steigt.
            var moved = _lines.Where(l => l.Trend != null && Math.Max(l.Units, l.Before) >= 10).ToList();
            var up = moved.Where(l => l.Trend > 0).OrderByDescending(l => l.Trend).FirstOrDefault();
            var down = moved.Where(l => l.Trend < 0).OrderBy(l => l.Trend).FirstOrDefault();
            Mover(c, x, 826, "Größter Aufsteiger", up, GreenHot); Mover(c, x, 926, "Größter Absteiger", down, Red);
        }

        private static readonly Rgba Line2 = new Rgba(0x62757F);

        private static void Tile(ICanvas c, float x, float y, string label, string value)
        {
            c.Fill(new Box(x, y, 272, 84), Row);
            c.Text(new Box(x + 16, y + 8, 240, 28), label, 18, Muted);
            c.Text(new Box(x + 16, y + 36, 240, 40), value, 28, White, Align.Left, true);
        }

        /// <summary>Nur aus Tagen, fuer die es beide Zahlen gibt.</summary>
        private double SpentPerBuyer()
        {
            double money = 0; int buyers = 0;
            foreach (var d in _log.Guests)
                if (d.Key > _to - Length && d.Key <= _to && _log.Days.TryGetValue(d.Key, out var sales)) { money += sales.Values.Sum(s => s.Revenue); buyers += d.Value.Bought; }
            return buyers == 0 ? 0 : money / buyers;
        }

        private static void Fact(ICanvas c, float x, float y, string label, string value, string note, Rgba color)
        {
            c.Fill(new Box(x, y, 554, 88), Row);
            c.Text(new Box(x + 16, y + 8, 522, 28), label, 18, Muted);
            c.Text(new Box(x + 16, y + 38, 200, 42), value, 24, White, Align.Left, true);
            c.Text(new Box(x + 216, y + 38, 322, 42), note, 20, color, Align.Right);
        }

        private static void Mover(ICanvas c, float x, float y, string label, StatLine l, Rgba color)
        {
            c.Fill(new Box(x, y, 554, 88), Row);
            c.Text(new Box(x + 16, y + 8, 522, 28), label, 18, Muted);
            c.Text(new Box(x + 16, y + 38, 410, 42), l?.Name ?? "Noch kein Vergleich", 20, l == null ? Off : White, Align.Left, l != null);
            if (l != null) c.Text(new Box(x + 430, y + 38, 108, 42), Percent(l.Trend), 22, color, Align.Right, true);
        }
    }
}

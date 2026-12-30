using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace BetterTcgShop.Core
{
    /// <summary>Eine bestellbare Verpackungseinheit, wie sie der Laden im Spiel anbietet.</summary>
    public class Product
    {
        /// <summary>Stabiler Schluessel, der auch gilt, wenn sich die Reihenfolge im Laden aendert.</summary>
        public string Key;
        public string Name;
        /// <summary>Schluessel der Ware im Karton, siehe Ware.Key. null, wenn unbekannt.</summary>
        public string WareKey;
        /// <summary>Woher die Ware kommt: das Grundspiel oder der Name einer anderen Mod.</summary>
        public string Source = "";
        public int UnitsPerBox;
        public double Price;
        public bool Unlocked;
    }

    /// <summary>Alles, was die Listen vom Spiel brauchen.</summary>
    public interface IShop
    {
        IReadOnlyList<Product> Products { get; }
        /// <summary>null, wenn es die Ware nicht gibt.</summary>
        Product Find(string key);
        double Money { get; }
        double DeliveryFee(IReadOnlyList<KeyValuePair<Product, int>> items);
        /// <summary>Bezahlt und liefert. false, wenn das Spiel die Bestellung gerade nicht annimmt; dann wurde nichts bezahlt.</summary>
        bool Order(IReadOnlyList<KeyValuePair<Product, int>> items, double total, out string problem);
    }

    public sealed class Entry
    {
        [JsonProperty("ware")] public string Key;
        /// <summary>Nur zur Anzeige, falls es die Ware nicht mehr gibt.</summary>
        [JsonProperty("name")] public string Name;
        [JsonProperty("kartons")] public int Boxes;
    }

    public sealed class ShoppingList
    {
        [JsonProperty("name")] public string Name = "";
        [JsonProperty("waren")] public List<Entry> Entries = new List<Entry>();

        public const int MaxBoxes = 99;

        public void Set(Product p, int boxes)
        {
            boxes = Math.Max(0, Math.Min(MaxBoxes, boxes));
            var e = Entries.FirstOrDefault(x => x.Key == p.Key);
            if (boxes == 0) { if (e != null) Entries.Remove(e); return; }
            if (e == null) Entries.Add(e = new Entry { Key = p.Key });
            e.Name = p.Name;
            e.Boxes = boxes;
        }

        public int Count(string key) => Entries.FirstOrDefault(x => x.Key == key)?.Boxes ?? 0;
    }

    /// <summary>Was eine Liste beim Bestellen jetzt ergeben wuerde.</summary>
    public sealed class Quote
    {
        public readonly List<KeyValuePair<Product, int>> Items = new List<KeyValuePair<Product, int>>();
        public readonly List<string> Skipped = new List<string>();
        public double Goods, Delivery;
        public double Total => Goods + Delivery;
        public int Boxes => Items.Sum(i => i.Value);
    }

    public sealed class OrderResult
    {
        public bool Ok;
        public string Message;
    }

    public static class Ordering
    {
        public static Quote Quote(ShoppingList list, IShop shop)
        {
            var q = new Quote();
            foreach (var e in list.Entries)
            {
                var p = shop.Find(e.Key);
                if (p != null && p.Unlocked) q.Items.Add(new KeyValuePair<Product, int>(p, e.Boxes));
                else q.Skipped.Add(p?.Name ?? e.Name ?? e.Key);
            }
            q.Goods = q.Items.Sum(i => i.Key.Price * i.Value);
            q.Delivery = q.Items.Count == 0 ? 0 : shop.DeliveryFee(q.Items);
            return q;
        }

        /// <summary>Bestellt alles Verfuegbare. Reicht das Geld nicht fuer alles, wird nichts bestellt.</summary>
        public static OrderResult Order(ShoppingList list, IShop shop, Func<double, string> money)
        {
            var q = Quote(list, shop);
            if (q.Items.Count == 0)
                return new OrderResult { Message = list.Entries.Count == 0 ? "Die Liste ist leer." : "Keine Ware dieser Liste ist freigeschaltet." };
            if (q.Total > shop.Money + 0.0001)
                return new OrderResult { Message = "Nicht bestellt: Es fehlen " + money(q.Total - shop.Money) + "." };
            if (!shop.Order(q.Items, q.Total, out var problem)) return new OrderResult { Message = "Nicht bestellt: " + problem };
            string text = "„" + list.Name + "“ bestellt: " + q.Boxes + (q.Boxes == 1 ? " Karton" : " Kartons") + " für " + money(q.Total) + ".";
            if (q.Skipped.Count > 0) text += " Ausgelassen: " + string.Join(", ", q.Skipped) + ".";
            return new OrderResult { Ok = true, Message = text };
        }
    }

    /// <summary>Laedt und speichert die Listen als JSON.</summary>
    public sealed class ListStore
    {
        private readonly string _path;
        public List<ShoppingList> Lists { get; private set; } = new List<ShoppingList>();

        public ListStore(string path) { _path = path; }

        /// <summary>Eine kaputte Datei wird beiseitegelegt statt ueberschrieben. Gibt dann deren neuen Pfad zurueck.</summary>
        public string Load()
        {
            Lists = new List<ShoppingList>();
            if (!File.Exists(_path)) return null;
            try
            {
                var read = JsonConvert.DeserializeObject<List<ShoppingList>>(File.ReadAllText(_path));
                if (read == null) throw new JsonException("leer");
                foreach (var l in read.Where(l => l != null))
                {
                    l.Name = l.Name ?? "";
                    l.Entries = (l.Entries ?? new List<Entry>()).Where(e => e?.Key != null && e.Boxes > 0)
                        .GroupBy(e => e.Key).Select(g => g.First()).ToList();
                    foreach (var e in l.Entries) e.Boxes = Math.Min(e.Boxes, ShoppingList.MaxBoxes);
                    Lists.Add(l);
                }
                return null;
            }
            catch (JsonException)
            {
                string bad = _path + ".defekt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(_path, bad, true);
                Lists = new List<ShoppingList>();
                return bad;
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path)));
            string tmp = _path + ".neu";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(Lists, Formatting.Indented));
            if (File.Exists(_path)) File.Replace(tmp, _path, null);
            else File.Move(tmp, _path);
        }

        public ShoppingList Add()
        {
            int n = Lists.Count + 1;
            while (Lists.Any(l => l.Name == "Liste " + n)) n++;
            var list = new ShoppingList { Name = "Liste " + n };
            Lists.Add(list);
            return list;
        }
    }
}

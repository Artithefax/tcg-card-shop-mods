using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace BetterTcgShop.Core
{
    /// <summary>Eine Ware im eigenen Laden, gezaehlt in Stueck.</summary>
    public class Ware
    {
        public string Key, Name;
        public int Shelf, Storage;
        public double SalePrice, MarketPrice;
        /// <summary>Einkaufspreis je Stueck.</summary>
        public double Cost;
        /// <summary>Schluessel des Kartons, mit dem man diese Ware nachbestellt; null, wenn man sie nicht bestellen kann.</summary>
        public string OrderKey;
        public int Total => Shelf + Storage;
    }

    public interface IWares
    {
        IReadOnlyList<Ware> Wares { get; }
        /// <summary>Angezeigte Waehrung je Grundeinheit, z. B. 100 bei Yen. Gerundet wird im angezeigten Betrag.</summary>
        double CurrencyRate { get; }
        void SetPrice(Ware ware, double price);
    }

    /// <summary>Einstellungen der Komfortfunktionen, als JSON gespeichert.</summary>
    public sealed class Settings
    {
        /// <summary>Mindestbestand je Ware in Stueck.</summary>
        [JsonProperty("mindestbestand")] public Dictionary<string, int> Minimum = new Dictionary<string, int>();
        [JsonProperty("aufschlagProzent")] public int Markup = 10;
        [JsonProperty("rundung")] public double Rounding = 0.05;

        public int MinimumOf(string key) => Minimum.TryGetValue(key, out int n) ? n : 0;

        public void SetMinimum(string key, int n)
        {
            if (n <= 0) Minimum.Remove(key);
            else Minimum[key] = Math.Min(n, 9999);
        }
    }

    /// <summary>Belegung und Platz einer Ware in den Faechern, die ihr zugeteilt sind.</summary>
    public sealed class Room
    {
        /// <summary>Stueck in den Verkaufsregalen und wie viele hineinpassen.</summary>
        public int Shelf, ShelfMax;
        /// <summary>Stueck in den Lagerregalen und Stueck, die noch gar nicht eingelagert sind.</summary>
        public int Stored, Loose;
        /// <summary>Freie Stellplaetze im Lagerregal. Leere, zugeteilte Faecher nehmen beide Groessen und zaehlen in beiden.</summary>
        public int FreeSmall, FreeBig;
        /// <summary>Stueck, die in die schon belegten Faecher passen, und je Groesse zusaetzlich in die leeren.</summary>
        public int UsedMax, EmptySmall, EmptyBig;

        public int FreeBoxes(bool big) => big ? FreeBig : FreeSmall;
        public int StorageMax(bool big) => UsedMax + (big ? EmptyBig : EmptySmall);

        /// <summary>Ein Lagerfach mit boxes Kartons zu insgesamt units Stueck; slots und perBox gelten je Kartongroesse.</summary>
        public void AddStorage(int boxes, int units, bool isBig, int slotsSmall, int slotsBig, int perSmall, int perBig)
        {
            Stored += units;
            if (boxes == 0)
            {
                FreeSmall += slotsSmall; FreeBig += slotsBig;
                EmptySmall += slotsSmall * perSmall; EmptyBig += slotsBig * perBig;
            }
            else if (isBig) { FreeBig += System.Math.Max(0, slotsBig - boxes); UsedMax += slotsBig * perBig; }
            else { FreeSmall += System.Math.Max(0, slotsSmall - boxes); UsedMax += slotsSmall * perSmall; }
        }
    }

    public static class Restock
    {
        public const string ListName = "Nachbestellen";

        public static List<Ware> Scarce(IEnumerable<Ware> wares, Settings s) => wares.Where(w => w.Total < s.MinimumOf(w.Key)).ToList();

        /// <summary>Schreibt die Liste "Nachbestellen" neu, damit erledigte Waren nicht noch einmal bestellt werden.</summary>
        public static ShoppingList Fill(ListStore store, IEnumerable<Ware> wares, Settings s, IShop shop, out List<string> notOrderable)
        {
            notOrderable = new List<string>();
            var list = store.Lists.FirstOrDefault(l => l.Name == ListName);
            if (list == null) { list = store.Add(); list.Name = ListName; }
            list.Entries.Clear();
            foreach (var w in Scarce(wares, s))
            {
                var p = w.OrderKey == null ? null : shop.Find(w.OrderKey);
                if (p == null || !p.Unlocked || p.UnitsPerBox <= 0) { notOrderable.Add(w.Name); continue; }
                int missing = s.MinimumOf(w.Key) - w.Total;
                list.Set(p, list.Count(p.Key) + (missing + p.UnitsPerBox - 1) / p.UnitsPerBox);
            }
            return list;
        }
    }

    public static class Pricing
    {
        public static readonly double[] Roundings = { 0.01, 0.05, 0.1, 0.5, 1 };

        public static string Label(Settings s) => (s.Markup >= 0 ? "+" : "−") + Math.Abs(s.Markup) + " %";

        /// <summary>null, wenn es keinen Marktpreis gibt; solche Waren bleiben unveraendert.</summary>
        public static double? Target(Ware w, Settings s, double rate)
        {
            if (!(w.MarketPrice > 0)) return null;
            decimal step = (decimal)Math.Max(0.01, s.Rounding);
            decimal raw = (decimal)(w.MarketPrice * rate) * (100 + s.Markup) / 100;
            return (double)Math.Max(step, Math.Round(raw / step, MidpointRounding.AwayFromZero) * step) / rate;
        }

        /// <summary>Setzt die neuen Preise und gibt die alten zurueck, um sie wiederherstellen zu koennen.</summary>
        public static Dictionary<string, double> Apply(IWares shop, Settings s)
        {
            var old = new Dictionary<string, double>();
            foreach (var w in shop.Wares.ToList())
            {
                var t = Target(w, s, shop.CurrencyRate);
                if (t == null || Math.Abs(t.Value - w.SalePrice) < 0.005) continue;
                old[w.Key] = w.SalePrice;
                shop.SetPrice(w, t.Value);
            }
            return old;
        }

        public static void Restore(IWares shop, Dictionary<string, double> old)
        {
            foreach (var w in shop.Wares.ToList())
                if (old.TryGetValue(w.Key, out double p)) shop.SetPrice(w, p);
        }
    }

    public sealed class Sale
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("stueck")] public int Units;
        [JsonProperty("umsatz")] public double Revenue;
        [JsonProperty("einkauf")] public double Cost;
        [JsonIgnore] public double Profit => Revenue - Cost;
    }

    /// <summary>Verkaeufe je Spieltag. Behaelt die letzten Tage.</summary>
    public sealed class SalesLog
    {
        public const int KeepDays = 60;
        [JsonProperty("tage")] public SortedDictionary<int, Dictionary<string, Sale>> Days = new SortedDictionary<int, Dictionary<string, Sale>>();
        /// <summary>Seit welchem Tag eine Ware im Laden ist. Fehlt in Dateien vor 0.9.0.</summary>
        [JsonProperty("imLadenSeit")] public Dictionary<string, int> Since = new Dictionary<string, int>();
        /// <summary>Kunden je Tag, seit 0.15.0.</summary>
        [JsonProperty("kunden")] public SortedDictionary<int, Guests> Guests = new SortedDictionary<int, Guests>();

        /// <summary>Merkt sich neue Waren. Beim ersten Mal gilt alles Vorhandene als so alt wie die Aufzeichnung.</summary>
        public void Watch(IEnumerable<Ware> wares, int day)
        {
            bool first = Since.Count == 0;
            int start = first && Days.Count > 0 ? Math.Min(day, Days.Keys.First()) : day;
            foreach (var w in wares)
            {
                if (w.Total > 0) { if (!Since.ContainsKey(w.Key)) Since[w.Key] = start; }
                // Kurz ausverkauft ist nicht neu; erst nach einer Woche ohne Bestand und Verkauf beginnt es von vorn.
                else if (Since.ContainsKey(w.Key) && !Days.Any(d => d.Key > day - 7 && d.Value.ContainsKey(w.Key))) Since.Remove(w.Key);
            }
        }

        public void Record(int day, string key, string name, int units, double revenue, double cost)
        {
            if (!Days.TryGetValue(day, out var sales))
            {
                Days[day] = sales = new Dictionary<string, Sale>();
                while (Days.Count > KeepDays) Days.Remove(Days.Keys.First());
            }
            if (!sales.TryGetValue(key, out var s)) sales[key] = s = new Sale();
            s.Name = name; s.Units += units; s.Revenue += revenue; s.Cost += cost;
        }
    }
}

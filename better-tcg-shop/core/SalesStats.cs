using System;
using System.Collections.Generic;
using System.Linq;

namespace BetterTcgShop.Core
{
    /// <summary>Eine Ware in der Auswertung eines Zeitraums.</summary>
    public sealed class StatLine
    {
        public string Key, Name;
        public int Units;
        public double Revenue, Cost;
        public double Profit => Revenue - Cost;
        /// <summary>Verkaufte Stueck pro Tag gegenueber dem Zeitraum davor in Prozent; null ohne Vergleich.</summary>
        public int? Trend;
        /// <summary>Im Zeitraum davor gar nicht verkauft.</summary>
        public bool Fresh;
        /// <summary>Verkaufte Stueck im Zeitraum davor, falls verglichen wurde.</summary>
        public int Before;
    }

    /// <summary>Eine Ware, die im Verhaeltnis zum Bestand schlecht geht.</summary>
    public sealed class SlowLine
    {
        public Ware Ware;
        public int Units;
        /// <summary>So viele Tage reicht der Bestand beim bisherigen Verkauf; null ohne Verkauf.</summary>
        public int? Reach;
        /// <summary>Einkaufswert des Bestands.</summary>
        public double Tied;
        /// <summary>So viele Tage ist sie schon im Laden, hoechstens der Zeitraum.</summary>
        public int Offered;
        public bool New => Offered < SalesStats.NewDays;
    }

    /// <summary>Verkaeufe von Tag From bis To (beide eingeschlossen).</summary>
    public sealed class Period
    {
        public int From, To;
        public List<StatLine> Lines;
        public double Revenue => Lines.Sum(l => l.Revenue);
        public double Profit => Lines.Sum(l => l.Profit);
        public int Units => Lines.Sum(l => l.Units);
    }

    public static class SalesStats
    {
        /// <summary>Ab dieser Reichweite in Tagen gilt eine Ware als Ladenhueter.</summary>
        public const int SlowReach = 14;
        /// <summary>Kuerzer im Laden heisst: noch kein Urteil.</summary>
        public const int NewDays = 3;

        public static int FirstDay(SalesLog log, int today) => log.Days.Count == 0 ? today : Math.Min(today, log.Days.Keys.First());

        /// <param name="today">Der laufende Tag. Er ist noch nicht zu Ende und zaehlt deshalb im Vergleich nicht mit.</param>
        public static Period Of(SalesLog log, int to, int length, int today)
        {
            int from = to - length + 1, first = FirstDay(log, today);
            var now = Sum(log, from, to);
            var p = new Period { From = Math.Max(from, Math.Min(first, to)), To = to, Lines = now.Values.ToList() };
            int full = Math.Min(to, today - 1) - from + 1;
            // Verglichen wird nur, wenn der Zeitraum davor ganz erfasst ist.
            if (full <= 0 || from - length < first) return p;
            var done = to < today ? now : Sum(log, from, today - 1);
            var before = Sum(log, from - length, from - 1);
            // Was gar nicht mehr verkauft wurde, gehoert als groesster Rueckgang dazu.
            foreach (var b in before.Values)
                if (b.Units > 0 && !now.ContainsKey(b.Key)) p.Lines.Add(new StatLine { Key = b.Key, Name = b.Name });
            foreach (var l in p.Lines)
            {
                if (!before.TryGetValue(l.Key, out var b) || b.Units <= 0) { l.Fresh = true; continue; }
                l.Before = b.Units;
                double rate = done.TryGetValue(l.Key, out var d) ? d.Units / (double)full : 0;
                l.Trend = (int)Math.Round((rate / (b.Units / (double)length) - 1) * 100);
            }
            return p;
        }

        private static Dictionary<string, StatLine> Sum(SalesLog log, int from, int to)
        {
            var sum = new Dictionary<string, StatLine>();
            foreach (var day in log.Days)
            {
                if (day.Key < from || day.Key > to) continue;
                foreach (var s in day.Value)
                {
                    if (!sum.TryGetValue(s.Key, out var l)) sum[s.Key] = l = new StatLine { Key = s.Key };
                    l.Name = s.Value.Name; l.Units += s.Value.Units; l.Revenue += s.Value.Revenue; l.Cost += s.Value.Cost;
                }
            }
            return sum;
        }

        /// <summary>Umsatz oder Stueck je Tag; key null heisst alle Waren.</summary>
        public static double[] PerDay(SalesLog log, int from, int to, string key, Func<Sale, double> value)
        {
            var r = new double[to - from + 1];
            for (int d = from; d <= to; d++)
                if (log.Days.TryGetValue(d, out var sales))
                    r[d - from] = key == null ? sales.Values.Sum(value) : sales.TryGetValue(key, out var s) ? value(s) : 0;
            return r;
        }

        /// <summary>Ladenhueter der letzten Tage: erst ohne Verkauf (das meiste gebundene Geld oben), dann nach Reichweite, Neues zuletzt.</summary>
        public static List<SlowLine> Slow(SalesLog log, IEnumerable<Ware> wares, int today, int length)
        {
            int from = Math.Max(today - length + 1, FirstDay(log, today));
            var sold = Sum(log, from, today);
            var lines = new List<SlowLine>();
            foreach (var w in wares)
            {
                if (w.Total <= 0) continue;
                int since = log.Since.TryGetValue(w.Key, out int s) ? s : today;
                var l = new SlowLine { Ware = w, Tied = w.Total * w.Cost, Offered = Math.Max(1, today - Math.Max(from, since) + 1), Units = sold.TryGetValue(w.Key, out var x) ? x.Units : 0 };
                if (l.Units > 0) l.Reach = (int)Math.Min(9999, Math.Ceiling(w.Total * (double)l.Offered / l.Units));
                if (l.Reach == null || l.Reach > SlowReach) lines.Add(l);
            }
            return lines.OrderBy(l => l.New).ThenBy(l => l.Reach != null).ThenByDescending(l => l.Reach ?? 0).ThenByDescending(l => l.Tied).ToList();
        }
    }
}

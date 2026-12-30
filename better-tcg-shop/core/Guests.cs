using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace BetterTcgShop.Core
{
    /// <summary>Kunden eines Tages, gezaehlt vom Spiel selbst (dieselben Zahlen wie im Tagesbericht).</summary>
    public sealed class Guests
    {
        /// <summary>Haben den Laden betreten.</summary>
        [JsonProperty("besucher")] public int Visited;
        /// <summary>Haben an der Kasse bezahlt; gezaehlt beim Hinausgehen.</summary>
        [JsonProperty("einkaeufer")] public int Bought;
        /// <summary>Haben an einem Tisch gespielt. Im Turnier zaehlen Anmeldung und jede Runde einzeln.</summary>
        [JsonProperty("gespielt")] public int Played;
        /// <summary>Gingen ohne Einkauf und ohne Spiel.</summary>
        [JsonProperty("ohneAlles")] public int Nothing;
        [JsonProperty("tischeinnahmen")] public double TableIncome;

        /// <summary>Anteil der Besucher mit Einkauf in Prozent; null ohne Besucher.</summary>
        [JsonIgnore] public int? BuyRate => Visited > 0 ? Math.Min(100, (int)Math.Round(100.0 * Bought / Visited)) : (int?)null;

        public void Add(Guests g) { Visited += g.Visited; Bought += g.Bought; Played += g.Played; Nothing += g.Nothing; TableIncome += g.TableIncome; }
    }

    public sealed class GuestPeriod
    {
        public int From, To;
        public Guests Sum = new Guests();
        /// <summary>Besucher pro Tag gegenueber dem Zeitraum davor in Prozent, ohne den laufenden Tag; null ohne Vergleich.</summary>
        public int? Trend;
        public double PerDay => Sum.Visited / (double)Math.Max(1, To - From + 1);
    }

    public static class GuestStats
    {
        /// <summary>Uebernimmt den laufenden Tag und die vom Spiel aufgehobenen Tage davor (past, der letzte Eintrag ist gestern).</summary>
        public static void Sync(SalesLog log, int today, Guests now, IReadOnlyList<Guests> past)
        {
            for (int i = 0; i < past.Count; i++)
            {
                int day = today - past.Count + i;
                // Aeltere Tage, die schon da sind, bleiben stehen; gestern bekommt den Endstand.
                if (day >= 1 && (day == today - 1 || !log.Guests.ContainsKey(day))) log.Guests[day] = past[i];
            }
            log.Guests[today] = now;
            while (log.Guests.Count > SalesLog.KeepDays) log.Guests.Remove(log.Guests.Keys.First());
        }

        public static int FirstDay(SalesLog log, int today) => log.Guests.Count == 0 ? today : Math.Min(today, log.Guests.Keys.First());

        public static GuestPeriod Of(SalesLog log, int to, int length, int today)
        {
            int from = to - length + 1, first = FirstDay(log, today);
            var p = new GuestPeriod { From = Math.Max(from, Math.Min(first, to)), To = to, Sum = Sum(log, from, to) };
            int last = Math.Min(to, today - 1), full = last - from + 1;
            if (full <= 0 || from - length < first) return p;
            double before = Sum(log, from - length, from - 1).Visited / (double)length;
            if (before > 0) p.Trend = (int)Math.Round((Sum(log, from, last).Visited / (double)full / before - 1) * 100);
            return p;
        }

        private static Guests Sum(SalesLog log, int from, int to)
        {
            var sum = new Guests();
            foreach (var d in log.Guests) if (d.Key >= from && d.Key <= to) sum.Add(d.Value);
            return sum;
        }

        public static double[] PerDay(SalesLog log, int from, int to, Func<Guests, double> value)
        {
            var r = new double[to - from + 1];
            for (int d = from; d <= to; d++) if (log.Guests.TryGetValue(d, out var g)) r[d - from] = value(g);
            return r;
        }
    }
}

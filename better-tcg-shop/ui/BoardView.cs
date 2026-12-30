using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Was auf der Statistik-Tafel an der Wand steht. Zeigt nur an; gerechnet wird bei jedem Zeichnen, also nur alle paar Sekunden.</summary>
    public sealed class BoardView : IBoardView
    {
        /// <summary>Hochformat und Querformat, beide im selben Massstab.</summary>
        public static float WidthOf(bool wide) => wide ? 1400 : 760;
        public static float HeightOf(bool wide) => wide ? 760 : 1060;
        public const int Pages = 5;
        private const float X = 34, Gap = 20;
        private float Width => WidthOf(Wide);
        private float Height => HeightOf(Wide);
        private float W => Width - 2 * X;
        /// <summary>Breite einer Spalte; quer stehen zwei nebeneinander.</summary>
        private float Col => Wide ? (W - Gap) / 2 : W;
        private float Right => X + Col + Gap;
        private static readonly Rgba Neon = new Rgba(0x2BE86B), Back = new Rgba(0x12191E), Card = new Rgba(0x20292F), BarColor = new Rgba(0x3E83AD);

        private readonly Func<SalesLog> _log; private readonly IWares _wares; private readonly Func<int> _today; private readonly Func<double, string> _money;
        private readonly Action<ICanvas, Box, string> _icon;

        /// <param name="icon">Zeichnet das Bild einer Ware.</param>
        public BoardView(Func<SalesLog> log, IWares wares, Func<int> today, Func<double, string> money, Action<ICanvas, Box, string> icon) { _log = log; _wares = wares; _today = today; _money = money; _icon = icon; }

        public bool Wide { get; set; }
        public int Page { get; private set; }
        /// <summary>Wird nur beim Blaettern neu gerechnet.</summary>
        public bool Changed() => false;
        public void Next(bool byHand) => Page = (Page + 1) % Pages;

        public void Draw(ICanvas c)
        {
            int today = _today();
            c.Fill(new Box(0, 0, Width, Height), Neon);
            c.Fill(new Box(8, 8, Width - 16, Height - 16), Back);
            c.Fill(new Box(X, 40, 8, 48), Neon);
            c.Text(new Box(X + 24, 32, 500, 64), new[] { "HEUTE", "TOP DER WOCHE", "LADENHÜTER", "UMSATZ", "KUNDEN" }[Page], 44, White, Align.Left, true);
            c.Text(new Box(X + W - 162, 32, 162, 64), "Tag " + today, 28, Muted, Align.Right, true);
            for (int i = 0; i < Pages; i++) c.Fill(new Box(Width / 2 - (Pages * 34 - 12) / 2f + i * 34, Height - (Wide ? 34 : 38), 22, 8), i == Page ? Neon : Line);
            if (Page == 0) Today(c, today); else if (Page == 1) Week(c, today); else if (Page == 2) Slow(c, today); else if (Page == 3) History(c, today); else Visitors(c, today);
        }

        private void Today(ICanvas c, int today)
        {
            var p = SalesStats.Of(_log(), today, 1, today);
            float tile = Wide ? Col : 341;
            Tile(c, X, 116, "Umsatz", _money(p.Revenue), White, tile); Tile(c, X + W - tile, 116, "Gewinn", _money(p.Profit), p.Profit < 0 ? Red : Neon, tile);
            c.Text(new Box(X, 236, W, 44), "Meistverkauft, " + p.Units + " Stück insgesamt", 24, Muted);
            Rows(c, 288, Wide ? 4 : 7, Best(p), "Heute wurde noch nichts verkauft.", l => l.Key, l => l.Name, l => _money(l.Revenue) + " Umsatz", l => "x" + l.Units, l => Neon);
        }

        private void Week(ICanvas c, int today)
        {
            string Trend(StatLine l) => l.Fresh ? "neu dabei" : l.Trend == null ? _money(l.Revenue) + " Umsatz" : (l.Trend >= 0 ? "+" : "-") + Math.Abs(l.Trend.Value) + " % zur Vorwoche";
            Rows(c, 116, Wide ? 6 : 9, Best(SalesStats.Of(_log(), today, 7, today)), "In dieser Woche wurde noch nichts verkauft.", l => l.Key, l => l.Name, Trend, l => "x" + l.Units, l => l.Trend < 0 ? Gold : Neon);
        }

        private void Slow(ICanvas c, int today)
        {
            var slow = SalesStats.Slow(_log(), _wares.Wares, today, 7).Where(l => !l.New).ToList();
            Rows(c, 116, Wide ? 6 : 9, slow, "Keine Ladenhüter, alles läuft.", l => l.Ware.Key, l => l.Ware.Name, l => l.Ware.Shelf + " im Regal, " + l.Ware.Storage + " im Lager",
                l => l.Reach == null ? l.Ware.Shelf == 0 ? "nicht im Regal" : "kein Verkauf" : l.Reach > 999 ? "999+ Tage" : l.Reach + " Tage", l => l.Reach == null ? Red : Gold, 26);
        }

        private void History(ICanvas c, int today)
        {
            const int days = 14;
            var week = SalesStats.Of(_log(), today, 7, today);
            // Quer: links das Diagramm, rechts der Rest.
            float side = Wide ? Right : X, tile = (Col - 10) / 2, top = Wide ? 116 : 244, tall = Wide ? 588 : 440;
            Tile(c, side, 116, "7 Tage Umsatz", _money(week.Revenue), White, tile); Tile(c, side + tile + 10, 116, "7 Tage Gewinn", _money(week.Profit), week.Profit < 0 ? Red : Neon, tile);
            Bars(c, today, top, tall, SalesStats.PerDay(_log(), today - days + 1, today, null, s => s.Revenue), _money, "Noch keine Verkäufe");
            // Ab zehn Stueck, wie im Bereich Statistik.
            var moved = week.Lines.Where(l => l.Trend != null && Math.Max(l.Units, l.Before) >= 10).ToList();
            if (Wide)
            {
                c.Text(new Box(side, 244, Col, 40), "Bestseller der Woche", 24, Muted);
                Rows(c, 288, 1, Best(week), "Noch keine Verkäufe", l => l.Key, l => l.Name, l => _money(l.Revenue) + " Umsatz", l => "x" + l.Units, l => Neon, 32, side);
            }
            Mover("Größter Aufsteiger", Wide ? 398 : 704, moved.Where(l => l.Trend > 0).OrderByDescending(l => l.Trend).FirstOrDefault(), Neon);
            Mover("Größter Absteiger", Wide ? 552 : 858, moved.Where(l => l.Trend < 0).OrderBy(l => l.Trend).FirstOrDefault(), Red);
            void Mover(string label, float y, StatLine l, Rgba color)
            {
                c.Text(new Box(side, y, Col, 40), label, 24, Muted);
                Rows(c, y + 44, 1, l == null ? new List<StatLine>() : new List<StatLine> { l }, "Noch kein Vergleich", q => q.Key, q => q.Name, q => "x" + q.Units + " in 7 Tagen", q => (q.Trend > 0 ? "+" : "-") + Math.Abs(q.Trend.Value) + " %", q => color, 32, side);
            }
        }

/// <summary>Kunden von heute und der Verlauf ueber 14 Tage.</summary>
        private void Visitors(ICanvas c, int today)
        {
            var log = _log();
            var g = GuestStats.Of(log, today, 1, today).Sum; var week = GuestStats.Of(log, today, 7, today);
            // Quer: links das Diagramm, rechts die Zahlen.
            float side = Wide ? Right : X, tile = (Col - 10) / 2, second = side + tile + 10, top = Wide ? 116 : 492, tall = Wide ? 588 : 510;
            Tile(c, side, 116, "Besucher heute", g.Visited.ToString(), Neon, tile); Tile(c, second, 116, "Einkäufer", g.Bought.ToString(), White, tile);
            Tile(c, side, 240, "Haben gespielt", g.Played.ToString(), White, tile); Tile(c, second, 240, "Ohne Kauf und Spiel", g.Nothing.ToString(), White, tile);
            const float y = 364;
            Tile(c, side, y, "Besucher pro Tag", week.PerDay.ToString("0"), White, tile); Tile(c, second, y, "Zur Vorwoche", week.Trend == null ? "–" : (week.Trend > 0 ? "+" : week.Trend < 0 ? "-" : "") + Math.Abs(week.Trend.Value) + " %", week.Trend < 0 ? Gold : Neon, tile);
            if (Wide)
            {
                Tile(c, side, 488, "7 Tage Besucher", week.Sum.Visited.ToString(), White, tile); Tile(c, second, 488, "Davon Einkäufer", week.Sum.BuyRate == null ? "–" : week.Sum.BuyRate + " %", White, tile);
            }
            Bars(c, today, top, tall, GuestStats.PerDay(log, today - 13, today, v => v.Visited), v => v + " Besuchern", "Noch keine Kunden");
        }

        /// <summary>Balken je Tag, der letzte ist heute.</summary>
        private void Bars(ICanvas c, int today, float top, float tall, double[] bars, Func<double, string> show, string empty)
        {
            int days = bars.Length;
            double max = bars.Max();
            float foot = top + tall - 50;
            c.Fill(new Box(X, top, Col, tall), Card);
            int best = Array.IndexOf(bars, max);
            c.Text(new Box(X + 20, top + 12, Col - 40, 40), max > 0 ? "Bester Tag: " + (today - days + 1 + best) + " mit " + show(max) : empty, 24, Muted);
            float slot = (Col - 40) / days;
            for (int i = 0; i < days; i++)
            {
                int day = today - days + 1 + i;
                float h = max > 0 ? (float)((tall - 120) * bars[i] / max) : 0;
                if (h > 0) c.Fill(new Box(X + 20 + i * slot + 4, foot - Math.Max(3, h), slot - 8, Math.Max(3, h)), day == today ? Neon : BarColor);
                if (day >= 1) c.Text(new Box(X + 20 + i * slot, foot + 6, slot, 32), day.ToString(), 18, day == today ? White : Muted, Align.Center);
            }
        }

        private static List<StatLine> Best(Period p) => p.Lines.Where(l => l.Units > 0).OrderByDescending(l => l.Units).ThenByDescending(l => l.Revenue).ToList();

        private static void Tile(ICanvas c, float x, float y, string label, string value, Rgba color, float w = 341)
        {
            c.Fill(new Box(x, y, w, 108), Card);
            c.Text(new Box(x + 20, y + 10, w - 40, 34), label, 22, Muted);
            c.Text(new Box(x + 20, y + 44, w - 40, 54), value, 38, color, Align.Left, true);
        }

        /// <param name="most">Zeilen je Spalte.</param>
        /// <param name="at">Linker Rand, wenn nur eine Spalte gemeint ist.</param>
        private void Rows<T>(ICanvas c, float y, int most, List<T> lines, string empty, Func<T, string> key, Func<T, string> name, Func<T, string> sub, Func<T, string> value, Func<T, Rgba> color, int size = 32, float at = -1)
        {
            float x = at < 0 ? X : at, w = Col, top = y;
            if (lines.Count == 0) { c.Fill(new Box(x, y, w, 92), Card); c.Text(new Box(x + 20, y, w - 40, 92), empty, 24, Muted); return; }
            int columns = Wide && at < 0 ? 2 : 1;
            for (int i = 0; i < most * columns && i < lines.Count; i++)
            {
                if (i == most) x = Right;
                y = top + i % most * 100;
                var l = lines[i];
                c.Fill(new Box(x, y, w, 92), Card);
                _icon(c, new Box(x + 8, y + 8, 76, 76), key(l));
                c.Text(new Box(x + 100, y + 10, w - 322, 42), name(l), 26, White, Align.Left, true);
                c.Text(new Box(x + 100, y + 50, w - 322, 32), sub(l), 20, Muted);
                c.Text(new Box(x + w - 216, y, 200, 92), value(l), size, color(l), Align.Right, true);
            }
        }

        /// <summary>Hinweis, waehrend man die Tafel aufhaengt.</summary>
        public static void DrawHint(ICanvas c, bool fits)
        {
            c.Fill(new Box(510, 900, 900, 96), Panel);
            c.Text(new Box(530, 906, 860, 46), fits ? "Linksklick: hier aufhängen" : "Schau auf eine Wand", 26, fits ? GreenHot : Gold, Align.Center, true);
            c.Text(new Box(530, 950, 860, 38), "Mausrad: Größe     R: Hoch- oder Querformat     Rechtsklick: abbrechen", 20, White, Align.Center);
        }
    }
}

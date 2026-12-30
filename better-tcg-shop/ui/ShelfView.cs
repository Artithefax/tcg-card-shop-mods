using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Was eine Tafel an der Wand zeigt.</summary>
    public interface IBoardView
    {
        /// <summary>Querformat statt Hochformat.</summary>
        bool Wide { get; set; }
        /// <summary>Blaettert weiter, von Hand oder weil die Zeit um ist.</summary>
        void Next(bool byHand);
        /// <summary>Etwa jede Sekunde gefragt; true, wenn neu gezeichnet werden muss.</summary>
        bool Changed();
        void Draw(ICanvas c);
    }

    /// <summary>Regalbestand: Plaetze je Ware ueber alle Verkaufsregale, das Leerste zuerst.</summary>
    public sealed class ShelfView : IBoardView
    {
        private const float X = 34, Gap = 20;
        private float Width => BoardView.WidthOf(Wide);
        private float Height => BoardView.HeightOf(Wide);
        private float W => Width - 2 * X;
        /// <summary>Zeilen je Spalte; quer stehen zwei Spalten nebeneinander.</summary>
        private int PerColumn => Wide ? 4 : 7;
        private int Rows => Wide ? 8 : 7;
        private float Col => Wide ? (W - Gap) / 2 : W;
        private static readonly Rgba Neon = new Rgba(0x35B8FF), Fine = new Rgba(0x2BE86B), Back = new Rgba(0x12191E), Card = new Rgba(0x20292F);

        private readonly Func<ShelfStock> _read;
        private readonly Action<ICanvas, Box, string> _icon;
        private ShelfStock _stock;
        private string _seen;

        public ShelfView(Func<ShelfStock> read, Action<ICanvas, Box, string> icon) { _read = read; _icon = icon; }

        private bool _wide;
        public bool Wide { get => _wide; set { _wide = value; Page = Math.Min(Page, Pages - 1); } }
        public int Page { get; private set; }
        private int Pages => _stock == null ? 1 : Math.Max(1, (_stock.Lines.Count + Rows - 1) / Rows);

        public bool Changed()
        {
            var now = _read();
            string mark = now.Mark();
            if (mark == _seen) return false;
            _seen = mark;
            _stock = now;
            Page = Math.Min(Page, Pages - 1);
            return true;
        }

        /// <summary>Von allein wechseln nur die Seiten mit fast leeren Waren, der Rest kommt per Klick.</summary>
        public void Next(bool byHand)
        {
            Changed();
            int pages = byHand ? Pages : Math.Max(1, (_stock.Low + Rows - 1) / Rows);
            Page = Page + 1 < pages ? Page + 1 : 0;
        }

        public void Draw(ICanvas c)
        {
            if (_stock == null) Changed();
            c.Fill(new Box(0, 0, Width, Height), Neon);
            c.Fill(new Box(8, 8, Width - 16, Height - 16), Back);
            c.Fill(new Box(X, 40, 8, 48), Neon);
            c.Text(new Box(X + 24, 32, 460, 64), "REGALBESTAND", 44, White, Align.Left, true);
            c.Text(new Box(X + W - 202, 32, 202, 64), "Seite " + (Page + 1) + " von " + Pages, 24, Muted, Align.Right, true);
            float tile = Wide ? Col : 341;
            Tile(c, X, tile, "Fast leer", _stock.Low + (_stock.Low == 1 ? " Ware" : " Waren"), _stock.Low > 0 ? Red : Fine);
            Tile(c, X + W - tile, tile, "Leere Plätze", _stock.Free + " von " + _stock.Max, White);

            const float top = 240;
            float x = X, y = top, w = Col;
            int n = 0;
            if (_stock.Lines.Count == 0) { c.Fill(new Box(x, y, w, 92), Card); c.Text(new Box(x + 20, y, w - 40, 92), "Noch keine Ware in den Verkaufsregalen.", 24, Muted); }
            foreach (var l in _stock.Lines.Skip(Page * Rows).Take(Rows))
            {
                if (n == PerColumn) x += Col + Gap;
                y = top + n++ % PerColumn * 106;
                var color = l.IsLow ? Red : l.Filled * 2 <= l.Max ? Gold : Fine;
                c.Fill(new Box(x, y, w, 98), Card);
                _icon(c, new Box(x + 8, y + 11, 76, 76), l.Key);
                c.Text(new Box(x + 100, y + 6, w - 292, 40), l.Name, 26, White, Align.Left, true);
                c.Text(new Box(x + 100, y + 44, w - 292, 28), l.Filled + " von " + l.Max + " Plätzen voll, " + (l.Storage > 0 ? l.Storage + " im Lager" : "Lager leer"), 20, l.Storage > 0 ? Muted : Gold);
                c.Text(new Box(x + w - 186, y + 4, 170, 68), l.Free + " leer", 32, color, Align.Right, true);
                c.Fill(new Box(x + 100, y + 78, w - 116, 10), Line);
                if (l.Filled > 0) c.Fill(new Box(x + 100, y + 78, Math.Max(3, (w - 116) * Math.Min(l.Filled, l.Max) / l.Max), 10), color);
            }
            string rest = !_stock.KeepsLabels ? "Ausverkauftes fehlt: Das Spiel entfernt die Schilder leerer Fächer." : _stock.Unused == 0 ? "" : _stock.Unused == 1 ? "1 Regalfach ist keiner Ware zugeteilt." : _stock.Unused + " Regalfächer sind keiner Ware zugeteilt.";
            c.Text(new Box(X, Wide ? 680 : 990, W, 40), rest, 22, Muted, Align.Center);
        }

        private static void Tile(ICanvas c, float x, float w, string label, string value, Rgba color)
        {
            c.Fill(new Box(x, 116, w, 108), Card);
            c.Text(new Box(x + 20, 126, w - 40, 34), label, 22, Muted);
            c.Text(new Box(x + 20, 160, w - 40, 54), value, 38, color, Align.Left, true);
        }
    }
}

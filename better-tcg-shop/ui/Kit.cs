using System;

namespace BetterTcgShop.Ui
{
    /// <summary>Farben und Bedienelemente, die alle Bereiche teilen.</summary>
    internal static class Kit
    {
        public static readonly Rgba Panel = new Rgba(0x1A2830), Row = new Rgba(0x233640), RowHot = new Rgba(0x2E4753),
            Line = new Rgba(0x3B5563), White = new Rgba(0xF2F6F8), Muted = new Rgba(0x9DB2BD), Off = new Rgba(0x62757F),
            Green = new Rgba(0x2E9E5B), GreenHot = new Rgba(0x38B96C), Red = new Rgba(0xE0705F), Gold = new Rgba(0xF0C35A);

        public static bool Button(ICanvas c, Box b, string label, Rgba color, Rgba hot, bool enabled = true, int size = 22)
        {
            c.Fill(b, !enabled ? Panel : c.Hover(b) ? hot : color);
            if (!enabled) c.Frame(b, Line, 1);
            c.Text(b, label, size, enabled ? White : Off, Align.Center, true);
            return enabled && c.Click(b);
        }

        public static void Scroll(ICanvas c, Box area, ref int top, int count, int rows)
        {
            top = Math.Max(0, Math.Min(top + c.Scroll(area) * 3, count - rows));
            if (count <= rows) return;
            var track = new Box(area.X + area.W - 8, area.Y, 6, area.H);
            c.Fill(track, Row);
            float h = area.H * rows / count;
            c.Fill(new Box(track.X, area.Y + (area.H - h) * top / (count - rows), 6, h), Muted);
        }

        public static void Message(ICanvas c, string text, bool ok)
        {
            c.Fill(new Box(50, 1000, 1820, 54), Panel);
            c.Text(new Box(70, 1000, 1780, 54), text, 22, ok ? GreenHot : Red, Align.Left, true);
        }

        public static void Cell(ICanvas c, float x, float y, float w, string text, Rgba color, bool bold = false, Align align = Align.Right) =>
            c.Text(new Box(x, y, w, 50), text, 20, color, align, bold);
    }
}

namespace BetterTcgShop.Ui
{
    public struct Box
    {
        public float X, Y, W, H;
        public Box(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public Box Pad(float p) => new Box(X + p, Y + p, W - 2 * p, H - 2 * p);
    }

    public struct Rgba
    {
        public float R, G, B, A;
        public Rgba(int hex, float a = 1) { R = (hex >> 16 & 255) / 255f; G = (hex >> 8 & 255) / 255f; B = (hex & 255) / 255f; A = a; }
    }

    public enum Align { Left, Center, Right }

    /// <summary>Zeichenflaeche mit festen 1920x1080 Einheiten. Im Spiel steckt Unity-IMGUI dahinter, in der Vorschau SVG.</summary>
    public interface ICanvas
    {
        void Fill(Box b, Rgba color);
        void Frame(Box b, Rgba color, float thickness);
        void Text(Box b, string text, int size, Rgba color, Align align = Align.Left, bool bold = false, bool wrap = false);
        bool Hover(Box b);
        /// <summary>Einzeiliges Eingabefeld; gibt den neuen Text zurueck.</summary>
        string Input(Box b, string id, string value, int size, int maxLength);
        /// <summary>Mausrad ueber der Flaeche: -1, 0 oder 1.</summary>
        int Scroll(Box b);
        /// <summary>Unsichtbare Klickflaeche.</summary>
        bool Click(Box b);
    }

    /// <summary>Zeichnet wie das Original, nimmt aber keine Eingaben an; fuer den Hintergrund einer Rueckfrage.</summary>
    internal sealed class StillCanvas : ICanvas
    {
        private readonly ICanvas _c;
        public StillCanvas(ICanvas c) { _c = c; }
        public void Fill(Box b, Rgba color) => _c.Fill(b, color);
        public void Frame(Box b, Rgba color, float thickness) => _c.Frame(b, color, thickness);
        public void Text(Box b, string text, int size, Rgba color, Align align, bool bold, bool wrap) => _c.Text(b, text, size, color, align, bold, wrap);
        public bool Hover(Box b) => false;
        public int Scroll(Box b) => 0;
        public bool Click(Box b) => false;
        public string Input(Box b, string id, string value, int size, int maxLength)
        {
            _c.Text(new Box(b.X + 12, b.Y, b.W - 24, b.H), value, size, new Rgba(0xF2F6F8), Align.Left, false, false);
            return value;
        }
    }
}

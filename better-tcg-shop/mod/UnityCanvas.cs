using BetterTcgShop.Ui;
using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>Zeichnet die 1920x1080-Flaeche mit IMGUI, eingepasst in jede Aufloesung.</summary>
    internal sealed class UnityCanvas : ICanvas
    {
        private readonly GUIStyle _style = new GUIStyle { richText = false, clipping = TextClipping.Clip };
        private GUIStyle _input;
        private float _scale, _ox, _oy;

        public float Scale => _scale;

        /// <param name="cover">Raender neben der Flaeche abdecken.</param>
        public void Begin(bool cover)
        {
            _scale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            _ox = (Screen.width - 1920 * _scale) / 2;
            _oy = (Screen.height - 1080 * _scale) / 2;
            if (cover && (_ox > 0.5f || _oy > 0.5f)) Paint(new Rect(0, 0, Screen.width, Screen.height), new Color(0.063f, 0.098f, 0.122f, 0.97f));
        }

        private Rect Map(Box b) => new Rect(_ox + b.X * _scale, _oy + b.Y * _scale, b.W * _scale, b.H * _scale);
        private static Color Col(Rgba c) => new Color(c.R, c.G, c.B, c.A);

        /// <summary>IMGUI rechnet Schriftfarben im linearen Farbraum einmal zu viel um, graue Schrift wird sonst fast unlesbar dunkel.</summary>
        private static Color TextCol(Rgba c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? Col(c).gamma : Col(c);

        private static void Paint(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public void Fill(Box b, Rgba color) => Paint(Map(b), Col(color));

        public void Frame(Box b, Rgba color, float thickness)
        {
            var r = Map(b);
            float t = Mathf.Max(1, thickness * _scale);
            var c = Col(color);
            Paint(new Rect(r.x, r.y, r.width, t), c);
            Paint(new Rect(r.x, r.yMax - t, r.width, t), c);
            Paint(new Rect(r.x, r.y + t, t, r.height - 2 * t), c);
            Paint(new Rect(r.xMax - t, r.y + t, t, r.height - 2 * t), c);
        }

        public void Text(Box b, string text, int size, Rgba color, Align align, bool bold, bool wrap)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            _style.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * _scale));
            _style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _style.wordWrap = wrap;
            _style.normal.textColor = TextCol(color);
            bool top = wrap && b.H > 70;
            _style.alignment = align == Align.Left ? (top ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft)
                : align == Align.Center ? (top ? TextAnchor.UpperCenter : TextAnchor.MiddleCenter)
                : (top ? TextAnchor.UpperRight : TextAnchor.MiddleRight);
            GUI.Label(Map(b), text, _style);
        }

        public bool Hover(Box b) => Map(b).Contains(Event.current.mousePosition);

        public bool Click(Box b)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !Hover(b)) return false;
            // Sonst behaelt ein Eingabefeld seinen alten Text, wenn darunter der Inhalt wechselt.
            GUI.FocusControl(null);
            e.Use();
            return true;
        }

        public int Scroll(Box b)
        {
            var e = Event.current;
            if (e.type != EventType.ScrollWheel || !Hover(b)) return 0;
            int step = e.delta.y > 0 ? 1 : e.delta.y < 0 ? -1 : 0;
            e.Use();
            return step;
        }

        public string Input(Box b, string id, string value, int size, int maxLength)
        {
            Fill(b, new Rgba(0x10191F));
            Frame(b, new Rgba(0x9DB2BD), 1);
            if (_input == null) _input = new GUIStyle(GUI.skin.textField) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            foreach (var state in new[] { _input.normal, _input.hover, _input.focused, _input.active }) { state.background = null; state.textColor = Color.white; }
            _input.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * _scale));
            GUI.SetNextControlName(id);
            return GUI.TextField(Map(new Box(b.X + 8, b.Y, b.W - 16, b.H)), value, maxLength, _input);
        }
    }
}

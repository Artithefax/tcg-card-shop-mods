using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>
    /// Eigener Mauszeiger fuer die App. Das Spiel blendet den Zeiger von Windows aus, sobald es einen Controller fuer aktiv haelt,
    /// deshalb verlaesst sich die App nicht auf ihn.
    /// </summary>
    internal static class Pointer
    {
        private const int Width = 48, Height = 72;
        private const float Units = 3.5f, Border = 1.1f;
        // Pfeil mit der Spitze oben links.
        private static readonly Vector2[] Shape =
        {
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 17), new Vector2(4.3f, 13.4f), new Vector2(7, 19.4f), new Vector2(9.6f, 18.3f), new Vector2(7, 12.4f), new Vector2(12.2f, 12.2f)
        };
        private static Texture2D _texture;

        public static void Draw(float scale)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!_texture) _texture = Build();
            var at = Event.current.mousePosition;
            // Auf 1080p etwa so gross wie der Zeiger von Windows.
            float size = Mathf.Max(1, scale) * 1.4f / Units;
            GUI.DrawTexture(new Rect(at.x - 0.5f * Units * size, at.y - 0.5f * Units * size, Width * size, Height * size), _texture);
        }

        private static Texture2D Build()
        {
            var pixels = new Color32[Width * Height];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    pixels[(Height - 1 - y) * Width + x] = Shade(new Vector2((x + 0.5f) / Units, (y + 0.5f) / Units));
            var t = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels32(pixels);
            t.Apply();
            Object.DontDestroyOnLoad(t);
            return t;
        }

        private static Color32 Shade(Vector2 p)
        {
            bool inside = false;
            float edge = float.MaxValue;
            for (int i = 0, j = Shape.Length - 1; i < Shape.Length; j = i++)
            {
                Vector2 a = Shape[i], b = Shape[j], ab = b - a;
                if (a.y > p.y != b.y > p.y && p.x < ab.x * (p.y - a.y) / ab.y + a.x) inside = !inside;
                edge = Mathf.Min(edge, (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude);
            }
            float signed = inside ? edge : -edge;
            // Weisser Pfeil mit dunklem Rand, ein halber Bildpunkt weich.
            float alpha = Mathf.Clamp01(signed * Units + 0.5f), white = Mathf.Clamp01((signed - Border) * Units + 0.5f);
            byte tone = (byte)(white * 255);
            return new Color32(tone, tone, tone, (byte)(alpha * 255));
        }
    }
}

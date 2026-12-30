using System.Collections.Generic;
using BetterTcgShop.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterTcgShop
{
    /// <summary>Zeichenflaeche im Raum, z. B. an einer Wand. Die Teile werden bei jedem Zeichnen wiederverwendet.</summary>
    internal sealed class WorldCanvas : ICanvas
    {
        private readonly RectTransform _root;
        private readonly TMP_FontAsset _font;
        private readonly Material _ink;
        private readonly List<Image> _images = new List<Image>();
        private readonly List<TextMeshProUGUI> _texts = new List<TextMeshProUGUI>();
        private readonly List<Image> _icons = new List<Image>();
        private int _image, _text, _icon, _order;

        /// <summary>Wie die Schrift des Spiels eingestellt war, fuers Log.</summary>
        public string Before { get; }

        /// <param name="width">Breite in Metern.</param>
        public WorldCanvas(Transform parent, float unitsX, float unitsY, float width, TMP_FontAsset font)
        {
            var go = new GameObject("BetterTcgShopAnzeige", typeof(RectTransform)) { layer = parent.gameObject.layer };
            _root = (RectTransform)go.transform;
            _root.SetParent(parent, false);
            _root.sizeDelta = new Vector2(unitsX, unitsY);
            _root.localScale = Vector3.one * (width / unitsX);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            // TextMeshPro legt Groesse und Kanten der Schrift in weiteren Kanaelen ab.
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            _font = font;
            // Die Schrift des Spiels hat einen Rand, der auf der Tafel klobig wirkt. Eigene Kopie, sonst aenderte sich die Schrift ueberall.
            _ink = new Material(font.material) { hideFlags = HideFlags.DontSave };
            Before = font.name + ", " + _ink.shader.name + ", Dicke " + (_ink.HasProperty("_FaceDilate") ? _ink.GetFloat("_FaceDilate") : 0) + ", " + string.Join(" ", _ink.shaderKeywords);
            foreach (var p in new[] { "_FaceDilate", "_OutlineWidth", "_OutlineSoftness", "_UnderlayOffsetX", "_UnderlayOffsetY", "_UnderlayDilate", "_UnderlaySoftness" }) if (_ink.HasProperty(p)) _ink.SetFloat(p, 0);
            // Die Werte allein reichen nicht: Solange Rand und Schatten eingeschaltet sind, wird jeder Buchstabe doppelt gezeichnet.
            foreach (var k in new[] { "OUTLINE_ON", "UNDERLAY_ON", "UNDERLAY_INNER", "GLOW_ON", "BEVEL_ON" }) _ink.DisableKeyword(k);
        }

        public void Begin() { _image = _text = _icon = _order = 0; }

        public void End()
        {
            for (int i = _image; i < _images.Count; i++) _images[i].gameObject.SetActive(false);
            for (int i = _icon; i < _icons.Count; i++) _icons[i].gameObject.SetActive(false);
            for (int i = _text; i < _texts.Count; i++) _texts[i].gameObject.SetActive(false);
        }

        public void Dispose() { if (_ink) Object.Destroy(_ink); }

        private static Color Col(Rgba c) => new Color(c.R, c.G, c.B, c.A);

        private T Take<T>(List<T> pool, ref int used, Box b) where T : Graphic
        {
            if (used == pool.Count)
            {
                var go = new GameObject(typeof(T).Name, typeof(RectTransform)) { layer = _root.gameObject.layer };
                go.transform.SetParent(_root, false);
                var made = go.AddComponent<T>();
                made.raycastTarget = false;
                var r = made.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
                pool.Add(made);
            }
            var g = pool[used++];
            g.gameObject.SetActive(true);
            g.rectTransform.anchoredPosition = new Vector2(b.X, -b.Y);
            g.rectTransform.sizeDelta = new Vector2(b.W, b.H);
            // Gezeichnet wird in der Reihenfolge der Geschwister.
            g.transform.SetSiblingIndex(_order++);
            return g;
        }

        public void Fill(Box b, Rgba color) => Take(_images, ref _image, b).color = Col(color);

        /// <summary>Platz fuer ein Bild. Eigener Vorrat, weil Bilder nachgeladen werden und sonst in einer Flaeche landen koennten.</summary>
        public Image Icon(Box b)
        {
            var i = Take(_icons, ref _icon, b);
            i.preserveAspect = true;
            return i;
        }

        public void Frame(Box b, Rgba color, float t)
        {
            Fill(new Box(b.X, b.Y, b.W, t), color); Fill(new Box(b.X, b.Y + b.H - t, b.W, t), color);
            Fill(new Box(b.X, b.Y + t, t, b.H - 2 * t), color); Fill(new Box(b.X + b.W - t, b.Y + t, t, b.H - 2 * t), color);
        }

        public void Text(Box b, string text, int size, Rgba color, Align align, bool bold, bool wrap)
        {
            if (string.IsNullOrEmpty(text)) return;
            var t = Take(_texts, ref _text, b);
            t.font = _font;
            t.fontSharedMaterial = _ink;
            t.richText = false;
            // Lange Namen erst kleiner, dann abgeschnitten.
            t.enableAutoSizing = true;
            t.fontSizeMax = size;
            t.fontSizeMin = size * 0.55f;
            t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Truncate;
            // Die Schrift des Spiels ist schon fett; nochmals fett laufen die Buchstaben zu. "bold" bleibt deshalb unbeachtet.
            t.alignment = align == Align.Left ? TextAlignmentOptions.MidlineLeft : align == Align.Center ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineRight;
            t.color = Col(color);
            t.text = text;
        }

        public bool Hover(Box b) => false;
        public bool Click(Box b) => false;
        public int Scroll(Box b) => 0;
        public string Input(Box b, string id, string value, int size, int maxLength) => value;
    }
}

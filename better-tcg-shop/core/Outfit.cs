using System;
using System.Collections.Generic;
using System.Linq;

namespace BetterTcgShop.Core
{
    /// <summary>Punkt in Metern, Achsen wie in Unity: x rechts, y oben, z vorne.</summary>
    public struct V3
    {
        public float X, Y, Z;
        public V3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, float f) => new V3(a.X * f, a.Y * f, a.Z * f);
        public float Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public V3 Cross(V3 b) => new V3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public float Length => (float)Math.Sqrt(Dot(this));
        public V3 Unit() { float l = Length; return l < 1e-6f ? new V3() : this * (1 / l); }
    }

    /// <summary>Einfaches Dreiecksnetz. U und V zeigen in die gemeinsame Textur (mod/kleidung.gz).</summary>
    public sealed class Shape
    {
        public readonly List<V3> Points = new List<V3>(), Normals = new List<V3>();
        public readonly List<float> U = new List<float>(), V = new List<float>();
        public readonly List<int> Triangles = new List<int>();

        public int Add(V3 point, V3 normal, float u, float v)
        {
            Points.Add(point); Normals.Add(normal); U.Add(u); V.Add(v);
            return Points.Count - 1;
        }
    }

    /// <summary>Aufteilung der Textur in Pixeln, gerechnet von unten links.</summary>
    public static class Atlas
    {
        public const int Size = 1024;
        /// <summary>Weste: links die Vorderseite, rechts die Rueckseite.</summary>
        public const int VestBottom = 384, VestWidth = 512, VestHeight = 640;
        public const int PaperWidth = 280, PaperHeight = 378;
        /// <summary>Mitten der einfarbigen Felder.</summary>
        public const float WoodU = 400f / Size, MetalU = 600f / Size, PlainV = 190f / Size;
    }

    /// <summary>
    /// Schneidet eine Sicherheitsweste aus dem Oberteil, das er traegt: gleiche Form, etwas weiter, ohne Aermel und mit V-Ausschnitt.
    /// So passt sie, ohne dass die Mod ein fertiges Modell mitbringen muss.
    /// </summary>
    public static class Vest
    {
        /// <summary>Halbe Breite und Hoehe der Flaeche, die in die Textur passt.</summary>
        public const float HalfWidth = 0.23f, Below = 0.62f, Above = 0.10f;
        private const float ArmpitBelow = 0.17f;

        /// <summary>Share: Anteile der drei Ecken des Dreiecks, aus dem der Punkt stammt.</summary>
        private struct Corner { public V3 Point, Normal, Share; }

        /// <param name="shoulderY">Hoehe der Schultergelenke.</param>
        /// <param name="shoulderX">Abstand der Schultergelenke von der Mitte.</param>
        /// <param name="bottom">Hoehe der Unterkante.</param>
        /// <param name="tie">Woran jeder Punkt der Weste am Oberteil haengt.</param>
        public static Shape Cut(IReadOnlyList<V3> points, IReadOnlyList<V3> normals, IReadOnlyList<int> triangles, float shoulderY, float shoulderX, float bottom, float wider, out VestTie tie)
        {
            tie = new VestTie(points, wider);
            var smooth = tie.Smooth(normals);
            var corners = points.Select((p, i) => new Corner { Point = p + smooth[i] * wider, Normal = smooth[i] }).ToList();
            float armpit = shoulderY - ArmpitBelow, chest = Math.Min(shoulderX + 0.035f, HalfWidth), strap = shoulderX - 0.015f;

            var torso = corners.Where(c => c.Point.Y > bottom && c.Point.Y < armpit && Math.Abs(c.Point.X) < chest).ToList();
            float middle = torso.Count == 0 ? 0 : (torso.Min(c => c.Point.Z) + torso.Max(c => c.Point.Z)) / 2;

            var shape = new Shape();
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                int before = shape.Points.Count;
                var whole = new List<Corner>();
                for (int i = 0; i < 3; i++)
                {
                    var c = corners[triangles[t + i]];
                    c.Share = new V3(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0);
                    whole.Add(c);
                }
                foreach (bool front in new[] { true, false })
                {
                    float face = front ? 1 : -1;
                    var half = Clip(whole, new V3(0, 0, -face), -face * middle);
                    // Unter den Achseln bis zur Seite, darueber nur so breit wie die Schulter.
                    var low = Clip(Clip(Sides(half, chest), new V3(0, -1, 0), -bottom), new V3(0, 1, 0), armpit);
                    Emit(shape, tie, low, front, shoulderY);
                    var high = Clip(Sides(half, strap), new V3(0, -1, 0), -armpit);
                    foreach (float side in new[] { 1f, -1f })
                    {
                        // Ausschnitt: y <= Tiefpunkt + Steigung * |x|, je Koerperhaelfte eine gerade Kante.
                        float steep = front ? 4f : 1.2f, lowest = shoulderY + (front ? -0.20f : 0.02f);
                        var part = Clip(high, new V3(-side, 0, 0), 0);
                        part = Clip(part, new V3(-side * steep, 1, 0), lowest);
                        Emit(shape, tie, Clip(part, new V3(0, 1, 0), shoulderY + Above), front, shoulderY);
                    }
                }
                for (int n = before; n < shape.Points.Count; n++) tie.Corners.Add((triangles[t], triangles[t + 1], triangles[t + 2]));
            }
            return shape;
        }

        private static List<Corner> Sides(List<Corner> polygon, float limit) => Clip(Clip(polygon, new V3(1, 0, 0), limit), new V3(-1, 0, 0), limit);

        /// <summary>Behaelt den Teil mit normal * p &lt;= limit.</summary>
        private static List<Corner> Clip(List<Corner> polygon, V3 normal, float limit)
        {
            var kept = new List<Corner>(polygon.Count + 1);
            for (int i = 0; i < polygon.Count; i++)
            {
                Corner a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                float da = normal.Dot(a.Point) - limit, db = normal.Dot(b.Point) - limit;
                if (da <= 0) kept.Add(a);
                if (da <= 0 == db <= 0) continue;
                float f = da / (da - db);
                kept.Add(new Corner { Point = a.Point + (b.Point - a.Point) * f, Normal = (a.Normal + (b.Normal - a.Normal) * f).Unit(), Share = a.Share + (b.Share - a.Share) * f });
            }
            return kept.Count < 3 ? new List<Corner>() : kept;
        }

        private static void Emit(Shape shape, VestTie tie, List<Corner> polygon, bool front, float shoulderY)
        {
            int first = shape.Points.Count;
            foreach (var c in polygon)
            {
                // Von vorne gesehen liegt seine rechte Seite links.
                float across = (front ? HalfWidth - c.Point.X : c.Point.X + HalfWidth) / (2 * HalfWidth);
                float up = (c.Point.Y - shoulderY + Below) / (Below + Above);
                across = Math.Max(0.002f, Math.Min(0.998f, across));
                up = Math.Max(0.002f, Math.Min(0.998f, up));
                tie.Shares.Add(c.Share);
                shape.Add(c.Point, c.Normal, ((front ? 0 : Atlas.VestWidth) + across * Atlas.VestWidth) / Atlas.Size, (Atlas.VestBottom + up * Atlas.VestHeight) / Atlas.Size);
            }
            for (int i = 1; i + 1 < polygon.Count; i++) shape.Triangles.AddRange(new[] { first, first + i, first + i + 1 });
        }
    }

    /// <summary>
    /// Laesst die Weste jeder Bewegung des Oberteils folgen. An eigenen Knochengewichten haengend, drueckte das Hemd beim Gehen durch.
    /// </summary>
    public sealed class VestTie
    {
        public readonly List<(int A, int B, int C)> Corners = new List<(int, int, int)>();
        public readonly List<V3> Shares = new List<V3>();
        private readonly int[] _seam;
        private readonly V3[] _sum;
        private readonly float _wider;

        /// <summary>An Naehten liegen mehrere Punkte aufeinander; mit gemeinsamer Richtung reisst die Weste dort nicht auf.</summary>
        internal VestTie(IReadOnlyList<V3> points, float wider)
        {
            _wider = wider;
            var known = new Dictionary<(int, int, int), int>();
            _seam = points.Select(p =>
            {
                var key = ((int)Math.Round(p.X * 2000), (int)Math.Round(p.Y * 2000), (int)Math.Round(p.Z * 2000));
                if (!known.TryGetValue(key, out int at)) known[key] = at = known.Count;
                return at;
            }).ToArray();
            _sum = new V3[known.Count];
        }

        internal V3[] Smooth(IReadOnlyList<V3> normals)
        {
            Array.Clear(_sum, 0, _sum.Length);
            for (int i = 0; i < _seam.Length; i++) _sum[_seam[i]] += normals[i];
            var smooth = new V3[_seam.Length];
            for (int i = 0; i < smooth.Length; i++) { var n = _sum[_seam[i]]; smooth[i] = n.Length < 0.1f ? normals[i].Unit() : n.Unit(); }
            return smooth;
        }

        /// <summary>Setzt die Punkte der Weste auf das Oberteil in seiner jetzigen Haltung.</summary>
        public void Follow(IReadOnlyList<V3> points, IReadOnlyList<V3> normals, V3[] outPoints, V3[] outNormals)
        {
            var smooth = Smooth(normals);
            for (int i = 0; i < Corners.Count; i++)
            {
                var (a, b, c) = Corners[i];
                var s = Shares[i];
                var n = smooth[a] * s.X + smooth[b] * s.Y + smooth[c] * s.Z;
                outPoints[i] = points[a] * s.X + points[b] * s.Y + points[c] * s.Z + n * _wider;
                outNormals[i] = n.Unit();
            }
        }
    }

    /// <summary>Klemmbrett: Blatt nach oben (y), Klemme vorne (z), Ursprung in der Mitte des Bretts.</summary>
    public static class Clipboard3D
    {
        public const float Width = 0.23f, Length = 0.32f, Thick = 0.006f;

        public static Shape Build()
        {
            var s = new Shape();
            Block(s, new V3(0, 0, 0), new V3(Width, Thick, Length), Atlas.WoodU);
            Block(s, new V3(0, Thick, Length / 2 - 0.02f), new V3(0.09f, 0.012f, 0.03f), Atlas.MetalU);
            // Das Blatt liegt knapp ueber dem Brett.
            float x = Width / 2 - 0.01f, near = -Length / 2 + 0.008f, far = Length / 2 - 0.022f, y = Thick / 2 + 0.0015f;
            float u = (float)Atlas.PaperWidth / Atlas.Size, v = (float)Atlas.PaperHeight / Atlas.Size;
            var up = new V3(0, 1, 0);
            int a = s.Add(new V3(-x, y, near), up, 0, 0), b = s.Add(new V3(-x, y, far), up, 0, v), c = s.Add(new V3(x, y, far), up, u, v), d = s.Add(new V3(x, y, near), up, u, 0);
            s.Triangles.AddRange(new[] { a, b, c, a, c, d });
            return s;
        }

        private static void Block(Shape s, V3 middle, V3 size, float u)
        {
            var axes = new[] { new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1) };
            float[] half = { size.X / 2, size.Y / 2, size.Z / 2 };
            for (int i = 0; i < 3; i++)
                foreach (float sign in new[] { 1f, -1f })
                {
                    V3 n = axes[i] * sign, p = axes[(i + 1) % 3], q = n.Cross(p);
                    V3 at = middle + n * half[i], along = p * half[(i + 1) % 3], side = q * half[(i + 2) % 3];
                    int a = s.Add(at - along - side, n, u, Atlas.PlainV);
                    s.Add(at + along - side, n, u, Atlas.PlainV); s.Add(at + along + side, n, u, Atlas.PlainV); s.Add(at - along + side, n, u, Atlas.PlainV);
                    s.Triangles.AddRange(new[] { a, a + 1, a + 2, a, a + 2, a + 3 });
                }
        }
    }
}

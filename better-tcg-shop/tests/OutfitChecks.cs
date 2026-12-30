using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using BetterTcgShop.Core;

static class OutfitChecks
{
    private const float ShoulderY = 1.42f, ShoulderX = 0.18f, Bottom = 0.92f;

    public static void Run(Action<bool, string> Is, string dir)
    {
        // Oberteil mit Aermeln: der Oberkoerper und zwei waagerecht ausgestreckte Arme.
        var shirt = Torso(ShoulderY, ShoulderX, Bottom, 0.02f);
        foreach (float side in new[] { 1f, -1f }) Sleeve(shirt, side);
        var vest = Vest.Cut(shirt.Points, shirt.Normals, shirt.Triangles, ShoulderY, ShoulderX, Bottom, 0.012f, out var tie);

        Is(vest.Triangles.Count > 900 && vest.Triangles.All(t => t >= 0 && t < vest.Points.Count), "Weste hat Flaechen");
        Is(vest.Points.All(p => Math.Abs(p.X) <= Vest.HalfWidth + 1e-4 && p.Y >= Bottom - 1e-4 && p.Y <= ShoulderY + Vest.Above + 1e-4), "Weste ohne Aermel");
        Is(vest.Points.Where(p => p.Y > ShoulderY - 0.169f).All(p => Math.Abs(p.X) <= ShoulderX), "Armloecher frei");
        Is(vest.Normals.All(n => Math.Abs(n.Length - 1) < 0.01), "Richtungen sind normiert");
        Is(vest.U.Concat(vest.V).All(x => x >= 0 && x <= 1) && vest.V.All(v => v >= Atlas.VestBottom / (float)Atlas.Size), "Weste bleibt in ihrem Teil der Textur");
        Is(!vest.Points.Where((p, i) => vest.U[i] < 0.5f && Math.Abs(p.X) < 0.02f).Any(p => p.Y > ShoulderY - 0.11f), "Vorne ist ein V-Ausschnitt");
        Is(vest.Points.Any(p => p.Z < -0.05f && Math.Abs(p.X) < 0.02f && p.Y > ShoulderY - 0.02f), "Der Ruecken geht bis zum Nacken");
        // Rueckseite: Von hinten gesehen liegt seine linke Seite links.
        var back = Enumerable.Range(0, vest.Points.Count).Where(i => vest.U[i] > 0.5f && vest.Points[i].Z < 0).ToList();
        Is(back.Count > 50 && back.All(i => Math.Abs((vest.U[i] - 0.75f) * 2 - vest.Points[i].X / (2 * Vest.HalfWidth)) < 0.01), "Rueckseite nicht gespiegelt");
        Outward(Is, vest, "Weste"); Outward(Is, Clipboard3D.Build(), "Klemmbrett");

        // Auch gebeugt und verdreht bleibt die Weste ueberall ueber dem Hemd.
        V3 Bend(V3 p) { double a = (p.Y - 1.1) * 1.2, c = Math.Cos(a), d = Math.Sin(a); return new V3((float)(p.X * c + p.Z * d), p.Y, (float)(p.Z * c - p.X * d + 0.3 * (p.Y - 0.9) * (p.Y - 0.9))); }
        V3[] at = new V3[vest.Points.Count], to = new V3[vest.Points.Count];
        tie.Follow(shirt.Points, shirt.Normals, at, to);
        Is(at.Select((p, i) => (p - vest.Points[i]).Length).Max() < 0.002, "In Ruhe liegt die Weste wie geschnitten");
        var bent = shirt.Points.Select(p => Bend(p)).ToList();
        var turned = shirt.Points.Select((p, i) => { V3 n = shirt.Normals[i], e = Bend(p + n * 0.001f) - Bend(p); return e.Unit(); }).ToList();
        tie.Follow(bent, turned, at, to);
        Is(at.Select((p, i) => { var (a, b, c) = tie.Corners[i]; var s = tie.Shares[i]; return (p - (bent[a] * s.X + bent[b] * s.Y + bent[c] * s.Z)).Dot(to[i]); }).Min() > 0.008, "Weste bleibt ueber dem Hemd");

        int bytes = 0;
        using (var z = new GZipStream(File.OpenRead(Path.Combine("mod", "kleidung.gz")), CompressionMode.Decompress)) { var b = new byte[1 << 16]; for (int n; (n = z.Read(b, 0, b.Length)) > 0;) bytes += n; }
        Is(bytes == Atlas.Size * Atlas.Size * 3, "Textur hat die erwartete Groesse");
        if (dir != null) File.WriteAllText(Path.Combine(dir, "kleidung.json"), "{\"shirt\":" + Json(shirt) + ",\"vest\":" + Json(vest) + ",\"board\":" + Json(Clipboard3D.Build()) + "}");
    }

    /// <summary>Die Vorderseiten der Dreiecke zeigen in Richtung der Normalen.</summary>
    private static void Outward(Action<bool, string> Is, Shape s, string name)
    {
        bool ok = true;
        for (int i = 0; i < s.Triangles.Count; i += 3)
        {
            V3 a = s.Points[s.Triangles[i]], n = (s.Points[s.Triangles[i + 1]] - a).Cross(s.Points[s.Triangles[i + 2]] - a);
            if (n.Length > 1e-7 && n.Unit().Dot(s.Normals[s.Triangles[i]]) < 0) ok = false;
        }
        Is(ok, name + " zeigt nach aussen");
    }

    /// <summary>Schlichter Oberkoerper als Oberteil.</summary>
    private static Shape Torso(float shoulderY, float shoulderX, float bottom, float z)
    {
        // Hoehe, halbe Breite, halbe Tiefe
        float tall = shoulderY - bottom;
        var rings = new[]
        {
            (Y: bottom - 0.05f, X: shoulderX, Z: 0.135f), (Y: bottom + tall * 0.3f, X: shoulderX * 0.93f, Z: 0.125f),
            (Y: bottom + tall * 0.65f, X: shoulderX * 1.05f, Z: 0.14f), (Y: shoulderY - 0.02f, X: shoulderX * 1.02f, Z: 0.125f),
            (Y: shoulderY + 0.045f, X: shoulderX * 0.75f, Z: 0.095f), (Y: shoulderY + 0.09f, X: shoulderX * 0.42f, Z: 0.07f),
        };
        const int around = 32;
        var s = new Shape();
        foreach (var r in rings)
            for (int i = 0; i < around; i++)
            {
                double a = 2 * Math.PI * i / around;
                float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
                s.Add(new V3(cos * r.X, r.Y, z + sin * r.Z), new V3(cos / r.X, 0, sin / r.Z).Unit(), 0, 0);
            }
        for (int r = 0; r + 1 < rings.Length; r++)
            for (int i = 0; i < around; i++)
            {
                int a = r * around + i, b = r * around + (i + 1) % around, c = a + around, d = b + around;
                s.Triangles.AddRange(new[] { a, c, b, b, c, d });
            }
        return s;
    }

    private static void Sleeve(Shape s, float side)
    {
        int first = s.Points.Count;
        foreach (float x in new[] { ShoulderX - 0.03f, ShoulderX + 0.25f })
            for (int i = 0; i < 16; i++)
            {
                double a = 2 * Math.PI * i / 16; var n = new V3(0, (float)Math.Cos(a), (float)Math.Sin(a));
                s.Add(new V3(side * x, ShoulderY - 0.01f, 0.02f) + n * 0.055f, n, 0, 0);
            }
        for (int i = 0; i < 16; i++)
        {
            int a = first + i, b = first + (i + 1) % 16, c = a + 16, d = b + 16;
            s.Triangles.AddRange(side > 0 ? new[] { a, b, c, b, d, c } : new[] { a, c, b, b, c, d });
        }
    }

    private static string Json(Shape s)
    {
        string F(System.Collections.Generic.IEnumerable<float> x) => "[" + string.Join(",", x.Select(v => v.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture))) + "]";
        return "{\"p\":" + F(s.Points.SelectMany(p => new[] { p.X, p.Y, p.Z })) + ",\"n\":" + F(s.Normals.SelectMany(p => new[] { p.X, p.Y, p.Z })) + ",\"uv\":" + F(s.U.SelectMany((u, i) => new[] { u, s.V[i] })) + ",\"i\":[" + string.Join(",", s.Triangles) + "]}";
    }
}

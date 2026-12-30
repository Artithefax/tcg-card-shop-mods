using System.Collections.Generic;
using System.Linq;

namespace BetterTcgShop.Core
{
    /// <summary>Alle Regalplaetze einer Ware, ueber alle Verkaufsregale zusammengezaehlt.</summary>
    public sealed class ShelfLine
    {
        public string Key, Name;
        /// <summary>Stueck im Regal, Plaetze insgesamt und Stueck im Lager.</summary>
        public int Filled, Max, Storage;
        public int Free => System.Math.Max(0, Max - Filled);
        /// <summary>Hoechstens ein Viertel voll.</summary>
        public bool IsLow => Filled * 4 <= Max;
    }

    public sealed class ShelfStock
    {
        /// <summary>Das Leerste zuerst.</summary>
        public readonly List<ShelfLine> Lines;
        /// <summary>Faecher, denen keine Ware zugeteilt ist. Wie viel hineinpasst, haengt von der Ware ab.</summary>
        public readonly int Unused;
        /// <summary>false, wenn das Spiel das Schild eines leeren Fachs entfernt. Dann ist nicht mehr zu erkennen, was dort lag.</summary>
        public readonly bool KeepsLabels;

        public ShelfStock(IEnumerable<ShelfLine> lines, int unused, bool keepsLabels = true)
        {
            Lines = lines.Where(l => l.Max > 0).OrderBy(l => (double)l.Filled / l.Max).ThenByDescending(l => l.Free).ThenBy(l => l.Name, System.StringComparer.Ordinal).ThenBy(l => l.Key, System.StringComparer.Ordinal).ToList();
            Unused = unused;
            KeepsLabels = keepsLabels;
        }

        public int Low => Lines.Count(l => l.IsLow);
        public int Free => Lines.Sum(l => l.Free);
        public int Max => Lines.Sum(l => l.Max);

        /// <summary>Gleich, solange sich nichts Sichtbares geaendert hat.</summary>
        public string Mark() => Unused + "|" + KeepsLabels + "|" + string.Join("|", Lines.Select(l => l.Key + ":" + l.Filled + ":" + l.Max + ":" + l.Storage));
    }
}

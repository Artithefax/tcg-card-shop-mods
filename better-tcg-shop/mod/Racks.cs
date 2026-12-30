using System;
using System.Collections.Generic;
using BetterTcgShop.Core;
using HarmonyLib;
using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>Kartons in den Lagerregalen. Eingelagert sind sie im Spiel nur Eintraege, keine Gegenstaende.</summary>
    internal static class Racks
    {
        private static readonly AccessTools.FieldRef<ShelfCompartment, List<StoredBoxRecord>> Records = AccessTools.FieldRefAccess<ShelfCompartment, List<StoredBoxRecord>>("m_StoredBoxRecordList");

        public static bool Usable(ShelfCompartment c) => c && c.GetWarehouseShelf() && c.GetWarehouseShelf().IsValidObject();

        public static List<StoredBox> Read()
        {
            var boxes = new List<StoredBox>();
            var max = new Dictionary<(EItemType, bool), int>();
            foreach (var c in RestockManager.GetWarehouseCompartmentList() ?? new List<ShelfCompartment>())
            {
                if (!Usable(c)) continue;
                for (int i = 0; i < c.GetStoredBoxRecordCount(); i++)
                {
                    var r = c.PeekStoredBoxRecord(i);
                    if (r.itemType == EItemType.None) continue;
                    if (!max.TryGetValue((r.itemType, r.isBigBox), out int m)) max[(r.itemType, r.isBigBox)] = m = MaxUnits(r.itemType, r.isBigBox);
                    boxes.Add(new StoredBox { Ware = r.itemType.ToString(), Place = c, Big = r.isBigBox, Units = r.amount, Max = m });
                }
            }
            return boxes;
        }

        /// <summary>
        /// Wie viel wirklich in den Karton passt. Beim Auspacken kuerzt das Spiel auf die Plaetze im Karton (ShelfCompartment.CalculatePositionList);
        /// weicht das von GetMaxItemCountInBox ab, gilt der kleinere Wert, sonst ginge Ware verloren.
        /// </summary>
        private static int MaxUnits(EItemType type, bool big)
        {
            var prefab = RestockManager.GetPackageBoxPrefab(big);
            var item = InventoryBase.GetItemData(type);
            if (!prefab || item == null) return 0;
            var box = prefab.m_ItemCompartment;
            Vector3 d = item.itemDimension;
            if (d.x <= 0 || d.y <= 0 || d.z <= 0) return 0;
            float z = item.isTallItem && box.m_AffectedByTallItem ? d.z * 2 : d.z;
            int places = Mathf.RoundToInt(box.m_SizeX / Mathf.Min(d.x, box.m_SizeX)) * Mathf.RoundToInt(box.m_SizeY / d.y) * Mathf.RoundToInt(box.m_SizeZ / z);
            return Math.Min(places, RestockManager.GetMaxItemCountInBox(type, big));
        }

        /// <summary>Legt um, was der Plan vorsieht. 0, wenn einer der Kartons inzwischen weg oder veraendert ist; dann bleibt alles, wie es war.</summary>
        public static int Apply(RepackMove move)
        {
            var a = (ShelfCompartment)move.From.Place;
            var b = (ShelfCompartment)move.To.Place;
            if (!Usable(a) || !Usable(b)) return 0;
            var from = Records(a);
            var to = Records(b);
            int i = from.FindLastIndex(r => Same(r, move.From));
            int j = -1;
            for (int k = 0; k < to.Count && j < 0; k++) if (Same(to[k], move.To) && !(a == b && k == i)) j = k;
            int n = move.Units;
            if (i < 0 || j < 0 || n <= 0) return 0;

            var giver = from[i];
            var taker = to[j];
            giver.amount -= n;
            taker.amount += n;
            from[i] = giver;
            to[j] = taker;
            Tidy(a);
            if (a != b) Tidy(b);
            return n;
        }

        private static bool Same(StoredBoxRecord r, StoredBox box) => r.itemType.ToString() == box.Ware && r.isBigBox == box.Big && r.amount == box.Units;

        /// <summary>Das Spiel haelt volle Kartons vorn und nimmt immer den letzten; ein leerer landet also hinten und faellt ueber die Spielmethode heraus.</summary>
        private static void Tidy(ShelfCompartment c)
        {
            var records = Records(c);
            records.Sort((x, y) => y.amount.CompareTo(x.amount));
            if (records.Count > 0 && records[records.Count - 1].amount <= 0) c.TryPopLastStoredBoxRecord(out _);
            c.SetPriceTagItemAmountText();
            StoredBoxVisualBatcher.MarkDirty(c);
        }
    }
}

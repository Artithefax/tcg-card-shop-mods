// Prueft mod/Racks.cs gegen Attrappen. Die Fachlogik ist aus ShelfCompartment 1.07 nachgebaut.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BetterTcgShop;
using BetterTcgShop.Core;
using UnityEngine;

public enum EItemType { None = -1, A, B }
public struct StoredBoxRecord { public EItemType itemType; public int amount; public bool isBigBox; }
public class ItemData { public Vector3 itemDimension; public bool isTallItem; }
public class WarehouseShelf { public bool Valid = true; public bool IsValidObject() => Valid; public static implicit operator bool(WarehouseShelf w) => w != null; }
public class InteractablePackagingBox_Item { public ShelfCompartment m_ItemCompartment; public static implicit operator bool(InteractablePackagingBox_Item b) => b != null; }
public static class StoredBoxVisualBatcher { public static void MarkDirty(ShelfCompartment c) { } }
public static class InventoryBase
{
    public static readonly Dictionary<EItemType, ItemData> Items = new Dictionary<EItemType, ItemData>();
    public static ItemData GetItemData(EItemType t) => Items[t];
}
public class ShelfCompartment
{
    private readonly List<StoredBoxRecord> m_StoredBoxRecordList = new List<StoredBoxRecord>();
    public int m_SizeX, m_SizeY, m_SizeZ, Amount; public bool m_AffectedByTallItem; public WarehouseShelf Shelf = new WarehouseShelf();
    public static implicit operator bool(ShelfCompartment c) => c != null;
    public WarehouseShelf GetWarehouseShelf() => Shelf;
    public int GetStoredBoxRecordCount() => m_StoredBoxRecordList.Count;
    public StoredBoxRecord PeekStoredBoxRecord(int i) => m_StoredBoxRecordList[i];
    public void SetPriceTagItemAmountText() { }
    public void Add(StoredBoxRecord r) { Amount++; m_StoredBoxRecordList.Add(r); m_StoredBoxRecordList.Sort((x, y) => y.amount.CompareTo(x.amount)); }
    public bool TryPopLastStoredBoxRecord(out StoredBoxRecord r) { r = default; if (m_StoredBoxRecordList.Count == 0) return false; int i = m_StoredBoxRecordList.Count - 1; r = m_StoredBoxRecordList[i]; m_StoredBoxRecordList.RemoveAt(i); Amount--; return true; }
}
public static class RestockManager
{
    public static List<ShelfCompartment> All = new List<ShelfCompartment>();
    public static readonly InteractablePackagingBox_Item Big = new InteractablePackagingBox_Item { m_ItemCompartment = new ShelfCompartment { m_SizeX = 4, m_SizeY = 8, m_SizeZ = 2 } }, Small = new InteractablePackagingBox_Item { m_ItemCompartment = new ShelfCompartment { m_SizeX = 4, m_SizeY = 8, m_SizeZ = 1 } };
    public static List<ShelfCompartment> GetWarehouseCompartmentList() => All;
    public static InteractablePackagingBox_Item GetPackageBoxPrefab(bool big) => big ? Big : Small;
    public static int GetMaxItemCountInBox(EItemType t, bool big) { var d = InventoryBase.GetItemData(t).itemDimension; return Mathf.RoundToInt(4 / d.x) * Mathf.RoundToInt(8 / d.y) * Mathf.RoundToInt((big ? 2 : 1) / d.z); }
}
namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; public Vector3(float a, float b, float c) { x = a; y = b; z = c; } }
    public static class Mathf { public static int RoundToInt(float f) => (int)Math.Round(f); public static float Min(float a, float b) => Math.Min(a, b); }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public delegate F FieldRef<T, F>(T o);
        public static FieldRef<T, F> FieldRefAccess<T, F>(string n) { var f = typeof(T).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance); return o => (F)f.GetValue(o); }
    }
}

static class RackChecks
{
    public static void Run(Random rng, Action<bool, string> check)
    {
        InventoryBase.Items[EItemType.A] = new ItemData { itemDimension = new Vector3(1, 1, 0.5f) };
        InventoryBase.Items[EItemType.B] = new ItemData { itemDimension = new Vector3(2, 2, 1) };
        for (int round = 0; round < 1500; round++)
        {
            RestockManager.All = new List<ShelfCompartment>();
            for (int i = 0; i < 6; i++)
            {
                var c = new ShelfCompartment(); var type = (EItemType)rng.Next(2); bool big = rng.Next(2) == 0; c.Shelf.Valid = rng.Next(6) > 0;
                for (int k = rng.Next(5); k > 0; k--) c.Add(new StoredBoxRecord { itemType = type, isBigBox = big, amount = rng.Next(1, RestockManager.GetMaxItemCountInBox(type, big) + 1) });
                RestockManager.All.Add(c);
            }
            IEnumerable<StoredBoxRecord> Records() => RestockManager.All.SelectMany(c => Enumerable.Range(0, c.GetStoredBoxRecordCount()).Select(c.PeekStoredBoxRecord));
            int Units(EItemType t) => Records().Where(r => r.itemType == t).Sum(r => r.amount);
            string Packed() => string.Join(",", RestockManager.All.Where(c => !c.Shelf.Valid).SelectMany(c => Enumerable.Range(0, c.GetStoredBoxRecordCount()).Select(i => c.PeekStoredBoxRecord(i).amount)));
            int a = Units(EItemType.A), b = Units(EItemType.B), steps = 0; string packed = Packed();
            for (RepackMove m; (m = Repacking.Next(Racks.Read())) != null; steps++)
            {
                check(steps < 100, "Umpacken endet");
                if (rng.Next(5) == 0)
                {
                    // Ein anderer Angestellter nimmt unterwegs einen Karton: umgepackt wird nur, wenn beide noch passen, und nie geht Ware verloren.
                    if (RestockManager.All[rng.Next(6)].TryPopLastStoredBoxRecord(out var gone)) { if (gone.itemType == EItemType.A) a -= gone.amount; else b -= gone.amount; }
                    packed = Packed();
                    Racks.Apply(m);
                }
                else check(Racks.Apply(m) > 0, "Schritt ausgefuehrt");
                check(Units(EItemType.A) == a && Units(EItemType.B) == b, "Keine Ware verloren");
                check(Records().All(r => r.amount > 0 && r.amount <= RestockManager.GetMaxItemCountInBox(r.itemType, r.isBigBox)) && RestockManager.All.All(c => c.Amount == c.GetStoredBoxRecordCount()), "Kartons gueltig");
            }
            check(packed == Packed(), "Eingepackte Regale bleiben unberuehrt");
            check(Racks.Read().GroupBy(x => x.Ware).All(g => g.Count(x => x.Partial) <= 1), "Hoechstens ein angebrochener je Ware");
        }
    }
}

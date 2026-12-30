using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using HarmonyLib;
using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>Kisten, die ausserhalb der Lagerregale stehen, und freie Faecher fuer sie.</summary>
    internal sealed class LooseBoxes
    {
        private const float ScanEvery = 2f, SkipFor = 120f;

        private static readonly AccessTools.FieldRef<ShelfCompartment, int> Reserved = AccessTools.FieldRefAccess<ShelfCompartment, int>("m_ReservedSlotCount");

        private readonly Resting<InteractablePackagingBox_Item> _resting = new Resting<InteractablePackagingBox_Item>();
        private readonly Dictionary<InteractablePackagingBox_Item, float> _skip = new Dictionary<InteractablePackagingBox_Item, float>();
        private float _scanIn;

        public int Count => _resting.Count;

        public void Clear() { _resting.Clear(); _skip.Clear(); _scanIn = 0; }

        /// <summary>Wohin er nicht kommt, versucht er es erst spaeter wieder.</summary>
        public void Skip(InteractablePackagingBox_Item box) { if (box) _skip[box] = Time.time + SkipFor; }

        public void Tick(float dt)
        {
            if ((_scanIn -= dt) > 0) return;
            _scanIn = ScanEvery;
            _resting.Update(Time.time, RestockManager.GetItemPackagingBoxList().Where(Takeable).Select(b =>
            {
                var p = b.transform.position;
                return (b, (double)p.x, (double)p.y, (double)p.z);
            }));
            foreach (var gone in _skip.Where(s => !s.Key || s.Value < Time.time).Select(s => s.Key).ToList()) _skip.Remove(gone);
        }

        /// <summary>Offene Kisten des Spielers, Ladung auf dem Lieferwagen und getragene Kisten sind tabu.</summary>
        public static bool Takeable(InteractablePackagingBox_Item box) =>
            box && !box.m_IsStored && box.IsValidObject() && box.CanPickup() && box.CanWorkerTakeBox() && box.m_ItemCompartment.GetItemType() != EItemType.None && box.m_ItemCompartment.GetItemCount() > 0;

        /// <summary>Die naechste Kiste, fuer die im Lager Platz ist. noRoom zaehlt die, fuer die keiner ist.</summary>
        public InteractablePackagingBox_Item Next(Vector3 from, out ShelfCompartment rack, out int noRoom)
        {
            rack = null;
            noRoom = 0;
            var wanted = new HashSet<InteractablePackagingBox_Item>(WorkerManager.GetWorkerList().Where(w => w && w.IsActive()).Select(w => w.GetCurrentItemBox()).Where(b => b));
            var racks = new Dictionary<(EItemType, bool), ShelfCompartment>();
            foreach (var box in _resting.Ready(Time.time).Where(b => Takeable(b) && !wanted.Contains(b) && !_skip.ContainsKey(b)).OrderBy(b => (b.transform.position - from).sqrMagnitude))
            {
                var kind = (box.m_ItemCompartment.GetItemType(), box.m_IsBigBox);
                if (!racks.TryGetValue(kind, out var free)) racks[kind] = free = RackFor(box);
                if (!free) { noRoom++; continue; }
                if (rack) continue;
                rack = free;
                _found = box;
            }
            return rack ? _found : null;
        }

        private InteractablePackagingBox_Item _found;

        /// <summary>Zuerst Faecher, die diese Ware auf dem Schild haben, sonst ein ganz freies Fach. Faecher mit fremdem Schild bleiben frei.</summary>
        public static ShelfCompartment RackFor(InteractablePackagingBox_Item box)
        {
            var type = box.m_ItemCompartment.GetItemType();
            var from = box.transform.position;
            ShelfCompartment Nearest(IEnumerable<ShelfCompartment> list) => list.OrderBy(c => (c.transform.position - from).sqrMagnitude).FirstOrDefault();
            var usable = (RestockManager.GetWarehouseCompartmentList() ?? new List<ShelfCompartment>()).Where(c => Racks.Usable(c) && c.m_CustomerStandLoc).ToList();
            return Nearest(usable.Where(c => c.GetItemType() == type && Fits(c, box.m_IsBigBox))) ?? Nearest(usable.Where(c => c.GetItemType() == EItemType.None && Empty(c)));
        }

        /// <summary>Passt die Kiste jetzt noch in das Fach?</summary>
        public static bool Accepts(ShelfCompartment c, InteractablePackagingBox_Item box) =>
            Racks.Usable(c) && (c.GetItemType() == box.m_ItemCompartment.GetItemType() ? Fits(c, box.m_IsBigBox) : c.GetItemType() == EItemType.None && Empty(c));

        // Ist schon eine Kiste in ein leeres Fach unterwegs, steht noch nicht fest, was dort hineinkommt.
        private static bool Empty(ShelfCompartment c) => c.GetItemCount() == 0 && Reserved(c) == 0;

        private static bool Fits(ShelfCompartment c, bool big) =>
            c.GetItemCount() == 0 ? Empty(c) && c.GetMaxBoxCount(big) > 0 : c.GetIsBigBox() == big && c.HasEnoughSlot();
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EntpackerFix
{
    /// <summary>
    /// Das Spiel verwendet Warenobjekte aus einem Vorrat (ItemSpawnManager) wieder. Landet ein Pack dort, während es noch
    /// im Automaten liegt, bekommt es beim nächsten Gebrauch einen anderen Typ (z. B. eine große Box) und blockiert den
    /// Automaten. Außerdem zerstört Pack Opener Utilities Packs, die schon wieder im Vorrat liegen; danach scheitert das
    /// Auspacken von Kartons im ganzen Laden.
    /// </summary>
    public sealed partial class EntpackerFixMod
    {
        private const int MaxFailures = 3;
        private const int MaxGuardReports = 10;

        private static AccessTools.FieldRef<InteractableAutoPackOpener, int> _opened;
        private static AccessTools.FieldRef<ItemSpawnManager, Stack<Item>> _free;
        private static readonly HashSet<EItemType> _unopenable = new HashSet<EItemType>();
        private static readonly Dictionary<InteractableAutoPackOpener, int> _failures = new Dictionary<InteractableAutoPackOpener, int>();
        private static int _guardReports;

        private struct Before { public int Stored; public int Opened; }

        private void PatchContents(Assembly plugin)
        {
            try
            {
                _opened = AccessTools.FieldRefAccess<InteractableAutoPackOpener, int>("m_PackOpenedCount");
                _free = AccessTools.FieldRefAccess<ItemSpawnManager, Stack<Item>>("m_FreeItems");
                Type engine = plugin.GetType("PackOpeningEngine");
                Hook(AccessTools.Method(plugin.GetType("MachineHelpers"), "GetStoredPackType"), nameof(BeforeStoredType), null);
                Hook(AccessTools.Method(engine, "FastOpenPack"), nameof(BeforeOpen), nameof(AfterOpen));
                Hook(AccessTools.Method(engine, "ConsumePackItem"), nameof(BeforeConsume), null);
                Hook(AccessTools.Method(typeof(ItemSpawnManager), "ReturnToPool"), nameof(BeforeReturn), null);
                Hook(AccessTools.Method(typeof(ItemSpawnManager), "GetOrCreateItem"), nameof(BeforeGet), null);
                Log.Info("Korrektur aktiv: Vertauschte Packs im Automaten werden ersetzt.");
            }
            catch (Exception ex)
            {
                Log.Error("Schutz für den Inhalt der Automaten konnte nicht vollständig angewendet werden", ex);
            }
        }

        private void Hook(MethodInfo target, string prefix, string postfix)
        {
            if (target == null) throw new MissingMethodException("Ziel für " + prefix + " nicht gefunden");
            Context.Harmony.Patch(target,
                new HarmonyMethod(typeof(EntpackerFixMod), prefix),
                postfix == null ? null : new HarmonyMethod(typeof(EntpackerFixMod), postfix));
        }

        private static bool CanOpen(Item item)
        {
            if (item == null) return false;
            EItemType type = item.GetItemType();
            return !_unopenable.Contains(type) && CSingleton<InteractionPlayerController>.Instance.IsCardPackType(type);
        }

        /// <summary>Ersetzt alles, was kein Pack ist, durch ein Pack der Sorte, die im Automaten am nächsten liegt.</summary>
        private static void RepairContents(InteractableAutoPackOpener machine)
        {
            List<Item> stored = machine.GetStoredItemList();
            if (stored == null || stored.Count == 0 || CanOpen(stored[0])) return;

            var openable = new bool[stored.Count];
            for (int i = 0; i < openable.Length; i++) openable[i] = CanOpen(stored[i]);
            var swapped = new List<string>();
            for (int i = 0; i < openable.Length; i++)
            {
                if (openable[i]) continue;
                int near = Nearest(openable, i);
                if (near < 0) return;
                EItemType type = stored[near].GetItemType();
                Item old = stored[i];
                swapped.Add((old == null ? "leer" : old.GetItemType().ToString()) + " -> " + type);
                stored[i] = MakePack(machine, type);
                // Hängt das alte Objekt noch im Automaten, gehört es nur ihm. Sonst steht es woanders im Laden und bleibt dort.
                if (old != null && (old.transform.parent == machine.m_PosInside || old.transform.parent == machine.m_Pos)) old.DisableItem();
            }
            // Jeder Fehlversuch hat mitgezählt; mehr als die freien Plätze können nicht geöffnet worden sein.
            int most = machine.m_MaxPackCount - stored.Count;
            if (most >= 0 && _opened(machine) > most) _opened(machine) = most;
            _log.Info("Automat " + machine.m_ObjectType + " repariert: " + string.Join(", ", swapped.ToArray()));
        }

        private static int Nearest(bool[] openable, int index)
        {
            for (int d = 1; d < openable.Length; d++)
            {
                if (index - d >= 0 && openable[index - d]) return index - d;
                if (index + d < openable.Length && openable[index + d]) return index + d;
            }
            return -1;
        }

        private static Item MakePack(InteractableAutoPackOpener machine, EItemType type)
        {
            ItemMeshData mesh = InventoryBase.GetItemMeshData(type);
            Item item = ItemSpawnManager.GetItem(machine.m_PosInside);
            item.SetMesh(mesh.mesh, mesh.material, type, mesh.meshSecondary, mesh.materialSecondary, mesh.materialList);
            item.gameObject.SetActive(false);
            return item;
        }

        private static void BeforeStoredType(InteractableAutoPackOpener __0)
        {
            if (__0 != null) RepairContents(__0);
        }

        private static void BeforeOpen(InteractableAutoPackOpener __0, out Before __state)
        {
            __state = default(Before);
            if (__0 == null) return;
            __state.Stored = __0.GetStoredItemList().Count;
            __state.Opened = _opened(__0);
        }

        // Ein Pack, das trotz Reparatur nicht aufgeht, darf den Automaten nicht blockieren; mit K hinge sonst das ganze Spiel.
        private static void AfterOpen(InteractableAutoPackOpener __0, Before __state)
        {
            if (__0 == null || __state.Stored == 0) return;
            List<Item> stored = __0.GetStoredItemList();
            if (stored.Count < __state.Stored) { _failures.Remove(__0); return; }

            _opened(__0) = __state.Opened;
            int failures;
            _failures.TryGetValue(__0, out failures);
            if (++failures < MaxFailures) { _failures[__0] = failures; return; }
            _failures.Remove(__0);

            Item front = stored[0];
            if (front == null) return;
            _unopenable.Add(front.GetItemType());
            _log.Warn("Pack lässt sich nicht öffnen: " + front.GetItemType());
            RepairContents(__0);
            if (stored[0] == front)
            {
                stored.RemoveAt(0);
                _log.Warn("Kein Ersatz gefunden, Pack aus dem Automaten genommen.");
            }
        }

        // Liegt das Pack schon wieder im Vorrat des Spiels, darf Pack Opener Utilities es nicht zerstören.
        private static bool BeforeConsume(Item __0)
        {
            return __0 == null || !IsFree(CSingleton<ItemSpawnManager>.Instance, __0);
        }

        private static bool BeforeReturn(ItemSpawnManager __instance, Item __0)
        {
            if (__0 == null) return false;
            string reason = null;
            if (__0.name == "VPack") return false; // Platzhalter von Pack Opener Utilities, hat keine Form.
            if (IsFree(__instance, __0)) reason = "liegt schon im Vorrat";
            else if (IsInMachine(__0)) reason = "liegt noch in einem Automaten";
            if (reason == null) return true;
            if (_guardReports++ < MaxGuardReports)
                _log.Warn("Rückgabe von " + __0.GetItemType() + " verhindert, " + reason + ". Auslöser:\n" + Environment.StackTrace);
            return false;
        }

        // Zerstörte Einträge und Ware, die inzwischen woanders steht, darf das Spiel nicht noch einmal ausgeben.
        private static void BeforeGet(ItemSpawnManager __instance)
        {
            Stack<Item> free = _free(__instance);
            while (free.Count > 0)
            {
                Item next = free.Peek();
                if (next != null && next.transform.parent == __instance.m_ItemParentGrp) return;
                free.Pop();
                if (next != null && _guardReports++ < MaxGuardReports)
                    _log.Warn("Vorrat enthielt benutzte Ware: " + next.GetItemType() + ", steht unter " + next.transform.parent);
            }
        }

        private static bool IsFree(ItemSpawnManager manager, Item item)
        {
            // Erst die billige Prüfung: Zurückgegebene Ware hängt immer am Vorratsknoten.
            if (item.transform.parent != manager.m_ItemParentGrp) return false;
            foreach (Item free in _free(manager))
                if (ReferenceEquals(free, item)) return true;
            return false;
        }

        private static bool IsInMachine(Item item)
        {
            List<InteractableAutoPackOpener> machines = ShelfManager.GetAutoPackOpenerList();
            for (int m = 0; m < machines.Count; m++)
            {
                if (machines[m] == null) continue;
                List<Item> stored = machines[m].GetStoredItemList();
                for (int i = 0; i < stored.Count; i++)
                    if (ReferenceEquals(stored[i], item)) return true;
            }
            return false;
        }
    }
}

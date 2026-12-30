using System;
using System.Collections.Generic;
using HarmonyLib;
using ShopLoader;

namespace TischFix
{
    /// <summary>
    /// Basement 1.1.9 und Build 1.0.11 filtern beide ShelfManager.m_PlayTableList, solange GetPlayTableToPlay läuft:
    /// Basement leert und füllt die Liste selbst, Build tauscht sie gegen eine andere aus. Beide räumen in derselben
    /// Reihenfolge auf, in der sie gefiltert haben. Basement füllt deshalb Builds Ersatzliste wieder auf, und Build
    /// setzt danach die noch gekürzte echte Liste ein. Die ausgelassenen Tische fehlen dann dauerhaft.
    /// Diese Mod merkt sich die Liste vor allen anderen und stellt sie nach allen anderen wieder her.
    /// </summary>
    public sealed class TischFixMod : Mod
    {
        private static ILog _log;
        private static bool _reported;

        public override void OnLoad()
        {
            _log = Log;
            Context.Harmony.Patch(AccessTools.Method(typeof(ShelfManager), nameof(ShelfManager.GetPlayTableToPlay)),
                prefix: new HarmonyMethod(typeof(TischFixMod), nameof(Remember)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(TischFixMod), nameof(Restore)) { priority = Priority.Last });
            _log.Info("Korrektur aktiv: Spieltische bleiben in der Liste des Spiels.");
        }

        private sealed class Before
        {
            public ShelfManager Shelves;
            public List<InteractablePlayTable> List;
            public InteractablePlayTable[] Tables;
        }

        private static void Remember(out Before __state)
        {
            __state = null;
            ShelfManager shelves = CSingleton<ShelfManager>.Instance;
            List<InteractablePlayTable> list = shelves.m_PlayTableList;
            if (list != null) __state = new Before { Shelves = shelves, List = list, Tables = list.ToArray() };
        }

        private static void Restore(Before __state)
        {
            if (__state == null) return;
            List<InteractablePlayTable> list = __state.List;
            __state.Shelves.m_PlayTableList = list;
            if (Same(list, __state.Tables)) return;

            int missing = __state.Tables.Length - list.Count;
            list.Clear();
            list.AddRange(__state.Tables);
            if (_reported) return;
            _reported = true;
            _log.Info("Spieltische zurückgeholt: " + missing + " von " + __state.Tables.Length + " wären verloren gegangen. Wird nur einmal gemeldet.");
        }

        private static bool Same(List<InteractablePlayTable> list, InteractablePlayTable[] tables)
        {
            if (list.Count != tables.Length) return false;
            for (int i = 0; i < tables.Length; i++)
                if (!ReferenceEquals(list[i], tables[i])) return false;
            return true;
        }
    }
}

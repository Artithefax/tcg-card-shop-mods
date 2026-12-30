using System;
using System.Reflection;
using HarmonyLib;
using ShopLoader;

namespace EntpackerFix
{
    /// <summary>
    /// "Pack Opener Utilities" überspringt InteractableAutoPackOpener.Update, solange ein Automat Packs öffnet.
    /// Dabei fällt auch InteractableObject.Update weg, und nur dort wird ein getragenes Möbelstück bewegt
    /// und geprüft, ob es abgestellt werden darf. Diese Mod holt genau diesen Aufruf nach.
    /// </summary>
    public sealed partial class EntpackerFixMod : Mod
    {
        private const string PluginType = "AutoPackOpenerOverhaul";
        private const string UpdatePrefix = "InteractableAutoPackOpener_Update_Prefix";

        private static ILog _log;
        private static Action<InteractableObject> _baseUpdate;
        private bool _done;
        private bool _missingReported;

        public override void OnLoad() { _log = Log; }

        public override void OnGameReady() { TryPatch(); }

        public override void OnSceneLoaded(string sceneName) { TryPatch(); }

        private void TryPatch()
        {
            if (_done) return;
            Assembly plugin = FindPlugin();
            if (plugin == null)
            {
                if (!_missingReported) Log.Warn("Pack Opener Utilities wurde nicht gefunden; die Korrektur ist nicht aktiv.");
                _missingReported = true;
                return;
            }
            _done = true;
            try
            {
                MethodInfo prefix = AccessTools.Method(plugin.GetType(PluginType), UpdatePrefix);
                if (prefix == null || prefix.ReturnType != typeof(bool))
                {
                    Log.Warn("Pack Opener Utilities " + plugin.GetName().Version + " ist anders aufgebaut als erwartet; die Korrektur bleibt aus.");
                    return;
                }
                // virtualCall: false, sonst landet der Aufruf wieder beim Update des Automaten.
                _baseUpdate = AccessTools.MethodDelegate<Action<InteractableObject>>(
                    AccessTools.Method(typeof(InteractableObject), "Update"), null, false);
                Context.Harmony.Patch(prefix, postfix: new HarmonyMethod(typeof(EntpackerFixMod), nameof(AfterPluginPrefix)));
                Log.Info("Korrektur aktiv: Automaten lassen sich auch beim Öffnen von Packs verschieben.");
            }
            catch (Exception ex)
            {
                Log.Error("Korrektur konnte nicht angewendet werden", ex);
                return;
            }

            PatchContents(plugin);
        }

        // Über den Typ suchen, nicht über den Dateinamen: Die Assembly heißt "Pack Opener Utilities", die Datei PackOpenerUtilities.dll.
        private static Assembly FindPlugin()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetType(PluginType, false) != null) return a;
            return null;
        }

        // __result == false heißt: Das Update des Spiels läuft in diesem Bild nicht.
        private static void AfterPluginPrefix(InteractableAutoPackOpener __0, bool __result)
        {
            if (__0 == null) return;
            if (!__result) _baseUpdate(__0);
            if (__0.GetIsProcessing()) RepairContents(__0);
        }
    }
}

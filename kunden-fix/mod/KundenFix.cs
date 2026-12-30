using System;
using HarmonyLib;
using ShopLoader;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KundenFix
{
    /// <summary>
    /// Auf dem PC nimmt CustomerManager.Awake die erste Kundin und den ersten Kunden aus dem Laden als Vorlage
    /// für alle später nachgelegten. Werden sie benutzt, bevor jemand nachgelegt wird, sind die Neuen Kopien samt
    /// Aussehen. Bei Nyxpaw kommt dazu, dass Unity Renderer.forceRenderingOff nicht mitkopiert: Die Kopie zeigt
    /// Nyxpaw und die eigentlich ausgeblendete Kleidung zugleich.
    /// Diese Mod legt gleich nach Awake unbenutzte Kopien zurück und nimmt diese als Vorlage.
    /// </summary>
    public sealed class KundenFixMod : Mod
    {
        private static ILog _log;

        public override void OnLoad()
        {
            _log = Log;
            Context.Harmony.Patch(AccessTools.Method(typeof(CustomerManager), "Awake"),
                postfix: new HarmonyMethod(typeof(KundenFixMod), nameof(AfterAwake)));
        }

        private static void AfterAwake(CustomerManager __instance)
        {
            try
            {
                // Bleibt ausgeschaltet, damit die Vorlagen weder laufen noch zu sehen sind.
                var holder = new GameObject("KundenFix_Vorlagen");
                holder.SetActive(false);
                // Nicht unter den CustomerManager: Das Spiel und andere Mods zählen dort die Kinder als Kunden.
                SceneManager.MoveGameObjectToScene(holder, __instance.gameObject.scene);

                bool female = Keep(ref __instance.m_CustomerFemalePrefab, holder.transform);
                bool male = Keep(ref __instance.m_CustomerPrefab, holder.transform);
                _log.Info("Saubere Vorlagen: Kundin " + (female ? "ja" : "nicht nötig") + ", Kunde " + (male ? "ja" : "nicht nötig"));
            }
            catch (Exception ex)
            {
                _log.Error("Vorlagen konnten nicht angelegt werden, Kunden entstehen wie bisher", ex);
            }
        }

        private static bool Keep(ref Customer source, Transform holder)
        {
            // Echte Prefabs gehören zu keiner Szene und werden nie benutzt.
            if (!source || !source.gameObject.scene.IsValid()) return false;
            if (source.m_CharacterCustom && source.m_CharacterCustom.m_HasInit)
            {
                _log.Warn(source.name + " ist schon angezogen und taugt nicht als Vorlage.");
                return false;
            }
            string name = source.name;
            Customer copy = UnityEngine.Object.Instantiate(source, holder);
            copy.name = name;
            source = copy;
            return true;
        }
    }
}

// Nachbau der drei beteiligten Teile. Filter und Aufräumen sind wie in Basement 1.1.9 und Build 1.0.11.
using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib;
public class InteractablePlayTable { public int Nr; public bool Dead; }
public class CSingleton<T> where T : new() { public static T Instance = new T(); }
public class ShelfManager {
  public List<InteractablePlayTable> m_PlayTableList = new List<InteractablePlayTable>();
  public static int Seen; public static bool Throw;
  [MethodImpl(MethodImplOptions.NoInlining)] public static InteractablePlayTable GetPlayTableToPlay(bool waiting) { Seen = CSingleton<ShelfManager>.Instance.m_PlayTableList.Count; if (Throw) throw new Exception("x"); return null; }
  public static int Highest() { return CSingleton<ShelfManager>.Instance.m_PlayTableList.Select(t => t.Nr).DefaultIfEmpty(0).Max(); }
}
namespace ShopLoader {
  public interface ILog { void Info(string s); }
  public class L : ILog { public void Info(string s) { Console.WriteLine("   log: " + s); } }
  public class Ctx { public Harmony Harmony = new Harmony("tischfix"); }
  public class Mod { public ILog Log = new L(); public Ctx Context = new Ctx(); public virtual void OnLoad() {} }
}
static class Basement {
  static void Prefix(out List<InteractablePlayTable> __state) { __state = null; var list = CSingleton<ShelfManager>.Instance.m_PlayTableList;
    if (!list.Any(t => t.Dead)) return; __state = new List<InteractablePlayTable>(list); list.Clear(); foreach (var t in __state) if (!t.Dead) list.Add(t); }
  static void Finalizer(List<InteractablePlayTable> __state) { if (__state != null) { var l = CSingleton<ShelfManager>.Instance.m_PlayTableList; l.Clear(); l.AddRange(__state); } }
}
static class Build {
  static readonly List<InteractablePlayTable> Buffer = new List<InteractablePlayTable>();
  static void Prefix(out List<InteractablePlayTable> __state) { var i = CSingleton<ShelfManager>.Instance; __state = i.m_PlayTableList; Buffer.Clear(); Buffer.AddRange(__state); i.m_PlayTableList = Buffer; }
  static void Finalizer(List<InteractablePlayTable> __state) { if (__state != null) CSingleton<ShelfManager>.Instance.m_PlayTableList = __state; }
}
static class P {
  static int bad;
  static void Check(string n, bool ok) { Console.WriteLine((ok ? "ok   " : "FEHLER ") + n); if (!ok) bad++; }
  static void Patch(Type t, string id) { var f = BindingFlags.Static | BindingFlags.NonPublic; new Harmony(id).Patch(typeof(ShelfManager).GetMethod("GetPlayTableToPlay"), prefix: new HarmonyMethod(t.GetMethod("Prefix", f)), finalizer: new HarmonyMethod(t.GetMethod("Finalizer", f))); }
  static List<InteractablePlayTable> Fill() { var l = Enumerable.Range(0, 22).Select(i => new InteractablePlayTable { Dead = i >= 2, Nr = i >= 18 && i < 21 ? i - 17 : 0 }).ToList(); CSingleton<ShelfManager>.Instance.m_PlayTableList = l; return l.ToList(); }
  static int Main() {
    Console.WriteLine("Harmony " + typeof(Harmony).Assembly.GetName().Version);
    var sm = CSingleton<ShelfManager>.Instance;
    Patch(typeof(Basement), "basement"); Fill(); ShelfManager.GetPlayTableToPlay(false); Check("nur Basement: 22 Tische bleiben", sm.m_PlayTableList.Count == 22);
    Patch(typeof(Build), "build"); Fill(); ShelfManager.GetPlayTableToPlay(false);
    Console.WriteLine("   ohne Fix: " + sm.m_PlayTableList.Count + " von 22 Tischen, nächste Nummer " + (ShelfManager.Highest() + 1));
    Check("Fehler nachgestellt: Tische weg, nächste Nummer 1", sm.m_PlayTableList.Count == 2 && ShelfManager.Highest() == 0);
    new TischFix.TischFixMod().OnLoad();
    var all = Fill(); var list = sm.m_PlayTableList; for (int i = 0; i < 5; i++) ShelfManager.GetPlayTableToPlay(false);
    Check("mit Fix: alle 22, gleiche Reihenfolge, gleiche Liste", sm.m_PlayTableList.SequenceEqual(all) && ReferenceEquals(list, sm.m_PlayTableList));
    Check("mit Fix: nächste Nummer 4", ShelfManager.Highest() + 1 == 4);
    Check("Filter für Kunden wirkt weiter", ShelfManager.Seen == 2);
    ShelfManager.Throw = true; try { ShelfManager.GetPlayTableToPlay(false); } catch {} Check("auch nach einer Ausnahme vollständig", sm.m_PlayTableList.SequenceEqual(all));
    return bad;
  }
}

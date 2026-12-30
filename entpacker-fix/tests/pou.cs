using HarmonyLib; using System.Collections.Generic;
public class AutoPackOpenerOverhaul{ public static void Go()=>Harmony.CreateAndPatchAll(typeof(AutoPackOpenerOverhaul));
 public static int K(InteractableAutoPackOpener m){ int n=0; var s=m.GetStoredItemList(); while(s.Count>0){ if(++n>1000) return -1; var t=MachineHelpers.GetStoredPackType(m); if(t==EItemType.None){ s.Clear(); break; } PackOpeningEngine.FastOpenPack(m,null,null,t);} return n; }
 [HarmonyPatch(typeof(InteractableAutoPackOpener),"Update")][HarmonyPrefix]
 private static bool InteractableAutoPackOpener_Update_Prefix(InteractableAutoPackOpener __instance){ if(__instance==null) return true; if(__instance.m_CurrentState!=1||!__instance.m_IsProcessing) return true; PackOpeningEngine.FastOpenPack(__instance,null,null,EItemType.A); return false; } }
internal static class MachineHelpers{ internal static EItemType GetStoredPackType(InteractableAutoPackOpener m){ var l=m.GetStoredItemList(); try{ return l.Count==0?EItemType.None:l[0].GetItemType(); }catch{ return EItemType.None; } } }
internal static class PackOpeningEngine{ internal static void FastOpenPack(InteractableAutoPackOpener machine,Dictionary<int,int> a,List<int> b,EItemType k){ var l=machine.GetStoredItemList(); if(l.Count==0) return; var i=l[0]; machine.Opened++; if(i.t==EItemType.Bad||i.t==EItemType.Liar) return; machine.RemoveItem(i); ConsumePackItem(i);} 
 private static void ConsumePackItem(Item i){ try{ i.dead=true; }catch{} } }

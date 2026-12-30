using System; using System.Reflection; using HarmonyLib;
class R{ static void Main(){ Assembly.LoadFrom("PackOpenerUtilities.dll"); var m=new EntpackerFix.EntpackerFixMod(); m.OnLoad(); m.OnGameReady();
 foreach(var x in Harmony.GetAllPatchedMethods()) Console.WriteLine("gepatcht: "+x.DeclaringType.Assembly.GetName().Name+" / "+x.DeclaringType+"."+x.Name+" post="+Harmony.GetPatchInfo(x).Postfixes.Count); } }

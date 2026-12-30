using System; class P{ static int f; static void C(string n,bool ok){ Console.WriteLine((ok?"ok   ":"FAIL ")+n); if(!ok) f++; }
static InteractableAutoPackOpener M(int st,bool mv){ var m=new InteractableAutoPackOpener{m_CurrentState=st,m_IsProcessing=st==1,moving=mv}; for(int i=0;i<9;i++) { var p=new Item(); p.transform.parent=m.m_PosInside; m.GetStoredItemList().Add(p); } ShelfManager.all.Add(m); return m; }
[HarmonyLib.HarmonyPatch(typeof(InteractableObject),"Update")] class Other{ public static int n; static void Postfix(){ n++; } }
static int Main(){ AutoPackOpenerOverhaul.Go(); new HarmonyLib.Harmony("o").CreateClassProcessor(typeof(Other)).Patch();
 var a=M(1,true); for(int i=0;i<4;i++) a.Tick(); var k0=M(1,false); k0.GetStoredItemList()[0].t=EItemType.Bad; C("ohne Fix ist K endlos",AutoPackOpenerOverhaul.K(k0)==-1); bool boom=false; try{ ItemSpawnManager.GetItem(null);}catch(NullReferenceException){boom=true;} C("ohne Fix toter Eintrag im Vorrat",boom);
 C("ohne Fix haengt der Automat",a.pos==0&&!a.valid);
 var mod=new EntpackerFix.EntpackerFixMod(); mod.OnLoad(); mod.OnGameReady(); mod.OnSceneLoaded("x");
 Other.n=0; a=M(1,true); for(int i=0;i<4;i++) a.Tick(); C("mit Fix bewegt er sich, abstellbar",a.pos==4&&a.valid); C("Packs laufen weiter",a.GetStoredItemList().Count==5); C("andere Patches auf der Basis greifen",Other.n==4); C("Spiel-Update bleibt uebersprungen",a.vanilla==0&&a.baseCalls==4);
 var b=M(0,true); for(int i=0;i<4;i++) b.Tick(); C("im Leerlauf nicht doppelt",b.pos==4&&b.vanilla==4&&b.baseCalls==4);
 var pool=ItemSpawnManager.Instance; var sh=new UnityEngine.Transform();
 var c=M(1,true); var L=c.GetStoredItemList(); c.Opened=900; var own=L[0]; own.t=EItemType.Bad; L[1].t=EItemType.B; var shared=L[4]; shared.t=EItemType.Bad; shared.transform.parent=sh;
 c.Tick(); c.Tick(); C("falsche Ware ersetzt, Automat laeuft",L.Count==8&&L.TrueForAll(x=>x.t!=EItemType.Bad)); C("geteiltes Objekt bleibt im Regal",shared.t==EItemType.Bad&&shared.transform.parent==sh&&!L.Contains(shared)); C("Zaehler korrigiert",c.Opened<=20);
 for(int i=0;i<8;i++) c.Tick(); C("laeuft bis leer",L.Count==0);
 var d=M(1,false); d.GetStoredItemList()[0].t=EItemType.Bad; C("K endet",AutoPackOpenerOverhaul.K(d)>0&&d.GetStoredItemList().Count==0);
 d=M(1,false); foreach(var x in d.GetStoredItemList()) x.t=EItemType.Bad; C("K endet, wenn nichts oeffenbar ist",AutoPackOpenerOverhaul.K(d)>0);
 d=M(1,false); foreach(var x in d.GetStoredItemList()) x.t=EItemType.Liar; C("K endet, wenn Oeffnen scheitert",AutoPackOpenerOverhaul.K(d)>0);
 bool ok=true; int f0=pool.Free; var seen=new System.Collections.Generic.HashSet<Item>(); try{ for(int i=0;i<f0+5;i++) ok&=seen.Add(ItemSpawnManager.GetItem(sh)); }catch(NullReferenceException){ok=false;} C("Vorrat gesund, nichts doppelt ("+f0+")",ok&&f0>5);
 var u=ItemSpawnManager.GetItem(sh); u.DisableItem(); int n1=pool.Free; u.DisableItem(); C("doppelte Rueckgabe verhindert",pool.Free==n1);
 u.transform.parent=sh; C("benutzte Ware wird nicht ausgegeben",ItemSpawnManager.GetItem(sh)!=u);
 var v=new Item{name="VPack"}; n1=pool.Free; v.DisableItem(); C("VPack bleibt draussen",pool.Free==n1);
 d=M(1,false); n1=pool.Free; d.GetStoredItemList()[3].DisableItem(); C("Pack im Automaten kommt nicht in den Vorrat",pool.Free==n1);
 return f; } }

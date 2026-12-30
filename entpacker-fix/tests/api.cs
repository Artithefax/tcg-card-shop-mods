using System; using HarmonyLib;
namespace ShopLoader{ public interface ILog{ void Debug(string m); void Info(string m); void Warn(string m); void Error(string m); void Error(string m,Exception e);}
public class L:ILog{ public void Debug(string m){} public void Info(string m)=>Console.WriteLine("INFO "+m); public void Warn(string m)=>Console.WriteLine("WARN "+m); public void Error(string m)=>Console.WriteLine("ERR "+m); public void Error(string m,Exception e)=>Console.WriteLine("ERR "+m+e);}
public sealed class ModContext{ public ILog Log{get;}=new L(); public Harmony Harmony{get;}=new Harmony("x"); }
public abstract class Mod{ public ModContext Context{get;set;}=new ModContext(); protected ILog Log=>Context.Log; public virtual void OnLoad(){} public virtual void OnGameReady(){} public virtual void OnSceneLoaded(string s){} public virtual void OnUpdate(){} public virtual void OnGUI(){} public virtual void OnGameSaved(){} public virtual void OnQuit(){} } }

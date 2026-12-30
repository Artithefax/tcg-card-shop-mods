using System.Collections.Generic; using UnityEngine;
public enum EItemType{None=-1,A,B,Bad,Liar} public enum EObjectType{X}
public class CSingleton<T>:MonoBehaviour where T:MonoBehaviour,new(){ static T i; public static T Instance=>i??(i=new T()); }
public class Item:MonoBehaviour{ public EItemType t; public EItemType GetItemType()=>t; public void DisableItem()=>ItemSpawnManager.DisableItem(this);
 public void SetMesh(Mesh a,Material b,EItemType c,Mesh d,Material e,List<Material> f=null){ t=c; } }
public class ItemMeshData{ public Mesh mesh,meshSecondary; public Material material,materialSecondary; public List<Material> materialList; }
public class InventoryBase:MonoBehaviour{ public static ItemMeshData GetItemMeshData(EItemType t)=>new ItemMeshData(); }
public class InteractionPlayerController:CSingleton<InteractionPlayerController>{ public bool IsCardPackType(EItemType t)=>t!=EItemType.Bad&&t!=EItemType.None; }
public class ItemSpawnManager:CSingleton<ItemSpawnManager>{ public Transform m_ItemParentGrp=new Transform(); private Stack<Item> m_FreeItems=new Stack<Item>(); public int Free=>m_FreeItems.Count;
 public static Item GetItem(Transform p){ var i=Instance.GetOrCreateItem(); i.transform.parent=p; return i; }
 private Item GetOrCreateItem(){ var i=m_FreeItems.Count>0?m_FreeItems.Pop():new Item(); if(i.dead) throw new System.NullReferenceException("toter Eintrag"); i.gameObject.SetActive(true); return i; }
 public static void DisableItem(Item i)=>Instance.ReturnToPool(i); private void ReturnToPool(Item i){ i.transform.parent=m_ItemParentGrp; i.gameObject.SetActive(false); m_FreeItems.Push(i); } }
public class ShelfManager:CSingleton<ShelfManager>{ public static List<InteractableAutoPackOpener> all=new List<InteractableAutoPackOpener>(); public static List<InteractableAutoPackOpener> GetAutoPackOpenerList()=>all; }
public class InteractableObject:MonoBehaviour{ public EObjectType m_ObjectType; public float pos; public bool moving, valid; public int baseCalls;
 protected virtual void Update(){ baseCalls++; if(moving){ pos+=1; valid=pos>=3; } } }
public class InteractableAutoPackOpener:InteractableObject{ public int m_CurrentState,m_MaxPackCount=20; public bool m_IsProcessing; public int vanilla; private int m_PackOpenedCount; public int Opened{get=>m_PackOpenedCount;set=>m_PackOpenedCount=value;} public Transform m_PosInside=new Transform(),m_Pos=new Transform(); List<Item> l=new List<Item>(); public List<Item> GetStoredItemList()=>l; public bool GetIsProcessing()=>m_IsProcessing;
 public void RemoveItem(Item i){ l.Remove(i); i.DisableItem(); }
 protected override void Update(){ base.Update(); vanilla++; } public void Tick(){ Update(); } }

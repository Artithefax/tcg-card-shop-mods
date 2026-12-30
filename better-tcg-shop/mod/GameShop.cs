using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BetterTcgShop.Core;
using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>
    /// Bestellungen, Bestand und Preise aus dem Spiel.
    /// Alle Waren laufen ueber den Restock-Index des Spiels. Der Enhanced Prefab Loader haengt Mod-Waren hinter die des Grundspiels,
    /// aber nur in den Methoden des Spiels selbst; deshalb wird hier nie direkt auf die Listen zugegriffen.
    /// </summary>
    internal sealed class GameShop : IShop, IWares
    {
        private const float Refresh = 2f;
        private const string BaseGame = "Grundspiel";

        private sealed class GameProduct : Product { public int Index; public EItemType Type; }
        private sealed class GameWare : Ware { public EItemType Type; }

        private readonly Action<string> _warn;
        private readonly Dictionary<string, Product> _byKey = new Dictionary<string, Product>();
        private readonly Dictionary<EItemType, string> _shopNames = new Dictionary<EItemType, string>();
        private List<Product> _products = new List<Product>();
        private List<Ware> _wares = new List<Ware>();
        private float _readAt = -100;
        private bool _eplWarned, _iconWarned;

        public GameShop(Action<string> warn) { _warn = warn; }

        public IReadOnlyList<Product> Products { get { Read(); return _products; } }
        public IReadOnlyList<Ware> Wares { get { Read(); return _wares; } }
        public Product Find(string key) { Read(); return _byKey.TryGetValue(key, out var p) ? p : null; }
        public double Money => CPlayerData.m_CoinAmountDouble;
        public double CurrencyRate => GameInstance.GetCurrencyConversionRate();

        public void Invalidate() => _readAt = -100;

        // ---------- Lesen ----------

        private void Read()
        {
            if (Time.unscaledTime - _readAt < Refresh) return;
            _readAt = Time.unscaledTime;
            var products = new List<Product>();
            _byKey.Clear();
            foreach (var (index, data) in Restocks())
            {
                if (!CPlayerData.GetIsItemLicenseUnlocked(index)) continue;
                var item = InventoryBase.GetItemData(data.itemType);
                if (item == null) continue;
                int units = RestockManager.GetMaxItemCountInBox(data.itemType, data.isBigBox);
                if (units <= 0) continue;
                var p = new GameProduct
                {
                    Index = index, Type = data.itemType, Key = KeyOf(data), WareKey = data.itemType.ToString(), Name = item.GetName() + " (" + units + ")", Source = ShopName(data.itemType),
                    UnitsPerBox = units, Price = CPlayerData.GetItemCost(data.itemType) * (float)units, Unlocked = true
                };
                if (_byKey.ContainsKey(p.Key)) continue;
                _byKey[p.Key] = p;
                products.Add(p);
            }
            _products = products;
            ReadStock();
        }

        private static string KeyOf(RestockData d) => d.itemType + (d.isBigBox ? ":gross" : ":klein");

        /// <summary>Erst die Waren des Grundspiels, dann die angehaengten, bis das Spiel keine mehr liefert.</summary>
        private static IEnumerable<(int, RestockData)> Restocks()
        {
            int own = CSingleton<InventoryBase>.Instance.m_StockItemData_SO.m_RestockDataList.Count;
            for (int i = 0; i < 100000; i++)
            {
                RestockData d;
                try { d = InventoryBase.GetRestockData(i); }
                catch (ArgumentOutOfRangeException) { yield break; }
                bool empty = d == null || (string.IsNullOrEmpty(d.name) && d.itemType == default(EItemType));
                if (empty && i >= own) yield break;
                if (!empty && d.itemType != EItemType.None) yield return (i, d);
            }
        }

        private void ReadStock()
        {
            var shelf = new Dictionary<EItemType, int>();
            var storage = new Dictionary<EItemType, int>();
            void Add(Dictionary<EItemType, int> to, EItemType type, int n)
            {
                if (type == EItemType.None || n <= 0) return;
                to.TryGetValue(type, out int old);
                to[type] = old + n;
            }
            foreach (var s in ShelfManager.GetShelfList())
                if (s) foreach (var c in s.GetItemCompartmentList()) if (c) Add(shelf, c.GetItemType(), c.GetItemCount());
            foreach (var s in ShelfManager.GetCardItemCombiShelfList())
                if (s) foreach (var c in s.GetItemCompartmentList()) if (c) Add(shelf, c.GetItemType(), c.GetItemCount());

            // Eingelagerte Kartons sind entweder nur Eintraege im Lagerregal oder echte Kartons; letztere stehen alle in der Kartonliste.
            foreach (var c in RestockManager.GetWarehouseCompartmentList() ?? new List<ShelfCompartment>())
                if (c) for (int i = 0; i < c.GetStoredBoxRecordCount(); i++) { var r = c.PeekStoredBoxRecord(i); Add(storage, r.itemType, r.amount); }
            foreach (var b in RestockManager.GetItemPackagingBoxList())
                if (b && b.m_ItemCompartment) Add(storage, b.GetItemType(), b.m_ItemCompartment.GetItemCount());
            // Bezahlt, aber noch nicht abgestellt.
            var waiting = CPlayerData.m_SpawnBoxRestockIndexWaitingList;
            var counts = CPlayerData.m_SpawnBoxItemCountWaitingList;
            for (int i = 0; i < Math.Min(waiting.Count, counts.Count); i++)
            {
                var d = InventoryBase.GetRestockData(waiting[i]);
                if (d != null && d.itemType != EItemType.None) Add(storage, d.itemType, counts[i] * RestockManager.GetMaxItemCountInBox(d.itemType, d.isBigBox));
            }

            var orderKeys = new Dictionary<EItemType, string>();
            foreach (GameProduct p in _products) if (!orderKeys.ContainsKey(p.Type)) orderKeys[p.Type] = p.Key;
            var wares = new List<Ware>();
            foreach (var type in orderKeys.Keys.Concat(shelf.Keys).Concat(storage.Keys).Distinct())
            {
                var item = InventoryBase.GetItemData(type);
                if (item == null) continue;
                shelf.TryGetValue(type, out int onShelf);
                storage.TryGetValue(type, out int stored);
                orderKeys.TryGetValue(type, out string key);
                wares.Add(new GameWare
                {
                    Type = type, Key = type.ToString(), Name = item.GetName(), Shelf = onShelf, Storage = stored, OrderKey = key,
                    SalePrice = CPlayerData.GetItemPrice(type), MarketPrice = CPlayerData.GetItemMarketPrice(type), Cost = UnitCost(type)
                });
            }
            _wares = wares;
        }

        /// <summary>Setzt das Bild einer Ware. Bilder von Mod-Waren laedt der Enhanced Prefab Loader erst bei Bedarf. false, wenn es keins gibt.</summary>
        public bool ShowIcon(string key, UnityEngine.UI.Image image)
        {
            // Solange nichts geladen ist, bleibt die Flaeche weiss.
            image.sprite = null;
            // Erst im letzten Stand suchen: Die Tafel zeichnet oft, und Neulesen kostet Zeit.
            if (!((_wares.FirstOrDefault(w => w.Key == key) ?? Wares.FirstOrDefault(w => w.Key == key)) is GameWare ware)) return false;
            try
            {
                if (Epl.Ready && Epl.ShowIcon(ware.Type, image)) return true;
            }
            catch (Exception e)
            {
                if (!_iconWarned) _warn("Bilder des Enhanced Prefab Loader nicht lesbar: " + (e.InnerException ?? e).Message);
                _iconWarned = true;
            }
            image.sprite = InventoryBase.GetItemData(ware.Type)?.icon;
            return image.sprite;
        }

        /// <summary>Durchschnittlicher Einkaufspreis, sonst der heutige.</summary>
        public static float UnitCost(EItemType type)
        {
            float unit = CPlayerData.GetAverageItemCost(type);
            return unit > 0 ? unit : CPlayerData.GetItemCost(type);
        }

        /// <summary>Name der Bestell-App, aus der eine Mod-Ware stammt. Ohne Enhanced Prefab Loader ist alles Grundspiel.</summary>
        private string ShopName(EItemType type)
        {
            if (_shopNames.TryGetValue(type, out var name)) return name;
            name = BaseGame;
            try
            {
                // Solange er noch laedt, nichts merken.
                if (Epl.Present && !Epl.Ready) return name;
                if (Epl.Ready) name = Epl.ShopName(type) ?? BaseGame;
            }
            catch (Exception e)
            {
                if (!_eplWarned) _warn("Shopnamen des Enhanced Prefab Loader nicht lesbar: " + (e.InnerException ?? e).Message);
                _eplWarned = true;
            }
            return _shopNames[type] = name;
        }

        /// <summary>Name und Kartonschluessel der Ware eines Preisschilds. Die Schluessel gibt es auch, wenn eine Groesse nicht bestellbar ist.</summary>
        public static void Describe(EItemType type, out string name, out string small, out string big)
        {
            name = InventoryBase.GetItemData(type)?.GetName() ?? type.ToString();
            small = type + ":klein";
            big = type + ":gross";
        }

        /// <summary>Platz wie im Scanner des Spiels: nur Faecher, deren Schild diese Ware zeigt, keine eingepackten Regale.</summary>
        public Room SpaceFor(EItemType type)
        {
            Read();
            var space = new Room();
            void Shelf(IEnumerable<ShelfCompartment> compartments)
            {
                foreach (var c in compartments)
                    if (c && c.GetItemType() == type) { space.Shelf += c.GetItemCount(); space.ShelfMax += c.GetMaxItemCount(); }
            }
            foreach (var s in ShelfManager.GetShelfList()) if (s && s.IsValidObject() && !s.m_ItemNotForSale) Shelf(s.GetItemCompartmentList());
            foreach (var s in ShelfManager.GetCardItemCombiShelfList()) if (s && s.IsValidObject() && !s.m_ItemNotForSale) Shelf(s.GetItemCompartmentList());
            int perSmall = RestockManager.GetMaxItemCountInBox(type, false), perBig = RestockManager.GetMaxItemCountInBox(type, true);
            foreach (var w in CSingleton<ShelfManager>.Instance.m_WarehouseShelfList)
            {
                if (!w || !w.IsValidObject()) continue;
                foreach (var storage in w.GetStorageCompartmentList())
                {
                    var c = storage ? storage.GetShelfCompartment() : null;
                    if (!c || c.GetItemType() != type) continue;
                    space.AddStorage(c.GetItemCount(), c.GetTotalStoredItemAmount(), c.GetIsBigBox(), c.GetMaxBoxCount(false), c.GetMaxBoxCount(true), perSmall, perBig);
                }
            }
            var ware = _wares.FirstOrDefault(x => ((GameWare)x).Type == type);
            if (ware != null) space.Loose = Math.Max(0, ware.Storage - space.Stored);
            return space;
        }

        /// <summary>Plaetze aller Waren in den Verkaufsregalen, gezaehlt wie in SpaceFor. Die Regale immer frisch, das Lager hoechstens 10 Sekunden alt.</summary>
        public ShelfStock Shelves()
        {
            if (Time.unscaledTime - _readAt > 10) Read();
            var lines = new Dictionary<EItemType, ShelfLine>();
            int unused = 0;
            void Count(IEnumerable<ShelfCompartment> compartments)
            {
                foreach (var c in compartments)
                {
                    if (!c) continue;
                    var type = c.GetItemType();
                    if (type == EItemType.None) { unused++; continue; }
                    if (!lines.TryGetValue(type, out var l)) lines[type] = l = new ShelfLine { Key = type.ToString(), Name = InventoryBase.GetItemData(type)?.GetName() ?? type.ToString() };
                    l.Filled += c.GetItemCount();
                    l.Max += c.GetMaxItemCount();
                }
            }
            foreach (var s in ShelfManager.GetShelfList()) if (s && s.IsValidObject() && !s.m_ItemNotForSale) Count(s.GetItemCompartmentList());
            foreach (var s in ShelfManager.GetCardItemCombiShelfList()) if (s && s.IsValidObject() && !s.m_ItemNotForSale) Count(s.GetItemCompartmentList());
            foreach (var w in _wares) if (lines.TryGetValue(((GameWare)w).Type, out var l)) l.Storage = w.Storage;
            return new ShelfStock(lines.Values, unused, CGameManager.m_Instance.m_LockItemLabel);
        }

        // ---------- Schreiben ----------

        public void SetPrice(Ware ware, double price)
        {
            CPlayerData.SetItemPrice(((GameWare)ware).Type, (float)price);
            ware.SalePrice = CPlayerData.GetItemPrice(((GameWare)ware).Type);
        }

        /// <summary>Wie RestockItemCheckoutScreen.UpdateData.</summary>
        public double DeliveryFee(IReadOnlyList<KeyValuePair<Product, int>> items)
        {
            int boxes = items.Sum(i => i.Value);
            return boxes == 0 ? 0 : Mathf.Clamp(10 * boxes / 5, 5, 1000);
        }

        /// <summary>Spiegelt OnPressConfirmCheckout und EvaluateCartCheckout, nur ohne den Warenkorb der Handy-Seite.</summary>
        public bool Order(IReadOnlyList<KeyValuePair<Product, int>> items, double total, out string problem)
        {
            problem = null;
            foreach (var i in items)
            {
                var p = (GameProduct)i.Key;
                var d = InventoryBase.GetRestockData(p.Index);
                if (d == null || KeyOf(d) != p.Key) { problem = p.Name + " hat sich geändert, bitte noch einmal versuchen."; Invalidate(); return false; }
            }
            foreach (var i in items)
            {
                var p = (GameProduct)i.Key;
                int units = p.UnitsPerBox * i.Value;
                float unit = CPlayerData.GetItemCost(p.Type);
                CPlayerData.UpdateAverageItemCost(p.Type, units, unit);
                PriceChangeManager.AddTransaction(-units * unit, ETransactionType.Restock, (int)p.Type, units);
            }
            PriceChangeManager.AddTransaction(-(float)DeliveryFee(items), ETransactionType.RestockDeliveryFee, 0);

            float cost = (float)total;
            CEventManager.QueueEvent(new CEventPlayer_ReduceCoin(cost));
            CPlayerData.m_GameReportDataCollect.supplyCost -= cost;
            CPlayerData.m_GameReportDataCollectPermanent.supplyCost -= cost;
            int boxes = 0;
            foreach (var i in items)
            {
                RestockManager.SpawnPackageBoxItemMultipleFrame(((GameProduct)i.Key).Index, i.Value);
                boxes += i.Value;
            }
            var shelves = CSingleton<ShelfManager>.Instance;
            shelves.StartCoroutine(SaveLater(shelves));
            CEventManager.QueueEvent(new CEventPlayer_AddShopExp(boxes * 5));
            TutorialManager.AddTaskValue(ETutorialTaskCondition.RestockItem, boxes);
            SoundManager.PlayAudio("SFX_CustomerBuy", 0.6f);
            Invalidate();
            return true;
        }

        private static IEnumerator SaveLater(ShelfManager shelves)
        {
            yield return new WaitForSeconds(1f);
            shelves.SaveInteractableObjectData();
        }

        /// <summary>Oeffentliche API des Enhanced Prefab Loader, per Reflection, damit die Mod auch ohne ihn laeuft.</summary>
        private static class Epl
        {
            private static readonly Type Root = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "EnhancedPrefabLoader.API")?.GetType("EnhancedPrefabLoader.API.Epl");
            private static readonly PropertyInfo Available = Root?.GetProperty("IsAvailable");
            private static object _shops;
            private static MethodInfo _info;

            public static bool Present => Available != null;
            public static bool Ready => Present && (bool)Available.GetValue(null) && (bool)ApiType.GetProperty("IsBundleLoadingComplete").GetValue(Api);
            private static Type ApiType => Root.Assembly.GetType("EnhancedPrefabLoader.API.IEplApi", true);
            private static object Api => Root.GetProperty("Api").GetValue(null);

            private static object _items;
            private static MethodInfo _icon, _show, _cancel;

            /// <summary>false, wenn die Ware nicht aus einer Mod stammt.</summary>
            public static bool ShowIcon(EItemType type, UnityEngine.UI.Image image)
            {
                if (_show == null)
                {
                    var assetsProp = ApiType.GetProperty("Assets");
                    var itemsProp = assetsProp.PropertyType.GetProperty("Items");
                    _items = itemsProp.GetValue(assetsProp.GetValue(Api));
                    _icon = itemsProp.PropertyType.GetMethod("GetIcon", new[] { typeof(EItemType) });
                    var tools = Root.Assembly.GetType("EnhancedPrefabLoader.API.Extensions.StreamingAssetExtensions", true);
                    _cancel = tools.GetMethod("CancelPendingSpriteAsync");
                    _show = tools.GetMethod("SetSpriteAsync");
                }
                var icon = _icon.Invoke(_items, new object[] { type });
                // Auch ohne neues Bild: Ein noch ladendes altes darf hier nicht mehr auftauchen.
                _cancel.Invoke(null, new object[] { image });
                if (icon == null) return false;
                _show.Invoke(null, new[] { image, icon });
                return true;
            }

            public static string ShopName(EItemType type)
            {
                if (_info == null)
                {
                    var api = Api;
                    var assetsProp = ApiType.GetProperty("Assets");
                    var assets = assetsProp.GetValue(api);
                    var shopsProp = assetsProp.PropertyType.GetProperty("Shops");
                    _shops = shopsProp.GetValue(assets);
                    _info = shopsProp.PropertyType.GetMethod("GetShopInfoFor", new[] { typeof(EItemType) });
                }
                var info = _info.Invoke(_shops, new object[] { type });
                var name = info?.GetType().GetProperty("AppDisplayName").GetValue(info) as string;
                return string.IsNullOrEmpty(name) ? null : name;
            }
        }
    }
}

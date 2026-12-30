using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BetterTcgShop.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterTcgShop
{
    /// <summary>
    /// Tafeln und Lager Chef in den Apps des Tablets: "Furniture" zeichnet Furniture Overhaul, "Hiring" zeichnet QOL ShopOS. Beide haben dafuer
    /// keine passende Schnittstelle, deshalb per Reflection und Harmony. Fehlt eine Mod oder aendert sie sich, fehlt nur der Eintrag dort.
    /// Der Katalog des Spiels bleibt unberuehrt, damit nichts davon in den Spielstand geraet.
    /// </summary>
    internal sealed class GameApps
    {
        internal sealed class Offer
        {
            public EObjectType Type;
            public string Name, Description;
            public Sprite Icon;
            public Func<bool> Hung;
            public Action Hang;
        }

        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const float ConfirmFor = 4f;
        private static GameApps _me;

        private readonly Action<string> _info;
        private readonly Action<string, Exception> _error;
        private readonly Offer[] _offers;
        private readonly Purchaser _chef;
        private readonly Sprite _face;
        private readonly Func<double, string> _money;
        private bool _furnitureTried, _hiringTried;

        public GameApps(Action<string> info, Action<string, Exception> error, Offer[] offers, Purchaser chef, Sprite face, Func<double, string> money)
        {
            _me = this;
            _info = info; _error = error; _offers = offers; _chef = chef; _face = face; _money = money;
        }

        public void Attach(Harmony harmony)
        {
            Try(ref _furnitureTried, "FurnitureOverhaul", "Möbel-App", a => AttachFurniture(a, harmony));
            Try(ref _hiringTried, "ShopOS", "App zum Einstellen", a => AttachHiring(a, harmony));
        }

        private void Try(ref bool tried, string assembly, string what, Action<Assembly> attach)
        {
            if (tried) return;
            var a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == assembly);
            if (a == null) return;
            tried = true;
            try { attach(a); _info(what + " erweitert (" + assembly + " " + a.GetName().Version + ")"); }
            catch (Exception e) { _error(what + " nicht erweitert, in Better TCG Shop geht alles wie bisher", e); }
        }

        private static Type Need(Assembly a, string name) => a.GetType(name, true);
        private static MethodInfo Method(Type t, string name) => t.GetMethod(name, Any) ?? throw new MissingMethodException(t.FullName, name);
        private static FieldInfo Field(Type t, string name) => t.GetField(name, Any) ?? throw new MissingFieldException(t.FullName, name);

        // ---------- Moebel-App ----------

        private Type _item;
        private FieldInfo _selected;
        private MethodInfo _closeFurniture;
        private object _decor, _other;

        private void AttachFurniture(Assembly a, Harmony harmony)
        {
            _item = Need(a, "FurnitureOverhaul.ShopItem");
            foreach (var f in new[] { "Type", "Name", "Description", "Price", "Level", "Icon", "Source", "Kind", "Group", "Entry" }) Field(_item, f);
            _decor = Enum.Parse(Need(a, "FurnitureOverhaul.ShopKind"), "Decor");
            _other = Enum.Parse(Need(a, "FurnitureOverhaul.ShopSource"), "Other");
            var screen = Need(a, "FurnitureOverhaul.FurnitureShopScreen");
            _selected = Field(screen, "_selected");
            _closeFurniture = Method(Need(a, "FurnitureOverhaul.FurnitureShopUI"), "Close");
            var build = Method(Need(a, "FurnitureOverhaul.Catalogue"), "Build");
            var buy = Method(screen, "OnBuy");
            // Erst den Kauf abfangen: Ohne ihn duerfen die Eintraege gar nicht erscheinen.
            harmony.Patch(buy, prefix: new HarmonyMethod(typeof(GameApps), nameof(BeforeBuy)));
            harmony.Patch(build, postfix: new HarmonyMethod(typeof(GameApps), nameof(AfterCatalogue)));
        }

        private static void AfterCatalogue(object __result)
        {
            try { if (__result is IList list) foreach (var o in _me._offers) list.Add(_me.ItemFor(o)); }
            catch (Exception e) { _me._error("Tafeln fehlen in der Möbel-App", e); }
        }

        private object ItemFor(Offer o)
        {
            string text = o.Description + (o.Hung() ? " Hängt schon in deinem Laden: Mit Buy hängst du sie um, abnehmen kannst du sie in der App Better TCG Shop." : " Nach Buy suchst du dir gleich die Wand aus.");
            var item = Activator.CreateInstance(_item, true);
            void Set(string field, object value) => Field(_item, field).SetValue(item, value);
            Set("Type", o.Type);
            Set("Name", o.Name);
            Set("Description", text);
            Set("Price", 0f);
            Set("Level", 1);
            Set("Icon", o.Icon);
            Set("Source", _other);
            Set("Kind", _decor);
            Set("Group", "Better TCG Shop");
            Set("Entry", new FurniturePurchaseData { name = o.Name, description = text, levelRequirement = 1, price = 0, objectType = o.Type, icon = o.Icon });
            return item;
        }

        /// <summary>false haelt den normalen Kauf an: Eine Tafel wird nicht geliefert, sondern gleich aufgehaengt.</summary>
        private static bool BeforeBuy(object __instance)
        {
            Offer offer = null;
            try
            {
                var item = _me._selected.GetValue(__instance);
                if (item == null) return true;
                var type = (EObjectType)Field(_me._item, "Type").GetValue(item);
                offer = Array.Find(_me._offers, o => o.Type == type);
                if (offer == null) return true;
                offer.Hang();
                _me._closeFurniture.Invoke(null, null);
                _me.PutTabletAway();
            }
            catch (Exception e) { _me._error("Tafel aus der Möbel-App: Tablet ließ sich nicht schließen, nach dem Schließen von Hand geht es weiter", e); }
            return offer == null;
        }

        private void PutTabletAway()
        {
            var tablet = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "ShopOS")?.GetType("ShopOS.Tablet");
            if (tablet != null && Convert.ToInt32(Field(tablet, "_phase").GetValue(null)) != 0) Method(tablet, "CloseTablet").Invoke(null, null);
            else PhoneManager.ExitPhoneMode();
        }

        // ---------- App zum Einstellen ----------

        private MethodInfo _box, _card, _rowBack, _icon, _textAt, _gold, _dark, _statRow, _refresh;
        private FieldInfo _content;
        private Color _colGold, _colMuted, _colGood, _colBad;

        private RectTransform _root;
        private TextMeshProUGUI _salary, _fee, _limit, _list, _status, _fireText, _hireText;
        private Button _hire, _fire;
        private float _confirmUntil;

        private void AttachHiring(Assembly a, Harmony harmony)
        {
            var page = Need(a, "ShopOS.OsPageHiring");
            var ui = Need(a, "ShopOS.OsUi");
            var art = Need(a, "ShopOS.OsArt");
            _box = Method(ui, "Box"); _card = Method(ui, "Card"); _rowBack = Method(ui, "RowBack"); _icon = Method(ui, "Icon"); _textAt = Method(ui, "TextAt");
            _gold = Method(ui, "GoldButton"); _dark = Method(ui, "DarkButton"); _statRow = Method(page, "StatRow");
            _content = Field(page, "_content");
            _colGold = (Color)Field(art, "Gold").GetValue(null); _colMuted = (Color)Field(art, "Muted").GetValue(null);
            _colGood = (Color)Field(ui, "Good").GetValue(null); _colBad = (Color)Field(ui, "Bad").GetValue(null);
            _refresh = Method(page, "Refresh");
            harmony.Patch(Method(page, "EnsureCards"), postfix: new HarmonyMethod(typeof(GameApps), nameof(AfterCards)));
            harmony.Patch(_refresh, postfix: new HarmonyMethod(typeof(GameApps), nameof(AfterRefresh)));
        }

        private bool _cardBroken;

        private static void AfterCards() => _me.Card(_me.PlaceCard);
        private static void AfterRefresh() => _me.Card(_me.PaintCard);

        private void Card(Action a)
        {
            if (_cardBroken) return;
            try { a(); }
            catch (Exception e)
            {
                _cardBroken = true;
                _error("Lager Chef fehlt in der App zum Einstellen", e);
                if (_root) UnityEngine.Object.Destroy(_root.gameObject);
            }
        }

        /// <summary>Haengt die Karte hinter die Angestellten. Masse wie OsPageHiring.BuildCard.</summary>
        private void PlaceCard()
        {
            const float height = 430, gap = 24;
            const int columns = 4;
            var content = (RectTransform)_content.GetValue(null);
            if (!content || !CGameManager.m_Instance || !CGameManager.m_Instance.m_IsGameLevel) return;
            int workers = CSingleton<WorkerManager>.Instance.m_WorkerDataList.Count;
            var first = content.Find("Worker0") as RectTransform;
            if (!first) return;
            float width = first.sizeDelta.x;
            if (!_root || _root.parent != content) BuildCard(content, width, height);
            _root.anchoredPosition = new Vector2(workers % columns * (width + gap), -(workers / columns) * (height + gap));
            int rows = workers / columns + 1;
            content.sizeDelta = new Vector2(0, rows * height + (rows - 1) * gap);
        }

        private void BuildCard(RectTransform content, float w, float h)
        {
            object Do(MethodInfo m, params object[] args) => m.Invoke(null, args);
            _root = (RectTransform)Do(_box, content, "BetterTcgShopLagerChef", 0f, 0f, w, h);
            Do(_card, _root, false);
            var portrait = (RectTransform)Do(_box, _root, "Portrait", 24f, 24f, 120f, 120f);
            Do(_rowBack, portrait);
            if (_face) Do(_icon, portrait, "Icon", _face, 8f, 8f, 104f);
            float left = 164, rest = w - left - 24;
            Do(_textAt, _root, "Name", "Lager Chef", 32f, _colGold, TextAlignmentOptions.MidlineLeft, left, 26f, rest, 42f);
            var about = (TextMeshProUGUI)Do(_textAt, _root, "Description", "Bestellt nach, räumt das Lager auf und öffnet den Laden.", 19f, _colMuted, TextAlignmentOptions.TopLeft, left, 74f, rest, 76f);
            about.textWrappingMode = TextWrappingModes.Normal;
            TextMeshProUGUI Row(string name, string label, float y) => (TextMeshProUGUI)Do(_statRow, _root, name, label, "", y, w - 48);
            _salary = Row("Salary", "Lohn pro Tag", 168);
            _fee = Row("Fee", "Einstellgebühr", 212);
            _limit = Row("Limit", "Tageslimit", 256);
            _list = Row("List", "Einkaufsliste", 300);
            _status = (TextMeshProUGUI)Do(_textAt, _root, "Status", "", 20f, _colMuted, TextAlignmentOptions.MidlineLeft, 24f, 346f, w - 48 - 186, 60f);
            _status.textWrappingMode = TextWrappingModes.Normal;
            _hire = (Button)Do(_gold, _root, "Hire", "Einstellen", w - 24 - 170, 346f, 170f, 60f, (Action)Press);
            _fire = (Button)Do(_dark, _root, "Fire", "Entlassen", w - 24 - 170, 346f, 170f, 60f, (Action)Press);
            _hireText = _hire.GetComponentInChildren<TextMeshProUGUI>(true);
            _fireText = _fire.GetComponentInChildren<TextMeshProUGUI>(true);
            _fireText.color = _colBad;
            _confirmUntil = 0;
            PaintCard();
        }

        private void PaintCard()
        {
            if (!_root) return;
            var s = _chef.State;
            bool sure = Time.unscaledTime < _confirmUntil, rich = CPlayerData.m_CoinAmountDouble >= _chef.HireFee;
            _salary.text = _money(s.Hired ? s.Salary : _chef.DailySalary);
            _fee.text = _money(_chef.HireFee);
            _limit.text = _money(s.Limit);
            _list.text = string.IsNullOrEmpty(s.List) ? "keine" : s.List;
            if (_hire.gameObject.activeSelf == s.Hired) _hire.gameObject.SetActive(!s.Hired);
            if (_fire.gameObject.activeSelf != s.Hired) _fire.gameObject.SetActive(s.Hired);
            _hire.interactable = rich;
            _hireText.text = _fireText.text = sure ? "Wirklich?" : "";
            if (!sure) { _hireText.text = "Einstellen"; _fireText.text = "Entlassen"; }
            _status.text = sure ? s.Hired ? "Nochmal klicken zum Entlassen" : "Nochmal klicken zum Einstellen" : s.Hired ? "Eingestellt" : rich ? "Verfügbar" : "Zu wenig Geld";
            _status.color = s.Hired ? sure ? _colBad : _colGood : rich ? _colMuted : _colBad;
        }

        /// <summary>Kostet Geld oder schickt ihn weg, deshalb immer erst nachfragen.</summary>
        private void Press()
        {
            if (Time.unscaledTime >= _confirmUntil)
            {
                _confirmUntil = Time.unscaledTime + ConfirmFor;
                SoundManager.PlayAudio("SFX_ButtonLightTap", 0.12f);
            }
            else
            {
                _confirmUntil = 0;
                if (_chef.State.Hired) { _chef.Fire(); SoundManager.PlayAudio("SFX_ButtonLightTap", 0.12f); }
                else _chef.Hire(out _);
            }
            PaintCard();
        }
    }
}

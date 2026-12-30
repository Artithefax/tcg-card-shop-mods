using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BetterTcgShop.Core;
using BetterTcgShop.Ui;
using HarmonyLib;
using Newtonsoft.Json;
using ShopLoader;
using UnityEngine;

namespace BetterTcgShop
{
    public sealed class BetterTcgShopMod : Mod
    {
        internal static BetterTcgShopMod Instance;
        private const string AppGuid = "robs.bettertcgshop", CardsKey = "einzelkarten";

        private static readonly AccessTools.FieldRef<InteractionPlayerController, bool> InUi = AccessTools.FieldRefAccess<InteractionPlayerController, bool>("m_IsInUIMode");
        private static readonly AccessTools.FieldRef<InteractionPlayerController, bool> InPhone = AccessTools.FieldRefAccess<InteractionPlayerController, bool>("m_IsPhoneScreenMode");

        private ConfigEntry<KeyCode> _key, _clipKey;
        private GameShop _shop;
        private ListStore _lists;
        private Settings _settings = new Settings();
        private SalesLog _sales = new SalesLog();
        private ShopApp _app;
        private Purchaser _buyer;
        private UnityCanvas _canvas;
        private bool _registered;
        private Clipboard _clip;
        private InteractablePriceTag _tag;
        private EItemType _tagType;
        private float _spaceAt;
        private bool _clipOpen, _clipNext, _mouseHeld;
        private WallBoard _board, _shelfBoard;
        private WallBoard[] _boards;
        private GameApps _apps;
        /// <summary>Soll aufgehaengt werden, sobald die App zu ist.</summary>
        private WallBoard _boardNext;

        private float _guestsAt;
        private int _closedFrame = -1;
        private readonly KeyLatch _escape = new KeyLatch(), _toggle = new KeyLatch();

        /// <summary>Im Bild des Schliessens noch gesperrt, sonst oeffnet dasselbe Escape gleich das Pausenmenue.</summary>
        internal bool Active => _app != null || Time.frameCount <= _closedFrame + 1;

        private string SettingsFile => Path.Combine(Context.ConfigDirectory, "komfort.json");
        private string BuyerFile => Path.Combine(Context.ConfigDirectory, "einkaeufer-slot" + CGameManager.GetSaveLoadSlotSelectedIndex() + ".json");
        private string BoardFile => Path.Combine(Context.ConfigDirectory, "wandtafel-slot" + CGameManager.GetSaveLoadSlotSelectedIndex() + ".json");
        private string ShelfBoardFile => Path.Combine(Context.ConfigDirectory, "regaltafel-slot" + CGameManager.GetSaveLoadSlotSelectedIndex() + ".json");
        private string SalesFile => Path.Combine(Context.ConfigDirectory, "verkauf-slot" + CGameManager.GetSaveLoadSlotSelectedIndex() + ".json");

        public override void OnLoad()
        {
            Instance = this;
            _key = Context.Config.Bind("Taste", KeyCode.F7, "Öffnet und schließt Better TCG Shop. Im Tablet (QOL ShopOS) gibt es zusätzlich eine App.");
            _clipKey = Context.Config.Bind("TasteKlemmbrett", KeyCode.F6, "Nimmt das Klemmbrett in die Hand oder legt es weg.");
            _shop = new GameShop(Log.Warn);
            _lists = new ListStore(Path.Combine(Context.ConfigDirectory, "einkaufslisten.json"));
            var broken = _lists.Load();
            if (broken != null) Log.Error("einkaufslisten.json war defekt, gesichert als " + broken);
            _clip = new Clipboard(_lists, _shop, v => GameInstance.GetPriceString(v), SaveLists);
            _settings = ReadJson<Settings>(SettingsFile) ?? new Settings();
            _settings.Minimum = _settings.Minimum ?? new Dictionary<string, int>();
            _buyer = new Purchaser(_shop, _lists, () => _settings, v => GameInstance.GetPriceString(v), Log.Info, () => _app == null && HandsFree());
            _board = new WallBoard("Statistik-Tafel", Log.Info, new BoardView(() => _sales, _shop, () => CPlayerData.m_CurrentDay + 1, v => GameInstance.GetPriceString(v), DrawIcon));
            _shelfBoard = new WallBoard("Regal-Tafel", Log.Info, new ShelfView(_shop.Shelves, DrawIcon));
            _boards = new[] { _board, _shelfBoard };
            _apps = new GameApps(Log.Info, (m, e) => Log.Error(m, e), new[]
            {
                // Eigene Nummern weit hinter denen des Spiels und der anderen Mods; sie stehen nie im Spielstand.
                new GameApps.Offer { Type = (EObjectType)987001, Name = "Statistik-Tafel", Description = "Bildschirm für die Wand mit Umsatz, Bestsellern, Ladenhütern und Kunden.", Icon = Picture("tafel-statistik.png"), Hung = () => _board.State.Hung, Hang = () => _boardNext = _board },
                new GameApps.Offer { Type = (EObjectType)987002, Name = "Regal-Tafel", Description = "Bildschirm für die Wand, der zeigt, welche Waren im Regal knapp werden.", Icon = Picture("tafel-regal.png"), Hung = () => _shelfBoard.State.Hung, Hang = () => _boardNext = _shelfBoard }
            }, _buyer, Picture("lagerchef.png"), v => GameInstance.GetPriceString(v));
            Context.Harmony.PatchAll(typeof(BetterTcgShopMod).Assembly);
        }

        public override void OnGameReady()
        {
            RegisterTabletApp();
            _apps.Attach(Context.Harmony);
        }

        public override void OnSceneLoaded(string sceneName)
        {
            RegisterTabletApp();
            _apps.Attach(Context.Harmony);
            // Beim Szenenwechsel gibt es die alte Spielfigur nicht mehr, also nur vergessen und nichts zuruecksetzen.
            _app = null;
            _clipOpen = _clipNext = false;
            _tag = null;
            _clip.Release();
            _buyer.Forget();
            foreach (var b in _boards) b.Forget();
            _boardNext = null;
        }

        // ---------- Oeffnen und Schliessen ----------

        /// <summary>Traegt die App ueber die oeffentliche API von QOL ShopOS ein, falls es installiert ist.</summary>
        private void RegisterTabletApp()
        {
            if (_registered) return;
            try
            {
                var api = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ShopOS")?.GetType("ShopOS.ShopOSApi");
                var add = api?.GetMethod("RegisterAppChecked", new[] { typeof(string), typeof(string), typeof(string), typeof(Sprite), typeof(Action), typeof(Func<bool>), typeof(Color) });
                if (add == null) return;
                _registered = (bool)add.Invoke(null, new object[] { AppGuid, "main", "Better TCG Shop", Icon(), (Action)Open, (Func<bool>)(() => true), new Color(0.18f, 0.62f, 0.36f) });
                Log.Info(_registered ? "App im Tablet eingetragen" : "ShopOS hat die App abgelehnt");
            }
            catch (Exception e)
            {
                _registered = true;
                Log.Error("Tablet-App konnte nicht eingetragen werden, die Taste geht trotzdem", e);
            }
        }

        private Sprite Icon()
        {
            var path = Path.Combine(Context.ModDirectory, "icon.png");
            return File.Exists(path) ? Picture(File.ReadAllBytes(path)) : null;
        }

        /// <summary>In der DLL mitgeliefertes Bild.</summary>
        private static Sprite Picture(string name)
        {
            using (var s = typeof(BetterTcgShopMod).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) return null;
                var data = new MemoryStream();
                s.CopyTo(data);
                return Picture(data.ToArray());
            }
        }

        private static Sprite Picture(byte[] png)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            // Per Reflection: das Modul verlangt netstandard 2.1 und laesst sich fuer net472 nicht direkt einbinden.
            var load = AccessTools.Method(AccessTools.TypeByName("UnityEngine.ImageConversion"), "LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
            if (load == null || !(bool)load.Invoke(null, new object[] { t, png })) return null;
            UnityEngine.Object.DontDestroyOnLoad(t);
            var s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f));
            UnityEngine.Object.DontDestroyOnLoad(s);
            return s;
        }

        private static InteractionPlayerController _player;

        /// <summary>
        /// Muss vor jedem CSingleton-Zugriff stehen: CSingleton legt fehlende Objekte leer an. Vor dem Titelbild entstand so ein leerer
        /// CGameManager, der den echten verdraengte (Fehler in 0.2.0: alle Tastenhinweise zeigten "F").
        /// </summary>
        private static bool InShop
        {
            get
            {
                if (!CGameManager.m_Instance || !CGameManager.m_Instance.m_IsGameLevel || !GameInstance.m_FinishedSavefileLoading) return false;
                if (!_player) _player = UnityEngine.Object.FindFirstObjectByType<InteractionPlayerController>();
                return _player;
            }
        }

        private static bool HandsFree()
        {
            var p = CSingleton<InteractionPlayerController>.Instance;
            return p.m_CurrentGameState == EGameState.DefaultState && !InUi(p) && !InPhone(p)
                && !CSingleton<PauseScreen>.Instance.m_ScreenGrp.activeSelf && !CSingleton<SettingScreen>.Instance.m_ScreenGrp.activeSelf && !CSingleton<LoadingScreen>.Instance.m_ScreenGrp.activeSelf;
        }

        private void Open()
        {
            if (_app != null || !InShop) return;
            CloseClipboard();
            _escape.Release();
            _toggle.Release();
            _shop.Invalidate();
            Guard(WatchWares);
            Func<double, string> money = v => GameInstance.GetPriceString(v);
            _app = new ShopApp(() => money(_shop.Money),
                new ListsView(_lists, _shop, money, m => Log.Error("Einkaufslisten nicht gespeichert: " + m), l => { _clip.List = l; _clipNext = true; _app.Close(); }),
                new StockPage(_shop, _settings, _lists, _shop, Save, () => { _boardNext = _shelfBoard; _app.Close(); }, _shelfBoard.TakeDown, () => _shelfBoard.State.Hung),
                new PricePage(_shop, _settings, money, Save),
                new StatsPage(_sales, _shop, () => CPlayerData.m_CurrentDay + 1, money, () => { _boardNext = _board; _app.Close(); }, () => _board.TakeDown(), () => _board.State.Hung),
                new BuyerPage(_buyer, _lists, _settings, money, () => _shop.Money));
            var p = CSingleton<InteractionPlayerController>.Instance;
            p.m_WalkerCtrl.SetStopMovement(true);
            p.EnterUIMode();
            GameUIScreen.HideEnterGoNextDayIndicatorVisible();
        }

        private void Drop()
        {
            _app = null;
            _closedFrame = Time.frameCount;
            if (!InShop) return;
            var p = CSingleton<InteractionPlayerController>.Instance;
            p.m_WalkerCtrl.SetStopMovement(false);
            p.ExitUIMode();
            GameUIScreen.ResetEnterGoNextDayIndicatorVisible();
        }

        public override void OnUpdate()
        {
            if (!_buyerBroken && InShop)
            {
                try
                {
                    if (_buyer.ClosingIn != null && Input.GetKeyDown(KeyCode.Backspace)) _buyer.KeepOpen();
                    _buyer.Tick(Time.deltaTime);
                }
                catch (Exception e)
                {
                    _buyerBroken = true;
                    Log.Error("Fehler beim Lager Chef, er macht bis zum nächsten Laden Pause", e);
                    _buyer.Forget();
                }
            }
            if (InShop && Time.unscaledTime >= _guestsAt)
            {
                _guestsAt = Time.unscaledTime + 1;
                Guard(CountGuests);
            }
            if (InShop)
                foreach (var b in _boards)
                {
                    if (b.Broken) continue;
                    try { b.Tick(Time.unscaledDeltaTime); }
                    catch (Exception e) { BoardFailed(b, e); }
                }
            if (_app == null)
            {
                if (UpdateBoards()) return;
                try { UpdateHands(); }
                catch (Exception e) { Log.Error("Fehler am Klemmbrett, es wird weggelegt", e); CloseClipboard(); }
                return;
            }
            try
            {
                if (Input.GetKeyDown(KeyCode.Escape)) Pressed(KeyCode.Escape);
                else if (Input.GetKeyDown(_key.Value)) Pressed(_key.Value);
                if (_app.Closed) { Drop(); return; }
                _app.Tick(Time.unscaledDeltaTime);
                // Die App zeichnet ihren eigenen Zeiger, sonst waeren manchmal zwei zu sehen.
                Cursor.visible = false;
                if (Cursor.lockState == CursorLockMode.Locked) InputManager.SetCursorLockMode(CursorLockMode.Confined);
            }
            catch (Exception e) { Fail(e); }
        }

        public override void OnGUI()
        {
            if (_app == null)
            {
                if (Event.current.type != EventType.Repaint) return;
                if (_clipOpen) DrawClipboard();
                if (Placing is WallBoard hanging)
                {
                    if (_canvas == null) _canvas = new UnityCanvas();
                    _canvas.Begin(false);
                    BoardView.DrawHint(_canvas, hanging.Fits);
                }
                if (!_buyerBroken && _buyer.ClosingIn is double left && InShop)
                {
                    if (_canvas == null) _canvas = new UnityCanvas();
                    _canvas.Begin(false);
                    BuyerPage.DrawClosing(_canvas, left);
                }
                return;
            }
            try
            {
                if (_canvas == null) _canvas = new UnityCanvas();
                GUI.depth = -1000;
                if (HandleKeys(Event.current)) return;
                _canvas.Begin(true);
                _app.Draw(_canvas);
                Pointer.Draw(_canvas.Scale);
                var e = Event.current;
                if (e.isMouse || e.type == EventType.ScrollWheel) e.Use();
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { Fail(e); }
        }

        private void Pressed(KeyCode key)
        {
            if (key == KeyCode.Escape) { if (_escape.Press(Time.unscaledTime)) _app.Back(); }
            else if (_toggle.Press(Time.unscaledTime)) _app.Close();
        }

        /// <summary>
        /// Steht der Cursor in einem Eingabefeld (Suche, Listenname), verschluckt Unity die Taste fuer Input.GetKeyDown.
        /// Bis 0.14.0 liess sich die App dann nicht mit Escape schliessen; als IMGUI-Ereignis kommt die Taste immer an.
        /// </summary>
        private bool HandleKeys(Event e)
        {
            bool escape = e.keyCode == KeyCode.Escape;
            if (!escape && (e.keyCode == KeyCode.None || e.keyCode != _key.Value)) return false;
            if (e.type == EventType.KeyUp) { (escape ? _escape : _toggle).Release(); return false; }
            if (e.type != EventType.KeyDown) return false;
            // Ein Eingabefeld, das den Fokus behaelt, wuerde sonst auch nach dem Schliessen Tasten schlucken.
            GUIUtility.keyboardControl = 0;
            Pressed(e.keyCode);
            e.Use();
            if (_app.Closed) Drop();
            return true;
        }

        private void Fail(Exception e)
        {
            Log.Error("Fehler in der App, sie wird geschlossen", e);
            Drop();
        }

        // ---------- Tafeln an der Wand ----------

        private WallBoard Placing => Array.Find(_boards, b => b.Placing);

        /// <summary>true, solange eine Tafel gerade aufgehaengt wird; dann gehoeren ihr Klicks und Mausrad.</summary>
        private bool UpdateBoards()
        {
            bool ready = InShop && HandsFree();
            if (_boardNext != null)
            {
                // Der Klick auf den Knopf in der App soll nicht gleich aufhaengen.
                if (!ready) { if (!InShop) _boardNext = null; return false; }
                if (Input.GetMouseButton(0)) return false;
                var next = _boardNext;
                _boardNext = null;
                if (next.Broken) return false;
                CloseClipboard();
                next.StartPlacing();
            }
            var camera = ready ? CSingleton<InteractionPlayerController>.Instance.m_Cam.transform : null;
            var board = Placing;
            if (board == null)
            {
                if (!ready || _clipOpen || !Input.GetMouseButtonDown(0)) return false;
                foreach (var b in _boards)
                {
                    if (b.Broken) continue;
                    try { if (b.Tap(camera)) { SoundManager.PlayAudio("SFX_ButtonLightTap", 0.1f); break; } }
                    catch (Exception e) { BoardFailed(b, e); }
                }
                return false;
            }
            _mouseHeld = true;
            try
            {
                if (!ready || Input.GetMouseButtonDown(1)) { board.CancelPlacing(); return true; }
                if (Input.GetKeyDown(KeyCode.R)) { board.Turn90(); SoundManager.PlayAudio("SFX_ButtonLightTap", 0.1f); }
                float wheel = Input.mouseScrollDelta.y;
                board.Aim(camera, wheel > 0 ? 1 : wheel < 0 ? -1 : 0);
                if (Input.GetMouseButtonDown(0) && board.Hang()) SoundManager.PlayAudio("SFX_PlaceShelf", 0.5f);
            }
            catch (Exception e) { BoardFailed(board, e); }
            return true;
        }

        private void BoardFailed(WallBoard board, Exception e)
        {
            board.Broken = true;
            Log.Error("Fehler an einer Wandtafel, sie bleibt bis zum nächsten Laden weg", e);
            board.Forget();
        }

        private void DrawIcon(ICanvas c, Box b, string ware)
        {
            if (!(c is WorldCanvas w)) return;
            c.Fill(b, new Rgba(0xE9EDF0));
            var image = w.Icon(new Box(b.X + 4, b.Y + 4, b.W - 8, b.H - 8));
            // Schon da: nicht neu laden, sonst flackert die Tafel bei jeder Aenderung.
            if (image.name == ware && image.sprite) return;
            image.name = ware;
            image.color = new Color(0.914f, 0.929f, 0.941f);
            // Ohne Bild bleibt eine helle Kachel in derselben Farbe.
            if (_shop.ShowIcon(ware, image)) image.color = Color.white;
        }

        // ---------- Klemmbrett: man laeuft normal weiter, nur Klicks und Mausrad gehoeren ihm ----------

        private static readonly HashSet<EGameAction> Walking = new HashSet<EGameAction>
        {
            EGameAction.MoveForward, EGameAction.MoveBackward, EGameAction.MoveLeft, EGameAction.MoveRight, EGameAction.MoveForwardAlt, EGameAction.MoveBackwardAlt,
            EGameAction.MoveLeftAlt, EGameAction.MoveRightAlt, EGameAction.LookAround, EGameAction.Sprint, EGameAction.Crouch, EGameAction.Jump, EGameAction.PauseGame, EGameAction.OpenPhone
        };

        internal bool Blocks(EGameAction action) => Active || ((_clipOpen || _mouseHeld || Placing != null) && !Walking.Contains(action));

        private void UpdateHands()
        {
            bool mouse = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1);
            // Ein noch gedrueckter Klick vom Klemmbrett soll nach dem Weglegen nichts im Laden ausloesen.
            if (!_clipOpen && !mouse) _mouseHeld = false;
            if (!InShop || !HandsFree()) { CloseClipboard(); _clipNext = false; return; }
            if (Input.GetKeyDown(_key.Value)) { Open(); _toggle.Press(Time.unscaledTime); return; }
            if (_clipOpen && Input.GetKeyDown(_clipKey.Value)) { CloseClipboard(); return; }
            if (!_clipOpen)
            {
                if ((_clipNext || Input.GetKeyDown(_clipKey.Value)) && !mouse) { _clipNext = false; _clipOpen = true; _clip.Release(); _tag = null; SoundManager.PlayAudio("SFX_Throw", 0.1f); }
                return;
            }
            _clip.Tick(Time.unscaledDeltaTime);
            AimClipboard();
            int step = (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.KeypadPlus) ? 1 : 0) - (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.KeypadMinus) ? 1 : 0);
            float wheel = Input.mouseScrollDelta.y;
            if (step == 0) step = wheel > 0 ? 1 : wheel < 0 ? -1 : 0;
            if (step != 0 && _clip.Add(step)) SoundManager.PlayAudio("SFX_CheckoutScan", 0.05f, step > 0 ? 1.1f : 0.75f);
            if (Input.GetKeyDown(KeyCode.Delete)) SoundManager.PlayAudio(_clip.Clear() ? "SFX_Throw" : "SFX_ButtonLightTap", 0.1f);
            if (Input.GetMouseButtonDown(2)) _clip.SwitchSize();
            if (Input.GetKeyDown(KeyCode.PageDown)) _clip.SwitchList(1);
            if (Input.GetKeyDown(KeyCode.PageUp)) _clip.SwitchList(-1);
        }

        /// <summary>Rastet auf das anvisierte Schild ein und bleibt dort, bis ein anderes anvisiert wird oder man weggeht.</summary>
        private void AimClipboard()
        {
            var p = CSingleton<InteractionPlayerController>.Instance;
            var cam = p.m_Cam.transform;
            if (Physics.Raycast(new Ray(cam.position, cam.forward), out var hit, p.m_RayDistance, LayerMask.GetMask("ShopModel", "Physics", "UI", "Obstacles")))
            {
                var tag = hit.transform.GetComponent<InteractablePriceTag>();
                if (tag && tag.GetCompartmentItemType() != EItemType.None && (tag != _tag || tag.GetCompartmentItemType() != _tagType))
                {
                    _tag = tag;
                    _tagType = tag.GetCompartmentItemType();
                    GameShop.Describe(_tagType, out var name, out var small, out var big);
                    // Ein leeres Lagerfach meldet immer den grossen Karton, das ist zugleich der Standard.
                    bool? here = tag.GetWarehouseShelf() ? tag.IsBigBox() : (bool?)null;
                    _clip.Aim(name, small, big, here, _shop.SpaceFor(_tagType));
                    _spaceAt = Time.unscaledTime;
                    SoundManager.PlayAudio("SFX_ButtonLightTap", 0.1f);
                    return;
                }
            }
            if (_tag && _tag.gameObject.activeInHierarchy && Vector3.Distance(_tag.transform.position, cam.position) <= p.m_RayDistance + 1)
            {
                if (Time.unscaledTime - _spaceAt < 0.5f) return;
                _spaceAt = Time.unscaledTime;
                _clip.Refresh(_shop.SpaceFor(_tagType));
            }
            else if (_clip.HasItem) { _tag = null; _clip.Release(); }
        }

        private void CloseClipboard()
        {
            if (!_clipOpen) return;
            _clipOpen = false;
            _mouseHeld = true;
            _tag = null;
            _clip.Release();
        }

        private void DrawClipboard()
        {
            try
            {
                if (_canvas == null) _canvas = new UnityCanvas();
                _canvas.Begin(false);
                _clip.Draw(_canvas);
            }
            catch (Exception e) { Log.Error("Fehler am Klemmbrett, es wird weggelegt", e); CloseClipboard(); }
        }

        // ---------- Einkaeufer ----------

        private bool _buyerBroken;

        /// <summary>Geht das Ueberspringen schief, bleibt der Bericht offen und laesst sich normal weiterklicken.</summary>
        internal void ReportOpened(EndOfDayReportScreen report, float profit)
        {
            try { _buyer.SkipReport(report, profit); }
            catch (Exception e) { Log.Error("Tagesbericht nicht übersprungen", e); }
        }

        internal float BuyerSalary => _buyer.State.Hired ? (float)_buyer.State.Salary : 0f;

        internal bool TalkedTo(Worker worker)
        {
            if (!_buyer.Is(worker)) return false;
            Open();
            _app?.Show("Lager Chef");
            return true;
        }

        // ---------- Dateien ----------

        private void Save()
        {
            WriteJson(SettingsFile, _settings);
            SaveLists();
        }

        private void SaveLists()
        {
            try { _lists.Save(); }
            catch (Exception e) { Log.Error("Einkaufslisten nicht gespeichert", e); }
        }

        private T ReadJson<T>(string path) where T : class
        {
            try { return File.Exists(path) ? JsonConvert.DeserializeObject<T>(File.ReadAllText(path)) : null; }
            catch (Exception e) { Log.Error(Path.GetFileName(path) + " ist nicht lesbar", e); return null; }
        }

        private void WriteJson(string path, object value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonConvert.SerializeObject(value, Formatting.Indented));
            }
            catch (Exception e) { Log.Error(Path.GetFileName(path) + " nicht gespeichert", e); }
        }

        // ---------- Verkaeufe: gespeichert wird nur zusammen mit dem Spielstand, damit beide zueinander passen ----------

        public override void OnGameSaved()
        {
            Guard(WatchWares);
            Guard(CountGuests);
            WriteJson(SalesFile, _sales);
            WriteJson(BuyerFile, _buyer.State);
            WriteJson(BoardFile, _board.Saved);
            WriteJson(ShelfBoardFile, _shelfBoard.Saved);
        }

        internal void SaveLoaded()
        {
            _shop.Invalidate();
            _buyerBroken = false;
            _buyer.Load(CPlayerData.m_CurrentDay == 0 ? null : ReadJson<BuyerState>(BuyerFile));
            _board.Load(CPlayerData.m_CurrentDay == 0 ? null : ReadJson<BoardState>(BoardFile));
            _shelfBoard.Load(CPlayerData.m_CurrentDay == 0 ? null : ReadJson<BoardState>(ShelfBoardFile));
            var read = CPlayerData.m_CurrentDay == 0 ? null : ReadJson<SalesLog>(SalesFile);
            _sales = read?.Days == null ? new SalesLog() : read;
            _sales.Since = _sales.Since ?? new Dictionary<string, int>();
            _sales.Guests = _sales.Guests ?? new SortedDictionary<int, Guests>();
            foreach (int day in _sales.Guests.Keys.Where(d => d > CPlayerData.m_CurrentDay + 1).ToList()) _sales.Guests.Remove(day);
            foreach (int day in _sales.Days.Keys.Where(d => d > CPlayerData.m_CurrentDay + 1).ToList()) _sales.Days.Remove(day);
        }

        /// <summary>Das Spiel zaehlt Kunden fuer den Tagesbericht selbst und hebt 30 Tage auf; deshalb nichts Eigenes mitzaehlen.</summary>
        private void CountGuests()
        {
            if (!InShop) return;
            Guests Read(GameReportDataCollect d) => new Guests { Visited = d.customerVisited, Bought = d.checkoutCount, Played = d.customerPlayed, Nothing = d.customerDisatisfied, TableIncome = d.totalPlayTableEarning };
            GuestStats.Sync(_sales, CPlayerData.m_CurrentDay + 1, Read(CPlayerData.m_GameReportDataCollect), CPlayerData.m_GameReportDataCollectPastList.Select(Read).ToList());
        }

        private void WatchWares() { if (InShop) _sales.Watch(_shop.Wares, CPlayerData.m_CurrentDay + 1); }

        internal void Sold(Dictionary<EItemType, KeyValuePair<int, float>> items, int cards, float cardRevenue)
        {
            int day = CPlayerData.m_CurrentDay + 1;
            foreach (var i in items)
            {
                _sales.Record(day, i.Key.ToString(), InventoryBase.GetItemData(i.Key).GetName(), i.Value.Key, i.Value.Value, GameShop.UnitCost(i.Key) * i.Value.Key);
            }
            if (cards > 0) _sales.Record(day, CardsKey, "Einzelkarten (Einkauf unbekannt)", cards, cardRevenue, 0);
        }

        internal static void Guard(Action a)
        {
            try { a(); }
            catch (Exception e) { Instance.Log.Error("Verkäufe oder Kunden nicht erfasst", e); }
        }
    }

    [HarmonyPatch(typeof(PriceChangeManager), "OnGameDataFinishLoaded")]
    internal static class SaveLoadedPatch
    {
        private static void Postfix() => BetterTcgShopMod.Guard(() => BetterTcgShopMod.Instance.SaveLoaded());
    }

    /// <summary>Abschluss an der Kasse, egal ob Spieler oder Angestellte kassieren.</summary>
    [HarmonyPatch(typeof(InteractableCashierCounter), nameof(InteractableCashierCounter.OnPressSpaceBar))]
    internal static class CheckoutPatch
    {
        private static readonly AccessTools.FieldRef<InteractableCashierCounter, bool> Ready = AccessTools.FieldRefAccess<InteractableCashierCounter, bool>("m_IsChangeReady");

        internal sealed class Bag
        {
            public readonly Dictionary<EItemType, KeyValuePair<int, float>> Items = new Dictionary<EItemType, KeyValuePair<int, float>>();
            public int Cards;
            public float CardRevenue;
        }

        private static void Prefix(InteractableCashierCounter __instance, out Bag __state)
        {
            Bag bag = null;
            BetterTcgShopMod.Guard(() =>
            {
                if (!Ready(__instance) || !__instance.m_CurrentCustomer) return;
                bag = new Bag();
                foreach (var item in __instance.m_CurrentCustomer.GetItemInBagList())
                {
                    bag.Items.TryGetValue(item.GetItemType(), out var old);
                    bag.Items[item.GetItemType()] = new KeyValuePair<int, float>(old.Key + 1, old.Value + item.GetCurrentPrice());
                }
                foreach (var card in __instance.m_CurrentCustomer.GetCardInBagList()) { bag.Cards++; bag.CardRevenue += card.GetCurrentPrice(); }
            });
            __state = bag;
        }

        private static void Postfix(InteractableCashierCounter __instance, Bag __state)
        {
            if (__state == null || Ready(__instance)) return;
            BetterTcgShopMod.Guard(() => BetterTcgShopMod.Instance.Sold(__state.Items, __state.Cards, __state.CardRevenue));
        }
    }

    /// <summary>Solange die App offen ist, loesen Tasten nichts im Laden aus, z. B. beim Tippen in der Suche.</summary>
    [HarmonyPatch]
    internal static class KeysPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() =>
            new[] { "GetKeyDown", "GetKeyUp", "GetKeyHold" }.Select(n => (MethodBase)AccessTools.Method(typeof(InputManager), n));

        private static bool Prefix(ref bool __result)
        {
            if (!BetterTcgShopMod.Instance.Active) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ActionsPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() =>
            new[] { "GetKeyDownAction", "GetKeyUpAction", "GetKeyHoldAction" }.Select(n => (MethodBase)AccessTools.Method(typeof(InputManager), n));

        private static bool Prefix(EGameAction action, ref bool __result)
        {
            if (!BetterTcgShopMod.Instance.Blocks(action)) return true;
            __result = false;
            return false;
        }
    }
}

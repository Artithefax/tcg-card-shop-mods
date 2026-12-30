using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using BetterTcgShop.Ui;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>
    /// Der Lager Chef (frueher: Einkaeufer) als eigene Figur. Er sieht aus wie ein Angestellter, steht aber nicht in deren Liste: So bleiben Spielstand,
    /// Einstell-App und fremde Mods, die die Angestellten steuern, unberuehrt. Beim Umpacken bewegt er Ware erst am Ziel und in
    /// einem Schritt. Herumliegende Kisten traegt er wie die Angestellten als echte Kiste, die das Spiel auch unterwegs speichert.
    /// </summary>
    internal sealed class Purchaser : IBuyer
    {
        private enum Step { Think, ToSign, Unlock, LockUp, ToSwitch, AtSwitch, ToBox, ToRack, AtRack, ToSource, AtSource, ToTarget, AtTarget, Patrol, Look, Leave }

        private const float Speed = 1.3f, WaypointDistance = 0.1f, Repath = 2f, GiveUp = 60f, HandTime = 2f, StoreTime = 1f, Reach = 3.5f, LookTime = 5f, FirstOrder = 15f, OrderEvery = 120f, BillsEvery = 5f, PricesEvery = 5f;

        private readonly GameShop _shop;
        private readonly ListStore _lists;
        private readonly Func<Settings> _settings;
        private readonly Func<double, string> _money;
        private readonly Action<string> _info;

        /// <summary>Kein Menue offen, nichts in der Hand: nur dann darf der Tagesbericht aufgehen.</summary>
        private readonly Func<bool> _playerFree;
        private readonly Closing _closing = new Closing();
        private readonly Dusk _dusk = new Dusk();
        private InteractableOpenCloseSign _sign;
        private InteractableLightSwitch _switch;
        private int _closedDay = -1, _brokeDay = -1;
        private float _billsIn, _pricesIn;
        private readonly Repricing _repricing = new Repricing();
        private readonly LooseBoxes _loose = new LooseBoxes();

        private Worker _body;
        private Outfit _outfit;
        /// <summary>Die herumliegende Kiste, um die es gerade geht, und ob er sie schon traegt.</summary>
        private InteractablePackagingBox_Item _box;
        private bool _carrying;
        private ShelfCompartment _rack;
        private int _noRoomDay = -1;
        private Transform _hold, _wristL, _wristR, _target;
        private GameObject _carton;
        private Path _path;
        private Step _step;
        private RepackMove _move;
        private Vector3 _last;
        private Quaternion _turn;
        private int _waypoint, _open;
        private float _timer, _pathAt, _orderIn = FirstOrder, _openAt = -100;
        private bool _arrived;
        private string _doing = "";

        public BuyerState State { get; private set; } = new BuyerState();

        public Purchaser(GameShop shop, ListStore lists, Func<Settings> settings, Func<double, string> money, Action<string> info, Func<bool> playerFree) { _playerFree = playerFree; _shop = shop; _lists = lists; _settings = settings; _money = money; _info = info; }

        // ---------- Fuer die App ----------

        private static int Today => CPlayerData.m_CurrentDay + 1;

        public string Doing => !_body ? "Er hat Feierabend." : _doing;
        public double LeftToday => State.LeftOn(Today);
        /// <summary>Orientiert sich an den Angestellten des Spiels, damit der Lohn zum Laden passt.</summary>
        public double DailySalary => Math.Round(CSingleton<WorkerManager>.Instance.m_WorkerDataList.Average(w => (double)w.costPerDay));
        public double HireFee => Math.Round(CSingleton<WorkerManager>.Instance.m_WorkerDataList.Average(w => (double)w.hiringCost));

        public int OpenBoxes
        {
            get
            {
                if (Time.unscaledTime - _openAt > 1f) { _openAt = Time.unscaledTime; _open = Repacking.Open(Racks.Read()); }
                return _open;
            }
        }

        public int LooseBoxes => _loose.Count;

        /// <summary>Sekunden, bis er den Tag beendet, oder null.</summary>
        public double? ClosingIn => _body && _step == Step.LockUp ? _closing.Left : null;

        /// <summary>Der Spieler will heute noch bleiben und beendet den Tag selbst.</summary>
        public void KeepOpen()
        {
            _closedDay = Today;
            Note("beendet den Tag heute nicht, das machst du selbst");
            SoundManager.GenericCancel();
        }

        /// <summary>Wie HireWorkerPanelUI.OnPressHireButton.</summary>
        public bool Hire(out string problem)
        {
            problem = null;
            if (State.Hired) return true;
            float fee = (float)HireFee;
            if (CPlayerData.m_CoinAmountDouble < fee) { problem = "Dafür reicht dein Geld nicht."; return false; }
            PriceChangeManager.AddTransaction(-fee, ETransactionType.HireWorker, 0);
            CEventManager.QueueEvent(new CEventPlayer_ReduceCoin(fee));
            CPlayerData.m_GameReportDataCollect.employeeCost -= fee;
            CPlayerData.m_GameReportDataCollectPermanent.employeeCost -= fee;
            SoundManager.PlayAudio("SFX_CustomerBuy", 0.6f);
            State.Hired = true;
            State.Salary = DailySalary;
            _orderIn = FirstOrder;
            Note("eingestellt");
            return true;
        }

        public void Fire()
        {
            State.Hired = false;
            Note("entlassen");
        }

        public bool Is(Worker worker) => _body && worker == _body;

        // ---------- Ablauf ----------

        /// <summary>Beim Szenenwechsel ist die Figur schon weg.</summary>
        public void Forget()
        {
            // Die Kiste haengt an seiner Hand und verschwaende sonst mit ihm.
            PutDown();
            if (_body) UnityEngine.Object.Destroy(_body.gameObject);
            _body = null;
            _path = null;
            _move = null;
            DropCarton();
        }

        public void Load(BuyerState state)
        {
            Forget();
            _loose.Clear();
            _closing.Reset();
            _dusk.Reset();
            _closedDay = _brokeDay = -1;
            _billsIn = BillsEvery;
            _pricesIn = PricesEvery;
            _noRoomDay = -1;
            State = state ?? new BuyerState();
            State.Notes = State.Notes ?? new List<string>();
            _orderIn = FirstOrder;
        }

        public void Tick(float dt)
        {
            if (dt <= 0) return;
            bool night = LightManager.GetHasDayEnded();
            bool closing = night && State.Hired && State.Closes && _closedDay != Today;
            bool work = State.Hired && !night || closing;
            if (!_body)
            {
                if (!work) return;
                Arrive();
            }
            Animate(dt);
            if (closing) WatchCustomers(dt); else _closing.Reset();
            // Auch unterwegs merken, dass schon jemand Licht gemacht hat.
            if (work) { NeedsLight(); _loose.Tick(dt); }
            // Eine Kiste in der Hand raeumt er auch nach Feierabend noch weg.
            if (!work && _step != Step.Leave && !_carrying) Leave();
            else if (work && _step == Step.Leave) Think();
            // Vor dem Bestellen, damit die Ware nicht das Geld fuer die Loehne aufbraucht.
            if (work && State.PaysBills && (_billsIn -= dt) <= 0) { _billsIn = BillsEvery; PayBills(); }
            if (work && !night && State.SetsPrices && (_pricesIn -= dt) <= 0) { _pricesIn = PricesEvery; SetPrices(); }
            if (work && !night && State.Buys && (_orderIn -= dt) <= 0) { _orderIn = OrderEvery; Order(); }
            _timer += dt;
            if (_target && !_arrived) Walk(dt);
            Act();
        }

        private void Act()
        {
            switch (_step)
            {
                case Step.Think:
                    if (_timer < 1f) return;
                    if ((CanOpen() || _closing.Empty) && Sign())
                    {
                        Go(Step.ToSign, _sign.transform, _closing.Empty ? "Geht zur Ladentür, um den Tag zu beenden." : "Geht den Laden öffnen.");
                        return;
                    }
                    if (NeedsLight() && Switch())
                    {
                        Go(Step.ToSwitch, _switch.transform, "Geht zum Lichtschalter.");
                        return;
                    }
                    if (State.Collects && FindBox()) return;
                    _move = State.Repacks ? Repacking.Next(Racks.Read()) : null;
                    if (_move != null) Go(Step.ToSource, Stand(_move.From.Place), "Holt eine angebrochene Kiste.");
                    else GoPatrol();
                    return;
                case Step.ToSign:
                    if (!_sign) { Think(); return; }
                    // Das Schild haengt an der Tuer; dort hingestellt wird er nie, er liest es notfalls aus der Ferne.
                    if (!_arrived && _timer < GiveUp) return;
                    Turn(_sign.transform.position - _body.transform.position);
                    if (LightManager.GetHasDayEnded()) Set(Step.LockUp, "Beendet gleich den Tag.");
                    else Set(Step.Unlock, "Öffnet den Laden.");
                    return;
                case Step.Unlock:
                    if (_timer < StoreTime) return;
                    // Vielleicht war der Spieler schneller; ein zweiter Druck wuerde wieder schliessen.
                    if (_sign && CanOpen())
                    {
                        _sign.OnMouseButtonUp();
                        if (CPlayerData.m_IsShopOpen) Note("hat den Laden geöffnet");
                    }
                    Think();
                    return;
                case Step.LockUp:
                    bool free = _playerFree();
                    _doing = free ? "Beendet gleich den Tag." : "Wartet mit dem Tagesende, bis du die Hände frei hast.";
                    if (!_closing.Empty) { Think(); return; }
                    if (!_closing.Count(Time.deltaTime, free)) return;
                    EndDay();
                    return;
                case Step.ToSwitch:
                    if (!_switch) { Think(); return; }
                    // Wie beim Schild: Findet er nicht hin, schaltet er aus der Ferne.
                    if (!_arrived && _timer < GiveUp) return;
                    Turn(_switch.transform.position - _body.transform.position);
                    Set(Step.AtSwitch, "Schaltet das Licht ein.");
                    return;
                case Step.AtSwitch:
                    if (_timer < StoreTime) return;
                    if (_switch && NeedsLight())
                    {
                        _switch.OnMouseButtonUp();
                        Note("hat das Licht eingeschaltet");
                    }
                    Think();
                    return;
                case Step.ToBox:
                    // Ein anderer war schneller, oder der Spieler hat sie genommen.
                    if (!BetterTcgShop.LooseBoxes.Takeable(_box)) { Think(); return; }
                    if (!_arrived && _timer < GiveUp) return;
                    if ((_box.transform.position - _body.transform.position).magnitude > Reach) { _loose.Skip(_box); Think(); return; }
                    PickUp();
                    return;
                case Step.ToRack:
                    if (!Carries()) { Think(); return; }
                    if (!Reached()) return;
                    Face(_rack);
                    Set(Step.AtRack, "Räumt eine Kiste ein.");
                    return;
                case Step.AtRack:
                    if (!Carries()) { Think(); return; }
                    if (_timer < StoreTime || !_box.CanPickup()) return;
                    // Inzwischen belegt: naechstes Fach suchen.
                    if (!BetterTcgShop.LooseBoxes.Accepts(_rack, _box)) { ToRack(); return; }
                    _box.DispenseItem(false, _rack);
                    // Nimmt das Spiel sie nicht an, stellt er sie ab, statt es endlos zu versuchen.
                    if (!_box.m_IsStored) { _loose.Skip(_box); Think(); return; }
                    // Ab hier gehoert sie dem Fach.
                    _box = null;
                    _carrying = false;
                    Think();
                    return;
                case Step.ToSource:
                    if (!Reached()) return;
                    Face(_move.From.Place);
                    Set(Step.AtSource, _doing);
                    return;
                case Step.AtSource:
                    if (_timer < HandTime) return;
                    if (_move.From.Place == _move.To.Place) { Set(Step.AtTarget, "Packt Kisten um."); return; }
                    TakeCarton(_move.From.Big);
                    Go(Step.ToTarget, Stand(_move.To.Place), "Bringt eine angebrochene Kiste zur nächsten.");
                    return;
                case Step.ToTarget:
                    if (!Reached()) return;
                    Face(_move.To.Place);
                    Set(Step.AtTarget, "Packt Kisten um.");
                    return;
                case Step.AtTarget:
                    if (_timer < HandTime) return;
                    // Inzwischen kann sich ein Karton geaendert haben; dann plant er einfach neu.
                    Racks.Apply(_move);
                    Think();
                    return;
                case Step.Patrol:
                    if (Reached()) Set(Step.Look, "Prüft den Bestand.");
                    return;
                case Step.Look:
                    if (_timer >= LookTime) Think();
                    return;
                case Step.Leave:
                    if (Reached()) Forget();
                    return;
            }
        }

        // ---------- Licht, Laden oeffnen und Tag beenden ----------

        private bool Switch()
        {
            if (!_switch) _switch = UnityEngine.Object.FindFirstObjectByType<InteractableLightSwitch>();
            return _switch;
        }

        private bool NeedsLight() => _dusk.NeedsLight(Today, LightManager.GetTimeHour(), LightManager.IsShopLightOn()) && State.Lights;

        private bool Sign()
        {
            if (!_sign) _sign = UnityEngine.Object.FindFirstObjectByType<InteractableOpenCloseSign>();
            return _sign;
        }

        /// <summary>Nur einmal am Morgen: Schliesst der Spieler spaeter selbst, bleibt zu. Vor der Freischaltung im Tutorial geht es nicht (wie InteractableOpenCloseSign).</summary>
        private bool CanOpen() => State.Opens && !LightManager.GetHasDayEnded() && !CPlayerData.m_IsShopOnceOpen && !CPlayerData.m_IsShopOpen && (CPlayerData.m_TutorialIndex >= 5 || CPlayerData.m_ShopLevel >= 1);

        private void WatchCustomers(float dt)
        {
            var customers = CSingleton<CustomerManager>.Instance;
            bool leaving = false;
            foreach (var c in customers.GetCustomerList()) if (c && c.IsActive() && c.IsInsideShop()) { leaving = true; break; }
            _closing.Watch(dt, customers.HasCustomerInShop() || ShelfManager.HasCustomerInCashCounterQueue(), leaving);
        }

        /// <summary>
        /// Der Bericht ist gerade aufgegangen und das Spiel hat gespeichert. Es geht denselben Weg weiter wie mit dem Knopf "Naechster Tag";
        /// den Erfolg fuer den Tagesgewinn vergibt das Spiel sonst erst nach dem Hochzaehlen der Zahlen.
        /// </summary>
        public void SkipReport(EndOfDayReportScreen report, float profit)
        {
            // Direkt nach einem Tageswechsel nimmt das Spiel den naechsten noch nicht an; dann bleibt der Bericht ganz normal offen.
            if (!State.SkipsReport || Loading(report)) return;
            AchievementManager.OnDailyProfitReached(profit);
            if (State.Hired) Note("Tagesgewinn " + _money(profit));
            report.OnPressGoNextDay();
            // Sonst faengt der Bericht noch an zu zaehlen, wird mitten in der ersten Zahl geschlossen und das Zaehlgeraeusch laeuft endlos weiter.
            Counting(report) = false;
        }

        private static readonly AccessTools.FieldRef<EndOfDayReportScreen, bool> Loading = AccessTools.FieldRefAccess<EndOfDayReportScreen, bool>("m_IsLoadingNextDay");
        private static readonly AccessTools.FieldRef<EndOfDayReportScreen, bool> Counting = AccessTools.FieldRefAccess<EndOfDayReportScreen, bool>("m_IsLerpingNumber");

        /// <summary>Wie die Eingabetaste nach Ladenschluss: oeffnet den Tagesbericht, das Spiel speichert dabei. In den naechsten Tag geht es dort per Klick oder gleich ueber SkipReport.</summary>
        private void EndDay()
        {
            _closedDay = Today;
            _closing.Stop();
            // Ein zweiter Aufruf wuerde den offenen Bericht wieder schliessen.
            if (EndOfDayReportScreen.IsActive()) return;
            // Bis zum naechsten Morgen liefe sonst der Strom weiter.
            if (State.Lights && LightManager.IsShopLightOn() && Switch()) _switch.OnMouseButtonUp();
            Note("hat den Tag beendet");
            CSingleton<InteractionPlayerController>.Instance.ShowGoNextDayScreen();
        }

        // ---------- Herumliegende Kisten ----------

        private bool FindBox()
        {
            var box = _loose.Next(_body.transform.position, out _rack, out int noRoom);
            if (noRoom > 0 && _noRoomDay != Today)
            {
                _noRoomDay = Today;
                Note("findet im Lager keinen Platz für " + noRoom + (noRoom == 1 ? " Kiste" : " Kisten"));
            }
            if (!box) return false;
            Go(Step.ToBox, box.transform, "Holt eine herumliegende Kiste.");
            _box = box;
            return true;
        }

        private void PickUp()
        {
            Turn(_box.transform.position - _body.transform.position);
            _box.StartHoldBox(false, _hold);
            _carrying = true;
            if (_box.IsBoxOpened()) _box.SetOpenCloseBox(false, false);
            _body.m_Anim.SetBool("IsHoldingBox", true);
            ToRack();
        }

        private void ToRack()
        {
            _rack = BetterTcgShop.LooseBoxes.RackFor(_box);
            if (!_rack) { _loose.Skip(_box); Think(); return; }
            Go(Step.ToRack, _rack.m_CustomerStandLoc, "Räumt eine Kiste ein.");
        }

        private bool Carries() => _carrying && _box && _box.transform.parent == _hold;

        /// <summary>Stellt ab, was er noch in der Hand hat.</summary>
        private void PutDown()
        {
            if (Carries())
            {
                _box.StopLerpToTransform();
                _box.DropBox(false);
            }
            _box = null;
            _carrying = false;
        }

        private void Think()
        {
            PutDown();
            DropCarton();
            _move = null;
            Set(Step.Think, "Schaut sich um.");
        }

        private void Set(Step step, string doing)
        {
            _step = step;
            _doing = doing;
            _timer = 0;
            _target = null;
        }

        private void Go(Step step, Transform target, string doing)
        {
            if (!target) { Think(); return; }
            Set(step, doing);
            _target = target;
            _arrived = false;
            _path = null;
            _pathAt = -100;
        }

        private void GoPatrol()
        {
            var racks = (RestockManager.GetWarehouseCompartmentList() ?? new List<ShelfCompartment>()).Where(c => Racks.Usable(c) && c.m_CustomerStandLoc).ToList();
            var rest = CSingleton<WorkerManager>.Instance.m_WorkerRestPointList;
            var target = racks.Count > 0 ? racks[UnityEngine.Random.Range(0, racks.Count)].m_CustomerStandLoc : rest.Count > 0 ? rest[rest.Count - 1] : null;
            Go(Step.Patrol, target, "Geht zum Lagerregal.");
        }

        private void Leave()
        {
            PutDown();
            DropCarton();
            _move = null;
            Go(Step.Leave, CustomerManager.GetRandomExitPoint(), "Geht nach Hause.");
        }

        /// <summary>Findet er keinen Weg, wird er nach einer Weile hingestellt, statt fuer immer festzuhaengen.</summary>
        private bool Reached()
        {
            if (_target && !_arrived && _timer < GiveUp) return false;
            if (_target && !_arrived) _body.transform.position = _target.position;
            return true;
        }

        private static Transform Stand(object place)
        {
            var c = (ShelfCompartment)place;
            return !Racks.Usable(c) ? null : c.m_CustomerStandLoc ? c.m_CustomerStandLoc : c.transform;
        }

        private void Face(object place)
        {
            var c = (ShelfCompartment)place;
            if (c) Turn(c.transform.position - _body.transform.position);
        }

        private void Turn(Vector3 to)
        {
            to.y = 0;
            if (to.sqrMagnitude > 0.0001f) _turn = Quaternion.LookRotation(to, Vector3.up);
        }

        // ---------- Rechnungen ----------

        /// <summary>Ueber die Knoepfe der Rechnungs-App, damit Tagesbericht, Kontostand und Mahnsymbol stimmen. Neue Rechnungen kommen jeden Morgen dazu.</summary>
        private void PayBills()
        {
            var types = new[] { EBillType.Employee, EBillType.Rent, EBillType.Electric };
            var names = new[] { "Gehälter", "Miete", "Strom" };
            var due = types.Select(t => (double)CPlayerData.GetBill(t).amountToPay).ToList();
            int open = due.Count(d => d > 0);
            if (open == 0) return;
            var pay = Bills.Affordable(due, CPlayerData.m_CoinAmountDouble);
            if (pay.Count < open && _brokeDay != Today)
            {
                _brokeDay = Today;
                Note("Geld reicht nicht für alle Rechnungen, offen: " + _money(due.Where((d, i) => d > 0 && !pay.Contains(i)).Sum()));
            }
            if (pay.Count == 0) return;
            var screen = CSingleton<PhoneManager>.Instance.m_RentBillScreen;
            if (pay.Count == open) screen.OnPressPayAllBill();
            else foreach (int i in pay)
            {
                if (types[i] == EBillType.Employee) screen.OnPressPaySalaryBill();
                else if (types[i] == EBillType.Rent) screen.OnPressPayRentBill();
                else screen.OnPressPayElectricBill();
            }
            Note("bezahlt: " + string.Join(", ", pay.Select(i => names[i] + " " + _money(due[i]))));
        }

        // ---------- Preise ----------

        private void SetPrices()
        {
            if (!_repricing.Due(State, _settings(), Today)) return;
            // Die Marktpreise aendern sich mit dem neuen Tag.
            _shop.Invalidate();
            var done = _repricing.Apply(State, _shop, _settings());
            if (done != null) Note(done);
        }

        // ---------- Bestellen ----------

        private void Order()
        {
            ShoppingList list = null;
            if (State.List != null)
            {
                list = _lists.Lists.FirstOrDefault(l => l.Name == State.List);
                if (list == null) Note("findet die Liste „" + State.List + "“ nicht mehr");
            }
            _shop.Invalidate();
            var plan = Buying.Plan(_shop.Wares, _settings(), list, _shop, Math.Min(LeftToday, _shop.Money));
            if (plan.Items.Count == 0)
            {
                if (plan.Waiting > 0) Note((LeftToday < _shop.Money ? "Tageslimit reicht nicht" : "Geld reicht nicht") + ", es fehlen noch Kartons");
                return;
            }
            // Ueber der Kistengrenze des Spiels wuerde die Bestellung nur in der Warteschlange haengen.
            if (RestockManager.GetLiveItemPackageBoxCount() + RestockManager.GetPendingSpawnCount() + plan.Boxes > CSingleton<CGameManager>.Instance.m_RestockSpawnBoxLimit)
            {
                Note("wartet, vor dem Laden stehen zu viele Kisten");
                return;
            }
            if (!_shop.Order(plan.Items, plan.Total, out var problem)) { Note("Bestellung ging nicht: " + problem); return; }
            State.Pay(Today, plan.Total);
            Note("bestellt " + plan.Boxes + (plan.Boxes == 1 ? " Karton" : " Kartons") + " für " + _money(plan.Total) + ": " + string.Join(", ", plan.Items.Select(i => i.Value + "× " + i.Key.Name)));
        }

        private void Note(string text)
        {
            if (State.Note("Tag " + Today + ": " + text)) _info("Lager Chef: " + text);
        }

        // ---------- Figur ----------

        private void Arrive()
        {
            var manager = CSingleton<WorkerManager>.Instance;
            var exit = CustomerManager.GetRandomExitPoint();
            var body = UnityEngine.Object.Instantiate(manager.m_WorkerPrefab, exit.position, exit.rotation);
            // Nur Aussehen, Knochen und Wegsuche werden gebraucht; die Steuerung des Spiels bleibt aus.
            body.enabled = false;
            body.m_IsActive = false;
            body.name = "BetterTcgShopEinkaeufer";
            var looks = body.m_CharacterCustom;
            if (!looks.MaterialsStorage) looks.MaterialsStorage = UnityEngine.Object.FindFirstObjectByType<SharedMaterials>();
            string usual = Look(looks, WorkerManager.GetWorkerList().Count);
            _outfit = Outfit.Dress(body, usual, State.Uniform, _info);
            body.m_ExclaimationMesh.SetActive(false);
            body.m_WorkerCollider.gameObject.SetActive(true);
            body.gameObject.SetActive(true);
            _body = body;
            _hold = body.m_HoldBoxLoc;
            _wristL = body.m_WristBoneL;
            _wristR = body.m_WristBoneR;
            _last = exit.position;
            _turn = exit.rotation;
            Think();
            _info("Lager Chef ist da, Gesicht: " + usual);
        }

        /// <summary>Ein Aussehen, das noch kein Angestellter hat.</summary>
        private static string Look(CC.CharacterCustomization looks, int workers)
        {
            var names = looks.Presets.Presets.Select(p => p.CharacterName).Where(n => n != null && n.Length > 1).ToList();
            var taken = new HashSet<string>(Enumerable.Range(0, workers).Select(i => "Worker" + i));
            var free = names.Where(n => !taken.Contains(n)).ToList();
            return free.FirstOrDefault(n => n.StartsWith("Worker")) ?? free.FirstOrDefault() ?? names.First();
        }

        private void Animate(float dt)
        {
            _outfit.Wear(State.Uniform);
            var t = _body.transform;
            t.rotation = Quaternion.Lerp(t.rotation, _turn, dt * 8f);
            float speed = (_last - t.position).magnitude / dt;
            _last = t.position;
            // Das Spiel rechnet mit Strecke pro Bild mal 50, also etwa m/s bei 50 Bildern.
            _body.m_Anim.SetFloat("MoveSpeed", _target && !_arrived ? speed : 0f);
            _hold.position = Vector3.Lerp(_wristL.position, _wristR.position, 0.5f) + _hold.up * 0.04f;
            if (_carton) _carton.transform.SetPositionAndRotation(_hold.position, _hold.rotation);
        }

        /// <summary>Wie Worker.Update.</summary>
        private void Walk(float dt)
        {
            if (Time.time > _pathAt + Repath && _body.m_Seeker.IsDone())
            {
                _pathAt = Time.time;
                _body.m_Seeker.StartPath(_body.transform.position, _target.position, new OnPathDelegate(OnPath));
            }
            if (_path == null) return;
            var points = _path.vectorPath;
            while (Vector3.Distance(_body.transform.position, points[_waypoint]) < WaypointDistance)
            {
                if (_waypoint + 1 >= points.Count) { _arrived = true; return; }
                _waypoint++;
            }
            _body.transform.position = Vector3.MoveTowards(_body.transform.position, points[_waypoint], Speed * dt);
            Turn(points[_waypoint] - _body.transform.position);
        }

        private void OnPath(Path p)
        {
            if (p.error || !_body || p.vectorPath == null || p.vectorPath.Count == 0) return;
            p.Claim(this);
            _path?.Release(this, false);
            _path = p;
            _waypoint = 0;
        }

        /// <summary>Nur das Aussehen eines Kartons, damit das Spiel ihn nicht fuer einen echten haelt.</summary>
        private void TakeCarton(bool big)
        {
            DropCarton();
            var prefab = RestockManager.GetPackageBoxPrefab(big);
            if (prefab && prefab.m_ClosedBox)
            {
                Transform root = prefab.transform, mesh = prefab.m_ClosedBox.transform;
                _carton = new GameObject("BetterTcgShopKarton");
                _carton.transform.localScale = root.localScale;
                var copy = UnityEngine.Object.Instantiate(prefab.m_ClosedBox, _carton.transform);
                copy.transform.localPosition = root.InverseTransformPoint(mesh.position);
                copy.transform.localRotation = Quaternion.Inverse(root.rotation) * mesh.rotation;
                Vector3 inner = mesh.lossyScale, outer = root.lossyScale;
                copy.transform.localScale = new Vector3(inner.x / outer.x, inner.y / outer.y, inner.z / outer.z);
                foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                copy.SetActive(true);
            }
            _body.m_Anim.SetBool("IsHoldingBox", true);
        }

        private void DropCarton()
        {
            if (_carton) UnityEngine.Object.Destroy(_carton);
            _carton = null;
            if (_body) _body.m_Anim.SetBool("IsHoldingBox", false);
        }
    }

    /// <summary>Sein Lohn steht mit auf der Lohnrechnung des Spiels.</summary>
    [HarmonyPatch(typeof(WorkerManager), nameof(WorkerManager.GetTotalSalaryCost))]
    internal static class SalaryPatch
    {
        private static void Postfix(ref float __result) => __result += BetterTcgShopMod.Instance.BuyerSalary;
    }

    /// <summary>Ein zweiter Aufruf schliesst den Bericht, deshalb zaehlt nur ein wirklich offener.</summary>
    [HarmonyPatch(typeof(EndOfDayReportScreen), nameof(EndOfDayReportScreen.OpenScreen))]
    internal static class ReportPatch
    {
        private static readonly AccessTools.FieldRef<EndOfDayReportScreen, float> Profit = AccessTools.FieldRefAccess<EndOfDayReportScreen, float>("m_TotalProfit");

        private static void Postfix()
        {
            if (EndOfDayReportScreen.IsActive()) BetterTcgShopMod.Instance.ReportOpened(CSingleton<EndOfDayReportScreen>.Instance, Profit(CSingleton<EndOfDayReportScreen>.Instance));
        }
    }

    /// <summary>Wer ihn anspricht, landet in seinem Bereich der App statt im Aufgabenmenue der Angestellten.</summary>
    [HarmonyPatch(typeof(WorkerCollider), nameof(WorkerCollider.OnMousePress))]
    internal static class TalkPatch
    {
        private static bool Prefix(WorkerCollider __instance) => !BetterTcgShopMod.Instance.TalkedTo(__instance.m_Worker);
    }
}

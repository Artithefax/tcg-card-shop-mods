using System;
using BetterTcgShop.Core;
using BetterTcgShop.Ui;
using TMPro;
using UnityEngine;

namespace BetterTcgShop
{
    /// <summary>
    /// Eine Tafel an der Wand; was darauf steht, bestimmt die Ansicht. Kein Moebel des Spiels: So steht sie nicht im Spielstand und nichts fehlt, wenn die Mod einmal weg ist.
    /// </summary>
    internal sealed class WallBoard
    {
        private const float MetersPerUnit = 0.95f / 760, Thick = 0.04f, TurnEvery = 12f, Reach = 7f, TapReach = 4f, LookEvery = 1f;

        private readonly Action<string> _log;
        private readonly IBoardView _view;
        private readonly string _name;
        private GameObject _root;
        private WorldCanvas _canvas;
        private Material _case;
        private float _turnIn, _lookIn;
        /// <summary>Nach einem Fehler bleibt sie bis zum naechsten Laden weg.</summary>
        public bool Broken;
        /// <summary>Der Platz vor dem Umhaengen, falls man es sich anders ueberlegt.</summary>
        private BoardState _before;

        public BoardState State { get; private set; } = new BoardState();
        /// <summary>Waehrend des Umhaengens gilt noch der alte Platz.</summary>
        public BoardState Saved => _before ?? State;
        public bool Placing => _before != null;
        /// <summary>Beim Aufhaengen: Der Blick trifft eine Wand.</summary>
        public bool Fits { get; private set; }

        public WallBoard(string name, Action<string> log, IBoardView view) { _name = name; _log = log; _view = view; }

        public void Load(BoardState state)
        {
            Forget();
            Broken = false;
            State = state != null && state.Usable ? state : new BoardState();
            State.Resize(0);
        }

        /// <summary>Hoch- und Querformat tauschen, waehrend sie aufgehaengt wird.</summary>
        public void Turn90()
        {
            if (!Placing) return;
            State.Wide = !State.Wide;
            // Im naechsten Bild baut Aim sie im neuen Format auf.
            Clear();
        }

        public void Forget()
        {
            Clear();
            if (_before != null) State = _before;
            _before = null;
        }

        private void Clear()
        {
            if (_root) UnityEngine.Object.Destroy(_root);
            if (_case) UnityEngine.Object.Destroy(_case);
            _canvas?.Dispose();
            _canvas = null;
            _root = null;
        }

        public void TakeDown()
        {
            Forget();
            State.Hung = false;
        }

        public void StartPlacing()
        {
            _before = State;
            State = new BoardState { Size = _before.Size, Wide = _before.Wide };
            Fits = false;
        }

        public void CancelPlacing()
        {
            // Setzt den alten Platz wieder ein; aufgebaut wird sie im naechsten Bild neu.
            Forget();
        }

        /// <summary>Laesst die Tafel dem Blick folgen.</summary>
        public void Aim(Transform camera, int resize)
        {
            State.Resize(resize);
            Fits = FindWall(camera, out var point, out var normal);
            if (Fits)
            {
                State.Place = new[] { point.x, point.y, point.z };
                State.Facing = new[] { normal.x, 0, normal.z };
                if (!_root) Build();
                Put();
            }
            if (_root) _root.SetActive(Fits);
        }

        public bool Hang()
        {
            if (!Fits) return false;
            State.Hung = true;
            _before = null;
            return true;
        }

        public void Tick(float dt)
        {
            if (Placing) return;
            if (!State.Hung) return;
            if (!_root) { Build(); Put(); }
            if ((_turnIn -= dt) <= 0) { Turn(false); return; }
            if ((_lookIn -= dt) > 0) return;
            _lookIn = LookEvery;
            if (_view.Changed()) Draw();
        }

        /// <summary>Weiterblaettern, wenn der Spieler die Tafel aus der Naehe anklickt.</summary>
        public bool Tap(Transform camera)
        {
            if (Placing || !_root || !State.Hung) return false;
            var plane = new Plane(-_root.transform.forward, _root.transform.position);
            var ray = new Ray(camera.position, camera.forward);
            if (Vector3.Dot(camera.forward, _root.transform.forward) <= 0 || !plane.Raycast(ray, out float far) || far > TapReach) return false;
            var at = _root.transform.InverseTransformPoint(ray.GetPoint(far));
            if (Mathf.Abs(at.x) > BoardView.WidthOf(State.Wide) * MetersPerUnit / 2 || Mathf.Abs(at.y) > BoardView.HeightOf(State.Wide) * MetersPerUnit / 2) return false;
            // Was davor steht, hat Vorrang.
            if (Physics.Raycast(ray, far - 0.1f, LayerMask.GetMask("ShopModel", "Physics", "UI", "Obstacles", "ItemCompartment"))) return false;
            Turn(true);
            return true;
        }

        private void Turn(bool byHand)
        {
            _turnIn = TurnEvery;
            _view.Next(byHand);
            Draw();
        }

        private void Draw()
        {
            _canvas.Begin();
            _view.Draw(_canvas);
            _canvas.End();
        }

        /// <summary>Zuerst die Flaechen, an denen das Spiel Wandschmuck erlaubt, sonst jede senkrechte Flaeche.</summary>
        private static bool FindWall(Transform camera, out Vector3 point, out Vector3 normal)
        {
            foreach (var mask in new[] { LayerMask.GetMask("DecorationBlocker", "DecorationBlockerRaycast"), LayerMask.GetMask("ShopModel", "Glass", "Obstacles", "Environment") })
                if (Physics.Raycast(new Ray(camera.position, camera.forward), out var hit, Reach, mask, QueryTriggerInteraction.Collide) && Mathf.Abs(hit.normal.y) < 0.2f)
                {
                    point = hit.point;
                    normal = new Vector3(hit.normal.x, 0, hit.normal.z).normalized;
                    return true;
                }
            point = normal = Vector3.zero;
            return false;
        }

        private void Put()
        {
            var away = new Vector3(State.Facing[0], 0, State.Facing[2]).normalized;
            // Eine Anzeige ist von der Seite lesbar, von der man in ihre Blickrichtung schaut.
            _root.transform.SetPositionAndRotation(new Vector3(State.Place[0], State.Place[1], State.Place[2]) + away * (Thick + 0.012f) * State.Size, Quaternion.LookRotation(-away, Vector3.up));
            _root.transform.localScale = Vector3.one * State.Size;
        }

        private void Build()
        {
            var text = CSingleton<EndOfDayReportScreen>.Instance.m_CurrentDayText;
            var font = text && text.font ? text.font : TMP_Settings.defaultFontAsset;
            if (!font) throw new InvalidOperationException("Keine Schrift gefunden");
            _root = new GameObject("BetterTcgShopTafel " + _name);
            _view.Wide = State.Wide;
            float unitsX = BoardView.WidthOf(State.Wide), unitsY = BoardView.HeightOf(State.Wide);
            float width = unitsX * MetersPerUnit, height = unitsY * MetersPerUnit;
            var back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            // Kein Hindernis fuer Kunden, Blicke und Moebel.
            UnityEngine.Object.Destroy(back.GetComponent<Collider>());
            back.transform.SetParent(_root.transform, false);
            back.transform.localPosition = new Vector3(0, 0, Thick / 2 + 0.006f);
            back.transform.localScale = new Vector3(width + 0.02f, height + 0.02f, Thick);
            var shader = Shader.Find("Standard");
            if (shader)
            {
                _case = new Material(shader) { color = new Color(0.05f, 0.06f, 0.07f) };
                back.GetComponent<MeshRenderer>().sharedMaterial = _case;
            }
            _canvas = new WorldCanvas(_root.transform, unitsX, unitsY, width, font);
            _turnIn = TurnEvery;
            _log(_name + " aufgebaut, Schrift: " + _canvas.Before);
            Draw();
        }
    }
}

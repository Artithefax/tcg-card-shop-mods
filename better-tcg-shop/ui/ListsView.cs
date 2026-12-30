using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Links die Listen mit Bestellknopf, in der Mitte der Inhalt der gewaehlten Liste, rechts der Warenkatalog.</summary>
    public sealed class ListsView : IPage
    {
        private const int ListRows = 7, EntryRows = 12, ProductRows = 11;
        private const float OrderPause = 1f;

        private readonly ListStore _store;
        private readonly IShop _shop;
        private readonly Func<double, string> _money;
        private readonly Action<string> _saveFailed;
        private readonly Action<ShoppingList> _clipboard;
        private Action _pending;
        private ShoppingList _current, _ask;
        private string _search = "", _source, _message = "";
        private bool _messageOk, _confirmDelete, _confirmClear, _dirty;
        private int _listTop, _entryTop, _productTop;
        private float _pause;
        private IReadOnlyList<Product> _seen;
        private List<string> _sources;
        private List<Product> _hits;
        private string _hitsFor;

        public string Title => "Einkaufslisten";

        public ListsView(ListStore store, IShop shop, Func<double, string> money, Action<string> saveFailed, Action<ShoppingList> clipboard = null)
        {
            _store = store; _shop = shop; _money = money; _saveFailed = saveFailed; _clipboard = clipboard;
            _current = store.Lists.FirstOrDefault();
        }

        public void Tick(float dt) { if (_pause > 0) _pause -= dt; }

        public void Leave() { _ask = null; Save(); }

        public bool Back()
        {
            if (_ask == null && !_confirmDelete && !_confirmClear) return false;
            _ask = null;
            _confirmDelete = _confirmClear = false;
            return true;
        }

        private void Save()
        {
            if (!_dirty) return;
            try { _store.Save(); _dirty = false; }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Say("Die Listen konnten nicht gespeichert werden: " + e.Message, false);
                _saveFailed(e.Message);
            }
        }

        private void Say(string text, bool ok) { _message = text; _messageOk = ok; }

        private void Change(Action a) { a(); _dirty = true; Save(); }

        public void Draw(ICanvas canvas)
        {
            _pending = null;
            // Waehrend der Rueckfrage reagiert nur die Rueckfrage.
            var c = _ask == null ? canvas : new StillCanvas(canvas);
            DrawLists(c);
            DrawEntries(c);
            DrawCatalog(c);
            c.Fill(new Box(50, 1000, 1820, 54), Panel);
            c.Text(new Box(70, 1000, 1780, 54), _message, 22, _messageOk ? GreenHot : Red, Align.Left, true);
            if (_ask != null) DrawQuestion(canvas);
            // Erst nach dem Zeichnen, damit sich die Listen nicht mitten im Bild aendern.
            _pending?.Invoke();
        }

        private void DrawLists(ICanvas c)
        {
            c.Fill(new Box(50, 100, 560, 880), Panel);
            c.Text(new Box(70, 110, 400, 50), "Meine Listen", 26, White, Align.Left, true);
            var area = new Box(70, 170, 530, ListRows * 102);
            Scroll(c, area, ref _listTop, _store.Lists.Count, ListRows);
            if (_store.Lists.Count == 0)
                c.Text(new Box(70, 170, 510, 120), "Noch keine Liste. Lege unten eine an und füge rechts Waren hinzu.", 22, Muted, Align.Left, false, true);
            for (int i = 0; i < ListRows && _listTop + i < _store.Lists.Count; i++)
            {
                var list = _store.Lists[_listTop + i];
                var b = new Box(70, 170 + i * 102, 510, 94);
                var open = new Box(b.X, b.Y, 340, b.H);
                var q = Ordering.Quote(list, _shop);
                c.Fill(b, list == _current || c.Hover(open) ? RowHot : Row);
                if (list == _current) c.Fill(new Box(b.X, b.Y, 6, b.H), Gold);
                c.Text(new Box(b.X + 20, b.Y + 8, 316, 42), list.Name, 24, White, Align.Left, true);
                c.Text(new Box(b.X + 20, b.Y + 50, 316, 34), Boxes(q.Boxes) + "  ·  " + _money(q.Total), 19, q.Total > _shop.Money ? Red : Muted);
                if (c.Click(open)) _pending = () => Select(list);
                if (Button(c, new Box(b.X + 350, b.Y + 14, 146, 66), "Bestellen", Green, GreenHot, q.Items.Count > 0 && _pause <= 0)) _pending = () => Ask(list);
            }
            if (Button(c, new Box(70, 904, 510, 58), "+ Neue Liste", Row, RowHot))
                _pending = () => { ShoppingList added = null; Change(() => added = _store.Add()); Select(added); _listTop = int.MaxValue / 2; };
        }

        private static string Boxes(int n) => n + (n == 1 ? " Karton" : " Kartons");

        private void Select(ShoppingList list) { _current = list; _entryTop = 0; _confirmDelete = _confirmClear = false; }

        private void Ask(ShoppingList list)
        {
            // Reicht das Geld nicht, gibt es nichts zu bestaetigen, nur die Meldung.
            if (Ordering.Quote(list, _shop).Total > _shop.Money) { Order(list); return; }
            Say("", true);
            _ask = list;
        }

        /// <summary>Liegt mittig und damit neben den Bestellknoepfen, damit ein Doppelklick nichts bestaetigt.</summary>
        private void DrawQuestion(ICanvas c)
        {
            var list = _ask;
            var q = Ordering.Quote(list, _shop);
            var b = new Box(630, 330, 660, 340);
            c.Fill(new Box(0, 100, 1920, 980), new Rgba(0x10191F, 0.7f));
            c.Fill(b, Panel);
            c.Frame(b, Gold, 2);
            c.Text(new Box(b.X + 30, b.Y + 22, 600, 44), "Wirklich bestellen?", 30, White, Align.Left, true);
            c.Text(new Box(b.X + 30, b.Y + 76, 600, 40), list.Name, 26, Gold, Align.Left, true);
            c.Text(new Box(b.X + 30, b.Y + 120, 600, 34), Boxes(q.Boxes) + " für " + _money(q.Total) + (q.Delivery > 0 ? " inkl. Lieferung" : ""), 22, White);
            c.Text(new Box(b.X + 30, b.Y + 156, 600, 30), "Danach bleiben dir " + _money(_shop.Money - q.Total) + ".", 20, Muted);
            if (q.Skipped.Count > 0) c.Text(new Box(b.X + 30, b.Y + 188, 600, 30), "Nicht freigeschaltet und ausgelassen: " + q.Skipped.Count, 18, Red);
            if (Button(c, new Box(b.X + 30, b.Y + 244, 290, 66), "Abbrechen", Row, RowHot)) _pending = () => _ask = null;
            if (Button(c, new Box(b.X + 340, b.Y + 244, 290, 66), "Ja, bestellen", Green, GreenHot, q.Items.Count > 0)) _pending = () => { _ask = null; Order(list); };
        }

        private void Order(ShoppingList list)
        {
            // Ein Doppelklick soll nicht zweimal bestellen.
            _pause = OrderPause;
            var r = Ordering.Order(list, _shop, _money);
            Say(r.Message, r.Ok);
        }

        private void DrawEntries(ICanvas c)
        {
            c.Fill(new Box(630, 100, 610, 880), Panel);
            var list = _current;
            if (list == null) { c.Text(new Box(650, 170, 570, 50), "Keine Liste gewählt", 22, Muted); return; }
            string name = c.Input(new Box(650, 112, _clipboard == null ? 420 : 260, 46), "name", list.Name, 24, 40);
            if (name != list.Name) { list.Name = name; _dirty = true; }
            if (_clipboard != null && Button(c, new Box(920, 112, 150, 46), "Klemmbrett", Green, GreenHot, true, 20)) _pending = () => _clipboard(list);
            if (Button(c, new Box(1080, 112, 140, 46), _confirmDelete ? "Wirklich?" : "Löschen", _confirmDelete ? Red : Row, _confirmDelete ? Red : RowHot, true, 20))
                _pending = () =>
                {
                    if (!_confirmDelete) { _confirmDelete = true; _confirmClear = false; return; }
                    Change(() => _store.Lists.Remove(list));
                    Select(_store.Lists.FirstOrDefault());
                };

            var area = new Box(650, 170, 580, EntryRows * 60);
            Scroll(c, area, ref _entryTop, list.Entries.Count, EntryRows);
            if (list.Entries.Count == 0) c.Text(new Box(650, 170, 560, 100), "Diese Liste ist leer. Klicke rechts auf eine Ware, um sie hinzuzufügen.", 22, Muted, Align.Left, false, true);
            for (int i = 0; i < EntryRows && _entryTop + i < list.Entries.Count; i++)
            {
                var e = list.Entries[_entryTop + i];
                var p = _shop.Find(e.Key);
                bool ok = p != null && p.Unlocked;
                float y = 170 + i * 60;
                c.Fill(new Box(650, y, 560, 54), Row);
                c.Text(new Box(664, y + 2, 300, 30), p?.Name ?? e.Name ?? e.Key, 19, ok ? White : Off, Align.Left, true);
                c.Text(new Box(664, y + 29, 300, 22), p == null ? "gibt es nicht mehr" : !ok ? "nicht freigeschaltet" : _money(p.Price * e.Boxes), 16, ok ? Muted : Red);
                // Fuer verschwundene Waren reicht der Eintrag selbst, damit man sie entfernen kann.
                var target = p ?? new Product { Key = e.Key, Name = e.Name };
                if (Button(c, new Box(972, y + 7, 44, 40), "−", Panel, RowHot)) _pending = () => Change(() => list.Set(target, e.Boxes - 1));
                c.Text(new Box(1018, y + 7, 52, 40), e.Boxes.ToString(), 22, White, Align.Center, true);
                if (Button(c, new Box(1072, y + 7, 44, 40), "+", Panel, RowHot, e.Boxes < ShoppingList.MaxBoxes)) _pending = () => Change(() => list.Set(target, e.Boxes + 1));
                if (Button(c, new Box(1136, y + 7, 60, 40), "×", Panel, Red)) _pending = () => Change(() => list.Set(target, 0));
            }
            var q = Ordering.Quote(list, _shop);
            if (Button(c, new Box(650, 904, 180, 58), _confirmClear ? "Wirklich?" : "Liste leeren", _confirmClear ? Red : Row, _confirmClear ? Red : RowHot, list.Entries.Count > 0, 20))
                _pending = () =>
                {
                    if (!_confirmClear) { _confirmClear = true; _confirmDelete = false; return; }
                    Change(() => list.Entries.Clear());
                    Select(list);
                };
            c.Text(new Box(840, 902, 370, 34), "Summe " + _money(q.Total), 24, q.Total > _shop.Money ? Red : Gold, Align.Right, true);
            if (q.Delivery > 0) c.Text(new Box(840, 936, 370, 26), "inkl. Lieferung " + _money(q.Delivery), 17, Muted, Align.Right);
        }

        private void DrawCatalog(ICanvas c)
        {
            c.Fill(new Box(1260, 100, 610, 880), Panel);
            c.Text(new Box(1280, 110, 130, 50), "Waren", 26, White, Align.Left, true);
            string search = c.Input(new Box(1420, 112, 430, 46), "suche", _search, 22, 40);
            if (search != _search) { _search = search; _productTop = 0; }
            if (_search.Length == 0) c.Text(new Box(1434, 112, 400, 46), "Suchen …", 22, Off);
            // Nur neu filtern, wenn sich Waren, Suche oder Filter geaendert haben.
            var all = _shop.Products;
            if (!ReferenceEquals(all, _seen)) { _seen = all; _hits = null; _sources = new List<string> { null }; _sources.AddRange(all.Where(p => p.Unlocked).Select(p => p.Source).Distinct()); }
            var sources = _sources;
            int at = Math.Max(0, sources.IndexOf(_source));
            _source = sources[at];
            if (Button(c, new Box(1280, 170, 50, 50), "‹", Row, RowHot, sources.Count > 2)) _pending = () => { _source = sources[(at + sources.Count - 1) % sources.Count]; _productTop = 0; };
            c.Text(new Box(1340, 170, 440, 50), _source ?? "Alle Mods", 22, Gold, Align.Center, true);
            if (Button(c, new Box(1790, 170, 50, 50), "›", Row, RowHot, sources.Count > 2)) _pending = () => { _source = sources[(at + 1) % sources.Count]; _productTop = 0; };
            if (_hits == null || _hitsFor != _source + "|" + _search)
            {
                _hitsFor = _source + "|" + _search;
                _hits = all.Where(p => p.Unlocked && (_source == null || p.Source == _source) && p.Name.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            }
            var hits = _hits;
            var area = new Box(1280, 236, 580, ProductRows * 66);
            Scroll(c, area, ref _productTop, hits.Count, ProductRows);
            if (hits.Count == 0) c.Text(new Box(1280, 236, 560, 50), "Keine freigeschaltete Ware gefunden.", 22, Muted);
            for (int i = 0; i < ProductRows && _productTop + i < hits.Count; i++)
            {
                var p = hits[_productTop + i];
                var b = new Box(1280, 236 + i * 66, 560, 60);
                bool can = _current != null;
                c.Fill(b, can && c.Hover(b) ? RowHot : Row);
                c.Text(new Box(b.X + 14, b.Y + 4, 430, 30), p.Name, 20, White, Align.Left, true);
                c.Text(new Box(b.X + 14, b.Y + 33, 430, 22), p.UnitsPerBox + " Stück  ·  " + _money(p.Price) + (_source == null ? "  ·  " + p.Source : ""), 16, Muted);
                int n = can ? _current.Count(p.Key) : 0;
                c.Text(new Box(b.X + 440, b.Y, 104, 60), n > 0 ? n + "  +" : "+", 24, n > 0 ? Gold : Muted, Align.Right, true);
                var list = _current;
                if (can && c.Click(b)) _pending = () => Change(() => list.Set(p, n + 1));
            }
        }
    }
}

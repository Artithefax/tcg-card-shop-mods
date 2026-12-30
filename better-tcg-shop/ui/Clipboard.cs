using System;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Klemmbrett fuer den Gang durch den Laden: Ware am Preisschild anvisieren, Kartons auf eine Einkaufsliste setzen.</summary>
    public sealed class Clipboard
    {
        /// <summary>Entsteht beim ersten Eintrag, wenn es noch keine Liste gibt.</summary>
        public const string ListName = "Klemmbrett";

        private static readonly Rgba Paper = new Rgba(0xF1EBDD), Wood = new Rgba(0x7A5232), Clip = new Rgba(0xA9B4BA), Ink = new Rgba(0x26323A), Faint = new Rgba(0x6E7470),
            Rule = new Rgba(0xCFC6B2), Good = new Rgba(0x1F7A45), Bad = new Rgba(0xB23A2A);

        private readonly ListStore _store;
        private readonly IShop _shop;
        private readonly Func<double, string> _money;
        private readonly Action _save;
        private ShoppingList _list;
        private string _name, _small, _big, _key, _note = "";
        private const float ConfirmTime = 3;
        private float _confirm;
        private Room _space = new Room();

        public Clipboard(ListStore store, IShop shop, Func<double, string> money, Action save)
        {
            _store = store; _shop = shop; _money = money; _save = save;
        }

        public ShoppingList List
        {
            get => _list != null && _store.Lists.Contains(_list) ? _list : _list = _store.Lists.FirstOrDefault();
            set { _list = value; _confirm = 0; }
        }

        /// <summary>Die gewaehlte Verpackung, null ohne bestellbare Ware.</summary>
        public Product Chosen => _key == null ? null : _shop.Find(_key);
        public bool HasItem => _name != null;

        /// <summary>
        /// Rastet auf eine Ware ein. here ist die Kartongroesse, die im anvisierten Lagerfach steht, oder null ohne Karton;
        /// dann gilt wie beim Scanner des Spiels der groessere Karton.
        /// </summary>
        public void Aim(string name, string smallKey, string bigKey, bool? hereBig, Room space)
        {
            _name = name; _small = smallKey; _big = bigKey;
            _space = space;
            bool big = hereBig ?? true;
            string wanted = big ? bigKey : smallKey, other = big ? smallKey : bigKey;
            _key = Can(wanted) ? wanted : Can(other) ? other : null;
            _note = _key == null ? "Nicht freigeschaltet" : hereBig == null ? "" : _key == wanted ? "Größe wie im Regal" : "Größe im Regal ist nicht bestellbar";
        }

        /// <summary>Frischt Bestand und Platz auf, ohne die Auswahl zu aendern.</summary>
        public void Refresh(Room space) => _space = space;

        public void Release() { _name = _small = _big = _key = null; _note = ""; }

        private bool Can(string key) => key != null && _shop.Find(key)?.Unlocked == true;

        public bool CanSwitch => Can(_small) && Can(_big);

        /// <summary>Wechselt zwischen kleinem und grossem Karton, wenn es beide gibt.</summary>
        public void SwitchSize()
        {
            if (!CanSwitch) return;
            _key = _key == _big ? _small : _big;
            _note = "Größe von Hand gewählt";
        }

        public void SwitchList(int step)
        {
            _confirm = 0;
            int n = _store.Lists.Count;
            if (n > 0) _list = _store.Lists[((_store.Lists.IndexOf(List) + step) % n + n) % n];
        }

        public void Tick(float dt) { if (_confirm > 0) _confirm -= dt; }

        /// <summary>Leert die Liste erst beim zweiten Druck kurz hintereinander. true, wenn sie geleert wurde.</summary>
        public bool Clear()
        {
            if (List == null || List.Entries.Count == 0) return false;
            if (_confirm <= 0) { _confirm = ConfirmTime; return false; }
            _confirm = 0;
            List.Entries.Clear();
            _save();
            return true;
        }

        /// <summary>false, wenn sich nichts geaendert hat.</summary>
        public bool Add(int boxes)
        {
            _confirm = 0;
            var p = Chosen;
            if (p == null) return false;
            if (List == null)
            {
                if (boxes <= 0) return false;
                _list = _store.Add();
                _list.Name = ListName;
            }
            int old = List.Count(p.Key);
            List.Set(p, old + boxes);
            if (List.Count(p.Key) == old) return false;
            _save();
            return true;
        }

        private static void Stock(ICanvas c, float x, float y, string label, int now, int max, string free)
        {
            c.Text(new Box(x, y, 80, 28), label, 18, Faint);
            c.Text(new Box(x + 80, y, 130, 28), now + " / " + max, 19, Ink, Align.Left, true);
            c.Text(new Box(x + 210, y, 142, 28), max == 0 ? "kein Fach" : free, 18, Faint, Align.Right);
        }

        public void Draw(ICanvas c)
        {
            const float x = 1450, w = 420, y = 200;
            c.Fill(new Box(x, y, w, 684), Wood);
            c.Fill(new Box(x + 14, y + 26, w - 28, 644), Paper);
            c.Fill(new Box(x + 130, y - 14, 160, 50), Clip);
            c.Fill(new Box(x + 150, y + 2, 120, 8), Faint);

            float l = x + 34, iw = w - 68;
            var list = List;
            c.Text(new Box(l, y + 46, iw, 38), list?.Name ?? ListName, 26, Ink, Align.Left, true);
            var q = list == null ? new Quote() : Ordering.Quote(list, _shop);
            c.Text(new Box(l, y + 84, iw, 28), q.Boxes + (q.Boxes == 1 ? " Karton" : " Kartons") + "  ·  " + _money(q.Total), 19, q.Total > _shop.Money ? Bad : Faint);
            c.Fill(new Box(l, y + 122, iw, 2), Rule);

            var p = Chosen;
            if (!HasItem) c.Text(new Box(l, y + 140, iw, 120), "Schau auf ein Preisschild am Verkaufs- oder Lagerregal.", 22, Faint, Align.Left, false, true);
            else
            {
                c.Text(new Box(l, y + 130, iw, 72), _name, 24, Ink, Align.Left, true, true);
                bool big = _key == null || _key == _big;
                int free = _space.FreeBoxes(big);
                Stock(c, l, y + 206, "Verkauf", _space.Shelf, _space.ShelfMax, "frei " + Math.Max(0, _space.ShelfMax - _space.Shelf));
                Stock(c, l, y + 234, "Lager", _space.Stored, _space.StorageMax(big), "noch " + free + (free == 1 ? " Karton" : " Kartons"));
                if (_space.Loose > 0) c.Text(new Box(l, y + 262, iw, 26), "+ " + _space.Loose + " Stück noch nicht eingelagert", 17, Faint);
                if (p != null)
                {
                    c.Text(new Box(l, y + 296, iw, 34), p.UnitsPerBox + "er Karton  ·  " + _money(p.Price), 23, Ink, Align.Left, true);
                    int n = list?.Count(p.Key) ?? 0;
                    c.Text(new Box(l, y + 360, 120, 80), n.ToString(), 60, n > 0 ? Good : Faint, Align.Left, true);
                    c.Text(new Box(l + 120, y + 360, iw - 120, 40), n == 1 ? "Karton" : "Kartons", 22, Ink, Align.Left, true);
                    c.Text(new Box(l + 120, y + 398, iw - 120, 34), "= " + n * p.UnitsPerBox + " Stück", 20, Faint);
                    if (n > free && _space.StorageMax(big) > 0) c.Text(new Box(l, y + 438, iw, 26), "Mehr, als im Lagerregal frei ist", 17, Bad);
                }
                c.Text(new Box(l, y + 328, iw, 26), _note, 17, p == null ? Bad : Faint);
            }
            c.Fill(new Box(l, y + 470, iw, 2), Rule);
            string[] help = { "Linksklick / Rechtsklick", "+1 / −1", "Mausrad", "Menge", "Mausrad drücken", CanSwitch || !HasItem ? "Kartongröße" : "nur eine Größe", "Bild auf / ab", "Liste wechseln", "Entf", _confirm > 0 ? "Wirklich? Entf" : "Liste leeren" };
            for (int i = 0; i < help.Length; i += 2)
            {
                float hy = y + 476 + i * 17;
                c.Text(new Box(l, hy, 205, 34), help[i], 17, Ink);
                c.Text(new Box(l + 205, hy, iw - 205, 34), help[i + 1], 17, _confirm > 0 && i == help.Length - 2 ? Bad : Faint, Align.Right, _confirm > 0 && i == help.Length - 2);
            }
        }
    }
}

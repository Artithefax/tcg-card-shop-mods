using System;
using System.Collections.Generic;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Lageruebersicht mit Mindestbestand und Nachbestellen.</summary>
    public sealed class StockPage : IPage
    {
        private const int Rows = 13;
        private readonly IWares _wares; private readonly Settings _settings; private readonly ListStore _store; private readonly IShop _shop;
        private readonly Action _save;
        private readonly Action _hang, _takeDown; private readonly Func<bool> _hung;
        private string _search = "", _message = "";
        private bool _ok, _scarceOnly;
        private int _top;

        /// <param name="save">Speichert Einstellungen und Listen.</param>
        public StockPage(IWares wares, Settings settings, ListStore store, IShop shop, Action save, Action hang = null, Action takeDown = null, Func<bool> hung = null) { _hang = hang; _takeDown = takeDown; _hung = hung; _wares = wares; _settings = settings; _store = store; _shop = shop; _save = save; }

        public string Title => "Lager";
        public void Tick(float dt) { }
        public void Leave() => _save();
        public bool Back() => false;

        public void Draw(ICanvas c)
        {
            Action todo = null;
            c.Fill(new Box(50, 100, 1820, 880), Panel);
            string search = c.Input(new Box(70, 112, 480, 50), "lagersuche", _search, 22, 40);
            if (search != _search) { _search = search; _top = 0; }
            if (_search.Length == 0) c.Text(new Box(84, 112, 440, 50), "Suchen …", 22, Off);
            var scarce = Restock.Scarce(_wares.Wares, _settings);
            if (Button(c, new Box(570, 112, 300, 50), _scarceOnly ? "Alles zeigen" : "Nur Knappes zeigen", Row, RowHot)) todo = () => { _scarceOnly = !_scarceOnly; _top = 0; };
            if (Button(c, new Box(1390, 112, 450, 50), "Knappes auf Liste setzen (" + scarce.Count + ")", Green, GreenHot, scarce.Count > 0)) todo = Fill;

            if (_hang != null)
            {
                bool hung = _hung();
                if (Button(c, new Box(890, 112, hung ? 310 : 480, 50), hung ? "Regal-Tafel umhängen" : "Regal-Tafel an die Wand hängen", Row, RowHot)) todo = _hang;
                if (hung && Button(c, new Box(1210, 112, 160, 50), "Abnehmen", Row, RowHot)) todo = _takeDown;
            }

            Cell(c, 84, 172, 600, "Ware", Muted, false, Align.Left);
            Cell(c, 760, 172, 150, "Regal", Muted); Cell(c, 930, 172, 150, "Lager", Muted); Cell(c, 1100, 172, 150, "Gesamt", Muted);
            Cell(c, 1420, 172, 400, "Mindestbestand", Muted, false, Align.Center);
            var rows = (_scarceOnly ? scarce : _wares.Wares).Where(w => w.Name.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            Scroll(c, new Box(70, 226, 1790, Rows * 57), ref _top, rows.Count, Rows);
            if (rows.Count == 0) Cell(c, 84, 226, 900, _scarceOnly ? "Nichts ist knapp." : "Keine Ware gefunden.", Muted, false, Align.Left);
            for (int i = 0; i < Rows && _top + i < rows.Count; i++)
            {
                var w = rows[_top + i];
                float y = 226 + i * 57;
                int min = _settings.MinimumOf(w.Key);
                c.Fill(new Box(70, y, 1770, 51), Row);
                Cell(c, 84, y, 660, w.Name, White, true, Align.Left);
                Cell(c, 760, y, 150, w.Shelf.ToString(), White); Cell(c, 930, y, 150, w.Storage.ToString(), White);
                Cell(c, 1100, y, 150, w.Total.ToString(), w.Total < min ? Red : White, true);
                if (w.Total < min) Cell(c, 1270, y, 130, "knapp", Red, true, Align.Center);
                Step(-10, 1420, "−10"); Step(-1, 1490, "−"); Step(1, 1690, "+"); Step(10, 1760, "+10");
                Cell(c, 1560, y, 120, min == 0 ? "aus" : min.ToString(), min == 0 ? Off : Gold, true, Align.Center);
                void Step(int d, float x, string label)
                {
                    if (Button(c, new Box(x, y + 6, 60, 39), label, Panel, RowHot, d > 0 || min > 0, 20)) todo = () => _settings.SetMinimum(w.Key, min + d);
                }
            }
            Kit.Message(c, _message, _ok);
            todo?.Invoke();
        }

        private void Fill()
        {
            var list = Restock.Fill(_store, _wares.Wares, _settings, _shop, out var missing);
            _save();
            _ok = missing.Count == 0;
            _message = list.Entries.Count > 0 ? "„" + list.Name + "“ enthält jetzt " + list.Entries.Count + (list.Entries.Count == 1 ? " Ware." : " Waren.") : "Nichts davon ist bestellbar.";
            if (missing.Count > 0) _message += " Nicht bestellbar: " + string.Join(", ", missing) + ".";
        }
    }

    /// <summary>Alle Verkaufspreise auf einmal nach Marktpreis setzen.</summary>
    public sealed class PricePage : IPage
    {
        private const int Rows = 13;
        private readonly IWares _wares; private readonly Settings _settings; private readonly Func<double, string> _money; private readonly Action _save;
        private Dictionary<string, double> _undo;
        private string _message = "";
        private int _top;

        public PricePage(IWares wares, Settings settings, Func<double, string> money, Action save) { _wares = wares; _settings = settings; _money = money; _save = save; }

        public string Title => "Preise";
        public void Tick(float dt) { }
        public void Leave() => _save();
        public bool Back() => false;

        public void Draw(ICanvas c)
        {
            Action todo = null;
            c.Fill(new Box(50, 100, 1820, 880), Panel);
            c.Text(new Box(70, 112, 150, 50), "Marktpreis", 22, White, Align.Left, true);
            Step(-5, 230, "−5"); Step(-1, 296, "−");
            c.Text(new Box(362, 112, 130, 50), Pricing.Label(_settings), 26, Gold, Align.Center, true);
            Step(1, 498, "+"); Step(5, 564, "+5");
            void Step(int d, float x, string label) { if (Button(c, new Box(x, 112, 60, 50), label, Row, RowHot)) todo = () => _settings.Markup = Math.Max(-90, Math.Min(500, _settings.Markup + d)); }
            if (Button(c, new Box(660, 112, 330, 50), "Runden auf " + _money(_settings.Rounding / _wares.CurrencyRate), Row, RowHot))
                todo = () => _settings.Rounding = Pricing.Roundings[(Array.IndexOf(Pricing.Roundings, _settings.Rounding) + 1) % Pricing.Roundings.Length];
            int changes = _wares.Wares.Count(w => Pricing.Target(w, _settings, _wares.CurrencyRate) is double t && Math.Abs(t - w.SalePrice) >= 0.005);
            if (Button(c, new Box(1130, 112, 260, 50), "Rückgängig", Row, RowHot, _undo != null))
                todo = () => { Pricing.Restore(_wares, _undo); _undo = null; _message = "Die vorherigen Preise gelten wieder."; };
            if (Button(c, new Box(1410, 112, 430, 50), "Preise setzen (" + changes + ")", Green, GreenHot, changes > 0))
                todo = () => { _undo = Pricing.Apply(_wares, _settings); _message = _undo.Count + (_undo.Count == 1 ? " Preis" : " Preise") + " geändert."; };

            Cell(c, 84, 172, 600, "Ware", Muted, false, Align.Left);
            Cell(c, 900, 172, 220, "Marktpreis", Muted); Cell(c, 1180, 172, 220, "Dein Preis", Muted); Cell(c, 1460, 172, 220, "Neu", Muted);
            Scroll(c, new Box(70, 226, 1790, Rows * 57), ref _top, _wares.Wares.Count, Rows);
            for (int i = 0; i < Rows && _top + i < _wares.Wares.Count; i++)
            {
                var w = _wares.Wares[_top + i];
                float y = 226 + i * 57;
                var t = Pricing.Target(w, _settings, _wares.CurrencyRate);
                c.Fill(new Box(70, y, 1770, 51), Row);
                Cell(c, 84, y, 780, w.Name, White, true, Align.Left);
                Cell(c, 900, y, 220, t == null ? "–" : _money(w.MarketPrice), Muted); Cell(c, 1180, y, 220, _money(w.SalePrice), White);
                bool same = t == null || Math.Abs(t.Value - w.SalePrice) < 0.005;
                Cell(c, 1460, y, 220, same ? "bleibt" : _money(t.Value), same ? Off : Gold, true);
            }
            Kit.Message(c, _message, true);
            todo?.Invoke();
        }
    }
}

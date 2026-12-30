using System;
using System.Linq;
using BetterTcgShop.Core;
using static BetterTcgShop.Ui.Kit;

namespace BetterTcgShop.Ui
{
    /// <summary>Was der Bereich vom Angestellten im Laden braucht.</summary>
    public interface IBuyer
    {
        BuyerState State { get; }
        /// <summary>Was er gerade tut.</summary>
        string Doing { get; }
        double HireFee { get; }
        double DailySalary { get; }
        double LeftToday { get; }
        int OpenBoxes { get; }
        /// <summary>Kisten ausserhalb der Lagerregale.</summary>
        int LooseBoxes { get; }
        bool Hire(out string problem);
        void Fire();
    }

    /// <summary>Lager Chef einstellen und ihm sagen, was er tun soll.</summary>
    public sealed class BuyerPage : IPage
    {
        private readonly IBuyer _buyer; private readonly ListStore _store; private readonly Settings _settings;
        private readonly Func<double, string> _money; private readonly Func<double> _wallet;
        private string _message = "";
        private bool _ok, _confirm;

        public BuyerPage(IBuyer buyer, ListStore store, Settings settings, Func<double, string> money, Func<double> wallet) { _buyer = buyer; _store = store; _settings = settings; _money = money; _wallet = wallet; }

        public string Title => "Lager Chef";
        public void Tick(float dt) { }
        public void Leave() { _confirm = false; _message = ""; }
        public bool Back() { bool open = _confirm; _confirm = false; return open; }

        public void Draw(ICanvas c)
        {
            Action todo = null;
            var s = _buyer.State;

            // Links: Einstellen und was er gerade macht.
            c.Fill(new Box(50, 100, 560, 880), Panel);
            c.Text(new Box(70, 112, 520, 50), "Dein Lager Chef", 28, White, Align.Left, true);
            c.Text(new Box(70, 164, 520, 142), "Öffnet morgens den Laden, macht abends Licht, bezahlt Rechnungen, passt die Preise an, bestellt nach, räumt herumliegende Kisten ein, legt angebrochene zusammen und beendet den Tag, wenn alle Kunden weg sind.", 20, Muted, Align.Left, false, true);
            Fact(c, 310, "Lohn pro Tag", _money(s.Hired ? s.Salary : _buyer.DailySalary));
            if (!s.Hired) Fact(c, 366, "Einmalig beim Einstellen", _money(_buyer.HireFee));
            else
            {
                Fact(c, 366, "Heute noch frei", _money(_buyer.LeftToday));
                Fact(c, 422, "Kisten zum Zusammenlegen", _buyer.OpenBoxes.ToString());
                Fact(c, 478, "Herumliegende Kisten", _buyer.LooseBoxes.ToString());
                c.Text(new Box(70, 556, 520, 34), "Gerade", 20, Muted);
                c.Text(new Box(70, 592, 520, 120), _buyer.Doing, 24, Gold, Align.Left, true, true);
            }
            if (Toggle(c, 790, "Sicherheitsweste und Klemmbrett", s.Uniform, 70, 520)) todo = () => s.Uniform = !s.Uniform;
            bool can = s.Hired || _wallet() >= _buyer.HireFee;
            string label = s.Hired ? (_confirm ? "Wirklich entlassen?" : "Entlassen") : _confirm ? "Ja, für " + _money(_buyer.HireFee) + " einstellen" : "Einstellen";
            if (Button(c, new Box(70, 904, 520, 58), label, s.Hired ? _confirm ? Red : Row : Green, s.Hired ? _confirm ? Red : RowHot : GreenHot, can)) todo = Press;
            if (!can) c.Text(new Box(70, 860, 520, 40), "Dafür reicht dein Geld nicht.", 20, Red);

            // Mitte: Auftraege.
            c.Fill(new Box(630, 100, 610, 880), Panel);
            c.Text(new Box(650, 112, 570, 50), "Aufgaben", 28, White, Align.Left, true);
            if (Toggle(c, 170, "Morgens den Laden öffnen", s.Opens)) todo = () => s.Opens = !s.Opens;
            if (Toggle(c, 213, "Abends das Licht einschalten", s.Lights)) todo = () => s.Lights = !s.Lights;
            if (Toggle(c, 256, "Tag beenden, wenn alle weg sind", s.Closes)) todo = () => s.Closes = !s.Closes;
            if (Toggle(c, 299, "Tagesbericht überspringen", s.SkipsReport)) todo = () => s.SkipsReport = !s.SkipsReport;
            if (Toggle(c, 342, "Miete, Strom und Gehälter bezahlen", s.PaysBills)) todo = () => s.PaysBills = !s.PaysBills;
            if (Toggle(c, 385, "Preise anpassen (Marktpreis " + Pricing.Label(_settings) + ")", s.SetsPrices)) todo = () => s.SetsPrices = !s.SetsPrices;
            if (Toggle(c, 428, "Nachbestellen", s.Buys)) todo = () => s.Buys = !s.Buys;
            if (Toggle(c, 471, "Herumliegende Kisten einräumen", s.Collects)) todo = () => s.Collects = !s.Collects;
            if (Toggle(c, 514, "Kisten umpacken", s.Repacks)) todo = () => s.Repacks = !s.Repacks;

            c.Text(new Box(650, 556, 570, 38), "Höchstens ausgeben pro Tag", 22, White, Align.Left, true);
            Step(-5000, 650, "−5000"); Step(-500, 750, "−500"); Step(500, 1030, "+500"); Step(5000, 1130, "+5000");
            c.Text(new Box(845, 594, 180, 52), _money(s.Limit), 24, Gold, Align.Center, true);
            void Step(double by, float x, string text) { if (Button(c, new Box(x, 594, 92, 52), text, Row, RowHot, by > 0 ? s.Limit < BuyerState.MaxLimit : s.Limit > 0, 19)) todo = () => s.ChangeLimit(by); }

            c.Text(new Box(650, 654, 570, 40), "Im Lager vorrätig halten", 22, White, Align.Left, true);
            int at = _store.Lists.FindIndex(l => l.Name == s.List);
            if (Button(c, new Box(650, 694, 60, 56), "‹", Row, RowHot, _store.Lists.Count > 0)) todo = () => Choose(at - 1);
            c.Fill(new Box(720, 694, 430, 56), Row);
            c.Text(new Box(730, 694, 410, 56), at < 0 ? "Keine Liste" : _store.Lists[at].Name, 22, at < 0 ? Muted : Gold, Align.Center, true);
            if (Button(c, new Box(1160, 694, 60, 56), "›", Row, RowHot, _store.Lists.Count > 0)) todo = () => Choose(at + 1);
            c.Text(new Box(650, 756, 570, 80), at < 0 ? "Wähle eine Einkaufsliste, wenn er deren Kartons immer im Lager vorrätig halten soll."
                : "Er hält von jeder Ware so viele Kartons im Lager, wie auf der Liste stehen.", 20, Muted, Align.Left, false, true);
            int minimums = _settings.Minimum.Count;
            c.Text(new Box(650, 826, 570, 80), "Zusätzlich achtet er auf deine Mindestbestände aus dem Bereich „Lager“ (" + (minimums == 0 ? "noch keine gesetzt" : minimums + " gesetzt") + ").", 20, Muted, Align.Left, false, true);
            if (s.Buys && at < 0 && minimums == 0) c.Text(new Box(650, 896, 570, 80), "Ohne Liste und Mindestbestand gibt es für ihn nichts zu bestellen.", 20, Red, Align.Left, true, true);

            // Rechts: was er getan hat.
            c.Fill(new Box(1260, 100, 610, 880), Panel);
            c.Text(new Box(1280, 112, 570, 50), "Notizbuch", 28, White, Align.Left, true);
            if (s.Notes.Count == 0) c.Text(new Box(1280, 180, 570, 80), "Noch keine Einträge.", 20, Muted, Align.Left, false, true);
            for (int i = 0; i < s.Notes.Count && i < BuyerState.KeepNotes; i++)
            {
                c.Fill(new Box(1280, 176 + i * 65, 570, 60), Row);
                c.Text(new Box(1292, 178 + i * 65, 546, 56), s.Notes[i], 17, White, Align.Left, false, true);
            }
            Kit.Message(c, _message, _ok);
            todo?.Invoke();
        }

        /// <summary>Hinweis im Laden, bevor er den Tag beendet.</summary>
        public static void DrawClosing(ICanvas c, double left)
        {
            c.Fill(new Box(610, 60, 700, 96), Panel);
            c.Text(new Box(630, 68, 660, 44), "Der Lager Chef beendet den Tag in " + (int)Math.Ceiling(left) + " s", 25, Gold, Align.Center, true);
            c.Text(new Box(630, 110, 660, 36), "Rücktaste: heute nicht", 20, White, Align.Center);
        }

        private void Choose(int at)
        {
            // Eine Stelle vor der ersten und hinter der letzten Liste steht "Keine Liste".
            if (at < -1) at = _store.Lists.Count - 1;
            _buyer.State.List = at < 0 || at >= _store.Lists.Count ? null : _store.Lists[at].Name;
        }

        private void Press()
        {
            if (!_confirm) { _confirm = true; _message = ""; return; }
            _confirm = false;
            if (_buyer.State.Hired) { _buyer.Fire(); _ok = true; _message = "Der Lager Chef ist entlassen."; return; }
            _ok = _buyer.Hire(out var problem);
            _message = _ok ? "Eingestellt. Er kommt gleich zur Arbeit." : problem;
        }

        private static void Fact(ICanvas c, float y, string name, string value)
        {
            c.Fill(new Box(70, y, 520, 50), Row);
            c.Text(new Box(84, y, 320, 50), name, 20, Muted);
            c.Text(new Box(390, y, 186, 50), value, 21, White, Align.Right, true);
        }

        private static bool Toggle(ICanvas c, float y, string name, bool on, float x = 650, float width = 570)
        {
            var b = new Box(x, y, width, 39);
            c.Fill(b, c.Hover(b) ? RowHot : Row);
            c.Text(new Box(x + 16, y, 440, 39), name, 22, White, Align.Left, true);
            c.Text(new Box(x + width - 140, y, 124, 39), on ? "an" : "aus", 22, on ? GreenHot : Off, Align.Right, true);
            return c.Click(b);
        }
    }
}

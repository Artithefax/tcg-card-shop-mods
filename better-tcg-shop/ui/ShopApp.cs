using System;

namespace BetterTcgShop.Ui
{
    /// <summary>Ein Bereich der App. Neue Funktionen kommen als eigener Bereich dazu und kennen die anderen nicht.</summary>
    public interface IPage
    {
        string Title { get; }
        void Tick(float dt);
        /// <summary>Zeichnet in die Flaeche unter der Kopfzeile (ab Y = 100).</summary>
        void Draw(ICanvas c);
        /// <summary>Beim Wechsel in einen anderen Bereich und beim Schliessen, z. B. zum Speichern.</summary>
        void Leave();
        /// <summary>Ein Schritt zurueck (Escape): bricht eine offene Rueckfrage ab. false, wenn nichts offen war.</summary>
        bool Back();
    }

    /// <summary>
    /// Ein Tastendruck kommt ueber zwei Wege an (Input und IMGUI-Ereignis) und wiederholt sich beim Festhalten.
    /// Er soll trotzdem nur einmal zaehlen, sonst schliesst ein Escape erst die Rueckfrage und gleich danach die App.
    /// </summary>
    public sealed class KeyLatch
    {
        /// <summary>Falls das Loslassen nicht ankommt. Laenger als die Pause vor der ersten Wiederholung in Windows.</summary>
        public const float Timeout = 1.2f;
        private float _until = float.MinValue;

        public bool Press(float now)
        {
            bool first = now >= _until;
            _until = now + Timeout;
            return first;
        }

        public void Release() => _until = float.MinValue;
    }

    /// <summary>Rahmen der App: Kopfzeile, Reiter und Schliessen.</summary>
    public sealed class ShopApp
    {
        private static readonly Rgba Ground = new Rgba(0x10191F, 0.97f), Tab = new Rgba(0x233640), Hot = new Rgba(0x2E4753), White = new Rgba(0xF2F6F8), Gold = new Rgba(0xF0C35A);
        private readonly IPage[] _pages;
        private readonly Func<string> _money;
        private int _at;

        public bool Closed { get; private set; }

        public ShopApp(Func<string> money, params IPage[] pages) { _money = money; _pages = pages; }

        /// <summary>Oeffnet die App gleich in diesem Bereich.</summary>
        public void Show(string title) { int i = Array.FindIndex(_pages, p => p.Title == title); if (i >= 0) _at = i; }

        public void Tick(float dt) => _pages[_at].Tick(dt);

        /// <summary>Escape: erst eine offene Rueckfrage abbrechen, sonst die App schliessen.</summary>
        public void Back() { if (!_pages[_at].Back()) Close(); }

        public void Close() { _pages[_at].Leave(); Closed = true; }

        public void Draw(ICanvas c)
        {
            int next = _at;
            c.Fill(new Box(0, 0, 1920, 1080), Ground);
            c.Text(new Box(50, 28, 440, 56), "Better TCG Shop", 40, White, Align.Left, true);
            // Bis zu fuenf Reiter; bei nur einem Bereich reicht der Titel.
            for (int i = 0; i < _pages.Length && _pages.Length > 1; i++)
            {
                var b = new Box(500 + i * 152, 32, 146, 50);
                c.Fill(b, i == _at || c.Hover(b) ? Hot : Tab);
                if (i == _at) c.Fill(new Box(b.X, b.Y + 46, b.W, 4), Gold);
                c.Text(b, _pages[i].Title, 18, White, Align.Center, true);
                if (c.Click(b)) next = i;
            }
            c.Text(new Box(1265, 28, 395, 56), "Guthaben: " + _money(), 26, Gold, Align.Right, true);
            var x = new Box(1680, 32, 190, 50);
            c.Fill(x, c.Hover(x) ? Hot : Tab);
            c.Text(x, "Schließen (Esc)", 20, White, Align.Center, true);
            bool close = c.Click(x);
            _pages[_at].Draw(c);
            if (close) { Close(); return; }
            if (next != _at) { _pages[_at].Leave(); _at = next; }
        }
    }
}

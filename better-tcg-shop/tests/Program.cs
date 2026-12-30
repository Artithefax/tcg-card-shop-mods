// Prueft Listen und Oberflaeche ohne das Spiel und schreibt eine Vorschau als HTML.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using BetterTcgShop.Core;
using BetterTcgShop.Ui;

sealed class FakeShop : IShop
{
    public List<Product> All = new List<Product>();
    public IReadOnlyList<Product> Products => All;
    public Product Find(string key) => All.FirstOrDefault(p => p.Key == key);
    public double Money { get; set; } = 5000;
    public double Fee;
    public int Orders;
    public string Problem;
    public double DeliveryFee(IReadOnlyList<KeyValuePair<Product, int>> i) => Fee;
    public bool Order(IReadOnlyList<KeyValuePair<Product, int>> i, double total, out string problem)
    { problem = Problem; if (problem != null) return false; Orders++; Money -= total; return true; }
}

sealed class Html : ICanvas
{
    public readonly StringBuilder Out = new StringBuilder();
    public readonly List<Box> Clicks = new List<Box>();
    public readonly Dictionary<string, string> Typed = new Dictionary<string, string>();
    public float X = -1, Y = -1; public bool Down; public int Wheel;
    static string F(float f) => f.ToString("0.##", CultureInfo.InvariantCulture);
    static string Col(Rgba c) => $"rgba({(int)(c.R * 255)},{(int)(c.G * 255)},{(int)(c.B * 255)},{F(c.A)})";
    static string Pos(Box b) { if (b.X < -1 || b.Y < -1 || b.X + b.W > 1921 || b.Y + b.H > 1081) throw new Exception("Ausserhalb"); return $"left:{F(b.X)}px;top:{F(b.Y)}px;width:{F(b.W)}px;height:{F(b.H)}px;"; }
    public void Fill(Box b, Rgba c) => Out.Append($"<div style='{Pos(b)}background:{Col(c)}'></div>");
    public void Frame(Box b, Rgba c, float t) => Out.Append($"<div style='{Pos(b)}box-sizing:border-box;border:{F(t)}px solid {Col(c)}'></div>");
    public void Text(Box b, string s, int size, Rgba c, Align a, bool bold, bool wrap) => Out.Append($"<div style='{Pos(b)}overflow:hidden;color:{Col(c)};font-size:{size}px;font-weight:{(bold ? 700 : 400)};justify-content:{(a == Align.Left ? "flex-start" : a == Align.Center ? "center" : "flex-end")};white-space:{(wrap ? "normal" : "nowrap")};align-items:{(b.H > 70 && wrap ? "flex-start" : "center")}'><span>{WebUtility.HtmlEncode(s)}</span></div>");
    public string Input(Box b, string id, string v, int size, int max) { Frame(b, new Rgba(0x9DB2BD), 1); Text(new Box(b.X + 12, b.Y, b.W - 24, b.H), v, size, new Rgba(0xFFFFFF), Align.Left, true, false); return Typed.TryGetValue(id, out var t) ? t : v; }
    public int Scroll(Box b) => Hover(b) ? Wheel : 0;
    public bool Hover(Box b) => X >= b.X && X < b.X + b.W && Y >= b.Y && Y < b.Y + b.H;
    public bool Click(Box b) { Clicks.Add(b); if (!Down || !Hover(b)) return false; Down = false; return true; }
}

sealed class FakeWares : IWares
{
    public List<Ware> All = new List<Ware>();
    public IReadOnlyList<Ware> Wares => All;
    public double CurrencyRate { get; set; } = 1;
    public void SetPrice(Ware w, double p) { if (!(p > 0)) throw new Exception("Preis"); w.SalePrice = p; }
}

sealed class FakePage : IPage
{
    public int Left, Drawn;
    public string Title => "Test";
    public void Tick(float dt) { }
    public void Draw(ICanvas c) => Drawn++;
    public void Leave() => Left++;
    public bool Back() => false;
}

sealed class FakeBuyer : IBuyer
{
    public FakeShop Shop; public int Hires;
    public BuyerState State { get; set; } = new BuyerState();
    public string Doing => "Bringt eine angebrochene Kiste zur nächsten.";
    public double HireFee => 1500; public double DailySalary => 420; public double LeftToday => State.LeftOn(40); public int OpenBoxes => 7; public int LooseBoxes => 12;
    public bool Hire(out string p) { p = null; if (Shop.Money < HireFee) { p = "Geld"; return false; } Hires++; Shop.Money -= HireFee; State.Hired = true; State.Salary = 420; return true; }
    public void Fire() => State.Hired = false;
}

static class Program
{
    static void BuyerChecks()
    {
        var shop = new FakeShop { Fee = 5, Money = 1e6 };
        Product P(string ware, int units, double price, string size = ":gross", bool open = true) { var p = new Product { Key = ware + size, WareKey = ware, Name = ware, UnitsPerBox = units, Price = price, Unlocked = open }; shop.All.Add(p); return p; }
        P("pack", 64, 200); P("pack", 32, 110, ":klein"); P("etb", 8, 300); P("deck", 18, 90); P("zu", 8, 10, ":gross", false);
        var wares = new List<Ware> { new Ware { Key = "pack", Shelf = 500, Storage = 65, OrderKey = "pack:gross" }, new Ware { Key = "etb", Storage = 0, Shelf = 3, OrderKey = "etb:gross" }, new Ware { Key = "deck", Storage = 40, OrderKey = "deck:gross" }, new Ware { Key = "alt" } };
        var set = new Settings(); var list = new ShoppingList();
        void L(string k, int n) => list.Entries.Add(new Entry { Key = k, Boxes = n });
        int N(BuyPlan b, string k) => b.Items.Where(i => i.Key.Key == k).Sum(i => i.Value);
        Is(Buying.Plan(wares, set, null, shop, 1e9).Items.Count == 0, "Ohne Auftrag kauft er nichts");
        L("pack:gross", 3); L("etb:gross", 2); L("deck:gross", 2); L("zu:gross", 4); L("weg:gross", 1);
        var b = Buying.Plan(wares, set, list, shop, 1e9);
        Is(N(b, "pack:gross") == 1 && N(b, "etb:gross") == 2 && N(b, "deck:gross") == 0 && b.Items.Count == 2 && b.Total == 805 && b.Waiting == 0, "Liste: nur ganze fehlende Kartons, Regal zaehlt nicht");
        b = Buying.Plan(wares, set, list, shop, 500); Is(b.Items.Single().Key.Key == "etb:gross" && b.Boxes == 1 && b.Total <= 500 && b.Waiting == 2, "Budget: Knappstes zuerst");
        b = Buying.Plan(wares, set, list, shop, 304.99); Is(b.Total <= 304.99 && N(b, "etb:gross") == 0 && N(b, "pack:gross") == 1, "Passt das Knappste nicht, dann das Naechste");
        Is(Buying.Plan(wares, set, list, shop, 0).Items.Count == 0, "Kein Budget");
        set.SetMinimum("etb", 20); set.SetMinimum("deck", 41); set.SetMinimum("alt", 5);
        b = Buying.Plan(wares, set, null, shop, 1e9); Is(N(b, "etb:gross") == 3 && N(b, "deck:gross") == 1, "Mindestbestand rundet auf");
        b = Buying.Plan(wares, set, list, shop, 1e9); Is(N(b, "etb:gross") == 3 && N(b, "deck:gross") == 1 && N(b, "pack:gross") == 1, "Liste und Mindestbestand bestellen nicht doppelt");
        L("pack:klein", 2); wares[0].Storage = 3 * 64 + 32; set = new Settings(); list.Entries.RemoveAll(e => e.Key.StartsWith("etb"));
        b = Buying.Plan(wares, set, list, shop, 1e9); Is(N(b, "pack:gross") == 0 && N(b, "pack:klein") == 1, "Zwei Groessen einer Ware");
        var s = new BuyerState { Limit = 100 }; s.Pay(3, 60); s.Pay(3, 10); Is(s.LeftOn(3) == 30 && s.LeftOn(4) == 100, "Tageslimit"); s.Pay(4, 5); Is(s.LeftOn(4) == 95, "Neuer Tag");
        s.ChangeLimit(-5000); Is(s.Limit == 0 && s.LeftOn(4) == 0, "Limit nie negativ"); for (int i = 0; i < 30; i++) s.Note("n" + i); s.Note("n29"); Is(s.Notes.Count == BuyerState.KeepNotes && s.Notes[0] == "n29" && s.Notes[1] == "n28", "Notizbuch");
        s = Newtonsoft.Json.JsonConvert.DeserializeObject<BuyerState>(Newtonsoft.Json.JsonConvert.SerializeObject(s)); Is(s.Notes.Count == BuyerState.KeepNotes && s.Day == 4 && s.Limit == 0, "Zustand gespeichert");
        Is(!new BuyerState().Hired, "Anfangs nicht eingestellt");

        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<BuyerState>("{\"eingestellt\":true,\"liste\":\"A\"}"); Is(old.Hired && old.Collects && old.Opens && old.Closes && old.Lights && old.SkipsReport && old.PaysBills && old.SetsPrices && old.Uniform && old.List == "A", "Alter Spielstand raeumt auch ein");
        var rest = new Resting<string>(); void See(double t, params (string, double, double, double)[] x) => rest.Update(t, x);
        See(0, ("a", 0, 0, 0), ("b", 1, 0, 0)); See(10, ("a", 0.05, 0, 0), ("b", 2, 0, 0)); Is(rest.Ready(19).Count == 0 && rest.Ready(20).Single() == "a", "Nur was still steht");
        See(22, ("b", 2, 0, 0)); See(24, ("a", 0, 0, 0), ("b", 2, 0, 0)); Is(rest.Ready(31).Single() == "b" && rest.Ready(44).Count == 2 && rest.Count == 2, "Getragenes wartet von vorn");
        for (int i = 1; i <= 30; i++) See(24 + i, ("a", i * 0.06, 0, 0)); Is(rest.Ready(54).Count == 0, "Langsames Schieben zaehlt als Bewegung");

        string Pay(double money, params double[] due) => string.Join(",", Bills.Affordable(due, money));
        Is(Pay(100, 50, 30, 20) == "0,1,2" && Pay(99.99, 50, 30, 20) == "0,1" && Pay(45, 50, 30, 20) == "1" && Pay(0, 1, 0, 0) == "" && Pay(5, 0, 0, 5) == "2" && Pay(-10, 1, 0, 0) == "", "Rechnungen nur, soweit das Geld reicht");
        var du = new Dusk(); Is(!du.NeedsLight(1, 15, false) && !du.NeedsLight(1, 15, true) && du.NeedsLight(1, 16, false) && du.NeedsLight(1, 21, false), "Licht erst, wenn es daemmert");
        Is(!du.NeedsLight(1, 17, true) && !du.NeedsLight(1, 18, false) && du.NeedsLight(2, 16, false), "Ausgeschaltetes Licht bleibt bis morgen aus"); du.Reset(); Is(du.NeedsLight(1, 18, false), "Nach dem Laden wieder");
        var cl = new Closing(); cl.Watch(1, true, true); Is(!cl.Empty && !cl.Count(1, true) && cl.Left == null, "Mit Kunden endet kein Tag");
        for (int i = 0; i < 59; i++) cl.Watch(1, false, true); Is(!cl.Empty, "Wer hinausgeht, wird abgewartet"); cl.Watch(1, false, true); Is(cl.Empty, "Wer festhaengt, haelt nicht ewig auf");
        cl.Watch(1, true, true); Is(!cl.Empty, "Doch noch einer"); cl.Watch(1, false, false); Is(cl.Empty, "Leer");
        for (int i = 0; i < 9; i++) Is(!cl.Count(1, true) && cl.Left == 9 - i, "Zaehlt herunter"); Is(!cl.Count(1, false) && cl.Left == null, "Menue offen: von vorn");
        for (int i = 0; i < 9; i++) Is(!cl.Count(1, true), "Wieder von vorn"); Is(cl.Count(1, true), "Tag zu Ende"); cl.Reset(); Is(!cl.Empty && cl.Left == null, "Neuer Tag");

        var goods = new FakeWares(); goods.All.Add(new Ware { Key = "a", MarketPrice = 10, SalePrice = 5 }); goods.All.Add(new Ware { Key = "b", MarketPrice = 10, SalePrice = 20 }); goods.All.Add(new Ware { Key = "c", SalePrice = 3 });
        var how = new Settings { Markup = 10, Rounding = 1 }; var st = new BuyerState(); var rp = new Repricing();
        Is(!rp.Due(st, how, 1) && rp.Due(st, how, 1), "Preise erst, wenn es sich gesetzt hat"); var said = rp.Apply(st, goods, how);
        Is(said == "hat Preise angepasst: 1 rauf, 1 runter (Marktpreis +10 %)" && goods.All[0].SalePrice == 11 && goods.All[1].SalePrice == 11 && goods.All[2].SalePrice == 3, "Preise nach Markt, ohne Marktpreis unveraendert");
        goods.All[0].SalePrice = 99; Is(!rp.Due(st, how, 1) && !new Repricing().Due(st, how, 1), "Von Hand gesetzt bleibt heute"); how.Markup = 20; Is(!rp.Due(st, how, 1) && rp.Due(st, how, 1), "Neuer Aufschlag zieht nach");
        rp.Apply(st, goods, how); Is(goods.All[0].SalePrice == 12 && !rp.Due(st, how, 2) && rp.Due(st, how, 2) && rp.Apply(st, goods, how) == null && !rp.Due(st, how, 2), "Naechster Tag, nichts zu tun");

        // Einstellen und Entlassen fragen nach.
        shop.Money = 2000; var fb = new FakeBuyer { Shop = shop }; var app = new ShopApp(() => "", new FakePage(), new BuyerPage(fb, new ListStore("x"), set, M, () => shop.Money));
        app.Show("Lager Chef"); void Click(float x, float y) => app.Draw(new Html { X = x, Y = y, Down = true });
        Click(330, 933); Is(fb.Hires == 0, "Einstellen fragt nach"); Click(330, 933); Is(fb.Hires == 1 && shop.Money == 500, "Eingestellt");
        Click(330, 933); Is(fb.State.Hired, "Entlassen fragt nach"); Click(330, 933); Is(!fb.State.Hired, "Entlassen"); Click(330, 933); Click(330, 933); Is(fb.Hires == 1, "Zu wenig Geld");
    }

    static void RepackChecks(Random rng)
    {
        for (int round = 0; round < 2000; round++)
        {
            var places = Enumerable.Range(0, 5).Select(_ => new object()).ToArray();
            var boxes = Enumerable.Range(0, rng.Next(0, 25)).Select(_ => { bool big = rng.Next(2) == 0; int max = big ? 16 : 8; return new StoredBox { Ware = "w" + rng.Next(3), Place = places[rng.Next(5)], Big = big, Max = max, Units = rng.Next(1, max + 1) }; }).ToList();
            string Sum() => string.Join(",", boxes.GroupBy(b => b.Ware).OrderBy(g => g.Key).Select(g => g.Key + g.Sum(b => b.Units)));
            string before = Sum(); int open = Repacking.Open(boxes), steps = 0;
            for (RepackMove m; (m = Repacking.Next(boxes)) != null; steps++)
            {
                Is(m.From != m.To && m.From.Ware == m.To.Ware && m.Units > 0 && steps < 100, "Gueltiger Schritt");
                int n = m.Units; m.From.Units -= n; m.To.Units += n; Is(m.To.Units <= m.To.Max, "Nicht ueberfuellt"); boxes.RemoveAll(b => b.Units == 0);
            }
            Is(before == Sum() && steps <= open && Repacking.Open(boxes) == 0 && boxes.GroupBy(b => b.Ware).All(g => g.Count(b => b.Partial) <= 1), "Alles voll, nichts verloren");
        }
    }

    const string Style = "<meta charset=utf-8><style>body{margin:0;background:#345;font-family:Arial}div{position:absolute;display:flex}</style>";
    static int _checks;
    static void Is(bool ok, string what) { _checks++; if (!ok) throw new Exception("FEHLER: " + what); }
    static string M(double d) => "$" + d.ToString("N2", CultureInfo.GetCultureInfo("de-DE"));
    static FakeShop Shop()
    {
        var s = new FakeShop();
        string[] n = { "Basis-Booster (32)", "Basis-Booster (64)", "Basis-Display (4)", "Basis-Display (8)", "Kartenhüllen Klar (32)", "Deckbox Rot (16)", "Deckbox Blau (16)", "Würfelset Schwarz (8)", "Spielmatte Drache (4)", "Reiniger (8)", "Sammelalbum (6)", "Seltene Booster (32)", "Seltene Booster (64)", "Seltenes Display (4)", "Figur Käfer (12)" };
        for (int i = 0; i < n.Length; i++) s.All.Add(new Product { Key = "p" + i, Name = n[i], UnitsPerBox = 8 * (1 + i % 4), Price = 24.5 + i * 17.25, Unlocked = i != 13, Source = i < 5 ? "Grundspiel" : i < 10 ? "Beispielmod A" : "Beispielmod B" });
        return s;
    }

    static ShopApp App(ListStore store, FakeShop shop) => new ShopApp(() => M(shop.Money), new ListsView(store, shop, M, m => throw new Exception(m)));

    static void Main(string[] a)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ek-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "listen.json");
        var shop = Shop(); shop.Fee = 5;
        var store = new ListStore(file); store.Load();
        var l = store.Add(); l.Name = "Montag";
        l.Set(shop.All[0], 3); l.Set(shop.All[4], 1); l.Set(shop.All[13], 2);
        var q = Ordering.Quote(l, shop);
        Is(q.Boxes == 4 && q.Skipped.Count == 1 && Math.Abs(q.Total - (3 * 24.5 + 93.5 + 5)) < 1e-6, "Summe, Lieferung, Gesperrtes");
        double before = shop.Money;
        var r = Ordering.Order(l, shop, M); Is(r.Ok && r.Message.Contains("Ausgelassen") && Math.Abs(before - shop.Money - q.Total) < 1e-6, "Bestellung");
        shop.Money = q.Total - 1; r = Ordering.Order(l, shop, M); Is(!r.Ok && shop.Orders == 1 && r.Message.Contains(M(1)), "Zu wenig Geld: nichts bestellt");
        shop.Money = q.Total; Is(Ordering.Order(l, shop, M).Ok, "Genau passendes Geld");
        shop.Money = 9999; shop.Problem = "zu"; Is(!Ordering.Order(l, shop, M).Ok && shop.Money == 9999, "Laden lehnt ab"); shop.Problem = null;
        Is(!Ordering.Order(new ShoppingList(), shop, M).Ok, "Leere Liste");
        l.Set(shop.All[0], 500); Is(l.Count("p0") == 99, "Obergrenze"); l.Set(shop.All[0], 0); Is(l.Count("p0") == 0, "Entfernen"); l.Set(shop.All[0], 3);
        store.Save(); store.Save();
        var again = new ListStore(file); Is(again.Load() == null && again.Lists.Single().Name == "Montag" && again.Lists[0].Count("p0") == 3, "Speichern und Laden");
        File.WriteAllText(file, "[{kaputt"); var bad = again.Load(); Is(bad != null && File.ReadAllText(bad) == "[{kaputt" && again.Lists.Count == 0, "Defekte Datei gesichert");

        // Oberflaeche: Doppelklick bestellt nur einmal.
        shop = Shop(); store = new ListStore(file); l = store.Add(); l.Set(shop.All[0], 1);
        var v = App(store, shop);
        void Press(ShopApp w, float x, float y) => w.Draw(new Html { X = x, Y = y, Down = true });
        Press(v, 490, 210); Press(v, 490, 210); Is(shop.Orders == 0, "Doppelklick bestellt nichts");
        Press(v, 740, 933); Press(v, 740, 933); Is(l.Entries.Count == 1, "Hintergrund ist waehrend der Rueckfrage gesperrt");
        Press(v, 800, 607); Is(shop.Orders == 0, "Abbrechen"); Press(v, 1115, 607); Is(shop.Orders == 0, "Rueckfrage ist zu"); l.Entries.Clear(); l.Set(shop.All[0], 1);
        Press(v, 490, 210); Press(v, 1115, 607); Press(v, 1115, 607); Is(shop.Orders == 1, "Bestaetigt bestellt genau einmal"); v.Tick(2); Press(v, 490, 210); Press(v, 1115, 607); Is(shop.Orders == 2, "Danach wieder bestellbar");
        l.Entries.Clear(); l.Set(shop.All[0], 1); double had = shop.Money; shop.Money = 1; v.Tick(2); Press(v, 490, 210); shop.Money = had; Press(v, 1115, 607); Is(shop.Orders == 2, "Zu wenig Geld: keine Rueckfrage"); l.Entries.Clear(); l.Set(shop.All[0], 1);

        // Liste leeren: erst nach Rueckfrage, die Liste selbst bleibt.
        l.Set(shop.All[4], 2); Press(v, 740, 933); Is(l.Entries.Count == 2, "Leeren fragt nach"); Press(v, 740, 933); Is(l.Entries.Count == 0 && store.Lists.Contains(l), "Liste geleert");
        l.Set(shop.All[0], 1); Press(v, 740, 933); Is(l.Entries.Count == 1, "Fragt danach wieder");

        // Escape: erst die Rueckfrage, dann die App.
        l.Entries.Clear(); l.Set(shop.All[0], 1); v.Tick(2); int ordered = shop.Orders;
        Press(v, 490, 210); v.Back(); Is(!v.Closed, "Escape bricht die Rueckfrage ab"); Press(v, 1115, 607); Is(shop.Orders == ordered, "Rueckfrage ist nach Escape zu");
        Press(v, 740, 933); v.Back(); Is(!v.Closed, "Escape bricht Leeren ab"); Press(v, 740, 933); Is(l.Entries.Count == 1, "Leeren fragt nach Escape neu"); v.Back();
        Press(v, 1150, 135); v.Back(); Is(!v.Closed, "Escape bricht Loeschen ab"); Press(v, 1150, 135); Is(store.Lists.Contains(l), "Loeschen fragt nach Escape neu"); v.Back();
        v.Back(); Is(v.Closed && shop.Orders == ordered, "Escape schliesst die App");
        var latch = new KeyLatch(); Is(latch.Press(5) && !latch.Press(5) && !latch.Press(5.9f) && !latch.Press(7), "Festhalten zaehlt einmal"); latch.Release(); Is(latch.Press(7.05f), "Naechster Druck zaehlt"); Is(latch.Press(8.3f), "Ohne Loslassen nach der Frist");

        // Zufaellige Bedienung.
        var rng = new Random(1); int clicks = 0;
        for (int s = 0; s < 200; s++)
        {
            shop = Shop(); shop.Money = 100000; store = new ListStore(file); store.Load();
            v = App(store, shop);
            for (int k = 0; k < 150 && !v.Closed; k++)
            {
                v.Tick(0.3f);
                var p = new Html { X = rng.Next(1920), Y = rng.Next(1080), Wheel = rng.Next(-1, 2) };
                if (rng.Next(10) == 0) p.Typed["name"] = "L" + k;
                v.Draw(p);
                var b = p.Clicks[rng.Next(p.Clicks.Count)]; Press(v, b.X + b.W / 2, b.Y + b.H / 2); clicks++;
                Is(shop.Money >= 0 && store.Lists.All(x => x.Entries.All(e => e.Boxes >= 1 && e.Boxes <= 99)), "Gueltiger Zustand");
            }
            v.Close();
            if (store.Lists.Count > 12) File.Delete(file);
        }

        // Mehrere Bereiche: Reiter wechseln und den alten Bereich verlassen.
        var p1 = new FakePage(); var p2 = new FakePage(); var app = new ShopApp(() => "", p1, p2);
        app.Draw(new Html()); Press(app, 725, 56); app.Draw(new Html()); Is(p1.Left == 1 && p1.Drawn == 2 && p2.Drawn == 1, "Reiterwechsel");
        Press(app, 1775, 56); Is(app.Closed && p2.Left == 1, "Schliessen");

        // Komfortfunktionen
        shop = Shop(); File.Delete(file); store = new ListStore(file); var set = new Settings();
        var wares = new FakeWares();
        for (int i = 0; i < 15; i++) wares.All.Add(new Ware { Key = "w" + i, Name = shop.All[i].Name, Shelf = i * 3, Storage = i % 4 * 8, MarketPrice = i == 14 ? 0 : 3.33 * (i + 1), SalePrice = 3 * (i + 1), OrderKey = "p" + i });
        set.SetMinimum("w0", 17); set.SetMinimum("w5", 1); set.SetMinimum("w13", 200); set.SetMinimum("w3", 33);
        var re = Restock.Fill(store, wares.All, set, shop, out var no);
        Is(re.Count("p0") == 3 && re.Count("p5") == 0 && re.Count("p3") == 0 && no.Single() == shop.All[13].Name, "Nachbestellen rundet auf ganze Kartons");
        wares.All[0].Storage = 24; Is(Restock.Fill(store, wares.All, set, shop, out no).Entries.Count == 0 && store.Lists.Count == 1, "Erledigtes faellt von der Liste");
        wares.All[0].Storage = 0;
        Is(Pricing.Target(wares.All[0], set, 1) == 3.65 && Pricing.Target(wares.All[14], set, 1) == null && Math.Abs(Pricing.Target(wares.All[0], new Settings { Rounding = 1 }, 100).Value - 3.66) < 1e-9, "Marktpreis +10 %, gerundet auf 0,05");
        var old = wares.All.Select(w => w.SalePrice).ToList(); var undo = Pricing.Apply(wares, set);
        Is(undo.Count == 14 && wares.All[14].SalePrice == 45, "Preise gesetzt"); Pricing.Restore(wares, undo); Is(old.SequenceEqual(wares.All.Select(w => w.SalePrice)), "Preise zurueck");
        var log = new SalesLog(); for (int d = 1; d <= 40; d++) for (int i = 0; i < 9; i++) log.Record(d, "w" + i, shop.All[i].Name, 1 + (d + i) % 5, (1 + (d + i) % 5) * 3.6 * (i + 1), (1 + (d + i) % 5) * 2.9 * (i + 1));
        log = Newtonsoft.Json.JsonConvert.DeserializeObject<SalesLog>(Newtonsoft.Json.JsonConvert.SerializeObject(log));
        Is(log.Days.Count == 40 && log.Days[40].Count == 9, "Tagesprotokoll");
        var set2 = Newtonsoft.Json.JsonConvert.DeserializeObject<Settings>(Newtonsoft.Json.JsonConvert.SerializeObject(set)); Is(set2.MinimumOf("w3") == 33 && set2.Markup == 10, "Einstellungen gespeichert");
        var buyer = new FakeBuyer { Shop = shop };
        ShopApp Full() => new ShopApp(() => M(shop.Money), new ListsView(store, shop, M, m => throw new Exception(m)), new StockPage(wares, set, store, shop, store.Save), new PricePage(wares, set, M, () => { }), new StatsPage(log, wares, () => 40, M), new BuyerPage(buyer, store, set, M, () => shop.Money));
        app = Full();
        for (int k = 0; k < 20000; k++)
        {
            if (app.Closed) app = Full();
            app.Tick(0.3f);
            var p = new Html { X = rng.Next(1920), Y = rng.Next(1080), Wheel = rng.Next(-1, 2) }; app.Draw(p);
            var b = p.Clicks[rng.Next(p.Clicks.Count)]; Press(app, b.X + b.W / 2, b.Y + b.H / 2); clicks++;
            Is(buyer.State.Limit >= 0 && buyer.State.Limit <= BuyerState.MaxLimit && shop.Money >= 0, "Einkaeufer gueltig");
            Is(set.Markup >= -90 && set.Markup <= 500 && wares.All.All(w => w.SalePrice > 0), "Gueltige Preise");
        }
        for (int i = 0; i < 15; i++) wares.All[i].SalePrice = 3 * (i + 1);
        set.Minimum.Clear(); set.Markup = 10; set.Rounding = 0.05; set.SetMinimum("w0", 16); set.SetMinimum("w1", 32); set.SetMinimum("w4", 10); set.SetMinimum("w6", 40);
        string[] tab = { "", "lager", "preise", "statistik", "einkaeufer" };
        buyer.State = new BuyerState { Hired = true, Salary = 420, List = store.Lists.FirstOrDefault()?.Name, Day = 40, Spent = 3120 };
        buyer.State.Note("Tag 40: eingestellt"); buyer.State.Note("Tag 40: bestellt 6 Kartons für $1.480,00: 2× Basis-Booster (64), 3× Seltene Booster (64), 1× Deckbox Rot (16)");
        for (int i = 1; i < 5 && a.Length > 1; i++)
        {
            app = Full(); Press(app, 573 + i * 152, 56); if (i == 1) Press(app, 1600, 137);
            var hh = new Html(); app.Draw(hh); File.WriteAllText(Path.Combine(a[1], tab[i] + ".html"), Style + hh.Out);
        }

        // Klemmbrett
        shop = Shop(); shop.Fee = 5; File.Delete(file); store = new ListStore(file); int saves = 0;
        var clip = new Clipboard(store, shop, M, () => saves++);
        Is(!clip.Add(1) && clip.Chosen == null, "Klemmbrett ohne Ware");
        clip.Aim("Basis-Booster", "p0", "p1", null, new Room()); Is(clip.Chosen.Key == "p1", "Verkaufsregal: grosser Karton");
        Is(!clip.Add(-1) && store.Lists.Count == 0, "Abziehen legt keine Liste an");
        Is(clip.Add(1) && store.Lists.Single().Name == "Klemmbrett" && store.Lists[0].Count("p1") == 1 && saves == 1, "Erster Eintrag legt Liste an");
        clip.Aim("Basis-Booster", "p0", "p1", false, new Room()); Is(clip.Chosen.Key == "p0", "Kleiner Karton im Lager erkannt");
        clip.SwitchSize(); Is(clip.Chosen.Key == "p1" && clip.Add(-1) && store.Lists[0].Entries.Count == 0, "Groesse wechseln und entfernen");
        clip.Aim("Seltene", "p12", "p13", true, new Room()); Is(clip.Chosen.Key == "p12" && !clip.CanSwitch, "Gesperrte Groesse weicht aus");
        clip.Aim("Gesperrt", "p13", "fehlt", true, new Room()); clip.SwitchSize(); Is(clip.Chosen == null && !clip.Add(1), "Nicht bestellbar"); clip.Draw(new Html());
        clip.Aim("Basis-Booster", "p0", "p1", true, new Room()); for (int i = 0; i < 120; i++) clip.Add(1); Is(store.Lists[0].Count("p1") == 99, "Obergrenze am Klemmbrett");
        Is(!clip.Clear() && clip.Clear() && store.Lists[0].Entries.Count == 0 && store.Lists.Count == 1 && !clip.Clear(), "Leeren nach zweitem Druck");
        clip.Add(2); clip.Clear(); clip.Tick(4); Is(!clip.Clear(), "Rueckfrage laeuft ab"); clip.Add(1); Is(!clip.Clear() && store.Lists[0].Count("p1") == 3, "Aendern bricht die Rueckfrage ab");
        var second = store.Add(); clip.SwitchList(1); Is(clip.List == second, "Liste wechseln"); clip.SwitchList(1); clip.SwitchList(-1); Is(clip.List == second, "Liste zurueck");
        store.Lists.Remove(second); Is(clip.List == store.Lists[0], "Geloeschte Liste"); clip.Release(); clip.Draw(new Html()); Is(!clip.HasItem && !clip.Add(1), "Losgelassen");
        ShoppingList taken = null; app = new ShopApp(() => "", new ListsView(store, shop, M, m => throw new Exception(m), x => taken = x)); Press(app, 995, 135); Is(taken == store.Lists[0], "Knopf Klemmbrett");
        var space = new Room { Shelf = 12, ShelfMax = 48, Loose = 32 };
        space.AddStorage(3, 40, true, 8, 4, 8, 16); space.AddStorage(2, 16, false, 8, 4, 8, 16); space.AddStorage(0, 0, false, 8, 4, 8, 16);
        Is(space.Stored == 56 && space.FreeBig == 5 && space.FreeSmall == 14 && space.StorageMax(true) == 192 && space.StorageMax(false) == 192, "Platz im Lager");
        if (a.Length > 1)
        {
            store.Lists[0].Name = "Wochenende"; store.Lists[0].Set(shop.All[1], 6); store.Lists[0].Set(shop.All[4], 2);
            clip.Aim("Basis-Booster", "p0", "p1", true, space); clip.Tick(4); clip.Clear(); var ch = new Html(); clip.Draw(ch); File.WriteAllText(Path.Combine(a[1], "klemmbrett.html"), Style + ch.Out);
            ch = new Html(); app.Draw(ch); File.WriteAllText(Path.Combine(a[1], "liste2.html"), Style + ch.Out);
        }

        BuyerChecks(); ShelfChecks.Run(Is, a.Length > 1 ? a[1] : null, Style); StatsChecks.Run(Is, a.Length > 1 ? a[1] : null, Style); RepackChecks(rng); RackChecks.Run(rng, Is); OutfitChecks.Run(Is, a.Length > 1 ? a[1] : null);

        // Vorschau
        shop = Shop(); shop.Fee = 5; shop.Money = 1840.5; File.Delete(file); store = new ListStore(file);
        var w1 = store.Add(); w1.Name = "Grundbestand"; w1.Set(shop.All[0], 4); w1.Set(shop.All[1], 2); w1.Set(shop.All[4], 1); w1.Set(shop.All[5], 2); w1.Set(shop.All[9], 1);
        var w2 = store.Add(); w2.Name = "Wochenende groß"; w2.Set(shop.All[2], 6); w2.Set(shop.All[12], 8);
        var w3 = store.Add(); w3.Name = "Zubehör"; w3.Set(shop.All[6], 1); w3.Set(shop.All[7], 2);
        v = App(store, shop); Press(v, 490, 420); v.Tick(2);
        if (a.Length > 1) { Press(v, 490, 210); var qh = new Html(); v.Draw(qh); File.WriteAllText(Path.Combine(a[1], "frage.html"), Style + qh.Out); Press(v, 800, 607); }
        if (a.Length > 1) { var hint = new Html(); BuyerPage.DrawClosing(hint, 7.2); File.WriteAllText(Path.Combine(a[1], "tagesende.html"), Style + hint.Out); }
        var h = new Html { X = 1500, Y = 330 }; v.Draw(h);
        if (a.Length > 0) File.WriteAllText(a[0], Style + h.Out);
        Directory.Delete(dir, true);
        Console.WriteLine(_checks + " Prüfungen bestanden, " + clicks + " Zufallsklicks");
    }
}

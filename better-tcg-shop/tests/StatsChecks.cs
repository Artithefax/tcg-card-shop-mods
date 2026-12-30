using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BetterTcgShop.Core;
using BetterTcgShop.Ui;

static class StatsChecks
{
    public static void Run(Action<bool, string> Is, string dir, string style)
    {
        var log = new SalesLog();
        void S(int day, string key, int n, double price = 10, double cost = 6) => log.Record(day, key, key, n, n * price, n * cost);
        for (int d = 1; d <= 14; d++) { S(d, "a", d <= 7 ? 10 : 20); S(d, "b", 5); if (d <= 7) S(d, "c", 3); if (d == 10) S(d, "d", 1); }
        S(15, "a", 1);
        var p = SalesStats.Of(log, 14, 7, 15); StatLine L(string k) => p.Lines.Single(l => l.Key == k);
        Is(p.From == 8 && L("a").Units == 140 && L("a").Trend == 100 && L("b").Trend == 0 && L("d").Fresh && L("d").Trend == null && L("c").Units == 0 && L("c").Trend == -100, "Woche mit Vergleich");
        Is(p.Revenue == 1400 + 350 + 10 && Math.Abs(p.Profit - p.Revenue * 0.4) < 1e-9, "Umsatz und Gewinn");
        p = SalesStats.Of(log, 15, 7, 15); Is(L("a").Units == 121 && L("a").Trend == 75, "Woche mit laufendem Tag"); p = SalesStats.Of(log, 13, 7, 15); Is(L("a").Trend == null && !L("a").Fresh, "Zeitraum davor nicht ganz erfasst");
        S(16, "a", 1); p = SalesStats.Of(log, 16, 7, 16); Is(L("a").Trend == (int)Math.Round((101 / 6.0 / (90 / 7.0) - 1) * 100), "Laufender Tag zaehlt im Trend nicht");
        p = SalesStats.Of(log, 16, 1, 16); Is(L("a").Trend == null && !L("a").Fresh, "Heute ohne Trend");
        p = SalesStats.Of(log, 16, 30, 16); Is(p.From == 1 && L("c").Units == 21, "Monat kuerzer als 30 Tage");
        Is(SalesStats.PerDay(log, -3, 8, "a", s => s.Units).SequenceEqual(new double[] { 0, 0, 0, 0, 10, 10, 10, 10, 10, 10, 10, 20 }), "Verlauf");
        Is(SalesStats.Of(new SalesLog(), 5, 30, 5).Lines.Count == 0, "Leeres Protokoll");

        var wares = new List<Ware> { new Ware { Key = "a", Shelf = 100, Cost = 6 }, new Ware { Key = "b", Shelf = 5, Storage = 200, Cost = 6 }, new Ware { Key = "x", Shelf = 4, Cost = 50 }, new Ware { Key = "y", Storage = 3, Cost = 10 }, new Ware { Key = "leer" } };
        log.Watch(wares, 16); Is(log.Since["x"] == 1 && !log.Since.ContainsKey("leer"), "Vorhandenes gilt als alt");
        wares.Add(new Ware { Key = "neu", Shelf = 50, Cost = 100 }); log.Watch(wares, 16);
        log = Newtonsoft.Json.JsonConvert.DeserializeObject<SalesLog>(Newtonsoft.Json.JsonConvert.SerializeObject(log));
        var slow = SalesStats.Slow(log, wares, 16, 7);
        Is(string.Join(",", slow.Select(s => s.Ware.Key)) == "x,y,b,neu" && slow[2].Reach == 58 && slow[0].Tied == 200 && slow[3].New, "Ladenhueter in Reihenfolge");
        wares[0].Shelf = 0; wares[2].Shelf = 0; log.Watch(wares, 17); Is(log.Since.ContainsKey("a") && !log.Since.ContainsKey("x"), "Kurz ausverkauft ist nicht neu");
        Is(Newtonsoft.Json.JsonConvert.DeserializeObject<SalesLog>("{\"tage\":{\"3\":{\"a\":{\"name\":\"a\",\"stueck\":1}}}}").Since.Count == 0, "Alte Datei");
        for (int d = 17; d < 100; d++) S(d, "a", 1); Is(log.Days.Count == SalesLog.KeepDays, "60 Tage");

        // Kunden: das Spiel liefert heute und die Tage davor.
        var gl = new SalesLog(); Guests V(int n) => new Guests { Visited = n, Bought = n / 2, Played = 1, Nothing = 2 };
        GuestStats.Sync(gl, 4, V(9), new[] { V(1), V(2), V(3), V(4), V(5) }); Is(string.Join(",", gl.Guests.Select(g => g.Key + ":" + g.Value.Visited)) == "1:3,2:4,3:5,4:9", "Fruehere Tage uebernommen, keiner vor Tag 1");
        GuestStats.Sync(gl, 4, V(12), new Guests[0]); GuestStats.Sync(gl, 5, V(0), new[] { V(7), V(20) }); Is(gl.Guests[4].Visited == 20 && gl.Guests[3].Visited == 5 && gl.Guests[5].Visited == 0, "Gestern bekommt den Endstand");
        gl = Newtonsoft.Json.JsonConvert.DeserializeObject<SalesLog>(Newtonsoft.Json.JsonConvert.SerializeObject(gl)); Is(gl.Guests.Count == 5 && gl.Guests[4].Bought == 10, "Kunden gespeichert");
        gl = new SalesLog(); for (int d = 1; d <= 15; d++) GuestStats.Sync(gl, d, V(d <= 8 ? 10 : d == 15 ? 1 : 20), new Guests[0]);
        var gp = GuestStats.Of(gl, 15, 7, 15); Is(gp.From == 9 && gp.Sum.Visited == 121 && gp.Trend == 100, "Trend ohne den laufenden Tag"); gp = GuestStats.Of(gl, 15, 30, 15); Is(gp.From == 1 && gp.Trend == null && gp.Sum.BuyRate == 50, "Monat nicht ganz erfasst");
        Is(GuestStats.Of(new SalesLog(), 3, 7, 3).Sum.BuyRate == null, "Noch keine Kunden"); for (int d = 16; d < 90; d++) GuestStats.Sync(gl, d, V(1), new Guests[0]); Is(gl.Guests.Count == SalesLog.KeepDays, "60 Tage Kunden");
        Is(Newtonsoft.Json.JsonConvert.DeserializeObject<SalesLog>("{\"tage\":{}}").Guests.Count == 0, "Datei ohne Kunden");

        // Bedienung und Vorschau mit erfundenen Waren.
        string[] n = { "Basis-Booster", "Basis-Display", "Kartenhüllen Klar", "Deckbox Rot", "Deckbox Blau", "Würfelset Schwarz", "Spielmatte Drache", "Reiniger", "Sammelalbum mit einem besonders langen Namen", "Seltene Booster", "Seltenes Display", "Figur Käfer", "Figur Drache", "Plüsch Käfer", "Münzset", "Ordner Schwarz" };
        var fw = new FakeWares(); var sl = new SalesLog(); var rng = new Random(4);
        for (int i = 0; i < n.Length; i++) fw.All.Add(new Ware { Key = "w" + i, Name = n[i], Shelf = i == 12 ? 0 : 8 + i * 3, Storage = i * 16, Cost = 3 + i * 2.5 });
        for (int d = 1; d <= 64; d++) for (int i = 0; i < 12; i++) { int u = (int)((14 - i) * (0.5 + rng.NextDouble()) * (i % 3 == 1 ? 1 + d / 40.0 : 1)) / (i > 8 ? 6 : 1); if (u > 0) sl.Record(d, "w" + i, n[i], u, u * (5 + i * 3.2), u * (3 + i * 2.5)); }
        sl.Watch(fw.All, 64); fw.All.Add(new Ware { Key = "w99", Name = "Neue Tasse", Shelf = 12, Cost = 8 }); sl.Watch(fw.All, 64);
        var gr = new Random(9); Guests G() { int v = 60 + gr.Next(60); int b = v * (50 + gr.Next(25)) / 100, l = (v - b) / 3; return new Guests { Visited = v, Bought = b, Played = v - b - l, Nothing = l, TableIncome = (v - b - l) * 4.2 }; }
        for (int d = 5; d <= 64; d++) GuestStats.Sync(sl, d, G(), new Guests[0]);
        StatsPage page = null; void Click(float x, float y) => page.Draw(new Html { X = x, Y = y, Down = true });
        void Shot(string name) { var h = new Html(); new ShopApp(() => "$12.480,50", new FakePage(), new FakePage(), new FakePage(), page, new FakePage()).Show("x"); var app = new ShopApp(() => "$12.480,50", page); app.Draw(h); if (dir != null) File.WriteAllText(Path.Combine(dir, name + ".html"), style + h.Out); Is(h.Out.Length > 1000, name); }
        string Text() { var h = new Html(); page.Draw(h); return h.Out.ToString(); }
        page = new StatsPage(sl, fw, () => 64, d => "$" + d.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("de-DE")));
        Is(Text().Contains("Heute (Tag 64)"), "Beginnt mit heute");
        Click(240, 137); Is(Text().Contains("Tag 58 bis 64 (heute)"), "Woche"); Shot("stat-woche");
        Click(465, 137); Is(Text().Contains("Tag 51 bis 57"), "Woche zurueck"); Click(915, 137); Click(915, 137); Is(Text().Contains("(heute)"), "Nie in die Zukunft");
        Click(356, 137); Click(1300, 137); Click(400, 250); Shot("stat-monat");
        Click(1590, 137); Is(Text().Contains("nicht im Regal") && Text().Contains("zu neu"), "Ladenhueter"); Shot("stat-ladenhueter");
        Click(1800, 137); Shot("stat-kunden"); Is(Text().Contains("Kaufquote") && Text().Contains("Tag 35 bis 64"), "Kunden im Monat"); Click(1700, 220); Is(Text().Contains("Kunden je Tag"), "Verlauf umschalten"); Click(240, 137); Shot("stat-kunden-woche"); Click(300, 310); Is(Text().Contains("Tag 63") && !Text().Contains("Heute"), "Zeile oeffnet den Tag");
        Click(1100, 137); Click(124, 137); Click(915, 137); Click(1330, 600); Is(Text().Contains("Tag 58") && !Text().Contains("Heute"), "Balken oeffnet den Tag");
        // Wandtafel
        string Money(double d) => "$" + d.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
        var view = new BoardView(() => sl, fw, () => 64, Money, (c, b, k) => c.Fill(b, new Rgba(0xF2F6F8))); var seen = new List<string>();
        var row = new System.Text.StringBuilder();
        for (int i = 0; i < BoardView.Pages; i++, view.Next(false)) { var h = new Html(); view.Draw(h); seen.Add(h.Out.ToString()); row.Append("<div style='left:" + i * 480 + "px;top:0;width:760px;height:1060px;transform:scale(.62);transform-origin:0 0'>" + h.Out + "</div>"); }
        Is(view.Page == 0 && seen[4].Contains("KUNDEN") && seen[0].Contains("HEUTE") && seen[1].Contains("zur Vorwoche") && seen[2].Contains("nicht im Regal") && !seen[2].Contains("Neue Tasse") && seen[3].Contains("Bester Tag"), "Wandtafel zeigt ihre Seiten");
        if (dir != null) File.WriteAllText(Path.Combine(dir, "tafel.html"), style + row);
        var wideRow = new System.Text.StringBuilder(); view.Wide = true;
        for (int i = 0; i < BoardView.Pages; i++, view.Next(false)) { var h = new Html(); view.Draw(h); wideRow.Append("<div style='left:" + i % 2 * 960 + "px;top:" + i / 2 * 540 + "px;width:1400px;height:760px;transform:scale(.68);transform-origin:0 0'>" + h.Out + "</div>"); if (i == 3) Is(h.Out.ToString().Contains("Bestseller der Woche"), "Quer mit Bestseller"); }
        if (dir != null) File.WriteAllText(Path.Combine(dir, "tafel-quer.html"), style + wideRow);
        view = new BoardView(() => new SalesLog(), new FakeWares(), () => 1, Money, (c, b, k) => { }) { Wide = true }; for (int i = 0; i < BoardView.Pages; i++, view.Next(false)) view.Draw(new Html());
        Is(Newtonsoft.Json.JsonConvert.DeserializeObject<BoardState>(Newtonsoft.Json.JsonConvert.SerializeObject(new BoardState { Wide = true })).Wide && !Newtonsoft.Json.JsonConvert.DeserializeObject<BoardState>("{\"haengt\":true}").Wide, "Format gespeichert, alte Tafeln bleiben hoch");
        view = new BoardView(() => new SalesLog(), new FakeWares(), () => 1, Money, (c, b, k) => { }); for (int i = 0; i < BoardView.Pages; i++, view.Next(false)) view.Draw(new Html());
        var bs = new BoardState { Hung = true, Facing = new float[] { 0, 0, -1 } }; for (int i = 0; i < 40; i++) bs.Resize(1); Is(bs.Size == BoardState.MaxSize && bs.Usable, "Groesse begrenzt");
        bs = Newtonsoft.Json.JsonConvert.DeserializeObject<BoardState>(Newtonsoft.Json.JsonConvert.SerializeObject(bs)); Is(bs.Usable && bs.Facing[2] == -1 && bs.Facing.Length == 3, "Platz gespeichert"); bs.Facing = null; Is(!bs.Usable && !new BoardState().Usable, "Kaputter Platz haengt nicht");
        int hangs = 0, downs = 0; bool isUp = false; page = new StatsPage(sl, fw, () => 64, Money, () => { hangs++; isUp = true; }, () => { downs++; isUp = false; }, () => isUp);
        Click(1500, 1035); Click(1700, 1035); Is(hangs == 1 && downs == 1, "Aufhaengen und abnehmen"); Click(1500, 1035); Shot("stat-tafel");

        page = new StatsPage(new SalesLog(), new FakeWares(), () => 1, d => "$0"); foreach (var x in new[] { 124, 240, 356, 465, 915, 1100, 1800, 1590 }) Click(x, 137);
        Is(Text().Contains("ter gefunden."), "Neuer Spielstand");
    }
}

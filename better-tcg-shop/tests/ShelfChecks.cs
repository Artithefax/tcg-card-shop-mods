using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BetterTcgShop.Core;
using BetterTcgShop.Ui;

static class ShelfChecks
{
    public static void Run(Action<bool, string> Is, string dir, string style)
    {
        ShelfLine L(string name, int filled, int max, int storage) => new ShelfLine { Key = name, Name = name, Filled = filled, Max = max, Storage = storage };
        var lines = new List<ShelfLine> { L("Voll", 48, 48, 10), L("Leer klein", 0, 8, 0), L("Leer groß", 0, 32, 5), L("Viertel", 12, 48, 5), L("Knapp darüber", 13, 48, 5), L("Ohne Platz", 0, 0, 5), L("Überfüllt", 9, 8, 0) };
        var s = new ShelfStock(lines, 3);
        Is(string.Join(",", s.Lines.Select(l => l.Name)) == "Leer groß,Leer klein,Viertel,Knapp darüber,Voll,Überfüllt", "Leerstes zuerst, ohne Platz faellt weg");
        Is(s.Low == 3 && s.Max == 192 && s.Free == 8 + 32 + 36 + 35, "Fast leer, gesamt und leer");

        var v = new ShelfView(() => new ShelfStock(lines, 0), (c, b, k) => { });
        string Text() { var h = new Html(); v.Draw(h); return h.Out.ToString(); }
        Is(Text().Contains("3 Waren") && Text().Contains("111 von 192") && Text().Contains("Lager leer"), "Tafel zeigt Summen");
        Is(!v.Changed(), "Ohne Aenderung kein Neuzeichnen"); lines[0].Filled--; Is(v.Changed() && !v.Changed() && Text().Contains("112 von 192"), "Verkauf erscheint live");
        for (int i = 0; i < 10; i++) lines.Add(L("Ware " + i, 40, 48, 1)); v.Next(false); Is(v.Page == 0, "Von allein nur fast Leeres");
        v.Next(true); v.Next(true); Is(v.Page == 2 && Text().Contains("Seite 3 von 3"), "Klick blaettert durch alles"); v.Next(true); Is(v.Page == 0, "Von vorn");
        v.Next(true); v.Next(true); lines.Clear(); Is(v.Changed() && v.Page == 0 && Text().Contains("Noch keine Ware"), "Leere Regale");

        v = new ShelfView(() => new ShelfStock(lines, 2, false), (c, b, k) => { }); Is(Text().Contains("Ausverkauftes fehlt"), "Hinweis ohne feste Schilder");

        // Knoepfe im Bereich Lager
        int hangs = 0, downs = 0; bool up = false; var page = new StockPage(new FakeWares(), new Settings(), null, new FakeShop(), () => { }, () => { hangs++; up = true; }, () => { downs++; up = false; }, () => up);
        void Click(float x) => page.Draw(new Html { X = x, Y = 137, Down = true });
        Click(1300); Click(1300); Is(hangs == 1 && downs == 1, "Regal-Tafel aufhaengen und abnehmen"); Click(1000);
        if (dir == null) return;
        var p = new Html(); page.Draw(p); File.WriteAllText(Path.Combine(dir, "lager-knopf.html"), style + p.Out);
        var show = new[] { L("Basis-Booster", 0, 64, 192), L("Deckbox Rot", 2, 32, 0), L("Kartenhüllen Klar", 9, 64, 96), L("Seltenes Display", 3, 12, 8), L("Würfelset Schwarz", 14, 32, 40), L("Sammelalbum mit einem besonders langen Namen", 11, 24, 6), L("Spielmatte Drache", 7, 12, 0), L("Reiniger", 22, 32, 16), L("Deckbox Blau", 30, 32, 48), L("Plüsch Käfer", 6, 6, 2) };
        v = new ShelfView(() => new ShelfStock(show, 4), (c, b, k) => c.Fill(b, new Rgba(0xF2F6F8)));
        var row = ""; for (int i = 0; i < 2; i++, v.Next(true)) { var h = new Html(); v.Draw(h); row += "<div style='left:" + i * 780 + "px;top:0;width:760px;height:1060px'>" + h.Out + "</div>"; }
        File.WriteAllText(Path.Combine(dir, "regaltafel.html"), style + row);
        v.Next(true); if (v.Page == 0) v.Next(true); v.Wide = true; Is(v.Page == 1, "Seite bleibt gueltig"); v.Next(true);
        var wide = new Html(); v.Draw(wide); Is(wide.Out.ToString().Contains("Deckbox Blau") == false && wide.Out.ToString().Contains("Reiniger"), "Quer acht Waren"); File.WriteAllText(Path.Combine(dir, "regaltafel-quer.html"), style + wide.Out);
    }
}

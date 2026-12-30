# Better TCG Shop
ShopLoader-Mod für TCG Card Shop Simulator 1.07. Öffnen: App "Better TCG Shop" im Tablet (QOL ShopOS) oder F7 (einstellbar über F8, ShopLoader).

Esc bricht eine offene Rückfrage ab und schließt sonst die App, auch wenn der Cursor in einem Eingabefeld steht (seit 0.14.1). F7 schließt immer ganz.

Klemmbrett: F6 oder Knopf "Klemmbrett" bei einer Liste. Rastet auf Preisschilder ein (ui/Clipboard.cs, AimClipboard im Mod-Teil).

Lager Chef, bis 0.3.0 "Einkäufer" (`core/Buyer.cs`, `ui/BuyerPage.cs`, `mod/Purchaser.cs`, `mod/Racks.cs`, `mod/LooseBoxes.cs`): eigener Angestellter, einzustellen im Bereich "Lager Chef". Die Figur ist eine Kopie des Angestellten-Prefabs mit abgeschalteter `Worker`-Steuerung und steht absichtlich nicht im WorkerManager (Worker AI Overhaul, Spielstand und Einstell-App bleiben unberührt). Bestellt alle 2 Minuten nach Liste (Kartons im Lager) und Mindestbeständen (Regal und Lager), begrenzt durch ein Tageslimit. Umpacken ändert nur die Einträge in den Lagerfächern, erst am Ziel und in einem Schritt. Herumliegende Kisten räumt er ein, sobald sie 20 Sekunden still stehen. Morgens öffnet er den Laden am Schild (einmal pro Tag), nach Ladenschluss öffnet er den Tagesbericht, sobald alle Kunden weg sind (10 Sekunden Vorwarnung, Rücktaste bricht ab). Ab 16 Uhr Spielzeit schaltet er das Licht am Schalter ein (einmal pro Tag) und beim Tagesende wieder aus. Den Tagesbericht überspringt `ReportPatch` (Schalter "Tagesbericht überspringen", gilt auch beim Beenden von Hand). Gehälter, Miete und Strom bezahlt er über die Methoden der Rechnungs-App (`RentBillScreen`), alle 5 Sekunden geprüft und vor dem Bestellen. Arbeitskleidung (`core/Outfit.cs`, `mod/Outfit.cs`, seit 0.10.0): eigene Preset-Kopie mit dunklem Polohemd, Weste zur Laufzeit aus dem Oberteil geschnitten und jedes Bild per BakeMesh nachgeführt. Vom Hemd (vier Detailstufen, LODGroup) bleibt nur die feinste sichtbar, sonst drückt eine andere durch, Klemmbrett in der linken Hand mit eigener Armhaltung in LateUpdate; Textur aus `art/kleidung.py`, Schalter "Sicherheitsweste und Klemmbrett". Verkaufspreise setzt er einmal am Tag nach Marktpreis (`Repricing`), mit Aufschlag und Rundung aus dem Bereich "Preise"; ändert man dort etwas, zieht er nach wenigen Sekunden nach. Von Hand gesetzte Preise gelten bis zum nächsten Morgen. Zustand je Spielstand in `einkaeufer-slotN.json`, Lohn läuft über `WorkerManager.GetTotalSalaryCost`.

- `core/` Logik ohne Spielbezug, `ui/` Oberfläche ohne Unity, `mod/` Anbindung ans Spiel, `tests/` Prüfungen ohne Spiel.
- Tests: `dotnet run -c Release --project tests -- vorschau.html ausgabeordner`
- Bauen: `dotnet build mod -c Release -p:GameDir="<Spielordner>"`; danach BetterTcgShop.dll, mod.json und icon.png nach `Mods/bettertcgshop/`.

Alle Waren laufen über den Restock-Index des Spiels, auch die des Enhanced Prefab Loader. Dessen Waren sind nur über Methoden des Spiels sichtbar (InventoryBase.GetRestockData usw.), nie über die Listen direkt.
Verkäufe werden pro Spielstand gezählt und nur beim Speichern des Spiels mitgeschrieben.

Statistik (`core/SalesStats.cs`, `ui/StatsPage.cs`, seit 0.9.0 statt "Tag"): Rangliste je Tag, Woche (7 Spieltage) und Monat (30) mit Trend, Verlauf und Ladenhütern. Ladenhüter = Bestand reicht länger als 14 Tage; Waren, die erst seit weniger als 3 Tagen im Laden sind, gelten als zu neu. Aufbewahrt werden 60 Tage, damit ein Monat mit dem vorigen vergleichbar ist.

Kunden (`core/Guests.cs`, seit 0.15.0): Ansicht "Kunden" im Bereich "Statistik" und fünfte Seite der Wandtafel. Die Zahlen zählt das Spiel selbst für den Tagesbericht (`CPlayerData.m_GameReportDataCollect`: customerVisited, checkoutCount, customerPlayed, customerDisatisfied) und hebt 30 Tage auf (`m_GameReportDataCollectPastList`), deshalb sind frühere Tage sofort da. Die Mod gleicht jede Sekunde ab und bewahrt 60 Tage in `verkauf-slotN.json` auf. Im Turnier zählt das Spiel Anmeldung und jede Runde einzeln als gespielt.

Wandtafel (`core/Board.cs`, `ui/BoardView.cs`, `mod/WallBoard.cs`, `mod/WorldCanvas.cs`, seit 0.12.0): Statistik als Bildschirm im Laden, aufzuhängen über den Bereich "Statistik". Fünf Seiten, wechseln alle 12 Sekunden oder per Klick. Eigenes Objekt statt Möbel des Spiels, Platz in `wandtafel-slotN.json`.

Regal-Tafel (`core/ShelfStock.cs`, `ui/ShelfView.cs`, seit 0.13.0): zweite Tafel, aufzuhängen im Bereich "Lager". Zählt je Ware alle Plätze der Verkaufsregale (Fächer mit ihrem Schild), das Leerste zuerst; "fast leer" = höchstens ein Viertel voll. Liest jede Sekunde die Regale und zeichnet nur bei Änderungen. Von allein wechseln nur Seiten mit fast leeren Waren, ein Klick blättert durch alle. Platz in `regaltafel-slotN.json`. Beide Tafeln teilen sich `mod/WallBoard.cs` über `IBoardView`.

Beide Tafeln gibt es hoch (760 x 1060) und quer (1400 x 760, zwei Spalten), seit 0.14.0. Umgeschaltet wird beim Aufhängen mit R, gespeichert als `quer`.

In den Apps des Tablets (`mod/GameApps.cs`, seit 0.16.0): Beide Tafeln stehen in "Furniture" (Furniture Overhaul, Gruppe "Better TCG Shop", kostenlos, "Buy" startet das Aufhängen), der Lager Chef in "Hiring" (QOL ShopOS). Beides per Reflection und Harmony an den internen Klassen dieser Mods; geprüft mit ShopOS 1.2.6. Die unveränderten Seiten des Spiels (`FurnitureShopUIScreen`, `HireWorkerScreen`) sind nicht erweitert, sie sind mit diesen Mods nicht zu sehen.

Nicht enthalten: Lizenzen kaufen, Möbel, CardBay.

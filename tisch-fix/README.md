# Tisch-Fix
ShopLoader-Mod für TCG Card Shop Simulator 1.07. Anlass: Alle Spieltische bekamen die Nummer 1, von Hand ging nichts Höheres.

Ursache: Basement 1.1.9 (`Patch_SkipDeadSeatTables`) und Build 1.0.11 (`PlayTableGate`) filtern beide `ShelfManager.m_PlayTableList` während `GetPlayTableToPlay`. Harmony führt Finalizer in derselben Reihenfolge aus wie Prefixe. Basement füllt deshalb Builds Ersatzliste auf, danach setzt Build die gekürzte echte Liste ein. Tritt auf, sobald Basement Kellertische als unerreichbar markiert und in Build ein Raum für Kunden gesperrt ist. Die Tische fehlen danach bei der Nummernvergabe und beim Speichern.
Abhilfe: Liste als Erster merken, als Letzter wiederherstellen.

Bauen: `dotnet build mod -c Release -p:GameDir="<Spielordner>"`, dann TischFix.dll und mod.json nach `Mods/tischfix/`.
Test (braucht mono und die DLLs aus BepInEx/core): `mcs -r:0Harmony.dll test/Test.cs mod/TischFix.cs`. Stellt den Fehler mit nachgebauten Patches nach. Im Spiel noch nicht geprüft.
Im Log: "Spieltische zurückgeholt: ...".

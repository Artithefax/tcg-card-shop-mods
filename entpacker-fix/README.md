# Entpacker-Fix
ShopLoader-Mod für TCG Card Shop Simulator 1.07 mit Pack Opener Utilities 1.3.4.

Ursache: Der Harmony-Prefix von Pack Opener Utilities auf `InteractableAutoPackOpener.Update` gibt `false` zurück, solange ein Automat arbeitet. Damit entfällt auch `InteractableObject.Update` (Bewegen, Prüfen der Stellfläche). Die Mod hängt einen Postfix an diesen Prefix und ruft das Basis-Update nach.
Inhalt der Automaten (`mod/Contents.cs`): Das Spiel verwendet Warenobjekte wieder. Im Testladen lag Ware zugleich im Automaten und an anderer Stelle; dadurch wurde aus einem Pack z. B. eine große Box, die sich nie öffnen lässt. Die Mod ersetzt solche Einträge durch die nächstliegende Packsorte, verhindert doppelte Rückgaben in den Vorrat und räumt zerstörte Einträge heraus. Wodurch die doppelte Nutzung entsteht, ist noch nicht belegt; die Mod schreibt den Auslöser ins Log ("Rückgabe von … verhindert").

Bauen: `dotnet build mod -c Release -p:GameDir="<Spielordner>"`, dann EntpackerFix.dll und mod.json nach `Mods/entpackerfix/`.
Prüfung ohne Spiel: `tests/` (Attrappen, HarmonyX aus BepInEx, mono).

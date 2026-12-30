# TCG Card Shop Mods

Mods für **TCG Card Shop Simulator** 1.07. Sie laufen über den ModLoader **ShopLoader** (ab 0.4.0), nicht direkt über BepInEx.

*English: Mods for TCG Card Shop Simulator 1.07, loaded by ShopLoader (0.4.0 or newer). The interface is in German. Download the ZIP from the Releases page and extract it into the game's `Mods` folder.*

## Was ist drin?

| Mod | Version | Was sie macht |
|---|---|---|
| **Better TCG Shop** | 0.16.0 | Eine App für alle Waren: Einkaufslisten mit einem Klick bestellen, Klemmbrett für Preisschilder, Lager, Preise, Verkaufs- und Kundenstatistik, zwei Wandtafeln und der Lager Chef als Angestellter. |
| **Entpacker-Fix** | 0.2.0 | Kartenentpacker lassen sich beim Öffnen verschieben und bleiben nicht an falscher Ware hängen. Nur sinnvoll mit *Pack Opener Utilities*. |
| **Tisch-Fix** | 0.1.0 | Spieltische gehen nicht mehr verloren, wenn *Basement* und *Build* zusammen laufen. |
| **Kunden-Fix** | 0.1.0 | Neue Kunden sind keine Kopien von bereits verkleideten Kunden mehr. |

## Installieren

1. Spiel beenden.
2. ZIP von der Releases-Seite herunterladen. `TCG-Card-Shop-Mods-….zip` enthält alle Mods, die anderen je eine.
3. In den Ordner `Mods` im Spielordner entpacken, sodass es zum Beispiel `Mods/bettertcgshop/mod.json` gibt.
4. Spiel starten. Better TCG Shop öffnet sich mit **F7**, das Klemmbrett mit **F6**.

Zum Entfernen den Ordner der Mod löschen. Vor dem ersten Start den Spielstand sichern.

## Selbst bauen

Mit dem .NET SDK 8, je Mod: `dotnet build <mod>/mod -c Release -p:GameDir="<Spielordner>"`. Dateien des Spiels sind hier nicht enthalten. Einzelheiten stehen in der README der jeweiligen Mod.

Inoffizielle Fan-Mods, nicht mit dem Entwickler des Spiels verbunden.

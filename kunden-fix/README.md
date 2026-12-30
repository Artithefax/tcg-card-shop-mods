# Kunden-Fix
ShopLoader-Mod für TCG Card Shop Simulator 1.07. Anlass: Nyxpaw 1.0.0 (Nexus 2491) trug sichtbar noch die Kleidung der ersetzten Kundin.

Ursache: `CustomerManager.ApplyTierSwap` setzt `m_CustomerPrefab` und `m_CustomerFemalePrefab` auf die ersten lebenden Kunden im Laden. `AddCustomerPrefab` und `GetNewCustomerPrefab` kopieren diese samt Aussehen (`CharacterCustomization.m_HasInit` ist dabei schon gesetzt, es wird also nicht neu gewürfelt). Nyxpaw blendet die alte Kleidung mit `Renderer.forceRenderingOff` aus; das speichert Unity nicht und kopiert es nicht mit. "TCG More and Richer Customers" legt viele Kunden nach und macht den Fehler häufig.
Abhilfe: Gleich nach `Awake` je eine unbenutzte Kopie als Vorlage zurücklegen.

Bauen: `dotnet build mod -c Release -p:GameDir="<Spielordner>"`, dann KundenFix.dll und mod.json nach `Mods/kundenfix/`.
Im Log: "Saubere Vorlagen: Kundin ja, Kunde ja". Nur außerhalb des Spiels gebaut, im Spiel noch nicht geprüft.

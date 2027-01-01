# Battery Status (BullDeck-Plugin)

Akkustand von Geräten je Taste. Kennung `com.github.bullworks-at.batterystatus`, Aktionen `.device` und `.all`. Allgemeine Regeln: siehe `..\..\CLAUDE.md`.

## Funktion

- Quellen (nur lesen, ohne Adminrechte): Geräte-Manager-Eigenschaft Bluetooth-Akku `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` per cfgmgr32 (wie Einstellungen → Bluetooth), verbunden = DN_STARTED bzw. `{83DA6326-…} 15`; Laptop-Akku per GetSystemPowerStatus („Dieser PC“); verbundene BullDeck-Tablets über die BullDeck-Erweiterung `bulldeck.tablets` {action: status} → {tablets: [{deck, name, level, charging}]}, danach bei jeder Änderung (Name = Deck-Name). Je Name ein Gerät (Namenszusätze wie „Hands-Free AG“ entfernt). Abfrage alle 20 s, Drücken sofort.
- Geräte mit eigenem Funk-Dongle (z. B. HyperX) melden den Akku meist nur an die Hersteller-Software – nicht verfügbar. Nicht verifiziert, welche Geräte des Users erscheinen: `BatteryStatus.exe list`.
- Taste `.device` (Einstellung `name`): grün ab 50 %, orange ab 20 %, rot darunter, grau = getrennt, ohne Farbe = nicht gefunden/einrichten. Name (oder Anzeigetext) oben, % groß, Balken.
- Taste `.all`: zeigt die Zahl verbundener Geräte und legt selbstständig (1,5 s nach Erscheinen, dann bei jeder Abfrage) per `bulldeck.createKeys` {keys:[{uuid, settings:{name}}]} Tasten für verbundene Geräte mit Akkustand an, die keine (sichtbare) Taste haben und noch nicht in ihren Einstellungen `known` stehen (gelöschte kommen so nicht wieder); Drücken legt alle fehlenden an, auch bekannte. 5 s Sperre bis zur Antwort. BullDeck legt sie in freie Tasten nach der Taste (danach von vorn), überschreibt nie; Antwort {created, skipped} erscheint 4 s auf der Taste.

## Aufbau

- `src/Devices.cs` – Akkus lesen; `src/View.cs` – Anzeige (`View`, `KeyImages`); `src/BatteryStatusPlugin.cs` – Protokoll.
- Tests: `tests/BatteryStatus.Tests` (`test.bat`). Diagnose: `BatteryStatus.exe list`. Protokoll: `%LOCALAPPDATA%\bullworks-at\BatteryStatus\battery-status.log`.
- Bauen: `pack.ps1`. `release.yml` liegt im Repo-Wurzelordner und gehört nach `.github\workflows\`.

# Battery Status für BullDeck

*[English version](README.en.md)*

Ein Plugin im **Stream-Deck-Plugin-Format** für [BullDeck](https://github.com/bullworks-at/bulldeck). Es zeigt den **Akkustand deiner Geräte** auf Tasten: Bluetooth-Maus, -Tastatur, -Kopfhörer, Controller, den Akku deines Laptops und – in BullDeck – die verbundenen BullDeck-Tablets.

**Läuft nur unter Windows** (10/11).

## Tasten

| Taste | Anzeige |
|---|---|
| **Akku eines Geräts** | Name, Ladestand in % und Balken. **Grün** ab 50 %, **orange** ab 20 %, **rot** darunter, **grau** wenn das Gerät gerade nicht verbunden ist. Drücken fragt sofort neu ab. |
| **Alle Geräte** | zeigt, wie viele Geräte verbunden sind, und legt **selbstständig** für jedes Gerät mit Akkustand eine Taste an – auch für später hinzukommende. Die Tasten kommen in der Reihenfolge der **freien** Tasten nach dieser; belegte werden nie überschrieben. Eine gelöschte Geräte-Taste kommt nicht von selbst wieder; Drücken legt alle fehlenden neu an. Nur in BullDeck. |

## Welche Geräte erscheinen

- Alles, wofür Windows selbst einen Akkustand kennt – dieselben Werte wie unter **Einstellungen → Bluetooth und Geräte**.
- Geräte mit eigenem Funk-Stick (viele Gaming-Headsets und -Mäuse) melden den Akku oft nur an die Software des Herstellers. Diese fehlen dann.
- Prüfen: `BatteryStatus.exe list` in einer Konsole zeigt alles, was Windows meldet.

## Datenschutz

- Das Plugin liest nur Geräteeigenschaften von Windows, ohne Adminrechte. Es schickt **nichts ins Internet** und hat keine Telemetrie.
- Protokoll: `%LOCALAPPDATA%\bullworks-at\BatteryStatus\battery-status.log`.

## Bauen

- `pack.ps1` – baut und verpackt als `.streamDeckPlugin` (braucht das .NET 10 SDK).
- `test.bat` – automatische Tests.

## Lizenz

[PolyForm Strict 1.0.0](LICENSE).

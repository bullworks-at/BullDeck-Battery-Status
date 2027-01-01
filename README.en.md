# Battery Status for BullDeck

*[Deutsche Version](README.md)*

A plugin in **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck). It shows the **battery level of your devices** on keys: Bluetooth mouse, keyboard, headphones, controllers and your laptop battery.

**Windows only** (10/11).

## Keys

| Key | Shows |
|---|---|
| **Device battery** | name, level in % and a bar. **Green** from 50 %, **orange** from 20 %, **red** below, **grey** when the device is not connected. Pressing refreshes immediately. |
| **Add all devices** | shows how many devices are connected. Pressing adds a key for every connected device that has none yet – in the order of the **free** keys after this one. Occupied keys are never overwritten. BullDeck only. |

## Which devices appear

- Everything Windows itself knows a battery level for – the same values as in **Settings → Bluetooth & devices**.
- Devices with their own wireless dongle (many gaming headsets and mice) often report their battery only to the manufacturer's software. These will be missing.
- Check: `BatteryStatus.exe list` in a console shows everything Windows reports.

## Privacy

- The plugin only reads device properties from Windows, without administrator rights. It sends **nothing to the internet** and has no telemetry.
- Log: `%LOCALAPPDATA%\bullworks-at\BatteryStatus\battery-status.log`.

## Building

- `pack.ps1` – builds and packs as `.streamDeckPlugin` (needs the .NET 10 SDK).
- `test.bat` – automated tests.

## License

[PolyForm Strict 1.0.0](LICENSE).

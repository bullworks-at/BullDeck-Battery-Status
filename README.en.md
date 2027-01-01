# Battery Status for BullDeck

*[Deutsche Version](README.md)*

A plugin in **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck). It shows the **battery level of your devices** on keys: Bluetooth mouse, keyboard, headphones, controllers, your laptop battery and – in BullDeck – the connected BullDeck tablets.

**Windows only** (10/11).

## Keys

| Key | Shows |
|---|---|
| **Device battery** | name, level in % and a bar. **Green** from 50 %, **orange** from 20 %, **red** below, **grey** when the device is not connected. Pressing refreshes immediately. |
| **All devices** | shows how many devices are connected and **automatically** adds a key for every device that reports a battery level – including ones that show up later. Keys go into the **free** keys after this one, in order; occupied keys are never overwritten. A deleted device key does not come back by itself; pressing re-adds all missing ones. BullDeck only. |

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

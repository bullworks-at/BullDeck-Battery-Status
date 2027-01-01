using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace BatteryStatus;

/// <summary>
/// Plugin im Stream-Deck/OpenDeck-Format für BullDeck: Akkustand von Geräten (Bluetooth, Laptop-Akku) je Taste,
/// grün ab 50 %, orange ab 20 %, rot darunter, grau wenn getrennt. Die Taste „Alle Geräte“ legt für jedes verbundene
/// Gerät eine Taste an – in freie Tasten nach ihr (BullDeck-Erweiterung „bulldeck.createKeys“).
///
/// Start: BatteryStatus.exe -port P -pluginUUID U -registerEvent registerPlugin -info {...}
///        BatteryStatus.exe list   (Diagnose: alles, was Windows meldet)
/// </summary>
public static class BatteryStatusPlugin
{
    public const string DeviceUuid = "com.github.bullworks-at.batterystatus.device";
    public const string AllUuid = "com.github.bullworks-at.batterystatus.all";

    sealed class Ctx
    {
        public string Action = DeviceUuid;
        public JsonObject Settings = new();
        public string Title = "", TitleColor = "#FFFFFF", Image = "";
        public string? Message; public long MessageUntil;
    }

    static readonly Dictionary<string, Ctx> Contexts = new();
    static readonly object Lock = new();
    static ClientWebSocket? _ws;
    static readonly SemaphoreSlim SendLock = new(1, 1);
    static List<Device> _devices = [];
    static Timer? _tick;

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "list")
        {
            foreach (var d in Devices.All(includeDisconnected: true))
                Console.WriteLine($"{(d.Connected ? "verbunden" : "getrennt ")}  {d.Percent,3} %  {d.Name}{(d.Charging ? " (lädt)" : "")}");
            Console.WriteLine();
            Console.WriteLine("Rohdaten (Geräte-Manager):");
            foreach (var (d, id) in Devices.BluetoothRaw()) Console.WriteLine($"  {d.Percent,3} %  {(d.Connected ? "an " : "aus")}  {d.Name}  [{id}]");
            return 0;
        }

        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bullworks-at", "BatteryStatus");
        Log.ToFile(Path.Combine(dataDir, "battery-status.log"));

        string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{n} fehlt"); }
        var port = int.Parse(Arg("-port"));
        var uuid = Arg("-pluginUUID");
        var reg = Arg("-registerEvent");

        _ws = new ClientWebSocket();
        _ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), default).GetAwaiter().GetResult();
        Send(new JsonObject { ["event"] = reg, ["uuid"] = uuid });
        Log.Info("Battery-Status-Plugin verbunden");

        Refresh();
        // Akkustände ändern sich langsam: alle 20 s abfragen
        _tick = new Timer(_ => { Refresh(); UpdateAll(); }, null, 20000, 20000);

        var buf = new byte[1 << 16];
        while (_ws.State == WebSocketState.Open)
        {
            var ms = new MemoryStream();
            WebSocketReceiveResult r;
            try
            {
                do { r = _ws.ReceiveAsync(buf, default).GetAwaiter().GetResult(); ms.Write(buf, 0, r.Count); }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
            }
            catch (WebSocketException) { break; }
            if (r.MessageType == WebSocketMessageType.Close) break;
            try { Handle(JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray()))!.AsObject()); }
            catch (Exception e) { Log.Error("Nachricht: " + e.Message); }
        }
        return 0;
    }

    static void Refresh()
    {
        var list = Devices.All(includeDisconnected: true);
        lock (Lock) _devices = list;
    }

    static void Send(JsonObject m)
    {
        var ws = _ws;
        if (ws?.State != WebSocketState.Open) return;
        SendLock.Wait();
        try { ws.SendAsync(Encoding.UTF8.GetBytes(m.ToJsonString()), WebSocketMessageType.Text, true, default).GetAwaiter().GetResult(); }
        catch (Exception) { }
        finally { SendLock.Release(); }
    }

    static void Handle(JsonObject m)
    {
        var ev = (string?)m["event"]; var ctx = (string?)m["context"];
        var settings = m["payload"]?["settings"] as JsonObject;
        switch (ev)
        {
            case "willAppear":
                var act = (string?)m["action"];
                if (act is not (DeviceUuid or AllUuid)) return;
                lock (Lock) Contexts[ctx!] = new Ctx { Action = act, Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject() };
                UpdateKey(ctx!);
                break;
            case "willDisappear":
                lock (Lock) Contexts.Remove(ctx!);
                break;
            case "didReceiveSettings":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var c)) c.Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject();
                UpdateKey(ctx!);
                break;
            case "titleParametersDidChange":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var tc))
                {
                    tc.Title = (string?)m["payload"]?["title"] ?? "";
                    tc.TitleColor = (string?)m["payload"]?["titleParameters"]?["titleColor"] ?? "#FFFFFF";
                }
                UpdateKey(ctx!);
                break;
            case "keyDown":
                KeyDown(ctx!);
                break;
            case "bulldeck.createKeys":
                var created = (int?)m["payload"]?["created"] ?? 0; var skipped = (int?)m["payload"]?["skipped"] ?? 0;
                ShowMessage(ctx!, skipped > 0 ? $"+{created}, {skipped} ohne Platz" : created > 0 ? $"+{created}" : "kein Platz");
                break;
            case "sendToPlugin":
                if (m["payload"] is JsonObject p && (string?)p["cmd"] == "list") SendList(ctx!);
                break;
        }
    }

    static void SendList(string ctx)
    {
        _ = Task.Run(() =>
        {
            Refresh();
            List<Device> list; lock (Lock) list = _devices;
            var arr = new JsonArray();
            foreach (var d in list) arr.Add(new JsonObject { ["name"] = d.Name, ["percent"] = d.Percent, ["connected"] = d.Connected });
            Send(new JsonObject
            {
                ["event"] = "sendToPropertyInspector", ["context"] = ctx, ["action"] = DeviceUuid,
                ["payload"] = new JsonObject { ["type"] = "list", ["items"] = arr },
            });
            UpdateAll();
        });
    }

    static void KeyDown(string ctx)
    {
        string act; lock (Lock) { if (!Contexts.TryGetValue(ctx, out var c)) return; act = c.Action; }
        if (act == DeviceUuid) { _ = Task.Run(() => { Refresh(); UpdateAll(); }); return; }   // Drücken fragt sofort neu ab

        // „Alle Geräte“: für jedes verbundene Gerät ohne eigene Taste eine Taste anlegen
        _ = Task.Run(() =>
        {
            Refresh();
            List<Device> list; HashSet<string> shown;
            lock (Lock)
            {
                list = _devices.Where(d => d.Connected).ToList();
                shown = Contexts.Values.Where(c => c.Action == DeviceUuid).Select(c => Str(c.Settings, "name")).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            }
            var keys = new JsonArray();
            foreach (var d in list.Where(d => !shown.Contains(d.Name)))
                keys.Add(new JsonObject { ["uuid"] = DeviceUuid, ["settings"] = new JsonObject { ["name"] = d.Name } });
            if (keys.Count == 0) { ShowMessage(ctx, list.Count == 0 ? "keine Geräte" : "schon da"); return; }
            Log.Info($"Lege {keys.Count} Geräte-Taste(n) an");
            Send(new JsonObject { ["event"] = "bulldeck.createKeys", ["context"] = ctx, ["payload"] = new JsonObject { ["keys"] = keys } });
        });
    }

    static void ShowMessage(string ctx, string text)
    {
        lock (Lock) if (Contexts.TryGetValue(ctx, out var c)) { c.Message = text; c.MessageUntil = Environment.TickCount64 + 4000; }
        UpdateKey(ctx);
        Task.Delay(4200).ContinueWith(_ => UpdateKey(ctx));
    }

    static void UpdateAll()
    {
        List<string> all; lock (Lock) all = Contexts.Keys.ToList();
        foreach (var c in all) UpdateKey(c);
    }

    static void UpdateKey(string ctx)
    {
        string img;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var k)) return;
            if (k.Message != null && Environment.TickCount64 > k.MessageUntil) k.Message = null;
            KeyView v;
            if (k.Action == AllUuid) v = View.ForAll(_devices.Count(d => d.Connected), k.Title, k.Message);
            else
            {
                var name = Str(k.Settings, "name");
                var d = _devices.FirstOrDefault(x => x.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
                v = View.ForDevice(name, d, k.Title);
            }
            img = KeyImages.DataUrl(KeyImages.Svg(v, k.TitleColor));
            if (img == k.Image) return;
            k.Image = img;
        }
        Send(new JsonObject { ["event"] = "setImage", ["context"] = ctx, ["payload"] = new JsonObject { ["image"] = img, ["target"] = 0 } });
    }

    static string Str(JsonObject? o, string k) => o?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";
}

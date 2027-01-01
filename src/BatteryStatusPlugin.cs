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
        public string? Message; public long MessageUntil, WaitUntil;
    }

    static readonly Dictionary<string, Ctx> Contexts = new();
    static readonly object Lock = new();
    static ClientWebSocket? _ws;
    static readonly SemaphoreSlim SendLock = new(1, 1);
    static List<Device> _devices = [];
    /// <summary>Verbundene BullDeck-Tablets (kommen von BullDeck über „bulldeck.tablets“, nicht von Windows).</summary>
    static List<Device> _tablets = [];
    static bool _tabletsAsked;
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
        _tick = new Timer(_ => { Refresh(); UpdateAll(); AutoCreateAll(); }, null, 20000, 20000);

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
        lock (Lock) _devices = _tablets.Concat(list).ToList();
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
                bool ask;
                lock (Lock) { Contexts[ctx!] = new Ctx { Action = act, Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject() }; ask = !_tabletsAsked; _tabletsAsked = true; }
                // Tablet-Akkus bei BullDeck abonnieren (OpenDeck/Stream Deck antworten nicht – dann eben ohne Tablets)
                if (ask) Send(new JsonObject { ["event"] = "bulldeck.tablets", ["context"] = ctx, ["payload"] = new JsonObject { ["action"] = "status" } });
                UpdateKey(ctx!);
                // Kurz warten, bis die übrigen Tasten der Seite da sind (sonst würden vorhandene doppelt angelegt)
                if (act == AllUuid) { var ac = ctx!; Task.Delay(1500).ContinueWith(_ => AutoCreate(ac)); }
                break;
            case "willDisappear":
                lock (Lock) { Contexts.Remove(ctx!); if (Contexts.Count == 0) _tabletsAsked = false; }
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
            case "bulldeck.tablets":
                var tabs = new List<Device>();
                foreach (var t in (m["payload"]?["tablets"] as JsonArray)?.OfType<JsonObject>() ?? [])
                {
                    var tn = (string?)t["name"];
                    if (string.IsNullOrWhiteSpace(tn)) continue;
                    tabs.Add(new Device(tn.Trim(), (int?)t["level"] ?? -1, true, (bool?)t["charging"] ?? false, "tablet"));
                }
                lock (Lock) { _tablets = tabs; _devices = tabs.Concat(_devices.Where(d => d.Kind != "tablet")).ToList(); }
                UpdateAll();
                AutoCreateAll();
                break;
            case "bulldeck.createKeys":
                var created = (int?)m["payload"]?["created"] ?? 0; var skipped = (int?)m["payload"]?["skipped"] ?? 0;
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var wc)) wc.WaitUntil = 0;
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

        // „Alle Geräte“ von Hand: auch Geräte, deren Taste gelöscht wurde, wieder anlegen
        _ = Task.Run(() => { Refresh(); AutoCreate(ctx, manual: true); });
    }

    /// <summary>
    /// Die Taste „Alle Geräte“ legt selbstständig für jedes Gerät, das einen Akkustand liefert, eine Taste an –
    /// beim Erscheinen und bei jeder Abfrage (alle 20 s). Bereits angelegte Geräte merkt sie sich in ihren
    /// Einstellungen („known“): Löscht man eine Taste, kommt sie nicht von selbst wieder (nur per Drücken).
    /// </summary>
    static void AutoCreate(string ctx, bool manual = false)
    {
        List<Device> list; HashSet<string> shown, known;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var c) || c.Action != AllUuid) return;
            if (Environment.TickCount64 < c.WaitUntil) return;   // letzte Anlage noch unterwegs
            list = _devices.Where(d => d.Connected && d.Percent >= 0).ToList();
            shown = Contexts.Values.Where(x => x.Action == DeviceUuid).Select(x => Str(x.Settings, "name")).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            known = (c.Settings["known"] as JsonArray)?.Select(n => (string?)n ?? "").ToHashSet(StringComparer.CurrentCultureIgnoreCase)
                    ?? new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        }
        var todo = list.Where(d => !shown.Contains(d.Name) && (manual || !known.Contains(d.Name))).ToList();
        if (todo.Count == 0) { if (manual) ShowMessage(ctx, list.Count == 0 ? "keine Geräte" : "schon da"); return; }
        var keys = new JsonArray();
        foreach (var d in todo) keys.Add(new JsonObject { ["uuid"] = DeviceUuid, ["settings"] = new JsonObject { ["name"] = d.Name } });
        JsonObject settings;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var c)) return;
            foreach (var d in todo) known.Add(d.Name);
            c.Settings["known"] = new JsonArray(known.OrderBy(n => n).Select(n => (JsonNode)n).ToArray());
            c.WaitUntil = Environment.TickCount64 + 5000;
            settings = (JsonObject)c.Settings.DeepClone();
        }
        Log.Info($"Lege {keys.Count} Geräte-Taste(n) an: {string.Join(", ", todo.Select(d => d.Name))}");
        Send(new JsonObject { ["event"] = "setSettings", ["context"] = ctx, ["payload"] = settings });
        Send(new JsonObject { ["event"] = "bulldeck.createKeys", ["context"] = ctx, ["payload"] = new JsonObject { ["keys"] = keys } });
    }

    static void AutoCreateAll()
    {
        List<string> all; lock (Lock) all = Contexts.Where(kv => kv.Value.Action == AllUuid).Select(kv => kv.Key).ToList();
        foreach (var c in all) AutoCreate(c);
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

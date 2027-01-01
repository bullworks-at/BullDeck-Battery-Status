using System.Runtime.InteropServices;

namespace BatteryStatus;

/// <summary>Ein Gerät mit Akku: Name (zugleich Kennung der Taste), Ladestand 0–100, ob es gerade verbunden ist.</summary>
public sealed record Device(string Name, int Percent, bool Connected, bool Charging = false, string Kind = "bluetooth");

/// <summary>
/// Liest die Akkustände, die Windows kennt – nur lesen, ohne Adminrechte:
/// <list type="bullet">
/// <item>Bluetooth-Geräte (Maus, Tastatur, Kopfhörer …): Geräte-Eigenschaft „Bluetooth-Akku“ des Geräte-Managers
/// (dieselbe Angabe wie unter Einstellungen → Bluetooth), per cfgmgr32.</item>
/// <item>Akku dieses PCs (Laptop) per GetSystemPowerStatus.</item>
/// </list>
/// Geräte mit eigenem Funk-Dongle melden ihren Akku meist nur an die Hersteller-Software – die fehlen hier.
/// </summary>
public static class Devices
{
    public const string ThisPc = "Dieser PC";

    public static List<Device> All(bool includeDisconnected = false)
    {
        var list = new List<Device>();
        if (!OperatingSystem.IsWindows()) return list;
        try { if (PcBattery() is { } pc) list.Add(pc); } catch (Exception e) { Log.Info("PC-Akku: " + e.Message); }
        try { list.AddRange(Bluetooth()); } catch (Exception e) { Log.Info("Bluetooth-Akkus: " + e.Message); }
        // Ein Gerät hat oft mehrere Einträge (z. B. Kopfhörer: Audio und Freisprechen) – je Name einmal
        return list.GroupBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => g.OrderByDescending(d => d.Connected).First())
            .Where(d => includeDisconnected || d.Connected)
            .OrderBy(d => d.Kind == "pc" ? 0 : 1).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // ------------------------------------------------------------ PC-Akku

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    static Device? PcBattery()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        if ((s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100) return null;   // kein Akku
        return new Device(ThisPc, s.BatteryLifePercent, true, (s.BatteryFlag & 8) != 0, "pc");
    }

    // ------------------------------------------------------------ Bluetooth (Geräte-Manager-Eigenschaften)

    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; public DEVPROPKEY(string g, uint p) { fmtid = new Guid(g); pid = p; } }

    static readonly DEVPROPKEY KeyBattery = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);      // DEVPKEY_Bluetooth_Battery (Byte, %)
    static readonly DEVPROPKEY KeyFriendly = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);    // DEVPKEY_Device_FriendlyName
    static readonly DEVPROPKEY KeyDesc = new("a45c254e-df1c-4efd-8020-67d146a850e0", 2);         // DEVPKEY_Device_DeviceDesc
    static readonly DEVPROPKEY KeyConnected = new("83da6326-97a6-4088-9453-a1923f573b29", 15);   // DEVPKEY_Device_IsConnected (Bool), falls vorhanden

    const uint CM_GETIDLIST_FILTER_PRESENT = 0x100, CR_SUCCESS = 0, CR_BUFFER_SMALL = 0x1A, DN_STARTED = 0x8;
    const uint DEVPROP_TYPE_BYTE = 3, DEVPROP_TYPE_BOOLEAN = 0x11, DEVPROP_TYPE_STRING = 0x12;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_ID_List_SizeW(out int len, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_ID_ListW(string? filter, char[] buf, int len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Locate_DevNodeW(out uint inst, string id, uint flags);
    [DllImport("cfgmgr32.dll")] static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint inst, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern uint CM_Get_DevNode_PropertyW(uint inst, ref DEVPROPKEY key, out uint type, byte[]? buf, ref int size, uint flags);

    static byte[]? Prop(uint inst, DEVPROPKEY key, out uint type)
    {
        int size = 0;
        var r = CM_Get_DevNode_PropertyW(inst, ref key, out type, null, ref size, 0);
        if (r != CR_BUFFER_SMALL || size <= 0) return null;
        var buf = new byte[size];
        return CM_Get_DevNode_PropertyW(inst, ref key, out type, buf, ref size, 0) == CR_SUCCESS ? buf : null;
    }

    static string? StrProp(uint inst, DEVPROPKEY key) =>
        Prop(inst, key, out var t) is { } b && t == DEVPROP_TYPE_STRING ? System.Text.Encoding.Unicode.GetString(b).TrimEnd('\0') : null;

    /// <summary>Alle Geräte-Einträge mit Bluetooth-Akku-Angabe, auch die Rohdaten für die Diagnose.</summary>
    public static IEnumerable<(Device dev, string id)> BluetoothRaw()
    {
        if (CM_Get_Device_ID_List_SizeW(out var len, null, CM_GETIDLIST_FILTER_PRESENT) != CR_SUCCESS || len <= 0) yield break;
        var buf = new char[len];
        if (CM_Get_Device_ID_ListW(null, buf, len, CM_GETIDLIST_FILTER_PRESENT) != CR_SUCCESS) yield break;
        foreach (var id in new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (CM_Locate_DevNodeW(out var inst, id, 0) != CR_SUCCESS) continue;
            if (Prop(inst, KeyBattery, out var bt) is not { Length: >= 1 } bb || bt != DEVPROP_TYPE_BYTE) continue;
            int pct = bb[0];
            if (pct > 100) continue;
            var name = StrProp(inst, KeyFriendly) ?? StrProp(inst, KeyDesc) ?? id;
            bool connected = CM_Get_DevNode_Status(out var st, out _, inst, 0) == CR_SUCCESS && (st & DN_STARTED) != 0;
            if (Prop(inst, KeyConnected, out var ct) is { Length: >= 1 } cb && ct == DEVPROP_TYPE_BOOLEAN) connected = cb[0] != 0;
            yield return (new Device(CleanName(name), pct, connected), id);
        }
    }

    static IEnumerable<Device> Bluetooth() => BluetoothRaw().Select(x => x.dev);

    /// <summary>„Kopfhörer (HyperX Cloud Alpha Wireless) Hands-Free AG“ → „HyperX Cloud Alpha Wireless“ u. ä.</summary>
    public static string CleanName(string name)
    {
        var n = name.Trim();
        foreach (var suffix in new[] { " Hands-Free AG", " Hands-Free", " Stereo", " Avrcp Transport", " AVRCP Transport" })
            if (n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) n = n[..^suffix.Length].Trim();
        return n.Length > 0 ? n : name;
    }
}

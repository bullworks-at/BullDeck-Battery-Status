using System.Globalization;
using System.Security;
using System.Text;

namespace BatteryStatus;

/// <summary>Was eine Taste zeigt: Hintergrund (null = keiner), Name, Wert, Zusatz und optional Ladebalken (0–1).</summary>
public sealed record KeyView(string? Bg, string Label, string Value, string Sub = "", double? Level = null);

public static class View
{
    public const string Green = "#2E7D32", Orange = "#C26A00", Red = "#B3261E", Grey = "#5C6470";

    /// <summary>Farbe nach Ladestand: ab 50 % grün, ab 20 % orange, darunter rot.</summary>
    public static string ColorFor(int percent) => percent >= 50 ? Green : percent >= 20 ? Orange : Red;

    /// <param name="title">Anzeigetext der Taste – ersetzt den Gerätenamen</param>
    public static KeyView ForDevice(string name, Device? d, string title)
    {
        var label = title.Trim().Length > 0 ? title : name.Length > 0 ? name : "Akku";
        if (name.Length == 0) return new KeyView(null, label, "einrichten", "Gerät wählen");
        if (d == null) return new KeyView(null, label, "–", "nicht gefunden");
        if (!d.Connected) return new KeyView(Grey, label, "–", "getrennt");
        if (d.Percent < 0) return new KeyView(Grey, label, "?", "unbekannt");
        return new KeyView(ColorFor(d.Percent), label, $"{d.Percent} %", d.Charging ? "lädt" : "", d.Percent / 100.0);
    }

    public static KeyView ForAll(int count, string title, string? message) =>
        new(null, title.Trim().Length > 0 ? title : "Alle Geräte", message ?? count.ToString(CultureInfo.InvariantCulture),
            message != null ? "" : count == 1 ? "Gerät" : "Geräte");
}

/// <summary>Tastenbilder als SVG (144 × 144), Schrift wie bei normalen BullDeck-Tasten.</summary>
public static class KeyImages
{
    public static string Svg(KeyView v, string labelColor = "#FFFFFF")
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        if (v.Bg != null) sb.Append("<rect width='144' height='144' fill='").Append(v.Bg).Append("'/>");
        var fg = System.Text.RegularExpressions.Regex.IsMatch(labelColor, "^#[0-9a-fA-F]{6}$") ? labelColor : "#FFFFFF";
        var muted = v.Bg != null ? "#FFFFFF" : "#9AA0A8";

        // Name oben (bis zwei Zeilen), Wert groß, darunter Zusatz und Balken
        var lines = Wrap(v.Label, 19, 2);
        float y = lines.Count == 1 ? 34 : 26;
        foreach (var l in lines) { sb.Append(Text(l, 72, y, 19, fg, "700")); y += 22; }
        var val = v.Value;
        sb.Append(Text(val, 72, 90, val.Length <= 5 ? 36 : 26, "#FFFFFF", "700"));
        if (v.Sub.Length > 0) sb.Append(Text(Fit(v.Sub, 16), 72, v.Level != null ? 112 : 118, 15, muted, "600"));
        if (v.Level is { } lv)
        {
            float w = 112 * (float)Math.Clamp(lv, 0, 1);
            sb.Append("<rect x='16' y='122' width='112' height='8' rx='4' fill='#000000' fill-opacity='0.3'/>");
            if (w > 0.5f) sb.Append("<rect x='16' y='122' width='").Append(F(Math.Max(w, 8))).Append("' height='8' rx='4' fill='#FFFFFF'/>");
        }
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Zeilenumbrüche (Shift+Enter) bleiben, lange Zeilen an Leerzeichen umbrechen, höchstens <paramref name="max"/> Zeilen.</summary>
    public static List<string> Wrap(string text, float size, int max)
    {
        int chars = Math.Max(1, (int)(136 / (size * 0.58f)));
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var cur = "";
            foreach (var w in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (cur.Length == 0) cur = w;
                else if (cur.Length + 1 + w.Length <= chars) cur += " " + w;
                else { lines.Add(cur); cur = w; }
            }
            if (cur.Length > 0) lines.Add(cur);
        }
        if (lines.Count == 0) lines.Add("");
        if (lines.Count > max) { lines = lines.Take(max).ToList(); lines[^1] = Fit(lines[^1] + "…", chars); }
        return lines.Select(l => Fit(l, chars)).ToList();
    }

    static string Fit(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    static string Text(string s, float x, float y, float size, string fill, string weight) =>
        $"<text x='{F(x)}' y='{F(y)}' font-family='Segoe UI, Arial, sans-serif' font-size='{F(size)}' font-weight='{weight}' fill='{fill}' text-anchor='middle'>{SecurityElement.Escape(s)}</text>";

    static string F(float f) => f.ToString("0.#", CultureInfo.InvariantCulture);

    public static string DataUrl(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
}

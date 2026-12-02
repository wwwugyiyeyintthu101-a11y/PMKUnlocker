namespace PMKUnlocker;

// ADB Read Info — 72Flasher မှာပါပြီး PMK မှာ ယာဉ်တဲ့ device fields တွေ (UFS, Chip ID,
// Hardware, FRP, uptime) ကို တူညီအောင် ပြဖို့ pure formatter များ။ adb ခေါ်မှု မပါဘူး —
// ဖြစ်နိုင်ရင် shell output string ဝင်၊ တည်ငြိမ်တဲ့ label string ထွက်မယ်။
public static class DeviceInfo
{
    /// <summary>/sys/block/sda/size (512 B sectors) → "253.6 GB". Invalid or empty → "".</summary>
    public static string FormatUfsSize(string? sectorsRaw)
    {
        string t = (sectorsRaw ?? "").Trim();
        if (!long.TryParse(t, out long sectors) || sectors <= 0) return "";
        double gb = sectors * 512.0 / 1_000_000_000.0;
        return gb.ToString("F1") + " GB";
    }

    /// <summary>UFS chip identity tuple: Brand, Model, SizeText (decimal GB). Missing rows → "".</summary>
    public readonly record struct UfsPartsValue(string Brand, string Model, string SizeText)
    {
        public bool HasBrand => Brand.Length > 0;
    }

    /// <summary>
    /// `cat /sys/block/sda/device/vendor /sys/block/sda/device/model /sys/block/sda/size`
    /// → parts. A bare integer line is the sector count, the first two text lines are vendor
    /// and model — so a missing row never shifts the meaning. Nothing usable → all "".
    /// </summary>
    public static UfsPartsValue UfsParts(string? raw)
    {
        var lines = (raw ?? "")
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.Contains("denied") && !l.Contains("No such"))
            .ToList();
        string size = "";
        var text = new List<string>();
        foreach (string l in lines)
        {
            if (size.Length == 0 && long.TryParse(l, out _)) size = l;   // /sys/block/sda/size
            else text.Add(l);
        }
        return new UfsPartsValue(
            text.Count > 0 ? text[0] : "",
            text.Count > 1 ? text[1] : "",
            FormatUfsSize(size));
    }

    /// <summary>`ls -l /dev/block/by-name/frp` → "sda9" (the symlink target's file name). No link → "".</summary>
    public static string FrpTarget(string? lsOut)
    {
        if (string.IsNullOrWhiteSpace(lsOut)) return "";
        if (lsOut.Contains("No such") || lsOut.Contains("Permission denied")) return "";
        System.Text.RegularExpressions.Match m =
            System.Text.RegularExpressions.Regex.Match(lsOut, @"->\s*/dev/block/(\S+)");
        return m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>/proc/uptime first field (s) → "148416.12s (41.2 h)". Days/hours/minutes chosen by size. Invalid → "".</summary>
    public static string FormatUptime(string? raw)
    {
        System.Text.RegularExpressions.Match m =
            System.Text.RegularExpressions.Regex.Match(raw ?? "", @"^\s*(\d+(?:\.\d+)?)");
        if (m.Success == false || !double.TryParse(m.Groups[1].Value, out double s) || s < 0) return "";
        string secs = s.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "s";
        if (s < 60) return secs;
        string human = s < 3600
            ? (s / 60).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " min"
            : s < 86400
                ? (s / 3600).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " h"
                : (s / 86400).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " d";
        return secs + " (" + human + ")";
    }

    /// <summary>/proc/uptime first field → raw seconds with two decimals, e.g. "149399.78" (72Flasher style). Invalid → "".</summary>
    public static string UptimeSeconds(string? raw)
    {
        System.Text.RegularExpressions.Match m =
            System.Text.RegularExpressions.Regex.Match(raw ?? "", @"^\s*(\d+(?:\.\d+)?)");
        return m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>ro.boot.hwc / ro.boot.hwlevel / ro.boot.hwversion → "CN / MP / 17.9.0". Empty pieces drop out; nothing → "".</summary>
    public static string HardwareLine(string? hwc, string? level, string? version)
    {
        var parts = new[] { hwc, level, version }
            .Select(p => (p ?? "").Trim())
            .Where(p => p.Length > 0);
        string joined = string.Join(" / ", parts);
        return joined;
    }
}

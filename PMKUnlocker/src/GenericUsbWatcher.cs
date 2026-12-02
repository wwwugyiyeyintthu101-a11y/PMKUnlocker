#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace PMKUnlocker
{
    /// <summary>
    /// Generic USB hotplug snapshot — မည်သည့် phone (VID/PID ဘယ်လိုပဲဖြစ်ဖြစ်) USB ပေါ်မှာ
    /// ရှိ/မရှိ + ဘယ် driver service နဲ့ bind ထားလဲ ချက်ချင်း သိဖို့။
    /// Win32_USBControllerDevice (association) က USB device node အားလုံးကို တစ်ခါ query နဲ့
    /// ရတာမို့ PowerShell spawn ထက် အမြန်ပါ (~100-300ms vs ~1s+)။
    /// ဒါက "fallback" detection ပါ — ADB/fastboot/MTK VCOM ကို ရှာတဲ့ မူလ logic ရှိပြီးသား၊
    /// အဲဒါ မထိခိုက်စေရ (CheckAllDevicesAsync ရဲ့ နောက်ဆုံး else branch မှာသာ ခေါ်တယ်)။
    /// </summary>
    internal static class GenericUsbWatcher
    {
        public sealed class UsbHit
        {
            public string InstanceId;
            public string Name;
            public string Service;
            public string Vid;
            public string Pid;

            public string Label
            {
                get
                {
                    string svc = string.IsNullOrWhiteSpace(Service) ? "no driver" : Service;
                    string name = string.IsNullOrWhiteSpace(Name) ? "Unknown device" : Name;
                    return (Vid.Length > 0 ? Vid + ":" + Pid + " " : "") + name + "  [" + svc + "]";
                }
            }
        }

        // ဖုန်းလို့ သိရဖို့ — VID whitelist (brand အများစု) + နာမည် keyword
        private static readonly string[] PhoneVids =
        {
            "18D1", // Google / ADB interface default
            "2717", // Xiaomi / Redmi / POCO
            "04E8", // Samsung
            "0E8D", // MediaTek (BROM / Preloader / VCOM)
            "12D1", // Huawei
            "1782", // Spreadtrum / UniSoc
            "19D2", // ZTE
            "22D9", // OPPO
            "2A70", "2A45", // OnePlus
            "05C6", // Qualcomm (EDL / diag)
            "0BB4", // HTC
            "0FCE", // Sony
            "1004", // LG
            "22B8", // Motorola
            "1BBB", // TCL / Alcatel
            "201E", // Haier
            "2ADB", // Google ADB alt
            "0489", // Foxconn (phone radio)
            "0414"  // Sharp
        };

        private static readonly string[] PhoneNameKeys =
            { "android", "adb", "mi assistant", "sideload", "preloader", "brom", "fastboot", "mtp", "portable", "diag", "qusb", "qdloader", "edl", "vcom", "bootloader" };

        /// <summary>ဖုန်းနဲ့ ကိုက်နိုင်တဲ့ device လား — ဖုန်း VID (သို့) နာမည် keyword။ mouse/keyboard/hub မပါ။</summary>
        public static bool IsPhoneLike(UsbHit u)
        {
            if (u == null) return false;
            foreach (string v in PhoneVids) if (u.Vid == v) return true;
            string hay = (u.Name ?? "").ToLowerInvariant();
            foreach (string k in PhoneNameKeys) if (hay.Contains(k)) return true;
            return false;
        }

        /// <summary>Present USB device nodes (VID/PID known) — WMI one-shot, fast. Last error for diagnostics.</summary>
        public static string LastError = "";

        public static List<UsbHit> Snapshot()
        {
            var hits = new List<UsbHit>();
            try
            {
                // WQL LIKE မှာ '\' က escape char — 'USB\%' ဆို literal '%' ကို ရှာတာမို့ ဘယ် device မှ မကိုက်။
                // ရိုးရိုး 'USB%' နဲ့ ယူပြီး code ထဲမှာ VID/PID regex နဲ့ တိုက်စစ်တယ်။
                using var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT DeviceID, Name, Service FROM Win32_PnPEntity WHERE DeviceID LIKE 'USB%'");
                foreach (var mo in searcher.Get())
                {
                    string id = (Convert.ToString(mo["DeviceID"]) ?? "").Trim();
                    if (id.Length == 0) continue;
                    // composite parent + child interfaces နှစ်မျိုးလုံး လာနိုင် — instance path အတိအကျ
                    var m = System.Text.RegularExpressions.Regex.Match(
                        id, @"VID_([0-9A-Fa-f]{4})&PID_([0-9A-Fa-f]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    hits.Add(new UsbHit
                    {
                        InstanceId = id,
                        Name = (Convert.ToString(mo["Name"]) ?? "").Trim(),
                        Service = (Convert.ToString(mo["Service"]) ?? "").Trim(),
                        Vid = m.Groups[1].Value.ToUpperInvariant(),
                        Pid = m.Groups[2].Value.ToUpperInvariant()
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = (ex.InnerException ?? ex).Message;
                /* WMI မရရင် ဗလာပြန် — caller က မူလ logic နဲ့ ဆက် */
            }
            return hits;
        }
    }
}

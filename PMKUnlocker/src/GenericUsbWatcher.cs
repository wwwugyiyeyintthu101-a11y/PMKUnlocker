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

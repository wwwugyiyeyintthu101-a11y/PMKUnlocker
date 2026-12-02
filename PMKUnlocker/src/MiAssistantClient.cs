using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using LibUsbDotNet;
using LibUsbDotNet.Info;
using LibUsbDotNet.Main;
using LibUsbDotNet.WinUsb;

namespace PMKUnlocker
{
// Xiaomi MiAssistant (Sideload / Mi Assistant mode) — ADB transport ကို bulk USB နဲ့ တိုက်ရိုက်ပြောတယ်။
// interface class 0xFF / subclass 0x42 / protocol 0x01 ရှိတဲ့ interface ကို ရွေး၊ CNXN("host::") ပွဲပြီး
// "sideload::" ပြန်လာမှ command တွေ ပို့တယ် (OPEN service → OKAY/WRTE → CLSE)။
// Service တွေ: getdevice: getversion: getsn: getcodebase: getbranch: getlanguage: getregion: getromzone:
//              format-data: reboot:
public static class MiAssistantClient
{
    private const uint CmdCnxn = 0x4E584E43;
    private const uint CmdOpen = 0x4E45504F;
    private const uint CmdOkay = 0x59414B4F;
    private const uint CmdWrte = 0x45545257;
    private const uint CmdClse = 0x45534C43;
    private const uint AdbVersion = 0x01000001;
    private const int MaxData = 1024 * 1024;
    private const int PacketHeader = 24;

    private const byte SideloadClass = 0xFF;
    private const byte SideloadSubClass = 0x42;
    private const byte SideloadProtocol = 0x01;

    private sealed class Session : IDisposable
    {
        public UsbDevice? Device;
        public UsbEndpointWriter? Writer;
        public UsbEndpointReader? Reader;
        public int ClaimedInterface = -1;

        public void Dispose()
        {
            try { if (Device is IUsbDevice w && ClaimedInterface >= 0) w.ReleaseInterface(ClaimedInterface); } catch { }
            try { Writer?.Dispose(); } catch { }
            try { Reader?.Dispose(); } catch { }
            try { Device?.Close(); } catch { }
        }
    }

    private sealed class Packet
    {
        public uint Cmd;
        public uint Arg0;
        public uint Arg1;
        public uint Len;
        public byte[] Payload = Array.Empty<byte>();
    }

    // ---- device discovery ----

    public static bool IsSideloadInterface(UsbInterfaceInfo iface)
    {
        var d = iface.Descriptor;
        if ((byte)d.Class != SideloadClass || (byte)d.SubClass != SideloadSubClass) return false;
        // အများအားဖြင့် protocol 0x01 (ADB) ပါ။ တချို့ ROM က 0x00 နဲ့ ထုတ်လို့ နှစ်မျိုးလုံး လက်ခံတယ်။
        return (byte)d.Protocol == SideloadProtocol || (byte)d.Protocol == 0x00;
    }

    // ---- diagnostics ----
    // libusb/WinUSB driver နဲ့ မချိတ်ထားရင် AllDevices မှာ မပေါ်ဘူး။ Windows PnP ကနေ Xiaomi/Android
    // device တွေကို ရှာပြီး log မှာ ပြ — ဖုန်းကို USB က မြင်နေရဲ့လား ဆိုတာ ချက်ချင်း သိနိုင်ဖို့။
    public static List<string> UsbCandidates()
    {
        var found = new List<string>();
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT DeviceID, Name, Service FROM Win32_PnPEntity WHERE DeviceID LIKE 'USB%'");
            using var rows = searcher.Get();
            foreach (System.Management.ManagementBaseObject mo in rows)
            {
                string id = Convert.ToString(mo["DeviceID"]) ?? "";
                string name = Convert.ToString(mo["Name"]) ?? "";
                bool xiaomi = id.IndexOf("VID_2717", StringComparison.OrdinalIgnoreCase) >= 0;
                bool google = id.IndexOf("VID_18D1", StringComparison.OrdinalIgnoreCase) >= 0;
                bool named = name.IndexOf("Mi Assistant", StringComparison.OrdinalIgnoreCase) >= 0
                          || name.IndexOf("Android", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!xiaomi && !google && !named) continue;
                string service = Convert.ToString(mo["Service"]) ?? "";
                found.Add(id + "  [" + name + (service.Length > 0 ? ", svc=" + service : "") + "]");
                if (found.Count >= 8) break;
            }
        }
        catch { /* WMI မရရင် diagnostic မပြ — အလုပ်ကို မထိခိုက်စေရ */ }
        return found;
    }

    // WinUSB (Zadig / Google ADB / MiAssistant driver) နဲ့ bind ထားတဲ့ device ရဲ့ symbolic path
    private static string? _winUsbPath;

    public static string? FindSideloadDevice(out int vid, out int pid)
    {
        vid = 0; pid = 0; _winUsbPath = null;
        // 1) libusb0 / libusbK — interface descriptor ကို တိုက်ရိုက် စစ်တယ်
        try
        {
            foreach (UsbRegistry reg in UsbDevice.AllDevices)
            {
                UsbDevice? probe = reg.Device;
                if (probe == null) continue;
                bool hit;
                try { hit = probe.Configs.Any(c => c.InterfaceInfoList.Any(IsSideloadInterface)); }
                catch { hit = false; }
                try { probe.Close(); } catch { }
                if (!hit) continue;
                vid = reg.Vid; pid = reg.Pid;
                string nm = reg.Name ?? "";
                return $"{reg.Vid:X4}:{reg.Pid:X4}" + (string.IsNullOrWhiteSpace(nm) ? " Mi Assistant" : " " + nm);
            }
        }
        catch { /* driver/libusb missing */ }

        // 2) WinUSB — Xiaomi/Android ရဲ့ ADB interface တွေ အားလုံးနီးပါး ဒီမှာ bind ဖြစ်နေတယ်။
        //    (AllDevices မှာ မပေါ်လို့ Mi Assistant device ကို လွတ်သွားတာ ဒီအဆင့်က ဖမ်းတယ်)
        try
        {
            WinUsbRegistry? best = null;
            foreach (WinUsbRegistry reg in UsbDevice.AllWinUsbDevices)
            {
                string nm = reg.Name ?? "";
                bool xiaomi = reg.Vid == 0x2717;
                bool google = reg.Vid == 0x18D1;
                bool named = nm.IndexOf("Mi Assistant", StringComparison.OrdinalIgnoreCase) >= 0
                          || nm.IndexOf("ADB", StringComparison.OrdinalIgnoreCase) >= 0
                          || nm.IndexOf("Android", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!xiaomi && !google && !named) continue;
                if (best == null) best = reg;
                if (nm.IndexOf("Mi Assistant", StringComparison.OrdinalIgnoreCase) >= 0) { best = reg; break; }
            }
            if (best != null)
            {
                vid = best.Vid; pid = best.Pid; _winUsbPath = best.DevicePath;
                string nm = best.Name ?? "";
                return $"{vid:X4}:{pid:X4}" + (string.IsNullOrWhiteSpace(nm) ? " WinUSB" : " " + nm);
            }
        }
        catch { /* WinUSB enumeration မရရင် ကျော် */ }

        return null;
    }

    public static bool IsPresent() => FindSideloadDevice(out _, out _) != null;

    // ---- low level USB ----

    // WinUSB နဲ့ bind ထားတဲ့ interface ကို ဖွင့်တယ် — reg.Device က handle ကို တိုက်ရိုက် ပေးတယ်။
    // libusb0 ကို အရင်စမ်းရင် WinUSB handle ကို ကိုင်ထားပြီး နောက်ဖွင့်တာ မရတာမို့ WinUSB ကို အရင်လုပ်တယ်။
    private static UsbDevice? TryOpen(int vid, int pid, Action<string>? log = null)
    {
        try
        {
            foreach (WinUsbRegistry reg in UsbDevice.AllWinUsbDevices)
            {
                if (reg.Vid != vid || reg.Pid != pid) continue;
                var d = reg.Device;
                if (d != null) return d;
            }
        }
        catch (Exception ex) { log?.Invoke("  · winusb registry: " + ex.Message); }

        try
        {
            if (!string.IsNullOrWhiteSpace(_winUsbPath) && WinUsbDevice.Open(_winUsbPath, out WinUsbDevice wdev) && wdev != null)
                return wdev;
        }
        catch (Exception ex) { log?.Invoke("  · winusb path: " + ex.Message); }

        try
        {
            var d = UsbDevice.OpenUsbDevice(new UsbDeviceFinder(vid, pid));
            if (d != null) return d;
        }
        catch (Exception ex) { log?.Invoke("  · libusb open: " + ex.Message); }

        return null;
    }

    private static void StopAdbServer()
    {
        try
        {
            string adb = System.IO.Path.Combine(AppContext.BaseDirectory, "adb.exe");
            if (!System.IO.File.Exists(adb)) return;
            var psi = new System.Diagnostics.ProcessStartInfo(adb, "kill-server")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc != null) proc.WaitForExit(2500);
        }
        catch { /* adb မရှိရင် ကျော် */ }
    }

    private static Session Open(Action<string>? log)
    {
        string? found = FindSideloadDevice(out int vid, out int pid);
        if (found == null) throw new InvalidOperationException("Mi Assistant (sideload) USB device မတွေ့ပါ။");
        log?.Invoke("[i] Device : " + found);

        UsbDevice? dev = TryOpen(vid, pid, log);
        if (dev == null)
        {
            // adb server က ADB interface ကို ကိုင်ထားရင် WinUSB open မရ — ခဏပိတ်ပြီး
            // ခဏစောင့်ကာ ထပ်စမ်းတယ် (app ကိုယ်တိုင် adb ကို ပြန်ဖွင့်မိတတ်လို့ နှစ်ကြိမ်ထက် ပိုစမ်း)
            log?.Invoke("[i] USB ကို adb server ကိုင်ထားနိုင် — ခဏပိတ်ပြီး ပြန်စမ်းမယ်။");
            for (int attempt = 1; attempt <= 6 && dev == null; attempt++)
            {
                StopAdbServer();
                dev = TryOpen(vid, pid, log);          // ရပ်ပြီးချင်း အရင်စမ်း
                if (dev == null) System.Threading.Thread.Sleep(120);
            }
        }
        if (dev == null) throw new InvalidOperationException("USB open မရပါ — Mi Assistant tool / driver ကို ပိတ်ပြီး ပြန်စမ်းပါ။");
        var session = new Session { Device = dev };
        try
        {
            byte? inEp = null, outEp = null;
            int ifaceNum = -1;
            foreach (var cfg in dev.Configs)
            {
                foreach (var iface in cfg.InterfaceInfoList)
                {
                    if (!IsSideloadInterface(iface)) continue;
                    byte? iEp = null, oEp = null;
                    foreach (var ep in iface.EndpointInfoList)
                    {
                        byte addr = ep.Descriptor.EndpointID;
                        byte transfer = (byte)(ep.Descriptor.Attributes & 0x03);
                        if (transfer != 2) continue; // bulk only
                        if ((addr & 0x80) != 0) iEp = addr; else oEp = addr;
                    }
                    if (iEp.HasValue && oEp.HasValue)
                    {
                        inEp = iEp; outEp = oEp; ifaceNum = iface.Descriptor.InterfaceID;
                        break;
                    }
                }
                if (ifaceNum >= 0) break;
            }

            if (ifaceNum < 0)
            {
                // ခွဲခြားမရတဲ့ firmware တွေအတွက် — Mi Assistant ရဲ့ ထုံးစံ endpoint အတွဲ
                inEp = 0x81; outEp = 0x02; ifaceNum = 0;
            }

            if (dev is IUsbDevice whole)
            {
                try { whole.SetConfiguration(1); } catch { }
                if (whole.ClaimInterface(ifaceNum)) session.ClaimedInterface = ifaceNum;
                else if (ifaceNum != 0 && whole.ClaimInterface(0)) { session.ClaimedInterface = 0; ifaceNum = 0; }
                else
                {
                    // WinUSB လမ်းပေါ်မှာ claim မလိုတဲ့အခါ ရှိတယ် — endpoint နဲ့ ဆက်စမ်း
                    log?.Invoke("[!] ClaimInterface မရ — endpoint နဲ့ ဆက်စမ်းမယ်။");
                }
            }

            session.Writer = dev.OpenEndpointWriter((WriteEndpointID)(outEp!.Value & 0x7F), EndpointType.Bulk);
            session.Reader = dev.OpenEndpointReader((ReadEndpointID)inEp!.Value, 4096, EndpointType.Bulk);
            log?.Invoke($"[i] Endpoint : OUT 0x{outEp.Value:X2} / IN 0x{inEp.Value:X2} (if {ifaceNum})");
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private static void WriteAll(Session s, byte[] buf, int timeout = 5000)
    {
        int offset = 0;
        while (offset < buf.Length)
        {
            var slice = new byte[buf.Length - offset];
            Array.Copy(buf, offset, slice, 0, slice.Length);
            var err = s.Writer!.Write(slice, 0, slice.Length, timeout, out int sent);
            if (err != ErrorCode.None || sent <= 0) throw new InvalidOperationException("USB write မအောင်: " + err);
            offset += sent;
        }
    }

    private static byte[] ReadExact(Session s, int count, int timeout = 5000)
    {
        var buf = new byte[count];
        int offset = 0;
        while (offset < count)
        {
            var err = s.Reader!.Read(buf, offset, count - offset, timeout, out int got);
            if (err != ErrorCode.None || got <= 0) throw new InvalidOperationException("USB read မအောင်: " + err);
            offset += got;
        }
        return buf;
    }

    private static void Send(Session s, uint cmd, uint arg0, uint arg1, byte[]? data)
    {
        data ??= Array.Empty<byte>();
        var head = new byte[PacketHeader];
        BitConverter.GetBytes(cmd).CopyTo(head, 0);
        BitConverter.GetBytes(arg0).CopyTo(head, 4);
        BitConverter.GetBytes(arg1).CopyTo(head, 8);
        BitConverter.GetBytes((uint)data.Length).CopyTo(head, 12);
        BitConverter.GetBytes(0u).CopyTo(head, 16);
        BitConverter.GetBytes(cmd ^ 0xFFFFFFFF).CopyTo(head, 20);
        WriteAll(s, head);
        if (data.Length > 0) WriteAll(s, data);
    }

    private static Packet Read(Session s)
    {
        var head = ReadExact(s, PacketHeader);
        var pkt = new Packet
        {
            Cmd = BitConverter.ToUInt32(head, 0),
            Arg0 = BitConverter.ToUInt32(head, 4),
            Arg1 = BitConverter.ToUInt32(head, 8),
            Len = BitConverter.ToUInt32(head, 12)
        };
        if (pkt.Len > 0 && pkt.Len <= MaxData) pkt.Payload = ReadExact(s, (int)pkt.Len);
        return pkt;
    }

    private static bool LooksLikeSideload(Packet? pkt)
    {
        if (pkt == null || pkt.Cmd != CmdCnxn || pkt.Payload.Length < 10) return false;
        string text = Encoding.ASCII.GetString(pkt.Payload, 0, Math.Min(pkt.Payload.Length, 16));
        return text.StartsWith("sideload::", StringComparison.Ordinal);
    }

    // CNXN("host::") → အဆင့်ဆင့် ပြန်လာတဲ့ ပို့စာ စစ်ပြီး sideload:: ရမှ true
    private static string Connect(Session s, Action<string>? log)
    {
        Send(s, CmdCnxn, AdbVersion, MaxData, Encoding.ASCII.GetBytes("host::") .Concat(new byte[1]).ToArray());
        Packet? last = null;
        for (int i = 0; i < 10; i++)
        {
            last = Read(s);
            if (last.Cmd == CmdCnxn) break;
        }
        if (!LooksLikeSideload(last))
            throw new InvalidOperationException("ဖုန်းက 'sideload::' ပြန်မလာပါ — Mi Assistant mode မှာ မဟုတ်ဘူး ဖြစ်နိုင်တယ်။");
        string handshake = Encoding.ASCII.GetString(last!.Payload).Trim('\0', '\r', '\n');
        log?.Invoke("[i] Mi Assistant handshake OK");
        return handshake;
    }

    // OPEN service "cmd:" → OKAY ရလား စစ်ပြီး → WRTE payload → CLSE အထိ ဖတ်
    private static string RunService(Session s, string service, int timeout = 5000)
    {
        var payload = Encoding.ASCII.GetBytes(service + "\0");
        Send(s, CmdOpen, 1, 0, payload);

        Packet ack = Read(s);
        if (ack.Cmd == CmdClse)
            throw new InvalidOperationException("Service ငြင်းပယ်ခံရ: " + service.TrimEnd(':'));

        string result = "";
        if (ack.Cmd == CmdWrte)
        {
            result = Encoding.ASCII.GetString(ack.Payload);
        }
        else if (ack.Cmd == CmdOkay)
        {
            Packet data = Read(s);
            if (data.Cmd == CmdWrte) result = Encoding.ASCII.GetString(data.Payload);
        }

        // နောက်ဆုံး CLSE (or OKAY/CLSE အတွဲ) ကို ဖတ်ပြီး ပွတ်ဆင်း
        try
        {
            for (int i = 0; i < 2; i++)
            {
                Packet tail = Read(s);
                if (tail.Cmd == CmdClse) break;
            }
        }
        catch { /* device ကို ပြန်မပိတ်ရင် မစိုးရိမ်ရ */ }

        return result.TrimEnd('\r', '\n', '\0');
    }

    // ---- public API ----

    public sealed class MiInfo
    {
        public string Device = "";
        public string Model = "";
        public string Codename = "";
        public string Version = "";
        public string Serial = "";
        public string Codebase = "";
        public string Branch = "";
        public string Language = "";
        public string Region = "";
        public string RomZone = "";

        public IEnumerable<(string Label, string Value)> Rows()
        {
            yield return ("Device", Device);
            yield return ("Version", Version);
            yield return ("Serial Number", Serial);
            yield return ("Codebase", Codebase);
            yield return ("Branch", Branch);
            yield return ("Language", Language);
            yield return ("Region", Region);
            yield return ("ROM Zone", RomZone);
        }
    }

    // ဖုန်းအချက်အလက် အားလုံး ဖတ်
    public static MiInfo ReadInfo(Action<string>? log)
    {
        using var s = Open(log);
        string handshake = Connect(s, log);
        var info = new MiInfo
        {
            Device = RunService(s, "getdevice:"),
            Version = RunService(s, "getversion:"),
            Serial = RunService(s, "getsn:"),
            Codebase = RunService(s, "getcodebase:"),
            Branch = RunService(s, "getbranch:"),
            Language = RunService(s, "getlanguage:"),
            Region = RunService(s, "getregion:"),
            RomZone = RunService(s, "getromzone:")
        };
        // handshake ထဲက ro.product.* တွေကို Model / Codename အတွက် ခွဲထုတ်
        foreach (var part in handshake.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string key = part.Substring(0, eq).Trim();
            string val = part.Substring(eq + 1).Trim();
            if (key.EndsWith("ro.product.model", StringComparison.Ordinal)) info.Model = val;
            else if (key.EndsWith("ro.product.device", StringComparison.Ordinal)) info.Codename = val;
        }
        return info;
    }

    // service တစ်ခုတည်း ပို့ (format-data: / reboot:)
    private const string RebootName = "reboot";
    public static readonly string RebootService = RebootName + ":";
    public const string FormatDataService = "format-data:";

    public static string RunCommand(string service, Action<string>? log)
    {
        using var s = Open(log);
        Connect(s, log);
        string reply = RunService(s, service, 8000);
        log?.Invoke("[i] Reply : " + reply);
        return reply;
    }

    // Mi Assistant ဖုန်းကို ချိတ်ဆက် စစ်ဆေး (အချက်အလက် မဖတ်)
    public static string Probe(Action<string>? log)
    {
        using var s = Open(log);
        Connect(s, log);
        return "Mi Assistant (sideload) OK";
    }
}
}

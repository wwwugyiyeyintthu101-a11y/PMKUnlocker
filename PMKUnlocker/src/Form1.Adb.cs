#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using PMKUnlocker.Qualcomm;
using PMKUnlocker.Spreadtrum;

namespace PMKUnlocker
{
    public partial class Form1
    {
        // su probe — KSU/Magisk/Temp-root ပထမဆုံးခေါ်မှာ daemon start + permission prompt ကြောင့်
        // 15s ထက်ကြာနိုင်လို့ 20s + တစ်ကြိမ် retry (မဟုတ်ရင် false "su not available" ဖြစ်တယ်)
        private async Task<string> ProbeSuAsync(int timeoutMs = 20000, int retries = 1)
        {
            for (int i = 0; ; i++)
            {
                string id = (await ExecuteCommandQuickAsync("adb.exe", "shell su -c id", timeoutMs)).Trim();
                if (!string.IsNullOrWhiteSpace(id) || i >= retries) return id;
                await Task.Delay(700);
            }
        }

        // Root state ကို manager package + /proc/modules + su သုံးခုနဲ့ ဆုံးဖြတ်တယ် (su တစ်ခုတည်း မဟုတ်)။
        // KernelSU LKM / jailbreak mode မှာ su binary မရှိဘဲ root က app တစ်ခုချင်းစီကို ပေးတာမို့
        // `which su` က false negative ဖြစ်တယ် — garnet / Android 16 မှာ တိုင်းထားတယ်။
        private async Task<RootProbeState> ProbeRootStateAsync(int suTimeoutMs = 8000)
        {
            // adb shell ကိုယ်တိုင် root ဖြစ်နေလား အရင်စစ် — `which su` မရှိရင်တောင် ShellRoot ဖြစ်နိုင်တယ်
            string selfId = (await ExecuteCommandQuickAsync("adb.exe", "shell id")).Trim();
            string packagesOut = await ExecuteCommandQuickAsync("adb.exe", "shell pm list packages", 30000);
            string modulesOut = await ExecuteCommandQuickAsync("adb.exe", "shell cat /proc/modules", 20000);
            string suOut = (await ExecuteCommandQuickAsync("adb.exe", "shell which su")).Trim();
            if (string.IsNullOrWhiteSpace(suOut))
            {
                string tmpSu = (await ExecuteCommandQuickAsync("adb.exe", "shell ls /data/local/tmp/su")).Trim();
                if (tmpSu.Contains("/data/local/tmp/su")) suOut = "/data/local/tmp/su";
            }
            string suIdOut;
            if (selfId.Contains("uid=0"))
            {
                rootViaAdbRoot = true;
                suIdOut = selfId;
            }
            else
            {
                // su မရှိရင် ဘာမှ မ run ဘဲ ကိုယ်တိုင် id ကို ပေး (shell uid ကို မှန်ကန်စွာ ဖတ်ရ)
                suIdOut = string.IsNullOrWhiteSpace(suOut) ? selfId : (await ProbeSuAsync(suTimeoutMs, 0)).Trim();
            }
            return RootProbe.Evaluate(packagesOut, modulesOut, suOut, suIdOut);
        }

        /// <summary>Module live ပြီး exploit မရှိတော့တဲ့ အချိန်မှာ `adb root` ကို တစ်ခါ စမ်း။
        /// KernelSU ADB Root ဖွင့်ထားရင် adbd က root ဖြစ်လာပြီး `shell id` → uid=0။
        /// return: uid=0 ဖြစ်တဲ့ `id` output · မရရင် ""။</summary>
        private async Task<string> TryAdbRootAsync()
        {
            string selfId = (await ExecuteCommandQuickAsync("adb.exe", "shell id")).Trim();
            if (selfId.Contains("uid=0"))
            {
                rootViaAdbRoot = true;
                return selfId;
            }
            string rootOut = (await ExecuteCommandQuickAsync("adb.exe", "root", 20000)).Trim();
            await Task.Delay(1500);
            // production build က ငြင်းရင် ထပ်စောင့်မနေဘူး (KernelSU ADB Root ဖွင့်မှသာ ရနိုင်တယ်)
            bool refused = rootOut.IndexOf("cannot run as root", StringComparison.OrdinalIgnoreCase) >= 0;
            // adbd restart ဖြစ်ရင် device က ခဏပျောက်တယ် — တစ်စက္ကန့် × ၆ အထိ ပြန်စစ်
            for (int i = 0; i < (refused ? 0 : 6); i++)
            {
                string id = (await ExecuteCommandQuickAsync("adb.exe", "shell id", 8000)).Trim();
                if (id.Contains("uid=0"))
                {
                    rootViaAdbRoot = true;
                    return id;
                }
                if (i < 5) await Task.Delay(1000);
            }
            if (!string.IsNullOrWhiteSpace(rootOut))
            {
                string one = rootOut.Replace("\r", "").Replace("\n", " ").Trim();
                if (one.Length > 120) one = one.Substring(0, 120) + "…";
                Log("[i] adb root: " + one, Color.Gray);
            }
            return "";
        }


        /// `adb root` ကို လုံးဝ မခေါ်ရ — adbd restart ဖြစ်ရင် run နေတဲ့ exploit shell သေတယ်။
        /// (ProbeSuAsync ရဲ့ 7-command ladder က 240s exploit budget ကို စားသွားနိုင်တယ်)</summary>
        private async Task<string> ProbeSuQuickAsync(int timeoutMs = 5000)
        {
            string selfId = (await ExecuteCommandQuickAsync("adb.exe", "shell id", timeoutMs)).Trim();
            if (selfId.Contains("uid=0"))
            {
                rootViaAdbRoot = true;
                return selfId;
            }
            rootViaAdbRoot = false;
            string suId = (await ExecuteCommandQuickAsync("adb.exe", "shell su -c id", timeoutMs)).Trim();
            if (suId.Contains("uid=0")) rootHandlePrefix = "su -c";
            return suId;
        }

        // root လိုအပ်တဲ့ operation ငြင်းရင် "no root" လို့ မပြတော့ဘူး — module loaded ဆိုရင် အဲဒါကို ပြီး
        // ဘာလုပ်ရမလဲ (manager မှာ app တစ်ခုကို ခွင့်ပြု) ကို ပြတယ်။
        private async Task<string> RootMissingReasonAsync()
        {
            RootProbeState state = await ProbeRootStateAsync();
            if (state.Verdict == RootVerdict.ModuleLoaded)
                return state.Summary + " — adb shell is not authorized; grant the app root in the manager";
            return state.Summary;
        }

        /// <summary>adb က device မရှိ/offline ချိန်မှာ ပြန်တဲ့ error text — တကယ့် command output မဟုတ်။
        /// (module load ပြီးချိန် adbd restart ဖြစ်ရင် getprop / cat /proc/modules တွေ ဒီလို ပြန်တယ်)</summary>
        private static bool IsAdbNoiseAnswer(string text)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) return true;
            if (t.StartsWith("error:", StringComparison.OrdinalIgnoreCase)) return true;
            if (t.IndexOf("device offline", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.IndexOf("device not found", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.IndexOf("no devices/emulators found", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private async Task<string> ExecuteCommandQuickAsync(string fileName, string arguments, int timeoutMs = 15000)        {
            try { arguments = await BindDeviceArgumentsAsync(fileName, arguments); }
            catch (Exception ex)
            {
                if (flashWorkflowContext.Value) workflowFailed = true;
                if (rebootWaitActive) return "";
                // Temp Root flow: device ပျောက် → reconnect တစ်ကြိမ် စောင့်၊ မရရင် abort (silent)
                if (tempRootFlowActive && ex.Message.IndexOf("not connected", StringComparison.Ordinal) >= 0)
                {
                    if (!await TryRecoverTempRootDeviceAsync()) return "";
                    try { arguments = await BindDeviceArgumentsAsync(fileName, arguments); }
                    catch (Exception ex2)
                    {
                        tempRootAborted = true;
                        Log("[!] " + ex2.Message, Color.Orange);
                        return "";
                    }
                }
                else
                {
                    // idle ၆ စက္ကန့် poll အတွင်း device ခဏပျောက်တာ ("not connected") — poll ကိုယ်တိုင်
                    // နောက်တစ်ကြိမ် ပြန်စမ်းမှာမို့ အနီရောင် [!] မပြဘူး (log မရှုပ်စေ)၊
                    // ဒါပေမယ့် state ကို မပြောင်းရ (module ရှိနေရင် "gone" လို့ မှားမပြ)။
                    if (devicePollContext.Value &&
                        ex.Message.IndexOf("not connected", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "";
                    Log("[!] " + ex.Message, Color.Orange);
                    return "";
                }
            }
            // Normal ROM dump လို QuickAsync သုံးတဲ့ op တွေအတွက်လည်း auto-reboot detect လုပ်
            if (flashWorkflowContext.Value) workflowDidOp = true;
            string result = await ReviewSafety.RunQuickAsync(ResolveToolPath(fileName), arguments, timeoutMs);
            if (flashWorkflowContext.Value && string.IsNullOrWhiteSpace(result)) workflowFailed = true;
            return result;
        }

        // Temp Root flow မှာ payload/exploit run အတွင်း device ပျောက်ရင် တစ်ကြိမ်ပဲ
        // wait-for-device နဲ့ ပြန်စောင့် (kernel panic → reboot ပြန်တက်ချိန် ~60s)။
        // ဒုတိယကြိမ် မပြန်ရင် flow ကို abort — ဆက်ပြီး command spam မလုပ်တော့ဘူး။
        private async Task<bool> TryRecoverTempRootDeviceAsync()
        {
            if (tempRootAborted) return false;
            if (tempRootRecoveryDone)
            {
                tempRootAborted = true;
                Log("[!] Device did not reconnect — Temp Root stopped.", Color.OrangeRed);
                Log("[i] Check cable / USB port / phone power, then run again once the phone responds.", Color.Orange);
                return false;
            }
            tempRootRecoveryDone = true;
            rebootWaitActive = true;
            try
            {
                if (!tempRootReconnectLogged)
                {
                    tempRootReconnectLogged = true;
                    Log("[!] ADB device lost — waiting up to 180s to reconnect (possible reboot)...", Color.Orange);
                }
                await ReviewSafety.RunQuickAsync(ResolveToolPath("adb.exe"), "wait-for-device", 180000);
                string devOut = await ReviewSafety.RunQuickAsync(ResolveToolPath("adb.exe"), "devices", 15000);
                string[] serials = ShopServices.DeviceSerials(devOut, true);
                bool back = serials.Contains(selectedAdbSerial, StringComparer.Ordinal) ||
                            (selectedAdbSerial.Length == 0 && serials.Length > 0);
                if (!back)
                {
                    tempRootAborted = true;
                    Log("[!] Device did not come back after 180s — Temp Root stopped.", Color.OrangeRed);
                    Log("[i] Check cable / USB port / phone power, then run again once the phone responds.", Color.Orange);
                    return false;
                }
                for (int i = 0; i < 30; i++)
                {
                    string bc = (await ExecuteCommandQuickAsync("adb.exe", "shell getprop sys.boot_completed", 5000)).Trim();
                    if (bc.StartsWith("1")) break;
                    await Task.Delay(2000);
                }
                if (tempRootReconnectLogged)
                {
                    tempRootReconnectLogged = false;
                    Log("[i] Device reconnected - continuing.", Color.Cyan);
                }
                await ReportLastBootVerdictAsync("after reconnect");
                return true;
            }
            finally { rebootWaitActive = false; }
        }

        // Main flow (push / E2 verify) ကိုယ်တိုင် device ပြန်ချိတ်ပြီးမှ ဆက်အောင် gate။
        // exception-path recovery နဲ့ မတူဘဲ single-shot flag မသုံး — background recovery
        // ကြားနေရင်လည်း တူညီ wait နဲ့ စောင့်လို့ရတယ် (wait-for-device idempotent)။
        private async Task<bool> EnsureTempRootDeviceConnectedAsync(int waitSec = 180)
        {
            if (tempRootAborted) return false;
            string devOut = await ReviewSafety.RunQuickAsync(ResolveToolPath("adb.exe"), "devices", 15000);
            string[] serials = ShopServices.DeviceSerials(devOut, true);
            if ((selectedAdbSerial.Length > 0 && serials.Contains(selectedAdbSerial, StringComparer.Ordinal)) ||
                (selectedAdbSerial.Length == 0 && serials.Length > 0))
                return true;

            bool prevWait = rebootWaitActive;
            rebootWaitActive = true;
            try
            {
                if (!tempRootReconnectLogged)
                {
                    tempRootReconnectLogged = true;
                    Log("[!] Device not connected — waiting to reconnect (" + waitSec + "s)...", Color.Orange);
                }
                await ReviewSafety.RunQuickAsync(ResolveToolPath("adb.exe"), "wait-for-device", waitSec * 1000);
                string dev2 = await ReviewSafety.RunQuickAsync(ResolveToolPath("adb.exe"), "devices", 15000);
                string[] s2 = ShopServices.DeviceSerials(dev2, true);
                bool back = (selectedAdbSerial.Length > 0 && s2.Contains(selectedAdbSerial, StringComparer.Ordinal)) ||
                            (selectedAdbSerial.Length == 0 && s2.Length > 0);
                if (!back)
                {
                    tempRootAborted = true;
                    Log("[!] Device did not come back after " + waitSec + "s — Temp Root stopped.", Color.OrangeRed);
                    Log("[i] Check cable / USB port / phone power, then run again once the phone responds.", Color.Orange);
                    return false;
                }
                for (int i = 0; i < 30; i++)
                {
                    string bc = (await ExecuteCommandQuickAsync("adb.exe", "shell getprop sys.boot_completed", 5000)).Trim();
                    if (bc.StartsWith("1")) break;
                    await Task.Delay(2000);
                }
                if (tempRootReconnectLogged)
                {
                    tempRootReconnectLogged = false;
                    Log("[i] Device reconnected - continuing.", Color.Cyan);
                }
                await ReportLastBootVerdictAsync("before retry");
                return true;
            }
            finally { rebootWaitActive = prevWait; }
        }

        /// <summary>
        /// A7: after a reconnect, say what the last boot was - a kernel panic, a failed-but-alive
        /// run, or a boot that ended with root. Raw adb only: a lost device here must never start
        /// another recovery loop. One report per boot, keyed on boot_id.
        /// </summary>
        private async Task ReportLastBootVerdictAsync(string where)
        {
            try
            {
                string bootId = await PanicProbeAdbAsync("shell cat /proc/sys/kernel/random/boot_id", 6000);
                string key = bootId;
                if (key.Length == 0)
                {
                    string uptime = await PanicProbeAdbAsync("shell cat /proc/uptime", 6000);
                    string first = uptime.Split(' ')[0];
                    double up;
                    key = double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out up)
                        ? "up" + (int)(up / 120.0) : "";
                }
                if (key.Length > 0)
                {
                    if (key == lastBootVerdictKey) return;
                    lastBootVerdictKey = key;
                }

                string listing = await PanicProbeAdbAsync("shell ls /sys/fs/pstore", 8000);
                string console = await PanicProbeAdbAsync("shell cat /sys/fs/pstore/console-ramoops-0", 10000);
                if (console.Length == 0)
                    console = await PanicProbeAdbAsync("shell cat /sys/fs/pstore/console-ramoops", 10000);
                if (console.Length == 0)
                    console = await PanicProbeAdbAsync("shell cat /sys/fs/pstore/dmesg-ramoops-0", 10000);
                string reason = await PanicProbeAdbAsync("shell getprop ro.boot.bootreason", 6000);
                if (reason.Length == 0)
                    reason = await PanicProbeAdbAsync("shell getprop sys.boot.reason", 6000);
                string selfId = await PanicProbeAdbAsync("shell id", 6000);
                string modules = await PanicProbeAdbAsync("shell cat /proc/modules", 8000);
                bool hasRoot = selfId.IndexOf("uid=0", StringComparison.Ordinal) >= 0 ||
                               RootProbe.RootModules(modules).Count > 0;

                BootReport report = PanicProbe.Classify(listing, console, reason, hasRoot);
                lastBootVerdict = report.Verdict;
                if (bootId.Length > 0) currentBootId = bootId;
                RecordBootOutcome(report.Verdict, currentBootId);
                string prefix = "Boot check " + where + ": ";
                Color color = lastBootVerdict == BootVerdict.Rooted ? Color.Cyan
                            : lastBootVerdict == BootVerdict.Panic ? Color.OrangeRed
                            : lastBootVerdict == BootVerdict.FailedAlive ? Color.Orange
                            : Color.Gray;
                Log((lastBootVerdict == BootVerdict.Panic ? "[!] " : "[i] ") + prefix + report.Summary, color);
                if (report.PanicLine != null)
                    Log("[i] Panic evidence: " + report.PanicLine, Color.Orange);
                if (report.RecoveryNote != null)
                    Log("[i] " + report.RecoveryNote, Color.Gray);
            }
            catch { }
        }

        /// <summary>Raw adb for the boot check - no recovery, no log noise, "" when anything fails.</summary>
        private async Task<string> PanicProbeAdbAsync(string arguments, int timeoutMs)
        {
            try
            {
                string bound = await BindDeviceArgumentsAsync("adb.exe", arguments);
                return (await ReviewSafety.RunQuickAsync(ResolveToolPath("adb.exe"), bound, timeoutMs, true, true)).Trim();
            }
            catch { return ""; }
        }

        /// <summary>Per-boot ledger file - small JSON next to pmk_settings.txt.</summary>
        private string BootLedgerFile => ShopServices.DataPath("pmk_boot_ledger.json");

        private string LedgerSerial =>
            string.IsNullOrWhiteSpace(selectedAdbSerial) ? "default" : selectedAdbSerial.Trim();

        private void LoadBootLedgerOnce()
        {
            if (bootLedgerLoaded) return;
            bootLedgerLoaded = true;
            try
            {
                bootLedger = BootLedger.FromJson(File.Exists(BootLedgerFile) ? File.ReadAllText(BootLedgerFile) : null);
            }
            catch { bootLedger = new BootLedger(); }
        }

        private void SaveBootLedger()
        {
            try { File.WriteAllText(BootLedgerFile, bootLedger.ToJson()); }
            catch { }   // best-effort: a read-only data folder must never stop a run
        }

        /// <summary>Records the boot verdict against the entry that was running, then prunes older boots.</summary>
        private void RecordBootOutcome(BootVerdict verdict, string bootId)
        {
            if (string.IsNullOrWhiteSpace(bootId) || string.IsNullOrWhiteSpace(lastExploitAttemptId)) return;
            if (PanicProbe.Key(verdict).Length == 0) return;
            LoadBootLedgerOnce();
            bootLedger.Record(LedgerSerial, bootId, lastExploitAttemptId, verdict, DateTime.UtcNow);
            bootLedger.PruneOtherBoots(LedgerSerial, bootId);
            SaveBootLedger();
        }

        private async Task<string> EnsureBootIdAsync()
        {
            if (currentBootId.Length == 0)
                currentBootId = await PanicProbeAdbAsync("shell cat /proc/sys/kernel/random/boot_id", 6000);
            return currentBootId;
        }

        /// <summary>Why this entry must not run again on this boot, or null. Never blocks without a boot id.</summary>
        private async Task<string> BootLedgerBlockAsync(ExploitEntry ex)
        {
            if (ex == null || string.IsNullOrWhiteSpace(ex.Id)) return null;
            string bootId = await EnsureBootIdAsync();
            if (bootId.Length == 0) return null;
            LoadBootLedgerOnce();
            return bootLedger.BlockReason(LedgerSerial, bootId, ex.Id);
        }

        // --- ADB Handlers ---
        private async void BtnAdbInfo_Click(object sender, EventArgs e)
        {
            Log("📱 Reading Device Details...", Color.FromArgb(0, 230, 255));
            BeginAggregateProgress(4, "Reading device");
            string devices = await ExecuteCommandQuickAsync("adb.exe", "devices");

            if (devices.Contains("\tdevice"))
            {
                await LoadDevicePropsAsync();
                AggregateStep(1, "Reading properties");
                string brand = Prop(PropBrandKeys);
                string model = Prop(PropModelKeys);
                string marketName = Prop("ro.product.marketname", "ro.product.odm.marketname", "ro.product.vendor.marketname",
                                         "ro.miui.build.marketname", "ro.product.bootimage.marketname");
                string codename = Prop(PropDeviceKeys);
                string android = Prop("ro.build.version.release", "ro.product.build.version.release");
                string sdk = Prop("ro.build.version.sdk", "ro.product.build.version.sdk");
                string patch = Prop("ro.build.version.security_patch", "ro.product.build.version.security_patch");
                // vendor patch က kernel fix backport ကို ပိုထင်ဟပ်တယ် — gate က အစောဆုံး date ကို ယူ
                string patchVendor = Prop("ro.vendor.build.security_patch", "ro.odm.build.security_patch");
                string patchEffective = KernelExploit.EffectivePatchLevel(patch, patchVendor);
                string serial = await ExecuteCommandQuickAsync("adb.exe", "get-serialno");
                string cpuAbi = Prop("ro.product.cpu.abi");
                string soc = Prop(PropSocKeys);
                string board = Prop("ro.board.platform", "ro.hardware");
                string buildId = Prop("ro.build.id", "ro.product.build.id");
                string buildType = Prop("ro.build.type") + (string.IsNullOrWhiteSpace(Prop("ro.build.tags")) ? "" : " (" + Prop("ro.build.tags") + ")");
                string region = Prop("ro.miui.region", "ro.miui.build.region", "ro.csc.country_code", "ro.csc.sales_code");
                string locale = Prop("persist.sys.locale", "ro.product.locale");
                string slotSuffix = Prop("ro.boot.slot_suffix", "ro.product.ab_ota_partitions");
                string flashLocked = Prop("ro.boot.flash.locked");
                string vbState = Prop("ro.boot.verifiedbootstate");
                string selinux = Prop("ro.boot.selinux");
                // 72Flasher-style fields — chip identity, hardware build level, radio identity
                string chipId = Prop("ro.boot.cpuid");
                string hwc = Prop("ro.boot.hwc");
                string hwLevel = Prop("ro.boot.hwlevel");
                string hwVersion = Prop("ro.boot.hwversion");
                string imei1 = Prop("persist.radio.imei1", "persist.vendor.radio.imei1", "ro.ril.oem.imei1", "ro.vendor.oem.imei1", "persist.radio.imei");
                string imei2 = Prop("persist.radio.imei2", "persist.vendor.radio.imei2", "ro.ril.oem.imei2", "ro.vendor.oem.imei2");
                string meid = Prop("persist.radio.meid", "persist.vendor.radio.meid", "ro.ril.oem.meid", "ro.vendor.oem.meid");
                string timezone = Prop("persist.sys.timezone", "ro.product.locale.timezone");
                string cryptoState = Prop("ro.crypto.state");
                string socMfr = Prop("ro.soc.manufacturer");
                string osVersion = Prop("ro.mi.os.version.incremental", "ro.build.version.incremental", "ro.product.build.version.incremental");

                AggregateStep(2, "Reading display and storage");
                string displaySize = (await ExecuteCommandQuickAsync("adb.exe", "shell wm size")).Replace("Physical size:", "").Trim();
                string density = (await ExecuteCommandQuickAsync("adb.exe", "shell wm density")).Replace("Physical density:", "").Trim();
                string dfOut = await ExecuteCommandQuickAsync("adb.exe", "shell df -h /data");
                string memOut = await ExecuteCommandQuickAsync("adb.exe", "shell cat /proc/meminfo");
                // 72Flasher-style fields — storage chip, SoC machine name, FRP node, boot age
                string ufsOut = await ExecuteCommandQuickAsync("adb.exe", "shell cat /sys/block/sda/device/vendor /sys/block/sda/device/model /sys/block/sda/size");
                string socMachine = (await ExecuteCommandQuickAsync("adb.exe", "shell cat /sys/devices/soc0/machine")).Trim();
                string kernel = (await ExecuteCommandQuickAsync("adb.exe", "shell uname -r")).Trim();
                string frpOut = await ExecuteCommandQuickAsync("adb.exe", "shell ls -l /dev/block/by-name/frp");
                string uptimeOut = await ExecuteCommandQuickAsync("adb.exe", "shell cat /proc/uptime");
                AggregateStep(3, "Reading security state");
                RootProbeState rootState = await ProbeRootStateAsync();
                string enforce = (await ExecuteCommandQuickAsync("adb.exe", "shell getenforce")).Trim();

                // RAM (MemTotal kB → GB)
                string ram = "";
                Match mm = Regex.Match(memOut, @"MemTotal:\s*(\d+)\s*kB");
                if (mm.Success)
                {
                    double gb = double.Parse(mm.Groups[1].Value) / 1048576.0;
                    ram = gb.ToString("F1") + " GB";
                }

                // /data storage (df ရဲ့ ဒုတိယ လိုင်း: total used avail use%)
                string storage = "";
                foreach (string ln in dfOut.Split('\n'))
                {
                    Match dm = Regex.Match(ln, @"^(\S+)\s+(\S+)\s+(\S+)\s+(\S+)\s+(\d+)%");
                    if (dm.Success) { storage = dm.Groups[2].Value + " total, " + dm.Groups[4].Value + " free (" + dm.Groups[5].Value + "% used)"; break; }
                }

                var ufs = DeviceInfo.UfsParts(ufsOut);
                string frpTarget = DeviceInfo.FrpTarget(frpOut);
                string hardware = DeviceInfo.HardwareLine(hwc, hwLevel, hwVersion);

                Color okCol = Color.FromArgb(95, 255, 175);
                Color badCol = Color.OrangeRed;
                Color warnCol = Color.FromArgb(255, 180, 70);

                string selinuxText = string.IsNullOrWhiteSpace(enforce) ? (string.IsNullOrWhiteSpace(selinux) ? "?" : selinux) : enforce;
                string rootText = rootState.Summary;
                // 72Flasher လိုပဲ တစ်ကြောင်းတည်း "locked/unlocked" — verity/oem detail က TempRoot panel မှာ ပါပြီးသား။
                bool bootBad = flashLocked == "0" || vbState == "orange" || vbState == "red";

                // 72Flasher ပုံစံ — "Key:value" ရိုးရိုး၊ 72Flasher ရဲ့ ကွက်အစဉ်အတိုင်း။
                // SNO/DOSTVER လို သူ့ကိုယ်ပိုင် label တွေကို မတုပ်ဘူး — ဖုန်းထဲက data ပဲ ပြ။
                // value တွေကို group အလိုက် အရောင်ခွဲ — identity အစိမ်း၊ hardware အဝါ၊ OS အပြာ၊
                // radio မြင်၊ storage သား၊ security က စစ်ဆေးမှုအလိုက် (ok/bad/warn)။
                Color cName = Color.FromArgb(95, 255, 175);      // identity — mint
                Color cHw = Color.FromArgb(255, 205, 90);        // hardware — amber
                Color cOs = Color.FromArgb(85, 205, 255);        // OS / kernel — sky
                Color cId = Color.FromArgb(215, 155, 255);       // IMEI / serial — orchid
                Color cStore = Color.FromArgb(255, 170, 120);    // storage / display — peach
                Log("", Color.FromArgb(0, 110, 170));   // header နဲ့ အောက်စာကြောင်းတွေ ခြားရန်
                Log("Device Check", Color.FromArgb(0, 230, 255));
                LogKV("Brand", brand, cName);
                LogKV("Model", model, cName);
                if (!string.IsNullOrWhiteSpace(marketName)) LogKV("Marketname", marketName, cName);
                LogKV("Product", codename, cName);
                LogKV("Board name", board, cName);
                if (hardware.Length > 0) LogKV("Hardware", hardware.Replace(" / ", "/"), cHw);
                LogKV("OS version", string.IsNullOrWhiteSpace(osVersion) ? "-" : osVersion, cOs);
                LogKV("Region", string.IsNullOrWhiteSpace(region) ? "-" : region, cName);
                LogKV("Locale", string.IsNullOrWhiteSpace(locale) ? "-" : locale, cName);
                if (socMfr.Length > 0) LogKV("Soc manufacturer", socMfr, cHw);
                LogKV("Soc model", soc, cHw);
                if (socMachine.Length > 0) LogKV("Android platform", socMachine, cHw);
                if (chipId.Length > 0) LogKV("CPUID", chipId, cHw);
                LogKV("Android Cpu", cpuAbi, cHw);
                LogKV("Version", android, cOs);
                LogKV("SdkVersion", sdk, cOs);
                if (kernel.Length > 0) LogKV("Kernel", kernel, cOs);
                LogKV("Serialno", serial, cId);
                if (imei1.Length > 0) LogKV("IMEI 1", imei1, cId);
                if (imei2.Length > 0) LogKV("IMEI 2", imei2, cId);
                if (meid.Length > 0) LogKV("MEID", meid, cId);
                LogKV("RAM", string.IsNullOrWhiteSpace(ram) ? "-" : ram, cStore);
                LogKV("Storage /data", string.IsNullOrWhiteSpace(storage) ? "-" : storage, cStore);
                if (ufs.HasBrand) LogKV("UFS Brand", ufs.Brand, cStore);
                if (ufs.Model.Length > 0) LogKV("UFS SN", ufs.Model, cStore);
                if (ufs.SizeText.Length > 0) LogKV("UFS Size", ufs.SizeText, cStore);
                LogKV("Screen", displaySize, cStore);
                LogKV("Density", string.IsNullOrWhiteSpace(density) ? "-" : density + "dpi", cStore);
                LogKV("Security patch", string.IsNullOrWhiteSpace(patchEffective) ? "-" : patchEffective, cOs);
                LogKV("Software version", buildId, cOs);
                LogKV("Build type", buildType, cOs);
                if (timezone.Length > 0) LogKV("Time Zone", timezone, cName);
                LogKV("Selinux State", selinuxText,
                    selinuxText == "?" ? null : (selinuxText.Contains("Permissive") ? badCol : okCol));
                LogKV("Root Access", rootText, rootState.Verdict == RootVerdict.ShellRoot ? okCol : warnCol);
                if (rootState.Hint != null) LogKV("Root note", rootState.Hint, warnCol);
                if (frpTarget.Length > 0) LogKV("FRP PST", "/dev/block/by-name/frp → " + frpTarget, cId);
                LogKV("Bootloader state",
                    flashLocked == "0" ? "unlocked" : (flashLocked == "1" ? "locked" : "-"),
                    bootBad ? badCol : okCol);
                if (cryptoState.Length > 0) LogKV("Crypto State", cryptoState,
                    cryptoState == "encrypted" ? okCol : warnCol);
                if (slotSuffix.Length > 0) LogKV("Activated slot", slotSuffix.Replace("_", ""), cName);
                string sinceBootRaw = DeviceInfo.UptimeSeconds(uptimeOut);
                if (sinceBootRaw.Length > 0) LogKV("Since boot", sinceBootRaw, cStore);
                Log("Device info read successfully.", Color.FromArgb(95, 255, 175));
                // MTK ဆို ဒီ SoC token ကနေ DA catalog ကို ကြိုတင် ချိတ် — BROM session မှာ CPU: မဖတ်ရတော့ဘူး
                NoteMediaTekChipFromAdb(soc, board);
                Log("");   // နောက်လာမယ့် output နဲ့ ခြားရန်
                EndAggregateProgress(true, "Completed");
            }
            else
            {
                Log("Device not found or unauthorized!", Color.Red);
                EndAggregateProgress(false, "Failed");
            }
        }

        private async void BtnAdbBatteryInfo_Click(object sender, EventArgs e)
        {
            await ExecuteCommandCleanAsync("adb.exe", "shell dumpsys battery", "Battery Info", false, true);
        }

        // Header battery badge — ADB ရှိရင် level % ကို poll နဲ့ ပြ
        private async Task RefreshBatteryHeaderAsync(bool connected)
        {
            if (lblBattery == null) return;
            if (!connected)
            {
                lblBattery.Text = "🔋 —";
                lblBattery.ForeColor = Color.FromArgb(180, 195, 215);
                return;
            }
            try
            {
                string dump = await ExecuteCommandQuickAsync("adb.exe", "shell dumpsys battery");
                Match m = Regex.Match(dump ?? "", @"level:\s*(\d+)");
                if (!m.Success)
                {
                    lblBattery.Text = "🔋 —";
                    lblBattery.ForeColor = Color.FromArgb(180, 195, 215);
                    return;
                }
                int level = int.Parse(m.Groups[1].Value);
                lblBattery.Text = "🔋 " + level + "%";
                if (level <= 15) lblBattery.ForeColor = Color.OrangeRed;
                else if (level <= 30) lblBattery.ForeColor = Color.Orange;
                else lblBattery.ForeColor = Color.LightGreen;
            }
            catch
            {
                lblBattery.Text = "🔋 —";
            }
        }

        // Pattern / PIN / password ဖျက် — root ရှိရင် locksettings + gatekeeper files ဖျက်။
        // root မရှိရင် dismiss-keyguard / locksettings စမ်းပြီး မရရင် Factory Reset / MTK Userlock လမ်း ညွှန်။
        private async void BtnAdbRemoveLock_Click(object sender, EventArgs e)
        {
            string dv = await ExecuteCommandQuickAsync("adb.exe", "devices");
            if (string.IsNullOrWhiteSpace(dv) || !dv.Contains("\tdevice"))
            {
                ConfirmDialog.Show("ADB device not found." + Environment.NewLine + Environment.NewLine
                                + "- USB debugging ဖွင့်ပြီး cable ချိတ်ပါ" + Environment.NewLine
                                + "- RSA prompt ကို Allow ပါ",
                    "Remove Pattern/PIN", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (ConfirmDialog.Show(
                    "Remove screen lock (pattern / PIN / password)?" + Environment.NewLine + Environment.NewLine +
                    "• ROOT ရှိရင် — locksettings + gatekeeper files ဖျက် (data မပျက်)" + Environment.NewLine +
                    "• ROOT မရှိရင် — best-effort ADB commands စမ်းမယ်" + Environment.NewLine +
                    "• မရရင် — Factory Reset (ADB) / MTK Userlock Reset သုံးပါ" + Environment.NewLine + Environment.NewLine +
                    "ဖုန်းပိုင်ရှင် ခွင့်ပြုချက် ရှိမှ လုပ်ပါ",
                    "Confirm Remove Lock", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("   REMOVE PATTERN / PIN / PASSWORD", Color.White);
            Log("========================================================", Color.FromArgb(0, 180, 255));

            string id = (await ProbeSuAsync()).Trim();
            bool hasRoot = id.Contains("uid=0");

            if (hasRoot)
            {
                Log("[*] Root detected — clearing lock settings files...", Color.Cyan);
                string[] rmCmds =
                {
                    "rm -f /data/system/locksettings.db /data/system/locksettings.db-wal /data/system/locksettings.db-shm",
                    "rm -f /data/system/users/0/locksettings.db /data/system/users/0/locksettings.db-wal /data/system/users/0/locksettings.db-shm",
                    "rm -f /data/system/gatekeeper.password.key /data/system/gatekeeper.pattern.key",
                    "rm -f /data/system/password.key /data/system/gesture.key /data/system/locksettings.dat",
                    "rm -rf /data/system/locksettings*"
                };
                int ok = 0;
                foreach (string c in rmCmds)
                {
                    if (await ExecuteCommandCleanAsync("adb.exe", "shell su -c \"" + c + "\"", "Remove lock file", false, true))
                        ok++;
                }
                await ExecuteCommandQuickAsync("adb.exe", "shell su -c \"setprop persist.sys.usb.config mtp,adb\"");
                Log("[OK] Root lock clear: " + ok + " step(s). Reboot the phone and check the screen lock.", Color.LightGreen);
                if (MessageBox.Show("Reboot now to apply?", "Reboot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    await ExecuteCommandCleanAsync("adb.exe", "reboot", "Reboot after lock clear");
                return;
            }

            Log("[i] No root — trying non-root lock commands (may fail on modern Android)...", Color.Orange);
            // Android 8-10 best-effort (usually needs root on newer builds)
            await ExecuteCommandQuickAsync("adb.exe", "shell locksettings clear --old \"\"");
            await ExecuteCommandQuickAsync("adb.exe", "shell wm dismiss-keyguard");
            await ExecuteCommandQuickAsync("adb.exe", "shell input keyevent 82");

            string check = await ExecuteCommandQuickAsync("adb.exe", "shell locksettings get-disabled");
            Log("[i] locksettings get-disabled: " + (string.IsNullOrWhiteSpace(check) ? "(empty)" : check.Trim()), Color.Gray);
            Log("[!] Non-root remove is not reliable on Android 11+.", Color.Orange);
            Log("[i] Fallback: use 🗑 Factory Reset (ADB) or MTK tab → 🔑 Userlock Reset (wipes data).", Color.Orange);
        }

        // ROOT partition list + RW remount — root ရှိရင် by-name list ပြ၊ ရွေးတဲ့ partition ကို mount -o remount,rw
        private async void BtnAdbPartitions_Click(object sender, EventArgs e)
        {
            BeginAggregateProgress(3, "Checking device");
            string dv = await ExecuteCommandQuickAsync("adb.exe", "devices");
            if (string.IsNullOrWhiteSpace(dv) || !dv.Contains("\tdevice"))
            {
                ConfirmDialog.Show("ADB device not found." + Environment.NewLine + Environment.NewLine
                                + "- USB debugging ဖွင့်ပြီး cable ချိတ်ပါ" + Environment.NewLine
                                + "- RSA prompt ကို Allow ပါ",
                    "Partitions (ROOT)", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                EndAggregateProgress(false, "Failed");
                return;
            }

            string id = (await ProbeSuAsync()).Trim();
            if (!id.Contains("uid=0"))
            {
                string why = await RootMissingReasonAsync();
                ConfirmDialog.Show("Root (su) မရပါ။" + Environment.NewLine + Environment.NewLine
                                + "အခြေအနေ : " + why + Environment.NewLine + Environment.NewLine
                                + "• Android Temp Root / Magisk / KernelSU ရအောင်လုပ်ပါ" + Environment.NewLine
                                + "• ဖုန်း screen က su prompt Allow မလုပ်ရသေးရင် လုပ်ပါ",
                    "Partitions (ROOT)", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Log("[!] Partitions: root not usable from adb shell — " + why, Color.OrangeRed);
                EndAggregateProgress(false, "Failed");
                return;
            }
            AggregateStep(1, "Reading partition list");

            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("   ROOT PARTITIONS (by-name)", Color.White);
            Log("========================================================", Color.FromArgb(0, 180, 255));

            // One push + one run — names/sizes/mounts/dm (was: N+ adb calls per dm-* → slow)
            // size ယူရာမှာ blockdev/basename/readlink ကို partition တိုင်းမှာ fork လုပ် → 18s+
            // ကြာခဲ့တယ်; ls -l + shell builtin read/sysfs နဲ့ ဖြစ်လို့ fork မလုပ်တော့ဘူး (<1s)
            string sizeSh =
                "echo '##NAMES'\n" +
                "ls -1 /dev/block/by-name 2>/dev/null\n" +
                "echo '##SIZES'\n" +
                "ls -l /dev/block/by-name 2>/dev/null | while read -r line; do\n" +
                "  case \"$line\" in *' -> '*) ;; *) continue ;; esac\n" +
                "  lhs=${line% -> *}\n" +
                "  name=${lhs##* }\n" +   // ls -l <dir> = path မပါ → နောက်ဆုံး token က partition name
                "  rhs=${line#* -> }\n" +
                "  tgt=${rhs##*/}\n" +
                "  sz=0\n" +
                "  if [ -r \"/sys/class/block/$tgt/size\" ]; then\n" +
                "    read sec < \"/sys/class/block/$tgt/size\"\n" +
                "    sz=$((sec * 512))\n" +
                "  fi\n" +
                "  if [ \"$sz\" -eq 0 ]; then\n" +
                "    b=$(blockdev --getsize64 \"/dev/block/by-name/$name\" 2>/dev/null)\n" +
                "    case \"$b\" in ''|*[!0-9]*) sz=0 ;; *) sz=$b ;; esac\n" +
                "  fi\n" +
                "  printf '%s|%s\\n' \"$name\" \"$sz\"\n" +
                "done\n" +
                "echo '##MOUNTS'\n" +
                "cat /proc/mounts\n" +
                "echo '##DM'\n" +
                "for b in /sys/block/dm-*; do\n" +
                "  [ -d \"$b\" ] || continue\n" +
                "  dm=${b##*/}\n" +
                "  nm=''\n" +
                "  [ -r \"$b/dm/name\" ] && read nm < \"$b/dm/name\"\n" +
                "  sec=0\n" +
                "  [ -r \"$b/size\" ] && read sec < \"$b/size\"\n" +
                "  sz=$((sec * 512))\n" +
                "  printf '%s|%s|%s\\n' \"$dm\" \"$nm\" \"$sz\"\n" +
                "done\n";
            string tmpSh = Path.Combine(Path.GetTempPath(), "pmk_sizes.sh");
            File.WriteAllText(tmpSh, sizeSh.Replace("\r\n", "\n"));
            await ExecuteCommandQuickAsync("adb.exe", "push \"" + tmpSh + "\" /data/local/tmp/pmk_sizes.sh");
            AggregateStep(2, "Reading partition sizes");
            // script = ~16s (blockdev 150+ partition) — default 15s timeout ထိ → blob ကွက်
            string blob = (await ExecuteCommandQuickAsync("adb.exe",
                "shell su -c \"sh /data/local/tmp/pmk_sizes.sh\"", 60000)).Trim();

            var namesList = new List<string>();
            var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var mountByDev = new Dictionary<string, (string Mp, bool Ro)>(StringComparer.OrdinalIgnoreCase);
            var mountByName = new Dictionary<string, (string Mp, bool Ro)>(StringComparer.OrdinalIgnoreCase);
            var mountEntries = new List<(string Dev, string Mp, bool Ro)>();
            var dmByName = new Dictionary<string, (string Dev, string Name, long Sz)>(StringComparer.OrdinalIgnoreCase);
            var dmByDevBn = new Dictionary<string, (string Name, long Sz)>(StringComparer.OrdinalIgnoreCase);

            string section = "";
            foreach (string rawLine in blob.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.TrimEnd('\r');
                if (line.StartsWith("##", StringComparison.Ordinal))
                {
                    section = line.TrimStart('#');
                    continue;
                }
                if (section == "NAMES")
                {
                    if (!string.IsNullOrWhiteSpace(line) && !line.StartsWith("total ", StringComparison.OrdinalIgnoreCase))
                        namesList.Add(line.Trim());
                }
                else if (section == "SIZES")
                {
                    int bar = line.LastIndexOf('|');
                    if (bar <= 0) continue;
                    string n = line.Substring(0, bar).Trim();
                    long.TryParse(line.Substring(bar + 1).Trim(), out long b);
                    if (!string.IsNullOrEmpty(n)) sizes[n] = b;
                }
                else if (section == "MOUNTS")
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4) continue;
                    string dev = parts[0];
                    string mp = parts[1];
                    string opts = parts[3];
                    bool ro = opts.Split(',').Any(o => o.Equals("ro", StringComparison.OrdinalIgnoreCase));
                    mountByDev[dev] = (mp, ro);
                    mountEntries.Add((dev, mp, ro));
                    string bn = Path.GetFileName(dev.TrimEnd('/'));
                    if (!string.IsNullOrEmpty(bn)) mountByName[bn] = (mp, ro);
                    if (mp != "/")
                    {
                        string mpn = Path.GetFileName(mp.TrimEnd('/'));
                        if (!string.IsNullOrEmpty(mpn) && !mountByName.ContainsKey(mpn))
                            mountByName[mpn] = (mp, ro);
                    }
                }
                else if (section == "DM")
                {
                    // dm-16|system-verity|bytes
                    string[] pp = line.Split('|');
                    if (pp.Length < 3) continue;
                    string dmBn = pp[0].Trim();
                    string dmName = pp[1].Trim();
                    long.TryParse(pp[2].Trim(), out long dmSz);
                    if (string.IsNullOrEmpty(dmName)) continue;
                    string key = dmName;
                    if (key.EndsWith("-verity", StringComparison.OrdinalIgnoreCase))
                        key = key.Substring(0, key.Length - "-verity".Length);
                    if (!string.IsNullOrEmpty(key))
                    {
                        dmByDevBn[dmBn] = (key, dmSz);
                        if (!dmByName.ContainsKey(key))
                            dmByName[key] = (dmBn, dmName, dmSz);
                        if (!mountByName.ContainsKey(key) && mountByDev.TryGetValue("/dev/block/" + dmBn, out var mOnDm))
                            mountByName[key] = mOnDm;
                        // mp basename already added; ensure key maps mount
                        foreach (var (dev, mp, ro) in mountEntries)
                        {
                            if (Path.GetFileName(dev.TrimEnd('/')).Equals(dmBn, StringComparison.OrdinalIgnoreCase))
                            {
                                mountByName[key] = (mp, ro);
                                break;
                            }
                        }
                    }
                }
            }

            string[] names = namesList.ToArray();
            if (names.Length == 0)
            {
                Log("[i] script blob bytes=" + blob.Length +
                    (blob.Length > 0 ? "  head=" + blob.Substring(0, Math.Min(140, blob.Length)).Replace("\n", " ") : "  (empty — timeout/exit≠0/adb error)"), Color.Gray);
                Log("[!] /dev/block/by-name not found — device may not expose by-name symlinks.", Color.Orange);
                ConfirmDialog.Show("/dev/block/by-name မရှိပါ (by-name symlink မပေးတဲ့ device)။",
                    "Partitions (ROOT)", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                EndAggregateProgress(false, "Failed");
                return;
            }
            var byNameSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            var extraMounts = new List<(string Name, string Dev, string Mp, bool Ro, long Sz)>();
            foreach (var (dev, mp, ro) in mountEntries)
            {
                if (mp == "/" || mp.StartsWith("/dev", StringComparison.Ordinal) ||
                    mp.StartsWith("/sys", StringComparison.Ordinal) || mp.StartsWith("/proc", StringComparison.Ordinal) ||
                    mp.StartsWith("/apex", StringComparison.Ordinal) || mp.StartsWith("/mnt/installer", StringComparison.Ordinal) ||
                    mp.StartsWith("/linkerconfig", StringComparison.Ordinal) ||
                    mp.StartsWith("/system_dlkm", StringComparison.Ordinal))
                    continue;
                string bn = Path.GetFileName(dev.TrimEnd('/'));
                string mName = "";
                long bytes = 0;
                if (dev.StartsWith("/dev/block/by-name/", StringComparison.Ordinal))
                {
                    mName = Path.GetFileName(dev);
                    if (byNameSet.Contains(mName)) continue;
                }
                else if (bn.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
                {
                    if (dmByDevBn.TryGetValue(bn, out var dmInfo)) mName = dmInfo.Name;
                    if (string.IsNullOrEmpty(mName)) mName = Path.GetFileName(mp.TrimEnd('/'));
                    if (byNameSet.Contains(mName)) continue;
                    bytes = dmByDevBn.TryGetValue(bn, out var dmSz2) ? dmSz2.Sz : 0;
                }
                else
                {
                    continue;
                }
                if (string.IsNullOrEmpty(mName)) continue;
                if (extraMounts.Any(x => x.Name.Equals(mName, StringComparison.OrdinalIgnoreCase))) continue;
                extraMounts.Add((mName, dev, mp, ro, bytes));
                if (bytes > 0 && !sizes.ContainsKey(mName)) sizes[mName] = bytes;
            }

            Log("[i] " + names.Length + " partition(s) in /dev/block/by-name", Color.Cyan);
            if (extraMounts.Count > 0)
                Log("[i] +" + extraMounts.Count + " mounted fs not in by-name (dm/super)", Color.Cyan);

            // Fill MAIN partition grid (not a dialog) — right-click → Mount RW via ctxPartitionMenu
            if (tabControl.SelectedTab != tabAdb) tabControl.SelectedTab = tabAdb;
            ClearPartitionData();
            foreach (string name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                long bytes = sizes.TryGetValue(name, out long b) ? b : 0;
                string devPath = "/dev/block/by-name/" + name;
                string mp = "";
                string mode = "—";
                if (mountByName.TryGetValue(name, out var mnt))
                {
                    mp = mnt.Mp;
                    mode = mnt.Ro ? "ro" : "rw";
                }
                else if (mountByDev.TryGetValue(devPath, out var mnt2))
                {
                    mp = mnt2.Mp;
                    mode = mnt2.Ro ? "ro" : "rw";
                }
                dgvPartitions.Rows.Add(false, name, FormatBytesLong(bytes), devPath, mp, mode);
            }
            foreach (var ex in extraMounts.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                long bytes = sizes.TryGetValue(ex.Name, out long b) ? b : ex.Sz;
                dgvPartitions.Rows.Add(false, ex.Name, FormatBytesLong(bytes), ex.Dev, ex.Mp, ex.Ro ? "ro" : "rw");
            }
            SyncPartitionPanel(false);   // ADB ROOT grid ပြည့်ပြီ — partition row အလိုအလျောက် ချိန်
            Log("[OK] " + dgvPartitions.RowCount + " partition(s) in grid — right-click → Mount RW", Color.LightGreen);
            Log("[i] Right-click mounted rows (system/vendor…) → 🔓 Mount RW", Color.Gray);
            EndAggregateProgress(true, "Completed");
        }

        // Factory Reset — ADB ကန် recovery wipe / MASTER_CLEAR ကြိုးစား။ မရရင် recovery ပို့ပြီး လက်နှိပ်ရန် ညွှန်။
        private async void BtnAdbFactoryReset_Click(object sender, EventArgs e)
        {
            string dv = await ExecuteCommandQuickAsync("adb.exe", "devices");
            if (string.IsNullOrWhiteSpace(dv) || !dv.Contains("\tdevice"))
            {
                ConfirmDialog.Show("ADB device not found." + Environment.NewLine + Environment.NewLine
                                + "- USB debugging ဖွင့်ပြီး cable ချိတ်ပါ" + Environment.NewLine
                                + "- RSA prompt ကို Allow ပါ",
                    "Factory Reset", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (ConfirmDialog.Show(
                    "Factory Reset via ADB?" + Environment.NewLine + Environment.NewLine +
                    "• ဖုန်းထဲက data / ဓာတ်ပုံ / အက်ပ် အားလုံး ဖျက်ခံရမယ်" + Environment.NewLine +
                    "• Pattern/PIN နဲ့ Google account (FRP) ပါ ပျက်သွားနိုင်တယ်" + Environment.NewLine +
                    "• ဖုန်းပိုင်ရှင် ခွင့်ပြုချက် ရှိမှ လုပ်ပါ" + Environment.NewLine + Environment.NewLine +
                    "ဆက်လုပ်မလား?",
                    "Confirm Factory Reset", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("   FACTORY RESET (ADB)", Color.White);
            Log("========================================================", Color.FromArgb(0, 180, 255));

            await RunAdbFactoryResetCoreAsync();
        }

        // ADB device ချိတ်ထားပြီးသားလို့ ယူဆပြီး wipe လုပ် — MTP Factory Reset ကနေလည်း ပြန်ခေါ်သည်
        private async Task RunAdbFactoryResetCoreAsync()
        {
            BeginAggregateProgress(3, "Wiping data");
            // 1) root → wipe data via recovery command / rm (စမ်း)
            string id = (await ProbeSuAsync()).Trim();
            if (id.Contains("uid=0"))
            {
                Log("[*] Root detected — attempting data wipe...", Color.Cyan);
                // Common root paths used by tech tools (not all devices expose these)
                await ExecuteCommandQuickAsync("adb.exe", "shell su -c \"recovery --wipe_data\"");
                await ExecuteCommandQuickAsync("adb.exe", "shell su -c \"am broadcast -a android.intent.action.MASTER_CLEAR\"");
            }
            AggregateStep(1, "Trying recovery wipe");
            SetProgress(AggregatePercent(50), "Wipe request sent");

            // 2) non-root — recovery --wipe_data / masterclear (device-dependent)
            Log("[*] Trying recovery --wipe_data ...", Color.Cyan);
            string wipe = await ExecuteCommandQuickAsync("adb.exe", "shell recovery --wipe_data");
            if (!string.IsNullOrWhiteSpace(wipe) &&
                (wipe.IndexOf("OK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 wipe.IndexOf("Success", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                Log("[OK] recovery --wipe_data accepted — phone should wipe and reboot.", Color.LightGreen);
                EndAggregateProgress(true, "Completed");
                return;
            }
            AggregateStep(2, "Broadcasting MASTER_CLEAR");

            Log("[*] Trying MASTER_CLEAR broadcast ...", Color.Cyan);
            await ExecuteCommandQuickAsync("adb.exe",
                "shell am broadcast -a android.intent.action.MASTER_CLEAR -f 0x01000000");

            // 3) fallback — reboot recovery + ညွှန်ကြားချက်
            Log("[i] Direct wipe not confirmed — rebooting to recovery for manual wipe...", Color.Orange);
            await ExecuteCommandCleanAsync("adb.exe", "reboot recovery", "Reboot Recovery (manual wipe)");
            ConfirmDialog.Show(
                "Phone ကို recovery mode ပို့ပြီးပါပြီ။" + Environment.NewLine + Environment.NewLine +
                "Recovery ထဲမှာ:" + Environment.NewLine +
                "  1. Wipe data / Factory reset ရွေးပါ" + Environment.NewLine +
                "  2. Cache partition wipe ရွေးပါ (optional)" + Environment.NewLine +
                "  3. Reboot system now" + Environment.NewLine + Environment.NewLine +
                "Menu မပေါ်ရင်: Vol+ / Vol- နဲ့ ရွေး၊ Power နဲ့ အတည်ပြုပါ။",
                "Factory Reset — Recovery", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Log("[i] Manual recovery steps shown in dialog.", Color.Cyan);
            EndAggregateProgress(true, "Manual recovery step");
        }

        private async void BtnAdbScreenshot_Click(object sender, EventArgs e)
        {
            Log("Capturing Screenshot...", Color.Cyan);
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string filePath = Path.Combine(desktopPath, "screenshot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");

            await ExecuteCommandQuickAsync("adb.exe", "shell screencap -p /sdcard/temp_screen.png");
            await ExecuteCommandQuickAsync("adb.exe", "pull /sdcard/temp_screen.png \"" + filePath + "\"");
            await ExecuteCommandQuickAsync("adb.exe", "shell rm /sdcard/temp_screen.png");

            if (File.Exists(filePath))
            {
                Log("[✔] Screenshot saved: " + filePath, Color.LightGreen);
                Process.Start(new ProcessStartInfo { FileName = filePath, UseShellExecute = true });
            }
        }

        private async void BtnAdbListApps_Click(object sender, EventArgs e)
        {
            await ExecuteCommandCleanAsync("adb.exe", "shell pm list packages -3", "List 3rd-Party Apps", false, true);
        }

        private async void BtnAdbInstallApk_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "Android App Package (*.apk)|*.apk" })
            {
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    await ExecuteCommandCleanAsync("adb.exe", "install -r \"" + ofd.FileName + "\"", "Install " + Path.GetFileName(ofd.FileName));
                }
            }
        }

        private async void BtnAdbRebootExecute_Click(object sender, EventArgs e)
        {
            switch (cmbAdbReboot.SelectedIndex)
            {
                case 0: Log("Rebooting System...", Color.Cyan); await ExecuteCommandQuickAsync("adb.exe", "reboot"); break;
                case 1: Log("Rebooting Recovery...", Color.Cyan); await ExecuteCommandQuickAsync("adb.exe", "reboot recovery"); break;
                case 2: Log("Rebooting Bootloader...", Color.Cyan); await ExecuteCommandQuickAsync("adb.exe", "reboot bootloader"); break;
                case 3: Log("Rebooting EDL...", Color.Cyan); await ExecuteCommandQuickAsync("adb.exe", "reboot edl"); break;
                case 4: Log("Rebooting Safe Mode...", Color.Cyan); await ExecuteCommandQuickAsync("adb.exe", "reboot safe_mode"); break;
                case 5: Log("Powering Off...", Color.Cyan); await ExecuteCommandQuickAsync("adb.exe", "shell reboot -p"); break;
            }
            Log("Done.", Color.LightGreen);
        }

    // --- Xiaomi MiAssistant (Sideload) — ADB tab ရဲ့ 6th button ---
    private async void BtnXiaomiSideloadInfo_Click(object sender, EventArgs e)
    {
        Log("========================================================", Color.FromArgb(0, 180, 255));
        Log(" XIAOMI SIDELOAD INFO (Mi Assistant)", Color.White);
        Log("========================================================", Color.FromArgb(0, 180, 255));
        Log("[i] mi getdevices / getcodebase / getregion / getsn … — Mi Assistant USB ကနေ တိုက်ရိုက်ဖတ်", Color.Gray);

        SetProgress(10, "Searching Mi Assistant device", "...");
        bool present = await Task.Run(() => MiAssistantClient.IsPresent());
        if (!present)
        {
            SetProgress(0, "No Mi Assistant device", "0 MB/s");
            Log("[!] Mi Assistant (sideload) USB device မတွေ့ပါ။", Color.OrangeRed);
            // libusb က မမြင်ရင် Windows PnP ကနေ Xiaomi/Android device တွေ ရှိမရှိ စစ်ပြ —
            // ဖုန်းကို မြင်နေရဲ့လား၊ driver bind ဖြစ်ထားလား ဆိုတာ အသုံးပြုသူ ချက်ချင်း သိနိုင်ဖို့။
            var cands = await Task.Run(() => MiAssistantClient.UsbCandidates());
            if (cands.Count == 0)
                Log("[i] USB မှာ Xiaomi / Android device လုံးဝ မမြင်ရပါ — ကြိုး၊ USB port လဲပြီး ပြန်စမ်းပါ။", Color.Gray);
            else
            {
                Log("[i] USB မှာ မြင်နေတဲ့ device (libusb မပေါ်တာ ဒီစာရင်းနဲ့ စစ်ပါ) —", Color.Gray);
                foreach (var c in cands) Log("     " + c, Color.Gray);
            }
            string usbList = cands.Count == 0
                ? Environment.NewLine + Environment.NewLine + "USB မှာ Xiaomi/Android device လုံးဝ မမြင်ရပါ။"
                : Environment.NewLine + Environment.NewLine + "USB မှာ မြင်နေတဲ့ device:" + Environment.NewLine +
                  string.Join(Environment.NewLine, cands) + Environment.NewLine + Environment.NewLine +
                  "'Android Composite ADB Interface' လို့ ပေါ်နေရင် ဖုန်းက Android normal mode ပါ —" + Environment.NewLine +
                  "Sideload mode ကို ပြောင်းပြီး ပြန်စမ်းပါ။";
            ConfirmDialog.Show(
                "Mi Assistant ဖုန်း မတွေ့ပါ" + Environment.NewLine + Environment.NewLine +
                "ဖုန်းကို Sideload mode ထဲ ထည့်ပါ :" + Environment.NewLine +
                "• ဖုန်း ပိတ်ပြီး Volume Up + Volume Down + Power ကို ဆက်ထိန်း" + Environment.NewLine +
                "• Mi Recovery မှာ 'Connect with MiAssistant' ကို ရွေး" + Environment.NewLine +
                "• USB ချိတ်ပြီး Mi Assistant စာမျက်နှာ ပေါ်မှာ ထားပါ" + Environment.NewLine + Environment.NewLine +
                "MiAssistantTool စတဲ့ တခြား tool ဖွင့်ထားရင် ပိတ်ပါ (USB တစ်ချိန်တည်း မရ)။" + Environment.NewLine +
                "MiAssistant driver မရှိရင် Device Manager မှာ အရင်တင်ပါ။" + usbList,
                "Xiaomi Sideload Info", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SetProgress(25, "Connecting Mi Assistant", "...");
        MiAssistantClient.MiInfo info = null;
        string error = "";
        await Task.Run(() =>
        {
            try { info = MiAssistantClient.ReadInfo(m => BeginInvoke(new Action(() => Log(m, Color.Gray)))); }
            catch (Exception ex) { error = ex.Message; }
        });

        SetProgress(80, "Mi Assistant info", "...");
        if (info == null)
        {
            SetProgress(0, "Mi Assistant read failed", "0 MB/s");
            Log("[X] ဖတ်မရပါ: " + error, Color.OrangeRed);
            ConfirmDialog.Show(
                "Mi Assistant နဲ့ ချိတ်ဆက်မရပါ" + Environment.NewLine + Environment.NewLine +
                "အကြောင်းရင်း : " + error + Environment.NewLine + Environment.NewLine +
                "• ဖုန်းက Mi Assistant (Sideload) mode မှာ ရှိရမယ် — Android normal boot မဖြစ်ရ" + Environment.NewLine +
                "• MiAssistantTool စတဲ့ တခြား tool ကို ပိတ်ပါ" + Environment.NewLine +
                "• ကေဘယ်လ်/USB ပေါက် ပြောင်းပြီး ပြန်ချိတ်ပါ",
                "Xiaomi Sideload Info", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        LogPair("Device", Show(info.Device), Color.Cyan, Color.White);
        LogPair("Version", Show(info.Version), Color.Cyan, Color.White);
        LogPair("Serial Number", Show(info.Serial), Color.Cyan, Color.White);
        LogPair("Codebase", Show(info.Codebase), Color.Cyan, Color.White);
        LogPair("Branch", Show(info.Branch), Color.Cyan, Color.White);
        LogPair("Language", Show(info.Language), Color.Cyan, Color.White);
        LogPair("Region", Show(info.Region), Color.Cyan, Color.LightGreen);
        LogPair("ROM Zone", Show(info.RomZone), Color.Cyan, Color.LightGreen);
        Log("[OK] Mi Assistant info ဖတ်ပြီး — Region / ROM Zone ကို ဖုန်းနဲ့ တိုက်စစ်နိုင်တယ်။", Color.LightGreen);
        SetProgress(100, "Mi Assistant info ready", "Done");

        // ဖုန်းကို Sideload mode ကနေ ထွက်ချင်လား မေး (reboot:)
        if (ConfirmDialog.Show(
            "Mi Assistant info ရပြီ။" + Environment.NewLine + Environment.NewLine +
            "ဖုန်းကို ပြန် boot (reboot) လုပ်မလား? — Sideload mode ကနေ ထွက်မယ်။",
            "Mi Reboot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            string rbErr = "";
            await Task.Run(() =>
            {
                try { MiAssistantClient.RunCommand(MiAssistantClient.RebootService, m => BeginInvoke(new Action(() => Log(m, Color.Gray)))); }
                catch (Exception ex) { rbErr = ex.Message; }
            });
            if (rbErr.Length == 0) Log("[OK] reboot ပို့ပြီး။", Color.LightGreen);
            else Log("[X] reboot မအောင်: " + rbErr, Color.OrangeRed);
        }

        static string Show(string v) => string.IsNullOrWhiteSpace(v) ? "—" : v;
    }

    // Mi Assistant ကနေ format-data: (userdata ဖျက်) — ခွင့်ပြုချက် မေး
    private async void BtnXiaomiSideloadFormat_Click(object sender, EventArgs e)
    {
        if (!MiAssistantClient.IsPresent())
        {
            ConfirmDialog.Show(
                "Mi Assistant (sideload) ဖုန်း မတွေ့ပါ။" + Environment.NewLine + Environment.NewLine +
                "Volume Up + Volume Down + Power → Mi Recovery → 'Connect with MiAssistant' ကို ရွေးပါ။",
                "Mi Format Data", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (ConfirmDialog.Show(
            "Mi Assistant → format-data" + Environment.NewLine + Environment.NewLine +
            "ဖုန်းရဲ့ userdata ကို ဖျက် (factory reset) လုပ်မယ် —" + Environment.NewLine +
            "• ဓာတ်ပုံ / application / အကောင့် အားလုံး ပျက်မယ်" + Environment.NewLine +
            "• FRP bypass မဟုတ် — setup wizard မှာ Google account ပြန်တောင်းနိုင်တယ်" + Environment.NewLine + Environment.NewLine +
            "ဖုန်းပိုင်ရှင် ခွင့်ပြုချက် ရှိမှ လုပ်ပါ။ ဆက်လုပ်မလား?",
            "Confirm Mi Format Data", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        Log(" FORMAT DATA (Mi Assistant)", Color.White);
        string error = "";
        await Task.Run(() =>
        {
            try { MiAssistantClient.RunCommand("format-data:", m => BeginInvoke(new Action(() => Log(m, Color.Gray)))); }
            catch (Exception ex) { error = ex.Message; }
        });

        if (error.Length == 0)
            Log("[OK] format-data ပို့ပြီး — ဖုန်း ပြန် boot လုပ်နေတယ်။", Color.LightGreen);
        else
        {
            Log("[X] format-data မအောင်: " + error, Color.OrangeRed);
            ConfirmDialog.Show("Format မရပါ : " + error, "Mi Format Data", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Mi Assistant ကနေ reboot: — Sideload mode ထွက်
    private async void BtnXiaomiSideloadReboot_Click(object sender, EventArgs e)
    {
        if (!MiAssistantClient.IsPresent())
        {
            ConfirmDialog.Show("Mi Assistant (sideload) ဖုန်း မတွေ့ပါ။", "Mi Reboot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Log("[*] Mi Assistant → reboot:", Color.Orange);
        string error = "";
        await Task.Run(() =>
        {
            try { MiAssistantClient.RunCommand(MiAssistantClient.RebootService, m => BeginInvoke(new Action(() => Log(m, Color.Gray)))); }
            catch (Exception ex) { error = ex.Message; }
        });
        if (error.Length == 0) Log("[OK] reboot ပို့ပြီး။", Color.LightGreen);
        else
        {
            Log("[X] reboot မအောင်: " + error, Color.OrangeRed);
            ConfirmDialog.Show("Reboot မရပါ : " + error, "Mi Reboot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
        // --- Fastboot Handlers ---

    }
}

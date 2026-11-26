using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace PMKUnlocker;

public partial class Form1
{
    /// <summary>
    /// Install-free fallback for Root 2. The bundled DFRoot APK's exploit class is started inside
    /// <c>app_process</c> against a small pinned runner dex, with the APK's dex files and arm64 payloads
    /// staged in /data/local/tmp. It is only reached after every install path was refused (MIUI/HyperOS
    /// "Install via USB" off) and the probe must answer before the exploit class is invoked, so a runner
    /// that cannot load the APK is a logged no-op instead of a half-run.
    /// </summary>
    private async Task<(bool Ok, double Sec)> TryAppProcessRunnerAsync(string exploitsRoot, ExploitEntry ex, string apkLocal)
    {
        var sw = Stopwatch.StartNew();
        const string remote = "/data/local/tmp/pmk_dfr";
        string runner;
        try
        {
            string? pinned = KernelExploit.RunnerDexFullPath(exploitsRoot, ex);
            if (string.IsNullOrEmpty(pinned)) return (false, -1);
            runner = pinned;
        }
        catch (Exception error)
        {
            Log("[!] app_process runner rejected: " + error.Message, Color.OrangeRed);
            return (false, -1);
        }

        string work = Path.Combine(Path.GetTempPath(), "pmk_dfr_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        bool keepStaging = false;
        try
        {
            Log("[*] Install အားလုံး ပိတ်ထားတယ် — app_process fallback နဲ့ install မလုပ်ဘဲ စမ်းမယ်။", Color.Cyan);

            // One dex entry per file: df.root.ExploitRunner lives in a secondary dex, and a bare APK
            // entry on CLASSPATH is not guaranteed to expose every classesN.dex to the loader.
            var staged = new List<string>();
            using (ZipArchive apk = ZipFile.OpenRead(apkLocal))
            {
                foreach (ZipArchiveEntry entry in apk.Entries)
                {
                    string name = entry.FullName;
                    if (name.IndexOf('/') >= 0 || !name.StartsWith("classes", StringComparison.Ordinal) ||
                        !name.EndsWith(".dex", StringComparison.Ordinal)) continue;
                    string dest = Path.Combine(work, name);
                    entry.ExtractToFile(dest, true);
                    staged.Add(dest);
                }
            }
            staged.Sort(StringComparer.OrdinalIgnoreCase);
            if (staged.Count == 0)
            {
                Log("[!] APK ထဲမှာ classes*.dex မတွေ့ပါ — app_process fallback မလုပ်တော့ပါ။", Color.OrangeRed);
                return (false, -1);
            }

            string libDir = Path.Combine(work, "lib");
            Directory.CreateDirectory(libDir);
            using (ZipArchive apk = ZipFile.OpenRead(apkLocal))
            {
                foreach (ZipArchiveEntry entry in apk.Entries)
                {
                    if (!entry.FullName.StartsWith("lib/arm64-v8a/", StringComparison.Ordinal) ||
                        !entry.FullName.EndsWith(".so", StringComparison.Ordinal)) continue;
                    entry.ExtractToFile(Path.Combine(libDir, Path.GetFileName(entry.FullName)), true);
                }
            }

            await AdbRunAsync("shell rm -rf " + remote, 15000);
            await AdbRunAsync("shell mkdir -p " + remote + "/files", 15000);
            if (!await PushToAsync(runner, remote + "/runner.dex", 120000)) return (false, -1);
            if (!await PushToAsync(apkLocal, remote + "/base.apk", 180000)) return (false, -1);
            foreach (string dex in staged)
                if (!await PushToAsync(dex, remote + "/" + Path.GetFileName(dex), 120000)) return (false, -1);

            // The exploit class copies its native payloads out of ApplicationInfo.nativeLibraryDir;
            // the wrapper reports the staging directory there, so the arm64 libs are pushed beside it.
            string[] libs = Directory.GetFiles(libDir, "*.so");
            foreach (string lib in libs)
            {
                string remoteLib = remote + "/" + Path.GetFileName(lib);
                if (!await PushToAsync(lib, remoteLib, 120000)) return (false, -1);
                await AdbRunAsync("shell chmod 755 " + remoteLib, 15000);
            }
            if (libs.Length == 0)
                Log("[i] APK ထဲမှာ arm64 lib မတွေ့ပါ — exploit class က ကိုယ်တိုင် ရှာပါလိမ့်မယ်။", Color.Gray);

            var classPath = new List<string> { remote + "/runner.dex" };
            foreach (string dex in staged) classPath.Add(remote + "/" + Path.GetFileName(dex));

            string probeCommand = BuildAppProcessCommand(classPath, ex, remote, true);
            string probe = await ExecuteCommandQuickAsync("adb.exe", "shell " + probeCommand, 120000);
            if (probe.IndexOf("PMK_DFRUNNER_OK", StringComparison.Ordinal) < 0)
            {
                Log("[i] app_process probe မအောင်မြင် — ဒီဖုန်းမှာ install-free လမ်း မရနိုင်ပါ။", Color.Orange);
                foreach (string line in InterestingRunnerLines(probe)) Log("    " + line, Color.Gray);
                return (false, -1);
            }
            Log("[OK] app_process probe: " + FirstRunnerLine(probe), Color.LightGreen);

            string run = await ExecuteCommandQuickAsync("adb.exe",
                "shell " + probeCommand.Replace(" --probe", ""),
                Math.Max(120, ex.TimeoutSec <= 0 ? 240 : ex.TimeoutSec) * 1000);
            foreach (string line in InterestingRunnerLines(run)) Log("    " + line, Color.Gray);
            if (run.IndexOf("PMK_DFRUNNER_FAIL", StringComparison.Ordinal) >= 0)
            {
                Log("[!] app_process run က exception နဲ့ ရပ်တယ် — Root 2 ကို install လမ်းနဲ့ ဆက်စမ်းပါ။", Color.OrangeRed);
                return (false, -1);
            }

            string su = (await ProbeSuQuickAsync()).Trim();
            if (su.IndexOf("uid=0", StringComparison.Ordinal) >= 0)
            {
                Log("[OK] Temp root OK (app_process) — " + su, Color.LightGreen);
                suPathCache.Clear();
                keepStaging = true;
                return (true, sw.Elapsed.TotalSeconds);
            }
            Log("[!] app_process run ပြီးပေမယ့် su မရပါ — " + (su.Length == 0 ? "no answer" : su), Color.OrangeRed);
            return (false, -1);
        }
        catch (Exception error)
        {
            Log("[!] app_process fallback မအောင်မြင်: " + error.Message, Color.OrangeRed);
            return (false, -1);
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
            if (!keepStaging)
            {
                try { await AdbRunAsync("shell rm -rf " + remote, 15000); } catch { }
            }
        }
    }

    private static string BuildAppProcessCommand(List<string> classPath, ExploitEntry ex, string remoteBase, bool probe)
    {
        string cls = string.IsNullOrWhiteSpace(ex.RunnerClass) ? "com.pmk.dfrunner.Main" : ex.RunnerClass;
        var sb = new StringBuilder();
        sb.Append("CLASSPATH=").Append(string.Join(":", classPath));
        sb.Append(" app_process /system/bin ").Append(cls);
        sb.Append(" --apk ").Append(remoteBase).Append("/base.apk");
        sb.Append(" --tmp ").Append(remoteBase);
        if (probe) sb.Append(" --probe");
        return sb.ToString();
    }

    private async Task<bool> PushToAsync(string local, string remotePath, int timeoutMs)
    {
        string output = await AdbRunAsync("push \"" + local + "\" \"" + remotePath + "\"", timeoutMs);
        if (output.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
            output.IndexOf("adb: error", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            Log("[!] Push failed: " + Path.GetFileName(local) + " → " + remotePath, Color.OrangeRed);
            foreach (string line in InterestingRunnerLines(output)) Log("    " + line, Color.OrangeRed);
            return false;
        }
        return true;
    }

    private static IEnumerable<string> InterestingRunnerLines(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) yield break;
        int shown = 0;
        foreach (string raw in output.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.IndexOf("PMK_DFRUNNER", StringComparison.Ordinal) < 0 &&
                line.IndexOf("Exception", StringComparison.Ordinal) < 0 &&
                line.IndexOf("Error", StringComparison.Ordinal) < 0 &&
                line.IndexOf("df.root", StringComparison.Ordinal) < 0 &&
                line.IndexOf("uid=0", StringComparison.Ordinal) < 0) continue;
            yield return line.Length > 240 ? line[..240] : line;
            if (++shown >= 12) yield break;
        }
    }

    private static string FirstRunnerLine(string output)
    {
        foreach (string raw in (output ?? "").Replace("\r", "").Split('\n'))
            if (raw.IndexOf("PMK_DFRUNNER_OK", StringComparison.Ordinal) >= 0) return raw.Trim();
        return "(probe)";
    }
}

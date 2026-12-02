using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace PMKUnlocker
{
    /// <summary>Result of one command run inside the userland root session.</summary>
    public sealed class PmkRootRun
    {
        public int ExitCode { get; init; }
        public string Output { get; init; } = "";
        public bool Ok => ExitCode == 0;
    }

    /// <summary>Pure helpers for the userland (session) root helper: quoting, remote
    /// command lines and output parsing. Kept free of I/O so the regression suite can
    /// cover it without a device.</summary>
    public static class PmkRootProtocol
    {
        public const string DeviceDir = "/data/local/tmp/pmkroot";
        public const string Daemon = DeviceDir + "/pmkrootd";
        public const string Client = DeviceDir + "/pmksu";
        public const string Library = DeviceDir + "/libpmkroot.so";
        public const string ExitMarker = "__PMK_EXIT__";

        /// <summary>Native payload pushed to the device, in push order.</summary>
        public static readonly string[] NativeFiles = { "libpmkroot.so", "pmkrootd", "pmksu" };

        /// <summary>POSIX single-quote a value so adb shell receives it verbatim.</summary>
        public static string Quote(string value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }
            if (value.Length == 0)
            {
                return "''";
            }
            if (value.IndexOfAny(new[] { ' ', '\t', '\'', '\"', '\\', '$', '`', '&', '|', ';', '<', '>', '(', ')', '*', '?', '[', ']', '#', '~', '{', '}', '!', '\n' }) < 0)
            {
                return value;
            }
            return "'" + value.Replace("'", "'\\''") + "'";
        }

        /// <summary>Remote command that runs one command through the session and appends
        /// the client's exit status after a marker line.</summary>
        public static string RunLine(string command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                throw new ArgumentException("command is empty", nameof(command));
            }
            return Client + " -c " + Quote(command) + "; echo " + ExitMarker + "$?";
        }

        /// <summary>Split the marker line off the session output; the marker is always last.</summary>
        public static PmkRootRun Parse(string raw)
        {
            string text = raw ?? "";
            int marker = text.LastIndexOf(ExitMarker, StringComparison.Ordinal);
            if (marker < 0)
            {
                return new PmkRootRun { ExitCode = -1, Output = text.TrimEnd() };
            }
            string tail = text.Substring(marker + ExitMarker.Length).Trim();
            int code = -1;
            if (tail.Length > 0 && int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                code = parsed;
            }
            string body = text.Substring(0, marker).TrimEnd('\r', '\n');
            return new PmkRootRun { ExitCode = code, Output = body };
        }

        /// <summary>True when 'pmksu --check' reported uid 0 and a permissive SELinux.</summary>
        public static bool LooksRooted(string checkOutput)
        {
            string text = checkOutput ?? "";
            bool root = text.IndexOf("uid=0", StringComparison.Ordinal) >= 0;
            bool permissive = text.IndexOf("Permissive", StringComparison.OrdinalIgnoreCase) >= 0;
            return root && permissive;
        }

        /// <summary>Local paths go to adb.exe, not to a POSIX shell: only spaces need quoting.</summary>
        private static string PushPath(string path) => path.IndexOf(' ') >= 0 ? "\"" + path + "\"" : path;

        /// <summary>adb arguments that push the built payload and make it executable.</summary>
        public static IReadOnlyList<string> InstallLines(string localNativeDir)
        {
            if (string.IsNullOrWhiteSpace(localNativeDir))
            {
                throw new ArgumentException("native directory is empty", nameof(localNativeDir));
            }
            string dir = localNativeDir.TrimEnd('\\', '/');
            var lines = new List<string> { "shell mkdir -p " + DeviceDir };
            foreach (string file in NativeFiles)
            {
                lines.Add("push " + PushPath(dir + "\\" + file) + " " + DeviceDir + "/" + file);
            }
            lines.Add("shell chmod 755 " + Daemon + " " + Client);
            return lines;
        }
    }

    /// <summary>Drives the userland root helper on one device through an adb runner.
    /// The helper grants no kernel privilege: it only makes processes it launches report
    /// root, which is enough for tools that refuse to run on a non-root shell.</summary>
    public sealed class PmkRootSession
    {
        private readonly Func<string, int, Task<string>> adbRun;

        public PmkRootSession(Func<string, int, Task<string>> adbRunner)
        {
            adbRun = adbRunner ?? throw new ArgumentNullException(nameof(adbRunner));
        }

        public bool Installed { get; private set; }
        public bool Running { get; private set; }

        /// <summary>Push the three native files and mark them executable.</summary>
        public async Task<(bool Ok, string Log)> InstallAsync(string localNativeDir)
        {
            var log = new List<string>();
            foreach (string line in PmkRootProtocol.InstallLines(localNativeDir))
            {
                string output = await adbRun(line, 60000);
                if (line.StartsWith("push ", StringComparison.Ordinal) &&
                    (output.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     output.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    log.Add("[!] adb " + line + " -> " + output.Trim());
                    Installed = false;
                    return (false, string.Join(Environment.NewLine, log));
                }
                log.Add("[ok] adb " + line);
            }
            Installed = true;
            return (true, string.Join(Environment.NewLine, log));
        }

        /// <summary>Start the daemon in the background and prove the session answers.</summary>
        public async Task<(bool Ok, string Log)> StartAsync()
        {
            var log = new List<string>();
            string start = "shell \"nohup " + PmkRootProtocol.Daemon +
                           " >/dev/null 2>&1 & sleep 1; " + PmkRootProtocol.Client + " --check\"";
            string output = await adbRun(start, 30000);
            log.Add(output.Trim());
            Running = PmkRootProtocol.LooksRooted(output);
            return (Running, string.Join(Environment.NewLine, log));
        }

        /// <summary>Run one command inside the session and return its exit status.</summary>
        public async Task<PmkRootRun> RunAsync(string command, int timeoutMs = 120000)
        {
            string output = await adbRun("shell " + PmkRootProtocol.RunLine(command), timeoutMs);
            return PmkRootProtocol.Parse(output);
        }

        /// <summary>Stop the daemon; the session leaves no persistence behind.</summary>
        public async Task<(bool Ok, string Log)> StopAsync()
        {
            string output = await adbRun("shell pkill -f pmkrootd", 15000);
            Running = false;
            return (true, output.Trim());
        }

        /// <summary>Remove the pushed payload from the device.</summary>
        public async Task<(bool Ok, string Log)> CleanupAsync()
        {
            string output = await adbRun("shell rm -rf " + PmkRootProtocol.DeviceDir, 20000);
            Installed = false;
            Running = false;
            return (true, output.Trim());
        }
    }
}
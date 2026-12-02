namespace PMKUnlocker;

/// <summary>
/// The decisions behind "install an APK on a phone that fights back", kept out of the adb call so they can be
/// asserted without a device.
/// <para>
/// The install turns two <c>settings</c> keys off because a MIUI/HyperOS build refuses a streaming
/// <c>adb install</c> while its verifier is on, and it must put the phone back exactly as it found it. The two
/// ways that restore goes wrong are silent: writing the literal string <c>null</c> over a key that was never set
/// (the matching <c>settings get</c> answer for "unset"), and echoing a value the device handed us straight into
/// a shell command. Both are decided here, where a test can see them.
/// </para>
/// </summary>
internal static class ApkInstallPolicy
{
    /// <summary>The keys the install turns off for its own duration. Verbatim <c>settings</c> names.</summary>
    internal static readonly string[] VerifierKeys = { "verifier_verify_adb_installs", "package_verifier_enable" };

    /// <summary>
    /// What <c>adb shell settings get global &lt;key&gt;</c> answered, as the value to put back. adb hands back
    /// the shell's whole output — a daemon banner, a CRLF, a trailing blank line — so the last non-empty line is
    /// the answer, and the shell's own "null" means the key was never set (empty string here).
    /// </summary>
    internal static string ParseSettingValue(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string[] lines = raw.Replace("\r", "").Split('\n');
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            string value = lines[i].Trim();
            if (value.Length == 0) continue;
            return value.Equals("null", StringComparison.OrdinalIgnoreCase) ? "" : value;
        }
        return "";
    }

    /// <summary>
    /// The command that puts the key back: the value it had, or a delete when it had none. A value that carries
    /// anything a shell would interpret is not written back either — deleting returns the key to the platform
    /// default instead of injecting what a ROM chose to print.
    /// </summary>
    internal static string RestoreCommand(string key, string previous)
    {
        if (string.IsNullOrEmpty(previous) || !IsRestorableValue(previous))
            return "shell settings delete global " + key;
        return "shell settings put global " + key + " " + previous;
    }

    /// <summary>
    /// Whether a value read from the phone may be echoed into a shell command. Real answers are short tokens
    /// ("0", "1", "en-US"); anything with whitespace, a quote, a separator or a redirect is not something this
    /// code wrote and is not something it will pass through.
    /// </summary>
    internal static bool IsRestorableValue(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64) return false;
        foreach (char c in value)
        {
            if (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-' || c == ':' || c == '/' || c == '@')
                continue;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Where the fallback copies the APK before <c>pm install</c>. The name is the local file name only: the push
    /// target is a shell word, so a path with spaces or quotes must never reach it whole, and every staged file is
    /// removed on the way out.
    /// </summary>
    internal static string RemoteStagingPath(string localPath) =>
        "/data/local/tmp/pmk_" + Path.GetFileName(localPath ?? "");

    /// <summary>The installer package MIUI/HyperOS is most likely to accept without "Install via USB".</summary>
    internal const string PlayInstaller = "com.android.vending";

    /// <summary>
    /// A ROM (MIUI/HyperOS, some carrier builds) that refuses an adb install usually says so in one of these
    /// words. Only a real refusal counts: "Success" also contains no such word, so a successful install can
    /// never be mistaken for a block and sent down another path.
    /// </summary>
    internal static bool IsBlockedByRom(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return false;
        string text = output.Replace("\r", "");
        return text.IndexOf("INSTALL_FAILED_USER_RESTRICTED", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("INSTALL_FAILED_VERIFICATION_FAILURE", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("INSTALL_FAILED_BLOCKED", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("Install via USB", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// The session id out of <c>pm install-create</c>. The answer differs by Android version
    /// ("Success: created install session [12345]" / "[Success: sessionId=12345]"), so both shapes are read and
    /// anything else is -1 — the caller then skips the session path instead of running a shell word it guessed.
    /// </summary>
    internal static long ParseSessionId(string output)
    {
        if (string.IsNullOrEmpty(output)) return -1;
        var match = System.Text.RegularExpressions.Regex.Match(output,
            @"(?:session(?:Id)?\s*[=:]\s*|\[\s*)(\d{1,12})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success) return -1;
        return long.TryParse(match.Groups[1].Value, out long id) && id > 0 ? id : -1;
    }

    /// <summary>pm install-write needs the staged file name as its own argument, never a path with spaces.</summary>
    internal static string SessionWriteName(string localPath) => Path.GetFileName(localPath ?? "");

    /// <summary>The flags every attempt shares: replace, allow downgrade, grant runtime permissions, current user,
    /// and a Play-Store attribution the ROM will not read as an unknown installer.</summary>
    internal static string InstallFlags(string localPath) =>
        "-r -d -g --user 0 -i " + PlayInstaller + " \"" + localPath + "\"";

    /// <summary>
    /// The ksud executable inside a KernelSU-family manager APK. GhostLock late-loads its module through ksud,
    /// which normally arrives as the manager's `lib/&lt;abi&gt;/libksud.so`; a ROM that refuses the APK install
    /// never places it, so this is the entry the caller extracts and stages by itself. Only an arm64 entry is
    /// accepted (GhostLock is arm64-only), and an entry that climbs out of the archive is refused rather than
    /// followed.
    /// </summary>
    internal static string? KsudEntryName(IEnumerable<string>? entryNames)
    {
        if (entryNames == null) return null;
        foreach (string? raw in entryNames)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string name = raw.Replace('\\', '/').TrimStart('/');
            if (name.Length == 0 || name.Contains("..", StringComparison.Ordinal)) continue;
            if (!name.EndsWith("/libksud.so", StringComparison.Ordinal)) continue;
            if (name.IndexOf("arm64", StringComparison.OrdinalIgnoreCase) < 0) continue;
            return name;
        }
        return null;
    }
}

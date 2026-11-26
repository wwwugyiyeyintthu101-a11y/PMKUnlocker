#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PMKUnlocker.Spreadtrum;

/// <summary>
/// FDL1/FDL2 cache. The vendor loaders are not ours to redistribute, so a shop supplies them once -
/// from a PAC it already has, or from a ResearchDownload/vendor folder on that PC - and the tool keeps
/// its own copy under spd\loaders\&lt;chip&gt;. Later FRP/flash clicks then need no PAC and no manual pick.
/// </summary>
public static class SpdLoaderStore
{
    public const string ImportedModel = "imported";
    public const string OriginFile = "origin.txt";

    /// <summary>spd\loaders under the install folder: one sub-folder per chipset.</summary>
    public static string Root(string appDir) => Path.Combine(appDir, "spd", "loaders");

    /// <summary>One folder in the cache as the manager lists it. A folder can exist without a complete pair
    /// (an interrupted copy, a hand-made folder), so <see cref="Complete"/> is shown instead of hiding it.</summary>
    public sealed class CachedFdl
    {
        public CachedFdl(string model, string folder, string fdl1, string fdl2, long bytes, DateTime updated, string origin)
        {
            Model = model;
            Folder = folder;
            Fdl1 = fdl1;
            Fdl2 = fdl2;
            Bytes = bytes;
            Updated = updated;
            Origin = origin;
        }

        public string Model { get; }
        public string Folder { get; }
        public string Fdl1 { get; }
        public string Fdl2 { get; }
        public long Bytes { get; }
        public DateTime Updated { get; }
        public string Origin { get; }
        public bool Complete => !string.IsNullOrEmpty(Fdl1) && !string.IsNullOrEmpty(Fdl2);
    }

    /// <summary>Every folder under the cache, sorted by chip name. Never throws: an unreadable install folder
    /// returns what could be read.</summary>
    public static List<CachedFdl> List(string appDir)
    {
        var rows = new List<CachedFdl>();
        string root = Root(appDir);
        if (!Directory.Exists(root)) return rows;
        string[] dirs;
        try { dirs = Directory.GetDirectories(root); }
        catch { return rows; }
        foreach (string dir in dirs.OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
        {
            FdlPair? pair = SpdLoaderPair.FromFolder(dir);
            long bytes = 0;
            DateTime updated = DateTime.MinValue;
            foreach (string file in new[] { pair == null ? "" : pair.Fdl1, pair == null ? "" : pair.Fdl2 })
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
                try
                {
                    var info = new FileInfo(file);
                    bytes += info.Length;
                    if (info.LastWriteTimeUtc > updated) updated = info.LastWriteTimeUtc;
                }
                catch { }
            }
            rows.Add(new CachedFdl(
                Path.GetFileName(dir),
                dir,
                pair == null ? "" : pair.Fdl1,
                pair == null ? "" : pair.Fdl2,
                bytes,
                updated == DateTime.MinValue ? DateTime.MinValue : updated.ToLocalTime(),
                ReadOrigin(dir)));
        }
        return rows;
    }

    private static string ReadOrigin(string dir)
    {
        try
        {
            string path = Path.Combine(dir, OriginFile);
            if (!File.Exists(path)) return "";
            string text = File.ReadAllText(path).Trim();
            return text.Length > 240 ? text.Substring(0, 240) : text;
        }
        catch { return ""; }
    }

    /// <summary>Deletes one cache folder. Anything outside the cache root is refused, so a wrong path from
    /// the grid can never touch a firmware folder.</summary>
    public static bool Delete(string appDir, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        string root = Path.GetFullPath(Root(appDir)).TrimEnd(Path.DirectorySeparatorChar);
        string target;
        try { target = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar); }
        catch { return false; }
        if (target.Length <= root.Length + 1) return false;
        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            Directory.Delete(target, true);
            return true;
        }
        catch { return false; }
    }

    /// <summary>One folder per chipset, so a later picker match by model name still works. Anything that
    /// is not a letter, digit, dash or underscore becomes an underscore; an empty model means "imported".
    public static string FolderName(string? model)
    {
        var sb = new StringBuilder();
        foreach (char c in (model ?? "").Trim())
        {
            if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            else if (char.IsWhiteSpace(c) || c == '.' || c == '/') sb.Append('_');
        }
        string name = sb.ToString().Trim('_', '-');
        return name.Length == 0 ? ImportedModel : name;
    }

    /// <summary>Copies both halves of one pair into the cache. A one-sided pair, a pair from two folders,
    /// a missing file or an unwritable app folder all return null instead of a half-written cache.</summary>
    public static string? TrySavePair(string appDir, string? model, string fdl1, string fdl2, string? origin = null)
    {
        if (string.IsNullOrWhiteSpace(appDir)) return null;
        if (!File.Exists(fdl1) || !File.Exists(fdl2)) return null;
        if (!SpdLoaderPair.SameFolder(fdl1, fdl2)) return null;
        string dir = Path.Combine(Root(appDir), FolderName(model));
        try
        {
            Directory.CreateDirectory(dir);
            CopyInto(fdl1, dir, "fdl1");
            CopyInto(fdl2, dir, "fdl2");
            if (!string.IsNullOrWhiteSpace(origin))
                File.WriteAllText(Path.Combine(dir, OriginFile), origin!.Trim());
            return dir;
        }
        catch { return null; }
    }

    private static void CopyInto(string source, string dir, string fallbackStem)
    {
        string target = Path.Combine(dir, Path.GetFileName(source));
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            return;
        if (File.Exists(target))
            target = Path.Combine(dir, fallbackStem + Path.GetExtension(source));
        File.Copy(source, target, true);
    }

    /// <summary>A vendor folder usually keeps its loaders one or two levels down (ResearchDownload\Bin).
    /// The scan is depth-limited and swallows unreadable folders: a pair is never stitched from two folders.</summary>
    public static string? TrySaveFromFolder(string appDir, string? model, string folder, int maxDepth = 3)
    {
        FdlPair? pair = FindPair(folder, maxDepth);
        if (pair == null) return null;
        string origin = "Folder: " + folder;
        if (!string.IsNullOrEmpty(pair.Folder) && !string.Equals(pair.Folder, folder, StringComparison.OrdinalIgnoreCase))
            origin += " (" + Path.GetFileName(pair.Folder) + ")";
        return TrySavePair(appDir, model, pair.Fdl1, pair.Fdl2, origin);
    }

    /// <summary>The first folder (breadth first) that holds a complete pair.</summary>
    public static FdlPair? FindPair(string? folder, int maxDepth = 3)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
        FdlPair? direct = SpdLoaderPair.FromFolder(folder);
        if (direct != null) return direct;
        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((folder, 0));
        while (queue.Count > 0)
        {
            (string dir, int depth) = queue.Dequeue();
            if (depth >= maxDepth) continue;
            string[] children;
            try { children = Directory.GetDirectories(dir); }
            catch { continue; }
            foreach (string child in children.OrderBy(c => c, StringComparer.OrdinalIgnoreCase))
            {
                FdlPair? pair = SpdLoaderPair.FromFolder(child);
                if (pair != null) return pair;
                queue.Enqueue((child, depth + 1));
            }
        }
        return null;
    }

    /// <summary>Places a vendor tool usually installs to. Only folders that exist are returned; nothing here
    /// is scanned unless the cache is still empty.</summary>
    public static IReadOnlyList<string> VendorFolders()
    {
        var folders = new List<string>();
        void Add(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && !folders.Contains(path))
                folders.Add(path);
        }
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Add(Path.Combine(pf86, "Spreadtrum"));
        Add(Path.Combine(pf, "Spreadtrum"));
        Add(Path.Combine(pf86, "Unisoc"));
        Add(Path.Combine(pf, "Unisoc"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spreadtrum"));
        foreach (string root in new[] { desktop, downloads })
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            try
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string name = Path.GetFileName(dir).ToLowerInvariant();
                    if (name.Contains("researchdownload") || name.Contains("spreadtrum") ||
                        name.Contains("factorydownload") || name.Contains("unisoc"))
                        Add(dir);
                }
            }
            catch { }
        }
        return folders;
    }

    /// <summary>Tries every known vendor folder, saves the first complete pair and returns the cache folder
    /// (null when nothing was found). Used before asking the operator for anything.</summary>
    public static string? AutoImport(string appDir, string? model)
    {
        foreach (string folder in VendorFolders())
        {
            string? saved = TrySaveFromFolder(appDir, model, folder);
            if (!string.IsNullOrEmpty(saved)) return saved;
        }
        return null;
    }
}

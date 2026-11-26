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

    public static string Root(string appDir) => Path.Combine(appDir, "spd", "loaders");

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
    public static string? TrySavePair(string appDir, string? model, string fdl1, string fdl2)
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
        return pair == null ? null : TrySavePair(appDir, model, pair.Fdl1, pair.Fdl2);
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

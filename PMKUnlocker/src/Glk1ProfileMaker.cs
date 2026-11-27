#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PMKUnlocker
{
    /// <summary>Everything the maker needs: a same-family template plus this build's real offsets.</summary>
    public sealed class Glk1MakeRequest
    {
        /// <summary>An existing profile whose layout (sections, execution tuning, platform constants) is reused.</summary>
        public Glk1Profile Template { get; set; }

        /// <summary>Target kernel release, exactly as uname -r prints it.</summary>
        public string Release { get; set; } = "";

        /// <summary>Absolute symbols from System.map / kallsyms / vmlinux.</summary>
        public Glk1Symbols Symbols { get; set; }

        /// <summary>Optional BTF layout; without it the template's struct offsets are inherited.</summary>
        public Glk1StructOffsets Structs { get; set; }
    }

    /// <summary>What the maker produced, what it derived, what it inherited, and what an operator must know.</summary>
    public sealed class Glk1MakeResult
    {
        public Glk1Profile Profile { get; set; }

        public string Error { get; set; }

        public List<string> Derived { get; } = new List<string>();

        public List<string> Inherited { get; } = new List<string>();

        public List<string> Warnings { get; } = new List<string>();

        public bool Ok => Profile != null && string.IsNullOrEmpty(Error);

        /// <summary>One line for the log: what was written and how much of it is this build's.</summary>
        public string Summary()
        {
            if (!Ok) return Error ?? "profile was not built";
            return Profile.Release + ": " + Derived.Count.ToString(CultureInfo.InvariantCulture) + " derived, " +
                   Inherited.Count.ToString(CultureInfo.InvariantCulture) + " inherited, " +
                   Warnings.Count.ToString(CultureInfo.InvariantCulture) + " warning(s)";
        }
    }

    /// <summary>
    /// Assembles a GLK1 profile for one kernel release: symbol offsets come from the supplied table,
    /// struct offsets from BTF when available, and every remaining key is inherited from the template
    /// and named in <see cref="Glk1MakeResult.Inherited"/>. Nothing is invented and nothing is silent.
    /// </summary>
    public static class Glk1ProfileMaker
    {
        /// <summary>Each offset key and the symbols that can carry it. First match wins.</summary>
        private static readonly (string Key, string[] Names)[] SymbolMap =
        {
            ("init_task", new[] { "init_task" }),
            ("init_cred", new[] { "init_cred" }),
            ("empty_zero_page", new[] { "empty_zero_page" }),
            ("root_task_group", new[] { "root_task_group" }),
            ("selinux_enforcing", new[] { "selinux_enforcing" }),
            ("selinux_blob_sizes", new[] { "selinux_blob_sizes" }),
            ("security_hook_heads", new[] { "security_hook_heads" }),
            ("slide_nfulnl_logger", new[] { "nfulnl_logger", "nfnetlink_logger" }),
            ("slide_loggers_0_1", new[] { "loggers", "nf_loggers" }),
            ("slide_boot_id", new[] { "boot_id", "sysctl_bootid" }),
        };

        public static string ProfilePath(string profilesDirectory, string release) =>
            Path.Combine(profilesDirectory, release + ".bin");

        public static Glk1MakeResult Build(Glk1MakeRequest request)
        {
            var result = new Glk1MakeResult();
            if (request == null) { result.Error = "no request"; return result; }
            if (request.Template == null) { result.Error = "choose a base profile first"; return result; }
            if (!Glk1Profile.IsUsableRelease(request.Release))
            {
                result.Error = "target release is empty or not a file name";
                return result;
            }
            if (request.Symbols == null || !request.Symbols.HasAddresses)
            {
                result.Error = "kernel symbols are required — System.map, root kallsyms, or a vmlinux with a symbol table";
                return result;
            }
            if (request.Template.Format < 2)
            {
                result.Error = "base profile is format " + request.Template.Format + " — choose a format 2 or 3 profile";
                return result;
            }
            if (string.Equals(request.Template.Release, request.Release, StringComparison.Ordinal))
            {
                result.Error = "a profile for " + request.Release + " already exists — pick a different base profile";
                return result;
            }

            string templateFamily = Family(request.Template.Release);
            string targetFamily = Family(request.Release);
            if (templateFamily.Length == 0)
                result.Warnings.Add("base profile release is not a parseable kernel version — layout cannot be cross-checked");
            else if (targetFamily.Length > 0 && !string.Equals(templateFamily, targetFamily, StringComparison.Ordinal))
                result.Warnings.Add("base profile is " + templateFamily + " but the target is " + targetFamily +
                                    " — struct offsets only hold when the layout matches");

            ulong textBase = request.Symbols.ResolveTextBase();
            if (textBase == 0) { result.Error = "kernel text base could not be resolved (_text / _stext missing)"; return result; }
            if (request.Symbols.Find("_text", "_stext") == null)
                result.Warnings.Add("no _text symbol — text base taken as the lowest symbol address rounded down to 64 KiB");

            Glk1Profile profile = request.Template.Clone();
            profile.Release = request.Release;

            int derivedOffsets = 0;
            foreach ((string key, string[] names) in SymbolMap)
            {
                ulong? address = request.Symbols.Find(names);
                if (address.HasValue)
                {
                    if (address.Value < textBase)
                    {
                        result.Error = key + " resolves to 0x" + address.Value.ToString("x", CultureInfo.InvariantCulture) +
                                       ", below the kernel text base 0x" + textBase.ToString("x", CultureInfo.InvariantCulture);
                        return result;
                    }
                    ulong offset = address.Value - textBase;
                    if (offset == 0 || offset > 0x8000000UL)
                    {
                        result.Error = key + " resolves to an offset outside the kernel image (0x" +
                                       offset.ToString("x", CultureInfo.InvariantCulture) + ")";
                        return result;
                    }
                    profile.Set("offset", key, offset);
                    result.Derived.Add("offset." + key + " = 0x" + offset.ToString("x", CultureInfo.InvariantCulture) +
                                       "  (" + names[0] + ")");
                    derivedOffsets++;
                }
                else if (profile.TryGet("offset", key, out ulong inherited))
                {
                    result.Inherited.Add("offset." + key + " = 0x" + inherited.ToString("x", CultureInfo.InvariantCulture) +
                                         "  (inherited — no " + string.Join(" / ", names) + " symbol)");
                    result.Warnings.Add("offset." + key + " was inherited from the base profile — verify it on the target build");
                }
                else
                {
                    result.Error = "offset." + key + " is neither in the symbols nor in the base profile";
                    return result;
                }
            }

            Glk1StructOffsets structs = request.Structs;
            int derivedStructs = 0;
            if (structs != null && structs.HasTaskStruct)
            {
                foreach (string key in Glk1Profile.TaskStructKeys)
                {
                    if (structs.TaskStruct.TryGetValue(key, out ulong offset))
                    {
                        profile.Set("task_struct", key, offset);
                        result.Derived.Add("task_struct." + key + " = 0x" + offset.ToString("x", CultureInfo.InvariantCulture) + "  (BTF)");
                        derivedStructs++;
                    }
                    else if (profile.TryGet("task_struct", key, out ulong inherited))
                    {
                        result.Inherited.Add("task_struct." + key + " = 0x" + inherited.ToString("x", CultureInfo.InvariantCulture) + "  (inherited — BTF lacks it)");
                    }
                    else
                    {
                        result.Error = "task_struct." + key + " is neither in BTF nor in the base profile";
                        return result;
                    }
                }
            }
            else
            {
                foreach (string key in Glk1Profile.TaskStructKeys)
                {
                    if (profile.TryGet("task_struct", key, out ulong inherited))
                        result.Inherited.Add("task_struct." + key + " = 0x" + inherited.ToString("x", CultureInfo.InvariantCulture) + "  (inherited — no BTF)");
                    else
                    {
                        result.Error = "task_struct." + key + " is missing and no BTF was supplied";
                        return result;
                    }
                }
                result.Warnings.Add("no BTF supplied — task_struct layout was inherited from the base profile");
            }

            if (structs != null && structs.HasCredSize && profile.TryGet("cred", "copy_size", out _))
            {
                profile.Set("cred", "copy_size", structs.CredSize);
                result.Derived.Add("cred.copy_size = 0x" + structs.CredSize.ToString("x", CultureInfo.InvariantCulture) + "  (BTF sizeof)");
            }
            if (structs != null && structs.HasCapsOffset && profile.TryGet("cred", "caps_offset", out _))
            {
                profile.Set("cred", "caps_offset", structs.CapsOffset);
                result.Derived.Add("cred.caps_offset = 0x" + structs.CapsOffset.ToString("x", CultureInfo.InvariantCulture) + "  (BTF)");
            }
            if (structs != null && structs.HasMmStructSize && profile.TryGet("kernel", "mm_struct_sz", out _))
            {
                profile.Set("kernel", "mm_struct_sz", structs.MmStructSize);
                result.Derived.Add("kernel.mm_struct_sz = 0x" + structs.MmStructSize.ToString("x", CultureInfo.InvariantCulture) + "  (BTF sizeof)");
            }

            // Platform constants (physical load window) and execution tuning belong to the chipset and the
            // exploit build, not to the kernel version, so they always come from the template.
            foreach (string key in new[] { "kernel_phys_load", "kernel_phys_offset", "compact_waiter", "kernelsnitch_collisions" })
            {
                if (profile.TryGet("kernel", key, out ulong value))
                    result.Inherited.Add("kernel." + key + " = 0x" + value.ToString("x", CultureInfo.InvariantCulture) + "  (inherited — platform)");
            }
            foreach (Glk1Section section in profile.Sections)
            {
                if (section.Name.StartsWith("execution.", StringComparison.Ordinal) || section.Name.StartsWith("route.", StringComparison.Ordinal))
                    result.Derived.Add(section.Name + "  (" + section.Entries.Count.ToString(CultureInfo.InvariantCulture) + " tuning entries kept from the base profile)");
            }

            int major = KernelMajor(request.Release);
            if (major > 0)
            {
                profile.Set("meta", "kernel_major", (ulong)major);
                result.Derived.Add("meta.kernel_major = " + major.ToString(CultureInfo.InvariantCulture));
            }

            List<string> issues = profile.Issues();
            if (issues.Count > 0)
            {
                result.Error = "assembled profile is not usable: " + string.Join("; ", issues);
                return result;
            }

            result.Derived.Add("derived offsets: " + derivedOffsets.ToString(CultureInfo.InvariantCulture) + "/" +
                               SymbolMap.Length.ToString(CultureInfo.InvariantCulture) +
                               " · struct fields: " + derivedStructs.ToString(CultureInfo.InvariantCulture) + "/" +
                               Glk1Profile.TaskStructKeys.Length.ToString(CultureInfo.InvariantCulture));
            result.Profile = profile;
            return result;
        }

        /// <summary>"5.15.41" out of "5.15.41-android13-8-..."; empty when the name is not a version.</summary>
        public static string Family(string release)
        {
            if (string.IsNullOrEmpty(release)) return "";
            int end = 0;
            while (end < release.Length && (char.IsDigit(release[end]) || release[end] == '.')) end++;
            string version = release.Substring(0, end).TrimEnd('.');
            string[] parts = version.Split('.');
            if (parts.Length < 2) return "";
            return parts[0] + "." + parts[1];
        }

        public static int KernelMajor(string release)
        {
            string family = Family(release);
            int dot = family.IndexOf('.');
            if (dot <= 0) return 0;
            return int.TryParse(family.Substring(0, dot), NumberStyles.Integer, CultureInfo.InvariantCulture, out int major) ? major : 0;
        }
    }
}
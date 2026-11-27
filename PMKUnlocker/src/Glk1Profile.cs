#nullable disable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PMKUnlocker
{
    /// <summary>One key/value row of a GLK1 profile: a short name and a 64-bit little-endian value.</summary>
    public sealed class Glk1Entry
    {
        public Glk1Entry() { }

        public Glk1Entry(string key, ulong value)
        {
            Key = key ?? "";
            Value = value;
        }

        public string Key { get; set; } = "";

        public ulong Value { get; set; }
    }

    /// <summary>One named section; the order of sections and of their entries is the on-disk order.</summary>
    public sealed class Glk1Section
    {
        public Glk1Section() { }

        public Glk1Section(string name)
        {
            Name = name ?? "";
        }

        public string Name { get; set; } = "";

        public List<Glk1Entry> Entries { get; } = new List<Glk1Entry>();

        public Glk1Entry Find(string key)
        {
            foreach (Glk1Entry e in Entries)
                if (string.Equals(e.Key, key, StringComparison.Ordinal)) return e;
            return null;
        }

        public void Set(string key, ulong value)
        {
            Glk1Entry e = Find(key);
            if (e != null) { e.Value = value; return; }
            Entries.Add(new Glk1Entry(key, value));
        }
    }

    /// <summary>
    /// A GLK1 profile — the exact-kernel offset table that GhostLock loads with
    /// <c>--load-prebuilt-profile</c>. Layout (all integers little-endian): a fixed 10-byte signature,
    /// a u16 format version, a u32 release length + release bytes, a u16 section count, then each
    /// section as u8 name length + name + u32 entry count + entries of u8 key length + key + u64 value.
    /// Pure data: parsing, serialising and validation never touch the disk or a phone.
    /// </summary>
    public sealed class Glk1Profile
    {
        /// <summary>The ten bytes every published profile starts with.</summary>
        public static readonly byte[] Signature = new byte[] { 0x21, 0x07, 0x00, 0x0D, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00 };

        public const ushort CurrentFormat = 3;

        public const int MaxReleaseLength = 127;

        public const int MaxNameLength = 95;

        /// <summary>Sections every GhostLock-era profile carries (v2 and v3).</summary>
        public static readonly string[] CoreSections = { "meta", "task_struct", "cred", "offset", "kernel" };

        /// <summary>Kernel symbol offsets, relative to the kernel text base.</summary>
        public static readonly string[] OffsetKeys =
        {
            "init_task", "init_cred", "empty_zero_page", "root_task_group", "selinux_enforcing",
            "selinux_blob_sizes", "security_hook_heads", "slide_nfulnl_logger", "slide_loggers_0_1", "slide_boot_id"
        };

        /// <summary>task_struct member offsets the exploit writes through.</summary>
        public static readonly string[] TaskStructKeys =
        {
            "prio", "normal_prio", "sched_task_group", "pi_lock", "pi_waiters", "pi_top_task",
            "pi_blocked_on", "pid", "tgid", "atomic_flags", "real_cred", "cred", "comm", "tasks", "seccomp"
        };

        public ushort Format { get; set; } = CurrentFormat;

        public string Release { get; set; } = "";

        public List<Glk1Section> Sections { get; } = new List<Glk1Section>();

        public static Glk1Profile Parse(byte[] data)
        {
            if (!TryParse(data, out Glk1Profile profile, out string error))
                throw new FormatException(error);
            return profile;
        }

        /// <summary>Strict reader: any truncation, trailing byte or bad field is a refusal, never a repair.</summary>
        public static bool TryParse(byte[] data, out Glk1Profile profile, out string error)
        {
            profile = null;
            error = "";
            if (data == null || data.Length < 18) { error = "GLK1 profile is shorter than its header"; return false; }
            for (int i = 0; i < Signature.Length; i++)
                if (data[i] != Signature[i]) { error = "not a GLK1 profile (signature mismatch)"; return false; }

            int p = Signature.Length;
            ushort format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p));
            p += 2;
            if (format < 1 || format > CurrentFormat) { error = "unsupported GLK1 format " + format; return false; }

            uint releaseLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p));
            p += 4;
            if (releaseLength == 0 || releaseLength > MaxReleaseLength || p + releaseLength > data.Length)
            {
                error = "GLK1 release length " + releaseLength + " does not fit the file";
                return false;
            }

            string release = Encoding.ASCII.GetString(data, p, (int)releaseLength);
            p += (int)releaseLength;
            if (p + 2 > data.Length) { error = "GLK1 profile ends before its section count"; return false; }

            int sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p));
            p += 2;
            if (sectionCount == 0 || sectionCount > 64) { error = "GLK1 section count " + sectionCount + " is out of range"; return false; }

            var parsed = new Glk1Profile { Format = format, Release = release };
            for (int s = 0; s < sectionCount; s++)
            {
                if (p >= data.Length) { error = "GLK1 section " + s + " starts past the end of the file"; return false; }
                int nameLength = data[p++];
                if (nameLength == 0 || nameLength > MaxNameLength || p + nameLength + 4 > data.Length)
                {
                    error = "GLK1 section " + s + " name length " + nameLength + " is out of range";
                    return false;
                }

                var section = new Glk1Section(Encoding.ASCII.GetString(data, p, nameLength));
                p += nameLength;
                uint entryCount = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p));
                p += 4;
                if (entryCount > 4096) { error = "GLK1 section " + section.Name + " claims " + entryCount + " entries"; return false; }

                for (int i = 0; i < entryCount; i++)
                {
                    if (p >= data.Length) { error = "GLK1 entry " + i + " of " + section.Name + " starts past the end of the file"; return false; }
                    int keyLength = data[p++];
                    if (keyLength == 0 || keyLength > MaxNameLength || p + keyLength + 8 > data.Length)
                    {
                        error = "GLK1 entry " + i + " of " + section.Name + " key length " + keyLength + " is out of range";
                        return false;
                    }

                    string key = Encoding.ASCII.GetString(data, p, keyLength);
                    p += keyLength;
                    ulong value = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(p));
                    p += 8;
                    if (section.Find(key) != null)
                    {
                        error = "GLK1 section " + section.Name + " repeats key " + key;
                        return false;
                    }
                    section.Entries.Add(new Glk1Entry(key, value));
                }

                if (parsed.FindSection(section.Name) != null)
                {
                    error = "GLK1 profile repeats section " + section.Name;
                    return false;
                }
                parsed.Sections.Add(section);
            }

            if (p != data.Length)
            {
                error = "GLK1 profile has " + (data.Length - p) + " trailing bytes";
                return false;
            }

            profile = parsed;
            return true;
        }

        /// <summary>Byte-exact writer: round-tripping a published profile reproduces its bytes.</summary>
        public byte[] ToBytes()
        {
            if (!IsUsableRelease(Release)) throw new FormatException("GLK1 release name is not usable: " + Release);
            if (Sections.Count == 0 || Sections.Count > 64) throw new FormatException("GLK1 profile needs 1..64 sections");

            var buffer = new List<byte>(2048);
            buffer.AddRange(Signature);
            AppendUInt16(buffer, Format);

            byte[] release = Encoding.ASCII.GetBytes(Release);
            AppendUInt32(buffer, (uint)release.Length);
            buffer.AddRange(release);
            AppendUInt16(buffer, (ushort)Sections.Count);

            foreach (Glk1Section section in Sections)
            {
                if (!IsUsableName(section.Name)) throw new FormatException("GLK1 section name is not usable: " + section.Name);
                if (section.Entries.Count > 4096) throw new FormatException("GLK1 section " + section.Name + " has too many entries");
                byte[] name = Encoding.ASCII.GetBytes(section.Name);
                buffer.Add((byte)name.Length);
                buffer.AddRange(name);
                AppendUInt32(buffer, (uint)section.Entries.Count);

                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (Glk1Entry entry in section.Entries)
                {
                    if (!IsUsableName(entry.Key)) throw new FormatException("GLK1 key name is not usable: " + entry.Key);
                    if (!seen.Add(entry.Key)) throw new FormatException("GLK1 section " + section.Name + " repeats key " + entry.Key);
                    byte[] key = Encoding.ASCII.GetBytes(entry.Key);
                    buffer.Add((byte)key.Length);
                    buffer.AddRange(key);
                    byte[] value = new byte[8];
                    BinaryPrimitives.WriteUInt64LittleEndian(value, entry.Value);
                    buffer.AddRange(value);
                }
            }

            return buffer.ToArray();
        }

        public Glk1Section FindSection(string name)
        {
            foreach (Glk1Section s in Sections)
                if (string.Equals(s.Name, name, StringComparison.Ordinal)) return s;
            return null;
        }

        public bool TryGet(string section, string key, out ulong value)
        {
            value = 0;
            Glk1Section s = FindSection(section);
            if (s == null) return false;
            Glk1Entry e = s.Find(key);
            if (e == null) return false;
            value = e.Value;
            return true;
        }

        public ulong Get(string section, string key, ulong fallback) =>
            TryGet(section, key, out ulong value) ? value : fallback;

        /// <summary>Sets a key, creating the section when a newer layout needs one.</summary>
        public void Set(string section, string key, ulong value)
        {
            Glk1Section s = FindSection(section);
            if (s == null)
            {
                if (!IsUsableName(section)) throw new FormatException("GLK1 section name is not usable: " + section);
                s = new Glk1Section(section);
                Sections.Add(s);
            }
            s.Set(key, value);
        }

        public Glk1Profile Clone()
        {
            var copy = new Glk1Profile { Format = Format, Release = Release };
            foreach (Glk1Section s in Sections)
            {
                var section = new Glk1Section(s.Name);
                foreach (Glk1Entry e in s.Entries) section.Entries.Add(new Glk1Entry(e.Key, e.Value));
                copy.Sections.Add(section);
            }
            return copy;
        }

        /// <summary>Kernel release names are file names: no separators, no spaces, ASCII only.</summary>
        public static bool IsUsableRelease(string release)
        {
            if (string.IsNullOrWhiteSpace(release) || release.Length > MaxReleaseLength) return false;
            if (release[0] == '.' || release[release.Length - 1] == '.') return false;
            foreach (char c in release)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                          c == '.' || c == '-' || c == '_' || c == '+' || c == '~';
                if (!ok) return false;
            }
            return true;
        }

        public static bool IsUsableName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength) return false;
            foreach (char c in name)
                if (c < 0x21 || c > 0x7E) return false;
            return true;
        }

        /// <summary>Semantic complaints an operator can act on; an empty list means the table is complete.</summary>
        public List<string> Issues()
        {
            var issues = new List<string>();
            if (!IsUsableRelease(Release)) issues.Add("release name is empty or not a file name");

            foreach (string name in CoreSections)
                if (FindSection(name) == null) issues.Add("section missing: " + name);

            foreach (string key in OffsetKeys)
            {
                if (!TryGet("offset", key, out ulong value)) { issues.Add("offset." + key + " missing"); continue; }
                if (value == 0 || value > 0x8000000UL) issues.Add("offset." + key + " is outside the kernel image (0x" + value.ToString("x", CultureInfo.InvariantCulture) + ")");
            }

            foreach (string key in TaskStructKeys)
            {
                if (!TryGet("task_struct", key, out ulong value)) { issues.Add("task_struct." + key + " missing"); continue; }
                if (value == 0 || value >= 0x2000UL) issues.Add("task_struct." + key + " is not a struct offset (0x" + value.ToString("x", CultureInfo.InvariantCulture) + ")");
            }

            if (!TryGet("cred", "copy_size", out ulong copy) || copy < 0x40 || copy > 0x400)
                issues.Add("cred.copy_size is not a plausible sizeof(struct cred)");
            if (TryGet("cred", "caps_offset", out ulong caps) && caps >= 0x400)
                issues.Add("cred.caps_offset is outside the struct");
            if (TryGet("kernel", "mm_struct_sz", out ulong mm) && (mm < 0x200 || mm > 0x1000))
                issues.Add("kernel.mm_struct_sz is not a plausible sizeof(struct mm_struct)");

            return issues;
        }

        private static void AppendUInt16(List<byte> buffer, ushort value)
        {
            buffer.Add((byte)(value & 0xFF));
            buffer.Add((byte)((value >> 8) & 0xFF));
        }

        private static void AppendUInt32(List<byte> buffer, uint value)
        {
            buffer.Add((byte)(value & 0xFF));
            buffer.Add((byte)((value >> 8) & 0xFF));
            buffer.Add((byte)((value >> 16) & 0xFF));
            buffer.Add((byte)((value >> 24) & 0xFF));
        }
    }
}
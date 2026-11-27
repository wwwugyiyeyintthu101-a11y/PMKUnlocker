#nullable disable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PMKUnlocker
{
    /// <summary>
    /// Kernel symbols gathered from any of the three shapes a shop can produce: a System.map text
    /// dump, a rooted phone's /proc/kallsyms, or a vmlinux ELF (which may also carry the .BTF blob).
    /// Addresses stay absolute here; the maker subtracts the text base before writing a profile.
    /// </summary>
    public sealed class Glk1Symbols
    {
        public Dictionary<string, ulong> Addresses { get; } = new Dictionary<string, ulong>(StringComparer.Ordinal);

        /// <summary>The .BTF section, when the source was an ELF vmlinux that carries one.</summary>
        public byte[] Btf { get; set; }

        /// <summary>Kernel text base the offsets are measured from (_text / _stext / lowest symbol).</summary>
        public ulong TextBase { get; set; }

        public string Source { get; set; } = "";

        public bool HasAddresses => Addresses.Count > 0;

        public ulong? Find(params string[] names)
        {
            foreach (string name in names)
                if (!string.IsNullOrEmpty(name) && Addresses.TryGetValue(name, out ulong value) && value != 0) return value;
            return null;
        }

        /// <summary>System.map and /proc/kallsyms share the "address type name" line shape.</summary>
        public static bool TryParseText(string text, out Glk1Symbols symbols, out string error)
        {
            symbols = null;
            error = "";
            if (string.IsNullOrWhiteSpace(text)) { error = "symbol file is empty"; return false; }

            var parsed = new Glk1Symbols();
            int lines = 0;
            int zero = 0;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                lines++;
                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                if (!ulong.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong address)) continue;

                // System.map: <addr> <type> <name>; kallsyms: <addr> <type> <name> too, sometimes <addr> <name>.
                string name = parts.Length >= 3 ? parts[2] : parts[1];
                string type = parts.Length >= 3 ? parts[1] : "?";
                if (name.IndexOf('\t') >= 0 || name.IndexOf('[') == 0) continue;
                if (type.Length != 1) continue;
                if (address == 0) { zero++; continue; }
                if (parsed.Addresses.ContainsKey(name)) continue;
                parsed.Addresses[name] = address;
            }

            if (parsed.Addresses.Count == 0)
            {
                error = zero > 0
                    ? "every symbol address is zero — /proc/kallsyms was read without root"
                    : "no symbol lines could be read (expected '<hex address> <type> <name>')";
                return false;
            }

            symbols = parsed;
            return true;
        }

        /// <summary>vmlinux: symbol table plus the .BTF section, when the build kept one.</summary>
        public static bool TryParseElf(byte[] data, out Glk1Symbols symbols, out string error)
        {
            symbols = null;
            error = "";
            if (data == null || data.Length < 64 || data[0] != 0x7F || data[1] != (byte)'E' || data[2] != (byte)'L' || data[3] != (byte)'F')
            {
                error = "not an ELF file";
                return false;
            }
            if (data[4] != 2) { error = "only 64-bit ELF vmlinux is supported"; return false; }
            if (data[5] != 1) { error = "only little-endian ELF vmlinux is supported"; return false; }

            try
            {
                ulong sectionOffset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(0x28));
                ushort sectionEntrySize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x3A));
                int sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x3C));
                int namesIndex = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x3E));
                if (sectionEntrySize < 64 || sectionCount == 0) { error = "ELF has no section table"; return false; }
                if (sectionOffset > (ulong)data.Length || sectionOffset + (ulong)sectionCount * sectionEntrySize > (ulong)data.Length)
                {
                    error = "ELF section table runs past the end of the file";
                    return false;
                }

                var sections = new (uint Type, ulong Offset, ulong Size, uint Link, ulong EntrySize, int NameOffset)[sectionCount];
                for (int i = 0; i < sectionCount; i++)
                {
                    int at = (int)(sectionOffset + (ulong)i * sectionEntrySize);
                    sections[i] = (
                        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 4)),
                        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 0x18)),
                        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 0x20)),
                        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 0x28)),
                        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 0x38)),
                        (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at)));
                }

                if (namesIndex <= 0 || namesIndex >= sectionCount) { error = "ELF has no section-name table"; return false; }
                (uint Type, ulong Offset, ulong Size, uint Link, ulong EntrySize, int NameOffset) names = sections[namesIndex];
                string SectionName(int index)
                {
                    int at = (int)(names.Offset + (ulong)index);
                    if (at < 0 || at >= data.Length) return "";
                    int end = at;
                    while (end < data.Length && data[end] != 0) end++;
                    return Encoding.ASCII.GetString(data, at, end - at);
                }

                var parsed = new Glk1Symbols();
                for (int i = 0; i < sectionCount; i++)
                {
                    if (sections[i].Type == 1 && SectionName(sections[i].NameOffset) == ".BTF" &&
                        sections[i].Size > 32 && sections[i].Offset + sections[i].Size <= (ulong)data.Length)
                    {
                        parsed.Btf = new byte[sections[i].Size];
                        Array.Copy(data, (long)sections[i].Offset, parsed.Btf, 0, (long)sections[i].Size);
                    }
                }

                bool haveSymbols = false;
                for (int i = 0; i < sectionCount && !haveSymbols; i++)
                {
                    if (sections[i].Type != 2 && sections[i].Type != 11) continue;
                    (uint Type, ulong Offset, ulong Size, uint Link, ulong EntrySize, int NameOffset) table = sections[i];
                    ulong entrySize = table.EntrySize == 0 ? 24 : table.EntrySize;
                    if (table.Link >= sectionCount || entrySize < 24) continue;
                    (uint Type, ulong Offset, ulong Size, uint Link, ulong EntrySize, int NameOffset) strings = sections[table.Link];
                    ulong count = table.Size / entrySize;
                    if (count > 2000000) continue;

                    for (ulong s = 0; s < count; s++)
                    {
                        int at = (int)(table.Offset + s * entrySize);
                        if (at + 24 > data.Length) break;
                        uint nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));
                        byte info = data[at + 4];
                        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 8));
                        if (value == 0) continue;
                        int type = info & 0x0F;
                        if (type == 3 || type == 4) continue; // STT_SECTION / STT_FILE
                        int nameAt = (int)(strings.Offset + nameOffset);
                        if (nameAt <= 0 || nameAt >= data.Length) continue;
                        int end = nameAt;
                        while (end < data.Length && data[end] != 0) end++;
                        if (end == nameAt) continue;
                        string name = Encoding.ASCII.GetString(data, nameAt, end - nameAt);
                        if (parsed.Addresses.ContainsKey(name)) continue;
                        parsed.Addresses[name] = value;
                    }
                    haveSymbols = parsed.Addresses.Count > 0;
                }

                if (!haveSymbols)
                {
                    error = parsed.Btf != null
                        ? "vmlinux has a .BTF section but no symbol table (stripped build)"
                        : "vmlinux has no symbol table (stripped build)";
                    return false;
                }

                symbols = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = "ELF parse failed: " + ex.Message;
                return false;
            }
        }

        /// <summary>Reads whichever shape a path holds: ELF first, then System.map/kallsyms text.</summary>
        public static bool TryLoad(string path, out Glk1Symbols symbols, out string error)
        {
            symbols = null;
            error = "";
            byte[] data;
            try { data = System.IO.File.ReadAllBytes(path); }
            catch (Exception ex) { error = "cannot read " + path + ": " + ex.Message; return false; }

            if (data.Length > 4 && data[0] == 0x7F && data[1] == (byte)'E')
            {
                if (TryParseElf(data, out symbols, out error)) { symbols.Source = path; return true; }
                return false;
            }

            string text = Encoding.UTF8.GetString(data);
            if (!TryParseText(text, out symbols, out error)) return false;
            symbols.Source = path;
            return true;
        }

        /// <summary>_text / _stext when present, else the lowest symbol address rounded down to 64 KiB.</summary>
        public ulong ResolveTextBase()
        {
            if (Find("_text") is ulong text) return text;
            if (Find("_stext") is ulong stext) return stext;
            ulong low = ulong.MaxValue;
            foreach (ulong value in Addresses.Values) if (value < low) low = value;
            return low == ulong.MaxValue ? 0 : low & ~0xFFFFUL;
        }
    }
}
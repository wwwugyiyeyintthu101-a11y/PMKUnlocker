#nullable disable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace PMKUnlocker
{
    /// <summary>Struct offsets read out of a kernel's BTF: the part of a profile that follows the build config.</summary>
    public sealed class Glk1StructOffsets
    {
        public Dictionary<string, ulong> TaskStruct { get; } = new Dictionary<string, ulong>(StringComparer.Ordinal);

        public bool HasTaskStruct => TaskStruct.Count > 0;

        public ulong CredSize { get; set; }

        public bool HasCredSize { get; set; }

        public ulong CapsOffset { get; set; }

        public bool HasCapsOffset { get; set; }

        public ulong MmStructSize { get; set; }

        public bool HasMmStructSize { get; set; }

        public string Source { get; set; } = "";

        public bool IsEmpty => !HasTaskStruct && !HasCredSize && !HasCapsOffset && !HasMmStructSize;
    }

    /// <summary>
    /// Minimal BTF reader: enough of the format to pull struct member byte offsets and struct sizes.
    /// Android GKI kernels ship /sys/kernel/btf/vmlinux, and a vmlinux ELF keeps the same blob in .BTF.
    /// </summary>
    public static class Glk1Btf
    {
        public const ushort MagicValue = 0xEB9F;

        private const int KindInt = 1;
        private const int KindPtr = 2;
        private const int KindArray = 3;
        private const int KindStruct = 4;
        private const int KindUnion = 5;
        private const int KindEnum = 6;
        private const int KindFwd = 7;
        private const int KindFuncProto = 13;
        private const int KindVar = 14;
        private const int KindDataSec = 15;
        private const int KindDeclTag = 17;
        private const int KindEnum64 = 19;

        public static bool TryParse(byte[] data, out Glk1StructOffsets offsets, out string error)
        {
            offsets = null;
            error = "";
            if (data == null || data.Length < 24) { error = "BTF blob is shorter than its header"; return false; }
            if (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0)) != MagicValue)
            {
                error = "not a BTF blob (magic mismatch)";
                return false;
            }
            if (data[2] != 1) { error = "unsupported BTF version " + data[2]; return false; }

            uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
            uint typeOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
            uint typeLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12));
            uint stringOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));
            uint stringLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(20));
            if (headerLength < 24 || headerLength > 128) { error = "BTF header length is out of range"; return false; }
            if ((ulong)headerLength + typeOffset + typeLength > (ulong)data.Length ||
                (ulong)headerLength + stringOffset + stringLength > (ulong)data.Length)
            {
                error = "BTF sections run past the end of the blob";
                return false;
            }

            int typesStart = (int)(headerLength + typeOffset);
            int typesEnd = typesStart + (int)typeLength;
            int stringsStart = (int)(headerLength + stringOffset);
            int stringsEnd = stringsStart + (int)stringLength;

            string ReadName(uint nameOffset)
            {
                int at = stringsStart + (int)nameOffset;
                if (nameOffset == 0 || at < stringsStart || at >= stringsEnd) return "";
                int end = at;
                while (end < stringsEnd && data[end] != 0) end++;
                return Encoding.ASCII.GetString(data, at, end - at);
            }

            var found = new Dictionary<string, List<(string Name, ulong Offset)>>(StringComparer.Ordinal);
            var sizes = new Dictionary<string, ulong>(StringComparer.Ordinal);
            int at2 = typesStart;
            int guard = 0;
            while (at2 + 12 <= typesEnd)
            {
                if (++guard > 500000) { error = "BTF type table does not terminate"; return false; }
                uint nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at2));
                uint info = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at2 + 4));
                uint sizeOrType = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at2 + 8));
                int vlen = (int)(info & 0xFFFF);
                int kind = (int)((info >> 24) & 0x1F);
                int cursor = at2 + 12;

                int extra;
                switch (kind)
                {
                    case 0: extra = 0; break;
                    case KindInt: extra = 4; break;
                    case KindPtr: extra = 0; break;
                    case KindArray: extra = 12; break;
                    case KindStruct:
                    case KindUnion: extra = vlen * 12; break;
                    case KindEnum: extra = vlen * 8; break;
                    case KindFwd: extra = 0; break;
                    case 8: case 9: case 10: case 11: case 12: case 16: case 18: extra = 0; break;
                    case KindFuncProto: extra = vlen * 8; break;
                    case KindVar: extra = 4; break;
                    case KindDataSec: extra = vlen * 12; break;
                    case KindDeclTag: extra = 4; break;
                    case KindEnum64: extra = vlen * 12; break;
                    default:
                        error = "BTF kind " + kind + " is not supported";
                        return false;
                }

                if (cursor + extra > typesEnd) { error = "BTF type record runs past the type section"; return false; }

                if (kind == KindStruct || kind == KindUnion)
                {
                    string structName = ReadName(nameOffset);
                    if (structName.Length > 0 && !found.ContainsKey(structName))
                    {
                        var members = new List<(string Name, ulong Offset)>(vlen);
                        for (int m = 0; m < vlen; m++)
                        {
                            int memberAt = cursor + m * 12;
                            uint memberName = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(memberAt));
                            uint memberOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(memberAt + 8));
                            // With kind_flag the top eight bits carry the bitfield width; the low 24 are the bit offset.
                            ulong bits = memberOffset & 0xFFFFFFUL;
                            members.Add((ReadName(memberName), bits / 8));
                        }
                        found[structName] = members;
                        sizes[structName] = sizeOrType;
                    }
                }

                at2 = cursor + extra;
            }

            var parsed = new Glk1StructOffsets();
            foreach (string wanted in Glk1Profile.TaskStructKeys)
            {
                if (!found.TryGetValue("task_struct", out var members)) break;
                foreach ((string name, ulong offset) in members)
                    if (string.Equals(name, wanted, StringComparison.Ordinal)) { parsed.TaskStruct[wanted] = offset; break; }
            }

            if (found.TryGetValue("cred", out var credMembers))
            {
                if (sizes.TryGetValue("cred", out ulong credSize) && credSize > 0)
                {
                    parsed.CredSize = credSize;
                    parsed.HasCredSize = true;
                }
                foreach ((string name, ulong offset) in credMembers)
                    if (string.Equals(name, "cap_effective", StringComparison.Ordinal))
                    {
                        parsed.CapsOffset = offset;
                        parsed.HasCapsOffset = true;
                        break;
                    }
            }

            if (found.TryGetValue("mm_struct", out _) && sizes.TryGetValue("mm_struct", out ulong mmSize) && mmSize > 0)
            {
                parsed.MmStructSize = mmSize;
                parsed.HasMmStructSize = true;
            }

            if (parsed.IsEmpty) { error = "BTF carries no task_struct / cred / mm_struct layout"; return false; }
            offsets = parsed;
            return true;
        }

        /// <summary>Finds a BTF blob inside a raw kernel image / uncompressed file (no ELF section table needed).</summary>
        public static bool TryFindBlob(byte[] image, out byte[] blob, out string error)
        {
            blob = null;
            error = "no BTF blob found";
            if (image == null || image.Length < 64) return false;
            for (int i = 0; i + 24 < image.Length; i++)
            {
                if (image[i] != 0x9F || image[i + 1] != 0xEB || image[i + 2] != 1) continue;
                uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 4));
                uint typeLength = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 12));
                uint stringLength = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 20));
                if (headerLength < 24 || headerLength > 128) continue;
                if (typeLength < 256 || stringLength < 256) continue;
                ulong total = (ulong)headerLength + typeLength + stringLength;
                if (total > 256UL * 1024 * 1024 || (ulong)i + total > (ulong)image.Length) continue;
                blob = new byte[total];
                Array.Copy(image, i, blob, 0, (long)total);
                if (TryParse(blob, out _, out _)) { error = ""; return true; }
            }
            return false;
        }
    }
}
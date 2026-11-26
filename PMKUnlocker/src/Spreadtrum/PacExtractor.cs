#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PMKUnlocker.Spreadtrum
{
    /// <summary>
    /// One entry of a Spreadtrum/Unisoc .pac firmware container.
    /// </summary>
    public sealed class PacPartition
    {
        public string Name = "";
        public string FileName = "";
        public long DataOffset;
        public long Size;
    }

    /// <summary>
    /// Reads and unpacks Spreadtrum/Unisoc .pac firmware without an external tool.
    ///
    /// The container layout (a fixed header, then a table of partition records, then the raw
    /// partition payloads addressed by offset) is the one documented by the Apache-2.0
    /// pacextractor utility (github.com/rifsxd/pacextractor, commit 56cd7d3). This is an
    /// independent implementation: it validates every offset against the file length and uses
    /// 64-bit positions, so a PAC larger than 2 GB is handled correctly.
    ///
    /// The application used to shell out to an 'unpac.exe' that had to be supplied by the shop.
    /// No such tool was ever shipped (and the open-source 'unpac' tools use a different command
    /// line), so the PAC button failed for every operator who did not hand-build one. Doing it
    /// here removes that dependency and the licence question that came with it.
    /// </summary>
    public static class PacExtractor
    {
        internal const int PacHeaderSize = 1220;
        private const int NameChars = 256;
        private const int FileNameChars = 512;
        private const int MaxRecordSize = 1024 * 1024;
        private const int CopyBuffer = 256 * 1024;

        public static IReadOnlyList<PacPartition> List(string pacPath)
        {
            using (var fs = new FileStream(pacPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess))
                return ReadIndex(fs);
        }

        /// <summary>
        /// Extracts every partition payload into <paramref name="outputDir"/> and returns the index.
        /// Partition file names come from the PAC itself; entries that would escape the output
        /// directory or collide with an earlier entry are renamed rather than trusted.
        /// </summary>
        public static IReadOnlyList<PacPartition> Extract(string pacPath, string outputDir, Action<string>? log = null, Action<int>? progress = null)
        {
            if (string.IsNullOrWhiteSpace(pacPath)) throw new ArgumentException("PAC path is empty", nameof(pacPath));
            if (!File.Exists(pacPath)) throw new FileNotFoundException("PAC file not found", pacPath);
            Directory.CreateDirectory(outputDir);

            using (var fs = new FileStream(pacPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess))
            {
                var index = ReadIndex(fs);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var buffer = new byte[CopyBuffer];
                for (int i = 0; i < index.Count; i++)
                {
                    PacPartition part = index[i];
                    string target = Path.Combine(outputDir, UniqueName(part.FileName, part.Name, i, used));
                    part.FileName = Path.GetFileName(target);
                    fs.Position = part.DataOffset;
                    long left = part.Size;
                    using (var outFs = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, CopyBuffer))
                    {
                        while (left > 0)
                        {
                            int want = (int)Math.Min(buffer.Length, left);
                            int got = fs.Read(buffer, 0, want);
                            if (got <= 0) throw new IOException("PAC ended early while reading " + part.Name);
                            outFs.Write(buffer, 0, got);
                            left -= got;
                        }
                    }
                    log?.Invoke("  - " + part.Name + " -> " + part.FileName + " (" + (part.Size / 1024) + " KB)");
                    progress?.Invoke((int)((i + 1) * 100.0 / index.Count));
                }
                return index;
            }
        }

        private static IReadOnlyList<PacPartition> ReadIndex(FileStream fs)
        {
            long fileLength = fs.Length;
            if (fileLength < PacHeaderSize) throw new InvalidDataException("Not a PAC file: " + fileLength + " bytes is smaller than the 1220-byte PAC header");

            var header = new byte[PacHeaderSize];
            fs.Position = 0;
            ReadExactly(fs, header, 0, header.Length);

            int count = BitConverter.ToInt32(header, 1080);
            int listStart = BitConverter.ToInt32(header, 1084);
            if (count <= 0 || count > 4096) throw new InvalidDataException("PAC header says " + count + " partitions (file is " + fileLength + " bytes) - this does not look like a Spreadtrum PAC; unpack it with the vendor tool and flash the folder instead");
            if (listStart <= 0 || listStart >= fileLength) throw new InvalidDataException("PAC partition table offset " + listStart + " is outside the file (" + fileLength + " bytes)");

            var parts = new List<PacPartition>(count);
            fs.Position = listStart;
            for (int i = 0; i < count; i++)
            {
                var lenBytes = new byte[4];
                ReadExactly(fs, lenBytes, 0, 4);
                int recordLength = BitConverter.ToInt32(lenBytes, 0);
                if (recordLength < 1568 || recordLength > MaxRecordSize)
                    throw new InvalidDataException("PAC partition record " + i + " (at " + (listStart + i * 2048) + ") has an implausible size: " + recordLength);

                var record = new byte[recordLength];
                fs.Position -= 4;
                ReadExactly(fs, record, 0, recordLength);

                var part = new PacPartition
                {
                    Name = DecodeName(record, 4, NameChars),
                    FileName = DecodeName(record, 4 + NameChars * 2, FileNameChars),
                    Size = BitConverter.ToUInt32(record, 1540),
                    DataOffset = BitConverter.ToUInt32(record, 1552)
                };
                if (part.Size <= 0)
                {
                    continue; // empty slot: PAC tables keep room for partitions that are not present
                }
                if (part.DataOffset < 0 || part.DataOffset + part.Size > fileLength)
                    throw new InvalidDataException("PAC partition " + i + " points past the end of the file (offset " + part.DataOffset + " + " + part.Size + " > " + fileLength + ")");
                if (string.IsNullOrEmpty(part.FileName))
                    part.FileName = string.IsNullOrEmpty(part.Name) ? "partition_" + i + ".bin" : part.Name + ".bin";
                parts.Add(part);
            }
            return parts;
        }

        private static string DecodeName(byte[] buffer, int offset, int charCount)
        {
            var sb = new StringBuilder(charCount);
            for (int i = 0; i < charCount; i++)
            {
                int lo = buffer[offset + i * 2];
                int hi = buffer[offset + i * 2 + 1];
                if (lo == 0 && hi == 0) break;
                sb.Append((char)lo);
            }
            return sb.ToString().Trim();
        }

        private static string UniqueName(string? fileName, string? partitionName, int index, HashSet<string> used)
        {
            string name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/').Trim());
            if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                name = (string.IsNullOrEmpty(partitionName) ? "partition_" + index : partitionName) + ".bin";
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');

            string stem = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            string candidate = name;
            for (int n = 2; !used.Add(candidate); n++) candidate = stem + "_" + n + ext;
            return candidate;
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                int got = stream.Read(buffer, offset, count);
                if (got <= 0) throw new EndOfStreamException("Unexpected end of PAC file");
                offset += got;
                count -= got;
            }
        }
    }
}

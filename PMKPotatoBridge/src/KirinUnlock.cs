// PMKPotatoBridge - Kirin bootloader unlock sequence.
// Copyright (C) 2026 PMK
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see
// licenses/GPL-3.0.txt (or <https://www.gnu.org/licenses/gpl-3.0.txt>).
//
// The sequence below is the PotatoNV flow (github.com/mashed-potatoes/PotatoNV, GPL-3.0): upload the
// model's bootloader images into RAM over the HUAWEI COM port, wait for the fastboot interface,
// check that FBLOCK is unlocked, then write FBLOCK/WVLOCK/USRKEY through "getvar:nve:<prop>@" and
// reboot. It was moved here verbatim from Form1.Hisilicon.cs so that the GPL libraries are only
// ever linked into this GPL program.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PMKPotatoBridge
{
    internal sealed class UnlockRequest
    {
        public string Port { get; set; } = "";
        public string Model { get; set; } = "";
        public List<ImageRequest> Images { get; set; } = new List<ImageRequest>();
    }

    internal sealed class ImageRequest
    {
        public string Role { get; set; } = "";
        public string Path { get; set; } = "";
        public int Address { get; set; }
        public string Hash { get; set; } = "";
    }

    internal sealed class UnlockResult
    {
        public bool Ok { get; set; }
        public string Code { get; set; } = "";
        public string Error { get; set; } = "";
    }

    internal sealed class KirinUnlock
    {
        private readonly Action<string, string> _log;
        private readonly Action<int, string> _progress;

        public KirinUnlock(Action<string, string> log, Action<int, string> progress)
        {
            _log = log;
            _progress = progress;
        }

        public UnlockResult Run(UnlockRequest req)
        {
            var result = new UnlockResult();
            try
            {
                if (req == null || req.Images == null || req.Images.Count == 0)
                {
                    result.Error = "no bootloader images in the request";
                    return result;
                }

                _log("orange", "[*] Model: " + req.Model + "   |   Port: " + req.Port);
                _progress(5, "Verifying images");

                // 1) every image must be present, non-empty and match the manifest hash
                long totalSize = 0;
                foreach (ImageRequest img in req.Images)
                {
                    if (!File.Exists(img.Path)) { result.Error = "image file not found: " + img.Path; _log("red", "[x] Image file not found: " + img.Path); return result; }
                    long size = new FileInfo(img.Path).Length;
                    if (size <= 0) { result.Error = "image file is empty: " + img.Path; _log("red", "[x] Image file is empty: " + Path.GetFileName(img.Path)); return result; }
                    if (!string.IsNullOrEmpty(img.Hash) && !VerifySha1(img.Path, img.Hash))
                    {
                        result.Error = "hash mismatch: " + Path.GetFileName(img.Path);
                        _log("red", "[x] Hash mismatch: " + Path.GetFileName(img.Path) + " - file corrupted or wrong");
                        return result;
                    }
                    totalSize += size;
                }
                _log("green", "[OK] Images verified (" + req.Images.Count + " files, " + (totalSize / 1024) + " KB)");
                _progress(10, "Uploading bootloader");

                // 2) push the images into phone RAM over the serial COM port
                var flasher = new Potato.ImageFlasher.ImageFlasher();
                try
                {
                    _log("orange", "[*] Opening " + req.Port + "...");
                    flasher.Open(req.Port);
                    _log("cyan", "[*] Uploading " + req.Model + " bootloader into phone RAM...");

                    int done = 0;
                    int grand = (int)Math.Max(1, totalSize);
                    foreach (ImageRequest img in req.Images)
                    {
                        long thisSize = new FileInfo(img.Path).Length;
                        _log("white", "[*] uploading " + img.Role + "  (" + (thisSize / 1024) + " KB @ 0x" + img.Address.ToString("X") + ")");
                        int baseDone = done;
                        flasher.Write(img.Path, img.Address, x =>
                        {
                            int pct = 10 + (int)(60.0 * (baseDone + thisSize * x / 100.0) / grand);
                            _progress(pct, "Uploading " + img.Role);
                        });
                        done += (int)thisSize;
                    }
                }
                finally
                {
                    try { flasher.Close(); } catch { }
                }
                _log("green", "[OK] Bootloader uploaded");

                // 3) the phone re-enumerates as fastboot
                _progress(72, "Waiting for fastboot");
                _log("orange", "[*] Waiting for fastboot device...");
                var fb = new Potato.Fastboot.Fastboot();
                bool found = false;
                for (int i = 0; i < 60; i++)
                {
                    try
                    {
                        string[] devs = Potato.Fastboot.Fastboot.GetDevices();
                        if (devs != null && devs.Length > 0) { found = true; break; }
                    }
                    catch (Exception ex) { _log("orange", "[!] device scan: " + ex.Message); }
                    Thread.Sleep(1000);
                }
                if (!found)
                {
                    result.Error = "fastboot device did not appear";
                    _log("red", "[x] Fastboot device did not appear - check testpoint/cable/driver, then retry.");
                    return result;
                }

                fb.Connect();
                _log("green", "[OK] Connected - reading device info...");
                _progress(80, "Reading device info");

                try { _log("white", "  - Serial    : " + fb.GetSerialNumber()); } catch { }

                var bsn = fb.Command("oem read_bsn");
                if (bsn != null && bsn.Status == Potato.Fastboot.Fastboot.Status.Okay)
                    _log("white", "  - Board ID  : " + bsn.Payload);

                var modelRes = fb.Command("oem get-product-model");
                if (modelRes != null) _log("white", "  - Model     : " + modelRes.Payload);

                var buildRes = fb.Command("oem get-build-number");
                if (buildRes != null && buildRes.Payload != null)
                    _log("white", "  - Build     : " + buildRes.Payload.Replace(":", ""));

                // FBLOCK must be unlocked; otherwise the wrong model's bootloader was used
                var fblock = fb.Command("oem lock-state info");
                string fpayload = fblock != null && fblock.Payload != null ? fblock.Payload : "";
                bool unlocked = Regex.IsMatch(fpayload, @"FB[\w: ]{1,}UNLOCKED");
                if (!unlocked)
                {
                    var bd = fb.Command("oem backdoor info");
                    string bpayload = bd != null && bd.Payload != null ? bd.Payload : "";
                    unlocked = Regex.IsMatch(bpayload, @"FB[\w: ]{1,}UNLOCKED");
                }
                _log(unlocked ? "green" : "orangered", "  - FBLOCK    : " + (unlocked ? "UNLOCKED" : "LOCKED"));
                if (!unlocked)
                {
                    result.Error = "FBLOCK is locked (wrong Kirin model?)";
                    _log("red", "[x] FBLOCK is locked - wrong Kirin model selected (pick the model matching the phone).");
                    try { fb.Disconnect(); } catch { }
                    return result;
                }

                var oldKey = fb.Command("getvar:nve:WVLOCK");
                if (oldKey != null && oldKey.Payload != null)
                {
                    var m = Regex.Match(oldKey.Payload, @"[\w\d]{16}");
                    if (m.Success) _log("orange", "  - Current WVLOCK key: " + m.Value);
                }

                // 4) new code + NVME writes
                _progress(88, "Writing unlock data");
                string code = GenerateUnlockCode();
                _log("cyan", "[*] New unlock code: " + code);

                if (!SetNvmeProp(fb, "FBLOCK", new byte[] { 1 }))
                {
                    _log("orange", "[!] FBLOCK set failed - trying the alternative (hwdog/backdoor)...");
                    try { fb.Command("oem hwdog certify set 1"); } catch { }
                    try { fb.Command("oem backdoor set 1"); } catch { }
                }

                if (!SetNvmeProp(fb, "WVLOCK", Encoding.ASCII.GetBytes(code)))
                {
                    result.Error = "could not write WVLOCK";
                    _log("red", "[x] Could not write WVLOCK - unlock not completed.");
                    try { fb.Disconnect(); } catch { }
                    return result;
                }

                if (!SetNvmeProp(fb, "USRKEY", HashSha256(Encoding.ASCII.GetBytes(code))))
                {
                    result.Error = "could not write USRKEY";
                    _log("red", "[x] Could not write USRKEY - unlock not completed.");
                    try { fb.Disconnect(); } catch { }
                    return result;
                }

                // 5) reboot
                _progress(96, "Rebooting");
                _log("orange", "[*] Rebooting the phone...");
                try { fb.Command("reboot"); } catch { }
                try { fb.Disconnect(); } catch { }

                _progress(100, "Completed");
                _log("green", "[OK] Kirin bootloader unlock completed!");
                result.Ok = true;
                result.Code = code;
                return result;
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                result.Code = "";
                _log("red", "[x] Unlock error: " + ex.Message);
                _log("orange", "[i] Short the testpoint, reconnect and retry.");
                return result;
            }
        }

        // PotatoNV's SetNVMEProp: "getvar:nve:<prop>@" followed by the raw value bytes.
        private bool SetNvmeProp(Potato.Fastboot.Fastboot fb, string prop, byte[] value)
        {
            _log("cyan", "[*] Writing " + prop + " (" + value.Length + " bytes)...");
            var cmd = new List<byte>();
            cmd.AddRange(Encoding.ASCII.GetBytes("getvar:nve:" + prop + "@"));
            cmd.AddRange(value);

            var res = fb.Command(cmd.ToArray());
            string payload = res != null && res.Payload != null ? res.Payload : "";
            _log("gray", "    -> " + payload);
            return payload.Contains("set nv ok");
        }

        private static string GenerateUnlockCode()
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            var rnd = new Random(Guid.NewGuid().GetHashCode());
            var sb = new StringBuilder();
            for (int i = 0; i < 16; i++) sb.Append(alphabet[rnd.Next(alphabet.Length)]);
            return sb.ToString();
        }

        private static byte[] HashSha256(byte[] data)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(data);
        }

        private static bool VerifySha1(string path, string expected)
        {
            try
            {
                using (var sha = SHA1.Create())
                using (var fs = File.OpenRead(path))
                {
                    byte[] h = sha.ComputeHash(fs);
                    var sb = new StringBuilder();
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    return string.Equals(sb.ToString(), expected, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }
    }
}

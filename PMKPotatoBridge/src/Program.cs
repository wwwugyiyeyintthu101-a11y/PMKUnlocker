// PMKPotatoBridge - command-line front end.
// Copyright (C) 2026 PMK
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see
// licenses/GPL-3.0.txt.
//
// Usage (called by PMKUnlocker.exe, but it works by hand too):
//
//     PMKPotatoBridge.exe unlock <request.json>
//
// The request file is written by the caller:
//
//     { "Port": "COM3", "Model": "kirin970",
//       "Images": [ { "Role": "fastboot", "Path": "C:\\bl\\fastboot.img",
//                     "Address": 4096, "Hash": "sha1..." } ] }
//
// Output is one record per line, flushed immediately, so the caller can stream it:
//
//     LOG|<colour>|<text>          colour: white, gray, cyan, green, orange, red, orangered
//     PROG|<0-100>|<caption>
//     RESULT|{"Ok":true,"Code":"ABCD...","Error":""}
//
// Exit code: 0 when the RESULT says Ok, 2 otherwise, 64 for a usage error. Nothing else is
// written to stdout, so the caller never has to filter this program's noise out of its log.

using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace PMKPotatoBridge
{
    internal static class Program
    {
        private const int ExitOk = 0;
        private const int ExitFailed = 2;
        private const int ExitUsage = 64;

        private static TextWriter? _out;

        private static int Main(string[] args)
        {
            _out = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            Console.SetOut(_out);

            if (args.Length == 0 || args[0] == "--help" || args[0] == "-h" || args[0] == "/?")
            {
                Console.WriteLine("PMKPotatoBridge " + (typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0") + " (GPL-3.0)");
                Console.WriteLine("usage: PMKPotatoBridge.exe unlock <request.json>");
                return args.Length == 0 ? ExitUsage : ExitOk;
            }

            if (args[0] == "--version")
            {
                Console.WriteLine(typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0");
                return ExitOk;
            }

            if (!string.Equals(args[0], "unlock", StringComparison.OrdinalIgnoreCase) || args.Length < 2)
            {
                Emit("RESULT", JsonSerializer.Serialize(new UnlockResult { Ok = false, Error = "usage: PMKPotatoBridge.exe unlock <request.json>" }));
                return ExitUsage;
            }

            UnlockRequest? request = null;
            try
            {
                string json = File.ReadAllText(args[1], Encoding.UTF8);
                request = JsonSerializer.Deserialize<UnlockRequest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (Exception ex)
            {
                Emit("RESULT", JsonSerializer.Serialize(new UnlockResult { Ok = false, Error = "cannot read the request: " + ex.Message }));
                return ExitFailed;
            }

            UnlockResult result;
            try
            {
                var unlock = new KirinUnlock(Log, Progress);
                result = unlock.Run(request!);
            }
            catch (Exception ex)
            {
                result = new UnlockResult { Ok = false, Error = ex.Message };
            }

            Emit("RESULT", JsonSerializer.Serialize(result));
            return result.Ok ? ExitOk : ExitFailed;
        }

        private static void Log(string colour, string text)
        {
            Emit("LOG", (string.IsNullOrEmpty(colour) ? "white" : colour) + "|" + Clean(text));
        }

        private static void Progress(int percent, string caption)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            Emit("PROG", percent.ToString() + "|" + Clean(caption));
        }

        private static void Emit(string kind, string payload)
        {
            _out?.WriteLine(kind + "|" + payload);
        }

        private static string Clean(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            // Newlines would break the one-record-per-line protocol; '|' is left alone because the
            // caller splits only the first two fields (kind, colour) and keeps the rest verbatim.
            return text!.Replace("\r", " ").Replace("\n", " ");
        }
    }
}

#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PMKUnlocker
{
    // Root 1 (GhostLock) needs a GLK1 profile whose release matches the phone exactly. Profiles ship for the
    // kernels we could verify; a shop that meets a new build can assemble one here from the phone's own
    // kallsyms/BTF (root) or from a vmlinux / System.map / BTF dump, using a same-family profile as template.
    // Everything derived and everything inherited is listed before a single byte is written, and the result is
    // recorded as a local candidate — never as upstream-verified.
    public partial class Form1
    {
        private async Task<bool> ShowGlk1ProfileMakerAsync(string exploitsRoot, bool phoneReadable, string phoneKernel)
        {
            string profilesDir = Path.Combine(exploitsRoot, "profiles");
            bool dark = !lightTheme;
            Color formBg = dark ? Color.FromArgb(18, 20, 24) : Color.FromArgb(222, 228, 240);
            Color fieldBg = dark ? Color.FromArgb(26, 29, 35) : Color.White;
            Color fieldFg = dark ? Color.Gainsboro : Color.FromArgb(35, 38, 48);
            Color titleC = dark ? Color.FromArgb(34, 211, 238) : Color.FromArgb(8, 145, 178);
            Color hintC = dark ? Color.FromArgb(150, 165, 185) : Color.FromArgb(70, 80, 95);
            Color okBg = dark ? Color.FromArgb(34, 211, 238) : Color.FromArgb(8, 145, 178);
            Color cancelBg = dark ? Color.FromArgb(60, 66, 76) : Color.FromArgb(150, 158, 170);

            var releases = new List<string>();
            var templates = new List<Glk1Profile>();
            try
            {
                if (Directory.Exists(profilesDir))
                {
                    foreach (string file in Directory.GetFiles(profilesDir, "*.bin").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    {
                        try
                        {
                            Glk1Profile p = Glk1Profile.Parse(File.ReadAllBytes(file));
                            releases.Add(p.Release);
                            templates.Add(p);
                        }
                        catch (Exception) { /* corrupt file — skip, never block the maker */ }
                    }
                }
            }
            catch (Exception) { /* listing failed — the maker still opens with no template */ }

            using var dlg = new Form
            {
                Text = "PMK Unlocker — GLK1 Profile Maker (Root 1)",
                ClientSize = new Size(760, 590),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                BackColor = formBg,
                ForeColor = fieldFg,
                Font = new Font("Segoe UI", 9.5f)
            };

            var title = new Label
            {
                Left = 16, Top = 12, Width = 730,
                Text = "🧩  GLK1 Profile Maker — Root 1 (GhostLock) profile အသစ်ထုတ်",
                ForeColor = titleC,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold)
            };
            var hint = new Label
            {
                Left = 16, Top = 38, Width = 730, Height = 38,
                Text = "kernel တစ်ခုစီအတွက် exact profile လိုတယ်။ ဖုန်းရဲ့ kernel / System.map / vmlinux / BTF ပေးပြီး" + Environment.NewLine +
                       "symbol offset တွေကို ဒီ build ကနေ တွက်မယ် — မတွက်နိုင်တာကို base profile ကနေ ယူပြီး အားလုံး ပြမယ် (local candidate သာ)",
                ForeColor = hintC,
                Font = new Font("Segoe UI", 8.5f)
            };

            Label FieldLabel(string text, int top) => new Label
            {
                Left = 16, Top = top + 3, Width = 186, Height = 20,
                Text = text,
                ForeColor = hintC,
                Font = new Font("Segoe UI", 8.5f)
            };

            var release = new TextBox
            {
                Left = 206, Top = 86, Width = 400,
                BackColor = fieldBg, ForeColor = fieldFg, BorderStyle = BorderStyle.FixedSingle,
                Text = phoneKernel ?? ""
            };
            var readPhone = new Button
            {
                Text = "📱 ဖုန်းက kernel",
                Left = 614, Top = 84, Width = 130, Height = 24,
                FlatStyle = FlatStyle.Flat, BackColor = cancelBg, ForeColor = Color.White,
                Enabled = phoneReadable
            };
            readPhone.FlatAppearance.BorderSize = 0;

            var baseCombo = new ComboBox
            {
                Left = 206, Top = 118, Width = 538,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = fieldBg, ForeColor = fieldFg, FlatStyle = FlatStyle.Flat
            };
            for (int i = 0; i < releases.Count; i++)
                baseCombo.Items.Add("v" + templates[i].Format.ToString(CultureInfo.InvariantCulture) + "  ·  " + releases[i]);
            if (baseCombo.Items.Count > 0)
            {
                // Start on the template that already matches the target family — a 5.15 phone should not open
                // on a 5.10 table and inherit its struct layout by accident.
                int preferred = -1;
                string wanted = Glk1ProfileMaker.Family(phoneKernel ?? "");
                for (int i = 0; i < releases.Count && preferred < 0; i++)
                    if (templates[i].Format >= 2 && wanted.Length > 0 && Glk1ProfileMaker.Family(releases[i]) == wanted)
                        preferred = i;
                for (int i = 0; i < releases.Count && preferred < 0; i++)
                    if (templates[i].Format >= 3) preferred = i;
                baseCombo.SelectedIndex = preferred >= 0 ? preferred : 0;
            }

            var symbolsPath = new TextBox
            {
                Left = 206, Top = 150, Width = 400,
                BackColor = fieldBg, ForeColor = fieldFg, BorderStyle = BorderStyle.FixedSingle
            };
            var browseSymbols = new Button
            {
                Text = "📂 ရွေး", Left = 614, Top = 148, Width = 130, Height = 24,
                FlatStyle = FlatStyle.Flat, BackColor = cancelBg, ForeColor = Color.White
            };
            browseSymbols.FlatAppearance.BorderSize = 0;

            var btfPath = new TextBox
            {
                Left = 206, Top = 182, Width = 400,
                BackColor = fieldBg, ForeColor = fieldFg, BorderStyle = BorderStyle.FixedSingle
            };
            var browseBtf = new Button
            {
                Text = "📂 ရွေး", Left = 614, Top = 180, Width = 130, Height = 24,
                FlatStyle = FlatStyle.Flat, BackColor = cancelBg, ForeColor = Color.White
            };
            browseBtf.FlatAppearance.BorderSize = 0;

            var fromPhone = new CheckBox
            {
                Left = 206, Top = 210, Width = 400, Height = 22,
                Text = "☎ ဖုန်းပေါ်က root ကနေ ဖတ်မယ် (kallsyms + /sys/kernel/btf/vmlinux)",
                ForeColor = fieldFg,
                Enabled = phoneReadable
            };

            var log = new TextBox
            {
                Left = 16, Top = 240, Width = 728, Height = 300,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = dark ? Color.FromArgb(12, 14, 18) : Color.FromArgb(250, 251, 253),
                ForeColor = dark ? Color.FromArgb(190, 220, 235) : Color.FromArgb(35, 38, 48),
                Font = new Font("Consolas", 8.5f),
                BorderStyle = BorderStyle.FixedSingle
            };

            var build = new Button
            {
                Text = "🔨  Build & Save", Left = 470, Top = 548, Width = 170, Height = 32,
                FlatStyle = FlatStyle.Flat, BackColor = okBg, ForeColor = Color.White
            };
            build.FlatAppearance.BorderSize = 0;
            var close = new Button
            {
                Text = "✕  ပိတ်", Left = 650, Top = 548, Width = 94, Height = 32,
                FlatStyle = FlatStyle.Flat, BackColor = cancelBg, ForeColor = Color.White,
                DialogResult = DialogResult.Cancel
            };
            close.FlatAppearance.BorderSize = 0;

            dlg.Controls.AddRange(new Control[]
            {
                title, hint, FieldLabel("Target kernel (uname -r)", 86), release, readPhone,
                FieldLabel("Base profile (template)", 118), baseCombo,
                FieldLabel("Symbols: System.map / vmlinux", 150), symbolsPath, browseSymbols,
                FieldLabel("BTF: vmlinux / .BTF / blob", 182), btfPath, browseBtf,
                fromPhone, log, build, close
            });
            dlg.CancelButton = close;

            bool created = false;
            void Say(string text)
            {
                log.AppendText(text + Environment.NewLine);
            }

            Say("[i] base profile " + releases.Count + " ခု တွေ့တယ် — target kernel ရဲ့ symbols ပေးပြီး 🔨 Build & Save နှိပ်ပါ။");
            Say("[i] BTF မပေးရင် task_struct layout ကို base profile ကနေ ယူမယ် — log မှာ ⚠ နဲ့ တစ်ကြောင်းချင်း ပြမယ်။");

            readPhone.Click += async (s2, e2) =>
            {
                readPhone.Enabled = false;
                try
                {
                    string kernel = (await AdbRunAsync("shell uname -r", 10000)).Trim();
                    if (kernel.Length == 0) { Say("[!] ဖုန်းဆီက kernel မရဘူး — ADB ချိတ်ထားလား"); return; }
                    release.Text = kernel;
                    Say("[i] phone kernel: " + kernel);
                }
                finally { readPhone.Enabled = true; }
            };

            browseSymbols.Click += (s2, e2) =>
            {
                using var pick = new OpenFileDialog
                {
                    Title = "System.map သို့မဟုတ် vmlinux ရွေးပါ",
                    Filter = "Kernel symbols (*.map;vmlinux*;*.txt;*)|*.map;vmlinux*;*.txt;*|All files (*.*)|*.*"
                };
                if (pick.ShowDialog(dlg) == DialogResult.OK) symbolsPath.Text = pick.FileName;
            };
            browseBtf.Click += (s2, e2) =>
            {
                using var pick = new OpenFileDialog
                {
                    Title = "BTF ရွေးပါ (vmlinux, .BTF, /sys/kernel/btf/vmlinux dump)",
                    Filter = "BTF (*.btf;vmlinux*;*)|*.btf;vmlinux*;*|All files (*.*)|*.*"
                };
                if (pick.ShowDialog(dlg) == DialogResult.OK) btfPath.Text = pick.FileName;
            };

            build.Click += async (s2, e2) =>
            {
                build.Enabled = false;
                log.Clear();
                try
                {
                    int index = baseCombo.SelectedIndex;
                    if (index < 0 || index >= templates.Count)
                    {
                        Say("[!] base profile မရှိဘူး — exploits\\profiles\\ မှာ .bin တစ်ခု ထည့်ပါ");
                        return;
                    }
                    string target = release.Text.Trim();
                    if (!Glk1Profile.IsUsableRelease(target))
                    {
                        Say("[!] target kernel မှားနေတယ် — uname -r အတိအကျ ထည့်ပါ");
                        return;
                    }

                    string baseRelease = templates[index].Release;
                    string targetFamily = Glk1ProfileMaker.Family(target);
                    string baseFamily = Glk1ProfileMaker.Family(baseRelease);
                    Say("[i] target : " + target);
                    Say("[i] base   : " + baseRelease + "  (v" + templates[index].Format.ToString(CultureInfo.InvariantCulture) + ")");
                    if (targetFamily.Length > 0 && baseFamily.Length > 0 && targetFamily != baseFamily)
                        Say("[!] base family " + baseFamily + " ≠ target " + targetFamily + " — struct layout မတူနိုင်ဘူး");

                    Glk1Symbols symbols = null;
                    string symbolError = "";
                    if (symbolsPath.Text.Trim().Length > 0)
                    {
                        Glk1Symbols.TryLoad(symbolsPath.Text.Trim(), out symbols, out symbolError);
                        if (symbols == null) Say("[!] symbols: " + symbolError);
                    }
                    else if (fromPhone.Checked)
                    {
                        Say("[i] ဖုန်းဆီက /proc/kallsyms ဖတ်နေတယ်…");
                        string text = await AdbRunAsync("shell cat /proc/kallsyms", 120000);
                        if (!Glk1Symbols.TryParseText(text, out symbols, out symbolError))
                        {
                            string rooted = await AdbRunAsync("shell su -c \"cat /proc/kallsyms\"", 120000);
                            if (!Glk1Symbols.TryParseText(rooted, out symbols, out symbolError))
                                Say("[!] kallsyms: " + symbolError + " — root ရှိတဲ့ ဖုန်း ဒါမှမဟုတ် System.map ပေးပါ");
                        }
                    }
                    else
                    {
                        Say("[!] symbols မပေးထားဘူး — System.map / vmlinux ရွေးပြီး ဒါမှမဟုတ် ဖုန်းကနေ ဖတ်ပါ");
                        return;
                    }
                    if (symbols == null) return;
                    Say("[i] symbols: " + symbols.Addresses.Count.ToString(CultureInfo.InvariantCulture) +
                        " · text base 0x" + symbols.ResolveTextBase().ToString("x", CultureInfo.InvariantCulture) +
                        (symbols.Source.Length > 0 ? "  (" + Path.GetFileName(symbols.Source) + ")" : ""));

                    Glk1StructOffsets structs = null;
                    string btfError = "";
                    if (btfPath.Text.Trim().Length > 0)
                    {
                        byte[] blob = null;
                        try { blob = File.ReadAllBytes(btfPath.Text.Trim()); }
                        catch (Exception ex) { Say("[!] BTF: " + ex.Message); }
                        if (blob != null)
                        {
                            // Three shapes reach this box: a bare BTF blob, a vmlinux ELF with .BTF, or a raw
                            // kernel image with the blob embedded. Try each before falling back to the template.
                            if (Glk1Btf.TryParse(blob, out structs, out btfError))
                                Say("[i] BTF: bare blob · " + blob.Length.ToString(CultureInfo.InvariantCulture) + " bytes");
                            else if (Glk1Symbols.TryParseElf(blob, out Glk1Symbols withBtf, out _) && withBtf.Btf != null &&
                                     Glk1Btf.TryParse(withBtf.Btf, out structs, out btfError))
                                Say("[i] BTF: vmlinux .BTF section");
                            else if (Glk1Btf.TryFindBlob(blob, out byte[] found, out string findError) &&
                                     Glk1Btf.TryParse(found, out structs, out btfError))
                                Say("[i] BTF: blob scanned out of the file");
                            else
                                Say("[!] BTF: " + (btfError.Length > 0 ? btfError : findError) +
                                    " — struct offsets ကို base profile ကနေ ယူမယ်");
                        }
                    }
                    else if (symbols.Btf != null)
                    {
                        if (Glk1Btf.TryParse(symbols.Btf, out structs, out btfError))
                            Say("[i] BTF: vmlinux .BTF section");
                        else
                            Say("[!] BTF: " + btfError);
                    }
                    else if (fromPhone.Checked && symbolsPath.Text.Trim().Length == 0)
                    {
                        Say("[i] /sys/kernel/btf/vmlinux ဖတ်နေတယ်…");
                        byte[] blob = await ReadPhoneFileAsync("/sys/kernel/btf/vmlinux", 180000);
                        if (blob == null || blob.Length == 0) Say("[i] BTF မရဘူး (GKI မဟုတ်တဲ့ kernel) — base profile ကနေ ယူမယ်");
                        else if (!Glk1Btf.TryParse(blob, out structs, out btfError)) Say("[!] BTF: " + btfError);
                        else Say("[i] BTF: /sys/kernel/btf/vmlinux · " + blob.Length.ToString(CultureInfo.InvariantCulture) + " bytes");
                    }

                    Glk1MakeResult made = Glk1ProfileMaker.Build(new Glk1MakeRequest
                    {
                        Template = templates[index],
                        Release = target,
                        Symbols = symbols,
                        Structs = structs
                    });
                    foreach (string d in made.Derived) Say("  + " + d);
                    foreach (string i2 in made.Inherited) Say("  ~ " + i2);
                    foreach (string w in made.Warnings) Say("  ⚠ " + w);
                    if (!made.Ok)
                    {
                        Say("[!] " + made.Error);
                        return;
                    }

                    string path = Glk1ProfileMaker.ProfilePath(profilesDir, target);
                    if (File.Exists(path) &&
                        ConfirmDialog.Show("profile ရှိပြီးသား — အစားထိုးမလား?" + Environment.NewLine + Environment.NewLine + path,
                            "GLK1 Profile Maker", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    {
                        Say("[i] မရေးဘူး — ရှိပြီးသား profile ကို မထိဘူး");
                        return;
                    }

                    Directory.CreateDirectory(profilesDir);
                    byte[] bytes = made.Profile.ToBytes();
                    File.WriteAllBytes(path, bytes);
                    byte[] written = File.ReadAllBytes(path);
                    if (!Glk1Profile.TryParse(written, out Glk1Profile check, out string readBack) ||
                        !written.SequenceEqual(bytes) || check.Release != target)
                    {
                        Say("[!] ရေးပြီးတာနဲ့ ပြန်ဖတ်တာ မကိုက်ဘူး — " + readBack);
                        return;
                    }

                    created = true;
                    Say("");
                    Say("✓ ရေးပြီး: " + path + "  (" + bytes.Length.ToString(CultureInfo.InvariantCulture) + " bytes, v" +
                        made.Profile.Format.ToString(CultureInfo.InvariantCulture) + ")");
                    Say("  " + made.Summary());
                    Say("[i] verified.txt ကို မထိဘူး → ဒီ profile က local candidate (upstream-verified မဟုတ်)");
                    Log("[GLK1] profile created: " + target + " → " + path, Color.LightGreen);
                    Log("[GLK1] " + made.Summary(), Color.Gray);
                    build.Text = "✓  Saved";
                }
                catch (Exception ex)
                {
                    Say("[!] " + ex.Message);
                    Log("[GLK1] profile maker failed: " + ex.Message, Color.OrangeRed);
                }
                finally { build.Enabled = true; }
            };

            dlg.ShowDialog(this);
            return created;
        }

        /// <summary>Binary-safe read from the phone (BTF blobs are not text): adb exec-out into a local buffer.</summary>
        private async Task<byte[]> ReadPhoneFileAsync(string remotePath, int timeoutMs)
        {
            try
            {
                string bound = await BindDeviceArgumentsAsync("adb.exe", "exec-out cat " + remotePath);
                string adb = ResolveToolPath("adb.exe");
                var info = new ProcessStartInfo(adb, bound)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var process = new Process { StartInfo = info };
                if (!process.Start()) return null;
                using var buffer = new MemoryStream();
                Task copy = process.StandardOutput.BaseStream.CopyToAsync(buffer);
                Task<string> error = process.StandardError.ReadToEndAsync();
                Task wait = process.WaitForExitAsync();
                Task done = await Task.WhenAny(Task.WhenAll(copy, error, wait), Task.Delay(timeoutMs));
                if (done != wait && !process.HasExited)
                {
                    try { process.Kill(true); } catch (Exception) { }
                    return null;
                }
                return buffer.ToArray();
            }
            catch (Exception ex)
            {
                Log("[GLK1] phone read failed: " + ex.Message, Color.Orange);
                return null;
            }
        }
    }
}
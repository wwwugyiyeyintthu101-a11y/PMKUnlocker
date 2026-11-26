#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using PMKUnlocker.Qualcomm;
using PMKUnlocker.Spreadtrum;

namespace PMKUnlocker
{
    public partial class Form1
    {
        private string spdPacExtractedFrom = "";

        private string FindSpdDump()
        {
            string configured = ShopServices.FindTool(Application.StartupPath, "spd_dump.exe");
            if (!string.IsNullOrEmpty(configured)) return configured;
            string sprd = Path.Combine(Application.StartupPath, "spd", "sprd", "spd_dump.exe");
            if (File.Exists(sprd))
            {
                ToolIntegrity.Verify(sprd);
                return sprd;
            }
            return "spd_dump";
        }

        // PAC ကို ကိုယ်တိုင် ဖြည်တယ် — external unpac.exe မလိုတော့ပါ (session တစ်ခုအတွင်း cache)
        private async Task<bool> EnsurePacExtractedAsync()
        {
            if (string.IsNullOrEmpty(spdFirmwareFile) || !File.Exists(spdFirmwareFile))
            {
                ConfirmDialog.Show("PAC firmware ဖိုင် မရွေးရသေးပါ — 📂 PAC နဲ့ အရင် ရွေးပါ။", "PAC",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (!string.IsNullOrEmpty(spdPacExtractedFrom) &&
                string.Equals(spdPacExtractedFrom, spdFirmwareFile, StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(spdExtractDir))
                return true;

            string dir = Path.Combine(Path.GetTempPath(),
                "pmk_spd_" + Path.GetFileNameWithoutExtension(spdFirmwareFile));
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { Log("[!] SPD extract dir create failed: " + ex.Message, Color.Red); }

            Log("[*] Extracting PAC: " + Path.GetFileName(spdFirmwareFile), Color.Cyan);
            Log("  • Size : " + (new FileInfo(spdFirmwareFile).Length / (1024.0 * 1024.0)).ToString("F1") + " MB", Color.White);

            // Built-in reader (src/Spreadtrum/PacExtractor.cs) — no external tool, no elevation.
            int partitions = 0;
            bool ok = await Task.Run(() =>
            {
                try
                {
                    var parts = PacExtractor.Extract(spdFirmwareFile, dir, line => Log(line, Color.White));
                    partitions = parts.Count;
                    return true;
                }
                catch (Exception ex)
                {
                    Log("[x] PAC extract failed: " + ex.Message, Color.Red);
                    Log("[!] If this PAC came from an unusual vendor tool, extract it with the vendor's own tool and flash the folder instead.", Color.Orange);
                    return false;
                }
            });
            if (!ok) return false;

            spdExtractDir = dir;
            spdPacExtractedFrom = spdFirmwareFile;
            Log("[OK] PAC extracted: " + partitions + " partitions -> " + dir, Color.LightGreen);
            CacheExtractedFdl();
            return true;
        }

        // FDL1/FDL2 ကို လူက မရွေးလည်း ရအောင် အလိုအလျောက် ရှာတယ် (အစီအစဉ်အတိုင်း):
        //   ၀။ Loader row မှာ ကိုယ်တိုင် ရွေးထားတာ  ၁။ PAC ဖြည်ထားတဲ့ folder
        //   ၂။ spd\loaders\<chip>\  ၃။ spd folder — pair တစ်ခုတည်းထဲက FDL1+FDL2 ကိုသာ။
        private bool TryLocateSpdFdl(out string fdl1, out string fdl2)
        {
            fdl1 = ""; fdl2 = "";

            // ၀။ SPD Loader row (user pick) — filename ထဲ fdl2 ပါရင် fdl2 အဖြစ်၊ မဟုတ်ရင် fdl1 override
            if (!string.IsNullOrEmpty(spdLoaderPath) && File.Exists(spdLoaderPath))
            {
                string ln = Path.GetFileName(spdLoaderPath).ToLowerInvariant();
                if (ln.Contains("fdl2")) fdl2 = spdLoaderPath;
                else fdl1 = spdLoaderPath;
            }

            // ၁။ PAC ဖြည်ထားတာ ရှိရင် အရင်သုံးပါ (user pick ရှိရင် အဲဒါပဲ ကျန်)
            if (Directory.Exists(spdExtractDir))
            {
                foreach (string f in Directory.GetFiles(spdExtractDir))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (n.Contains("fdl1") && string.IsNullOrEmpty(fdl1)) fdl1 = f;
                    else if (n.Contains("fdl2") && string.IsNullOrEmpty(fdl2)) fdl2 = f;
                }
            }

            // ၂။ PAC မရှိပါက spd/loaders folder ထဲက FDL များကို အလိုအလျောက် ရှာဖွေပါ
            if (string.IsNullOrEmpty(fdl1) || string.IsNullOrEmpty(fdl2))
            {
                string loadersRoot = Path.Combine(Application.StartupPath, "spd", "loaders");
                if (Directory.Exists(loadersRoot))
                {
                    // ရွေးထားတဲ့ chipset ကို loader folder နဲ့ တိုက်စစ်ပါ (SpdModelMatchesLoader နဲ့ တူညီစွာ)
                    string selModel = _spdSelectedModel.Trim();
                    string matchedDir = "";

                    if (!string.IsNullOrEmpty(selModel))
                    {
                        foreach (string dir in Directory.GetDirectories(loadersRoot))
                        {
                            string dn = Path.GetFileName(dir).ToLowerInvariant();
                            int u = dn.IndexOf('_');
                            string chip = new string((u > 0 ? dn.Substring(0, u) : dn)
                                .Where(c => char.IsLetterOrDigit(c)).ToArray());
                            if (chip.Length > 0 && SpdModelMatchesLoader(selModel, new List<string> { chip }))
                            {
                                matchedDir = dir;
                                break;
                            }
                        }
                    }

                    // တိုက်မတွေ့ရင် ပထမဆုံး folder ကို သုံး
                    if (string.IsNullOrEmpty(matchedDir))
                    {
                        var dirs = Directory.GetDirectories(loadersRoot);
                        if (dirs.Length > 0)
                        {
                            matchedDir = dirs[0];
                            if (!string.IsNullOrEmpty(selModel))
                                Log("[!] Chipset without FDL loader: " + selModel +
                                    " — fallback " + Path.GetFileName(matchedDir) + " may be wrong", Color.Orange);
                        }
                    }

                    // folder တစ်ခုတည်းက fdl1+fdl2 နှစ်ခုလုံး ရှိမှ ယူပါ — တစ်ဝက်ကို တခြား chipset
                    // folder ကနေ ဖြည့်တာ မလုပ်တော့ပါ (မတူတဲ့ pair = SPD ဖုန်း brick)
                    FdlPair pair = !string.IsNullOrEmpty(matchedDir) ? SpdLoaderPair.FromFolder(matchedDir) : null;
                    if (pair == null)
                    {
                        List<string> others = Directory.GetDirectories(loadersRoot)
                            .Where(d => !string.Equals(d, matchedDir, StringComparison.OrdinalIgnoreCase))
                            .ToList();
                        pair = SpdLoaderPair.FirstFromFolders(others);
                        if (pair != null && !string.IsNullOrEmpty(matchedDir))
                            Log("[!] No complete FDL pair in " + Path.GetFileName(matchedDir) +
                                " — using " + Path.GetFileName(pair.Folder), Color.Orange);
                    }
                    if (pair != null)
                    {
                        if (string.IsNullOrEmpty(fdl1)) fdl1 = pair.Fdl1;
                        if (string.IsNullOrEmpty(fdl2)) fdl2 = pair.Fdl2;
                    }
                }
            }

            // ၃။ တိုက်ရိုက် spd folder ထဲတွင် ရှိနေပါက ထပ်မံရှာဖွေပါ (folder တစ်ခုတည်းက pair ကိုသာ)
            if (string.IsNullOrEmpty(fdl1) || string.IsNullOrEmpty(fdl2))
            {
                string spdDir = Path.Combine(Application.StartupPath, "spd");
                if (Directory.Exists(spdDir))
                {
                    FdlPair pair = SpdLoaderPair.FromFolder(spdDir) ??
                        SpdLoaderPair.FirstFromFolders(Directory.GetDirectories(spdDir)
                            .Where(d => !string.Equals(Path.GetFileName(d), "loaders", StringComparison.OrdinalIgnoreCase)));
                    if (pair != null)
                    {
                        if (string.IsNullOrEmpty(fdl1)) fdl1 = pair.Fdl1;
                        if (string.IsNullOrEmpty(fdl2)) fdl2 = pair.Fdl2;
                    }
                }
            }

            if (!string.IsNullOrEmpty(fdl1) && !string.IsNullOrEmpty(fdl2) && !SpdLoaderPair.SameFolder(fdl1, fdl2))
                Log("[!] FDL1 and FDL2 come from different folders (" + Path.GetFileName(fdl1) + " + " +
                    Path.GetFileName(fdl2) + ") — a mismatched pair bricks an SPD phone", Color.Orange);

            return !string.IsNullOrEmpty(fdl1) && !string.IsNullOrEmpty(fdl2);
        }

        private bool TryBuildSpdFdlPrefix(out string prefix)
        {
            prefix = "";
            if (!TryLocateSpdFdl(out string fdl1, out string fdl2))
            {
                Log("[x] FDL1/FDL2 loader မရှိသေးပါ။", Color.Red);
                return false;
            }

            ToolIntegrity.Verify(fdl1);
            ToolIntegrity.Verify(fdl2);
            string a1 = Environment.GetEnvironmentVariable("PMK_SPD_FDL1_ADDR") ?? "0x5000";
            string a2 = Environment.GetEnvironmentVariable("PMK_SPD_FDL2_ADDR") ?? "0x9efffe00";
            prefix = "--wait 300 fdl \"" + fdl1 + "\" " + a1 + " fdl \"" + fdl2 + "\" " + a2 + " exec";
            return true;
        }

        // FDL1/FDL2 ကို လူက မရွေးရအောင် အစီအစဉ်လိုက် ယူတယ်: cache → vendor folder (auto) → PAC → vendor folder (folder ရွေး)။
        // တစ်ခါ ရပြီးရင် spd\loaders\<chip>\ ထဲ သိမ်းထားတာမို့ နောက် FRP/Flash ကို PAC မရွေးဘဲ တိုက်ရိုက် နှိပ်လို့ ရတယ်။
        private async Task<bool> EnsureSpdFdlReadyAsync()
        {
            if (TryLocateSpdFdl(out _, out _)) return true;

            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
                await EnsurePacExtractedAsync();
            if (TryLocateSpdFdl(out string f1, out string f2))
            {
                Log("[i] Auto FDL: " + Path.GetFileName(f1) + " + " + Path.GetFileName(f2), Color.Gray);
                CacheExtractedFdl();
                return true;
            }

            // ဒီ PC မှာ ရှိပြီးသား ResearchDownload / Spreadtrum folder ကို တိတ်တဆိတ် ရှာ (folder မရွေးခိုင်း)
            string auto = SpdLoaderStore.AutoImport(Application.StartupPath, _spdSelectedModel) ?? "";
            if (!string.IsNullOrEmpty(auto) && TryLocateSpdFdl(out f1, out f2))
            {
                Log("[i] FDL imported from vendor tool: " + auto, Color.Gray);
                return true;
            }

            bool pickPac = ConfirmDialog.Show(
                "FDL1/FDL2 loader မရှိသေးပါ။\n\n" +
                "Yes  = 📂 PAC ဖိုင်ရွေး (PAC ထဲက FDL ကို ထုတ်ပြီး သိမ်းထားမယ်)\n" +
                "No   = 📁 ResearchDownload/vendor folder ရွေး (FDL1/FDL2 ကို copy ပြီး သိမ်းထားမယ်)\n\n" +
                "တစ်ခါ သိမ်းပြီးရင် နောက်ပိုင်း FRP/Flash ကို PAC မရွေးဘဲ တိုက်ရိုက် နှိပ်လို့ ရပါမယ်။\n\n" +
                "No FDL1/FDL2 cached yet. Yes = pick a PAC (loaders are extracted and cached); " +
                "No = point at the vendor tool folder (loaders are copied and cached). After that, FRP/flash " +
                "needs no PAC and no manual pick.",
                "FDL loader", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

            if (pickPac)
            {
                if (!await PickSpdPacAsync()) return false;
                CacheExtractedFdl();
            }
            else
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog
                {
                    Description = "FDL1/FDL2 ပါတဲ့ folder ရွေးပါ (ဥပမာ ResearchDownload\\Bin)"
                })
                {
                    if (fbd.ShowDialog() != DialogResult.OK) return false;
                    string saved = SpdLoaderStore.TrySaveFromFolder(
                        Application.StartupPath, _spdSelectedModel, fbd.SelectedPath) ?? "";
                    if (string.IsNullOrEmpty(saved))
                    {
                        ConfirmDialog.Show(
                            "ရွေးထားတဲ့ folder ထဲမှာ FDL1 + FDL2 pair မတွေ့ပါ။\n" +
                            "FDL1 နဲ့ FDL2 နှစ်ခုလုံး ရှိတဲ့ folder တစ်ခုတည်းကို ရွေးပါ။\n\n" +
                            "That folder holds no complete FDL1 + FDL2 pair. Pick one folder that contains both files.",
                            "FDL loader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
                    Log("[i] FDL imported: " + saved, Color.Gray);
                }
            }

            if (TryLocateSpdFdl(out f1, out f2))
            {
                Log("[i] Auto FDL: " + Path.GetFileName(f1) + " + " + Path.GetFileName(f2), Color.Gray);
                return true;
            }
            Log("[x] FDL1/FDL2 မတွေ့ပါ — Loader row မှာ ကိုယ်တိုင် ရွေးပါ။", Color.Red);
            return false;
        }

        // PAC ထဲက FDL pair ကို spd\loaders\<chip>\ ထဲ သိမ်း — နောက်တစ်ခါ PAC မလိုတော့ပါ။
        private void CacheExtractedFdl()
        {
            if (string.IsNullOrEmpty(spdExtractDir) || !Directory.Exists(spdExtractDir)) return;
            FdlPair pair = SpdLoaderPair.FromFolder(spdExtractDir);
            if (pair == null) return;
            string saved = SpdLoaderStore.TrySavePair(Application.StartupPath, _spdSelectedModel, pair.Fdl1, pair.Fdl2);
            if (!string.IsNullOrEmpty(saved)) Log("[i] FDL cached: " + saved, Color.Gray);
        }

        // ဖြည်ထားတဲ့ folder ထဲက partition images (.bin/.img, FDL မဟုတ်တာ)
        private List<string> SpdImageFiles(out List<string> parts)
        {
            List<string> files = new List<string>();
            parts = new List<string>();
            try
            {
                if (!Directory.Exists(spdExtractDir)) return files;
                foreach (string f in Directory.GetFiles(spdExtractDir))
                {
                    string name = Path.GetFileName(f);
                    string low = name.ToLowerInvariant();
                    string ext = Path.GetExtension(low);
                    if (ext != ".bin" && ext != ".img") continue;
                    if (low.Contains("fdl1") || low.Contains("fdl2")) continue;
                    if (low.Contains("xml") || low.Contains("nvitem") || low.Contains("pac")) continue;
                    files.Add(f);
                    parts.Add(Path.GetFileNameWithoutExtension(name));
                }
            }
            catch { }
            return files;
        }

        private async void BtnSpdPickFirmware_Click(object sender, EventArgs e)
        {
            await PickSpdPacAsync();
        }

        // PAC ဖိုင်ကို ရွေးပြီး ဖြည်တယ်။ "📂 PAC" button နဲ့ FDL မရှိလို့ auto ရွေးခိုင်းတဲ့အခါ — နှစ်နေရာက ခေါ်တယ်။
        private async Task<bool> PickSpdPacAsync()
        {
            using (OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "Spreadtrum PAC (*.pac)|*.pac|All Files (*.*)|*.*",
                Title = "Spreadtrum PAC firmware ကို ရွေးပါ"
            })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return false;
                spdFirmwareFile = ofd.FileName;
                txtSpdFirmware.Text = spdFirmwareFile;
                spdPacExtractedFrom = ""; // cache reset

                ClearPartitionData(); // ဇယားဟောင်း ရှင်းထုတ်ခြင်း

                Log("========================================================", Color.FromArgb(0, 180, 255));
                Log("   SPREADTRUM PAC LOADED", Color.White);
                Log("========================================================", Color.FromArgb(0, 180, 255));
                Log("  • PAC  : " + Path.GetFileName(spdFirmwareFile), Color.Cyan);
                Log("  • Size : " + (new FileInfo(spdFirmwareFile).Length / (1024.0 * 1024.0)).ToString("F1") + " MB", Color.White);

                // PAC ဖိုင်ကို ဖြည်ပြီး Partition များကို ဇယားထဲ ထည့်သွင်းခြင်း
                if (await EnsurePacExtractedAsync())
                {
                    List<string> parts;
                    List<string> files = SpdImageFiles(out parts);
                    for (int i = 0; i < files.Count; i++)
                    {
                        long sz = new FileInfo(files[i]).Length;
                        AddPartitionRow(parts[i], "-", "0x" + sz.ToString("X"));
                    }
                    SetAllPartitionChecks(true);
                    Log("  • Partitions : " + parts.Count + " partitions loaded into list", Color.LightGreen);
                    return true;
                }
                return false;
            }
        }

        private async void BtnSpdDirectFlash_Click(object sender, EventArgs e)
        {
            await RunFlashWorkflowAsync(BtnSpdDirectFlashAsync);
        }

        private async Task BtnSpdDirectFlashAsync()
        {
            // spd_dump reports no per-file percent, so the flow itself is the progress: extracting and validating
            // the PAC package is the first half, the one flash session is the second — 0 → 50 → 100, honestly.
            BeginAggregateProgress(2, "Preparing PAC images");
            if (!await EnsurePacExtractedAsync()) { EndAggregateProgress(false, "PAC extract failed"); return; }
            if (!await EnsureSpdFdlReadyAsync()) { EndAggregateProgress(false, "FDL loader missing"); return; }

            string spd = FindSpdDump();
            List<string> parts;
            List<string> files = SpdImageFiles(out parts);
            if (files.Count == 0)
            {
                EndAggregateProgress(false, "No images in the extracted folder");
                ConfirmDialog.Show("ဖြည်ထားတဲ့ folder ထဲမှာ partition image (.bin/.img) မတွေ့ပါ။", "SPD",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string plan = "";
            for (int i = 0; i < files.Count && i < 20; i++)
                plan += "• " + parts[i].PadRight(16) + " <- " + Path.GetFileName(files[i]) + "\n";
            if (files.Count > 20) plan += "• ... (" + (files.Count - 20) + " more)\n";

            if (ConfirmDialog.Show("spd_dump (CLI) နဲ့ PAC flash လုပ်မလား?\n\n" + plan + "\n" +
                                "• ဖုန်းကို Download/FDL mode မှာ ထားပါ\n" +
                                "• ဖုန်းပိုင်ရှင် ခွင့်ပြုချက် ရှိမှ လုပ်ပါ\n\nဆက်လုပ်မလား?",
                    "Confirm PAC Flash", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                EndAggregateProgress(false, "Cancelled");
                return;
            }

            if (!TryBuildSpdFdlPrefix(out string args)) { EndAggregateProgress(false, "FDL loader missing"); return; }
            for (int i = 0; i < files.Count; i++)
                args += " w " + parts[i] + " \"" + files[i] + "\"";
            args += " reset";

            AggregateStep(1, "Flashing " + files.Count + " image(s)");
            bool ok = await ExecuteCommandCleanAsync(spd, args, "Spreadtrum PAC Flash (spd_dump)", false, true);
            EndAggregateProgress(ok, ok ? "Completed" : "Failed");
        }

        private async void BtnSpdReadGpt_Click(object sender, EventArgs e)
        {
            // အကယ်၍ PAC ရွေးထားခဲ့ရင်တော့ Auto ဖြည်ပေးမည်
            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
            {
                await EnsurePacExtractedAsync();
                if (!await EnsureSpdFdlReadyAsync()) return;
            }

            string spd = FindSpdDump();
            ClearPartitionData(); // Partition ဇယားဟောင်း ရှင်းထုတ်ခြင်း

            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("   SPREADTRUM / UNISOC - READ GPT PARTITIONS", Color.White);
            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("[*] Waiting for device... (Power off, hold Vol- or Vol+ and connect USB)", Color.Orange);

            // spd_dump p (print partition list) ခေါ်ယူခြင်း
            if (!TryBuildSpdFdlPrefix(out string prefix)) return;
            bool ok = await ExecuteCommandCleanAsync(spd, prefix + " p", "SPD - Partition List", false, true);

            if (ok)
            {
                Log("[OK] Read GPT Completed Successfully!", Color.LightGreen);
            }
        }

        private async void BtnSpdReadPart_Click(object sender, EventArgs e)
        {
            // PAC ရှိရင် Auto ဖြည်မည်၊ မရှိရင် Built-in FDL သုံးမည်
            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
                await EnsurePacExtractedAsync();

            if (!await EnsureSpdFdlReadyAsync()) return;

            string spd = FindSpdDump();

            // Partition ဇယားထဲက ရွေးထားရင် ၎င်းနာမည်ကို ယူမည်၊ မရွေးထားရင် ရိုက်ထည့်ခိုင်းမည်
            string part = "";
            if (dgvPartitions.SelectedRows.Count > 0 && dgvPartitions.SelectedRows[0].Cells["colName"].Value != null)
                part = dgvPartitions.SelectedRows[0].Cells["colName"].Value.ToString();
            else
                part = PromptInput("Read Partition", "ဖတ်ယူမည့် Partition နာမည် ရိုက်ပါ (ဥပမာ boot, persist, nvitem)");

            if (string.IsNullOrWhiteSpace(part)) return;
            if (!IsValidPartitionName(part))
            {
                Log("[x] Invalid partition name - allowed: a-z, 0-9, _ , -", Color.Red);
                return;
            }

            using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "Partition dump သိမ်းမည့် folder ရွေးပါ" })
            {
                if (fbd.ShowDialog() != DialogResult.OK) return;

                Log($"[*] Reading Partition [{part.Trim()}] -> Saving to {fbd.SelectedPath}...", Color.Cyan);
                if (!TryBuildSpdFdlPrefix(out string prefix)) return;
                string args = prefix + " path \"" + fbd.SelectedPath + "\" r " + part.Trim();

                bool ok = await ExecuteCommandCleanAsync(spd, args, "SPD - Read [" + part.Trim() + "]", false, true);
                if (ok) Log("[OK] " + part.Trim() + " Dump Completed Successfully!", Color.LightGreen);
            }
        }

        private async void BtnSpdWritePart_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
                await EnsurePacExtractedAsync();

            if (!await EnsureSpdFdlReadyAsync()) return;

            string spd = FindSpdDump();

            string part = "";
            if (dgvPartitions.SelectedRows.Count > 0 && dgvPartitions.SelectedRows[0].Cells["colName"].Value != null)
                part = dgvPartitions.SelectedRows[0].Cells["colName"].Value.ToString();
            else
                part = PromptInput("Write Partition", "ရေးသွင်းမည့် Partition နာမည် ရိုက်ပါ (ဥပမာ boot, recovery, vbmeta)");

            if (string.IsNullOrWhiteSpace(part)) return;
            if (!IsValidPartitionName(part))
            {
                Log("[x] Invalid partition name - allowed: a-z, 0-9, _ , -", Color.Red);
                return;
            }

            using (OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "Image Files (*.img;*.bin)|*.img;*.bin|All Files (*.*)|*.*",
                Title = $"Select image for [{part.Trim()}]"
            })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;

                if (MessageBox.Show($"Write {Path.GetFileName(ofd.FileName)} into [{part.Trim()}]?",
                    "Confirm Write", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;

                Log($"[*] Writing {Path.GetFileName(ofd.FileName)} into [{part.Trim()}]...", Color.Cyan);
                if (!TryBuildSpdFdlPrefix(out string prefix)) return;
                string args = prefix + " w " + part.Trim() + " \"" + ofd.FileName + "\" reset";

                await ExecuteCommandCleanAsync(spd, args, "SPD - Write [" + part.Trim() + "]", false, true);
            }
        }

        private async void BtnSpdErasePart_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
                await EnsurePacExtractedAsync();

            if (!await EnsureSpdFdlReadyAsync()) return;

            string spd = FindSpdDump();

            string part = "";
            if (dgvPartitions.SelectedRows.Count > 0 && dgvPartitions.SelectedRows[0].Cells["colName"].Value != null)
                part = dgvPartitions.SelectedRows[0].Cells["colName"].Value.ToString();
            else
                part = PromptInput("Erase Partition", "ဖျက်မည့် Partition နာမည် ရိုက်ပါ (ဥပမာ userdata, cache, misc, persist)");

            if (string.IsNullOrWhiteSpace(part)) return;
            if (!IsValidPartitionName(part))
            {
                Log("[x] Invalid partition name - allowed: a-z, 0-9, _ , -", Color.Red);
                return;
            }

            if (MessageBox.Show($"Erase / Format [{part.Trim()}] partition?",
                "Confirm Erase", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            Log($"[*] Erasing Partition [{part.Trim()}]...", Color.OrangeRed);
            if (!TryBuildSpdFdlPrefix(out string prefix)) return;
            string args = prefix + " e " + part.Trim();

            bool ok = await ExecuteCommandCleanAsync(spd, args, "SPD - Erase [" + part.Trim() + "]", false, true);
            if (ok) Log("[OK] Erased [" + part.Trim() + "] Successfully!", Color.LightGreen);
        }

        // ================= UNLOCK (Diag) — spd_dump diag channel ကနေ FDL erase =================
        // Industry "Diag mode" (EFT/ResearchDownload) နဲ့ တူညီတဲ့ flow: FDL1/FDL2 load → exec →
        // partition erase → reset။ spd_dump က SPRD diag driver (Channel9) ကိုသုံးပြီး port ကို
        // auto ရှာတယ် (serial select မလို)။ skip_confirm=1 default မို့ batch erase မှာ prompt မတက်ဘူး၊
        // မရှိတဲ့ partition ဆိုရင် "part not exist" ပြပြီး နောက် command ကို continue လုပ်တယ်။
        //   • FRP   = persist (Hovatek ResearchDownload erase-persist နည်း) + frp fallback
        //   • Userlock = userdata + cache format (data wipe — Yes/No dialog နဲ့ အရင်မေး)

        private async void BtnSpdDiagFrp_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
                await EnsurePacExtractedAsync();

            if (!await EnsureSpdFdlReadyAsync()) return;

            string spd = FindSpdDump();

            if (ConfirmDialog.Show(
                "FRP Reset (Diag mode)?\n\n" +
                "persist / frp partition ကို erase ပြီး phone ကို reboot လုပ်မည်။\n\n" +
                "Device: Power off → Vol- (သို့) Vol+ နှိပ်ထားပြီး USB ချိတ်ပါ။",
                "FRP Reset (Diag)", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("   SPD - FRP RESET (DIAG MODE)", Color.White);
            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("[*] Waiting for device... (Power off, hold Vol- or Vol+ and connect USB)", Color.Orange);
            Log("[*] Erasing persist / frp...", Color.OrangeRed);

            if (!TryBuildSpdFdlPrefix(out string prefix)) return;
            string args = prefix + " e persist e frp reset";
            bool ok = await ExecuteCommandCleanAsync(spd, args, "SPD - FRP Reset (Diag)", false, true);
            if (ok)
            {
                Log("[OK] FRP Reset job finished!", Color.LightGreen);
                Log("[i] After phone reboot, check in setup wizard whether FRP is gone (if log says 'part not exist', that partition is missing)", Color.Gray);
            }
        }

        private async void BtnSpdDiagUserlock_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(spdFirmwareFile) && File.Exists(spdFirmwareFile))
                await EnsurePacExtractedAsync();

            if (!await EnsureSpdFdlReadyAsync()) return;

            string spd = FindSpdDump();

            if (ConfirmDialog.Show(
                "Userlock + FRP Reset (Diag mode)?\n\n" +
                "⚠ userdata (data) + cache + persist/frp ကို erase မည် —\n" +
                "ဖုန်းထဲက Data နဲ့ Lock အကုန် ပျက်သွားမယ်!\n\n" +
                "Device: Power off → Vol- (သို့) Vol+ နှိပ်ထားပြီး USB ချိတ်ပါ။",
                "Userlock + FRP Reset (Diag)", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("   SPD - USERLOCK + FRP RESET (DIAG MODE)", Color.White);
            Log("========================================================", Color.FromArgb(0, 180, 255));
            Log("[*] Waiting for device... (Power off, hold Vol- or Vol+ and connect USB)", Color.Orange);
            Log("[*] Erasing userdata / cache / persist / frp...", Color.OrangeRed);

            if (!TryBuildSpdFdlPrefix(out string prefix)) return;
            string args = prefix + " e userdata e cache e persist e frp reset";
            bool ok = await ExecuteCommandCleanAsync(spd, args, "SPD - Userlock + FRP Reset (Diag)", false, true);
            if (ok)
            {
                Log("[OK] Userlock + FRP Reset job finished!", Color.LightGreen);
                Log("[i] First boot can take 1-3 minutes — check in setup wizard that lock/migration is gone", Color.Gray);
            }
        }

    }
}

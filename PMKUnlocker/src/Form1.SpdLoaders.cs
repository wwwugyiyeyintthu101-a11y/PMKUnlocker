#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using PMKUnlocker.Spreadtrum;

namespace PMKUnlocker
{
    // FDL Loaders tab — the shop's own FDL1/FDL2 pair per chipset. The vendor loaders are not ours to
    // ship, so the manager is how a pair gets into spd\loaders\<chip> once, and later FRP/partition work
    // runs with no PAC and no loader pick. It lists what is cached, where it came from, and lets a bad or
    // half folder be deleted.
    public partial class Form1
    {
        private TabPage tabSpdLoaders;
        private DataGridView dgvFdl;
        private Label lblFdlStatus;
        private Label lblFdlHint;
        private Button btnFdlImportFolder;
        private Button btnFdlImportPac;
        private Button btnFdlRefresh;
        private Button btnFdlOpen;
        private Button btnFdlDelete;

        // The page itself is created with the other tabs (Form1.Layout.cs); this fills it.
        private void BuildSpdLoadersTab()
        {
            if (tabSpdLoaders == null) return;

            btnFdlImportFolder = Create3DButton("📁 Import Folder", 0, 0, 168, 30, ButtonTheme.Cyan);
            btnFdlImportFolder.Click += BtnFdlImportFolder_Click;
            Tip(btnFdlImportFolder,
                "ResearchDownload\\Bin စတဲ့ folder ထဲက FDL1+FDL2 pair ကို spd\\loaders\\<chip>\\ ထဲ copy လုပ်တယ်။\r\n" +
                "Copies the FDL1+FDL2 pair from a vendor folder into the cache.");

            btnFdlImportPac = Create3DButton("📦 Import PAC", 0, 0, 168, 30, ButtonTheme.Purple);
            btnFdlImportPac.Click += BtnFdlImportPac_Click;
            Tip(btnFdlImportPac,
                "PAC ဖိုင်ရွေးပြီး ထဲက FDL1/FDL2 ကို cache ထဲ သိမ်းတယ်။\r\n" +
                "Picks a PAC, extracts it in-process and caches its FDL pair.");

            btnFdlRefresh = Create3DButton("🔄 Refresh", 0, 0, 168, 30, ButtonTheme.Green);
            btnFdlRefresh.Click += (s, e) => RefreshFdlGrid();

            btnFdlOpen = Create3DButton("📂 Open Folder", 0, 0, 168, 30, ButtonTheme.Orange);
            btnFdlOpen.Click += BtnFdlOpen_Click;

            btnFdlDelete = Create3DButton("🗑 Delete", 0, 0, 168, 30, ButtonTheme.Red);
            btnFdlDelete.Click += BtnFdlDelete_Click;
            Tip(btnFdlDelete,
                "ရွေးထားတဲ့ chip folder ကို cache ထဲကနေ ဖျက်တယ် (ဖုန်း ဒေတာ မထိပါ)။\r\n" +
                "Removes the selected chip folder from the cache only.");

            lblFdlHint = new Label
            {
                Text = "spd_dump က FDL1+FDL2 မရှိဘဲ ဖုန်းကို boot လုပ်လို့ မရပါ။ Vendor FDL ကို ဒီ tool ထဲ ထည့်မပေးနိုင်လို့ " +
                       "PAC သို့မဟုတ် ResearchDownload folder ကနေ တစ်ခါပဲ သိမ်းပါ — ပြီးရင် SPD action တွေ PAC မရွေးဘဲ အလုပ်လုပ်ပါမယ်။",
                Location = new Point(0, 40),
                AutoSize = false,
                Size = new Size(860, 34),
                ForeColor = Color.FromArgb(150, 165, 185),
                Font = new Font("Segoe UI", 8.5f)
            };

            lblFdlStatus = new Label
            {
                Text = "",
                Location = new Point(0, 74),
                AutoSize = false,
                Size = new Size(852, 22),
                AutoEllipsis = true,
                ForeColor = Color.LightSteelBlue,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };

            dgvFdl = new DataGridView
            {
                Location = new Point(0, 98),
                Size = new Size(870, 380),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                BackColor = Color.FromArgb(30, 33, 40),
                ForeColor = Color.FromArgb(220, 226, 236),
                BackgroundColor = Color.FromArgb(30, 33, 40),
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = Color.FromArgb(45, 49, 58),
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                EnableHeadersVisualStyles = false,
                Font = new Font("Segoe UI", 8.5f),
                ColumnHeadersHeight = 24,
                RowTemplate = { Height = 22 }
            };
            dgvFdl.DefaultCellStyle.BackColor = Color.FromArgb(30, 33, 40);
            dgvFdl.DefaultCellStyle.SelectionBackColor = Color.FromArgb(60, 84, 130);
            dgvFdl.DefaultCellStyle.SelectionForeColor = Color.White;
            dgvFdl.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(38, 42, 50);
            dgvFdl.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvFdl.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);

            DataGridViewTextBoxColumn Col(string header, int weight)
            {
                return new DataGridViewTextBoxColumn
                {
                    HeaderText = header,
                    ReadOnly = true,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    FillWeight = weight,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                };
            }
            dgvFdl.Columns.Add(Col("Chip / Folder", 16));
            dgvFdl.Columns.Add(Col("FDL1", 26));
            dgvFdl.Columns.Add(Col("FDL2", 26));
            dgvFdl.Columns.Add(Col("Size", 12));
            dgvFdl.Columns.Add(Col("Source", 20));
            dgvFdl.Columns.Add(Col("Updated", 14));

            // x positions are set after the buttons exist, so the row is aligned like the other tabs
            int x = 0;
            foreach (Button b in new[] { btnFdlImportFolder, btnFdlImportPac, btnFdlRefresh, btnFdlOpen, btnFdlDelete })
            {
                b.Location = new Point(x, 4);
                x += 172;
            }

            tabSpdLoaders.Controls.AddRange(new Control[]
            {
                btnFdlImportFolder, btnFdlImportPac, btnFdlRefresh, btnFdlOpen, btnFdlDelete,
                lblFdlHint, lblFdlStatus, dgvFdl
            });

            tabControl.SelectedIndexChanged += (s, e) =>
            {
                if (tabControl.SelectedTab == tabSpdLoaders) RefreshFdlGrid();
            };
            RefreshFdlGrid();
        }

        private void RefreshFdlGrid()
        {
            if (dgvFdl == null) return;
            List<SpdLoaderStore.CachedFdl> rows;
            try { rows = SpdLoaderStore.List(Application.StartupPath); }
            catch { rows = new List<SpdLoaderStore.CachedFdl>(); }

            dgvFdl.Rows.Clear();
            foreach (SpdLoaderStore.CachedFdl row in rows)
            {
                int index = dgvFdl.Rows.Add(
                    row.Complete ? row.Model : row.Model + " (incomplete)",
                    row.Complete ? Path.GetFileName(row.Fdl1) : "—",
                    row.Complete ? Path.GetFileName(row.Fdl2) : "—",
                    row.Bytes > 0 ? FormatBytesLong(row.Bytes) : "—",
                    string.IsNullOrEmpty(row.Origin) ? "—" : row.Origin,
                    row.Updated == DateTime.MinValue ? "—" : row.Updated.ToString("yyyy-MM-dd HH:mm"));
                dgvFdl.Rows[index].Tag = row.Folder;
                if (!row.Complete) dgvFdl.Rows[index].DefaultCellStyle.ForeColor = Color.FromArgb(255, 140, 130);
            }

            string root = SpdLoaderStore.Root(Application.StartupPath);
            lblFdlStatus.Text = rows.Count == 0
                ? "FDL loader မရှိသေးပါ — Import Folder / Import PAC နှိပ်ပါ  (cache: " + root + ")"
                : rows.Count + " chip(s) cached — SPD action တွေ PAC မရွေးဘဲ အလုပ်လုပ်ပါမယ်  (cache: " + root + ")";
            lblFdlStatus.ForeColor = rows.Count == 0 ? Color.FromArgb(255, 190, 120) : Color.LightSteelBlue;
            if (toolTipMain != null) toolTipMain.SetToolTip(lblFdlStatus, lblFdlStatus.Text);   // လမ်းကြောင်း အပြည့် tooltip မှာ
        }

        // Folder name or path often carries the chip (SC6531E, ums9230, ...): that names the cache folder,
        // so the SPD tab's model match keeps working. Nothing matching falls back to the selected model.
        private string FdlModelFor(string path)
        {
            Match m = Regex.Match(path ?? "", @"(?i)\b(sc\d{3,4}[a-z]?|ums\d{3,4}[a-z]?|sp\d{3,4})\b");
            if (m.Success) return m.Value.ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(_spdSelectedModel)) return _spdSelectedModel.Trim();
            return SpdLoaderStore.ImportedModel;
        }

        private void BtnFdlImportFolder_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog
            {
                Description = "FDL1/FDL2 ပါတဲ့ folder ရွေးပါ (ဥပမာ ResearchDownload\\Bin)"
            })
            {
                if (fbd.ShowDialog() != DialogResult.OK) return;
                string saved = SpdLoaderStore.TrySaveFromFolder(
                    Application.StartupPath, FdlModelFor(fbd.SelectedPath), fbd.SelectedPath);
                if (string.IsNullOrEmpty(saved))
                {
                    ConfirmDialog.Show(
                        "ရွေးထားတဲ့ folder ထဲမှာ FDL1 + FDL2 pair မတွေ့ပါ။\n" +
                        "FDL1 နဲ့ FDL2 နှစ်ခုလုံး ရှိတဲ့ folder တစ်ခုတည်းကို ရွေးပါ။\n\n" +
                        "That folder holds no complete FDL1 + FDL2 pair.",
                        "FDL Loader Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Log("[OK] FDL imported: " + saved, Color.LightGreen);
                RefreshFdlGrid();
            }
        }

        private async void BtnFdlImportPac_Click(object sender, EventArgs e)
        {
            bool ok = await PickSpdPacAsync();
            RefreshFdlGrid();
            if (ok)
            {
                Log("[OK] PAC ထဲက FDL ကို cache ထဲ သိမ်းပြီးပါပြီ။", Color.LightGreen);
            }
        }

        private void BtnFdlOpen_Click(object sender, EventArgs e)
        {
            string root = SpdLoaderStore.Root(Application.StartupPath);
            try
            {
                Directory.CreateDirectory(root);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + root + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log("[x] Folder ဖွင့်လို့ မရပါ: " + ex.Message, Color.Red);
            }
        }

        private void BtnFdlDelete_Click(object sender, EventArgs e)
        {
            if (dgvFdl == null || dgvFdl.SelectedRows.Count == 0)
            {
                ConfirmDialog.Show("ဖျက်မယ့် chip folder ကို အရင် ရွေးပါ။\n\nSelect a cached chip folder first.",
                    "FDL Loader Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string folder = dgvFdl.SelectedRows[0].Tag as string;
            string name = Path.GetFileName(folder ?? "");
            if (ConfirmDialog.Show(
                    "" + name + " folder ကို cache ထဲကနေ ဖျက်မလား?\n" +
                    "ဖုန်း ဒေတာ ဒါမှမဟုတ် firmware folder ကို မထိပါ။\n\n" +
                    "Delete this cached folder only? Nothing else is touched.",
                    "FDL Loader Manager", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            if (SpdLoaderStore.Delete(Application.StartupPath, folder))
            {
                Log("[OK] FDL cache ဖျက်ပြီး: " + name, Color.LightGreen);
                RefreshFdlGrid();
            }
            else
            {
                Log("[x] " + name + " ကို ဖျက်လို့ မရပါ (cache root ပြင်ပ သို့မဟုတ် ဖိုင်ကို ဖွင့်ထားတယ်)။", Color.Red);
            }
        }
    }
}

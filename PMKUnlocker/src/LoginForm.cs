#nullable disable
using System.Drawing.Drawing2D;
namespace PMKUnlocker;

// PMK-style login — polished purple card design
public class LoginForm : Form
{
    private const string PasswordPlaceholder = "Password";
    private TextBox txtEmail;
    private TextBox txtPassword;
    private ToggleSwitch chkRemember;

    // DFT-style toggle switch — Remember me. Same Checked/Enabled surface as the CheckBox it
    // replaced, so the rest of the form keeps compiling unchanged.
    private sealed class ToggleSwitch : Control
    {
        private bool _checked;
        public bool Checked
        {
            get => _checked;
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }
        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(150, 24);
            Cursor = Cursors.Hand;
            TabStop = false;
        }
        protected override void OnClick(EventArgs e)
        {
            if (Enabled) { Checked = !Checked; Invalidate(); }
            base.OnClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // pill = two end circles + a rect (the hand-built arc path rendered with a bulge)
            var pill = new Rectangle(0, 1, 44, 22);
            // OFF must read as clearly OFF on the dark card: a light grey pill + white knob, not
            // near-invisible dark grey. ON = brand teal.
            using (var bg = new SolidBrush(Checked ? Color.FromArgb(34, 197, 94) : Color.FromArgb(100, 116, 139)))
            {
                g.FillEllipse(bg, pill.X, pill.Y, 22, 22);
                g.FillEllipse(bg, pill.X + 22, pill.Y, 22, 22);
                g.FillRectangle(bg, pill.X + 11, pill.Y, 22, 22);
            }
            using (var rim = new Pen(Checked ? Color.FromArgb(21, 128, 61) : Color.FromArgb(148, 163, 184), 1.4f))
            {
                g.DrawEllipse(rim, pill.X - 0.5f, pill.Y + 0.5f, 21, 21);
                g.DrawEllipse(rim, pill.X + 21.5f, pill.Y + 0.5f, 21, 21);
            }
            int kx = Checked ? pill.Right - 20 : 2;
            using (var knob = new SolidBrush(Color.White))
                g.FillEllipse(knob, kx, 3, 18, 18);
            TextRenderer.DrawText(g, "Remember me", new Font("Segoe UI", 9.5f),
                new Rectangle(56, 0, Width - 56, Height), ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
        private static System.Drawing.Drawing2D.GraphicsPath RoundedPath(Rectangle r, int radius)
        {
            var p = new System.Drawing.Drawing2D.GraphicsPath();
            p.AddArc(r.X, r.Y, radius * 2, radius * 2, 180, 180);
            p.AddArc(r.Right - radius * 2, r.Y, radius * 2, radius * 2, 270, 180);
            p.AddArc(r.Right - radius * 2, r.Bottom - radius * 2 - 1, radius * 2, radius * 2, 0, 180);
            p.AddArc(r.X, r.Bottom - radius * 2 - 1, radius * 2, radius * 2, 90, 180);
            p.CloseFigure();
            return p;
        }
    }
    private Button btnLogin;
    private LinkLabel lnkRegister;
    private LinkLabel lnkForgot;
    private Label lblStatus;
    private Panel panelBody;
    private Panel panelTitle;
    private Panel panelStatus;
    private Panel panelCard;
    private bool registerMode;
    private bool loading;
    private System.Windows.Forms.Timer loadTimer;
    private int loadFrames;
    private ProgressBar updBar;
    private bool btnHover;
    private int titleHover;
    private Panel panelHero;
    private System.Windows.Forms.Timer heroTimer;
    private Bitmap heroBase;
    private int heroTick;
    private static readonly Font FBar = new Font("Segoe UI", 11.5f, FontStyle.Bold);
    private static readonly Font FHero = new Font("Segoe UI Black", 46f, FontStyle.Bold);
    private static readonly Font FHeroSub = new Font("Segoe UI Black", 21f, FontStyle.Bold);
    private static readonly Font FCardHead = new Font("Segoe UI", 20f, FontStyle.Bold);
    private static readonly Font FSmall2 = new Font("Segoe UI", 9f);
    private static readonly Font FChip2 = new Font("Segoe UI", 8f, FontStyle.Bold);

    private static readonly Font FTitle = new Font("Segoe UI", 15f, FontStyle.Bold);
    private static readonly Font FHead  = new Font("Segoe UI", 16f, FontStyle.Bold);
    private static readonly Font FChip  = new Font("Segoe UI", 9f, FontStyle.Bold);
    private static readonly Font FBtn   = new Font("Segoe UI", 10.5f, FontStyle.Bold);
    private static readonly Font FLbl   = new Font("Segoe UI", 8.5f, FontStyle.Bold);
    private static readonly Font FBdg   = new Font("Segoe UI", 13f, FontStyle.Bold);
    private static readonly Font FWm    = new Font("Segoe UI", 110f, FontStyle.Bold);

    // login OK ပြီးရင် Form1 ကို ပြဖို့
    public string LoginEmail { get; private set; } = "";
    public string LoginPlan { get; private set; } = "";
    public string LoginExpiresAt { get; private set; } = "";
    public int LoginDaysLeft { get; private set; }

    // Palette — dark theme (Form1 နဲ့ လိုက်)
    private static readonly Color Accent      = Color.FromArgb(34, 211, 238);
    private static readonly Color AccentHover = Color.FromArgb(8, 145, 178);
    private static readonly Color AccentDark  = Color.FromArgb(103, 232, 249);
    private static readonly Color Cyan        = Color.FromArgb(103, 232, 249);    // badge highlight (brand soft purple)
    private static readonly Color TitleTop    = Color.FromArgb(103, 232, 249);    // page gradient start (soft)
    private static readonly Color TitleBot    = Color.FromArgb(8, 145, 178);    // page gradient end (deep)
    private static readonly Color PageBg      = Color.FromArgb(18, 21, 28);     // flat dark — DFT-style, no gradient wash
    private static readonly Color CardBg      = Color.FromArgb(23, 26, 33);
    private static readonly Color StatusBg    = Color.FromArgb(16, 18, 24);
    private static readonly Color TextDark    = Color.FromArgb(238, 244, 248);
    private static readonly Color TextMuted   = Color.FromArgb(178, 192, 206);
    private static readonly Color BorderCol   = Color.FromArgb(46, 54, 66);
    private static readonly Color InputBg     = Color.FromArgb(28, 32, 40);
    private static readonly Color Success     = Color.FromArgb(80, 220, 140);
    private static readonly Color Danger      = Color.FromArgb(255, 110, 110);

    public LoginForm()
    {
        InitializeUi();
        // PMK icon — exe ထဲ embedded pmk.ico (title bar / taskbar)
        try { var ic = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (ic != null) Icon = ic; } catch { }
        // auto-login မရှိ — Login button နှိပ်မှဝင်ရ (remember-me က email/prefill ပဲ)
        // + update gate check — form ပေါ်တာနဲ့ တပြိုင်နက် စ (login gate က စောင့်ယူ)
        Shown += (_, _) =>
        {
            if (!LicenseClient.HasConfiguredServer)
            {
                LicenseSetup.Show(this);
                lblStatus.Text = LicenseClient.HasConfiguredServer ? "License server configured — sign in" : "Server settings မှာ license လိပ်စာသတ်မှတ်ပါ";
            }
            try
            {
                if (!string.IsNullOrWhiteSpace(UpdateChecker.Repo))
                    UpdateChecker.PendingCheck = UpdateChecker.CheckAsync();
            }
            catch { }
        };
    }

    // Windows 10/11 dark title bar
    [System.Runtime.InteropServices.DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // borderless window — drag + native message support
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private void ApplyDarkTitleBar()
    {
        try
        {
            int on = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0)
                DwmSetWindowAttribute(Handle, 19, ref on, 4); // older Win10
        }
        catch { }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDarkTitleBar();
    }

    private void InitializeUi()
    {
        SuspendLayout();

        Text = "PMK Mobile Tool [ PMK ] v" + UpdateChecker.CurrentVersion;
        ClientSize = new Size(1120, 700);
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = PageBg;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;

        // ---------------- title bar ----------------
        panelTitle = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.FromArgb(9, 11, 16) };
        panelTitle.Paint += (_, e) => PaintTitleBar(e.Graphics);
        panelTitle.MouseMove += (_, e) =>
        {
            int h = HitTitleButton(e.Location);
            if (h != titleHover) { titleHover = h; panelTitle.Invalidate(); }
        };
        panelTitle.MouseLeave += (_, _) =>
        {
            if (titleHover != 0) { titleHover = 0; panelTitle.Invalidate(); }
        };
        panelTitle.MouseDown += (_, e) =>
        {
            if (HitTitleButton(e.Location) != 0) return;
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);   // HTCAPTION — window drag
            }
        };
        panelTitle.MouseClick += (_, e) =>
        {
            int h = HitTitleButton(e.Location);
            if (h == 2) Close();
            else if (h == 1) WindowState = FormWindowState.Minimized;
        };

        // ---------------- status bar ----------------
        panelStatus = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Color.FromArgb(10, 13, 18) };
        panelStatus.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var line = new Pen(Color.FromArgb(30, 41, 55)))
                g.DrawLine(line, 0, 0, panelStatus.Width, 0);
            using (var glow = new SolidBrush(Color.FromArgb(45, 34, 197, 94)))
                g.FillEllipse(glow, 6, 11, 12, 12);
            using (var dot = new SolidBrush(Color.FromArgb(240, 74, 222, 128)))
                g.FillEllipse(dot, 9, 14, 6, 6);
        };
        lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0),
            ForeColor = Color.FromArgb(203, 213, 225),
            Text = "License sign-in — admin creates accounts",
            Font = new Font("Segoe UI", 9f)
        };
        panelStatus.Controls.Add(lblStatus);

        var serverSettings = new LinkLabel
        {
            Text = "Server settings",
            Dock = DockStyle.Right,
            Width = 112,
            TextAlign = ContentAlignment.MiddleCenter,
            LinkColor = Color.FromArgb(147, 197, 253),
            ActiveLinkColor = Color.White,
            Font = new Font("Segoe UI", 9f)
        };
        serverSettings.LinkClicked += (_, _) =>
        {
            if (!loading && LicenseSetup.Show(this))
                lblStatus.Text = "License server configured — sign in";
        };
        panelStatus.Controls.Add(serverSettings);

        updBar = new ProgressBar
        {
            Dock = DockStyle.Right,
            Width = 0,
            Height = 12,
            Style = ProgressBarStyle.Continuous,
            Visible = false
        };
        var updSpacer = new Panel { Dock = DockStyle.Right, Width = 14, BackColor = Color.FromArgb(10, 13, 18) };
        panelStatus.Controls.Add(updBar);
        panelStatus.Controls.Add(updSpacer);

        // ---------------- body ----------------
        panelBody = new Panel { Dock = DockStyle.Fill, BackColor = PageBg };
        panelBody.Paint += (_, e) => PaintBody(e.Graphics);

        panelHero = new Panel { BackColor = Color.FromArgb(10, 12, 17) };
        panelHero.Paint += (_, e) =>
        {
            if (panelHero.Width < 20 || panelHero.Height < 20) return;
            if (heroBase == null || heroBase.Width != panelHero.Width || heroBase.Height != panelHero.Height)
            {
                heroBase?.Dispose();
                heroBase = RenderHeroBase(panelHero.Width, panelHero.Height);
            }
            e.Graphics.DrawImageUnscaled(heroBase, 0, 0);
            DrawMascot(e.Graphics, panelHero.Width / 2, 302);
        };

        panelCard = new Panel { BackColor = Color.FromArgb(30, 58, 138) };
        panelCard.Paint += (_, e) => PaintCard(e.Graphics);
        panelCard.Resize += (_, _) =>
        {
            if (panelCard.Width < 8 || panelCard.Height < 8) return;
            var r = Region.FromHrgn(CreateRoundRectRgn(0, 0, panelCard.Width, panelCard.Height, 48, 48));
            panelCard.Region?.Dispose();
            panelCard.Region = r;
            panelCard.Invalidate();
        };

        // ---------------- card controls ----------------
        int left = 30;
        int fieldW = 380;

        var lblSub = new Label
        {
            Text = "Welcome back — sign in to continue",
            Location = new Point(left, 64),
            AutoSize = true,
            ForeColor = Color.FromArgb(214, 226, 255),
            Font = new Font("Segoe UI", 9.5f)
        };

        var lblEmail = new Label
        {
            Text = "EMAIL",
            Location = new Point(left, 102),
            AutoSize = true,
            ForeColor = Color.FromArgb(214, 226, 255),
            Font = FLbl
        };
        txtEmail = MakeField(left, 122, fieldW, 44, "user@gmail.com", out var emailWrap);

        var lblPass = new Label
        {
            Text = "PASSWORD",
            Location = new Point(left, 180),
            AutoSize = true,
            ForeColor = Color.FromArgb(214, 226, 255),
            Font = FLbl
        };
        txtPassword = MakeField(left, 200, fieldW - 74, 44, PasswordPlaceholder, out var passWrap);
        // Placeholder ကို ဖတ်နိုင်အောင် ထားမယ် — စာရိုက်တာနဲ့ mask ပြန်တပ်
        txtPassword.UseSystemPasswordChar = false;

        var chkShow = new CheckBox
        {
            Text = "Show",
            Location = new Point(left + fieldW - 60, 212),
            AutoSize = true,
            ForeColor = Color.FromArgb(219, 234, 254),
            Font = new Font("Segoe UI", 9f),
            Cursor = Cursors.Hand
        };
        chkShow.CheckedChanged += (_, _) =>
            txtPassword.UseSystemPasswordChar = !chkShow.Checked && txtPassword.Text != PasswordPlaceholder;
        txtPassword.GotFocus += (_, _) =>
            txtPassword.UseSystemPasswordChar = !chkShow.Checked;
        txtPassword.LostFocus += (_, _) =>
            txtPassword.UseSystemPasswordChar = !chkShow.Checked && txtPassword.Text != PasswordPlaceholder;

        chkRemember = new ToggleSwitch
        {
            Location = new Point(left, 256),
            Size = new Size(150, 24),
            ForeColor = Color.White,
            Checked = false
        };

        lnkForgot = new LinkLabel
        {
            Text = "Forgot password?",
            Location = new Point(left + fieldW - 116, 258),
            AutoSize = true,
            LinkColor = Color.FromArgb(187, 247, 208),
            ActiveLinkColor = Color.White,
            Font = new Font("Segoe UI", 9f),
            Cursor = Cursors.Hand
        };
        lnkForgot.LinkClicked += (_, _) =>
        {
            string mail = txtEmail.Text.Trim();
            if (mail == "user@gmail.com") mail = "";   // placeholder
            new PasswordResetForm(mail).ShowDialog(this);
        };

        btnLogin = new Button
        {
            Location = new Point(left, 292),
            Size = new Size(fieldW, 48),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(22, 163, 74),
            ForeColor = Color.White,
            Font = FBtn,
            Cursor = Cursors.Hand,
            TabStop = false
        };
        btnLogin.FlatAppearance.BorderSize = 0;
        btnLogin.Click += async (_, _) => await OnLoginAsync();
        btnLogin.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, fieldW, 48, 30, 30));
        btnLogin.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rc = new Rectangle(0, 0, btnLogin.Width - 1, btnLogin.Height - 1);
            Color c1, c2;
            if (!btnLogin.Enabled) { c1 = Color.FromArgb(71, 85, 105); c2 = Color.FromArgb(51, 65, 85); }
            else if (btnHover) { c1 = Color.FromArgb(74, 222, 128); c2 = Color.FromArgb(21, 128, 61); }
            else { c1 = Color.FromArgb(52, 211, 153); c2 = Color.FromArgb(5, 150, 105); }
            using (var glow = new SolidBrush(Color.FromArgb(btnHover ? 90 : 55, 16, 185, 129)))
                FillRounded(g, glow, new Rectangle(4, 5, btnLogin.Width - 8, btnLogin.Height - 7), 16);
            using (var lg = new LinearGradientBrush(btnLogin.ClientRectangle, c1, c2, 90f))
                FillRounded(g, lg, rc, 14);
            using (var shine = new LinearGradientBrush(new Rectangle(0, 0, btnLogin.Width, 20),
                Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                FillRounded(g, shine, new Rectangle(3, 3, btnLogin.Width - 6, 18), 12);
            using (var p = new Pen(Color.FromArgb(90, 255, 255, 255), 1.2f))
                DrawRounded(g, p, rc, 14);

            if (loading)
            {
                var c = btnLogin.ClientRectangle;
                int cx = c.Width / 2, cy = c.Height / 2 - 4;
                for (int i = 0; i < 3; i++)
                {
                    int phase = (loadFrames + i) % 3;
                    int alpha = phase == 0 ? 255 : phase == 1 ? 140 : 70;
                    using var brush = new SolidBrush(Color.FromArgb(alpha, Color.White));
                    g.FillEllipse(brush, cx - 44 + i * 12, cy - 4, 8, 8);
                }
                TextRenderer.DrawText(g, registerMode ? "Creating account..." : "Signing in...", FBtn,
                    new Rectangle(0, cy + 6, c.Width, 20), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else
            {
                string label = registerMode ? "Create Account  →" : "Sign In  →";
                TextRenderer.DrawText(g, label, FBtn, btnLogin.ClientRectangle, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        };
        btnLogin.MouseEnter += (_, _) => { if (btnLogin.Enabled && !loading) { btnHover = true; btnLogin.Invalidate(); } };
        btnLogin.MouseLeave += (_, _) => { btnHover = false; btnLogin.Invalidate(); };

        // loading spinner timer
        loadTimer = new System.Windows.Forms.Timer { Interval = 120 };
        loadTimer.Tick += (_, _) =>
        {
            loadFrames = (loadFrames + 1) % 3;
            btnLogin.Invalidate();
        };
        FormClosed += (_, _) =>
        {
            loadTimer.Stop(); loadTimer.Dispose();
            heroTimer?.Stop(); heroTimer?.Dispose();
        };

        // Register link
        lnkRegister = new LinkLabel
        {
            Text = "Account မရှိသေးပါ — Register Here",
            Location = new Point(left, 358),
            AutoSize = true,
            LinkColor = Color.FromArgb(187, 247, 208),
            ActiveLinkColor = Color.White,
            ForeColor = Color.FromArgb(219, 234, 254),
            Font = new Font("Segoe UI", 9.5f),
            Cursor = Cursors.Hand
        };
        lnkRegister.Links.Clear();
        lnkRegister.Links.Add(22, 14, "register");
        lnkRegister.LinkClicked += (_, _) => ToggleRegisterMode(!registerMode);

        panelCard.Controls.AddRange(new Control[]
        {
            lblSub,
            lblEmail, emailWrap,
            lblPass, passWrap, chkShow,
            chkRemember, lnkForgot, btnLogin,
            lnkRegister
        });

        panelBody.Controls.Add(panelHero);
        panelBody.Controls.Add(panelCard);

        // Prefill remember-me
        if (LocalLogin.TryRemembered(out string saved, out string savedSecret, out bool savedIsToken))
        {
            if (!string.IsNullOrEmpty(saved)) txtEmail.Text = saved;
            if (!savedIsToken && !string.IsNullOrEmpty(savedSecret))
            {
                txtPassword.Text = savedSecret;
                txtPassword.UseSystemPasswordChar = true;
                chkRemember.Checked = true;
            }
            else
            {
                chkRemember.Checked = true;
            }
        }
        if (LocalLogin.TryPrefillPassword(out string prefillEmail, out string prefillPassword))
        {
            if (string.IsNullOrWhiteSpace(txtEmail.Text) && !string.IsNullOrEmpty(prefillEmail)) txtEmail.Text = prefillEmail;
            if (!string.IsNullOrEmpty(prefillPassword))
            {
                txtPassword.Text = prefillPassword;
                txtPassword.UseSystemPasswordChar = true;
                chkRemember.Checked = true;
            }
        }
        else
        {
            string emailOnly = LocalLogin.SavedEmail() ?? "";
            if (!string.IsNullOrEmpty(emailOnly)) txtEmail.Text = emailOnly;
        }
        if (!string.IsNullOrEmpty(txtEmail.Text))
        {
            txtEmail.SelectionStart = txtEmail.TextLength;
            txtEmail.SelectionLength = 0;
        }

        // Double-buffer every custom-painted surface: the alpha-heavy GDI+ work (dot grid, glow, gradients)
        // composites natively on the 32bpp ARGB back buffer instead of allocating a blend buffer per primitive.
        SetDoubleBuffered(panelBody);
        SetDoubleBuffered(panelCard);
        SetDoubleBuffered(panelHero);
        SetDoubleBuffered(panelTitle);
        SetDoubleBuffered(panelStatus);

        Controls.Add(panelBody);
        Controls.Add(panelTitle);
        Controls.Add(panelStatus);

        AcceptButton = btnLogin;

        void LayoutBody()
        {
            if (panelBody.Width < 240) return;
            int h = Math.Max(430, panelBody.Height - 44);
            panelHero.Bounds = new Rectangle(26, 22, 600, h);
            panelCard.Bounds = new Rectangle(panelBody.Width - 466, 22, 440, h);
            panelBody.Invalidate();
        }

        panelBody.Resize += (_, _) => LayoutBody();

        heroTimer = new System.Windows.Forms.Timer { Interval = 60 };
        heroTimer.Tick += (_, _) =>
        {
            heroTick++;
            panelHero.Invalidate();
        };
        heroTimer.Start();

        ResumeLayout(false);
        PerformLayout();
        LayoutBody();
    }

    // ---------------- custom paint ----------------

    private void PaintTitleBar(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Color.FromArgb(9, 11, 16)))
            g.FillRectangle(bg, panelTitle.ClientRectangle);
        using (var line = new Pen(Color.FromArgb(26, 34, 46)))
            g.DrawLine(line, 0, panelTitle.Height - 1, panelTitle.Width, panelTitle.Height - 1);

        var tile = new Rectangle(18, 11, 34, 34);
        using (var tl = new LinearGradientBrush(tile, Color.FromArgb(59, 130, 246), Color.FromArgb(29, 78, 216), 45f))
            FillRounded(g, tl, tile, 9);
        using (var tp = new Pen(Color.FromArgb(140, 255, 255, 255), 1.2f))
            DrawRounded(g, tp, tile, 9);
        TextRenderer.DrawText(g, "PMK", FChip, tile, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        TextRenderer.DrawText(g, "PMK Mobile Tool", FBar, new Point(62, 9), Color.White, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "unlock · flash · root", FSmall2, new Point(63, 31), Color.FromArgb(120, 140, 165), TextFormatFlags.Left | TextFormatFlags.NoPadding);

        string ver = "v" + UpdateChecker.CurrentVersion;
        var vs = TextRenderer.MeasureText(ver, FChip);
        var chip = new Rectangle(panelTitle.Width - 176 - vs.Width - 20, 16, vs.Width + 20, 24);
        using (var cb = new SolidBrush(Color.FromArgb(28, 59, 130, 246)))
            FillRounded(g, cb, chip, 12);
        using (var cp = new Pen(Color.FromArgb(90, 96, 165, 250)))
            DrawRounded(g, cp, chip, 12);
        TextRenderer.DrawText(g, ver, FChip, chip, Color.FromArgb(191, 219, 254), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        int bw = 44;
        var minR = new Rectangle(panelTitle.Width - bw * 2, 0, bw, panelTitle.Height);
        var closeR = new Rectangle(panelTitle.Width - bw, 0, bw, panelTitle.Height);
        if (titleHover == 1)
            using (var hb = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                g.FillRectangle(hb, minR);
        if (titleHover == 2)
            using (var hb = new SolidBrush(Color.FromArgb(170, 220, 38, 38)))
                g.FillRectangle(hb, closeR);
        int gcy = panelTitle.Height / 2;
        using (var gp = new Pen(Color.White, 1.5f))
        {
            g.DrawLine(gp, minR.X + 16, gcy + 5, minR.X + 28, gcy + 5);
            g.DrawLine(gp, closeR.X + 16, gcy - 6, closeR.X + 28, gcy + 6);
            g.DrawLine(gp, closeR.X + 28, gcy - 6, closeR.X + 16, gcy + 6);
        }
    }

    private void PaintBody(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Color.FromArgb(10, 12, 17)))
            g.FillRectangle(bg, panelBody.ClientRectangle);
        using (var dots = new SolidBrush(Color.FromArgb(16, 148, 163, 184)))
            for (int xx = 10; xx < panelBody.Width; xx += 30)
                for (int yy = 10; yy < panelBody.Height; yy += 30)
                    g.FillRectangle(dots, xx, yy, 1, 1);
        if (panelHero.Width > 0)
            DrawGlow(g, new Rectangle(panelHero.Left - 120, panelHero.Top + 50, panelHero.Width + 240, 480), Color.FromArgb(38, 37, 99, 235));
        if (panelCard.Width > 0)
            DrawGlow(g, new Rectangle(panelCard.Left - 90, panelCard.Top + 40, panelCard.Width + 180, 500), Color.FromArgb(22, 16, 185, 129));
    }

    private void PaintCard(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var lg = new LinearGradientBrush(panelCard.ClientRectangle,
            Color.FromArgb(37, 99, 235), Color.FromArgb(30, 58, 138), 90f))
            g.FillRectangle(lg, panelCard.ClientRectangle);
        using (var c1 = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
            g.FillEllipse(c1, panelCard.Width - 130, -70, 240, 240);
        using (var c2 = new SolidBrush(Color.FromArgb(20, 255, 255, 255)))
            g.FillEllipse(c2, -90, panelCard.Height - 110, 230, 230);

        TextRenderer.DrawText(g, registerMode ? "Create account" : "Sign in", FCardHead,
            new Point(30, 20), Color.White, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        using (var accent = new SolidBrush(Color.FromArgb(74, 222, 128)))
            FillRounded(g, accent, new Rectangle(14, 26, 4, 22), 2);

        TextRenderer.DrawText(g, "PMK Mobile Tool  ·  v" + UpdateChecker.CurrentVersion, FSmall2,
            new Point(30, panelCard.Height - 32), Color.FromArgb(140, 219, 234, 254),
            TextFormatFlags.Left | TextFormatFlags.NoPadding);

        using (var p = new Pen(Color.FromArgb(95, 255, 255, 255), 1.3f))
            DrawRounded(g, p, new Rectangle(0, 0, panelCard.Width - 1, panelCard.Height - 1), 24);
    }

    private Bitmap RenderHeroBase(int w, int h)
    {
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var bg = new SolidBrush(Color.FromArgb(10, 12, 17)))
            g.FillRectangle(bg, 0, 0, w, h);

        DrawOutlinedText(g, "PMK", FHero, new RectangleF(2, 0, w - 12, 92),
            Color.FromArgb(255, 228, 94), Color.FromArgb(245, 158, 11), Color.FromArgb(30, 64, 175), 7f);
        DrawOutlinedText(g, "MOBILE TOOL", FHeroSub, new RectangleF(5, 92, w - 20, 46),
            Color.FromArgb(255, 241, 168), Color.FromArgb(234, 179, 8), Color.FromArgb(30, 64, 175), 5f);
        TextRenderer.DrawText(g, "Unlock · Flash · Root · FRP — one tool, every phone", FSmall2,
            new Point(6, 144), Color.FromArgb(148, 172, 205), TextFormatFlags.Left | TextFormatFlags.NoPadding);

        var video = new Rectangle(6, 176, w - 12, 316);
        using (var sh = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            FillRounded(g, sh, new Rectangle(video.X + 2, video.Y + 10, video.Width, video.Height), 24);
        using (var vb = new LinearGradientBrush(video, Color.FromArgb(56, 88, 246), Color.FromArgb(26, 34, 140), 90f))
            FillRounded(g, vb, video, 24);
        using (var vp = new Pen(Color.FromArgb(90, 255, 255, 255), 1.4f))
            DrawRounded(g, vp, video, 24);

        var pill = new Rectangle(video.X + 18, video.Y + 16, 126, 26);
        using (var pb = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
            FillRounded(g, pb, pill, 13);
        using (var dot = new SolidBrush(Color.FromArgb(74, 222, 128)))
            g.FillEllipse(dot, pill.X + 12, pill.Y + 10, 6, 6);
        TextRenderer.DrawText(g, "TEMP ROOT", FChip2,
            new Rectangle(pill.X + 24, pill.Y, pill.Width - 24, pill.Height), Color.White,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        TextRenderer.DrawText(g, "DFRoot · GhostLock · SPD/MTK · FRP", FSmall2,
            new Rectangle(video.X + 18, video.Bottom - 38, video.Width - 36, 24),
            Color.FromArgb(205, 222, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        string[] chips = { "ROOT 1", "ROOT 2", "PAC FLASH", "FRP" };
        int cxp = 6;
        foreach (var c in chips)
        {
            var sz = TextRenderer.MeasureText(c, FChip2);
            var r = new Rectangle(cxp, video.Bottom + 20, sz.Width + 22, 26);
            using (var cb = new SolidBrush(Color.FromArgb(26, 96, 165, 250)))
                FillRounded(g, cb, r, 13);
            using (var cp = new Pen(Color.FromArgb(70, 147, 197, 253)))
                DrawRounded(g, cp, r, 13);
            TextRenderer.DrawText(g, c, FChip2, r, Color.FromArgb(191, 219, 254),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            cxp = r.Right + 8;
        }
        return bmp;
    }

    private void DrawMascot(Graphics g, int cx, int cy)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float bob = (float)Math.Sin(heroTick / 9.0) * 6f;
        int y = cy + (int)bob;

        using (var sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            g.FillEllipse(sh, cx - 66, y + 96, 132, 20);

        using (var ring = new Pen(Color.FromArgb(70, 191, 219, 254), 2.5f))
            g.DrawEllipse(ring, cx - 78, y - 74, 156, 156);

        using (var leg = new SolidBrush(Color.FromArgb(219, 234, 254)))
        {
            FillRounded(g, leg, new Rectangle(cx - 30, y + 74, 22, 26), 10);
            FillRounded(g, leg, new Rectangle(cx + 8, y + 74, 22, 26), 10);
        }
        using (var arm = new SolidBrush(Color.FromArgb(203, 213, 225)))
        {
            FillRounded(g, arm, new Rectangle(cx - 62, y + 2, 18, 56), 9);
            FillRounded(g, arm, new Rectangle(cx + 44, y + 2, 18, 56), 9);
        }

        var body = new Rectangle(cx - 44, y - 6, 88, 88);
        using (var bb = new LinearGradientBrush(body, Color.FromArgb(248, 250, 252), Color.FromArgb(148, 163, 184), 90f))
            FillRounded(g, bb, body, 26);

        var chest = new Rectangle(cx - 30, y + 12, 60, 38);
        using (var cb = new SolidBrush(Color.FromArgb(15, 23, 42)))
            FillRounded(g, cb, chest, 12);
        using (var led = new SolidBrush(Color.FromArgb(74, 222, 128)))
            g.FillEllipse(led, chest.X + 12, chest.Y + 15, 8, 8);
        using (var txt = new SolidBrush(Color.FromArgb(147, 197, 253)))
            g.DrawString("PMK", FChip2, txt, new PointF(chest.X + 26, chest.Y + 10));

        var head = new Rectangle(cx - 36, y - 70, 72, 60);
        using (var hb = new LinearGradientBrush(head, Color.FromArgb(248, 250, 252), Color.FromArgb(186, 200, 220), 90f))
            FillRounded(g, hb, head, 20);

        var visor = new Rectangle(cx - 28, y - 58, 56, 32);
        using (var vb = new SolidBrush(Color.FromArgb(9, 14, 24)))
            FillRounded(g, vb, visor, 12);

        bool blink = (heroTick % 96) < 6;
        if (blink)
        {
            using var bp = new Pen(Color.FromArgb(74, 222, 128), 2f);
            g.DrawLine(bp, visor.X + 12, visor.Y + 16, visor.X + 20, visor.Y + 16);
            g.DrawLine(bp, visor.X + 36, visor.Y + 16, visor.X + 44, visor.Y + 16);
        }
        else
        {
            using (var eyeGlow = new SolidBrush(Color.FromArgb(60, 74, 222, 128)))
            {
                g.FillEllipse(eyeGlow, visor.X + 8, visor.Y + 11, 14, 14);
                g.FillEllipse(eyeGlow, visor.X + 34, visor.Y + 11, 14, 14);
            }
            using (var eye = new SolidBrush(Color.FromArgb(134, 239, 172)))
            {
                g.FillEllipse(eye, visor.X + 11, visor.Y + 14, 8, 8);
                g.FillEllipse(eye, visor.X + 37, visor.Y + 14, 8, 8);
            }
        }

        using (var ap = new Pen(Color.FromArgb(203, 213, 225), 2f))
            g.DrawLine(ap, cx, y - 70, cx, y - 86);
        using (var ad = new SolidBrush(Color.FromArgb(96, 165, 250)))
            g.FillEllipse(ad, cx - 5, y - 96, 10, 10);

        float t = heroTick / 12f;
        DrawCube(g, cx + 118, y - 30 + (int)(Math.Sin(t) * 8), 18, Color.FromArgb(120, 191, 219, 254));
        DrawCube(g, cx - 130, y + 10 + (int)(Math.Cos(t * 0.9) * 10), 14, Color.FromArgb(100, 147, 197, 253));
    }

    private static void DrawCube(Graphics g, int x, int y, int s, Color c)
    {
        var pts = new[] { new Point(x + s / 2, y), new Point(x + s, y + s / 2), new Point(x + s / 2, y + s), new Point(x, y + s / 2) };
        using var b = new SolidBrush(Color.FromArgb(c.A, c));
        g.FillPolygon(b, pts);
        using var p = new Pen(Color.FromArgb(180, 255, 255, 255), 1f);
        g.DrawPolygon(p, pts);
    }

    private static void DrawOutlinedText(Graphics g, string text, Font font, RectangleF rect,
        Color top, Color bottom, Color outline, float width)
    {
        using var path = new GraphicsPath();
        float em = font.SizeInPoints * g.DpiY / 72f;
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };
        path.AddString(text, font.FontFamily, (int)font.Style, em, rect, sf);
        using (var pen = new Pen(outline, width) { LineJoin = LineJoin.Round })
            g.DrawPath(pen, path);
        using var lg = new LinearGradientBrush(rect, top, bottom, 90f);
        g.FillPath(lg, path);
    }


    // WinForms Panel paints double-buffered=false by default; Control.DoubleBuffered is protected, so the repo's
    // existing reflection setter is reused rather than subclassing every panel here.
    private static void SetDoubleBuffered(Control c)
    {
        if (c == null) return;
        try
        {
            typeof(Control).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty |
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic,
                null, c, new object[] { true });
        }
        catch { }
    }

    // rounded-rect paint helpers
    private static void AddRounded(System.Drawing.Drawing2D.GraphicsPath path, Rectangle r, int rad)
    {
        int d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d < 2) { path.AddRectangle(r); return; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
    }

    private static void FillRounded(Graphics g, Brush b, Rectangle r, int rad)
    {
        using var p = new System.Drawing.Drawing2D.GraphicsPath();
        AddRounded(p, r, rad);
        g.FillPath(b, p);
    }

    private static void DrawRounded(Graphics g, Pen p, Rectangle r, int rad)
    {
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        AddRounded(path, r, rad);
        g.DrawPath(p, path);
    }

    private static void DrawGlow(Graphics g, Rectangle bounds, Color center)
    {
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddEllipse(bounds);
        using var br = new System.Drawing.Drawing2D.PathGradientBrush(path)
        {
            CenterColor = center,
            SurroundColors = new[] { Color.FromArgb(0, center.R, center.G, center.B) }
        };
        g.FillPath(br, path);
    }

    // rounded input field: wrapper panel (border/glow) + borderless textbox
    private TextBox MakeField(int x, int y, int w, int h, string placeholder, out Panel result)
    {
        var wrap = new Panel
        {
            Location = new Point(x, y),
            Size = new Size(w, h),
            BackColor = Color.White,
            Padding = new Padding(18, 8, 14, 2)   // left-aligned edit text, DFT-style
        };
        SetDoubleBuffered(wrap);
        wrap.Region = System.Drawing.Region.FromHrgn(CreateRoundRectRgn(0, 0, w, h, 24, 24));
        var tb = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 11.5f),
            BackColor = Color.White,
            ForeColor = Color.FromArgb(15, 23, 42),
            MaxLength = 120,
            TextAlign = HorizontalAlignment.Left,
            Text = placeholder
        };
        tb.ForeColor = Color.FromArgb(100, 116, 139);
        tb.GotFocus += (_, _) =>
        {
            wrap.Tag = true;
            wrap.Invalidate();
            if (tb.Text == placeholder) { tb.Text = ""; tb.ForeColor = Color.FromArgb(15, 23, 42); }
        };
        tb.LostFocus += (_, _) =>
        {
            wrap.Tag = false;
            wrap.Invalidate();
            if (string.IsNullOrWhiteSpace(tb.Text)) { tb.Text = placeholder; tb.ForeColor = Color.FromArgb(100, 116, 139); }
        };
        wrap.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool on = wrap.Tag is true;
            if (on)
            {
                using var glow = new Pen(Color.FromArgb(70, 34, 197, 94), 5f);
                DrawRounded(g, glow, new Rectangle(2, 2, wrap.Width - 5, wrap.Height - 5), 12);
            }
            using var p = new Pen(on ? Color.FromArgb(34, 197, 94) : Color.FromArgb(203, 213, 225), on ? 2f : 1.4f);
            DrawRounded(g, p, new Rectangle(1, 1, wrap.Width - 3, wrap.Height - 3), 12);
            // inner bevel — sunken field (dark top, light bottom)
            using (var soft = new Pen(Color.FromArgb(18, 15, 23, 42)))
                g.DrawLine(soft, 16, 3, wrap.Width - 16, 3);
        };
        wrap.Controls.Add(tb);
        result = wrap;
        return tb;
    }

    private int HitTitleButton(Point p)
    {
        int bw = 44;
        if (p.Y < 0 || p.Y > panelTitle.Height) return 0;
        if (p.X >= panelTitle.Width - bw) return 2;                 // close
        if (p.X >= panelTitle.Width - bw * 2) return 1;             // minimize
        return 0;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        base.OnKeyDown(e);
    }

    private void ToggleRegisterMode(bool on)
    {
        registerMode = on;
        lnkForgot.Enabled = !on;
        if (on)
        {
            lnkRegister.Text = "Already have account?  Login  Here";
            lnkRegister.Links.Clear();
            lnkRegister.Links.Add(21, 5, "login");
            lblStatus.Text = "Register mode — Email + Password (8–256) → Admin approve မှ ဝင်ရ";
            txtEmail.Clear();
            txtPassword.Clear();
            chkRemember.Checked = false;
            txtEmail.Focus();
        }
        else
        {
            lnkRegister.Text = "Account မရှိသေးပါ — Register Here";
            lnkRegister.Links.Clear();
            lnkRegister.Links.Add(22, 14, "register");
            lblStatus.Text = "License sign-in — admin creates accounts";
            string saved2 = LocalLogin.SavedEmail() ?? "";
            if (!string.IsNullOrEmpty(saved2)) txtEmail.Text = saved2;
            txtPassword.Clear();
            txtPassword.Focus();
        }
        btnLogin.Invalidate();
        panelCard.Invalidate();
    }

    private async Task OnLoginAsync()
    {
        if (loading) return;
        loading = true;
        btnLogin.Enabled = false;
        loadFrames = 0;
        loadTimer.Start();
        txtEmail.Enabled = false;
        txtPassword.Enabled = false;
        chkRemember.Enabled = false;
        lnkRegister.Enabled = false;
        lnkForgot.Enabled = false;
        lblStatus.ForeColor = TextMuted;
        lblStatus.Text = registerMode ? "Registering..." : "Loading — checking license server...";
        try
        {
            // minimum loading UX so user sees spinner
            bool remember = chkRemember.Checked;   // UI thread မှာယူ (background မှာ Control မထိ)
            var work = Task.Run(async () =>
            {
                string email = txtEmail.Text.Trim();
                string pw = txtPassword.Text == PasswordPlaceholder ? "" : txtPassword.Text;

                if (registerMode)
                {
                    var reg = await LicenseClient.RegisterAsync(email, pw);
                    return (reg, (LicenseClient.Result)null);
                }

                // remember=true → server က auto-login token ပြန်ပေးမယ် (password မသိမ်းရ)
                var result = await LicenseClient.LoginAsync(email, pw, remember);
                return ((LicenseClient.Result)null, result);
            });

            await Task.Delay(800); // show loading at least 0.8s
            var (regRes, loginRes) = await work;

            if (registerMode)
            {
                lblStatus.ForeColor = regRes.Ok ? Success : Danger;
                lblStatus.Text = regRes.Message;
                if (regRes.Ok)
                {
                    ToggleRegisterMode(false);
                    txtEmail.Text = txtEmail.Text; // keep
                    lblStatus.ForeColor = Success;
                    lblStatus.Text = "Registered — Admin approval စောင့်ဆိုင်းပါ";
                }
                return;
            }

            if (!loginRes.Ok)
            {
                lblStatus.Text = loginRes.Message;
                lblStatus.ForeColor = Danger;
                txtPassword.SelectAll();
                txtPassword.Focus();
                return;
            }

            // Client-side expiry enforce — server မှာလည်း block ပေမဲ့ client clock နဲ့ ပြန်စစ်
            bool expired = loginRes.DaysLeft <= 0;
            if (!expired && DateTime.TryParse(loginRes.ExpiresAt, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out DateTime expCli))
            {
                DateTime expUtc = expCli.Kind == DateTimeKind.Local
                    ? expCli.ToUniversalTime()
                    : DateTime.SpecifyKind(expCli, DateTimeKind.Utc);
                expired = expUtc <= DateTime.UtcNow;
            }
            if (expired)
            {
                lblStatus.Text = "Subscription သက်တမ်းကုန်ပြီ — admin renew လုပ်ပါ";
                lblStatus.ForeColor = Danger;
                txtPassword.SelectAll();
                txtPassword.Focus();
                return;
            }

            string email2 = txtEmail.Text.Trim();
            // Remember me → server auto-login token ကို DPAPI နဲ့ သိမ်းတယ် + prefill password ကိုလည်း
            // သီးခြား DPAPI blob နဲ့ သိမ်းတယ် (login screen အမြဲပြ — ဖွင့်တိုင်း password ကို prefill)။
            // Remember me မညီရင် နှစ်ခုလုံး ဖျက်။
            if (chkRemember.Checked)
            {
                if (!string.IsNullOrEmpty(loginRes.AutoToken)) LocalLogin.SaveRememberedToken(email2, loginRes.AutoToken);
                LocalLogin.SavePrefillPassword(email2, txtPassword.Text);
            }
            else
            {
                LocalLogin.ClearRemembered();
                LocalLogin.ClearPrefillPassword();
            }

            CompleteLogin(email2, loginRes);
            await Task.Delay(300); // brief success pause
            if (!await EnforceUpdateGateAsync()) return;   // update gate — block ဆို app ပိတ်
            DialogResult = DialogResult.OK;
            Close();
        }
        finally
        {
            loadTimer.Stop();
            loading = false;
            btnLogin.Enabled = true;
            txtEmail.Enabled = true;
            txtPassword.Enabled = true;
            chkRemember.Enabled = true;
            lnkRegister.Enabled = true;
            lnkForgot.Enabled = !registerMode;
            btnLogin.Invalidate();
        }
    }

    // ===== LOGIN UPDATE GATE =====
    // gate logic က UpdateChecker.EnforceGateAsync (token auto-login လမ်းကြောင်းနဲ့ shared) —
    // ဒီမှာ status label / progress bar UI ကိုပဲ ချိတ်တယ်
    private async Task<bool> EnforceUpdateGateAsync()
    {
        string oldTitle = Text;
        return await UpdateChecker.EnforceGateAsync(this,
            (phase, text) =>
            {
                lblStatus.ForeColor = phase switch
                {
                    GatePhase.CheckFailed => Danger,
                    GatePhase.Downloading => Accent,
                    GatePhase.Verified => Success,
                    _ => TextMuted
                };
                lblStatus.Text = text;
                Text = phase is GatePhase.Downloading or GatePhase.Verified ? text : oldTitle;
            },
            pct =>
            {
                updBar.Width = 150;
                updBar.Visible = true;
                if (pct > updBar.Value && pct <= 100) updBar.Value = pct;
            });
    }

    // login OK → Form1 ကိုပြဖို့ fields ဖြည့်
    private void CompleteLogin(string email, LicenseClient.Result res)
    {
        LoginEmail = email;
        LoginPlan = res.Plan;
        LoginExpiresAt = res.ExpiresAt;
        LoginDaysLeft = res.DaysLeft;

        string plan = string.IsNullOrEmpty(res.Plan) ? "" : " [" + res.Plan + "]";
        string days = res.DaysLeft > 0 ? " · " + res.DaysLeft + "d left" : "";
        lblStatus.ForeColor = Success;
        lblStatus.Text = "Login OK" + plan + days;
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);
}
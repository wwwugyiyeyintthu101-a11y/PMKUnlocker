#nullable disable
using System.Drawing.Drawing2D;
using System.Drawing.Text;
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
    private Label lblHead;
    private Label lblSub;
    private Panel panelBlue;
    private bool registerMode;
    private bool loading;
    private System.Windows.Forms.Timer loadTimer;
    private int loadFrames;
    private ProgressBar updBar;
    private bool btnHover;
    private int titleHover;
    private System.Windows.Forms.Timer heroTimer;
    private int heroTick;
    private static PrivateFontCollection displayFonts;
    private static FontFamily displayFamily;
    private static IntPtr displayFontPtr;
    private static readonly Font FTitleBig;
    private static readonly Font FHead3;
    private static readonly Font FSub3;

    static LoginForm()
    {
        EnsureDisplayFont();
        FTitleBig = new Font(displayFamily, 52f, FontStyle.Regular);
        FHead3 = new Font("Segoe UI", 17f, FontStyle.Bold);
        FSub3 = new Font("Segoe UI", 9f);
    }

    // The rounded display face from the reference (Fredoka One, OFL) ships inside the assembly;
    // without it the GDI+ fallback keeps the same layout with a heavier system face.
    private static void EnsureDisplayFont()
    {
        if (displayFamily != null) return;
        try
        {
            var asm = typeof(LoginForm).Assembly;
            string res = null;
            foreach (var n in asm.GetManifestResourceNames())
                if (n.EndsWith("FredokaOne-Regular.ttf", StringComparison.OrdinalIgnoreCase)) { res = n; break; }
            if (res != null)
            {
                using var s = asm.GetManifestResourceStream(res);
                if (s != null)
                {
                    var bytes = new byte[s.Length];
                    int read = 0;
                    while (read < bytes.Length) read += s.Read(bytes, read, bytes.Length - read);
                    displayFontPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(bytes.Length);
                    System.Runtime.InteropServices.Marshal.Copy(bytes, 0, displayFontPtr, bytes.Length);
                    displayFonts = new PrivateFontCollection();
                    displayFonts.AddMemoryFont(displayFontPtr, bytes.Length);
                    if (displayFonts.Families.Length > 0) displayFamily = displayFonts.Families[0];
                }
            }
        }
        catch { }
        if (displayFamily == null) displayFamily = new FontFamily("Segoe UI Black");
    }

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
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(780, 648);
        BackColor = Color.FromArgb(74, 90, 245);
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "PMK Mobile Tool";

        Paint += (_, e) => PaintChrome(e.Graphics);
        MouseDown += ChromeMouseDown;
        MouseMove += ChromeMouseMove;
        MouseClick += ChromeMouseClick;
        MouseLeave += (_, _) =>
        {
            if (titleHover != 0) { titleHover = 0; InvalidateChromeButtons(); }
        };

        // ---------- blue card: character + form ----------
        panelBlue = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(780, 648),
            BackColor = Color.FromArgb(74, 90, 245)
        };
        SetDoubleBuffered(panelBlue);
        panelBlue.Paint += (_, e) => PaintBlueCard(e.Graphics);
        panelBlue.MouseDown += ChromeMouseDown;
        panelBlue.MouseMove += ChromeMouseMove;
        panelBlue.MouseClick += ChromeMouseClick;
        panelBlue.MouseLeave += (_, _) =>
        {
            if (titleHover != 0) { titleHover = 0; InvalidateChromeButtons(); }
        };
        Controls.Add(panelBlue);

        lblHead = new Label
        {
            Text = "Sign in",
            Bounds = new Rectangle(150, 50, 450, 32),
            Font = FHead3,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter
        };
        lblSub = new Label
        {
            Text = "Welcome back — sign in to continue",
            Bounds = new Rectangle(125, 84, 500, 20),
            Font = FSub3,
            ForeColor = Color.FromArgb(226, 232, 255),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter
        };

        var lblEmail = new Label
        {
            Text = "E-mail address?",
            Bounds = new Rectangle(225, 116, 300, 16),
            Font = FLbl,
            ForeColor = Color.FromArgb(226, 232, 255),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft
        };
        txtEmail = MakeField(225, 134, 300, 44, "E-mail Address", out var emailWrap, 1);

        var lblPass = new Label
        {
            Text = "Password?",
            Bounds = new Rectangle(225, 190, 260, 16),
            Font = FLbl,
            ForeColor = Color.FromArgb(226, 232, 255),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft
        };
        txtPassword = MakeField(225, 208, 260, 44, PasswordPlaceholder, out var passWrap, 2);
        txtPassword.UseSystemPasswordChar = false;

        var chkShow = new CheckBox
        {
            Text = "Show",
            Location = new Point(495, 216),
            AutoSize = true,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9f),
            Cursor = Cursors.Hand
        };
        chkShow.CheckedChanged += (_, _) =>
            txtPassword.UseSystemPasswordChar = !chkShow.Checked && txtPassword.Text != PasswordPlaceholder;
        txtPassword.GotFocus += (_, _) => txtPassword.UseSystemPasswordChar = !chkShow.Checked;
        txtPassword.LostFocus += (_, _) =>
            txtPassword.UseSystemPasswordChar = !chkShow.Checked && txtPassword.Text != PasswordPlaceholder;

        chkRemember = new ToggleSwitch
        {
            Location = new Point(225, 262),
            Size = new Size(150, 24),
            ForeColor = Color.White,
            Checked = false
        };

        lnkForgot = new LinkLabel
        {
            Text = "Forgot password?",
            Location = new Point(405, 262),
            AutoSize = true,
            LinkColor = Color.FromArgb(219, 234, 254),
            ActiveLinkColor = Color.White,
            Font = FSub3,
            Cursor = Cursors.Hand
        };
        lnkForgot.LinkClicked += (_, _) =>
        {
            string mail = txtEmail.Text.Trim();
            if (mail == "E-mail Address") mail = "";
            new PasswordResetForm(mail).ShowDialog(this);
        };

        btnLogin = new Button
        {
            Bounds = new Rectangle(225, 296, 300, 46),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(34, 197, 94),
            ForeColor = Color.White,
            Font = FBtn,
            Cursor = Cursors.Hand,
            TabStop = false
        };
        btnLogin.FlatAppearance.BorderSize = 0;
        btnLogin.Click += async (_, _) => await OnLoginAsync();
        btnLogin.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, 301, 47, 18, 18));
        btnLogin.Paint += (_, e) => PaintLoginButton(e.Graphics);
        btnLogin.MouseEnter += (_, _) => { if (btnLogin.Enabled && !loading) { btnHover = true; btnLogin.Invalidate(); } };
        btnLogin.MouseLeave += (_, _) => { btnHover = false; btnLogin.Invalidate(); };
        btnLogin.EnabledChanged += (_, _) => btnLogin.Invalidate();

        lnkRegister = new LinkLabel
        {
            Text = "No account yet?  Register Here",
            Location = new Point(225, 372),
            AutoSize = true,
            LinkColor = Color.FromArgb(219, 234, 254),
            ActiveLinkColor = Color.White,
            ForeColor = Color.FromArgb(226, 232, 255),
            Font = new Font("Segoe UI", 9.5f),
            Cursor = Cursors.Hand
        };
        lnkRegister.Links.Clear();
        int regIdx = lnkRegister.Text.IndexOf("Register Here", StringComparison.Ordinal);
        if (regIdx >= 0) lnkRegister.Links.Add(regIdx, "Register Here".Length, "register");
        lnkRegister.LinkClicked += (_, _) => ToggleRegisterMode(!registerMode);

        panelBlue.Controls.AddRange(new Control[]
        {
            lblHead, lblSub, lblEmail, emailWrap, lblPass, passWrap, chkShow,
            chkRemember, lnkForgot, btnLogin, lnkRegister
        });

        // status sits on the page under the card
        lblStatus = new Label
        {
            Text = "License sign-in — admin creates accounts",
            Bounds = new Rectangle(30, 588, 720, 22),
            Font = FSub3,
            ForeColor = Color.FromArgb(134, 239, 172),
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter
        };
        Controls.Add(lblStatus);

        updBar = new ProgressBar
        {
            Bounds = new Rectangle(690, 590, 70, 10),
            Visible = false,
            Style = ProgressBarStyle.Continuous
        };
        Controls.Add(updBar);

        heroTimer = new System.Windows.Forms.Timer { Interval = 40 };
        heroTimer.Tick += (_, _) =>
        {
            heroTick++;
            panelBlue.Invalidate(new Rectangle(0, 110, 430, 510));
        };
        heroTimer.Start();

        // loading spinner timer
        loadTimer = new System.Windows.Forms.Timer { Interval = 120 };
        loadTimer.Tick += (_, _) => { loadFrames = (loadFrames + 1) % 3; btnLogin.Invalidate(); };

        FormClosed += (_, _) =>
        {
            loadTimer.Stop(); loadTimer.Dispose();
            heroTimer.Stop(); heroTimer.Dispose();
        };

        AcceptButton = btnLogin;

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

        // the card now fills the window: centre the form block inside it
        foreach (Control child in panelBlue.Controls) { child.Top += 104; child.Left += 120; }
        panelBlue.SendToBack();

        // the "forgot" link hugs the right edge of the field column
        lnkForgot.Left = 225 + 120 + 300 - lnkForgot.PreferredWidth;
    }

    // ---------------- custom paint ----------------

    private void PaintChrome(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Color.FromArgb(74, 90, 245)))
            g.FillRectangle(bg, ClientRectangle);
    }

    private void InvalidateChromeButtons()
    {
        var r = new Rectangle(Width - 100, 0, 100, 52);
        Invalidate(r);
        panelBlue.Invalidate(r);
    }

    private void DrawWindowButtons(Graphics g)
    {
        int bw = 46;
        var minR = new Rectangle(Width - bw * 2, 0, bw, 52);
        var closeR = new Rectangle(Width - bw, 0, bw, 52);
        if (titleHover == 1)
        {
            using var hb = new SolidBrush(Color.FromArgb(32, 255, 255, 255));
            FillRounded(g, hb, minR, 6);
        }
        if (titleHover == 2)
        {
            using var cb = new SolidBrush(Color.FromArgb(225, 220, 38, 38));
            FillRounded(g, cb, closeR, 6);
        }
        using var p = new Pen(Color.FromArgb(210, 255, 255, 255), 1.6f);
        int cx = minR.X + bw / 2, cy = 26;
        g.DrawLine(p, cx - 7, cy, cx + 7, cy);
        int ex = closeR.X + bw / 2;
        g.DrawLine(p, ex - 6, cy - 6, ex + 6, cy + 6);
        g.DrawLine(p, ex + 6, cy - 6, ex - 6, cy + 6);
    }

    private void ChromeMouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || HitTitleButton(e.Location) != 0) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
    }

    private void ChromeMouseMove(object sender, MouseEventArgs e)
    {
        int h = HitTitleButton(e.Location);
        if (h != titleHover)
        {
            titleHover = h;
            InvalidateChromeButtons();
        }
    }

    private void ChromeMouseClick(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        int h = HitTitleButton(e.Location);
        if (h == 2) { DialogResult = DialogResult.Cancel; Close(); }
        else if (h == 1) WindowState = FormWindowState.Minimized;
    }

    private void PaintBlueCard(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Color.FromArgb(74, 90, 245)))
            g.FillRectangle(bg, panelBlue.ClientRectangle);

        DrawCharacter(g, 244, 570);
        DrawWindowButtons(g);


    }

    private void DrawCharacter(Graphics g, int cx, int ground)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float t = heroTick;
        int restCx = cx;

        // entrance: he runs in from off the left edge of the window
        bool entrance = heroTick < 118;
        float ek = Math.Clamp(heroTick / 112f, 0f, 1f);
        float ee = 1f - (float)Math.Pow(1 - ek, 3);
        float stepF = entrance ? (float)Math.Sin(heroTick / 3.4) : 0f;
        int swing = (int)Math.Round(stepF * 6f);
        int liftL = (int)Math.Round(Math.Max(0f, stepF) * 30f);
        int liftR = (int)Math.Round(Math.Max(0f, -stepF) * 30f);

        int bob = entrance
            ? (int)Math.Round(-Math.Abs(stepF) * 8.0)
            : (int)Math.Round(Math.Sin(t / 16.0) * 3.4);
        int gy = ground + bob;
        float tilt = entrance ? 10f : (float)(Math.Sin(t / 47.0) * 2.6);
        if (entrance) cx = (int)Math.Round(-130 + (restCx + 130) * ee);
        else cx += (int)Math.Round(Math.Sin(t / 74.0) * 2.6);
        int lookX = (int)Math.Round(Math.Sin(t / 95.0) * 2.0);
        bool wave = heroTick > 130 && (heroTick % 400) < 84;
        float waveAngle = (float)(Math.Sin(heroTick / 2.6) * 20.0);

        var ink = Color.FromArgb(31, 33, 42);
        var skin = Color.FromArgb(246, 201, 164);
        var skinShade = Color.FromArgb(224, 168, 128);
        var hair = Color.FromArgb(34, 27, 23);
        var shirt = Color.FromArgb(253, 254, 255);
        var shirtShade = Color.FromArgb(226, 234, 248);
        var pants = Color.FromArgb(45, 48, 60);
        var pantsShade = Color.FromArgb(29, 31, 40);
        var shoe = Color.FromArgb(26, 28, 34);

        // ground shadow, breathing with the bob
        using (var sh = new SolidBrush(Color.FromArgb(30, 10, 14, 44)))
            g.FillEllipse(sh, cx - 60 + bob, gy - 8, 120, 18);
        using (var sh = new SolidBrush(Color.FromArgb(16, 10, 14, 44)))
            g.FillEllipse(sh, cx - 72 + bob, gy - 6, 144, 12);

        // dust kicked up by the entrance run
        if (entrance)
        {
            int puff = (int)(64 * (1f - ee));
            for (int i = 0; i < 3; i++)
            {
                using (var dust = new SolidBrush(Color.FromArgb(Math.Max(0, puff - i * 10), 226, 232, 252)))
                    g.FillEllipse(dust, cx - 74 - i * 20, gy - 12 - i * 5, 20 + i * 10, 12 + i * 4);
            }
        }

        // shoes
        DrawCartoonShoe(g, cx - 52, gy - 30 - liftL, -4f, shoe, ink);
        DrawCartoonShoe(g, cx + 4, gy - 28 - liftR, 4f, shoe, ink);

        // legs
        DrawOutlinedLimb(g, new PointF(cx - 12, gy - 150), new PointF(cx - 16, gy - 92 - liftL * 0.45f), 24f, pants, pantsShade, ink);
        DrawOutlinedLimb(g, new PointF(cx - 16, gy - 92 - liftL * 0.45f), new PointF(cx - 21, gy - 38 - liftL), 17f, pants, pantsShade, ink);
        DrawOutlinedLimb(g, new PointF(cx + 12, gy - 150), new PointF(cx + 16, gy - 92 - liftR * 0.45f), 24f, pants, pantsShade, ink);
        DrawOutlinedLimb(g, new PointF(cx + 16, gy - 92 - liftR * 0.45f), new PointF(cx + 21, gy - 38 - liftR), 17f, pants, pantsShade, ink);
        using (var crease = new Pen(Color.FromArgb(90, 120, 126, 152), 1.8f))
        {
            g.DrawLine(crease, cx - 20, gy - 124, cx - 23, gy - 96);
            g.DrawLine(crease, cx + 20, gy - 124, cx + 23, gy - 96);
        }

        // hips + belt
        var hips = new Rectangle(cx - 28, gy - 152, 56, 34);
        using (var hb = new SolidBrush(pants))
            FillRounded(g, hb, hips, 11);
        using (var hp = new Pen(ink, 2.6f))
            g.DrawPath(hp, RoundedRect(hips, 11));
        using (var belt = new SolidBrush(Color.FromArgb(30, 32, 42)))
            FillRounded(g, belt, new Rectangle(cx - 26, gy - 154, 52, 8), 3);
        using (var buckle = new SolidBrush(Color.FromArgb(212, 184, 132)))
            FillRounded(g, buckle, new Rectangle(cx - 5, gy - 153, 10, 6), 2);

        // shirt
        using (var shirtPath = new GraphicsPath())
        {
            shirtPath.AddBezier(cx - 14, gy - 232, cx - 33, gy - 234, cx - 48, gy - 230, cx - 50, gy - 214);
            shirtPath.AddBezier(cx - 50, gy - 214, cx - 52, gy - 196, cx - 42, gy - 168, cx - 36, gy - 150);
            shirtPath.AddLine(cx - 36, gy - 150, cx + 36, gy - 150);
            shirtPath.AddLine(cx + 36, gy - 150, cx + 42, gy - 168);
            shirtPath.AddBezier(cx + 42, gy - 170, cx + 52, gy - 196, cx + 50, gy - 214, cx + 50, gy - 214);
            shirtPath.AddBezier(cx + 50, gy - 214, cx + 48, gy - 230, cx + 33, gy - 234, cx + 14, gy - 232);
            shirtPath.AddBezier(cx + 14, gy - 232, cx + 6, gy - 228, cx - 6, gy - 228, cx - 14, gy - 232);
            shirtPath.CloseFigure();

            using (var sb = new SolidBrush(shirt))
                g.FillPath(sb, shirtPath);

            var saved = g.Clip;
            g.SetClip(shirtPath, CombineMode.Intersect);
            using (var side = new SolidBrush(Color.FromArgb(26, 146, 166, 206)))
            {
                g.FillRectangle(side, cx - 54, gy - 236, 14, 84);
                g.FillRectangle(side, cx + 40, gy - 236, 14, 84);
            }
            g.Clip = saved;
            using (var sp = new Pen(ink, 2.6f))
                g.DrawPath(sp, shirtPath);
        }

        using (var placket = new Pen(Color.FromArgb(64, 150, 164, 196), 2f))
            g.DrawLine(placket, cx, gy - 228, cx, gy - 154);
        using (var btn = new SolidBrush(Color.FromArgb(190, 204, 226)))
        {
            g.FillEllipse(btn, cx - 3, gy - 214, 6, 6);
            g.FillEllipse(btn, cx - 3, gy - 190, 6, 6);
            g.FillEllipse(btn, cx - 3, gy - 166, 6, 6);
        }
        // breast pocket
        using (var pocket = new Pen(Color.FromArgb(96, 148, 162, 194), 1.8f))
        {
            g.DrawLine(pocket, cx + 12, gy - 200, cx + 26, gy - 200);
            g.DrawLine(pocket, cx + 12, gy - 200, cx + 12, gy - 184);
            g.DrawLine(pocket, cx + 26, gy - 200, cx + 26, gy - 184);
        }

        // sleeves in front, with a seam where they meet the body
        if (entrance)
        {
            DrawOutlinedLimb(g, new PointF(cx - 46, gy - 210), new PointF(cx - 62, gy - 190 + liftL * 0.30f), 21f, shirt, shirtShade, ink);
            DrawOutlinedLimb(g, new PointF(cx - 62, gy - 190 + liftL * 0.30f), new PointF(cx - 44, gy - 182 + liftL * 0.62f), 17f, shirt, shirtShade, ink);
            DrawOutlinedLimb(g, new PointF(cx + 46, gy - 210), new PointF(cx + 62, gy - 190 + liftR * 0.30f), 21f, shirt, shirtShade, ink);
            DrawOutlinedLimb(g, new PointF(cx + 62, gy - 190 + liftR * 0.30f), new PointF(cx + 44, gy - 182 + liftR * 0.62f), 17f, shirt, shirtShade, ink);
        }
        else if (!wave)
        {
            DrawOutlinedLimb(g, new PointF(cx - 46, gy - 210), new PointF(cx - 50, gy - 168), 21f, shirt, shirtShade, ink);
            DrawOutlinedLimb(g, new PointF(cx - 50, gy - 168), new PointF(cx - 32, gy - 148), 17f, shirt, shirtShade, ink);
        }
        else
        {
            DrawOutlinedLimb(g, new PointF(cx - 46, gy - 210), new PointF(cx - 70, gy - 196), 21f, shirt, shirtShade, ink);
            DrawOutlinedLimb(g, new PointF(cx - 70, gy - 196), new PointF(cx - 82, gy - 240), 17f, shirt, shirtShade, ink);
            using (var cuff = new Pen(Color.FromArgb(150, 140, 156, 188), 2f))
                g.DrawLine(cuff, cx - 88, gy - 238, cx - 76, gy - 234);
            var ws = g.Save();
            g.TranslateTransform(cx - 84, gy - 248);
            g.RotateTransform(-waveAngle);
            using (var wh = new SolidBrush(skin))
                g.FillEllipse(wh, -9, -20, 18, 26);
            using (var wp = new Pen(ink, 2.4f))
            {
                g.DrawEllipse(wp, -9, -20, 18, 26);
                g.DrawLine(wp, -5, -16, -5, -6);
                g.DrawLine(wp, 0, -17, 0, -5);
                g.DrawLine(wp, 5, -16, 5, -7);
            }
            g.Restore(ws);
        }
        if (!entrance)
        {
            DrawOutlinedLimb(g, new PointF(cx + 46, gy - 210), new PointF(cx + 50 - swing * 0.4f, gy - 168), 21f, shirt, shirtShade, ink);
            DrawOutlinedLimb(g, new PointF(cx + 50 - swing * 0.4f, gy - 168), new PointF(cx + 32 - swing * 0.5f, gy - 148), 17f, shirt, shirtShade, ink);
        }

        // collar
        using (var collar = new SolidBrush(shirt))
        {
            g.FillPolygon(collar, new PointF[] { new PointF(cx - 15, gy - 231), new PointF(cx - 2, gy - 222), new PointF(cx - 14, gy - 212) });
            g.FillPolygon(collar, new PointF[] { new PointF(cx + 15, gy - 231), new PointF(cx + 2, gy - 222), new PointF(cx + 14, gy - 212) });
        }
        using (var cp = new Pen(ink, 2.4f))
        {
            g.DrawLine(cp, cx - 15, gy - 231, cx - 14, gy - 212);
            g.DrawLine(cp, cx + 15, gy - 231, cx + 14, gy - 212);
            g.DrawLine(cp, cx - 15, gy - 231, cx - 2, gy - 222);
            g.DrawLine(cp, cx + 15, gy - 231, cx + 2, gy - 222);
        }

        // hands resting in the pockets
        if (entrance)
        {
            using (var hand = new SolidBrush(skin))
            {
                g.FillEllipse(hand, cx - 52, gy - 190 + liftL * 0.62f, 17, 16);
                g.FillEllipse(hand, cx + 35, gy - 190 + liftR * 0.62f, 17, 16);
            }
            using (var hp3 = new Pen(ink, 2.4f))
            {
                g.DrawEllipse(hp3, cx - 52, gy - 190 + liftL * 0.62f, 17, 16);
                g.DrawEllipse(hp3, cx + 35, gy - 190 + liftR * 0.62f, 17, 16);
            }
        }
        else
        {
            using (var hand = new SolidBrush(skin))
            {
                if (!wave) g.FillEllipse(hand, cx - 33, gy - 149, 16, 14);
                g.FillEllipse(hand, cx + 17, gy - 149, 16, 14);
            }
            using (var hp2 = new Pen(ink, 2.4f))
            {
                if (!wave) g.DrawEllipse(hp2, cx - 33, gy - 149, 16, 14);
                g.DrawEllipse(hp2, cx + 17, gy - 149, 16, 14);
            }
        }

        // neck
        var neck = new Rectangle(cx - 13, gy - 252, 26, 28);
        using (var nb = new SolidBrush(skinShade))
            FillRounded(g, nb, neck, 9);
        using (var np = new Pen(ink, 2.4f))
            g.DrawPath(np, RoundedRect(neck, 9));

        // head, with a soft idle tilt
        var state = g.Save();
        g.TranslateTransform(cx, gy - 232);
        g.RotateTransform(tilt);
        g.ScaleTransform(1.15f, 1.15f);
        g.TranslateTransform(-cx, -(gy - 232));

        using (var ear = new SolidBrush(skin))
            g.FillEllipse(ear, cx - 39, gy - 274, 14, 24);
        using (var ear = new SolidBrush(skin))
            g.FillEllipse(ear, cx + 25, gy - 274, 14, 24);
        using (var ep = new Pen(ink, 2.3f))
        {
            g.DrawEllipse(ep, cx - 39, gy - 274, 14, 24);
            g.DrawEllipse(ep, cx + 25, gy - 274, 14, 24);
        }

        var head = new Rectangle(cx - 33, gy - 320, 66, 82);
        using (var fb = new SolidBrush(skin))
            FillRounded(g, fb, head, 24);
        using (var fp = new Pen(ink, 2.6f))
            g.DrawPath(fp, RoundedRect(head, 24));
        using (var jaw = new SolidBrush(Color.FromArgb(30, 190, 128, 92)))
            g.FillEllipse(jaw, cx - 18, gy - 254, 36, 10);

        // hair
        using (var hairPath = new GraphicsPath())
        {
            hairPath.AddArc(new Rectangle(cx - 35, gy - 326, 70, 62), 180, 180);
            hairPath.AddBezier(new PointF(cx + 35, gy - 303), new PointF(cx + 22, gy - 296), new PointF(cx - 8, gy - 292), new PointF(cx - 35, gy - 299));
            hairPath.CloseFigure();
            using (var hb = new SolidBrush(hair))
                g.FillPath(hb, hairPath);
            using (var hpn = new Pen(ink, 2.6f))
                g.DrawPath(hpn, hairPath);
            using (var sheen = new SolidBrush(Color.FromArgb(58, 126, 100, 82)))
                g.FillEllipse(sheen, cx - 24, gy - 320, 32, 13);
        }

        // brows
        using (var brow = new Pen(Color.FromArgb(72, 46, 34), 3.2f))
        {
            g.DrawArc(brow, cx - 26, gy - 299, 18, 9, 200, 120);
            g.DrawArc(brow, cx + 8, gy - 299, 18, 9, 200, 120);
        }

        // eyes
        bool blink = (heroTick % 150) < 4;
        if (!blink)
        {
            using (var white = new SolidBrush(Color.White))
            {
                g.FillEllipse(white, cx - 25, gy - 286, 19, 17);
                g.FillEllipse(white, cx + 6, gy - 286, 19, 17);
            }
            using (var iris = new SolidBrush(Color.FromArgb(74, 52, 36)))
            {
                g.FillEllipse(iris, cx - 20 + lookX, gy - 286, 10, 10);
                g.FillEllipse(iris, cx + 11 + lookX, gy - 286, 10, 10);
            }
            using (var pupil = new SolidBrush(Color.FromArgb(18, 13, 10)))
            {
                g.FillEllipse(pupil, cx - 17 + lookX, gy - 283, 6, 6);
                g.FillEllipse(pupil, cx + 14 + lookX, gy - 283, 6, 6);
            }
            using (var glint = new SolidBrush(Color.White))
            {
                g.FillEllipse(glint, cx - 17 + lookX, gy - 285, 4, 4);
                g.FillEllipse(glint, cx + 14 + lookX, gy - 285, 4, 4);
            }
            using (var lid = new Pen(ink, 2.4f))
            {
                g.DrawArc(lid, cx - 25, gy - 288, 19, 17, 190, 150);
                g.DrawArc(lid, cx + 6, gy - 288, 19, 17, 190, 150);
            }
        }
        else
        {
            using var lid = new Pen(ink, 2.8f);
            g.DrawArc(lid, cx - 25, gy - 280, 19, 11, 200, 140);
            g.DrawArc(lid, cx + 6, gy - 280, 19, 11, 200, 140);
        }

        // nose + mouth + blush
        using (var nose = new Pen(Color.FromArgb(120, 176, 112, 78), 2.4f))
            g.DrawArc(nose, cx - 5, gy - 272, 10, 8, 200, 140);
        using (var lip = new Pen(Color.FromArgb(198, 108, 66, 56), 2.8f))
            g.DrawArc(lip, cx - 10, gy - 272, 20, 13, 16, 148);
        using (var blush = new SolidBrush(Color.FromArgb(64, 236, 132, 118)))
        {
            g.FillEllipse(blush, cx - 30, gy - 266, 13, 7);
            g.FillEllipse(blush, cx + 17, gy - 266, 13, 7);
        }
        g.Restore(state);
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void DrawOutlinedLimb(Graphics g, PointF a, PointF b, float width, Color fill, Color shade, Color ink)
    {
        using (var outline = new Pen(ink, width + 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(outline, a, b);
        var box = RectangleF.FromLTRB(Math.Min(a.X, b.X) - width, Math.Min(a.Y, b.Y) - width,
            Math.Max(a.X, b.X) + width, Math.Max(a.Y, b.Y) + width);
        using (var brush = new LinearGradientBrush(box, fill, shade, 0f))
        using (var pen = new Pen(brush, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(pen, a, b);
    }

    private static void DrawCartoonShoe(Graphics g, int x, int y, float angle, Color fill, Color ink)
    {
        var state = g.Save();
        g.TranslateTransform(x + 27, y + 12);
        g.RotateTransform(angle);
        g.TranslateTransform(-(x + 27), -(y + 12));

        var sole = new Rectangle(x, y + 15, 54, 11);
        using (var s = new SolidBrush(Color.FromArgb(18, 20, 27)))
            FillRounded(g, s, sole, 5);

        var body = new Rectangle(x + 1, y + 2, 52, 19);
        using (var b = new SolidBrush(fill))
            FillRounded(g, b, body, 9);
        using (var p = new Pen(ink, 2.4f))
            g.DrawPath(p, RoundedRect(body, 9));

        using (var toe = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
            g.FillEllipse(toe, x + 9, y + 6, 22, 6);
        using (var seam = new Pen(Color.FromArgb(64, 78, 86, 106), 1.6f))
        {
            g.DrawLine(seam, x + 19, y + 5, x + 19, y + 15);
            g.DrawLine(seam, x + 31, y + 5, x + 31, y + 15);
        }
        g.Restore(state);
    }

    private void PaintLoginButton(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rc = new Rectangle(0, 0, btnLogin.Width - 1, btnLogin.Height - 1);
        Color c1, c2;
        if (!btnLogin.Enabled) { c1 = Color.FromArgb(90, 110, 100); c2 = Color.FromArgb(60, 82, 70); }
        else if (btnHover) { c1 = Color.FromArgb(74, 222, 128); c2 = Color.FromArgb(22, 163, 74); }
        else { c1 = Color.FromArgb(48, 209, 110); c2 = Color.FromArgb(22, 163, 74); }

        using (var lg = new LinearGradientBrush(btnLogin.ClientRectangle, c1, c2, 90f))
            FillRounded(g, lg, rc, 10);
        using (var shine = new LinearGradientBrush(new Rectangle(0, 0, btnLogin.Width, 22),
            Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
            FillRounded(g, shine, new Rectangle(2, 2, btnLogin.Width - 4, 20), 8);

        if (loading)
        {
            int cx = btnLogin.Width / 2, cy = btnLogin.Height / 2 - 4;
            for (int i = 0; i < 3; i++)
            {
                int phase = (loadFrames + i) % 3;
                int alpha = phase == 0 ? 255 : phase == 1 ? 140 : 70;
                using var brush = new SolidBrush(Color.FromArgb(alpha, Color.White));
                g.FillEllipse(brush, cx - 44 + i * 12, cy - 4, 8, 8);
            }
            TextRenderer.DrawText(g, registerMode ? "Creating account..." : "Signing in...", FBtn,
                new Rectangle(0, cy + 6, btnLogin.Width, 20), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        else
        {
            TextRenderer.DrawText(g, registerMode ? "Create Account" : "Sign In", FBtn,
                btnLogin.ClientRectangle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    private static void DrawOutlinedText(Graphics g, string text, Font font, float centerX, float topY,
        Color fillTop, Color fillBot, Color inner, float innerW, Color outer, float outerW,
        Color shadow, PointF shadowOff)
    {
        using var path = new GraphicsPath();
        float em = font.SizeInPoints * 96f / 72f;
        path.AddString(text, font.FontFamily, (int)font.Style, em, PointF.Empty, StringFormat.GenericTypographic);
        var b = path.GetBounds();
        float dx = centerX - (b.Left + b.Width / 2f);
        float dy = topY - b.Top;

        if (shadow.A > 0)
        {
            using var sh = (GraphicsPath)path.Clone();
            using (var m = new Matrix())
            {
                m.Translate(dx + shadowOff.X, dy + shadowOff.Y);
                sh.Transform(m);
            }
            using var sb = new SolidBrush(shadow);
            g.FillPath(sb, sh);
        }

        using (var m = new Matrix())
        {
            m.Translate(dx, dy);
            path.Transform(m);
        }

        using (var op = new Pen(outer, outerW) { LineJoin = LineJoin.Round })
            g.DrawPath(op, path);
        using (var ip = new Pen(inner, innerW) { LineJoin = LineJoin.Round })
            g.DrawPath(ip, path);

        var fb = path.GetBounds();
        using var brush = new LinearGradientBrush(
            new RectangleF(fb.X, fb.Y - 2, Math.Max(1f, fb.Width), Math.Max(1f, fb.Height + 4)), fillTop, fillBot, 90f);
        g.FillPath(brush, path);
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
    private TextBox MakeField(int x, int y, int w, int h, string placeholder, out Panel result, int icon = 0)
    {
        var wrap = new Panel
        {
            Location = new Point(x, y),
            Size = new Size(w, h),
            BackColor = Color.White,
            Padding = new Padding(icon > 0 ? 46 : 18, 8, 14, 2)   // icon gutter on the left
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
            DrawFieldIcon(g, icon, wrap.Height);
        };
        wrap.Controls.Add(tb);
        result = wrap;
        return tb;
    }

    private static void DrawFieldIcon(Graphics g, int kind, int h)
    {
        if (kind <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(100, 116, 139), 1.6f);
        if (kind == 1)
        {
            var r = new Rectangle(17, 15, 19, 13);
            g.DrawRectangle(pen, r);
            g.DrawLine(pen, r.Left + 1, r.Top + 1, r.Left + 9, r.Top + 8);
            g.DrawLine(pen, r.Right - 1, r.Top + 1, r.Right - 9, r.Top + 8);
        }
        else
        {
            g.DrawArc(pen, 19, 9, 13, 13, 180, 180);
            var body = new Rectangle(17, 16, 17, 13);
            g.DrawRectangle(pen, body);
            g.DrawLine(pen, body.Left + 8, body.Top + 4, body.Left + 8, body.Top + 8);
        }
    }

    private int HitTitleButton(Point p)
    {
        int bw = 46;
        if (p.Y < 0 || p.Y > 52) return 0;
        if (p.X >= ClientSize.Width - bw) return 2;                 // close
        if (p.X >= ClientSize.Width - bw * 2) return 1;             // minimize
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
            int li = lnkRegister.Text.IndexOf("Login", StringComparison.Ordinal);
            if (li >= 0) lnkRegister.Links.Add(li, 5, "login");
            lblStatus.Text = "Register mode — Email + Password (8–256) → Admin approve မှ ဝင်ရ";
            txtEmail.Clear();
            txtPassword.Clear();
            chkRemember.Checked = false;
            txtEmail.Focus();
        }
        else
        {
            lnkRegister.Text = "No account yet?  Register Here";
            lnkRegister.Links.Clear();
            int ri = lnkRegister.Text.IndexOf("Register Here", StringComparison.Ordinal);
            if (ri >= 0) lnkRegister.Links.Add(ri, "Register Here".Length, "register");
            lblStatus.Text = "License sign-in — admin creates accounts";
            string saved2 = LocalLogin.SavedEmail() ?? "";
            if (!string.IsNullOrEmpty(saved2)) txtEmail.Text = saved2;
            txtPassword.Clear();
            txtPassword.Focus();
        }
        lblHead.Text = on ? "Create account" : "Sign in";
        btnLogin.Invalidate();
        panelBlue.Invalidate();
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
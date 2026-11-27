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
        BackColor = Color.FromArgb(5, 5, 8);
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "PMK Mobile Tool";

        Paint += (_, e) => PaintChrome(e.Graphics);
        MouseDown += ChromeMouseDown;
        MouseMove += ChromeMouseMove;
        MouseClick += ChromeMouseClick;
        MouseLeave += (_, _) =>
        {
            if (titleHover != 0) { titleHover = 0; Invalidate(new Rectangle(Width - 100, 0, 100, 52)); }
        };

        // ---------- blue card: character + form ----------
        panelBlue = new Panel
        {
            Location = new Point(30, 104),
            Size = new Size(720, 476),
            BackColor = Color.FromArgb(74, 90, 245)
        };
        SetDoubleBuffered(panelBlue);
        panelBlue.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, 721, 477, 44, 44));
        panelBlue.Paint += (_, e) => PaintBlueCard(e.Graphics);
        panelBlue.MouseDown += ChromeMouseDown;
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
            Bounds = new Rectangle(60, 588, 540, 22),
            Font = FSub3,
            ForeColor = Color.FromArgb(134, 239, 172),
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter
        };
        Controls.Add(lblStatus);

        updBar = new ProgressBar
        {
            Bounds = new Rectangle(612, 593, 108, 10),
            Visible = false,
            Style = ProgressBarStyle.Continuous
        };
        Controls.Add(updBar);

        // loading spinner timer
        loadTimer = new System.Windows.Forms.Timer { Interval = 120 };
        loadTimer.Tick += (_, _) => { loadFrames = (loadFrames + 1) % 3; btnLogin.Invalidate(); };

        heroTimer = new System.Windows.Forms.Timer { Interval = 70 };
        heroTimer.Tick += (_, _) =>
        {
            heroTick++;
            panelBlue.Invalidate(new Rectangle(58, 118, 194, 372));
        };
        heroTimer.Start();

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

        // the "forgot" link hugs the right edge of the field column
        lnkForgot.Left = 225 + 300 - lnkForgot.PreferredWidth;
    }

    // ---------------- custom paint ----------------

    private void PaintChrome(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Color.FromArgb(5, 5, 8)))
            g.FillRectangle(bg, ClientRectangle);

        DrawOutlinedText(g, "PMK Login Form", FTitleBig, Width / 2f, 6f,
            Color.FromArgb(255, 235, 138), Color.FromArgb(255, 190, 40),
            Color.FromArgb(255, 250, 238), 4.5f,
            Color.FromArgb(249, 115, 22), 8.5f,
            Color.FromArgb(120, 40, 8), new PointF(4, 5));

        DrawWindowButtons(g);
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
            Invalidate(new Rectangle(Width - 100, 0, 100, 52));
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
        DrawCharacter(g, 158, 466);

        // the small step pill under the button, straight from the reference
        using (var white = new SolidBrush(Color.White))
            FillRounded(g, white, new Rectangle(425, 354, 100, 12), 6);
        using (var blue = new SolidBrush(Color.FromArgb(74, 90, 245)))
            FillRounded(g, blue, new Rectangle(428, 357, 30, 6), 3);
    }

    private void DrawCharacter(Graphics g, int cx, int ground)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float bob = (float)Math.Sin(heroTick / 15.0) * 1.2f;
        int gy = ground + (int)bob;

        var skinHi = Color.FromArgb(248, 210, 178);
        var skinMid = Color.FromArgb(226, 172, 132);
        var skinLo = Color.FromArgb(182, 122, 88);
        var shirtHi = Color.FromArgb(255, 255, 255);
        var shirtLo = Color.FromArgb(182, 198, 222);
        var navyHi = Color.FromArgb(62, 72, 106);
        var navyLo = Color.FromArgb(20, 25, 42);

        // contact shadow
        using (var s1 = new SolidBrush(Color.FromArgb(20, 8, 12, 44)))
            g.FillEllipse(s1, cx - 78, gy - 12, 156, 24);
        using (var s2 = new SolidBrush(Color.FromArgb(38, 8, 12, 44)))
            g.FillEllipse(s2, cx - 54, gy - 8, 108, 16);

        // shoes
        DrawShoe(g, cx - 58, gy - 25, -4f);
        DrawShoe(g, cx + 4, gy - 23, 4f);

        // trousers
        DrawCapsule(g, new PointF(cx - 17, gy - 194), new PointF(cx - 21, gy - 118), 26f, navyHi, navyLo);
        DrawCapsule(g, new PointF(cx - 21, gy - 118), new PointF(cx - 26, gy - 30), 18f, navyHi, navyLo);
        DrawCapsule(g, new PointF(cx + 17, gy - 194), new PointF(cx + 21, gy - 118), 26f, navyHi, navyLo);
        DrawCapsule(g, new PointF(cx + 21, gy - 118), new PointF(cx + 15, gy - 28), 18f, navyHi, navyLo);
        using (var crease = new Pen(Color.FromArgb(60, 132, 146, 184), 1.3f))
        {
            g.DrawLine(crease, cx - 22, gy - 182, cx - 25, gy - 122);
            g.DrawLine(crease, cx - 25, gy - 112, cx - 29, gy - 36);
            g.DrawLine(crease, cx + 20, gy - 182, cx + 23, gy - 122);
            g.DrawLine(crease, cx + 21, gy - 112, cx + 15, gy - 34);
        }
        using (var trouserLight = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
        {
            g.FillEllipse(trouserLight, cx - 26, gy - 168, 7, 40);
            g.FillEllipse(trouserLight, cx + 20, gy - 168, 7, 40);
        }
        using (var knee = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
        {
            g.FillEllipse(knee, cx - 28, gy - 134, 12, 20);
            g.FillEllipse(knee, cx + 16, gy - 134, 12, 20);
        }
        // hips + belt
        var hips = new Rectangle(cx - 33, gy - 198, 66, 30);
        using (var hb = new LinearGradientBrush(hips, navyHi, navyLo, 0f))
            FillRounded(g, hb, hips, 9);
        using (var belt = new SolidBrush(Color.FromArgb(26, 28, 38)))
            FillRounded(g, belt, new Rectangle(cx - 31, gy - 200, 62, 8), 3);
        using (var buckle = new SolidBrush(Color.FromArgb(200, 174, 122)))
            FillRounded(g, buckle, new Rectangle(cx - 5, gy - 199, 10, 6), 2);

        // shirt
        using (var shirt = new GraphicsPath())
        {
            shirt.AddBezier(cx - 11, gy - 291, cx - 26, gy - 294, cx - 40, gy - 292, cx - 46, gy - 278);
            shirt.AddBezier(cx - 46, gy - 278, cx - 48, gy - 268, cx - 46, gy - 254, cx - 45, gy - 244);
            shirt.AddLine(cx - 45, gy - 244, cx - 34, gy - 190);
            shirt.AddLine(cx - 34, gy - 190, cx + 34, gy - 190);
            shirt.AddLine(cx + 34, gy - 190, cx + 45, gy - 244);
            shirt.AddBezier(cx + 45, gy - 254, cx + 46, gy - 268, cx + 46, gy - 278, cx + 46, gy - 278);
            shirt.AddBezier(cx + 46, gy - 278, cx + 40, gy - 292, cx + 26, gy - 294, cx + 11, gy - 291);
            shirt.AddBezier(cx + 11, gy - 291, cx + 5, gy - 288, cx - 5, gy - 288, cx - 11, gy - 291);
            shirt.CloseFigure();

            using (var sb = new LinearGradientBrush(new Rectangle(cx - 50, gy - 296, 100, 112), shirtHi, shirtLo, 0f))
                g.FillPath(sb, shirt);

            var saved = g.Clip;
            g.SetClip(shirt, CombineMode.Intersect);
            using (var shade = new SolidBrush(Color.FromArgb(28, 120, 136, 166)))
                g.FillEllipse(shade, cx + 10, gy - 288, 46, 104);
            using (var shade2 = new SolidBrush(Color.FromArgb(24, 120, 136, 166)))
                g.FillEllipse(shade2, cx - 52, gy - 282, 18, 96);
            using (var glow = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                g.FillEllipse(glow, cx - 30, gy - 282, 38, 56);
            // cast shadows under the arms and jaw give the torso depth
            using (var cast = new SolidBrush(Color.FromArgb(34, 96, 110, 140)))
            {
                g.FillEllipse(cast, cx - 50, gy - 274, 20, 46);
                g.FillEllipse(cast, cx + 32, gy - 274, 20, 46);
            }
            using (var chest = new SolidBrush(Color.FromArgb(26, 96, 112, 140)))
                g.FillEllipse(chest, cx - 12, gy - 292, 24, 20);
            using (var fold = new Pen(Color.FromArgb(32, 120, 134, 160), 1.5f))
            {
                g.DrawArc(fold, cx - 36, gy - 242, 30, 38, 200, 110);
                g.DrawArc(fold, cx + 4, gy - 234, 30, 34, 210, 100);
                g.DrawLine(fold, cx - 34, gy - 198, cx - 16, gy - 192);
                g.DrawLine(fold, cx + 34, gy - 200, cx + 14, gy - 192);
            }
            g.Clip = saved;
        }
        using (var placket = new Pen(Color.FromArgb(50, 150, 164, 188), 1.2f))
            g.DrawLine(placket, cx, gy - 286, cx, gy - 194);
        using (var btn = new SolidBrush(Color.FromArgb(204, 214, 230)))
        {
            g.FillEllipse(btn, cx - 2, gy - 274, 4, 4);
            g.FillEllipse(btn, cx - 2, gy - 250, 4, 4);
            g.FillEllipse(btn, cx - 2, gy - 226, 4, 4);
        }

        // collar
        using (var collar = new SolidBrush(Color.FromArgb(253, 254, 255)))
        {
            g.FillPolygon(collar, new PointF[] { new PointF(cx - 13, gy - 294), new PointF(cx - 2, gy - 286), new PointF(cx - 16, gy - 276) });
            g.FillPolygon(collar, new PointF[] { new PointF(cx + 13, gy - 294), new PointF(cx + 2, gy - 286), new PointF(cx + 16, gy - 276) });
        }
        using (var collarShade = new Pen(Color.FromArgb(52, 140, 154, 180), 1.1f))
        {
            g.DrawLine(collarShade, cx - 13, gy - 294, cx - 16, gy - 276);
            g.DrawLine(collarShade, cx + 13, gy - 294, cx + 16, gy - 276);
        }

        // tie
        using (var tie = new SolidBrush(Color.FromArgb(26, 38, 78)))
        {
            g.FillPolygon(tie, new PointF[] { new PointF(cx - 7, gy - 288), new PointF(cx + 7, gy - 288), new PointF(cx + 5, gy - 278), new PointF(cx - 5, gy - 278) });
            g.FillPolygon(tie, new PointF[] { new PointF(cx - 5, gy - 278), new PointF(cx + 5, gy - 278), new PointF(cx + 8, gy - 214), new PointF(cx, gy - 204), new PointF(cx - 8, gy - 214) });
        }
        using (var tieLight = new Pen(Color.FromArgb(50, 132, 160, 228), 1f))
            g.DrawLine(tieLight, cx - 2, gy - 276, cx - 5, gy - 214);

        // arms
        DrawCapsule(g, new PointF(cx - 43, gy - 280), new PointF(cx - 50, gy - 226), 17f, shirtHi, shirtLo);
        DrawCapsule(g, new PointF(cx - 50, gy - 226), new PointF(cx - 47, gy - 176), 14f, shirtHi, shirtLo);
        DrawCapsule(g, new PointF(cx + 43, gy - 280), new PointF(cx + 50, gy - 226), 17f, shirtHi, shirtLo);
        DrawCapsule(g, new PointF(cx + 50, gy - 226), new PointF(cx + 47, gy - 176), 14f, shirtHi, shirtLo);
        using (var seam = new Pen(Color.FromArgb(46, 140, 156, 186), 1.1f))
        {
            g.DrawArc(seam, cx - 52, gy - 284, 18, 14, 250, 90);
            g.DrawArc(seam, cx + 34, gy - 284, 18, 14, 200, 90);
        }
        using (var sleeveFold = new Pen(Color.FromArgb(32, 130, 144, 170), 1.2f))
        {
            g.DrawArc(sleeveFold, cx - 55, gy - 236, 13, 18, 250, 90);
            g.DrawArc(sleeveFold, cx + 43, gy - 236, 13, 18, 200, 90);
        }
        using (var cuff = new SolidBrush(Color.FromArgb(242, 246, 252)))
        {
            FillRounded(g, cuff, new Rectangle(cx - 55, gy - 182, 16, 12), 3);
            FillRounded(g, cuff, new Rectangle(cx + 39, gy - 182, 16, 12), 3);
        }
        using (var cuffLine = new Pen(Color.FromArgb(78, 150, 164, 188), 1f))
        {
            g.DrawLine(cuffLine, cx - 55, gy - 177, cx - 39, gy - 177);
            g.DrawLine(cuffLine, cx + 39, gy - 177, cx + 55, gy - 177);
        }
        // hands
        using (var hand = new LinearGradientBrush(new Rectangle(cx - 57, gy - 176, 18, 24), skinHi, skinMid, 0f))
        {
            FillRounded(g, hand, new Rectangle(cx - 56, gy - 176, 16, 22), 7);
            FillRounded(g, hand, new Rectangle(cx + 40, gy - 176, 16, 22), 7);
        }
        using (var thumb = new Pen(Color.FromArgb(50, 150, 96, 64), 1f))
        {
            g.DrawArc(thumb, cx - 58, gy - 170, 10, 12, 270, 120);
            g.DrawArc(thumb, cx + 38, gy - 170, 10, 12, 150, 120);
        }

        // neck
        using (var neck = new LinearGradientBrush(new Rectangle(cx - 10, gy - 306, 20, 24), skinMid, skinLo, 0f))
            FillRounded(g, neck, new Rectangle(cx - 10, gy - 308, 20, 24), 8);
        using (var neckShade = new SolidBrush(Color.FromArgb(96, 112, 64, 42)))
            g.FillEllipse(neckShade, cx - 11, gy - 307, 22, 13);
        using (var chinCast = new SolidBrush(Color.FromArgb(70, 96, 52, 34)))
            g.FillEllipse(chinCast, cx - 8, gy - 304, 16, 7);

        // head with a tapered jaw
        using (var headPath = new GraphicsPath())
        {
            headPath.AddBezier(cx - 18, gy - 330, cx - 18, gy - 346, cx + 18, gy - 346, cx + 18, gy - 330);
            headPath.AddBezier(cx + 18, gy - 330, cx + 18, gy - 318, cx + 10, gy - 303, cx, gy - 300);
            headPath.AddBezier(cx, gy - 300, cx - 10, gy - 303, cx - 18, gy - 318, cx - 18, gy - 330);
            headPath.CloseFigure();
            using (var face = new LinearGradientBrush(new Rectangle(cx - 18, gy - 346, 36, 46), skinHi, skinMid, 100f))
                g.FillPath(face, headPath);
            using (var side = new SolidBrush(Color.FromArgb(44, 120, 66, 40)))
                g.FillEllipse(side, cx + 3, gy - 340, 17, 38);
            using (var cheek = new SolidBrush(Color.FromArgb(52, 255, 230, 206)))
            {
                g.FillEllipse(cheek, cx - 15, gy - 326, 12, 14);
                g.FillEllipse(cheek, cx + 3, gy - 326, 12, 14);
            }
            using (var jaw = new SolidBrush(Color.FromArgb(34, 120, 66, 40)))
                g.FillEllipse(jaw, cx - 12, gy - 308, 24, 8);
            using (var stubble = new SolidBrush(Color.FromArgb(12, 60, 40, 30)))
                g.FillEllipse(stubble, cx - 12, gy - 311, 24, 12);
            using (var browBone = new SolidBrush(Color.FromArgb(30, 255, 238, 222)))
                g.FillEllipse(browBone, cx - 13, gy - 334, 26, 9);
            using (var cheekBone = new SolidBrush(Color.FromArgb(26, 150, 92, 62)))
            {
                g.FillEllipse(cheekBone, cx - 17, gy - 316, 11, 7);
                g.FillEllipse(cheekBone, cx + 6, gy - 316, 11, 7);
            }
            using (var forehead = new SolidBrush(Color.FromArgb(34, 255, 244, 230)))
                g.FillEllipse(forehead, cx - 10, gy - 338, 20, 10);
        }

        // ears
        using (var ear = new SolidBrush(Color.FromArgb(228, 174, 134)))
        {
            g.FillEllipse(ear, cx - 20, gy - 325, 7, 13);
            g.FillEllipse(ear, cx + 13, gy - 325, 7, 13);
        }
        using (var earIn = new Pen(Color.FromArgb(66, 140, 90, 62), 1f))
        {
            g.DrawArc(earIn, cx - 19, gy - 322, 5, 7, 90, 180);
            g.DrawArc(earIn, cx + 14, gy - 322, 5, 7, 90, 180);
        }

        // short hair with a side part
        var cap = new Rectangle(cx - 20, gy - 350, 40, 42);
        using (var hp = new GraphicsPath())
        {
            hp.AddArc(cap, 180, 180);
            hp.AddBezier(
                new PointF(cap.Right, cap.Y + 23),
                new PointF(cx + 10, cap.Y + 17),
                new PointF(cx - 10, cap.Y + 16),
                new PointF(cap.X + 1, cap.Y + 22));
            hp.CloseFigure();
            using var hb = new LinearGradientBrush(cap, Color.FromArgb(92, 70, 54), Color.FromArgb(22, 16, 12), 90f);
            g.FillPath(hb, hp);
        }
        using (var part = new Pen(Color.FromArgb(58, 214, 184, 156), 1.4f))
            g.DrawLine(part, cx - 6, gy - 348, cx - 3, gy - 332);
        using (var strand = new Pen(Color.FromArgb(46, 16, 11, 8), 1.2f))
        {
            g.DrawArc(strand, cx - 16, gy - 346, 22, 14, 210, 80);
            g.DrawArc(strand, cx + 0, gy - 346, 20, 13, 250, 70);
            g.DrawLine(strand, cx - 12, gy - 335, cx - 6, gy - 332);
        }
        using (var sheen = new Pen(Color.FromArgb(80, 198, 168, 140), 1.5f))
            g.DrawArc(sheen, cap.X + 8, cap.Y + 6, cap.Width - 18, 14, 200, 80);
        using (var sideburn = new SolidBrush(Color.FromArgb(34, 24, 18)))
        {
            g.FillRectangle(sideburn, cx - 18, gy - 332, 3, 12);
            g.FillRectangle(sideburn, cx + 15, gy - 332, 3, 12);
        }

        // brows
        using (var brow = new Pen(Color.FromArgb(54, 55, 38), 1.6f))
        {
            g.DrawArc(brow, cx - 16, gy - 329, 12, 6, 200, 120);
            g.DrawArc(brow, cx + 4, gy - 329, 12, 6, 200, 120);
        }

        // eyes: at portrait size the iris carries the expression, not the sclera
        bool blink = (heroTick % 140) < 5;
        using (var socket = new SolidBrush(Color.FromArgb(24, 118, 68, 44)))
        {
            g.FillEllipse(socket, cx - 16, gy - 328, 13, 9);
            g.FillEllipse(socket, cx + 3, gy - 328, 13, 9);
        }
        if (!blink)
        {
            using (var eye = new SolidBrush(Color.FromArgb(56, 40, 28)))
            {
                g.FillEllipse(eye, cx - 14, gy - 323, 9, 5.4f);
                g.FillEllipse(eye, cx + 5, gy - 323, 9, 5.4f);
            }
            using (var iris = new SolidBrush(Color.FromArgb(96, 66, 42)))
            {
                g.FillEllipse(iris, cx - 12, gy - 322.4f, 5.4f, 4.8f);
                g.FillEllipse(iris, cx + 7, gy - 322.4f, 5.4f, 4.8f);
            }
            using (var pupil = new SolidBrush(Color.FromArgb(20, 14, 10)))
            {
                g.FillEllipse(pupil, cx - 10.6f, gy - 322, 3, 3.6f);
                g.FillEllipse(pupil, cx + 8.4f, gy - 322, 3, 3.6f);
            }
            using (var glint = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            {
                g.FillEllipse(glint, cx - 10.4f, gy - 322, 1.5f, 1.5f);
                g.FillEllipse(glint, cx + 8.6f, gy - 322, 1.5f, 1.5f);
            }
            using (var lid = new Pen(Color.FromArgb(120, 64, 42, 26), 1.3f))
            {
                g.DrawArc(lid, cx - 15, gy - 326, 11, 6, 195, 150);
                g.DrawArc(lid, cx + 4, gy - 326, 11, 6, 195, 150);
            }
            using (var lowerLid = new Pen(Color.FromArgb(70, 210, 160, 130), 1f))
            {
                g.DrawArc(lowerLid, cx - 14, gy - 321, 9, 5, 20, 140);
                g.DrawArc(lowerLid, cx + 5, gy - 321, 9, 5, 20, 140);
            }
        }
        else
        {
            using var lid = new Pen(Color.FromArgb(110, 64, 42, 26), 1.6f);
            g.DrawArc(lid, cx - 14, gy - 322, 9, 4, 200, 140);
            g.DrawArc(lid, cx + 5, gy - 322, 9, 4, 200, 140);
        }

        // nose
        using (var bridge = new Pen(Color.FromArgb(44, 160, 104, 74), 1.2f))
            g.DrawLine(bridge, cx - 1, gy - 322, cx - 1, gy - 312);
        using (var noseTip = new SolidBrush(Color.FromArgb(56, 255, 232, 210)))
            g.FillEllipse(noseTip, cx - 3, gy - 313, 6, 5);
        using (var nostril = new Pen(Color.FromArgb(70, 128, 76, 50), 1.1f))
        {
            g.DrawArc(nostril, cx - 6, gy - 311, 5, 3, 200, 140);
            g.DrawArc(nostril, cx + 1, gy - 311, 5, 3, 200, 140);
        }

        // mouth
        using (var lip = new SolidBrush(Color.FromArgb(72, 198, 130, 110)))
            g.FillEllipse(lip, cx - 7, gy - 307, 14, 5);
        using (var mouth = new Pen(Color.FromArgb(126, 142, 80, 62), 1.2f))
            g.DrawArc(mouth, cx - 7, gy - 308, 14, 5, 190, 160);

        // rim light
        using (var rimLight = new Pen(Color.FromArgb(44, 196, 214, 255), 1.8f))
        {
            g.DrawArc(rimLight, cx - 19, gy - 344, 38, 40, 300, 60);
            g.DrawLine(rimLight, cx + 46, gy - 270, cx + 35, gy - 198);
        }
    }

    private static void DrawCapsule(Graphics g, PointF a, PointF b, float width, Color light, Color dark)
    {
        var box = RectangleF.FromLTRB(
            Math.Min(a.X, b.X) - width, Math.Min(a.Y, b.Y) - width,
            Math.Max(a.X, b.X) + width, Math.Max(a.Y, b.Y) + width);
        using var brush = new LinearGradientBrush(box, light, dark, 0f);
        using var pen = new Pen(brush, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, a, b);
    }

    private void DrawShoe(Graphics g, int x, int y, float angle)
    {
        var state = g.Save();
        g.TranslateTransform(x + 28, y + 10);
        g.RotateTransform(angle);
        g.TranslateTransform(-(x + 28), -(y + 10));

        using (var shadow = new SolidBrush(Color.FromArgb(38, 8, 12, 40)))
            g.FillEllipse(shadow, x - 6, y + 19, 70, 8);
        using (var sole = new SolidBrush(Color.FromArgb(30, 23, 19)))
            FillRounded(g, sole, new Rectangle(x, y + 15, 58, 8), 4);
        using (var heel = new SolidBrush(Color.FromArgb(20, 15, 12)))
            FillRounded(g, heel, new Rectangle(x + 1, y + 18, 15, 6), 2);
        using (var upper = new LinearGradientBrush(new Rectangle(x, y, 58, 18), Color.FromArgb(122, 80, 54), Color.FromArgb(56, 34, 23), 90f))
            FillRounded(g, upper, new Rectangle(x + 1, y + 3, 56, 14), 6);
        using (var toe = new SolidBrush(Color.FromArgb(140, 94, 64)))
            g.FillEllipse(toe, x + 36, y + 3, 21, 14);
        using (var capLine = new Pen(Color.FromArgb(80, 40, 24, 16), 1f))
            g.DrawArc(capLine, x + 36, y + 4, 20, 12, 270, 90);
        using (var shine = new SolidBrush(Color.FromArgb(70, 255, 232, 204)))
            g.FillEllipse(shine, x + 14, y + 5, 22, 5);
        using (var lace = new Pen(Color.FromArgb(150, 216, 192, 168), 1.1f))
        {
            g.DrawLine(lace, x + 18, y + 5, x + 24, y + 10);
            g.DrawLine(lace, x + 25, y + 5, x + 31, y + 10);
            g.DrawLine(lace, x + 32, y + 5, x + 38, y + 10);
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
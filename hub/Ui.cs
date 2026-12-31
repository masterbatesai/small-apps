// Small Apps - window, app rows and controls.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmallApps
{
    static class Native
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);

        public static void DarkTitleBar(IntPtr h, bool dark) { int v = dark ? 1 : 0; try { DwmSetWindowAttribute(h, 20, ref v, 4); } catch (Exception) { } }
        public static void DarkScrollBar(IntPtr h, bool dark) { try { SetWindowTheme(h, dark ? "DarkMode_Explorer" : "Explorer", null); } catch (Exception) { } }
        public static float Scale(Control c)
        {
            try { uint d = GetDpiForWindow(c.Handle); if (d >= 96) return d / 96f; } catch (Exception) { }
            using (Graphics g = c.CreateGraphics()) return Math.Max(1f, g.DpiX / 96f);
        }
    }

    // ------------------------------------------------------------------ Look
    static class Look
    {
        public static float S = 1f;
        public static bool Dark = true;
        public static Color Back, Text, Muted, Line, Soft, SoftHover, Solid, SolidHover, OnSolid, Good, Bad, Accent, Knob;
        public static Font Title, Name, Body, Strong;

        public static int Px(float v) { return (int)Math.Round(v * S); }

        public static bool? Forced;
        public static void ReadTheme()
        {
            Dark = false;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { object v = k == null ? null : k.GetValue("AppsUseLightTheme"); Dark = v is int && (int)v == 0; } }
            catch (Exception) { }
            if (Forced.HasValue) Dark = Forced.Value;
            if (Dark)
            {
                Back = C(0x1E222A); Text = C(0xF1F3F7); Muted = C(0xA3ADBD); Line = C(0x2F3541); Soft = C(0x323946); SoftHover = C(0x3E4655);
                Solid = C(0xF1F3F7); SolidHover = C(0xFFFFFF); OnSolid = C(0x1B1F27); Good = C(0x4CC38A); Bad = C(0xFF9A8A); Accent = C(0x5CC6DD); Knob = C(0x1B1F27);
            }
            else
            {
                Back = C(0xF7F8FA); Text = C(0x1B1F27); Muted = C(0x5B6575); Line = C(0xDFE3EA); Soft = C(0xE5E9EF); SoftHover = C(0xD8DEE7);
                Solid = C(0x2B3342); SolidHover = C(0x3C475B); OnSolid = C(0xFFFFFF); Good = C(0x1E8E5A); Bad = C(0xB3261E); Accent = C(0x12798A); Knob = C(0xFFFFFF);
            }
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        public static void MakeFonts()
        {
            Title = F("Segoe UI Semibold", 22); Name = F("Segoe UI Semibold", 16); Body = F("Segoe UI", 13); Strong = F("Segoe UI Semibold", 13);
        }
        static Font F(string family, float px) { return new Font(family, px * S, FontStyle.Regular, GraphicsUnit.Pixel); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        public static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void Focus(Graphics g, RectangleF r, float rad)
        {
            float w = Math.Max(1.5f, 2f * S); r.Inflate(-w / 2, -w / 2);
            using (GraphicsPath p = Round(r, rad)) using (Pen pen = new Pen(Accent, w)) g.DrawPath(pen, p);
        }

        public const TextFormatFlags Line1 = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        public const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        public static int TextWidth(string s, Font f) { return TextRenderer.MeasureText(s, f, new Size(int.MaxValue, 100), Line1).Width; }
    }

    // ------------------------------------------------------------------ Controls
    enum Kind { Solid, Soft, Quiet }

    class FlatBtn : Button
    {
        public Kind Kind = Kind.Soft;
        public bool Dots, Dim;   // Dim: looks unavailable but keeps keyboard focus
        bool hover, down;

        public FlatBtn()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        public int Fit(int min) { return Math.Max(Look.Px(min), Look.TextWidth(Text, Look.Strong) + Look.Px(28)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Look.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color back = Kind == Kind.Solid ? (hover && Enabled ? Look.SolidHover : Look.Solid) : (hover && Enabled && !Dim ? Look.SoftHover : Kind == Kind.Quiet ? Look.Back : Look.Soft);
            Color fore = Kind == Kind.Solid ? Look.OnSolid : Enabled && !Dim ? Look.Text : Look.Muted;
            RectangleF r = new RectangleF(0, 0, Width, Height);
            float inset = down ? Look.S : 0; r.Inflate(-inset, -inset);
            Look.Fill(g, r, 7 * Look.S, back);
            if (Focused && ShowFocusCues) Look.Focus(g, r, 7 * Look.S);
            if (Dots)
            {
                float d = 3.4f * Look.S, gap = 6 * Look.S;
                using (SolidBrush b = new SolidBrush(fore))
                    for (int i = -1; i <= 1; i++) g.FillEllipse(b, Width / 2f + i * gap - d / 2, Height / 2f - d / 2, d, d);
            }
            else TextRenderer.DrawText(g, Text, Look.Strong, ClientRectangle, fore, back, Look.Line1 | TextFormatFlags.HorizontalCenter);
        }
    }

    class Toggle : CheckBox
    {
        public Toggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; AutoSize = false;
        }
        public int Fit() { return Look.Px(48) + Look.TextWidth(Text, Look.Body) + Look.Px(6); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Look.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float s = Look.S, w = 36 * s, h = 20 * s, y = (Height - h) / 2f, x = 2 * s;
            RectangleF r = new RectangleF(x, y, w, h);
            if (Checked) Look.Fill(g, r, h / 2, Look.Accent);
            else
            {
                RectangleF o = r; o.Inflate(-0.75f * s, -0.75f * s);
                using (GraphicsPath p = Look.Round(o, h / 2)) using (Pen pen = new Pen(Look.Muted, 1.5f * s)) g.DrawPath(pen, p);
            }
            float d = (Checked ? 13 : 11) * s, cx = Checked ? x + w - h / 2 : x + h / 2;
            using (SolidBrush b = new SolidBrush(Checked ? Look.Knob : Look.Muted)) g.FillEllipse(b, cx - d / 2, y + h / 2 - d / 2, d, d);
            Rectangle t = new Rectangle(Look.Px(48), 0, Width - Look.Px(48), Height);
            TextRenderer.DrawText(g, Text, Look.Body, t, Look.Text, Look.Back, Look.Line1);
            if (Focused && ShowFocusCues) Look.Focus(g, new RectangleF(0, y - 2 * s, w + 4 * s, h + 4 * s), h / 2 + 2 * s);
        }
    }

    class MenuColors : ProfessionalColorTable
    {
        static Color Bg { get { return Look.Dark ? Color.FromArgb(43, 49, 60) : Color.White; } }
        public MenuColors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return Bg; } }
        public override Color ImageMarginGradientBegin { get { return Bg; } }
        public override Color ImageMarginGradientMiddle { get { return Bg; } }
        public override Color ImageMarginGradientEnd { get { return Bg; } }
        public override Color MenuBorder { get { return Look.Line; } }
        public override Color MenuItemBorder { get { return Look.SoftHover; } }
        public override Color MenuItemSelected { get { return Look.SoftHover; } }
        public override Color SeparatorDark { get { return Look.Line; } }
        public override Color SeparatorLight { get { return Bg; } }
    }

    // ------------------------------------------------------------------ One app
    class AppRow : Panel
    {
        public AppEntry App;
        readonly MainWindow owner;
        readonly FlatBtn main = new FlatBtn(), more = new FlatBtn();
        readonly Toggle startup = new Toggle();
        readonly Image preview;

        string version;              // installed version, or null
        RunState run = new RunState();
        string otherCopy;            // folder of a copy that Small Apps didn't install
        bool busy, syncing;
        string busyText; float progress = -1;
        string error;
        CancelFlag cancel;
        Action mainAction;

        public AppRow(MainWindow owner, AppEntry app)
        {
            this.owner = owner; App = app;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            if (app.Preview != null) try { using (MemoryStream m = new MemoryStream(app.Preview)) using (Image i = Image.FromStream(m)) preview = new Bitmap(i); } catch (Exception) { }
            more.Dots = true; more.AccessibleName = "More options for " + app.Name;
            startup.Text = "Start with Windows"; startup.AccessibleName = "Start " + app.Name + " with Windows";
            Controls.Add(startup); Controls.Add(main); Controls.Add(more);
            main.Click += delegate { if (mainAction != null) mainAction(); };
            more.Click += delegate { ShowMenu(); };
            startup.CheckedChanged += delegate { if (!syncing) SetStartup(startup.Checked); };
            Sync();
        }

        public bool Busy { get { return busy; } }
        public bool HasUpdate { get { return version != null && Versions.Newer(App.Version, version); } }
        public void Cancel() { if (cancel != null) cancel.Set = true; }

        // Take on a freshly loaded catalog entry without losing progress.
        public void Replace(AppEntry a) { if (!busy) { App = a; error = null; Sync(); } }

        // Re-read what's installed and running, then set up the buttons to match.
        public void Sync()
        {
            if (busy) return;
            version = owner.Installer.InstalledVersion(App);
            run = Installer.GetRunState(App);
            string exe = Installer.ExePath(App);
            string start = Startup.Target(App.RunValue);
            otherCopy = null;
            if (!string.IsNullOrEmpty(run.ElsewherePath)) otherCopy = Path.GetDirectoryName(run.ElsewherePath);
            else if (version == null && start != null && File.Exists(start) && !string.Equals(start, exe, StringComparison.OrdinalIgnoreCase)) otherCopy = Path.GetDirectoryName(start);

            if (version == null) SetMain("Install", Kind.Solid, Install);
            else if (HasUpdate) SetMain("Update", Kind.Solid, Install);
            else if (run.Ours) SetMain("Close", Kind.Soft, delegate { Try(delegate { Installer.Stop(App); }); });
            else SetMain("Open", Kind.Solid, Open);

            bool on = version != null && !string.IsNullOrEmpty(App.RunValue) && Startup.IsOn(App.RunValue, exe);
            syncing = true; startup.Checked = on; syncing = false;
            startup.Visible = version != null && !string.IsNullOrEmpty(App.RunValue) && error == null;
            more.Visible = version != null || App.Homepage != null;
            main.AccessibleName = main.Text + " " + App.Name;
            Arrange(); Invalidate();
        }

        void SetMain(string text, Kind kind, Action act) { mainAction = act; if (main.Text != text) main.Text = text; main.Kind = kind; main.Invalidate(); }

        void Try(Action act)
        {
            error = null;
            try { act(); } catch (UserException ex) { error = ex.Message; } catch (Exception ex) { error = "That didn't work: " + ex.Message; }
            Sync();
        }

        void Open() { Try(delegate { if (run.ElsewherePath != null) Installer.Stop(App); Installer.Start(App); }); owner.SyncSoon(); }
        void SetStartup(bool on) { Try(delegate { Startup.Set(App.RunValue, Installer.ExePath(App), on); }); }

        void Install()
        {
            if (busy) return;
            bool update = version != null;
            busy = true; error = null; progress = 0; cancel = new CancelFlag();
            busyText = update ? "Updating" : "Downloading";
            startup.Visible = false; more.Visible = false;
            SetMain("Cancel", Kind.Soft, delegate { cancel.Set = true; });
            main.AccessibleName = "Cancel " + App.Name;
            Arrange(); Invalidate();

            AppEntry a = App; Catalog c = owner.Catalog; CancelFlag flag = cancel; int last = 0;
            Thread t = new Thread(delegate ()
            {
                string fail = null;
                try
                {
                    owner.Installer.Install(a, c, delegate (long done)
                    {
                        int now = Environment.TickCount;
                        if (a.Size > 0 && done >= a.Size) Post(delegate { progress = 1; busyText = "Installing"; mainAction = null; main.Dim = true; main.Invalidate(); Invalidate(); });
                        else if (now - last > 60) { last = now; Post(delegate { progress = a.Size > 0 ? (float)done / a.Size : -1; busyText = "Downloading, " + Size1(done) + " of " + Size1(a.Size); Invalidate(); }); }
                    }, flag);
                }
                catch (CancelledException) { }
                catch (UserException ex) { fail = ex.Message; }
                catch (Exception ex) { fail = a.Name + " couldn't be installed: " + ex.Message; }
                Post(delegate { busy = false; cancel = null; error = fail; main.Dim = false; Sync(); owner.SyncSoon(); });
            });
            t.Start();   // a foreground thread, so closing the window can't cut an install in half
        }

        void Post(MethodInvoker m) { try { if (IsHandleCreated) BeginInvoke(m); } catch (InvalidOperationException) { } }

        void Uninstall()
        {
            if (MessageBox.Show(owner, "Uninstall " + App.Name + "?\n\nIts settings stay on this PC in case you install it again.", Info.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.None) != DialogResult.OK) return;
            Try(delegate { owner.Installer.Uninstall(App); });
        }

        void ShowMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new ToolStripProfessionalRenderer(new MenuColors()); m.ShowImageMargin = false; m.Font = Look.Body; m.ForeColor = Look.Text;
            if (version != null)
            {
                if (HasUpdate && run.Ours) Add(m, "Close", delegate { Try(delegate { Installer.Stop(App); }); });
                else if (HasUpdate) Add(m, "Open", Open);
                else if (run.Ours) Add(m, "Restart", delegate { Try(delegate { Installer.Stop(App); Installer.Start(App); }); owner.SyncSoon(); });
                Add(m, "Open its folder", delegate { Try(delegate { Shell(Paths.AppDir(App.Id)); }); });
            }
            if (App.Homepage != null) Add(m, "Source code on GitHub", delegate { Try(delegate { Shell(App.Homepage); }); });
            if (version != null) { m.Items.Add(new ToolStripSeparator()); Add(m, "Uninstall", Uninstall); }
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem info = new ToolStripMenuItem("Version " + (version ?? App.Version) + (string.IsNullOrEmpty(App.Credit) ? "" : ". " + App.Credit)); info.Enabled = false; m.Items.Add(info);
            foreach (ToolStripItem i in m.Items) { i.Padding = new Padding(0, Look.Px(3), 0, Look.Px(3)); if (i.Enabled) i.ForeColor = Look.Text; }
            m.Closed += delegate { BeginInvoke((MethodInvoker)m.Dispose); };
            m.Show(more, new Point(more.Width, more.Height + Look.Px(4)), ToolStripDropDownDirection.BelowLeft);
        }

        static void Add(ContextMenuStrip m, string text, Action act) { m.Items.Add(text, null, delegate { act(); }); }
        public static void Shell(string target) { using (Process p = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })) { } }
        static string Size1(long b) { return b < 1000000 ? Math.Max(1, b / 1000).ToString(CultureInfo.CurrentCulture) + " KB" : (b / 1000000.0).ToString(b < 10000000 ? "0.0" : "0", CultureInfo.CurrentCulture) + " MB"; }

        // ---- layout (all numbers are at 100% scaling)
        const int Pad = 28, PicW = 236, PicH = 116, Gap = 24;
        public static int RowHeight { get { return Look.Px(PicH + 40); } }
        int TextX { get { return Look.Px(Pad + PicW + Gap); } }
        Rectangle Foot { get { int h = Look.Px(34); return new Rectangle(TextX, Look.Px(20 + PicH) - h, Width - TextX - Look.Px(Pad), h); } }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

        void Arrange()
        {
            Rectangle b = Foot; int right = b.Right;
            if (more.Visible || !IsHandleCreated) { more.SetBounds(right - Look.Px(36), b.Y, Look.Px(36), b.Height); if (more.Visible) right -= Look.Px(36 + 8); }
            int w = main.Fit(96); main.SetBounds(right - w, b.Y, w, b.Height);
            startup.SetBounds(b.X - Look.Px(2), b.Y, Math.Min(startup.Fit(), main.Left - b.X), b.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Look.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Rectangle pic = new Rectangle(Look.Px(Pad), Look.Px(20), Look.Px(PicW), Look.Px(PicH));
            if (preview != null)
                using (GraphicsPath p = Look.Round(pic, 10 * Look.S))
                using (Bitmap fit = new Bitmap(pic.Width, pic.Height))
                {
                    using (Graphics f = Graphics.FromImage(fit)) { f.InterpolationMode = InterpolationMode.HighQualityBicubic; f.PixelOffsetMode = PixelOffsetMode.HighQuality; f.DrawImage(preview, new Rectangle(0, 0, pic.Width, pic.Height)); }
                    using (TextureBrush tb = new TextureBrush(fit)) { tb.TranslateTransform(pic.X, pic.Y); g.FillPath(tb, p); }
                }
            else Look.Fill(g, pic, 10 * Look.S, Look.Soft);

            Rectangle b = Foot; int x = TextX, w = b.Width;
            string status = version == null ? Size1(App.Size) : HasUpdate ? "Version " + App.Version + " is ready" : run.Ours ? "Running" : "Installed";
            int sw = Look.TextWidth(status, Look.Body), dot = run.Ours && !HasUpdate ? Look.Px(14) : 0;
            Rectangle head = new Rectangle(x, Look.Px(18), w, Look.Px(24));
            TextRenderer.DrawText(g, status, Look.Body, new Rectangle(head.Right - sw - Look.Px(8), head.Y, sw + Look.Px(8), head.Height), Look.Muted, Look.Back, Look.Line1 | TextFormatFlags.Right);
            if (dot > 0) { float d = 7 * Look.S; using (SolidBrush br = new SolidBrush(Look.Good)) g.FillEllipse(br, head.Right - sw - dot, head.Y + (head.Height - d) / 2 + Look.S * 0.5f, d, d); }
            TextRenderer.DrawText(g, App.Name, Look.Name, new Rectangle(x, head.Y, w - sw - dot - Look.Px(16), head.Height), Look.Text, Look.Back, Look.Line1);
            TextRenderer.DrawText(g, App.Summary, Look.Body, new Rectangle(x, Look.Px(45), Math.Min(w, Look.Px(460)), Look.Px(38)), Look.Muted, Look.Back, Look.Wrap);

            Rectangle left = new Rectangle(b.X, b.Y, main.Left - Look.Px(16) - b.X, b.Height);
            if (busy)
            {
                TextRenderer.DrawText(g, busyText, Look.Body, new Rectangle(left.X, left.Y - Look.Px(1), left.Width, Look.Px(20)), Look.Text, Look.Back, Look.Line1);
                RectangleF bar = new RectangleF(left.X, left.Y + 26 * Look.S, left.Width, 5 * Look.S);
                Look.Fill(g, bar, 3 * Look.S, Look.Soft);
                if (progress > 0) { bar.Width = Math.Max(bar.Height, bar.Width * Math.Min(1f, progress)); Look.Fill(g, bar, 3 * Look.S, Look.Accent); }
            }
            else if (error != null) Note(g, left, error, Look.Bad);
            else if (version == null && otherCopy != null) Note(g, left, "You have a copy in " + otherCopy + ". Install to switch to this one.", Look.Muted);

            using (Pen pen = new Pen(Look.Line, Math.Max(1, Look.Px(1)))) g.DrawLine(pen, Look.Px(Pad), Height - 1, Width - Look.Px(Pad), Height - 1);
        }

        // Up to two lines beside the buttons, bottom-aligned with them.
        static void Note(Graphics g, Rectangle r, string s, Color c)
        {
            Rectangle t = new Rectangle(r.X, r.Y - Look.Px(1), r.Width, r.Height + Look.Px(3));
            int h = TextRenderer.MeasureText(s, Look.Body, new Size(t.Width, 1000), Look.Wrap).Height;
            if (h < t.Height) t = new Rectangle(t.X, t.Y + (t.Height - h) / 2, t.Width, h);
            TextRenderer.DrawText(g, s, Look.Body, t, c, Look.Back, Look.Wrap);
        }

        protected override void Dispose(bool disposing) { if (disposing && preview != null) preview.Dispose(); base.Dispose(disposing); }
    }

    // ------------------------------------------------------------------ Window
    class MainWindow : Form
    {
        public readonly Installer Installer = new Installer();
        public Catalog Catalog;
        readonly string source;
        readonly Panel list = new Panel();
        readonly FlatBtn check = new FlatBtn(), hubUpdate = new FlatBtn();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer(), clear = new System.Windows.Forms.Timer();
        readonly List<AppRow> rows = new List<AppRow>();
        string notice, empty = "Loading the app list"; bool noticeBad, loading, updatingHub;
        const int HeaderH = 68, NoticeH = 40;

        public MainWindow(string source)
        {
            this.source = source;
            Text = Info.Name; AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual; KeyPreview = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            Look.ReadTheme(); Look.S = Native.Scale(this); Look.MakeFonts();
            check.Text = "Check for updates"; check.Kind = Kind.Quiet; check.Click += delegate { LoadCatalog(true); };
            hubUpdate.Text = "Update Small Apps"; hubUpdate.Visible = false; hubUpdate.Click += delegate { UpdateHub(); };
            list.AutoScroll = true;
            Controls.Add(hubUpdate); Controls.Add(check); Controls.Add(list);
            tick.Interval = 2000; tick.Tick += delegate { if (WindowState != FormWindowState.Minimized) SyncAll(); }; tick.Start();
            clear.Tick += delegate { clear.Stop(); notice = null; Arrange(); };
            Size chrome = Size - ClientSize;
            MinimumSize = new Size(Look.Px(640), Look.Px(340)) + chrome;
            ClientSize = new Size(Look.Px(760), Look.Px(HeaderH + NoticeH + 2 * 156 + 6));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.X + Math.Max(0, (wa.Width - Width) / 2), wa.Y + Math.Max(0, (wa.Height - Height) / 2));
            ApplyTheme();
            SystemEvents.UserPreferenceChanged += OnPrefs;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); LoadCatalog(false); }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); SyncAll(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.F5) LoadCatalog(true); base.OnKeyDown(e); }
        protected override void OnFormClosed(FormClosedEventArgs e) { SystemEvents.UserPreferenceChanged -= OnPrefs; foreach (AppRow r in rows) r.Cancel(); base.OnFormClosed(e); }
        void OnPrefs(object s, UserPreferenceChangedEventArgs e) { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { bool was = Look.Dark; Look.ReadTheme(); if (was != Look.Dark) ApplyTheme(); }); }

        void ApplyTheme()
        {
            BackColor = Look.Back; list.BackColor = Look.Back;
            Native.DarkTitleBar(Handle, Look.Dark); Native.DarkScrollBar(list.Handle, Look.Dark);
            foreach (AppRow r in rows) r.BackColor = Look.Back;
            Invalidate(true);
        }

        void SyncAll() { foreach (AppRow r in rows) r.Sync(); }
        public void SyncSoon() { System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 600; t.Tick += delegate { t.Dispose(); SyncAll(); }; t.Start(); }

        void Say(string text, bool bad, int seconds)
        {
            notice = text; noticeBad = bad; clear.Stop();
            if (seconds > 0) { clear.Interval = seconds * 1000; clear.Start(); }
            Arrange();
        }

        void LoadCatalog(bool asked)
        {
            if (loading || updatingHub) return;
            loading = true; check.Enabled = false; check.Text = "Checking"; Arrange();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Catalog c = null; string fail = null;
                try { c = CatalogReader.Load(source); }
                catch (UserException ex) { fail = ex.Message; }
                catch (Exception ex) { fail = "The app list couldn't be read: " + ex.Message; }
                try { BeginInvoke((MethodInvoker)delegate { Loaded(c, fail, asked); }); } catch (InvalidOperationException) { }
            });
        }

        void Loaded(Catalog c, string fail, bool asked)
        {
            loading = false; check.Enabled = true; check.Text = "Check for updates";
            if (c == null) { if (rows.Count == 0) empty = fail; else Say(fail, true, 0); Arrange(); return; }
            Catalog = c; notice = null;
            list.SuspendLayout();
            List<AppRow> next = new List<AppRow>();
            foreach (AppEntry a in c.Apps)
            {
                AppRow r = rows.Find(delegate (AppRow x) { return x.App.Id == a.Id; });
                if (r == null) { r = new AppRow(this, a); r.BackColor = Look.Back; list.Controls.Add(r); } else r.Replace(a);
                next.Add(r);
            }
            foreach (AppRow r in rows) if (!next.Contains(r)) { r.Cancel(); list.Controls.Remove(r); r.Dispose(); }
            rows.Clear(); rows.AddRange(next);
            list.ResumeLayout();
            if (rows.Count == 0) empty = "There are no apps in the list yet.";

            int updates = 0; foreach (AppRow r in rows) if (r.HasUpdate) updates++;
            hubUpdate.Visible = c.Hub != null && Versions.Newer(c.Hub.Version, Info.Version);
            if (hubUpdate.Visible) Say("Small Apps " + c.Hub.Version + " is ready. It restarts when it's done.", false, 0);
            else if (c.Fallback && c.LocalDir != null) Say("The online app list isn't available, so apps install from this folder.", false, 0);
            else if (c.Fallback) Say("The online app list isn't available. This is the last one you loaded.", false, 0);
            else if (asked) Say(updates == 0 ? "Everything is up to date." : updates == 1 ? "One app has an update." : updates + " apps have updates.", false, 5);
            Arrange();
        }

        void UpdateHub()
        {
            foreach (AppRow r in rows) if (r.Busy) { Say("Wait for the install to finish, then update Small Apps.", false, 0); return; }
            updatingHub = true; hubUpdate.Enabled = false; Say("Updating Small Apps", false, 0);
            Catalog c = Catalog; string exe = Application.ExecutablePath;
            Thread t = new Thread(delegate ()
            {
                string fail = null;
                try { SelfUpdate.Apply(c.Hub, c, exe, delegate (long n) { }, new CancelFlag()); }
                catch (UserException ex) { fail = ex.Message; }
                catch (Exception ex) { fail = "Small Apps couldn't be updated: " + ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        updatingHub = false; hubUpdate.Enabled = true;
                        if (fail != null) { Say(fail, true, 0); return; }
                        Program.RestartExe = exe; Close();
                    });
                }
                catch (InvalidOperationException) { }
            });
            t.Start();
        }

        // ---- layout
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

        void Arrange()
        {
            if (Look.Body == null) return;
            int w = ClientSize.Width, top = Look.Px(HeaderH) + (notice != null ? Look.Px(NoticeH) : 0), bh = Look.Px(34);
            int cw = check.Fit(96); check.SetBounds(w - Look.Px(28 - 14) - cw, Look.Px(20), cw, bh);
            int hw = hubUpdate.Fit(96); hubUpdate.SetBounds(w - Look.Px(28) - hw, Look.Px(HeaderH), hw, bh);
            list.SetBounds(0, top, w, Math.Max(0, ClientSize.Height - top)); list.Visible = rows.Count > 0;
            int y = list.AutoScrollPosition.Y, rh = AppRow.RowHeight;
            for (int pass = 0; pass < 2; pass++)     // second pass: the scroll bar may have changed the width
                for (int i = 0; i < rows.Count; i++) rows[i].SetBounds(0, y + i * rh, list.ClientSize.Width, rh);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Look.Back); int pad = Look.Px(28), w = ClientSize.Width;
            TextRenderer.DrawText(g, Info.Name, Look.Title, new Rectangle(pad, Look.Px(18), check.Left - pad, Look.Px(38)), Look.Text, Look.Back, Look.Line1);
            if (notice != null)
            {
                int right = hubUpdate.Visible ? hubUpdate.Left - Look.Px(16) : w - pad;
                TextRenderer.DrawText(g, notice, Look.Body, new Rectangle(pad, Look.Px(HeaderH), right - pad, Look.Px(34)), noticeBad ? Look.Bad : Look.Muted, Look.Back, Look.Line1);
            }
            if (rows.Count == 0) TextRenderer.DrawText(g, empty, Look.Body, new Rectangle(pad, Look.Px(HeaderH + 8), w - 2 * pad, Look.Px(60)), Look.Muted, Look.Back, Look.Wrap);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0)     // moved to a screen with different scaling
            {
                Look.S = (m.WParam.ToInt64() & 0xFFFF) / 96f; Look.MakeFonts();
                MinimumSize = Size.Empty;
                Rectangle r = Rectangle.FromLTRB(Marshal.ReadInt32(m.LParam, 0), Marshal.ReadInt32(m.LParam, 4), Marshal.ReadInt32(m.LParam, 8), Marshal.ReadInt32(m.LParam, 12));
                Bounds = r; MinimumSize = new Size(Look.Px(640), Look.Px(340)) + (Size - ClientSize);
                Arrange(); SyncAll(); Invalidate(true); return;
            }
            if (m.Msg == Program.ShowMessage)
            {
                if (Native.IsIconic(Handle)) Native.ShowWindow(Handle, 9);
                Native.SetForegroundWindow(Handle); return;
            }
            base.WndProc(ref m);
        }
    }
}

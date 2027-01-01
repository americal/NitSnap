using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NitSnap;

/// The dark or light style shared by menus, windows and the editor.
static class Theme
{
    static bool dark = true;
    public static bool Dark { get => dark; set { dark = value; Paint(); } }
    public static Color Rgb(int c) => Color.FromArgb(255, Color.FromArgb(c));
    public static int Number(Color c) => c.ToArgb() & 0xFFFFFF;
    static Color Of(int dark, int light) => Rgb(Dark ? dark : light);
    /// The color of buttons, frames and switches, what is written on it, and the same under the mouse.
    public static Color Accent { get; private set; }
    public static Color OnAccent { get; private set; }
    public static Color HotAccent { get; private set; }
    static Theme() => Paint();
    static void Paint()
    {
        var s = Program.Settings; int c = Accents.Seen(Accents.Of(s?.Accent, s?.OwnAccent), Number(Back));
        Accent = Rgb(c); OnAccent = Rgb(Accents.On(c)); HotAccent = Rgb(Accents.Mix(c, 0xFFFFFF, .16));
    }
    /// After a change of the color: everything that is open takes it at once.
    public static void Recolor()
    {
        var was = Accent; Paint(); if (was == Accent) return;
        void Go(Control c)
        {
            if (c.BackColor == was) { c.BackColor = Accent; c.ForeColor = OnAccent; } else if (c is Label && c.ForeColor == was) c.ForeColor = Accent;
            foreach (Control k in c.Controls) Go(k); c.Invalidate();
        }
        foreach (var f in Application.OpenForms.Cast<Form>().ToArray()) Go(f);
    }
    public static Color Back => Of(0x202124, 0xF9FAFC);
    public static Color Card => Of(0x2D2F33, 0xE8EAEE);
    public static Color Hot => Of(0x3E4147, 0xD6DAE2);
    public static Color Ink => Of(0xECEDF0, 0x26282D);
    public static Color Strong => Of(0xFFFFFF, 0x141518);
    public static Color Muted => Of(0xA0A3AA, 0x62656C);
    public static Color Off => Of(0x5A5C62, 0xB6B9C0);
    public static Color Warn => Of(0xFFB340, 0xA85A00);
    /// Lines and light spots on a panel.
    public static Color Soft(int alpha) => Dark ? Color.FromArgb(alpha, 255, 255, 255) : Color.FromArgb(alpha * 7 / 10, 0, 0, 0);

    /// Takes the theme from the settings. "auto" is the theme of Windows, and dark if Windows does not tell. Returns true after a change.
    public static bool Update()
    {
        var was = (Dark, Accent); Dark = Program.Settings.Theme switch { "light" => false, "dark" => true, _ => WindowsIsDark() }; return was != (Dark, Accent);
    }
    static bool WindowsIsDark()
    {
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null) is not 1; }
        catch (Exception ex) { Program.Log("theme: " + ex.Message); return true; }
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

    public static void Title(Form f) { int on = Dark ? 1 : 0; DwmSetWindowAttribute(f.Handle, 20, ref on, 4); }
    public static void RoundCorners(IntPtr h) { int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4); }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    /// Dark scroll bars. Windows has no documented way, so a failure is not an error.
    public static void Scroll(Control c)
    {
        void Set() { try { if (Environment.OSVersion.Version.Build >= 18362) SetPreferredAppMode(Dark ? 2 : 3); SetWindowTheme(c.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null); } catch (EntryPointNotFoundException) { } }
        if (c.IsHandleCreated) Set(); else c.HandleCreated += (_, _) => Set();
    }

    class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back; public override Color ImageMarginGradientMiddle => Back; public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Hot; public override Color MenuItemBorder => Hot; public override Color MenuItemSelected => Hot;
        public override Color SeparatorDark => Hot; public override Color SeparatorLight => Back;
        public override Color CheckBackground => Accent; public override Color CheckSelectedBackground => Accent; public override Color ButtonSelectedBorder => Accent;
    }
    class Renderer : ToolStripProfessionalRenderer
    {
        public Renderer() : base(new Colors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Ink : Muted; base.OnRenderItemText(e); }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Ink; base.OnRenderArrow(e); }
    }
    static readonly Renderer renderer = new();
    public static void Style(ToolStripDropDown m)
    {
        m.Renderer = renderer; m.BackColor = Back; m.ForeColor = Ink; m.Font = new Font(L.Font, 10); if (L.RightToLeft) m.RightToLeft = RightToLeft.Yes;
        m.HandleCreated += (_, _) => RoundCorners(m.Handle); m.Opening += (_, _) => { m.BackColor = Back; m.ForeColor = Ink; }; // the theme can change while the menu waits
    }
    public static ContextMenuStrip Menu() { var m = new ContextMenuStrip(); Style(m); return m; }
    /// Where a line of text begins in this language.
    public static TextFormatFlags Side => L.RightToLeft ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left;
    public static DialogResult Ask(IWin32Window owner, string text, string title, MessageBoxButtons b = MessageBoxButtons.OK, MessageBoxIcon i = MessageBoxIcon.None) =>
        MessageBox.Show(owner, text, title, b, i, MessageBoxDefaultButton.Button1, L.RightToLeft ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
    public static Button Btn(string text, bool main, Action act)
    {
        var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = main ? Accent : Card, ForeColor = main ? OnAccent : Ink, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 0) };
        b.FlatAppearance.BorderSize = 0; b.Click += (_, _) => act(); return b;
    }
}

/// A screenshot pinned above other windows: drag to move, an edge, a corner or the wheel to resize,
/// double-click for the original size, the cross or Esc to close.
class PinWindow : Form
{
    [DllImport("gdi32.dll")] static extern int ExcludeClipRect(IntPtr dc, int l, int t, int r, int b);
    [DllImport("gdi32.dll")] static extern bool SetViewportOrgEx(IntPtr dc, int x, int y, IntPtr old);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int c);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, int[] r, IntPtr brush);

    const int L_ = 1, R_ = 2, T_ = 4, B_ = 8;
    readonly Bitmap img; readonly Layer fast; Layer fine, cross; Task<Layer> making; // fine: this size in the best quality, made when the size rests
    float zoom = 1; Point grab; Rectangle start; int grip = -1; bool hot; readonly System.Windows.Forms.Timer settle = new() { Interval = 160 };
    int S(int v) => v * DeviceDpi / 96;
    internal Rectangle Cross => new(ClientSize.Width - S(40), S(12), S(28), S(28)); // leaves the corner free for resizing

    public PinWindow(Bitmap img, Point at)
    {
        this.img = img; fast = new Layer(img.Width, img.Height);
        using (var g = Graphics.FromImage(fast.Image)) g.DrawImage(img, new Rectangle(Point.Empty, img.Size), new Rectangle(Point.Empty, img.Size), GraphicsUnit.Pixel);
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        KeyPreview = true; Text = L.T("Pinned screenshot", "Закреплённый снимок"); Cursor = Cursors.SizeAll; Bounds = new Rectangle(at, img.Size);
        var m = Theme.Menu();
        m.Items.Add(L.T("Copy", "Копировать"), null, (_, _) => Output.Copy(this, img));
        m.Items.Add(L.T("Save to file", "Сохранить в файл"), null, (_, _) => Output.SaveAs(this, img));
        m.Items.Add(L.T("Original size", "Исходный размер"), null, (_, _) => Zoom(1, new Point(Width / 2, Height / 2)));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("Close", "Закрыть"), null, (_, _) => Close());
        ContextMenuStrip = m; settle.Tick += (_, _) => Refine();
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(Handle); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { e.Cancel = true; }

    // ---------- size ----------
    float Limit(float z) => U.Clamp(z, Math.Min(1, 60f / Math.Min(img.Width, img.Height)), 4);
    Size At(float z) => new(Math.Max(20, (int)Math.Round(img.Width * z)), Math.Max(20, (int)Math.Round(img.Height * z)));
    void Resize_(float z, Point corner)
    {
        zoom = z; fine?.Dispose(); fine = null; settle.Stop(); settle.Start();
        Bounds = new Rectangle(corner, At(z)); Invalidate(); Update();
    }
    void Zoom(float z, Point at) { z = Limit(z); float k = z / zoom; Resize_(z, new Point(Left + (int)(at.X - at.X * k), Top + (int)(at.Y - at.Y * k))); }

    async void Refine()
    {
        settle.Stop(); if (making != null) { settle.Start(); return; }
        var z = ClientSize; if (z == img.Size || Program.Light || (long)z.Width * z.Height > 32_000_000) return;
        var made = await (making = Task.Run(() =>
        {
            var l = new Layer(z.Width, z.Height); using var g = Graphics.FromImage(l.Image);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.CompositingMode = CompositingMode.SourceCopy;
            using var same = new System.Drawing.Imaging.ImageAttributes(); same.SetWrapMode(WrapMode.TileFlipXY); // no pale line at the edges
            g.DrawImage(fast.Image, new Rectangle(Point.Empty, z), 0, 0, fast.W, fast.H, GraphicsUnit.Pixel, same); return l;
        }));
        if (IsDisposed) return; // Dispose has taken care of it
        making = null; if (ClientSize != z || fine != null) { made.Dispose(); return; }
        fine = made; Invalidate();
    }

    // ---------- mouse ----------
    int EdgeAt(Point p)
    {
        int w = ClientSize.Width, h = ClientSize.Height, m = Math.Min(S(8), Math.Min(w, h) / 5), c = Math.Min(S(20), Math.Min(w, h) / 3), e = 0;
        bool side = p.X < m || p.X >= w - m, level = p.Y < m || p.Y >= h - m; if (!side && !level) return 0;
        if (p.X < (level ? c : m)) e |= L_; else if (p.X >= w - (level ? c : m)) e |= R_;
        if (p.Y < (side ? c : m)) e |= T_; else if (p.Y >= h - (side ? c : m)) e |= B_;
        return e;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (Cross.Contains(e.Location)) { Close(); return; }
        if (e.Clicks == 2) { grip = -1; Zoom(1, e.Location); return; }
        grab = PointToScreen(e.Location); start = Bounds; grip = EdgeAt(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (grip < 0)
        {
            int at = EdgeAt(e.Location);
            var c = Cross.Contains(e.Location) ? Cursors.Hand : at switch { 0 => Cursors.SizeAll, L_ | T_ or R_ | B_ => Cursors.SizeNWSE, R_ | T_ or L_ | B_ => Cursors.SizeNESW, L_ or R_ => Cursors.SizeWE, _ => Cursors.SizeNS };
            if (Cursor != c) Cursor = c; return;
        }
        var p = PointToScreen(e.Location); int dx = p.X - grab.X, dy = p.Y - grab.Y;
        if (grip == 0) { Location = new Point(start.X + dx, start.Y + dy); return; }
        float w = start.Width, h = start.Height, ax = (grip & L_) != 0 ? -dx : (grip & R_) != 0 ? dx : 0, ay = (grip & T_) != 0 ? -dy : (grip & B_) != 0 ? dy : 0;
        float k = ax == 0 && (grip & (L_ | R_)) == 0 ? ay / h : (grip & (T_ | B_)) == 0 ? ax / w : (ax * w + ay * h) / (w * w + h * h); // a corner follows the mouse along the diagonal
        float z = Limit(w / img.Width * (1 + k)); var size = At(z);
        if (size != Size) Resize_(z, new Point((grip & L_) != 0 ? start.Right - size.Width : start.X, (grip & T_) != 0 ? start.Bottom - size.Height : start.Y));
    }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left) grip = -1; }
    protected override void OnMouseCaptureChanged(EventArgs e) => grip = -1; // another window took the mouse away
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { if (grip < 0) Zoom(zoom * (e.Delta > 0 ? 1.1f : 1 / 1.1f), e.Location); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.Control && e.KeyCode == Keys.C) Output.Copy(this, img);
        else if (e.Control && e.KeyCode == Keys.S) Output.SaveAs(this, img);
    }

    // ---------- drawing ----------
    void Picture(IntPtr dc, int w, int h) { if (fine != null && fine.W == w && fine.H == h) fine.CopyTo(dc, new Rectangle(0, 0, w, h)); else fast.StretchTo(dc, w, h, !Program.Light); }
    /// Every pixel is painted once, so nothing flickers while the size changes.
    protected override void OnPaint(PaintEventArgs e)
    {
        int w = ClientSize.Width, h = ClientSize.Height; var dc = e.Graphics.GetHdc();
        try
        {
            if (hot)
            {
                int m = S(2); var brush = CreateSolidBrush(ColorTranslator.ToWin32(Theme.Accent));
                foreach (var r in new[] { new[] { 0, 0, w, m }, new[] { 0, h - m, w, h }, new[] { 0, m, m, h - m }, new[] { w - m, m, w, h - m } }) { FillRect(dc, r, brush); ExcludeClipRect(dc, r[0], r[1], r[2], r[3]); }
                DeleteObject(brush);
                var x = Cross; cross ??= new Layer(x.Width, x.Height);
                SetViewportOrgEx(cross.Dc, -x.X, -x.Y, IntPtr.Zero); Picture(cross.Dc, w, h); SetViewportOrgEx(cross.Dc, 0, 0, IntPtr.Zero);
                using (var g = Graphics.FromImage(cross.Image))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using var b = new SolidBrush(Color.FromArgb(235, Theme.Back)); g.FillEllipse(b, 0, 0, x.Width, x.Height);
                    using var p = new Pen(Theme.Strong, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round }; int i = S(9);
                    g.DrawLine(p, i, i, x.Width - i, x.Height - i); g.DrawLine(p, x.Width - i, i, i, x.Height - i);
                }
                BitBlt(dc, x.X, x.Y, x.Width, x.Height, cross.Dc, 0, 0, 0xCC0020); ExcludeClipRect(dc, x.Left, x.Top, x.Right, x.Bottom);
            }
            Picture(dc, w, h);
        }
        finally { e.Graphics.ReleaseHdc(dc); }
    }
    protected override void Dispose(bool d)
    {
        if (d && !IsDisposed)
        {
            settle.Dispose(); if (making != null) try { making.Result.Dispose(); } catch (AggregateException) { }
            fine?.Dispose(); cross?.Dispose(); fast.Dispose(); img.Dispose();
        }
        base.Dispose(d);
    }
}

/// A small note in the corner after a screenshot of a whole monitor. A click opens the file, or saves one.
class Toast : Form
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    readonly Bitmap img; readonly string title, text; readonly System.Windows.Forms.Timer off = new() { Interval = 4500 };
    int S(int v) => v * DeviceDpi / 96;
    public Toast(Bitmap img, Screen screen, bool copied, string file, bool all)
    {
        this.img = img; title = !copied ? L.T("Saved", "Снимок сохранён") : all ? L.T("All monitors are copied", "Все экраны скопированы") : L.T("The monitor is copied", "Экран скопирован");
        text = L.Ltr($"{img.Width} × {img.Height}") + "\n" + (file != null ? L.T("Click to show the file", "Нажмите, чтобы показать файл") : L.T("Click to save to a file", "Нажмите, чтобы сохранить"));
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; BackColor = Theme.Back; Cursor = Cursors.Hand; Text = "NitSnap";
        Location = screen.WorkingArea.Location; _ = Handle; Size = new Size(S(360), S(92)); Location = new Point(screen.WorkingArea.Right - Width - S(16), screen.WorkingArea.Bottom - Height - S(16));
        SetWindowDisplayAffinity(Handle, 0x11); // the next screenshot does not see it
        off.Tick += (_, _) => { if (!Bounds.Contains(Cursor.Position)) Close(); }; off.Start();
        MouseClick += (_, e) => { off.Stop(); Hide(); if (e.Button == MouseButtons.Left) { if (file != null) Output.Show(file); else Output.SaveAs(null, img); } Close(); };
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } } // never takes the keyboard
    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(Handle); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; int pad = S(12); bool rtl = L.RightToLeft; var room = new Rectangle(rtl ? Width - pad - S(112) : pad, pad, S(112), Height - 2 * pad); float k = Math.Min(room.Width / (float)img.Width, room.Height / (float)img.Height);
        int w = Math.Max(1, (int)(img.Width * k)), h = Math.Max(1, (int)(img.Height * k)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(img, new Rectangle(room.X + (room.Width - w) / 2, room.Y + (room.Height - h) / 2, w, h));
        int x = rtl ? S(6) : room.Right + S(14), w_ = Width - room.Width - pad - S(20);
        Font Fitting(string t, int px, FontStyle st) { while (true) { var f = new Font(L.Font, S(px), st, GraphicsUnit.Pixel); if (px <= 9 || TextRenderer.MeasureText(g, t, f).Width <= w_) return f; f.Dispose(); px--; } }
        using var bold = Fitting(title, 15, FontStyle.Bold); using var small = Fitting(text, 13, FontStyle.Regular);
        TextRenderer.DrawText(g, title, bold, new Rectangle(x, S(14), w_, S(22)), Theme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | Theme.Side);
        TextRenderer.DrawText(g, text, small, new Rectangle(x, S(38), w_, S(44)), Theme.Muted, TextFormatFlags.EndEllipsis | Theme.Side);
    }
    protected override void Dispose(bool d) { if (d) { off.Dispose(); img.Dispose(); } base.Dispose(d); }
}

/// Recognized text: already on the clipboard, but it can be edited and copied again.
class TextWindow : Form
{

    /// "code": the text comes from a QR code.
    public TextWindow(string text, bool copied, bool code = false)
    {
        Text = code ? L.T("QR code", "QR-код") : L.T("Recognized text", "Распознанный текст"); Font = new Font(L.Font, 10); if (L.RightToLeft) RightToLeft = RightToLeft.Yes; BackColor = Theme.Back; ForeColor = Theme.Ink; KeyPreview = true; ShowIcon = false;
        ClientSize = new Size(620, 400); StartPosition = FormStartPosition.CenterScreen; Padding = new Padding(14); TopMost = true; MinimizeBox = false;
        var box = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BackColor = Theme.Card, ForeColor = Theme.Ink, BorderStyle = BorderStyle.None, Text = text, Font = new Font(L.Font, 11), AcceptsReturn = true, RightToLeft = RightToLeft.No };
        var note = new Label { Text = copied ? L.T("The text is already copied. You can edit it here.", "Текст уже скопирован. Здесь его можно поправить.") : L.T("The clipboard is busy, press Copy.", "Буфер обмена занят, нажмите «Копировать»."), Dock = DockStyle.Top, Height = 30, ForeColor = Theme.Muted };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
        bar.Controls.Add(Theme.Btn(L.T("Copy", "Копировать"), true, () =>
        {
            if (box.Text == "") return;
            try { Clipboard.SetDataObject(box.Text, true, 10, 100); note.Text = L.T("Copied", "Скопировано"); }
            catch (ExternalException) { note.Text = L.T("The clipboard is busy, please try again", "Буфер обмена занят, попробуйте ещё раз"); }
        }));
        if (code && Qr.Link(text) is { } link) bar.Controls.Add(Theme.Btn(L.T("Open the link", "Открыть ссылку"), false, () => { About.Open(link); Close(); })); // never by itself: the person has seen the address
        bar.Controls.Add(Theme.Btn(L.T("Close", "Закрыть"), false, Close));
        Controls.Add(box); Controls.Add(note); Controls.Add(bar);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { box.Select(0, 0); if (!SelfTest.Active) Activate(); };
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Title(this); }
}

/// Recent screenshots: a click copies, a right-click offers the rest.
class HistoryWindow : Form
{
    readonly FlowLayoutPanel list = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
    readonly Label note = new() { Dock = DockStyle.Top, Height = 40, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 0, 16, 0) };
    readonly Action<Bitmap, Point> pin;
    readonly Func<string[]> source;

    class Thumb : Control
    {
        public Bitmap Img; public string Caption; bool hot;
        public Thumb() { DoubleBuffered = true; Size = new Size(232, 176); Margin = new Padding(6); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(hot ? Theme.Hot : Theme.Card);
            if (Img != null) g.DrawImage(Img, (Width - Img.Width) / 2, 8 + (132 - Img.Height) / 2, Img.Width, Img.Height);
            TextRenderer.DrawText(g, Caption, Font, new Rectangle(0, 144, Width, 28), hot ? Theme.Ink : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (hot) { using var p = new Pen(Theme.Accent, 2); g.DrawRectangle(p, 1, 1, Width - 2, Height - 2); }
        }
        protected override void Dispose(bool d) { if (d) Img?.Dispose(); base.Dispose(d); }
    }

    public HistoryWindow(Action<Bitmap, Point> pin, Func<string[]> source = null)
    {
        this.pin = pin; this.source = source ?? Output.History;
        Text = L.T("Recent screenshots", "Последние снимки"); Font = new Font(L.Font, 9.5f); if (L.RightToLeft) RightToLeft = RightToLeft.Yes; BackColor = Theme.Back; ForeColor = Theme.Ink; KeyPreview = true; ShowIcon = false;
        ClientSize = new Size(1020, 640); StartPosition = FormStartPosition.CenterScreen;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(16, 8, 16, 0), WrapContents = false };
        bar.Controls.Add(Theme.Btn(L.T("Close", "Закрыть"), false, Close));
        bar.Controls.Add(Theme.Btn(L.T("Clear history", "Очистить историю"), false, () =>
        {
            if (Theme.Ask(this, L.T("Delete all screenshots from the history? Files you saved yourself will stay.", "Удалить все снимки из истории? Сохранённые вами файлы останутся."), L.T("History", "История"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            foreach (var f in Output.History()) Delete(f);
            Reload();
        }));
        Controls.Add(list); Controls.Add(note); Controls.Add(bar); Theme.Scroll(list);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { if (!SelfTest.Active) Activate(); Reload(); };
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Title(this); }

    static void Delete(string f) { try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Program.Log("history: " + ex.Message); } }

    int turn;
    /// Small pictures are made in the background: the window opens at once and stays responsive.
    static (Bitmap Img, string Caption) Small(string f)
    {
        using var b = Output.Load(f); float k = Math.Min(1, Math.Min(216f / b.Width, 132f / b.Height));
        var th = new Bitmap(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)));
        using var g = Graphics.FromImage(th); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(b, 0, 0, th.Width, th.Height);
        return (th, $"{File.GetLastWriteTime(f):dd.MM HH:mm}   {b.Width} × {b.Height}");
    }
    async Task Fill(List<(string File, Thumb To)> all, int my)
    {
        foreach (var (f, to) in all)
        {
            Bitmap img = null; string caption = null;
            try { (img, caption) = await Task.Run(() => Small(f)); } catch (Exception ex) { Program.Log("history: " + ex.Message); }
            if (my != turn || IsDisposed || to.IsDisposed) { img?.Dispose(); if (my != turn || IsDisposed) return; continue; }
            if (img == null) { to.Dispose(); continue; } // damaged file
            to.Img = img; to.Caption = caption; to.Invalidate();
        }
    }
    void Reload()
    {
        var all = new List<(string, Thumb)>(); turn++;
        foreach (Control c in list.Controls.Cast<Control>().ToArray()) c.Dispose();
        var files = source();
        note.Text = files.Length == 0 ? L.T("Your recent screenshots will appear here.", "Здесь появятся последние снимки.") : L.T("Click a screenshot to copy it. The last {0} are kept.", "Щёлкните снимок, чтобы скопировать его. Хранятся последние {0}.", Output.Keep);
        foreach (var f in files)
        {
            var t = new Thumb { Caption = "" }; all.Add((f, t));
            t.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) With(b => { using (b) if (Output.Copy(this, b)) Close(); }); };
            void With(Action<Bitmap> act) // the file can be gone by now
            {
                Bitmap b; try { b = Output.Load(f); }
                catch (Exception ex) { Program.Log("history: " + ex.Message); Theme.Ask(this, L.T("This screenshot is no longer in the history.", "Этого снимка больше нет в истории."), L.T("History", "История")); BeginInvoke(Reload); return; }
                act(b);
            }
            var m = Theme.Menu();
            m.Items.Add(L.T("Copy", "Копировать"), null, (_, _) => With(b => { using (b) Output.Copy(this, b); }));
            m.Items.Add(L.T("Pin to screen", "Закрепить на экране"), null, (_, _) => With(b => { pin(b, new Point(Left + 40, Top + 40)); Close(); }));
            m.Items.Add(L.T("Save to file", "Сохранить в файл"), null, (_, _) => With(b => { using (b) Output.SaveAs(this, b); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("Delete from history", "Удалить из истории"), null, (_, _) => { Delete(f); BeginInvoke(Reload); });
            t.ContextMenuStrip = m;
            list.Controls.Add(t);
        }
        _ = Fill(all, turn);
    }
}

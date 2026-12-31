using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NitSnap;

/// The dark style shared by menus and windows.
static class Theme
{
    public static readonly Color Back = Color.FromArgb(32, 33, 36), Card = Color.FromArgb(45, 47, 51), Hot = Color.FromArgb(62, 65, 71),
        Ink = Color.FromArgb(236, 237, 240), Muted = Color.FromArgb(160, 163, 170), Accent = Color.FromArgb(76, 141, 255);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

    public static void DarkTitle(Form f) { int on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4); }
    public static void RoundCorners(IntPtr h) { int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4); }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    /// Dark scroll bars. Windows has no documented way, so a failure is not an error.
    public static void DarkScroll(Control c)
    {
        void Set() { try { if (Environment.OSVersion.Version.Build >= 18362) SetPreferredAppMode(2); SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (EntryPointNotFoundException) { } }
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
        m.Renderer = renderer; m.BackColor = Back; m.ForeColor = Ink; m.Font = new Font("Segoe UI", 10);
        m.HandleCreated += (_, _) => RoundCorners(m.Handle);
    }
    public static ContextMenuStrip Menu() { var m = new ContextMenuStrip(); Style(m); return m; }
    public static Button Btn(string text, bool main, Action act)
    {
        var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = main ? Accent : Card, ForeColor = main ? Color.White : Ink, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 0) };
        b.FlatAppearance.BorderSize = 0; b.Click += (_, _) => act(); return b;
    }
}

/// A screenshot pinned above other windows: drag to move, wheel to resize, double-click to close.
class PinWindow : Form
{
    readonly Bitmap img; float zoom = 1; Point grab; bool hot, rough; readonly System.Windows.Forms.Timer settle = new() { Interval = 160 }; // rough while the wheel turns, fine after it stops
    Rectangle X_ => new(ClientSize.Width - 30, 6, 24, 24);
    public PinWindow(Bitmap img, Point at)
    {
        this.img = img;
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        DoubleBuffered = true; KeyPreview = true; Text = L.T("Pinned screenshot", "Закреплённый снимок"); Cursor = Cursors.SizeAll; Bounds = new Rectangle(at, img.Size);
        var m = Theme.Menu();
        m.Items.Add(L.T("Copy", "Копировать"), null, (_, _) => Output.Copy(this, img));
        m.Items.Add(L.T("Save to file", "Сохранить в файл"), null, (_, _) => Output.SaveAs(this, img));
        m.Items.Add(L.T("Original size", "Исходный размер"), null, (_, _) => Zoom(1, new Point(Width / 2, Height / 2)));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("Close", "Закрыть"), null, (_, _) => Close());
        ContextMenuStrip = m; settle.Tick += (_, _) => { settle.Stop(); rough = false; Invalidate(); };
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(Handle); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { e.Cancel = true; }
    void Zoom(float z, Point at)
    {
        z = U.Clamp(z, Math.Min(1, 60f / Math.Min(img.Width, img.Height)), 4);
        float k = z / zoom; zoom = z; rough = true; settle.Stop(); settle.Start();
        Bounds = new Rectangle(Left + (int)(at.X - at.X * k), Top + (int)(at.Y - at.Y * k), Math.Max(20, (int)Math.Round(img.Width * z)), Math.Max(20, (int)Math.Round(img.Height * z)));
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { if (X_.Contains(e.Location)) Close(); else grab = e.Location; } }
    protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y); }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) => Zoom(zoom * (e.Delta > 0 ? 1.1f : 1 / 1.1f), e.Location);
    protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Close(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.Control && e.KeyCode == Keys.C) Output.Copy(this, img);
        else if (e.Control && e.KeyCode == Keys.S) Output.SaveAs(this, img);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.InterpolationMode = zoom == 1 ? InterpolationMode.NearestNeighbor : rough || Program.Light ? InterpolationMode.Low : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(img, ClientRectangle, new Rectangle(Point.Empty, img.Size), GraphicsUnit.Pixel);
        if (!hot) return;
        g.PixelOffsetMode = PixelOffsetMode.Default; g.CompositingMode = CompositingMode.SourceOver;
        using var edge = new Pen(Theme.Accent, 2); g.DrawRectangle(edge, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Color.FromArgb(220, Theme.Back)); g.FillEllipse(b, X_);
        using var p = new Pen(Color.White, 2); var r = Rectangle.Inflate(X_, -8, -8); g.DrawLine(p, r.Left, r.Top, r.Right, r.Bottom); g.DrawLine(p, r.Right, r.Top, r.Left, r.Bottom);
    }
    protected override void Dispose(bool d) { if (d) { settle.Dispose(); img.Dispose(); } base.Dispose(d); }
}

/// Recognized text: already on the clipboard, but it can be edited and copied again.
class TextWindow : Form
{
    public TextWindow(string text, bool copied)
    {
        Text = L.T("Recognized text", "Распознанный текст"); Font = new Font("Segoe UI", 10); BackColor = Theme.Back; ForeColor = Theme.Ink; KeyPreview = true; ShowIcon = false;
        ClientSize = new Size(620, 400); StartPosition = FormStartPosition.CenterScreen; Padding = new Padding(14); TopMost = true; MinimizeBox = false;
        var box = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BackColor = Theme.Card, ForeColor = Theme.Ink, BorderStyle = BorderStyle.None, Text = text, Font = new Font("Segoe UI", 11), AcceptsReturn = true };
        var note = new Label { Text = copied ? L.T("The text is already copied. You can edit it here.", "Текст уже скопирован. Здесь его можно поправить.") : L.T("The clipboard is busy, press Copy.", "Буфер обмена занят, нажмите «Копировать»."), Dock = DockStyle.Top, Height = 30, ForeColor = Theme.Muted };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
        bar.Controls.Add(Theme.Btn(L.T("Copy", "Копировать"), true, () =>
        {
            if (box.Text == "") return;
            try { Clipboard.SetDataObject(box.Text, true, 10, 100); note.Text = L.T("Copied.", "Скопировано."); }
            catch (ExternalException) { note.Text = L.T("The clipboard is busy, please try again.", "Буфер обмена занят, попробуйте ещё раз."); }
        }));
        bar.Controls.Add(Theme.Btn(L.T("Close", "Закрыть"), false, Close));
        Controls.Add(box); Controls.Add(note); Controls.Add(bar);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { box.Select(0, 0); if (!SelfTest.Active) Activate(); };
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }
}

/// Recent screenshots: a click copies, a right-click offers the rest.
class HistoryWindow : Form
{
    readonly FlowLayoutPanel list = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
    readonly Label note = new() { Dock = DockStyle.Top, Height = 40, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 0, 0, 0) };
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
        Text = L.T("Recent screenshots", "Последние снимки"); Font = new Font("Segoe UI", 9.5f); BackColor = Theme.Back; ForeColor = Theme.Ink; KeyPreview = true; ShowIcon = false;
        ClientSize = new Size(1020, 640); StartPosition = FormStartPosition.CenterScreen;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(16, 8, 0, 0), WrapContents = false };
        bar.Controls.Add(Theme.Btn(L.T("Close", "Закрыть"), false, Close));
        bar.Controls.Add(Theme.Btn(L.T("Clear history", "Очистить историю"), false, () =>
        {
            if (MessageBox.Show(this, L.T("Delete all screenshots from the history? Files you saved yourself will stay.", "Удалить все снимки из истории? Сохранённые вами файлы останутся."), L.T("History", "История"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            foreach (var f in Output.History()) try { File.Delete(f); } catch (IOException) { }
            Reload();
        }));
        Controls.Add(list); Controls.Add(note); Controls.Add(bar); Theme.DarkScroll(list);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { if (!SelfTest.Active) Activate(); Reload(); };
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }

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
        note.Text = files.Length == 0 ? L.T("Your recent screenshots will appear here.", "Здесь появятся последние снимки.") : L.T($"Click a screenshot to copy it. The last {Output.Keep} are kept.", $"Щёлкните снимок, чтобы скопировать его. Хранятся последние {Output.Keep}.");
        foreach (var f in files)
        {
            var t = new Thumb { Caption = "" }; all.Add((f, t));
            t.MouseClick += (_, e) => { if (e.Button != MouseButtons.Left) return; using var b = Output.Load(f); if (Output.Copy(this, b)) Close(); };
            var m = Theme.Menu();
            m.Items.Add(L.T("Copy", "Копировать"), null, (_, _) => { using var b = Output.Load(f); Output.Copy(this, b); });
            m.Items.Add(L.T("Pin to screen", "Закрепить на экране"), null, (_, _) => { pin(Output.Load(f), new Point(Left + 40, Top + 40)); Close(); });
            m.Items.Add(L.T("Save to file", "Сохранить в файл"), null, (_, _) => { using var b = Output.Load(f); Output.SaveAs(this, b); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("Delete from history", "Удалить из истории"), null, (_, _) => { File.Delete(f); BeginInvoke(Reload); });
            t.ContextMenuStrip = m;
            list.Controls.Add(t);
        }
        _ = Fill(all, turn);
    }
}

using System.Drawing.Drawing2D;

namespace NitSnap;

/// The colors of the program as a row of circles. The last one is the person's own and opens the picker.
class ColorRow : Control
{
    readonly Action changed; readonly ToolTip tip = new(); int hover = -1;
    static int Count => Accents.All.Length + 1;
    public ColorRow(Action changed)
    {
        this.changed = changed; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Back; Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.List; Tell();
    }
    static string Title(int i) => i < Accents.All.Length ? Accents.All[i].Name() : L.T("Your own color", "Свой цвет") + "…";
    static int Now { get { int i = Array.FindIndex(Accents.All, a => a.Id == Program.Settings.Accent); return i >= 0 ? i : Program.Settings.Accent == Accents.Own ? Count - 1 : 0; } }
    void Tell() => AccessibleName = L.T("Color", "Цвет") + ": " + Title(Now);
    internal Rectangle Place(int i) { int w = Width / Count; return new Rectangle(L.RightToLeft ? Width - (i + 1) * w : i * w, 0, w, Height); }
    int At(Point p) { for (int i = 0; i < Count; i++) if (Place(i).Contains(p)) return i; return -1; }

    void Choose(int i)
    {
        var s = Program.Settings;
        if (i < Accents.All.Length) s.Accent = Accents.All[i].Id;
        else
        {
            using var w = new ColorWindow(Accents.Parse(s.OwnAccent) ?? Accents.Of(s.Accent, s.OwnAccent)); if (w.ShowDialog(FindForm()) != DialogResult.OK) return;
            s.Accent = Accents.Own; s.OwnAccent = Accents.Text(w.Color);
        }
        s.Save(); Tell(); Invalidate(); changed();
    }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); int i = At(e.Location); if (e.Button == MouseButtons.Left && i >= 0) Choose(i); }
    protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.Location); if (i == hover) return; hover = i; tip.SetToolTip(this, i < 0 ? "" : Title(i)); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Left or Keys.Right) { int i = Now + (e.KeyCode == Keys.Right != L.RightToLeft ? 1 : -1); if (i >= 0 && (i < Count - 1 || i == Count - 1 && Accents.Parse(Program.Settings.OwnAccent) != null)) Step(i); }
        else if (e.KeyCode is Keys.Space or Keys.Enter) Choose(Count - 1);
        base.OnKeyDown(e);
    }
    /// With the keys the own color is taken as it is, without the picker.
    void Step(int i) { if (i < Count - 1) { Choose(i); return; } Program.Settings.Accent = Accents.Own; Program.Settings.Save(); Tell(); Invalidate(); changed(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; float u = DeviceDpi / 96f; int own = Count - 1;
        for (int i = 0; i < Count; i++)
        {
            var p = Place(i); float cx = p.X + p.Width / 2f, cy = p.Y + p.Height / 2f, r = (i == hover ? 11 : 10) * u;
            RectangleF Round(float q) => new(cx - q, cy - q, 2 * q, 2 * q);
            if (i == own)
            {
                using (var all = new GraphicsPath())
                {
                    all.AddPolygon(Enumerable.Range(0, 36).Select(k => new PointF(cx + 1.2f * r * (float)Math.Cos(k * Math.PI / 18), cy + 1.2f * r * (float)Math.Sin(k * Math.PI / 18))).ToArray());
                    using var b = new PathGradientBrush(all) { CenterPoint = new PointF(cx, cy), CenterColor = Color.White, SurroundColors = Enumerable.Range(0, 36).Select(k => Theme.Rgb(Accents.FromHsv(k / 36.0, .75, .95))).ToArray() }; g.FillEllipse(b, Round(r));
                }
                if (Accents.Parse(Program.Settings.OwnAccent) is { } mine) { using var b = new SolidBrush(Theme.Rgb(mine)); using var gap = new SolidBrush(BackColor); g.FillEllipse(gap, Round(r - 3 * u)); g.FillEllipse(b, Round(r - 4.5f * u)); }
            }
            else { using var b = new SolidBrush(Theme.Rgb(Accents.All[i].Color)); g.FillEllipse(b, Round(r)); }
            if (i == Now) { using var ring = new Pen(Theme.Strong, 2 * u); g.DrawEllipse(ring, Round(r + 3 * u)); }
        }
        if (Focused && ShowFocusCues) { using var f = new Pen(Theme.Muted) { DashStyle = DashStyle.Dot }; g.PixelOffsetMode = PixelOffsetMode.Default; g.DrawRectangle(f, 0, 0, Width - 1, Height - 1); }
    }
    protected override void Dispose(bool d) { if (d) tip.Dispose(); base.Dispose(d); }
}

/// Picks any color: a field for strength and brightness, a strip for the hue, or its number.
class ColorWindow : ThemedForm
{
    /// An area that is painted and dragged on; "pick" gets the place from 0 to 1.
    class Field : Control
    {
        readonly Action<Graphics, Rectangle> draw; readonly Action<double, double> pick;
        public Field(Action<Graphics, Rectangle> draw, Action<double, double> pick) { this.draw = draw; this.pick = pick; Cursor = Cursors.Cross; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true); }
        protected override void OnPaint(PaintEventArgs e) => draw(e.Graphics, ClientRectangle);
        protected override void OnMouseDown(MouseEventArgs e) => OnMouseMove(e);
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pick(U.Clamp(e.X / (Width - 1f), 0, 1), U.Clamp(e.Y / (Height - 1f), 0, 1)); }
    }

    double h, s, v; bool typing; readonly TextBox number; readonly Button ok; readonly Field field, strip;
    public int Color { get; private set; }

    public ColorWindow(int color) : base(L.T("Your own color", "Свой цвет"))
    {
        ClientSize = new Size(S(380), S(318)); TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        Controls.Add(field = new Field(DrawField, (x, y) => { s = x; v = 1 - y; Show_(); }) { Bounds = At(this, 20, 20, 340, 190) });
        Controls.Add(strip = new Field(DrawStrip, (x, _) => { h = Math.Min(x, .9999); Show_(); }) { Bounds = At(this, 20, 222, 340, 22) });
        number = new TextBox { Bounds = At(this, 20, 268, 104, 30), Font = new Font("Segoe UI", 11), MaxLength = 7, BackColor = Theme.Card, ForeColor = Theme.Ink, BorderStyle = BorderStyle.FixedSingle, RightToLeft = RightToLeft.No, AccessibleName = Text };
        number.TextChanged += (_, _) => { if (typing) return; var c = Accents.Parse(number.Text); ok.Enabled = c != null; number.ForeColor = c == null ? Theme.Warn : Theme.Ink; if (c is { } n) { (h, s, v) = Accents.ToHsv(n); Show_(n); } };
        Controls.Add(number);
        ok = Btn(this, "OK", true, 140, 266, 104, 34, () => { DialogResult = DialogResult.OK; }); var no = Btn(this, L.T("Cancel", "Отмена"), false, 256, 266, 104, 34, () => { DialogResult = DialogResult.Cancel; });
        AcceptButton = ok; CancelButton = no; (h, s, v) = Accents.ToHsv(color); Show_(color, true);
    }
    /// The button shows how the color will look in the program.
    void Show_(int? exact = null, bool write = false)
    {
        Color = exact ?? Accents.FromHsv(h, s, v); int seen = Accents.Seen(Color, Theme.Number(Theme.Back)); ok.BackColor = Theme.Rgb(seen); ok.ForeColor = Theme.Rgb(Accents.On(seen)); ok.Enabled = true;
        if (exact == null || write) { typing = true; number.Text = Accents.Text(Color); number.ForeColor = Theme.Ink; typing = false; }
        field.Invalidate(); strip.Invalidate();
    }
    void DrawField(Graphics g, Rectangle r)
    {
        var big = Rectangle.Inflate(r, 1, 1); // without this the last line of a gradient begins again with the first color
        using (var b = new LinearGradientBrush(big, System.Drawing.Color.White, Theme.Rgb(Accents.FromHsv(h, 1, 1)), 0f)) g.FillRectangle(b, r);
        using (var b = new LinearGradientBrush(big, System.Drawing.Color.FromArgb(0, 0, 0, 0), System.Drawing.Color.Black, 90f)) g.FillRectangle(b, r);
        Mark(g, (float)s * (r.Width - 1), (float)(1 - v) * (r.Height - 1), Accents.FromHsv(h, s, v));
    }
    void DrawStrip(Graphics g, Rectangle r)
    {
        using (var b = new LinearGradientBrush(Rectangle.Inflate(r, 1, 1), System.Drawing.Color.Red, System.Drawing.Color.Red, 0f) { InterpolationColors = new ColorBlend { Colors = Enumerable.Range(0, 7).Select(i => Theme.Rgb(Accents.FromHsv(i % 6 / 6.0, 1, 1))).ToArray(), Positions = Enumerable.Range(0, 7).Select(i => i / 6f).ToArray() } }) g.FillRectangle(b, r);
        Mark(g, U.Clamp((float)h * (r.Width - 1), r.Height / 2f, r.Width - r.Height / 2f), r.Height / 2f, Accents.FromHsv(h, 1, 1));
    }
    void Mark(Graphics g, float x, float y, int c)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; float q = S(7); using var b = new SolidBrush(Theme.Rgb(c)); using var dark = new Pen(System.Drawing.Color.FromArgb(150, 0, 0, 0), S(4)); using var light = new Pen(System.Drawing.Color.White, S(2));
        g.DrawEllipse(dark, x - q, y - q, 2 * q, 2 * q); g.FillEllipse(b, x - q, y - q, 2 * q, 2 * q); g.DrawEllipse(light, x - q, y - q, 2 * q, 2 * q);
    }
}

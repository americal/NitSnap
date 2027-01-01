using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NitSnap;

class Overlay : Form
{
    enum Mode { Idle, Selecting, Moving, Resizing, Drawing, Erasing, Slider, Bar, Carrying, Pulling }
    class Btn { public string Id, Hint, Key, Glyph; public Tool Tool; public Figure Kind; public Rectangle R; }

    static readonly Color[] Palette =
    {
        Color.FromArgb(255, 59, 48), Color.FromArgb(255, 149, 0), Color.FromArgb(255, 214, 10), Color.FromArgb(52, 199, 89),
        Color.FromArgb(0, 122, 255), Color.FromArgb(175, 82, 222), Color.White, Color.Black
    };
    static Color Accent => Theme.Accent; static Color Panel => Color.FromArgb(248, Theme.Back); static Color Ink => Theme.Ink; static Color Muted => Theme.Muted; static Color Edge => Theme.Soft(70);

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, byte[] info);

    readonly Bitmap shot;
    readonly Layer bright, dark, back; Layer art; List<Shape> artOf; int artCount; readonly Blurs blurred;
    readonly Rectangle area;
    List<Shape> shapes = new();
    readonly Stack<List<Shape>> undo = new(), redo = new();
    readonly List<Btn> items = new();
    readonly List<(Rectangle R, Color C)> swatches = new();
    readonly List<(int X, int Y)> seps = new(); readonly List<(int X, int Top, int Bottom)> lines = new(); // thin lines on the bar and between the options
    readonly System.Windows.Forms.Timer blink = new() { Interval = 500 };
    Rectangle sel, startSel, bar, opts, slider;
    Size barShift, startShift;
    Point down, mouse;
    Mode mode; int grip; Tool tool; Shape current, target; Btn hover;
    readonly System.Windows.Forms.Timer statusOff = new() { Interval = 1800 };
    string status; bool busy;
    /// What to do after the window closes: pin the shot, show the text, open the history.
    public Bitmap CopyImage, PinImage; public Point PinAt; public string OcrText; public bool IsCode, OpenHistory;
    bool caretOn, erased; Color color; int thickness; Figure kind; string emoji;
    readonly List<Btn> kinds = new(), emojis = new(), beams = new(); // the figures of the rectangle tool, the emoji, the forms of the spotlight
    bool ShowKinds => (pick?.Tool ?? tool) == Tool.Rect; bool ShowEmoji => (pick?.Tool ?? tool) == Tool.Emoji; bool ShowBeams => (pick?.Tool ?? tool) == Tool.Spotlight;
    List<Btn> Choice => ShowKinds ? kinds : ShowEmoji ? emojis : ShowBeams ? beams : none; static readonly List<Btn> none = new();
    Figure beam; Figure Beam => pick is { Tool: Tool.Spotlight } ? pick.Kind : beam;
    int S(int v) => v * (ScaleTo > 0 ? ScaleTo : DeviceDpi) / 96;

    public Overlay(Rectangle area, Bitmap shot, List<Rectangle> windows = null)
    {
        this.windows = windows ?? new(); beam = Program.Settings.Spotlight == nameof(Figure.Ellipse) ? Figure.Ellipse : Figure.Round;
        this.area = area; (bright, dark) = Layer.Pair(shot); shot.Dispose(); this.shot = bright.Image; back = new Layer(bright.W, bright.H); blurred = new Blurs(bright);
        frame = 1000.0 / Refresh_(area) * (Program.Light ? .9 : .6); late.Tick += (_, _) => { late.Stop(); ShowChanges(); };
        color = Color.FromArgb(Program.Settings.ColorArgb); thickness = U.Clamp(Program.Settings.Thickness, 1, 20);
        kind = Figures.Parse(Program.Settings.Figure); emoji = Emoji.Known(Program.Settings.Emoji);
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; Bounds = area; Cursor = Cursors.Cross;
        Text = L.T("Screenshot", "Скриншот"); KeyPreview = true;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);

        void T(Tool t, string id, string hint, string glyph = null) => items.Add(new Btn { Id = "tool", Tool = t, Key = Keymap.Short(id), Hint = hint, Glyph = glyph });
        void A(string id, string hint, string glyph) => items.Add(new Btn { Id = id, Key = id == "close" ? "Esc" : Keymap.Short(id), Hint = hint, Glyph = glyph });
        void Sep() => items.Add(new Btn { Id = "|" });
        T(Tool.None, "pointer", L.T("Select, move, resize", "Выбрать, двигать, менять размер")); T(Tool.Pencil, "pencil", L.T("Pencil", "Карандаш"), "\uE70F"); T(Tool.Line, "line", L.T("Line", "Линия")); T(Tool.Arrow, "arrow", L.T("Arrow", "Стрелка"));
        T(Tool.Rect, "rect", Figures.Name(kind)); T(Tool.Marker, "marker", L.T("Marker", "Маркер"), "\uE7E6"); T(Tool.Text, "text", L.T("Text", "Текст")); T(Tool.Step, "step", L.T("Step number", "Номер шага")); T(Tool.Emoji, "emoji", L.T("Emoji", "Эмодзи")); T(Tool.Blur, "blur", L.T("Blur", "Размытие")); T(Tool.Spotlight, "spotlight", L.T("Spotlight", "Прожектор")); T(Tool.Eraser, "eraser", L.T("Eraser", "Ластик"), "\uE75C");
        Sep();
        A("undo", L.T("Undo", "Отменить"), "\uE7A7"); A("redo", L.T("Redo", "Вернуть"), "\uE7A6");
        Sep();
        T(Tool.Picker, "picker", L.T("Color picker", "Пипетка: код цвета"), "\uEF3C"); A("ocr", L.T("Copy text or QR code", "Прочитать текст или QR-код"), null); A("pin", L.T("Pin to screen", "Закрепить на экране"), "\uE718");
        Sep();
        A("close", L.T("Close", "Закрыть"), "\uE711"); A("save", L.T("Save to file", "Сохранить в файл"), "\uE74E"); A("copy", L.T("Copy and close", "Скопировать и закрыть"), "\uE8C8");
        foreach (var f in Figures.All) kinds.Add(new Btn { Id = "kind", Kind = f, Key = Keymap.Short("rect"), Hint = Figures.Name(f) });
        foreach (var s in Emoji.All) emojis.Add(new Btn { Id = "emoji", Glyph = s });
        foreach (var f in new[] { Figure.Round, Figure.Ellipse }) beams.Add(new Btn { Id = "beam", Kind = f, Key = Keymap.Short("spotlight"), Hint = Figures.Name(f) });

        statusOff.Tick += (_, _) => { statusOff.Stop(); status = null; Touch(); };
        blink.Tick += (_, _) => { if (Typing) { caretOn = !caretOn; Touch(); } };
    }

    bool Typing => current?.Tool == Tool.Text;
    bool HasSel => sel.Width > 2 && sel.Height > 2; public bool HasArea => HasSel;
    bool ShowOpts => tool is not (Tool.None or Tool.Eraser or Tool.Blur or Tool.Picker) || pick != null && pick.Tool != Tool.Blur;

    // ---------- a window, or the last area again ----------
    readonly List<Rectangle> windows; // on this monitor, the top one first
    Rectangle hot, glow;              // the window under the mouse, and the bright place on its way there
    /// What is shown bright.
    Rectangle Lit => sel.Width > 0 && sel.Height > 0 ? sel : glow;
    /// The window under the mouse lights up. The light glides from one window to the next with the pace of the monitor.
    void Aim()
    {
        if (mode != Mode.Idle) return; var to = sel.Width > 0 && sel.Height > 0 || tool != Tool.None ? Rectangle.Empty : windows.FirstOrDefault(r => r.Contains(mouse)); if (to == hot) return;
        bool jump = hot.IsEmpty || to.IsEmpty || Program.Light || SelfTest.Active && !Gliding; hot = to; if (jump) { glow = to; gliding++; } else Glide();
    }
    internal bool Gliding; // for the test, which usually jumps
    int gliding; [DllImport("dwmapi.dll")] static extern int DwmFlush();
    async void Glide()
    {
        int my = ++gliding; var from = glow; var to = hot; var t = System.Diagnostics.Stopwatch.StartNew();
        while (glow != to)
        {
            double k = Math.Min(1, t.Elapsed.TotalMilliseconds / 130); k = 1 - Math.Pow(1 - k, 3); int At(int a, int b) => (int)Math.Round(a + (b - a) * k);
            glow = k >= 1 ? to : Rectangle.FromLTRB(At(from.Left, to.Left), At(from.Top, to.Top), At(from.Right, to.Right), At(from.Bottom, to.Bottom)); Touch(); Update();
            await Task.Run(DwmFlush); if (my != gliding || IsDisposed || !Visible) return;
        }
    }
    /// The same area as in the last screenshot.
    public void Repeat()
    {
        if (mode != Mode.Idle || busy || shapes.Count > 0 || current != null || Last is not { IsEmpty: false } r) return;
        SetTool(Tool.None); sel = r; barShift = Size.Empty; Aim(); DoLayout(); UpdateCursor(); Touch();
    }
    Rectangle Last { get { var a = Program.Settings.LastArea; if (a is not { Length: 4 }) return Rectangle.Empty; var r = Rectangle.Intersect(new Rectangle(a[0], a[1], a[2], a[3]), new Rectangle(Point.Empty, area.Size)); return r.Width > 2 && r.Height > 2 ? r : Rectangle.Empty; } }
    /// The screenshot is finished, its place can be asked for again.
    void Done() { Program.Settings.LastArea = new[] { sel.X, sel.Y, sel.Width, sel.Height }; Close(); }

    // ---------- spotlight: everything around is dark ----------
    /// A light that is being drawn counts as soon as it can be seen.
    List<Shape> Lights { get { var l = shapes.FindAll(s => s.Tool == Tool.Spotlight); if (current is { Tool: Tool.Spotlight } && current.Box is { Width: > 2, Height: > 2 }) l.Add(current); return l; } }
    bool MovingLight => current is { Tool: Tool.Spotlight } || lift >= 0 && pick.Tool == Tool.Spotlight;
    /// The screenshot without drawings. The dark copy is there anyway, so the spotlight costs no memory and hardly any time.
    void Ground(Layer to, Rectangle r, List<Shape> lights)
    {
        if (lights.Count == 0) { bright.CopyTo(to, r); return; }
        dark.CopyTo(to, r); foreach (var s in lights) { var (box, x, y) = s.Bright; bright.CopyTo(to, r, box, x, y); }
    }
    static void DrawOne(Graphics g, Shape s, List<Shape> lights, bool faded = false, Rectangle? only = null) { s.Draw(g, faded, only); if (s.Tool == Tool.Blur && lights.Count > 0) s.Shade(g, lights, only); }
    void SetBeam(Figure f) { beam = f; if (pick is { Tool: Tool.Spotlight } && pick.Kind != f) Edit().Kind = f; Touch(); }
    int EraserR => S(10);

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int h2, uint flags);
    void Cover() => SetWindowPos(Handle, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, 0x14); // Bounds would cut it to the desktop size
    /// Windows limits a window to the size of the desktop it knows about; the screenshot decides here.
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x24) { Marshal.WriteInt32(m.LParam, 32, Math.Max(area.Width, Marshal.ReadInt32(m.LParam, 32))); Marshal.WriteInt32(m.LParam, 36, Math.Max(area.Height, Marshal.ReadInt32(m.LParam, 36))); }
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnDpiChanged(DpiChangedEventArgs e) { e.Cancel = true; }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Cover();
        if (SelfTest.Active) return;
        Activate(); SetForegroundWindow(Handle); // otherwise Ctrl+C would go to another window
        mouse = PointToClient(Cursor.Position); Aim(); Touch();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            blink.Dispose(); statusOff.Dispose(); late.Dispose();
            blurred.Dispose(); ColorText.Forget(); bright.Dispose(); dark.Dispose(); back.Dispose(); art?.Dispose();
        }
        base.Dispose(disposing);
    }

    public static Rectangle Norm(Point a, Point b) =>
        Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    // ---------- layout ----------
    int copyWidth;
    /// The button with a word is as wide as the word.
    int CopyWidth()
    {
        if (copyWidth == 0) using (var f = new Font(UiFont, S(15), FontStyle.Bold, GraphicsUnit.Pixel)) copyWidth = S(36) + TextRenderer.MeasureText(L.T("Copy", "Копировать"), f, Size.Empty, TextFormatFlags.NoPadding).Width + S(14);
        return copyWidth;
    }
    void DoLayout()
    {
        int b = S(40), pad = S(6), sep = S(13), gap = S(10), W = ClientSize.Width, H = ClientSize.Height, m = S(6), most = W - 2 * m - 2 * pad;
        int Wd(Btn x) => x.Id == "|" ? sep : x.Id == "copy" ? CopyWidth() : b;
        // A narrow screen gets the bar in rows: first the tools, then the rest.
        IEnumerable<List<Btn>> Fit(IEnumerable<Btn> some)
        {
            var row = new List<Btn>(); foreach (var i in some) { if (row.Count > 0 && row.Sum(Wd) + Wd(i) > most) { yield return row; row = new(); } if (i.Id != "|" || row.Count > 0) row.Add(i); }
            if (row.Count > 0) yield return row;
        }
        var rows = items.Sum(Wd) <= most ? new List<List<Btn>> { items } : Fit(items.TakeWhile(i => i.Id != "|")).Concat(Fit(items.SkipWhile(i => i.Id != "|"))).ToList();
        int w = rows.Max(r => r.Sum(Wd)) + 2 * pad, h = rows.Count * b + 2 * pad;
        // The options: figures or emoji, colors, thickness. What does not fit next to the figures goes below them.
        var choice = Choice; int sw = S(28), kw = S(32), cols = Math.Min(ShowEmoji ? Emoji.Row : choice.Count, Math.Max(1, most / kw)), high = cols == 0 ? 0 : (choice.Count + cols - 1) / cols * kw;
        int tail = ShowBeams ? 0 : (ShowEmoji ? 0 : sw * Palette.Length + sep) + S(170); bool under = cols > 0 && cols * kw + sep + tail > most;
        int ow = (cols == 0 ? tail : under ? Math.Max(cols * kw, tail) : cols * kw + (tail > 0 ? sep + tail : 0)) + 2 * pad, oh = under ? S(5) + high + S(42) : Math.Max(high + S(10), S(42));

        // The bar goes below the frame, above it or inside; room for the colors is reserved so that the bar does not jump.
        int need = h + S(8) + S(42);
        bool below = sel.Bottom + gap + need <= H - m, above = !below && sel.Top - gap - need >= m;
        int y = below ? sel.Bottom + gap : above ? sel.Top - gap - h : Math.Min(sel.Bottom, H) - gap - h;
        int x = sel.X + sel.Width / 2 - w / 2;
        bar = new Rectangle(U.Clamp(x + barShift.Width, m, Math.Max(m, W - w - m)), U.Clamp(y + barShift.Height, m, H - h - m), w, h);
        int oy = below ? bar.Bottom + S(8) : bar.Top - S(8) - oh;
        if (oy + oh > H - m) oy = bar.Top - S(8) - oh;
        if (oy < m) oy = bar.Bottom + S(8);
        oy = U.Clamp(oy, m, Math.Max(m, H - oh - m));
        opts = new Rectangle(U.Clamp(bar.X + (w - ow) / 2, m, Math.Max(m, W - ow - m)), oy, ow, oh);

        seps.Clear(); lines.Clear(); swatches.Clear(); int px, py = bar.Y + pad;
        foreach (var row in rows)
        {
            px = bar.X + (w - row.Sum(Wd)) / 2;
            foreach (var i in row) { if (i.Id == "|") seps.Add((px + sep / 2, py)); else i.R = new Rectangle(px, py, Wd(i), b); px += Wd(i); }
            py += b;
        }
        foreach (var i in kinds.Concat(emojis).Concat(beams)) i.R = Rectangle.Empty;
        px = opts.X + (under ? (ow - cols * kw) / 2 : pad); py = opts.Y + (under ? S(5) : (oh - high) / 2);
        for (int i = 0; i < choice.Count; i++) choice[i].R = new Rectangle(px + i % cols * kw, py + i / cols * kw, kw, kw);
        if (tail == 0) { slider = Rectangle.Empty; return; }
        px = under ? opts.X + (ow - tail) / 2 : opts.X + pad + (cols > 0 ? cols * kw + sep : 0); int ty = under ? opts.Bottom - S(42) : opts.Y, th = opts.Bottom - ty;
        void Line(int x) => lines.Add((x - S(6), ty + S(11), opts.Bottom - S(11)));
        if (cols > 0 && !under) Line(px);
        if (!ShowEmoji) { foreach (var c in Palette) { swatches.Add((new Rectangle(px, ty + (th - sw) / 2, sw, sw), c)); px += sw; } px += sep; Line(px); }
        slider = new Rectangle(px, ty, S(120), th);
    }

    IEnumerable<Point> Grips() => Grips(sel);
    static IEnumerable<Point> Grips(Rectangle r)
    {
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        yield return new(r.Left, r.Top); yield return new(cx, r.Top); yield return new(r.Right, r.Top);
        yield return new(r.Right, cy); yield return new(r.Right, r.Bottom); yield return new(cx, r.Bottom);
        yield return new(r.Left, r.Bottom); yield return new(r.Left, cy);
    }

    // ---------- a drawn object: choose, move, resize ----------
    Shape pick, over, from, edited; // the chosen one, the one under the mouse, the chosen one before the change, the copy that is being changed
    int lift = -1, version;         // while the mouse carries an object, it and everything above it are painted separately
    static Rectangle FrameOf(Shape s) => Rectangle.Inflate(s.Box, s.Rim, s.Rim);
    /// The points an object can be pulled by.
    List<(int Id, Point At)> Handles(Shape s)
    {
        if (s.IsLine) return new() { (0, s.P[0]), (1, s.P[1]) };
        var r = FrameOf(s); bool corners = s.Tool == Tool.Text || s.IsSpot;
        return Grips(r).Select((p, i) => (i, p)).Where(h => h.i % 2 == 0 || !corners && (h.i % 4 == 1 ? r.Width : r.Height) >= S(44)).ToList();
    }
    int HandleAt(Point p)
    {
        if (pick == null || tool != Tool.None) return -1;
        int r = S(8); foreach (var (id, q) in Handles(pick)) if (Math.Abs(q.X - p.X) <= r && Math.Abs(q.Y - p.Y) <= r) return id;
        return -1;
    }
    /// A rectangle is chosen by its line; once chosen, it can be carried by any place inside.
    Shape ShapeAt(Point p) => shapes.FindLast(s => s.Hit(p, S(5))) ?? (pick is { IsLine: false } && FrameOf(pick).Contains(p) ? pick : null) ?? shapes.FindLast(s => s.Tool == Tool.Spotlight && s.Box.Contains(p));
    void Pick(Shape s)
    {
        if (pick == s) return; if (pick == null) own = (color, thickness, kind, emoji);
        pick = s; edited = null; (color, thickness, kind, emoji) = own;
        if (s is { Plain: false }) { color = s.Color; thickness = U.Clamp((int)Math.Round(s.Width), 1, 20); }
        if (s != null && s.Tool == Tool.Rect) kind = s.Kind; if (s != null && s.Tool == Tool.Emoji) emoji = s.Text;
        items.First(i => i.Tool == Tool.Rect).Hint = Figures.Name(kind);
    }
    /// The color, the thickness, the figure and the emoji the person chose. While an object is chosen, the panel shows those of the object.
    (Color Color, int Thickness, Figure Kind, string Emoji) own;
    void SetEmoji(string s) { emoji = own.Emoji = s; if (pick is { Tool: Tool.Emoji } && pick.Text != s) Edit().Text = s; Touch(); }
    void SetKind(Figure f)
    {
        kind = own.Kind = f; if (pick is { Tool: Tool.Rect } && pick.Kind != f) Edit().Kind = f;
        items.First(i => i.Tool == Tool.Rect).Hint = Figures.Name(f); Touch();
    }
    /// The chosen object as a copy that may be changed, the undo history keeps the old one. A series of changes is one undo step.
    Shape Edit()
    {
        if (edited != pick) { int i = shapes.IndexOf(pick); Remember(); shapes = new(shapes); shapes[i] = pick = edited = pick.Clone(); }
        else if (lift < 0) shapes = new(shapes); // a new list is painted anew
        version++; return pick;
    }
    void Change(int dx, int dy)
    {
        if (lift < 0) { if (Math.Abs(dx) + Math.Abs(dy) < 3) return; Edit(); lift = shapes.IndexOf(pick); }
        if (mode == Mode.Carrying) pick.Carry(from, dx, dy); else pick.Pull(from, grip, dx, dy, (ModifierKeys & Keys.Shift) != 0);
        version++;
    }
    int GripAt(Point p)
    {
        if (!HasSel) return -1;
        int r = tool == Tool.None ? S(9) : S(6), i = 0;
        foreach (var q in Grips()) { if (Math.Abs(q.X - p.X) <= r && Math.Abs(q.Y - p.Y) <= r) return i; i++; }
        return -1;
    }
    bool OnPanel(Point p) => HasSel && (bar.Contains(p) || (ShowOpts && opts.Contains(p)));
    Btn BtnAt(Point p) => HasSel && mode == Mode.Idle ? items.Concat(Choice).FirstOrDefault(b => b.Id != "|" && b.R.Contains(p)) : null;
    bool Enabled_(Btn b) => b.Id switch { "undo" => undo.Count > 0 || Typing, "redo" => redo.Count > 0, _ => true };

    // ---------- mouse ----------
    protected override void OnMouseDown(MouseEventArgs e)
    {
        mouse = down = e.Location;
        if (mode != Mode.Idle || busy) return;
        edited = null; Aim();
        if (e.Button == MouseButtons.Right)
        {
            if (Typing) CommitText();
            else if (tool != Tool.None) SetTool(Tool.None);
            else if (pick != null) Pick(null);
            else if (!HasSel) { Close(); return; }
            else if (shapes.Count == 0) { sel = Rectangle.Empty; barShift = Size.Empty; Aim(); }
            UpdateCursor(); Touch(); return;
        }
        if (e.Button != MouseButtons.Left) return;

        if (OnPanel(e.Location))
        {
            if (BtnAt(e.Location) is Btn b) { Press(b); return; }
            if (ShowOpts && slider.Contains(e.Location)) { mode = Mode.Slider; Slide(e.X); }
            else if (ShowOpts && opts.Contains(e.Location))
            {
                foreach (var (r, c) in swatches) if (r.Contains(e.Location)) { color = own.Color = c; if (current != null) current.Color = c; else if (pick != null) Edit().Color = c; }
            }
            else { mode = Mode.Bar; startShift = barShift; }
            Touch(); return;
        }

        if (tool == Tool.Picker) { PickColor(e.Location); return; }

        int g = HandleAt(e.Location);
        if (g >= 0) { mode = Mode.Pulling; grip = g; from = pick; Touch(); return; }
        g = GripAt(e.Location);
        if (g >= 0) { CommitText(); mode = Mode.Resizing; grip = g; startSel = sel; }
        else if (HasSel && sel.Contains(e.Location))
        {
            bool wasTyping = Typing;
            CommitText();
            if (tool == Tool.None) { Pick(ShapeAt(e.Location)); from = pick; over = null; mode = pick != null ? Mode.Carrying : Mode.Moving; startSel = sel; }
            else if (tool == Tool.Eraser) { mode = Mode.Erasing; erased = false; Erase(e.Location, e.Location); }
            else if (tool == Tool.Text)
            {
                if (!wasTyping) // a click outside the typed text only finishes typing
                {
                    current = new Shape { Tool = tool, Color = color, Width = thickness, P = { new Point(e.X, e.Y - (12 + thickness * 3) * 2 / 3) } };
                    caretOn = true; blink.Start();
                }
            }
            else
            {
                current = new Shape { Tool = tool, Color = color, Width = thickness, Kind = tool == Tool.Spotlight ? beam : kind, P = { e.Location } };
                if (tool == Tool.Blur) current.Blurred = blurred; if (tool == Tool.Emoji) current.Text = emoji;
                if (tool == Tool.Step) current.Number = shapes.Where(s => s.Tool == Tool.Step).Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;
                else if (tool is not (Tool.Pencil or Tool.Marker or Tool.Emoji)) current.P.Add(e.Location);
                mode = Mode.Drawing;
            }
        }
        else if (Typing) CommitText();
        else if (pick != null) Pick(null);
        else if (shapes.Count == 0) { mode = Mode.Selecting; sel = new Rectangle(e.Location, Size.Empty); barShift = Size.Empty; SetTool(Tool.None); }
        Touch();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = new Point(U.Clamp(e.X, 0, ClientSize.Width), U.Clamp(e.Y, 0, ClientSize.Height));
        int dx = p.X - down.X, dy = p.Y - down.Y;
        var prev = mouse; mouse = p;
        switch (mode)
        {
            case Mode.Selecting: sel = !hot.IsEmpty && Math.Abs(dx) < S(5) && Math.Abs(dy) < S(5) ? new Rectangle(down, Size.Empty) : Norm(down, p); break; // a click may shake a little
            case Mode.Moving:
                sel.X = U.Clamp(startSel.X + dx, 0, ClientSize.Width - sel.Width);
                sel.Y = U.Clamp(startSel.Y + dy, 0, ClientSize.Height - sel.Height);
                break;
            case Mode.Resizing:
                int l = startSel.Left, t = startSel.Top, r = startSel.Right, b = startSel.Bottom;
                if (grip is 0 or 6 or 7) l += dx; if (grip is 2 or 3 or 4) r += dx;
                if (grip is 0 or 1 or 2) t += dy; if (grip is 4 or 5 or 6) b += dy;
                sel = Rectangle.Intersect(Norm(new(l, t), new(r, b)), ClientRectangle);
                break;
            case Mode.Drawing:
                if (current.Tool is Tool.Pencil or Tool.Marker) { if (current.P[current.P.Count - 1] != p) current.P.Add(p); }
                else if (current.IsSpot) current.P[0] = p;
                else if (current.Tool == Tool.Blur) current.P[1] = p;
                else current.P[1] = (ModifierKeys & Keys.Shift) != 0 ? Snap(current.P[0], p, current.Tool) : p;
                break;
            case Mode.Carrying: case Mode.Pulling: Change(dx, dy); break;
            case Mode.Erasing: Erase(prev, p); break;
            case Mode.Slider: Slide(p.X); break;
            case Mode.Bar: barShift = new Size(startShift.Width + dx, startShift.Height + dy); DoLayout(); break;
            default:
                var aimed = hot; Aim(); var h = BtnAt(p);
                var tg = tool == Tool.Eraser && HasSel && sel.Contains(p) && !OnPanel(p) ? shapes.FindLast(s => s.Hit(p, EraserR)) : null;
                var under = tool == Tool.None && HasSel && sel.Contains(p) && !OnPanel(p) && HandleAt(p) < 0 && GripAt(p) < 0 ? ShapeAt(p) : null;
                bool redraw = h != hover || tg != target || under != over || (tool == Tool.Eraser && HasSel) || tool == Tool.Picker || aimed != hot;
                hover = h; target = tg; over = under;
                if (redraw) Touch(true);
                UpdateCursor();
                return;
        }
        Touch(true);
    }

    internal static Point Snap(Point a, Point b, Tool t)
    {
        int dx = b.X - a.X, dy = b.Y - a.Y;
        if (t is Tool.Rect or Tool.Spotlight) { int m = Math.Max(Math.Abs(dx), Math.Abs(dy)); return new(a.X + (dx < 0 ? -m : m), a.Y + (dy < 0 ? -m : m)); }
        double len = Math.Sqrt((double)dx * dx + (double)dy * dy), ang = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
        return new(a.X + (int)Math.Round(len * Math.Cos(ang)), a.Y + (int)Math.Round(len * Math.Sin(ang)));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || mode == Mode.Idle) return;
        if (mode == Mode.Drawing)
        {
            var box = Norm(current.P[0], current.P[current.P.Count - 1]);
            if (!current.Plain || box.Width > 2 && box.Height > 2) { Remember(); if (current.Tool == Tool.Spotlight) shapes = new(shapes); shapes.Add(current); }
            current = null;
        }
        if (mode == Mode.Bar) // remember only what fitted on the screen
        {
            var shown = bar.Location; var want = barShift; barShift = Size.Empty; DoLayout();
            var home = bar.Location; barShift = new Size(shown.X - home.X, shown.Y - home.Y); DoLayout();
            if (bar.Location != shown) { barShift = want; DoLayout(); }
        }
        if (lift >= 0) { lift = -1; shapes = new(shapes); if (!pick.Plain) thickness = U.Clamp((int)Math.Round(pick.Width), 1, 20); }
        if (!HasSel) sel = mode == Mode.Selecting ? hot : Rectangle.Empty; // a click takes the whole window
        mode = Mode.Idle; target = null; edited = null; Aim();
        DoLayout(); hover = BtnAt(e.Location); UpdateCursor(); Touch();
    }

    protected override void OnMouseWheel(MouseEventArgs e) => SetThickness(thickness + Math.Sign(e.Delta));
    void Slide(int x) => SetThickness(1 + (int)Math.Round((x - slider.X - S(6)) * 19.0 / (slider.Width - S(12))));
    void SetThickness(int v)
    {
        if (mode is Mode.Carrying or Mode.Pulling) return;
        bool same = thickness == U.Clamp(v, 1, 20); thickness = own.Thickness = U.Clamp(v, 1, 20);
        if (current != null) current.Width = thickness; else if (pick is { Plain: false } && !same) Edit().Width = thickness;
        Touch();
    }

    void Erase(Point a, Point b)
    {
        int steps = 1 + (int)(Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2)) / EraserR);
        for (int i = 0; i <= steps; i++)
        {
            var p = new Point(a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps);
            if (!shapes.Any(s => s.Hit(p, EraserR))) continue;
            if (!erased) { Remember(); erased = true; } // one eraser stroke is one undo step
            shapes = shapes.Where(s => !s.Hit(p, EraserR)).ToList();
        }
        target = null;
    }

    void UpdateCursor()
    {
        var c = Cursors.Cross;
        if (HasSel && (tool != Tool.Picker || OnPanel(mouse)))
        {
            int g = GripAt(mouse), h = HandleAt(mouse);
            if (OnPanel(mouse)) c = BtnAt(mouse) != null || (ShowOpts && opts.Contains(mouse)) ? Cursors.Hand : Cursors.SizeAll;
            else if (h >= 0 && pick.IsLine) c = Cursors.Cross;
            else if (over != null && over != pick) c = Cursors.Hand;
            else if (g >= 0 || h >= 0) c = ((h >= 0 ? h : g) % 4) switch { 0 => Cursors.SizeNWSE, 1 => Cursors.SizeNS, 2 => Cursors.SizeNESW, _ => Cursors.SizeWE };

            else if (sel.Contains(mouse)) c = tool switch { Tool.None => Cursors.SizeAll, Tool.Text => Cursors.IBeam, _ => Cursors.Cross };
        }
        if (Cursor != c) Cursor = c;
    }

    void SetTool(Tool t) { CommitText(); tool = t; target = null; over = null; Pick(null); Aim(); if (t == Tool.Blur) blurred.Make(0); UpdateCursor(); Touch(); } // the blurred picture is usually ready before the first click

    void Press(Btn b)
    {
        switch (b.Id)
        {
            case "tool": SetTool(tool == b.Tool ? Tool.None : b.Tool); break;
            case "kind": SetKind(b.Kind); break;
            case "emoji": SetEmoji(b.Glyph); break;
            case "beam": SetBeam(b.Kind); break;
            case "undo": Undo(); break;
            case "redo": Redo(); break;
            case "ocr": Recognize(); break;
            case "pin": Pin(); break;
            case "copy": CopyAndClose(); break;
            case "save": SaveAs(); break;
            case "close": Close(); break;
        }
    }

    // ---------- keyboard ----------
    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        if (busy && e.KeyCode != Keys.Escape) { e.SuppressKeyPress = true; return; }
        bool ctrl = e.Control && !e.Alt; if (ctrl) e.SuppressKeyPress = true;
        if (e.KeyCode == Keys.Escape && !ctrl)
        {
            e.SuppressKeyPress = true;
            if (Typing) { current = null; blink.Stop(); Touch(); } else if (pick != null && mode == Mode.Idle) { Pick(null); Touch(); } else Close();
        }
        else if (ctrl && e.KeyCode == Keys.V) { if (Typing && Clipboard.ContainsText()) { current.Text += Clipboard.GetText().Replace("\r\n", "\n"); Touch(); } }
        else if (Typing && !ctrl && e.KeyCode is < Keys.F1 or > Keys.F24) return; // letters go into the text, also those with Alt
        else if (e.KeyCode == Keys.Enter && !ctrl) { e.SuppressKeyPress = true; CopyAndClose(); }
        else if (Command(e.KeyData) is { } id) { e.SuppressKeyPress = true; Run(id); }
        else if (pick != null && mode == Mode.Idle && e.KeyCode is Keys.Delete or Keys.Back) { e.SuppressKeyPress = true; if (pick != null) { Remember(); shapes = shapes.Where(s => s != pick).ToList(); Pick(null); over = null; Touch(); } }
        else if (pick != null && mode == Mode.Idle && e.KeyCode is >= Keys.Left and <= Keys.Down)
        {
            int step = e.Shift ? 10 : 1, x = e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0, y = e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
            e.SuppressKeyPress = true; Edit().Carry(pick.Clone(), x, y); over = null; Touch();
        }
    }
    /// The command for a key. Key codes do not depend on the keyboard layout.
    static string Command(Keys k) => Keymap.Find(WinKeys.Combo(k));
    static Tool ToolOf(string id) => id switch { "pointer" => Tool.None, "pencil" => Tool.Pencil, "line" => Tool.Line, "arrow" => Tool.Arrow, "rect" => Tool.Rect, "marker" => Tool.Marker, "text" => Tool.Text, "step" => Tool.Step, "emoji" => Tool.Emoji, "blur" => Tool.Blur, "spotlight" => Tool.Spotlight, "eraser" => Tool.Eraser, _ => Tool.Picker };
    void Run(string id)
    {
        bool idle = mode == Mode.Idle;
        switch (id)
        {
            case "copy": CopyAndClose(); break;
            case "save": SaveAs(); break;
            case "ocr": Recognize(); break;
            case "pin": Pin(); break;
            case "undo": Undo(); break;
            case "redo": Redo(); break;
            case "all": if (shapes.Count == 0 && current == null && idle) { sel = ClientRectangle; barShift = Size.Empty; Aim(); DoLayout(); Touch(); } break;
            case "last": Repeat(); break;
            case "history": if (!HasSel && idle) { OpenHistory = true; Close(); } break;
            case "picker": if (idle) SetTool(tool == Tool.Picker ? Tool.None : Tool.Picker); break;
            default:
                if (!HasSel || !idle) break;
                var t = ToolOf(id); // the same key again: the next figure, the other form of the spotlight, no emoji
                if (tool != t || t is not (Tool.Rect or Tool.Spotlight or Tool.Emoji)) SetTool(t); else if (t == Tool.Rect) SetKind(Figures.Next(kind)); else if (t == Tool.Spotlight) SetBeam(beam == Figure.Round ? Figure.Ellipse : Figure.Round); else SetTool(Tool.None);
                break;
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (!Typing) return;
        e.Handled = true;
        if (e.KeyChar == '\b') current.Text = Emoji.Cut(current.Text);
        else if (e.KeyChar == '\r') current.Text += "\n";
        else if (e.KeyChar >= ' ') current.Text += e.KeyChar;
        caretOn = true;
        Touch();
    }

    // ---------- undo history ----------
    void Remember() { undo.Push(new(shapes)); redo.Clear(); edited = null; }
    void CommitText()
    {
        if (!Typing) return;
        if (current.Text.Trim() != "") { Remember(); shapes.Add(current); }
        current = null; blink.Stop(); Touch();
    }
    void Undo()
    {
        if (Typing) { current = null; blink.Stop(); }
        else if (mode == Mode.Idle && undo.Count > 0) { redo.Push(shapes); shapes = undo.Pop(); }
        target = null; over = null; Pick(null); Touch();
    }
    void Redo()
    {
        if (Typing || mode != Mode.Idle || redo.Count == 0) return;
        undo.Push(shapes); shapes = redo.Pop(); target = null; over = null; Pick(null); Touch();
    }

    // ---------- for the self-test ----------
    internal int ShapeCount => shapes.Count;
    internal Rectangle Aimed => glow; internal Rectangle Area => sel; internal Figure Light => Beam; internal void AimAt(params Rectangle[] r) => windows.AddRange(r);
    internal Point BeamAt(Figure f) { DoLayout(); var r = beams.First(b => b.Kind == f).R; return new(r.X + r.Width / 2, r.Y + r.Height / 2); }
    internal Shape Picked => pick;
    internal Shape At(int i) => shapes[i];
    internal Point HandleOf(int id) => Handles(pick).First(h => h.Id == id).At;
    internal Point Center(string id, Tool t = Tool.None)
    {
        var r = items.First(i => i.Id == id && (id != "tool" || i.Tool == t)).R;
        return new(r.X + r.Width / 2, r.Y + r.Height / 2);
    }
    internal Bitmap Result() => Render();
    internal Point Center(Figure f) { DoLayout(); var r = kinds[(int)f].R; return new(r.X + r.Width / 2, r.Y + r.Height / 2); }
    internal (Color Color, int Thickness, Figure Kind, string Emoji) Now => (color, thickness, kind, emoji);
    internal (Color Color, int Thickness, Figure Kind, string Emoji) Own => pick == null ? Now : own;
    internal Point CenterOf(string emoji) { DoLayout(); var r = emojis.First(b => b.Glyph == emoji).R; return new(r.X + r.Width / 2, r.Y + r.Height / 2); }
    /// What sticks out of the screen or lies on something else, "" if the panels are fine.
    internal string Misplaced()
    {
        DoLayout(); var bad = new List<string>(); var places = items.Where(i => i.Id != "|").Concat(Choice).Select(i => (Name: i.Id + i.Tool + i.Kind + i.Glyph, i.R)).ToList();
        if (ShowOpts) { places.AddRange(swatches.Select((x, i) => ("color " + i, x.R))); if (!slider.IsEmpty) places.Add(("slider", new Rectangle(slider.X, slider.Y, slider.Width + S(50), slider.Height))); if (bar.IntersectsWith(opts)) bad.Add("the panels lie on each other"); }
        for (int i = 0; i < places.Count; i++)
        {
            var (name, r) = places[i]; if (!ClientRectangle.Contains(r) || !bar.Contains(r) && !(ShowOpts && opts.Contains(r)) || r.Width <= 0) bad.Add(name + " " + r);
            for (int j = 0; j < i; j++) if (places[j].R.IntersectsWith(r)) bad.Add(name + " on " + places[j].Name);
        }
        return string.Join(", ", bad);
    }
    internal int ScaleTo = 0; // another scale of the screen, for the test
    /// The hints that do not fit into the place that is repainted for them.
    internal IEnumerable<string> TooLong()
    {
        using var g = CreateGraphics(); using var f = new Font(UiFont, S(14), GraphicsUnit.Pixel);
        return items.Concat(kinds).Concat(beams).Where(b => b.Hint != null).Select(b => b.Hint + b.Key).Concat(new[] { L.T("The clipboard is busy, please try again", "Буфер обмена занят, попробуйте ещё раз"), L.T("Could not read the text", "Не удалось распознать текст") }).Where(t => g.MeasureString(t, f).Width > S(480)).ToArray();
    }
    internal Point Swatch(int i) { DoLayout(); var r = swatches[i].R; return new(r.X + r.Width / 2, r.Y + r.Height / 2); }

    // ---------- result ----------
    Bitmap Render()
    {
        CommitText();
        var bmp = new Bitmap(sel.Width, sel.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp); var lights = Lights; var from = shot;
        if (lights.Count > 0) { Ground(back, sel, lights); dirty.Add(Everything); from = back.Image; } // "back" is painted again afterwards
        g.DrawImage(from, new Rectangle(Point.Empty, sel.Size), sel, GraphicsUnit.Pixel);
        g.TranslateTransform(-sel.X, -sel.Y);
        foreach (var s in shapes) DrawOne(g, s, lights);
        return bmp;
    }

    void CopyAndClose()
    {
        if (!HasSel || mode != Mode.Idle) return;
        CopyImage = Render(); Done(); // the window goes away at once, the copying follows
    }

    void SaveAs()
    {
        if (!HasSel || mode != Mode.Idle) return;
        using var bmp = Render();
        if (!Output.SaveAs(this, bmp)) return;
        Output.Remember(bmp); Done();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (SelfTest.Active) return;
        if (pick == null) own = (color, thickness, kind, emoji);
        Program.Settings.ColorArgb = own.Color.ToArgb(); Program.Settings.Thickness = own.Thickness; Program.Settings.Figure = own.Kind.ToString(); Program.Settings.Emoji = own.Emoji; Program.Settings.Spotlight = beam.ToString(); Program.Settings.Save();
    }

    void Say(string text, bool stay = false) { status = text; statusOff.Stop(); if (!stay) statusOff.Start(); Touch(); }

    void PickColor(Point p)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= shot.Width || p.Y >= shot.Height) return;
        color = shot.GetPixel(p.X, p.Y);
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        if (SelfTest.Active) { Say(L.T("Copied ", "Скопировано ") + hex); return; }
        try { Clipboard.SetDataObject(hex, true, 10, 50); Say(L.T("Copied ", "Скопировано ") + hex); }
        catch (ExternalException) { Say(L.T("The clipboard is busy, please try again", "Буфер обмена занят, попробуйте ещё раз")); }
    }

    void Pin()
    {
        if (!HasSel || mode != Mode.Idle || busy) return;
        PinImage = Render(); PinAt = new Point(area.X + sel.X, area.Y + sel.Y); Done();
    }

    async void Recognize()
    {
        if (!HasSel || mode != Mode.Idle || busy) return;
        busy = true; Say(L.T("Reading the text…", "Распознаю текст…"), true);
        string text = null, error = null;
        try
        {
            var gray = bright.Gray(sel); var size = sel.Size; var codes = await Task.Run(() => Qr.Read(gray, size.Width, size.Height)); // a code first: letters would be found in its pattern too
            if (codes.Length > 0) { IsCode = true; text = string.Join("\r\n\r\n", codes); } else using (var bmp = Render()) text = await Ocr.Read(bmp);
        }
        catch (Exception ex) { error = ex.Message; Program.Log("ocr: " + ex); }
        busy = false;
        if (IsDisposed || !Visible) return;
        if (error != null) Say(L.T("Could not read the text", "Не удалось распознать текст"));
        else if (string.IsNullOrWhiteSpace(text)) Say(L.T("No text found", "Текст не найден"));
        else { OcrText = text; Done(); }
    }

    // ---------- drawing ----------
    internal static readonly string IconFont = HasFont("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    static readonly string latin = HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI"; static string UiFont => L.Font == "Segoe UI" ? latin : L.Font;
    static bool HasFont(string n) { using var f = new Font(n, 10); return f.Name == n; }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static void Fill(Graphics g, RectangleF r, float rad, Color c) { using var p = Round(r, rad); using var b = new SolidBrush(c); g.FillPath(b, p); }
    void Card(Graphics g, Rectangle r, int rad)
    {
        if (!Program.Light) for (int i = 6; i >= 1; i--) Fill(g, RectangleF.Inflate(new RectangleF(r.X, r.Y + S(3), r.Width, r.Height), i, i), rad + i, Color.FromArgb(14, 0, 0, 0));
        Fill(g, r, rad, Panel);
        using var p = Round(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), rad); using var pen = new Pen(Edge);
        g.DrawPath(pen, p);
    }

    /// A pill with text; keys are drawn in a box. "at" is the top left corner, or the horizontal center.
    void Pill(Graphics g, Point at, bool center, bool up, params (string Text, bool Key)[] parts) => Pill(g, at, center, up, 14, parts);
    /// Letters are sharp only on whole pixels and with the smoothing that is set in Windows.
    static void Write(Graphics g, string text, Font f, Brush b, RectangleF r, StringFormat sf, bool icon = false)
    {
        var (offset, hint) = (g.PixelOffsetMode, g.TextRenderingHint); g.PixelOffsetMode = PixelOffsetMode.Default;
        g.TextRenderingHint = !icon && SystemInformation.IsFontSmoothingEnabled && SystemInformation.FontSmoothingType == 2 ? TextRenderingHint.ClearTypeGridFit : TextRenderingHint.AntiAliasGridFit;
        g.DrawString(text, f, b, r, sf); (g.PixelOffsetMode, g.TextRenderingHint) = (offset, hint);
    }
    /// Sizes above 14 are for the big hint: more air, a frame and a shadow, so that it is seen on any picture.
    void Pill(Graphics g, Point at, bool center, bool up, int size, params (string Text, bool Key)[] parts)
    {
        bool big = size > 14; int Z(int v) => S(v * size) / 13; if (L.RightToLeft) parts = parts.Reverse().ToArray();
        using var f = new Font(UiFont, S(size), GraphicsUnit.Pixel); using var kf = new Font(UiFont, S(size), big ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Theme.Strong);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var back_ = new StringFormat(sf); if (L.RightToLeft) back_.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        var ws = parts.Select(p => (int)Math.Ceiling(g.MeasureString(p.Text, p.Key ? kf : f).Width) + (p.Key ? Z(6) : 0)).ToArray();
        int Gap(int i) => i == 0 ? 0 : big && parts[i].Key ? Z(12) : Z(4);
        int h = Z(big ? 34 : 28), pad = Z(big ? 10 : 6), w = ws.Sum() + parts.Select((_, i) => Gap(i)).Sum() + 2 * pad;
        if (big && w > ClientSize.Width - S(24)) { if (L.RightToLeft) parts = parts.Reverse().ToArray(); if (size == 15 && parts.Length > 3) Pill(g, at, center, up, size, parts.Where((_, i) => i is not (3 or 4)).ToArray()); else Pill(g, at, center, up, size - 1, parts); return; } // a very narrow screen: fewer hints
        int x = U.Clamp(center ? at.X - w / 2 : at.X, 0, Math.Max(0, ClientSize.Width - w - S(4))), y = up ? at.Y - h : at.Y;
        if (big) Card(g, new Rectangle(x, y, w, h), S(10)); else Fill(g, new RectangleF(x, y, w, h), S(8), Panel);
        int px = x + pad;
        for (int i = 0; i < parts.Length; i++)
        {
            px += Gap(i); var r = new RectangleF(px, y, ws[i], h); int e = Z(big ? 6 : 5);
            if (parts[i].Key) Fill(g, new RectangleF(px, y + e, ws[i], h - 2 * e), S(5), Theme.Soft(big ? 70 : 45));
            Write(g, parts[i].Text, parts[i].Key ? kf : f, ink, r, parts[i].Key || parts[i].Text.All(c => c < 0x590) ? sf : back_); px += ws[i];
        }
    }

    // ---------- what to repaint ----------
    // The window keeps its last picture in "back". A change repaints only the places that look different now,
    // so the time does not depend on the size of the monitor.
    readonly List<Rectangle> dirty = new();
    readonly System.Windows.Forms.Timer late = new() { Interval = 15 };
    readonly System.Diagnostics.Stopwatch sincePaint = System.Diagnostics.Stopwatch.StartNew(); readonly double frame;
    List<(string Name, object Key, Rectangle R)> parts; Rectangle lastLit; List<Shape> lastShapes; int lastCount; (Shape Of, int Points, Color C, float W) lastLine;
    int frames, slowFrames;
    /// Painting did not keep up with 60 pictures a second.
    public bool Slow => frames >= 20 && slowFrames * 3 >= frames;

    internal static double Refresh_(Rectangle area)
    {
        if (Program.Light) return 60;
        var info = new byte[220]; info[68] = 220; // DEVMODE, the refresh rate is at 184
        int hz = EnumDisplaySettingsW(Screen.FromRectangle(area).DeviceName, -1, info) ? BitConverter.ToInt32(info, 184) : 0;
        return hz is >= 30 and <= 1000 ? hz : 60;
    }

    bool Panels => mode is not (Mode.Selecting or Mode.Moving or Mode.Resizing);
    Point Chip(out bool inside)
    {
        var at = Lit; var chip = new Rectangle(at.X, at.Y - S(36), S(110), S(28));
        inside = chip.Y < S(2) || (Panels && HasSel && (chip.IntersectsWith(bar) || (ShowOpts && chip.IntersectsWith(opts))));
        return new Point(inside ? at.X + S(10) : at.X, inside ? at.Y + S(10) : chip.Y);
    }
    /// The hint goes above the bar, below it or past the colors: never over them and never off the screen.
    int TipY(out bool up)
    {
        int tipH = S(38); bool optsAbove = ShowOpts && opts.Y < bar.Y;
        up = !optsAbove && bar.Y > tipH || bar.Bottom + tipH > ClientSize.Height;
        return up ? (optsAbove ? opts.Y : bar.Y) - S(6) : bar.Bottom + S(6);
    }
    Rectangle LoupeBox()
    {
        int d = 11 * S(11), x = mouse.X + S(20), y = mouse.Y + S(20);
        if (x + d > ClientSize.Width - S(8)) x = mouse.X - S(20) - d;
        if (y + d + S(40) > ClientSize.Height) y = mouse.Y - S(56) - d;
        return new Rectangle(x, y, d, d);
    }
    Rectangle Shadow(Rectangle r) => Rectangle.Inflate(r, 8 + S(3), 8 + S(3));

    /// Everything drawn over the screenshot: what it looks like (Key) and the area it may cover.
    List<(string Name, object Key, Rectangle R)> Parts()
    {
        var l = new List<(string, object, Rectangle)>(); int w = ClientSize.Width;
        void Size_(Size z) { var at = Chip(out _); l.Add(("size", (z, at), new Rectangle(Math.Max(0, Math.Min(at.X, w - S(180))) - 1, at.Y - 1, S(182), S(33)))); }
        void Loupe_() { var r = LoupeBox(); l.Add(("loupe", mouse, Shadow(new Rectangle(r.X - S(10), r.Y - S(4), r.Width + S(20), r.Height + S(44))))); }
        if (sel.Width <= 0 || sel.Height <= 0)
        {
            if (!glow.IsEmpty) Size_(hot.Size);
            if (mode == Mode.Idle) l.Add(("hint", status ?? "", new Rectangle(0, 0, w, S(130))));
            if (tool == Tool.Picker) Loupe_();
            return l;
        }
        if (Panels) DoLayout();
        Size_(sel.Size); if (Lights.Count > 0) l.Add(("dark", true, Everything));
        if (Typing) { var b = current.TextBox(current.Text == "" ? L.T("Type here", "Введите текст") : current.Text); l.Add(("current", (current, current.Text, current.Color, current.Width, caretOn), Rectangle.Inflate(Rectangle.Ceiling(b), 16 + (int)current.Width, 10))); }
        else if (current != null) l.Add(("current", (current, current.P[0], current.P[current.P.Count - 1], current.P.Count, current.Color, current.Width), current.Area));
        if (target != null) l.Add(("target", target, target.Area));
        if (lift >= 0) l.Add(("lift", version, pick.Area));
        if (over != null && over != pick) l.Add(("over", over, Rectangle.Inflate(FrameOf(over), S(8), S(8))));
        if (pick != null) l.Add(("pick", (pick, version), Rectangle.Inflate(FrameOf(pick), S(8), S(8))));
        if (tool == Tool.Eraser && sel.Contains(mouse) && !OnPanel(mouse)) l.Add(("eraser", mouse, new Rectangle(mouse.X - EraserR - 3, mouse.Y - EraserR - 3, 2 * EraserR + 7, 2 * EraserR + 7)));
        if (Panels)
        {
            l.Add(("bar", (tool, hover, undo.Count > 0 || Typing, redo.Count > 0, bar, kind), Shadow(bar)));
            if (ShowOpts) l.Add(("colors", (color, thickness, opts, kind, (emoji, Beam, ShowBeams), hover is { Id: "kind" or "emoji" or "beam" } ? hover : null), Shadow(opts)));
            if (status != null || hover?.Hint != null)
            {
                int y = TipY(out bool up), half = S(260), cx = status != null ? bar.X + bar.Width / 2 : hover.R.X + hover.R.Width / 2;
                l.Add(("tip", (status, hover, cx, y), new Rectangle(U.Clamp(cx - half, 0, Math.Max(0, w - 2 * half - S(4))) - 1, (up ? y - S(31) : y) - 1, 2 * half + S(4) + 2, S(34))));
            }
        }
        if (tool == Tool.Picker && !OnPanel(mouse)) Loupe_();
        return l;
    }

    IEnumerable<Rectangle> Edges(Rectangle r)
    {
        if (r.Width <= 0 || r.Height <= 0) yield break;
        int m = S(5) + S(2) + 2, w = r.Width + 2 * m;
        yield return new(r.Left - m, r.Top - m, w, 2 * m); yield return new(r.Left - m, r.Bottom - m, w, 2 * m);
        yield return new(r.Left - m, r.Top - m, 2 * m, r.Height + 2 * m); yield return new(r.Right - m, r.Top - m, 2 * m, r.Height + 2 * m);
    }
    /// The parts of a that are not in b.
    static IEnumerable<Rectangle> Minus(Rectangle a, Rectangle b)
    {
        var c = Rectangle.Intersect(a, b); if (c.Width <= 0 || c.Height <= 0) { yield return a; yield break; }
        yield return Rectangle.FromLTRB(a.Left, a.Top, a.Right, c.Top); yield return Rectangle.FromLTRB(a.Left, c.Bottom, a.Right, a.Bottom);
        yield return Rectangle.FromLTRB(a.Left, c.Top, c.Left, c.Bottom); yield return Rectangle.FromLTRB(c.Right, c.Top, a.Right, c.Bottom);
    }

    /// Call after every change. "motion" keeps the pace of the monitor instead of painting for every message of a fast mouse.
    void Touch(bool motion = false)
    {
        var was = parts; parts = Parts(); bool grips = mode != Mode.Selecting;
        if (was == null) dirty.Add(Everything);
        else
        {
            var line = lastLine;
            bool longer = current != null && !Typing && current == line.Of && current.Tool is Tool.Pencil or Tool.Marker && current != null && current == line.Of && current.Color == line.C && current.Width == line.W;
            foreach (var p in parts)
            {
                var o = was.FirstOrDefault(x => x.Name == p.Name);
                if (o.Name != null && o.R == p.R && o.Key.Equals(p.Key)) continue;
                if (p.Name == "current" && longer) { dirty.Add(current.Around(Math.Max(0, line.Points - 3))); continue; }
                dirty.Add(p.R); if (o.Name != null) dirty.Add(o.R);
            }
            foreach (var o in was) if (!parts.Any(p => p.Name == o.Name)) dirty.Add(o.R);
            if (Lit != lastLit) { dirty.AddRange(Edges(lastLit)); dirty.AddRange(Edges(Lit)); dirty.AddRange(Minus(Lit, lastLit)); dirty.AddRange(Minus(lastLit, Lit)); }
            if (grips != lastGrips || HasSel != lastHas) dirty.AddRange(Edges(Lit));
            if (shapes != lastShapes) dirty.Add(sel); else if (shapes.Count != lastCount) dirty.Add(shapes[shapes.Count - 1].Area);
        }
        lastLit = Lit; lastHas = HasSel; lastGrips = grips; lastShapes = shapes; lastCount = shapes.Count; lastLine = current == null ? default : (current, current.P.Count, current.Color, current.Width);
        if (dirty.Count == 0) return;
        if (dirty.Count > 200) { dirty.Clear(); told = 0; dirty.Add(Everything); }
        if (motion && sincePaint.Elapsed.TotalMilliseconds < frame) { late.Start(); return; }
        ShowChanges(); if (motion) Update(); // Windows paints only when the mouse rests, a fast mouse never does
    }
    bool lastGrips, lastHas;
    Rectangle Everything => new(0, 0, back.W, back.H);
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (parts != null) { dirty.Add(Everything); Touch(); } }
    int told; // how many of the changes Windows knows about: telling it twice would paint twice
    void ShowChanges() { for (; told < dirty.Count; told++) Invalidate(dirty[told]); }

    /// Brings "back" up to date and returns what has changed.
    List<Rectangle> Compose()
    {
        var all = new Rectangle(0, 0, back.W, back.H); var rs = new List<Rectangle>();
        if (parts == null) Touch();
        foreach (var d in dirty.OrderByDescending(r => (long)r.Width * r.Height)) { var r = Rectangle.Intersect(d, all); if (r.Width > 0 && r.Height > 0 && !rs.Any(x => x.Contains(r))) rs.Add(r); }
        dirty.Clear(); told = 0; if (rs.Count == 0) return rs;
        if (rs.Sum(r => (long)r.Width * r.Height) > (long)back.W * back.H) { rs.Clear(); rs.Add(all); }
        Layer top = null; var lights = Lights;
        if (shapes.Count > 0 && target == null && !MovingLight)
        {
            int count = lift < 0 ? shapes.Count : lift;
            if (art == null) { art = new Layer(bright.W, bright.H); artOf = null; }
            if (artOf != shapes || artCount > count) { Ground(art, all, lights); artCount = 0; artOf = shapes; }
            if (artCount < count) using (var a = Graphics.FromImage(art.Image)) while (artCount < count) DrawOne(a, shapes[artCount++], lights);
            top = art;
        }
        foreach (var r in rs) { var s = Rectangle.Intersect(r, Lit); if (s != r) dark.CopyTo(back, r); if (top != null) top.CopyTo(back, s); else Ground(back, s, lights); }
        using var clip = new Region(rs[0]); for (int i = 1; i < rs.Count; i++) clip.Union(rs[i]);
        using var g = Graphics.FromImage(back.Image); g.Clip = clip;
        Paint_(g, r => rs.Any(x => x.IntersectsWith(r)), Rectangle.Ceiling(clip.GetBounds(g)));
        return rs;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        double t0 = sincePaint.Elapsed.TotalMilliseconds;
        bool newer = told < dirty.Count || parts == null; var changed = Compose();
        var dc = e.Graphics.GetHdc(); back.CopyTo(dc, e.ClipRectangle); e.Graphics.ReleaseHdc(dc);
        if (newer) using (var g = CreateGraphics()) { dc = g.GetHdc(); foreach (var r in changed) back.CopyTo(dc, r); g.ReleaseHdc(dc); } // asking Windows for one more paint could go on forever
        if (mode != Mode.Idle) { frames++; if (sincePaint.Elapsed.TotalMilliseconds - t0 > 1000 / 60.0) slowFrames++; }
        sincePaint.Restart(); late.Stop(); Painted++;
    }
    internal volatile int Painted; // for the speed test

    /// For the speed test: paints the changes into another place.
    internal void PaintNow(IntPtr dc) { foreach (var r in Compose()) back.CopyTo(dc, r); }
    /// For the test: how many pixels a full repaint would change.
    internal unsafe int Stale(string save = null)
    {
        Compose(); int n = back.W * back.H, bad = 0; var now = new int[n]; Marshal.Copy((IntPtr)back.Bits, now, 0, n);
        if (save != null) back.Image.Save(save + "-now.png");
        dirty.Add(Everything); Compose();
        fixed (int* p = now) for (int i = 0; i < n; i++) if (((uint)p[i] ^ back.Bits[i]) << 8 != 0) { bad++; Wrong = $"{i % back.W},{i / back.W}"; }
        return bad;
    }
    internal string Wrong;
    internal bool OnBar(Point p) => HasSel && bar.Contains(p);
    internal bool Dragging => mode != Mode.Idle;

    void Paint_(Graphics g, Func<Rectangle, bool> need, Rectangle box)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        bool Need(string name) => parts.Any(p => p.Name == name && need(p.R));

        if (sel.Width <= 0 || sel.Height <= 0)
        {
            if (!glow.IsEmpty && Edges(glow).Any(need)) { int t = S(3); var (x, y, w, h) = (glow.X, glow.Y, glow.Width, glow.Height); using var a = new SolidBrush(Accent); g.FillRectangles(a, new Rectangle[] { new(x, y, w, t), new(x, y + h - t, w, t), new(x, y, t, h), new(x + w - t, y, t, h) }); }
            if (Need("size")) Pill(g, Chip(out _), false, false, ($"{hot.Width} × {hot.Height}", false));
            if (Need("hint"))
            {
                var keys = new List<(string, bool)> { (windows.Count > 0 ? L.T("Drag to select an area or click a window", "Выделите область или щёлкните окно") : L.T("Drag to select an area", "Выделите область мышкой"), false) };
                void Tip(string key, string what) { if (key != "") { keys.Add((key, true)); keys.Add((what, false)); } }
                Tip(Keymap.Short("all"), L.T("whole monitor", "весь монитор")); Tip(Keymap.Short("picker"), L.T("color picker", "пипетка")); Tip(Keymap.Short("history"), L.T("history", "история"));
                if (!Last.IsEmpty) Tip(Keymap.Short("last"), L.T("last area", "прошлая область")); Tip("Esc", L.T("cancel", "отмена"));
                Pill(g, new Point(ClientSize.Width / 2, S(28)), true, false, 17, keys.ToArray());
                if (status != null) Pill(g, new Point(ClientSize.Width / 2, S(90)), true, false, (status, false));
            }
            if (Need("loupe")) Loupe(g);
            return;
        }

        g.PixelOffsetMode = PixelOffsetMode.Default; // drawings on the screen and in the file must match
        var state = g.Save(); g.SetClip(sel, CombineMode.Intersect); var lights = Lights; Rectangle? Near(Shape s) => s.P.Count < 2000 && s.Tool != Tool.Blur ? null : box;
        if (target != null) foreach (var s in shapes) { if (need(s.Area)) DrawOne(g, s, lights, s == target, box); }
        else if (MovingLight || lift >= 0) for (int i = MovingLight ? 0 : lift; i < shapes.Count; i++) if (need(shapes[i].Area)) DrawOne(g, shapes[i], lights, false, Near(shapes[i]));
        if (Need("current")) { if (Typing) DrawTyping(g); else if (current.Tool != Tool.Spotlight) DrawOne(g, current, lights, false, box); else using (var edge = new Pen(Accent, S(1))) if (current.Box is { Width: > 2, Height: > 2 }) current.Edge(g, edge); }
        if (Need("eraser"))
        {
            int r = EraserR;
            using var fill = new SolidBrush(Color.FromArgb(70, 255, 255, 255)); using var outer = new Pen(Color.FromArgb(160, 0, 0, 0), 3); using var inner = new Pen(Color.White, 1.5f);
            g.FillEllipse(fill, mouse.X - r, mouse.Y - r, 2 * r, 2 * r); g.DrawEllipse(outer, mouse.X - r, mouse.Y - r, 2 * r, 2 * r); g.DrawEllipse(inner, mouse.X - r, mouse.Y - r, 2 * r, 2 * r);
        }
        g.Restore(state);

        if (Edges(sel).Any(need))
        {
            g.SmoothingMode = SmoothingMode.None;
            using (var a = new Pen(Accent, S(2)) { Alignment = PenAlignment.Outset }) g.DrawRectangle(a, sel.X - 1, sel.Y - 1, sel.Width + 1, sel.Height + 1);
            if (!Program.Light) g.SmoothingMode = SmoothingMode.AntiAlias;
            if (mode != Mode.Selecting)
            {
                float q = S(5); using var ring = new Pen(Accent, S(2));
                foreach (var p in Grips()) { g.FillEllipse(Brushes.White, p.X - q, p.Y - q, 2 * q, 2 * q); g.DrawEllipse(ring, p.X - q, p.Y - q, 2 * q, 2 * q); }
            }
        }
        if (Need("over")) Outline(g, over, false);
        if (Need("pick")) Outline(g, pick, true);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality; // whole numbers are the edges of pixels: panels and icons get sharp borders
        if (Need("size")) Pill(g, Chip(out _), false, false, ($"{sel.Width} × {sel.Height}", false));
        if (Need("bar")) DrawBar(g);
        if (Need("colors")) DrawColors(g);
        if (Need("tip"))
        {
            int y = TipY(out bool up);
            if (status != null) Pill(g, new Point(bar.X + bar.Width / 2, y), true, up, (status, false));
            else Pill(g, new Point(hover.R.X + hover.R.Width / 2, y), true, up, new[] { (hover.Hint, false), (hover.Key, true) }.Where(p => p.Item1 != "").ToArray());
        }
        if (Need("loupe")) Loupe(g);
    }
    /// The frame of an object under the mouse, or the frame of the chosen one with the points to pull.
    void Outline(Graphics g, Shape s, bool chosen)
    {
        if (!s.IsLine)
        {
            g.SmoothingMode = SmoothingMode.None; using var dark_ = new Pen(Color.FromArgb(110, 0, 0, 0)); using var line = new Pen(Accent) { DashPattern = new float[] { 5, 3 } };
            var r = FrameOf(s); g.DrawRectangle(dark_, r); g.DrawRectangle(line, r);
        }
        if (!chosen && !s.IsLine) return;
        g.SmoothingMode = SmoothingMode.AntiAlias; float q = S(chosen ? 5 : 3); using var ring = new Pen(Accent, S(2));
        foreach (var (_, p) in Handles(s)) { g.FillEllipse(Brushes.White, p.X - q, p.Y - q, 2 * q, 2 * q); g.DrawEllipse(ring, p.X - q, p.Y - q, 2 * q, 2 * q); }
    }
    /// The picker's magnifier: 11×11 pixels around the cursor and the color code.
    void Loupe(Graphics g)
    {
        if (mouse.X < 0 || mouse.Y < 0 || mouse.X >= shot.Width || mouse.Y >= shot.Height) return;
        int n = 11, z = S(11), d = n * z, x = LoupeBox().X, y = LoupeBox().Y;
        Card(g, new Rectangle(x - S(4), y - S(4), d + S(8), d + S(8)), S(8));
        g.SmoothingMode = SmoothingMode.None;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int px = mouse.X + i - n / 2, py = mouse.Y + j - n / 2;
                using var b = new SolidBrush(px < 0 || py < 0 || px >= shot.Width || py >= shot.Height ? Color.Black : shot.GetPixel(px, py));
                g.FillRectangle(b, x + i * z, y + j * z, z, z);
            }
        int o = n / 2 * z;
        g.DrawRectangle(Pens.Black, x + o - 1, y + o - 1, z + 1, z + 1); g.DrawRectangle(Pens.White, x + o - 2, y + o - 2, z + 3, z + 3);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var c = shot.GetPixel(mouse.X, mouse.Y);
        Pill(g, new Point(x + d / 2, y + d + S(8)), true, false, ($"#{c.R:X2}{c.G:X2}{c.B:X2}", false));
    }

    void DrawTyping(Graphics g)
    {
        var box = current.TextBox(current.Text == "" ? L.T("Type here", "Введите текст") : current.Text);
        using (var p = new Pen(Accent, 1) { DashPattern = new float[] { 4, 3 } }) g.DrawRectangle(p, box.X - 5, box.Y - 3, box.Width + 12, box.Height + 6);
        if (current.Text == "") new Shape { Tool = Tool.Text, Color = current.Color, Width = current.Width, P = current.P, Text = L.T("Type here", "Введите текст") }.Draw(g, true);
        else current.Draw(g);
        if (!caretOn) return;
        var last = current.TextBox(current.Text.Split('\n').Last());
        float lh = last.Height, y = box.Y + (current.Text.Split('\n').Length - 1) * lh, x = current.Text == "" ? box.X : box.X + (current.Text.EndsWith("\n") ? 0 : last.Width);
        using var c = new Pen(current.Color, 2); g.DrawLine(c, x + 1, y + 2, x + 1, y + lh - 2);
    }

    void DrawBar(Graphics g)
    {
        using var ic = new Font(IconFont, S(20), GraphicsUnit.Pixel);
        using var tf = new Font(UiFont, S(21), FontStyle.Bold, GraphicsUnit.Pixel);
        using var cf = new Font(UiFont, S(15), FontStyle.Bold, GraphicsUnit.Pixel);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var line = new Pen(Theme.Soft(50));
        Card(g, bar, S(12));
        foreach (var (x, y) in seps) g.DrawLine(line, x, y + S(8), x, y + S(32));
        foreach (var b in items)
        {
            if (b.Id == "|") continue;
            var cell = Rectangle.Inflate(b.R, -S(1), -S(1));
            bool on = b.Id == "tool" && b.Tool == tool, hot = b == hover && Enabled_(b);
            if (b.Id == "copy") Fill(g, cell, S(8), hot ? Theme.HotAccent : Accent);
            else if (on) Fill(g, cell, S(8), Accent);
            else if (hot) Fill(g, cell, S(8), Theme.Soft(38));
            var col = !Enabled_(b) ? Theme.Off : on || b.Id == "copy" ? Theme.OnAccent : Ink;
            using var br = new SolidBrush(col);
            using var pen = new Pen(col, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            var r = Rectangle.Inflate(b.R, -S(12), -S(12));
            if (b.Id == "copy")
            {
                Write(g, b.Glyph, ic, br, new RectangleF(b.R.X + S(6), b.R.Y + S(1), S(28), b.R.Height), mid, true);
                Write(g, L.T("Copy", "Копировать"), cf, br, new RectangleF(b.R.X + S(32), b.R.Y, b.R.Width - S(34), b.R.Height), mid);
            }
            else if (b.Glyph != null) Write(g, b.Glyph, ic, br, new RectangleF(b.R.X, b.R.Y + S(1), b.R.Width, b.R.Height), mid, true);
            else if (b.Id == "ocr")
            {
                int k = S(5); var o = Rectangle.Inflate(b.R, -S(10), -S(10));
                g.DrawLines(pen, new[] { new Point(o.Left, o.Top + k), new Point(o.Left, o.Top), new Point(o.Left + k, o.Top) });
                g.DrawLines(pen, new[] { new Point(o.Right - k, o.Top), new Point(o.Right, o.Top), new Point(o.Right, o.Top + k) });
                g.DrawLines(pen, new[] { new Point(o.Right, o.Bottom - k), new Point(o.Right, o.Bottom), new Point(o.Right - k, o.Bottom) });
                g.DrawLines(pen, new[] { new Point(o.Left + k, o.Bottom), new Point(o.Left, o.Bottom), new Point(o.Left, o.Bottom - k) });
                using var af = new Font(UiFont, S(13), FontStyle.Bold, GraphicsUnit.Pixel); Write(g, "A", af, br, b.R, mid);
            }
            else switch (b.Tool)
            {
                case Tool.Step:
                    g.DrawEllipse(pen, Rectangle.Inflate(b.R, -S(10), -S(10)));
                    using (var sf = new Font(UiFont, S(13), FontStyle.Bold, GraphicsUnit.Pixel)) Write(g, "1", sf, br, b.R, mid);
                    break;
                case Tool.Blur:
                    var br0 = Rectangle.Inflate(b.R, -S(10), -S(10)); int cs = br0.Width / 4;
                    for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++)
                    {
                        using var q = new SolidBrush(Color.FromArgb((i + j) % 2 == 0 ? 255 : 90, col));
                        g.FillRectangle(q, br0.X + i * cs, br0.Y + j * cs, cs, cs);
                    }
                    break;
                case Tool.Text: Write(g, "T", tf, br, b.R, mid); break;
                case Tool.Spotlight:
                    using (var mask = Round(Rectangle.Inflate(b.R, -S(10), -S(10)), S(4))) { mask.FillMode = FillMode.Alternate; mask.AddEllipse(Rectangle.Inflate(b.R, -S(14), -S(14))); g.FillPath(br, mask); }
                    break;
                case Tool.Emoji:
                    var face = Rectangle.Inflate(b.R, -S(10), -S(10)); g.DrawEllipse(pen, face); float eye = S(3) / 2f;
                    foreach (int side in new[] { -1, 1 }) g.FillEllipse(br, b.R.X + b.R.Width / 2f + side * S(4) - eye, b.R.Y + S(17) - eye, 2 * eye, 2 * eye);
                    g.DrawArc(pen, RectangleF.Inflate(face, -S(5), -S(5)), 25, 130); break;
                case Tool.Rect: Symbol(g, pen, kind, r); break;
                case Tool.Line: g.DrawLine(pen, r.Left, r.Bottom, r.Right, r.Top); break;
                case Tool.Arrow:
                    g.DrawLine(pen, r.Left, r.Bottom, r.Right, r.Top);
                    g.DrawLines(pen, new[] { new Point(r.Right - S(8), r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Top + S(8)) }); break;
                default: // mouse pointer
                    float u = S(17) / 15f, ox = b.R.X + S(14), oy = b.R.Y + S(10);
                    g.FillPolygon(br, new[] { new PointF(0, 0), new PointF(0, 15), new PointF(4, 11.5f), new PointF(6.5f, 17), new PointF(9, 16), new PointF(6.6f, 10.6f), new PointF(11.5f, 10.4f) }
                        .Select(p => new PointF(ox + p.X * u, oy + p.Y * u)).ToArray()); break;
            }
        }

    }

    /// A figure as an icon.
    void Symbol(Graphics g, Pen pen, Figure f, Rectangle r)
    {
        if (f == Figure.Star) r.Inflate(S(2), S(2)); else if (f is Figure.Rect or Figure.Round) r.Inflate(0, -S(1)); // figures of different forms look equally big
        if (f == Figure.Ellipse) g.DrawEllipse(pen, r); else g.DrawPolygon(pen, Figures.Outline(f, r.X, r.Y, r.Width, r.Height).Select(p => new PointF(p.X, p.Y)).ToArray());
    }

    void DrawColors(Graphics g)
    {
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var line = new Pen(Theme.Soft(50));
        {
            Card(g, opts, S(12));
            foreach (var (x, top, bottom) in lines) g.DrawLine(line, x, top, x, bottom);
            if (ShowEmoji) foreach (var b in emojis)
            {
                var cell = Rectangle.Inflate(b.R, -S(1), -S(1)); int e = S(22);
                if (b.Glyph == emoji || b == hover) Fill(g, cell, S(7), Theme.Soft(b.Glyph == emoji ? 60 : 38));
                if (b.Glyph == emoji) { using var ring = Round(RectangleF.Inflate(cell, -S(1), -S(1)), S(6)); using var pen = new Pen(Accent, S(2)); g.DrawPath(pen, ring); }
                g.PixelOffsetMode = PixelOffsetMode.Default; ColorText.Draw(g, b.Glyph, b.R.X + (b.R.Width - e) / 2, b.R.Y + (b.R.Height - e) / 2, e); g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            }
            if (ShowKinds || ShowBeams)
            {
                foreach (var b in Choice)
                {
                    bool on = b.Kind == (ShowBeams ? Beam : kind); var cell = Rectangle.Inflate(b.R, -S(1), -S(1)); if (on) Fill(g, cell, S(7), Accent); else if (b == hover) Fill(g, cell, S(7), Theme.Soft(38));
                    using var pen = new Pen(on ? Theme.OnAccent : Ink, S(2)) { LineJoin = LineJoin.Round }; Symbol(g, pen, b.Kind, Rectangle.Inflate(b.R, -S(9), -S(9)));
                }
            }
            foreach (var (r, c) in swatches)
            {
                float d = S(18), cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                using var cb = new SolidBrush(c); using var rim = new Pen(Theme.Soft(90));
                g.FillEllipse(cb, cx - d / 2, cy - d / 2, d, d); g.DrawEllipse(rim, cx - d / 2, cy - d / 2, d, d);
                if (c.ToArgb() == color.ToArgb()) { using var pick = new Pen(Theme.Strong, S(2)); g.DrawEllipse(pick, cx - d / 2 - S(3), cy - d / 2 - S(3), d + S(6), d + S(6)); }
            }
            if (slider.IsEmpty) return;
            float x0 = slider.X + S(6), x1 = slider.Right - S(6), y = slider.Y + slider.Height / 2f, kx = x0 + (x1 - x0) * (thickness - 1) / 19f, k = S(7);
            Fill(g, new RectangleF(x0, y - S(2), x1 - x0, S(4)), S(2), Theme.Soft(70));
            Fill(g, new RectangleF(x0, y - S(2), Math.Max(S(4), kx - x0), S(4)), S(2), Accent);
            using (var knob = new SolidBrush(Theme.Dark ? Color.White : Accent)) g.FillEllipse(knob, kx - k, y - k, 2 * k, 2 * k);
            using var mb = new SolidBrush(Muted); using var nf = new Font(UiFont, S(14), GraphicsUnit.Pixel);
            Write(g, thickness.ToString(), nf, mb, new RectangleF(slider.Right, slider.Y, S(50), slider.Height), mid);
        }
    }
}

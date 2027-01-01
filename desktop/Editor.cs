using Avalonia.Input;
using Avalonia.Threading;
using SkiaSharp;

namespace NitSnap;

/// The screenshot editor: selection, tools, undo and drawing. It knows nothing about windows,
/// works in pixels of the screenshot and paints itself on a Skia canvas.
class Editor
{
    enum Mode { Idle, Selecting, Moving, Resizing, Drawing, Erasing, Slider, Bar, Carrying, Pulling }
    class Btn { public string Id, Hint, Key, Glyph; public Tool Tool; public Figure Kind; public SKRectI R; }

    static readonly SKColor[] Palette =
    {
        new(255, 59, 48), new(255, 149, 0), new(255, 214, 10), new(52, 199, 89), new(0, 122, 255), new(175, 82, 222), SKColors.White, SKColors.Black
    };
    static SKColor Accent => Look.Accent; static SKColor Panel => Look.Panel; static SKColor Ink => Look.Ink; static SKColor Muted => Look.Muted;


    public readonly SKBitmap Shot;
    public readonly int W, H;
    readonly float k;
    readonly SKImage image; readonly Task<SKImage> dark; readonly Blurs blurred; // made in the background
    List<Shape> shapes = new();
    readonly Stack<List<Shape>> undo = new(), redo = new();
    readonly List<Btn> items = new(), kinds = new(), emojis = new(), beams = new(); // kinds: the figures of the rectangle tool, beams: the forms of the spotlight
    readonly List<(SKRectI R, SKColor C)> swatches = new();
    readonly List<(int X, int Y)> seps = new(); readonly List<(int X, int Top, int Bottom)> lines = new(); // thin lines on the bar and between the options
    SKRectI sel, startSel, bar, opts, slider;
    SKPointI barShift, startShift, down, mouse;
    Mode mode; int grip; Tool tool; Shape current, target; Btn hover;
    readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(500) }, statusOff = new() { Interval = TimeSpan.FromMilliseconds(1800) };
    string status; bool caretOn, erased; SKColor color; int thickness; Figure kind; string emoji;

    /// Light mode for slow computers: no shadows, less smoothing.
    public bool Light;
    /// The mouse is dragging something.
    public bool InMotion => mode != Mode.Idle;
    /// Set while a dialog is open or text is being read: only Esc works then.
    public bool Busy;
    /// The window does these.
    public Action Changed = () => { }, Closing = () => { }, HistoryWanted = () => { };
    public Action<string> ActionWanted = _ => { };      // copy, save, pin, ocr
    public Action<string> ColorPicked = _ => { };
    public Action PasteWanted = () => { };

    /// What the person chose. While an object is chosen, the panel shows the color, the thickness, the figure and the emoji of the object.
    public (SKColor Color, int Thickness, Figure Kind, string Emoji) Own => pick == null ? Now : own;
    (SKColor Color, int Thickness, Figure Kind, string Emoji) own;
    internal (SKColor Color, int Thickness, Figure Kind, string Emoji) Now => (color, thickness, kind, emoji);
    public SKPointI SelectionAt => sel.Location;
    public StandardCursorType Cursor { get; private set; } = StandardCursorType.Cross;

    int S(float v) => (int)Math.Round(v * k);

    // ---------- a window, or the last area again ----------
    /// The windows on this monitor, the top one first. Empty if the desktop does not tell.
    public List<SKRectI> Windows = new();
    /// The place of the last screenshot: x, y, width, height.
    public int[] LastArea;
    /// Calls back before the next picture. Without it nothing glides.
    public Action<Action> NextFrame;
    SKRectI hot, glow; int gliding; // the window under the mouse, the bright place on its way there
    static bool Any(SKRectI r) => r.Width > 0 && r.Height > 0;
    /// What is shown bright.
    SKRectI Lit => Any(sel) ? sel : glow;
    /// The window under the mouse lights up, and the light glides from one window to the next.
    public void Aim()
    {
        if (mode != Mode.Idle) return; var to = Any(sel) || tool != Tool.None ? SKRectI.Empty : Windows.FirstOrDefault(r => In(r, mouse)); if (to == hot) return;
        bool jump = !Any(hot) || !Any(to) || Light || NextFrame == null; hot = to; if (jump) { glow = to; gliding++; } else Glide();
    }
    void Glide()
    {
        int my = ++gliding; var from = glow; var to = hot; var t = System.Diagnostics.Stopwatch.StartNew(); Step();
        void Step()
        {
            if (my != gliding || gone) return; double f = Math.Min(1, t.Elapsed.TotalMilliseconds / 130); f = 1 - Math.Pow(1 - f, 3); int At(int a, int b) => (int)Math.Round(a + (b - a) * f);
            glow = f >= 1 ? to : new(At(from.Left, to.Left), At(from.Top, to.Top), At(from.Right, to.Right), At(from.Bottom, to.Bottom)); Changed(); if (glow != to) NextFrame(Step);
        }
    }
    SKRectI Last { get { if (LastArea is not { Length: 4 } a || a.Any(v => v is < 0 or > 100000)) return SKRectI.Empty; var r = SKRectI.Intersect(SKRectI.Create(a[0], a[1], a[2], a[3]), new(0, 0, W, H)); return r.Width > 2 && r.Height > 2 ? r : SKRectI.Empty; } }
    /// The same area as in the last screenshot.
    public void Repeat()
    {
        if (mode != Mode.Idle || Busy || shapes.Count > 0 || current != null || !Any(Last)) return;
        SetTool(Tool.None); sel = Last; barShift = default; Aim(); DoLayout(); UpdateCursor(); Changed();
    }
    public SKRectI Selection => sel;
    /// The brightness of the selected pixels, for reading codes.
    public unsafe byte[] Gray()
    {
        var g = new byte[sel.Width * sel.Height]; int i = 0;
        for (int y = sel.Top; y < sel.Bottom; y++) { var p = (byte*)Shot.GetPixels() + (long)y * Shot.RowBytes + sel.Left * 4L; for (int x = 0; x < sel.Width; x++, p += 4) g[i++] = (byte)((p[0] * 29 + p[1] * 150 + p[2] * 77) >> 8); }
        return g;
    }

    // ---------- spotlight: everything around is dark ----------
    Figure beam = Figure.Round; public Figure OwnBeam { get => beam; set => beam = value == Figure.Ellipse ? value : Figure.Round; }
    Figure Beam => pick is { Tool: Tool.Spotlight } ? pick.Kind : beam;
    void SetBeam(Figure f) { beam = f; if (pick is { Tool: Tool.Spotlight } && pick.Kind != f) Edit().Kind = f; Changed(); }
    /// A light that is being drawn counts as soon as it can be seen.
    List<Shape> Lights { get { var l = shapes.FindAll(s => s.Tool == Tool.Spotlight); if (current is { Tool: Tool.Spotlight } && current.Frame is { Width: > 2, Height: > 2 }) l.Add(current); return l; } }
    static void Part(SKCanvas g, SKImage i, SKRect r) => g.DrawImage(i, r, r);
    /// The screenshot without drawings.
    void Ground(SKCanvas g, SKRectI area, List<Shape> lights)
    {
        if (lights.Count == 0) { Part(g, image, area); return; }
        if (dark.IsCompletedSuccessfully) Part(g, dark.Result, area); else { Part(g, image, area); using var veil = new SKPaint { Color = Veil }; g.DrawRect(area, veil); }
        foreach (var s in lights) { using var p = s.Bright(); g.Save(); g.ClipRect(area); g.ClipPath(p, SKClipOperation.Intersect, true); Part(g, image, area); g.Restore(); }
    }
    /// The darkness around spotlights covers the blurred places too.
    static void DrawOne(SKCanvas g, Shape s, List<Shape> lights, bool faded = false)
    {
        s.Draw(g, faded); if (s.Tool != Tool.Blur || lights.Count == 0) return;
        g.Save(); g.ClipRect(s.Frame); foreach (var l in lights) { using var p = l.Bright(); g.ClipPath(p, SKClipOperation.Difference, true); }
        using var veil = new SKPaint { Color = Veil }; g.DrawRect(s.Frame, veil); g.Restore();
    }

    public Editor(SKBitmap shot, float scale, SKColor color, int thickness, Figure kind = Figure.Rect, string emoji = null)
    {
        Shot = shot; W = shot.Width; H = shot.Height; k = scale; shot.SetImmutable(); image = SKImage.FromBitmap(shot);
        blurred = new Blurs(shot, scale); dark = Task.Run(Darken);
        this.color = color; this.thickness = Math.Clamp(thickness, 1, 20); this.kind = kind; this.emoji = Emoji.Known(emoji);

        void T(Tool t, string id, string hint) => items.Add(new Btn { Id = "tool", Tool = t, Key = Keymap.Short(id), Hint = hint });
        void A(string id, string hint) => items.Add(new Btn { Id = id, Key = id == "close" ? "Esc" : Keymap.Short(id), Hint = hint });
        void Sep() => items.Add(new Btn { Id = "|" });
        T(Tool.None, "pointer", L.T("Select, move, resize", "Выбрать, двигать, менять размер")); T(Tool.Pencil, "pencil", L.T("Pencil", "Карандаш")); T(Tool.Line, "line", L.T("Line", "Линия")); T(Tool.Arrow, "arrow", L.T("Arrow", "Стрелка"));
        T(Tool.Rect, "rect", Figures.Name(kind)); T(Tool.Marker, "marker", L.T("Marker", "Маркер")); T(Tool.Text, "text", L.T("Text", "Текст")); T(Tool.Step, "step", L.T("Step number", "Номер шага")); T(Tool.Emoji, "emoji", L.T("Emoji", "Эмодзи"));
        T(Tool.Blur, "blur", L.T("Blur", "Размытие")); T(Tool.Spotlight, "spotlight", L.T("Spotlight", "Прожектор")); T(Tool.Eraser, "eraser", L.T("Eraser", "Ластик"));
        Sep();
        A("undo", L.T("Undo", "Отменить")); A("redo", L.T("Redo", "Вернуть"));
        Sep();
        T(Tool.Picker, "picker", L.T("Color picker", "Пипетка: код цвета")); A("ocr", L.T("Copy text or QR code", "Прочитать текст или QR-код")); A("pin", L.T("Pin to screen", "Закрепить на экране"));
        Sep();
        A("close", L.T("Close", "Закрыть")); A("save", L.T("Save to file", "Сохранить в файл")); A("copy", L.T("Copy and close", "Скопировать и закрыть"));
        foreach (var f in Figures.All) kinds.Add(new Btn { Id = "kind", Kind = f, Key = Keymap.Short("rect"), Hint = Figures.Name(f) });
        foreach (var s in Emoji.All) emojis.Add(new Btn { Id = "emoji", Glyph = s });
        foreach (var f in new[] { Figure.Round, Figure.Ellipse }) beams.Add(new Btn { Id = "beam", Kind = f, Key = Keymap.Short("spotlight"), Hint = Figures.Name(f) });
        copyWidth = S(36) + (int)Math.Ceiling(Ui.Measure(L.T("Copy", "Копировать"), S(14.5f), true)) + S(14);
        statusOff.Tick += (_, _) => { statusOff.Stop(); status = null; Changed(); };
        blink.Tick += (_, _) => { if (Typing) { caretOn = !caretOn; Changed(); } };
    }
    public void Stop() { blink.Stop(); statusOff.Stop(); }
    bool gone;
    /// Gives the memory of the pictures back: for a big monitor it is hundreds of megabytes. What is still on its way to the screen keeps its own hold on them.
    public void Free()
    {
        Stop(); gone = true; var work = Work;
        Task.WhenAll(work).ContinueWith(_ => { foreach (var t in work) if (t.IsCompletedSuccessfully) t.Result.Dispose(); image.Dispose(); Shot.Dispose(); });
    }
    Task<SKImage>[] Work => blurred.Made.Append(dark).ToArray();
    /// For the test, which disposes the screenshot itself: nothing may still be reading it in the background.
    internal void Finish()
    {
        Stop(); Task.WaitAll(Work);
    }

    public bool Typing => current?.Tool == Tool.Text;
    public bool HasSel => sel.Width > 2 && sel.Height > 2;
    bool Ready => HasSel && mode == Mode.Idle && !Busy;
    readonly int copyWidth;
    bool ShowKinds => (pick?.Tool ?? tool) == Tool.Rect; bool ShowEmoji => (pick?.Tool ?? tool) == Tool.Emoji; bool ShowBeams => (pick?.Tool ?? tool) == Tool.Spotlight;
    List<Btn> Choice => ShowKinds ? kinds : ShowEmoji ? emojis : ShowBeams ? beams : none; static readonly List<Btn> none = new();
    bool ShowOpts => tool is not (Tool.None or Tool.Eraser or Tool.Blur or Tool.Picker) || pick != null && pick.Tool != Tool.Blur;
    int EraserR => S(10);
    static bool In(SKRectI r, SKPointI p) => r.Contains(p);
    static readonly SKColor Veil = new(8, 10, 16, 125);
    SKImage Darken()
    {
        using var b = Capture.New(W, H);
        using (var g = new SKCanvas(b)) { g.DrawImage(image, 0, 0); using var p = new SKPaint { Color = Veil }; g.DrawRect(0, 0, W, H, p); }
        b.SetImmutable(); return SKImage.FromBitmap(b);
    }

    // ---------- layout ----------
    void DoLayout()
    {
        int b = S(40), pad = S(6), sep = S(13), gap = S(10), m = S(6), most = W - 2 * m - 2 * pad;
        int Wd(Btn x) => x.Id == "|" ? sep : x.Id == "copy" ? copyWidth : b;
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
        int y = below ? sel.Bottom + gap : above ? sel.Top - gap - h : Math.Min(sel.Bottom, H) - gap - h, x = sel.Left + sel.Width / 2 - w / 2;
        bar = SKRectI.Create(Math.Clamp(x + barShift.X, m, Math.Max(m, W - w - m)), Math.Clamp(y + barShift.Y, m, Math.Max(m, H - h - m)), w, h);
        int oy = below ? bar.Bottom + S(8) : bar.Top - S(8) - oh;
        if (oy + oh > H - m) oy = bar.Top - S(8) - oh;
        if (oy < m) oy = bar.Bottom + S(8);
        oy = Math.Clamp(oy, m, Math.Max(m, H - oh - m));
        opts = SKRectI.Create(Math.Clamp(bar.Left + (w - ow) / 2, m, Math.Max(m, W - ow - m)), oy, ow, oh);

        seps.Clear(); lines.Clear(); swatches.Clear(); int px, py = bar.Top + pad;
        foreach (var row in rows)
        {
            px = bar.Left + (w - row.Sum(Wd)) / 2;
            foreach (var i in row) { if (i.Id == "|") seps.Add((px + sep / 2, py)); else i.R = SKRectI.Create(px, py, Wd(i), b); px += Wd(i); }
            py += b;
        }
        foreach (var i in kinds.Concat(emojis).Concat(beams)) i.R = SKRectI.Empty;
        px = opts.Left + (under ? (ow - cols * kw) / 2 : pad); py = opts.Top + (under ? S(5) : (oh - high) / 2);
        for (int i = 0; i < choice.Count; i++) choice[i].R = SKRectI.Create(px + i % cols * kw, py + i / cols * kw, kw, kw);
        if (tail == 0) { slider = SKRectI.Empty; return; }
        px = under ? opts.Left + (ow - tail) / 2 : opts.Left + pad + (cols > 0 ? cols * kw + sep : 0); int ty = under ? opts.Bottom - S(42) : opts.Top, th = opts.Bottom - ty;
        void Line(int x) => lines.Add((x - S(6), ty + S(11), opts.Bottom - S(11)));
        if (cols > 0 && !under) Line(px);
        if (!ShowEmoji) { foreach (var c in Palette) { swatches.Add((SKRectI.Create(px, ty + (th - sw) / 2, sw, sw), c)); px += sw; } px += sep; Line(px); }
        slider = SKRectI.Create(px, ty, S(120), th);
    }

    IEnumerable<SKPointI> Grips() => Grips(sel);
    static IEnumerable<SKPointI> Grips(SKRectI r)
    {
        int cx = r.MidX, cy = r.MidY;
        yield return new(r.Left, r.Top); yield return new(cx, r.Top); yield return new(r.Right, r.Top); yield return new(r.Right, cy);
        yield return new(r.Right, r.Bottom); yield return new(cx, r.Bottom); yield return new(r.Left, r.Bottom); yield return new(r.Left, cy);
    }

    // ---------- a drawn object: choose, move, resize ----------
    Shape pick, over, from, edited; // the chosen one, the one under the mouse, the chosen one before the change, the copy that is being changed
    bool pulled;
    static SKRectI FrameOf(Shape s) => SKRectI.Inflate(s.Frame, s.Rim, s.Rim);
    /// The points an object can be pulled by.
    List<(int Id, SKPointI At)> Handles(Shape s)
    {
        if (s.IsLine) return new() { (0, s.P[0]), (1, s.P[1]) };
        var r = FrameOf(s); bool corners = s.Tool == Tool.Text || s.IsSpot;
        return Grips(r).Select((p, i) => (i, p)).Where(h => h.i % 2 == 0 || !corners && (h.i % 4 == 1 ? r.Width : r.Height) >= S(44)).ToList();
    }
    int HandleAt(SKPointI p)
    {
        if (pick == null || tool != Tool.None) return -1;
        int r = S(8); foreach (var (id, q) in Handles(pick)) if (Math.Abs(q.X - p.X) <= r && Math.Abs(q.Y - p.Y) <= r) return id;
        return -1;
    }
    /// A rectangle is chosen by its line; once chosen, it can be carried by any place inside.
    Shape ShapeAt(SKPointI p) => shapes.FindLast(s => s.Hit(p, S(5))) ?? (pick is { IsLine: false } && In(FrameOf(pick), p) ? pick : null) ?? shapes.FindLast(s => s.Tool == Tool.Spotlight && In(s.Frame, p));
    void Pick(Shape s)
    {
        if (pick == s) return; if (pick == null) own = Now;
        pick = s; edited = null; (color, thickness, kind, emoji) = own;
        if (s is { Plain: false }) { color = s.Color; thickness = Math.Clamp((int)Math.Round(s.Width), 1, 20); }
        if (s is { Tool: Tool.Rect }) kind = s.Kind; if (s is { Tool: Tool.Emoji }) emoji = s.Text;
        items.First(i => i.Tool == Tool.Rect).Hint = Figures.Name(kind);
    }
    void SetEmoji(string s) { emoji = own.Emoji = s; if (pick is { Tool: Tool.Emoji } && pick.Text != s) Edit().Text = s; Changed(); }
    void SetKind(Figure f)
    {
        kind = own.Kind = f; if (pick is { Tool: Tool.Rect } && pick.Kind != f) Edit().Kind = f;
        items.First(i => i.Tool == Tool.Rect).Hint = Figures.Name(f); Changed();
    }
    /// The chosen object as a copy that may be changed, the undo history keeps the old one. A series of changes is one undo step.
    Shape Edit()
    {
        if (edited != pick) { int i = shapes.IndexOf(pick); Remember(); shapes = new(shapes); shapes[i] = pick = edited = pick.Clone(); }
        return pick;
    }
    /// The picture of a text is made again after a change of its color or size.
    void Edited() { if (pick.Tool == Tool.Text) pick.MakeText(pick.Text); }
    void Change(int dx, int dy, bool even)
    {
        if (!pulled) { if (Math.Abs(dx) + Math.Abs(dy) < S(3)) return; Edit(); pulled = true; }
        if (mode == Mode.Carrying) pick.Carry(from, dx, dy); else pick.Pull(from, grip, dx, dy, even);
    }
    /// The frame of an object under the mouse, or the frame of the chosen one with the points to pull.
    void Outline(SKCanvas g, Shape s, bool chosen)
    {
        if (!s.IsLine)
        {
            var r = SKRect.Create(FrameOf(s).Left + .5f, FrameOf(s).Top + .5f, FrameOf(s).Width, FrameOf(s).Height);
            using var p = new SKPaint { Color = SKColors.Black.WithAlpha(110), IsStroke = true, StrokeWidth = S(1) }; g.DrawRect(r, p);
            p.Color = Accent; p.PathEffect = SKPathEffect.CreateDash(new float[] { S(5), S(3) }, 0); g.DrawRect(r, p);
        }
        if (!chosen && !s.IsLine) return;
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true }; using var ring = new SKPaint { Color = Accent, IsAntialias = true, IsStroke = true, StrokeWidth = S(2) };
        foreach (var (_, p) in Handles(s)) { g.DrawCircle(p, S(chosen ? 5 : 3), white); g.DrawCircle(p, S(chosen ? 5 : 3), ring); }
    }
    int GripAt(SKPointI p)
    {
        if (!HasSel) return -1;
        int r = tool == Tool.None ? S(9) : S(6), i = 0;
        foreach (var q in Grips()) { if (Math.Abs(q.X - p.X) <= r && Math.Abs(q.Y - p.Y) <= r) return i; i++; }
        return -1;
    }
    bool OnPanel(SKPointI p) => HasSel && (In(bar, p) || (ShowOpts && In(opts, p)));
    Btn BtnAt(SKPointI p) => HasSel && mode == Mode.Idle ? items.Concat(Choice).FirstOrDefault(b => b.Id != "|" && In(b.R, p)) : null;
    bool Enabled(Btn b) => b.Id switch { "undo" => undo.Count > 0 || Typing, "redo" => redo.Count > 0, _ => true };

    // ---------- mouse ----------
    public void Down(SKPointI p, bool right)
    {
        mouse = down = p;
        if (mode != Mode.Idle || Busy) return;
        edited = null; Aim();
        if (right)
        {
            if (Typing) CommitText();
            else if (tool != Tool.None) SetTool(Tool.None);
            else if (pick != null) Pick(null);
            else if (!HasSel) { Closing(); return; }
            else if (shapes.Count == 0) { sel = SKRectI.Empty; barShift = default; }
            Aim(); UpdateCursor(); Changed(); return;
        }
        if (OnPanel(p))
        {
            if (BtnAt(p) is Btn b) { Press(b); return; }
            if (ShowOpts && In(slider, p)) { mode = Mode.Slider; Slide(p.X); }
            else if (ShowOpts && In(opts, p))
            {
                foreach (var (r, c) in swatches) if (In(r, p)) { color = own.Color = c; if (current != null) current.Color = c; else if (pick != null) { Edit().Color = c; Edited(); } }
            }
            else { mode = Mode.Bar; startShift = barShift; }
            Changed(); return;
        }
        if (tool == Tool.Picker) { PickColor(p); return; }

        int g = HandleAt(p);
        if (g >= 0) { mode = Mode.Pulling; grip = g; from = pick; pulled = false; Changed(); return; }
        g = GripAt(p);
        if (g >= 0) { CommitText(); mode = Mode.Resizing; grip = g; startSel = sel; }
        else if (HasSel && In(sel, p))
        {
            bool wasTyping = Typing;
            CommitText();
            if (tool == Tool.None) { Pick(ShapeAt(p)); from = pick; over = null; pulled = false; mode = pick != null ? Mode.Carrying : Mode.Moving; startSel = sel; }
            else if (tool == Tool.Eraser) { mode = Mode.Erasing; erased = false; Erase(p, p); }
            else if (tool == Tool.Text)
            {
                if (!wasTyping) // a click outside the typed text only finishes typing
                {
                    current = new Shape { Tool = tool, Color = color, Width = thickness, K = k, P = { new SKPointI(p.X, p.Y - S((12 + thickness * 3) * 2 / 3)) } };
                    caretOn = true; blink.Start();
                }
            }
            else
            {
                current = new Shape { Tool = tool, Color = color, Width = thickness, K = k, Kind = tool == Tool.Spotlight ? beam : kind, P = { p } };
                if (tool == Tool.Step) current.Number = shapes.Where(s => s.Tool == Tool.Step).Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;
                else if (tool is not (Tool.Pencil or Tool.Marker or Tool.Emoji)) current.P.Add(p);
                if (tool == Tool.Blur) current.Blurred = blurred; if (tool == Tool.Emoji) current.Text = emoji;
                mode = Mode.Drawing;
            }
        }
        else if (Typing) CommitText();
        else if (pick != null) Pick(null);
        else if (shapes.Count == 0) { mode = Mode.Selecting; sel = SKRectI.Create(p.X, p.Y, 0, 0); barShift = default; SetTool(Tool.None); }
        Changed();
    }

    public void Move(SKPointI q, bool shift)
    {
        var p = new SKPointI(Math.Clamp(q.X, 0, W), Math.Clamp(q.Y, 0, H));
        int dx = p.X - down.X, dy = p.Y - down.Y;
        var prev = mouse; mouse = p;
        switch (mode)
        {
            case Mode.Selecting: sel = Any(hot) && Math.Abs(dx) < S(5) && Math.Abs(dy) < S(5) ? SKRectI.Create(down.X, down.Y, 0, 0) : Shape.Norm(down, p); break; // a click may shake a little
            case Mode.Moving:
                sel = SKRectI.Create(Math.Clamp(startSel.Left + dx, 0, W - sel.Width), Math.Clamp(startSel.Top + dy, 0, H - sel.Height), sel.Width, sel.Height);
                break;
            case Mode.Resizing:
                int l = startSel.Left, t = startSel.Top, r = startSel.Right, b = startSel.Bottom;
                if (grip is 0 or 6 or 7) l += dx; if (grip is 2 or 3 or 4) r += dx;
                if (grip is 0 or 1 or 2) t += dy; if (grip is 4 or 5 or 6) b += dy;
                sel = SKRectI.Intersect(Shape.Norm(new(l, t), new(r, b)), new SKRectI(0, 0, W, H));
                break;
            case Mode.Drawing:
                if (current.Tool is Tool.Pencil or Tool.Marker) { if (current.P[^1] != p) current.P.Add(p); }
                else if (current.IsSpot) current.P[0] = p;
                else if (current.Tool == Tool.Blur) current.P[1] = p;
                else current.P[1] = shift ? Snap(current.P[0], p, current.Tool) : p;
                break;
            case Mode.Carrying: case Mode.Pulling: Change(dx, dy, shift); break;
            case Mode.Erasing: Erase(prev, p); break;
            case Mode.Slider: Slide(p.X); break;
            case Mode.Bar: barShift = new(startShift.X + dx, startShift.Y + dy); DoLayout(); break;
            default:
                var aimed = hot; Aim(); var h = BtnAt(p);
                var tg = tool == Tool.Eraser && HasSel && In(sel, p) && !OnPanel(p) ? shapes.FindLast(s => s.Hit(p, EraserR)) : null;
                var under = tool == Tool.None && HasSel && In(sel, p) && !OnPanel(p) && HandleAt(p) < 0 && GripAt(p) < 0 ? ShapeAt(p) : null;
                bool redraw = h != hover || tg != target || under != over || (tool == Tool.Eraser && HasSel) || tool == Tool.Picker || aimed != hot;
                hover = h; target = tg; over = under;
                UpdateCursor();
                if (redraw) Changed();
                return;
        }
        Changed();
    }

    internal static SKPointI Snap(SKPointI a, SKPointI b, Tool t)
    {
        int dx = b.X - a.X, dy = b.Y - a.Y;
        if (t is Tool.Rect or Tool.Spotlight) { int m = Math.Max(Math.Abs(dx), Math.Abs(dy)); return new(a.X + (dx < 0 ? -m : m), a.Y + (dy < 0 ? -m : m)); }
        double len = Math.Sqrt((double)dx * dx + (double)dy * dy), ang = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
        return new(a.X + (int)Math.Round(len * Math.Cos(ang)), a.Y + (int)Math.Round(len * Math.Sin(ang)));
    }

    public void Up(SKPointI p)
    {
        if (mode == Mode.Idle) return;
        if (mode == Mode.Drawing)
        {
            var box = Shape.Norm(current.P[0], current.P[^1]);
            if (!current.Plain || box.Width > 2 && box.Height > 2) { Remember(); shapes.Add(current); }
            current = null;
        }
        if (mode == Mode.Bar) // remember only what fitted on the screen
        {
            var shown = bar.Location; var want = barShift; barShift = default; DoLayout();
            var home = bar.Location; barShift = new(shown.X - home.X, shown.Y - home.Y); DoLayout();
            if (bar.Location != shown) { barShift = want; DoLayout(); }
        }
        if (mode is Mode.Carrying or Mode.Pulling && !pick.Plain) thickness = Math.Clamp((int)Math.Round(pick.Width), 1, 20);
        if (!HasSel) sel = mode == Mode.Selecting ? hot : SKRectI.Empty; // a click takes the whole window
        mode = Mode.Idle; target = null; edited = null; Aim();
        DoLayout(); hover = BtnAt(p); UpdateCursor(); Changed();
    }

    public void Wheel(double d) { if (d != 0) SetThickness(thickness + Math.Sign(d)); }
    void Slide(int x) => SetThickness(1 + (int)Math.Round((x - slider.Left - S(6)) * 19.0 / (slider.Width - S(12))));
    void SetThickness(int v)
    {
        if (mode is Mode.Carrying or Mode.Pulling) return;
        bool same = thickness == Math.Clamp(v, 1, 20); thickness = own.Thickness = Math.Clamp(v, 1, 20);
        if (current != null) current.Width = thickness; else if (pick is { Plain: false } && !same) { Edit().Width = thickness; Edited(); }
        Changed();
    }

    void Erase(SKPointI a, SKPointI b)
    {
        int steps = 1 + (int)(SKPoint.Distance(a, b) / EraserR);
        for (int i = 0; i <= steps; i++)
        {
            var p = new SKPointI(a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps);
            if (!shapes.Any(s => s.Hit(p, EraserR))) continue;
            if (!erased) { Remember(); erased = true; } // one eraser stroke is one undo step
            shapes = shapes.Where(s => !s.Hit(p, EraserR)).ToList();
        }
        target = null;
    }

    void UpdateCursor()
    {
        var c = StandardCursorType.Cross;
        if (HasSel && (tool != Tool.Picker || OnPanel(mouse)))
        {
            int h = HandleAt(mouse), g = h >= 0 ? h : GripAt(mouse);
            if (OnPanel(mouse)) c = BtnAt(mouse) != null || (ShowOpts && In(opts, mouse)) ? StandardCursorType.Hand : StandardCursorType.SizeAll;
            else if (h >= 0 && pick.IsLine) c = StandardCursorType.Cross;
            else if (over != null && over != pick) c = StandardCursorType.Hand;
            else if (g >= 0) c = g switch { 0 => StandardCursorType.TopLeftCorner, 4 => StandardCursorType.BottomRightCorner, 2 => StandardCursorType.TopRightCorner, 6 => StandardCursorType.BottomLeftCorner, 1 or 5 => StandardCursorType.SizeNorthSouth, _ => StandardCursorType.SizeWestEast };
            else if (In(sel, mouse)) c = tool switch { Tool.None => StandardCursorType.SizeAll, Tool.Text => StandardCursorType.Ibeam, _ => StandardCursorType.Cross };
        }
        Cursor = c;
    }

    void SetTool(Tool t)
    {
        CommitText(); tool = t; target = null; over = null; Pick(null); Aim(); if (t == Tool.Blur) blurred.Make(0); UpdateCursor(); Changed(); // the blurred picture is usually ready before the first click
        if (t == Tool.Emoji && !ColorText.Works) Say(L.T("Emoji need a color font, for example the package {0}", "Для эмодзи нужен цветной шрифт, например пакет {0}", "fonts-noto-color-emoji"));
    }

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
            case "close": Closing(); break;
            default: if (Ready) ActionWanted(b.Id); break;
        }
    }

    // ---------- keyboard ----------
    /// For the test: a key with Ctrl, on a Mac with Cmd.
    internal bool KeyDown(Key key, bool ctrl, bool shift) => KeyDown(key, (ctrl ? Keymap.Mac ? KeyModifiers.Meta : KeyModifiers.Control : 0) | (shift ? KeyModifiers.Shift : 0), DeskKeys.Name(key, PhysicalKey.None));
    /// "name" is the key as it is called in the key map. Returns false if the key should be handled as typed text.
    public bool KeyDown(Key key, KeyModifiers mods, string name)
    {
        if (Busy && key != Key.Escape) return true;
        bool ctrl = (mods & (KeyModifiers.Control | KeyModifiers.Meta)) != 0, shift = mods.HasFlag(KeyModifiers.Shift); string command = Keymap.Find(DeskKeys.Combo(mods, name));
        if (ctrl)
        {
            if (command != null) Do(command); else if (name == "V" && Typing) PasteWanted();
            return true;
        }
        if (key == Key.Escape) { if (Typing) { current = null; blink.Stop(); Changed(); } else if (pick != null && mode == Mode.Idle) { Pick(null); Changed(); } else Closing(); return true; }
        if (Typing)
        {
            if (key == Key.Enter) { AddText("\n"); return true; }
            if (key == Key.Back)
            {
                current.Text = Emoji.Cut(current.Text); Changed(); return true;
            }
            if (key is < Key.F1 or > Key.F24) return false; // Alt writes letters too, on a Mac and in many languages
        }
        if (key == Key.Enter) { if (Ready) ActionWanted("copy"); }
        else if (command != null) Do(command);
        else if (pick != null && mode == Mode.Idle && key is Key.Delete or Key.Back) { if (pick != null) { Remember(); shapes = shapes.Where(s => s != pick).ToList(); Pick(null); over = null; Changed(); } }
        else if (pick != null && mode == Mode.Idle && key is >= Key.Left and <= Key.Down)
        {
            int step = S(shift ? 10 : 1); Edit().Carry(pick.Clone(), key == Key.Left ? -step : key == Key.Right ? step : 0, key == Key.Up ? -step : key == Key.Down ? step : 0); over = null; Changed();
        }
        return true;
    }
    void Do(string id)
    {
        bool idle = mode == Mode.Idle;
        switch (id)
        {
            case "undo": Undo(); break;
            case "redo": Redo(); break;
            case "all": if (shapes.Count == 0 && current == null && idle) { sel = new SKRectI(0, 0, W, H); barShift = default; Aim(); DoLayout(); Changed(); } break;
            case "last": Repeat(); break;
            case "history": if (!HasSel && idle) HistoryWanted(); break;
            case "picker": if (idle) SetTool(tool == Tool.Picker ? Tool.None : Tool.Picker); break;
            case "copy" or "save" or "ocr" or "pin": if (Ready) ActionWanted(id); break;
            default:
                if (!HasSel || !idle) break; // the same key again: the next figure, the other form of the spotlight, no emoji
                var t = id switch { "pencil" => Tool.Pencil, "line" => Tool.Line, "arrow" => Tool.Arrow, "rect" => Tool.Rect, "marker" => Tool.Marker, "text" => Tool.Text, "step" => Tool.Step, "emoji" => Tool.Emoji, "blur" => Tool.Blur, "spotlight" => Tool.Spotlight, "eraser" => Tool.Eraser, _ => Tool.None };
                if (tool != t || t is not (Tool.Rect or Tool.Spotlight or Tool.Emoji)) SetTool(t); else if (t == Tool.Rect) SetKind(Figures.Next(kind)); else if (t == Tool.Spotlight) SetBeam(beam == Figure.Round ? Figure.Ellipse : Figure.Round); else SetTool(Tool.None);
                break;
        }
    }
    public void AddText(string s)
    {
        if (!Typing || string.IsNullOrEmpty(s)) return;
        current.Text += new string(s.Replace("\r\n", "\n").Where(c => c >= ' ' && c != 127 || c == '\n').ToArray()); caretOn = true; Changed();
    }

    // ---------- undo history ----------
    void Remember() { undo.Push(new(shapes)); redo.Clear(); edited = null; }
    void CommitText()
    {
        if (!Typing) return;
        if (current.Text.Trim() != "") { current.MakeText(current.Text); Remember(); shapes.Add(current); }
        current = null; blink.Stop(); Changed();
    }
    void Undo()
    {
        if (Typing) { current = null; blink.Stop(); }
        else if (mode == Mode.Idle && undo.Count > 0) { redo.Push(shapes); shapes = undo.Pop(); }
        target = null; over = null; Pick(null); Changed();
    }
    void Redo()
    {
        if (Typing || mode != Mode.Idle || redo.Count == 0) return;
        undo.Push(shapes); shapes = redo.Pop(); target = null; over = null; Pick(null); Changed();
    }

    // ---------- for the tests and the pictures in the README ----------
    public int ShapeCount => shapes.Count;
    public SKRectI Aimed => glow; public Figure LightKind => Beam;
    public SKPointI BeamAt(Figure f) { DoLayout(); var r = beams.First(b => b.Kind == f).R; return new(r.MidX, r.MidY); }
    public Shape Picked => pick;
    public Shape At(int i) => shapes[i];
    public SKPointI HandleOf(int id) => Handles(pick).First(h => h.Id == id).At;
    public SKPointI Center(string id, Tool t = Tool.None) { DoLayout(); var r = items.First(i => i.Id == id && (id != "tool" || i.Tool == t)).R; return new(r.MidX, r.MidY); }
    public SKPointI Center(Figure f) { DoLayout(); var r = kinds[(int)f].R; return new(r.MidX, r.MidY); }
    public SKPointI CenterOf(string emoji) { DoLayout(); var r = emojis.First(b => b.Glyph == emoji).R; return new(r.MidX, r.MidY); }
    /// What sticks out of the screen or lies on something else, "" if the panels are fine.
    public string Misplaced()
    {
        DoLayout(); var bad = new List<string>(); var all = new SKRectI(0, 0, W, H); var places = items.Where(i => i.Id != "|").Concat(Choice).Select(i => (Name: i.Id + i.Tool + i.Kind + i.Glyph, i.R)).ToList();
        if (ShowOpts) { places.AddRange(swatches.Select((x, i) => ("color " + i, x.R))); if (Any(slider)) places.Add(("slider", SKRectI.Create(slider.Left, slider.Top, slider.Width + S(50), slider.Height))); if (bar.IntersectsWith(opts)) bad.Add("the panels lie on each other"); }
        for (int i = 0; i < places.Count; i++)
        {
            var (name, r) = places[i]; if (!all.Contains(r) || !bar.Contains(r) && !(ShowOpts && opts.Contains(r)) || r.Width <= 0) bad.Add(name + " " + r);
            for (int j = 0; j < i; j++) if (places[j].R.IntersectsWith(r)) bad.Add(name + " on " + places[j].Name);
        }
        return string.Join(", ", bad);
    }
    /// Hints that are wider than a small monitor.
    public IEnumerable<string> TooLong() => items.Concat(kinds).Concat(beams).Where(b => b.Hint != null && Ui.Measure(b.Hint + b.Key, S(14)) > S(480)).Select(b => b.Hint);
    public SKPointI Swatch(int i) { DoLayout(); return new(swatches[i].R.MidX, swatches[i].R.MidY); }

    // ---------- result ----------
    public SKBitmap Render()
    {
        CommitText();
        var bmp = new SKBitmap(new SKImageInfo(sel.Width, sel.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var g = new SKCanvas(bmp);
        var lights = Lights; if (lights.Count > 0) dark.Wait();
        g.Translate(-sel.Left, -sel.Top); Ground(g, sel, lights);
        foreach (var s in shapes) DrawOne(g, s, lights);
        g.Flush(); return bmp;
    }

    public void Say(string text, bool stay = false) { status = text; statusOff.Stop(); if (!stay && text != null) statusOff.Start(); Changed(); }

    static string Hex(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
    void PickColor(SKPointI p)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= W || p.Y >= H) return;
        color = own.Color = Shot.GetPixel(p.X, p.Y).WithAlpha(255);
        ColorPicked(Hex(color));
    }

    // ---------- drawing ----------
    static void Fill(SKCanvas g, SKRect r, float rad, SKColor c) { using var p = new SKPaint { Color = c, IsAntialias = true }; g.DrawRoundRect(r, rad, rad, p); }
    void Card(SKCanvas g, SKRect r, float rad)
    {
        if (!Light) using (var sh = new SKPaint { Color = SKColors.Black.WithAlpha(90), IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, S(6)) })
            g.DrawRoundRect(SKRect.Create(r.Left, r.Top + S(3), r.Width, r.Height), rad, rad, sh);
        Fill(g, r, rad, Panel);
        using var pen = new SKPaint { Color = Look.Soft(60), IsStroke = true, StrokeWidth = 1, IsAntialias = true };
        g.DrawRoundRect(SKRect.Inflate(r, -.5f, -.5f), rad, rad, pen);
    }

    /// A pill with text; keys are drawn in a box. "at" is the top left corner, or the horizontal center.
    void Pill(SKCanvas g, SKPointI at, bool center, bool up, params (string Text, bool Key)[] parts) => Pill(g, at, center, up, 14, parts);
    /// Sizes above 14 are for the big hint: more air, a frame and a shadow, so that it is seen on any picture.
    void Pill(SKCanvas g, SKPointI at, bool center, bool up, int size, params (string Text, bool Key)[] parts)
    {
        var given = parts; if (L.RightToLeft) parts = parts.Reverse().ToArray();
        bool big = size > 14; int Z(float v) => S(v * size / 13);
        var ws = parts.Select(p => (int)Math.Ceiling(Ui.Measure(p.Text, S(size), big && p.Key)) + Z(p.Key ? 12 : 8)).ToArray();
        int Gap(int i) => i == 0 ? 0 : big && parts[i].Key ? Z(12) : Z(4);
        int h = Z(big ? 34 : 28), pad = Z(big ? 10 : 6), w = ws.Sum() + parts.Select((_, i) => Gap(i)).Sum() + 2 * pad;
        if (big && w > W - S(24)) { if (size == 15 && given.Length > 3) Pill(g, at, center, up, size, given.Where((_, i) => i is not (3 or 4)).ToArray()); else Pill(g, at, center, up, size - 1, given); return; } // a very narrow screen: fewer hints
        int x = Math.Clamp(center ? at.X - w / 2 : at.X, 0, Math.Max(0, W - w - S(4))), y = up ? at.Y - h : at.Y, px = x + pad;
        if (big) Card(g, SKRect.Create(x, y, w, h), S(10)); else Fill(g, SKRect.Create(x, y, w, h), S(8), Panel);
        for (int i = 0; i < parts.Length; i++)
        {
            px += Gap(i); int e = Z(big ? 6 : 5);
            if (parts[i].Key) Fill(g, SKRect.Create(px, y + e, ws[i], h - 2 * e), S(5), Look.Soft((byte)(big ? 70 : 45)));
            Ui.Text(g, parts[i].Text, SKRect.Create(px, y, ws[i], h), S(size), Look.Strong, big && parts[i].Key);
            px += ws[i];
        }
    }

    public void Paint(SKCanvas g)
    {
        if (gone) return;
        bool any = Any(sel), ready = dark.IsCompletedSuccessfully; var lit = Lit; var lights = Lights;
        // Every point is painted once: the dark picture around the frame, the bright one inside.
        g.Save();
        if (Any(lit)) g.ClipRect(lit, SKClipOperation.Difference);
        g.DrawImage(ready ? dark.Result : image, 0, 0);
        if (!ready) using (var dim = new SKPaint { Color = Veil }) g.DrawRect(0, 0, W, H, dim);
        g.Restore();
        if (Any(lit)) Ground(g, lit, lights);

        if (!any)
        {
            if (Any(glow))
            {
                using (var a = new SKPaint { Color = Accent, IsStroke = true, StrokeWidth = S(3) }) g.DrawRect(SKRect.Inflate(glow, -S(3) / 2f, -S(3) / 2f), a);
                bool low = glow.Top - S(36) < S(2); Pill(g, new(low ? glow.Left + S(10) : glow.Left, low ? glow.Top + S(10) : glow.Top - S(36)), false, false, ($"{hot.Width} × {hot.Height}", false));
            }
            if (mode == Mode.Idle)
            {
                var keys = new List<(string, bool)> { (Windows.Count > 0 ? L.T("Drag to select an area or click a window", "Выделите область или щёлкните окно") : L.T("Drag to select an area", "Выделите область мышкой"), false) };
                void Tip(string key, string what) { if (key != "") { keys.Add((key, true)); keys.Add((what, false)); } }
                Tip(Keymap.Short("all"), L.T("whole monitor", "весь монитор")); Tip(Keymap.Short("picker"), L.T("color picker", "пипетка")); Tip(Keymap.Short("history"), L.T("history", "история"));
                if (Any(Last)) Tip(Keymap.Short("last"), L.T("last area", "прошлая область")); Tip("Esc", L.T("cancel", "отмена"));
                Pill(g, new(W / 2, S(44)), true, false, 17, keys.ToArray());
            }
            if (mode == Mode.Idle && status != null) Pill(g, new(W / 2, S(106)), true, false, (status, false));
            if (tool == Tool.Picker) Loupe(g);
            return;
        }

        g.Save(); g.ClipRect(sel);
        foreach (var s in shapes) DrawOne(g, s, lights, s == target);
        if (Typing) DrawTyping(g);
        else if (current is { Tool: Tool.Spotlight }) { using var edge = new SKPaint { Color = Accent, IsStroke = true, IsAntialias = true, StrokeWidth = S(1) }; using var place = current.Bright(); g.DrawPath(place, edge); }
        else if (current != null) DrawOne(g, current, lights);
        if (tool == Tool.Eraser && In(sel, mouse) && !OnPanel(mouse))
        {
            using var fill = new SKPaint { Color = SKColors.White.WithAlpha(70), IsAntialias = true }; g.DrawCircle(mouse, EraserR, fill);
            using var outer = new SKPaint { Color = SKColors.Black.WithAlpha(160), IsAntialias = true, IsStroke = true, StrokeWidth = 3 * k }; g.DrawCircle(mouse, EraserR, outer);
            using var inner = new SKPaint { Color = SKColors.White, IsAntialias = true, IsStroke = true, StrokeWidth = 1.5f * k }; g.DrawCircle(mouse, EraserR, inner);
        }
        g.Restore();

        using (var a = new SKPaint { Color = Accent, IsStroke = true, StrokeWidth = S(2) }) g.DrawRect(SKRect.Inflate(sel, S(1), S(1)), a);
        if (mode != Mode.Selecting)
        {
            using var white = new SKPaint { Color = SKColors.White, IsAntialias = !Light }; using var ring = new SKPaint { Color = Accent, IsAntialias = !Light, IsStroke = true, StrokeWidth = S(2) };
            foreach (var p in Grips()) { g.DrawCircle(p, S(5), white); g.DrawCircle(p, S(5), ring); }
        }
        if (over != null && over != pick) Outline(g, over, false);
        if (pick != null) Outline(g, pick, true);
        bool panels = mode is not (Mode.Selecting or Mode.Moving or Mode.Resizing);
        if (panels) DoLayout();
        var chip = SKRectI.Create(sel.Left, sel.Top - S(36), S(110), S(28));
        bool inside = chip.Top < S(2) || (panels && (chip.IntersectsWith(bar) || (ShowOpts && chip.IntersectsWith(opts))));
        Pill(g, new(inside ? sel.Left + S(10) : sel.Left, inside ? sel.Top + S(10) : chip.Top), false, false, ($"{sel.Width} × {sel.Height}", false));
        if (panels) DrawPanels(g);
        if (tool == Tool.Picker && !OnPanel(mouse)) Loupe(g);
    }

    /// The picker's magnifier: 11×11 pixels around the cursor and the color code.
    void Loupe(SKCanvas g)
    {
        if (mouse.X < 0 || mouse.Y < 0 || mouse.X >= W || mouse.Y >= H) return;
        int n = 11, z = S(11), d = n * z, x = mouse.X + S(20), y = mouse.Y + S(20);
        if (x + d > W - S(8)) x = mouse.X - S(20) - d;
        if (y + d + S(40) > H) y = mouse.Y - S(56) - d;
        Card(g, SKRect.Create(x - S(4), y - S(4), d + S(8), d + S(8)), S(8));
        using var b = new SKPaint();
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int px = mouse.X + i - n / 2, py = mouse.Y + j - n / 2;
                b.Color = px < 0 || py < 0 || px >= W || py >= H ? SKColors.Black : Shot.GetPixel(px, py).WithAlpha(255);
                g.DrawRect(x + i * z, y + j * z, z, z, b);
            }
        int o = n / 2 * z;
        using var l = new SKPaint { IsStroke = true, StrokeWidth = S(1), Color = SKColors.Black }; g.DrawRect(x + o, y + o, z, z, l);
        l.Color = SKColors.White; g.DrawRect(x + o - S(1), y + o - S(1), z + S(2), z + S(2), l);
        Pill(g, new(x + d / 2, y + d + S(8)), true, false, (Hex(Shot.GetPixel(mouse.X, mouse.Y)), false));
    }

    void DrawTyping(SKCanvas g)
    {
        bool empty = current.Text == "";
        current.MakeText(empty ? L.T("Type here", "Введите текст") : current.Text);
        var box = current.Box;
        using (var p = new SKPaint { Color = Accent, IsStroke = true, StrokeWidth = S(1), PathEffect = SKPathEffect.CreateDash(new float[] { S(4), S(3) }, 0) })
            g.DrawRect(box.Left - S(5), box.Top - S(3), box.Width + S(12), box.Height + S(6), p);
        current.Draw(g, empty);
        if (!caretOn) return;
        var lines = current.Text.Split('\n');
        float lh = box.Height / lines.Length, y = box.Top + (lines.Length - 1) * lh, x = box.Left + TextPainter.Width(lines[^1], (12 + current.Width * 3) * k);
        using var c = new SKPaint { Color = current.Color, IsStroke = true, StrokeWidth = S(2) }; g.DrawLine(x + S(1), y + S(2), x + S(1), y + lh - S(2), c);
    }

    // Icons on a 20×20 grid.
    static readonly Dictionary<string, SKPath> icons = new Dictionary<string, string>
    {
        ["None"] = "M5 2 L5 16.2 L8.7 13 L11 18 L13.4 17 L11.1 12.1 L16 11.8 Z",
        ["Pencil"] = "M3 17 L4 12.8 L13.6 3.2 A1.6 1.6 0 0 1 15.9 3.2 L16.8 4.1 A1.6 1.6 0 0 1 16.8 6.4 L7.2 16 Z M12 4.8 L15.2 8",
        ["Line"] = "M4 16 L16 4",
        ["Arrow"] = "M4 16 L16 4 M8.5 4 L16 4 L16 11.5",

        ["Marker"] = "M7 11 L13.5 3 L17 6 L10.5 13.8 Z M7 11 L5.5 14.2 L7.2 15.7 L10.5 13.8 M3 18 L11 18",
        ["Eraser"] = "M8 16.5 L3.4 11.9 A1.5 1.5 0 0 1 3.4 9.8 L10 3.2 A1.5 1.5 0 0 1 12.1 3.2 L16.8 7.9 A1.5 1.5 0 0 1 16.8 10 L10.3 16.5 Z M6.6 6.6 L13.4 13.4 M8 16.5 L17 16.5",
        ["Picker"] = "M11.2 5.6 L14.4 8.8 M12.6 7 L14.8 4.8 A1.7 1.7 0 0 0 12.4 2.4 L10.6 4.4 M15.6 9.4 L17.4 7.6 A1.7 1.7 0 0 0 15 5.2 M9.8 4.6 L15.4 10.2 M11.4 6.4 L4.4 13.4 L3.4 16.6 L6.6 15.6 L13.6 8.6",
        ["undo"] = "M7.5 4 L3.5 8 L7.5 12 M3.5 8 L12 8 A4.2 4.2 0 0 1 12 16.4 L8 16.4",
        ["redo"] = "M12.5 4 L16.5 8 L12.5 12 M16.5 8 L8 8 A4.2 4.2 0 0 0 8 16.4 L12 16.4",
        ["ocr"] = "M3 6.5 L3 3 L6.5 3 M13.5 3 L17 3 L17 6.5 M17 13.5 L17 17 L13.5 17 M6.5 17 L3 17 L3 13.5 M7 14 L10 6.2 L13 14 M8 11.4 L12 11.4",
        ["pin"] = "M12 3 L17 8 L13.6 9.4 L11 14 L6 9 L10.6 6.4 Z M8.5 11.5 L3.5 16.5",
        ["close"] = "M5 5 L15 15 M15 5 L5 15",
        ["save"] = "M4.5 3.5 L13.5 3.5 L16.5 6.5 L16.5 16.5 L3.5 16.5 L3.5 4.5 A1 1 0 0 1 4.5 3.5 Z M6.5 3.5 L6.5 7.5 L12.5 7.5 L12.5 3.5 M6 16.5 L6 11.5 L14 11.5 L14 16.5",
        ["copy"] = "M7 3 L15 3 A1.5 1.5 0 0 1 16.5 4.5 L16.5 12.5 A1.5 1.5 0 0 1 15 14 L7 14 A1.5 1.5 0 0 1 5.5 12.5 L5.5 4.5 A1.5 1.5 0 0 1 7 3 Z M3 6.5 L3 15 A2 2 0 0 0 5 17 L13 17",
    }.ToDictionary(p => p.Key, p => SKPath.ParseSvgPathData(p.Value));

    void Icon(SKCanvas g, string name, SKRect cell, SKColor c)
    {
        float z = S(22) / 20f; using var p = new SKPaint { Color = c, IsAntialias = true, IsStroke = name != "None", StrokeWidth = 1.5f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        g.Save(); g.Translate(cell.MidX - 10 * z, cell.MidY - 10 * z); g.Scale(z); g.DrawPath(icons[name], p); g.Restore();
    }

    /// A small picture of a figure.
    void Symbol(SKCanvas g, Figure f, SKPoint mid, SKColor c)
    {
        float w = S(f is Figure.Rect or Figure.Round ? 15 : 17), h = S(f is Figure.Rect or Figure.Round ? 12 : f == Figure.Ellipse ? 13 : 16); using var p = new SKPaint { Color = c, IsAntialias = true, IsStroke = true, StrokeWidth = 1.6f * k, StrokeJoin = SKStrokeJoin.Round };
        using var path = new SKPath(); path.AddPoly(Figures.Outline(f, mid.X - w / 2, mid.Y - h / 2, w, h, S(4)).Select(q => new SKPoint(q.X, q.Y)).ToArray()); g.DrawPath(path, p);
    }

    void DrawPanels(SKCanvas g)
    {
        using var line = new SKPaint { Color = Look.Soft(50), StrokeWidth = 1 };
        Card(g, bar, S(12));
        foreach (var (x, y) in seps) g.DrawLine(x, y + S(8), x, y + S(32), line);
        foreach (var b in items)
        {
            if (b.Id == "|") continue;
            var cell = SKRect.Inflate(b.R, -S(1), -S(1));
            bool on = b.Id == "tool" && b.Tool == tool, hot = b == hover && Enabled(b);
            if (b.Id == "copy") Fill(g, cell, S(8), hot ? Look.HotAccent : Accent);
            else if (on) Fill(g, cell, S(8), Accent);
            else if (hot) Fill(g, cell, S(8), Look.Soft(38));
            var col = !Enabled(b) ? Look.Off : on || b.Id == "copy" ? Look.OnAccent : Ink;
            if (b.Id == "copy")
            {
                Icon(g, "copy", SKRect.Create(b.R.Left + S(8), b.R.Top, S(22), b.R.Height), col);
                Ui.Text(g, L.T("Copy", "Копировать"), SKRect.Create(b.R.Left + S(32), b.R.Top, b.R.Width - S(36), b.R.Height), S(14.5f), col, true);
            }
            else if (b.Id != "tool") Icon(g, b.Id, b.R, col);
            else if (b.Tool == Tool.Text) Ui.Text(g, "T", b.R, S(21), col, true);
            else if (b.Tool == Tool.Step)
            {
                using var pen = new SKPaint { Color = col, IsAntialias = true, IsStroke = true, StrokeWidth = 1.6f * k }; g.DrawCircle(b.R.MidX, b.R.MidY, S(10), pen);
                Ui.Text(g, "1", b.R, S(13), col, true);
            }
            else if (b.Tool == Tool.Emoji)
            {
                using var pen = new SKPaint { Color = col, IsAntialias = true, IsStroke = true, StrokeWidth = 1.6f * k, StrokeCap = SKStrokeCap.Round }; float cx = b.R.MidX, cy = b.R.MidY; g.DrawCircle(cx, cy, S(10), pen);
                using (var mouth = new SKPath()) { mouth.AddArc(new SKRect(cx - S(5), cy - S(5), cx + S(5), cy + S(5)), 25, 130); g.DrawPath(mouth, pen); }
                pen.IsStroke = false; g.DrawCircle(cx - S(4), cy - S(3), 1.5f * k, pen); g.DrawCircle(cx + S(4), cy - S(3), 1.5f * k, pen);
            }
            else if (b.Tool == Tool.Spotlight)
            {
                using var mask = new SKPath { FillType = SKPathFillType.EvenOdd }; mask.AddRoundRect(SKRect.Inflate(b.R, -S(10), -S(10)), S(4), S(4)); mask.AddOval(SKRect.Inflate(b.R, -S(14), -S(14)));
                using var q = new SKPaint { Color = col, IsAntialias = true }; g.DrawPath(mask, q);
            }
            else if (b.Tool == Tool.Rect) Symbol(g, kind, new(b.R.MidX, b.R.MidY), col);
            else if (b.Tool == Tool.Blur)
            {
                float cs = S(5), x0 = b.R.MidX - 2 * cs, y0 = b.R.MidY - 2 * cs; using var q = new SKPaint();
                for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) { q.Color = col.WithAlpha((byte)((i + j) % 2 == 0 ? 255 : 90)); g.DrawRect(x0 + i * cs, y0 + j * cs, cs, cs, q); }
            }
            else Icon(g, b.Tool.ToString(), b.R, col);
        }

        if (ShowOpts)
        {
            Card(g, opts, S(12)); foreach (var (x, top, bottom) in lines) g.DrawLine(x, top, x, bottom, line);
            if (ShowEmoji) foreach (var b in emojis)
            {
                var cell = SKRect.Inflate(b.R, -S(1), -S(1)); int e = S(22); bool on = b.Glyph == emoji;
                if (on || b == hover) Fill(g, cell, S(7), Look.Soft((byte)(on ? 60 : 38)));
                if (on) { using var ring = new SKPaint { Color = Accent, IsAntialias = true, IsStroke = true, StrokeWidth = S(2) }; g.DrawRoundRect(SKRect.Inflate(cell, -S(1), -S(1)), S(6), S(6), ring); }
                ColorText.Draw(g, b.Glyph, b.R.Left + (b.R.Width - e) / 2, b.R.Top + (b.R.Height - e) / 2, e);
            }
            if (ShowKinds || ShowBeams)
            {
                foreach (var b in Choice)
                {
                    bool on = b.Kind == (ShowBeams ? Beam : kind); var cell = SKRect.Inflate(b.R, -S(1), -S(1)); if (on) Fill(g, cell, S(7), Accent); else if (b == hover) Fill(g, cell, S(7), Look.Soft(38));
                    Symbol(g, b.Kind, new(b.R.MidX, b.R.MidY), on ? Look.OnAccent : Ink);
                }
            }
            foreach (var (r, c) in swatches)
            {
                using var cb = new SKPaint { Color = c, IsAntialias = true }; g.DrawCircle(r.MidX, r.MidY, S(9), cb);
                using var rim = new SKPaint { Color = Look.Soft(90), IsAntialias = true, IsStroke = true, StrokeWidth = 1 }; g.DrawCircle(r.MidX, r.MidY, S(9), rim);
                if (c == color) { rim.Color = Look.Strong; rim.StrokeWidth = S(2); g.DrawCircle(r.MidX, r.MidY, S(12), rim); }
            }
            if (Any(slider))
            {
            float x0 = slider.Left + S(6), x1 = slider.Right - S(6), y = slider.Top + slider.Height / 2f, kx = x0 + (x1 - x0) * (thickness - 1) / 19f;
            Fill(g, SKRect.Create(x0, y - S(2), x1 - x0, S(4)), S(2), Look.Soft(70));
            Fill(g, SKRect.Create(x0, y - S(2), Math.Max(S(4), kx - x0), S(4)), S(2), Accent);
            using var knob = new SKPaint { Color = Look.Knob, IsAntialias = true }; g.DrawCircle(kx, y, S(7), knob);
            Ui.Text(g, thickness.ToString(), SKRect.Create(slider.Right, slider.Top, S(50), slider.Height), S(14), Muted);
            }
        }

        // The hint goes above the bar, below it or past the colors: never over them and never off the screen.
        int tipH = S(38);
        bool optsAbove = ShowOpts && opts.Top < bar.Top, up = !optsAbove && bar.Top > tipH || bar.Bottom + tipH > H;
        int tipY = up ? (optsAbove ? opts.Top : bar.Top) - S(6) : bar.Bottom + S(6);
        if (status != null) Pill(g, new(bar.MidX, tipY), true, up, (status, false));
        else if (hover?.Hint != null) { if (hover.Key == "") Pill(g, new(hover.R.MidX, tipY), true, up, (hover.Hint, false)); else Pill(g, new(hover.R.MidX, tipY), true, up, (hover.Hint, false), (hover.Key, true)); }
    }
}

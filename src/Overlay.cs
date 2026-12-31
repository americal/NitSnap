using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NitSnap;

class Overlay : Form
{
    enum Mode { Idle, Selecting, Moving, Resizing, Drawing, Erasing, Slider, Bar }
    class Btn { public string Id, Hint, Key, Glyph; public Tool Tool; public Rectangle R; }

    static readonly Color[] Palette =
    {
        Color.FromArgb(255, 59, 48), Color.FromArgb(255, 149, 0), Color.FromArgb(255, 214, 10), Color.FromArgb(52, 199, 89),
        Color.FromArgb(0, 122, 255), Color.FromArgb(175, 82, 222), Color.White, Color.Black
    };
    static readonly Color Accent = Color.FromArgb(76, 141, 255), Panel = Color.FromArgb(248, 32, 33, 36),
        Ink = Color.FromArgb(236, 237, 240), Muted = Color.FromArgb(150, 153, 160), Edge = Color.FromArgb(70, 255, 255, 255);

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);

    /// A picture in GDI memory: copied to the screen much faster than with GDI+.
    sealed class Layer : IDisposable
    {
        readonly IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bmp, old;
        public Layer(Bitmap b) { bmp = b.GetHbitmap(); old = SelectObject(dc, bmp); }
        public void Copy(IntPtr to, Rectangle r) => BitBlt(to, r.X, r.Y, r.Width, r.Height, dc, r.X, r.Y, 0xCC0020);
        public void Dispose() { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); }
    }

    readonly Bitmap shot;
    readonly Layer bright, dark;
    readonly Rectangle area;
    List<Shape> shapes = new();
    readonly Stack<List<Shape>> undo = new(), redo = new();
    readonly List<Btn> items = new();
    readonly List<(Rectangle R, Color C)> swatches = new();
    readonly List<int> seps = new();
    readonly System.Windows.Forms.Timer blink = new() { Interval = 500 };
    Rectangle sel, startSel, bar, opts, slider;
    Size barShift, startShift;
    Point down, mouse;
    Mode mode; int grip; Tool tool; Shape current, target; Btn hover;
    readonly System.Windows.Forms.Timer statusOff = new() { Interval = 1800 };
    string status; bool busy;
    /// What to do after the window closes: pin the shot, show the text, open the history.
    public Bitmap PinImage; public Point PinAt; public string OcrText; public bool OpenHistory;
    bool caretOn, erased; Color color; int thickness;
    int S(int v) => v * DeviceDpi / 96;

    public Overlay(Rectangle area, Bitmap shot)
    {
        this.area = area; this.shot = shot;
        color = Color.FromArgb(Program.Settings.ColorArgb); thickness = U.Clamp(Program.Settings.Thickness, 1, 20);
        if (color.ToArgb() == Color.Red.ToArgb()) color = Palette[0];
        bright = new Layer(shot);
        using (var dim = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(dim))
            {
                var all = new Rectangle(Point.Empty, shot.Size);
                g.DrawImage(shot, all, all, GraphicsUnit.Pixel);
                using var br = new SolidBrush(Color.FromArgb(125, 8, 10, 16));
                g.FillRectangle(br, all);
            }
            dark = new Layer(dim);
        }
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; Bounds = area; Cursor = Cursors.Cross;
        Text = L.T("Screenshot", "Скриншот"); KeyPreview = true;
        SetStyle(ControlStyles.Opaque, true);

        void T(Tool t, string key, string hint, string glyph = null) => items.Add(new Btn { Id = "tool", Tool = t, Key = key, Hint = hint, Glyph = glyph });
        void A(string id, string key, string hint, string glyph) => items.Add(new Btn { Id = id, Key = key, Hint = hint, Glyph = glyph });
        void Sep() => items.Add(new Btn { Id = "|" });
        T(Tool.None, "1", L.T("Move the frame", "Двигать рамку")); T(Tool.Pencil, "2", L.T("Pencil", "Карандаш"), "\uE70F"); T(Tool.Line, "3", L.T("Line", "Линия")); T(Tool.Arrow, "4", L.T("Arrow", "Стрелка"));
        T(Tool.Rect, "5", L.T("Rectangle", "Прямоугольник")); T(Tool.Marker, "6", L.T("Marker", "Маркер"), "\uE7E6"); T(Tool.Text, "7", L.T("Text", "Текст")); T(Tool.Step, "8", L.T("Step number", "Номер шага")); T(Tool.Blur, "9", L.T("Blur", "Размытие")); T(Tool.Eraser, "0", L.T("Eraser", "Ластик"), "\uE75C");
        Sep();
        A("undo", "Ctrl+Z", L.T("Undo", "Отменить"), "\uE7A7"); A("redo", "Ctrl+Y", L.T("Redo", "Вернуть"), "\uE7A6");
        Sep();
        T(Tool.Picker, "I", L.T("Color picker", "Пипетка: код цвета"), "\uEF3C"); A("ocr", "Ctrl+T", L.T("Copy text from image", "Распознать текст"), null); A("pin", "Ctrl+P", L.T("Pin to screen", "Закрепить на экране"), "\uE718");
        Sep();
        A("close", "Esc", L.T("Close", "Закрыть"), "\uE711"); A("save", "Ctrl+S", L.T("Save to file", "Сохранить в файл"), "\uE74E"); A("copy", "Ctrl+C", L.T("Copy and close", "Скопировать и закрыть"), "\uE8C8");
        statusOff.Tick += (_, _) => { statusOff.Stop(); status = null; Invalidate(); };
        blink.Tick += (_, _) => { if (Typing) { caretOn = !caretOn; Invalidate(); } };
    }

    bool Typing => current?.Tool == Tool.Text;
    bool HasSel => sel.Width > 2 && sel.Height > 2;
    bool ShowOpts => tool is not (Tool.None or Tool.Eraser or Tool.Blur or Tool.Picker);
    int EraserR => S(10);

    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnDpiChanged(DpiChangedEventArgs e) { e.Cancel = true; }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = area;
        if (SelfTest.Active) return;
        Activate(); SetForegroundWindow(Handle); // otherwise Ctrl+C would go to another window
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { blink.Dispose(); statusOff.Dispose(); bright.Dispose(); dark.Dispose(); shot.Dispose(); }
        base.Dispose(disposing);
    }

    public static Rectangle Norm(Point a, Point b) =>
        Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    // ---------- layout ----------
    void DoLayout()
    {
        int b = S(36), pad = S(6), sep = S(13), gap = S(10), W = ClientSize.Width, H = ClientSize.Height, m = S(6);
        int Wd(Btn x) => x.Id == "|" ? sep : x.Id == "copy" ? S(L.Russian ? 128 : 88) : b;
        int w = items.Sum(Wd) + 2 * pad, h = b + 2 * pad, oh = S(42);
        int sw = S(28), ow = sw * Palette.Length + sep + S(130) + S(40) + 2 * pad;

        // The bar goes below the frame, above it or inside; room for the colors is reserved so that the bar does not jump.
        int need = h + S(8) + oh;
        bool below = sel.Bottom + gap + need <= H - m, above = !below && sel.Top - gap - need >= m;
        int y = below ? sel.Bottom + gap : above ? sel.Top - gap - h : Math.Min(sel.Bottom, H) - gap - h;
        int x = sel.X + sel.Width / 2 - w / 2;
        bar = new Rectangle(U.Clamp(x + barShift.Width, m, Math.Max(m, W - w - m)), U.Clamp(y + barShift.Height, m, H - h - m), w, h);
        int oy = below ? bar.Bottom + S(8) : bar.Top - S(8) - oh;
        if (oy + oh > H - m) oy = bar.Top - S(8) - oh;
        if (oy < m) oy = bar.Bottom + S(8);
        opts = new Rectangle(U.Clamp(bar.X + (w - ow) / 2, m, Math.Max(m, W - ow - m)), oy, ow, oh);

        seps.Clear(); swatches.Clear();
        int px = bar.X + pad;
        foreach (var i in items)
        {
            if (i.Id == "|") seps.Add(px + sep / 2); else i.R = new Rectangle(px, bar.Y + pad, Wd(i), b);
            px += Wd(i);
        }
        px = opts.X + pad;
        foreach (var c in Palette) { swatches.Add((new Rectangle(px, opts.Y + (oh - sw) / 2, sw, sw), c)); px += sw; }
        slider = new Rectangle(px + sep, opts.Y, S(120), oh);
    }

    IEnumerable<Point> Grips()
    {
        int cx = sel.X + sel.Width / 2, cy = sel.Y + sel.Height / 2;
        yield return new(sel.Left, sel.Top); yield return new(cx, sel.Top); yield return new(sel.Right, sel.Top);
        yield return new(sel.Right, cy); yield return new(sel.Right, sel.Bottom); yield return new(cx, sel.Bottom);
        yield return new(sel.Left, sel.Bottom); yield return new(sel.Left, cy);
    }
    int GripAt(Point p)
    {
        if (!HasSel) return -1;
        int r = tool == Tool.None ? S(9) : S(6), i = 0;
        foreach (var q in Grips()) { if (Math.Abs(q.X - p.X) <= r && Math.Abs(q.Y - p.Y) <= r) return i; i++; }
        return -1;
    }
    bool OnPanel(Point p) => HasSel && (bar.Contains(p) || (ShowOpts && opts.Contains(p)));
    Btn BtnAt(Point p) => HasSel && mode == Mode.Idle ? items.FirstOrDefault(b => b.Id != "|" && b.R.Contains(p)) : null;
    bool Enabled_(Btn b) => b.Id switch { "undo" => undo.Count > 0 || Typing, "redo" => redo.Count > 0, _ => true };

    // ---------- mouse ----------
    protected override void OnMouseDown(MouseEventArgs e)
    {
        mouse = down = e.Location;
        if (mode != Mode.Idle || busy) return;
        if (e.Button == MouseButtons.Right)
        {
            if (Typing) CommitText();
            else if (tool != Tool.None) SetTool(Tool.None);
            else if (!HasSel) { Close(); return; }
            else if (shapes.Count == 0) { sel = Rectangle.Empty; barShift = Size.Empty; }
            UpdateCursor(); Invalidate(); return;
        }
        if (e.Button != MouseButtons.Left) return;

        if (OnPanel(e.Location))
        {
            if (BtnAt(e.Location) is Btn b) { Press(b); return; }
            if (ShowOpts && slider.Contains(e.Location)) { mode = Mode.Slider; Slide(e.X); }
            else if (ShowOpts && opts.Contains(e.Location))
            {
                foreach (var (r, c) in swatches) if (r.Contains(e.Location)) { color = c; if (current != null) current.Color = c; }
            }
            else { mode = Mode.Bar; startShift = barShift; }
            Invalidate(); return;
        }

        if (tool == Tool.Picker) { PickColor(e.Location); return; }

        int g = GripAt(e.Location);
        if (g >= 0) { CommitText(); mode = Mode.Resizing; grip = g; startSel = sel; }
        else if (HasSel && sel.Contains(e.Location))
        {
            bool wasTyping = Typing;
            CommitText();
            if (tool == Tool.None) { mode = Mode.Moving; startSel = sel; }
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
                current = new Shape { Tool = tool, Color = color, Width = thickness, P = { e.Location } };
                if (tool == Tool.Step) current.Number = shapes.Where(s => s.Tool == Tool.Step).Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;
                else if (tool is not (Tool.Pencil or Tool.Marker)) current.P.Add(e.Location);
                mode = Mode.Drawing;
            }
        }
        else if (Typing) CommitText();
        else if (shapes.Count == 0) { mode = Mode.Selecting; sel = new Rectangle(e.Location, Size.Empty); barShift = Size.Empty; SetTool(Tool.None); }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = new Point(U.Clamp(e.X, 0, ClientSize.Width), U.Clamp(e.Y, 0, ClientSize.Height));
        int dx = p.X - down.X, dy = p.Y - down.Y;
        var prev = mouse; mouse = p;
        switch (mode)
        {
            case Mode.Selecting: sel = Norm(down, p); break;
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
                if (current.Tool is Tool.Pencil or Tool.Marker) current.P.Add(p);
                else if (current.Tool == Tool.Step) current.P[0] = p;
                else if (current.Tool == Tool.Blur) { current.P[1] = p; current.MakePatch(shot); }
                else current.P[1] = (ModifierKeys & Keys.Shift) != 0 ? Snap(current.P[0], p, current.Tool) : p;
                break;
            case Mode.Erasing: Erase(prev, p); break;
            case Mode.Slider: Slide(p.X); break;
            case Mode.Bar: barShift = new Size(startShift.Width + dx, startShift.Height + dy); DoLayout(); break;
            default:
                var h = BtnAt(p);
                var tg = tool == Tool.Eraser && HasSel && sel.Contains(p) && !OnPanel(p) ? shapes.FindLast(s => s.Hit(p, EraserR)) : null;
                bool redraw = h != hover || tg != target || (tool == Tool.Eraser && HasSel) || tool == Tool.Picker;
                hover = h; target = tg;
                if (redraw) Invalidate();
                UpdateCursor();
                return;
        }
        Invalidate();
    }

    static Point Snap(Point a, Point b, Tool t)
    {
        int dx = b.X - a.X, dy = b.Y - a.Y;
        if (t == Tool.Rect) { int m = Math.Max(Math.Abs(dx), Math.Abs(dy)); return new(a.X + (dx < 0 ? -m : m), a.Y + (dy < 0 ? -m : m)); }
        double len = Math.Sqrt((double)dx * dx + (double)dy * dy), ang = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
        return new(a.X + (int)Math.Round(len * Math.Cos(ang)), a.Y + (int)Math.Round(len * Math.Sin(ang)));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || mode == Mode.Idle) return;
        if (mode == Mode.Drawing)
        {
            if (current.Tool != Tool.Blur || current.Patch != null) { Remember(); shapes.Add(current); }
            current = null;
        }
        if (mode == Mode.Bar) // remember only what fitted on the screen
        {
            var shown = bar.Location; var want = barShift; barShift = Size.Empty; DoLayout();
            var home = bar.Location; barShift = new Size(shown.X - home.X, shown.Y - home.Y); DoLayout();
            if (bar.Location != shown) { barShift = want; DoLayout(); }
        }
        mode = Mode.Idle; target = null;
        if (!HasSel) sel = Rectangle.Empty;
        DoLayout(); hover = BtnAt(e.Location); UpdateCursor(); Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e) => SetThickness(thickness + Math.Sign(e.Delta));
    void Slide(int x) => SetThickness(1 + (int)Math.Round((x - slider.X - S(6)) * 19.0 / (slider.Width - S(12))));
    void SetThickness(int v)
    {
        thickness = U.Clamp(v, 1, 20);
        if (current != null) current.Width = thickness;
        Invalidate();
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
            int g = GripAt(mouse);
            if (OnPanel(mouse)) c = BtnAt(mouse) != null || (ShowOpts && opts.Contains(mouse)) ? Cursors.Hand : Cursors.SizeAll;
            else if (g >= 0) c = (g % 4) switch { 0 => Cursors.SizeNWSE, 1 => Cursors.SizeNS, 2 => Cursors.SizeNESW, _ => Cursors.SizeWE };
            else if (sel.Contains(mouse)) c = tool switch { Tool.None => Cursors.SizeAll, Tool.Text => Cursors.IBeam, _ => Cursors.Cross };
        }
        if (Cursor != c) Cursor = c;
    }

    void SetTool(Tool t) { CommitText(); tool = t; target = null; UpdateCursor(); Invalidate(); }

    void Press(Btn b)
    {
        switch (b.Id)
        {
            case "tool": SetTool(tool == b.Tool ? Tool.None : b.Tool); break;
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
        if (e.Control && !e.Alt)
        {
            e.SuppressKeyPress = true;
            switch (e.KeyCode) // key codes do not depend on the keyboard layout
            {
                case Keys.C: case Keys.Insert: CopyAndClose(); break;
                case Keys.S: SaveAs(); break;
                case Keys.T: Recognize(); break;
                case Keys.P: Pin(); break;
                case Keys.Z when e.Shift: Redo(); break;
                case Keys.Z: Undo(); break;
                case Keys.Y: Redo(); break;
                case Keys.A: if (shapes.Count == 0 && current == null && mode == Mode.Idle) { sel = ClientRectangle; barShift = Size.Empty; DoLayout(); Invalidate(); } break;
                case Keys.V when Typing && Clipboard.ContainsText():
                    current.Text += Clipboard.GetText().Replace("\r\n", "\n"); Invalidate(); break;
            }
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            if (Typing) { current = null; blink.Stop(); Invalidate(); } else Close();
        }
        else if (Typing) return;
        else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CopyAndClose(); }
        else if (e.KeyCode == Keys.I && mode == Mode.Idle) { e.SuppressKeyPress = true; SetTool(tool == Tool.Picker ? Tool.None : Tool.Picker); }
        else if (e.KeyCode == Keys.H && !HasSel && mode == Mode.Idle) { e.SuppressKeyPress = true; OpenHistory = true; Close(); }
        else if (HasSel && mode == Mode.Idle)
        {
            int n = e.KeyCode is >= Keys.D0 and <= Keys.D9 ? (e.KeyCode - Keys.D0 + 9) % 10 : e.KeyCode is >= Keys.NumPad0 and <= Keys.NumPad9 ? (e.KeyCode - Keys.NumPad0 + 9) % 10 : -1;
            if (n >= 0) { e.SuppressKeyPress = true; SetTool(items[n].Tool); }
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (!Typing) return;
        e.Handled = true;
        if (e.KeyChar == '\b') { if (current.Text.Length > 0) current.Text = current.Text.Substring(0, current.Text.Length - 1); }
        else if (e.KeyChar == '\r') current.Text += "\n";
        else if (e.KeyChar >= ' ') current.Text += e.KeyChar;
        caretOn = true;
        Invalidate();
    }

    // ---------- undo history ----------
    void Remember() { undo.Push(new(shapes)); redo.Clear(); }
    void CommitText()
    {
        if (!Typing) return;
        if (current.Text.Trim() != "") { Remember(); shapes.Add(current); }
        current = null; blink.Stop(); Invalidate();
    }
    void Undo()
    {
        if (Typing) { current = null; blink.Stop(); }
        else if (mode == Mode.Idle && undo.Count > 0) { redo.Push(shapes); shapes = undo.Pop(); }
        target = null; Invalidate();
    }
    void Redo()
    {
        if (Typing || mode != Mode.Idle || redo.Count == 0) return;
        undo.Push(shapes); shapes = redo.Pop(); target = null; Invalidate();
    }

    // ---------- for the self-test ----------
    internal int ShapeCount => shapes.Count;
    internal Point Center(string id, Tool t = Tool.None)
    {
        var r = items.First(i => i.Id == id && (id != "tool" || i.Tool == t)).R;
        return new(r.X + r.Width / 2, r.Y + r.Height / 2);
    }
    internal Bitmap Result() => Render();
    internal Point Swatch(int i) { DoLayout(); var r = swatches[i].R; return new(r.X + r.Width / 2, r.Y + r.Height / 2); }

    // ---------- result ----------
    Bitmap Render()
    {
        CommitText();
        var bmp = new Bitmap(sel.Width, sel.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.DrawImage(shot, new Rectangle(Point.Empty, sel.Size), sel, GraphicsUnit.Pixel);
        g.TranslateTransform(-sel.X, -sel.Y);
        foreach (var s in shapes) s.Draw(g);
        return bmp;
    }

    void CopyAndClose()
    {
        if (!HasSel || mode != Mode.Idle) return;
        using var bmp = Render();
        if (!Output.Copy(this, bmp)) return;
        Output.Remember(bmp);
        Close();
    }

    void SaveAs()
    {
        if (!HasSel || mode != Mode.Idle) return;
        using var bmp = Render();
        if (!Output.SaveAs(this, bmp)) return;
        Output.Remember(bmp);
        Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (SelfTest.Active) return;
        Program.Settings.ColorArgb = color.ToArgb(); Program.Settings.Thickness = thickness; Program.Settings.Save();
    }

    void Say(string text, bool stay = false) { status = text; statusOff.Stop(); if (!stay) statusOff.Start(); Invalidate(); }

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
        PinImage = Render(); PinAt = new Point(area.X + sel.X, area.Y + sel.Y);
        Output.Remember(PinImage);
        Close();
    }

    async void Recognize()
    {
        if (!HasSel || mode != Mode.Idle || busy) return;
        busy = true; Say(L.T("Reading the text…", "Распознаю текст…"), true);
        string text = null, error = null;
        try { using var bmp = Render(); text = await Ocr.Read(bmp); }
        catch (Exception ex) { error = ex.Message; Program.Log("ocr: " + ex); }
        busy = false;
        if (IsDisposed || !Visible) return;
        if (error != null) Say(L.T("Could not read the text", "Не удалось распознать текст"));
        else if (string.IsNullOrWhiteSpace(text)) Say(L.T("No text found", "Текст не найден"));
        else { OcrText = text; Close(); }
    }

    // ---------- drawing ----------
    static readonly string IconFont = HasFont("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    static readonly string UiFont = HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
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
        for (int i = 6; i >= 1; i--) Fill(g, RectangleF.Inflate(new RectangleF(r.X, r.Y + S(3), r.Width, r.Height), i, i), rad + i, Color.FromArgb(14, 0, 0, 0));
        Fill(g, r, rad, Panel);
        using var p = Round(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), rad); using var pen = new Pen(Edge);
        g.DrawPath(pen, p);
    }

    /// A pill with text; keys are drawn in a box. "at" is the top left corner, or the horizontal center.
    Rectangle Pill(Graphics g, Point at, bool center, bool up, params (string Text, bool Key)[] parts)
    {
        using var f = new Font(UiFont, S(13), GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Ink);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        var ws = parts.Select(p => (int)Math.Ceiling(g.MeasureString(p.Text, f).Width) + (p.Key ? S(6) : 0)).ToArray();
        int h = S(28), w = ws.Sum() + S(4) * (parts.Length - 1) + S(12);
        int x = U.Clamp(center ? at.X - w / 2 : at.X, 0, Math.Max(0, ClientSize.Width - w - S(4))), y = up ? at.Y - h : at.Y;
        Fill(g, new RectangleF(x, y, w, h), S(8), Panel);
        int px = x + S(6);
        for (int i = 0; i < parts.Length; i++)
        {
            var r = new RectangleF(px, y, ws[i], h);
            if (parts[i].Key) Fill(g, new RectangleF(px, y + S(5), ws[i], h - S(10)), S(5), Color.FromArgb(45, 255, 255, 255));
            g.DrawString(parts[i].Text, f, ink, r, sf);
            px += ws[i] + S(4);
        }
        return new Rectangle(x, y, w, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var dc = g.GetHdc();
        dark.Copy(dc, new Rectangle(Point.Empty, shot.Size));
        if (sel.Width > 0 && sel.Height > 0) bright.Copy(dc, sel);
        g.ReleaseHdc(dc);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        if (sel.Width <= 0 || sel.Height <= 0)
        {
            if (mode == Mode.Idle)
                Pill(g, new Point(ClientSize.Width / 2, S(28)), true, false, (L.T("Drag to select an area", "Выделите область мышкой"), false), ("Ctrl+A", true), (L.T("whole monitor", "весь монитор"), false), ("I", true), (L.T("color picker", "пипетка"), false), ("H", true), (L.T("history", "история"), false), ("Esc", true), (L.T("cancel", "отмена"), false));
            if (mode == Mode.Idle && status != null) Pill(g, new Point(ClientSize.Width / 2, S(64)), true, false, (status, false));
            if (tool == Tool.Picker) Loupe(g);
            return;
        }

        g.PixelOffsetMode = PixelOffsetMode.Default; // drawings on the screen and in the file must match
        g.SetClip(sel);
        foreach (var s in shapes) s.Draw(g, s == target);
        if (Typing) DrawTyping(g); else current?.Draw(g);
        if (tool == Tool.Eraser && sel.Contains(mouse) && !OnPanel(mouse))
        {
            int r = EraserR;
            using var fill = new SolidBrush(Color.FromArgb(70, 255, 255, 255)); using var outer = new Pen(Color.FromArgb(160, 0, 0, 0), 3); using var inner = new Pen(Color.White, 1.5f);
            g.FillEllipse(fill, mouse.X - r, mouse.Y - r, 2 * r, 2 * r); g.DrawEllipse(outer, mouse.X - r, mouse.Y - r, 2 * r, 2 * r); g.DrawEllipse(inner, mouse.X - r, mouse.Y - r, 2 * r, 2 * r);
        }
        g.ResetClip();

        g.SmoothingMode = SmoothingMode.None;
        using (var a = new Pen(Accent, S(2)) { Alignment = PenAlignment.Outset }) g.DrawRectangle(a, sel.X - 1, sel.Y - 1, sel.Width + 1, sel.Height + 1);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (mode != Mode.Selecting)
        {
            float q = S(5); using var ring = new Pen(Accent, S(2));
            foreach (var p in Grips()) { g.FillEllipse(Brushes.White, p.X - q, p.Y - q, 2 * q, 2 * q); g.DrawEllipse(ring, p.X - q, p.Y - q, 2 * q, 2 * q); }
        }
        bool panels = mode is not (Mode.Selecting or Mode.Moving or Mode.Resizing);
        if (panels) DoLayout();
        var chip = new Rectangle(sel.X, sel.Y - S(36), S(110), S(28));
        bool inside = chip.Y < S(2) || (panels && (chip.IntersectsWith(bar) || (ShowOpts && chip.IntersectsWith(opts))));
        Pill(g, new Point(inside ? sel.X + S(10) : sel.X, inside ? sel.Y + S(10) : chip.Y), false, false, ($"{sel.Width} × {sel.Height}", false));
        if (panels) DrawPanels(g);
        if (tool == Tool.Picker && !OnPanel(mouse)) Loupe(g);
    }

    /// The picker's magnifier: 11×11 pixels around the cursor and the color code.
    void Loupe(Graphics g)
    {
        if (mouse.X < 0 || mouse.Y < 0 || mouse.X >= shot.Width || mouse.Y >= shot.Height) return;
        int n = 11, z = S(11), d = n * z, x = mouse.X + S(20), y = mouse.Y + S(20);
        if (x + d > ClientSize.Width - S(8)) x = mouse.X - S(20) - d;
        if (y + d + S(40) > ClientSize.Height) y = mouse.Y - S(56) - d;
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

    void DrawPanels(Graphics g)
    {
        using var ic = new Font(IconFont, S(17), GraphicsUnit.Pixel);
        using var tf = new Font(UiFont, S(19), FontStyle.Bold, GraphicsUnit.Pixel);
        using var cf = new Font(UiFont, S(13), FontStyle.Bold, GraphicsUnit.Pixel);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var line = new Pen(Color.FromArgb(50, 255, 255, 255));
        Card(g, bar, S(12));
        foreach (int x in seps) g.DrawLine(line, x, bar.Y + S(14), x, bar.Bottom - S(14));
        foreach (var b in items)
        {
            if (b.Id == "|") continue;
            var cell = Rectangle.Inflate(b.R, -S(1), -S(1));
            bool on = b.Id == "tool" && b.Tool == tool, hot = b == hover && Enabled_(b);
            if (b.Id == "copy") Fill(g, cell, S(8), hot ? Color.FromArgb(104, 160, 255) : Accent);
            else if (on) Fill(g, cell, S(8), Accent);
            else if (hot) Fill(g, cell, S(8), Color.FromArgb(38, 255, 255, 255));
            var col = !Enabled_(b) ? Color.FromArgb(90, 92, 98) : on || b.Id == "copy" ? Color.White : Ink;
            using var br = new SolidBrush(col);
            using var pen = new Pen(col, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            var r = Rectangle.Inflate(b.R, -S(11), -S(11));
            if (b.Id == "copy")
            {
                g.DrawString(b.Glyph, ic, br, new RectangleF(b.R.X + S(8), b.R.Y + S(1), S(22), b.R.Height), mid);
                g.DrawString(L.T("Copy", "Копировать"), cf, br, new RectangleF(b.R.X + S(28), b.R.Y, b.R.Width - S(32), b.R.Height), mid);
            }
            else if (b.Glyph != null) g.DrawString(b.Glyph, ic, br, new RectangleF(b.R.X, b.R.Y + S(1), b.R.Width, b.R.Height), mid);
            else if (b.Id == "ocr")
            {
                int k = S(5); var o = Rectangle.Inflate(b.R, -S(9), -S(9));
                g.DrawLines(pen, new[] { new Point(o.Left, o.Top + k), new Point(o.Left, o.Top), new Point(o.Left + k, o.Top) });
                g.DrawLines(pen, new[] { new Point(o.Right - k, o.Top), new Point(o.Right, o.Top), new Point(o.Right, o.Top + k) });
                g.DrawLines(pen, new[] { new Point(o.Right, o.Bottom - k), new Point(o.Right, o.Bottom), new Point(o.Right - k, o.Bottom) });
                g.DrawLines(pen, new[] { new Point(o.Left + k, o.Bottom), new Point(o.Left, o.Bottom), new Point(o.Left, o.Bottom - k) });
                using var af = new Font(UiFont, S(12), FontStyle.Bold, GraphicsUnit.Pixel); g.DrawString("A", af, br, b.R, mid);
            }
            else switch (b.Tool)
            {
                case Tool.Step:
                    g.DrawEllipse(pen, Rectangle.Inflate(b.R, -S(9), -S(9)));
                    using (var sf = new Font(UiFont, S(12), FontStyle.Bold, GraphicsUnit.Pixel)) g.DrawString("1", sf, br, b.R, mid);
                    break;
                case Tool.Blur:
                    var br0 = Rectangle.Inflate(b.R, -S(10), -S(10)); float cs = br0.Width / 4f;
                    for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++)
                    {
                        using var q = new SolidBrush(Color.FromArgb((i + j) % 2 == 0 ? 255 : 90, col));
                        g.FillRectangle(q, br0.X + i * cs, br0.Y + j * cs, cs, cs);
                    }
                    break;
                case Tool.Text: g.DrawString("T", tf, br, b.R, mid); break;
                case Tool.Rect: using (var p = Round(r, S(3))) g.DrawPath(pen, p); break;
                case Tool.Line: g.DrawLine(pen, r.Left, r.Bottom, r.Right, r.Top); break;
                case Tool.Arrow:
                    g.DrawLine(pen, r.Left, r.Bottom, r.Right, r.Top);
                    g.DrawLines(pen, new[] { new Point(r.Right - S(8), r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Top + S(8)) }); break;
                default: // mouse pointer
                    float u = S(15) / 15f, ox = b.R.X + S(12), oy = b.R.Y + S(9);
                    g.FillPolygon(br, new[] { new PointF(0, 0), new PointF(0, 15), new PointF(4, 11.5f), new PointF(6.5f, 17), new PointF(9, 16), new PointF(6.6f, 10.6f), new PointF(11.5f, 10.4f) }
                        .Select(p => new PointF(ox + p.X * u, oy + p.Y * u)).ToArray()); break;
            }
        }

        if (ShowOpts)
        {
            Card(g, opts, S(12));
            foreach (var (r, c) in swatches)
            {
                float d = S(18), cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                using var cb = new SolidBrush(c); using var rim = new Pen(Color.FromArgb(90, 255, 255, 255));
                g.FillEllipse(cb, cx - d / 2, cy - d / 2, d, d); g.DrawEllipse(rim, cx - d / 2, cy - d / 2, d, d);
                if (c.ToArgb() == color.ToArgb()) { using var pick = new Pen(Color.White, S(2)); g.DrawEllipse(pick, cx - d / 2 - S(3), cy - d / 2 - S(3), d + S(6), d + S(6)); }
            }
            g.DrawLine(line, slider.X - S(6), opts.Y + S(11), slider.X - S(6), opts.Bottom - S(11));
            float x0 = slider.X + S(6), x1 = slider.Right - S(6), y = opts.Y + opts.Height / 2f, kx = x0 + (x1 - x0) * (thickness - 1) / 19f, k = S(7);
            Fill(g, new RectangleF(x0, y - S(2), x1 - x0, S(4)), S(2), Color.FromArgb(70, 255, 255, 255));
            Fill(g, new RectangleF(x0, y - S(2), Math.Max(S(4), kx - x0), S(4)), S(2), Accent);
            g.FillEllipse(Brushes.White, kx - k, y - k, 2 * k, 2 * k);
            using var mb = new SolidBrush(Muted); using var nf = new Font(UiFont, S(13), GraphicsUnit.Pixel);
            g.DrawString(thickness.ToString(), nf, mb, new RectangleF(slider.Right, opts.Y, opts.Right - slider.Right, opts.Height), mid);
        }

        // The hint goes above the bar, below it or past the colors: never over them and never off the screen.
        int tipH = S(34);
        bool optsAbove = ShowOpts && opts.Y < bar.Y;
        bool up = !optsAbove && bar.Y > tipH || bar.Bottom + tipH > ClientSize.Height;
        int tipY = up ? (optsAbove ? opts.Y : bar.Y) - S(6) : bar.Bottom + S(6);
        if (status != null) Pill(g, new Point(bar.X + bar.Width / 2, tipY), true, up, (status, false));
        else if (hover != null)
        {
            Pill(g, new Point(hover.R.X + hover.R.Width / 2, tipY), true, up, (hover.Hint, false), (hover.Key, true));
        }
    }
}

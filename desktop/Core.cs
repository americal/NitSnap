using System.Diagnostics;
using System.Text.Json;
using SkiaSharp;

namespace NitSnap;

/// Colors of the interface, dark or light.
static class Look
{
    static bool dark = true;
    public static bool Dark { get => dark; set { dark = value; Paint(); } }
    public static SKColor Rgb(int c) => new((uint)c | 0xFF000000);
    /// The color of buttons, frames and switches, what is written on it, and the same under the mouse.
    public static SKColor Accent { get; private set; }
    public static SKColor OnAccent { get; private set; }
    public static SKColor HotAccent { get; private set; }
    static Look() => Paint();
    /// Takes the color from the settings.
    public static void Paint()
    {
        int c = Accents.Seen(Accents.Of(App.Settings?.Accent, App.Settings?.OwnAccent), (int)((uint)Back & 0xFFFFFF)); Accent = Rgb(c); OnAccent = Rgb(Accents.On(c)); HotAccent = Rgb(Accents.Mix(c, 0xFFFFFF, .16));
    }
    public static SKColor Back => Dark ? new(32, 33, 36) : new(249, 250, 252);
    public static SKColor Panel => Back.WithAlpha(248);
    public static SKColor Card => Dark ? new(52, 54, 59) : new(230, 232, 237);
    public static SKColor Ink => Dark ? new(236, 237, 240) : new(38, 40, 45);
    public static SKColor Strong => Dark ? SKColors.White : new(20, 21, 24);
    public static SKColor Muted => Dark ? new(165, 168, 175) : new(98, 101, 108);
    public static SKColor Off => Dark ? new(90, 92, 98) : new(182, 185, 192);
    public static SKColor Knob => Dark ? SKColors.White : Accent;
    /// Lines and light spots on a panel.
    public static SKColor Soft(byte alpha) => Dark ? SKColors.White.WithAlpha(alpha) : SKColors.Black.WithAlpha((byte)(alpha * 7 / 10));
}

/// Runs a small system tool and waits for it.
static class Sh
{
    public static (int Code, string Out, string Err) Run(string file, int ms, params string[] args) => Run(file, ms, (byte[])null, args);
    /// "input" goes to the tool's standard input.
    public static (int Code, string Out, string Err) Run(string file, int ms, byte[] input, params string[] args)
    {
        var i = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input != null };
        foreach (var a in args) i.ArgumentList.Add(a);
        using var p = Process.Start(i); var time = Stopwatch.StartNew();
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (input != null) Task.Run(() => { try { using var s = p.StandardInput.BaseStream; s.Write(input); } catch (IOException) { } }); // it may stop reading early
        if (!p.WaitForExit(ms)) { try { p.Kill(true); } catch { } throw new TimeoutException(Path.GetFileName(file) + " did not answer"); }
        // A child of the tool can live on and keep the output open: what has come by then is enough to go on.
        try { Task.WaitAll(new Task[] { o, e }, Math.Max(500, ms - (int)time.ElapsedMilliseconds)); } catch (AggregateException) { }
        string Got(Task<string> t) => t.IsCompletedSuccessfully ? t.Result : ""; return (p.ExitCode, Got(o), Got(e));
    }
    /// Starts a program and does not wait for it: a file manager can stay open for hours.
    public static void Start(string file, params string[] args) { var i = new ProcessStartInfo(file) { UseShellExecute = false }; foreach (var a in args) i.ArgumentList.Add(a); using var p = Process.Start(i); }
    public static string Find(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(d => d != "").Select(d => Path.Combine(d, tool)).FirstOrDefault(File.Exists);
}

class Settings
{
    /// Keys for an area, for the whole monitor and for all monitors, written as in Keymap, "" for none.
    public string Hotkey { get; set; } = Keymap.Get("area").Default;
    public string ScreenHotkey { get; set; } = Keymap.Get("monitor").Default;
    public string AllHotkey { get; set; } = Keymap.Get("monitors").Default;
    /// The person's own keys for the window of the screenshot, only those that differ. Missing in the files of older versions.
    public Dictionary<string, string> Keys { get; set; }
    public string Language { get; set; } = "auto";
    /// "auto" is the theme of the system, "dark", "light".
    public string Theme { get; set; } = "auto";
    /// The color of buttons and frames, an id from Accents, and the last color of the person's own as #RRGGBB.
    public string Accent { get; set; } = "blue";
    public string OwnAccent { get; set; } = "";
    /// Every finished screenshot is saved here, in a folder for each day.
    public bool AutoSave { get; set; } = true;
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify), "NitSnap");
    public string Format { get; set; } = "png";
    /// The mouse cursor is in the screenshots.
    public bool ShowCursor { get; set; }
    /// The first automatic file was announced.
    public bool AutoTold { get; set; }
    /// What "Save to file" used last, "" for the folder and the format above.
    public string SaveFolder { get; set; } = "";
    public string SaveFormat { get; set; } = "";
    public uint Color { get; set; } = 0xFFFF3B30;
    public int Thickness { get; set; } = 3;
    /// What the rectangle tool draws.
    public string Figure { get; set; } = "";
    public string Emoji { get; set; } = "";
    /// The form of the spotlight, Round or Ellipse.
    public string Spotlight { get; set; } = "";
    /// The place of the last screenshot on its monitor: x, y, width, height.
    public int[] LastArea { get; set; }
    /// Look for a newer version once a day and tell once about every one.
    public bool AutoUpdate { get; set; } = true;
    public string ToldVersion { get; set; } = "";
    public DateTime UpdateChecked { get; set; }
    /// The version that told the news last.
    public string SeenVersion { get; set; } = "";
    public bool KeepHistory { get; set; } = true;
    /// Languages for text recognition with Tesseract, up to three: more are slower and make more mistakes.
    public string[] TextLanguages { get; set; } = { "eng", "rus" };
    /// Light mode for slow computers: "auto" offers it when drawing is slow, "on", "off".
    public string LightMode { get; set; } = "auto";
    public DateTime LightOffered { get; set; }

    /// There were settings already: this is not the first start.
    [System.Text.Json.Serialization.JsonIgnore] public bool Found;
    static readonly object gate = new();
    static string FilePath => Path.Combine(App.DataDir, "settings.json");
    public static Settings Load()
    {
        try { var s = Read(File.ReadAllText(FilePath)); s.Found = true; return s; } catch { return new() { Keys = new() }; }
    }
    internal static Settings Read(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json) ?? new(); if (s.Keys != null) return s;
        s.Keys = new(); s.Hotkey = string.IsNullOrEmpty(s.Hotkey) ? Keymap.Get("area").Default : Keymap.Old(s.Hotkey); s.ScreenHotkey = Keymap.Old(s.ScreenHotkey ?? ""); s.AllHotkey = Keymap.Old(s.AllHotkey ?? ""); return s; // there "" was the default for an area
    }
    public void Save()
    {
        if (UiTest.Active) return; // tests never touch the settings of the person at the computer
        try { lock (gate) { App.Private(App.DataDir); File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(this)); File.Move(FilePath + ".new", FilePath, true); } } // never half a file
        catch (Exception ex) { App.Log("settings: " + ex.Message); }
    }
}

enum Tool { None, Pencil, Line, Arrow, Rect, Marker, Text, Step, Blur, Eraser, Picker, Emoji, Spotlight }

/// A drawn object. It never changes once it is in the list, so the undo history keeps lists only.
class Shape
{
    public Tool Tool; public SKColor Color; public float Width;
    public float K = 1;               // screen scale: 2 on a Retina display
    public List<SKPointI> P = new();
    public string Text = "";          // the text or the emoji
    public Figure Kind;               // of the rectangle tool
    public int Number;                // step number
    public SKBitmap Patch;            // the ready text
    public Blurs Blurred;             // the whole screenshot, blurred: a blur shows a part of it
    string patchKey;

    float Stroke => (Tool == Tool.Marker ? Width * 4 + 8 : Width) * K;
    /// Step numbers and emoji stand around one point.
    public bool IsSpot => Tool is Tool.Step or Tool.Emoji;
    /// Blur and spotlight have neither a color nor a thickness.
    public bool Plain => Tool is Tool.Blur or Tool.Spotlight;
    (float From, float Each) Spot => Tool == Tool.Emoji ? (12, 4) : (11, 1.5f);
    float Radius => (Spot.From + Width * Spot.Each) * K;
    float FontSize => (12 + Width * 3) * K;

    public static SKRectI Norm(SKPointI a, SKPointI b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    /// The whole screenshot blurred beyond reading. Large averaged cells, then the neighbors are mixed up and get random noise:
    /// comparing the cells with rendered letters, the usual way to undo a mosaic, finds nothing to compare.
    public static unsafe SKImage Blur(SKBitmap shot, int cell)
    {
        int W = shot.Width, H = shot.Height, w = (W + cell - 1) / cell, h = (H + cell - 1) / cell, row = shot.RowBytes;
        var avg = new int[w * h * 3]; var px = (byte*)shot.GetPixels();
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int b = 0, g = 0, r = 0, n = 0;
                for (int j = y * cell; j < Math.Min(H, (y + 1) * cell); j += 2)
                    for (int i = x * cell; i < Math.Min(W, (x + 1) * cell); i += 2) { var p = px + (long)j * row + i * 4; b += p[0]; g += p[1]; r += p[2]; n++; }
                int o = (y * w + x) * 3; avg[o] = b / n; avg[o + 1] = g / n; avg[o + 2] = r / n;
            }
        });
        // Random numbers that cannot be guessed, otherwise the mixing could be undone.
        var rnd = System.Security.Cryptography.RandomNumberGenerator.GetBytes(w * h * 2);
        for (int y = 0, q = 0; y < h; y++)
            for (int x = 0; x < w; x++, q += 2)
            {
                int a = (y * w + x) * 3, b = (Math.Clamp(y + rnd[q] / 86 - 1, 0, h - 1) * w + Math.Clamp(x + rnd[q] % 5 - 2, 0, w - 1)) * 3, noise = rnd[q + 1] % 25 - 12;
                for (int c = 0; c < 3; c++) { int t = avg[a + c]; avg[a + c] = Math.Clamp(avg[b + c] + noise, 0, 255); avg[b + c] = t; }
            }
        using var small = Capture.New(w, h);
        for (int i = 0; i < w * h; i++) small.SetPixel(i % w, i / w, new SKColor((byte)avg[i * 3 + 2], (byte)avg[i * 3 + 1], (byte)avg[i * 3]));
        using var big = Capture.New(W, H);
        using (var g = new SKCanvas(big)) using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High }) g.DrawBitmap(small, new SKRect(0, 0, w * cell, h * cell), paint);
        big.SetImmutable(); return SKImage.FromBitmap(big);
    }
    public void MakeText(string shown)
    {
        string key = $"{shown}|{Width}|{Color}";
        if (key == patchKey) return;
        Patch = TextPainter.Draw(shown == "" ? " " : shown, FontSize, Color); patchKey = key;
    }
    public SKRect Box => Patch == null ? new SKRect(P[0].X, P[0].Y, P[0].X, P[0].Y) : new SKRect(P[0].X, P[0].Y, P[0].X + Patch.Width, P[0].Y + Patch.Height);

    public Shape Clone() { var s = (Shape)MemberwiseClone(); s.P = new(P); return s; }
    public bool IsLine => Tool is Tool.Line or Tool.Arrow;
    /// The object itself, without the thickness of its lines.
    public SKRectI Frame
    {
        get
        {
            if (Tool == Tool.Text) return SKRectI.Ceiling(Box);
            int q = IsSpot ? (int)Radius : 0; return new(P.Min(p => p.X) - q, P.Min(p => p.Y) - q, P.Max(p => p.X) + q, P.Max(p => p.Y) + q);
        }
    }
    /// How far the frame on the screen stands from the object.
    public int Rim => (int)(5 * K) + (Tool is Tool.Pencil or Tool.Marker or Tool.Rect ? (int)(Stroke / 2) : 0);

    public void Carry(Shape from, int dx, int dy) { for (int i = 0; i < P.Count; i++) P[i] = new(from.P[i].X + dx, from.P[i].Y + dy); }
    /// Pulls an end of a line (0 or 1), or a corner or a side of the frame (0 is the top left corner, then clockwise).
    /// "even" keeps the proportions, or the angle of a line.
    public void Pull(Shape from, int id, int dx, int dy, bool even)
    {
        if (IsLine) { var p = new SKPointI(from.P[id].X + dx, from.P[id].Y + dy); P[id] = even ? Editor.Snap(P[1 - id], p, Tool) : p; return; }
        bool left = id is 0 or 6 or 7, right = id is 2 or 3 or 4, top = id is 0 or 1 or 2, low = id is 4 or 5 or 6; var b = from.Frame;
        double w = b.Width, h = b.Height, ax = left ? -dx : right ? dx : 0, ay = top ? -dy : low ? dy : 0, both = 1 + (ax * w + ay * h) / Math.Max(1, w * w + h * h);
        if (IsSpot) { Width = (float)((Math.Clamp(from.Radius / K * (1 + (both - 1) * 2), 8, Tool == Tool.Emoji ? 300 : 200) - Spot.From) / Spot.Each); return; } // the center stays
        if (Tool == Tool.Text)
        {
            Width = (float)((Math.Clamp((12 + from.Width * 3) * both, 10, 400) - 12) / 3); MakeText(Text);
            P[0] = new(left ? b.Right - Patch.Width : b.Left, top ? b.Bottom - Patch.Height : b.Top); return;
        }
        double least = 4 * K, kx = w > 0 ? Math.Max(w + ax, Math.Min(w, least)) / w : 1, ky = h > 0 ? Math.Max(h + ay, Math.Min(h, least)) / h : 1;
        if (even && (left || right) && (top || low)) kx = ky = Math.Max(both, least / Math.Max(least, Math.Min(w, h)));
        double x = left ? b.Right - w * kx : b.Left, y = top ? b.Bottom - h * ky : b.Top;
        for (int i = 0; i < P.Count; i++) P[i] = new((int)Math.Round(x + (from.P[i].X - b.Left) * kx), (int)Math.Round(y + (from.P[i].Y - b.Top) * ky));
    }

    /// Does a circle of radius r around p touch this object?
    public bool Hit(SKPointI p, float r)
    {
        if (Tool == Tool.Text) return SKRect.Inflate(Box, r, r).Contains(p.X, p.Y);
        if (Tool == Tool.Blur) return Norm(P[0], P[^1]).Contains(p.X, p.Y);
        if (IsSpot) return Dist(p, P[0], P[0]) <= r + Radius;
        float lim = r + (Plain ? 1 : Stroke / 2);
        if (Tool is Tool.Rect or Tool.Spotlight)
        {
            var o = Corners(); for (int i = 0; i < o.Length; i++) if (Dist(p, o[i], o[(i + 1) % o.Length]) <= lim) return true;
            return false;
        }
        if (P.Count == 1) return Dist(p, P[0], P[0]) <= lim;
        for (int i = 1; i < P.Count; i++) if (Dist(p, P[i - 1], P[i]) <= lim) return true;
        return false;
    }
    SKPoint[] Corners() { var b = Norm(P[0], P[^1]); return Figures.Outline(Kind, b.Left, b.Top, b.Width, b.Height, (Tool == Tool.Spotlight ? 16 : 40) * K).Select(p => new SKPoint(p.X, p.Y)).ToArray(); }
    /// The bright place of a spotlight.
    public SKPath Bright()
    {
        SKRect b = Norm(P[0], P[^1]); var p = new SKPath(); float q = Math.Min(Math.Min(b.Width, b.Height) * .25f, 16 * K);
        if (Kind == Figure.Ellipse) p.AddOval(b); else p.AddRoundRect(b, q, q); return p;
    }
    static double Dist(SKPointI p, SKPoint a, SKPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy;
        double t = l == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l, 0, 1);
        return Math.Sqrt(Math.Pow(p.X - a.X - t * dx, 2) + Math.Pow(p.Y - a.Y - t * dy, 2));
    }

    public void Draw(SKCanvas g, bool faded = false)
    {
        SKPoint a = P[0], b = P[^1];
        byte alpha = (byte)(Tool == Tool.Marker ? (faded ? 35 : 100) : (faded ? 80 : 255));
        var col = Color.WithAlpha(alpha);
        float w = Stroke;
        using var fill = new SKPaint { Color = col, IsAntialias = true };
        using var pen = new SKPaint { Color = col, IsAntialias = true, IsStroke = true, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        switch (Tool)
        {
            case Tool.Pencil:
            case Tool.Marker:
                if (P.Count == 1) { g.DrawCircle(a, w / 2, fill); break; }
                using (var path = new SKPath()) { path.MoveTo(a); for (int i = 1; i < P.Count; i++) path.LineTo(P[i]); g.DrawPath(path, pen); }
                break;
            case Tool.Line: g.DrawLine(a, b, pen); break;
            case Tool.Arrow:
                float len = SKPoint.Distance(a, b);
                if (len < 1) break;
                float ux = (b.X - a.X) / len, uy = (b.Y - a.Y) / len, head = Math.Min((10 + Width * 3) * K, len), half = head * 0.45f;
                pen.StrokeCap = SKStrokeCap.Butt;
                g.DrawLine(a, new SKPoint(b.X - ux * head * 0.8f, b.Y - uy * head * 0.8f), pen); g.DrawCircle(a, w / 2, fill);
                using (var tip = new SKPath())
                {
                    tip.MoveTo(b); tip.LineTo(b.X - ux * head - uy * half, b.Y - uy * head + ux * half); tip.LineTo(b.X - ux * head + uy * half, b.Y - uy * head - ux * half); tip.Close();
                    g.DrawPath(tip, fill);
                }
                break;
            case Tool.Rect:
                if (Kind == Figure.Rect) g.DrawRect(Norm(P[0], P[^1]), pen); else if (Kind == Figure.Ellipse) g.DrawOval(Norm(P[0], P[^1]), pen);
                else using (var path = new SKPath()) { path.AddPoly(Corners()); g.DrawPath(path, pen); }
                break;
            case Tool.Blur:
                var box = Norm(P[0], P[^1]);
                if (Blurred != null && box.Width > 0 && box.Height > 0) { var part = SKRect.Create(box.Left, box.Top, box.Width, box.Height); g.DrawImage(Blurred.For(box), part, part); }
                if (faded) { using var veil = new SKPaint { Color = SKColors.White.WithAlpha(120) }; g.DrawRect(box, veil); }
                break;
            case Tool.Spotlight: if (faded) using (var veil = new SKPaint { Color = SKColors.White.WithAlpha(120), IsAntialias = true }) using (var place = Bright()) g.DrawPath(place, veil); break; // the light itself is not drawn, see Editor.Ground
            case Tool.Step:
                float q = Radius; g.DrawCircle(a, q, fill);
                using (var rim = new SKPaint { Color = SKColors.White.WithAlpha(alpha), IsAntialias = true, IsStroke = true, StrokeWidth = 2 * K }) g.DrawCircle(a, q, rim);
                bool light = 0.3 * Color.Red + 0.59 * Color.Green + 0.11 * Color.Blue > 170;
                Ui.Text(g, Number.ToString(), new SKRect(a.X - q, a.Y - q, a.X + q, a.Y + q), q * (Number > 9 ? 0.95f : 1.2f), (light ? SKColors.Black : SKColors.White).WithAlpha(alpha), true);
                break;
            case Tool.Emoji: int e = (int)Radius; ColorText.Draw(g, Text, P[0].X - e, P[0].Y - e, 2 * e, faded ? (byte)90 : (byte)255); break;
            case Tool.Text:
                if (Patch == null) break;
                using (var tp = new SKPaint { Color = SKColors.White.WithAlpha(alpha) }) g.DrawBitmap(Patch, P[0].X, P[0].Y, tp);
                break;
        }
    }
}

/// The blurred copies of a screenshot. Small cells would leave very large letters readable, so a bigger area gets bigger cells.
/// Each copy is made once, so moving the blur over the picture costs nothing.
class Blurs
{
    readonly SKBitmap from; readonly int cell; readonly Task<SKImage>[] made = new Task<SKImage>[5];
    public Blurs(SKBitmap from, float k) { this.from = from; cell = Math.Max(1, (int)(16 * k)); }
    /// Every next level has cells twice as big. Letters cannot be higher than the shorter side of the area.
    public static int Level(SKRectI area, int cell) { int n = 0; while (n < 4 && (cell << n) * 5 < Math.Min(area.Width, area.Height)) n++; return n; }
    /// Starts in the background.
    public Task<SKImage> Make(int level) => made[level] ??= Task.Run(() => Shape.Blur(from, cell << level));
    public SKImage For(SKRectI area) { int n = Level(area, cell); Make(Math.Min(4, n + 1)); return Make(n).Result; } // the next one in advance: the area may be growing
    public IEnumerable<Task<SKImage>> Made => made.Where(t => t != null);
}

/// Labels of the interface. Text typed by the user goes through TextPainter instead.
static class Ui
{
    static readonly SKTypeface normal = Pick(false), bold = Pick(true);
    static SKTypeface Pick(bool b)
    {
        var style = b ? SKFontStyle.Bold : SKFontStyle.Normal;
        foreach (var name in new[] { "SF Pro Text", "Helvetica Neue", "Inter", "Noto Sans", "Ubuntu", "Cantarell", "DejaVu Sans", "Segoe UI", null })
        {
            var t = name == null ? SKTypeface.Default : SKFontManager.Default.MatchFamily(name, style);
            if (t != null && t.ContainsGlyph('Ж') && t.ContainsGlyph('×')) return t;
        }
        return SKFontManager.Default.MatchCharacter(null, style, null, 'Ж') ?? SKTypeface.Default;
    }
    // Arabic, Hindi, Thai and similar letters change their form next to each other, and no font has the letters of all languages: Avalonia draws those texts.
    static readonly Dictionary<(string, bool), bool> hard = new(); static readonly Dictionary<(string, float, SKColor, bool), SKBitmap> ready = new();
    static bool Hard(string s, bool b)
    {
        if (hard.TryGetValue((s, b), out var h)) return h; if (hard.Count > 2000) hard.Clear();
        var f = b ? bold : normal; return hard[(s, b)] = s.Any(c => c is >= '\u0590' and < '\u1100' || !f.ContainsGlyph(c));
    }
    static SKBitmap Ready(string s, float size, SKColor c, bool b)
    {
        if (ready.TryGetValue((s, size, c, b), out var p)) return p; if (ready.Count > 300) ready.Clear(); // a picture can still be on its way to the screen, so it is not disposed here
        return ready[(s, size, c, b)] = TextPainter.Draw(s, size, c, b);
    }
    public static float Measure(string s, float size, bool b = false) { if (s != "" && Hard(s, b)) return TextPainter.Width(s, size, b); using var p = new SKPaint { Typeface = b ? bold : normal, TextSize = size }; return p.MeasureText(s); }

    /// Centered both ways, on whole pixels: only there letters are sharp.
    public static void Text(SKCanvas g, string s, SKRect r, float size, SKColor c, bool b = false)
    {
        if (s == "") return;
        if (Hard(s, b)) { var t = Ready(s, size, c.WithAlpha(255), b); using var q = new SKPaint { Color = SKColors.White.WithAlpha(c.Alpha) }; g.DrawBitmap(t, MathF.Round(r.MidX - t.Width / 2f), MathF.Round(r.MidY - t.Height / 2f), q); return; }
        using var p = new SKPaint { Typeface = b ? bold : normal, TextSize = size, Color = c, IsAntialias = true, SubpixelText = false };
        p.GetFontMetrics(out var m);
        g.DrawText(s, MathF.Round(r.MidX - p.MeasureText(s) / 2), MathF.Round(r.MidY + (m.CapHeight > 0 ? m.CapHeight : size * 0.7f) / 2), p);
    }
}

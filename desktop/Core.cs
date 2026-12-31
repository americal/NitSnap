using System.Diagnostics;
using System.Text.Json;
using SkiaSharp;

namespace NitSnap;

/// Interface language: English or Russian, picked from the system or from the menu.
static class L
{
    public static bool Russian;
    public static string T(string en, string ru) => Russian ? ru : en;
    public static void Use(string setting) => Russian = setting == "ru" || setting != "en" && System_() is "ru" or "be" or "uk" && setting != "en";

    static string System_()
    {
        try
        {
            string s = "";
            if (OperatingSystem.IsMacOS()) s = Sh.Run("/usr/bin/defaults", 3000, "read", "-g", "AppleLocale").Out;
            else foreach (var v in new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" }) if ((s = Environment.GetEnvironmentVariable(v) ?? "") != "") break;
            s = s.Trim().ToLowerInvariant();
            return s.Length >= 2 ? s[..2] : "en";
        }
        catch { return "en"; }
    }
}

/// Runs a small system tool and waits for it.
static class Sh
{
    public static (int Code, string Out, string Err) Run(string file, int ms, params string[] args)
    {
        var i = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) i.ArgumentList.Add(a);
        using var p = Process.Start(i);
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(ms)) { try { p.Kill(true); } catch { } throw new TimeoutException(Path.GetFileName(file) + " did not answer"); }
        return (p.ExitCode, o.Result, e.Result);
    }
    public static string Find(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(d => d != "").Select(d => Path.Combine(d, tool)).FirstOrDefault(File.Exists);
}

class Settings
{
    public string Hotkey { get; set; } = "";
    public string Language { get; set; } = "auto";
    public string SaveFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    public uint Color { get; set; } = 0xFFFF3B30;
    public int Thickness { get; set; } = 3;
    public bool KeepHistory { get; set; } = true;
    /// Languages for text recognition with Tesseract, up to three: more are slower and make more mistakes.
    public string[] TextLanguages { get; set; } = { "eng", "rus" };

    static readonly object gate = new();
    static string FilePath => Path.Combine(App.DataDir, "settings.json");
    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); } catch { return new(); }
    }
    public void Save()
    {
        try { lock (gate) { Directory.CreateDirectory(App.DataDir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this)); } }
        catch (Exception ex) { App.Log("settings: " + ex.Message); }
    }
}

enum Tool { None, Pencil, Line, Arrow, Rect, Marker, Text, Step, Blur, Eraser, Picker }

/// A drawn object. It never changes once it is in the list, so the undo history keeps lists only.
class Shape
{
    public Tool Tool; public SKColor Color; public int Width;
    public float K = 1;               // screen scale: 2 on a Retina display
    public List<SKPointI> P = new();
    public string Text = "";
    public int Number;                // step number
    public SKBitmap Patch;            // blurred part of the screenshot, or the ready text
    string patchKey;

    float Stroke => (Tool == Tool.Marker ? Width * 4 + 8 : Width) * K;
    float StepR => (11 + Width * 1.5f) * K;
    float FontSize => (12 + Width * 3) * K;

    public static SKRectI Norm(SKPointI a, SKPointI b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    /// Strong blur: large averaged cells plus random noise, which makes it hard to guess the text from the cells.
    public void MakePatch(SKBitmap shot)
    {
        Patch = null;
        var r = SKRectI.Intersect(Norm(P[0], P[^1]), new SKRectI(0, 0, shot.Width, shot.Height));
        if (r.Width < 2 || r.Height < 2) return;
        int cell = (int)(16 * K), w = (r.Width + cell - 1) / cell, h = (r.Height + cell - 1) / cell;
        using var small = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        var px = shot.GetPixelSpan(); int row = shot.RowBytes;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                long b = 0, g = 0, d = 0; int n = 0;
                int y0 = r.Top + y * cell, y1 = Math.Min(y0 + cell, r.Bottom), x0 = r.Left + x * cell, x1 = Math.Min(x0 + cell, r.Right);
                for (int j = y0; j < y1; j += 2)
                    for (int i = x0; i < x1; i += 2) { int o = j * row + i * 4; b += px[o]; g += px[o + 1]; d += px[o + 2]; n++; }
                byte V(long s) => (byte)Math.Clamp(s / n + noise, 0, 255);
                noise = Random.Shared.Next(-9, 10);
                small.SetPixel(x, y, new SKColor(V(d), V(g), V(b)));
            }
        var big = new SKBitmap(new SKImageInfo(r.Width, r.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(big); using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
        c.DrawBitmap(small, new SKRect(0, 0, w * cell, h * cell), paint); c.Flush();
        Patch = big;
    }
    long noise;

    public void MakeText(string shown)
    {
        string key = $"{shown}|{Width}|{Color}";
        if (key == patchKey) return;
        Patch = TextPainter.Draw(shown == "" ? " " : shown, FontSize, Color); patchKey = key;
    }
    public SKRect Box => Patch == null ? new SKRect(P[0].X, P[0].Y, P[0].X, P[0].Y) : new SKRect(P[0].X, P[0].Y, P[0].X + Patch.Width, P[0].Y + Patch.Height);

    /// Does a circle of radius r around p touch this object?
    public bool Hit(SKPointI p, float r)
    {
        if (Tool == Tool.Text) return SKRect.Inflate(Box, r, r).Contains(p.X, p.Y);
        if (Tool == Tool.Blur) return Norm(P[0], P[^1]).Contains(p.X, p.Y);
        if (Tool == Tool.Step) return Dist(p, P[0], P[0]) <= r + StepR;
        float lim = r + Stroke / 2;
        if (Tool == Tool.Rect)
        {
            SKPointI a = P[0], c = P[^1], b = new(c.X, a.Y), d = new(a.X, c.Y);
            return Dist(p, a, b) <= lim || Dist(p, b, c) <= lim || Dist(p, c, d) <= lim || Dist(p, d, a) <= lim;
        }
        if (P.Count == 1) return Dist(p, P[0], P[0]) <= lim;
        for (int i = 1; i < P.Count; i++) if (Dist(p, P[i - 1], P[i]) <= lim) return true;
        return false;
    }
    static double Dist(SKPointI p, SKPointI a, SKPointI b)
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
            case Tool.Rect: g.DrawRect(Norm(P[0], P[^1]), pen); break;
            case Tool.Blur:
                var box = Norm(P[0], P[^1]);
                if (Patch != null) g.DrawBitmap(Patch, box.Left, box.Top);
                if (faded) { using var veil = new SKPaint { Color = SKColors.White.WithAlpha(120) }; g.DrawRect(box, veil); }
                break;
            case Tool.Step:
                g.DrawCircle(a, StepR, fill);
                using (var rim = new SKPaint { Color = SKColors.White.WithAlpha(alpha), IsAntialias = true, IsStroke = true, StrokeWidth = 2 * K }) g.DrawCircle(a, StepR, rim);
                bool light = 0.3 * Color.Red + 0.59 * Color.Green + 0.11 * Color.Blue > 170;
                Ui.Text(g, Number.ToString(), new SKRect(a.X - StepR, a.Y - StepR, a.X + StepR, a.Y + StepR), StepR * (Number > 9 ? 0.95f : 1.2f), (light ? SKColors.Black : SKColors.White).WithAlpha(alpha), true);
                break;
            case Tool.Text:
                if (Patch == null) break;
                using (var tp = new SKPaint { Color = SKColors.White.WithAlpha(alpha) }) g.DrawBitmap(Patch, P[0].X, P[0].Y, tp);
                break;
        }
    }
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
    public static float Measure(string s, float size, bool b = false) { using var p = new SKPaint { Typeface = b ? bold : normal, TextSize = size }; return p.MeasureText(s); }

    /// Centered both ways.
    public static void Text(SKCanvas g, string s, SKRect r, float size, SKColor c, bool b = false)
    {
        using var p = new SKPaint { Typeface = b ? bold : normal, TextSize = size, Color = c, IsAntialias = true, SubpixelText = true };
        p.GetFontMetrics(out var m);
        g.DrawText(s, r.MidX - p.MeasureText(s) / 2, r.MidY + (m.CapHeight > 0 ? m.CapHeight : size * 0.7f) / 2, p);
    }
}

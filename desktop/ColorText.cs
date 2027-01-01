using SkiaSharp;

namespace NitSnap;

/// Draws one emoji in color. The fonts put emoji at different heights and widths, here each one fills the same square.
static class ColorText
{
    const int Most = 320; // the letters of color fonts are pictures of about 130 pixels, more would not be sharper
    static readonly SKTypeface face = Find(); static readonly Dictionary<(string, int), SKImage> ready = new(); static bool? works;

    static SKTypeface Find()
    {
        foreach (var name in new[] { "Apple Color Emoji", "Noto Color Emoji", "Twemoji", "Twitter Color Emoji", "JoyPixels", "Segoe UI Emoji" })
            if (SKFontManager.Default.MatchFamily(name) is { } t && t.FamilyName == name && t.ContainsGlyph(0x1F600)) return t;
        return SKFontManager.Default.MatchCharacter(null, SKFontStyle.Normal, new[] { "und-Zsye" }, 0x1F600);
    }
    /// There is a font with color emoji.
    public static bool Works
    {
        get
        {
            if (works is { } w) return w; using var b = SKBitmap.FromImage(Picture("😀", 32)); int colored = 0;
            for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) { var c = b.GetPixel(x, y); if (c.Alpha > 200 && c.Red > c.Blue + 60) colored++; }
            return (works = colored > 100).Value;
        }
    }

    public static void Draw(SKCanvas g, string text, int x, int y, int size, byte alpha = 255)
    {
        if (size < 1) return; using var p = new SKPaint { Color = SKColors.White.WithAlpha(alpha), FilterQuality = size > Most ? SKFilterQuality.High : SKFilterQuality.None }; g.DrawImage(Picture(text, Math.Min(size, Most)), SKRect.Create(x, y, size, size), p);
    }

    static SKImage Picture(string text, int size)
    {
        if (ready.TryGetValue((text, size), out var i)) return i;
        if (ready.Count > 150) { foreach (var old in ready.Values) old.Dispose(); ready.Clear(); } // what is on its way to the screen keeps its own hold on them
        string s = text.Replace("\uFE0F", ""); int code = char.ConvertToUtf32(s, 0); // the sign "in color" has no picture of its own
        var font = face != null && face.ContainsGlyph(code) ? face : SKFontManager.Default.MatchCharacter(code) ?? SKTypeface.Default;
        using var p = new SKPaint { Typeface = font, TextSize = size, IsAntialias = true, FilterQuality = SKFilterQuality.High, Color = SKColors.Black };
        // The first try shows how much place it takes, the second one fills the square.
        using var b = Capture.New(size * 3, size * 3); using (var g = new SKCanvas(b)) { g.Clear(); g.DrawText(s, size / 2f, size * 2, p); }
        var box = Inked(b); using var to = Capture.New(size, size);
        using (var g = new SKCanvas(to))
        {
            g.Clear();
            if (box.Width > 0)
            {
                float k = Math.Min(Math.Max(1, size - 2) / (float)Math.Max(box.Width, box.Height), 1.3f); p.TextSize = size * k; // a narrow sign stays smaller than a face
                float x = (size - box.Width * k) / 2 - (box.Left - size / 2f) * k, y = (size - box.Height * k) / 2 - (box.Top - size * 2) * k;
                if (font != face) { using var rim = p.Clone(); rim.IsStroke = true; rim.StrokeWidth = Math.Max(1, size / 12f); rim.Color = SKColors.White; g.DrawText(s, x, y, rim); } // black and white: seen on any picture
                g.DrawText(s, x, y, p);
            }
        }
        to.SetImmutable(); return ready[(text, size)] = SKImage.FromBitmap(to);
    }
    static unsafe SKRectI Inked(SKBitmap b)
    {
        int l = b.Width, t = b.Height, r = 0, d = 0; var p = (uint*)b.GetPixels();
        for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (p[y * b.RowBytes / 4 + x] >> 24 > 20) { l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x + 1); d = Math.Max(d, y + 1); }
        return r == 0 ? SKRectI.Empty : new(l, t, r, d);
    }
}

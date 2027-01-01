using System;
using System.Globalization;
using System.Linq;

namespace NitSnap;

/// The color of buttons, frames and switches: ready ones and one of the person's own. A color is 0xRRGGBB. Shared by all versions of the program.
static class Accents
{
    public const string Own = "own";
    public static readonly (string Id, int Color, Func<string> Name)[] All =
    {
        ("blue", 0x4C8DFF, () => L.T("Blue", "Синий")), ("green", 0x3D9F77, () => L.T("Green", "Зелёный")), ("red", 0xDB6262, () => L.T("Red", "Красный")), ("purple", 0x9579E0, () => L.T("Purple", "Фиолетовый")),
        ("pink", 0xD9699F, () => L.T("Pink", "Розовый")), ("orange", 0xD07C3C, () => L.T("Orange", "Оранжевый")), ("gray", 0x7F8A9A, () => L.T("Gray", "Серый")),
    };
    /// The chosen color. What cannot be read is the blue one.
    public static int Of(string id, string own) => id == Own && Parse(own) is { } c ? c : All.FirstOrDefault(a => a.Id == id) is { Id: not null } a ? a.Color : All[0].Color;
    /// "#4C8DFF", "4c8dff" or "#48F", null for everything else.
    public static int? Parse(string s)
    {
        s = (s ?? "").Trim().TrimStart('#'); if (s.Length == 3) s = string.Concat(s.Select(c => new string(c, 2)));
        return s.Length == 6 && int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) ? v : null;
    }
    public static string Text(int c) => "#" + c.ToString("X6");

    static double Light(int c)
    {
        double Part(int shift) { double v = (c >> shift & 255) / 255.0; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
        return .2126 * Part(16) + .7152 * Part(8) + .0722 * Part(0);
    }
    /// From 1 (the same) to 21 (black and white).
    public static double Contrast(int a, int b) { double x = Light(a) + .05, y = Light(b) + .05; return Math.Max(x, y) / Math.Min(x, y); }
    public static int Mix(int a, int b, double part)
    {
        int Part(int shift) => (int)Math.Round((a >> shift & 255) * (1 - part) + (b >> shift & 255) * part) << shift; return Part(16) | Part(8) | Part(0);
    }
    /// Text and signs on the color: white, and dark on a pale one.
    public static int On(int c) => Contrast(c, 0xFFFFFF) >= 2.6 ? 0xFFFFFF : 0x1B1C1F;
    /// A color that would vanish on the background gets lighter or darker until it is seen.
    public static int Seen(int c, int back)
    {
        int to = Light(back) < .5 ? 0xFFFFFF : 0; for (int i = 0; i < 40 && Contrast(c, back) < 2.2; i++) c = Mix(c, to, .06); return c;
    }

    /// Hue, saturation and brightness, each from 0 to 1.
    public static int FromHsv(double h, double s, double v)
    {
        int Part(int n) { double k = (n + h * 6) % 6; return (int)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))))); }
        return Part(5) << 16 | Part(3) << 8 | Part(1);
    }
    public static (double H, double S, double V) ToHsv(int c)
    {
        double r = (c >> 16 & 255) / 255.0, g = (c >> 8 & 255) / 255.0, b = (c & 255) / 255.0, v = Math.Max(r, Math.Max(g, b)), d = v - Math.Min(r, Math.Min(g, b));
        double h = d == 0 ? 0 : v == r ? (g - b) / d : v == g ? 2 + (b - r) / d : 4 + (r - g) / d; return ((h + 6) % 6 / 6, v == 0 ? 0 : d / v, v);
    }
}

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace NitSnap;

/// NitSnap.exe --docs DIR en|ru   draws the README pictures. The "desktop" in them is painted here, so no real screen gets in.
static class Docs
{
    const int W = 1600, H = 900;
    static readonly Rectangle Off = new(-9000, -9000, W, H);

    public static int Make(string dir, string lang)
    {
        SelfTest.Active = true; Program.Settings = new Settings(); L.Use(lang);
        Directory.CreateDirectory(dir);
        void Save(Bitmap b, string n) { using (b) b.Save(Path.Combine(dir, n + ".png"), ImageFormat.Png); }
        void Shot(string name, Rectangle crop, Action<Driver> act, List<Rectangle> windows = null)
        {
            using var f = new Overlay(Off, Scene(), windows);
            var d = new Driver(f); act(d);
            using var all = d.Snap(); Save(all.Clone(crop, PixelFormat.Format24bppRgb), name);
            f.Close();
        }
        var full = new Rectangle(0, 0, W, H);

        Shot("hero", full, d =>
        {
            d.Drag(330, 150, 1270, 700);
            d.Tool(Tool.Marker); Color(d, 2); d.Drag(388, 280, 540, 280);
            d.Tool(Tool.Arrow); Color(d, 0); Wide(d, 2); d.Drag(1005, 256, 896, 348);
            d.Tool(Tool.Text); d.Click(new Point(1020, 245)); d.Type(L.T("Record week!", "Рекорд недели!")); d.Click(new Point(1200, 640));
            d.Tool(Tool.Rect); d.Drag(830, 356, 888, 626);
            d.Tool(Tool.Step); Color(d, 4); d.Click(new Point(384, 372)); d.Click(new Point(384, 420)); d.Click(new Point(384, 468));
            d.Key(Keys.D9); d.Drag(982, 564, 1224, 596); d.Tool(Tool.Arrow); Color(d, 0);
        });
        Shot("window", full, d => d.Move(new Point(700, 440)), new() { new(250, 80, 1100, 690) });
        Shot("spotlight", new Rectangle(310, 100, 980, 740), d =>
        {
            d.Drag(330, 150, 1270, 700); d.Key(Keys.S); d.Drag(832, 346, 888, 630); d.Tool(Tool.Arrow); Color(d, 1); Wide(d, 2); d.Drag(1040, 250, 908, 350); d.Key(Keys.S);
        });
        Shot("blur", new Rectangle(930, 330, 560, 420), d =>
        {
            d.Drag(950, 380, 1240, 640);
            d.Key(Keys.D9); d.Drag(982, 484, 1224, 516); d.Drag(982, 564, 1224, 596);
        });
        Shot("shapes", new Rectangle(350, 310, 940, 530), d =>
        {
            d.Drag(330, 150, 1270, 700); d.Key(Keys.D5); var all = Figures.All;
            void Put(Figure f, int color, int x1, int y1, int x2, int y2) { for (int i = 0; i < all.Length && d.F.Own.Kind != f; i++) d.Key(Keys.D5); Color(d, color); d.Drag(x1, y1, x2, y2); }
            Put(Figure.Ellipse, 0, 838, 346, 884, 606); Put(Figure.Round, 4, 372, 350, 540, 440); Put(Figure.Star, 1, 690, 330, 770, 406); Put(Figure.Triangle, 3, 590, 380, 660, 442); Put(Figure.Diamond, 5, 960, 400, 1230, 446); Put(Figure.Ellipse, 0, 972, 560, 1160, 604);
        });
        Shot("emoji", new Rectangle(350, 310, 940, 545), d =>
        {
            d.Drag(330, 150, 1270, 700); d.Key(Keys.E);
            void Put(string s, int x, int y) { d.Click(d.F.CenterOf(s)); d.Click(new Point(x, y)); }
            Put("👍", 384, 374); Put("👀", 384, 470); Put("😍", 384, 566); Wide(d, 4); Put("🚀", 756, 410); Put("🔥", 860, 352);
        });
        Shot("picker", new Rectangle(560, 250, 560, 420), d => { d.Drag(330, 150, 1270, 700); d.Key(Keys.I); d.Move(new Point(744, 500)); });
        Shot("eraser", new Rectangle(560, 250, 560, 420), d =>
        {
            d.Drag(330, 150, 1270, 700); d.Tool(Tool.Pencil); Wide(d, 3); d.Drag(600, 330, 860, 340, 14); Color(d, 4); d.Drag(600, 420, 860, 430, 14);
            d.Key(Keys.D0); d.Move(new Point(730, 335));
        });

        using (var t = new TextWindow(L.T("NitSnap reads text from pictures.\r\nOrder 4512, total 249.90\r\nWorks offline.", "NitSnap читает текст с картинок.\r\nЗаказ 4512, сумма 249,90\r\nРаботает без интернета."), true) { ClientSize = new Size(560, 260) })
            Save(Framed(t, 620, 360), "text");
        Keymap.Set("pencil", "P", out _); Keymap.Set("save", "F2", out _); Keymap.Set("history", "", out _);
        using (var k = new KeysWindow(null)) { k.Shown += (_, _) => k.Boxes["marker"].Box.Hear(); Save(Framed(k, 860, 670), "keys"); }
        Program.Settings = new Settings();
        using (var f = new Overlay(Off, Scene()))
        {
            var d = new Driver(f); var files = new List<string>();
            string tmp = Path.Combine(Path.GetTempPath(), "nitsnap-docs-" + lang); Directory.CreateDirectory(tmp);
            var parts = new[] { new Rectangle(330, 150, 940, 550), new Rectangle(360, 330, 300, 170), new Rectangle(560, 320, 380, 250), new Rectangle(950, 380, 290, 260), new Rectangle(0, 0, W, H), new Rectangle(330, 150, 940, 170) };
            using (var s = Scene()) for (int i = 0; i < parts.Length; i++) { string p = Path.Combine(tmp, i + ".png"); using var c = s.Clone(parts[i], PixelFormat.Format24bppRgb); c.Save(p, ImageFormat.Png); files.Add(p); }
            using (var h = new HistoryWindow((_, _) => { }, () => files.ToArray()) { ClientSize = new Size(770, 480) }) Save(Framed(h, 850, 590), "history");
            Directory.Delete(tmp, true); f.Close();
        }
        Save(Hdr(), "hdr");
        return 0;
    }

    static void Color(Driver d, int i) => d.Click(d.F.Swatch(i));
    static void Wide(Driver d, int steps) { for (int i = 0; i < steps; i++) Driver.Send(d.F.Handle, 0x20A, 120 << 16, 0, 0); }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static void Fill(Graphics g, RectangleF r, float rad, Color c) { using var p = Round(r, rad); using var b = new SolidBrush(c); g.FillPath(b, p); }
    static void Shadow(Graphics g, RectangleF r, float rad) { for (int i = 14; i > 0; i -= 2) Fill(g, new RectangleF(r.X - i, r.Y - i + 8, r.Width + 2 * i, r.Height + 2 * i), rad + i, System.Drawing.Color.FromArgb(12, 0, 0, 0)); }
    static void Str(Graphics g, string s, float px, Color c, float x, float y, bool bold = false)
    {
        using var f = new Font("Segoe UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); using var b = new SolidBrush(c);
        g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
    }
    static Color C(int rgb) => System.Drawing.Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);

    static void Wallpaper(Graphics g, int w, int h)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), C(0x1B2A5B), C(0xF29E6D), 90f))
        {
            sky.InterpolationColors = new ColorBlend { Colors = new[] { C(0x16224D), C(0x5B4B8A), C(0xD9778A), C(0xF7B27A) }, Positions = new[] { 0f, .45f, .75f, 1f } };
            g.FillRectangle(sky, 0, 0, w, h);
        }
        using (var sun = new SolidBrush(System.Drawing.Color.FromArgb(230, 255, 226, 170))) g.FillEllipse(sun, w * .78f, h * .56f, h * .16f, h * .16f);
        for (int k = 0; k < 3; k++)
        {
            var pts = new List<PointF> { new(0, h) };
            for (int x = 0; x <= w; x += 20) pts.Add(new(x, (float)(h * (.72 + k * .09) + Math.Sin(x / (170.0 - k * 30) + k * 2) * h * .045 + Math.Sin(x / 61.0 + k) * h * .012)));
            pts.Add(new(w, h));
            using var b = new SolidBrush(C(new[] { 0x4A3F78, 0x33305F, 0x1E2145 }[k])); g.FillPolygon(b, pts.ToArray());
        }
    }

    /// A made-up desktop with a made-up dashboard.
    static Bitmap Scene()
    {
        var bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Wallpaper(g, W, H);
        var win = new RectangleF(250, 80, 1100, 690);
        Shadow(g, win, 12); Fill(g, win, 12, C(0xF6F8FC)); Fill(g, new RectangleF(250, 80, 1100, 60), 12, C(0xE6EAF3)); using (var b = new SolidBrush(C(0xF6F8FC))) g.FillRectangle(b, 250, 128, 1100, 20);
        int[] dots = { 0xFF5F57, 0xFEBC2E, 0x28C840 };
        for (int i = 0; i < 3; i++) Fill(g, new RectangleF(272 + i * 22, 98, 13, 13), 6, C(dots[i]));
        Fill(g, new RectangleF(480, 91, 640, 27), 13, C(0xFFFFFF)); Str(g, "demo.example.com/dashboard", 14, C(0x7A8296), 500, 95);

        Str(g, L.T("Northwind Coffee", "Кофейня «Север»"), 28, C(0x1E2743), 364, 172, true);
        Str(g, L.T("Weekly report, demo data", "Отчёт за неделю, демонстрационные данные"), 15, C(0x7A8296), 366, 210);
        Fill(g, new RectangleF(350, 246, 600, 62), 10, C(0xFFFFFF));
        Str(g, L.T("Revenue: $12,480", "Выручка: 312 480 ₽"), 20, C(0x1E2743), 382, 264, true); Str(g, "+18%", 20, C(0x12A150), 860, 264, true);

        Fill(g, new RectangleF(350, 322, 200, 320), 10, C(0xFFFFFF));
        string[] rows = { L.T("Espresso", "Эспрессо"), L.T("Cappuccino", "Капучино"), L.T("Flat white", "Флэт уайт"), L.T("Filter", "Фильтр"), L.T("Matcha", "Матча") };
        for (int i = 0; i < rows.Length; i++) { Str(g, rows[i], 16, C(0x3A4360), 410, 362 + i * 48); using var p = new Pen(C(0xE8ECF4)); g.DrawLine(p, 366, 396 + i * 48, 534, 396 + i * 48); }

        Fill(g, new RectangleF(566, 322, 384, 320), 10, C(0xFFFFFF));
        double[] v = { .38, .52, .45, .63, .58, .95, .71 }; int[] col = { 0x4C8DFF, 0x17A2B8, 0x7C5CFF, 0xFF8A3D, 0x2EB872, 0xFF4D6D, 0x4C8DFF };
        string[] days = L.Id == "ru" ? new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" } : new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        for (int i = 0; i < 7; i++) { float h = (float)(230 * v[i]), x = 592 + i * 50; Fill(g, new RectangleF(x, 590 - h, 34, h), 6, C(col[i])); Str(g, days[i], 13, C(0x7A8296), x + 4, 602); }

        Fill(g, new RectangleF(966, 322, 280, 320), 10, C(0xFFFFFF));
        Str(g, L.T("Your account", "Ваш аккаунт"), 19, C(0x1E2743), 986, 402, true);
        void Field(string name, string val, int y) { Str(g, name, 13, C(0x7A8296), 986, y); Fill(g, new RectangleF(980, y + 22, 246, 36), 7, C(0xEEF2F9)); Str(g, val, 16, C(0x1E2743), 992, y + 30); }
        Field(L.T("Email", "Почта"), "anna@example.com", 460); Field(L.T("Card", "Карта"), "0000 1111 2222 3333", 540);
        return bmp;
    }

    /// The client area of a window in a simple frame on the wallpaper.
    static Bitmap Framed(Form f, int w, int h)
    {
        f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-9000, -9000); f.Show(); Driver.Pump(f is HistoryWindow ? 1500 : 300);
        using var all = Driver.Snap(f);
        var o = f.PointToScreen(Point.Empty); var cr = new Rectangle(o.X - f.Left, o.Y - f.Top, f.ClientSize.Width, f.ClientSize.Height);
        var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        Wallpaper(g, w, h);
        var r = new RectangleF((w - cr.Width) / 2, (h - cr.Height - 36) / 2, cr.Width, cr.Height + 36);
        Shadow(g, r, 10); Fill(g, r, 10, Theme.Back); Str(g, f.Text, 14, Theme.Ink, r.X + 16, r.Y + 9); Str(g, "✕", 14, Theme.Ink, r.Right - 28, r.Y + 9);
        g.DrawImage(all, new Rectangle((int)r.X, (int)r.Y + 36, cr.Width, cr.Height - 8), new Rectangle(cr.X, cr.Y, cr.Width, cr.Height - 8), GraphicsUnit.Pixel);
        return bmp;
    }

    /// What reading an HDR frame without the SDR white level does (240 nits taken for 80), next to the right colors.
    static Bitmap Hdr()
    {
        using var s = Scene(); var src = new Rectangle(560, 250, 520, 400);
        var bmp = new Bitmap(1080, 470, PixelFormat.Format24bppRgb);
        using var good = s.Clone(src, PixelFormat.Format32bppArgb); using var bad = (Bitmap)good.Clone();
        byte Lift(byte c) { double v = c / 255.0; v = v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); v = Math.Min(1, v * 3); return (byte)(255 * (v <= .0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - .055) + .5); }
        for (int y = 0; y < bad.Height; y++) for (int x = 0; x < bad.Width; x++) { var c = bad.GetPixel(x, y); bad.SetPixel(x, y, System.Drawing.Color.FromArgb(Lift(c.R), Lift(c.G), Lift(c.B))); }
        using var g = Graphics.FromImage(bmp); g.Clear(Theme.Back); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.DrawImage(bad, 10, 60, 520, 400); g.DrawImage(good, 550, 60, 520, 400);
        Str(g, L.T("Blown-out HDR screenshot", "Пересвеченный HDR-снимок"), 22, Theme.Ink, 16, 18, true); Str(g, "NitSnap", 22, Theme.Accent, 556, 18, true);
        return bmp;
    }
}

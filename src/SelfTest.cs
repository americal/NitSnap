using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace NitSnap;

/// Drives the screenshot window without the real mouse. The window can stay off the screen.
class Driver
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    public readonly Overlay F;
    public Driver(Overlay f) { F = f; f.Show(); Pump(150); }

    public static void Pump(int ms) { var t = Stopwatch.StartNew(); do { Application.DoEvents(); Thread.Sleep(5); } while (t.ElapsedMilliseconds < ms); }
    public static void Send(IntPtr h, int msg, int w, int x, int y) { SendMessage(h, msg, (IntPtr)w, (IntPtr)((y << 16) | (x & 0xFFFF))); Application.DoEvents(); }
    void M(int msg, Point p, int w = 0) => Send(F.Handle, msg, w, p.X, p.Y);

    public void Move(Point p) => M(0x200, p);
    public void Click(Point p) { M(0x200, p); M(0x201, p, 1); M(0x202, p); }
    public void Drag(int x1, int y1, int x2, int y2, int wave = 0)
    {
        M(0x201, new Point(x1, y1), 1);
        for (int i = 1; i <= 24; i++)
            M(0x200, new Point(x1 + (x2 - x1) * i / 24, y1 + (y2 - y1) * i / 24 + (int)(wave * Math.Sin(i * Math.PI / 6))), 1);
        M(0x202, new Point(x2, y2));
    }
    public void Tool(Tool t) => Click(F.Center("tool", t));
    public void Type(string s) { foreach (char c in s) SendMessage(F.Handle, 0x102, (IntPtr)c, IntPtr.Zero); Application.DoEvents(); }
    public void Key(Keys k)
    {
        typeof(Overlay).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(F, new object[] { new KeyEventArgs(k) });
        Application.DoEvents();
    }
    public Bitmap Snap() => Snap(F);
    public static Bitmap Snap(Control c) { var b = new Bitmap(c.Width, c.Height); c.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); return b; }
}

/// NitSnap.exe --selftest DIR   colors on every monitor (shows a test pattern for a moment) and the window test
/// NitSnap.exe --uitest DIR     the window test only, off the screen
static class SelfTest
{
    public static bool Active;

    public static int Run(string dir, bool colors)
    {
        Active = true;
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        bool ok = true;
        try
        {
            if (colors) foreach (var s in Screen.AllScreens) ok &= Colors(s, log);
            ok &= Ui(dir, log);
        }
        catch (Exception ex) { ok = false; log.AppendLine(ex.ToString()); }
        log.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
        File.WriteAllText(Path.Combine(dir, "report.txt"), log.ToString());
        return ok ? 0 : 1;
    }

    static bool Colors(Screen s, StringBuilder log)
    {
        const int cell = 24, cols = 16, rows = 8;
        var expect = new Color[cols * rows];
        var rnd = new Random(1);
        for (int i = 0; i < expect.Length; i++)
        {
            int v = Math.Min(255, i * 255 / 63);
            expect[i] = i < 64 ? Color.FromArgb(v, v, v) : Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256));
        }
        using var pat = new Bitmap(cell * cols, cell * rows, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(pat))
            for (int i = 0; i < expect.Length; i++) { using var b = new SolidBrush(expect[i]); g.FillRectangle(b, i % cols * cell, i / cols * cell, cell, cell); }
        var at = new Point(s.Bounds.X + 100, s.Bounds.Y + 100);
        using var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false, TopMost = true };
        f.Paint += (_, e) => e.Graphics.DrawImage(pat, new Rectangle(0, 0, pat.Width, pat.Height), new Rectangle(0, 0, pat.Width, pat.Height), GraphicsUnit.Pixel);
        f.Bounds = new Rectangle(at, pat.Size);
        f.Show(); f.Bounds = new Rectangle(at, pat.Size);
        Driver.Pump(700);
        var sw = Stopwatch.StartNew();
        using var shot = Capture.Take(s);
        long ms = sw.ElapsedMilliseconds;
        f.Close();
        int max = 0;
        for (int i = 0; i < expect.Length; i++)
        {
            var c = shot.GetPixel(100 + i % cols * cell + cell / 2, 100 + i / cols * cell + cell / 2);
            max = Math.Max(max, Math.Max(Math.Abs(c.R - expect[i].R), Math.Max(Math.Abs(c.G - expect[i].G), Math.Abs(c.B - expect[i].B))));
        }
        log.AppendLine($"{s.DeviceName} {s.Bounds} [{Capture.LastInfo}] error={Capture.LastError ?? "-"} {ms} ms; largest color error {max}");
        return Capture.LastError == null && max <= 2 && shot.Size == s.Bounds.Size;
    }

    static bool Ui(string dir, StringBuilder log)
    {
        const int W = 1920, H = 1080;
        var bg = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bg))
        {
            g.Clear(Color.FromArgb(214, 224, 238));
            using var font = new Font("Segoe UI", 18, GraphicsUnit.Pixel);
            for (int y = 20; y < H; y += 60) g.DrawString("Sample line of text", font, Brushes.DimGray, 60 + y % 7 * 90, y);
        }
        bool ok = true;
        void Expect(string what, object got, object want) { bool same = Equals(got, want); ok &= same; log.AppendLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $" (expected {want})")}"); }

        using var f = new Overlay(new Rectangle(-9000, -9000, W, H), bg);
        var d = new Driver(f);
        Expect("window size", f.Size, new Size(W, H));
        d.Drag(500, 250, 1300, 700);
        d.Tool(Tool.Pencil); d.Drag(540, 300, 700, 360, 6);
        d.Tool(Tool.Line); d.Drag(740, 300, 880, 360);
        d.Tool(Tool.Arrow); d.Drag(1050, 380, 940, 300);
        d.Tool(Tool.Rect); d.Drag(1080, 290, 1260, 380);
        d.Tool(Tool.Marker); d.Drag(540, 450, 800, 450);
        d.Tool(Tool.Text); d.Click(new Point(560, 560)); d.Type("Hello 123"); d.Click(new Point(1200, 600));
        Expect("drawn", f.ShapeCount, 6);
        d.Key(Keys.D0); d.Drag(810, 270, 810, 400);
        Expect("eraser removes the line", f.ShapeCount, 5);
        d.Click(new Point(600, 560));
        Expect("eraser removes the text", f.ShapeCount, 4);
        d.Click(new Point(1170, 335));
        Expect("a click inside a rectangle keeps it", f.ShapeCount, 4);
        d.Key(Keys.Control | Keys.Z); d.Key(Keys.Control | Keys.Z);
        Expect("undo twice", f.ShapeCount, 6);
        d.Click(f.Center("redo"));
        Expect("redo", f.ShapeCount, 5);
        using (var r = f.Result()) Expect("result size", r.Size, new Size(800, 450));
        d.Key(Keys.D8); d.Click(new Point(960, 480)); d.Click(new Point(1010, 480)); d.Click(new Point(1060, 480));
        d.Key(Keys.D9); d.Drag(505, 500, 700, 530);
        Expect("steps and blur", f.ShapeCount, 9);
        using (var s = d.Snap()) s.Save(Path.Combine(dir, "overlay.png"), ImageFormat.Png);
        d.Key(Keys.I); d.Click(new Point(1080, 300)); d.Key(Keys.I);
        for (int i = 0; i < 11; i++) d.Key(Keys.Control | Keys.Z);
        Expect("everything undone", f.ShapeCount, 0);
        d.Key(Keys.Escape);
        Expect("Esc closes", f.Visible, false);

        using (var page = new Bitmap(700, 160))
        {
            using (var g = Graphics.FromImage(page))
            {
                g.Clear(Color.White); using var font = new Font("Segoe UI", 15, GraphicsUnit.Pixel);
                g.DrawString("Copy the selected area, price 249.90\nMail: user@example.com, order 4512", font, Brushes.Black, 20, 20);
            }
            var task = Task.Run(() => Ocr.Read(page)); while (!task.IsCompleted) Driver.Pump(20);
            log.AppendLine("text recognition:\r\n" + task.Result);
            ok &= task.Result.Contains("selected area") && task.Result.Contains("249.90");
        }
        using (var pw = new PinWindow(new Bitmap(500, 300), new Point(-9000, -9000)))
        {
            pw.Show(); Driver.Send(pw.Handle, 0x20A, 120 << 16, 0, 0);
            Expect("the wheel enlarges a pinned shot", pw.Width, 550);
        }
        return ok;
    }
}

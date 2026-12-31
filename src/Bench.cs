using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace NitSnap;

/// NitSnap.exe --bench DIR   how long one frame takes while the mouse moves. Paints into memory, nothing appears on the screen.
static class Bench
{
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);

    public static int Run(string dir, bool light = false)
    {
        SelfTest.Active = true; Program.Settings = new Settings { LightMode = light ? "on" : "off" }; Directory.CreateDirectory(dir); var log = new StringBuilder();
        foreach (var size in new[] { new Size(1920, 1080), new Size(2560, 1440), new Size(3840, 2160) }) One(size, dir, log);
        File.WriteAllText(Path.Combine(dir, "bench.txt"), log.ToString()); return 0;
    }

    static void One(Size z, string dir, StringBuilder log)
    {
        var bg = new Bitmap(z.Width, z.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bg)) { g.Clear(Color.SteelBlue); using var f0 = new Font("Segoe UI", 16); for (int y = 0; y < z.Height; y += 40) g.DrawString("Sample line of text for the blur", f0, Brushes.White, y % 300, y); }
        IntPtr Mem() { using var b = new Bitmap(z.Width, z.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); var dc = CreateCompatibleDC(IntPtr.Zero); SelectObject(dc, b.GetHbitmap()); return dc; }
        IntPtr screen = Mem(), buffer = Mem();
        var sw = Stopwatch.StartNew(); using var f = new Overlay(new Rectangle(-9000, -9000, z.Width, z.Height), bg); double made = sw.Elapsed.TotalMilliseconds;
        var any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var now = typeof(Overlay).GetMethod("PaintNow", any); var old = typeof(Overlay).GetMethod("OnPaint", any);
        void Frame()
        {
            if (now != null) { now.Invoke(f, new object[] { screen }); return; }
            using (var g = Graphics.FromHdc(buffer)) old.Invoke(f, new object[] { new PaintEventArgs(g, new Rectangle(Point.Empty, z)) });
            BitBlt(screen, 0, 0, z.Width, z.Height, buffer, 0, 0, 0xCC0020); // the second copy of double buffering
        }
        Frame(); log.AppendLine($"{z.Width}x{z.Height}: window ready in {made:0.0} ms");
        var d = new Driver(f);
        void Test(string what, int x1, int y1, int x2, int y2, int n = 240, int wave = 0, bool press = true)
        {
            Point At(int i) => new(x1 + (x2 - x1) * i / n, y1 + (y2 - y1) * i / n + (int)(wave * Math.Sin(i * .2)));
            if (press) Driver.Send(f.Handle, 0x201, 1, x1, y1);
            var t = new List<double>(); var limit = Stopwatch.StartNew();
            for (int i = 1; i <= n && limit.ElapsedMilliseconds < 1500; i++)
            {
                var p = At(i); sw.Restart(); Driver.Send(f.Handle, 0x200, press ? 1 : 0, p.X, p.Y); Frame(); t.Add(sw.Elapsed.TotalMilliseconds);
            }
            if (press) Driver.Send(f.Handle, 0x202, 0, x2, y2);
            t.Sort(); log.AppendLine($"  {what,-26} median {t[t.Count / 2],6:0.00} ms   slowest 5 % from {t[t.Count * 95 / 100],6:0.00} ms   {(t[t.Count * 95 / 100] <= 1000 / 240.0 ? "240 Hz" : t[t.Count * 95 / 100] <= 1000 / 144.0 ? "144 Hz" : t[t.Count * 95 / 100] <= 1000 / 60.0 ? "60 Hz" : "SLOW")}");
        }
        int W = z.Width, H = z.Height;
        Test("select", W / 10, H / 10, W * 8 / 10, H * 7 / 10);
        Test("move the frame", W / 2, H / 2, W / 2 + 150, H / 2 + 60);
        Test("resize the frame", W * 8 / 10 + 150, H * 7 / 10 + 60, W * 7 / 10, H * 7 / 10);
        d.Tool(Tool.Pencil); Frame();
        Test("pencil, long line", W * 3 / 10, H * 3 / 10, W * 6 / 10, H * 6 / 10, 3000, 60);
        d.Tool(Tool.Marker); Frame(); Test("marker", W * 3 / 10, H * 4 / 10, W * 6 / 10, H * 4 / 10, 600, 30);
        d.Tool(Tool.Arrow); Frame(); Test("arrow", W * 3 / 10, H * 5 / 10, W * 6 / 10, H * 3 / 10);
        d.Tool(Tool.Blur); Frame(); Test("blur", W * 3 / 10, H * 25 / 100, W * 65 / 100, H * 6 / 10);
        d.Tool(Tool.Eraser); Frame(); Test("eraser over the picture", W * 7 / 20, H * 5 / 10, W * 6 / 10, H * 62 / 100, press: false);
        d.Key(Keys.I); Frame(); Test("color picker", W * 3 / 10, H * 3 / 10, W * 6 / 10, H * 6 / 10, press: false);
        var a = f.Center("tool", Tool.None); var c = f.Center("copy"); Test("over the buttons", a.X, a.Y, c.X, c.Y, press: false);
        d.Snap().Save(Path.Combine(dir, $"bench-{z.Width}.png")); f.Close();
    }
}
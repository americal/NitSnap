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

    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

    [DllImport("user32.dll", EntryPoint = "GetMessageW")] static extern int GetMessage(out Message m, IntPtr h, int from, int to);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(ref Message m);

    /// NitSnap.exe --smooth DIR   shows the window on every monitor and moves in it like a 1000 Hz mouse.
    /// Counts how many pictures the desktop put on the screen and how many of them were new.
    public static int Smooth(string dir, bool light = false)
    {
        SelfTest.Active = true; Program.Settings = new Settings { LightMode = light ? "on" : "off" }; Directory.CreateDirectory(dir); var log = new StringBuilder();
        foreach (var s in Screen.AllScreens)
        {
            log.AppendLine($"{s.DeviceName} {s.Bounds.Width}x{s.Bounds.Height}, {Overlay.Refresh_(s.Bounds):0} Hz");
            for (int i = 0; i < 3; i++) { var c = Stopwatch.StartNew(); using (Capture.Take(s)) { } log.AppendLine($"  taking the shot: {c.ElapsedMilliseconds} ms"); }
            var ready = Stopwatch.StartNew(); using var f = new Overlay(s.Bounds, Capture.Take(s)); var d = new Driver(f); log.AppendLine($"  shot and window: {ready.ElapsedMilliseconds - 150} ms");
            int W = s.Bounds.Width, H = s.Bounds.Height;
            void Test(string what, Func<double, Point> path, bool press = true)
            {
                var marks = new List<(double T, int Painted)>(); bool end = false; var clock = new Stopwatch(); var a = path(0);
                if (press) Driver.Send(f.Handle, 0x201, 1, a.X, a.Y);
                IntPtr h = f.Handle; clock.Start();
                var watch = new Thread(() => { while (!Volatile.Read(ref end)) { DwmFlush(); marks.Add((clock.Elapsed.TotalMilliseconds, f.Painted)); } }) { Priority = ThreadPriority.Highest };
                var hand = new Thread(() =>
                {
                    for (int i = 1; i <= 1000; i++)
                    {
                        while (clock.Elapsed.TotalMilliseconds < i) Thread.SpinWait(50);
                        var p = path(i / 1000.0); PostMessage(h, 0x200, (IntPtr)(press ? 1 : 0), (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)));
                    }
                    f.BeginInvoke(new Action(() => end = true));
                });
                watch.Start(); hand.Start(); while (!end && GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m); double total = clock.Elapsed.TotalMilliseconds; watch.Join(); hand.Join();
                var last = path(1); if (press) Driver.Send(f.Handle, 0x202, 0, last.X, last.Y);
                int shown = 0, fresh = 0; double gap = 0, since = marks[0].T; // the longest time without a new picture
                for (int i = 1; i < marks.Count; i++) { shown++; if (marks[i].Painted != marks[i - 1].Painted) { fresh++; gap = Math.Max(gap, marks[i].T - since); since = marks[i].T; } }
                log.AppendLine($"  {what,-18} {shown * 1000 / total,4:0} pictures a second on the screen, new ones {fresh * 100.0 / Math.Max(1, shown),3:0} %, painted {(marks[marks.Count - 1].Painted - marks[0].Painted) * 1000 / total,4:0} a second, longest pause {gap,5:0.0} ms, all done after {total:0} ms of 1000");
            }
            Point Wave(double t, int amount) => new((int)(W * (.25 + .4 * t)), (int)(H * .4 + amount * Math.Sin(t * 40)));
            Test("select", t => new Point((int)(W * (.1 + .7 * t)), (int)(H * (.1 + .6 * t))));
            Test("move the frame", t => new Point(W / 2 + (int)(W * .08 * Math.Sin(t * 12)), H / 2 + (int)(H * .08 * Math.Cos(t * 12))));
            d.Tool(Tool.Pencil); Test("pencil", t => Wave(t, H / 12));
            d.Tool(Tool.Arrow); Test("arrow", t => new Point((int)(W * (.3 + .3 * t)), (int)(H * (.5 - .2 * t))));
            d.Tool(Tool.Blur); Driver.Pump(300); Test("blur", t => new Point((int)(W * (.3 + .3 * t)), (int)(H * (.3 + .25 * t))));
            d.Key(Keys.I); Test("color picker", t => Wave(t, H / 12), false);
            f.Close(); Driver.Pump(100);
        }
        File.WriteAllText(Path.Combine(dir, "smooth.txt"), log.ToString()); return 0;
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
        var d = new Driver(f); f.AimAt(new Rectangle(0, 0, z.Width / 2, z.Height), new Rectangle(z.Width / 2, 0, z.Width / 2, z.Height));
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
        Test("from window to window", W / 2 - 60, H / 2, W / 2 + 60, H / 2, press: false);
        Test("select", W / 10, H / 10, W * 8 / 10, H * 7 / 10);
        Test("move the frame", W / 2, H / 2, W / 2 + 150, H / 2 + 60);
        Test("resize the frame", W * 8 / 10 + 150, H * 7 / 10 + 60, W * 7 / 10, H * 7 / 10);
        d.Tool(Tool.Pencil); Frame();
        Test("pencil, long line", W * 3 / 10, H * 3 / 10, W * 6 / 10, H * 6 / 10, 3000, 60);
        d.Tool(Tool.Marker); Frame(); Test("marker", W * 3 / 10, H * 4 / 10, W * 6 / 10, H * 4 / 10, 600, 30);
        d.Tool(Tool.Arrow); Frame(); Test("arrow", W * 3 / 10, H * 5 / 10, W * 6 / 10, H * 3 / 10);
        d.Tool(Tool.Blur); Frame(); Test("blur", W * 3 / 10, H * 25 / 100, W * 65 / 100, H * 6 / 10);
        d.Tool(Tool.Spotlight); Frame(); Test("spotlight", W * 3 / 10, H * 25 / 100, W * 65 / 100, H * 6 / 10); d.Key(Keys.D1); Test("move the spotlight", W * 5 / 10, H * 4 / 10, W * 55 / 100, H * 45 / 100); d.Key(Keys.Control | Keys.Z); d.Key(Keys.Control | Keys.Z); Frame();
        d.Tool(Tool.Eraser); Frame(); Test("eraser over the picture", W * 7 / 20, H * 5 / 10, W * 6 / 10, H * 62 / 100, press: false);
        d.Key(Keys.I); Frame(); Test("color picker", W * 3 / 10, H * 3 / 10, W * 6 / 10, H * 6 / 10, press: false);
        var a = f.Center("tool", Tool.None); var c = f.Center("copy"); Test("over the buttons", a.X, a.Y, c.X, c.Y, press: false);
        var gray = new byte[W * H]; for (int i = 0; i < gray.Length; i++) gray[i] = (byte)(i * 7919 / 64 % 256); sw.Restart(); Qr.Read(gray, W, H); log.AppendLine($"  looking for QR codes: {sw.ElapsedMilliseconds} ms");
        d.Snap().Save(Path.Combine(dir, $"bench-{z.Width}.png")); f.Close();
    }
}
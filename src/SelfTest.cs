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

        ok &= Repaint(dir, log);
        using (var pw = new PinWindow(new Bitmap(500, 300), new Point(-9000, -9000)))
        {
            pw.Show(); Driver.Send(pw.Handle, 0x20A, 120 << 16, 0, 0);
            Expect("the wheel enlarges a pinned shot", pw.Width, 550);
        }

        Program.Settings = new Settings(); Languages.UserDir = Path.Combine(dir, "tessdata");
        foreach (var lang in new[] { "en", "ru" })
        {
            L.Use(lang);
            using var s = new SettingsWindow(null) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; s.Show(); Driver.Pump(200);
            using (var p = Driver.Snap(s)) p.Save(Path.Combine(dir, $"settings-{lang}.png"), ImageFormat.Png);
            using var a = new AboutWindow { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; a.Show(); Driver.Pump(200);
            using (var p = Driver.Snap(a)) p.Save(Path.Combine(dir, $"about-{lang}.png"), ImageFormat.Png);
        }
        Text(dir, log, Expect);
        return ok;
    }

    /// The window repaints only what changed. After every step of a random session the picture must be the same as after a full repaint.
    static bool Repaint(string dir, StringBuilder log)
    {
        const int W = 1100, H = 700; int bad = 0, steps = 0, pressed = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            var rnd = new Random(seed);
            var bg = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bg)) { g.Clear(Color.LightSteelBlue); for (int i = 0; i < 60; i++) { using var b = new SolidBrush(Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256))); g.FillRectangle(b, rnd.Next(W), rnd.Next(H), 90, 40); } }
            using var f = new Overlay(new Rectangle(-9000, -9000, W, H), bg); var d = new Driver(f);
            void Check(string what)
            {
                steps++; if (f.Dragging) pressed++; int n = f.Stale(); if (n == 0) return;
                if (bad++ < 5) log.AppendLine($"     seed {seed}, step {steps}: {n} pixels differ after {what}");
            }
            Point Any() => new(rnd.Next(W), rnd.Next(H));
            Check("start"); d.Key(Keys.I); d.Move(Any()); Check("picker"); d.Move(Any()); Check("picker moves"); d.Key(Keys.I); Check("picker off");
            void Mouse(string what, Point a, Point b, int n)
            {
                Driver.Send(f.Handle, 0x200, 0, a.X, a.Y); Check(what + ", hover"); if (f.OnBar(a)) return; // the buttons open dialogs
                Driver.Send(f.Handle, 0x201, 1, a.X, a.Y); Check(what + ", press");
                for (int i = 1; i <= n; i++) { Driver.Send(f.Handle, 0x200, 1, a.X + (b.X - a.X) * i / n + rnd.Next(-9, 10), a.Y + (b.Y - a.Y) * i / n + rnd.Next(-9, 10)); Check(what + ", motion"); if (rnd.Next(5) == 0) { Driver.Send(f.Handle, 0x20A, (rnd.Next(2) == 0 ? 120 : -120) << 16, 0, 0); Check(what + ", wheel"); } }
                Driver.Send(f.Handle, 0x202, 0, b.X, b.Y); Check(what + ", release");
            }
            Mouse("select", new Point(150, 120), new Point(800, 500), 5);
            Mouse("resize", new Point(800, 500), new Point(700 + rnd.Next(300), 380 + rnd.Next(250)), 4);
            for (int i = 0; i < 26; i++)
            {
                var t = (Tool)rnd.Next(0, 11); d.Key(t == NitSnap.Tool.Picker ? Keys.I : Keys.D0 + ((int)t + 1) % 10); Check($"{t} on");
                if (t != NitSnap.Tool.Picker) Mouse(t.ToString(), new Point(rnd.Next(160, 700), rnd.Next(130, 380)), Any(), 4);
                if (t == NitSnap.Tool.Text) foreach (char c in "Ab Яj\r12") { d.Type(c.ToString()); Check("typing"); }
                if (rnd.Next(3) == 0) { d.Key(Keys.Control | Keys.Z); Check("undo"); }
                if (rnd.Next(5) == 0) { d.Key(Keys.Control | Keys.Y); Check("redo"); }
            }
            f.Close();
        }
        log.AppendLine($"{(bad == 0 && pressed > 40 ? "ok  " : "FAIL")} partial repaint: {steps} steps, {pressed} with a pressed button, {bad} wrong"); return bad == 0 && pressed > 40;
    }
    /// Reads text in several languages; one of them is downloaded, used and removed as a person would do it in the settings.
    static void Text(string dir, StringBuilder log, Action<string, object, object> expect)
    {
        T Wait<T>(Task<T> t) { while (!t.IsCompleted) Driver.Pump(20); return t.GetAwaiter().GetResult(); }
        string Read(string text, int px, params string[] ids)
        {
            using var page = new Bitmap(760, 40 + text.Split('\n').Length * px * 2);
            using (var g = Graphics.FromImage(page))
            {
                g.Clear(Color.White); using var font = new Font("Segoe UI", px, GraphicsUnit.Pixel);
                g.DrawString(text, font, Brushes.Black, 20, 20);
            }
            var sw = Stopwatch.StartNew(); var got = Wait(Ocr.Read(page, ids.Select(id => Languages.All.First(l => l.Id == id)).ToArray()));
            log.AppendLine($"text recognition, {string.Join("+", ids)}, {px} px, {sw.ElapsedMilliseconds} ms:\r\n{got}"); return got;
        }
        expect("three languages are built in", string.Join(" ", Languages.All.Where(l => l.BuiltIn).Select(l => l.Id)), "rus eng heb");
        foreach (var l in Languages.All.Where(l => l.BuiltIn)) expect($"{l.Id} is the right file", Languages.Matches(Path.Combine(Languages.BuiltInDir, l.Id + ".traineddata"), l), true);
        foreach (int px in new[] { 12, 15, 20 })
        {
            var t = Read("Copy the selected area, price 249.90\nMail: user@example.com, order 4512\nСнимок экрана готов, сумма 312 480 ₽\nНастройки и история программы NitSnap", px, "eng", "rus");
            expect($"English, {px} px", t.Contains("Copy the selected area, price 249.90"), true);
            expect($"Russian, {px} px", t.Contains("Снимок экрана готов"), true);
        }
        expect("Hebrew", Read("שלום עולם\nצילום מסך חדש", 18, "heb").Contains("שלום עולם"), true);
        expect("Hebrew with English and Russian", Read("צילום מסך חדש\nNew screenshot\nНовый снимок", 18, "eng", "rus", "heb").Contains("New screenshot"), true);

        using var s = new SettingsWindow(null) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; s.Show();
        var de = Languages.All.First(l => l.Id == "deu");
        var task = s.Fetch(de); bool pictured = false;
        while (!task.IsCompleted) { Driver.Pump(10); if (!pictured) { pictured = true; using var p = Driver.Snap(s); p.Save(Path.Combine(dir, "settings-loading.png"), ImageFormat.Png); } }
        expect("German is downloaded", de.Downloaded, true);
        expect("German is turned on", Languages.Chosen.Contains(de), true);
        using (var p = Driver.Snap(s)) p.Save(Path.Combine(dir, "settings-loaded.png"), ImageFormat.Png);
        expect("German", Read("Größe ändern, Übersicht öffnen", 18, "deu", "eng").Contains("Größe ändern"), true);
        Languages.Remove(de); expect("German is removed", de.Ready || Languages.Chosen.Contains(de), false);
        foreach (var l in Languages.All.Where(l => !l.BuiltIn)) { Wait(Task.Run(async () => { await Languages.Download(l, _ => { }, CancellationToken.None); return 0; })); expect($"{l.Id} can be downloaded", l.Downloaded, true); }
        var cn = Read("屏幕截图已复制", 24, "chi_sim"); expect("Chinese has no spaces", cn.Contains(" "), false);
        Directory.Delete(Languages.UserDir, true);
    }
}
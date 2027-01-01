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
    public Driver(Overlay f, int wait = 150) { F = f; f.Show(); Pump(wait); }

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
/// NitSnap.exe --uitest DIR     the window test only, off the screen; "windows", "repaint1", "repaint2" or "repaint3" after DIR runs a part of it
static class SelfTest
{
    public static bool Active;

    public static int Run(string dir, bool colors, string part = "all")
    {
        Active = true; Program.Settings = new Settings(); // the same on every computer
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        bool ok = true;
        try
        {
            if (colors) { foreach (var s in Screen.AllScreens) ok &= Colors(new[] { s }, log); ok &= Colors(Screen.AllScreens, log); }
            if (part is "all" or "windows") ok &= Ui(dir, log);
            for (int i = 1; i <= 3; i++) if (part == "all" || part == "repaint" + i) ok &= Repaint(i, log); // three independent thirds
        }
        catch (Exception ex) { ok = false; log.AppendLine(ex.ToString()); }
        log.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
        File.WriteAllText(Path.Combine(dir, "report.txt"), log.ToString());
        return ok ? 0 : 1;
    }

    /// One monitor, or all of them in one picture.
    static bool Colors(Screen[] screens, StringBuilder log)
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
        var forms = new List<Form>();
        foreach (var s in screens)
        {
            var at = new Point(s.Bounds.X + 100, s.Bounds.Y + 100);
            var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false, TopMost = true };
            f.Paint += (_, e) => e.Graphics.DrawImage(pat, new Rectangle(0, 0, pat.Width, pat.Height), new Rectangle(0, 0, pat.Width, pat.Height), GraphicsUnit.Pixel);
            f.Bounds = new Rectangle(at, pat.Size); f.Show(); f.Bounds = new Rectangle(at, pat.Size); forms.Add(f);
        }
        Driver.Pump(700);
        var all = screens.Select(s => s.Bounds).Aggregate(Rectangle.Union); var sw = Stopwatch.StartNew();
        using var shot = screens.Length == 1 ? Capture.Take(screens[0]) : Capture.TakeAll();
        long ms = sw.ElapsedMilliseconds; foreach (var f in forms) f.Dispose();
        int max = 0;
        foreach (var s in screens) for (int i = 0; i < expect.Length; i++)
        {
            var c = shot.GetPixel(s.Bounds.X - all.X + 100 + i % cols * cell + cell / 2, s.Bounds.Y - all.Y + 100 + i / cols * cell + cell / 2);
            max = Math.Max(max, Math.Max(Math.Abs(c.R - expect[i].R), Math.Max(Math.Abs(c.G - expect[i].G), Math.Abs(c.B - expect[i].B))));
        }
        sw.Restart(); using var png = Output.Png(shot);
        log.AppendLine($"{(screens.Length == 1 ? screens[0].DeviceName : "all monitors together")} {all} [{Capture.LastInfo}] error={Capture.LastError ?? "-"} {ms} ms, PNG {sw.ElapsedMilliseconds} ms; largest color error {max}");
        return Capture.LastError == null && max <= 2 && shot.Size == all.Size;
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

        var again = (Bitmap)bg.Clone(); // the editor disposes its picture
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

        // Choosing, moving and resizing drawn objects.
        Rectangle Box(int i) => f.At(i).Box; void Tug(int id, int dx, int dy) { var p = f.HandleOf(id); d.Drag(p.X, p.Y, p.X + dx, p.Y + dy); }
        d.Key(Keys.D5); d.Drag(600, 300, 800, 400); d.Key(Keys.D4); d.Drag(900, 300, 1000, 400); d.Key(Keys.D7); d.Click(new Point(600, 560)); d.Type("Hello"); d.Click(new Point(1200, 600));
        d.Key(Keys.D8); d.Click(new Point(1100, 500)); d.Key(Keys.D2); d.Drag(850, 500, 950, 560, 8); d.Key(Keys.D9); d.Drag(1100, 300, 1200, 380);
        Expect("six objects", f.ShapeCount, 6); d.Key(Keys.D1); var frame = f.Result().Size;
        d.Drag(700, 350, 720, 350); Expect("inside a rectangle that is not chosen the frame moves", (f.Picked == null, Box(0)), (true, new Rectangle(600, 300, 200, 100))); d.Drag(720, 350, 700, 350);
        d.Drag(650, 300, 680, 340); Expect("a rectangle moves", Box(0), new Rectangle(630, 340, 200, 100));
        using (var s = d.Snap()) s.Save(Path.Combine(dir, "chosen.png"), ImageFormat.Png);
        Tug(4, 50, 60); Expect("its corner", Box(0), new Rectangle(630, 340, 250, 160)); Tug(7, 30, 25); Expect("its left side", Box(0), new Rectangle(660, 340, 220, 160));
        d.Drag(750, 420, 760, 430); Expect("the chosen one moves by its middle", Box(0), new Rectangle(670, 350, 220, 160));
        d.Key(Keys.Right); d.Key(Keys.Right); d.Key(Keys.Shift | Keys.Up); Expect("arrow keys", Box(0), new Rectangle(672, 340, 220, 160));
        d.Key(Keys.Control | Keys.Z); Expect("a series of keys is one undo step", Box(0), new Rectangle(670, 350, 220, 160));
        d.Click(new Point(950, 350)); Tug(1, 60, -50); Expect("the end of an arrow", (f.At(1).P[0], f.At(1).P[1]), (new Point(900, 300), new Point(1060, 350)));
        d.Click(new Point(610, 560)); var text = Box(2); Tug(4, text.Width, text.Height); Expect("text gets twice as big", Math.Abs(Box(2).Height - 2 * text.Height) <= 3 && Box(2).Location == text.Location, true);
        Tug(0, 20, 10); Expect("the opposite corner of text stays", Math.Abs(Box(2).Right - text.Right - text.Width) <= 6, true);
        d.Click(new Point(1100, 500)); int was = Box(3).Width; Tug(2, 15, -15); Expect("a step number grows around its center", Math.Abs(Box(3).Width - was - 30) <= 3 && f.At(3).P[0] == new Point(1100, 500), true);
        d.Click(f.At(4).P[0]); var line = Box(4); Tug(4, line.Width, line.Height); Expect("a pencil line is stretched", Box(4), new Rectangle(line.X, line.Y, line.Width * 2, line.Height * 2));
        d.Click(new Point(1150, 340)); Tug(3, 40, 0); Expect("blur", Box(5), new Rectangle(1100, 300, 140, 80));
        d.Click(new Point(680, 350)); d.Click(f.Swatch(3)); Expect("the color of a chosen object", f.At(0).Color, Color.FromArgb(52, 199, 89));
        using (var s = d.Snap()) s.Save(Path.Combine(dir, "changed.png"), ImageFormat.Png);
        d.Key(Keys.Delete); Expect("Delete removes it", f.ShapeCount, 5); d.Key(Keys.Control | Keys.Z); Expect("and undo brings it back", f.ShapeCount, 6);
        d.Click(new Point(680, 350)); d.Key(Keys.Escape); Expect("Esc first lets it go", (f.Visible, f.Picked == null), (true, true)); Expect("the frame is the same", f.Result().Size, frame);
        for (int i = 0; i < 40; i++) d.Key(Keys.Control | Keys.Z);
        Expect("everything undone", f.ShapeCount, 0);
        d.Key(Keys.Escape);
        Expect("Esc closes", f.Visible, false);

        // The figures, the same key for the next one, and the remembered choice.
        using (var f3 = new Overlay(new Rectangle(-9000, -9000, W, H), (Bitmap)again.Clone()))
        {
            var d3 = new Driver(f3); d3.Drag(300, 200, 1500, 700); d3.Key(Keys.D5); int x = 340; var all = Figures.All;
            for (int i = 0; i < all.Length; i++, x += 190) { if (i > 0) d3.Key(Keys.D5); d3.Drag(x, 260, x + 150, 380); Expect($"the key again draws the next figure, {all[i]}", f3.At(i).Kind, all[i]); }
            d3.Key(Keys.D5); Expect("after the last one comes the first", f3.Own.Kind, Figure.Rect);
            x = 340; for (int i = 0; i < all.Length; i++, x += 190) { var edge = Figures.Outline(all[i], x, 260, 150, 120)[0]; Expect($"{all[i]}: the line is touched, the middle and the outside are not", (f3.At(i).Hit(new Point((int)edge.X, (int)edge.Y), 3), f3.At(i).Hit(new Point(x + 75, 320), 10), f3.At(i).Hit(new Point(x - 20, 320), 3)), (true, false, false)); }
            d3.Click(f3.Center(Figure.Star)); d3.Drag(340, 450, 520, 620); Expect("a click on the star draws a star", f3.At(6).Kind, Figure.Star);
            d3.Tool(Tool.Arrow); Driver.Send(f3.Handle, 0x20A, 120 << 16, 0, 0); var mine = f3.Own; d3.Drag(600, 600, 800, 450); Expect("one thickness for all tools", f3.At(7).Width, (float)mine.Thickness);
            Driver.Send(f3.Handle, 0x20A, 120 << 16, 0, 0); Driver.Send(f3.Handle, 0x20A, 120 << 16, 0, 0); mine = f3.Own; d3.Key(Keys.D1);
            d3.Click(new Point(910 + 75, 260)); Expect("a chosen triangle shows its own figure and thickness", (f3.Picked?.Kind ?? Figure.Rect, f3.Now.Kind, f3.Now.Thickness != mine.Thickness), (Figure.Triangle, Figure.Triangle, true));
            d3.Click(f3.Center(Figure.Diamond)); Expect("a chosen figure can become another", f3.At(3).Kind, Figure.Diamond); using (var s = d3.Snap()) s.Save(Path.Combine(dir, "figures.png"), ImageFormat.Png);
            d3.Key(Keys.Escape); Expect("afterwards the person's thickness is back", (f3.Now.Thickness, f3.Now.Kind), (mine.Thickness, Figure.Diamond)); f3.Close();
        }
        // Emoji: chosen, put, moved, enlarged, replaced, erased and remembered.
        using (var f4 = new Overlay(new Rectangle(-9000, -9000, W, H), (Bitmap)again.Clone()))
        {
            var d4 = new Driver(f4); d4.Drag(300, 200, 1500, 800); d4.Key(Keys.E); d4.Click(f4.CenterOf("🔥")); d4.Click(new Point(500, 400)); d4.Drag(700, 400, 760, 420);
            Expect("two emoji", (f4.ShapeCount, f4.At(0).Text, f4.At(1).P[0], f4.Own.Emoji), (2, "🔥", new Point(760, 420), "🔥")); int size = f4.At(0).Box.Width;
            using (var r = f4.Result()) { int colored = 0; for (int y = 170; y < 230; y++) for (int x = 170; x < 230; x++) { var c = r.GetPixel(x, y); if (c.R > c.B + 80) colored++; } Expect("the fire is in color", colored > 300, true); }
            d4.Click(f4.CenterOf("❤️")); d4.Key(Keys.D1); d4.Click(new Point(500, 400)); var p = f4.HandleOf(4); d4.Drag(p.X, p.Y, p.X + 60, p.Y + 60); Expect("a corner enlarges it around the center", (f4.At(0).P[0], Math.Abs(f4.At(0).Box.Width - size - 120) <= 4), (new Point(500, 400), true));
            d4.Drag(500, 400, 520, 430); Expect("it moves", f4.At(0).P[0], new Point(520, 430)); d4.Click(f4.CenterOf("🚀")); Expect("a chosen emoji becomes another", (f4.At(0).Text, f4.At(1).Text), ("🚀", "🔥")); using (var s = d4.Snap()) s.Save(Path.Combine(dir, "emoji.png"), ImageFormat.Png);
            d4.Key(Keys.D0); d4.Click(new Point(760, 420)); Expect("the eraser removes an emoji", f4.ShapeCount, 1); d4.Key(Keys.Control | Keys.Z); Expect("undo brings it back", f4.ShapeCount, 2); f4.Close();
        }
        foreach (var (typed, left) in new[] { ("ab", "a"), ("a😀", "a"), ("a❤️", "a"), ("a👍🏽", "a"), ("a👨‍👩‍👧", "a"), ("🇺🇦🇩🇪", "🇺🇦"), ("й", ""), ("", "") }) Expect($"Backspace after \"{typed}\"", Emoji.Cut(typed), left);
        foreach (var (w, h, level) in new[] { (300, 20, 0), (900, 80, 0), (900, 160, 1), (400, 300, 2), (900, 600, 3), (3000, 2000, 4) }) Expect($"the blur of {w} x {h}", Blurs.Level(new Rectangle(0, 0, w, h)), level);
        Screens(dir, log, Expect);

        // The mouse cursor in the picture: an arrow in two sizes, a text cursor that inverts, and one over the edge.
        foreach (var (name, cursor, size) in new[] { ("arrow", Cursors.Arrow, 32), ("large arrow", Cursors.Arrow, 64), ("text cursor", Cursors.IBeam, 48) })
        {
            using var shot = new Bitmap(300, 200, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(shot)) g.Clear(Color.SteelBlue);
            using (var p = new Pointer(cursor.Handle, new Point(-1850, 120), size))
            {
                p.Draw(shot, new Point(-2000, 0)); var b = p.Bounds; b.Offset(2000, 0); int inside = 0, outside = 0, clear = 0;
                for (int y = 0; y < 200; y++) for (int x = 0; x < 300; x++) { var c = shot.GetPixel(x, y); if (c.A != 255) clear++; if (c.ToArgb() != Color.SteelBlue.ToArgb()) { if (b.Contains(x, y)) inside++; else outside++; } }
                Expect($"{name}, {size}: drawn in its place, nothing else changed, nothing transparent", (inside > size, outside, clear, b.Width, b.Contains(150, 120)), (true, 0, 0, size, true));
                using (var edge = new Pointer(cursor.Handle, new Point(298, 198), size)) edge.Draw(shot, Point.Empty); using (var off = new Pointer(cursor.Handle, new Point(900, 900), size)) off.Draw(shot, Point.Empty);
            }
            shot.Save(Path.Combine(dir, $"cursor-{name.Replace(' ', '-')}.png"), ImageFormat.Png);
        }
        // The same in the light theme.
        Theme.Dark = false;
        using (var f2 = new Overlay(new Rectangle(-9000, -9000, W, H), again))
        {
            var d2 = new Driver(f2); d2.Move(new Point(960, 700)); using (var s = d2.Snap()) s.Save(Path.Combine(dir, "light-start.png"), ImageFormat.Png);
            d2.Drag(500, 250, 1300, 700); d2.Tool(Tool.Rect); d2.Drag(600, 300, 800, 400); using (var s = d2.Snap()) s.Save(Path.Combine(dir, "light.png"), ImageFormat.Png);
            f2.Close();
        }
        Theme.Dark = true;

        using (var pw = new PinWindow(new Bitmap(500, 300), new Point(-9000, -9000)))
        {
            pw.Show(); Driver.Send(pw.Handle, 0x20A, 120 << 16, 0, 0);
            Expect("the wheel enlarges a pinned shot", pw.Width, 550);
            void Pull(int x1, int y1, int x2, int y2) // the mouse in the coordinates of the screen
            {
                var o = pw.Location; Driver.Send(pw.Handle, 0x201, 1, x1, y1);
                for (int i = 1; i <= 10; i++) { int x = o.X + x1 + (x2 - x1) * i / 10, y = o.Y + y1 + (y2 - y1) * i / 10; Driver.Send(pw.Handle, 0x200, 1, x - pw.Left, y - pw.Top); }
                Driver.Send(pw.Handle, 0x202, 0, o.X + x2 - pw.Left, o.Y + y2 - pw.Top);
            }
            void Twice(int x, int y) { Driver.Send(pw.Handle, 0x201, 1, x, y); Driver.Send(pw.Handle, 0x202, 0, x, y); Driver.Send(pw.Handle, 0x203, 1, x, y); Driver.Send(pw.Handle, 0x202, 0, x, y); }
            Twice(100, 100); Expect("a double click restores the size", pw.Size, new Size(500, 300));
            var at = pw.Location; Pull(498, 298, 748, 448); Expect("a corner enlarges it and keeps the shape", pw.Size, new Size(750, 450)); Expect("the other corner stays", pw.Location, at);
            Driver.Pump(500); using (var p = Driver.Snap(pw)) p.Save(Path.Combine(dir, "pin.png"), ImageFormat.Png);
            Pull(1, 200, 251, 200); Expect("the left edge makes it smaller", pw.Size, new Size(500, 300)); Expect("the right edge stays", pw.Right, at.X + 750);
            Pull(250, 298, 250, 148); Expect("the bottom edge", pw.Size, new Size(250, 150));
            Twice(100, 100); at = pw.Location; Pull(200, 150, 260, 190); Expect("the middle moves it", pw.Location, new Point(at.X + 60, at.Y + 40)); Expect("moving keeps the size", pw.Size, new Size(500, 300));
            var x = pw.Cross; Driver.Send(pw.Handle, 0x201, 1, x.X + 9, x.Y + 9); Expect("the cross closes it", pw.IsDisposed, true);
        }
        using (var pw = new PinWindow(new Bitmap(2560, 1440), new Point(-9000, -9000))) // how fast a whole monitor follows the mouse
        {
            pw.Show(); Driver.Pump(100); var t = new List<double>(); Driver.Send(pw.Handle, 0x200, 0, 300, 300); Driver.Send(pw.Handle, 0x201, 1, 2558, 1438);
            for (int i = 1; i <= 100; i++) { var sw = Stopwatch.StartNew(); int v = 1438 - i * 7; Driver.Send(pw.Handle, 0x200, 1, 2558 - i * 12, v); t.Add(sw.Elapsed.TotalMilliseconds); }
            Driver.Send(pw.Handle, 0x202, 0, 1358, 738); t.Sort(); log.AppendLine($"     resizing a pinned 2560x1440 shot: median {t[50]:0.0} ms, slowest 5 % from {t[95]:0.0} ms");
        }

        // Formats and the folder by dates.
        using (var pic = new Bitmap(Path.Combine(dir, "changed.png"))) using (var png = Output.Png(pic))
        {
            var root = Path.Combine(dir, "folder"); if (Directory.Exists(root)) Directory.Delete(root, true);
            foreach (var (id, _) in Output.Formats)
            {
                var sw = Stopwatch.StartNew(); var file = Output.SaveTo(root, id, pic, png); log.AppendLine($"     {id}: {new FileInfo(file).Length / 1024} KB, {sw.ElapsedMilliseconds} ms");
                Expect($"{id} is in the folder of the day", Path.GetDirectoryName(file) == Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd")) && file.EndsWith("." + id), true);
                if (id != "webp") using (var back = new Bitmap(file)) Expect($"{id} can be read", back.Size, pic.Size);
            }
            Expect("two shots in one second are two files", Output.SaveTo(root, "png", pic, png) != Output.SaveTo(root, "png", pic, png), true);
            using var t = new Toast(new Bitmap(pic), Screen.PrimaryScreen, true, "x", false) { Location = new Point(-9000, -9000) }; t.Show(); Driver.Pump(100); using var p = Driver.Snap(t); p.Save(Path.Combine(dir, "toast.png"), ImageFormat.Png);
        }

        Program.Settings = new Settings(); Languages.UserDir = Path.Combine(dir, "tessdata");
        Interface(dir, log, Expect);
        foreach (var lang in new[] { "en", "ru" })
        {
            L.Use(lang);
            using var s = new SettingsWindow(null) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; s.Show(); Driver.Pump(200);
            using (var p = Driver.Snap(s)) p.Save(Path.Combine(dir, $"settings-{lang}.png"), ImageFormat.Png);
            using var a = new AboutWindow { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; a.Show(); Driver.Pump(200);
            using (var p = Driver.Snap(a)) p.Save(Path.Combine(dir, $"about-{lang}.png"), ImageFormat.Png);
        }
        foreach (var (theme, dark) in new[] { ("light", false), ("dark", true) }) { Program.Settings.Theme = theme; Expect($"the {theme} theme changes the colors", (Theme.Update(), Theme.Dark, Theme.Back.R < 128), (true, dark, dark)); if (!dark) Pictures(); }
        void Pictures()
        {
            using var s = new SettingsWindow(null) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; s.Show(); Driver.Pump(200); using (var p = Driver.Snap(s)) p.Save(Path.Combine(dir, "light-settings.png"), ImageFormat.Png);
            using var a = new AboutWindow { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; a.Show(); Driver.Pump(200); using (var p = Driver.Snap(a)) p.Save(Path.Combine(dir, "light-about.png"), ImageFormat.Png);
        }
        Text(dir, log, Expect);
        return ok;
    }

    /// The panels on screens of every size and scale, in every language, for frames in different places: all buttons are on the screen and apart from each other.
    static void Screens(string dir, StringBuilder log, Action<string, object, object> expect)
    {
        int wrong = 0, all = 0; var pictures = Path.Combine(dir, "screens"); Directory.CreateDirectory(pictures);
        foreach (var (w, h, percents) in new[] { (1024, 768, new[] { 100, 125, 150, 200 }), (1280, 720, new[] { 100, 150, 200 }), (1280, 800, new[] { 125, 150, 200 }), (1366, 768, new[] { 100, 125, 150, 200 }), (768, 1366, new[] { 100, 125, 150 }), (1080, 1920, new[] { 100, 150, 200 }), (1920, 1080, new[] { 100, 125, 150, 200, 300 }), (3840, 2160, new[] { 100, 200, 350 }) })
            foreach (int percent in percents)
                foreach (var (id, _) in w == 1366 ? L.All : L.All.Where(l => l.Id is "en" or "ru" or "de"))
                {
                    L.Use(id); var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) g.Clear(Color.LightSteelBlue);
                    using var f = new Overlay(new Rectangle(-9000, -9000, w, h), b) { ScaleTo = 96 * percent / 100 }; var d = new Driver(f, 0); using (var p = d.Snap()) { if (id == "en") p.Save(Path.Combine(pictures, $"{w}x{h}-{percent}-start.png"), ImageFormat.Png); int y = 43 * percent / 100; all++; if (p.GetPixel(0, y) != p.GetPixel(0, h - 1) || p.GetPixel(w - 1, y) != p.GetPixel(0, h - 1)) { wrong++; log.AppendLine($"     {w}x{h}, {percent} %, {id}: the hint is wider than the screen"); } }
                    foreach (var r in new[] { new Rectangle(w / 4, h / 4, w / 2, h / 4), new Rectangle(2, 2, 60, 40), new Rectangle(w - 70, h - 50, 60, 40), new Rectangle(w - 70, 5, 60, h - 10), new Rectangle(0, 0, w - 1, h - 1) })
                    {
                        d.Drag(r.Left, r.Top, r.Right, r.Bottom);
                        foreach (var key in new[] { Keys.D1, Keys.D4, Keys.D5, Keys.E })
                        {
                            d.Key(key); all++; var bad = f.Misplaced(); if (bad != "" && wrong++ < 20) log.AppendLine($"     {w}x{h}, {percent} %, {id}, frame {r}, {key}: {bad}");
                            if (id == "en" && r.X == w / 4 && key != Keys.D1) using (var p = d.Snap()) p.Save(Path.Combine(pictures, $"{w}x{h}-{percent}-{key}.png"), ImageFormat.Png);
                        }
                        d.Key(Keys.D1); Driver.Send(f.Handle, 0x204, 2, 0, 0); Driver.Send(f.Handle, 0x205, 0, 0, 0); // the right button lets the frame go
                    }
                    f.Close();
                }
        L.Use("en"); expect($"{all} places of the panels are wrong", wrong, 0);
    }

    /// Every window in every language: all texts are translated and fit into their places.
    static void Interface(string dir, StringBuilder log, Action<string, object, object> expect)
    {
        foreach (var (tag, id) in new[] { ("zh-TW", "zh-Hant"), ("zh-CN", "zh-Hans"), ("zh_HK.UTF-8", "zh-Hant"), ("pt-BR", "pt"), ("nn-NO", "nb"), ("be-BY", "ru"), ("uk:ru", "uk"), ("de_AT.UTF-8@euro", "de"), ("C.UTF-8", "en"), ("", "en"), ("is-IS", "en") }) expect($"the language for \"{tag}\"", L.Find(tag), id);
        string site = About.Site + "/releases/tag/"; expect("the newest version is read", Updates.Parse(site + "v1.10.2"), new Version(1, 10, 2));
        foreach (var bad in new[] { null, site + "v1.4.0-beta", site + "v1.4.0/../../x", "https://example.com/releases/tag/v9.9.9", site + "v1.4.0\n" }) expect("other addresses are not a version", Updates.Parse(bad), null);
        var exe = typeof(SelfTest).Assembly.Location; string sum; using (var s = File.OpenRead(exe)) using (var sha = System.Security.Cryptography.SHA256.Create()) sum = string.Concat(sha.ComputeHash(s).Select(b => b.ToString("x2")));
        string Try(string v, string hash) { try { using var s = File.OpenRead(exe); Updates.Verify(s, exe, v, hash); return "ok"; } catch (InvalidDataException) { return "refused"; } }
        expect("the right file, a changed one, an older one", (Try(About.Version, sum), Try(About.Version, new string('0', 64)), Try("9.9.9", sum)), ("ok", "refused", "refused"));

        var pictures = Path.Combine(dir, "languages"); Directory.CreateDirectory(pictures); var small = new SortedDictionary<float, int>(); int wrong = 0, texts = 0;
        Bitmap Shot(int w = 1400, int h = 900) { var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(b); g.Clear(Color.SteelBlue); return b; }
        foreach (var (id, name) in L.All)
        {
            L.Use(id); if (L.Id != id) { expect("language " + id, L.Id, id); continue; }
            void Bad(string what) { if (wrong++ < 30) log.AppendLine($"     {id}: {what}"); }
            void Look(Control c)
            {
                foreach (Control k in c.Controls) Look(k);
                if (c is not (Label or ButtonBase) || c.Text == "" || c is Label { AutoEllipsis: true }) return;
                int w = c is CheckBox ? (int)c.GetType().GetProperty("Room").GetValue(c) : c.Width; var m = TextRenderer.MeasureText(c.Text, c.Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak); texts++;
                if (m.Width > w || m.Height > c.Height) Bad($"does not fit, {m} in {c.Size}: {c.Text}"); if (c.Font.Size < 9) small[c.Font.Size] = small.TryGetValue(c.Font.Size, out int n) ? n + 1 : 1;
            }
            void Window(Form f, string file)
            {
                using (f)
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-9000, -9000); f.Show(); Driver.Pump(30); if (f is ThemedForm) Look(f);
                    if (f is Overlay o) { new Driver(o).Drag(200, 150, 1200, 600); Driver.Pump(20); new Driver(o).Move(o.Center("ocr")); foreach (var t in o.TooLong()) Bad("hint too long: " + t); }
                    using var p = Driver.Snap(f); p.Save(Path.Combine(pictures, $"{id}-{file}.png"), ImageFormat.Png); f.Close();
                }
            }
            Window(new SettingsWindow(null), "settings"); Window(new AboutWindow(), "about"); Window(new NewsWindow(News.Since("")), "news"); Window(new TextWindow("NitSnap 123", true), "text");
            Window(new HistoryWindow((_, _) => { }, () => Array.Empty<string>()), "history"); Window(new Toast(Shot(), Screen.PrimaryScreen, true, "x", true), "toast"); Window(new Overlay(new Rectangle(-9000, -9000, 1400, 900), Shot()), "editor");
            using (var o = new Overlay(new Rectangle(-9000, -9000, 1400, 900), Shot())) { var d = new Driver(o); using (var p = d.Snap()) using (var top = p.Clone(new Rectangle(0, 0, 1400, 110), p.PixelFormat)) top.Save(Path.Combine(pictures, $"{id}-hint.png"), ImageFormat.Png); o.Close(); }
        }
        L.Use("en"); log.AppendLine("     letters smaller than 9 points, size and number of texts: " + string.Join(", ", small.Select(x => $"{x.Key}: {x.Value}")));
        expect($"{texts} texts in {L.All.Length} languages do not fit", wrong, 0); expect("texts without a translation", string.Join(" | ", L.Missing), "");
    }

    /// The window repaints only what changed. After every step of a random session the picture must be the same as after a full repaint.
    static bool Repaint(int from, StringBuilder log)
    {
        const int W = 1100, H = 700; int bad = 0, steps = 0, pressed = 0, chosen = 0;
        for (int seed = from; seed <= 8; seed += 3)
        {
            var rnd = new Random(seed); Theme.Dark = seed % 2 == 0;
            var bg = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bg)) { g.Clear(Color.LightSteelBlue); for (int i = 0; i < 60; i++) { using var b = new SolidBrush(Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256))); g.FillRectangle(b, rnd.Next(W), rnd.Next(H), 90, 40); } }
            using var f = new Overlay(new Rectangle(-9000, -9000, W, H), bg); var d = new Driver(f);
            void Check(string what)
            {
                steps++; if (f.Dragging) pressed++; int n = f.Stale(); if (n == 0) return;
                if (bad++ < 5) log.AppendLine($"     seed {seed}, step {steps}: {n} pixels differ after {what}, {f.Picked?.Tool} {f.Picked?.Width} {f.Picked?.Box}, on it {string.Join(" ", Enumerable.Range(0, f.ShapeCount).Select(i => f.At(i).Tool + (f.At(i) == f.Picked ? "*" : "")))}, at {f.Wrong}");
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
                var t = (Tool)rnd.Next(0, 12); d.Key(t == NitSnap.Tool.Picker ? Keys.I : t == NitSnap.Tool.Emoji ? Keys.E : Keys.D0 + ((int)t + 1) % 10); Check($"{t} on");
                if (t != NitSnap.Tool.Picker) Mouse(t.ToString(), new Point(rnd.Next(160, 700), rnd.Next(130, 380)), Any(), 4);
                if (i % 3 == 2 && f.ShapeCount > 0) // choose something drawn, carry it, pull it, change it
                {
                    d.Key(Keys.D1); Check("pointer"); var at = f.At(rnd.Next(f.ShapeCount)).P[0]; Mouse("carry", at, Any(), 4);
                    if (f.Picked != null && f.Picked.Tool != NitSnap.Tool.None) { chosen++; Mouse("pull", f.HandleOf(f.Picked.IsLine ? 1 : 4), Any(), 4); }
                    if (f.Picked != null) { d.Key(Keys.Shift | Keys.Left); Check("arrow key"); Driver.Send(f.Handle, 0x20A, 120 << 16, 0, 0); Check("thicker"); Driver.Send(f.Handle, 0x20A, 120 << 16, 0, 0); Check("thicker again"); }
                    if (rnd.Next(4) == 0) { d.Key(Keys.Delete); Check("delete"); }
                }
                if (t == NitSnap.Tool.Text) foreach (char c in "Ab Яj\r12") { d.Type(c.ToString()); Check("typing"); }
                if (rnd.Next(3) == 0) { d.Key(Keys.Control | Keys.Z); Check("undo"); }
                if (rnd.Next(5) == 0) { d.Key(Keys.Control | Keys.Y); Check("redo"); }
            }
            f.Close();
        }
        Theme.Dark = true;
        log.AppendLine($"{(bad == 0 && pressed > 20 && chosen > 3 ? "ok  " : "FAIL")} partial repaint: {steps} steps, {pressed} with a pressed button, {chosen} objects carried, {bad} wrong"); return bad == 0 && pressed > 20 && chosen > 3;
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
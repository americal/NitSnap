using System.Text;
using Avalonia.Input;
using SkiaSharp;

namespace NitSnap;

/// nitsnap --uitest DIR: drives the editor without a real mouse, then checks the result and saves pictures.
static class UiTest
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder(); bool ok = true;
        void Expect(string what, object got, object want) { bool same = Equals(got, want); ok &= same; log.AppendLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $" (expected {want})")}"); }
        try
        {
            foreach (float k in new[] { 1f, 2f }) Editor(dir, k, Expect);
            Files(dir, log, Expect);
            foreach (var (w, h, k) in new[] { (1920, 1080, 1f), (2560, 1440, 1f), (3840, 2160, 2f) }) { Speed(w, h, k, false, log); Speed(w, h, k, true, log); }
            if (Ocr.Available)
            {
                using var page = Capture.New(700, 160);
                using (var g = new SKCanvas(page)) { g.Clear(SKColors.White); using var t = TextPainter.Draw("Copy the selected area, price 249.90\nMail: user@example.com, order 4512\nСнимок экрана готов", 17, SKColors.Black); g.DrawBitmap(t, 20, 20); }
                File.WriteAllBytes(Path.Combine(dir, "text.png"), Output.Png(page));
                var text = Ocr.Read(page); log.AppendLine("text recognition:\n" + text + "\n" + Ocr.LastNote);
                Expect("text is recognized", text.Contains("selected area") && text.Contains("249.90"), true);
                Expect("second line", text.Contains("Mail: user@example.com, order 4512"), true);
                if (Ocr.LastNote.Contains("used: simple")) log.AppendLine("--   Russian text: not checked, the exact engine of macOS does not work on this computer");
                else Expect("Russian text", text.Contains("Снимок экрана"), true);
            }
            else log.AppendLine("--   text recognition is not installed");
        }
        catch (Exception ex) { ok = false; log.AppendLine(ex.ToString()); }
        log.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
        File.WriteAllText(Path.Combine(dir, "report.txt"), log.ToString()); Console.WriteLine(log);
        return ok ? 0 : 1;
    }

    /// Formats, the folder by dates and the WebP files of the Windows version.
    static void Files(string dir, StringBuilder log, Action<string, object, object> expect)
    {
        using var pic = SKBitmap.Decode(Path.Combine(dir, "overlay-1x.png")); var png = Output.Png(pic); var root = Path.Combine(dir, "folder"); if (Directory.Exists(root)) Directory.Delete(root, true);
        uint[] Pixels(SKBitmap b) { using var t = b.Copy(SKColorType.Bgra8888); return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(t.GetPixelSpan()).ToArray(); }
        foreach (var (id, _) in Output.Formats)
        {
            var file = Output.SaveTo(root, id, pic, png); expect($"{id} is in the folder of the day", Path.GetDirectoryName(file) == Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd")) && file.EndsWith("." + id), true);
            using var back = SKBitmap.Decode(file); expect($"{id} can be read", (back.Width, back.Height), (pic.Width, pic.Height)); if (id != "jpg") expect($"{id} has exact colors", Pixels(back).SequenceEqual(Pixels(pic)), true);
        }
        expect("two shots in one second are two files", Output.SaveTo(root, "png", pic, png) != Output.SaveTo(root, "png", pic, png), true); Directory.Delete(root, true);

        int wrong = 0, made = 0; var rnd = new Random(5);
        void Try(uint[] px, int w, int h, string note = null)
        {
            for (int i = 0; i < px.Length; i++) px[i] |= 0xFF000000;
            var s = System.Diagnostics.Stopwatch.StartNew(); var f = WebP.Encode(px, w, h); long ms = s.ElapsedMilliseconds; using var b = SKBitmap.Decode(f); made++;
            bool same = b != null && b.Width == w && b.Height == h && Pixels(b).SequenceEqual(px); if (!same) { wrong++; log.AppendLine($"     WebP {w}x{h} {note} is wrong"); } else if (note != null) log.AppendLine($"     WebP {note}, {w}x{h}: {f.Length / 1024} KB, {ms} ms");
        }
        foreach (var (w, h) in new[] { (1, 1), (2, 1), (1, 3), (3, 2), (17, 1), (1, 400), (513, 511), (700, 500) })
            for (int kind = 0; kind < 5; kind++)
                Try(Enumerable.Range(0, w * h).Select(i => kind switch { 0 => 0x3366CCu, 1 => (uint)rnd.Next(1 << 24), 2 => (uint)(i % w * 255 / w << 16 | i / w * 255 / h << 8 | i % 256), 3 => (uint)(rnd.Next(3) * 0x7F7F7F), _ => (uint)((int)(127 + 120 * Math.Sin(i % w / 90.0)) << 16 | (int)(127 + 100 * Math.Cos(i / w / 70.0)) << 8 | rnd.Next(4)) }).ToArray(), w, h);
        Try(Pixels(pic), pic.Width, pic.Height, $"editor (PNG {png.Length / 1024} KB)"); Try(new uint[8000 * 1500], 8000, 1500, "one color"); Try(Enumerable.Range(0, 2560 * 1440).Select(_ => (uint)rnd.Next(1 << 24)).ToArray(), 2560, 1440, "noise");
        expect($"WebP files of the Windows version, {made} pictures, wrong", wrong, 0);
    }

    /// Time of one picture when the processor draws everything, the slowest case: a graphics card is faster.
    static void Speed(int w, int h, float k, bool light, StringBuilder log)
    {
        using var bg = Capture.New(w, h); using (var g = new SKCanvas(bg)) g.Clear(SKColors.SteelBlue);
        var e = new Editor(bg, k, SKColors.Red, 4) { Light = light };
        using var screen = Capture.New(w, h); using var c = new SKCanvas(screen); var line = new StringBuilder($"{w}x{h}{(light ? " light" : "")}, ms:");
        SKPointI Pt(double x, double y) => new((int)(w * x), (int)(h * y));
        void Drag(string name, double x1, double y1, double x2, double y2)
        {
            const int n = 40; var t = new double[n]; e.Down(Pt(x1, y1), false);
            for (int i = 0; i < n; i++)
            {
                var s = System.Diagnostics.Stopwatch.StartNew(); double f = (i + 1.0) / n;
                e.Move(Pt(x1 + (x2 - x1) * f, y1 + (y2 - y1) * f), false); e.Paint(c); c.Flush(); t[i] = s.Elapsed.TotalMilliseconds;
            }
            e.Up(Pt(x2, y2)); Array.Sort(t); line.Append($"  {name} {t[n / 2]:0.0} (slow {t[n * 95 / 100]:0.0})");
        }
        e.Paint(c); Thread.Sleep(150);
        Drag("select", .2, .2, .8, .7); Drag("move", .5, .5, .55, .55); e.KeyDown(Key.D2, false, false); Drag("pencil", .3, .3, .7, .6);
        e.KeyDown(Key.D9, false, false); Drag("blur", .35, .35, .7, .65); log.AppendLine(line.ToString()); e.Stop();
    }

    static void Editor(string dir, float k, Action<string, object, object> expect)
    {
        int S(int v) => (int)(v * k);
        SKPointI Pt(int x, int y) => new(S(x), S(y));
        using var bg = Capture.New(S(1600), S(900));
        using (var g = new SKCanvas(bg))
        {
            g.Clear(new SKColor(214, 224, 238));
            using var line = TextPainter.Draw("Sample line of text", 18 * k, SKColors.DimGray); for (int y = 20; y < 900; y += 60) g.DrawBitmap(line, S(60 + y % 7 * 90), S(y));
        }
        string asked = null, hex = null; bool closed = false;
        var e = new Editor(bg, k, new SKColor(255, 59, 48), 4) { ColorPicked = c => hex = c, Closing = () => closed = true }; e.ActionWanted = a => asked = a;
        void Click(SKPointI p) { e.Move(p, false); e.Down(p, false); e.Up(p); }
        void Use(Tool t) => Click(e.Center("tool", t));
        void Drag(int x1, int y1, int x2, int y2, int wave = 0)
        {
            e.Down(Pt(x1, y1), false);
            for (int i = 1; i <= 24; i++) e.Move(Pt(x1 + (x2 - x1) * i / 24, y1 + (y2 - y1) * i / 24 + (int)(wave * Math.Sin(i * Math.PI / 6))), false);
            e.Up(Pt(x2, y2));
        }
        void Save(string name) { using var b = Capture.New(e.W, e.H); using (var g = new SKCanvas(b)) e.Paint(g); File.WriteAllBytes(Path.Combine(dir, $"{name}-{k}x.png"), Output.Png(b)); }

        string x = $"[{k}x] ";
        Save("start");
        Drag(400, 200, 1200, 650);
        Use(Tool.Pencil); Drag(440, 250, 600, 310, 6);
        Use(Tool.Line); Drag(640, 250, 780, 310);
        Use(Tool.Arrow); Drag(950, 330, 840, 250);
        Use(Tool.Rect); Click(e.Swatch(4)); Drag(980, 240, 1160, 330);
        Use(Tool.Marker); Click(e.Swatch(2)); Drag(440, 400, 700, 400);
        Use(Tool.Text); Click(e.Swatch(5)); Click(Pt(460, 510)); e.AddText("Hello Привет שלום 123"); Save("typing"); Click(Pt(1100, 560));
        expect(x + "drawn", e.ShapeCount, 6);
        e.KeyDown(Key.D0, false, false); Drag(710, 220, 710, 350);
        expect(x + "eraser removes the line", e.ShapeCount, 5);
        Click(Pt(500, 510)); expect(x + "eraser removes the text", e.ShapeCount, 4);
        Click(Pt(1070, 285)); expect(x + "a click inside a rectangle keeps it", e.ShapeCount, 4);
        e.KeyDown(Key.Z, true, false); e.KeyDown(Key.Z, true, false); expect(x + "undo twice", e.ShapeCount, 6);
        Click(e.Center("redo")); expect(x + "redo", e.ShapeCount, 5);
        e.KeyDown(Key.Z, true, false);
        using (var r = e.Render()) { expect(x + "result size", (r.Width, r.Height), (S(800), S(450))); expect(x + "untouched pixel", r.GetPixel(S(790), S(5)), bg.GetPixel(S(1190), S(205))); }
        e.KeyDown(Key.D8, false, false); Click(Pt(860, 430)); Click(Pt(910, 430)); Click(Pt(960, 430));
        e.KeyDown(Key.D9, false, false); Drag(405, 440, 640, 480);
        expect(x + "steps and blur", e.ShapeCount, 10);
        e.Move(e.Center("pin"), false); Save("overlay");
        using (var r = e.Render()) File.WriteAllBytes(Path.Combine(dir, $"result-{k}x.png"), Output.Png(r));
        e.KeyDown(Key.C, true, false); expect(x + "Ctrl+C asks to copy", asked, "copy");
        e.KeyDown(Key.I, false, false); e.Move(Pt(700, 500), false); Save("picker"); Click(Pt(1190, 640)); expect(x + "picked color", hex, "#D6E0EE"); e.KeyDown(Key.I, false, false);
        for (int i = 0; i < 12; i++) e.KeyDown(Key.Z, true, false); expect(x + "everything undone", e.ShapeCount, 0);

        // Choosing, moving and resizing drawn objects.
        SKRectI Box(int i) => e.At(i).Frame; SKRectI R(int l, int t, int w, int h) => SKRectI.Create(S(l), S(t), S(w), S(h)); bool Near(double a, double b) => Math.Abs(a - b) <= 4 * k;
        void Tug(int id, int dx, int dy) { var p = e.HandleOf(id); e.Move(p, false); e.Down(p, false); e.Move(new(p.X + S(dx) / 2, p.Y + S(dy) / 2), false); e.Move(new(p.X + S(dx), p.Y + S(dy)), false); e.Up(new(p.X + S(dx), p.Y + S(dy))); }
        void Pressed(Key key, bool shift = false) => e.KeyDown(key, false, shift);
        Use(Tool.Rect); Click(e.Swatch(0)); Drag(500, 250, 700, 350); Use(Tool.Arrow); Drag(800, 250, 900, 350); Use(Tool.Text); Click(Pt(500, 510)); e.AddText("Hello"); Click(Pt(1100, 560));
        Use(Tool.Step); Click(Pt(1000, 450)); Use(Tool.Pencil); Drag(750, 450, 850, 510, 8); Use(Tool.Blur); Drag(1000, 250, 1100, 330); expect(x + "six objects", e.ShapeCount, 6); Pressed(Key.D1);
        Drag(550, 250, 580, 290); expect(x + "a rectangle moves", Box(0), R(530, 290, 200, 100)); Save("chosen");
        Tug(4, 50, 60); expect(x + "its corner", Box(0), R(530, 290, 250, 160)); Tug(7, 30, 25); expect(x + "its left side", Box(0), R(560, 290, 220, 160));
        Drag(650, 370, 660, 380); expect(x + "the chosen one moves by its middle", Box(0), R(570, 300, 220, 160));
        Pressed(Key.Right); Pressed(Key.Right); Pressed(Key.Up, true); expect(x + "arrow keys", Box(0), R(572, 290, 220, 160)); e.KeyDown(Key.Z, true, false); expect(x + "a series of keys is one undo step", Box(0), R(570, 300, 220, 160));
        Click(Pt(850, 300)); Tug(1, 60, -50); expect(x + "the end of an arrow", (e.At(1).P[0], e.At(1).P[1]), (Pt(800, 250), Pt(960, 300)));
        Click(Pt(512, 510)); var text = Box(2); Tug(4, (int)(text.Width / k), (int)(text.Height / k)); expect(x + "text gets twice as big", Near(Box(2).Height, 2 * text.Height) && Box(2).Location == text.Location, true);
        Click(Pt(1000, 450)); int was = Box(3).Width; Tug(2, 15, -15); expect(x + "a step number grows around its center", Near(Box(3).Width, was + 30 * k) && e.At(3).P[0] == Pt(1000, 450), true);
        Click(e.At(4).P[0]); var line2 = Box(4); Tug(4, 40, 30); expect(x + "a pencil line is stretched", Near(Box(4).Width, line2.Width + 40 * k) && Near(Box(4).Height, line2.Height + 30 * k), true);
        Click(Pt(1050, 290)); Tug(3, 40, 0); expect(x + "blur", Box(5), R(1000, 250, 140, 80));
        Click(Pt(580, 300)); Click(e.Swatch(3)); expect(x + "the color of a chosen object", e.At(0).Color, new SKColor(52, 199, 89)); Look.Dark = false; Save("changed-light"); Look.Dark = true;
        Pressed(Key.Delete); expect(x + "Delete removes it", e.ShapeCount, 5); e.KeyDown(Key.Z, true, false); expect(x + "and undo brings it back", e.ShapeCount, 6);
        Click(Pt(580, 300)); Pressed(Key.Escape); expect(x + "Esc first lets it go", (closed, e.Picked == null), (false, true));
        for (int i = 0; i < 40; i++) e.KeyDown(Key.Z, true, false);
        e.KeyDown(Key.Escape, false, false); expect(x + "Esc closes", closed, true);
        e.Stop();
    }
}

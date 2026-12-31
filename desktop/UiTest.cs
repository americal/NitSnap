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
        e.KeyDown(Key.Escape, false, false); expect(x + "Esc closes", closed, true);
        e.Stop();
    }
}

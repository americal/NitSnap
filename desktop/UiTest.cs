using System.Text;
using Avalonia.Input;
using SkiaSharp;

namespace NitSnap;

/// nitsnap --uitest DIR: drives the editor without a real mouse, then checks the result and saves pictures.
static class UiTest
{
    public static bool Active { get; private set; }

    public static int Run(string dir)
    {
        Active = true; Directory.CreateDirectory(dir);
        var log = new StringBuilder(); bool ok = true;
        void Expect(string what, object got, object want) { bool same = Equals(got, want); ok &= same; log.AppendLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $" (expected {want})")}"); }
        try
        {
            foreach (float k in new[] { 1f, 2f }) Editor(dir, k, Expect);
            Places(dir, Expect); Keys(dir, Expect); foreach (var said in QrMaker.Test()) { log.AppendLine(said); ok &= !said.StartsWith("FAIL"); }
            Files(dir, log, Expect); Languages(dir, log, Expect); Screens(dir, log, Expect);
            foreach (var (w, h, k) in new[] { (1920, 1080, 1f), (2560, 1440, 1f), (3840, 2160, 2f) }) { Speed(w, h, k, false, log); Speed(w, h, k, true, log); }
            Memory(log, Expect);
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

    /// The person's own keys: names, old settings, the window for them and the editor.
    static void Keys(string dir, Action<string, object, object> expect)
    {
        var was = App.Settings; App.Settings = new(); var main = Keymap.Mac ? KeyModifiers.Meta : KeyModifiers.Control; string m = Keymap.Mac ? "Cmd+" : "Ctrl+";
        expect("every key has a name, a Mac code and an X11 sign", string.Join(" ", Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).Concat(Enumerable.Range(0, 10).SelectMany(i => new[] { i.ToString(), "Num" + i })).Concat(Enumerable.Range(1, 15).Select(i => "F" + i)).Concat(new[] { "PrintScreen", "ScrollLock", "Pause", "Insert", "Home", "End", "PageUp", "PageDown", "Space", "Left", "Right", "Up", "Down", "Minus", "Equals", "LeftBracket", "RightBracket", "Semicolon", "Quote", "Comma", "Period", "Slash", "Backslash", "Backquote", "NumPlus", "NumMinus", "NumTimes", "NumSlash", "NumPeriod" })
            .Where(n => DeskKeys.X11Sign(n) == 0 || !DeskKeys.MacCodes.ContainsKey(n) && n is not ("PrintScreen" or "ScrollLock" or "Pause") || !DeskKeys.Has(n) || !Keymap.Set("save", n == "PrintScreen" ? "F1" : n is "Left" or "Right" or "Up" or "Down" ? "Ctrl+" + n : n, out _) && Keymap.Find(n) == null)), ""); App.Settings = new();
        foreach (var (key, place, name) in new[] { (Key.A, PhysicalKey.Q, "A"), (Key.None, PhysicalKey.Q, "Q"), (Key.None, PhysicalKey.Digit2, "2"), (Key.NumPad5, PhysicalKey.NumPad5, "Num5"), (Key.OemComma, PhysicalKey.Comma, "Comma"), (Key.None, PhysicalKey.BracketLeft, "LeftBracket"), (Key.None, PhysicalKey.PrintScreen, Keymap.Mac ? "F13" : "PrintScreen"), (Key.Back, PhysicalKey.Backspace, "Backspace"), (Key.LeftCtrl, PhysicalKey.ControlLeft, null) }) expect($"the name of {key} at {place}", DeskKeys.Name(key, place), name);
        var old = Settings.Read("{\"Hotkey\":\"pause\",\"ScreenHotkey\":\"\",\"AllHotkey\":\"shift-scroll\"}"); expect("the settings of older versions", (old.Hotkey, old.ScreenHotkey, old.AllHotkey, old.Keys.Count), ("Pause", "", "Shift+ScrollLock", 0)); expect("there an empty key was the default", Settings.Read("{\"Hotkey\":\"\"}").Hotkey, Keymap.Get("area").Default);
        expect("now it is no key", Settings.Read("{\"Hotkey\":\"\",\"Keys\":{\"save\":\"Q\"}}").Hotkey, "");

        string registered = null; var w = new KeysWindow(id => { registered = id; return id != "monitor"; }) { ShowActivated = false }; w.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); var (box, back) = w.Boxes["pencil"];
        void Press(KeyBox b, Key k, KeyModifiers mods = 0) => b.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = k, KeyModifiers = mods, Source = b }); string Text(KeyBox b) => b.Content as string; void Click(Avalonia.Controls.Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        expect("the button for the default is hidden", back.IsVisible, false); Click(box); expect("it waits", (box.Hears, Text(box), KeyBox.Open == box), (true, "Press the keys…", true)); Press(box, Key.Escape); expect("Esc changes nothing", (box.Hears, Text(box), w.IsVisible), (false, "2", true));
        Click(box); Press(box, Key.Enter); expect("after a wrong key it waits on", (box.Hears, Keymap.Of("pencil")), (true, "2")); Press(box, Key.P, main); expect("a key in use changes places", (box.Hears, Text(box), Text(w.Boxes["pin"].Box), back.IsVisible, w.Boxes["pin"].Reset.IsVisible), (false, Keymap.Title(m + "P"), "2", true, true));
        Click(w.Boxes["blur"].Box); Click(w.Boxes["save"].Box); expect("only one waits", (w.Boxes["blur"].Box.Hears, KeyBox.Open == w.Boxes["save"].Box), (false, true)); Press(w.Boxes["save"].Box, Key.Delete); expect("Delete: no key", (Text(w.Boxes["save"].Box), Keymap.Of("save")), ("No key", ""));
        var area = w.Boxes["area"].Box; Click(area); Press(area, Key.A); expect("a bare letter would disturb other programs", (area.Hears, Keymap.Changed("area")), (true, false)); Press(area, Key.F9); expect("a key that works everywhere is registered", (Text(area), registered), ("F9", "area"));
        Click(w.Boxes["monitor"].Box); Press(w.Boxes["monitor"].Box, Key.F8); expect("a key of another program", w.Said, "F8 is taken"); Click(box); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        using (var p = new Avalonia.Media.Imaging.RenderTargetBitmap(new((int)w.Bounds.Width, (int)w.Bounds.Height))) { p.Render(w); p.Save(Path.Combine(dir, "keys.png")); }
        Click(back); expect("one back to the default", (box.Hears, Text(box), back.IsVisible), (false, "2", false)); Click(w.All); expect("all back to the defaults", (App.Settings.Keys.Count, Keymap.Changed("area"), Text(area)), (0, false, Keymap.Title(Keymap.Get("area").Default))); w.Close(); expect("nothing waits after closing", KeyBox.Open, null);

        foreach (var (id, key) in new[] { ("blur", "Alt+B"), ("rect", "Q"), ("copy", "F2"), ("all", m == "Cmd+" ? "Shift+Cmd+M" : "Ctrl+Shift+M"), ("history", ""), ("undo", "Comma") }) expect($"{id} gets {key}", Keymap.Set(id, key, out _), true);
        using var page = Capture.New(1200, 700); page.Erase(SKColors.SteelBlue); string asked = null; bool history = false; var e = new Editor(page, 1, SKColors.Red, 4) { HistoryWanted = () => history = true }; e.ActionWanted = a => asked = a;
        void Save(string name) { using var b = Capture.New(e.W, e.H); using (var g = new SKCanvas(b)) e.Paint(g); File.WriteAllBytes(Path.Combine(dir, name + ".png"), Output.Png(b)); }
        void Hit(Key k, KeyModifiers mods = 0) => e.KeyDown(k, mods, DeskKeys.Name(k, PhysicalKey.None)); void Drag(int x1, int y1, int x2, int y2) { e.Move(new(x1, y1), false); e.Down(new(x1, y1), false); e.Move(new(x2, y2), false); e.Up(new(x2, y2)); }
        Save("own-keys-start"); Hit(Key.H); expect("a key that was taken away does nothing", history, false); Hit(Key.M, main | KeyModifiers.Shift); expect("the whole monitor", e.Selection, SKRectI.Create(0, 0, 1200, 700));
        Hit(Key.Q); Drag(300, 200, 400, 300); Hit(Key.Q); expect("the key again: the next figure", e.Own.Kind == Figure.Rect, false); Hit(Key.B, KeyModifiers.Alt); Drag(500, 200, 700, 300); expect("figure and blur", (e.ShapeCount, e.At(1).Tool), (2, Tool.Blur));
        Hit(Key.OemComma); expect("undo", e.ShapeCount, 1); Hit(Key.C, main); Hit(Key.D5); expect("the old keys are free", asked, null);
        Hit(Key.D7); Drag(300, 500, 300, 500); expect("letters are text", (e.KeyDown(Key.Q, 0, "Q"), e.KeyDown(Key.B, KeyModifiers.Alt, "B")), (false, false)); e.AddText("q"); e.Move(e.Center("copy"), false); Save("own-keys"); Hit(Key.F2); expect("copy with F2", asked, "copy"); e.Finish(); App.Settings = was;
    }

    /// A window with one click, the last area again, a QR code and the spotlight.
    static void Places(string dir, Action<string, object, object> expect)
    {
        SKBitmap Page(int w, int h) { var b = Capture.New(w, h); using var g = new SKCanvas(b); g.Clear(new SKColor(214, 224, 238)); using var t = TextPainter.Draw("Sample line of text", 18, SKColors.DimGray); for (int y = 20; y < h; y += 60) g.DrawBitmap(t, 60 + y % 7 * 90, y); return b; }
        void Save(Editor e, string name) { using var b = Capture.New(e.W, e.H); using (var g = new SKCanvas(b)) e.Paint(g); File.WriteAllBytes(Path.Combine(dir, name + ".png"), Output.Png(b)); }
        void Right(Editor e) => e.Down(new(5, 5), true); void Click(Editor e, int x, int y) { e.Move(new(x, y), false); e.Down(new(x, y), false); e.Up(new(x, y)); }
        void Drag(Editor e, int x1, int y1, int x2, int y2) { e.Move(new(x1, y1), false); e.Down(new(x1, y1), false); for (int i = 1; i <= 10; i++) e.Move(new(x1 + (x2 - x1) * i / 10, y1 + (y2 - y1) * i / 10), false); e.Up(new(x2, y2)); }
        SKRectI R(int x, int y, int w, int h) => SKRectI.Create(x, y, w, h); var windows = new List<SKRectI> { R(400, 300, 500, 400), R(200, 200, 1000, 600) };
        using (var page = Page(1920, 1080))
        {
            var next = new Queue<Action>(); var e = new Editor(page, 1, SKColors.Red, 4) { Windows = windows, LastArea = new[] { 500, 400, 200, 200 } };
            e.Move(new(500, 400), false); expect("the top window lights up", e.Aimed, windows[0]); e.Move(new(250, 250), false); expect("the one below", e.Aimed, windows[1]); Save(e, "window"); e.Move(new(50, 50), false); expect("no window there", e.Aimed, SKRectI.Empty);
            Click(e, 50, 50); expect("a click there takes nothing", e.HasSel, false); Click(e, 1000, 250); expect("a click takes the window", e.Selection, windows[1]); Right(e); expect("the right button lets it go", e.HasSel, false);
            Drag(e, 500, 400, 503, 402); expect("a click with a shaking hand", e.Selection, windows[0]); Right(e); Drag(e, 500, 400, 700, 650); expect("an area inside a window", e.Selection, R(500, 400, 200, 250)); Right(e);
            e.NextFrame = next.Enqueue; e.Move(new(250, 250), false); e.Move(new(500, 400), false); var seen = new HashSet<SKRectI>(); for (int i = 0; i < 400 && next.Count > 0; i++) { next.Dequeue()(); seen.Add(e.Aimed); Thread.Sleep(5); } expect($"the light glides, {seen.Count} steps", (seen.Count > 4, e.Aimed), (true, windows[0]));
            e.KeyDown(Key.R, false, false); expect("R takes the last area", e.Selection, R(500, 400, 200, 200)); Drag(e, 600, 500, 650, 520); expect("it can be moved", e.Selection, R(550, 420, 200, 200)); e.Finish();
        }
        foreach (var (last, want) in new[] { (new[] { 500, 400, 200, 200 }, R(500, 400, 100, 50)), (null, SKRectI.Empty), (new int[0], SKRectI.Empty), (new[] { 5000, 5, 10, 10 }, SKRectI.Empty), (new[] { 1, 2, -5, 9 }, SKRectI.Empty), (new[] { int.MaxValue, 0, int.MaxValue, 9 }, SKRectI.Empty) })
            using (var page = Page(600, 450)) { var e = new Editor(page, 1, SKColors.Red, 4) { LastArea = last }; e.KeyDown(Key.R, false, false); expect($"the last area {(last == null ? "none" : string.Join(",", last))} on a small monitor", e.Selection, want); e.Finish(); }

        using (var page = Page(1000, 700))
        {
            var code = QrMaker.Make(Encoding.UTF8.GetBytes(AboutWindow.Site), 4, 1, 2); using (var g = new SKCanvas(page)) using (var p = new SKPaint { Color = SKColors.White }) { g.DrawRect(380, 180, 240, 240, p); p.Color = SKColors.Black; for (int y = 0; y < 33; y++) for (int x = 0; x < 33; x++) if (code[x, y]) g.DrawRect(401 + x * 6, 201 + y * 6, 6, 6, p); }
            var e = new Editor(page, 1, SKColors.Red, 4); Drag(e, 300, 100, 703, 500); expect("a QR code is read", string.Join("|", Qr.Read(e.Gray(), e.Selection.Width, e.Selection.Height)), AboutWindow.Site); e.Finish();
        }
        foreach (var (text, link) in new[] { ("https://example.com/a?b=1", "https://example.com/a?b=1"), ("file:///etc/passwd", null), ("javascript:alert(1)", null), ("example.com", null), ("https://example.com and more", null) }) expect($"a link in a QR code: {text}", Qr.Link(text), link);

        using (var page = Page(1200, 700)) using (var as_ = Page(1200, 700))
        {
            var e = new Editor(page, 1, SKColors.Red, 4); Drag(e, 100, 100, 1100, 600); e.KeyDown(Key.D9, false, false); Drag(e, 150, 420, 400, 560); e.KeyDown(Key.S, false, false); Drag(e, 300, 200, 600, 500); e.KeyDown(Key.D4, false, false); Drag(e, 900, 250, 620, 300); expect("blur, spotlight, arrow", e.ShapeCount, 3);
            int Sum(SKColor c) => c.Red + c.Green + c.Blue; bool Half(SKColor a, SKColor b) => Math.Abs(Sum(a) * .51 + 17 - Sum(b)) < 12;
            using (var r = e.Render())
            {
                expect("inside the spotlight it is as it was, outside dark", (r.GetPixel(400, 150), Half(as_.GetPixel(1050, 550), r.GetPixel(950, 450)), Half(as_.GetPixel(301, 201), r.GetPixel(201, 101))), (as_.GetPixel(500, 250), true, true));
                expect("the blurred place is dark outside and bright inside, the arrow stays bright", (Sum(r.GetPixel(190, 400)) < 420, Sum(r.GetPixel(210, 380)) > 560, r.GetPixel(700, 168).Red > 200), (true, true, true));
            }
            e.KeyDown(Key.S, false, false); e.KeyDown(Key.S, false, false); expect("the key again: an ellipse", e.LightKind, Figure.Ellipse); Drag(e, 700, 350, 1000, 550); expect("two lights", (e.ShapeCount, e.At(3).Kind), (4, Figure.Ellipse));
            e.KeyDown(Key.D1, false, false); Drag(e, 450, 350, 470, 360); expect("a light moves by its middle", (e.Picked.Tool, e.At(1).Frame), (Tool.Spotlight, R(320, 210, 300, 300))); var b = e.BeamAt(Figure.Ellipse); Click(e, b.X, b.Y); expect("and becomes an ellipse", e.At(1).Kind, Figure.Ellipse); Save(e, "spotlight");
            e.KeyDown(Key.D0, false, false); Click(e, 470, 360); expect("the eraser inside a light keeps it", e.ShapeCount, 4); Click(e, 470, 210); expect("on its edge it removes it", e.ShapeCount, 3); for (int i = 0; i < 20; i++) e.KeyDown(Key.Z, true, false);
            using (var r = e.Render()) expect("everything undone, nothing is dark", (e.ShapeCount, r.GetPixel(950, 450)), (0, as_.GetPixel(1050, 550))); e.Finish();
        }
        using (var b = App.Dotted(true)) { expect("the dot on the icon", b.GetPixel(b.Width * 3 / 4, b.Height * 3 / 4), new SKColor(255, 82, 60)); File.WriteAllBytes(Path.Combine(dir, "icon-dot.png"), Output.Png(b)); }
    }

    /// All texts are translated and fit, in every language.
    static void Languages(string dir, StringBuilder log, Action<string, object, object> expect)
    {
        foreach (var (tag, id) in new[] { ("zh_TW.UTF-8", "zh-Hant"), ("zh-Hans-CN", "zh-Hans"), ("nn:en", "nb"), ("de_AT.UTF-8@euro", "de"), ("C.UTF-8", "en"), ("", "en"), ("ru_RU.UTF-8", "ru") }) expect($"the language for \"{tag}\"", L.Find(tag), id);
        string site = Updates.Page.Replace("latest", "tag/"); expect("the newest version is read", Updates.Parse(site + "v1.10.2"), new Version(1, 10, 2, 0));
        foreach (var bad in new[] { null, site + "v1.4.0-beta", site + "v1.4.0/../x", "https://example.com/releases/tag/v9.9.9" }) expect("other addresses are not a version", Updates.Parse(bad), null);
        expect("a newer version is newer, the same is not", (Updates.Parse(site + $"v{Updates.Current.ToString(3)}") > Updates.Current, Updates.Parse(site + "v99.0.0") > Updates.Current), (false, true));

        var to = Path.Combine(dir, "languages"); Directory.CreateDirectory(to); var was = App.Settings; App.Settings = new(); int wrong = 0, texts = 0;
        using var bg = Capture.New(1400, 900); using (var g = new SKCanvas(bg)) g.Clear(SKColors.SteelBlue);
        using (var a = Capture.New(400, 300)) using (var b = Capture.New(400, 300)) using (var c = Capture.New(300, 400))
        {
            a.Erase(SKColors.White); b.Erase(SKColors.White); using (var g = new SKCanvas(b)) using (var p = new SKPaint { Color = SKColors.Black }) g.DrawRect(100, 100, 20, 30, p);
            double same = Mac.Difference(a, a), cursor = Mac.Difference(a, b), size = Mac.Difference(a, c); b.Erase(SKColors.Navy); double other = Mac.Difference(a, b);
            expect("the same monitor is recognized", (same == 0, cursor is > 0 and < .02, size, other), (true, true, 1.0, 1.0));
        }
        foreach (var w in new[] { Avalonia.Media.FontWeight.Bold, Avalonia.Media.FontWeight.Normal, Avalonia.Media.FontWeight.Bold }) using (var l = new Avalonia.Media.TextFormatting.TextLayout("نسخ", new Avalonia.Media.Typeface(Avalonia.Media.FontFamily.Default, Avalonia.Media.FontStyle.Normal, w), 14, Avalonia.Media.Brushes.Black)) log.AppendLine($"     Arabic, {w}: " + (TextPainter.Boxes(l) is { Length: > 0 } x ? "empty boxes: " + x : "fine"));
        foreach (var (id, _) in L.All)
        {
            L.Use(id); if (L.Id != id) { expect("language " + id, L.Id, id); continue; }
            void Bad(string what) { if (wrong++ < 30) log.AppendLine($"     {id}: {what}"); }
            var e = new Editor(bg, 1, SKColors.Red, 4) { Windows = new() { new(900, 500, 1300, 800) }, LastArea = new[] { 10, 10, 200, 200 } }; foreach (var t in e.TooLong()) Bad("hint too long: " + t);
            void Save(string name) { using var b = Capture.New(e.W, e.H); using (var g = new SKCanvas(b)) e.Paint(g); File.WriteAllBytes(Path.Combine(to, $"{id}-{name}.png"), Output.Png(b)); }
            foreach (var t in L.Texts) foreach (bool bold in new[] { true, false }) if (TextPainter.Boxes(t, bold) is { Length: > 0 } boxes) Bad($"empty boxes{(bold ? " in bold" : "")}: {boxes}");
            Save("start"); e.Down(new(200, 150), false); e.Move(new(1200, 600), false); e.Up(new(1200, 600)); e.KeyDown(Key.D5, false, false); e.Move(e.Center("ocr"), false); Save("editor"); e.Finish();
            void Window(Avalonia.Controls.Window w, string name)
            {
                w.ShowActivated = false; w.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                foreach (var t in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.TextBlock>())
                {
                    if (string.IsNullOrEmpty(t.Text) || !t.IsVisible) continue; texts++;
                    if (TextPainter.Boxes(t.TextLayout) is { Length: > 0 } boxes) Bad($"{name} has empty boxes: {boxes}");
                    if (t.TextLayout.Width > t.Bounds.Width + 1 || t.TextLayout.Height > t.Bounds.Height + 1 || t.TextLayout.TextLines.Any(l => l.HasCollapsed)) Bad($"{name} does not fit: {t.Text}");
                }
                using (var p = new Avalonia.Media.Imaging.RenderTargetBitmap(new((int)Math.Max(1, w.Bounds.Width), (int)Math.Max(1, w.Bounds.Height)))) { p.Render(w); p.Save(Path.Combine(to, $"{id}-{name}.png")); }
                w.Close();
            }
            var about = new AboutWindow(); about.Say(L.T("You have the newest version", "У вас самая новая версия")); Window(about, "about"); Window(new NewsWindow(News.Since("")), "news"); Window(new LightWindow(() => { }), "light"); App.Settings.Keys = new() { ["blur"] = "F9", ["undo"] = "" }; Window(new KeysWindow(_ => true), "keys"); App.Settings.Keys = null;
            foreach (var (command, key) in new[] { ("area", "A"), ("save", "Esc"), ("save", "F13"), ("line", "4") }) { Keymap.Set(command, key, out var said); if (said != null && TextPainter.Width(said, 13, false) > 2 * 600) Bad("the answer about a key is too long: " + said); } App.Settings.Keys = null;
            Window(new ColorWindow(0xD9699F, _ => { }), "color"); Window(new TextWindow("NitSnap 123"), "text"); Window(new TextWindow(AboutWindow.Site, true), "code"); Window(new HistoryWindow(_ => { }), "history"); var all = new SKRect(0, 0, 100, 100);
            foreach (bool many in new[] { false, true }) Window(new Toast(bg, many ? L.T("All monitors are copied", "Все экраны скопированы") : L.T("The monitor is copied", "Экран скопирован"), L.Ltr("1400 × 900") + "\n" + L.T("Click to show the file", "Нажмите, чтобы показать файл"), () => { }, about.Screens, all, 9), many ? "toast" : "toast1");
            Window(new Toast(null, L.T("Screenshots are saved to a folder", "Снимки сохраняются в папку"), "/home/user/Pictures/NitSnap\n" + L.T("You can change this in the icon menu.", "Изменить это можно в меню значка."), () => { }, about.Screens, all, 9), "saved");
            Window(new Toast(null, L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", "1.5.0"), L.T("Click to open the download page", "Нажмите, чтобы открыть страницу загрузки"), () => { }, about.Screens, all, 9), "update");
        }
        expect("an empty box is noticed", TextPainter.Boxes("a\u0378", true) != "" && TextPainter.Boxes("a", true) == "", true);
        foreach (var t in new[] { "نسخ", "העתק", "คัดลอก", "कॉपी", "コピー" }) log.AppendLine($"     bold \"{t}\" is drawn with {TextPainter.Bold(t).FontFamily.Name}, {TextPainter.Bold(t).Weight}");
        expect($"{texts} texts in {L.All.Length} languages do not fit or have empty boxes", wrong, 0); expect("texts without a translation", string.Join(" | ", L.Missing), "");
        L.Use("en"); App.Settings = was;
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

    /// Ten screenshots of a 4K monitor one after another: the memory must come back at once, not when the program happens to clean up.
    static void Memory(StringBuilder log, Action<string, object, object> expect)
    {
        long Now() { using var p = System.Diagnostics.Process.GetCurrentProcess(); return p.WorkingSet64 >> 20; }
        GC.Collect(); GC.WaitForPendingFinalizers(); long first = 0, last = 0;
        for (int i = 0; i < 10; i++)
        {
            var shot = Capture.New(3840, 2160); using (var g = new SKCanvas(shot)) g.Clear(SKColors.SteelBlue);
            var e = new Editor(shot, 2, SKColors.Red, 4); e.Down(new(200, 200), false); e.Move(new(3600, 1700), false); e.Up(new(3600, 1700)); e.KeyDown(Key.D9, false, false); e.Down(new(300, 300), false); e.Move(new(900, 500), false); e.Up(new(900, 500));
            using (var b = Capture.New(3840, 2160)) using (var g = new SKCanvas(b)) e.Paint(g); using (var r = e.Render()) Output.Png(r);
            e.Free(); Thread.Sleep(400); last = Now(); if (i == 0) first = last;
        }
        log.AppendLine($"     memory after the first 4K screenshot {first} MB, after ten {last} MB, of this {GC.GetTotalMemory(false) >> 20} MB in use by .NET, {GC.GetGCMemoryInfo().TotalCommittedBytes >> 20} MB kept by it"); expect("the memory of the pictures comes back", last - first < 200, true);
    }

    /// The bar and its options on monitors of all sizes: nothing may stick out or lie on something else.
    static void Screens(string dir, StringBuilder log, Action<string, object, object> expect)
    {
        var to = Path.Combine(dir, "screens"); Directory.CreateDirectory(to); int wrong = 0, places = 0;
        foreach (var (w, h, k) in new[] { (1024, 768, 1f), (1280, 720, 1f), (1366, 768, 1f), (1920, 1080, 1f), (768, 1366, 1f), (1080, 1920, 1f), (1280, 800, 1.25f), (1920, 1080, 1.5f), (1080, 1920, 1.5f), (1280, 720, 2f), (1024, 768, 2f), (2560, 1600, 2f), (2880, 1800, 2f), (3840, 2160, 2f), (2160, 3840, 2f), (3840, 2160, 3f) })
        {
            using var bg = Capture.New(w, h); using (var g = new SKCanvas(bg)) g.Clear(SKColors.SteelBlue);
            foreach (var lang in new[] { "en", "de", "ru" })
            {
                L.Use(lang); var e = new Editor(bg, k, SKColors.Red, 4);
                foreach (var (x1, y1, x2, y2) in new[] { (.1, .1, .5, .4), (0, 0, 1, 1), (.9, .9, .99, .99), (.01, .01, .1, .1), (.4, .02, .6, .98) })
                {
                    e.KeyDown(Key.A, true, false); e.Down(new(0, 0), true); SKPointI a = new((int)(w * x1), (int)(h * y1)), b = new((int)(w * x2), (int)(h * y2)); e.Down(a, false); e.Move(b, false); e.Up(b);
                    foreach (var key in new[] { Key.D1, Key.D2, Key.D5, Key.E, Key.S }) { e.KeyDown(key, false, false); places++; var bad = e.Misplaced(); if (bad != "" && wrong++ < 10) log.AppendLine($"     {w}x{h} at {k} {lang} {key}: {bad}"); if (key is Key.E or Key.D5 && x1 == .1 && lang == "ru") { using var p = Capture.New(w, h); using (var g = new SKCanvas(p)) e.Paint(g); File.WriteAllBytes(Path.Combine(to, $"{w}x{h}-{k * 100}-{key}.png"), Output.Png(p)); } }
                    e.KeyDown(Key.D1, false, false);
                }
                e.Finish();
            }
        }
        L.Use("en"); expect($"{places} places of the panels are wrong", wrong, 0);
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
        e.KeyDown(Key.D9, false, false); Drag("blur", .35, .35, .7, .65); e.KeyDown(Key.S, false, false); Drag("spotlight", .3, .3, .7, .65); log.AppendLine(line.ToString()); e.Finish();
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
        foreach (var (id, own) in Accents.All.Select(a => (a.Id, "")).Append((Accents.Own, "#FFE14D")))
        {
            App.Settings.Accent = id; App.Settings.OwnAccent = own; Look.Paint(); int c = Accents.Of(id, own);
            expect(x + $"the color {id}", (Look.Accent, Look.OnAccent), (Look.Rgb(c), id == Accents.Own ? Look.Rgb(0x1B1C1F) : SKColors.White)); Save("color-" + id);
        }
        App.Settings.Accent = "blue"; App.Settings.OwnAccent = ""; Look.Paint();
        Pressed(Key.Delete); expect(x + "Delete removes it", e.ShapeCount, 5); e.KeyDown(Key.Z, true, false); expect(x + "and undo brings it back", e.ShapeCount, 6);
        Click(Pt(580, 300)); Pressed(Key.Escape); expect(x + "Esc first lets it go", (closed, e.Picked == null), (false, true));
        for (int i = 0; i < 40; i++) e.KeyDown(Key.Z, true, false);
        // The figures, the same key for the next one, and the remembered choice.
        Pressed(Key.Escape); closed = false; if (e.ShapeCount != 0) expect(x + "empty", e.ShapeCount, 0); Pressed(Key.D1); Pressed(Key.D5); int at = 420;
        for (int i = 0; i < Figures.All.Length; i++, at += 125) { if (i > 0) Pressed(Key.D5); Drag(at, 230, at + 100, 310); expect(x + $"the key again draws the next figure, {Figures.All[i]}", e.At(i).Kind, Figures.All[i]); }
        Pressed(Key.D5); expect(x + "after the last one comes the first", e.Own.Kind, Figure.Rect); at = 420;
        for (int i = 0; i < Figures.All.Length; i++, at += 125) { var p = Figures.Outline(Figures.All[i], S(at), S(230), S(100), S(80), 40 * k)[0]; expect(x + $"{Figures.All[i]}: the line is touched, the middle and the outside are not", (e.At(i).Hit(new((int)p.X, (int)p.Y), 3), e.At(i).Hit(Pt(at + 50, 270), 5), e.At(i).Hit(Pt(at - 11, 270), 3)), (true, false, false)); }
        Click(e.Center(Figure.Star)); Drag(420, 400, 560, 540); expect(x + "a click on the star draws a star", e.At(6).Kind, Figure.Star);
        Use(Tool.Arrow); e.Wheel(1); var mine = e.Own; Drag(620, 520, 760, 420); expect(x + "one thickness for all tools", e.At(7).Width, (float)mine.Thickness);
        e.Wheel(1); e.Wheel(1); mine = e.Own; Pressed(Key.D1); Click(Pt(420 + 3 * 125 + 50, 230)); expect(x + "a chosen triangle shows its own figure and thickness", (e.Picked?.Kind ?? Figure.Rect, e.Now.Kind, e.Now.Thickness != mine.Thickness), (Figure.Triangle, Figure.Triangle, true));
        Click(e.Center(Figure.Diamond)); expect(x + "a chosen figure can become another", e.At(3).Kind, Figure.Diamond); Save("figures");
        Pressed(Key.Escape); expect(x + "afterwards the person's thickness is back", (e.Now.Thickness, e.Now.Kind), (mine.Thickness, Figure.Diamond)); for (int i = 0; i < 40; i++) e.KeyDown(Key.Z, true, false);
        // Emoji: chosen, put, moved, enlarged, replaced, erased and remembered.
        closed = false; Pressed(Key.E); Click(e.CenterOf("🔥")); Click(Pt(500, 400)); Drag(700, 400, 760, 420); expect(x + "two emoji", (e.ShapeCount, e.At(0).Text, e.At(1).P[0], e.Own.Emoji), (2, "🔥", Pt(760, 420), "🔥")); int wide = Box(0).Width;
        using (var r = e.Render()) { int colored = 0; for (int py = S(170); py < S(230); py++) for (int px = S(70); px < S(130); px++) { var c = r.GetPixel(px, py); if (c.Red > c.Blue + 80) colored++; } expect(x + "the fire is in color", (ColorText.Works, colored > 300), (true, true)); }
        Click(e.CenterOf("❤️")); Pressed(Key.D1); Click(Pt(500, 400)); Tug(4, 60, 60); expect(x + "a corner enlarges it around the center", Near(Box(0).Width, wide + 120 * k) && e.At(0).P[0] == Pt(500, 400), true);
        Drag(500, 400, 520, 430); expect(x + "it moves", e.At(0).P[0], Pt(520, 430)); Click(e.CenterOf("🚀")); expect(x + "a chosen emoji becomes another", (e.At(0).Text, e.At(1).Text), ("🚀", "🔥")); Save("emoji");
        Pressed(Key.D0); Click(Pt(760, 420)); expect(x + "the eraser removes an emoji", e.ShapeCount, 1); e.KeyDown(Key.Z, true, false); expect(x + "undo brings it back", e.ShapeCount, 2); for (int i = 0; i < 20; i++) e.KeyDown(Key.Z, true, false);
        foreach (var (w, h, level) in new[] { (300, 20, 0), (900, 80, 0), (900, 160, 1), (400, 300, 2), (900, 600, 3), (3000, 2000, 4) }) expect(x + $"the blur of {w} x {h}", Blurs.Level(new SKRectI(0, 0, w, h), 16), level);
        foreach (var (typed, left) in new[] { ("ab", "a"), ("a😀", "a"), ("a❤️", "a"), ("a👍🏽", "a") }) expect(x + $"Backspace after \"{typed}\"", Emoji.Cut(typed), left);
        Pressed(Key.Escape); expect(x + "Esc closes", closed, true);
        e.Finish();
    }
}

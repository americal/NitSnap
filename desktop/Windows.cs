using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace NitSnap;

/// Draws typed text. Avalonia lays it out, so every language works, also right to left.
static class TextPainter
{
    static readonly Typeface thick = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), plain = new(FontFamily.Default);
    static readonly Typeface[] bolds = { thick, new(new FontFamily("Geeza Pro"), FontStyle.Normal, FontWeight.Bold), plain }; static readonly Dictionary<string, Typeface> faces = new();
    /// The fonts for letters that the main font does not have. The Mac would choose one for Arabic that cannot be drawn.
    public static FontManagerOptions Fonts => new() { FontFallbacks = OperatingSystem.IsMacOS() ? new[] { new FontFallback { FontFamily = new FontFamily("Geeza Pro"), UnicodeRange = UnicodeRange.Parse("U+0600-06FF, U+0750-077F, U+FB50-FDFF, U+FE70-FEFF") } } : Array.Empty<FontFallback>() };
    static TextLayout Layout(string s, float size, IBrush b, bool bold) => new(s, bold ? Bold(s) : plain, size, b);

    /// The Mac offers a bold font for Arabic that draws empty boxes. So a bold font is taken only if it really has all the letters.
    public static Typeface Bold(string s)
    {
        if (string.IsNullOrEmpty(s) || s.All(c => c < '\u0590')) return thick;
        if (faces.TryGetValue(s, out var f)) return f; if (faces.Count > 500) faces.Clear();
        for (int i = 0; i < 2; i++) foreach (var t in bolds) { using var l = new TextLayout(s, t, 14, Brushes.Black); if (Boxes(l) == "") return faces[s] = t; } // the first question about a font can fail
        return thick;
    }
    public static string Boxes(string s, bool bold) { using var l = Layout(s, 14, Brushes.Black, bold); return Boxes(l); }
    /// The letters that would be drawn as empty boxes, with the name of the font.
    public static string Boxes(TextLayout l)
    {
        var bad = new List<string>();
        foreach (var r in l.TextLines.SelectMany(x => x.TextRuns).OfType<ShapedTextRun>())
        {
            var text = r.Text.ToString(); var font = r.GlyphRun.GlyphTypeface.FamilyName; bool last = font.Contains("LastResort", StringComparison.OrdinalIgnoreCase); int start = r.GlyphRun.GlyphInfos.Count == 0 ? 0 : r.GlyphRun.GlyphInfos.Min(g => g.GlyphCluster);
            foreach (var g in r.GlyphRun.GlyphInfos)
            {
                int i = g.GlyphCluster - start; char c = i >= 0 && i < text.Length ? text[i] : '?';
                if ((last || g.GlyphIndex == 0) && !char.IsControl(c) && !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format) bad.Add($"{c} U+{(int)c:X4} {font}");
            }
        }
        return string.Join(", ", bad.Distinct());
    }

    public static float Width(string s, float size, bool bold = true) { if (s == "") return 0; using var l = Layout(s, size, Brushes.Black, bold); return (float)l.WidthIncludingTrailingWhitespace; }

    public static SKBitmap Draw(string s, float size, SKColor c, bool bold = true)
    {
        using var l = Layout(s, size, new SolidColorBrush(Color.FromRgb(c.Red, c.Green, c.Blue)), bold);
        var px = new PixelSize(Math.Max(1, (int)Math.Ceiling(l.WidthIncludingTrailingWhitespace) + 2), Math.Max(1, (int)Math.Ceiling(l.Height)));
        using var t = new RenderTargetBitmap(px); using (var g = t.CreateDrawingContext()) using (g.PushRenderOptions(new RenderOptions { TextRenderingMode = TextRenderingMode.Antialias })) l.Draw(g, default);
        var b = Capture.New(px.Width, px.Height);
        bool rgba = t.Format == PixelFormats.Rgba8888;
        t.CopyPixels(new PixelRect(px), b.GetPixels(), b.ByteCount, b.RowBytes);
        if (rgba) unsafe { var p = (byte*)b.GetPixels(); for (int i = 0; i < b.ByteCount; i += 4) (p[i], p[i + 2]) = (p[i + 2], p[i]); }
        b.SetImmutable(); return b; // drawn without copying
    }
}

/// Shows the editor and passes the mouse and the keyboard to it.
class Surface : Control
{
    readonly Editor ed; StandardCursorType? shown; long asked; int frames, late;
    public Surface(Editor e)
    {
        ed = e; Focusable = true;
        ed.Changed = () =>
        {
            if (shown != ed.Cursor) { shown = ed.Cursor; Cursor = new Cursor(ed.Cursor); }
            if (ed.InMotion) Interlocked.CompareExchange(ref asked, Stopwatch.GetTimestamp(), 0);
            InvalidateVisual();
        };
        ed.NextFrame = f => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => f());
    }
    /// Called on the drawing thread: how long did the mouse wait for its picture?
    void Drawn()
    {
        long t = Interlocked.Exchange(ref asked, 0); if (t == 0) return;
        frames++; if (Stopwatch.GetElapsedTime(t).TotalMilliseconds > 34) late++;
    }
    /// A third of the pictures came later than a thirtieth of a second.
    public bool Slow => frames >= 20 && late * 3 >= frames;
    public string Report => $"{frames} pictures while dragging, {late} late";

    SKPointI At(PointerEventArgs e) { var p = e.GetPosition(this); return new((int)(p.X * ed.W / Bounds.Width), (int)(p.Y * ed.H / Bounds.Height)); }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var u = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if (u is PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.RightButtonPressed) ed.Down(At(e), u == PointerUpdateKind.RightButtonPressed);
        e.Handled = true; Focus();
    }
    protected override void OnPointerMoved(PointerEventArgs e) => ed.Move(At(e), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { if (e.InitialPressMouseButton == MouseButton.Left) ed.Up(At(e)); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => ed.Wheel(e.Delta.Y);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool cmd = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 && !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (ed.KeyDown(Latin(e), cmd, e.KeyModifiers.HasFlag(KeyModifiers.Shift))) e.Handled = true;
    }
    protected override void OnTextInput(TextInputEventArgs e) { ed.AddText(e.Text); e.Handled = true; }

    /// The shortcuts must work in any keyboard layout.
    static Key Latin(KeyEventArgs e)
    {
        if (e.Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9) return e.Key;
        var n = e.PhysicalKey.ToString(); if (n.StartsWith("Digit")) n = "D" + n[5..];
        return (n.Length == 1 || n.Length == 2 && n[0] == 'D') && Enum.TryParse<Key>(n, out var k) ? k : e.Key;
    }

    public override void Render(DrawingContext c)
    {
        using var rec = new SKPictureRecorder(); ed.Paint(rec.BeginRecording(new SKRect(0, 0, ed.W, ed.H)));
        c.Custom(new Op(this, new Rect(Bounds.Size), rec.EndRecording(), ed.W, ed.H));
    }

    /// The picture is recorded on the window's thread and played on the drawing thread.
    sealed class Op : ICustomDrawOperation
    {
        readonly Surface to; readonly SKPicture pic; readonly int w, h;
        public Op(Surface s, Rect b, SKPicture p, int w, int h) { to = s; Bounds = b; pic = p; this.w = w; this.h = h; }
        public Rect Bounds { get; }
        public bool HitTest(Point p) => Bounds.Contains(p);
        public bool Equals(ICustomDrawOperation o) => false;
        public void Dispose() => pic.Dispose();
        public void Render(ImmediateDrawingContext c)
        {
            if (c.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } f) return;
            using var lease = f.Lease(); var g = lease.SkCanvas;
            g.Save(); g.Scale((float)(Bounds.Width / w), (float)(Bounds.Height / h)); g.DrawPicture(pic); g.Restore(); to.Drawn();
        }
    }
}

class OverlayWindow : Window
{
    readonly Shot shot; readonly Editor ed; readonly TaskCompletionSource closed = new();
    /// What to do after the window closes.
    public SKBitmap Done; public bool Copy, Pin; public SKPoint PinAt; public string OcrText; public bool IsCode, OpenHistory, Slow;
    /// The key a second time: the last area again.
    public void Repeat() { if (!ed.HasSel) ed.Repeat(); }
    /// The screenshot is finished, its place can be asked for again.
    void Finish() { var r = ed.Selection; App.Settings.LastArea = new[] { r.Left, r.Top, r.Width, r.Height }; Close(); }

    public OverlayWindow(Shot s, List<SKRectI> windows = null)
    {
        shot = s; ed = new Editor(s.Image, s.Scale, new SKColor(App.Settings.Color), App.Settings.Thickness, Figures.Parse(App.Settings.Figure), App.Settings.Emoji) { Light = App.Settings.LightMode == "on", Windows = windows ?? new(), LastArea = App.Settings.LastArea, OwnBeam = Figures.Parse(App.Settings.Spotlight) };
        Title = "NitSnap"; SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false; Background = Brushes.Black;
        var view = new Surface(ed); Content = view;
        ed.Closing = Close; ed.HistoryWanted = () => { OpenHistory = true; Close(); };
        ed.ColorPicked = hex => Do(async () => { await Output.CopyText(this, hex); ed.Say(L.T("Copied ", "Скопировано ") + hex); });
        ed.PasteWanted = () => Do(async () => ed.AddText(await Clipboard.TryGetTextAsync()));
        ed.ActionWanted = a => Do(() => Act(a));

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint((int)s.Area.Left, (int)s.Area.Top);
        double z = OperatingSystem.IsMacOS() ? 1 : s.Scale; Width = s.Area.Width / z; Height = s.Area.Height / z;
        if (OperatingSystem.IsLinux()) WindowState = WindowState.FullScreen;
        Opened += (_, _) =>
        {
            if (OperatingSystem.IsMacOS() && NsWindow != IntPtr.Zero) Mac.Cover(NsWindow, s.Area);
            Frames.Start(ed.Light); Activate(); view.Focus();
            Dispatcher.UIThread.Post(() => { Activate(); view.Focus(); App.Log($"window {ClientSize} at {Position}, scale {RenderScaling}"); }, DispatcherPriority.Background);
        };
        Closed += (_, _) =>
        {
            Frames.Stop(); Slow = view.Slow; App.Log(view.Report);
            ed.Free(); App.Settings.Color = (uint)ed.Own.Color; App.Settings.Thickness = ed.Own.Thickness; App.Settings.Figure = ed.Own.Kind.ToString(); App.Settings.Emoji = ed.Own.Emoji; App.Settings.Spotlight = ed.OwnBeam.ToString(); App.Settings.Save(); closed.TrySetResult();
        };
    }
    IntPtr NsWindow => (TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? IntPtr.Zero;
    public Task Run() { Show(); return closed.Task; }

    async void Do(Func<Task> f) { try { await f(); } catch (Exception ex) { App.Log(ex.ToString()); ed.Busy = false; ed.Say(ex.Message); } }

    async Task Act(string a)
    {
        if (a is "copy" or "pin") // the window goes away at once, the copying follows
        {
            PinAt = new(shot.Area.Left + ed.SelectionAt.X / Unit, shot.Area.Top + ed.SelectionAt.Y / Unit); Done = ed.Render(); Copy = a == "copy"; Pin = !Copy; Finish(); return;
        }
        using var b = ed.Render();
        switch (a)
        {
            case "save":
                ed.Busy = true; Topmost = false; if (OperatingSystem.IsMacOS()) Mac.Level(NsWindow, 0);
                bool ok = await Output.SaveAs(this, b);
                ed.Busy = false;
                if (ok) { Finish(); await Task.Run(() => Output.Remember(b)); }
                else { Topmost = true; if (OperatingSystem.IsMacOS()) Mac.Level(NsWindow, 1000); Activate(); }
                break;
            case "ocr":
                ed.Busy = true; ed.Say(L.T("Reading the text…", "Распознаю текст…"), true); var gray = ed.Gray(); var size = ed.Selection.Size; string[] codes; // a code first: letters would be found in its pattern too
                try { codes = await Task.Run(() => Qr.Read(gray, size.Width, size.Height)); } finally { ed.Busy = false; }
                if (!IsVisible) return;
                if (codes.Length > 0) { OcrText = string.Join("\n\n", codes); IsCode = true; await Output.CopyText(this, OcrText); Finish(); return; }
                if (!Ocr.Available) { ed.Say(L.T("To read text, install the tesseract-ocr package", "Для распознавания установите пакет tesseract-ocr")); return; }
                ed.Busy = true; ed.Say(L.T("Reading the text…", "Распознаю текст…"), true);
                string text = null; bool failed = false;
                try { text = await Task.Run(() => Ocr.Read(b)); } catch (Exception ex) { failed = true; App.Log("ocr: " + ex); }
                ed.Busy = false;
                if (!IsVisible) return;
                if (failed) ed.Say(L.T("Could not read the text", "Не удалось распознать текст"));
                else if (string.IsNullOrWhiteSpace(text)) ed.Say(L.T("No text found", "Текст не найден"));
                else { await Output.CopyText(this, text); OcrText = text; Finish(); }
                break;
        }
    }
    float Unit => shot.Image.Width / shot.Area.Width; // pixels of the picture in one unit of the desktop
}

/// Dark windows with the same buttons.
abstract class Dialog : Window
{
    internal static IBrush Of(SKColor c) => new SolidColorBrush(Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue));
    protected static IBrush Back => Of(Look.Back); protected static IBrush Card => Of(Look.Card); protected static IBrush Ink => Of(Look.Ink); protected static IBrush Muted => Of(Look.Muted); protected static IBrush Accent => Of(Look.Accent);
    protected Dialog()
    {
        if (L.RightToLeft) FlowDirection = FlowDirection.RightToLeft;
        Background = Back; Foreground = Ink; Topmost = true; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        using (var s = typeof(App).Assembly.GetManifestResourceStream("logo.png")) Icon = new WindowIcon(s);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Opened += (_, _) => { if (ShowActivated) Activate(); };
    }
    protected static Button Btn(string text, bool main, Action act)
    {
        var b = new Button { Content = text, Background = main ? Accent : Card, Foreground = main ? Of(Look.OnAccent) : Ink, Padding = new Thickness(18, 8), CornerRadius = new CornerRadius(8) };
        b.Click += (_, _) => act(); return b;
    }
    protected static WrapPanel Bar(params Control[] c) { var p = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) }; foreach (var b in c) b.Margin = new Thickness(0, 4, 8, 0); p.Children.AddRange(c); DockPanel.SetDock(p, Dock.Bottom); return p; }
}

class MessageWindow : Dialog
{
    public MessageWindow(string title, string text)
    {
        Title = title; Width = 500; SizeToContent = SizeToContent.Height; CanResize = false;
        Content = new DockPanel { Margin = new Thickness(22), Children = { Bar(Btn("OK", true, Close)), new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Ink } } };
    }
}

/// The system dialogs for a folder and for a file need a window to belong to.
class FolderWindow : Dialog
{
    public FolderWindow()
    {
        Title = "NitSnap"; Width = 460; Height = 130; CanResize = false;
        Content = new TextBlock { Margin = new Thickness(22), TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Muted, Text = L.T("Screenshots: ", "Снимки: ") + App.Settings.Folder };
    }
    /// null if nothing was chosen.
    public async Task<string> Choose()
    {
        try { Output.Folder(App.Settings.Folder); } catch { }
        var got = await StorageProvider.OpenFolderPickerAsync(new() { Title = L.T("Folder for screenshots", "Папка для снимков"), SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(new Uri(App.Settings.Folder)) });
        return got.Count > 0 && got[0].Path.IsFile ? got[0].Path.LocalPath : null;
    }
}

/// A small note in the corner of the monitor. It does not take the keyboard and goes away by itself.
class Toast : Window
{
    public Toast(SKBitmap img, string title, string text, Action click, Screens screens, SKRect area, double seconds)
    {
        Title = "NitSnap"; SystemDecorations = SystemDecorations.None; Topmost = true; ShowInTaskbar = false; ShowActivated = false; CanResize = false; Width = 370; Height = 96; Background = Dialog.Of(Look.Back); Cursor = new Cursor(StandardCursorType.Hand);
        if (L.RightToLeft) FlowDirection = FlowDirection.RightToLeft;
        double room = Width - 30 - (img != null ? 124 : 0), big = 14, small_ = 12; while (big > 10 && TextPainter.Width(title, (float)big) > room) big -= .5; while (small_ > 9 && text.Split('\n').Any(t => TextPainter.Width(t, (float)small_, false) > room * (img != null ? 1 : 2))) small_ -= .5;
        var lines = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Children = {
            new TextBlock { Text = title, FontSize = big, FontFamily = TextPainter.Bold(title).FontFamily, FontWeight = TextPainter.Bold(title).Weight, Foreground = Dialog.Of(Look.Ink), TextTrimming = TextTrimming.CharacterEllipsis }, new TextBlock { Text = text, FontSize = small_, Foreground = Dialog.Of(Look.Muted), TextWrapping = TextWrapping.Wrap, MaxLines = 3 } } };
        var row = new DockPanel();
        if (img != null)
        {
            float k = Math.Min(224f / img.Width, 144f / img.Height); using var small = Capture.New(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k))); img.ScalePixels(small, SKFilterQuality.High);
            var view = new Image { Source = Output.View(small), Width = 112, Height = 72, Margin = new Thickness(12, 0, 0, 0) }; DockPanel.SetDock(view, Dock.Left); row.Children.Add(view);
        }
        row.Children.Add(lines); Content = new Border { BorderBrush = Dialog.Of(Look.Card), BorderThickness = new Thickness(1), Child = row };
        var s = screens.All.FirstOrDefault(x => x.Bounds.Contains(new PixelPoint((int)area.Left + 1, (int)area.Top + 1))) ?? screens.Primary ?? screens.All[0]; double u = OperatingSystem.IsMacOS() ? 1 : s.Scaling;
        WindowStartupLocation = WindowStartupLocation.Manual; Position = new PixelPoint((int)(s.WorkingArea.Right - (Width + 16) * u), (int)(s.WorkingArea.Bottom - (Height + 16) * u));
        var off = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) }; off.Tick += (_, _) => { if (!IsPointerOver) Close(); }; off.Start(); Closed += (_, _) => off.Stop();
        PointerPressed += (_, e) => { bool left = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed; Close(); if (left) click(); };
    }
}

/// Picks any color for buttons and frames: a field for strength and brightness, a strip for the hue, or its number.
class ColorWindow : Dialog
{
    double h, s, v; bool typing; readonly TextBox number = new() { Width = 110, FontSize = 15, MaxLength = 7, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center }; readonly Button ok;
    readonly Border hue = new(); readonly Avalonia.Controls.Shapes.Ellipse spot = Mark(), at = Mark(); const double W = 340, H = 190, Strip = 22;
    public int Color_ { get; private set; }

    static Avalonia.Controls.Shapes.Ellipse Mark() => new() { Width = 18, Height = 18, Stroke = Brushes.White, StrokeThickness = 2 };
    static LinearGradientBrush Fade(bool down, params Color[] c)
    {
        var b = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(down ? 0 : 1, down ? 1 : 0, RelativeUnit.Relative) }; for (int i = 0; i < c.Length; i++) b.GradientStops.Add(new GradientStop(c[i], i / (c.Length - 1.0))); return b;
    }
    static Color Rgb(int c) => Color.FromUInt32((uint)c | 0xFF000000);
    /// Layers with a mark on top; "pick" gets the place from 0 to 1.
    static Panel Field(double height, Control mark, Action<double, double> pick, params Border[] layers)
    {
        var p = new Panel { Width = W, Height = height, FlowDirection = FlowDirection.LeftToRight, Cursor = new Cursor(StandardCursorType.Cross), ClipToBounds = true }; p.Children.AddRange(layers); p.Children.Add(new Canvas { Children = { mark } });
        void Go(PointerEventArgs e) { var q = e.GetCurrentPoint(p); if (q.Properties.IsLeftButtonPressed) pick(Math.Clamp(q.Position.X / W, 0, 1), Math.Clamp(q.Position.Y / height, 0, 1)); }
        p.PointerPressed += (_, e) => Go(e); p.PointerMoved += (_, e) => Go(e); return p;
    }
    public ColorWindow(int color, Action<int> done)
    {
        Title = L.T("Your own color", "Свой цвет"); SizeToContent = SizeToContent.WidthAndHeight; CanResize = false;
        var field = Field(H, spot, (x, y) => { s = x; v = 1 - y; Set(); }, hue, new Border { Background = Fade(true, Color.FromArgb(0, 0, 0, 0), Colors.Black) });
        var strip = Field(Strip, at, (x, _) => { h = Math.Min(x, .9999); Set(); }, new Border { Background = Fade(false, Enumerable.Range(0, 7).Select(i => Rgb(Accents.FromHsv(i % 6 / 6.0, 1, 1))).ToArray()) });
        ok = Btn("OK", true, () => { done(Color_); Close(); }); var no = Btn(L.T("Cancel", "Отмена"), false, Close); ok.IsDefault = true;
        number.TextChanged += (_, _) => { if (typing) return; var c = Accents.Parse(number.Text); ok.IsEnabled = c != null; if (c is { } n) { (h, s, v) = Accents.ToHsv(n); Set(n); } };
        Content = new StackPanel { Margin = new Thickness(20), Spacing = 12, Children = { field, strip, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { number, ok, no } } } };
        (h, s, v) = Accents.ToHsv(color); Set(color); typing = true; number.Text = Accents.Text(color); typing = false;
    }
    /// The button shows how the color will look in the program.
    void Set(int? exact = null)
    {
        Color_ = exact ?? Accents.FromHsv(h, s, v); int seen = Accents.Seen(Color_, (int)((uint)Look.Back & 0xFFFFFF)); ok.Background = Of(Look.Rgb(seen)); ok.Foreground = Of(Look.Rgb(Accents.On(seen))); ok.IsEnabled = true;
        if (exact == null) { typing = true; number.Text = Accents.Text(Color_); typing = false; }
        hue.Background = Fade(false, Colors.White, Rgb(Accents.FromHsv(h, 1, 1))); spot.Fill = Of(Look.Rgb(Color_)); at.Fill = Of(Look.Rgb(Accents.FromHsv(h, 1, 1)));
        Canvas.SetLeft(spot, s * W - 9); Canvas.SetTop(spot, (1 - v) * H - 9); Canvas.SetLeft(at, Math.Clamp(h * W - 9, 2, W - 20)); Canvas.SetTop(at, (Strip - 18) / 2);
    }
}

/// Asks about the light mode after slow drawing was noticed.
class LightWindow : Dialog
{
    public LightWindow(Action yes)
    {
        Title = "NitSnap"; Width = 500; SizeToContent = SizeToContent.Height; CanResize = false;
        Content = new DockPanel { Margin = new Thickness(22), Children =
        {
            Bar(Btn(L.T("Turn on", "Включить"), true, () => { yes(); Close(); }), Btn(L.T("Not now", "Не сейчас"), false, Close)),
            new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Ink, Text = L.T(
                "Drawing is slow on this computer. Turn on the light mode? It has no shadows and gives the computer less work.\n\nYou can change it any time in the icon menu.",
                "На этом компьютере рисование идёт рывками. Включить облегчённый режим? В нём нет теней и меньше нагрузка на компьютер.\n\nИзменить это можно в любой момент в меню значка.") }
        } };
    }
}

/// Name, version, author and a link.
class AboutWindow : Dialog
{
    public const string Author = "Michael Shapar", Site = "https://github.com/americal/NitSnap";
    readonly TextBlock news = new() { FontSize = 14, Foreground = Ink, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 6, 0, 0) }, versions = new() { FontSize = 14, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    static string Versions => L.T("Installed: ", "Установлена: ") + Updates.Current.ToString(3) + "     " + L.T("Newest: ", "Новейшая: ") + (Updates.Newest?.ToString(3) ?? "…");
    /// The answer about a newer version.
    public void Say(string text, bool page = false) { news.Text = text; news.IsVisible = true; versions.Text = Versions; if (page) to = Updates.Page; }
    string to = Site;
    public AboutWindow()
    {
        versions.Text = Versions;
        Title = L.T("About NitSnap", "О программе NitSnap"); Width = 460; SizeToContent = SizeToContent.Height; CanResize = false;
        Bitmap logo; using (var s = typeof(App).Assembly.GetManifestResourceStream("logo.png")) logo = new Bitmap(s);
        TextBlock T(string text, double size, IBrush c) => new() { Text = text, FontSize = size, Foreground = c, TextWrapping = TextWrapping.Wrap };
        Content = new DockPanel { Margin = new Thickness(22), Children =
        {
            Bar(Btn(L.T("Open on GitHub", "Открыть на GitHub"), true, () => _ = Launcher.LaunchUriAsync(new Uri(to))), Btn(L.T("Close", "Закрыть"), false, Close)),
            new DockPanel { Children =
            {
                new Image { Source = logo, Width = 76, Height = 76, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 18, 0) },
                new StackPanel { Spacing = 4, Children = { T("NitSnap", 22, Ink), versions, T(L.T("Author: ", "Автор: ") + Author, 14, Ink), T(L.T("Free software, GNU GPL version 3, no warranty", "Свободная программа, GNU GPL версии 3, без гарантий"), 13, Muted), news } }
            } }
        } };
    }
}

/// What is new, shown once after an update.
class NewsWindow : Dialog
{
    public NewsWindow(string[] lines)
    {
        Title = "NitSnap"; Width = 460; SizeToContent = SizeToContent.Height; CanResize = false; ShowActivated = false;
        string title = L.T("NitSnap is updated to {0}", "NitSnap обновлён до {0}", Updates.Current.ToString(3)); var list = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = title, FontSize = 19, FontFamily = TextPainter.Bold(title).FontFamily, FontWeight = TextPainter.Bold(title).Weight, Foreground = Ink, TextWrapping = TextWrapping.Wrap } } };
        foreach (var t in lines) { var dot = new TextBlock { Text = "•", FontSize = 14, Foreground = Ink, Margin = new Thickness(0, 0, 10, 0) }; list.Children.Add(new DockPanel { Children = { dot, new TextBlock { Text = t, FontSize = 14, Foreground = Ink, TextWrapping = TextWrapping.Wrap } } }); }
        Content = new DockPanel { Margin = new Thickness(22), Children = { Bar(Btn(L.T("Close", "Закрыть"), true, Close), Btn(L.T("Open on GitHub", "Открыть на GitHub"), false, () => _ = Launcher.LaunchUriAsync(new Uri(Updates.Page)))), list } };
    }
}

/// Recognized text: already on the clipboard, but it can be edited and copied again.
class TextWindow : Dialog
{
    /// "code": the text comes from a QR code.
    public TextWindow(string text, bool code = false)
    {
        Title = code ? L.T("QR code", "QR-код") : L.T("Recognized text", "Распознанный текст"); Width = 620; Height = 400;
        var note = new TextBlock { Text = L.T("The text is already copied. You can edit it here.", "Текст уже скопирован. Здесь его можно поправить."), Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(note, Dock.Top);
        var box = new TextBox { Text = text, FlowDirection = FlowDirection.LeftToRight, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 15 };
        var buttons = new List<Control> { Btn(L.T("Copy", "Копировать"), true, async () => { await Output.CopyText(this, box.Text ?? ""); note.Text = L.T("Copied", "Скопировано"); }), Btn(L.T("Close", "Закрыть"), false, Close) };
        if (code && Qr.Link(text) is { } link) buttons.Insert(1, Btn(L.T("Open the link", "Открыть ссылку"), false, () => { _ = Launcher.LaunchUriAsync(new Uri(link)); Close(); })); // never by itself: the person has seen the address
        Content = new DockPanel { Margin = new Thickness(16), Children = { note, Bar(buttons.ToArray()), box } };
    }
}

class HistoryWindow : Dialog
{
    readonly WrapPanel list = new(); readonly TextBlock note = new() { Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 10) }; readonly Action<SKBitmap> pin;
    public HistoryWindow(Action<SKBitmap> pin)
    {
        this.pin = pin; Title = L.T("Recent screenshots", "Последние снимки"); Width = 790; Height = 520;
        DockPanel.SetDock(note, Dock.Top);
        Content = new DockPanel { Margin = new Thickness(16), Children = { note, Bar(Btn(L.T("Close", "Закрыть"), false, Close), Btn(L.T("Clear history", "Очистить историю"), false, Clear)), new ScrollViewer { Content = list } } };
        Reload(); Closed += (_, _) => Forget();
    }
    bool sure;
    void Clear()
    {
        if (!sure) { sure = true; note.Text = L.T("Click \"Clear history\" once more to delete these screenshots. Files you saved yourself will stay.", "Нажмите «Очистить историю» ещё раз, чтобы удалить эти снимки. Сохранённые вами файлы останутся."); return; }
        foreach (var f in Output.History()) try { File.Delete(f); } catch { }
        Reload();
    }
    void Reload()
    {
        sure = false; Forget(); var files = Output.History();
        note.Text = files.Length == 0 ? L.T("Your recent screenshots will appear here.", "Здесь появятся последние снимки.") : L.T("Click a screenshot to copy it. The last {0} are kept.", "Щёлкните снимок, чтобы скопировать его. Хранятся последние {0}.", Output.Keep);
        foreach (var f in files)
        {
            Bitmap thumb; PixelSize size;
            try { using var c = SKCodec.Create(f); size = new(c.Info.Width, c.Info.Height); using var s = File.OpenRead(f); thumb = Bitmap.DecodeToWidth(s, Math.Min(440, Math.Max(1, size.Width))); thumbs.Add(thumb); } catch { continue; }
            var name = Path.GetFileName(f);
            var b = new Button
            {
                Background = Card, Width = 232, Height = 176, Margin = new Thickness(4), Padding = new Thickness(8), CornerRadius = new CornerRadius(8), HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Spacing = 8, Children = { new Image { Source = thumb, Height = 126, Width = 214, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }, new TextBlock { Text = $"{name[8..10]}.{name[5..7]} {name[11..13]}:{name[14..16]}   {size.Width} × {size.Height}", FlowDirection = FlowDirection.LeftToRight, Foreground = Muted, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center } } }
            };
            b.Click += (_, _) => With(async () => { await Output.Copy(this, await File.ReadAllBytesAsync(f)); Close(); });
            MenuItem I(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (_, _) => a(); return i; }
            b.ContextMenu = new ContextMenu { ItemsSource = new[] {
                I(L.T("Pin to screen", "Закрепить на экране"), () => With(async () => { pin(await Task.Run(() => Read(f))); Close(); })),
                I(L.T("Save to file", "Сохранить в файл"), () => With(async () => { using var p = await Task.Run(() => Read(f)); await Output.SaveAs(this, p); })),
                I(L.T("Delete from history", "Удалить из истории"), () => With(() => { File.Delete(f); Reload(); return Task.CompletedTask; })) } };
            list.Children.Add(b);
        }
    }
    static SKBitmap Read(string f) => Capture.Load(f);
    readonly List<Bitmap> thumbs = new();
    void Forget() { list.Children.Clear(); foreach (var t in thumbs) t.Dispose(); thumbs.Clear(); }
    /// The file can be gone already: another copy of the folder's window, a cleaner, or newer screenshots pushed it out.
    async void With(Func<Task> act)
    {
        try { await act(); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { Reload(); note.Text = L.T("This screenshot is no longer in the history.", "Этого снимка больше нет в истории."); }
        catch (Exception ex) { App.Log("history: " + ex); note.Text = ex.Message; }
    }
}

/// A screenshot pinned above other windows: drag to move, an edge, a corner or the wheel to resize,
/// double-click for the original size, the cross or Esc to close.
class PinWindow : Window
{
    const int L_ = 1, R_ = 2, T_ = 4, B_ = 8;
    readonly SKBitmap img; readonly double w, h; double zoom = 1;
    int grip; PixelPoint grab, corner; Size start; // the mouse and the window when a resize began
    PointerPressedEventArgs held; // pressed in the middle: a move begins only when the mouse moves, otherwise the desktop swallows a double click
    double Unit => OperatingSystem.IsMacOS() ? 1 : RenderScaling; // units of the desktop in one unit of the window
    int EdgeAt(Point p)
    {
        double W = Bounds.Width, H = Bounds.Height, m = Math.Min(8, Math.Min(W, H) / 5), c = Math.Min(20, Math.Min(W, H) / 3); int e = 0;
        bool side = p.X < m || p.X >= W - m, level = p.Y < m || p.Y >= H - m; if (!side && !level) return 0;
        if (p.X < (level ? c : m)) e |= L_; else if (p.X >= W - (level ? c : m)) e |= R_;
        if (p.Y < (side ? c : m)) e |= T_; else if (p.Y >= H - (side ? c : m)) e |= B_;
        return e;
    }
    static StandardCursorType CursorFor(int edge) => edge switch
    {
        0 => StandardCursorType.SizeAll, L_ | T_ => StandardCursorType.TopLeftCorner, R_ | B_ => StandardCursorType.BottomRightCorner, R_ | T_ => StandardCursorType.TopRightCorner,
        L_ | B_ => StandardCursorType.BottomLeftCorner, L_ or R_ => StandardCursorType.SizeWestEast, _ => StandardCursorType.SizeNorthSouth
    };
    void Pull(PixelPoint p)
    {
        double dx = (p.X - grab.X) / Unit, dy = (p.Y - grab.Y) / Unit, ax = (grip & L_) != 0 ? -dx : (grip & R_) != 0 ? dx : 0, ay = (grip & T_) != 0 ? -dy : (grip & B_) != 0 ? dy : 0;
        double k = (grip & (L_ | R_)) == 0 ? ay / start.Height : (grip & (T_ | B_)) == 0 ? ax / start.Width : (ax * start.Width + ay * start.Height) / (start.Width * start.Width + start.Height * start.Height); // a corner follows the mouse along the diagonal
        Zoom(start.Width / w * (1 + k));
        int x = (grip & L_) != 0 ? corner.X + (int)Math.Round((start.Width - Width) * Unit) : corner.X, y = (grip & T_) != 0 ? corner.Y + (int)Math.Round((start.Height - Height) * Unit) : corner.Y;
        if (Position.X != x || Position.Y != y) Position = new(x, y);
    }
    public PinWindow(SKBitmap img, SKPoint? at, float scale)
    {
        this.img = img; w = img.Width / scale; h = img.Height / scale;
        Title = L.T("Pinned screenshot", "Закреплённый снимок"); SystemDecorations = SystemDecorations.None; Topmost = true; ShowInTaskbar = false; CanResize = false; Background = Brushes.Black;
        MinWidth = MinHeight = 1; Width = w; Height = h; Cursor = new Cursor(StandardCursorType.SizeAll);
        if (at is { } p) { WindowStartupLocation = WindowStartupLocation.Manual; Position = new PixelPoint((int)p.X, (int)p.Y); } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var pic = Output.View(img); var view = new Image { Source = pic, Stretch = Stretch.Fill };
        free = () => { if (!gone || used > 0) return; view.Source = null; pic.Dispose(); img.Dispose(); }; Closed += (_, _) => { gone = true; free(); };
        var edge = new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = null };
        var cross = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 12, 12, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsVisible = false, Cursor = new Cursor(StandardCursorType.Hand), Background = Dialog.Of(Look.Panel),
            Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M9,9 L19,19 M19,9 L9,19"), Stroke = Dialog.Of(Look.Strong), StrokeThickness = 2, StrokeLineCap = PenLineCap.Round }
        };
        cross.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; e.Handled = true; Close(); };
        Content = new Panel { Children = { view, edge, cross } };
        PointerEntered += (_, _) => { edge.BorderBrush = Dialog.Of(Look.Accent); cross.IsVisible = true; }; PointerExited += (_, _) => { if (grip != 0) return; edge.BorderBrush = Brushes.Transparent; cross.IsVisible = false; };
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            held = null; if (e.ClickCount == 2) { Zoom(1); return; }
            var p = e.GetPosition(this); grip = EdgeAt(p); if (grip == 0) { held = e; return; }
            grab = this.PointToScreen(p); corner = Position; start = new(Width, Height); e.Pointer.Capture(this);
        };
        int shown = 0;
        PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(this); if (grip != 0) { Pull(this.PointToScreen(p)); return; }
            if (held is { } q)
            {
                var d = p - q.GetPosition(this); if (Math.Abs(d.X) + Math.Abs(d.Y) < 3) return;
                held = null; if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { e.Pointer.Capture(null); BeginMoveDrag(q); } return;
            }
            int at = EdgeAt(p); if (at != shown) { shown = at; Cursor = new Cursor(CursorFor(at)); }
        };
        PointerReleased += (_, _) => { grip = 0; held = null; }; PointerCaptureLost += (_, _) => { grip = 0; held = null; };
        PointerWheelChanged += (_, e) => { if (grip == 0) Zoom(zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1)); };
        KeyDown += (_, e) =>
        {
            bool cmd = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (e.Key == Key.Escape) Close(); else if (cmd && e.PhysicalKey == PhysicalKey.C) Copy(); else if (cmd && e.PhysicalKey == PhysicalKey.S) Save();
        };
        MenuItem I(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (_, _) => a(); return i; }
        ContextMenu = new ContextMenu { ItemsSource = new[] { I(L.T("Copy", "Копировать"), Copy), I(L.T("Save to file", "Сохранить в файл"), Save), I(L.T("Original size", "Исходный размер"), () => Zoom(1)), I(L.T("Close", "Закрыть"), Close) } };
        Opened += (_, _) => Activate();
    }
    int used; bool gone; readonly Action free; // the picture is given back when the window is closed and nothing is being written
    async void Use(Func<Task> act) { used++; try { await act(); } catch (Exception ex) { App.Log(ex.ToString()); } used--; free(); }
    void Copy() => Use(() => Output.Copy(this, img));
    void Save() => Use(() => Output.SaveAs(this, img));
    public void Zoom(double z) { zoom = Math.Clamp(z, Math.Min(1, 60 / Math.Min(w, h)), 4); Width = Whole(Math.Max(20, w * zoom)); Height = Whole(Math.Max(20, h * zoom)); }
    double Whole(double v) => (Math.Round(v * RenderScaling) + (OperatingSystem.IsLinux() ? 0.01 : 0)) / RenderScaling; // whole pixels; X11 cuts off what is left
}

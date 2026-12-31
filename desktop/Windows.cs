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
    static readonly Typeface face = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    static TextLayout Layout(string s, float size, IBrush b) => new(s, face, size, b);

    public static float Width(string s, float size) { if (s == "") return 0; using var l = Layout(s, size, Brushes.Black); return (float)l.WidthIncludingTrailingWhitespace; }

    public static SKBitmap Draw(string s, float size, SKColor c)
    {
        using var l = Layout(s, size, new SolidColorBrush(Color.FromRgb(c.Red, c.Green, c.Blue)));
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
    public SKBitmap PinImage; public SKPoint PinAt; public string OcrText; public bool OpenHistory, Slow;

    public OverlayWindow(Shot s)
    {
        shot = s; ed = new Editor(s.Image, s.Scale, new SKColor(App.Settings.Color), App.Settings.Thickness) { Light = App.Settings.LightMode == "on" };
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
            ed.Stop(); App.Settings.Color = (uint)ed.Color; App.Settings.Thickness = ed.Thickness; App.Settings.Save(); closed.TrySetResult();
        };
    }
    IntPtr NsWindow => (TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? IntPtr.Zero;
    public Task Run() { Show(); return closed.Task; }

    async void Do(Func<Task> f) { try { await f(); } catch (Exception ex) { App.Log(ex.ToString()); ed.Busy = false; ed.Say(ex.Message); } }

    async Task Act(string a)
    {
        var b = ed.Render();
        switch (a)
        {
            case "copy": var png = Output.Png(b); await Output.Copy(this, png); Close(); _ = Task.Run(() => Output.Remember(png)); break;
            case "pin": PinImage = b; PinAt = new(shot.Area.Left + ed.SelectionAt.X / Unit, shot.Area.Top + ed.SelectionAt.Y / Unit); Output.Remember(b); Close(); break;
            case "save":
                ed.Busy = true; Topmost = false; if (OperatingSystem.IsMacOS()) Mac.Level(NsWindow, 0);
                bool ok = await Output.SaveAs(this, b);
                ed.Busy = false;
                if (ok) { Output.Remember(b); Close(); }
                else { Topmost = true; if (OperatingSystem.IsMacOS()) Mac.Level(NsWindow, 1000); Activate(); }
                break;
            case "ocr":
                if (!Ocr.Available) { ed.Say(L.T("To read text, install the tesseract-ocr package", "Для распознавания установите пакет tesseract-ocr")); return; }
                ed.Busy = true; ed.Say(L.T("Reading the text…", "Распознаю текст…"), true);
                string text = null; bool failed = false;
                try { text = await Task.Run(() => Ocr.Read(b)); } catch (Exception ex) { failed = true; App.Log("ocr: " + ex); }
                ed.Busy = false;
                if (!IsVisible) return;
                if (failed) ed.Say(L.T("Could not read the text", "Не удалось распознать текст"));
                else if (string.IsNullOrWhiteSpace(text)) ed.Say(L.T("No text found", "Текст не найден"));
                else { await Output.CopyText(this, text); OcrText = text; Close(); }
                break;
        }
    }
    float Unit => shot.Image.Width / shot.Area.Width; // pixels of the picture in one unit of the desktop
}

/// Dark windows with the same buttons.
abstract class Dialog : Window
{
    protected static readonly IBrush Back = new SolidColorBrush(Color.FromRgb(32, 33, 36)), Card = new SolidColorBrush(Color.FromRgb(52, 54, 59)), Ink = new SolidColorBrush(Color.FromRgb(236, 237, 240)), Muted = new SolidColorBrush(Color.FromRgb(165, 168, 175)), Accent = new SolidColorBrush(Color.FromRgb(76, 141, 255));
    protected Dialog()
    {
        Background = Back; Foreground = Ink; Topmost = true; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        using (var s = typeof(App).Assembly.GetManifestResourceStream("logo.png")) Icon = new WindowIcon(s);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Opened += (_, _) => Activate();
    }
    protected static Button Btn(string text, bool main, Action act)
    {
        var b = new Button { Content = text, Background = main ? Accent : Card, Foreground = main ? Brushes.White : Ink, Padding = new Thickness(18, 8), CornerRadius = new CornerRadius(8) };
        b.Click += (_, _) => act(); return b;
    }
    protected static StackPanel Bar(params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 14, 0, 0) }; p.Children.AddRange(c); DockPanel.SetDock(p, Dock.Bottom); return p; }
}

class MessageWindow : Dialog
{
    public MessageWindow(string title, string text)
    {
        Title = title; Width = 500; SizeToContent = SizeToContent.Height; CanResize = false;
        Content = new DockPanel { Margin = new Thickness(22), Children = { Bar(Btn("OK", true, Close)), new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Ink } } };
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
    public AboutWindow()
    {
        Title = L.T("About NitSnap", "О программе NitSnap"); Width = 420; SizeToContent = SizeToContent.Height; CanResize = false;
        Bitmap logo; using (var s = typeof(App).Assembly.GetManifestResourceStream("logo.png")) logo = new Bitmap(s);
        TextBlock T(string text, double size, IBrush c) => new() { Text = text, FontSize = size, Foreground = c, TextWrapping = TextWrapping.Wrap };
        Content = new DockPanel { Margin = new Thickness(22), Children =
        {
            Bar(Btn(L.T("Open on GitHub", "Открыть на GitHub"), true, () => _ = Launcher.LaunchUriAsync(new Uri(Site))), Btn(L.T("Close", "Закрыть"), false, Close)),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children =
            {
                new Image { Source = logo, Width = 76, Height = 76, VerticalAlignment = VerticalAlignment.Top },
                new StackPanel { Spacing = 4, Children = { T("NitSnap", 22, Ink), T(L.T("Version ", "Версия ") + typeof(App).Assembly.GetName().Version.ToString(3), 14, Muted), T(L.T("Author: ", "Автор: ") + Author, 14, Ink), T(L.T("Free, MIT license", "Бесплатно, лицензия MIT"), 13, Muted) } }
            } }
        } };
    }
}

/// Recognized text: already on the clipboard, but it can be edited and copied again.
class TextWindow : Dialog
{
    public TextWindow(string text)
    {
        Title = L.T("Recognized text", "Распознанный текст"); Width = 620; Height = 400;
        var note = new TextBlock { Text = L.T("The text is already copied. You can edit it here.", "Текст уже скопирован. Здесь его можно поправить."), Foreground = Muted, Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(note, Dock.Top);
        var box = new TextBox { Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 15 };
        Content = new DockPanel { Margin = new Thickness(16), Children = { note, Bar(Btn(L.T("Copy", "Копировать"), true, async () => { await Output.CopyText(this, box.Text ?? ""); note.Text = L.T("Copied.", "Скопировано."); }), Btn(L.T("Close", "Закрыть"), false, Close)), box } };
    }
}

class HistoryWindow : Dialog
{
    readonly WrapPanel list = new(); readonly TextBlock note = new() { Foreground = Muted, Margin = new Thickness(4, 0, 0, 10) }; readonly Action<SKBitmap> pin;
    public HistoryWindow(Action<SKBitmap> pin)
    {
        this.pin = pin; Title = L.T("Recent screenshots", "Последние снимки"); Width = 790; Height = 520;
        DockPanel.SetDock(note, Dock.Top);
        Content = new DockPanel { Margin = new Thickness(16), Children = { note, Bar(Btn(L.T("Close", "Закрыть"), false, Close), Btn(L.T("Clear history", "Очистить историю"), false, Clear)), new ScrollViewer { Content = list } } };
        Reload();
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
        sure = false; list.Children.Clear(); var files = Output.History();
        note.Text = files.Length == 0 ? L.T("Your recent screenshots will appear here.", "Здесь появятся последние снимки.") : L.T($"Click a screenshot to copy it. The last {Output.Keep} are kept.", $"Щёлкните снимок, чтобы скопировать его. Хранятся последние {Output.Keep}.");
        foreach (var f in files)
        {
            Bitmap thumb; PixelSize size;
            try { using var c = SKCodec.Create(f); size = new(c.Info.Width, c.Info.Height); using var s = File.OpenRead(f); thumb = Bitmap.DecodeToWidth(s, Math.Min(440, Math.Max(1, size.Width))); } catch { continue; }
            var name = Path.GetFileName(f);
            var b = new Button
            {
                Background = Card, Width = 232, Height = 176, Margin = new Thickness(4), Padding = new Thickness(8), CornerRadius = new CornerRadius(8), HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Spacing = 8, Children = { new Image { Source = thumb, Height = 126, Width = 214, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }, new TextBlock { Text = $"{name[8..10]}.{name[5..7]} {name[11..13]}:{name[14..16]}   {size.Width} × {size.Height}", Foreground = Muted, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center } } }
            };
            b.Click += async (_, _) => { using var p = Read(f); await Output.Copy(this, p); Close(); };
            MenuItem I(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (_, _) => a(); return i; }
            b.ContextMenu = new ContextMenu { ItemsSource = new[] {
                I(L.T("Pin to screen", "Закрепить на экране"), () => { pin(Read(f)); Close(); }),
                I(L.T("Save to file", "Сохранить в файл"), async () => { using var p = Read(f); await Output.SaveAs(this, p); }),
                I(L.T("Delete from history", "Удалить из истории"), () => { File.Delete(f); Reload(); }) } };
            list.Children.Add(b);
        }
    }
    static SKBitmap Read(string f) => Capture.Load(f);
}

/// A screenshot pinned above other windows: drag to move, wheel to resize, double-click to close.
class PinWindow : Window
{
    readonly SKBitmap img; readonly double w, h; double zoom = 1;
    public PinWindow(SKBitmap img, SKPoint? at, float scale)
    {
        this.img = img; w = img.Width / scale; h = img.Height / scale;
        Title = L.T("Pinned screenshot", "Закреплённый снимок"); SystemDecorations = SystemDecorations.None; Topmost = true; ShowInTaskbar = false; CanResize = false; Background = Brushes.Black;
        MinWidth = MinHeight = 1; Width = w; Height = h; Cursor = new Cursor(StandardCursorType.SizeAll);
        if (at is { } p) { WindowStartupLocation = WindowStartupLocation.Manual; Position = new PixelPoint((int)p.X, (int)p.Y); } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var view = new Image { Source = new Bitmap(new MemoryStream(Output.Png(img))), Stretch = Stretch.Fill };
        var edge = new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = null };
        Content = new Panel { Children = { view, edge } };
        PointerEntered += (_, _) => edge.BorderBrush = new SolidColorBrush(Color.FromRgb(76, 141, 255)); PointerExited += (_, _) => edge.BorderBrush = Brushes.Transparent;
        PointerPressed += (_, e) => { if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; if (e.ClickCount > 1) Close(); else BeginMoveDrag(e); };
        PointerWheelChanged += (_, e) => Zoom(zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1));
        KeyDown += (_, e) =>
        {
            bool cmd = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (e.Key == Key.Escape) Close(); else if (cmd && e.PhysicalKey == PhysicalKey.C) Copy(); else if (cmd && e.PhysicalKey == PhysicalKey.S) Save();
        };
        MenuItem I(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (_, _) => a(); return i; }
        ContextMenu = new ContextMenu { ItemsSource = new[] { I(L.T("Copy", "Копировать"), Copy), I(L.T("Save to file", "Сохранить в файл"), Save), I(L.T("Original size", "Исходный размер"), () => Zoom(1)), I(L.T("Close", "Закрыть"), Close) } };
        Opened += (_, _) => Activate();
    }
    async void Copy() { try { await Output.Copy(this, img); } catch (Exception ex) { App.Log(ex.ToString()); } }
    async void Save() { try { await Output.SaveAs(this, img); } catch (Exception ex) { App.Log(ex.ToString()); } }
    public void Zoom(double z) { zoom = Math.Clamp(z, Math.Min(1, 60 / Math.Min(w, h)), 4); Width = Math.Max(20, w * zoom); Height = Math.Max(20, h * zoom); }
}

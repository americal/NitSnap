using System.IO.Pipes;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using SkiaSharp;

namespace NitSnap;

/// nitsnap                start, or take a screenshot if it is already running
/// nitsnap --capture      the same; assign this command to a key if the desktop does not give the key away
/// nitsnap --screen       copy the whole monitor at once
/// nitsnap --all          copy all monitors at once
/// nitsnap --history      recent screenshots
/// nitsnap --about        version and author
/// nitsnap --quit         stop the running copy
/// nitsnap --background   start without taking a screenshot (used at login)
/// nitsnap --update       look for a newer version
/// nitsnap --uitest DIR   test the editor and save pictures
/// nitsnap --shot FILE    save one monitor to a file and quit, "--shot FILE cursor" with the mouse cursor
static class Program
{
    public static string[] Args;

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "mallopt")] static extern int MallOpt(int what, int value);
    /// Linux keeps the memory of freed pictures for later, hundreds of megabytes of it. With a fixed limit every large block goes back at once.
    static void ReturnMemory()
    {
        if (!OperatingSystem.IsLinux()) return;
        try { MallOpt(-3, 1 << 20); MallOpt(-8, 2); } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { } // M_MMAP_THRESHOLD, M_ARENA_MAX
    }

    [STAThread]
    static int Main(string[] args)
    {
        Args = args; ReturnMemory();
        App.Settings = Settings.Load(); L.Use(App.Settings.Language);
        if (!args.Any(a => a is "--uitest" or "--shot"))
        {
            string cmd = args.Contains("--quit") ? "quit" : args.Contains("--history") ? "history" : args.Contains("--about") ? "about" : args.Contains("--update") ? "update" : args.Contains("--screen") ? "screen" : args.Contains("--all") ? "all" : args.Contains("--background") ? "nothing" : "capture";
            if (Remote.Send(cmd) || cmd == "quit") return 0;
        }
        Frames.Use();
        return AppBuilder.Configure<App>().UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false, DisableDefaultApplicationMenuItems = true })
            .With(new X11PlatformOptions { WmClass = "nitsnap" })
            .With(TextPainter.Fonts)
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }
}

/// Lets a second start talk to the running copy.
static class Remote
{
    static readonly string Name = "nitsnap-" + Environment.UserName;
    public static bool Send(string cmd)
    {
        try
        {
            using var p = new NamedPipeClientStream(".", Name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            p.Connect(300); using var w = new StreamWriter(p); w.WriteLine(cmd); return true;
        }
        catch { return false; }
    }
    public static async Task Listen(Action<string> got)
    {
        while (true)
        {
            try
            {
                using var p = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await p.WaitForConnectionAsync(); using var r = new StreamReader(p);
                var line = await r.ReadLineAsync(); if (line != null) Dispatcher.UIThread.Post(() => got(line));
            }
            catch (Exception ex) { App.Log("remote: " + ex.Message); await Task.Delay(1000); }
        }
    }
}

class App : Application
{
    public static Settings Settings;
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(OperatingSystem.IsMacOS() ? Environment.SpecialFolder.ApplicationData : Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "NitSnap");
    public static void Log(string s)
    {
        try
        {
            Private(DataDir); var file = Path.Combine(DataDir, "log.txt");
            lock (logging) { if (new FileInfo(file) is { Exists: true, Length: > 1 << 20 }) File.Move(file, file + ".old", true); File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}\n"); }
        }
        catch { }
    }

    static readonly object logging = new();
    /// Makes a folder that other users of this computer cannot open: screenshots may show anything.
    public static void Private(string dir)
    {
        if (OperatingSystem.IsWindows()) { Directory.CreateDirectory(dir); return; }
        const UnixFileMode mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(dir, mine);
        if (File.GetUnixFileMode(dir) != mine) File.SetUnixFileMode(dir, mine);
    }

    IClassicDesktopStyleApplicationLifetime life;
    Window root;               // never shown: gives access to the monitors and the clipboard
    TrayIcon tray; readonly Hotkey[] keys = new Hotkey[4]; bool busy, keyTaken; HistoryWindow history; Toast toast; // keys: 1 an area, 2 the monitor, 3 all monitors

    public override void Initialize() { Styles.Add(new FluentTheme()); RequestedThemeVariant = ThemeVariant.Dark; Name = "NitSnap"; }
    /// The theme from the settings. If the system does not tell its own, the dark one is used.
    async Task SetTheme()
    {
        string want = Settings.Theme; bool dark = want != "light";
        if (want is not ("light" or "dark")) dark = OperatingSystem.IsLinux() ? await Portal.Dark() ?? true : PlatformSettings?.GetColorValues().ThemeVariant != Avalonia.Platform.PlatformThemeVariant.Light;
        Look.Dark = dark; RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light; SetAccent();
    }
    /// The color from the settings, also for the parts that Avalonia draws: marked text and the frame of a text field.
    void SetAccent() { Look.Paint(); Resources["SystemAccentColor"] = Avalonia.Media.Color.FromUInt32((uint)Look.Accent); }
    /// A round spot for the menu.
    static readonly Dictionary<int, Bitmap> spots = new();
    static Bitmap Spot(int c)
    {
        if (spots.TryGetValue(c, out var b)) return b;
        using var p = Capture.New(32, 32); using (var g = new SKCanvas(p)) { g.Clear(SKColors.Transparent); using var q = new SKPaint { Color = Look.Rgb(c), IsAntialias = true }; g.DrawCircle(16, 16, 13, q); }
        return spots[c] = Output.View(p);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        life = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        root = new Window();
        Dispatcher.UIThread.UnhandledException += (_, e) => { Log(e.Exception.ToString()); e.Handled = true; };
        var a = Program.Args;
        if (a.Length > 1 && a[0] == "--uitest") { Dispatcher.UIThread.Post(() => life.Shutdown(UiTest.Run(a[1]))); return; }
        if (a.Length > 1 && a[0] == "--shot") { Dispatcher.UIThread.Post(async () => life.Shutdown(await SaveShot(a[1]))); return; }

        tray = new TrayIcon { Icon = TrayPicture(false) }; Updates.Recall(Settings.ToldVersion); marked = Settings.AutoUpdate && Updates.Newer; if (marked) tray.Icon = TrayPicture(true);
        tray.Clicked += (_, _) => Shoot(150);
        TrayIcon.SetIcons(this, new TrayIcons { tray });
        _ = SetTheme(); if (PlatformSettings != null) PlatformSettings.ColorValuesChanged += (_, _) => _ = SetTheme();
        SetHotkeys(); StartUpdates();
        _ = Remote.Listen(cmd => { if (cmd == "capture") Shoot(0); else if (cmd is "screen" or "all") Whole(cmd == "all", 0); else if (cmd == "history") ShowHistory(); else if (cmd == "about") new AboutWindow().Show(); else if (cmd == "update") LookForUpdate(true); else if (cmd == "quit") Quit(); });
        if (OperatingSystem.IsMacOS() && !Mac.Allowed) AskMac();
        else if (a.Contains("--capture")) Shoot(0);
        else if (a.Contains("--screen") || a.Contains("--all")) Whole(a.Contains("--all"), 300);
        else if (a.Contains("--history")) ShowHistory();
        else if (a.Contains("--about")) new AboutWindow().Show();
        else if (a.Contains("--update")) LookForUpdate(true);
        else if (keyTaken && !a.Contains("--background")) KeyHelp();
        Log($"started, key {(keyTaken ? "not available" : keys[1]?.Title)}{(Capture.Wayland ? ", Wayland" : "")}");
    }

    // ---------- a newer version ----------
    readonly DispatcherTimer daily = new() { Interval = TimeSpan.FromMinutes(1) }; bool looking;
    void StartUpdates()
    {
        string was = Settings.SeenVersion; var now = Updates.Current.ToString(3);
        if (was != now) { Settings.SeenVersion = now; Settings.Save(); var lines = News.Since(was); if (Settings.Found && lines.Length > 0) new NewsWindow(lines).Show(); }
        daily.Tick += (_, _) => { daily.Interval = TimeSpan.FromMinutes(20); if (Settings.AutoUpdate && !busy && Math.Abs((DateTime.UtcNow - Settings.UpdateChecked).TotalHours) >= 20) LookForUpdate(false); else Remind(); };
        daily.Start();
    }
    bool marked;
    /// The icon, with a dot while a newer version is waiting.
    internal static SKBitmap Dotted(bool dot)
    {
        using var s = typeof(App).Assembly.GetManifestResourceStream("logo.png"); var b = SKBitmap.Decode(s); if (!dot) return b;
        using var g = new SKCanvas(b); using var p = new SKPaint { IsAntialias = true, Color = SKColors.White }; float r = b.Width * .25f; g.DrawCircle(b.Width - r, b.Height - r, r, p); p.Color = new(255, 82, 60); g.DrawCircle(b.Width - r, b.Height - r, r * .76f, p); return b;
    }
    static WindowIcon TrayPicture(bool dot) { using var b = Dotted(dot); return new WindowIcon(new MemoryStream(Output.Png(b))); }
    void OpenDownload() => _ = root.Launcher.LaunchUriAsync(new Uri(Updates.Page));
    /// One note about every new version, and a dot on the icon until it is installed.
    async void Remind()
    {
        bool on = Settings.AutoUpdate && Updates.Newer; if (on != marked) { marked = on; tray.Icon = TrayPicture(on); MakeMenu(); }
        if (!on || busy) return; string v = Updates.Newest.ToString(3); if (Settings.ToldVersion == v) return;
        Settings.ToldVersion = v; Settings.Save();
        try
        {
            await HideToast(); var s = root.Screens.Primary ?? root.Screens.All[0];
            toast = new Toast(null, L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", v), L.T("Click to open the download page", "Нажмите, чтобы открыть страницу загрузки"), OpenDownload, root.Screens, SKRect.Create(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height), 12); toast.Show();
        }
        catch (Exception ex) { Log("note: " + ex.Message); }
    }
    /// NitSnap does not replace itself here, it only tells that there is something newer. "asked": the person wants an answer in any case.
    async void LookForUpdate(bool asked)
    {
        if (looking) return; looking = true; AboutWindow w = null; if (asked) { w = new AboutWindow(); w.Show(); w.Say(L.T("Checking for updates…", "Проверяю обновления…")); }
        try
        {
            if (!asked) { Settings.UpdateChecked = DateTime.UtcNow; Settings.Save(); } // without the internet it does not ask all the time
            await Updates.Check(); bool newer = Updates.Newer; string v = Updates.Newest.ToString(3);
            if (asked) w.Say(newer ? L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", v) : L.T("You have the newest version", "У вас самая новая версия"), newer);
            Remind();
        }
        catch (Exception ex) { Log("update: " + ex.Message); if (asked) w.Say(L.T("Could not update: ", "Не удалось обновить: ") + ex.Message, true); }
        finally { looking = false; }
    }

    void Quit() { daily.Stop(); foreach (var k in keys) k?.Dispose(); tray.IsVisible = false; life.Shutdown(); }

    async Task<int> SaveShot(string file)
    {
        try { Settings.ShowCursor = Program.Args.Contains("cursor"); var s = await Capture.Take(root.Screens); File.WriteAllBytes(file, Output.Png(s.Image)); Console.WriteLine($"{s.Image.Width}x{s.Image.Height} scale {s.Scale} area {s.Area}"); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    // ---------- key and menu ----------
    void SetHotkeys()
    {
        for (int i = 1; i <= 3; i++) { keys[i]?.Dispose(); keys[i] = null; }
        keys[1] = Hotkey.Make(Settings.Hotkey, 1, Hotkey.Choices, () => Dispatcher.UIThread.Post(() => Shoot(0)));
        if (Settings.ScreenHotkey != "") keys[2] = Hotkey.Make(Settings.ScreenHotkey, 2, Hotkey.MoreChoices, () => Dispatcher.UIThread.Post(() => Whole(false, 0)));
        if (Settings.AllHotkey != "") keys[3] = Hotkey.Make(Settings.AllHotkey, 3, Hotkey.MoreChoices, () => Dispatcher.UIThread.Post(() => Whole(true, 0)));
        keyTaken = keys[1] == null;
        MakeMenu();
    }

    void KeyHelp() => new MessageWindow("NitSnap", Capture.Wayland
        ? L.T("NitSnap is running. This desktop does not let programs take a key by themselves, so please do it once:\n\nSettings → Keyboard → Custom Shortcuts → add the command\n\n    nitsnap --capture\n\nand press Print Screen for it. The commands for the whole monitor and for all monitors are nitsnap --screen and nitsnap --all.",
              "NitSnap запущен. Эта система не разрешает программам самим занимать клавишу, поэтому назначьте её один раз:\n\nНастройки → Клавиатура → Свои комбинации → добавьте команду\n\n    nitsnap --capture\n\nи нажмите для неё Print Screen. Команды для всего экрана и для всех экранов: nitsnap --screen и nitsnap --all.")
        : L.T("NitSnap is running, but another program uses the key. Pick another key in the icon menu, or assign the command\n\n    nitsnap --capture\n\nto a key in the system settings.",
              "NitSnap запущен, но клавишу использует другая программа. Выберите другую в меню значка или назначьте в настройках системы клавишу для команды\n\n    nitsnap --capture")).Show();

    void LanguageHelp() => new MessageWindow(L.T("Text recognition languages", "Языки распознавания текста"),
        L.T("Languages come from your system's packages. On Ubuntu, Debian and Mint, for example, Hebrew is added with\n\n    sudo apt install tesseract-ocr-heb\n\nOther codes:\n", "Языки ставятся пакетами вашей системы. Например, в Ubuntu, Debian и Mint иврит добавляет команда\n\n    sudo apt install tesseract-ocr-heb\n\nКоды других языков:\n")
        + string.Join(", ", Ocr.Languages.Select(x => $"{x.Name} {x.Id.Replace('_', '-')}")) + L.T("\n\nThen restart NitSnap and choose up to {0} languages in this menu.", "\n\nПотом перезапустите NitSnap и выберите в этом меню до {0} языков.", Ocr.Most)).Show();

    void AskMac()
    {
        Mac.Ask();
        new MessageWindow("NitSnap", L.T("macOS needs your permission for screenshots.\n\nSystem Settings → Privacy & Security → Screen & System Audio Recording → turn on NitSnap, then start NitSnap again.",
            "Чтобы делать снимки, macOS нужно ваше разрешение.\n\nСистемные настройки → Конфиденциальность и безопасность → Запись экрана и системного аудио → включите NitSnap и запустите его снова.")).Show();
    }

    void MakeMenu()
    {
        var m = new NativeMenu();
        void Add(string title, Action act, bool? check = null, NativeMenu to = null)
        {
            var i = new NativeMenuItem(title); i.Click += (_, _) => act();
            if (check is { } c) { i.ToggleType = NativeMenuItemToggleType.CheckBox; i.IsChecked = c; }
            (to ?? m).Items.Add(i);
        }
        if (marked) { Add(L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", Updates.Newest.ToString(3)), OpenDownload); m.Items.Add(new NativeMenuItemSeparator()); }
        string Key(int id, string set, (string Id, string Title)[] list) { var t = list.FirstOrDefault(c => c.Id == set).Title; return Capture.Wayland || set == "" || t == null ? "" : keys[id] != null ? $"  ({t})" : "  (" + L.T("{0} is taken", "{0} занята", t) + ")"; }
        Add(L.T("Capture an area", "Снимок области") + Key(1, keys[1]?.Id ?? Settings.Hotkey, Hotkey.Choices), () => Shoot(300));
        Add(L.T("Capture this monitor", "Снимок этого экрана") + Key(2, Settings.ScreenHotkey, Hotkey.MoreChoices), () => Whole(false, 300));
        Add(L.T("Capture all monitors", "Снимок всех экранов") + Key(3, Settings.AllHotkey, Hotkey.MoreChoices), () => Whole(true, 300));
        Add(L.T("Recent screenshots", "Последние снимки"), ShowHistory);
        m.Items.Add(new NativeMenuItemSeparator());
        if (!Capture.Wayland)
        {
            var sub = new NativeMenu();
            foreach (var (id, title) in Hotkey.Choices) Add(title, () => { Settings.Hotkey = id; Settings.Save(); SetHotkeys(); if (keyTaken) KeyHelp(); }, (keys[1]?.Id ?? Settings.Hotkey) == id, sub);
            m.Items.Add(new NativeMenuItem(L.T("Key for an area", "Клавиша: область")) { Menu = sub });
            // The same key cannot do two things: choosing it for one takes it from the other.
            foreach (bool all in new[] { false, true })
            {
                sub = new NativeMenu();
                foreach (var (id, title) in Hotkey.MoreChoices.Prepend(("", L.T("No key", "Без клавиши")))) Add(title, () =>
                {
                    string mine = all ? Settings.AllHotkey : Settings.ScreenHotkey, other = all ? Settings.ScreenHotkey : Settings.AllHotkey; if (id != "" && id == other) other = mine;
                    (Settings.ScreenHotkey, Settings.AllHotkey) = all ? (other, id) : (id, other); Settings.Save(); SetHotkeys();
                }, (all ? Settings.AllHotkey : Settings.ScreenHotkey) == id, sub);
                m.Items.Add(new NativeMenuItem(all ? L.T("Key for all monitors", "Клавиша: все экраны") : L.T("Key for this monitor", "Клавиша: весь экран")) { Menu = sub });
            }
        }
        else Add(L.T("Set the screenshot key…", "Назначить клавишу снимка…"), KeyHelp);
        if (OperatingSystem.IsLinux())
        {
            var have = Ocr.Installed(); var on = (Settings.TextLanguages ?? Array.Empty<string>()).Where(have.Contains).ToList(); var text = new NativeMenu();
            foreach (var (id, title) in Ocr.Languages)
                if (have.Contains(id)) Add(title, () =>
                {
                    if (!on.Remove(id)) { on.Add(id); if (on.Count > Ocr.Most) on.RemoveAt(0); } // the oldest choice gives way
                    if (on.Count > 0) { Settings.TextLanguages = on.ToArray(); Settings.Save(); }
                    MakeMenu();
                }, on.Contains(id), text);
            Add(L.T("Add a language…", "Добавить язык…"), LanguageHelp, null, text);
            m.Items.Add(new NativeMenuItem(L.T("Text recognition languages", "Языки распознавания текста")) { Menu = text });
        }
        var light = new NativeMenu();
        foreach (var (id, title) in new[] { ("auto", L.T("Offer it if drawing is slow", "Предложить, если тормозит")), ("on", L.T("On", "Включён")), ("off", L.T("Off", "Выключен")) })
            Add(title, () => { Settings.LightMode = id; Settings.Save(); MakeMenu(); }, Settings.LightMode == id, light);
        m.Items.Add(new NativeMenuItem(L.T("Light mode for slow computers", "Облегчённый режим")) { Menu = light });
        var looks = new NativeMenu();
        foreach (var (id, title) in new[] { ("auto", L.T("Same as the system", "Как в системе")), ("dark", L.T("Dark", "Тёмная")), ("light", L.T("Light", "Светлая")) })
            Add(title, () => { Settings.Theme = id; Settings.Save(); _ = SetTheme(); MakeMenu(); }, Settings.Theme == id, looks);
        m.Items.Add(new NativeMenuItem(L.T("Theme", "Тема")) { Menu = looks });
        var colors = new NativeMenu(); int? own = Accents.Parse(Settings.OwnAccent);
        void Paint(string id) { Settings.Accent = id; Settings.Save(); SetAccent(); MakeMenu(); }
        foreach (var a in Accents.All) { Add(a.Name(), () => Paint(a.Id), Settings.Accent == a.Id, colors); ((NativeMenuItem)colors.Items[^1]).Icon = Spot(a.Color); }
        Add(L.T("Your own color", "Свой цвет") + "…", () => new ColorWindow(own ?? Accents.Of(Settings.Accent, ""), c => { Settings.OwnAccent = Accents.Text(c); Paint(Accents.Own); }).Show(), Settings.Accent == Accents.Own, colors);
        if (own is { } mine) ((NativeMenuItem)colors.Items[^1]).Icon = Spot(mine);
        m.Items.Add(new NativeMenuItem(L.T("Color", "Цвет")) { Menu = colors });
        var saving = new NativeMenu();
        Add(L.T("Save every screenshot to the folder", "Сохранять каждый снимок в папку"), () => { Settings.AutoSave = !Settings.AutoSave; Settings.AutoTold = true; Settings.Save(); MakeMenu(); }, Settings.AutoSave, saving);
        Add(L.T("Change the folder…", "Сменить папку…"), ChooseFolder, null, saving);
        saving.Items.Add(new NativeMenuItemSeparator());
        foreach (var (id, title) in Output.Formats) Add(title, () => { Settings.Format = id; Settings.SaveFormat = ""; Settings.Save(); MakeMenu(); }, Settings.Format == id, saving);
        m.Items.Add(new NativeMenuItem(L.T("Saving", "Сохранение")) { Menu = saving });
        if (!Capture.Wayland) Add(L.T("Show the mouse cursor in screenshots", "Показывать курсор мыши на снимках"), () => { Settings.ShowCursor = !Settings.ShowCursor; Settings.Save(); MakeMenu(); }, Settings.ShowCursor); // the desktop gives no cursor there
        Add(L.T("Keep screenshot history", "Хранить историю снимков"), () => { Settings.KeepHistory = !Settings.KeepHistory; Settings.Save(); MakeMenu(); }, Settings.KeepHistory);
        Add(L.T("Open screenshots folder", "Открыть папку снимков"), () => { try { Output.Folder(Settings.Folder); _ = root.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Settings.Folder)); } catch (Exception ex) { Log("folder: " + ex.Message); } });
        Add(L.T("Start at login", "Запускать при входе"), () => { try { Autostart.Set(!Autostart.On); } catch (Exception ex) { Log("autostart: " + ex); } MakeMenu(); }, Autostart.On);
        var lang = new NativeMenu();
        foreach (var (id, title) in L.All.Prepend(("auto", L.T("Same as the system", "Как в системе"))))
            Add(title, () => { Settings.Language = id; Settings.Save(); L.Use(id); MakeMenu(); }, Settings.Language == id, lang);
        m.Items.Add(new NativeMenuItem(L.Id == "en" ? "Language" : L.T("Language", "Язык") + " / Language") { Menu = lang });
        m.Items.Add(new NativeMenuItemSeparator());
        Add(L.T("Tell me about new versions", "Сообщать о новых версиях"), () => { Settings.AutoUpdate = !Settings.AutoUpdate; Settings.Save(); MakeMenu(); Remind(); }, Settings.AutoUpdate);
        Add(L.T("Check for updates", "Проверить обновления"), () => LookForUpdate(true));
        Add(L.T("About NitSnap", "О программе"), () => new AboutWindow().Show());
        Add(L.T("Quit NitSnap", "Выйти из NitSnap"), Quit);
        tray.Menu = m;
        tray.ToolTipText = "NitSnap";
    }

    async void ChooseFolder()
    {
        try
        {
            var w = new FolderWindow(); w.Show(); var dir = await w.Choose(); w.Close(); if (dir == null) return;
            Settings.Folder = dir; Settings.SaveFolder = ""; Settings.Save();
        }
        catch (Exception ex) { Log("folder: " + ex); }
    }

    // ---------- screenshot ----------
    /// The note of the last screenshot must not be in the next one.
    async Task HideToast() { if (toast is not { IsVisible: true }) return; toast.Close(); toast = null; await Task.Delay(250); }
    /// The first automatic file is announced, so that nobody is surprised by the folder. A folder that cannot be written is announced too.
    void Saved(string file, Shot at, bool quiet)
    {
        if (Output.SaveError != null) new MessageWindow(L.T("Not saved to the folder", "Снимок не сохранён в папку"), Output.SaveError).Show();
        else if (file != null && !Settings.AutoTold)
        {
            Settings.AutoTold = true; Settings.Save(); if (quiet) return;
            toast = new Toast(null, L.T("Screenshots are saved to a folder", "Снимки сохраняются в папку"), L.Ltr(Settings.Folder) + "\n" + L.T("You can change this in the icon menu.", "Изменить это можно в меню значка."), () => Output.Show(file), root.Screens, at.Area, 9); toast.Show();
        }
    }

    /// The whole monitor or all monitors at once: no window opens, the picture goes straight to the clipboard.
    async void Whole(bool all, int delay)
    {
        if (busy) return;
        busy = true;
        try
        {
            await HideToast(); if (delay > 0) await Task.Delay(delay);
            if (OperatingSystem.IsMacOS() && !Mac.Allowed) { AskMac(); return; }
            var shot = all ? await Capture.TakeAll(root.Screens) : await Capture.Take(root.Screens); var png = await Task.Run(() => Output.Png(shot.Image));
            Log($"{(all ? "all monitors" : "monitor")} {shot.Image.Width}x{shot.Image.Height}");
            await Output.Copy(root, png); var file = await Task.Run(() => Output.Finish(shot.Image, png)); Saved(file, shot, true); bool saving = false;
            var text = L.Ltr($"{shot.Image.Width} × {shot.Image.Height}") + "\n" + (file != null ? L.T("Click to show the file", "Нажмите, чтобы показать файл") : L.T("Click to save to a file", "Нажмите, чтобы сохранить"));
            toast = new Toast(shot.Image, all ? L.T("All monitors are copied", "Все экраны скопированы") : L.T("The monitor is copied", "Экран скопирован"), text,
                async () => { if (file != null) { Output.Show(file); return; } saving = true; var w = new FolderWindow(); w.Show(); try { await Output.SaveAs(w, shot.Image); } catch (Exception ex) { Log("save: " + ex); } w.Close(); shot.Image.Dispose(); }, root.Screens, shot.Area, 4.5);
            toast.Closed += (_, _) => Dispatcher.UIThread.Post(() => { if (!saving) shot.Image.Dispose(); }); // a click closes the note first and saves then
            toast.Show();
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            new MessageWindow(L.T("The screenshot failed", "Снимок не получился"), ex.Message).Show();
        }
        finally { busy = false; }
    }

    OverlayWindow open; // the screenshot that is being made
    async void Shoot(int delay)
    {
        if (busy) { open?.Repeat(); return; } // the key a second time: the last area again
        busy = true;
        try
        {
            await HideToast(); if (delay > 0) await Task.Delay(delay); // the menu must not be in the picture
            if (OperatingSystem.IsMacOS() && !Mac.Allowed) { AskMac(); return; }
            var t = System.Diagnostics.Stopwatch.StartNew();
            var shot = await Capture.Take(root.Screens);
            Log($"screenshot {shot.Image.Width}x{shot.Image.Height}, {t.ElapsedMilliseconds} ms");
            var w = open = new OverlayWindow(shot, await Task.Run(() => Desk.Windows(shot)));
            await w.Run(); open = null;
            if (w.Pin) new PinWindow(w.Done.Copy(), w.PinAt, shot.Scale).Show(); // it can be closed while the file is still being written
            if (w.Done is { } done) using (done)
            {
                var png = await Task.Run(() => Output.Png(done)); Exception failed = null; if (w.Copy) try { await Output.Copy(root, png); } catch (Exception ex) { failed = ex; }
                Saved(await Task.Run(() => Output.Finish(done, png)), shot, false); if (failed != null) throw failed; // the file is there in any case
            }
            if (w.OpenHistory) ShowHistory();
            if (w.OcrText != null) new TextWindow(w.OcrText, w.IsCode).Show();
            if (w.Slow && Settings.LightMode == "auto" && (DateTime.UtcNow - Settings.LightOffered).TotalDays >= 14) // asked rarely, and never after a choice in the menu
            {
                Settings.LightOffered = DateTime.UtcNow; Settings.Save();
                new LightWindow(() => { Settings.LightMode = "on"; Settings.Save(); MakeMenu(); }).Show();
            }
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            new MessageWindow(L.T("The screenshot failed", "Снимок не получился"), ex.Message).Show();
        }
        finally { busy = false; open = null; }
    }

    void ShowHistory()
    {
        if (history != null) { history.Activate(); return; }
        history = new HistoryWindow(b => new PinWindow(b, null, 1).Show());
        history.Closed += (_, _) => history = null;
        history.Show(); history.Activate();
    }
}

/// Where a finished screenshot goes: clipboard, file, history.
static class Output
{
    public const int Keep = 20;
    public static readonly string HistoryDir = Path.Combine(App.DataDir, "history");

    public static readonly (string Id, string Title)[] Formats = { ("png", "PNG"), ("jpg", "JPEG"), ("webp", "WebP") };
    static byte[] Pack(SKBitmap b, string format)
    {
        if (format == "png") return Png(b);
        using var i = SKImage.FromBitmap(b); using var d = format == "webp" ? i.Encode(SKEncodedImageFormat.Webp, 100) : i.Encode(SKEncodedImageFormat.Jpeg, 95); return d.ToArray(); // WebP with 100 is lossless
    }
    /// The history and the folder. Returns the file, if there is one.
    public static string Finish(SKBitmap b, byte[] png)
    {
        Remember(png); SaveError = null; var st = App.Settings; if (!st.AutoSave) return null;
        try { return SaveTo(st.Folder, st.Format, b, png); } catch (Exception ex) { SaveError = ex.Message; App.Log("autosave: " + ex); return null; }
    }
    /// Set when the folder could not be written.
    public static string SaveError;
    /// New folders are closed to other users of this computer, a folder that already exists stays as it is.
    public static void Folder(string dir)
    {
        if (OperatingSystem.IsWindows()) { Directory.CreateDirectory(dir); return; }
        if (Directory.Exists(dir)) return;
        if (Path.GetDirectoryName(dir) is { Length: > 0 } up) Folder(up); // the mode counts only for the last folder of a path
        Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
    /// Puts the picture into the folder of the day, for example NitSnap/2027-01-31/NitSnap 14-05-59.png
    public static string SaveTo(string folder, string format, SKBitmap b, byte[] png)
    {
        var now = DateTime.Now; var dir = Path.Combine(folder, now.ToString("yyyy-MM-dd")); Folder(dir);
        string name = $"NitSnap {now:HH-mm-ss}", file = Path.Combine(dir, name + "." + format); for (int i = 2; File.Exists(file); i++) file = Path.Combine(dir, $"{name} ({i}).{format}");
        File.WriteAllBytes(file, format == "png" ? png : Pack(b, format)); return file;
    }
    /// Shows the file in Finder, or opens its folder.
    public static void Show(string file) { try { if (OperatingSystem.IsMacOS()) Sh.Start("/usr/bin/open", "-R", file); else Sh.Start(Sh.Find("xdg-open") ?? "xdg-open", Path.GetDirectoryName(file)); } catch (Exception ex) { App.Log("open: " + ex.Message); } }

    /// One filter and light compression: four times faster than the usual settings, and the files are less than twice as big.
    public static byte[] Png(SKBitmap b) { using var p = b.PeekPixels(); using var d = p.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, 3)); return d.ToArray(); }
    /// The same picture for Avalonia.
    public static Bitmap View(SKBitmap b) => new(Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul, b.GetPixels(), new PixelSize(b.Width, b.Height), new Vector(96, 96), b.RowBytes);

    public static async Task Copy(TopLevel w, SKBitmap b) => await Copy(w, await Task.Run(() => Png(b)));
    public static async Task Copy(TopLevel w, byte[] png)
    {
        if (OperatingSystem.IsLinux()) { X11Clipboard.SetPng(png); return; }
        var data = new DataTransfer(); var item = new DataTransferItem();
        if (OperatingSystem.IsMacOS()) item.Set(DataFormat.CreateBytesPlatformFormat("public.png"), png); else item.SetBitmap(new Bitmap(new MemoryStream(png))); // the file as it is, packing it again would take time
        data.Add(item);
        await w.Clipboard.SetDataAsync(data);
    }
    public static Task CopyText(TopLevel w, string s)
    {
        if (!OperatingSystem.IsLinux()) return w.Clipboard.SetTextAsync(s);
        X11Clipboard.SetText(s); return Task.CompletedTask;
    }

    public static async Task<bool> SaveAs(TopLevel w, SKBitmap b)
    {
        var st = App.Settings; var sp = w.StorageProvider;
        string folder = st.SaveFolder == "" ? st.Folder : st.SaveFolder, first = st.SaveFormat == "" ? st.Format : st.SaveFormat;
        try { Folder(folder); } catch { }
        FilePickerFileType Type(string id, string title) => new(title) { Patterns = id == "jpg" ? new[] { "*.jpg", "*.jpeg" } : new[] { "*." + id }, AppleUniformTypeIdentifiers = new[] { id switch { "jpg" => "public.jpeg", "webp" => "org.webmproject.webp", _ => "public.png" } } };
        var f = await sp.SaveFilePickerAsync(new()
        {
            SuggestedStartLocation = await sp.TryGetFolderFromPathAsync(folder), DefaultExtension = first,
            SuggestedFileName = L.T("Screenshot", "Снимок") + $" {DateTime.Now:yyyy-MM-dd HH-mm-ss}",
            FileTypeChoices = Formats.OrderByDescending(x => x.Id == first).Select(x => Type(x.Id, x.Title)).ToArray()
        });
        if (f == null) return false;
        string format = Path.GetExtension(f.Name).ToLowerInvariant() switch { ".jpg" or ".jpeg" => "jpg", ".webp" => "webp", ".png" => "png", _ => first }; var data = await Task.Run(() => Pack(b, format));
        await using (var s = await f.OpenWriteAsync()) { if (s.CanSeek) s.SetLength(0); await s.WriteAsync(data); }
        var dir = Path.GetDirectoryName(f.Path.IsFile ? f.Path.LocalPath : null); if (dir != null) st.SaveFolder = dir;
        st.SaveFormat = format; st.Save(); return true;
    }

    public static string[] History() { try { return Directory.GetFiles(HistoryDir, "*.png").OrderByDescending(f => f, StringComparer.Ordinal).ToArray(); } catch { return Array.Empty<string>(); } }
    public static void Remember(SKBitmap b) { if (App.Settings.KeepHistory) Remember(Png(b)); }
    public static void Remember(byte[] png)
    {
        if (!App.Settings.KeepHistory) return;
        try
        {
            App.Private(App.DataDir); App.Private(HistoryDir); File.WriteAllBytes(Path.Combine(HistoryDir, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.png"), png);
            foreach (var old in History().Skip(Keep)) File.Delete(old);
        }
        catch (Exception ex) { App.Log("history: " + ex.Message); }
    }
}

/// Text recognition: Apple's own engine on macOS (nitsnap-ocr), Tesseract on Linux if it is installed. Both work offline.
static class Ocr
{
    static readonly string helper = Path.Combine(AppContext.BaseDirectory, "nitsnap-ocr");
    public static bool Available => OperatingSystem.IsMacOS() ? File.Exists(helper) : Sh.Find("tesseract") != null;

    public const int Most = 3;
    public static string LastNote;
    /// The languages in the menu: Tesseract's code and the name.
    public static readonly (string Id, string Name)[] Languages =
    {
        ("eng", "English"), ("rus", "Русский"), ("heb", "עברית"), ("ukr", "Українська"), ("spa", "Español"), ("por", "Português"),
        ("fra", "Français"), ("deu", "Deutsch"), ("ita", "Italiano"), ("ara", "العربية"), ("chi_sim", "简体中文"), ("jpn", "日本語")
    };
    /// Languages present on this computer.
    public static string[] Installed()
    {
        var tool = Sh.Find("tesseract"); if (tool == null) return Array.Empty<string>();
        return Sh.Run(tool, 10000, "--list-langs").Out.Split('\n').Select(x => x.Trim()).Where(x => x != "" && x != "osd" && !x.Contains(' ')).ToArray();
    }

    public static string Read(SKBitmap src)
    {
        var file = Path.Combine(Path.GetTempPath(), $"nitsnap-{Guid.NewGuid():N}.png");
        try
        {
            // Small screen text is recognized much better when enlarged.
            int k = Math.Max(src.Width, src.Height) * 2 <= 5000 ? 2 : 1, m = 20;
            using var big = Capture.New(src.Width * k + 2 * m, src.Height * k + 2 * m);
            using (var g = new SKCanvas(big)) using (var p = new SKPaint { FilterQuality = SKFilterQuality.High }) { g.Clear(src.GetPixel(0, 0)); g.DrawBitmap(src, SKRect.Create(m, m, src.Width * k, src.Height * k), p); }
            var png = Output.Png(big);
            (int Code, string Out, string Err) r;
            if (OperatingSystem.IsMacOS()) { File.WriteAllBytes(file, png); r = Sh.Run(helper, 30000, file); } // the temporary folder of macOS is private
            else
            {
                var have = Installed(); var use = (App.Settings.TextLanguages ?? Array.Empty<string>()).Where(have.Contains).Take(Most).ToArray();
                if (use.Length == 0) use = have.OrderByDescending(x => x == "eng").Take(1).ToArray();
                r = Sh.Run(Sh.Find("tesseract"), 30000, png, "stdin", "stdout", "--psm", "6", "--dpi", "192", "-l", use.Length > 0 ? string.Join("+", use) : "eng");
            }
            if (r.Code != 0) throw new InvalidOperationException(r.Err);
            LastNote = r.Err.Trim(); if (LastNote != "") App.Log("text recognition: " + LastNote);
            // Tesseract puts spaces between Chinese and Japanese characters.
            const string cjk = @"[\u3040-\u30ff\u3400-\u9fff\u3000-\u303f\uff00-\uffef]";
            return System.Text.RegularExpressions.Regex.Replace(r.Out, $"(?<={cjk}) +(?={cjk})", "").Trim();
        }
        finally { try { File.Delete(file); } catch { } }
    }
}

static class Autostart
{
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string FilePath => OperatingSystem.IsMacOS() ? Path.Combine(Home, "Library/LaunchAgents/io.github.americal.nitsnap.plist")
        : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Home, ".config"), "autostart/nitsnap.desktop");
    public static bool On => File.Exists(FilePath);
    public static void Set(bool on)
    {
        if (!on) { File.Delete(FilePath); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        if (OperatingSystem.IsMacOS())
        {
            string app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../.."));
            File.WriteAllText(FilePath, $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0"><dict>
                  <key>Label</key><string>io.github.americal.nitsnap</string>
                  <key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-g</string><string>{System.Security.SecurityElement.Escape(app)}</string><string>--args</string><string>--background</string></array>
                  <key>RunAtLoad</key><true/>
                </dict></plist>
                """);
        }
        else File.WriteAllText(FilePath, $"[Desktop Entry]\nType=Application\nName=NitSnap\nIcon=nitsnap\nExec=\"{Environment.ProcessPath}\" --background\nX-GNOME-Autostart-enabled=true\n");
    }
}

/// A key that works in every program.
abstract class Hotkey : IDisposable
{
    public string Id, Title;
    public abstract void Dispose();

    public static (string Id, string Title)[] Choices => OperatingSystem.IsMacOS()
        ? new[] { ("cmd-shift-2", "⇧⌘2"), ("ctrl-alt-s", "⌃⌥S"), ("f13", "F13 (Print Screen)") }
        : new[] { ("print", "Print Screen"), ("pause", "Pause"), ("scroll", "Scroll Lock") };
    /// Keys for the whole monitor and for all monitors.
    public static (string Id, string Title)[] MoreChoices => OperatingSystem.IsMacOS()
        ? new[] { ("alt-cmd-shift-2", "⌥⇧⌘2"), ("ctrl-cmd-shift-2", "⌃⇧⌘2"), ("ctrl-alt-a", "⌃⌥A"), ("ctrl-alt-d", "⌃⌥D") }
        : new[] { ("ctrl-print", "Ctrl+Print Screen"), ("ctrl-shift-print", "Ctrl+Shift+Print Screen"), ("shift-print", "Shift+Print Screen"), ("shift-pause", "Shift+Pause"), ("shift-scroll", "Shift+Scroll Lock") };

    public static Hotkey Make(string id, int slot, (string Id, string Title)[] choices, Action pressed)
    {
        var c = choices.FirstOrDefault(x => x.Id == id); if (c.Id == null) c = choices[0];
        try
        {
            Hotkey h = OperatingSystem.IsMacOS() ? MacHotkey.Try(c.Id, slot, pressed) : OperatingSystem.IsLinux() && !Capture.Wayland ? X11Hotkey.Try(c.Id, pressed) : null;
            if (h != null) { h.Id = c.Id; h.Title = c.Title; } else App.Log("key not available: " + c.Id);
            return h;
        }
        catch (Exception ex) { App.Log("key: " + ex); return null; }
    }
}

unsafe class MacHotkey : Hotkey
{
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    [StructLayout(LayoutKind.Sequential)] struct Spec { public uint Class, Kind; }
    [StructLayout(LayoutKind.Sequential)] struct KeyId { public uint Signature, Id; }
    [DllImport(Carbon)] static extern IntPtr GetApplicationEventTarget();
    [DllImport(Carbon)] static extern int InstallEventHandler(IntPtr target, delegate* unmanaged<IntPtr, IntPtr, IntPtr, int> f, nuint n, Spec* types, IntPtr data, out IntPtr handler);
    [DllImport(Carbon)] static extern int RegisterEventHotKey(uint code, uint mods, KeyId id, IntPtr target, uint options, out IntPtr key);
    [DllImport(Carbon)] static extern int UnregisterEventHotKey(IntPtr key);

    [DllImport(Carbon)] static extern int GetEventParameter(IntPtr e, uint name, uint type, IntPtr actual, nuint size, IntPtr got, KeyId* to);

    static readonly Action[] pressed = new Action[4]; static bool installed; IntPtr key;
    [UnmanagedCallersOnly] static int Handler(IntPtr call, IntPtr e, IntPtr data)
    {
        KeyId id; if (GetEventParameter(e, 0x2D2D2D2D /* ---- */, 0x686B6964 /* hkid */, IntPtr.Zero, (nuint)sizeof(KeyId), IntPtr.Zero, &id) == 0 && id.Id < 4) try { pressed[id.Id]?.Invoke(); } catch { }
        return 0;
    }

    public static MacHotkey Try(string id, int slot, Action act)
    {
        pressed[slot] = act; var target = GetApplicationEventTarget();
        if (!installed) { var spec = new Spec { Class = 0x6B657962 /* keyb */, Kind = 5 }; if (InstallEventHandler(target, &Handler, 1, &spec, IntPtr.Zero, out _) != 0) return null; installed = true; }
        var (code, mods) = id switch { "ctrl-alt-s" => (1u, 0x1800u), "ctrl-alt-a" => (0u, 0x1800u), "ctrl-alt-d" => (2u, 0x1800u), "alt-cmd-shift-2" => (19u, 0xB00u), "ctrl-cmd-shift-2" => (19u, 0x1300u), "f13" => (105u, 0u), _ => (19u, 0x300u) };
        return RegisterEventHotKey(code, mods, new KeyId { Signature = 0x4E697453, Id = (uint)slot }, target, 0, out var k) == 0 ? new MacHotkey { key = k } : null;
    }
    public override void Dispose() { if (key != IntPtr.Zero) UnregisterEventHotKey(key); key = IntPtr.Zero; }
}

unsafe class X11Hotkey : Hotkey
{
    const string Lib = "libX11.so.6";
    [DllImport(Lib)] static extern byte XKeysymToKeycode(IntPtr d, nuint sym);
    [DllImport(Lib)] static extern int XGrabKey(IntPtr d, int code, uint mods, nuint w, int owner, int pointer, int keyboard);
    [DllImport(Lib)] static extern int XSync(IntPtr d, int discard);
    [DllImport(Lib)] static extern int XPending(IntPtr d);
    [DllImport(Lib)] static extern int XNextEvent(IntPtr d, byte* e);
    [DllImport(Lib)] static extern int XConnectionNumber(IntPtr d);
    [DllImport(Lib)] static extern IntPtr XSetErrorHandler(IntPtr f);
    [StructLayout(LayoutKind.Sequential)] struct PollFd { public int Fd; public short Events, Got; }
    [DllImport("libc")] static extern int poll(PollFd* f, nuint n, int ms);

    static volatile bool failed;
    [UnmanagedCallersOnly] static int OnError(IntPtr d, IntPtr e) { failed = true; return 0; }
    volatile bool stop; Thread thread;

    public static X11Hotkey Try(string id, Action act)
    {
        var d = X11.XOpenDisplay(IntPtr.Zero); if (d == IntPtr.Zero) return null;
        int code = XKeysymToKeycode(d, id.Split('-')[^1] switch { "pause" => 0xFF13, "scroll" => 0xFF14, _ => 0xFF61 }); uint with = (id.Contains("shift") ? 1u : 0) | (id.Contains("ctrl") ? 4u : 0);
        if (code == 0) { X11.XCloseDisplay(d); return null; }
        failed = false; delegate* unmanaged<IntPtr, IntPtr, int> f = &OnError; var old = XSetErrorHandler((IntPtr)f);
        foreach (uint locks in new uint[] { 0, 2, 16, 18 }) XGrabKey(d, code, locks | with, X11.XDefaultRootWindow(d), 0, 1, 1); // with Caps Lock and Num Lock too
        XSync(d, 0); XSetErrorHandler(old);
        if (failed) { X11.XCloseDisplay(d); return null; }
        var h = new X11Hotkey(); h.thread = new Thread(() => h.Loop(d, act)) { IsBackground = true, Name = "hotkey" }; h.thread.Start(); return h;
    }
    void Loop(IntPtr d, Action act)
    {
        var e = stackalloc byte[256]; var p = new PollFd { Fd = XConnectionNumber(d), Events = 1 };
        while (!stop)
        {
            while (XPending(d) > 0) { XNextEvent(d, e); if (*(int*)e == 2) act(); }
            poll(&p, 1, 300);
        }
        X11.XCloseDisplay(d); // also releases the key
    }
    public override void Dispose() { stop = true; thread?.Join(2000); }
}

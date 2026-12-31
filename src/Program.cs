using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

// System libraries are taken from System32 only, never from the folder of the program.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NitSnap;

class Settings
{
    public string Hotkey { get; set; } = "PrintScreen";
    public string Language { get; set; } = "auto";
    public string SaveFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    public int ColorArgb { get; set; } = Color.FromArgb(255, 59, 48).ToArgb();
    public int Thickness { get; set; } = 3;
    public bool KeepHistory { get; set; } = true;
    /// Languages for copying text from an image, up to three.
    public string[] TextLanguages { get; set; } = { "eng", "rus" };
    /// Light mode for slow computers: "auto" offers it when painting is slow, "on", "off".
    public string LightMode { get; set; } = "auto";
    public DateTime LightOffered { get; set; }

    static string FilePath => Path.Combine(Program.DataDir, "settings.json");
    public static Settings Load()
    {
        try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }
    public void Save()
    {
        if (SelfTest.Active) return; // tests never touch the settings of the person at the computer
        try { Directory.CreateDirectory(Program.DataDir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this)); }
        catch (Exception ex) { Program.Log("settings: " + ex.Message); }
    }
}

static class Program
{
    public static Settings Settings;
    /// No shadows, less smoothing, 60 pictures a second.
    public static bool Light => Settings.LightMode == "on";
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NitSnap");

    public static void Check0(int code, string what)
    {
        if (code != 0) throw new InvalidOperationException($"{what}: {code}");
    }
    public static void Log(string s)
    {
        try { Directory.CreateDirectory(DataDir); File.AppendAllText(Path.Combine(DataDir, "log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}\r\n"); } catch { }
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Settings = Settings.Load();
        L.Use(Settings.Language);
        if (args.Length > 2 && args[0] == "--docs") return Docs.Make(args[1], args[2]);
        if (args.Length > 1 && args[0] == "--bench") return Bench.Run(args[1], args.Contains("light"));
        if (args.Length > 1 && args[0] == "--smooth") return Bench.Smooth(args[1], args.Contains("light"));
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest.Run(args[1], true);
        if (args.Length > 1 && args[0] == "--uitest") return SelfTest.Run(args[1], false);

        if (args.Contains("--autostart")) Autostart.Set(true);

        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NitSnap.Quit");
        if (args.Contains("--quit")) { quit.Set(); return 0; } // used by the installer

        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NitSnap.Capture", out bool first);
        if (!first) { signal.Set(); return 0; } // already running: starting it again takes a screenshot

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log(e.Exception.ToString());
        quit.Reset();
        using var tray = new Tray(signal, quit);
        Application.Run();
        return 0;
    }
}

/// A shortcut in the Startup folder.
static class Autostart
{
    static string Link => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "NitSnap.lnk");
    public static bool On => File.Exists(Link);
    public static void Set(bool on)
    {
        if (!on) { File.Delete(Link); return; }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic s = shell.CreateShortcut(Link);
        s.TargetPath = Application.ExecutablePath;
        s.WorkingDirectory = AppContext.BaseDirectory;
        s.Save();
    }
}

class Tray : NativeWindow, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    const int WM_HOTKEY = 0x312, WM_APP_CAPTURE = 0x8001, WM_APP_QUIT = 0x8002;
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

    static readonly (string Id, string Title, Keys Key)[] Keys_ =
    {
        ("PrintScreen", "Print Screen", Keys.PrintScreen),
        ("Pause", "Pause", Keys.Pause),
        ("ScrollLock", "Scroll Lock", Keys.Scroll),
    };

    public static (string Id, string Title)[] Choices => Keys_.Select(k => (k.Id, k.Title)).ToArray();

    readonly NotifyIcon icon = new();
    readonly System.Windows.Forms.Timer retry = new() { Interval = 3000 };
    readonly RegisteredWaitHandle wait, waitQuit;
    bool registered, busy;

    ContextMenuStrip MakeMenu()
    {
        var menu = Theme.Menu();
        // Wait for the menu to close so that it is not in the picture.
        menu.Items.Add(L.T("Take a screenshot", "Сделать снимок"), null, async (_, _) => { await Task.Delay(250); Shoot(); });
        menu.Items.Add(L.T("Recent screenshots", "Последние снимки"), null, (_, _) => ShowHistory());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Settings", "Настройки"), null, (_, _) => ShowSettings(false));
        menu.Items.Add(L.T("Open screenshots folder", "Открыть папку снимков"), null, (_, _) =>
        {
            Directory.CreateDirectory(Program.Settings.SaveFolder);
            Process.Start(new ProcessStartInfo(Program.Settings.SaveFolder) { UseShellExecute = true });
        });
        menu.Items.Add(L.T("About NitSnap", "О программе"), null, (_, _) => { if (about is { IsDisposed: false }) about.Activate(); else { about = new AboutWindow(); about.Show(); } });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Exit", "Выход"), null, (_, _) => Application.Exit());
        return menu;
    }

    public Tray(EventWaitHandle signal, EventWaitHandle quit)
    {
        CreateHandle(new CreateParams());
        icon.Icon = new Icon(typeof(Tray).Assembly.GetManifestResourceStream("nitsnap.ico"), SystemInformation.SmallIconSize);
        icon.ContextMenuStrip = MakeMenu();
        icon.MouseClick += async (_, e) => { if (e.Button == MouseButtons.Left) { await Task.Delay(150); Shoot(); } };
        icon.BalloonTipClicked += (_, _) => { var act = onBalloon; onBalloon = null; act?.Invoke(); }; icon.BalloonTipClosed += (_, _) => onBalloon = null;
        icon.Visible = true;

        retry.Tick += (_, _) => Register(false);
        Register(true);
        // Warm-up: the first screenshot must not wait for the graphics driver.
        try { foreach (var s in Screen.AllScreens) Capture.Take(s).Dispose(); } catch (Exception ex) { Program.Log("warm-up: " + ex.Message); }
        wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => PostMessage(Handle, WM_APP_CAPTURE, IntPtr.Zero, IntPtr.Zero), null, -1, false);
        waitQuit = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => PostMessage(Handle, WM_APP_QUIT, IntPtr.Zero, IntPtr.Zero), null, -1, true);
    }

    AboutWindow about; SettingsWindow settings;
    /// Opens the settings, or builds them again in another language.
    public void ShowSettings(bool again)
    {
        if (settings is { IsDisposed: false })
        {
            if (!again) { settings.Activate(); return; }
            var old = settings; settings = new SettingsWindow(this) { StartPosition = FormStartPosition.Manual, Location = old.Location }; settings.Show(); old.Close(); return;
        }
        settings = new SettingsWindow(this); settings.Show();
    }
    /// After a change of the interface language.
    public void Retitle() { icon.ContextMenuStrip = MakeMenu(); Register(false); }

    public void Register(bool notify)
    {
        if (registered) UnregisterHotKey(Handle, 1);
        var k = Keys_.FirstOrDefault(x => x.Id == Program.Settings.Hotkey);
        if (k.Id == null) k = Keys_[0];
        registered = RegisterHotKey(Handle, 1, 0x4000 /* NOREPEAT */, (uint)k.Key);
        icon.Text = registered ? "NitSnap" : L.T($"NitSnap: {k.Title} is taken", $"NitSnap: клавиша {k.Title} занята");
        retry.Enabled = !registered; // take the key as soon as it is released
        if (!registered && notify)
        {
            Program.Log($"hotkey {k.Id} busy");
            icon.ShowBalloonTip(5000, L.T("The key is taken", "Клавиша занята"), L.T($"Another program uses {k.Title}. Pick another key in the settings or close that program.", $"{k.Title} сейчас использует другая программа. Выберите другую клавишу в настройках или закройте ту программу."), ToolTipIcon.Warning);
        }
    }

    HistoryWindow history;
    void Pin(Bitmap b, Point at) => new PinWindow(b, at).Show();
    void ShowHistory()
    {
        if (history is { IsDisposed: false }) { history.Activate(); return; }
        history = new HistoryWindow(Pin); history.Show();
    }

    /// Asks once in two weeks at most, and never after a choice in the settings.
    void OfferLight()
    {
        var s = Program.Settings; if (s.LightMode != "auto" || (DateTime.UtcNow - s.LightOffered).TotalDays < 14) return;
        s.LightOffered = DateTime.UtcNow; s.Save(); Program.Log("painting is slow, light mode offered");
        onBalloon = () => { s.LightMode = "on"; s.Save(); icon.ShowBalloonTip(4000, L.T("Light mode is on", "Облегчённый режим включён"), L.T("You can turn it off in the settings.", "Выключить его можно в настройках."), ToolTipIcon.Info); };
        icon.ShowBalloonTip(10000, L.T("Is NitSnap slow here?", "NitSnap работает рывками?"), L.T("Click here to turn on the light mode: no shadows, less work for the computer.", "Нажмите сюда, чтобы включить облегчённый режим: без теней, меньше нагрузка на компьютер."), ToolTipIcon.Info);
    }
    Action onBalloon;

    void Shoot()
    {
        if (busy) return;
        busy = true;
        try
        {
            var screen = Screen.FromPoint(Cursor.Position);
            var shot = Capture.Take(screen);
            if (Capture.LastError != null)
            {
                Program.Log("HDR capture failed: " + Capture.LastError);
                icon.ShowBalloonTip(5000, L.T("Colors may be too bright", "Цвета могут быть ярче"), L.T("HDR capture failed, so an ordinary screenshot was taken.", "Не удалось снять HDR-картинку, снимок сделан обычным способом."), ToolTipIcon.Warning);
            }
            using var f = new Overlay(screen.Bounds, shot);
            f.ShowDialog();
            if (f.CopyImage != null) using (f.CopyImage) Output.CopyAndRemember(f.CopyImage);
            if (f.PinImage != null) Pin(f.PinImage, f.PinAt);
            if (f.OpenHistory) ShowHistory();
            if (f.OcrText != null)
            {
                bool copied = true;
                try { Clipboard.SetDataObject(f.OcrText, true, 10, 100); } catch (ExternalException) { copied = false; }
                new TextWindow(f.OcrText, copied).Show();
            }
            if (f.Slow) OfferLight();
        }
        catch (Exception ex)
        {
            Program.Log(ex.ToString());
            icon.ShowBalloonTip(5000, L.T("The screenshot failed", "Снимок не получился"), ex.Message, ToolTipIcon.Error);
        }
        finally { busy = false; }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY || m.Msg == WM_APP_CAPTURE) { Shoot(); return; }
        if (m.Msg == WM_APP_QUIT) { Application.Exit(); return; }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        wait.Unregister(null); waitQuit.Unregister(null);
        icon.Visible = false; icon.Dispose(); retry.Dispose();
        UnregisterHotKey(Handle, 1);
        DestroyHandle();
    }
}

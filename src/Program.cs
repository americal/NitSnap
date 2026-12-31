using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace NitSnap;

class Settings
{
    public string Hotkey { get; set; } = "PrintScreen";
    public string Language { get; set; } = "auto";
    public string SaveFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    public int ColorArgb { get; set; } = Color.FromArgb(255, 59, 48).ToArgb();
    public int Thickness { get; set; } = 3;
    public bool KeepHistory { get; set; } = true;

    static string FilePath => Path.Combine(Program.DataDir, "settings.json");
    public static Settings Load()
    {
        try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }
    public void Save()
    {
        try { Directory.CreateDirectory(Program.DataDir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this)); }
        catch (Exception ex) { Program.Log("settings: " + ex.Message); }
    }
}

static class Program
{
    public static Settings Settings;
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
        ("Pause", "Pause", Keys.Pause),
        ("PrintScreen", "Print Screen", Keys.PrintScreen),
        ("ScrollLock", "Scroll Lock", Keys.Scroll),
    };

    readonly NotifyIcon icon = new();
    ToolStripMenuItem keyMenu;
    readonly System.Windows.Forms.Timer retry = new() { Interval = 3000 };
    readonly RegisteredWaitHandle wait, waitQuit;
    bool registered, busy;

    ContextMenuStrip MakeMenu()
    {
        keyMenu = new ToolStripMenuItem(L.T("Screenshot key", "Клавиша снимка"));
        var menu = Theme.Menu(); Theme.Style(keyMenu.DropDown);
        // Wait for the menu to close so that it is not in the picture.
        menu.Items.Add(L.T("Take a screenshot", "Сделать снимок"), null, async (_, _) => { await Task.Delay(250); Shoot(); });
        foreach (var k in Keys_)
            keyMenu.DropDownItems.Add(new ToolStripMenuItem(k.Title, null, (_, _) => { Program.Settings.Hotkey = k.Id; Program.Settings.Save(); Register(true); }) { Tag = k.Id });
        menu.Items.Add(L.T("Recent screenshots", "Последние снимки"), null, (_, _) => ShowHistory());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(keyMenu);
        var keep = new ToolStripMenuItem(L.T("Keep screenshot history", "Хранить историю снимков")) { Checked = Program.Settings.KeepHistory };
        keep.Click += (_, _) => { keep.Checked = Program.Settings.KeepHistory = !Program.Settings.KeepHistory; Program.Settings.Save(); };
        menu.Items.Add(keep);
        menu.Items.Add(L.T("Open screenshots folder", "Открыть папку снимков"), null, (_, _) =>
        {
            Directory.CreateDirectory(Program.Settings.SaveFolder);
            Process.Start(new ProcessStartInfo(Program.Settings.SaveFolder) { UseShellExecute = true });
        });
        var auto = new ToolStripMenuItem(L.T("Start with Windows", "Запускать вместе с Windows")) { Checked = Autostart.On };
        auto.Click += (_, _) => { Autostart.Set(!Autostart.On); auto.Checked = Autostart.On; };
        menu.Items.Add(auto);
        var lang = new ToolStripMenuItem("Language / Язык"); Theme.Style(lang.DropDown);
        foreach (var (id, title) in new[] { ("auto", L.T("Same as Windows", "Как в Windows")), ("en", "English"), ("ru", "Русский") })
            lang.DropDownItems.Add(new ToolStripMenuItem(title, null, (_, _) =>
            {
                Program.Settings.Language = id; Program.Settings.Save(); L.Use(id);
                icon.ContextMenuStrip = MakeMenu(); Register(false);
            }) { Checked = Program.Settings.Language == id });
        menu.Items.Add(lang);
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
        icon.Visible = true;

        retry.Tick += (_, _) => Register(false);
        Register(true);
        // Warm-up: the first screenshot must not wait for the graphics driver.
        try { foreach (var s in Screen.AllScreens) Capture.Take(s).Dispose(); } catch (Exception ex) { Program.Log("warm-up: " + ex.Message); }
        wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => PostMessage(Handle, WM_APP_CAPTURE, IntPtr.Zero, IntPtr.Zero), null, -1, false);
        waitQuit = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => PostMessage(Handle, WM_APP_QUIT, IntPtr.Zero, IntPtr.Zero), null, -1, true);
    }

    void Register(bool notify)
    {
        if (registered) UnregisterHotKey(Handle, 1);
        var k = Keys_.FirstOrDefault(x => x.Id == Program.Settings.Hotkey);
        if (k.Id == null) k = Keys_[0];
        registered = RegisterHotKey(Handle, 1, 0x4000 /* NOREPEAT */, (uint)k.Key);
        foreach (ToolStripMenuItem i in keyMenu.DropDownItems) i.Checked = (string)i.Tag == k.Id;
        icon.Text = registered ? $"NitSnap: {k.Title}" : L.T($"NitSnap: {k.Title} is taken", $"NitSnap: клавиша {k.Title} занята");
        retry.Enabled = !registered; // take the key as soon as it is released
        if (!registered && notify)
        {
            Program.Log($"hotkey {k.Id} busy");
            icon.ShowBalloonTip(5000, L.T("The key is taken", "Клавиша занята"), L.T($"Another program uses {k.Title}. Pick another key in the icon menu or close that program.", $"{k.Title} сейчас использует другая программа. Выберите другую клавишу в меню значка или закройте ту программу."), ToolTipIcon.Warning);
        }
    }

    HistoryWindow history;
    void Pin(Bitmap b, Point at) => new PinWindow(b, at).Show();
    void ShowHistory()
    {
        if (history is { IsDisposed: false }) { history.Activate(); return; }
        history = new HistoryWindow(Pin); history.Show();
    }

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
            if (f.PinImage != null) Pin(f.PinImage, f.PinAt);
            if (f.OpenHistory) ShowHistory();
            if (f.OcrText != null)
            {
                bool copied = true;
                try { Clipboard.SetDataObject(f.OcrText, true, 10, 100); } catch (ExternalException) { copied = false; }
                new TextWindow(f.OcrText, copied).Show();
            }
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

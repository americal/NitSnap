using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

// System libraries are taken from System32 only, never from the folder of the program.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NitSnap;

class Settings
{
    public string Hotkey { get; set; } = "PrintScreen";
    /// Keys for the whole monitor and for all monitors, "" for none.
    public string ScreenHotkey { get; set; } = "Ctrl+PrintScreen";
    public string AllHotkey { get; set; } = "Ctrl+Shift+PrintScreen";
    public string Language { get; set; } = "auto";
    /// "auto" is the theme of Windows, "dark", "light".
    public string Theme { get; set; } = "auto";
    /// The color of buttons and frames, an id from Accents, and the last color of the person's own as #RRGGBB.
    public string Accent { get; set; } = "blue";
    public string OwnAccent { get; set; } = "";
    /// Every finished screenshot is saved here, in a folder for each day.
    public bool AutoSave { get; set; } = true;
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "NitSnap");
    public string Format { get; set; } = "png";
    /// The mouse cursor is in the screenshots.
    public bool ShowCursor { get; set; }
    /// The first automatic file was announced.
    public bool AutoTold { get; set; }
    /// What "Save to file" used last, "" for the folder and the format above.
    public string SaveFolder { get; set; } = "";
    public string SaveFormat { get; set; } = "";
    public int ColorArgb { get; set; } = Color.FromArgb(255, 59, 48).ToArgb();
    public int Thickness { get; set; } = 3;
    /// What the rectangle tool draws, a name from Figure.
    public string Figure { get; set; } = "Rect";
    /// The emoji chosen last.
    public string Emoji { get; set; } = "👍";
    /// The form of the spotlight, Round or Ellipse.
    public string Spotlight { get; set; } = "Round";
    /// The place of the last screenshot on its monitor: x, y, width, height.
    public int[] LastArea { get; set; }
    public bool AutoUpdate { get; set; } = true;
    /// Without automatic updates: tells once about every new version, and which one it told about last.
    public bool UpdateNotice { get; set; } = true;
    public string ToldVersion { get; set; } = "";
    public DateTime UpdateChecked { get; set; }
    /// The version whose news the person has seen.
    public string SeenVersion { get; set; } = "";
    public bool KeepHistory { get; set; } = true;
    /// Languages for copying text from an image, up to three.
    public string[] TextLanguages { get; set; } = { "eng", "rus" };
    /// Light mode for slow computers: "auto" offers it when painting is slow, "on", "off".
    public string LightMode { get; set; } = "auto";
    public DateTime LightOffered { get; set; }

    static string FilePath => Path.Combine(Program.DataDir, "settings.json");
    public static Settings Load()
    {
        Found = File.Exists(FilePath);
        try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) { if (Found) Program.Log("settings: " + ex.Message); return new(); }
    }
    /// There were settings when the program started: it is not the first start.
    public static bool Found;
    public void Save()
    {
        if (SelfTest.Active) return; // tests never touch the settings of the person at the computer
        // Written aside and then put in place, so that a power cut cannot leave half a file.
        try { Directory.CreateDirectory(Program.DataDir); var part = FilePath + ".new"; File.WriteAllText(part, new JavaScriptSerializer().Serialize(this)); if (File.Exists(FilePath)) File.Replace(part, FilePath, null); else File.Move(part, FilePath); }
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

    /// The log keeps its newer half when it grows over a megabyte.
    static void TrimLog()
    {
        var f = Path.Combine(DataDir, "log.txt");
        try { if (new FileInfo(f) is { Exists: true, Length: > 1 << 20 }) { var t = File.ReadAllText(f); File.WriteAllText(f, t.Substring(t.Length / 2)); } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Settings = Settings.Load();
        L.Use(Settings.Language);
#if TESTS
        if (args.Length > 2 && args[0] == "--docs") return Docs.Make(args[1], args[2]);
        if (args.Length > 1 && args[0] == "--bench") return Bench.Run(args[1], args.Contains("light"));
        if (args.Length > 1 && args[0] == "--smooth") return Bench.Smooth(args[1], args.Contains("light"));
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest.Run(args[1], true);
        if (args.Length > 1 && args[0] == "--uitest") return SelfTest.Run(args[1], false, args.Length > 2 ? args[2] : "all");
#endif

        if (args.Contains("--autostart")) Autostart.Set(true);

        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NitSnap.Quit");
        if (args.Contains("--quit")) { quit.Set(); return 0; } // used by the installer

        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NitSnap.Capture", out bool first);
        if (!first) { signal.Set(); return 0; } // already running: starting it again takes a screenshot

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log(e.Exception.ToString());
        quit.Reset(); TrimLog();
        using var tray = new Tray(signal, quit);
        Application.Run();
        return 0;
    }
}

#if !TESTS
/// Stands in for the tests, which are not in this build.
static class SelfTest { public static bool Active => false; }
#endif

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

    static readonly (string Id, string Title, uint Mod, Keys Key)[] More =
    {
        ("Ctrl+PrintScreen", "Ctrl + Print Screen", 2, Keys.PrintScreen),
        ("Ctrl+Shift+PrintScreen", "Ctrl + Shift + Print Screen", 6, Keys.PrintScreen),
        ("Shift+PrintScreen", "Shift + Print Screen", 4, Keys.PrintScreen),
        ("Ctrl+Alt+PrintScreen", "Ctrl + Alt + Print Screen", 3, Keys.PrintScreen),
        ("Shift+Pause", "Shift + Pause", 4, Keys.Pause),
        ("Shift+ScrollLock", "Shift + Scroll Lock", 4, Keys.Scroll),
    };
    /// Keys for the whole monitor and for all monitors.
    public static (string Id, string Title)[] MoreChoices => new[] { ("", L.T("No key", "Без клавиши")) }.Concat(More.Select(k => (k.Id, k.Title))).ToArray();

    readonly NotifyIcon icon = new();
    readonly System.Windows.Forms.Timer retry = new() { Interval = 3000 };
    readonly RegisteredWaitHandle wait, waitQuit;
    readonly bool[] registered = new bool[4]; bool busy; Toast toast; // 1: an area, 2: the monitor, 3: all monitors
    readonly ToolStripMenuItem[] shots = new ToolStripMenuItem[4];

    ContextMenuStrip MakeMenu()
    {
        var menu = Theme.Menu(); bool was = newer?.Visible == true;
        newer = new ToolStripMenuItem(was ? L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", Updates.Newest.ToString(3)) : "", null, (_, _) => UpdateFromNote()) { Visible = was }; menu.Items.Add(newer);
        // Wait for the menu to close so that it is not in the picture.
        void Shot(int id, string title, Action act) { shots[id] = new ToolStripMenuItem(title, null, async (_, _) => { await Task.Delay(250); act(); }); menu.Items.Add(shots[id]); }
        Shot(1, L.T("Capture an area", "Снимок области"), Shoot);
        Shot(2, L.T("Capture this monitor", "Снимок этого экрана"), () => Whole(false));
        Shot(3, L.T("Capture all monitors", "Снимок всех экранов"), () => Whole(true));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Recent screenshots", "Последние снимки"), null, (_, _) => ShowHistory());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Settings", "Настройки"), null, (_, _) => ShowSettings(false));
        menu.Items.Add(L.T("Open screenshots folder", "Открыть папку снимков"), null, (_, _) =>
        {
            try { Directory.CreateDirectory(Program.Settings.Folder); Process.Start(new ProcessStartInfo(Program.Settings.Folder) { UseShellExecute = true }); }
            catch (Exception ex) { Program.Log("folder: " + ex.Message); icon.ShowBalloonTip(5000, L.T("The folder cannot be opened", "Папка не открывается"), ex.Message, ToolTipIcon.Warning); }
        });
        menu.Items.Add(L.T("About NitSnap", "О программе"), null, (_, _) => { if (about is { IsDisposed: false }) about.Activate(); else { about = new AboutWindow(); about.Show(); } });
        menu.Items.Add(new ToolStripSeparator());
#if DEV
        menu.Items.Add("dev: note about a new version", null, async (_, _) => { icon.Icon = dotted ??= Dotted(); Tell("9.9.9"); await Task.Delay(20000); Remind(); }); // only in test versions, to see how it looks
#endif
        menu.Items.Add(L.T("Exit", "Выход"), null, (_, _) => Application.Exit());
        return menu;
    }

    public Tray(EventWaitHandle signal, EventWaitHandle quit)
    {
        CreateHandle(new CreateParams()); Theme.Update();
        plain = new Icon(typeof(Tray).Assembly.GetManifestResourceStream("nitsnap.ico"), SystemInformation.SmallIconSize); icon.Icon = plain;
        icon.ContextMenuStrip = MakeMenu(); Updates.Recall(Program.Settings.ToldVersion); Remind();
        icon.MouseClick += async (_, e) => { if (e.Button == MouseButtons.Left) { await Task.Delay(150); Shoot(); } };
        icon.BalloonTipClicked += (_, _) => { var act = onBalloon; onBalloon = null; act?.Invoke(); }; icon.BalloonTipClosed += (_, _) => onBalloon = null;
        icon.Visible = true;

        retry.Tick += (_, _) => Take();
        Register(1);
        // Warm-up: the first screenshot must not wait for the graphics driver.
        try { foreach (var s in Screen.AllScreens) Capture.Take(s).Dispose(); } catch (Exception ex) { Program.Log("warm-up: " + ex.Message); }
        wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => PostMessage(Handle, WM_APP_CAPTURE, IntPtr.Zero, IntPtr.Zero), null, -1, false);
        waitQuit = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => PostMessage(Handle, WM_APP_QUIT, IntPtr.Zero, IntPtr.Zero), null, -1, true);
        ShowNews(); daily.Tick += (_, _) => Update(); daily.Start();
    }

    // ---------- updates ----------
    readonly System.Windows.Forms.Timer daily = new() { Interval = 60000 }; bool waiting;
    /// Nothing that would be lost is open. The settings and the news are closed without a question.
    bool Free(bool byHand) => !busy && Application.OpenForms.Cast<Form>().All(f => f is NewsWindow || byHand && f is SettingsWindow or AboutWindow) && (byHand || !Updates.FullScreen);
    async void Update()
    {
        daily.Interval = 20 * 60000; if (!waiting) Updates.Clean();
        var s = Program.Settings; bool due = Math.Abs((DateTime.UtcNow - s.UpdateChecked).TotalHours) >= 20;
        if (!s.AutoUpdate)
        {
            if (s.UpdateNotice && due) { s.UpdateChecked = DateTime.UtcNow; s.Save(); await Updates.Look(); }
            Remind(); return;
        }
        if (!Free(false) || !waiting && !due) return;
        waiting = !await Updates.Run(() => Free(false) && s.AutoUpdate);
    }
    readonly Icon plain; Icon dotted; ToolStripMenuItem newer;
    /// For those who update by hand: one note about every new version, and a dot on the icon until it is installed.
    public void Remind()
    {
        var s = Program.Settings; bool on = Updates.Newer && !s.AutoUpdate && s.UpdateNotice; Mark(on); if (!on) return;
        string v = Updates.Newest.ToString(3); if (s.ToldVersion == v || busy || Updates.FullScreen) return; // it can wait
        s.ToldVersion = v; s.Save(); Tell(v);
    }
    void Mark(bool on)
    {
        newer.Visible = on; if (on) newer.Text = L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", Updates.Newest.ToString(3));
        if (on) dotted ??= Dotted(); icon.Icon = on ? dotted : plain;
    }
    void Tell(string v) { onBalloon = UpdateFromNote; icon.ShowBalloonTip(10000, L.T("NitSnap {0} is available", "Вышла версия NitSnap {0}", v), L.T("Click here to update.", "Нажмите сюда, чтобы обновить."), ToolTipIcon.Info); }
    void UpdateFromNote() { ShowSettings(false); if (Updates.Newer) UpdateNow(); } // the settings show how far it is
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    Icon Dotted()
    {
        using var b = plain.ToBitmap();
        using (var g = Graphics.FromImage(b)) { float d = b.Width * .5f; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.FillEllipse(Brushes.White, b.Width - d, b.Height - d, d, d); using var c = new SolidBrush(Color.FromArgb(255, 82, 60)); d -= b.Width / 8f; g.FillEllipse(c, b.Width - d - b.Width / 16f, b.Height - d - b.Height / 16f, d, d); }
        IntPtr h = b.GetHicon(); try { using var i = Icon.FromHandle(h); return (Icon)i.Clone(); } finally { DestroyIcon(h); }
    }
    /// The button in the settings.
    public async void UpdateNow() => waiting = !await Updates.Run(() => Free(true));
    void ShowNews()
    {
        var s = Program.Settings; string was = s.SeenVersion; if (was == About.Version) return;
        s.SeenVersion = About.Version; s.Save(); if (!Settings.Found) return; // the first start
        var news = News.Since(was); if (news.Length > 0) new NewsWindow(news).Show();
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
    /// After a change of the theme: open windows are built again. Menus take the new colors when they open.
    public void Restyle()
    {
        if (settings is { IsDisposed: false }) ShowSettings(true);
        if (history is { IsDisposed: false }) { var old = history; history = new HistoryWindow(Pin) { StartPosition = FormStartPosition.Manual, Bounds = old.Bounds }; history.Show(); old.Close(); }
        if (about is { IsDisposed: false }) { var old = about; about = new AboutWindow { StartPosition = FormStartPosition.Manual, Location = old.Location }; about.Show(); old.Close(); }
    }
    /// After a change of the interface language.
    public void Retitle() { icon.ContextMenuStrip = MakeMenu(); Take(); }

    /// The key for a kind of screenshot; the title is null if there is none.
    static (string Title, uint Mod, Keys Key) KeyFor(int id)
    {
        if (id == 1) { var k = Keys_.FirstOrDefault(x => x.Id == Program.Settings.Hotkey); if (k.Id == null) k = Keys_[0]; return (k.Title, 0, k.Key); }
        var m = More.FirstOrDefault(x => x.Id == (id == 2 ? Program.Settings.ScreenHotkey : Program.Settings.AllHotkey)); return (m.Title, m.Mod, m.Key);
    }
    /// Takes the keys that are free. The others are tried again until another program releases them.
    void Take()
    {
        bool missing = false;
        for (int id = 1; id <= 3; id++)
        {
            var k = KeyFor(id); if (k.Title == null) { shots[id].ShortcutKeyDisplayString = ""; continue; }
            if (!registered[id]) registered[id] = RegisterHotKey(Handle, id, k.Mod | 0x4000 /* NOREPEAT */, (uint)k.Key);
            missing |= !registered[id]; shots[id].ShortcutKeyDisplayString = registered[id] ? k.Title : L.T("{0} is taken", "{0} занята", k.Title);
        }
        icon.Text = registered[1] ? "NitSnap" : Cut("NitSnap: " + L.T("{0} is taken", "клавиша {0} занята", KeyFor(1).Title));
        if (retry.Enabled != missing) retry.Enabled = missing;
    }
    static string Cut(string s) => s.Length > 63 ? s.Substring(0, 62) + "…" : s; // Windows allows no more here
    /// After a change of the keys; says so if key number "about" is taken by another program.
    public void Register(int about)
    {
        for (int id = 1; id <= 3; id++) if (registered[id]) { UnregisterHotKey(Handle, id); registered[id] = false; }
        Take(); var k = KeyFor(about); if (registered[about] || k.Title == null) return;
        Program.Log($"hotkey {k.Title} busy");
        icon.ShowBalloonTip(5000, L.T("The key is taken", "Клавиша занята"), L.T("Another program uses {0}. Pick another key in the settings or close that program.", "{0} сейчас использует другая программа. Выберите другую клавишу в настройках или закройте ту программу.", k.Title), ToolTipIcon.Warning);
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

    Overlay open; // the screenshot that is being made
    void Shoot()
    {
        if (busy) { if (open is { HasArea: false }) open.Repeat(); return; } // the key a second time: the last area again
        busy = true;
        try
        {
            var screen = Screen.FromPoint(Cursor.Position);
            using var pointer = ReadPointer(); var shot = Capture.Take(screen); AddPointer(pointer, shot, screen.Bounds.Location);
            CheckHdr();
            using var f = open = new Overlay(screen.Bounds, shot, Desk.Windows(screen.Bounds));
            f.ShowDialog(); open = null;
            if (f.CopyImage != null) using (f.CopyImage) Saved(Output.Finish(f.CopyImage, true).File);
            if (f.PinImage != null) { Pin(f.PinImage, f.PinAt); Saved(Output.Finish(f.PinImage, false).File); }
            if (f.OpenHistory) ShowHistory();
            if (f.OcrText != null)
            {
                bool copied = true;
                try { Clipboard.SetDataObject(f.OcrText, true, 10, 100); } catch (ExternalException) { copied = false; }
                new TextWindow(f.OcrText, copied, f.IsCode).Show();
            }
            if (f.Slow) OfferLight();
        }
        catch (Exception ex) { Failed(ex); }
        finally { busy = false; open = null; }
    }
    /// A screenshot without the cursor is better than none, so problems with it only go to the log.
    static Pointer ReadPointer() { if (Program.Settings.ShowCursor) try { return Pointer.Read(); } catch (Exception ex) { Program.Log("cursor: " + ex.Message); } return null; }
    static void AddPointer(Pointer p, Bitmap shot, Point corner) { try { p?.Draw(shot, corner); } catch (Exception ex) { Program.Log("cursor: " + ex.Message); } }
    void Failed(Exception ex) { Program.Log(ex.ToString()); icon.ShowBalloonTip(5000, L.T("The screenshot failed", "Снимок не получился"), ex.Message, ToolTipIcon.Error); }
    void CheckHdr()
    {
        if (Capture.LastError == null) return;
        Program.Log("HDR capture failed: " + Capture.LastError);
        icon.ShowBalloonTip(5000, L.T("Colors may be too bright", "Цвета могут быть ярче"), L.T("HDR capture failed, so an ordinary screenshot was taken.", "Не удалось снять HDR-картинку, снимок сделан обычным способом."), ToolTipIcon.Warning);
    }
    /// The first automatic file is announced, so that nobody is surprised by the folder. A folder that cannot be written is announced too.
    void Saved(string file)
    {
        var s = Program.Settings;
        if (Output.SaveError != null) { onBalloon = () => ShowSettings(false); icon.ShowBalloonTip(6000, L.T("Not saved to the folder", "Снимок не сохранён в папку"), Output.SaveError, ToolTipIcon.Warning); return; }
        if (file == null || s.AutoTold) return;
        s.AutoTold = true; s.Save(); onBalloon = () => ShowSettings(false);
        icon.ShowBalloonTip(10000, L.T("Screenshots are saved to a folder", "Снимки сохраняются в папку"), s.Folder + "\n" + L.T("Click here to change the folder or turn this off.", "Нажмите сюда, чтобы сменить папку или отключить это."), ToolTipIcon.Info);
    }

    /// The whole monitor or all monitors at once: no window opens, the picture goes straight to the clipboard.
    async void Whole(bool all)
    {
        if (busy) return;
        busy = true; Bitmap shot = null;
        try
        {
            toast?.Close(); var screen = Screen.FromPoint(Cursor.Position);
            using (var pointer = ReadPointer()) { shot = all ? Capture.TakeAll() : Capture.Take(screen); AddPointer(pointer, shot, all ? SystemInformation.VirtualScreen.Location : screen.Bounds.Location); }
            CheckHdr();
            var png = await Task.Run(() => Output.Png(shot)); // seconds of work on a large desktop must not stop the program
            var (copied, file) = Output.Finish(shot, true, png); Saved(file);
            if (copied || file != null) { toast = new Toast(shot, screen, copied, file, all); toast.Show(); shot = null; }
        }
        catch (Exception ex) { Failed(ex); }
        finally { shot?.Dispose(); busy = false; }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam > 1) { Whole((int)m.WParam == 3); return; }
        if (m.Msg == WM_HOTKEY || m.Msg == WM_APP_CAPTURE) { Shoot(); return; }
        if (m.Msg == WM_APP_QUIT) { Application.Exit(); return; }
        if (m.Msg == 0x1A && m.LParam != IntPtr.Zero && Marshal.PtrToStringUni(m.LParam) == "ImmersiveColorSet" && Theme.Update()) Restyle(); // the theme of Windows was changed
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        wait.Unregister(null); waitQuit.Unregister(null);
        icon.Visible = false; icon.Dispose(); plain.Dispose(); dotted?.Dispose(); retry.Dispose(); daily.Dispose();
        for (int id = 1; id <= 3; id++) if (registered[id]) UnregisterHotKey(Handle, id);
        DestroyHandle();
    }
}

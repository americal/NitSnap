using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NitSnapSetup;

/// NitSnapSetup.exe            window with options
/// NitSnapSetup.exe /silent    install without questions (keeps the current autostart choice, on for a first install)
/// Uninstall.exe [/silent]     the same file, copied next to the program under another name
static class Setup
{
    public const string App = "NitSnap", Author = "Michael Shapar";
    static readonly string[] Files = { "NitSnap.exe", "NitSnap.exe.config", "tesseract.exe", @"tessdata\rus.traineddata", @"tessdata\eng.traineddata", @"tessdata\heb.traineddata", "GPL-3.0.txt", "Licenses.txt" };
    static readonly string[] Old = { "NitSnap.Ocr.exe" }; // from older versions
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Dir = Path.Combine(Local, "Programs", App);
    static readonly string Data = Path.Combine(Local, App);
    static readonly string Uninstaller = Path.Combine(Dir, "Uninstall.exe");
    const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + App;
    static string Lnk(Environment.SpecialFolder f) => Path.Combine(Environment.GetFolderPath(f), App + ".lnk");

    static readonly bool ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ru" or "be" or "uk";
    public static string T(string en, string r) => ru ? r : en;

    [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint flags);

    [STAThread]
    static int Main(string[] args)
    {
        // The installer runs from the Downloads folder: a library that somebody put next to it must not be loaded.
        SetDefaultDllDirectories(0x800);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool silent = args.Any(a => a.TrimStart('/', '-').Equals("silent", StringComparison.OrdinalIgnoreCase));
        bool remove = Path.GetFileName(Application.ExecutablePath).Equals("Uninstall.exe", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!silent) { Application.Run(new Wizard(remove)); return 0; }
            if (remove) Uninstall(false);
            else { Install(!Installed || HasAutostart, HasDesktop); Start(); }
            return 0;
        }
        catch (Exception ex)
        {
            if (!silent) MessageBox.Show(ex.Message, App, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    public static bool Installed => File.Exists(Path.Combine(Dir, "NitSnap.exe"));
    public static bool HasAutostart => File.Exists(Lnk(Environment.SpecialFolder.Startup));
    public static bool HasDesktop => File.Exists(Lnk(Environment.SpecialFolder.DesktopDirectory));

    public static void Install(bool autostart, bool desktop)
    {
        StopRunning();
        using var pack = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"));
        foreach (var name in Files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Dir, name)));
            using var from = pack.Entries.FirstOrDefault(e => e.FullName.Replace('/', '\\') == name)?.Open() ?? throw new InvalidOperationException("The installer is damaged: " + name);
            using var to = File.Create(Path.Combine(Dir, name));
            from.CopyTo(to);
        }
        foreach (var name in Old) File.Delete(Path.Combine(Dir, name));
        File.Copy(Application.ExecutablePath, Uninstaller, true);

        Shortcut(Lnk(Environment.SpecialFolder.Programs), true);
        Shortcut(Lnk(Environment.SpecialFolder.Startup), autostart);
        Shortcut(Lnk(Environment.SpecialFolder.DesktopDirectory), desktop);

        using var k = Registry.CurrentUser.CreateSubKey(RegKey);
        k.SetValue("DisplayName", App);
        k.SetValue("DisplayVersion", Application.ProductVersion);
        k.SetValue("DisplayIcon", Path.Combine(Dir, "NitSnap.exe"));
        k.SetValue("Publisher", Author);
        k.SetValue("InstallLocation", Dir);
        k.SetValue("UninstallString", $"\"{Uninstaller}\"");
        k.SetValue("QuietUninstallString", $"\"{Uninstaller}\" /silent");
        k.SetValue("EstimatedSize", (int)(new DirectoryInfo(Dir).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024), RegistryValueKind.DWord);
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public static void Start() => Process.Start(new ProcessStartInfo(Path.Combine(Dir, "NitSnap.exe")) { WorkingDirectory = Dir, UseShellExecute = true });

    static void Shortcut(string path, bool on)
    {
        if (!on) { if (File.Exists(path)) File.Delete(path); return; }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic s = shell.CreateShortcut(path);
        s.TargetPath = Path.Combine(Dir, "NitSnap.exe");
        s.WorkingDirectory = Dir;
        s.Save();
    }

    /// Asks the installed copy to quit, then waits. Copies started from other folders are left alone.
    static void StopRunning()
    {
        Process[] Mine() => Process.GetProcessesByName(App).Where(p =>
        {
            try { return p.MainModule.FileName.StartsWith(Dir + "\\", StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }).ToArray();
        if (Mine().Length == 0) return;
        if (EventWaitHandle.TryOpenExisting(@"Local\NitSnap.Quit", out var quit)) using (quit) quit.Set();
        for (int i = 0; i < 40 && Mine().Length > 0; i++) Thread.Sleep(100);
        foreach (var p in Mine()) { p.Kill(); p.WaitForExit(3000); }
    }

    public static void Uninstall(bool data)
    {
        StopRunning();
        foreach (var f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.Startup, Environment.SpecialFolder.DesktopDirectory }) Shortcut(Lnk(f), false);
        foreach (var f in Files.Concat(Old)) if (File.Exists(Path.Combine(Dir, f))) File.Delete(Path.Combine(Dir, f));
        var langs = Path.Combine(Dir, "tessdata"); if (Directory.Exists(langs) && !Directory.EnumerateFileSystemEntries(langs).Any()) Directory.Delete(langs);
        if (data && Directory.Exists(Data)) Directory.Delete(Data, true);
        Registry.CurrentUser.DeleteSubKeyTree(RegKey, false);
        // A running program cannot delete itself: cmd does it a moment later and removes the folder if it is empty.
        // Full paths, so that nothing else with these names can run instead.
        string sys = Environment.SystemDirectory;
        Process.Start(new ProcessStartInfo(Path.Combine(sys, "cmd.exe"), $"/d /c {Path.Combine(sys, "ping.exe")} -n 3 127.0.0.1 >nul & del \"{Uninstaller}\" & rd \"{Dir}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = sys });
    }
}

class Wizard : Form
{
    // The theme of Windows, dark if it does not tell.
    static readonly bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null) is not 1;
    static readonly Color Back = dark ? Color.FromArgb(32, 33, 36) : Color.FromArgb(249, 250, 252), Card = dark ? Color.FromArgb(52, 54, 59) : Color.FromArgb(230, 232, 237), Ink = dark ? Color.FromArgb(236, 237, 240) : Color.FromArgb(38, 40, 45),
        Muted = dark ? Color.FromArgb(165, 168, 175) : Color.FromArgb(98, 101, 108), Accent = Color.FromArgb(76, 141, 255);
    readonly bool remove;
    readonly Label title = new() { AutoSize = false, Bounds = new Rectangle(132, 34, 330, 36), Font = new Font("Segoe UI", 18, FontStyle.Bold), ForeColor = Ink };
    readonly Label text = new() { AutoSize = false, Bounds = new Rectangle(134, 74, 330, 62), Font = new Font("Segoe UI", 10), ForeColor = Muted };
    readonly CheckBox a, b;
    readonly Button go, no;
    bool done;

    public Wizard(bool remove)
    {
        this.remove = remove;
        Text = Setup.App; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); BackColor = Back; ForeColor = Ink;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(490, 268); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        var logo = new PictureBox { Bounds = new Rectangle(30, 34, 80, 80), SizeMode = PictureBoxSizeMode.Zoom, Image = Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png")) };
        a = Box(148); b = Box(178);
        go = Btn(250, Accent, Color.White); no = Btn(368, Card, Ink);
        go.Click += (_, _) => Go(); no.Click += (_, _) => Close(); CancelButton = no; AcceptButton = go;
        no.Text = Setup.T("Cancel", "Отмена");
        if (remove)
        {
            title.Text = Setup.T("Remove NitSnap?", "Удалить NitSnap?");
            text.Text = Setup.T("Screenshots you saved to files will stay.", "Снимки, которые вы сохранили в файлы, останутся.");
            a.Text = Setup.T("Also delete settings and the screenshot history", "Удалить также настройки и историю снимков"); b.Visible = false;
            go.Text = Setup.T("Remove", "Удалить");
        }
        else
        {
            title.Text = "NitSnap " + Application.ProductVersion;
            text.Text = Setup.T("Screenshots that match your screen, even in HDR.\nNo administrator rights needed.", "Снимки, которые совпадают с экраном, даже в HDR.\nПрава администратора не нужны.");
            a.Text = Setup.T("Start with Windows", "Запускать вместе с Windows"); a.Checked = !Setup.Installed || Setup.HasAutostart;
            b.Text = Setup.T("Desktop shortcut", "Ярлык на рабочем столе"); b.Checked = Setup.HasDesktop;
            go.Text = Setup.Installed ? Setup.T("Update", "Обновить") : Setup.T("Install", "Установить");
        }
        var by = new Label { AutoSize = false, Bounds = new Rectangle(28, 226, 214, 20), Font = new Font("Segoe UI", 9), ForeColor = Muted, Text = Setup.T("Author: ", "Автор: ") + Setup.Author };
        Controls.AddRange(new Control[] { logo, title, text, a, b, by, go, no });
    }

    static CheckBox Box(int y) => new() { Bounds = new Rectangle(136, y, 340, 26), Font = new Font("Segoe UI", 10), ForeColor = Ink, FlatStyle = FlatStyle.Flat };
    static Button Btn(int x, Color back, Color fore)
    {
        var r = new Button { Bounds = new Rectangle(x, 218, 108, 34), Font = new Font("Segoe UI", 10, FontStyle.Bold), FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore };
        r.FlatAppearance.BorderSize = 0; return r;
    }

    void Go()
    {
        if (done) { Setup.Start(); Close(); return; }
        go.Enabled = no.Enabled = false; Cursor = Cursors.WaitCursor; Refresh();
        try
        {
            if (remove) Setup.Uninstall(a.Checked); else Setup.Install(a.Checked, b.Checked);
            a.Visible = b.Visible = false;
            if (remove) { title.Text = Setup.T("Removed", "Удалено"); text.Text = Setup.T("NitSnap is no longer on this PC.", "NitSnap больше нет на этом компьютере."); go.Visible = false; }
            else
            {
                done = true; title.Text = Setup.T("Ready", "Готово");
                text.Text = Setup.T("Press Print Screen to take a screenshot.\nThe icon near the clock has the settings.", "Нажмите Print Screen, чтобы сделать снимок.\nНастройки в значке возле часов.");
                go.Text = Setup.T("Run", "Запустить");
            }
            no.Text = Setup.T("Close", "Закрыть");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Setup.App, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        go.Enabled = no.Enabled = true; Cursor = Cursors.Default;
    }
}

using System.Diagnostics;
using System.Drawing.Drawing2D;


using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using NitSnap;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NitSnapSetup;

/// NitSnapSetup.exe            window with options
/// NitSnapSetup.exe /silent    install without questions (keeps the current autostart choice, on for a first install)
/// Uninstall.exe [/silent]     the same program without the files to install, see the folder "uninstall"
static class Setup
{
    public const string App = "NitSnap", Author = "Michael Shapar";
    static readonly string[] Files = { "Uninstall.exe", "NitSnap.exe", "NitSnap.exe.config", "tesseract.exe", @"tessdata\rus.traineddata", @"tessdata\eng.traineddata", @"tessdata\heb.traineddata", "GPL-3.0.txt", "Licenses.txt" };
    static readonly string[] Old = { "NitSnap.Ocr.exe" }; // from older versions
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Dir = Path.Combine(Local, "Programs", App);
    static readonly string Data = Path.Combine(Local, App);
    static readonly string Uninstaller = Path.Combine(Dir, "Uninstall.exe");
    const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + App;
    static string Lnk(Environment.SpecialFolder f) => Path.Combine(Environment.GetFolderPath(f), App + ".lnk");

    // ---------- the settings of the program ----------
    static string SettingsFile => Path.Combine(Data, "settings.json");
    /// null if the file cannot be read right now.
    static Dictionary<string, object> ReadSettings()
    {
        if (!File.Exists(SettingsFile)) return new();
        try { return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile)) ?? new(); } catch (Exception ex) { return ex is IOException or UnauthorizedAccessException ? null : new(); }
    }
    /// The language chosen before, or "auto".
    public static string Language => ReadSettings() is { } all && all.TryGetValue("Language", out var l) && l is string s && L.All.Any(x => x.Id == s) ? s : "auto";
    /// Changes only the language, everything else in the settings stays.
    static void SaveLanguage(string id)
    {
        bool first = !File.Exists(SettingsFile); var all = ReadSettings(); if (all == null || !first && Language == id) return; // better the old language than lost settings
        all["Language"] = id; if (first) all["SeenVersion"] = Application.ProductVersion; // nothing is new for somebody who starts today
        Directory.CreateDirectory(Data); var part = SettingsFile + ".new"; File.WriteAllText(part, new JavaScriptSerializer().Serialize(all)); if (first) File.Move(part, SettingsFile); else File.Replace(part, SettingsFile, null);
    }

    [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint flags);

    [STAThread]
    static int Main(string[] args)
    {
        // The installer runs from the Downloads folder: a library that somebody put next to it must not be loaded.
        SetDefaultDllDirectories(0x800); L.Use(Language);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool silent = args.Any(a => a.TrimStart('/', '-').Equals("silent", StringComparison.OrdinalIgnoreCase));
        if (args.Length == 2 && args[0] == "--uitest") { File.WriteAllText(Path.Combine(args[1], "setup.txt"), Wizard.Test(Path.Combine(args[1], "setup"))); return 0; }
        bool remove = Path.GetFileName(Application.ExecutablePath).Equals("Uninstall.exe", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!silent) { Application.Run(new Wizard(remove)); return 0; }
            if (remove) Uninstall(false);
            else { try { Install(!Installed || HasAutostart, HasDesktop, null); } finally { if (Installed) Start(); } } // a failed update must not leave the person without the program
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

    public static void Install(bool autostart, bool desktop, string language)
    {
        StopRunning();
        foreach (var name in Files) Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Dir, name)));
        Unpack();
        // First everything is unpacked, then it is put in place: a full disk cannot leave half a program.
        foreach (var name in Files) Patiently(() => { var to = Path.Combine(Dir, name); if (File.Exists(to)) File.Replace(to + ".new", to, null); else File.Move(to + ".new", to); });
        if (language != null) SaveLanguage(language);
        foreach (var name in Old) File.Delete(Path.Combine(Dir, name));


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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Packed { public IntPtr Name; public int Size, Error; public short Date, Time, Attributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string To; }
    delegate uint Step(IntPtr context, uint what, IntPtr a, IntPtr b);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupIterateCabinetW(string cab, uint zero, Step step, IntPtr context);

    /// Unpacks every file under its name with ".new" at the end.
    static void Unpack()
    {
        var cab = Path.Combine(Dir, "payload.new"); var left = new HashSet<string>(Files);
        try
        {
            using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.cab") ?? throw new InvalidOperationException("The installer is damaged")) using (var to = File.Create(cab)) from.CopyTo(to);
            Step step = (_, what, a, b) =>
            {
                if (what == 0x13) return 0; // a file is ready
                if (what != 0x11) return 2; // this is not about a file in the cabinet
                var f = Marshal.PtrToStructure<Packed>(a); var name = Marshal.PtrToStringUni(f.Name); if (!left.Remove(name)) return 2; // only files from the list
                f.To = Path.Combine(Dir, name + ".new"); Marshal.StructureToPtr(f, a, false); return 1;
            };
            if (!SetupIterateCabinetW(cab, 0, step, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if (left.Count > 0) throw new InvalidOperationException("The installer is damaged: " + left.First());
        }
        finally { Patiently(() => File.Delete(cab)); }
    }

    /// A virus scanner can hold a new file for a moment.
    static void Patiently(Action act)
    {
        for (int i = 0; ; i++) try { act(); return; } catch (Exception ex) when (i < 20 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
    }

    /// Starts the program and makes sure that it stays: right after an update a virus scanner or the last moments of the old copy can stop it.
    public static void Start()
    {
        for (int i = 0; i < 4; i++)
        {
            try { Process.Start(new ProcessStartInfo(Path.Combine(Dir, "NitSnap.exe")) { WorkingDirectory = Dir, UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) when (i < 3) { }
            Thread.Sleep(1500); if (Running().Length > 0) return;
        }
    }
    static Process[] Running() => Process.GetProcessesByName(App).Where(p =>
    {
        try { return p.MainModule.FileName.StartsWith(Dir + "\\", StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }).ToArray();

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
        // The list is made once: a copy that is just closing cannot be asked for its path any more, but it still counts as running.
        var mine = Running(); if (mine.Length == 0) return;
        if (EventWaitHandle.TryOpenExisting(@"Local\NitSnap.Quit", out var quit)) using (quit) quit.Set();
        foreach (var p in mine)
            using (p) if (!p.WaitForExit(5000)) try { p.Kill(); p.WaitForExit(3000); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } // it closed in the meantime
    }

    public static void Uninstall(bool data)
    {
        StopRunning();
        foreach (var f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.Startup, Environment.SpecialFolder.DesktopDirectory }) Shortcut(Lnk(f), false);
        foreach (var f in Files.Concat(Old).Concat(Files.Select(f => f + ".new"))) if (f != "Uninstall.exe" && File.Exists(Path.Combine(Dir, f))) File.Delete(Path.Combine(Dir, f));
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
    readonly Label title = new() { AutoSize = false, Bounds = new Rectangle(132, 30, 334, 38), ForeColor = Ink };
    readonly Label text = new() { AutoSize = false, Bounds = new Rectangle(134, 72, 334, 62), ForeColor = Muted };
    readonly Label word = new() { AutoSize = false, Bounds = new Rectangle(134, 142, 110, 28), ForeColor = Ink, TextAlign = ContentAlignment.MiddleLeft }, by = new() { AutoSize = false, ForeColor = Muted };
    readonly ComboBox lang = new() { Bounds = new Rectangle(250, 142, 226, 28), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 22, BackColor = Card, ForeColor = Ink, MaxDropDownItems = 14 };
    readonly PictureBox logo = new() { Bounds = new Rectangle(30, 34, 80, 80), SizeMode = PictureBoxSizeMode.Zoom };
    readonly CheckBox a, b;
    readonly Button go, no;
    bool done;

    public Wizard(bool remove)
    {
        this.remove = remove;
        Text = Setup.App; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); BackColor = Back; ForeColor = Ink;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        int low = remove ? 218 : 256;
        ClientSize = new Size(490, low + 50); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        logo.Image = Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"));
        a = Box(remove ? 148 : 182); b = Box(212);
        go = Btn(250, low, Accent, Color.White); no = Btn(368, low, Card, Ink); by.Bounds = new Rectangle(28, low + 8, 214, 22);
        go.Click += (_, _) => Go(); no.Click += (_, _) => Close(); CancelButton = no; AcceptButton = go;
        if (remove) b.Visible = word.Visible = lang.Visible = false;
        else
        {
            a.Checked = !Setup.Installed || Setup.HasAutostart; b.Checked = Setup.HasDesktop;
            lang.Font = new Font("Segoe UI", 10); foreach (var l in L.All) lang.Items.Add(l.Name); lang.SelectedIndex = Array.FindIndex(L.All, l => l.Id == L.Id);
            lang.DrawItem += (_, e) =>
            {
                if (e.Index < 0) return; bool on = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var back = new SolidBrush(on ? Accent : Card)) e.Graphics.FillRectangle(back, e.Bounds);
                TextRenderer.DrawText(e.Graphics, L.All[e.Index].Name, lang.Font, Rectangle.Inflate(e.Bounds, -4, 0), on ? Color.White : Ink, TextFormatFlags.VerticalCenter | (L.RightToLeft ? TextFormatFlags.Right : TextFormatFlags.Left));
            };
            lang.SelectedIndexChanged += (_, _) => { L.Use(L.All[lang.SelectedIndex].Id); Write(); };
        }
        Controls.AddRange(new Control[] { logo, title, text, word, lang, a, b, by, go, no });
        Load += (_, _) => Write(); Write();
    }

    static CheckBox Box(int y) => new() { Bounds = new Rectangle(136, y, 340, 26), ForeColor = Ink, FlatStyle = FlatStyle.Flat };
    static Button Btn(int x, int y, Color back, Color fore)
    {
        var r = new Button { Bounds = new Rectangle(x, y, 108, 34), FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore };
        r.FlatAppearance.BorderSize = 0; return r;
    }

    bool mirrored;
    /// Writes everything in the chosen language. Right to left languages get the window mirrored.
    void Write()
    {
        if (mirrored != L.RightToLeft)
        {
            mirrored = L.RightToLeft; RightToLeft = mirrored ? RightToLeft.Yes : RightToLeft.No;
            foreach (Control c in Controls) c.Left = ClientSize.Width - c.Right;
        }
        void Put(Control c, string s, float size, bool bold = false, int edge = 0)
        {
            var st = bold ? FontStyle.Bold : FontStyle.Regular; c.Text = s; var f = new Font(L.Font, size, st); // smaller letters where the text needs more room
            while (size > 7 && TextRenderer.MeasureText(s, f, new Size(c.Width - edge, int.MaxValue), TextFormatFlags.WordBreak) is var m && (m.Width > c.Width - edge || m.Height > c.Height)) f = new Font(L.Font, size -= .5f, st);
            c.Font = f;
        }
        Put(no, done || gone ? L.T("Close", "Закрыть") : L.T("Cancel", "Отмена"), 10, true, 6); Put(by, L.T("Author: ", "Автор: ") + Setup.Author, 9);
        if (gone) { Put(title, L.T("Removed", "Удалено"), 18, true); Put(text, L.T("NitSnap is no longer on this PC.", "NitSnap больше нет на этом компьютере."), 10); return; }
        if (remove)
        {
            Put(title, L.T("Remove NitSnap?", "Удалить NitSnap?"), 18, true); Put(text, L.T("Screenshots you saved to files will stay.", "Снимки, которые вы сохранили в файлы, останутся."), 10);
            Put(a, L.T("Also delete settings and the screenshot history", "Удалить также настройки и историю снимков"), 10, false, 24); Put(go, L.T("Remove", "Удалить"), 10, true, 6); return;
        }
        if (done)
        {
            Put(title, L.T("Ready", "Готово"), 18, true); Put(text, L.T("Press Print Screen to take a screenshot.\nThe icon near the clock has the settings.", "Нажмите Print Screen, чтобы сделать снимок.\nНастройки в значке возле часов."), 10);
            Put(go, L.T("Run", "Запустить"), 10, true, 6); return;
        }
        Put(title, "NitSnap " + Application.ProductVersion, 18, true); Put(word, L.T("Language", "Язык"), 10);
        Put(text, L.T("Screenshots that match your screen, even in HDR.\nNo administrator rights needed.", "Снимки, которые совпадают с экраном, даже в HDR.\nПрава администратора не нужны."), 10);
        Put(a, L.T("Start with Windows", "Запускать вместе с Windows"), 10, false, 24); Put(b, L.T("Desktop shortcut", "Ярлык на рабочем столе"), 10, false, 24);
        Put(go, Setup.Installed ? L.T("Update", "Обновить") : L.T("Install", "Установить"), 10, true, 6);
    }
    /// The chosen language; "auto" follows Windows as long as the person keeps its language.
    string Chosen => L.Id == L.System_() && Setup.Language == "auto" ? "auto" : L.Id;

    /// For the test: a picture of the window in every language, and the texts that do not fit.
    public static string Test(string dir)
    {
        var bad = new List<string>(); Directory.CreateDirectory(dir);
        foreach (bool remove in new[] { false, true })
            foreach (var (id, _) in L.All)
                foreach (bool after in new[] { false, true })
                {
                    L.Use("en"); using var w = new Wizard(remove) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -9000) }; w.Show(); L.Use(id); (w.done, w.gone) = (after && !remove, after && remove); w.Write();
                    foreach (Control c in w.Controls) if (c.Visible && c is Label or ButtonBase && TextRenderer.MeasureText(c.Text, c.Font, new Size(c.Width, int.MaxValue), TextFormatFlags.WordBreak) is var m && (m.Width > c.Width || m.Height > c.Height)) bad.Add(id + ": " + c.Text);
                    Application.DoEvents(); using var p = new Bitmap(w.Width, w.Height); w.DrawToBitmap(p, new Rectangle(Point.Empty, w.Size)); p.Save(Path.Combine(dir, $"{id}-{(remove ? "remove" : "setup")}{(after ? "-done" : "")}.png")); w.Close();
                }
        return string.Join("\r\n", bad.Concat(L.Missing.Select(t => "no translation: " + t)));
    }

    bool gone;
    void Go()
    {
        if (done) { Setup.Start(); Close(); return; }
        go.Enabled = no.Enabled = false; Cursor = Cursors.WaitCursor; Refresh();
        try
        {
            Cursor = Cursors.WaitCursor; if (remove) Setup.Uninstall(a.Checked); else Setup.Install(a.Checked, b.Checked, Chosen);
            a.Visible = b.Visible = word.Visible = lang.Visible = false; if (remove) { gone = true; go.Visible = false; } else done = true;
            Write();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Setup.App, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        go.Enabled = no.Enabled = true; Cursor = Cursors.Default;
    }
}

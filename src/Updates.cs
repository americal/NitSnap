using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace NitSnap;

/// Looks for a newer version on GitHub, downloads its installer, checks it and runs it.
/// GitHub learns what it learns from any visitor; nothing about the person or the screenshots is sent.
static class Updates
{
    public static readonly Version Current = new(About.Version.Split('-')[0]);
    /// A test version: the published version with the same number is newer.
    static readonly bool test = About.Version.Contains("-");
    public static bool Newer => Newest != null && (Newest > Current || test && Newest == Current);
    /// After a start: the version that the person was told about is still there.
    public static void Recall(string told) { if (Newest == null && Version.TryParse(told, out var v)) Newest = v; }
    /// The newest version on GitHub, null if it is not known yet.
    public static Version Newest { get; private set; }
    public static bool Working { get; private set; }
    /// A line for the settings; a function, because the language can change meanwhile.
    public static Func<string> Status { get; private set; }
    public static event Action Changed;
    static void Say(Func<string> s) { Status = s; Changed?.Invoke(); }

    const int Largest = 80 << 20;
    static string Dir => Path.Combine(Program.DataDir, "update");
    /// A copy that was not installed, for example one built by hand, does not replace itself.
    static bool Installed => File.Exists(Path.Combine(AppContext.BaseDirectory, "Uninstall.exe"));

    static DateTime looked;
    /// Only finds out the newest version, for the settings.
    public static async Task Look()
    {
        if (Working || (DateTime.UtcNow - looked).TotalMinutes < 10) return;
        try { await Check(); } catch (Exception ex) { Program.Log("update: " + ex.Message); }
        Changed?.Invoke();
    }
    /// The page of the newest release sends the browser to the page of its version: that answer is enough.
    static async Task Check()
    {
        looked = DateTime.UtcNow;
        var q = (HttpWebRequest)WebRequest.Create(About.Site + "/releases/latest"); q.Method = "HEAD"; q.AllowAutoRedirect = false; q.UserAgent = "NitSnap";
        using var stop = new System.Threading.Timer(_ => q.Abort(), null, 20000, Timeout.Infinite);
        using var a = await q.GetResponseAsync(); Newest = Parse(a.Headers["Location"]) ?? throw new InvalidDataException("GitHub: " + (int)((HttpWebResponse)a).StatusCode);
    }
    internal static Version Parse(string page)
    {
        var m = Regex.Match(page ?? "", "^" + Regex.Escape(About.Site) + @"/releases/tag/v([0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4})\z"); return m.Success ? new Version(m.Groups[1].Value) : null;
    }

    /// Updates if there is something newer. "free" tells whether NitSnap may be closed now.
    /// Returns false if a newer version has to wait until NitSnap is not in use.
    public static async Task<bool> Run(Func<bool> free)
    {
        if (Working) return true;
        Working = true; Say(() => L.T("Checking for updates…", "Проверяю обновления…"));
        try
        {
            await Check(); Program.Settings.UpdateChecked = DateTime.UtcNow; Program.Settings.Save();
            if (!Newer) { Say(() => L.T("You have the newest version", "У вас самая новая версия")); return true; }
            if (!Installed) { Say(null); About.Open(About.Site + "/releases/latest"); return true; }
            if (!free()) { Busy(); return false; }
            string v = Newest.ToString(3); int shown = 0; void Percent(int p) { if (p != shown) { shown = p; Say(() => L.T("Downloading version {0}…", "Скачиваю версию {0}…", v) + $" {p}%"); } }
            Percent(-1); var file = await Download(v, Percent);
            using (var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) // nobody can change the file between the check and the start
            {
                Verify(held, file, v); if (!free()) { Busy(); return false; }
                Program.Log($"updating {Current} to {v}"); using var p = Process.Start(new ProcessStartInfo(file, "/silent") { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
                await Task.Run(() => p.WaitForExit(120000)); // the installer closes NitSnap long before that
                throw new InvalidOperationException(p.HasExited ? "NitSnapSetup: " + p.ExitCode : "NitSnapSetup");
            }
        }
        catch (Exception ex) { Program.Log("update: " + ex); string why = ex.Message; Say(() => L.T("Could not update: ", "Не удалось обновить: ") + why); return true; }
        finally { Working = false; Changed?.Invoke(); }
    }
    static void Busy() => Say(() => L.T("First close the pinned screenshots and other NitSnap windows.", "Сначала закройте закреплённые снимки и другие окна NitSnap."));

    static string hash; // from the list of checksums of the release
    static async Task<string> Download(string v, Action<int> percent)
    {
        Clean(); string from = $"{About.Site}/releases/download/v{v}/", dir = Path.Combine(Dir, Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "NitSnapSetup.exe"), sums = Path.Combine(dir, "sums.txt"); Directory.CreateDirectory(dir);
        await Get(from + "SHA256SUMS-windows.txt", sums, 4096, _ => { });
        var m = Regex.Match(File.ReadAllText(sums), @"^([0-9a-fA-F]{64})\s+\*?NitSnapSetup\.exe\s*$", RegexOptions.Multiline); if (!m.Success) throw Damaged();
        hash = m.Groups[1].Value; await Get(from + "NitSnapSetup.exe", file, Largest, percent); return file;
    }
    static Exception Damaged() => new InvalidDataException(L.T("the downloaded file is damaged", "скачанный файл повреждён"));
    /// Downloads a file, but never more than "most", and gives up after a minute without news.
    static async Task Get(string url, string file, int most, Action<int> percent)
    {
        using var web = new WebClient(); using var stop = new CancellationTokenSource(60000); using var _ = stop.Token.Register(web.CancelAsync); web.Headers["User-Agent"] = "NitSnap";
        web.DownloadProgressChanged += (_, e) =>
        {
            if (e.BytesReceived > most || e.TotalBytesToReceive > most) { web.CancelAsync(); return; }
            try { stop.CancelAfter(60000); } catch (ObjectDisposedException) { }
            if (e.TotalBytesToReceive > 0) percent(e.ProgressPercentage);
        };
        await web.DownloadFileTaskAsync(url, file); if (new FileInfo(file).Length > most) throw Damaged();
    }
    static void Verify(Stream s, string file, string v) => Verify(s, file, v, hash);
    /// The checksum must be the published one, and the file must be the installer of exactly this version: an older one could bring back old bugs.
    internal static void Verify(Stream s, string file, string v, string want)
    {
        using var sha = SHA256.Create(); var got = string.Concat(sha.ComputeHash(s).Select(b => b.ToString("x2"))); var i = FileVersionInfo.GetVersionInfo(file);
        if (!got.Equals(want, StringComparison.OrdinalIgnoreCase) || i.ProductName != "NitSnap" || i.ProductVersion != v) throw Damaged();
    }
    /// Removes the installer of the last update.
    public static void Clean() { try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    /// A game, a film or a presentation fills the screen.
    public static bool FullScreen => SHQueryUserNotificationState(out int s) == 0 && s is 2 or 3 or 4;
}

/// What is new, shown once after an update. It does not take the keyboard from the program in use.
class NewsWindow : ThemedForm
{
    protected override bool ShowWithoutActivation => true;
    public NewsWindow(string[] lines) : base("NitSnap", false)
    {
        int w = 440, y = 58; ClientSize = new Size(S(w), S(200)); ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        Txt(this, L.T("NitSnap is updated to {0}", "NitSnap обновлён до {0}", About.Version), 24, 18, w - 48, 34, F(14, true));
        foreach (var t in lines) { int h = Tall(t, w - 66, Font) + 8; Txt(this, "•", 24, y, 16, 24, a: ContentAlignment.TopLeft); Txt(this, t, 42, y, w - 66, h, a: ContentAlignment.TopLeft); y += h; }
        Btn(this, L.T("Close", "Закрыть"), true, 24, y + 10, 130, 34, Close); Btn(this, L.T("Open on GitHub", "Открыть на GitHub"), false, 164, y + 10, 180, 34, () => About.Open(About.Site + "/releases/latest"));
        ClientSize = new Size(S(w), S(y + 62)); var a = Screen.PrimaryScreen.WorkingArea; Location = new Point(a.Right - Width - S(16), a.Bottom - Height - S(16));
    }
}

using System.Text.RegularExpressions;

namespace NitSnap;

/// Asks GitHub for the number of the newest version. Nothing is downloaded and nothing about the person or the screenshots is sent.
static class Updates
{
    public static readonly Version Current = typeof(App).Assembly.GetName().Version;
    /// null if it is not known yet.
    public static Version Newest { get; private set; }
    public static bool Newer => Newest != null && Newest > Current;
    /// After a start: the version that the person was told about is still there.
    public static void Recall(string told) { if (Newest == null && Version.TryParse(told + ".0", out var v)) Newest = v; }
    public const string Page = AboutWindow.Site + "/releases/latest";

    /// The page of the newest release sends the browser to the page of its version: that answer is enough.
    public static async Task Check()
    {
        using var web = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) }; web.DefaultRequestHeaders.UserAgent.ParseAdd("NitSnap");
        using var a = await web.SendAsync(new HttpRequestMessage(HttpMethod.Head, Page)); Newest = Parse(a.Headers.Location?.OriginalString) ?? throw new InvalidDataException("GitHub: " + (int)a.StatusCode);
    }
    internal static Version Parse(string page)
    {
        var m = Regex.Match(page ?? "", "^" + Regex.Escape(AboutWindow.Site) + @"/releases/tag/v([0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4})\z"); return m.Success ? new Version(m.Groups[1].Value + ".0") : null;
    }
}
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NitSnap;

/// A language for text recognition. Size and Sha (the id Git gives the file) belong to one fixed version, see Languages.Source.
class Language
{
    public string Id, Name, En, Ru, Sha; public int Size;
    public string Title => L.Id == "en" ? En : L.Id == "ru" ? Ru : Name;
    public bool BuiltIn => File.Exists(Path.Combine(Languages.BuiltInDir, Id + ".traineddata"));
    public bool Downloaded => File.Exists(Path.Combine(Languages.UserDir, Id + ".traineddata")) && !BuiltIn;
    public bool Ready => BuiltIn || Downloaded;
}

/// Tesseract's language files: three come with the program, the others are downloaded when the user asks for them.
static class Languages
{
    public const int Most = 3; // more languages at once are slower and make more mistakes
    const string Source = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/65727574dfcd264acbb0c3e07860e4e9e9b22185/";
    public static readonly string BuiltInDir = Path.Combine(AppContext.BaseDirectory, "tessdata");
    public static string UserDir = Path.Combine(Program.DataDir, "tessdata");

    static Language N(string id, string name, string en, string ru, int size, string sha) => new() { Id = id, Name = name, En = en, Ru = ru, Size = size, Sha = sha };
    public static readonly Language[] All =
    {
        N("rus", "Русский", "Russian", "Русский", 3861738, "b146cb2263acbc6383f8e92ea0ce759537687bb8"),
        N("eng", "English", "English", "Английский", 4113088, "bbef4675053b5b468cdb477053e28b1c698ba08e"),
        N("heb", "עברית", "Hebrew", "Иврит", 961404, "7356caf3cddc9c867fe6727e17726727b8284608"),
        N("ukr", "Українська", "Ukrainian", "Украинский", 3825102, "d02cf90b2911a3da66dac6ae380bcefb18dd7663"),
        N("spa", "Español", "Spanish", "Испанский", 2294433, "72e901f13ca52cfe34cf239a368b9ed3c0ddaf26"),
        N("por", "Português", "Portuguese", "Португальский", 1982756, "e9f373e95c66b4bf557c263721ef31f78e5bc301"),
        N("fra", "Français", "French", "Французский", 1130365, "d9e2b2160be0d1ca3b8f1bf2730fae476ef3b4a6"),
        N("deu", "Deutsch", "German", "Немецкий", 1525436, "97ed7b2b60f2771c07040660ef0f6daf596dc7bf"),
        N("ita", "Italiano", "Italian", "Итальянский", 2701314, "edbffbe0e51892b240630b5eeabededa7e7c9c4f"),
        N("pol", "Polski", "Polish", "Польский", 4765518, "2382f568f0ce0c4c0a7f4380a291255514e5e97f"),
        N("tur", "Türkçe", "Turkish", "Турецкий", 4550554, "1f0b331ef29f50ceb7c44da58e38c7ec42314d0a"),
        N("ara", "العربية", "Arabic", "Арабский", 1432056, "c8d129c67821c1592cac46836686b057ecc203dc"),
        N("chi_sim", "简体中文", "Chinese (simplified)", "Китайский (упрощённый)", 2469156, "388bac276d033d06e5ed5ba7a7ad14ae58f97dab"),
        N("jpn", "日本語", "Japanese", "Японский", 2471260, "c4178f89991bde90b7fdc647e3e1901868423bd0"),
        N("kor", "한국어", "Korean", "Корейский", 1677415, "60986d44497689f3abace0b148199476d93292e1"),
    };

    /// The chosen languages that can be used now.
    public static Language[] Chosen
    {
        get
        {
            var c = (Program.Settings.TextLanguages ?? Array.Empty<string>()).Select(id => All.FirstOrDefault(l => l.Id == id)).Where(l => l is { Ready: true }).Take(Most).ToArray();
            return c.Length > 0 ? c : All.Where(l => l.Id == "eng" && l.Ready).ToArray();
        }
    }
    public static void Choose(Language l, bool on)
    {
        var ids = Chosen.Select(x => x.Id).Where(id => id != l.Id).ToList(); if (on) ids.Add(l.Id);
        if (ids.Count == 0) return; // at least one language stays
        Program.Settings.TextLanguages = ids.Skip(Math.Max(0, ids.Count - Most)).ToArray(); Program.Settings.Save();
    }

    public static async Task Download(Language l, Action<int> percent, CancellationToken stop)
    {
        Directory.CreateDirectory(UserDir);
        string file = Path.Combine(UserDir, l.Id + ".traineddata"), part = file + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using (var web = new WebClient())
            using (stop.Register(web.CancelAsync))
            {
                web.DownloadProgressChanged += (_, e) => { if (e.BytesReceived > l.Size) web.CancelAsync(); percent((int)Math.Min(100, e.BytesReceived * 100 / l.Size)); }; // never more than expected
                await web.DownloadFileTaskAsync(Source + l.Id + ".traineddata", part);
            }
            if (!Matches(part, l)) throw new InvalidDataException(L.T("the downloaded file is damaged", "скачанный файл повреждён"));
            if (File.Exists(file)) File.Delete(file);
            File.Move(part, file);
        }
        finally { try { if (File.Exists(part)) File.Delete(part); } catch (IOException) { } }
    }
    public static void Remove(Language l)
    {
        File.Delete(Path.Combine(UserDir, l.Id + ".traineddata"));
        Program.Settings.TextLanguages = Program.Settings.TextLanguages.Where(x => x != l.Id).ToArray(); Program.Settings.Save();
    }
    public static bool Matches(string file, Language l)
    {
        if (new FileInfo(file).Length != l.Size) return false;
        using var sha = SHA1.Create(); var head = Encoding.ASCII.GetBytes($"blob {l.Size}\0"); var body = File.ReadAllBytes(file);
        sha.TransformBlock(head, 0, head.Length, null, 0); sha.TransformFinalBlock(body, 0, body.Length);
        return string.Concat(sha.Hash.Select(b => b.ToString("x2"))) == l.Sha;
    }

    /// Tesseract reads all its languages from one folder. If a downloaded one is chosen, the built-in ones are copied next to it.
    public static string DirFor(Language[] use)
    {
        if (use.All(l => l.BuiltIn)) return BuiltInDir;
        foreach (var l in use.Where(l => l.BuiltIn))
        {
            string to = Path.Combine(UserDir, l.Id + ".traineddata");
            if (!File.Exists(to) || new FileInfo(to).Length != l.Size) File.Copy(Path.Combine(BuiltInDir, l.Id + ".traineddata"), to, true);
        }
        return UserDir;
    }
}

/// Text recognition with Tesseract. It runs on this computer and does not use the internet.
static class Ocr
{
    static readonly string Exe = Path.Combine(AppContext.BaseDirectory, "tesseract.exe");

    public static Task<string> Read(Bitmap src) => Read(src, Languages.Chosen);
    public static async Task<string> Read(Bitmap src, Language[] use)
    {
        if (use.Length == 0) throw new InvalidOperationException("no languages: " + Languages.BuiltInDir);
        // Small screen text is recognized much better when enlarged.
        int k = Math.Max(src.Width, src.Height) * 2 <= 5000 ? 2 : 1, m = 20;
        using var ms = new MemoryStream();
        using (var big = new Bitmap(src.Width * k + 2 * m, src.Height * k + 2 * m, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(big))
            {
                g.Clear(src.GetPixel(0, 0)); g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(m, m, src.Width * k, src.Height * k), new Rectangle(Point.Empty, src.Size), GraphicsUnit.Pixel);
            }
            big.Save(ms, ImageFormat.Png);
        }
        using var p = Process.Start(new ProcessStartInfo(Exe, $"stdin stdout --tessdata-dir \"{Languages.DirFor(use)}\" --psm 6 --dpi 192 -l {string.Join("+", use.Select(l => l.Id))}")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        });
        var text = p.StandardOutput.ReadToEndAsync(); var err = p.StandardError.ReadToEndAsync();
        var send = Task.Run(() => { var i = p.StandardInput.BaseStream; ms.WriteTo(i); i.Close(); });
        var all = Task.WhenAll(send, text, err);
        if (await Task.WhenAny(all, Task.Delay(30000)) != all)
        {
            try { p.Kill(); } catch (InvalidOperationException) { }
            throw new TimeoutException(L.T("text recognition did not answer in 30 seconds", "распознавание не ответило за 30 секунд"));
        }
        await all;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException(err.Result);
        return Clean(text.Result);
    }

    static string Clean(string s)
    {
        const string cjk = @"[\u3040-\u30ff\u3400-\u9fff\u3000-\u303f\uff00-\uffef]"; // Chinese and Japanese are written without spaces
        s = Regex.Replace(s, $"(?<={cjk}) +(?={cjk})", "");
        s = Regex.Replace(s, "[\u200e\u200f\u202a-\u202e]", ""); // direction marks that Tesseract adds to Hebrew and Arabic
        return s.Replace("\f", "").Replace("\r", "").Trim().Replace("\n", "\r\n");
    }
}

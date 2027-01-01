using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace NitSnap;

/// The interface language, shared by the Windows program, its installer and the version for macOS and Linux.
/// English and Russian are written in the code. The others are in lang\*.txt: every line has a number and a text,
/// and en.txt tells which English text has that number.
static class L
{
    public static readonly (string Id, string Name)[] All =
    {
        ("en", "English"), ("ru", "Русский"), ("id", "Bahasa Indonesia"), ("ms", "Bahasa Melayu"), ("cs", "Čeština"), ("da", "Dansk"), ("de", "Deutsch"), ("es", "Español"), ("fr", "Français"), ("it", "Italiano"),
        ("hu", "Magyar"), ("nl", "Nederlands"), ("nb", "Norsk bokmål"), ("pl", "Polski"), ("pt", "Português"), ("ro", "Română"), ("fi", "Suomi"), ("sv", "Svenska"), ("vi", "Tiếng Việt"), ("tr", "Türkçe"),
        ("el", "Ελληνικά"), ("uk", "Українська"), ("he", "עברית"), ("ar", "العربية"), ("fa", "فارسی"), ("hi", "हिन्दी"), ("bn", "বাংলা"), ("th", "ไทย"), ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"), ("ja", "日本語"), ("ko", "한국어"),
    };

    public static string Id { get; private set; } = "en";
    public static bool RightToLeft => Id is "ar" or "fa" or "he";
    static Dictionary<string, string> words = new();
    /// Texts that were asked for and have no translation, for the test.
    public static readonly HashSet<string> Missing = new();
    /// All translations of the current language, for the test.
    public static IEnumerable<string> Texts => words.Values;

    /// "auto" is the language of the system, or English if there is no translation.
    public static void Use(string setting)
    {
        var id = All.Any(l => l.Id == setting) ? setting : System_();
        if (id == Id) return;
        try { words = id is "en" or "ru" ? new() : Read(id); Id = id; } catch (Exception) { words = new(); Id = "en"; }
    }
    public static string T(string en, string ru)
    {
        if (Id == "en") return en; if (Id == "ru") return ru;
        string key = en.Trim(); if (!words.TryGetValue(key, out var t)) { lock (Missing) Missing.Add(key); return en; }
        int at = en.IndexOf(key, StringComparison.Ordinal); return en.Substring(0, at) + t + en.Substring(at + key.Length); // spaces and empty lines around a text stay
    }
    /// The same with values for {0}, {1}.
    public static string T(string en, string ru, params object[] values) => string.Format(CultureInfo.InvariantCulture, T(en, ru), values);

    /// Numbers like 800 × 600 keep their order in a text that is written from right to left.
    public static string Ltr(string s) => RightToLeft ? "\u202A" + s + "\u202C" : s;

    /// A font of Windows with the letters of this language.
    public static string Font => Id switch { "ja" => "Yu Gothic UI", "ko" => "Malgun Gothic", "zh-Hans" => "Microsoft YaHei UI", "zh-Hant" => "Microsoft JhengHei UI", "hi" or "bn" => "Nirmala UI", "th" => "Leelawadee UI", _ => "Segoe UI" };

    static Dictionary<string, string> Read(string id)
    {
        using var zip = new ZipArchive(typeof(L).Assembly.GetManifestResourceStream("lang.zip"));
        Dictionary<string, string> Lines(string name)
        {
            using var r = new StreamReader(zip.GetEntry(name + ".txt").Open()); var all = new Dictionary<string, string>();
            while (r.ReadLine() is { } s) { int i = s.IndexOf(' '); if (i > 0) all[s.Substring(0, i)] = s.Substring(i + 1).Replace("\\n", "\n"); }
            return all;
        }
        var mine = Lines(id); var to = new Dictionary<string, string>();
        foreach (var p in Lines("en")) if (mine.TryGetValue(p.Key, out var t)) to[p.Value] = t;
        return to;
    }

    /// The translation for a language name of the system, such as de-AT, zh_TW.UTF-8 or nn:en.
    public static string Find(string tag)
    {
        var p = (tag ?? "").Trim().ToLowerInvariant().Split(':')[0].Split('-', '_', '.', '@');
        string id = p[0] switch { "zh" => p.Any(x => x is "hant" or "tw" or "hk" or "mo") ? "zh-Hant" : "zh-Hans", "no" or "nn" => "nb", "be" => "ru", "iw" => "he", "in" => "id", var x => x };
        return All.Any(l => l.Id == id) ? id : "en";
    }
    public static string System_()
    {
        try
        {
#if NET
            if (OperatingSystem.IsMacOS()) return Find(System.Text.RegularExpressions.Regex.Match(Sh.Run("/usr/bin/defaults", 3000, "read", "-g", "AppleLanguages").Out, "[A-Za-z][A-Za-z0-9_-]+").Value);
            if (!OperatingSystem.IsWindows()) return Find(new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(v => !string.IsNullOrEmpty(v)));
#endif
            return Find(CultureInfo.CurrentUICulture.Name);
        }
        catch { return "en"; }
    }
}

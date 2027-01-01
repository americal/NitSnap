using System;

namespace NitSnap;

/// The emoji that can be put on a screenshot, shared by all versions. Only such that Windows 10 has too.
static class Emoji
{
    public const int Row = 15;
    public static readonly string[] All =
    {
        "👍", "👎", "👌", "👏", "🙏", "💪", "👀", "👉", "👈", "👆", "👇", "❤️", "🔥", "⭐", "💡",
        "✅", "❌", "❗", "❓", "⚠️", "🎉", "🚀", "😀", "😂", "😍", "😎", "🤔", "😢", "😡", "😱",
    };
    public static string Known(string s) => Array.IndexOf(All, s) < 0 ? All[0] : s;

    /// The text without its last letter. An emoji can be several characters long and goes away as a whole.
    public static string Cut(string s)
    {
        int n = s.Length;
        while (n > 0)
        {
            // Signs after the emoji: its look, the color of the skin.
            while (n > 1 && (s[n - 1] is '\uFE0F' or '\u20E3' || n > 2 && s[n - 2] == '\uD83C' && s[n - 1] is >= '\uDFFB' and <= '\uDFFF')) n -= s[n - 1] is '\uFE0F' or '\u20E3' ? 1 : 2;
            n -= Flag(s, n) && Flag(s, n - 2) ? 4 : Pair(s, n) ? 2 : 1;
            if (n > 0 && s[n - 1] == '\u200D') n--; else break; // several emoji glued into one
        }
        return s.Substring(0, n);
    }
    static bool Pair(string s, int n) => n > 1 && char.IsSurrogatePair(s[n - 2], s[n - 1]);
    static bool Flag(string s, int n) => Pair(s, n) && s[n - 2] == '\uD83C' && s[n - 1] is >= '\uDDE6' and <= '\uDDFF';
}

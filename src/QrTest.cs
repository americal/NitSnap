using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace NitSnap;

/// Makes QR codes and bad pictures of them for the tests of Qr.cs. The codes were compared with those of another library, module by module.
static class QrMaker
{
    public static int Room(int version, int level) { int n = version * 4 + 17, free = Free(n).Count / 8; return free - Qr.Blocks[level][version - 1] * Qr.Spare[level][version - 1]; }
    public static byte[] Sample(int version, int level) => Enumerable.Range(0, Room(version, level) - (version < 10 ? 2 : 3)).Select(i => (byte)(33 + i * 7 % 90)).ToArray();

    static bool[,] Frame(int n, bool[,] m)
    {
        int version = (n - 17) / 4; var used = new bool[n, n]; void Set(int x, int y, bool on) { if (x < 0 || y < 0 || x >= n || y >= n) return; m[x, y] = on; used[x, y] = true; }
        for (int i = 0; i < n; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (n - 4, 3), (3, n - 4) }) for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) { int d = Math.Max(Math.Abs(x), Math.Abs(y)); Set(cx + x, cy + y, d is not (2 or 4)); }
        if (version > 1)
        {
            int count = version / 7 + 2, step = (version * 8 + count * 3 + 5) / (count * 4 - 4) * 2; var at = Enumerable.Range(0, count).Select(i => i == count - 1 ? 6 : n - 7 - i * step).ToArray();
            foreach (int cx in at) foreach (int cy in at) if (!(cx == 6 && cy == 6 || cx == 6 && cy == n - 7 || cx == n - 7 && cy == 6)) for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) Set(cx + x, cy + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
        }
        if (version > 6) { int r = version; for (int i = 0; i < 12; i++) r = r << 1 ^ (r >> 11) * 0x1F25; int v = version << 12 | r; for (int i = 0; i < 18; i++) { bool on = (v >> i & 1) != 0; Set(n - 11 + i % 3, i / 3, on); Set(i / 3, n - 11 + i % 3, on); } }
        for (int i = 0; i < 9; i++) { used[i, 8] = used[8, i] = true; if (i < 8) used[n - 1 - i, 8] = used[8, n - 1 - i] = true; }
        return used;
    }
    static List<(int X, int Y)> Free(int n)
    {
        var used = Frame(n, new bool[n, n]); var l = new List<(int, int)>();
        for (int right = n - 1; right >= 1; right -= 2) { if (right == 6) right = 5; for (int v = 0; v < n; v++) for (int j = 0; j < 2; j++) { int x = right - j, y = ((right + 1) & 2) == 0 ? n - 1 - v : v; if (!used[x, y]) l.Add((x, y)); } }
        return l;
    }
    public static bool[,] Make(byte[] data, int version, int level, int mask) { var b = new List<bool>(); Put(b, 4, 4); Put(b, data.Length, version < 10 ? 8 : 16); foreach (byte x in data) Put(b, x, 8); return Make(b, version, level, mask); }
    public static void Put(List<bool> to, int v, int bits) { for (int i = bits - 1; i >= 0; i--) to.Add((v >> i & 1) != 0); }
    public static bool[,] Make(List<bool> bits, int version, int level, int mask)
    {
        int n = version * 4 + 17, room = Room(version, level); bits = new(bits); for (int i = 0; i < 4 && bits.Count < room * 8; i++) bits.Add(false); while (bits.Count % 8 != 0) bits.Add(false); if (bits.Count > room * 8) throw new ArgumentException("too much");
        var bytes = new List<int>(); for (int i = 0; i < bits.Count; i += 8) bytes.Add(Enumerable.Range(0, 8).Aggregate(0, (a, k) => a << 1 | (bits[i + k] ? 1 : 0))); for (int i = 0; bytes.Count < room; i++) bytes.Add(i % 2 == 0 ? 0xEC : 0x11);
        int blocks = Qr.Blocks[level][version - 1], spare = Qr.Spare[level][version - 1], few = blocks - room % blocks, at = 0; var g = new int[spare]; g[spare - 1] = 1; // the divisor, the highest power first
        for (int i = 0, root = 1; i < spare; i++, root = Qr.Mul(root, 2)) for (int j = 0; j < spare; j++) { g[j] = Qr.Mul(g[j], root); if (j + 1 < spare) g[j] ^= g[j + 1]; }
        var parts = new List<(int[] Data, int[] Check)>();
        for (int i = 0; i < blocks; i++)
        {
            var d = bytes.Skip(at).Take(room / blocks + (i < few ? 0 : 1)).ToArray(); at += d.Length; var rest = new int[spare];
            foreach (int b in d) { int f = b ^ rest[0]; for (int j = 0; j < spare; j++) rest[j] = (j + 1 < spare ? rest[j + 1] : 0) ^ Qr.Mul(g[j], f); }
            parts.Add((d, rest));
        }
        var all = new List<int>(); for (int i = 0; i <= room / blocks; i++) foreach (var p in parts) if (i < p.Data.Length) all.Add(p.Data[i]); for (int i = 0; i < spare; i++) foreach (var p in parts) all.Add(p.Check[i]);
        var m = new bool[n, n]; Frame(n, m); int k = 0;
        foreach (var (x, y) in Free(n))
        {
            bool on = k < all.Count * 8 && (all[k / 8] >> (7 - k % 8) & 1) != 0; k++;
            m[x, y] = on ^ mask switch { 0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0 };
        }
        int w = new[] { 1, 0, 3, 2 }[level] << 3 | mask, r = w; for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; w = (w << 10 | r) ^ 0x5412; bool B(int i) => (w >> i & 1) != 0;
        for (int i = 0; i < 6; i++) m[8, i] = B(i); m[8, 7] = B(6); m[8, 8] = B(7); m[7, 8] = B(8); for (int i = 9; i < 15; i++) m[14 - i, 8] = B(i);
        for (int i = 0; i < 8; i++) m[n - 1 - i, 8] = B(i); for (int i = 8; i < 15; i++) m[8, n - 15 + i] = B(i); m[8, n - 8] = true; return m;
    }

    /// A picture of a code: "size" pixels for a module, turned by "angle" degrees, slanted, with noise, in the middle of a page.
    public static byte[] Picture(bool[,] m, int w, int h, double size, double angle, double slant = 0, int noise = 0, int dark = 20, int light = 245, bool mirror = false, double cx = .5, double cy = .5, byte[] on = null)
    {
        int n = m.GetLength(0); var to = on ?? Enumerable.Repeat((byte)light, w * h).ToArray(); double c = Math.Cos(angle * Math.PI / 180), s = Math.Sin(angle * Math.PI / 180); var rnd = new Random(5);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int sum = 0; bool any = false;
            for (int q = 0; q < 16; q++) // smooth edges, as on a scaled web page
            {
                double dx = x + (q % 4 + .5) / 4 - w * cx, dy = y + (q / 4 + .5) / 4 - h * cy, z = 1 + slant * dx / (n * size) + slant * .6 * dy / (n * size), u = (dx * c + dy * s) / size / z + n / 2.0, v = (-dx * s + dy * c) / size / z + n / 2.0; if (mirror) u = n - u;
                int i = (int)Math.Floor(u), j = (int)Math.Floor(v); any |= i >= -4 && j >= -4 && i < n + 4 && j < n + 4; if (i >= 0 && j >= 0 && i < n && j < n && m[i, j]) sum += dark; else sum += light;
            }
            if (any) to[y * w + x] = (byte)Math.Max(0, Math.Min(255, sum / 16 + (noise > 0 ? rnd.Next(-noise, noise + 1) : 0)));
        }
        return to;
    }

    public static IEnumerable<string> Test()
    {
        int wrong = 0, all = 0; var bad = new List<string>(); long longest = 0; string slowest = "";
        void Try(string what, byte[] gray, int w, int h, params string[] want)
        {
            all++; var sw = Stopwatch.StartNew(); string[] got; try { got = Qr.Read(gray, w, h); } catch (Exception ex) { got = new[] { ex.ToString() }; }
            if (sw.ElapsedMilliseconds > longest) { longest = sw.ElapsedMilliseconds; slowest = what; }
            if (!got.OrderBy(x => x).SequenceEqual(want.OrderBy(x => x))) { wrong++; if (bad.Count < 25) bad.Add($"     {what}: {got.Length} found, {(got.Length > 0 ? got[0].Substring(0, Math.Min(90, got[0].Length)) : "")}"); }
        }
        for (int v = 1; v <= 40; v++) for (int l = 0; l < 4; l++) // every version and level, full of data
        {
            var d = Sample(v, l); int n = v * 4 + 17, side = (n + 10) * 3; Try($"version {v}, level {l}", Picture(Make(d, v, l, (v + l) % 8), side, side, 3, 0), side, side, Encoding.ASCII.GetString(d));
        }
        string link = "https://github.com/americal/NitSnap"; var site = Encoding.UTF8.GetBytes(link); var code = Make(site, 3, 1, 2);
        foreach (double size in new[] { 1.0, 1.5, 1.8, 2, 2.4, 3, 3.7, 5, 8.5, 14, 25 }) Try($"{size} pixels a module", Picture(code, 1001, 901, size, 0), 1001, 901, link);
        for (int angle = 7; angle < 360; angle += 19) Try($"turned by {angle}", Picture(code, 500, 500, 6, angle), 500, 500, link);
        foreach (double slant in new[] { .1, .2, .3, .4 }) foreach (int angle in new[] { 0, 10, 100, 200, 290 }) Try($"slanted {slant}, turned by {angle}", Picture(code, 700, 700, 9, angle, slant), 700, 700, link);
        foreach (int noise in new[] { 20, 50, 80 }) Try($"noise {noise}", Picture(code, 700, 700, 9, 5, .1, noise, 60, 190), 700, 700, link);
        Try("light on dark", Picture(code, 500, 400, 5, 0, 0, 0, 240, 25), 500, 400, link); Try("little contrast", Picture(code, 500, 400, 5, 3, 0, 0, 120, 140), 500, 400, link); Try("mirrored", Picture(code, 500, 400, 5, 3, 0, 0, 20, 245, true), 500, 400, link);
        Try("no light frame around it", Crop(Picture(code, 300, 300, 10, 0), 300, 5, 290), 290, 290, link);
        var two = Picture(code, 1600, 900, 6, 0, 0, 0, 20, 245, false, .25); Picture(Make(Encoding.ASCII.GetBytes("second"), 1, 3, 5), 1600, 900, 6, 15, 0, 0, 20, 245, false, .75, .5, two); Try("two codes", two, 1600, 900, link, "second");
        var hurt = Picture(Make(site, 5, 3, 1), 600, 600, 8, 0); for (int y = 260; y < 340; y++) for (int x = 250; x < 350; x++) hurt[y * 600 + x] = (byte)((x / 8 + y / 8) % 2 == 0 ? 90 : 230); Try("a logo in the middle", hurt, 600, 600, link);
        var shade = Picture(code, 600, 600, 9, 0); for (int y = 0; y < 600; y++) for (int x = 0; x < 600; x++) shade[y * 600 + x] = (byte)(shade[y * 600 + x] * (x + 60) / 720); Try("a shadow over it", shade, 600, 600, link);
        foreach (var t in new[] { "Привет, мир!", "שלום", "日本語のテキスト", "WIFI:S:Home;T:WPA;P:p@ss;;", "" }) Try($"the text \"{t}\"", Picture(Make(Encoding.UTF8.GetBytes(t), 4, 1, 0), 400, 400, 6, 0), 400, 400, t == "" ? new string[0] : new[] { t });
        var b = new List<bool>(); Put(b, 1, 4); Put(b, 8, 10); Put(b, 12, 10); Put(b, 345, 10); Put(b, 67, 7); Put(b, 2, 4); Put(b, 5, 9); Put(b, 10 * 45 + 12, 11); Put(b, 36 * 45 + 1, 11); Put(b, 44, 6); Put(b, 7, 4); Put(b, 22, 8); Put(b, 4, 4); Put(b, 2, 8); Put(b, 0xC4, 8); Put(b, 0xE0, 8); Put(b, 8, 4); Put(b, 2, 8); Put(b, 0xD9F, 13); Put(b, 0x1AAA, 13);
        Try("numbers, capital letters, Cyrillic, Japanese", Picture(Make(b, 2, 1, 3), 400, 400, 6, 0), 400, 400, "01234567AC 1:Да点茗");
        // Nothing there, or only rubbish: no result, no error, and it does not take forever.
        var rnd = new Random(3); byte[] page = new byte[1920 * 1080]; Try("an empty page", page, 1920, 1080); rnd.NextBytes(page); Try("random pixels", page, 1920, 1080);
        for (int y = 0; y < 1080; y++) for (int x = 0; x < 1920; x++) page[y * 1920 + x] = (byte)((x / 7 * 7919 + y / 7 * 104729) % 13 < 6 ? 0 : 255); Try("a pattern", page, 1920, 1080);
        for (int y = 0; y < 1080; y++) for (int x = 0; x < 1920; x++) { int p = Math.Max(Math.Abs(x % 44 - 22), Math.Abs(y % 44 - 22)) / 4; page[y * 1920 + x] = (byte)(p is 2 or > 3 ? 255 : 0); } Try("a page full of corners", page, 1920, 1080);
        for (int i = 0; i < 300; i++) { var broken = (bool[,])code.Clone(); int n = 29; for (int k = 0; k < i; k++) { int x = rnd.Next(n), y = rnd.Next(n); if (x > 8 && y > 8) broken[x, y] = rnd.Next(2) == 0; } all++; try { foreach (var t in Qr.Read(Picture(broken, 200, 200, 5, 0), 200, 200)) if (t != link) { wrong++; bad.Add("     a wrong text from a broken code"); } } catch (Exception ex) { wrong++; bad.Add("     " + ex); } }
        var big = Picture(Make(Sample(40, 0), 40, 0, 4), 3840, 2160, 8, 0); Try("the largest code on a 4K monitor", big, 3840, 2160, Encoding.ASCII.GetString(Sample(40, 0)));
        Try("a code in a corner of a 4K monitor", Picture(code, 3840, 2160, 4, 0, 0, 0, 20, 245, false, .1, .9), 3840, 2160, link);
        foreach (var line in bad) yield return line; yield return $"{(wrong == 0 ? "ok  " : "FAIL")} {all} pictures of QR codes, {wrong} wrong, the longest {longest} ms: {slowest}";
    }
    static byte[] Crop(byte[] a, int w, int from, int size) => Enumerable.Range(0, size * size).Select(i => a[(from + i / size) * w + from + i % size]).ToArray();
}

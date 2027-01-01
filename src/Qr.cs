using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace NitSnap;

/// Finds QR codes in a picture and reads them: every size from 1 to 40, turned, mirrored, slanted, light on dark, partly covered.
/// Works offline. What is in a code comes from strangers, so there is no unsafe code here and a broken code only means "nothing found".
static class Qr
{
    /// "gray" holds the brightness of every pixel, row by row.
    public static string[] Read(byte[] gray, int w, int h)
    {
        var found = new List<string>(); if (w < 21 || h < 21) return found.ToArray(); var time = Stopwatch.StartNew();
        // Tiny codes are enlarged, large photos are also tried smaller: noise disappears.
        if (!Look(gray, w, h, found, time) && !((long)w * h <= 1 << 20 && Look(Resize(gray, w, h, w * 3, h * 3), w * 3, h * 3, found, time)) && Math.Min(w, h) >= 400) Look(Resize(gray, w, h, w / 2, h / 2), w / 2, h / 2, found, time);
        return found.ToArray();
    }

    /// The address of a web page if the whole text is one. Other kinds of links could start something on this computer.
    public static string Link(string text) => text.Length < 2000 && !text.Any(char.IsWhiteSpace) && Uri.TryCreate(text, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u.AbsoluteUri : null;

    const int Most = 3000; // milliseconds: some patterns look like thousands of codes, nobody should wait for them
    static bool Look(byte[] gray, int w, int h, List<string> found, Stopwatch time)
    {
        foreach (bool local in new[] { false, true }) // one limit between dark and light for the whole picture, then one for every place
        {
            var dark = local ? Local(gray, w, h) : Whole(gray);
            for (int turn = 0; turn < 2; turn++) { if (time.ElapsedMilliseconds > Most) return false; new Finder(dark, w, h, time).Read(found); if (found.Count > 0) return true; for (int i = 0; i < dark.Length; i++) dark[i] = !dark[i]; }
        }
        return false;
    }

    static byte[] Resize(byte[] a, int w, int h, int nw, int nh)
    {
        var b = new byte[nw * nh]; float kx = w / (float)nw, ky = h / (float)nh; bool less = nw < w;
        for (int y = 0; y < nh; y++)
        {
            float v = Math.Max(0, (y + .5f) * ky - .5f); int y0 = Math.Min((int)v, h - 1), y1 = Math.Min(y0 + 1, h - 1); float fy = v - y0;
            for (int x = 0; x < nw; x++)
            {
                float u = Math.Max(0, (x + .5f) * kx - .5f); int x0 = Math.Min((int)u, w - 1), x1 = Math.Min(x0 + 1, w - 1); float fx = u - x0;
                b[y * nw + x] = (byte)((a[y0 * w + x0] * (1 - fx) + a[y0 * w + x1] * fx) * (1 - fy) + (a[y1 * w + x0] * (1 - fx) + a[y1 * w + x1] * fx) * fy + .5f);
            }
        }
        return b;
    }

    /// Otsu: the limit that divides the brightness into two groups best.
    static bool[] Whole(byte[] gray)
    {
        var n = new int[256]; foreach (var v in gray) n[v]++;
        double all = 0, sum = 0, best = -1; for (int i = 0; i < 256; i++) all += (double)i * n[i];
        long below = 0; int from = 0, to = 0;
        for (int i = 0; i < 255; i++)
        {
            below += n[i]; sum += (double)i * n[i]; if (below == 0 || below == gray.Length) continue;
            double d = sum / below - (all - sum) / (gray.Length - below), s = d * d * below * (gray.Length - below);
            if (s > best) { best = s; from = to = i; } else if (s == best) to = i; // nothing in between: the middle
        }
        int limit = (from + to) / 2; return Array.ConvertAll(gray, v => v <= limit);
    }
    /// Darker than the neighborhood.
    static bool[] Local(byte[] gray, int w, int h)
    {
        var sum = new uint[(w + 1) * (h + 1)]; // it may overflow, the differences stay right
        for (int y = 0; y < h; y++) { uint row = 0; for (int x = 0; x < w; x++) { row += gray[y * w + x]; sum[(y + 1) * (w + 1) + x + 1] = unchecked(sum[y * (w + 1) + x + 1] + row); } }
        int r = Math.Max(12, Math.Max(w, h) / 12); var dark = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int t = Math.Max(0, y - r), b = Math.Min(h, y + r + 1);
            for (int x = 0; x < w; x++)
            {
                int l = Math.Max(0, x - r), e = Math.Min(w, x + r + 1);
                uint s = unchecked(sum[b * (w + 1) + e] - sum[t * (w + 1) + e] - sum[b * (w + 1) + l] + sum[t * (w + 1) + l]);
                dark[y * w + x] = (long)gray[y * w + x] * (b - t) * (e - l) * 100 < (long)s * 94;
            }
        }
        return dark;
    }

    /// One of the three large squares in the corners of a code.
    class Corner { public double X, Y, Size; public int Count; public bool Used; }

    class Finder
    {
        readonly bool[] dark; readonly int w, h; readonly List<Corner> corners = new();
        readonly Stopwatch time; readonly long end;
        public Finder(bool[] dark, int w, int h, Stopwatch time) { this.dark = dark; this.w = w; this.h = h; this.time = time; end = time.ElapsedMilliseconds + Most / 5; } // the other ways to look get their turn too
        bool Dark(double x, double y) { int i = (int)Math.Floor(x), j = (int)Math.Floor(y); return i >= 0 && j >= 0 && i < w && j < h && dark[j * w + i]; }

        /// A line through the middle of such a square is dark, light, dark, light, dark with the widths 1, 1, 3, 1, 1.
        static bool Fits(int a, int b, int c, int d, int e)
        {
            float m = (a + b + c + d + e) / 7f, t = m * .5f + .4f;
            return a > 0 && b > 0 && d > 0 && e > 0 && Math.Abs(a - m) < t && Math.Abs(b - m) < t && Math.Abs(d - m) < t && Math.Abs(e - m) < t && Math.Abs(c - 3 * m) < 3 * t;
        }
        /// The same through a point, up and down or to the sides: the middle and the whole width.
        (double Middle, int Size)? Across(int x, int y, bool down, int most)
        {
            int at = down ? y : x, end = down ? h : w, step = down ? w : 1, i0 = y * w + x - at * step; var n = new int[6];
            for (int side = 0; side < 2; side++)
            {
                int p = side == 0 ? at : at + 1, go = side == 0 ? -1 : 1; bool want = true;
                for (int part = 0; part < 3; part++, want = !want) for (; p >= 0 && p < end && dark[i0 + p * step] == want; p += go) if (++n[side * 3 + part] > most) return null;
            }
            if (!Fits(n[2], n[1], n[0] + n[3], n[4], n[5])) return null;
            return (at + (n[3] - n[0]) / 2.0 + 1, n.Sum());
        }

        void Search()
        {
            for (int y = 0; y < h && time.ElapsedMilliseconds < end; y++)
            {
                int a = 0, b = 0, c = 0, d = 0, start = 0; bool now = dark[y * w];
                for (int x = 1; x <= w; x++)
                {
                    if (x < w && dark[y * w + x] == now) continue;
                    int e = x - start;
                    if (now && a > 0 && Fits(a, b, c, d, e)) Note(x - e - d - c / 2 - 1, y, a + b + c + d + e);
                    (a, b, c, d) = (b, c, d, e); start = x; now = !now;
                }
            }
        }
        void Note(int x, int y, int size)
        {
            if (x < 0 || Across(x, y, true, size * 2) is not { } v || v.Size > size * 1.6 || size > v.Size * 1.6) return;
            if (Across(x, Math.Min(h - 1, (int)v.Middle), false, size * 2) is not { } u) return;
            double s = (v.Size + u.Size) / 2.0;
            foreach (var k in corners) if (Math.Abs(k.X - u.Middle) < s / 5 && Math.Abs(k.Y - v.Middle) < s / 5)
            {
                k.X = (k.X * k.Count + u.Middle) / (k.Count + 1); k.Y = (k.Y * k.Count + v.Middle) / (k.Count + 1); k.Size = (k.Size * k.Count + s) / (k.Count + 1); k.Count++; return;
            }
            if (corners.Count < 2000) corners.Add(new Corner { X = u.Middle, Y = v.Middle, Size = s, Count = 1 });
        }

        public void Read(List<string> found)
        {
            Search(); var c = corners.OrderByDescending(k => k.Count / k.Size).ThenByDescending(k => k.Size).Take(40).ToArray(); // crossed by every line through the middle part
            var sets = new List<(double Bad, Corner A, Corner B, Corner C)>();
            for (int i = 0; i < c.Length; i++) for (int j = 0; j < c.Length; j++) for (int k = j + 1; k < c.Length; k++)
            {
                if (i == j || i == k) continue; var (a, p, q) = (c[i], c[j], c[k]); double least = Math.Min(a.Size, Math.Min(p.Size, q.Size)), most = Math.Max(a.Size, Math.Max(p.Size, q.Size)); if (most > least * 2.1) continue;
                double px = p.X - a.X, py = p.Y - a.Y, qx = q.X - a.X, qy = q.Y - a.Y, lp = Math.Sqrt(px * px + py * py), lq = Math.Sqrt(qx * qx + qy * qy);
                if (Math.Min(lp, lq) < least * 1.3 || lp > lq * 1.6 || lq > lp * 1.6) continue;
                double slant = Math.Abs(px * qx + py * qy) / (lp * lq); if (slant > .45) continue;
                double bad = slant + Math.Abs(Math.Log(lp / lq)) + Math.Log(most / least) * .5 + lp / least * .002; // the nearest ones belong together
                sets.Add(px * qy - py * qx > 0 ? (bad, a, p, q) : (bad, a, q, p));
            }
            int tries = 0;
            foreach (var (_, a, b, d) in sets.OrderBy(s => s.Bad))
            {
                if (a.Used || b.Used || d.Used) continue; if (++tries > 100 || time.ElapsedMilliseconds > Most) break;
                if (Code(a, b, d) is { } text) { a.Used = b.Used = d.Used = true; if (text != "" && !found.Contains(text)) found.Add(text); }
            }
        }

        /// The width of one module at a corner, measured towards another one.
        double Module(Corner a, Corner to)
        {
            double dx = to.X - a.X, dy = to.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy), d = 0; dx /= l; dy /= l; bool want = true;
            for (int edge = 0; d < a.Size * 1.5; d += .25) if (Dark(a.X + dx * d, a.Y + dy * d) != want) { want = !want; if (++edge == 3) return d / 3.5; }
            return a.Size / 7;
        }

        /// A is the corner between the other two, B is to the right of it, C is below.
        string Code(Corner a, Corner b, Corner c)
        {
            double Long(Corner p, Corner q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));
            double wide = (Long(a, b) / Math.Sqrt(Module(a, b) * Module(b, a)) + Long(a, c) / Math.Sqrt(Module(a, c) * Module(c, a))) / 2 + 7; int guess = (int)Math.Round((wide - 17) / 4);
            foreach (int more in new[] { 0, 1, -1, 2, -2 })
            {
                int version = guess + more, n = version * 4 + 17; if (version is < 1 or > 40 || Math.Abs(more) > 1 && version < 10) continue;
                double k = n - 7, ux = (b.X - a.X) / k, uy = (b.Y - a.Y) / k, vx = (c.X - a.X) / k, vy = (c.Y - a.Y) / k; // one module to the right, one down
                if (version > 1 && Mark(a.X + (k - 3) * (ux + vx), a.Y + (k - 3) * (uy + vy), ux, uy, vx, vy) is { } m && Modules(n, a, b, c, n - 6.5, m.X, m.Y) is { } t) return t;
                if (Modules(n, a, b, c, n - 3.5, b.X + c.X - a.X, b.Y + c.Y - a.Y) is { } s) return s;
                // Seen from the side: modules further away are smaller, which tells where the fourth corner must be.
                double Far(Corner p, Corner q, Corner r) => 1 / Math.Sqrt((Module(p, q) + Module(p, r)) / 2); double fa = Far(a, b, c), fb = Far(b, a, a), fc = Far(c, a, a), fd = fb + fc - fa; if (version < 2 || fd <= 0) continue;
                var t4 = Plane(n, a, b, c, n - 3.5, (b.X * fb + c.X * fc - a.X * fa) / fd, (b.Y * fb + c.Y * fc - a.Y * fa) / fd); if (t4 == null) continue;
                var (ox, oy) = Map(t4, n - 6.5, n - 6.5); var (rx, ry) = Map(t4, n - 5.5, n - 6.5); var (lx, ly) = Map(t4, n - 6.5, n - 5.5);
                if (Mark(ox, oy, rx - ox, ry - oy, lx - ox, ly - oy) is { } o && Modules(n, a, b, c, n - 6.5, o.X, o.Y) is { } side) return side;
            }
            return null;
        }
        /// Looks for the small square near the fourth corner. It tells how slanted the code is.
        (double X, double Y)? Mark(double x, double y, double ux, double uy, double vx, double vy)
        {
            int best = 0; double far = 0, sx = 0, sy = 0; int count = 0;
            for (double j = -7; j <= 7; j += .5) for (double i = -7; i <= 7; i += .5)
            {
                double cx = x + i * ux + j * vx, cy = y + i * uy + j * vy; int score = 0;
                for (int q = -2; q <= 2; q++) for (int p = -2; p <= 2; p++) if (Dark(cx + p * ux + q * vx, cy + p * uy + q * vy) == (Math.Max(Math.Abs(p), Math.Abs(q)) != 1)) score++;
                double d = i * i + j * j; if (score < 22 || score < best) continue;
                if (score > best || count > 0 && d < far && Math.Abs(cx - sx / count) + Math.Abs(cy - sy / count) > 1.5 * (Math.Abs(ux) + Math.Abs(uy))) { best = score; far = d; sx = cx; sy = cy; count = 1; }
                else if (Math.Abs(cx - sx / count) + Math.Abs(cy - sy / count) <= 1.5 * (Math.Abs(ux) + Math.Abs(uy))) { sx += cx; sy += cy; count++; }
            }
            return count == 0 ? null : (sx / count, sy / count);
        }

        /// Samples the modules; the fourth point is the module (e, e) at (x, y).
        string Modules(int n, Corner a, Corner b, Corner c, double e, double x, double y)
        {
            var t = Plane(n, a, b, c, e, x, y); if (t == null) return null;
            bool At(int i, int j)
            {
                int votes = 0;
                foreach (var (ox, oy) in around) { var (px, py) = Map(t, i + .5 + ox, j + .5 + oy); if (Dark(px, py)) votes++; }
                return votes >= 3;
            }
            int right = 0; for (int i = 8; i < n - 8; i++) { if (At(i, 6) == (i % 2 == 0)) right++; if (At(6, i) == (i % 2 == 0)) right++; } // the dotted lines between the corners
            if (right * 10 < (n - 16) * 2 * 7) return null;
            var m = new bool[n, n]; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) m[i, j] = At(i, j);
            if (Decode(m, n) is { } s) return s;
            for (int j = 0; j < n; j++) for (int i = 0; i < j; i++) (m[i, j], m[j, i]) = (m[j, i], m[i, j]); // a mirrored code
            return Decode(m, n);
        }
        static readonly (double, double)[] around = { (0, 0), (.22, 0), (-.22, 0), (0, .22), (0, -.22) };

        /// The transformation that takes four points of a plane to four others.
        static (double X, double Y) Map(double[] t, double p, double q) { double z = t[6] * p + t[7] * q + 1; return ((t[0] * p + t[1] * q + t[2]) / z, (t[3] * p + t[4] * q + t[5]) / z); }
        static double[] Plane(int n, Corner a, Corner b, Corner c, double e, double x4, double y4)
        {
            double[] u = { 3.5, n - 3.5, 3.5, e }, v = { 3.5, 3.5, n - 3.5, e }, x = { a.X, b.X, c.X, x4 }, y = { a.Y, b.Y, c.Y, y4 };
            var m = new double[8, 9];
            for (int i = 0; i < 4; i++)
            {
                double[] r = { u[i], v[i], 1, 0, 0, 0, -u[i] * x[i], -v[i] * x[i], x[i] }, s = { 0, 0, 0, u[i], v[i], 1, -u[i] * y[i], -v[i] * y[i], y[i] };
                for (int k = 0; k < 9; k++) { m[i, k] = r[k]; m[i + 4, k] = s[k]; }
            }
            for (int i = 0; i < 8; i++)
            {
                int p = i; for (int r = i + 1; r < 8; r++) if (Math.Abs(m[r, i]) > Math.Abs(m[p, i])) p = r; if (Math.Abs(m[p, i]) < 1e-9) return null;
                for (int k = 0; k < 9; k++) (m[i, k], m[p, k]) = (m[p, k], m[i, k]);
                for (int r = 0; r < 8; r++) if (r != i) { double f = m[r, i] / m[i, i]; for (int k = i; k < 9; k++) m[r, k] -= f * m[i, k]; }
            }
            return Enumerable.Range(0, 8).Select(i => m[i, 8] / m[i, i]).ToArray();
        }
    }

    // ---------- from modules to text, ISO/IEC 18004 ----------
    // For the levels L, M, Q, H and the versions from 1 to 40: how many of the bytes of a block are for correction, and how many blocks there are.
    internal static readonly byte[][] Spare =
    {
        new byte[] { 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new byte[] { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
        new byte[] { 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new byte[] { 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }
    };
    internal static readonly byte[][] Blocks =
    {
        new byte[] { 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
        new byte[] { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
        new byte[] { 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
        new byte[] { 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 }
    };

    /// The level of correction and the mask are written twice. Up to three wrong bits are put right.
    static (int Level, int Mask)? Format(bool[,] m, int n)
    {
        int one = 0, two = 0; void Bit(ref int to, int i, int x, int y) { if (m[x, y]) to |= 1 << i; }
        for (int i = 0; i < 15; i++)
        {
            Bit(ref one, i, i < 8 ? 8 : i == 8 ? 7 : 14 - i, i < 6 ? i : i == 6 ? 7 : 8);
            Bit(ref two, i, i < 8 ? n - 1 - i : 8, i < 8 ? 8 : n - 15 + i);
        }
        int best = 4, value = 0;
        for (int v = 0; v < 32; v++)
        {
            int rest = v; for (int i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * 0x537; int code = (v << 10 | rest) ^ 0x5412;
            foreach (int got in new[] { one, two }) { int d = 0; for (int x = got ^ code; x != 0; x &= x - 1) d++; if (d < best) { best = d; value = v; } }
        }
        return best == 4 ? null : (new[] { 1, 0, 3, 2 }[value >> 3], value & 7);
    }

    static string Decode(bool[,] m, int n)
    {
        if (Format(m, n) is not { } f) return null; int version = (n - 17) / 4;
        // Modules that hold no data: corners, lines, small squares, the version.
        var fixed_ = new bool[n, n]; int count = version == 1 ? 0 : version / 7 + 2, step = version == 32 ? 26 : count < 2 ? 0 : (version * 4 + count * 2 + 1) / (count * 2 - 2) * 2;
        int At(int i) => i == 0 ? 6 : n - 7 - (count - 1 - i) * step;
        for (int i = 0; i < count; i++) for (int j = 0; j < count; j++)
            if (!(i == 0 && j == 0 || i == 0 && j == count - 1 || i == count - 1 && j == 0)) for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) fixed_[At(i) + x, At(j) + y] = true;
        bool Fixed(int x, int y) => x == 6 || y == 6 || x < 9 && y < 9 || x >= n - 8 && y < 9 || x < 9 && y >= n - 8 || version > 6 && (x >= n - 11 && y < 6 || y >= n - 11 && x < 6) || fixed_[x, y];
        bool Masked(int x, int y) => f.Mask switch { 0 => (x + y) % 2, 1 => y % 2, 2 => x % 3, 3 => (x + y) % 3, 4 => (x / 3 + y / 2) % 2, 5 => x * y % 2 + x * y % 3, 6 => (x * y % 2 + x * y % 3) % 2, _ => ((x + y) % 2 + x * y % 3) % 2 } == 0;
        var bits = new List<bool>(n * n);
        for (int right = n - 1; right > 0; right -= 2)
        {
            if (right == 6) right = 5; bool up = (right + 1 & 2) == 0;
            for (int i = 0; i < n; i++) for (int j = 0; j < 2; j++) { int x = right - j, y = up ? n - 1 - i : i; if (!Fixed(x, y)) bits.Add(m[x, y] ^ Masked(x, y)); }
        }
        // The bytes of all blocks are mixed: first the first byte of each, then the second...
        int all = bits.Count / 8, blocks = Blocks[f.Level][version - 1], spare = Spare[f.Level][version - 1], shortOnes = blocks - all % blocks, size = all / blocks - spare, at = 0;
        int Next() { int v = 0; for (int i = 0; i < 8; i++) v = v << 1 | (bits[at++] ? 1 : 0); return v; }
        var parts = Enumerable.Range(0, blocks).Select(i => new int[size + (i < shortOnes ? 0 : 1) + spare]).ToArray();
        for (int i = 0; i <= size; i++) foreach (var p in parts) if (i < p.Length - spare) p[i] = Next();
        for (int i = 0; i < spare; i++) foreach (var p in parts) p[p.Length - spare + i] = Next();
        var data = new List<byte>(); foreach (var p in parts) { if (!Repair(p, spare)) return null; for (int i = 0; i < p.Length - spare; i++) data.Add((byte)p[i]); }
        return Text(data, version);
    }

    // Reed-Solomon: arithmetic with the 256 values of a byte.
    internal static readonly int[] Exp = new int[510], Log = new int[256];
    static Qr() { for (int i = 0, x = 1; i < 255; i++) { Exp[i] = Exp[i + 255] = x; Log[x] = i; x <<= 1; if (x > 255) x ^= 0x11D; } }
    internal static int Mul(int a, int b) => a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]];
    static int Div(int a, int b) => a == 0 ? 0 : Exp[Log[a] + 255 - Log[b]];
    /// The value of a polynomial, the lowest power comes first.
    static int Value(int[] p, int x) { int v = 0; for (int i = p.Length - 1; i >= 0; i--) v = Mul(v, x) ^ p[i]; return v; }

    /// Puts wrong bytes right, up to half as many as there are spare ones.
    static bool Repair(int[] block, int spare)
    {
        var s = new int[spare]; bool Check() { bool good = true; for (int i = 0; i < spare; i++) { int v = 0; foreach (int b in block) v = Mul(v, Exp[i]) ^ b; s[i] = v; good &= v == 0; } return good; }
        if (Check()) return true;
        // Berlekamp-Massey: the shortest polynomial whose roots are the places of the errors.
        int[] now = new int[spare + 1], old = new int[spare + 1]; now[0] = old[0] = 1; int errors = 0, gap = 1, last = 1;
        for (int i = 0; i < spare; i++)
        {
            int d = s[i]; for (int j = 1; j <= errors; j++) d ^= Mul(now[j], s[i - j]); if (d == 0) { gap++; continue; }
            var keep = (int[])now.Clone(); int k = Div(d, last); for (int j = 0; j + gap <= spare; j++) now[j + gap] ^= Mul(k, old[j]);
            if (2 * errors <= i) { errors = i + 1 - errors; old = keep; last = d; gap = 1; } else gap++;
        }
        if (errors * 2 > spare) return false;
        var size = new int[spare]; for (int i = 0; i < spare; i++) for (int j = 0; j <= i; j++) size[i] ^= Mul(s[i - j], now[j]); // Forney: how wrong each one is
        var slope = new int[spare]; for (int i = 1; i <= spare; i += 2) slope[i - 1] = now[i];
        int found = 0;
        for (int p = 0; p < block.Length; p++) { int back = Exp[(255 - p) % 255]; if (Value(now, back) != 0) continue; int under = Value(slope, back); if (under == 0) return false; found++; block[block.Length - 1 - p] ^= Mul(Exp[p], Div(Value(size, back), under)); }
        return found == errors && Check();
    }

    static string Text(List<byte> data, int version)
    {
        int at = 0, end = data.Count * 8; bool bad = false; var text = new StringBuilder(); int page = 0;
        int Take(int n) { if (at + n > end) { bad = true; at = end; return 0; } int v = 0; for (; n > 0; n--, at++) v = v << 1 | data[at >> 3] >> (7 - (at & 7)) & 1; return v; }
        int Count(int a, int b, int c) => Take(version < 10 ? a : version < 27 ? b : c);
        const string letters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        while (end - at >= 4 && !bad)
        {
            int kind = Take(4); if (kind == 0) break;
            switch (kind)
            {
                case 1:
                    for (int n = Count(10, 12, 14); n > 0 && !bad; n -= 3) { int k = Math.Min(3, n), v = Take(k * 3 + 1); if (v >= (k == 3 ? 1000 : k == 2 ? 100 : 10)) return null; text.Append(v.ToString("D" + k)); }
                    break;
                case 2:
                    for (int n = Count(9, 11, 13); n > 0 && !bad; n -= 2) { int v = Take(n > 1 ? 11 : 6); if (v >= (n > 1 ? 2025 : 45)) return null; if (n > 1) text.Append(letters[v / 45]); text.Append(letters[v % 45]); }
                    break;
                case 4: { int n = Count(8, 16, 16); if (n * 8 > end - at) return null; var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = (byte)Take(8); text.Append(Letters(b, page)); break; }
                case 8: { int n = Count(8, 10, 12); if (n * 13 > end - at) return null; var b = new byte[n * 2]; for (int i = 0; i < n; i++) { int v = Take(13); v = v / 0xC0 << 8 | v % 0xC0; v += v < 0x1F00 ? 0x8140 : 0xC140; b[2 * i] = (byte)(v >> 8); b[2 * i + 1] = (byte)v; } text.Append(Letters(b, 20)); break; }
                case 7: int e = Take(8); page = e < 128 ? e : e < 192 ? (e & 63) << 8 | Take(8) : (e & 31) << 16 | Take(16); break; // the alphabet of the next bytes
                case 3: Take(16); break; // a part of a larger text
                case 5: break;
                case 9: Take(8); break;
                default: return null;
            }
        }
        return bad ? null : text.ToString();
    }
    /// UTF-8 if it is valid, unless the code names another alphabet.
    static string Letters(byte[] b, int page)
    {
        try { if (page is 0 or 1 or 3 or 26) return new UTF8Encoding(false, true).GetString(b); } catch (ArgumentException) { }
#if NET
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
        try { return Encoding.GetEncoding(page switch { 20 => 932, 21 => 1250, 22 => 1251, 23 => 1252, 24 => 1256, 25 => 1201, 28 => 950, 29 => 936, 30 => 949, >= 4 and <= 18 => 28588 + page, _ => 28591 }).GetString(b); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return Encoding.GetEncoding(28591).GetString(b); }
    }
}

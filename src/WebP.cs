using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NitSnap;

/// Writes lossless WebP pictures. Windows can show them but has no encoder of its own.
/// The format: https://developers.google.com/speed/webp/docs/webp_lossless_bitstream_specification
static class WebP
{
    public const int Most = 16383; // the largest width and height
    const int CacheBits = 10, Lengths = 24, MaxLength = 4096, Window = (1 << 20) - 120;

    /// "px" holds opaque pixels 0xAARRGGBB, row by row.
    public static byte[] Encode(uint[] px, int w, int h)
    {
        if (w > Most || h > Most) throw new NotSupportedException($"WebP: {w}x{h} is more than {Most}");
        var green = new uint[w * h];
        for (int i = 0; i < green.Length; i++) { uint c = px[i], g = c >> 8 & 255; green[i] = 0xFF00FF00 & (c | 0xFF000000) | (c - (g << 16) & 0xFF0000) | (c - g & 255); }
        var a = Task.Run(() => Body(green, w, h, false)); var b = Body(Predict(green, w, h), w, h, true); // text is better without prediction, photos with it
        var best = a.Result.Length <= b.Length ? a.Result : b; int pad = best.Length & 1;
        var m = new MemoryStream(); var f = new BinaryWriter(m);
        f.Write(Encoding.ASCII.GetBytes("RIFF")); f.Write(12 + best.Length + pad); f.Write(Encoding.ASCII.GetBytes("WEBPVP8L")); f.Write(best.Length); f.Write(best); if (pad == 1) f.Write((byte)0);
        return m.ToArray();
    }

    static uint Sub(uint a, uint b) => (a | 0x00FF00FF) - (b & 0xFF00FF00) & 0xFF00FF00 | (a | 0xFF00FF00) - (b & 0x00FF00FF) & 0x00FF00FF;
    static int Differ(uint a, uint b) => Math.Abs((int)(a & 255) - (int)(b & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255));
    /// Every pixel is replaced by its difference from the more likely neighbor: left or upper (mode 11).
    static uint[] Predict(uint[] p, int w, int h)
    {
        var to = new uint[p.Length];
        Parallel.For(0, h, y =>
        {
            for (int x = 0, i = y * w; x < w; x++, i++)
            {
                uint near = i == 0 ? 0xFF000000 : y == 0 ? p[i - 1] : x == 0 ? p[i - w] : Differ(p[i - w], p[i - w - 1]) < Differ(p[i - 1], p[i - w - 1]) ? p[i - 1] : p[i - w];
                to[i] = Sub(p[i], near);
            }
        });
        return to;
    }

    sealed class Writer
    {
        byte[] b = new byte[1 << 16]; int n, have; ulong acc;
        public void Put(uint v, int bits)
        {
            acc |= (ulong)v << have; have += bits;
            for (; have >= 8; have -= 8, acc >>= 8) { if (n == b.Length) Array.Resize(ref b, n * 2); b[n++] = (byte)acc; }
        }
        public byte[] Done() { if (have > 0) Put(0, 8 - have); Array.Resize(ref b, n); return b; }
    }

    static byte[] Body(uint[] p, int w, int h, bool predicted)
    {
        var o = new Writer(); o.Put(0x2F, 8); o.Put((uint)w - 1, 14); o.Put((uint)h - 1, 14); o.Put(0, 4); // no transparency, version 0
        o.Put(1, 1); o.Put(2, 2); // green is subtracted from red and blue
        if (predicted)
        {
            o.Put(1, 1); o.Put(0, 2); o.Put(7, 3); o.Put(0, 1); // one mode for all blocks of 512x512: a picture of a single color takes no space
            foreach (uint only in new uint[] { 11, 0, 0, 255, 0 }) Single(o, only);
        }
        o.Put(0, 1); o.Put(1, 1); o.Put(CacheBits, 4); o.Put(0, 1);

        // Repeated pieces are replaced by a length and a distance, recent colors by their place in a small table.
        int n = p.Length, count = 0; var value = new uint[n]; var length = new short[n]; // length: 0 is a color, -1 a place in the table
        var head = new int[1 << 16]; var prev = new int[n]; for (int i = 0; i < head.Length; i++) head[i] = -1;
        int Hash(int i) => (int)((p[i] * 0x9E3779B1u ^ p[i + 1] * 0x85EBCA6Bu ^ p[i + 2] * 0xC2B2AE35u) >> 16);
        int Same(int i, int j) { int k = 0, most = Math.Min(MaxLength, n - i); while (k < most && p[i + k] == p[j + k]) k++; return k; }
        var recent = new uint[1 << CacheBits]; int Place(uint c) => (int)(c * 0x1E35A7BDu >> 32 - CacheBits);
        for (int i = 0; i < n;)
        {
            int best = 0, far = 0;
            void Try(int j) { if (j < 0 || i + best < n && p[j + best] != p[i + best]) return; int k = Same(i, j); if (k > best) { best = k; far = i - j; } }
            Try(i - 1); Try(i - w);
            if (best < 128 && i + 2 < n) for (int j = head[Hash(i)], depth = 24; j >= 0 && i - j <= Window && depth > 0 && best < 512; j = prev[j], depth--) Try(j);
            if (best < 3) best = 0;
            if (best > 0) { value[count] = (uint)(far == w ? 1 : far == 1 ? 2 : far == w + 1 ? 3 : far == w - 1 ? 4 : far + 120); length[count++] = (short)best; }
            else { int c = Place(p[i]); bool known = recent[c] == p[i]; value[count] = known ? (uint)c : p[i]; length[count++] = (short)(known ? -1 : 0); }
            for (int end = i + Math.Max(1, best); i < end; i++) { recent[Place(p[i])] = p[i]; if (i + 2 < n) { int k = Hash(i); prev[i] = head[k]; head[k] = i; } }
        }

        var sums = new[] { new int[256 + Lengths + (1 << CacheBits)], new int[256], new int[256], new int[256], new int[40] };
        for (int i = 0; i < count; i++)
        {
            uint v = value[i];
            if (length[i] < 0) sums[0][256 + Lengths + v]++;
            else if (length[i] == 0) { sums[0][v >> 8 & 255]++; sums[1][v >> 16 & 255]++; sums[2][v & 255]++; sums[3][v >> 24]++; }
            else { sums[0][256 + Prefix((uint)length[i]).Symbol]++; sums[4][Prefix(v).Symbol]++; }
        }
        var codes = sums.Select(s => Store(o, s)).ToArray();
        void Code(int which, uint symbol) => o.Put(codes[which].Bits[symbol], codes[which].Length[symbol]);
        void Number(int which, int from, uint v) { var (symbol, bits, extra) = Prefix(v); Code(which, (uint)(from + symbol)); o.Put(extra, bits); }
        for (int i = 0; i < count; i++)
        {
            uint v = value[i];
            if (length[i] < 0) Code(0, 256 + Lengths + v);
            else if (length[i] == 0) { Code(0, v >> 8 & 255); Code(1, v >> 16 & 255); Code(2, v & 255); Code(3, v >> 24); }
            else { Number(0, 256, (uint)length[i]); Number(4, 0, v); }
        }
        return o.Done();
    }

    /// Lengths and distances: a symbol for the size of the number and some extra bits.
    static (int Symbol, int Bits, uint Extra) Prefix(uint v)
    {
        if (v <= 4) return ((int)v - 1, 0, 0);
        uint d = v - 1; int high = 0; while (d >> high + 1 != 0) high++;
        return (2 * high + (int)(d >> high - 1 & 1), high - 1, d & (1u << high - 1) - 1);
    }

    // ---------- prefix codes ----------
    static void Single(Writer o, uint symbol) { o.Put(1, 1); o.Put(0, 1); if (symbol <= 1) { o.Put(0, 1); o.Put(symbol, 1); } else { o.Put(1, 1); o.Put(symbol, 8); } }

    static readonly int[] Order = { 17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };
    /// Makes a code for the symbols, writes it down and returns it.
    static (uint[] Bits, int[] Length) Store(Writer o, int[] sums)
    {
        int used = sums.Count(x => x > 0), first = Math.Max(0, Array.FindIndex(sums, x => x > 0));
        if (used <= 1 && first < 256) { Single(o, (uint)first); return (new uint[sums.Length], new int[sums.Length]); }
        if (used == 1) sums[0]++; // a code of two symbols is simpler than a special case
        var len = Tree(sums, 15); o.Put(0, 1);
        var line = new List<(int Symbol, int Bits, uint Extra)>();
        for (int i = 0; i < len.Length;)
        {
            int zeros = 0; while (i + zeros < len.Length && len[i + zeros] == 0 && zeros < 138) zeros++;
            if (zeros >= 11) { line.Add((18, 7, (uint)zeros - 11)); i += zeros; } else if (zeros >= 3) { line.Add((17, 3, (uint)zeros - 3)); i += zeros; } else line.Add((len[i++], 0, 0));
        }
        var small = new int[19]; foreach (var t in line) small[t.Symbol]++;
        var slen = Tree(small, 7); int last = 18; while (last > 3 && slen[Order[last]] == 0) last--;
        o.Put((uint)last - 3, 4); for (int i = 0; i <= last; i++) o.Put((uint)slen[Order[i]], 3);
        o.Put(0, 1);
        if (small.Count(x => x > 0) == 1) slen = new int[19]; // the only symbol takes no bits
        var sbits = Canonical(slen); foreach (var (symbol, bits, extra) in line) { o.Put(sbits[symbol], slen[symbol]); o.Put(extra, bits); }
        return (Canonical(len), len);
    }

    /// Huffman code lengths, none longer than "most".
    static int[] Tree(int[] sums, int most)
    {
        for (int floor = 1; ; floor *= 2) // rare symbols are made more frequent until the tree is low enough
        {
            var leaves = Enumerable.Range(0, sums.Length).Where(i => sums[i] > 0).Select(i => (Sum: (long)Math.Max(sums[i], floor), Id: i)).OrderBy(x => x.Sum).ToArray();
            var len = new int[sums.Length]; if (leaves.Length == 0) return len; if (leaves.Length == 1) { len[leaves[0].Id] = 1; return len; }
            int n = leaves.Length, a = 0, b = n, made = n; var sum = new long[2 * n]; var up = new int[2 * n]; for (int i = 0; i < n; i++) sum[i] = leaves[i].Sum;
            int Next() => b >= made || a < n && sum[a] <= sum[b] ? a++ : b++;
            for (; made < 2 * n - 1; made++) { int x = Next(), y = Next(); sum[made] = sum[x] + sum[y]; up[x] = up[y] = made; }
            var depth = new int[2 * n]; for (int i = 2 * n - 3; i >= 0; i--) depth[i] = depth[up[i]] + 1;
            for (int i = 0; i < n; i++) len[leaves[i].Id] = depth[i];
            if (len.Max() <= most) return len;
        }
    }
    static uint[] Canonical(int[] len)
    {
        var bits = new uint[len.Length]; uint code = 0;
        for (int l = 1; l <= 15; l++, code <<= 1)
            for (int i = 0; i < len.Length; i++) if (len[i] == l) { uint c = code++, r = 0; for (int k = 0; k < l; k++, c >>= 1) r = r << 1 | c & 1; bits[i] = r; }
        return bits;
    }
}
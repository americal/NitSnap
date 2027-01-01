using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace NitSnap;

/// A picture in memory that both GDI (fast copying to the screen) and GDI+ (drawing) can use.
sealed unsafe class Layer : IDisposable
{
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, int* info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);

    public readonly int W, H; public readonly uint* Bits; public readonly Bitmap Image;
    readonly IntPtr dc, bmp, old;

    public Layer(int w, int h)
    {
        W = w; H = h; dc = CreateCompatibleDC(IntPtr.Zero);
        int* info = stackalloc int[11]; for (int i = 0; i < 11; i++) info[i] = 0;
        info[0] = 40; info[1] = w; info[2] = -h; info[3] = 1 | 32 << 16; // 32 bits per pixel, the first row on top
        bmp = CreateDIBSection(dc, info, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (bmp == IntPtr.Zero) { DeleteDC(dc); throw new OutOfMemoryException(L.T("not enough memory for the screenshot", "не хватает памяти для снимка")); }
        old = SelectObject(dc, bmp); Bits = (uint*)bits;
        Image = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
    }

    /// Makes the screenshot and its darkened copy in one pass.
    public static (Layer Bright, Layer Dark) Pair(Bitmap shot)
    {
        int w = shot.Width, h = shot.Height; Layer a = new(w, h), b = new(w, h);
        var lut = new uint[3 * 256]; // the dark veil: 49 % of (8, 10, 16)
        for (int i = 0; i < 256; i++) { lut[i] = (uint)((i * 130 + 16 * 125) / 255); lut[256 + i] = (uint)((i * 130 + 10 * 125) / 255) << 8; lut[512 + i] = (uint)((i * 130 + 8 * 125) / 255) << 16; }
        var d = shot.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        Parallel.For(0, h, y =>
        {
            uint* s = (uint*)(d.Scan0 + y * d.Stride), p = a.Bits + (long)y * w, q = b.Bits + (long)y * w;
            fixed (uint* t = lut) for (int x = 0; x < w; x++) { uint c = s[x] | 0xFF000000; p[x] = c; q[x] = 0xFF000000 | t[c & 255] | t[256 + (c >> 8 & 255)] | t[512 + (c >> 16 & 255)]; }
        });
        shot.UnlockBits(d);
        return (a, b);
    }

    public void CopyTo(Layer to, Rectangle r)
    {
        r.Intersect(new Rectangle(0, 0, W, H)); long n = r.Width * 4L; if (n <= 0) return;
        for (int y = r.Top; y < r.Bottom; y++) Buffer.MemoryCopy(Bits + (long)y * W + r.X, to.Bits + (long)y * W + r.X, n, n);
    }
    /// Only what lies in a box with round corners, or in an ellipse; the edges are smooth.
    public void CopyTo(Layer to, Rectangle r, Rectangle form, float rx, float ry)
    {
        r.Intersect(form); r.Intersect(new Rectangle(0, 0, W, H)); if (r.Width <= 0 || r.Height <= 0) return; double* cut = stackalloc double[4];
        for (int y = r.Top; y < r.Bottom; y++)
        {
            double least = double.MaxValue, most = 0; // how much is missing on the left and on the right, in four lines of this row of pixels
            for (int i = 0; i < 4; i++) { double v = y + (i + .5) / 4, d = Math.Min(v - form.Top, form.Bottom - v), k = d >= ry ? 0 : 1 - d / ry; cut[i] = d >= ry ? 0 : rx * (1 - Math.Sqrt(Math.Max(0, 1 - k * k))); least = Math.Min(least, cut[i]); most = Math.Max(most, cut[i]); }
            uint* s = Bits + (long)y * W, t = to.Bits + (long)y * W; int full = Math.Min((int)Math.Ceiling(most), form.Width / 2), a = Math.Max(r.Left, form.Left + full), b = Math.Min(r.Right, form.Right - full);
            if (b > a) Buffer.MemoryCopy(s + a, t + a, (b - a) * 4L, (b - a) * 4L);
            for (int i = (int)least; i < full; i++)
            {
                double part = 0; for (int k = 0; k < 4; k++) part += Math.Max(0, Math.Min(1, i + 1 - cut[k])) / 4; uint p = (uint)(part * 256), q = 256 - p;
                for (int side = 0; side < 2; side++) { int x = side == 0 ? form.Left + i : form.Right - 1 - i; if (x >= r.Left && x < r.Right) t[x] = 0xFF000000 | ((s[x] & 0xFF00FF) * p + (t[x] & 0xFF00FF) * q >> 8) & 0xFF00FF | ((s[x] >> 8 & 0xFF) * p + (t[x] >> 8 & 0xFF) * q) & 0xFF00; }
            }
        }
    }
    /// The brightness of every pixel in a part of the picture, for reading codes.
    public byte[] Gray(Rectangle r)
    {
        r.Intersect(new Rectangle(0, 0, W, H)); var g = new byte[r.Width * r.Height];
        for (int y = 0, i = 0; y < r.Height; y++) { uint* s = Bits + (long)(r.Y + y) * W + r.X; for (int x = 0; x < r.Width; x++) { uint c = s[x]; g[i++] = (byte)((c & 255) * 29 + (c >> 8 & 255) * 150 + (c >> 16 & 255) * 77 >> 8); } }
        return g;
    }
    public void CopyTo(IntPtr to, Rectangle r) => BitBlt(to, r.X, r.Y, r.Width, r.Height, dc, r.X, r.Y, 0xCC0020);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
    public IntPtr Dc => dc;
    /// The whole picture in another size.
    public void StretchTo(IntPtr to, int w, int h, bool smooth)
    {
        if (w == W && h == H) { CopyTo(to, new Rectangle(0, 0, W, H)); return; }
        SetStretchBltMode(to, smooth ? 4 : 3); if (smooth) SetBrushOrgEx(to, 0, 0, IntPtr.Zero); StretchBlt(to, 0, 0, w, h, dc, 0, 0, W, H, 0xCC0020);
    }
    public void Dispose() { Image.Dispose(); SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); }

    /// The whole screenshot blurred beyond reading. Large averaged cells, then the neighbors are mixed up and get random noise:
    /// comparing the cells with rendered letters, the usual way to undo a mosaic, finds nothing to compare.
    public Layer Blurred(int cell)
    {
        int w = (W + cell - 1) / cell, h = (H + cell - 1) / cell;
        var avg = new int[w * h * 3];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int r = 0, g = 0, b = 0, n = 0;
                for (int j = y * cell; j < Math.Min(H, (y + 1) * cell); j += 2)
                    for (int i = x * cell; i < Math.Min(W, (x + 1) * cell); i += 2) { uint c = Bits[(long)j * W + i]; b += (int)(c & 255); g += (int)(c >> 8 & 255); r += (int)(c >> 16 & 255); n++; }
                int o = (y * w + x) * 3; avg[o] = b / n; avg[o + 1] = g / n; avg[o + 2] = r / n;
            }
        });
        // Random numbers that cannot be guessed, otherwise the mixing could be undone.
        var rnd = new byte[w * h * 2]; using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rnd);
        for (int y = 0, k = 0; y < h; y++)
            for (int x = 0; x < w; x++, k += 2)
            {
                int a = (y * w + x) * 3, b = (U.Clamp(y + rnd[k] / 86 - 1, 0, h - 1) * w + U.Clamp(x + rnd[k] % 5 - 2, 0, w - 1)) * 3, noise = rnd[k + 1] % 25 - 12;
                for (int c = 0; c < 3; c++) { int t = avg[a + c]; avg[a + c] = U.Clamp(avg[b + c] + noise, 0, 255); avg[b + c] = t; }
            }
        var to = new Layer(W, H);
        (int At, int Part)[] Steps(int n, int cells) => Enumerable.Range(0, n).Select(i =>
        {
            float v = (i + .5f) / cell - .5f; int c = (int)Math.Floor(v); float f = v - c; f = f * f * (3 - 2 * f);
            return c < 0 ? (0, 0) : c >= cells - 1 ? (cells - 1, 0) : (c, (int)(f * 256));
        }).ToArray();
        var xs = Steps(W, w); var ys = Steps(H, h);
        Parallel.For(0, H, y =>
        {
            var (cy, fy) = ys[y]; int r0 = cy * w * 3, r1 = fy == 0 ? r0 : r0 + w * 3; uint* p = to.Bits + (long)y * W;
            var row = new int[w * 3]; for (int i = 0; i < row.Length; i++) row[i] = avg[r0 + i] * (256 - fy) + avg[r1 + i] * fy;
            for (int x = 0; x < W; x++)
            {
                var (cx, fx) = xs[x]; int a = cx * 3, b = fx == 0 ? a : a + 3, e = 256 - fx;
                p[x] = 0xFF000000 | (uint)((row[a] * e + row[b] * fx) >> 16) | (uint)((row[a + 1] * e + row[b + 1] * fx) >> 16) << 8 | (uint)((row[a + 2] * e + row[b + 2] * fx) >> 16) << 16;
            }
        });
        return to;
    }
}

/// The blurred copies of a screenshot. Small cells would leave very large letters readable, so a bigger area gets bigger cells.
/// Each copy is made once, so moving the blur over the picture costs nothing.
sealed class Blurs : IDisposable
{
    readonly Layer from; readonly Task<Layer>[] made = new Task<Layer>[5];
    public Blurs(Layer from) => this.from = from;
    /// 0: cells of 16 pixels, every next level has cells twice as big. Letters cannot be higher than the shorter side of the area.
    public static int Level(Rectangle area) { int n = 0; while (n < 4 && (16 << n) * 5 < Math.Min(area.Width, area.Height)) n++; return n; }
    /// Starts in the background.
    public Task<Layer> Make(int level) => made[level] ??= Task.Run(() => from.Blurred(16 << level));
    public Bitmap For(Rectangle area) { int n = Level(area); Make(Math.Min(4, n + 1)); return Make(n).Result.Image; } // the next one in advance: the area may be growing
    public void Dispose() { foreach (var t in made) if (t != null) try { t.Result.Dispose(); } catch (AggregateException) { } }
}

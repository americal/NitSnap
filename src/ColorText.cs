using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NitSnap;

/// Emoji in color. GDI+ knows only black and white ones, so they are drawn with DirectWrite and the font of Windows, and kept as pictures.
static unsafe class ColorText
{
    [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int threads, ref Guid iid, IntPtr options, out IntPtr factory);
    [DllImport("dwrite.dll")] static extern int DWriteCreateFactory(int kind, ref Guid iid, out IntPtr factory);
    static Guid iidD2d = new("06152247-6f50-465a-9245-118bfd3b6007"), iidWrite = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
    static IntPtr write, target, black;
    static void* Fn(IntPtr o, int slot) => (*(void***)o)[slot];

    static readonly Dictionary<(string, int), Bitmap> pictures = new(); static long pixels;
    /// A square picture. The caller does not dispose it.
    public static Bitmap Picture(string text, int size)
    {
        size = U.Clamp(size, 8, 800); if (pictures.TryGetValue((text, size), out var b)) return b;
        if (pixels > 4_000_000) Forget(); // while an emoji is being resized, every size is a picture
        try { b = Make(text, size); } catch (Exception ex) { Program.Log("emoji: " + ex.Message); b = Plain(text, size); }
        pixels += size * size; return pictures[(text, size)] = b;
    }
    /// Lets the big pictures go, the small ones of the panel stay.
    public static void Forget()
    {
        foreach (var k in pictures.Keys.Where(k => k.Item2 > 64).ToArray()) { pictures[k].Dispose(); pictures.Remove(k); pixels -= k.Item2 * k.Item2; }
    }

    static void Start()
    {
        if (target != IntPtr.Zero) return;
        Program.Check0(D2D1CreateFactory(0, ref iidD2d, IntPtr.Zero, out var d2d), "D2D1CreateFactory");
        try
        {
            if (write == IntPtr.Zero) Program.Check0(DWriteCreateFactory(0, ref iidWrite, out write), "DWriteCreateFactory");
            int* p = stackalloc int[7]; p[0] = 1 /* without the graphics card */; p[1] = 87 /* BGRA */; p[2] = 1 /* premultiplied */; *(float*)(p + 3) = *(float*)(p + 4) = 96; p[5] = p[6] = 0;
            Program.Check0(((delegate* unmanaged[Stdcall]<IntPtr, void*, out IntPtr, int>)Fn(d2d, 16))(d2d, p, out var t), "CreateDCRenderTarget");
            float* c = stackalloc float[4]; c[0] = c[1] = c[2] = 0; c[3] = 1;
            Program.Check0(((delegate* unmanaged[Stdcall]<IntPtr, void*, void*, out IntPtr, int>)Fn(t, 8))(t, c, null, out black), "CreateSolidColorBrush");
            ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(t, 34))(t, 2); target = t; // gray smoothing: the background is transparent
        }
        finally { Marshal.Release(d2d); }
    }
    static Bitmap Make(string text, int size)
    {
        Start(); using var to = new Layer(size, size); IntPtr format;
        fixed (char* font = "Segoe UI Emoji") fixed (char* lang = "en-us")
            Program.Check0(((delegate* unmanaged[Stdcall]<IntPtr, char*, IntPtr, int, int, int, float, char*, out IntPtr, int>)Fn(write, 15))(write, font, IntPtr.Zero, 400, 0, 5, size * .9f, lang, out format), "CreateTextFormat");
        try
        {
            foreach (var (slot, v) in new[] { (3, 2), (4, 2), (5, 1) }) ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Fn(format, slot))(format, v); // centered both ways, one line
            int* r = stackalloc int[4]; r[0] = r[1] = 0; r[2] = r[3] = size;
            Program.Check0(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, int>)Fn(target, 57))(target, to.Dc, r), "BindDC");
            float* clear = stackalloc float[4]; clear[0] = clear[1] = clear[2] = clear[3] = 0; float* box = stackalloc float[4]; box[0] = box[1] = 0; box[2] = box[3] = size;
            ((delegate* unmanaged[Stdcall]<IntPtr, void>)Fn(target, 48))(target); // BeginDraw, Clear, DrawText, EndDraw
            ((delegate* unmanaged[Stdcall]<IntPtr, void*, void>)Fn(target, 47))(target, clear);
            fixed (char* s = text) ((delegate* unmanaged[Stdcall]<IntPtr, char*, int, IntPtr, void*, IntPtr, int, int, void>)Fn(target, 27))(target, s, text.Length, format, box, black, 4 /* color fonts */, 0);
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, void*, void*, int>)Fn(target, 49))(target, null, null);
            if (hr < 0) { Marshal.Release(black); Marshal.Release(target); target = black = IntPtr.Zero; throw new InvalidOperationException($"EndDraw: 0x{hr:X8}"); }
        }
        finally { Marshal.Release(format); }
        var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb); var d = b.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        for (int y = 0; y < size; y++) Buffer.MemoryCopy(to.Bits + (long)y * size, (void*)(d.Scan0 + y * d.Stride), size * 4, size * 4);
        b.UnlockBits(d); return b;
    }
    /// Black and white, if DirectWrite fails.
    static Bitmap Plain(string text, int size)
    {
        var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(b); using var f = new Font("Segoe UI Emoji", size * .7f, GraphicsUnit.Pixel);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.DrawString(text, f, Brushes.Black, new RectangleF(0, 0, size, size), mid); return b;
    }
    public static void Draw(Graphics g, string text, int x, int y, int size, float opacity = 1)
    {
        var p = Picture(text, size); var r = new Rectangle(x, y, p.Width, p.Height); var mode = g.InterpolationMode; g.InterpolationMode = InterpolationMode.NearestNeighbor; // one to one
        using var a = new ImageAttributes(); if (opacity < 1) a.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        g.DrawImage(p, r, 0, 0, p.Width, p.Height, GraphicsUnit.Pixel, a); g.InterpolationMode = mode;
    }
}

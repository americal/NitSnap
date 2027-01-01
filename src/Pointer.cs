using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NitSnap;

/// The mouse cursor as it looked when the key was pressed. Windows leaves it out of every screenshot, so it is drawn in afterwards.
sealed class Pointer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Handle; public Point At; }
    [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int IsIcon, HotX, HotY; public IntPtr Mask, Color; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo { public int Type, Width, Height, Stride; public short Planes, Bits; public IntPtr Data; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo i);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out IconInfo i);
    [DllImport("user32.dll")] static extern IntPtr CopyImage(IntPtr h, uint type, int w, int height, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr h);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BitmapInfo b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    readonly IntPtr handle; readonly bool own;
    /// Where the picture of the cursor is on the desktop.
    public readonly Rectangle Bounds;

    /// null if no cursor is shown, for example while typing or after a touch.
    public static Pointer Read()
    {
        var i = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref i) || i.Flags != 1 || i.Handle == IntPtr.Zero) return null;
        uint dpi = 96; try { if (GetDpiForMonitor(MonitorFromPoint(i.At, 2), 0, out uint d, out _) == 0) dpi = d; } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        int size = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Cursors", "CursorBaseSize", 32) is int n && n is >= 32 and <= 256 ? n : 32;
        return new Pointer(i.Handle, i.At, (int)Math.Round(size * dpi / 96.0));
    }
    /// "size" is how large Windows shows an ordinary cursor on that monitor; cursors that a program made in another size keep it.
    public Pointer(IntPtr cursor, Point at, int size)
    {
        if (!GetIconInfo(cursor, out var i)) throw new InvalidOperationException("GetIconInfo");
        int w, h; try { GetObject(i.Mask, Marshal.SizeOf<BitmapInfo>(), out var b); w = b.Width; h = i.Color == IntPtr.Zero ? b.Height / 2 : b.Height; }
        finally { DeleteObject(i.Mask); if (i.Color != IntPtr.Zero) DeleteObject(i.Color); }
        if (w < 1 || h < 1) throw new InvalidOperationException("the cursor has no size");
        int toW = w == 32 && h == 32 ? size : w, toH = w == 32 && h == 32 ? size : h;
        handle = CopyImage(cursor, 2, toW, toH, 0x4000); own = handle != IntPtr.Zero; if (!own) handle = cursor; // 0x4000: from the file of the cursor, sharp in the new size
        Bounds = new Rectangle(at.X - i.HotX * toW / w, at.Y - i.HotY * toH / h, toW, toH);
    }

    /// Draws it into a picture whose corner is at "corner" on the desktop.
    public void Draw(Bitmap to, Point corner)
    {
        var r = new Rectangle(Bounds.X - corner.X, Bounds.Y - corner.Y, Bounds.Width, Bounds.Height); if (!r.IntersectsWith(new Rectangle(Point.Empty, to.Size))) return;
        // On a copy of the background: text cursors invert what is under them, and GDI does not keep the opacity.
        using var part = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(part))
        {
            g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(to, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
            var dc = g.GetHdc(); try { DrawIconEx(dc, 0, 0, handle, r.Width, r.Height, 0, IntPtr.Zero, 3); } finally { g.ReleaseHdc(dc); }
        }
        using var all = Graphics.FromImage(to); all.CompositingMode = CompositingMode.SourceCopy; all.InterpolationMode = InterpolationMode.NearestNeighbor; all.PixelOffsetMode = PixelOffsetMode.Half;
        all.DrawImage(part, r, new Rectangle(0, 0, r.Width, r.Height), GraphicsUnit.Pixel);
    }
    public void Dispose() { if (own) DestroyCursor(handle); }
}
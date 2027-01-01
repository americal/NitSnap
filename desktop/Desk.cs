using System.Runtime.InteropServices;
using SkiaSharp;

namespace NitSnap;

/// The windows on the screen, to choose one with a click. Wayland does not tell programs about other windows: there the list is empty.
static unsafe class Desk
{
    /// The windows on the monitor of a screenshot, in its pixels, the top one first.
    public static List<SKRectI> Windows(Shot shot)
    {
        var found = new List<SKRectI>();
        try
        {
            var all = OperatingSystem.IsMacOS() ? OnMac() : OperatingSystem.IsLinux() && !Capture.Wayland ? OnX11() : new();
            float k = shot.Image.Width / shot.Area.Width; var whole = new SKRectI(0, 0, shot.Image.Width, shot.Image.Height);
            foreach (var r in all)
            {
                var b = SKRectI.Intersect(whole, new((int)MathF.Round((r.Left - shot.Area.Left) * k), (int)MathF.Round((r.Top - shot.Area.Top) * k), (int)MathF.Round((r.Right - shot.Area.Left) * k), (int)MathF.Round((r.Bottom - shot.Area.Top) * k)));
                if (b.Width >= 24 * shot.Scale && b.Height >= 16 * shot.Scale) found.Add(b);
            }
        }
        catch (Exception ex) { App.Log("windows: " + ex.Message); } // without them an area can still be drawn
        return found;
    }

    // ---------- macOS ----------
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(CG)] static extern IntPtr CGWindowListCopyWindowInfo(uint what, uint window);
    [DllImport(CG)] static extern byte CGRectMakeWithDictionaryRepresentation(IntPtr d, out Mac.Rc r);
    [DllImport(CF)] static extern nint CFArrayGetCount(IntPtr a);
    [DllImport(CF)] static extern IntPtr CFArrayGetValueAtIndex(IntPtr a, nint i);
    [DllImport(CF)] static extern IntPtr CFDictionaryGetValue(IntPtr d, IntPtr key);
    [DllImport(CF)] static extern byte CFNumberGetValue(IntPtr n, nint type, out double v);
    [DllImport(CF)] static extern IntPtr CFStringCreateWithCString(IntPtr a, [MarshalAs(UnmanagedType.LPUTF8Str)] string s, uint encoding);
    [DllImport(CF)] static extern void CFRelease(IntPtr o);
    /// Ordinary windows and those that stay on top: the Dock and the menu bar lie on higher layers. The names of the windows are not read.
    static List<SKRect> OnMac()
    {
        var found = new List<SKRect>(); IntPtr Key(string s) => CFStringCreateWithCString(IntPtr.Zero, s, 0x08000100);
        IntPtr bounds = Key("kCGWindowBounds"), layer = Key("kCGWindowLayer"), alpha = Key("kCGWindowAlpha"), all = CGWindowListCopyWindowInfo(1 | 16, 0); // on the screen, without the desktop
        try
        {
            if (all == IntPtr.Zero) return found;
            double Number(IntPtr d, IntPtr key, double none) { var n = CFDictionaryGetValue(d, key); return n != IntPtr.Zero && CFNumberGetValue(n, 13, out var v) != 0 ? v : none; }
            for (nint i = 0, n = CFArrayGetCount(all); i < n && found.Count < 200; i++)
            {
                var d = CFArrayGetValueAtIndex(all, i); var b = CFDictionaryGetValue(d, bounds);
                if (Number(d, layer, 0) is >= 0 and <= 8 && Number(d, alpha, 1) > .04 && b != IntPtr.Zero && CGRectMakeWithDictionaryRepresentation(b, out var r) != 0) found.Add(SKRect.Create((float)r.X, (float)r.Y, (float)r.W, (float)r.H));
            }
            return found;
        }
        finally { foreach (var o in new[] { bounds, layer, alpha, all }) if (o != IntPtr.Zero) CFRelease(o); }
    }

    // ---------- Linux with X11 ----------
    const string Lib = "libX11.so.6";
    [DllImport(Lib)] static extern nuint XInternAtom(IntPtr d, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int existing);
    [DllImport(Lib)] static extern int XGetWindowProperty(IntPtr d, nuint w, nuint what, nint from, nint count, int delete, nuint type, out nuint got, out int format, out nuint n, out nuint left, out nint* data);
    [DllImport(Lib)] static extern int XGetGeometry(IntPtr d, nuint w, out nuint root, out int x, out int y, out uint width, out uint height, out uint border, out uint depth);
    [DllImport(Lib)] static extern int XTranslateCoordinates(IntPtr d, nuint w, nuint to, int x, int y, out int tx, out int ty, out nuint child);
    [DllImport(Lib)] static extern int XFree(void* p);
    [DllImport(Lib)] static extern int XSync(IntPtr d, int discard);
    [DllImport(Lib)] static extern IntPtr XSetErrorHandler(IntPtr f);
    [UnmanagedCallersOnly] static int Ignore(IntPtr d, IntPtr e) => 0; // a window can close while it is being asked

    static List<SKRect> OnX11()
    {
        var found = new List<SKRect>(); var d = X11.XOpenDisplay(IntPtr.Zero); if (d == IntPtr.Zero) return found;
        delegate* unmanaged<IntPtr, IntPtr, int> f = &Ignore; var old = XSetErrorHandler((IntPtr)f);
        try
        {
            nuint root = X11.XDefaultRootWindow(d); nuint Atom(string s) => XInternAtom(d, s, 0);
            nint[] Get(nuint w, string what)
            {
                if (XGetWindowProperty(d, w, Atom(what), 0, 4096, 0, 0, out _, out int format, out nuint n, out _, out nint* p) != 0 || p == null) return Array.Empty<nint>();
                try { var a = new nint[format == 32 ? (int)n : 0]; for (int i = 0; i < a.Length; i++) a[i] = p[i]; return a; } finally { XFree(p); }
            }
            nint hidden = (nint)Atom("_NET_WM_STATE_HIDDEN"), desk = (nint)Atom("_NET_WM_WINDOW_TYPE_DESKTOP"); var here = Get(root, "_NET_CURRENT_DESKTOP");
            foreach (var w in Get(root, "_NET_CLIENT_LIST_STACKING").Reverse().Take(200).Select(x => (nuint)x)) // the list begins at the bottom
            {
                if (Get(w, "_NET_WM_STATE").Contains(hidden) || Get(w, "_NET_WM_WINDOW_TYPE").Contains(desk)) continue;
                var on = Get(w, "_NET_WM_DESKTOP"); if (on.Length > 0 && here.Length > 0 && on[0] != here[0] && (uint)on[0] != uint.MaxValue) continue; // on another desktop
                if (XGetGeometry(d, w, out _, out _, out _, out uint width, out uint height, out _, out _) == 0 || XTranslateCoordinates(d, w, root, 0, 0, out int x, out int y, out _) == 0) continue;
                var r = new SKRect(x, y, x + width, y + height);
                if (Get(w, "_GTK_FRAME_EXTENTS") is { Length: 4 } own) r = new(r.Left + own[0], r.Top + own[2], r.Right - own[1], r.Bottom - own[3]); // its own shadow
                else if (Get(w, "_NET_FRAME_EXTENTS") is { Length: 4 } rim) r = new(r.Left - rim[0], r.Top - rim[2], r.Right + rim[1], r.Bottom + rim[3]); // the title bar
                found.Add(r);
            }
            return found;
        }
        finally { XSync(d, 0); XSetErrorHandler(old); X11.XCloseDisplay(d); }
    }
}

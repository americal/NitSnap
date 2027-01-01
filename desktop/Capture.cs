using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using SkiaSharp;
using Tmds.DBus.Protocol;

namespace NitSnap;

/// A picture of one monitor. Area is where the monitor is: in points on macOS, in pixels on Linux.
record Shot(SKBitmap Image, SKRect Area, float Scale);

static class Capture
{
    public static bool Wayland => OperatingSystem.IsLinux() && (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") ?? "") != "";

    /// Takes all monitors in one picture. Places without a monitor are black.
    public static async Task<Shot> TakeAll(Screens screens)
    {
        if (OperatingSystem.IsMacOS()) return await Task.Run(Mac.TakeAll);
        var all = screens.All; float scale = (float)all.Max(x => x.Scaling);
        int l = all.Min(x => x.Bounds.X), t = all.Min(x => x.Bounds.Y), w = all.Max(x => x.Bounds.Right) - l, h = all.Max(x => x.Bounds.Bottom) - t; var area = SKRect.Create(l, t, w, h);
        if (Wayland) return new Shot(await Portal.Take(), area, scale);
        return new Shot(await Task.Run(() => Join(w, h, all.Select(s => (X11.Take(s.Bounds), SKRect.Create(s.Bounds.X - l, s.Bounds.Y - t, s.Bounds.Width, s.Bounds.Height))))), area, scale);
    }
    public static SKBitmap Join(int w, int h, IEnumerable<(SKBitmap Image, SKRect At)> parts)
    {
        var b = New(w, h); using var g = new SKCanvas(b); g.Clear(SKColors.Black); using var p = new SKPaint { FilterQuality = SKFilterQuality.High };
        foreach (var (image, at) in parts) using (image) { if (image.Width == at.Width && image.Height == at.Height) g.DrawBitmap(image, at.Left, at.Top); else g.DrawBitmap(image, at, p); }
        return b;
    }

    /// Takes the monitor with the mouse on it.
    public static async Task<Shot> Take(Screens screens)
    {
        if (OperatingSystem.IsMacOS()) return await Task.Run(Mac.Take);
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("This version is for macOS and Linux");

        var mouse = X11.Mouse();
        var all = screens.All;
        var s = (mouse is { } m ? all.FirstOrDefault(x => x.Bounds.Contains(m)) : null) ?? screens.Primary ?? all[0];
        var b = s.Bounds; var area = SKRect.Create(b.X, b.Y, b.Width, b.Height);
        if (!Wayland) return new Shot(await Task.Run(() => X11.Take(b)), area, (float)s.Scaling);

        // The portal gives one picture of all monitors.
        using var whole = await Portal.Take();
        int l = all.Min(x => x.Bounds.X), t = all.Min(x => x.Bounds.Y), w = all.Max(x => x.Bounds.Right) - l, h = all.Max(x => x.Bounds.Bottom) - t;
        double kx = whole.Width / (double)w, ky = whole.Height / (double)h;
        var cut = SKRectI.Intersect(new SKRectI(0, 0, whole.Width, whole.Height), SKRectI.Create((int)Math.Round((b.X - l) * kx), (int)Math.Round((b.Y - t) * ky), (int)Math.Round(b.Width * kx), (int)Math.Round(b.Height * ky)));
        var one = New(cut.Width, cut.Height);
        using (var g = new SKCanvas(one)) g.DrawBitmap(whole, -cut.Left, -cut.Top);
        return new Shot(one, area, (float)(s.Scaling * kx));
    }

    public static SKBitmap New(int w, int h) => new(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));

    /// Reads a picture and converts it from the monitor's color profile to ordinary sRGB.
    public static SKBitmap Load(string file)
    {
        using var data = SKData.CreateCopy(File.ReadAllBytes(file)); using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("The screenshot could not be read");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var tmp = new SKBitmap(info);
        if (codec.GetPixels(info, tmp.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new InvalidDataException("The screenshot could not be read");
        var b = New(info.Width, info.Height); unsafe { Buffer.MemoryCopy((void*)tmp.GetPixels(), (void*)b.GetPixels(), b.ByteCount, tmp.ByteCount); }
        return b;
    }
}

/// macOS: the system tool "screencapture" and a few calls to find the monitor.
static class Mac
{
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public double X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Rc { public double X, Y, W, H; }
    [DllImport(CG)] static extern IntPtr CGEventCreate(IntPtr source);
    [DllImport(CG)] static extern Pt CGEventGetLocation(IntPtr e);
    [DllImport(CF)] static extern void CFRelease(IntPtr o);
    [DllImport(CG)] static extern int CGGetActiveDisplayList(uint max, uint[] ids, out uint count);
    [DllImport(CG)] static extern Rc CGDisplayBounds(uint id);
    [DllImport(CG)] static extern uint CGMainDisplayID();
    [DllImport(CG)] static extern byte CGPreflightScreenCaptureAccess();
    [DllImport(CG)] static extern byte CGRequestScreenCaptureAccess();
    [DllImport("/usr/lib/libobjc.A.dylib")] static extern IntPtr sel_registerName(string n);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] static extern void SendLong(IntPtr o, IntPtr s, nint v);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] static extern void SendRect(IntPtr o, IntPtr s, Rc r, byte display);

    public static bool Allowed => CGPreflightScreenCaptureAccess() != 0;
    public static void Ask() => CGRequestScreenCaptureAccess();

    public static Shot Take()
    {
        var ids = new uint[16]; CGGetActiveDisplayList(16, ids, out var n);
        var r = CGDisplayBounds(CGMainDisplayID());
        for (int i = 0; i < n; i++) { var d = CGDisplayBounds(ids[i]); if (HasMouse(d)) { r = d; break; } }
        return Take(r);
    }
    static bool HasMouse(Rc d)
    {
        var e = CGEventCreate(IntPtr.Zero); var m = CGEventGetLocation(e); if (e != IntPtr.Zero) CFRelease(e);
        return m.X >= d.X && m.X < d.X + d.W && m.Y >= d.Y && m.Y < d.Y + d.H;
    }
    /// Monitors can have different scales: the picture gets the largest one.
    public static Shot TakeAll()
    {
        var ids = new uint[16]; CGGetActiveDisplayList(16, ids, out var n);
        var shots = ids.Take((int)n).Select(CGDisplayBounds).Distinct().Select(Take).ToArray(); if (shots.Length == 1) return shots[0];
        float k = shots.Max(s => s.Scale), l = shots.Min(s => s.Area.Left), t = shots.Min(s => s.Area.Top), w = shots.Max(s => s.Area.Right) - l, h = shots.Max(s => s.Area.Bottom) - t;
        return new Shot(Capture.Join((int)(w * k), (int)(h * k), shots.Select(s => (s.Image, SKRect.Create((s.Area.Left - l) * k, (s.Area.Top - t) * k, s.Area.Width * k, s.Area.Height * k)))), SKRect.Create(l, t, w, h), k);
    }
    static Shot Take(Rc r)
    {
        var shot = TakeArea(r);
        if (App.Settings.ShowCursor && HasMouse(r)) try { if (WithCursor(shot.Image) is { } b) { shot.Image.Dispose(); return shot with { Image = b }; } } catch (Exception ex) { App.Log("cursor: " + ex.Message); } // better a screenshot without it than none
        return shot;
    }
    /// The system adds the cursor only to pictures of whole monitors, one file for each. The right one is the one that looks like the picture without the cursor.
    static SKBitmap WithCursor(SKBitmap plain)
    {
        var ids = new uint[16]; CGGetActiveDisplayList(16, ids, out var n); var name = Path.Combine(Path.GetTempPath(), $"nitsnap-{Guid.NewGuid():N}-"); var files = Enumerable.Range(0, (int)n).Select(i => name + i + ".png").ToArray();
        try
        {
            Sh.Run("/usr/sbin/screencapture", 15000, new[] { "-x", "-C", "-t", "png" }.Concat(files).ToArray());
            SKBitmap best = null; double least = .5;
            foreach (var f in files.Where(File.Exists)) { var b = Capture.Load(f); var d = Difference(plain, b); if (d < least) { best?.Dispose(); best = b; least = d; } else b.Dispose(); }
            if (best == null) App.Log("cursor: no picture of this monitor"); return best;
        }
        finally { foreach (var f in files) try { File.Delete(f); } catch { } }
    }
    /// The part of the pixels that differ, from a grid over the picture. 1 when the sizes differ.
    public static double Difference(SKBitmap a, SKBitmap b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return 1; int all = 0, other = 0;
        for (int y = 3; y < a.Height; y += 7) for (int x = 3; x < a.Width; x += 7) { var p = a.GetPixel(x, y); var q = b.GetPixel(x, y); all++; if (Math.Abs(p.Red - q.Red) + Math.Abs(p.Green - q.Green) + Math.Abs(p.Blue - q.Blue) > 12) other++; }
        return all == 0 ? 1 : other / (double)all;
    }
    static Shot TakeArea(Rc r)
    {
        var file = Path.Combine(Path.GetTempPath(), $"nitsnap-{Guid.NewGuid():N}.png");
        try
        {
            var x = Sh.Run("/usr/sbin/screencapture", 15000, "-x", "-t", "png", "-R", FormattableString.Invariant($"{r.X:0},{r.Y:0},{r.W:0},{r.H:0}"), file);
            if (!File.Exists(file)) throw new InvalidOperationException("screencapture: " + (x.Err.Trim() == "" ? "code " + x.Code : x.Err.Trim()));
            var b = Capture.Load(file);
            return new Shot(b, SKRect.Create((float)r.X, (float)r.Y, (float)r.W, (float)r.H), (float)(b.Width / r.W));
        }
        finally { try { File.Delete(file); } catch { } }
    }

    /// Puts a window exactly over a monitor, above the menu bar and the Dock.
    public static void Cover(IntPtr window, SKRect area)
    {
        SendLong(window, sel_registerName("setLevel:"), 1000);                   // above the menu bar
        SendLong(window, sel_registerName("setCollectionBehavior:"), 1 | 256);   // on every Space, also over full-screen programs
        var main = CGDisplayBounds(CGMainDisplayID());
        SendRect(window, sel_registerName("setFrame:display:"), new Rc { X = area.Left, Y = main.H - area.Top - area.Height, W = area.Width, H = area.Height }, 1);
    }
    public static void Level(IntPtr window, int level) => SendLong(window, sel_registerName("setLevel:"), level);
}

/// Linux with X11.
static unsafe class X11
{
    const string Lib = "libX11.so.6";
    [DllImport(Lib)] public static extern int XInitThreads();
    [DllImport(Lib)] public static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(Lib)] public static extern int XCloseDisplay(IntPtr d);
    [DllImport(Lib)] public static extern nuint XDefaultRootWindow(IntPtr d);
    [DllImport(Lib)] static extern int XQueryPointer(IntPtr d, nuint w, out nuint root, out nuint child, out int rx, out int ry, out int wx, out int wy, out uint mask);
    [DllImport(Lib)] static extern Image* XGetImage(IntPtr d, nuint w, int x, int y, uint width, uint height, nuint planes, int format);
    [DllImport(Lib)] static extern int XDestroyImage(Image* i);
    [StructLayout(LayoutKind.Sequential)]
    struct Image { public int Width, Height, XOffset, Format; public byte* Data; public int ByteOrder, Unit, BitOrder, Pad, Depth, Stride, Bpp; public nuint R, G, B; }

    public static PixelPoint? Mouse()
    {
        IntPtr d = IntPtr.Zero;
        try
        {
            if ((d = XOpenDisplay(IntPtr.Zero)) == IntPtr.Zero) return null;
            return XQueryPointer(d, XDefaultRootWindow(d), out _, out _, out int x, out int y, out _, out _, out _) != 0 ? new PixelPoint(x, y) : null;
        }
        catch (DllNotFoundException) { return null; }
        finally { if (d != IntPtr.Zero) XCloseDisplay(d); }
    }

    [StructLayout(LayoutKind.Sequential)] struct CursorImage { public short X, Y; public ushort Width, Height, HotX, HotY; public nuint Serial; public nuint* Pixels; }
    [DllImport("libXfixes.so.3")] static extern int XFixesQueryExtension(IntPtr d, out int e, out int error);
    [DllImport("libXfixes.so.3")] static extern CursorImage* XFixesGetCursorImage(IntPtr d);
    [DllImport(Lib)] static extern int XFree(void* p);
    static void AddCursor(IntPtr d, SKBitmap b, PixelRect r)
    {
        if (XFixesQueryExtension(d, out _, out _) == 0) return;
        var c = XFixesGetCursorImage(d); if (c == null) return;
        try
        {
            using var i = Capture.New(c->Width, c->Height); var to = (uint*)i.GetPixels(); for (int n = 0; n < c->Width * c->Height; n++) to[n] = (uint)c->Pixels[n]; // one pixel in each long
            using var g = new SKCanvas(b); g.DrawBitmap(i, c->X - c->HotX - r.X, c->Y - c->HotY - r.Y);
        }
        finally { XFree(c); }
    }

    public static SKBitmap Take(PixelRect r)
    {
        var d = XOpenDisplay(IntPtr.Zero);
        if (d == IntPtr.Zero) throw new InvalidOperationException("X11 is not available");
        try
        {
            var i = XGetImage(d, XDefaultRootWindow(d), r.X, r.Y, (uint)r.Width, (uint)r.Height, nuint.MaxValue, 2);
            if (i == null) throw new InvalidOperationException("X11 returned no picture");
            try
            {
                if (i->Bpp != 32) throw new NotSupportedException($"{i->Bpp}-bit screens are not supported");
                var b = Capture.New(r.Width, r.Height);
                int Shift(nuint mask) => System.Numerics.BitOperations.TrailingZeroCount(mask);
                int rs = Shift(i->R), gs = Shift(i->G), bs = Shift(i->B), cut = System.Numerics.BitOperations.PopCount(i->R) - 8; // 10-bit screens
                var to = (byte*)b.GetPixels();
                for (int y = 0; y < r.Height; y++)
                {
                    var src = (uint*)(i->Data + (long)y * i->Stride); var dst = (uint*)(to + (long)y * b.RowBytes);
                    for (int x = 0; x < r.Width; x++)
                    {
                        uint v = src[x];
                        dst[x] = 0xFF000000 | ((v >> (rs + cut)) & 255) << 16 | ((v >> (gs + cut)) & 255) << 8 | ((v >> (bs + cut)) & 255);
                    }
                }
                if (App.Settings.ShowCursor) try { AddCursor(d, b, r); } catch (Exception ex) { App.Log("cursor: " + ex.Message); } // better a screenshot without it than none
                return b;
            }
            finally { XDestroyImage(i); }
        }
        finally { XCloseDisplay(d); }
    }
}

/// Linux with Wayland: programs may not read the screen themselves, the desktop does it on request.
static class Portal
{
    /// The theme chosen in the desktop settings; null if the desktop does not tell.
    public static async Task<bool?> Dark()
    {
        try
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"))) return null;
            using var c = new Connection(Address.Session); await c.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            MessageBuffer Ask()
            {
                using var w = c.GetMessageWriter();
                w.WriteMethodCallHeader("org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", "Read", "ss");
                w.WriteString("org.freedesktop.appearance"); w.WriteString("color-scheme"); return w.CreateMessage();
            }
            var v = await c.CallMethodAsync(Ask(), (Message m, object _) => m.GetBodyReader().ReadVariantValue()).WaitAsync(TimeSpan.FromSeconds(3));
            while (v.Type == VariantValueType.Variant) v = v.GetVariantValue();
            return v.GetUInt32() == 1; // 0 and 2 are light
        }
        catch (Exception ex) { App.Log("theme: " + ex.Message); return null; }
    }

    public static async Task<SKBitmap> Take()
    {
        using var c = new Connection(Address.Session ?? throw new InvalidOperationException("D-Bus is not available"));
        await c.ConnectAsync();
        string token = "nitsnap" + Random.Shared.Next(1, int.MaxValue), path = $"/org/freedesktop/portal/desktop/request/{c.UniqueName[1..].Replace('.', '_')}/{token}";
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = path, Interface = "org.freedesktop.portal.Request", Member = "Response" },
            (Message m, object _) => { var r = m.GetBodyReader(); uint code = r.ReadUInt32(); var d = r.ReadDictionaryOfStringToVariantValue(); return (code, d.TryGetValue("uri", out var u) ? u.GetString() : null); },
            (Exception ex, (uint Code, string Uri) v, object _, object _) =>
            {
                if (ex != null) done.TrySetException(ex);
                else if (v.Code != 0 || v.Uri == null) done.TrySetException(new UnauthorizedAccessException(L.T("The desktop did not allow the screenshot", "Система не разрешила сделать снимок")));
                else done.TrySetResult(v.Uri);
            }, ObserverFlags.None);
        await c.CallMethodAsync(Request(c, token));
        var uri = await done.Task.WaitAsync(TimeSpan.FromSeconds(60)); // the desktop may ask for permission first
        var file = new Uri(uri).LocalPath;
        try { return await Task.Run(() => Capture.Load(file)); } finally { try { File.Delete(file); } catch { } }
    }

    static MessageBuffer Request(Connection c, string token)
    {
        using var w = c.GetMessageWriter();
        w.WriteMethodCallHeader("org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Screenshot", "Screenshot", "sa{sv}");
        w.WriteString("");
        w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = token, ["interactive"] = false });
        return w.CreateMessage();
    }
}

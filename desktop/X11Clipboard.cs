using System.Runtime.InteropServices;
using System.Text;

namespace NitSnap;

/// The clipboard on Linux. X11 keeps no copy of it: the program that copied something answers every request for it.
static unsafe class X11Clipboard
{
    const string Lib = "libX11.so.6"; const int Part = 200_000;
    [DllImport(Lib)] static extern nuint XInternAtom(IntPtr d, string name, int existing);
    [DllImport(Lib)] static extern nuint XCreateSimpleWindow(IntPtr d, nuint parent, int x, int y, uint w, uint h, uint border, nuint c1, nuint c2);
    [DllImport(Lib)] static extern int XSetSelectionOwner(IntPtr d, nuint selection, nuint w, nuint time);
    [DllImport(Lib)] static extern nuint XGetSelectionOwner(IntPtr d, nuint selection);
    [DllImport(Lib)] static extern int XChangeProperty(IntPtr d, nuint w, nuint prop, nuint type, int format, int mode, void* data, int n);
    [DllImport(Lib)] static extern int XSendEvent(IntPtr d, nuint w, int propagate, nint mask, byte* e);
    [DllImport(Lib)] static extern int XSelectInput(IntPtr d, nuint w, nint mask);
    [DllImport(Lib)] static extern int XFlush(IntPtr d);
    [DllImport(Lib)] static extern int XSync(IntPtr d, int discard);
    [DllImport(Lib)] static extern int XPending(IntPtr d);
    [DllImport(Lib)] static extern int XNextEvent(IntPtr d, byte* e);
    [DllImport(Lib)] static extern int XConnectionNumber(IntPtr d);
    [StructLayout(LayoutKind.Sequential)] struct PollFd { public int Fd; public short Events, Got; }
    [DllImport("libc")] static extern int poll(PollFd* f, nuint n, int ms);

    static readonly object gate = new();
    static IntPtr display; static nuint window, clipboard, targets, incr;
    static Dictionary<nuint, byte[]> data = new();
    static readonly Dictionary<(nuint Window, nuint Property), (nuint Type, byte[] Bytes, int At, long Since)> sending = new();
    static nuint A(string name) => XInternAtom(display, name, 0);

    public static void SetPng(byte[] png) => Set(() => new() { [A("image/png")] = png });
    public static void SetText(string s)
    {
        var b = Encoding.UTF8.GetBytes(s);
        Set(() => new() { [A("UTF8_STRING")] = b, [A("text/plain;charset=utf-8")] = b, [A("text/plain")] = b, [31 /* STRING */] = Encoding.Latin1.GetBytes(s) });
    }

    static void Set(Func<Dictionary<nuint, byte[]>> make)
    {
        lock (gate)
        {
            if (display == IntPtr.Zero)
            {
                display = X11.XOpenDisplay(IntPtr.Zero); if (display == IntPtr.Zero) throw new InvalidOperationException("no X11 display");
                window = XCreateSimpleWindow(display, X11.XDefaultRootWindow(display), -10, -10, 1, 1, 0, 0, 0);
                clipboard = A("CLIPBOARD"); targets = A("TARGETS"); incr = A("INCR");
                new Thread(Loop) { IsBackground = true, Name = "clipboard" }.Start();
            }
            data = make(); XSetSelectionOwner(display, clipboard, window, 0); XSync(display, 0);
            if (XGetSelectionOwner(display, clipboard) != window) throw new InvalidOperationException("the clipboard is not available");
        }
    }

    static void Loop()
    {
        var e = stackalloc byte[256]; var p = new PollFd { Fd = XConnectionNumber(display), Events = 1 };
        while (true)
        {
            try { lock (gate) { while (XPending(display) > 0) { XNextEvent(display, e); Handle(e); } Tidy(); XFlush(display); } }
            catch (Exception ex) { App.Log("clipboard: " + ex.Message); }
            poll(&p, 1, 200);
        }
    }

    /// A program that closed in the middle of a transfer never asks for the rest: its picture is forgotten after a minute.
    static void Tidy()
    {
        if (sending.Count == 0) return;
        foreach (var key in sending.Where(x => Environment.TickCount64 - x.Value.Since > 60_000).Select(x => x.Key).ToArray()) sending.Remove(key);
    }
    static void Handle(byte* e)
    {
        nuint N(int at) => *(nuint*)(e + at);
        switch (*(int*)e)
        {
            case 30: // somebody asks for the content
                nuint from = N(40), selection = N(48), target = N(56), prop = N(64) == 0 ? N(56) : N(64), time = N(72); bool ok = true;
                if (selection != clipboard) ok = false;
                else if (target == targets)
                {
                    var list = data.Keys.Append(targets).ToArray(); fixed (nuint* l = list) XChangeProperty(display, from, prop, 4 /* ATOM */, 32, 0, l, list.Length);
                }
                else if (!data.TryGetValue(target, out var bytes)) ok = false;
                else if (bytes.Length <= Part) fixed (byte* b = bytes) XChangeProperty(display, from, prop, target, 8, 0, b, bytes.Length);
                else
                {
                    // Too big for one piece: the other side deletes the property each time it is ready for the next one.
                    XSelectInput(display, from, 1 << 22); nint size = bytes.Length;
                    XChangeProperty(display, from, prop, incr, 32, 0, &size, 1); sending[(from, prop)] = (target, bytes, 0, Environment.TickCount64);
                }
                var a = stackalloc byte[256]; new Span<byte>(a, 256).Clear();
                *(int*)a = 31; *(IntPtr*)(a + 24) = display; *(nuint*)(a + 32) = from; *(nuint*)(a + 40) = selection; *(nuint*)(a + 48) = target; *(nuint*)(a + 56) = ok ? prop : 0; *(nuint*)(a + 64) = time;
                XSendEvent(display, from, 0, 0, a);
                break;
            case 28 when *(int*)(e + 56) == 1: // a piece was taken
                var key = (N(32), N(40)); if (!sending.TryGetValue(key, out var s)) break;
                int n = Math.Min(Part, s.Bytes.Length - s.At);
                fixed (byte* b = s.Bytes) XChangeProperty(display, key.Item1, key.Item2, s.Type, 8, 0, b + s.At, n);
                if (n == 0) { sending.Remove(key); XSelectInput(display, key.Item1, 0); } else sending[key] = (s.Type, s.Bytes, s.At + n, Environment.TickCount64);
                break;
            case 29: data = new(); break; // another program copied something
        }
    }
}

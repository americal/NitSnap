using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Rendering;

namespace NitSnap;

/// How often pictures are drawn. macOS follows the monitor by itself. On Linux Avalonia always draws 60 times a second,
/// so its timer is replaced with one that uses the real speed of the monitor while a screenshot is being edited.
static class Frames
{
    static volatile int fps = 60;

    public static void Use() { if (OperatingSystem.IsLinux()) AvaloniaLocator.Current = new Locator(AvaloniaLocator.Current); }
    public static void Start(bool light)
    {
        if (!OperatingSystem.IsLinux()) return;
        int rate = Rate(); fps = light ? 60 : Math.Clamp(rate, 60, 500); App.Log($"monitor {rate} Hz, drawing at {fps}");
    }
    public static void Stop() => fps = 60;

    [DllImport("libXrandr.so.2")] static extern IntPtr XRRGetScreenInfo(IntPtr d, nuint w);
    [DllImport("libXrandr.so.2")] static extern short XRRConfigCurrentRate(IntPtr c);
    [DllImport("libXrandr.so.2")] static extern void XRRFreeScreenConfigInfo(IntPtr c);
    static int Rate()
    {
        try
        {
            var d = X11.XOpenDisplay(IntPtr.Zero); if (d == IntPtr.Zero) return 0;
            try { var c = XRRGetScreenInfo(d, (nuint)(nint)X11.XDefaultRootWindow(d)); if (c == IntPtr.Zero) return 0; int r = XRRConfigCurrentRate(c); XRRFreeScreenConfigInfo(c); return r; }
            finally { X11.XCloseDisplay(d); }
        }
        catch (DllNotFoundException) { return 0; }
    }

    sealed class Locator(IAvaloniaDependencyResolver inner) : IAvaloniaDependencyResolver
    {
        readonly Timer timer = new();
        public object GetService(Type t) => t == typeof(IRenderTimer) ? timer : inner.GetService(t);
    }

    sealed class Timer : IRenderTimer
    {
        readonly object gate = new(); readonly Stopwatch clock = Stopwatch.StartNew(); Action<TimeSpan> tick; bool running;
        public bool RunsInBackground => true;
        public event Action<TimeSpan> Tick
        {
            add { lock (gate) { tick += value; if (running) return; running = true; new Thread(Loop) { IsBackground = true, Name = "frames" }.Start(); } }
            remove { lock (gate) tick -= value; }
        }
        void Loop()
        {
            var next = clock.Elapsed;
            while (true)
            {
                next += TimeSpan.FromSeconds(1.0 / fps); var wait = next - clock.Elapsed;
                if (wait > TimeSpan.Zero) Thread.Sleep(wait); else next = clock.Elapsed;
                Action<TimeSpan> t; lock (gate) { t = tick; if (t == null) { running = false; return; } }
                t(clock.Elapsed);
            }
        }
    }
}

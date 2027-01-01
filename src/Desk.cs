using System.Runtime.InteropServices;

namespace NitSnap;

/// The windows on the screen, to choose one with a click.
static class Desk
{
    delegate bool Each(IntPtr h, IntPtr p);
    struct Box { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr h, out Box r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, [Out] char[] name, int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out Box r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int v, int size);

    /// What can be seen of the windows on one monitor, in its coordinates, the top one first. The desktop itself is not among them.
    public static List<Rectangle> Windows(Rectangle screen)
    {
        var all = new List<Rectangle>(); var name = new char[64];
        EnumWindows((h, p) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true; // on another desktop, or an app that sleeps
            int style = GetWindowLongW(h, -20); if ((style & 0x20) != 0) return true; // clicks go through it: marks that other programs draw over the screen
            if ((style & 0x80000) != 0 && GetLayeredWindowAttributes(h, out _, out byte alpha, out uint flags) && (flags & 2) != 0 && alpha < 10) return true;
            if (DwmGetWindowAttribute(h, 9, out Box r, 16) != 0 && !GetWindowRect(h, out r)) return true; // without the invisible borders
            if (GetWindowRgnBox(h, out Box cut) is 2 or 3 && GetWindowRect(h, out Box o)) { r.R = Math.Min(r.R, o.L + cut.R); r.B = Math.Min(r.B, o.T + cut.B); r.L = Math.Max(r.L, o.L + cut.L); r.T = Math.Max(r.T, o.T + cut.T); }
            var v = Rectangle.Intersect(Rectangle.FromLTRB(r.L, r.T, Math.Max(r.L, r.R), Math.Max(r.T, r.B)), screen); if (v.Width < 24 || v.Height < 16) return true;
            if (new string(name, 0, GetClassNameW(h, name, 64)) is "Progman" or "WorkerW") return true;
            v.Offset(-screen.X, -screen.Y); all.Add(v); return all.Count < 200;
        }, IntPtr.Zero);
        return all;
    }
}

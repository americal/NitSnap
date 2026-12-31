using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NitSnap;

/// Captures one monitor. An HDR monitor is read through Desktop Duplication in FP16 (scRGB)
/// and scaled by its SDR white level; an ordinary monitor is captured with GDI.
static unsafe class Capture
{
    public static string LastInfo = "";
    /// Not null when HDR capture failed and the colors may be wrong.
    public static string LastError;

    public static Bitmap Take(Screen screen)
    {
        LastError = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var hdr = TryHdr(screen);
                LastError = null;
                if (hdr != null) return hdr;
                break; // the monitor has no HDR
            }
            catch (Exception ex) { LastError = ex.Message; DropDevice(); } // the device may be stale (sleep, driver update)
        }
        if (LastError == null) LastInfo = "SDR";
        return Gdi(screen);
    }

    /// All monitors in one picture, each with its own correct colors. Places without a monitor are black.
    public static Bitmap TakeAll()
    {
        var all = Screen.AllScreens; var r = all.Select(s => s.Bounds).Aggregate(Rectangle.Union); string error = null;
        var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(bmp); g.Clear(Color.Black); g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        foreach (var s in all)
        {
            using var one = Take(s); error ??= LastError;
            g.DrawImage(one, new Rectangle(s.Bounds.X - r.X, s.Bounds.Y - r.Y, one.Width, one.Height), 0, 0, one.Width, one.Height, GraphicsUnit.Pixel);
        }
        LastError = error; return bmp;
    }

    public static Bitmap Gdi(Screen screen)
    {
        var b = screen.Bounds;
        var bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
        var d = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        for (int y = 0; y < d.Height; y++)
        {
            uint* p = (uint*)(d.Scan0 + y * d.Stride);
            for (int x = 0; x < d.Width; x++) p[x] |= 0xFF000000;
        }
        bmp.UnlockBits(d);
        return bmp;
    }

    // ---------- DXGI / D3D11 ----------
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        IntPtr levels, uint numLevels, uint sdk, out IntPtr device, out int level, out IntPtr context);

    static Guid IID_Factory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    static Guid IID_Output6 = new("068346e8-aaec-4b84-add7-137f513f77a1");
    static Guid IID_Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    const int FP16 = 10, ColorSpaceHdr10 = 12;
    const int WaitTimeout = unchecked((int)0x887A0027);

    [StructLayout(LayoutKind.Sequential)]
    struct OutputDesc1
    {
        public fixed char Name[32];
        public int L, T, R, B;
        public int Attached;
        public int Rotation;
        public IntPtr Monitor;
        public uint BitsPerColor;
        public int ColorSpace;
        public fixed float Rest[11];
    }
    [StructLayout(LayoutKind.Sequential)]
    struct FrameInfo
    {
        public long LastPresent, LastMouse;
        public uint Accumulated;
        public int Coalesced, Protected;
        public int PtrX, PtrY, PtrVisible;
        public uint MetaSize, ShapeSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TexDesc
    {
        public uint Width, Height, Mips, Array;
        public int Format;
        public uint SampleCount, SampleQuality;
        public int Usage;
        public uint Bind, Cpu, Misc;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Mapped { public IntPtr Data; public uint RowPitch, DepthPitch; }

    static void* Fn(IntPtr o, int slot) => (*(void***)o)[slot];
    static void Check(int hr, string what)
    {
        if (hr < 0) throw new InvalidOperationException($"{what}: 0x{hr:X8}");
    }
    static void Release(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

    /// null: the monitor has no HDR; an exception: it has HDR but the capture failed.
    static Bitmap TryHdr(Screen screen)
    {
        IntPtr factory = default, adapter = default, output = default;
        Check(CreateDXGIFactory1(ref IID_Factory1, out factory), "CreateDXGIFactory1");
        try
        {
            for (uint a = 0; ; a++)
            {
                Release(ref adapter);
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, out IntPtr, int>)Fn(factory, 12))(factory, a, out adapter) < 0) return null;
                for (uint o = 0; ; o++)
                {
                    Release(ref output);
                    if (((delegate* unmanaged[Stdcall]<IntPtr, uint, out IntPtr, int>)Fn(adapter, 7))(adapter, o, out output) < 0) break;
                    if (Marshal.QueryInterface(output, ref IID_Output6, out IntPtr out6) < 0) continue;
                    try
                    {
                        OutputDesc1 d;
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, void*, int>)Fn(out6, 27))(out6, &d), "GetDesc1");
                        if (new string(d.Name) != screen.DeviceName) continue;
                        if (d.ColorSpace != ColorSpaceHdr10) return null;
                        if (d.Rotation > 1) throw new InvalidOperationException(L.T("a rotated HDR monitor is not supported", "повёрнутый HDR-монитор не поддерживается"));
                        return Duplicate(adapter, out6, screen);
                    }
                    finally { Marshal.Release(out6); }
                }
            }
        }
        finally { Release(ref output); Release(ref adapter); Release(ref factory); }
    }

    // Creating the device takes about 200 ms, so it is kept between captures.
    static IntPtr dev, ctx; static string devScreen;
    static void DropDevice() { Release(ref ctx); Release(ref dev); devScreen = null; }

    static Bitmap Duplicate(IntPtr adapter, IntPtr out6, Screen screen)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        IntPtr dup = default, staging = default;
        try
        {
            if (dev == IntPtr.Zero || devScreen != screen.DeviceName)
            {
                DropDevice();
                Check(D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out _, out ctx), "D3D11CreateDevice");
                devScreen = screen.DeviceName;
            }
            long tDev = sw.ElapsedMilliseconds;
            int fmt = FP16;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, int*, out IntPtr, int>)Fn(out6, 26))(out6, dev, 0, 1, &fmt, out dup), "DuplicateOutput1");

            long tDup = sw.ElapsedMilliseconds;
            for (int i = 0; i < 20; i++)
            {
                FrameInfo info; IntPtr res = default;
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, void*, IntPtr*, int>)Fn(dup, 8))(dup, 100, &info, &res);
                if (hr == WaitTimeout) continue;
                Check(hr, "AcquireNextFrame");
                Bitmap bmp;
                try
                {
                    Check(Marshal.QueryInterface(res, ref IID_Texture2D, out IntPtr tex), "Texture2D");
                    try
                    {
                        TexDesc td;
                        ((delegate* unmanaged[Stdcall]<IntPtr, void*, void>)Fn(tex, 10))(tex, &td);
                        if (td.Format != FP16) throw new InvalidOperationException($"unexpected frame format {td.Format}");
                        if (staging == IntPtr.Zero)
                        {
                            var sd = td;
                            sd.Mips = 1; sd.Array = 1; sd.Usage = 3; sd.Bind = 0; sd.Cpu = 0x20000; sd.Misc = 0;
                            Check(((delegate* unmanaged[Stdcall]<IntPtr, void*, IntPtr, out IntPtr, int>)Fn(dev, 5))(dev, &sd, IntPtr.Zero, out staging), "CreateTexture2D");
                        }
                        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, staging, tex);
                        Mapped m;
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, void*, int>)Fn(ctx, 14))(ctx, staging, 0, 1, 0, &m), "Map");
                        try { bmp = Convert(m, (int)td.Width, (int)td.Height, SdrWhite.Nits(screen.DeviceName)); }
                        finally { ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, staging, 0); }
                    }
                    finally { Marshal.Release(tex); }
                }
                finally
                {
                    Marshal.Release(res);
                    ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(dup, 14))(dup);
                }
                if (bmp != null) { LastInfo += $"; device {tDev}, access {tDup - tDev}, frame {sw.ElapsedMilliseconds - tDup} ms"; return bmp; }
            }
            throw new InvalidOperationException(L.T("Windows returned no frame", "система не отдала кадр"));
        }
        finally { Release(ref staging); Release(ref dup); }
    }

    /// scRGB (1.0 = 80 nits) to sRGB, where SDR white becomes exactly 255. null: the frame is empty.
    static Bitmap Convert(Mapped m, int w, int h, float whiteNits)
    {
        LastInfo = $"HDR, SDR white {whiteNits:0} nits";
        float k = 80f / whiteNits;
        var lin = linear; var enc = encoded; // the same until the brightness setting changes
        if (tableFor != whiteNits) for (int i = 0; i < 65536; i++)
        {
            float v = U.Half((ushort)i) * k;
            if (!(v > 0)) v = 0;
            if (float.IsInfinity(v)) v = 10000;
            lin[i] = v;
            enc[i] = Encode(v);
        }
        tableFor = whiteNits;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        int any = 0;
        Parallel.For(0, h, y =>
        {
            ushort* s = (ushort*)(m.Data + (nint)y * (nint)m.RowPitch);
            byte* t = (byte*)(d.Scan0 + y * d.Stride);
            int seen = 0;
            for (int x = 0; x < w; x++, s += 4, t += 4)
            {
                seen |= s[0] | s[1] | s[2] | s[3];
                float r = lin[s[0]], g = lin[s[1]], b = lin[s[2]];
                float max = Math.Max(r, Math.Max(g, b));
                if (max <= 1.0f)
                {
                    t[0] = enc[s[2]]; t[1] = enc[s[1]]; t[2] = enc[s[0]];
                }
                else // brighter than white (HDR video): keep the hue
                {
                    t[0] = Encode(b / max); t[1] = Encode(g / max); t[2] = Encode(r / max);
                }
                t[3] = 255;
            }
            if (seen != 0) Volatile.Write(ref any, 1);
        });
        bmp.UnlockBits(d);
        if (any == 0) { bmp.Dispose(); return null; }
        return bmp;
    }

    static readonly float[] linear = new float[65536]; static readonly byte[] encoded = new byte[65536]; static float tableFor;
    static byte Encode(float v)
    {
        if (v >= 1) return 255;
        double e = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
        return (byte)(e * 255 + 0.5);
    }
}

/// SDR white level ("SDR content brightness" in the Windows HDR settings).
static unsafe class SdrWhite
{
    [StructLayout(LayoutKind.Sequential)] struct Luid { public uint Lo; public int Hi; }
    [StructLayout(LayoutKind.Sequential)]
    struct PathInfo // 72 bytes
    {
        public Luid SrcAdapter; public uint SrcId, SrcMode, SrcFlags;
        public Luid TgtAdapter; public uint TgtId, TgtMode; public fixed uint TgtRest[8];
        public uint Flags;
    }
    [StructLayout(LayoutKind.Sequential)] struct ModeInfo { public fixed uint Raw[16]; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public int Type; public uint Size; public Luid Adapter; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct SourceName { public Header H; public fixed char Name[32]; }
    [StructLayout(LayoutKind.Sequential)] struct White { public Header H; public uint Level; }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, void* p, ref uint nm, void* m, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(void* packet);

    public static float Nits(string deviceName)
    {
        Program.Check0(GetDisplayConfigBufferSizes(2, out uint np, out uint nm), "GetDisplayConfigBufferSizes");
        var paths = new PathInfo[np]; var modes = new ModeInfo[nm];
        fixed (PathInfo* p = paths) fixed (ModeInfo* m = modes)
        {
            Program.Check0(QueryDisplayConfig(2, ref np, p, ref nm, m, IntPtr.Zero), "QueryDisplayConfig");
            for (int i = 0; i < np; i++)
            {
                var sn = new SourceName { H = { Type = 1, Size = (uint)sizeof(SourceName), Adapter = p[i].SrcAdapter, Id = p[i].SrcId } };
                if (DisplayConfigGetDeviceInfo(&sn) != 0 || new string(sn.Name) != deviceName) continue;
                var w = new White { H = { Type = 11, Size = (uint)sizeof(White), Adapter = p[i].TgtAdapter, Id = p[i].TgtId } };
                Program.Check0(DisplayConfigGetDeviceInfo(&w), "SDR white level");
                if (w.Level > 0) return w.Level * 80f / 1000f;
            }
        }
        throw new InvalidOperationException(L.T("SDR white level not found", "не найден уровень белого SDR"));
    }
}

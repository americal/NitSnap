using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace NitSnap;

/// Where a finished screenshot goes: clipboard, file, history.
static class Output
{
    public const int Keep = 20;
    public static readonly string HistoryDir = Path.Combine(Program.DataDir, "history");

    public static bool Copy(IWin32Window owner, Bitmap bmp)
    {
        using var png = new MemoryStream();
        bmp.Save(png, ImageFormat.Png);
        var data = new DataObject();
        data.SetData(DataFormats.Bitmap, true, bmp);
        data.SetData("PNG", false, png);
        try { Clipboard.SetDataObject(data, true, 10, 100); return true; }
        catch (ExternalException ex)
        {
            Program.Log("clipboard: " + ex.Message);
            MessageBox.Show(owner, L.T("The clipboard is used by another program. Please try again.", "Буфер обмена занят другой программой. Попробуйте ещё раз."), L.T("Screenshot", "Скриншот"));
            return false;
        }
    }

    public static bool SaveAs(IWin32Window owner, Bitmap bmp)
    {
        var st = Program.Settings;
        try { Directory.CreateDirectory(st.SaveFolder); } catch { }
        using var dlg = new SaveFileDialog
        {
            InitialDirectory = st.SaveFolder, FileName = L.T("Screenshot", "Снимок") + $" {DateTime.Now:yyyy-MM-dd HH-mm-ss}",
            Filter = "PNG|*.png|JPEG|*.jpg", DefaultExt = "png", AddExtension = true
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
        try
        {
            if (Path.GetExtension(dlg.FileName).ToLowerInvariant() is ".jpg" or ".jpeg")
            {
                using var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                bmp.Save(dlg.FileName, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), ep);
            }
            else bmp.Save(dlg.FileName, ImageFormat.Png);
        }
        catch (Exception ex) { MessageBox.Show(owner, L.T("Could not save: ", "Не удалось сохранить: ") + ex.Message, L.T("Screenshot", "Скриншот")); return false; }
        st.SaveFolder = Path.GetDirectoryName(dlg.FileName); st.Save();
        return true;
    }

    public static string[] History()
    {
        try { return Directory.GetFiles(HistoryDir, "*.png").OrderByDescending(f => f).ToArray(); } catch { return Array.Empty<string>(); }
    }
    public static void Remember(Bitmap bmp)
    {
        if (!Program.Settings.KeepHistory || SelfTest.Active) return;
        try
        {
            Directory.CreateDirectory(HistoryDir);
            bmp.Save(Path.Combine(HistoryDir, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.png"), ImageFormat.Png);
            foreach (var old in History().Skip(Keep)) File.Delete(old);
        }
        catch (Exception ex) { Program.Log("history: " + ex.Message); }
    }
    public static Bitmap Load(string file)
    {
        using var ms = new MemoryStream(File.ReadAllBytes(file)); using var b = new Bitmap(ms);
        return b.Clone(new Rectangle(Point.Empty, b.Size), PixelFormat.Format24bppRgb);
    }
}

/// Text recognition through NitSnap.Ocr.exe (the engine built into Windows, offline).
static class Ocr
{
    public static async Task<string> Read(Bitmap src)
    {
        // Small screen text is recognized much better when enlarged.
        int k = Math.Max(src.Width, src.Height) * 2 <= 5000 ? 2 : 1, m = 20;
        using var ms = new MemoryStream();
        using (var big = new Bitmap(src.Width * k + 2 * m, src.Height * k + 2 * m, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(big))
            {
                g.Clear(src.GetPixel(0, 0)); g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(m, m, src.Width * k, src.Height * k), new Rectangle(Point.Empty, src.Size), GraphicsUnit.Pixel);
            }
            big.Save(ms, ImageFormat.Png);
        }
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "NitSnap.Ocr.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        });
        var text = p.StandardOutput.ReadToEndAsync(); var err = p.StandardError.ReadToEndAsync();
        var send = Task.Run(() => { var i = p.StandardInput.BaseStream; ms.WriteTo(i); i.Close(); });
        var all = Task.WhenAll(send, text, err);
        if (await Task.WhenAny(all, Task.Delay(20000)) != all)
        {
            try { p.Kill(); } catch (InvalidOperationException) { }
            throw new TimeoutException(L.T("text recognition did not answer in 20 seconds", "распознавание не ответило за 20 секунд"));
        }
        await all;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException(err.Result);
        return text.Result.Trim();
    }
}

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NitSnap;

/// Where a finished screenshot goes: clipboard, file, history.
static class Output
{
    public const int Keep = 20;
    public static readonly string HistoryDir = Path.Combine(Program.DataDir, "history");

    static MemoryStream Png(Bitmap b) { var m = new MemoryStream(); b.Save(m, ImageFormat.Png); return m; }
    public static bool Copy(IWin32Window owner, Bitmap bmp) { using var png = Png(bmp); return Copy(owner, bmp, png); }
    static bool Copy(IWin32Window owner, Bitmap bmp, MemoryStream png)
    {
        var data = new DataObject();
        data.SetData(DataFormats.Bitmap, true, bmp);
        data.SetData("PNG", false, png);
        while (true)
        {
            try { Clipboard.SetDataObject(data, true, 10, 100); return true; }
            catch (ExternalException ex)
            {
                Program.Log("clipboard: " + ex.Message);
                var again = L.T("The clipboard is used by another program. Try again?", "Буфер обмена занят другой программой. Попробовать ещё раз?");
                if (MessageBox.Show(owner, again, "NitSnap", MessageBoxButtons.RetryCancel) != DialogResult.Retry) return false;
            }
        }
    }
    /// The picture is packed once for the clipboard and the history.
    public static void CopyAndRemember(Bitmap bmp)
    {
        using var png = Png(bmp); Copy(null, bmp, png); Remember(png);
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
    public static void Remember(Bitmap bmp) { if (!Program.Settings.KeepHistory || SelfTest.Active) return; using var png = Png(bmp); Remember(png); }
    static void Remember(MemoryStream png)
    {
        if (!Program.Settings.KeepHistory || SelfTest.Active) return;
        try
        {
            Directory.CreateDirectory(HistoryDir);
            using (var f = File.Create(Path.Combine(HistoryDir, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.png"))) png.WriteTo(f);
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

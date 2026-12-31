using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NitSnap;

/// Where a finished screenshot goes: clipboard, file, folder by dates, history.
static class Output
{
    public const int Keep = 20;
    public static readonly string HistoryDir = Path.Combine(Program.DataDir, "history");

    public static readonly (string Id, string Title)[] Formats = { ("png", "PNG"), ("jpg", "JPEG"), ("webp", "WebP"), ("bmp", "BMP"), ("tif", "TIFF") };
    static void Write(Bitmap b, string file, string format)
    {
        switch (format)
        {
            case "jpg":
                using (var ep = new EncoderParameters(1))
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                    b.Save(file, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), ep);
                }
                break;
            case "webp":
                var d = b.LockBits(new Rectangle(Point.Empty, b.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var px = new int[b.Width * b.Height];
                try { Marshal.Copy(d.Scan0, px, 0, px.Length); } finally { b.UnlockBits(d); }
                File.WriteAllBytes(file, WebP.Encode((uint[])(object)px, b.Width, b.Height)); break;
            case "bmp": b.Save(file, ImageFormat.Bmp); break;
            case "tif": b.Save(file, ImageFormat.Tiff); break;
            default: b.Save(file, ImageFormat.Png); break;
        }
    }

    public static MemoryStream Png(Bitmap b) { var m = new MemoryStream(); b.Save(m, ImageFormat.Png); return m; }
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
    /// The picture is packed once for the clipboard, the history and the folder. Returns whether it was copied and the file, if there is one.
    public static (bool Copied, string File) Finish(Bitmap bmp, bool copy, MemoryStream ready = null)
    {
        using var png = ready ?? Png(bmp); bool copied = copy && Copy(null, bmp, png); Remember(png); return (copied, AutoSave(bmp, png));
    }

    /// Set when the folder could not be written.
    public static string SaveError;
    /// Puts the picture into the folder of the day, for example NitSnap\2027-01-31\NitSnap 14-05-59.png
    static string AutoSave(Bitmap bmp, MemoryStream png)
    {
        SaveError = null; var st = Program.Settings; if (!st.AutoSave || SelfTest.Active) return null;
        try { return SaveTo(st.Folder, st.Format, bmp, png); }
        catch (Exception ex) { SaveError = ex.Message; Program.Log("autosave: " + ex); return null; }
    }
    internal static string SaveTo(string folder, string format, Bitmap bmp, MemoryStream png)
    {
        var now = DateTime.Now; var dir = Path.Combine(folder, now.ToString("yyyy-MM-dd")); Directory.CreateDirectory(dir);
        string name = $"NitSnap {now:HH-mm-ss}", file = Path.Combine(dir, name + "." + format); for (int i = 2; File.Exists(file); i++) file = Path.Combine(dir, $"{name} ({i}).{format}");
        if (format == "png") { using var f = File.Create(file); png.WriteTo(f); } else Write(bmp, file, format);
        return file;
    }

    public static bool SaveAs(IWin32Window owner, Bitmap bmp)
    {
        var st = Program.Settings;
        string folder = st.SaveFolder == "" ? st.Folder : st.SaveFolder, first = st.SaveFormat == "" ? st.Format : st.SaveFormat;
        try { Directory.CreateDirectory(folder); } catch { }
        using var dlg = new SaveFileDialog
        {
            InitialDirectory = folder, FileName = L.T("Screenshot", "Снимок") + $" {DateTime.Now:yyyy-MM-dd HH-mm-ss}",
            Filter = string.Join("|", Formats.Select(f => $"{f.Title} (*.{f.Id})|*.{f.Id}")), FilterIndex = 1 + Math.Max(0, Array.FindIndex(Formats, f => f.Id == first)), AddExtension = true
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
        // The extension typed by hand decides, then the list.
        string ext = Path.GetExtension(dlg.FileName).TrimStart('.').ToLowerInvariant() switch { "jpeg" => "jpg", "tiff" => "tif", var x => x }, format = Formats.Any(f => f.Id == ext) ? ext : Formats[dlg.FilterIndex - 1].Id;
        try { Write(bmp, dlg.FileName, format); }
        catch (Exception ex) { MessageBox.Show(owner, L.T("Could not save: ", "Не удалось сохранить: ") + ex.Message, L.T("Screenshot", "Скриншот")); return false; }
        st.SaveFolder = Path.GetDirectoryName(dlg.FileName); st.SaveFormat = format; st.Save();
        return true;
    }
    /// Opens the folder with the file selected.
    public static void Show(string file) { try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{file}\""); } catch (Exception ex) { Program.Log("open: " + ex.Message); } }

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

// Text recognition with the engine built into Windows. PNG comes in through stdin, text goes out through stdout (UTF-8).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using System.Text;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

static class P
{
    static int Main()
    {
        try
        {
            var ms = new MemoryStream();
            Console.OpenStandardInput().CopyTo(ms);
            var ras = new InMemoryRandomAccessStream();
            var dw = new DataWriter(ras.GetOutputStreamAt(0)); dw.WriteBytes(ms.ToArray()); Wait(dw.StoreAsync()); dw.DetachStream();
            ras.Seek(0);
            var dec = Wait(BitmapDecoder.CreateAsync(ras));
            var bmp = Wait(dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied));
            var ru = Read(bmp, "ru"); var en = Read(bmp, "en-US");
            if (ru == null && en == null)
            {
                // Neither language is installed: use whatever recognition language Windows has.
                var any = OcrEngine.TryCreateFromUserProfileLanguages();
                if (any == null) throw new Exception("Windows has no text recognition languages installed");
                en = Wait(any.RecognizeAsync(bmp));
            }
            string text = ru == null ? Plain(en) : en == null ? Plain(ru) : Merge(ru, en);
            var o = Console.OpenStandardOutput(); var b = new UTF8Encoding(false).GetBytes(text); o.Write(b, 0, b.Length); o.Flush();
            return 0;
        }
        catch (Exception ex)
        {
            var b = new UTF8Encoding(false).GetBytes((ex.InnerException ?? ex).Message); Console.OpenStandardError().Write(b, 0, b.Length);
            return 1;
        }
    }
    static T Wait<T>(IAsyncOperation<T> o)
    {
        while (o.Status == AsyncStatus.Started) System.Threading.Thread.Sleep(5);
        return o.GetResults(); // throws if the operation failed
    }
    static OcrResult Read(SoftwareBitmap b, string lang)
    {
        var e = OcrEngine.TryCreateFromLanguage(new Language(lang));
        return e == null ? null : Wait(e.RecognizeAsync(b));
    }
    static string Plain(OcrResult r) { return string.Join("\r\n", r.Lines.Select(l => l.Text)); }
    static bool Cyr(string s) { return s.Any(c => c >= 0x400 && c < 0x530); }
    // Has letters with no Latin look-alike. Otherwise it may be an English word read as similar Russian letters.
    static bool RealCyr(string s) { return s.Any(c => c >= 0x400 && c < 0x530 && "АВЕКМНОРСТУХЗЬасекмнорстухп".IndexOf(c) < 0); }
    static bool Same(Rect a, Rect b)
    {
        double w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return w > 0 && h > 0 && w * h > 0.6 * Math.Min(a.Width * a.Height, b.Width * b.Height) && Math.Abs(a.Width - b.Width) < 0.35 * Math.Max(a.Width, b.Width);
    }
    // The Russian engine is the base; words without Cyrillic come from the English one, which reads Latin better.
    static string Merge(OcrResult ru, OcrResult en)
    {
        var words = en.Lines.SelectMany(l => l.Words).ToList();
        if (!ru.Lines.Any(l => Cyr(l.Text))) return Plain(en);
        return string.Join("\r\n", ru.Lines.Select(l => string.Join(" ", l.Words.Select(w =>
        {
            if (Cyr(w.Text) && RealCyr(l.Text)) return w.Text;
            var m = words.FirstOrDefault(x => Same(x.BoundingRect, w.BoundingRect));
            return m == null ? w.Text : m.Text;
        }))));
    }
}

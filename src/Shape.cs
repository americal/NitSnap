using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NitSnap;

enum Tool { None, Pencil, Line, Arrow, Rect, Marker, Text, Step, Blur, Eraser, Picker }

/// A drawn object. It never changes once it is in the list, so the undo history keeps lists only.
class Shape
{
    public Tool Tool; public Color Color; public float Width;
    public List<Point> P = new(); public string Text = "";
    public int Number;      // step number
    public Bitmap Patch;    // blurred part of the screenshot

    float StepR => 11 + Width * 1.5f;

    /// Strong blur: large averaged cells plus random noise, which makes it hard to guess the text from the cells.
    public void MakePatch(Bitmap shot)
    {
        var r = Rectangle.Intersect(Overlay.Norm(P[0], P[P.Count - 1]), new Rectangle(Point.Empty, shot.Size));
        Patch?.Dispose(); Patch = null;
        if (r.Width < 2 || r.Height < 2) return;
        const int cell = 16;
        int w = Math.Max(1, (r.Width + cell - 1) / cell), h = Math.Max(1, (r.Height + cell - 1) / cell);
        using var small = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var tile = new System.Drawing.Imaging.ImageAttributes(); tile.SetWrapMode(WrapMode.TileFlipXY);
        using (var g = Graphics.FromImage(small))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(shot, new Rectangle(0, 0, w, h), r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel, tile);
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = small.GetPixel(x, y); int n = U.Rnd.Next(-9, 10);
                small.SetPixel(x, y, Color.FromArgb(U.Clamp(c.R + n, 0, 255), U.Clamp(c.G + n, 0, 255), U.Clamp(c.B + n, 0, 255)));
            }
        Patch = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(Patch))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(small, new Rectangle(0, 0, r.Width, r.Height), 0, 0, w, h, GraphicsUnit.Pixel, tile);
        }
    }

    float Stroke => Tool == Tool.Marker ? Width * 4 + 8 : Width;
    Font MakeFont() => new("Segoe UI", 12 + Width * 3, FontStyle.Bold, GraphicsUnit.Pixel);

    public RectangleF TextBox(string text)
    {
        using var f = MakeFont();
        using var b = new Bitmap(1, 1);
        using var g = Graphics.FromImage(b);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var sf = new StringFormat(StringFormat.GenericTypographic); sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        var s = g.MeasureString(text == "" ? " " : text, f, PointF.Empty, sf);
        float line = f.GetHeight(g);
        return new RectangleF(P[0].X, P[0].Y, s.Width, Math.Max(s.Height, line * text.Split('\n').Length));
    }

    /// Does a circle of radius r around p touch this object?
    public bool Hit(Point p, float r)
    {
        if (Tool == Tool.Text) return RectangleF.Inflate(TextBox(Text), r, r).Contains(p);
        if (Tool == Tool.Blur) return Overlay.Norm(P[0], P[P.Count - 1]).Contains(p);
        if (Tool == Tool.Step) return Dist(p, P[0], P[0]) <= r + StepR;
        float lim = r + Stroke / 2;
        if (Tool == Tool.Rect)
        {
            Point a = P[0], c = P[P.Count - 1], b = new(c.X, a.Y), d = new(a.X, c.Y);
            return Dist(p, a, b) <= lim || Dist(p, b, c) <= lim || Dist(p, c, d) <= lim || Dist(p, d, a) <= lim;
        }
        if (P.Count == 1) return Dist(p, P[0], P[0]) <= lim;
        for (int i = 1; i < P.Count; i++) if (Dist(p, P[i - 1], P[i]) <= lim) return true;
        return false;
    }
    static double Dist(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy;
        double t = l == 0 ? 0 : U.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l, 0, 1);
        return Math.Sqrt(Math.Pow(p.X - a.X - t * dx, 2) + Math.Pow(p.Y - a.Y - t * dy, 2));
    }

    public void Draw(Graphics g, bool faded = false)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        Point a = P[0], b = P[P.Count - 1];
        var col = Color.FromArgb(Tool == Tool.Marker ? (faded ? 35 : 100) : (faded ? 80 : 255), Color);
        float w = Stroke;
        using var br = new SolidBrush(col);
        using var pen = new Pen(col, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (Tool)
        {
            case Tool.Pencil:
            case Tool.Marker:
                if (P.Count > 1) g.DrawLines(pen, P.ToArray());
                else g.FillEllipse(br, a.X - w / 2, a.Y - w / 2, w, w);
                break;
            case Tool.Line: g.DrawLine(pen, a, b); break;
            case Tool.Arrow:
                double len = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
                if (len < 1) break;
                double ux = (b.X - a.X) / len, uy = (b.Y - a.Y) / len;
                double head = Math.Min(10 + Width * 3, len), half = head * 0.45;
                pen.EndCap = LineCap.Flat;
                g.DrawLine(pen, a, new PointF((float)(b.X - ux * head * 0.8), (float)(b.Y - uy * head * 0.8)));
                g.FillPolygon(br, new[] { new PointF(b.X, b.Y),
                    new PointF((float)(b.X - ux * head - uy * half), (float)(b.Y - uy * head + ux * half)),
                    new PointF((float)(b.X - ux * head + uy * half), (float)(b.Y - uy * head - ux * half)) });
                break;
            case Tool.Rect: g.DrawRectangle(pen, Overlay.Norm(a, b)); break;
            case Tool.Blur:
                var box = Overlay.Norm(a, b);
                if (Patch != null) g.DrawImage(Patch, new Rectangle(box.Location, Patch.Size), 0, 0, Patch.Width, Patch.Height, GraphicsUnit.Pixel);
                if (faded) using (var veil = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillRectangle(veil, box);
                break;
            case Tool.Step:
                float q = StepR;
                g.FillEllipse(br, a.X - q, a.Y - q, 2 * q, 2 * q);
                using (var rim = new Pen(Color.FromArgb(col.A, Color.White), 2)) g.DrawEllipse(rim, a.X - q, a.Y - q, 2 * q, 2 * q);
                using (var nf = new Font("Segoe UI", q * (Number > 9 ? 0.95f : 1.2f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (var nb = new SolidBrush(Color.FromArgb(col.A, 0.3 * Color.R + 0.59 * Color.G + 0.11 * Color.B > 170 ? Color.Black : Color.White)))
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(Number.ToString(), nf, nb, new RectangleF(a.X - 2 * q, a.Y - 2 * q, 4 * q, 4 * q), mid);
                break;
            case Tool.Text:
                using (var f = MakeFont()) g.DrawString(Text, f, br, a.X, a.Y, StringFormat.GenericTypographic);
                break;
        }
    }
}

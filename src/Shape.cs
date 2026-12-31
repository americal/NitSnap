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
    public Bitmap Blurred;  // the blurred screenshot, the frame shows a part of it

    float StepR => 11 + Width * 1.5f;

    float Stroke => Tool == Tool.Marker ? Width * 4 + 8 : Width;
    Font MakeFont() => new("Segoe UI", 12 + Width * 3, FontStyle.Bold, GraphicsUnit.Pixel);

    /// The largest area the object can cover on the screen.
    public Rectangle Area
    {
        get
        {
            if (Tool == Tool.Text) return Rectangle.Inflate(Rectangle.Ceiling(TextBox(Text)), 8 + (int)Width, 6);
            return Around(0);
        }
    }
    /// The area of the points from number "first" to the last one.
    public Rectangle Around(int first)
    {
        int l = int.MaxValue, t = l, r = int.MinValue, b = r;
        for (int i = first; i < P.Count; i++) { l = Math.Min(l, P[i].X); t = Math.Min(t, P[i].Y); r = Math.Max(r, P[i].X); b = Math.Max(b, P[i].Y); }
        int m = 4 + (int)(Tool switch { Tool.Pencil or Tool.Marker or Tool.Line or Tool.Rect => Stroke / 2, Tool.Step => StepR, Tool.Blur => 0, _ => 10 + Width * 3 });
        return Rectangle.FromLTRB(l - m, t - m, r + m, b + m);
    }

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

    /// "only" limits the work for long pencil lines: parts far from it are skipped.
    public void Draw(Graphics g, bool faded = false, Rectangle? only = null)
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
                if (P.Count > 1 && only is { } near) using (var path = Near(Rectangle.Inflate(near, (int)w + 4, (int)w + 4))) g.DrawPath(pen, path);
                else if (P.Count > 1) g.DrawLines(pen, P.ToArray());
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
                if (Blurred != null) { if (only is { } o) box.Intersect(o); if (box.Width > 0 && box.Height > 0) g.DrawImage(Blurred, box, box, GraphicsUnit.Pixel); }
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

    /// The pieces of the line that touch r.
    GraphicsPath Near(Rectangle r)
    {
        var path = new GraphicsPath(); int start = -1;
        for (int i = 1; i <= P.Count; i++)
        {
            bool touches = i < P.Count && Math.Max(P[i].X, P[i - 1].X) >= r.Left && Math.Min(P[i].X, P[i - 1].X) <= r.Right && Math.Max(P[i].Y, P[i - 1].Y) >= r.Top && Math.Min(P[i].Y, P[i - 1].Y) <= r.Bottom;
            if (touches) { if (start < 0) start = i - 1; continue; }
            if (start < 0) continue;
            path.StartFigure(); path.AddLines(P.GetRange(start, i - start).ToArray()); start = -1;
        }
        return path;
    }
}

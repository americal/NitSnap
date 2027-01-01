using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NitSnap;

enum Tool { None, Pencil, Line, Arrow, Rect, Marker, Text, Step, Blur, Eraser, Picker, Emoji, Spotlight }

/// A drawn object. It never changes once it is in the list, so the undo history keeps lists only.
class Shape
{
    public Tool Tool; public Color Color; public float Width; public Figure Kind;
    public List<Point> P = new(); public string Text = ""; // the text or the emoji
    public int Number;      // step number
    public Blurs Blurred;   // the blurred screenshot, the frame shows a part of it

    /// Step numbers and emoji stand around one point.
    public bool IsSpot => Tool is Tool.Step or Tool.Emoji;
    /// Blur and spotlight have neither a color nor a thickness.
    public bool Plain => Tool is Tool.Blur or Tool.Spotlight;
    (float From, float Each) Spot => Tool == Tool.Emoji ? (12, 4) : (11, 1.5f);
    float Radius => Spot.From + Width * Spot.Each;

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
        int m = 4 + (int)(Tool switch { Tool.Pencil or Tool.Marker or Tool.Line or Tool.Rect => Stroke / 2, Tool.Step or Tool.Emoji => Radius, Tool.Blur or Tool.Spotlight => 0, _ => 10 + Width * 3 });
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

    public Shape Clone() { var s = (Shape)MemberwiseClone(); s.P = new(P); return s; }
    public bool IsLine => Tool is Tool.Line or Tool.Arrow;
    /// The object itself, without the thickness of its lines.
    public Rectangle Box
    {
        get
        {
            if (Tool == Tool.Text) return Rectangle.Ceiling(TextBox(Text));
            int l = P.Min(p => p.X), t = P.Min(p => p.Y), q = IsSpot ? (int)Radius : 0;
            return Rectangle.FromLTRB(l - q, t - q, P.Max(p => p.X) + q, P.Max(p => p.Y) + q);
        }
    }
    /// How far the frame around the object stands from Box.
    public int Rim => 5 + (Tool is Tool.Pencil or Tool.Marker or Tool.Rect ? (int)(Stroke / 2) : 0);

    public void Carry(Shape from, int dx, int dy) { for (int i = 0; i < P.Count; i++) P[i] = new(from.P[i].X + dx, from.P[i].Y + dy); }
    /// Pulls an end of a line (0 or 1), or a corner or a side of the frame (0 is the top left corner, then clockwise).
    /// "even" keeps the proportions, or the angle of a line.
    public void Pull(Shape from, int id, int dx, int dy, bool even)
    {
        if (IsLine) { var p = new Point(from.P[id].X + dx, from.P[id].Y + dy); P[id] = even ? Overlay.Snap(P[1 - id], p, Tool) : p; return; }
        bool left = id is 0 or 6 or 7, right = id is 2 or 3 or 4, top = id is 0 or 1 or 2, low = id is 4 or 5 or 6;
        double w = from.Box.Width, h = from.Box.Height, ax = left ? -dx : right ? dx : 0, ay = top ? -dy : low ? dy : 0, both = 1 + (ax * w + ay * h) / Math.Max(1, w * w + h * h);
        var b = from.Box;
        if (IsSpot) { Width = (float)((U.Clamp(from.Radius * (1 + (both - 1) * 2), 8, Tool == Tool.Emoji ? 300 : 200) - Spot.From) / Spot.Each); return; } // the center stays
        if (Tool == Tool.Text)
        {
            Width = (float)((U.Clamp((12 + from.Width * 3) * both, 10, 400) - 12) / 3); var now = TextBox(Text);
            P[0] = new(left ? (int)(b.Right - now.Width) : b.Left, top ? (int)(b.Bottom - now.Height) : b.Top); return;
        }
        double kx = w > 0 ? Math.Max(w + ax, Math.Min(w, 4)) / w : 1, ky = h > 0 ? Math.Max(h + ay, Math.Min(h, 4)) / h : 1;
        if (even && (left || right) && (top || low)) kx = ky = Math.Max(both, 4 / Math.Max(4, Math.Min(w, h)));
        double x = left ? b.Right - w * kx : b.Left, y = top ? b.Bottom - h * ky : b.Top;
        for (int i = 0; i < P.Count; i++) P[i] = new((int)Math.Round(x + (from.P[i].X - b.Left) * kx), (int)Math.Round(y + (from.P[i].Y - b.Top) * ky));
    }

    /// Does a circle of radius r around p touch this object?
    public bool Hit(Point p, float r)
    {
        if (Tool == Tool.Text) return RectangleF.Inflate(TextBox(Text), r, r).Contains(p);
        if (Tool == Tool.Blur) return Overlay.Norm(P[0], P[P.Count - 1]).Contains(p);
        if (IsSpot) return Dist(p, P[0], P[0]) <= r + Radius;
        float lim = r + (Plain ? 1 : Stroke / 2);
        if (Tool is Tool.Rect or Tool.Spotlight)
        {
            var o = Corners(); for (int i = 0; i < o.Length; i++) if (Dist(p, o[i], o[(i + 1) % o.Length]) <= lim) return true;
            return false;
        }
        if (P.Count == 1) return Dist(p, P[0], P[0]) <= lim;
        for (int i = 1; i < P.Count; i++) if (Dist(p, P[i - 1], P[i]) <= lim) return true;
        return false;
    }
    PointF[] Corners() { var b = Overlay.Norm(P[0], P[P.Count - 1]); return Figures.Outline(Kind, b.X, b.Y, b.Width, b.Height, Tool == Tool.Spotlight ? 16 : 40).Select(p => new PointF(p.X, p.Y)).ToArray(); }
    /// The bright place of a spotlight: the box and the radius of its corners.
    public (Rectangle Box, float X, float Y) Bright
    {
        get { var b = Overlay.Norm(P[0], P[P.Count - 1]); float q = Math.Min(Math.Min(b.Width, b.Height) * .25f, 16); return Kind == Figure.Ellipse ? (b, b.Width / 2f, b.Height / 2f) : (b, q, q); }
    }
    /// The darkness around spotlights covers the blurred places too.
    public void Shade(Graphics g, List<Shape> lights, Rectangle? only)
    {
        var box = Overlay.Norm(P[0], P[P.Count - 1]); if (only is { } o) box.Intersect(o); if (box.Width <= 0 || box.Height <= 0) return;
        using var veil = new SolidBrush(Color.FromArgb(125, 8, 10, 16)); using var path = new GraphicsPath();
        if (lights.Count == 1) { var was = g.Save(); g.SetClip(box, CombineMode.Intersect); path.AddRectangle(Rectangle.Inflate(Overlay.Norm(P[0], P[P.Count - 1]), 9, 9)); path.AddPolygon(lights[0].Corners()); g.FillPath(veil, path); g.Restore(was); return; } // with a smooth edge
        using var left = new Region(box); foreach (var l in lights) { path.Reset(); path.AddPolygon(l.Corners()); left.Exclude(path); }
        g.FillRegion(veil, left);
    }
    public void Edge(Graphics g, Pen pen) => g.DrawPolygon(pen, Corners());
    static double Dist(Point p, PointF a, PointF b)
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
            case Tool.Rect:
                if (Kind == Figure.Rect) g.DrawRectangle(pen, Overlay.Norm(a, b)); else if (Kind == Figure.Ellipse) g.DrawEllipse(pen, Overlay.Norm(a, b)); else g.DrawPolygon(pen, Corners());
                break;
            case Tool.Blur:
                var box = Overlay.Norm(a, b);
                if (Blurred != null && box.Width > 0 && box.Height > 0) { var from = Blurred.For(box); if (only is { } o) box.Intersect(o); if (box.Width > 0 && box.Height > 0) g.DrawImage(from, box, box, GraphicsUnit.Pixel); }
                if (faded) using (var veil = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillRectangle(veil, box);
                break;
            case Tool.Spotlight: if (faded) using (var veil = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillPolygon(veil, Corners()); break; // the light itself is not drawn, see Overlay.Ground
            case Tool.Step:
                float q = Radius;
                g.FillEllipse(br, a.X - q, a.Y - q, 2 * q, 2 * q);
                using (var rim = new Pen(Color.FromArgb(col.A, Color.White), 2)) g.DrawEllipse(rim, a.X - q, a.Y - q, 2 * q, 2 * q);
                using (var nf = new Font("Segoe UI", q * (Number > 9 ? 0.95f : 1.2f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (var nb = new SolidBrush(Color.FromArgb(col.A, 0.3 * Color.R + 0.59 * Color.G + 0.11 * Color.B > 170 ? Color.Black : Color.White)))
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(Number.ToString(), nf, nb, new RectangleF(a.X - 2 * q, a.Y - 2 * q, 4 * q, 4 * q), mid);
                break;
            case Tool.Emoji: int e = (int)Radius; ColorText.Draw(g, Text, a.X - e, a.Y - e, 2 * e, faded ? .35f : 1); break;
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

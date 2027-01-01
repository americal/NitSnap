using System;
using System.Collections.Generic;
using System.Linq;

namespace NitSnap;

/// What the rectangle tool draws.
enum Figure { Rect, Round, Ellipse, Triangle, Diamond, Star }

/// The figures of the rectangle tool, shared by all versions of the program.
static class Figures
{
    public static readonly Figure[] All = (Figure[])Enum.GetValues(typeof(Figure));
    public static Figure Next(Figure f) => All[((int)f + 1) % All.Length];
    public static Figure Parse(string s) => Enum.TryParse(s, out Figure f) && All.Contains(f) ? f : Figure.Rect;
    public static string Name(Figure f) => f switch
    {
        Figure.Round => L.T("Rounded rectangle", "Скруглённый прямоугольник"), Figure.Ellipse => L.T("Ellipse", "Эллипс"), Figure.Triangle => L.T("Triangle", "Треугольник"),
        Figure.Diamond => L.T("Diamond", "Ромб"), Figure.Star => L.T("Star", "Звезда"), _ => L.T("Rectangle", "Прямоугольник")
    };

    /// The corners of the figure in a box; round lines are made of short straight ones. "most" limits the radius of rounded corners.
    public static List<(float X, float Y)> Outline(Figure f, float x, float y, float w, float h, float most = 40)
    {
        var p = new List<(float, float)>();
        void At(double a, double b) => p.Add(((float)(x + w * a), (float)(y + h * b)));
        switch (f)
        {
            case Figure.Ellipse: for (int i = 0; i < 64; i++) At(.5 + Math.Cos(i * Math.PI / 32) / 2, .5 + Math.Sin(i * Math.PI / 32) / 2); break;
            case Figure.Triangle: At(.5, 0); At(1, 1); At(0, 1); break;
            case Figure.Diamond: At(.5, 0); At(1, .5); At(.5, 1); At(0, .5); break;
            case Figure.Star:
                double side = Math.Cos(Math.PI / 10), low = 1 + Math.Cos(Math.PI / 5); // the star fills its box
                for (int i = 0; i < 10; i++) { double r = i % 2 == 0 ? 1 : .42, a = i * Math.PI / 5 - Math.PI / 2; At(.5 + r * Math.Cos(a) / side / 2, (1 + r * Math.Sin(a)) / low); }
                break;
            case Figure.Round:
                double q = Math.Min(Math.Min(w, h) * .25, most);
                for (int c = 0; c < 4; c++)
                    for (int i = 0; i <= 10; i++)
                    {
                        double a = Math.PI + (c + i / 10.0) * Math.PI / 2, cx = c is 1 or 2 ? w - q : q, cy = c is 2 or 3 ? h - q : q;
                        p.Add(((float)(x + cx + q * Math.Cos(a)), (float)(y + cy + q * Math.Sin(a))));
                    }
                break;
            default: At(0, 0); At(1, 0); At(1, 1); At(0, 1); break;
        }
        return p;
    }
}

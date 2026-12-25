using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

// Turns the model's short shape list into mouse strokes, for example
// "rect 300 450 600 800; line 280 450 450 280 620 450; circle 800 200 40; curve 100 900 300 880 500 900".
static class Sketch
{
    public const int MaxShapes = 40;
    public static List<Point[]> Parse(string text, double scaleX, double scaleY)
    {
        var strokes = new List<Point[]>();
        foreach (var raw in (text ?? "").Split(';'))
        {
            var parts = raw.Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;
            var n = parts.Skip(1).Select(p => double.Parse(p, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
            var kind = parts[0].ToLowerInvariant();
            if (n.Any(v => double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 100000))
                throw new FormatException("Bad coordinate");
            List<PointF> path;
            if (kind == "circle" && n.Length == 3)
                // The radius uses horizontal units for both directions, so a circle stays round on a wide screen.
                path = Oval(n[0] * scaleX, n[1] * scaleY, n[2] * scaleX, n[2] * scaleX);
            else if (n.Length < 4 || n.Length % 2 != 0)
                throw new FormatException("Bad shape");
            else
            {
                var p = Enumerable.Range(0, n.Length / 2)
                            .Select(i => new PointF((float)(n[2 * i] * scaleX), (float)(n[2 * i + 1] * scaleY))).ToList();
                if (kind == "line")
                    path = p;
                else if (kind == "curve")
                    path = Curve(p);
                else if (kind == "rect" && p.Count == 2)
                    path = new List<PointF> { p[0], new PointF(p[1].X, p[0].Y), p[1], new PointF(p[0].X, p[1].Y), p[0] };
                else if (kind == "oval" && p.Count == 2)
                    path = Oval((p[0].X + p[1].X) / 2, (p[0].Y + p[1].Y) / 2, Math.Abs(p[1].X - p[0].X) / 2,
                                Math.Abs(p[1].Y - p[0].Y) / 2);
                else
                    throw new FormatException("Unknown shape");
            }
            strokes.Add(path.Select(Point.Round).ToArray());
            if (strokes.Count > MaxShapes)
                throw new FormatException("Too many shapes");
        }
        if (strokes.Count == 0)
            throw new FormatException("Nothing to draw");
        return strokes;
    }
    public static Rectangle Box(List<Point[]> strokes)
    {
        var all = strokes.SelectMany(s => s).ToArray();
        return Rectangle.FromLTRB(all.Min(p => p.X), all.Min(p => p.Y), all.Max(p => p.X), all.Max(p => p.Y));
    }
    // Moves a drawing that would leave the sheet back onto it, and makes it smaller if it is too big. The model often
    // misjudges where a sheet ends.
    public static List<Point[]> Fit(List<Point[]> strokes, Rectangle sheet)
    {
        var box = Box(strokes);
        if (sheet.Contains(box))
            return strokes;
        int gap = Math.Max(4, Math.Min(sheet.Width, sheet.Height) / 30);
        var free = Rectangle.Inflate(sheet, -gap, -gap);
        double scale = Math.Min(1, Math.Min((double)free.Width / Math.Max(1, box.Width), (double)free.Height / Math.Max(1, box.Height)));
        double w = box.Width * scale, h = box.Height * scale;
        double left = Math.Max(free.Left, Math.Min(free.Right - w, box.Left + (box.Width - w) / 2));
        double top = Math.Max(free.Top, Math.Min(free.Bottom - h, box.Top + (box.Height - h) / 2));
        return strokes.Select(s => s.Select(p => new Point((int)Math.Round(left + (p.X - box.Left) * scale), (int)Math.Round(top + (p.Y - box.Top) * scale))).ToArray()).ToList();
    }
    static List<PointF> Oval(double cx, double cy, double rx, double ry)
    {
        var path = new List<PointF>();
        for (int i = 0; i <= 48; i++)
        {
            double a = 2 * Math.PI * i / 48 - Math.PI / 2;
            path.Add(new PointF((float)(cx + rx * Math.Cos(a)), (float)(cy + ry * Math.Sin(a))));
        }
        return path;
    }
    // A smooth line through every given point (Catmull-Rom).
    static List<PointF> Curve(List<PointF> p)
    {
        var path = new List<PointF> { p[0] };
        for (int i = 0; i + 1 < p.Count; i++)
        {
            PointF a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Count - 1, i + 2)];
            for (int k = 1; k <= 12; k++)
            {
                float t = k / 12f, u = t * t, v = u * t;
                path.Add(new PointF(.5f * (2 * b.X + (c.X - a.X) * t + (2 * a.X - 5 * b.X + 4 * c.X - d.X) * u + (3 * b.X - a.X - 3 * c.X + d.X) * v),
                                    .5f * (2 * b.Y + (c.Y - a.Y) * t + (2 * a.Y - 5 * b.Y + 4 * c.Y - d.Y) * u + (3 * b.Y - a.Y - 3 * c.Y + d.Y) * v)));
            }
        }
        return path;
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;

// Render the same ten-petal mark as the title bar at native taskbar sizes.
class MakeIcon
{
    static byte[] Tile(int size)
    {
        using (var b = new Bitmap(size, size, PixelFormat.Format32bppArgb)) using (
            var g = Graphics.FromImage(b)) using (var m = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(size / 2f, size / 2f);
            g.ScaleTransform(size / 36f, size / 36f);
            using (var path = new GraphicsPath())
            {
                path.AddArc(-18, -18, 18, 18, 180, 90);
                path.AddArc(0, -18, 18, 18, 270, 90);
                path.AddArc(0, 0, 18, 18, 0, 90);
                path.AddArc(-18, 0, 18, 18, 90, 90);
                path.CloseFigure();
                using (var bg = new LinearGradientBrush(new Point(-16, -16), new Point(16, 16),
                                                        Color.FromArgb(47, 39, 75), Color.FromArgb(21, 17, 31)))
                    g.FillPath(bg, path);
            }
            for (int i = 0; i < 10; i++)
            {
                using (var p = new GraphicsPath()) using (
                    var brush = new SolidBrush(Color.FromArgb(150 + 9 * i, 128 + 8 * i, 255)))
                {
                    p.AddBezier(-1, -3, -5, -8, -6, -12, -2, -15);
                    p.AddBezier(-2, -15, 0, -16, 2, -15, 2, -14);
                    p.AddBezier(2, -14, -1, -10, -1, -7, 2, -4);
                    p.CloseFigure();
                    g.FillPath(brush, p);
                }
                g.RotateTransform(36);
            }
            b.Save(m, ImageFormat.Png);
            return m.ToArray();
        }
    }
    static void Main()
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var tiles = new List<byte[]>();
        using (var w = new BinaryWriter(File.Create("Aster.ico")))
        {
            w.Write((short)0);
            w.Write((short)1);
            w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            foreach (int n in sizes)
            {
                var tile = Tile(n);
                tiles.Add(tile);
                w.Write((byte)n);
                w.Write((byte)n);
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)32);
                w.Write(tile.Length);
                w.Write(offset);
                offset += tile.Length;
            }
            foreach (var tile in tiles)
                w.Write(tile);
        }
    }
}

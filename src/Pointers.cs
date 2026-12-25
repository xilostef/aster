using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Pixels = System.Drawing.Rectangle;

// A see-through window over the whole primary screen. Clicks go through it, it never takes the focus, and Aster's own
// pictures do not contain it.
static class Overlay
{
    [DllImport("user32")]
    static extern int GetWindowLong(IntPtr w, int index);
    [DllImport("user32")]
    static extern int SetWindowLong(IntPtr w, int index, int value);
    [DllImport("user32")]
    static extern bool SetWindowDisplayAffinity(IntPtr w, uint affinity);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool SetProp(IntPtr w, string name, IntPtr value);
    public static Window Make(object content)
    {
        var layer = new Window { WindowStyle = WindowStyle.None,
                                 ResizeMode = ResizeMode.NoResize,
                                 AllowsTransparency = true,
                                 Background = Brushes.Transparent,
                                 Left = 0,
                                 Top = 0,
                                 Width = SystemParameters.PrimaryScreenWidth,
                                 Height = SystemParameters.PrimaryScreenHeight,
                                 Topmost = true,
                                 ShowInTaskbar = false,
                                 ShowActivated = false,
                                 Focusable = false,
                                 IsHitTestVisible = false,
                                 Content = content };
        layer.SourceInitialized += (o, e) =>
        {
            var h = new WindowInteropHelper(layer).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000);
            SetWindowDisplayAffinity(h, 0x11);
            // Otherwise Windows takes it for a full screen game and puts the taskbar behind other windows.
            SetProp(h, "NonRudeHWND", (IntPtr)1);
        };
        return layer;
    }
}

enum Seen { Nothing, There, Elsewhere, Typed, Window, Late }

// The marks of "Show me": circles, boxes and arrows with a note. Only the user acts.
sealed class Pointers
{
    [StructLayout(LayoutKind.Sequential)]
    struct Spot
    {
        public int x, y;
    }
    [DllImport("user32")]
    static extern bool GetCursorPos(out Spot p);
    [DllImport("user32")]
    static extern short GetAsyncKeyState(int key);
    Window layer;
    readonly Canvas canvas = new Canvas { IsHitTestVisible = false };
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
    Pixels[] spots = new Pixels[0];
    IntPtr window;
    DateTime until;
    bool down;
    DateTime typed;
    // How the marks ended.
    public event Action<Seen> Ended;
    public Pointers()
    {
        timer.Tick += (o, e) => Look();
    }
    public bool Visible
    {
        get {
            return layer != null && layer.IsVisible;
        }
    }
    internal IntPtr Handle
    {
        get {
            return new WindowInteropHelper(layer).Handle;
        }
    }
    // Where the notes are, for tests.
    internal List<Rect> Notes = new List<Rect>();
    public void Show(IList<Step> marks, IntPtr over, int seconds)
    {
        if (layer == null)
            layer = Overlay.Make(canvas);
        layer.Show();
        var source = PresentationSource.FromVisual(layer);
        var scale = source == null ? Matrix.Identity : source.CompositionTarget.TransformFromDevice;
        canvas.Children.Clear();
        Notes.Clear();
        spots = marks.Select(m => m.spot).ToArray();
        window = over;
        until = DateTime.Now.AddSeconds(seconds);
        down = GetAsyncKeyState(1) < 0;
        typed = DateTime.MinValue;
        var places = spots.Select(s => new Rect(scale.Transform(new Point(s.Left, s.Top)), scale.Transform(new Point(s.Right, s.Bottom)))).ToArray();
        for (int i = 0; i < marks.Count; i++)
            Draw(places[i], marks[i].shape, marks.Count > 1 ? (i + 1) + "  " + marks[i].arg : marks[i].arg, places);
        timer.Start();
    }
    internal void Save(string file)
    {
        var all = new System.Windows.Media.Imaging.RenderTargetBitmap((int)layer.Width, (int)layer.Height, 96, 96, PixelFormats.Pbgra32);
        var paper = new DrawingVisual();
        using (var d = paper.RenderOpen())
        {
            d.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, layer.Width, layer.Height));
            foreach (var s in spots)
                d.DrawRectangle(Brushes.LightSteelBlue, null, new Rect(s.X, s.Y, s.Width, s.Height));
        }
        all.Render(paper);
        all.Render(canvas);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(all));
        using (var to = System.IO.File.Create(file))
            png.Save(to);
    }
    public void Clear()
    {
        timer.Stop();
        spots = new Pixels[0];
        if (layer != null)
            layer.Hide();
    }
    public void Close()
    {
        timer.Stop();
        if (layer != null)
            layer.Close();
    }
    void Look()
    {
        Spot p;
        bool pressed = GetAsyncKeyState(1) < 0;
        bool click = pressed && !down;
        down = pressed;
        if (Typing())
            typed = DateTime.Now;
        var front = Desktop.GetForegroundWindow();
        var seen = click && GetCursorPos(out p) ? Where(p.x, p.y) : front != window && !Own(front) ? Seen.Window : typed != DateTime.MinValue && (DateTime.Now - typed).TotalSeconds > 3 ? Seen.Typed
                 : DateTime.Now > until ? Seen.Late : Seen.Nothing;
        if (seen == Seen.Nothing)
            return;
        // A click somewhere else may be a try. The marks stay until the screen has moved on.
        if (seen != Seen.Elsewhere)
            Clear();
        var h = Ended;
        if (h != null)
            h(seen);
    }
    // Only whether a letter, digit, Enter or Backspace is down, never which one.
    static bool Typing()
    {
        return Enumerable.Range(0x30, 0x2B).Concat(new[] { 0x08, 0x0D, 0x20 }).Any(k => GetAsyncKeyState(k) < 0);
    }
    // Aster's own window may come forward, for example to pause.
    static bool Own(IntPtr h)
    {
        return h == IntPtr.Zero || (Application.Current != null && Application.Current.Windows.Cast<Window>().Any(w => new WindowInteropHelper(w).Handle == h));
    }
    internal Seen Where(int x, int y)
    {
        return spots.Any(s => Pixels.Inflate(s, 6, 6).Contains(x, y)) ? Seen.There : Seen.Elsewhere;
    }
    static readonly Brush line = new SolidColorBrush(Color.FromRgb(191, 120, 255));
    void Draw(Rect place, string shape, string note, Rect[] all)
    {
        // A long entry in a circle would be an ellipse across half the window.
        if (shape == "circle" && (place.Width > 3 * place.Height || place.Height > 3 * place.Width))
            shape = "box";
        var around = place;
        around.Inflate(shape == "circle" ? Math.Max(8, place.Width * .2) : 6, shape == "circle" ? Math.Max(8, place.Height * .2) : 6);
        if (shape == "arrow")
            Arrow(place);
        else
            foreach (var width in new[] { 9.0, 3.5 })
            {
                var ring = shape == "circle" ? (Shape) new Ellipse() : new Rectangle { RadiusX = 9, RadiusY = 9 };
                ring.Width = around.Width;
                ring.Height = around.Height;
                ring.Stroke = line;
                ring.StrokeThickness = width;
                ring.Opacity = width > 5 ? .28 : 1;
                Canvas.SetLeft(ring, around.Left);
                Canvas.SetTop(ring, around.Top);
                canvas.Children.Add(ring);
            }
        if (string.IsNullOrWhiteSpace(note))
            return;
        var text = new Border { Background = new SolidColorBrush(Color.FromArgb(242, 27, 23, 38)), BorderBrush = line, BorderThickness = new Thickness(1.5),
                                CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 7, 12, 8), MaxWidth = 330,
                                Child = new TextBlock { Text = note, Foreground = Brushes.White, FontSize = 15, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Segoe UI") } };
        text.Measure(new Size(330, 400));
        var spot = Free(shape == "arrow" ? Rect.Union(place, Tail(place)) : around, text.DesiredSize, all);
        Notes.Add(spot);
        Canvas.SetLeft(text, spot.Left);
        Canvas.SetTop(text, spot.Top);
        canvas.Children.Add(text);
    }
    // Next to the mark, inside the screen, and not on another mark or note.
    Rect Free(Rect around, Size size, Rect[] all)
    {
        double w = layer.Width, h = layer.Height, middle = around.Left + around.Width / 2 - size.Width / 2, level = around.Top + around.Height / 2 - size.Height / 2;
        var tries = new[] { new Point(middle, around.Bottom + 10), new Point(middle, around.Top - size.Height - 10), new Point(around.Right + 12, level), new Point(around.Left - size.Width - 12, level),
                            new Point(middle, around.Bottom + 24 + size.Height), new Point(middle, around.Top - 2 * size.Height - 24) }
                        .Select(p => new Rect(new Point(Math.Max(10, Math.Min(w - size.Width - 10, p.X)), Math.Max(10, Math.Min(h - size.Height - 10, p.Y))), size)).ToArray();
        Func<Rect, int> covers = r => all.Concat(Notes).Concat(new[] { around }).Count(o => o.IntersectsWith(r));
        return tries.OrderBy(covers).First();
    }
    static Rect Tail(Rect place)
    {
        double x = place.Left + place.Width / 2;
        bool below = place.Top < 130;
        return below ? new Rect(x - 12, place.Bottom + 4, 24, 70) : new Rect(x - 12, place.Top - 74, 24, 70);
    }
    void Arrow(Rect place)
    {
        var t = Tail(place);
        bool below = t.Top > place.Top;
        double x = t.Left + t.Width / 2, tip = below ? t.Top : t.Bottom, end = below ? t.Bottom : t.Top, back = below ? tip + 18 : tip - 18;
        var shape = new Polyline { Stroke = line, StrokeThickness = 5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                                   Points = new PointCollection { new Point(x, end), new Point(x, tip), new Point(x - 12, back), new Point(x, tip), new Point(x + 12, back) } };
        canvas.Children.Add(shape);
    }
}

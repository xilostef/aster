using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

enum Look { Ready, Listening, Working, Paused, Needs }

// What the bar says. It hears the same events as the page, so both always tell the same story.
sealed class BarState
{
    // Written when the user stops a task. The bar says it shorter.
    public const string Halted = "Remaining steps cancelled. Previous input may have taken effect.";
    public bool Running, Paused, Capturing, Open, Speaking, Bad, Wake = true, Persona;
    public string Heard = "", Action = "", Doing = "", Why = "", Said = "", Output = "";
    // The approval that waits, as the page gets it.
    public object Ask;
    // 0 computer control, 1 view only, 2 show me.
    public int Mode;
    string note = "";
    bool noteBad;
    DateTime noteUntil;
    internal Func<DateTime> Now = () => DateTime.Now;
    static readonly HashSet<string> usual = new HashSet<string> { "Observing desktop", "Planning", "Thinking", "Reading the screen", "Acting on the desktop", "Watching the result", "Waiting for the screen", "Paused" };
    public void Take(string type, object data)
    {
        dynamic d = data;
        switch (type)
        {
        case "begin":
            Running = true;
            Paused = Bad = Capturing = false;
            Heard = Action = Why = Said = Output = note = "";
            Doing = "Starting";
            Ask = null;
            break;
        case "status":
            Doing = d.text;
            Paused = d.paused;
            // "Opening Spotify" or "Running a command" says more than the last action.
            if (!usual.Contains(Doing))
                Action = "";
            break;
        case "paused":
            Paused = d.on;
            Why = d.why;
            break;
        // The whole thought is only for the window. It is far too long for one line.
        case "action":
            Action = d;
            break;
        case "transcript":
            Heard = "";
            break;
        case "hearing":
            Heard = d ?? "";
            break;
        case "listening":
            Capturing = d;
            Heard = "";
            break;
        case "open":
            Open = d;
            Heard = "";
            break;
        case "ear":
            Speaking = d == "Speaking";
            break;
        case "log":
            Log((string)d.label, (string)d.msg);
            break;
        case "finish":
            Running = Paused = Capturing = false;
            Action = "";
            Ask = null;
            if (Said == "")
                Said = Output != "" ? Output : d == "Completed" ? "" : d;
            break;
        case "review":
            Ask = data;
            break;
        case "dismiss":
            Ask = null;
            break;
        case "toast":
            Tell((string)d.text, d.kind == "error", d.GetType().GetProperty("stay") != null && d.stay ? 60 : 8);
            break;
        case "error":
            Tell((string)d, true, 10);
            break;
        case "mode":
            Mode = d;
            break;
        }
    }
    void Log(string label, string msg)
    {
        if (!Running)
        {
            if (label == "Microphone" || label == "Audio" || label == "Wake unavailable")
                Tell(msg, true, 8);
        }
        else if (label == "Aster" || label == "Stopped")
        {
            Said = msg == Halted ? "Stopped" : msg;
            Bad = label == "Stopped" && msg != Halted;
            Action = "";
        }
        // A command that was typed with ">" has no other answer.
        else if (label == "Output")
            Output = msg;
    }
    void Tell(string text, bool bad, int seconds)
    {
        note = text ?? "";
        noteBad = bad;
        noteUntil = Now().AddSeconds(seconds);
    }
    public bool Noting
    {
        get {
            return note != "" && Now() < noteUntil;
        }
    }
    public Look Look
    {
        get {
            return Ask != null ? Look.Needs : Capturing || Heard != "" ? Look.Listening : Running && Paused ? Look.Paused : Running ? Look.Working : Look.Ready;
        }
    }
    // An answer or a message. It opens upwards when it does not fit into the line.
    public string Message
    {
        get {
            return Noting ? note : Running ? "" : Said;
        }
    }
    public bool Trouble
    {
        get {
            return Noting ? noteBad : !Running && Bad;
        }
    }
    public string Idle
    {
        get {
            return Open ? "Still listening. “That's all” ends it" : Wake ? "Say " + (Persona ? "“Jarvis”" : "“Hey Aster”") + " or type here" : "Press F9 to speak, or type here";
        }
    }
    public string Line
    {
        get {
            return Ask != null ? "Needs your approval" : Heard != "" ? "“" + Heard + "”" : Capturing ? "Listening…" : Noting ? note
                 : !Running && Said != "" ? Said : Rest;
        }
    }
    // What the line says while the message is in the panel.
    public string Rest
    {
        get {
            return !Running ? Idle : Paused ? (Why == "" ? "Paused" : "Paused. " + Why) : Action != "" ? Action : Doing;
        }
    }
    public void Clear()
    {
        Said = note = "";
        Bad = false;
    }
}

// The slim bar that stands in for the window: one line of text, a few buttons, and a panel above it for longer answers and
// approvals. It never takes the focus, except while the user types in it.
sealed class Bar
{
    public const double Wide = 500, High = 56;
    // Room around the visible part for the shadow.
    const double Edge = 14, Tall = 640;
    [DllImport("user32")]
    static extern int GetWindowLong(IntPtr w, int index);
    [DllImport("user32")]
    static extern int SetWindowLong(IntPtr w, int index, int value);
    [DllImport("user32")]
    static extern bool SetWindowDisplayAffinity(IntPtr w, uint affinity);
    [DllImport("user32")]
    static extern int GetMessagePos();
    readonly Window row = Make(High + 2 * Edge), panel = Make(Tall);
    readonly IntPtr rowHandle, panelHandle;
    readonly FrameworkElement body;
    readonly Border rowEdge, panelEdge;
    readonly Canvas star;
    readonly StackPanel wave, tools, rows, foot;
    readonly Grid sheet;
    readonly TextBlock line;
    readonly TextBox box;
    readonly ScrollViewer scroll;
    readonly Path pauseIcon;
    readonly Button mode, mic, pause, stop, open, hide;
    readonly RotateTransform turn = new RotateTransform();
    readonly DispatcherTimer refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    public readonly BarState State = new BarState();
    // Fewer moving parts, from the settings.
    public bool Still;
    // What was pressed: run, listen, pause, stop, quiet, mode, open, hide, allow, deny, copy, back, moved.
    public event Action<string, string> Pressed;
    // Where the user wants the bar, and where it is while it makes room for a click.
    Rect home = Rect.Empty, place = Rect.Empty;
    object shown;
    bool typing, turning;
    DateTime asked;
    static Window Make(double height)
    {
        return new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = null, Width = Wide + 2 * Edge, Height = height,
                            Topmost = true, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, UseLayoutRounding = true };
    }
    T Get<T>(string name) where T : class
    {
        return (T)body.FindName(name);
    }
    public Bar()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Bar.xaml"))
            body = (FrameworkElement)System.Windows.Markup.XamlReader.Load(stream);
        rowEdge = Get<Border>("RowEdge");
        panelEdge = Get<Border>("PanelEdge");
        star = Get<Canvas>("Star");
        wave = Get<StackPanel>("Wave");
        tools = Get<StackPanel>("Tools");
        rows = Get<StackPanel>("Rows");
        foot = Get<StackPanel>("Foot");
        sheet = Get<Grid>("Panel");
        line = Get<TextBlock>("Line");
        box = Get<TextBox>("Box");
        scroll = Get<ScrollViewer>("Scroll");
        pauseIcon = Get<Path>("PauseIcon");
        mode = Get<Button>("Mode");
        mic = Get<Button>("Mic");
        pause = Get<Button>("Pause");
        stop = Get<Button>("Stop");
        open = Get<Button>("Open");
        hide = Get<Button>("Hide");
        var both = (Grid)body;
        var strip = Get<Grid>("Row");
        both.Children.Clear();
        foreach (var pair in new[] { new { window = row, content = strip }, new { window = panel, content = sheet } })
        {
            pair.window.Resources = both.Resources;
            pair.window.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            pair.window.Content = pair.content;
        }
        rowHandle = Prepare(row);
        panelHandle = Prepare(panel);
        for (int i = 0; i < 10; i++)
            star.Children.Add(new Path { Data = Geometry.Parse("M15,13 Q9,6 14,1 Q17,0 18,2 Q14,7 18,12 Z"), Fill = new SolidColorBrush(Hue(248 + i * 4, .95, (74 + i * 1.45) / 100)), RenderTransform = new RotateTransform(i * 36, 16, 16) });
        star.RenderTransform = turn;
        for (int i = 0; i < 5; i++)
            wave.Children.Add(new Border { Width = 3.6, Height = 6, CornerRadius = new CornerRadius(1.8), Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center,
                                           Background = new LinearGradientBrush(Color.FromRgb(224, 212, 255), Color.FromRgb(140, 108, 255), 90) });
        mode.Click += (o, e) => Press("mode", State.Mode == 0 ? "2" : "0");
        mic.Click += (o, e) => Press("listen");
        pause.Click += (o, e) => Press("pause");
        stop.Click += (o, e) => Press(State.Running ? "stop" : "quiet");
        open.Click += (o, e) => Press("open");
        hide.Click += (o, e) => Press("hide");
        rowEdge.MouseLeftButtonDown += Grab;
        rowEdge.MouseMove += Drag;
        rowEdge.MouseLeftButtonUp += Drop;
        box.PreviewKeyDown += Key;
        row.Deactivated += (o, e) => EndTyping();
        refresh.Tick += (o, e) => Draw();
    }
    IntPtr Prepare(Window w)
    {
        var h = new WindowInteropHelper(w).EnsureHandle();
        SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000);
        // A click on a button must not take the focus away from the program that Aster works in.
        HwndSource.FromHwnd(h).AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg != 0x21 || typing)
                return IntPtr.Zero;
            handled = true;
            return (IntPtr)3;
        });
        return h;
    }
    static Color Hue(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        double r = h < 60 || h >= 300 ? c : h < 120 || h >= 240 ? x : 0, g = h < 60 || h >= 180 && h < 240 ? x : h < 180 ? c : 0, b = h < 120 ? 0 : h < 180 || h >= 300 ? x : c;
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
    static Brush Paint(string color)
    {
        return (Brush) new BrushConverter().ConvertFromString(color);
    }
    void Press(string what, string text = null)
    {
        var h = Pressed;
        if (h != null)
            h(what, text);
    }
    public bool Visible
    {
        get {
            return row.IsVisible;
        }
    }
    public bool PanelOpen
    {
        get {
            return panel.IsVisible;
        }
    }
    internal IntPtr Handle
    {
        get {
            return rowHandle;
        }
    }
    public bool Has(IntPtr h)
    {
        return h != IntPtr.Zero && (h == rowHandle || h == panelHandle);
    }
    // The user is busy with it, so it does not go away by itself.
    public bool Used
    {
        get {
            return typing || row.IsMouseOver || panel.IsMouseOver;
        }
    }
    public bool Exclude(bool on)
    {
        SetWindowDisplayAffinity(panelHandle, on ? 0x11u : 0);
        return SetWindowDisplayAffinity(rowHandle, on ? 0x11u : 0);
    }
    public void Take(string type, object data)
    {
        if (type == "level")
        {
            Level((double)data);
            return;
        }
        State.Take(type, data);
        Draw();
    }
    void Level(double loud)
    {
        if (!row.IsVisible || wave.Visibility != Visibility.Visible)
            return;
        for (int i = 0; i < 5; i++)
            ((Border)wave.Children[i]).Height = 5 + 21 * Math.Max(0, Math.Min(1, loud * (1.6 - Math.Abs(i - 2) * .32) + .06 * Math.Sin(Environment.TickCount / 110.0 + i * 1.7)));
    }
    public void Show()
    {
        if (row.IsVisible)
            return;
        Place(place.IsEmpty ? Home() : place);
        row.Show();
        refresh.Start();
        Draw();
    }
    public void Hide()
    {
        EndTyping();
        refresh.Stop();
        Turn(false);
        shown = null;
        panel.Hide();
        row.Hide();
    }
    public void Close()
    {
        refresh.Stop();
        panel.Close();
        row.Close();
    }
    // The place the user chose, if that screen is still there. Otherwise the middle of the lower edge.
    public void Settle(double? x, double? y)
    {
        home = Rect.Empty;
        if (x == null || y == null)
            return;
        var want = new Rect(x.Value, y.Value, Wide, High);
        var scale = Scale;
        if (System.Windows.Forms.Screen.AllScreens.Any(s => new Rect(s.WorkingArea.X / scale, s.WorkingArea.Y / scale, s.WorkingArea.Width / scale, s.WorkingArea.Height / scale).Contains(want)))
            home = want;
    }
    Rect Home()
    {
        var area = SystemParameters.WorkArea;
        return !home.IsEmpty ? home : new Rect(area.Left + (area.Width - Wide) / 2, area.Bottom - High - 16, Wide, High);
    }
    double Scale
    {
        get {
            return HwndSource.FromHwnd(rowHandle).CompositionTarget.TransformToDevice.M11;
        }
    }
    void Place(Rect at)
    {
        place = at;
        row.Left = at.Left - Edge;
        row.Top = at.Top - Edge;
        // The panel opens upwards, unless the bar is near the upper edge.
        bool up = at.Top + High / 2 > SystemParameters.VirtualScreenTop + SystemParameters.PrimaryScreenHeight / 2;
        sheet.VerticalAlignment = up ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        panel.Left = row.Left;
        panel.Top = up ? at.Top - Tall + 2 : at.Bottom - 8;
    }
    // Back to its usual place after a task.
    public void Return()
    {
        place = Rect.Empty;
        if (row.IsVisible)
            Place(Home());
    }
    // Makes room for an input at that place of the screen. False when it had to disappear, because the input is everywhere.
    public bool Avoid(System.Drawing.Rectangle pixels)
    {
        if (!row.IsVisible)
            return true;
        var s = Scale;
        var target = new Rect(pixels.X / s, pixels.Y / s, pixels.Width / s, pixels.Height / s);
        var to = Aside(place, target, SystemParameters.WorkArea);
        if (to.IsEmpty)
        {
            Hide();
            return false;
        }
        if (to != place)
            Place(to);
        return true;
    }
    internal static Rect Aside(Rect bar, Rect target, Rect area)
    {
        target.Inflate(20, 20);
        if (!bar.IntersectsWith(target))
            return bar;
        double low = area.Bottom - bar.Height - 16, high = area.Top + 16, left = area.Left + 20, right = area.Right - bar.Width - 20;
        bool below = bar.Top + bar.Height / 2 > area.Top + area.Height / 2;
        var tries = new[] { new Point(bar.Left, below ? high : low), new Point(left, bar.Top), new Point(right, bar.Top), new Point(left, below ? high : low), new Point(right, below ? high : low) };
        return tries.Select(p => new Rect(p, bar.Size)).Where(r => area.Contains(r) && !r.IntersectsWith(target)).DefaultIfEmpty(Rect.Empty).First();
    }
    void Turn(bool on)
    {
        on &= !Still;
        if (on == turning)
            return;
        turning = on;
        if (!on)
        {
            turn.BeginAnimation(RotateTransform.AngleProperty, null);
            return;
        }
        var round = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(6)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(round, 12);
        turn.BeginAnimation(RotateTransform.AngleProperty, round);
    }
    static double Width(TextBlock like, string text)
    {
        var probe = new TextBlock { Text = text, FontSize = like.FontSize, FontFamily = like.FontFamily };
        TextOptions.SetTextFormattingMode(probe, TextFormattingMode.Display);
        probe.Measure(new Size(double.PositiveInfinity, 100));
        return probe.DesiredSize.Width;
    }
    static Visibility If(bool yes)
    {
        return yes ? Visibility.Visible : Visibility.Collapsed;
    }
    void Draw()
    {
        if (!row.IsVisible)
            return;
        var s = State;
        var look = s.Look;
        star.Visibility = If(look != Look.Listening);
        wave.Visibility = If(look == Look.Listening);
        star.Opacity = look == Look.Paused ? .45 : 1;
        Turn(look == Look.Working);
        rowEdge.BorderBrush = Paint(look == Look.Needs ? "#C89247" : look == Look.Listening || s.Open ? "#8E6CFF" : "#3D3657");
        bool idle = !s.Running && !s.Capturing && s.Ask == null;
        mode.Visibility = If(!s.Capturing && s.Ask == null);
        mode.Content = s.Mode == 1 ? "View only" : "Show me";
        mode.ToolTip = s.Mode == 0 ? "Aster only points and never clicks or types" : s.Mode == 1 ? "Aster only answers questions about the screen. Click to let it work" : "Aster only points. Click to let it work";
        mode.Background = Paint(s.Mode == 0 ? "#00FFFFFF" : "#4A3A86");
        mode.BorderBrush = Paint(s.Mode == 0 ? "#34FFFFFF" : "#9A7CF5");
        mode.Foreground = Paint(s.Mode == 0 ? "#B9B6C6" : "#EDE7FF");
        System.Windows.Automation.AutomationProperties.SetItemStatus(mode, s.Mode == 0 ? "off" : "on");
        mic.Visibility = If(idle && !s.Speaking);
        mic.Background = Paint(s.Open ? "#4A3A86" : "#00FFFFFF");
        mic.Foreground = Paint(s.Open ? "#E6DCFF" : "#C9C6D6");
        mic.ToolTip = s.Open ? "Stop listening" : "Speak  ·  F9";
        System.Windows.Automation.AutomationProperties.SetName(mic, s.Open ? "Stop listening" : "Speak");
        pause.Visibility = If(s.Running && !s.Capturing && s.Ask == null);
        pause.ToolTip = s.Paused ? "Resume" : "Pause";
        System.Windows.Automation.AutomationProperties.SetName(pause, s.Paused ? "Resume" : "Pause");
        pause.Background = Paint(s.Paused ? "#4A3A86" : "#00FFFFFF");
        pauseIcon.Data = Geometry.Parse(s.Paused ? "M8,5 l11,7 l-11,7 Z" : "M8,5 v14 M16,5 v14");
        stop.Visibility = If(s.Running || s.Speaking);
        stop.ToolTip = s.Running ? "Stop  ·  F8" : "Stop speaking";
        open.Visibility = hide.Visibility = If(idle);
        if (s.Ask != null)
            EndTyping();
        line.Visibility = If(!typing);
        box.Visibility = If(typing);
        tools.Measure(new Size(double.PositiveInfinity, High));
        double room = Wide - 57 - tools.DesiredSize.Width;
        var text = One(s.Line);
        var message = s.Message;
        // Anything that does not fit, and everything while the user is typing, goes into the panel.
        bool large = s.Ask == null && message != "" && !s.Capturing && (typing || message.Contains("\n") || Width(line, message) > room);
        if (large && s.Heard == "")
            text = One(s.Rest);
        if (s.Heard != "" && Width(line, text) > room)
        {
            // The newest words count.
            var words = s.Heard.Split(' ');
            int from = 1;
            while (from < words.Length - 1 && Width(line, "“…" + string.Join(" ", words.Skip(from)) + "”") > room)
                from++;
            text = "“…" + string.Join(" ", words.Skip(from)) + "”";
        }
        line.Text = text;
        line.ToolTip = s.Running && Width(line, text) > room ? text : null;
        line.Foreground = Paint(look == Look.Needs ? "#FFCF96" : !large && s.Trouble && message != "" ? "#FFCF96" : idle && text == s.Idle ? "#A5A2B4" : "#F4F2FA");
        if (s.Ask != null)
            Review(s.Ask);
        else if (large)
            Long(message, s.Trouble);
        else if (panel.IsVisible)
        {
            shown = null;
            panel.Hide();
        }
    }
    static string One(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
    }
    void Begin(object what)
    {
        shown = what;
        rows.Children.Clear();
        foot.Children.Clear();
        scroll.ScrollToTop();
        panelEdge.BorderBrush = Paint(State.Ask != null ? "#C89247" : "#3D3657");
        if (!panel.IsVisible)
            panel.Show();
    }
    TextBlock Say(string text, double size, string color, Thickness margin)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = Paint(color), TextWrapping = TextWrapping.Wrap, Margin = margin, LineHeight = Math.Round(size * 1.45) };
    }
    Button Word(string text, Action press, bool main = false)
    {
        var b = new Button { Content = text, Style = (Style)panel.Resources["Word"] };
        if (main)
        {
            b.Background = Paint("#CEBEFF");
            b.Foreground = Paint("#201831");
            b.FontWeight = FontWeights.SemiBold;
        }
        b.Click += (o, e) => press();
        foot.Children.Add(b);
        return b;
    }
    void Long(string text, bool bad)
    {
        if (text.Equals(shown))
            return;
        Begin(text);
        rows.Children.Add(Say(text, 14.5, bad ? "#FFCF96" : "#F4F2FA", new Thickness(0, 0, 0, 2)));
        Word("Copy", () => Press("copy", text));
        Word("Close", () =>
        {
            State.Clear();
            Draw();
        });
    }
    // The same details as in the window: what, where, why, and the picture with the target.
    void Review(object ask)
    {
        if (ReferenceEquals(ask, shown))
            return;
        Begin(ask);
        dynamic d = ask;
        string title = d.action ?? d.proposal, detail = d.detail, image = d.image, hint = d.hint, heading = d.heading, yes = d.approve;
        string[][] facts = d.rows;
        rows.Children.Add(Say(heading ?? "Needs your approval", 12, "#FFCF96", new Thickness(0, 0, 0, 4)));
        rows.Children.Add(Say(title, 17, "#FFFFFF", new Thickness(0, 0, 0, 10)));
        if (facts != null)
        {
            var table = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            table.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var f in facts.Where(f => !string.IsNullOrEmpty(f[1])))
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var name = Say(f[0], 13, "#A5A2B4", new Thickness(0, 0, 16, 6));
                var value = Say(f[1], 13, "#F4F2FA", new Thickness(0, 0, 0, 6));
                if (f[0] == "Command")
                    value.FontFamily = new FontFamily("Cascadia Mono, Consolas");
                Grid.SetColumn(value, 1);
                Grid.SetRow(name, table.RowDefinitions.Count - 1);
                Grid.SetRow(value, table.RowDefinitions.Count - 1);
                table.Children.Add(name);
                table.Children.Add(value);
            }
            rows.Children.Add(table);
            rows.Children.Add(Say(hint ?? "Check the target and its consequences. Approving sends this one input; Aster asks again for the next sensitive step.", 12.5, "#A5A2B4", new Thickness(0, 0, 0, 8)));
        }
        else if (!string.IsNullOrEmpty(detail))
            rows.Children.Add(Say(detail, 13, "#D6D3E2", new Thickness(0, 0, 0, 8)));
        if (image != null)
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.StreamSource = new MemoryStream(Convert.FromBase64String(image));
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.EndInit();
            var view = new Image { Source = picture, Stretch = Stretch.Uniform, Cursor = Cursors.Hand, ToolTip = "Show it larger in the window" };
            view.MouseLeftButtonUp += (o, e) => Press("open");
            rows.Children.Add(view);
        }
        Word("Cancel task", () => Press("deny"));
        // It may open right where somebody is about to click.
        asked = DateTime.Now;
        var allow = Word(yes ?? "Approve once", () =>
        {
            if ((DateTime.Now - asked).TotalMilliseconds >= Lock)
                Press("allow");
        }, true);
        allow.IsEnabled = false;
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Lock) };
        wait.Tick += (o, e) =>
        {
            wait.Stop();
            allow.IsEnabled = true;
        };
        wait.Start();
    }
    public const int Lock = 700;
    // The bar is moved by its free parts. A click on the text without moving starts typing.
    Point? grabbed;
    Rect began;
    bool moved;
    Point Pointer()
    {
        // Where the mouse was at this event. When the PC is busy, it may already be somewhere else by now.
        int at = GetMessagePos();
        return new Point((short)at / Scale, (short)(at >> 16) / Scale);
    }
    void Grab(object sender, MouseButtonEventArgs e)
    {
        if (typing && box.IsMouseOver)
            return;
        grabbed = Pointer();
        began = place;
        moved = false;
        rowEdge.CaptureMouse();
        e.Handled = true;
    }
    void Drag(object sender, MouseEventArgs e)
    {
        if (grabbed == null)
            return;
        var by = Pointer() - grabbed.Value;
        if (!moved && by.Length < 5)
            return;
        moved = true;
        Place(new Rect(began.Left + by.X, began.Top + by.Y, Wide, High));
    }
    void Drop(object sender, MouseButtonEventArgs e)
    {
        if (grabbed == null)
            return;
        Drag(sender, e);
        grabbed = null;
        rowEdge.ReleaseMouseCapture();
        if (moved)
        {
            Settle(place.Left, place.Top);
            // Dropped half outside a screen: back to where it was seen last.
            if (home.IsEmpty)
                Settle(began.Left, began.Top);
            Place(Home());
            Press("moved", string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1}", place.Left, place.Top));
        }
        else if (State.Ask == null && !State.Capturing && e.GetPosition(tools).X < 0)
            Type();
    }
    // Only now may the bar have the keyboard.
    internal void Type()
    {
        if (typing)
            return;
        typing = true;
        SetWindowLong(rowHandle, -20, GetWindowLong(rowHandle, -20) & ~0x08000000);
        Draw();
        row.Activate();
        Desktop.SetForegroundWindow(rowHandle);
        box.Focus();
        box.CaretIndex = box.Text.Length;
    }
    // A sentence that is not finished stays for the next time.
    void EndTyping()
    {
        if (!typing)
            return;
        typing = false;
        SetWindowLong(rowHandle, -20, GetWindowLong(rowHandle, -20) | 0x08000000);
        Draw();
    }
    void Key(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter && e.Key != System.Windows.Input.Key.Escape)
            return;
        e.Handled = true;
        var text = box.Text.Trim();
        bool run = e.Key == System.Windows.Input.Key.Enter;
        if (run && text == "")
            return;
        if (run)
            box.Clear();
        EndTyping();
        // The program that was used before gets the keyboard back first, because the task is about that one.
        Press("back");
        if (run)
            Press("run", text);
    }
    // For tests: what is on the bar and in the panel, as a picture.
    internal void Save(string file)
    {
        var layers = new[] { panel.IsVisible ? panel : null, row }.Where(w => w != null).ToArray();
        double top = layers.Min(w => w.Top), height = layers.Max(w => w.Top + w.Height) - top;
        var all = new RenderTargetBitmap((int)(row.Width * 2), (int)(height * 2), 192, 192, PixelFormats.Pbgra32);
        var paper = new DrawingVisual();
        using (var d = paper.RenderOpen())
        {
            d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(88, 112, 150), Color.FromRgb(200, 208, 222), 60), null, new Rect(0, 0, row.Width, height));
            foreach (var w in layers)
                d.DrawRectangle(new VisualBrush(w) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w.Width, w.Height), AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, w.Top - top, w.Width, w.Height));
        }
        all.Render(paper);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(all));
        using (var to = File.Create(file))
            png.Save(to);
    }
    internal Button Named(string name)
    {
        return Get<Button>(name);
    }
    internal Button Answer(string text)
    {
        return foot.Children.OfType<Button>().FirstOrDefault(b => (string)b.Content == text);
    }
    // Free room between the panel and the bar, on the screen. Negative when they overlap.
    internal double Gap
    {
        get {
            var one = new Rect(panelEdge.PointToScreen(new Point(0, 0)), panelEdge.PointToScreen(new Point(panelEdge.ActualWidth, panelEdge.ActualHeight)));
            var two = new Rect(rowEdge.PointToScreen(new Point(0, 0)), rowEdge.PointToScreen(new Point(rowEdge.ActualWidth, rowEdge.ActualHeight)));
            return Math.Max(two.Top - one.Bottom, one.Top - two.Bottom);
        }
    }
    // In pixels of the screen.
    internal Rect Spot
    {
        get {
            return new Rect(rowEdge.PointToScreen(new Point(0, 0)), rowEdge.PointToScreen(new Point(rowEdge.ActualWidth, rowEdge.ActualHeight)));
        }
    }
    internal string Draft
    {
        get {
            return typing ? box.Text : null;
        }
    }
    internal string Text
    {
        get {
            return line.Text;
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

// Notification area icon. Aster keeps listening for its wake word while the window is closed to the tray.
sealed class Tray : IDisposable
{
    readonly NotifyIcon icon;
    readonly ToolStripMenuItem wake, jarvis, startup, status;
    sealed class Colors : ProfessionalColorTable
    {
        static readonly Color back = Color.FromArgb(32, 32, 38), hover = Color.FromArgb(52, 50, 64),
                              edge = Color.FromArgb(58, 58, 68);
        public override Color ToolStripDropDownBackground
        {
            get {
                return back;
            }
        }
        public override Color ImageMarginGradientBegin
        {
            get {
                return back;
            }
        }
        public override Color ImageMarginGradientMiddle
        {
            get {
                return back;
            }
        }
        public override Color ImageMarginGradientEnd
        {
            get {
                return back;
            }
        }
        public override Color MenuBorder
        {
            get {
                return edge;
            }
        }
        public override Color MenuItemBorder
        {
            get {
                return hover;
            }
        }
        public override Color MenuItemSelected
        {
            get {
                return hover;
            }
        }
        public override Color SeparatorDark
        {
            get {
                return edge;
            }
        }
        public override Color SeparatorLight
        {
            get {
                return back;
            }
        }
        public override Color CheckBackground
        {
            get {
                return Color.FromArgb(70, 58, 110);
            }
        }
        public override Color CheckSelectedBackground
        {
            get {
                return Color.FromArgb(84, 70, 130);
            }
        }
    }
    sealed class Renderer : ToolStripProfessionalRenderer
    {
        public Renderer() : base(new Colors())
        {
            RoundedEdges = false;
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Color.FromArgb(236, 234, 244) : Color.FromArgb(150, 148, 162);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            using (var pen = new Pen(Color.FromArgb(200, 184, 255), 2))
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(pen, new[] { new Point(r.Left + 3, r.Top + r.Height / 2),
                                                  new Point(r.Left + r.Width / 2 - 1, r.Bottom - 4),
                                                  new Point(r.Right - 3, r.Top + 4) });
            }
        }
    }
    public Tray(Action open, Action speak, Action stop, Action toggleWake, Action toggleJarvis, Action toggleStartup, Action quit)
    {
        var menu = new ContextMenuStrip { Renderer = new Renderer(), ShowImageMargin = true,
                                          Font = new Font("Segoe UI", 9.5f) };
        status = new ToolStripMenuItem("Ready") { Enabled = false };
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Open Aster", null, (o, e) => open()) { Font = new Font("Segoe UI", 9.5f,
                                                                                                    FontStyle.Bold) });
        menu.Items.Add(new ToolStripMenuItem("Speak a command\tF9", null, (o, e) => speak()));
        menu.Items.Add(new ToolStripMenuItem("Stop\tF8", null, (o, e) => stop()));
        menu.Items.Add(new ToolStripSeparator());
        wake = new ToolStripMenuItem("Listen for the wake phrase", null, (o, e) => toggleWake());
        jarvis = new ToolStripMenuItem("Jarvis mode", null, (o, e) => toggleJarvis());
        startup = new ToolStripMenuItem("Start with Windows", null, (o, e) => toggleStartup());
        menu.Items.Add(wake);
        menu.Items.Add(jarvis);
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quit Aster", null, (o, e) => quit()));
        icon = new NotifyIcon { Text = "Aster", ContextMenuStrip = menu, Visible = true };
        try
        {
            icon.Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        }
        catch
        {
            icon.Icon = SystemIcons.Application;
        }
        icon.MouseClick += (o, e) =>
        {
            if (e.Button == MouseButtons.Left)
                open();
        };
    }
    public void Update(bool listening, bool persona, string state)
    {
        wake.Checked = listening;
        wake.Text = "Listen for " + Phrases.Shown(persona);
        jarvis.Checked = persona;
        startup.Checked = Startup.Enabled;
        status.Text = state;
        var tip = "Aster · " + state;
        icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
    }
    public void Balloon(string title, string text)
    {
        icon.ShowBalloonTip(4000, title, text, ToolTipIcon.None);
    }
    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}

static class Startup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command
    {
        get {
            return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --background";
        }
    }
    public static bool Enabled
    {
        get {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                    return k != null && (k.GetValue("Aster") as string) == Command;
            }
            catch
            {
                return false;
            }
        }
    }
    public static void Set(bool on)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key))
        {
            if (on)
                k.SetValue("Aster", Command);
            else if (k.GetValue("Aster") != null)
                k.DeleteValue("Aster");
        }
        Diag.Write("Startup", on ? "Enabled" : "Disabled");
    }
}

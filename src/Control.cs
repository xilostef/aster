using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

// Per-step policy. Treat missing context as uncertain, never as authorization.
sealed class Probe
{
    public string name = "", role = "", context = "";
    public bool password, singleLine;
    // A control in Windows Settings that changes something when it is used.
    public bool changes;
    // A switch that is on now, and whether it belongs to the Windows Security app.
    public bool on, security;
}
static class Guard
{
    // Words that commit or destroy something whatever dialog they appear in.
    static readonly Regex commitment = new Regex(
        @"\b(delete|trash|remove|erase|discard|don'?t save|do not save|empty|format|permanent|overwrite|replace|reset|" +
            @"uninstall|disable|revoke|clear history|delete forever|send|submit|share|invite|post|publish|tweet|" +
            @"reply|forward|upload|pay|checkout|check out|purchase|buy|order|place order|bid|subscribe|unsubscribe|" +
            @"transfer|donate|book|reserve|trade|cancel subscription|confirm|agree|accept|approve|allow|install|" +
            @"download|run|execute|deploy|merge|push|create account|sign|log in|grant|password|passcode|security|" +
            @"unlock|shut down|restart|rename|move to|block|report abuse|call|sign out|log out|end call)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Generic answers whose effect depends on the question being answered.
    static readonly Regex generic = new Regex(@"^\s*(ok|okay|yes|continue|proceed|done|apply|save|close|finish|got it)\s*$",
                                              RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex payments = new Regex(
        @"(?i)checkout|payment|billing|\bbank|paypal|wallet|crypto|purchase|\bcart\b|invoice|transfer funds");
    static readonly Regex system = new Regex(
        @"(?i)terminal|powershell|cmd\.exe|command prompt|administrator:|registry editor|windows security|" +
        @"user account control|credential|group policy|services$|task scheduler");
    static readonly Regex searchy = new Regex(
        @"(?i)\bsearch|address and search|address bar|\burl\b|location bar|\bfind\b|filter|go to|query|jump to|" +
        @"look up|calculator|expression");
    public static string Target(Step s)
    {
        return Inspect(s, false).name;
    }
    // Writing into an open file that the task never mentioned, for example an old tab that Notepad brought back.
    static readonly Regex file = new Regex(@"^\*?\s*(?<name>[^\\/|]+\.[A-Za-z0-9]{1,8})\b.* [-–—] ");
    static readonly Regex current = new Regex(@"\b(this|that|these|current|open file|here|continue|add|append|insert|edit|change|replace|fix|rewrite)\b",
                                              RegexOptions.IgnoreCase);
    public static string Intrudes(Step s, string title, Probe probe, string goal)
    {
        var m = file.Match(title ?? "");
        if (s.op != "type" || probe.role != "Document" || !m.Success || current.IsMatch(goal ?? ""))
            return null;
        var name = m.Groups["name"].Value.Trim();
        var stem = name.Substring(0, name.LastIndexOf('.'));
        return (goal ?? "").IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0 ? null : name;
    }
    public static bool Unasked(Step s, string goal)
    {
        return s.op == "key" && Regex.IsMatch(s.arg, @"^(save|ctrl\+s)$") &&
               !Regex.IsMatch(goal ?? "", @"(?i)\b(sav|stor|export|name it|call it|enregistr|sauvegard|guarda|speicher|salv)|\.[a-z0-9]{1,5}\b");
    }
    public static Probe Inspect(Step s, bool deep = true)
    {
        var probe = Read(s, deep);
        // Browsers and Electron apps build their accessibility labels only once somebody asks. Ask, then wait briefly.
        // A window that has been asked before gets one short retry, so apps without labels do not slow every step.
        int tries = 1;
        lock (asked)
            if (s.Pointer && probe.name == "" && asked.Add(Desktop.GetForegroundWindow()))
                tries = 6;
        for (int i = 0; i < tries && s.Pointer && probe.name == "" && container.IsMatch(probe.role); i++)
        {
            System.Threading.Thread.Sleep(tries == 1 ? 60 : 120);
            probe = Read(s, deep);
        }
        return probe;
    }
    static readonly System.Collections.Generic.HashSet<IntPtr> asked = new System.Collections.Generic.HashSet<IntPtr>();
    static readonly Regex container = new Regex("^(|Pane|Document|Window|Group|Custom)$");
    // Hit testing stops at an unnamed pane on the Windows 11 taskbar and in other XAML hosts, although the real
    // button is labelled further down. Finds the smallest labelled control under the point.
    static AutomationElement Deepest(AutomationElement from, Point at)
    {
        AutomationElement best = null;
        bool control = false;
        double area = double.MaxValue;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var open = new System.Collections.Generic.Stack<AutomationElement>();
        open.Push(from);
        while (open.Count > 0 && watch.ElapsedMilliseconds < 200)
        {
            var children = open.Pop().FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
            for (int i = 0; i < children.Count && i < 120; i++)
            {
                var c = children[i].Current;
                var r = c.BoundingRectangle;
                if (r.IsEmpty || !r.Contains(at) || c.IsOffscreen)
                    continue;
                open.Push(children[i]);
                var role = c.ControlType.ProgrammaticName.Replace("ControlType.", "");
                // A button wins over the text or icon drawn inside it.
                bool acts = role != "Text" && role != "Image";
                if (!container.IsMatch(role) && !string.IsNullOrWhiteSpace(c.Name) &&
                    ((acts && !control) || (acts == control && r.Width * r.Height <= area)))
                {
                    control = acts;
                    best = children[i];
                    area = r.Width * r.Height;
                }
            }
        }
        return best;
    }
    [DllImport("user32")]
    static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32")]
    static extern IntPtr GetAncestor(IntPtr h, uint kind);
    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    // Click-through overlays (NVIDIA, Discord, Aster's own border) cover the screen for accessibility queries while
    // clicks go to the window below. This looks at the window that will really receive the click.
    static AutomationElement UnderPointer(Step s)
    {
        var at = new Point(s.x, s.y);
        var e = AutomationElement.FromPoint(at);
        var window = WindowFromPoint(new System.Drawing.Point(s.x, s.y));
        uint pid;
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out pid) == 0)
            return e;
        if (e != null && e.Current.ProcessId == (int)pid)
            return e;
        var below = AutomationElement.FromHandle(window);
        var root = GetAncestor(window, 2);
        return Deepest(below, at) ?? (root != window && root != IntPtr.Zero ? Deepest(AutomationElement.FromHandle(root), at) : null) ?? below;
    }
    // A switch, slider or choice takes effect as soon as it is used. Links to other pages only offer Invoke, and the
    // entries of the left menu are choices that only show a page. This does not depend on the Windows language.
    public static bool Alters(AutomationElement e)
    {
        object pattern;
        e = Acting(e);
        if (e == null)
            return false;
        var c = e.Current;
        if (c.ControlType == ControlType.TabItem || (c.ClassName ?? "").Contains("NavigationViewItem"))
            return false;
        return e.TryGetCurrentPattern(TogglePattern.Pattern, out pattern) || e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern) ||
               (c.ControlType == ControlType.Slider && e.TryGetCurrentPattern(RangeValuePattern.Pattern, out pattern));
    }
    static AutomationElement Acting(AutomationElement e)
    {
        var c = e.Current;
        // The pointer often hits the text, the picture or the slider's knob inside the control that reacts.
        for (int up = 0; up < 4 && (c.ControlType == ControlType.Text || c.ControlType == ControlType.Image || c.ControlType == ControlType.Thumb); up++)
        {
            var parent = TreeWalker.ControlViewWalker.GetParent(e);
            if (parent == null || parent == AutomationElement.RootElement)
                return null;
            e = parent;
            c = e.Current;
        }
        return e;
    }
    static bool Runs(int process, string name)
    {
        using (var p = System.Diagnostics.Process.GetProcessById(process))
            return p.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase);
    }
    static readonly Regex protection = new Regex(
        @"(?i)\b(protection|firewall|anti-?virus|anti-?malware|smartscreen|smart app control|controlled folder access|memory integrity|core isolation|defender)\b");
    static readonly Regex off = new Regex(@"(?i)\b(turn(ed)? off|switch off|disable|deactivate|pause|snooze|never notify)\b");
    // Aster never switches protection off, also not with an approval, because a text on the screen could have led the model
    // there. Returns the name of the control. In Windows Security every switch counts, in any language.
    public static string Weakens(Step s, Probe probe)
    {
        bool uses = s.op == "click" || s.op == "double" || s.op == "drag" || (s.op == "key" && Regex.IsMatch(s.arg ?? "", "^(enter|space)$"));
        if (!uses)
            return null;
        var name = probe.name ?? "";
        bool button = Regex.IsMatch(probe.role ?? "", "^(Button|SplitButton|RadioButton|CheckBox|MenuItem)$");
        bool weakens = probe.on ? probe.security || protection.IsMatch(name) : button && off.IsMatch(name) && protection.IsMatch(name);
        return !weakens ? null : name == "" ? "This switch" : name;
    }
    static readonly Regex wanted = new Regex(
        @"(?i)\b(turn|switch|set|change|enable|disable|activate|deactivate|make|use|apply|choose|select|pick|increase|decrease|raise|lower|adjust|toggle)\b");
    // Words that say nothing about which setting is meant.
    static readonly Regex common = new Regex(
        @"(?i)^(the|and|for|your|you|with|when|this|that|from|all|not|are|can|let|show|use|get|windows|setting|settings|image|images|automatically|apps?|my|on|off)$");
    // The user's own words ask for a change and name this control: at least half of the words that matter.
    static bool Requested(string goal, string control)
    {
        var words = Regex.Matches(control, @"\p{L}[\p{L}\p{N}]{2,}").Cast<Match>().Select(m => m.Value).Where(w => !common.IsMatch(w)).ToArray();
        int said = words.Count(w => Regex.IsMatch(goal, @"(?i)\b" + Regex.Escape(w) + @"\b"));
        return wanted.IsMatch(goal) && said > 0 && said * 2 >= words.Length;
    }
    // The place of the field that has the keyboard, or nothing when something else has it.
    public static System.Drawing.Rectangle Field()
    {
        try
        {
            var c = AutomationElement.FocusedElement.Current;
            var r = c.BoundingRectangle;
            if ((c.ControlType == ControlType.Edit || c.ControlType == ControlType.ComboBox) && !r.IsEmpty)
                return System.Drawing.Rectangle.FromLTRB((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom);
        }
        catch
        {
        }
        return System.Drawing.Rectangle.Empty;
    }
    // The list and the focus may report a field with and without its edge, so about the same place is enough.
    public static bool Same(System.Drawing.Rectangle a, System.Drawing.Rectangle b)
    {
        var both = System.Drawing.Rectangle.Intersect(a, b);
        double one = (double)a.Width * a.Height, two = (double)b.Width * b.Height;
        return one > 0 && two > 0 && both.Width * (double)both.Height * 2 >= Math.Min(one, two) && Math.Max(one, two) <= 4 * Math.Min(one, two);
    }
    static Probe Read(Step s, bool deep)
    {
        var probe = new Probe();
        try
        {
            var e = s.Pointer ? UnderPointer(s) : AutomationElement.FocusedElement;
            if (e == null)
                return probe;
            var c = e.Current;
            if (s.Pointer && s.op != "scroll" && string.IsNullOrWhiteSpace(c.Name) && !c.IsPassword &&
                (c.ControlType == null || container.IsMatch(c.ControlType.ProgrammaticName.Replace("ControlType.", ""))))
            {
                var at = new Point(s.x, s.y);
                var found = Deepest(e, at);
                if (found == null)
                {
                    var parent = TreeWalker.ControlViewWalker.GetParent(e);
                    if (parent != null && parent != AutomationElement.RootElement)
                        found = Deepest(parent, at);
                }
                if (found != null)
                {
                    e = found;
                    c = e.Current;
                }
            }
            probe.password = c.IsPassword;
            probe.name = c.IsPassword ? "password" : (c.Name ?? "").Trim();
            probe.role = c.ControlType != null ? c.ControlType.ProgrammaticName.Replace("ControlType.", "") : "";
            if (c.ControlType == ControlType.Edit)
            {
                object pattern;
                probe.singleLine = !(e.TryGetCurrentPattern(TextPattern.Pattern, out pattern) &&
                                     c.ClassName != null && c.ClassName.Contains("RichEdit"));
                if (probe.name == "" && !string.IsNullOrEmpty(c.HelpText))
                    probe.name = c.HelpText.Trim();
            }
            // Arrow keys change a closed drop-down list. Clicking one only opens it.
            probe.changes = Runs(c.ProcessId, "SystemSettings") && (Alters(e) || (!s.Pointer && c.ControlType == ControlType.ComboBox));
            if (deep && s.op != "scroll" && s.op != "type")
            {
                object toggle;
                var acting = Acting(e);
                probe.on = acting != null && acting.TryGetCurrentPattern(TogglePattern.Pattern, out toggle) && ((TogglePattern)toggle).Current.ToggleState == ToggleState.On;
                probe.security = probe.on && Runs(c.ProcessId, "SecHealthUI");
            }
            if (deep && (probe.role == "Button" || probe.role == "Hyperlink") && generic.IsMatch(probe.name))
                probe.context = DialogText(e);
        }
        catch
        {
        }
        return probe;
    }
    // Reads the question a small dialog is asking, so "OK" is judged by what it confirms.
    static string DialogText(AutomationElement e)
    {
        var walker = TreeWalker.ControlViewWalker;
        var node = e;
        for (int depth = 0; depth < 8 && node != null; depth++)
        {
            node = walker.GetParent(node);
            if (node == null || node == AutomationElement.RootElement)
                return "";
            var c = node.Current;
            if (c.ControlType != ControlType.Window)
                continue;
            object pattern;
            bool modal = node.TryGetCurrentPattern(WindowPattern.Pattern, out pattern) &&
                         ((WindowPattern)pattern).Current.IsModal;
            var r = c.BoundingRectangle;
            if (!modal && c.ClassName != "#32770" && (r.Width * r.Height > 900 * 700 || r.IsEmpty))
                return "";
            var parts = new System.Collections.Generic.List<string> { c.Name ?? "" };
            var texts = node.FindAll(TreeScope.Descendants,
                                     new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,
                                                                           ControlType.Text),
                                                     new PropertyCondition(AutomationElement.ControlTypeProperty,
                                                                           ControlType.Button)));
            for (int i = 0; i < texts.Count && i < 30; i++)
                parts.Add(texts[i].Current.Name ?? "");
            var text = string.Join(" · ", parts.Where(x => x != "").ToArray());
            return text.Length > 600 ? text.Substring(0, 600) : text;
        }
        return "";
    }
    static bool Sensitive(string text)
    {
        var digits = Regex.Replace(text ?? "", @"[\s-]", "");
        foreach (Match m in Regex.Matches(digits, @"\d{13,19}"))
        {
            int sum = 0;
            bool twice = false;
            for (int i = m.Value.Length - 1; i >= 0; i--)
            {
                int d = m.Value[i] - '0';
                if (twice && (d *= 2) > 9)
                    d -= 9;
                sum += d;
                twice = !twice;
            }
            if (sum % 10 == 0)
                return true;
        }
        return Regex.IsMatch(text ?? "", @"\b\d{3}-\d{2}-\d{4}\b|\b(sk|pk|ghp|xox[abp])[-_][A-Za-z0-9_-]{16,}") ||
               Regex.IsMatch(text ?? "", @"^[A-Za-z0-9+/_=-]{32,}$");
    }
    public static bool Ask(Step s, string title, string target, bool planned)
    {
        return Ask(s, title, new Probe { name = target ?? "", context = "" }, planned, false);
    }
    // Taskbar buttons only bring a window forward, whatever the app is called.
    static readonly Regex taskbar = new Regex(@"(?i) - \d+ running windows?\s*$");
    // Words that are also ordinary section names. On a tab, list or tree entry they only navigate.
    static readonly Regex sections = new Regex(
        @"(?i)\b(security|order|book|format)\b");
    public static bool Ask(Step s, string title, Probe probe, bool planned, bool known = true, string goal = "")
    {
        string target = probe.name ?? "";
        // "Don't save" and "without closing" are not permission.
        string asks = Regex.IsMatch(goal ?? "", @"(?i)\b(don'?t|do not|never|without|not)\b") ? "" : goal ?? "";
        if (s.op == "open")
        {
            var app = Launcher.Find(s.arg);
            return app == null || app.system;
        }
        if (s.op == "scroll" || s.op == "move")
            return false;
        if (system.IsMatch(title ?? ""))
            return true;
        if (probe.changes && !Requested(asks, target) &&
            (s.Pointer || (s.op == "key" && Regex.IsMatch(s.arg, "^(enter|space|up|down|left|right|home|end|page ?up|page ?down)$"))))
            return true;
        // Dropping a file or list entry can move it somewhere else.
        if (s.op == "drag" && Regex.IsMatch(probe.role ?? "", "^(ListItem|TreeItem|DataItem)$"))
            return true;
        bool commits = s.op == "type" || s.Pointer || (s.op == "key" && (s.arg == "enter" || s.arg == "space"));
        if (commits && payments.IsMatch(title ?? ""))
            return true;
        // Saving or closing is not a surprise when the user's own instruction says so.
        if (s.op == "key" && Regex.IsMatch(s.arg, @"^(save|ctrl\+s)$") && Regex.IsMatch(asks, @"(?i)\bsave\b"))
            return false;
        if (s.op == "key" && s.arg == "alt+f4" && Regex.IsMatch(asks, @"(?i)\b(close|quit|exit)\b"))
            return false;
        if (s.op == "key" && Regex.IsMatch(s.arg, @"^(backspace|undo)$"))
            return false;
        if (s.op == "key" && Regex.IsMatch(s.arg, @"^(save|delete|del|shift\+(delete|del)|ctrl\+(s|enter|return|shift\+enter|d)|alt\+f4|win\+r|win\+x)$"))
            return true;
        // A real accessibility label decides. The model's wording is used only when the control has no useful label.
        bool labelled = target.Length >= 3 && !Regex.IsMatch(target, @"^(button|edit|text|pane|group|document|image)$",
                                                             RegexOptions.IgnoreCase);
        // These only show another part of the same app, even when the model calls them consequential.
        if (s.Pointer && known && Regex.IsMatch(target, @"(?i)^\s*((open|close) navigation( menu)?|navigation menu|back|forward)\s*$"))
            return false;
        // "Consequential" always asks. "Uncertain" asks unless Windows names a specific control, judged below.
        if (planned && s.risk != "routine" && !(s.risk == "uncertain" && known && labelled && s.op != "type"))
            return true;
        if (s.op == "type" && (probe.password || Sensitive(s.arg)))
            return true;
        if (s.op == "key" &&
            Regex.IsMatch(s.arg, @"^(tab|shift tab|shift\+tab|find|address bar|new tab|up|down|left|right|home|end|escape|esc|" +
                                 @"win|windows|ctrl\+shift\+esc|alt\+tab|alt\+shift\+tab|win\+[desiv]|ctrl\+[ltfwnaz]|ctrl\+tab|" +
                                 @"ctrl\+shift\+tab|f[1-9]|f1[0-2]|page ?up|page ?down|pgup|pgdn|alt\+left|alt\+right|" +
                                 @"ctrl\+(plus|minus|0)|win\+(up|down|left|right))$"))
            return false;
        if (generic.IsMatch(labelled || target != "" ? target : s.target ?? ""))
        {
            if (commitment.IsMatch(probe.context) || commitment.IsMatch((s.target ?? "") + " " + (s.reason ?? "")))
                return true;
            // Dismissing a window or tip accepts nothing. Apps ask themselves about unsaved work.
            if (known && Regex.IsMatch(target, @"(?i)^\s*(close|got it)\s*$"))
                return false;
            // Without a readable question, a bare "OK" stays a decision for the user.
            if (!known || probe.context == "")
                return true;
            return false;
        }
        if (s.Pointer && known && taskbar.IsMatch(target))
            return false;
        string judged = known && s.Pointer && Regex.IsMatch(probe.role ?? "", "^(TabItem|ListItem|TreeItem)$")
                            ? sections.Replace(target, "")
                            : target;
        if (commitment.IsMatch(judged) ||
            (!labelled && commitment.IsMatch((s.target ?? "") + " " + (s.reason ?? ""))))
            return true;
        if (s.op == "type")
            return (string.IsNullOrWhiteSpace(target) && string.IsNullOrWhiteSpace(s.target)) ||
                   Regex.IsMatch(title ?? "", @"(?i)console|powershell|terminal|command prompt");
        if (s.op == "key" && (s.arg == "enter" || s.arg == "space"))
        {
            if (!planned || (target == "" && !searchy.IsMatch(s.target ?? "")) || Regex.IsMatch(target, @"(?i)message|chat|comment|reply|compose") ||
                Regex.IsMatch(title ?? "", @"(?i)mail|chat|message|discord|slack|teams|whatsapp|telegram"))
                return true;
            // Enter in a single-line form field usually submits the form.
            if (known && probe.role == "Edit" && probe.singleLine && !searchy.IsMatch(target))
                return true;
        }
        // A missing label alone is not a danger sign: many apps have none. Commitment words in the model's own
        // description, generic answers and payment pages were checked above.
        if (s.Pointer && !planned && string.IsNullOrWhiteSpace(target))
            return true;
        return planned && string.IsNullOrWhiteSpace(s.target) && string.IsNullOrWhiteSpace(target);
    }
}

sealed class Halo
{
    Window rim;
    public bool Visible
    {
        get {
            return rim != null && rim.IsVisible && rim.ActualWidth >= SystemParameters.PrimaryScreenWidth - 1 &&
                   rim.ActualHeight >= SystemParameters.PrimaryScreenHeight - 1;
        }
    }
    // It used to pulse. That redrew the whole screen all the time and made the model 1.6 times slower.
    public bool Still
    {
        get {
            return rim != null && !((UIElement)rim.Content).HasAnimatedProperties;
        }
    }
    public void Set(bool enabled)
    {
        if (!enabled)
        {
            if (rim != null)
                rim.Hide();
            return;
        }
        if (rim == null)
        {
            var layer = new Grid { IsHitTestVisible = false };
            for (int i = 5; i > 0; i--)
            {
                layer.Children.Add(new Border { BorderThickness = new Thickness(i * 2),
                                                CornerRadius = new CornerRadius(12),
                                                BorderBrush = new LinearGradientBrush(Color.FromRgb(165, 99, 255),
                                                                                      Color.FromRgb(207, 142, 255), 45),
                                                Opacity = i == 1 ? 1 : .12 });
            }
            rim = Overlay.Make(layer);
        }
        if (!rim.IsVisible)
            rim.Show();
    }
    public void Close()
    {
        if (rim != null)
            rim.Close();
    }
}

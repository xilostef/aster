using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;

// One control that Windows reports in the active window.
sealed class Mark
{
    public string name = "", role = "", state = "";
    public Rectangle box;
}
// The numbered list of controls that goes to the local model next to the screenshot, so it can name a control instead
// of guessing where it is. Names come from other programs and are untrusted text.
static class Marks
{
    // Paint alone has more than 60. ASTER_MOST tries another number.
    internal static int Most = Setting("ASTER_MOST", 100);
    static int Setting(string name, int normal)
    {
        int n;
        return int.TryParse(Environment.GetEnvironmentVariable(name), out n) && n > 0 ? n : normal;
    }
    static readonly Dictionary<ControlType, string> kinds = new Dictionary<ControlType, string> {
        { ControlType.Button, "button" }, { ControlType.SplitButton, "button" }, { ControlType.Hyperlink, "link" },
        { ControlType.ListItem, "item" }, { ControlType.TreeItem, "item" }, { ControlType.DataItem, "item" }, { ControlType.TabItem, "tab" },
        { ControlType.MenuItem, "menu" }, { ControlType.CheckBox, "checkbox" }, { ControlType.RadioButton, "choice" },
        { ControlType.ComboBox, "drop-down" }, { ControlType.Edit, "field" }, { ControlType.Slider, "slider" }
    };
    static Task<List<Mark>> reading;
    // Never holds a step up: a window that answers slowly goes without a list.
    public static async Task<List<Mark>> Quick(IntPtr window, int limit = 400)
    {
        if (reading != null && !reading.IsCompleted)
            return new List<Mark>();
        var mine = reading = Task.Run(() => Read(window));
        return await Task.WhenAny(mine, Task.Delay(limit)) == mine ? mine.Result : new List<Mark>();
    }
    public static List<Mark> Read(IntPtr window)
    {
        return Cut(All(window), Most);
    }
    public static List<Mark> All(IntPtr window)
    {
        try
        {
            var request = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            foreach (var p in new[] { AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty,
                                      TogglePattern.ToggleStateProperty, SelectionItemPattern.IsSelectedProperty })
                request.Add(p);
            var root = AutomationElement.FromHandle(window);
            var edge = root.Current.BoundingRectangle;
            var wanted = new AndCondition(
                new OrCondition(kinds.Keys.Select(k => (Condition)new PropertyCondition(AutomationElement.ControlTypeProperty, k)).ToArray()),
                new PropertyCondition(AutomationElement.IsOffscreenProperty, false), new PropertyCondition(AutomationElement.IsPasswordProperty, false));
            var found = new List<Mark>();
            using (request.Activate())
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, wanted))
                {
                    var c = e.Cached;
                    var r = c.BoundingRectangle;
                    if (r.IsEmpty || double.IsInfinity(r.Width))
                        continue;
                    var toggle = e.GetCachedPropertyValue(TogglePattern.ToggleStateProperty, true);
                    var selected = e.GetCachedPropertyValue(SelectionItemPattern.IsSelectedProperty, true);
                    found.Add(new Mark { name = c.Name ?? "", role = kinds[c.ControlType],
                                         state = toggle is ToggleState ? ((ToggleState)toggle == ToggleState.On ? "on" : "off")
                                                 : selected is bool && (bool)selected ? "selected" : "",
                                         box = Rectangle.FromLTRB((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom) });
                }
            var screen = new Rectangle(0, 0, Desktop.GetSystemMetrics(0), Desktop.GetSystemMetrics(1));
            return Clean(found, Rectangle.Intersect(screen, Rectangle.FromLTRB((int)edge.Left, (int)edge.Top, (int)edge.Right, (int)edge.Bottom)));
        }
        catch (Exception e)
        {
            // Windows close and programs stop answering while they are being read.
            Diag.Write("Controls", e.GetType().Name);
            return new List<Mark>();
        }
    }
    static string Plain(string name)
    {
        name = Regex.Replace(name ?? "", @"[\s|\p{C}]+", " ").Trim();
        return name.Length > 50 ? name.Substring(0, 49) + "…" : name;
    }
    public static List<Mark> Clean(IEnumerable<Mark> found, Rectangle window)
    {
        var kept = new List<Mark>();
        foreach (var m in found.OrderByDescending(m => m.box.Width * m.box.Height))
        {
            m.name = Plain(m.name);
            m.box = Rectangle.Intersect(m.box, window);
            if (m.name == "" || m.box.Width < 3 || m.box.Height < 3)
                continue;
            // The window menu behind the title bar icon. It looks like an app menu by its name and never helps.
            if (m.role == "menu" && m.box.Top - window.Top <= 14 && m.box.Left - window.Left <= 14 && m.box.Width <= 48)
                continue;
            // An entry often holds a button with the same name in its middle, which a click on the entry reaches anyway.
            // A switch at the end of a row stays: it does something else.
            var outer = kept.FirstOrDefault(k => k.name == m.name && k.box.Contains(m.box) && m.box.Contains(k.box.Left + k.box.Width / 2, k.box.Top + k.box.Height / 2));
            if (outer != null)
            {
                outer.state = outer.state == "" ? m.state : outer.state;
                continue;
            }
            // Columns of a file list.
            if (m.role == "field" && kept.Any(k => k.role == "item" && k.box.Contains(m.box)))
                continue;
            kept.Add(m);
        }
        var ordered = new List<Mark>();
        foreach (var m in kept.OrderBy(m => m.box.Top).ToList())
        {
            if (ordered.Contains(m))
                continue;
            // Controls that start at about the same height form one row.
            ordered.AddRange(kept.Where(k => !ordered.Contains(k) && k.box.Top - m.box.Top <= 12).OrderBy(k => k.box.Left).ToList());
        }
        return ordered;
    }
    // Leaves out what is easiest to miss. Cutting off the end would lose the lower toolbar and the buttons of a dialog.
    public static List<Mark> Cut(List<Mark> marks, int most)
    {
        var kept = marks.ToList();
        // A browser with many open tabs would leave no room for the page.
        for (int i = kept.Count - 1; i >= 0 && kept.Count > most; i--)
            if (kept[i].role == "tab" && kept[i].state != "selected")
                kept.RemoveAt(i);
        // Then the last ones of the largest kind: the links of a long page, the files of a full folder.
        while (kept.Count > most)
        {
            var role = kept.GroupBy(m => m.role).OrderByDescending(g => g.Count()).First().Key;
            kept.RemoveAt(kept.FindLastIndex(m => m.role == role));
        }
        return kept;
    }
    static string Kind(string role)
    {
        ControlType type = kinds.Keys.FirstOrDefault(k => k.ProgrammaticName == "ControlType." + role);
        return type == null ? role : kinds[type];
    }
    public static string List(List<Mark> marks)
    {
        return string.Join("\n", marks.Select((m, i) => (i + 1) + " " + m.name + " (" + Kind(m.role) + (m.state == "" ? "" : ", " + m.state) + ")"));
    }
    static Mark[] Named(List<Mark> marks, string name)
    {
        return marks.Where(m => string.Equals(m.name, Plain(name), StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    // The model often names a field to type into without clicking it first.
    public static void Into(Step step, List<Mark> marks)
    {
        if (step.op != "type")
            return;
        var named = Named(marks, step.target);
        if (named.Length == 0)
            named = Named(marks, Regex.Replace(step.target, @"\s*\([^()]*\)\s*$", ""));
        if (named.Length == 1 && (Kind(named[0].role) == "field" || Kind(named[0].role) == "drop-down"))
            step.into = named[0].box;
    }
    // Turns "press number 7" into a click on the middle of that control. The name is a second check on the number.
    public static void Aim(Step step, List<Mark> marks)
    {
        bool click = step.op == "click" || step.op == "double" || step.op == "right";
        bool show = step.op == "show";
        if (step.op != "press" && !click && !show)
            return;
        var named = Named(marks, step.target);
        // The model sometimes copies the kind behind the name, for example "Sound (item)".
        if (named.Length == 0)
            named = Named(marks, Regex.Replace(step.target, @"\s*\([^()]*\)\s*$", ""));
        // A click names something that is not in the list, or not only once. Its place is still to be found.
        if (click && named.Length != 1)
            return;
        // Several controls may share a name. Then the number says which one is meant.
        if (show && named.Length != 1 && (step.mark < 1 || step.mark > marks.Count || (named.Length > 1 && !named.Contains(marks[step.mark - 1]))))
        {
            step.mark = 0;
            return;
        }
        if (named.Length != 1 && (step.mark < 1 || step.mark > marks.Count))
            throw new FormatException("There is no control " + step.mark);
        var chosen = named.Length == 1 ? named[0] : marks[step.mark - 1];
        step.op = click || show ? step.op : "click";
        step.spot = chosen.box;
        step.mark = marks.IndexOf(chosen) + 1;
        step.target = chosen.name;
        step.x = chosen.box.Left + chosen.box.Width / 2;
        step.y = chosen.box.Top + chosen.box.Height / 2;
    }
}

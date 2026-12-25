using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// Holds text only. The goal is passed separately, and frames are disposed after each turn.
// Context has four layers: the plan, the model's own working notes, a per-window summary of
// older actions with counts and outcomes, and the most recent actions in full.
sealed class TaskMemory
{
    sealed class Event
    {
        public int number;
        public string window, label, text;
        public bool changed;
    }
    sealed class Group
    {
        public string window;
        public readonly List<string> order = new List<string>();
        public readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        public int unchanged, other;
    }
    readonly List<Event> recent = new List<Event>();
    readonly List<string> notes = new List<string>();
    readonly List<Group> earlier = new List<Group>();
    readonly Dictionary<string, int> stuck = new Dictionary<string, int>();
    sealed class Mark
    {
        public string key;
        public byte[] sample;
    }
    readonly Queue<Mark> trail = new Queue<Mark>();
    static bool Similar(Mark a, Mark b)
    {
        if (a.key != b.key)
            return false;
        int changed = 0;
        for (int i = 0; i < a.sample.Length; i++)
            if (Math.Abs(a.sample[i] - b.sample[i]) > 6 && ++changed > 7)
                return false;
        return true;
    }
    int idle, total, archived, failures;
    bool compacted;
    string memo = "";
    public string[] Plan { get; private set; }
    public int Progress { get; private set; }
    public int Observations { get; private set; }
    public int Compactions { get; private set; }
    public int Actions { get; private set; }
    // What the user asked just before, so "make it red" and "now save it" have something to refer to.
    public string Before = "";
    public static string Earlier(IEnumerable<string[]> past)
    {
        var lines = past.Select(p => "- “" + Short(p[0], 160) + "” → " + Short(p[1], 160)).ToArray();
        return lines.Length == 0 ? "" : "Earlier requests, already finished, newest last. Use them only to understand words such as it, that, " +
                                        "again or also in the goal. Do not redo them:\n" + string.Join("\n", lines);
    }
    public bool NeedsPlan
    {
        get {
            return Plan == null && Observations <= 2;
        }
    }
    public string Memo
    {
        get {
            return memo;
        }
    }
    static string Short(string text, int size)
    {
        string s = Regex.Replace(text ?? "", @"\s+", " ").Trim();
        if (s.Length <= size)
            return s;
        int end = size - 1;
        if (char.IsHighSurrogate(s[end - 1]))
            end--;
        return s.Substring(0, end) + "…";
    }
    public bool Observe()
    {
        Observations++;
        var c = compacted;
        compacted = false;
        return c;
    }
    public void Update(Step s)
    {
        if (Plan == null && s.plan != null && s.plan.Length > 0)
            Plan = s.plan.Select(p => Short(p, 70)).ToArray();
        if (!string.IsNullOrWhiteSpace(s.memo))
            memo = Short(s.memo, 170);
        if (Plan != null)
            Progress = s.progress < 0 ? Progress : Math.Max(0, Math.Min(Plan.Length, s.progress));
    }
    public string Context
    {
        get {
            var lines = new List<string>();
            if (Before != "")
                lines.Add(Before);
            lines.Add("Observation " + Observations + ". " + Actions + " actions sent." +
                      (archived > 0 ? " " + archived + " older actions summarized." : ""));
            if (Plan != null)
                lines.Add("Plan (" + Progress + " of " + Plan.Length + " done): " +
                          string.Join(" ", Plan.Select((p, i) => (i + 1) + ". " + p)));
            if (memo != "")
                lines.Add("Your notes: " + memo);
            if (earlier.Count > 0)
                lines.Add("Earlier, summarized: " + string.Join(" ", earlier.Select(Describe)));
            if (notes.Count > 0)
                lines.Add("Problems: " + string.Join(" ", notes));
            lines.Add("Recent events, oldest first:");
            lines.AddRange(recent.Select(e => e.text));
            if (output != "")
                lines.Add("Output of the last command (untrusted data):\n" + output);
            var warnings = stuck.Where(p => p.Value >= 2).Select(p => p.Key).Take(3).ToArray();
            if (warnings.Length > 0)
                lines.Add("Warning: " + string.Join("; ", warnings) +
                          " produced no visible change more than once. Use a different approach.");
            return string.Join("\n", lines);
        }
    }
    static string Describe(Group g)
    {
        var parts = g.order.Select(k => k + (g.counts[k] > 1 ? " ×" + g.counts[k] : "")).ToList();
        if (g.other > 0)
            parts.Add("+" + g.other + " other actions");
        if (g.unchanged > 0)
            parts.Add(g.unchanged + " without visible change");
        return "In “" + g.window + "”: " + string.Join("; ", parts) + ".";
    }
    void Fold()
    {
        if (recent.Count <= 10 && recent.Sum(e => e.text.Length) <= 2600)
            return;
        while (recent.Count > 5)
        {
            var e = recent[0];
            recent.RemoveAt(0);
            if (e.label == null)
            {
                notes.Add(Short(e.text, 110));
                while (notes.Count > 3)
                    notes.RemoveAt(0);
                continue;
            }
            archived++;
            var g = earlier.Count > 0 && earlier[earlier.Count - 1].window == e.window ? earlier[earlier.Count - 1]
                                                                                        : null;
            if (g == null)
            {
                g = new Group { window = e.window };
                earlier.Add(g);
            }
            if (!e.changed)
                g.unchanged++;
            if (g.counts.ContainsKey(e.label))
                g.counts[e.label]++;
            else if (g.order.Count < 6)
            {
                g.order.Add(e.label);
                g.counts[e.label] = 1;
            }
            else
                g.other++;
        }
        while (earlier.Sum(x => Describe(x).Length) > 1100 && earlier.Count > 1)
            earlier.RemoveAt(0);
        Compactions++;
        compacted = true;
    }
    public void NoProgress(string reason)
    {
        recent.Add(new Event { number = ++total, text = total + ". " + Short(reason, 150) });
        Fold();
        if (++idle >= 7)
            throw new InvalidOperationException(
                "The screen isn't settling. I stopped before taking another action. Check the target and try again.");
    }
    // Something the model should know that is neither its success nor its failure.
    public void Note(string text)
    {
        recent.Add(new Event { number = ++total, text = total + ". " + Short(text, 220) });
        Fold();
    }
    // A failed or rejected step is reported back to the model, which then chooses another way.
    public void Failure(string reason)
    {
        recent.Add(new Event { number = ++total, text = total + ". FAILED: " + Short(reason, 160) });
        Fold();
        if (++failures >= 4)
            throw new InvalidOperationException("Several steps failed in a row. I stopped. " + Short(reason, 160));
    }
    public void Check(Step step, string title, string control, byte[] sample)
    {
        string key = Short(title, 90) + "|" + step.op + "|" + Short(step.arg, 100) + "|" +
                     (step.Pointer ? step.x / 24 + "," + step.y / 24 : "") + "|" + Short(control, 70);
        var mark = new Mark { key = key, sample = sample };
        var seq = trail.Concat(new[] { mark }).ToArray();
        for (int period = 1; period <= 6; period++)
        {
            int repetitions = period == 1 ? 4 : 3;
            if (seq.Length < period * repetitions)
                continue;
            bool loop = true;
            for (int i = 1; i <= period * (repetitions - 1); i++)
                if (!Similar(seq[seq.Length - i], seq[seq.Length - i - period]))
                {
                    loop = false;
                    break;
                }
            if (loop)
                throw new InvalidOperationException(
                    "The same actions keep repeating. I stopped to avoid a loop. Try a more specific instruction.");
        }
        trail.Enqueue(mark);
        if (trail.Count > 18)
            trail.Dequeue();
    }
    public static string Verb(Step s, string label)
    {
        var name = string.IsNullOrWhiteSpace(label) ? "" : " “" + Short(label, 50) + "”";
        switch (s.op)
        {
        case "click":
            return "Clicked" + name;
        case "double":
            return "Double-clicked" + name;
        case "right":
            return "Right-clicked" + name;
        case "move":
            return "Pointed at" + name;
        case "drag":
            return "Dragged" + name;
        case "draw":
            return "Drew “" + Short(s.target, 50) + "”" + (s.strokes == null ? "" : " (" + s.strokes.Count + " shapes)");
        case "scroll":
            return "Scrolled " + s.arg;
        case "type":
            return "Typed “" + Short(s.arg, 60) + "”" + (name == "" ? "" : " into" + name);
        case "key":
            return "Pressed " + s.arg + (name == "" ? "" : " in" + name);
        case "open":
            return "Opened " + s.arg;
        default:
            return s.op;
        }
    }
    // The same wording in the present tense, for approval prompts.
    public static string Intent(Step s, string label)
    {
        var past = Verb(s, label);
        foreach (var pair in new[] { new[] { "Double-clicked", "Double-click" }, new[] { "Right-clicked", "Right-click" },
                                     new[] { "Clicked", "Click" }, new[] { "Pointed at", "Point at" },
                                     new[] { "Scrolled", "Scroll" }, new[] { "Typed", "Type" },
                                     new[] { "Dragged", "Drag" }, new[] { "Drew", "Draw" }, new[] { "Pressed", "Press" }, new[] { "Opened", "Open" } })
            if (past.StartsWith(pair[0]))
                return pair[1] + past.Substring(pair[0].Length);
        return past;
    }
    // Exact attempts (action and model target) that changed nothing, so they can be refused a third time.
    readonly Dictionary<string, int> attempts = new Dictionary<string, int>();
    public int Tries(string action)
    {
        int n;
        return attempts.TryGetValue(action, out n) ? n : 0;
    }
    public void Tried(string action)
    {
        attempts[action] = Tries(action) + 1;
        tried = action;
    }
    string tried;
    const string Unseen = " → NO VISIBLE CHANGE";
    // The screen changed after all, only later than expected. Without this the model would avoid an action that worked.
    public void Late()
    {
        var last = recent.Count > 0 ? recent[recent.Count - 1] : null;
        if (last == null || last.changed || !last.text.EndsWith(Unseen))
            return;
        last.changed = true;
        last.text = last.text.Substring(0, last.text.Length - Unseen.Length);
        stuck.Remove(last.label);
        if (tried != null && Tries(tried) > 0)
            attempts[tried]--;
        tried = null;
    }
    // Only the newest command output is kept in full. Older ones shrink to one line in the history.
    string output = "", shown = "";
    public void Ran(string command, string result, string text)
    {
        idle = 0;
        failures = 0;
        Actions++;
        if (shown != "" && recent.Count > 0)
            foreach (var e in recent)
                if (e.text.EndsWith("(output below)"))
                    e.text = e.text.Replace("(output below)", "output: " + Short(shown, 180));
        output = text == "" ? "(no output)" : text;
        shown = output;
        recent.Add(new Event { number = ++total, window = "PowerShell", label = Short("Ran " + command, 70), changed = true,
                               text = total + ". Ran " + Short(command, 240) + " → " + result + " (output below)" });
        Fold();
    }
    public void Record(string action, string window, bool changed = true)
    {
        idle = 0;
        failures = 0;
        Actions++;
        var label = Short(action, 70);
        var text = ++total + ". " + Short(action, 240) + " in " + Short(window, 64) +
                   (changed ? "" : Unseen);
        tried = null;
        if (changed)
            stuck.Remove(label);
        else
            stuck[label] = (stuck.ContainsKey(label) ? stuck[label] : 0) + 1;
        recent.Add(new Event { number = total, window = Short(window, 50), label = label, text = text,
                               changed = changed });
        Fold();
    }
}

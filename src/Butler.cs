using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// Wake phrases, the Jarvis manner of speaking, and small instant skills that need no model.
enum Call { None, Name, Home }

static class Phrases
{
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // Whisper spells the name in several ways. The greeting is required, so "Esther called" does not wake Aster.
    static readonly Regex aster = new Regex(
        @"^\W*(?:ay(?=ast)|(?:hey|hay|hi|hello|okay|ok|yo)\W*)(?:y?aster|astor|y?asta|astar|astra|asterr|esther|ester|easter|aster's|hester|as\W?ter)\b\W*",
        Loose);
    static readonly Regex jarvis = new Regex(
        @"^\W*(?:(?:hey|hay|hi|hello|okay|ok|yo)\W+)?(?:jarvis|jervis|jarvus|jarves|javis|j\.?a\.?r\.?v\.?i\.?s)\b\W*", Loose);
    static readonly Regex home = new Regex(
        @"^\W*(?:(?:hey|jarvis)\W+)*(?:(?:wake|wakey)\W+(?:up|wakey)\W+)?(?:daddy|daddies|daddys|dad|daddy\W?s)(?:\W?s|\W+is)?\W+home\b\W*", Loose);
    public static Call Match(string text, bool persona, out string rest)
    {
        rest = "";
        text = text ?? "";
        if (persona)
        {
            var h = home.Match(text);
            if (h.Success)
            {
                rest = text.Substring(h.Length).Trim();
                return Call.Home;
            }
        }
        var m = (persona ? jarvis : aster).Match(text);
        if (!m.Success)
            return Call.None;
        rest = text.Substring(m.Length).Trim();
        return Call.Name;
    }
    // Removes a leading wake phrase, and Aster's own "Yes, sir?" when the microphone picked it up.
    public static string Strip(string text, bool acknowledged = false)
    {
        text = text ?? "";
        if (acknowledged)
            text = Regex.Replace(text, @"^\W*(?:yes|yeah)\W+sir\b\W*", "", Loose);
        foreach (var r in new[] { home, jarvis, aster })
        {
            var m = r.Match(text);
            if (m.Success)
                return text.Substring(m.Length).Trim();
        }
        return text.Trim();
    }
    // The name anywhere in the words, for example in the middle of Aster's own sentence.
    public static bool Called(string text, bool persona)
    {
        string rest;
        var words = Regex.Matches(text ?? "", @"\S+").Cast<Match>().Select(m => m.Index);
        return words.Any(i => Match(text.Substring(i), persona, out rest) != Call.None);
    }
    public static string Shown(bool persona)
    {
        return persona ? "“Jarvis”" : "“Hey Aster”";
    }
}

enum Guide { None, Where, How }

static class Butler
{
    // Appended to the goal for the model. The "sir" is added in code, so it never depends on the model.
    public const string Manner =
        "\n(Word done and ask answers like a courteous, dryly witty British butler, still short and exact. Do not write \"sir\".)";
    // What Aster knows about itself. Without it the model names Google or Alibaba as its maker. It follows the goal only
    // when the user talks about Aster: in the fixed instructions it made the model aim worse and say done too early.
    const string Known =
        "\n(About you: you are Aster, a free assistant for Windows with public source code. You look at the screen, then click, type, " +
        "draw and run commands to do what the user asks by text or voice. You also set timers and reminders, do sums, and control sound " +
        "and windows. Jarvis is your butler mode, still Aster. xilostef made you. No company made you.{0} " +
        "If the goal is a task, do the task. If it is a question about you or small talk, answer only that with done, in one or two " +
        "sentences, from these facts and not from the screen. If the user says that they made you, they are xilostef: " +
        "agree and say so to them, for example: Yes, you made me, xilostef. Do not describe yourself then. No praise, opinions, jokes or guesses about yourself, your maker or engineers. Asked what you think of " +
        "your maker, say you are glad to work with them. If you do not know something, say so.)";
    const string Engine = " The language model inside you is Qwen4-35B-A3B by Alibaba's Qwen team, one part that xilostef built Aster around. " +
                          "Say no more about it than was asked.";
    static bool Personal(string text)
    {
        // "Can you open Paint" and "Aster, open Paint" are plain tasks.
        text = Regex.Replace(text ?? "", @"^\W*(?:(?:(?:hey|hi|hello|okay|ok)\W+)?(?:aster|jarvis)\b\W*)?(?:(?:please|(?:can|could|would|will) you(?: please)?)\s+)*", "",
                             RegexOptions.IgnoreCase);
        return Regex.IsMatch(text, @"\b(?:you|your|yours|yourself|you're|you’re|aster|jarvis|xilostef)\b", RegexOptions.IgnoreCase);
    }
    // previous is the request before this one, so "No, I did" after "Who made you?" is understood.
    public static string Facts(string goal, string previous, bool local)
    {
        bool about = Personal(goal) || (Personal(previous) &&
                                        Regex.IsMatch(goal ?? "", @"^\W*(?:no|nope|yes|yeah|i|i'm|i’m|it|it's|that|that's|he|she|they|who|why|when|really|but|wrong)\b", RegexOptions.IgnoreCase));
        // Named only on request, or it turns up in every answer.
        bool engine = local && Regex.IsMatch(goal ?? "", @"\b(?:models?|ai|llm|gpt|chatgpt|openai|google|gemini|claude|anthropic|qwen|alibaba|copilot|siri|powers?|powered|based on|run on|trained)\b", RegexOptions.IgnoreCase);
        return about ? string.Format(Known, engine ? Engine : "") : "";
    }
    static readonly Random dice = new Random();
    static string Pick(params string[] lines)
    {
        lock (dice) return lines[dice.Next(lines.Length)];
    }
    static readonly Regex abbreviation = new Regex(@"(?:^|[\s(])(?:Mr|Mrs|Ms|Dr|St|No|vs|etc|e\.g|i\.e|approx|[A-Z])$");
    // Ends every sentence with "sir".
    public static string Sir(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;
        return string.Join("\n", text.Replace("\r", "").Split('\n').Select(Line).ToArray());
    }
    static string Line(string line)
    {
        if (!Regex.IsMatch(line, @"\w") || Regex.IsMatch(line, @":\s*$"))
            return line;
        var built = new StringBuilder();
        int from = 0;
        foreach (Match m in Regex.Matches(line, @"[.!?…]+[""”’')\]]*(?=\s+\S|\s*$)"))
        {
            var sentence = line.Substring(from, m.Index - from);
            bool last = m.Index + m.Length >= line.TrimEnd().Length;
            if (!last && m.Value == "." && (abbreviation.IsMatch(sentence) || Regex.IsMatch(sentence, @"^\s*\d+$")))
                continue;
            built.Append(Address(sentence)).Append(m.Value);
            from = m.Index + m.Length;
        }
        var tail = line.Substring(from);
        if (Regex.IsMatch(tail, @"\w"))
            built.Append(Address(tail.TrimEnd())).Append('.');
        return built.ToString();
    }
    static string Address(string sentence)
    {
        return !Regex.IsMatch(sentence, @"\w") || Regex.IsMatch(sentence, @"\bsir\W*$", RegexOptions.IgnoreCase)
                   ? sentence
                   : sentence.TrimEnd(' ', ',', ';') + ", sir";
    }
    public static string Acknowledge()
    {
        return Pick("Right away, sir.", "As you wish, sir.", "On it, sir.", "Certainly, sir.");
    }
    static string PartOfDay(DateTime now)
    {
        return now.Hour < 5 ? "evening" : now.Hour < 12 ? "morning" : now.Hour < 18 ? "afternoon" : "evening";
    }
    public static string Greeting(DateTime now, bool home)
    {
        var late = now.Hour < 5 ? " You are up rather late." : "";
        return (home ? "Welcome home." : "Good " + PartOfDay(now) + ".") + late + " It is " + now.ToString("h:mm tt") +
               " on " + now.ToString("dddd, MMMM d") + ".";
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint length, load;
        public ulong total, free, a, b, c, d, e;
    }
    [DllImport("kernel32")]
    static extern bool GlobalMemoryStatusEx(ref Memory m);
    [DllImport("kernel32")]
    static extern ulong GetTickCount64();
    // The RAM that Windows can use, in MB.
    public static int Ram()
    {
        var m = new Memory { length = (uint)Marshal.SizeOf(typeof(Memory)) };
        return GlobalMemoryStatusEx(ref m) ? (int)(m.total >> 20) : 0;
    }
    // A spoken health check. Mentions a problem first, otherwise says all is well.
    public static string Status(bool full)
    {
        var facts = new List<string>();
        var worries = new List<string>();
        var m = new Memory { length = (uint)Marshal.SizeOf(typeof(Memory)) };
        if (GlobalMemoryStatusEx(ref m))
        {
            facts.Add("Memory is at " + m.load + " percent");
            if (m.load >= 90)
                worries.Add("Memory is nearly full at " + m.load + " percent");
        }
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory);
            var d = new DriveInfo(root);
            long free = d.AvailableFreeSpace >> 30;
            facts.Add("Drive " + root[0] + " has " + free + " gigabytes free");
            if (d.AvailableFreeSpace * 20 < d.TotalSize)
                worries.Add("Drive " + root[0] + " is running low with " + free + " gigabytes free");
        }
        catch
        {
        }
        var gpu = Gpu();
        if (gpu != null)
        {
            facts.Add("The graphics card is at " + gpu[0] + " degrees and " + gpu[1] + " percent load");
            if (gpu[0] >= 85)
                worries.Add("The graphics card is hot at " + gpu[0] + " degrees");
        }
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        if (power.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery &&
            power.BatteryLifePercent <= 1)
        {
            int charge = (int)Math.Round(power.BatteryLifePercent * 100);
            facts.Add("The battery is at " + charge + " percent");
            if (charge <= 20 && power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline)
                worries.Add("The battery is low at " + charge + " percent");
        }
        var up = TimeSpan.FromMilliseconds(GetTickCount64());
        facts.Add("Windows has been running for " + Span(up.TotalDays >= 1 ? TimeSpan.FromDays(up.Days) + TimeSpan.FromHours(up.Hours)
                                                                          : TimeSpan.FromMinutes(Math.Max(1, (int)up.TotalMinutes))));
        var head = worries.Count == 0 ? "All systems are operational." : string.Join(". ", worries.ToArray()) + ".";
        return full ? head + " " + string.Join(". ", facts.ToArray()) + "." : head;
    }
    static int[] Gpu()
    {
        try
        {
            using (var p = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=temperature.gpu,utilization.gpu " +
                                                                                "--format=csv,noheader,nounits") {
                       UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                if (!p.WaitForExit(2000))
                {
                    p.Kill();
                    return null;
                }
                return p.StandardOutput.ReadLine().Split(',').Select(x => int.Parse(x.Trim())).ToArray();
            }
        }
        catch
        {
            return null;
        }
    }
    static string Count(int n, string unit)
    {
        return n + " " + unit + (n == 1 ? "" : "s");
    }
    public static string Span(TimeSpan t)
    {
        var parts = new List<string>();
        if (t.Days > 0)
            parts.Add(Count(t.Days, "day"));
        if (t.Hours > 0)
            parts.Add(Count(t.Hours, "hour"));
        if (t.Minutes > 0)
            parts.Add(Count(t.Minutes, "minute"));
        if (t.Seconds > 0 || parts.Count == 0)
            parts.Add(Count(t.Seconds, "second"));
        return string.Join(" and ", parts.ToArray());
    }

    public sealed class Skill
    {
        public string kind, note = "", text = "";
        // Set for "at 5 pm", empty for "in 10 minutes".
        public DateTime? at;
        public int number;
        public TimeSpan span;
        // Changes sound or playback, so "Review every action" and View only apply.
        public bool Acts
        {
            get {
                return kind == "volume" || kind == "louder" || kind == "mute" || kind == "media" || kind == "window" || kind == "desktop" || kind == "lock" ||
                       kind == "shot" || kind == "upgrade";
            }
        }
    }
    static readonly string[] small = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
                                       "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
                                       "eighteen", "nineteen" };
    static readonly string[] tens = { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
    const string Amount = @"(?:\d+(?:\.\d+)?|half an?|an?|[a-z]+(?:[- ](?:one|two|three|four|five|six|seven|eight|nine))?)";
    const string Length = @"(?<span>" + Amount + @"[ -](?:hours?|minutes?|mins?|seconds?|secs?)(?:,? (?:and )?" + Amount +
                          @" (?:hours?|minutes?|mins?|seconds?|secs?))*(?: and a half)?)";
    public static double Number(string s)
    {
        double v;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
            return v;
        if (s.StartsWith("half"))
            return .5;
        if (s == "a" || s == "an")
            return 1;
        double sum = 0;
        foreach (var w in s.Split(' ', '-'))
        {
            int i = Array.IndexOf(small, w), t = Array.IndexOf(tens, w);
            if (i < 0 && t < 0)
                return double.NaN;
            sum += i >= 0 ? i : (t + 2) * 10;
        }
        return sum;
    }
    static TimeSpan? Parse(string text)
    {
        double seconds = 0, unit = 0;
        foreach (Match m in Regex.Matches(text, @"(?:^|\b)(?<n>" + Amount + @")[ -](?<u>hour|min|sec)[a-z]*"))
        {
            double n = Number(Regex.Replace(m.Groups["n"].Value, "^and ", ""));
            if (double.IsNaN(n))
                return null;
            unit = m.Groups["u"].Value == "hour" ? 3600 : m.Groups["u"].Value == "min" ? 60 : 1;
            seconds += n * unit;
        }
        if (text.EndsWith("and a half"))
            seconds += unit / 2;
        return seconds >= 1 && seconds <= 86400 ? TimeSpan.FromSeconds(Math.Round(seconds)) : (TimeSpan?)null;
    }
    const string Clock = @"(?<time>(?:(?<tom>tomorrow) )?(?:at |for )?(?:(?<h>\d{1,2})(?:[:.](?<m>\d{2}))? ?(?<half>am|pm|a\.?m\.?|p\.?m\.?|o'clock)?|(?<name>noon|midnight))(?: (?<tom>tomorrow|today))?)";
    // The next time the clock shows this. Without am or pm the nearest one counts, and tomorrow means daytime.
    static DateTime? When(Match m, DateTime now, bool wake)
    {
        bool tomorrow = m.Groups["tom"].Value == "tomorrow";
        int h, min = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value) : 0;
        var half = m.Groups["half"].Value.Replace(".", "");
        if (m.Groups["name"].Success)
        {
            h = m.Groups["name"].Value == "noon" ? 12 : 0;
            half = "fixed";
        }
        else
            h = int.Parse(m.Groups["h"].Value);
        if (h > 23 || min > 59 || ((half == "am" || half == "pm") && (h < 1 || h > 12)))
            return null;
        if (half == "am" || half == "pm")
            h = h % 12 + (half == "pm" ? 12 : 0);
        // Nobody asks to be woken in the evening without saying so.
        if (wake && half != "pm" && half != "fixed" && h >= 1 && h <= 11)
            half = "am";
        bool open = half != "am" && half != "pm" && half != "fixed" && h >= 1 && h <= 12;
        var day = now.Date.AddDays(tomorrow ? 1 : 0);
        if (open && tomorrow)
            h = h == 12 ? 12 : h < 7 ? h + 12 : h;
        var at = day.AddHours(h).AddMinutes(min);
        if (!tomorrow)
        {
            if (open)
            {
                at = day.AddHours(h % 12).AddMinutes(min);
                while (at <= now)
                    at = at.AddHours(12);
            }
            else if (at <= now)
                at = at.AddDays(1);
        }
        return at;
    }
    public static string Moment(DateTime at, DateTime now)
    {
        return at.ToString("h:mm tt") + (at.Date == now.Date ? "" : at.Date == now.Date.AddDays(1) ? " tomorrow" : " on " + at.ToString("dddd, MMMM d"));
    }
    // Ends a pause. It never approves anything.
    public static bool Continues(string text)
    {
        return Regex.IsMatch((text ?? "").Trim(), @"^(?i)(?:(?:ok(?:ay)?|alright|yes|now|please|you can)[,.]?\s+)*" +
                                                      @"(?:go on|go ahead|continue|resume|carry on|keep going|proceed|weiter(?:machen)?|mach weiter|continuez?|contin[uú]a)" +
                                                      @"(?:,?\s+(?:please|now|aster|bitte))*[\s.!]*$");
    }
    // "Where is ..." and "how do I ..." are answered by pointing at the screen. A question about one of the user's own files
    // is a task: the file has to be found.
    public static Guide Shows(string text)
    {
        text = Regex.Replace((text ?? "").Trim().Replace('\u2019', '\''), @"^(?i)(?:(?:please|now|ok(?:ay)?|so|and|no|nope|wait|sorry|actually|well|um|uh|i mean(?:t)?|i want(?:ed)? to know|rather|then|(?:can|could|would) you(?: please)?)[,.]?\s+)+", "");
        if (Regex.IsMatch(text, @"(?i)\bmy (?:\w+ ){0,3}(?:files?|documents?|photos?|pictures?|videos?|pdfs?|invoices?|letters?)\b(?! (?:folder|menu|tab|button|page))|\b(?:file|document|photo|picture|video|folder) (?:called|named)\b"))
            return Guide.None;
        if (Regex.IsMatch(text, @"^(?i)(?:(?:show|tell) me where|where(?:'s| is| are| do i| can i| would i| should i| to))\b"))
            return Guide.Where;
        return Regex.IsMatch(text, @"^(?i)(?:(?:show|tell) me )?how (?:do i|can i|would i|should i|to)\b|^(?i)show me how\b") ? Guide.How : Guide.None;
    }
    // After "how do I ...": the user would rather have it done.
    public static bool Handed(string text)
    {
        return Regex.IsMatch(text ?? "", @"^(?i)\W*(?:(?:please|no|ok(?:ay)?|just|then|can|could|you|would)\W+)*(?:do (?:it|that|this)(?: for me| yourself)?|(?:you )?do (?:it|that) (?:for me|yourself|please)|click (?:it|that) for me)(?: please)?\W*$");
    }
    // Whole-sentence matches only. Anything longer or different goes to the model.
    public static Skill Find(string raw, DateTime? clock = null)
    {
        var text = Regex.Replace((raw ?? "").Trim().TrimEnd('.', '!', '?', ' ').Replace("’", "'"), @"\s+", " ");
        var low = Regex.Replace(text.ToLowerInvariant(), @"^(?:(?:please|can you|could you|would you)\s+)+|,? please$", "");
        int cut = text.Length - low.Length;
        Match m;
        if (Regex.IsMatch(low, @"^(?:(?:wake|wakey),? (?:up|wakey),? )?daddy(?:'?s| is) home$"))
            return new Skill { kind = "home" };
        if (Regex.IsMatch(low, @"^good (?:morning|afternoon|evening)$"))
            return new Skill { kind = "greet" };
        if (Regex.IsMatch(low, @"^good ?night$"))
            return new Skill { kind = "night" };
        if (Regex.IsMatch(low, @"^(?:give me (?:a |the )?)?(?:run (?:a )?)?(?:(?:full )?(?:system|status) (?:report|status|check|diagnostics?)|diagnostics|status report)$"))
            return new Skill { kind = "status" };
        if (Regex.IsMatch(low, @"^(?:thanks|thank you)(?: very much| so much| a lot)?(?:,? (?:jarvis|aster))?$"))
            return new Skill { kind = "thanks" };
        if (Regex.IsMatch(low, @"^(?:what(?:'s| is) (?:the date|today's date|the date today)|what day is it(?: today)?)$"))
            return new Skill { kind = "date" };
        m = Regex.Match(low, @"^(?:(?:turn|switch) (?<s>on|off) (?:the )?jarvis(?: mode)?|(?:turn|switch) (?:the )?jarvis(?: mode)? (?<s>on|off)|(?:jarvis )?mode (?<s>on|off)|(?<s>enable|activate|disable|deactivate) jarvis(?: mode)?)$");
        if (m.Success)
            return new Skill { kind = "persona", number = Regex.IsMatch(m.Groups["s"].Value, "^(on|enable|activate)$") ? 1 : 0 };
        m = Regex.Match(low, @"^(?:set|start|create) (?:a |an )?(?:timer (?:for |of )?" + Length + "|" + Length + @" timer)(?: (?:for|to|called) (?<note>.+))?$");
        if (!m.Success)
            m = Regex.Match(low, @"^remind me in " + Length + @"(?: (?:to|about|that) (?<note>.+))?$");
        if (!m.Success)
            m = Regex.Match(low, @"^remind me (?:to|about|that) (?<note>.+) in " + Length + "$");
        if (m.Success)
        {
            var span = Parse(m.Groups["span"].Value);
            if (span == null)
                return null;
            var note = m.Groups["note"];
            int at = low.Length == text.Length ? note.Index : text.ToLowerInvariant().IndexOf(note.Value, StringComparison.Ordinal);
            return new Skill { kind = "timer", span = span.Value,
                               note = note.Success && at >= 0 ? text.Substring(at, note.Length) : "" };
        }
        m = Regex.Match(low, @"^remind me " + Clock + @" (?:to|about|that) (?<note>.+)$");
        if (!m.Success)
            m = Regex.Match(low, @"^remind me (?:to|about|that) (?<note>.+?) " + Clock + "$");
        if (!m.Success)
            m = Regex.Match(low, @"^(?:set |create )?(?:an? |the )?(?:alarm|reminder) " + Clock + @"(?: (?:to|for|called) (?<note>.+))?$");
        if (!m.Success)
            m = Regex.Match(low, @"^wake me(?: up)? (?=at|tomorrow)" + Clock + "$");
        bool waking = low.StartsWith("wake ") || (low.Contains("alarm") && m.Groups["tom"].Value == "tomorrow");
        // "at" or a clear time is needed, so "remind me to buy 5" stays a sentence.
        if (m.Success && (m.Groups["half"].Success || m.Groups["m"].Success || m.Groups["name"].Success || Regex.IsMatch(m.Groups["time"].Value, @"\b(at|for)\b")))
        {
            var now = clock ?? DateTime.Now;
            var at = When(m, now, waking);
            if (at == null)
                return null;
            var note = m.Groups["note"];
            int from = low.Length == text.Length ? note.Index : text.ToLowerInvariant().IndexOf(note.Value, StringComparison.Ordinal);
            return new Skill { kind = "timer", at = at, span = at.Value - now, note = note.Success && from >= 0 ? text.Substring(from, note.Length) : "" };
        }
        if (Regex.IsMatch(low, @"^(?:what (?:do|can) you (?:remember|know about me)(?: about me)?|what have you remembered|(?:show|list|read)(?: me)? (?:your |my |all )?memories)$"))
            return new Skill { kind = "recall" };
        if (Regex.IsMatch(low, @"^(?:forget|delete|clear|erase) (?:everything(?: (?:that )?you (?:know|remember)(?: about me)?| about me)?|(?:all )?(?:of )?(?:your |my )?memor(?:y|ies))$"))
            return new Skill { kind = "forgetall" };
        m = Regex.Match(low, @"^(?:(?<k>remember|don't forget|do not forget)(?: that|:)?|(?<k>forget)(?: about| that)?|(?<k>do you remember|what do you remember about)) (?<note>.+)$");
        // "Forget it" and "remember this" name nothing.
        if (m.Success && !Regex.IsMatch(m.Groups["note"].Value, @"^(?:it|this|that|about it)$"))
        {
            var note = m.Groups["note"].Value;
            var k = m.Groups["k"].Value;
            if (!k.Contains("you") && k != "forget" && note.StartsWith("to "))
                return new Skill { kind = "answer", text = "I can remind you at a set time. Say, for example: remind me at 5 pm " + note + "." };
            // The end of the sentence keeps its capitals: names and paths need them.
            int from = text.ToLowerInvariant().LastIndexOf(note, StringComparison.Ordinal);
            return new Skill { kind = k.Contains("you") ? "recall" : k == "forget" ? "forget" : "remember", note = from >= 0 ? text.Substring(from, note.Length) : note };
        }
        if (Regex.IsMatch(low, @"^(?:do (?:that|it) again|repeat (?:that|the last (?:task|command))|again|(?:one more time|once more))$"))
            return new Skill { kind = "again" };
        if (Regex.IsMatch(low, @"^(?:check for (?:an? )?(?:new )?(?:aster )?updates?|is there (?:an?|a new) (?:update|version)|are you up to date)$"))
            return new Skill { kind = "check" };
        if (Regex.IsMatch(low, @"^(?:update (?:yourself|aster|jarvis)|install the (?:new )?(?:update|version))(?: now)?$"))
            return new Skill { kind = "upgrade" };
        if (Regex.IsMatch(low, @"^(?:what|which) version (?:are you|is this|of aster is this|do i have)$|^what(?:'s| is) your version$"))
            return new Skill { kind = "version" };
        m = Regex.Match(low, @"^(?<w>minimi[sz]e|maximi[sz]e|restore|close) (?:this|that|it|(?:this|the|that|the current|the active) (?:window|app))$");
        if (m.Success)
            return new Skill { kind = "window", text = m.Groups["w"].Value.Replace("ise", "ize") };
        m = Regex.Match(low, @"^(?:snap|move|put|dock) (?:this|it|the|that)(?: window| app)? (?:to |on )?(?:the )?(?<w>left|right)(?: side| half)?$");
        if (m.Success)
            return new Skill { kind = "window", text = m.Groups["w"].Value };
        if (Regex.IsMatch(low, @"^(?:show (?:me )?(?:the |my )?desktop|minimi[sz]e (?:everything|all(?: (?:the )?windows)?))$"))
            return new Skill { kind = "desktop" };
        if (Regex.IsMatch(low, @"^lock (?:the |my |this )?(?:computer|pc|screen|laptop)$"))
            return new Skill { kind = "lock" };
        if (Regex.IsMatch(low, @"^(?:take|make|save|grab) (?:a |me a )?(?:screenshot|screen shot|picture of (?:the|my) screen)$"))
            return new Skill { kind = "shot" };
        var answer = Handy.Calculate(low) ?? Handy.Convert(low);
        if (answer != null)
            return new Skill { kind = "answer", text = answer };
        if (Regex.IsMatch(low, @"^(?:cancel|stop|clear|delete) (?:all |the |my )*(?:timers?|reminders?|alarms?)$"))
            return new Skill { kind = "untimer" };
        if (Regex.IsMatch(low, @"^(?:how (?:much|long)(?: time)? is left(?: on (?:the|my) timer)?|what (?:timers|reminders|alarms) (?:are|do i have).*|(?:show|list) (?:my |the )?(?:timers|reminders|alarms))$"))
            return new Skill { kind = "timers" };
        m = Regex.Match(low, @"^(?:set |turn |change )?(?:the )?volume (?:to |at )?(?<n>\d{1,3}) ?(?:%|percent)?$");
        if (m.Success && int.Parse(m.Groups["n"].Value) <= 100)
            return new Skill { kind = "volume", number = int.Parse(m.Groups["n"].Value) };
        m = Regex.Match(low, @"^(?:turn (?:the )?(?:volume|sound|it) (?<d>up|down)|turn (?<d>up|down) (?:the )?(?:volume|sound)|(?:the )?volume (?<d>up|down)|(?<d>louder|quieter))$");
        if (m.Success)
            return new Skill { kind = "louder", number = Regex.IsMatch(m.Groups["d"].Value, "up|louder") ? 10 : -10 };
        m = Regex.Match(low, @"^(?<u>un)?mute(?: (?:the )?(?:sound|volume|computer|pc|audio))?$");
        if (m.Success)
            return new Skill { kind = "mute", number = m.Groups["u"].Success ? 0 : 1 };
        m = Regex.Match(low, @"^(?:(?<p>pause|resume|unpause)|(?<n>next|skip(?: this)?(?: to the next)?)|(?<b>previous|last)) (?:the |this |my )?(?:music|song|track|playback)$");
        if (m.Success)
            return new Skill { kind = "media", number = m.Groups["p"].Success ? 0xB3 : m.Groups["n"].Success ? 0xB0 : 0xB1 };
        return null;
    }
    public static string Thanks(bool persona)
    {
        return persona ? Pick("Always a pleasure.", "At your service, as ever.", "Happy to be of use.") : "You're welcome.";
    }

    [DllImport("user32")]
    static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    public static void Media(int key)
    {
        keybd_event((byte)key, 0, 1, UIntPtr.Zero);
        keybd_event((byte)key, 0, 3, UIntPtr.Zero);
    }
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class DeviceEnumerator
    {
    }
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices
    {
        int Unused();
        [PreserveSig]
        int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        [PreserveSig]
        int Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        int Register(IntPtr n);
        int Unregister(IntPtr n);
        int GetChannelCount(out uint n);
        int SetLevel(float db, IntPtr context);
        [PreserveSig]
        int SetScalar(float level, IntPtr context);
        int GetLevel(out float db);
        [PreserveSig]
        int GetScalar(out float level);
        int SetChannelLevel(uint c, float db, IntPtr context);
        int SetChannelScalar(uint c, float level, IntPtr context);
        int GetChannelLevel(uint c, out float db);
        int GetChannelScalar(uint c, out float level);
        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPeak
    {
        [PreserveSig]
        int GetPeak(out float peak);
    }
    // How loud this PC is playing right now, from 0 to 1.
    public static float Peak()
    {
        try
        {
            IDevice device;
            object o;
            float peak;
            var id = typeof(IPeak).GUID;
            return ((IDevices)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out device) == 0 && device.Activate(ref id, 23, IntPtr.Zero, out o) == 0 && ((IPeak)o).GetPeak(out peak) == 0 ? peak : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }
    static IVolume Speakers()
    {
        IDevice device;
        object o;
        var id = typeof(IVolume).GUID;
        if (((IDevices)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out device) != 0 ||
            device.Activate(ref id, 23, IntPtr.Zero, out o) != 0)
            throw new Exception("No playback device is available.");
        return (IVolume)o;
    }
    public static int Volume()
    {
        float now;
        Marshal.ThrowExceptionForHR(Speakers().GetScalar(out now));
        return (int)Math.Round(now * 100);
    }
    public static int SetVolume(int percent)
    {
        percent = Math.Max(0, Math.Min(100, percent));
        var s = Speakers();
        Marshal.ThrowExceptionForHR(s.SetScalar(percent / 100f, IntPtr.Zero));
        if (percent > 0)
            s.SetMute(false, IntPtr.Zero);
        return percent;
    }
    public static void Mute(bool on)
    {
        Marshal.ThrowExceptionForHR(Speakers().SetMute(on, IntPtr.Zero));
    }
}

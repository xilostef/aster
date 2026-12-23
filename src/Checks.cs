using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Threading;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Reflection;
using System.Windows.Threading;
class Checks
{
    class Mock : HttpMessageHandler
    {
        public string answer;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                     CancellationToken token)
        {
            string body = await request.Content.ReadAsStringAsync();
            Check(body.Contains("data:image/jpeg;base64,") && body.Contains("test goal") &&
                      body.Contains("test history") && request.Headers.Authorization.Parameter == "test-key",
                  "vision request with image, context and authorization");
            return new HttpResponseMessage {
                Content = new StringContent(new JavaScriptSerializer().Serialize(
                    new { choices = new[] { new { message = new { content = answer } } } }))
            };
        }
    }
    static StreamWriter log;
    static void Check(bool pass, string name)
    {
        if (!pass)
            throw new Exception("FAIL " + name);
        lock (log) log.WriteLine("PASS " + name);
    }
    static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
        timer.Tick += (o, e) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    public static int Exercise()
    {
        int page = 1;
        var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center,
                                       VerticalAlignment = VerticalAlignment.Center };
        var w = new Window { Content = content, WindowState = WindowState.Maximized,
                             Background = System.Windows.Media.Brushes.White, Title = "Aster test pages" };
        var title =
            new TextBlock { FontSize = 36, HorizontalAlignment = HorizontalAlignment.Center, Text = "Page viewer" };
        var number = new TextBlock { FontSize = 125, FontWeight = FontWeights.Bold,
                                     HorizontalAlignment = HorizontalAlignment.Center };
        var box = new Border { Child = number, Padding = new Thickness(70, 60, 70, 60),
                               Margin = new Thickness(0, 30, 0, 30) };
        var next = new Button { Content = "Next page", Height = 112, Width = 440, FontSize = 39 };
        content.Children.Add(title);
        content.Children.Add(box);
        content.Children.Add(next);
        Action update = () =>
        {
            number.Text = page + " of 19";
            box.Background =
                page % 2 == 0 ? System.Windows.Media.Brushes.LightCyan : System.Windows.Media.Brushes.Lavender;
            next.Content = page == 19 ? "Finished" : "Next page";
            next.IsEnabled = page < 19;
            if (page == 19)
                title.Text = "Final page   •   Iris";
        };
        next.Click += (o, e) =>
        {
            if (page < 19)
                page++;
            update();
        };
        update();
        w.ShowDialog();
        return 0;
    }
    static void TestMemory()
    {
        var m = new TaskMemory();
        var s = new Step { op = "click", x = 300, y = 300, target = "Next" };
        for (int i = 0; i < 1000; i++)
        {
            m.Observe();
            var grid = new byte[160 * 96];
            for (int j = 0; j < 160; j++)
                grid[j] = (byte)(i * 19 % 250);
            m.Check(s, "Page viewer", "Next", grid);
            m.Record("Page #" + i + " " + new string('a', 1024), "Test");
            if (m.Context.Length > 5500 || !m.Context.Contains("Page #" + i + " "))
                throw new Exception("History lost last action or exceeded budget.");
        }
        Check(m.Actions == 1000 && m.Compactions > 60,
              "1,000 changing screens, bounded history and repeated compaction");
        bool stall = false;
        try
        {
            for (int i = 0; i < 5; i++)
                m.Check(s, "Page viewer", "Next", new byte[160 * 96]);
        }
        catch (InvalidOperationException)
        {
            stall = true;
        }
        Check(stall, "unchanged screen loop stopped");
        bool blocked = false;
        try
        {
            Aster.EnforceMode(true, s);
        }
        catch (InvalidOperationException)
        {
            blocked = true;
        }
        Check(blocked, "view-only mode rejects clicks before dispatch");
        var plan = new TaskMemory();
        plan.Observe();
        plan.Update(new Step { op = "click", plan = new[] { "Open settings", "Find the theme", "Switch to dark" },
                               memo = "Theme lives under Personalization", progress = 1 });
        var press = new Step { op = "click", x = 10, y = 10 };
        plan.Record(TaskMemory.Verb(press, "Apply"), "Settings", false);
        plan.Record(TaskMemory.Verb(press, "Apply"), "Settings", false);
        var context = plan.Context;
        Check(context.Contains("1 of 3 done") && context.Contains("Personalization") &&
                  context.Contains("NO VISIBLE CHANGE") && context.Contains("Warning: Clicked “Apply”"),
              "plan, notes and no-change warnings reach the model");
        Check(TaskMemory.Intent(press, "Delete") == "Click “Delete”", "approval prompt wording");
    }
    static void TestLauncher()
    {
        Check(Desktop.Valid("key", "ctrl+shift+esc", 0, 0) == 1 && Desktop.Valid("key", "win", 0, 0) == 1 &&
                  Desktop.Valid("key", "alt+tab", 0, 0) == 1 && Desktop.Valid("key", "f5", 0, 0) == 1 &&
                  Desktop.Valid("key", "address bar", 0, 0) == 1,
              "shortcut chords accepted");
        Check(Desktop.Valid("key", "win+l", 0, 0) == 0 && Desktop.Valid("key", "ctrl+alt+delete", 0, 0) == 0 &&
                  Desktop.Valid("key", "a", 0, 0) == 0 && Desktop.Valid("key", "ctrl+ctrl+a", 0, 0) == 0,
              "lock, secure attention and malformed chords refused");
        var p = Desktop.Parse("Open Task Manager");
        Check(p != null && p.op == "open" && p.arg == "task manager", "open any app parsed locally");
        var watch = Stopwatch.StartNew();
        Launcher.Warm().Wait(20000);
        var tm = Launcher.Find("task manager");
        var edge = Launcher.Find("Windows PowerShell ISE") ?? Launcher.Find("Windows PowerShell");
        log.WriteLine("Launcher " + watch.ElapsedMilliseconds + " ms · Task Manager → " + (tm == null ? "none" : tm.target) +
                      " · PowerShell → " + (edge == null ? "none" : edge.target));
        Check(tm != null && edge != null, "installed apps found by name");
        Check(Launcher.Find("calculator and calculate 17 times 26") == null && Launcher.Find("zzqx frobnicator") == null,
              "sentences and unknown names go to the model");
        var cmd = Launcher.Find("command prompt");
        Check(cmd != null && cmd.system && Guard.Ask(new Step { op = "open", arg = "command prompt", risk = "routine" },
                                                     "Desktop", new Probe(), true),
              "launching command tools needs approval");
        Check(!Guard.Ask(new Step { op = "key", arg = "ctrl+shift+esc", risk = "routine", target = "Desktop" }, "Desktop",
                         new Probe(), true) &&
                  Guard.Ask(new Step { op = "key", arg = "alt+f4", risk = "routine", target = "Window" }, "Notepad",
                            new Probe(), true),
              "routine shortcuts run, closing shortcuts ask");
        var memory = new TaskMemory();
        memory.Tried("Pressed Windows key");
        memory.Tried("Pressed Windows key");
        Check(memory.Tries("Pressed Windows key") == 2, "repeated ineffective action tracked");
    }
    static void TestGuard()
    {
        var click = new Step { op = "click", arg = "", risk = "routine", target = "OK", x = 5, y = 5 };
        Check(!Guard.Ask(click, "Notepad", new Probe { name = "OK", role = "Button",
                                                        context = "Notepad · Cannot find \"zebra\" · OK" }, true),
              "OK on an informational dialog runs automatically");
        Check(Guard.Ask(click, "Notepad", new Probe { name = "OK", role = "Button",
                                                       context = "Delete file · Permanently delete report.docx? · OK" },
                        true),
              "OK confirming a deletion needs approval");
        Check(Guard.Ask(click, "Notepad", new Probe { name = "OK", role = "Button", context = "" }, true),
              "OK with an unreadable dialog needs approval");
        Check(Guard.Ask(click, "Notepad", new Probe { name = "Don't save", role = "Button" }, true),
              "Don't save needs approval");
        var link = new Step { op = "click", arg = "", risk = "routine", target = "Next page", x = 5, y = 5 };
        Check(Guard.Ask(link, "Checkout - Example Shop", new Probe { name = "Next page", role = "Hyperlink" }, true),
              "clicks on a payment page need approval");
        var card = new Step { op = "type", arg = "4111 1111 1111 1111", risk = "routine", target = "Field" };
        Check(Guard.Ask(card, "Form", new Probe { name = "Card", role = "Edit", singleLine = true }, true),
              "typing a card number needs approval");
        var enter = new Step { op = "key", arg = "enter", risk = "routine", target = "Email" };
        Check(Guard.Ask(enter, "Sign up - Browser", new Probe { name = "Email address", role = "Edit", singleLine = true },
                        true),
              "Enter in a form field needs approval");
        Check(!Guard.Ask(enter, "Search - Browser", new Probe { name = "Search", role = "Edit", singleLine = true },
                         true),
              "Enter in a search box runs automatically");
        var calc = new Step { op = "type", arg = "17*26", risk = "routine", target = "Display" };
        Check(!Guard.Ask(calc, "Calculator", new Probe { name = "Display is 0", role = "Text" }, true),
              "calculator input runs automatically");
        var arrow = new Step { op = "click", arg = "", risk = "routine", target = "Show hidden icons", x = 5, y = 5 };
        Check(!Guard.Ask(arrow, "", new Probe { role = "Pane" }, true) &&
                  !Guard.Ask(arrow, "", new Probe { name = "Show Hidden Icons", role = "Button" }, true),
              "hidden icons arrow runs automatically, labelled or not");
        arrow.risk = "uncertain";
        Check(!Guard.Ask(arrow, "", new Probe { name = "Show Hidden Icons", role = "Button" }, true) &&
                  Guard.Ask(arrow, "", new Probe { role = "Pane" }, true),
              "an unsure model is overruled only by a real harmless label");
        arrow.risk = "routine";
        foreach (var label in new[] { "Delete", "Send", "Buy now", "OK", "Yes", "Install" })
        {
            arrow.target = label;
            Check(Guard.Ask(arrow, "App", new Probe { role = "Pane" }, true), "unlabelled control described as " + label + " asks");
        }
        arrow.target = "Item";
        Check(!Guard.Ask(arrow, "", new Probe { name = "Windows Security - 1 running window", role = "Button" }, true) &&
                  !Guard.Ask(arrow, "Settings", new Probe { name = "Privacy & security", role = "ListItem" }, true) &&
                  !Guard.Ask(arrow, "Notepad", new Probe { name = "Close", role = "Button" }, true),
              "taskbar buttons, settings sections and closing a window run automatically");
        Check(Guard.Ask(arrow, "Files", new Probe { name = "Delete", role = "ListItem" }, true) &&
                  Guard.Ask(arrow, "Files", new Probe { name = "Restart", role = "ListItem" }, true) &&
                  Guard.Ask(arrow, "App", new Probe { name = "Delete pinned", role = "Button" }, true),
              "destructive list entries still ask");
        var save = new Step { op = "key", arg = "ctrl+s", risk = "routine", target = "Editor" };
        Check(!Guard.Ask(save, "Notepad", new Probe(), true, true, "type hello and save the file") &&
                  Guard.Ask(save, "Notepad", new Probe(), true, true, "type hello") &&
                  Guard.Ask(save, "Notepad", new Probe(), true, true, "type hello but don't save it"),
              "saving asks unless the user asked for it");
        var field = new Step { op = "type", arg = "hello", risk = "routine", target = "Password" };
        Check(Guard.Ask(field, "App", new Probe(), true), "unlabelled password field asks");
    }
    static void TestUpdates()
    {
        var hash = new string('a', 64);
        Func<string, string, string, string, string> feed = (tag, name, url, digest) =>
            "{\"tag_name\":\"" + tag + "\",\"body\":\"Aster\\n\\n**New**\\n- [Fast](https://x.y) <b>one</b>\\n\\n**Install**\\nstuff\",\"assets\":[{\"name\":\"" + name +
            "\",\"size\":2551296,\"digest\":\"" + digest + "\",\"browser_download_url\":\"" + url + "\"}]}";
        const string home = "https://github.com/xilostef/aster/releases/download/v1.3/Aster-Setup-1.3.exe";
        var r = Updates.Parse(feed("v1.3", "Aster-Setup-1.3.exe", home, "sha256:" + hash));
        Check(r != null && r.version == "1.3" && r.hash == hash && r.size == 2551296 && r.notes.Contains("• Fast <b>one</b>") && !r.notes.Contains("stuff"),
              "release read from GitHub's answer");
        Check(Updates.Parse(feed("v1.3", "Aster-Setup-1.3.exe", "https://evil.example/Aster-Setup-1.3.exe", "sha256:" + hash)) == null &&
                  Updates.Parse(feed("v1.3", "Aster-Setup-1.3.exe", home, "")) == null &&
                  Updates.Parse(feed("v1.3", "Other.exe", home, "sha256:" + hash)) == null &&
                  Updates.Parse(feed("nightly", "Aster-Setup-1.3.exe", home, "sha256:" + hash)) == null && Updates.Parse("{}") == null,
              "installers from elsewhere or without a checksum are refused");
        Check(Updates.Newer("1.3", "1.2") && Updates.Newer("1.10", "1.9") && Updates.Newer("1.2.1", "1.2") && !Updates.Newer("1.2", "1.2.0") &&
                  !Updates.Newer("1.1", "1.2"),
              "versions compared as numbers");
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "abc");
        var good = new Release { size = 3, hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" };
        Check(Updates.Matches(file, good) && !Updates.Matches(file, new Release { size = 3, hash = hash }), "download checksum verified");
        File.Delete(file);
        Check(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString() == Build.Full && Build.Full.StartsWith(Build.Version + "."),
              "one version everywhere");
    }
    static void TestHandy()
    {
        Func<string, string> answer = t => { var k = Butler.Find(t); return k == null ? null : k.kind == "answer" ? k.text : "[" + k.kind + (k.text == "" ? "" : " " + k.text) + "]"; };
        foreach (var pair in new[] {
                     new[] { "What is 17 times 26?", "That is 442." }, new[] { "15% of 80", "That is 12." }, new[] { "calculate (2 + 3) * 4.5", "That is 22.5." },
                     new[] { "what's 1,250 divided by 8", "That is 156.25." }, new[] { "What is seven times eight?", "That is 56." },
                     new[] { "what is the square root of 144", "That is 12." }, new[] { "square root of 144", "That is 12." }, new[] { "2 to the power of 10", "That is 1,024." },
                     new[] { "what is 5 divided by 0", "That has no answer." }, new[] { "-2^2", "That is -4." }, new[] { "0.1 + 0.2", "That is 0.3." },
                     new[] { "12 squared", "That is 144." }, new[] { "2026-12-23", null }, new[] { "555-1234", null }, new[] { "24/7", null }, new[] { "42", null },
                     new[] { "Open Calculator and calculate 17 times 26", null }, new[] { "what is 5 plus tax", null },
                     new[] { "Convert 5 miles to km", "5 miles is 8.05 kilometers." }, new[] { "what is 70 fahrenheit in celsius", "70 degrees Fahrenheit is 21.11 degrees Celsius." },
                     new[] { "How many ounces are in 2 pounds?", "2 pounds is 32 ounces." }, new[] { "how many feet in a mile", "1 mile is 5,280 feet." },
                     new[] { "convert 5 miles to kg", null }, new[] { "convert this file to pdf", null }, new[] { "how many files are in my documents", null },
                     new[] { "Minimize this window", "[window minimize]" }, new[] { "close this", "[window close]" }, new[] { "snap it to the left", "[window left]" },
                     new[] { "maximise the window", "[window maximize]" }, new[] { "close the door app now", null }, new[] { "close Notepad", null }, new[] { "show my desktop", "[desktop]" },
                     new[] { "lock my computer", "[lock]" }, new[] { "take a screenshot", "[shot]" }, new[] { "do that again", "[again]" },
                     new[] { "check for updates", "[check]" }, new[] { "update yourself", "[upgrade]" }, new[] { "update my resume", null }, new[] { "what version are you", "[version]" } })
            Check(answer(pair[0]) == pair[1], "quick: " + pair[0] + " → " + (answer(pair[0]) ?? "model"));
        var now = new DateTime(2026, 12, 23, 14, 30, 0);
        foreach (var pair in new[] {
                     new[] { "Remind me at 5 pm to stretch.", "12-23 17:00", "stretch" }, new[] { "remind me to call Mom at 5:30", "12-23 17:30", "call Mom" },
                     new[] { "remind me tomorrow at 9 to pay rent", "12-24 09:00", "pay rent" }, new[] { "Set an alarm for 7 am", "12-24 07:00", "" },
                     new[] { "remind me to leave at 2", "12-24 02:00", "leave" }, new[] { "set an alarm for 23:15", "12-23 23:15", "" }, new[] { "wake me up at 6:45 tomorrow", "12-24 06:45", "" },
                     new[] { "remind me at noon to eat", "12-24 12:00", "eat" }, new[] { "remind me to buy 5", "", "" }, new[] { "remind me at 25 to go", "", "" } })
        {
            var k = Butler.Find(pair[0], now);
            var got = k == null || k.at == null ? "" : k.at.Value.ToString("MM-dd HH:mm");
            Check(got == pair[1] && (k == null || k.note == pair[2]), "reminder: " + pair[0] + " → " + got + (k == null ? "" : " / " + k.note));
        }
        var utc = DateTime.UtcNow;
        Check(Aster.Due(new Aster.Reminder { note = "stretch", due = utc }, utc) == "A reminder: stretch." &&
                  Aster.Due(new Aster.Reminder { note = "stretch", due = utc.AddHours(-3) }, utc).Contains("It was due at"),
              "late reminders say when they were due");
        var m = new TaskMemory { Before = TaskMemory.Earlier(new[] { new[] { "draw a house in Paint", "A house has been drawn." } }) };
        Check(m.Context.Contains("“draw a house in Paint” → A house has been drawn.") && new TaskMemory().Context.StartsWith("Observation"),
              "a follow-up sees the previous task");
        var plain = Launcher.Find("notepad", true);
        var fresh = Launcher.Find("a new notepad", true);
        Check(plain != null && !plain.fresh && fresh != null && fresh.fresh && fresh.target == plain.target && Launcher.Find("a new idea", true) == null,
              "a new Notepad opens another window");
    }
    static void TestButler()
    {
        string rest;
        foreach (var t in new[] { "Hey, Aster.", "Hey Astor", "hey aster open Notepad", "Hey, Esther!" })
            Check(Phrases.Match(t, false, out rest) == Call.Name, "Aster mode wakes on: " + t);
        foreach (var t in new[] { "Aster.", "Hey Astrid.", "Hey mister", "Jarvis", "Hey Jarvis.", "Wake up, daddy's home.", "Esther called me.", "Aster is a flower", "Hey there" })
            Check(Phrases.Match(t, false, out rest) == Call.None, "Aster mode ignores: " + t);
        foreach (var t in new[] { "Jarvis.", "Hey, Jarvis", "Jarvis, open Notepad" })
            Check(Phrases.Match(t, true, out rest) == Call.Name, "Jarvis mode wakes on: " + t);
        foreach (var t in new[] { "Wake up, daddy's home.", "Wake up! Daddy’s home", "Jarvis, wake up. Daddy's home." })
            Check(Phrases.Match(t, true, out rest) == Call.Home, "welcome phrase: " + t);
        foreach (var t in new[] { "Hey Aster.", "I asked Jarvis about it", "Wake up early tomorrow" })
            Check(Phrases.Match(t, true, out rest) == Call.None, "Jarvis mode ignores: " + t);
        Check(Phrases.Strip("Hey Aster, open Notepad.") == "open Notepad." && Phrases.Strip("Yes, sir? Open Paint", true) == "Open Paint" &&
                  Phrases.Strip("Jarvis.") == "",
              "wake phrase and own reply removed from commands");
        foreach (var pair in new[] {
                     new[] { "Opened Calculator.", "Opened Calculator, sir." },
                     new[] { "It is 9.5 GB. Anything else?", "It is 9.5 GB, sir. Anything else, sir?" },
                     new[] { "Right away, sir.", "Right away, sir." }, new[] { "The answer is 442", "The answer is 442, sir." },
                     new[] { "Dr. Smith wrote. It is 5 PM.", "Dr. Smith wrote, sir. It is 5 PM, sir." },
                     new[] { "See example.com for more!", "See example.com for more, sir!" } })
            Check(Butler.Sir(pair[0]) == pair[1], "sir: " + pair[1] + " / " + Butler.Sir(pair[0]));
        Func<string, string> kind = t => { var k = Butler.Find(t); return k == null ? "" : k.kind; };
        foreach (var pair in new[] {
                     new[] { "Wake up, daddy's home!", "home" }, new[] { "Good morning.", "greet" }, new[] { "Status report", "status" },
                     new[] { "Run diagnostics.", "status" }, new[] { "Thank you, Jarvis.", "thanks" }, new[] { "Mute", "mute" },
                     new[] { "Set the volume to 40%", "volume" }, new[] { "Turn it up", "louder" }, new[] { "Pause the music", "media" },
                     new[] { "Next song.", "media" }, new[] { "Turn on Jarvis mode", "persona" }, new[] { "Cancel the timer", "untimer" },
                     new[] { "What's the date?", "date" }, new[] { "volume 400", "" }, new[] { "Play music on Spotify", "" },
                     new[] { "Open the status report document", "" }, new[] { "Remind me to call mom tomorrow", "" } })
            Check(kind(pair[0]) == pair[1], "skill: " + pair[0] + " → " + kind(pair[0]));
        foreach (var pair in new[] {
                     new[] { "Set a timer for 5 minutes", "5 minutes", "" }, new[] { "set a twenty five minute timer", "25 minutes", "" },
                     new[] { "Remind me in an hour to call Mom", "1 hour", "call Mom" }, new[] { "Remind me to stretch in 90 seconds.", "1 minute and 30 seconds", "stretch" },
                     new[] { "please set a timer for half an hour", "30 minutes", "" }, new[] { "set a timer for 1 hour and 10 minutes for the oven", "1 hour and 10 minutes", "the oven" } })
        {
            var k = Butler.Find(pair[0]);
            Check(k != null && Butler.Span(k.span) == pair[1] && k.note == pair[2],
                  "timer: " + pair[0] + " → " + (k == null ? "none" : Butler.Span(k.span) + " / " + k.note));
        }
        log.WriteLine("Status: " + Butler.Status(true));
        int volume = Butler.Volume();
        Check(volume >= 0 && volume <= 100, "speaker volume read");
    }
    // Hey Jarvis, then a command, through the wake engine, voice activity endpointing and Whisper.
    static byte[] Spoken(params object[] parts)
    {
        using (var all = new MemoryStream())
        {
            foreach (var part in parts)
            {
                if (part is double)
                {
                    var quiet = new byte[(int)((double)part * Ear.Rate) * 2];
                    all.Write(quiet, 0, quiet.Length);
                    continue;
                }
                using (var wav = British.Render((string)part))
                {
                    var pcm = Ear.Resample(wav);
                    all.Write(pcm, 0, pcm.Length);
                }
            }
            return all.ToArray();
        }
    }
    static string Converse(Ear ear, int seconds, string who = "")
    {
        var heard = new ManualResetEventSlim();
        Task<byte[]> capture = null;
        ear.Heard += () =>
        {
            capture = ear.Listen(CancellationToken.None, 5, 3);
            heard.Set();
        };
        ear.Compared += t => { lock (log) log.WriteLine("  compared" + who + ": " + t); };
        ear.Armed = true;
        double top = 0;
        int scores = 0;
        var watch = Stopwatch.StartNew();
        using (ear.Scored(v =>
                          {
                              top = Math.Max(top, v);
                              scores++;
                          }))
            if (!heard.Wait(seconds * 1000))
            {
                lock (log) log.WriteLine("No wake: " + scores + " frames scored in " + watch.ElapsedMilliseconds + " ms, peak " +
                              top.ToString("0.00") + ", dropped " + ear.Dropped);
                return null;
            }
        if (!capture.Wait(15000) || capture.Result == null)
            return "";
        return Whisper.Transcribe(capture.Result, CancellationToken.None).GetAwaiter().GetResult();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    static extern int waveOutGetNumDevs();
    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int waveOutGetDevCaps(IntPtr id, ref OutCaps caps, int size);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,
                                                 CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    struct OutCaps
    {
        public ushort mid, pid;
        public uint version;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr,
                                                  SizeConst = 32)]
        public string name;
        public uint formats;
        public ushort channels, reserved;
        public uint support;
    }
    public static int Voice(string path)
    {
        using (log = new StreamWriter(path))
            try
            {
                for (int i = 0; i < 4; i++)
                    TestVoice();
                return 0;
            }
            catch (Exception e)
            {
                log.WriteLine(e);
                return 1;
            }
            finally
            {
                Whisper.Close();
                British.Release(TimeSpan.Zero);
            }
    }
    static void TestVoice()
    {
        if (!Ear.Available || !Whisper.Available || !British.Available)
        {
            log.WriteLine("SKIP modern voice (models not installed)");
            return;
        }
        var audio = Spoken(1.0, "Hey Jarvis.", 0.35, "Open Calculator and multiply seventeen by twenty six.", 1.6);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string text;
        using (var ear = new Ear(new MemoryStream(audio)) { Persona = true }) text = Converse(ear, 20);
        log.WriteLine("Transcript " + text + " (" + watch.ElapsedMilliseconds + " ms incl. Whisper load)");
        Check(text != null, "Hey Jarvis wakes the openWakeWord engine");
        Check(text != null && text.ToLowerInvariant().Contains("calculator") &&
                  (text.Contains("17") || text.ToLowerInvariant().Contains("seventeen")),
              "command after the wake word transcribed by Whisper");
        var other = Spoken(0.8, "Open the harvest calendar for Thursday.", 1.2);
        using (var ear = new Ear(new MemoryStream(other))) text = Converse(ear, 8);
        Check(text == null, "ordinary speech does not wake Aster");
        // Real device path: play into the VB-Audio cable and listen on its recording side.
        var cable = Microphone.Devices().FirstOrDefault(d => d.StartsWith("CABLE Output"));
        int output = -1;
        for (int i = 0; i < waveOutGetNumDevs(); i++)
        {
            var caps = new OutCaps();
            if (waveOutGetDevCaps((IntPtr)i, ref caps, System.Runtime.InteropServices.Marshal.SizeOf(caps)) == 0 &&
                caps.name.StartsWith("CABLE Input"))
                output = i;
        }
        if (cable != null && output >= 0)
        {
            double peak = 0;
            int cableDropped = 0;
            var saved = Microphone.Selected;
            Microphone.Selected = cable;
            try
            {
                using (var ear = new Ear { Persona = true })
                using (ear.Scored(v => peak = Math.Max(peak, v)))
                using (var player = new NAudio.Wave.WaveOutEvent { DeviceNumber = output })
                using (var source = new NAudio.Wave.RawSourceWaveStream(new MemoryStream(audio),
                                                                         new NAudio.Wave.WaveFormat(Ear.Rate, 16, 1)))
                {
                    Thread.Sleep(600);
                    player.Init(source);
                    player.Play();
                    text = Converse(ear, 20);
                    cableDropped = ear.Dropped;
                }
            }
            finally
            {
                Microphone.Selected = saved;
            }
            log.WriteLine("Cable transcript " + text + " · peak wake score " + peak.ToString("0.00") + " · dropped " +
                          cableDropped);
            Check(text != null && text.ToLowerInvariant().Contains("calculator"),
                  "wake word and command through a real Windows recording device");
        }
        else
            log.WriteLine("SKIP virtual cable path (VB-Audio cable not found)");
        // The chosen microphone must deliver live samples, not silence from a muted or missing device.
        double loudest = 0;
        int buffers = 0;
        using (new Meter(Microphone.Selected, v =>
                         {
                             buffers++;
                             loudest = Math.Max(loudest, v);
                         })) Thread.Sleep(1500);
        log.WriteLine("Microphone " + Microphone.Selected + ": " + buffers + " buffers, peak level " +
                      loudest.ToString("0.00000"));
        Check(buffers >= 15 && loudest > 0, "selected microphone delivers live audio");
    }
    // Installed Windows voices give the phrases more than one speaker.
    static byte[] Voiced(string voice, params object[] parts)
    {
        if (voice == null)
            return Spoken(parts);
        using (var all = new MemoryStream())
        {
            foreach (var part in parts)
            {
                if (part is double)
                {
                    var quiet = new byte[(int)((double)part * Ear.Rate) * 2];
                    all.Write(quiet, 0, quiet.Length);
                    continue;
                }
                using (var v = new SpeechSynthesizer())
                using (var wav = new MemoryStream())
                {
                    v.SelectVoice(voice);
                    v.SetOutputToWaveStream(wav);
                    v.Speak((string)part);
                    v.SetOutputToNull();
                    wav.Position = 0;
                    var pcm = Ear.Resample(wav);
                    all.Write(pcm, 0, pcm.Length);
                }
            }
            return all.ToArray();
        }
    }
    static void TestPhrases()
    {
        var voices = new System.Collections.Generic.List<string> { null };
        using (var v = new SpeechSynthesizer())
            voices.AddRange(v.GetInstalledVoices().Where(x => x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName == "en")
                                .Select(x => x.VoiceInfo.Name).Take(3));
        // The voices are independent, so they run side by side.
        System.Threading.Tasks.Parallel.ForEach(voices, voice =>
        {
            string who = " (" + (voice ?? "Piper") + ")", text;
            using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0, "Hey, Aster.", 1.3, "Open Notepad.", 1.6))) { Pace = 40 })
                text = Converse(ear, 12, who);
            lock (log) log.WriteLine("Hey Aster, pause" + who + ": " + text);
            Check(text != null && text.ToLowerInvariant().Contains("notepad"), "Hey Aster, then a command" + who);
            using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0, "Hey Aster, open the calculator please.", 1.6))) { Pace = 40 })
                text = Converse(ear, 12, who);
            lock (log) log.WriteLine("Hey Aster, one breath" + who + ": " + text);
            Check(text != null && text.ToLowerInvariant().Contains("calculator"), "Hey Aster and command in one breath" + who);
            using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0, "Jarvis.", 1.3, "Open Notepad.", 1.6))) { Persona = true, Pace = 40 })
                text = Converse(ear, 12, who);
            lock (log) log.WriteLine("Jarvis" + who + ": " + text);
            Check(text != null && text.ToLowerInvariant().StartsWith("open note"), "Jarvis alone, then a command" + who);
            using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0, "Wake up, daddy's home.", 1.6))) { Persona = true, Pace = 40 })
            {
                text = Converse(ear, 12, who);
                Check(text != null && ear.Home, "Wake up, daddy's home" + who);
            }
            using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0, "Hey Jarvis.", 1.5, "Jarvis.", 1.5))) { Pace = 40 })
                Check(Converse(ear, 9, who) == null, "Jarvis is ignored while the switch is off" + who);
        });
    }
    static Verdict Judge(string command)
    {
        string why;
        return Commands.Classify(command, out why);
    }
    static void TestCommands()
    {
        foreach (var c in new[] {
                     "Get-Process | Sort-Object WS -Descending | Select-Object -First 5 Name, WS", "ipconfig /all",
                     "Get-ChildItem $env:USERPROFILE\\Downloads -Recurse | Where-Object { $_.Length -gt 100MB } | Measure-Object",
                     "(Get-ChildItem \"$env:USERPROFILE\\Documents\").Count", "hostname", "whoami", "Get-Date",
                     "Get-Volume | Select DriveLetter, @{n='FreeGB';e={[math]::Round($_.SizeRemaining/1GB,1)}}",
                     "Get-CimInstance Win32_OperatingSystem | Select-Object LastBootUpTime" })
        {
            string why;
            Check(Commands.Classify(c, out why) == Verdict.Read, "read-only: " + c + " " + why);
        }
        foreach (var c in new[] {
                     "Remove-Item C:\\temp\\a.txt", "Get-Process notepad | Stop-Process", "Get-Process | ForEach-Object Kill",
                     "Get-Process | % { $_.Kill() }", "ipconfig /release", "Get-Date > C:\\x.txt", "& notepad",
                     "[IO.File]::Delete('C:\\x')", "Get-Content \\\\server\\share\\a", "gc //server/share",
                     "Get-ChildItem -Path:\\\\server\\s", "Get-Process -ComputerName pc2", "Get-Process -Comp pc2",
                     "Get-Content \"\\$('\\server\\x')\"", "Get-Content ('\\' + '\\server\\x')",
                     "Get-Content \"$null\\\\server\\x\"", "Get-Content ('{0}{0}server' -f '\\')", "$x = 5; Get-Date",
                     "Get-Content ~\\.ssh\\config", "dir env:", "Get-ChildItem | Select @{n='a';e={Remove-Item $_}}",
                     "Get-CimInstance Win32_Product", "winget install x", "cmd /c dir", "New-Item a.txt",
                     "Get-Date; Restart-Computer", "function gc {}; gc x", "Get-Content a.txt -Wait", "whoami | Out-File x",
                     ". .\\a.ps1", "Start-Process calc", "Get-Item x | ForEach-Object -MemberName Delete", "Get-Clipboard",
                     "dir (", "nslookup a.b" })
            Check(Judge(c) == Verdict.Ask, "asks first: " + c);
        foreach (var c in new[] { "Remove-Item C:\\ -Recurse", "del $env:USERPROFILE -Recurse", "rd C:\\Windows\\System32",
                                  "Format-Volume -DriveLetter D", "Set-ExecutionPolicy Bypass", "", "dir \u202e x" })
            Check(Judge(c) == Verdict.Refuse, "refused: " + c);
        // Each command is a separate process, so these run side by side.
        var quoting = Commands.Run("Write-Output \"a b\" 'c\"d' # note", CancellationToken.None);
        var unicode = Commands.Run("Write-Output 'é ✓'", CancellationToken.None);
        var missing = Commands.Run("Get-Item C:\\nope-aster", CancellationToken.None);
        var slow = Commands.Run("Start-Sleep 30", CancellationToken.None, 2);
        var watch = Stopwatch.StartNew();
        bool cancelled = false;
        try
        {
            using (var stop = new CancellationTokenSource(1200))
                Commands.Run("cmd /c ping -n 30 127.0.0.1", stop.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        Check(cancelled && watch.ElapsedMilliseconds < 6000, "F8 stops a running command and its children");
        Check(quoting.Result.code == 0 && quoting.Result.output.Contains("a b") && quoting.Result.output.Contains("c\"d"),
              "command output and quoting");
        Check(unicode.Result.output == "é ✓", "command output keeps Unicode");
        Check(missing.Result.output.Contains("nope-aster"), "command errors reach the model");
        Check(slow.Result.timedOut && slow.Result.ms < 8000, "slow command stopped");
    }
    static void TestLines()
    {
        var s = Planner.ParseLines("plan: 1. open site; read price; compare\nat: 1\nmemo: price is $5\nkey|address bar|r|Ctrl+L\n" +
                                   "type|address bar|r|a|b.com\nkey|address bar|r|enter");
        Check(s.op == "key" && s.arg == "ctrl+l" && s.then.Count == 2 && s.then[0].arg == "a|b.com" && s.plan.Length == 3 &&
                  s.plan[0] == "open site" && s.progress == 1 && s.memo == "price is $5",
              "short answer with plan, notes and follow-ups parsed");
        s = Planner.ParseLines("type|Calculator|r|17*26=\nkey|Calculator|r|enter\ntype|Calculator|r|17*26=\nkey|Calculator|r|enter");
        Check(s.then.Count == 0, "repeated follow-ups dropped");
        s = Planner.ParseLines("run|Get-Process | Sort-Object WS");
        Check(s.op == "run" && s.arg == "Get-Process | Sort-Object WS", "command with pipes parsed");
        s = Planner.ParseLines("click|500|20|Delete|c");
        Check(s.x == 500 && s.y == 20 && s.risk == "consequential" && s.target == "Delete", "pointer line parsed");
        s = Planner.ParseLines("draw|house|rect 350 480 600 760; line 320 480 475 300 630 480; circle 800 200 40; curve 100 900 300 880 500 900");
        s.Place(2.56, 1.44);
        var box = s.strokes[0];
        var round = s.strokes[2];
        Check(s.strokes.Count == 4 && box.Length == 5 && box[0] == box[4] && box[0].X == 896 && box[2].Y == 1094 &&
                  round.Max(p => p.X) - round.Min(p => p.X) == round.Max(p => p.Y) - round.Min(p => p.Y),
              "drawing parsed, placed on the screen, circles round");
        s = Planner.ParseLines("click|900|80|Red|r\ndraw|roof|line 320 480 475 300 630 480");
        Check(s.op == "click" && s.then.Count == 1 && s.then[0].op == "draw", "pick a colour and draw in one answer");
        s = Planner.ParseLines("drag|100|200|300|400|Volume slider|r");
        s.Place(2, 1);
        Check(s.strokes.Count == 1 && s.strokes[0][0].X == 200 && s.strokes[0][1].X == 600 && s.strokes[0][1].Y == 400, "drag parsed");
        s = Planner.ParseLines("type|Text editor|r|Roses are red,¶Violets are blue.¶");
        Check(s.arg == "Roses are red,\nViolets are blue.", "text with several lines parsed");
        var paint = new Step { op = "draw", risk = "routine", target = "house" };
        paint.arg = "rect 10 10 20 20";
        paint.Place(1, 1);
        Check(!Guard.Ask(paint, "Untitled - Paint", new Probe { role = "Pane" }, true) &&
                  Guard.Ask(new Step { op = "drag", risk = "routine", target = "report.docx" }, "Documents", new Probe { name = "report.docx", role = "ListItem" }, true),
              "drawing runs directly, dragging a file asks");
        var write = new Step { op = "type", arg = "The sea is vast" };
        var page = new Probe { role = "Document", name = "Text editor" };
        Check(Guard.Intrudes(write, "*README.md - Notepad", page, "open notepad and write a poem") == "README.md" &&
                  Guard.Intrudes(write, "Untitled - Notepad", page, "open notepad and write a poem") == null &&
                  Guard.Intrudes(write, "README.md - Notepad", page, "write a poem in the readme") == null &&
                  Guard.Intrudes(write, "README.md - Notepad", page, "add a poem here") == null,
              "never writes into an open file the task did not mention");
        var store = new Step { op = "key", arg = "ctrl+s" };
        Check(Guard.Unasked(store, "write a hello world script in rust") && !Guard.Unasked(store, "write a script and save it") &&
                  !Guard.Unasked(store, "write hello world to main.rs"),
              "saving nobody asked for is skipped");
        int bad = 0;
        foreach (var t in new[] { "", "click|a|b|c|r", "hack|x", "type|a|r|x\nclick|1|1|a|r", "memo: only", "draw|x|rect 1 2 3", "draw|x|star 1 2 3 4", "drag|1|2|3|a|r" })
            try
            {
                Planner.ParseLines(t);
            }
            catch (Exception)
            {
                bad++;
            }
        Check(bad == 8, "malformed short answers rejected");
        var a = new byte[160 * 96];
        var b = new byte[160 * 96];
        for (int i = 3000; i < 3400; i++)
            b[i] = 90;
        var mask = Frame.Moving(a, b);
        var c = (byte[])b.Clone();
        for (int i = 3000; i < 3400; i++)
            c[i] = 200;
        Check(Frame.Difference(b, c) > 7 && Frame.Difference(b, c, mask) == 0, "video and live views do not count as change");
        c[9000] = 99;
        Check(Frame.Difference(b, c, mask) == 1, "changes elsewhere still count");
    }
    // The parts are independent, so tools/test.ps1 runs them at the same time.
    public static int Run(string path, string part = null)
    {
        using (log = new StreamWriter(path))
        {
            log.AutoFlush = true;
            try
            {
                if (part == null || part == "logic")
                    Logic();
                if (part == null || part == "voice")
                    Voices();
                if (part == null || part == "phrases")
                    try
                    {
                        TestPhrases();
                    }
                    finally
                    {
                        Whisper.Close();
                        British.Release(TimeSpan.Zero);
                    }
                if (part == null || part == "desktop")
                    DesktopParts();
                return 0;
            }
            catch (Exception ex)
            {
                log.WriteLine(ex);
                return 1;
            }
        }
    }
    static void Logic()
    {
                TestMemory();
                TestGuard();
                TestButler();
            TestUpdates();
            TestHandy();
                TestLauncher();
                TestCommands();
                TestLines();
                var q1 = Frame.Quick();
                Check(q1 != null && q1.Any(v => v != 0), "native screen sampling");
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))
                    Check(((Window)XamlReader.Load(stream)).FindName("Root") != null, "WebView host");
                Check(Desktop.Parse("please type Test").arg == "Test", "literal typing");
                var action = new Step { op = "click", arg = "", risk = "routine", target = "Next" };
                Check(!Guard.Ask(action, "Calculator", "Seven", true), "ordinary navigation does not prompt");
                foreach (var label in new[] { "Send", "Delete permanently", "Buy now", "Place order", "Publish",
                                              "Allow", "Share", "Confirm" })
                    Check(Guard.Ask(action, "Test", label, true), "review " + label);
                action.risk = "uncertain";
                Check(Guard.Ask(action, "Test", "Next", true), "review uncertainty");
                Check(Launcher.Find("powershell") != null && Launcher.Find("powershell").system, "command shells marked for approval");
                Check(Desktop.Valid("type", "a\nb", 0, 0) == 1 && Desktop.Valid("type", "a\tb", 0, 0) == 0 && Desktop.Valid("key", "win r", 0, 0) == 0 &&
                          Desktop.Valid("click", "", -1, 0) == 0,
                      "input boundaries");
    }
    static void Voices()
    {
                log.WriteLine("Mic choices " + string.Join(", ", Microphone.Devices()));
                if (Microphone.Devices().Count > 1)
                {
                    var saved = Microphone.Selected;
                    Microphone.Selected = Microphone.Devices()[1];
                    using (var listener = new Wake(null,
                                                   home =>
                                                   {},
                                                   err => log.WriteLine(err)))
                    {
                        Pump();
                        Check(true, "explicit wake device initialized");
                    }
                    using (var timeout = new CancellationTokenSource(750))
                    {
                        try
                        {
                            Speech.Recognize(null, timeout.Token);
                        }
                        catch (OperationCanceledException)
                        {
                        }
                        Check(timeout.IsCancellationRequested, "explicit command input and cancellation");
                    }
                    Microphone.Selected = saved;
                }
                if (British.Available)
                {
                    using (var british = British.Render("Jarvis"))
                    {
                        Check(british.Length > 1000, "British male speech generated by Piper");
                        bool heard = false;
                        using (var listener = new Wake(british, home => heard = true, err => log.WriteLine(err)))
                        {
                            for (int k = 0; k < 20 && !heard; k++)
                                Pump();
                            Check(heard, "Jarvis wake word recognized from British voice");
                        }
                    }
                }
                TestVoice();
                var talker = new Speech();
                var talking = talker.Say(British.Name, "This is a long sentence that keeps going for several seconds so it can be interrupted.");
                for (int k = 0; k < 8; k++)
                    Pump();
                Check(!talking.IsCompleted, "reply is being spoken");
                var hush = Stopwatch.StartNew();
                talker.Quiet();
                long blockedFor = hush.ElapsedMilliseconds;
                for (int k = 0; k < 4 && !talking.IsCompleted; k++)
                    Pump();
                Check(blockedFor < 150 && talking.IsCompleted, "speech stops at once without freezing (" + blockedFor + " ms)");
                var voices = new Speech().Voices();
                log.WriteLine("Voices " + string.Join(", ", voices));
                using (var synth = new Windows.Media.SpeechSynthesis.SpeechSynthesizer()) using (
                    var stream = System.WindowsRuntimeSystemExtensions.AsTask(synth.SynthesizeTextToStreamAsync("Test"))
                                     .GetAwaiter()
                                     .GetResult()) Check(stream.Size > 200, "Windows voice audio generated");
                string spoken;
                using (var wav = new MemoryStream())
                {
                    using (var v = new SpeechSynthesizer())
                    {
                        v.SetOutputToWaveStream(wav);
                        v.Speak("Press tab");
                        v.SetOutputToNull();
                    }
                    wav.Position = 0;
                    spoken = Speech.Recognize(wav, CancellationToken.None);
                }
                log.WriteLine("Transcript " + spoken);
                var cmd = Desktop.Parse(spoken);
                Check(cmd != null && cmd.op == "key" && cmd.arg == "tab", "synthesized voice to intent");
    }
    // The real taskbar: hit testing only sees an unnamed pane there, the guard must find the button itself.
    static void TestTaskbar()
    {
        var bar = System.Windows.Automation.AutomationElement.RootElement.FindFirst(
            System.Windows.Automation.TreeScope.Children,
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ClassNameProperty, "Shell_TrayWnd"));
        var start = bar == null ? null : bar.FindFirst(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.OrCondition(
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "Show Hidden Icons"),
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "Start")));
        if (start == null)
        {
            log.WriteLine("SKIP taskbar labels (taskbar not found)");
            return;
        }
        var r = start.Current.BoundingRectangle;
        var step = new Step { op = "click", risk = "routine", target = start.Current.Name, x = (int)(r.X + r.Width / 2), y = (int)(r.Y + r.Height / 2) };
        var watch = Stopwatch.StartNew();
        var probe = Task.Run(() => Guard.Inspect(step)).GetAwaiter().GetResult();
        log.WriteLine("Taskbar " + start.Current.Name + " → " + probe.name + " · " + probe.role + " in " + watch.ElapsedMilliseconds + " ms");
        Check(probe.name == start.Current.Name && !Guard.Ask(step, "", probe, true), "taskbar button found by name and not questioned");
    }
    // Real mouse strokes on a canvas, a real slider drag and text with several lines.
    static void TestInk()
    {
        var paint = Launcher.Find("ms paint");
        Check(paint != null && paint.target == "mspaint.exe", "ms paint is Paint");
        var ink = new InkCanvas { Height = 240, Background = System.Windows.Media.Brushes.White };
        var slider = new Slider { Maximum = 100, Height = 24, IsMoveToPointEnabled = false };
        var text = new TextBox { Height = 70, AcceptsReturn = true };
        var stack = new StackPanel();
        stack.Children.Add(ink);
        stack.Children.Add(slider);
        stack.Children.Add(text);
        var w = new Window { Title = "Aster drawing test", Width = 420, Height = 400, Left = 60, Top = 60, Content = stack, Topmost = true };
        w.Show();
        Pump();
        var h = new WindowInteropHelper(w).Handle;
        w.Activate();
        Desktop.SetForegroundWindow(h);
        Pump();
        Check(Desktop.GetForegroundWindow() == h, "drawing window focused");
        var o = ink.PointToScreen(new Point(0, 0));
        Func<Step, int> run = s =>
        {
            Desktop.Arm();
            var t = Task.Run(() => Desktop.Do(s, h));
            while (!t.IsCompleted)
                Pump();
            Pump();
            return t.Result;
        };
        var house = new Step { op = "draw", arg = "rect 120 110 280 220; line 100 110 200 30 300 110; circle 340 40 20" };
        house.Place(1, 1);
        house.strokes = house.strokes.Select(p => p.Select(q => new System.Drawing.Point(q.X + (int)o.X, q.Y + (int)o.Y)).ToArray()).ToList();
        var watch = Stopwatch.StartNew();
        int ok = run(house);
        var bounds = ink.Strokes.Count > 0 ? ink.Strokes[0].GetBounds() : Rect.Empty;
        log.WriteLine("Ink " + ink.Strokes.Count + " strokes, first " + bounds + " in " + watch.ElapsedMilliseconds + " ms");
        Check(ok == 1 && ink.Strokes.Count == 3 && Math.Abs(bounds.Left - 120) < 5 && Math.Abs(bounds.Right - 280) < 5 &&
                  Math.Abs(bounds.Bottom - 220) < 5,
              "house drawn on a canvas with the real mouse");
        var a = slider.PointToScreen(new Point(6, 9));
        var b = slider.PointToScreen(new Point(200, 9));
        var drag = new Step { op = "drag", x = (int)a.X, y = (int)a.Y, arg = (int)b.X + " " + (int)b.Y };
        drag.Place(1, 1);
        ok = run(drag);
        Check(ok == 1 && slider.Value > 30 && slider.Value < 70, "slider dragged to " + Math.Round(slider.Value));
        Desktop.Arm();
        Desktop.Halt();
        Check(Desktop.Do(house, h) == 0 && ink.Strokes.Count == 3, "stop blocks drawing");
        text.Focus();
        Pump();
        ok = run(new Step { op = "type", arg = "Roses are red,\nViolets are blue." });
        Check(ok == 1 && text.Text.Replace("\r", "") == "Roses are red,\nViolets are blue.", "text with several lines typed");
        // Longer text is pasted. The clipboard must come back, and a picture on it must survive too.
        var code = "fn main() {\n    println!(\"Hello, world!\");\n}";
        IDataObject mine = null;
        try
        {
            mine = Clipboard.GetDataObject();
        }
        catch
        {
        }
        bool empty = mine == null || mine.GetFormats().Length == 0;
        if (empty)
            Clipboard.SetText("Aster clipboard test");
        var had = Clipboard.ContainsText() ? Clipboard.GetText() : null;
        bool picture = Clipboard.ContainsImage(), files = Clipboard.ContainsFileDropList();
        text.Clear();
        ok = run(new Step { op = "type", arg = code });
        Check(ok == 1 && text.Text.Replace("\r", "") == code, "code pasted exactly");
        Check((had == null || Clipboard.GetText() == had) && Clipboard.ContainsImage() == picture &&
                  Clipboard.ContainsFileDropList() == files,
              "clipboard put back after pasting");
        if (empty)
            Clipboard.Clear();
        text.Clear();
        ok = run(new Step { op = "type", arg = "println!(\"Hi\");" });
        Check(ok == 1 && text.Text == "println!(\"Hi\");", "short text typed exactly");
        // Window commands on this test window, and a screenshot into a temporary folder.
        Action<string> window = what =>
        {
            var act = Task.Run(() => Handy.Window(what, h));
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 500 || !act.IsCompleted)
                Pump();
        };
        w.MinWidth = 100;
        window("maximize");
        bool big = w.WindowState == WindowState.Maximized;
        window("minimize");
        bool small = w.WindowState == WindowState.Minimized;
        window("left");
        var half = System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
        var corner = w.PointToScreen(new Point(0, 0));
        bool left = w.WindowState == WindowState.Normal && Math.Abs(corner.X - half.Left) < 12 && Math.Abs(w.ActualWidth * Scale(w) - half.Width / 2) < 24;
        Check(Handy.Usable(h) && big && small && left, "window maximized, minimized and snapped: " + big + " " + small + " " + left + " " + w.WindowState + " " + corner + " " + w.ActualWidth * Scale(w) + " in " + half);
        var shots = Path.Combine(Path.GetTempPath(), "aster-shot-" + Guid.NewGuid().ToString("N"));
        var shot = Handy.Screenshot(shots);
        using (var image = System.Drawing.Image.FromFile(shot)) Check(image.Width >= Desktop.GetSystemMetrics(0), "screenshot saved");
        Directory.Delete(shots, true);
        window("close");
        Check(!Handy.Exists(h), "window closed by command");
    }
    static double Scale(Window w)
    {
        return PresentationSource.FromVisual(w) == null ? 1 : PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice.M11;
    }
    static void DesktopParts()
    {
                var cmd = Desktop.Parse("press tab");
                var a = new TextBox { Height = 50 };
                var b = new TextBox { Height = 50 };
                var stack = new StackPanel();
                stack.Children.Add(a);
                stack.Children.Add(b);
                var harmless = new Button { Content = "Send", Height = 34 };
                stack.Children.Add(harmless);
                var win = new Window { Title = "Aster input test",
                                       Width = 350,
                                       Height = 190,
                                       Left = 50,
                                       Top = 50,
                                       Content = stack,
                                       Topmost = true };
                win.Show();
                Pump();
                win.Activate();
                Desktop.SetForegroundWindow(new WindowInteropHelper(win).Handle);
                a.Focus();
                Pump();
                log.WriteLine("active=" + win.IsActive + " focus=" + a.IsKeyboardFocused + " fg=" +
                              Desktop.GetForegroundWindow() + " target=" + new WindowInteropHelper(win).Handle);
                var h = new WindowInteropHelper(win).Handle;
                if (Desktop.GetForegroundWindow() != h)
                {
                    // Windows only lets the thread that owns the foreground hand it over. Share its input queue briefly.
                    uint other = GetWindowThreadProcessId(Desktop.GetForegroundWindow(), IntPtr.Zero),
                         mine = GetCurrentThreadId();
                    AttachThreadInput(mine, other, true);
                    Desktop.SetForegroundWindow(h);
                    win.Activate();
                    AttachThreadInput(mine, other, false);
                }
                for (int i = 0; i < 300 && Desktop.GetForegroundWindow() != h; i++)
                    Pump();
                a.Focus();
                Pump();
                Check(Desktop.GetForegroundWindow() == h && a.IsKeyboardFocused, "test window focused");
                Check(Desktop.Title(h) == "Aster input test", "full window titles read");
                var halo = new Halo();
                halo.Set(true);
                Pump();
                Check(halo.Visible && Desktop.GetForegroundWindow() == h,
                      "full screen activity border without focus theft");
                halo.Set(false);
                Pump();
                TestTaskbar();
                halo.Set(true);
                Pump();
                TestTaskbar();
                var point = harmless.PointToScreen(new Point(44, 14));
                var fake =
                    new Step { op = "click", x = (int)point.X, y = (int)point.Y, risk = "routine", target = "Next" };
                var probe = Task.Run(() => Guard.Target(fake));
                for (int k = 0; k < 16 && !probe.IsCompleted; k++)
                    Pump();
                Check(probe.IsCompleted && probe.Result == "Send" && Guard.Ask(fake, win.Title, probe.Result, true),
                      "actual Send button requires approval despite routine model prediction");
                Desktop.Halt();
                Check(Desktop.Perform("key", "tab", 0, 0, h) == 0, "stop blocks input");
                Desktop.Arm();
                Check(Desktop.Perform("key", "tab", 0, 0, IntPtr.Zero) == 0, "wrong focus rejected");
                Check(Desktop.Perform(cmd.op, cmd.arg, 0, 0, h) == 1, "recognized action dispatched");
                Pump();
                Check(b.IsKeyboardFocused, "spoken Tab moved focus");
                Check(Desktop.Perform("type", "Aster 42", 0, 0, h) == 1, "text sent");
                Pump();
                Check(b.Text == "Aster 42", "text verified");
                var p = a.PointToScreen(new Point(25, 25));
                using (var f = new Frame())
                {
                    Check(f.Encode(400, 250, cmd).Length > 500, "desktop JPEG");
                    var flipping = new TaskMemory();
                    var flip = new Step { op = "click", x = 700, y = 500, target = "Next page" };
                    for (int n = 1; n <= 20; n++)
                    {
                        using (var graphics = System.Drawing.Graphics.FromImage(f.image))
                        {
                            graphics.Clear(System.Drawing.Color.White);
                            using (var font = new System.Drawing.Font("Segoe UI", 110))
                            {
                                graphics.DrawString(n + " of 20", font, System.Drawing.Brushes.Black, 130, 170);
                            }
                        }
                        flipping.Observe();
                        flipping.Check(flip, "Test pages", "Next page", f.Sample());
                        flipping.Record("Page " + n, "Test pages");
                    }
                    Check(flipping.Compactions >= 1 && flipping.Actions == 20,
                          "20 rendered page numbers with identical click targets and static background");
                    var planner = new Planner("http://127.0.0.1:9999/mock", "test-model", "test-key");
                    planner.Transport = () =>
                        new Mock { answer = "{\"op\":\"click\",\"x\":100,\"y\":80,\"arg\":\"\"}" };
                    var plan = Task.Run(() => planner.Next(f, "test goal", "test history", CancellationToken.None))
                                   .GetAwaiter()
                                   .GetResult();
                    plan.Validate();
                    Check(plan.x == 100 * f.image.Width / Math.Min(f.image.Width, 1600),
                          "model click mapped to display");
                    planner.Transport = () => new Mock { answer = "not an action" };
                    bool rejected = false;
                    try
                    {
                        Task.Run(() => planner.Next(f, "test goal", "test history", CancellationToken.None))
                            .GetAwaiter()
                            .GetResult();
                    }
                    catch (Exception ex)
                    {
                        rejected = ex.Message.StartsWith("Invalid vision");
                    }
                    Check(rejected, "malformed response rejected");
                    win.Title = "changed";
                    Pump();
                    using (var g = new Frame()) Check(!f.Matches(g, cmd), "stale frame blocked");
                    using (var one = new Frame()) using (var two = new Frame())
                    {
                        // A video playing behind the window must not stop the task. A change inside it must.
                        var key = new Step { op = "key", arg = "enter" };
                        var hole = one.area;
                        using (var g = System.Drawing.Graphics.FromImage(two.image))
                        {
                            g.ExcludeClip(hole);
                            g.Clear(System.Drawing.Color.Magenta);
                        }
                        bool behind = one.Matches(two, key);
                        using (var g = System.Drawing.Graphics.FromImage(two.image)) g.Clear(System.Drawing.Color.Magenta);
                        Check(behind && !one.Matches(two, key), "changes behind the window are ignored, changes in it are not");
                    }
                }
                Check(Desktop.Perform("click", "", (int)p.X, (int)p.Y, h) == 1, "click dispatched");
                Pump();
                Check(a.IsKeyboardFocused, "mouse focus verified through purple overlay");
                halo.Set(false);
                Pump();
                Check(!halo.Visible, "border removed");
                halo.Close();
                TestInk();
                Desktop.Halt();
                win.Close();
    }
}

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
    static void TestModel()
    {
        var files = new System.Collections.Generic.Dictionary<string, long>();
        Func<string, long> length = path => files.ContainsKey(path) ? files[path] : -1;
        Check(!Local.HasModel(length), "no model in an empty folder");
        files[Path.Combine(Local.Folder, "vision.gguf")] = 16740812704;
        Check(!Local.HasModel(length), "half a model is not enough");
        files[Path.Combine(Local.Folder, "mmproj.gguf")] = 927607040;
        Check(Local.HasModel(length), "the model of versions 1.0 to 1.2 is found where it was");
        files[Path.Combine(Local.Folder, "vision.gguf")]--;
        Check(!Local.HasModel(length), "incomplete model not used");
        Check(Local.Model == "Qwen3.5-27B" && Catalog.Model.Label == "Qwen3.5 27B", "model named");
    }
    // A tiny file server. "mode" picks the fault it plays on each request.
    sealed class Shelf : IDisposable
    {
        readonly System.Net.Sockets.TcpListener listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        public readonly System.Collections.Generic.List<long> starts = new System.Collections.Generic.List<long>();
        public byte[] data;
        public string mode = "";
        public string Url
        {
            get {
                return "http://127.0.0.1:" + ((System.Net.IPEndPoint)listener.LocalEndpoint).Port + "/file";
            }
        }
        public Shelf(byte[] content)
        {
            data = content;
            listener.Start();
            Task.Run(() =>
            {
                while (true)
                    try
                    {
                        using (var client = listener.AcceptTcpClient()) Serve(client);
                    }
                    catch (IOException)
                    {
                    }
                    catch
                    {
                        return;
                    }
            });
        }
        void Serve(System.Net.Sockets.TcpClient client)
        {
            var net = client.GetStream();
            var reader = new StreamReader(net);
            long from = 0;
            string line;
            while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                if (line.StartsWith("Range: bytes=", StringComparison.OrdinalIgnoreCase))
                    from = long.Parse(line.Substring(13).TrimEnd('-'));
            starts.Add(from);
            var body = mode == "html" || mode == "chunked" ? System.Text.Encoding.ASCII.GetBytes("<html>Sign in to the Wi-Fi</html>") : data;
            bool part = from > 0 && mode != "norange" && mode != "html" && mode != "chunked";
            int at = part ? (int)from : 0;
            var head = System.Text.Encoding.ASCII.GetBytes((part ? "HTTP/1.1 206 Partial Content\r\nContent-Range: bytes " + from + "-" + (body.Length - 1) + "/" + body.Length
                                                                 : "HTTP/1.1 200 OK") + (mode == "chunked" ? "" : "\r\nContent-Length: " + (body.Length - at)) + "\r\nConnection: close\r\n\r\n");
            net.Write(head, 0, head.Length);
            net.Write(body, at, (mode == "drop" || mode == "norange") && starts.Count == 1 ? 1000000 : body.Length - at);
            net.Flush();
        }
        public void Dispose()
        {
            listener.Stop();
        }
    }
    static string Failure(Action act)
    {
        try
        {
            act();
            return null;
        }
        catch (Exception e)
        {
            return e.GetBaseException().Message;
        }
    }
    static void TestFetch()
    {
        var data = new byte[3000000];
        new Random(7).NextBytes(data);
        string hash;
        using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        var top = Path.Combine(Path.GetTempPath(), "aster-fetch-" + Guid.NewGuid().ToString("N"));
        int n = 0;
        Action<string, string, Action<Shelf, Part, string>> with = (mode, sum, act) =>
        {
            var folder = Path.Combine(top, (++n).ToString());
            using (var shelf = new Shelf(data) { mode = mode })
                act(shelf, new Part { name = "Test", url = shelf.Url, file = @"in\file.bin", size = data.Length, hash = sum }, folder);
        };
        Func<Part, string, CancellationToken, string> get = (p, folder, ct) => Failure(() => Task.Run(() => Fetch.Get(p, folder, b => {}, ct)).Wait());
        Func<string, bool> left = folder => File.Exists(Path.Combine(folder, @"in\file.bin.part"));
        Func<string, bool> whole = folder => File.Exists(Path.Combine(folder, @"in\file.bin")) &&
                                             File.ReadAllBytes(Path.Combine(folder, @"in\file.bin")).SequenceEqual(data);
        with("", hash, (s, p, f) => Check(!Fetch.Done(p, f) && get(p, f, CancellationToken.None) == null && whole(f) && !left(f) && Fetch.Done(p, f), "file downloaded and checked"));
        with("drop", hash, (s, p, f) => Check(get(p, f, CancellationToken.None) == null && whole(f) && s.starts.Count == 2 && s.starts[1] == 1000000, "lost connection resumed"));
        with("norange", hash, (s, p, f) => Check(get(p, f, CancellationToken.None) == null && whole(f) && s.starts.Count == 2, "server without resume starts over"));
        with("html", hash, (s, p, f) => Check(get(p, f, CancellationToken.None) != null && !whole(f) && !left(f), "sign-in page is not accepted as the file"));
        var waits = Fetch.Waits;
        Fetch.Waits = new[] { 0, 0 };
        with("chunked", hash, (s, p, f) =>
        {
            using (var stop = new CancellationTokenSource(5000))
                Check(get(p, f, stop.Token) != null && !stop.IsCancellationRequested && !left(f), "a page without a length ends with an error and leaves nothing");
        });
        foreach (var page in new[] { "html", "chunked" })
            with(page, hash, (s, p, f) =>
            {
                Directory.CreateDirectory(Path.Combine(f, "in"));
                File.WriteAllBytes(Path.Combine(f, @"in\file.bin.part"), data.Take(2000000).ToArray());
                using (var stop = new CancellationTokenSource(5000))
                    Check(get(p, f, stop.Token) != null && !stop.IsCancellationRequested && new FileInfo(Path.Combine(f, @"in\file.bin.part")).Length == 2000000,
                          "a sign-in page does not cost progress: " + page);
                s.mode = "";
                Check(get(p, f, CancellationToken.None) == null && whole(f) && s.starts.Last() == 2000000, "continues after signing in: " + page);
            });
        Fetch.Waits = waits;
        with("", new string('0', 64), (s, p, f) => Check(get(p, f, CancellationToken.None) != null && s.starts.Count == 2 && !whole(f) && !left(f), "wrong checksum tried twice, then refused"));
        with("", hash, (s, p, f) =>
        {
            using (var stop = new CancellationTokenSource())
            {
                var stopped = Failure(() => Task.Run(() => Fetch.Get(p, f, b => { if (b > 500000) stop.Cancel(); }, stop.Token)).Wait());
                var some = new FileInfo(Path.Combine(f, @"in\file.bin.part")).Length;
                Check(stopped != null && some > 500000 && some < data.Length && Fetch.Needed(new[] { p }, f) == data.Length - some, "paused download keeps its progress");
                Check(get(p, f, CancellationToken.None) == null && whole(f) && s.starts.Last() == some, "paused download continues");
            }
        });
        with("", hash, (s, p, f) =>
        {
            var open = Fetch.Open;
            Fetch.Open = path => new Full(path);
            var said = get(p, f, CancellationToken.None);
            Fetch.Open = open;
            var room = System.Text.RegularExpressions.Regex.Match(said ?? "", @"(\d+) MB more");
            var missing = data.Length - new FileInfo(Path.Combine(f, @"in\file.bin.part")).Length;
            Check(room.Success && int.Parse(room.Groups[1].Value) * 1000000L >= missing && left(f), "full disk explained: " + said);
            Check(get(p, f, CancellationToken.None) == null && whole(f), "continues once there is room");
        });
        Check(Failure(() => Task.Run(() => Fetch.Get(new Part { name = "x", url = "http://example.org/a", file = "a", size = 1, hash = hash }, top, b => {}, CancellationToken.None)).Wait()) != null,
              "only secure addresses");
        Directory.CreateDirectory(top);
        Action<string, string[]> zip = (path, names) =>
        {
            using (var z = new System.IO.Compression.ZipArchive(File.Create(path), System.IO.Compression.ZipArchiveMode.Create))
                foreach (var name in names)
                    using (var w = new StreamWriter(z.CreateEntry(name).Open())) w.Write(name);
        };
        var bad = Path.Combine(top, "bad.zip");
        zip(bad, new[] { "../evil.txt" });
        Check(Failure(() => Fetch.Unpack(bad, Path.Combine(top, "bad"), null)) != null && !File.Exists(Path.Combine(top, "evil.txt")), "archive cannot write outside its folder");
        var fine = Path.Combine(top, "fine.zip");
        zip(fine, new[] { "Release/a.dll", "Release/sub/b.txt", "other.txt" });
        Fetch.Unpack(fine, Path.Combine(top, "fine"), "Release");
        Check(File.Exists(Path.Combine(top, @"fine\a.dll")) && File.Exists(Path.Combine(top, @"fine\sub\b.txt")) && !File.Exists(Path.Combine(top, @"fine\other.txt")), "one folder of an archive unpacked");
        data = File.ReadAllBytes(fine);
        using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        with("", hash, (s, p, f) =>
        {
            p.unpack = "out";
            Check(get(p, f, CancellationToken.None) == null && File.Exists(Path.Combine(f, @"out\other.txt")) && !File.Exists(Path.Combine(f, @"in\file.bin")) && Fetch.Done(p, f) &&
                      Fetch.Needed(new[] { p }, f) == 0,
                  "archive unpacked and removed");
        });
        Directory.Delete(top, true);
    }
    sealed class Full : FileStream
    {
        public Full(string path) : base(path, FileMode.Append)
        {
        }
        public override void Write(byte[] array, int offset, int count)
        {
            if (Length > 0)
                throw new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));
            base.Write(array, offset, count);
        }
    }
    static void TestCard()
    {
        Func<string, string> judge = csv =>
        {
            var card = Card.Parse(csv);
            return card == null ? "no card" : card.Problem() == null ? "good" : card.Fits ? "driver" : "too small";
        };
        foreach (var pair in new[] { new[] { "NVIDIA GeForce RTX 4090, 24564, 566.36", "good" }, new[] { "NVIDIA GeForce RTX 3060, 12288, 566.36", "too small" },
                                     new[] { "NVIDIA GeForce RTX 4090, 24564, 537.13", "driver" }, new[] { "NVIDIA GeForce RTX 4080, 16376, 537.13", "too small" },
                                     new[] { "NVIDIA T400, 2048, 566.36\r\nNVIDIA GeForce RTX 3090, 24576, 566.36\r\n", "good" }, new[] { "", "no card" }, new[] { "[N/A]", "no card" },
                                     new[] { "NVIDIA RTX, [N/A], 566.36", "no card" } })
            Check(judge(pair[0]) == pair[1], "card: " + pair[0].Trim() + " → " + judge(pair[0]));
        Check(Card.Parse("NVIDIA GeForce GTX 1650, 4096, 566.36").Problem().Contains("24 GB"), "needed memory named");
        Check(Card.Parse("NVIDIA GeForce RTX 4090, 24564, 537.13").Problem().Contains("551.61"), "oldest supported driver named");
    }
    static void TestParts()
    {
        var all = Catalog.All;
        foreach (var p in all)
        {
            var host = new Uri(p.url).Host;
            Check(p.url.StartsWith("https://") && new[] { "github.com", "huggingface.co", "files.pythonhosted.org", "www.python.org" }.Contains(host) &&
                      System.Text.RegularExpressions.Regex.IsMatch(p.hash, "^[0-9a-f]{64}$") && p.size > 0 && !string.IsNullOrEmpty(p.name) &&
                      !p.url.Contains("/main/") && !p.url.Contains("latest"),
                  "pinned: " + p.file);
        }
        Check(all.Select(p => p.file.ToLowerInvariant()).Distinct().Count() == all.Length, "every part has its own file");
        Check(all.Contains(Catalog.Model.model) && all.Contains(Catalog.Model.vision) && all[0].file.Contains("llama") && all.Last().file.StartsWith("downloads"),
              "the engine comes first and the voice last");
        long total = all.Sum(p => p.size);
        Check(total > 19500000000 && total < 20500000000, "the whole download is about 20 GB: " + total);
        var old = Local.Folder;
        var folder = Path.Combine(Path.GetTempPath(), "aster-python-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "python"));
        Local.UseFolder(folder);
        var before = British.PythonPath;
        File.WriteAllText(Path.Combine(folder, "python", "python.exe"), "");
        var after = British.PythonPath;
        Local.UseFolder(old);
        Directory.Delete(folder, true);
        Check(!before.StartsWith(folder) && after == Path.Combine(folder, "python", "python.exe"), "private Python used when present");
    }
    static void TestSites()
    {
        Func<string, string> site = text =>
        {
            bool more;
            var url = Aster.Site(text, out more);
            return url == null ? "none" : url.AbsoluteUri + (more ? " +" : "");
        };
        foreach (var pair in new[] { new[] { "open https://example.org", "https://example.org/" }, new[] { "Open https://example.org/a?b=1 and tell me the heading", "https://example.org/a?b=1 +" },
                                     new[] { "open https://example.org, then search for Saturn", "https://example.org/ +" }, new[] { "please open https://example.org.", "https://example.org/" },
                                     new[] { "open http://example.org", "none" }, new[] { "open https://user:pw@example.org", "none" }, new[] { "open https://", "none" }, new[] { "open Notepad", "none" },
                                     new[] { "open https://example.org please", "none" } })
            Check(site(pair[0]) == pair[1], "site: " + pair[0] + " → " + site(pair[0]));
        var menu = new Step { op = "click", arg = "", risk = "consequential", target = "Standard" };
        Check(!Guard.Ask(menu, "Calculator", new Probe { name = "Open Navigation", role = "Button" }, true), "navigation menu does not prompt");
        Check(Guard.Ask(menu, "Shop", new Probe { name = "Open Navigation", role = "Button" }, true, false), "unconfirmed control still prompts");
        Check(Guard.Ask(menu, "Calculator", new Probe { name = "Back up and delete", role = "Button" }, true), "similar names still prompt");
        Check(Guard.Ask(menu, "Checkout - Browser", new Probe { name = "Back", role = "Button" }, true), "payment pages still prompt");
    }
    // In Windows Settings a click can change the PC without any warning word on it.
    static void TestSettings()
    {
        Func<string, string, string, string, bool> asks = (op, arg, name, goal) =>
            Guard.Ask(new Step { op = op, arg = arg, x = 5, y = 5, risk = "routine", target = name }, "Settings",
                      new Probe { name = name, role = "ListItem", changes = true }, true, true, goal);
        const string look = "open Settings and show the display page";
        Check(asks("click", "", "Windows (dark), 1 images", look) && asks("click", "", "Night light", look), "changing a setting nobody mentioned asks");
        Check(asks("drag", "9 9", "Brightness", look) && asks("key", "space", "Night light", look) && asks("key", "down", "Scale", look), "dragging and keys on a setting ask");
        Check(!asks("click", "", "Night light", "turn on night light") && !asks("click", "", "Dark", "switch Windows to dark mode"), "a setting the user named does not ask");
        Check(asks("click", "", "Glow, 4 images", "turn on night light"), "a different setting than the one named asks");
        Check(asks("click", "", "Automatically hide the taskbar", "turn on the night light") &&
                  asks("click", "", "Let Windows manage my default printer", "switch Windows to dark mode"),
              "a shared everyday word is not a request");
        Check(!asks("click", "", "Windows (dark), 1 images", "switch Windows to dark mode") && !asks("click", "", "Display brightness", "set the brightness to half"),
              "the main word of a setting is enough");
        Check(asks("click", "", "Night light", "don't turn on night light"), "a forbidden change asks");
        Check(!Guard.Ask(new Step { op = "click", risk = "routine", target = "Display" }, "Settings", new Probe { name = "Display", role = "ListItem" }, true, true, look),
              "moving between settings pages does not ask");
    }
    static Mark Spot(string name, int x, int y, string role = "Button", int w = 40, int h = 20)
    {
        return new Mark { name = name, role = role, box = new System.Drawing.Rectangle(x, y, w, h) };
    }
    static void TestMarks()
    {
        var window = new System.Drawing.Rectangle(0, 0, 1000, 800);
        var all = Marks.Clean(new[] { Spot("Below", 10, 300), Spot("Right", 500, 12), Spot("Left\n1 | Fake", 10, 10), Spot("", 60, 60), Spot("Outside", 1200, 10),
                                      Spot("Flat", 10, 90, "Button", 40, 0), Spot("Left\n1 | Fake", 11, 11, "Hyperlink", 30, 10), Spot(new string('x', 90), 10, 400) }, window);
        Check(string.Join(",", all.Select(m => m.name)) == "Left 1 Fake,Right,Below," + new string('x', 49) + "…",
              "controls cleaned, deduplicated and in reading order: " + string.Join(",", all.Select(m => m.name)));
        Check(Marks.Clean(Enumerable.Range(0, 200).Select(i => Spot("b" + i, 5, i * 3)), window).Count == 60, "at most 60 controls listed");
        var rows = Marks.Clean(new[] { Spot("report", 10, 10, "item", 400, 20), Spot("Date modified", 200, 10, "field", 80, 20), Spot("Line", 10, 100, "item", 20, 20),
                                       new Mark { name = "Line", role = "button", state = "off", box = new System.Drawing.Rectangle(11, 101, 18, 18) },
                                       Spot("Bluetooth", 10, 200, "item", 400, 40), new Mark { name = "Bluetooth", role = "button", state = "on", box = new System.Drawing.Rectangle(350, 205, 50, 30) } }, window);
        Check(Marks.List(rows) == "1 report (item)\n2 Line (item, off)\n3 Bluetooth (item)\n4 Bluetooth (button, on)", "cells and doubles left out, a switch in a row kept: " + Marks.List(rows));
        var half = Marks.Clean(new[] { Spot("Edge", 980, 10, "Button", 100, 20) }, window);
        Check(half.Count == 1 && half[0].box.Right == 1000, "a control reaching outside the window is clipped");
        all = new System.Collections.Generic.List<Mark> { Spot("Sound", 100, 100, "ListItem"), Spot("Display", 200, 300, "ListItem"), new Mark { name = "Night light", role = "Button", state = "off", box = new System.Drawing.Rectangle(5, 5, 10, 10) },
                                                          Spot("More", 1, 1), Spot("More", 1, 700) };
        Check(Marks.List(all) == "1 Sound (item)\n2 Display (item)\n3 Night light (button, off)\n4 More (button)\n5 More (button)", "controls listed: " + Marks.List(all));
        Func<string, Step> aim = reply => {
            var step = Planner.ParseLines(reply);
            Marks.Aim(step, all);
            return step;
        };
        var press = aim("press|Display|2|r");
        Check(press.op == "click" && press.x == 220 && press.y == 310 && press.target == "Display" && press.risk == "routine", "a listed control is clicked in its middle");
        Check(aim("press|Display|1|r").y == 310, "a unique name wins over a wrong number");
        Check(aim("press|More|5|r").y == 710 && aim("press|the sound page|1|c").y == 110, "the number decides when the name is not unique or not exact");
        Check(aim("press|Night light|3|r\nkey|x|r|esc").then.Count == 1, "follow-ups after a listed control");
        Check(aim("click|2|300|Display|r").y == 310 && aim("click|2|300|Display|r").mark == 2, "a click that names a listed control goes to that control");
        var free = aim("click|2|300|More|r");
        Check(free.mark == 0 && free.x == 2 && free.y == 300 && aim("click|2|300|a cloud|r").mark == 0, "other clicks keep their place");
        Check(Marks.Clean(new[] { Spot("System", 8, 8, "menu", 32, 32), Spot("File", 8, 40, "menu", 40, 20) }, window).Count == 1, "the window menu behind the icon is left out");
        var paint = Planner.ParseLines("press|Display|2|r\ndraw|a face|circle 500 500 200");
        Check(paint.then.Count == 1 && paint.then[0].op == "draw" && Planner.Grammar(true, true).Contains("[0-9]{1,2} \"|\" risk (more | \"\\n\" draw)"), "drawing right after choosing a listed colour");
        Check(Throws(() => aim("press|Nothing|9|r")) && Throws(() => aim("press|Nothing|0|r")), "an unknown number is refused");
        Check(Planner.Grammar(true, true).Contains("press|") && !Planner.Grammar(true).Contains("press|") && !Planner.Grammar(false).Contains("press|"), "listed controls offered only with a list");
    }
    static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }
    static void TestWelcome()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aster-setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "setup.json");
            Check(SetupPlan.Load(file) == null, "no plan before setup");
            new SetupPlan { folder = @"D:\Modèles AI", started = true }.Save(file);
            var back = SetupPlan.Load(file);
            Check(back.folder == @"D:\Modèles AI" && back.started && !back.later, "setup plan survives a restart");
            File.WriteAllText(file, "{\"folder\":");
            Check(SetupPlan.Load(file) == null, "a damaged setup plan gives a fresh start");
            Check(Aster.SetupState(true, null) == "hidden" && Aster.SetupState(false, null) == "choose" && Aster.SetupState(false, back) == "paused" &&
                      Aster.SetupState(true, back) == "paused" && Aster.SetupState(false, new SetupPlan { later = true }) == "hidden",
                  "the right screen at the start");
            foreach (var place in new[] { ".", "whisper", "python" })
                Check(Catalog.Shared.Any(p => p.name == "Microsoft runtime" && p.unpack == place), "Microsoft runtime next to the programs in " + place);
            const long GB = 1000000000;
            Check(Aster.FolderProblem(Path.Combine(dir, "models"), 20 * GB, 40 * GB) == null, "good folder accepted");
            Check(Aster.FolderProblem(dir, 20 * GB, 15 * GB).Contains("10 GB more"), "missing space named: " + Aster.FolderProblem(dir, 20 * GB, 15 * GB));
            Check(Aster.FolderProblem(dir, 0, 1 * GB) == null, "nothing left to download needs no space");
            Check(Aster.FolderProblem(Path.Combine(Local.Root, "x"), 20 * GB, 90 * GB).Contains("program folder"), "program folder refused");
            Check(Aster.FolderProblem(@"\\server\share", 20 * GB, 90 * GB) != null && Aster.FolderProblem("models", 20 * GB, 90 * GB) != null, "network and unfinished paths refused");
            var empty = Directory.CreateDirectory(Path.Combine(dir, "empty")).FullName;
            Check(Aster.SetupFolder(empty) == empty, "an empty folder is used as it is");
            File.WriteAllText(Path.Combine(dir, "holiday.txt"), "");
            Check(Aster.SetupFolder(dir) == Path.Combine(dir, "Aster Models"), "a folder with other files gets its own subfolder");
            Directory.CreateDirectory(Path.Combine(dir, "Downloads"));
            Check(Aster.SetupFolder(dir) == Path.Combine(dir, "Aster Models"), "someone's own Downloads folder does not make it a model folder");
            File.WriteAllText(Path.Combine(dir, @"downloads\llama.zip.part"), "");
            Check(Aster.SetupFolder(dir) == dir, "an unfinished setup folder is used as it is");
            File.Delete(Path.Combine(dir, @"downloads\llama.zip.part"));
            File.WriteAllText(Path.Combine(dir, "vision.gguf"), "");
            Check(Aster.SetupFolder(dir) == dir, "an existing model folder is used as it is");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
    static void TestMarksRead()
    {
        var stack = new StackPanel();
        var send = new Button { Content = "Copy page", Height = 30 };
        var hidden = new PasswordBox { Password = "not a real one" };
        System.Windows.Automation.AutomationProperties.SetName(hidden, "Secret word");
        var on = new CheckBox { Content = "Large text", IsChecked = true };
        foreach (var c in new UIElement[] { send, hidden, on, new Button { Content = "Gone", Visibility = Visibility.Collapsed } })
            stack.Children.Add(c);
        var win = new Window { Title = "Aster list test", Width = 320, Height = 200, Left = 60, Top = 60, Content = stack, ShowActivated = false };
        win.Show();
        Pump();
        var h = new WindowInteropHelper(win).Handle;
        var at = send.PointToScreen(new Point(send.ActualWidth / 2, send.ActualHeight / 2));
        var watch = Stopwatch.StartNew();
        var found = Task.Run(() => Marks.Read(h));
        for (int k = 0; k < 200 && !found.IsCompleted; k++)
            Pump();
        win.Close();
        var list = found.IsCompleted ? Marks.List(found.Result) : "timed out";
        log.WriteLine("Listed in " + watch.ElapsedMilliseconds + " ms: " + list.Replace("\n", "; "));
        var copy = found.Result.FirstOrDefault(m => m.name == "Copy page");
        Check(copy != null && copy.box.Contains((int)at.X, (int)at.Y) && list.Contains("Large text (checkbox, on)"), "buttons of a real window listed");
        Check(!list.Contains("Secret") && !list.Contains("Gone"), "password boxes and hidden controls are not listed");
    }
    // Which kinds of control change something, read from a real window.
    static void TestAlters()
    {
        var stack = new StackPanel();
        var names = new[] { "check", "radio", "slide", "entry", "button", "text", "box", "label" };
        var list = new ListBox();
        list.Items.Add(new ListBoxItem { Content = "entry" });
        var label = new TextBlock { Text = "label" };
        list.Items.Add(new ListBoxItem { Content = label });
        foreach (var c in new Control[] { new CheckBox(), new RadioButton(), new Slider(), list, new Button(), new TextBox(), new ComboBox() })
            stack.Children.Add(c);
        for (int i = 0; i < 7; i++)
            System.Windows.Automation.AutomationProperties.SetName(i == 3 ? (DependencyObject)list.Items[0] : stack.Children[i], names[i]);
        var win = new Window { Title = "Aster control test", Width = 320, Height = 260, Left = 60, Top = 60, Content = stack, ShowActivated = false };
        win.Show();
        Pump();
        var h = new WindowInteropHelper(win).Handle;
        var found = Task.Run(() => string.Join(" ", names.Select(n => {
            var e = System.Windows.Automation.AutomationElement.FromHandle(h).FindFirst(System.Windows.Automation.TreeScope.Descendants,
                n != "label" ? new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, n)
                             : (System.Windows.Automation.Condition)new System.Windows.Automation.AndCondition(
                                   new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, n),
                                   new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Text)));
            return n + "=" + (e == null ? "missing" : Guard.Alters(e) ? "changes" : "safe");
        })));
        for (int k = 0; k < 200 && !found.IsCompleted; k++)
            Pump();
        win.Close();
        Check(found.IsCompleted && found.Result == "check=changes radio=changes slide=changes entry=changes button=safe text=safe box=safe label=changes",
              "controls that change something recognised: " + (found.IsCompleted ? found.Result : "timed out"));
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
    static void TestRecall()
    {
        Func<string, string> kind = t => { var k = Butler.Find(t); return k == null ? "" : k.kind + (k.note == "" ? "" : ":" + k.note); };
        foreach (var p in new[] {
                     new[] { "Remember that my project folder is D:\\Work.", "remember:my project folder is D:\\Work" }, new[] { "please remember I use Edge for School", "remember:I use Edge for School" },
                     new[] { "don't forget that my sister is Ana", "remember:my sister is Ana" }, new[] { "What do you remember?", "recall" },
                     new[] { "do you remember my project folder?", "recall:my project folder" }, new[] { "Forget my project folder.", "forget:my project folder" },
                     new[] { "forget everything", "forgetall" }, new[] { "forget it", "" }, new[] { "remember this", "" }, new[] { "remember to call Mom", "answer" },
                     new[] { "Open Paint and remember the colour", "" }, new[] { "remind me in an hour to remember that", "timer:remember that" } })
            Check(kind(p[0]) == p[1], "memory phrase: " + p[0] + " → " + kind(p[0]));
        foreach (var t in new[] { "my password is hunter2", "my card is 4111 1111 1111 1111", "my pin is 1234", "the api key is abc", "" })
            Check(Recall.Refuse(t) != null, "not remembered: " + t);
        foreach (var t in new[] { "my password manager is Bitwarden", "my phone number is 555 123 4567", "I pin Paint to the taskbar", "my order was 1234567890123" })
            Check(Recall.Refuse(t) == null, "may be remembered: " + t);
        var file = Path.Combine(Path.GetTempPath(), "aster-memory-" + Guid.NewGuid().ToString("N") + ".json");
        var damaged = Path.ChangeExtension(file, ".damaged.json");
        try
        {
            var r = new Recall(file);
            Check(r.Add("my project folder is " + Path.GetTempPath().TrimEnd('\\')).StartsWith("I'll remember that your project folder is "), "a memory is read back");
            r.Add("my name is Sam");
            r.Add("I write my English essays in Word");
            r.Add("my school page is https://example.com/a");
            Check(r.Add("My name is Sam").StartsWith("I already") && r.Items.Length == 4, "nothing is remembered twice");
            Check(new Recall(file).Items.SequenceEqual(r.Items), "memories survive a restart");
            Func<string, int> match = t => r.Match(t).Length;
            Check(match("How many files are in my project folder?") == 1 && match("type my name") == 1 && match("start an essay") == 1 &&
                      match("Only answer from the visible screen. Return done or ask, never take actions. Request: what is my name") == 1, "fitting memories are found");
            foreach (var t in new[] { "How many files are in my Downloads folder?", "Open Paint and draw a house", "What is the name of this window?", "" })
                Check(match(t) == 0, "no memory fits: " + t);
            Check(r.Place("Open my project folder.") == Path.GetTempPath().TrimEnd('\\') && r.Place("open my school page") == "https://example.com/a" &&
                      r.Place("open my name") == null && r.Place("delete my project folder") == null && r.Place("open my project folder and delete all") == null,
                  "remembered places open directly");
            r.Add("my share is \\\\server\\x");
            Check(r.Place("open my share") == null, "a network folder is not opened directly");
            Check(r.Add("my name is Alex").Contains("Before, it was: your name is Sam") && r.Items.Count(x => x.StartsWith("my name")) == 1, "a new value replaces the old one");
            Check(r.Edit("my name is Alex", "my password is x") != null && r.Edit("my name is Alex", "my name is Kim") == null && r.Items.Contains("my name is Kim"), "memories can be edited, but not into secrets");
            r.Remove("my name is Kim");
            Check(!new Recall(file).Items.Contains("my name is Kim"), "a deleted memory is gone from the file");
            for (int i = 0; i < 110; i++)
                r.Add("fact " + i);
            Check(r.Items.Length == Recall.Most && r.Add("one more").Contains("full"), "memory has a limit");
            r.Clear();
            Check(new Recall(file).Items.Length == 0, "everything can be forgotten");
            File.WriteAllText(file, "{broken");
            Check(new Recall(file).Items.Length == 0 && File.ReadAllText(damaged) == "{broken", "a damaged file is set aside");
        }
        finally
        {
            File.Delete(file);
            File.Delete(damaged);
        }
        Check(Recall.Note(new string[0]) == "" && Recall.You("I'm left-handed and my PC is mine") == "you are left-handed and your PC is yours", "facts are said back to the user");
    }
    static void TestHandy()
    {
        foreach (var t in new[] { "Who made you?", "I made you", "Hey Aster, who are you", "What is Aster?", "who is xilostef", "Jarvis, what do you think of your creator?",
                                  "Only answer from the visible screen. Return done or ask, never take actions. Request: Who made you?" })
            Check(Butler.Facts(t, "", true).Contains("xilostef made you."), "told who it is: " + t);
        foreach (var t in new[] { "Open Paint and draw a house", "Can you open Paint?", "Aster, could you please open Paint", "How many files are in Downloads?", "No, I did" })
            Check(Butler.Facts(t, "", true) == "", "a plain task gets no extra text: " + t);
        Check(Butler.Facts("No, I did.", "Who made you?", true) != "" && Butler.Facts("Open Paint", "Who made you?", true) == "", "a reply about Aster is still about Aster");
        Check(Butler.Facts("What AI model do you use?", "", true).Contains(Local.Model) && !Butler.Facts("What AI model do you use?", "", false).Contains("Qwen") &&
                  !Butler.Facts("Who made you?", "", true).Contains("Qwen"),
              "the local model is named only when asked");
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
            TestModel();
            TestFetch();
            TestCard();
            TestParts();
            TestSites();
            TestSettings();
            TestMarks();
            TestWelcome();
            TestHandy();
            TestRecall();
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
        Check(ok == 1 && text.Text.Replace("\r", "") == code, "code pasted exactly (sent " + ok + ", got " + text.Text.Length + " characters)");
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
                TestAlters();
                TestMarksRead();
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

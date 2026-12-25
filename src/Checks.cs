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
    static void Pump(int ms = 240)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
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
        var late = new TaskMemory();
        late.Late();
        late.Record("Clicked “Save”", "Settings", false);
        late.Tried("click|Save");
        late.Late();
        Check(!late.Context.Contains("NO VISIBLE CHANGE") && late.Context.Contains("Clicked “Save”") && late.Tries("click|Save") == 0,
              "a change that comes late corrects the note");
        late.Late();
        late.Record("Clicked “Open”", "Settings");
        late.Late();
        Check(late.Tries("click|Save") == 0 && late.Context.Contains("Clicked “Open”"), "a change that was noted stays as it is");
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
        files[Path.Combine(Local.Folder, "Qwen4-35B-A3B-UD-IQ3_XXS-00001-of-00002.gguf")] = 17214963808;
        files[Path.Combine(Local.Folder, "Qwen4-35B-A3B-mmproj-F16.gguf")] = 899283200;
        Check(!Local.HasModel(length), "a model without its second part is not enough");
        files[Path.Combine(Local.Folder, "Qwen4-35B-A3B-UD-IQ3_XXS-00002-of-00002.gguf")] = 11520258240;
        Check(Local.HasModel(length), "the complete model is found");
        files[Path.Combine(Local.Folder, "Qwen4-35B-A3B-UD-IQ3_XXS-00002-of-00002.gguf")]--;
        Check(!Local.HasModel(length), "incomplete model not used");
        files.Clear();
        const string dir = @"C:\M";
        Func<bool, VisionModel> pick = unfinished => Local.Choose(dir, unfinished, length);
        Check(pick(false) == Catalog.Model, "without any model the new one is wanted");
        foreach (var p in Catalog.Old.Files)
            files[Path.Combine(dir, p.file)] = p.size;
        Check(pick(false) == Catalog.Old, "the model of 1.4 keeps working");
        foreach (var p in Catalog.Model.Files)
            files[Path.Combine(dir, p.file)] = p.size;
        Check(pick(true) == Catalog.Old, "the old model stays until the new one has started once");
        Check(pick(false) == Catalog.Model, "then the new model is used");
        files.Remove(Path.Combine(dir, Catalog.Old.vision.file));
        Check(pick(true) == Catalog.Model, "an incomplete old model is no way back");
        Check(new Planner(Local.Url, Catalog.Old.id, "").Managed && new Planner(Local.Url, Catalog.Model.id, "").Managed && !new Planner(Local.Url, "other", "").Managed &&
                  !new Planner("https://example.org/v1/chat/completions", Catalog.Model.id, "").Managed, "both own models count as local during an update, others do not");
        var before = Local.Arguments(dir, 0, Catalog.Old);
        Check(before.Contains("vision.gguf") && before.Contains("mmproj.gguf") && before.Contains(" -a Qwen3.5-27B ") && !before.Contains("draft-mtp"), "the old model starts with its own settings");
        Check(Local.Model == "Qwen4-35B-A3B" && Catalog.Model.Label == "Qwen4 35B A3B", "model named");
        var start = Local.Arguments(@"C:\M", 0);
        Check(!start.Contains("-ncmoe") && Local.Arguments(@"C:\M", 28).Contains(" -ncmoe 28 "), "expert layers stay in RAM only when the card is too small");
        Check(Local.Full("E ggml_backend_cuda_buffer_type_alloc_buffer: allocating 4096.00 MiB on device 0: cudaMalloc failed: out of memory") && Local.Full("E llama_init_from_model: failed to allocate compute buffers") &&
                  !Local.Full("E mtmd_get_memory_usage: error: mtmd_model_loader: failed to load mmproj model") && !Local.Full("E srv  load_model: failed to load model"),
              "a full card is told apart from a damaged model");
        Check(Local.More(0, Catalog.Model) == 12 && Local.More(30, Catalog.Model) == 40 && Local.More(40, Catalog.Model) == -1 && Local.More(0, Catalog.Old) == -1, "a failed start is tried again with more of the model in RAM");
        Check(start.Contains("-m \"C:\\M\\Qwen4-35B-A3B-UD-IQ3_XXS-00001-of-00002.gguf\"") && start.Contains("--mmproj \"C:\\M\\Qwen4-35B-A3B-mmproj-F16.gguf\"") &&
                  start.Contains("per_layer_token_embd=CPU") && start.Contains("--spec-draft-n-max 1") && start.Contains("--host 127.0.0.1"),
              "the engine starts with the model's own settings, for this PC only");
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
    static void TestHardware()
    {
        Func<string, int, string> judge = (csv, ram) =>
        {
            var pc = Hardware.Parse(csv, ram);
            return pc == null ? "no card" : pc.Problem() == null ? "good" : pc.Fits ? "driver" : pc.Problem().Contains("GB of RAM") ? "RAM" : "too small";
        };
        const int big = 32465;
        foreach (var x in new[] { Tuple.Create("NVIDIA GeForce RTX 4090, 24564, 566.36", big, "good"), Tuple.Create("NVIDIA GeForce RTX 4080, 16376, 566.36", big, "good"),
                                  Tuple.Create("NVIDIA GeForce RTX 3060, 12288, 566.36", big, "good"), Tuple.Create("NVIDIA GeForce RTX 4060, 8188, 566.36", big, "good"),
                                  Tuple.Create("NVIDIA GeForce RTX 4060, 8188, 566.36", 30500, "good"), Tuple.Create("NVIDIA GeForce RTX 4060, 8188, 566.36", 16200, "RAM"),
                                  Tuple.Create("NVIDIA GeForce RTX 4090, 24564, 566.36", 24400, "good"), Tuple.Create("NVIDIA GeForce RTX 4090, 24564, 566.36", 16200, "RAM"),
                                  Tuple.Create("NVIDIA GeForce RTX 2060, 6144, 566.36", big, "too small"), Tuple.Create("NVIDIA GeForce RTX 4090, 24564, 537.13", big, "driver"),
                                  Tuple.Create("NVIDIA T400, 2048, 566.36\r\nNVIDIA GeForce RTX 3090, 24576, 566.36\r\n", big, "good"), Tuple.Create("", big, "no card"),
                                  Tuple.Create("[N/A]", big, "no card"), Tuple.Create("NVIDIA RTX, [N/A], 566.36", big, "no card") })
            Check(judge(x.Item1, x.Item2) == x.Item3, "hardware: " + x.Item1.Trim() + " with " + Hardware.Size(x.Item2) + " of RAM → " + judge(x.Item1, x.Item2));
        Check(Hardware.Parse("NVIDIA GeForce GTX 1650, 4096, 566.36", big).Problem().Contains("8 GB"), "needed card memory named");
        Check(Hardware.Parse("NVIDIA GeForce RTX 4060, 8188, 566.36", 16200).Problem().Contains("32 GB of RAM") &&
                  Hardware.Parse("NVIDIA GeForce RTX 4090, 24564, 566.36", 16200).Problem().Contains("24 GB of RAM"), "needed RAM named");
        Check(Hardware.Parse("NVIDIA GeForce RTX 4090, 24564, 537.13", big).Problem().Contains("551.61"), "oldest supported driver named");
        Check(Hardware.Free("24564, 21800\r\n") == 21800 && Hardware.Free("2048, 1900\n24576, 900\n") == 900 && Hardware.Free("[N/A], [N/A]") == -1 && Hardware.Free(null) == -1, "free memory of the largest card read");
        Check(Hardware.Layers(22500) == 0 && Hardware.Layers(5000) == Hardware.AllLayers && Hardware.Layers(-1) == 0 && Hardware.Layers(5000, Catalog.Old) == 0 &&
                  Hardware.Uses(0) == 19000 && Hardware.Uses(16) == 14050 && Hardware.Uses(20) == 12805 && Hardware.Uses(40) == 5450, "the whole model on a free 24 GB card, all layers in RAM on a full 8 GB card");
        for (int free = 6200, before = 99; free < 24000; free += 50)
        {
            int layers = Hardware.Layers(free);
            if (layers > before || Hardware.Uses(layers) >= free)
                Check(false, "split for " + free + " MB: " + layers + " layers");
            before = layers;
        }
        Check(Hardware.Layers(14300) < Hardware.Layers(10200) && Hardware.Layers(10200) < Hardware.Layers(6100), "less free memory puts more of the model in RAM, and it always fits");
        Check(Hardware.Layers(Hardware.Left(20000, false)) == 0 && Hardware.Left(20000, false) == 20000 && Hardware.Left(20000, true) == 18750 && Hardware.Left(-1, true) == -1 && Hardware.Left(900, true) == 0,
              "room is kept for the speech recogniser when it is not loaded yet");
        Func<int, string> pace = card => Hardware.Parse("NVIDIA RTX, " + card + ", 566.36", big).Pace;
        Check(pace(24564).Contains("1 second") && pace(16376).Contains("2 seconds") && pace(12288).Contains("3 seconds") && pace(8188).Contains("4 seconds"), "speed named for every card size");
        Check(Catalog.Model.width == Planner.Sharp && Catalog.Old.width == 1280, "every card gets the sharp picture, the old model the one it had");
        Check(Butler.Ram() > 1000, "RAM of this PC read");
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
        Check(all.Contains(Catalog.Model.parts[0]) && all.Contains(Catalog.Model.vision) && all[0].file.Contains("llama") && all.Last().file.StartsWith("downloads"),
              "the engine comes first and the voice last");
        long total = all.Sum(p => p.size);
        Check(total > 31000000000 && total < 33000000000, "the whole download is about 32 GB: " + total);
        var old = Local.Folder;
        var folder = Path.Combine(Path.GetTempPath(), "aster-python-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "python"));
        Local.Use(folder);
        var before = British.PythonPath;
        File.WriteAllText(Path.Combine(folder, "python", "python.exe"), "");
        var after = British.PythonPath;
        Local.Use(old);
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
        var page = Marks.Clean(Enumerable.Range(0, 250).Select(i => Spot("link " + i, 5 + i % 5 * 150, 20 + i / 5 * 15, "link", 90, 12)).Concat(new[] { Spot("Search", 5, 5, "field", 60, 12), Spot("OK", 700, 785), Spot("Cancel", 850, 785) }), window);
        var cut = Marks.Cut(page, 100);
        Check(page.Count == 253 && cut.Count == 100 && cut[0].name == "Search" && cut.Skip(98).Select(m => m.name).SequenceEqual(new[] { "OK", "Cancel" }) && cut[97].name == "link 96", "a long list loses its last links, not the buttons below them");
        Check(Marks.Cut(page.Take(80).ToList(), 100).Count == 80 && Marks.Most == 100, "a short list stays whole");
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
            var step = Talk.Read(reply);
            Marks.Aim(step, all);
            return step;
        };
        var press = aim(Press("Display", 2));
        Check(press.op == "click" && press.x == 220 && press.y == 310 && press.target == "Display" && press.risk == "routine", "a listed control is clicked in its middle");
        Check(aim(Press("Display", 1)).y == 310, "a unique name wins over a wrong number");
        Check(aim(Press("More", 5)).y == 710 && aim(Press("the sound page", 1)).y == 110, "the number decides when the name is not unique or not exact");
        Check(aim(Press("Display (item)", 1)).y == 310 && aim(Click("Night light (button, off)")).mark == 3, "the kind behind a name does not matter");
        var fields = new System.Collections.Generic.List<Mark> { Spot("Search Wikipedia", 100, 10, "Edit", 300, 30), Spot("Search", 500, 10), Spot("Name", 10, 100, "Edit"), Spot("Name", 10, 200, "Edit") };
        Func<string, Step> into = label =>
        {
            var step = Talk.Read("{\"act\":\"type\",\"label\":\"" + label + "\",\"risk\":\"r\",\"text\":\"Saturn\"}\n{\"act\":\"key\",\"label\":\"x\",\"risk\":\"r\",\"keys\":\"enter\"}");
            Marks.Into(step, fields);
            return step;
        };
        Check(into("search wikipedia (field)").into == fields[0].box && into("Search").into.IsEmpty && into("Name").into.IsEmpty && into("address bar").into.IsEmpty, "a field to type into is found only by its own clear name");
        var enter = into("Search Wikipedia").Enter();
        Check(enter.op == "click" && enter.x == 250 && enter.y == 25 && enter.risk == "routine" && enter.then.Count == 2 && enter.then[0].op == "type" && enter.then[0].arg == "Saturn" && enter.then[0].then.Count == 0 && enter.then[1].arg == "enter", "a field is clicked before typing, and the rest follows");
        Func<int, int, int, int, bool> same = (x, y, wide, high) => Guard.Same(fields[0].box, new System.Drawing.Rectangle(x, y, wide, high));
        Check(same(104, 14, 280, 22) && !same(0, 0, 1000, 800) && !same(500, 10, 300, 30) && !same(0, 0, 0, 0), "the field has the keyboard only when the focus is at its place");
        Check(aim(Press("Night light", 3) + "\n{\"act\":\"key\",\"label\":\"x\",\"risk\":\"r\",\"keys\":\"esc\"}").then.Count == 1, "follow-ups after a listed control");
        Check(aim(Click("Display")).y == 310 && aim(Click("Display")).mark == 2, "a click that names a listed control goes to that control");
        Check(aim(Click("More")).mark == 0 && aim(Click("a cloud")).mark == 0 && aim(Click("a cloud")).x == -1, "other clicks have no place yet");
        Check(Marks.Clean(new[] { Spot("System", 8, 8, "menu", 32, 32), Spot("File", 8, 40, "menu", 40, 20) }, window).Count == 1, "the window menu behind the icon is left out");
        var paint = Talk.Read(Press("Display", 2) + "\n{\"act\":\"draw\",\"what\":\"a face\",\"shapes\":\"circle 500 500 200\"}");
        Check(paint.then.Count == 1 && paint.then[0].op == "draw", "drawing right after choosing a listed colour");
        Check(Throws(() => aim(Press("Nothing", 9))) && Throws(() => aim(Press("Nothing", 0))), "an unknown number is refused");
        Func<bool, bool, bool, string, bool> offers = (image, list, look, act) => Talk.Grammar(image, list, look).Contains("{\\\"act\\\":\\\"" + act);
        Check(offers(true, true, false, "press") && !offers(true, false, false, "press") && !offers(false, false, true, "press"), "listed controls offered only with a list");
        Check(offers(true, true, true, "look") && !offers(true, true, false, "look") && offers(false, false, true, "look"), "a sharper look offered only when there is one");
        Check(offers(true, false, false, "drag") && !offers(false, false, true, "drag"), "places offered only with a picture");
    }
    static string Press(string label, int number)
    {
        return "{\"act\":\"press\",\"number\":" + number + ",\"label\":\"" + label + "\",\"risk\":\"r\"}";
    }
    static string Click(string label)
    {
        return "{\"act\":\"click\",\"label\":\"" + label + "\",\"risk\":\"r\"}";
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
    [System.Runtime.InteropServices.DllImport("kernel32", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle file, uint code, IntPtr input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);
    static void Sparse(Microsoft.Win32.SafeHandles.SafeFileHandle file)
    {
        int n;
        if (!DeviceIoControl(file, 0x900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out n, IntPtr.Zero))
            throw new IOException("No sparse files on this drive");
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
            Check(Aster.SetupState(true, null, true) == "choose" && Aster.SetupState(true, new SetupPlan { later = true }, true) == "hidden" && Aster.SetupState(true, back, true) == "paused",
                  "a better model is offered once");
            var old = Path.Combine(dir, "old");
            Directory.CreateDirectory(old);
            Check(Aster.Parts(old).Length == Catalog.All.Length, "an empty folder needs everything");
            foreach (var name in new[] { "llama-server.exe", "vision.gguf", "mmproj.gguf" })
                File.WriteAllText(Path.Combine(old, name), "x");
            Check(Aster.Parts(old).SequenceEqual(Catalog.Model.Files), "a folder of an early version only needs the new model");
            Directory.CreateDirectory(Path.Combine(old, "downloads"));
            Check(Aster.Parts(old).Length == Catalog.All.Length, "a folder that setup made is checked completely");
            Check(Aster.OldFiles(old).Length == 0 && !Aster.DeleteOld(old) && File.Exists(Path.Combine(old, "vision.gguf")), "files with other sizes are not taken for the old model");
            foreach (var p in Catalog.Old.Files)
                using (var f = File.Create(Path.Combine(old, p.file)))
                {
                    // Sparse, so that the test takes no real disk space.
                    Sparse(f.SafeFileHandle);
                    f.SetLength(p.size);
                }
            Check(Aster.OldFiles(old).Length == 2, "the old model is recognised");
            Check(Aster.DeleteOld(old) && !File.Exists(Path.Combine(old, "vision.gguf")) && !File.Exists(Path.Combine(old, "mmproj.gguf")) && File.Exists(Path.Combine(old, "llama-server.exe")),
                  "only the two old files are deleted");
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
            Check(Aster.SetupFolder(dir) == dir, "the model folder of an earlier version is used as it is");
            File.Delete(Path.Combine(dir, "vision.gguf"));
            File.WriteAllText(Path.Combine(dir, Catalog.Model.parts[0].file), "");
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
        foreach (var t in new[] { "Hey, Aster.", "Hey Astor", "hey aster open Notepad", "Hey, Esther!", "Ayasta, open Paint", "Hey Yasta." })
            Check(Phrases.Match(t, false, out rest) == Call.Name, "Aster mode wakes on: " + t);
        foreach (var t in new[] { "Aster.", "Hey Astrid.", "Hey mister", "Jarvis", "Hey Jarvis.", "Wake up, daddy's home.", "Esther called me.", "Aster is a flower", "Hey there", "Eh, ask her.", "A star is born", "Hey, sister", "Okay, as to the plan" })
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
        Task<Said> capture = null;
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
        return Whisper.Transcribe(capture.Result.pcm, CancellationToken.None).GetAwaiter().GetResult();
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
    internal static byte[] Voiced(string voice, params object[] parts)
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
        // Speech recognition is a matter of chance now and then. A voice that fails is played once more with other pauses, and
        // the log says so. Failing twice is a failure.
        System.Threading.Tasks.Parallel.ForEach(voices, voice =>
        {
            string who = " (" + (voice ?? "Piper") + ")";
            var wrong = Phrase(voice, who, 1);
            if (wrong != null)
            {
                lock (log) log.WriteLine("REPEATED" + who + ": " + wrong);
                wrong = Phrase(voice, who, 1.2);
            }
            Check(wrong == null, "wake phrases and commands" + who + (wrong == null ? "" : ": " + wrong));
        });
    }
    // The first thing that went wrong, or null.
    static string Phrase(string voice, string who, double slow)
    {
        string text;
        Func<string, string, string> say = (what, heard) =>
        {
            lock (log) log.WriteLine(what + who + ": " + heard);
            return (heard ?? "").ToLowerInvariant();
        };
        using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0 * slow, "Hey, Aster.", 1.3 * slow, "Open Notepad.", 1.6))) { Pace = 40 })
            text = say("Hey Aster, pause", Converse(ear, 12, who));
        if (!text.Contains("notepad"))
            return "Hey Aster, then a command";
        using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0 * slow, "Hey Aster, open the calculator please.", 1.6))) { Pace = 40 })
            text = say("Hey Aster, one breath", Converse(ear, 12, who));
        if (!text.Contains("calculator"))
            return "Hey Aster and command in one breath";
        using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0 * slow, "Jarvis.", 1.3 * slow, "Open Notepad.", 1.6))) { Persona = true, Pace = 40 })
            text = say("Jarvis", Converse(ear, 12, who));
        if (!text.StartsWith("open note"))
            return "Jarvis alone, then a command";
        using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0 * slow, "Wake up, daddy's home.", 1.6))) { Persona = true, Pace = 40 })
            if (Converse(ear, 12, who) == null || !ear.Home)
                return "Wake up, daddy's home";
        // Waking by mistake is no matter of chance.
        using (var ear = new Ear(new MemoryStream(Voiced(voice, 1.0 * slow, "Hey Jarvis.", 1.5, "Jarvis.", 1.5))) { Pace = 40 })
            Check(Converse(ear, 9, who) == null, "Jarvis is ignored while the switch is off" + who);
        return null;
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
    static void TestSheet()
    {
        using (var screen = new System.Drawing.Bitmap(1000, 800, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        {
            using (var g = System.Drawing.Graphics.FromImage(screen))
            {
                g.Clear(System.Drawing.Color.FromArgb(32, 32, 40));
                g.FillRectangle(System.Drawing.Brushes.White, 200, 300, 600, 200);
                g.FillRectangle(System.Drawing.Brushes.White, 100, 40, 300, 60);
                // What was drawn before must not cut the sheet in pieces.
                g.DrawRectangle(System.Drawing.Pens.Black, 230, 320, 200, 150);
            }
            var f = new Frame(screen);
            Func<string, Step> draw = shapes => {
                var s = new Step { op = "draw", arg = shapes };
                s.Place(1, 1);
                s.Keep(f);
                return s;
            };
            Func<Step, System.Drawing.Rectangle> box = s => Sketch.Box(s.strokes);
            var face = draw("circle 500 400 180; circle 440 350 20; circle 560 350 20; curve 420 450 500 490 580 450");
            var sheet = new System.Drawing.Rectangle(200, 300, 600, 200);
            Check(sheet.Contains(box(face)) && box(face).Height > 160 && Math.Abs(box(face).Width - box(face).Height) <= 2, "a drawing that leaves the sheet is made to fit, circles stay round: " + box(face));
            Check(face.x == face.strokes[0][0].X && face.y == face.strokes[0][0].Y && face.strokes.Count == 4, "the first point follows");
            var aside = draw("rect 700 350 860 450");
            Check(sheet.Contains(box(aside)) && box(aside).Width == 160 && box(aside).Height == 100, "a drawing that would fit is only moved");
            var fine = draw("rect 300 330 500 480; line 210 310 790 490");
            Check(box(fine) == System.Drawing.Rectangle.FromLTRB(210, 310, 790, 490), "a drawing on the sheet stays as it is");
            var over = draw("rect 250 60 450 400");
            Check(sheet.Contains(box(over)), "white things beside the sheet do not count as part of it: " + box(over));
            var elsewhere = draw("rect 20 600 900 780");
            Check(box(elsewhere) == System.Drawing.Rectangle.FromLTRB(20, 600, 900, 780), "without a clear sheet nothing is changed");
            Func<string, System.Drawing.Rectangle> planned = shapes => {
                var s = new Step { op = "draw", arg = shapes };
                s.Place(f, 2000, 1600);
                return box(s);
            };
            Check(planned("rect 300 450 500 550") == System.Drawing.Rectangle.FromLTRB(300, 360, 500, 440), "a drawing in thousandths of the screen");
            Check(planned("rect 800 700 1000 900") == System.Drawing.Rectangle.FromLTRB(400, 350, 500, 450), "a drawing in pixels of the picture is noticed by where it lands");
            Check(planned("line 1200 700 1300 720") == System.Drawing.Rectangle.FromLTRB(600, 350, 650, 360) && planned("rect 1100 1300 1900 1500") == System.Drawing.Rectangle.FromLTRB(550, 650, 950, 750),
                  "numbers over 1000 are pixels");
            Check(Talk.Grammar(true, false, false).Contains("\"circle \" pair \" \" far") && Talk.Grammar(true, false, false).Contains("far ::= [0-9]{1,4}"), "large numbers in drawings are not cut off");
        }
    }
    static void TestEnding()
    {
        foreach (var s in new[] { "Open the", "Search for.", "Set a timer for,", "I want to.", "Um,", "Open Notepad, wait.", "Turn off.", "Look for a hotel inn.", "If it is still open.", "Open Spotify and" })
            Check(Ending.Judge(s) == Sense.Unfinished && Ending.Decide(s, 1) == Sense.Unfinished, "half a sentence keeps Aster waiting: " + s);
        foreach (var s in new[] { "Turn it on.", "Zoom in.", "What is this for?", "Open Spotify.", "What time is it?", "Go to the end." })
            Check(Ending.Judge(s) != Sense.Unfinished && Ending.Decide(s, .95) == Sense.Finished, "a finished sentence ends quickly: " + s);
        Check(Ending.Decide("Copy the first.", .02) == Sense.Unfinished, "the model knows that a noun is missing");
        Check(Ending.Decide("Type hello world.", .99) == Sense.Unsure, "a dictated text always gets the longer wait");
        Check(Ending.Decide("Open Spotify.", null) == Sense.Unsure && Ending.Frames(Sense.Unsure) == 10, "without the model the wait is 0.8 seconds, as before");
        Check(Ending.Decide("Stop!", null) == Sense.Finished && Ending.Decide("Go on.", null) == Sense.Finished, "orders do not wait for the model");
        foreach (var o in new[] { new { t = "Stop, stop!", o = Order.Stop }, new { t = "Hey Aster, stop.", o = Order.Stop }, new { t = "Wait a second.", o = Order.Pause }, new { t = "Hold on, please.", o = Order.Pause },
                                  new { t = "That's all, thanks.", o = Order.Close }, new { t = "Thank you, that's all.", o = Order.Close }, new { t = "Stop the music.", o = Order.None },
                                  new { t = "Wait for the download.", o = Order.None }, new { t = "Pause the video.", o = Order.None }, new { t = "", o = Order.None } })
            Check(Ending.What(o.t) == o.o, "order “" + o.t + "” is " + o.o);
        Func<string, double, object> word = (t, p) => new System.Collections.Generic.Dictionary<string, object> { { "token", t }, { "logprob", (decimal)Math.Log(p) } };
        var sure = Planner.Sure(new[] { word("yes", .6), word("no", .1), word("Open", .1), word(" yes", .1), word("No", .1) });
        Check(sure != null && Math.Abs(sure.Value - .7 / .9) < .001 && Planner.Sure(new[] { word("Open", .9) }) == null, "all spellings of yes and no are added up");
    }
    static void TestShow()
    {
        foreach (var t in new[] { "Where is the eraser?", "where's the search field", "Show me where the printer settings are.", "Where do I turn on Bluetooth?", "Can you tell me where to change the wallpaper?", "No, where is the ruler?" })
            Check(Butler.Shows(t) == Guide.Where, "points at one thing: " + t);
        foreach (var t in new[] { "How do I change my wallpaper?", "Show me how to add a printer", "how to mute the microphone", "Please show me how I can rename this folder", "No, I mean how do I add some text?" })
            Check(Butler.Shows(t) == Guide.How, "shows step by step: " + t);
        foreach (var t in new[] { "Where is my tax file?", "Where are my holiday photos?", "Where is the file called plan?", "Show me the rest of the article", "show me the news", "Open Settings", "How much memory does this PC have?", "How are you?", "Somewhere is a file" })
            Check(Butler.Shows(t) == Guide.None, "stays an ordinary task: " + t);
        foreach (var t in new[] { "Do it for me.", "Can you do that for me?", "Just do it.", "No, you do it yourself" })
            Check(Butler.Handed(t), "the user would rather have it done: " + t);
        foreach (var t in new[] { "How do I do it?", "I did it.", "Do it later in the blue window", "Don't do it" })
            Check(!Butler.Handed(t), "still only pointing: " + t);
        var form = Talk.Showing(true, false);
        Check(form.Contains("show") && !System.Text.RegularExpressions.Regex.IsMatch(form, "click|press|\\\"type|\\\"key|\\\"run|\\\"open|drag"), "the form for pointing knows no input");
        var marks = new System.Collections.Generic.List<Mark> { Spot("Sound", 100, 100), Spot("Display", 100, 200), Spot("Edit", 10, 10), Spot("Edit", 500, 10) };
        Func<string, string, string, string> line = (n, label, a) => "{\"act\":\"show\"," + (n == "" ? "" : "\"number\":" + n + ",") + "\"label\":\"" + label + "\",\"as\":\"" + a + "\",\"note\":\"Click " + label + "\"}";
        var s = Talk.Read("I see it.\n</think>\n\n" + line("1", "Sound", "circle") + "\n" + line("2", "Display", "box") + "\n" + line("1", "Sound", "circle"));
        foreach (var one in new[] { s }.Concat(s.then))
            Marks.Aim(one, marks);
        Check(s.op == "show" && s.then.Count == 1 && s.spot == marks[0].box && s.then[0].spot == marks[1].box && s.arg == "Click Sound" && !s.Pointer, "marks sit on the listed controls, and nothing twice");
        s = Talk.Read(line("4", "Edit", "arrow"));
        Marks.Aim(s, marks);
        Check(s.spot == marks[3].box, "the number decides between controls with the same name");
        s = Talk.Read(line("", "Star", "arrow"));
        Marks.Aim(s, marks);
        Check(s.spot.IsEmpty && s.mark == 0, "a thing that is not listed is looked for in the picture");
        foreach (var op in new[] { "click", "type", "key", "run", "open", "draw", "drag", "scroll" })
        {
            bool blocked = false;
            try
            {
                Aster.EnforceMode(false, new Step { op = op }, true);
            }
            catch (InvalidOperationException)
            {
                blocked = true;
            }
            Check(blocked, "Show me never does it itself: " + op);
        }
        Aster.EnforceMode(false, new Step { op = "show" }, true);
    }
    // The bar hears the same events as the page.
    static void TestBar()
    {
        var now = new DateTime(2026, 1, 1);
        Check(Aster.Reading("Opened Paint.") < 8 && Aster.Reading(new string('a', 300)) == 26 && Aster.Reading(new string('a', 5000)) == 60, "a long answer stays longer");
        var note1 = new BarState { Now = () => now };
        note1.Take("begin", null);
        note1.Take("action", "Click Save");
        note1.Take("toast", new { text = "Take the pizza out of the oven.", kind = "ok", stay = true });
        now = now.AddSeconds(50);
        Check(note1.Message == "Take the pizza out of the oven." && note1.Rest == "Click Save", "a reminder shows during a task and stays a minute");
        now = now.AddSeconds(11);
        Check(note1.Message == "" && note1.Line == "Click Save", "then the task is back");
        var s = new BarState { Now = () => now };
        Func<Look, string, bool> says = (look, line) => s.Look == look && s.Line == line;
        Action<string, string> note = (label, msg) => s.Take("log", new { label, msg });
        Action<string> state = text => s.Take("status", new { text, busy = true, paused = false });
        Check(says(Look.Ready, "Say “Hey Aster” or type here"), "bar at rest");
        s.Persona = true;
        Check(s.Line == "Say “Jarvis” or type here", "bar names the phrase that works");
        s.Wake = s.Persona = false;
        Check(s.Line == "Press F9 to speak, or type here", "bar without a wake phrase");
        s.Take("begin", null);
        s.Take("listening", true);
        Check(says(Look.Listening, "Listening…"), "bar listens");
        s.Take("hearing", "open the");
        Check(says(Look.Listening, "“open the”"), "bar shows the words as they come in");
        s.Take("listening", false);
        s.Take("transcript", "Open the Bluetooth settings");
        state("Planning");
        Check(says(Look.Working, "Planning"), "bar works");
        s.Take("action", "Click Bluetooth");
        state("Acting on the desktop");
        Check(says(Look.Working, "Click Bluetooth"), "the action says more than the state");
        state("Opening Spotify");
        Check(s.Line == "Opening Spotify", "a state that says more replaces the action");
        s.Take("hearing", "no, the other one");
        Check(says(Look.Listening, "“no, the other one”") && s.Running, "a correction is shown while the task runs");
        s.Take("hearing", "");
        s.Take("paused", new { on = true, why = "You have the mouse" });
        Check(says(Look.Paused, "Paused. You have the mouse"), "bar paused");
        s.Take("paused", new { on = false, why = "" });
        s.Take("review", new { id = 1 });
        s.Take("hearing", "yes, approve");
        Check(says(Look.Needs, "Needs your approval"), "an approval stands above everything that is heard");
        s.Take("dismiss", null);
        s.Take("hearing", "");
        note("Aster", "Bluetooth is on.");
        s.Take("finish", "Completed");
        Check(says(Look.Ready, "Bluetooth is on.") && s.Message == "Bluetooth is on." && !s.Trouble, "bar shows the answer");
        s.Take("toast", new { text = "Settings saved", kind = "ok" });
        Check(s.Line == "Settings saved", "a message covers the answer");
        now = now.AddSeconds(30);
        Check(s.Line == "Bluetooth is on.", "and goes away again");
        s.Take("open", true);
        s.Clear();
        Check(says(Look.Ready, "Still listening. “That's all” ends it"), "bar with an open microphone");
        s.Take("open", false);
        s.Take("begin", "press tab");
        note("Stopped", BarState.Halted);
        s.Take("finish", "Stopped");
        Check(says(Look.Ready, "Stopped") && !s.Trouble, "stopped by the user");
        s.Take("begin", "press tab");
        note("Stopped", "The model did not answer.");
        s.Take("finish", "Stopped");
        Check(s.Line == "The model did not answer." && s.Trouble, "stopped by a problem");
        s.Take("begin", "> hostname");
        note("Output", "PC-1");
        s.Take("finish", "Completed");
        Check(s.Line == "PC-1", "the output of a typed command is its answer");
        s.Take("begin", "good night");
        s.Take("finish", "Completed");
        Check(s.Message == "", "a task without an answer says nothing");
        s.Take("error", "Something went wrong");
        Check(s.Line == "Something went wrong" && s.Trouble, "errors reach the bar");
        note("Microphone", "Unplugged");
        Check(s.Line == "Unplugged", "a lost microphone too");
        foreach (var other in new[] { "settings", "plan", "progress", "usage", "setup", "update", "memories", "bookmarks", "devices", "openSettings", "closeSettings", "saved", "preview" })
            s.Take(other, new { });
        Check(s.Line == "Unplugged", "events for the page alone change nothing");

        var area = new Rect(0, 0, 2560, 1392);
        var bar = new Rect(1030, 1320, 500, 56);
        Check(Bar.Aside(bar, new Rect(200, 200, 30, 30), area) == bar, "bar stays when it is not in the way");
        int moved = 0;
        var random = new Random(7);
        for (int i = 0; i < 3000; i++)
        {
            var from = new Rect(random.Next(0, 2060), random.Next(0, 1336), 500, 56);
            var target = new Rect(random.Next(0, 2500), random.Next(0, 1380), random.Next(1, 700), random.Next(1, 500));
            var to = Bar.Aside(from, target, area);
            if (to.IsEmpty || to.IntersectsWith(target) || (to != from && !area.Contains(to)))
                throw new Exception("FAIL bar in the way: " + from + " " + target + " " + to);
            if (to != from)
                moved++;
        }
        Check(moved > 100, "bar never covers the place of an input (" + moved + " of 3000 made it move)");
        Check(Bar.Aside(bar, area, area).IsEmpty, "a drawing over the whole screen leaves no place for the bar");
    }
    // Shows the bar for a moment. It needs neither the mouse nor the focus.
    // The bar on a white sheet: how long it stays in a picture of the screen after it was excluded, or after it was hidden.
    static void BarPictures(Bar bar)
    {
        var spot = bar.Spot;
        var sheet = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Background = System.Windows.Media.Brushes.White,
                                 Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight };
        Func<bool> seen = () =>
        {
            using (var b = new System.Drawing.Bitmap(8, 8))
            {
                using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen((int)(spot.Left + spot.Width / 2), (int)spot.Top + 6, 0, 0, b.Size);
                return b.GetPixel(4, 4).R < 200;
            }
        };
        Func<Action, long> gone = act =>
        {
            var clock = Stopwatch.StartNew();
            act();
            long last = 0;
            while (clock.ElapsedMilliseconds < 500)
                if (seen())
                    last = clock.ElapsedMilliseconds;
            return last;
        };
        try
        {
            sheet.Show();
            var times = new System.Collections.Generic.List<string>();
            long worst = 0;
            for (int i = 0; i < 4; i++)
            {
                bar.Exclude(false);
                bar.Hide();
                bar.Show();
                Pump();
                System.Threading.Thread.Sleep(150);
                Check(seen(), "bar is in a picture at first");
                long a = gone(() => bar.Exclude(true));
                bar.Exclude(false);
                System.Threading.Thread.Sleep(150);
                long b = gone(bar.Hide);
                worst = Math.Max(worst, Math.Max(a, b));
                times.Add(a + "/" + b);
            }
            Check(worst < Aster.Fade, "Aster is out of its own pictures in time (excluded/hidden after ms): " + string.Join(" ", times));
        }
        finally
        {
            sheet.Close();
            bar.Exclude(false);
            bar.Show();
            Pump();
        }
    }
    static void BarParts()
    {
        var pressed = new System.Collections.Generic.List<string>();
        var bar = new Bar();
        bar.Pressed += (what, text) => pressed.Add(what + (text == null ? "" : ":" + text));
        // ASTER_SHOT names a folder for pictures of every state.
        var folder = Environment.GetEnvironmentVariable("ASTER_SHOT");
        Action<string> shot = name =>
        {
            Pump();
            if (!string.IsNullOrEmpty(folder))
                bar.Save(Path.Combine(folder, "bar-" + name + ".png"));
        };
        Action<Button> invoke = b =>
        {
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump();
        };
        try
        {
            // ASTER_SHOW: only shows the working bar for that many seconds, to measure whether it slows the model down.
            int seconds;
            if (int.TryParse(Environment.GetEnvironmentVariable("ASTER_SHOW"), out seconds))
            {
                bar.Take("begin", null);
                bar.Take("action", "Click Bluetooth & devices");
                bar.Show();
                for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds;)
                    Pump();
                return;
            }
            bar.Show();
            Pump();
            Check(bar.Visible && !bar.Has(Desktop.GetForegroundWindow()), "bar appears without taking the focus");
            shot("ready");
            var at = bar.Named("Mic").PointToScreen(new Point(17, 17));
            Check(WindowFromPoint((int)at.X, (int)at.Y) == bar.Handle, "bar can be clicked");
            var beside = bar.Named("Mic").PointToScreen(new Point(17, -90));
            Check(!bar.Has(WindowFromPoint((int)beside.X, (int)beside.Y)), "the room above it stays free for other windows");
            uint affinity;
            Check(bar.Exclude(true) && GetWindowDisplayAffinity(bar.Handle, out affinity) && affinity == 0x11, "Aster's own pictures do not contain the bar");
            bar.Exclude(false);
            BarPictures(bar);
            foreach (var one in new[] { "Mic:listen", "Open:open", "Hide:hide", "Mode:mode:2" })
                invoke(bar.Named(one.Substring(0, one.IndexOf(':'))));
            Check(string.Join(" ", pressed) == "listen open hide mode:2", "buttons at rest: " + string.Join(" ", pressed));
            pressed.Clear();
            bar.Take("mode", 2);
            shot("showme");
            bar.Take("mode", 0);
            bar.Take("begin", null);
            bar.Take("listening", true);
            bar.Take("level", .8);
            shot("listening");
            bar.Take("hearing", "open the settings and then turn on Bluetooth and connect my new blue headphones");
            bar.Take("level", .5);
            shot("hearing");
            Check(bar.Text.StartsWith("“…") && bar.Text.EndsWith("blue headphones”"), "long sentences show the newest words: " + bar.Text);
            bar.Take("listening", false);
            bar.Take("action", "Click Bluetooth & devices");
            shot("working");
            foreach (var name in new[] { "Pause", "Stop" })
                invoke(bar.Named(name));
            Check(string.Join(" ", pressed) == "pause stop" && !bar.Named("Mic").IsVisible && !bar.Named("Hide").IsVisible, "buttons while working");
            pressed.Clear();
            bar.Take("paused", new { on = true, why = "You have the mouse" });
            shot("paused");
            bar.Take("paused", new { on = false, why = "" });
            string picture;
            using (var stream = new MemoryStream())
            {
                using (var sheet = new System.Drawing.Bitmap(720, 405))
                {
                    using (var g = System.Drawing.Graphics.FromImage(sheet))
                    {
                        g.Clear(System.Drawing.Color.WhiteSmoke);
                        g.DrawEllipse(new System.Drawing.Pen(System.Drawing.Color.MediumPurple, 5), 500, 300, 60, 36);
                    }
                    sheet.Save(stream, System.Drawing.Imaging.ImageFormat.Jpeg);
                }
                picture = Convert.ToBase64String(stream.ToArray());
            }
            string none = null;
            bar.Take("review", new { id = 3, proposal = "click Send", detail = "Foreground", image = picture, action = "Click “Send”", approve = none, hint = none, heading = none,
                                     rows = new[] { new[] { "Window", "New message" }, new[] { "Control", "Send · Button" }, new[] { "Dialog", "" }, new[] { "Model's reason", "The message is complete, so it can be sent now." }, new[] { "Input", "click 512, 318" } } });
            var allow = bar.Answer("Approve once");
            Check(bar.PanelOpen && !allow.IsEnabled && !bar.Named("Pause").IsVisible, "an approval opens above the bar, and Approve is locked at first");
            for (int i = 0; i < 5; i++)
                Pump();
            Check(allow.IsEnabled && pressed.Count == 0, "Approve can be pressed after a moment");
            shot("approval");
            invoke(allow);
            invoke(bar.Answer("Cancel task"));
            Check(string.Join(" ", pressed) == "allow deny", "approval buttons");
            pressed.Clear();
            bar.Take("dismiss", null);
            bar.Take("review", new { id = 4, proposal = none, detail = "", image = none, action = "Run this PowerShell command?", approve = "Run command", hint = "Read the whole command. It runs once, and Aster cannot undo what it changes.", heading = "Review command",
                                     rows = new[] { new[] { "Command", "New-Item -ItemType Directory -Path \"$HOME\\Documents\\Trip\"" }, new[] { "Why ask", "It changes files." }, new[] { "Runs as", "You, without administrator rights" } } });
            Check(!bar.Answer("Run command").IsEnabled, "a second approval is locked again");
            for (int i = 0; i < 5; i++)
                Pump();
            shot("command");
            bar.Take("dismiss", null);
            Check(!bar.PanelOpen, "panel closes after the approval");
            bar.Take("log", new { label = "Aster", msg = "Opened Paint." });
            bar.Take("finish", "Completed");
            shot("answer");
            Check(!bar.PanelOpen && bar.Text == "Opened Paint.", "a short answer stays in the line");
            bar.Take("begin", "x");
            var answer = "The page compares three laptops. The first is the lightest and lasts longest on battery. The second has the best screen but gets loud. The third is the cheapest, and its keyboard is the weakest of the three.\n\nFor travel I would take the first one.";
            bar.Take("log", new { label = "Aster", msg = answer });
            bar.Take("finish", "Completed");
            bar.Take("open", true);
            shot("long");
            Check(bar.PanelOpen && bar.Text.StartsWith("Still listening") && bar.Gap > 0 && bar.Gap < 16, "a long answer opens right above the bar (" + bar.Gap + " pixels)");
            invoke(bar.Answer("Copy"));
            Check(pressed.SequenceEqual(new[] { "copy:" + answer }), "the whole answer is copied");
            invoke(bar.Answer("Close"));
            Check(!bar.PanelOpen, "a long answer can be closed");
            pressed.Clear();
            bar.Take("open", false);
            bar.Take("begin", "x");
            bar.Take("log", new { label = "Stopped", msg = "The local model did not start. Close other programs that use the graphics card and try again." });
            bar.Take("finish", "Stopped");
            shot("problem");
            bar.Settle(300, 10);
            bar.Return();
            shot("top");
            Check(bar.PanelOpen && bar.Gap > 0 && bar.Gap < 16, "and below it at the upper edge of the screen (" + bar.Gap + " pixels)");
            bar.Settle(-9000, -9000);
            bar.Return();
            Check(bar.Named("Mic").PointToScreen(new Point(0, 0)).X > 0, "a place on a screen that is gone is forgotten");
            bar.Hide();
            Check(!bar.Visible && !bar.PanelOpen, "bar disappears");
            Pump();
            Check(!bar.Has(Desktop.GetForegroundWindow()), "bar never had the focus");
        }
        finally
        {
            bar.Close();
        }
    }
    // With the real mouse and keyboard, on the bar only.
    static void TestBarHands(IntPtr front)
    {
        var pressed = new System.Collections.Generic.List<string>();
        var bar = new Bar();
        bar.Pressed += (what, text) =>
        {
            pressed.Add(what + (text == null ? "" : ":" + text));
            if (what == "back")
                Desktop.SetForegroundWindow(front);
        };
        Func<Step, IntPtr, int> run = (s, h) =>
        {
            Desktop.Arm();
            var t = Task.Run(() => Desktop.Do(s, h));
            while (!t.IsCompleted)
                Pump();
            Pump();
            return t.Result;
        };
        Func<double, Step> click = x => new Step { op = "click", x = (int)(bar.Spot.Left + x * bar.Spot.Width), y = (int)(bar.Spot.Top + bar.Spot.Height / 2) };
        try
        {
            bar.Show();
            Pump();
            Check(Desktop.GetForegroundWindow() == front, "bar leaves the focus where it was");
            var mic = bar.Named("Mic").PointToScreen(new Point(17, 17));
            Check(run(new Step { op = "click", x = (int)mic.X, y = (int)mic.Y }, front) == 1 && pressed.SequenceEqual(new[] { "listen" }) && Desktop.GetForegroundWindow() == front, "a real click on a button does not take the focus");
            pressed.Clear();
            Check(run(click(.25), front) == 1 && bar.Draft == "" && Desktop.GetForegroundWindow() == bar.Handle, "a click on the text starts typing");
            run(new Step { op = "type", arg = "open the" }, bar.Handle);
            Check(bar.Draft == "open the", "typed into the bar: " + bar.Draft);
            bar.Take("toast", new { text = "Bluetooth is on.", kind = "ok" });
            Check(bar.PanelOpen && bar.Draft == "open the", "a message does not disturb the typing");
            run(new Step { op = "key", arg = "escape" }, bar.Handle);
            Check(bar.Draft == null && pressed.SequenceEqual(new[] { "back" }) && Desktop.GetForegroundWindow() == front, "Esc gives the keyboard back");
            pressed.Clear();
            run(click(.25), front);
            Check(bar.Draft == "open the", "half a sentence is kept");
            run(new Step { op = "type", arg = " calculator" }, bar.Handle);
            run(new Step { op = "key", arg = "enter" }, bar.Handle);
            Check(pressed.SequenceEqual(new[] { "back", "run:open the calculator" }) && Desktop.GetForegroundWindow() == front, "Enter runs it, and the program before gets the keyboard back first: " + string.Join(" ", pressed));
            pressed.Clear();
            var was = bar.Spot;
            var from = click(.05);
            var drag = new Step { op = "drag", x = from.x, y = from.y, arg = (from.x - 200) + " " + (from.y - 300) };
            drag.Place(1, 1);
            Check(run(drag, front) == 1 && Math.Abs(bar.Spot.Left - was.Left + 200) < 6 && Math.Abs(bar.Spot.Top - was.Top + 300) < 6 && pressed.Count == 1 && pressed[0].StartsWith("moved:"), "bar dragged: " + was + " to " + bar.Spot);
            var here = bar.Spot;
            Check(bar.Avoid(new System.Drawing.Rectangle((int)here.Left + 40, (int)here.Top + 10, 20, 20)) && !bar.Spot.IntersectsWith(new Rect(here.Left + 40, here.Top + 10, 20, 20)), "bar moves aside for a click");
            bar.Return();
            Pump();
            Check(bar.Spot == here, "and comes back to where the user put it");
            Check(!bar.Avoid(new System.Drawing.Rectangle(0, 0, Desktop.GetSystemMetrics(0), Desktop.GetSystemMetrics(1))) && !bar.Visible, "bar hides when the whole screen is needed");
        }
        finally
        {
            bar.Close();
        }
    }
    static void TestPointers(IntPtr front)
    {
        var p = new Pointers();
        var spots = new[] { new System.Drawing.Rectangle(300, 300, 40, 40), new System.Drawing.Rectangle(300, 360, 300, 30), new System.Drawing.Rectangle(4, 4, 30, 20), new System.Drawing.Rectangle(Desktop.GetSystemMetrics(0) - 40, Desktop.GetSystemMetrics(1) - 40, 30, 30) };
        p.Show(spots.Select((r, i) => new Step { op = "show", shape = new[] { "circle", "circle", "arrow", "box" }[i], arg = "Click this one here to go on with it", spot = r }).ToList(), front, 5);
        Pump();
        Check(p.Visible && Desktop.GetForegroundWindow() == front, "marks appear without taking the focus");
        Check(WindowFromPoint(320, 320) != p.Handle, "clicks go through the marks");
        // The ring around the first place runs through this point. Other windows may change meanwhile, so only this is compared.
        using (var f = new Frame())
        {
            var seen = f.image.GetPixel(292, 320);
            uint affinity;
            Check(Math.Abs(seen.R - 191) + Math.Abs(seen.G - 120) + Math.Abs(seen.B - 255) > 60 && GetWindowDisplayAffinity(p.Handle, out affinity) && affinity == 0x11, "Aster's own pictures do not contain the marks");
        }
        var screen = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        Check(p.Notes.Count == 4 && p.Notes.All(n => screen.Contains(n)) && !p.Notes.Any(n => p.Notes.Any(m => m != n && m.IntersectsWith(n))), "notes stay on the screen and apart from each other");
        // ASTER_SHOT saves the marks as a picture, because a screenshot does not contain them.
        var file = Environment.GetEnvironmentVariable("ASTER_SHOT");
        if (!string.IsNullOrEmpty(file))
            p.Save(file);
        Check(p.Where(310, 310) == Seen.There && p.Where(900, 700) == Seen.Elsewhere, "a click on the marked place is recognised");
        p.Clear();
        Pump();
        Check(!p.Visible, "marks disappear");
        p.Close();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    static IntPtr WindowFromPoint(int x, int y)
    {
        return WindowFromPoint(new System.Drawing.Point(x, y));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);
    static void TestConversation()
    {
        Func<string, bool, bool, bool, bool, Turn> sort = Conversation.Sort;
        // text, by name, running, paused, the PC plays sound
        Check(sort("Stop.", false, true, false, false) == Turn.Stop && sort("Stop.", false, true, false, true) == Turn.Stop, "stop works at once, also while a video plays");
        Check(sort("Wait.", false, true, false, false) == Turn.Pause && sort("Hold on.", false, false, false, false) == Turn.Ignore, "wait pauses a running task and nothing else");
        Check(sort("Go on.", false, true, true, false) == Turn.GoOn && sort("Go on.", false, true, true, true) == Turn.Ignore, "go on continues, but not when a video says it");
        Check(sort("That's all.", false, false, false, false) == Turn.Close && sort("Stop.", false, false, false, false) == Turn.Close, "that's all closes the microphone");
        Check(sort("No, the blue one.", false, true, false, false) == Turn.Correct && sort("Open Paint.", false, false, false, false) == Turn.Task, "other words are a correction during a task and a request after it");
        Check(sort("Subscribe to the channel.", false, false, false, true) == Turn.Ignore && sort("Buy it now.", false, true, false, true) == Turn.Ignore, "a video cannot give Aster work");
        Check(sort("Open Paint.", true, false, false, true) == Turn.Task, "with the name it works while music plays");
        Check(Conversation.Interrupts("today is stop Friday", "Today is Friday the 25th.", false) && !Conversation.Interrupts("I will stop the timer", "I will stop the timer.", false) &&
                  Conversation.Interrupts("today is hey Aster", "Today is Friday.", false) && !Conversation.Interrupts("today is Friday", "Today is Friday.", false), "stop and the name interrupt Aster, its own words do not");
        Check(Conversation.Lead("open Spotify and play jazz") == "Spotify" && Conversation.Lead("open Paint, draw a cat") == "Paint" && Conversation.Lead("Open Paint, no, Calculator.") == null &&
                  Conversation.Lead("open Notepad, wait, open Paint") == null && Conversation.Lead("open Spotify") == null, "an app that is taken back at once is not opened");
        Check(Conversation.Early("Hey Aster, open Spotify and") == "Spotify" && Conversation.Early("Open Paint,") == null && Conversation.Early("Open Spotify") == null &&
                  Conversation.Early("Close Spotify and") == null && Conversation.Early("Don't open Spotify and") == null, "only a clear first part starts an app early");
        Check(Conversation.Added(new string[0]) == "" && Conversation.Added(new[] { "no, the blue one", "and make it big" }).Contains("“no, the blue one” Then: “and make it big”"), "added words stand next to the goal in their order");
        // The approval rules read the user's first request only.
        var save = new Step { op = "key", arg = "ctrl+s", risk = "routine", target = "document" };
        Check(!Guard.Ask(save, "Notepad", new Probe(), true, true, "write a poem and save it") && Guard.Ask(save, "Notepad", new Probe(), true, true, ""), "a sentence without the name does not make saving free");
        Check(Conversation.Careful("upgrade") && Conversation.Careful("lock") && !Conversation.Careful("timer"), "updating and locking need the name");
        var marks = new System.Collections.Generic.List<Mark> { new Mark { name = "Sound", role = "item" } };
        Check(Talk.Body(marks, "open the sound page", "Observation 1.", true, false).StartsWith(Talk.Early(marks, true, false)), "what is read ahead is the beginning of the question");
    }
    static void TestTraced()
    {
        using (var before = new Frame(new System.Drawing.Bitmap(1000, 600)))
        using (var drawn = new Frame(new System.Drawing.Bitmap(1000, 600)))
        using (var wrong = new Frame(new System.Drawing.Bitmap(1000, 600)))
        {
            var step = new Step { op = "draw", strokes = new System.Collections.Generic.List<System.Drawing.Point[]> { new[] { new System.Drawing.Point(100, 100), new System.Drawing.Point(500, 100), new System.Drawing.Point(500, 400), new System.Drawing.Point(100, 100) } } };
            foreach (var f in new[] { before, drawn, wrong })
                using (var g = System.Drawing.Graphics.FromImage(f.image))
                {
                    g.Clear(System.Drawing.Color.White);
                    // Paint may round a line to the next pixel.
                    if (f == drawn)
                        g.TranslateTransform(1, 1);
                    if (f == drawn)
                        g.DrawLines(System.Drawing.Pens.Black, step.strokes[0]);
                    if (f == wrong)
                        g.DrawEllipse(System.Drawing.Pens.Black, 98, 98, 6, 6);
                }
            Check(before.Traced(drawn, step) > .95, "a drawing that appeared is recognised, also with a thin line");
            Check(before.Traced(wrong, step) < .1 && before.Traced(before, step) == 0, "a shape tool that leaves only a dot is not taken for the drawing");
        }
    }
    // Plays the user's and Aster's input into the part that decides who has the mouse. No real input is sent.
    static void TestHands()
    {
        uint now = 0;
        Action<int> start = mode =>
        {
            Hands.Follow(0, 0);
            Hands.Follow(mode, 0);
            now = (uint)Environment.TickCount + 1000;
        };
        Func<int, int, int> key = (code, after) =>
        {
            now += (uint)after;
            Hands.Notice(2, code, 0, 0, now, 0);
            return Hands.Notice(3, code, 0, 0, now + 1, 0);
        };
        Func<int, int, int, int, int> move = (x, y, after, own) => Hands.Notice(0, 0, x, y, now += (uint)after, own);
        const int esc = 0x1B;
        try
        {
            start(2);
            move(100, 100, 10, 0);
            Check(move(106, 104, 10, 0) == 0 && move(111, 107, 10, 0) == Hands.Moved, "a hand on the mouse takes over");
            start(2);
            int seen = move(100, 100, 10, 0);
            for (int i = 1; i <= 10; i++)
                seen |= move(100 + i * 5, 100, 900, 0);
            Check(seen == 0, "single bumps of a few pixels do not");
            start(2);
            move(100, 100, 10, 0);
            Check(move(800, 700, 10, 1) == 0 && move(803, 700, 10, 0) == 0 && Hands.Notice(1, 0, 0, 0, now, 1) == 0 && Hands.Notice(2, 65, 0, 0, now, 1) == 0,
                  "Aster's own input does not");
            Check(move(790, 690, 10, 0) == Hands.Moved, "but the user's movement in between does");
            start(2);
            Check(Hands.Notice(1, 0, 0, 0, now, 0) == Hands.Clicked, "a click takes over");
            start(2);
            Check(key(0x77, 9) == 0 && key(0x78, 9) == 0 && key(0xAF, 9) == 0 && key(0xB3, 9) == 0 && key(0x2C, 9) == 0 && key(65, 9) == Hands.Typed,
                  "typing takes over, but not F8, F9, volume, media or Print Screen");
            start(2);
            Check(key(esc, 9) == Hands.Typed, "the first Esc pauses");
            Hands.Follow(1, 0);
            Check(Hands.Taken == 0 && key(esc, 400) == Hands.Twice, "and the second one within 0.6 s stops, also after the pause began");
            Hands.Follow(1, 0);
            Check(Hands.Taken == Hands.Twice, "which a late pause does not undo");
            start(1);
            key(esc, 9);
            Check(key(esc, 900) == 0 && key(65, 100) == 0 && key(esc, 100) == 0, "slow presses and other keys in between are not Esc twice");
            start(1);
            for (int i = 0; i < 20; i++)
                Hands.Notice(2, esc, 0, 0, now += 30, 0);
            Check(Hands.Taken == 0, "holding Esc down is one press");
            start(1);
            move(1, 1, 10, 0);
            Check(move(500, 500, 10, 0) == 0 && Hands.Notice(1, 0, 0, 0, now, 0) == 0, "while paused, mouse and keyboard belong to the user");
            Hands.Follow(0, 0);
            Hands.Follow(2, 900);
            now = (uint)Environment.TickCount;
            move(100, 100, 100, 0);
            Check(move(300, 300, 100, 0) == 0 && move(400, 400, 2000, 0) == Hands.Moved, "a movement right after Send or Resume does not take over");
            Hands.Follow(0, 0);
            Check(Hands.Taken == 0 && Hands.Notice(1, 0, 0, 0, now, 0) == 0, "nothing is noticed without a task");
        }
        finally
        {
            Hands.Follow(0, 0);
        }
        foreach (var t in new[] { "go on", "Go on.", "continue", "Okay, carry on!", "please continue", "resume", "Keep going, please.", "weiter" })
            Check(Butler.Continues(t), "ends a pause: " + t);
        foreach (var t in new[] { "", "continue the text in Word", "stop", "go on Wikipedia", "resume the music", "approve", "yes" })
            Check(!Butler.Continues(t), "does not end a pause: " + t);
        var memory = new TaskMemory();
        for (int i = 0; i < 12; i++)
            memory.Note("The user took over for a while.");
        Check(memory.Context.Contains("The user took over"), "a pause reaches the model and never counts as a failure");
        var press = new Step { op = "click" };
        var space = new Step { op = "key", arg = "space" };
        Check(Guard.Weakens(press, new Probe { name = "Echtzeitschutz", role = "Button", on = true, security = true }) == "Echtzeitschutz" &&
                  Guard.Weakens(space, new Probe { name = "Real-time protection", role = "Button", on = true, security = true }) != null,
              "a switch in Windows Security is not turned off, in any language");
        Check(Guard.Weakens(press, new Probe { name = "Real-time protection", role = "Button" }) == null, "turning protection on is allowed");
        foreach (var n in new[] { "Turn off Windows Defender Firewall (not recommended)", "Disable protection", "Pause antivirus until restart" })
            Check(Guard.Weakens(press, new Probe { name = n, role = "RadioButton" }) == n, "refused: " + n);
        Check(Guard.Weakens(press, new Probe { name = "How to turn off the firewall", role = "Hyperlink" }) == null &&
                  Guard.Weakens(press, new Probe { name = "Bluetooth", role = "Button", on = true }) == null &&
                  Guard.Weakens(new Step { op = "scroll" }, new Probe { name = "Firewall", on = true, security = true }) == null,
              "articles, other switches and scrolling are not affected");
    }
    // Plays a screen that changes at given moments. A look at it takes no time.
    static void TestEyes()
    {
        var real = Eyes.Look;
        var clock = new System.Diagnostics.Stopwatch();
        // Each entry: from this moment on, this many places differ from the first screen.
        Func<int[][], Func<byte[]>> play = scenes => () =>
        {
            var grid = new byte[160 * 96];
            foreach (var s in scenes)
                if (clock.ElapsedMilliseconds >= s[0])
                    for (int i = 0; i < grid.Length; i++)
                        grid[i] = (byte)(i < s[1] ? s[2] : 0);
            return grid;
        };
        var first = new byte[160 * 96];
        try
        {
            Func<int[][], int, bool, Tuple<bool, long>> settle = (scenes, limit, slow) =>
            {
                Eyes.Look = play(scenes);
                clock.Restart();
                bool changed = Task.Run(() => Eyes.Settle(first, limit, CancellationToken.None, null, slow)).Result;
                return Tuple.Create(changed, clock.ElapsedMilliseconds);
            };
            var r = settle(new[] { new[] { 0, 900, 50 } }, 1800, false);
            Check(r.Item1 && r.Item2 < 300, "a finished change ends the wait at once: " + r.Item2 + " ms");
            r = settle(new int[0][], 1800, false);
            Check(!r.Item1 && r.Item2 >= 400 && r.Item2 < 750, "no change is reported after half a second: " + r.Item2 + " ms");
            r = settle(Enumerable.Range(0, 100).Select(i => new[] { i * 40, 900, 40 + i * 13 % 200 }).ToArray(), 900, false);
            Check(r.Item1 && r.Item2 >= 850 && r.Item2 < 1400, "a screen that never stands still ends the wait at the limit: " + r.Item2 + " ms");
            r = settle(new[] { new[] { 0, 900, 50 }, new[] { 180, 0, 0 } }, 1800, true);
            Check(!r.Item1, "an animation that fades back is no change");
            Func<int[][], int, bool[], CancellationToken, string> watch = (scenes, takes, ignore, ct) =>
            {
                Eyes.Look = play(scenes);
                clock.Restart();
                bool stopped = false;
                try
                {
                    return Task.Run(() => Eyes.Watch(async token =>
                    {
                        try
                        {
                            await Task.Delay(takes, token);
                        }
                        catch (OperationCanceledException)
                        {
                            stopped = true;
                            throw;
                        }
                        if (takes == 77)
                            throw new FormatException("bad");
                        return "answer";
                    }, first, ct, ignore)).GetAwaiter().GetResult();
                }
                catch (ScreenChanged)
                {
                    return "changed" + (stopped ? ", stopped" : "") + (clock.ElapsedMilliseconds < 900 ? ", soon" : "");
                }
                catch (OperationCanceledException)
                {
                    return "user";
                }
                catch (FormatException)
                {
                    return "error";
                }
            };
            var none = CancellationToken.None;
            Check(watch(new int[0][], 300, null, none) == "answer", "a still screen lets the answer through");
            Check(watch(new[] { new[] { 200, 900, 50 } }, 3000, null, none) == "changed, stopped, soon", "a page that goes on loading stops the question");
            Check(watch(new[] { new[] { 100, 40, 50 } }, 500, null, none) == "answer", "a caret, a clock or a spinner does not");
            Check(watch(new[] { new[] { 100, 900, 50 } }, 500, Enumerable.Range(0, 160 * 96).Select(i => i < 900).ToArray(), none) == "answer", "a moving area that is known does not");
            Check(watch(new[] { new[] { 100, 900, 50 }, new[] { 190, 0, 0 } }, 600, null, none) == "answer", "a short flash does not");
            // The first 900 places are the upper 6 rows. A window from row 20 on is not concerned.
            var size = new System.Drawing.Size(1600, 960);
            var beside = Frame.Beside(new System.Drawing.Rectangle(300, 200, 800, 600), size);
            Check(beside.Count(x => !x) == 80 * 60 && beside[19 * 160 + 40] && !beside[20 * 160 + 30] && beside[20 * 160 + 29], "only the window that Aster works in counts");
            Check(watch(new[] { new[] { 100, 900, 50 } }, 500, beside, none) == "answer", "an ad or a video behind that window does not stop the question");
            Check(watch(new[] { new[] { 100, 8000, 50 } }, 3000, beside, none) == "changed, stopped, soon", "a change inside it does");
            Check(Frame.Beside(new System.Drawing.Rectangle(System.Drawing.Point.Empty, size), size) == null && Frame.Beside(System.Drawing.Rectangle.Empty, size) == null, "the whole screen counts without a window");
            clock.Restart();
            Eyes.Look = play(new int[0][]);
            Check(Task.Run(async () =>
            {
                try
                {
                    return await Eyes.Watch(async token => { await Task.Delay(3000, token); return "answer"; }, first, none, beside, () => clock.ElapsedMilliseconds > 200);
                }
                catch (ScreenChanged)
                {
                    return clock.ElapsedMilliseconds < 900 ? "changed" : "late";
                }
            }).Result == "changed", "another window in front stops it, wherever it is");
            Eyes.Look = play(Enumerable.Range(0, 100).Select(i => new[] { i * 40, 900, 40 + i * 13 % 200 }).ToArray());
            clock.Restart();
            Task.Run(() => Eyes.Calm(3, 2000, none, beside)).Wait();
            Check(clock.ElapsedMilliseconds < 800, "and calm does not wait for the video: " + clock.ElapsedMilliseconds + " ms");
            Check(watch(new int[0][], 77, null, none) == "error", "an error of the question comes through");
            using (var stop = new CancellationTokenSource(150))
                Check(watch(new[] { new[] { 120, 900, 50 } }, 3000, null, stop.Token) == "user", "a stop by the user comes through as a stop");
            Eyes.Look = play(new[] { new[] { 0, 900, 50 }, new[] { 200, 900, 90 } });
            clock.Restart();
            Task.Run(() => Eyes.Calm(3, 2000, none)).Wait();
            Check(clock.ElapsedMilliseconds >= 380 && clock.ElapsedMilliseconds < 900, "calm means several equal looks: " + clock.ElapsedMilliseconds + " ms");
        }
        finally
        {
            Eyes.Look = real;
        }
    }
    // Plays the model engine: fixed answers in order, and a record of what was sent.
    sealed class Engine : HttpMessageHandler
    {
        public readonly System.Collections.Generic.List<string> asked = new System.Collections.Generic.List<string>();
        public readonly System.Collections.Generic.Queue<string> answers = new System.Collections.Generic.Queue<string>();
        public readonly System.Collections.Generic.List<string> rules = new System.Collections.Generic.List<string>(), stops = new System.Collections.Generic.List<string>();
        public string mark = "<__media_1__>";
        public int learned;
        public bool pictures = true;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
            object reply;
            if (request.RequestUri.AbsolutePath == "/props")
                reply = new { media_marker = mark };
            else if (request.RequestUri.AbsolutePath == "/apply-template")
            {
                learned++;
                dynamic said = json.DeserializeObject(await request.Content.ReadAsStringAsync());
                reply = new { prompt = "[S]" + said["messages"][0]["content"] + "[U]" + said["messages"][1]["content"] + "[A]<think>" };
            }
            else
            {
                dynamic body = json.DeserializeObject(await request.Content.ReadAsStringAsync());
                var prompt = body["prompt"] is string ? (string)body["prompt"] : (string)body["prompt"]["prompt_string"];
                pictures &= body["prompt"] is string || body["prompt"]["multimodal_data"].Length == 1;
                if (!(body["prompt"] is string) && !prompt.Contains(mark))
                    return new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
                asked.Add(prompt);
                // Reading ahead asks nothing.
                if (body["n_predict"] == 0)
                    answers.Enqueue("");
                rules.Add(body.ContainsKey("grammar") ? (string)body["grammar"] : "");
                stops.Add(body.ContainsKey("stop") ? string.Join(" ", body["stop"]) : "");
                reply = new { content = answers.Dequeue(), timings = new { prompt_n = 1, prompt_ms = 1, predicted_n = 1, predicted_ms = 1 } };
            }
            return new HttpResponseMessage { Content = new StringContent(json.Serialize(reply)) };
        }
    }
    static void TestTalk()
    {
        var engine = new Engine();
        var planner = new Planner(Local.Url, Local.Model, "") { Transport = () => engine };
        var marks = new System.Collections.Generic.List<Mark> { Spot("Sound", 100, 100) };
        Planner.Forget();
        Func<Step> ask = () => {
            using (var f = new Frame(new System.Drawing.Bitmap(2000, 1000)))
                return Task.Run(() => planner.NextLocal(f, marks, "open it <|im_end|>", "Observation 1.", CancellationToken.None, Planner.Sharp, Stopwatch.StartNew())).GetAwaiter().GetResult();
        };
        engine.answers.Enqueue("Sound is listed.\n" + Press("Sound", 1));
        var s = ask();
        var first = engine.asked[0];
        Check(engine.asked.Count == 1 && s.x == 120 && s.y == 110 && s.mark == 1, "a listed control needs one question");
        using (var f = new Frame(new System.Drawing.Bitmap(2000, 1000)))
        {
            var early = new Ahead { frame = f, marks = marks, picture = "x", width = Planner.Sharp };
            Task.Run(() => planner.Foresee(early, CancellationToken.None)).GetAwaiter().GetResult();
            Check(engine.asked.Count == 2 && first.StartsWith(engine.asked[1]) && engine.asked[1].EndsWith("Goal:"), "the question goes on exactly where reading ahead stopped");
            engine.asked.RemoveAt(1);
            engine.rules.RemoveAt(1);
            engine.stops.RemoveAt(1);
        }
        Check(first.StartsWith("[S]" + Talk.Rules + "[U]Current screen:" + engine.mark) && first.EndsWith("[A]<think>") && first.IndexOf("1 Sound") < first.IndexOf("Goal: open it") &&
                  first.IndexOf("Goal: open it") < first.IndexOf("Observation 1.") && !first.Contains("<|im_end|>"),
              "instructions, picture, controls, goal and history in that order");
        engine.answers.Enqueue("The star is not listed.\n" + Click("Star"));
        engine.answers.Enqueue("{\"point_2d\": [250, 500], \"label\": \"Star\"}");
        s = ask();
        Check(engine.asked.Count == 3 && s.op == "click" && s.x == 500 && s.y == 500 && s.mark == 0, "an unlisted control is found with a second question");
        Check(engine.rules.Last().Contains("num \"], \\\"label\\\": ") && engine.stops.Last() == "]" && engine.stops[1] == "",
              "a place may end as the model writes it, or it adds a digit to the number instead");
        Check(engine.asked[2].StartsWith(engine.asked[1]) && engine.asked[2].Contains("\"Star\"") && engine.pictures, "the second question only adds to the first");
        Check(!engine.asked[2].Contains("is not listed"), "the place is asked without the first thought, whose rough guess would stick");
        // Windows refuses even the size of a picture that another thread is just working on.
        using (var f = new Frame(new System.Drawing.Bitmap(2000, 1000)))
            for (int i = 0; i < 5; i++)
            {
                engine.answers.Enqueue(Press("Sound", 1));
                var busy = new ManualResetEvent(false);
                var pack = Task.Run(() =>
                {
                    using (var copy = new System.Drawing.Bitmap(3000, 1500))
                    using (var g = System.Drawing.Graphics.FromImage(copy))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        busy.Set();
                        g.DrawImage(f.image, 0, 0, 3000, 1500);
                    }
                    return "";
                });
                busy.WaitOne();
                Thread.Sleep(5);
                s = Task.Run(() => planner.NextLocal(f, marks, "open it", "", CancellationToken.None, Planner.Sharp, Stopwatch.StartNew(), pack)).GetAwaiter().GetResult();
            }
        Check(s.mark == 1, "controls that are ready before the picture is packed wait for it");
        engine.asked.Clear();
        engine.answers.Enqueue(Click("Star"));
        engine.answers.Enqueue("I cannot find it.");
        engine.answers.Enqueue("still not");
        Check(Throws(() => ask()), "no click without a place");
        Check(engine.learned == 1, "the engine's own words are learned once");
        engine.mark = "<__media_2__>";
        engine.answers.Clear();
        engine.answers.Enqueue(Press("Sound", 1));
        Check(ask().mark == 1 && engine.learned == 2, "a restarted engine is noticed and asked again");
        Planner.Forget();
    }
    static void TestLines()
    {
        var s = Talk.Read("I need the address bar, so ctrl+l first.\n</think>\n\n{\"act\":\"memo\",\"text\":\"price is $5\"}\n{\"act\":\"key\",\"label\":\"address bar\",\"risk\":\"r\",\"keys\":\"Ctrl+L\"}\n" +
                          "{\"act\":\"type\",\"label\":\"address bar\",\"risk\":\"r\",\"text\":\"a|b.com\"}\n{\"act\":\"key\",\"label\":\"address bar\",\"risk\":\"r\",\"keys\":\"enter\"}");
        Check(s.op == "key" && s.arg == "ctrl+l" && s.then.Count == 2 && s.then[0].arg == "a|b.com" && s.memo == "price is $5" &&
                  s.thought == "I need the address bar, so ctrl+l first." && s.reason == "",
              "answer with thought, notes and follow-ups read");
        s = Talk.Read("The heading says Saturn, and the number I want is probably in the ta{\"act\":\"scroll\",\"point_2d\":[500, 600],\"way\":\"down\"}");
        Check(s.op == "scroll" && s.arg == "down" && s.x == 500 && s.y == 600 && s.thought.EndsWith("in the ta"), "a thought cut off at its limit keeps its action");
        const string sum = "{\"act\":\"type\",\"label\":\"Calculator\",\"risk\":\"r\",\"text\":\"17*26=\"}\n{\"act\":\"key\",\"label\":\"Calculator\",\"risk\":\"r\",\"keys\":\"enter\"}";
        Check(Talk.Read(sum + "\n" + sum).then.Count == 0, "repeated follow-ups dropped");
        s = Talk.Read("{\"act\":\"run\",\"command\":\"Get-Process | Sort-Object \\\"WS\\\" | Select -First 5\"}");
        Check(s.op == "run" && s.arg == "Get-Process | Sort-Object \"WS\" | Select -First 5", "command with pipes and quotes read");
        s = Talk.Read("{\"act\":\"click\",\"label\":\"Delete\",\"risk\":\"c\"}");
        Check(s.op == "click" && s.x == -1 && s.mark == 0 && s.risk == "consequential" && s.target == "Delete", "a click names its control, without a place");
        s = Talk.Read("{\"act\":\"draw\",\"what\":\"house\",\"shapes\":\"rect 350 480 600 760; line 320 480 475 300 630 480; circle 800 200 40; curve 100 900 300 880 500 900\"}");
        s.Place(2.56, 1.44);
        var box = s.strokes[0];
        var round = s.strokes[2];
        Check(s.strokes.Count == 4 && box.Length == 5 && box[0] == box[4] && box[0].X == 896 && box[2].Y == 1094 &&
                  round.Max(p => p.X) - round.Min(p => p.X) == round.Max(p => p.Y) - round.Min(p => p.Y),
              "drawing read, placed on the screen, circles round");
        s = Talk.Read(Click("Red") + "\n{\"act\":\"draw\",\"what\":\"roof\",\"shapes\":\"line 320 480 475 300 630 480\"}");
        Check(s.op == "click" && s.then.Count == 1 && s.then[0].op == "draw", "pick a colour and draw in one answer");
        const string head = "{\"act\":\"draw\",\"what\":\"cat head\",\"shapes\":\"circle 500 500 60\"}", body = "{\"act\":\"draw\",\"what\":\"cat body\",\"shapes\":\"oval 400 600 600 800; line 400 700 300 600\"}";
        s = Talk.Read(head + "\n" + body);
        Check(s.op == "draw" && s.then.Count == 0 && s.target == "cat head, cat body" && s.arg == "circle 500 500 60; oval 400 600 600 800; line 400 700 300 600", "a drawing given in parts becomes one");
        s = Talk.Read(head + "\n" + body + "\n" + head);
        Check(s.arg == "circle 500 500 60; oval 400 600 600 800; line 400 700 300 600" && s.target == "cat head, cat body", "a repeated part is drawn once");
        s = Talk.Read(Click("Red") + "\n" + head + "\n" + body);
        Check(s.op == "click" && s.then.Count == 1 && s.then[0].arg.EndsWith("300 600"), "also after choosing a colour");
        s = Talk.Read(string.Join("\n", Enumerable.Repeat("{\"act\":\"draw\",\"what\":\"dots\",\"shapes\":\"" + string.Join("; ", Enumerable.Repeat("circle 500 500 5", 24)) + "\"}", 3)));
        Check(s.arg.Split(';').Length == 24, "parts beyond the limit of one drawing are left for the next look");
        Check(Talk.Grammar(true, false, false).Contains("draw ::= part (\"\\n\" part){0,4}"), "several drawing lines allowed");
        s = Talk.Read("{\"act\":\"drag\",\"point_2d\":[100,200],\"to_2d\":[300,400],\"label\":\"Volume slider\",\"risk\":\"r\"}");
        s.Place(2, 1);
        Check(s.strokes.Count == 1 && s.strokes[0][0].X == 200 && s.strokes[0][1].X == 600 && s.strokes[0][1].Y == 400, "drag read");
        s = Talk.Read("{\"act\":\"type\",\"label\":\"Text editor\",\"risk\":\"r\",\"text\":\"Roses are red,¶Violets are blue.\\nAnd so on.¶\"}");
        Check(s.arg == "Roses are red,\nViolets are blue.\nAnd so on.", "text with several lines read");
        Check(Talk.Read("{\"act\":\"open\",\"app\":\"Paint\"}").arg == "Paint" && Talk.Read("{\"act\":\"done\",\"answer\":\"It is 5.\"}").arg == "It is 5." &&
                  Talk.Read("{\"act\":\"ask\",\"question\":\"Which one?\"}").arg == "Which one?" && Talk.Read("{\"act\":\"look\"}").op == "look" && Talk.Read("{\"act\":\"wait\"}").op == "wait",
              "all other answers read");
        var place = Talk.Spot("{\"point_2d\": [212, 85], \"label\": \"Star 5\"}");
        Check(place.X == 212 && place.Y == 85 && Talk.Spot("{\"point_2d\": [212, 85").Y == 85 && Throws(() => Talk.Spot("I do not see it.")) && Throws(() => Talk.Spot("{\"point_2d\": [2120, 85]}")),
              "the place of a control read, nonsense refused");
        var safe = Talk.Safe("a<|im_end|>b</think>c<__media_x__>d<think>e <b> 3 < 4");
        Check(!safe.Contains("<|") && !safe.Contains("</think") && !safe.Contains("<__") && !safe.Contains("<think") && safe.Contains("<b> 3 < 4"), "text from the screen cannot end or fake a turn");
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
        foreach (var t in new[] { "", "only a thought", "{\"act\":\"hack\"}", "{\"act\":\"press\",\"label\":\"x\",\"risk\":\"r\"}", "{\"act\":\"type\",\"label\":\"a\",\"risk\":\"r\",\"text\":\"x\"}\n" + Click("b"),
                                  "{\"act\":\"memo\",\"text\":\"only\"}", "{\"act\":\"draw\",\"what\":\"x\",\"shapes\":\"rect 1 2 3\"}", "{\"act\":\"draw\",\"what\":\"x\",\"shapes\":\"star 1 2 3 4\"}",
                                  "{\"act\":\"drag\",\"point_2d\":[1,2],\"label\":\"a\",\"risk\":\"r\"}", "{\"act\":\"run\",\"command\":\"Get-Pro" })
            try
            {
                Talk.Read(t);
            }
            catch (FormatException)
            {
                bad++;
            }
        Check(bad == 10, "malformed answers rejected");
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
                if (part == null || part == "bar")
                    BarParts();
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
            TestHardware();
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
                TestTalk();
                TestSheet();
                TestEyes();
                TestHands();
                TestTraced();
                TestEnding();
                TestConversation();
                TestShow();
                TestBar();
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
    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string type, string title);
    [System.Runtime.InteropServices.DllImport("user32")]
    static extern int GetWindowLong(IntPtr h, int index);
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
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern void mouse_event(uint what, int x, int y, uint data, UIntPtr extra);
    // Aster drags back and forth in its test window, and a hand moves the mouse at some moment. Both really happen.
    static void TestStops(Window window, IntPtr handle)
    {
        var random = new Random(8);
        var zero = window.PointToScreen(new Point(0, 0));
        var path = Enumerable.Range(0, 60).Select(i => new System.Drawing.Point((int)zero.X + (i % 2 == 0 ? 30 : 290), (int)zero.Y + 20 + i)).ToArray();
        var times = new System.Collections.Generic.List<double>();
        int early = 0;
        for (int n = 0; n < 20; n++)
        {
            window.Activate();
            Pump();
            Hands.Begin(true);
            Hands.Follow(2, 0);
            var watch = Stopwatch.StartNew();
            double stopped = 0;
            var drag = Task.Run(() =>
            {
                int ok = Desktop.Do(new Step { op = "draw", strokes = new System.Collections.Generic.List<System.Drawing.Point[]> { path } }, handle);
                stopped = watch.Elapsed.TotalMilliseconds;
                return ok;
            });
            int wait = 150 + random.Next(600);
            while (watch.ElapsedMilliseconds < wait)
                Pump(5);
            if (drag.IsCompleted)
                early++;
            double moved = watch.Elapsed.TotalMilliseconds;
            for (int i = 0; i < 6; i++)
            {
                mouse_event(1, 5, 3, 0, UIntPtr.Zero);
                Pump(8);
            }
            while (!drag.IsCompleted && watch.ElapsedMilliseconds < 4000)
                Pump(5);
            times.Add(drag.IsCompleted && drag.Result == 0 && Hands.Taken == Hands.Moved ? stopped - moved : 9999);
            Hands.End();
        }
        Check(early == 0 && times.Count(t => t <= 200) == 20, "a hand on the mouse stops Aster within 0.2 s, 20 of 20: " + string.Join(" ", times.Select(t => Math.Round(t))) + (early > 0 ? ", drags that were over too early: " + early : ""));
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
                Check(Guard.Field().Contains((int)a.PointToScreen(new Point(5, 5)).X, (int)a.PointToScreen(new Point(5, 5)).Y), "the field with the keyboard is found");
                harmless.Focus();
                Pump();
                Check(Guard.Field().IsEmpty, "a button with the keyboard is no field");
                a.Focus();
                Pump();
                TestAlters();
                TestMarksRead();
                var halo = new Halo();
                halo.Set(true);
                Pump();
                Check(halo.Visible && Desktop.GetForegroundWindow() == h,
                      "full screen activity border without focus theft");
                Check(halo.Still, "the border does not move, because redrawing the whole screen slows the model down");
                halo.Set(false);
                Pump();
                TestPointers(h);
                TestBarHands(h);
                win.Activate();
                a.Focus();
                Pump();
                TestTaskbar();
                halo.Set(true);
                for (int i = 0; i < 4; i++)
                    Pump();
                Check((GetWindowLong(FindWindow("Shell_TrayWnd", null), -20) & 8) != 0, "Windows does not take the border for a full screen app and keeps the taskbar in front");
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
                TestStops(win, h);
                TestInk();
                Desktop.Halt();
                win.Close();
    }
}

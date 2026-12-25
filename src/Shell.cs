using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

partial class Aster
{
    WebView2 browser;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8000000 };
    bool ready, config, paused, viewMode, showMode, metering;
    string[] voices;
    string endpoint, model, secret;
    string lastEar = "", status = "";
    int approvalId, remounts;
    string crashNote;
    Meter meter;
    string settingsFile = Path.Combine(Local.Root, "preferences.json");
    class Preferences
    {
        public bool strict { get; set; }
        public bool dock { get; set; }
        public bool talk { get; set; }
        public bool wake { get; set; }
        public bool jarvis { get; set; }
        public bool pin { get; set; }
        public bool vision { get; set; }
        public bool reduce { get; set; }
        public bool tray { get; set; }
        public bool commands { get; set; }
        public bool trayHint { get; set; }
        public bool stay { get; set; }
        public bool updates { get; set; }
        public bool memory { get; set; }
        public bool follow { get; set; }
        public int idle { get; set; }
        public string sensitivity { get; set; }
        public string voice { get; set; }
        public string mic { get; set; }
        // Where the user put the bar.
        public double? barX { get; set; }
        public double? barY { get; set; }
        public Preferences()
        {
            talk = true;
            wake = true;
            vision = true;
            dock = true;
            tray = true;
            commands = true;
            stay = true;
            updates = true;
            memory = true;
            follow = true;
            idle = 5;
            sensitivity = "normal";
        }
    }
    Preferences prefs;
    Recall recall = new Recall(null);
    string bookmarksFile = Path.Combine(Local.Root, "commands.json");
    System.Collections.Generic.List<string> saved = new System.Collections.Generic.List<string>();
    class Command
    {
        public string action { get; set; }
        public string text { get; set; }
        public int id { get; set; }
        public string url { get; set; }
        // The memory an edit or a deletion is about.
        public string was { get; set; }
        public string model { get; set; }
        public string key { get; set; }
        public bool forget { get; set; }
        public bool startup { get; set; }
        public Preferences prefs { get; set; }
    }
    [DllImport("user32")]
    static extern bool ReleaseCapture();
    [DllImport("user32")]
    static extern bool PostMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
    [DllImport("user32")]
    static extern bool SetWindowDisplayAffinity(IntPtr w, uint flag);
    [DllImport("user32")]
    static extern bool GetWindowRect(IntPtr w, out Bounds r);
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int left, top, right, bottom;
    }
    bool captureExcluded;
    bool Covers(Step s)
    {
        Bounds r;
        return s.Pointer && ui.IsVisible && GetWindowRect(self, out r) &&
               s.Area.IntersectsWith(System.Drawing.Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom));
    }
    string Resource(string file)
    {
        using (var reader = new StreamReader(
                   Assembly.GetExecutingAssembly().GetManifestResourceStream(file))) return reader.ReadToEnd();
    }
    void Emit(string name, object data = null)
    {
        if (closing)
            return;
        if (bar != null)
        {
            bar.Take(name, data);
            NoteBar();
        }
        if (!ready || browser == null || browser.CoreWebView2 == null)
        {
            Keep(name, data);
            return;
        }
        try
        {
            browser.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { type = name, data }));
        }
        catch (Exception e)
        {
            Diag.Error("Emit", e);
        }
    }
    void Log(string label, string msg)
    {
        Note(label + ": " + msg);
        Emit("log", new { label, msg });
    }
    void State(string text, bool busy = false)
    {
        status = text;
        Emit("status", new { text, busy, paused });
        TrayUpdate();
    }
    void SendPreferences()
    {
        PhraseBar();
        var mics = Microphone.Devices();
        Emit("settings",
             new { prefs, saved, memories = recall.Items, voices, mics, endpoint, model, hasKey = secret != "", local = Local.Installed,
                   mode = planner == null   ? "Windows"
                          : planner.Managed ? Local.Current.Label
                                            : planner.url.Host,
                   managed = planner != null && planner.Managed, localUrl = Local.Url, localId = Local.Model, localLabel = Local.Current.Label, outdated = Local.Outdated,
                   startup = Startup.Enabled, modernVoice = Ear.Available, whisper = Whisper.Available,
                   engine = Ear.Status, version = BuildDate(), number = Build.Version });
    }
    void Save(Preferences p)
    {
        var tmp = settingsFile + ".tmp";
        File.WriteAllText(tmp, json.Serialize(p));
        if (File.Exists(settingsFile))
            File.Replace(tmp, settingsFile, null);
        else
            File.Move(tmp, settingsFile);
        prefs = p;
        Local.IdleMinutes = Math.Max(1, Math.Min(120, p.idle));
        ui.Topmost = prefs.pin || job != null;
    }
    async void Preview(string name)
    {
        if (job != null || !voices.Contains(name))
            return;
        int version = ++speaking;
        inSpeech = true;
        Emit("preview", true);
        try
        {
            await speech.Say(name, prefs.jarvis ? "All systems are ready, sir. How may I help, sir?" : "All systems ready. How may I help?");
        }
        catch (Exception e)
        {
            Emit("error", e.GetBaseException().Message);
        }
        finally
        {
            if (version == speaking)
                inSpeech = false;
            Emit("preview", false);
        }
    }
    void StopMeter()
    {
        metering = false;
        if (meter != null)
        {
            meter.Dispose();
            meter = null;
        }
    }
    async void Usage()
    {
        try
        {
            var data = await Task.Run(() => Diag.Usage());
            Emit("usage", data);
        }
        catch (Exception e)
        {
            Diag.Error("Usage", e);
        }
    }
    async void InstallFromButton()
    {
        try
        {
            await InstallUpdate(System.Threading.CancellationToken.None);
        }
        catch (Exception e)
        {
            Diag.Error("Update", e);
            if (updateState != "error")
                Emit("error", e.GetBaseException().Message);
        }
    }
    void Receive(Command c)
    {
        if (closing || c == null)
            return;
        try
        {
            switch (c.action)
            {
            case "ready":
                if (ready)
                    return;
                ready = true;
                Begin();
                SendPreferences();
                Replay();
                if (job == null)
                    State("Ready");
                lastEar = "";
                UpdateEar();
                if (hotkeyError != null)
                    Emit("error", hotkeyError);
                EmitUpdate();
                if (workflow != null)
                    RunWorkflow();
                else if (planner == null || planner.Managed)
                    OpenSetup(false);
                if (resumeTask)
                    Resume();
                if (crashNote != null)
                {
                    Emit("error", "Aster restarted after an unexpected error. Details are in the log.");
                    crashNote = null;
                }
                break;
            case "drag":
                ReleaseCapture();
                PostMessage(self, 0xA1, (IntPtr)2, IntPtr.Zero);
                break;
            case "min":
                ui.WindowState = WindowState.Minimized;
                break;
            case "max":
                ui.WindowState = ui.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                break;
            case "close":
                ui.Close();
                break;
            case "quit":
                quitting = true;
                ui.Close();
                break;
            case "bar":
                Small(true);
                break;
            case "pin":
                prefs.pin = !prefs.pin;
                Save(prefs);
                SendPreferences();
                break;
            case "fresh":
                past.Clear();
                break;
            case "setupOpen":
                OpenSetup(true);
                break;
            case "setupStart":
                RunSetup();
                break;
            case "setupPause":
                StopSetup();
                break;
            case "setupFolder":
                ChooseSetupFolder();
                break;
            case "setupCard":
            {
                var reading = ReadCard();
                break;
            }
            case "setupDelete":
                AnswerOld(true);
                break;
            case "setupKeep":
                AnswerOld(false);
                break;
            case "setupClose":
                CloseSetup();
                break;
            case "setupFirst":
                setupState = "hidden";
                SendSetup();
                Start("open Paint and draw a house");
                break;
            case "checkUpdate":
            {
                var checking = CheckUpdate(false);
                break;
            }
            case "installUpdate":
                InstallFromButton();
                break;
            case "wake":
                prefs.wake = !prefs.wake;
                Save(prefs);
                resume = backoff = DateTime.MinValue;
                UpdateEar();
                SendPreferences();
                break;
            case "jarvis":
                SetJarvis(!prefs.jarvis);
                break;
            case "warm":
                if (planner != null && planner.Managed && !viewMode && job == null)
                    Local.Preload();
                break;
            case "settings":
                if (job != null)
                {
                    Emit("error", "Finish or stop the current task to change settings.");
                    break;
                }
                Small(false);
                config = true;
                UpdateEar();
                SendPreferences();
                Emit("openSettings");
                break;
            case "refresh":
                Emit("devices", Microphone.Devices());
                break;
            case "meter":
                StopMeter();
                if (config && !string.IsNullOrEmpty(c.text))
                {
                    metering = true;
                    meter = new Meter(c.text, level => Level(level));
                }
                break;
            case "usage":
                Usage();
                break;
            case "unload":
                Local.Close();
                Whisper.Close();
                Usage();
                break;
            case "logs":
                Directory.CreateDirectory(Diag.Folder);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Diag.Folder + "\"");
                break;
            case "cancelSettings":
                config = false;
                StopMeter();
                speech.Quiet();
                Emit("closeSettings");
                break;
            case "save":
                if (!config || c.prefs == null)
                    return;
                string url = (c.url ?? "").Trim(), id = (c.model ?? "").Trim();
                string token = !string.IsNullOrEmpty(c.key) ? c.key.Trim() : c.forget || url != endpoint ? "" : secret;
                Planner next = c.prefs.vision ? new Planner(url, id, token) : null;
                if (!Microphone.Devices().Contains(c.prefs.mic) && c.prefs.mic != prefs.mic)
                    throw new Exception("That microphone has disconnected. Refresh the list.");
                if (voices.Length > 0 && !voices.Contains(c.prefs.voice))
                    throw new Exception("Choose a reply voice.");
                if (c.startup != Startup.Enabled)
                    Startup.Set(c.startup);
                c.prefs.trayHint = prefs.trayHint;
                c.prefs.barX = prefs.barX;
                c.prefs.barY = prefs.barY;
                StopMeter();
                bool micChanged = c.prefs.mic != prefs.mic || c.prefs.jarvis != prefs.jarvis;
                Save(c.prefs);
                Microphone.Selected = prefs.mic;
                planner = next;
                endpoint = url;
                model = id;
                secret = token;
                // Setup is starting the model right now and turns screen tasks on by itself.
                if ((next == null || !next.Managed) && setupState != "checking")
                    Local.Close();
                config = false;
                resume = backoff = DateTime.MinValue;
                if (micChanged && listener != null)
                {
                    listener.Dispose();
                    listener = null;
                }
                Diag.Write("Settings", "Saved · wake " + prefs.wake + " · review " + prefs.strict + " · tray " +
                                           prefs.tray + " · idle " + prefs.idle + " min · mic changed " + micChanged);
                SendPreferences();
                Emit("closeSettings");
                Emit("saved");
                UpdateEar();
                break;
            case "preview":
                Preview(c.text);
                break;
            case "speechStop":
                speech.Quiet();
                break;
            case "bookmark":
                if (string.IsNullOrWhiteSpace(c.text) || c.text.Length > 3000)
                    break;
                var nextSaved = saved.ToList();
                if (!nextSaved.Remove(c.text))
                    nextSaved.Insert(0, c.text);
                File.WriteAllText(bookmarksFile, json.Serialize(nextSaved));
                saved = nextSaved;
                Emit("bookmarks", saved);
                break;
            case "memoryAdd":
            case "memoryEdit":
            case "memoryRemove":
            case "memoryClear":
            {
                string no = null;
                if (c.action == "memoryAdd")
                {
                    var said = recall.Add(c.text);
                    no = said.StartsWith("I'll") ? null : said;
                }
                else if (c.action == "memoryEdit")
                    no = recall.Edit(c.was, c.text);
                else if (c.action == "memoryRemove")
                    recall.Remove(c.was);
                else
                    recall.Clear();
                Emit("memories", recall.Items);
                if (no != null)
                    Emit("toast", new { text = no, kind = "error" });
                break;
            }
            case "viewMode":
                SetMode(c.id);
                break;
            case "inspect":
                if (!config && !string.IsNullOrWhiteSpace(c.text) && c.text.Length <= 3000)
                    Start(c.text, false, true);
                break;
            case "lookListen":
                if (!config)
                    Start(null, false, true);
                break;
            case "run":
                if (!config && !string.IsNullOrWhiteSpace(c.text) && c.text.Length <= 3000)
                {
                    if (Holding && Butler.Continues(c.text))
                        GoOn();
                    else
                        Start(c.text);
                }
                break;
            case "listen":
                // The button closes an open microphone. F9 always starts a new sentence.
                if (Talking && !capturing)
                    EndTalk();
                else if (!config && job != null && !capturing && approval == null)
                    Interject(false);
                else if (!config)
                    Start(null, false, viewMode);
                break;
            case "stop":
                Stop();
                break;
            case "pause":
                if (job != null && approval == null)
                {
                    // Reaching for this button already pauses the task. The click that follows means the same.
                    if (!paused)
                        Hold("");
                    else if ((DateTime.Now - takenAt).TotalMilliseconds > 1500)
                        GoOn();
                }
                break;
            case "allow":
                if (approval != null && c.id == approvalId)
                    approval.TrySetResult(true);
                break;
            case "deny":
                if (approval != null && c.id == approvalId)
                    Stop();
                break;
            case "copy":
                if (!string.IsNullOrEmpty(c.text))
                    Clipboard.SetText(c.text);
                break;
            }
        }
        catch (Exception ex)
        {
            Diag.Write("Command", c.action + ": " + ex.GetBaseException().Message);
            Emit("error", ex.GetBaseException().Message);
        }
    }
    async void Mount()
    {
        try
        {
            if (browser != null)
                return;
            browser = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(17, 17, 20) };
            ((Grid)ui.FindName("Root")).Children.Add(browser);
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Local.Root, ".webview"));
            if (closing)
                return;
            await browser.EnsureCoreWebView2Async(env);
            var web = browser.CoreWebView2;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.AreBrowserAcceleratorKeysEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            web.Settings.IsZoomControlEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.IsNonClientRegionSupportEnabled = true;
            web.NewWindowRequested += (o, e) => e.Handled = true;
            web.PermissionRequested += (o, e) => e.State = CoreWebView2PermissionState.Deny;
            web.NavigationStarting += (o, e) =>
            {
                if (ready || e.Uri != "about:blank" && !e.Uri.StartsWith("data:text/html"))
                    e.Cancel = true;
            };
            web.WebMessageReceived += (o, e) =>
            {
                if (e.Source != "about:blank")
                    return;
                try
                {
                    var command = json.Deserialize<Command>(e.WebMessageAsJson);
                    ui.Dispatcher.BeginInvoke(new Action(() => Receive(command)));
                }
                catch (Exception ex)
                {
                    Emit("error", ex.Message);
                }
            };
            // A crashed renderer is rebuilt in place. Tasks stop, settings and history in C# remain.
            web.ProcessFailed += (o, e) =>
            {
                if (closing)
                    return;
                Diag.Write("WebView", "Process failed: " + e.ProcessFailedKind);
                ui.Dispatcher.BeginInvoke(new Action(() =>
                                                     {
                                                         if (job != null)
                                                             Stop();
                                                         ready = false;
                                                         var old = browser;
                                                         browser = null;
                                                         ((Grid)ui.FindName("Root")).Children.Remove(old);
                                                         try
                                                         {
                                                             old.Dispose();
                                                         }
                                                         catch
                                                         {
                                                         }
                                                         if (++remounts > 3)
                                                         {
                                                             MessageBox.Show("The interface keeps stopping. " +
                                                                                 "Reopen Aster.",
                                                                             "Aster");
                                                             quitting = true;
                                                             ui.Close();
                                                             return;
                                                         }
                                                         crashNote = "interface";
                                                         Mount();
                                                     }));
            };
            web.NavigateToString(Resource("Index.html")
                                     .Replace("/*APP_CSS*/", Resource("Design.css"))
                                     .Replace("/*APP_JS*/", Resource("Client.js")));
        }
        catch (Exception e)
        {
            Diag.Error("WebView", e);
            MessageBox.Show(e.GetBaseException().Message + "\n\nInstall or repair the Microsoft Edge WebView2 Runtime.",
                            "Aster · Interface startup");
            quitting = true;
            ui.Close();
        }
    }
    string hotkeyError;
    void Init(bool background, string crash)
    {
        crashNote = crash;
        Launcher.Warm();
        if (crash != null)
            Diag.Write("Start", "Previous run ended unexpectedly");
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml")) ui =
            (Window)System.Windows.Markup.XamlReader.Load(stream);
        var area = SystemParameters.WorkArea;
        ui.Height = Math.Min(ui.Height, area.Height - 20);
        ui.Width = Math.Min(ui.Width, area.Width - 20);
        ui.MaxHeight = area.Height;
        ui.MaxWidth = area.Width;
        last = Desktop.GetForegroundWindow();
        voices = speech.Voices();
        try
        {
            if (File.Exists(bookmarksFile))
                saved = json.Deserialize<string[]>(File.ReadAllText(bookmarksFile)).ToList();
        }
        catch
        {
        }
        try
        {
            if (File.Exists(settingsFile))
                prefs = json.Deserialize<Preferences>(File.ReadAllText(settingsFile));
        }
        catch (Exception e)
        {
            Diag.Error("Settings", e);
        }
        // Earlier versions kept these choices in small text files. They are read once and kept as they are.
        if (prefs == null)
            prefs = new Preferences { wake = !File.Exists(mutePath) || File.ReadAllText(mutePath).Trim() != "off",
                                      strict = File.Exists(Path.Combine(Local.Root, "control.txt")) &&
                                               File.ReadAllText(Path.Combine(Local.Root, "control.txt")).Trim() ==
                                                   "review",
                                      vision = Local.Installed, mic = Microphone.Selected };
        if (string.IsNullOrEmpty(prefs.sensitivity))
            prefs.sensitivity = "normal";
        if (prefs.idle <= 0)
            prefs.idle = 5;
        Local.IdleMinutes = prefs.idle;
        if (!voices.Contains(prefs.voice))
            prefs.voice = voices.FirstOrDefault();
        Microphone.Selected = prefs.mic ?? Microphone.Default;
        ui.Topmost = prefs.pin;
        bar = new Bar();
        bar.Pressed += Pressed;
        bar.Settle(prefs.barX, prefs.barY);
        PhraseBar();
        var external = Environment.GetEnvironmentVariable("ASTER_URL");
        endpoint = external ?? Local.Url;
        model = Environment.GetEnvironmentVariable("ASTER_MODEL") ?? Local.Model;
        secret = external == null ? "" : Environment.GetEnvironmentVariable("ASTER_KEY") ?? "";
        Environment.SetEnvironmentVariable("ASTER_KEY", null);
        if (external != null || !Local.Installed)
            prefs.vision = false;
        if (prefs.vision)
            planner = new Planner(endpoint, model, secret);
        Diag.Write("Start", "Vision " + (planner == null ? "off" : planner.Managed ? "local" : "external") +
                                " · voice " + Ear.Status + " · mic " + Microphone.Selected + " · wake " + prefs.wake);
        tray = new Tray(() => Reveal(), () =>
                                        {
                                            if (!config)
                                                Start(null);
                                        },
                        () => Stop(), () => Receive(new Command { action = "wake" }),
                        () => Receive(new Command { action = "jarvis" }),
                        () =>
                        {
                            try
                            {
                                Startup.Set(!Startup.Enabled);
                                SendPreferences();
                                TrayUpdate();
                            }
                            catch (Exception e)
                            {
                                Diag.Error("Startup", e);
                            }
                        },
                        () =>
                        {
                            quitting = true;
                            ui.Close();
                        });
        ui.SourceInitialized += (o, e) =>
        {
            self = new WindowInteropHelper(ui).Handle;
            int dark = 1;
            DwmSetWindowAttribute(self, 20, ref dark, 4);
            int round = 2;
            DwmSetWindowAttribute(self, 33, ref round, 4);
            HwndSource.FromHwnd(self).AddHook(Hot);
            if (!RegisterHotKey(self, 8, 0x4000, 0x77))
                hotkeyError = "F8 is in use by another app. Use the Stop button.";
            if (!RegisterHotKey(self, 9, 0x4000, 0x78))
                hotkeyError = "F9 is in use by another app. Use the microphone button.";
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            timer.Tick += (sender, ev) =>
            {
                if (closing)
                    return;
                UpdateEar();
                var h = Desktop.GetForegroundWindow();
                if (!Own(h) && h != IntPtr.Zero && (job == null || paused))
                    last = h;
            };
            timer.Start();
            // Idle housekeeping: release voice engines that have not been used for a few minutes.
            var idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            idle.Tick += (sender, ev) =>
            {
                if (!capturing && job == null)
                    Whisper.Release(TimeSpan.FromMinutes(Math.Max(3, prefs.idle)));
                if (!inSpeech)
                    British.Release(TimeSpan.FromMinutes(3));
            };
            idle.Start();
            UpdateEar();
            TrayUpdate();
        };
        ui.IsVisibleChanged += (o, e) =>
        {
            if (ui.IsVisible && browser == null)
                Mount();
        };
        ui.Closing += (o, e) =>
        {
            // The setup screen promises that closing the window does not stop the download.
            if (!quitting && (prefs.tray || setupStop != null) && !closing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            closing = true;
            Diag.Write("Exit", "Closing");
            StopMeter();
            StopSetup();
            if (listener != null)
                listener.Dispose();
            Stop();
            Local.Close();
            Whisper.Close();
            halo.Close();
            pointers.Close();
            bar.Close();
            if (card != null)
                card.Close();
            UnregisterHotKey(self, 8);
            UnregisterHotKey(self, 9);
            tray.Dispose();
            if (browser != null)
                browser.Dispose();
        };
        ui.Closed += (o, e) => Application.Current.Shutdown();
        new WindowInteropHelper(ui).EnsureHandle();
        if (!background)
            ui.Show();
        else
        {
            Diag.Write("Start", "Started in the tray");
            Begin();
            if (workflow != null)
                RunWorkflow();
        }
    }
}

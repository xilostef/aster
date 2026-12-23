using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: System.Reflection.AssemblyTitle("Aster")]

partial class Aster
{
    [DllImport("dwmapi")]
    static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
    Window ui;
    Halo halo = new Halo();
    IntPtr self, last;
    Speech speech = new Speech();
    CancellationTokenSource job;
    TaskCompletionSource<bool> approval;
    Planner planner;
    bool closing, quitting, capturing, fromTray;
    IDisposable listener;
    Tray tray;
    int speaking;
    bool inSpeech;
    DateTime resume = DateTime.MinValue, backoff = DateTime.MinValue;
    string mutePath = Path.Combine(Local.Root, "wake-off.txt");
    static readonly int ShowMessage = RegisterWindowMessage("Aster.Show.028e3cb0");
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int RegisterWindowMessage(string name);

    double Threshold
    {
        get {
            return prefs.sensitivity == "high" ? .3 : prefs.sensitivity == "low" ? .7 : .5;
        }
    }
    // The microphone stays open while wake listening is on. It is armed only when Aster is not speaking,
    // so saying the wake phrase during a task interrupts it, and Aster cannot wake itself.
    void UpdateEar()
    {
        if (closing)
            return;
        bool enabled = prefs.wake && workflow == null;
        // "Hey Aster" has no trained wake model, so it needs Whisper. Windows speech is the fallback.
        bool modern = Ear.Available && (Whisper.Available || prefs.jarvis);
        bool armed = !inSpeech && DateTime.Now >= resume && !capturing && approval == null;
        bool keep = enabled && !config && DateTime.Now >= backoff && (modern ? true : job == null && armed);
        if (!keep && listener != null && !capturing)
        {
            var old = listener;
            listener = null;
            old.Dispose();
        }
        if (keep && listener == null)
        {
            try
            {
                listener = modern ? (IDisposable)OpenEar() : OpenLegacy();
            }
            catch (Exception e)
            {
                backoff = DateTime.Now.AddMinutes(1);
                Log("Wake unavailable", e.GetBaseException().Message);
                Diag.Error("Wake", e);
            }
        }
        var ear = listener as Ear;
        if (ear != null)
        {
            ear.Armed = armed;
            ear.Threshold = Threshold;
            ear.Persona = prefs.jarvis;
        }
        string phrase = Phrases.Shown(prefs.jarvis);
        string earText = capturing                                       ? "Listening…"
                         : listener != null && armed                     ? "Say " + phrase + " to begin"
                         : inSpeech                                      ? "Speaking"
                         : enabled && job != null                        ? "Working"
                         : enabled                                       ? "Wake word paused"
                                                                         : "Wake word off   ·   Press F9 to speak";
        if (earText != lastEar)
        {
            lastEar = earText;
            Emit("ear", earText);
            TrayUpdate();
        }
    }
    Ear OpenEar()
    {
        var ear = new Ear();
        ear.Heard += () => ui.Dispatcher.BeginInvoke(new Action(() =>
                                                                {
                                                                    if (listener != ear || closing || capturing)
                                                                        return;
                                                                    Diag.Write("Voice", "Wake word");
                                                                    Woken(ear.Home);
                                                                }));
        ear.Failed += message => ui.Dispatcher.BeginInvoke(new Action(() =>
                                                                      {
                                                                          if (listener != ear || closing)
                                                                              return;
                                                                          Log("Microphone", message);
                                                                          listener = null;
                                                                          ear.Dispose();
                                                                          backoff = DateTime.Now.AddSeconds(20);
                                                                          UpdateEar();
                                                                      }));
        ear.Level += level => Level(level);
        ear.Armed = false;
        Diag.Write("Voice", "Wake engine open on " + Microphone.Selected);
        return ear;
    }
    void Woken(bool home)
    {
        if (home)
            Start("Wake up, daddy's home", true, viewMode);
        else
            Start(null, true, viewMode, true);
    }
    Wake OpenLegacy()
    {
        Wake source = null;
        source = new Wake(null,
                          home => ui.Dispatcher.BeginInvoke(new Action(() =>
                                                                     {
                                                                         if (source != listener || job != null ||
                                                                             closing)
                                                                             return;
                                                                         Woken(home);
                                                                     })),
                          message => ui.Dispatcher.BeginInvoke(new Action(() =>
                                                                          {
                                                                              if (source != listener || closing)
                                                                                  return;
                                                                              Log("Microphone", message);
                                                                              backoff = DateTime.Now.AddSeconds(20);
                                                                              UpdateEar();
                                                                          })), prefs.jarvis);
        return source;
    }
    int levelTick;
    void Level(double rms)
    {
        if (!capturing && !metering)
            return;
        if (++levelTick % 2 != 0 && !capturing)
            return;
        ui.Dispatcher.BeginInvoke(new Action(() => Emit("level", Math.Round(Math.Min(1, Math.Sqrt(rms) * 3.2), 3))));
    }
    [DllImport("user32")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key);
    [DllImport("user32")]
    static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")]
    static extern bool SetProcessDPIAware();
    [DllImport("user32")]
    static extern bool ShowWindow(IntPtr w, int mode);
    static Mutex instance;
    static Aster current;
    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        if (args.Length == 1 && args[0] == "--pages")
            return Checks.Exercise();
        if (args.Length == 2 && args[0] == "--test-voice")
            return Checks.Voice(args[1]);
        if (args.Length == 3 && args[0] == "--test")
            return Checks.Run(args[1], args[2]);
        if (args.Length == 2 && args[0] == "--test")
            return Checks.Run(args[1]);
        if (args.Length == 3 && args[0] == "--look")
            return Practice.Look(args[1], args[2]);
        if (args.Length == 3 && args[0] == "--decide")
            return Practice.Decide(args[1], int.Parse(args[2]));
        if (args.Length == 3 && args[0] == "--ask")
            return Practice.Ask(args[1], int.Parse(args[2]));
        if (args.Length == 3 && args[0] == "--fetch")
            return Fetch.Run(args[1], args[2]);
        bool background = args.Contains("--background"), recovered = args.Contains("--recovered");
        string[] workflow = args.Length == 3 && args[0] == "--workflow" ? new[] { args[1], args[2] } : null;
        try
        {
            bool first;
            // Workflow runs and copies with their own port are for development and may run next to the installed app.
            instance = new Mutex(true, @"Local\Aster.Desktop.028e3cb0-969c-4ecc-b49f-e44fcf57d950" + (workflow != null ? ".workflow" : "") + (Local.Port == 18647 ? "" : "." + Local.Port), out first);
            if (!first && recovered)
                try
                {
                    first = instance.WaitOne(15000);
                }
                catch (AbandonedMutexException)
                {
                    first = true;
                }
            if (!first)
            {
                PostMessage((IntPtr)0xffff, ShowMessage, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }
            Diag.Write("Start", "Aster " + BuildDate() + (background ? " background" : "") +
                                    (recovered ? " recovered" : "") + " · " + Environment.OSVersion.VersionString);
            AppDomain.CurrentDomain.UnhandledException += (o, e) =>
            {
                var ex = e.ExceptionObject as Exception ?? new Exception("Unknown failure");
                Diag.Error("Fatal", ex);
                Diag.MarkCrash(ex);
                Local.Close();
                Whisper.Close();
                if ((DateTime.Now - Diag.Started).TotalSeconds > 60)
                    try
                    {
                        Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location,
                                      "--recovered" + (background ? " --background" : ""));
                    }
                    catch
                    {
                    }
            };
            TaskScheduler.UnobservedTaskException += (o, e) =>
            {
                Diag.Error("Task", e.Exception);
                e.SetObserved();
            };
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var a = current = new Aster();
            app.DispatcherUnhandledException += (o, e) =>
            {
                e.Handled = true;
                a.Recover(e.Exception);
            };
            a.workflow = workflow;
            a.resumeTask = args.Contains("--resume");
            a.updateOutcome = args.FirstOrDefault(x => x == "--updated" || x == "--update-failed");
            a.Init(background, Diag.TakeCrash());
            app.Run();
            GC.KeepAlive(instance);
            Diag.Write("Exit", "Clean shutdown");
            return 0;
        }
        catch (Exception e)
        {
            Diag.Error("Startup", e);
            MessageBox.Show(e.GetBaseException().Message + "\n\nDetails are in " + Diag.Folder, "Aster startup");
            return 1;
        }
    }
    static string BuildDate()
    {
        return Build.Version + " · " + File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location).ToString("yyyy.MM.dd");
    }
    int recoveries;
    DateTime lastRecovery;
    // An error on the interface thread stops the current task but keeps Aster running.
    void Recover(Exception e)
    {
        Diag.Error("UI", e);
        if ((DateTime.Now - lastRecovery).TotalSeconds > 60)
            recoveries = 0;
        lastRecovery = DateTime.Now;
        if (++recoveries > 5)
        {
            Diag.MarkCrash(e);
            quitting = true;
            ui.Close();
            return;
        }
        try
        {
            if (job != null)
                Stop();
            Emit("error", "Something went wrong and the task was stopped. Details are in the log.");
        }
        catch
        {
        }
    }
    IntPtr Hot(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x312)
        {
            handled = true;
            if (w.ToInt32() == 8)
                Stop();
            else if (!config)
                Start(null, false, viewMode);
        }
        else if (msg == ShowMessage && ShowMessage != 0)
        {
            handled = true;
            Reveal();
        }
        return IntPtr.Zero;
    }
    void Show()
    {
        if (closing)
            return;
        if (ui.WindowState == WindowState.Minimized)
            ui.WindowState = WindowState.Normal;
        if (!ui.IsVisible)
            ui.Show();
    }
    void Reveal()
    {
        if (closing)
            return;
        Show();
        ui.Activate();
        Desktop.SetForegroundWindow(self);
    }
    void Stop()
    {
        Desktop.Halt();
        if (!closing)
            halo.Set(false);
        speaking++;
        inSpeech = false;
        resume = DateTime.Now.AddMilliseconds(450);
        speech.Quiet();
        var old = job;
        job = null;
        if (old != null)
        {
            old.Cancel();
            Log("Stopped", "Remaining steps cancelled. Previous input may have taken effect.");
        }
        if (approval != null)
            approval.TrySetCanceled();
        approval = null;
        paused = false;
        Emit("dismiss");
        if (closing)
            return;
        if (old != null)
        {
            Finish("Stopped");
            Show();
        }
        State("Ready");
    }
    // Finished tasks of the last minutes, for follow-ups. Kept in memory only.
    readonly List<string[]> past = new List<string[]>();
    DateTime pastAt;
    string lastGoal, answered;
    // The panel stayed small after a task so that the result remains visible.
    bool kept, acted;
    void Expand()
    {
        bool was = kept;
        kept = restorePanel = false;
        SizeMode(false);
        if (was)
            ui.WindowState = previousWindowState;
    }
    string result;
    bool restorePanel;
    WindowState previousWindowState;
    void Finish(string outcome)
    {
        paused = false;
        if (restorePanel)
        {
            restorePanel = false;
            if (compact && prefs.stay && acted)
                kept = true;
            else if (compact)
            {
                kept = false;
                SizeMode(false);
                ui.WindowState = previousWindowState;
            }
        }
        acted = false;
        if (captureExcluded)
        {
            SetWindowDisplayAffinity(self, 0);
            captureExcluded = false;
        }
        ui.Topmost = prefs.pin || compact;
        Emit("finish", outcome);
        Diag.Write("Task", "Finished: " + outcome);
        if (finished != null)
            finished.TrySetResult(outcome);
        TrayUpdate();
        if (fromTray)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timer.Tick += (o, e) =>
            {
                timer.Stop();
                if (fromTray && job == null && !config && !inSpeech && approval == null)
                {
                    fromTray = false;
                    ui.Hide();
                    if (kept)
                        Expand();
                }
            };
            timer.Start();
        }
    }
    void Answer(string text)
    {
        if (prefs.jarvis)
            text = Butler.Sir(text);
        answered = text;
        Log("Aster", text);
        State("Ready");
        var spoken = Speak(text);
    }
    async Task Speak(string text)
    {
        if (prefs.talk && prefs.voice != null && workflow == null)
        {
            var sequence = ++speaking;
            inSpeech = true;
            UpdateEar();
            try
            {
                await speech.Say(prefs.voice, text);
            }
            catch (Exception e)
            {
                Log("Audio", e.Message);
            }
            finally
            {
                if (speaking == sequence)
                {
                    inSpeech = false;
                    resume = DateTime.Now.AddMilliseconds(600);
                }
            }
        }
    }
    async Task Review(string proposal, string detail, Frame f, Step s, CancellationToken ct, string action = null,
                      string[][] rows = null, string approve = null, string hint = null, string heading = null)
    {
        ct.ThrowIfCancellationRequested();
        State("Review this step");
        if (compact)
            SizeMode(false);
        Show();
        ui.Topmost = true;
        string image = null;
        if (f != null)
        {
            int w = Math.Min(1440, f.image.Width);
            image = Convert.ToBase64String(f.Encode(w, w * f.image.Height / f.image.Width, s));
        }
        if (workflow != null)
        {
            Note("APPROVAL REQUESTED, denied by the test runner: " + (action ?? proposal));
            throw new OperationCanceledException("Approval needed");
        }
        var pending = approval = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Emit("review", new { id = ++approvalId, proposal, detail, image, action, rows, approve, hint, heading });
        if (prefs.jarvis)
        {
            var asked = Speak("I need your approval for this one, sir.");
        }
        tray.Balloon("Aster needs your approval", proposal.Length > 120 ? proposal.Substring(0, 120) : proposal);
        await pending.Task;
        ct.ThrowIfCancellationRequested();
        approval = null;
        Emit("dismiss");
    }
    // Keeps Aster out of the way of the target without hiding it on every step.
    async Task Uncover(IntPtr target, CancellationToken ct, Step step = null)
    {
        ct.ThrowIfCancellationRequested();
        bool changed = false;
        if (Desktop.GetForegroundWindow() == self && target != IntPtr.Zero)
        {
            Desktop.SetForegroundWindow(target);
            changed = true;
        }
        if (step != null && compact && Covers(step))
            Relocate(step);
        if (ui.IsVisible &&
            (!captureExcluded || (step != null && Covers(step)) || Desktop.GetForegroundWindow() == self))
        {
            ui.Hide();
            changed = true;
        }
        if (changed)
            await Task.Delay(120, ct);
    }
    void Relocate(Step step)
    {
        var source = PresentationSource.FromVisual(ui);
        if (source == null)
            return;
        var p = source.CompositionTarget.TransformFromDevice.Transform(new Point(step.x, step.y));
        var area = SystemParameters.WorkArea;
        ui.Left = p.X > area.Left + area.Width / 2 ? area.Left + 20 : area.Right - ui.Width - 20;
        if (p.Y >= ui.Top && p.Y <= ui.Top + ui.Height)
            ui.Top = p.Y > area.Top + area.Height / 2 ? area.Top + 20 : area.Bottom - ui.Height - 20;
    }
    async Task Gate(CancellationToken ct)
    {
        while (paused)
            await Task.Delay(100, ct);
        ct.ThrowIfCancellationRequested();
    }
    internal static void EnforceMode(bool inspect, Step step)
    {
        if (inspect && step.op != "done" && step.op != "ask" && step.op != "wait")
            throw new InvalidOperationException("View only blocked the proposed action. Try rephrasing your question.");
    }
    // Waits until the screen stops changing instead of sleeping a fixed time. Returns whether the settled
    // screen differs from the one before the action. Hover and press animations that fade back do not count.
    static async Task<bool> Settle(byte[] before, int limit, CancellationToken ct, bool[] ignore = null)
    {
        var watch = Stopwatch.StartNew();
        byte[] previous = null;
        bool moving = false;
        int calm = 0;
        await Task.Delay(60, ct);
        while (watch.ElapsedMilliseconds < limit)
        {
            var now = await Task.Run(() => Frame.Quick(), ct);
            if (now == null || before == null)
            {
                await Task.Delay(450, ct);
                return true;
            }
            if (!moving && Frame.Difference(before, now, ignore) > 7)
                moving = true;
            if (previous != null && Frame.Difference(previous, now, ignore) <= 7)
            {
                if (++calm >= 2 && (moving || watch.ElapsedMilliseconds >= 450))
                    break;
            }
            else
                calm = 0;
            previous = now;
            await Task.Delay(75, ct);
        }
        return previous == null || Frame.Difference(before, previous, ignore) > 7 ||
               (calm < 2 && moving && watch.ElapsedMilliseconds >= limit);
    }
    // Runs one PowerShell command for the user, asking first unless it only reads information.
    async Task<Commands.Result> RunCommand(string command, bool typed, CancellationToken ct)
    {
        string why;
        var verdict = Commands.Classify(command, out why);
        if (verdict == Verdict.Refuse)
        {
            Log("Rejected", "Command not run. " + why + "\n" + command);
            return null;
        }
        // A command the user typed is already their decision. One from the model is not.
        if (prefs.strict || (verdict == Verdict.Ask && !typed))
        {
            Log("Needs approval", command);
            Show();
            await Review(command, "", null, null, ct, "Run this PowerShell command?",
                         new[] { new[] { "Command", command },
                                 new[] { "Why ask", why == "" ? "Review every action is on." : why },
                                 new[] { "Runs as", Elevation.Self ? "Administrator" : "You, without administrator rights" } },
                         "Run command", "Read the whole command. It runs once, and Aster cannot undo what it changes.",
                         "Review command");
        }
        State("Running a command", true);
        Log("Ran", command);
        var r = await Commands.Run(command, ct);
        Diag.Write("Command", (verdict == Verdict.Read ? "read-only" : "approved") + " · exit " + r.code + " · " + r.ms +
                                  " ms" + (r.timedOut ? " · timed out" : ""));
        Log("Output", r.output == "" ? (r.timedOut ? "Stopped after 60 seconds." : "Finished without output.")
                                     : Commands.Trim(r.output, 1500));
        return r;
    }
    // "open https://..." with an optional "and ..." part. Null for anything else, including addresses with a login in them.
    internal static Uri Site(string text, out bool more)
    {
        var m = Regex.Match(text ?? "", @"^(?:please\s+)?open\s+(https://[^\s,]+?)[.,]?(?:\s+(?:and|then)\s+(\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        more = m.Groups[2].Success;
        Uri url;
        return m.Success && Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out url) && url.Host != "" && url.UserInfo == "" && !url.IsUnc ? url : null;
    }
    async Task Operate(string goal, Step local, CancellationToken ct, bool inspect = false, string opened = null)
    {
        // "Open X" runs instantly when X is an installed app. Otherwise the model works it out on screen.
        LaunchApp quick = null;
        if (local != null && local.op == "open")
        {
            quick = await Task.Run(() => Launcher.Find(local.arg), ct);
            if (quick == null)
                local = null;
        }
        var remote = local == null;
        var server = planner;
        if (remote)
        {
            bool setting = setupState == "loading" || setupState == "checking";
            if (server == null || (server.Managed && (setting || !Local.Installed)))
            {
                result = "Needs setup";
                if (Local.Installed && !setting)
                    Answer("For that task, turn on screen tasks in Settings. Local commands are listed in the guide.");
                else
                {
                    Answer(setting ? "Aster is still getting its AI model. Try that again when it is ready."
                                   : "Aster needs its AI model for that. Set it up first.");
                    OpenSetup(true);
                }
                return;
            }
            if (!server.Managed || prefs.strict)
                await Review(server.Managed ? "Use local vision for this task?"
                                            : "Share the primary screen for this task?",
                             "Destination\n" + server.url + "\nModel  " + server.model + "\n\n" + goal +
                                 ("\n\nThe latest screen and a rolling history will be shared until the task ends. " +
                                  "Close private " +
                                  "content first."),
                             null, null, ct);
            if (server.Managed)
            {
                var load = Stopwatch.StartNew();
                if (!Local.Running)
                    State("Loading local vision… first start takes a few seconds", true);
                else
                    State("Preparing local vision…", true);
                await Local.Load(ct);
                if (load.ElapsedMilliseconds > 1500)
                    Log("Model ready", "Local vision loaded in " + (load.ElapsedMilliseconds / 100) / 10.0 + " s.");
            }
        }
        if (remote && prefs.jarvis && byVoiceNow)
        {
            var acknowledged = Speak(Butler.Acknowledge());
        }
        if (server != null)
            server.Manner = (prefs.jarvis ? Butler.Manner : "") +
                            Butler.Facts(goal, pastAt > DateTime.Now.AddMinutes(-20) && past.Count > 0 ? past[past.Count - 1][0] : "", server.Managed);
        // Memories stay on this PC, so another vision server never gets them.
        var known = server != null && server.Managed && prefs.memory ? recall.Match(goal) : new string[0];
        if (known.Length > 0)
        {
            server.Manner += Recall.Note(known);
            Log("Memory", string.Join("\n", known));
        }
        var memory = new TaskMemory();
        if (pastAt > DateTime.Now.AddMinutes(-20))
            memory.Before = TaskMemory.Earlier(past);
        if (opened != null)
            memory.Record("Opened " + opened + " (already done)", opened);
        // Follow-ups the model decided together with its last action, and the window they were meant for.
        var queue = new Queue<Step>();
        var expected = IntPtr.Zero;
        // Screenshot width for the next turn. 0 sends none: after a command, its text output is enough.
        int width = 1280;
        if (remote && (!compact || kept) && prefs.dock)
        {
            if (!compact)
            {
                previousWindowState = ui.WindowState;
                SizeMode(true);
            }
            restorePanel = true;
        }
        captureExcluded = SetWindowDisplayAffinity(self, 0x11);
        ui.Topmost = true;
        int blocked = 0;
        bool nudged = false, unsaved = false;
        while (true)
        {
            await Gate(ct);
            var stepWatch = Stopwatch.StartNew();
            if (restorePanel && !compact)
                SizeMode(true);
            bool following = queue.Count > 0;
            if (!following && memory.Observe())
                Log("Compacted", "Older steps summarized by window and outcome. Plan, notes and recent steps kept.");
            Emit("progress", new { observations = memory.Observations, actions = memory.Actions,
                                   compactions = memory.Compactions });
            if (!following)
                State("Observing desktop", true);
            if (!remote && local.op == "open")
            {
                if (prefs.strict || quick.system)
                    await Review("OPEN   " + quick.name,
                                 quick.system ? "This tool can change system settings or run commands."
                                              : "Launch this Windows application?", null, null, ct, "Open " + quick.name,
                                 new[] { new[] { "App", quick.name }, new[] { "Starts", quick.target } });
                State("Opening " + quick.name, true);
                var window = await Launcher.Open(quick, ct);
                Log("Opened", window ?? quick.name);
                Answer(window != null ? "Opened " + quick.name + "."
                                      : "Started " + quick.name + ". Its window has not appeared yet.");
                return;
            }
            await Uncover(last, ct);
            using (var frame = new Frame())
            {
                Show();
                if (frame.window == self || frame.window == IntPtr.Zero)
                    throw new Exception("Focus a target window and try again.");
                if (following && frame.window != expected)
                {
                    // Focus moved, so the follow-ups may no longer fit. Look again instead.
                    queue.Clear();
                    continue;
                }
                var still = Frame.Quick();
                if (!following)
                    State(remote ? (memory.Observations == 1 ? "Planning" : "Thinking") : "Reading the screen", true);
                Step step;
                double thinkMs = 0;
                if (following)
                    step = queue.Dequeue();
                else if (remote)
                {
                    var think = Stopwatch.StartNew();
                    step = await server.Next(frame, goal, memory.Context, ct, memory.NeedsPlan, width);
                    foreach (var later in step.then)
                        queue.Enqueue(later);
                    thinkMs = think.ElapsedMilliseconds;
                    Diag.Write("Step", memory.Observations + " " + step.op + (step.mark > 0 ? " listed" : "") + " · " + server.Listed + " controls · " + server.Timing);
                    bool hadPlan = memory.Plan != null;
                    memory.Update(step);
                    if (memory.Plan != null)
                        Emit("plan", new { steps = memory.Plan, done = memory.Progress });
                    if (!hadPlan && memory.Plan != null && memory.Plan.Length > 1)
                        Log("Plan", string.Join("\n", memory.Plan.Select((p, i) => (i + 1) + ". " + p)));
                    var intent = !string.IsNullOrWhiteSpace(step.reason) ? step.reason
                                 : step.op == "run" ? "Run a command"
                                 : step.op == "done" || step.op == "ask" || step.op == "look" || step.op == "wait"
                                     ? ""
                                     : TaskMemory.Intent(step, step.target);
                    if (intent != "")
                        Emit("thought", intent);
                    if (step.op == "look")
                    {
                        // A first look, or a sharper one when small text was unreadable.
                        if (width >= 1920)
                            memory.NoProgress("Already looked at the sharpest screenshot. Act, scroll or ask.");
                        width = width == 0 ? 1280 : 1920;
                        continue;
                    }
                    width = 1280;
                }
                else
                    step = local;
                ct.ThrowIfCancellationRequested();
                if (paused)
                {
                    await Gate(ct);
                    continue;
                }
                if (step.op == "done" || step.op == "ask")
                {
                    if (step.op == "ask")
                        result = "Needs help";
                    if (memory.Plan != null && step.op == "done")
                        Emit("plan", new { steps = memory.Plan, done = memory.Plan.Length });
                    Answer(step.arg);
                    return;
                }
                if (step.op == "wait")
                {
                    memory.NoProgress("Waited for the screen to change.");
                    State("Waiting for the screen", true);
                    await Settle(Frame.Quick(), 3000, ct);
                    continue;
                }
                EnforceMode(inspect, step);
                if (step.op == "run")
                {
                    if (!prefs.commands)
                    {
                        memory.Failure("Commands are turned off in Settings. Use the screen instead.");
                        continue;
                    }
                    var ran = "Ran " + step.arg;
                    if (memory.Tries(ran) >= 2)
                    {
                        memory.Failure("That exact command already ran twice. Use its output or do something different.");
                        continue;
                    }
                    memory.Tried(ran);
                    var r = await RunCommand(step.arg, false, ct);
                    if (r == null)
                        memory.Failure("Aster refuses that command because it is dangerous. Do not try variations of it.");
                    else
                        memory.Ran(step.arg, r.timedOut ? "stopped after 60 seconds" : r.code == 0 ? "finished" : "exit code " + r.code,
                                   Commands.Trim(r.output, 3000));
                    width = 0;
                    Steps.Add(thinkMs, stepWatch.ElapsedMilliseconds);
                    continue;
                }
                try
                {
                    step.Validate();
                }
                catch (Exception e)
                {
                    if (!remote)
                        throw;
                    queue.Clear();
                    Log("Rejected", e.Message);
                    memory.Failure("Proposed " + step.op + " '" + step.arg + "' is not an allowed action. Choose " +
                                   "a supported op.");
                    continue;
                }
                string desc = step.ToString();
                ct.ThrowIfCancellationRequested();
                if (step.op != "open" && step.op != "move" && Elevation.Blocked(frame.window))
                {
                    await Elevate(goal, frame.title, ct);
                    return;
                }
                LaunchApp app = null;
                if (step.op == "open" && (app = await Task.Run(() => Launcher.Find(step.arg), ct)) == null)
                {
                    Log("Rejected", "No installed app called “" + step.arg + "”.");
                    memory.Failure("There is no installed app named '" + step.arg + "'. Use the exact app name, or " +
                                   "press win, type the name and press enter.");
                    continue;
                }
                // An action that already did nothing twice is not tried a third time.
                var attempt = TaskMemory.Verb(step, step.target);
                if (remote && memory.Tries(attempt) >= 2)
                {
                    queue.Clear();
                    Log("Skipped", "Already tried twice without effect: " + attempt);
                    memory.Failure(attempt + " was blocked: it already had no visible effect twice. Choose a " +
                                   "different action or ask for help.");
                    continue;
                }
                var probe = new Probe();
                if (step.op != "open" && step.op != "scroll" && step.op != "move")
                {
                    await Uncover(frame.window, ct, step);
                    probe = await Task.Run(() => Guard.Inspect(step), ct);
                    ct.ThrowIfCancellationRequested();
                }
                string target = probe.name;
                var intruded = remote ? Guard.Intrudes(step, frame.title, probe, goal) : null;
                if (intruded != null && !nudged)
                {
                    nudged = true;
                    queue.Clear();
                    Show();
                    Log("Skipped", "“" + intruded + "” is already open here. Starting a new document instead.");
                    memory.Failure("This window shows the existing file " + intruded + ", which the goal does not mention. " +
                                   "Press ctrl+n for a new document, then type.");
                    continue;
                }
                if (step.strokes != null)
                {
                    Bounds edge;
                    string wrong = !GetWindowRect(frame.window, out edge) ||
                                           !System.Drawing.Rectangle.FromLTRB(edge.left, edge.top, edge.right, edge.bottom).Contains(step.Area)
                                       ? "Some points are outside the active window. Keep every point inside its canvas."
                                   : step.op == "draw" && Regex.IsMatch(probe.role, "^(Button|SplitButton|MenuItem|TabItem|ListItem|Hyperlink|Edit|CheckBox|RadioButton|ComboBox|TitleBar|MenuBar|ToolBar)$")
                                       ? "The drawing starts on the control “" + target + "”, not on the canvas. Use points inside the blank canvas."
                                       : null;
                    if (wrong != null)
                    {
                        queue.Clear();
                        Show();
                        Log("Rejected", wrong);
                        memory.Failure(wrong);
                        continue;
                    }
                }
                if (paused)
                {
                    Show();
                    await Gate(ct);
                    continue;
                }

                // The model likes to save its work. Nobody asked for that, so it is skipped instead of asking the user.
                if (remote && !unsaved && Guard.Unasked(step, goal))
                {
                    unsaved = true;
                    queue.Clear();
                    Show();
                    Log("Skipped", "Saving was not part of the task.");
                    memory.NoProgress("Skipped saving: the goal does not ask for it. If the rest is done, answer done.");
                    continue;
                }
                bool review = prefs.strict || intruded != null || Guard.Ask(step, frame.title, probe, remote, true, goal);
                if (review)
                {
                    Diag.Write("Approval", step.op + " · model risk " + step.risk + " · control " +
                                               (probe.role == "" ? "unknown" : probe.role) +
                                               (target == "" ? " without label" : " labelled"));
                    Log("Needs approval", step.target ?? desc);
                    Show();
                    await Review(desc + "  " + step.target,
                                 "Foreground  ·  " + frame.title + "\nControl  ·  " + (target == "" ? "unlabelled" : target) +
                                     (probe.role != "" ? "  (" + probe.role + ")" : "") +
                                     (probe.context != "" ? "\nDialog  ·  " + probe.context : "") + "\n" +
                                     (step.reason ?? "") +
                                     "\nCheck the target and any consequences before allowing this input.",
                                 frame, step, ct,
                                 TaskMemory.Intent(step, target != "" ? target : step.target),
                                 new[] { new[] { "Window", frame.title },
                                         new[] { "Control", (target == "" ? "No accessible label" : target) +
                                                                (probe.role != "" ? " · " + probe.role : "") },
                                         new[] { "Dialog", probe.context },
                                         new[] { "Model's reason", step.reason },
                                         new[] { "Model's risk", step.risk },
                                         new[] { "Input", step.ToString() } });
                }
                if (ui.IsVisible)
                    await Uncover(frame.window, ct, step);
                using (var now = new Frame())
                {
                    // A keyboard follow-up goes to the focused control, so only the window and control must match.
                    // Starting an app does not depend on what is on the screen.
                    if ((app != null ? false : following ? now.window != frame.window : !frame.Matches(now, step)) ||
                        (target != "" && await Task.Run(() => Guard.Target(step), ct) != target))
                    {
                        queue.Clear();
                        Show();
                        Log("Skipped", now.window != frame.window ? "Focus changed. No input sent."
                                                                  : "The screen or target changed. No input sent.");
                        if (!remote)
                            throw new Exception("Check the desktop and try again.");
                        memory.NoProgress("Screen changed before execution. Reassess.");
                        continue;
                    }
                }
                ct.ThrowIfCancellationRequested();
                if (paused)
                {
                    Show();
                    await Gate(ct);
                    continue;
                }
                memory.Check(step, frame.title, target, frame.Sample());
                State("Acting on the desktop", true);
                var before = Frame.Quick();
                var ignore = Frame.Moving(still, before);
                int ok = app != null ? (await Launcher.Open(app, ct) != null ? 1 : 1)
                                     : await Task.Run(() => Desktop.Do(step, frame.window), ct);
                ct.ThrowIfCancellationRequested();
                if (ok == 0)
                {
                    if (!remote || ++blocked > 2)
                        throw new Exception("Input interrupted or blocked. Check focus, held keys and application " +
                                            "permissions. Some input may have been sent.");
                    queue.Clear();
                    Log("Blocked", "Input did not go through. Checking the screen again.");
                    memory.Failure("Input for " + desc + " was blocked because focus moved or a key was held.");
                    Show();
                    await Task.Delay(500, ct);
                    continue;
                }
                blocked = 0;
                acted = true;
                var executed = string.IsNullOrWhiteSpace(step.target) ? desc : step.target + "   ·   " + desc;
                Log("Executed", executed);
                if (!remote)
                {
                    await Task.Delay(200, ct);
                    Show();
                    Answer("Input sent.");
                    return;
                }
                State("Watching the result", true);
                bool slow = step.op == "open" || (step.op == "key" && step.arg == "enter") || step.op == "double";
                bool changed;
                if (queue.Count > 0 && (step.op == "type" || step.op == "key"))
                {
                    // More keys follow for the same control: give the app a moment, not a full settle.
                    await Task.Delay(step.op == "key" ? 130 : 60, ct);
                    changed = true;
                }
                else
                    changed = await Settle(before, slow ? 3500 : 1800, ct, ignore);
                // Thin lines change few of the sampled cells, so any difference counts for a drawing.
                if (step.op == "draw" && !changed)
                    changed = Frame.Difference(before, Frame.Quick(), ignore) > 0;
                var front = Desktop.GetForegroundWindow();
                // Opening an app is expected to change the window. Anything else that does ends the sequence.
                if (step.op != "open" && front != frame.window)
                    queue.Clear();
                expected = front;
                memory.Record(TaskMemory.Verb(step, string.IsNullOrWhiteSpace(target) || step.op == "draw" ? step.target : target),
                              frame.title, changed);
                if (!changed)
                    memory.Tried(attempt);
                if (!changed)
                    Log("No change", "The screen did not visibly change. Aster will try another way.");
                Steps.Add(thinkMs, stepWatch.ElapsedMilliseconds);
                Show();
            }
        }
    }
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32")]
    static extern bool ShowWindowAsync(IntPtr h, int mode);
    async Task SwitchTo(string query, CancellationToken ct)
    {
        IntPtr target = IntPtr.Zero;
        string title = "";
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                IntPtr h;
                string name;
                try
                {
                    h = process.MainWindowHandle;
                    name = process.MainWindowTitle;
                }
                catch
                {
                    continue;
                }
                if (h == self || h == IntPtr.Zero || name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (target != IntPtr.Zero)
                    throw new Exception("Several windows matched. Use more of the title.");
                target = h;
                title = name;
            }
        if (target == IntPtr.Zero)
            throw new Exception("No matching main window. Try part of its title.");
        if (prefs.strict)
            await Review("Switch window?", title, null, null, ct);
        if (Desktop.Title(target) != title)
            throw new Exception("Target changed. Try again.");
        if (IsIconic(target))
        {
            ShowWindowAsync(target, 9);
            await Task.Delay(200, ct);
        }
        Desktop.SetForegroundWindow(target);
        await Task.Delay(250, ct);
        if (Desktop.GetForegroundWindow() != target)
            throw new Exception("Windows declined the focus change.");
        last = target;
        Answer("Window focused.");
    }
    static string StripWake(string text)
    {
        return Phrases.Strip(text);
    }
    // Whisper when installed. Windows dictation remains as the fallback.
    async Task<string> Hear(CancellationToken ct, bool afterWake)
    {
        if (Ear.Available && Whisper.Available)
        {
            Ear ear = listener as Ear;
            bool own = ear == null;
            try
            {
                var warm = Whisper.Warm();
                if (planner != null && planner.Managed)
                    Local.Preload();
                if (own)
                {
                    ear = await Task.Run(() => new Ear(), ct);
                    ear.Level += level => Level(level);
                }
                // A second round covers a wake phrase followed by a pause, and Jarvis hearing his own "Yes, sir?".
                for (int round = 0; round < 2; round++)
                {
                    capturing = true;
                    UpdateEar();
                    Emit("listening", true);
                    State("Listening…", true);
                    bool carrying = afterWake && ear.Carrying, reply = false;
                    if (!carrying && round == 0)
                    {
                        reply = afterWake && prefs.jarvis && prefs.talk && prefs.voice != null;
                        if (reply)
                        {
                            var yes = speech.Say(prefs.voice, "Yes, sir?").ContinueWith(t => { var ignored = t.Exception; });
                        }
                        else
                            Speech.Cue();
                    }
                    var pcm = await ear.Listen(ct, afterWake ? 5 : 7, afterWake ? 3 : 2);
                    capturing = false;
                    Emit("listening", false);
                    if (pcm == null)
                        break;
                    State("Transcribing…", true);
                    await warm;
                    var raw = await Whisper.Transcribe(pcm, ct);
                    var text = Phrases.Strip(raw, reply);
                    if (text != "")
                        return text;
                    if (raw == "" || !(carrying || reply))
                        throw new Exception("I couldn't make that out. Try again or type your request.");
                }
                throw new Exception("I didn't hear a command. Try again or type it.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (IOException e)
            {
                Diag.Error("Whisper", e);
                Log("Voice", "Whisper is unavailable, using Windows speech for now. " + e.Message);
            }
            finally
            {
                capturing = false;
                Emit("listening", false);
                if (own && ear != null)
                    ear.Dispose();
            }
        }
        return await Task.Run(() => Speech.Recognize(null, ct, afterWake), ct);
    }
    // Offers to restart as administrator so Aster can operate an administrator window, then resumes the task.
    public bool resumeTask;
    static string ResumeFile
    {
        get
        {
            return Path.Combine(Diag.Folder, "resume.txt");
        }
    }
    async Task Elevate(string goal, string window, CancellationToken ct)
    {
        Log("Administrator window", "“" + window + "” runs as administrator. Windows blocks input from Aster into it.");
        await Review("Restart Aster as administrator", "", null, null, ct, "Restart as administrator to control “" +
                     window + "”",
                     new[] { new[] { "Window", window },
                             new[] { "Why", "This window runs as administrator. Windows only accepts clicks and keys " +
                                            "from apps that also run as administrator." },
                             new[] { "Then", "Aster restarts, Windows asks for permission, and this task continues " +
                                             "where it left off." } },
                     "Restart as administrator",
                     "Aster stays elevated until you quit it. Approval checks still apply to every action.",
                     "Administrator window");
        Directory.CreateDirectory(Diag.Folder);
        File.WriteAllText(ResumeFile, goal);
        try
        {
            Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--recovered --resume") {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Local.Root
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            File.Delete(ResumeFile);
            throw new Exception("Windows did not allow Aster to run as administrator, so it cannot control “" +
                                window + "”.");
        }
        Diag.Write("Start", "Restarting as administrator");
        quitting = true;
        ui.Close();
    }
    async void Resume()
    {
        try
        {
            if (!File.Exists(ResumeFile))
                return;
            var goal = File.ReadAllText(ResumeFile);
            File.Delete(ResumeFile);
            await Task.Delay(600);
            Emit("toast", new { text = "Running as administrator. Continuing your task.", kind = "ok" });
            Start(goal);
        }
        catch (Exception e)
        {
            Diag.Error("Resume", e);
        }
    }
    bool byVoiceNow;
    public class Reminder
    {
        public string note { get; set; }
        public string length { get; set; }
        // Universal time, so a time zone change does not move it.
        public DateTime due { get; set; }
        public bool clock { get; set; }
    }
    List<Reminder> reminders = new List<Reminder>();
    DispatcherTimer ticking;
    static readonly string remindersFile = Path.Combine(Local.Root, "reminders.json");
    void SaveReminders()
    {
        if (workflow != null)
            return;
        try
        {
            if (reminders.Count == 0)
                File.Delete(remindersFile);
            else
                File.WriteAllText(remindersFile, json.Serialize(reminders));
        }
        catch (Exception e)
        {
            Diag.Error("Reminders", e);
        }
    }
    void LoadReminders()
    {
        if (ticking != null || workflow != null)
            return;
        try
        {
            if (File.Exists(remindersFile))
                reminders = json.Deserialize<List<Reminder>>(File.ReadAllText(remindersFile)) ?? reminders;
        }
        catch (Exception e)
        {
            Diag.Error("Reminders", e);
        }
        ticking = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        ticking.Tick += (o, e) =>
        {
            var now = DateTime.UtcNow;
            var ready = reminders.Where(r => r.due <= now).OrderBy(r => r.due).ToArray();
            if (ready.Length == 0 || closing || capturing)
                return;
            foreach (var r in ready)
                reminders.Remove(r);
            SaveReminders();
            var text = string.Join(" ", ready.Select(r => Due(r, now)).ToArray());
            if (prefs.jarvis)
                text = Butler.Sir(text);
            Emit("toast", new { text, kind = "ok", stay = true });
            tray.Balloon("Aster", text);
            Speech.Cue();
            var spoken = Speak(text);
        };
        ticking.Start();
    }
    // A reminder that came due while Aster was closed or the PC slept says when it was meant for.
    internal static string Due(Reminder r, DateTime now)
    {
        bool late = now - r.due > TimeSpan.FromMinutes(2);
        var was = late ? " It was due at " + Butler.Moment(r.due.ToLocalTime(), now.ToLocalTime()) + "." : "";
        return (!string.IsNullOrEmpty(r.note) ? "A reminder: " + r.note + "." : r.clock ? "Your alarm for " + r.due.ToLocalTime().ToString("h:mm tt") + "."
                                                                                       : "Your " + r.length + " timer is done.") + was;
    }
    void SetJarvis(bool on)
    {
        prefs.jarvis = on;
        Save(prefs);
        ResetEar();
        SendPreferences();
        TrayUpdate();
        Diag.Write("Settings", "Jarvis mode " + on);
    }
    // The Windows speech fallback has its phrases built in, so a changed phrase needs a new listener.
    void ResetEar()
    {
        if (listener != null && !capturing)
        {
            listener.Dispose();
            listener = null;
        }
        resume = backoff = DateTime.MinValue;
        UpdateEar();
    }
    async Task Perform(Butler.Skill s, CancellationToken ct)
    {
        if (s.Acts && prefs.strict)
            await Review(s.kind == "window" || s.kind == "desktop" ? "Change this window?" : s.kind == "lock" ? "Lock this PC?" : s.kind == "shot" ? "Save a screenshot?"
                         : s.kind == "upgrade" ? "Update Aster?" : "Change sound or playback?", "", null, null, ct);
        switch (s.kind)
        {
        case "home":
        case "greet":
        {
            var status = await Task.Run(() => Butler.Status(false), ct);
            ct.ThrowIfCancellationRequested();
            Answer(Butler.Greeting(DateTime.Now, s.kind == "home") + " " + status);
            break;
        }
        case "night":
            Answer("Good night.");
            break;
        case "status":
        {
            var status = await Task.Run(() => Butler.Status(true), ct);
            ct.ThrowIfCancellationRequested();
            Answer(status);
            break;
        }
        case "thanks":
            Answer(Butler.Thanks(prefs.jarvis));
            break;
        case "remember":
            Answer(prefs.memory ? recall.Add(s.note) : "Memory is off. You can turn it on in Settings, under Memory.");
            Emit("memories", recall.Items);
            break;
        case "recall":
        {
            var known = s.note == "" ? null : recall.Match(s.note);
            Answer(known == null ? recall.Tell() : known.Length == 0 ? "I do not remember anything about that." : "I remember that " + string.Join("; ", known.Select(Recall.You)) + ".");
            break;
        }
        case "forget":
        {
            var exact = recall.Items.Where(x => x.Equals(s.note, StringComparison.OrdinalIgnoreCase)).ToArray();
            var known = exact.Length > 0 ? exact : recall.Match(s.note, Recall.Most);
            if (known.Length == 1)
            {
                recall.Remove(known[0]);
                Emit("memories", recall.Items);
                Answer("Forgotten: " + Recall.You(known[0]) + ".");
            }
            else
                Answer(known.Length == 0 ? "I do not remember anything about that."
                                         : "That fits " + known.Length + " memories: " + string.Join("; ", known.Take(3).Select(Recall.You)) + ". Say which one, or delete it in Settings, under Memory.");
            break;
        }
        case "forgetall":
        {
            int n = recall.Items.Length;
            if (n == 0)
            {
                Answer("I do not remember anything yet.");
                break;
            }
            await Review("Forget everything?", (n == 1 ? "1 memory" : n + " memories") + " will be deleted. This cannot be undone.", null, null, ct, null, null, "Forget everything");
            recall.Clear();
            Emit("memories", recall.Items);
            Answer("I have forgotten everything you asked me to remember.");
            break;
        }
        case "date":
            Answer("It is " + DateTime.Now.ToString("dddd, MMMM d") + ".");
            break;
        case "persona":
            SetJarvis(s.number == 1);
            Answer(prefs.jarvis ? "Jarvis, at your service. Say Jarvis whenever you need me."
                                : "Jarvis mode is off. Say Hey Aster when you need me.");
            break;
        case "timer":
            Remind(s);
            Answer(s.at != null ? (s.note == "" ? "Alarm set for " : "I will remind you at ") + Butler.Moment(s.at.Value, DateTime.Now) + "."
                   : s.note == "" ? "Timer set for " + Butler.Span(s.span) + "."
                                  : "I will remind you in " + Butler.Span(s.span) + ".");
            break;
        case "untimer":
        {
            int n = reminders.Count;
            reminders.Clear();
            SaveReminders();
            Answer(n == 0 ? "No timers or reminders are set." : n == 1 ? "Cancelled." : "All " + n + " are cancelled.");
            break;
        }
        case "timers":
            Answer(reminders.Count == 0
                       ? "No timers or reminders are set."
                       : string.Join(" ", reminders.OrderBy(r => r.due).Select(
                             r => (r.note == "" ? "" : r.note + ": ") +
                                  (r.clock ? Butler.Moment(r.due.ToLocalTime(), DateTime.Now) + "."
                                           : Butler.Span(TimeSpan.FromSeconds(Math.Max(1, Math.Round((r.due - DateTime.UtcNow).TotalSeconds)))) + " left.")).ToArray()));
            break;
        case "volume":
            Answer("Volume at " + Butler.SetVolume(s.number) + " percent.");
            break;
        case "louder":
            Answer("Volume at " + Butler.SetVolume(Butler.Volume() + s.number) + " percent.");
            break;
        case "mute":
            Butler.Mute(s.number == 1);
            Answer(s.number == 1 ? "Muted." : "Sound is back on.");
            break;
        case "media":
            Butler.Media(s.number);
            Answer("Done.");
            break;
        case "answer":
            Answer(s.text);
            break;
        case "version":
            Answer("This is Aster version " + Build.Version + ".");
            break;
        case "check":
            State("Checking for updates", true);
            Answer(await CheckUpdate(false));
            break;
        case "upgrade":
            State("Checking for updates", true);
            if (update == null)
            {
                var said = await CheckUpdate(false);
                if (update == null)
                {
                    Answer(said);
                    break;
                }
            }
            State("Downloading Aster " + update.version, true);
            await InstallUpdate(ct, true);
            break;
        case "window":
        {
            var target = last;
            if (!Handy.Usable(target) || target == self)
                throw new Exception("There is no window to change. Click the window first.");
            if (Elevation.Blocked(target))
                throw new Exception("That window runs as administrator, so Windows does not let Aster change it.");
            var name = Desktop.Title(target);
            await Task.Run(() => Handy.Window(s.text, target), ct);
            if (s.text == "close")
            {
                for (int i = 0; i < 12 && Handy.Exists(target); i++)
                    await Task.Delay(100, ct);
                Answer(Handy.Exists(target) ? "It is still open. It may be asking about unsaved work." : "Closed.");
            }
            else
                Answer("Done.");
            Log("Executed", s.text + " · " + name);
            break;
        }
        case "desktop":
            Handy.Desktop();
            Answer("Here is your desktop.");
            break;
        case "lock":
            Answer("Locking the computer.");
            if (!Handy.LockWorkStation())
                throw new Exception("Windows did not lock the computer.");
            break;
        case "shot":
        {
            ui.Hide();
            halo.Set(false);
            await Task.Delay(220, ct);
            string file;
            try
            {
                file = await Task.Run(() => Handy.Screenshot(), ct);
            }
            finally
            {
                Show();
            }
            Log("Executed", "Saved " + file);
            Answer("Screenshot saved in your Pictures folder, under Screenshots.");
            break;
        }
        }
    }
    void Remind(Butler.Skill s)
    {
        reminders.Add(new Reminder { note = s.note, length = Butler.Span(s.span), clock = s.at != null,
                                     due = s.at != null ? s.at.Value.ToUniversalTime() : DateTime.UtcNow + s.span });
        SaveReminders();
    }
    async void Start(string text, bool byVoice = false, bool inspect = false, bool afterWake = false)
    {
        bool hidden = !ui.IsVisible;
        Stop();
        result = "Completed";
        if (hidden)
        {
            fromTray = true;
            if (!compact)
            {
                previousWindowState = WindowState.Normal;
                restorePanel = true;
                SizeMode(true);
            }
        }
        byVoiceNow = byVoice || text == null;
        Emit("begin", text);
        var current = job = new CancellationTokenSource();
        var ct = current.Token;
        UpdateEar();
        Desktop.Arm();
        halo.Set(true);
        Show();
        try
        {
            if (text == null)
            {
                State("Listening…", true);
                text = await Hear(ct, afterWake);
                ct.ThrowIfCancellationRequested();
                Emit("transcript", text);
            }
            text = text.Trim();
            if (text == "")
            {
                State("Enter an instruction");
                return;
            }
            Log("You", text);
            Diag.Write("Task", (byVoice ? "Voice" : "Typed") + (inspect ? " view-only" : "") + " task, " +
                                   text.Length + " chars");

            var skill = Butler.Find(text);
            if (skill != null && skill.kind == "again")
            {
                if (lastGoal == null)
                {
                    Answer("There is nothing to repeat yet.");
                    return;
                }
                text = lastGoal;
                Log("You", text);
                skill = Butler.Find(text);
            }
            lastGoal = text;
            answered = null;
            if (skill != null && !(inspect && skill.Acts))
            {
                await Perform(skill, ct);
                return;
            }
            if (inspect)
            {
                await Operate("Only answer from the visible screen. Return done or ask, never take actions. Request: " +
                                  text,
                              null, ct, true);
                return;
            }
            if (text.StartsWith("switch to ", StringComparison.OrdinalIgnoreCase))
            {
                await SwitchTo(text.Substring(10).Trim(), ct);
                return;
            }
            // The user named the address, so it opens without another question unless every action is reviewed.
            string opened = null;
            bool more;
            var place = prefs.memory && !text.StartsWith(">") ? recall.Place(text) : null;
            if (place != null && !place.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
            {
                if (prefs.strict)
                    await Review("Open this folder?", place, null, null, ct);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + place + "\"") { UseShellExecute = true });
                Log("Opened", place);
                Answer("Opened " + Recall.You(text.Substring(text.IndexOf("my ", StringComparison.OrdinalIgnoreCase)).TrimEnd('.', '!', '?', ' ')) + ".");
                return;
            }
            var url = Site(place != null ? "open " + place : text, out more);
            if (url != null)
            {
                if (prefs.strict)
                    await Review("Open in your default browser?", url.AbsoluteUri, null, null, ct);
                var before = Desktop.GetForegroundWindow();
                Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                Log("Opened", url.Host);
                if (!more || planner == null)
                {
                    Answer("Opened " + url.Host + ".");
                    return;
                }
                if (planner.Managed)
                    Local.Preload();
                State("Opening " + url.Host, true);
                for (int i = 0; i < 20 && (Desktop.GetForegroundWindow() == before || Desktop.GetForegroundWindow() == self); i++)
                    await Task.Delay(100, ct);
                await Settle(Frame.Quick(), 2500, ct);
                opened = url.Host;
            }
            // "> command" runs exactly what was typed.
            if (text.StartsWith(">") && !byVoice)
            {
                var r = await RunCommand(text.Substring(1).Trim(), true, ct);
                if (r == null)
                    throw new Exception("Aster does not run that command. If you are sure, use a terminal window.");
                State("Ready");
                return;
            }
            var step = Desktop.Parse(text);
            // "Open X and ..." opens X right away, so the model starts with the app already on screen.
            var lead = Regex.Match(text, @"^(?:please\s+)?(?:open|launch|start)\s+(.{2,40}?)\s*(?:,\s*(?:and\s+)?(?:then\s+)?|\s+and\s+(?:then\s+)?|\s+then\s+|\s+to\s+(?=(?:write|type|draw|make|create|calculate|work|search|play|find|check)\b))\S",
                                   RegexOptions.IgnoreCase);
            if (opened == null && lead.Success && !prefs.strict && planner != null)
            {
                var app = await Task.Run(() => Launcher.Find(lead.Groups[1].Value, true), ct);
                if (app != null && !app.system)
                {
                    if (planner.Managed)
                        Local.Preload();
                    State("Opening " + app.name, true);
                    if (await Launcher.Open(app, ct) != null)
                    {
                        opened = app.name;
                        Log("Opened", app.name);
                        await Settle(Frame.Quick(), 1200, ct);
                    }
                }
            }
            if (step != null && step.op == "stop")
            {
                Stop();
                return;
            }
            if (step != null && step.op == "time")
            {
                Answer("It's " + DateTime.Now.ToString("h:mm tt") + ".");
                return;
            }
            await Operate(text, opened != null ? null : step, ct, false, opened);
            if (answered != null)
            {
                past.Add(new[] { text, answered });
                if (past.Count > 3)
                    past.RemoveAt(0);
                pastAt = DateTime.Now;
            }
        }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested)
            {
                result = "Stopped";
                State("Task stopped");
                var message = e is OperationCanceledException ? "Request timed out." : e.GetBaseException().Message;
                Log("Stopped", message);
                Diag.Write("Task", "Stopped: " + e.GetType().Name + ": " + message);
                if (prefs.jarvis && text != null)
                {
                    var sorry = Speak("I'm afraid I could not finish that, sir.");
                }
            }
        }
        finally
        {
            if (job == current)
            {
                job = null;
                Desktop.Halt();
                if (!closing)
                    halo.Set(false);
                Show();
                Finish(result);
            }
            current.Dispose();
        }
    }
    // Developer workflow runner: each line of the task file runs as a normal task. Lines starting with
    // @launch start a program or URL first, @wait N pauses. Approval requests are denied and recorded.
    string[] workflow;
    StreamWriter transcript;
    TaskCompletionSource<string> finished;
    void Note(string line)
    {
        if (transcript != null)
            transcript.WriteLine(DateTime.Now.ToString("HH:mm:ss.f") + "  " + line);
    }
    async void RunWorkflow()
    {
        transcript = new StreamWriter(workflow[1], false, System.Text.Encoding.UTF8) { AutoFlush = true };
        int n = 0, done = 0;
        var total = Stopwatch.StartNew();
        foreach (var raw in File.ReadAllLines(workflow[0]))
        {
            var line = raw.Trim();
            if (line == "" || line.StartsWith("#"))
                continue;
            if (line.StartsWith("@launch "))
            {
                Process.Start(new ProcessStartInfo(line.Substring(8).Trim()) { UseShellExecute = true });
                Note("launched " + line.Substring(8).Trim());
                await Task.Delay(2500);
                continue;
            }
            if (line.StartsWith("@wait "))
            {
                await Task.Delay((int)(double.Parse(line.Substring(6)) * 1000));
                continue;
            }
            n++;
            Note("== Task " + n + ": " + line);
            finished = new TaskCompletionSource<string>();
            var watch = Stopwatch.StartNew();
            Start(line);
            var winner = await Task.WhenAny(finished.Task, Task.Delay(TimeSpan.FromMinutes(5)));
            if (winner != finished.Task)
            {
                Note("TIMEOUT after 5 minutes");
                Stop();
            }
            var outcome = finished.Task.IsCompleted ? finished.Task.Result : "Timed out";
            if (outcome == "Completed")
                done++;
            Note("== Outcome " + outcome + " in " + Math.Round(watch.Elapsed.TotalSeconds, 1) + " s · " + Steps.Summary());
            await Task.Delay(2000);
        }
        Note("== " + done + " of " + n + " completed in " + Math.Round(total.Elapsed.TotalSeconds) + " s");
        transcript.Dispose();
        transcript = null;
        quitting = true;
        ui.Close();
    }
    void TrayUpdate()
    {
        if (tray == null)
            return;
        tray.Update(prefs.wake, prefs.jarvis, job != null ? (status == "" ? "Working" : status) : lastEar.StartsWith("Say") ? "Listening for " + Phrases.Shown(prefs.jarvis) : "Ready");
    }
    void HideToTray()
    {
        if (job != null)
            Stop();
        ui.Hide();
        if (!prefs.trayHint)
        {
            prefs.trayHint = true;
            Save(prefs);
            tray.Balloon("Aster is still running",
                         prefs.wake ? "Say " + Phrases.Shown(prefs.jarvis) + " or press F9. Right-click the tray icon to quit."
                                    : "Press F9 to speak. Right-click the tray icon to quit.");
        }
        Diag.Write("Window", "Hidden to tray");
    }
}

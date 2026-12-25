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
        bool enabled = workflow == null ? prefs.wake : stage != null || live;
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
                         : inSpeech                                      ? "Speaking"
                         : Talking                                       ? "Still listening · “that's all” ends it"
                         : listener != null && armed                     ? "Say " + phrase + " to begin"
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
        var ear = stage == null ? new Ear() : new Ear(stage) { Pace = 80 };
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
        else if (job != null && !capturing)
            Interject(true);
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
        if (!capturing && !metering && !Talking)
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
        if (args.Length == 3 && args[0] == "--answers")
            return Practice.Answers(args[1], args[2]);
        if (args.Length == 3 && args[0] == "--hear")
            return Practice.Hear(args[1], args[2]);
        if (args.Length == 3 && args[0] == "--ask")
            return Practice.Ask(args[1], int.Parse(args[2]));
        if (args.Length == 3 && args[0] == "--fetch")
            return Fetch.Run(args[1], args[2]);
        bool background = args.Contains("--background") || Environment.GetEnvironmentVariable("ASTER_HIDDEN") == "1", recovered = args.Contains("--recovered");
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
            {
                ended = true;
                Stop();
            }
            else if (!config && job != null && !capturing && approval == null)
                Interject(false);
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
        if (small)
        {
            bar.Show();
            return;
        }
        if (ui.WindowState == WindowState.Minimized)
            ui.WindowState = WindowState.Normal;
        Unhide();
    }
    void Reveal()
    {
        if (closing)
            return;
        Small(false);
        Show();
        ui.Activate();
        Desktop.SetForegroundWindow(self);
    }
    // Stops everything, the open conversation too.
    void Stop()
    {
        EndTalk();
        Cancel();
    }
    void Cancel()
    {
        pointers.Clear();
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
            Log("Stopped", BarState.Halted);
        }
        if (approval != null)
            approval.TrySetCanceled();
        approval = null;
        paused = handed = voicePause = false;
        EndWatch();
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
    string result;
    void Finish(string outcome)
    {
        paused = handed = false;
        EndWatch();
        // The bar stays with the answer. The window would cover the result or what Aster points at.
        if (docked && !prefs.stay)
            Small(false);
        docked = switched = false;
        bar.Return();
        Exclude(false);
        Forgo();
        ui.Topmost = prefs.pin;
        Emit("finish", outcome);
        Diag.Write("Task", "Finished: " + outcome);
        if (finished != null)
            finished.TrySetResult(outcome);
        TrayUpdate();
        if (fromTray)
            LeaveLater();
    }
    void Answer(string text)
    {
        if (overheard && Regex.IsMatch(text, @"^\W*$"))
        {
            answered = null;
            Log("Ignored", "That did not sound like something for me.");
            State("Ready");
            return;
        }
        if (prefs.jarvis)
            text = Butler.Sir(text);
        answered = text;
        Log("Aster", text);
        State("Ready");
        var spoken = Speak(text);
    }
    async Task Speak(string text)
    {
        if (prefs.talk && prefs.voice != null && (workflow == null || live && stage == null))
        {
            var sequence = ++speaking;
            inSpeech = true;
            saying = text;
            UpdateEar();
            Unhear();
            if (listener is Ear)
                Chat(true);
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
                    Unhear();
                }
            }
        }
    }
    async Task Review(string proposal, string detail, Frame f, Step s, CancellationToken ct, string action = null,
                      string[][] rows = null, string approve = null, string hint = null, string heading = null)
    {
        ct.ThrowIfCancellationRequested();
        State("Review this step");
        Show();
        ui.Topmost = true;
        string image = null;
        if (f != null)
        {
            int w = Math.Min(1440, f.image.Width);
            image = Convert.ToBase64String(f.Encode(w, w * f.image.Height / f.image.Width, s));
        }
        if (workflow != null && !(asks && stage != null && !hands))
        {
            Note("APPROVAL REQUESTED, denied by the test runner: " + (action ?? proposal));
            throw new OperationCanceledException("Approval needed");
        }
        var pending = approval = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Emit("review", reviewing = new { id = ++approvalId, proposal, detail, image, action, rows, approve, hint, heading });
        if (prefs.jarvis)
        {
            var asked = Speak("I need your approval for this one, sir.");
        }
        tray.Balloon("Aster needs your approval", proposal.Length > 120 ? proposal.Substring(0, 120) : proposal);
        Hands.Rest();
        await pending.Task;
        ct.ThrowIfCancellationRequested();
        approval = null;
        Hands.Watch();
        Emit("dismiss");
    }
    // Keeps Aster out of the way of the target without hiding it on every step.
    // Another program came to the front. Aster itself does not count: the user may be typing into the bar.
    bool Elsewhere(IntPtr window)
    {
        var front = Desktop.GetForegroundWindow();
        return front != window && front != IntPtr.Zero && !Own(front);
    }
    async Task Uncover(IntPtr target, CancellationToken ct, Step step = null)
    {
        ct.ThrowIfCancellationRequested();
        bool changed = false;
        if (Own(Desktop.GetForegroundWindow()) && target != IntPtr.Zero)
        {
            Desktop.SetForegroundWindow(target);
            changed = true;
        }
        if (small && bar.Visible)
        {
            if (!captureExcluded)
                bar.Hide();
            else if (step != null && step.Pointer)
                bar.Avoid(step.Area);
            changed |= !bar.Visible;
        }
        if (ui.IsVisible &&
            (!captureExcluded || (step != null && Covers(step)) || Desktop.GetForegroundWindow() == self))
        {
            Conceal();
            changed = true;
        }
        if (changed)
            left = DateTime.Now;
        await Vanish(ct);
    }
    // The user took the mouse or keyboard, or pressed Pause. "handed" tells the task loop afterwards that the screen and
    // everything planned before may be out of date.
    bool handed;
    DateTime takenAt;
    DispatcherTimer handover;
    bool Holding
    {
        get {
            return paused && job != null && approval == null;
        }
    }
    void Hold(string why)
    {
        paused = true;
        voicePause = false;
        Hands.Rest();
        halo.Set(false);
        Emit("paused", new { on = true, why });
        TrayUpdate();
    }
    void GoOn()
    {
        if (!Holding)
            return;
        paused = voicePause = false;
        handed = true;
        Hands.Watch();
        halo.Set(true);
        Emit("paused", new { on = false, why = "" });
        TrayUpdate();
    }
    void BeginWatch(bool acts)
    {
        if (!Hands.Begin(acts))
            Diag.Write("Hands", "Watching mouse and keyboard is not possible. F8 and the buttons still work.");
        if (handover == null)
        {
            handover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            handover.Tick += (o, e) => Handover();
        }
        handover.Start();
    }
    void EndWatch()
    {
        if (handover != null)
            handover.Stop();
        Hands.End();
    }
    // Aster's input is refused from the moment the user is noticed. This turns it into a pause, or into the end of the task.
    void Handover()
    {
        int what = Hands.Taken;
        if (what == 0 || job == null)
            return;
        if (what == Hands.Twice)
        {
            Diag.Write("Hands", "Esc twice");
            Stop();
            return;
        }
        if (paused || approval != null)
            return;
        Diag.Write("Hands", what == Hands.Moved ? "The user moved the mouse" : what == Hands.Clicked ? "The user clicked" : "The user typed");
        if (workflow != null && !live)
        {
            Note("TAKEN OVER: the user used the mouse or keyboard. The run ends here.");
            Stop();
            return;
        }
        takenAt = DateTime.Now;
        Hold(what == Hands.Typed ? "You are typing" : "You have the mouse");
        Log("Paused", "You took over. Press Resume, type “go on” or say it after “" + Phrases.Shown(prefs.jarvis) + "”.");
        Show();
    }
    // Asked right before every input.
    bool Held(CancellationToken ct)
    {
        Handover();
        return paused || corrected || switched || ct.IsCancellationRequested;
    }
    // Speech while a task is running or paused: an order, or something that changes the task.
    async void Interject(bool afterWake)
    {
        var mine = job;
        string text;
        try
        {
            text = await Hear(mine.Token, afterWake);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e)
        {
            if (job == mine)
            {
                Log("Microphone", e.GetBaseException().Message);
                State(paused ? "Paused" : "Thinking", true);
            }
            return;
        }
        // The task may have ended in the meantime.
        if (job != null && job != mine)
            return;
        if (job == mine)
            State(paused ? "Paused" : "Thinking", true);
        Reply(text, true, false);
        Chat(false);
    }
    async Task Gate(CancellationToken ct)
    {
        while (paused)
            await Task.Delay(100, ct);
        ct.ThrowIfCancellationRequested();
    }
    internal static void EnforceMode(bool inspect, Step step, bool showing = false)
    {
        if (showing ? step.op != "show" && step.op != "done" && step.op != "ask" && step.op != "wait" : step.op == "show")
            throw new InvalidOperationException("Show me blocked the proposed action. Aster only points in this mode.");
        if (inspect && step.op != "done" && step.op != "ask" && step.op != "wait")
            throw new InvalidOperationException("View only blocked the proposed action. Try rephrasing your question.");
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
    readonly Pointers pointers = new Pointers();
    // Shows the marks and waits until the user did what they say, did something else, or a minute has passed.
    async Task<Seen> Pointed(List<Step> marks, IntPtr window, CancellationToken ct)
    {
        var done = new TaskCompletionSource<Seen>();
        var start = Frame.Quick();
        bool tried = false;
        Action<Seen> ended = seen =>
        {
            if (seen == Seen.Elsewhere)
                tried = true;
            else
                done.TrySetResult(seen);
        };
        pointers.Ended += ended;
        try
        {
            pointers.Show(marks, window, 60);
            while (!done.Task.IsCompleted)
            {
                await Task.WhenAny(done.Task, Task.Delay(250, ct));
                ct.ThrowIfCancellationRequested();
                if (corrected || paused || switched)
                    return Seen.Nothing;
                // A click elsewhere counts only when it changed something.
                if (tried && !done.Task.IsCompleted)
                {
                    var now = Frame.Quick();
                    if (start != null && now != null && Frame.Difference(start, now) > 60)
                        return Seen.Elsewhere;
                }
            }
            return done.Task.Result;
        }
        finally
        {
            pointers.Ended -= ended;
            pointers.Clear();
        }
    }
    void Remember(string text)
    {
        if (answered == null)
            return;
        past.Add(new[] { text + string.Concat(added.Select(a => ". " + a)), answered });
        if (past.Count > 3)
            past.RemoveAt(0);
        pastAt = DateTime.Now;
    }
    // The task loop is running, so the user's words are corrections and not the first request.
    bool remoteRunning;
    // Everything heard so far belongs to what Aster says or said itself.
    void Unhear()
    {
        var ear = listener as Ear ?? chatEar;
        if (talk != null && ear != null && !capturing)
            ear.Drop();
    }
    async Task Operate(string goal, Step local, CancellationToken ct, bool inspect = false, string opened = null, Guide guide = Guide.None)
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
            // While a better model downloads, the current one keeps working.
            bool setting = setupState == "checking" || (setupState == "loading" && !Local.Installed);
            if (server == null || (server.Managed && (setting || !Local.Installed)))
            {
                result = "Needs setup";
                if (Local.Installed && !setting)
                    Answer("For that task, turn on screen tasks in Settings. Local commands are listed in the guide.");
                else
                {
                    Small(false);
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
        if (server != null && overheard)
            server.Manner += Conversation.Overheard;
        if (server != null)
            server.Pointing = guide != Guide.None;
        remoteRunning = true;
        var memory = new TaskMemory();
        if (pastAt > DateTime.Now.AddMinutes(-20))
            memory.Before = TaskMemory.Earlier(past);
        if (opened != null)
            memory.Record("Opened " + opened + " (already done)", opened);
        // Follow-ups the model decided together with its last action, and the window they were meant for.
        var queue = new Queue<Step>();
        var expected = IntPtr.Zero;
        // Screenshot width for the next turn. 0 sends none: after a command, its text output is enough.
        int width = server == null ? 0 : server.Width;
        Exclude(true);
        ui.Topmost = true;
        int blocked = 0;
        bool nudged = false, unsaved = false;
        // Questions thrown away for the current step because the screen changed, and how long the last wait took.
        int renewed = 0;
        long waited = 0;
        BeginWatch(remote && !inspect && guide == Guide.None);
        if (guide != Guide.None)
            halo.Set(false);
        while (true)
        {
            await Gate(ct);
            if (corrected)
            {
                corrected = false;
                queue.Clear();
                // "No, where is the ruler?" asks for another kind of help, and "do it for me" ends the pointing.
                var said = added.LastOrDefault();
                if (guide != Guide.None && Butler.Handed(said) && !showMode)
                {
                    guide = Guide.None;
                    server.Pointing = false;
                    BeginWatch(remote && !inspect);
                    halo.Set(true);
                }
                else if (guide != Guide.None && Butler.Shows(said) != Guide.None)
                    guide = Butler.Shows(said);
            }
            if (switched)
            {
                // The switch in the bar. A request that asks to be shown something stays one.
                switched = false;
                if (showMode && guide == Guide.None && remote && !inspect)
                {
                    if (!server.Managed)
                        throw new Exception(ShowNeeds);
                    guide = Guide.How;
                    server.Pointing = true;
                    queue.Clear();
                    BeginWatch(false);
                    halo.Set(false);
                    memory.Note("The user switched to Show me. From now on only show the next step. The user does it.");
                }
                else if (!showMode && guide != Guide.None && Butler.Shows(goal) == Guide.None)
                {
                    guide = Guide.None;
                    server.Pointing = false;
                    BeginWatch(!inspect);
                    halo.Set(true);
                    memory.Note("The user switched Show me off. Do the rest yourself.");
                }
            }
            if (handed)
            {
                handed = false;
                queue.Clear();
                renewed = 0;
                memory.Note("The user took over for a while and then gave control back. The screen may be different now. Check what is already done and go on from there.");
            }
            var stepWatch = Stopwatch.StartNew();
            // The window makes room. When the user opens it during a pause, it does so again with the next step.
            if (remote && prefs.dock && !small)
            {
                Small(true);
                docked = true;
            }
            bool following = queue.Count > 0;
            if (!following && renewed == 0 && memory.Observe())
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
                Forbid("open " + quick.name);
                var window = await Launcher.Open(quick, ct);
                Log("Opened", window ?? quick.name);
                Answer(window != null ? "Opened " + quick.name + "."
                                      : "Started " + quick.name + ". Its window has not appeared yet.");
                return;
            }
            await Uncover(last, ct);
            // Taken before the picture, so that a change in between is noticed too.
            var still = Frame.Quick();
            // The picture that the model has read while the user was talking, if the screen is still the same.
            var foreseen = ahead;
            ahead = null;
            if (foreseen != null && (width != foreseen.width || !foreseen.Fits(Desktop.GetForegroundWindow(), still)))
            {
                foreseen.Drop();
                foreseen = null;
            }
            if (foreseen != null)
                still = foreseen.still;
            using (var frame = foreseen != null ? foreseen.Take() : new Frame())
            {
                Show();
                if (Own(frame.window) || frame.window == IntPtr.Zero)
                    throw new Exception("Focus a target window and try again.");
                if (following && frame.window != expected)
                {
                    // Focus moved, so the follow-ups may no longer fit. Look again instead.
                    queue.Clear();
                    continue;
                }
                if (!following)
                    State(remote ? (memory.Observations == 1 ? "Planning" : "Thinking") : "Reading the screen", true);
                Step step;
                double thinkMs = 0;
                if (following)
                    step = queue.Dequeue();
                else if (remote)
                {
                    var think = Stopwatch.StartNew();
                    // A question to the local model costs nothing, so it starts early and is asked again when the screen
                    // turns out to go on changing. A video must not keep Aster from answering, so only twice per step.
                    step = null;
                    string where = "";
                    var wish = goal + Conversation.Added(added);
                    var beside = Frame.Beside(frame.area, frame.image.Size);
                    using (thinking = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        try
                        {
                            if (server.Managed && captureExcluded && still != null && width > 0 && renewed < 2)
                                step = await Eyes.Watch(token => server.Next(frame, wish, memory.Context, token, memory.NeedsPlan, width, foreseen), still, thinking.Token, beside, () => Elsewhere(frame.window));
                            else
                                step = await server.Next(frame, wish, memory.Context, thinking.Token, memory.NeedsPlan, width, foreseen);
                        }
                        catch (ScreenChanged e)
                        {
                            where = e.Where;
                        }
                        catch (OperationCanceledException)
                        {
                            // New words of the user stop the thought, not the task.
                            if (ct.IsCancellationRequested || !corrected && !switched)
                                throw;
                        }
                        finally
                        {
                            thinking = null;
                        }
                    if (step == null)
                    {
                        renewed++;
                        memory.Late();
                        if (corrected || switched)
                        {
                            Diag.Write("Step", memory.Observations + " asked again, the user changed something after " + think.ElapsedMilliseconds + " ms");
                            continue;
                        }
                        Diag.Write("Step", memory.Observations + " asked again, the screen changed after " + think.ElapsedMilliseconds + " ms: " + where);
                        await Eyes.Calm(1 + renewed, 3000, ct, beside);
                        continue;
                    }
                    // Letters for a field that does not have the keyboard would go nowhere.
                    if (!step.into.IsEmpty && !await Task.Run(() => Guard.Same(step.into, Guard.Field()), ct))
                        step = step.Enter();
                    foreach (var later in step.then)
                        queue.Enqueue(later);
                    thinkMs = think.ElapsedMilliseconds;
                    Diag.Write("Step", memory.Observations + " " + step.op + (step.mark > 0 ? " listed" : "") + " · " + server.Listed + " controls · wait " + waited + " ms · " + server.Timing + (renewed > 0 ? " · asked again " + renewed + "×" : ""));
                    renewed = 0;
                    waited = 0;
                    bool hadPlan = memory.Plan != null;
                    memory.Update(step);
                    if (memory.Plan != null)
                        Emit("plan", new { steps = memory.Plan, done = memory.Progress });
                    if (!hadPlan && memory.Plan != null && memory.Plan.Length > 1)
                        Log("Plan", string.Join("\n", memory.Plan.Select((p, i) => (i + 1) + ". " + p)));
                    var intent = !string.IsNullOrWhiteSpace(step.thought) ? step.thought
                                 : !string.IsNullOrWhiteSpace(step.reason) ? step.reason
                                 : step.op == "run" ? "Run a command"
                                 : step.op == "done" || step.op == "ask" || step.op == "look" || step.op == "wait"
                                     ? ""
                                     : TaskMemory.Intent(step, step.target);
                    if (intent != "")
                        Emit("thought", intent);
                    Emit("action", step.op == "run" ? "Run a command" : step.op == "done" || step.op == "ask" || step.op == "look" || step.op == "wait" || step.op == "show" ? "" : TaskMemory.Intent(step, step.target));
                    if (step.op == "look")
                    {
                        // A first look, or a sharper one when small text was unreadable.
                        if (width >= Planner.Sharp)
                            memory.NoProgress("Already looked at the sharpest screenshot. Act, scroll or ask.");
                        width = Planner.Sharp;
                        continue;
                    }
                    width = server.Width;
                }
                else
                    step = local;
                ct.ThrowIfCancellationRequested();
                if (Held(ct))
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
                    await Eyes.Settle(Frame.Quick(), 3000, ct);
                    continue;
                }
                EnforceMode(inspect, step, guide != Guide.None);
                // A pretended conversation must not touch the real desktop unless its file says @hands.
                if (step.op != "show" && step.op != "done" && step.op != "ask" && step.op != "wait")
                {
                    Forbid(step.op + " " + step.target + " " + step.arg);
                    if (step.op != "open")
                        Foreign(frame.window, step.op + " " + step.target);
                }
                if (step.op == "show")
                {
                    var shown = new[] { step }.Concat(step.then).ToList();
                    queue.Clear();
                    foreach (var one in shown)
                        Log("Shown", one.target + "   ·   " + one.arg);
                    var note = string.Join(" ", shown.Select(s => Regex.Replace(s.arg, @"(?<![.!?])$", ".")));
                    Show();
                    if (guide == Guide.Where)
                    {
                        // The marks stay when the task is over.
                        pointers.Show(shown, frame.window, 15);
                        Answer(note);
                        return;
                    }
                    State(shown[0].arg, true);
                    var spoken = Speak(note);
                    var seen = await Pointed(shown, frame.window, ct);
                    if (seen == Seen.Nothing)
                        continue;
                    if (seen == Seen.Late)
                    {
                        Answer("I've stopped pointing. Ask me again when you want to go on.");
                        return;
                    }
                    var names = string.Join(", ", shown.Select(s => s.target));
                    if (seen == Seen.There || seen == Seen.Typed)
                        memory.Record(seen == Seen.There ? "The user followed what you showed (" + names + ")" : "You showed " + names + " and the user typed something", frame.title);
                    else
                        memory.Note("You showed " + names + ", but the user did something else. Look where they are now and show the next useful step from there.");
                    await Eyes.Settle(still, 2500, ct, null, true);
                    continue;
                }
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
                var shield = Guard.Weakens(step, probe);
                if (shield != null)
                {
                    result = "Needs help";
                    Show();
                    Log("Refused", "Would weaken protection: " + shield);
                    Answer("I don't switch protection off. “" + shield + "” is on the screen if you want to do it yourself.");
                    return;
                }
                var intruded = remote ? Guard.Intrudes(step, frame.title, probe, asked) : null;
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
                if (Held(ct))
                {
                    Show();
                    await Gate(ct);
                    continue;
                }

                // The model likes to save its work. Nobody asked for that, so it is skipped instead of asking the user.
                if (remote && !unsaved && Guard.Unasked(step, goal + Conversation.Added(added)))
                {
                    unsaved = true;
                    queue.Clear();
                    Show();
                    Log("Skipped", "Saving was not part of the task.");
                    memory.NoProgress("Skipped saving: the goal does not ask for it. If the rest is done, answer done.");
                    continue;
                }
                bool review = prefs.strict || intruded != null || Guard.Ask(step, frame.title, probe, remote, true, asked);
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
                                         new[] { "Model's reason", string.IsNullOrWhiteSpace(step.thought) ? step.reason : step.thought },
                                         new[] { "Model's risk", step.risk },
                                         new[] { "Input", step.ToString() } });
                }
                if (ui.IsVisible || small)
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
                if (Held(ct))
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
                Handover();
                if (ok == 0 && (paused || ct.IsCancellationRequested))
                {
                    memory.Note("The input for " + desc + " stopped because the user took the mouse or keyboard. Only part of it may have arrived.");
                    Show();
                    continue;
                }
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
                var settling = Stopwatch.StartNew();
                bool slow = step.op == "open" || (step.op == "key" && step.arg == "enter") || step.op == "double";
                bool changed = false;
                if (step.op == "click" && !step.into.IsEmpty)
                {
                    // A page that is still loading gives the field the keyboard late.
                    for (int i = 0; i < 20 && !changed; i++)
                    {
                        await Task.Delay(50, ct);
                        changed = await Task.Run(() => Guard.Same(step.into, Guard.Field()), ct);
                    }
                }
                else if (queue.Count > 0 && (step.op == "type" || step.op == "key"))
                {
                    // More keys follow for the same control: give the app a moment, not a full settle.
                    await Task.Delay(step.op == "key" ? 130 : 60, ct);
                    changed = true;
                }
                else
                    changed = await Eyes.Settle(before, slow ? 3500 : 1800, ct, ignore, slow);
                // A click into a field moves only a thin line. It worked when the field has the keyboard now.
                if (!changed && step.op == "click" && (probe.role == "Edit" || probe.role == "ComboBox"))
                    changed = await Task.Run(() => Guard.Field().Contains(step.x, step.y), ct);
                waited = settling.ElapsedMilliseconds;
                // Thin lines change few of the sampled cells, and a wrong tool changes something else, so a drawing is checked
                // along its own lines.
                bool lost = false;
                if (step.op == "draw")
                    using (var after = new Frame())
                    {
                        var traced = await Task.Run(() => frame.Traced(after, step), ct);
                        changed = traced > .5;
                        lost = !changed;
                        Diag.Write("Step", "Drawing followed to " + (int)(traced * 100) + " %");
                    }
                var front = Desktop.GetForegroundWindow();
                // Opening an app is expected to change the window. Anything else that does ends the sequence.
                if (step.op != "open" && front != frame.window)
                    queue.Clear();
                expected = front;
                memory.Record(TaskMemory.Verb(step, string.IsNullOrWhiteSpace(target) || step.op == "draw" ? step.target : target),
                              frame.title, changed);
                if (!changed)
                    memory.Tried(attempt);
                if (lost)
                    memory.Note("The drawing did not appear along its lines, so it is not done. Probably a tool from Shapes is selected. Press ctrl+z if something wrong is there, select Pencil or Brushes, then draw again.");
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
        Forbid("switch windows");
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
            Ear ear = listener as Ear ?? chatEar;
            bool own = ear == null;
            try
            {
                var warm = Whisper.Warm();
                if (planner != null && planner.Managed)
                    Local.Preload();
                leading = null;
                if (job != null && !remoteRunning)
                    Foresee();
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
                    var said = await ear.Listen(ct, afterWake ? 5 : 7, afterWake ? 3 : 2, words => ui.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!capturing)
                            return;
                        Emit("hearing", words);
                        if (!remoteRunning)
                            Lead(words);
                    })));
                    capturing = false;
                    Emit("listening", false);
                    if (said == null)
                        break;
                    State("Transcribing…", true);
                    await warm;
                    var raw = said.text ?? await Whisper.Transcribe(said.pcm, ct);
                    Diag.Write("Voice", "Sentence " + said.sense.ToString().ToLowerInvariant() + ", ended after " + said.waited + " ms of silence");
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
        // Words that came through the open microphone stay without the rights of a request.
        File.WriteAllText(ResumeFile, (asked == "" ? "~" : "") + goal);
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
            Start(goal.TrimStart('~'), false, false, false, !goal.StartsWith("~"));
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
        if (ticking != null)
            return;
        try
        {
            if (workflow == null && File.Exists(remindersFile))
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
            // On the screen too, whatever the user is doing. The notification stays in Windows for later.
            Surface();
            Emit("toast", new { text, kind = "ok", stay = true });
            if (fromTray)
                LeaveLater();
            if (workflow != null)
                return;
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
        if (s.Acts)
            Forbid(s.kind);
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
            if (!Handy.Usable(target) || Own(target))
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
            Conceal();
            bar.Hide();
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
    // trusted: typed, or said right after the name or F9. Other sentences of an open conversation are not.
    async void Start(string text, bool byVoice = false, bool inspect = false, bool afterWake = false, bool trusted = true)
    {
        // The next task keeps the bar, so the window does not flash up in between.
        bool stays = docked;
        docked = false;
        // A typed request ends an open conversation, a spoken one continues it.
        if (text != null && !byVoice)
            Stop();
        else
            Cancel();
        docked = stays;
        switched = false;
        added.Clear();
        corrected = remoteRunning = false;
        asked = "";
        overheard = !trusted;
        bool spoke = byVoice || text == null;
        result = "Completed";
        if (spoke || !ui.IsVisible || ui.WindowState == WindowState.Minimized)
            Surface();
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
                heardCount++;
            }
            if (spoke)
                Chat(false);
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
            asked = trusted ? text : "";
            if (skill != null && !((inspect || showMode) && skill.Acts))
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
            if (!showMode && text.StartsWith("switch to ", StringComparison.OrdinalIgnoreCase))
            {
                await SwitchTo(text.Substring(10).Trim(), ct);
                return;
            }
            var guide = planner != null && planner.Managed && !text.StartsWith(">") ? Butler.Shows(text) : Guide.None;
            if (showMode && guide == Guide.None)
            {
                if (planner != null && !planner.Managed)
                    throw new Exception(ShowNeeds);
                guide = Guide.How;
            }
            if (guide != Guide.None)
            {
                await Operate(text, null, ct, false, null, guide);
                Remember(text);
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
                Forbid("open a folder");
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
                Forbid("open " + url.Host);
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
                for (int i = 0; i < 20 && (Desktop.GetForegroundWindow() == before || Own(Desktop.GetForegroundWindow())); i++)
                    await Task.Delay(100, ct);
                await Eyes.Settle(Frame.Quick(), 2500, ct);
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
            var lead = Conversation.Lead(text);
            if (opened == null && lead != null && !prefs.strict && planner != null)
            {
                var app = await Task.Run(() => Launcher.Find(lead, true), ct);
                if (app != null && !app.system)
                {
                    Forbid("open " + app.name);
                    if (planner.Managed)
                        Local.Preload();
                    State("Opening " + app.name, true);
                    bool begun = early != null && earlyApp == app.name && (DateTime.Now - earlyAt).TotalSeconds < 20;
                    if (await (begun ? early : Launcher.Open(app, ct)) != null)
                    {
                        opened = app.name;
                        Log("Opened", app.name);
                        await Eyes.Settle(Frame.Quick(), 1200, ct);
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
            Remember(text);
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
                early = null;
                remoteRunning = false;
            }
            // Said in the last moment, or while something ran that does not listen: it becomes the next task.
            var late = job == current && corrected && !ct.IsCancellationRequested && result == "Completed" ? added.LastOrDefault() : null;
            if (late != null)
                ui.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (job == null)
                        Start(late, true, viewMode, false, false);
                }));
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
    // @hear says a sentence into a pretended microphone, with | for a pause of 1.3 seconds. The real one stays closed.
    // @press uses a button of the bar, such as "@press mode 2" or "@press run what time is it". After @asks an approval
    // waits for "@press allow" or "@press deny", but only while input is blocked. @page writes down the history of the page.
    // With ASTER_HIDDEN=1 the run begins in the tray, as after a start with Windows.
    string[] workflow;
    Stage stage;
    bool hands, asks;
    void Forbid(string what)
    {
        if (stage == null || hands)
            return;
        Note("INPUT BLOCKED: " + what);
        throw new InvalidOperationException("The test runner allows no input.");
    }
    StreamWriter transcript;
    TaskCompletionSource<string> finished;
    void Note(string line)
    {
        if (transcript != null)
            transcript.WriteLine(DateTime.Now.ToString("HH:mm:ss.f") + "  " + line);
    }
    async void RunWorkflow()
    {
        if (transcript != null)
            return;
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
            if (ended)
                break;
            if (await Script(line))
                continue;
            if (line == "@page")
            {
                Note("   page: " + (ready ? await browser.CoreWebView2.ExecuteScriptAsync("tasks.map(t => t.goal + ' | ' + (t.answer || '') + ' | ' + t.outcome + ' | ' + t.events.length + ' events | ' + (t.ended - t.started) + ' ms')") : "not open"));
                continue;
            }
            if (line == "@asks")
            {
                asks = true;
                continue;
            }
            if (line.StartsWith("@press "))
            {
                Note(">> " + line);
                var words = line.Substring(7).Split(new[] { ' ' }, 2);
                Pressed(words[0], words.Length > 1 ? words[1] : null);
                Note("   " + (small ? "bar " + (bar.Visible ? "visible" : "HIDDEN") : "window " + (ui.IsVisible ? "visible" : "in the tray")));
                continue;
            }
            if (line == "@hands")
            {
                hands = true;
                continue;
            }
            if (line.StartsWith("@hear "))
            {
                if (stage == null)
                {
                    stage = new Stage();
                    UpdateEar();
                    await Whisper.Warm();
                    await Task.Delay(1500);
                }
                var parts = line.Substring(6).Split('|').SelectMany(p => new object[] { p.Trim(), 1.3 }).ToArray();
                var pcm = await Task.Run(() => Checks.Voiced("Microsoft David Desktop", parts.Take(parts.Length - 1).ToArray()));
                Note(">> " + line.Substring(6));
                stage.Say(pcm);
                while (!stage.Silent)
                    await Task.Delay(50);
                Note("<< end of the sentence");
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
        // An open settings page would keep the wake word and F9 off.
        if (config)
            Receive(new Command { action = "cancelSettings" });
        fromTray = small = behind = false;
        bar.Hide();
        Conceal();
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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

// Aster has two faces: the window and the bar. One of them is shown at a time.
partial class Aster
{
    const string ShowNeeds = "“Show me” needs Aster's own AI model. Choose it in Settings, under Model, or switch Show me off.";
    Bar bar;
    // small: the bar stands in for the window. docked: only for the current task.
    // behind: the window was open behind other programs or minimized, so it waits in the taskbar when the bar leaves.
    bool small, docked, behind, wide;
    // The mode was changed while a task is running.
    bool switched;
    object reviewing;
    bool Own(IntPtr h)
    {
        return h == self || bar.Has(h);
    }
    // Aster's own pictures must not contain Aster.
    bool Exclude(bool on)
    {
        if (!on && !captureExcluded)
            return true;
        bar.Exclude(on);
        bool done = !ui.IsVisible || SetWindowDisplayAffinity(self, on ? 0x11u : 0);
        if (on && !captureExcluded)
            left = DateTime.Now;
        captureExcluded = on && done;
        return done;
    }
    // Windows needs a moment until a window that was excluded or hidden is really gone from a picture of the screen.
    internal const int Fade = 120;
    DateTime left;
    async Task Vanish(CancellationToken ct)
    {
        int rest = Fade - (int)(DateTime.Now - left).TotalMilliseconds;
        if (rest > 0)
            await Task.Delay(Math.Min(rest, Fade), ct);
    }
    void Small(bool on)
    {
        if (small == on || closing)
            return;
        small = on;
        docked = fromTray = behind = false;
        Note(on ? "the bar takes over" : "the window comes back");
        if (on)
        {
            // A minimized window stays in the taskbar.
            if (ui.WindowState != WindowState.Minimized)
            {
                wide = ui.WindowState == WindowState.Maximized;
                Conceal();
            }
            bar.Show();
            left = DateTime.Now;
            return;
        }
        bar.Hide();
        if (ui.WindowState == WindowState.Minimized)
            ui.WindowState = wide ? WindowState.Maximized : WindowState.Normal;
        Unhide();
    }
    // An answer must be on the screen, not in a window that is closed, minimized or behind the program in use.
    void Surface()
    {
        if (small || closing)
            return;
        bool open = ui.IsVisible && ui.WindowState != WindowState.Minimized;
        if (open && (!prefs.dock || config || !Local.Installed || Desktop.GetForegroundWindow() == self))
            return;
        bool there = ui.IsVisible;
        Small(true);
        fromTray = true;
        behind = there;
    }
    // Excluding a hidden window from pictures, or ending that, leaves its empty frame and shadow on the screen until Aster
    // ends. So the exclusion is lifted before the window goes and set again when it is back.
    void Conceal()
    {
        if (captureExcluded && ui.IsVisible)
        {
            SetWindowDisplayAffinity(self, 0);
            left = DateTime.Now;
        }
        ui.Hide();
    }
    void Unhide()
    {
        if (ui.IsVisible)
            return;
        // WPF refuses to show a maximized window without giving it the focus.
        ui.ShowActivated = ui.WindowState == WindowState.Maximized;
        ui.Show();
        ui.ShowActivated = false;
        if (captureExcluded)
            SetWindowDisplayAffinity(self, 0x11);
    }
    // Called from the tray, the bar goes away again once the answer could be read and nobody uses it.
    DispatcherTimer leaving;
    DateTime quiet;
    void LeaveLater()
    {
        quiet = DateTime.Now;
        if (leaving == null)
        {
            leaving = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            leaving.Tick += (o, e) =>
            {
                if (!fromTray || !small || closing)
                {
                    leaving.Stop();
                    return;
                }
                if (job != null || inSpeech || Talking || config || approval != null || bar.Used || bar.State.Noting)
                    quiet = DateTime.Now;
                if ((DateTime.Now - quiet).TotalSeconds < Reading(bar.State.Message))
                    return;
                Leave();
            };
        }
        leaving.Start();
    }
    // Seconds to read an answer without hurry.
    internal static double Reading(string text)
    {
        return Math.Min(60, 6 + text.Length / 15.0);
    }
    void Leave()
    {
        bool back = behind;
        Note(back ? "the bar leaves, the window waits in the taskbar" : "the bar leaves");
        fromTray = small = docked = behind = false;
        bar.State.Clear();
        bar.Hide();
        if (!back)
            return;
        ui.WindowState = WindowState.Minimized;
        Unhide();
    }
    void SetMode(int id)
    {
        bool was = showMode;
        viewMode = id == 1;
        showMode = id == 2;
        Emit("mode", id);
        if (job == null || was == showMode)
            return;
        switched = true;
        var now = thinking;
        if (now != null)
            now.Cancel();
        // Pointing touches nothing, so it may go on at once. Acting waits for Resume.
        if (showMode)
            GoOn();
        else if (remoteRunning && !paused && approval == null && Butler.Shows(asked) == Guide.None)
            Hold("Resume lets me do it");
    }
    // For workflow transcripts: what the bar says.
    string noted;
    void NoteBar()
    {
        if (transcript == null || !bar.Visible || bar.Text == noted)
            return;
        noted = bar.Text;
        Note("bar: " + noted + (bar.PanelOpen ? "  [panel]" : ""));
    }
    void PhraseBar()
    {
        bar.State.Wake = prefs.wake;
        bar.State.Persona = prefs.jarvis;
        bar.Still = prefs.reduce;
    }
    void Pressed(string what, string text)
    {
        if (closing)
            return;
        switch (what)
        {
        case "run":
            Receive(new Command { action = viewMode ? "inspect" : "run", text = text });
            break;
        case "mode":
            SetMode(int.Parse(text));
            break;
        case "allow":
        case "deny":
            Receive(new Command { action = what, id = approvalId });
            break;
        case "quiet":
            Receive(new Command { action = "speechStop" });
            break;
        case "back":
            if (last != IntPtr.Zero && Handy.Exists(last))
                Desktop.SetForegroundWindow(last);
            break;
        case "open":
            Reveal();
            break;
        case "hide":
            EndTalk();
            if (behind && job == null)
                Leave();
            // Without the window there is only the tray left, so the first time says where Aster went.
            else
                HideToTray();
            break;
        case "moved":
            var at = text.Split(' ').Select(p => double.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            prefs.barX = at[0];
            prefs.barY = at[1];
            Save(prefs);
            break;
        default:
            Receive(new Command { action = what, text = text });
            break;
        }
    }
    // Everything that does not need the page. After a hidden start with Windows the page may never open.
    bool begun;
    void Begin()
    {
        if (begun)
            return;
        begun = true;
        if (workflow == null)
            recall = new Recall(Path.Combine(Local.Root, "memory.json"));
        LoadReminders();
        WatchUpdates();
    }
    // What happened before the page was opened, so that its history is complete.
    readonly List<object> missed = new List<object>();
    static readonly HashSet<string> history = new HashSet<string> { "begin", "transcript", "log", "plan", "progress", "finish" };
    void Keep(string name, object data)
    {
        if (!history.Contains(name) || name == "log" && !bar.State.Running)
            return;
        // Whole tasks only.
        if (name == "begin" && missed.Count > 400)
            missed.Clear();
        missed.Add(new { type = name, data, at = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds });
    }
    void Replay()
    {
        if (missed.Count > 0)
            Note("the page gets " + missed.Count + " earlier events");
        foreach (var m in missed)
            browser.CoreWebView2.PostWebMessageAsJson(json.Serialize(m));
        missed.Clear();
        Emit("mode", viewMode ? 1 : showMode ? 2 : 0);
        if (approval != null && reviewing != null)
            Emit("review", reviewing);
    }
}

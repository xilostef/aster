using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

enum Turn { Ignore, Stop, Pause, GoOn, Close, Correct, Task }

// What a sentence in an open conversation means. Everything the microphone hears can come from a video or from somebody
// else in the room, so such a sentence can start work, but it never makes an approval easier.
static class Conversation
{
    // Seconds without a word and without a task until the microphone closes.
    public const int Patience = 45;
    // named: it began with "Hey Aster". sound: this PC was playing something at the same time.
    public static Turn Sort(string text, bool named, bool running, bool paused, bool sound)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Turn.Ignore;
        var order = Ending.What(text);
        // Stopping and waiting are always safe.
        if (order == Order.Stop)
            return running ? Turn.Stop : Turn.Close;
        if (order == Order.Pause)
            return running && !paused ? Turn.Pause : Turn.Ignore;
        if (sound && !named)
            return Turn.Ignore;
        if (order == Order.Close)
            return Turn.Close;
        if (Butler.Continues(text))
            return paused ? Turn.GoOn : Turn.Ignore;
        return running ? Turn.Correct : Turn.Task;
    }
    // The user talks into Aster's own sentence. "own" is what Aster is saying right now.
    public static bool Interrupts(string words, string own, bool persona)
    {
        const string halt = @"\b(?:stop|quiet|shut up|enough)\b";
        return (Regex.IsMatch(words ?? "", halt, RegexOptions.IgnoreCase) && !Regex.IsMatch(own ?? "", halt, RegexOptions.IgnoreCase)) || (Phrases.Called(words, persona) && !Phrases.Called(own, persona));
    }
    // What the user added while the task was running, for the model. It stands next to the goal.
    public static string Added(ICollection<string> said)
    {
        return said.Count == 0 ? "" : "\nWhile you were working, the user added: " + string.Join(" Then: ", said.Select(s => "“" + s + "”")) +
               "\n(This changes or completes the goal, and the newest words count most. What is already done and still fits stays. Ignore words that are clearly not meant for you.)";
    }
    // For a sentence without the name. It may have been meant for somebody else.
    public const string Overheard = "\n(You heard this through the open microphone, without your name. If it is clearly not a request or an answer to you, for example talk between people, answer done with - and nothing else.)";
    // "Open Spotify and ...": the app can start before the sentence is finished. "Open Paint, no, Calculator" does not count.
    static readonly Regex lead = new Regex(
        @"^(?:please\s+)?(?:open|launch|start)\s+([^,]{2,40}?)\s*(?:,\s*(?:and\s+)?(?:then\s+)?|\s+and\s+(?:then\s+)?|\s+then\s+|\s+to\s+(?=(?:write|type|draw|make|create|calculate|work|search|play|find|check)\b))" +
        @"(?!(?:no|not|wait|sorry|actually|or|i mean|rather|instead|hold on|uh|um)\b)\S", RegexOptions.IgnoreCase);
    public static string Lead(string text)
    {
        var m = lead.Match(text ?? "");
        return m.Success ? m.Groups[1].Value : null;
    }
    // The same for words that are still coming in. Here only "and" and "then" count: a comma may be a slip of the ear.
    public static string Early(string text)
    {
        var m = Regex.Match(Phrases.Strip(text ?? ""), @"^(?:please\s+)?(?:open|launch|start)\s+([^,.]{2,40}?),?\s+(?:and|then)\b(?!\s+(?:no|not|wait|sorry|actually)\b)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
    // These need the name in front, because an accident would be annoying.
    public static bool Careful(string kind)
    {
        return kind == "upgrade" || kind == "forgetall" || kind == "lock" || kind == "persona" || kind == "again";
    }
}

partial class Aster
{
    // The open conversation. "brief" is one that only waits for "stop" while Aster speaks.
    CancellationTokenSource talk;
    bool brief, voicePause;
    Ear chatEar;
    // Said while the current task was running, and whether the task loop has seen it.
    readonly List<string> added = new List<string>();
    bool corrected;
    CancellationTokenSource thinking;
    // The request in the user's own typed words, or said right after the name. Only this can make an approval unnecessary.
    string asked = "";
    bool overheard;
    string saying = "";
    Ahead ahead;
    // An app that was opened while the user was still talking.
    string leading, earlyApp;
    Task<string> early;
    DateTime earlyAt;
    readonly Queue<KeyValuePair<DateTime, bool>> loudness = new Queue<KeyValuePair<DateTime, bool>>();
    bool Talking
    {
        get {
            return talk != null && !brief;
        }
    }
    void EndTalk()
    {
        var old = talk;
        talk = null;
        if (old == null)
            return;
        old.Cancel();
        if (!brief)
        {
            Emit("open", false);
            Note("microphone closed");
            // A task that has just been asked for still needs the picture.
            if (job == null)
                Forgo();
        }
        UpdateEar();
    }
    // Keeps listening after a command, so the user can add something or change their mind without the name.
    async void Chat(bool whileSpeaking)
    {
        if (workflow != null && stage == null && !live || closing || !Ear.Available || !Whisper.Available || (!whileSpeaking && !prefs.follow))
            return;
        if (talk != null && (whileSpeaking || !brief))
            return;
        EndTalk();
        brief = whileSpeaking;
        var mine = talk = new CancellationTokenSource();
        var ct = mine.Token;
        if (!brief)
        {
            Emit("open", true);
            Note("microphone stays open");
        }
        UpdateEar();
        var silent = Stopwatch.StartNew();
        var named = DateTime.MinValue;
        var level = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        level.Tick += (o, e) => Sample();
        level.Start();
        try
        {
            while (!ct.IsCancellationRequested && (!whileSpeaking || inSpeech))
            {
                if (capturing)
                {
                    silent.Restart();
                    await Task.Delay(50, ct);
                    continue;
                }
                var ear = listener as Ear ?? chatEar;
                if (ear == null)
                    ear = chatEar = await Task.Run(() => new Ear(), ct);
                bool over = inSpeech;
                Said said = null;
                bool taken = false;
                try
                {
                    said = await ear.Listen(ct, over ? 1.5 : 5, over ? 0 : DateTime.Now < resume ? 5 : 0, words => ui.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (talk == mine)
                            Hearing(words, over);
                    })));
                }
                catch (OperationCanceledException)
                {
                    // The name or F9 took the microphone, or Aster finished speaking.
                    taken = true;
                }
                ct.ThrowIfCancellationRequested();
                if (taken)
                {
                    await Task.Delay(30, ct);
                    continue;
                }
                if (said == null)
                {
                    if (job != null || inSpeech || !over && silent.Elapsed.TotalSeconds < Conversation.Patience)
                    {
                        if (job != null || inSpeech)
                            silent.Restart();
                        continue;
                    }
                    if (over)
                        continue;
                    break;
                }
                silent.Restart();
                // Aster heard itself.
                if (over || inSpeech)
                    continue;
                var text = said.text ?? await Whisper.Transcribe(said.pcm, ct);
                ct.ThrowIfCancellationRequested();
                string rest;
                bool called = Phrases.Match(text, prefs.jarvis, out rest) != Call.None;
                text = Phrases.Strip(text);
                if (called && text == "")
                {
                    named = DateTime.Now;
                    Speech.Cue();
                    continue;
                }
                called |= (DateTime.Now - named).TotalSeconds < 8;
                named = DateTime.MinValue;
                Emit("hearing", "");
                Diag.Write("Voice", "Sentence " + said.sense.ToString().ToLowerInvariant() + ", ended after " + said.waited + " ms of silence");
                Reply(text, called, Sounding(said.pcm.Length / 32 + said.waited));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Diag.Error("Conversation", e);
        }
        finally
        {
            level.Stop();
            Emit("hearing", "");
            if (talk == mine)
                EndTalk();
            if (chatEar != null && talk == null)
            {
                chatEar.Dispose();
                chatEar = null;
            }
        }
    }
    // Words that are still coming in.
    void Hearing(string words, bool over)
    {
        if (over || inSpeech)
        {
            if (!inSpeech || !Conversation.Interrupts(words, saying, prefs.jarvis))
                return;
            Diag.Write("Voice", "Interrupted while speaking");
            Note("interrupted while speaking by: " + words);
            heardCount++;
            bool called = Phrases.Called(words, prefs.jarvis);
            Hush();
            if (called)
                Woken(false);
            return;
        }
        Emit("hearing", words);
        if (job != null && !capturing)
            return;
        Foresee();
        Lead(words);
    }
    void Hush()
    {
        speaking++;
        inSpeech = false;
        resume = DateTime.Now.AddMilliseconds(450);
        speech.Quiet();
    }
    void Reply(string text, bool named, bool sound)
    {
        var turn = Conversation.Sort(text, named, job != null, paused, sound);
        // An approval needs a click. Only stopping works by voice then.
        if (approval != null && turn != Turn.Stop)
            turn = Turn.Ignore;
        Diag.Write("Voice", "Sentence of " + text.Length + " chars: " + turn + (named ? ", by name" : "") + (sound ? ", while the PC played sound" : ""));
        Note("heard: " + text + " -> " + turn + (named ? ", by name" : "") + (sound ? ", while the PC played sound" : ""));
        heardCount++;
        if (turn != Turn.Task)
            Forgo();
        switch (turn)
        {
        case Turn.Stop:
            Log("You", text);
            Cancel();
            break;
        case Turn.Pause:
            Log("You", text);
            Hold("You said wait");
            voicePause = true;
            break;
        case Turn.GoOn:
            Log("You", text);
            GoOn();
            break;
        case Turn.Close:
            EndTalk();
            break;
        case Turn.Correct:
            Correct(text, named);
            break;
        case Turn.Task:
            var skill = Butler.Find(text);
            if (!named && skill != null && Conversation.Careful(skill.kind))
                Emit("toast", new { text = "For that, say " + Phrases.Shown(prefs.jarvis) + " first.", kind = "ok" });
            else
                Start(text, true, viewMode, false, named);
            break;
        }
    }
    // The current thought is stopped, and the task goes on with the new words.
    void Correct(string text, bool named)
    {
        Log("You", text);
        added.Add(text);
        if (added.Count > 4)
            added.RemoveAt(0);
        corrected = true;
        var now = thinking;
        if (now != null)
            now.Cancel();
        // A pause that the user made with the mouse ends only when they say so.
        if (paused && (voicePause || named))
            GoOn();
        else if (paused)
            Log("Paused", "Noted. Say “go on” or press Resume to continue.");
    }
    void Sample()
    {
        if (inSpeech)
            return;
        loudness.Enqueue(new KeyValuePair<DateTime, bool>(DateTime.Now, Butler.Peak() > .004f));
        while (loudness.Count > 150)
            loudness.Dequeue();
    }
    // Whether this PC played something for at least half of the last milliseconds.
    bool Sounding(int ms)
    {
        var from = DateTime.Now.AddMilliseconds(-Math.Max(1000, ms));
        var recent = loudness.Where(l => l.Key >= from).ToArray();
        return recent.Length > 0 && recent.Count(l => l.Value) * 2 >= recent.Length;
    }
    // Reads the screen while the user is still talking.
    bool foreseeing;
    int forgone;
    async void Foresee()
    {
        if (foreseeing || ahead != null || planner == null || !planner.Managed || !Local.Installed || !prefs.vision || workflow != null && stage == null && !live)
            return;
        var front = Desktop.GetForegroundWindow();
        if (Own(front) || front == IntPtr.Zero)
            return;
        if (!captureExcluded && !Exclude(true))
            return;
        foreseeing = true;
        int mine = forgone;
        try
        {
            await Vanish(CancellationToken.None);
            // Meanwhile the sentence may have been dropped, or its task may have begun with a picture of its own.
            if (mine == forgone && captureExcluded && !remoteRunning && planner != null && !closing)
                ahead = Ahead.Begin(planner, planner.Width);
        }
        catch (Exception e)
        {
            Diag.Write("Ahead", e.Message);
        }
        finally
        {
            foreseeing = false;
        }
    }
    void Forgo()
    {
        forgone++;
        if (ahead != null)
            ahead.Drop();
        ahead = null;
        if (job == null)
            Exclude(false);
    }
    // Opens the app of "open Spotify and ..." once two versions of the words agree on it.
    async void Lead(string words)
    {
        var name = Conversation.Early(words);
        bool sure = name != null && string.Equals(name, leading, StringComparison.OrdinalIgnoreCase);
        leading = name;
        if (!sure || stage != null && !hands || prefs.strict || viewMode || showMode || planner == null || (early != null && (DateTime.Now - earlyAt).TotalSeconds < 20))
            return;
        try
        {
            earlyAt = DateTime.Now;
            var app = await Task.Run(() => Launcher.Find(name, true));
            if (app == null || app.system)
                return;
            earlyApp = app.name;
            Diag.Write("Voice", "Opened an app before the end of the sentence");
            early = Launcher.Open(app, CancellationToken.None);
            await early;
        }
        catch (Exception e)
        {
            Diag.Write("Voice", "Early start: " + e.GetBaseException().Message);
            early = null;
        }
    }
}

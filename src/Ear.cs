using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

// What the user said: the sound, and the words when they were written down already.
sealed class Said
{
    public byte[] pcm;
    public string text;
    // From the last word to the end of listening, in milliseconds.
    public int waited;
    public Sense sense = Sense.Unsure;
}
// Microphone → ear.py (openWakeWord + Silero VAD) → whisper-server. Audio stays in memory.
sealed class Ear : IDisposable
{
    public const int Rate = 16000, FrameBytes = 2560;
    static readonly string Script = Path.Combine(Local.Root, "src", "ear.py");
    static string Models
    {
        get {
            return Path.Combine(Local.Folder, "wake");
        }
    }
    public static bool Available
    {
        get {
            return File.Exists(Script) && File.Exists(Path.Combine(Models, "hey_jarvis_v0.1.onnx")) &&
                   File.Exists(Path.Combine(Models, "melspectrogram.onnx")) &&
                   File.Exists(Path.Combine(Models, "embedding_model.onnx")) &&
                   File.Exists(Path.Combine(Models, "silero_vad.onnx")) &&
                   Directory.Exists(Path.Combine(Local.Folder, "speech", "onnxruntime"));
        }
    }
    public static string Status
    {
        get {
            return (Available ? (Whisper.Available ? "Wake phrases checked by Whisper" : "Hey Jarvis (openWakeWord)")
                              : "Wake phrases (Windows speech)") + " · " +
                   (Whisper.Available ? "Whisper large-v3-turbo" + (Whisper.Running ? ", loaded" : "")
                                      : "Windows dictation");
        }
    }

    Process worker;
    WaveInEvent device;
    Stream source;
    Thread reader, writer, feeder;
    readonly BlockingCollection<byte[]> outgoing = new BlockingCollection<byte[]>(64);
    readonly Queue<byte[]> pending = new Queue<byte[]>();
    // The last few seconds of audio with their speech flags, in memory only. Index of the first entry is tapeStart.
    readonly List<KeyValuePair<byte[], bool>> tape = new List<KeyValuePair<byte[], bool>>();
    long tapeStart;
    const int TapeFrames = 125;
    // Jarvis mode listens for "Jarvis" and "Wake up, daddy's home". Otherwise it is "Hey Aster".
    public volatile bool Persona;
    // Set just before Heard: the phrase was the welcome-home one.
    public volatile bool Home;
    // Index of the wake phrase when the user kept talking after it, so the command is not cut off.
    long carry = -1;
    DateTime carried = DateTime.MinValue;
    public bool Carrying
    {
        get {
            lock (gate) return carry >= 0 && (DateTime.Now - carried).TotalSeconds < 4;
        }
    }
    readonly object gate = new object();
    byte[] partial = new byte[FrameBytes];
    int filled;
    volatile bool disposed;
    public volatile bool Armed;
    public double Threshold = .5;
    public event Action Heard;
    int dropped, voiced;
    // Frames sent to the wake engine and not scored yet.
    int Unscored
    {
        get
        {
            lock (gate) return pending.Count;
        }
    }
    public int Dropped
    {
        get
        {
            return dropped;
        }
    }
    public event Action<double> Level;
    public event Action<string> Failed;
    DateTime cooldown = DateTime.MinValue;
    Capture capture;
    sealed class Capture
    {
        public readonly List<byte[]> frames = new List<byte[]>();
        public readonly TaskCompletionSource<Said> done =
            new TaskCompletionSource<Said>(TaskCreationOptions.RunContinuationsAsynchronously);
        public int first = -1, last = -1, count, skip, voiced;
        public int waitFrames, maxFrames;
        // Writes the words down, and judges whether more will follow. Null when Whisper is not used.
        public Func<byte[], Task<string>> write;
        public Func<string, Task<Sense>> judge;
        public Action<string> words;
        // Up to which frame the words were written down and judged, and with what result.
        public bool busy;
        public int written = -1, asked = -1, judged = -1;
        public string text;
        public Sense sense = Sense.Unsure;
    }

    // Tests only: milliseconds between 80 ms frames. Phrase checks need a pace close to real speech.
    public volatile int Pace = 8;
    // A null stream opens the selected microphone. A stream supplies 16 kHz PCM for tests.
    public Ear(Stream pcm = null)
    {
        var python = British.PythonPath;
        var info = new ProcessStartInfo(python, "-I -S \"" + Script + "\"") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Local.Root
        };
        info.EnvironmentVariables["ASTER_MODELS"] = Local.Folder;
        worker = Process.Start(info);
        Jobs.Adopt(worker);
        worker.ErrorDataReceived += (o, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                Diag.Write("Ear", e.Data);
        };
        worker.BeginErrorReadLine();
        var first = worker.StandardOutput.ReadLine();
        if (first != "ready")
        {
            Dispose();
            throw new IOException("Wake word engine did not start.");
        }
        reader = new Thread(Read) { IsBackground = true, Name = "Ear reader" };
        writer = new Thread(Write) { IsBackground = true, Name = "Ear writer" };
        reader.Start();
        writer.Start();
        if (pcm != null)
        {
            source = pcm;
            feeder = new Thread(Feed) { IsBackground = true, Name = "Ear feed" };
            feeder.Start();
            return;
        }
        int index = Microphone.Selected == Microphone.Default ? -1
                                                              : Microphone.Devices().IndexOf(Microphone.Selected) - 1;
        if (Microphone.Selected != Microphone.Default && index < 0)
        {
            Dispose();
            throw new IOException("Selected mic disconnected. Choose a microphone in Settings.");
        }
        try
        {
            device = new WaveInEvent { DeviceNumber = index, WaveFormat = new WaveFormat(Rate, 16, 1),
                                       BufferMilliseconds = 40, NumberOfBuffers = 4 };
            device.DataAvailable += (s, e) => Push(e.Buffer, e.BytesRecorded);
            device.RecordingStopped += (s, e) =>
            {
                if (!disposed && e.Exception != null)
                    Fail("Microphone stopped: " + e.Exception.Message);
            };
            device.StartRecording();
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    void Feed()
    {
        var buffer = new byte[FrameBytes];
        // At 80 ms per frame the sound runs as fast as a microphone delivers it.
        var clock = Stopwatch.StartNew();
        long due = 0;
        Action rest = () =>
        {
            due += Pace;
            if (Pace < 80)
                Thread.Sleep(Pace);
            else if (due > clock.ElapsedMilliseconds)
                Thread.Sleep((int)(due - clock.ElapsedMilliseconds));
        };
        try
        {
            int n;
            while (!disposed && (n = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                // Faster than real time, but never faster than the wake engine can score.
                while (!disposed && Unscored > 8)
                    Thread.Sleep(4);
                Push(buffer, n);
                rest();
            }
            var quiet = new byte[FrameBytes];
            for (int i = 0; i < 40 && !disposed; i++)
            {
                Push(quiet, quiet.Length);
                rest();
            }
        }
        catch (Exception e)
        {
            Fail(e.Message);
        }
    }
    void Push(byte[] data, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int n = Math.Min(FrameBytes - filled, count - offset);
            Buffer.BlockCopy(data, offset, partial, filled, n);
            filled += n;
            offset += n;
            if (filled == FrameBytes)
            {
                var frame = partial;
                partial = new byte[FrameBytes];
                filled = 0;
                // A frame enters the pending queue only when it is really sent, so scores stay paired with audio.
                lock (gate)
                {
                    if (outgoing.TryAdd(frame))
                        pending.Enqueue(frame);
                    else
                        dropped++;
                }
            }
        }
    }
    void Write()
    {
        try
        {
            var stdin = worker.StandardInput.BaseStream;
            foreach (var frame in outgoing.GetConsumingEnumerable())
            {
                stdin.Write(frame, 0, frame.Length);
                stdin.Flush();
            }
        }
        catch (Exception e)
        {
            if (!disposed)
                Fail("Wake word engine stopped: " + e.Message);
        }
    }
    void Read()
    {
        try
        {
            string line;
            int tick = 0;
            while ((line = worker.StandardOutput.ReadLine()) != null)
            {
                var parts = line.Split(' ');
                if (parts.Length != 3)
                    continue;
                double score = double.Parse(parts[0], CultureInfo.InvariantCulture),
                       speech = double.Parse(parts[1], CultureInfo.InvariantCulture),
                       rms = double.Parse(parts[2], CultureInfo.InvariantCulture);
                byte[] frame;
                lock (gate) frame = pending.Count > 0 ? pending.Dequeue() : new byte[FrameBytes];
                if (++tick % 2 == 0 && Level != null)
                    Level(rms);
                Step(frame, score, speech);
            }
        }
        catch (Exception e)
        {
            if (!disposed)
                Fail("Wake word engine stopped: " + e.Message);
        }
        if (!disposed)
            Fail("Wake word engine closed.");
    }
    static byte[] Cut(Capture c, int to)
    {
        int from = Math.Max(0, c.first - 4);
        to = Math.Min(c.frames.Count, to);
        var pcm = new byte[(to - from) * FrameBytes];
        for (int i = from; i < to; i++)
            Buffer.BlockCopy(c.frames[i], 0, pcm, (i - from) * FrameBytes, FrameBytes);
        return pcm;
    }
    // Writes down what was said so far: at every pause, to see whether the sentence is finished, and about every 0.7
    // seconds in between, to show it and to prepare.
    async void Follow(Capture c, int quiet)
    {
        byte[] pcm;
        int upTo;
        bool pause;
        lock (c)
        {
            if (c.write == null || c.busy || c.first < 0 || c.voiced < 3)
                return;
            pause = quiet >= 2 && c.asked != c.last;
            if (!pause && !(quiet == 0 && c.last - Math.Max(c.first, c.written) >= 9))
                return;
            c.busy = true;
            upTo = c.last;
            c.written = upTo;
            pcm = Cut(c, upTo + 3);
        }
        try
        {
            var text = await Task.Run(() => c.write(pcm)).ConfigureAwait(false);
            if (pause)
                lock (c)
                {
                    c.asked = upTo;
                    c.text = text;
                }
            if (text != "" && c.words != null && !c.done.Task.IsCompleted)
                c.words(text);
            if (!pause)
                return;
            var sense = text == "" ? Sense.Unsure : await c.judge(text).ConfigureAwait(false);
            // Something said in the meantime makes this out of date: then "last" has moved on.
            lock (c)
            {
                c.sense = sense;
                c.judged = upTo;
            }
        }
        catch (Exception e)
        {
            // The sentence then ends after the usual silence and is written down once more.
            Diag.Write("Ear", "Words so far: " + e.GetBaseException().GetType().Name);
            lock (c)
                c.write = null;
        }
        finally
        {
            lock (c)
                c.busy = false;
        }
    }
    // Starts listening afresh. What was heard so far does not count.
    public void Drop()
    {
        Capture old;
        lock (gate)
        {
            old = capture;
            capture = null;
            carry = after = -1;
        }
        if (old != null)
            old.done.TrySetCanceled();
    }
    Action<double> scored;
    // Tests only: the text of each wake check. The app never logs it.
    public event Action<string> Compared;
    sealed class Unhook : IDisposable
    {
        public Action undo;
        public void Dispose()
        {
            undo();
        }
    }
    // Diagnostics: every wake score as it is computed.
    public IDisposable Scored(Action<double> watch)
    {
        scored += watch;
        return new Unhook { undo = () => scored -= watch };
    }
    void Step(byte[] frame, double score, double speech)
    {
        var w = scored;
        if (w != null)
            w(score);
        Capture c;
        lock (gate)
        {
            tape.Add(new KeyValuePair<byte[], bool>(frame, speech >= .5));
            if (tape.Count > TapeFrames)
            {
                tape.RemoveAt(0);
                tapeStart++;
            }
            c = capture;
        }
        if (c != null)
        {
            Forget();
            bool ended;
            int quiet;
            lock (c)
            {
                c.frames.Add(frame);
                c.count++;
                if (speech >= .5 && c.count > c.skip)
                {
                    if (c.first < 0)
                        c.first = c.frames.Count - 1;
                    c.last = c.frames.Count - 1;
                    c.voiced++;
                }
                // An open conversation can be silent for long.
                else if (c.first < 0 && c.frames.Count > 12)
                    c.frames.RemoveAt(0);
                quiet = c.frames.Count - 1 - c.last;
                ended = c.first >= 0 && quiet >= Ending.Frames(c.judged == c.last ? c.sense : Sense.Unsure);
            }
            Follow(c, quiet);
            // A click or the tail of the wake phrase is not a command. Keep waiting for real speech.
            if (ended && c.voiced < 3 && c.count < c.waitFrames)
            {
                c.first = c.last = -1;
                c.voiced = 0;
                ended = false;
            }
            if (ended || (c.first >= 0 && c.frames.Count - c.first >= c.maxFrames) || (c.first < 0 && c.count >= c.waitFrames))
            {
                lock (gate) capture = null;
                if (c.first < 0)
                {
                    c.done.TrySetResult(null);
                    return;
                }
                lock (c)
                    c.done.TrySetResult(new Said { pcm = Cut(c, c.last + 4), text = c.asked == c.last ? c.text : null, waited = quiet * 80, sense = c.judged == c.last ? c.sense : Sense.Unsure });
            }
            return;
        }
        // Voice activity gating: a clear speech segment lowers the bar, so softer or unusual pronunciations
        // still wake Aster, while noise and music need the full score.
        voiced = speech >= .5 ? 10 : Math.Max(0, voiced - 1);
        double bar = voiced > 0 ? Threshold * .55 : Threshold;
        if (Armed && Persona && score >= bar && DateTime.Now >= cooldown)
        {
            Diag.Write("Ear", "Wake score " + score.ToString("0.00", CultureInfo.InvariantCulture));
            long end;
            lock (gate) end = tapeStart + tape.Count + 2;
            Wake(false, -1, end);
            return;
        }
        Phrase(speech);
    }
    // Everything said from this point on belongs to the command, also before Listen is called.
    long after = -1;
    void Wake(bool home, long from, long end)
    {
        lock (gate)
        {
            if (!Armed || disposed || capture != null || DateTime.Now < cooldown)
                return;
            cooldown = DateTime.Now.AddSeconds(2);
            carry = from;
            after = end;
            carried = DateTime.Now;
            Home = home;
        }
        Forget();
        var h = Heard;
        if (h != null)
            h();
    }
    // Wake phrases without a trained model: the start of each stretch of speech is transcribed locally and compared.
    // Whisper loads when somebody starts speaking and is released again after a few quiet minutes.
    long begun = -1, lastVoiced, checkedTo;
    int spokenFrames, quietFrames, checks;
    volatile bool checking;
    volatile int epoch;
    DateTime checkAfter = DateTime.MinValue;
    void Forget()
    {
        begun = -1;
        epoch++;
    }
    void Phrase(double speech)
    {
        if (!Armed || !Whisper.Available || DateTime.Now < checkAfter)
        {
            Forget();
            return;
        }
        long now;
        lock (gate) now = tapeStart + tape.Count - 1;
        bool talking = speech >= (Threshold <= .3 ? .35 : Threshold >= .7 ? .65 : .5);
        if (begun < 0)
        {
            if (!talking)
                return;
            // "Hey... Aster" with a pause in between is still one phrase.
            bool joined = endedFrom >= 0 && now - endedAt <= 10 && endedAt - endedFrom <= 32;
            begun = joined ? endedFrom : Math.Max(0, now - 4);
            endedFrom = -1;
            checkedTo = now - 1;
            lastVoiced = now;
            spokenFrames = joined ? 2 : 1;
            quietFrames = checks = 0;
            Whisper.Warm().ContinueWith(t => { var ignored = t.Exception; });
            return;
        }
        if (talking)
        {
            lastVoiced = now;
            spokenFrames++;
            quietFrames = 0;
        }
        else if (++quietFrames >= 10)
        {
            // Speech that ended while Whisper was busy or loading is still checked, once it is free.
            if (lastVoiced > checkedTo && spokenFrames >= 3 && checks < 4 && now - begun <= 66)
            {
                bool start;
                lock (gate)
                {
                    start = !checking;
                    if (start)
                        checking = true;
                    else if (late.Count < 4)
                        late.Enqueue(new[] { begun, now, epoch });
                }
                if (start)
                    Check(begun, now, epoch);
            }
            endedFrom = begun;
            endedAt = now;
            begun = -1;
            return;
        }
        // Only the beginning counts: a wake phrase follows a pause, so long conversations cost almost nothing.
        if (checking || checks >= 4 || spokenFrames < 3 || lastVoiced <= checkedTo || now - begun > 56 ||
            !(quietFrames >= 3 || now - Math.Max(begun, checkedTo) >= 18))
            return;
        checks++;
        checkedTo = now;
        checking = true;
        Check(begun, now, epoch);
    }
    async void Check(long from, long to, int stamp)
    {
        try
        {
            byte[] pcm;
            lock (gate)
            {
                int a = (int)Math.Max(0, from - tapeStart), n = (int)(to - tapeStart) - a + 1;
                // Whisper is unreliable on clips shorter than about a second, so silence is added.
                pcm = new byte[Math.Max(n + 3, 18) * FrameBytes];
                for (int i = 0; i < n; i++)
                    Buffer.BlockCopy(tape[a + i].Key, 0, pcm, i * FrameBytes, FrameBytes);
            }
            var text = await Whisper.Transcribe(pcm, CancellationToken.None, true, Persona ? "" : "Hey Aster.").ConfigureAwait(false);
            string rest;
            var watcher = Compared;
            if (watcher != null)
                watcher(text);
            var call = Phrases.Match(text, Persona, out rest);
            if (call == Call.None || stamp != epoch)
                return;
            bool more = rest != "";
            lock (gate)
                for (int i = tape.Count - 1; i >= 0 && tapeStart + i > to && !more; i--)
                    more = tape[i].Value;
            Diag.Write("Ear", "Wake phrase" + (more ? " with command" : ""));
            Wake(call == Call.Home && !more, more ? from : -1, to + 1);
        }
        catch (Exception e)
        {
            checkAfter = DateTime.Now.AddSeconds(30);
            Diag.Write("Ear", "Phrase check failed: " + e.GetBaseException().Message);
        }
        finally
        {
            long[] next = null;
            lock (gate)
            {
                while (next == null && late.Count > 0)
                {
                    next = late.Dequeue();
                    if (next[2] != epoch || next[0] < tapeStart || disposed)
                        next = null;
                }
                checking = next != null;
            }
            if (next != null)
                Check(next[0], next[1], (int)next[2]);
        }
    }
    readonly Queue<long[]> late = new Queue<long[]>();
    long endedFrom = -1, endedAt;
    static async Task<Sense> Judged(string text)
    {
        text = Phrases.Strip(text);
        // Only the name so far: the request is still to come.
        if (text == "")
            return Sense.Unsure;
        return Ending.Decide(text, Ending.Judge(text) == Sense.Unfinished ? null : await Planner.Complete(text, CancellationToken.None).ConfigureAwait(false));
    }
    // Collects one utterance. Speech must start within waitSeconds. How much silence ends it depends on the words.
    // "words" gets what was said so far.
    public Task<Said> Listen(CancellationToken ct, double waitSeconds = 6, int skipFrames = 0, Action<string> words = null, bool write = true)
    {
        var c = new Capture { waitFrames = (int)(waitSeconds * 12.5), maxFrames = 15 * 1000 / 80, skip = skipFrames, words = words };
        if (write && Whisper.Available)
        {
            c.write = pcm => Whisper.Transcribe(pcm, CancellationToken.None);
            c.judge = Judged;
        }
        lock (gate)
        {
            if (capture != null)
                capture.done.TrySetCanceled();
            // The user kept talking after the wake phrase: start with what was already said.
            long seed = carry >= 0 ? carry : after;
            if (seed >= 0 && (DateTime.Now - carried).TotalSeconds < 4)
            {
                c.skip = 0;
                for (int i = (int)Math.Max(0, seed - tapeStart); i < tape.Count; i++)
                {
                    c.frames.Add(tape[i].Key);
                    if (tape[i].Value)
                    {
                        if (c.first < 0)
                            c.first = c.frames.Count - 1;
                        c.last = c.frames.Count - 1;
                        c.voiced++;
                    }
                }
                c.count = c.frames.Count;
            }
            carry = after = -1;
            capture = c;
        }
        ct.Register(() =>
        {
            lock (gate)
                if (capture == c)
                    capture = null;
            c.done.TrySetCanceled();
        });
        return c.done.Task;
    }
    void Fail(string message)
    {
        Diag.Write("Ear", message);
        lock (gate)
            if (capture != null)
            {
                capture.done.TrySetException(new IOException(message));
                capture = null;
            }
        var f = Failed;
        if (f != null && !disposed)
            f(message);
    }
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        lock (gate)
            if (capture != null)
                capture.done.TrySetCanceled();
        try
        {
            if (device != null)
            {
                device.StopRecording();
                device.Dispose();
            }
        }
        catch
        {
        }
        outgoing.CompleteAdding();
        try
        {
            if (worker != null && !worker.HasExited)
                worker.Kill();
        }
        catch
        {
        }
    }
    public static byte[] Wav(byte[] pcm)
    {
        using (var ms = new MemoryStream())
        {
            var b = new BinaryWriter(ms);
            b.Write(Encoding.ASCII.GetBytes("RIFF"));
            b.Write(36 + pcm.Length);
            b.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            b.Write(16);
            b.Write((short)1);
            b.Write((short)1);
            b.Write(Rate);
            b.Write(Rate * 2);
            b.Write((short)2);
            b.Write((short)16);
            b.Write(Encoding.ASCII.GetBytes("data"));
            b.Write(pcm.Length);
            b.Write(pcm);
            b.Flush();
            return ms.ToArray();
        }
    }
    // Converts a WAV stream to 16 kHz mono PCM for tests.
    public static byte[] Resample(Stream wav)
    {
        using (var reader = new WaveFileReader(wav))
        {
            var samples = new List<short>();
            var fmt = reader.WaveFormat;
            var buffer = new byte[reader.Length];
            int n = reader.Read(buffer, 0, buffer.Length);
            int frames = n / fmt.BlockAlign;
            double ratio = (double)fmt.SampleRate / Rate;
            int count = (int)(frames / ratio);
            var output = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                double at = i * ratio;
                int k = (int)at;
                double t = at - k;
                short a = BitConverter.ToInt16(buffer, Math.Min(k, frames - 1) * fmt.BlockAlign),
                      b = BitConverter.ToInt16(buffer, Math.Min(k + 1, frames - 1) * fmt.BlockAlign);
                short v = (short)(a + (b - a) * t);
                output[2 * i] = (byte)v;
                output[2 * i + 1] = (byte)(v >> 8);
            }
            return output;
        }
    }
}

// A microphone for the workflow runner: silence, with the sentences of the task file in it.
sealed class Stage : MemoryStream
{
    readonly Queue<byte> waiting = new Queue<byte>();
    public void Say(byte[] pcm)
    {
        lock (waiting)
            foreach (var b in pcm)
                waiting.Enqueue(b);
    }
    public bool Silent
    {
        get {
            lock (waiting)
                return waiting.Count == 0;
        }
    }
    public override int Read(byte[] buffer, int offset, int count)
    {
        lock (waiting)
            for (int i = 0; i < count; i++)
                buffer[offset + i] = waiting.Count > 0 ? waiting.Dequeue() : (byte)0;
        return count;
    }
}

// whisper.cpp server on loopback. Loaded on demand and released after a few idle minutes.
static class Whisper
{
    static string Folder
    {
        get {
            return Path.Combine(Local.Folder, "whisper");
        }
    }
    static string Model
    {
        get {
            return Path.Combine(Folder, "ggml-large-v3-turbo-q5_0.bin");
        }
    }
    const string Address = "http://127.0.0.1:18649";
    static Process server;
    static Task loading;
    static readonly object gate = new object();
    public static DateTime LastUsed = DateTime.MinValue;
    const string Vocabulary =
        "Aster, open Notepad, Calculator, Paint, File Explorer, press Tab, press Enter, scroll down, switch to, " +
        "Chrome, Edge, Firefox, Discord, Steam, Spotify, YouTube.";
    public static bool Available
    {
        get {
            return File.Exists(Path.Combine(Folder, "whisper-server.exe")) && File.Exists(Model);
        }
    }
    public static bool Running
    {
        get {
            return server != null && !server.HasExited;
        }
    }
    // Its share of the graphics card is taken.
    public static bool Loaded
    {
        get {
            var l = loading;
            return Running && l != null && l.Status == TaskStatus.RanToCompletion;
        }
    }
    public static Task Warm()
    {
        lock (gate)
        {
            if (loading == null || loading.IsFaulted || loading.IsCanceled || !Running)
                loading = Start();
            return loading;
        }
    }
    static async Task Start()
    {
        var watch = Stopwatch.StartNew();
        if (!Running)
        {
            // whisper-server cannot read a path with letters outside English, so it gets the name in its own folder.
            server = Process.Start(new ProcessStartInfo(Path.Combine(Folder, "whisper-server.exe"),
                                                        "-m \"" + Path.GetFileName(Model) + "\" --host 127.0.0.1 --port 18649 -t 4 " +
                                                            "-l en -nt -sns") {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder,
                RedirectStandardOutput = true, RedirectStandardError = true
            });
            Jobs.Adopt(server);
            server.OutputDataReceived += (o, e) => {};
            server.ErrorDataReceived += (o, e) => {};
            server.BeginOutputReadLine();
            server.BeginErrorReadLine();
        }
        using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }))
        {
            client.Timeout = TimeSpan.FromSeconds(2);
            for (int i = 0; i < 150; i++)
            {
                if (server.HasExited)
                    throw new IOException("Whisper stopped while loading. Check free GPU memory.");
                try
                {
                    using (var r = await client.GetAsync(Address + "/"))
                        if ((int)r.StatusCode < 500)
                        {
                            Diag.Write("Whisper", "Ready in " + watch.ElapsedMilliseconds + " ms");
                            LastUsed = DateTime.Now;
                            return;
                        }
                }
                catch (HttpRequestException)
                {
                }
                catch (TaskCanceledException)
                {
                }
                await Task.Delay(100);
            }
        }
        throw new IOException("Whisper did not start.");
    }
    static readonly string[] Phantoms = { "", "you", "thank you", "thanks for watching", "thank you for watching",
                                          "bye", "okay", "so" };
    // A wake check uses its own short hint. In noise the hint yields at most "Aster", which does not wake without "Hey".
    // Jarvis mode gets none, because there the name alone is enough and must never come from a hint.
    public static async Task<string> Transcribe(byte[] pcm, CancellationToken ct, bool wake = false,
                                                string hint = Vocabulary)
    {
        await Warm();
        var watch = Stopwatch.StartNew();
        using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }))
        using (var form = new MultipartFormDataContent())
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            var file = new ByteArrayContent(Ear.Wav(pcm));
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "speech.wav");
            form.Add(new StringContent("0"), "temperature");
            form.Add(new StringContent("json"), "response_format");
            if (hint != "")
                form.Add(new StringContent(hint), "prompt");
            using (var r = await client.PostAsync(Address + "/inference", form, ct))
            {
                r.EnsureSuccessStatusCode();
                var body = await r.Content.ReadAsStringAsync();
                dynamic obj = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(body);
                string text = ((string)obj["text"] ?? "").Trim();
                LastUsed = DateTime.Now;
                if (!wake)
                    Diag.Write("Whisper", "Transcribed " + pcm.Length / 32 + " ms audio in " + watch.ElapsedMilliseconds +
                                          " ms");
                var plain = text.Trim(' ', '.', '!', '?', ',').ToLowerInvariant();
                if (Phantoms.Contains(plain) || plain.StartsWith("[") || plain.StartsWith("("))
                    return "";
                return text;
            }
        }
    }
    public static void Release(TimeSpan idle)
    {
        lock (gate)
        {
            if (Running && DateTime.Now - LastUsed > idle)
            {
                Diag.Write("Whisper", "Released after idle");
                Close();
            }
        }
    }
    public static void Close()
    {
        try
        {
            if (Running)
                server.Kill();
        }
        catch
        {
        }
        loading = null;
    }
}

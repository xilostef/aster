using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Threading;
using System.Net.Http;
using System.Speech.Recognition;
using System.Linq;

static class Local
{
    public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    // model-folder.txt lets an installed copy reuse an existing model folder without copying 18 GB.
    public static string Folder { get; private set; }
    static Local()
    {
        Folder = ModelFolder();
    }
    // Takes effect at the next load, so close the server first.
    public static void UseFolder(string path)
    {
        Folder = path;
    }
    // ASTER_PORT lets a development copy run its own model server next to an installed one.
    public static readonly int Port = OwnPort();
    static int OwnPort()
    {
        int port;
        return int.TryParse(Environment.GetEnvironmentVariable("ASTER_PORT"), out port) && port > 1024 && port < 65536 ? port : 18647;
    }
    public static readonly string Url = "http://127.0.0.1:" + Port + "/v1/chat/completions";
    public static string Model
    {
        get {
            return Catalog.Model.id;
        }
    }
    public static readonly string Secret = Guid.NewGuid().ToString("N");
    public static int IdleMinutes = 5;
    static Process server;
    static Task loading;
    static readonly object gate = new object();
    static string ModelFolder()
    {
        try
        {
            var pointer = Path.Combine(Root, "model-folder.txt");
            if (File.Exists(pointer))
            {
                var path = File.ReadAllText(pointer).Trim();
                if (Directory.Exists(path))
                    return path;
            }
        }
        catch
        {
        }
        return Path.Combine(Root, "Local");
    }
    public static bool Installed
    {
        get {
            return File.Exists(Path.Combine(Folder, "llama-server.exe")) && HasModel();
        }
    }
    static long Length(string path)
    {
        var f = new FileInfo(path);
        return f.Exists ? f.Length : -1;
    }
    public static bool HasModel(Func<string, long> length = null, string folder = null)
    {
        length = length ?? Length;
        return new[] { Catalog.Model.model, Catalog.Model.vision }.All(p => length(Path.Combine(folder ?? Folder, p.file)) == p.size);
    }
    public static bool Running
    {
        get {
            var s = server;
            return s != null && !s.HasExited;
        }
    }
    public static string Status
    {
        get {
            if (!Installed)
                return "Not installed";
            if (!Running)
                return "Unloaded · starts with the next screen task";
            var l = loading;
            return l != null && !l.IsCompleted ? "Loading" : "Loaded · sleeps after " + IdleMinutes + " idle min";
        }
    }
    public static long ServerMemory()
    {
        try
        {
            var s = server;
            if (s == null || s.HasExited)
                return 0;
            s.Refresh();
            return s.WorkingSet64;
        }
        catch
        {
            return 0;
        }
    }
    // Shared by preloading and tasks, so a cancelled task never leaves a half-started server behind.
    public static async Task Load(CancellationToken token)
    {
        if (!Installed)
            throw new Exception("The AI model is not installed yet.");
        Task t;
        lock (gate)
        {
            if (loading == null || loading.IsFaulted || loading.IsCanceled || !Running)
                loading = Start();
            t = loading;
        }
        var cancel = new TaskCompletionSource<bool>();
        using (token.Register(() => cancel.TrySetCanceled()))
            await Task.WhenAny(t, cancel.Task);
        token.ThrowIfCancellationRequested();
        await t;
    }
    public static void Preload()
    {
        if (!Installed)
            return;
        Warm().ContinueWith(t => Diag.Write("Model", "Preload failed: " + t.Exception.GetBaseException().Message),
                            TaskContinuationOptions.OnlyOnFaulted);
    }
    static async Task Warm()
    {
        await Load(CancellationToken.None);
        await Planner.Prime();
    }
    static async Task Start()
    {
        var watch = Stopwatch.StartNew();
        if (!Running)
        {
            var args = "-m \"" + Path.Combine(Folder, "vision.gguf") + "\" --mmproj \"" + Path.Combine(Folder, "mmproj.gguf") + "\" --host 127.0.0.1 --port " + Port + " -a " + Model +
                       " -ngl 99 -c 8192 -np 1 --reasoning off --no-webui --sleep-idle-seconds " +
                       Math.Max(60, IdleMinutes * 60) + " --api-key " + Secret;
            var p = Process.Start(new ProcessStartInfo(Path.Combine(Folder, "llama-server.exe"), args) {
                CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Folder,
                RedirectStandardOutput = true, RedirectStandardError = true
            });
            Jobs.Adopt(p);
            p.OutputDataReceived += (o, e) => {};
            p.ErrorDataReceived += (o, e) =>
            {
                if (e.Data != null && (e.Data.Contains("error") || e.Data.Contains("failed") ||
                                       e.Data.Contains("sleep") || e.Data.Contains("out of memory")))
                    Diag.Write("Model", e.Data.Length > 300 ? e.Data.Substring(0, 300) : e.Data);
            };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            server = p;
            Diag.Write("Model", "Starting " + Model + ", idle sleep " + IdleMinutes + " min");
        }
        using (var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }))
        {
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Secret);
            client.Timeout = TimeSpan.FromSeconds(10);
            for (int n = 0; n < 360; n++)
            {
                if (server.HasExited)
                    throw new Exception("Local server stopped. Check free GPU memory and port " + Port + ".");
                try
                {
                    using (var r = await client.GetAsync("http://127.0.0.1:" + Port + "/v1/models"))
                    {
                        if (r.IsSuccessStatusCode && (await r.Content.ReadAsStringAsync()).Contains(Model) &&
                            !server.HasExited)
                        {
                            Diag.Write("Model", "Ready in " + watch.ElapsedMilliseconds + " ms");
                            return;
                        }
                    }
                }
                catch (HttpRequestException)
                {
                }
                catch (TaskCanceledException)
                {
                }
                await Task.Delay(250);
            }
            throw new Exception("Model startup timed out.");
        }
    }
    public static void Close()
    {
        lock (gate)
        {
            try
            {
                if (server != null && !server.HasExited)
                {
                    server.Kill();
                    Diag.Write("Model", "Unloaded");
                }
            }
            catch
            {
            }
            loading = null;
        }
    }
}

sealed class Wake : IDisposable
{
    SpeechRecognitionEngine engine;
    Microphone mic;
    public Wake(Stream sample, Action<bool> heard, Action<string> error, bool persona = true)
    {
        var info =
            SpeechRecognitionEngine.InstalledRecognizers().First(i => i.Culture.TwoLetterISOLanguageName == "en");
        engine = new SpeechRecognitionEngine(info);
        try
        {
            var words = new GrammarBuilder { Culture = info.Culture };
            words.Append(persona ? new Choices("Jarvis", "Hey Jarvis", "wake up daddy's home")
                                 : new Choices("Hey Aster", "Okay Aster"));
            engine.LoadGrammar(new Grammar(words));
            engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(300);
            engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(400);
            engine.SpeechRecognized += (o, e) =>
            {
                if (e.Result.Confidence >= .72)
                    heard(e.Result.Text.EndsWith("home"));
            };
            engine.RecognizeCompleted += (o, e) =>
            {
                if (e.Error != null)
                    error(e.Error.Message);
            };
            if (sample == null)
                mic = Microphone.Attach(engine);
            else
                engine.SetInputToWaveStream(sample);
            engine.RecognizeAsync(RecognizeMode.Multiple);
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    public void Dispose()
    {
        if (engine == null)
            return;
        try
        {
            engine.RecognizeAsyncCancel();
        }
        catch
        {
        }
        if (mic != null)
            mic.Dispose();
        engine.Dispose();
        engine = null;
    }
}

static class British
{
    public const string Name = "en-GB · Northern English male  /  Piper";
    static readonly string Python = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps",
        "python.exe");
    public static string PythonPath
    {
        get {
            // Setup puts a private copy next to the models. Folders from before 1.3 use the installed one.
            var own = Path.Combine(Local.Folder, "python", "python.exe");
            return File.Exists(own) ? own : File.Exists(Python) ? Python : "python.exe";
        }
    }
    public static bool Available
    {
        get {
            return File.Exists(Path.Combine(Local.Folder, "british.onnx")) &&
                   File.Exists(Path.Combine(Local.Root, "src", "voice.py"));
        }
    }
    static Process worker;
    static readonly object gate = new object();
    public static DateTime LastUsed = DateTime.MinValue;
    static Process Worker()
    {
        if (worker != null && !worker.HasExited)
            return worker;
        var info = new ProcessStartInfo(PythonPath, "-I -S \"" + Path.Combine(Local.Root, "src", "voice.py") +
                                                        "\" --serve") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Local.Root
        };
        info.EnvironmentVariables["ASTER_MODELS"] = Local.Folder;
        var p = Process.Start(info);
        Jobs.Adopt(p);
        p.ErrorDataReceived += (o, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                Diag.Write("Piper", e.Data);
        };
        p.BeginErrorReadLine();
        if (ReadReply(p) == null)
        {
            Kill(p);
            throw new Exception("Piper could not start.");
        }
        worker = p;
        return p;
    }
    static byte[] ReadReply(Process p)
    {
        var stream = p.StandardOutput.BaseStream;
        var head = new byte[4];
        if (!Fill(stream, head))
            return null;
        var data = new byte[BitConverter.ToInt32(head, 0)];
        return Fill(stream, data) ? data : null;
    }
    static bool Fill(Stream s, byte[] buffer)
    {
        int at = 0, n;
        while (at < buffer.Length && (n = s.Read(buffer, at, buffer.Length - at)) > 0)
            at += n;
        return at == buffer.Length;
    }
    static void Kill(Process p)
    {
        try
        {
            if (!p.HasExited)
                p.Kill();
        }
        catch
        {
        }
    }
    public static MemoryStream Render(string text)
    {
        lock (gate)
        {
            var watch = Stopwatch.StartNew();
            var p = Worker();
            var line = System.Text.Encoding.UTF8.GetBytes(text.Replace("\r", " ").Replace("\n", " ") + "\n");
            byte[] wav = null;
            var job = Task.Run(() =>
            {
                p.StandardInput.BaseStream.Write(line, 0, line.Length);
                p.StandardInput.BaseStream.Flush();
                wav = ReadReply(p);
            });
            if (!job.Wait(30000) || wav == null || wav.Length < 45)
            {
                Kill(p);
                worker = null;
                throw new Exception("Piper could not speak.");
            }
            LastUsed = DateTime.Now;
            Diag.Write("Piper", "Rendered " + text.Length + " chars in " + watch.ElapsedMilliseconds + " ms");
            return new MemoryStream(wav);
        }
    }
    public static void Release(TimeSpan idle)
    {
        if (!Monitor.TryEnter(gate))
            return;
        try
        {
            if (worker != null && !worker.HasExited && DateTime.Now - LastUsed > idle)
            {
                Kill(worker);
                worker = null;
            }
        }
        finally
        {
            Monitor.Exit(gate);
        }
    }
}

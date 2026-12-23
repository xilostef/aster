using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// What setup has to remember between two starts of Aster. The file exists only while setup is unfinished or put off.
sealed class SetupPlan
{
    public string folder { get; set; }
    public bool started { get; set; }
    // "Not now" was chosen, so setup does not open by itself again.
    public bool later { get; set; }
    public void Save(string file)
    {
        File.WriteAllText(file, new JavaScriptSerializer().Serialize(this));
    }
    public static SetupPlan Load(string file)
    {
        try
        {
            return File.Exists(file) ? new JavaScriptSerializer().Deserialize<SetupPlan>(File.ReadAllText(file)) : null;
        }
        catch (Exception e)
        {
            Diag.Write("Setup", "Unreadable setup.json: " + e.GetType().Name);
            return null;
        }
    }
}

// The setup screen: checks the graphics card, downloads the AI model and the voice parts, and starts them.
// Nothing is downloaded before a click.
partial class Aster
{
    // Unpacking needs room for the archive and its contents at the same time, and Windows needs some space too.
    const long Unpacking = 3000000000, Spare = 2000000000;
    static readonly string setupFile = Path.Combine(Local.Root, "setup.json");
    [DllImport("kernel32")]
    static extern uint SetThreadExecutionState(uint flags);
    Card card;
    bool cardRead;
    string setupState = "hidden", setupError = "", setupPart = "", setupFolder;
    long setupDone, setupSpeed;
    CancellationTokenSource setupStop;

    internal static string SetupState(bool installed, SetupPlan plan)
    {
        if (plan != null && plan.started)
            return "paused";
        return installed || (plan != null && plan.later) ? "hidden" : "choose";
    }
    static bool Complete(string folder)
    {
        return File.Exists(Path.Combine(folder, "llama-server.exe")) &&
               Local.HasModel(path => File.Exists(path) ? new FileInfo(path).Length : -1, folder);
    }
    // A folder from an earlier version is complete although Aster did not download it.
    static bool Ready(string folder)
    {
        return Complete(folder) && !Directory.Exists(Path.Combine(folder, "downloads"));
    }
    // A chosen folder that holds other things gets a subfolder, so that hundreds of files do not land between them.
    internal static string SetupFolder(string chosen)
    {
        return !Directory.Exists(chosen) || !Directory.EnumerateFileSystemEntries(chosen).Any() || File.Exists(Path.Combine(chosen, "vision.gguf")) ||
                       (Directory.Exists(Path.Combine(chosen, "downloads")) && Directory.EnumerateFiles(Path.Combine(chosen, "downloads"), "llama.zip*").Any())
                   ? chosen
                   : Path.Combine(chosen, "Aster Models");
    }
    // Null when the folder can be used.
    internal static string FolderProblem(string path, long need, long free)
    {
        if (path.StartsWith(@"\\") || !Path.IsPathRooted(path) || path.Length < 3 || path[1] != ':')
            return "Choose a folder on a drive of this PC.";
        if ((path.TrimEnd('\\') + "\\").StartsWith(Local.Root, StringComparison.OrdinalIgnoreCase))
            return "Choose a folder outside Aster's program folder. Updates replace that one.";
        long missing = need == 0 ? 0 : need + Unpacking + Spare - free;
        return missing > 0 ? "This drive needs " + (missing + 999999999) / 1000000000 + " GB more free space. Choose another folder or make room." : null;
    }
    static long Free(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(path)).AvailableFreeSpace;
        }
        catch (Exception)
        {
            return 0;
        }
    }
    string FolderTrouble(out long need, out long free)
    {
        need = Ready(setupFolder) ? 0 : Fetch.Needed(Catalog.All, setupFolder);
        free = Free(setupFolder);
        return FolderProblem(setupFolder, need, free);
    }
    void SendSetup()
    {
        if (setupState == "hidden")
        {
            Emit("setup", new { state = "hidden" });
            return;
        }
        long need, free, total = Catalog.All.Sum(p => p.size);
        var trouble = FolderTrouble(out need, out free);
        bool busy = setupState == "loading" || setupState == "checking";
        Emit("setup", new {
            state = setupState, model = Catalog.Model.Label, folder = setupFolder, need, free, total, done = setupDone, part = setupPart, speed = setupSpeed,
            left = setupSpeed > 0 ? (total - setupDone) / setupSpeed : -1, error = setupError,
            checking = !cardRead, card = card == null ? "" : card.name + ", " + Math.Round(card.memory / 1024.0) + " GB",
            cardProblem = !cardRead ? "" : card == null ? "No NVIDIA graphics card was found. Screen tasks need one with " + Catalog.Model.memory / 1000 + " GB of memory."
                                                        : card.Problem() ?? "",
            folderProblem = busy ? "" : trouble ?? ""
        });
    }
    // Opens the screen that fits the moment. "asked" is true when the user wants a screen task or pressed Set up.
    async void OpenSetup(bool asked)
    {
        if (setupState != "hidden")
        {
            SendSetup();
            return;
        }
        var plan = SetupPlan.Load(setupFile);
        setupFolder = (plan != null ? plan.folder : null) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aster Models");
        var state = SetupState(Local.Installed, plan);
        if (state == "hidden" && asked && !Local.Installed)
            state = "choose";
        if (state == "hidden")
            return;
        setupState = state;
        setupError = "";
        setupDone = Catalog.All.Sum(p => p.size) - Fetch.Needed(Catalog.All, setupFolder);
        SendSetup();
        await ReadCard();
    }
    async Task ReadCard()
    {
        cardRead = false;
        SendSetup();
        card = await Task.Run(() => Card.Read());
        cardRead = true;
        Diag.Write("Setup", card == null ? "No NVIDIA card" : card.name + " · " + card.memory + " MB · driver " + card.driver);
        SendSetup();
    }
    void ChooseSetupFolder()
    {
        if (setupState == "loading" || setupState == "checking")
            return;
        using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Where should Aster keep its AI model? A folder that already holds it works too.", SelectedPath = Directory.Exists(setupFolder) ? setupFolder : "" })
            if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                setupFolder = SetupFolder(d.SelectedPath);
                setupState = "choose";
                setupError = "";
                setupDone = Catalog.All.Sum(p => p.size) - Fetch.Needed(Catalog.All, setupFolder);
                SendSetup();
            }
    }
    void CloseSetup()
    {
        if (setupState == "choose")
            new SetupPlan { folder = setupFolder, later = true }.Save(setupFile);
        if (setupState != "loading" && setupState != "checking")
            setupState = "hidden";
        SendSetup();
    }
    void StopSetup()
    {
        if (setupStop != null)
            setupStop.Cancel();
    }
    async void RunSetup()
    {
        long need, free;
        if (setupState == "loading" || setupState == "checking" || setupState == "hidden" || !cardRead || card == null || card.Problem() != null)
        {
            SendSetup();
            return;
        }
        // Checked again on every click, because the person may have made room since.
        var trouble = FolderTrouble(out need, out free);
        if (trouble != null)
        {
            setupError = trouble;
            SendSetup();
            return;
        }
        var stop = setupStop = new CancellationTokenSource();
        var folder = setupFolder;
        setupState = "loading";
        setupError = "";
        setupSpeed = 0;
        SendSetup();
        // Keeps the PC awake while it downloads. The screen may still turn off.
        SetThreadExecutionState(0x80000001);
        try
        {
            Directory.CreateDirectory(folder);
            new SetupPlan { folder = folder, started = true }.Save(setupFile);
            if (!Ready(folder))
                await Task.Run(() => FetchAll(folder, stop.Token));
            stop.Token.ThrowIfCancellationRequested();
            setupState = "checking";
            SendSetup();
            Local.Close();
            Local.UseFolder(folder);
            await Local.Load(stop.Token);
            await Planner.Prime();
            stop.Token.ThrowIfCancellationRequested();
            File.WriteAllText(Path.Combine(Local.Root, "model-folder.txt"), folder);
            planner = new Planner(Local.Url, Local.Model, "");
            endpoint = Local.Url;
            model = Local.Model;
            secret = "";
            voices = speech.Voices();
            prefs.vision = true;
            if (British.Available)
                prefs.voice = British.Name;
            Save(prefs);
            File.Delete(setupFile);
            // The wake word listener picks up the new speech parts.
            if (listener != null)
            {
                listener.Dispose();
                listener = null;
            }
            resume = backoff = DateTime.MinValue;
            UpdateEar();
            SendPreferences();
            setupState = "ready";
            Diag.Write("Setup", "Finished in " + folder);
            if (!ui.IsVisible)
                tray.Balloon("Aster is ready", "The AI model is installed. Open Aster to try a first task.");
        }
        catch (Exception e)
        {
            if (stop.IsCancellationRequested)
                setupState = "paused";
            else
            {
                Diag.Error("Setup", e);
                setupState = "error";
                // The same amount that Continue asks for.
                var room = FolderTrouble(out need, out free);
                setupError = e is FetchException ? (room != null && e.Message.StartsWith("The disk is full") ? "The disk is full. " + room : e.Message) : setupPart == "" ? "The model did not start. " + e.GetBaseException().Message : e.GetBaseException().Message;
                if (!ui.IsVisible && !closing)
                    tray.Balloon("Setup stopped", setupError);
            }
        }
        finally
        {
            SetThreadExecutionState(0x80000000);
            setupStop = null;
            SendSetup();
        }
    }
    async Task FetchAll(string folder, CancellationToken ct)
    {
        long total = Catalog.All.Sum(p => p.size);
        var clock = Stopwatch.StartNew();
        long shown = -1000, markBytes = -1, markTime = 0;
        foreach (var p in Catalog.All)
        {
            ct.ThrowIfCancellationRequested();
            // Parts that are already there count from the start.
            var part = p;
            long done = total - Fetch.Needed(Catalog.All.Where(x => x != part), folder) - p.size;
            Action<string, long> show = (label, at) =>
            {
                long now = clock.ElapsedMilliseconds;
                if (now - shown < 250 && at < p.size)
                    return;
                shown = now;
                // Speed over the last few seconds.
                if (markBytes < 0 || now - markTime > 4000)
                {
                    if (markBytes >= 0 && done + at > markBytes)
                        setupSpeed = (done + at - markBytes) * 1000 / Math.Max(1, now - markTime);
                    markBytes = done + at;
                    markTime = now;
                }
                setupDone = done + at;
                setupPart = label;
                ui.Dispatcher.BeginInvoke(new Action(SendSetup));
            };
            if (!Fetch.Done(p, folder))
            {
                show(p.name, 0);
                await Fetch.Get(p, folder, at => show(at >= p.size ? p.name + " · checking" : p.name, at), ct);
            }
        }
        setupPart = "";
    }
}

// Finds, downloads and installs new versions from the project's GitHub releases. Nothing is installed without a click
// or a spoken request. The request to GitHub carries no information about the user or the PC.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

sealed class Release
{
    public string version, url, hash, notes;
    public long size;
}

static class Updates
{
    const string Api = "https://api.github.com/repos/xilostef/aster/releases/latest";
    const string Files = "https://github.com/xilostef/aster/releases/download/";
    static HttpClient Client(int seconds)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(seconds) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Aster/" + Build.Version);
        c.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        return c;
    }
    static Version Number(string v)
    {
        var n = v.Split('.').Select(int.Parse).Concat(new[] { 0, 0, 0 }).Take(4).ToArray();
        return new Version(n[0], n[1], n[2], n[3]);
    }
    public static bool Newer(string candidate, string current)
    {
        return Number(candidate) > Number(current);
    }
    // Accepts only this project's installer, with a size and a checksum to compare the download with.
    public static Release Parse(string json)
    {
        var d = new JavaScriptSerializer { MaxJsonLength = 8000000 }.Deserialize<Dictionary<string, object>>(json);
        object tag, assets, notes;
        if (d == null || !d.TryGetValue("tag_name", out tag) || !d.TryGetValue("assets", out assets) || !(assets is IEnumerable))
            return null;
        var m = Regex.Match(tag as string ?? "", @"^v?(\d{1,5}(?:\.\d{1,5}){1,3})$");
        if (!m.Success)
            return null;
        d.TryGetValue("body", out notes);
        var version = m.Groups[1].Value;
        foreach (var item in (IEnumerable)assets)
        {
            var a = item as Dictionary<string, object>;
            object name, url, digest, size;
            if (a == null || !a.TryGetValue("name", out name) || !a.TryGetValue("browser_download_url", out url) ||
                !a.TryGetValue("digest", out digest) || !a.TryGetValue("size", out size))
                continue;
            var hash = Regex.Match(digest as string ?? "", "^sha256:([0-9a-fA-F]{64})$");
            long bytes = Convert.ToInt64(size);
            if ((name as string) == "Aster-Setup-" + version + ".exe" && hash.Success && bytes > 100000 && bytes < 300000000 &&
                (url as string ?? "").StartsWith(Files, StringComparison.Ordinal))
                return new Release { version = version, url = (string)url, hash = hash.Groups[1].Value.ToLowerInvariant(),
                                     size = bytes, notes = Plain(notes as string) };
        }
        return null;
    }
    // Release notes are shown as text, never as HTML.
    static string Plain(string s)
    {
        s = (s ?? "").Replace("\r", "");
        int cut = s.IndexOf("**Install**", StringComparison.Ordinal);
        if (cut >= 0)
            s = s.Substring(0, cut);
        s = Regex.Replace(s, @"\[([^\]]*)\]\([^)]*\)", "$1");
        s = Regex.Replace(s, @"(?m)^#+\s*", "");
        s = Regex.Replace(s, @"(?m)^[-*] ", "• ").Replace("**", "").Replace("`", "").Trim();
        return s.Length > 3000 ? s.Substring(0, 3000) + "…" : s;
    }
    public static async Task<Release> Latest()
    {
        using (var c = Client(20)) using (var r = await c.GetAsync(Api))
        {
            if ((int)r.StatusCode == 403 || (int)r.StatusCode == 429)
                throw new Exception("GitHub is limiting requests right now. Try again in an hour.");
            if (!r.IsSuccessStatusCode)
                throw new Exception("GitHub answered with error " + (int)r.StatusCode + ". Try again later.");
            var release = Parse(await r.Content.ReadAsStringAsync());
            if (release == null)
                throw new Exception("The latest release has no installer Aster can check.");
            return release;
        }
    }
    public static bool Matches(string file, Release r)
    {
        using (var sha = SHA256.Create()) using (var s = File.OpenRead(file)) return s.Length == r.size &&
            BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant() == r.hash;
    }
    public static async Task<string> Download(Release r, Action<int> progress, CancellationToken ct)
    {
        var folder = Path.Combine(Path.GetTempPath(), "Aster-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "Aster-Setup-" + r.version + ".exe");
        using (var c = Client(600)) using (var response = await c.GetAsync(r.url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            using (var from = await response.Content.ReadAsStreamAsync()) using (var to = File.Create(file))
            {
                var buffer = new byte[81920];
                long done = 0;
                int n, shown = -1;
                while ((n = await from.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                {
                    done += n;
                    if (done > r.size)
                        break;
                    await to.WriteAsync(buffer, 0, n, ct);
                    int percent = (int)(done * 100 / r.size);
                    if (percent != shown)
                        progress(shown = percent);
                }
            }
        }
        if (await Task.Run(() => Matches(file, r)))
            return file;
        File.Delete(file);
        throw new Exception("The download does not match the published checksum, so it was deleted. Try again.");
    }
    public static bool Development
    {
        get {
            return File.Exists(Path.Combine(Local.Root, "src", "App.cs")) || !File.Exists(Path.Combine(Local.Root, "Setup.exe"));
        }
    }
    // The installed Setup.exe runs from a temporary folder, waits for Aster to close, installs, and starts Aster again.
    public static void Launch(string installer)
    {
        var helper = Path.Combine(Path.GetDirectoryName(installer), "Aster-Updater.exe");
        File.Copy(Path.Combine(Local.Root, "Setup.exe"), helper, true);
        var usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Aster");
        var target = Local.Root.TrimEnd('\\');
        Process.Start(new ProcessStartInfo(helper, "--quiet --update \"" + installer + "\" --wait " + Process.GetCurrentProcess().Id +
                                                       " --target \"" + target + "\"" +
                                                       (string.Equals(usual, target, StringComparison.OrdinalIgnoreCase) ? "" : " --no-register")) {
            UseShellExecute = false, WorkingDirectory = Path.GetTempPath()
        });
    }
    public static void Clean()
    {
        foreach (var folder in Directory.GetDirectories(Path.GetTempPath(), "Aster-update-*"))
            try
            {
                if (Regex.IsMatch(Path.GetFileName(folder), "^Aster-update-[0-9a-f]{32}$"))
                    Directory.Delete(folder, true);
            }
            catch
            {
            }
    }
}

partial class Aster
{
    Release update;
    string updateState = "idle", updateText = "";
    int updatePercent;
    DateTime updateChecked = DateTime.MinValue;
    bool updating;
    public string updateOutcome;
    void EmitUpdate(string state = null, string text = "")
    {
        if (state != null)
        {
            updateState = state;
            updateText = text;
        }
        Emit("update", new { state = updateState, text = updateText, percent = updatePercent, current = Build.Version,
                             version = update == null ? "" : update.version, notes = update == null ? "" : update.notes });
    }
    void WatchUpdates()
    {
        if (updateOutcome != null)
        {
            Emit("toast", updateOutcome == "--updated"
                              ? new { text = "Aster is now version " + Build.Version + ".", kind = "ok" }
                              : new { text = "The update could not be installed. The previous version was kept.", kind = "error" });
            Diag.Write("Update", updateOutcome.TrimStart('-') + " · now " + Build.Version);
            updateOutcome = null;
        }
        EmitUpdate();
        if (workflow != null || watching != null)
            return;
        watching = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        watching.Tick += async (o, e) =>
        {
            watching.Interval = TimeSpan.FromMinutes(30);
            if (closing || !prefs.updates || updating || job != null || DateTime.Now - updateChecked < TimeSpan.FromHours(24))
                return;
            var known = update == null ? "" : update.version;
            await CheckUpdate(true);
            if (update != null && update.version != known)
                tray.Balloon("Aster " + update.version + " is available", "Open Aster to see what is new and update.");
        };
        watching.Start();
        Task.Run(() => Updates.Clean());
    }
    DispatcherTimer watching;
    async Task<string> CheckUpdate(bool quiet)
    {
        if (updating)
            return "An update is already being downloaded.";
        string said;
        try
        {
            if (!quiet)
                EmitUpdate("checking");
            var latest = await Updates.Latest();
            updateChecked = DateTime.Now;
            update = Updates.Newer(latest.version, Build.Version) ? latest : null;
            EmitUpdate(update != null ? "available" : "latest");
            said = update != null ? "Aster " + update.version + " is available. Say install the update when you are ready."
                                  : "Aster " + Build.Version + " is the latest version.";
            Diag.Write("Update", "Checked · latest " + latest.version);
        }
        catch (Exception e)
        {
            var why = e is OperationCanceledException || e is HttpRequestException ? "GitHub could not be reached. Check your internet connection."
                                                                                   : e.GetBaseException().Message;
            Diag.Write("Update", "Check failed: " + e.GetBaseException().Message);
            // A failed background check is not worth a message. The next one may work.
            if (!quiet)
                EmitUpdate("error", why);
            else if (updateChecked == DateTime.MinValue)
                updateChecked = DateTime.Now.AddHours(-22);
            said = why;
        }
        return said;
    }
    async Task InstallUpdate(CancellationToken ct, bool fromTask = false)
    {
        if (updating)
            return;
        if (Updates.Development)
            throw new Exception("This copy runs from a source folder. Update it with git, or install Aster from the release page.");
        if (update == null)
            await CheckUpdate(false);
        if (update == null)
            throw new Exception(updateState == "error" ? updateText : "Aster " + Build.Version + " is the latest version.");
        updating = true;
        try
        {
            updatePercent = 0;
            EmitUpdate("downloading");
            var file = await Updates.Download(update, p => ui.Dispatcher.BeginInvoke(new Action(() =>
                                                                                             {
                                                                                                 updatePercent = p;
                                                                                                 EmitUpdate();
                                                                                             })), ct);
            ct.ThrowIfCancellationRequested();
            // A task that started meanwhile finishes first.
            while (!fromTask && job != null)
                await Task.Delay(500);
            if (closing)
                return;
            Diag.Write("Update", "Installing " + update.version);
            EmitUpdate("installing");
            Updates.Launch(file);
            quitting = true;
            ui.Close();
        }
        catch (Exception e)
        {
            EmitUpdate(ct.IsCancellationRequested ? "available" : "error", e.GetBaseException().Message);
            throw;
        }
        finally
        {
            updating = false;
        }
    }
}

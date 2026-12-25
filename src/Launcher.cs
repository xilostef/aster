// Finds and starts installed apps the way Windows Search does: Start menu shortcuts, packaged (Store) apps and
// a few built-in tools, matched by name. Then waits for the app's window and brings it to the front.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

class LaunchApp
{
    public string name, target;
    public bool system;
    // "a new Notepad": start another window even when one is open.
    public bool fresh;
}

// Windows blocks input from a normal app into a window that runs as administrator (UIPI).
static class Elevation
{
    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("kernel32")]
    static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32")]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32")]
    static extern bool GetTokenInformation(IntPtr token, int cls, out int value, int size, out int returned);
    static bool? self;
    static bool ProcessElevated(int pid)
    {
        IntPtr process = OpenProcess(0x1000, false, pid), token;
        if (process == IntPtr.Zero)
            return false;
        try
        {
            if (!OpenProcessToken(process, 8, out token))
                return false;
            int value, size;
            bool ok = GetTokenInformation(token, 20, out value, 4, out size);
            CloseHandle(token);
            return ok && value != 0;
        }
        finally
        {
            CloseHandle(process);
        }
    }
    public static bool Self
    {
        get
        {
            if (self == null)
                self = ProcessElevated(Process.GetCurrentProcess().Id);
            return self.Value;
        }
    }
    // True when the window runs as administrator and Aster does not, so clicks and keys would be dropped.
    public static bool Blocked(IntPtr window)
    {
        if (window == IntPtr.Zero || Self)
            return false;
        int pid;
        GetWindowThreadProcessId(window, out pid);
        return pid != 0 && ProcessElevated(pid);
    }
}

static class Launcher
{
    // Built-in tools that are not always in the Start menu, and common spoken names.
    static readonly Dictionary<string, string> aliases = new Dictionary<string, string> {
        { "task manager", "taskmgr.exe" }, { "taskmgr", "taskmgr.exe" },
        { "settings", "ms-settings:" }, { "windows settings", "ms-settings:" },
        { "bluetooth settings", "ms-settings:bluetooth" }, { "display settings", "ms-settings:display" },
        { "sound settings", "ms-settings:sound" }, { "wifi settings", "ms-settings:network-wifi" },
        { "network settings", "ms-settings:network" }, { "windows update", "ms-settings:windowsupdate" },
        { "apps and features", "ms-settings:appsfeatures" }, { "installed apps", "ms-settings:appsfeatures" },
        { "control panel", "control.exe" }, { "file explorer", "explorer.exe" }, { "explorer", "explorer.exe" },
        { "files", "explorer.exe" }, { "this pc", "explorer.exe" }, { "my computer", "explorer.exe" },
        { "calculator", "calc.exe" }, { "calc", "calc.exe" }, { "notepad", "notepad.exe" }, { "paint", "mspaint.exe" },
        { "device manager", "devmgmt.msc" },
        { "disk management", "diskmgmt.msc" }, { "event viewer", "eventvwr.msc" }, { "services", "services.msc" },
        { "resource monitor", "resmon.exe" }, { "system information", "msinfo32.exe" },
        { "character map", "charmap.exe" }, { "on-screen keyboard", "osk.exe" }, { "magnifier", "magnify.exe" },
        { "command prompt", "cmd.exe" }, { "cmd", "cmd.exe" }, { "powershell", "powershell.exe" },
        { "terminal", "wt.exe" }, { "windows terminal", "wt.exe" }, { "registry editor", "regedit.exe" },
        { "regedit", "regedit.exe" }, { "downloads", "shell:Downloads" }, { "documents", "shell:Personal" },
        { "pictures", "shell:My Pictures" }, { "desktop folder", "shell:Desktop" },
        { "recycle bin", "shell:RecycleBinFolder" }
    };
    // Tools that can change the system or run commands. Launching them needs approval in automatic mode.
    static readonly Regex systemTools = new Regex(
        @"(?i)^(cmd|powershell|pwsh|wt|regedit|services|diskmgmt|devmgmt|gpedit|mmc|eventvwr)(\.exe|\.msc)?$|" +
        @"command prompt|powershell|terminal|registry|disk management|device manager|^services$");
    static List<LaunchApp> index;
    static Task building;
    static readonly object gate = new object();

    public static Task Warm()
    {
        lock (gate)
            return building ?? (building = Task.Run(() => Build()));
    }

    static string Clean(string s)
    {
        s = (s ?? "").ToLowerInvariant().Replace("&", "and").Replace("’", "'");
        s = Regex.Replace(s, @"[™®©]", "");
        s = Regex.Replace(s, @"^(the|my)\s+", "");
        s = Regex.Replace(s, @"\s+(app|application|program|window)$", "");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    static void Build()
    {
        var list = new List<LaunchApp>();
        var watch = Stopwatch.StartNew();
        try
        {
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic folder = ((dynamic)shell).NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string name = item.Name, path = item.Path;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(path))
                    list.Add(new LaunchApp { name = name, target = "shell:AppsFolder\\" + path });
            }
        }
        catch (Exception e)
        {
            Diag.Write("Launcher", "Apps folder unavailable: " + e.Message);
        }
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                                     Environment.GetFolderPath(Environment.SpecialFolder.Programs) })
            try
            {
                foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileNameWithoutExtension(lnk);
                    if (Regex.IsMatch(name, @"(?i)uninstall|readme|help|documentation|website|release notes"))
                        continue;
                    if (!list.Any(a => string.Equals(a.name, name, StringComparison.OrdinalIgnoreCase)))
                        list.Add(new LaunchApp { name = name, target = lnk });
                }
            }
            catch
            {
            }
        foreach (var a in list)
            a.system = systemTools.IsMatch(Clean(a.name));
        lock (gate)
            index = list;
        Diag.Write("Launcher", list.Count + " apps indexed in " + watch.ElapsedMilliseconds + " ms");
    }

    // Exact names win, then a name that starts with the request, then all words present. Anything looser
    // returns null so the request goes to the vision model instead of opening the wrong app.
    public static LaunchApp Find(string request, bool exactOnly = false)
    {
        var m = Regex.Match((request ?? "").Trim(), @"^(?:an? )?(?:(?<new>new|another|fresh|blank|empty) )?(?<app>.+?)(?<unit> (?:tab|document|file|page))?$", RegexOptions.IgnoreCase);
        // "New Outlook" can be the real name of an app, so the full request goes first.
        var direct = Named(request, exactOnly || m.Groups["new"].Success);
        if (direct != null || !m.Success || m.Groups["app"].Value == (request ?? "").Trim() || (m.Groups["unit"].Success && !m.Groups["new"].Success))
            return direct;
        var app = Named(m.Groups["app"].Value, exactOnly);
        return app == null ? null : new LaunchApp { name = app.name, target = app.target, system = app.system, fresh = m.Groups["new"].Success };
    }
    static LaunchApp Named(string request, bool exactOnly)
    {
        var want = Clean(request);
        if (want.Length < 2)
            return null;
        string alias;
        // "ms paint" and "microsoft paint" are Paint.
        var plain = Regex.Replace(want, "^(ms|microsoft) ", "");
        if (plain != want && aliases.ContainsKey(plain))
            want = plain;
        if (aliases.TryGetValue(want, out alias))
            return new LaunchApp { name = Title(want), target = alias, system = systemTools.IsMatch(want) };
        Warm().Wait(5000);
        List<LaunchApp> apps;
        lock (gate)
            apps = index ?? new List<LaunchApp>();
        var exact = apps.FirstOrDefault(a => Clean(a.name) == want);
        if (exact != null || exactOnly)
            return exact;
        var prefix = apps.Where(a => Clean(a.name).StartsWith(want + " ")).OrderBy(a => a.name.Length).FirstOrDefault();
        if (prefix != null)
            return prefix;
        var words = want.Split(' ');
        if (words.Length <= 4)
        {
            var all = apps.Where(a => words.All(w => Regex.IsMatch(Clean(a.name), @"\b" + Regex.Escape(w) + @"\b")))
                          .OrderBy(a => a.name.Length)
                          .FirstOrDefault();
            if (all != null)
                return all;
        }
        return null;
    }

    static string Title(string s)
    {
        return string.Join(" ", s.Split(' ').Select(w => w.Length > 0 ? char.ToUpper(w[0]) + w.Substring(1) : w));
    }

    [DllImport("user32")]
    static extern bool EnumWindows(EnumProc proc, IntPtr data);
    delegate bool EnumProc(IntPtr h, IntPtr data);
    [DllImport("user32")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")]
    static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32")]
    static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32")]
    static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")]
    static extern bool BringWindowToTop(IntPtr h);

    public static List<KeyValuePair<IntPtr, string>> Windows()
    {
        var found = new List<KeyValuePair<IntPtr, string>>();
        EnumWindows((h, d) =>
        {
            if (IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero)
            {
                var sb = new StringBuilder(256);
                GetWindowTextW(h, sb, 256);
                if (sb.Length > 0)
                    found.Add(new KeyValuePair<IntPtr, string>(h, sb.ToString()));
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // Starts the app and returns its window title once one appears, or null if no new window showed up.
    public static async Task<string> Open(LaunchApp app, CancellationToken ct)
    {
        var before = new HashSet<IntPtr>(Windows().Select(w => w.Key));
        var words = Clean(app.name).Split(' ').Where(w => w.Length > 2).ToArray();
        // An app that is already open is brought forward instead of starting a second copy.
        var existing = Windows().FirstOrDefault(w => Matches(w.Value, app, words));
        // Paint always gets a new window, so a picture that is already open is never drawn over.
        if (existing.Key != IntPtr.Zero && app.target != "mspaint.exe" && !app.fresh && !app.target.StartsWith("shell:") && !app.target.StartsWith("ms-"))
        {
            Front(existing.Key);
            return existing.Value;
        }
        var target = app.target;
        if (target.StartsWith("shell:AppsFolder\\") || target.StartsWith("shell:"))
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = true });
        else
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        var watch = Stopwatch.StartNew();
        // Windows Settings has one window only. If it is open already, the new page appears there and no window follows.
        bool reuses = existing.Key != IntPtr.Zero && app.target.StartsWith("ms-");
        KeyValuePair<IntPtr, string> any = default(KeyValuePair<IntPtr, string>);
        while (watch.ElapsedMilliseconds < (app.fresh ? 5000 : 9000))
        {
            await Task.Delay(150, ct);
            var fresh = Windows().Where(w => !before.Contains(w.Key)).ToList();
            var named = fresh.FirstOrDefault(w => Matches(w.Value, app, words));
            if (named.Key != IntPtr.Zero)
            {
                Front(named.Key);
                return named.Value;
            }
            if (reuses && watch.ElapsedMilliseconds > (Desktop.GetForegroundWindow() == existing.Key ? 400 : 1500))
                break;
            if (any.Key == IntPtr.Zero && fresh.Count > 0)
                any = fresh[0];
            if (any.Key != IntPtr.Zero && watch.ElapsedMilliseconds > 2500)
            {
                Front(any.Key);
                return any.Value;
            }
        }
        // Some apps reuse an existing window (Settings, Explorer).
        existing = Windows().FirstOrDefault(w => Matches(w.Value, app, words));
        if (existing.Key != IntPtr.Zero)
        {
            Front(existing.Key);
            return existing.Value;
        }
        return null;
    }

    static bool Matches(string title, LaunchApp app, string[] words)
    {
        var t = title.ToLowerInvariant();
        if (app.target == "ms-settings:" || app.target.StartsWith("ms-settings:"))
            return t == "settings";
        return words.Length > 0 && words.All(w => t.Contains(w));
    }

    static void Front(IntPtr h)
    {
        if (IsIconic(h))
            ShowWindow(h, 9);
        BringWindowToTop(h);
        SetForegroundWindow(h);
    }
}

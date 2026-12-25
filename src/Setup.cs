// Per-user installer for Aster. No administrator rights, no services.
//   Setup.exe                      install from the folder Setup.exe is in to %LOCALAPPDATA%\Programs\Aster
//   Setup.exe --target <dir>       install somewhere else
//   Setup.exe --no-register        copy files only: no Start menu entry or Apps & features entry
//   Setup.exe --quiet              no dialogs
//   Setup.exe --update <installer> --wait <pid>   used by Aster: waits, installs, restores on failure, starts Aster
//   Setup.exe --uninstall          remove the installed app (models and other folders it points to are kept)
// Models are never copied. The installed app reads model-folder.txt and reuses the existing Local folder.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Aster setup")]

static class Setup
{
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Aster";
    static bool quiet;
    static readonly string[] AppFiles = {
        "Aster.exe", "AsterCore.dll", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Wpf.dll",
        "WebView2Loader.dll", "NAudio.Core.dll", "NAudio.WinMM.dll", "NAudio-LICENSE.txt", "README.md", "LICENSE", "Setup.exe"
    };
    static readonly string[] SourceFiles = { "voice.py", "ear.py" };
    static readonly string[] Preferences = {
        "preferences.json", "commands.json", "microphone.txt", "control.txt", "wake-off.txt", "reminders.json", "setup.json", "memory.json", "memory.damaged.json"
    };

    [STAThread]
    static int Main(string[] args)
    {
        quiet = args.Contains("--quiet");
        try
        {
            var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "Programs", "Aster");
            int t = Array.IndexOf(args, "--target");
            if (t >= 0 && t + 1 < args.Length)
                target = Path.GetFullPath(args[t + 1]);
            int u = Array.IndexOf(args, "--update");
            if (u >= 0 && u + 1 < args.Length)
                return Update(args[u + 1], target, args);
            if (args.Contains("--uninstall"))
                return Uninstall(Path.GetDirectoryName(Application.ExecutablePath));
            var packed = Unpack();
            try
            {
                return Install(packed ?? Path.GetDirectoryName(Application.ExecutablePath), target,
                               !args.Contains("--no-register"));
            }
            finally
            {
                if (packed != null)
                    try
                    {
                        Directory.Delete(packed, true);
                    }
                    catch (IOException)
                    {
                    }
            }
        }
        catch (Exception e)
        {
            Tell("Aster setup failed: " + e.Message, MessageBoxIcon.Error);
            return 1;
        }
    }

    // The release installer carries the app files inside itself (tools\release.ps1). Names use / for folders.
    static string Unpack()
    {
        var self = System.Reflection.Assembly.GetExecutingAssembly();
        var names = self.GetManifestResourceNames().Where(n => n.StartsWith("app/")).ToArray();
        if (names.Length == 0)
            return null;
        var folder = Path.Combine(Path.GetTempPath(), "Aster-setup-" + Guid.NewGuid().ToString("N"));
        foreach (var name in names)
        {
            var to = Path.Combine(folder, name.Substring(4).Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            using (var from = self.GetManifestResourceStream(name)) using (var file = File.Create(to)) from.CopyTo(file);
        }
        return folder;
    }

    // Runs a copy of Setup from a temporary folder, so every installed file can be replaced. The files of the current
    // version are kept aside first and put back if the new installer fails for any reason.
    static int Update(string installer, string target, string[] args)
    {
        int w = Array.IndexOf(args, "--wait"), pid;
        if (w >= 0 && w + 1 < args.Length && int.TryParse(args[w + 1], out pid))
            try
            {
                Process.GetProcessById(pid).WaitForExit(60000);
            }
            catch (ArgumentException)
            {
            }
        for (int i = 0; i < 40 && Running(target); i++)
            System.Threading.Thread.Sleep(500);
        // Aster is still open, for example because it was started again. Nothing has been touched.
        if (Running(target))
            return 1;
        var keep = Path.Combine(Path.GetDirectoryName(installer), "previous");
        var files = AppFiles.Concat(SourceFiles.Select(f => Path.Combine("src", f)))
                        .Concat(new[] { @"WebView2-terms\LICENSE.txt", @"WebView2-terms\NOTICE.txt" })
                        .Where(f => File.Exists(Path.Combine(target, f))).ToArray();
        bool ok = false;
        try
        {
            foreach (var f in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(keep, f)));
                File.Copy(Path.Combine(target, f), Path.Combine(keep, f), true);
            }
            var run = Process.Start(new ProcessStartInfo(installer, "--quiet --target \"" + target + "\"" +
                                                                        (args.Contains("--no-register") ? " --no-register" : "")) {
                UseShellExecute = false
            });
            if (run.WaitForExit(180000))
                ok = run.ExitCode == 0;
            else
            {
                run.Kill();
                run.WaitForExit(5000);
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message);
        }
        if (!ok)
            foreach (var f in files.Where(f => File.Exists(Path.Combine(keep, f))))
                File.Copy(Path.Combine(keep, f), Path.Combine(target, f), true);
        Process.Start(new ProcessStartInfo(Path.Combine(target, "Aster.exe"), ok ? "--updated" : "--update-failed") {
            UseShellExecute = false, WorkingDirectory = target
        });
        return ok ? 0 : 1;
    }

    static void Tell(string text, MessageBoxIcon icon)
    {
        Console.WriteLine(text);
        if (!quiet)
            MessageBox.Show(text, "Aster setup", MessageBoxButtons.OK, icon);
    }

    static bool Running(string folder)
    {
        foreach (var p in Process.GetProcessesByName("Aster"))
            try
            {
                if (string.Equals(Path.GetDirectoryName(p.MainModule.FileName).TrimEnd('\\'), folder.TrimEnd('\\'),
                                  StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch
            {
            }
        return false;
    }

    static bool HasModels(string folder)
    {
        // The model of versions 1.0 to 1.4, or the one of version 2.0.
        return File.Exists(Path.Combine(folder, "vision.gguf")) || File.Exists(Path.Combine(folder, "Qwen4-35B-A3B-UD-IQ3_XXS-00001-of-00002.gguf"));
    }

    // The model folder: one named next to Setup.exe, one the source copy points to, or one an earlier install used.
    static string FindModels(string source, string target)
    {
        foreach (var folder in new[] { source, target })
        {
            var pointer = Path.Combine(folder, "model-folder.txt");
            if (File.Exists(pointer))
            {
                var path = File.ReadAllText(pointer).Trim();
                if (HasModels(path))
                    return path;
            }
            var local = Path.Combine(folder, "Local");
            if (HasModels(local))
                return Resolve(local);
        }
        return null;
    }

    // A junction would break if the source folder is deleted, so store the real path behind it.
    static string Resolve(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c dir /al \"" + info.Parent.FullName + "\"") {
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
                });
                var listing = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                foreach (var line in listing.Split('\n'))
                {
                    int open = line.IndexOf(" " + info.Name + " ["), close = line.LastIndexOf(']');
                    if (line.Contains("<JUNCTION>") && open >= 0 && close > open)
                        return line.Substring(open + info.Name.Length + 3, close - open - info.Name.Length - 3);
                }
            }
        }
        catch
        {
        }
        return Path.GetFullPath(path);
    }

    static int Install(string source, string target, bool register)
    {
        if (!File.Exists(Path.Combine(source, "Aster.exe")))
            throw new FileNotFoundException("Aster.exe is not next to Setup.exe.");
        if (string.Equals(Path.GetFullPath(source).TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Setup is already running from the install folder.");
        if (Running(target))
            throw new InvalidOperationException("Quit Aster from its tray icon first, then run setup again.");
        Directory.CreateDirectory(Path.Combine(target, "src"));
        foreach (var name in AppFiles)
        {
            var from = Path.Combine(source, name);
            if (File.Exists(from))
                File.Copy(from, Path.Combine(target, name), true);
            else if (name != "README.md" && name != "LICENSE" && name != "NAudio-LICENSE.txt")
                throw new FileNotFoundException("Missing " + name + " in the setup folder.");
        }
        foreach (var name in SourceFiles)
        {
            var from = File.Exists(Path.Combine(source, "src", name)) ? Path.Combine(source, "src", name)
                                                                        : Path.Combine(source, name);
            if (File.Exists(from))
                File.Copy(from, Path.Combine(target, "src", name), true);
        }
        // Aster downloads its models itself since 1.3.
        File.Delete(Path.Combine(target, "src", "Restore-Local.ps1"));
        if (Directory.Exists(Path.Combine(source, "WebView2-terms")))
        {
            Directory.CreateDirectory(Path.Combine(target, "WebView2-terms"));
            foreach (var f in Directory.GetFiles(Path.Combine(source, "WebView2-terms")))
                File.Copy(f, Path.Combine(target, "WebView2-terms", Path.GetFileName(f)), true);
        }
        var models = FindModels(source, target);
        if (models != null)
            File.WriteAllText(Path.Combine(target, "model-folder.txt"), models);
        // Keep the microphone, wake and approval preferences of the copy being replaced. Existing ones win.
        var previous = models != null ? Path.GetDirectoryName(models.TrimEnd('\\')) : null;
        foreach (var folder in new[] { source, previous })
        {
            if (folder == null || !Directory.Exists(folder))
                continue;
            foreach (var name in Preferences)
            {
                var from = Path.Combine(folder, name);
                var to = Path.Combine(target, name);
                if (File.Exists(from) && !File.Exists(to))
                    File.Copy(from, to);
            }
        }
        if (register)
            Register(target);
        var note = "Aster is installed in " + target + ".";
        note += models != null ? "\n\nIt uses the existing models in " + models + ". Nothing was copied or downloaded."
                               : "\n\nOpen Aster to set up its AI model.";
        Tell(note, MessageBoxIcon.Information);
        if (register && !quiet)
            Process.Start(Path.Combine(target, "Aster.exe"));
        return 0;
    }

    static string Shortcut
    {
        get
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Aster.lnk");
        }
    }

    static void Register(string target)
    {
        var exe = Path.Combine(target, "Aster.exe");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(Shortcut);
        link.TargetPath = exe;
        link.WorkingDirectory = target;
        link.IconLocation = exe + ",0";
        link.Description = "Local desktop assistant";
        link.Save();
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", "Aster");
            key.SetValue("DisplayIcon", exe);
            key.SetValue("Publisher", "Aster");
            key.SetValue("DisplayVersion", Build.Version);
            key.SetValue("InstallLocation", target);
            key.SetValue("UninstallString", "\"" + Path.Combine(target, "Setup.exe") + "\" --uninstall");
            key.SetValue("QuietUninstallString", "\"" + Path.Combine(target, "Setup.exe") + "\" --uninstall --quiet");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            long kb = Directory.GetFiles(target, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1024;
            key.SetValue("EstimatedSize", (int)kb, RegistryValueKind.DWord);
        }
    }

    static string Space(string folder)
    {
        try
        {
            return "about " + Math.Max(1, Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1000000000) + " GB";
        }
        catch (Exception)
        {
            return "its space";
        }
    }
    static int Uninstall(string folder)
    {
        if (!File.Exists(Path.Combine(folder, "Aster.exe")))
            throw new InvalidOperationException("Run the uninstaller from the installed Aster folder.");
        var pointer = Path.Combine(folder, "model-folder.txt");
        var models = File.Exists(pointer) ? File.ReadAllText(pointer).Trim() : "";
        if (!quiet && MessageBox.Show("Remove Aster from " + folder + "?\n\nThe AI model is kept" +
                                          (models == "" ? "." : " in\n" + models + "\n\nDelete that folder yourself to free " + Space(models) + "."),
                                      "Aster setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return 2;
        if (Running(folder))
            throw new InvalidOperationException("Quit Aster from its tray icon first.");
        using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            if (run != null && ((run.GetValue("Aster") as string) ?? "").IndexOf(folder, StringComparison.OrdinalIgnoreCase) >= 0)
                run.DeleteValue("Aster", false);
        using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
            if (key != null && string.Equals(((key.GetValue("InstallLocation") as string) ?? "").TrimEnd('\\'),
                                             folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                key.Close();
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
                if (File.Exists(Shortcut))
                    File.Delete(Shortcut);
            }
        // Only files setup put there and files Aster creates. A Local folder inside is left alone.
        foreach (var name in AppFiles.Concat(Preferences).Concat(new[] { "model-folder.txt" }))
            if (name != "Setup.exe")
                TryDelete(Path.Combine(folder, name));
        foreach (var sub in new[] { "src", "logs", ".webview", "WebView2-terms" })
            try
            {
                if (Directory.Exists(Path.Combine(folder, sub)))
                    Directory.Delete(Path.Combine(folder, sub), true);
            }
            catch
            {
            }
        // Setup.exe cannot delete itself while running.
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del /q \"" +
                                                          Path.Combine(folder, "Setup.exe") + "\" & rd \"" + folder + "\"") {
            CreateNoWindow = true, UseShellExecute = false
        });
        Tell("Aster was removed.", MessageBoxIcon.Information);
        return 0;
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }
}

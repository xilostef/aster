using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Operational log only. Goals, typed text, transcripts and screenshots are never written here.
static class Diag
{
    static readonly object gate = new object();
    public static readonly string Folder = Path.Combine(Local.Root, "logs");
    static readonly string file = Path.Combine(Folder, "aster.log");
    static readonly string marker = Path.Combine(Folder, "crash.txt");
    public static readonly DateTime Started = DateTime.Now;
    const long Limit = 2 * 1024 * 1024;
    public static void Write(string area, string message)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Folder);
                var info = new FileInfo(file);
                if (info.Exists && info.Length > Limit)
                {
                    for (int i = 3; i >= 1; i--)
                    {
                        var older = Path.Combine(Folder, "aster." + i + ".log");
                        var newer = i == 1 ? file : Path.Combine(Folder, "aster." + (i - 1) + ".log");
                        if (i == 3 && File.Exists(older))
                            File.Delete(older);
                        if (File.Exists(newer))
                            File.Move(newer, older);
                    }
                }
                File.AppendAllText(file,
                                   DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + area.PadRight(9) + "  " +
                                       (message ?? "").Replace("\r", " ").Replace("\n", " | ") + "\r\n",
                                   Encoding.UTF8);
            }
        }
        catch
        {
        }
    }
    public static void Error(string area, Exception e)
    {
        Write(area, e.GetType().Name + ": " + e.GetBaseException().Message + " | " + Trim(e.StackTrace, 1500));
    }
    static string Trim(string s, int n)
    {
        s = s ?? "";
        return s.Length <= n ? s : s.Substring(0, n);
    }
    // A crash marker lets the next launch explain what happened.
    public static void MarkCrash(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(marker, DateTime.Now.ToString("u") + "\r\n" + e);
        }
        catch
        {
        }
    }
    public static string TakeCrash()
    {
        try
        {
            if (!File.Exists(marker))
                return null;
            var text = File.ReadAllText(marker);
            File.Delete(marker);
            return text;
        }
        catch
        {
            return null;
        }
    }
    public static object Usage()
    {
        var self = Process.GetCurrentProcess();
        long serverMemory = Local.ServerMemory();
        string gpu = "";
        try
        {
            var p = Process.Start(new ProcessStartInfo("nvidia-smi",
                                                       "--query-gpu=name,memory.used,memory.total,utilization.gpu " +
                                                           "--format=csv,noheader,nounits") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            });
            if (p.WaitForExit(2500))
            {
                var parts = p.StandardOutput.ReadToEnd().Split(',');
                if (parts.Length >= 4)
                    gpu = parts[1].Trim() + " / " + parts[2].Trim() + " MB VRAM · " + parts[3].Trim() + "% load";
            }
            else
                p.Kill();
        }
        catch
        {
        }
        return new { app = (self.WorkingSet64 >> 20) + " MB",
                     cpu = Math.Round(self.TotalProcessorTime.TotalSeconds, 1) + " s CPU since start",
                     server = serverMemory > 0 ? (serverMemory >> 20) + " MB RAM" : "Not running",
                     model = Local.Status,
                     gpu = gpu == "" ? "Unavailable" : gpu,
                     voice = Ear.Status,
                     latency = Steps.Summary(),
                     logs = Folder };
    }
}

// Rolling latency figures for the diagnostics panel.
static class Steps
{
    static readonly object gate = new object();
    static double think, total;
    static int count;
    public static void Add(double thinkMs, double stepMs)
    {
        lock (gate)
        {
            count++;
            think += (thinkMs - think) / Math.Min(count, 20);
            total += (stepMs - total) / Math.Min(count, 20);
        }
    }
    public static string Summary()
    {
        lock (gate) return count == 0 ? "No screen steps yet"
                                      : Math.Round(think / 1000, 2) + " s model · " + Math.Round(total / 1000, 2) +
                                            " s per step (" + count + " steps)";
    }
}

// Child processes join a job that Windows closes with Aster, even after a crash.
static class Jobs
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObject(IntPtr a, string name);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr job, int type, ref Extended info, int size);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [StructLayout(LayoutKind.Sequential)]
    struct Basic
    {
        public long a, b;
        public uint flags;
        public UIntPtr c, d;
        public uint e;
        public UIntPtr f;
        public uint g, h;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Counters
    {
        public ulong a, b, c, d, e, f;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Extended
    {
        public Basic basic;
        public Counters io;
        public UIntPtr process, job, peakProcess, peakJob;
    }
    // One job per child. Processes started through the Store Python alias already sit in another job
    // hierarchy, so a single shared job cannot hold them together with whisper-server or llama-server.
    static readonly System.Collections.Generic.List<IntPtr> jobs = new System.Collections.Generic.List<IntPtr>();
    public static void Adopt(Process p)
    {
        try
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            var info = new Extended();
            info.basic.flags = 0x2000;
            if (!SetInformationJobObject(job, 9, ref info, Marshal.SizeOf(typeof(Extended))))
                Diag.Write("Jobs", "Limit failed " + Marshal.GetLastWin32Error());
            if (!AssignProcessToJobObject(job, p.Handle))
                Diag.Write("Jobs", "Assign failed " + Marshal.GetLastWin32Error() + " for " + p.ProcessName);
            lock (jobs) jobs.Add(job);
        }
        catch (Exception e)
        {
            Diag.Error("Jobs", e);
        }
    }
}

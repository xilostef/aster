using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

// The NVIDIA graphics card, and whether the model fits on it.
sealed class Card
{
    // First Windows driver with CUDA 12.4, which the model engine is built for.
    static readonly Version oldest = new Version(551, 61);
    public string name;
    public int memory;
    public Version driver;
    // Lines of "name, memory in MB, driver version". The card with the most memory counts.
    public static Card Parse(string csv)
    {
        return (csv ?? "").Split('\n').Select(line => line.Split(',').Select(p => p.Trim()).ToArray()).Select(p =>
        {
            int memory;
            Version driver;
            return p.Length == 3 && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out memory) && Version.TryParse(p[2], out driver)
                       ? new Card { name = p[0], memory = memory, driver = driver }
                       : null;
        }).Where(c => c != null).OrderByDescending(c => c.memory).FirstOrDefault();
    }
    // Null without an NVIDIA card. Can take a few seconds, so keep it off the window's thread.
    public static Card Read()
    {
        try
        {
            using (var p = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=name,memory.total,driver_version --format=csv,noheader,nounits") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            }))
            {
                var text = p.StandardOutput.ReadToEndAsync();
                if (p.WaitForExit(2500) && text.Wait(500))
                    return Parse(text.Result);
                p.Kill();
            }
        }
        catch (Exception e)
        {
            Diag.Write("Setup", "Graphics card not read: " + e.GetBaseException().Message);
        }
        return null;
    }
    // Cards report a little less than their label, for example 8188 MB for 8 GB.
    public bool Fits
    {
        get {
            return memory >= Catalog.Model.memory * .95;
        }
    }
    public string Problem()
    {
        if (!Fits)
            return "Screen tasks need an NVIDIA card with " + Catalog.Model.memory / 1000 + " GB of memory. This one has " + Math.Round(memory / 1024.0) + " GB.";
        if (driver < oldest)
            return "The graphics driver is too old (" + driver + "). Install " + oldest + " or newer from nvidia.com/drivers, then come back.";
        return null;
    }
}

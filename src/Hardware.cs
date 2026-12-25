using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

// The NVIDIA graphics card and the memory of this PC, and how the model is split between them.
sealed class Hardware
{
    // First Windows driver with CUDA 12.4, which the model engine is built for.
    static readonly Version oldest = new Version(551, 61);
    // "ram" is what Windows can use. Both are in MB, as nvidia-smi and Windows count them (1024 KB each).
    public string name;
    public int memory, ram;
    public Version driver;
    // Lines of "name, memory in MB, driver version". The card with the most memory counts. Null without an NVIDIA card.
    public static Hardware Parse(string csv, int ram)
    {
        return (csv ?? "").Split('\n').Select(line => line.Split(',').Select(p => p.Trim()).ToArray()).Select(p =>
        {
            int memory;
            Version driver;
            return p.Length == 3 && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out memory) && Version.TryParse(p[2], out driver)
                       ? new Hardware { name = p[0], memory = memory, ram = ram, driver = driver }
                       : null;
        }).Where(c => c != null).OrderByDescending(c => c.memory).FirstOrDefault();
    }
    // Can take a few seconds, so keep it off the window's thread.
    public static Hardware Read()
    {
        return Parse(Ask("name,memory.total,driver_version"), Butler.Ram());
    }
    static string Ask(string what)
    {
        try
        {
            using (var p = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=" + what + " --format=csv,noheader,nounits") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            }))
            {
                var text = p.StandardOutput.ReadToEndAsync();
                if (p.WaitForExit(2500) && text.Wait(500))
                    return text.Result;
                p.Kill();
            }
        }
        catch (Exception e)
        {
            Diag.Write("Setup", "Graphics card not read: " + e.GetBaseException().Message);
        }
        return null;
    }
    // Free memory of the largest card in MB, or -1 when it cannot be read. ASTER_FREE lets a development copy play a
    // smaller card.
    public static int FreeCard()
    {
        int free;
        if (int.TryParse(Environment.GetEnvironmentVariable("ASTER_FREE"), out free) && free > 0)
            return free;
        return Free(Ask("memory.total,memory.free"));
    }
    internal static int Free(string csv)
    {
        int n;
        var card = (csv ?? "").Split('\n').Select(line => line.Split(',').Select(p => int.TryParse(p.Trim(), out n) ? n : -1).ToArray())
                       .Where(p => p.Length == 2 && p[0] > 0 && p[1] >= 0).OrderByDescending(p => p[0]).FirstOrDefault();
        return card == null ? -1 : card[1];
    }
    // Cards and Windows report a little less than the label, for example 8188 MB for 8 GB.
    static bool Enough(int have, int gigabytes)
    {
        return have >= gigabytes * 1024 * .9;
    }
    // With a small card more of the model has to stay in RAM.
    int NeedsRam
    {
        get {
            return Enough(memory, 24) ? 24 : 32;
        }
    }
    public bool Fits
    {
        get {
            return Enough(memory, Catalog.Model.memory) && Enough(ram, NeedsRam);
        }
    }
    public string Problem()
    {
        if (!Enough(memory, Catalog.Model.memory))
            return "Screen tasks need an NVIDIA card with at least " + Catalog.Model.memory + " GB of memory. This one has " + Size(memory) + ".";
        if (!Enough(ram, NeedsRam))
            return "With this graphics card, screen tasks need " + NeedsRam + " GB of RAM. This PC has " + Size(ram) + ".";
        if (driver < oldest)
            return "The graphics driver is too old (" + driver + "). Install " + oldest + " or newer from nvidia.com/drivers, then come back.";
        return null;
    }
    public static string Size(int megabytes)
    {
        return Math.Round(megabytes / 1024.0) + " GB";
    }
    // The best case, measured on a fast PC with part of the model in RAM (docs/model-test.md).
    public string Pace
    {
        get {
            return Enough(memory, 24) ? "About 1 second per step" : "From about " + (Enough(memory, 16) ? 2 : Enough(memory, 12) ? 3 : 4) + " seconds per step";
        }
    }
    // The speech recogniser needs room on the card too. It often starts after the model.
    public static int Left(int free, bool speechToCome)
    {
        return free < 0 || !speechToCome ? free : Math.Max(0, free - 1250);
    }
    // How many of the model's 40 expert layers stay in RAM, so that the rest fits into the free memory of the card.
    public const int AllLayers = 40;
    public static int Uses(int layers)
    {
        var card = Catalog.Model.card;
        int step = layers / 8;
        return step + 1 >= card.Length ? card[card.Length - 1] : card[step] - (card[step] - card[step + 1]) * (layers % 8) / 8;
    }
    public static int Layers(int free, VisionModel model = null)
    {
        if (free < 0 || (model ?? Catalog.Model).card.Length == 1)
            return 0;
        int layers = 0;
        while (layers < AllLayers && Uses(layers) + Spare > free)
            layers++;
        return layers;
    }
    // For windows and videos that need card memory after the model has started.
    const int Spare = 700;
}

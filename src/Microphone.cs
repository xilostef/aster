using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using NAudio.Wave;

// The Windows default and the selected device feed both recognition modes.
sealed class Microphone : Stream
{
    public const string Default = "Windows default";
    public static readonly string Pref = Path.Combine(Local.Root, "microphone.txt");
    public static string Selected = File.Exists(Pref) ? File.ReadAllText(Pref) : Default;
    public static List<string> Devices()
    {
        var names = new List<string> { Default };
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            string raw = WaveInEvent.GetCapabilities(i).ProductName;
            if (raw.Contains("(") && !raw.Contains(")"))
                raw = raw.TrimEnd() + ")";
            string name = raw;
            int duplicate = 1;
            while (names.Contains(name))
                name = raw + " (" + (++duplicate) + ")";
            names.Add(name);
        }
        return names;
    }
    public static Microphone Attach(SpeechRecognitionEngine engine)
    {
        if (Selected == Default)
        {
            engine.SetInputToDefaultAudioDevice();
            return null;
        }
        int index = Devices().IndexOf(Selected) - 1;
        if (index < 0)
            throw new IOException("Selected mic disconnected. Choose a microphone in Settings.");
        var mic = new Microphone();
        try
        {
            mic.device = new WaveInEvent { DeviceNumber = index, WaveFormat = new WaveFormat(16000, 16, 1),
                                           BufferMilliseconds = 40 };
            mic.device.DataAvailable += (s, e) =>
            {
                lock (mic.buffer)
                {
                    for (int i = 0; i < e.BytesRecorded; i++)
                        mic.buffer.Enqueue(e.Buffer[i]);
                    while (mic.buffer.Count > 64000)
                        mic.buffer.Dequeue();
                    Monitor.PulseAll(mic.buffer);
                }
            };
            mic.device.RecordingStopped += (s, e) => mic.End();
            mic.device.StartRecording();
            engine.SetInputToAudioStream(
                mic, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            return mic;
        }
        catch
        {
            mic.Dispose();
            throw;
        }
    }
    WaveInEvent device;
    readonly Queue<byte> buffer = new Queue<byte>();
    bool ended;
    long position;
    void End()
    {
        lock (buffer)
        {
            ended = true;
            Monitor.PulseAll(buffer);
        }
    }
    public override int Read(byte[] data, int offset, int count)
    {
        lock (buffer)
        {
            while (!ended && buffer.Count < count && count <= 64000)
                Monitor.Wait(buffer, 100);
            int n = Math.Min(count, buffer.Count);
            for (int i = 0; i < n; i++)
                data[offset + i] = buffer.Dequeue();
            position += n;
            return n;
        }
    }
    protected override void Dispose(bool disposing)
    {
        End();
        if (disposing && device != null)
        {
            var d = device;
            device = null;
            d.Dispose();
        }
        base.Dispose(disposing);
    }
    public override long Position
    {
        get {
            return position;
        }
        set {
            position = value;
        }
    }
    public override bool CanSeek
    {
        get {
            return false;
        }
    }
    public override bool CanRead
    {
        get {
            return true;
        }
    }
    public override bool CanWrite
    {
        get {
            return false;
        }
    }
    public override long Length
    {
        get {
            return long.MaxValue;
        }
    }
    public override void Flush()
    {
    }
    public override long Seek(long o, SeekOrigin origin)
    {
        return position = origin == SeekOrigin.Begin ? o : origin == SeekOrigin.Current ? position + o : position;
    }
    public override void SetLength(long n)
    {
        throw new NotSupportedException();
    }
    public override void Write(byte[] b, int o, int n)
    {
        throw new NotSupportedException();
    }
}

// Live input level for the settings page, so a microphone choice can be checked before saving.
sealed class Meter : IDisposable
{
    WaveInEvent device;
    public Meter(string name, Action<double> level)
    {
        int index = name == Microphone.Default ? -1 : Microphone.Devices().IndexOf(name) - 1;
        if (name != Microphone.Default && index < 0)
            throw new IOException("That microphone is disconnected. Refresh the list.");
        device = new WaveInEvent { DeviceNumber = index, WaveFormat = new WaveFormat(16000, 16, 1),
                                   BufferMilliseconds = 60 };
        device.DataAvailable += (s, e) =>
        {
            int n = e.BytesRecorded / 2;
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                double v = BitConverter.ToInt16(e.Buffer, i * 2) / 32768.0;
                sum += v * v;
            }
            level(Math.Sqrt(sum / Math.Max(1, n)));
        };
        device.StartRecording();
    }
    public void Dispose()
    {
        if (device == null)
            return;
        try
        {
            device.StopRecording();
        }
        catch
        {
        }
        device.Dispose();
        device = null;
    }
}

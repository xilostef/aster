using System;
using System.Linq;
using System.IO;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
class Speech
{
    public SpeechSynthesizer speaker;
    // SoundPlayer cannot be interrupted: stopping it blocks the caller until the sentence ends.
    NAudio.Wave.WaveOutEvent player;
    async Task Play(Stream wav)
    {
        using (wav) using (var reader = new NAudio.Wave.WaveFileReader(wav)) using (
            var output = new NAudio.Wave.WaveOutEvent { DesiredLatency = 150 })
        {
            var ended = new TaskCompletionSource<bool>();
            output.PlaybackStopped += (o, e) => ended.TrySetResult(true);
            output.Init(reader);
            player = output;
            output.Play();
            await Task.WhenAny(ended.Task, Task.Delay(reader.TotalTime + TimeSpan.FromSeconds(2)));
            if (player == output)
                player = null;
        }
    }
    int version;
    public string[] Voices()
    {
        string[] modern = new string[0];
        try
        {
            modern = Modern();
        }
        catch
        {
        }
        return (British.Available ? new[] { British.Name } : new string[0]).Concat(modern).Concat(Classic()).ToArray();
    }
    string[] Modern()
    {
        return Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.OrderByDescending(v => v.Language == "en-GB")
            .ThenByDescending(v => v.Language.StartsWith("en"))
            .ThenByDescending(v => v.Gender.ToString() == "Male")
            .Select(v => v.Language + " · " + v.DisplayName)
            .ToArray();
    }
    string[] Classic()
    {
        try
        {
            speaker = new SpeechSynthesizer();
            return speaker.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v => v.VoiceInfo)
                .OrderByDescending(v => v.Culture.Name == "en-GB")
                .ThenByDescending(v => v.Gender == VoiceGender.Male)
                .Select(v => v.Name)
                .ToArray();
        }
        catch
        {
            return new string[0];
        }
    }
    public void Quiet()
    {
        version++;
        try
        {
            if (player != null)
            {
                var playing = player;
                player = null;
                playing.Stop();
            }
            if (speaker != null)
                speaker.SpeakAsyncCancelAll();
        }
        catch
        {
        }
    }
    public async Task Say(string name, string text)
    {
        Quiet();
        int id = version;
        text = text.Substring(0, Math.Min(550, text.Length));
        if (name == British.Name)
        {
            var audio = await Task.Run(() => British.Render(text));
            if (id != version)
            {
                audio.Dispose();
                return;
            }
            await Play(audio);
            return;
        }
        if (!name.Contains(" · "))
        {
            speaker.SelectVoice(name);
            speaker.Rate = -1;
            speaker.SpeakAsync(text);
            return;
        }
        using (var synth = new Windows.Media.SpeechSynthesis.SpeechSynthesizer())
        {
            synth.Voice = Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.First(
                v => v.Language + " · " + v.DisplayName == name);
            using (var stream =
                       await System.WindowsRuntimeSystemExtensions.AsTask(synth.SynthesizeTextToStreamAsync(text)))
            {
                if (id != version)
                    return;
                var wav = new MemoryStream();
                stream.AsStreamForRead().CopyTo(wav);
                wav.Position = 0;
                await Play(wav);
            }
        }
    }
    // Plays the listening tone without blocking capture.
    public static void Cue()
    {
        try
        {
            var ms = new MemoryStream(Tone());
            var player = new System.Media.SoundPlayer(ms);
            player.Play();
        }
        catch
        {
        }
    }
    static void Chime()
    {
        using (var ms = new MemoryStream(Tone()))
        using (var ping = new System.Media.SoundPlayer(ms)) ping.PlaySync();
    }
    static byte[] Tone()
    {
        using (var ms = new MemoryStream())
        {
            var b = new BinaryWriter(ms);
            b.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            b.Write(36 + 6400);
            b.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            b.Write(16);
            b.Write((short)1);
            b.Write((short)1);
            b.Write(16000);
            b.Write(32000);
            b.Write((short)2);
            b.Write((short)16);
            b.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            b.Write(6400);
            for (int i = 0; i < 3200; i++)
            {
                double t = i / 16000.0;
                b.Write((short)(2600 * Math.Sin(Math.PI * i / 3200) * Math.Sin(2 * Math.PI * (580 * t + 750 * t * t))));
            }
            b.Flush();
            return ms.ToArray();
        }
    }
    public static string Recognize(Stream wave, CancellationToken ct, bool cue = false)
    {
        var info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(
            i => i.Culture.TwoLetterISOLanguageName == "en");
        if (info == null)
            throw new Exception("Install Windows English desktop speech recognition or use typed input.");
        using (var engine =
                   new SpeechRecognitionEngine(info)) using (var mic = wave == null ? Microphone.Attach(engine) : null)
        {
            var grammar = new GrammarBuilder { Culture = info.Culture };
            grammar.Append(new Choices("open notepad", "open calculator", "open paint", "open file explorer",
                                       "scroll down", "scroll up", "click here", "what time is it", "stop", "cancel",
                                       "press enter", "press escape", "press tab"));
            engine.LoadGrammar(new Grammar(grammar));
            engine.LoadGrammar(new DictationGrammar());
            if (wave != null)
                engine.SetInputToWaveStream(wave);
            engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(850);
            engine.BabbleTimeout = TimeSpan.FromSeconds(12);
            var done = new TaskCompletionSource<RecognitionResult>();
            engine.RecognizeCompleted += (o, e) =>
            {
                if (e.Error != null)
                    done.TrySetException(e.Error);
                else if (e.Cancelled)
                    done.TrySetCanceled();
                else
                    done.TrySetResult(e.Result);
            };
            ct.ThrowIfCancellationRequested();
            if (cue)
                try
                {
                    Chime();
                }
                catch
                {
                }
            ct.ThrowIfCancellationRequested();
            engine.RecognizeAsync(RecognizeMode.Single);
            using (ct.Register(() =>
                               {
                                   try
                                   {
                                       engine.RecognizeAsyncCancel();
                                   }
                                   catch
                                   {
                                   }
                               }))
            {
                var r = done.Task.GetAwaiter().GetResult();
                ct.ThrowIfCancellationRequested();
                if (r == null || r.Confidence < .38)
                    throw new Exception("I couldn't hear that clearly. Try again or type your request.");
                return r.Text;
            }
        }
    }
}

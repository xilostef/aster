using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

// Developer tool that compares how well the model picks a control with and without the list of button names.
// It works on saved screens and never sends input.
static class Practice
{
    // ASTER_WIDTH tries another picture width.
    static int Wide(Planner planner)
    {
        int width;
        return int.TryParse(Environment.GetEnvironmentVariable("ASTER_WIDTH"), out width) && width > 0 ? width : planner.Width;
    }
    public sealed class Saved
    {
        public string goal { get; set; }
        public string[] right { get; set; }
        public string[][] marks { get; set; }
        // Only for --answers: what happened before, and true to leave the list of controls out.
        public string history { get; set; }
        public bool plain { get; set; }
        public bool show { get; set; }
    }
    // Aster.exe --look <file without extension> "<goal>=><right control>[;<also right>]" saves the screen and the active window's controls.
    public static int Look(string file, string task)
    {
        var parts = task.Split(new[] { "=>" }, StringSplitOptions.None);
        using (var f = new Frame())
        {
            Marks.All(f.window);
            Thread.Sleep(600);
            var marks = Marks.All(f.window);
            f.image.Save(file + ".png");
            File.WriteAllText(file + ".json", new JavaScriptSerializer().Serialize(new Saved {
                goal = parts[0], right = parts[1].Split(';'),
                marks = marks.Select(m => new[] { m.name, m.role, m.state, m.box.X + "", m.box.Y + "", m.box.Width + "", m.box.Height + "" }).ToArray()
            }));
            return marks.Count;
        }
    }
    // Aster.exe --decide <folder> <rounds> asks the model for one step per saved screen and writes decide.log.
    public static int Decide(string folder, int rounds)
    {
        using (var log = new StreamWriter(Path.Combine(folder, "decide.log")) { AutoFlush = true })
            try
            {
                Local.Load(CancellationToken.None).GetAwaiter().GetResult();
                var planner = new Planner(Local.Url, Local.Model, "");
                // With memories.txt every goal carries those facts, to see whether memory makes the model aim worse.
                var facts = Path.Combine(folder, "memories.txt");
                if (File.Exists(facts))
                    planner.Manner = Recall.Note(File.ReadAllLines(facts));
                foreach (var list in new[] { false, true })
                {
                    int good = 0, all = 0;
                    double ms = 0;
                    for (int round = 1; round <= rounds; round++)
                        foreach (var path in Directory.GetFiles(folder, "*.json").OrderBy(p => p))
                        {
                            var saved = new JavaScriptSerializer().Deserialize<Saved>(File.ReadAllText(path));
                            var marks = Read(saved);
                            var right = marks.Where(m => saved.right.Contains(m.name)).ToArray();
                            var watch = Stopwatch.StartNew();
                            string said;
                            bool hit = false;
                            using (var f = new Frame(new Bitmap(Path.ChangeExtension(path, ".png"))))
                                try
                                {
                                    var s = planner.NextLocal(f, list ? marks : new List<Mark>(), saved.goal, "Observation 2. 1 actions sent.\nRecent events, oldest first:\n1. Opened the window. Changed.",
                                                              CancellationToken.None, Wide(planner), watch).GetAwaiter().GetResult();
                                    hit = s.op == "click" && right.Any(m => m.box.Contains(s.x, s.y));
                                    said = s.op + (s.mark > 0 ? " listed" : "") + " " + s.target + " " + s.x + "," + s.y + " " + s.arg + " " + s.risk;
                                }
                                catch (Exception e)
                                {
                                    said = "error " + e.GetBaseException().Message;
                                }
                            ms += watch.ElapsedMilliseconds;
                            all++;
                            good += hit ? 1 : 0;
                            log.WriteLine((hit ? "ok   " : "MISS ") + (list ? "list " : "plain ") + Path.GetFileNameWithoutExtension(path) + " " + watch.ElapsedMilliseconds + " ms: " + said.Replace('\n', ' ') +
                                          (right.Length == 0 ? " (right control not in the list)" : ""));
                        }
                    log.WriteLine("== " + (list ? "with list" : "without list") + ": " + good + " of " + all + ", " + Math.Round(ms / Math.Max(1, all)) + " ms each");
                }
                return 0;
            }
            catch (Exception e)
            {
                log.WriteLine("failed: " + e);
                return 1;
            }
            finally
            {
                Local.Close();
            }
    }
    // Aster.exe --answers <folder> <name part> asks for one step on every saved screen whose name contains that part (or * for all)
    // and writes answers.json: the action with its place in screen pixels, the thought and the time. Nothing is clicked.
    public static int Answers(string folder, string part)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 64000000 };
        var said = new Dictionary<string, object>();
        try
        {
            Local.Load(CancellationToken.None).GetAwaiter().GetResult();
            Planner.Prime().GetAwaiter().GetResult();
            var planner = new Planner(Local.Url, Local.Model, "");
            foreach (var path in Directory.GetFiles(folder, "*.png").OrderBy(p => p))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (part != "*" && !name.Contains(part))
                    continue;
                var saved = json.Deserialize<Saved>(File.ReadAllText(Path.ChangeExtension(path, ".json")));
                var watch = Stopwatch.StartNew();
                planner.Pointing = saved.show;
                using (var f = new Frame(new Bitmap(path)))
                    try
                    {
                        // With ASTER_AHEAD=1 the screen is read before the goal is known, as while the user talks.
                        Ahead early = null;
                        long reading = 0;
                        if (Environment.GetEnvironmentVariable("ASTER_AHEAD") == "1")
                        {
                            var before = Stopwatch.StartNew();
                            early = new Ahead { frame = f, marks = saved.plain ? new List<Mark>() : Read(saved), picture = Planner.Pack(f, Wide(planner)).GetAwaiter().GetResult(), width = Wide(planner), ready = System.Threading.Tasks.Task.FromResult(0) };
                            planner.Foresee(early, CancellationToken.None).GetAwaiter().GetResult();
                            reading = before.ElapsedMilliseconds;
                        }
                        watch.Restart();
                        var s = (early != null ? planner.NextLocal(f, saved.goal, saved.history, CancellationToken.None, Wide(planner), early)
                                               : planner.NextLocal(f, saved.plain ? new List<Mark>() : Read(saved), saved.goal, saved.history, CancellationToken.None, Wide(planner), watch)).GetAwaiter().GetResult();
                        said[name] = new { reading, steps = new[] { s }.Concat(s.then).Select(x => new { x.op, x.target, x.mark, x.x, x.y, x.arg, x.risk, x.shape, spot = new[] { x.spot.X, x.spot.Y, x.spot.Width, x.spot.Height }, strokes = x.strokes == null ? null : x.strokes.Select(l => l.Select(q => new[] { q.X, q.Y })) }), s.thought, s.memo, ms = watch.ElapsedMilliseconds, planner.Timing };
                    }
                    catch (Exception e)
                    {
                        said[name] = new { error = e.GetBaseException().Message, ms = watch.ElapsedMilliseconds };
                    }
                File.WriteAllText(Path.Combine(folder, "answers.json"), json.Serialize(said));
            }
            return 0;
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(folder, "answers.json"), json.Serialize(new { failed = e.ToString() }));
            return 1;
        }
        finally
        {
            Local.Close();
        }
    }
    // Aster.exe --hear <folder> <name part> plays recorded sentences at the speed of speech and writes hear.json: what was
    // understood, and how much silence ended it. A sentence in two files, x-0.wav and x-1.wav, gets a pause in between.
    public static int Hear(string folder, string part)
    {
        var json = new JavaScriptSerializer();
        var said = new Dictionary<string, object>();
        try
        {
            Local.Load(CancellationToken.None).GetAwaiter().GetResult();
            Planner.Prime().GetAwaiter().GetResult();
            Whisper.Warm().GetAwaiter().GetResult();
            var names = Directory.GetFiles(folder, "*-0.wav").Where(f => Path.GetFileName(f).Contains(part)).OrderBy(f => f).ToArray();
            System.Threading.Tasks.Parallel.ForEach(names, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, file =>
            {
                using (var sound = new MemoryStream())
                {
                    Action<double> pause = seconds => sound.Write(new byte[(int)(seconds * Ear.Rate) * 2], 0, (int)(seconds * Ear.Rate) * 2);
                    pause(.5);
                    // Between half a second and 1.2 seconds, different for every sentence and always the same for one.
                    double between = .5 + Path.GetFileName(file).Sum(c => (int)c) % 8 / 10.0;
                    for (int i = 0;; i++)
                    {
                        var next = file.Substring(0, file.Length - 5) + i + ".wav";
                        if (!File.Exists(next))
                            break;
                        if (i > 0)
                            pause(between);
                        using (var wav = File.OpenRead(next))
                        {
                            var pcm = Trim(Ear.Resample(wav));
                            sound.Write(pcm, 0, pcm.Length);
                        }
                    }
                    pause(1.7);
                    var name = Path.GetFileName(file).Replace("-0.wav", "");
                    using (var ear = new Ear(new MemoryStream(sound.ToArray())) { Pace = 80 })
                    {
                        var heard = ear.Listen(CancellationToken.None, 5).Result;
                        lock (said)
                            said[name] = new { text = heard == null ? null : heard.text ?? Whisper.Transcribe(heard.pcm, CancellationToken.None).Result, ready = heard != null && heard.text != null,
                                               waited = heard == null ? 0 : heard.waited, sense = heard == null ? "" : heard.sense.ToString(), pause = between };
                    }
                }
            });
            File.WriteAllText(Path.Combine(folder, "hear.json"), json.Serialize(said));
            return 0;
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(folder, "hear.json"), json.Serialize(new { failed = e.ToString() }));
            return 1;
        }
        finally
        {
            Whisper.Close();
            Local.Close();
        }
    }
    // Speech programs add silence at both ends.
    static byte[] Trim(byte[] pcm)
    {
        const int step = 640;
        Func<int, bool> loud = at => Enumerable.Range(0, step / 2).Average(i => Math.Abs((int)BitConverter.ToInt16(pcm, at + 2 * i))) > 90;
        int from = 0, to = pcm.Length / step * step;
        while (from + step < to && !loud(from))
            from += step;
        while (to - step > from && !loud(to - step))
            to -= step;
        return pcm.Skip(from).Take(to - from).ToArray();
    }
    static List<Mark> Read(Saved saved)
    {
        return Marks.Cut(Marks.Clean(saved.marks.Select(m => new Mark { name = m[0], role = m[1], state = m[2],
                                                              box = new Rectangle(int.Parse(m[3]), int.Parse(m[4]), int.Parse(m[5]), int.Parse(m[6])) }).ToList(),
                           new Rectangle(0, 0, 9999, 9999)), Marks.Most);
    }
    // Aster.exe --ask <folder> <rounds> puts the lines of questions.txt to the model, in both manners, and writes ask.log.
    // A line sees the answers before it, as in the app. An empty line starts over.
    // The screen is the first one saved there with --look, and nothing is clicked.
    public static int Ask(string folder, int rounds)
    {
        using (var log = new StreamWriter(Path.Combine(folder, "ask.log")) { AutoFlush = true })
            try
            {
                Local.Load(CancellationToken.None).GetAwaiter().GetResult();
                var planner = new Planner(Local.Url, Local.Model, "");
                var screen = Directory.GetFiles(folder, "*.json").OrderBy(p => p).First();
                var marks = Read(new JavaScriptSerializer().Deserialize<Saved>(File.ReadAllText(screen)));
                // Optional facts, one per line, matched to each question as in the app.
                var recall = new Recall(null);
                var facts = Path.Combine(folder, "memories.txt");
                foreach (var fact in File.Exists(facts) ? File.ReadAllLines(facts) : new string[0])
                    recall.Add(fact);
                foreach (var jarvis in new[] { false, true })
                    for (int round = 1; round <= rounds; round++)
                    {
                        log.WriteLine("== " + (jarvis ? "Jarvis" : "Aster") + ", round " + round);
                        var past = new List<string[]>();
                        foreach (var line in File.ReadAllLines(Path.Combine(folder, "questions.txt")))
                        {
                            if (line.Trim() == "")
                            {
                                past.Clear();
                                log.WriteLine();
                                continue;
                            }
                            var memory = new TaskMemory { Before = TaskMemory.Earlier(past) };
                            memory.Observe();
                            string said;
                            using (var f = new Frame(new Bitmap(Path.ChangeExtension(screen, ".png"))))
                                try
                                {
                                    planner.Manner = (jarvis ? Butler.Manner : "") + Butler.Facts(line, past.Count > 0 ? past[past.Count - 1][0] : "", true) + Recall.Note(recall.Match(line));
                                    var s = planner.NextLocal(f, marks, line, memory.Context, CancellationToken.None, Wide(planner),
                                                              Stopwatch.StartNew()).GetAwaiter().GetResult();
                                    said = s.op + ": " + s.arg;
                                    if (s.op == "done")
                                        past.Add(new[] { line, jarvis ? Butler.Sir(s.arg) : s.arg });
                                    if (past.Count > 3)
                                        past.RemoveAt(0);
                                }
                                catch (Exception e)
                                {
                                    said = "error " + e.GetBaseException().Message;
                                }
                            log.WriteLine(line + "\n    " + said.Replace('\n', ' '));
                        }
                    }
                return 0;
            }
            catch (Exception e)
            {
                log.WriteLine("failed: " + e);
                return 1;
            }
            finally
            {
                Local.Close();
            }
    }
}

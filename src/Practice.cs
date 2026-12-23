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
    public sealed class Saved
    {
        public string goal { get; set; }
        public string[] right { get; set; }
        public string[][] marks { get; set; }
    }
    // Aster.exe --look <file without extension> "<goal>=><right control>[;<also right>]" saves the screen and the active window's controls.
    public static int Look(string file, string task)
    {
        var parts = task.Split(new[] { "=>" }, StringSplitOptions.None);
        using (var f = new Frame())
        {
            Marks.Read(f.window);
            Thread.Sleep(600);
            var marks = Marks.Read(f.window);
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
                foreach (var list in new[] { false, true })
                {
                    int good = 0, all = 0;
                    double ms = 0;
                    for (int round = 1; round <= rounds; round++)
                        foreach (var path in Directory.GetFiles(folder, "*.json").OrderBy(p => p))
                        {
                            var saved = new JavaScriptSerializer().Deserialize<Saved>(File.ReadAllText(path));
                            var marks = saved.marks.Select(m => new Mark { name = m[0], role = m[1], state = m[2],
                                                                           box = new Rectangle(int.Parse(m[3]), int.Parse(m[4]), int.Parse(m[5]), int.Parse(m[6])) }).ToList();
                            marks = Marks.Clean(marks, new Rectangle(0, 0, 9999, 9999));
                            var right = marks.Where(m => saved.right.Contains(m.name)).ToArray();
                            var watch = Stopwatch.StartNew();
                            string said;
                            bool hit = false;
                            using (var f = new Frame(new Bitmap(Path.ChangeExtension(path, ".png"))))
                                try
                                {
                                    var s = planner.NextLocal(f, list ? marks : new List<Mark>(), saved.goal, "Observation 2. 1 actions sent.\nRecent events, oldest first:\n1. Opened the window. Changed.",
                                                              CancellationToken.None, 1280, watch).GetAwaiter().GetResult();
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
}

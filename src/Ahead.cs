using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// The screen, read by the model while the user is still talking. Only the goal is missing then, and it comes last.
sealed class Ahead
{
    public Frame frame;
    public byte[] still;
    public List<Mark> marks;
    public string picture;
    public int width;
    // Done as soon as the picture and the controls are ready to be sent. The model may still be reading them.
    public Task ready;
    readonly CancellationTokenSource stop = new CancellationTokenSource();
    readonly DateTime begun = DateTime.Now;
    bool taken;
    public static Ahead Begin(Planner planner, int width)
    {
        // The small picture is taken first, so that a change in between is noticed too.
        var a = new Ahead { width = width, still = Frame.Quick() };
        if (a.still == null)
            return null;
        a.frame = new Frame();
        a.ready = a.Prepare(planner);
        a.ready.ContinueWith(t => { if (t.Exception != null) Diag.Write("Ahead", t.Exception.GetBaseException().Message); });
        return a;
    }
    async Task Prepare(Planner planner)
    {
        var pack = Planner.Pack(frame, width);
        marks = Planner.Listing ? await Marks.Quick(frame.window) : new List<Mark>();
        picture = await pack;
        var reading = Read(planner);
    }
    async Task Read(Planner planner)
    {
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await Local.Load(stop.Token);
            await planner.Foresee(this, stop.Token);
            Diag.Write("Ahead", "Screen read in " + watch.ElapsedMilliseconds + " ms");
        }
        catch (Exception e)
        {
            // Nothing is lost: the picture is then read with the question, as always.
            if (!stop.IsCancellationRequested)
                Diag.Write("Ahead", e.GetBaseException().Message);
        }
    }
    // The picture is still true: same window, and nothing but a caret or the clock has changed.
    public bool Fits(IntPtr window, byte[] now)
    {
        return !stop.IsCancellationRequested && window == frame.window && now != null && Frame.Difference(still, now, Frame.Beside(frame.area, frame.image.Size)) <= 7 && (DateTime.Now - begun).TotalSeconds < 30;
    }
    public Frame Take()
    {
        taken = true;
        return frame;
    }
    // The frame goes only after nobody packs it any more.
    public void Drop()
    {
        stop.Cancel();
        if (!taken)
            ready.ContinueWith(t => frame.Dispose());
        taken = true;
    }
}

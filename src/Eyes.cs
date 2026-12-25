using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

// The screen changed clearly while the model was still working on a picture of it.
sealed class ScreenChanged : Exception
{
    public readonly string Where;
    public ScreenChanged(string where) : base("The screen changed.")
    {
        Where = where;
    }
}

// Watches the screen with small pictures (about 20 ms each), so that Aster can start thinking at the first calm moment and
// still never uses an answer to a picture that is out of date.
static class Eyes
{
    // Tests replace this to play a screen.
    internal static Func<byte[]> Look = Frame.Quick;
    // Places of the 160×96 grid that may differ: few for "the same picture", more for "too different to go on". A caret, a
    // clock or a small spinner stays below the second one.
    const int Few = 7, Much = 60;
    static Task<byte[]> Now()
    {
        return Task.Run(Look);
    }
    // Waits until the screen stands still after an action, and returns whether it now differs from the screen before it.
    // Hover and press animations that fade back do not count. "slow" is for apps and pages that open.
    public static async Task<bool> Settle(byte[] before, int limit, CancellationToken ct, bool[] ignore = null, bool slow = false)
    {
        var watch = Stopwatch.StartNew();
        byte[] previous = null;
        bool moving = false;
        int calm = 0, enough = slow ? 2 : 1;
        await Task.Delay(50, ct);
        while (watch.ElapsedMilliseconds < limit)
        {
            var now = await Now();
            if (now == null || before == null)
            {
                await Task.Delay(450, ct);
                return true;
            }
            if (Frame.Difference(before, now, ignore) > Few)
                moving = true;
            if (previous == null || Frame.Difference(previous, now, ignore) > Few)
                calm = 0;
            else if (++calm >= enough && (moving || watch.ElapsedMilliseconds >= 450))
                break;
            previous = now;
            await Task.Delay(75, ct);
        }
        return previous == null || Frame.Difference(before, previous, ignore) > Few || (calm < enough && moving && watch.ElapsedMilliseconds >= limit);
    }
    // Waits until several looks in a row are the same, but not longer than the limit.
    public static async Task Calm(int looks, int limit, CancellationToken ct, bool[] ignore = null)
    {
        var watch = Stopwatch.StartNew();
        byte[] previous = null;
        for (int same = 0; same < looks && watch.ElapsedMilliseconds < limit;)
        {
            var now = await Now();
            same = now != null && previous != null && Frame.Difference(previous, now, ignore) <= Few ? same + 1 : 0;
            previous = now;
            await Task.Delay(75, ct);
        }
    }
    // Asks the model and keeps watching. "seen" is the screen that the question is about. A clear change that lasts for two
    // looks stops the question, and so does another window in front ("moved").
    public static async Task<T> Watch<T>(Func<CancellationToken, Task<T>> ask, byte[] seen, CancellationToken ct, bool[] ignore = null, Func<bool> moved = null)
    {
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            var answer = ask(stop.Token);
            for (int changed = 0; !ct.IsCancellationRequested;)
            {
                bool ready = answer.IsCompleted;
                if (ready && changed == 0)
                    break;
                if (!ready)
                    await Task.WhenAny(answer, Task.Delay(100));
                var now = await Now();
                changed = now != null && Frame.Difference(seen, now, ignore) > Much || moved != null && moved() ? changed + 1 : 0;
                if (changed < 2)
                    continue;
                stop.Cancel();
                try
                {
                    await answer;
                }
                catch (Exception)
                {
                }
                ct.ThrowIfCancellationRequested();
                throw new ScreenChanged(Frame.Where(seen, now, ignore));
            }
            return await answer;
        }
    }
}

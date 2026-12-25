using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Live test with a person: cards on the screen say what to say, and the real microphone listens.
//   @live            the test begins. Windows that are open now never get input, and F8 ends everything
//   @pretend         before @live: a synthetic voice reads the cards and nothing real is touched
//   @say text        waits until something was heard and Aster is done with it
//   @ask text        waits only until something was heard, so that the next card can interrupt
//   @quiet text      Aster should not react: waits eight seconds
//   @do text|N       something to do by hand, for at most N seconds or until the task is over
partial class Aster
{
    bool live, pretend, ended;
    int heardCount;
    HashSet<IntPtr> theirs;
    Window card;
    readonly TextBlock cardHead = new TextBlock { FontSize = 17, Foreground = new SolidColorBrush(Color.FromRgb(188, 171, 255)), HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
    readonly TextBlock cardText = new TextBlock { FontSize = 30, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
    void Card(string head, string text)
    {
        if (card == null)
        {
            var rows = new StackPanel();
            rows.Children.Add(cardHead);
            rows.Children.Add(cardText);
            card = Overlay.Make(new Border { Background = new SolidColorBrush(Color.FromArgb(246, 24, 21, 34)), BorderBrush = new SolidColorBrush(Color.FromRgb(191, 120, 255)), BorderThickness = new Thickness(2),
                                             CornerRadius = new CornerRadius(18), Padding = new Thickness(34, 18, 34, 22), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Center,
                                             VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 150), Child = rows });
        }
        cardHead.Text = head;
        cardText.Text = text;
        card.Show();
    }
    void HideCard()
    {
        if (card != null)
            card.Hide();
    }
    // Input is refused in windows that were open before the test.
    void Foreign(IntPtr window, string what)
    {
        if (theirs == null || !theirs.Contains(window))
            return;
        Note("INPUT REFUSED, not a window of the test: " + what);
        throw new InvalidOperationException("The test only uses its own windows.");
    }
    async Task<bool> Until(Func<bool> true_, double seconds)
    {
        var watch = Stopwatch.StartNew();
        while (!true_() && !ended && !closing && watch.Elapsed.TotalSeconds < seconds)
            await Task.Delay(50);
        return true_();
    }
    async Task Utter(string text)
    {
        if (!pretend)
            return;
        var pcm = await Task.Run(() => Checks.Voiced("Microsoft David Desktop", text));
        stage.Say(pcm);
    }
    // True when the line was one of the live test.
    async Task<bool> Script(string line)
    {
        if (line == "@pretend")
        {
            pretend = true;
            return true;
        }
        if (line == "@live")
        {
            for (int i = pretend ? 3 : 20; i > 0 && !ended; i--)
            {
                Card("Aster live test  ·  starts in " + i + " s  ·  F8 ends it at any time", "Read out the sentences that appear here. Until then your microphone is off.");
                await Task.Delay(1000);
            }
            if (ended)
                return true;
            theirs = new HashSet<IntPtr>(Launcher.Windows().Select(w => w.Key).Where(h => !Own(h)));
            if (pretend)
                stage = new Stage();
            live = true;
            hands = !pretend;
            Card("Getting ready", "One moment…");
            UpdateEar();
            await Whisper.Warm();
            await Local.Load(System.Threading.CancellationToken.None);
            await Task.Delay(1500);
            return true;
        }
        if (!live || !(line.StartsWith("@say ") || line.StartsWith("@ask ") || line.StartsWith("@quiet ") || line.StartsWith("@do ")))
            return false;
        var text = line.Substring(line.IndexOf(' ') + 1);
        Note(">> card: " + line);
        if (line.StartsWith("@do "))
        {
            var parts = text.Split('|');
            Card("Do this", parts[0]);
            await Until(() => job == null, pretend ? 4 : double.Parse(parts[1]));
            if (job != null)
                Stop();
            HideCard();
            await Task.Delay(1500);
            return true;
        }
        int before = heardCount;
        Card(line.StartsWith("@quiet ") ? "Say this. Aster should NOT react" : "Say", "“" + text + "”");
        await Utter(text);
        bool heard = await Until(() => heardCount > before, line.StartsWith("@quiet ") ? 9 : 25);
        HideCard();
        Note(heard ? "<< heard" : "<< nothing heard");
        if (line.StartsWith("@ask "))
            return true;
        await Until(() => job == null && !inSpeech, 60);
        if (job != null)
        {
            Note("Still running after a minute, stopped");
            Cancel();
        }
        await Task.Delay(1500);
        return true;
    }
}

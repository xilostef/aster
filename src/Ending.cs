using System;
using System.Linq;
using System.Text.RegularExpressions;

enum Sense { Finished, Unsure, Unfinished }
enum Order { None, Stop, Pause, Close }

// Whether a sentence sounds finished, judged from the words so far, so that Aster need not wait the same time after
// every sentence. Whisper puts a full stop behind half sentences too, so the last words count more than the punctuation.
static class Ending
{
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // Silence after the last word in frames of 80 ms: 0.4, 0.8 and 1.52 seconds.
    // 0.32 seconds did as well in the test, but its pauses begin at half a second. 0.4 leaves room for shorter ones.
    public static int Frames(Sense s)
    {
        return s == Sense.Finished ? 5 : s == Sense.Unsure ? 10 : 19;
    }
    // Hesitation, joining words, articles, and prepositions that nobody ends a request with.
    static readonly Regex open = new Regex(
        @"\b(?:u+[mh]+|e+r+m*|h+m+|and|or|but|so|then|because|if|when|while|that|which|than|like|the|a|an|my|your|his|her|their|our|this is|its|" +
        @"to|for|of|from|with|without|by|at|into|onto|about|between|as|called|named|is|are|was|i|i'm|i'd|i'll|we|please can you|can you|could you|" +
        @"want|need|let's|let me|every|some|any|no|wait|actually|sorry|instead of|rather|very|more|next to|in|inn|on|under|over|behind|inside|too|(?<!\b(?:the|an) )end)$", Loose);
    // "Turn it on", "zoom in" and "what is this for" do end that way.
    static readonly Regex closed = new Regex(
        @"\b(?:(?:turn|switch|put|leave|keep|move|carry|go|come|log|sign|zoom|plug|type|fill|hold)(?:\s+\S+){0,4}\s+(?:on|in|over)|(?:what|who|which|where)\b.*\s(?:for|to|from|with|about|in|on|at|is|are|was)|" +
        @"(?:what|who|where)(?:'s| is) (?:this|that|it) (?:for|from|about|called|named)|(?:one|some|any|like|do|want) more|i (?:want|need|like) (?:that|some)|like (?:this|that)|do that|stop that)$", Loose);
    // A verb that is still waiting for what it is about: "turn off", "search", "open".
    static readonly Regex bare = new Regex(
        @"^(?:please |now |then |and |can you |could you |would you |i want to |i'd like to )*(?:open|close|start|launch|find|search|look up|look for|turn on|turn off|turn up|turn down|turn|switch|switch on|" +
        @"switch off|set|send|write|draw|type|make|create|delete|remove|rename|move|copy|change|show|show me|tell me|give me|go|click|press|put|add|add up|play me|remind me|download|install|i|we|what|where|who|how|why|when|which)$", Loose);
    public static Sense Judge(string text)
    {
        text = (text ?? "").Trim();
        var plain = Regex.Replace(text, @"[^\p{L}\p{N}'’%+ ]+", " ").Replace('’', '\'').Trim();
        plain = Regex.Replace(plain, @"\s+", " ");
        if (plain == "")
            return Sense.Unsure;
        if (What(text) != Order.None || Butler.Continues(text))
            return Sense.Finished;
        if (Regex.IsMatch(text, @"(?:,|;|:|-|–|—|…|\.\.\.)$") || bare.IsMatch(plain) || (open.IsMatch(plain) && !closed.IsMatch(plain)))
            return Sense.Unfinished;
        // "If it is still open" needs a second half.
        if (Regex.IsMatch(plain, @"^(?:if|when|once|after|before|as soon as|while)\b", Loose) && !text.Contains(","))
            return Sense.Unfinished;
        if (dictated.IsMatch(text))
            return Sense.Unsure;
        return Regex.IsMatch(text, @"[.!?][""')]?$") ? Sense.Finished : Sense.Unsure;
    }
    // Nobody knows whether a dictated text is complete.
    static readonly Regex dictated = new Regex(@"^\W*(?:\w+\W+){0,3}(?:type|write down|dictate|note down|add a note|take a note|reply|answer with)\b", Loose);
    // The words and the model together: the words have a veto, and the model decides the rest. "sure" is how sure the model
    // is that nothing is missing, or null when it is not ready. Then Aster waits as long as it always did.
    public static Sense Decide(string text, double? sure)
    {
        var words = Judge(text);
        if (words == Sense.Unfinished || What(text) != Order.None || Butler.Continues(text))
            return words;
        if (sure == null || string.IsNullOrWhiteSpace(text))
            return Sense.Unsure;
        return sure < .1 ? Sense.Unfinished : sure > .8 && !dictated.IsMatch(text) ? Sense.Finished : Sense.Unsure;
    }
    // What the model is asked. Chosen on 150 recorded sentences and checked once on 120 others (docs/model-test.md).
    public const string Question = "A user speaks to a voice assistant for Windows. You get the words up to a short pause, written down by a speech recogniser. " +
        "It mishears words sometimes, and it puts full stops even in the middle of a sentence, so ignore the punctuation. Can the assistant act on these words as they are (yes)? " +
        "Or is the user in the middle of the sentence, so that words are missing at its end (no)? Short and general requests are fine as they are. " +
        "Missing is an object, a name, a number, a noun after an adjective, or whatever follows a joining word.\n" +
        "Open Spotify. = yes\nOpen the = no\nremove the second row = yes\nGo to the last. = no\nSearch for. = no\nSearch the web for red shoes. = yes\nTurn it off. = yes\n" +
        "Show my newest photos = yes\nWrite a letter and send. = no\nWrite a funny story. = yes\nPaint a dog. = yes\nSet the brightness. = no\n22 plus 9. = yes\n" +
        "Look for the file that has. = no\nChange to the blue theme. = yes\nPut the window. = no\nOpen the notes folder = yes";
    // Words that work at once, without the model.
    public static Order What(string text)
    {
        var t = Regex.Replace(Phrases.Strip(text ?? "").ToLowerInvariant().Replace('’', '\''), @"[^a-z' ]+", " ");
        t = Regex.Replace(t, @"\b(?:please|now|aster|jarvis|okay|ok|just|hey)\b", " ");
        t = Regex.Replace(t, @"\s+", " ").Trim();
        // "Stop, stop, stop" is one stop.
        t = Regex.Replace(t, @"\b(\w+)(?: \1)+\b", "$1");
        if (Regex.IsMatch(t, @"^(?:no )?(?:stop|stop it|stop that|stop everything|cancel|cancel that|cancel it|abort|stop talking|be quiet|quiet|shut up)$"))
            return Order.Stop;
        if (Regex.IsMatch(t, @"^(?:no )?(?:wait|wait a (?:second|sec|moment|minute)|pause|pause that|hold on|hang on|hold on a (?:second|sec|moment|minute)|one (?:second|sec|moment))$"))
            return Order.Pause;
        if (Regex.IsMatch(t, @"^(?:no )?(?:that's all|that is all|that'll be all|that will be all|that's it|nothing else|stop listening|goodbye|bye|bye bye|never mind|nevermind)(?: (?:thanks|thank you|for now))*$|^(?:thanks|thank you) that's all$"))
            return Order.Close;
        return Order.None;
    }
}

// Quick answers and window commands that need no vision model: sums, unit conversion, window control, screenshots.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

static class Handy
{
    const string Ask = @"^(?:(?:what(?:'s| is| are)|how much (?:is|are)|calculate|compute|work out|convert)\s+)?";
    static string Show(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v))
            return null;
        double size = Math.Abs(v);
        if (size >= 1e15 || (size > 0 && size < 1e-6))
            return v.ToString("0.######E+0", CultureInfo.InvariantCulture);
        int digits = size >= 1 ? Math.Max(0, Math.Min(6, 12 - (int)Math.Log10(size))) : 8;
        return Math.Round(v, digits).ToString("#,0.########", CultureInfo.InvariantCulture);
    }
    // Returns an answer for a pure sum, or null when anything else is in the sentence.
    public static string Calculate(string low)
    {
        var s = Regex.Replace(low, Ask, "");
        s = Regex.Replace(s, @"(?<=\d),(?=\d{3}(?!\d))", "");
        s = Regex.Replace(s, @"\b(?:(?:twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)(?:[- ](?:one|two|three|four|five|six|seven|eight|nine))?|zero|one|two|three|" +
                                 "four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen)\\b",
                          m => Butler.Number(m.Value).ToString(CultureInfo.InvariantCulture));
        s = Regex.Replace(s, @"\b(?:the )?square root of (\d+(?:\.\d+)?)", "($1^0.5)");
        s = Regex.Replace(s, @"\s*(?:percent|%) of\s*", "/100*");
        s = Regex.Replace(s, @"\bplus\b", "+");
        s = Regex.Replace(s, @"\bminus\b|[−–]", "-");
        s = Regex.Replace(s, @"\b(?:times|multiplied by)\b|[×·]|(?<=\d)\s*x\s*(?=\d)", "*");
        s = Regex.Replace(s, @"\bdivided by\b|÷", "/");
        s = Regex.Replace(s, @"\b(?:to the power of)\b", "^");
        s = Regex.Replace(s, @"\s*\bsquared\b", "^2");
        s = Regex.Replace(s, @"\s*\bcubed\b", "^3");
        s = s.Replace(" ", "").TrimEnd('=');
        // Dates, phone numbers and "24/7" are not sums.
        if (s.Length > 120 || !Regex.IsMatch(s, @"^[\d.+\-*/^()]+$") || !Regex.IsMatch(s, @"[\d)][+\-*/^]") || s == "24/7" ||
            Regex.IsMatch(s, @"^\d{1,4}([-/])\d{1,2}\1\d{1,4}$|^\d{3}-\d{3,4}(-\d+)?$"))
            return null;
        try
        {
            int at = 0;
            var v = Sum(s, ref at);
            if (at != s.Length)
                return null;
            var shown = Show(v);
            return shown == null ? "That has no answer." : "That is " + shown + ".";
        }
        catch (FormatException)
        {
            return null;
        }
    }
    static double Sum(string s, ref int at)
    {
        var v = Product(s, ref at);
        while (at < s.Length && (s[at] == '+' || s[at] == '-'))
            v = s[at++] == '+' ? v + Product(s, ref at) : v - Product(s, ref at);
        return v;
    }
    static double Product(string s, ref int at)
    {
        var v = Signed(s, ref at);
        while (at < s.Length && (s[at] == '*' || s[at] == '/'))
            v = s[at++] == '*' ? v * Signed(s, ref at) : v / Signed(s, ref at);
        return v;
    }
    static double Signed(string s, ref int at)
    {
        if (at < s.Length && s[at] == '-')
        {
            at++;
            return -Signed(s, ref at);
        }
        var v = Atom(s, ref at);
        if (at < s.Length && s[at] == '^')
        {
            at++;
            return Math.Pow(v, Signed(s, ref at));
        }
        return v;
    }
    static double Atom(string s, ref int at)
    {
        if (at < s.Length && s[at] == '(')
        {
            at++;
            var v = Sum(s, ref at);
            if (at >= s.Length || s[at++] != ')')
                throw new FormatException();
            return v;
        }
        int from = at;
        while (at < s.Length && (char.IsDigit(s[at]) || s[at] == '.'))
            at++;
        return double.Parse(s.Substring(from, at - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    sealed class Unit
    {
        public string kind, one, many;
        public double size;
    }
    static readonly Dictionary<string, Unit> units = Units();
    static Dictionary<string, Unit> Units()
    {
        var all = new Dictionary<string, Unit>();
        Action<string, double, string, string, string> add = (kind, size, one, many, other) =>
        {
            var u = new Unit { kind = kind, size = size, one = one, many = many };
            foreach (var name in new[] { one, many }.Concat(other.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)))
                all[name] = u;
        };
        add("length", .001, "millimeter", "millimeters", "mm,millimetre,millimetres");
        add("length", .01, "centimeter", "centimeters", "cm,centimetre,centimetres");
        add("length", 1, "meter", "meters", "m,metre,metres");
        add("length", 1000, "kilometer", "kilometers", "km,kms,kilometre,kilometres");
        add("length", .0254, "inch", "inches", "in");
        add("length", .3048, "foot", "feet", "ft");
        add("length", .9144, "yard", "yards", "yd");
        add("length", 1609.344, "mile", "miles", "mi");
        add("weight", .001, "gram", "grams", "g");
        add("weight", 1, "kilogram", "kilograms", "kg,kgs,kilo,kilos");
        add("weight", 1000, "metric ton", "metric tons", "tonne,tonnes");
        add("weight", .028349523125, "ounce", "ounces", "oz");
        add("weight", .45359237, "pound", "pounds", "lb,lbs");
        add("volume", .001, "milliliter", "milliliters", "ml,millilitre,millilitres");
        add("volume", 1, "liter", "liters", "l,litre,litres");
        add("volume", .2365882365, "cup", "cups", "");
        add("volume", .473176473, "pint", "pints", "");
        add("volume", 3.785411784, "gallon", "gallons", "gal");
        add("speed", 1, "kilometer per hour", "kilometers per hour", "km/h,kmh,kph,kilometres per hour");
        add("speed", 1.609344, "mile per hour", "miles per hour", "mph");
        add("time", 1, "second", "seconds", "sec,secs");
        add("time", 60, "minute", "minutes", "min,mins");
        add("time", 3600, "hour", "hours", "hr,hrs");
        add("time", 86400, "day", "days", "");
        add("time", 604800, "week", "weeks", "");
        add("data", 1, "megabyte", "megabytes", "mb");
        add("data", 1024, "gigabyte", "gigabytes", "gb");
        add("data", 1048576, "terabyte", "terabytes", "tb");
        add("heat", 0, "degree Celsius", "degrees Celsius", "c,celsius,degrees celsius,degrees c,°c");
        add("heat", 1, "degree Fahrenheit", "degrees Fahrenheit", "f,fahrenheit,degrees fahrenheit,degrees f,°f");
        return all;
    }
    public static string Convert(string low)
    {
        var m = Regex.Match(low, @"^how many (?<b>[a-z ]+?) (?:are |is )?(?:there )?in (?<n>\d+(?:[.,]\d+)*|an?|[a-z]+) ?(?<a>[a-z/ ]+)$");
        if (!m.Success)
            m = Regex.Match(low, Ask + @"(?<n>-?\d+(?:[.,]\d+)*|an?|[a-z]+(?:[- ][a-z]+)?) ?(?<a>[a-z°/ ]+?) (?:to|in|into|as) (?<b>[a-z°/ ]+)$");
        Unit a, b;
        if (!m.Success || !units.TryGetValue(m.Groups["a"].Value.Trim(), out a) || !units.TryGetValue(m.Groups["b"].Value.Trim(), out b) ||
            a.kind != b.kind || a == b)
            return null;
        double n;
        var amount = Regex.Replace(m.Groups["n"].Value, @",(?=\d{3}(?!\d))", "").Replace(',', '.');
        if (!double.TryParse(amount, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
            n = Butler.Number(amount);
        if (double.IsNaN(n))
            return null;
        double v = a.kind == "heat" ? (a.size == 0 ? n * 9 / 5 + 32 : (n - 32) * 5 / 9) : n * a.size / b.size;
        double rounded = Math.Abs(v) >= 100 ? Math.Round(v, 1) : Math.Abs(v) >= 1 ? Math.Round(v, 2) : v;
        return Show(n) + " " + (n == 1 ? a.one : a.many) + " is " + Show(rounded) + " " + (rounded == 1 ? b.one : b.many) + ".";
    }

    [DllImport("user32")]
    static extern bool ShowWindowAsync(IntPtr h, int mode);
    [DllImport("user32")]
    static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32")]
    static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")]
    static extern bool IsWindow(IntPtr h);
    [DllImport("user32")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")]
    public static extern bool LockWorkStation();
    // The desktop and the taskbar are windows too, but never the ones somebody means.
    public static bool Usable(IntPtr h)
    {
        if (h == IntPtr.Zero || !IsWindow(h) || !IsWindowVisible(h))
            return false;
        var name = new StringBuilder(80);
        GetClassNameW(h, name, 80);
        return !Regex.IsMatch(name.ToString(), "^(Progman|WorkerW|Shell_TrayWnd|Shell_SecondaryTrayWnd|XamlExplorerHostIslandWindow)$");
    }
    public static bool Exists(IntPtr h)
    {
        return IsWindow(h) && IsWindowVisible(h);
    }
    public static void Window(string what, IntPtr h)
    {
        if (what == "close")
            PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
        else if (what == "left" || what == "right")
        {
            // 1 also leaves the maximized state behind, which 9 would bring back after minimizing.
            ShowWindowAsync(h, 1);
            for (int i = 0; i < 40 && (IsIconic(h) || IsZoomed(h)); i++)
                System.Threading.Thread.Sleep(25);
            System.Threading.Thread.Sleep(60);
            var area = System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
            // Windows adds an invisible border of 7 pixels at the sides and below.
            SetWindowPos(h, IntPtr.Zero, area.Left + (what == "right" ? area.Width / 2 : 0) - 7, area.Top, area.Width / 2 + 14, area.Height + 7, 0x54);
        }
        else
            ShowWindowAsync(h, what == "minimize" ? 6 : what == "maximize" ? 3 : 9);
    }
    public static void Desktop()
    {
        ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"))).MinimizeAll();
    }
    public static string Screenshot(string folder = null)
    {
        folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "Aster " + DateTime.Now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".png");
        var all = System.Windows.Forms.SystemInformation.VirtualScreen;
        using (var image = new Bitmap(all.Width, all.Height))
        {
            using (var g = Graphics.FromImage(image)) g.CopyFromScreen(all.Left, all.Top, 0, 0, all.Size);
            image.Save(file, ImageFormat.Png);
        }
        return file;
    }
}

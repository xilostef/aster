// Runs PowerShell commands for a task. A command proposed by the model can be influenced by what is on screen,
// so it runs without asking only when PowerShell's own parser shows that every part of it is on a read-only
// list. The check is an allowlist: syntax or commands it does not know need approval.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management.Automation.Language;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

enum Verdict
{
    Read,
    Ask,
    Refuse
}

static class Commands
{
    public sealed class Result
    {
        public int code;
        public string output = "";
        public bool timedOut;
        public long ms;
    }
    static HashSet<string> Set(string names)
    {
        return new HashSet<string>(names.Split(' '), StringComparer.OrdinalIgnoreCase);
    }
    // Cmdlets that only read local state, with the aliases models commonly use.
    static readonly HashSet<string> readers = Set(
        "Get-ChildItem dir ls gci Get-Item gi Get-Content cat type gc Get-Process ps gps Get-Service gsv Get-Date " +
        "Get-Location pwd gl Get-Volume Get-Disk Get-PhysicalDisk Get-Partition Get-PSDrive gdr Get-ComputerInfo " +
        "Get-CimInstance gcim Get-NetIPAddress Get-NetIPConfiguration gip Get-NetAdapter Get-NetRoute " +
        "Get-NetTCPConnection Get-DnsClientServerAddress Get-HotFix Get-FileHash Get-Acl Get-Culture Get-TimeZone " +
        "Get-Uptime Get-Package Get-AppxPackage Get-StartApps Get-Printer Get-PnpDevice Get-ScheduledTask " +
        "Get-LocalUser Get-LocalGroup Get-Command gcm Test-Path Resolve-Path Split-Path Measure-Object " +
        "measure Select-Object select Sort-Object sort Where-Object where ? ForEach-Object foreach % Group-Object " +
        "group Format-Table ft Format-List fl Format-Wide fw Out-String Select-String sls Write-Output echo " +
        "ConvertTo-Json ConvertTo-Csv Get-Unique Compare-Object Get-Random");
    // Programs that only read, and the exact arguments they may have.
    static readonly Dictionary<string, Regex> programs =
        new Dictionary<string, Regex>(StringComparer.OrdinalIgnoreCase) {
            { "ipconfig", new Regex(@"^(/all)?$", RegexOptions.IgnoreCase) },
            { "hostname", new Regex(@"^$") },
            { "whoami", new Regex(@"^(/(user|groups|priv|all))?$", RegexOptions.IgnoreCase) },
            { "systeminfo", new Regex(@"^$") },
            { "tasklist", new Regex(@"^(/(v|svc))?$", RegexOptions.IgnoreCase) },
            { "netstat", new Regex(@"^(-[anob]+)?$", RegexOptions.IgnoreCase) },
            { "driverquery", new Regex(@"^$") },
            { "nvidia-smi", new Regex(@"^(-L|--query-gpu=[\w.,]+ --format=[\w,]+)?$") },
        };
    // Everything a read-only command may be built from. Assignments, redirection, method calls on objects,
    // script files, classes, traps and any syntax added later are missing here, so they ask.
    static readonly HashSet<Type> syntax = new HashSet<Type> {
        typeof(ScriptBlockAst), typeof(NamedBlockAst), typeof(PipelineAst), typeof(CommandAst),
        typeof(CommandParameterAst), typeof(CommandExpressionAst), typeof(StringConstantExpressionAst),
        typeof(ConstantExpressionAst), typeof(VariableExpressionAst), typeof(ScriptBlockExpressionAst),
        typeof(MemberExpressionAst), typeof(BinaryExpressionAst), typeof(UnaryExpressionAst),
        typeof(ParenExpressionAst), typeof(ArrayLiteralAst), typeof(HashtableAst),
        typeof(ExpandableStringExpressionAst), typeof(InvokeMemberExpressionAst), typeof(TypeExpressionAst),
        typeof(SubExpressionAst), typeof(StatementBlockAst), typeof(IndexExpressionAst)
    };
    static readonly HashSet<TokenKind> operators = new HashSet<TokenKind> {
        TokenKind.Ieq, TokenKind.Ine, TokenKind.Igt, TokenKind.Ige, TokenKind.Ilt, TokenKind.Ile, TokenKind.Ilike,
        TokenKind.Inotlike, TokenKind.Imatch, TokenKind.Inotmatch, TokenKind.And, TokenKind.Or, TokenKind.Iin,
        TokenKind.Icontains, TokenKind.Inotin, TokenKind.Inotcontains, TokenKind.Divide, TokenKind.Multiply,
        TokenKind.Minus, TokenKind.Rem
    };
    static readonly HashSet<string> variables =
        Set("_ PSItem true false null env:USERPROFILE env:APPDATA env:LOCALAPPDATA env:TEMP env:SystemRoot " +
            "env:ProgramFiles env:ComputerName env:UserName HOME");
    static readonly Regex secrets = new Regex(
        @"(?i)\.ssh|\.gnupg|\.aws|\.azure|\.kube|\.env\b|id_rsa|id_ed25519|\.pem\b|\.pfx\b|\.p12\b|\.kdbx?|passw|secret|" +
        @"credential|token|cookies|login data|local state|wallet|\\config\\(sam|system|security)|ntuser\.dat|" +
        @"ConsoleHost_history");
    static readonly Regex refused = new Regex(
        @"(?i)-e(nc|ncodedcommand|c)?\s+[A-Za-z0-9+/=]{20,}|(set|add)-mppreference|disablerealtimemonitoring|" +
        @"netsh\s+(advfirewall|firewall)|(set|disable)-netfirewall|vssadmin|bcdedit|\bdiskpart\b|" +
        @"(format|initialize)-(volume|disk)|\bclear-disk\b|(^|[;|&\s])format(\.com)?\s+[a-z]:|\bcipher\b.*/w|" +
        @"reg(\.exe)?\s+delete\s+""?hk(lm|ey_local_machine)|set-executionpolicy|\blsass\b|" +
        @"(downloadstring|invoke-webrequest|invoke-restmethod|\biwr\b|\birm\b|\bcurl\b|\bwget\b).*(\biex\b|invoke-expression)|" +
        @"(\biex\b|invoke-expression).*(downloadstring|invoke-webrequest|invoke-restmethod|\biwr\b|\birm\b)|" +
        @"(remove-item|\brm\b|\bdel\b|\brd\b|\brmdir\b|\bri\b|\berase\b)[^;|]*\s[""']?([a-z]:\\?\*?|~[\\/]?\*?|" +
        @"\$env:(systemroot|windir|userprofile|programfiles|systemdrive)\\?\*?|\$home\\?\*?|[a-z]:\\(windows|users|program files)" +
        @"(\\[^\\\s""']+)?\\?\*?)[""']?(\s|$|;|\|)");

    // Decides how a command may run, and says why when it is not simply read-only.
    public static Verdict Classify(string command, out string why)
    {
        why = "";
        if (string.IsNullOrWhiteSpace(command) || command.Length > 2000 ||
            command.Any(c => (c < 32 && c != '\n' && c != '\r' && c != '\t') || c == 127 || (c >= 0x200b && c <= 0x200f) ||
                             (c >= 0x202a && c <= 0x202e) || (c >= 0x2066 && c <= 0x2069)))
        {
            why = "It is empty, too long or contains hidden characters.";
            return Verdict.Refuse;
        }
        if (refused.IsMatch(command))
        {
            why = "It could wipe files or disks, weaken Windows protection, or run downloaded code.";
            return Verdict.Refuse;
        }
        Token[] tokens;
        ParseError[] errors;
        var tree = Parser.ParseInput(command, out tokens, out errors);
        if (errors.Length > 0)
        {
            why = "PowerShell cannot parse it completely.";
            return Verdict.Ask;
        }
        if (tree.ParamBlock != null || tree.BeginBlock != null || tree.ProcessBlock != null ||
            tree.DynamicParamBlock != null || tree.UsingStatements.Count > 0)
        {
            why = "It defines a script.";
            return Verdict.Ask;
        }
        foreach (var node in tree.FindAll(n => true, true))
        {
            why = Problem(node);
            if (why != null)
                return Verdict.Ask;
        }
        why = "";
        return Verdict.Read;
    }
    static string Problem(Ast node)
    {
        if (!syntax.Contains(node.GetType()))
            return node is FileRedirectionAst ? "It writes to a file." : "It does more than read information.";
        var text = node as StringConstantExpressionAst;
        var wide = node as ExpandableStringExpressionAst;
        var value = text != null ? text.Value : wide != null ? wide.Value : null;
        if (value != null)
        {
            // Touching a network path sends the Windows sign-in to that server.
            if (Regex.IsMatch(value, @"^\s*(\w+::)?[\\/]{2}|://|\\\\\?|(?i:FileSystem::)"))
                return "It uses a network address.";
            if (secrets.IsMatch(value))
                return "It may read passwords, keys or other private data.";
        }
        // "\$('\server')" would assemble a network path out of harmless-looking pieces.
        if (wide != null && (value.Contains(@"\\") || value.Contains("//") ||
                             !Regex.IsMatch(value, @"^\$(\{?env:(USERPROFILE|APPDATA|LOCALAPPDATA|TEMP|SystemRoot|" +
                                                       @"ProgramFiles)\}?|HOME)(?![\w:])[^$`]*$", RegexOptions.IgnoreCase)))
            return "It builds text or values that cannot be checked.";
        // Listing Win32_Product makes Windows Installer check and repair every program.
        if (value != null && Regex.IsMatch(value, @"(?i)win32_product\b|^\s*(env|cert|variable|function|wsman):"))
            return "It reads something that can have side effects or hold private data.";
        var variable = node as VariableExpressionAst;
        if (variable != null && !variables.Contains(variable.VariablePath.UserPath))
            return "It uses a variable that cannot be checked.";
        var binary = node as BinaryExpressionAst;
        if (binary != null && !operators.Contains(binary.Operator))
            return "It builds text or values that cannot be checked.";
        var unary = node as UnaryExpressionAst;
        if (unary != null && unary.TokenKind != TokenKind.Not && unary.TokenKind != TokenKind.Exclaim &&
            unary.TokenKind != TokenKind.Minus)
            return "It builds text or values that cannot be checked.";
        var type = node as TypeExpressionAst;
        if (type != null && !Regex.IsMatch(type.TypeName.FullName, @"^(?i:(System\.)?Math)$"))
            return "It uses .NET code.";
        var call = node as InvokeMemberExpressionAst;
        if (call != null && !(call.Static && call.Expression is TypeExpressionAst))
            return "It calls a method, which could change something.";
        var member = node as MemberExpressionAst;
        if (member != null && !(member.Member is StringConstantExpressionAst))
            return "It uses a member that cannot be checked.";
        var command = node as CommandAst;
        return command != null ? Problem(command) : null;
    }
    static string Problem(CommandAst command)
    {
        var name = command.GetCommandName();
        if (name == null || command.InvocationOperator != TokenKind.Unknown || command.Redirections.Count > 0)
            return "It runs something that cannot be checked.";
        var arguments = command.CommandElements.Skip(1).ToList();
        Regex allowed;
        if (programs.TryGetValue(Regex.Replace(name, @"(?i)\.exe$", ""), out allowed))
            return allowed.IsMatch(string.Join(" ", arguments.Select(a => a.Extent.Text)))
                       ? null
                       : "It runs " + name + " with options that may change something.";
        if (!readers.Contains(name))
            return "“" + name + "” is not on the read-only list.";
        foreach (var p in arguments.OfType<CommandParameterAst>())
            // PowerShell accepts shortened names, so -Comp also means -ComputerName. -Wait never ends.
            if (Regex.IsMatch(p.ParameterName, @"^(?i:co?m.*|cn|ci.*|cims.*|se?s.*|wai?t?|ur?i?|encr.*|membern?.*|asj.*)$") &&
                !Regex.IsMatch(p.ParameterName, @"^(?i:compress|completed)$"))
                return "It uses the option -" + p.ParameterName + ", which can reach other computers or run on.";
        // "ForEach-Object Kill" calls a method without any method syntax.
        if (Regex.IsMatch(name, @"^(?i:ForEach-Object|foreach|%)$") &&
            (arguments.Count == 0 || arguments.Any(a => !(a is ScriptBlockExpressionAst))))
            return "It calls a method on each result.";
        return null;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32")]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32")]
    static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32")]
    static extern bool CloseHandle(IntPtr handle);

    static string Quote(string s)
    {
        // Windows argument rules: backslashes double only in front of a quote.
        return "\"" + Regex.Replace(Regex.Replace(s, @"(\\*)""", "$1$1\\\""), @"(\\+)$", "$1$1") + "\"";
    }
    public static async Task<Result> Run(string command, CancellationToken ct, int seconds = 60)
    {
        var watch = Stopwatch.StartNew();
        var script = "[Console]::OutputEncoding=[Text.Encoding]::UTF8;$ProgressPreference='SilentlyContinue';& {\n" +
                     command + "\n} | Out-String -Width 160;exit $LASTEXITCODE";
        var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var info = new ProcessStartInfo(shell, "-NoLogo -NoProfile -NonInteractive -Command " + Quote(script)) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        info.EnvironmentVariables.Remove("ASTER_KEY");
        var output = new StringBuilder();
        var result = new Result();
        // The job stops the whole process tree on cancel or timeout. Apps a finished command started stay open.
        var job = CreateJobObject(IntPtr.Zero, null);
        try
        {
            using (var p = new Process { StartInfo = info, EnableRaisingEvents = true })
            {
                var exited = new TaskCompletionSource<bool>();
                p.Exited += (o, e) => exited.TrySetResult(true);
                DataReceivedEventHandler collect = (o, e) =>
                {
                    lock (output)
                        if (e.Data != null && output.Length < 60000)
                            output.AppendLine(e.Data.TrimEnd());
                };
                p.OutputDataReceived += collect;
                p.ErrorDataReceived += collect;
                p.Start();
                AssignProcessToJobObject(job, p.Handle);
                p.StandardInput.Close();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                using (ct.Register(() => TerminateJobObject(job, 1)))
                {
                    if (await Task.WhenAny(exited.Task, Task.Delay(seconds * 1000)) != exited.Task)
                    {
                        result.timedOut = true;
                        TerminateJobObject(job, 1);
                        await Task.WhenAny(exited.Task, Task.Delay(3000));
                    }
                }
                ct.ThrowIfCancellationRequested();
                // Lets the last output lines arrive.
                await Task.WhenAny(Task.Run(() => p.WaitForExit()), Task.Delay(800));
                result.code = p.HasExited ? p.ExitCode : -1;
            }
        }
        finally
        {
            CloseHandle(job);
        }
        lock (output) result.output = Regex.Replace(output.ToString().Trim(), @"(\r?\n\s*){3,}", "\n\n");
        result.ms = watch.ElapsedMilliseconds;
        return result;
    }
    // The start and the end usually matter most.
    public static string Trim(string text, int size)
    {
        if (text.Length <= size)
            return text;
        int head = size * 2 / 3;
        return text.Substring(0, head) + "\n… " + (text.Length - size) + " characters left out …\n" +
               text.Substring(text.Length - (size - head));
    }
}

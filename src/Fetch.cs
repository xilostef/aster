using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

// The message is written for the user. "retry" means that Continue can work without an Aster update.
sealed class FetchException : Exception
{
    public readonly bool retry;
    public FetchException(string message, bool retry) : base(message)
    {
        this.retry = retry;
    }
}

// Downloads one part, checks it and unpacks it. An unfinished file is kept as .part, so the next call continues it.
static class Fetch
{
    internal static int[] Waits = { 1, 2, 4, 8, 15 };
    static readonly TimeSpan stall = TimeSpan.FromSeconds(45);
    static readonly HttpClient client = Client();
    // Tests replace this to play a full disk.
    internal static Func<string, Stream> Open = path => new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);

    static HttpClient Client()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Aster/" + Build.Version);
        return c;
    }
    static long Length(string path)
    {
        var f = new FileInfo(path);
        return f.Exists ? f.Length : 0;
    }
    public static bool Done(Part p, string folder)
    {
        var file = Path.Combine(folder, p.file);
        return p.unpack == null ? File.Exists(file) && Length(file) == p.size : File.Exists(file + ".done") && File.ReadAllText(file + ".done").Trim() == p.hash;
    }
    public static long Needed(IEnumerable<Part> parts, string folder)
    {
        return parts.Where(p => !Done(p, folder) && Length(Path.Combine(folder, p.file)) != p.size)
            .Sum(p => Math.Max(0, p.size - Length(Path.Combine(folder, p.file) + ".part")));
    }
    // Developer tool: Aster.exe --fetch <folder> <all, or shared> writes fetch.log in that folder.
    public static int Run(string folder, string key)
    {
        Directory.CreateDirectory(folder);
        using (var log = new StreamWriter(Path.Combine(folder, "fetch.log"), true) { AutoFlush = true })
            try
            {
                foreach (var p in key == "shared" ? Catalog.Shared : Catalog.All)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    Get(p, folder, b => {}, CancellationToken.None).GetAwaiter().GetResult();
                    log.WriteLine("ok " + p.file + " " + p.size / 1000000 + " MB in " + clock.ElapsedMilliseconds / 1000 + " s");
                }
                log.WriteLine("finished");
                return 0;
            }
            catch (Exception e)
            {
                log.WriteLine("failed: " + e.GetBaseException().Message);
                return 1;
            }
    }
    public static async Task Get(Part p, string folder, Action<long> bytes, CancellationToken ct)
    {
        var uri = new Uri(p.url);
        if (uri.Scheme != "https" && uri.Host != "127.0.0.1")
            throw new FetchException(p.name + " has no secure address.", false);
        if (Done(p, folder))
            return;
        var file = Path.Combine(folder, p.file);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            for (int round = 1; !(File.Exists(file) && Length(file) == p.size && Matches(file, p.hash, ct)); round++)
            {
                if (round > 2)
                    throw new FetchException(p.name + " did not arrive as published. Check that you are signed in to your network, then try again.", true);
                if (await Load(p, uri, file + ".part", bytes, ct) && Matches(file + ".part", p.hash, ct))
                {
                    File.Delete(file);
                    File.Move(file + ".part", file);
                    break;
                }
                File.Delete(file + ".part");
            }
            if (p.unpack != null)
            {
                Unpack(file, Path.Combine(folder, p.unpack), p.only);
                File.WriteAllText(file + ".done", p.hash);
                File.Delete(file);
            }
        }
        catch (IOException e)
        {
            // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL
            if ((e.HResult & 0xFFFF) == 0x70 || (e.HResult & 0xFFFF) == 0x27)
                throw new FetchException("The disk is full. " + p.name + " needs " + ((p.size - Length(file + ".part")) / 1000000 + 1) +
                                             " MB more. Make room, then continue.", true);
            throw;
        }
    }
    // True when the file has its full length. False when the server sent something else.
    static async Task<bool> Load(Part p, Uri uri, string part, Action<long> bytes, CancellationToken ct)
    {
        for (int lost = 0;;)
        {
            long at = Length(part);
            if (at == p.size)
                return true;
            if (at > p.size)
                return false;
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    if (at > 0)
                        request.Headers.Range = new RangeHeaderValue(at, null);
                    using (var response = await Timely(client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)))
                    {
                        int code = (int)response.StatusCode;
                        if (code >= 500 || code == 429 || code == 408)
                            throw new HttpRequestException("status " + code);
                        if (!response.IsSuccessStatusCode)
                            throw new FetchException(p.name + " could not be downloaded (" + code + "). It may have moved. Check for an Aster update.", false);
                        // Every source states the length. A sign-in or filter page has another one, or none.
                        var length = response.Content.Headers.ContentLength;
                        bool resumed = response.StatusCode == HttpStatusCode.PartialContent;
                        if (length == null || (resumed ? at : 0) + length != p.size)
                        {
                            if (at == 0)
                                return false;
                            throw new HttpRequestException("another answer than the file");
                        }
                        if (!resumed)
                        {
                            File.Delete(part);
                            at = 0;
                        }
                        using (var from = await response.Content.ReadAsStreamAsync()) using (var to = Open(part))
                        {
                            var buffer = new byte[1 << 20];
                            int n;
                            while ((n = await Timely(from.ReadAsync(buffer, 0, buffer.Length, ct))) > 0)
                            {
                                if (at + n > p.size)
                                    return false;
                                to.Write(buffer, 0, n);
                                at += n;
                                lost = 0;
                                bytes(at);
                                ct.ThrowIfCancellationRequested();
                            }
                        }
                    }
                }
                if (at == p.size)
                    return true;
            }
            catch (Exception e)
            {
                ct.ThrowIfCancellationRequested();
                var io = e as IOException;
                bool network = e is HttpRequestException || e is TimeoutException || e is WebException || e is OperationCanceledException ||
                               (io != null && (io.InnerException is WebException || io.InnerException is System.Net.Sockets.SocketException || (io.HResult & 0xFFFF) == 0x1620));
                if (!network)
                    throw;
                Diag.Write("Setup", p.name + " interrupted at " + at + ": " + e.GetBaseException().Message);
            }
            if (lost >= Waits.Length)
                throw new FetchException("The connection was lost. Your progress is kept.", true);
            await Task.Delay(TimeSpan.FromSeconds(Waits[lost++]), ct);
        }
    }
    // A dead connection can hang for ever without an error.
    static async Task<T> Timely<T>(Task<T> work)
    {
        if (await Task.WhenAny(work, Task.Delay(stall)) != work)
            throw new TimeoutException("no data for " + stall.TotalSeconds + " s");
        return await work;
    }
    static bool Matches(string file, string hash, CancellationToken ct)
    {
        using (var sha = SHA256.Create()) using (var s = File.OpenRead(file))
        {
            var buffer = new byte[1 << 20];
            int n;
            while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                sha.TransformBlock(buffer, 0, n, null, 0);
            }
            sha.TransformFinalBlock(buffer, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant() == hash;
        }
    }
    public static void Unpack(string zip, string target, string only)
    {
        var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
        var prefix = only == null ? "" : only + "/";
        using (var archive = new ZipArchive(File.OpenRead(zip), ZipArchiveMode.Read))
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (name.EndsWith("/") || !name.StartsWith(prefix))
                    continue;
                var to = Path.GetFullPath(Path.Combine(root, name.Substring(prefix.Length)));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new FetchException("The archive is damaged.", false);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                using (var from = entry.Open()) using (var file = File.Create(to)) from.CopyTo(file);
            }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Satu versi Bamboo beserta catatannya.
sealed class Release
{
    public const string Feed = "https://agnanzakariya.github.io/bamboo-ai-personal-assistant/versi.json";
    const string downloads = "https://github.com/agnanzakariya/bamboo-ai-personal-assistant/releases/download/";
    const long largest = 200L << 20;
    public static readonly Version Current = Number(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

    public Version Version;
    public DateTime Date;
    public string[] New, Fixed;
    public string Hash = "";
    public long Size;

    public string Name
    {
        get
        {
            return Say(Version);
        }
    }
    // Alamat unduhan selalu disusun di sini, tidak pernah diambil dari daftar versi.
    public string Url
    {
        get
        {
            return downloads + "v" + Name + "/Bamboo-Setup.exe";
        }
    }
    public bool Newer
    {
        get
        {
            return Version > Current && Hash != "" && Size > 0;
        }
    }
    public static string Say(Version v)
    {
        return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "");
    }
    // 5.3 dan 5.3.0 dianggap sama.
    static Version Number(string text)
    {
        if (!Regex.IsMatch(text ?? "", @"^\d{1,4}\.\d{1,4}(\.\d{1,4})?$"))
            throw new InvalidOperationException("Nomor versi tidak dikenal.");
        var v = new Version(text);
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }
    public static List<Release> Parse(string text)
    {
        object rows;
        if (!Json.Object(text).TryGetValue("versions", out rows) || !(rows is object[]))
            throw new InvalidOperationException("Daftar versi tidak terbaca.");
        var list = new List<Release>();
        foreach (var row in ((object[])rows).OfType<Dictionary<string, object>>())
        {
            Func<string, string> get = k => row.ContainsKey(k) ? Json.Text(row[k]) : "";
            Func<string, string[]> lines = k => row.ContainsKey(k) && row[k] is object[] ? ((object[])row[k]).Select(Json.Text).ToArray() : new string[0];
            var r = new Release { Version = Number(get("version")), New = lines("new"), Fixed = lines("fixed") };
            DateTime.TryParseExact(get("date"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out r.Date);
            r.Hash = Regex.IsMatch(get("sha256"), "^[0-9a-fA-F]{64}$") ? get("sha256").ToLowerInvariant() : "";
            Int64.TryParse(get("size"), out r.Size);
            list.Add(r);
        }
        if (list.Count == 0)
            throw new InvalidOperationException("Daftar versi kosong.");
        return list.OrderByDescending(r => r.Version).ToList();
    }
    public static List<Release> Embedded()
    {
        using (var reader = new StreamReader(Assets.Open("riwayat.json")))
            return Parse(reader.ReadToEnd());
    }

    static HttpClient client;
    static HttpClient web
    {
        get
        {
            return client ?? (client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
        }
    }
    internal static HttpMessageHandler TestHandler
    {
        set
        {
            client = value == null ? null : new HttpClient(value);
        }
    }
    public static async Task<List<Release>> Latest()
    {
        using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        using (var request = new HttpRequestMessage(HttpMethod.Get, Feed))
        {
            request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            using (var response = await web.SendAsync(request, limit.Token))
            {
                response.EnsureSuccessStatusCode();
                return Parse(await response.Content.ReadAsStringAsync());
            }
        }
    }
    // File hanya diberi nama akhirnya setelah ukuran dan SHA-256-nya cocok.
    public async Task<string> Download(string folder, Action<double> progress, CancellationToken token)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "Bamboo-Setup-" + Name + ".exe"), part = path + ".part";
        if (Size > largest)
            throw new InvalidOperationException("Ukuran file pembaruan tidak wajar.");
        try
        {
            using (var hash = SHA256.Create())
            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                stall.CancelAfter(TimeSpan.FromSeconds(60));
                using (var response = await web.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, stall.Token))
                {
                    response.EnsureSuccessStatusCode();
                    using (var from = await response.Content.ReadAsStreamAsync())
                    using (stall.Token.Register(from.Dispose))
                    using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int n;
                        while ((n = await from.ReadAsync(buffer, 0, buffer.Length, stall.Token)) > 0)
                        {
                            stall.CancelAfter(TimeSpan.FromSeconds(60));
                            total += n;
                            if (total > Size)
                                break;
                            hash.TransformBlock(buffer, 0, n, null, 0);
                            await to.WriteAsync(buffer, 0, n, stall.Token);
                            progress((double)total / Size);
                        }
                        hash.TransformFinalBlock(buffer, 0, 0);
                        if (total != Size || BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant() != Hash)
                            throw new InvalidOperationException("File unduhan tidak cocok dengan rilis resminya, jadi tidak dipasang. Coba lagi nanti.");
                    }
                }
            }
            File.Delete(path);
            File.Move(part, path);
            return path;
        }
        catch (ObjectDisposedException) { throw new OperationCanceledException(); }
        finally { File.Delete(part); }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// {{langkah.kolom}}, {{tanggal}}, {{waktu}}, dan {{rahasia.nama}} di dalam isian langkah.
static class Template
{
    static readonly Regex mark = new Regex(@"\{\{\s*([^{}]+?)\s*\}\}");
    public static IEnumerable<string> Names(string text)
    {
        return mark.Matches(text).Cast<Match>().Select(m => m.Groups[1].Value);
    }
    public static bool IsClock(string name)
    {
        return name == "tanggal" || name == "waktu";
    }
    public static string Fill(string text, Func<string, string> value)
    {
        return mark.Replace(text, m => value(m.Groups[1].Value));
    }
}

// Syarat sederhana seperti "status = 200", "rows > 0", atau "text berisi ok". Satu per baris, semuanya harus terpenuhi.
static class Condition
{
    static readonly Regex shape = new Regex(@"^\s*(?<l>.+?)\s*(?<o>>=|<=|!=|==|=|>|<|\btidak berisi\b|\bberisi\b|\bnot contains\b|\bcontains\b)\s*(?<r>.*?)\s*$", RegexOptions.IgnoreCase);
    public static IEnumerable<string> Lines(string text)
    {
        return text.Split('\n').Select(s => s.Trim()).Where(s => s != "");
    }
    // Sisi kiri "if" harus berupa variabel, sedangkan "expect" juga boleh menyebut kolom hasil langkah itu sendiri.
    public static bool Valid(string line, bool own)
    {
        var m = shape.Match(line);
        return m.Success && (m.Groups["l"].Value.Contains("{{") || own && Regex.IsMatch(m.Groups["l"].Value, @"^(status|text|exit|rows|value|columns|ms|path|json\.\S+)$", RegexOptions.IgnoreCase));
    }
    // Operator dibaca sebelum variabel diisi, jadi isi dari luar tidak bisa mengubah arti syaratnya.
    public static bool Holds(string line, Func<string, string> left, Func<string, string> right)
    {
        var m = shape.Match(line);
        if (!m.Success)
            throw new InvalidOperationException("Syarat “" + line + "” tidak terbaca.");
        string a = left(m.Groups["l"].Value).Trim(), b = right(m.Groups["r"].Value).Trim(), op = m.Groups["o"].Value.ToLowerInvariant();
        if (b.Length > 1 && (b[0] == '"' || b[0] == '\'') && b[b.Length - 1] == b[0])
            b = b.Substring(1, b.Length - 2);
        if (op.EndsWith("berisi") || op.EndsWith("contains"))
            return a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0 != (op.StartsWith("tidak") || op.StartsWith("not"));
        double x, y;
        bool number = Double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out x) & Double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out y);
        int order = number ? x.CompareTo(y) : String.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        switch (op)
        {
            case "=":
            case "==": return order == 0;
            case "!=": return order != 0;
        }
        if (!number)
            throw new InvalidOperationException("Syarat “" + line + "” memerlukan angka.");
        return op == ">" ? order > 0 : op == "<" ? order < 0 : op == ">=" ? order >= 0 : order <= 0;
    }
}

static class Sql
{
    // Hanya satu perintah baca. Yang meragukan dianggap mengubah data, jadi perlu izin.
    public static bool ReadOnly(string sql)
    {
        string s = Regex.Replace(sql, @"'(?:[^']|'')*'|""(?:[^""]|"""")*""|\[[^\]]*\]|--[^\n]*|/\*.*?\*/", " ", RegexOptions.Singleline).Trim().TrimEnd(';').Trim();
        return Regex.IsMatch(s, @"^(select|with|show|values)\b", RegexOptions.IgnoreCase) && !s.Contains(";") && !s.Contains("$$") && !Regex.IsMatch(s, @"\b(insert|update|delete|merge|drop|alter|create|truncate|grant|revoke|call|exec|execute|into|copy|do|set|lock|vacuum|refresh|reindex|replace|attach|openrowset|opendatasource|openquery|pg_terminate_backend|pg_cancel_backend|pg_read_file|lo_import|lo_export|dblink\w*|xp_\w+|sp_\w+)\b", RegexOptions.IgnoreCase);
    }
    public static string Driver()
    {
        using (var hklm = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ODBC\ODBCINST.INI\ODBC Drivers"))
        {
            var names = hklm == null ? new string[0] : hklm.GetValueNames().Where(n => n.StartsWith("PostgreSQL", StringComparison.OrdinalIgnoreCase)).ToArray();
            return names.FirstOrDefault(n => n.IndexOf("unicode", StringComparison.OrdinalIgnoreCase) >= 0) ?? names.FirstOrDefault();
        }
    }
    public static string Build(string kind, string server, string database, string user, string password)
    {
        var at = Regex.Match(server.Trim(), @"^(.*?)(?::(\d+))?$");
        if (kind == "sqlserver")
        {
            var b = new SqlConnectionStringBuilder { DataSource = at.Groups[1].Value + (at.Groups[2].Success ? "," + at.Groups[2].Value : ""), InitialCatalog = database, IntegratedSecurity = user == "", ApplicationName = "Bamboo", ConnectTimeout = 15 };
            if (user != "")
            {
                b.UserID = user;
                b.Password = password;
            }
            return b.ConnectionString;
        }
        string driver = Driver();
        if (driver == null)
            throw new InvalidOperationException("Driver ODBC PostgreSQL 64-bit belum terpasang. Pasang psqlODBC dulu.");
        var o = new OdbcConnectionStringBuilder { Driver = driver };
        o["Server"] = at.Groups[1].Value;
        o["Port"] = at.Groups[2].Success ? at.Groups[2].Value : "5432";
        o["Database"] = database;
        o["Uid"] = user;
        o["Pwd"] = password;
        return o.ConnectionString;
    }
    public static IEnumerable<string> Passwords(string text)
    {
        DbConnectionStringBuilder b;
        try
        {
            b = new DbConnectionStringBuilder(true) { ConnectionString = text };
        }
        catch (ArgumentException) { return new[] { text }; }
        return b.Keys.Cast<string>().Where(k => Regex.IsMatch(k, "^(pwd|password)$", RegexOptions.IgnoreCase)).Select(k => b[k].ToString());
    }
    static DbConnection open(Connection c)
    {
        return c.Kind == "sqlserver" ? (DbConnection)new SqlConnection(c.Text) : new OdbcConnection(c.Text);
    }
    public static void Run(Connection c, string sql, int max, int timeout, StepResult r, CancellationToken stop)
    {
        using (var db = open(c))
        {
            db.Open();
            bool read = ReadOnly(sql);
            // Transaksi hanya-baca di PostgreSQL juga menahan fungsi yang diam-diam mengubah data.
            using (var tx = read && c.Kind == "postgres" ? db.BeginTransaction() : null)
            {
                if (tx != null)
                    using (var guard = db.CreateCommand())
                    {
                        guard.Transaction = tx;
                        guard.CommandText = "SET TRANSACTION READ ONLY";
                        guard.ExecuteNonQuery();
                    }
                using (var command = db.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = sql;
                    command.CommandTimeout = timeout;
                    using (stop.Register(delegate { try { command.Cancel(); } catch (Exception e) when (e is DbException || e is InvalidOperationException) { } }))
                    using (var reader = command.ExecuteReader())
                    {
                        var text = new StringBuilder();
                        int rows = 0;
                        if (reader.FieldCount > 0)
                        {
                            r["columns"] = String.Join(", ", Enumerable.Range(0, reader.FieldCount).Select(reader.GetName));
                            text.Append(String.Join(" | ", Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)));
                            while (rows < max && reader.Read())
                            {
                                var cells = Enumerable.Range(0, reader.FieldCount).Select(i => cell(reader.GetValue(i))).ToArray();
                                if (rows++ == 0)
                                    r["value"] = cells[0];
                                if (text.Length < StepResult.Limit)
                                    text.Append("\n").Append(String.Join(" | ", cells));
                            }
                            if (rows == max && reader.Read())
                                text.Append("\n(dipotong di " + max + " baris)");
                        }
                        else
                        {
                            rows = Math.Max(0, reader.RecordsAffected);
                            text.Append(rows + " baris berubah");
                        }
                        r["rows"] = rows.ToString();
                        r["text"] = text.ToString();
                    }
                }
            }
        }
    }
    static string cell(object v)
    {
        return v is DBNull ? "" : v is DateTime ? ((DateTime)v).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : v is byte[] ? "(biner " + ((byte[])v).Length + " byte)" : Convert.ToString(v, CultureInfo.InvariantCulture);
    }
}

sealed class StepResult
{
    public const int Limit = 200000;
    public string Name = "", Error = "";
    public bool Ok = true, Skipped;
    // Berisi data dari koneksi yang tidak boleh dikirim ke AI lewat internet.
    public bool Private;
    readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string this[string key]
    {
        get
        {
            string v;
            return values.TryGetValue(key, out v) ? v : "";
        }
        set
        {
            values[key] = value.Length > Limit ? value.Substring(0, Limit) + "\n(dipotong)" : value;
        }
    }
    public bool Has(string key)
    {
        return values.ContainsKey(key);
    }
    // json.data.0.nama mengambil satu nilai dari jawaban JSON.
    public string Value(string key)
    {
        if (key.Equals("ok", StringComparison.OrdinalIgnoreCase))
            return Ok ? "ya" : "tidak";
        if (key.Equals("error", StringComparison.OrdinalIgnoreCase))
            return Error;
        if (!key.StartsWith("json.", StringComparison.OrdinalIgnoreCase))
            return this[key];
        object at;
        try
        {
            at = Json.Object("{\"json\":" + this["text"] + "}")["json"];
        }
        catch (InvalidOperationException) { throw new InvalidOperationException("Jawabannya bukan JSON."); }
        foreach (string part in key.Substring(5).Split('.'))
        {
            var map = at as IDictionary<string, object>;
            var list = at as object[];
            int i;
            if (map != null && map.ContainsKey(part))
                at = map[part];
            else if (list != null && Int32.TryParse(part, out i) && i >= 0 && i < list.Length)
                at = list[i];
            else
                return "";
        }
        return at is bool ? ((bool)at ? "true" : "false") : Json.Text(at);
    }
    public string Brief()
    {
        if (Skipped)
            return "dilewati";
        var facts = new[] { "status", "exit", "rows", "ms" }.Where(Has).Select(k => k + " " + this[k]);
        return (Ok ? "berhasil" : "gagal") + (facts.Any() ? " (" + String.Join(", ", facts) + ")" : "") + (Error != "" ? ": " + Error : "");
    }
}

sealed class RunResult
{
    public DateTime Start = DateTime.Now;
    public bool Ok = true, Private;
    public double Ms;
    public readonly List<string> Notices = new List<string>();
    public readonly List<StepResult> Steps = new List<StepResult>();
    public string Text = "";

    public Dictionary<string, object> ToMap()
    {
        return new Dictionary<string, object> { { "time", Start.ToString("s", CultureInfo.InvariantCulture) }, { "ok", Ok }, { "private", Private }, { "ms", Math.Round(Ms) }, { "text", Text } };
    }
    public static RunResult From(IDictionary<string, object> o)
    {
        return new RunResult { Start = DateTime.ParseExact((string)o["time"], "s", CultureInfo.InvariantCulture), Ok = (bool)o["ok"], Private = (bool)o["private"], Ms = Convert.ToDouble(o["ms"], CultureInfo.InvariantCulture), Text = (string)o["text"] };
    }
}

// Menjalankan langkah. Tidak menyentuh UI, jadi aman dipakai dari jadwal maupun agent.
sealed class Runner
{
    readonly Vault vault;
    readonly string guarded;
    // Diisi oleh aplikasi: bertanya ke AI, membuka aplikasi, dan apakah AI yang aktif berada di internet.
    public Func<string, Task<string>> Ask;
    public Func<string, string> Open;
    public Func<bool> Cloud = () => false;
    internal static HttpMessageHandler TestHandler;
    // Jumlah proses perintah yang masih hidup.
    static int live;
    public static int Live
    {
        get
        {
            return Volatile.Read(ref live);
        }
    }

    public Runner(Vault vault, string guarded)
    {
        this.vault = vault;
        this.guarded = Path.GetFullPath(guarded).TrimEnd('\\') + "\\";
    }
    public async Task<RunResult> Run(Pipeline p, CancellationToken stop)
    {
        var run = new RunResult();
        var watch = Stopwatch.StartNew();
        foreach (var step in p.Steps)
        {
            var r = await Do(step, run.Steps, stop, true);
            run.Steps.Add(r);
            run.Private |= r.Private;
            if (step.Type == "notify" && r.Ok && !r.Skipped)
                run.Notices.Add(r["text"]);
            if (!r.Ok && step["on_fail"] != "continue")
            {
                run.Ok = false;
                break;
            }
        }
        run.Ms = watch.ElapsedMilliseconds;
        string steps = String.Join("\n", run.Steps.Select(s => "• " + s.Name + ": " + s.Brief()));
        var last = run.Steps.LastOrDefault(s => !s.Skipped && s["text"] != "" && !run.Notices.Contains(s["text"]));
        run.Text = cut(run.Notices.Count > 0 && run.Ok ? String.Join("\n", run.Notices) : steps + (last == null ? "" : "\n\n" + last["text"]), 2000);
        return run;
    }
    public static string cut(string s, int n)
    {
        return s.Length > n ? s.Substring(0, n) + " ..." : s;
    }
    public async Task<StepResult> Do(Step s, IList<StepResult> before, CancellationToken stop, bool redirect)
    {
        var r = new StepResult { Name = s.Name };
        var watch = Stopwatch.StartNew();
        // Mengisi variabel sambil mencatat apakah ada data tertutup yang ikut terbawa.
        Func<string, Func<string, string>, string> fill = (text, shape) => Template.Fill(text, name =>
        {
            if (name == "tanggal")
                return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (name == "waktu")
                return DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (name.StartsWith("rahasia.", StringComparison.OrdinalIgnoreCase))
            {
                string v;
                if (!vault.Secrets.TryGetValue(name.Substring(8), out v))
                    throw new InvalidOperationException("Rahasia “" + name.Substring(8) + "” belum ada.");
                return shape(v);
            }
            int dot = name.IndexOf('.');
            string key = dot < 0 ? "text" : name.Substring(dot + 1);
            var from = before.LastOrDefault(b => b.Name.Equals(dot < 0 ? name : name.Substring(0, dot), StringComparison.OrdinalIgnoreCase));
            if (from == null)
                throw new InvalidOperationException("{{" + name + "}} tidak ditemukan.");
            r.Private |= from.Private;
            return shape(from.Value(key));
        });
        Func<string, string> plain = v => v;
        try
        {
            if (Condition.Lines(s["if"]).Any(c => !Condition.Holds(c, l => fill(l, plain), x => fill(x, plain))))
            {
                r.Skipped = true;
                return r;
            }
            int limit, wait = Int32.TryParse(s["timeout"], out limit) ? limit : s.Type == "command" ? 300 : s.Type == "ai" ? 600 : 30;
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                timer.CancelAfter(TimeSpan.FromSeconds(wait));
                try
                {
                    switch (s.Type)
                    {
                        case "http":
                            await http(s, r, fill, timer.Token, redirect);
                            break;
                        case "query":
                            var c = vault.Connections[s["connection"]];
                            r.Private = !c.Cloud;
                            string sql = fill(s["sql"], plain);
                            int max = Int32.TryParse(s["rows"], out limit) ? limit : 200;
                            await Task.Run(() => Sql.Run(c, sql, max, wait, r, timer.Token));
                            break;
                        case "command":
                            await command(s, r, fill, timer.Token);
                            break;
                        case "ai":
                            string prompt = fill(s["prompt"], plain);
                            if (r.Private && Cloud())
                                throw new InvalidOperationException("Hasil query ini belum diizinkan dikirim ke AI cloud. Ubah izinnya di Koneksi dan rahasia, atau pakai model lokal.");
                            r["text"] = await Pet.orStop(Ask(prompt), timer.Token);
                            break;
                        case "write":
                            write(s, r, fill(s["path"], plain), fill(s["content"], plain));
                            break;
                        case "open":
                            string said = Open(s["target"]);
                            r["text"] = Regex.Replace(said, @"^\[\w+\]\s*", "");
                            if (!said.StartsWith("[senang]"))
                                throw new InvalidOperationException(r["text"]);
                            break;
                        case "notify":
                            r["text"] = fill(s["message"], plain);
                            break;
                        default:
                            throw new InvalidOperationException("Jenis langkah “" + s.Type + "” tidak dikenal.");
                    }
                }
                catch (Exception) when (timer.IsCancellationRequested) { throw new InvalidOperationException(stop.IsCancellationRequested ? "Dihentikan." : "Melewati batas waktu " + wait + " detik."); }
            }
            r["ms"] = watch.ElapsedMilliseconds.ToString();
            foreach (string c in Condition.Lines(s["expect"]))
                if (!Condition.Holds(c, l => l.Contains("{{") ? fill(l, plain) : r.Value(l), x => fill(x, plain)))
                    throw new InvalidOperationException("Tidak sesuai harapan: " + c + ".");
            if (s["expect"] == "" && s.Type == "http" && Int32.Parse(r["status"]) >= 400)
                throw new InvalidOperationException("Server menjawab " + r["status"] + ".");
            if (s["expect"] == "" && s.Type == "command" && r["exit"] != "0")
                throw new InvalidOperationException("Perintah selesai dengan kode " + r["exit"] + ".");
        }
        catch (Exception e) when (!(e is OutOfMemoryException))
        {
            r.Ok = false;
            var why = e is HttpRequestException && e.InnerException != null ? e.InnerException : e;
            r.Error = cut(vault.Mask(Regex.Replace(why.Message, @"\s+", " ")), 400);
        }
        r["ms"] = watch.ElapsedMilliseconds.ToString();
        r["text"] = vault.Mask(r["text"]);
        if (r.Has("value"))
            r["value"] = vault.Mask(r["value"]);
        return r;
    }
    static async Task http(Step s, StepResult r, Func<string, Func<string, string>, string> fill, CancellationToken stop, bool redirect)
    {
        string all = s["url"] + s["headers"] + s["body"];
        // Token tidak boleh ikut terbawa ke server lain lewat pengalihan alamat.
        bool follow = redirect && s["headers"] == "" && s["body"] == "" && !Template.Names(all).Any(n => n.StartsWith("rahasia.", StringComparison.OrdinalIgnoreCase));
        using (var client = TestHandler != null ? new HttpClient(TestHandler, false) : new HttpClient(new HttpClientHandler { AllowAutoRedirect = follow, UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate }))
        using (var req = new HttpRequestMessage(new HttpMethod(s["method"] == "" ? "GET" : s["method"].ToUpperInvariant()), fill(s["url"].Trim(), Uri.EscapeDataString)))
        {
            client.Timeout = Timeout.InfiniteTimeSpan;
            string body = s["body"], type = null;
            if (body != "")
            {
                bool json = body.TrimStart().StartsWith("{") && !body.TrimStart().StartsWith("{{") || body.TrimStart().StartsWith("[");
                body = fill(body, v => json ? Json.Quote(v).Substring(1, Json.Quote(v).Length - 2) : v);
                type = json ? "application/json" : "text/plain";
            }
            foreach (string line in s["headers"].Split('\n').Where(l => l.Trim() != ""))
            {
                int colon = line.IndexOf(':');
                if (colon < 1)
                    throw new InvalidOperationException("Tulis header sebagai Nama: nilai, satu per baris.");
                string name = line.Substring(0, colon).Trim(), value = Regex.Replace(fill(line.Substring(colon + 1), v => v), @"[\r\n]+", " ").Trim();
                if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    type = value;
                else if (!req.Headers.TryAddWithoutValidation(name, value))
                    throw new InvalidOperationException("Header " + name + " tidak bisa dipakai.");
            }
            if (body != "")
            {
                req.Content = new StringContent(body, new UTF8Encoding(false));
                req.Content.Headers.Remove("Content-Type");
                req.Content.Headers.TryAddWithoutValidation("Content-Type", type.Contains("charset") || !type.Contains("json") && !type.StartsWith("text") ? type : type + "; charset=utf-8");
            }
            if (!req.Headers.UserAgent.Any())
                req.Headers.TryAddWithoutValidation("User-Agent", "Bamboo");
            var watch = Stopwatch.StartNew();
            using (var reply = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false))
            {
                r["status"] = ((int)reply.StatusCode).ToString();
                using (stop.Register(reply.Dispose))
                using (var stream = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var buffer = new char[8192];
                    var text = new StringBuilder();
                    int n;
                    while (text.Length <= StepResult.Limit && (n = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                        text.Append(buffer, 0, n);
                    r["text"] = (int)reply.StatusCode / 100 == 3 && reply.Headers.Location != null ? "Dialihkan ke " + reply.Headers.Location : text.ToString();
                }
            }
        }
    }
    async Task command(Step s, StepResult r, Func<string, Func<string, string>, string> fill, CancellationToken stop)
    {
        string folder = Environment.ExpandEnvironmentVariables(fill(s["folder"], v => v));
        if (folder == "")
            folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!Path.IsPathRooted(folder) || !Directory.Exists(folder))
            throw new InvalidOperationException("Folder " + folder + " tidak ditemukan.");
        var info = new ProcessStartInfo("cmd.exe") { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false) };
        // Rahasia lewat variabel lingkungan, jadi tidak terlihat di daftar proses.
        int count = 0;
        string line = Regex.Replace(fill(Regex.Replace(s["command"], @"\{\{\s*rahasia\.([^{}]+?)\s*\}\}", m =>
        {
            string v;
            if (!vault.Secrets.TryGetValue(m.Groups[1].Value, out v))
                throw new InvalidOperationException("Rahasia “" + m.Groups[1].Value + "” belum ada.");
            string name = "BAMBOO_SECRET_" + ++count;
            info.EnvironmentVariables[name] = v;
            return "%" + name + "%";
        }, RegexOptions.IgnoreCase), v => v).Trim(), @"\s*\r?\n\s*", " && ");
        // chcp baru berlaku untuk cmd berikutnya. Lewat !..! baris aslinya tidak ikut diurai oleh cmd pertama.
        info.EnvironmentVariables["BAMBOO_LINE"] = line;
        info.Arguments = "/d /v:on /s /c \"chcp 65001>nul & cmd /d /v:off /s /c \"!BAMBOO_LINE!\"\"";
        string input = fill(s["input"], v => v);
        using (var process = new Process { StartInfo = info })
        {
            var text = new StringBuilder();
            int open = 2;
            var closed = new TaskCompletionSource<bool>();
            DataReceivedEventHandler take = (o, e) =>
            {
                if (e.Data == null)
                {
                    if (Interlocked.Decrement(ref open) == 0)
                        closed.TrySetResult(true);
                    return;
                }
                lock (text)
                    if (text.Length < StepResult.Limit)
                        text.Append(e.Data).Append('\n');
            };
            process.OutputDataReceived += take;
            process.ErrorDataReceived += take;
            process.Start();
            Interlocked.Increment(ref live);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await Task.Run(async () =>
            {
                try
                {
                    if (input != "" && !stop.IsCancellationRequested)
                    {
                        byte[] data = new UTF8Encoding(false).GetBytes(input);
                        await process.StandardInput.BaseStream.WriteAsync(data, 0, data.Length, stop);
                    }
                    process.StandardInput.Close();
                }
                catch (Exception e) when (e is IOException || e is OperationCanceledException) { }
                try
                {
                while (!process.WaitForExit(100))
                    if (stop.IsCancellationRequested)
                    {
                        using (var kill = Process.Start(new ProcessStartInfo("taskkill.exe", "/T /F /PID " + process.Id) { UseShellExecute = false, CreateNoWindow = true }))
                            kill.WaitForExit(5000);
                        break;
                    }
                }
                finally { Interlocked.Decrement(ref live); }
            });
            // Proses anak yang tetap hidup bisa menahan keluarannya, jadi tunggu sebentar saja.
            await Task.WhenAny(closed.Task, Task.Delay(2000));
            stop.ThrowIfCancellationRequested();
            r["exit"] = process.ExitCode.ToString();
            lock (text)
                r["text"] = text.ToString().Trim();
        }
    }
    void write(Step s, StepResult r, string path, string content)
    {
        path = Environment.ExpandEnvironmentVariables(path.Trim());
        if (!Path.IsPathRooted(path))
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Bamboo", path);
        path = Path.GetFullPath(path);
        if (path.StartsWith(guarded, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Folder pengaturan Bamboo tidak boleh ditulis oleh pipeline.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if (s["mode"] == "append")
            File.AppendAllText(path, content + "\r\n", new UTF8Encoding(false));
        else
            Files.Replace(path, new UTF8Encoding(false).GetBytes(content));
        r["path"] = path;
        r["text"] = "Tersimpan di " + path;
    }
}

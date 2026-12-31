using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// JSON dengan indentasi supaya file pipeline enak dibaca dan diubah di editor teks.
static class Json
{
    static readonly JavaScriptSerializer reader = new JavaScriptSerializer { MaxJsonLength = 20000000 };
    public static Dictionary<string, object> Object(string text)
    {
        try
        {
            var o = reader.DeserializeObject(String.IsNullOrWhiteSpace(text) ? "{}" : text) as Dictionary<string, object>;
            if (o == null)
                throw new InvalidOperationException("Isi JSON harus berupa objek.");
            return new Dictionary<string, object>(o, StringComparer.OrdinalIgnoreCase);
        }
        catch (ArgumentException e) { throw new InvalidOperationException("JSON tidak valid. " + Regex.Replace(e.Message, @"\s*\(\d+\):.*$", "", RegexOptions.Singleline)); }
    }
    public static string Quote(string s)
    {
        var b = new StringBuilder("\"");
        foreach (char c in s ?? "")
            if (c == '"' || c == '\\')
                b.Append('\\').Append(c);
            else if (c == '\n')
                b.Append("\\n");
            else if (c == '\r')
                b.Append("\\r");
            else if (c == '\t')
                b.Append("\\t");
            else if (c < 32)
                b.Append("\\u").Append(((int)c).ToString("x4"));
            else
                b.Append(c);
        return b.Append('"').ToString();
    }
    public static string Write(object o, bool pretty = true, int depth = 0)
    {
        string line = pretty ? "\n" + new string(' ', depth * 2 + 2) : "", end = pretty ? "\n" + new string(' ', depth * 2) : "", colon = pretty ? ": " : ":";
        if (o == null)
            return "null";
        if (o is string)
            return Quote((string)o);
        if (o is bool)
            return (bool)o ? "true" : "false";
        var map = o as IDictionary;
        if (map != null)
            return map.Count == 0 ? "{}" : "{" + String.Join(",", map.Keys.Cast<object>().Select(k => line + Quote(k.ToString()) + colon + Write(map[k], pretty, depth + 1))) + end + "}";
        var list = o as IEnumerable;
        if (list != null)
            return "[" + String.Join(",", list.Cast<object>().Select(v => line + Write(v, pretty, depth + 1))) + end + "]";
        return Convert.ToString(o, CultureInfo.InvariantCulture);
    }
    public static string Text(object o)
    {
        return o == null ? "" : o is string ? (string)o : o is bool ? ((bool)o ? "ya" : "tidak") : o is IDictionary || o is IEnumerable ? Write(o, false) : Convert.ToString(o, CultureInfo.InvariantCulture);
    }
}

// Satu langkah. Semua nilainya teks supaya mudah ditulis orang maupun model AI.
sealed class Step
{
    public readonly Dictionary<string, string> Args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string this[string key]
    {
        get
        {
            string v;
            return Args.TryGetValue(key, out v) ? v : "";
        }
        set
        {
            if (String.IsNullOrEmpty(value))
                Args.Remove(key);
            else
                Args[key] = value;
        }
    }
    public string Type
    {
        get
        {
            return this["type"].ToLowerInvariant();
        }
    }
    public string Name
    {
        get
        {
            return this["name"];
        }
    }
    // Isi utama langkah, dipakai di dialog izin dan daftar.
    public static readonly Dictionary<string, string[]> Fields = new Dictionary<string, string[]>
    {
        { "http", new[] { "url", "method", "headers", "body", "timeout" } },
        { "query", new[] { "connection", "sql", "rows", "timeout" } },
        { "command", new[] { "command", "folder", "input", "timeout" } },
        { "ai", new[] { "prompt" } },
        { "write", new[] { "path", "content", "mode" } },
        { "open", new[] { "target" } },
        { "notify", new[] { "message" } }
    };
    static readonly string[] common = { "type", "name", "if", "expect", "on_fail" };
    public static Step From(IDictionary<string, object> map)
    {
        var s = new Step();
        foreach (var kv in map)
            s[kv.Key.ToLowerInvariant()] = kv.Key.ToLowerInvariant() == "headers" && kv.Value is IDictionary<string, object> ? String.Join("\n", ((IDictionary<string, object>)kv.Value).Select(h => h.Key + ": " + Json.Text(h.Value))) : Json.Text(kv.Value);
        return s;
    }
    public string Describe()
    {
        string[] fields;
        var b = new StringBuilder(Name + " · " + Label);
        if (!Fields.TryGetValue(Type, out fields))
            return b.ToString();
        foreach (string f in fields.Concat(new[] { "if", "expect", "on_fail" }).Where(f => this[f] != ""))
            b.Append("\n   " + f + ": " + this[f].Replace("\n", "\n      "));
        return b.ToString();
    }
    public string Label
    {
        get
        {
            switch (Type)
            {
                case "http": return "memanggil API";
                case "query": return Sql.ReadOnly(this["sql"]) ? "membaca database" : "MENGUBAH database";
                case "command": return "menjalankan perintah";
                case "ai": return "bertanya ke AI";
                case "write": return "menulis file";
                case "open": return "membuka aplikasi atau situs";
                case "notify": return "memberi tahu";
            }
            return Type;
        }
    }
    public static bool Known(string key, string type)
    {
        string[] fields;
        return common.Contains(key) || Fields.TryGetValue(type, out fields) && fields.Contains(key);
    }
}

sealed class Pipeline
{
    public string Name = "", About = "", When = "", Notify = "berubah";
    public bool Active = true;
    public List<Step> Steps = new List<Step>();
    public static readonly string[] Notices = { "berubah", "selalu", "gagal" };

    public string Slug
    {
        get
        {
            return Slugify(Name);
        }
    }
    public static string Slugify(string name)
    {
        string s = Regex.Replace(name.ToLowerInvariant(), @"[^\p{L}\p{Nd}]+", "-").Trim('-');
        return Regex.IsMatch(s, @"^(con|prn|aux|nul|com\d|lpt\d)$") ? s + "-" : s;
    }
    // Izin berlaku untuk isi ini saja. Mengubah langkah atau jadwal membuat izinnya gugur.
    public string Hash
    {
        get
        {
            string body = Name + "\n" + When + "\n" + Json.Write(Steps.Select(s => s.Args.OrderBy(a => a.Key, StringComparer.Ordinal).ToDictionary(a => a.Key.ToLowerInvariant(), a => a.Value)), false);
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(body))).Replace("-", "");
        }
    }
    public static Pipeline Parse(string text)
    {
        return From(Json.Object(text));
    }
    public static Pipeline From(IDictionary<string, object> o)
    {
        Func<string, string> get = k => o.ContainsKey(k) ? Json.Text(o[k]).Trim() : "";
        var p = new Pipeline { Name = get("name"), About = get("about"), When = get("schedule"), Active = !(o.ContainsKey("active") && get("active") == "tidak") };
        if (get("notify") != "")
            p.Notify = get("notify").ToLowerInvariant();
        object raw = o.ContainsKey("steps") ? o["steps"] : null;
        // Sebagian model lokal mengirim daftar langkah sebagai teks JSON.
        if (raw is string)
            raw = Json.Object("{\"steps\":" + raw + "}")["steps"];
        var list = raw as object[];
        if (list == null)
            throw new InvalidOperationException("Isi “steps” harus berupa daftar langkah.");
        foreach (object item in list)
        {
            var map = item as IDictionary<string, object>;
            if (map == null)
                throw new InvalidOperationException("Setiap langkah harus berupa objek.");
            var s = Step.From(map);
            if (s.Name == "")
                s["name"] = "langkah" + (p.Steps.Count + 1);
            p.Steps.Add(s);
        }
        return p;
    }
    public string ToJson()
    {
        return Json.Write(new Dictionary<string, object> { { "name", Name }, { "about", About }, { "schedule", When }, { "notify", Notify }, { "active", Active }, { "steps", Steps.Select(s => s.Args).ToList() } }) + "\n";
    }
    public string Describe()
    {
        return "Jadwal: " + (When == "" ? "dijalankan manual" : When) + "\n\n" + String.Join("\n\n", Steps.Select((s, i) => (i + 1) + ". " + s.Describe()));
    }
    // Kosong berarti siap disimpan.
    public string Check(Vault vault)
    {
        var bad = new List<string>();
        if (Slug == "" || Name.Length > 60)
            bad.Add("Nama pipeline wajib diisi, paling panjang 60 karakter.");
        if (!Notices.Contains(Notify))
            bad.Add("notify harus berubah, selalu, atau gagal.");
        if (Steps.Count == 0 || Steps.Count > 30)
            bad.Add("Pipeline perlu 1 sampai 30 langkah.");
        try
        {
            Schedule.Parse(When);
        }
        catch (InvalidOperationException e) { bad.Add(e.Message); }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in Steps)
        {
            string error = CheckStep(s, vault, seen);
            if (error != "")
                bad.Add(s.Name + ": " + error);
            if (!seen.Add(s.Name))
                bad.Add("Nama langkah “" + s.Name + "” dipakai dua kali.");
        }
        return String.Join("\n", bad);
    }
    public static string CheckStep(Step s, Vault vault, ICollection<string> before)
    {
        string[] fields;
        if (!Step.Fields.TryGetValue(s.Type, out fields))
            return "jenis langkah harus salah satu dari " + String.Join(", ", Step.Fields.Keys) + ".";
        if (!Regex.IsMatch(s.Name, @"^[\p{L}_][\p{L}\p{Nd}_ -]{0,39}$"))
            return "nama langkah hanya boleh huruf, angka, spasi, garis, dan diawali huruf.";
        string need = s.Type == "query" ? "sql" : fields[0];
        if (s[need].Trim() == "")
            return "“" + need + "” wajib diisi.";
        var unknown = s.Args.Keys.Where(k => !Step.Known(k.ToLowerInvariant(), s.Type)).ToList();
        if (unknown.Count > 0)
            return "isian tidak dikenal: " + String.Join(", ", unknown) + ".";
        if (s.Type == "query" && !vault.Connections.ContainsKey(s["connection"]))
            return "koneksi “" + s["connection"] + "” belum ada. Tambahkan lewat Koneksi dan rahasia.";
        if (s.Type == "http" && !Regex.IsMatch(s["url"].Trim(), @"^https?://[^/{}\s?#]+([/?#]|$)", RegexOptions.IgnoreCase))
            return "url harus diawali http:// atau https:// dengan alamat server yang tertulis jelas.";
        if (s["method"] != "" && !Regex.IsMatch(s["method"], "^(GET|HEAD|POST|PUT|PATCH|DELETE|OPTIONS)$", RegexOptions.IgnoreCase))
            return "method tidak dikenal.";
        if (s["mode"] != "" && s["mode"] != "replace" && s["mode"] != "append")
            return "mode harus replace atau append.";
        if (s["on_fail"] != "" && s["on_fail"] != "stop" && s["on_fail"] != "continue")
            return "on_fail harus stop atau continue.";
        int n;
        foreach (string k in new[] { "timeout", "rows" })
            if (s[k] != "" && (!Int32.TryParse(s[k], out n) || n < 1 || n > (k == "rows" ? 5000 : 3600)))
                return k + " harus angka yang wajar.";
        foreach (string k in new[] { "if", "expect" })
            foreach (string line in Condition.Lines(s[k]))
                if (!Condition.Valid(line, k == "expect"))
                    return "syarat “" + line + "” tidak terbaca. Contoh expect: status = 200. Contoh if: {{cek.ok}} = tidak.";
        foreach (var arg in s.Args)
            foreach (string name in Template.Names(arg.Value))
            {
                if (Template.IsClock(name))
                    continue;
                if (name.StartsWith("rahasia.", StringComparison.OrdinalIgnoreCase))
                {
                    if (!vault.Secrets.ContainsKey(name.Substring(8)))
                        return "rahasia “" + name.Substring(8) + "” belum ada. Tambahkan lewat Koneksi dan rahasia.";
                    if (arg.Key != "headers" && arg.Key != "body" && arg.Key != "url" && arg.Key != "command")
                        return "rahasia hanya boleh dipakai di url, headers, body, atau command.";
                    continue;
                }
                // Hasil langkah lain tidak boleh menyusun perintah atau SQL, karena isinya bisa datang dari luar.
                if (arg.Key == "command" || arg.Key == "sql" || arg.Key == "path" || arg.Key == "folder" || arg.Key == "connection" || arg.Key == "target")
                    return "hasil langkah lain tidak boleh dipakai di “" + arg.Key + "”." + (arg.Key == "command" ? " Kirim lewat “input”, yang diterima perintah dari stdin." : "");
                string step = name.Split('.')[0];
                if (!before.Contains(step, StringComparer.OrdinalIgnoreCase))
                    return "{{" + name + "}} menunjuk langkah yang belum ada sebelumnya.";
            }
        return "";
    }
}

// Jadwal dalam bahasa sehari-hari: "setiap 5 menit", "setiap hari jam 08.00", "hari kerja jam 8 dan 17", "setiap senin jam 9".
sealed class Schedule
{
    static readonly string[] days = { "minggu", "senin", "selasa", "rabu", "kamis", "jumat", "sabtu" };
    public TimeSpan Every;
    readonly HashSet<DayOfWeek> on = new HashSet<DayOfWeek>();
    readonly List<TimeSpan> at = new List<TimeSpan>();

    // null berarti hanya dijalankan manual.
    public static Schedule Parse(string text)
    {
        string a = text.Trim().ToLowerInvariant().Replace("jum'at", "jumat");
        if (a == "" || a == "manual")
            return null;
        var s = new Schedule();
        var m = Regex.Match(a, @"^(?:setiap|tiap)\s+(\d{1,4})?\s*(menit|jam)$");
        if (m.Success)
        {
            int n = m.Groups[1].Success ? Int32.Parse(m.Groups[1].Value) : 1;
            s.Every = m.Groups[2].Value == "jam" ? TimeSpan.FromHours(n) : TimeSpan.FromMinutes(n);
            if (n < 1 || s.Every > TimeSpan.FromDays(7))
                throw new InvalidOperationException("Jarak jadwal harus 1 menit sampai 7 hari.");
            return s;
        }
        m = Regex.Match(a, @"^(?:setiap\s+|tiap\s+)?(?<d>hari kerja|hari|(?:(?:hari\s+)?(?:minggu|senin|selasa|rabu|kamis|jumat|sabtu)(?:\s*,\s*|\s+dan\s+)?)+)\s*,?\s*(?:jam|pukul)\s+(?<t>.+)$");
        if (!m.Success)
            throw new InvalidOperationException("Jadwal “" + text + "” tidak terbaca. Contohnya: setiap 5 menit, setiap hari jam 08.00, hari kerja jam 8, setiap senin jam 9.");
        string d = m.Groups["d"].Value;
        for (int i = 0; i < 7; i++)
            if (d == "hari" || d == "hari kerja" && i > 0 && i < 6 || d.Contains(days[i]))
                s.on.Add((DayOfWeek)i);
        foreach (string part in Regex.Split(m.Groups["t"].Value, @"\s*,\s*|\s+dan\s+"))
        {
            var t = Regex.Match(part.Trim(), @"^(?:jam\s+|pukul\s+)?(\d{1,2})(?:[.:](\d{2}))?(?:\s*(pagi|siang|sore|malam))?$");
            int h = t.Success ? Int32.Parse(t.Groups[1].Value) : 99, min = t.Groups[2].Success ? Int32.Parse(t.Groups[2].Value) : 0;
            string p = t.Groups[3].Value;
            if (h < 12 && (p == "sore" || p == "malam" || p == "siang" && h < 10))
                h += 12;
            else if (h == 12 && p == "malam")
                h = 0;
            if (h > 23 || min > 59)
                throw new InvalidOperationException("Jam “" + part + "” pada jadwal tidak terbaca.");
            s.at.Add(new TimeSpan(h, min, 0));
        }
        return s;
    }
    public DateTime Next(DateTime after)
    {
        if (Every > TimeSpan.Zero)
            return after + Every;
        return Enumerable.Range(0, 8).SelectMany(i => at.Select(t => after.Date.AddDays(i) + t)).Where(t => t > after && on.Contains(t.DayOfWeek)).Min();
    }
    // last adalah waktu terakhir berjalan. Jadwal harian yang terlewat disusulkan hanya di hari yang sama.
    public bool Due(DateTime last, DateTime now)
    {
        if (last > now)
            last = now;
        if (Every == TimeSpan.Zero && last < now.Date)
            last = now.Date.AddSeconds(-1);
        return Next(last) <= now;
    }
}

sealed class Connection
{
    public string Kind = "", Text = "";
    // Izin mengirim isi hasil query ke layanan AI lewat internet.
    public bool Cloud;
}

// Kata sandi, token, koneksi, dan izin. Dienkripsi Windows untuk akun ini saja.
sealed class Vault
{
    public readonly Dictionary<string, string> Secrets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, Connection> Connections = new Dictionary<string, Connection>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> approved = new Dictionary<string, string>();
    readonly Dictionary<string, DateTime> since = new Dictionary<string, DateTime>();
    static readonly byte[] salt = Encoding.UTF8.GetBytes("Bamboo.Vault.1");
    readonly string file;
    bool broken;

    public Vault(string path)
    {
        file = path;
        if (!File.Exists(file))
            return;
        try
        {
            var o = Json.Object(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file), salt, DataProtectionScope.CurrentUser)));
            foreach (var kv in (Dictionary<string, object>)o["secrets"])
                Secrets[kv.Key] = (string)kv.Value;
            foreach (var kv in (Dictionary<string, object>)o["connections"])
            {
                var c = (Dictionary<string, object>)kv.Value;
                Connections[kv.Key] = new Connection { Kind = (string)c["kind"], Text = (string)c["text"], Cloud = (bool)c["cloud"] };
            }
            foreach (var kv in (Dictionary<string, object>)o["approved"])
                approved[kv.Key] = (string)kv.Value;
            foreach (var kv in (Dictionary<string, object>)o["since"])
                since[kv.Key] = DateTime.ParseExact((string)kv.Value, "s", CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is CryptographicException || e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is KeyNotFoundException || e is InvalidCastException || e is FormatException) { broken = true; }
    }
    public bool Broken
    {
        get
        {
            return broken;
        }
    }
    public void Save()
    {
        // Jangan menimpa brankas yang gagal dibaca, isinya mungkin masih bisa diselamatkan.
        if (broken)
            throw new InvalidOperationException("File rahasia tidak bisa dibuka di akun Windows ini. Pindahkan " + file + " untuk memulai yang baru.");
        string text = Json.Write(new Dictionary<string, object> {
            { "secrets", Secrets },
            { "connections", Connections.ToDictionary(c => c.Key, c => (object)new Dictionary<string, object> { { "kind", c.Value.Kind }, { "text", c.Value.Text }, { "cloud", c.Value.Cloud } }) },
            { "approved", approved },
            { "since", since.ToDictionary(s => s.Key, s => s.Value.ToString("s", CultureInfo.InvariantCulture)) } }, false);
        Files.Replace(file, ProtectedData.Protect(Encoding.UTF8.GetBytes(text), salt, DataProtectionScope.CurrentUser));
    }
    public bool Approved(Pipeline p)
    {
        string hash;
        return approved.TryGetValue(p.Slug, out hash) && hash == p.Hash;
    }
    public void Approve(Pipeline p)
    {
        approved[p.Slug] = p.Hash;
        since[p.Slug] = DateTime.Now;
        Save();
    }
    public DateTime Since(Pipeline p)
    {
        DateTime t;
        return since.TryGetValue(p.Slug, out t) ? t : DateTime.Now;
    }
    public void Resume(Pipeline p)
    {
        since[p.Slug] = DateTime.Now;
        Save();
    }
    public void Forget(Pipeline p)
    {
        approved.Remove(p.Slug);
        since.Remove(p.Slug);
        Save();
    }
    // Nilai rahasia tidak pernah ikut ke layar, riwayat, atau AI.
    public string Mask(string text)
    {
        if (String.IsNullOrEmpty(text))
            return "";
        foreach (string v in Secrets.Values.Concat(Connections.Values.SelectMany(c => Sql.Passwords(c.Text))).Where(v => v.Length >= 4).OrderByDescending(v => v.Length))
            foreach (string shape in new[] { v, Uri.EscapeDataString(v), Json.Quote(v).Trim('"') }.Distinct())
                text = text.Replace(shape, "•••");
        return text;
    }
}

static class Files
{
    public static void Replace(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        if (File.Exists(path))
            File.Replace(temp, path, null);
        else
            File.Move(temp, path);
    }
}

sealed class PipelineStore
{
    public readonly List<Pipeline> Items = new List<Pipeline>();
    public readonly List<string> Errors = new List<string>();
    public readonly string Folder;
    string stamp;

    public PipelineStore(string folder)
    {
        Folder = folder;
        Refresh();
    }
    public string FileOf(Pipeline p)
    {
        return Path.Combine(Folder, p.Slug + ".json");
    }
    // Memuat ulang hanya kalau ada file yang berubah, misalnya setelah diubah di Notepad.
    public bool Refresh()
    {
        var files = Directory.Exists(Folder) ? new DirectoryInfo(Folder).GetFiles("*.json").OrderBy(f => f.Name).ToArray() : new FileInfo[0];
        string now = String.Join("|", files.Select(f => f.Name + f.LastWriteTimeUtc.Ticks + "," + f.Length));
        if (now == stamp)
            return false;
        stamp = now;
        Items.Clear();
        Errors.Clear();
        foreach (var f in files)
            try
            {
                var p = Pipeline.Parse(File.ReadAllText(f.FullName));
                if (!FileOf(p).Equals(f.FullName, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Nama di dalam file harus cocok dengan nama filenya.");
                Items.Add(p);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { Errors.Add(f.Name + ": " + e.Message); }
        return true;
    }
    public Pipeline Find(string name)
    {
        string slug = Pipeline.Slugify(name);
        return Items.FirstOrDefault(p => p.Slug == slug);
    }
    public void Save(Pipeline p)
    {
        Files.Replace(FileOf(p), new UTF8Encoding(false).GetBytes(p.ToJson()));
        stamp = null;
        Refresh();
    }
    public void Delete(Pipeline p)
    {
        File.Delete(FileOf(p));
        if (File.Exists(log(p)))
            File.Delete(log(p));
        stamp = null;
        Refresh();
    }
    string log(Pipeline p)
    {
        return Path.Combine(Folder, "riwayat", p.Slug + ".txt");
    }
    // Riwayat satu baris JSON per jalan, 100 terakhir.
    public void Record(Pipeline p, RunResult r)
    {
        var rows = History(p);
        rows.Add(r);
        Files.Replace(log(p), new UTF8Encoding(false).GetBytes(String.Join("\n", rows.Skip(Math.Max(0, rows.Count - 100)).Select(x => Json.Write(x.ToMap(), false))) + "\n"));
    }
    public List<RunResult> History(Pipeline p)
    {
        var rows = new List<RunResult>();
        if (File.Exists(log(p)))
            foreach (string line in File.ReadAllLines(log(p)).Where(l => l != ""))
                try
                {
                    rows.Add(RunResult.From(Json.Object(line)));
                }
                catch (Exception e) when (e is InvalidOperationException || e is KeyNotFoundException || e is InvalidCastException || e is FormatException) { }
        return rows;
    }
}

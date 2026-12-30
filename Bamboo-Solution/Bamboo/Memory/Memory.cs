using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;

sealed class MemoryBook
{
    public string Vault, Folder, Profile;
    public bool Active;
    public string Warning = "";
    static readonly Encoding utf = new UTF8Encoding(false);
    public class Turn
    {
        public DateTime When; public string User, Reply;
    }
    public List<Turn> rows = new List<Turn>();
    public List<string> facts = new List<string>();
    public static string Cut(string s, int n)
    {
        return s.Length > n ? s.Substring(0, n - 1) + "…" : s;
    }
    public static bool Sensitive(string t)
    {
        return Regex.IsMatch(t, @"(?i)\b(password|passwd|kata sandi|sandi|otp|pin|api[ _-]?key|token|bearer|secret|cvv|nik)\b|sk-[a-zA-Z0-9_-]{10,}|\b\d{13,19}\b");
    }
    static string Line(string s)
    {
        return Regex.Replace(s, @"\s+", " ").Trim().Replace("<", "＜").Replace(">", "＞").Replace("[", "［").Replace("]", "］").Replace("!\u005b", "! ［");
    }
    static void guard(string f)
    {
        if ((File.Exists(f) || Directory.Exists(f)) && (File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Tautan folder tidak didukung.");
    }
    public void Open(string root, bool create)
    {
        Active = false;
        facts.Clear();
        rows.Clear();
        Warning = "";
        Vault = Path.GetFullPath(root);
        Folder = Path.Combine(Vault, "Bamboo Memory");
        Profile = Path.Combine(Folder, "Profil.md");
        guard(Folder);
        string index = Path.Combine(Folder, "Bamboo.md");
        guard(index);
        if (!File.Exists(index))
        {
            if (!create || (Directory.Exists(Folder) && Directory.EnumerateFileSystemEntries(Folder).Any()))
                throw new IOException("Folder memori tidak tersedia atau sudah berisi catatan lain.");
            Directory.CreateDirectory(Folder);
            File.WriteAllText(index, "# Bamboo Memory 4\n\n[[Profil]] · [[Jurnal]]\n\nUbah daftar di Profil untuk mengoreksi ingatan. Catatan bertanggal menyimpan percakapan. Bamboo membaca 90 hari terakhir. Hapus baris percakapan lengkap dari jurnal untuk melupakannya.\n", utf);
            File.WriteAllText(Profile, "# Profil\n\nTambahkan satu fakta per baris dengan awalan tanda minus dan spasi.\n", utf);
            File.WriteAllText(Path.Combine(Folder, "Jurnal.md"), "# Jurnal percakapan\n", utf);
        }
        if (File.ReadLines(index).FirstOrDefault() != "# Bamboo Memory 4")
            throw new IOException("Folder ini bukan memori Bamboo.");
        Active = true;
        Load();
    }
    public void Load()
    {
        if (!Active)
            return;
        rows.Clear();
        facts.Clear();
        guard(Folder);
        guard(Profile);
        if (!Directory.Exists(Folder))
            throw new IOException();
        if (File.Exists(Profile))
            facts.AddRange(File.ReadLines(Profile).Where(s => s.StartsWith("- ") && !Sensitive(s)).Select(s => Cut(s.Substring(2).Trim(), 400)).Where(s => s != "").Take(500));
        var min = DateTime.Today.AddDays(-89);
        foreach (var file in Directory.GetFiles(Folder, "????-??-??.md").OrderBy(f => f))
        {
            DateTime day;
            if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) || day < min || day > DateTime.Today)
                continue;
            guard(file);
            if (new FileInfo(file).Length > 4000000)
                continue;
            Turn cur = null;
            foreach (string line in File.ReadLines(file))
            {
                DateTime when;
                if (line.StartsWith("## ") && DateTime.TryParseExact(line.Substring(3), "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out when))
                    cur = new Turn { When = day + when.TimeOfDay };
                else if (cur != null && line.StartsWith("**Kamu** "))
                    cur.User = line.Substring(9);
                else if (cur != null && line.StartsWith("**Bamboo** ") && !String.IsNullOrEmpty(cur.User))
                {
                    cur.Reply = line.Substring(11);
                    if (!Sensitive(cur.User + " " + cur.Reply))
                        rows.Add(cur);
                    cur = null;
                }
            }
        }
    }
    public void Remember(string fact)
    {
        guard(Folder);
        guard(Profile);
        fact = Cut(Line(fact), 400);
        if (fact == "" || Sensitive(fact))
            throw new InvalidOperationException("Jangan simpan kata sandi atau data pribadi sensitif.");
        if (facts.Contains(fact, StringComparer.OrdinalIgnoreCase))
            return;
        if (facts.Count >= 500)
            throw new InvalidOperationException("Rapikan Profil.md sebelum menambah ingatan.");
        File.AppendAllText(Profile, "\n- " + fact + "\n", utf);
        facts.Add(fact);
    }
    public void Save(DateTime when, string user, string reply)
    {
        if (!Active || Sensitive(user + " " + reply))
            return;
        guard(Folder);
        string d = when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), f = Path.Combine(Folder, d + ".md");
        guard(f);
        var turn = new Turn { User = Line(user), Reply = Cut(Line(reply), 3500), When = when };
        if (!File.Exists(f))
        {
            string j = Path.Combine(Folder, "Jurnal.md");
            guard(j);
            File.AppendAllText(j, "\n- [[" + d + "]]\n", utf);
            File.WriteAllText(f, "# " + d + "\n\n[[Bamboo]] · [[Jurnal]]\n", utf);
        }
        File.AppendAllText(f, "\n## " + when.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "\n**Kamu** " + turn.User + "\n\n**Bamboo** " + turn.Reply + "\n", utf);
        rows.Add(turn);
    }
    public static string Period(DateTime t)
    {
        return t.Hour < 5 ? "dini hari" : t.Hour < 11 ? "pagi" : t.Hour < 15 ? "siang" : t.Hour < 18 ? "sore" : "malam";
    }
    public static string Topic(string s)
    {
        var dict = new[] { "database|postgres|sql|query|database", "pengembangan aplikasi|coding|ngoding|debug|programmer|deploy|backend|api", "rapat|rapat|meeting|agenda", "belajar|belajar|kuliah|tesis|ujian|riset", "menulis|artikel|menulis|tulisan", "Bamboo|bamboo|panda", "olahraga|olahraga|jogging|lari pagi" };
        foreach (var x in dict)
        {
            int n = x.IndexOf('|');
            if (Regex.IsMatch(s, "(?i)\\b(" + x.Substring(n + 1) + ")\\b"))
                return x.Substring(0, n);
        }
        return "";
    }
    public string Patterns()
    {
        var recent = rows.Where(r => r.When.Date >= DateTime.Today.AddDays(-29)).ToList();
        var output = new List<string>();
        var blocks = recent.GroupBy(r => Period(r.When)).Select(g => new { p = g.Key, n = g.Select(t => t.When.Date).Distinct().Count() }).OrderByDescending(a => a.n).FirstOrDefault();
        if (blocks != null && blocks.n >= 3)
            output.Add("Kita mengobrol pada " + blocks.p + " hari sebanyak " + blocks.n + " hari berbeda.");
        foreach (var g in recent.GroupBy(r => Topic(r.User)).Where(g => g.Key != "").OrderByDescending(g => g.Select(t => t.When.Date).Distinct().Count()).Take(2))
        {
            int n = g.Select(t => t.When.Date).Distinct().Count();
            if (n >= 3)
                output.Add("Kamu membahas " + g.Key + " pada " + n + " hari berbeda.");
        }
        return String.Join(" ", output);
    }
    static string[] words(string t)
    {
        return Regex.Split(t.ToLowerInvariant(), @"[^\p{L}\d]+").Where(s => s.Length >= 3 && !" aku kamu saya apa kita yang dan ada itu tadi kemarin ingat pernah masih tentang mas ".Contains(" " + s + " ")).Distinct().Take(18).ToArray();
    }
    public string Recall(string q, bool detail)
    {
        string[] keys = q == "kemarin" ? new string[0] : words(q);
        Func<string, int> score = s => keys.Count(k => s.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
        var items = facts.AsEnumerable().Reverse().Where(f => !detail || keys.Length == 0 || score(f) > 0).OrderByDescending(score).Take(6).Select(f => "• " + Cut(f, 180));
        var list = rows.AsEnumerable().Reverse();
        if (q.ToLowerInvariant().Contains("kemarin"))
            list = list.Where(r => r.When.Date == DateTime.Today.AddDays(-1));
        var turns = list.Where(r => !detail || keys.Length == 0 || score(r.User + " " + r.Reply) > 0).OrderByDescending(r => score(r.User) * 2 + score(r.Reply)).Take(3).Select(r => r.When.ToString("dd MMM HH:mm") + " — Kamu: " + Cut(r.User, 200) + " / Bamboo: " + Cut(r.Reply, 180));
        if (detail && q.Contains("kemarin"))
            return String.Join("\n", turns);
        return String.Join("\n", items.Concat(turns));
    }
}

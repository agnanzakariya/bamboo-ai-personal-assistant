using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed class Reminder
{
    public DateTime When; public string Text;
}

// Memahami waktu pengingat dalam bahasa Indonesia sehari-hari.
static class Clock
{
    static readonly CultureInfo id = CultureInfo.GetCultureInfo("id-ID");
    const string relative = @"\b(?:(?<n>\d{1,4}|satu|dua|tiga|lima|sepuluh|setengah)\s*(?<u>detik|menit|mnt|jam)|(?<one>semenit|sejam))\b(?:\s+lagi)?";
    const string absolute = @"(?<!\d\s*)\b(?:jam|pukul)\s*(?<h>\d{1,2})(?:[.:](?<m>\d{2}))?(?:\s*(?<p>pagi|siang|sore|malam))?\b";

    // null berarti waktunya tidak ditemukan atau tidak valid. rest berisi teks tanpa keterangan waktu.
    public static DateTime? Parse(string text, DateTime now, out string rest)
    {
        rest = text;
        var options = RegexOptions.IgnoreCase;
        var at = Regex.Match(text, absolute, options);
        if (at.Success)
        {
            int h = Int32.Parse(at.Groups["h"].Value), m = at.Groups["m"].Success ? Int32.Parse(at.Groups["m"].Value) : 0;
            string part = at.Groups["p"].Value.ToLowerInvariant();
            if (h > 23 || m > 59)
                return null;
            if (h < 12 && (part == "sore" || part == "malam" || part == "siang" && h < 10))
                h += 12;
            else if (h == 12 && part == "malam")
                h = 24;
            bool tomorrow = Regex.IsMatch(text, @"\bbesok\b", options);
            var when = now.Date.AddDays(tomorrow ? 1 : 0).AddHours(h).AddMinutes(m);
            if (when <= now)
                when = part == "" && h < 12 && when.AddHours(12) > now ? when.AddHours(12) : when.AddDays(1);
            rest = Regex.Replace(text.Remove(at.Index, at.Length), @"\b(besok|hari ini|nanti)\b", " ", options);
            return when;
        }
        var spans = Regex.Matches(text, relative, options);
        if (spans.Count == 0)
            return null;
        double seconds = 0;
        foreach (Match s in spans)
        {
            string unit = s.Groups["u"].Value.ToLowerInvariant(), n = s.Groups["n"].Value.ToLowerInvariant();
            if (s.Groups["one"].Success)
            {
                seconds += s.Value.ToLowerInvariant().StartsWith("sejam") ? 3600 : 60;
                continue;
            }
            int word = Array.IndexOf(new[] { "satu", "dua", "tiga", "", "lima", "", "", "", "", "sepuluh" }, n);
            double value = n == "setengah" ? .5 : word >= 0 ? word + 1 : Int32.Parse(n);
            seconds += value * (unit == "jam" ? 3600 : unit == "detik" ? 1 : 60);
        }
        if (seconds < 1)
            return null;
        rest = Regex.Replace(Regex.Replace(text, relative, " ", options), @"\b(nanti|dalam)\b", " ", options);
        return now.AddSeconds(seconds);
    }
    public static string Say(DateTime when, DateTime now)
    {
        string day = when.Date == now.Date ? "" : when.Date == now.Date.AddDays(1) ? "besok " : when.ToString("dddd d MMMM ", id);
        return day + "pukul " + when.ToString(when.Second > 0 && when - now < TimeSpan.FromMinutes(2) ? "HH.mm.ss" : "HH.mm", CultureInfo.InvariantCulture);
    }
    public static string Date(DateTime t)
    {
        return t.ToString("dddd, d MMMM yyyy", id);
    }
}

// Perintah Windows yang dibaca langsung dari pesan pengguna. Aksi yang diusulkan model AI lewat Automation/Agent.cs, lengkap dengan izinnya.
partial class Pet
{
    readonly List<Reminder> reminders = new List<Reminder>();
    Dictionary<string, string> apps;
    string launched = "";
    double nextCheck;

    string reminderFile
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(pref), "pengingat.txt");
        }
    }
    void loadReminders()
    {
        reminders.Clear();
        if (!File.Exists(reminderFile))
            return;
        try
        {
            foreach (string line in File.ReadAllLines(reminderFile))
            {
                int tab = line.IndexOf('\t');
                DateTime when;
                if (tab > 0 && DateTime.TryParseExact(line.Substring(0, tab), "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out when))
                    reminders.Add(new Reminder { When = when, Text = line.Substring(tab + 1) });
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { append("Pengingat", "Daftar pengingat tidak bisa dibaca."); }
    }
    void saveReminders()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(reminderFile));
        File.WriteAllLines(reminderFile, reminders.OrderBy(r => r.When).Select(r => r.When.ToString("s", CultureInfo.InvariantCulture) + "\t" + r.Text));
    }
    // Dipanggil dari tick, cukup sekali per detik.
    void checkReminders()
    {
        if (now < nextCheck)
            return;
        nextCheck = now + 1;
        var due = reminders.Where(r => r.When <= DateTime.Now).OrderBy(r => r.When).ToList();
        if (due.Count == 0)
            return;
        reminders.RemoveAll(due.Contains);
        try
        {
            saveReminders();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { append("Pengingat", "Perubahan daftar belum tersimpan."); }
        string text = String.Join("\n", due.Select(r => (DateTime.Now - r.When > TimeSpan.FromMinutes(2) ? "Terlewat " + Clock.Say(r.When, DateTime.Now) + ": " : "") + r.Text));
        append("Bamboo", "⏰ " + text);
        play("dadah", 6);
        say("⏰ " + text, 120);
        if (!test)
            System.Media.SystemSounds.Exclamation.Play();
        if (reading)
            speak(text);
    }
    void launch(string file, string arguments = "")
    {
        launched = (file + " " + arguments).Trim();
        if (!test)
            using (Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true })) { }
    }
    // Daftar yang sama dengan menu Start, termasuk aplikasi dari Microsoft Store.
    Dictionary<string, string> installed()
    {
        if (apps != null)
            return apps;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        try
        {
            foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                found[(string)item.Name] = (string)item.Path;
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        return apps = found;
    }
    string open(string name)
    {
        string a = Regex.Replace(name.ToLowerInvariant(), @"^(aplikasi|program|folder|situs|website|web)\s+|\s+(dong|ya|sekarang|please)$", "").Trim();
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var known = new Dictionary<string, string>
        {
            { "notepad", "notepad.exe" }, { "catatan", "notepad.exe" }, { "kalkulator", "calc.exe" }, { "calculator", "calc.exe" }, { "paint", "mspaint.exe" },
            { "file explorer", "explorer.exe" }, { "explorer", "explorer.exe" }, { "task manager", "taskmgr.exe" }, { "pengaturan", "ms-settings:" }, { "settings", "ms-settings:" },
            { "pengaturan wifi", "ms-settings:network-wifi" }, { "wifi", "ms-settings:network-wifi" }, { "bluetooth", "ms-settings:bluetooth" }, { "pengaturan suara", "ms-settings:sound" }, { "kamera", "microsoft.windows.camera:" },
            { "dokumen", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) }, { "documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
            { "unduhan", Path.Combine(user, "Downloads") }, { "download", Path.Combine(user, "Downloads") }, { "downloads", Path.Combine(user, "Downloads") },
            { "gambar", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) }, { "musik", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) }, { "video", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) },
            { "desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) },
            { "youtube", "https://www.youtube.com" }, { "gmail", "https://mail.google.com" }, { "google", "https://www.google.com" }, { "google maps", "https://maps.google.com" }, { "google drive", "https://drive.google.com" }
        };
        try
        {
            string target;
            if (known.TryGetValue(a, out target))
            {
                launch(target);
                return "[senang] Oke, " + name + " kubuka.";
            }
            if (Regex.IsMatch(a, @"^(https?://)?[a-z0-9-]+(\.[a-z0-9-]+)*\.(com|net|org|id|io|dev|app|ai|co|me|tv|info|edu|gov)(/\S*)?$"))
            {
                launch(Regex.IsMatch(a, "^https?://") ? name.Trim() : "https://" + a);
                return "[senang] Oke, kubuka di browser.";
            }
            var best = a.Length < 2 ? null : installed().Keys.Where(k => k.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0 && !Regex.IsMatch(k, "uninstall|hapus instalan", RegexOptions.IgnoreCase))
                .OrderBy(k => k.Equals(a, StringComparison.OrdinalIgnoreCase) ? 0 : k.StartsWith(a, StringComparison.OrdinalIgnoreCase) ? 1 : Regex.IsMatch(k, @"\b" + Regex.Escape(a), RegexOptions.IgnoreCase) ? 2 : 3).ThenBy(k => k.Length).FirstOrDefault();
            if (best == null)
                return "[pikir] Aku tidak menemukan “" + name + "” di menu Start. Coba sebut nama aplikasinya persis.";
            launch("explorer.exe", "\"shell:AppsFolder\\" + installed()[best] + "\"");
            return "[senang] Oke, " + best + " kubuka.";
        }
        catch (Exception) { return "[sedih] Maaf, " + name + " belum bisa kubuka."; }
    }
    string remind(string text)
    {
        string rest;
        var when = Clock.Parse(text, DateTime.Now, out rest);
        if (when == null)
            return "[pikir] Kapan aku harus mengingatkan? Contohnya “ingatkan 10 menit lagi untuk minum” atau “ingatkan jam 15.30 rapat”.";
        rest = Regex.Replace(rest, @"\s+", " ").Trim(' ', ',', '.', '!');
        rest = Regex.Replace(rest, @"(?i)^(?:(?:saya|aku|untuk|buat|agar|supaya|bahwa|kalau|ada)\s+)+", "");
        rest = Regex.Replace(rest, @"(?i)^(?:saya|aku|untuk|buat|lagi)$|\s+(?:untuk|buat|lagi)$", "").Trim();
        if (rest == "")
            rest = "Waktunya habis!";
        if (rest.Length > 300 || reminders.Count >= 100)
            return "[pikir] Pengingatnya terlalu panjang atau daftarnya sudah penuh.";
        rest = Char.ToUpper(rest[0]) + rest.Substring(1);
        var item = new Reminder { When = when.Value, Text = rest };
        reminders.Add(item);
        try
        {
            saveReminders();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            reminders.Remove(item);
            return "[sedih] Pengingat belum bisa disimpan.";
        }
        return "[senang] Siap! Aku ingatkan " + Clock.Say(item.When, DateTime.Now) + ".\n“" + rest + "”";
    }
    string listReminders()
    {
        if (reminders.Count == 0)
            return "[diam] Belum ada pengingat. Coba “ingatkan 10 menit lagi untuk minum”.";
        int i = 0;
        return "[pikir] Pengingatmu:\n" + String.Join("\n", reminders.OrderBy(r => r.When).Select(r => ++i + ". " + Clock.Say(r.When, DateTime.Now) + " · " + r.Text)) + "\n\nHapus dengan “hapus pengingat 1”.";
    }
    string computer()
    {
        var lines = new List<string>();
        var power = SystemInformation.PowerStatus;
        if ((power.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && power.BatteryLifePercent <= 1)
            lines.Add("🔋 Baterai " + Math.Round(power.BatteryLifePercent * 100) + "%" + (power.PowerLineStatus == PowerLineStatus.Online ? ", tersambung listrik" : ""));
        var info = new Microsoft.VisualBasic.Devices.ComputerInfo();
        const double gb = 1 << 30;
        lines.Add("🧠 RAM terpakai " + ((info.TotalPhysicalMemory - info.AvailablePhysicalMemory) / gb).ToString("0.0") + " dari " + (info.TotalPhysicalMemory / gb).ToString("0.0") + " GB");
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            lines.Add("💾 Disk " + d.Name.TrimEnd('\\') + " sisa " + (d.AvailableFreeSpace / gb).ToString("0") + " GB");
        return "[senang] " + String.Join("\n", lines);
    }
    // Mengembalikan null jika pesan bukan perintah Windows.
    string assist(string message)
    {
        string text = Regex.Replace(message.Trim(), @"(?i)^(?:(?:hai|halo|hey|hei)\s+)?bamboo[,\s]+|^(?:tolong|coba|bisa)\s+", "");
        text = Regex.Replace(text, @"(?i)^tolong\s+", "").TrimEnd(' ', '.', '!', '?');
        string a = text.ToLowerInvariant();
        Match m;
        if (Regex.IsMatch(a, @"^(/bantuan|bantuan|help|(kamu |bamboo )?(bisa|dapat) (apa|ngapain)( aja| saja)?|apa (aja|saja )?yang (bisa )?kamu (bisa|lakukan|bantu).*)$"))
            return "[senang] Aku bisa bantu:\n• “ingatkan 10 menit lagi untuk minum”\n• “buka notepad” atau “buka folder unduhan”\n• “cari resep soto di google”\n• “cek komputer”\n• “jam berapa sekarang”\n• “ingat bahwa saya suka teh”\n• “daftar pipeline” atau “jalankan pipeline Cek API”\n\nDengan AI terhubung, aku juga bisa menyusun pipeline: “cek https://contoh.com setiap 5 menit, kabari kalau mati”.\n\nTekan Ctrl+Alt+B untuk memanggilku.";
        string pipeline = pipelineCommand(text);
        if (pipeline != null)
            return pipeline;
        if (Regex.IsMatch(a, @"^(/pengingat|(lihat |cek )?(daftar )?pengingat(ku)?( saya| aku)?)$"))
            return listReminders();
        m = Regex.Match(a, @"^(?:hapus|batalkan)\s+(semua\s+)?(?:pengingat|timer|alarm)(?:\s+(?:nomor\s+)?(\d{1,3}))?$");
        if (m.Success)
        {
            var sorted = reminders.OrderBy(r => r.When).ToList();
            int n = m.Groups[2].Success ? Int32.Parse(m.Groups[2].Value) : sorted.Count == 1 ? 1 : 0;
            if (sorted.Count == 0)
                return listReminders();
            if (!m.Groups[1].Success && (n < 1 || n > sorted.Count))
                return "[pikir] Pengingat nomor berapa?\n" + listReminders().Substring(8);
            reminders.RemoveAll(r => m.Groups[1].Success || r == sorted[n - 1]);
            try
            {
                saveReminders();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                loadReminders();
                return "[sedih] Perubahan belum bisa disimpan.";
            }
            return m.Groups[1].Success ? "[senang] Semua pengingat sudah kuhapus." : "[senang] Pengingat “" + sorted[n - 1].Text + "” sudah kuhapus.";
        }
        m = Regex.Match(text, @"(?i)^(?:ingatkan|ingetin|bangunkan|(?:buat|pasang|atur|setel|set)\s+(?:pengingat|timer|alarm)|pengingat|timer|alarm)\s+(?!bahwa)(.+)$");
        if (m.Success)
            return MemoryBook.Sensitive(m.Groups[1].Value) ? "[diam] Pengingat disimpan sebagai teks biasa. Tulis ulang tanpa informasi rahasia, ya." : remind(m.Groups[1].Value);
        m = Regex.Match(text, @"(?i)^(?:cari(?:kan)?|search|googling)\s+(.+?)(?:\s+(?:di|lewat|pakai)\s+(google|internet|web|youtube|maps|peta|google maps))$");
        if (!m.Success)
            m = Regex.Match(text, @"(?i)^(?:googling|search)\s+(.+)()$");
        if (m.Success)
        {
            string where = m.Groups[2].Value.ToLowerInvariant(), q = Uri.EscapeDataString(m.Groups[1].Value);
            try
            {
                launch(where == "youtube" ? "https://www.youtube.com/results?search_query=" + q : where.Contains("maps") || where == "peta" ? "https://www.google.com/maps/search/?api=1&query=" + q : "https://www.google.com/search?q=" + q);
                return "[senang] Hasil pencarian “" + m.Groups[1].Value + "” kubuka di browser.";
            }
            catch (Exception) { return "[sedih] Browser belum bisa kubuka."; }
        }
        m = Regex.Match(text, @"(?i)^(?:buka(?:kan|in)?|jalankan|luncurkan)\s+(.{2,80})$");
        if (m.Success)
            return open(m.Groups[1].Value);
        if (Regex.IsMatch(a, @"^((cek|status|info|kondisi)\s+(komputer|laptop|pc|sistem|baterai|ram|disk|penyimpanan)(ku)?|(sisa |berapa )*(baterai|penyimpanan)(nya|ku)?( berapa| tinggal berapa)?)$"))
            return computer();
        if (Regex.IsMatch(a, @"^(sekarang\s+)?(jam|pukul) berapa( ini| sekarang| ya)*$"))
            return "[senang] Sekarang pukul " + DateTime.Now.ToString("HH.mm", CultureInfo.InvariantCulture) + ".";
        if (Regex.IsMatch(a, @"^(sekarang |hari ini )?(hari apa|tanggal berapa)( ini| sekarang| hari ini| ya)*$"))
            return "[senang] Hari ini " + Clock.Date(DateTime.Now) + ".";
        return null;
    }
}

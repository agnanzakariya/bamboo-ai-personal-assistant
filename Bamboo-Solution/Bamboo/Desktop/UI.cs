using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

partial class Pet
{
    ChatWindow chat;
    Bubble bubble;
    readonly string[] names = { "Demo offline", "LM Studio", "Ollama", "OpenAI", "Claude" };
    int provider = 0; string model = "", key = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "", claudeKey = "";
    // Penyedia yang menerima pesan lewat internet. Cuplikan memori perlu izin terpisah.
    bool cloud
    {
        get
        {
            return provider >= 3;
        }
    }
    bool busy, whisper, reading;
    static readonly float dpi = screenScale();

    static float screenScale()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero))
            return g.DpiX / 96;
    }
    // Posisi panda memakai piksel layar, sedangkan jendela WPF memakai satuan 1/96 inci.
    static System.Windows.Rect units(Rectangle r)
    {
        return new System.Windows.Rect(r.X / dpi, r.Y / dpi, r.Width / dpi, r.Height / dpi);
    }
    Action bubbleClick;
    void say(string t, double seconds = 9, Action click = null)
    {
        bubbleClick = click;
        bubble.Set(t);
        hideAt = now + seconds;
        // Jika chat terbuka, pesannya sudah terlihat di sana.
        if (chat.IsVisible)
            return;
        pin();
        if (!bubble.IsVisible)
            bubble.Show();
        pin();
    }
    void pin()
    {
        bubble.PointAt((x + size * .47) / dpi, (y + size * .09) / dpi, units(area));
    }
    void positionChat()
    {
        chat.Place((x + size * .04) / dpi, (x + size * .86) / dpi, (y + size * .9) / dpi, units(area));
    }
    void openChat()
    {
        touch();
        bubble.Hide();
        if (!chat.IsVisible)
        {
            positionChat();
            chat.Show();
        }
        chat.Activate();
        chat.Input.Focus();
    }
    void append(string who, string text)
    {
        if (who == "Bamboo" || who == "Kamu")
            chat.Say(text, who == "Kamu");
        else
            chat.Note(who + " · " + text);
    }
    void welcome()
    {
        append("Bamboo", "Hai" + called() + "! 👋\nGimana harimu?");
        chat.Offer(new Chip("coffee", "Lumayan capek, nih"), new Chip(null, "Kamu bisa apa?"));
    }
    void setup()
    {
        bubble = new Bubble();
        bubble.Clicked += delegate
        {
            (bubbleClick ?? openChat)();
        };
        chat = new ChatWindow(new[]
        {
            new Chip(null, "Pipeline", pipelinePanel),
            new Chip(null, "Koneksi dan rahasia", vaultPanel),
            new Chip(null, "Atur AI", settings),
            new Chip(null, "Memori", memoryPanel),
            new Chip(null, "Daftar pengingat", delegate { send("daftar pengingat"); }),
            new Chip(null, "Bersihkan obrolan", clearChat),
            new Chip(null, "Bamboo Info", infoPanel)
        });
        chat.Send += submit;
        chat.Input.TextChanged += delegate
        {
            touch();
        };
        chat.Halt += delegate
        {
            halt.Cancel();
        };
        chat.Mic += toggleMic;
        chat.Picked += send;
        chat.Voice += delegate
        {
            reading = !reading;
            chat.SetVoice(reading);
            if (!reading)
                silence();
            savePreferences();
        };
        chat.Hidden += delegate
        {
            cancelMic();
            silence();
        };
    }
    void clearChat()
    {
        if (busy || recording)
            return;
        history.Clear();
        exposed = false;
        silence();
        chat.Clear();
        welcome();
    }
    string preferences
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(pref), "pilihan.txt");
        }
    }
    // API key sengaja tidak pernah ditulis ke disk.
    void savePreferences()
    {
        if (test)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preferences));
            File.WriteAllLines(preferences, new[] { provider.ToString(), model, whisper.ToString(), reading.ToString(), size.ToString(), autoUpdate.ToString() });
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { append("Pengaturan", "Pilihan belum bisa disimpan."); }
    }
    void loadPreferences()
    {
        if (test || !File.Exists(preferences))
            return;
        try
        {
            var s = File.ReadAllLines(preferences);
            int p = Int32.Parse(s[0]), n = Int32.Parse(s[4]);
            if (p > 0 && p < names.Length && (p != 3 || key != ""))
            {
                provider = p;
                model = s[1];
            }
            whisper = s[2] == "True";
            reading = s[3] == "True";
            autoUpdate = s.Length < 6 || s[5] == "True";
            if (n >= 100 && n <= 1200)
            {
                resizePet(n);
                home();
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is IndexOutOfRangeException || e is OverflowException) { append("Pengaturan", "Pilihan lama tidak terbaca. Memakai pengaturan awal."); }
        chat.SetVoice(reading);
        chat.SetStatus(badge());
    }
    void settings()
    {
        if (busy || recording)
            return;
        var f = new Sheet("Atur AI", chat);
        f.Text("Penyedia AI", true);
        var p = f.Combo();
        foreach (string name in names)
            p.Items.Add(name);
        f.Text("Nama model", true);
        var m = f.Box();
        var keyLabel = f.Text("API key · hanya untuk sesi ini", true);
        var k = f.Secret();
        var local = f.Check("Pakai Whisper lokal di 127.0.0.1 port 8080 untuk suara", whisper);
        var note = f.Text("");
        p.SelectionChanged += delegate
        {
            int j = p.SelectedIndex;
            local.IsEnabled = j != 3;
            m.IsEnabled = j > 0;
            k.IsEnabled = j >= 3;
            k.Password = j == 3 ? key : j == 4 ? claudeKey : "";
            keyLabel.Text = (j >= 3 ? names[j] + " " : "") + "API key · hanya untuk sesi ini";
            note.Foreground = Look.Muted;
            m.Text = j == provider ? model : j == 3 ? "gpt-4o-mini" : j == 4 ? Claude.DefaultModel : "";
            note.Text = new[] { "Respons contoh dan perintah Windows. Tanpa AI generatif. Pengenalan suara mengikuti bahasa Windows.", "Jalankan server LM Studio di 127.0.0.1 port 1234. Kosongkan model untuk memilih model pertama.", "Jalankan Ollama di 127.0.0.1 port 11434. Kosongkan model untuk memilih model pertama.", "Teks dan riwayat sesi dikirim ke OpenAI. Saat memakai Bicara, audio juga dikirim untuk transkripsi. Biaya API dapat berlaku. Suara balasan dibuat Windows.", "Teks dan riwayat sesi dikirim ke Claude API milik Anthropic. Suara tetap dikenali Windows atau Whisper lokal. Biaya API berlaku. Kosongkan API key jika sudah memakai ANTHROPIC_API_KEY atau ant auth login." }[j] + "\n\nMengganti koneksi menghapus konteks AI.";
        };
        p.SelectedIndex = provider;
        f.Action("Terapkan", true, delegate
        {
            if (p.SelectedIndex == 3 && k.Password.Trim() == "" || p.SelectedIndex >= 3 && m.Text.Trim() == "")
            {
                note.Text = p.SelectedIndex == 4 ? "Isi nama model dahulu." : "Isi nama model dan API key dahulu.";
                note.Foreground = Look.Red;
                return;
            }
            whisper = local.IsChecked == true;
            // Izin cuplikan memori berlaku untuk satu layanan saja.
            if (provider != p.SelectedIndex)
                share = false;
            provider = p.SelectedIndex;
            model = m.Text.Trim();
            if (provider == 3)
                key = k.Password.Trim();
            if (provider == 4)
                claudeKey = k.Password.Trim();
            history.Clear();
            chat.SetStatus(badge());
            savePreferences();
            f.Close();
            append("AI", "Sekarang memakai " + names[provider] + ".");
        });
        f.ShowDialog();
    }
}

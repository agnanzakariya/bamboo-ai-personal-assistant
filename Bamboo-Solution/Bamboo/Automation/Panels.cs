using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

// Jendela Pipeline, editornya, serta Koneksi dan rahasia.
partial class Pet
{
    static readonly Dictionary<string, string> samples = new Dictionary<string, string>
    {
        { "Cek API", "{ \"type\": \"http\", \"name\": \"cek\", \"url\": \"https://contoh.com/health\", \"expect\": \"status = 200\" }" },
        { "Query database", "{ \"type\": \"query\", \"name\": \"data\", \"connection\": \"NAMA_KONEKSI\", \"sql\": \"SELECT count(*) FROM tabel\" },\n  { \"type\": \"notify\", \"name\": \"kabar\", \"message\": \"Jumlah data hari ini: {{data.value}}\" }" },
        { "Perintah proyek", "{ \"type\": \"command\", \"name\": \"tarik\", \"folder\": \"D:\\\\Projects\\\\proyek\", \"command\": \"git pull --ff-only\" },\n  { \"type\": \"command\", \"name\": \"uji\", \"folder\": \"D:\\\\Projects\\\\proyek\", \"command\": \"dotnet test\", \"timeout\": \"900\" }" },
        { "Ringkasan AI", "{ \"type\": \"ai\", \"name\": \"ringkas\", \"prompt\": \"Ringkas dalam 3 poin: {{langkah1}}\" },\n  { \"type\": \"notify\", \"name\": \"kabar\", \"message\": \"{{ringkas}}\" }" }
    };

    void pipelinePanel()
    {
        if (busy || recording)
            return;
        store.Refresh();
        var f = new Sheet("Pipeline", chat) { Width = 600 };
        f.Text("Pekerjaan otomatis yang sudah kamu setujui. Jadwalnya berjalan selama Bamboo menyala.");
        var rows = new StackPanel();
        f.Put(new ScrollViewer { Content = rows, MaxHeight = 400, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, 8);
        Action fill = null;
        fill = delegate
        {
            store.Refresh();
            rows.Children.Clear();
            foreach (string error in store.Errors)
                rows.Children.Add(new TextBlock { Text = error, Foreground = Look.Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) });
            if (store.Items.Count == 0)
                rows.Children.Add(new TextBlock { Text = "Belum ada pipeline. Minta Bamboo di obrolan, misalnya “cek https://contoh.com setiap 5 menit, kabari kalau mati”, atau buat sendiri di bawah.", Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) });
            foreach (var item in store.Items)
                rows.Children.Add(card(item, f, fill));
        };
        fill();
        f.Action("Pipeline baru", true, delegate
        {
            editor(null, f);
            fill();
        });
        f.Action("Koneksi dan rahasia", false, delegate
        {
            vaultSheet(f);
            fill();
        });
        // Hasil yang selesai saat jendela terbuka langsung terlihat.
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        string seen = snapshot();
        timer.Tick += delegate
        {
            string fresh = snapshot();
            if (fresh == seen)
                return;
            seen = fresh;
            fill();
        };
        timer.Start();
        f.ShowDialog();
        timer.Stop();
    }
    string snapshot()
    {
        return String.Join("|", store.Items.Select(p => p.Slug + running.ContainsKey(p.Slug) + (lastRun(p) == null ? "" : lastRun(p).Start.Ticks.ToString())));
    }
    FrameworkElement card(Pipeline p, Sheet f, Action fill)
    {
        bool live = running.ContainsKey(p.Slug), approved = vault.Approved(p);
        var last = live ? null : lastRun(p);
        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = p.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (p.About != "")
            box.Children.Add(new TextBlock { Text = p.About, Foreground = Look.Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        box.Children.Add(new TextBlock { Text = state(p), Foreground = approved ? Look.Muted : Look.Red, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        box.Children.Add(new TextBlock { Text = live ? "Sedang berjalan..." : last == null ? "Belum pernah dijalankan" : (last.Ok ? "✓ Berhasil " : "✕ Gagal ") + Clock.Say(last.Start, DateTime.Now), Foreground = live || last == null ? Look.Muted : last.Ok ? Look.Green : Look.Red, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 5) });
        var row = new WrapPanel();
        Action<string, Action> add = (label, act) =>
        {
            var b = Look.Button(label, delegate
            {
                try
                {
                    act();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { append("Pipeline", e.Message); }
                fill();
            });
            b.FontSize = 13;
            b.Padding = new Thickness(12, 4, 12, 5);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.Background = Look.Glass;
            b.BorderBrush = Look.Line;
            AutomationProperties.SetName(b, label + " " + p.Name);
            row.Children.Add(b);
        };
        if (live)
            add("Hentikan", delegate
            {
                CancellationTokenSource source;
                if (running.TryGetValue(p.Slug, out source))
                    source.Cancel();
            });
        else
            add(approved ? "Jalankan" : "Periksa dan jalankan", delegate { runNow(p, false); });
        if (p.When != "" && approved)
            add(p.Active ? "Jeda" : "Aktifkan", delegate { manage(p, p.Active ? "pause" : "resume"); });
        add("Ubah", delegate { editor(p, f); });
        add("Riwayat", delegate
        {
            var h = new Sheet("Riwayat · " + p.Name, f) { Width = 560 };
            var log = h.Box(true);
            log.Height = 360;
            log.Text = past(p);
            h.Action("Tutup", false, h.Close);
            h.ShowDialog();
        });
        add("Hapus", delegate { manage(p, "delete"); });
        box.Children.Add(row);
        return new Border { Child = box, Background = Look.Glass, BorderBrush = Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 8, 8) };
    }
    void editor(Pipeline old, Sheet owner)
    {
        var p = old ?? new Pipeline();
        var f = new Sheet(old == null ? "Pipeline baru" : "Ubah " + old.Name, owner) { Width = 620 };
        f.Text("Nama", true);
        var name = f.Box();
        name.Text = p.Name;
        f.Text("Jadwal · kosongkan bila manual", true);
        var when = f.Box();
        when.Text = p.When;
        f.Text("Contoh: setiap 5 menit, setiap hari jam 08.00, hari kerja jam 8 dan 17, setiap senin jam 9");
        f.Text("Kabari saya", true);
        var notify = f.Combo();
        foreach (string label in new[] { "Saat status berganti atau ada pesan", "Setiap selesai", "Hanya saat gagal" })
            notify.Items.Add(label);
        notify.SelectedIndex = Math.Max(0, Array.IndexOf(Pipeline.Notices, p.Notify));
        f.Text("Langkah", true);
        var steps = f.Box();
        steps.AcceptsReturn = true;
        steps.Height = 210;
        steps.FontFamily = new FontFamily("Consolas");
        steps.FontSize = 13;
        steps.VerticalScrollBarVisibility = steps.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        steps.Text = p.Steps.Count == 0 ? "[\n  " + samples["Cek API"] + "\n]" : Json.Write(p.Steps.Select(s => s.Args).ToList());
        var add = new WrapPanel();
        foreach (var kv in samples)
        {
            string sample = kv.Value;
            var b = Look.Button("+ " + kv.Key, delegate
            {
                string body = steps.Text.TrimEnd();
                body = body.EndsWith("]") ? body.Substring(0, body.Length - 1).TrimEnd() : "[";
                steps.Text = body + (body.EndsWith("[") ? "" : ",") + "\n  " + sample + "\n]";
                steps.ScrollToEnd();
            });
            b.FontSize = 13;
            b.Padding = new Thickness(11, 4, 11, 5);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.BorderBrush = Look.Line;
            add.Children.Add(b);
        }
        f.Put(add, 8);
        var note = f.Text("Isinya disetujui saat kamu menyimpan. Setelah itu berjalan tanpa bertanya lagi.");
        f.Action("Setujui dan simpan", true, delegate
        {
            try
            {
                var made = new Pipeline { Name = name.Text.Trim(), About = p.About, When = when.Text.Trim(), Active = p.Active, Notify = Pipeline.Notices[notify.SelectedIndex] };
                made.Steps = Pipeline.Parse("{\"steps\":" + steps.Text + "}").Steps;
                string bad = made.Check(vault);
                store.Refresh();
                if (bad == "" && (old == null || old.Slug != made.Slug) && store.Find(made.Name) != null)
                    bad = "Nama itu sudah dipakai pipeline lain.";
                if (bad != "")
                    throw new InvalidOperationException(bad);
                keep(made);
                if (old != null && old.Slug != made.Slug)
                {
                    store.Delete(old);
                    vault.Forget(old);
                }
                f.Close();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            {
                note.Text = e.Message;
                note.Foreground = Look.Red;
            }
        });
        f.ShowDialog();
    }
    void vaultPanel()
    {
        if (!busy && !recording)
            vaultSheet(chat);
    }
    void vaultSheet(Window owner)
    {
        var f = new Sheet("Koneksi dan rahasia", owner) { Width = 520 };
        f.Text("Disimpan terenkripsi di komputer ini dan hanya bisa dibuka akun Windows-mu. AI hanya melihat namanya, tidak pernah isinya.");
        var rows = new StackPanel();
        f.Put(new ScrollViewer { Content = rows, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, 10);
        var note = f.Text("");
        Action fill = null;
        fill = delegate
        {
            rows.Children.Clear();
            Action<string, string, Action, Action> add = (title, sub, remove, test) =>
            {
                var line = new DockPanel { Margin = new Thickness(0, 0, 8, 6) };
                foreach (var kv in new[] { new KeyValuePair<string, Action>("Hapus", remove), new KeyValuePair<string, Action>("Uji", test) }.Where(k => k.Value != null))
                {
                    var b = Look.Button(kv.Key, kv.Value);
                    b.FontSize = 13;
                    b.Padding = new Thickness(11, 3, 11, 4);
                    b.Margin = new Thickness(6, 0, 0, 0);
                    b.BorderBrush = Look.Line;
                    AutomationProperties.SetName(b, kv.Key + " " + title);
                    DockPanel.SetDock(b, System.Windows.Controls.Dock.Right);
                    line.Children.Add(b);
                }
                line.Children.Add(new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = sub, FontSize = 13, Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap } } });
                rows.Children.Add(line);
            };
            foreach (var kv in vault.Connections.ToList())
                add(kv.Key, (kv.Value.Kind == "sqlserver" ? "SQL Server" : "PostgreSQL") + (kv.Value.Cloud ? " · hasil boleh dikirim ke AI cloud" : " · hasil tidak dikirim ke AI cloud"), delegate
                {
                    if (!consent("Hapus koneksi “" + kv.Key + "”?", "Pipeline yang memakainya akan gagal sampai koneksinya dibuat lagi.", "Hapus"))
                        return;
                    vault.Connections.Remove(kv.Key);
                    vault.Save();
                    fill();
                }, async delegate
                {
                    note.Foreground = Look.Muted;
                    note.Text = "Menghubungi " + kv.Key + "...";
                    string error = await probe(kv.Value);
                    note.Foreground = error == "" ? Look.Green : Look.Red;
                    note.Text = error == "" ? "“" + kv.Key + "” tersambung." : error;
                });
            foreach (string key in vault.Secrets.Keys.ToList())
                add(key, "Rahasia · tulis {{rahasia." + key + "}} di pipeline", delegate
                {
                    if (!consent("Hapus rahasia “" + key + "”?", "Pipeline yang memakainya akan gagal sampai rahasianya dibuat lagi.", "Hapus"))
                        return;
                    vault.Secrets.Remove(key);
                    vault.Save();
                    fill();
                }, null);
            if (rows.Children.Count == 0)
                rows.Children.Add(new TextBlock { Text = "Belum ada yang disimpan.", Foreground = Look.Muted });
        };
        fill();
        f.Action("Tambah koneksi database", true, delegate
        {
            connectionSheet(f);
            fill();
        });
        f.Action("Tambah rahasia", false, delegate
        {
            var s = new Sheet("Tambah rahasia", f);
            s.Text("Nama", true);
            var name = s.Box();
            s.Text("Isi, misalnya token API", true);
            var value = s.Secret();
            var why = s.Text("Memakai nama yang sama akan mengganti isinya.");
            s.Action("Simpan", true, delegate
            {
                string bad = label(name.Text) ?? (value.Password.Length < 4 ? "Isinya paling sedikit 4 karakter." : null);
                if (bad == null)
                    try
                    {
                        vault.Secrets[name.Text.Trim()] = value.Password;
                        vault.Save();
                        s.Close();
                        return;
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { bad = e.Message; }
                why.Text = bad;
                why.Foreground = Look.Red;
            });
            s.ShowDialog();
            fill();
        });
        f.ShowDialog();
    }
    static string label(string name)
    {
        return Regex.IsMatch(name.Trim(), @"^[\p{L}][\p{L}\p{Nd}_-]{0,39}$") ? null : "Nama diawali huruf dan hanya berisi huruf, angka, atau garis, tanpa spasi.";
    }
    async Task<string> probe(Connection c)
    {
        try
        {
            await Task.Run(() => Sql.Run(c, "SELECT 1", 1, 15, new StepResult(), CancellationToken.None));
            return "";
        }
        catch (Exception e) when (e is DbException || e is InvalidOperationException || e is ArgumentException)
        {
            // Pesan driver kadang mengulang kata sandi.
            string text = Regex.Replace(e.Message, @"\s+", " ");
            foreach (string v in Sql.Passwords(c.Text).Where(v => v != ""))
                text = text.Replace(v, "•••");
            return "Belum tersambung. " + Runner.cut(text, 300);
        }
    }
    void connectionSheet(Sheet owner)
    {
        var s = new Sheet("Tambah koneksi database", owner);
        s.Text("Jenis", true);
        var kind = s.Combo();
        kind.Items.Add("PostgreSQL");
        kind.Items.Add("SQL Server");
        kind.SelectedIndex = 0;
        s.Text("Nama koneksi", true);
        var name = s.Box();
        s.Text("Server", true);
        var server = s.Box();
        server.Text = "localhost";
        s.Text("Database", true);
        var database = s.Box();
        s.Text("Pengguna", true);
        var user = s.Box();
        s.Text("Kata sandi", true);
        var password = s.Secret();
        var share = s.Check("Izinkan hasil query dikirim ke AI cloud (OpenAI atau Claude)", false);
        var note = s.Text("Sebaiknya pakai pengguna database yang hanya punya hak baca.");
        kind.SelectionChanged += delegate
        {
            note.Text = kind.SelectedIndex == 1 ? "Kosongkan pengguna untuk memakai akun Windows." : "Sebaiknya pakai pengguna database yang hanya punya hak baca.";
        };
        Button save = null;
        save = s.Action("Uji dan simpan", true, async delegate
        {
            string bad = label(name.Text) ?? (server.Text.Trim() == "" || database.Text.Trim() == "" ? "Isi server dan database dulu." : null);
            note.Foreground = Look.Muted;
            save.IsEnabled = false;
            try
            {
                if (bad == null)
                {
                    string type = kind.SelectedIndex == 1 ? "sqlserver" : "postgres";
                    var c = new Connection { Kind = type, Cloud = share.IsChecked == true, Text = Sql.Build(type, server.Text, database.Text.Trim(), user.Text.Trim(), password.Password) };
                    note.Text = "Menghubungi database...";
                    bad = await probe(c);
                    if (bad == "")
                    {
                        vault.Connections[name.Text.Trim()] = c;
                        vault.Save();
                        s.Close();
                        return;
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is ArgumentException) { bad = e.Message; }
            finally { save.IsEnabled = true; }
            note.Text = bad;
            note.Foreground = Look.Red;
        });
        s.ShowDialog();
    }
}

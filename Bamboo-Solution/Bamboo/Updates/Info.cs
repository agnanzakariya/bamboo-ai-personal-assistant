using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Media;
using System.Windows.Threading;

// Bamboo Info, pemeriksaan versi baru, dan pemasangannya.
partial class Pet
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryCounters
    {
        public uint Bytes, Faults;
        public UIntPtr PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged, PageFile, PeakPageFile, Private, PrivateWorkingSet;
        public ulong Shared;
    }
    [DllImport("psapi.dll", SetLastError = true)] static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint size);

    const double updateEvery = 600, updateRetry = 300;
    List<Release> releases = Release.Embedded();
    Release fresh;
    bool autoUpdate = true, checking, installing, justUpdated;
    double nextUpdate = 15, updateProgress;
    string announced = "", updateNote = "";
    DateTime checkedAt;
    CancellationTokenSource updateStop = new CancellationTokenSource();
    System.Windows.Forms.ToolStripItem infoItem;
    Sheet info;
    Action<string> installer;

    string updateFolder
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(pref), "pembaruan");
        }
    }
    static string programFolder
    {
        get
        {
            return AppDomain.CurrentDomain.BaseDirectory;
        }
    }
    void setupUpdates()
    {
        installer = runInstaller;
        if (test)
            return;
        // Installer lama tidak diperlukan lagi setelah Bamboo menyala.
        try
        {
            if (Directory.Exists(updateFolder))
                foreach (string old in Directory.GetFiles(updateFolder, "Bamboo-Setup-*"))
                    File.Delete(old);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
    }
    void checkUpdates()
    {
        if (!test && autoUpdate && !checking && !installing && now >= nextUpdate)
            lookForUpdate();
        if (info != null && fresh != null)
            announced = fresh.Name;
        // Kabar menunggu sampai pengguna tidak sedang fokus atau ngobrol dengan AI.
        if (fresh != null && announced != fresh.Name && !quiet && mood != "fokus" && !busy && !recording && !talking && !installing && info == null && !bubble.IsVisible && now > 9)
            announceUpdate();
    }
    async void lookForUpdate()
    {
        await findUpdate();
    }
    async Task findUpdate()
    {
        if (checking || installing)
            return;
        checking = true;
        updateNote = "";
        try
        {
            var found = await Release.Latest();
            if (stop)
                return;
            // Versi yang terpasang bisa lebih baru daripada daftar di web.
            releases = found.Concat(Release.Embedded().Where(r => found.All(f => f.Version != r.Version))).OrderByDescending(r => r.Version).ToList();
            fresh = found[0].Newer ? found[0] : null;
            checkedAt = DateTime.Now;
            nextUpdate = now + updateEvery;
            infoItem.Text = "Bamboo Info" + (fresh == null ? "" : " · versi " + fresh.Name + " tersedia");
            infoItem.Font = new System.Drawing.Font(infoItem.Font, fresh == null ? System.Drawing.FontStyle.Regular : System.Drawing.FontStyle.Bold);
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException || e is InvalidOperationException || e is IOException)
        {
            nextUpdate = now + updateRetry;
            updateNote = "Belum bisa memeriksa versi baru. Periksa koneksi internetmu.";
        }
        finally { checking = false; }
    }
    void announceUpdate()
    {
        announced = fresh.Name;
        string text = "🎉 Bamboo " + fresh.Name + " sudah tersedia. Klik untuk melihat isinya dan memperbarui.";
        play("senang", 5);
        say(text, 60, infoPanel);
        if (chat.IsVisible)
        {
            append("Bamboo", "🎉 Bamboo " + fresh.Name + " sudah tersedia.");
            chat.Offer(new Chip(null, "Lihat pembaruan", infoPanel));
        }
    }
    async void installUpdate()
    {
        var target = fresh;
        if (target == null || installing)
            return;
        installing = true;
        updateProgress = 0;
        updateNote = "";
        try
        {
            string file = await target.Download(updateFolder, p => updateProgress = p, updateStop.Token);
            if (stop)
                return;
            // Memperbarui akan menutup Bamboo, jadi jangan memotong pekerjaan yang masih berjalan.
            if (busy || recording || running.Count > 0)
                throw new InvalidOperationException("Bamboo masih mengerjakan sesuatu. Tunggu selesai atau hentikan dulu, lalu klik Update lagi.");
            installer(file);
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException || e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is Win32Exception)
        {
            installing = false;
            updateNote = e is InvalidOperationException && !(e is ObjectDisposedException) ? e.Message : e is Win32Exception ? "Installer tidak bisa dijalankan. " + e.Message : e is UnauthorizedAccessException ? "File pembaruan tidak bisa disimpan. " + e.Message : "Unduhan terputus. Periksa koneksi internetmu, lalu coba lagi.";
        }
    }
    // Installer menutup Bamboo, mengganti filenya, lalu membukanya lagi.
    async void runInstaller(string file)
    {
        bool installed = File.Exists(Path.Combine(programFolder, "unins000.exe"));
        string tasks = installed ? " /MERGETASKS=\"" + (startsWithWindows ? "" : "!") + "autostart\"" : "";
        using (var setup = Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE" + tasks) { UseShellExecute = false }))
            await Task.Run(() => setup.WaitForExit());
        // Sampai di sini berarti installer berhenti tanpa menutup Bamboo.
        installing = false;
        updateNote = "Pembaruan belum terpasang. Coba lagi, atau unduh installernya dari halaman Bamboo.";
    }

    static string amount(double bytes)
    {
        return bytes >= 1 << 30 ? (bytes / (1 << 30)).ToString("0.0") + " GB" : bytes >= 1 << 20 ? (bytes / (1 << 20)).ToString("0.0") + " MB" : Math.Ceiling(bytes / 1024) + " KB";
    }
    static long folderSize(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return 0; }
    }
    // Angka yang sama dengan kolom Memori di Task Manager. Windows lama memakai working set biasa.
    static double ownMemory()
    {
        var c = new MemoryCounters();
        c.Bytes = (uint)Marshal.SizeOf(c);
        using (var me = Process.GetCurrentProcess())
            return GetProcessMemoryInfo(me.Handle, ref c, c.Bytes) && c.PrivateWorkingSet != UIntPtr.Zero ? c.PrivateWorkingSet.ToUInt64() : me.WorkingSet64;
    }

    void infoPanel()
    {
        if (info != null)
        {
            info.Activate();
            return;
        }
        bubble.Hide();
        var f = info = new Sheet("Bamboo Info", chat.IsVisible ? chat : null) { Width = 540 };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(Assets.Picture("sprout", 40));
        head.Children.Add(new StackPanel { Margin = new Thickness(12, 0, 0, 0), Children = { new TextBlock { Text = "Bamboo", FontSize = 22, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = "Versi " + Release.Say(Release.Current), Foreground = Look.Muted } } });
        f.Put(head, 0);
        var about = f.Text("Bamboo adalah asisten digital berbentuk panda yang duduk di desktop Windows. Ia mengingatkan, membuka aplikasi, menemani ngobrol dengan AI pilihanmu, dan menjalankan pekerjaan rutin sebagai pipeline.");
        about.FontSize = 14;
        about.Margin = new Thickness(0, 10, 0, 0);

        var status = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap };
        var detail = new TextBlock { Foreground = Look.Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        var bar = new ProgressBar { Height = 6, Maximum = 1, Foreground = Look.Green, Background = Brushes.White, BorderThickness = new Thickness(0), Margin = new Thickness(0, 9, 0, 0), Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(bar, "Kemajuan unduhan");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var button = Look.Button("", delegate
        {
            if (fresh != null)
                installUpdate();
            else
                lookForUpdate();
        });
        button.Margin = new Thickness(14, 0, 0, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        button.MinWidth = 130;
        var line = new DockPanel();
        DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
        line.Children.Add(button);
        line.Children.Add(new StackPanel { Children = { status, detail, bar }, VerticalAlignment = VerticalAlignment.Center });
        f.Put(new Border { Child = line, Background = Look.Mint, CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 13, 14, 14) }, 16);

        var boxes = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        Func<string, TextBlock[]> box = label =>
        {
            var value = new TextBlock { FontSize = 19, FontWeight = FontWeights.SemiBold, Text = "..." };
            var extra = new TextBlock { FontSize = 12, Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap };
            boxes.Children.Add(new Border { Child = new StackPanel { Children = { new TextBlock { Text = label, FontSize = 13, Foreground = Look.Muted }, value, extra } }, Background = Look.Glass, BorderBrush = Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 9, 10, 11), Margin = new Thickness(boxes.Children.Count == 0 ? 0 : 8, 0, 0, 0) });
            return new[] { value, extra };
        };
        var disk = box("Ukuran program");
        var own = box("RAM Bamboo");
        var total = box("RAM laptop");
        f.Put(boxes, 12);

        f.Text("Yang baru dan yang diperbaiki", true);
        var notes = new StackPanel();
        f.Put(new ScrollViewer { Content = notes, Resources = Look.Styles, MaxHeight = 230, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = true }, 6);
        var auto = f.Check("Periksa versi baru secara otomatis", autoUpdate);
        auto.Click += delegate
        {
            autoUpdate = auto.IsChecked == true;
            nextUpdate = now;
            savePreferences();
        };

        List<Release> shown = null;
        Action paint = delegate
        {
            bool found = fresh != null;
            status.Text = installing ? (updateProgress < 1 ? "Mengunduh Bamboo " + fresh.Name + " · " + (int)(updateProgress * 100) + "%" : "Memasang Bamboo " + fresh.Name + "...") : found ? "Bamboo " + fresh.Name + " sudah tersedia" : checking ? "Memeriksa versi baru..." : checkedAt == default(DateTime) ? "Versi baru belum diperiksa" : "Bamboo sudah versi terbaru";
            detail.Text = installing ? "Bamboo akan menutup dan terbuka lagi sendiri." : updateNote != "" ? updateNote : found ? "Unduhan " + amount(fresh.Size) + ". Catatan dan pengaturanmu tetap ada." : checkedAt == default(DateTime) ? "" : "Diperiksa pukul " + checkedAt.ToString("HH.mm") + ".";
            detail.Visibility = detail.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            detail.Foreground = updateNote != "" && !installing ? Look.Red : Look.Muted;
            bar.Visibility = installing ? Visibility.Visible : Visibility.Collapsed;
            bar.Value = updateProgress;
            button.Content = installing ? "Memperbarui..." : found ? "Update" : "Cek sekarang";
            button.IsEnabled = !installing && !checking;
            button.Background = found ? Look.Green : Brushes.White;
            button.Foreground = found ? Brushes.White : Look.Ink;
            button.BorderBrush = found ? Look.Green : Look.Line;
            if (shown != releases)
            {
                shown = releases;
                notes.Children.Clear();
                foreach (var r in releases.Take(6))
                    describe(r, notes);
            }
        };
        var pc = new Microsoft.VisualBasic.Devices.ComputerInfo();
        Action measure = delegate
        {
            double mine = ownMemory(), all = pc.TotalPhysicalMemory, used = all - pc.AvailablePhysicalMemory;
            own[0].Text = amount(mine);
            own[1].Text = (mine / all * 100).ToString("0.0") + "% dari RAM laptop";
            total[0].Text = Math.Round(used / all * 100) + "%";
            total[1].Text = amount(used) + " dari " + amount(all) + " terpakai";
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        int beat = 0;
        timer.Tick += delegate
        {
            paint();
            if (++beat % 8 == 0)
                measure();
        };
        f.Closed += delegate
        {
            timer.Stop();
            info = null;
        };
        weigh(disk);
        paint();
        measure();
        ElementHost.EnableModelessKeyboardInterop(f);
        f.Show();
        f.Activate();
        timer.Start();
        if (fresh != null)
            announced = fresh.Name;
        else if (!test && autoUpdate)
            lookForUpdate();
    }
    async void weigh(TextBlock[] box)
    {
        string home = Path.GetDirectoryName(pref);
        var sizes = await Task.Run(() => new[] { folderSize(programFolder), folderSize(home) });
        box[0].Text = amount(sizes[0]);
        box[1].Text = "ditambah " + amount(sizes[1]) + " data";
    }
    static void describe(Release r, StackPanel notes)
    {
        string tag = r.Version == Release.Current ? " · terpasang" : r.Newer ? " · baru" : "";
        notes.Children.Add(new TextBlock { Text = "Versi " + r.Name + (r.Date == default(DateTime) ? "" : " · " + r.Date.ToString("d MMMM yyyy", new System.Globalization.CultureInfo("id-ID"))) + tag, FontWeight = FontWeights.SemiBold, Foreground = r.Newer ? Look.Green : Look.Ink, Margin = new Thickness(0, notes.Children.Count == 0 ? 0 : 12, 8, 0) });
        foreach (var kv in new[] { new KeyValuePair<string, string[]>("Baru", r.New), new KeyValuePair<string, string[]>("Diperbaiki", r.Fixed) }.Where(k => k.Value.Length > 0))
        {
            notes.Children.Add(new TextBlock { Text = kv.Key, FontSize = 13, Foreground = Look.Muted, Margin = new Thickness(0, 4, 8, 0) });
            foreach (string item in kv.Value)
            {
                var row = new DockPanel { Margin = new Thickness(2, 2, 10, 0) };
                row.Children.Add(new TextBlock { Text = "•", Width = 14, Foreground = Look.Green });
                row.Children.Add(new TextBlock { Text = item, TextWrapping = TextWrapping.Wrap });
                notes.Children.Add(row);
            }
        }
    }
}

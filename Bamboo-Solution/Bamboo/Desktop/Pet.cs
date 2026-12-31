using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Reflection;
partial class Pet : Form
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point pt, ref Size sz, IntPtr src, ref Point origin, int key, ref int blend, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
    [DllImport("winmm.dll")] static extern int timeBeginPeriod(int n);
    [DllImport("winmm.dll")] static extern int timeEndPeriod(int n);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    protected override CreateParams CreateParams
    {
        get
        {
            var c = base.CreateParams;
            c.ExStyle |= 0x80000 | 0x80 | 0x08000000;
            return c;
        }
    }
    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }
    Stopwatch clock = new Stopwatch(); double now, prev, pet = -10, next = 16, until, started, hideAt;
    // Panda duduk tegak, menyamping setelah diklik, lalu tegak lagi jika lama tidak ada kegiatan.
    const double restAfter = 120;
    bool sideways, watching; double lastActive; float side;
    float x, y, gx, gy, lift; int size = (int)(140 * dpi), frames; bool down, drag, test, talking, auto = true;
    string act = "diam";
    void play(string a, double seconds = 3)
    {
        act = a;
        started = now;
        until = now + seconds;
        next = until + random.Next(13, 28);
    }
    void touch()
    {
        lastActive = now;
    }
    // Arah dari wajah panda ke kursor. Panjangnya 1 jika kursor jauh dan mengecil di dekat wajah.
    PointF gaze(Point p)
    {
        float dx = (p.X - x - size * .47f) / (size * .7f), dy = (p.Y - y - size * .4f) / (size * .7f);
        float far = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
        return new PointF(dx / far, dy / far);
    }
    void posture(float dt)
    {
        if (busy || recording || talking || drag)
            touch();
        if (sideways && now - lastActive >= restAfter)
            sideways = false;
        side += ((sideways ? 1 : 0) - side) * (1 - (float)Math.Exp(-dt * 7));
        if (Math.Abs((sideways ? 1 : 0) - side) < .003f)
            side = sideways ? 1 : 0;
    }
    Point anchor, start; ContextMenuStrip menu = new ContextMenuStrip(); NotifyIcon tray;
    volatile bool stop, lively = true; int pending; Bitmap surface; IntPtr dc; Random random = new Random();
    static float limit(float a, float l, float h)
    {
        return Math.Max(l, Math.Min(h, a));
    }
    Rectangle area
    {
        get
        {
            return Screen.FromPoint(new Point((int)x + size / 2, (int)y + size / 2)).WorkingArea;
        }
    }
    void clamp(Rectangle a)
    {
        x = limit(x, a.Left, a.Right - size);
        y = limit(y, a.Top, a.Bottom - size + size * .06f);
    }
    void home()
    {
        var a = Screen.PrimaryScreen.WorkingArea;
        x = a.Right - size - 36;
        y = a.Bottom - size * .94f;
    }
    void resizePet(int n)
    {
        var a = area;
        x += (size - n) * .5f;
        y += (size - n) * .94f;
        size = n;
        clamp(a);
        if (surface != null)
            surface.Dispose();
        surface = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
    }
    Pet(bool check)
    {
        test = check;
        Text = "Bamboo " + Release.Say(Release.Current);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        home();
        resizePet(size);
        Bounds = new Rectangle((int)x, (int)y, size, size);
        infoItem = menu.Items.Add("Bamboo Info", null, delegate
        {
            infoPanel();
        });
        setup();
        loadMemory();
        loadPreferences();
        loadReminders();
        setupAgent();
        setupUpdates();
        welcome();
        menu.Items.Add("Buka obrolan", null, delegate
        {
            openChat();
        });
        menu.Items.Add("Pipeline", null, delegate
        {
            openChat();
            pipelinePanel();
        });
        menu.Items.Add("Memori Obsidian", null, delegate
        {
            openChat();
            memoryPanel();
        });
        menu.Items.Add("AI dan suara", null, delegate
        {
            openChat();
            settings();
        });
        var acts = new ToolStripMenuItem("Ekspresi");
        foreach (string label in new[] { "Menguap", "Bersin", "Makan bambu", "Dadah", "Marah gemas", "Senang", "Sedih", "Pikir" })
        {
            string a = label == "Marah gemas" ? "gemas" : label.Split(' ')[0].ToLowerInvariant();
            acts.DropDownItems.Add(label, null, delegate
            {
                play(a);
            });
        }
        menu.Items.Add(acts);
        var ac = new ToolStripMenuItem("Animasi spontan") { Checked = true, CheckOnClick = true };
        ac.CheckedChanged += delegate
        {
            auto = ac.Checked;
        };
        menu.Items.Add(ac);
        var sizes = new ToolStripMenuItem("Ukuran");
        foreach (int k in new int[] { 140, 196, 280, 400 })
        {
            int v = k;
            sizes.DropDownItems.Add(v + " px", null, delegate
            {
                resizePet((int)(v * dpi));
                if (chat.IsVisible)
                    positionChat();
                savePreferences();
            });
        }
        menu.Items.Add(sizes);
        menu.Items.Add("Kembali ke pojok", null, delegate
        {
            home();
            if (chat.IsVisible)
                positionChat();
        });
        var startup = new ToolStripMenuItem("Jalankan saat Windows mulai") { Checked = startsWithWindows, CheckOnClick = true };
        startup.CheckedChanged += delegate
        {
            startsWithWindows = startup.Checked;
        };
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Keluar", null, delegate
        {
            Close();
        });
        if (!test)
        {
            tray = new NotifyIcon { Icon = Icon, Visible = true, Text = Text, ContextMenuStrip = menu };
            tray.DoubleClick += delegate
            {
                openChat();
            };
        }
        MouseDown += delegate (object o, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Capture = true;
                press(Cursor.Position);
            }
        };
        MouseMove += delegate
        {
            move(Cursor.Position);
        };
        MouseUp += delegate (object o, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                release();
                Capture = false;
            }
            else if (e.Button == MouseButtons.Right)
                menu.Show(Cursor.Position);
        };
        MouseCaptureChanged += delegate
        {
            if (!Capture && drag)
                release();
        };
    }
    void press(Point p)
    {
        down = true;
        touch();
        anchor = p;
        start = new Point((int)x, (int)y);
    }
    void move(Point p)
    {
        if (!down)
            return;
        int dx = p.X - anchor.X, dy = p.Y - anchor.Y;
        if (Math.Abs(dx) + Math.Abs(dy) > 4)
            drag = true;
        if (drag)
        {
            x = start.X + dx;
            y = start.Y + dy;
            if (chat.IsVisible)
                positionChat();
        }
    }
    void release()
    {
        if (!down)
            return;
        bool click = !drag;
        down = drag = false;
        clamp(area);
        if (click)
        {
            if (mood != "fokus" && mood != "empati")
                pet = now;
            sideways = true;
            openChat();
        }
        else if (chat.IsVisible)
            positionChat();
    }
    void tick()
    {
        now = clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(.07, now - prev);
        prev = now;
        frames++;
        Point p = Cursor.Position;
        if (test)
            simulate();
        if (frames == 2 && !test)
        {
            if (justUpdated)
                say("🎉 Aku sudah diperbarui ke versi " + Release.Say(Release.Current) + ". Klik untuk melihat yang baru.", 20, infoPanel);
            else
                greet();
        }
        if (now > moodUntil && mood != "tenang")
        {
            mood = "tenang";
            enable();
        }
        if (now >= until)
            act = "diam";
        if (auto && !quiet && mood != "fokus" && !busy && !recording && !talking && now > next)
            play(spontaneous());
        if (bubble.IsVisible)
        {
            if (now >= hideAt && !talking)
                bubble.Hide();
            else
                pin();
        }
        if (recording && now - recAt >= 30)
            finishMic();
        checkReminders();
        checkPipelines();
        checkUpdates();
        float smooth = 1 - (float)Math.Exp(-dt * 10);
        var look = gaze(p);
        watching = Math.Abs(look.X - gx) + Math.Abs(look.Y - gy) > .02f;
        gx += (look.X - gx) * smooth;
        gy += (look.Y - gy) * smooth;
        lift += ((drag ? 1 : 0) - lift) * smooth;
        posture(dt);
        lively = test || watching || side > 0 && side < 1 || sideways && side < 1 || down || act != "diam" || talking || now - pet < 1.5 || lift > .01f;
        float joy = (float)Math.Sin(Math.PI * limit((float)(now - pet) / 1.1f, 0, 1));
        using (var g = Graphics.FromImage(surface))
        {
            g.Clear(Color.Transparent);
            B.Paint(g, size, (float)now, act, limit((float)((now - started) / Math.Max(.1, until - started)), 0, 1), gx, gy, joy, lift, side, talking);
        }
        if (test && (surface.GetPixel(0, 0).A != 0 || surface.GetPixel(size / 2, size / 2).A != 255))
            throw new Exception("alpha");
        var h = surface.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(dc, h);
        try
        {
            Point dest = new Point((int)Math.Round(x), (int)Math.Round(y)), zero = Point.Empty;
            Size sz = surface.Size;
            int blend = 0x01ff0000;
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref dest, ref sz, dc, ref zero, 0, ref blend, 2))
                throw new System.ComponentModel.Win32Exception();
        }
        finally { SelectObject(dc, old); DeleteObject(h); }
    }
    void loop()
    {
        double due = 0;
        while (!stop)
        {
            double t = clock.Elapsed.TotalMilliseconds;
            if (t < due)
            {
                Thread.Sleep(Math.Max(1, Math.Min(8, (int)(due - t))));
                continue;
            }
            // 60 FPS saat bergerak, 24 FPS saat hanya bernapas agar hemat daya.
            double step = 1000.0 / (lively ? 60 : 24);
            due += step;
            if (due < t)
                due = t + step;
            if (Interlocked.Exchange(ref pending, 1) == 0)
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Interlocked.Exchange(ref pending, 0);
                        if (!stop)
                            tick();
                    });
                }
                catch (InvalidOperationException) { return; }
        }
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        dc = CreateCompatibleDC(IntPtr.Zero);
        timeBeginPeriod(1);
        clock.Start();
        if (!test)
            RegisterHotKey(Handle, 1, 0x4003, (uint)Keys.B);
        new Thread(loop) { IsBackground = true }.Start();
        if (!test)
        {
            listen("Quit", Close);
            listen("Open", openChat);
        }
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        stop = true;
        UnregisterHotKey(Handle, 1);
        cleanup();
        timeEndPeriod(1);
        if (tray != null)
            tray.Dispose();
        menu.Dispose();
        surface.Dispose();
        DeleteDC(dc);
        base.OnFormClosed(e);
    }
    // Ctrl+Alt+B membuka atau menutup obrolan dari aplikasi mana pun.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312)
        {
            if (chat.IsVisible)
                chat.Close();
            else
                openChat();
        }
        base.WndProc(ref m);
    }
    const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    bool startsWithWindows
    {
        get
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(runKey))
                return k != null && (k.GetValue("Bamboo") as string) == "\"" + Application.ExecutablePath + "\"";
        }
        set
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(runKey))
                if (value)
                    k.SetValue("Bamboo", "\"" + Application.ExecutablePath + "\"");
                else
                    k.DeleteValue("Bamboo", false);
        }
    }
    // Pesan dari proses Bamboo lain: installer meminta tutup, ikon yang diklik lagi meminta obrolan dibuka.
    const string id = "Bamboo.Desktop.Companion";
    void listen(string name, MethodInvoker action)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, id + "." + name);
        ThreadPool.RegisterWaitForSingleObject(signal, delegate
        {
            try
            {
                if (!stop)
                    BeginInvoke(action);
            }
            catch (InvalidOperationException) { }
        }, null, -1, false);
    }
    static void signalRunning(string name)
    {
        EventWaitHandle signal;
        if (EventWaitHandle.TryOpenExisting(id + "." + name, out signal))
            using (signal)
                signal.Set();
    }
    static void quitRunning()
    {
        // Tunggu sampai prosesnya benar-benar berhenti, karena file EXE terkunci selama masih hidup.
        int self = Process.GetCurrentProcess().Id;
        var others = Process.GetProcessesByName("Bamboo");
        signalRunning("Quit");
        foreach (var other in others)
            using (other)
                try
                {
                    if (other.Id != self)
                        other.WaitForExit(8000);
                }
                catch (System.ComponentModel.Win32Exception) { }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void run(bool check, bool updated)
    {
        Application.Run(new Pet(check) { justUpdated = updated });
    }
    [STAThread]
    static void Main(string[] args)
    {
        // --quit dipakai installer dan uninstaller, tanpa memuat DLL lain.
        if (args.Length > 0 && args[0] == "--quit")
        {
            quitRunning();
            return;
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        bool check = args.Length > 0 && args[0] == "--test", first;
        using (new Mutex(true, id + (check ? ".Test" : ""), out first))
            if (first)
                run(check, args.Length > 0 && args[0] == "--updated");
            else if (!check)
                signalRunning("Open");
    }
}

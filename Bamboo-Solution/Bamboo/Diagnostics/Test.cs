using System;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Speech.Synthesis;
using System.Threading;
partial class Pet
{
    class Mock : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            string path = req.RequestUri.AbsolutePath, s = "";
            if (path == "/v1/models")
                s = "{\"data\":[{\"id\":\"model-simulasi\"}]}";
            if (path == "/v1/chat/completions" && (await req.Content.ReadAsStringAsync()).Contains("model-simulasi"))
                s = "{\"choices\":[{\"message\":{\"content\":\"[gemas] Aduh!\"}}]}";
            if ((path == "/v1/audio/transcriptions" || path == "/inference") && req.Content is MultipartFormDataContent)
                s = "{\"text\":\"Halo\"}";
            return new HttpResponseMessage { Content = new StringContent(s) };
        }
    }
    class ClaudeMock : HttpMessageHandler
    {
        public string Body, Path, Reply = "{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-opus-5-6\",\"content\":[{\"type\":\"thinking\",\"thinking\":\"\",\"signature\":\"x\"},{\"type\":\"text\",\"text\":\"[senang] Halo dari Claude\"}],\"stop_reason\":\"end_turn\",\"stop_sequence\":null,\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}";
        public System.Net.HttpStatusCode Status = System.Net.HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            Path = req.RequestUri.Host + req.RequestUri.AbsolutePath;
            Body = await req.Content.ReadAsStringAsync();
            return new HttpResponseMessage(Status) { RequestMessage = req, Content = new StringContent(Reply, System.Text.Encoding.UTF8, "application/json") };
        }
    }
    async Task claudeTests()
    {
        var mock = new ClaudeMock();
        Claude.TestClient = new HttpClient(mock);
        provider = 4;
        model = Claude.DefaultModel;
        claudeKey = "uji";
        history.Clear();
        Verify(await ask("halo") == "[senang] Halo dari Claude" && history.Count == 2, "Claude reply");
        await ask("lagi");
        dynamic sent = json.DeserializeObject(mock.Body);
        Verify(mock.Path == "api.anthropic.com/v1/messages" && sent["model"] == "claude-opus-5-6" && sent["fallbacks"] == "default" && sent["output_config"]["effort"] == "medium", "Claude request");
        Verify(sent["messages"].Length == 3 && sent["messages"][1]["role"] == "assistant" && sent["messages"][2]["content"] == "lagi" && ((string)sent["system"]).StartsWith("Kamu Bamboo"), "Claude history");
        mock.Reply = mock.Reply.Replace("end_turn", "refusal");
        Verify((await claudeError()).Contains("tidak bisa menjawab") && history.Count == 4, "Claude refusal");
        mock.Reply = "{\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"invalid x-api-key\"}}";
        mock.Status = System.Net.HttpStatusCode.Unauthorized;
        Verify((await claudeError()).Contains("API key Claude"), "Claude key error");
        mock.Status = System.Net.HttpStatusCode.NotFound;
        Verify((await claudeError()).Contains("tidak ditemukan"), "Claude model error");
        mock.Status = System.Net.HttpStatusCode.ServiceUnavailable;
        Verify((await claudeError()).Contains("sibuk"), "Claude busy error");
        history.Clear();
        model = "";
    }
    async Task<string> claudeError()
    {
        try
        {
            await ask("uji");
            return "";
        }
        catch (InvalidOperationException e) { return e.Message; }
    }
    bool done;
    async void extra()
    {
        try
        {
            mood = "tenang";
            http.Dispose();
            http = new HttpClient(new Mock());
            provider = 1;
            string a = await ask("halo");
            answer(a, false);
            if (act != "gemas" || chat.LastMessage != "Aduh!" || history.Count != 2)
                throw new Exception("chat");
            File.AppendAllText("test.txt", "mock chat OK\n");
            provider = 3;
            key = "test";
            byte[] wav = Recorder.Wav(new byte[32000]);
            if (await transcript(wav) != "Halo")
                throw new Exception("STT");
            File.AppendAllText("test.txt", "mock STT OK\n");
            await claudeTests();
            await agentTests();
            await updateTests();
            provider = 0;
            whisper = true;
            if (await transcript(wav) != "Halo")
                throw new Exception("Whisper");
            File.AppendAllText("test.txt", "mock Whisper OK\n");
            whisper = false;
            byte[] audio = await Task.Run(() => synthesize("Hello, how are you today"));
            File.AppendAllText("test.txt", "SAPI WAV " + audio.Length + " bytes\n");
            try
            {
                var text = await transcript(audio);
                File.AppendAllText("test.txt", "SAPI heard " + text + "\n");
            }
            catch (InvalidOperationException e) { File.AppendAllText("test.txt", e.Message); }
        }
        catch (Exception e) { File.AppendAllText("test.txt", e.ToString()); }
        finally { done = true; }
    }
    void Verify(bool ok, string name)
    {
        if (!ok)
            throw new Exception("FAIL " + name);
        File.AppendAllText("test.txt", "PASS " + name + "\n");
    }
    void memoryTests()
    {
        if (book.Active)
        {
            if (book.facts.Contains("panggil saya Mas Uji"))
                Verify(nickname() == "Mas Uji", "restart nickname");
            Verify(local("/cari pandan").Contains("pandan"), "restart recall");
            Verify(local("/cari deploy").Contains("versi uji"), "restart chat");
            Verify(local("/kebiasaan").Contains("3 hari"), "restart habits");
            book.Active = false;
        }
        string root = Path.Combine(Environment.CurrentDirectory, "isolated-test", "Vault-" + Guid.NewGuid().ToString("N"));
        configure(root, true, false);
        Verify(called() == "" && demo("halo") == "[dadah] Halo! Aku Bamboo.", "greeting without name");
        local("panggil saya Mas Uji");
        Verify(demo("halo") == "[dadah] Halo, Mas Uji! Aku Bamboo.", "greeting with name");
        Verify(nickname() == "Mas Uji", "nickname");
        local("saya sedang fokus");
        Verify(mood == "fokus", "focus");
        local("sudah selesai");
        Verify(mood == "tenang", "focus end");
        local("ingat bahwa saya suka teh pandan");
        Verify(local("/cari pandan").Contains("pandan"), "fact");
        for (int i = 1; i <= 2; i++)
            book.Save(DateTime.Today.AddDays(-i).AddHours(9), "deploy versi uji", "OK");
        Verify(book.Patterns() == "", "no early inference");
        book.Save(DateTime.Today.AddDays(-3).AddHours(9), "deploy versi uji", "OK");
        Verify(local("/kebiasaan").Contains("3 hari"), "habit");
        Verify(local("apa yang kita bahas kemarin").Contains("versi uji"), "yesterday");
        File.AppendAllText(book.Profile, "\n- Warna favorit hijau\n");
        Verify(local("/cari hijau").Contains("hijau"), "Obsidian edit");
        Verify(local("/ingat token sk-abcdefghijk") != null && !File.ReadAllText(book.Profile).Contains("sk-"), "filter");
        provider = 3;
        share = false;
        local("teh");
        Verify(context == "", "cloud isolation");
        provider = 4;
        local("teh");
        Verify(context == "" && !instructions().Contains("Uji"), "Claude isolation");
        share = true;
        local("teh");
        Verify(context.Contains("pandan"), "opt in");
        share = false;
        provider = 1;
        local("deploy");
        Verify(context.Contains("versi uji"), "local retrieval");
        provider = 0;
        feel("saya capek");
        Verify(expression("diam") == "sedih", "empathy");
        feel("hore berhasil");
        Verify(expression("diam") == "senang", "celebrate");
        mood = "tenang";
        context = "";
        book.Active = false;
    }
    void postureTests()
    {
        int cx = (int)(x + size * .47f), cy = (int)(y + size * .4f);
        Verify(gaze(new Point(cx - 2000, cy)).X < -.99f && gaze(new Point(cx + 2000, cy)).X > .99f, "eyes left and right");
        Verify(gaze(new Point(cx, cy - 2000)).Y < -.99f && gaze(new Point(cx, cy + 2000)).Y > .99f, "eyes up and down");
        Verify(Math.Abs(gaze(new Point(cx, cy)).X) < .05f, "eyes centered");
        sideways = false;
        side = 0;
        openChat();
        posture(1);
        Verify(!sideways && side == 0, "sits upright");
        press(Point.Empty);
        release();
        for (int i = 0; i < 20; i++)
            posture(.07f);
        Verify(sideways && side > .9f, "click turns sideways");
        double real = now;
        now = real + restAfter - 1;
        posture(.07f);
        Verify(sideways, "stays sideways before two minutes");
        chat.Input.Text = "a";
        chat.Input.Clear();
        now = real + restAfter + 60;
        posture(.07f);
        Verify(sideways, "typing counts as activity");
        now = real + 2 * restAfter;
        for (int i = 0; i < 30; i++)
            posture(.07f);
        Verify(!sideways && side == 0, "upright after two idle minutes");
        now = real;
        touch();
    }
    void assistantTests()
    {
        var t = new DateTime(2026, 1, 28, 14, 27, 0);
        string rest;
        Action<string, DateTime?> at = (s, expected) => Verify(Clock.Parse(s, t, out rest) == expected, "time " + s);
        at("10 menit lagi untuk minum", t.AddMinutes(10));
        at("2 jam 30 menit lagi", t.AddMinutes(150));
        at("setengah jam lagi", t.AddMinutes(30));
        at("sejam lagi", t.AddHours(1));
        at("jam 15.30 rapat", t.Date.AddHours(15.5));
        at("jam 3 rapat", t.Date.AddHours(15));
        at("jam 3 sore", t.Date.AddHours(15));
        at("jam 10 rapat 30 menit", t.Date.AddHours(22));
        at("besok jam 7 pagi olahraga", t.Date.AddDays(1).AddHours(7));
        at("jam 7 pagi", t.Date.AddDays(1).AddHours(7));
        at("jam 12 malam", t.Date.AddDays(1));
        at("jam 25", null);
        at("minum obat", null);

        reminders.Clear();
        Verify(assist("ingatkan saya 10 menit lagi untuk minum air").Contains("Minum air") && reminders.Count == 1, "reminder");
        Verify(assist("Tolong ingatkan jam 23.59 kirim laporan.").Contains("23.59") && reminders.Count == 2, "reminder clock");
        loadReminders();
        Verify(reminders.Count == 2 && assist("daftar pengingat").Contains("1. "), "reminder saved");
        assist("hapus pengingat 1");
        Verify(reminders.Count == 1, "reminder delete");
        Verify(assist("ingatkan minum obat").Contains("Kapan"), "reminder needs time");
        Verify(assist("ingatkan bahwa saya suka teh") == null && assist("/cari teh") == null, "memory commands untouched");
        reminders.Clear();
        reminders.Add(new Reminder { When = DateTime.Now.AddSeconds(-1), Text = "Uji" });
        nextCheck = 0;
        checkReminders();
        Verify(reminders.Count == 0 && chat.LastMessage.EndsWith("Uji"), "reminder due");
        chat.Close();
        Verify(!chat.IsVisible, "chat hides");
        say("Balon uji");
        Verify(bubble.IsVisible && bubble.Top + bubble.ActualHeight < (y + size) / dpi, "bubble above panda");
        openChat();
        Verify(chat.IsVisible && !bubble.IsVisible, "chat replaces bubble");

        assist("buka notepad");
        Verify(launched == "notepad.exe", "open app");
        assist("buka github.com");
        Verify(launched == "https://github.com", "open site");
        assist("cari resep soto & sate di google");
        Verify(launched == "https://www.google.com/search?q=resep%20soto%20%26%20sate", "search");
        launched = "";
        Verify(assist("buka aplikasi yang pasti tidak ada 123").Contains("tidak menemukan") && launched == "", "unknown app");
        Verify(installed().Count > 5, "start menu list");
        Verify(assist("cek komputer").Contains("RAM") && assist("jam berapa sekarang?").Contains("pukul"), "status");
        Verify(assist("kamu bisa apa?") != null && assist("saya mau buka puasa") == null && assist("lumayan capek, nih") == null, "chat is not a command");
        reminders.Clear();
        saveReminders();
    }
    void simulate()
    {
        if (frames == 3)
        {
            openChat();
            File.WriteAllText("test.txt", "");
            try
            {
                memoryTests();
                assistantTests();
                postureTests();
            }
            catch (Exception e) { File.AppendAllText("test.txt", e.ToString()); done = true; }
        }
        if (frames % 36 == 5 && frames < 290)
        {
            string a = new[] { "menguap", "bersin", "makan", "dadah", "marah gemas", "sedih", "halo", "jam" }[frames / 36];
            chat.Input.Text = a;
            submit();
            if (bubble.IsVisible || chat.LastMessage != bubble.message)
                throw new Exception("chat message");
            File.AppendAllText("test.txt", act + " " + bubble.message + "\n");
            started = now - .85;
            until = now + 1.3;
        }
        if (frames == 300)
        {
            File.AppendAllText("test.txt", "FPS " + (frames - 1) / now + "\n");
            extra();
        }
        if (done || now > 75)
            BeginInvoke((System.Windows.Forms.MethodInvoker)Close);
    }
}

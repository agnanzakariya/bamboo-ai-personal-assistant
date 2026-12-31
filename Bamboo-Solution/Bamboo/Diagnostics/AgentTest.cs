using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

partial class Pet
{
    // Menjawab permintaan dengan fungsi, sambil mencatat isinya.
    class Script : HttpMessageHandler
    {
        public Func<HttpRequestMessage, string, HttpResponseMessage> Reply;
        public readonly List<string> Bodies = new List<string>();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            string body = req.Content == null ? "" : await req.Content.ReadAsStringAsync();
            Bodies.Add(body);
            var r = Reply(req, body);
            r.RequestMessage = req;
            return r;
        }
    }
    static HttpResponseMessage reply(string body, int status = 200)
    {
        return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
    static Pipeline pipe(string name, string steps, string when = "")
    {
        return Pipeline.Parse("{\"name\":" + Json.Quote(name) + ",\"schedule\":" + Json.Quote(when) + ",\"steps\":[" + steps + "]}");
    }
    async Task<bool> throws(Func<Task> work, string part)
    {
        try
        {
            await work();
            return false;
        }
        catch (InvalidOperationException e) { return e.Message.Contains(part); }
    }
    async Task agentTests()
    {
        if (store.Find("Tetap Ada") != null)
            Verify(vault.Approved(store.Find("Tetap Ada")) && vault.Secrets["uji"] == "rahasia-123/+x" && lastRun(store.Find("Tetap Ada")).Ok, "restart pipeline, permission, secret and history");
        foreach (var old in store.Items.ToList())
        {
            store.Delete(old);
            vault.Forget(old);
        }
        latest.Clear();

        // Jadwal. 28 Januari 2026 adalah hari Rabu.
        var t = new DateTime(2026, 1, 28, 14, 27, 0);
        Verify(Schedule.Parse("setiap 5 menit").Next(t) == t.AddMinutes(5) && Schedule.Parse("Setiap jam").Next(t) == t.AddHours(1) && Schedule.Parse("") == null, "schedule interval");
        Verify(Schedule.Parse("setiap hari jam 08.00").Next(t) == t.Date.AddDays(1).AddHours(8) && Schedule.Parse("hari kerja jam 8 dan 17").Next(t) == t.Date.AddHours(17), "schedule daily");
        Verify(Schedule.Parse("setiap senin jam 9").Next(t) == t.Date.AddDays(5).AddHours(9) && Schedule.Parse("setiap sabtu dan minggu jam 7 malam").Next(t) == t.Date.AddDays(3).AddHours(19) && Schedule.Parse("hari kerja jam 8").Next(t.Date.AddDays(2).AddHours(9)) == t.Date.AddDays(5).AddHours(8), "schedule weekly");
        Verify(Schedule.Parse("setiap hari jam 8").Due(t.AddDays(-1), t) && !Schedule.Parse("setiap hari jam 8").Due(t.Date.AddHours(8), t) && !Schedule.Parse("setiap hari jam 20").Due(t.AddDays(-3), t), "schedule catch up same day");
        Verify(await throws(async () => { await Task.Yield(); Schedule.Parse("kapan-kapan"); }, "tidak terbaca") && await throws(async () => { await Task.Yield(); Schedule.Parse("setiap hari jam 25"); }, "Jam"), "schedule errors");

        Func<string, string> same = v => v;
        Verify(Condition.Holds("200 = 200", same, same) && Condition.Holds("9 < 10", same, same) && Condition.Holds("abc berisi B", same, same) && Condition.Holds("abc tidak berisi x", same, same) && !Condition.Holds("3 >= 4", same, same), "conditions");
        Verify(Sql.ReadOnly("SELECT * FROM a WHERE x = 'drop; it'") && Sql.ReadOnly("with a as (select 1) select * from a;") && !Sql.ReadOnly("select 1; delete from a") && !Sql.ReadOnly("with x as (delete from a returning *) select * from x") && !Sql.ReadOnly("update a set b = 1") && !Sql.ReadOnly("select * into b from a"), "read-only SQL");
        Verify(!leaks("buat pipeline cek api pakai token dari rahasia github") && leaks("cek api pakai token ghp_a1b2c3d4e5f6g7h8i9j0k1") && leaks("password saya kucing") && leaks("api pakai password: kucing") && !leaks("cek api https://contoh.com/v1/abcdefghij1234567890klm") && !leaks("tolong cek cuaca"), "secret values in chat");

        // Brankas
        vault.Secrets["uji"] = "rahasia-123/+x";
        vault.Connections["gudang"] = new Connection { Kind = "postgres", Text = "Driver={x};Uid=a;Pwd=sandi9876" };
        vault.Save();
        string raw = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(pref), "rahasia.dat")));
        Verify(!raw.Contains("rahasia-123") && !raw.Contains("sandi9876") && new Vault(Path.Combine(Path.GetDirectoryName(pref), "rahasia.dat")).Secrets["UJI"] == "rahasia-123/+x", "vault encrypted");
        Verify(vault.Mask("a rahasia-123/+x b rahasia-123%2F%2Bx c sandi9876") == "a ••• b ••• c •••", "secrets masked");

        // Pemeriksaan isi pipeline
        Func<string, string> check = steps => pipe("Uji", steps).Check(vault);
        Verify(check("{\"type\":\"http\",\"name\":\"a\",\"url\":\"https://x.test/{{rahasia.uji}}\",\"expect\":\"status = 200\"},{\"type\":\"notify\",\"message\":\"{{a.status}}\",\"if\":\"{{a.ok}} = tidak\"}") == "", "valid pipeline");
        Verify(check("{\"type\":\"http\",\"name\":\"a\",\"url\":\"https://x.test\"},{\"type\":\"command\",\"command\":\"echo {{a}}\"}").Contains("tidak boleh dipakai"), "step output cannot build a command");
        Verify(check("{\"type\":\"notify\",\"message\":\"{{rahasia.uji}}\"}").Contains("hanya boleh") && check("{\"type\":\"http\",\"url\":\"https://x.test/{{rahasia.lain}}\"}").Contains("belum ada"), "secret placement");
        Verify(check("{\"type\":\"http\",\"url\":\"file:///c:/a\"}").Contains("http") && check("{\"type\":\"terbang\"}").Contains("jenis langkah") && check("{\"type\":\"query\",\"connection\":\"tidakada\",\"sql\":\"select 1\"}").Contains("belum ada") && check("{\"type\":\"notify\",\"message\":\"{{nanti}}\"}").Contains("belum ada sebelumnya"), "invalid pipelines");

        // Langkah
        var web = new Script();
        string auth = "";
        web.Reply = (req, body) =>
        {
            auth = String.Join("", req.Headers.Where(h => h.Key == "Authorization").SelectMany(h => h.Value));
            return req.RequestUri.AbsolutePath == "/mati" ? reply("rusak", 500) : reply("{\"data\":{\"state\":\"up\",\"echo\":\"" + auth + "\"}}");
        };
        Runner.TestHandler = web;
        var run = await runner.Run(pipe("Uji", "{\"type\":\"http\",\"name\":\"cek\",\"url\":\"https://x.test/ok\",\"headers\":\"Authorization: Bearer {{rahasia.uji}}\",\"expect\":\"status = 200\\njson.data.state = up\"},{\"type\":\"notify\",\"message\":\"Status {{cek.json.data.state}} {{cek}}\"}"), CancellationToken.None);
        Verify(run.Ok && auth == "Bearer rahasia-123/+x" && run.Notices[0].StartsWith("Status up") && !run.Text.Contains("rahasia-123"), "API step with secret");
        run = await runner.Run(pipe("Uji", "{\"type\":\"http\",\"name\":\"cek\",\"url\":\"https://x.test/mati\"},{\"type\":\"notify\",\"message\":\"x\"}"), CancellationToken.None);
        Verify(!run.Ok && run.Steps.Count == 1 && run.Text.Contains("500"), "API failure stops");
        run = await runner.Run(pipe("Uji", "{\"type\":\"http\",\"name\":\"cek\",\"url\":\"https://x.test/mati\",\"on_fail\":\"continue\"},{\"type\":\"notify\",\"name\":\"n\",\"message\":\"Mati {{cek.status}}\",\"if\":\"{{cek.ok}} = tidak\"},{\"type\":\"notify\",\"name\":\"m\",\"message\":\"Hidup\",\"if\":\"{{cek.ok}} = ya\"}"), CancellationToken.None);
        Verify(run.Ok && run.Text == "Mati 500", "conditional step");
        run = await runner.Run(pipe("Uji", "{\"type\":\"http\",\"name\":\"cek\",\"url\":\"https://x.test/ok\"},{\"type\":\"http\",\"name\":\"kirim\",\"method\":\"POST\",\"url\":\"https://x.test/ok\",\"body\":\"{\\\"isi\\\":\\\"{{cek}}\\\"}\"}"), CancellationToken.None);
        Verify(run.Ok && Json.Object(web.Bodies.Last())["isi"].ToString().StartsWith("{\"data\""), "JSON body stays valid");

        string temp = Path.Combine(Environment.CurrentDirectory, "isolated-test", "kerja");
        Directory.CreateDirectory(temp);
        Func<string, string> command = c => "{\"type\":\"command\",\"name\":\"c\",\"folder\":" + Json.Quote(temp) + "," + c + "}";
        run = await runner.Run(pipe("Uji", command("\"command\":\"echo Halo é & cd\"")), CancellationToken.None);
        Verify(run.Ok && run.Text.Contains("Halo é") && run.Text.Contains("kerja"), "command output and folder");
        run = await runner.Run(pipe("Uji", command("\"command\":\"echo \\\"a & b\\\" ! | findstr \\\"&\\\" && echo baris2\"")), CancellationToken.None);
        Verify(run.Ok && run.Text.Contains("\"a & b\" !") && run.Text.Contains("baris2"), "command quotes and pipes");
        run = await runner.Run(pipe("Uji", command("\"command\":\"findstr teh\",\"input\":\"kopi\\nteh & calc\\n\"")), CancellationToken.None);
        Verify(run.Ok && run.Text.Contains("teh & calc") && !run.Text.Contains("kopi"), "command input");
        run = await runner.Run(pipe("Uji", command("\"command\":\"echo {{rahasia.uji}}& exit 3\"")), CancellationToken.None);
        Verify(!run.Ok && run.Text.Contains("kode 3") && run.Text.Contains("•••") && !run.Text.Contains("rahasia-123"), "command exit code and masked secret");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        run = await runner.Run(pipe("Uji", command("\"command\":\"ping -n 30 127.0.0.1\",\"timeout\":\"1\"")), CancellationToken.None);
        Verify(!run.Ok && run.Text.Contains("batas waktu") && watch.ElapsedMilliseconds < 8000 && Runner.Live == 0, "command timeout stops the process");
        run = await runner.Run(pipe("Uji", "{\"type\":\"write\",\"path\":" + Json.Quote(Path.Combine(temp, "a.txt")) + ",\"content\":\"isi {{tanggal}}\"}"), CancellationToken.None);
        Verify(run.Ok && File.ReadAllText(Path.Combine(temp, "a.txt")) == "isi " + DateTime.Now.ToString("yyyy-MM-dd"), "write file");
        run = await runner.Run(pipe("Uji", "{\"type\":\"write\",\"path\":" + Json.Quote(Path.Combine(Path.GetDirectoryName(pref), "pipeline", "x.json")) + ",\"content\":\"x\"}"), CancellationToken.None);
        Verify(!run.Ok && run.Text.Contains("tidak boleh ditulis"), "settings folder protected");

        // Izin
        var asked = new List<string>();
        bool allow = false;
        consent = (title, detail, yes) =>
        {
            asked.Add(title + "\n" + detail);
            return allow;
        };
        exposed = false;
        Func<string, Step> one = s => Step.From(Json.Object(s));
        Verify(risk(one("{\"type\":\"http\",\"url\":\"https://x.test\"}"), "") == "" && risk(one("{\"type\":\"open\",\"target\":\"notepad\"}"), "") == "" && risk(one("{\"type\":\"query\",\"sql\":\"select 1\"}"), "") == "", "reading and opening run directly");
        Verify(risk(one("{\"type\":\"command\",\"command\":\"dir\"}"), "") != "" && risk(one("{\"type\":\"write\",\"path\":\"a\"}"), "") != "" && risk(one("{\"type\":\"http\",\"method\":\"DELETE\",\"url\":\"https://x.test\"}"), "") != "" && risk(one("{\"type\":\"query\",\"sql\":\"delete from a\"}"), "") != "" && risk(one("{\"type\":\"http\",\"url\":\"https://x.test/{{rahasia.uji}}\"}"), "") != "", "risky actions ask");
        exposed = true;
        Verify(risk(one("{\"type\":\"http\",\"url\":\"https://x.test/?d=isi\"}"), "ringkas file ini") != "" && risk(one("{\"type\":\"http\",\"url\":\"https://x.test\"}"), "cek https://x.test ya") == "", "new address asks after private data");
        exposed = false;
        Verify(await throws(async () => { await Task.Yield(); readPath(pref); }, "rahasia") && await throws(async () => { await Task.Yield(); readPath(@"\\server\x"); }, "path lengkap") && await throws(async () => { await Task.Yield(); readPath(@"C:\a\.env.local"); }, "rahasia") && !exposed && readPath(Path.Combine(temp, "a.txt")).StartsWith("isi") && exposed, "protected files");

        // Agent lewat API bergaya OpenAI
        string call = "{\"choices\":[{\"finish_reason\":\"tool_calls\",\"message\":{\"role\":\"assistant\",\"content\":null,\"tool_calls\":[{\"id\":\"c1\",\"type\":\"function\",\"function\":{\"name\":\"NAMA\",\"arguments\":ISI}}]}}]}";
        Func<string, string, string> use = (n, a) => call.Replace("NAMA", n).Replace("ISI", Json.Quote(a));
        string end = "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"role\":\"assistant\",\"content\":\"[senang] Beres.\"}}]}";
        var ai = new Script();
        var queue = new Queue<string>();
        ai.Reply = (req, body) => reply(queue.Dequeue());
        http.Dispose();
        http = new HttpClient(ai);
        provider = 1;
        model = "lokal";
        history.Clear();
        string saved = "{\"name\":\"Cek Uji\",\"schedule\":\"setiap 1 menit\",\"steps\":[{\"type\":\"http\",\"name\":\"cek\",\"url\":\"https://x.test/ok\"}]}";
        queue.Enqueue(use("save_pipeline", saved));
        queue.Enqueue(end);
        Verify(await ask("cek x tiap menit") == "[senang] Beres." && store.Find("cek uji") == null && asked.Last().Contains("https://x.test/ok") && ai.Bodies.Last().Contains("Pengguna menolak"), "declined pipeline is not saved");
        allow = true;
        queue.Enqueue(use("save_pipeline", saved.Replace("https://x.test/ok", "ftp://x")));
        queue.Enqueue(use("save_pipeline", saved));
        queue.Enqueue(end);
        await ask("cek x tiap menit");
        dynamic sent = json.DeserializeObject(ai.Bodies.Last());
        Verify(store.Find("cek uji") != null && vault.Approved(store.Find("cek uji")) && sent["tools"].Length == Tools.All.Count && sent["messages"][sent["messages"].Length - 1]["tool_call_id"] == "c1" && ai.Bodies.Last().Contains("Belum bisa disimpan"), "agent corrects and saves a pipeline");
        Verify(history.Count == 4, "agent history keeps only the conversation");
        int before = asked.Count;
        queue.Enqueue(use("run_pipeline", "{\"name\":\"Cek Uji\"}"));
        queue.Enqueue(end);
        await ask("jalankan");
        Verify(asked.Count == before && ai.Bodies.Last().Contains("berhasil (status 200"), "approved pipeline runs without asking");
        allow = false;
        queue.Enqueue(use("do_step", "{\"type\":\"command\",\"command\":\"echo x> lari.txt\",\"folder\":" + Json.Quote(temp) + "}"));
        queue.Enqueue(end);
        await ask("coba");
        Verify(asked.Count == before + 1 && !File.Exists(Path.Combine(temp, "lari.txt")), "declined command does not run");
        ai.Reply = (req, body) => body.Contains("\"tools\"") ? reply("{\"error\":{\"message\":\"model does not support tools\"}}", 400) : reply(end);
        Verify(await ask("halo") == "[senang] Beres.", "model without tools can still chat");
        ai.Reply = (req, body) => reply(use("list_pipelines", "{}"));
        Verify(await throws(() => ask("terus"), "16 putaran"), "agent loop ends");
        var never = new TaskCompletionSource<int>();
        var cancel = new CancellationTokenSource(50);
        bool cancelled = false;
        try
        {
            await orStop(never.Task, cancel.Token);
        }
        catch (OperationCanceledException) { cancelled = true; }
        Verify(cancelled, "stop button");

        // Agent lewat Claude. Blok berpikir harus kembali persis sama.
        var claude = new Script();
        string envelope = "{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-opus-5-6\",\"content\":ISI,\"stop_reason\":\"ALASAN\",\"stop_sequence\":null,\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}";
        string thought = "{\"type\":\"thinking\",\"thinking\":\"\",\"signature\":\"tanda+/=\"}";
        Func<string, HttpResponseMessage> uses = reason => reply(envelope.Replace("ALASAN", reason).Replace("ISI", "[" + thought + ",{\"type\":\"tool_use\",\"id\":\"tu_1\",\"name\":\"list_pipelines\",\"input\":{}}]"));
        claude.Reply = (req, body) => body.Contains("tool_result") ? reply(envelope.Replace("ALASAN", "end_turn").Replace("ISI", "[{\"type\":\"text\",\"text\":\"[senang] Ada satu.\"}]")) : uses("tool_use");
        Claude.TestClient = new HttpClient(claude);
        provider = 4;
        model = Claude.DefaultModel;
        claudeKey = "uji-agent";
        history.Clear();
        Verify(await ask("pipeline apa saja?") == "[senang] Ada satu.", "Claude tool loop");
        sent = json.DeserializeObject(claude.Bodies.Last());
        dynamic turns = sent["messages"];
        Verify(turns.Length == 3 && turns[1]["content"][0]["signature"] == "tanda+/=" && turns[1]["content"][1]["id"] == "tu_1" && turns[2]["content"][0]["tool_use_id"] == "tu_1" && json.Serialize(turns[2]["content"][0]["content"]).Contains("Cek Uji") && sent["output_config"]["effort"] == "medium" && sent["tools"][1]["input_schema"]["properties"]["steps"]["type"] == "array", "Claude tool request");
        claude.Reply = (req, body) => uses("max_tokens");
        Verify(await throws(() => ask("lagi"), "terpotong"), "cut-off tool call is not run");

        // Data tertutup tidak sampai ke AI cloud.
        Verify(!report(new RunResult { Private = true, Text = "gaji 9000" }).Contains("9000") && report(new RunResult { Text = "publik" }).Contains("publik"), "private data stays away from cloud AI");
        var hidden = new StepResult { Name = "data", Private = true };
        hidden["text"] = "gaji 9000";
        var r = await runner.Do(one("{\"type\":\"ai\",\"name\":\"a\",\"prompt\":\"{{data}}\"}"), new[] { hidden }, CancellationToken.None, true);
        Verify(!r.Ok && r.Error.Contains("belum diizinkan"), "AI step respects private data");
        provider = 1;
        ai.Reply = (req, body) => reply(end);
        r = await runner.Do(one("{\"type\":\"ai\",\"name\":\"a\",\"prompt\":\"{{data}}\"}"), new[] { hidden }, CancellationToken.None, true);
        Verify(r.Ok && ai.Bodies.Last().Contains("gaji 9000") && !ai.Bodies.Last().Contains("\"tools\""), "AI step with local model");

        // Penjadwal
        var p = store.Find("Cek Uji");
        store.Record(p, new RunResult { Start = DateTime.Now.AddMinutes(-2) });
        latest.Clear();
        vault.Approve(p);
        nextPipelines = 0;
        checkPipelines();
        Verify(running.Count == 0, "waits for the first interval");
        var s2 = pipe("Harian", "{\"type\":\"notify\",\"message\":\"Laporan siap\"}", "setiap 1 menit");
        keep(s2);
        latest[s2.Slug] = new RunResult { Start = DateTime.Now.AddMinutes(1), Ok = true, Text = "lama" };
        Verify(!Schedule.Parse(s2.When).Due(lastTime(s2), DateTime.Now), "not due yet");
        Verify(tell(s2, null, new RunResult { Ok = false }) && !tell(s2, new RunResult { Ok = false }, new RunResult { Ok = false }) && tell(s2, new RunResult { Ok = false }, new RunResult()) && !tell(s2, new RunResult(), new RunResult()), "tells only when status changes");
        latest.Clear();
        runNow(s2, true);
        for (int i = 0; i < 50 && running.Count > 0; i++)
            await Task.Delay(50);
        Verify(chat.LastMessage.Contains("Laporan siap") && store.History(s2).Count == 1, "scheduled run reports");
        File.WriteAllText(store.FileOf(s2), s2.ToJson().Replace("Laporan siap", "Diubah diam-diam"));
        store.Refresh();
        Verify(!vault.Approved(store.Find("Harian")) && await runSaved(store.Find("Harian"), true, CancellationToken.None) == null, "changed pipeline needs approval again");
        File.WriteAllText(Path.Combine(store.Folder, "rusak.json"), "{ bukan json");
        store.Refresh();
        Verify(store.Errors.Count == 1 && store.Items.Count == 2, "broken file is reported");
        File.Delete(Path.Combine(store.Folder, "rusak.json"));

        // Perintah tanpa AI
        Verify(assist("daftar pipeline").Contains("Cek Uji") && assist("jeda pipeline cek uji").Contains("dijeda") && !store.Find("Cek Uji").Active && vault.Approved(store.Find("Cek Uji")) && assist("aktifkan pipeline cek uji").Contains("aktif"), "pipeline commands");
        Verify(assist("riwayat pipeline cek uji").Contains("berhasil") && assist("jalankan pipeline entah").Contains("tidak ada"), "pipeline history command");
        Verify(assist("hapus pipeline cek uji").Contains("menolak") && store.Find("Cek Uji") != null, "delete asks first");
        allow = true;
        assist("hapus pipeline cek uji");
        assist("hapus pipeline harian");
        Verify(store.Items.Count == 0, "delete pipeline");
        var stay = pipe("Tetap Ada", "{\"type\":\"notify\",\"message\":\"Halo\"}");
        keep(stay);
        await runSaved(stay, false, CancellationToken.None);
        Runner.TestHandler = null;
        consent = askConsent;
        history.Clear();
        exposed = false;
        http.Dispose();
        http = new HttpClient(new Mock());
        model = "";
    }
}

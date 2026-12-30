using System;
using System.Text;
using System.IO;
using System.Net.Http;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;
partial class Pet
{
    HttpClient http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(70) };
    JavaScriptSerializer json = new JavaScriptSerializer();
    List<object> history = new List<object>();
    string rootUrl
    {
        get
        {
            return provider == 3 ? "https://api.openai.com/v1/" : provider == 2 ? "http://127.0.0.1:11434/v1/" : "http://127.0.0.1:1234/v1/";
        }
    }
    async Task<dynamic> request(string route, HttpContent content)
    {
        using (var req = new HttpRequestMessage(content == null ? HttpMethod.Get : HttpMethod.Post, route == "inference" && provider != 3 ? "http://127.0.0.1:8080/inference" : rootUrl + route))
        {
            if (provider == 3)
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            req.Content = content;
            using (var r = await http.SendAsync(req))
            {
                if (!r.IsSuccessStatusCode)
                    throw new InvalidOperationException("HTTP " + (int)r.StatusCode + " · Periksa model, akses dan kuota.");
                return json.DeserializeObject(await r.Content.ReadAsStringAsync());
            }
        }
    }
    async Task<string> ask(string t)
    {
        if (provider == 0)
            return demo(t);
        string system = "Kamu Bamboo, panda asisten desktop Agnan. Jawab hangat, ringkas, akurat dalam bahasa pengguna, default Indonesia. Gunakan teks biasa. Kamu sendiri tidak bisa menjalankan aksi atau membaca file. Aplikasi menjalankan perintah pengguna seperti “ingatkan 10 menit lagi untuk minum”, “buka notepad”, “cari resep di google” dan “cek komputer”. Jika diminta aksi seperti itu, sarankan kalimatnya dan jangan mengaku sudah melakukannya. Awali dengan satu tag ekspresi sesuai isi: [senang], [sedih] untuk empati, [gemas] hanya untuk candaan, [dadah], [pikir], [makan], [bersin], [menguap], atau [diam]. Usahakan kurang dari 220 karakter kecuali diminta detail." + instructions();
        if (provider == 4)
        {
            var turns = new List<string>();
            foreach (dynamic past in history)
                turns.Add((string)past.content);
            turns.Add(t);
            string reply = await Claude.Ask(claudeKey, model, system, turns);
            remember(t, reply);
            return reply.Trim();
        }
        if (model == "")
        {
            dynamic list = await request("models", null);
            if (list["data"].Length == 0)
                throw new InvalidOperationException("Belum ada model aktif.");
            model = list["data"][0]["id"];
        }
        var msgs = new List<object> { new { role = "system", content = system } };
        msgs.AddRange(history);
        var user = new
        {
            role = "user",
            content = t
        };
        msgs.Add(user);
        dynamic result = await request("chat/completions", new StringContent(json.Serialize(new
        {
            model = model,
            messages = msgs,
            stream = false
        }), Encoding.UTF8, "application/json"));
        string text = result["choices"][0]["message"]["content"];
        remember(t, text);
        return text.Trim();
    }
    void remember(string question, string text)
    {
        if (String.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Model tidak mengirim teks.");
        history.Add(new { role = "user", content = question });
        history.Add(new { role = "assistant", content = text });
        if (history.Count > 12)
            history.RemoveRange(0, 2);
    }
    string demo(string t)
    {
        string a = t.ToLowerInvariant();
        if (Regex.IsMatch(a, "marah|gemas|gemes|angry"))
            return "[gemas] Hmph! Siapa yang ambil bambu terakhirku?";
        if (Regex.IsMatch(a, "bersin|sneeze"))
            return "[bersin] Ha... hacii! Sepertinya ada serbuk bambu di hidungku.";
        if (Regex.IsMatch(a, "makan|lapar|bambu|hungry"))
            return "[makan] Kriuk! Mau satu ruas juga, Agnan?";
        if (Regex.IsMatch(a, "menguap|ngantuk|tidur|yawn"))
            return "[menguap] Huaaah... aku istirahat sebentar di sini, ya.";
        if (Regex.IsMatch(a, "sedih|lelah|capek|sad"))
            return "[sedih] Wah, hari yang panjang ya.\nMau cerita atau istirahat dulu?";
        if (Regex.IsMatch(a, "dadah|bye|wave"))
            return "[dadah] Sampai nanti, Agnan! 👋";
        if (Regex.IsMatch(a, "halo|hai|hello|pagi"))
            return "[dadah] Halo, Agnan! Aku Bamboo.";
        if (a.Contains("jam"))
            return "[senang] Sekarang pukul " + DateTime.Now.ToString("HH.mm") + ".";
        return "[pikir] Aku masih dalam mode demo, jadi belum bisa ngobrol bebas. Hubungkan AI dulu, atau tanya “kamu bisa apa”.";
    }
    void answer(string raw, bool read)
    {
        var m = Regex.Match(raw, @"^\[(diam|dadah|senang|sedih|gemas|pikir|bersin|makan|menguap)\]\s*", RegexOptions.IgnoreCase);
        string text = raw.Substring(m.Length).Trim();
        if (provider == 0 && book.Active)
            text = text.Replace("Agnan", nickname());
        if (text.Length == 0)
            text = "Boleh ulangi pertanyaannya?";
        string a = m.Success ? m.Groups[1].Value.ToLowerInvariant() : Regex.IsMatch(text, "maaf|sedih|prihatin", RegexOptions.IgnoreCase) ? "sedih" : text.Contains("!") ? "senang" : "diam";
        play(expression(a), 3.6);
        append("Bamboo", text);
        offer(text);
        say(text, Math.Min(22, Math.Max(7, text.Length * .078)));
        if (read && chat.IsVisible)
            speak(text);
    }
    void enable()
    {
        chat.SetBusy(busy, recording);
        chat.SetStatus(badge());
    }
    void fail(Exception e)
    {
        string why = e is InvalidOperationException ? e.Message : e is TaskCanceledException ? "Waktu tunggu habis." : "Cek koneksi AI, model, atau perangkat suara.";
        append("Bamboo", why);
        play("sedih");
        say(why);
    }
    void submit()
    {
        if (!busy && !recording && chat.Input.Text.Trim() != "")
        {
            string t = chat.Input.Text.Trim();
            chat.Input.Clear();
            run(t, null);
        }
    }
    void send(string t)
    {
        if (!busy && !recording)
            run(t, null);
    }
    // Pilihan cepat mengikuti isi jawaban terakhir.
    void offer(string text)
    {
        if (mood == "empati" && text.Contains("istirahat"))
            chat.Offer(new Chip("heart", "Mau cerita"), new Chip("coffee", "Istirahat dulu"));
        else if (text.Contains("Kapan kamu mau kembali"))
            chat.Offer(new Chip("coffee", "Ingatkan 15 menit lagi untuk kembali"), new Chip(null, "Ingatkan 1 jam lagi untuk kembali"));
        else if (text.Contains("mode demo"))
            chat.Offer(new Chip(null, "Atur AI", settings), new Chip(null, "Kamu bisa apa?"));
        else
            chat.Offer();
    }
    async void run(string t, byte[] wav)
    {
        touch();
        silence();
        if (wav == null)
            append("Kamu", t);
        chat.Offer();
        busy = true;
        enable();
        play("pikir", 5);
        say(wav == null ? "Sebentar, aku pikir dulu..." : "Aku dengarkan dulu...", 75);
        try
        {
            if (wav != null)
                t = await transcript(wav);
            if (stop)
                return;
            if (String.IsNullOrWhiteSpace(t))
                throw new InvalidOperationException("Suara belum terbaca. Periksa bahasa pengenal suara Windows.");
            if (wav != null)
                append("Kamu", t);
            string raw = local(t);
            bool record = raw == null;
            if (record)
                raw = await ask(t);
            if (!stop)
            {
                if (record && book.Active)
                    try
                    {
                        book.Save(DateTime.Now, t, Regex.Replace(raw, @"^\[\w+\]\s*", ""));
                    }
                    catch { memoryError(); }
                answer(raw, reading || wav != null);
            }
        }
        catch (Exception e) { if (!stop) fail(e); }
        finally { busy = false; if (!stop) { enable(); if (chat.IsActive) chat.Input.Focus(); } }
    }
    int serial;
    System.Media.SoundPlayer player;
    static byte[] synthesize(string text)
    {
        dynamic v = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice"));
        dynamic m = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpMemoryStream"));
        try
        {
            try
            {
                dynamic voices = v.GetVoices("Language=421", "");
                if (voices.Count > 0)
                    v.Voice = voices.Item(0);
            }
            catch (COMException) { }
            m.Format.Type = 18;
            v.AudioOutputStream = m;
            v.Speak(text, 16);
            return Recorder.Wav((byte[])m.GetData());
        }
        finally { Marshal.FinalReleaseComObject(v); Marshal.FinalReleaseComObject(m); }
    }
    async void speak(string text)
    {
        int id = ++serial;
        try
        {
            byte[] wav = await Task.Run(() => synthesize(text.Length > 2400 ? text.Substring(0, 2400) : text));
            if (id != serial || stop)
                return;
            using (var ms = new MemoryStream(wav))
            using (var sound = new System.Media.SoundPlayer(ms))
            {
                player = sound;
                talking = true;
                await Task.Run(() => sound.PlaySync());
            }
        }
        catch { if (!stop && id == serial) append("Audio", "Suara Windows belum tersedia. Cek speaker dan paket suara."); }
        finally { if (id == serial) { talking = false; player = null; } }
    }
    void silence()
    {
        serial++;
        talking = false;
        if (player != null)
            try
            {
                player.Stop();
            }
            catch { }
        player = null;
    }
    Recorder recorder; bool recording; double recAt;
    void cancelMic()
    {
        if (recorder != null)
        {
            recorder.Dispose();
            recorder = null;
        }
        recording = false;
        enable();
    }
    void toggleMic()
    {
        if (recording)
        {
            finishMic();
            return;
        }
        silence();
        recorder = new Recorder();
        try
        {
            recorder.Start();
        }
        catch (Exception e) { cancelMic(); fail(e); return; }
        recording = true;
        recAt = now;
        enable();
        play("pikir", 4);
        say("Aku mendengarkan. Klik Selesai untuk mengirim.", 31);
    }
    void finishMic()
    {
        if (!recording)
            return;
        byte[] data = null;
        try
        {
            data = recorder.End();
        }
        catch (Exception e) { fail(e); }
        finally { cancelMic(); }
        if (data != null)
            run("", data);
    }
    async Task<string> transcript(byte[] data)
    {
        if (provider == 3 || whisper)
        {
            using (var form = new MultipartFormDataContent())
            {
                if (provider == 3)
                    form.Add(new StringContent("gpt-transcribe"), "model");
                else
                {
                    form.Add(new StringContent("json"), "response_format");
                    form.Add(new StringContent("id"), "language");
                }
                var part = new ByteArrayContent(data);
                part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
                form.Add(part, "file", "voice.wav");
                dynamic res = await request(provider == 3 ? "audio/transcriptions" : "inference", form);
                return (string)res["text"];
            }
        }
        return await Task.Run(delegate
        {
            using (var ms = new MemoryStream(data))
            {
                RecognizerInfo pick = null;
                foreach (var v in SpeechRecognitionEngine.InstalledRecognizers())
                if (pick == null || v.Culture.Name == "id-ID")
                    pick = v;
                if (pick == null)
                    throw new InvalidOperationException("Pengenal Windows tidak ditemukan. Atur Whisper lokal atau gunakan OpenAI.");
                using (var recognizer = new SpeechRecognitionEngine(pick))
                {
                    recognizer.LoadGrammar(new DictationGrammar());
                    recognizer.SetInputToWaveStream(ms);
                    var r = recognizer.Recognize(TimeSpan.FromSeconds(7));
                    return r == null ? "" : r.Text;
                }
            }
        });
    }
    void cleanup()
    {
        if (recorder != null)
            recorder.Dispose();
        silence();
        http.Dispose();
        bubble.Close();
        chat.Closable = true;
        chat.Close();
    }
}


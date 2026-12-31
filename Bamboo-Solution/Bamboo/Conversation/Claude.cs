using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Core;
using Anthropic.Exceptions;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;

// Penghubung ke Claude lewat SDK resmi. Terpisah dari Pet agar SDK baru dimuat saat Claude dipakai.
static class Claude
{
    public const string DefaultModel = "claude-opus-5-6";
    internal static HttpClient TestClient;
    static AnthropicClient client;
    static string usedKey;

    // Key kosong berarti SDK mencari ANTHROPIC_API_KEY atau hasil masuk lewat "ant auth login".
    static AnthropicClient connect(string key)
    {
        if (client != null && usedKey == key)
            return client;
        var timeout = TimeSpan.FromSeconds(180);
        if (TestClient != null)
            client = new AnthropicClient { ApiKey = key, HttpClient = TestClient, MaxRetries = 0 };
        else if (key != "")
            client = new AnthropicClient { ApiKey = key, Timeout = timeout, MaxRetries = 1 };
        else
            client = new AnthropicClient { Timeout = timeout, MaxRetries = 1 };
        usedKey = key;
        return client;
    }

    // turns berisi pasangan pesan dan jawaban lama, lalu pesan baru pada posisi terakhir.
    public static async Task<string> Ask(string key, string model, string system, IReadOnlyList<string> turns)
    {
        return (await new Session(key, model, system, turns, null).Next(new List<ToolOutput>())).Text;
    }

    // Satu permintaan pengguna beserta semua putaran alatnya. Pesan hanya ditambah, tidak pernah diubah.
    public sealed class Session
    {
        readonly string key, model;
        readonly List<BetaMessageParam> messages = new List<BetaMessageParam>();
        readonly MessageCreateParams start;

        public Session(string key, string model, string system, IReadOnlyList<string> turns, IEnumerable<ToolSpec> tools)
        {
            this.key = key;
            this.model = model;
            for (int i = 0; i < turns.Count; i++)
                messages.Add(i % 2 == 0 ? (BetaMessageParam)new BetaUserMessageParam { Content = turns[i] } : new BetaAssistantMessageParam { Content = turns[i] });
            start = new MessageCreateParams { Model = model, MaxTokens = 16000, System = system, Messages = messages };
            // Model generasi 4.5 tidak mengenal pengaturan ini.
            if (!Regex.IsMatch(model, "-4-5"))
                start = start with { OutputConfig = new BetaOutputConfig { Effort = tools == null ? Effort.Low : Effort.Medium } };
            // Jika filter keamanan salah menolak pesan biasa, API mencoba model cadangan yang disarankan.
            if (Regex.IsMatch(model, "^claude-(opus-5(-[56])?|fable-5-[12]|sonnet-5-[56])$"))
                start = start with { Fallbacks = new Default(), Betas = new List<ApiEnum<string, AnthropicBeta>> { "server-side-fallback-2026-07-01" } };
            if (tools != null)
                start = start with { Tools = tools.Select(t => new BetaToolUnion(new BetaTool { Name = t.Name, Description = t.Description, InputSchema = InputSchema.FromRawUnchecked(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(t.Schema)) })).ToList() };
        }
        public async Task<ModelReply> Next(List<ToolOutput> results)
        {
            if (results.Count > 0)
                messages.Add(new BetaUserMessageParam { Content = results.Select(r => new BetaContentBlockParam(new BetaToolResultBlockParam { ToolUseID = r.Id, Content = r.Text, IsError = r.Failed })).ToList() });
            var reply = await guard(model, () => connect(key).Beta.Messages.Create(start with { Messages = messages.ToList() }));
            if (reply.StopReason == "refusal")
                throw new InvalidOperationException("Claude tidak bisa menjawab pesan itu. Coba ubah kalimatnya.");
            var answer = new ModelReply { Text = String.Concat(reply.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(b => b.Text)) };
            var calls = reply.Content.Select(b => b.Value).OfType<BetaToolUseBlock>().ToList();
            if (calls.Count == 0)
                return answer;
            if (reply.StopReason != "tool_use")
                throw new InvalidOperationException("Jawaban Claude terpotong sebelum selesai, jadi tidak ada aksi yang dijalankan.");
            messages.Add(new BetaAssistantMessageParam { Content = reply.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
            answer.Calls.AddRange(calls.Select(c => new ToolCall { Id = c.ID, Name = c.Name, Arguments = JsonSerializer.Serialize(c.Input) }));
            return answer;
        }
    }
    static async Task<BetaMessage> guard(string model, Func<Task<BetaMessage>> send)
    {
        try
        {
            return await send();
        }
        catch (AnthropicUnauthorizedException) { throw new InvalidOperationException("API key Claude belum diisi atau tidak berlaku. Periksa di Atur AI."); }
        catch (AnthropicForbiddenException) { throw new InvalidOperationException("Akun Claude ini tidak punya akses ke model tersebut."); }
        catch (AnthropicNotFoundException) { throw new InvalidOperationException("Model Claude “" + model + "” tidak ditemukan. Periksa namanya di Atur AI."); }
        catch (AnthropicRateLimitException) { throw new InvalidOperationException("Batas pemakaian Claude tercapai. Coba lagi sebentar lagi."); }
        catch (AnthropicBadRequestException e) { throw new InvalidOperationException(e.Message.Contains("credit balance") ? "Saldo kredit Claude API tidak cukup. Isi lewat Billing di Claude Console." : "Claude menolak permintaan ini. Periksa nama model di Atur AI."); }
        catch (Anthropic5xxException) { throw new InvalidOperationException("Layanan Claude sedang sibuk. Coba lagi sebentar lagi."); }
        catch (AnthropicIOException) { throw new InvalidOperationException("Tidak bisa terhubung ke Claude. Periksa internet."); }
    }
}

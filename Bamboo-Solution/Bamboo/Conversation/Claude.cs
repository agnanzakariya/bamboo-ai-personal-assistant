using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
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
        var timeout = TimeSpan.FromSeconds(70);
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
        var messages = new List<BetaMessageParam>();
        for (int i = 0; i < turns.Count; i++)
            messages.Add(i % 2 == 0 ? (BetaMessageParam)new BetaUserMessageParam { Content = turns[i] } : new BetaAssistantMessageParam { Content = turns[i] });
        var request = new MessageCreateParams { Model = model, MaxTokens = 16000, System = system, Messages = messages };
        // Obrolan ringan tidak perlu berpikir lama. Model generasi 4.5 tidak mengenal pengaturan ini.
        if (!Regex.IsMatch(model, "-4-5"))
            request = request with { OutputConfig = new BetaOutputConfig { Effort = Effort.Low } };
        // Jika filter keamanan salah menolak pesan biasa, API mencoba model cadangan yang disarankan.
        if (Regex.IsMatch(model, "^claude-(opus-5(-[56])?|fable-5-[12]|sonnet-5-[56])$"))
            request = request with { Fallbacks = new Default(), Betas = new List<ApiEnum<string, AnthropicBeta>> { "server-side-fallback-2026-07-01" } };
        try
        {
            var reply = await connect(key).Beta.Messages.Create(request);
            if (reply.StopReason == "refusal")
                throw new InvalidOperationException("Claude tidak bisa menjawab pesan itu. Coba ubah kalimatnya.");
            return String.Concat(reply.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(b => b.Text));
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

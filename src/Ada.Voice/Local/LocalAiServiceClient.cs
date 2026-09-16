using System.Net.Http.Json;
using System.Text.Json;

namespace Ada.Voice.Local;

/// <summary>
/// Client for the local-ai-service Python sidecar (see /local-ai-service in the repo root),
/// which hosts local STT (faster-whisper) and local TTS (Piper). All HTTP/wire detail for that
/// service is isolated here.
/// </summary>
public sealed class LocalAiServiceClient
{
    private readonly HttpClient _httpClient;

    public LocalAiServiceClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    /// <param name="pcm16Mono16kHz">Raw PCM16 little-endian mono audio at 16000 Hz.</param>
    public async Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm16Mono16kHz, CancellationToken cancellationToken)
    {
        using var content = new ByteArrayContent(pcm16Mono16kHz.ToArray());
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");

        using var response = await _httpClient.PostAsync("/stt", content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new LocalAiProviderException($"Local STT service returned {(int)response.StatusCode}: {Truncate(body)}");
        }

        var payload = await response.Content.ReadFromJsonAsync<SttResponse>(cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return payload?.Text ?? string.Empty;
    }

    /// <returns>Raw PCM16 mono audio at the voice's native sample rate, and that sample rate.</returns>
    public async Task<(byte[] Pcm16Audio, int SampleRateHz)> SynthesizeAsync(string text, CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .PostAsJsonAsync("/tts", new { text }, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new LocalAiProviderException($"Local TTS service returned {(int)response.StatusCode}: {Truncate(body)}");
        }

        var sampleRate = response.Headers.TryGetValues("X-Sample-Rate", out var values) &&
                          int.TryParse(values.FirstOrDefault(), out var parsed)
            ? parsed
            : 22050;

        var audio = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return (audio, sampleRate);
    }

    public async Task<LocalAiHealth> GetHealthAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync("/health", cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var doc = JsonDocument.Parse(body);
            var sttOk = doc.RootElement.TryGetProperty("stt", out var stt) &&
                        stt.TryGetProperty("ok", out var sttOkProp) && sttOkProp.GetBoolean();
            var ttsOk = doc.RootElement.TryGetProperty("tts", out var tts) &&
                        tts.TryGetProperty("ok", out var ttsOkProp) && ttsOkProp.GetBoolean();
            return new LocalAiHealth(response.IsSuccessStatusCode, sttOk, ttsOk, null);
        }
        catch (Exception ex)
        {
            return new LocalAiHealth(false, false, false, ex.Message);
        }
    }

    private static string Truncate(string value) => value.Length <= 300 ? value : value[..300] + "…";

    private sealed class SttResponse
    {
        public string? Text { get; set; }
    }
}

public sealed record LocalAiHealth(bool ServiceReachable, bool SttOk, bool TtsOk, string? Error);

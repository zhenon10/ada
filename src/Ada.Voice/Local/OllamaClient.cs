using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ada.Voice.Local;

/// <summary>
/// Thin client for Ollama's /api/chat endpoint (https://github.com/ollama/ollama, local HTTP
/// API, no auth). Non-streaming for this first local implementation — see LocalVoiceAgent for
/// why. All Ollama-specific request/response shape detail is isolated here.
/// </summary>
public sealed class OllamaClient
{
    private readonly HttpClient _httpClient;

    public OllamaClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> ChatAsync(
        string model,
        IReadOnlyList<(string Role, string Content)> messages,
        CancellationToken cancellationToken)
    {
        var request = new OllamaChatRequest
        {
            Model = model,
            Stream = false,
            Think = false, // Ada needs the final spoken JSON, not Qwen3's <think> reasoning trace.
            Messages = messages.Select(m => new OllamaMessage { Role = m.Role, Content = m.Content }).ToArray(),
        };

        using var response = await _httpClient.PostAsJsonAsync("/api/chat", request, JsonOptions, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new LocalAiProviderException(
                $"Ollama returned {(int)response.StatusCode} {response.StatusCode} for model '{model}': {Truncate(body)}");
        }

        var payload = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);

        return payload?.Message?.Content
            ?? throw new LocalAiProviderException("Ollama returned an empty chat response.");
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync("/api/version", cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string Truncate(string value) => value.Length <= 300 ? value : value[..300] + "…";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class OllamaChatRequest
    {
        [JsonPropertyName("model")]
        public required string Model { get; init; }

        [JsonPropertyName("messages")]
        public required OllamaMessage[] Messages { get; init; }

        [JsonPropertyName("stream")]
        public required bool Stream { get; init; }

        [JsonPropertyName("think")]
        public bool? Think { get; init; }
    }

    private sealed class OllamaMessage
    {
        [JsonPropertyName("role")]
        public required string Role { get; init; }

        [JsonPropertyName("content")]
        public required string Content { get; init; }
    }

    private sealed class OllamaChatResponse
    {
        [JsonPropertyName("message")]
        public OllamaMessage? Message { get; init; }
    }
}

/// <summary>Thrown when the local LLM (Ollama) or local STT/TTS sidecar fails or is unreachable.</summary>
public sealed class LocalAiProviderException : Exception
{
    public LocalAiProviderException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

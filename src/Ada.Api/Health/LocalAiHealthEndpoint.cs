using Ada.Voice.Configuration;
using Ada.Voice.Local;
using Microsoft.Extensions.Options;

namespace Ada.Api.Health;

/// <summary>
/// Reports whether the local voice pipeline (Ollama + local-ai-service) is actually reachable
/// and healthy, without performing an expensive full round trip. Never throws or crashes the
/// app if the local stack is down — that's a legitimate, expected state (e.g. Ollama isn't
/// running), not a bug.
/// </summary>
public static class LocalAiHealthEndpoint
{
    public static WebApplication MapLocalAiHealth(this WebApplication app)
    {
        app.MapGet("/health/local-ai", async (
            IOptions<VoiceProviderOptions> voiceProviderOptions,
            IOptions<LocalAIOptions> localOptions,
            OllamaClient ollama,
            LocalAiServiceClient localAiService,
            CancellationToken cancellationToken) =>
        {
            var options = localOptions.Value;

            var llmTask = ollama.IsAvailableAsync(cancellationToken);
            var localHealthTask = localAiService.GetHealthAsync(cancellationToken);
            await Task.WhenAll(llmTask, localHealthTask).ConfigureAwait(false);

            var llmOk = llmTask.Result;
            var localHealth = localHealthTask.Result;

            var allOk = llmOk && localHealth.SttOk && localHealth.TtsOk;

            return Results.Json(new
            {
                activeProvider = voiceProviderOptions.Value.Provider,
                fallbackToOpenAiEnabled = voiceProviderOptions.Value.FallbackToOpenAI,
                llm = new
                {
                    ok = llmOk,
                    provider = options.LlmProvider,
                    model = options.LlmModel,
                    baseUrl = options.LlmBaseUrl,
                    status = llmOk ? "OK" : "unavailable",
                },
                stt = new
                {
                    ok = localHealth.SttOk,
                    provider = options.SttProvider,
                    model = options.SttModel,
                    status = localHealth.SttOk ? "OK" : "unavailable",
                },
                tts = new
                {
                    ok = localHealth.TtsOk,
                    provider = options.TtsProvider,
                    voice = options.TtsVoice,
                    status = localHealth.TtsOk ? "OK" : "unavailable",
                },
                vad = new { provider = options.VadProvider },
            }, statusCode: allOk ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        });

        return app;
    }
}

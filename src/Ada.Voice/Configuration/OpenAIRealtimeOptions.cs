namespace Ada.Voice.Configuration;

/// <summary>
/// OpenAI Realtime API connection settings. Bound from the "OpenAI" configuration section.
/// Kept isolated in Ada.Voice so no other project depends on OpenAI-specific configuration.
/// </summary>
public sealed class OpenAIRealtimeOptions
{
    public const string SectionName = "OpenAI";

    /// <summary>
    /// Secret API key. Must be supplied via environment variable / user secrets — never
    /// committed or logged.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// The realtime model to use, e.g. "gpt-realtime". Configurable so the model can be
    /// upgraded without a code change as OpenAI ships newer realtime models.
    /// </summary>
    public string RealtimeModel { get; set; } = "gpt-realtime";

    /// <summary>
    /// The realtime WebSocket endpoint. Overridable for testing or alternative deployments
    /// (e.g. Azure OpenAI) without code changes.
    /// </summary>
    public string BaseUrl { get; set; } = "wss://api.openai.com/v1/realtime";

    /// <summary>
    /// One of OpenAI's realtime voices (e.g. "marin", "cedar", "alloy").
    /// </summary>
    public string Voice { get; set; } = "marin";

    /// <summary>
    /// PCM16 sample rate, in Hz, used for both microphone input sent to OpenAI and the
    /// synthesized audio received back. 24000 is supported end-to-end and keeps the browser,
    /// WebSocket and provider all on a single consistent rate.
    /// </summary>
    public int SampleRateHz { get; set; } = 24000;
}

namespace Ada.Voice.Configuration;

/// <summary>
/// Which voice provider Ada.Api uses, and whether it may fall back to OpenAI if the primary
/// fails to start. Bound from the "Ada:Voice" configuration section.
/// </summary>
public sealed class VoiceProviderOptions
{
    public const string SectionName = "Ada:Voice";

    /// <summary>"OpenAI" (default) or "Local".</summary>
    public string Provider { get; set; } = "OpenAI";

    /// <summary>
    /// When true and <see cref="Provider"/> is "Local", a local voice agent that fails to start
    /// falls back to OpenAI instead of failing the session — always logged, never silent (see
    /// FallbackVoiceAgent).
    /// </summary>
    public bool FallbackToOpenAI { get; set; }
}

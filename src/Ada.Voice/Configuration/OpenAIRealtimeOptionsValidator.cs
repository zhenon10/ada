using Microsoft.Extensions.Options;

namespace Ada.Voice.Configuration;

/// <summary>
/// Only enforces OpenAI configuration (an API key, in particular) when OpenAI is actually going
/// to be used — either as the active provider, or as the fallback target when
/// Ada:Voice:FallbackToOpenAI is enabled. Ada must be able to run entirely on the local
/// provider with zero OpenAI dependency (see ada3.md's core goal), so requiring an API key
/// unconditionally would defeat that.
/// </summary>
public sealed class OpenAIRealtimeOptionsValidator : IValidateOptions<OpenAIRealtimeOptions>
{
    private readonly IOptionsMonitor<VoiceProviderOptions> _voiceProviderOptions;

    public OpenAIRealtimeOptionsValidator(IOptionsMonitor<VoiceProviderOptions> voiceProviderOptions)
    {
        _voiceProviderOptions = voiceProviderOptions;
    }

    public ValidateOptionsResult Validate(string? name, OpenAIRealtimeOptions options)
    {
        var voiceProvider = _voiceProviderOptions.CurrentValue;
        var usesOpenAi = !string.Equals(voiceProvider.Provider, "Local", StringComparison.OrdinalIgnoreCase)
            || voiceProvider.FallbackToOpenAI;

        if (!usesOpenAi)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            failures.Add("OpenAI:ApiKey is required. Set the OPENAI_API_KEY environment variable.");
        }

        if (string.IsNullOrWhiteSpace(options.RealtimeModel))
        {
            failures.Add("OpenAI:RealtimeModel is required. Set the OPENAI_REALTIME_MODEL environment variable.");
        }

        if (string.IsNullOrWhiteSpace(options.BaseUrl))
        {
            failures.Add("OpenAI:BaseUrl must not be empty.");
        }

        if (options.SampleRateHz is not (16000 or 24000 or 48000))
        {
            failures.Add("OpenAI:SampleRateHz must be one of 16000, 24000, 48000.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}

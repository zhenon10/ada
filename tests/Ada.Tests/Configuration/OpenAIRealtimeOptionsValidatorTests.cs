using Ada.Tests.TestSupport;
using Ada.Voice.Configuration;

namespace Ada.Tests.Configuration;

public class OpenAIRealtimeOptionsValidatorTests
{
    private readonly OpenAIRealtimeOptionsValidator _validator =
        new(new StaticOptionsMonitor<VoiceProviderOptions>(new VoiceProviderOptions { Provider = "OpenAI" }));

    private static OpenAIRealtimeOptions ValidOptions() => new()
    {
        ApiKey = "sk-test-key",
        RealtimeModel = "gpt-realtime",
        BaseUrl = "wss://api.openai.com/v1/realtime",
        Voice = "marin",
        SampleRateHz = 24000,
    };

    [Fact]
    public void Validate_Succeeds_ForCompleteConfiguration()
    {
        var result = _validator.Validate(null, ValidOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Fails_WhenApiKeyIsMissing()
    {
        var options = ValidOptions();
        options.ApiKey = "";

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("OpenAI:ApiKey"));
    }

    [Fact]
    public void Validate_Fails_WhenRealtimeModelIsMissing()
    {
        var options = ValidOptions();
        options.RealtimeModel = "   ";

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("OpenAI:RealtimeModel"));
    }

    [Theory]
    [InlineData(8000)]
    [InlineData(0)]
    [InlineData(44100)]
    public void Validate_Fails_ForUnsupportedSampleRate(int sampleRate)
    {
        var options = ValidOptions();
        options.SampleRateHz = sampleRate;

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("SampleRateHz"));
    }

    [Theory]
    [InlineData(16000)]
    [InlineData(24000)]
    [InlineData(48000)]
    public void Validate_Succeeds_ForEachSupportedSampleRate(int sampleRate)
    {
        var options = ValidOptions();
        options.SampleRateHz = sampleRate;

        var result = _validator.Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Succeeds_WhenProviderIsLocalAndFallbackIsDisabled_EvenWithoutAnApiKey()
    {
        // Ada must be able to run entirely on the local provider with zero OpenAI dependency.
        var validator = new OpenAIRealtimeOptionsValidator(
            new StaticOptionsMonitor<VoiceProviderOptions>(new VoiceProviderOptions { Provider = "Local", FallbackToOpenAI = false }));
        var options = ValidOptions();
        options.ApiKey = "";

        var result = validator.Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_StillRequiresApiKey_WhenProviderIsLocalButFallbackToOpenAiIsEnabled()
    {
        var validator = new OpenAIRealtimeOptionsValidator(
            new StaticOptionsMonitor<VoiceProviderOptions>(new VoiceProviderOptions { Provider = "Local", FallbackToOpenAI = true }));
        var options = ValidOptions();
        options.ApiKey = "";

        var result = validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("OpenAI:ApiKey"));
    }
}

using Ada.Voice.Local;

namespace Ada.Tests.Local;

public class LocalAIOptionsValidatorTests
{
    private readonly LocalAIOptionsValidator _validator = new();

    private static LocalAIOptions ValidOptions() => new()
    {
        Enabled = true,
        LlmBaseUrl = "http://localhost:11434",
        LlmModel = "qwen3:8b",
        LocalServiceBaseUrl = "http://localhost:8100",
        VadModelPath = typeof(LocalAIOptionsValidatorTests).Assembly.Location, // any real file
        VadSilenceDurationMs = 700,
    };

    [Fact]
    public void Validate_Succeeds_WhenDisabled_EvenWithInvalidValues()
    {
        var options = ValidOptions();
        options.Enabled = false;
        options.LlmBaseUrl = "not a url";
        options.VadModelPath = "";

        var result = _validator.Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Succeeds_ForCompleteEnabledConfiguration()
    {
        var result = _validator.Validate(null, ValidOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Fails_WhenLlmModelIsMissing()
    {
        var options = ValidOptions();
        options.LlmModel = "";

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("LlmModel"));
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://localhost:11434")]
    [InlineData("")]
    public void Validate_Fails_ForInvalidLlmBaseUrl(string invalidUrl)
    {
        var options = ValidOptions();
        options.LlmBaseUrl = invalidUrl;

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("LlmBaseUrl"));
    }

    [Fact]
    public void Validate_Fails_WhenLocalServiceBaseUrlIsInvalid()
    {
        var options = ValidOptions();
        options.LocalServiceBaseUrl = "not a url";

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("LocalServiceBaseUrl"));
    }

    [Fact]
    public void Validate_Fails_WhenVadModelPathDoesNotExist()
    {
        var options = ValidOptions();
        options.VadModelPath = @"C:\this\path\does\not\exist.onnx";

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("VadModelPath"));
    }

    [Fact]
    public void Validate_Fails_WhenVadSilenceDurationIsNotPositive()
    {
        var options = ValidOptions();
        options.VadSilenceDurationMs = 0;

        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("VadSilenceDurationMs"));
    }
}

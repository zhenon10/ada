using Ada.Voice.Local;

namespace Ada.Tests.Local;

public class LocalLlmResponseParserTests
{
    [Fact]
    public void TryParse_PlainJsonEnvelope_ExtractsResponseAndContextUpdates()
    {
        const string raw = """
            {"response":"Merhaba! Size nasıl yardımcı olabilirim?","context_updates":{"industry":"Otomotiv"}}
            """;

        var ok = LocalLlmResponseParser.TryParse(raw, out var response, out var update);

        Assert.True(ok);
        Assert.Equal("Merhaba! Size nasıl yardımcı olabilirim?", response);
        Assert.Equal("Otomotiv", update!.Industry);
    }

    [Fact]
    public void TryParse_JsonWrappedInMarkdownFence_StillParses()
    {
        const string raw = "```json\n{\"response\":\"Merhaba.\",\"context_updates\":{}}\n```";

        var ok = LocalLlmResponseParser.TryParse(raw, out var response, out _);

        Assert.True(ok);
        Assert.Equal("Merhaba.", response);
    }

    [Fact]
    public void TryParse_StripsQwen3ThinkingBlock_BeforeParsing()
    {
        const string raw = "<think>Kullanıcı selam verdi, karşılama yapmalıyım.</think>" +
                            "{\"response\":\"Merhaba!\",\"context_updates\":{}}";

        var ok = LocalLlmResponseParser.TryParse(raw, out var response, out _);

        Assert.True(ok);
        Assert.Equal("Merhaba!", response);
    }

    [Fact]
    public void TryParse_ReturnsFalse_ForMalformedJson()
    {
        const string raw = "{\"response\": \"eksik parantez\", \"context_updates\": {";

        var ok = LocalLlmResponseParser.TryParse(raw, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParse_ReturnsFalse_ForPlainTextWithNoJsonAtAll()
    {
        var ok = LocalLlmResponseParser.TryParse("Merhaba, size nasıl yardımcı olabilirim?", out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParse_ReturnsFalse_WhenResponseFieldIsMissing()
    {
        const string raw = """{"context_updates":{"industry":"Otomotiv"}}""";

        var ok = LocalLlmResponseParser.TryParse(raw, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParse_ReturnsFalse_WhenResponseFieldIsEmpty()
    {
        const string raw = """{"response":"","context_updates":{}}""";

        var ok = LocalLlmResponseParser.TryParse(raw, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParse_ContextUpdatesWithWrongFieldType_StillReturnsTheResponseText_ViaLenientFallback()
    {
        // A local model getting one field's type wrong (a string instead of a boolean) is a
        // real, observed failure mode — losing the spoken reply over it would be worse than
        // just dropping that turn's context update.
        const string raw = """
            {"response":"Merhaba! Nasıl yardımcı olabilirim?","context_updates":{"appointment_intent":"none"}}
            """;

        var ok = LocalLlmResponseParser.TryParse(raw, out var response, out var update);

        Assert.True(ok);
        Assert.Equal("Merhaba! Nasıl yardımcı olabilirim?", response);
        Assert.Null(update);
    }

    [Fact]
    public void TryParse_MissingContextUpdates_StillReturnsTheResponseText()
    {
        const string raw = """{"response":"Anladım."}""";

        var ok = LocalLlmResponseParser.TryParse(raw, out var response, out var update);

        Assert.True(ok);
        Assert.Equal("Anladım.", response);
        Assert.Null(update);
    }
}

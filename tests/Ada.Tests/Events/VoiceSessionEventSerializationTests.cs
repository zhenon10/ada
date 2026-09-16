using System.Text.Json;
using Ada.Core.Events;

namespace Ada.Tests.Events;

/// <summary>
/// Confirms the polymorphic JSON contract VoiceConnectionHandler relies on to forward events to
/// the browser (see Ada.Api/Voice/VoiceConnectionHandler.cs) — serializing through the base
/// VoiceSessionEvent type, camelCase property names, and a "type" discriminator.
/// </summary>
public class VoiceSessionEventSerializationTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [Fact]
    public void VoiceTurnLatencyReported_Serializes_WithCamelCaseFieldsAndTypeDiscriminator()
    {
        VoiceSessionEvent evt = new VoiceTurnLatencyReported
        {
            SessionId = "session-1",
            TurnNumber = 3,
            SttMs = 610,
            LlmMs = 4072,
            TtsMs = 620,
            TotalMs = 5302,
        };

        var json = JsonSerializer.Serialize(evt, typeof(VoiceSessionEvent), Options);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("VoiceTurnLatencyReported", root.GetProperty("type").GetString());
        Assert.Equal(3, root.GetProperty("turnNumber").GetInt32());
        Assert.Equal(610, root.GetProperty("sttMs").GetInt64());
        Assert.Equal(4072, root.GetProperty("llmMs").GetInt64());
        Assert.Equal(620, root.GetProperty("ttsMs").GetInt64());
        Assert.Equal(5302, root.GetProperty("totalMs").GetInt64());
    }

    [Fact]
    public void AssistantAudioReceived_NeverSerializesAudioBytes()
    {
        // The transport layer sends AssistantAudioReceived's audio as a raw binary WebSocket
        // frame instead — this must never leak into the JSON side-channel.
        VoiceSessionEvent evt = new AssistantAudioReceived
        {
            SessionId = "session-1",
            AudioPcm16 = new byte[] { 1, 2, 3, 4 },
        };

        var json = JsonSerializer.Serialize(evt, typeof(VoiceSessionEvent), Options);

        Assert.DoesNotContain("audioPcm16", json, StringComparison.OrdinalIgnoreCase);
    }
}

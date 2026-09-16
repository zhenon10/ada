using System.Text.Json.Serialization;

namespace Ada.Core.Events;

/// <summary>
/// Internal, provider-agnostic conversation event model. Voice providers (e.g. OpenAI Realtime)
/// map their own protocol events onto these types so the rest of Ada never depends on a
/// specific provider's event names.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(VoiceSessionStarted), nameof(VoiceSessionStarted))]
[JsonDerivedType(typeof(VoiceSessionEnded), nameof(VoiceSessionEnded))]
[JsonDerivedType(typeof(UserSpeechStarted), nameof(UserSpeechStarted))]
[JsonDerivedType(typeof(UserSpeechEnded), nameof(UserSpeechEnded))]
[JsonDerivedType(typeof(UserTranscriptReceived), nameof(UserTranscriptReceived))]
[JsonDerivedType(typeof(AssistantResponseStarted), nameof(AssistantResponseStarted))]
[JsonDerivedType(typeof(AssistantAudioReceived), nameof(AssistantAudioReceived))]
[JsonDerivedType(typeof(AssistantTranscriptDelta), nameof(AssistantTranscriptDelta))]
[JsonDerivedType(typeof(AssistantResponseCompleted), nameof(AssistantResponseCompleted))]
[JsonDerivedType(typeof(VoiceErrorOccurred), nameof(VoiceErrorOccurred))]
[JsonDerivedType(typeof(VoiceTurnLatencyReported), nameof(VoiceTurnLatencyReported))]
public abstract record VoiceSessionEvent
{
    public string SessionId { get; init; } = string.Empty;

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record VoiceSessionStarted : VoiceSessionEvent;

public sealed record VoiceSessionEnded : VoiceSessionEvent
{
    public required string Reason { get; init; }
}

public sealed record UserSpeechStarted : VoiceSessionEvent;

public sealed record UserSpeechEnded : VoiceSessionEvent;

public sealed record UserTranscriptReceived : VoiceSessionEvent
{
    public required string Transcript { get; init; }
}

public sealed record AssistantResponseStarted : VoiceSessionEvent;

/// <summary>
/// A chunk of synthesized assistant audio. Not forwarded to the browser as JSON — the
/// transport layer sends the <see cref="AudioPcm16"/> payload as a binary WebSocket frame.
/// </summary>
public sealed record AssistantAudioReceived : VoiceSessionEvent
{
    // Not `required`: System.Text.Json cannot combine a required member with [JsonIgnore]
    // (it throws at JsonTypeInfo configuration time). This event is never serialized to JSON
    // anyway — the transport layer sends AudioPcm16 as a raw binary WebSocket frame instead.
    [JsonIgnore]
    public ReadOnlyMemory<byte> AudioPcm16 { get; init; }
}

public sealed record AssistantTranscriptDelta : VoiceSessionEvent
{
    public required string Delta { get; init; }
}

public sealed record AssistantResponseCompleted : VoiceSessionEvent
{
    public string? Transcript { get; init; }
}

public sealed record VoiceErrorOccurred : VoiceSessionEvent
{
    public required string Message { get; init; }

    public bool IsFatal { get; init; }
}

/// <summary>
/// Per-turn pipeline timing, in milliseconds. Only ever emitted by providers that actually have
/// discrete stages to measure (the local pipeline); OpenAI's Realtime API is a single streaming
/// session with no equivalent per-turn breakdown, so it never sends this. Optional on the
/// browser side — the v0.1/v0.2 UI ignores unknown event types already.
/// </summary>
public sealed record VoiceTurnLatencyReported : VoiceSessionEvent
{
    public int TurnNumber { get; init; }

    public long SttMs { get; init; }

    public long LlmMs { get; init; }

    public long TtsMs { get; init; }

    public long TotalMs { get; init; }
}

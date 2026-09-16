using Ada.Core.Events;

namespace Ada.Core.Abstractions;

/// <summary>
/// Represents a live connection to an AI voice provider (e.g. OpenAI Realtime) for a single
/// conversation. Implementations live in provider-specific projects (e.g. Ada.Voice) so that
/// Ada.Core never depends on a specific provider's protocol.
/// </summary>
public interface IVoiceAgent : IAsyncDisposable
{
    /// <summary>
    /// Internal, provider-agnostic events produced while the agent is connected.
    /// </summary>
    IAsyncEnumerable<VoiceSessionEvent> Events { get; }

    /// <summary>
    /// Connects to the underlying voice provider and starts the conversation.
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Forwards a chunk of raw PCM16 mono audio captured from the user's microphone to the
    /// voice provider.
    /// </summary>
    Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the conversation and closes the provider connection gracefully.
    /// </summary>
    Task StopAsync(CancellationToken cancellationToken);
}

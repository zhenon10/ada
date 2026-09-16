using Ada.Core.Events;

namespace Ada.Core.Abstractions;

/// <summary>
/// Orchestrates a single end-user conversation: owns an <see cref="IVoiceAgent"/> and exposes
/// its lifecycle and events to a transport (e.g. a WebSocket connection) without exposing any
/// provider-specific detail.
/// </summary>
public interface IConversationSession : IAsyncDisposable
{
    string SessionId { get; }

    IAsyncEnumerable<VoiceSessionEvent> Events { get; }

    Task StartAsync(CancellationToken cancellationToken);

    Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken);

    Task EndAsync(string reason, CancellationToken cancellationToken);
}

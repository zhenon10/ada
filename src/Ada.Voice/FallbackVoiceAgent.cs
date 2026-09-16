using Ada.Core.Abstractions;
using Ada.Core.Events;
using Microsoft.Extensions.Logging;

namespace Ada.Voice;

/// <summary>
/// Wraps a primary <see cref="IVoiceAgent"/> (the local provider) with a secondary one (OpenAI)
/// to fall back to if the primary fails to start. Only used when
/// <c>Ada:Voice:FallbackToOpenAI</c> is enabled — see ServiceCollectionExtensions. The fallback
/// is never silent: a <c>VoiceProviderFallback</c> line is always logged with the reason.
/// </summary>
public sealed class FallbackVoiceAgent : IVoiceAgent
{
    private readonly IVoiceAgent _primary;
    private readonly Func<IVoiceAgent> _createSecondary;
    private readonly ILogger _logger;
    private readonly string _sessionId;
    private readonly string _primaryProviderName;
    private readonly string _secondaryProviderName;

    private IVoiceAgent? _active;

    public FallbackVoiceAgent(
        IVoiceAgent primary,
        Func<IVoiceAgent> createSecondary,
        ILogger logger,
        string sessionId,
        string primaryProviderName,
        string secondaryProviderName)
    {
        _primary = primary;
        _createSecondary = createSecondary;
        _logger = logger;
        _sessionId = sessionId;
        _primaryProviderName = primaryProviderName;
        _secondaryProviderName = secondaryProviderName;
    }

    // Only read after StartAsync completes (matches how ConversationSession/VoiceConnectionHandler
    // already use IVoiceAgent — Events is never enumerated until StartAsync has returned).
    public IAsyncEnumerable<VoiceSessionEvent> Events => _active!.Events;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _primary.StartAsync(cancellationToken).ConfigureAwait(false);
            _active = _primary;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "VoiceProviderFallback From={From} To={To} SessionId={SessionId} Reason={Reason}",
                _primaryProviderName, _secondaryProviderName, _sessionId, ex.Message);

            await _primary.DisposeAsync().ConfigureAwait(false);

            var secondary = _createSecondary();
            await secondary.StartAsync(cancellationToken).ConfigureAwait(false);
            _active = secondary;
        }
    }

    public Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken) =>
        _active!.SendUserAudioAsync(pcm16Audio, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => _active!.StopAsync(cancellationToken);

    public ValueTask DisposeAsync() => _active?.DisposeAsync() ?? ValueTask.CompletedTask;
}

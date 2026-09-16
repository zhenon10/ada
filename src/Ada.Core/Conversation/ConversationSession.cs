using System.Diagnostics;
using Ada.Core.Abstractions;
using Ada.Core.Events;
using Microsoft.Extensions.Logging;

namespace Ada.Core.Conversation;

/// <summary>
/// Default <see cref="IConversationSession"/> implementation. Owns a single <see cref="IVoiceAgent"/>
/// for the lifetime of the conversation and adds session-level lifecycle logging.
/// </summary>
public sealed class ConversationSession : IConversationSession
{
    private readonly IVoiceAgent _agent;
    private readonly ILogger<ConversationSession> _logger;
    private readonly Stopwatch _stopwatch = new();
    private int _started;
    private int _ended;
    private int _disposed;

    public ConversationSession(string sessionId, IVoiceAgentFactory agentFactory, ILogger<ConversationSession> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(agentFactory);

        SessionId = sessionId;
        _logger = logger;
        _agent = agentFactory.Create(sessionId);
    }

    public string SessionId { get; }

    public IAsyncEnumerable<VoiceSessionEvent> Events => _agent.Events;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        _logger.LogInformation("Voice session {SessionId} starting", SessionId);
        _stopwatch.Restart();

        try
        {
            await _agent.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Voice session {SessionId} failed to start", SessionId);
            throw;
        }
    }

    public Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken)
        => _agent.SendUserAudioAsync(pcm16Audio, cancellationToken);

    public async Task EndAsync(string reason, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _ended, 1) == 1)
        {
            return;
        }

        try
        {
            await _agent.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _stopwatch.Stop();
            _logger.LogInformation(
                "Voice session {SessionId} ended after {DurationMs} ms. Reason: {Reason}",
                SessionId,
                _stopwatch.ElapsedMilliseconds,
                reason);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        await EndAsync("session disposed", CancellationToken.None).ConfigureAwait(false);
        await _agent.DisposeAsync().ConfigureAwait(false);
    }
}

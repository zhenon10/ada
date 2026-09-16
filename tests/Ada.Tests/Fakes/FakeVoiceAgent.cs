using System.Threading.Channels;
using Ada.Core.Abstractions;
using Ada.Core.Events;

namespace Ada.Tests.Fakes;

/// <summary>
/// In-memory <see cref="IVoiceAgent"/> test double. Lets tests drive a fake provider
/// conversation and observe lifecycle calls without ever opening a real network connection.
/// </summary>
internal sealed class FakeVoiceAgent : IVoiceAgent
{
    private readonly Channel<VoiceSessionEvent> _channel =
        Channel.CreateUnbounded<VoiceSessionEvent>(new UnboundedChannelOptions { SingleReader = true });

    public int StartCallCount { get; private set; }

    public int StopCallCount { get; private set; }

    public int DisposeCallCount { get; private set; }

    public bool ThrowOnStart { get; set; }

    public CancellationToken LastStartCancellationToken { get; private set; }

    public List<byte[]> SentAudio { get; } = [];

    public IAsyncEnumerable<VoiceSessionEvent> Events => _channel.Reader.ReadAllAsync();

    public Task StartAsync(CancellationToken cancellationToken)
    {
        StartCallCount++;
        LastStartCancellationToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        if (ThrowOnStart)
        {
            throw new InvalidOperationException("Simulated provider start failure.");
        }

        return Task.CompletedTask;
    }

    public Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken)
    {
        SentAudio.Add(pcm16Audio.ToArray());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        StopCallCount++;
        _channel.Writer.TryComplete();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Pushes an event into the agent's event stream, as if it had arrived from the provider.
    /// </summary>
    public void Emit(VoiceSessionEvent evt) => _channel.Writer.TryWrite(evt);

    /// <summary>
    /// Completes the event stream without incrementing <see cref="StopCallCount"/>, so tests
    /// can end enumeration independently of asserting stop behavior.
    /// </summary>
    public void CompleteEvents() => _channel.Writer.TryComplete();

    public ValueTask DisposeAsync()
    {
        DisposeCallCount++;
        _channel.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}

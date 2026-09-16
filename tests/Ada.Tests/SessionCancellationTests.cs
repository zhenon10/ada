using Ada.Core.Conversation;
using Ada.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ada.Tests;

public class SessionCancellationTests
{
    private static ConversationSession CreateSession(out FakeVoiceAgent agent, string sessionId = "session-1")
    {
        var capturedAgent = new FakeVoiceAgent();
        agent = capturedAgent;
        var factory = new FakeVoiceAgentFactory { AgentBuilder = () => capturedAgent };
        return new ConversationSession(sessionId, factory, NullLogger<ConversationSession>.Instance);
    }

    [Fact]
    public async Task StartAsync_PropagatesCancellation_WhenTheTokenIsAlreadyCancelled()
    {
        var session = CreateSession(out var agent);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => session.StartAsync(cts.Token));
        Assert.Equal(cts.Token, agent.LastStartCancellationToken);
    }

    [Fact]
    public async Task StartAsync_DoesNotSwallowProviderStartFailures()
    {
        var session = CreateSession(out var agent);
        agent.ThrowOnStart = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task EndAsync_IsSafeToCallEvenIfStartAsyncWasNeverCalled()
    {
        var session = CreateSession(out var agent);

        await session.EndAsync("never started", CancellationToken.None);

        Assert.Equal(1, agent.StopCallCount);
    }

    [Fact]
    public async Task DisposeAsync_IsSafeToCallEvenIfStartAsyncWasNeverCalled()
    {
        var session = CreateSession(out var agent);

        await session.DisposeAsync();

        Assert.Equal(1, agent.StopCallCount);
        Assert.Equal(1, agent.DisposeCallCount);
    }
}

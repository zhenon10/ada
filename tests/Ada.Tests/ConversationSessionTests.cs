using Ada.Core.Conversation;
using Ada.Core.Events;
using Ada.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ada.Tests;

public class ConversationSessionTests
{
    private static ConversationSession CreateSession(out FakeVoiceAgent agent, string sessionId = "session-1")
    {
        var capturedAgent = new FakeVoiceAgent();
        agent = capturedAgent;
        var factory = new FakeVoiceAgentFactory { AgentBuilder = () => capturedAgent };
        return new ConversationSession(sessionId, factory, NullLogger<ConversationSession>.Instance);
    }

    [Fact]
    public async Task StartAsync_StartsTheUnderlyingAgentExactlyOnce_EvenWhenCalledTwice()
    {
        var session = CreateSession(out var agent);

        await session.StartAsync(CancellationToken.None);
        await session.StartAsync(CancellationToken.None);

        Assert.Equal(1, agent.StartCallCount);
    }

    [Fact]
    public async Task SendUserAudioAsync_ForwardsTheAudioBytesToTheUnderlyingAgent()
    {
        var session = CreateSession(out var agent);
        await session.StartAsync(CancellationToken.None);

        byte[] audio = [1, 2, 3, 4];
        await session.SendUserAudioAsync(audio, CancellationToken.None);

        var sent = Assert.Single(agent.SentAudio);
        Assert.Equal(audio, sent);
    }

    [Fact]
    public async Task EndAsync_StopsTheUnderlyingAgentExactlyOnce_EvenWhenCalledTwice()
    {
        var session = CreateSession(out var agent);
        await session.StartAsync(CancellationToken.None);

        await session.EndAsync("first", CancellationToken.None);
        await session.EndAsync("second", CancellationToken.None);

        Assert.Equal(1, agent.StopCallCount);
    }

    [Fact]
    public async Task Events_ForwardsEventsEmittedByTheUnderlyingAgentInOrder()
    {
        var session = CreateSession(out var agent);
        await session.StartAsync(CancellationToken.None);

        agent.Emit(new UserSpeechStarted { SessionId = session.SessionId });
        agent.Emit(new UserSpeechEnded { SessionId = session.SessionId });
        agent.CompleteEvents();

        var events = new List<VoiceSessionEvent>();
        await foreach (var evt in session.Events)
        {
            events.Add(evt);
        }

        Assert.Collection(
            events,
            evt => Assert.IsType<UserSpeechStarted>(evt),
            evt => Assert.IsType<UserSpeechEnded>(evt));
    }

    [Fact]
    public async Task DisposeAsync_StopsAndDisposesTheUnderlyingAgentExactlyOnce_EvenWhenCalledTwice()
    {
        var session = CreateSession(out var agent);
        await session.StartAsync(CancellationToken.None);

        await session.DisposeAsync();
        await session.DisposeAsync();

        Assert.Equal(1, agent.StopCallCount);
        Assert.Equal(1, agent.DisposeCallCount);
    }
}

using Ada.Core.Abstractions;

namespace Ada.Tests.Fakes;

internal sealed class FakeVoiceAgentFactory : IVoiceAgentFactory
{
    public required Func<FakeVoiceAgent> AgentBuilder { get; init; }

    public FakeVoiceAgent? LastCreated { get; private set; }

    public IVoiceAgent Create(string sessionId)
    {
        var agent = AgentBuilder();
        LastCreated = agent;
        return agent;
    }
}

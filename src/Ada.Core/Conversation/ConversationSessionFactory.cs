using Ada.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace Ada.Core.Conversation;

public sealed class ConversationSessionFactory : IConversationSessionFactory
{
    private readonly IVoiceAgentFactory _agentFactory;
    private readonly ILoggerFactory _loggerFactory;

    public ConversationSessionFactory(IVoiceAgentFactory agentFactory, ILoggerFactory loggerFactory)
    {
        _agentFactory = agentFactory;
        _loggerFactory = loggerFactory;
    }

    public IConversationSession Create(string sessionId)
        => new ConversationSession(sessionId, _agentFactory, _loggerFactory.CreateLogger<ConversationSession>());
}

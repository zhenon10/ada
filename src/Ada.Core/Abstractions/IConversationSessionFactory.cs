namespace Ada.Core.Abstractions;

/// <summary>
/// Creates <see cref="IConversationSession"/> instances. Used by the transport layer (e.g. the
/// WebSocket endpoint) so it never constructs sessions or agents directly.
/// </summary>
public interface IConversationSessionFactory
{
    IConversationSession Create(string sessionId);
}

namespace Ada.Core.Abstractions;

/// <summary>
/// Creates <see cref="IVoiceAgent"/> instances. Isolating construction behind a factory lets
/// the WebSocket transport layer stay unaware of which voice provider is configured.
/// </summary>
public interface IVoiceAgentFactory
{
    IVoiceAgent Create(string sessionId);
}

using Ada.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace Ada.Voice;

public sealed class FallbackVoiceAgentFactory : IVoiceAgentFactory
{
    private readonly IVoiceAgentFactory _primary;
    private readonly IVoiceAgentFactory _secondary;
    private readonly ILoggerFactory _loggerFactory;
    private readonly string _primaryProviderName;
    private readonly string _secondaryProviderName;

    public FallbackVoiceAgentFactory(
        IVoiceAgentFactory primary,
        IVoiceAgentFactory secondary,
        ILoggerFactory loggerFactory,
        string primaryProviderName,
        string secondaryProviderName)
    {
        _primary = primary;
        _secondary = secondary;
        _loggerFactory = loggerFactory;
        _primaryProviderName = primaryProviderName;
        _secondaryProviderName = secondaryProviderName;
    }

    public IVoiceAgent Create(string sessionId) => new FallbackVoiceAgent(
        _primary.Create(sessionId),
        () => _secondary.Create(sessionId),
        _loggerFactory.CreateLogger("Ada.Voice.VoiceProviderFallback"),
        sessionId,
        _primaryProviderName,
        _secondaryProviderName);
}

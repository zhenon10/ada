using Ada.Core.Abstractions;
using Ada.Core.Configuration;
using Ada.Voice.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ada.Voice;

public sealed class OpenAIVoiceAgentFactory : IVoiceAgentFactory
{
    private readonly IOptions<OpenAIRealtimeOptions> _voiceOptions;
    private readonly IOptions<AdaAgentOptions> _agentOptions;
    private readonly ILoggerFactory _loggerFactory;

    public OpenAIVoiceAgentFactory(
        IOptions<OpenAIRealtimeOptions> voiceOptions,
        IOptions<AdaAgentOptions> agentOptions,
        ILoggerFactory loggerFactory)
    {
        _voiceOptions = voiceOptions;
        _agentOptions = agentOptions;
        _loggerFactory = loggerFactory;
    }

    public IVoiceAgent Create(string sessionId) => new OpenAIRealtimeVoiceAgent(
        _voiceOptions.Value,
        _agentOptions.Value,
        _loggerFactory.CreateLogger<OpenAIRealtimeVoiceAgent>(),
        sessionId);
}

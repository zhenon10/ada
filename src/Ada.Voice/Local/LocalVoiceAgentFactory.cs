using Ada.Core.Abstractions;
using Ada.Core.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ada.Voice.Local;

public sealed class LocalVoiceAgentFactory : IVoiceAgentFactory
{
    private readonly IOptions<LocalAIOptions> _localOptions;
    private readonly IOptions<AdaAgentOptions> _agentOptions;
    private readonly OllamaClient _ollama;
    private readonly LocalAiServiceClient _localAiClient;
    private readonly ILoggerFactory _loggerFactory;

    public LocalVoiceAgentFactory(
        IOptions<LocalAIOptions> localOptions,
        IOptions<AdaAgentOptions> agentOptions,
        OllamaClient ollama,
        LocalAiServiceClient localAiClient,
        ILoggerFactory loggerFactory)
    {
        _localOptions = localOptions;
        _agentOptions = agentOptions;
        _ollama = ollama;
        _localAiClient = localAiClient;
        _loggerFactory = loggerFactory;
    }

    public IVoiceAgent Create(string sessionId) => new LocalVoiceAgent(
        _localOptions.Value,
        _agentOptions.Value,
        _ollama,
        _localAiClient,
        _loggerFactory.CreateLogger<LocalVoiceAgent>(),
        sessionId);
}

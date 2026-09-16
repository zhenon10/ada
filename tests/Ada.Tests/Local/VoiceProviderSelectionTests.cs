using Ada.Core;
using Ada.Core.Abstractions;
using Ada.Voice;
using Ada.Voice.Local;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ada.Tests.Local;

/// <summary>
/// Confirms Ada:Voice:Provider / Ada:Voice:FallbackToOpenAI actually select the right
/// IVoiceAgentFactory implementation via the real DI wiring in ServiceCollectionExtensions —
/// without needing valid OpenAI/Local credentials, since resolving the factory object itself
/// (as opposed to calling Create() on it) never touches option values that require validation.
/// </summary>
public class VoiceProviderSelectionTests
{
    private static ServiceProvider BuildProvider(Dictionary<string, string?> configValues)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configValues).Build();
        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddAdaCore(configuration);
        services.AddAdaVoice(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void DefaultConfiguration_ResolvesToOpenAIVoiceAgentFactory()
    {
        using var provider = BuildProvider([]);

        var factory = provider.GetRequiredService<IVoiceAgentFactory>();

        Assert.IsType<OpenAIVoiceAgentFactory>(factory);
    }

    [Fact]
    public void ProviderLocal_WithoutFallback_ResolvesToLocalVoiceAgentFactory()
    {
        using var provider = BuildProvider(new() { ["Ada:Voice:Provider"] = "Local" });

        var factory = provider.GetRequiredService<IVoiceAgentFactory>();

        Assert.IsType<LocalVoiceAgentFactory>(factory);
    }

    [Fact]
    public void ProviderLocal_WithFallbackEnabled_ResolvesToFallbackVoiceAgentFactory()
    {
        using var provider = BuildProvider(new()
        {
            ["Ada:Voice:Provider"] = "Local",
            ["Ada:Voice:FallbackToOpenAI"] = "true",
        });

        var factory = provider.GetRequiredService<IVoiceAgentFactory>();

        Assert.IsType<FallbackVoiceAgentFactory>(factory);
    }

    [Fact]
    public void ProviderName_IsCaseInsensitive()
    {
        using var provider = BuildProvider(new() { ["Ada:Voice:Provider"] = "LOCAL" });

        Assert.IsType<LocalVoiceAgentFactory>(provider.GetRequiredService<IVoiceAgentFactory>());
    }

    [Fact]
    public void ProviderOpenAI_WithFallbackEnabled_StillResolvesToPlainOpenAIFactory()
    {
        // Fallback only makes sense when Local is primary; enabling it while Provider=OpenAI
        // must not wrap OpenAI in a pointless fallback-to-itself.
        using var provider = BuildProvider(new()
        {
            ["Ada:Voice:Provider"] = "OpenAI",
            ["Ada:Voice:FallbackToOpenAI"] = "true",
        });

        Assert.IsType<OpenAIVoiceAgentFactory>(provider.GetRequiredService<IVoiceAgentFactory>());
    }
}

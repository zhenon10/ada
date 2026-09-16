using Ada.Core.Abstractions;
using Ada.Voice.Configuration;
using Ada.Voice.Local;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ada.Voice;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers both voice providers (OpenAI Realtime, local) and picks which one is active as
    /// <see cref="IVoiceAgentFactory"/> based on "Ada:Voice:Provider" ("OpenAI", the default, or
    /// "Local"). The provider that isn't selected still gets its options/clients registered —
    /// harmless, and lets health checks report on the local pipeline even when OpenAI is active.
    /// </summary>
    public static IServiceCollection AddAdaVoice(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<OpenAIRealtimeOptions>()
            .Bind(configuration.GetSection(OpenAIRealtimeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<OpenAIRealtimeOptions>, OpenAIRealtimeOptionsValidator>();
        services.AddSingleton<OpenAIVoiceAgentFactory>();

        services
            .AddOptions<LocalAIOptions>()
            .Bind(configuration.GetSection(LocalAIOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<LocalAIOptions>, LocalAIOptionsValidator>();

        services.AddHttpClient<OllamaClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<LocalAIOptions>>().Value;
            client.BaseAddress = new Uri(options.LlmBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(120); // CPU-only local inference can be slow.
        });

        services.AddHttpClient<LocalAiServiceClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<LocalAIOptions>>().Value;
            client.BaseAddress = new Uri(options.LocalServiceBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(60);
        });

        services.AddSingleton<LocalVoiceAgentFactory>();

        services.AddOptions<VoiceProviderOptions>().Bind(configuration.GetSection(VoiceProviderOptions.SectionName));

        services.AddSingleton<IVoiceAgentFactory>(sp =>
        {
            var providerOptions = sp.GetRequiredService<IOptions<VoiceProviderOptions>>().Value;
            var openAiFactory = sp.GetRequiredService<OpenAIVoiceAgentFactory>();
            var localFactory = sp.GetRequiredService<LocalVoiceAgentFactory>();

            var useLocal = string.Equals(providerOptions.Provider, "Local", StringComparison.OrdinalIgnoreCase);
            if (!useLocal)
            {
                return openAiFactory;
            }

            if (!providerOptions.FallbackToOpenAI)
            {
                return localFactory;
            }

            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            return new FallbackVoiceAgentFactory(localFactory, openAiFactory, loggerFactory, "Local", "OpenAI");
        });

        return services;
    }
}

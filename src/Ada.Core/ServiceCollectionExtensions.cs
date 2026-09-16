using Ada.Core.Abstractions;
using Ada.Core.Configuration;
using Ada.Core.Conversation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ada.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAdaCore(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<AdaAgentOptions>()
            .Bind(configuration.GetSection(AdaAgentOptions.SectionName));

        services.AddSingleton<IConversationSessionFactory, ConversationSessionFactory>();

        return services;
    }
}

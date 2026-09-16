using Ada.Core;
using Ada.Core.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ada.Tests.Configuration;

public class AdaAgentOptionsTests
{
    [Fact]
    public void ComposedPrompt_EstablishesAdaAsMbfTechsAiAssistantThatSpeaksTurkish()
    {
        var options = new AdaAgentOptions();

        var prompt = options.ComposeSystemPrompt();

        Assert.Contains("Ada", prompt);
        Assert.Contains("MBFTech", prompt);
        Assert.Contains("Turkish", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComposedPrompt_DoesNotClaimFakeCapabilities()
    {
        var prompt = new AdaAgentOptions().ComposeSystemPrompt();

        // Never claim an action happened when no tool exists to actually perform it.
        Assert.Contains("CRM", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComposedPrompt_ForbidsClaimingAConfirmedAppointment()
    {
        var prompt = new AdaAgentOptions().ComposeSystemPrompt();

        Assert.Contains("randevunuzu oluşturdum", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("forbidden", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComposedPrompt_InstructsAgainstAggressiveOrPushySalesBehavior()
    {
        var prompt = new AdaAgentOptions().ComposeSystemPrompt();

        Assert.Contains("pushy", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("aggressive", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("never pressure", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComposedPrompt_KeepsTheInternalLeadScoreHiddenFromTheProspect()
    {
        var prompt = new AdaAgentOptions().ComposeSystemPrompt();

        Assert.Contains("internal use only", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComposeSystemPrompt_CombinesAllFourConfiguredParts()
    {
        var options = new AdaAgentOptions
        {
            IdentityPrompt = "IDENTITY_MARKER",
            SalesPrompt = "SALES_MARKER",
            BehaviorRules = "BEHAVIOR_MARKER",
            ComplianceRules = "COMPLIANCE_MARKER",
        };

        var prompt = options.ComposeSystemPrompt();

        Assert.Contains("IDENTITY_MARKER", prompt);
        Assert.Contains("SALES_MARKER", prompt);
        Assert.Contains("BEHAVIOR_MARKER", prompt);
        Assert.Contains("COMPLIANCE_MARKER", prompt);
    }

    [Fact]
    public void AddAdaCore_BindsEachPromptPartAndGreeting_FromTheConfiguredSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ada:Agent:IdentityPrompt"] = "Custom identity.",
                ["Ada:Agent:SalesPrompt"] = "Custom sales prompt.",
                ["Ada:Agent:BehaviorRules"] = "Custom behavior rules.",
                ["Ada:Agent:ComplianceRules"] = "Custom compliance rules.",
                ["Ada:Agent:Greeting"] = "Merhaba, test ortamındasınız.",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddAdaCore(configuration);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AdaAgentOptions>>().Value;

        Assert.Equal("Custom identity.", options.IdentityPrompt);
        Assert.Equal("Custom sales prompt.", options.SalesPrompt);
        Assert.Equal("Custom behavior rules.", options.BehaviorRules);
        Assert.Equal("Custom compliance rules.", options.ComplianceRules);
        Assert.Equal("Merhaba, test ortamındasınız.", options.Greeting);
    }

    [Fact]
    public void AddAdaCore_FallsBackToDefaultPromptParts_WhenNotConfigured()
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddAdaCore(configuration);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AdaAgentOptions>>().Value;

        Assert.Equal(AdaAgentOptions.DefaultIdentityPrompt, options.IdentityPrompt);
        Assert.Equal(AdaAgentOptions.DefaultSalesPrompt, options.SalesPrompt);
        Assert.Equal(AdaAgentOptions.DefaultBehaviorRules, options.BehaviorRules);
        Assert.Equal(AdaAgentOptions.DefaultComplianceRules, options.ComplianceRules);
    }
}

using Ada.Core.Sales;
using Ada.Voice.Local;

namespace Ada.Tests.Local;

/// <summary>
/// Confirms the exact scenario from ada3.md section 17 ("Merhaba." / "Evet buyurun." / "Oto
/// servis işletiyorum." / "İşleri Excel ve WhatsApp üzerinden takip ediyoruz." / "Eski
/// müşterilere tekrar ulaşmakta zorlanıyoruz.") ends up correctly reflected in
/// SalesConversationContext when driven through the local LLM's structured-JSON reporting path
/// — the same SalesConversationTracker/SalesContextUpdate Core types the OpenAI provider drives
/// via its tool call, just reached through LocalLlmUpdateMapper instead.
/// </summary>
public class SalesBrainCrossProviderTests
{
    [Fact]
    public void LocalConversationScenario_PopulatesIndustryCurrentProcessAndPainPoints()
    {
        var tracker = new SalesConversationTracker();
        tracker.ApplyIntroductionDelivered();

        // Turn 1: "Merhaba." / "Evet buyurun." -> permission granted.
        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { PermissionGranted = true });

        // Turn 2: "Oto servis işletiyorum."
        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { Industry = "Oto servis" });

        // Turn 3: "İşleri Excel ve WhatsApp üzerinden takip ediyoruz."
        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { CurrentProcess = "Excel ve WhatsApp" });

        // Turn 4: "Eski müşterilere tekrar ulaşmakta zorlanıyoruz."
        var finalEvents = LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate
        {
            PainPoints = ["eski müşterilere tekrar ulaşmakta zorlanma"],
            PainSeverity = "medium",
        });

        Assert.Equal("Oto servis", tracker.Context.Industry);
        Assert.Equal("Excel ve WhatsApp", tracker.Context.CurrentProcess);
        Assert.Contains("eski müşterilere tekrar ulaşmakta zorlanma", tracker.Context.PainPoints);
        Assert.Equal(SalesState.PainFound, tracker.Context.CurrentState);
        Assert.Contains(finalEvents, e => e is PainPointDetected);
        Assert.True(tracker.Context.LeadScore.Pain > 0);
    }
}

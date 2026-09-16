using Ada.Core.Sales;
using Ada.Voice.Local;

namespace Ada.Tests.Local;

/// <summary>
/// Regression tests for the objection-handling / do-not-call scenarios from ada3.md section 13,
/// run against the shared Sales Brain (SalesConversationTracker) via the same
/// LocalLlmUpdateMapper path LocalVoiceAgent uses. These confirm the Sales Brain's REACTION to
/// each reported signal is correct; whether the local LLM reliably reports that signal from the
/// prospect's actual Turkish words is a separate, live-conversation concern (see the v0.2.2
/// report's real-conversation section) — this suite is about the mechanism, not model behavior.
/// </summary>
public class SalesBrainRegressionTests
{
    private static SalesConversationTracker StartedTracker()
    {
        var tracker = new SalesConversationTracker();
        tracker.ApplyIntroductionDelivered();
        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { PermissionGranted = true });
        return tracker;
    }

    [Fact]
    public void ExistingSoftwareObjection_IsRecorded_WithoutEndingTheConversation()
    {
        // User: "Zaten bir yazılımımız var."
        var tracker = StartedTracker();

        var events = LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate
        {
            Objections = ["Zaten bir yazılımları var"],
        });

        Assert.Contains("Zaten bir yazılımları var", tracker.Context.Objections);
        Assert.Contains(events, e => e is ObjectionDetected);
        Assert.NotEqual(SalesState.End, tracker.Context.CurrentState);
    }

    [Fact]
    public void NotInterested_EndsTheConversation_WithoutPressuring()
    {
        // User: "İlgilenmiyorum."
        var tracker = StartedTracker();

        var events = LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { Rejected = true });

        Assert.Equal(SalesState.End, tracker.Context.CurrentState);
        // Rejection alone is not a DoNotCall request — a future call attempt is still allowed.
        Assert.False(tracker.Context.DoNotCall);
        Assert.DoesNotContain(events, e => e is DoNotCallRequested);
    }

    [Fact]
    public void Busy_IsRecorded_AsAnObjection_ConversationCanContinueOrEndNaturally()
    {
        // User: "Şu an müsait değilim."
        var tracker = StartedTracker();

        var events = LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate
        {
            Objections = ["Şu an müsait değil"],
        });

        Assert.Contains("Şu an müsait değil", tracker.Context.Objections);
        Assert.Contains(events, e => e is ObjectionDetected);
    }

    [Fact]
    public void InformationRequest_IsRecorded_AndNeverFakesASentMessage()
    {
        // User: "Bilgi gönderin." — Ada must record what they want, never claim to have sent anything.
        var tracker = StartedTracker();

        var events = LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate
        {
            RequestedInformation = ["Fiyatlandırma bilgisi"],
        });

        Assert.Contains("Fiyatlandırma bilgisi", tracker.Context.RequestedInformation);
        // There is no "InformationSent" event anywhere in the Sales Brain — nothing to fake.
        Assert.DoesNotContain(events, e => e.GetType().Name.Contains("Sent"));
    }

    [Fact]
    public void DoNotCall_SetsFlag_AndEndsTheConversation_FromAnyState()
    {
        // User: "Beni bir daha aramayın."
        var tracker = StartedTracker();
        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { Industry = "Oto servis" });
        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { PainPoints = ["randevu takibi zor"] });

        var events = LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { DoNotCall = true });

        Assert.True(tracker.Context.DoNotCall);
        Assert.Equal(SalesState.End, tracker.Context.CurrentState);
        Assert.Contains(events, e => e is DoNotCallRequested);

        // Context gathered before the do-not-call request is preserved for a future CRM layer.
        Assert.Equal("Oto servis", tracker.Context.Industry);
        Assert.Contains("randevu takibi zor", tracker.Context.PainPoints);
    }

    [Fact]
    public void PriceObjection_IsRecorded_WithoutAnyDiscountBeingInvented()
    {
        // User: "Pahalıdır." — the Sales Brain has no discount/price concept to invent; confirm
        // applying this objection never sets budget-related fields on its own.
        var tracker = StartedTracker();

        LocalLlmUpdateMapper.Apply(tracker, new LocalLlmContextUpdate { Objections = ["Pahalı buluyor"] });

        Assert.Contains("Pahalı buluyor", tracker.Context.Objections);
        Assert.Equal(0, tracker.Context.LeadScore.Budget);
    }
}

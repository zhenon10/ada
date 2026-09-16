using Ada.Core.Sales;
using Ada.Voice.Local;

namespace Ada.Tests.Local;

public class LocalLlmUpdateMapperTests
{
    [Fact]
    public void Apply_NullUpdate_ReturnsNoEvents_AndLeavesContextUntouched()
    {
        var tracker = new SalesConversationTracker();

        var events = LocalLlmUpdateMapper.Apply(tracker, null);

        Assert.Empty(events);
        Assert.Null(tracker.Context.CompanyName);
    }

    [Fact]
    public void Apply_ScalarFields_AreAppliedToTheSharedSalesContext()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate
        {
            Industry = "Otomotiv",
            CurrentProcess = "Excel ve WhatsApp",
        };

        LocalLlmUpdateMapper.Apply(tracker, update);

        Assert.Equal("Otomotiv", tracker.Context.Industry);
        Assert.Equal("Excel ve WhatsApp", tracker.Context.CurrentProcess);
    }

    [Fact]
    public void Apply_MultiplePainPoints_AreAllAddedToTheContext()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate
        {
            PainPoints = ["eski müşterilere tekrar ulaşamama", "randevu takibi dağınık"],
        };

        LocalLlmUpdateMapper.Apply(tracker, update);

        Assert.Equal(2, tracker.Context.PainPoints.Count);
        Assert.Contains("eski müşterilere tekrar ulaşamama", tracker.Context.PainPoints);
        Assert.Contains("randevu takibi dağınık", tracker.Context.PainPoints);
    }

    [Fact]
    public void Apply_UnrecognizedEnumString_IsIgnored_RatherThanThrowing()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate
        {
            PainSeverity = "extremely-catastrophic", // not a real SignalLevel value
        };

        var exception = Record.Exception(() => LocalLlmUpdateMapper.Apply(tracker, update));

        Assert.Null(exception);
        Assert.Equal(SignalLevel.Unknown, tracker.Context.PainSeverity);
    }

    [Fact]
    public void Apply_WhitespaceOnlyStrings_AreTreatedAsNotProvided()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate { CompanyName = "   " };

        LocalLlmUpdateMapper.Apply(tracker, update);

        Assert.Null(tracker.Context.CompanyName);
    }

    [Fact]
    public void Apply_OversizedString_IsTruncated_RatherThanStoredInFull()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate { CompanyName = new string('a', 5000) };

        LocalLlmUpdateMapper.Apply(tracker, update);

        Assert.True(tracker.Context.CompanyName!.Length <= 500);
    }

    [Fact]
    public void Apply_DoNotCall_EndsTheConversation_JustLikeTheOpenAiPath()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate { DoNotCall = true };

        var events = LocalLlmUpdateMapper.Apply(tracker, update);

        Assert.True(tracker.Context.DoNotCall);
        Assert.Equal(SalesState.End, tracker.Context.CurrentState);
        Assert.Contains(events, e => e is DoNotCallRequested);
    }

    [Fact]
    public void Apply_ValidDecisionMakerStatus_ParsesCaseInsensitively()
    {
        var tracker = new SalesConversationTracker();
        var update = new LocalLlmContextUpdate { DecisionMakerStatus = "YES" };

        LocalLlmUpdateMapper.Apply(tracker, update);

        Assert.Equal(DecisionMakerStatus.Yes, tracker.Context.DecisionMakerStatus);
    }
}

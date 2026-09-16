using Ada.Core.Sales;

namespace Ada.Tests.Sales;

public class LeadQualificationCalculatorTests
{
    private static SalesConversationContext ContextWith(SignalLevel pain, SignalLevel urgency, SignalLevel interest, SignalLevel budget)
    {
        var tracker = new SalesConversationTracker();
        tracker.Apply(new SalesContextUpdate
        {
            PainSeverity = pain,
            Urgency = urgency,
            SolutionInterest = interest,
            BudgetInterest = budget,
        });
        return tracker.Context;
    }

    [Fact]
    public void Calculate_AllNone_ScoresZero()
    {
        var context = ContextWith(SignalLevel.None, SignalLevel.None, SignalLevel.None, SignalLevel.None);

        var score = LeadQualificationCalculator.Calculate(context);

        Assert.Equal(0, score.Pain);
        Assert.Equal(0, score.Urgency);
        Assert.Equal(0, score.Interest);
        Assert.Equal(0, score.Budget);
        Assert.Equal(0, score.Total);
    }

    [Fact]
    public void Calculate_AllHigh_ScoresOneHundred()
    {
        var context = ContextWith(SignalLevel.High, SignalLevel.High, SignalLevel.High, SignalLevel.High);

        var score = LeadQualificationCalculator.Calculate(context);

        Assert.Equal(25, score.Pain);
        Assert.Equal(25, score.Urgency);
        Assert.Equal(25, score.Interest);
        Assert.Equal(25, score.Budget);
        Assert.Equal(100, score.Total);
    }

    [Fact]
    public void Calculate_UnknownFields_ScoreAsZero_NeverAsInventedInformation()
    {
        // A brand new context: nothing has been said yet, so every dimension must be 0, not a
        // guessed value.
        var context = new SalesConversationContext();

        var score = LeadQualificationCalculator.Calculate(context);

        Assert.Equal(0, score.Total);
    }

    [Theory]
    [InlineData(SignalLevel.Low, 8)]
    [InlineData(SignalLevel.Medium, 16)]
    [InlineData(SignalLevel.High, 25)]
    [InlineData(SignalLevel.None, 0)]
    public void Calculate_IntermediateLevels_MapToTheExpectedPointBand(SignalLevel level, int expectedPoints)
    {
        var context = ContextWith(level, SignalLevel.None, SignalLevel.None, SignalLevel.None);

        var score = LeadQualificationCalculator.Calculate(context);

        Assert.Equal(expectedPoints, score.Pain);
    }

    [Fact]
    public void Calculate_MixedLevels_SumsToAnIntermediateTotal()
    {
        var context = ContextWith(SignalLevel.High, SignalLevel.Medium, SignalLevel.Low, SignalLevel.None);

        var score = LeadQualificationCalculator.Calculate(context);

        Assert.Equal(25 + 16 + 8 + 0, score.Total);
    }
}

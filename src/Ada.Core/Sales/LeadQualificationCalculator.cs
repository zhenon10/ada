namespace Ada.Core.Sales;

/// <summary>
/// Maps the coarse <see cref="SignalLevel"/> values captured on a <see cref="SalesConversationContext"/>
/// onto the 0-25-per-dimension lead score. Pure and deterministic so it is trivially testable and
/// can never be influenced by anything the model says about "the score" directly.
/// </summary>
public static class LeadQualificationCalculator
{
    public static LeadQualification Calculate(SalesConversationContext context) => new()
    {
        Pain = ToPoints(context.PainSeverity),
        Urgency = ToPoints(context.Urgency),
        Interest = ToPoints(context.SolutionInterest),
        Budget = ToPoints(context.BudgetInterest),
    };

    private static int ToPoints(SignalLevel level) => level switch
    {
        SignalLevel.High => 25,
        SignalLevel.Medium => 16,
        SignalLevel.Low => 8,
        SignalLevel.None => 0,
        SignalLevel.Unknown => 0,
        _ => 0,
    };
}

namespace Ada.Core.Sales;

/// <summary>
/// Internal lead score. Never shown to the prospect — see AdaComplianceRules. Each dimension is
/// 0-25, for a total range of 0-100. Computed by <see cref="LeadQualificationCalculator"/>, never
/// set directly from anything the model claims about the score itself, so the number can't be
/// hallucinated.
/// </summary>
public sealed record LeadQualification
{
    public required int Pain { get; init; }

    public required int Urgency { get; init; }

    public required int Interest { get; init; }

    public required int Budget { get; init; }

    public int Total => Pain + Urgency + Interest + Budget;

    public static readonly LeadQualification Empty = new() { Pain = 0, Urgency = 0, Interest = 0, Budget = 0 };
}

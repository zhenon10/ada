namespace Ada.Core.Sales;

/// <summary>
/// Structured information Ada has actually learned during one sales conversation. Every field
/// starts unknown/empty and is only ever populated from information the prospect stated — never
/// invented. One instance per voice session.
/// </summary>
public sealed class SalesConversationContext
{
    private readonly List<string> _painPoints = [];
    private readonly List<string> _objections = [];
    private readonly List<string> _requestedInformation = [];

    public SalesState CurrentState { get; internal set; } = SalesState.Intro;

    public string? CompanyName { get; internal set; }

    public string? ContactName { get; internal set; }

    public string? ContactRole { get; internal set; }

    public string? Industry { get; internal set; }

    public DecisionMakerStatus DecisionMakerStatus { get; internal set; } = DecisionMakerStatus.Unknown;

    public string? CurrentProcess { get; internal set; }

    public string? CurrentTools { get; internal set; }

    public IReadOnlyList<string> PainPoints => _painPoints;

    public SignalLevel PainSeverity { get; internal set; } = SignalLevel.Unknown;

    public SignalLevel Urgency { get; internal set; } = SignalLevel.Unknown;

    public SignalLevel BudgetInterest { get; internal set; } = SignalLevel.Unknown;

    public SignalLevel SolutionInterest { get; internal set; } = SignalLevel.Unknown;

    public IReadOnlyList<string> Objections => _objections;

    public IReadOnlyList<string> RequestedInformation => _requestedInformation;

    public bool AppointmentIntent { get; internal set; }

    public string? AppointmentPreference { get; internal set; }

    public bool DoNotCall { get; internal set; }

    public LeadQualification LeadScore { get; internal set; } = LeadQualification.Empty;

    public string? ConversationSummary { get; internal set; }

    /// <returns>true if this was a new pain point (not a duplicate already on record).</returns>
    internal bool AddPainPoint(string painPoint) => AddIfNew(_painPoints, painPoint);

    /// <returns>true if this was a new objection (not a duplicate already on record).</returns>
    internal bool AddObjection(string objection) => AddIfNew(_objections, objection);

    internal bool AddRequestedInformation(string info) => AddIfNew(_requestedInformation, info);

    private static bool AddIfNew(List<string> list, string value)
    {
        if (list.Any(existing => string.Equals(existing, value, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        list.Add(value);
        return true;
    }
}

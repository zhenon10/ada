using System.Text.Json.Serialization;

namespace Ada.Core.Sales;

/// <summary>
/// One batch of newly learned information about the prospect, to be merged into a
/// <see cref="SalesConversationContext"/> via <see cref="SalesConversationTracker.Apply"/>.
/// Every field is optional — omit anything not newly learned. Provider-independent: this is
/// what a voice provider's structured reporting mechanism (e.g. an OpenAI Realtime function
/// call) gets deserialized into, but this type itself knows nothing about that provider. JSON
/// property names are snake_case, matching the field-naming convention used when this is
/// reported as tool-call arguments.
/// </summary>
public sealed record SalesContextUpdate
{
    [JsonPropertyName("permission_granted")]
    public bool? PermissionGranted { get; init; }

    [JsonPropertyName("company_name")]
    public string? CompanyName { get; init; }

    [JsonPropertyName("contact_name")]
    public string? ContactName { get; init; }

    [JsonPropertyName("contact_role")]
    public string? ContactRole { get; init; }

    [JsonPropertyName("industry")]
    public string? Industry { get; init; }

    [JsonPropertyName("decision_maker_status")]
    public DecisionMakerStatus? DecisionMakerStatus { get; init; }

    [JsonPropertyName("current_process")]
    public string? CurrentProcess { get; init; }

    [JsonPropertyName("current_tools")]
    public string? CurrentTools { get; init; }

    [JsonPropertyName("new_pain_point")]
    public string? NewPainPoint { get; init; }

    [JsonPropertyName("pain_severity")]
    public SignalLevel? PainSeverity { get; init; }

    [JsonPropertyName("urgency")]
    public SignalLevel? Urgency { get; init; }

    [JsonPropertyName("solution_interest")]
    public SignalLevel? SolutionInterest { get; init; }

    [JsonPropertyName("budget_interest")]
    public SignalLevel? BudgetInterest { get; init; }

    [JsonPropertyName("new_objection")]
    public string? NewObjection { get; init; }

    [JsonPropertyName("new_requested_information")]
    public string? NewRequestedInformation { get; init; }

    [JsonPropertyName("appointment_intent")]
    public bool? AppointmentIntent { get; init; }

    [JsonPropertyName("appointment_preference")]
    public string? AppointmentPreference { get; init; }

    [JsonPropertyName("do_not_call")]
    public bool? DoNotCall { get; init; }

    [JsonPropertyName("rejected")]
    public bool? Rejected { get; init; }

    [JsonPropertyName("conversation_summary")]
    public string? ConversationSummary { get; init; }
}

using System.Text.Json.Serialization;
using Ada.Core.Sales;

namespace Ada.Voice.Local;

/// <summary>
/// Wire shape of the local LLM's structured JSON reply: <c>{"response": "...", "context_updates": {...}}</c>
/// (see AGENT_LOCAL_LLM_OUTPUT_INSTRUCTIONS in LocalVoiceAgent). A separate shape from
/// Ada.Core.Sales.SalesContextUpdate — a small local model naturally reports several new things
/// per turn as lists rather than the one-tool-call-per-fact pattern OpenAI's Realtime tool
/// calling encourages — but it is mapped onto the exact same SalesConversationTracker /
/// SalesContextUpdate Core types that the OpenAI provider uses (see LocalLlmUpdateMapper), so
/// both providers drive the identical Sales Brain.
///
/// Nothing here is trusted data: every field is validated/sanitized before being applied — see
/// LocalLlmUpdateMapper.
/// </summary>
internal sealed class LocalLlmContextUpdate
{
    [JsonPropertyName("permission_granted")]
    public bool? PermissionGranted { get; set; }

    [JsonPropertyName("company_name")]
    public string? CompanyName { get; set; }

    [JsonPropertyName("contact_name")]
    public string? ContactName { get; set; }

    [JsonPropertyName("contact_role")]
    public string? ContactRole { get; set; }

    [JsonPropertyName("industry")]
    public string? Industry { get; set; }

    [JsonPropertyName("decision_maker_status")]
    public string? DecisionMakerStatus { get; set; }

    [JsonPropertyName("current_process")]
    public string? CurrentProcess { get; set; }

    [JsonPropertyName("current_tools")]
    public string? CurrentTools { get; set; }

    [JsonPropertyName("pain_points")]
    public List<string>? PainPoints { get; set; }

    [JsonPropertyName("pain_severity")]
    public string? PainSeverity { get; set; }

    [JsonPropertyName("urgency")]
    public string? Urgency { get; set; }

    [JsonPropertyName("solution_interest")]
    public string? SolutionInterest { get; set; }

    [JsonPropertyName("budget_interest")]
    public string? BudgetInterest { get; set; }

    [JsonPropertyName("objections")]
    public List<string>? Objections { get; set; }

    [JsonPropertyName("requested_information")]
    public List<string>? RequestedInformation { get; set; }

    [JsonPropertyName("appointment_intent")]
    public bool? AppointmentIntent { get; set; }

    [JsonPropertyName("appointment_preference")]
    public string? AppointmentPreference { get; set; }

    [JsonPropertyName("do_not_call")]
    public bool? DoNotCall { get; set; }

    [JsonPropertyName("rejected")]
    public bool? Rejected { get; set; }

    [JsonPropertyName("conversation_summary")]
    public string? ConversationSummary { get; set; }
}

internal sealed class LocalLlmResponseEnvelope
{
    [JsonPropertyName("response")]
    public string? Response { get; set; }

    [JsonPropertyName("context_updates")]
    public LocalLlmContextUpdate? ContextUpdates { get; set; }
}

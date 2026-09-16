using System.Text.Json.Serialization;

namespace Ada.Core.Sales;

/// <summary>
/// A coarse, self-reported strength level for a sales signal (pain, urgency, interest, budget).
/// Deliberately coarse and categorical rather than a raw number, so it can only ever come from
/// information the prospect actually gave — never an invented precise figure.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SignalLevel
{
    Unknown,
    None,
    Low,
    Medium,
    High,
}

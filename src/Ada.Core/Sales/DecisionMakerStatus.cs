using System.Text.Json.Serialization;

namespace Ada.Core.Sales;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DecisionMakerStatus
{
    Unknown,
    Yes,
    No,
}

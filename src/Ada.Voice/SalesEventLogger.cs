using Ada.Core.Sales;
using Microsoft.Extensions.Logging;

namespace Ada.Voice;

/// <summary>
/// Structured-logs <see cref="SalesDomainEvent"/>s raised by <see cref="Ada.Core.Sales.SalesConversationTracker"/>.
/// Shared by every <c>IVoiceAgent</c> implementation (OpenAI, Local) so both providers report
/// sales activity in the exact same log shape.
/// </summary>
internal static class SalesEventLogger
{
    public static void Log(ILogger logger, string sessionId, IReadOnlyList<SalesDomainEvent> salesEvents)
    {
        foreach (var salesEvent in salesEvents)
        {
            logger.LogInformation("Sales event for session {SessionId}: {SalesEvent}", sessionId, Describe(salesEvent));
        }
    }

    private static string Describe(SalesDomainEvent salesEvent) => salesEvent switch
    {
        SalesStateChanged e => $"SalesStateChanged {e.From} -> {e.To}",
        LeadInformationUpdated e =>
            $"LeadInformationUpdated (total={e.LeadScore.Total}, pain={e.LeadScore.Pain}, urgency={e.LeadScore.Urgency}, interest={e.LeadScore.Interest}, budget={e.LeadScore.Budget})",
        PainPointDetected e => $"PainPointDetected \"{e.PainPoint}\"",
        ObjectionDetected e => $"ObjectionDetected \"{e.Objection}\"",
        InterestDetected e => $"InterestDetected {e.Level}",
        AppointmentRequested e => $"AppointmentRequested (preference={e.Preference ?? "none"})",
        DoNotCallRequested => "DoNotCallRequested",
        ConversationSummaryUpdated e => $"ConversationSummaryUpdated \"{e.Summary}\"",
        _ => salesEvent.GetType().Name,
    };
}

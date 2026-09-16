using Ada.Core.Sales;

namespace Ada.Voice.Local;

/// <summary>
/// Safely maps the local LLM's untrusted <see cref="LocalLlmContextUpdate"/> onto one or more
/// <see cref="SalesContextUpdate"/> calls against the shared <see cref="SalesConversationTracker"/>
/// — the same Core types the OpenAI provider drives. Nothing from the LLM is trusted as-is:
/// strings are trimmed, length-capped and empty values dropped; enum-like fields that don't
/// parse to a known value are ignored rather than thrown.
/// </summary>
internal static class LocalLlmUpdateMapper
{
    private const int MaxFieldLength = 500;

    public static IReadOnlyList<SalesDomainEvent> Apply(SalesConversationTracker tracker, LocalLlmContextUpdate? update)
    {
        if (update is null)
        {
            return [];
        }

        var painPoints = update.PainPoints ?? [];
        var objections = update.Objections ?? [];
        var requestedInfo = update.RequestedInformation ?? [];
        var rounds = Math.Max(1, new[] { painPoints.Count, objections.Count, requestedInfo.Count }.Max());

        var events = new List<SalesDomainEvent>();
        for (var i = 0; i < rounds; i++)
        {
            var isFirstRound = i == 0;
            var contextUpdate = new SalesContextUpdate
            {
                PermissionGranted = isFirstRound ? update.PermissionGranted : null,
                CompanyName = isFirstRound ? Sanitize(update.CompanyName) : null,
                ContactName = isFirstRound ? Sanitize(update.ContactName) : null,
                ContactRole = isFirstRound ? Sanitize(update.ContactRole) : null,
                Industry = isFirstRound ? Sanitize(update.Industry) : null,
                DecisionMakerStatus = isFirstRound ? ParseEnum<DecisionMakerStatus>(update.DecisionMakerStatus) : null,
                CurrentProcess = isFirstRound ? Sanitize(update.CurrentProcess) : null,
                CurrentTools = isFirstRound ? Sanitize(update.CurrentTools) : null,
                PainSeverity = isFirstRound ? ParseEnum<SignalLevel>(update.PainSeverity) : null,
                Urgency = isFirstRound ? ParseEnum<SignalLevel>(update.Urgency) : null,
                SolutionInterest = isFirstRound ? ParseEnum<SignalLevel>(update.SolutionInterest) : null,
                BudgetInterest = isFirstRound ? ParseEnum<SignalLevel>(update.BudgetInterest) : null,
                AppointmentIntent = isFirstRound ? update.AppointmentIntent : null,
                AppointmentPreference = isFirstRound ? Sanitize(update.AppointmentPreference) : null,
                DoNotCall = isFirstRound ? update.DoNotCall : null,
                Rejected = isFirstRound ? update.Rejected : null,
                ConversationSummary = isFirstRound ? Sanitize(update.ConversationSummary) : null,
                NewPainPoint = i < painPoints.Count ? Sanitize(painPoints[i]) : null,
                NewObjection = i < objections.Count ? Sanitize(objections[i]) : null,
                NewRequestedInformation = i < requestedInfo.Count ? Sanitize(requestedInfo[i]) : null,
            };

            events.AddRange(tracker.Apply(contextUpdate));
        }

        return events;
    }

    private static string? Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > MaxFieldLength ? trimmed[..MaxFieldLength] : trimmed;
    }

    private static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) && Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
            ? parsed
            : null;
}

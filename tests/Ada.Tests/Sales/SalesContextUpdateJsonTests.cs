using System.Text.Json;
using Ada.Core.Sales;

namespace Ada.Tests.Sales;

/// <summary>
/// Confirms SalesContextUpdate deserializes correctly from the snake_case JSON shape the
/// update_sales_context tool's arguments arrive in (see RealtimeOutgoingEvents in Ada.Voice,
/// which defines the tool schema with these exact field names, and OpenAIRealtimeVoiceAgent,
/// which deserializes tool-call arguments using PropertyNameCaseInsensitive = true).
/// </summary>
public class SalesContextUpdateJsonTests
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    [Fact]
    public void Deserialize_SnakeCaseFields_MapToAllProperties()
    {
        const string json = """
            {
                "permission_granted": true,
                "company_name": "Acme Oto Servis",
                "contact_name": "Ahmet Yılmaz",
                "contact_role": "Sahibi",
                "industry": "Otomotiv",
                "decision_maker_status": "yes",
                "current_process": "Excel ile takip",
                "current_tools": "Excel, WhatsApp",
                "new_pain_point": "Randevu kaçırıyoruz",
                "pain_severity": "high",
                "urgency": "medium",
                "solution_interest": "high",
                "budget_interest": "low",
                "new_objection": "Pahalıdır",
                "new_requested_information": "Fiyatlandırma",
                "appointment_intent": true,
                "appointment_preference": "Salı öğleden sonra",
                "do_not_call": false,
                "rejected": false,
                "conversation_summary": "Oto servis, Excel ile takip yapıyor."
            }
            """;

        var update = JsonSerializer.Deserialize<SalesContextUpdate>(json, Options);

        Assert.NotNull(update);
        Assert.True(update!.PermissionGranted);
        Assert.Equal("Acme Oto Servis", update.CompanyName);
        Assert.Equal("Ahmet Yılmaz", update.ContactName);
        Assert.Equal("Sahibi", update.ContactRole);
        Assert.Equal("Otomotiv", update.Industry);
        Assert.Equal(DecisionMakerStatus.Yes, update.DecisionMakerStatus);
        Assert.Equal("Excel ile takip", update.CurrentProcess);
        Assert.Equal("Excel, WhatsApp", update.CurrentTools);
        Assert.Equal("Randevu kaçırıyoruz", update.NewPainPoint);
        Assert.Equal(SignalLevel.High, update.PainSeverity);
        Assert.Equal(SignalLevel.Medium, update.Urgency);
        Assert.Equal(SignalLevel.High, update.SolutionInterest);
        Assert.Equal(SignalLevel.Low, update.BudgetInterest);
        Assert.Equal("Pahalıdır", update.NewObjection);
        Assert.Equal("Fiyatlandırma", update.NewRequestedInformation);
        Assert.True(update.AppointmentIntent);
        Assert.Equal("Salı öğleden sonra", update.AppointmentPreference);
        Assert.False(update.DoNotCall);
        Assert.False(update.Rejected);
        Assert.Equal("Oto servis, Excel ile takip yapıyor.", update.ConversationSummary);
    }

    [Fact]
    public void Deserialize_PartialJson_LeavesOmittedFieldsNull()
    {
        const string json = """{"new_pain_point": "Sadece bu."}""";

        var update = JsonSerializer.Deserialize<SalesContextUpdate>(json, Options);

        Assert.NotNull(update);
        Assert.Equal("Sadece bu.", update!.NewPainPoint);
        Assert.Null(update.CompanyName);
        Assert.Null(update.DecisionMakerStatus);
        Assert.Null(update.PainSeverity);
    }

    [Fact]
    public void Deserialize_EmptyObject_ProducesAllNullUpdate()
    {
        var update = JsonSerializer.Deserialize<SalesContextUpdate>("{}", Options);

        Assert.NotNull(update);
        Assert.Null(update!.CompanyName);
        Assert.Null(update.DoNotCall);
        Assert.Null(update.Rejected);
    }

    [Fact]
    public void RoundTrip_ThroughTracker_UpdatesContextAndScoreCorrectly()
    {
        const string json = """
            {
                "new_pain_point": "Randevu kaçırıyoruz",
                "pain_severity": "high",
                "urgency": "high",
                "solution_interest": "high",
                "budget_interest": "high"
            }
            """;

        var update = JsonSerializer.Deserialize<SalesContextUpdate>(json, Options)!;
        var tracker = new SalesConversationTracker();

        tracker.Apply(update);

        // Pain + qualification info (urgency, budget) + high solution interest all reported
        // together advances all the way to Interest in one update, not just PainFound.
        Assert.Equal(SalesState.Interest, tracker.Context.CurrentState);
        Assert.Equal(100, tracker.Context.LeadScore.Total);
    }
}

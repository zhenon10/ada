using Ada.Core.Sales;

namespace Ada.Tests.Sales;

public class SalesConversationTrackerTests
{
    [Fact]
    public void ApplyIntroductionDelivered_MovesFromIntroToPermission_AndRaisesSalesStateChanged()
    {
        var tracker = new SalesConversationTracker();

        var events = tracker.ApplyIntroductionDelivered();

        Assert.Equal(SalesState.Permission, tracker.Context.CurrentState);
        var changed = Assert.Single(events);
        var stateChanged = Assert.IsType<SalesStateChanged>(changed);
        Assert.Equal(SalesState.Intro, stateChanged.From);
        Assert.Equal(SalesState.Permission, stateChanged.To);
    }

    [Fact]
    public void Apply_CompanyAndContactInformation_IsRetainedOnTheContext()
    {
        var tracker = new SalesConversationTracker();

        tracker.Apply(new SalesContextUpdate
        {
            CompanyName = "Acme Oto Servis",
            ContactName = "Ahmet Yılmaz",
            ContactRole = "Sahibi",
            Industry = "Otomotiv",
        });

        Assert.Equal("Acme Oto Servis", tracker.Context.CompanyName);
        Assert.Equal("Ahmet Yılmaz", tracker.Context.ContactName);
        Assert.Equal("Sahibi", tracker.Context.ContactRole);
        Assert.Equal("Otomotiv", tracker.Context.Industry);
    }

    [Fact]
    public void Apply_NewPainPoint_IsRetained_RaisesPainPointDetected_AndMovesToPainFound()
    {
        var tracker = new SalesConversationTracker();

        var events = tracker.Apply(new SalesContextUpdate { NewPainPoint = "Müşteri takibi Excel'de dağınık." });

        Assert.Contains("Müşteri takibi Excel'de dağınık.", tracker.Context.PainPoints);
        Assert.Equal(SalesState.PainFound, tracker.Context.CurrentState);
        Assert.Contains(events, e => e is PainPointDetected p && p.PainPoint == "Müşteri takibi Excel'de dağınık.");
    }

    [Fact]
    public void Apply_SamePainPointTwice_IsNotDuplicated()
    {
        var tracker = new SalesConversationTracker();

        tracker.Apply(new SalesContextUpdate { NewPainPoint = "Randevu kaçırma." });
        tracker.Apply(new SalesContextUpdate { NewPainPoint = "Randevu kaçırma." });

        Assert.Single(tracker.Context.PainPoints);
    }

    [Fact]
    public void Apply_NewObjection_IsRetained_AndRaisesObjectionDetected()
    {
        var tracker = new SalesConversationTracker();

        var events = tracker.Apply(new SalesContextUpdate { NewObjection = "Pahalıdır." });

        Assert.Contains("Pahalıdır.", tracker.Context.Objections);
        Assert.Contains(events, e => e is ObjectionDetected o && o.Objection == "Pahalıdır.");
    }

    [Fact]
    public void Apply_AppointmentIntent_IsRetained_RaisesAppointmentRequested_AndMovesToAppointment()
    {
        var tracker = new SalesConversationTracker();

        var events = tracker.Apply(new SalesContextUpdate { AppointmentIntent = true });

        Assert.True(tracker.Context.AppointmentIntent);
        Assert.Equal(SalesState.Appointment, tracker.Context.CurrentState);
        Assert.Contains(events, e => e is AppointmentRequested);
    }

    [Fact]
    public void Apply_AppointmentIntentWithPreferenceInOneCall_MovesStraightToBooked()
    {
        // Reporting both together (model already has a preferred time) is a fully confirmed
        // appointment in one step, so this should skip past the bare "Appointment" stage.
        var tracker = new SalesConversationTracker();

        var events = tracker.Apply(new SalesContextUpdate
        {
            AppointmentIntent = true,
            AppointmentPreference = "Salı öğleden sonra",
        });

        Assert.Equal(SalesState.Booked, tracker.Context.CurrentState);
        Assert.Contains(events, e => e is AppointmentRequested a && a.Preference == "Salı öğleden sonra");
    }

    [Fact]
    public void Apply_AppointmentPreferenceAfterIntent_MovesToBooked()
    {
        var tracker = new SalesConversationTracker();
        tracker.Apply(new SalesContextUpdate { AppointmentIntent = true });

        tracker.Apply(new SalesContextUpdate { AppointmentPreference = "Çarşamba 10:00" });

        Assert.Equal(SalesState.Booked, tracker.Context.CurrentState);
        Assert.Equal("Çarşamba 10:00", tracker.Context.AppointmentPreference);
    }

    [Fact]
    public void Apply_DoNotCall_IsRetained_RaisesDoNotCallRequested_AndEndsTheConversation()
    {
        var tracker = new SalesConversationTracker();
        tracker.Apply(new SalesContextUpdate { NewPainPoint = "test" }); // get past Intro first

        var events = tracker.Apply(new SalesContextUpdate { DoNotCall = true });

        Assert.True(tracker.Context.DoNotCall);
        Assert.Equal(SalesState.End, tracker.Context.CurrentState);
        Assert.Contains(events, e => e is DoNotCallRequested);
    }

    [Fact]
    public void Apply_ExplicitRejection_EndsTheConversation()
    {
        var tracker = new SalesConversationTracker();

        tracker.Apply(new SalesContextUpdate { Rejected = true });

        Assert.Equal(SalesState.End, tracker.Context.CurrentState);
    }

    [Fact]
    public void Apply_UnknownBudget_NeverInventsAValue_ScoresZero()
    {
        var tracker = new SalesConversationTracker();

        tracker.Apply(new SalesContextUpdate { CompanyName = "Test A.Ş." }); // no budget info given

        Assert.Equal(0, tracker.Context.LeadScore.Budget);
    }

    [Fact]
    public void Apply_EmptyOrWhitespaceStrings_DoNotOverwriteKnownValues()
    {
        var tracker = new SalesConversationTracker();
        tracker.Apply(new SalesContextUpdate { CompanyName = "Acme" });

        tracker.Apply(new SalesContextUpdate { CompanyName = "" });

        Assert.Equal("Acme", tracker.Context.CompanyName);
    }

    [Fact]
    public void Apply_RecalculatesLeadScore_AfterEachUpdate()
    {
        var tracker = new SalesConversationTracker();

        tracker.Apply(new SalesContextUpdate
        {
            PainSeverity = SignalLevel.High,
            Urgency = SignalLevel.Medium,
            SolutionInterest = SignalLevel.Low,
            BudgetInterest = SignalLevel.None,
        });

        Assert.Equal(25 + 16 + 8 + 0, tracker.Context.LeadScore.Total);
    }
}

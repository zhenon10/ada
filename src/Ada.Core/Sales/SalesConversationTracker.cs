namespace Ada.Core.Sales;

/// <summary>
/// Applies <see cref="SalesContextUpdate"/> batches to a <see cref="SalesConversationContext"/>,
/// drives the <see cref="SalesStateMachine"/> from what changed, recomputes the lead score, and
/// reports what happened as <see cref="SalesDomainEvent"/>s. One instance per voice session.
/// </summary>
public sealed class SalesConversationTracker
{
    public SalesConversationContext Context { get; } = new();

    /// <summary>
    /// Moves the conversation from <see cref="SalesState.Intro"/> to <see cref="SalesState.Permission"/>.
    /// Called once Ada has delivered her opening line. Unlike <see cref="Apply"/>, this never
    /// reports <see cref="LeadInformationUpdated"/> — no lead information changed, only the stage.
    /// </summary>
    public IReadOnlyList<SalesDomainEvent> ApplyIntroductionDelivered()
    {
        var before = Context.CurrentState;
        var after = SalesStateMachine.Transition(before, SalesSignal.IntroductionDelivered);
        if (after == before)
        {
            return [];
        }

        Context.CurrentState = after;
        return [new SalesStateChanged(before, after)];
    }

    public IReadOnlyList<SalesDomainEvent> Apply(SalesContextUpdate update)
    {
        var events = new List<SalesDomainEvent>();

        if (update.CompanyName is { Length: > 0 } companyName) Context.CompanyName = companyName;
        if (update.ContactName is { Length: > 0 } contactName) Context.ContactName = contactName;
        if (update.ContactRole is { Length: > 0 } contactRole) Context.ContactRole = contactRole;
        if (update.Industry is { Length: > 0 } industry) Context.Industry = industry;
        if (update.CurrentProcess is { Length: > 0 } process) Context.CurrentProcess = process;
        if (update.CurrentTools is { Length: > 0 } tools) Context.CurrentTools = tools;

        if (update.ConversationSummary is { Length: > 0 } summary)
        {
            Context.ConversationSummary = summary;
            events.Add(new ConversationSummaryUpdated(summary));
        }

        if (update.PermissionGranted is { } permissionGranted)
        {
            ApplySignal(permissionGranted ? SalesSignal.PermissionGranted : SalesSignal.PermissionDenied);
        }

        if (update.DecisionMakerStatus is { } decisionMakerStatus && decisionMakerStatus != DecisionMakerStatus.Unknown)
        {
            Context.DecisionMakerStatus = decisionMakerStatus;
            ApplySignal(decisionMakerStatus == DecisionMakerStatus.Yes
                ? SalesSignal.ConfirmedDecisionMaker
                : SalesSignal.NotDecisionMaker);
        }

        if (update.NewPainPoint is { Length: > 0 } painPoint && Context.AddPainPoint(painPoint))
        {
            events.Add(new PainPointDetected(painPoint));
            ApplySignal(SalesSignal.PainPointMentioned);
        }

        var gatheredQualificationInfo = false;
        if (update.Urgency is { } urgency && urgency != SignalLevel.Unknown)
        {
            Context.Urgency = urgency;
            gatheredQualificationInfo = true;
        }

        if (update.BudgetInterest is { } budgetInterest && budgetInterest != SignalLevel.Unknown)
        {
            Context.BudgetInterest = budgetInterest;
            gatheredQualificationInfo = true;
        }

        if (update.PainSeverity is { } painSeverity && painSeverity != SignalLevel.Unknown)
        {
            Context.PainSeverity = painSeverity;
        }

        if (gatheredQualificationInfo)
        {
            ApplySignal(SalesSignal.QualificationInfoGathered);
        }

        if (update.SolutionInterest is { } solutionInterest && solutionInterest != SignalLevel.Unknown)
        {
            Context.SolutionInterest = solutionInterest;
            events.Add(new InterestDetected(solutionInterest));
            if (solutionInterest is SignalLevel.Medium or SignalLevel.High)
            {
                ApplySignal(SalesSignal.InterestShown);
            }
        }

        if (update.NewObjection is { Length: > 0 } objection && Context.AddObjection(objection))
        {
            events.Add(new ObjectionDetected(objection));
        }

        if (update.NewRequestedInformation is { Length: > 0 } requestedInfo)
        {
            Context.AddRequestedInformation(requestedInfo);
        }

        if (update.AppointmentIntent is true)
        {
            Context.AppointmentIntent = true;
            events.Add(new AppointmentRequested(update.AppointmentPreference));
            ApplySignal(SalesSignal.AppointmentAccepted);
        }

        if (update.AppointmentPreference is { Length: > 0 } preference)
        {
            Context.AppointmentPreference = preference;
            ApplySignal(SalesSignal.AppointmentConfirmed);
        }

        if (update.DoNotCall is true)
        {
            Context.DoNotCall = true;
            events.Add(new DoNotCallRequested());
            ApplySignal(SalesSignal.DoNotCallRequested);
        }

        if (update.Rejected is true)
        {
            ApplySignal(SalesSignal.ExplicitRejection);
        }

        Context.LeadScore = LeadQualificationCalculator.Calculate(Context);

        if (events.Count > 0)
        {
            events.Add(new LeadInformationUpdated(Context.LeadScore));
        }

        return events;

        void ApplySignal(SalesSignal signal)
        {
            var before = Context.CurrentState;
            var after = SalesStateMachine.Transition(before, signal);
            if (after != before)
            {
                Context.CurrentState = after;
                events.Add(new SalesStateChanged(before, after));
            }
        }
    }
}

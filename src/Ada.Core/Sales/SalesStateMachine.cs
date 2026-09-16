namespace Ada.Core.Sales;

/// <summary>
/// Deterministic, provider-independent sales conversation state machine.
///
/// The conversation is not a rigid script: a signal only ever moves the state <em>forward</em>
/// (or to <see cref="SalesState.End"/>), and applying it jumps straight to its target stage
/// regardless of the current stage. That is what lets Ada skip ahead — e.g. a prospect who
/// states their pain immediately jumps from <see cref="SalesState.Intro"/> straight to
/// <see cref="SalesState.PainFound"/> without forcing discovery questions the prospect already
/// answered. <see cref="SalesSignal.ExplicitRejection"/> and
/// <see cref="SalesSignal.DoNotCallRequested"/> always win and end the conversation immediately,
/// from any stage.
/// </summary>
public static class SalesStateMachine
{
    private static readonly Dictionary<SalesState, int> Rank = new()
    {
        [SalesState.Intro] = 0,
        [SalesState.Permission] = 1,
        [SalesState.DecisionMaker] = 2,
        [SalesState.Discovery] = 3,
        [SalesState.PainFound] = 4,
        [SalesState.Qualification] = 5,
        [SalesState.Interest] = 6,
        [SalesState.Appointment] = 7,
        [SalesState.Booked] = 8,
        [SalesState.End] = 9,
    };

    public static SalesState Transition(SalesState current, SalesSignal signal)
    {
        // These always win, from any stage, and never require the usual forward-only check.
        if (signal is SalesSignal.ExplicitRejection or SalesSignal.DoNotCallRequested)
        {
            return SalesState.End;
        }

        if (current == SalesState.End)
        {
            // A conversation that has ended does not restart itself from further signals.
            return SalesState.End;
        }

        var target = signal switch
        {
            SalesSignal.IntroductionDelivered => SalesState.Permission,
            SalesSignal.PermissionGranted => SalesState.DecisionMaker,
            SalesSignal.PermissionDenied => SalesState.End,
            SalesSignal.ConfirmedDecisionMaker => SalesState.Discovery,
            SalesSignal.NotDecisionMaker => SalesState.DecisionMaker,
            SalesSignal.PainPointMentioned => SalesState.PainFound,
            SalesSignal.QualificationInfoGathered => SalesState.Qualification,
            SalesSignal.InterestShown => SalesState.Interest,
            SalesSignal.AppointmentAccepted => SalesState.Appointment,
            SalesSignal.AppointmentConfirmed => SalesState.Booked,
            _ => current,
        };

        // Forward-only: never move backward, but do allow jumping straight past intermediate
        // stages (e.g. Intro -> PainFound) when the prospect gets there on their own.
        return Rank[target] > Rank[current] ? target : current;
    }
}

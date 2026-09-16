namespace Ada.Core.Sales;

/// <summary>
/// A discrete trigger that can move the sales conversation forward. Signals are derived from
/// structured information reported during the conversation (see <see cref="SalesContextUpdate"/>),
/// never from raw natural language directly — that keeps <see cref="SalesStateMachine"/> a pure,
/// deterministic function that is easy to unit test.
/// </summary>
public enum SalesSignal
{
    IntroductionDelivered,
    PermissionGranted,
    PermissionDenied,
    ConfirmedDecisionMaker,
    NotDecisionMaker,
    PainPointMentioned,
    QualificationInfoGathered,
    InterestShown,
    AppointmentAccepted,
    AppointmentConfirmed,
    ExplicitRejection,
    DoNotCallRequested,
}

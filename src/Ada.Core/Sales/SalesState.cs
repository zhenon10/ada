namespace Ada.Core.Sales;

/// <summary>
/// Stage of a sales conversation. Ordered roughly by natural progression, but the state
/// machine allows moving forward out of order (skipping stages) — see <see cref="SalesStateMachine"/>.
/// </summary>
public enum SalesState
{
    Intro,
    Permission,
    DecisionMaker,
    Discovery,
    PainFound,
    Qualification,
    Interest,
    Appointment,
    Booked,
    End,
}

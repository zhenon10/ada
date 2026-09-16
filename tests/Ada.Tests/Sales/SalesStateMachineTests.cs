using Ada.Core.Sales;

namespace Ada.Tests.Sales;

public class SalesStateMachineTests
{
    [Fact]
    public void Intro_IntroductionDelivered_MovesToPermission()
    {
        var result = SalesStateMachine.Transition(SalesState.Intro, SalesSignal.IntroductionDelivered);

        Assert.Equal(SalesState.Permission, result);
    }

    [Fact]
    public void Permission_PermissionDenied_MovesToEnd()
    {
        var result = SalesStateMachine.Transition(SalesState.Permission, SalesSignal.PermissionDenied);

        Assert.Equal(SalesState.End, result);
    }

    [Fact]
    public void Permission_PermissionGranted_MovesToDecisionMaker()
    {
        var result = SalesStateMachine.Transition(SalesState.Permission, SalesSignal.PermissionGranted);

        Assert.Equal(SalesState.DecisionMaker, result);
    }

    [Fact]
    public void DecisionMaker_ConfirmedDecisionMaker_MovesToDiscovery()
    {
        var result = SalesStateMachine.Transition(SalesState.DecisionMaker, SalesSignal.ConfirmedDecisionMaker);

        Assert.Equal(SalesState.Discovery, result);
    }

    [Fact]
    public void Discovery_PainPointMentioned_MovesToPainFound()
    {
        var result = SalesStateMachine.Transition(SalesState.Discovery, SalesSignal.PainPointMentioned);

        Assert.Equal(SalesState.PainFound, result);
    }

    [Fact]
    public void PainFound_QualificationInfoGathered_MovesToQualification()
    {
        var result = SalesStateMachine.Transition(SalesState.PainFound, SalesSignal.QualificationInfoGathered);

        Assert.Equal(SalesState.Qualification, result);
    }

    [Fact]
    public void Qualification_InterestShown_MovesToInterest()
    {
        var result = SalesStateMachine.Transition(SalesState.Qualification, SalesSignal.InterestShown);

        Assert.Equal(SalesState.Interest, result);
    }

    [Fact]
    public void Interest_AppointmentAccepted_MovesToAppointment()
    {
        var result = SalesStateMachine.Transition(SalesState.Interest, SalesSignal.AppointmentAccepted);

        Assert.Equal(SalesState.Appointment, result);
    }

    [Fact]
    public void Appointment_AppointmentConfirmed_MovesToBooked()
    {
        var result = SalesStateMachine.Transition(SalesState.Appointment, SalesSignal.AppointmentConfirmed);

        Assert.Equal(SalesState.Booked, result);
    }

    [Theory]
    [InlineData(SalesState.Intro)]
    [InlineData(SalesState.Permission)]
    [InlineData(SalesState.DecisionMaker)]
    [InlineData(SalesState.Discovery)]
    [InlineData(SalesState.PainFound)]
    [InlineData(SalesState.Qualification)]
    [InlineData(SalesState.Interest)]
    [InlineData(SalesState.Appointment)]
    public void ExplicitRejection_MovesToEnd_FromAnyState(SalesState current)
    {
        var result = SalesStateMachine.Transition(current, SalesSignal.ExplicitRejection);

        Assert.Equal(SalesState.End, result);
    }

    [Theory]
    [InlineData(SalesState.Intro)]
    [InlineData(SalesState.Discovery)]
    [InlineData(SalesState.PainFound)]
    [InlineData(SalesState.Qualification)]
    [InlineData(SalesState.Interest)]
    public void DoNotCallRequested_MovesToEnd_FromAnyState(SalesState current)
    {
        var result = SalesStateMachine.Transition(current, SalesSignal.DoNotCallRequested);

        Assert.Equal(SalesState.End, result);
    }

    [Fact]
    public void End_IsTerminal_FurtherSignalsDoNotMoveOutOfIt()
    {
        var result = SalesStateMachine.Transition(SalesState.End, SalesSignal.IntroductionDelivered);

        Assert.Equal(SalesState.End, result);
    }

    [Fact]
    public void PainPointMentioned_FromIntro_SkipsStraightToPainFound()
    {
        // A prospect who states their problem immediately shouldn't be forced through
        // Permission/DecisionMaker/Discovery first.
        var result = SalesStateMachine.Transition(SalesState.Intro, SalesSignal.PainPointMentioned);

        Assert.Equal(SalesState.PainFound, result);
    }

    [Fact]
    public void AppointmentAccepted_FromPermission_SkipsStraightToAppointment()
    {
        // A prospect who asks for a demo immediately should move straight toward scheduling.
        var result = SalesStateMachine.Transition(SalesState.Permission, SalesSignal.AppointmentAccepted);

        Assert.Equal(SalesState.Appointment, result);
    }

    [Fact]
    public void Signals_NeverMoveTheStateBackward()
    {
        var result = SalesStateMachine.Transition(SalesState.Qualification, SalesSignal.PainPointMentioned);

        Assert.Equal(SalesState.Qualification, result);
    }

    [Fact]
    public void NotDecisionMaker_FromDecisionMaker_StaysAtDecisionMaker()
    {
        var result = SalesStateMachine.Transition(SalesState.DecisionMaker, SalesSignal.NotDecisionMaker);

        Assert.Equal(SalesState.DecisionMaker, result);
    }
}

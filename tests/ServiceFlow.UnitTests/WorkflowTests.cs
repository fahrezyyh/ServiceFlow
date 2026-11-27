using ServiceFlow.Domain;
using Xunit;

namespace ServiceFlow.UnitTests;

public sealed class WorkflowTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TicketStartsOpenWithUniqueNumberAndClassifiedPriority()
    {
        var ticket = Create();
        Assert.NotEqual(ticket.Number, Create().Number);
        Assert.StartsWith("TKT-", ticket.Number);
        Assert.Equal(TicketStatus.Open, ticket.Status);
        Assert.Equal(Priority.P1, ticket.Priority);
        Assert.Equal(Start, ticket.CreatedAt);
    }

    [Theory]
    [InlineData(Severity.High, Severity.High, Priority.P1)]
    [InlineData(Severity.High, Severity.Medium, Priority.P2)]
    [InlineData(Severity.High, Severity.Low, Priority.P3)]
    [InlineData(Severity.Medium, Severity.Low, Priority.P3)]
    [InlineData(Severity.Low, Severity.Low, Priority.P4)]
    public void PriorityUsesImpactAndUrgency(Severity impact, Severity urgency, Priority expected) =>
        Assert.Equal(expected, TicketRules.Classify(impact, urgency));

    [Fact]
    public void TicketEnforcesTransitionsAndReopenStartsNewCycle()
    {
        var ticket = Create();
        Assert.Throws<RuleViolation>(() => ticket.Move(TicketStatus.Closed, Start, null));
        Assert.Throws<RuleViolation>(() => ticket.Move(TicketStatus.Assigned, Start, null));
        ticket.EngineerId = "engineer";
        ticket.Move(TicketStatus.Assigned, Start, null);
        ticket.Move(TicketStatus.InProgress, Start, null);
        Assert.Throws<RuleViolation>(() => ticket.Move(TicketStatus.Resolved, Start, " "));
        ticket.Move(TicketStatus.Resolved, Start, "Service checked");
        ticket.Move(TicketStatus.InProgress, Start, null);
        Assert.Null(ticket.ResolvedAt);
        Assert.Equal(2, ticket.SlaCycle);
    }

    [Fact]
    public void DeadlinesKeepPolicySnapshotAndFinishAtBoundary()
    {
        var p = new SlaPolicy { Priority = Priority.P1, ResponseMinutes = 15, ResolutionMinutes = 240, WarningPercent = 80 };
        var sla = TicketSla.Apply(Create(), p, Start);
        p.ResponseMinutes = 100;
        Assert.Equal(Start.AddMinutes(15), sla.Deadline(true, Start));
        Assert.Equal(Start.AddHours(4), sla.Deadline(false, Start));
        sla.Respond(Start.AddMinutes(15));
        Assert.Equal(SlaStatus.Achieved, sla.Status(true, Start.AddDays(5)));
    }

    [Fact]
    public void PauseAndResumeShiftOnlyUnfinishedTargets()
    {
        var sla = Sla();
        sla.Respond(Start.AddMinutes(5));
        sla.Pause(Start.AddMinutes(7));
        Assert.Equal(SlaStatus.Paused, sla.Status(false, Start.AddMinutes(17)));
        sla.Resume(Start.AddMinutes(17));
        sla.Resolve(Start.AddMinutes(20));
        Assert.Equal(TimeSpan.FromMinutes(5).Ticks, sla.ResponseTicks);
        Assert.Equal(TimeSpan.FromMinutes(10).Ticks, sla.ResolutionTicks);
        Assert.Equal(Start.AddMinutes(15), sla.Deadline(true, Start.AddDays(1)));
        Assert.Equal(Start.AddMinutes(250), sla.Deadline(false, Start.AddDays(1)));
    }

    [Theory]
    [InlineData(11, SlaStatus.WithinSla)]
    [InlineData(12, SlaStatus.Warning)]
    [InlineData(15, SlaStatus.Warning)]
    [InlineData(16, SlaStatus.Breached)]
    public void DeterminesSlaWarningAndBreach(int minutes, SlaStatus expected) =>
        Assert.Equal(expected, Sla().Status(true, Start.AddMinutes(minutes)));

    [Theory]
    [InlineData(ChangeStatus.Draft, ChangeStatus.Approved, false)]
    [InlineData(ChangeStatus.UnderReview, ChangeStatus.Approved, true)]
    [InlineData(ChangeStatus.UnderReview, ChangeStatus.Rejected, true)]
    [InlineData(ChangeStatus.Failed, ChangeStatus.RolledBack, true)]
    [InlineData(ChangeStatus.Rejected, ChangeStatus.Scheduled, false)]
    public void ChangeTransitions(ChangeStatus from, ChangeStatus to, bool expected) =>
        Assert.Equal(expected, ChangeRules.Allows(from, to));

    [Fact]
    public void OnlyIndependentDesignatedApproverCanDecide()
    {
        Assert.Throws<UnauthorizedAccessException>(() => ChangeRules.AuthorizeDecision("a", "a", "a", true));
        Assert.Throws<UnauthorizedAccessException>(() => ChangeRules.AuthorizeDecision("b", "a", "c", true));
        Assert.Throws<UnauthorizedAccessException>(() => ChangeRules.AuthorizeDecision("b", "a", "b", false));
        ChangeRules.AuthorizeDecision("b", "a", "b", true);
    }

    private static Ticket Create() => Ticket.Create("Service unavailable", "Synthetic incident", TicketType.Incident,
        Guid.NewGuid(), Severity.High, Severity.High, "requester", Start);
    private static TicketSla Sla() => TicketSla.Apply(Create(), new()
    {
        Priority = Priority.P1, ResponseMinutes = 15, ResolutionMinutes = 240, WarningPercent = 80
    }, Start);
}

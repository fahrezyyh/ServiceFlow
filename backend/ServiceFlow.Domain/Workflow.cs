namespace ServiceFlow.Domain;

public enum TicketType { Incident, ServiceRequest, Problem, InformationRequest }
public enum Priority { P1, P2, P3, P4 }
public enum Severity { Low, Medium, High }
public enum TicketStatus { Open, Assigned, InProgress, Pending, Resolved, Closed, Cancelled }
public enum SlaStatus { WithinSla, Warning, Breached, Achieved, Paused }
public enum ChangeType { Standard, Normal, Emergency }
public enum ChangeStatus { Draft, Submitted, UnderReview, Approved, Rejected, Scheduled, InProgress, Implemented, Validation, Closed, Failed, RolledBack, Cancelled }

public sealed class RuleViolation(string message) : Exception(message);

public static class Roles
{
    public const string Administrator = "Administrator";
    public const string Requester = "Requester";
    public const string Engineer = "Support Engineer";
    public const string Approver = "Approver";
    public const string Manager = "Service Manager";
    public const string Operations = Administrator + "," + Engineer + "," + Manager;
    public const string Management = Administrator + "," + Manager;
    public static readonly string[] All = [Administrator, Requester, Engineer, Approver, Manager];
}

public static class TicketRules
{
    public static Priority Classify(Severity impact, Severity urgency) => ((int)impact + (int)urgency) switch
    {
        4 => Priority.P1, 3 => Priority.P2, 1 or 2 => Priority.P3, _ => Priority.P4
    };

    public static bool Allows(TicketStatus from, TicketStatus to) => (from, to) switch
    {
        (TicketStatus.Open, TicketStatus.Assigned or TicketStatus.Cancelled) => true,
        (TicketStatus.Assigned, TicketStatus.InProgress or TicketStatus.Cancelled) => true,
        (TicketStatus.InProgress, TicketStatus.Pending or TicketStatus.Resolved or TicketStatus.Cancelled) => true,
        (TicketStatus.Pending, TicketStatus.InProgress or TicketStatus.Cancelled) => true,
        (TicketStatus.Resolved, TicketStatus.Closed or TicketStatus.InProgress) => true,
        _ => false
    };
}

public static class ChangeRules
{
    public static bool Allows(ChangeStatus from, ChangeStatus to) => (from, to) switch
    {
        (ChangeStatus.Draft, ChangeStatus.Submitted or ChangeStatus.Cancelled) => true,
        (ChangeStatus.Submitted, ChangeStatus.UnderReview or ChangeStatus.Cancelled) => true,
        (ChangeStatus.UnderReview, ChangeStatus.Approved or ChangeStatus.Rejected or ChangeStatus.Cancelled) => true,
        (ChangeStatus.Approved, ChangeStatus.Scheduled or ChangeStatus.Cancelled) => true,
        (ChangeStatus.Scheduled, ChangeStatus.InProgress or ChangeStatus.Cancelled) => true,
        (ChangeStatus.InProgress, ChangeStatus.Implemented or ChangeStatus.Failed) => true,
        (ChangeStatus.Implemented, ChangeStatus.Validation or ChangeStatus.Failed) => true,
        (ChangeStatus.Validation, ChangeStatus.Closed or ChangeStatus.Failed) => true,
        (ChangeStatus.Failed, ChangeStatus.RolledBack) => true,
        (ChangeStatus.RolledBack, ChangeStatus.Closed) => true,
        _ => false
    };

    public static void AuthorizeDecision(string actor, string requester, string? assigned, bool canApprove)
    {
        if (!canApprove || actor == requester || actor != assigned)
            throw new UnauthorizedAccessException("Only the designated approver may decide and self-approval is forbidden.");
    }
}

public sealed class Ticket
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required string Subject { get; set; }
    public required string Description { get; set; }
    public TicketType Type { get; set; }
    public Guid CategoryId { get; set; }
    public Priority Priority { get; set; }
    public Severity Impact { get; set; }
    public Severity Urgency { get; set; }
    public required string RequesterId { get; init; }
    public string? EngineerId { get; set; }
    public Guid? SupportGroupId { get; set; }
    public TicketStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? FirstResponseAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? ResolutionNotes { get; set; }
    public int SlaCycle { get; set; } = 1;
    public byte[] Version { get; set; } = [];

    public static Ticket Create(string subject, string description, TicketType type, Guid category,
        Severity impact, Severity urgency, string requester, DateTimeOffset now) => new()
    {
        Number = "TKT-" + Guid.NewGuid().ToString("N").ToUpperInvariant(), Subject = subject.Trim(),
        Description = description.Trim(), Type = type, CategoryId = category, Impact = impact, Urgency = urgency,
        Priority = TicketRules.Classify(impact, urgency), RequesterId = requester, CreatedAt = now
    };

    public void Move(TicketStatus next, DateTimeOffset now, string? notes)
    {
        if (!TicketRules.Allows(Status, next)) throw new RuleViolation($"Cannot move from {Status} to {next}.");
        if (next == TicketStatus.Assigned && EngineerId is null) throw new RuleViolation("Assign an engineer first.");
        if (next == TicketStatus.Resolved)
        {
            if (string.IsNullOrWhiteSpace(notes)) throw new RuleViolation("Resolution notes are required.");
            ResolvedAt = now;
            ResolutionNotes = notes.Trim();
        }
        if (Status == TicketStatus.Resolved && next == TicketStatus.InProgress)
        {
            ResolvedAt = null;
            ResolutionNotes = null;
            FirstResponseAt = null;
            SlaCycle++;
        }
        if (next is TicketStatus.Closed or TicketStatus.Cancelled) ClosedAt = now;
        Status = next;
    }
}

public sealed class SlaPolicy
{
    public Priority Priority { get; init; }
    public int ResponseMinutes { get; set; }
    public int ResolutionMinutes { get; set; }
    public int WarningPercent { get; set; }
    public byte[] Version { get; set; } = [];
}

public sealed class TicketSla
{
    public Guid TicketId { get; init; }
    public int Cycle { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public Priority AppliedPriority { get; init; }
    public int ResponseMinutes { get; init; }
    public int ResolutionMinutes { get; init; }
    public int WarningPercent { get; init; }
    public long PausedTicks { get; set; }
    public DateTimeOffset? PausedAt { get; set; }
    public DateTimeOffset? ResponseAt { get; set; }
    public DateTimeOffset? ResolutionAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public long? ResponseTicks { get; set; }
    public long? ResolutionTicks { get; set; }
    public DateTimeOffset? ResponseDeadlineAtCompletion { get; set; }
    public DateTimeOffset? ResolutionDeadlineAtCompletion { get; set; }
    public byte[] Version { get; set; } = [];

    public static TicketSla Apply(Ticket ticket, SlaPolicy policy, DateTimeOffset now) => new()
    {
        TicketId = ticket.Id, Cycle = ticket.SlaCycle, StartedAt = now, AppliedPriority = policy.Priority,
        ResponseMinutes = policy.ResponseMinutes, ResolutionMinutes = policy.ResolutionMinutes, WarningPercent = policy.WarningPercent
    };

    public TimeSpan PauseDuration(DateTimeOffset now) =>
        TimeSpan.FromTicks(PausedTicks) + (PausedAt is { } start && now > start ? now - start : TimeSpan.Zero);

    public DateTimeOffset Deadline(bool response, DateTimeOffset now) =>
        (response ? ResponseDeadlineAtCompletion : ResolutionDeadlineAtCompletion)
        ?? StartedAt.AddMinutes(response ? ResponseMinutes : ResolutionMinutes).Add(PauseDuration(CancelledAt ?? now));

    public void Pause(DateTimeOffset now) => PausedAt ??= now;
    public void Resume(DateTimeOffset now)
    {
        PausedTicks = PauseDuration(now).Ticks;
        PausedAt = null;
    }

    public void Respond(DateTimeOffset now)
    {
        if (ResponseAt is not null) return;
        ResponseDeadlineAtCompletion = Deadline(true, now);
        ResponseTicks = Elapsed(now).Ticks;
        ResponseAt = now;
    }

    public void Resolve(DateTimeOffset now)
    {
        Respond(now);
        ResolutionDeadlineAtCompletion = Deadline(false, now);
        ResolutionTicks = Elapsed(now).Ticks;
        ResolutionAt = now;
    }

    public TimeSpan Elapsed(DateTimeOffset now)
    {
        var at = CancelledAt ?? now;
        return at - StartedAt - PauseDuration(at);
    }

    public SlaStatus Status(bool response, DateTimeOffset now)
    {
        var actual = response ? ResponseTicks : ResolutionTicks;
        var target = TimeSpan.FromMinutes(response ? ResponseMinutes : ResolutionMinutes).Ticks;
        if (actual is { } ticks) return ticks > target ? SlaStatus.Breached : SlaStatus.Achieved;
        var elapsed = Elapsed(now).Ticks;
        if (elapsed > target) return SlaStatus.Breached;
        if (PausedAt is not null) return SlaStatus.Paused;
        return elapsed >= target * WarningPercent / 100 ? SlaStatus.Warning : SlaStatus.WithinSla;
    }
}

public sealed class ChangeRequest
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string RequesterId { get; init; }
    public Guid ServiceId { get; set; }
    public ChangeType Type { get; set; }
    public Severity Risk { get; set; }
    public required string BusinessImpact { get; set; }
    public required string TechnicalImpact { get; set; }
    public required string ImplementationPlan { get; set; }
    public required string RollbackPlan { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? PlannedStart { get; set; }
    public DateTimeOffset? PlannedEnd { get; set; }
    public string? EngineerId { get; set; }
    public string? ApproverId { get; set; }
    public string? ImplementationResult { get; set; }
    public string? FailureReason { get; set; }
    public string? RollbackResult { get; set; }
    public string? ValidationResult { get; set; }
    public ChangeStatus Status { get; set; }
    public byte[] Version { get; set; } = [];
}

public sealed record SupportGroup(Guid Id, string Name);
public sealed record Service(Guid Id, string Name);
public sealed record TicketCategory(Guid Id, string Name);
public sealed record TicketComment(Guid Id, Guid TicketId, string ActorId, string Text, DateTimeOffset At);
public sealed record TicketStatusHistory(Guid Id, Guid TicketId, string ActorId, TicketStatus? Previous, TicketStatus Status, DateTimeOffset At);
public sealed record ChangeStatusHistory(Guid Id, Guid ChangeRequestId, string ActorId, ChangeStatus? Previous, ChangeStatus Status, DateTimeOffset At);
public sealed record ChangeApproval(Guid Id, Guid ChangeRequestId, string ActorId, bool Approved, string Notes, DateTimeOffset At);
public sealed record SlaEvent(Guid TicketId, int Cycle, string Target, SlaStatus Status, DateTimeOffset At);
public sealed record AuditLog(Guid Id, string? ActorId, string Action, string EntityType, string EntityId,
    string? PreviousValue, string? NewValue, DateTimeOffset At, string Description);

public sealed class Notification
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string RecipientId { get; init; }
    public required string EventKey { get; init; }
    public required string Message { get; init; }
    public required string EntityType { get; init; }
    public required string EntityId { get; init; }
    public DateTimeOffset At { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
}

using System.ComponentModel.DataAnnotations;
using ServiceFlow.Domain;

namespace ServiceFlow.Application;

public interface IStore
{
    IQueryable<T> Query<T>() where T : class;
    Task<T?> Single<T>(IQueryable<T> query) where T : class;
    Task<T[]> List<T>(IQueryable<T> query);
    Task<int> Count<T>(IQueryable<T> query);
    void Add<T>(T item) where T : class;
    Task Save();
}

public sealed record Actor(string Id, bool Admin, bool Manager, bool Engineer, bool Approver)
{
    public bool Manages => Admin || Manager;
    public bool Operates => Manages || Engineer;
}
public sealed class MissingResource : Exception;
public sealed record Page<T>(T[] Items, int Total, int PageNumber, int PageSize);
public sealed record TicketInput(
    [Required, StringLength(180)] string Subject, [Required, StringLength(8000)] string Description,
    [EnumDataType(typeof(TicketType))] TicketType Type, Guid CategoryId,
    [EnumDataType(typeof(Severity))] Severity Impact, [EnumDataType(typeof(Severity))] Severity Urgency);
public sealed record Assignment([Required, StringLength(450)] string EngineerId, Guid SupportGroupId);
public sealed record TicketMove([EnumDataType(typeof(TicketStatus))] TicketStatus Status, [StringLength(4000)] string? Notes);
public sealed record PriorityInput([EnumDataType(typeof(Priority))] Priority Priority);
public sealed record CommentInput([Required, StringLength(4000)] string Text);
public sealed record PolicyInput([Range(1, 525600)] int ResponseMinutes, [Range(1, 525600)] int ResolutionMinutes,
    [Range(1, 100)] int WarningPercent);
public sealed record TicketView(Guid Id, string Number, string Subject, string Description, TicketType Type,
    Guid CategoryId, Priority Priority, Severity Impact, Severity Urgency, string RequesterId, string? EngineerId,
    Guid? SupportGroupId, TicketStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? FirstResponseAt,
    DateTimeOffset? ResolvedAt, DateTimeOffset? ClosedAt, string? ResolutionNotes);
public sealed record PolicyView(Priority Priority, int ResponseMinutes, int ResolutionMinutes, int WarningPercent);
public sealed record SlaTarget(DateTimeOffset Deadline, double? ActualMinutes, double? RemainingMinutes, SlaStatus Status);
public sealed record SlaView(int Cycle, Priority AppliedPriority, DateTimeOffset StartedAt, SlaTarget Response, SlaTarget Resolution);
public sealed record SlaMonitorRow(TicketView Ticket, SlaView Sla);
public sealed record NotificationView(Guid Id, string Message, string EntityType, string EntityId, DateTimeOffset At, DateTimeOffset? ReadAt);
public sealed record TicketDetail(TicketView Ticket, SlaView Sla, TicketComment[] Comments, TicketStatusHistory[] History, AuditLog[] Activity);
public sealed record ChangeInput(
    [Required, StringLength(180)] string Title, [Required, StringLength(8000)] string Description, Guid ServiceId,
    [EnumDataType(typeof(ChangeType))] ChangeType Type, [EnumDataType(typeof(Severity))] Severity Risk,
    [Required, StringLength(4000)] string BusinessImpact, [Required, StringLength(4000)] string TechnicalImpact,
    [Required, StringLength(4000)] string ImplementationPlan, [Required, StringLength(4000)] string RollbackPlan);
public sealed record ChangeMove(
    [EnumDataType(typeof(ChangeStatus))] ChangeStatus Status, [StringLength(4000)] string? Notes,
    [StringLength(450)] string? ApproverId, [StringLength(450)] string? EngineerId,
    DateTimeOffset? PlannedStart, DateTimeOffset? PlannedEnd);
public sealed record RiskAssessment([EnumDataType(typeof(Severity))] Severity Risk,
    [Required, StringLength(4000)] string BusinessImpact, [Required, StringLength(4000)] string TechnicalImpact);
public sealed record ChangeView(Guid Id, string Number, string Title, string Description, string RequesterId,
    Guid ServiceId, ChangeType Type, Severity Risk, string BusinessImpact, string TechnicalImpact,
    string ImplementationPlan, string RollbackPlan, DateTimeOffset CreatedAt, DateTimeOffset? PlannedStart,
    DateTimeOffset? PlannedEnd, string? EngineerId, string? ApproverId, ChangeStatus Status,
    string? ImplementationResult, string? FailureReason, string? RollbackResult, string? ValidationResult);
public sealed record ChangeDetail(ChangeView Change, ChangeApproval[] Approvals, ChangeStatusHistory[] History, AuditLog[] Activity);
public sealed record Person(string Id, string Email, string DisplayName, bool Active, string[] Roles);
public interface IPeople
{
    Task<bool> ActiveInRole(string id, string role);
    Task<Person[]> Directory();
}
public sealed record DashboardFilter(DateTimeOffset? From, DateTimeOffset? To, Priority? Priority, Guid? CategoryId, string? EngineerId);
public sealed record Trend(DateOnly Date, int Count);
public sealed record Workload(string EngineerId, int Count);
public sealed record Dashboard(int TotalTickets, int OpenTickets, int InProgressTickets, int ResolvedTickets, int ClosedTickets,
    int CriticalIncidents, double? SlaAchievementPercent, int SlaBreaches, double? AverageResponseMinutes,
    double? AverageResolutionMinutes, int PendingChanges, int ApprovedChanges, int UpcomingChanges,
    Dictionary<TicketStatus, int> TicketStatuses, Dictionary<ChangeStatus, int> ChangeStatuses,
    Dictionary<SlaStatus, int> SlaPerformance, Trend[] TicketTrend, Workload[] EngineerWorkload);

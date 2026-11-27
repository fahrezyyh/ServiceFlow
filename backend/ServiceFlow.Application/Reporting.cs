using ServiceFlow.Domain;

namespace ServiceFlow.Application;

public sealed partial class Operations
{
    public async Task<Dashboard> Report(Actor actor, DashboardFilter filter)
    {
        if (filter.To <= filter.From) throw new RuleViolation("The end date must be after the start date.");
        var tickets = VisibleTickets(actor);
        var changes = VisibleChanges(actor);
        if (filter.From is { } from)
        {
            tickets = tickets.Where(x => x.CreatedAt >= from);
            changes = changes.Where(x => x.CreatedAt >= from);
        }
        if (filter.To is { } to)
        {
            tickets = tickets.Where(x => x.CreatedAt < to);
            changes = changes.Where(x => x.CreatedAt < to);
        }
        if (filter.Priority is { } p) tickets = tickets.Where(x => x.Priority == p);
        if (filter.CategoryId is { } category) tickets = tickets.Where(x => x.CategoryId == category);
        if (filter.EngineerId is { } e)
        {
            tickets = tickets.Where(x => x.EngineerId == e);
            changes = changes.Where(x => x.EngineerId == e);
        }
        var rows = await store.List(tickets.Select(x => new { x.Id, x.Status, x.Type, x.Priority, x.CreatedAt, x.EngineerId }));
        var changeRows = await store.List(changes.Select(x => new { x.Status, x.PlannedStart }));
        var records = await store.List(from t in tickets join s in store.Query<TicketSla>() on t.Id equals s.TicketId select s);
        var now = Now;
        var completed = records.Where(s => s.ResolutionAt is not null).ToArray();
        var achieved = completed.Count(s => s.Status(true, now) == SlaStatus.Achieved && s.Status(false, now) == SlaStatus.Achieved);
        var ticketStatuses = rows.GroupBy(x => x.Status).ToDictionary(g => g.Key, g => g.Count());
        double? Average(IEnumerable<long?> values) => values.Select(v => v is { } ticks ? (double?)TimeSpan.FromTicks(ticks).TotalMinutes : null).Average();
        return new Dashboard(rows.Length, ticketStatuses.GetValueOrDefault(TicketStatus.Open), ticketStatuses.GetValueOrDefault(TicketStatus.InProgress),
            ticketStatuses.GetValueOrDefault(TicketStatus.Resolved), ticketStatuses.GetValueOrDefault(TicketStatus.Closed),
            rows.Count(x => x.Type == TicketType.Incident && x.Priority == Priority.P1),
            completed.Length == 0 ? null : 100d * achieved / completed.Length,
            records.Count(s => s.Status(true, now) == SlaStatus.Breached || s.Status(false, now) == SlaStatus.Breached),
            Average(records.Select(r => r.ResponseTicks)), Average(records.Select(r => r.ResolutionTicks)),
            changeRows.Count(c => c.Status is ChangeStatus.Submitted or ChangeStatus.UnderReview),
            changeRows.Count(c => c.Status == ChangeStatus.Approved),
            changeRows.Count(c => c.Status == ChangeStatus.Scheduled && c.PlannedStart >= now && c.PlannedStart < now.AddDays(7)),
            ticketStatuses, changeRows.GroupBy(x => x.Status).ToDictionary(g => g.Key, g => g.Count()),
            records.SelectMany(s => new[] { s.Status(true, now), s.Status(false, now) }).GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count()),
            rows.GroupBy(x => DateOnly.FromDateTime(x.CreatedAt.UtcDateTime)).OrderBy(g => g.Key).Select(g => new Trend(g.Key, g.Count())).ToArray(),
            rows.Where(x => x.EngineerId is not null && x.Status is TicketStatus.Assigned or TicketStatus.InProgress or TicketStatus.Pending)
                .GroupBy(x => x.EngineerId!).Select(g => new Workload(g.Key, g.Count())).OrderByDescending(x => x.Count).ToArray());
    }

    public Task<Page<AuditLog>> AuditLogs(int page, int size, string? type)
    {
        var query = store.Query<AuditLog>();
        if (!string.IsNullOrWhiteSpace(type)) query = query.Where(x => x.EntityType == type);
        return Paged(query.OrderByDescending(x => x.At).ThenBy(x => x.Id), page, size, x => x);
    }

    public Task<Page<NotificationView>> Notifications(Actor actor, int page, int size, bool unread)
    {
        var query = store.Query<Notification>().Where(x => x.RecipientId == actor.Id);
        if (unread) query = query.Where(x => x.ReadAt == null);
        return Paged(query.OrderByDescending(x => x.At).ThenBy(x => x.Id), page, size,
            x => new NotificationView(x.Id, x.Message, x.EntityType, x.EntityId, x.At, x.ReadAt));
    }

    public async Task ReadNotification(Actor actor, Guid id)
    {
        var n = await Find(store.Query<Notification>().Where(x => x.RecipientId == actor.Id && x.Id == id));
        n.ReadAt ??= Now;
        await store.Save();
    }
}

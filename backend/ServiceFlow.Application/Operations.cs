using ServiceFlow.Domain;

namespace ServiceFlow.Application;

public sealed partial class Operations(IStore store, IPeople people, TimeProvider clock)
{
    private DateTimeOffset Now => clock.GetUtcNow();

    private async Task<T> Find<T>(IQueryable<T> query) where T : class =>
        await store.Single(query) ?? throw new MissingResource();

    private async Task<Page<TResult>> Paged<T, TResult>(IQueryable<T> query, int page, int size, Func<T, TResult> map)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100) throw new RuleViolation("Invalid page or page size.");
        var count = await store.Count(query);
        var rows = await store.List(query.Skip((page - 1) * size).Take(size));
        return new(rows.Select(map).ToArray(), count, page, size);
    }

    public void Audit(string? actor, string action, string type, string id, string? previous, string? value, DateTimeOffset now)
        => store.Add(new AuditLog(Guid.NewGuid(), actor, action, type, id, previous, value, now, action));

    private void Notify(string recipient, string key, string message, string type, Guid id, DateTimeOffset now) =>
        store.Add(new Notification { RecipientId = recipient, EventKey = key, Message = message, EntityType = type, EntityId = id.ToString(), At = now });

    private Task<AuditLog[]> Activity(string type, Guid id)
    {
        var key = id.ToString();
        return store.List(store.Query<AuditLog>().Where(x => x.EntityType == type && x.EntityId == key)
            .OrderBy(x => x.At).ThenBy(x => x.Id));
    }

    private IQueryable<Ticket> VisibleTickets(Actor actor)
    {
        var query = store.Query<Ticket>();
        return actor.Manages ? query : query.Where(x => x.RequesterId == actor.Id || (actor.Engineer && x.EngineerId == actor.Id));
    }

    private Task<Ticket> TicketFor(Actor actor, Guid id) => Find(VisibleTickets(actor).Where(x => x.Id == id));

    private static TicketView View(Ticket t) => new(t.Id, t.Number, t.Subject, t.Description, t.Type, t.CategoryId, t.Priority,
        t.Impact, t.Urgency, t.RequesterId, t.EngineerId, t.SupportGroupId, t.Status, t.CreatedAt, t.FirstResponseAt, t.ResolvedAt, t.ClosedAt, t.ResolutionNotes);

    public Task<Page<TicketView>> Tickets(Actor actor, string? search, TicketType? type, Priority? priority,
        TicketStatus? status, Guid? category, string? engineer, string? sort, int page, int size)
    {
        var query = VisibleTickets(actor);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Subject.Contains(search) || x.Number.Contains(search));
        if (type is { } t) query = query.Where(x => x.Type == t);
        if (priority is { } p) query = query.Where(x => x.Priority == p);
        if (status is { } s) query = query.Where(x => x.Status == s);
        if (category is { } c) query = query.Where(x => x.CategoryId == c);
        if (engineer is { } e) query = query.Where(x => x.EngineerId == e);
        return Paged(sort switch
        {
            "oldest" => query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id),
            "priority" => query.OrderBy(x => x.Priority).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            _ => query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
        }, page, size, View);
    }

    public async Task<TicketDetail> TicketDetails(Actor actor, Guid id)
    {
        var ticket = await TicketFor(actor, id);
        return new(View(ticket), View(await CurrentSla(ticket), Now),
            await store.List(store.Query<TicketComment>().Where(x => x.TicketId == id).OrderBy(x => x.At)),
            await store.List(store.Query<TicketStatusHistory>().Where(x => x.TicketId == id).OrderBy(x => x.At)),
            await Activity("Ticket", id));
    }

    public async Task<TicketView> CreateTicket(Actor actor, TicketInput input)
    {
        await VerifyCategory(input.CategoryId);
        var now = Now;
        var t = Ticket.Create(input.Subject, input.Description, input.Type, input.CategoryId, input.Impact, input.Urgency, actor.Id, now);
        store.Add(t);
        store.Add(TicketSla.Apply(t, await Policy(t.Priority), now));
        History(t, actor.Id, null, now);
        Audit(actor.Id, "TicketCreated", "Ticket", t.Id.ToString(), null, t.Status.ToString(), now);
        await store.Save();
        return View(t);
    }

    public async Task<TicketView> EditTicket(Actor actor, Guid id, TicketInput input)
    {
        var t = await TicketFor(actor, id);
        Require(t.Status == TicketStatus.Open && (t.RequesterId == actor.Id || actor.Manages));
        await VerifyCategory(input.CategoryId);
        t.Subject = input.Subject.Trim();
        t.Description = input.Description.Trim();
        t.Type = input.Type;
        t.CategoryId = input.CategoryId;
        t.Impact = input.Impact;
        t.Urgency = input.Urgency;
        var previous = t.Priority;
        t.Priority = TicketRules.Classify(t.Impact, t.Urgency);
        var now = Now;
        Audit(actor.Id, "TicketEdited", "Ticket", id.ToString(), null, null, now);
        if (previous != t.Priority) Audit(actor.Id, "PriorityChanged", "Ticket", id.ToString(), previous.ToString(), t.Priority.ToString(), now);
        await store.Save();
        return View(t);
    }

    public async Task<TicketView> Assign(Actor actor, Guid id, Assignment input)
    {
        Require(actor.Manages);
        var t = await TicketFor(actor, id);
        if (t.Status is TicketStatus.Resolved or TicketStatus.Closed or TicketStatus.Cancelled)
            throw new RuleViolation("Only active tickets can be assigned.");
        if (!await people.ActiveInRole(input.EngineerId, Roles.Engineer)) throw new RuleViolation("Choose an active support engineer.");
        await Find(store.Query<SupportGroup>().Where(x => x.Id == input.SupportGroupId));
        if (t.EngineerId == input.EngineerId && t.SupportGroupId == input.SupportGroupId) return View(t);
        var now = Now;
        var previous = $"{t.EngineerId}/{t.SupportGroupId}";
        t.EngineerId = input.EngineerId;
        t.SupportGroupId = input.SupportGroupId;
        if (t.Status == TicketStatus.Open)
        {
            t.Move(TicketStatus.Assigned, now, null);
            History(t, actor.Id, TicketStatus.Open, now);
            Audit(actor.Id, "TicketStatusChanged", "Ticket", id.ToString(), "Open", "Assigned", now);
        }
        var eventId = Guid.NewGuid();
        Notify(input.EngineerId, $"assignment:{eventId}", $"Assigned to {t.Number}", "Ticket", t.Id, now);
        Audit(actor.Id, "TicketAssigned", "Ticket", id.ToString(), previous, $"{input.EngineerId}/{input.SupportGroupId}", now);
        await store.Save();
        return View(t);
    }

    public async Task<TicketView> ChangePriority(Actor actor, Guid id, Priority priority)
    {
        var t = await TicketFor(actor, id);
        Require(CanWork(actor, t));
        if (t.Status is TicketStatus.Closed or TicketStatus.Cancelled or TicketStatus.Resolved) throw new RuleViolation("Only active tickets can change priority.");
        if (priority == t.Priority) return View(t);
        Audit(actor.Id, "PriorityChanged", "Ticket", id.ToString(), t.Priority.ToString(), priority.ToString(), Now);
        t.Priority = priority;
        await store.Save();
        return View(t);
    }

    public async Task<TicketView> MoveTicket(Actor actor, Guid id, TicketMove input)
    {
        var t = await TicketFor(actor, id);
        Require(CanWork(actor, t) || (t.RequesterId == actor.Id &&
            (input.Status == TicketStatus.Closed || (input.Status == TicketStatus.Cancelled && t.Status == TicketStatus.Open)
                || (input.Status == TicketStatus.InProgress && t.Status == TicketStatus.Resolved))));
        if (input.Status == TicketStatus.Assigned) throw new RuleViolation("Use ticket assignment for this transition.");
        var now = Now;
        var previous = t.Status;
        var sla = await CurrentSla(t);
        await Evaluate(t, sla, now);
        t.Move(input.Status, now, input.Notes);
        if (previous == TicketStatus.Resolved && input.Status == TicketStatus.InProgress)
        {
            store.Add(TicketSla.Apply(t, await Policy(t.Priority), now));
        }
        else
        {
            if (previous == TicketStatus.Pending) sla.Resume(now);
            if (input.Status is TicketStatus.InProgress or TicketStatus.Resolved)
            {
                sla.Respond(now);
                t.FirstResponseAt ??= now;
            }
            if (input.Status == TicketStatus.Pending) sla.Pause(now);
            if (input.Status == TicketStatus.Resolved) sla.Resolve(now);
            if (input.Status == TicketStatus.Cancelled) sla.CancelledAt = now;
        }
        History(t, actor.Id, previous, now);
        Audit(actor.Id, "TicketStatusChanged", "Ticket", id.ToString(), previous.ToString(), t.Status.ToString(), now);
        await store.Save();
        return View(t);
    }

    public async Task<TicketComment> Comment(Actor actor, Guid id, string text)
    {
        var t = await TicketFor(actor, id);
        if (t.Status is TicketStatus.Closed or TicketStatus.Cancelled) throw new RuleViolation("This ticket is read-only.");
        var now = Now;
        var comment = new TicketComment(Guid.NewGuid(), id, actor.Id, text.Trim(), now);
        store.Add(comment);
        if (CanWork(actor, t) && actor.Id != t.RequesterId && t.FirstResponseAt is null)
        {
            var sla = await CurrentSla(t);
            await Evaluate(t, sla, now);
            sla.Respond(now);
            t.FirstResponseAt = now;
        }
        await store.Save();
        return comment;
    }

    private void History(Ticket t, string actor, TicketStatus? previous, DateTimeOffset now) =>
        store.Add(new TicketStatusHistory(Guid.NewGuid(), t.Id, actor, previous, t.Status, now));
    private static bool CanWork(Actor actor, Ticket t) => actor.Manages || (actor.Engineer && t.EngineerId == actor.Id);
    private static void Require(bool allowed) { if (!allowed) throw new UnauthorizedAccessException(); }
    private Task<TicketCategory> VerifyCategory(Guid id) => Find(store.Query<TicketCategory>().Where(x => x.Id == id));
    private Task<TicketSla> CurrentSla(Ticket ticket) =>
        Find(store.Query<TicketSla>().Where(x => x.TicketId == ticket.Id && x.Cycle == ticket.SlaCycle));
    private Task<SlaPolicy> Policy(Priority priority) => Find(store.Query<SlaPolicy>().Where(x => x.Priority == priority));
}

using ServiceFlow.Domain;

namespace ServiceFlow.Application;

public sealed partial class Operations
{
    public Task<TicketSla[]> SlaCycles(Guid id) =>
        store.List(store.Query<TicketSla>().Where(x => x.TicketId == id).OrderBy(x => x.Cycle));

    public async Task<SlaView[]> SlaHistory(Actor actor, Guid id)
    {
        await TicketFor(actor, id);
        var now = Now;
        return (await SlaCycles(id)).Select(x => View(x, now)).ToArray();
    }

    private static SlaView View(TicketSla sla, DateTimeOffset now)
    {
        SlaTarget Target(bool response)
        {
            var actual = response ? sla.ResponseTicks : sla.ResolutionTicks;
            var budget = response ? sla.ResponseMinutes : sla.ResolutionMinutes;
            return new(sla.Deadline(response, now), actual is { } ticks ? TimeSpan.FromTicks(ticks).TotalMinutes : null,
                actual is null && sla.CancelledAt is null ? budget - sla.Elapsed(now).TotalMinutes : null, sla.Status(response, now));
        }
        return new(sla.Cycle, sla.AppliedPriority, sla.StartedAt, Target(true), Target(false));
    }

    public async Task<PolicyView[]> Policies() =>
        (await store.List(store.Query<SlaPolicy>().OrderBy(x => x.Priority))).Select(View).ToArray();

    private static PolicyView View(SlaPolicy p) => new(p.Priority, p.ResponseMinutes, p.ResolutionMinutes, p.WarningPercent);

    public async Task<PolicyView> UpdatePolicy(Actor actor, Priority priority, PolicyInput input)
    {
        Require(actor.Manages);
        if (input.ResolutionMinutes < input.ResponseMinutes) throw new RuleViolation("Resolution must allow at least as much time as response.");
        var p = await Policy(priority);
        var old = $"{p.ResponseMinutes}/{p.ResolutionMinutes}/{p.WarningPercent}";
        p.ResponseMinutes = input.ResponseMinutes;
        p.ResolutionMinutes = input.ResolutionMinutes;
        p.WarningPercent = input.WarningPercent;
        Audit(actor.Id, "SlaPolicyUpdated", "SlaPolicy", priority.ToString(), old, $"{p.ResponseMinutes}/{p.ResolutionMinutes}/{p.WarningPercent}", Now);
        await store.Save();
        return View(p);
    }

    private IQueryable<Ticket> ActiveTickets() => store.Query<Ticket>().Where(t =>
        t.Status != TicketStatus.Closed && t.Status != TicketStatus.Cancelled && t.Status != TicketStatus.Resolved);

    public async Task<Page<SlaMonitorRow>> SlaMonitor(Actor actor, int page, int size)
    {
        Require(actor.Operates);
        var now = Now;
        var query = from ticket in VisibleTickets(actor)
                    join active in ActiveTickets() on ticket.Id equals active.Id
                    join sla in store.Query<TicketSla>() on new { TicketId = ticket.Id, Cycle = ticket.SlaCycle } equals new { sla.TicketId, sla.Cycle }
                    orderby ticket.CreatedAt, ticket.Id
                    select new { ticket, sla };
        return await Paged(query, page, size, x => new SlaMonitorRow(View(x.ticket), View(x.sla, now)));
    }

    private async Task Evaluate(Ticket ticket, TicketSla sla, DateTimeOffset now)
    {
        foreach (var response in new[] { true, false })
        {
            var status = sla.Status(response, now);
            if (status is not (SlaStatus.Warning or SlaStatus.Breached)) continue;
            var target = response ? "Response" : "Resolution";
            if (await store.Count(store.Query<SlaEvent>().Where(x => x.TicketId == ticket.Id && x.Cycle == sla.Cycle &&
                x.Target == target && x.Status == status)) > 0) continue;
            store.Add(new SlaEvent(ticket.Id, sla.Cycle, target, status, now));
            var key = $"sla:{ticket.Id}:{sla.Cycle}:{target}:{status}";
            var recipients = (await people.Directory()).Where(p => p.Active && p.Roles.Contains(Roles.Manager)).Select(p => p.Id)
                .Append(ticket.EngineerId ?? ticket.RequesterId).Distinct();
            foreach (var recipient in recipients)
                Notify(recipient, key, $"{ticket.Number} {target.ToLowerInvariant()} SLA {status.ToString().ToLowerInvariant()}", "Ticket", ticket.Id, now);
            Audit(null, "Sla" + status, "Ticket", ticket.Id.ToString(), null, target, now);
        }
    }

    public async Task<Guid[]> MonitoredIds() =>
        await store.List(ActiveTickets().OrderBy(x => x.Id).Select(x => x.Id));

    public async Task MonitorTicket(Guid id)
    {
        var t = (await store.List(ActiveTickets().Where(x => x.Id == id))).SingleOrDefault();
        if (t is null) return;
        await Evaluate(t, await CurrentSla(t), Now);
        await store.Save();
    }

    public async Task ScheduleReminders()
    {
        var now = Now;
        var horizon = now.AddDays(1);
        var changes = await store.List(store.Query<ChangeRequest>().Where(c => c.Status == ChangeStatus.Scheduled &&
            c.PlannedStart >= now && c.PlannedStart <= horizon));
        foreach (var c in changes)
        {
            var key = $"change-reminder:{c.Id}:{c.PlannedStart!.Value.UtcTicks}";
            foreach (var recipient in new[] { c.RequesterId, c.EngineerId! }.Distinct())
            {
                if (await store.Count(store.Query<Notification>().Where(n => n.RecipientId == recipient && n.EventKey == key)) == 0)
                    Notify(recipient, key, $"{c.Number} is scheduled within 24 hours", "ChangeRequest", c.Id, now);
            }
        }
        await store.Save();
    }

    private IQueryable<ChangeRequest> VisibleChanges(Actor actor)
    {
        var q = store.Query<ChangeRequest>();
        return actor.Manages ? q : q.Where(x => x.RequesterId == actor.Id ||
            (actor.Approver && x.ApproverId == actor.Id) || (actor.Engineer && x.EngineerId == actor.Id));
    }

    private static ChangeView View(ChangeRequest c) => new(c.Id, c.Number, c.Title, c.Description, c.RequesterId, c.ServiceId,
        c.Type, c.Risk, c.BusinessImpact, c.TechnicalImpact, c.ImplementationPlan, c.RollbackPlan, c.CreatedAt,
        c.PlannedStart, c.PlannedEnd, c.EngineerId, c.ApproverId, c.Status,
        c.ImplementationResult, c.FailureReason, c.RollbackResult, c.ValidationResult);

    public Task<Page<ChangeView>> Changes(Actor actor, string? search, ChangeStatus? status, bool approvals, int page, int size)
    {
        var query = VisibleChanges(actor);
        if (approvals) query = query.Where(x => x.Status == ChangeStatus.UnderReview && x.ApproverId == actor.Id);
        if (status is { } s) query = query.Where(x => x.Status == s);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Title.Contains(search) || x.Number.Contains(search));
        return Paged(query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id), page, size, View);
    }

    private Task<ChangeRequest> ChangeFor(Actor actor, Guid id) => Find(VisibleChanges(actor).Where(c => c.Id == id));

    public async Task<ChangeDetail> ChangeDetails(Actor actor, Guid id)
    {
        var c = await ChangeFor(actor, id);
        return new(View(c),
            await store.List(store.Query<ChangeApproval>().Where(x => x.ChangeRequestId == id).OrderBy(x => x.At)),
            await store.List(store.Query<ChangeStatusHistory>().Where(x => x.ChangeRequestId == id).OrderBy(x => x.At)),
            await Activity("ChangeRequest", id));
    }

    public async Task<ChangeView> CreateChange(Actor actor, ChangeInput input)
    {
        await Find(store.Query<Service>().Where(x => x.Id == input.ServiceId));
        var now = Now;
        var c = new ChangeRequest
        {
            Number = "CRQ-" + Guid.NewGuid().ToString("N").ToUpperInvariant(), Title = input.Title.Trim(),
            Description = input.Description.Trim(), RequesterId = actor.Id, ServiceId = input.ServiceId, Type = input.Type,
            Risk = input.Risk, BusinessImpact = input.BusinessImpact.Trim(), TechnicalImpact = input.TechnicalImpact.Trim(),
            ImplementationPlan = input.ImplementationPlan.Trim(), RollbackPlan = input.RollbackPlan.Trim(), CreatedAt = now
        };
        store.Add(c);
        store.Add(new ChangeStatusHistory(Guid.NewGuid(), c.Id, actor.Id, null, c.Status, now));
        Audit(actor.Id, "ChangeCreated", "ChangeRequest", c.Id.ToString(), null, "Draft", now);
        await store.Save();
        return View(c);
    }

    public async Task<ChangeView> EditChange(Actor actor, Guid id, ChangeInput input)
    {
        var c = await ChangeFor(actor, id);
        Require(c.Status == ChangeStatus.Draft && (actor.Manages || c.RequesterId == actor.Id));
        await Find(store.Query<Service>().Where(x => x.Id == input.ServiceId));
        c.Title = input.Title.Trim();
        c.Description = input.Description.Trim();
        c.Type = input.Type;
        c.ServiceId = input.ServiceId;
        c.Risk = input.Risk;
        c.BusinessImpact = input.BusinessImpact.Trim();
        c.TechnicalImpact = input.TechnicalImpact.Trim();
        c.ImplementationPlan = input.ImplementationPlan.Trim();
        c.RollbackPlan = input.RollbackPlan.Trim();
        Audit(actor.Id, "ChangeEdited", "ChangeRequest", id.ToString(), null, null, Now);
        await store.Save();
        return View(c);
    }

    public async Task<ChangeView> MoveChange(Actor actor, Guid id, ChangeMove input)
    {
        var c = await ChangeFor(actor, id);
        var previous = c.Status;
        var now = Now;
        if (!ChangeRules.Allows(previous, input.Status)) throw new RuleViolation($"Cannot move from {previous} to {input.Status}.");
        var requester = c.RequesterId == actor.Id;
        var engineer = actor.Engineer && c.EngineerId == actor.Id;
        var notes = input.Notes?.Trim();
        string Evidence() => string.IsNullOrWhiteSpace(notes) ? throw new RuleViolation("Record the decision or result in notes.") : notes;
        switch (input.Status)
        {
            case ChangeStatus.Submitted:
                Require(requester || actor.Manages);
                break;
            case ChangeStatus.UnderReview:
                Require(actor.Manages);
                if (string.IsNullOrWhiteSpace(input.ApproverId) || input.ApproverId == c.RequesterId ||
                    !await people.ActiveInRole(input.ApproverId, Roles.Approver)) throw new RuleViolation("Choose an active approver different from the requester.");
                c.ApproverId = input.ApproverId;
                Notify(input.ApproverId, $"review:{id}", $"{c.Number} requires approval", "ChangeRequest", id, now);
                break;
            case ChangeStatus.Approved:
            case ChangeStatus.Rejected:
                ChangeRules.AuthorizeDecision(actor.Id, c.RequesterId, c.ApproverId, actor.Approver);
                store.Add(new ChangeApproval(Guid.NewGuid(), id, actor.Id, input.Status == ChangeStatus.Approved, Evidence(), now));
                Notify(c.RequesterId, $"decision:{id}", $"{c.Number} was {input.Status.ToString().ToLowerInvariant()}", "ChangeRequest", id, now);
                break;
            case ChangeStatus.Scheduled:
                Require(actor.Manages);
                if (input.PlannedStart is null || input.PlannedEnd is null || input.PlannedStart < now || input.PlannedEnd <= input.PlannedStart)
                    throw new RuleViolation("Choose a future start and an end after the start.");
                if (string.IsNullOrWhiteSpace(input.EngineerId) || !await people.ActiveInRole(input.EngineerId, Roles.Engineer))
                    throw new RuleViolation("Choose an active support engineer.");
                c.EngineerId = input.EngineerId;
                c.PlannedStart = input.PlannedStart.Value.ToUniversalTime();
                c.PlannedEnd = input.PlannedEnd.Value.ToUniversalTime();
                Notify(input.EngineerId, $"schedule:{id}", $"{c.Number} was scheduled", "ChangeRequest", id, now);
                break;
            case ChangeStatus.InProgress:
                Require(engineer || actor.Manages);
                break;
            case ChangeStatus.Implemented:
                Require(engineer || actor.Manages);
                c.ImplementationResult = Evidence();
                break;
            case ChangeStatus.Failed:
                Require(engineer || actor.Manages);
                c.FailureReason = Evidence();
                break;
            case ChangeStatus.RolledBack:
                Require(engineer || actor.Manages);
                c.RollbackResult = Evidence();
                break;
            case ChangeStatus.Validation:
                Require(engineer || actor.Manages);
                c.ValidationResult = Evidence();
                break;
            case ChangeStatus.Closed:
                Require(actor.Manages);
                break;
            case ChangeStatus.Cancelled:
                Require(actor.Manages || (requester && previous is ChangeStatus.Draft or ChangeStatus.Submitted));
                break;
        }
        c.Status = input.Status;
        store.Add(new ChangeStatusHistory(Guid.NewGuid(), id, actor.Id, previous, c.Status, now));
        Audit(actor.Id, "Change" + c.Status, "ChangeRequest", id.ToString(), previous.ToString(), c.Status.ToString(), now);
        await store.Save();
        return View(c);
    }

    public async Task<ChangeView> Assess(Actor actor, Guid id, RiskAssessment input)
    {
        Require(actor.Manages);
        var change = await ChangeFor(actor, id);
        if (change.Status is not (ChangeStatus.Submitted or ChangeStatus.UnderReview))
            throw new RuleViolation("Risk assessment is available before the approval decision.");
        var previous = change.Risk;
        change.Risk = input.Risk;
        change.BusinessImpact = input.BusinessImpact.Trim();
        change.TechnicalImpact = input.TechnicalImpact.Trim();
        Audit(actor.Id, "ChangeRiskAssessed", "ChangeRequest", id.ToString(), previous.ToString(), change.Risk.ToString(), Now);
        await store.Save();
        return View(change);
    }
}

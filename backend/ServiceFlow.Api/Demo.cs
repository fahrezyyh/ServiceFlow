using Microsoft.EntityFrameworkCore;
using ServiceFlow.Application;
using ServiceFlow.Domain;

public sealed partial class Accounts
{
    private async Task SeedDemo(string password)
    {
        async Task<Person> Ensure(string local, string name, string role)
        {
            var email = local + "@demo.example.test";
            return await users.FindByEmailAsync(email) is { } existing ? await Profile(existing)
                : await Register(null, new(email, name, password, role));
        }
        var requester = await Ensure("requester", "Riley Requester", Roles.Requester);
        var engineer = await Ensure("engineer", "Alex Engineer", Roles.Engineer);
        var approver = await Ensure("approver", "Jordan Approver", Roles.Approver);
        var manager = await Ensure("manager", "Morgan Manager", Roles.Manager);
        if (await db.Query<Ticket>().AnyAsync(t => t.RequesterId == requester.Id)) return;

        Actor req = new(requester.Id, false, false, false, false);
        Actor eng = new(engineer.Id, false, false, true, false);
        Actor app = new(approver.Id, false, false, false, true);
        Actor mgr = new(manager.Id, false, true, false, false);
        var category = await db.Query<TicketCategory>().OrderBy(x => x.Id).FirstAsync();
        var group = await db.Query<SupportGroup>().OrderBy(x => x.Id).FirstAsync();
        var service = await db.Query<Service>().OrderBy(x => x.Id).FirstAsync();
        var now = clock.GetUtcNow();
        var demoClock = new DemoClock { Current = now.AddHours(-6) };
        var demo = new Operations(db, people, demoClock);
        await using var tx = await db.Database.BeginTransactionAsync();
        var incident = await demo.CreateTicket(req, new("VPN access unavailable", "Synthetic example for the operations desk.",
            TicketType.Incident, category.Id, Severity.High, Severity.High));
        await demo.Assign(mgr, incident.Id, new(engineer.Id, group.Id));
        demoClock.Current = now.AddHours(-5);
        await demo.MoveTicket(eng, incident.Id, new(TicketStatus.InProgress, null));
        demoClock.Current = now.AddHours(-3);
        var request = await demo.CreateTicket(req, new("Access to training workspace", "Add a training environment account.",
            TicketType.ServiceRequest, category.Id, Severity.Low, Severity.Low));
        await demo.Assign(mgr, request.Id, new(engineer.Id, group.Id));
        await demo.MoveTicket(eng, request.Id, new(TicketStatus.InProgress, null));
        demoClock.Current = now.AddHours(-2);
        await demo.MoveTicket(eng, request.Id, new(TicketStatus.Resolved, "Training access verified."));
        await demo.MoveTicket(req, request.Id, new(TicketStatus.Closed, null));
        await demo.CreateTicket(req, new("Investigate repeated sign-in prompts", "Compare timing across synthetic clients.",
            TicketType.Problem, category.Id, Severity.High, Severity.Medium));
        await demo.CreateTicket(req, new("Publish the help desk contact guide", "Provide the next training cohort with the guide.",
            TicketType.InformationRequest, category.Id, Severity.Medium, Severity.Low));
        var change = await demo.CreateChange(req, new("Rotate training gateway certificate", "Synthetic certificate maintenance.",
            service.Id, ChangeType.Normal, Severity.Medium, "Brief interruption to training", "Gateway TLS will reload",
            "Install the training certificate, reload and check health.", "Restore the previous certificate and reload."));
        await demo.MoveChange(req, change.Id, new(ChangeStatus.Submitted, null, null, null, null, null));
        await demo.MoveChange(mgr, change.Id, new(ChangeStatus.UnderReview, null, approver.Id, null, null, null));
        await demo.MoveChange(app, change.Id, new(ChangeStatus.Approved, "Rollback and test evidence reviewed.", null, null, null, null));
        await demo.MoveChange(mgr, change.Id, new(ChangeStatus.Scheduled, null, null, engineer.Id, now.AddHours(12), now.AddHours(13)));
        var pending = await demo.CreateChange(req, new("Upgrade training workspace", "Apply a synthetic maintenance release.",
            service.Id, ChangeType.Standard, Severity.Low, "Training is unaffected", "Restart the training web process",
            "Apply and verify the release.", "Redeploy the previous release."));
        await demo.MoveChange(req, pending.Id, new(ChangeStatus.Submitted, null, null, null, null, null));
        await demo.MoveChange(mgr, pending.Id, new(ChangeStatus.UnderReview, null, approver.Id, null, null, null));
        demoClock.Current = now;
        await demo.MonitorTicket(incident.Id);
        await demo.ScheduleReminders();
        await tx.CommitAsync();
    }

    private sealed class DemoClock : TimeProvider
    {
        public DateTimeOffset Current { get; set; }
        public override DateTimeOffset GetUtcNow() => Current;
    }
}

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ServiceFlow.Application;
using ServiceFlow.Domain;

[ApiController, Authorize]
public abstract class ServiceFlowController : ControllerBase
{
    protected Actor Actor => new(User.FindFirstValue("sub")!, User.IsInRole(Roles.Administrator),
        User.IsInRole(Roles.Manager), User.IsInRole(Roles.Engineer), User.IsInRole(Roles.Approver));
}

[Route("api/v1/auth")]
public sealed class AuthController(Accounts accounts) : ServiceFlowController
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResult>> Login(LoginInput input) =>
        await accounts.Login(input) is { } result ? Ok(result) : Problem(statusCode: 401, title: "Invalid credentials");
    [HttpPost("logout")]
    public async Task<IActionResult> Logout() { await accounts.Logout(User); return NoContent(); }
    [HttpGet("me")]
    public Task<Person> Me() => accounts.Profile(Actor.Id);
}

[Route("api/v1/users"), Authorize(Roles = Roles.Administrator)]
public sealed class UsersController(Accounts accounts) : ServiceFlowController
{
    [HttpGet]
    public Task<Person[]> List() => accounts.Directory();
    [HttpPost]
    public async Task<ActionResult<Person>> Register(RegisterInput input)
    {
        var person = await accounts.Register(Actor.Id, input);
        return CreatedAtAction(nameof(Get), new { id = person.Id }, person);
    }
    [HttpGet("{id}")]
    public Task<Person> Get(string id) => accounts.Profile(id);
    [HttpPatch("{id}")]
    public Task<Person> Update(string id, UpdateUser input) => accounts.Update(Actor.Id, id, input);
}

[Route("api/v1")]
public sealed class DirectoryController(IStore store, IPeople people) : ServiceFlowController
{
    [HttpGet("roles")]
    public string[] ListRoles() => Roles.All;
    [HttpGet("ticket-categories")]
    public Task<TicketCategory[]> Categories() => store.List(store.Query<TicketCategory>().OrderBy(x => x.Name));
    [HttpGet("services")]
    public Task<Service[]> Services() => store.List(store.Query<Service>().OrderBy(x => x.Name));
    [HttpGet("support-groups")]
    public Task<SupportGroup[]> Groups() => store.List(store.Query<SupportGroup>().OrderBy(x => x.Name));
    [HttpGet("directory"), Authorize(Roles = Roles.Operations)]
    public async Task<object[]> Directory() => (await people.Directory()).Where(x => x.Active)
        .Select(x => (object)new { x.Id, x.DisplayName, x.Roles }).ToArray();
}

[Route("api/v1/tickets")]
public sealed class TicketsController(Operations operations) : ServiceFlowController
{
    [HttpGet]
    public Task<Page<TicketView>> List(string? search, TicketType? type, Priority? priority, TicketStatus? status,
        Guid? categoryId, string? engineerId, string? sort, int page = 1, int size = 20) =>
        operations.Tickets(Actor, search, type, priority, status, categoryId, engineerId, sort, page, size);
    [HttpGet("{id:guid}")]
    public Task<TicketDetail> Get(Guid id) => operations.TicketDetails(Actor, id);
    [HttpPost]
    public async Task<ActionResult<TicketView>> Create(TicketInput input)
    {
        var ticket = await operations.CreateTicket(Actor, input);
        return CreatedAtAction(nameof(Get), new { id = ticket.Id }, ticket);
    }
    [HttpPut("{id:guid}")]
    public Task<TicketView> Edit(Guid id, TicketInput input) => operations.EditTicket(Actor, id, input);
    [HttpPut("{id:guid}/assignment"), Authorize(Roles = Roles.Management)]
    public Task<TicketView> Assign(Guid id, Assignment input) => operations.Assign(Actor, id, input);
    [HttpPut("{id:guid}/priority"), Authorize(Roles = Roles.Operations)]
    public Task<TicketView> Priority(Guid id, PriorityInput input) => operations.ChangePriority(Actor, id, input.Priority);
    [HttpPost("{id:guid}/transitions")]
    public Task<TicketView> Move(Guid id, TicketMove input) => operations.MoveTicket(Actor, id, input);
    [HttpPost("{id:guid}/comments")]
    public async Task<ActionResult<TicketComment>> Comment(Guid id, CommentInput input) =>
        StatusCode(201, await operations.Comment(Actor, id, input.Text));
    [HttpGet("{id:guid}/sla")]
    public Task<SlaView[]> Sla(Guid id) => operations.SlaHistory(Actor, id);
}

[Route("api/v1")]
public sealed class SlaController(Operations operations) : ServiceFlowController
{
    [HttpGet("sla-policies"), Authorize(Roles = Roles.Operations)]
    public Task<PolicyView[]> Policies() => operations.Policies();
    [HttpPut("sla-policies/{priority}"), Authorize(Roles = Roles.Management)]
    public Task<PolicyView> Update(Priority priority, PolicyInput input) =>
        Enum.IsDefined(priority) ? operations.UpdatePolicy(Actor, priority, input) : throw new RuleViolation("Invalid priority.");
    [HttpGet("sla"), Authorize(Roles = Roles.Operations)]
    public Task<Page<SlaMonitorRow>> Active(int page = 1, int size = 20) => operations.SlaMonitor(Actor, page, size);
}

[Route("api/v1/change-requests")]
public sealed class ChangesController(Operations operations) : ServiceFlowController
{
    [HttpGet]
    public Task<Page<ChangeView>> List(string? search, ChangeStatus? status, bool approvals = false, int page = 1, int size = 20) =>
        operations.Changes(Actor, search, status, approvals, page, size);
    [HttpGet("{id:guid}")]
    public Task<ChangeDetail> Get(Guid id) => operations.ChangeDetails(Actor, id);
    [HttpPost]
    public async Task<ActionResult<ChangeView>> Create(ChangeInput input)
    {
        var change = await operations.CreateChange(Actor, input);
        return CreatedAtAction(nameof(Get), new { id = change.Id }, change);
    }
    [HttpPut("{id:guid}")]
    public Task<ChangeView> Edit(Guid id, ChangeInput input) => operations.EditChange(Actor, id, input);
    [HttpPost("{id:guid}/transitions")]
    public Task<ChangeView> Move(Guid id, ChangeMove input) => operations.MoveChange(Actor, id, input);
    [HttpPut("{id:guid}/assessment"), Authorize(Roles = Roles.Management)]
    public Task<ChangeView> Assess(Guid id, RiskAssessment input) => operations.Assess(Actor, id, input);
}

[Route("api/v1")]
public sealed class ReportingController(Operations operations) : ServiceFlowController
{
    [HttpGet("dashboard")]
    public Task<Dashboard> Dashboard([FromQuery] DashboardFilter filter) => operations.Report(Actor, filter);
    [HttpGet("reports")]
    public Task<Dashboard> Reports([FromQuery] DashboardFilter filter) => operations.Report(Actor, filter);
    [HttpGet("audit-logs"), Authorize(Roles = Roles.Management)]
    public Task<Page<AuditLog>> Audit(string? type, int page = 1, int size = 20) => operations.AuditLogs(page, size, type);
    [HttpGet("notifications")]
    public Task<Page<NotificationView>> Notifications(bool unread = false, int page = 1, int size = 20) =>
        operations.Notifications(Actor, page, size, unread);
    [HttpPatch("notifications/{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id) { await operations.ReadNotification(Actor, id); return NoContent(); }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ServiceFlow.Application;
using ServiceFlow.Domain;
using ServiceFlow.Infrastructure;
using Xunit;

namespace ServiceFlow.IntegrationTests;

public sealed class SqlApplication : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Email = "integration-admin@example.test";
    public string Password { get; } = NewPassword();
    private readonly string database = "ServiceFlow_Test_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> previous = [];

    internal static string NewPassword() => "Test9!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    public Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("SERVICEFLOW_TEST_SQL")
            ?? throw new InvalidOperationException("Set SERVICEFLOW_TEST_SQL to an instance permitted for isolated tests.");
        var builder = new SqlConnectionStringBuilder(connection) { InitialCatalog = database };
        Configure("ConnectionStrings__ServiceFlow", builder.ConnectionString);
        Configure("Jwt__Key", Convert.ToHexString(RandomNumberGenerator.GetBytes(48)));
        Configure("Bootstrap__Email", Email);
        Configure("Bootstrap__Password", Password);
        Configure("Database__Initialize", "true");
        Configure("Sla__Enabled", "true");
        Configure("Sla__IntervalSeconds", "1");
        Configure("Bootstrap__Demo", "false");
        return Task.CompletedTask;
    }

    private void Configure(string key, string value)
    {
        previous[key] = Environment.GetEnvironmentVariable(key);
        Environment.SetEnvironmentVariable(key, value);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        try
        {
            if (previous.Count == 0) return;
            foreach (var worker in Services.GetServices<IHostedService>().OfType<SlaWorker>())
                await worker.StopAsync(CancellationToken.None);
            await using var scope = Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ServiceFlowDb>();
            var current = db.Database.GetDbConnection().Database;
            if (current == database && current.StartsWith("ServiceFlow_Test_", StringComparison.Ordinal))
                await db.Database.EnsureDeletedAsync();
        }
        finally
        {
            await base.DisposeAsync();
            foreach (var (key, value) in previous) Environment.SetEnvironmentVariable(key, value);
        }
    }
}

public sealed class ApiTests(SqlApplication app) : IClassFixture<SqlApplication>
{
    private const string Api = "/api/v1/";

    [Fact]
    public async Task LoginAndLogoutRevokeBearerSession()
    {
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Api + "auth/me")).StatusCode);
        await Login(client, SqlApplication.Email, app.Password);
        Assert.Equal(SqlApplication.Email, (await Get(client, Api + "auth/me")).GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(Api + "auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Api + "auth/me")).StatusCode);
    }

    [Fact]
    public async Task RequesterCannotAdministerOrReadAnotherRequestersTicket()
    {
        using var admin = await Admin();
        using var one = app.CreateClient();
        using var another = app.CreateClient();
        await CreateAccount(admin, one, Roles.Requester);
        var person = await CreateAccount(admin, another, Roles.Requester);
        Assert.Equal(HttpStatusCode.Forbidden, (await one.GetAsync(Api + "users")).StatusCode);
        var ticket = await CreateTicket(one);
        var url = Api + "tickets/" + ticket.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await another.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await one.PutAsJsonAsync(url + "/priority", new { priority = "P4" })).StatusCode);
        await Json(await admin.PatchAsJsonAsync(Api + "users/" + person.GetProperty("id").GetString(),
            new { role = Roles.Requester, active = false }));
        Assert.Equal(HttpStatusCode.Unauthorized, (await another.GetAsync(Api + "auth/me")).StatusCode);
    }

    [Fact]
    public async Task TicketLifecyclePersistsAndCreatesAudit()
    {
        using var admin = await Admin();
        using var engineer = app.CreateClient();
        var user = await CreateAccount(admin, engineer, Roles.Engineer);
        var ticket = await CreateTicket(admin);
        var id = ticket.GetProperty("id").GetGuid();
        var url = Api + "tickets/" + id;
        await Json(await admin.PutAsJsonAsync(url + "/assignment", new { engineerId = user.GetProperty("id").GetString(),
            supportGroupId = await FirstDirectory(admin, "support-groups") }));
        var transition = url + "/transitions";
        await Move(engineer, transition, "InProgress");
        await Json(await engineer.PostAsJsonAsync(url + "/comments", new { text = "Reproduced the issue." }));
        await Move(engineer, transition, "Pending");
        var paused = await Get(admin, url + "/sla");
        Assert.Equal("Paused", paused[0].GetProperty("resolution").GetProperty("status").GetString());
        await Move(engineer, transition, "InProgress");
        await Move(engineer, transition, "Resolved", "Restored service.");
        await Move(admin, transition, "Closed");

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ServiceFlowDb>();
        Assert.Equal(TicketStatus.Closed, (await db.Set<Ticket>().SingleAsync(t => t.Id == id)).Status);
        Assert.Contains((await Get(admin, url)).GetProperty("activity").EnumerateArray(),
            a => a.GetProperty("action").GetString() == "TicketAssigned");
        Assert.True((await Get(admin, Api + "dashboard")).GetProperty("closedTickets").GetInt32() > 0);
    }

    [Fact]
    public async Task ConcurrentTicketCreationProducesDistinctNumbers()
    {
        using var admin = await Admin();
        var categoryId = await FirstDirectory(admin, "ticket-categories");
        var tickets = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => CreateTicket(admin, categoryId, $"Parallel synthetic incident {i}")));
        Assert.Equal(tickets.Length, tickets.Select(t => t.GetProperty("number").GetString()).Distinct().Count());
    }

    [Fact]
    public async Task PolicyEditKeepsSnapshotAndMonitorUsesRealTickets()
    {
        using var admin = await Admin();
        var ticket = await CreateTicket(admin);
        var url = Api + "tickets/" + ticket.GetProperty("id").GetGuid() + "/sla";
        var before = (await Get(admin, url))[0].GetProperty("response").GetProperty("deadline").GetDateTimeOffset();
        var policy = (await Get(admin, Api + "sla-policies"))[0];
        try
        {
            await Json(await admin.PutAsJsonAsync(Api + "sla-policies/P1", new { responseMinutes = 16, resolutionMinutes = 250, warningPercent = 80 }));
            var after = (await Get(admin, url))[0].GetProperty("response").GetProperty("deadline").GetDateTimeOffset();
            Assert.Equal(before, after);
            Assert.True((await Get(admin, Api + "sla")).GetProperty("total").GetInt32() > 0);
        }
        finally { await Json(await admin.PutAsJsonAsync(Api + "sla-policies/P1", policy)); }
    }

    [Fact]
    public async Task ChangeRequiresIndependentApprovalAndPersistsHistory()
    {
        using var admin = await Admin();
        using var approver = app.CreateClient();
        using var engineer = app.CreateClient();
        var reviewer = await CreateAccount(admin, approver, Roles.Approver);
        var worker = await CreateAccount(admin, engineer, Roles.Engineer);
        var input = new
        {
            title = "Upgrade test service", description = "Synthetic change", serviceId = await FirstDirectory(admin, "services"),
            type = "Normal", risk = "Low", businessImpact = "Interruption", technicalImpact = "Restart",
            implementationPlan = "Install package", rollbackPlan = "Restore prior version"
        };
        var change = await Json(await admin.PostAsJsonAsync(Api + "change-requests", input));
        var url = Api + "change-requests/" + change.GetProperty("id").GetGuid();
        var transitions = url + "/transitions";
        await Move(admin, transitions, "Submitted");
        await Json(await admin.PutAsJsonAsync(url + "/assessment", new { risk = "Medium", businessImpact = "Short interruption",
            technicalImpact = "Restart and health checks" }));
        await Json(await admin.PostAsJsonAsync(transitions, new { status = "UnderReview", approverId = reviewer.GetProperty("id").GetString() }));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(transitions, new { status = "Approved", notes = "Self approval" })).StatusCode);
        await Move(approver, transitions, "Approved", "Plan reviewed.");
        await Json(await admin.PostAsJsonAsync(transitions, new { status = "Scheduled", engineerId = worker.GetProperty("id").GetString(),
            plannedStart = DateTimeOffset.UtcNow.AddHours(1), plannedEnd = DateTimeOffset.UtcNow.AddHours(2) }));
        await Move(engineer, transitions, "InProgress");
        await Move(engineer, transitions, "Implemented", "Package installed.");
        await Move(engineer, transitions, "Validation", "Smoke tests passed.");
        await Move(admin, transitions, "Closed");
        var detail = await Get(admin, url);
        Assert.Single(detail.GetProperty("approvals").EnumerateArray());
        Assert.Equal("Closed", detail.GetProperty("change").GetProperty("status").GetString());
        Assert.Equal("Medium", detail.GetProperty("change").GetProperty("risk").GetString());

        var second = await Json(await admin.PostAsJsonAsync(Api + "change-requests", input));
        var rollbackUrl = Api + "change-requests/" + second.GetProperty("id").GetGuid();
        var rollbackTransitions = rollbackUrl + "/transitions";
        await Move(admin, rollbackTransitions, "Submitted");
        await Json(await admin.PostAsJsonAsync(rollbackTransitions, new { status = "UnderReview", approverId = reviewer.GetProperty("id").GetString() }));
        await Move(approver, rollbackTransitions, "Approved", "Plan reviewed.");
        await Json(await admin.PostAsJsonAsync(rollbackTransitions, new { status = "Scheduled", engineerId = worker.GetProperty("id").GetString(),
            plannedStart = DateTimeOffset.UtcNow.AddHours(1), plannedEnd = DateTimeOffset.UtcNow.AddHours(2) }));
        await Move(engineer, rollbackTransitions, "InProgress");
        await Move(engineer, rollbackTransitions, "Implemented", "Package installed.");
        await Move(engineer, rollbackTransitions, "Failed", "Service health check failed.");
        await Move(engineer, rollbackTransitions, "RolledBack", "Original package restored.");
        await Move(admin, rollbackTransitions, "Closed");
        var restored = (await Get(admin, rollbackUrl)).GetProperty("change");
        Assert.Equal("Package installed.", restored.GetProperty("implementationResult").GetString());
        Assert.Equal("Service health check failed.", restored.GetProperty("failureReason").GetString());
        Assert.Equal("Original package restored.", restored.GetProperty("rollbackResult").GetString());
    }

    [Fact]
    public async Task BackgroundWorkerEmitsOnlyOneBreachPerTarget()
    {
        using var admin = await Admin();
        var ticket = await CreateTicket(admin);
        var id = ticket.GetProperty("id").GetGuid();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ServiceFlowDb>();
            await db.Set<TicketSla>().Where(x => x.TicketId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.StartedAt, DateTimeOffset.UtcNow.AddHours(-5)));
        }
        async Task<int> Count()
        {
            await using var scope = app.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ServiceFlowDb>().Set<SlaEvent>().CountAsync(e => e.TicketId == id);
        }
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        int observed;
        do
        {
            await Task.Delay(250);
            observed = await Count();
        } while (observed < 2 && DateTimeOffset.UtcNow < deadline);
        Assert.Equal(2, observed);
        for (var i = 0; i < 2; i++)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Operations>().MonitorTicket(id);
        }
        Assert.Equal(2, await Count());
        var notifications = await Get(admin, Api + "notifications?unread=true&size=100");
        Assert.Equal(2, notifications.GetProperty("items").EnumerateArray().Count(n => n.GetProperty("entityId").GetString() == id.ToString()));
    }

    private async Task<HttpClient> Admin()
    {
        var client = app.CreateClient();
        await Login(client, SqlApplication.Email, app.Password);
        return client;
    }

    private static async Task<JsonElement> CreateAccount(HttpClient admin, HttpClient member, string role)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var password = SqlApplication.NewPassword();
        var result = await Json(await admin.PostAsJsonAsync(Api + "users", new { email, password, role, displayName = role }));
        await Login(member, email, password);
        return result;
    }

    private static async Task Login(HttpClient client, string email, string password)
    {
        var result = await Json(await client.PostAsJsonAsync(Api + "auth/login", new { email, password }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.GetProperty("accessToken").GetString());
    }

    private static async Task<Guid> FirstDirectory(HttpClient client, string path) =>
        (await Get(client, Api + path))[0].GetProperty("id").GetGuid();

    private static async Task<JsonElement> CreateTicket(HttpClient client, Guid? category = null, string subject = "Synthetic incident") =>
        await Json(await client.PostAsJsonAsync(Api + "tickets", new { subject, description = "Test case",
            categoryId = category ?? await FirstDirectory(client, "ticket-categories"), type = "Incident", impact = "High", urgency = "High" }));

    private static async Task<JsonElement> Move(HttpClient client, string path, string status, string? notes = null) =>
        await Json(await client.PostAsJsonAsync(path, new { status, notes }));

    private static async Task<JsonElement> Get(HttpClient client, string path) => await Json(await client.GetAsync(path));

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");
            using var result = JsonDocument.Parse(body);
            return result.RootElement.Clone();
        }
    }
}

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceFlow.Application;
using ServiceFlow.Domain;

namespace ServiceFlow.Infrastructure;

public sealed class People(UserManager<User> users, ServiceFlowDb db) : IPeople
{
    public async Task<bool> ActiveInRole(string id, string role) =>
        await users.FindByIdAsync(id) is { Active: true } user && await users.IsInRoleAsync(user, role);

    public async Task<Person[]> Directory()
    {
        var members = await (from member in db.UserRoles join role in db.Roles on member.RoleId equals role.Id
                             select new { member.UserId, role.Name }).ToListAsync();
        var roles = members.ToLookup(x => x.UserId, x => x.Name!);
        var rows = await db.Users.AsNoTracking().OrderBy(x => x.DisplayName).ToArrayAsync();
        return rows.Select(u => new Person(u.Id, u.Email!, u.DisplayName, u.Active, roles[u.Id].ToArray())).ToArray();
    }
}

public sealed class SlaWorker(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock,
    ILogger<SlaWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("Sla:IntervalSeconds", 60), 1, 3600)), clock);
        do
        {
            try
            {
                await using var read = scopes.CreateAsyncScope();
                var ids = await read.ServiceProvider.GetRequiredService<Operations>().MonitoredIds();
                foreach (var id in ids)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    await using var item = scopes.CreateAsyncScope();
                    try { await item.ServiceProvider.GetRequiredService<Operations>().MonitorTicket(id); }
                    catch (WriteConflict) { logger.LogDebug("Concurrent SLA update for ticket {TicketId}", id); }
                }
                await using var reminder = scopes.CreateAsyncScope();
                await reminder.ServiceProvider.GetRequiredService<Operations>().ScheduleReminders();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("SLA monitoring iteration failed ({ErrorType})", ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

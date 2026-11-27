using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ServiceFlow.Application;
using ServiceFlow.Domain;

namespace ServiceFlow.Infrastructure;

public sealed class User : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public bool Active { get; set; } = true;
}

public sealed class LoginSession
{
    public Guid Id { get; init; }
    public required string UserId { get; init; }
    public required string SecurityStamp { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class WriteConflict(Exception inner) : Exception("The record changed. Reload and try again.", inner);

public sealed class ServiceFlowDb(DbContextOptions<ServiceFlowDb> options)
    : IdentityDbContext<User>(options), IStore
{
    public DbSet<LoginSession> Sessions => Set<LoginSession>();

    public IQueryable<T> Query<T>() where T : class => Set<T>();
    public Task<T?> Single<T>(IQueryable<T> query) where T : class => query.SingleOrDefaultAsync();
    public Task<T[]> List<T>(IQueryable<T> query) => query.ToArrayAsync();
    public Task<int> Count<T>(IQueryable<T> query) => query.CountAsync();
    void IStore.Add<T>(T item) => Add(item);

    public async Task Save()
    {
        try { await SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException ex) { throw new WriteConflict(ex); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 1205 })
        { throw new WriteConflict(ex); }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<User>().Property(x => x.DisplayName).HasMaxLength(120).IsRequired();
        b.Entity<LoginSession>().ToTable("LoginSessions").HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<LoginSession>().HasIndex(x => new { x.UserId, x.ExpiresAt });
        b.Entity<LoginSession>().Property(x => x.SecurityStamp).HasMaxLength(256);

        Named<SupportGroup>("SupportGroups");
        Named<Service>("Services");
        Named<TicketCategory>("TicketCategories");
        void Named<T>(string table) where T : class
        {
            b.Entity<T>().ToTable(table);
            b.Entity<T>().Property<string>("Name").HasMaxLength(120).IsRequired();
            b.Entity<T>().HasIndex("Name").IsUnique();
        }

        var t = b.Entity<Ticket>().ToTable("Tickets");
        t.Property(x => x.Number).HasMaxLength(36);
        t.HasIndex(x => x.Number).IsUnique();
        t.Property(x => x.Subject).HasMaxLength(180);
        t.Property(x => x.Description).HasMaxLength(8000);
        t.Property(x => x.ResolutionNotes).HasMaxLength(4000);
        t.Property(x => x.Version).IsRowVersion();
        t.HasOne<User>().WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        t.HasOne<User>().WithMany().HasForeignKey(x => x.EngineerId).OnDelete(DeleteBehavior.Restrict);
        t.HasOne<TicketCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        t.HasOne<SupportGroup>().WithMany().HasForeignKey(x => x.SupportGroupId).OnDelete(DeleteBehavior.Restrict);
        t.HasIndex(x => new { x.Status, x.CreatedAt });
        t.HasIndex(x => new { x.RequesterId, x.CreatedAt });
        t.HasIndex(x => new { x.EngineerId, x.Status });

        b.Entity<TicketComment>().ToTable("TicketComments").HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId);
        b.Entity<TicketComment>().HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TicketComment>().Property(x => x.Text).HasMaxLength(4000);
        b.Entity<TicketStatusHistory>().ToTable("TicketStatusHistories").HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId);
        b.Entity<TicketStatusHistory>().HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);

        var policy = b.Entity<SlaPolicy>().ToTable("SlaPolicies");
        policy.HasKey(x => x.Priority);
        policy.Property(x => x.Priority).ValueGeneratedNever();
        policy.Property(x => x.Version).IsRowVersion();
        policy.HasData(new { Priority = Priority.P1, ResponseMinutes = 15, ResolutionMinutes = 240, WarningPercent = 80 },
            new { Priority = Priority.P2, ResponseMinutes = 30, ResolutionMinutes = 480, WarningPercent = 80 },
            new { Priority = Priority.P3, ResponseMinutes = 60, ResolutionMinutes = 1440, WarningPercent = 80 },
            new { Priority = Priority.P4, ResponseMinutes = 120, ResolutionMinutes = 2880, WarningPercent = 80 });

        var sla = b.Entity<TicketSla>().ToTable("TicketSlaRecords");
        sla.HasKey(x => new { x.TicketId, x.Cycle });
        sla.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId);
        sla.Property(x => x.Version).IsRowVersion();
        var evt = b.Entity<SlaEvent>().ToTable("SlaEvents");
        evt.HasKey(x => new { x.TicketId, x.Cycle, x.Target, x.Status });
        evt.Property(x => x.Target).HasMaxLength(12);
        evt.HasOne<TicketSla>().WithMany().HasForeignKey(x => new { x.TicketId, x.Cycle });

        var c = b.Entity<ChangeRequest>().ToTable("ChangeRequests");
        c.Property(x => x.Number).HasMaxLength(36);
        c.HasIndex(x => x.Number).IsUnique();
        c.HasIndex(x => new { x.Status, x.PlannedStart });
        c.HasIndex(x => new { x.ApproverId, x.Status });
        c.Property(x => x.Version).IsRowVersion();
        c.Property(x => x.Title).HasMaxLength(180);
        c.Property(x => x.Description).HasMaxLength(8000);
        foreach (var property in new[] { "BusinessImpact", "TechnicalImpact", "ImplementationPlan", "RollbackPlan",
            "ImplementationResult", "FailureReason", "RollbackResult", "ValidationResult" })
            c.Property<string>(property).HasMaxLength(4000);
        c.HasOne<User>().WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        c.HasOne<User>().WithMany().HasForeignKey(x => x.ApproverId).OnDelete(DeleteBehavior.Restrict);
        c.HasOne<User>().WithMany().HasForeignKey(x => x.EngineerId).OnDelete(DeleteBehavior.Restrict);
        c.HasOne<Service>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ChangeStatusHistory>().ToTable("ChangeStatusHistories").HasOne<ChangeRequest>().WithMany().HasForeignKey(x => x.ChangeRequestId);
        b.Entity<ChangeStatusHistory>().HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ChangeApproval>().ToTable("ChangeApprovals").HasOne<ChangeRequest>().WithMany().HasForeignKey(x => x.ChangeRequestId);
        b.Entity<ChangeApproval>().HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ChangeApproval>().HasIndex(x => x.ChangeRequestId).IsUnique();
        b.Entity<ChangeApproval>().Property(x => x.Notes).HasMaxLength(4000);

        var audit = b.Entity<AuditLog>().ToTable("AuditLogs");
        audit.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        audit.Property(x => x.EntityId).HasMaxLength(450);
        audit.Property(x => x.EntityType).HasMaxLength(40);
        audit.Property(x => x.Action).HasMaxLength(60);
        audit.Property(x => x.Description).HasMaxLength(500);
        audit.Property(x => x.PreviousValue).HasMaxLength(1000);
        audit.Property(x => x.NewValue).HasMaxLength(1000);
        audit.HasIndex(x => new { x.EntityType, x.EntityId, x.At });
        audit.HasIndex(x => x.At);
        var n = b.Entity<Notification>().ToTable("Notifications");
        n.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
        n.Property(x => x.EventKey).HasMaxLength(160);
        n.Property(x => x.Message).HasMaxLength(300);
        n.Property(x => x.EntityType).HasMaxLength(40);
        n.Property(x => x.EntityId).HasMaxLength(450);
        n.HasIndex(x => new { x.RecipientId, x.EventKey }).IsUnique();
        n.HasIndex(x => new { x.RecipientId, x.At });

        b.Entity<SupportGroup>().HasData(new SupportGroup(Guid.Parse("10000000-0000-0000-0000-000000000001"), "Service Desk"),
            new SupportGroup(Guid.Parse("10000000-0000-0000-0000-000000000002"), "Platform Operations"));
        b.Entity<Service>().HasData(new Service(Guid.Parse("20000000-0000-0000-0000-000000000001"), "Workplace Technology"),
            new Service(Guid.Parse("20000000-0000-0000-0000-000000000002"), "Business Applications"));
        b.Entity<TicketCategory>().HasData(new TicketCategory(Guid.Parse("30000000-0000-0000-0000-000000000001"), "Access & Identity"),
            new TicketCategory(Guid.Parse("30000000-0000-0000-0000-000000000002"), "Network & Connectivity"),
            new TicketCategory(Guid.Parse("30000000-0000-0000-0000-000000000003"), "Applications"));
    }
}

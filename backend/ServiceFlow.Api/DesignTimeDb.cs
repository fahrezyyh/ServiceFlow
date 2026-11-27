using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ServiceFlow.Infrastructure;

public sealed class DesignTimeDb : IDesignTimeDbContextFactory<ServiceFlowDb>
{
    public ServiceFlowDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ServiceFlowDb>()
        .UseSqlServer(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceFlow")
            ?? "Server=localhost;Database=ServiceFlow;Integrated Security=true;TrustServerCertificate=true").Options);
}

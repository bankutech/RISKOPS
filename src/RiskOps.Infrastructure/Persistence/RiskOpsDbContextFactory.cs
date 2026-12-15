using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RiskOps.Infrastructure.Persistence;

/// <summary>
/// Allows `dotnet ef migrations` to generate SQL Server T-SQL migrations cleanly without starting the web host.
/// </summary>
public sealed class RiskOpsDbContextFactory : IDesignTimeDbContextFactory<RiskOpsDbContext>
{
    public RiskOpsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("RISKOPS_CONNECTION_STRING")
            ?? "Server=localhost,1433;Database=RiskOpsDb;User Id=sa;Password=DesignTimeOnly_NotUsed!1;TrustServerCertificate=True;Encrypt=False";

        var optionsBuilder = new DbContextOptionsBuilder<RiskOpsDbContext>();
        optionsBuilder.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(RiskOpsDbContext).Assembly.FullName);
        });

        return new RiskOpsDbContext(optionsBuilder.Options);
    }
}

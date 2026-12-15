using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using RiskOps.Application.Abstractions;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Tests.Integration;

public sealed class RiskOpsWebAppFactory : WebApplicationFactory<Program>, IDisposable
{
    public const string TestDemoPassword = "TestOnly!RiskOps2026#";
    private readonly SqliteConnection _connection;

    public RiskOpsWebAppFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // UseSetting injects values before Program.cs reads builder.Configuration at top-level startup.
        builder.UseSetting("Testing:UseCustomDbProvider", "true");
        builder.UseSetting("Database:AutoMigrateOnStartup", "false");
        builder.UseSetting("Database:FailFastOnStartupError", "true");
        builder.UseSetting("Seed:Enabled", "false");
        builder.UseSetting("Seed:DemoUserPassword", TestDemoPassword);
        builder.UseSetting("Jwt:SigningKey", "IntegrationTestOnly-EphemeralSigningKey-Minimum32Chars-XYZ!");
        builder.UseSetting("Jwt:Issuer", "RiskOps.Api.Tests");
        builder.UseSetting("Jwt:Audience", "RiskOps.Web.Tests");
        builder.UseSetting("OverdueEscalation:Enabled", "false");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "200");
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:LocalBasePath", Path.Combine(Path.GetTempPath(), "riskops-test-uploads-" + Guid.NewGuid().ToString("N")));

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<RiskOpsDbContext>>();
            services.RemoveAll<RiskOpsDbContext>();
            services.RemoveAll<IRiskOpsDbContext>();

            services.AddDbContext<RiskOpsDbContext>((sp, options) =>
            {
                options.UseSqlite(_connection);
                options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
            });
            services.AddScoped<IRiskOpsDbContext>(sp => sp.GetRequiredService<RiskOpsDbContext>());
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        db.Database.EnsureCreated();

        // Manually flip SeedOptions.Enabled to true for test seeding after schema is created
        var seedOpts = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<RiskOps.Application.Common.SeedOptions>>().Value;
        seedOpts.Enabled = true;
        seedOpts.DemoUserPassword = TestDemoPassword;
        var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
        seeder.SeedDemoDataAsync().GetAwaiter().GetResult();

        return host;
    }

    public new void Dispose()
    {
        base.Dispose();
        _connection.Dispose();
    }
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.E2eHost;

// Explicit entry-point class avoids shadowing RiskOps.Api's global `Program` type (CS0436).
internal static class E2eHostEntry
{
    public static async Task Main()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("E2E_API_PORT"), out var p) ? p : 5119;
        var demoPassword = Environment.GetEnvironmentVariable("E2E_DEMO_PASSWORD");
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            throw new InvalidOperationException("Set E2E_DEMO_PASSWORD before starting RiskOps.E2eHost.");
        }

        // Use a pooled temporary SQLite file (WAL mode) so concurrent browser requests do not contend on a single :memory: connection.
        var tempDbPath = Path.Combine(Path.GetTempPath(), $"riskops-e2e-{Guid.NewGuid():N}.db");
        var connString = $"Data Source={tempDbPath};Pooling=True;Cache=Shared";
        var uploadsDir = Path.Combine(Path.GetTempPath(), "riskops-e2e-uploads-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(uploadsDir);

        using var factory = new E2eWebAppFactory(connString, demoPassword, uploadsDir);
        factory.UseKestrel(port);
        factory.StartServer();

        Console.WriteLine($"RiskOps E2E Host listening on http://127.0.0.1:{port} (isolated temp SQLite, demo data seeded)");
        Console.Out.Flush();

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

        try
        {
            await Task.Delay(Timeout.Infinite, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(uploadsDir)) Directory.Delete(uploadsDir, recursive: true); } catch { }
            try { if (File.Exists(tempDbPath)) File.Delete(tempDbPath); } catch { }
            try { if (File.Exists(tempDbPath + "-wal")) File.Delete(tempDbPath + "-wal"); } catch { }
            try { if (File.Exists(tempDbPath + "-shm")) File.Delete(tempDbPath + "-shm"); } catch { }
        }
    }
}

internal sealed class E2eWebAppFactory : WebApplicationFactory<global::Program>
{
    private readonly string _connectionString;
    private readonly string _demoPassword;
    private readonly string _uploadsDir;

    public E2eWebAppFactory(string connectionString, string demoPassword, string uploadsDir)
    {
        _connectionString = connectionString;
        _demoPassword = demoPassword;
        _uploadsDir = uploadsDir;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var repoRoot = new DirectoryInfo(AppContext.BaseDirectory);
        while (repoRoot is not null && !File.Exists(Path.Combine(repoRoot.FullName, "RiskOps.sln")))
            repoRoot = repoRoot.Parent;
        if (repoRoot is not null)
        {
            builder.UseContentRoot(Path.Combine(repoRoot.FullName, "src", "RiskOps.Api"));
        }

        builder.UseEnvironment("Development");
        builder.UseSetting("Testing:UseCustomDbProvider", "true");
        builder.UseSetting("Database:AutoMigrateOnStartup", "false");
        builder.UseSetting("Database:FailFastOnStartupError", "true");
        builder.UseSetting("Seed:Enabled", "false");
        builder.UseSetting("Seed:DemoUserPassword", _demoPassword);
        builder.UseSetting("Jwt:SigningKey", "E2eTestHostOnly-EphemeralSigningKey-Minimum32Chars-ABC!");
        builder.UseSetting("Jwt:Issuer", "RiskOps.Api.E2E");
        builder.UseSetting("Jwt:Audience", "RiskOps.Web.E2E");
        builder.UseSetting("Cors:AllowedOrigins:0", "http://127.0.0.1:5173");
        builder.UseSetting("Cors:AllowedOrigins:1", "http://localhost:5173");
        builder.UseSetting("OverdueEscalation:Enabled", "false");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "300");
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:LocalBasePath", _uploadsDir);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<RiskOpsDbContext>>();
            services.RemoveAll<RiskOpsDbContext>();
            services.RemoveAll<IRiskOpsDbContext>();

            services.AddDbContext<RiskOpsDbContext>((sp, options) =>
            {
                options.UseSqlite(_connectionString);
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
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");

        var seedOpts = scope.ServiceProvider.GetRequiredService<IOptions<SeedOptions>>().Value;
        seedOpts.Enabled = true;
        seedOpts.DemoUserPassword = _demoPassword;
        scope.ServiceProvider.GetRequiredService<DataSeeder>().SeedDemoDataAsync().GetAwaiter().GetResult();

        return host;
    }
}

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Infrastructure.Identity;
using RiskOps.Infrastructure.Persistence;
using RiskOps.Infrastructure.Services;

namespace RiskOps.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRiskOpsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool configureDefaultSqlServer = true)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.Configure<OverdueEscalationOptions>(configuration.GetSection(OverdueEscalationOptions.SectionName));

        services.AddSingleton<AuditSaveChangesInterceptor>();

        if (configureDefaultSqlServer)
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is required.");

            services.AddDbContext<RiskOpsDbContext>((sp, options) =>
            {
                options.UseSqlServer(connectionString, sql =>
                {
                    sql.MigrationsAssembly(typeof(RiskOpsDbContext).Assembly.FullName);
                    sql.CommandTimeout(30);
                    sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
                });
                options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
            });
        }

        services.AddScoped<IRiskOpsDbContext>(sp => sp.GetRequiredService<RiskOpsDbContext>());

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequiredLength = 10;
            options.Password.RequireDigit = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.User.RequireUniqueEmail = true;
        })
        .AddRoles<ApplicationRole>()
        .AddEntityFrameworkStores<RiskOpsDbContext>()
        .AddDefaultTokenProviders();

        services.AddMemoryCache();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IUserSessionValidator, UserSessionValidator>();
        services.AddScoped<IUserDirectoryService, UserDirectoryService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<BackgroundEmailDispatcher>();
        services.AddSingleton<IEmailQueue>(sp => sp.GetRequiredService<BackgroundEmailDispatcher>());
        services.AddHostedService(sp => sp.GetRequiredService<BackgroundEmailDispatcher>());
        services.AddScoped<IReportService, QuestPdfReportService>();
        services.AddScoped<DataSeeder>();

        var storageProvider = configuration.GetValue<string>($"{StorageOptions.SectionName}:Provider") ?? "Local";
        if (string.Equals(storageProvider, "AzureBlob", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IFileStorageService, AzureBlobStorageService>();
        }
        else
        {
            services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        }

        services.AddHostedService<OverdueEscalationBackgroundService>();

        return services;
    }
}

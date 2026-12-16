using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using RiskOps.Api.Middleware;
using RiskOps.Api.Services;
using RiskOps.Application;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Infrastructure;
using RiskOps.Infrastructure.Persistence;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Suppress Server: Kestrel banner and bound global request body size above multipart upload cap (12 MB endpoint cap).
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 15 * 1024 * 1024;
});

// Drain in-flight requests and PDF renders cleanly on container SIGTERM / App Service recycle.
builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(20);
});

// Structured logging via Serilog (redacts sensitive headers/tokens by design)
builder.Host.UseSerilog((ctx, services, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}"));

// Optional Azure Application Insights telemetry (activated only when connection string is provided)
var aiConnectionString = builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]
                         ?? builder.Configuration["ApplicationInsights:ConnectionString"];
if (!string.IsNullOrWhiteSpace(aiConnectionString))
{
    builder.Services.AddApplicationInsightsTelemetry(opts => opts.ConnectionString = aiConnectionString);
}

var skipDefaultSqlServer = builder.Configuration.GetValue<bool>("Testing:UseCustomDbProvider");

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddRiskOpsApplication();
builder.Services.AddRiskOpsInfrastructure(builder.Configuration, configureDefaultSqlServer: !skipDefaultSqlServer);

// Authentication: JWT Bearer (short-lived access token in memory + HttpOnly refresh cookie)
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey) ||
    jwtOptions.SigningKey.Length < 32 ||
    jwtOptions.SigningKey.Contains("REPLACE_WITH", StringComparison.OrdinalIgnoreCase) ||
    jwtOptions.SigningKey.Contains("GENERATE_RANDOM", StringComparison.OrdinalIgnoreCase) ||
    jwtOptions.SigningKey.Contains("CHANGEME", StringComparison.OrdinalIgnoreCase) ||
    jwtOptions.SigningKey.Distinct().Count() < 8)
{
    throw new InvalidOperationException(
        "Jwt:SigningKey must be a high-entropy secret (min 32 characters, non-placeholder) set via user-secrets, " +
        "Key Vault, or environment variable (Jwt__SigningKey). Run scripts/setup-dev-secrets.ps1 for local development.");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
    });

builder.Services.AddAuthorization();

// Controllers with clean string enums in JSON payloads
builder.Services.AddControllers()
    .AddJsonOptions(opts =>
    {
        opts.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// Global RFC 9457 ProblemDetails exception handling
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Strict CORS allowlist (also bound via IOptions<CorsOptions> for Origin CSRF checks in AuthController)
builder.Services.Configure<CorsOptions>(builder.Configuration.GetSection(CorsOptions.SectionName));
var corsOptions = builder.Configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
if (builder.Environment.IsProduction() && corsOptions.AllowedOrigins.Any(o => o.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
{
    Log.Warning("Cors:AllowedOrigins contains an insecure http:// origin in Production. Use HTTPS origins in production.");
}
builder.Services.AddCors(options =>
{
    options.AddPolicy("RiskOpsWeb", policy =>
    {
        policy.WithOrigins(corsOptions.AllowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Request timeouts prevent hung connections from exhausting App Service thread pool workers.
builder.Services.AddRequestTimeouts(options =>
{
    options.DefaultPolicy = new Microsoft.AspNetCore.Http.Timeouts.RequestTimeoutPolicy
    {
        Timeout = TimeSpan.FromSeconds(30)
    };
    options.AddPolicy("reports", TimeSpan.FromSeconds(60));
});

// Opt-in reverse-proxy forwarded headers (enable behind Azure App Service / trusted LB only,
// avoiding spoofable X-Forwarded-For bypass of per-IP rate limiting when exposed directly).
if (builder.Configuration.GetValue<bool>("ReverseProxy:Enabled"))
{
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                                   | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
    });
}

// Per-client partitioned rate limiting on auth (by IP) and file uploads (by authenticated user or IP)
// so one abusive client cannot exhaust the global bucket and lock out other users.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var authLimit = builder.Configuration.GetValue("RateLimiting:AuthPermitPerMinute", 20);
    var uploadLimit = builder.Configuration.GetValue("RateLimiting:UploadPermitPerMinute", 30);

    options.AddPolicy("auth", httpContext =>
    {
        var ipKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter($"auth:{ipKey}", _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = authLimit,
            QueueLimit = 0
        });
    });

    options.AddPolicy("uploads", httpContext =>
    {
        var subject = httpContext.User.FindFirst("sub")?.Value
                      ?? httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                      ?? httpContext.Connection.RemoteIpAddress?.ToString()
                      ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter($"uploads:{subject}", _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = uploadLimit,
            QueueLimit = 0
        });
    });
});

// Native ASP.NET Core OpenAPI 3.1 + Bearer security scheme
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info = new OpenApiInfo
        {
            Title = "RiskOps Enterprise Property Risk Intelligence API",
            Version = "v1",
            Description = "REST API for facility asset inventory, digital inspections, explainable 5×5 risk scoring, corrective actions (CAPA), reporting, and immutable audit logging."
        };
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Paste the short-lived JWT access token from POST /api/v1/auth/login."
        };
        return Task.CompletedTask;
    });

    // Attach Bearer security requirement to authorized endpoints so Swagger UI sends the Authorization header.
    options.AddOperationTransformer((operation, context, _) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var hasAuthorize = metadata.OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Any();
        var allowsAnonymous = metadata.OfType<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Any();
        if (hasAuthorize && !allowsAnonymous)
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }
        return Task.CompletedTask;
    });
});

// Health checks (liveness + database readiness)
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
    .AddDbContextCheck<RiskOpsDbContext>("database", failureStatus: HealthStatus.Unhealthy, tags: ["ready"]);

var app = builder.Build();

if (builder.Configuration.GetValue<bool>("ReverseProxy:Enabled"))
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseSerilogRequestLogging(opts =>
{
    // Log path only (no query strings) to avoid recording filter PII or identifiers in access logs.
    opts.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0} ms";
    opts.GetLevel = (ctx, _, ex) =>
        ex is not null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
        : ctx.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Debug
        : Serilog.Events.LogEventLevel.Information;
});
app.UseExceptionHandler();
app.UseRequestTimeouts();

if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/openapi/v1.json", "RiskOps API v1");
        c.RoutePrefix = "swagger";
        c.DocumentTitle = "RiskOps API Documentation";
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors("RiskOpsWeb");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

static Task WriteSafeHealthResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json; charset=utf-8";
    var payload = new
    {
        status = report.Status.ToString(),
        totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 1)
        })
    };
    return context.Response.WriteAsJsonAsync(payload);
}

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("live"),
    ResponseWriter = WriteSafeHealthResponse
}).AllowAnonymous();

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("ready"),
    ResponseWriter = WriteSafeHealthResponse
}).AllowAnonymous();

// Apply pending migrations & seed demo data when explicitly enabled (never run silently on prod without flag)
var autoMigrate = builder.Configuration.GetValue<bool>("Database:AutoMigrateOnStartup");
var seedEnabled = builder.Configuration.GetValue<bool>("Seed:Enabled");
var allowSeedInProd = builder.Configuration.GetValue<bool>("Seed:AllowInProduction");
if (app.Environment.IsProduction() && seedEnabled && !allowSeedInProd)
{
    throw new InvalidOperationException(
        "Seed:Enabled cannot be true in Production unless Seed:AllowInProduction is explicitly set to true.");
}

if (autoMigrate || seedEnabled)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    try
    {
        if (autoMigrate)
        {
            var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
            if (db.Database.IsSqlServer())
                await db.Database.MigrateAsync();
        }

        var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
        await seeder.SeedDemoDataAsync();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Database initialization or seeding failed on startup.");
        if (builder.Configuration.GetValue<bool>("Database:FailFastOnStartupError", true))
            throw;
    }
}

app.Run();

public partial class Program;

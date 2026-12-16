using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Workflows;
using RiskOps.Infrastructure.Identity;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Infrastructure.Services;

public sealed class TokenService : ITokenService
{
    private readonly JwtOptions _options;

    public TokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
        if (string.IsNullOrWhiteSpace(_options.SigningKey) || _options.SigningKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey must be configured and at least 32 characters long.");
        }
    }

    public string GenerateAccessToken(UserSummaryInfo user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new("org_id", user.OrganizationId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        foreach (var role in user.Roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddMinutes(_options.AccessTokenMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        var raw = Convert.ToBase64String(randomBytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
        var hash = HashRefreshToken(raw);
        var expiresAt = DateTime.UtcNow.AddDays(_options.RefreshTokenDays);
        return (raw, hash, expiresAt);
    }

    public string HashRefreshToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(bytes);
    }
}

public sealed class UserDirectoryService : IUserDirectoryService
{
    private readonly RiskOpsDbContext _db;

    public UserDirectoryService(RiskOpsDbContext db)
    {
        _db = db;
    }

    public async Task<Dictionary<Guid, UserSummaryInfo>> GetUsersByIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var distinct = userIds.Distinct().ToList();
        if (distinct.Count == 0) return new Dictionary<Guid, UserSummaryInfo>();

        var users = await _db.Users
            .AsNoTracking()
            .Where(u => distinct.Contains(u.Id))
            .ToListAsync(cancellationToken);

        var roleRows = await (
            from ur in _db.UserRoles.AsNoTracking()
            join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where distinct.Contains(ur.UserId)
            select new { ur.UserId, r.Name }
        ).ToListAsync(cancellationToken);

        var rolesLookup = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Where(x => x.Name != null).Select(x => x.Name!).Order().ToList());

        return users.ToDictionary(
            u => u.Id,
            u => new UserSummaryInfo(
                u.Id,
                u.OrganizationId,
                u.Email ?? string.Empty,
                u.FullName,
                u.JobTitle,
                u.IsActive,
                rolesLookup.GetValueOrDefault(u.Id, [])));
    }

    public async Task<UserSummaryInfo?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var map = await GetUsersByIdsAsync([userId], cancellationToken);
        return map.GetValueOrDefault(userId);
    }

    public async Task<IReadOnlyList<UserSummaryInfo>> ListOrganizationUsersAsync(
        Guid organizationId,
        CancellationToken cancellationToken = default)
    {
        var ids = await _db.Users
            .AsNoTracking()
            .Where(u => u.OrganizationId == organizationId)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        var map = await GetUsersByIdsAsync(ids, cancellationToken);
        return map.Values.OrderBy(u => u.FullName).ToList();
    }

    public async Task<bool> UserExistsInOrganizationAsync(
        Guid userId,
        Guid organizationId,
        CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.OrganizationId == organizationId && u.IsActive, cancellationToken);
    }

    public async Task<HashSet<Guid>> GetExistingActiveUserIdsAsync(
        IEnumerable<Guid> userIds,
        Guid organizationId,
        CancellationToken cancellationToken = default)
    {
        var distinct = userIds.Distinct().ToList();
        if (distinct.Count == 0) return [];
        var found = await _db.Users
            .AsNoTracking()
            .Where(u => u.OrganizationId == organizationId && u.IsActive && distinct.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }
}

public sealed class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private static readonly HashSet<string> RedactedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwordHash", "currentPassword", "newPassword", "token", "refreshToken", "accessToken", "signingKey", "secret"
    };

    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public AuditService(RiskOpsDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task LogAsync(
        string actionType,
        string entityType,
        string entityId,
        Guid? facilityId = null,
        object? previousValue = null,
        object? newValue = null,
        object? metadata = null,
        Guid? organizationIdOverride = null,
        Guid? userIdOverride = null,
        string? userEmailOverride = null,
        CancellationToken cancellationToken = default)
    {
        var entry = new AuditLog
        {
            OrganizationId = organizationIdOverride ?? (_currentUser.IsAuthenticated ? _currentUser.OrganizationId : null),
            FacilityId = facilityId,
            UserId = userIdOverride ?? (_currentUser.IsAuthenticated ? _currentUser.UserId : null),
            UserEmail = userEmailOverride ?? _currentUser.Email,
            ActionType = actionType,
            EntityType = entityType,
            EntityId = entityId,
            PreviousValueJson = SerializeSanitized(previousValue),
            NewValueJson = SerializeSanitized(newValue),
            MetadataJson = SerializeSanitized(metadata),
            CorrelationId = _currentUser.CorrelationId,
            IpAddress = _currentUser.IpAddress,
            OccurredAt = DateTime.UtcNow
        };

        _db.AuditLogs.Add(entry);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static string? SerializeSanitized(object? value)
    {
        if (value is null) return null;
        var json = JsonSerializer.Serialize(value, JsonOptions);
        using var doc = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(RedactElement(doc.RootElement), JsonOptions);
    }

    private static object? RedactElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(
                p => p.Name,
                p => RedactedFields.Contains(p.Name) ? "[REDACTED]" : RedactElement(p.Value)),
            JsonValueKind.Array => element.EnumerateArray().Select(RedactElement).ToList(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }
}

/// <summary>
/// Periodically identifies overdue corrective actions and bumps escalation tier (1/2/3)
/// while writing ActionHistory and AuditLog events idempotently.
/// </summary>
public sealed class OverdueEscalationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OverdueEscalationOptions _options;
    private readonly ILogger<OverdueEscalationBackgroundService> _logger;

    public OverdueEscalationBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<OverdueEscalationOptions> options,
        ILogger<OverdueEscalationBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled) return;

        // Initial small delay so app startup/migrations finish first
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunEscalationPassAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Overdue escalation background pass failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, _options.IntervalMinutes)), stoppingToken);
        }
    }

    public async Task<int> RunEscalationPassAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        var now = DateTime.UtcNow;

        // Load per-org escalation policies once per pass (defaults: Tier1=7d, Tier2=14d)
        var policies = await db.EscalationPolicies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToDictionaryAsync(p => p.OrganizationId, cancellationToken);

        // Filter at the SQL level so healthy on-time actions are never loaded into memory.
        var candidates = await db.CorrectiveActions
            .IgnoreQueryFilters()
            .Where(a => a.Status != CorrectiveActionStatus.Completed &&
                        a.Status != CorrectiveActionStatus.Cancelled &&
                        (a.DueDate < now || a.IsOverdue))
            .ToListAsync(cancellationToken);

        var updated = 0;
        var escalationsToNotify = new List<CorrectiveAction>();

        foreach (var action in candidates)
        {
            var policy = policies.GetValueOrDefault(action.OrganizationId);
            var t1 = policy?.Tier1MaxDays ?? 7;
            var t2 = policy?.Tier2MaxDays ?? 14;

            var isOverdue = CorrectiveActionWorkflow.IsOverdue(action.Status, action.DueDate, now);
            var level = CorrectiveActionWorkflow.CalculateEscalationLevel(action.Status, action.DueDate, now, t1, t2);

            if (action.IsOverdue == isOverdue && action.EscalationLevel == level)
                continue;

            var previousLevel = action.EscalationLevel;
            action.IsOverdue = isOverdue;
            action.EscalationLevel = level;
            if (level > previousLevel)
            {
                action.LastEscalatedAt = now;
                escalationsToNotify.Add(action);
                db.AuditLogs.Add(new AuditLog
                {
                    OrganizationId = action.OrganizationId,
                    FacilityId = action.FacilityId,
                    UserEmail = "system@riskops.internal",
                    ActionType = "CorrectiveAction.OverdueEscalated",
                    EntityType = nameof(CorrectiveAction),
                    EntityId = action.Id.ToString(),
                    PreviousValueJson = JsonSerializer.Serialize(new { isOverdue = !isOverdue && previousLevel > 0, escalationLevel = previousLevel }),
                    NewValueJson = JsonSerializer.Serialize(new { isOverdue, escalationLevel = level, dueDate = action.DueDate }),
                    MetadataJson = JsonSerializer.Serialize(new { actionCode = action.ActionCode, tier = level }),
                    OccurredAt = now
                });
            }

            updated++;
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Overdue escalation pass updated {Count} corrective actions.", updated);
        }

        if (escalationsToNotify.Count > 0)
        {
            var notifier = scope.ServiceProvider.GetRequiredService<INotificationService>();
            foreach (var action in escalationsToNotify)
            {
                var severity = action.EscalationLevel >= 3 ? NotificationSeverity.Critical : NotificationSeverity.Warning;
                var msg = $"{action.ActionCode} ('{action.Title}') escalated to overdue Tier {action.EscalationLevel} (due {action.DueDate:yyyy-MM-dd}).";
                var link = $"/actions/{action.Id}";
                var title = $"Escalation Tier {action.EscalationLevel}: {action.ActionCode}";

                var directRecipients = new List<Guid>();
                if (action.AssignedToUserId.HasValue) directRecipients.Add(action.AssignedToUserId.Value);

                var fmIds = await db.FacilityManagers
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(fm => fm.OrganizationId == action.OrganizationId && fm.FacilityId == action.FacilityId)
                    .Select(fm => fm.UserId)
                    .ToListAsync(cancellationToken);
                directRecipients.AddRange(fmIds);

                await notifier.NotifyUsersAsync(action.OrganizationId, directRecipients, NotificationType.ActionEscalated, severity, title, msg, link, null, cancellationToken);

                if (action.EscalationLevel >= 2)
                {
                    var roles = action.EscalationLevel >= 3
                        ? new[] { RoleNames.RiskEngineer, RoleNames.Management, RoleNames.Administrator }
                        : new[] { RoleNames.RiskEngineer };
                    await notifier.NotifyRoleMembersAsync(action.OrganizationId, roles, NotificationType.ActionEscalated, severity, title, msg, link, null, null, cancellationToken);
                }
            }
        }

        // Bound RefreshTokens table growth by purging tokens expired/revoked more than 30 days ago.
        var tokenCutoff = now.AddDays(-30);
        var pruned = await db.RefreshTokens
            .Where(t => t.ExpiresAt < tokenCutoff || (t.RevokedAt != null && t.RevokedAt < tokenCutoff))
            .ExecuteDeleteAsync(cancellationToken);
        if (pruned > 0)
        {
            _logger.LogInformation("Pruned {Count} expired/revoked refresh tokens.", pruned);
        }

        // Bound IdempotencyRecords table growth (24-hour retention window).
        var idempotencyCutoff = now.AddHours(-24);
        var prunedIdempotency = await db.IdempotencyRecords
            .IgnoreQueryFilters()
            .Where(r => r.CreatedAt < idempotencyCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        if (prunedIdempotency > 0)
        {
            _logger.LogInformation("Pruned {Count} expired idempotency records.", prunedIdempotency);
        }

        return updated;
    }
}

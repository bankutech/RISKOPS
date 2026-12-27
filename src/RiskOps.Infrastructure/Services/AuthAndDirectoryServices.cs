using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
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
            new("security_stamp", user.SecurityStamp ?? string.Empty),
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

public sealed class UserSessionValidator : IUserSessionValidator
{
    private sealed record CachedSessionState(bool IsActive, string SecurityStamp);

    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);
    private readonly RiskOpsDbContext _db;
    private readonly IMemoryCache _cache;

    public UserSessionValidator(RiskOpsDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<bool> IsSessionValidAsync(
        Guid userId,
        string? tokenSecurityStamp,
        CancellationToken cancellationToken = default)
    {
        var key = CacheKey(userId);
        if (!_cache.TryGetValue(key, out CachedSessionState? state))
        {
            var row = await _db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.IsActive, u.SecurityStamp })
                .FirstOrDefaultAsync(cancellationToken);

            state = row is null
                ? new CachedSessionState(false, string.Empty)
                : new CachedSessionState(row.IsActive, row.SecurityStamp ?? string.Empty);

            _cache.Set(key, state, CacheTtl);
        }

        if (state is null || !state.IsActive)
            return false;

        if (string.IsNullOrEmpty(state.SecurityStamp))
            return true;

        return string.Equals(tokenSecurityStamp, state.SecurityStamp, StringComparison.Ordinal);
    }

    public void InvalidateUser(Guid userId) => _cache.Remove(CacheKey(userId));

    private static string CacheKey(Guid userId) => $"auth-session:{userId:N}";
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

        // Distributed coordination for multi-instance SQL Server deployments:
        // acquire an exclusive session-scoped application lock so only one instance executes a pass.
        var useSqlAppLock = db.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true;
        var lockAcquired = false;
        if (useSqlAppLock)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
            lockAcquired = await TryAcquireSqlAppLockAsync(db, "RiskOps.OverdueEscalationPass", cancellationToken);
            if (!lockAcquired)
            {
                _logger.LogDebug("Skipping overdue escalation pass because another instance holds the distributed lock.");
                await db.Database.CloseConnectionAsync();
                return 0;
            }
        }

        try
        {
            return await ExecuteEscalationPassCoreAsync(scope, db, cancellationToken);
        }
        finally
        {
            if (useSqlAppLock)
            {
                try
                {
                    if (lockAcquired)
                        await ReleaseSqlAppLockAsync(db, "RiskOps.OverdueEscalationPass", CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to release SQL Server application lock cleanly.");
                }
                finally
                {
                    await db.Database.CloseConnectionAsync();
                }
            }
        }
    }

    private static async Task<bool> TryAcquireSqlAppLockAsync(RiskOpsDbContext db, string resource, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Session',
                @LockTimeout = 0;
            SELECT @result;
            """;
        var param = cmd.CreateParameter();
        param.ParameterName = "@resource";
        param.Value = resource;
        cmd.Parameters.Add(param);
        var resultObj = await cmd.ExecuteScalarAsync(ct);
        var code = resultObj is int i ? i : Convert.ToInt32(resultObj);
        return code >= 0;
    }

    private static async Task ReleaseSqlAppLockAsync(RiskOpsDbContext db, string resource, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            EXEC sp_releaseapplock
                @Resource = @resource,
                @LockOwner = 'Session';
            """;
        var param = cmd.CreateParameter();
        param.ParameterName = "@resource";
        param.Value = resource;
        cmd.Parameters.Add(param);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<int> ExecuteEscalationPassCoreAsync(IServiceScope scope, RiskOpsDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var policies = await db.EscalationPolicies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToDictionaryAsync(p => p.OrganizationId, cancellationToken);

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
            var escalatedFacilityIds = escalationsToNotify.Select(a => a.FacilityId).Distinct().ToList();
            var fmLookup = (await db.FacilityManagers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(fm => escalatedFacilityIds.Contains(fm.FacilityId))
                .Select(fm => new { fm.OrganizationId, fm.FacilityId, fm.UserId })
                .ToListAsync(cancellationToken))
                .GroupBy(x => (x.OrganizationId, x.FacilityId))
                .ToDictionary(g => g.Key, g => g.Select(x => x.UserId).ToList());

            var notifier = scope.ServiceProvider.GetRequiredService<INotificationService>();
            foreach (var action in escalationsToNotify)
            {
                var severity = action.EscalationLevel >= 3 ? NotificationSeverity.Critical : NotificationSeverity.Warning;
                var msg = $"{action.ActionCode} ('{action.Title}') escalated to overdue Tier {action.EscalationLevel} (due {action.DueDate:yyyy-MM-dd}).";
                var link = $"/actions/{action.Id}";
                var title = $"Escalation Tier {action.EscalationLevel}: {action.ActionCode}";

                var directRecipients = new List<Guid>();
                if (action.AssignedToUserId.HasValue) directRecipients.Add(action.AssignedToUserId.Value);
                if (fmLookup.TryGetValue((action.OrganizationId, action.FacilityId), out var fmIds))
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

        var overduePermits = await db.ImpairmentPermits
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.Status == ImpairmentStatus.Active && p.ExpectedRestoreAt < now)
            .ToListAsync(cancellationToken);

        if (overduePermits.Count > 0)
        {
            var permitIds = overduePermits.Select(p => p.Id.ToString()).ToList();
            var alertWindowCutoff = now.AddHours(-8);
            var alertedPermitIds = (await db.AuditLogs
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(al => al.ActionType == "ImpairmentPermit.OverdueEscalated"
                             && al.OccurredAt >= alertWindowCutoff
                             && permitIds.Contains(al.EntityId))
                .Select(al => al.EntityId)
                .Distinct()
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var unalerted = overduePermits.Where(p => !alertedPermitIds.Contains(p.Id.ToString())).ToList();
            if (unalerted.Count > 0)
            {
                var permitFacIds = unalerted.Select(p => p.FacilityId).Distinct().ToList();
                var permitFmLookup = (await db.FacilityManagers
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(fm => permitFacIds.Contains(fm.FacilityId))
                    .Select(fm => new { fm.OrganizationId, fm.FacilityId, fm.UserId })
                    .ToListAsync(cancellationToken))
                    .GroupBy(x => (x.OrganizationId, x.FacilityId))
                    .ToDictionary(g => g.Key, g => g.Select(x => x.UserId).ToList());

                foreach (var permit in unalerted)
                {
                    db.AuditLogs.Add(new AuditLog
                    {
                        OrganizationId = permit.OrganizationId,
                        FacilityId = permit.FacilityId,
                        UserEmail = "system@riskops.internal",
                        ActionType = "ImpairmentPermit.OverdueEscalated",
                        EntityType = nameof(ImpairmentPermit),
                        EntityId = permit.Id.ToString(),
                        MetadataJson = JsonSerializer.Serialize(new { permitCode = permit.PermitCode, expectedRestoreAt = permit.ExpectedRestoreAt }),
                        OccurredAt = now
                    });
                }
                await db.SaveChangesAsync(cancellationToken);

                var notifier = scope.ServiceProvider.GetRequiredService<INotificationService>();
                foreach (var permit in unalerted)
                {
                    var recipients = new List<Guid> { permit.CreatedByUserId };
                    if (permitFmLookup.TryGetValue((permit.OrganizationId, permit.FacilityId), out var fmIds))
                        recipients.AddRange(fmIds);

                    var title = $"Overdue Red-Tag Permit: {permit.PermitCode}";
                    var msg = $"'{permit.SystemAffected}' exceeded expected restoration window ({permit.ExpectedRestoreAt:yyyy-MM-dd HH:mm} UTC). Verify fire-watch coverage or restore service.";
                    await notifier.NotifyUsersAsync(permit.OrganizationId, recipients, NotificationType.ImpairmentAlert, NotificationSeverity.Critical, title, msg, "/impairments", null, cancellationToken);
                    await notifier.NotifyRoleMembersAsync(permit.OrganizationId, [RoleNames.RiskEngineer, RoleNames.Administrator, RoleNames.Management], NotificationType.ImpairmentAlert, NotificationSeverity.Critical, title, msg, "/impairments", null, null, cancellationToken);
                }

                updated += unalerted.Count;
            }
        }

        var tokenCutoff = now.AddDays(-30);
        var pruned = await db.RefreshTokens
            .Where(t => t.ExpiresAt < tokenCutoff || (t.RevokedAt != null && t.RevokedAt < tokenCutoff))
            .ExecuteDeleteAsync(cancellationToken);
        if (pruned > 0)
        {
            _logger.LogInformation("Pruned {Count} expired/revoked refresh tokens.", pruned);
        }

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

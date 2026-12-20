using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Infrastructure.Services;

public sealed class NotificationService : INotificationService
{
    private readonly RiskOpsDbContext _db;
    private readonly IAuditService _audit;

    public NotificationService(RiskOpsDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task NotifyUsersAsync(
        Guid organizationId,
        IEnumerable<Guid> recipientUserIds,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? linkUrl = null,
        Guid? createdByUserId = null,
        CancellationToken cancellationToken = default)
    {
        var candidates = recipientUserIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (candidates.Count == 0) return;

        var activeIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.OrganizationId == organizationId && u.IsActive && candidates.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        if (activeIds.Count == 0) return;

        var prefs = await _db.NotificationPreferences
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.OrganizationId == organizationId && activeIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, cancellationToken);

        var safeLink = SanitizeLinkUrl(linkUrl);
        var cleanTitle = Truncate(title.Trim(), 160);
        var cleanMessage = Truncate(message.Trim(), 1000);
        var now = DateTime.UtcNow;

        var rows = new List<Notification>(activeIds.Count);
        foreach (var uid in activeIds)
        {
            if (prefs.TryGetValue(uid, out var pref) && !IsTypeEnabled(pref, type))
                continue;

            rows.Add(new Notification
            {
                OrganizationId = organizationId,
                RecipientUserId = uid,
                CreatedByUserId = createdByUserId,
                Type = type,
                Severity = severity,
                Title = cleanTitle,
                Message = cleanMessage,
                LinkUrl = safeLink,
                IsRead = false,
                CreatedAt = now
            });
        }

        if (rows.Count == 0) return;
        _db.Notifications.AddRange(rows);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task NotifyRoleMembersAsync(
        Guid organizationId,
        IEnumerable<string> roleNames,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? linkUrl = null,
        Guid? excludeUserId = null,
        Guid? createdByUserId = null,
        CancellationToken cancellationToken = default)
    {
        var roleList = roleNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (roleList.Count == 0) return;

        var recipientIds = await (
            from u in _db.Users.AsNoTracking()
            join ur in _db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
            join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where u.OrganizationId == organizationId && u.IsActive && r.Name != null && roleList.Contains(r.Name)
            select u.Id
        ).Distinct().ToListAsync(cancellationToken);

        if (excludeUserId.HasValue)
            recipientIds.RemoveAll(id => id == excludeUserId.Value);

        await NotifyUsersAsync(organizationId, recipientIds, type, severity, title, message, linkUrl, createdByUserId, cancellationToken);
    }

    public async Task<int> BroadcastAnnouncementAsync(
        Guid organizationId,
        Guid senderUserId,
        string title,
        string message,
        NotificationSeverity severity,
        string? linkUrl = null,
        CancellationToken cancellationToken = default)
    {
        var activeIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.OrganizationId == organizationId && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        if (activeIds.Count == 0) return 0;

        var recipients = severity == NotificationSeverity.Critical
            ? activeIds
            : activeIds.Except(
                await _db.NotificationPreferences
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(p => p.OrganizationId == organizationId && !p.AnnouncementsEnabled && activeIds.Contains(p.UserId))
                    .Select(p => p.UserId)
                    .ToListAsync(cancellationToken)).ToList();
        var safeLink = SanitizeLinkUrl(linkUrl);
        var cleanTitle = Truncate(title.Trim(), 160);
        var cleanMessage = Truncate(message.Trim(), 1000);
        var now = DateTime.UtcNow;

        foreach (var uid in recipients)
        {
            _db.Notifications.Add(new Notification
            {
                OrganizationId = organizationId,
                RecipientUserId = uid,
                CreatedByUserId = senderUserId,
                Type = NotificationType.Announcement,
                Severity = severity,
                Title = cleanTitle,
                Message = cleanMessage,
                LinkUrl = safeLink,
                IsRead = false,
                CreatedAt = now
            });
        }

        if (recipients.Count > 0)
            await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("Notification.AnnouncementBroadcast", "Notification", organizationId.ToString(),
            newValue: new { title = cleanTitle, severity, recipientCount = recipients.Count },
            cancellationToken: cancellationToken);

        return recipients.Count;
    }

    public static bool IsTypeEnabled(NotificationPreference pref, NotificationType type) => type switch
    {
        NotificationType.InspectionAssigned or NotificationType.InspectionSubmitted or NotificationType.InspectionReviewed
            => pref.InspectionAssignmentsEnabled,
        NotificationType.ActionAssigned or NotificationType.ActionSubmitted or NotificationType.ActionVerified or NotificationType.ActionReopened
            => pref.ActionAssignmentsEnabled,
        NotificationType.ActionEscalated or NotificationType.ImpairmentAlert => pref.EscalationAlertsEnabled,
        NotificationType.Announcement => pref.AnnouncementsEnabled,
        _ => true
    };

    private static string? SanitizeLinkUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return trimmed.StartsWith('/') && !trimmed.StartsWith("//") ? Truncate(trimmed, 300) : null;
    }

    private static string Truncate(string s, int maxLen) => s.Length <= maxLen ? s : s[..maxLen];
}

using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public sealed class NotificationsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _notifications;

    public NotificationsController(
        RiskOpsDbContext db,
        ICurrentUserService currentUser,
        INotificationService notifications)
    {
        _db = db;
        _currentUser = currentUser;
        _notifications = notifications;
    }

    [HttpGet]
    public async Task<ActionResult<NotificationListResponse>> GetNotifications(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = _db.Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == _currentUser.UserId);

        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead, cancellationToken);
        var query = unreadOnly ? baseQuery.Where(n => !n.IsRead) : baseQuery;

        var total = await query.CountAsync(cancellationToken);
        var pageSize = Math.Clamp(pageQuery.PageSize, 1, 100);
        var page = Math.Max(1, pageQuery.Page);
        var totalPages = total == 0 ? 1 : (int)Math.Ceiling(total / (double)pageSize);

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto(
                n.Id, n.Type, n.Severity, n.Title, n.Message, n.LinkUrl,
                n.IsRead, n.ReadAt, n.CreatedAt))
            .ToListAsync(cancellationToken);

        return Ok(new NotificationListResponse(
            items, page, pageSize, total, totalPages,
            page > 1, page < totalPages, unreadCount));
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountResponse>> GetUnreadCount(CancellationToken cancellationToken)
    {
        var count = await _db.Notifications.AsNoTracking()
            .CountAsync(n => n.RecipientUserId == _currentUser.UserId && !n.IsRead, cancellationToken);
        return Ok(new UnreadCountResponse(count));
    }

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<NotificationDto>> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var notification = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.RecipientUserId == _currentUser.UserId, cancellationToken)
            ?? throw new NotFoundException("Notification", id);

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new NotificationDto(
            notification.Id, notification.Type, notification.Severity, notification.Title,
            notification.Message, notification.LinkUrl, notification.IsRead, notification.ReadAt,
            notification.CreatedAt));
    }

    [HttpPost("read-all")]
    public async Task<ActionResult<object>> MarkAllRead(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var updated = await _db.Notifications
            .Where(n => n.RecipientUserId == _currentUser.UserId && !n.IsRead)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, now), cancellationToken);
        return Ok(new { updated });
    }

    [HttpGet("preferences")]
    public async Task<ActionResult<NotificationPreferenceDto>> GetPreferences(CancellationToken cancellationToken)
    {
        var pref = await _db.NotificationPreferences.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == _currentUser.UserId, cancellationToken);

        if (pref is null)
            return Ok(new NotificationPreferenceDto(true, true, true, true, null));

        return Ok(new NotificationPreferenceDto(
            pref.InspectionAssignmentsEnabled,
            pref.ActionAssignmentsEnabled,
            pref.EscalationAlertsEnabled,
            pref.AnnouncementsEnabled,
            pref.UpdatedAt));
    }

    [HttpPut("preferences")]
    public async Task<ActionResult<NotificationPreferenceDto>> UpdatePreferences(
        [FromBody] UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var pref = await _db.NotificationPreferences
            .FirstOrDefaultAsync(p => p.UserId == _currentUser.UserId, cancellationToken);

        if (pref is null)
        {
            pref = new NotificationPreference
            {
                OrganizationId = _currentUser.OrganizationId,
                UserId = _currentUser.UserId
            };
            _db.NotificationPreferences.Add(pref);
        }

        pref.InspectionAssignmentsEnabled = request.InspectionAssignmentsEnabled;
        pref.ActionAssignmentsEnabled = request.ActionAssignmentsEnabled;
        pref.EscalationAlertsEnabled = request.EscalationAlertsEnabled;
        pref.AnnouncementsEnabled = request.AnnouncementsEnabled;
        pref.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new NotificationPreferenceDto(
            pref.InspectionAssignmentsEnabled,
            pref.ActionAssignmentsEnabled,
            pref.EscalationAlertsEnabled,
            pref.AnnouncementsEnabled,
            pref.UpdatedAt));
    }

    [HttpPost("announcements")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<BroadcastAnnouncementResponse>> BroadcastAnnouncement(
        [FromBody] BroadcastAnnouncementRequest request,
        [FromServices] IValidator<BroadcastAnnouncementRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var count = await _notifications.BroadcastAnnouncementAsync(
            _currentUser.OrganizationId,
            _currentUser.UserId,
            request.Title,
            request.Message,
            request.Severity,
            request.LinkUrl,
            cancellationToken);

        return Ok(new BroadcastAnnouncementResponse(count));
    }
}

using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Application.DTOs;
using RiskOps.Application.Services;
using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Workflows;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/impairments")]
[Authorize]
public sealed class ImpairmentsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;

    public ImpairmentsController(
        RiskOpsDbContext db,
        ICurrentUserService currentUser,
        IFacilityAccessService facilityAccess,
        IUserDirectoryService userDirectory,
        IAuditService audit,
        INotificationService notifications)
    {
        _db = db;
        _currentUser = currentUser;
        _facilityAccess = facilityAccess;
        _userDirectory = userDirectory;
        _audit = audit;
        _notifications = notifications;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<ImpairmentPermitDto>>> GetImpairments(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] Guid? facilityId,
        [FromQuery] ImpairmentStatus? status,
        [FromQuery] bool? overdueOnly,
        CancellationToken cancellationToken)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        var query = _db.ImpairmentPermits.AsNoTracking()
            .Include(p => p.Facility)
            .Include(p => p.Asset)
            .AsQueryable();

        if (facilityId.HasValue)
        {
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);
            query = query.Where(p => p.FacilityId == facilityId.Value);
        }
        else if (restricted is not null)
        {
            query = query.Where(p => restricted.Contains(p.FacilityId));
        }

        if (status.HasValue) query = query.Where(p => p.Status == status.Value);

        var now = DateTime.UtcNow;
        if (overdueOnly == true)
            query = query.Where(p => p.Status == ImpairmentStatus.Active && p.ExpectedRestoreAt < now);

        if (!string.IsNullOrWhiteSpace(pageQuery.Search))
        {
            var term = pageQuery.Search.Trim().ToLower();
            query = query.Where(p =>
                p.PermitCode.ToLower().Contains(term) ||
                p.SystemAffected.ToLower().Contains(term) ||
                p.Reason.ToLower().Contains(term) ||
                p.Facility.Name.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(p => p.Status == ImpairmentStatus.Active)
            .ThenBy(p => p.ExpectedRestoreAt)
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(p => p.CreatedByUserId)
            .Concat(rows.Where(p => p.RestoredByUserId.HasValue).Select(p => p.RestoredByUserId!.Value));
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, cancellationToken);

        var items = rows.Select(p => MapDto(p, users, now)).ToList();
        return Ok(new PagedResult<ImpairmentPermitDto>(items, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ImpairmentPermitDto>> GetImpairment(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await LoadDtoAsync(id, cancellationToken));
    }

    [HttpPost]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<ImpairmentPermitDto>> CreateImpairment(
        [FromBody] CreateImpairmentPermitRequest request,
        [FromServices] IValidator<CreateImpairmentPermitRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        await _facilityAccess.EnsureFacilityAccessAsync(request.FacilityId, cancellationToken);

        var idempotencyKey = CodeAndConcurrencyHelper.ValidateIdempotencyKey(
            Request.Headers[CodeAndConcurrencyHelper.IdempotencyHeaderName].FirstOrDefault());
        var cached = await CodeAndConcurrencyHelper.FindIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/impairments", idempotencyKey, cancellationToken);
        if (cached is not null)
        {
            Response.Headers["X-Idempotent-Replay"] = "true";
            return new ContentResult { StatusCode = StatusCodes.Status201Created, Content = cached, ContentType = "application/json" };
        }

        if (!await _db.Facilities.AnyAsync(f => f.Id == request.FacilityId, cancellationToken))
            throw new NotFoundException("Facility", request.FacilityId);

        if (request.AssetId.HasValue &&
            !await _db.Assets.AnyAsync(a => a.Id == request.AssetId.Value && a.FacilityId == request.FacilityId, cancellationToken))
        {
            throw new ValidationDomainException("Selected asset must belong to the chosen facility.");
        }

        var now = DateTime.UtcNow;
        var status = request.ActivateImmediately ? ImpairmentStatus.Active : ImpairmentStatus.Scheduled;
        var permit = new ImpairmentPermit
        {
            OrganizationId = _currentUser.OrganizationId,
            PermitCode = string.Empty,
            FacilityId = request.FacilityId,
            AssetId = request.AssetId,
            SystemAffected = request.SystemAffected.Trim(),
            Reason = request.Reason.Trim(),
            Status = status,
            FireWatchAssigned = request.FireWatchAssigned,
            FireWatchOwner = request.FireWatchOwner?.Trim(),
            Precautions = request.Precautions.Trim(),
            ScheduledStartAt = request.ScheduledStartAt.ToUniversalTime(),
            ExpectedRestoreAt = request.ExpectedRestoreAt.ToUniversalTime(),
            ActivatedAt = request.ActivateImmediately ? now : null,
            CreatedByUserId = _currentUser.UserId
        };

        _db.ImpairmentPermits.Add(permit);
        await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
            _db,
            ct => CodeAndConcurrencyHelper.NextImpairmentCodeAsync(_db, _currentUser.OrganizationId, now.Year, ct),
            code => permit.PermitCode = code,
            cancellationToken);

        await _audit.LogAsync("ImpairmentPermit.Created", nameof(ImpairmentPermit), permit.Id.ToString(),
            facilityId: permit.FacilityId,
            newValue: new { permit.PermitCode, permit.SystemAffected, permit.Status, permit.FireWatchAssigned, permit.ExpectedRestoreAt },
            cancellationToken: cancellationToken);

        if (permit.Status == ImpairmentStatus.Active)
            await SendActivationAlertAsync(permit, cancellationToken);

        var dto = await LoadDtoAsync(permit.Id, cancellationToken);
        await CodeAndConcurrencyHelper.StoreIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/impairments", idempotencyKey,
            StatusCodes.Status201Created, dto, cancellationToken);

        return CreatedAtAction(nameof(GetImpairment), new { id = permit.Id }, dto);
    }

    [HttpPost("{id:guid}/activate")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<ImpairmentPermitDto>> Activate(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ActivateImpairmentRequest? request,
        CancellationToken cancellationToken)
    {
        var permit = await _db.ImpairmentPermits.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException("ImpairmentPermit", id);
        await _facilityAccess.EnsureFacilityAccessAsync(permit.FacilityId, cancellationToken);
        CodeAndConcurrencyHelper.EnsureRowVersionMatches(permit.RowVersion, request?.RowVersion);

        var prev = permit.Status;
        ImpairmentWorkflow.EnsureTransition(prev, ImpairmentStatus.Active);
        permit.Status = ImpairmentStatus.Active;
        permit.ActivatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("ImpairmentPermit.Activated", nameof(ImpairmentPermit), permit.Id.ToString(),
            facilityId: permit.FacilityId, previousValue: new { status = prev },
            newValue: new { status = permit.Status, permit.FireWatchAssigned }, cancellationToken: cancellationToken);

        await SendActivationAlertAsync(permit, cancellationToken);
        return Ok(await LoadDtoAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/restore")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<ImpairmentPermitDto>> Restore(
        Guid id,
        [FromBody] RestoreImpairmentRequest request,
        [FromServices] IValidator<RestoreImpairmentRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var permit = await _db.ImpairmentPermits.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException("ImpairmentPermit", id);
        await _facilityAccess.EnsureFacilityAccessAsync(permit.FacilityId, cancellationToken);
        CodeAndConcurrencyHelper.EnsureRowVersionMatches(permit.RowVersion, request.RowVersion);

        var prev = permit.Status;
        ImpairmentWorkflow.EnsureTransition(prev, ImpairmentStatus.Restored);
        permit.Status = ImpairmentStatus.Restored;
        permit.RestoredAt = DateTime.UtcNow;
        permit.RestoredByUserId = _currentUser.UserId;
        permit.RestorationNotes = request.RestorationNotes.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("ImpairmentPermit.Restored", nameof(ImpairmentPermit), permit.Id.ToString(),
            facilityId: permit.FacilityId, previousValue: new { status = prev },
            newValue: new { status = permit.Status, permit.RestorationNotes }, cancellationToken: cancellationToken);

        await _notifications.NotifyRoleMembersAsync(
            _currentUser.OrganizationId, [RoleNames.RiskEngineer, RoleNames.Administrator],
            NotificationType.ImpairmentAlert, NotificationSeverity.Info,
            $"Protection Restored: {permit.PermitCode}",
            $"'{permit.SystemAffected}' has been restored to service: {permit.RestorationNotes}",
            "/impairments", excludeUserId: _currentUser.UserId, createdByUserId: _currentUser.UserId, cancellationToken);

        return Ok(await LoadDtoAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<ImpairmentPermitDto>> Cancel(
        Guid id,
        [FromBody] CancelImpairmentRequest request,
        [FromServices] IValidator<CancelImpairmentRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var permit = await _db.ImpairmentPermits.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException("ImpairmentPermit", id);
        await _facilityAccess.EnsureFacilityAccessAsync(permit.FacilityId, cancellationToken);
        CodeAndConcurrencyHelper.EnsureRowVersionMatches(permit.RowVersion, request.RowVersion);

        var prev = permit.Status;
        ImpairmentWorkflow.EnsureTransition(prev, ImpairmentStatus.Cancelled);
        permit.Status = ImpairmentStatus.Cancelled;
        permit.CancelledAt = DateTime.UtcNow;
        permit.CancellationReason = request.Reason.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("ImpairmentPermit.Cancelled", nameof(ImpairmentPermit), permit.Id.ToString(),
            facilityId: permit.FacilityId, previousValue: new { status = prev },
            newValue: new { status = permit.Status, permit.CancellationReason }, cancellationToken: cancellationToken);

        return Ok(await LoadDtoAsync(id, cancellationToken));
    }

    private Task SendActivationAlertAsync(ImpairmentPermit permit, CancellationToken ct)
    {
        var severity = permit.FireWatchAssigned ? NotificationSeverity.Warning : NotificationSeverity.Critical;
        var watchLabel = permit.FireWatchAssigned ? "Fire watch assigned." : "NO FIRE WATCH ASSIGNED — immediate attention required.";
        return _notifications.NotifyRoleMembersAsync(
            _currentUser.OrganizationId, [RoleNames.RiskEngineer, RoleNames.Administrator, RoleNames.Management],
            NotificationType.ImpairmentAlert, severity,
            $"Red-Tag Active: {permit.PermitCode}",
            $"'{permit.SystemAffected}' is impaired until {permit.ExpectedRestoreAt:yyyy-MM-dd HH:mm} UTC. {watchLabel}",
            "/impairments", excludeUserId: _currentUser.UserId, createdByUserId: _currentUser.UserId, ct);
    }

    private async Task<ImpairmentPermitDto> LoadDtoAsync(Guid id, CancellationToken ct)
    {
        var p = await _db.ImpairmentPermits.AsNoTracking()
            .Include(x => x.Facility)
            .Include(x => x.Asset)
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("ImpairmentPermit", id);
        await _facilityAccess.EnsureFacilityAccessAsync(p.FacilityId, ct);

        var userIds = new List<Guid> { p.CreatedByUserId };
        if (p.RestoredByUserId.HasValue) userIds.Add(p.RestoredByUserId.Value);
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, ct);
        return MapDto(p, users, DateTime.UtcNow);
    }

    private static ImpairmentPermitDto MapDto(ImpairmentPermit p, Dictionary<Guid, UserSummaryInfo> users, DateTime now) => new(
        p.Id, p.PermitCode, p.FacilityId, p.Facility.Code, p.Facility.Name,
        p.AssetId, p.Asset?.AssetTag, p.Asset?.Name,
        p.SystemAffected, p.Reason, p.Status,
        p.FireWatchAssigned, p.FireWatchOwner, p.Precautions,
        p.ScheduledStartAt, p.ExpectedRestoreAt, p.ActivatedAt, p.RestoredAt, p.RestorationNotes,
        p.CancelledAt, p.CancellationReason,
        p.CreatedByUserId, users.GetValueOrDefault(p.CreatedByUserId)?.FullName ?? "Unknown",
        p.RestoredByUserId, p.RestoredByUserId.HasValue ? users.GetValueOrDefault(p.RestoredByUserId.Value)?.FullName : null,
        ImpairmentWorkflow.IsOverdue(p.Status, p.ExpectedRestoreAt, now),
        ImpairmentWorkflow.GetAllowedNextStates(p.Status),
        CodeAndConcurrencyHelper.EncodeRowVersion(p.RowVersion),
        p.CreatedAt);
}

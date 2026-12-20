using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
[Route("api/v1/actions")]
[Authorize]
public sealed class ActionsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;

    public ActionsController(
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

    private async Task<(int Tier1, int Tier2)> GetEscalationThresholdsAsync(CancellationToken ct)
    {
        var policy = await _db.EscalationPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, ct);
        return (policy?.Tier1MaxDays ?? 7, policy?.Tier2MaxDays ?? 14);
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<CorrectiveActionSummaryDto>>> GetActions(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] Guid? facilityId,
        [FromQuery] Guid? riskFindingId,
        [FromQuery] Guid? assignedToUserId,
        [FromQuery] CorrectiveActionStatus? status,
        [FromQuery] ActionPriority? priority,
        [FromQuery] bool? overdueOnly,
        CancellationToken cancellationToken)
    {
        var query = await BuildFilteredQueryAsync(facilityId, riskFindingId, assignedToUserId, status, priority, pageQuery.Search, cancellationToken);
        var now = DateTime.UtcNow;

        if (overdueOnly == true)
        {
            query = query.Where(a =>
                a.Status != CorrectiveActionStatus.Completed &&
                a.Status != CorrectiveActionStatus.Cancelled &&
                a.DueDate < now);
        }

        query = (pageQuery.SortBy?.ToLowerInvariant(), pageQuery.IsDescending) switch
        {
            ("title", true) => query.OrderByDescending(a => a.Title),
            ("title", false) => query.OrderBy(a => a.Title),
            ("priority", true) => query.OrderByDescending(a => a.Priority),
            ("priority", false) => query.OrderBy(a => a.Priority),
            ("status", true) => query.OrderByDescending(a => a.Status),
            ("status", false) => query.OrderBy(a => a.Status),
            ("code", true) => query.OrderByDescending(a => a.ActionCode),
            ("code", false) => query.OrderBy(a => a.ActionCode),
            ("due", true) => query.OrderByDescending(a => a.DueDate),
            _ => query.OrderBy(a => a.DueDate)
        };

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .Include(a => a.DependsOnAction)
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .ToListAsync(cancellationToken);

        var (t1, t2) = await GetEscalationThresholdsAsync(cancellationToken);
        var users = await _userDirectory.GetUsersByIdsAsync(
            rows.Where(a => a.AssignedToUserId.HasValue).Select(a => a.AssignedToUserId!.Value), cancellationToken);

        var items = rows.Select(a => new CorrectiveActionSummaryDto(
            a.Id, a.ActionCode, a.FacilityId, a.Facility.Code, a.Facility.Name,
            a.RiskFindingId, a.RiskFinding.FindingCode, a.RiskFinding.Title, a.RiskFinding.CurrentLevel,
            a.Title, a.Priority, a.Status, a.AssignedToUserId,
            a.AssignedToUserId.HasValue ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName : null,
            a.DueDate, a.ProgressPercent,
            CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now),
            CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now, t1, t2),
            a.CompletedAt, a.CreatedAt,
            a.DependsOnActionId, a.DependsOnAction?.ActionCode, a.DependsOnAction?.Status)).ToList();

        return Ok(new PagedResult<CorrectiveActionSummaryDto>(items, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("export/csv")]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] Guid? facilityId,
        [FromQuery] CorrectiveActionStatus? status,
        [FromQuery] bool? overdueOnly,
        CancellationToken cancellationToken)
    {
        var query = await BuildFilteredQueryAsync(facilityId, null, null, status, null, null, cancellationToken);
        var now = DateTime.UtcNow;
        if (overdueOnly == true)
        {
            query = query.Where(a => a.Status != CorrectiveActionStatus.Completed &&
                                     a.Status != CorrectiveActionStatus.Cancelled && a.DueDate < now);
        }

        const int maxExportRows = 5000;
        var rows = await query
            .OrderBy(a => a.DueDate)
            .Take(maxExportRows)
            .Select(a => new
            {
                a.ActionCode,
                FacilityCode = a.Facility.Code,
                FindingCode = a.RiskFinding.FindingCode,
                a.Title, a.Priority, a.Status, a.AssignedToUserId, a.DueDate, a.ProgressPercent
            })
            .ToListAsync(cancellationToken);
        var users = await _userDirectory.GetUsersByIdsAsync(
            rows.Where(a => a.AssignedToUserId.HasValue).Select(a => a.AssignedToUserId!.Value), cancellationToken);

        var (t1, t2) = await GetEscalationThresholdsAsync(cancellationToken);
        var sb = new StringBuilder();
        sb.AppendLine("ActionCode,FacilityCode,RiskFindingCode,Title,Priority,Status,Assignee,DueDateUtc,ProgressPercent,Overdue,EscalationLevel");
        foreach (var a in rows)
        {
            var owner = a.AssignedToUserId.HasValue ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName : "Unassigned";
            sb.AppendLine(string.Join(',',
                CodeAndConcurrencyHelper.EscapeCsv(a.ActionCode),
                CodeAndConcurrencyHelper.EscapeCsv(a.FacilityCode),
                CodeAndConcurrencyHelper.EscapeCsv(a.FindingCode),
                CodeAndConcurrencyHelper.EscapeCsv(a.Title),
                a.Priority, a.Status,
                CodeAndConcurrencyHelper.EscapeCsv(owner),
                a.DueDate.ToString("O"),
                a.ProgressPercent,
                CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now),
                CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now, t1, t2)));
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv; charset=utf-8", $"riskops-corrective-actions-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> GetAction(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> CreateAction(
        [FromBody] CreateCorrectiveActionRequest request,
        [FromServices] IValidator<CreateCorrectiveActionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var finding = await _db.RiskFindings.FirstOrDefaultAsync(r => r.Id == request.RiskFindingId, cancellationToken)
            ?? throw new NotFoundException("RiskFinding", request.RiskFindingId);

        await _facilityAccess.EnsureFacilityAccessAsync(finding.FacilityId, cancellationToken);

        var idempotencyKey = CodeAndConcurrencyHelper.ValidateIdempotencyKey(
            Request.Headers[CodeAndConcurrencyHelper.IdempotencyHeaderName].FirstOrDefault());
        var cached = await CodeAndConcurrencyHelper.FindIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/actions", idempotencyKey, cancellationToken);
        if (cached is not null)
        {
            Response.Headers["X-Idempotent-Replay"] = "true";
            return new ContentResult { StatusCode = StatusCodes.Status201Created, Content = cached, ContentType = "application/json" };
        }

        if (request.AssignedToUserId.HasValue &&
            !await _userDirectory.UserExistsInOrganizationAsync(request.AssignedToUserId.Value, _currentUser.OrganizationId, cancellationToken))
        {
            throw new ValidationDomainException("Assigned employee was not found in your organization.");
        }

        if (request.DependsOnActionId.HasValue)
        {
            var prereq = await _db.CorrectiveActions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == request.DependsOnActionId.Value && x.FacilityId == finding.FacilityId, cancellationToken)
                ?? throw new ValidationDomainException("Prerequisite action must belong to the same facility and organization.");
            if (prereq.Status == CorrectiveActionStatus.Cancelled)
                throw new ValidationDomainException("Cannot depend on a cancelled corrective action.");
        }

        var (t1, t2) = await GetEscalationThresholdsAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var initialStatus = request.AssignedToUserId.HasValue ? CorrectiveActionStatus.Assigned : CorrectiveActionStatus.Open;
        var dueUtc = request.DueDate.ToUniversalTime();

        var action = new CorrectiveAction
        {
            OrganizationId = _currentUser.OrganizationId,
            ActionCode = string.Empty,
            FacilityId = finding.FacilityId,
            RiskFindingId = finding.Id,
            DependsOnActionId = request.DependsOnActionId,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Priority = request.Priority,
            Status = initialStatus,
            AssignedToUserId = request.AssignedToUserId,
            CreatedByUserId = _currentUser.UserId,
            DueDate = dueUtc,
            ProgressPercent = 0,
            IsOverdue = CorrectiveActionWorkflow.IsOverdue(initialStatus, dueUtc, now),
            EscalationLevel = CorrectiveActionWorkflow.CalculateEscalationLevel(initialStatus, dueUtc, now, t1, t2)
        };

        action.History.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            FromStatus = null,
            ToStatus = initialStatus,
            ChangedByUserId = _currentUser.UserId,
            Comment = initialStatus == CorrectiveActionStatus.Assigned ? "Created and assigned." : "Created in Open status.",
            ChangedAt = now
        });

        if (finding.Status == RiskFindingStatus.Open)
            finding.Status = RiskFindingStatus.InRemediation;

        _db.CorrectiveActions.Add(action);
        await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
            _db,
            ct => CodeAndConcurrencyHelper.NextActionCodeAsync(_db, _currentUser.OrganizationId, now.Year, ct),
            nextCode => action.ActionCode = nextCode,
            cancellationToken);

        await _audit.LogAsync("CorrectiveAction.Created", nameof(CorrectiveAction), action.Id.ToString(),
            facilityId: action.FacilityId,
            newValue: new { action.ActionCode, action.Title, action.Priority, action.Status, action.DueDate, action.AssignedToUserId, action.DependsOnActionId },
            cancellationToken: cancellationToken);

        if (action.AssignedToUserId.HasValue && action.AssignedToUserId.Value != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [action.AssignedToUserId.Value],
                NotificationType.ActionAssigned, NotificationSeverity.Info,
                $"Action Assigned: {action.ActionCode}",
                $"You were assigned '{action.Title}' (due {action.DueDate:yyyy-MM-dd}).",
                $"/actions/{action.Id}", _currentUser.UserId, cancellationToken);
        }

        var dto = await LoadDetailAsync(action.Id, cancellationToken);
        await CodeAndConcurrencyHelper.StoreIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/actions", idempotencyKey,
            StatusCodes.Status201Created, dto, cancellationToken);

        return CreatedAtAction(nameof(GetAction), new { id = action.Id }, dto);
    }

    [HttpPost("{id:guid}/assign")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> Assign(
        Guid id,
        [FromBody] AssignActionRequest request,
        CancellationToken cancellationToken)
    {
        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureFacilityAccessAsync(action.FacilityId, cancellationToken);

        if (!await _userDirectory.UserExistsInOrganizationAsync(request.AssignedToUserId, _currentUser.OrganizationId, cancellationToken))
            throw new ValidationDomainException("Assignee not found in your organization.");

        var prevStatus = action.Status;
        var prevAssignee = action.AssignedToUserId;
        CorrectiveActionWorkflow.EnsureTransition(prevStatus, CorrectiveActionStatus.Assigned);

        action.AssignedToUserId = request.AssignedToUserId;
        action.Status = CorrectiveActionStatus.Assigned;
        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = prevStatus,
            ToStatus = CorrectiveActionStatus.Assigned,
            ChangedByUserId = _currentUser.UserId,
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? "Action assigned." : request.Comment.Trim(),
            ChangedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.Assigned", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId,
            previousValue: new { status = prevStatus, assignedToUserId = prevAssignee },
            newValue: new { status = action.Status, assignedToUserId = action.AssignedToUserId },
            cancellationToken: cancellationToken);

        if (request.AssignedToUserId != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [request.AssignedToUserId],
                NotificationType.ActionAssigned, NotificationSeverity.Info,
                $"Action Assigned: {action.ActionCode}",
                $"You were assigned '{action.Title}' (due {action.DueDate:yyyy-MM-dd}).",
                $"/actions/{action.Id}", _currentUser.UserId, cancellationToken);
        }

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/start")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager},{RoleNames.MaintenanceEngineer}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> Start(Guid id, CancellationToken cancellationToken)
    {
        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureActionAccessAsync(action, cancellationToken);

        var prev = action.Status;
        CorrectiveActionWorkflow.EnsureTransition(prev, CorrectiveActionStatus.InProgress);
        action.Status = CorrectiveActionStatus.InProgress;
        action.StartedAt ??= DateTime.UtcNow;
        if (action.ProgressPercent == 0) action.ProgressPercent = 10;

        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = prev,
            ToStatus = CorrectiveActionStatus.InProgress,
            ChangedByUserId = _currentUser.UserId,
            Comment = "Work started.",
            ChangedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.Started", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId, previousValue: new { status = prev }, newValue: new { status = action.Status },
            cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/progress")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager},{RoleNames.MaintenanceEngineer}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> UpdateProgress(
        Guid id,
        [FromBody] ProgressActionRequest request,
        [FromServices] IValidator<ProgressActionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureActionAccessAsync(action, cancellationToken);

        if (CorrectiveActionWorkflow.IsTerminal(action.Status) || action.Status == CorrectiveActionStatus.PendingVerification)
            throw new ConflictException($"Progress cannot be updated while action is '{action.Status}'.");

        if (action.Status is CorrectiveActionStatus.Assigned or CorrectiveActionStatus.Reopened)
        {
            var prev = action.Status;
            action.Status = CorrectiveActionStatus.InProgress;
            action.StartedAt ??= DateTime.UtcNow;
            _db.ActionHistories.Add(new ActionHistory
            {
                OrganizationId = _currentUser.OrganizationId,
                CorrectiveActionId = action.Id,
                FromStatus = prev,
                ToStatus = CorrectiveActionStatus.InProgress,
                ChangedByUserId = _currentUser.UserId,
                Comment = $"Progress updated to {request.ProgressPercent}%.",
                ChangedAt = DateTime.UtcNow
            });
        }

        action.ProgressPercent = request.ProgressPercent;
        if (!string.IsNullOrWhiteSpace(request.Comment))
        {
            _db.ActionComments.Add(new ActionComment
            {
                OrganizationId = _currentUser.OrganizationId,
                CorrectiveActionId = action.Id,
                AuthorUserId = _currentUser.UserId,
                Body = request.Comment.Trim(),
                IsTechnicalNote = true,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/complete")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager},{RoleNames.MaintenanceEngineer}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> SubmitForVerification(
        Guid id,
        [FromBody] CompleteActionRequest request,
        [FromServices] IValidator<CompleteActionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureActionAccessAsync(action, cancellationToken);

        var prev = action.Status;
        CorrectiveActionWorkflow.EnsureTransition(prev, CorrectiveActionStatus.PendingVerification);

        action.Status = CorrectiveActionStatus.PendingVerification;
        action.ProgressPercent = 100;
        action.CompletionNotes = request.CompletionNotes.Trim();
        action.SubmittedForVerificationAt = DateTime.UtcNow;

        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = prev,
            ToStatus = CorrectiveActionStatus.PendingVerification,
            ChangedByUserId = _currentUser.UserId,
            Comment = action.CompletionNotes,
            ChangedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.SubmittedForVerification", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId, previousValue: new { status = prev },
            newValue: new { status = action.Status, action.CompletionNotes }, cancellationToken: cancellationToken);

        await _notifications.NotifyRoleMembersAsync(
            _currentUser.OrganizationId, [RoleNames.RiskEngineer, RoleNames.Administrator],
            NotificationType.ActionSubmitted, NotificationSeverity.Info,
            $"Pending Verification: {action.ActionCode}",
            $"'{action.Title}' was submitted with completion evidence and awaits verification.",
            $"/actions/{action.Id}", excludeUserId: _currentUser.UserId, createdByUserId: _currentUser.UserId, cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/verify")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> Verify(
        Guid id,
        [FromBody] VerifyActionRequest? request,
        CancellationToken cancellationToken)
    {
        var action = await _db.CorrectiveActions
            .Include(a => a.DependsOnAction)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureFacilityAccessAsync(action.FacilityId, cancellationToken);

        var prev = action.Status;
        CorrectiveActionWorkflow.EnsureTransition(prev, CorrectiveActionStatus.Completed);
        CorrectiveActionWorkflow.EnsurePrerequisiteCompleted(action.DependsOnAction?.ActionCode, action.DependsOnAction?.Status);

        var now = DateTime.UtcNow;
        action.Status = CorrectiveActionStatus.Completed;
        action.VerifiedByUserId = _currentUser.UserId;
        action.VerifiedAt = now;
        action.CompletedAt = now;
        action.VerificationNotes = request?.VerificationNotes?.Trim();
        action.IsOverdue = false;
        action.EscalationLevel = 0;

        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = prev,
            ToStatus = CorrectiveActionStatus.Completed,
            ChangedByUserId = _currentUser.UserId,
            Comment = action.VerificationNotes ?? "Remediation verified and closed.",
            ChangedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.Completed", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId, previousValue: new { status = prev },
            newValue: new { status = action.Status, verificationNotes = action.VerificationNotes }, cancellationToken: cancellationToken);

        if (action.AssignedToUserId.HasValue && action.AssignedToUserId.Value != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [action.AssignedToUserId.Value],
                NotificationType.ActionVerified, NotificationSeverity.Info,
                $"Action Verified: {action.ActionCode}",
                $"'{action.Title}' was verified and closed.",
                $"/actions/{action.Id}", _currentUser.UserId, cancellationToken);
        }

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> Reject(
        Guid id,
        [FromBody] RejectActionRequest request,
        [FromServices] IValidator<RejectActionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureFacilityAccessAsync(action.FacilityId, cancellationToken);

        var prev = action.Status;
        CorrectiveActionWorkflow.EnsureTransition(prev, CorrectiveActionStatus.Reopened);

        var (t1, t2) = await GetEscalationThresholdsAsync(cancellationToken);
        var now = DateTime.UtcNow;
        action.Status = CorrectiveActionStatus.Reopened;
        action.RejectionReason = request.Reason.Trim();
        action.ProgressPercent = Math.Min(action.ProgressPercent, 75);
        action.IsOverdue = CorrectiveActionWorkflow.IsOverdue(action.Status, action.DueDate, now);
        action.EscalationLevel = CorrectiveActionWorkflow.CalculateEscalationLevel(action.Status, action.DueDate, now, t1, t2);

        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = prev,
            ToStatus = CorrectiveActionStatus.Reopened,
            ChangedByUserId = _currentUser.UserId,
            Comment = $"Verification rejected: {action.RejectionReason}",
            ChangedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.Reopened", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId, previousValue: new { status = prev },
            newValue: new { status = action.Status, reason = action.RejectionReason }, cancellationToken: cancellationToken);

        if (action.AssignedToUserId.HasValue && action.AssignedToUserId.Value != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [action.AssignedToUserId.Value],
                NotificationType.ActionReopened, NotificationSeverity.Warning,
                $"Action Reopened: {action.ActionCode}",
                $"'{action.Title}' was reopened: {action.RejectionReason}",
                $"/actions/{action.Id}", _currentUser.UserId, cancellationToken);
        }

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/reopen")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public Task<ActionResult<CorrectiveActionDetailDto>> Reopen(
        Guid id,
        [FromBody] RejectActionRequest request,
        [FromServices] IValidator<RejectActionRequest> validator,
        CancellationToken cancellationToken) => Reject(id, request, validator, cancellationToken);

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> Cancel(
        Guid id,
        [FromBody] CancelActionRequest request,
        [FromServices] IValidator<CancelActionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureFacilityAccessAsync(action.FacilityId, cancellationToken);

        var prev = action.Status;
        CorrectiveActionWorkflow.EnsureTransition(prev, CorrectiveActionStatus.Cancelled);

        var hasActiveDependents = await _db.CorrectiveActions.AsNoTracking()
            .AnyAsync(a => a.DependsOnActionId == id &&
                           a.Status != CorrectiveActionStatus.Completed &&
                           a.Status != CorrectiveActionStatus.Cancelled,
                cancellationToken);
        if (hasActiveDependents)
        {
            throw new ConflictException(
                "Cannot cancel this action while active corrective actions depend on it as a prerequisite. Clear or reassign dependent action prerequisites first.",
                "dependent_actions_exist");
        }

        var now = DateTime.UtcNow;
        action.Status = CorrectiveActionStatus.Cancelled;
        action.CancelledAt = now;
        action.CancellationReason = request.Reason.Trim();
        action.IsOverdue = false;
        action.EscalationLevel = 0;

        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = prev,
            ToStatus = CorrectiveActionStatus.Cancelled,
            ChangedByUserId = _currentUser.UserId,
            Comment = $"Cancelled: {action.CancellationReason}",
            ChangedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.Cancelled", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId, previousValue: new { status = prev },
            newValue: new { status = action.Status, reason = action.CancellationReason }, cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPut("{id:guid}/dependency")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<CorrectiveActionDetailDto>> UpdateDependency(
        Guid id,
        [FromBody] UpdateActionDependencyRequest request,
        CancellationToken cancellationToken)
    {
        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureFacilityAccessAsync(action.FacilityId, cancellationToken);
        CodeAndConcurrencyHelper.EnsureRowVersionMatches(action.RowVersion, request.RowVersion);

        if (action.Status is CorrectiveActionStatus.Completed or CorrectiveActionStatus.Cancelled)
            throw new ConflictException($"Cannot modify prerequisite dependency on a {action.Status} corrective action.");

        var previousDepId = action.DependsOnActionId;
        if (request.DependsOnActionId.HasValue)
        {
            if (request.DependsOnActionId.Value == id)
                throw new ValidationDomainException("A corrective action cannot depend on itself.");

            var prereq = await _db.CorrectiveActions.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == request.DependsOnActionId.Value, cancellationToken)
                ?? throw new NotFoundException("Prerequisite CorrectiveAction", request.DependsOnActionId.Value);

            if (prereq.FacilityId != action.FacilityId)
                throw new ValidationDomainException("Prerequisite action must belong to the same facility.");
            if (prereq.Status == CorrectiveActionStatus.Cancelled)
                throw new ValidationDomainException("Cannot link a Cancelled corrective action as prerequisite.");
            if (prereq.DependsOnActionId == id)
                throw new ValidationDomainException("Circular prerequisite dependency is not permitted.");
        }

        action.DependsOnActionId = request.DependsOnActionId;
        _db.ActionHistories.Add(new ActionHistory
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            FromStatus = action.Status,
            ToStatus = action.Status,
            ChangedByUserId = _currentUser.UserId,
            Comment = request.DependsOnActionId.HasValue
                ? $"Prerequisite action updated to {request.DependsOnActionId.Value}."
                : "Prerequisite action dependency cleared.",
            ChangedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CorrectiveAction.DependencyUpdated", nameof(CorrectiveAction), id.ToString(),
            facilityId: action.FacilityId,
            previousValue: new { dependsOnActionId = previousDepId },
            newValue: new { dependsOnActionId = action.DependsOnActionId },
            cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/comments")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager},{RoleNames.MaintenanceEngineer}")]
    public async Task<ActionResult<ActionCommentDto>> AddComment(
        Guid id,
        [FromBody] AddActionCommentRequest request,
        [FromServices] IValidator<AddActionCommentRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var action = await _db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("CorrectiveAction", id);
        await _facilityAccess.EnsureActionAccessAsync(action, cancellationToken);

        var comment = new ActionComment
        {
            OrganizationId = _currentUser.OrganizationId,
            CorrectiveActionId = action.Id,
            AuthorUserId = _currentUser.UserId,
            Body = request.Body.Trim(),
            IsTechnicalNote = request.IsTechnicalNote,
            CreatedAt = DateTime.UtcNow
        };
        _db.ActionComments.Add(comment);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new ActionCommentDto(
            comment.Id, comment.CorrectiveActionId, comment.AuthorUserId,
            _currentUser.FullName ?? _currentUser.Email ?? "User",
            comment.Body, comment.IsTechnicalNote, comment.CreatedAt));
    }

    private async Task<IQueryable<CorrectiveAction>> BuildFilteredQueryAsync(
        Guid? facilityId, Guid? riskFindingId, Guid? assignedToUserId,
        CorrectiveActionStatus? status, ActionPriority? priority, string? search, CancellationToken ct)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(ct);
        var query = _db.CorrectiveActions.AsNoTracking()
            .Include(a => a.Facility)
            .Include(a => a.RiskFinding)
            .AsQueryable();

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management))
        {
            query = query.Where(a => a.AssignedToUserId == _currentUser.UserId);
        }
        else if (facilityId.HasValue)
        {
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, ct);
            query = query.Where(a => a.FacilityId == facilityId.Value);
        }
        else if (restricted is not null)
        {
            query = query.Where(a => restricted.Contains(a.FacilityId));
        }

        if (riskFindingId.HasValue) query = query.Where(a => a.RiskFindingId == riskFindingId.Value);
        if (assignedToUserId.HasValue) query = query.Where(a => a.AssignedToUserId == assignedToUserId.Value);
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (priority.HasValue) query = query.Where(a => a.Priority == priority.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.Title.ToLower().Contains(term) ||
                a.ActionCode.ToLower().Contains(term) ||
                a.RiskFinding.FindingCode.ToLower().Contains(term) ||
                a.Facility.Name.ToLower().Contains(term));
        }

        return query;
    }

    private async Task<CorrectiveActionDetailDto> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var a = await _db.CorrectiveActions.AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.Facility)
            .Include(x => x.RiskFinding)
            .Include(x => x.DependsOnAction)
            .Include(x => x.Comments)
            .Include(x => x.History)
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("CorrectiveAction", id);

        await _facilityAccess.EnsureActionAccessAsync(a, ct);
        var (t1, t2) = await GetEscalationThresholdsAsync(ct);

        var userIds = new List<Guid> { a.CreatedByUserId };
        if (a.AssignedToUserId.HasValue) userIds.Add(a.AssignedToUserId.Value);
        if (a.VerifiedByUserId.HasValue) userIds.Add(a.VerifiedByUserId.Value);
        userIds.AddRange(a.Comments.Select(c => c.AuthorUserId));
        userIds.AddRange(a.History.Select(h => h.ChangedByUserId));
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, ct);
        var now = DateTime.UtcNow;

        return new CorrectiveActionDetailDto(
            a.Id, a.ActionCode, a.FacilityId, a.Facility.Code, a.Facility.Name,
            a.RiskFindingId, a.RiskFinding.FindingCode, a.RiskFinding.Title,
            a.RiskFinding.CurrentScore, a.RiskFinding.CurrentLevel,
            a.Title, a.Description, a.Priority, a.Status,
            a.AssignedToUserId, a.AssignedToUserId.HasValue ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName : null,
            a.CreatedByUserId, users.GetValueOrDefault(a.CreatedByUserId)?.FullName ?? "Unknown",
            a.VerifiedByUserId, a.VerifiedByUserId.HasValue ? users.GetValueOrDefault(a.VerifiedByUserId.Value)?.FullName : null,
            a.DueDate, a.StartedAt, a.SubmittedForVerificationAt, a.CompletedAt, a.VerifiedAt, a.CancelledAt,
            a.ProgressPercent, a.CompletionNotes, a.VerificationNotes, a.RejectionReason, a.CancellationReason,
            CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now),
            CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now, t1, t2),
            a.LastEscalatedAt,
            a.Comments.OrderBy(c => c.CreatedAt).Select(c => new ActionCommentDto(
                c.Id, c.CorrectiveActionId, c.AuthorUserId,
                users.GetValueOrDefault(c.AuthorUserId)?.FullName ?? "Unknown",
                c.Body, c.IsTechnicalNote, c.CreatedAt)).ToList(),
            a.History.OrderByDescending(h => h.ChangedAt).Select(h => new ActionHistoryDto(
                h.Id, h.CorrectiveActionId, h.FromStatus, h.ToStatus, h.ChangedByUserId,
                users.GetValueOrDefault(h.ChangedByUserId)?.FullName ?? "Unknown",
                h.Comment, h.ChangedAt)).ToList(),
            CorrectiveActionWorkflow.GetAllowedNextStates(a.Status),
            CodeAndConcurrencyHelper.EncodeRowVersion(a.RowVersion),
            a.CreatedAt, a.UpdatedAt,
            a.DependsOnActionId, a.DependsOnAction?.ActionCode, a.DependsOnAction?.Title,
            a.DependsOnAction?.Status,
            a.DependsOnActionId.HasValue && a.DependsOnAction is not null && a.DependsOnAction.Status != CorrectiveActionStatus.Completed);
    }
}

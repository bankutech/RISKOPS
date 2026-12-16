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
using RiskOps.Domain.Services;
using RiskOps.Domain.Workflows;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/risks")]
[Authorize]
public sealed class RisksController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;

    public RisksController(
        RiskOpsDbContext db,
        ICurrentUserService currentUser,
        IFacilityAccessService facilityAccess,
        IUserDirectoryService userDirectory,
        IAuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _facilityAccess = facilityAccess;
        _userDirectory = userDirectory;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<RiskFindingSummaryDto>>> GetRisks(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] Guid? facilityId,
        [FromQuery] Guid? assetId,
        [FromQuery] RiskLevel? level,
        [FromQuery] RiskCategory? category,
        [FromQuery] RiskFindingStatus? status,
        [FromQuery] int? likelihood,
        [FromQuery] int? severity,
        CancellationToken cancellationToken)
    {
        var query = await BuildFilteredQueryAsync(facilityId, assetId, level, category, status, likelihood, severity, pageQuery.Search, cancellationToken);

        query = (pageQuery.SortBy?.ToLowerInvariant(), pageQuery.IsDescending) switch
        {
            ("title", true) => query.OrderByDescending(r => r.Title),
            ("title", false) => query.OrderBy(r => r.Title),
            ("level", true) => query.OrderByDescending(r => r.CurrentLevel).ThenByDescending(r => r.CurrentScore),
            ("level", false) => query.OrderBy(r => r.CurrentLevel).ThenBy(r => r.CurrentScore),
            ("status", true) => query.OrderByDescending(r => r.Status),
            ("status", false) => query.OrderBy(r => r.Status),
            ("identified", false) => query.OrderBy(r => r.IdentifiedAt),
            ("identified", true) => query.OrderByDescending(r => r.IdentifiedAt),
            ("code", true) => query.OrderByDescending(r => r.FindingCode),
            ("code", false) => query.OrderBy(r => r.FindingCode),
            ("score", false) => query.OrderBy(r => r.CurrentScore),
            _ => query.OrderByDescending(r => r.CurrentScore).ThenByDescending(r => r.IdentifiedAt)
        };

        var total = await query.CountAsync(cancellationToken);
        // Server-side SQL projection computes OpenActionsCount without hydrating CorrectiveActions rows.
        var rows = await query
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .Select(r => new RiskFindingSummaryDto(
                r.Id, r.FindingCode, r.FacilityId, r.Facility.Code, r.Facility.Name,
                r.AssetId, r.Asset != null ? r.Asset.AssetTag : null, r.Asset != null ? r.Asset.Name : null,
                r.InspectionId, r.Inspection != null ? r.Inspection.InspectionNumber : null,
                r.Title, r.Category, r.Status,
                r.CurrentLikelihood, r.CurrentSeverity, r.CurrentScore, r.CurrentLevel,
                r.CorrectiveActions.Count(a => a.Status != CorrectiveActionStatus.Completed && a.Status != CorrectiveActionStatus.Cancelled),
                r.IdentifiedAt, r.LastAssessedAt))
            .ToListAsync(cancellationToken);

        return Ok(new PagedResult<RiskFindingSummaryDto>(rows, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("export/csv")]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] Guid? facilityId,
        [FromQuery] RiskLevel? level,
        [FromQuery] RiskCategory? category,
        [FromQuery] RiskFindingStatus? status,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var query = await BuildFilteredQueryAsync(facilityId, null, level, category, status, null, null, search, cancellationToken);
        const int maxExportRows = 5000;
        var rows = await query
            .OrderByDescending(r => r.CurrentScore)
            .Take(maxExportRows)
            .Select(r => new
            {
                r.FindingCode,
                FacilityCode = r.Facility.Code,
                FacilityName = r.Facility.Name,
                AssetTag = r.Asset != null ? r.Asset.AssetTag : null,
                r.Title, r.Category, r.Status,
                r.CurrentLikelihood, r.CurrentSeverity, r.CurrentScore, r.CurrentLevel, r.IdentifiedAt
            })
            .ToListAsync(cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("FindingCode,FacilityCode,FacilityName,AssetTag,Title,Category,Status,Likelihood,Severity,Score,Level,IdentifiedAtUtc");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(',',
                CodeAndConcurrencyHelper.EscapeCsv(r.FindingCode),
                CodeAndConcurrencyHelper.EscapeCsv(r.FacilityCode),
                CodeAndConcurrencyHelper.EscapeCsv(r.FacilityName),
                CodeAndConcurrencyHelper.EscapeCsv(r.AssetTag),
                CodeAndConcurrencyHelper.EscapeCsv(r.Title),
                r.Category,
                r.Status,
                r.CurrentLikelihood,
                r.CurrentSeverity,
                r.CurrentScore,
                r.CurrentLevel,
                r.IdentifiedAt.ToString("O")));
        }

        await _audit.LogAsync("RiskFinding.ExportedCsv", nameof(RiskFinding), "filtered",
            facilityId: facilityId, metadata: new { count = rows.Count, truncated = rows.Count == maxExportRows }, cancellationToken: cancellationToken);

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv; charset=utf-8", $"riskops-risk-register-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<RiskFindingDetailDto>> GetRisk(Guid id, CancellationToken cancellationToken)
    {
        var dto = await LoadDetailAsync(id, cancellationToken);
        return Ok(dto);
    }

    [HttpPost]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<RiskFindingDetailDto>> CreateRisk(
        [FromBody] CreateRiskFindingRequest request,
        [FromServices] IValidator<CreateRiskFindingRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        await _facilityAccess.EnsureFacilityAccessAsync(request.FacilityId, cancellationToken);

        var idempotencyKey = CodeAndConcurrencyHelper.ValidateIdempotencyKey(
            Request.Headers[CodeAndConcurrencyHelper.IdempotencyHeaderName].FirstOrDefault());
        var cached = await CodeAndConcurrencyHelper.FindIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/risks", idempotencyKey, cancellationToken);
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
            throw new ValidationDomainException("Referenced asset does not belong to the selected facility.");
        }

        if (request.InspectionId.HasValue &&
            !await _db.Inspections.AnyAsync(i => i.Id == request.InspectionId.Value && i.FacilityId == request.FacilityId, cancellationToken))
        {
            throw new ValidationDomainException("Referenced inspection does not belong to the selected facility.");
        }

        if (request.InspectionItemId.HasValue &&
            !await _db.InspectionItems.AnyAsync(ii => ii.Id == request.InspectionItemId.Value &&
                                                     (!request.InspectionId.HasValue || ii.InspectionId == request.InspectionId.Value), cancellationToken))
        {
            throw new ValidationDomainException("Referenced inspection item was not found.");
        }

        var config = await GetActiveScoringConfigAsync(cancellationToken);
        // Server-side calculation ONLY — clients cannot submit arbitrary risk scores or levels.
        var score = RiskScoringEngine.Calculate(request.Likelihood, request.Severity, config);
        var now = DateTime.UtcNow;

        var finding = new RiskFinding
        {
            OrganizationId = _currentUser.OrganizationId,
            FindingCode = string.Empty,
            FacilityId = request.FacilityId,
            AssetId = request.AssetId,
            InspectionId = request.InspectionId,
            InspectionItemId = request.InspectionItemId,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Category = request.Category,
            Status = RiskFindingStatus.Open,
            CurrentLikelihood = score.Likelihood,
            CurrentSeverity = score.Severity,
            CurrentScore = score.CalculatedScore,
            CurrentLevel = score.Level,
            CurrentExplanation = score.Explanation,
            ScoringConfigVersion = score.ScoringConfigVersion,
            RecommendedAction = request.RecommendedAction.Trim(),
            IdentifiedAt = now,
            IdentifiedById = _currentUser.UserId,
            LastAssessedAt = now
        };

        finding.Assessments.Add(new RiskAssessment
        {
            OrganizationId = _currentUser.OrganizationId,
            RiskScoringConfigId = config.Id,
            ScoringConfigVersion = score.ScoringConfigVersion,
            Type = AssessmentType.Initial,
            Likelihood = score.Likelihood,
            Severity = score.Severity,
            CalculatedScore = score.CalculatedScore,
            RiskLevel = score.Level,
            Explanation = score.Explanation,
            Rationale = request.AssessmentRationale.Trim(),
            EvidenceNotes = request.EvidenceNotes?.Trim(),
            AssessedById = _currentUser.UserId,
            AssessedAt = now
        });

        _db.RiskFindings.Add(finding);
        await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
            _db,
            ct => CodeAndConcurrencyHelper.NextFindingCodeAsync(_db, _currentUser.OrganizationId, now.Year, ct),
            nextCode => finding.FindingCode = nextCode,
            cancellationToken);

        await _audit.LogAsync("RiskFinding.Created", nameof(RiskFinding), finding.Id.ToString(),
            facilityId: finding.FacilityId,
            newValue: new { finding.FindingCode, finding.Title, score = score.CalculatedScore, level = score.Level, configVersion = score.ScoringConfigVersion },
            cancellationToken: cancellationToken);

        var dto = await LoadDetailAsync(finding.Id, cancellationToken);
        await CodeAndConcurrencyHelper.StoreIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/risks", idempotencyKey,
            StatusCodes.Status201Created, dto, cancellationToken);

        return CreatedAtAction(nameof(GetRisk), new { id = finding.Id }, dto);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<RiskFindingDetailDto>> UpdateRisk(
        Guid id,
        [FromBody] UpdateRiskFindingRequest request,
        [FromServices] IValidator<UpdateRiskFindingRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var finding = await _db.RiskFindings.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException("RiskFinding", id);

        await _facilityAccess.EnsureFacilityAccessAsync(finding.FacilityId, cancellationToken);
        CodeAndConcurrencyHelper.EnsureRowVersionMatches(finding.RowVersion, request.RowVersion);

        var previous = new { finding.Title, finding.Category, finding.Status, finding.RecommendedAction };

        finding.Title = request.Title.Trim();
        finding.Description = request.Description.Trim();
        finding.Category = request.Category;
        finding.Status = request.Status;
        finding.RecommendedAction = request.RecommendedAction.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("RiskFinding.Updated", nameof(RiskFinding), finding.Id.ToString(),
            facilityId: finding.FacilityId,
            previousValue: previous,
            newValue: new { finding.Title, finding.Category, finding.Status, finding.RecommendedAction },
            cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/assess")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<RiskFindingDetailDto>> AssessRisk(
        Guid id,
        [FromBody] AssessRiskRequest request,
        [FromServices] IValidator<AssessRiskRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var finding = await _db.RiskFindings.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException("RiskFinding", id);

        await _facilityAccess.EnsureFacilityAccessAsync(finding.FacilityId, cancellationToken);

        var config = await GetActiveScoringConfigAsync(cancellationToken);
        var score = RiskScoringEngine.Calculate(request.Likelihood, request.Severity, config);
        var now = DateTime.UtcNow;

        var previous = new
        {
            finding.CurrentLikelihood,
            finding.CurrentSeverity,
            finding.CurrentScore,
            finding.CurrentLevel,
            finding.Status
        };

        // Append-only assessment record preserves full historical scoring trail
        _db.RiskAssessments.Add(new RiskAssessment
        {
            OrganizationId = _currentUser.OrganizationId,
            RiskFindingId = finding.Id,
            RiskScoringConfigId = config.Id,
            ScoringConfigVersion = score.ScoringConfigVersion,
            Type = request.Type,
            Likelihood = score.Likelihood,
            Severity = score.Severity,
            CalculatedScore = score.CalculatedScore,
            RiskLevel = score.Level,
            Explanation = score.Explanation,
            Rationale = request.Rationale.Trim(),
            EvidenceNotes = request.EvidenceNotes?.Trim(),
            AssessedById = _currentUser.UserId,
            AssessedAt = now
        });

        finding.CurrentLikelihood = score.Likelihood;
        finding.CurrentSeverity = score.Severity;
        finding.CurrentScore = score.CalculatedScore;
        finding.CurrentLevel = score.Level;
        finding.CurrentExplanation = score.Explanation;
        finding.ScoringConfigVersion = score.ScoringConfigVersion;
        finding.LastAssessedAt = now;
        if (request.UpdateFindingStatus.HasValue)
            finding.Status = request.UpdateFindingStatus.Value;

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("RiskFinding.Reassessed", nameof(RiskFinding), finding.Id.ToString(),
            facilityId: finding.FacilityId,
            previousValue: previous,
            newValue: new
            {
                finding.CurrentLikelihood,
                finding.CurrentSeverity,
                finding.CurrentScore,
                finding.CurrentLevel,
                finding.Status,
                assessmentType = request.Type
            },
            cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    private async Task<IQueryable<RiskFinding>> BuildFilteredQueryAsync(
        Guid? facilityId, Guid? assetId, RiskLevel? level, RiskCategory? category,
        RiskFindingStatus? status, int? likelihood, int? severity, string? search, CancellationToken ct)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(ct);
        var query = _db.RiskFindings.AsNoTracking()
            .Include(r => r.Facility)
            .Include(r => r.Asset)
            .Include(r => r.Inspection)
            .Include(r => r.CorrectiveActions)
            .AsQueryable();

        if (facilityId.HasValue)
        {
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, ct);
            query = query.Where(r => r.FacilityId == facilityId.Value);
        }
        else if (restricted is not null)
        {
            query = query.Where(r => restricted.Contains(r.FacilityId));
        }

        if (assetId.HasValue) query = query.Where(r => r.AssetId == assetId.Value);
        if (level.HasValue) query = query.Where(r => r.CurrentLevel == level.Value);
        if (category.HasValue) query = query.Where(r => r.Category == category.Value);
        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
        if (likelihood.HasValue) query = query.Where(r => r.CurrentLikelihood == likelihood.Value);
        if (severity.HasValue) query = query.Where(r => r.CurrentSeverity == severity.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(r =>
                r.Title.ToLower().Contains(term) ||
                r.FindingCode.ToLower().Contains(term) ||
                r.Description.ToLower().Contains(term) ||
                r.Facility.Name.ToLower().Contains(term));
        }

        return query;
    }

    private async Task<RiskScoringConfig> GetActiveScoringConfigAsync(CancellationToken ct)
    {
        return await _db.RiskScoringConfigs
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.Version)
            .FirstOrDefaultAsync(ct)
            ?? throw new ConflictException("No active risk scoring configuration exists for your organization.");
    }

    private async Task<RiskFindingDetailDto> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var r = await _db.RiskFindings.AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.Facility)
            .Include(x => x.Asset)
            .Include(x => x.Inspection)
            .Include(x => x.Assessments)
            .Include(x => x.CorrectiveActions)
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("RiskFinding", id);

        await _facilityAccess.EnsureFacilityAccessAsync(r.FacilityId, ct);

        var visibleActions = _currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
                             !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management)
            ? r.CorrectiveActions.Where(a => a.AssignedToUserId == _currentUser.UserId).ToList()
            : r.CorrectiveActions.ToList();

        var userIds = new List<Guid> { r.IdentifiedById };
        userIds.AddRange(r.Assessments.Select(a => a.AssessedById));
        userIds.AddRange(visibleActions.Where(a => a.AssignedToUserId.HasValue).Select(a => a.AssignedToUserId!.Value));
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, ct);
        var policy = await _db.EscalationPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, ct);
        var t1 = policy?.Tier1MaxDays ?? 7;
        var t2 = policy?.Tier2MaxDays ?? 14;
        var now = DateTime.UtcNow;

        return new RiskFindingDetailDto(
            r.Id, r.FindingCode, r.FacilityId, r.Facility.Code, r.Facility.Name,
            r.AssetId, r.Asset?.AssetTag, r.Asset?.Name,
            r.InspectionId, r.Inspection?.InspectionNumber, r.InspectionItemId,
            r.Title, r.Description, r.Category, r.Status,
            r.CurrentLikelihood, r.CurrentSeverity, r.CurrentScore, r.CurrentLevel, r.CurrentExplanation,
            r.ScoringConfigVersion, r.RecommendedAction, r.IdentifiedAt, r.IdentifiedById,
            users.GetValueOrDefault(r.IdentifiedById)?.FullName ?? "Unknown",
            r.LastAssessedAt,
            r.Assessments.OrderByDescending(a => a.AssessedAt).Select(a => new RiskAssessmentDto(
                a.Id, a.RiskFindingId, a.ScoringConfigVersion, a.Type, a.Likelihood, a.Severity,
                a.CalculatedScore, a.RiskLevel, a.Explanation, a.Rationale, a.EvidenceNotes,
                a.AssessedById, users.GetValueOrDefault(a.AssessedById)?.FullName ?? "Unknown", a.AssessedAt)).ToList(),
            visibleActions.OrderBy(a => a.DueDate).Select(a => new CorrectiveActionSummaryDto(
                a.Id, a.ActionCode, a.FacilityId, r.Facility.Code, r.Facility.Name,
                a.RiskFindingId, r.FindingCode, r.Title, r.CurrentLevel,
                a.Title, a.Priority, a.Status, a.AssignedToUserId,
                a.AssignedToUserId.HasValue ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName : null,
                a.DueDate, a.ProgressPercent,
                CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now),
                CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now, t1, t2),
                a.CompletedAt, a.CreatedAt)).ToList(),
            RiskScoringEngine.Disclaimer,
            CodeAndConcurrencyHelper.EncodeRowVersion(r.RowVersion),
            r.CreatedAt, r.UpdatedAt);
    }
}

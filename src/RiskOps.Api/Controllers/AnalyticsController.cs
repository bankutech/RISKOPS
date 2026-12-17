using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Services;
using RiskOps.Domain.Workflows;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/analytics")]
[Authorize]
public sealed class AnalyticsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;

    public AnalyticsController(
        RiskOpsDbContext db,
        ICurrentUserService currentUser,
        IFacilityAccessService facilityAccess,
        IUserDirectoryService userDirectory)
    {
        _db = db;
        _currentUser = currentUser;
        _facilityAccess = facilityAccess;
        _userDirectory = userDirectory;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> GetDashboard(
        [FromQuery] Guid? facilityId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);

        var org = await _db.Organizations.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == _currentUser.OrganizationId, cancellationToken);

        var activeConfig = await _db.RiskScoringConfigs.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.Version)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new RiskOps.Domain.Common.ConflictException("No active risk scoring configuration exists for your organization.");

        var facilitiesQuery = _db.Facilities.AsNoTracking().AsQueryable();
        if (facilityId.HasValue) facilitiesQuery = facilitiesQuery.Where(f => f.Id == facilityId.Value);
        else if (restricted is not null) facilitiesQuery = facilitiesQuery.Where(f => restricted.Contains(f.Id));
        var facilities = await facilitiesQuery
            .OrderBy(f => f.Code)
            .Select(f => new { f.Id, f.Code, f.Name, f.Type })
            .ToListAsync(cancellationToken);
        var facIds = facilities.Select(f => f.Id).ToList();

        var totalAssets = await _db.Assets.AsNoTracking()
            .CountAsync(a => facIds.Contains(a.FacilityId), cancellationToken);

        // Lean scalar projections avoid hydrating multi-KB description/explanation/notes columns into RAM.
        var inspectionsQuery = _db.Inspections.AsNoTracking().Where(i => facIds.Contains(i.FacilityId));
        if (fromUtc.HasValue) inspectionsQuery = inspectionsQuery.Where(i => i.ScheduledDate >= fromUtc.Value);
        if (toUtc.HasValue) inspectionsQuery = inspectionsQuery.Where(i => i.ScheduledDate <= toUtc.Value);
        var inspections = await inspectionsQuery
            .Select(i => new { i.FacilityId, i.Status, i.ApprovedAt })
            .ToListAsync(cancellationToken);

        var findingsQuery = _db.RiskFindings.AsNoTracking().Where(r => facIds.Contains(r.FacilityId));
        if (fromUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt >= fromUtc.Value);
        if (toUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt <= toUtc.Value);
        var findings = await findingsQuery
            .Select(r => new
            {
                r.FacilityId,
                r.Status,
                r.CurrentLevel,
                r.CurrentScore,
                r.CurrentLikelihood,
                r.CurrentSeverity,
                r.Category,
                r.IdentifiedAt
            })
            .ToListAsync(cancellationToken);

        var actionsQuery = _db.CorrectiveActions.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId));

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management))
        {
            actionsQuery = actionsQuery.Where(a => a.AssignedToUserId == _currentUser.UserId);
        }
        var actions = await actionsQuery
            .Select(a => new { a.FacilityId, a.Status, a.DueDate, a.CompletedAt })
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var openFindings = findings.Where(f => f.Status is RiskFindingStatus.Open or RiskFindingStatus.InRemediation).ToList();

        var riskDistribution = Enum.GetValues<RiskLevel>()
            .Select(lvl => new RiskLevelCountDto(lvl, openFindings.Count(f => f.CurrentLevel == lvl)))
            .ToList();

        // Build full 5x5 risk matrix from real open findings and active scoring thresholds
        var matrix = new List<MatrixCellDto>(25);
        for (var l = 5; l >= 1; l--)
        {
            for (var s = 1; s <= 5; s++)
            {
                var score = l * s;
                var (lvl, _, _, _) = RiskScoringEngine.Classify(score, activeConfig);
                var count = openFindings.Count(f => f.CurrentLikelihood == l && f.CurrentSeverity == s);
                matrix.Add(new MatrixCellDto(l, s, score, lvl, count));
            }
        }

        // Asset counts per facility
        var assetCounts = await _db.Assets.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId))
            .GroupBy(a => a.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var facilityComparison = facilities.Select(f =>
        {
            var ff = openFindings.Where(r => r.FacilityId == f.Id).ToList();
            var fa = actions.Where(a => a.FacilityId == f.Id).ToList();
            var fi = inspections.Count(i => i.FacilityId == f.Id);
            return new FacilityComparisonDto(
                f.Id, f.Code, f.Name, f.Type,
                assetCounts.GetValueOrDefault(f.Id),
                ff.Count,
                ff.Count(r => r.CurrentLevel == RiskLevel.Critical),
                ff.Count(r => r.CurrentLevel == RiskLevel.High),
                ff.Count(r => r.CurrentLevel == RiskLevel.Moderate),
                ff.Count(r => r.CurrentLevel == RiskLevel.Low),
                fa.Count(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now)),
                fa.Count(a => a.Status == CorrectiveActionStatus.Completed),
                ff.Count == 0 ? 0 : Math.Round(ff.Average(r => r.CurrentScore), 1),
                fi);
        }).ToList();

        var categoryBreakdown = findings
            .GroupBy(f => f.Category)
            .Select(g => new CategoryCountDto(g.Key.ToString(), g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        // 6-month trend series computed from narrow projected timestamps
        var trends = new List<MonthlyTrendPointDto>(6);
        var currentMonthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var i = 5; i >= 0; i--)
        {
            var start = currentMonthStart.AddMonths(-i);
            var end = start.AddMonths(1);
            var mFindings = findings.Where(f => f.IdentifiedAt >= start && f.IdentifiedAt < end).ToList();
            var mActions = actions.Count(a => a.CompletedAt.HasValue && a.CompletedAt.Value >= start && a.CompletedAt.Value < end);
            var mInspections = inspections.Count(ins => ins.ApprovedAt.HasValue && ins.ApprovedAt.Value >= start && ins.ApprovedAt.Value < end);
            trends.Add(new MonthlyTrendPointDto(
                start.ToString("MMM yyyy"),
                mFindings.Count,
                mFindings.Count(f => f.CurrentLevel is RiskLevel.High or RiskLevel.Critical),
                mActions,
                mInspections,
                mFindings.Count == 0 ? 0 : Math.Round(mFindings.Average(f => f.CurrentScore), 1)));
        }

        var facNameMap = facilities.ToDictionary(f => f.Id, f => f.Name);
        var auditQuery = _db.AuditLogs.AsNoTracking()
            .Where(al => al.OrganizationId == _currentUser.OrganizationId);
        if (facilityId.HasValue)
            auditQuery = auditQuery.Where(al => al.FacilityId == facilityId.Value);
        else if (restricted is not null)
            auditQuery = auditQuery.Where(al => al.FacilityId == null || restricted.Contains(al.FacilityId.Value));

        var recentAudit = await auditQuery
            .OrderByDescending(al => al.OccurredAt)
            .Take(12)
            .Select(al => new AuditLogDto(
                al.Id, al.OrganizationId, al.FacilityId,
                al.FacilityId.HasValue && facNameMap.ContainsKey(al.FacilityId.Value) ? facNameMap[al.FacilityId.Value] : null,
                al.UserId, al.UserEmail, al.ActionType, al.EntityType, al.EntityId,
                al.PreviousValueJson, al.NewValueJson, al.MetadataJson,
                al.CorrelationId, al.IpAddress, al.OccurredAt))
            .ToListAsync(cancellationToken);

        // Fetch only top 6 overdue actions directly via SQL TOP(6) instead of sorting full list in RAM.
        var overdueQuery = _db.CorrectiveActions.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId) &&
                        a.Status != CorrectiveActionStatus.Completed &&
                        a.Status != CorrectiveActionStatus.Cancelled &&
                        a.DueDate < now);

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management))
        {
            overdueQuery = overdueQuery.Where(a => a.AssignedToUserId == _currentUser.UserId);
        }

        var urgentOverdueEntities = await overdueQuery
            .OrderBy(a => a.DueDate)
            .Take(6)
            .Select(a => new
            {
                a.Id, a.ActionCode, a.FacilityId,
                FacilityCode = a.Facility.Code, FacilityName = a.Facility.Name,
                a.RiskFindingId,
                RiskFindingCode = a.RiskFinding.FindingCode,
                RiskFindingTitle = a.RiskFinding.Title,
                RiskLevel = a.RiskFinding.CurrentLevel,
                a.Title, a.Priority, a.Status, a.AssignedToUserId,
                a.DueDate, a.ProgressPercent, a.CompletedAt, a.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var users = await _userDirectory.GetUsersByIdsAsync(
            urgentOverdueEntities.Where(a => a.AssignedToUserId.HasValue).Select(a => a.AssignedToUserId!.Value),
            cancellationToken);

        var policy = await _db.EscalationPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, cancellationToken);
        var t1 = policy?.Tier1MaxDays ?? 7;
        var t2 = policy?.Tier2MaxDays ?? 14;

        var urgentOverdue = urgentOverdueEntities.Select(a => new CorrectiveActionSummaryDto(
            a.Id, a.ActionCode, a.FacilityId, a.FacilityCode, a.FacilityName,
            a.RiskFindingId, a.RiskFindingCode, a.RiskFindingTitle, a.RiskLevel,
            a.Title, a.Priority, a.Status, a.AssignedToUserId,
            a.AssignedToUserId.HasValue ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName : null,
            a.DueDate, a.ProgressPercent, true,
            CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now, t1, t2),
            a.CompletedAt, a.CreatedAt)).ToList();

        var configDto = new RiskScoringConfigDto(
            activeConfig.Id, activeConfig.Version, activeConfig.LowMax, activeConfig.ModerateMax,
            activeConfig.HighMax, activeConfig.CriticalMin, activeConfig.LowSlaDays,
            activeConfig.ModerateSlaDays, activeConfig.HighSlaDays, activeConfig.CriticalSlaDays,
            activeConfig.IsActive, activeConfig.Notes, null, activeConfig.CreatedAt);

        var activeImpairmentsCount = await _db.ImpairmentPermits.AsNoTracking()
            .CountAsync(p => facIds.Contains(p.FacilityId) && p.Status == ImpairmentStatus.Active, cancellationToken);

        return Ok(new DashboardDto(
            facilities.Count,
            totalAssets,
            inspections.Count,
            inspections.Count(i => i.Status is InspectionStatus.Submitted or InspectionStatus.UnderReview),
            openFindings.Count,
            openFindings.Count(f => f.CurrentLevel == RiskLevel.Critical),
            openFindings.Count(f => f.CurrentLevel == RiskLevel.High),
            actions.Count(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now)),
            actions.Count(a => a.Status == CorrectiveActionStatus.Completed),
            openFindings.Count == 0 ? 0 : Math.Round(openFindings.Average(f => f.CurrentScore), 1),
            riskDistribution,
            matrix,
            facilityComparison,
            categoryBreakdown,
            trends,
            recentAudit,
            urgentOverdue,
            configDto,
            org?.IsDemoData ?? false,
            activeImpairmentsCount));
    }

    [HttpGet("facilities")]
    public async Task<ActionResult<IReadOnlyList<FacilityComparisonDto>>> GetFacilityComparison(
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        var facilities = await _db.Facilities.AsNoTracking()
            .Where(f => restricted == null || restricted.Contains(f.Id))
            .OrderBy(f => f.Code)
            .Select(f => new { f.Id, f.Code, f.Name, f.Type })
            .ToListAsync(cancellationToken);
        var facIds = facilities.Select(f => f.Id).ToList();

        var assetCounts = await _db.Assets.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId))
            .GroupBy(a => a.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var inspQuery = _db.Inspections.AsNoTracking().Where(i => facIds.Contains(i.FacilityId));
        if (fromUtc.HasValue) inspQuery = inspQuery.Where(i => i.ScheduledDate >= fromUtc.Value);
        if (toUtc.HasValue) inspQuery = inspQuery.Where(i => i.ScheduledDate <= toUtc.Value);
        var inspCounts = await inspQuery
            .GroupBy(i => i.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var findingsQuery = _db.RiskFindings.AsNoTracking()
            .Where(r => facIds.Contains(r.FacilityId) &&
                        (r.Status == RiskFindingStatus.Open || r.Status == RiskFindingStatus.InRemediation));
        if (fromUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt >= fromUtc.Value);
        if (toUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt <= toUtc.Value);
        var openFindings = await findingsQuery
            .Select(r => new { r.FacilityId, r.CurrentLevel, r.CurrentScore })
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var actions = await _db.CorrectiveActions.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId))
            .Select(a => new { a.FacilityId, a.Status, a.DueDate })
            .ToListAsync(cancellationToken);

        var result = facilities.Select(f =>
        {
            var ff = openFindings.Where(r => r.FacilityId == f.Id).ToList();
            var fa = actions.Where(a => a.FacilityId == f.Id).ToList();
            return new FacilityComparisonDto(
                f.Id, f.Code, f.Name, f.Type,
                assetCounts.GetValueOrDefault(f.Id),
                ff.Count,
                ff.Count(r => r.CurrentLevel == RiskLevel.Critical),
                ff.Count(r => r.CurrentLevel == RiskLevel.High),
                ff.Count(r => r.CurrentLevel == RiskLevel.Moderate),
                ff.Count(r => r.CurrentLevel == RiskLevel.Low),
                fa.Count(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now)),
                fa.Count(a => a.Status == CorrectiveActionStatus.Completed),
                ff.Count == 0 ? 0 : Math.Round(ff.Average(r => r.CurrentScore), 1),
                inspCounts.GetValueOrDefault(f.Id));
        }).ToList();

        return Ok(result);
    }

    [HttpGet("intelligence")]
    public async Task<ActionResult<RiskIntelligenceDto>> GetRiskIntelligence(
        [FromQuery] Guid? facilityId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);

        var facilitiesQuery = _db.Facilities.AsNoTracking().AsQueryable();
        if (facilityId.HasValue) facilitiesQuery = facilitiesQuery.Where(f => f.Id == facilityId.Value);
        else if (restricted is not null) facilitiesQuery = facilitiesQuery.Where(f => restricted.Contains(f.Id));
        var facilities = await facilitiesQuery
            .Select(f => new { f.Id, f.Code, f.Name, f.Type })
            .ToListAsync(cancellationToken);
        var facIds = facilities.Select(f => f.Id).ToList();
        var facLookup = facilities.ToDictionary(f => f.Id);

        var policy = await _db.EscalationPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, cancellationToken);
        var policyDto = policy is null
            ? new EscalationPolicyDto(7, 14, 3, "Default escalation thresholds.", null)
            : new EscalationPolicyDto(policy.Tier1MaxDays, policy.Tier2MaxDays, policy.ReminderLeadDays, policy.Notes, policy.UpdatedAt ?? policy.CreatedAt);

        var now = DateTime.UtcNow;

        var inspQuery = _db.Inspections.AsNoTracking().Where(i => facIds.Contains(i.FacilityId));
        if (fromUtc.HasValue) inspQuery = inspQuery.Where(i => i.ScheduledDate >= fromUtc.Value);
        if (toUtc.HasValue) inspQuery = inspQuery.Where(i => i.ScheduledDate <= toUtc.Value);
        var inspections = await inspQuery
            .Select(i => new { i.Status, i.ScheduledDate })
            .ToListAsync(cancellationToken);
        var inspectionCompletionRate = inspections.Count == 0
            ? 0
            : Math.Round(inspections.Count(i => i.Status == InspectionStatus.Approved) * 100.0 / inspections.Count, 1);
        var upcomingScheduled = inspections.Count(i =>
            i.Status == InspectionStatus.Draft && i.ScheduledDate >= now && i.ScheduledDate <= now.AddDays(30));

        var overdueMaintenanceAssets = await _db.Assets.AsNoTracking()
            .CountAsync(a => facIds.Contains(a.FacilityId) &&
                             a.Status != AssetStatus.Decommissioned &&
                             a.NextMaintenanceAt.HasValue &&
                             a.NextMaintenanceAt < now, cancellationToken);

        var actionsQuery = _db.CorrectiveActions.AsNoTracking().Where(a => facIds.Contains(a.FacilityId));
        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management))
        {
            actionsQuery = actionsQuery.Where(a => a.AssignedToUserId == _currentUser.UserId);
        }
        var actions = await actionsQuery
            .Select(a => new { a.FacilityId, a.RiskFindingId, a.Status, a.DueDate, a.CompletedAt })
            .ToListAsync(cancellationToken);

        var completedActions = actions.Where(a => a.Status == CorrectiveActionStatus.Completed).ToList();
        var onTimeClosed = completedActions.Count(a => a.CompletedAt.HasValue && a.CompletedAt.Value <= a.DueDate);
        var capaOnTimePct = completedActions.Count == 0
            ? 0
            : Math.Round(onTimeClosed * 100.0 / completedActions.Count, 1);

        var findingsQuery = _db.RiskFindings.AsNoTracking().Where(r => facIds.Contains(r.FacilityId));
        if (fromUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt >= fromUtc.Value);
        if (toUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt <= toUtc.Value);
        var findings = await findingsQuery
            .Select(r => new
            {
                r.Id, r.FindingCode, r.FacilityId, r.Title, r.Status,
                r.CurrentLevel, r.CurrentScore, r.IdentifiedAt, r.LastAssessedAt
            })
            .ToListAsync(cancellationToken);

        var findingIds = findings.Select(f => f.Id).ToList();
        var assessmentRows = await _db.RiskAssessments.AsNoTracking()
            .Where(a => findingIds.Contains(a.RiskFindingId))
            .Select(a => new { a.RiskFindingId, a.CalculatedScore, a.AssessedAt, a.Type })
            .ToListAsync(cancellationToken);

        var reductions = new List<double>();
        foreach (var group in assessmentRows.GroupBy(a => a.RiskFindingId))
        {
            var ordered = group.OrderBy(a => a.AssessedAt).ToList();
            if (ordered.Count < 2) continue;
            var initial = ordered[0].CalculatedScore;
            var latest = ordered[^1].CalculatedScore;
            if (initial > 0)
                reductions.Add((initial - latest) * 100.0 / initial);
        }
        var avgScoreReductionPct = reductions.Count == 0 ? 0 : Math.Round(reductions.Average(), 1);

        var openFindings = findings.Where(f => f.Status is RiskFindingStatus.Open or RiskFindingStatus.InRemediation).ToList();

        // Weighted relative exposure index for sorting facilities (prioritization indicator, not loss prediction)
        var rawRankings = facilities.Select(f =>
        {
            var ff = openFindings.Where(r => r.FacilityId == f.Id).ToList();
            var crit = ff.Count(r => r.CurrentLevel == RiskLevel.Critical);
            var high = ff.Count(r => r.CurrentLevel == RiskLevel.High);
            var mod = ff.Count(r => r.CurrentLevel == RiskLevel.Moderate);
            var low = ff.Count(r => r.CurrentLevel == RiskLevel.Low);
            var overdue = actions.Count(a => a.FacilityId == f.Id && CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now));
            var weighted = crit * 25 + high * 16 + mod * 9 + low * 4 + overdue * 10;
            return new
            {
                f.Id, f.Code, f.Name, f.Type,
                Weighted = weighted,
                OpenCount = ff.Count,
                Crit = crit, High = high,
                Overdue = overdue,
                Avg = ff.Count == 0 ? 0 : Math.Round(ff.Average(r => r.CurrentScore), 1)
            };
        })
        .OrderByDescending(x => x.Weighted)
        .ThenByDescending(x => x.Crit)
        .ThenBy(x => x.Code)
        .ToList();

        var rankings = rawRankings
            .Select((r, idx) => new FacilityRiskRankingDto(
                idx + 1, r.Id, r.Code, r.Name, r.Type,
                r.Weighted, r.OpenCount, r.Crit, r.High, r.Overdue, r.Avg))
            .ToList();

        var actionsByFinding = actions.GroupBy(a => a.RiskFindingId).ToDictionary(g => g.Key, g => g.ToList());
        var recommendations = new List<ReassessmentRecommendationDto>();
        foreach (var f in openFindings.OrderByDescending(x => x.CurrentScore))
        {
            var refDate = f.LastAssessedAt ?? f.IdentifiedAt;
            var daysSince = Math.Max(0, (int)(now - refDate).TotalDays);
            var fActions = actionsByFinding.GetValueOrDefault(f.Id);
            string? reason = null;

            if (fActions is { Count: > 0 } && fActions.All(a => a.Status == CorrectiveActionStatus.Completed))
                reason = "All linked CAPAs completed — perform post-mitigation residual reassessment.";
            else if (f.CurrentLevel is RiskLevel.High or RiskLevel.Critical && daysSince > 60)
                reason = $"High/Critical finding not reassessed in {daysSince} days (>60-day threshold).";

            if (reason is null) continue;
            var fac = facLookup[f.FacilityId];
            recommendations.Add(new ReassessmentRecommendationDto(
                f.Id, f.FindingCode, f.FacilityId, fac.Code, fac.Name,
                f.Title, f.CurrentLevel, f.CurrentScore, f.LastAssessedAt, daysSince, reason));
            if (recommendations.Count >= 20) break;
        }

        return Ok(new RiskIntelligenceDto(
            inspectionCompletionRate,
            capaOnTimePct,
            avgScoreReductionPct,
            reductions.Count,
            overdueMaintenanceAssets,
            upcomingScheduled,
            policyDto,
            rankings,
            recommendations,
            "Weighted Risk Index (Critical×25 + High×16 + Moderate×9 + Low×4 + Overdue×10) is a deterministic prioritization indicator and does not predict insurance losses or financial damage."));
    }
}

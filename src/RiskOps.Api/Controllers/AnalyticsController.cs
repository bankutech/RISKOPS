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
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);

        var org = await _db.Organizations.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == _currentUser.OrganizationId, cancellationToken);

        var activeConfig = await _db.RiskScoringConfigs.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.Version)
            .FirstAsync(cancellationToken);

        var facilitiesQuery = _db.Facilities.AsNoTracking().AsQueryable();
        if (facilityId.HasValue) facilitiesQuery = facilitiesQuery.Where(f => f.Id == facilityId.Value);
        else if (restricted is not null) facilitiesQuery = facilitiesQuery.Where(f => restricted.Contains(f.Id));
        var facilities = await facilitiesQuery.OrderBy(f => f.Code).ToListAsync(cancellationToken);
        var facIds = facilities.Select(f => f.Id).ToList();

        var totalAssets = await _db.Assets.AsNoTracking()
            .CountAsync(a => facIds.Contains(a.FacilityId), cancellationToken);

        var inspectionsQuery = _db.Inspections.AsNoTracking().Where(i => facIds.Contains(i.FacilityId));
        if (fromUtc.HasValue) inspectionsQuery = inspectionsQuery.Where(i => i.ScheduledDate >= fromUtc.Value);
        if (toUtc.HasValue) inspectionsQuery = inspectionsQuery.Where(i => i.ScheduledDate <= toUtc.Value);
        var inspections = await inspectionsQuery.ToListAsync(cancellationToken);

        var findingsQuery = _db.RiskFindings.AsNoTracking().Where(r => facIds.Contains(r.FacilityId));
        if (fromUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt >= fromUtc.Value);
        if (toUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt <= toUtc.Value);
        var findings = await findingsQuery.ToListAsync(cancellationToken);

        var actionsQuery = _db.CorrectiveActions.AsNoTracking()
            .Include(a => a.Facility)
            .Include(a => a.RiskFinding)
            .Where(a => facIds.Contains(a.FacilityId));

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management))
        {
            actionsQuery = actionsQuery.Where(a => a.AssignedToUserId == _currentUser.UserId);
        }
        var actions = await actionsQuery.ToListAsync(cancellationToken);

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

        // 6-month trend series computed from real timestamps
        var trends = BuildMonthlyTrends(findings, actions, inspections, 6, now);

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

        var urgentOverdueEntities = actions
            .Where(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now))
            .OrderBy(a => a.DueDate)
            .Take(6)
            .ToList();

        var users = await _userDirectory.GetUsersByIdsAsync(
            urgentOverdueEntities.Where(a => a.AssignedToUserId.HasValue).Select(a => a.AssignedToUserId!.Value),
            cancellationToken);

        var urgentOverdue = urgentOverdueEntities.Select(a => new CorrectiveActionSummaryDto(
            a.Id, a.ActionCode, a.FacilityId, a.Facility.Code, a.Facility.Name,
            a.RiskFindingId, a.RiskFinding.FindingCode, a.RiskFinding.Title, a.RiskFinding.CurrentLevel,
            a.Title, a.Priority, a.Status, a.AssignedToUserId,
            a.AssignedToUserId.HasValue ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName : null,
            a.DueDate, a.ProgressPercent, true,
            CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now),
            a.CompletedAt, a.CreatedAt)).ToList();

        var configDto = new RiskScoringConfigDto(
            activeConfig.Id, activeConfig.Version, activeConfig.LowMax, activeConfig.ModerateMax,
            activeConfig.HighMax, activeConfig.CriticalMin, activeConfig.LowSlaDays,
            activeConfig.ModerateSlaDays, activeConfig.HighSlaDays, activeConfig.CriticalSlaDays,
            activeConfig.IsActive, activeConfig.Notes, null, activeConfig.CreatedAt);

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
            org?.IsDemoData ?? false));
    }

    [HttpGet("facilities")]
    public async Task<ActionResult<IReadOnlyList<FacilityComparisonDto>>> GetFacilityComparison(
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        var dash = await GetDashboard(null, fromUtc, toUtc, cancellationToken);
        return dash.Value is not null ? Ok(dash.Value.FacilityComparison) : Ok(Array.Empty<FacilityComparisonDto>());
    }

    private static List<MonthlyTrendPointDto> BuildMonthlyTrends(
        List<Domain.Entities.RiskFinding> findings,
        List<Domain.Entities.CorrectiveAction> actions,
        List<Domain.Entities.Inspection> inspections,
        int months,
        DateTime nowUtc)
    {
        var points = new List<MonthlyTrendPointDto>(months);
        var currentMonthStart = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        for (var i = months - 1; i >= 0; i--)
        {
            var start = currentMonthStart.AddMonths(-i);
            var end = start.AddMonths(1);
            var mFindings = findings.Where(f => f.IdentifiedAt >= start && f.IdentifiedAt < end).ToList();
            var mActions = actions.Count(a => a.CompletedAt.HasValue && a.CompletedAt.Value >= start && a.CompletedAt.Value < end);
            var mInspections = inspections.Count(ins => ins.ApprovedAt.HasValue && ins.ApprovedAt.Value >= start && ins.ApprovedAt.Value < end);

            points.Add(new MonthlyTrendPointDto(
                start.ToString("MMM yyyy"),
                mFindings.Count,
                mFindings.Count(f => f.CurrentLevel is RiskLevel.High or RiskLevel.Critical),
                mActions,
                mInspections,
                mFindings.Count == 0 ? 0 : Math.Round(mFindings.Average(f => f.CurrentScore), 1)));
        }

        return points;
    }
}

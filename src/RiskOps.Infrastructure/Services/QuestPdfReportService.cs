using System.Text;
using Microsoft.EntityFrameworkCore;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RiskOps.Application.Abstractions;
using RiskOps.Application.DTOs;
using RiskOps.Application.Services;
using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Services;
using RiskOps.Domain.Workflows;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Infrastructure.Services;

public sealed class QuestPdfReportService : IReportService
{
    private const string SlateDark = "#0f172a";
    private const string SlateMuted = "#475569";
    private const string BorderGray = "#cbd5e1";
    private const string SurfaceLight = "#f8fafc";
    private const string AccentBlue = "#1d4ed8";

    // Limits concurrent native Skia PDF rendering to protect memory on small App Service tiers (e.g. B1).
    private static readonly SemaphoreSlim PdfRenderGate = new(3, 3);

    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;

    static QuestPdfReportService()
    {
        // QuestPDF Community License: free for educational/portfolio projects and orgs < $1M annual revenue.
        Settings.License = LicenseType.Community;
    }

    public QuestPdfReportService(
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

    public async Task<byte[]> GenerateFacilityRiskReportPdfAsync(
        Guid? facilityId,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken cancellationToken = default)
    {
        var org = await GetCurrentOrgAsync(cancellationToken);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);

        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);

        var facilitiesQuery = _db.Facilities.AsNoTracking().AsQueryable();
        if (facilityId.HasValue)
            facilitiesQuery = facilitiesQuery.Where(f => f.Id == facilityId.Value);
        else if (restricted is not null)
            facilitiesQuery = facilitiesQuery.Where(f => restricted.Contains(f.Id));

        var facilities = await facilitiesQuery.OrderBy(f => f.Code).ToListAsync(cancellationToken);
        if (facilityId.HasValue && facilities.Count == 0)
            throw new NotFoundException("Facility", facilityId.Value);

        var facilityIds = facilities.Select(f => f.Id).ToList();

        var findingsQuery = _db.RiskFindings
            .AsNoTracking()
            .Include(r => r.Facility)
            .Include(r => r.Asset)
            .Where(r => facilityIds.Contains(r.FacilityId));

        if (fromUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt >= fromUtc.Value);
        if (toUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt <= toUtc.Value);

        var findings = await findingsQuery
            .OrderByDescending(r => r.CurrentScore)
            .ThenBy(r => r.FindingCode)
            .Select(r => new
            {
                r.FindingCode,
                r.FacilityId,
                FacilityCode = r.Facility.Code,
                AssetTag = r.Asset != null ? r.Asset.AssetTag : null,
                r.Title,
                r.CurrentScore,
                r.CurrentLevel,
                r.Status
            })
            .ToListAsync(cancellationToken);

        var actions = await _db.CorrectiveActions
            .AsNoTracking()
            .Where(a => facilityIds.Contains(a.FacilityId) &&
                        a.Status != CorrectiveActionStatus.Completed &&
                        a.Status != CorrectiveActionStatus.Cancelled)
            .Select(a => new { a.Status, a.DueDate })
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var overdueCount = actions.Count(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now));
        var subtitle = facilityId.HasValue
            ? $"Facility Scope: {facilities[0].Code} — {facilities[0].Name}"
            : $"Portfolio Scope: {facilities.Count} Authorized Facility(ies)";

        return await BuildDocumentAsync(
            org.Name,
            org.IsDemoData,
            "Facility Risk Engineering Report",
            subtitle,
            DateRangeLabel(fromUtc, toUtc),
            content =>
            {
                content.Item().Element(c => RenderKpiStrip(c,
                [
                    ("Facilities", facilities.Count.ToString()),
                    ("Total Findings", findings.Count.ToString()),
                    ("Critical", findings.Count(f => f.CurrentLevel == RiskLevel.Critical).ToString()),
                    ("High", findings.Count(f => f.CurrentLevel == RiskLevel.High).ToString()),
                    ("Open Actions", actions.Count.ToString()),
                    ("Overdue Actions", overdueCount.ToString())
                ]));

                content.Item().PaddingTop(10).Element(c => RenderLevelDistributionBar(c, findings.Select(f => f.CurrentLevel).ToList()));

                content.Item().PaddingTop(12).Text("Facility Risk Summary").FontSize(12).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(58);
                        cols.RelativeColumn(2.2f);
                        cols.RelativeColumn(1.4f);
                        cols.ConstantColumn(46);
                        cols.ConstantColumn(48);
                        cols.ConstantColumn(48);
                        cols.ConstantColumn(50);
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h, "Code");
                        HeaderCell(h, "Facility");
                        HeaderCell(h, "Location");
                        HeaderCell(h, "Crit", true);
                        HeaderCell(h, "High", true);
                        HeaderCell(h, "Open", true);
                        HeaderCell(h, "Avg", true);
                    });

                    foreach (var f in facilities)
                    {
                        var fFindings = findings.Where(r => r.FacilityId == f.Id).ToList();
                        var avg = fFindings.Count == 0 ? 0 : fFindings.Average(r => r.CurrentScore);
                        BodyCell(h: table, f.Code);
                        BodyCell(h: table, f.Name);
                        BodyCell(h: table, $"{f.City}, {f.Country}");
                        BodyCell(h: table, fFindings.Count(r => r.CurrentLevel == RiskLevel.Critical).ToString(), true);
                        BodyCell(h: table, fFindings.Count(r => r.CurrentLevel == RiskLevel.High).ToString(), true);
                        BodyCell(h: table, fFindings.Count(r => r.Status is RiskFindingStatus.Open or RiskFindingStatus.InRemediation).ToString(), true);
                        BodyCell(h: table, avg.ToString("0.0"), true);
                    }
                });

                content.Item().PaddingTop(14).Text("Prioritized Risk Findings Register").FontSize(12).SemiBold().FontColor(SlateDark);
                if (findings.Count == 0)
                {
                    content.Item().Padding(10).Background(SurfaceLight).Text("No risk findings matched the selected criteria.").FontColor(SlateMuted);
                }
                else
                {
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(74);
                            cols.RelativeColumn(1.3f);
                            cols.RelativeColumn(2.4f);
                            cols.ConstantColumn(52);
                            cols.ConstantColumn(54);
                            cols.ConstantColumn(66);
                        });

                        table.Header(h =>
                        {
                            HeaderCell(h, "Code");
                            HeaderCell(h, "Facility / Asset");
                            HeaderCell(h, "Finding");
                            HeaderCell(h, "Score", true);
                            HeaderCell(h, "Level");
                            HeaderCell(h, "Status");
                        });

                        foreach (var r in findings.Take(100))
                        {
                            BodyCell(table, r.FindingCode);
                            BodyCell(table, r.AssetTag is null ? r.FacilityCode : $"{r.FacilityCode} / {r.AssetTag}");
                            BodyCell(table, r.Title);
                            BodyCell(table, $"{r.CurrentScore}/25", true);
                            table.Cell().BorderBottom(0.5f).BorderColor(BorderGray).Padding(4)
                                .Text(r.CurrentLevel.ToString()).FontSize(8).SemiBold().FontColor(LevelColor(r.CurrentLevel));
                            BodyCell(table, r.Status.ToString());
                        }
                    });
                }

                content.Item().PaddingTop(12).Border(0.5f).BorderColor(BorderGray).Background(SurfaceLight).Padding(8)
                    .Text(RiskScoringEngine.Disclaimer).FontSize(7.5f).FontColor(SlateMuted).Italic();
            }, cancellationToken);
    }

    public async Task<byte[]> GenerateInspectionReportPdfAsync(
        Guid inspectionId,
        CancellationToken cancellationToken = default)
    {
        var org = await GetCurrentOrgAsync(cancellationToken);

        var inspection = await _db.Inspections
            .AsNoTracking()
            .AsSplitQuery()
            .Include(i => i.Facility)
            .Include(i => i.InspectionAssets).ThenInclude(ia => ia.Asset)
            .Include(i => i.Items).ThenInclude(ii => ii.Asset)
            .Include(i => i.RiskFindings)
            .FirstOrDefaultAsync(i => i.Id == inspectionId, cancellationToken)
            ?? throw new NotFoundException("Inspection", inspectionId);

        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        var userIds = new List<Guid> { inspection.LeadInspectorId };
        if (inspection.ReviewedById.HasValue) userIds.Add(inspection.ReviewedById.Value);
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, cancellationToken);

        var inspectorName = users.GetValueOrDefault(inspection.LeadInspectorId)?.FullName ?? "Unknown";
        var reviewerName = inspection.ReviewedById.HasValue
            ? users.GetValueOrDefault(inspection.ReviewedById.Value)?.FullName ?? "Unknown"
            : "Pending Review";

        var items = inspection.Items.OrderBy(i => i.SortOrder).ToList();

        return await BuildDocumentAsync(
            org.Name,
            org.IsDemoData,
            $"Inspection Report — {inspection.InspectionNumber}",
            $"{inspection.Title} ({inspection.Facility.Code} — {inspection.Facility.Name})",
            $"Scheduled: {inspection.ScheduledDate:yyyy-MM-dd} | Status: {inspection.Status}",
            content =>
            {
                content.Item().Element(c => RenderKpiStrip(c,
                [
                    ("Status", inspection.Status.ToString()),
                    ("Type", inspection.Type.ToString()),
                    ("Checklist Items", items.Count.ToString()),
                    ("Failed Items", items.Count(i => i.Response == InspectionItemResponse.Fail).ToString()),
                    ("Observations", items.Count(i => i.Response == InspectionItemResponse.ObservationNeeded).ToString()),
                    ("Findings Linked", inspection.RiskFindings.Count.ToString())
                ]));

                content.Item().PaddingTop(10).Table(meta =>
                {
                    meta.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn();
                        c.RelativeColumn();
                    });
                    meta.Cell().Padding(4).Text(t => { t.Span("Lead Inspector: ").SemiBold(); t.Span(inspectorName); });
                    meta.Cell().Padding(4).Text(t => { t.Span("Reviewer: ").SemiBold(); t.Span(reviewerName); });
                    meta.Cell().Padding(4).Text(t => { t.Span("Facility: ").SemiBold(); t.Span($"{inspection.Facility.Name}, {inspection.Facility.City}"); });
                    meta.Cell().Padding(4).Text(t => { t.Span("Approved At (UTC): ").SemiBold(); t.Span(inspection.ApprovedAt?.ToString("yyyy-MM-dd HH:mm") ?? "—"); });
                });

                if (!string.IsNullOrWhiteSpace(inspection.ScopeSummary))
                {
                    content.Item().PaddingTop(8).Text("Inspection Scope").FontSize(11).SemiBold().FontColor(SlateDark);
                    content.Item().Text(inspection.ScopeSummary).FontSize(9).FontColor(SlateMuted);
                }

                content.Item().PaddingTop(12).Text("Checklist Evaluation").FontSize(12).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(26);
                        cols.RelativeColumn(1.1f);
                        cols.RelativeColumn(2.6f);
                        cols.ConstantColumn(68);
                        cols.RelativeColumn(1.8f);
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h, "#");
                        HeaderCell(h, "Category");
                        HeaderCell(h, "Inspection Criterion");
                        HeaderCell(h, "Result");
                        HeaderCell(h, "Observations");
                    });

                    var idx = 1;
                    foreach (var item in items)
                    {
                        BodyCell(table, (idx++).ToString());
                        BodyCell(table, item.Category.ToString());
                        BodyCell(table, item.Prompt);
                        var color = item.Response == InspectionItemResponse.Fail ? "#b91c1c"
                            : item.Response == InspectionItemResponse.ObservationNeeded ? "#a16207"
                            : item.Response == InspectionItemResponse.Pass ? "#15803d" : SlateMuted;
                        table.Cell().BorderBottom(0.5f).BorderColor(BorderGray).Padding(4)
                            .Text(item.Response.ToString()).FontSize(8).SemiBold().FontColor(color);
                        BodyCell(table, item.ObservationNotes ?? "—");
                    }
                });

                if (inspection.RiskFindings.Count > 0)
                {
                    content.Item().PaddingTop(12).Text("Identified Risk Findings").FontSize(12).SemiBold().FontColor(SlateDark);
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(74);
                            cols.RelativeColumn(2.8f);
                            cols.ConstantColumn(52);
                            cols.ConstantColumn(56);
                        });
                        table.Header(h =>
                        {
                            HeaderCell(h, "Code");
                            HeaderCell(h, "Finding Title");
                            HeaderCell(h, "Score", true);
                            HeaderCell(h, "Level");
                        });
                        foreach (var rf in inspection.RiskFindings.OrderByDescending(f => f.CurrentScore))
                        {
                            BodyCell(table, rf.FindingCode);
                            BodyCell(table, rf.Title);
                            BodyCell(table, $"{rf.CurrentScore}/25", true);
                            table.Cell().BorderBottom(0.5f).BorderColor(BorderGray).Padding(4)
                                .Text(rf.CurrentLevel.ToString()).FontSize(8).SemiBold().FontColor(LevelColor(rf.CurrentLevel));
                        }
                    });
                }

                content.Item().PaddingTop(14).BorderTop(0.75f).BorderColor(BorderGray).PaddingTop(8).Column(c =>
                {
                    c.Item().Text("Review & Summary Notes").FontSize(10).SemiBold().FontColor(SlateDark);
                    c.Item().Text($"Inspector Summary: {inspection.SummaryNotes ?? "None recorded."}").FontSize(8.5f).FontColor(SlateMuted);
                    c.Item().PaddingTop(4).Text($"Reviewer Notes: {inspection.ReviewNotes ?? "Pending final review."}").FontSize(8.5f).FontColor(SlateMuted);
                });
            }, cancellationToken);
    }

    public async Task<byte[]> GenerateCorrectiveActionsReportPdfAsync(
        Guid? facilityId,
        bool overdueOnly,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken cancellationToken = default)
    {
        var org = await GetCurrentOrgAsync(cancellationToken);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);

        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);

        var query = _db.CorrectiveActions
            .AsNoTracking()
            .Include(a => a.Facility)
            .Include(a => a.RiskFinding)
            .AsQueryable();

        if (facilityId.HasValue) query = query.Where(a => a.FacilityId == facilityId.Value);
        else if (restricted is not null) query = query.Where(a => restricted.Contains(a.FacilityId));

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.Management))
        {
            query = query.Where(a => a.AssignedToUserId == _currentUser.UserId);
        }

        if (fromUtc.HasValue) query = query.Where(a => a.CreatedAt >= fromUtc.Value);
        if (toUtc.HasValue) query = query.Where(a => a.CreatedAt <= toUtc.Value);

        var now = DateTime.UtcNow;
        var allActions = await query
            .OrderBy(a => a.DueDate)
            .Select(a => new
            {
                a.ActionCode,
                FacilityCode = a.Facility.Code,
                a.Title,
                FindingCode = a.RiskFinding.FindingCode,
                a.AssignedToUserId,
                a.Status,
                a.DueDate
            })
            .ToListAsync(cancellationToken);
        var actions = overdueOnly
            ? allActions.Where(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now)).ToList()
            : allActions;

        var assigneeIds = actions.Where(a => a.AssignedToUserId.HasValue).Select(a => a.AssignedToUserId!.Value).Distinct();
        var users = await _userDirectory.GetUsersByIdsAsync(assigneeIds, cancellationToken);
        var policy = await _db.EscalationPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, cancellationToken);
        var t1 = policy?.Tier1MaxDays ?? 7;
        var t2 = policy?.Tier2MaxDays ?? 14;

        return await BuildDocumentAsync(
            org.Name,
            org.IsDemoData,
            overdueOnly ? "Overdue Corrective Actions Report" : "Corrective Actions Tracker Report",
            overdueOnly ? "Escalated & Past-Due Remediation Items" : "All Authorized Corrective & Preventive Actions",
            DateRangeLabel(fromUtc, toUtc),
            content =>
            {
                content.Item().Element(c => RenderKpiStrip(c,
                [
                    ("Total Shown", actions.Count.ToString()),
                    ("Open / Assigned", actions.Count(a => a.Status is CorrectiveActionStatus.Open or CorrectiveActionStatus.Assigned).ToString()),
                    ("In Progress", actions.Count(a => a.Status is CorrectiveActionStatus.InProgress or CorrectiveActionStatus.Reopened).ToString()),
                    ("Pending Verify", actions.Count(a => a.Status == CorrectiveActionStatus.PendingVerification).ToString()),
                    ("Overdue", actions.Count(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now)).ToString()),
                    ("Completed", actions.Count(a => a.Status == CorrectiveActionStatus.Completed).ToString())
                ]));

                content.Item().PaddingTop(12).Text("Corrective Action Schedule").FontSize(12).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(68);
                        cols.ConstantColumn(48);
                        cols.RelativeColumn(2.4f);
                        cols.RelativeColumn(1.2f);
                        cols.ConstantColumn(62);
                        cols.ConstantColumn(58);
                        cols.ConstantColumn(50);
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h, "Action");
                        HeaderCell(h, "Fac");
                        HeaderCell(h, "Title / Linked Risk");
                        HeaderCell(h, "Owner");
                        HeaderCell(h, "Status");
                        HeaderCell(h, "Due (UTC)");
                        HeaderCell(h, "Escal.", true);
                    });

                    foreach (var a in actions.Take(120))
                    {
                        var isOver = CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now);
                        var tier = CorrectiveActionWorkflow.CalculateEscalationLevel(a.Status, a.DueDate, now, t1, t2);
                        var owner = a.AssignedToUserId.HasValue
                            ? users.GetValueOrDefault(a.AssignedToUserId.Value)?.FullName ?? "Assigned"
                            : "Unassigned";

                        BodyCell(table, a.ActionCode);
                        BodyCell(table, a.FacilityCode);
                        BodyCell(table, $"{a.Title} ({a.FindingCode})");
                        BodyCell(table, owner);
                        BodyCell(table, a.Status.ToString());
                        table.Cell().BorderBottom(0.5f).BorderColor(BorderGray).Padding(4)
                            .Text(a.DueDate.ToString("yyyy-MM-dd")).FontSize(7.5f)
                            .FontColor(isOver ? "#b91c1c" : SlateDark);
                        BodyCell(table, tier > 0 ? $"T{tier}" : "—", true);
                    }
                });
            }, cancellationToken);
    }

    public async Task<byte[]> GenerateExecutiveSummaryPdfAsync(
        Guid? facilityId,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken cancellationToken = default)
    {
        var org = await GetCurrentOrgAsync(cancellationToken);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);

        var facilities = await _db.Facilities.AsNoTracking()
            .Where(f => (!facilityId.HasValue || f.Id == facilityId.Value) && (restricted == null || restricted.Contains(f.Id)))
            .OrderBy(f => f.Code)
            .Select(f => new { f.Id, f.Code, f.Name })
            .ToListAsync(cancellationToken);

        var facilityIds = facilities.Select(f => f.Id).ToList();
        var assetCount = await _db.Assets.AsNoTracking().CountAsync(a => facilityIds.Contains(a.FacilityId), cancellationToken);
        var inspectionCount = await _db.Inspections.AsNoTracking().CountAsync(i => facilityIds.Contains(i.FacilityId), cancellationToken);

        var findingsQuery = _db.RiskFindings.AsNoTracking().Where(r => facilityIds.Contains(r.FacilityId));
        if (fromUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt >= fromUtc.Value);
        if (toUtc.HasValue) findingsQuery = findingsQuery.Where(r => r.IdentifiedAt <= toUtc.Value);
        var findings = await findingsQuery
            .Select(r => new { r.FacilityId, r.Status, r.CurrentLevel, r.CurrentScore, r.Category })
            .ToListAsync(cancellationToken);

        var actions = await _db.CorrectiveActions.AsNoTracking()
            .Where(a => facilityIds.Contains(a.FacilityId))
            .Select(a => new { a.FacilityId, a.Status, a.DueDate })
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var openFindings = findings.Where(f => f.Status is RiskFindingStatus.Open or RiskFindingStatus.InRemediation).ToList();
        var overdueActions = actions.Count(a => CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now));

        var categories = findings
            .GroupBy(f => f.Category)
            .Select(g => new { Category = g.Key.ToString(), Count = g.Count(), AvgScore = g.Average(x => x.CurrentScore) })
            .OrderByDescending(x => x.Count)
            .ToList();

        return await BuildDocumentAsync(
            org.Name,
            org.IsDemoData,
            "Executive Management Risk Summary",
            $"Organization: {org.Name} · Industry: {org.Industry}",
            DateRangeLabel(fromUtc, toUtc),
            content =>
            {
                content.Item().Element(c => RenderKpiStrip(c,
                [
                    ("Facilities", facilities.Count.ToString()),
                    ("Assets", assetCount.ToString()),
                    ("Inspections", inspectionCount.ToString()),
                    ("Open Risks", openFindings.Count.ToString()),
                    ("Critical Open", openFindings.Count(f => f.CurrentLevel == RiskLevel.Critical).ToString()),
                    ("Overdue CAPAs", overdueActions.ToString())
                ]));

                content.Item().PaddingTop(10).Element(c => RenderLevelDistributionBar(c, openFindings.Select(f => f.CurrentLevel).ToList()));

                content.Item().PaddingTop(14).Text("Risk Exposure by Facility").FontSize(12).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(58);
                        cols.RelativeColumn(2.4f);
                        cols.ConstantColumn(44);
                        cols.ConstantColumn(44);
                        cols.ConstantColumn(46);
                        cols.ConstantColumn(54);
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h, "Code");
                        HeaderCell(h, "Facility");
                        HeaderCell(h, "Crit", true);
                        HeaderCell(h, "High", true);
                        HeaderCell(h, "Overdue", true);
                        HeaderCell(h, "Avg Score", true);
                    });
                    foreach (var f in facilities)
                    {
                        var ff = openFindings.Where(r => r.FacilityId == f.Id).ToList();
                        var over = actions.Count(a => a.FacilityId == f.Id && CorrectiveActionWorkflow.IsOverdue(a.Status, a.DueDate, now));
                        var avg = ff.Count == 0 ? 0 : ff.Average(x => x.CurrentScore);
                        BodyCell(table, f.Code);
                        BodyCell(table, f.Name);
                        BodyCell(table, ff.Count(r => r.CurrentLevel == RiskLevel.Critical).ToString(), true);
                        BodyCell(table, ff.Count(r => r.CurrentLevel == RiskLevel.High).ToString(), true);
                        BodyCell(table, over.ToString(), true);
                        BodyCell(table, avg.ToString("0.0"), true);
                    }
                });

                content.Item().PaddingTop(14).Text("Risk Category Analysis").FontSize(12).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(2.5f);
                        cols.ConstantColumn(80);
                        cols.ConstantColumn(90);
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h, "Category");
                        HeaderCell(h, "Findings Count", true);
                        HeaderCell(h, "Average Score", true);
                    });
                    foreach (var cat in categories)
                    {
                        BodyCell(table, cat.Category);
                        BodyCell(table, cat.Count.ToString(), true);
                        BodyCell(table, cat.AvgScore.ToString("0.0"), true);
                    }
                });

                content.Item().PaddingTop(12).Border(0.5f).BorderColor(BorderGray).Background(SurfaceLight).Padding(8)
                    .Text(RiskScoringEngine.Disclaimer).FontSize(7.5f).FontColor(SlateMuted).Italic();
            }, cancellationToken);
    }

    public async Task<byte[]> GenerateAssetMaintenanceReportPdfAsync(
        Guid? facilityId,
        bool overdueOnly,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken cancellationToken = default)
    {
        var org = await GetCurrentOrgAsync(cancellationToken);
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);

        var assetsQuery = _db.Assets.AsNoTracking().Include(a => a.Facility).AsQueryable();
        if (facilityId.HasValue) assetsQuery = assetsQuery.Where(a => a.FacilityId == facilityId.Value);
        else if (restricted is not null) assetsQuery = assetsQuery.Where(a => restricted.Contains(a.FacilityId));

        var now = DateTime.UtcNow;
        if (overdueOnly)
            assetsQuery = assetsQuery.Where(a => a.Status != AssetStatus.Decommissioned && a.NextMaintenanceAt.HasValue && a.NextMaintenanceAt < now);

        var assets = await assetsQuery
            .OrderBy(a => a.Facility.Code).ThenBy(a => a.NextMaintenanceAt ?? DateTime.MaxValue)
            .Select(a => new
            {
                a.Id, a.AssetTag, a.Name, a.Category, a.Status, a.Criticality,
                FacilityCode = a.Facility.Code, a.LastMaintenanceAt, a.NextMaintenanceAt
            })
            .ToListAsync(cancellationToken);

        var assetIds = assets.Select(a => a.Id).ToList();
        var recordsQuery = _db.AssetMaintenanceRecords.AsNoTracking()
            .Where(m => assetIds.Contains(m.AssetId));
        if (fromUtc.HasValue) recordsQuery = recordsQuery.Where(m => m.PerformedAt >= fromUtc.Value);
        if (toUtc.HasValue) recordsQuery = recordsQuery.Where(m => m.PerformedAt <= toUtc.Value);

        var records = await recordsQuery
            .OrderByDescending(m => m.PerformedAt)
            .Take(100)
            .Select(m => new
            {
                m.AssetId, m.PerformedAt, m.MaintenanceType, m.Outcome, m.WorkOrderReference, m.Summary, m.PerformedByUserId
            })
            .ToListAsync(cancellationToken);

        var assetTagLookup = assets.ToDictionary(a => a.Id, a => a.AssetTag);
        var users = await _userDirectory.GetUsersByIdsAsync(records.Select(r => r.PerformedByUserId), cancellationToken);
        var overdueCount = assets.Count(a => a.Status != AssetStatus.Decommissioned && a.NextMaintenanceAt.HasValue && a.NextMaintenanceAt < now);
        var subtitle = overdueOnly
            ? $"Assets with Overdue Preventive Maintenance ({assets.Count} asset(s))"
            : $"Asset Condition & Maintenance Summary ({assets.Count} asset(s))";

        return await BuildDocumentAsync(
            org.Name, org.IsDemoData,
            "Asset Maintenance & Lifecycle Report",
            subtitle,
            DateRangeLabel(fromUtc, toUtc),
            content =>
            {
                content.Item().Element(c => RenderKpiStrip(c,
                [
                    ("Assets In Scope", assets.Count.ToString()),
                    ("Operational", assets.Count(a => a.Status == AssetStatus.Operational).ToString()),
                    ("Degraded / Down", assets.Count(a => a.Status is AssetStatus.Degraded or AssetStatus.OutOfService or AssetStatus.UnderMaintenance).ToString()),
                    ("Mission Critical", assets.Count(a => a.Criticality == AssetCriticality.MissionCritical).ToString()),
                    ("Overdue PM", overdueCount.ToString()),
                    ("Logs Shown", records.Count.ToString())
                ]));

                content.Item().PaddingTop(12).Text("Asset Maintenance Schedule").FontSize(11).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(60);
                        cols.ConstantColumn(48);
                        cols.RelativeColumn(2.1f);
                        cols.ConstantColumn(72);
                        cols.ConstantColumn(68);
                        cols.ConstantColumn(62);
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h, "Tag");
                        HeaderCell(h, "Fac");
                        HeaderCell(h, "Asset");
                        HeaderCell(h, "Status");
                        HeaderCell(h, "Last PM");
                        HeaderCell(h, "Next PM");
                    });
                    foreach (var a in assets.Take(100))
                    {
                        var isOver = a.Status != AssetStatus.Decommissioned && a.NextMaintenanceAt.HasValue && a.NextMaintenanceAt < now;
                        BodyCell(table, a.AssetTag);
                        BodyCell(table, a.FacilityCode);
                        BodyCell(table, $"{a.Name} ({a.Criticality})");
                        BodyCell(table, a.Status.ToString());
                        BodyCell(table, a.LastMaintenanceAt?.ToString("yyyy-MM-dd") ?? "—");
                        table.Cell().BorderBottom(0.5f).BorderColor(BorderGray).Padding(4)
                            .Text(a.NextMaintenanceAt?.ToString("yyyy-MM-dd") ?? "—").FontSize(7.5f)
                            .FontColor(isOver ? "#b91c1c" : SlateDark);
                    }
                });

                content.Item().PaddingTop(12).Text("Recent Maintenance Logs").FontSize(11).SemiBold().FontColor(SlateDark);
                if (records.Count == 0)
                {
                    content.Item().PaddingTop(4).Text("No maintenance records found for the selected scope and date window.").FontSize(8.5f).FontColor(SlateMuted);
                }
                else
                {
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(58);
                            cols.ConstantColumn(58);
                            cols.ConstantColumn(78);
                            cols.ConstantColumn(68);
                            cols.RelativeColumn(2f);
                            cols.RelativeColumn(1f);
                        });
                        table.Header(h =>
                        {
                            HeaderCell(h, "Date");
                            HeaderCell(h, "Tag");
                            HeaderCell(h, "Type");
                            HeaderCell(h, "Outcome");
                            HeaderCell(h, "Summary");
                            HeaderCell(h, "Technician");
                        });
                        foreach (var m in records)
                        {
                            BodyCell(table, m.PerformedAt.ToString("yyyy-MM-dd"));
                            BodyCell(table, assetTagLookup.GetValueOrDefault(m.AssetId, "—"));
                            BodyCell(table, m.MaintenanceType);
                            BodyCell(table, m.Outcome.ToString());
                            BodyCell(table, m.Summary);
                            BodyCell(table, users.GetValueOrDefault(m.PerformedByUserId)?.FullName ?? "Unknown");
                        }
                    });
                }
            }, cancellationToken);
    }

    public async Task<byte[]> GenerateHistoricalComparisonPdfAsync(
        Guid? facilityId,
        int windowDays,
        CancellationToken cancellationToken = default)
    {
        var days = Math.Clamp(windowDays, 30, 365);
        var org = await GetCurrentOrgAsync(cancellationToken);
        var (rows, curStart, now, priorStart) = await BuildHistoricalComparisonRowsAsync(facilityId, days, cancellationToken);

        return await BuildDocumentAsync(
            org.Name, org.IsDemoData,
            $"Historical Risk Comparison Report ({days}-Day Windows)",
            $"Current ({curStart:yyyy-MM-dd} to {now:yyyy-MM-dd}) vs Prior ({priorStart:yyyy-MM-dd} to {curStart:yyyy-MM-dd})",
            $"Window: {days} days each",
            content =>
            {
                content.Item().Element(c => RenderKpiStrip(c,
                [
                    ("Current Findings", rows.Sum(r => r.CurrentFindings).ToString()),
                    ("Prior Findings", rows.Sum(r => r.PriorFindings).ToString()),
                    ("Cur High/Crit", rows.Sum(r => r.CurrentHighCritical).ToString()),
                    ("Cur Insp Approved", rows.Sum(r => r.CurrentInspectionsApproved).ToString()),
                    ("Cur CAPAs Done", rows.Sum(r => r.CurrentActionsCompleted).ToString()),
                    ("Prior CAPAs Done", rows.Sum(r => r.PriorActionsCompleted).ToString())
                ]));

                content.Item().PaddingTop(12).Text("Facility Period-over-Period Movement").FontSize(11).SemiBold().FontColor(SlateDark);
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(52);
                        cols.RelativeColumn(1.8f);
                        cols.ConstantColumn(48);
                        cols.ConstantColumn(48);
                        cols.ConstantColumn(52);
                        cols.ConstantColumn(52);
                        cols.ConstantColumn(52);
                        cols.ConstantColumn(52);
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h, "Code");
                        HeaderCell(h, "Facility");
                        HeaderCell(h, "Fnd Cur", true);
                        HeaderCell(h, "Fnd Prv", true);
                        HeaderCell(h, "CAPA Cur", true);
                        HeaderCell(h, "CAPA Prv", true);
                        HeaderCell(h, "Avg Cur", true);
                        HeaderCell(h, "Score Δ", true);
                    });
                    foreach (var r in rows)
                    {
                        BodyCell(table, r.FacilityCode);
                        BodyCell(table, r.FacilityName);
                        BodyCell(table, r.CurrentFindings.ToString(), true);
                        BodyCell(table, r.PriorFindings.ToString(), true);
                        BodyCell(table, r.CurrentActionsCompleted.ToString(), true);
                        BodyCell(table, r.PriorActionsCompleted.ToString(), true);
                        BodyCell(table, r.CurrentAvgScore.ToString("0.0"), true);
                        BodyCell(table, r.AvgScoreDelta > 0 ? $"+{r.AvgScoreDelta:0.0}" : r.AvgScoreDelta.ToString("0.0"), true);
                    }
                });

                content.Item().PaddingTop(12).Border(0.5f).BorderColor(BorderGray).Background(SurfaceLight).Padding(8)
                    .Text(RiskScoringEngine.Disclaimer).FontSize(7.5f).FontColor(SlateMuted).Italic();
            }, cancellationToken);
    }

    public async Task<string> GenerateHistoricalComparisonCsvAsync(
        Guid? facilityId,
        int windowDays,
        CancellationToken cancellationToken = default)
    {
        var days = Math.Clamp(windowDays, 30, 365);
        var (rows, _, _, _) = await BuildHistoricalComparisonRowsAsync(facilityId, days, cancellationToken);
        var sb = new StringBuilder();
        sb.AppendLine("FacilityCode,FacilityName,WindowDays,CurrentFindings,PriorFindings,CurrentHighCritical,PriorHighCritical,CurrentInspectionsApproved,PriorInspectionsApproved,CurrentActionsCompleted,PriorActionsCompleted,CurrentAvgScore,PriorAvgScore,AvgScoreDelta");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(',',
                CodeAndConcurrencyHelper.EscapeCsv(r.FacilityCode),
                CodeAndConcurrencyHelper.EscapeCsv(r.FacilityName),
                days,
                r.CurrentFindings, r.PriorFindings,
                r.CurrentHighCritical, r.PriorHighCritical,
                r.CurrentInspectionsApproved, r.PriorInspectionsApproved,
                r.CurrentActionsCompleted, r.PriorActionsCompleted,
                r.CurrentAvgScore.ToString("0.0"), r.PriorAvgScore.ToString("0.0"), r.AvgScoreDelta.ToString("0.0")));
        }
        return sb.ToString();
    }

    private async Task<(IReadOnlyList<HistoricalWindowFacilityRowDto> Rows, DateTime CurrentStart, DateTime Now, DateTime PriorStart)>
        BuildHistoricalComparisonRowsAsync(Guid? facilityId, int windowDays, CancellationToken ct)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(ct);
        if (facilityId.HasValue)
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, ct);

        var facilitiesQuery = _db.Facilities.AsNoTracking().AsQueryable();
        if (facilityId.HasValue) facilitiesQuery = facilitiesQuery.Where(f => f.Id == facilityId.Value);
        else if (restricted is not null) facilitiesQuery = facilitiesQuery.Where(f => restricted.Contains(f.Id));
        var facilities = await facilitiesQuery.OrderBy(f => f.Code).Select(f => new { f.Id, f.Code, f.Name }).ToListAsync(ct);
        var facIds = facilities.Select(f => f.Id).ToList();

        var now = DateTime.UtcNow;
        var curStart = now.AddDays(-windowDays);
        var priorStart = curStart.AddDays(-windowDays);
        if (facIds.Count == 0)
            return ([], curStart, now, priorStart);

        var findings = await _db.RiskFindings.AsNoTracking()
            .Where(r => facIds.Contains(r.FacilityId) && r.IdentifiedAt >= priorStart && r.IdentifiedAt <= now)
            .Select(r => new { r.FacilityId, r.IdentifiedAt, r.CurrentScore, r.CurrentLevel })
            .ToListAsync(ct);

        var inspections = await _db.Inspections.AsNoTracking()
            .Where(i => facIds.Contains(i.FacilityId) && i.ApprovedAt.HasValue && i.ApprovedAt >= priorStart && i.ApprovedAt <= now)
            .Select(i => new { i.FacilityId, i.ApprovedAt })
            .ToListAsync(ct);

        var actions = await _db.CorrectiveActions.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId) && a.CompletedAt.HasValue && a.CompletedAt >= priorStart && a.CompletedAt <= now)
            .Select(a => new { a.FacilityId, a.CompletedAt })
            .ToListAsync(ct);

        var findingsByFac = findings.ToLookup(x => x.FacilityId);
        var inspectionsByFac = inspections.ToLookup(x => x.FacilityId);
        var actionsByFac = actions.ToLookup(x => x.FacilityId);

        var rows = facilities.Select(f =>
        {
            var facFindings = findingsByFac[f.Id];
            var curF = facFindings.Where(x => x.IdentifiedAt >= curStart).ToList();
            var prvF = facFindings.Where(x => x.IdentifiedAt < curStart).ToList();
            var facInsp = inspectionsByFac[f.Id];
            var facAct = actionsByFac[f.Id];
            var curAvg = curF.Count == 0 ? 0 : Math.Round(curF.Average(x => x.CurrentScore), 1);
            var prvAvg = prvF.Count == 0 ? 0 : Math.Round(prvF.Average(x => x.CurrentScore), 1);
            return new HistoricalWindowFacilityRowDto(
                f.Id, f.Code, f.Name,
                curF.Count, prvF.Count,
                curF.Count(x => x.CurrentLevel is RiskLevel.High or RiskLevel.Critical),
                prvF.Count(x => x.CurrentLevel is RiskLevel.High or RiskLevel.Critical),
                facInsp.Count(x => x.ApprovedAt >= curStart),
                facInsp.Count(x => x.ApprovedAt < curStart),
                facAct.Count(x => x.CompletedAt >= curStart),
                facAct.Count(x => x.CompletedAt < curStart),
                curAvg, prvAvg, Math.Round(curAvg - prvAvg, 1));
        }).ToList();

        return (rows, curStart, now, priorStart);
    }

    private async Task<Domain.Entities.Organization> GetCurrentOrgAsync(CancellationToken ct)
    {
        return await _db.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == _currentUser.OrganizationId, ct)
            ?? throw new NotFoundException("Organization", _currentUser.OrganizationId);
    }

    private static async Task<byte[]> BuildDocumentAsync(
        string orgName,
        bool isDemoData,
        string reportTitle,
        string subtitle,
        string dateRange,
        Action<ColumnDescriptor> composeBody,
        CancellationToken cancellationToken)
    {
        if (!await PdfRenderGate.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken))
        {
            throw new ServiceUnavailableException(
                "PDF report generator is temporarily busy. Please retry in a few seconds.",
                "pdf_renderer_busy",
                retryAfterSeconds: 5);
        }
        try
        {
            return BuildDocument(orgName, isDemoData, reportTitle, subtitle, dateRange, composeBody);
        }
        finally
        {
            PdfRenderGate.Release();
        }
    }

    private static byte[] BuildDocument(
        string orgName,
        bool isDemoData,
        string reportTitle,
        string subtitle,
        string dateRange,
        Action<ColumnDescriptor> composeBody)
    {
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor(SlateDark));

                page.Header().BorderBottom(1.5f).BorderColor(SlateDark).PaddingBottom(8).Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text(t =>
                        {
                            t.Span("RISKOPS").FontSize(13).Bold().FontColor(SlateDark);
                            t.Span("  |  Property Risk Intelligence & Loss Prevention").FontSize(8.5f).FontColor(AccentBlue);
                        });
                        col.Item().PaddingTop(3).Text(reportTitle).FontSize(14).SemiBold().FontColor(SlateDark);
                        col.Item().Text(subtitle).FontSize(8.5f).FontColor(SlateMuted);
                    });

                    row.ConstantItem(155).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text(orgName).FontSize(8.5f).SemiBold();
                        col.Item().AlignRight().Text($"Generated: {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(7.5f).FontColor(SlateMuted);
                        col.Item().AlignRight().Text(dateRange).FontSize(7.5f).FontColor(SlateMuted);
                        if (isDemoData)
                        {
                            col.Item().PaddingTop(2).AlignRight().Text("SAMPLE / DEMO DATA")
                                .FontSize(7).Bold().FontColor("#b45309");
                        }
                    });
                });

                page.Content().PaddingTop(12).Column(composeBody);

                page.Footer().BorderTop(0.5f).BorderColor(BorderGray).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text("Independent Educational Portfolio Project · Not affiliated with FM · Risk scores do not predict financial losses.")
                        .FontSize(7).FontColor(SlateMuted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.Span("Page ").FontSize(7).FontColor(SlateMuted);
                        t.CurrentPageNumber().FontSize(7).FontColor(SlateDark);
                        t.Span(" of ").FontSize(7).FontColor(SlateMuted);
                        t.TotalPages().FontSize(7).FontColor(SlateDark);
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    private static void RenderKpiStrip(IContainer container, (string Label, string Value)[] items)
    {
        container.Row(row =>
        {
            foreach (var (label, value) in items)
            {
                row.RelativeItem().Padding(2).Border(0.5f).BorderColor(BorderGray).Background(SurfaceLight).Padding(6).Column(col =>
                {
                    col.Item().Text(label.ToUpperInvariant()).FontSize(6.5f).SemiBold().FontColor(SlateMuted);
                    col.Item().PaddingTop(2).Text(value).FontSize(13).Bold().FontColor(SlateDark);
                });
            }
        });
    }

    private static void RenderLevelDistributionBar(IContainer container, IReadOnlyList<RiskLevel> levels)
    {
        var total = Math.Max(1, levels.Count);
        var crit = levels.Count(l => l == RiskLevel.Critical);
        var high = levels.Count(l => l == RiskLevel.High);
        var mod = levels.Count(l => l == RiskLevel.Moderate);
        var low = levels.Count(l => l == RiskLevel.Low);

        container.Column(col =>
        {
            col.Item().Text("Risk Level Distribution").FontSize(9).SemiBold().FontColor(SlateDark);
            col.Item().PaddingTop(3).Row(row =>
            {
                if (crit > 0) row.RelativeItem(crit).Height(10).Background("#b91c1c");
                if (high > 0) row.RelativeItem(high).Height(10).Background("#c2410c");
                if (mod > 0) row.RelativeItem(mod).Height(10).Background("#ca8a04");
                if (low > 0) row.RelativeItem(low).Height(10).Background("#15803d");
                if (levels.Count == 0) row.RelativeItem(total).Height(10).Background("#e2e8f0");
            });
            col.Item().PaddingTop(3).Text($"Critical: {crit}   ·   High: {high}   ·   Moderate: {mod}   ·   Low: {low}")
                .FontSize(7.5f).FontColor(SlateMuted);
        });
    }

    private static void HeaderCell(TableCellDescriptor h, string text, bool alignRight = false)
    {
        var cell = h.Cell().Background(SlateDark).Padding(4.5f);
        if (alignRight) cell.AlignRight().Text(text).FontSize(7.5f).SemiBold().FontColor(Colors.White);
        else cell.Text(text).FontSize(7.5f).SemiBold().FontColor(Colors.White);
    }

    private static void BodyCell(TableDescriptor h, string text, bool alignRight = false)
    {
        var cell = h.Cell().BorderBottom(0.5f).BorderColor(BorderGray).Padding(4);
        if (alignRight) cell.AlignRight().Text(text).FontSize(7.5f).FontColor(SlateDark);
        else cell.Text(text).FontSize(7.5f).FontColor(SlateDark);
    }

    private static string LevelColor(RiskLevel level) => level switch
    {
        RiskLevel.Critical => "#b91c1c",
        RiskLevel.High => "#c2410c",
        RiskLevel.Moderate => "#a16207",
        _ => "#15803d"
    };

    private static string DateRangeLabel(DateTime? from, DateTime? to) =>
        (from, to) switch
        {
            (not null, not null) => $"Period: {from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
            (not null, null) => $"From: {from:yyyy-MM-dd}",
            (null, not null) => $"Through: {to:yyyy-MM-dd}",
            _ => "Period: All Time"
        };
}

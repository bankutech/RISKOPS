using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.DTOs;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/reports")]
[Authorize]
[Microsoft.AspNetCore.Http.Timeouts.RequestTimeout("reports")]
public sealed class ReportsController : ControllerBase
{
    private readonly IReportService _reports;
    private readonly IAuditService _audit;

    public ReportsController(IReportService reports, IAuditService audit)
    {
        _reports = reports;
        _audit = audit;
    }

    [HttpGet("catalog")]
    public ActionResult<IReadOnlyList<ReportMetadataDto>> GetCatalog() => Ok(new[]
    {
        new ReportMetadataDto("facility-risk", "Facility Risk Engineering Report", "Risk level distribution, facility matrix summary, and prioritized risk findings register.", "PDF", false),
        new ReportMetadataDto("executive-summary", "Executive Management Risk Summary", "Portfolio-level KPI snapshot, facility exposure comparison, and risk category analysis.", "PDF", false),
        new ReportMetadataDto("corrective-actions", "Corrective Actions Tracker Report", "All authorized corrective actions with ownership, workflow state, due dates, and escalation tiers.", "PDF", false),
        new ReportMetadataDto("overdue-actions", "Overdue & Escalated Actions Report", "Focused report of past-due remediation actions requiring escalation or engineering follow-up.", "PDF", false),
        new ReportMetadataDto("asset-maintenance", "Asset Maintenance & Lifecycle Report", "Asset operational condition, overdue preventive maintenance schedule, and recent service log history.", "PDF", false),
        new ReportMetadataDto("historical-comparison-pdf", "Historical Comparison Report (PDF)", "Period-over-period comparison of findings, approvals, CAPA closures, and average risk scores.", "PDF", false),
        new ReportMetadataDto("historical-comparison-csv", "Historical Comparison Export (CSV)", "Spreadsheet-ready period-over-period comparison rows for BI and executive packs.", "CSV", false),
        new ReportMetadataDto("inspection", "Digital Inspection Report", "Single-inspection criterion-by-criterion checklist results, observations, findings, and review notes.", "PDF", true)
    });

    [HttpGet("facility-risk")]
    public async Task<IActionResult> FacilityRiskReport(
        [FromQuery] Guid? facilityId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var pdf = await _reports.GenerateFacilityRiskReportPdfAsync(facilityId, fromUtc, toUtc, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", "facility-risk", facilityId: facilityId,
            metadata: new { fromUtc, toUtc, bytes = pdf.Length }, cancellationToken: cancellationToken);
        return File(pdf, "application/pdf", $"riskops-facility-risk-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("inspections/{inspectionId:guid}")]
    public async Task<IActionResult> InspectionReport(
        Guid inspectionId,
        [FromServices] IRiskOpsDbContext db,
        CancellationToken cancellationToken)
    {
        var pdf = await _reports.GenerateInspectionReportPdfAsync(inspectionId, cancellationToken);
        var facilityId = await db.Inspections.AsNoTracking()
            .Where(i => i.Id == inspectionId)
            .Select(i => (Guid?)i.FacilityId)
            .FirstOrDefaultAsync(cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", $"inspection:{inspectionId}",
            facilityId: facilityId,
            metadata: new { bytes = pdf.Length }, cancellationToken: cancellationToken);
        return File(pdf, "application/pdf", $"riskops-inspection-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("corrective-actions")]
    public async Task<IActionResult> CorrectiveActionsReport(
        [FromQuery] Guid? facilityId,
        [FromQuery] bool overdueOnly,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var pdf = await _reports.GenerateCorrectiveActionsReportPdfAsync(facilityId, overdueOnly, fromUtc, toUtc, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", overdueOnly ? "overdue-actions" : "corrective-actions",
            facilityId: facilityId, metadata: new { overdueOnly, fromUtc, toUtc, bytes = pdf.Length }, cancellationToken: cancellationToken);
        var suffix = overdueOnly ? "overdue-actions" : "corrective-actions";
        return File(pdf, "application/pdf", $"riskops-{suffix}-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("executive-summary")]
    public async Task<IActionResult> ExecutiveSummaryReport(
        [FromQuery] Guid? facilityId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var pdf = await _reports.GenerateExecutiveSummaryPdfAsync(facilityId, fromUtc, toUtc, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", "executive-summary", facilityId: facilityId,
            metadata: new { fromUtc, toUtc, bytes = pdf.Length }, cancellationToken: cancellationToken);
        return File(pdf, "application/pdf", $"riskops-executive-summary-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("asset-maintenance")]
    public async Task<IActionResult> AssetMaintenanceReport(
        [FromQuery] Guid? facilityId,
        [FromQuery] bool overdueOnly,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var pdf = await _reports.GenerateAssetMaintenanceReportPdfAsync(facilityId, overdueOnly, fromUtc, toUtc, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", "asset-maintenance", facilityId: facilityId,
            metadata: new { overdueOnly, fromUtc, toUtc, bytes = pdf.Length }, cancellationToken: cancellationToken);
        return File(pdf, "application/pdf", $"riskops-asset-maintenance-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("historical-comparison")]
    public async Task<IActionResult> HistoricalComparisonReport(
        [FromQuery] Guid? facilityId,
        [FromQuery] int windowDays = 90,
        [FromQuery] string format = "pdf",
        CancellationToken cancellationToken = default)
    {
        var days = Math.Clamp(windowDays, 30, 365);
        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var csv = await _reports.GenerateHistoricalComparisonCsvAsync(facilityId, days, cancellationToken);
            var bytes = System.Text.Encoding.UTF8.GetBytes(csv);
            await _audit.LogAsync("Report.Generated", "Report", "historical-comparison-csv", facilityId: facilityId,
                metadata: new { windowDays = days, bytes = bytes.Length }, cancellationToken: cancellationToken);
            return File(bytes, "text/csv; charset=utf-8", $"riskops-historical-comparison-{days}d-{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        var pdf = await _reports.GenerateHistoricalComparisonPdfAsync(facilityId, days, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", "historical-comparison-pdf", facilityId: facilityId,
            metadata: new { windowDays = days, bytes = pdf.Length }, cancellationToken: cancellationToken);
        return File(pdf, "application/pdf", $"riskops-historical-comparison-{days}d-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }
}

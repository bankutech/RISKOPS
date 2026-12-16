using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    public async Task<IActionResult> InspectionReport(Guid inspectionId, CancellationToken cancellationToken)
    {
        var pdf = await _reports.GenerateInspectionReportPdfAsync(inspectionId, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", $"inspection:{inspectionId}",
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
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var pdf = await _reports.GenerateExecutiveSummaryPdfAsync(fromUtc, toUtc, cancellationToken);
        await _audit.LogAsync("Report.Generated", "Report", "executive-summary",
            metadata: new { fromUtc, toUtc, bytes = pdf.Length }, cancellationToken: cancellationToken);
        return File(pdf, "application/pdf", $"riskops-executive-summary-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }
}

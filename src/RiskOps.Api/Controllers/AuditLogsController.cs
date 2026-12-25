using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Application.DTOs;
using RiskOps.Application.Services;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Entities;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/audit-logs")]
[Authorize(Roles = RoleNames.Administrator)]
public sealed class AuditLogsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuditService _audit;

    public AuditLogsController(RiskOpsDbContext db, ICurrentUserService currentUser, IAuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> GetAuditLogs(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] string? entityType,
        [FromQuery] string? actionType,
        [FromQuery] Guid? facilityId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        var query = BuildFilteredQuery(pageQuery.Search, entityType, actionType, facilityId, fromUtc, toUtc);

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(al => al.OccurredAt)
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .ToListAsync(cancellationToken);

        var facIds = rows.Where(r => r.FacilityId.HasValue).Select(r => r.FacilityId!.Value).Distinct().ToList();
        var facNames = facIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Facilities.AsNoTracking()
                .Where(f => facIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id, f => f.Name, cancellationToken);

        var items = rows.Select(al => new AuditLogDto(
            al.Id, al.OrganizationId, al.FacilityId,
            al.FacilityId.HasValue ? facNames.GetValueOrDefault(al.FacilityId.Value) : null,
            al.UserId, al.UserEmail, al.ActionType, al.EntityType, al.EntityId,
            al.PreviousValueJson, al.NewValueJson, al.MetadataJson,
            al.CorrelationId, al.IpAddress, al.OccurredAt)).ToList();

        return Ok(new PagedResult<AuditLogDto>(items, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("export/csv")]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] string? search,
        [FromQuery] string? entityType,
        [FromQuery] string? actionType,
        [FromQuery] Guid? facilityId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken cancellationToken)
    {
        const int maxExportRows = 5000;
        var rows = await BuildFilteredQuery(search, entityType, actionType, facilityId, fromUtc, toUtc)
            .OrderByDescending(al => al.OccurredAt)
            .Take(maxExportRows)
            .ToListAsync(cancellationToken);

        var facIds = rows.Where(r => r.FacilityId.HasValue).Select(r => r.FacilityId!.Value).Distinct().ToList();
        var facNames = facIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Facilities.AsNoTracking()
                .Where(f => facIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id, f => f.Name, cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("OccurredAtUtc,ActorEmail,ActionType,EntityType,EntityId,Facility,CorrelationId,IpAddress");
        foreach (var al in rows)
        {
            var facName = al.FacilityId.HasValue ? facNames.GetValueOrDefault(al.FacilityId.Value) : null;
            sb.AppendLine(string.Join(',',
                al.OccurredAt.ToString("O"),
                CodeAndConcurrencyHelper.EscapeCsv(al.UserEmail ?? "system"),
                CodeAndConcurrencyHelper.EscapeCsv(al.ActionType),
                CodeAndConcurrencyHelper.EscapeCsv(al.EntityType),
                CodeAndConcurrencyHelper.EscapeCsv(al.EntityId),
                CodeAndConcurrencyHelper.EscapeCsv(facName),
                CodeAndConcurrencyHelper.EscapeCsv(al.CorrelationId),
                CodeAndConcurrencyHelper.EscapeCsv(al.IpAddress)));
        }

        await _audit.LogAsync("AuditLog.Exported", nameof(AuditLog), "csv",
            facilityId: facilityId,
            metadata: new { exportedRows = rows.Count, maxExportRows },
            cancellationToken: cancellationToken);

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv; charset=utf-8",
            $"riskops-audit-logs-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    private IQueryable<AuditLog> BuildFilteredQuery(
        string? search,
        string? entityType,
        string? actionType,
        Guid? facilityId,
        DateTime? fromUtc,
        DateTime? toUtc)
    {
        CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
        var query = _db.AuditLogs.AsNoTracking()
            .Where(al => al.OrganizationId == _currentUser.OrganizationId);

        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(al => al.EntityType == entityType);

        if (!string.IsNullOrWhiteSpace(actionType))
        {
            var actionTerm = actionType.Trim().ToLower();
            query = query.Where(al => al.ActionType.ToLower().Contains(actionTerm));
        }

        if (facilityId.HasValue)
            query = query.Where(al => al.FacilityId == facilityId.Value);

        if (fromUtc.HasValue)
            query = query.Where(al => al.OccurredAt >= fromUtc.Value);

        if (toUtc.HasValue)
            query = query.Where(al => al.OccurredAt <= toUtc.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(al =>
                al.ActionType.ToLower().Contains(term) ||
                al.EntityType.ToLower().Contains(term) ||
                (al.UserEmail != null && al.UserEmail.ToLower().Contains(term)) ||
                al.EntityId.ToLower().Contains(term));
        }

        return query;
    }
}

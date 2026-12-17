using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Enums;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/audit-logs")]
[Authorize(Roles = RoleNames.Administrator)]
public sealed class AuditLogsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public AuditLogsController(RiskOpsDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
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
        RiskOps.Application.Services.CodeAndConcurrencyHelper.ValidateDateRange(fromUtc, toUtc);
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

        if (!string.IsNullOrWhiteSpace(pageQuery.Search))
        {
            var term = pageQuery.Search.Trim().ToLower();
            query = query.Where(al =>
                al.ActionType.ToLower().Contains(term) ||
                al.EntityType.ToLower().Contains(term) ||
                (al.UserEmail != null && al.UserEmail.ToLower().Contains(term)) ||
                al.EntityId.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(al => al.OccurredAt)
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .ToListAsync(cancellationToken);

        var facIds = rows.Where(r => r.FacilityId.HasValue).Select(r => r.FacilityId!.Value).Distinct().ToList();
        var facNames = await _db.Facilities.AsNoTracking()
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
}

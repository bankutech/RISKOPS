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
[Route("api/v1/facilities")]
[Authorize]
public sealed class FacilitiesController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;

    public FacilitiesController(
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

    [HttpGet("options")]
    public async Task<ActionResult<IReadOnlyList<FacilityOptionDto>>> GetOptions(CancellationToken cancellationToken)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        var query = _db.Facilities.AsNoTracking();
        if (restricted is not null) query = query.Where(f => restricted.Contains(f.Id));

        var items = await query.OrderBy(f => f.Name)
            .Select(f => new FacilityOptionDto(f.Id, f.Code, f.Name, f.Type, f.Status))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<FacilityDto>>> GetFacilities(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] FacilityType? type,
        [FromQuery] FacilityStatus? status,
        CancellationToken cancellationToken)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        var query = _db.Facilities.AsNoTracking();

        if (restricted is not null)
            query = query.Where(f => restricted.Contains(f.Id));

        if (type.HasValue) query = query.Where(f => f.Type == type.Value);
        if (status.HasValue) query = query.Where(f => f.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(pageQuery.Search))
        {
            var term = pageQuery.Search.Trim().ToLower();
            query = query.Where(f =>
                f.Name.ToLower().Contains(term) ||
                f.Code.ToLower().Contains(term) ||
                f.City.ToLower().Contains(term) ||
                f.Country.ToLower().Contains(term));
        }

        query = (pageQuery.SortBy?.ToLowerInvariant(), pageQuery.IsDescending) switch
        {
            ("name", true) => query.OrderByDescending(f => f.Name),
            ("name", false) => query.OrderBy(f => f.Name),
            ("city", true) => query.OrderByDescending(f => f.City),
            ("city", false) => query.OrderBy(f => f.City),
            ("status", true) => query.OrderByDescending(f => f.Status),
            ("status", false) => query.OrderBy(f => f.Status),
            ("area", true) => query.OrderByDescending(f => f.FloorAreaSqMeters),
            ("area", false) => query.OrderBy(f => f.FloorAreaSqMeters),
            ("code", true) => query.OrderByDescending(f => f.Code),
            _ => query.OrderBy(f => f.Code)
        };

        var total = await query.CountAsync(cancellationToken);
        var facilities = await query
            .Include(f => f.FacilityManagers)
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .ToListAsync(cancellationToken);

        var dtos = await MapFacilityDtosAsync(facilities, cancellationToken);
        return Ok(new PagedResult<FacilityDto>(dtos, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<FacilityDto>> GetFacility(Guid id, CancellationToken cancellationToken)
    {
        await _facilityAccess.EnsureFacilityAccessAsync(id, cancellationToken);
        var facility = await _db.Facilities.AsNoTracking()
            .Include(f => f.FacilityManagers)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new NotFoundException("Facility", id);

        var dtos = await MapFacilityDtosAsync([facility], cancellationToken);
        return Ok(dtos[0]);
    }

    [HttpGet("{id:guid}/overview")]
    public async Task<ActionResult<FacilityOverviewDto>> GetFacilityOverview(Guid id, CancellationToken cancellationToken)
    {
        await _facilityAccess.EnsureFacilityAccessAsync(id, cancellationToken);
        var facility = await _db.Facilities.AsNoTracking()
            .Include(f => f.FacilityManagers)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new NotFoundException("Facility", id);

        var dto = (await MapFacilityDtosAsync([facility], cancellationToken))[0];

        var assetsByCategory = await _db.Assets.AsNoTracking()
            .Where(a => a.FacilityId == id)
            .GroupBy(a => a.Category)
            .Select(g => new { Category = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var findingsByLevel = await _db.RiskFindings.AsNoTracking()
            .Where(r => r.FacilityId == id && r.Status != RiskFindingStatus.Closed)
            .GroupBy(r => r.CurrentLevel)
            .Select(g => new { Level = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var isAdmin = _currentUser.IsInRole(RoleNames.Administrator);
        var activity = await _db.AuditLogs.AsNoTracking()
            .Where(al => al.OrganizationId == _currentUser.OrganizationId && al.FacilityId == id)
            .OrderByDescending(al => al.OccurredAt)
            .Take(15)
            .Select(al => new AuditLogDto(
                al.Id, al.OrganizationId, al.FacilityId, facility.Name,
                al.UserId, al.UserEmail, al.ActionType, al.EntityType, al.EntityId,
                isAdmin ? al.PreviousValueJson : null,
                isAdmin ? al.NewValueJson : null,
                isAdmin ? al.MetadataJson : null,
                isAdmin ? al.CorrelationId : null,
                isAdmin ? al.IpAddress : null,
                al.OccurredAt))
            .ToListAsync(cancellationToken);

        return Ok(new FacilityOverviewDto(
            dto,
            assetsByCategory.Select(x => new CategoryCountDto(x.Category.ToString(), x.Count)).OrderByDescending(x => x.Count).ToList(),
            Enum.GetValues<RiskLevel>().Select(lvl => new RiskLevelCountDto(lvl, findingsByLevel.FirstOrDefault(x => x.Level == lvl)?.Count ?? 0)).ToList(),
            activity));
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<FacilityDto>> CreateFacility(
        [FromBody] CreateFacilityRequest request,
        [FromServices] IValidator<CreateFacilityRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var facility = new Facility
        {
            OrganizationId = _currentUser.OrganizationId,
            Code = string.Empty,
            Name = request.Name.Trim(),
            Type = request.Type,
            Status = request.Status,
            AddressLine = request.AddressLine.Trim(),
            City = request.City.Trim(),
            StateProvince = request.StateProvince.Trim(),
            Country = request.Country.Trim(),
            PostalCode = request.PostalCode.Trim(),
            FloorAreaSqMeters = request.FloorAreaSqMeters,
            YearBuilt = request.YearBuilt,
            OccupantCount = request.OccupantCount,
            PrimaryOperations = request.PrimaryOperations?.Trim(),
            Notes = request.Notes?.Trim()
        };

        if (request.ManagerUserIds is { Count: > 0 })
        {
            var desired = request.ManagerUserIds.Distinct().ToList();
            var existing = await _userDirectory.GetExistingActiveUserIdsAsync(desired, _currentUser.OrganizationId, cancellationToken);
            var missing = desired.FirstOrDefault(uid => !existing.Contains(uid));
            if (missing != Guid.Empty)
                throw new ValidationDomainException($"Assigned manager '{missing}' was not found in your organization.");

            foreach (var uid in desired)
            {
                facility.FacilityManagers.Add(new FacilityManager
                {
                    OrganizationId = _currentUser.OrganizationId,
                    UserId = uid,
                    AssignedAt = DateTime.UtcNow
                });
            }
        }

        _db.Facilities.Add(facility);
        await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
            _db,
            ct => CodeAndConcurrencyHelper.NextFacilityCodeAsync(_db, _currentUser.OrganizationId, ct),
            nextCode => facility.Code = nextCode,
            cancellationToken);

        await _audit.LogAsync("Facility.Created", nameof(Facility), facility.Id.ToString(),
            facilityId: facility.Id,
            newValue: new { facility.Code, facility.Name, facility.Type, facility.Status, facility.City, facility.Country },
            cancellationToken: cancellationToken);

        var dto = (await MapFacilityDtosAsync([facility], cancellationToken))[0];
        return CreatedAtAction(nameof(GetFacility), new { id = facility.Id }, dto);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<FacilityDto>> UpdateFacility(
        Guid id,
        [FromBody] UpdateFacilityRequest request,
        [FromServices] IValidator<UpdateFacilityRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var facility = await _db.Facilities
            .Include(f => f.FacilityManagers)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new NotFoundException("Facility", id);

        CodeAndConcurrencyHelper.EnsureRowVersionMatches(facility.RowVersion, request.RowVersion);

        var previous = new { facility.Name, facility.Type, facility.Status, facility.City, facility.Country, facility.FloorAreaSqMeters };

        facility.Name = request.Name.Trim();
        facility.Type = request.Type;
        facility.Status = request.Status;
        facility.AddressLine = request.AddressLine.Trim();
        facility.City = request.City.Trim();
        facility.StateProvince = request.StateProvince.Trim();
        facility.Country = request.Country.Trim();
        facility.PostalCode = request.PostalCode.Trim();
        facility.FloorAreaSqMeters = request.FloorAreaSqMeters;
        facility.YearBuilt = request.YearBuilt;
        facility.OccupantCount = request.OccupantCount;
        facility.PrimaryOperations = request.PrimaryOperations?.Trim();
        facility.Notes = request.Notes?.Trim();

        if (request.ManagerUserIds is not null)
        {
            var desired = request.ManagerUserIds.Distinct().ToList();
            var existing = await _userDirectory.GetExistingActiveUserIdsAsync(desired, _currentUser.OrganizationId, cancellationToken);
            var missing = desired.FirstOrDefault(uid => !existing.Contains(uid));
            if (missing != Guid.Empty)
                throw new ValidationDomainException($"Assigned manager '{missing}' was not found in your organization.");

            _db.FacilityManagers.RemoveRange(facility.FacilityManagers);
            foreach (var uid in desired)
            {
                _db.FacilityManagers.Add(new FacilityManager
                {
                    OrganizationId = _currentUser.OrganizationId,
                    FacilityId = facility.Id,
                    UserId = uid,
                    AssignedAt = DateTime.UtcNow
                });
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("Facility.Updated", nameof(Facility), facility.Id.ToString(),
            facilityId: facility.Id,
            previousValue: previous,
            newValue: new { facility.Name, facility.Type, facility.Status, facility.City, facility.Country, facility.FloorAreaSqMeters },
            cancellationToken: cancellationToken);

        var updated = await _db.Facilities.AsNoTracking()
            .Include(f => f.FacilityManagers)
            .FirstAsync(f => f.Id == id, cancellationToken);
        var dto = (await MapFacilityDtosAsync([updated], cancellationToken))[0];
        return Ok(dto);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> DeleteFacility(Guid id, CancellationToken cancellationToken)
    {
        var facility = await _db.Facilities.FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new NotFoundException("Facility", id);

        var hasChildren =
            await _db.Assets.AnyAsync(a => a.FacilityId == id, cancellationToken) ||
            await _db.Inspections.AnyAsync(i => i.FacilityId == id, cancellationToken) ||
            await _db.RiskFindings.AnyAsync(r => r.FacilityId == id, cancellationToken);

        if (hasChildren)
        {
            throw new ConflictException(
                "Cannot delete a facility with linked assets, inspections, or risk findings. Set its status to Inactive instead.",
                "facility_has_dependencies");
        }

        _db.Facilities.Remove(facility);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException(
                "Cannot delete a facility because dependent records were concurrently linked. Set its status to Inactive instead.",
                "facility_has_dependencies");
        }

        await _audit.LogAsync("Facility.Deleted", nameof(Facility), id.ToString(),
            previousValue: new { facility.Code, facility.Name }, cancellationToken: cancellationToken);
        return NoContent();
    }

    private async Task<List<FacilityDto>> MapFacilityDtosAsync(List<Facility> facilities, CancellationToken ct)
    {
        if (facilities.Count == 0) return [];
        var facIds = facilities.Select(f => f.Id).ToList();
        var now = DateTime.UtcNow;

        var assetCounts = await _db.Assets.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId))
            .GroupBy(a => a.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var inspectionCounts = await _db.Inspections.AsNoTracking()
            .Where(i => facIds.Contains(i.FacilityId))
            .GroupBy(i => i.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var openFindingCounts = await _db.RiskFindings.AsNoTracking()
            .Where(r => facIds.Contains(r.FacilityId) &&
                        (r.Status == RiskFindingStatus.Open || r.Status == RiskFindingStatus.InRemediation))
            .GroupBy(r => r.FacilityId)
            .Select(g => new
            {
                g.Key,
                OpenCount = g.Count(),
                CriticalCount = g.Count(r => r.CurrentLevel == RiskLevel.Critical)
            })
            .ToDictionaryAsync(x => x.Key, ct);

        var overdueActionCounts = await _db.CorrectiveActions.AsNoTracking()
            .Where(a => facIds.Contains(a.FacilityId) &&
                        a.Status != CorrectiveActionStatus.Completed &&
                        a.Status != CorrectiveActionStatus.Cancelled &&
                        a.DueDate < now)
            .GroupBy(a => a.FacilityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var mgrUserIds = facilities.SelectMany(f => f.FacilityManagers).Select(fm => fm.UserId).Distinct();
        var userMap = await _userDirectory.GetUsersByIdsAsync(mgrUserIds, ct);

        return facilities.Select(f =>
        {
            var fc = openFindingCounts.GetValueOrDefault(f.Id);
            return new FacilityDto(
                f.Id, f.Code, f.Name, f.Type, f.Status,
                f.AddressLine, f.City, f.StateProvince, f.Country, f.PostalCode,
                f.FloorAreaSqMeters, f.YearBuilt, f.OccupantCount, f.PrimaryOperations, f.Notes,
                assetCounts.GetValueOrDefault(f.Id),
                fc?.OpenCount ?? 0,
                fc?.CriticalCount ?? 0,
                overdueActionCounts.GetValueOrDefault(f.Id),
                inspectionCounts.GetValueOrDefault(f.Id),
                f.FacilityManagers.Select(fm =>
                {
                    var u = userMap.GetValueOrDefault(fm.UserId);
                    return new FacilityManagerSummaryDto(fm.UserId, u?.FullName ?? "Unknown", u?.Email ?? string.Empty, fm.AssignedAt);
                }).OrderBy(m => m.FullName).ToList(),
                CodeAndConcurrencyHelper.EncodeRowVersion(f.RowVersion),
                f.CreatedAt,
                f.UpdatedAt);
        }).ToList();
    }
}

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
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/assets")]
[Authorize]
public sealed class AssetsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;

    public AssetsController(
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
    public async Task<ActionResult<PagedResult<AssetDto>>> GetAssets(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] Guid? facilityId,
        [FromQuery] AssetCategory? category,
        [FromQuery] AssetStatus? status,
        [FromQuery] AssetCriticality? criticality,
        CancellationToken cancellationToken)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        var query = _db.Assets.AsNoTracking().Include(a => a.Facility).AsQueryable();

        if (facilityId.HasValue)
        {
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);
            query = query.Where(a => a.FacilityId == facilityId.Value);
        }
        else if (restricted is not null)
        {
            query = query.Where(a => restricted.Contains(a.FacilityId));
        }

        if (category.HasValue) query = query.Where(a => a.Category == category.Value);
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (criticality.HasValue) query = query.Where(a => a.Criticality == criticality.Value);

        if (!string.IsNullOrWhiteSpace(pageQuery.Search))
        {
            var term = pageQuery.Search.Trim().ToLower();
            query = query.Where(a =>
                a.Name.ToLower().Contains(term) ||
                a.AssetTag.ToLower().Contains(term) ||
                (a.Manufacturer != null && a.Manufacturer.ToLower().Contains(term)) ||
                (a.LocationWithinFacility != null && a.LocationWithinFacility.ToLower().Contains(term)) ||
                a.Facility.Name.ToLower().Contains(term));
        }

        query = (pageQuery.SortBy?.ToLowerInvariant(), pageQuery.IsDescending) switch
        {
            ("name", true) => query.OrderByDescending(a => a.Name),
            ("name", false) => query.OrderBy(a => a.Name),
            ("category", true) => query.OrderByDescending(a => a.Category),
            ("category", false) => query.OrderBy(a => a.Category),
            ("status", true) => query.OrderByDescending(a => a.Status),
            ("status", false) => query.OrderBy(a => a.Status),
            ("criticality", true) => query.OrderByDescending(a => a.Criticality),
            ("criticality", false) => query.OrderBy(a => a.Criticality),
            ("facility", true) => query.OrderByDescending(a => a.Facility.Name),
            ("facility", false) => query.OrderBy(a => a.Facility.Name),
            ("assettag", true) => query.OrderByDescending(a => a.AssetTag),
            _ => query.OrderBy(a => a.AssetTag)
        };

        var total = await query.CountAsync(cancellationToken);
        var assets = await query
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .ToListAsync(cancellationToken);

        var assetIds = assets.Select(a => a.Id).ToList();
        var openFindings = assetIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.RiskFindings.AsNoTracking()
                .Where(r => r.AssetId != null && assetIds.Contains(r.AssetId.Value) &&
                            (r.Status == RiskFindingStatus.Open || r.Status == RiskFindingStatus.InRemediation))
                .GroupBy(r => r.AssetId!.Value)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var items = assets.Select(a => MapAssetDto(a, openFindings.GetValueOrDefault(a.Id))).ToList();
        return Ok(new PagedResult<AssetDto>(items, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AssetDetailDto>> GetAsset(Guid id, CancellationToken cancellationToken)
    {
        var asset = await _db.Assets.AsNoTracking()
            .Include(a => a.Facility)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("Asset", id);

        await _facilityAccess.EnsureFacilityAccessAsync(asset.FacilityId, cancellationToken);

        var maintenance = await _db.AssetMaintenanceRecords.AsNoTracking()
            .Where(m => m.AssetId == id)
            .OrderByDescending(m => m.PerformedAt)
            .ToListAsync(cancellationToken);

        var inspLinks = await _db.InspectionAssets.AsNoTracking()
            .Where(ia => ia.AssetId == id)
            .Select(ia => ia.Inspection)
            .OrderByDescending(i => i.ScheduledDate)
            .Select(i => new
            {
                i.Id, i.InspectionNumber, i.FacilityId,
                FacilityCode = i.Facility.Code, FacilityName = i.Facility.Name,
                i.Title, i.Type, i.Status, i.LeadInspectorId, i.ReviewedById,
                i.ScheduledDate, i.StartedAt, i.SubmittedAt, i.ApprovedAt,
                ItemCount = i.Items.Count,
                FailedItemCount = i.Items.Count(ii => ii.Response == InspectionItemResponse.Fail),
                FindingsCount = i.RiskFindings.Count
            })
            .ToListAsync(cancellationToken);

        var findings = await _db.RiskFindings.AsNoTracking()
            .Where(r => r.AssetId == id)
            .OrderByDescending(r => r.CurrentScore)
            .Select(r => new
            {
                r.Id, r.FindingCode, r.FacilityId,
                FacilityCode = r.Facility.Code, FacilityName = r.Facility.Name,
                r.AssetId, r.InspectionId,
                InspectionNumber = r.Inspection != null ? r.Inspection.InspectionNumber : null,
                r.Title, r.Category, r.Status,
                r.CurrentLikelihood, r.CurrentSeverity, r.CurrentScore, r.CurrentLevel,
                OpenActionsCount = r.CorrectiveActions.Count(a => a.Status != CorrectiveActionStatus.Completed && a.Status != CorrectiveActionStatus.Cancelled),
                r.IdentifiedAt, r.LastAssessedAt
            })
            .ToListAsync(cancellationToken);

        var userIds = maintenance.Select(m => m.PerformedByUserId)
            .Concat(inspLinks.Select(i => i.LeadInspectorId))
            .Concat(inspLinks.Where(i => i.ReviewedById.HasValue).Select(i => i.ReviewedById!.Value));
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, cancellationToken);

        var maintenanceDtos = maintenance.Select(m => new AssetMaintenanceRecordDto(
            m.Id, m.AssetId, m.PerformedByUserId,
            users.GetValueOrDefault(m.PerformedByUserId)?.FullName ?? "Unknown",
            m.PerformedAt, m.MaintenanceType, m.Summary, m.Outcome, m.NextDueAt, m.WorkOrderReference, m.CreatedAt)).ToList();

        var inspectionDtos = inspLinks.Select(i => new InspectionSummaryDto(
            i.Id, i.InspectionNumber, i.FacilityId, i.FacilityCode, i.FacilityName,
            i.Title, i.Type, i.Status, i.LeadInspectorId,
            users.GetValueOrDefault(i.LeadInspectorId)?.FullName ?? "Unknown",
            i.ReviewedById, i.ReviewedById.HasValue ? users.GetValueOrDefault(i.ReviewedById.Value)?.FullName : null,
            i.ScheduledDate, i.StartedAt, i.SubmittedAt, i.ApprovedAt,
            1, i.ItemCount, i.FailedItemCount, i.FindingsCount)).ToList();

        var findingDtos = findings.Select(r => new RiskFindingSummaryDto(
            r.Id, r.FindingCode, r.FacilityId, r.FacilityCode, r.FacilityName,
            r.AssetId, asset.AssetTag, asset.Name, r.InspectionId, r.InspectionNumber,
            r.Title, r.Category, r.Status, r.CurrentLikelihood, r.CurrentSeverity, r.CurrentScore, r.CurrentLevel,
            r.OpenActionsCount, r.IdentifiedAt, r.LastAssessedAt)).ToList();

        return Ok(new AssetDetailDto(
            MapAssetDto(asset, findings.Count(r => r.Status is RiskFindingStatus.Open or RiskFindingStatus.InRemediation)),
            maintenanceDtos,
            inspectionDtos,
            findingDtos));
    }

    [HttpPost]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<AssetDto>> CreateAsset(
        [FromBody] CreateAssetRequest request,
        [FromServices] IValidator<CreateAssetRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        await _facilityAccess.EnsureFacilityAccessAsync(request.FacilityId, cancellationToken);

        var idempotencyKey = CodeAndConcurrencyHelper.ValidateIdempotencyKey(
            Request.Headers[CodeAndConcurrencyHelper.IdempotencyHeaderName].FirstOrDefault());
        var cached = await CodeAndConcurrencyHelper.FindIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/assets", idempotencyKey, cancellationToken);
        if (cached is not null)
        {
            Response.Headers["X-Idempotent-Replay"] = "true";
            return new ContentResult { StatusCode = StatusCodes.Status201Created, Content = cached, ContentType = "application/json" };
        }

        var facility = await _db.Facilities.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == request.FacilityId, cancellationToken)
            ?? throw new NotFoundException("Facility", request.FacilityId);

        var asset = new Asset
        {
            OrganizationId = _currentUser.OrganizationId,
            FacilityId = request.FacilityId,
            AssetTag = string.Empty,
            Name = request.Name.Trim(),
            Category = request.Category,
            Status = request.Status,
            Criticality = request.Criticality,
            Manufacturer = request.Manufacturer?.Trim(),
            Model = request.Model?.Trim(),
            SerialNumber = request.SerialNumber?.Trim(),
            LocationWithinFacility = request.LocationWithinFacility?.Trim(),
            InstalledAt = request.InstalledAt?.ToUniversalTime(),
            NextMaintenanceAt = request.NextMaintenanceAt?.ToUniversalTime(),
            TechnicalNotes = request.TechnicalNotes?.Trim()
        };

        _db.Assets.Add(asset);
        await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
            _db,
            ct => CodeAndConcurrencyHelper.NextAssetTagAsync(_db, _currentUser.OrganizationId, ct),
            nextTag => asset.AssetTag = nextTag,
            cancellationToken);

        await _audit.LogAsync("Asset.Created", nameof(Asset), asset.Id.ToString(),
            facilityId: asset.FacilityId,
            newValue: new { asset.AssetTag, asset.Name, asset.Category, asset.Status, asset.Criticality },
            cancellationToken: cancellationToken);

        asset.Facility = facility;
        var dto = MapAssetDto(asset, 0);
        await CodeAndConcurrencyHelper.StoreIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/assets", idempotencyKey,
            StatusCodes.Status201Created, dto, cancellationToken);

        return CreatedAtAction(nameof(GetAsset), new { id = asset.Id }, dto);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<AssetDto>> UpdateAsset(
        Guid id,
        [FromBody] UpdateAssetRequest request,
        [FromServices] IValidator<UpdateAssetRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var asset = await _db.Assets.Include(a => a.Facility)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("Asset", id);

        await _facilityAccess.EnsureFacilityAccessAsync(asset.FacilityId, cancellationToken);
        CodeAndConcurrencyHelper.EnsureRowVersionMatches(asset.RowVersion, request.RowVersion);

        var previous = new { asset.Name, asset.Category, asset.Status, asset.Criticality, asset.LocationWithinFacility };

        asset.Name = request.Name.Trim();
        asset.Category = request.Category;
        asset.Status = request.Status;
        asset.Criticality = request.Criticality;
        asset.Manufacturer = request.Manufacturer?.Trim();
        asset.Model = request.Model?.Trim();
        asset.SerialNumber = request.SerialNumber?.Trim();
        asset.LocationWithinFacility = request.LocationWithinFacility?.Trim();
        asset.InstalledAt = request.InstalledAt?.ToUniversalTime();
        asset.NextMaintenanceAt = request.NextMaintenanceAt?.ToUniversalTime();
        asset.TechnicalNotes = request.TechnicalNotes?.Trim();

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("Asset.Updated", nameof(Asset), asset.Id.ToString(),
            facilityId: asset.FacilityId, previousValue: previous,
            newValue: new { asset.Name, asset.Category, asset.Status, asset.Criticality, asset.LocationWithinFacility },
            cancellationToken: cancellationToken);

        var openCount = await _db.RiskFindings.CountAsync(
            r => r.AssetId == id && (r.Status == RiskFindingStatus.Open || r.Status == RiskFindingStatus.InRemediation),
            cancellationToken);
        return Ok(MapAssetDto(asset, openCount));
    }

    [HttpPost("{id:guid}/maintenance")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager},{RoleNames.MaintenanceEngineer}")]
    public async Task<ActionResult<AssetMaintenanceRecordDto>> AddMaintenanceRecord(
        Guid id,
        [FromBody] CreateMaintenanceRecordRequest request,
        [FromServices] IValidator<CreateMaintenanceRecordRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("Asset", id);
        await _facilityAccess.EnsureFacilityAccessAsync(asset.FacilityId, cancellationToken);

        var record = new AssetMaintenanceRecord
        {
            OrganizationId = _currentUser.OrganizationId,
            AssetId = id,
            PerformedByUserId = _currentUser.UserId,
            PerformedAt = request.PerformedAt.ToUniversalTime(),
            MaintenanceType = request.MaintenanceType.Trim(),
            Summary = request.Summary.Trim(),
            Outcome = request.Outcome,
            NextDueAt = request.NextDueAt?.ToUniversalTime(),
            WorkOrderReference = request.WorkOrderReference?.Trim()
        };

        if (asset.LastMaintenanceAt is null || record.PerformedAt >= asset.LastMaintenanceAt)
            asset.LastMaintenanceAt = record.PerformedAt;
        if (record.NextDueAt.HasValue)
            asset.NextMaintenanceAt = record.NextDueAt;

        _db.AssetMaintenanceRecords.Add(record);
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("Asset.MaintenanceRecorded", nameof(AssetMaintenanceRecord), record.Id.ToString(),
            facilityId: asset.FacilityId,
            newValue: new { asset.AssetTag, record.MaintenanceType, record.Outcome, record.PerformedAt },
            cancellationToken: cancellationToken);

        return Ok(new AssetMaintenanceRecordDto(
            record.Id, record.AssetId, record.PerformedByUserId, _currentUser.FullName ?? _currentUser.Email ?? "User",
            record.PerformedAt, record.MaintenanceType, record.Summary, record.Outcome, record.NextDueAt,
            record.WorkOrderReference, record.CreatedAt));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.FacilityManager}")]
    public async Task<IActionResult> DeleteAsset(Guid id, CancellationToken cancellationToken)
    {
        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("Asset", id);
        await _facilityAccess.EnsureFacilityAccessAsync(asset.FacilityId, cancellationToken);

        var linked = await _db.RiskFindings.AnyAsync(r => r.AssetId == id, cancellationToken) ||
                     await _db.InspectionAssets.AnyAsync(ia => ia.AssetId == id, cancellationToken);
        if (linked)
        {
            throw new ConflictException(
                "Cannot delete an asset linked to inspections or risk findings. Mark it Decommissioned instead.",
                "asset_has_dependencies");
        }

        _db.Assets.Remove(asset);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException(
                "Cannot delete an asset because dependent records were concurrently linked. Mark it Decommissioned instead.",
                "asset_has_dependencies");
        }

        await _audit.LogAsync("Asset.Deleted", nameof(Asset), id.ToString(),
            facilityId: asset.FacilityId, previousValue: new { asset.AssetTag, asset.Name }, cancellationToken: cancellationToken);
        return NoContent();
    }

    private static AssetDto MapAssetDto(Asset a, int openFindingsCount) => new(
        a.Id, a.FacilityId, a.Facility.Code, a.Facility.Name,
        a.AssetTag, a.Name, a.Category, a.Status, a.Criticality,
        a.Manufacturer, a.Model, a.SerialNumber, a.LocationWithinFacility,
        a.InstalledAt, a.LastMaintenanceAt, a.NextMaintenanceAt, a.TechnicalNotes,
        openFindingsCount, CodeAndConcurrencyHelper.EncodeRowVersion(a.RowVersion), a.CreatedAt, a.UpdatedAt);
}

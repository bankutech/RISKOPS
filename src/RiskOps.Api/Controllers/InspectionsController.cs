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
[Route("api/v1/inspections")]
[Authorize]
public sealed class InspectionsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;

    public InspectionsController(
        RiskOpsDbContext db,
        ICurrentUserService currentUser,
        IFacilityAccessService facilityAccess,
        IUserDirectoryService userDirectory,
        IAuditService audit,
        INotificationService notifications)
    {
        _db = db;
        _currentUser = currentUser;
        _facilityAccess = facilityAccess;
        _userDirectory = userDirectory;
        _audit = audit;
        _notifications = notifications;
    }

    [HttpGet("templates")]
    public async Task<ActionResult<IReadOnlyList<InspectionTemplateDto>>> GetTemplates(
        [FromQuery] bool activeOnly = false,
        CancellationToken cancellationToken = default)
    {
        var query = _db.InspectionTemplates.AsNoTracking().Include(t => t.Items).AsQueryable();
        if (activeOnly) query = query.Where(t => t.IsActive);

        var templates = await query.OrderBy(t => t.Name).ToListAsync(cancellationToken);
        var templateIds = templates.Select(t => t.Id).ToList();
        var usageCounts = templateIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.Inspections.AsNoTracking()
                .Where(i => i.TemplateId.HasValue && templateIds.Contains(i.TemplateId.Value))
                .GroupBy(i => i.TemplateId!.Value)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return Ok(templates.Select(MapTemplateDto).ToList());

        InspectionTemplateDto MapTemplateDto(InspectionTemplate t) => new(
            t.Id, t.Name, t.InspectionType, t.Description, t.IsActive,
            usageCounts.GetValueOrDefault(t.Id),
            t.Items.OrderBy(ii => ii.SortOrder).Select(ii => new InspectionTemplateItemDto(ii.Id, ii.Category, ii.Prompt, ii.SortOrder)).ToList(),
            t.CreatedAt, t.UpdatedAt, CodeAndConcurrencyHelper.EncodeRowVersion(t.RowVersion));
    }

    [HttpPost("templates")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionTemplateDto>> CreateTemplate(
        [FromBody] UpsertInspectionTemplateRequest request,
        [FromServices] IValidator<UpsertInspectionTemplateRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var trimmedName = request.Name.Trim();
        if (await _db.InspectionTemplates.AnyAsync(t => t.Name == trimmedName, cancellationToken))
            throw new ConflictException($"An inspection template named '{trimmedName}' already exists.", "duplicate_template_name");

        var template = new InspectionTemplate
        {
            OrganizationId = _currentUser.OrganizationId,
            Name = trimmedName,
            InspectionType = request.InspectionType,
            Description = request.Description?.Trim(),
            IsActive = request.IsActive
        };

        for (var i = 0; i < request.Items.Count; i++)
        {
            var item = request.Items[i];
            template.Items.Add(new InspectionTemplateItem
            {
                OrganizationId = _currentUser.OrganizationId,
                Category = item.Category,
                Prompt = item.Prompt.Trim(),
                SortOrder = item.SortOrder > 0 ? item.SortOrder : i + 1
            });
        }

        _db.InspectionTemplates.Add(template);
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("InspectionTemplate.Created", nameof(InspectionTemplate), template.Id.ToString(),
            newValue: new { template.Name, template.InspectionType, itemCount = template.Items.Count },
            cancellationToken: cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new InspectionTemplateDto(
            template.Id, template.Name, template.InspectionType, template.Description, template.IsActive, 0,
            template.Items.OrderBy(ii => ii.SortOrder).Select(ii => new InspectionTemplateItemDto(ii.Id, ii.Category, ii.Prompt, ii.SortOrder)).ToList(),
            template.CreatedAt, template.UpdatedAt, CodeAndConcurrencyHelper.EncodeRowVersion(template.RowVersion)));
    }

    [HttpPut("templates/{templateId:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionTemplateDto>> UpdateTemplate(
        Guid templateId,
        [FromBody] UpsertInspectionTemplateRequest request,
        [FromServices] IValidator<UpsertInspectionTemplateRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var template = await _db.InspectionTemplates.Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.Id == templateId, cancellationToken)
            ?? throw new NotFoundException("InspectionTemplate", templateId);

        if (!string.IsNullOrWhiteSpace(request.RowVersion))
            CodeAndConcurrencyHelper.EnsureRowVersionMatches(template.RowVersion, request.RowVersion);

        var trimmedName = request.Name.Trim();
        if (await _db.InspectionTemplates.AnyAsync(t => t.Id != templateId && t.Name == trimmedName, cancellationToken))
            throw new ConflictException($"Another template named '{trimmedName}' already exists.", "duplicate_template_name");

        template.Name = trimmedName;
        template.InspectionType = request.InspectionType;
        template.Description = request.Description?.Trim();
        template.IsActive = request.IsActive;

        _db.InspectionTemplateItems.RemoveRange(template.Items);
        var newItems = new List<InspectionTemplateItem>();
        for (var i = 0; i < request.Items.Count; i++)
        {
            var item = request.Items[i];
            newItems.Add(new InspectionTemplateItem
            {
                OrganizationId = _currentUser.OrganizationId,
                TemplateId = template.Id,
                Category = item.Category,
                Prompt = item.Prompt.Trim(),
                SortOrder = item.SortOrder > 0 ? item.SortOrder : i + 1
            });
        }
        _db.InspectionTemplateItems.AddRange(newItems);
        await _db.SaveChangesAsync(cancellationToken);

        var usage = await _db.Inspections.CountAsync(i => i.TemplateId == template.Id, cancellationToken);
        await _audit.LogAsync("InspectionTemplate.Updated", nameof(InspectionTemplate), template.Id.ToString(),
            newValue: new { template.Name, template.InspectionType, template.IsActive, itemCount = newItems.Count },
            cancellationToken: cancellationToken);

        return Ok(new InspectionTemplateDto(
            template.Id, template.Name, template.InspectionType, template.Description, template.IsActive, usage,
            newItems.OrderBy(ii => ii.SortOrder).Select(ii => new InspectionTemplateItemDto(ii.Id, ii.Category, ii.Prompt, ii.SortOrder)).ToList(),
            template.CreatedAt, template.UpdatedAt, CodeAndConcurrencyHelper.EncodeRowVersion(template.RowVersion)));
    }

    [HttpDelete("templates/{templateId:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<IActionResult> DeleteTemplate(Guid templateId, CancellationToken cancellationToken)
    {
        var template = await _db.InspectionTemplates.FirstOrDefaultAsync(t => t.Id == templateId, cancellationToken)
            ?? throw new NotFoundException("InspectionTemplate", templateId);

        var inUse = await _db.Inspections.AnyAsync(i => i.TemplateId == templateId, cancellationToken);
        if (inUse)
        {
            template.IsActive = false;
            await _db.SaveChangesAsync(cancellationToken);
            await _audit.LogAsync("InspectionTemplate.Deactivated", nameof(InspectionTemplate), templateId.ToString(),
                metadata: new { reason = "Referenced by existing inspections" }, cancellationToken: cancellationToken);
            return NoContent();
        }

        _db.InspectionTemplates.Remove(template);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("InspectionTemplate.Deleted", nameof(InspectionTemplate), templateId.ToString(),
            previousValue: new { template.Name }, cancellationToken: cancellationToken);
        return NoContent();
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<InspectionSummaryDto>>> GetInspections(
        [FromQuery] PageQuery pageQuery,
        [FromQuery] Guid? facilityId,
        [FromQuery] InspectionStatus? status,
        [FromQuery] InspectionType? type,
        CancellationToken cancellationToken)
    {
        var restricted = await _facilityAccess.GetRestrictedFacilityIdsAsync(cancellationToken);
        var query = _db.Inspections.AsNoTracking().AsQueryable();

        if (facilityId.HasValue)
        {
            await _facilityAccess.EnsureFacilityAccessAsync(facilityId.Value, cancellationToken);
            query = query.Where(i => i.FacilityId == facilityId.Value);
        }
        else if (restricted is not null)
        {
            query = query.Where(i => restricted.Contains(i.FacilityId));
        }

        if (status.HasValue) query = query.Where(i => i.Status == status.Value);
        if (type.HasValue) query = query.Where(i => i.Type == type.Value);

        if (!string.IsNullOrWhiteSpace(pageQuery.Search))
        {
            var term = pageQuery.Search.Trim().ToLower();
            query = query.Where(i =>
                i.Title.ToLower().Contains(term) ||
                i.InspectionNumber.ToLower().Contains(term) ||
                i.Facility.Name.ToLower().Contains(term));
        }

        query = (pageQuery.SortBy?.ToLowerInvariant(), pageQuery.IsDescending) switch
        {
            ("title", true) => query.OrderByDescending(i => i.Title),
            ("title", false) => query.OrderBy(i => i.Title),
            ("status", true) => query.OrderByDescending(i => i.Status),
            ("status", false) => query.OrderBy(i => i.Status),
            ("number", true) => query.OrderByDescending(i => i.InspectionNumber),
            ("number", false) => query.OrderBy(i => i.InspectionNumber),
            ("scheduled", false) => query.OrderBy(i => i.ScheduledDate),
            _ => query.OrderByDescending(i => i.ScheduledDate)
        };

        var total = await query.CountAsync(cancellationToken);
        // Server-side projection computes counts in SQL instead of hydrating full child collections (avoids Cartesian blowup).
        var rows = await query
            .Skip((pageQuery.Page - 1) * pageQuery.PageSize)
            .Take(pageQuery.PageSize)
            .Select(i => new
            {
                i.Id,
                i.InspectionNumber,
                i.FacilityId,
                FacilityCode = i.Facility.Code,
                FacilityName = i.Facility.Name,
                i.Title,
                i.Type,
                i.Status,
                i.LeadInspectorId,
                i.ReviewedById,
                i.ScheduledDate,
                i.StartedAt,
                i.SubmittedAt,
                i.ApprovedAt,
                AssetCount = i.InspectionAssets.Count,
                ItemCount = i.Items.Count,
                FailedItemCount = i.Items.Count(ii => ii.Response == InspectionItemResponse.Fail),
                FindingsCount = i.RiskFindings.Count,
                i.RecurrenceIntervalDays,
                i.NextScheduledDate
            })
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(i => i.LeadInspectorId)
            .Concat(rows.Where(i => i.ReviewedById.HasValue).Select(i => i.ReviewedById!.Value));
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, cancellationToken);

        var items = rows.Select(i => new InspectionSummaryDto(
            i.Id, i.InspectionNumber, i.FacilityId, i.FacilityCode, i.FacilityName,
            i.Title, i.Type, i.Status, i.LeadInspectorId,
            users.GetValueOrDefault(i.LeadInspectorId)?.FullName ?? "Unknown",
            i.ReviewedById, i.ReviewedById.HasValue ? users.GetValueOrDefault(i.ReviewedById.Value)?.FullName : null,
            i.ScheduledDate, i.StartedAt, i.SubmittedAt, i.ApprovedAt,
            i.AssetCount, i.ItemCount, i.FailedItemCount, i.FindingsCount,
            i.RecurrenceIntervalDays, i.NextScheduledDate)).ToList();

        return Ok(new PagedResult<InspectionSummaryDto>(items, pageQuery.Page, pageQuery.PageSize, total));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<InspectionDetailDto>> GetInspection(Guid id, CancellationToken cancellationToken)
    {
        var dto = await LoadDetailAsync(id, cancellationToken);
        return Ok(dto);
    }

    [HttpPost]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> CreateInspection(
        [FromBody] CreateInspectionRequest request,
        [FromServices] IValidator<CreateInspectionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        await _facilityAccess.EnsureFacilityAccessAsync(request.FacilityId, cancellationToken);

        var idempotencyKey = CodeAndConcurrencyHelper.ValidateIdempotencyKey(
            Request.Headers[CodeAndConcurrencyHelper.IdempotencyHeaderName].FirstOrDefault());
        var cached = await CodeAndConcurrencyHelper.FindIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/inspections", idempotencyKey, cancellationToken);
        if (cached is not null)
        {
            Response.Headers["X-Idempotent-Replay"] = "true";
            return new ContentResult { StatusCode = StatusCodes.Status201Created, Content = cached, ContentType = "application/json" };
        }

        if (!await _db.Facilities.AnyAsync(f => f.Id == request.FacilityId, cancellationToken))
            throw new NotFoundException("Facility", request.FacilityId);

        var leadId = request.LeadInspectorId ?? _currentUser.UserId;
        if (!await _userDirectory.UserExistsInOrganizationAsync(leadId, _currentUser.OrganizationId, cancellationToken))
            throw new ValidationDomainException("Lead inspector not found in your organization.");

        var scheduledUtc = request.ScheduledDate.ToUniversalTime();
        DateTime? nextScheduledUtc = request.RecurrenceIntervalDays.HasValue
            ? CorrectiveActionWorkflow.CalculateNextScheduledDate(scheduledUtc, request.RecurrenceIntervalDays.Value)
            : null;

        var inspection = new Inspection
        {
            OrganizationId = _currentUser.OrganizationId,
            InspectionNumber = string.Empty,
            FacilityId = request.FacilityId,
            LeadInspectorId = leadId,
            Title = request.Title.Trim(),
            Type = request.Type,
            Status = InspectionStatus.Draft,
            ScheduledDate = scheduledUtc,
            ScopeSummary = request.ScopeSummary?.Trim(),
            TemplateId = request.TemplateId,
            RecurrenceIntervalDays = request.RecurrenceIntervalDays,
            NextScheduledDate = nextScheduledUtc
        };

        if (request.AssetIds is { Count: > 0 })
        {
            var distinct = request.AssetIds.Distinct().ToList();
            var validAssets = await _db.Assets.AsNoTracking()
                .Where(a => a.FacilityId == request.FacilityId && distinct.Contains(a.Id))
                .Select(a => a.Id)
                .ToListAsync(cancellationToken);

            if (validAssets.Count != distinct.Count)
                throw new ValidationDomainException("All selected assets must belong to the chosen facility.");

            foreach (var assetId in validAssets)
            {
                inspection.InspectionAssets.Add(new InspectionAsset
                {
                    OrganizationId = _currentUser.OrganizationId,
                    AssetId = assetId
                });
            }
        }

        if (request.TemplateId.HasValue)
        {
            var customTemplate = await _db.InspectionTemplates.AsNoTracking()
                .Include(t => t.Items)
                .FirstOrDefaultAsync(t => t.Id == request.TemplateId.Value && t.IsActive, cancellationToken)
                ?? throw new ValidationDomainException("Selected inspection template was not found or is inactive.");

            foreach (var item in customTemplate.Items.OrderBy(ii => ii.SortOrder))
            {
                inspection.Items.Add(new InspectionItem
                {
                    OrganizationId = _currentUser.OrganizationId,
                    Category = item.Category,
                    Prompt = item.Prompt,
                    Response = InspectionItemResponse.Pending,
                    SortOrder = item.SortOrder
                });
            }
        }
        else if (request.PopulateDefaultChecklist)
        {
            var template = DefaultChecklistTemplates.GetTemplate(request.Type);
            for (var i = 0; i < template.Count; i++)
            {
                inspection.Items.Add(new InspectionItem
                {
                    OrganizationId = _currentUser.OrganizationId,
                    Category = template[i].Category,
                    Prompt = template[i].Prompt,
                    Response = InspectionItemResponse.Pending,
                    SortOrder = i + 1
                });
            }
        }

        _db.Inspections.Add(inspection);
        await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
            _db,
            ct => CodeAndConcurrencyHelper.NextInspectionNumberAsync(_db, _currentUser.OrganizationId, request.ScheduledDate.Year, ct),
            nextNumber => inspection.InspectionNumber = nextNumber,
            cancellationToken);

        await _audit.LogAsync("Inspection.Created", nameof(Inspection), inspection.Id.ToString(),
            facilityId: inspection.FacilityId,
            newValue: new { inspection.InspectionNumber, inspection.Title, inspection.Type, inspection.Status, inspection.TemplateId, inspection.RecurrenceIntervalDays },
            cancellationToken: cancellationToken);

        if (leadId != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [leadId],
                NotificationType.InspectionAssigned, NotificationSeverity.Info,
                $"Inspection Assigned: {inspection.InspectionNumber}",
                $"You were assigned as lead inspector for '{inspection.Title}' scheduled {inspection.ScheduledDate:yyyy-MM-dd}.",
                $"/inspections/{inspection.Id}", _currentUser.UserId, cancellationToken);
        }

        var dto = await LoadDetailAsync(inspection.Id, cancellationToken);
        await CodeAndConcurrencyHelper.StoreIdempotentResponseAsync(
            _db, _currentUser.OrganizationId, _currentUser.UserId, "POST:/api/v1/inspections", idempotencyKey,
            StatusCodes.Status201Created, dto, cancellationToken);

        return CreatedAtAction(nameof(GetInspection), new { id = inspection.Id }, dto);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> UpdateInspection(
        Guid id,
        [FromBody] UpdateInspectionRequest request,
        [FromServices] IValidator<UpdateInspectionRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var inspection = await _db.Inspections
            .Include(i => i.InspectionAssets)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);

        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        if (!InspectionWorkflow.CanEditDetails(inspection.Status))
            throw new ConflictException($"Inspection in status '{inspection.Status}' cannot be edited.", "inspection_locked");

        CodeAndConcurrencyHelper.EnsureRowVersionMatches(inspection.RowVersion, request.RowVersion);

        if (!await _userDirectory.UserExistsInOrganizationAsync(request.LeadInspectorId, _currentUser.OrganizationId, cancellationToken))
            throw new ValidationDomainException("Lead inspector not found in your organization.");

        inspection.Title = request.Title.Trim();
        inspection.Type = request.Type;
        inspection.ScheduledDate = request.ScheduledDate.ToUniversalTime();
        inspection.LeadInspectorId = request.LeadInspectorId;
        inspection.ScopeSummary = request.ScopeSummary?.Trim();
        inspection.SummaryNotes = request.SummaryNotes?.Trim();
        inspection.RecurrenceIntervalDays = request.RecurrenceIntervalDays;
        inspection.NextScheduledDate = request.RecurrenceIntervalDays.HasValue
            ? CorrectiveActionWorkflow.CalculateNextScheduledDate(inspection.ScheduledDate, request.RecurrenceIntervalDays.Value)
            : null;

        if (request.AssetIds is not null)
        {
            var distinct = request.AssetIds.Distinct().ToList();
            var validAssets = await _db.Assets.AsNoTracking()
                .Where(a => a.FacilityId == inspection.FacilityId && distinct.Contains(a.Id))
                .Select(a => a.Id)
                .ToListAsync(cancellationToken);

            if (validAssets.Count != distinct.Count)
                throw new ValidationDomainException("All selected assets must belong to the inspection's facility.");

            _db.InspectionAssets.RemoveRange(inspection.InspectionAssets);
            foreach (var assetId in validAssets)
            {
                _db.InspectionAssets.Add(new InspectionAsset
                {
                    OrganizationId = _currentUser.OrganizationId,
                    InspectionId = inspection.Id,
                    AssetId = assetId
                });
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("Inspection.Updated", nameof(Inspection), inspection.Id.ToString(),
            facilityId: inspection.FacilityId, metadata: new { inspection.InspectionNumber }, cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/items")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionItemDto>> AddItem(
        Guid id,
        [FromBody] UpsertInspectionItemRequest request,
        [FromServices] IValidator<UpsertInspectionItemRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var inspection = await _db.Inspections.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);

        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        if (!InspectionWorkflow.CanEditDetails(inspection.Status))
            throw new ConflictException("Checklist items can only be modified while Draft or In Progress.");

        Asset? asset = null;
        if (request.AssetId.HasValue)
        {
            asset = await _db.Assets.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == request.AssetId.Value && a.FacilityId == inspection.FacilityId, cancellationToken)
                ?? throw new ValidationDomainException("Referenced asset does not belong to this inspection's facility.");
        }

        var item = new InspectionItem
        {
            OrganizationId = _currentUser.OrganizationId,
            InspectionId = id,
            AssetId = request.AssetId,
            Category = request.Category,
            Prompt = request.Prompt.Trim(),
            Response = request.Response,
            ObservationNotes = request.ObservationNotes?.Trim(),
            SortOrder = request.SortOrder
        };

        _db.InspectionItems.Add(item);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new InspectionItemDto(
            item.Id, item.InspectionId, item.AssetId, asset?.AssetTag, asset?.Name,
            item.Category, item.Prompt, item.Response, item.ObservationNotes, item.SortOrder));
    }

    [HttpPut("{id:guid}/items/{itemId:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionItemDto>> UpdateItem(
        Guid id,
        Guid itemId,
        [FromBody] UpsertInspectionItemRequest request,
        [FromServices] IValidator<UpsertInspectionItemRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var inspection = await _db.Inspections.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);

        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        if (!InspectionWorkflow.CanEditDetails(inspection.Status))
            throw new ConflictException("Checklist items can only be modified while Draft or In Progress.");

        var item = await _db.InspectionItems.FirstOrDefaultAsync(ii => ii.Id == itemId && ii.InspectionId == id, cancellationToken)
            ?? throw new NotFoundException("InspectionItem", itemId);

        Asset? asset = null;
        if (request.AssetId.HasValue)
        {
            asset = await _db.Assets.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == request.AssetId.Value && a.FacilityId == inspection.FacilityId, cancellationToken)
                ?? throw new ValidationDomainException("Referenced asset does not belong to this inspection's facility.");
        }

        item.AssetId = request.AssetId;
        item.Category = request.Category;
        item.Prompt = request.Prompt.Trim();
        item.Response = request.Response;
        item.ObservationNotes = request.ObservationNotes?.Trim();
        item.SortOrder = request.SortOrder;

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new InspectionItemDto(
            item.Id, item.InspectionId, item.AssetId, asset?.AssetTag, asset?.Name,
            item.Category, item.Prompt, item.Response, item.ObservationNotes, item.SortOrder));
    }

    [HttpDelete("{id:guid}/items/{itemId:guid}")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<IActionResult> DeleteItem(Guid id, Guid itemId, CancellationToken cancellationToken)
    {
        var inspection = await _db.Inspections.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);
        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);
        if (!InspectionWorkflow.CanEditDetails(inspection.Status))
            throw new ConflictException("Checklist items can only be deleted while Draft or In Progress.");

        var item = await _db.InspectionItems.FirstOrDefaultAsync(ii => ii.Id == itemId && ii.InspectionId == id, cancellationToken)
            ?? throw new NotFoundException("InspectionItem", itemId);

        if (await _db.RiskFindings.AnyAsync(r => r.InspectionItemId == itemId, cancellationToken))
            throw new ConflictException("Cannot remove a checklist item linked to a risk finding.");

        _db.InspectionItems.Remove(item);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/start")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> Start(Guid id, CancellationToken cancellationToken)
    {
        var inspection = await _db.Inspections.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);
        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        var prev = inspection.Status;
        InspectionWorkflow.EnsureTransition(prev, InspectionStatus.InProgress);
        inspection.Status = InspectionStatus.InProgress;
        inspection.StartedAt ??= DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("Inspection.Started", nameof(Inspection), id.ToString(),
            facilityId: inspection.FacilityId, previousValue: new { status = prev }, newValue: new { status = inspection.Status },
            cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/submit")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> Submit(
        Guid id,
        [FromBody] InspectionReviewRequest? request,
        CancellationToken cancellationToken)
    {
        var inspection = await _db.Inspections
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);
        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        var prev = inspection.Status;
        InspectionWorkflow.EnsureTransition(prev, InspectionStatus.Submitted);

        if (inspection.Items.Count == 0)
            throw new ValidationDomainException("Add at least one checklist item before submitting the inspection.");

        if (inspection.Items.Any(ii => ii.Response == InspectionItemResponse.Pending))
            throw new ValidationDomainException("Complete all pending checklist items before submitting the inspection.");

        inspection.Status = InspectionStatus.Submitted;
        inspection.SubmittedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(request?.ReviewNotes))
            inspection.SummaryNotes = request.ReviewNotes.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("Inspection.Submitted", nameof(Inspection), id.ToString(),
            facilityId: inspection.FacilityId, previousValue: new { status = prev }, newValue: new { status = inspection.Status },
            cancellationToken: cancellationToken);

        await _notifications.NotifyRoleMembersAsync(
            _currentUser.OrganizationId, [RoleNames.Administrator, RoleNames.RiskEngineer],
            NotificationType.InspectionSubmitted, NotificationSeverity.Info,
            $"Inspection Submitted: {inspection.InspectionNumber}",
            $"'{inspection.Title}' was submitted and is awaiting engineering review.",
            $"/inspections/{inspection.Id}", excludeUserId: _currentUser.UserId, createdByUserId: _currentUser.UserId, cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/begin-review")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> BeginReview(Guid id, CancellationToken cancellationToken)
    {
        var inspection = await _db.Inspections.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);
        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        var prev = inspection.Status;
        InspectionWorkflow.EnsureTransition(prev, InspectionStatus.UnderReview);
        inspection.Status = InspectionStatus.UnderReview;
        inspection.ReviewedById = _currentUser.UserId;
        inspection.ReviewedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("Inspection.ReviewStarted", nameof(Inspection), id.ToString(),
            facilityId: inspection.FacilityId, previousValue: new { status = prev }, newValue: new { status = inspection.Status },
            cancellationToken: cancellationToken);

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/return")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> ReturnForRework(
        Guid id,
        [FromBody] InspectionReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ReviewNotes))
            throw new ValidationDomainException("Review notes explaining the required rework are mandatory.");

        var inspection = await _db.Inspections.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);
        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        var prev = inspection.Status;
        InspectionWorkflow.EnsureTransition(prev, InspectionStatus.InProgress);
        inspection.Status = InspectionStatus.InProgress;
        inspection.ReviewedById = _currentUser.UserId;
        inspection.ReviewedAt = DateTime.UtcNow;
        inspection.ReviewNotes = request.ReviewNotes.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("Inspection.ReturnedForRework", nameof(Inspection), id.ToString(),
            facilityId: inspection.FacilityId, previousValue: new { status = prev },
            newValue: new { status = inspection.Status, reviewNotes = inspection.ReviewNotes },
            cancellationToken: cancellationToken);

        if (inspection.LeadInspectorId != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [inspection.LeadInspectorId],
                NotificationType.InspectionReviewed, NotificationSeverity.Warning,
                $"Inspection Returned: {inspection.InspectionNumber}",
                $"'{inspection.Title}' was returned for rework: {inspection.ReviewNotes}",
                $"/inspections/{inspection.Id}", _currentUser.UserId, cancellationToken);
        }

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer}")]
    public async Task<ActionResult<InspectionDetailDto>> Approve(
        Guid id,
        [FromBody] InspectionReviewRequest? request,
        CancellationToken cancellationToken)
    {
        var inspection = await _db.Inspections
            .Include(i => i.InspectionAssets)
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException("Inspection", id);
        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, cancellationToken);

        var prev = inspection.Status;
        InspectionWorkflow.EnsureTransition(prev, InspectionStatus.Approved);
        inspection.Status = InspectionStatus.Approved;
        inspection.ReviewedById = _currentUser.UserId;
        inspection.ReviewedAt = DateTime.UtcNow;
        inspection.ApprovedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(request?.ReviewNotes))
            inspection.ReviewNotes = request.ReviewNotes.Trim();

        // Automatically schedule the next Draft occurrence atomically alongside approval.
        Inspection? spawnedNext = null;
        async Task CommitApprovalAsync()
        {
            if (spawnedNext is not null)
            {
                _db.Entry(spawnedNext).State = EntityState.Detached;
                spawnedNext = null;
                inspection.SpawnedNextInspectionId = null;
            }

            if (inspection.RecurrenceIntervalDays.HasValue && inspection.SpawnedNextInspectionId is null)
            {
                var nextDate = CorrectiveActionWorkflow.CalculateNextScheduledDate(inspection.ScheduledDate, inspection.RecurrenceIntervalDays.Value);
                spawnedNext = new Inspection
                {
                    OrganizationId = _currentUser.OrganizationId,
                    InspectionNumber = string.Empty,
                    FacilityId = inspection.FacilityId,
                    LeadInspectorId = inspection.LeadInspectorId,
                    Title = inspection.Title,
                    Type = inspection.Type,
                    Status = InspectionStatus.Draft,
                    ScheduledDate = nextDate,
                    ScopeSummary = inspection.ScopeSummary,
                    TemplateId = inspection.TemplateId,
                    RecurrenceIntervalDays = inspection.RecurrenceIntervalDays,
                    NextScheduledDate = nextDate.AddDays(inspection.RecurrenceIntervalDays.Value)
                };

                foreach (var ia in inspection.InspectionAssets)
                {
                    spawnedNext.InspectionAssets.Add(new InspectionAsset
                    {
                        OrganizationId = _currentUser.OrganizationId,
                        AssetId = ia.AssetId
                    });
                }
                foreach (var item in inspection.Items.OrderBy(ii => ii.SortOrder))
                {
                    spawnedNext.Items.Add(new InspectionItem
                    {
                        OrganizationId = _currentUser.OrganizationId,
                        AssetId = item.AssetId,
                        Category = item.Category,
                        Prompt = item.Prompt,
                        Response = InspectionItemResponse.Pending,
                        SortOrder = item.SortOrder
                    });
                }

                _db.Inspections.Add(spawnedNext);
                await CodeAndConcurrencyHelper.SaveWithUniqueCodeRetryAsync(
                    _db,
                    ct => CodeAndConcurrencyHelper.NextInspectionNumberAsync(_db, _currentUser.OrganizationId, nextDate.Year, ct),
                    nextNum => spawnedNext.InspectionNumber = nextNum,
                    cancellationToken);

                inspection.SpawnedNextInspectionId = spawnedNext.Id;
            }

            await _db.SaveChangesAsync(cancellationToken);
        }

        if (_db.Database.IsRelational())
        {
            var strategy = _db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
                await CommitApprovalAsync();
                await tx.CommitAsync(cancellationToken);
            });
        }
        else
        {
            await CommitApprovalAsync();
        }
        await _audit.LogAsync("Inspection.Approved", nameof(Inspection), id.ToString(),
            facilityId: inspection.FacilityId, previousValue: new { status = prev },
            newValue: new { status = inspection.Status, reviewNotes = inspection.ReviewNotes, spawnedNextInspectionId = spawnedNext?.Id },
            cancellationToken: cancellationToken);

        if (spawnedNext is not null)
        {
            await _audit.LogAsync("Inspection.RecurrenceScheduled", nameof(Inspection), spawnedNext.Id.ToString(),
                facilityId: spawnedNext.FacilityId,
                newValue: new { spawnedNext.InspectionNumber, spawnedNext.ScheduledDate, sourceInspectionId = inspection.Id },
                cancellationToken: cancellationToken);

            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [spawnedNext.LeadInspectorId],
                NotificationType.InspectionAssigned, NotificationSeverity.Info,
                $"Recurring Inspection Scheduled: {spawnedNext.InspectionNumber}",
                $"Next cycle of '{spawnedNext.Title}' is scheduled as Draft for {spawnedNext.ScheduledDate:yyyy-MM-dd}.",
                $"/inspections/{spawnedNext.Id}", _currentUser.UserId, cancellationToken);
        }

        if (inspection.LeadInspectorId != _currentUser.UserId)
        {
            await _notifications.NotifyUsersAsync(
                _currentUser.OrganizationId, [inspection.LeadInspectorId],
                NotificationType.InspectionReviewed, NotificationSeverity.Info,
                $"Inspection Approved: {inspection.InspectionNumber}",
                $"'{inspection.Title}' has been reviewed and approved.",
                $"/inspections/{inspection.Id}", _currentUser.UserId, cancellationToken);
        }

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    private async Task<InspectionDetailDto> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var inspection = await _db.Inspections.AsNoTracking()
            .AsSplitQuery()
            .Include(i => i.Facility)
            .Include(i => i.Template)
            .Include(i => i.InspectionAssets).ThenInclude(ia => ia.Asset)
            .Include(i => i.Items).ThenInclude(ii => ii.Asset)
            .Include(i => i.RiskFindings).ThenInclude(r => r.CorrectiveActions)
            .Include(i => i.RiskFindings).ThenInclude(r => r.Asset)
            .FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw new NotFoundException("Inspection", id);

        await _facilityAccess.EnsureFacilityAccessAsync(inspection.FacilityId, ct);

        var userIds = new List<Guid> { inspection.LeadInspectorId };
        if (inspection.ReviewedById.HasValue) userIds.Add(inspection.ReviewedById.Value);
        var users = await _userDirectory.GetUsersByIdsAsync(userIds, ct);

        return new InspectionDetailDto(
            inspection.Id,
            inspection.InspectionNumber,
            inspection.FacilityId,
            inspection.Facility.Code,
            inspection.Facility.Name,
            inspection.Title,
            inspection.Type,
            inspection.Status,
            inspection.LeadInspectorId,
            users.GetValueOrDefault(inspection.LeadInspectorId)?.FullName ?? "Unknown",
            inspection.ReviewedById,
            inspection.ReviewedById.HasValue ? users.GetValueOrDefault(inspection.ReviewedById.Value)?.FullName : null,
            inspection.ScheduledDate,
            inspection.StartedAt,
            inspection.SubmittedAt,
            inspection.ReviewedAt,
            inspection.ApprovedAt,
            inspection.ScopeSummary,
            inspection.SummaryNotes,
            inspection.ReviewNotes,
            inspection.InspectionAssets.Select(ia => new InspectionAssetRefDto(ia.AssetId, ia.Asset.AssetTag, ia.Asset.Name, ia.Asset.Category)).OrderBy(a => a.AssetTag).ToList(),
            inspection.Items.OrderBy(ii => ii.SortOrder).Select(ii => new InspectionItemDto(
                ii.Id, ii.InspectionId, ii.AssetId, ii.Asset?.AssetTag, ii.Asset?.Name,
                ii.Category, ii.Prompt, ii.Response, ii.ObservationNotes, ii.SortOrder)).ToList(),
            inspection.RiskFindings.OrderByDescending(r => r.CurrentScore).Select(r => new RiskFindingSummaryDto(
                r.Id, r.FindingCode, r.FacilityId, inspection.Facility.Code, inspection.Facility.Name,
                r.AssetId, r.Asset?.AssetTag, r.Asset?.Name, r.InspectionId, inspection.InspectionNumber,
                r.Title, r.Category, r.Status, r.CurrentLikelihood, r.CurrentSeverity, r.CurrentScore, r.CurrentLevel,
                r.CorrectiveActions.Count(a => a.Status != CorrectiveActionStatus.Completed && a.Status != CorrectiveActionStatus.Cancelled),
                r.IdentifiedAt, r.LastAssessedAt)).ToList(),
            InspectionWorkflow.GetAllowedNextStates(inspection.Status),
            CodeAndConcurrencyHelper.EncodeRowVersion(inspection.RowVersion),
            inspection.CreatedAt,
            inspection.UpdatedAt,
            inspection.TemplateId,
            inspection.Template?.Name,
            inspection.RecurrenceIntervalDays,
            inspection.NextScheduledDate,
            inspection.SpawnedNextInspectionId);
    }
}

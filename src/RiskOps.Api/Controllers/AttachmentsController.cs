using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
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
[Route("api/v1/attachments")]
[Authorize]
public sealed class AttachmentsController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IFileStorageService _storage;
    private readonly StorageOptions _storageOptions;
    private readonly IAuditService _audit;

    public AttachmentsController(
        RiskOpsDbContext db,
        ICurrentUserService currentUser,
        IFacilityAccessService facilityAccess,
        IUserDirectoryService userDirectory,
        IFileStorageService storage,
        IOptions<StorageOptions> storageOptions,
        IAuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _facilityAccess = facilityAccess;
        _userDirectory = userDirectory;
        _storage = storage;
        _storageOptions = storageOptions.Value;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AttachmentDto>>> List(
        [FromQuery] AttachmentEntityType entityType,
        [FromQuery] Guid entityId,
        CancellationToken cancellationToken)
    {
        await EnsureEntityAccessAsync(entityType, entityId, writeAccess: false, cancellationToken);

        var rows = await _db.Attachments.AsNoTracking()
            .Where(a => a.EntityType == entityType && a.EntityId == entityId)
            .OrderByDescending(a => a.UploadedAt)
            .ToListAsync(cancellationToken);

        var users = await _userDirectory.GetUsersByIdsAsync(rows.Select(a => a.UploadedByUserId), cancellationToken);
        return Ok(rows.Select(a => new AttachmentDto(
            a.Id, a.EntityType, a.EntityId, a.OriginalFileName, a.ContentType,
            a.SizeBytes, a.Sha256Hash, a.StorageProvider, a.UploadedByUserId,
            users.GetValueOrDefault(a.UploadedByUserId)?.FullName ?? "Unknown", a.UploadedAt)).ToList());
    }

    [HttpPost]
    [EnableRateLimiting("uploads")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<ActionResult<AttachmentDto>> Upload(
        [FromForm] AttachmentEntityType entityType,
        [FromForm] Guid entityId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        _facilityAccess.EnsureNotManagementReadOnly();
        var facilityId = await EnsureEntityAccessAsync(entityType, entityId, writeAccess: true, cancellationToken);

        if (file is null || file.Length == 0)
            throw new ValidationDomainException("Please select a non-empty file to upload.");

        var header = new byte[Math.Min(16, (int)Math.Min(file.Length, 16))];
        await using (var peek = file.OpenReadStream())
        {
            var read = await peek.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
            header = header[..read];
        }

        var (safeName, ext, normalizedMime) = FileValidationHelper.ValidateUpload(
            file.FileName, file.ContentType, file.Length, _storageOptions.MaxFileSizeBytes, header);

        await using var uploadStream = file.OpenReadStream();
        var stored = await _storage.SaveAsync(uploadStream, ext, normalizedMime, cancellationToken);

        var entity = new Attachment
        {
            OrganizationId = _currentUser.OrganizationId,
            EntityType = entityType,
            EntityId = entityId,
            FacilityId = facilityId,
            OriginalFileName = safeName,
            StoredFileKey = stored.StoredFileKey,
            ContentType = normalizedMime,
            SizeBytes = file.Length,
            Sha256Hash = stored.Sha256Hash,
            StorageProvider = stored.Provider,
            UploadedByUserId = _currentUser.UserId,
            UploadedAt = DateTime.UtcNow
        };

        _db.Attachments.Add(entity);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Prevent orphaned files/blobs when the metadata insert fails.
            await _storage.DeleteAsync(stored.StoredFileKey, CancellationToken.None);
            throw;
        }

        await _audit.LogAsync("Attachment.Uploaded", nameof(Attachment), entity.Id.ToString(),
            facilityId: facilityId,
            newValue: new { entity.EntityType, entity.EntityId, entity.OriginalFileName, entity.SizeBytes, entity.ContentType },
            cancellationToken: cancellationToken);

        return Ok(new AttachmentDto(
            entity.Id, entity.EntityType, entity.EntityId, entity.OriginalFileName, entity.ContentType,
            entity.SizeBytes, entity.Sha256Hash, entity.StorageProvider, entity.UploadedByUserId,
            _currentUser.FullName ?? _currentUser.Email ?? "User", entity.UploadedAt));
    }

    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, CancellationToken cancellationToken)
    {
        var att = await _db.Attachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("Attachment", id);

        await EnsureEntityAccessAsync(att.EntityType, att.EntityId, writeAccess: false, cancellationToken);

        var stream = await _storage.OpenReadAsync(att.StoredFileKey, cancellationToken)
            ?? throw new NotFoundException("AttachmentFile", id);

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(stream, att.ContentType, att.OriginalFileName);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        _facilityAccess.EnsureNotManagementReadOnly();
        var att = await _db.Attachments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException("Attachment", id);

        await EnsureEntityAccessAsync(att.EntityType, att.EntityId, writeAccess: true, cancellationToken);

        if (att.UploadedByUserId != _currentUser.UserId && !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer))
            throw new ForbiddenException("Only the uploader, Risk Engineer, or Administrator may remove this attachment.");

        _db.Attachments.Remove(att);
        await _db.SaveChangesAsync(cancellationToken);
        await _storage.DeleteAsync(att.StoredFileKey, cancellationToken);

        await _audit.LogAsync("Attachment.Deleted", nameof(Attachment), id.ToString(),
            facilityId: att.FacilityId, previousValue: new { att.OriginalFileName, att.EntityType, att.EntityId },
            cancellationToken: cancellationToken);

        return NoContent();
    }

    private async Task<Guid?> EnsureEntityAccessAsync(
        AttachmentEntityType entityType, Guid entityId, bool writeAccess, CancellationToken ct)
    {
        switch (entityType)
        {
            case AttachmentEntityType.Facility:
                var fac = await _db.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == entityId, ct)
                    ?? throw new NotFoundException("Facility", entityId);
                await _facilityAccess.EnsureFacilityAccessAsync(fac.Id, ct);
                if (writeAccess && !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager))
                    throw new ForbiddenException("Only Administrators, Risk Engineers, or Facility Managers may modify facility attachments.");
                return fac.Id;

            case AttachmentEntityType.Asset:
                var asset = await _db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.Id == entityId, ct)
                    ?? throw new NotFoundException("Asset", entityId);
                await _facilityAccess.EnsureFacilityAccessAsync(asset.FacilityId, ct);
                if (writeAccess && !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager))
                    throw new ForbiddenException("Only Administrators, Risk Engineers, or Facility Managers may modify asset attachments.");
                return asset.FacilityId;

            case AttachmentEntityType.Inspection:
                var insp = await _db.Inspections.AsNoTracking().FirstOrDefaultAsync(i => i.Id == entityId, ct)
                    ?? throw new NotFoundException("Inspection", entityId);
                await _facilityAccess.EnsureFacilityAccessAsync(insp.FacilityId, ct);
                if (writeAccess && !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer))
                    throw new ForbiddenException("Only Administrators or Risk Engineers may modify inspection attachments.");
                return insp.FacilityId;

            case AttachmentEntityType.RiskFinding:
                var rf = await _db.RiskFindings.AsNoTracking().FirstOrDefaultAsync(r => r.Id == entityId, ct)
                    ?? throw new NotFoundException("RiskFinding", entityId);
                await _facilityAccess.EnsureFacilityAccessAsync(rf.FacilityId, ct);
                if (writeAccess && !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer))
                    throw new ForbiddenException("Only Administrators or Risk Engineers may modify risk finding attachments.");
                return rf.FacilityId;

            case AttachmentEntityType.CorrectiveAction:
                var act = await _db.CorrectiveActions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == entityId, ct)
                    ?? throw new NotFoundException("CorrectiveAction", entityId);
                await _facilityAccess.EnsureActionAccessAsync(act, ct);
                return act.FacilityId;

            default:
                throw new ValidationDomainException("Unsupported attachment entity type.");
        }
    }
}

using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;

namespace RiskOps.Application.Services;

public sealed class FacilityAccessService : IFacilityAccessService
{
    private readonly IRiskOpsDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public FacilityAccessService(IRiskOpsDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Returns null when the user has organization-wide facility visibility
    /// (Administrator, RiskEngineer, Management).
    /// Returns a restricted set of FacilityIds for FacilityManager and MaintenanceEngineer.
    /// </summary>
    public async Task<HashSet<Guid>?> GetRestrictedFacilityIdsAsync(CancellationToken cancellationToken = default)
    {
        if (!_currentUser.IsAuthenticated)
            throw new ForbiddenException("Authentication is required.");

        if (_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.Management))
            return null;

        if (_currentUser.IsInRole(RoleNames.FacilityManager))
        {
            var ids = await _db.FacilityManagers
                .AsNoTracking()
                .Where(fm => fm.OrganizationId == _currentUser.OrganizationId && fm.UserId == _currentUser.UserId)
                .Select(fm => fm.FacilityId)
                .ToListAsync(cancellationToken);
            return ids.ToHashSet();
        }

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer))
        {
            var actionFacilityIds = await _db.CorrectiveActions
                .AsNoTracking()
                .Where(a => a.OrganizationId == _currentUser.OrganizationId && a.AssignedToUserId == _currentUser.UserId)
                .Select(a => a.FacilityId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var managerFacilityIds = await _db.FacilityManagers
                .AsNoTracking()
                .Where(fm => fm.OrganizationId == _currentUser.OrganizationId && fm.UserId == _currentUser.UserId)
                .Select(fm => fm.FacilityId)
                .ToListAsync(cancellationToken);

            actionFacilityIds.AddRange(managerFacilityIds);
            return actionFacilityIds.ToHashSet();
        }

        return new HashSet<Guid>();
    }

    public async Task EnsureFacilityAccessAsync(Guid facilityId, CancellationToken cancellationToken = default)
    {
        var restricted = await GetRestrictedFacilityIdsAsync(cancellationToken);
        if (restricted is not null && !restricted.Contains(facilityId))
            throw new ForbiddenException("You are not authorized to access this facility.");
    }

    public async Task EnsureActionAccessAsync(CorrectiveAction action, CancellationToken cancellationToken = default)
    {
        if (_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.Management))
            return;

        if (_currentUser.IsInRole(RoleNames.FacilityManager))
        {
            await EnsureFacilityAccessAsync(action.FacilityId, cancellationToken);
            return;
        }

        if (_currentUser.IsInRole(RoleNames.MaintenanceEngineer))
        {
            if (action.AssignedToUserId != _currentUser.UserId)
                throw new ForbiddenException("You can only access corrective actions assigned to you.");
            return;
        }

        throw new ForbiddenException();
    }

    public void EnsureNotManagementReadOnly()
    {
        if (!_currentUser.IsAuthenticated)
            throw new ForbiddenException("Authentication is required.");

        var isReadOnlyManagement = _currentUser.IsInRole(RoleNames.Management) &&
            !_currentUser.HasAnyRole(RoleNames.Administrator, RoleNames.RiskEngineer, RoleNames.FacilityManager, RoleNames.MaintenanceEngineer);

        if (isReadOnlyManagement)
            throw new ForbiddenException("Management accounts have read-only access to operational records.");
    }
}

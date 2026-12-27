using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Services;
using RiskOps.Infrastructure.Identity;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize]
public sealed class AdminController : ControllerBase
{
    private readonly RiskOpsDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICurrentUserService _currentUser;
    private readonly IUserDirectoryService _userDirectory;
    private readonly IAuditService _audit;

    public AdminController(
        RiskOpsDbContext db,
        UserManager<ApplicationUser> userManager,
        ICurrentUserService currentUser,
        IUserDirectoryService userDirectory,
        IAuditService audit)
    {
        _db = db;
        _userManager = userManager;
        _currentUser = currentUser;
        _userDirectory = userDirectory;
        _audit = audit;
    }

    [HttpGet("organization")]
    public async Task<ActionResult<OrganizationDto>> GetOrganization(CancellationToken cancellationToken)
    {
        var org = await _db.Organizations.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == _currentUser.OrganizationId, cancellationToken)
            ?? throw new NotFoundException("Organization", _currentUser.OrganizationId);

        return Ok(new OrganizationDto(
            org.Id, org.Code, org.Name, org.Industry, org.HeadquartersLocation,
            org.ContactEmail, org.Description, org.IsDemoData, org.IsActive, org.CreatedAt));
    }

    [HttpPut("organization")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<OrganizationDto>> UpdateOrganization(
        [FromBody] UpdateOrganizationRequest request,
        [FromServices] IValidator<UpdateOrganizationRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var org = await _db.Organizations.FirstOrDefaultAsync(o => o.Id == _currentUser.OrganizationId, cancellationToken)
            ?? throw new NotFoundException("Organization", _currentUser.OrganizationId);

        var previous = new { org.Name, org.Industry, org.HeadquartersLocation, org.ContactEmail, org.Description };
        org.Name = request.Name.Trim();
        org.Industry = request.Industry.Trim();
        org.HeadquartersLocation = request.HeadquartersLocation.Trim();
        org.ContactEmail = request.ContactEmail?.Trim();
        org.Description = request.Description?.Trim();

        var updated = new { org.Name, org.Industry, org.HeadquartersLocation, org.ContactEmail, org.Description };
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("Organization.Updated", nameof(Organization), org.Id.ToString(),
            previousValue: previous, newValue: updated, cancellationToken: cancellationToken);

        return Ok(new OrganizationDto(
            org.Id, org.Code, org.Name, org.Industry, org.HeadquartersLocation,
            org.ContactEmail, org.Description, org.IsDemoData, org.IsActive, org.CreatedAt));
    }

    [HttpGet("roles")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<IReadOnlyList<object>>> GetRoles(CancellationToken cancellationToken)
    {
        var roles = await _db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new { r.Name, r.Description })
            .ToListAsync(cancellationToken);
        return Ok(roles);
    }

    [HttpGet("users")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> GetUsers(CancellationToken cancellationToken)
    {
        var users = await _userDirectory.ListOrganizationUsersAsync(_currentUser.OrganizationId, cancellationToken);
        var userIds = users.Select(u => u.Id).ToList();

        var fmLinks = await _db.FacilityManagers.AsNoTracking()
            .Where(fm => userIds.Contains(fm.UserId))
            .ToListAsync(cancellationToken);

        var createdLookup = await _db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.CreatedAt, cancellationToken);

        var result = users.Select(u => new UserDto(
            u.Id, u.OrganizationId, u.Email, u.FullName, u.JobTitle, u.IsActive, u.Roles,
            fmLinks.Where(fm => fm.UserId == u.Id).Select(fm => fm.FacilityId).ToList(),
            createdLookup.GetValueOrDefault(u.Id))).ToList();

        return Ok(result);
    }

    [HttpGet("/api/v1/users/assignable")]
    [Authorize(Roles = $"{RoleNames.Administrator},{RoleNames.RiskEngineer},{RoleNames.FacilityManager}")]
    public async Task<ActionResult<IReadOnlyList<AssignableUserDto>>> GetAssignableUsers(CancellationToken cancellationToken)
    {
        var users = await _userDirectory.ListOrganizationUsersAsync(_currentUser.OrganizationId, cancellationToken);
        var result = users
            .Where(u => u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new AssignableUserDto(u.Id, u.FullName, u.JobTitle, u.Roles))
            .ToList();
        return Ok(result);
    }

    [HttpPost("users")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<UserDto>> CreateUser(
        [FromBody] CreateUserRequest request,
        [FromServices] IValidator<CreateUserRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var email = request.Email.Trim();
        var existing = await _userManager.FindByEmailAsync(email);
        if (existing is not null)
            throw new ConflictException($"A user with email '{email}' already exists.", "duplicate_email");

        var user = new ApplicationUser
        {
            OrganizationId = _currentUser.OrganizationId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            JobTitle = request.JobTitle?.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            throw new ValidationDomainException(
                "Could not create user.",
                new Dictionary<string, string[]> { ["user"] = createResult.Errors.Select(e => e.Description).ToArray() });
        }

        await _userManager.AddToRolesAsync(user, request.Roles.Distinct());

        var validFacilityIds = await ValidateOrganizationFacilitiesAsync(request.AssignedFacilityIds, cancellationToken);
        foreach (var facId in validFacilityIds)
        {
            _db.FacilityManagers.Add(new FacilityManager
            {
                OrganizationId = _currentUser.OrganizationId,
                FacilityId = facId,
                UserId = user.Id,
                AssignedAt = DateTime.UtcNow
            });
        }
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("User.Created", "User", user.Id.ToString(),
            newValue: new { user.Email, user.FullName, user.JobTitle, roles = request.Roles, assignedFacilityIds = validFacilityIds },
            cancellationToken: cancellationToken);

        var dto = new UserDto(
            user.Id, user.OrganizationId, user.Email ?? string.Empty, user.FullName, user.JobTitle,
            user.IsActive, request.Roles.Distinct().Order().ToList(), validFacilityIds, user.CreatedAt);

        return CreatedAtAction(nameof(GetUsers), null, dto);
    }

    [HttpPut("users/{id:guid}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<UserDto>> UpdateUser(
        Guid id,
        [FromBody] UpdateUserRequest request,
        [FromServices] IValidator<UpdateUserRequest> validator,
        [FromServices] IUserSessionValidator sessionValidator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var user = await _db.Users.FirstOrDefaultAsync(
            u => u.Id == id && u.OrganizationId == _currentUser.OrganizationId, cancellationToken)
            ?? throw new NotFoundException("User", id);

        // Prevent self-lockout / removing own Admin role
        if (user.Id == _currentUser.UserId && (!request.IsActive || !request.Roles.Contains(RoleNames.Administrator)))
        {
            throw new ConflictException("You cannot deactivate your own account or remove your Administrator role.");
        }

        var oldRoles = await _userManager.GetRolesAsync(user);
        var previous = new { user.FullName, user.JobTitle, user.IsActive, roles = oldRoles };

        user.FullName = request.FullName.Trim();
        user.JobTitle = request.JobTitle?.Trim();
        user.IsActive = request.IsActive;
        var updateRes = await _userManager.UpdateAsync(user);
        if (!updateRes.Succeeded)
            throw new ValidationDomainException("Could not update user.");

        var desiredRoles = request.Roles.Distinct().ToList();
        var rolesChanged = !oldRoles.ToHashSet(StringComparer.Ordinal).SetEquals(desiredRoles);
        await _userManager.RemoveFromRolesAsync(user, oldRoles.Except(desiredRoles));
        await _userManager.AddToRolesAsync(user, desiredRoles.Except(oldRoles));

        var validFacilityIds = await ValidateOrganizationFacilitiesAsync(request.AssignedFacilityIds, cancellationToken);
        var currentLinks = await _db.FacilityManagers.Where(fm => fm.UserId == user.Id).ToListAsync(cancellationToken);
        _db.FacilityManagers.RemoveRange(currentLinks);
        foreach (var facId in validFacilityIds)
        {
            _db.FacilityManagers.Add(new FacilityManager
            {
                OrganizationId = _currentUser.OrganizationId,
                FacilityId = facId,
                UserId = user.Id,
                AssignedAt = DateTime.UtcNow
            });
        }

        if (!user.IsActive || rolesChanged)
        {
            await _userManager.UpdateSecurityStampAsync(user);
            sessionValidator.InvalidateUser(user.Id);
        }

        if (!user.IsActive)
        {
            var tokens = await _db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(cancellationToken);
            foreach (var t in tokens)
            {
                t.RevokedAt = DateTime.UtcNow;
                t.RevocationReason = "user_deactivated";
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("User.Updated", "User", user.Id.ToString(),
            previousValue: previous,
            newValue: new { user.FullName, user.JobTitle, user.IsActive, roles = desiredRoles, assignedFacilityIds = validFacilityIds },
            cancellationToken: cancellationToken);

        return Ok(new UserDto(
            user.Id, user.OrganizationId, user.Email ?? string.Empty, user.FullName, user.JobTitle,
            user.IsActive, desiredRoles.Order().ToList(), validFacilityIds, user.CreatedAt));
    }

    [HttpGet("scoring-configs")]
    public async Task<ActionResult<IReadOnlyList<RiskScoringConfigDto>>> GetScoringConfigs(CancellationToken cancellationToken)
    {
        var configs = await _db.RiskScoringConfigs.AsNoTracking()
            .OrderByDescending(c => c.Version)
            .ToListAsync(cancellationToken);

        var users = await _userDirectory.GetUsersByIdsAsync(configs.Select(c => c.CreatedById), cancellationToken);

        return Ok(configs.Select(c => new RiskScoringConfigDto(
            c.Id, c.Version, c.LowMax, c.ModerateMax, c.HighMax, c.CriticalMin,
            c.LowSlaDays, c.ModerateSlaDays, c.HighSlaDays, c.CriticalSlaDays,
            c.IsActive, c.Notes, users.GetValueOrDefault(c.CreatedById)?.FullName, c.CreatedAt)).ToList());
    }

    [HttpPut("scoring-configs")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<RiskScoringConfigDto>> UpdateScoringConfig(
        [FromBody] UpdateRiskScoringConfigRequest request,
        [FromServices] IValidator<UpdateRiskScoringConfigRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var currentConfigs = await _db.RiskScoringConfigs.ToListAsync(cancellationToken);
        var nextVersion = (currentConfigs.Count == 0 ? 0 : currentConfigs.Max(c => c.Version)) + 1;

        var newConfig = new RiskScoringConfig
        {
            OrganizationId = _currentUser.OrganizationId,
            Version = nextVersion,
            LowMax = request.LowMax,
            ModerateMax = request.ModerateMax,
            HighMax = request.HighMax,
            CriticalMin = request.CriticalMin,
            LowSlaDays = request.LowSlaDays,
            ModerateSlaDays = request.ModerateSlaDays,
            HighSlaDays = request.HighSlaDays,
            CriticalSlaDays = request.CriticalSlaDays,
            IsActive = true,
            CreatedById = _currentUser.UserId,
            Notes = request.Notes?.Trim()
        };

        RiskScoringEngine.ValidateConfig(newConfig);

        // Versioning preserves historical scoring configs referenced by append-only RiskAssessments
        foreach (var existing in currentConfigs.Where(c => c.IsActive))
        {
            existing.IsActive = false;
        }

        _db.RiskScoringConfigs.Add(newConfig);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("Another scoring configuration version was published concurrently. Refresh and retry.", "scoring_config_conflict");
        }

        await _audit.LogAsync("RiskScoringConfig.VersionCreated", nameof(RiskScoringConfig), newConfig.Id.ToString(),
            newValue: new { newConfig.Version, newConfig.LowMax, newConfig.ModerateMax, newConfig.HighMax, newConfig.CriticalMin },
            cancellationToken: cancellationToken);

        return Ok(new RiskScoringConfigDto(
            newConfig.Id, newConfig.Version, newConfig.LowMax, newConfig.ModerateMax, newConfig.HighMax, newConfig.CriticalMin,
            newConfig.LowSlaDays, newConfig.ModerateSlaDays, newConfig.HighSlaDays, newConfig.CriticalSlaDays,
            newConfig.IsActive, newConfig.Notes, _currentUser.FullName, newConfig.CreatedAt));
    }

    [HttpPost("scoring-configs/preview-impact")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<ScoringImpactPreviewDto>> PreviewScoringImpact(
        [FromBody] UpdateRiskScoringConfigRequest request,
        [FromServices] IValidator<UpdateRiskScoringConfigRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var candidate = new RiskScoringConfig
        {
            OrganizationId = _currentUser.OrganizationId,
            Version = 0,
            LowMax = request.LowMax,
            ModerateMax = request.ModerateMax,
            HighMax = request.HighMax,
            CriticalMin = request.CriticalMin,
            LowSlaDays = request.LowSlaDays,
            ModerateSlaDays = request.ModerateSlaDays,
            HighSlaDays = request.HighSlaDays,
            CriticalSlaDays = request.CriticalSlaDays
        };
        RiskScoringEngine.ValidateConfig(candidate);

        var activeVersion = await _db.RiskScoringConfigs.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.Version)
            .Select(c => c.Version)
            .FirstOrDefaultAsync(cancellationToken);

        var openFindings = await _db.RiskFindings.AsNoTracking()
            .Where(r => r.Status == RiskFindingStatus.Open || r.Status == RiskFindingStatus.InRemediation)
            .Select(r => new { r.CurrentScore, r.CurrentLevel })
            .ToListAsync(cancellationToken);

        var unchanged = 0;
        var escalated = 0;
        var downgraded = 0;
        var shiftCounts = new Dictionary<(RiskLevel From, RiskLevel To), int>();

        foreach (var f in openFindings)
        {
            var (projected, _, _, _) = RiskScoringEngine.Classify(f.CurrentScore, candidate);
            if (projected == f.CurrentLevel)
            {
                unchanged++;
            }
            else
            {
                if (projected > f.CurrentLevel) escalated++;
                else downgraded++;

                var key = (f.CurrentLevel, projected);
                shiftCounts[key] = shiftCounts.GetValueOrDefault(key) + 1;
            }
        }

        var shifts = shiftCounts
            .Select(kv => new ScoringBandShiftDto(kv.Key.From, kv.Key.To, kv.Value))
            .OrderByDescending(s => s.ToLevel)
            .ThenByDescending(s => s.FromLevel)
            .ToList();

        return Ok(new ScoringImpactPreviewDto(
            activeVersion, openFindings.Count, unchanged, escalated, downgraded, shifts));
    }

    [HttpGet("escalation-policy")]
    public async Task<ActionResult<EscalationPolicyDto>> GetEscalationPolicy(CancellationToken cancellationToken)
    {
        var policy = await _db.EscalationPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, cancellationToken);

        if (policy is null)
            return Ok(new EscalationPolicyDto(7, 14, 3, "Default escalation thresholds.", null));

        return Ok(new EscalationPolicyDto(
            policy.Tier1MaxDays, policy.Tier2MaxDays, policy.ReminderLeadDays, policy.Notes, policy.UpdatedAt ?? policy.CreatedAt));
    }

    [HttpPut("escalation-policy")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<ActionResult<EscalationPolicyDto>> UpdateEscalationPolicy(
        [FromBody] UpdateEscalationPolicyRequest request,
        [FromServices] IValidator<UpdateEscalationPolicyRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        RiskOps.Domain.Workflows.CorrectiveActionWorkflow.EnsureEscalationPolicyValid(
            request.Tier1MaxDays, request.Tier2MaxDays, request.ReminderLeadDays);

        var policy = await _db.EscalationPolicies
            .FirstOrDefaultAsync(p => p.OrganizationId == _currentUser.OrganizationId, cancellationToken);

        object? previous = null;
        if (policy is null)
        {
            policy = new EscalationPolicy { OrganizationId = _currentUser.OrganizationId };
            _db.EscalationPolicies.Add(policy);
        }
        else
        {
            previous = new { policy.Tier1MaxDays, policy.Tier2MaxDays, policy.ReminderLeadDays, policy.Notes };
        }

        policy.Tier1MaxDays = request.Tier1MaxDays;
        policy.Tier2MaxDays = request.Tier2MaxDays;
        policy.ReminderLeadDays = request.ReminderLeadDays;
        policy.Notes = request.Notes?.Trim();

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("EscalationPolicy.Updated", nameof(EscalationPolicy), policy.Id.ToString(),
            previousValue: previous,
            newValue: new { policy.Tier1MaxDays, policy.Tier2MaxDays, policy.ReminderLeadDays, policy.Notes },
            cancellationToken: cancellationToken);

        return Ok(new EscalationPolicyDto(
            policy.Tier1MaxDays, policy.Tier2MaxDays, policy.ReminderLeadDays, policy.Notes, policy.UpdatedAt ?? policy.CreatedAt));
    }

    private async Task<List<Guid>> ValidateOrganizationFacilitiesAsync(IReadOnlyList<Guid>? facilityIds, CancellationToken ct)
    {
        if (facilityIds is null || facilityIds.Count == 0) return [];
        var distinct = facilityIds.Distinct().ToList();
        var valid = await _db.Facilities.AsNoTracking()
            .Where(f => distinct.Contains(f.Id))
            .Select(f => f.Id)
            .ToListAsync(ct);

        if (valid.Count != distinct.Count)
            throw new ValidationDomainException("One or more specified facilities do not belong to your organization.");

        return valid;
    }
}

using System.Security.Cryptography;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Infrastructure.Identity;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    public const string RefreshCookieName = "riskops_refresh";

    private static readonly PasswordHasher<ApplicationUser> DummyHasher = new();
    private static readonly string DummyPasswordHash = DummyHasher.HashPassword(
        new ApplicationUser { UserName = "dummy@riskops.invalid" },
        "DummyTimingMitigation!2026#");

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RiskOpsDbContext _db;
    private readonly ITokenService _tokenService;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuditService _audit;
    private readonly JwtOptions _jwtOptions;
    private readonly CorsOptions _corsOptions;
    private readonly IWebHostEnvironment _env;
    private readonly ITimeLimitedDataProtector _mfaProtector;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        RiskOpsDbContext db,
        ITokenService tokenService,
        ICurrentUserService currentUser,
        IAuditService audit,
        IOptions<JwtOptions> jwtOptions,
        IOptions<CorsOptions> corsOptions,
        IWebHostEnvironment env,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _db = db;
        _tokenService = tokenService;
        _currentUser = currentUser;
        _audit = audit;
        _jwtOptions = jwtOptions.Value;
        _corsOptions = corsOptions.Value;
        _env = env;
        _mfaProtector = dataProtectionProvider.CreateProtector("RiskOps.MfaLoginToken.v1").ToTimeLimitedDataProtector();
        _logger = logger;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        [FromServices] IValidator<LoginRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var normalizedEmail = request.Email.Trim();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is null || !user.IsActive)
        {
            // Equalize password-verification cost to reduce user-enumeration timing signals.
            _ = DummyHasher.VerifyHashedPassword(new ApplicationUser(), DummyPasswordHash, request.Password);
            await _audit.LogAsync("Auth.LoginFailed", "User", normalizedEmail,
                metadata: new { reason = "invalid_or_inactive" }, cancellationToken: cancellationToken);
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Authentication Failed",
                Detail = "Invalid email or password."
            });
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            await _audit.LogAsync("Auth.LoginLockedOut", "User", user.Id.ToString(),
                organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
                cancellationToken: cancellationToken);
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Account Locked",
                Detail = "Account is temporarily locked due to multiple failed sign-in attempts. Try again later."
            });
        }

        var passwordValid = await _userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            await _userManager.AccessFailedAsync(user);
            await _audit.LogAsync("Auth.LoginFailed", "User", user.Id.ToString(),
                organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
                metadata: new { reason = "wrong_password" }, cancellationToken: cancellationToken);
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Authentication Failed",
                Detail = "Invalid email or password."
            });
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        if (user.TwoFactorEnabled)
        {
            var mfaToken = _mfaProtector.Protect(user.Id.ToString("D"), TimeSpan.FromMinutes(5));
            await _audit.LogAsync("Auth.MfaChallengeIssued", "User", user.Id.ToString(),
                organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
                cancellationToken: cancellationToken);
            return Ok(new AuthResponse(string.Empty, DateTime.UtcNow.AddMinutes(5), null, RequiresMfa: true, MfaToken: mfaToken));
        }

        return Ok(await IssueAuthSessionAsync(user, cancellationToken));
    }

    private async Task<AuthResponse> IssueAuthSessionAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var roles = (await _userManager.GetRolesAsync(user)).Order().ToList();
        var summary = new UserSummaryInfo(user.Id, user.OrganizationId, user.Email ?? string.Empty, user.FullName, user.JobTitle, user.IsActive, roles, user.SecurityStamp);
        var accessToken = _tokenService.GenerateAccessToken(summary);
        var (rawRefresh, refreshHash, refreshExpires) = _tokenService.GenerateRefreshToken();

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = refreshExpires,
            CreatedByIp = _currentUser.IpAddress
        });
        await _db.SaveChangesAsync(cancellationToken);

        SetRefreshCookie(rawRefresh, refreshExpires);

        await _audit.LogAsync("Auth.LoginSucceeded", "User", user.Id.ToString(),
            organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
            cancellationToken: cancellationToken);

        var authUser = await BuildAuthUserDtoAsync(user, roles, cancellationToken);
        return new AuthResponse(accessToken, DateTime.UtcNow.AddMinutes(_jwtOptions.AccessTokenMinutes), authUser);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken cancellationToken)
    {
        EnsureAllowedOriginIfPresent();

        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var rawToken) || string.IsNullOrWhiteSpace(rawToken))
        {
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Session Expired", Detail = "Refresh token missing." });
        }

        var tokenHash = _tokenService.HashRefreshToken(rawToken);
        var existing = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        if (existing is null)
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Session Invalid", Detail = "Refresh token not recognized." });
        }

        // Reuse detection: if a revoked token is replayed, revoke all active tokens for that user.
        if (existing.RevokedAt is not null)
        {
            var activeTokens = await _db.RefreshTokens
                .Where(t => t.UserId == existing.UserId && t.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var t in activeTokens)
            {
                t.RevokedAt = DateTime.UtcNow;
                t.RevokedByIp = _currentUser.IpAddress;
                t.RevocationReason = "refresh_token_reuse_detected";
            }
            await _db.SaveChangesAsync(cancellationToken);
            ClearRefreshCookie();
            var compromisedUser = await _userManager.FindByIdAsync(existing.UserId.ToString());
            await _audit.LogAsync("Auth.RefreshTokenReuseDetected", "User", existing.UserId.ToString(),
                organizationIdOverride: compromisedUser?.OrganizationId,
                userIdOverride: existing.UserId,
                userEmailOverride: compromisedUser?.Email,
                metadata: new { revokedSessions = activeTokens.Count },
                cancellationToken: cancellationToken);
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Session Revoked", Detail = "Session invalidated for security reasons." });
        }

        if (DateTime.UtcNow >= existing.ExpiresAt)
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Session Expired", Detail = "Refresh token has expired." });
        }

        var user = await _userManager.FindByIdAsync(existing.UserId.ToString());
        if (user is null || !user.IsActive || await _userManager.IsLockedOutAsync(user))
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Account Inactive", Detail = "Account is inactive or temporarily locked." });
        }

        var (newRaw, newHash, newExpires) = _tokenService.GenerateRefreshToken();
        var rotatedAt = DateTime.UtcNow;
        var nextRefresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = newHash,
            ExpiresAt = newExpires,
            CreatedByIp = _currentUser.IpAddress
        };

        if (_db.Database.IsRelational())
        {
            var strategy = _db.Database.CreateExecutionStrategy();
            var consumedByRace = await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
                var affected = await _db.RefreshTokens
                    .Where(t => t.Id == existing.Id && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(t => t.RevokedAt, rotatedAt)
                        .SetProperty(t => t.RevokedByIp, _currentUser.IpAddress)
                        .SetProperty(t => t.ReplacedByTokenHash, newHash)
                        .SetProperty(t => t.RevocationReason, "rotated"),
                        cancellationToken);

                if (affected == 0)
                    return true;

                if (_db.Entry(nextRefresh).State == EntityState.Detached)
                    _db.RefreshTokens.Add(nextRefresh);

                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return false;
            });

            if (consumedByRace)
            {
                ClearRefreshCookie();
                return Unauthorized(new ProblemDetails { Status = 401, Title = "Session Invalid", Detail = "Refresh token was already consumed." });
            }
        }
        else
        {
            existing.RevokedAt = rotatedAt;
            existing.RevokedByIp = _currentUser.IpAddress;
            existing.ReplacedByTokenHash = newHash;
            existing.RevocationReason = "rotated";
            _db.RefreshTokens.Add(nextRefresh);
            await _db.SaveChangesAsync(cancellationToken);
        }

        SetRefreshCookie(newRaw, newExpires);

        var roles = (await _userManager.GetRolesAsync(user)).Order().ToList();
        var summary = new UserSummaryInfo(user.Id, user.OrganizationId, user.Email ?? string.Empty, user.FullName, user.JobTitle, user.IsActive, roles, user.SecurityStamp);
        var accessToken = _tokenService.GenerateAccessToken(summary);
        var authUser = await BuildAuthUserDtoAsync(user, roles, cancellationToken);

        return Ok(new AuthResponse(accessToken, DateTime.UtcNow.AddMinutes(_jwtOptions.AccessTokenMinutes), authUser));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        EnsureAllowedOriginIfPresent();

        if (Request.Cookies.TryGetValue(RefreshCookieName, out var rawToken) && !string.IsNullOrWhiteSpace(rawToken))
        {
            var tokenHash = _tokenService.HashRefreshToken(rawToken);
            var existing = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
            if (existing is not null && existing.RevokedAt is null)
            {
                existing.RevokedAt = DateTime.UtcNow;
                existing.RevokedByIp = _currentUser.IpAddress;
                existing.RevocationReason = "user_logout";
                await _db.SaveChangesAsync(cancellationToken);
            }
        }

        ClearRefreshCookie();

        if (_currentUser.IsAuthenticated)
        {
            await _audit.LogAsync("Auth.Logout", "User", _currentUser.UserId.ToString(), cancellationToken: cancellationToken);
        }

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(_currentUser.UserId.ToString());
        if (user is null || !user.IsActive) return Unauthorized();
        var roles = (await _userManager.GetRolesAsync(user)).Order().ToList();
        return Ok(await BuildAuthUserDtoAsync(user, roles, cancellationToken));
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        [FromServices] IValidator<ChangePasswordRequest> validator,
        [FromServices] IUserSessionValidator sessionValidator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var user = await _userManager.FindByIdAsync(_currentUser.UserId.ToString())
            ?? throw new NotFoundException("User", _currentUser.UserId);

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            var errors = new Dictionary<string, string[]>
            {
                ["password"] = result.Errors.Select(e => e.Description).ToArray()
            };
            throw new ValidationDomainException("Password change failed.", errors);
        }

        // Rotate security stamp, evict active JWT cache entry, and revoke active refresh tokens on password change
        await _userManager.UpdateSecurityStampAsync(user);
        sessionValidator.InvalidateUser(user.Id);
        var active = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var t in active)
        {
            t.RevokedAt = DateTime.UtcNow;
            t.RevocationReason = "password_changed";
        }
        await _db.SaveChangesAsync(cancellationToken);
        ClearRefreshCookie();

        await _audit.LogAsync("Auth.PasswordChanged", "User", user.Id.ToString(), cancellationToken: cancellationToken);
        return NoContent();
    }

    [HttpGet("mfa/setup")]
    [Authorize]
    [ProducesResponseType<MfaSetupResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MfaSetupResponse>> MfaSetup()
    {
        var user = await _userManager.FindByIdAsync(_currentUser.UserId.ToString());
        if (user is null || !user.IsActive) return Unauthorized();

        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            key = await _userManager.GetAuthenticatorKeyAsync(user);
        }

        var email = Uri.EscapeDataString(user.Email ?? user.UserName ?? "user");
        var uri = $"otpauth://totp/RiskOps:{email}?secret={key}&issuer=RiskOps&digits=6";
        return Ok(new MfaSetupResponse(key!, uri));
    }

    [HttpPost("mfa/enable")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MfaEnable(
        [FromBody] MfaVerifyCodeRequest request,
        [FromServices] IValidator<MfaVerifyCodeRequest> validator,
        [FromServices] IUserSessionValidator sessionValidator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var user = await _userManager.FindByIdAsync(_currentUser.UserId.ToString());
        if (user is null || !user.IsActive) return Unauthorized();

        var code = request.Code.Replace(" ", "").Replace("-", "");
        var isValid = await _userManager.VerifyTwoFactorTokenAsync(
            user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code);

        if (!isValid)
        {
            throw new ValidationDomainException("Invalid verification code.", new Dictionary<string, string[]>
            {
                ["code"] = ["The authenticator code is invalid or expired."]
            });
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        sessionValidator.InvalidateUser(user.Id);
        await _audit.LogAsync("Auth.MfaEnabled", "User", user.Id.ToString(), cancellationToken: cancellationToken);
        return NoContent();
    }

    [HttpPost("mfa/disable")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MfaDisable(
        [FromBody] MfaDisableRequest request,
        [FromServices] IUserSessionValidator sessionValidator,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(_currentUser.UserId.ToString());
        if (user is null || !user.IsActive) return Unauthorized();

        var verified = false;
        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            verified = await _userManager.CheckPasswordAsync(user, request.Password);
        }
        else if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var code = request.Code.Replace(" ", "").Replace("-", "");
            verified = await _userManager.VerifyTwoFactorTokenAsync(
                user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code);
        }

        if (!verified)
        {
            throw new ValidationDomainException("Verification failed.", new Dictionary<string, string[]>
            {
                ["verification"] = ["Provide a valid password or authenticator code to disable MFA."]
            });
        }

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        sessionValidator.InvalidateUser(user.Id);
        await _audit.LogAsync("Auth.MfaDisabled", "User", user.Id.ToString(), cancellationToken: cancellationToken);
        return NoContent();
    }

    [HttpPost("mfa/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> MfaVerify(
        [FromBody] MfaLoginVerifyRequest request,
        [FromServices] IValidator<MfaLoginVerifyRequest> validator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        Guid userId;
        try
        {
            var raw = _mfaProtector.Unprotect(request.MfaToken);
            if (!Guid.TryParse(raw, out userId))
                return Unauthorized(new ProblemDetails { Status = 401, Title = "MFA Invalid", Detail = "MFA session is invalid." });
        }
        catch (CryptographicException)
        {
            return Unauthorized(new ProblemDetails { Status = 401, Title = "MFA Expired", Detail = "MFA session expired or invalid. Please sign in again." });
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled || await _userManager.IsLockedOutAsync(user))
        {
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Authentication Failed", Detail = "Account is inactive, locked, or MFA is not enabled." });
        }

        var code = request.Code.Replace(" ", "").Replace("-", "");
        var isValid = await _userManager.VerifyTwoFactorTokenAsync(
            user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code);

        if (!isValid)
        {
            await _userManager.AccessFailedAsync(user);
            await _audit.LogAsync("Auth.MfaVerifyFailed", "User", user.Id.ToString(),
                organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
                cancellationToken: cancellationToken);
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Invalid Code", Detail = "Invalid authenticator code." });
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return Ok(await IssueAuthSessionAsync(user, cancellationToken));
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        [FromServices] IValidator<ForgotPasswordRequest> validator,
        [FromServices] IEmailSender emailSender,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var normalizedEmail = request.Email.Trim();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is not null && user.IsActive)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var encodedToken = Uri.EscapeDataString(token);
            var encodedEmail = Uri.EscapeDataString(user.Email ?? normalizedEmail);
            var htmlBody = $"<p>Use the following token to reset your RiskOps password:</p><p><code>{System.Net.WebUtility.HtmlEncode(token)}</code></p><p>Reset query: <code>?email={encodedEmail}&amp;token={encodedToken}</code></p>";
            await emailSender.SendEmailAsync(
                user.Email ?? normalizedEmail,
                "RiskOps Password Reset",
                htmlBody,
                cancellationToken);
            await _audit.LogAsync("Auth.PasswordResetRequested", "User", user.Id.ToString(),
                organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
                cancellationToken: cancellationToken);
        }

        return Ok(new { message = "If an account with that email exists, a password reset link has been sent." });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        [FromServices] IValidator<ResetPasswordRequest> validator,
        [FromServices] IUserSessionValidator sessionValidator,
        CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);

        var user = await _userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive)
        {
            throw new ValidationDomainException("Password reset failed.", new Dictionary<string, string[]>
            {
                ["token"] = ["Invalid or expired password reset token."]
            });
        }

        var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            var errors = new Dictionary<string, string[]>
            {
                ["token"] = result.Errors.Select(e => e.Description).ToArray()
            };
            throw new ValidationDomainException("Password reset failed.", errors);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        sessionValidator.InvalidateUser(user.Id);
        var active = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var t in active)
        {
            t.RevokedAt = DateTime.UtcNow;
            t.RevocationReason = "password_reset";
        }
        await _db.SaveChangesAsync(cancellationToken);
        ClearRefreshCookie();

        await _audit.LogAsync("Auth.PasswordResetCompleted", "User", user.Id.ToString(),
            organizationIdOverride: user.OrganizationId, userIdOverride: user.Id, userEmailOverride: user.Email,
            cancellationToken: cancellationToken);
        return NoContent();
    }

    private async Task<AuthUserDto> BuildAuthUserDtoAsync(ApplicationUser user, IReadOnlyList<string> roles, CancellationToken ct)
    {
        var org = await _db.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == user.OrganizationId, ct);

        var assignedFacilities = await _db.FacilityManagers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(fm => fm.OrganizationId == user.OrganizationId && fm.UserId == user.Id)
            .Select(fm => fm.FacilityId)
            .ToListAsync(ct);

        return new AuthUserDto(
            user.Id,
            user.OrganizationId,
            org?.Name ?? string.Empty,
            org?.IsDemoData ?? false,
            user.Email ?? string.Empty,
            user.FullName,
            user.JobTitle,
            roles,
            assignedFacilities,
            user.TwoFactorEnabled);
    }

    /// <summary>
    /// CSRF defense-in-depth for cookie-authenticated endpoints alongside SameSite=Strict:
    /// when a browser supplies an Origin header, require it to match the current host or CORS allowlist.
    /// </summary>
    private void EnsureAllowedOriginIfPresent()
    {
        var origin = Request.Headers.Origin.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(origin)) return;

        var requestOrigin = $"{Request.Scheme}://{Request.Host}";
        var allowed = string.Equals(origin, requestOrigin, StringComparison.OrdinalIgnoreCase)
                      || _corsOptions.AllowedOrigins.Any(o => string.Equals(o.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

        if (!allowed)
            throw new ForbiddenException("Cross-origin request rejected.");
    }

    private void SetRefreshCookie(string rawToken, DateTime expiresAtUtc)
    {
        Response.Cookies.Append(RefreshCookieName, rawToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_env.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Expires = expiresAtUtc,
            Path = "/api/v1/auth"
        });
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_env.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Path = "/api/v1/auth"
        });
    }
}

using System.Security.Claims;
using RiskOps.Application.Abstractions;

namespace RiskOps.Api.Services;

public sealed class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private HttpContext? Context => _httpContextAccessor.HttpContext;
    private ClaimsPrincipal? Principal => Context?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId
    {
        get
        {
            var raw = Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? Principal?.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
        }
    }

    public Guid OrganizationId
    {
        get
        {
            var raw = Principal?.FindFirstValue("org_id");
            return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
        }
    }

    public string? Email =>
        Principal?.FindFirstValue(ClaimTypes.Email)
        ?? Principal?.FindFirstValue("email");

    public string? FullName => Principal?.FindFirstValue(ClaimTypes.Name);

    public IReadOnlyList<string> Roles =>
        Principal?.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct().ToList() ?? [];

    public string? CorrelationId => Context?.Items["CorrelationId"]?.ToString();

    public string? IpAddress => Context?.Connection.RemoteIpAddress?.ToString();

    public bool IsInRole(string role) => Roles.Contains(role, StringComparer.OrdinalIgnoreCase);

    public bool HasAnyRole(params string[] roles) =>
        roles.Any(r => Roles.Contains(r, StringComparer.OrdinalIgnoreCase));
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Infrastructure.Identity;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Tests.Integration;

public sealed class MultiTenantAndRbacNegativeTests : IClassFixture<RiskOpsWebAppFactory>
{
    private readonly RiskOpsWebAppFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public MultiTenantAndRbacNegativeTests(RiskOpsWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> LoginAsAsync(string email, string password)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var auth = await loginResp.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(auth?.AccessToken);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    [Theory]
    [InlineData("/api/v1/facilities")]
    [InlineData("/api/v1/assets")]
    [InlineData("/api/v1/reports/executive-summary")]
    [InlineData("/api/v1/audit-logs/export/csv")]
    public async Task Unauthenticated_ProtectedEndpoints_Return401(string path)
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Theory]
    [InlineData("engineer@apexindustrial.demo")]
    [InlineData("manager@apexindustrial.demo")]
    [InlineData("maintenance@apexindustrial.demo")]
    [InlineData("executive@apexindustrial.demo")]
    public async Task NonAdminRoles_AdminAndAuditEndpoints_Return403(string email)
    {
        var client = await LoginAsAsync(email, RiskOpsWebAppFactory.TestDemoPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/audit-logs/export/csv")).StatusCode);
    }

    [Fact]
    public async Task ManagementReadOnly_WriteEndpoints_Return403()
    {
        var client = await LoginAsAsync("executive@apexindustrial.demo", RiskOpsWebAppFactory.TestDemoPassword);
        var createFac = await client.PostAsJsonAsync("/api/v1/facilities", new
        {
            code = "FAC-RO-1",
            name = "Blocked Facility",
            type = FacilityType.Manufacturing,
            status = FacilityStatus.Active,
            addressLine = "1 Test Rd",
            city = "Pune",
            stateProvince = "MH",
            country = "IN",
            postalCode = "411001",
            floorAreaSqMeters = 1000
        });
        Assert.Equal(HttpStatusCode.Forbidden, createFac.StatusCode);

        var createImp = await client.PostAsJsonAsync("/api/v1/impairments", new
        {
            facilityId = Guid.NewGuid(),
            systemAffected = "Sprinkler",
            reason = "Test",
            precautions = "None",
            fireWatchAssigned = false,
            scheduledStartAt = DateTime.UtcNow,
            expectedRestoreAt = DateTime.UtcNow.AddHours(4),
            activateImmediately = false
        });
        Assert.Equal(HttpStatusCode.Forbidden, createImp.StatusCode);
    }

    [Fact]
    public async Task CrossTenant_OrgBUser_CannotReadOrgAResources()
    {
        Guid orgAFacilityId;
        var orgBEmail = $"orgb-admin-{Guid.NewGuid():N}@othercorp.demo";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var orgA = await db.Organizations.IgnoreQueryFilters().FirstAsync();
            orgAFacilityId = await db.Facilities.IgnoreQueryFilters()
                .Where(f => f.OrganizationId == orgA.Id)
                .Select(f => f.Id)
                .FirstAsync();

            var orgB = new Organization
            {
                Code = $"ORGB-{Guid.NewGuid():N}"[..12],
                Name = "Other Corp",
                Industry = "Manufacturing",
                HeadquartersLocation = "Mumbai",
                IsActive = true
            };
            db.Organizations.Add(orgB);
            await db.SaveChangesAsync();

            var orgBUser = new ApplicationUser
            {
                UserName = orgBEmail,
                Email = orgBEmail,
                EmailConfirmed = true,
                FullName = "Org B Admin",
                OrganizationId = orgB.Id,
                IsActive = true
            };
            var res = await userMgr.CreateAsync(orgBUser, RiskOpsWebAppFactory.TestDemoPassword);
            Assert.True(res.Succeeded);
            await userMgr.AddToRoleAsync(orgBUser, RoleNames.Administrator);
        }

        var orgBClient = await LoginAsAsync(orgBEmail, RiskOpsWebAppFactory.TestDemoPassword);
        var facResp = await orgBClient.GetAsync($"/api/v1/facilities/{orgAFacilityId}");
        Assert.Equal(HttpStatusCode.NotFound, facResp.StatusCode);
    }

    [Fact]
    public async Task Workflow_IllegalTransitionAndStaleRowVersion_ReturnConflict()
    {
        Guid draftInspectionId;
        Guid actionId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
            draftInspectionId = await db.Inspections.IgnoreQueryFilters()
                .Where(i => i.Status == InspectionStatus.Draft)
                .Select(i => i.Id)
                .FirstOrDefaultAsync();
            actionId = await db.CorrectiveActions.IgnoreQueryFilters()
                .Where(a => a.Status != CorrectiveActionStatus.Completed && a.Status != CorrectiveActionStatus.Cancelled)
                .Select(a => a.Id)
                .FirstAsync();
        }

        var engClient = await LoginAsAsync("engineer@apexindustrial.demo", RiskOpsWebAppFactory.TestDemoPassword);
        if (draftInspectionId != Guid.Empty)
        {
            var illegalApprove = await engClient.PostAsJsonAsync($"/api/v1/inspections/{draftInspectionId}/approve", new { reviewNotes = "Skip" });
            Assert.True(
                illegalApprove.StatusCode == HttpStatusCode.Conflict || illegalApprove.StatusCode == HttpStatusCode.BadRequest,
                $"Expected 409 or 400 for illegal Draft->Approve transition, got {illegalApprove.StatusCode}");
        }

        var staleDep = await engClient.PutAsJsonAsync($"/api/v1/actions/{actionId}/dependency", new
        {
            dependsOnActionId = (Guid?)null,
            rowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })
        });
        Assert.Equal(HttpStatusCode.Conflict, staleDep.StatusCode);
    }
}

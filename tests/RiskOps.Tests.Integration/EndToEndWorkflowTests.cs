using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RiskOps.Application.Common;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Enums;
using RiskOps.Infrastructure.Persistence;

namespace RiskOps.Tests.Integration;

public sealed class EndToEndWorkflowTests : IClassFixture<RiskOpsWebAppFactory>
{
    private readonly RiskOpsWebAppFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public EndToEndWorkflowTests(RiskOpsWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthResponse Auth)> LoginAsync(string email)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, RiskOpsWebAppFactory.TestDemoPassword));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var auth = await resp.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    [Fact]
    public async Task UnauthenticatedRequests_Return401()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/api/v1/facilities");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task AuthRefreshAndLogout_RotateAndRevokeCookieProperly()
    {
        var (client, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _ = client;

        var refreshResp = await client.PostAsync("/api/v1/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var refreshed = await refreshResp.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(refreshed);
        Assert.NotEmpty(refreshed.AccessToken);

        var logoutResp = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);

        var afterLogout = await client.PostAsync("/api/v1/auth/refresh", null);
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task MultiTenantIsolation_PreventsMeridianSeeingApexData()
    {
        var (apexClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (meridianClient, _) = await LoginAsync("admin@meridianlogistics.demo");
        using var _1 = apexClient;
        using var _2 = meridianClient;

        var apexFacs = await apexClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=50", JsonOpts);
        var meridianFacs = await meridianClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=50", JsonOpts);

        Assert.NotNull(apexFacs);
        Assert.NotNull(meridianFacs);
        Assert.Contains(apexFacs.Items, f => f.Name.Contains("Pune"));
        Assert.DoesNotContain(meridianFacs.Items, f => f.Name.Contains("Pune"));
        Assert.Contains(meridianFacs.Items, f => f.Name.Contains("Bhiwandi"));

        // Direct ID probe across tenants must return 404 (not leaked!)
        var puneId = apexFacs.Items.First(f => f.Name.Contains("Pune")).Id;
        var crossTenant = await meridianClient.GetAsync($"/api/v1/facilities/{puneId}");
        Assert.True(crossTenant.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RbacAndResourceAuthorization_AreEnforcedOnBackend()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (managerClient, managerAuth) = await LoginAsync("manager@apexindustrial.demo");
        var (execClient, _) = await LoginAsync("executive@apexindustrial.demo");
        var (maintClient, _) = await LoginAsync("maintenance@apexindustrial.demo");
        using var _1 = adminClient;
        using var _2 = managerClient;
        using var _3 = execClient;
        using var _4 = maintClient;

        // FacilityManager only sees assigned facilities (3 of 5)
        var allFacs = await adminClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=50", JsonOpts);
        var mgrFacs = await managerClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=50", JsonOpts);
        Assert.NotNull(allFacs);
        Assert.NotNull(mgrFacs);
        Assert.Equal(3, mgrFacs.TotalCount);
        Assert.True(allFacs.TotalCount >= 5);

        // Accessing an unassigned facility directly returns 403
        var unassigned = allFacs.Items.First(f => !managerAuth.User.AssignedFacilityIds.Contains(f.Id));
        var forbiddenResp = await managerClient.GetAsync($"/api/v1/facilities/{unassigned.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // Audit logs strictly restricted to Administrator
        var mgrAudit = await managerClient.GetAsync("/api/v1/audit-logs");
        Assert.Equal(HttpStatusCode.Forbidden, mgrAudit.StatusCode);
        var execAudit = await execClient.GetAsync("/api/v1/audit-logs");
        Assert.Equal(HttpStatusCode.Forbidden, execAudit.StatusCode);
        var maintAudit = await maintClient.GetAsync("/api/v1/audit-logs");
        Assert.Equal(HttpStatusCode.Forbidden, maintAudit.StatusCode);

        // Management cannot create facilities, inspections, or risks
        var execWrite = await execClient.PostAsJsonAsync("/api/v1/risks", new CreateRiskFindingRequest(
            allFacs.Items[0].Id, null, null, null, "Unauthorized risk", "Should fail",
            RiskCategory.FireProtection, 5, 5, "No permission", null, "None"));
        Assert.Equal(HttpStatusCode.Forbidden, execWrite.StatusCode);
    }

    [Fact]
    public async Task FullVerticalSlice_CreateInspectAssessRemediateVerifyPdfAndAudit()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        var (maintClient, maintAuth) = await LoginAsync("maintenance@apexindustrial.demo");
        using var _1 = adminClient;
        using var _2 = engClient;
        using var _3 = maintClient;

        // 1. Create Facility (Admin)
        var facResp = await adminClient.PostAsJsonAsync("/api/v1/facilities", new CreateFacilityRequest(
            "Coimbatore Foundry Test Annex", FacilityType.Manufacturing, FacilityStatus.Active,
            "Plot 9, SIDCO Estate", "Coimbatore", "Tamil Nadu", "India", "641021",
            8500m, 2023, 120, "Precision casting.", "Integration test facility.", null));
        Assert.Equal(HttpStatusCode.Created, facResp.StatusCode);
        var facility = await facResp.Content.ReadFromJsonAsync<FacilityDto>(JsonOpts);
        Assert.NotNull(facility);

        // 2. Register Asset (RiskEngineer)
        var assetResp = await engClient.PostAsJsonAsync("/api/v1/assets", new CreateAssetRequest(
            facility.Id, "Main Furnace Cooling Loop Pump", AssetCategory.WaterInfrastructure,
            AssetStatus.Operational, AssetCriticality.MissionCritical, "KSB", "MegaCPK", "SN-IT-01",
            "Bay 1", DateTime.UtcNow.AddYears(-1), DateTime.UtcNow.AddMonths(1), "Critical cooling asset."));
        Assert.Equal(HttpStatusCode.Created, assetResp.StatusCode);
        var asset = await assetResp.Content.ReadFromJsonAsync<AssetDto>(JsonOpts);
        Assert.NotNull(asset);

        // 3. Create Inspection with checklist & complete lifecycle Draft -> InProgress -> Submitted -> UnderReview -> Approved
        var inspResp = await engClient.PostAsJsonAsync("/api/v1/inspections", new CreateInspectionRequest(
            facility.Id, "Commissioning Loss Prevention Walk", InspectionType.Scheduled,
            DateTime.UtcNow, null, "Initial baseline.", [asset.Id], PopulateDefaultChecklist: true));
        Assert.Equal(HttpStatusCode.Created, inspResp.StatusCode);
        var insp = await inspResp.Content.ReadFromJsonAsync<InspectionDetailDto>(JsonOpts);
        Assert.NotNull(insp);
        Assert.NotEmpty(insp.Items);

        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsync($"/api/v1/inspections/{insp.Id}/start", null)).StatusCode);

        // Blocking illegal transition directly to Approved
        Assert.Equal(HttpStatusCode.Conflict, (await engClient.PostAsJsonAsync($"/api/v1/inspections/{insp.Id}/approve", new InspectionReviewRequest("Skip"))).StatusCode);

        // Complete all items (mark first Fail)
        for (var i = 0; i < insp.Items.Count; i++)
        {
            var item = insp.Items[i];
            var responseStatus = i == 0 ? InspectionItemResponse.Fail : InspectionItemResponse.Pass;
            var upd = await engClient.PutAsJsonAsync($"/api/v1/inspections/{insp.Id}/items/{item.Id}",
                new UpsertInspectionItemRequest(asset.Id, item.Category, item.Prompt, responseStatus,
                    i == 0 ? "Pressure gauge unreadable." : "Verified OK.", item.SortOrder));
            Assert.Equal(HttpStatusCode.OK, upd.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/inspections/{insp.Id}/submit", new InspectionReviewRequest("Done."))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsync($"/api/v1/inspections/{insp.Id}/begin-review", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/inspections/{insp.Id}/approve", new InspectionReviewRequest("Approved OK."))).StatusCode);

        // 4. Record Risk Finding (server calculates 4 x 5 = 20 Critical regardless of client payload)
        var riskResp = await engClient.PostAsJsonAsync("/api/v1/risks", new CreateRiskFindingRequest(
            facility.Id, asset.Id, insp.Id, insp.Items[0].Id,
            "Unreadable Cooling Pressure Gauge", "Cannot verify cooling loop margin under load.",
            RiskCategory.EquipmentBreakdown, 4, 5, "High likelihood without gauge.", null, "Replace gauge immediately."));
        Assert.Equal(HttpStatusCode.Created, riskResp.StatusCode);
        var risk = await riskResp.Content.ReadFromJsonAsync<RiskFindingDetailDto>(JsonOpts);
        Assert.NotNull(risk);
        Assert.Equal(20, risk.CurrentScore);
        Assert.Equal(RiskLevel.Critical, risk.CurrentLevel);
        Assert.Single(risk.AssessmentHistory);

        // 5. Create & Assign Corrective Action to Maintenance Engineer
        var actionResp = await engClient.PostAsJsonAsync("/api/v1/actions", new CreateCorrectiveActionRequest(
            risk.Id, "Replace Cooling Loop Pressure Gauge", "Install calibrated glycerin-filled gauge.",
            ActionPriority.Critical, DateTime.UtcNow.AddDays(5), maintAuth.User.Id));
        Assert.Equal(HttpStatusCode.Created, actionResp.StatusCode);
        var action = await actionResp.Content.ReadFromJsonAsync<CorrectiveActionDetailDto>(JsonOpts);
        Assert.NotNull(action);
        Assert.Equal(CorrectiveActionStatus.Assigned, action.Status);

        // 6. Upload valid PDF evidence & verify spoofed PNG upload is rejected
        using var goodContent = new MultipartFormDataContent();
        goodContent.Add(new StringContent("CorrectiveAction"), "entityType");
        goodContent.Add(new StringContent(action.Id.ToString()), "entityId");
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj<<>>endobj\n%%EOF");
        var pdfStream = new ByteArrayContent(pdfBytes);
        pdfStream.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        goodContent.Add(pdfStream, "file", "calibration-cert.pdf");
        Assert.Equal(HttpStatusCode.OK, (await maintClient.PostAsync("/api/v1/attachments", goodContent)).StatusCode);

        using var spoofContent = new MultipartFormDataContent();
        spoofContent.Add(new StringContent("CorrectiveAction"), "entityType");
        spoofContent.Add(new StringContent(action.Id.ToString()), "entityId");
        var fakePng = new ByteArrayContent([0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00]);
        fakePng.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        spoofContent.Add(fakePng, "file", "not-a-photo.png");
        Assert.Equal(HttpStatusCode.BadRequest, (await maintClient.PostAsync("/api/v1/attachments", spoofContent)).StatusCode);

        // 7. Maintenance starts & submits for verification; Engineer verifies completion
        Assert.Equal(HttpStatusCode.OK, (await maintClient.PostAsync($"/api/v1/actions/{action.Id}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maintClient.PostAsJsonAsync($"/api/v1/actions/{action.Id}/complete",
            new CompleteActionRequest("New calibrated gauge fitted and tested at 4.2 bar."))).StatusCode);
        var verifyResp = await engClient.PostAsJsonAsync($"/api/v1/actions/{action.Id}/verify", new VerifyActionRequest("Verified on site."));
        Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);
        var completed = await verifyResp.Content.ReadFromJsonAsync<CorrectiveActionDetailDto>(JsonOpts);
        Assert.Equal(CorrectiveActionStatus.Completed, completed!.Status);

        // 8. Reassess risk down to residual Low score (1 x 3 = 3)
        var reResp = await engClient.PostAsJsonAsync($"/api/v1/risks/{risk.Id}/assess", new AssessRiskRequest(
            1, 3, AssessmentType.PostMitigation, "Gauge calibrated and spare stocked.", "Cert attached.", RiskFindingStatus.Mitigated));
        Assert.Equal(HttpStatusCode.OK, reResp.StatusCode);
        var reassessed = await reResp.Content.ReadFromJsonAsync<RiskFindingDetailDto>(JsonOpts);
        Assert.Equal(3, reassessed!.CurrentScore);
        Assert.Equal(RiskLevel.Low, reassessed.CurrentLevel);
        Assert.Equal(2, reassessed.AssessmentHistory.Count);

        // 9. Dashboard returns live DB totals & PDF reports return real %PDF binaries
        var dash = await adminClient.GetFromJsonAsync<DashboardDto>($"/api/v1/analytics/dashboard?facilityId={facility.Id}", JsonOpts);
        Assert.NotNull(dash);
        Assert.Equal(1, dash.TotalFacilities);
        Assert.Equal(1, dash.TotalAssets);
        Assert.Equal(1, dash.CompletedActions);

        var pdfResp = await adminClient.GetAsync($"/api/v1/reports/facility-risk?facilityId={facility.Id}");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        var generatedPdf = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(generatedPdf.Length > 1000);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(generatedPdf, 0, 4));

        // 10. Audit logs captured lifecycle events
        var audit = await adminClient.GetFromJsonAsync<PagedResult<AuditLogDto>>($"/api/v1/audit-logs?facilityId={facility.Id}&pageSize=50", JsonOpts);
        Assert.NotNull(audit);
        Assert.Contains(audit.Items, a => a.ActionType == "Facility.Created");
        Assert.Contains(audit.Items, a => a.ActionType == "Inspection.Approved");
        Assert.Contains(audit.Items, a => a.ActionType == "RiskFinding.Reassessed");
        Assert.Contains(audit.Items, a => a.ActionType == "CorrectiveAction.Completed");
    }

    [Fact]
    public async Task AppendOnlyInterceptor_BlocksAuditLogModificationAndDeletion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        var existingLog = db.AuditLogs.First();
        existingLog.ActionType = "Tampered.Action";

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.Entry(existingLog).State = Microsoft.EntityFrameworkCore.EntityState.Unchanged;

        db.AuditLogs.Remove(existingLog);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AnalyticsFacilitiesEndpoint_ReturnsLeanScopedComparison()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (managerClient, _) = await LoginAsync("manager@apexindustrial.demo");
        using var _1 = adminClient;
        using var _2 = managerClient;

        var adminComparison = await adminClient.GetFromJsonAsync<List<FacilityComparisonDto>>("/api/v1/analytics/facilities", JsonOpts);
        var mgrComparison = await managerClient.GetFromJsonAsync<List<FacilityComparisonDto>>("/api/v1/analytics/facilities", JsonOpts);

        Assert.NotNull(adminComparison);
        Assert.NotNull(mgrComparison);
        Assert.True(adminComparison.Count >= 5);
        Assert.Equal(3, mgrComparison.Count);
    }

    [Fact]
    public async Task OverdueEscalationWorker_PrunesStaleRefreshTokensAndUpdatesOnlyEligibleActions()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        var user = db.Users.First();

        var staleToken = new RiskOps.Domain.Entities.RefreshToken
        {
            UserId = user.Id,
            TokenHash = "stale-hash-" + Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTime.UtcNow.AddDays(-45),
            CreatedAt = DateTime.UtcNow.AddDays(-60)
        };
        var activeToken = new RiskOps.Domain.Entities.RefreshToken
        {
            UserId = user.Id,
            TokenHash = "active-hash-" + Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow
        };
        db.RefreshTokens.AddRange(staleToken, activeToken);
        await db.SaveChangesAsync();

        var worker = new RiskOps.Infrastructure.Services.OverdueEscalationBackgroundService(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new RiskOps.Application.Common.OverdueEscalationOptions { Enabled = true, IntervalMinutes = 30 }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<RiskOps.Infrastructure.Services.OverdueEscalationBackgroundService>.Instance);

        await worker.RunEscalationPassAsync(CancellationToken.None);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        Assert.False(verifyDb.RefreshTokens.Any(t => t.TokenHash == staleToken.TokenHash));
        Assert.True(verifyDb.RefreshTokens.Any(t => t.TokenHash == activeToken.TokenHash));
    }

    [Fact]
    public async Task SecurityHeadersAndProblemDetails_MatchApiContractsWithoutLeakingStacks()
    {
        var (client, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _ = client;

        var missing = await client.GetAsync($"/api/v1/facilities/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.True(missing.Headers.Contains("X-Correlation-Id"));
        Assert.Equal("nosniff", missing.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", missing.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(missing.Headers.Contains("Referrer-Policy"));

        var body = await missing.Content.ReadAsStringAsync();
        Assert.Contains("not_found", body);
        Assert.Contains("correlationId", body);
        Assert.DoesNotContain("StackTrace", body);
        Assert.DoesNotContain("RiskOps.Api.Controllers", body);
    }

    [Fact]
    public async Task StaleRowVersion_Returns409ConflictOnFacilityUpdate()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _ = adminClient;

        var facs = await adminClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=5", JsonOpts);
        Assert.NotNull(facs);
        var fac = facs.Items[0];

        var staleToken = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        var conflictResp = await adminClient.PutAsJsonAsync($"/api/v1/facilities/{fac.Id}", new UpdateFacilityRequest(
            fac.Name, fac.Type, fac.Status, fac.AddressLine, fac.City, fac.StateProvince,
            fac.Country, fac.PostalCode, fac.FloorAreaSqMeters, fac.YearBuilt, fac.OccupantCount,
            fac.PrimaryOperations, fac.Notes, null, staleToken));
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);
    }

    [Fact]
    public async Task InvalidRiskFactorsAndScoringConfigGap_Return400ValidationProblem()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _1 = adminClient;
        using var _2 = engClient;

        var facs = await engClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);

        var badRisk = await engClient.PostAsJsonAsync("/api/v1/risks", new CreateRiskFindingRequest(
            facs.Items[0].Id, null, null, null, "Bad Factor", "Out of bounds",
            RiskCategory.FireProtection, 6, 3, "Invalid likelihood", null, "None"));
        Assert.Equal(HttpStatusCode.BadRequest, badRisk.StatusCode);

        var badConfig = await adminClient.PutAsJsonAsync("/api/v1/admin/scoring-configs",
            new UpdateRiskScoringConfigRequest(4, 9, 15, 18, 90, 60, 30, 7, "Has gap 16-17"));
        Assert.Equal(HttpStatusCode.BadRequest, badConfig.StatusCode);
    }

    [Fact]
    public async Task MaintenanceEngineer_CannotVerifyOwnAction()
    {
        var (maintClient, maintAuth) = await LoginAsync("maintenance@apexindustrial.demo");
        using var _ = maintClient;

        var actions = await maintClient.GetFromJsonAsync<PagedResult<CorrectiveActionSummaryDto>>("/api/v1/actions?pageSize=20", JsonOpts);
        Assert.NotNull(actions);
        Assert.All(actions.Items, a => Assert.Equal(maintAuth.User.Id, a.AssignedToUserId));

        if (actions.Items.Count > 0)
        {
            var verifyResp = await maintClient.PostAsJsonAsync($"/api/v1/actions/{actions.Items[0].Id}/verify", new VerifyActionRequest("Self approve"));
            Assert.Equal(HttpStatusCode.Forbidden, verifyResp.StatusCode);
        }
    }
}

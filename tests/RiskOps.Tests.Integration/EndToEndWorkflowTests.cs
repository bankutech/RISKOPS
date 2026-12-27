using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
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
        Assert.NotNull(managerAuth.User);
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
        Assert.NotNull(maintAuth.User);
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
        Assert.NotNull(maintAuth.User);
        Assert.All(actions.Items, a => Assert.Equal(maintAuth.User.Id, a.AssignedToUserId));

        if (actions.Items.Count > 0)
        {
            var verifyResp = await maintClient.PostAsJsonAsync($"/api/v1/actions/{actions.Items[0].Id}/verify", new VerifyActionRequest("Self approve"));
            Assert.Equal(HttpStatusCode.Forbidden, verifyResp.StatusCode);
        }
    }

    [Fact]
    public async Task IdempotencyKey_ReplaysCreatedRiskWithoutCreatingDuplicate()
    {
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _ = engClient;

        var facs = await engClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);

        var key = $"risk-idem-{Guid.NewGuid():N}";
        var payload = new CreateRiskFindingRequest(
            facs.Items[0].Id, null, null, null,
            "Idempotency Test Finding", "Verifies replay safety.",
            RiskCategory.FireProtection, 3, 4, "Initial rationale.", null, "Test action.");

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/risks") { Content = JsonContent.Create(payload) };
        req1.Headers.Add("Idempotency-Key", key);
        var resp1 = await engClient.SendAsync(req1);
        Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
        var first = await resp1.Content.ReadFromJsonAsync<RiskFindingDetailDto>(JsonOpts);
        Assert.NotNull(first);

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/risks") { Content = JsonContent.Create(payload) };
        req2.Headers.Add("Idempotency-Key", key);
        var resp2 = await engClient.SendAsync(req2);
        Assert.Equal(HttpStatusCode.Created, resp2.StatusCode);
        Assert.True(resp2.Headers.Contains("X-Idempotent-Replay"));
        var second = await resp2.Content.ReadFromJsonAsync<RiskFindingDetailDto>(JsonOpts);
        Assert.NotNull(second);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.FindingCode, second.FindingCode);

        // Overlong key rejected with 400
        using var badReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/risks") { Content = JsonContent.Create(payload) };
        badReq.Headers.Add("Idempotency-Key", new string('x', 129));
        Assert.Equal(HttpStatusCode.BadRequest, (await engClient.SendAsync(badReq)).StatusCode);
    }

    [Fact]
    public async Task OpenApiDocument_IncludesBearerSchemeAndProtectedOperationRequirements()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.True(root.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));

        var facGet = root.GetProperty("paths").GetProperty("/api/v1/facilities").GetProperty("get");
        Assert.True(facGet.TryGetProperty("security", out var facSec));
        Assert.Contains("Bearer", facSec.ToString());

        var loginPost = root.GetProperty("paths").GetProperty("/api/v1/auth/login").GetProperty("post");
        Assert.False(loginPost.TryGetProperty("security", out _));
    }

    [Fact]
    public async Task ChangePassword_RevokesOldTokensAndEnforcesNewPassword()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _1 = adminClient;

        var email = $"pwtest-{Guid.NewGuid():N}@apexindustrial.demo";
        var initialPw = RiskOpsWebAppFactory.TestDemoPassword;
        var newPw = "Updated#Pass9876!";

        var createUserResp = await adminClient.PostAsJsonAsync("/api/v1/admin/users",
            new CreateUserRequest(email, "Password Test User", "Engineer", initialPw, [RoleNames.RiskEngineer], []));
        Assert.Equal(HttpStatusCode.Created, createUserResp.StatusCode);

        var userClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var _2 = userClient;
        var login1 = await userClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, initialPw));
        Assert.Equal(HttpStatusCode.OK, login1.StatusCode);
        var auth1 = await login1.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth1!.AccessToken);

        // Save refresh cookie before change-password clears it
        var setCookie = login1.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("riskops_refresh="));
        var oldCookiePair = setCookie.Split(';', 2)[0];

        var changeResp = await userClient.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(initialPw, newPw));
        Assert.Equal(HttpStatusCode.NoContent, changeResp.StatusCode);

        // Old refresh token must be revoked on the server
        using var replayClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var refreshReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        refreshReq.Headers.Add("Cookie", oldCookiePair);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replayClient.SendAsync(refreshReq)).StatusCode);

        // Old password fails, new password succeeds
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await replayClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, initialPw))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await replayClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, newPw))).StatusCode);
    }

    [Fact]
    public async Task AssetUpdateAndDelete_EnforceConcurrencyAndCleanRemoval()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _ = adminClient;

        var facResp = await adminClient.PostAsJsonAsync("/api/v1/facilities", new CreateFacilityRequest(
            "Temporary Test Depot", FacilityType.Warehouse, FacilityStatus.Active,
            "1 Test Way", "Pune", "Maharashtra", "India", "411001", 1000m, 2024, 10, null, null, null));
        Assert.Equal(HttpStatusCode.Created, facResp.StatusCode);
        var fac = await facResp.Content.ReadFromJsonAsync<FacilityDto>(JsonOpts);

        var assetResp = await adminClient.PostAsJsonAsync("/api/v1/assets", new CreateAssetRequest(
            fac!.Id, "Spare Jockey Pump", AssetCategory.FireProtection, AssetStatus.Operational,
            AssetCriticality.Medium, "Grundfos", "CR-10", "SN-TMP-1", "Pump House", null, null, null));
        Assert.Equal(HttpStatusCode.Created, assetResp.StatusCode);
        var asset = await assetResp.Content.ReadFromJsonAsync<AssetDto>(JsonOpts);

        var staleToken = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        var conflictResp = await adminClient.PutAsJsonAsync($"/api/v1/assets/{asset!.Id}", new UpdateAssetRequest(
            "Updated Pump", asset.Category, asset.Status, asset.Criticality,
            asset.Manufacturer, asset.Model, asset.SerialNumber, asset.LocationWithinFacility,
            null, null, null, staleToken));
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);

        var okResp = await adminClient.PutAsJsonAsync($"/api/v1/assets/{asset.Id}", new UpdateAssetRequest(
            "Updated Pump", asset.Category, AssetStatus.Degraded, asset.Criticality,
            asset.Manufacturer, asset.Model, asset.SerialNumber, asset.LocationWithinFacility,
            null, null, "Vibration check pending.", asset.RowVersion));
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"/api/v1/assets/{asset.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"/api/v1/facilities/{fac.Id}")).StatusCode);
    }

    [Fact]
    public async Task OverdueEscalationWorker_PrunesExpiredIdempotencyRecords()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        var orgId = db.Organizations.First().Id;
        var userId = db.Users.First().Id;

        var oldKey = $"old-{Guid.NewGuid():N}";
        var freshKey = $"fresh-{Guid.NewGuid():N}";
        db.IdempotencyRecords.AddRange(
            new RiskOps.Domain.Entities.IdempotencyRecord
            {
                OrganizationId = orgId, UserId = userId, RouteKey = "POST:/api/v1/risks",
                IdempotencyKey = oldKey, StatusCode = 201, ResponseJson = "{}",
                CreatedAt = DateTime.UtcNow.AddHours(-30)
            },
            new RiskOps.Domain.Entities.IdempotencyRecord
            {
                OrganizationId = orgId, UserId = userId, RouteKey = "POST:/api/v1/risks",
                IdempotencyKey = freshKey, StatusCode = 201, ResponseJson = "{}",
                CreatedAt = DateTime.UtcNow.AddHours(-1)
            });
        await db.SaveChangesAsync();

        var worker = new RiskOps.Infrastructure.Services.OverdueEscalationBackgroundService(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new OverdueEscalationOptions { Enabled = true, IntervalMinutes = 30 }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<RiskOps.Infrastructure.Services.OverdueEscalationBackgroundService>.Instance);
        await worker.RunEscalationPassAsync(CancellationToken.None);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        Assert.False(verifyDb.IdempotencyRecords.IgnoreQueryFilters().Any(r => r.IdempotencyKey == oldKey));
        Assert.True(verifyDb.IdempotencyRecords.IgnoreQueryFilters().Any(r => r.IdempotencyKey == freshKey));
    }

    [Fact]
    public async Task HealthProbes_ReturnSafeJsonWithoutSensitiveDetails()
    {
        using var client = _factory.CreateClient();
        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        var liveBody = await live.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":\"Healthy\"", liveBody);
        Assert.DoesNotContain("ConnectionString", liveBody);
        Assert.DoesNotContain("Server=", liveBody);

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        var readyBody = await ready.Content.ReadAsStringAsync();
        Assert.Contains("\"name\":\"database\"", readyBody);
        Assert.DoesNotContain("Password", readyBody);
    }

    [Fact]
    public async Task MaintenanceEngineer_CannotUploadAttachmentToFacilityOrRiskFinding()
    {
        var (maintClient, _) = await LoginAsync("maintenance@apexindustrial.demo");
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _1 = maintClient;
        using var _2 = adminClient;

        var actions = await maintClient.GetFromJsonAsync<PagedResult<CorrectiveActionSummaryDto>>("/api/v1/actions?pageSize=1", JsonOpts);
        Assert.NotNull(actions);
        Assert.NotEmpty(actions.Items);
        var facId = actions.Items[0].FacilityId;
        var riskId = actions.Items[0].RiskFindingId;

        using var facForm = new MultipartFormDataContent();
        facForm.Add(new StringContent("Facility"), "entityType");
        facForm.Add(new StringContent(facId.ToString()), "entityId");
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj<<>>endobj\n%%EOF");
        var part1 = new ByteArrayContent(pdfBytes);
        part1.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        facForm.Add(part1, "file", "unauthorized.pdf");
        Assert.Equal(HttpStatusCode.Forbidden, (await maintClient.PostAsync("/api/v1/attachments", facForm)).StatusCode);

        using var riskForm = new MultipartFormDataContent();
        riskForm.Add(new StringContent("RiskFinding"), "entityType");
        riskForm.Add(new StringContent(riskId.ToString()), "entityId");
        var part2 = new ByteArrayContent(pdfBytes);
        part2.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        riskForm.Add(part2, "file", "unauthorized-risk.pdf");
        Assert.Equal(HttpStatusCode.Forbidden, (await maintClient.PostAsync("/api/v1/attachments", riskForm)).StatusCode);
    }

    [Fact]
    public async Task RefreshTokenReuse_RevokesAllSessionsAndLogsSecurityAuditEvent()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _1 = adminClient;

        var email = $"reuse-{Guid.NewGuid():N}@apexindustrial.demo";
        var pw = RiskOpsWebAppFactory.TestDemoPassword;
        var createResp = await adminClient.PostAsJsonAsync("/api/v1/admin/users",
            new CreateUserRequest(email, "Reuse Test User", "Engineer", pw, [RoleNames.RiskEngineer], []));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        using var loginClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var loginResp = await loginClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, pw));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var originalCookie = loginResp.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("riskops_refresh=")).Split(';', 2)[0];

        // First rotation succeeds and yields a new cookie
        using var rot1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        rot1.Headers.Add("Cookie", originalCookie);
        var rot1Resp = await loginClient.SendAsync(rot1);
        Assert.Equal(HttpStatusCode.OK, rot1Resp.StatusCode);
        var rotatedCookie = rot1Resp.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("riskops_refresh=")).Split(';', 2)[0];

        // Replaying the revoked original cookie triggers reuse detection and revokes the new token too
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        replay.Headers.Add("Cookie", originalCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await loginClient.SendAsync(replay)).StatusCode);

        using var checkNew = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        checkNew.Headers.Add("Cookie", rotatedCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await loginClient.SendAsync(checkNew)).StatusCode);

        var logs = await adminClient.GetFromJsonAsync<PagedResult<AuditLogDto>>("/api/v1/audit-logs?actionType=RefreshTokenReuseDetected", JsonOpts);
        Assert.NotNull(logs);
        Assert.Contains(logs.Items, l => l.UserEmail == email);
    }

    [Fact]
    public async Task CrossOriginRefreshAndLogout_AreRejectedWith403()
    {
        using var client = _factory.CreateClient();
        using var refreshReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        refreshReq.Headers.Add("Origin", "https://attacker.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(refreshReq)).StatusCode);

        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        logoutReq.Headers.Add("Origin", "https://attacker.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(logoutReq)).StatusCode);
    }

    [Fact]
    public async Task InvertedDateRangeAndOversizedAssetList_Return400()
    {
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _ = engClient;

        var from = "2026-12-01T00:00:00Z";
        var to = "2026-01-01T00:00:00Z";
        Assert.Equal(HttpStatusCode.BadRequest, (await engClient.GetAsync($"/api/v1/analytics/dashboard?fromUtc={from}&toUtc={to}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await engClient.GetAsync($"/api/v1/reports/facility-risk?fromUtc={from}&toUtc={to}")).StatusCode);

        var facs = await engClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);
        var tooManyAssets = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();
        var badInsp = await engClient.PostAsJsonAsync("/api/v1/inspections", new CreateInspectionRequest(
            facs.Items[0].Id, "Oversized Asset List", InspectionType.Scheduled,
            DateTime.UtcNow, null, null, tooManyAssets, false));
        Assert.Equal(HttpStatusCode.BadRequest, badInsp.StatusCode);
    }

    [Fact]
    public async Task LocalFileStorageService_BlocksSiblingPrefixAndTraversalKeys()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"riskops-stor-{Guid.NewGuid():N}");
        try
        {
            var svc = new RiskOps.Infrastructure.Services.LocalFileStorageService(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { LocalBasePath = tempDir }));

            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.OpenReadAsync("../uploads_evil/secret.pdf"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.OpenReadAsync($"..{Path.DirectorySeparatorChar}{Path.GetFileName(tempDir)}_evil{Path.DirectorySeparatorChar}x.pdf"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DeleteAsync(Path.Combine(Path.GetTempPath(), "outside.pdf")));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Notifications_PreferencesAndAnnouncements_EnforceTenantAndRoleIsolation()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        var (maintClient, _) = await LoginAsync("maintenance@apexindustrial.demo");
        var (meridianClient, _) = await LoginAsync("admin@meridianlogistics.demo");
        using var _1 = adminClient;
        using var _2 = engClient;
        using var _3 = maintClient;
        using var _4 = meridianClient;

        // Non-admin cannot broadcast org announcements
        var forbidden = await engClient.PostAsJsonAsync("/api/v1/notifications/announcements",
            new BroadcastAnnouncementRequest("Unauthorized", "Should fail", NotificationSeverity.Info, "/"));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // Rejects external / protocol-relative linkUrl (open-redirect hardening)
        var badLink = await adminClient.PostAsJsonAsync("/api/v1/notifications/announcements",
            new BroadcastAnnouncementRequest("Bad Link", "Unsafe URL", NotificationSeverity.Info, "https://evil.example"));
        Assert.Equal(HttpStatusCode.BadRequest, badLink.StatusCode);

        // Maintenance engineer opts out of announcements
        var prefResp = await maintClient.PutAsJsonAsync("/api/v1/notifications/preferences",
            new UpdateNotificationPreferenceRequest(true, true, true, false));
        Assert.Equal(HttpStatusCode.OK, prefResp.StatusCode);

        // Admin broadcasts announcement
        var title = $"Monsoon Drill {Guid.NewGuid():N}"[..28];
        var broadcastResp = await adminClient.PostAsJsonAsync("/api/v1/notifications/announcements",
            new BroadcastAnnouncementRequest(title, "Prepare flood barriers.", NotificationSeverity.Warning, "/inspections"));
        Assert.Equal(HttpStatusCode.OK, broadcastResp.StatusCode);

        var engNotifs = await engClient.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?pageSize=20", JsonOpts);
        Assert.NotNull(engNotifs);
        var delivered = engNotifs.Items.FirstOrDefault(n => n.Title == title);
        Assert.NotNull(delivered);
        Assert.False(delivered.IsRead);

        // Opted-out user did NOT receive announcement
        var maintNotifs = await maintClient.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?pageSize=20", JsonOpts);
        Assert.NotNull(maintNotifs);
        Assert.DoesNotContain(maintNotifs.Items, n => n.Title == title);

        // Meridian tenant CANNOT see Apex notifications or mark them read
        var meridianNotifs = await meridianClient.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?pageSize=20", JsonOpts);
        Assert.NotNull(meridianNotifs);
        Assert.DoesNotContain(meridianNotifs.Items, n => n.Title == title);
        Assert.Equal(HttpStatusCode.NotFound,
            (await meridianClient.PostAsync($"/api/v1/notifications/{delivered.Id}/read", null)).StatusCode);

        // Engineer marks own notification read
        var markResp = await engClient.PostAsync($"/api/v1/notifications/{delivered.Id}/read", null);
        Assert.Equal(HttpStatusCode.OK, markResp.StatusCode);
        var readDto = await markResp.Content.ReadFromJsonAsync<NotificationDto>(JsonOpts);
        Assert.NotNull(readDto);
        Assert.True(readDto.IsRead);
    }

    [Fact]
    public async Task CustomInspectionTemplate_AndRecurrence_SpawnsNextDraftOnApprove()
    {
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _ = engClient;

        var tplResp = await engClient.PostAsJsonAsync("/api/v1/inspections/templates",
            new UpsertInspectionTemplateRequest(
                $"Custom Hydrant Check {Guid.NewGuid():N}"[..36],
                InspectionType.Scheduled,
                "Test reusable hydrant checklist",
                true,
                [new UpsertInspectionTemplateItemRequest(RiskCategory.FireProtection, "Confirm hydrant static pressure meets minimum.", 1)]));
        Assert.Equal(HttpStatusCode.Created, tplResp.StatusCode);
        var template = await tplResp.Content.ReadFromJsonAsync<InspectionTemplateDto>(JsonOpts);
        Assert.NotNull(template);

        var facs = await engClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);

        var scheduledDate = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var createResp = await engClient.PostAsJsonAsync("/api/v1/inspections", new CreateInspectionRequest(
            facs.Items[0].Id, "Recurring Hydrant Survey", InspectionType.Scheduled,
            scheduledDate, null, "Hydrant loop", null, false, template.Id, 90));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var insp = await createResp.Content.ReadFromJsonAsync<InspectionDetailDto>(JsonOpts);
        Assert.NotNull(insp);
        Assert.Equal(template.Id, insp.TemplateId);
        Assert.Equal(90, insp.RecurrenceIntervalDays);
        Assert.Single(insp.Items);

        // Start, pass item, submit, begin-review, approve
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsync($"/api/v1/inspections/{insp.Id}/start", null)).StatusCode);
        var item = insp.Items[0];
        Assert.Equal(HttpStatusCode.OK, (await engClient.PutAsJsonAsync($"/api/v1/inspections/{insp.Id}/items/{item.Id}",
            new UpsertInspectionItemRequest(null, item.Category, item.Prompt, InspectionItemResponse.Pass, "Pressure nominal", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/inspections/{insp.Id}/submit", new InspectionReviewRequest("Ready"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsync($"/api/v1/inspections/{insp.Id}/begin-review", null)).StatusCode);

        var approveResp = await engClient.PostAsJsonAsync($"/api/v1/inspections/{insp.Id}/approve", new InspectionReviewRequest("Approved"));
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);
        var approved = await approveResp.Content.ReadFromJsonAsync<InspectionDetailDto>(JsonOpts);
        Assert.NotNull(approved);
        Assert.NotNull(approved.SpawnedNextInspectionId);

        var spawned = await engClient.GetFromJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{approved.SpawnedNextInspectionId}", JsonOpts);
        Assert.NotNull(spawned);
        Assert.Equal(InspectionStatus.Draft, spawned.Status);
        Assert.Equal(scheduledDate.AddDays(90), spawned.ScheduledDate);
        Assert.Single(spawned.Items);
        Assert.Equal(InspectionItemResponse.Pending, spawned.Items[0].Response);
    }

    [Fact]
    public async Task CorrectiveActionDependency_BlocksVerifyUntilPrerequisiteCompletes()
    {
        var (engClient, engAuth) = await LoginAsync("engineer@apexindustrial.demo");
        using var _ = engClient;

        var facs = await engClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);

        var riskResp = await engClient.PostAsJsonAsync("/api/v1/risks", new CreateRiskFindingRequest(
            facs.Items[0].Id, null, null, null, "Dependency Test Finding", "Requires sequenced remediation.",
            RiskCategory.ElectricalHazard, 3, 4, "Two-step isolation and repair.", null, "Isolate then replace."));
        Assert.Equal(HttpStatusCode.Created, riskResp.StatusCode);
        var risk = await riskResp.Content.ReadFromJsonAsync<RiskFindingDetailDto>(JsonOpts);
        Assert.NotNull(risk);

        // Action A (prerequisite)
        Assert.NotNull(engAuth.User);
        var aResp = await engClient.PostAsJsonAsync("/api/v1/actions", new CreateCorrectiveActionRequest(
            risk.Id, "Step A: De-energize feeder", "Isolate circuit.", ActionPriority.High,
            DateTime.UtcNow.AddDays(5), engAuth.User.Id));
        Assert.Equal(HttpStatusCode.Created, aResp.StatusCode);
        var actionA = await aResp.Content.ReadFromJsonAsync<CorrectiveActionDetailDto>(JsonOpts);
        Assert.NotNull(actionA);

        // Action B depends on Action A
        var bResp = await engClient.PostAsJsonAsync("/api/v1/actions", new CreateCorrectiveActionRequest(
            risk.Id, "Step B: Replace breaker", "Swap damaged breaker.", ActionPriority.High,
            DateTime.UtcNow.AddDays(7), engAuth.User.Id, actionA.Id));
        Assert.Equal(HttpStatusCode.Created, bResp.StatusCode);
        var actionB = await bResp.Content.ReadFromJsonAsync<CorrectiveActionDetailDto>(JsonOpts);
        Assert.NotNull(actionB);
        Assert.True(actionB.IsBlockedByDependency);

        // Start & submit Action B, verify MUST return 409 while A is incomplete
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsync($"/api/v1/actions/{actionB.Id}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/actions/{actionB.Id}/complete", new CompleteActionRequest("Breaker mounted"))).StatusCode);
        var blockedVerify = await engClient.PostAsJsonAsync($"/api/v1/actions/{actionB.Id}/verify", new VerifyActionRequest("Trying early verify"));
        Assert.Equal(HttpStatusCode.Conflict, blockedVerify.StatusCode);
        Assert.Contains("prerequisite_action_incomplete", await blockedVerify.Content.ReadAsStringAsync());

        // Complete & verify Action A
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsync($"/api/v1/actions/{actionA.Id}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/actions/{actionA.Id}/complete", new CompleteActionRequest("Feeder isolated"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/actions/{actionA.Id}/verify", new VerifyActionRequest("Isolation verified"))).StatusCode);

        // Now verify Action B succeeds
        Assert.Equal(HttpStatusCode.OK, (await engClient.PostAsJsonAsync($"/api/v1/actions/{actionB.Id}/verify", new VerifyActionRequest("Breaker verified"))).StatusCode);
    }

    [Fact]
    public async Task AnalyticsIntelligence_EscalationPolicy_AndNewReports_WorkEndToEnd()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _1 = adminClient;
        using var _2 = engClient;

        // Escalation policy RBAC + update
        Assert.Equal(HttpStatusCode.Forbidden,
            (await engClient.PutAsJsonAsync("/api/v1/admin/escalation-policy",
                new UpdateEscalationPolicyRequest(3, 10, 2, "Denied"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await adminClient.PutAsJsonAsync("/api/v1/admin/escalation-policy",
                new UpdateEscalationPolicyRequest(10, 8, 2, "Invalid"))).StatusCode);
        var polResp = await adminClient.PutAsJsonAsync("/api/v1/admin/escalation-policy",
            new UpdateEscalationPolicyRequest(5, 12, 3, "Tightened SLA"));
        Assert.Equal(HttpStatusCode.OK, polResp.StatusCode);

        // Intelligence endpoint
        var intel = await engClient.GetFromJsonAsync<RiskIntelligenceDto>("/api/v1/analytics/intelligence", JsonOpts);
        Assert.NotNull(intel);
        Assert.NotEmpty(intel.FacilityRankings);
        Assert.Equal(5, intel.EscalationPolicy.Tier1MaxDays);
        Assert.Contains("does not predict insurance losses", intel.IndexDisclaimer);

        // Report catalog contains new reports
        var catalog = await engClient.GetFromJsonAsync<List<ReportMetadataDto>>("/api/v1/reports/catalog", JsonOpts);
        Assert.NotNull(catalog);
        Assert.Contains(catalog, r => r.ReportKey == "asset-maintenance");
        Assert.Contains(catalog, r => r.ReportKey == "historical-comparison-pdf");
        Assert.Contains(catalog, r => r.ReportKey == "historical-comparison-csv");

        // Asset maintenance PDF
        var amBytes = await engClient.GetByteArrayAsync("/api/v1/reports/asset-maintenance");
        Assert.True(amBytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(amBytes, 0, 4));

        // Historical comparison PDF & CSV
        var hcPdf = await engClient.GetByteArrayAsync("/api/v1/reports/historical-comparison?windowDays=90&format=pdf");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(hcPdf, 0, 4));
        var hcCsv = await engClient.GetStringAsync("/api/v1/reports/historical-comparison?windowDays=90&format=csv");
        Assert.StartsWith("FacilityCode,FacilityName,WindowDays,", hcCsv);
    }

    [Fact]
    public async Task ScoringImpactPreview_ReturnsAccurateShiftsWithoutMutatingDb()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _1 = adminClient;
        using var _2 = engClient;

        // Non-admin rejected
        var forbidden = await engClient.PostAsJsonAsync("/api/v1/admin/scoring-configs/preview-impact",
            new UpdateRiskScoringConfigRequest(4, 9, 12, 13, 90, 60, 30, 7, "Should fail"));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var beforeConfigs = await adminClient.GetFromJsonAsync<List<RiskScoringConfigDto>>("/api/v1/admin/scoring-configs", JsonOpts);
        Assert.NotNull(beforeConfigs);
        var activeVersionBefore = beforeConfigs[0].Version;

        // Tighter High->Critical boundary (12 max high, 13..25 critical) should NOT mutate DB
        var resp = await adminClient.PostAsJsonAsync("/api/v1/admin/scoring-configs/preview-impact",
            new UpdateRiskScoringConfigRequest(4, 9, 12, 13, 90, 60, 30, 7, "What-if simulation"));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var preview = await resp.Content.ReadFromJsonAsync<ScoringImpactPreviewDto>(JsonOpts);
        Assert.NotNull(preview);
        Assert.Equal(activeVersionBefore, preview.CurrentConfigVersion);
        Assert.True(preview.TotalOpenFindingsEvaluated > 0);
        Assert.Equal(preview.TotalOpenFindingsEvaluated, preview.UnchangedCount + preview.EscalatedCount + preview.DowngradedCount);
        Assert.Equal(preview.EscalatedCount + preview.DowngradedCount, preview.Shifts.Sum(s => s.Count));

        // Invalid gap config rejected with 400
        var bad = await adminClient.PostAsJsonAsync("/api/v1/admin/scoring-configs/preview-impact",
            new UpdateRiskScoringConfigRequest(4, 9, 12, 15, 90, 60, 30, 7, "Gap 13-14"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        // Confirm zero mutation occurred
        var afterConfigs = await adminClient.GetFromJsonAsync<List<RiskScoringConfigDto>>("/api/v1/admin/scoring-configs", JsonOpts);
        Assert.NotNull(afterConfigs);
        Assert.Equal(activeVersionBefore, afterConfigs[0].Version);
        Assert.Equal(beforeConfigs.Count, afterConfigs.Count);
    }

    [Fact]
    public async Task ImpairmentPermit_LifecycleAndAlerts_WorkWithTenantIsolation()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        var (meridianClient, _) = await LoginAsync("admin@meridianlogistics.demo");
        using var _1 = adminClient;
        using var _2 = engClient;
        using var _3 = meridianClient;

        var facs = await adminClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);
        var facId = facs.Items[0].Id;

        var start = DateTime.UtcNow;
        var restore = start.AddHours(6);
        var sysName = $"Deluge Header Test {Guid.NewGuid():N}"[..32];

        // Create Active permit WITHOUT fire watch -> emits Critical notification
        var createResp = await adminClient.PostAsJsonAsync("/api/v1/impairments",
            new CreateImpairmentPermitRequest(
                facId, null, sysName, "Valve seat replacement",
                false, null, "Hot work suspended and extinguishers staged.",
                start, restore, true));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var permit = await createResp.Content.ReadFromJsonAsync<ImpairmentPermitDto>(JsonOpts);
        Assert.NotNull(permit);
        Assert.StartsWith("IMP-", permit.PermitCode);
        Assert.Equal(ImpairmentStatus.Active, permit.Status);
        Assert.False(permit.FireWatchAssigned);

        // Engineer receives Critical Red-Tag notification
        var engNotifs = await engClient.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?pageSize=20", JsonOpts);
        Assert.NotNull(engNotifs);
        Assert.Contains(engNotifs.Items, n => n.Title == $"Red-Tag Active: {permit.PermitCode}" && n.Severity == NotificationSeverity.Critical);

        // Cross-tenant Meridian cannot view or restore Apex permit
        Assert.Equal(HttpStatusCode.NotFound, (await meridianClient.GetAsync($"/api/v1/impairments/{permit.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await meridianClient.PostAsJsonAsync($"/api/v1/impairments/{permit.Id}/restore",
            new RestoreImpairmentRequest("Cross-tenant attempt"))).StatusCode);

        // Dashboard reflects active impairment count
        var dash = await adminClient.GetFromJsonAsync<DashboardDto>($"/api/v1/analytics/dashboard?facilityId={facId}", JsonOpts);
        Assert.NotNull(dash);
        Assert.True(dash.ActiveImpairmentsCount >= 1);

        // Restore permit -> Restored + Info notification
        var restoreResp = await engClient.PostAsJsonAsync($"/api/v1/impairments/{permit.Id}/restore",
            new RestoreImpairmentRequest("Valve reassembled, hydro-tested at 10 bar, locked open."));
        Assert.Equal(HttpStatusCode.OK, restoreResp.StatusCode);
        var restored = await restoreResp.Content.ReadFromJsonAsync<ImpairmentPermitDto>(JsonOpts);
        Assert.NotNull(restored);
        Assert.Equal(ImpairmentStatus.Restored, restored.Status);

        // Invalid transition Restored -> Active returns 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsync($"/api/v1/impairments/{permit.Id}/activate", null)).StatusCode);

        var adminNotifs = await adminClient.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?pageSize=20", JsonOpts);
        Assert.NotNull(adminNotifs);
        Assert.Contains(adminNotifs.Items, n => n.Title == $"Protection Restored: {permit.PermitCode}" && n.Severity == NotificationSeverity.Info);
    }

    [Fact]
    public async Task ChangePassword_UpdatesSecurityStamp_AndAuditFilterIsCaseInsensitive()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _1 = adminClient;

        var email = $"stamp-{Guid.NewGuid():N}@apexindustrial.demo";
        var initialPw = RiskOpsWebAppFactory.TestDemoPassword;
        var createResp = await adminClient.PostAsJsonAsync("/api/v1/admin/users",
            new CreateUserRequest(email, "Stamp Test User", "Engineer", initialPw, [RoleNames.RiskEngineer], []));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var createdUser = await createResp.Content.ReadFromJsonAsync<UserDto>(JsonOpts);
        Assert.NotNull(createdUser);

        string stampBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
            stampBefore = (await db.Users.AsNoTracking().SingleAsync(u => u.Id == createdUser.Id)).SecurityStamp!;
        }

        var (userClient, _) = await LoginAsync(email);
        using var _2 = userClient;
        Assert.Equal(HttpStatusCode.NoContent,
            (await userClient.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(initialPw, "Rotated#Pass2026!"))).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
            var stampAfter = (await db.Users.AsNoTracking().SingleAsync(u => u.Id == createdUser.Id)).SecurityStamp!;
            Assert.NotEqual(stampBefore, stampAfter);
        }

        // Case-insensitive audit actionType filter (lowercase "login" matches "Auth.Login" / similar)
        var logs = await adminClient.GetFromJsonAsync<PagedResult<AuditLogDto>>("/api/v1/audit-logs?actionType=login&pageSize=20", JsonOpts);
        Assert.NotNull(logs);
        Assert.NotEmpty(logs.Items);
        Assert.All(logs.Items, l => Assert.Contains("login", l.ActionType, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ChangePasswordAndDeactivation_ImmediatelyInvalidateExistingAccessTokens()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _1 = adminClient;

        var email = $"revoke-{Guid.NewGuid():N}@apexindustrial.demo";
        var initialPw = RiskOpsWebAppFactory.TestDemoPassword;
        var createResp = await adminClient.PostAsJsonAsync("/api/v1/admin/users",
            new CreateUserRequest(email, "Revoke Check User", "Engineer", initialPw, [RoleNames.RiskEngineer], []));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<UserDto>(JsonOpts);
        Assert.NotNull(created);

        // User obtains an active access token and verifies /me returns 200 OK
        var (userClient, _) = await LoginAsync(email);
        using var _2 = userClient;
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/v1/auth/me")).StatusCode);

        // Rotating password immediately invalidates that existing JWT on next request (within 15s cache window too)
        var rotatedPw = "Rotated#JwtCheck2026!";
        Assert.Equal(HttpStatusCode.NoContent,
            (await userClient.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(initialPw, rotatedPw))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await userClient.GetAsync("/api/v1/auth/me")).StatusCode);

        // Login with new password -> valid token -> admin deactivates user -> token immediately returns 401
        using var freshClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await freshClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, rotatedPw));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var freshAuth = await loginResp.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(freshAuth);
        freshClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freshAuth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await freshClient.GetAsync("/api/v1/auth/me")).StatusCode);

        var deactivateResp = await adminClient.PutAsJsonAsync($"/api/v1/admin/users/{created.Id}",
            new UpdateUserRequest(created.FullName, created.JobTitle, IsActive: false, [RoleNames.RiskEngineer], []));
        Assert.Equal(HttpStatusCode.OK, deactivateResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await freshClient.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task NonAdminDashboardAndFacilityOverview_ScrubSensitiveAuditPayloadsAndOrgEvents()
    {
        var (managerClient, managerAuth) = await LoginAsync("manager@apexindustrial.demo");
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _1 = managerClient;
        using var _2 = engClient;

        var dash = await managerClient.GetFromJsonAsync<DashboardDto>("/api/v1/analytics/dashboard", JsonOpts);
        Assert.NotNull(dash);
        Assert.NotNull(managerAuth.User);
        Assert.All(dash.RecentActivities, ev =>
        {
            Assert.Null(ev.PreviousValueJson);
            Assert.Null(ev.NewValueJson);
            Assert.Null(ev.MetadataJson);
            Assert.Null(ev.IpAddress);
            Assert.Null(ev.CorrelationId);
            Assert.True(ev.FacilityId.HasValue);
            Assert.Contains(ev.FacilityId!.Value, managerAuth.User.AssignedFacilityIds);
            Assert.False(ev.ActionType.StartsWith("Auth.", StringComparison.OrdinalIgnoreCase));
            Assert.False(ev.ActionType.StartsWith("User.", StringComparison.OrdinalIgnoreCase));
        });

        var engDash = await engClient.GetFromJsonAsync<DashboardDto>("/api/v1/analytics/dashboard", JsonOpts);
        Assert.NotNull(engDash);
        Assert.All(engDash.RecentActivities, ev =>
        {
            Assert.Null(ev.PreviousValueJson);
            Assert.Null(ev.NewValueJson);
            Assert.Null(ev.MetadataJson);
            Assert.Null(ev.IpAddress);
            Assert.Null(ev.CorrelationId);
            Assert.False(ev.ActionType.StartsWith("Auth.", StringComparison.OrdinalIgnoreCase));
            Assert.False(ev.ActionType.StartsWith("User.", StringComparison.OrdinalIgnoreCase));
        });

        var facId = managerAuth.User.AssignedFacilityIds[0];
        var overview = await managerClient.GetFromJsonAsync<FacilityOverviewDto>($"/api/v1/facilities/{facId}/overview", JsonOpts);
        Assert.NotNull(overview);
        Assert.All(overview.RecentActivity, ev =>
        {
            Assert.Null(ev.PreviousValueJson);
            Assert.Null(ev.NewValueJson);
            Assert.Null(ev.MetadataJson);
            Assert.Null(ev.IpAddress);
            Assert.Null(ev.CorrelationId);
        });
    }

    [Fact]
    public async Task ImpairmentConcurrency_OverdueEscalation_AndInspectionReportFacilityAudit_Work()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _1 = adminClient;

        var facs = await adminClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);
        var facId = facs.Items[0].Id;

        var insps = await adminClient.GetFromJsonAsync<PagedResult<InspectionSummaryDto>>($"/api/v1/inspections?facilityId={facId}&pageSize=1", JsonOpts);
        Assert.NotNull(insps);
        var inspId = insps.Items[0].Id;

        // 1. Inspection PDF report writes FacilityId into AuditLog
        var pdfResp = await adminClient.GetAsync($"/api/v1/reports/inspections/{inspId}");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);

        // 2. Create expired Active Impairment Permit -> stale RowVersion fails 409; worker alerts once per 24h
        var expiredStart = DateTime.UtcNow.AddHours(-8);
        var expiredRestore = DateTime.UtcNow.AddHours(-2);
        var createResp = await adminClient.PostAsJsonAsync("/api/v1/impairments",
            new CreateImpairmentPermitRequest(
                facId, null, $"Overdue Sprinkler {Guid.NewGuid():N}"[..32], "Leak test",
                false, null, "Portable extinguishers staged.", expiredStart, expiredRestore, true));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var permit = await createResp.Content.ReadFromJsonAsync<ImpairmentPermitDto>(JsonOpts);
        Assert.NotNull(permit);
        Assert.True(permit.IsOverdue);

        var staleRestore = await adminClient.PostAsJsonAsync($"/api/v1/impairments/{permit.Id}/restore",
            new RestoreImpairmentRequest("Stale concurrency check", Convert.ToBase64String(new byte[] { 9, 9, 9, 9 })));
        Assert.Equal(HttpStatusCode.Conflict, staleRestore.StatusCode);

        var worker = new RiskOps.Infrastructure.Services.OverdueEscalationBackgroundService(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new OverdueEscalationOptions { Enabled = true, IntervalMinutes = 30 }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<RiskOps.Infrastructure.Services.OverdueEscalationBackgroundService>.Instance);

        await worker.RunEscalationPassAsync(CancellationToken.None);
        await worker.RunEscalationPassAsync(CancellationToken.None); // Second pass must deduplicate within 24h

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
        var inspReportAudit = await db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.OccurredAt)
            .FirstOrDefaultAsync(a => a.ActionType == "Report.Generated" && a.EntityId == $"inspection:{inspId}");
        Assert.NotNull(inspReportAudit);
        Assert.Equal(facId, inspReportAudit.FacilityId);

        var impairmentEscCount = await db.AuditLogs.AsNoTracking()
            .CountAsync(a => a.ActionType == "ImpairmentPermit.OverdueEscalated" && a.EntityId == permit.Id.ToString());
        Assert.Equal(1, impairmentEscCount);
    }

    [Fact]
    public async Task ExecutiveSummaryReport_SupportsOptionalFacilityScoping_AndDashboardRollupsWork()
    {
        var (adminClient, _) = await LoginAsync("admin@apexindustrial.demo");
        using var _ = adminClient;

        var facs = await adminClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=2", JsonOpts);
        Assert.NotNull(facs);
        var facId = facs.Items[0].Id;

        // Executive summary PDF scoped to facilityId
        var pdfBytes = await adminClient.GetByteArrayAsync($"/api/v1/reports/executive-summary?facilityId={facId}");
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 4));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RiskOpsDbContext>();
            var audit = await db.AuditLogs.AsNoTracking()
                .OrderByDescending(a => a.OccurredAt)
                .FirstOrDefaultAsync(a => a.ActionType == "Report.Generated" && a.EntityId == "executive-summary");
            Assert.NotNull(audit);
            Assert.Equal(facId, audit.FacilityId);
        }

        // Dashboard SQL GROUP BY rollups
        var dash = await adminClient.GetFromJsonAsync<DashboardDto>($"/api/v1/analytics/dashboard?facilityId={facId}", JsonOpts);
        Assert.NotNull(dash);
        Assert.Equal(6, dash.MonthlyTrends.Count);
        Assert.Single(dash.FacilityComparison);
        Assert.Equal(facId, dash.FacilityComparison[0].FacilityId);
        Assert.NotEmpty(dash.CategoryBreakdown);
    }

    [Fact]
    public async Task BulkAssetCsvImport_SupportsDryRunValidation_AndPersistsValidRows()
    {
        var (engClient, _) = await LoginAsync("engineer@apexindustrial.demo");
        using var _ = engClient;

        var facs = await engClient.GetFromJsonAsync<PagedResult<FacilityDto>>("/api/v1/facilities?pageSize=1", JsonOpts);
        Assert.NotNull(facs);
        var facCode = facs.Items[0].Code;
        var tag1 = $"IMP-{Guid.NewGuid():N}"[..12];
        var tag2 = $"IMP-{Guid.NewGuid():N}"[..12];

        // 1. Dry-run with 1 valid row and 1 invalid row -> 200 OK, ImportedCount == 0, Errors.Count == 1
        var mixedCsv = $"FacilityCode,AssetTag,Name,Category,Criticality,Status\n{facCode},{tag1},DryRun Pump,FireProtection,High,Operational\nUNKNOWN,{tag2},Bad Fac,FireProtection,High,Operational\n";
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(mixedCsv)), "file", "assets.csv");
            var dryResp = await engClient.PostAsync("/api/v1/assets/import?dryRun=true", form);
            Assert.Equal(HttpStatusCode.OK, dryResp.StatusCode);
            var dryResult = await dryResp.Content.ReadFromJsonAsync<RiskOps.Api.Controllers.AssetsController.AssetImportResultDto>(JsonOpts);
            Assert.NotNull(dryResult);
            Assert.True(dryResult.DryRun);
            Assert.Equal(2, dryResult.TotalRows);
            Assert.Equal(1, dryResult.ValidCount);
            Assert.Equal(0, dryResult.ImportedCount);
            Assert.Single(dryResult.Errors);
        }

        // 2. Non-dry-run with invalid row -> 400 BadRequest, nothing persisted
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(mixedCsv)), "file", "assets.csv");
            var badResp = await engClient.PostAsync("/api/v1/assets/import", form);
            Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
        }

        // 3. Valid non-dry-run import -> 200 OK, ImportedCount == 2
        var validCsv = $"FacilityCode,AssetTag,Name,Category,Criticality,Status\n{facCode},{tag1},Imported Pump 1,FireProtection,High,Operational\n{facCode},{tag2},Imported Valve 2,FireProtection,Medium,Operational\n";
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(validCsv)), "file", "assets.csv");
            var okResp = await engClient.PostAsync("/api/v1/assets/import", form);
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
            var okResult = await okResp.Content.ReadFromJsonAsync<RiskOps.Api.Controllers.AssetsController.AssetImportResultDto>(JsonOpts);
            Assert.NotNull(okResult);
            Assert.False(okResult.DryRun);
            Assert.Equal(2, okResult.ImportedCount);
            Assert.Empty(okResult.Errors);
        }

        // 4. Regression check (TENANT-001): imported assets must carry OrganizationId and be visible via tenant-scoped query
        var fetched = await engClient.GetFromJsonAsync<PagedResult<AssetDto>>($"/api/v1/assets?search={tag1}", JsonOpts);
        Assert.NotNull(fetched);
        Assert.Equal(1, fetched.TotalCount);
        Assert.Equal(tag1, fetched.Items[0].AssetTag);
    }
}

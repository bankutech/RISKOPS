# RiskOps Testing & Verification Summary

## Test Pyramid

| Suite | Runner | Purpose | Verified Status (2026-12-15) |
|---|---|---|---|
| **Backend Unit Tests** (`tests/RiskOps.Tests.Unit`) | `xUnit` (Release) | `RiskScoringEngine` math/thresholds/disclaimers, `InspectionWorkflow` & `CorrectiveActionWorkflow` state machines, overdue escalation tiers (0–3), upload magic-byte/extension/size validation, CSV formula injection neutralization, `NextFormattedCode` sequence helper | **52 / 52 passed** (`2 s`) |
| **Backend Integration Tests** (`tests/RiskOps.Tests.Integration`) | `xUnit` (Release) + `WebApplicationFactory` + EF Core SQLite in-memory | Unauthenticated `401`, JWT + refresh rotation/logout revocation, refresh-token reuse revocation + security audit event, cross-origin `Origin` CSRF `403`, `change-password` token revocation, two-tenant isolation (`Apex` vs `Meridian`), RBAC & resource-level authorization (incl. blocking `MaintenanceEngineer` uploads on Facility/RiskFinding), sibling-prefix path traversal guard, full vertical slice incl. PDF upload/spoofed PNG rejection/QuestPDF `%PDF`/Audit Logs, append-only tamper guard, `Idempotency-Key` replay & 129-char `400`, OpenAPI Bearer operation security requirements, asset optimistic concurrency `409` & clean delete, lean `GET /api/v1/analytics/facilities` scoping, `OverdueEscalationBackgroundService` pruning stale `RefreshTokens` & expired `IdempotencyRecords`, `ProblemDetails` + security headers on 4xx/5xx, `/health/live` & `/health/ready` safe JSON, inverted date-range & >200 asset list `400`, invalid risk factor/config `400`, `MaintenanceEngineer` self-verify `403` | **23 / 23 passed** (`13 s`) |
| **Backend Release Build & Publish** | `dotnet build/publish -c Release` | Strict Release compilation across all 6 projects + `RiskOps.Api` publish artifact | **0 warnings, 0 errors** (`9.55 s`) |
| **SQL Server T-SQL Migration Check** | `dotnet-ef` `10.0.16` | Offline generation of `InitialCreate`, `AddPerformanceIndexes`, and `AddIdempotencyRecords` migrations and idempotent T-SQL DDL (`infra/sql/001_InitialCreate.sql`, `002_AddPerformanceIndexes.sql`, `003_AddIdempotencyRecords.sql`, `full_idempotent.sql`) | **Generated & inspected cleanly** |
| **Frontend Build & Type-Check** (`frontend`) | `tsc -b && vite build` | Strict TypeScript compilation + route-level `React.lazy` code splitting (`index` chunk `381.33 kB → 253.27 kB`, `78.17 kB` gzip; `charts` `407.45 kB` lazy-loaded only on `/` and `/analytics`), `staticwebapp.config.json` copied, demo-account hints excluded from prod bundle | **Succeeded** (`0` errors, `5.38 s`) |
| **Frontend Component & UI Tests** (`frontend`) | `Vitest v5.1.2` + React Testing Library | Role-based sidebar link visibility, login client validation & backend error surfacing, interactive 5×5 `RiskMatrix` coordinates, semantic `aria-sort` header toggling, enum & byte formatting, `useDebouncedValue` timing, `ErrorBanner` correlation reference ID, `AppShell` Change Password validation, `RiskDetailPage` residual risk reduction delta badge | **10 / 10 passed** (`4.97 s`) |
| **Dependency Vulnerability Audits** | `dotnet list --vulnerable` + `npm audit` | Removed unused `zod`/`react-hook-form`/`@hookform/resolvers`, upgraded `vitest` to `5.1.2`, pinned all NuGet versions | **0 NuGet CVEs · 0 npm vulnerabilities** |

## Honest Verification Scope Notes

- **Live SQL Server execution:** A running Microsoft SQL Server engine was not available on this Windows 11 ARM64 host (see [docs/deployment-azure.md](deployment-azure.md#6-local-development-on-windows-11-arm64)). Therefore:
  - Backend integration tests ran against an isolated **SQLite in-memory** database provider inside `RiskOpsWebAppFactory` (clearly scoped to the test project; production runtime API uses **SQL Server only**).
  - SQL Server migration application (`dotnet ef database update`) and live `/health/ready` against SQL Server/Azure SQL have **not** been executed on this machine yet. They should be verified immediately once connected to a live SQL Server or Azure SQL Database instance.
- **Live Browser E2E screenshots:** Interactive visual screenshots against a live running API + SQL Server database have not yet been captured because no SQL Server engine was running locally.
- **Live Azure deployment & Bicep compilation:** Not executed (`az`/`bicep` CLI not installed on this host; template hardened in `infra/main.bicep` with Key Vault + Managed Identity RBAC; no paid cloud resources provisioned).

## Running Tests

```powershell
# All backend tests
dotnet test RiskOps.sln

# Frontend type-check, production build, and Vitest suite
cd frontend
npm run build
npm test
```

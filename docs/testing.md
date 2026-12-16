# RiskOps Testing & Verification Summary

## Test Pyramid

| Suite | Runner | Purpose | Verified Status (2026-12-15) |
|---|---|---|---|
| **Backend Unit Tests** (`tests/RiskOps.Tests.Unit`) | `xUnit` | `RiskScoringEngine` math/thresholds/disclaimers, `InspectionWorkflow` & `CorrectiveActionWorkflow` state machines, overdue escalation tiers (0–3), upload magic-byte/extension/size validation, CSV formula injection neutralization, `NextFormattedCode` sequence helper | **52 / 52 passed** (`3 s`) |
| **Backend Integration Tests** (`tests/RiskOps.Tests.Integration`) | `xUnit` + `WebApplicationFactory` + EF Core SQLite in-memory | Unauthenticated `401`, JWT + refresh rotation/logout revocation, two-tenant isolation (`Apex` vs `Meridian`), RBAC & resource-level authorization, full vertical slice incl. PDF upload/spoofed PNG rejection/QuestPDF `%PDF`/Audit Logs, append-only tamper guard, lean `GET /api/v1/analytics/facilities` scoping, `OverdueEscalationBackgroundService` + stale `RefreshToken` pruning, `ProblemDetails` + security headers on 4xx/5xx responses, stale `rowVersion` `409`, invalid risk factor/config `400`, `MaintenanceEngineer` self-verify `403` | **12 / 12 passed** (`11 s`) |
| **SQL Server T-SQL Migration Check** | `dotnet-ef` `10.0.16` | Offline generation of `InitialCreate` + `AddPerformanceIndexes` migrations and idempotent T-SQL DDL (`infra/sql/001_InitialCreate.sql`, `infra/sql/002_AddPerformanceIndexes.sql`, `infra/sql/full_idempotent.sql`) verified to contain `rowversion`, `CHECK` constraints, `NO ACTION` foreign keys, and composite/unique indexes | **Generated & inspected cleanly** |
| **Frontend Build & Type-Check** (`frontend`) | `tsc -b && vite build` | Strict TypeScript compilation + route-level `React.lazy` code splitting (`index` chunk `381.33 kB → 250.33 kB`; `charts` `407.45 kB` lazy-loaded only on `/` and `/analytics`) | **Succeeded** (`0` errors, `3.93 s`) |
| **Frontend Component & UI Tests** (`frontend`) | `Vitest` + React Testing Library | Role-based sidebar link visibility, login client validation & backend error surfacing, interactive 5×5 `RiskMatrix` coordinates, semantic `aria-sort` header toggling, enum & byte formatting, `useDebouncedValue` timing | **7 / 7 passed** (`2.69 s`) |
| **Dependency Vulnerability Audit** | `dotnet list package --vulnerable --include-transitive` | Identified and patched 2 high-severity transitive advisories (`Microsoft.Bcl.Cryptography` → `10.0.16`, `System.Text.Json` → `11.0.1`) | **0 vulnerable packages across all 6 projects** |

## Honest Verification Scope Notes

- **Live SQL Server execution:** A running Microsoft SQL Server engine was not available on this Windows 11 ARM64 host (see [docs/deployment-azure.md](deployment-azure.md#5-local-development-on-windows-11-arm64)). Therefore:
  - Backend integration tests ran against an isolated **SQLite in-memory** database provider inside `RiskOpsWebAppFactory` (clearly scoped to the test project; production runtime API uses **SQL Server only**).
  - SQL Server migration application (`dotnet ef database update`) and live `/health/ready` against SQL Server/Azure SQL have **not** been executed on this machine yet. They should be verified immediately once connected to a live SQL Server or Azure SQL Database instance.
- **Live Browser E2E screenshots:** Interactive visual screenshots against a live running API + SQL Server database have not yet been captured because no SQL Server engine was running locally.
- **Live Azure deployment:** Not executed (template provided in `infra/main.bicep`; no paid cloud resources provisioned).

## Running Tests

```powershell
# All backend tests
dotnet test RiskOps.sln

# Frontend type-check, production build, and Vitest suite
cd frontend
npm run build
npm test
```

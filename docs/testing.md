# RiskOps Testing & Verification Summary

## Test Pyramid

| Suite | Runner | Purpose | Verified Status (2026-12-16) |
|---|---|---|---|
| **Backend Unit Tests** (`tests/RiskOps.Tests.Unit`) | `xUnit` (Release) | `RiskScoringEngine` math/thresholds/disclaimers, `InspectionWorkflow` & `CorrectiveActionWorkflow` state machines, default & custom escalation policy tiers, prerequisite dependency blocking, recurrence bounds, upload magic-byte/extension/size validation, CSV formula injection neutralization, `NextFormattedCode`, `IsUniqueConstraintViolation`, date-range & idempotency-key validators | **62 / 62 passed** (`2 s`) |
| **Backend Integration Tests** (`tests/RiskOps.Tests.Integration`) | `xUnit` (Release) + `WebApplicationFactory` + EF Core SQLite in-memory | Auth/JWT/refresh rotation/reuse audit/CSRF `Origin`/password revocation, two-tenant isolation, RBAC & attachment write-role boundaries, path traversal guard, full vertical slice incl. PDF upload & QuestPDF `%PDF`, append-only tamper guard, `Idempotency-Key` replay, OpenAPI Bearer security, concurrency `409`, lean analytics scoping, background pruning, **notifications/prefs/announcements/tenant isolation**, **custom inspection templates + auto-scheduled recurring Draft**, **CAPA dependency `409` blocking then pass**, **custom escalation policy RBAC**, **`/analytics/intelligence`**, **`Asset Maintenance PDF`**, and **`Historical Comparison PDF & CSV`** | **27 / 27 passed** (`15 s`) |
| **Backend Release Build** | `dotnet build -c Release` | Strict Release compilation across all 6 projects | **0 warnings, 0 errors** (`10.44 s`) |
| **SQL Server T-SQL Migration Check** | `dotnet-ef` `10.0.16` | Offline generation of `InitialCreate`, `AddPerformanceIndexes`, `AddIdempotencyRecords`, and `AddEnterpriseFeatures` migrations and idempotent T-SQL DDL (`infra/sql/001`–`004`, `full_idempotent.sql`) | **Generated & inspected cleanly** |
| **Frontend Build & Type-Check** (`frontend`) | `tsc -b && vite build` | Strict TypeScript compilation + route-level `React.lazy` code splitting (`index` chunk `260.27 kB` / `79.69 kB` gzip; `charts` `407.45 kB` lazy-loaded only on `/` and `/analytics`), instant chart rendering (`isAnimationActive={false}`), full-height sticky sidebar, `staticwebapp.config.json` copied | **Succeeded** (`0` errors, `4.67 s`) |
| **Frontend Component & UI Tests** (`frontend`) | `Vitest v5.1.2` + React Testing Library | Role-based sidebar link visibility, login client validation & backend error surfacing, interactive 5×5 `RiskMatrix`, `aria-sort` header toggling, enum & byte formatting, `useDebouncedValue`, `ErrorBanner` correlation ID, `AppShell` Change Password validation, `RiskDetailPage` residual delta badge, **`NotificationCenter` unread badge & mark-all-read** | **11 / 11 passed** (`5.36 s`) |
| **Frontend Full-Stack E2E Tests** (`frontend/e2e/riskops.spec.ts`) | `Playwright` (headless Edge) + `tests/RiskOps.E2eHost` (temp WAL SQLite) | (1) All 16 routes zero console/page/HTTP errors, Overview PDF toggle + PDF download, mobile 390×844 drawer + overflow check, RBAC boundaries + screenshots; (2) Create Facility → Risk → Action → Verify → Residual `20 → 3 (-85%)`; (3) **Full 5-role workflow**: Admin creates facility, custom template, announcement, assigns FacilityManager → FacilityManager sees notification & registers asset → RiskEngineer conducts recurring 90d custom-template inspection, approves (auto-spawns Draft), logs Critical risk, creates Action A & dependent Action B → MaintenanceEngineer sees unread badge & submits both → RiskEngineer verifies B blocked → verifies A → unlocks & verifies B → reassesses `20 → 3 (-85%)` → Management checks rankings & downloads Historical Comparison CSV | **3 / 3 passed** (`55.2 s`) |
| **Dependency Vulnerability Audits** | `dotnet list --vulnerable` + `npm audit` | Transitive NuGet scan across all 6 projects + npm audit | **0 NuGet CVEs · 0 npm vulnerabilities** |

## Honest Verification Scope Notes

- **Live SQL Server execution:** A running Microsoft SQL Server engine was not available on this Windows 11 ARM64 host (see [docs/deployment-azure.md](deployment-azure.md#6-local-development-on-windows-11-arm64)). Therefore:
  - Backend integration tests ran against an isolated **SQLite in-memory** database provider inside `RiskOpsWebAppFactory` (clearly scoped to the test project; production runtime API uses **SQL Server only**).
  - SQL Server migration application (`dotnet ef database update`) and live `/health/ready` against SQL Server/Azure SQL have **not** been executed on this machine yet. They should be verified immediately once connected to a live SQL Server or Azure SQL Database instance.
- **Live Browser E2E screenshots:** Executed via Playwright (headless Microsoft Edge) against `tests/RiskOps.E2eHost` (isolated temp SQLite, zero mocks) — 5 screenshots saved in `docs/screenshots/`.
- **Live Azure deployment, Docker runtime smoke & Bicep compilation:** Not executed locally (`az`/`bicep` CLI and OWASP ZAP are not installed; Docker Desktop daemon is stopped; configured in `.github/workflows/ci.yml` and manual `.github/workflows/dast-zap.yml`). No paid cloud resources were provisioned.

## Running Tests

```powershell
# All backend tests
dotnet test RiskOps.sln

# Frontend type-check, production build, and Vitest suite
cd frontend
npm run build
npm test
```

# RiskOps — Enterprise Property Risk Intelligence & Loss Prevention Platform
## Architecture & Design Specification

**Date:** 2026-12-15  
**Status:** Approved for implementation (with freewill authorization from project owner)  
**Target Stack:** ASP.NET Core 10 LTS · EF Core 10 · Microsoft SQL Server · React 19 + TypeScript + Vite · Microsoft Azure  

> **Independent Portfolio Disclaimer:** RiskOps is an independently engineered educational portfolio project inspired by the general domain of commercial property risk engineering and loss prevention. It is not affiliated with, endorsed by, or modeled on any proprietary system of FM (Factory Mutual) or any insurer. Risk scores are deterministic relative prioritization indicators and do **not** predict actual insurance losses or financial damage.

---

## 1. Intent & Differentiation

Organizations managing multiple industrial or commercial facilities need a single system of record connecting **physical assets → digital inspections → explainable risk assessments → corrective & preventive actions (CAPA) → verification → executive reporting → immutable audit history**.

- **Compared to Origami Risk / Riskonnect:** Avoids heavy insurance/claims/underwriting suites and Salesforce lock-in; centers purely on engineering loss-prevention workflows.
- **Compared to AuditBoard:** Focuses on physical plant engineering categories (fire protection, electrical, water, storage, emergency, machinery, building) rather than SOX/IT compliance control testing.
- **Compared to generic GRC OSS repos:** Built specifically on ASP.NET Core 10 LTS, Microsoft SQL Server, and React/TypeScript with an ISO 31000-aligned explainable 5×5 scoring engine, server-enforced state machines, and resource-level RBAC.

## 2. Goals, Non-Goals & Anti-Goals

### Goals
- Complete vertical slice persisted in Microsoft SQL Server via EF Core migrations.
- Strict backend authority for authentication, RBAC, tenant isolation, resource-level authorization, workflow state transitions, and risk score calculations.
- Explainable, configurable 5×5 Risk Scoring Engine with immutable reassessment history.
- Real database-driven dashboards, analytics, interactive 5×5 risk matrix, and downloadable PDF/CSV reports.
- Clean, calm, high-density enterprise UI using a custom modern CSS design system.
- Meaningful automated tests (`xUnit` unit + integration, `Vitest` + RTL frontend tests).
- Azure-ready configuration, IaC templates (Bicep), Dockerfile, and honest deployment documentation.

### Non-Goals
- Actual insurance loss/financial damage prediction or actuarial modeling.
- Live cloud deployment / paid Azure resource provisioning (no paid resources created without authorization).
- External SSO/SCIM, email/SMS delivery gateways, or IoT sensor streaming.

### Anti-Goals
- Hardcoded dashboard numbers, mock APIs, or `localStorage` used as a database or JWT store.
- Overengineered MediatR/CQRS ceremony without clear value.
- Generic AI SaaS aesthetic (excessive gradients, cartoon rounded cards, decorative charts).

## 3. Architectural Approach Considered & Chosen

| Approach | Summary | Decision |
|---|---|---|
| **A. Pragmatic Clean Architecture (4-project)** | `Domain`, `Application`, `Infrastructure`, `Api` (+ Unit & Integration test projects) on `.NET 10 LTS` | **Chosen** — explicit separation of concerns, high testability, matches enterprise expectations without excess boilerplate. |
| B. Single-project Vertical Slices | Feature folders inside one Web API project | Rejected — weaker compile-time isolation between domain rules and EF/HTTP concerns. |
| C. Clean Architecture + MediatR/CQRS | Full command/query bus and pipeline behaviors | Rejected — unnecessary abstraction overhead for this team/project size. |

## 4. Technical Design Decisions

### 4.1 Backend Layering (`src/`)
- **`RiskOps.Domain`**: Zero framework dependencies. Entities, enums, value objects, `RiskScoringEngine`, `InspectionWorkflow`, `CorrectiveActionWorkflow`, domain exceptions.
- **`RiskOps.Application`**: Service interfaces & implementations, DTOs, FluentValidation validators, pagination/filter query models, authorization requirements, storage/report/audit abstractions.
- **`RiskOps.Infrastructure`**: `RiskOpsDbContext` (Identity + domain tables), Fluent API configurations, EF Core migrations, `AuditSaveChangesInterceptor` (enforces UTC timestamps & blocks edits/deletes on append-only tables), realistic demo `DataSeeder`, JWT/refresh token service, `LocalFileStorageService` + `AzureBlobStorageService`, `QuestPdfReportService`, `OverdueEscalationBackgroundService`.
- **`RiskOps.Api`**: Versioned REST controllers (`/api/v1/*`), RFC 9457 `ProblemDetails` exception handler, correlation ID middleware, security headers middleware, rate limiting, CORS, native OpenAPI 3.1 + Swagger UI (`/swagger`), Health Checks (`/health/live`, `/health/ready`), Serilog structured logging (+ Application Insights sink when connection string is set).

### 4.2 Database Design (Microsoft SQL Server)
All timestamps are UTC `datetime2`. Mutable operational entities carry `rowversion` (`byte[] RowVersion`) for optimistic concurrency. Delete behaviors use explicit `Restrict`/`NoAction` where needed to prevent SQL Server multiple-cascade-path errors (`Error 1785`).

Tables:
- Identity: `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetRoleClaims`, `AspNetUserTokens`
- Auth: `RefreshTokens` (SHA-256 token hash, expiry, revocation, rotation link)
- Org/Facility: `Organizations`, `Facilities`, `FacilityManagers`
- Assets: `Assets`, `AssetMaintenanceRecords`
- Inspections: `Inspections`, `InspectionAssets`, `InspectionItems`
- Risk: `RiskScoringConfigs`, `RiskFindings`, `RiskAssessments` (append-only)
- CAPA: `CorrectiveActions`, `ActionComments`, `ActionHistory` (append-only)
- Files & Audit: `Attachments`, `AuditLogs` (append-only)

### 4.3 Security & Authorization Model
- **Roles:** `Administrator`, `RiskEngineer`, `FacilityManager`, `MaintenanceEngineer`, `Management`.
- **Session:** Short-lived JWT access token (15 min) held **only in React memory** + rotating `HttpOnly`, `SameSite=Strict`, `Secure` (prod) refresh cookie stored hashed in SQL Server. Logout revokes active refresh token chain.
- **Password & Lockout:** ASP.NET Core Identity `PasswordHasher`, 10+ char password policy (upper/lower/digit/symbol), 5-attempt lockout for 15 min.
- **Tenant & Resource Scoping:**
  - Every tenant entity stores `OrganizationId`; EF Core Global Query Filters scope queries to the caller's `OrganizationId`.
  - `FacilityManager` restricted to assigned `FacilityId`s (`FacilityManagers` table).
  - `MaintenanceEngineer` restricted to assigned `CorrectiveAction`s (read-only access to parent finding/asset/facility context).
  - `Management` is strictly read-only across operational endpoints.
  - `Administrator` manages users, roles, facilities, scoring configs, and audit logs **within their organization**.
- **File Uploads:** Extension allowlist + magic-byte verification + 10 MB limit + random GUID storage key outside webroot + authorized download endpoint with `X-Content-Type-Options: nosniff`.
- **Append-Only Enforcement:** No PUT/DELETE endpoints on `AuditLogs`, `RiskAssessments`, `ActionHistory`; `AuditSaveChangesInterceptor` throws on `Modified`/`Deleted` states for those types.

### 4.4 Workflows & Risk Scoring Engine
- **Risk Formula:** `Score = Likelihood (1..5) × Severity (1..5)`.
- **Default Configurable Ranges:** `1–4 Low`, `5–9 Moderate`, `10–16 High`, `17–25 Critical` (validated contiguously so no gaps/overlaps exist in `1..25`).
- **Explainability:** Each calculation emits level, threshold range, factor narrative, recommended priority SLA guidance, and a non-actuarial disclaimer.
- **Inspection State Machine:** `Draft → InProgress → Submitted → UnderReview → Approved` (plus `UnderReview → InProgress` with mandatory review note).
- **Corrective Action State Machine:** `Open → Assigned → InProgress → PendingVerification → Completed`, `PendingVerification → Reopened → InProgress`, `Completed → Reopened` (by Admin/RiskEngineer with reason), and `Open|Assigned|InProgress|Reopened → Cancelled` (by Admin/FacilityManager/RiskEngineer with reason).
- **Overdue Escalation:** Tier 0 (not overdue), Tier 1 (1–7 days overdue), Tier 2 (8–14 days overdue), Tier 3 (>14 days overdue). Computed both live on query and idempotently persisted by `OverdueEscalationBackgroundService`.

### 4.5 API Surface (`/api/v1`)
- `/auth` (login, refresh, logout, me, change-password)
- `/dashboard` & `/analytics` (overview KPIs, risk matrix, facility comparison, category breakdown, monthly trends, recent activity)
- `/organization` & `/admin` (org profile, users, roles, risk-scoring-config, settings)
- `/facilities` (CRUD, overview, managers assignment, facility assets/activity)
- `/assets` (CRUD, search/filter/sort/paginate, maintenance records, inspection history)
- `/inspections` (CRUD, assets selection, items/observations CRUD, start/submit/begin-review/return/approve)
- `/risks` (CRUD findings, assess/reassess, assessment history, matrix cell drill-down, CSV export)
- `/actions` (CRUD, assign, start, progress, submit-verification, approve, reject/reopen, cancel, comments, history, CSV export)
- `/attachments` (multipart upload, list by entity, authorized download, delete where permitted)
- `/reports` (facility-risk PDF, inspection PDF, corrective-actions PDF, executive-summary PDF, plus filtered JSON preview)
- `/audit-logs` (filtered paginated read-only list for Administrator)

### 4.6 Frontend Architecture (`frontend/`)
- React 19 + TypeScript + Vite (dev proxy `/api` → backend for same-origin `SameSite=Strict` cookies).
- TanStack Query (server state & caching), React Router v7, React Hook Form + Zod, Recharts, Lucide React icons.
- Custom modern CSS design system (`tokens.css`, `layout.css`, `components.css`, `responsive.css`): dark graphite navigation rail (`#0f172a`), neutral light content canvas (`#f4f6f9`), crisp 1px borders, muted accessible risk badges, tabular numerals (`IBM Plex Sans` + `IBM Plex Mono` with safe system fallbacks).
- Navigation sections (filtered strictly by role): Overview, Facilities, Assets, Inspections, Risk Register, Corrective Actions, Analytics, Reports, Audit Logs, Administration.

### 4.7 PDF Licensing Note
`QuestPDF` is used under the **QuestPDF Community License** (free for individuals, educational/portfolio projects, open-source, and organizations under \$1M USD annual gross revenue; `QuestPDF.Settings.License = LicenseType.Community`). Commercial organizations above that threshold require a QuestPDF Professional/Enterprise license.

### 4.8 Azure Target Architecture (`infra/`)
- **Frontend:** Azure Static Web Apps (or App Service static hosting).
- **Backend:** Azure App Service (Linux, .NET 10 LTS).
- **Database:** Azure SQL Database (with EF Core migration bundle / deployment script strategy).
- **Files:** Azure Blob Storage (private container, accessed via backend proxy / Managed Identity).
- **Observability:** Azure Application Insights + structured logs.
- **Secrets:** App Service Application Settings / Azure Key Vault references (zero secrets in source).

### 4.9 Testing Strategy
- **`RiskOps.Tests.Unit` (xUnit):** Risk scoring math, custom threshold validation, explainability text, state machine valid/invalid transitions, overdue tier calculation, file magic-byte validator, password/auth policy rules.
- **`RiskOps.Tests.Integration` (xUnit + `WebApplicationFactory`):** Auth login/refresh/logout/lockout, tenant isolation (Org 1 vs Org 2), RBAC & resource-level auth (Facility Manager unassigned facility 403, Maintenance Engineer unassigned action 403, Management write 403), full vertical slice (`Facility → Asset → Inspection → Approve → Finding → Reassess → Action → Complete → Verify → Dashboard → PDF → AuditLog`), append-only audit guard, invalid risk score spoofing blocked.
- **Frontend (`Vitest` + React Testing Library):** Role-based nav visibility, Risk Matrix cell interaction, login error states, form validation, DataTable sorting/filtering/empty/error states, API client 401 silent refresh.
- **Database honesty:** SQLite in-memory tests validate EF queries/workflows quickly; SQL Server migrations and live queries are tested directly against SQL Server whenever reachable on the host (documented transparently in `docs/testing.md`).

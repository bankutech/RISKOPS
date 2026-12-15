# RiskOps Architecture & Security Design

## 1. System Context

```mermaid
flowchart LR
    User["Authenticated Browser User"] --> Web["React 19 + TypeScript SPA<br/>(Azure Static Web Apps / Vite)"]
    Web -->|"REST /api/v1 (JSON + HttpOnly cookie)"| Api["ASP.NET Core 10 LTS Web API<br/>(Azure App Service)"]
    Api --> App["RiskOps.Application<br/>(DTOs, Validators, Access Rules)"]
    App --> Domain["RiskOps.Domain<br/>(Entities, Scoring Engine, State Machines)"]
    Api --> Infra["RiskOps.Infrastructure<br/>(EF Core 10, Identity, QuestPDF, Worker)"]
    Infra --> Sql[("Microsoft SQL Server /<br/>Azure SQL Database")]
    Infra --> Blob["File Storage<br/>(Local Disk / Azure Blob)"]
    Api --> AI["Application Insights<br/>(Opt-in Telemetry)"]
```

## 2. Backend Layering & Dependency Rule

- **`RiskOps.Domain`** → No NuGet or project dependencies. Owns entities, enums, `DomainException` hierarchy, `RiskScoringEngine`, `InspectionWorkflow`, and `CorrectiveActionWorkflow`.
- **`RiskOps.Application`** → Depends on `Domain`, `FluentValidation`, and EF Core core abstractions (no SQL Server provider). Owns DTOs, request validators, `FacilityAccessService`, `FileValidationHelper`, `CodeAndConcurrencyHelper`, `DefaultChecklistTemplates`.
- **`RiskOps.Infrastructure`** → Depends on `Application` and `Domain`. Owns `RiskOpsDbContext`, `AuditSaveChangesInterceptor`, Identity (`ApplicationUser`/`ApplicationRole`), `TokenService`, `AuditService`, `LocalFileStorageService`, `AzureBlobStorageService`, `QuestPdfReportService`, `OverdueEscalationBackgroundService`, `DataSeeder`, and SQL Server migrations.
- **`RiskOps.Api`** → Depends on `Application` and `Infrastructure`. Owns v1 REST controllers, `CorrelationIdMiddleware`, `SecurityHeadersMiddleware`, `GlobalExceptionHandler` (RFC 9457 `ProblemDetails`), rate limiting, CORS, OpenAPI 3.1 + Swagger UI, and health checks.

## 3. Authentication & Session Design

1. User posts email/password to `POST /api/v1/auth/login` (rate limited).
2. ASP.NET Core Identity verifies password hash and enforces 5-attempt lockout (15 min).
3. Server issues:
   - Short-lived **JWT Access Token** (15 min, HMAC-SHA256) returned in JSON and held **strictly in React JS memory** (never `localStorage`/`sessionStorage`).
   - Cryptographically random **Refresh Token** set as an `HttpOnly`, `SameSite=Strict`, `Secure` (non-dev) cookie scoped to `/api/v1/auth`. Only its **SHA-256 hash** is stored in `RefreshTokens`.
4. `POST /api/v1/auth/refresh` rotates the refresh token on every call. Replay of a revoked token triggers **reuse detection** and revokes all active tokens for that user.
5. `POST /api/v1/auth/logout` revokes the cookie token and clears the cookie.
6. Frontend Vite dev server proxies `/api` to `http://localhost:5119` so `SameSite=Strict` cookies behave identically to production same-origin deployment.

## 4. Authorization Matrix

| Capability | Admin | Risk Engineer | Facility Manager | Maintenance Engineer | Management |
|---|:---:|:---:|:---:|:---:|:---:|
| Overview, Analytics, Reports | Org | Org | Assigned sites | Assigned actions | Org (RO) |
| Facilities (create/edit/delete) | Org | Read | Read assigned | Read context | Read |
| Assets (create/edit) | Org | Org | Assigned sites | Maintenance log | Read |
| Inspections (create/edit/approve) | Org | Org | Read assigned | — | Read |
| Risk Findings (create/reassess) | Org | Org | Read assigned | Read context | Read |
| Corrective Actions (create/assign/cancel) | Org | Org | Assigned sites | — | Read |
| Corrective Actions (start/progress/submit) | Org | Org | Assigned sites | Assigned only | — |
| Corrective Actions (verify/reject/reopen) | Org | Org | — | — | — |
| Attachments (upload) | Yes | Yes | Assigned sites | Assigned actions | — |
| Audit Logs | Org (RO) | — | — | — | — |
| Administration (Users, Scoring Config, Org) | Org | — | — | — | — |

## 5. Key Workflow State Machines

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> InProgress: start
    InProgress --> Submitted: submit (all items answered)
    Submitted --> UnderReview: begin-review
    UnderReview --> InProgress: return (notes required)
    UnderReview --> Approved: approve
    Approved --> [*]
```

```mermaid
stateDiagram-v2
    [*] --> Open
    Open --> Assigned: assign
    Assigned --> InProgress: start
    InProgress --> PendingVerification: complete (evidence notes)
    PendingVerification --> Completed: verify (Admin/RiskEngineer)
    PendingVerification --> Reopened: reject (reason required)
    Reopened --> InProgress: start
    Reopened --> Assigned: assign
    Completed --> Reopened: reopen (reason required)
    Open --> Cancelled: cancel (reason required)
    Assigned --> Cancelled: cancel
    InProgress --> Cancelled: cancel
    Reopened --> Cancelled: cancel
```

## 6. Architecture Decision Records (Summary)

- **ADR-001 — Pragmatic Clean Architecture (no MediatR):** Keeps compile-time boundaries clean while avoiding indirection bloat.
- **ADR-002 — Versioned `RiskScoringConfigs`:** Publishing new thresholds creates a new version rather than mutating historical rows, preserving exact auditability of past `RiskAssessments`.
- **ADR-003 — Server-calculated Risk Scores:** Clients submit only `Likelihood` (1–5) and `Severity` (1–5); backend computes `Score`, `RiskLevel`, and narrative explanation, backed by SQL Server `CHECK` constraints.
- **ADR-004 — Append-Only Enforcement:** `AuditLogs`, `RiskAssessments`, and `ActionHistory` implement `IAppendOnly`; `AuditSaveChangesInterceptor` rejects `Modified`/`Deleted` states.
- **ADR-005 — Sequence Code Generation Note:** Human-readable codes (`FAC-0001`, `RSK-2026-0001`) are guarded by unique `(OrganizationId, Code)` indexes. Under extreme concurrent bursts, a database sequence/retry policy can replace max-scan lookup.

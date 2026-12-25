# RiskOps Architecture & Security Design

## 1. System Context & Runtime Topology

```mermaid
flowchart LR
    User["Authenticated Browser User"] --> Web["React 19 + TypeScript SPA<br/>(Azure Static Web Apps Standard<br/>+ staticwebapp.config.json)"]
    Web -->|"Same-origin /api/v1 via SWA Linked Backend<br/>In-Memory JWT + HttpOnly SameSite=Strict Cookie"| Api["ASP.NET Core 10 LTS Web API<br/>(Azure App Service, Managed Identity)"]
    Api --> App["RiskOps.Application<br/>(DTOs, Validators, Access Rules, Helpers)"]
    App --> Domain["RiskOps.Domain<br/>(Entities, RiskScoringEngine, State Machines)"]
    Api --> Infra["RiskOps.Infrastructure<br/>(EF Core 10, Identity, QuestPDF, Worker)"]
    Infra --> Sql[("Azure SQL Database /<br/>SQL Server 2022")]
    Infra --> Blob["Azure Blob Storage<br/>(Private Container, RBAC,<br/>14d Soft Delete)"]
    Api --> KV["Azure Key Vault<br/>(RBAC, Purge Protection,<br/>@Microsoft.KeyVault refs)"]
    Api --> AI["Application Insights<br/>+ Log Analytics (Opt-in)"]
```

## 2. Backend Layering & Dependency Rule (Modular Monolith)

No circular dependencies exist; dependencies flow strictly inward toward `RiskOps.Domain`:

- **`RiskOps.Domain`** — **0 external NuGet packages.** Entities, enums, `DomainException` hierarchy (`ValidationDomainException`, `NotFoundException`, `ForbiddenException`, `ConflictException`, `ServiceUnavailableException`), `RiskScoringEngine`, `InspectionWorkflow`, `CorrectiveActionWorkflow`, and `ImpairmentWorkflow`.
- **`RiskOps.Application`** — Depends on `Domain`, `FluentValidation`, and EF Core abstractions (no SQL Server provider). DTOs, request validators (bounds on search, dates, and collection counts), `FacilityAccessService`, `FileValidationHelper`, `CodeAndConcurrencyHelper` (`SaveWithUniqueCodeRetryAsync`, `IdempotencyRecord` helpers, `EscapeCsv`), and `DefaultChecklistTemplates`.
- **`RiskOps.Infrastructure`** — Depends on `Application` and `Domain`. `RiskOpsDbContext` (global fail-closed tenant filters, `rowversion`, `CHECK` constraints, `NO ACTION` cross-entity FKs), `AuditSaveChangesInterceptor`, Identity (`ApplicationUser`/`ApplicationRole`), `TokenService`, `UserSessionValidator` (15s cached active-user + `SecurityStamp` validation with explicit eviction), `AuditService` (recursive redaction), `NotificationService` (preference-aware org notifications & announcements), `LocalFileStorageService` & `AzureBlobStorageService` (`DefaultAzureCredential` + cached container init + streaming SHA-256), `QuestPdfReportService` (`SemaphoreSlim(3,3)` + 10s timeout + Linux `fonts-dejavu-core` in `Dockerfile`), `OverdueEscalationBackgroundService` (batched `FacilityManager` notifications, overdue CAPA & Red-Tag alerts, token/idempotency pruning), `DataSeeder`, and SQL Server migrations (`001`–`005`).
- **`RiskOps.Api`** — Depends on `Application` and `Infrastructure`. 12 `/api/v1/*` controllers (incl. `ImpairmentsController`), `CorrelationIdMiddleware`, `SecurityHeadersMiddleware` (`OnStarting`), Serilog structured request logging (path only, query strings omitted), `GlobalExceptionHandler` (RFC 9457 `ProblemDetails`), post-auth partitioned rate limiters, strict CORS + `IOptions<CorsOptions>`, Kestrel hardening (`AddServerHeader = false`, 15 MB cap), graceful shutdown (`ShutdownTimeout = 20s`), native OpenAPI 3.1 + Bearer `OperationTransformer`, and safe JSON health checks (`/health/live`, `/health/ready`).

## 3. Authentication & Session Design

```mermaid
sequenceDiagram
    participant B as Browser SPA (React Memory)
    participant A as RiskOps.Api
    participant D as SQL Server (Identity + RefreshTokens)
    B->>A: POST /api/v1/auth/login (rate-limited per IP)
    A->>D: Verify PBKDF2 hash + lockout (5 fails / 15m)
    D-->>A: Valid user + roles + org_id
    A->>D: Insert SHA-256(refreshToken)
    A-->>B: 200 OK { accessToken (15m JWT) } + Set-Cookie HttpOnly SameSite=Strict
    B->>A: GET /api/v1/facilities (Authorization: Bearer JWT)
    A-->>B: 200 OK (tenant + facility-scoped data)
    Note over B,A: On 401 expiry (single-flight refresh)
    B->>A: POST /api/v1/auth/refresh (Origin checked + HttpOnly cookie)
    A->>D: Validate hash, not revoked, not locked out; rotate token
    Note over A,D: Replay of revoked token revokes ALL user tokens + writes AuditLog
```

## 4. Authorization Matrix

| Capability | Admin | Risk Engineer | Facility Manager | Maintenance Engineer | Management |
|---|:---:|:---:|:---:|:---:|:---:|
| Overview, Analytics, Reports | Org | Org | Assigned sites | Assigned actions | Org (RO) |
| Facilities (create/edit/delete) | Org | Read | Read assigned | Read context | Read |
| Assets (create/edit/delete/CSV import) | Org | Create/Edit/Import | Assigned sites | Maintenance log | Read |
| Inspections (create/edit/approve) | Org | Org | Read assigned | — | Read |
| Risk Findings (create/edit/reassess) | Org | Org | Read assigned | Read context | Read |
| Corrective Actions (create/assign/cancel) | Org | Org | Assigned sites | — | Read |
| Corrective Actions (start/progress/submit) | Org | Org | Assigned sites | Assigned only | — |
| Corrective Actions (verify/reject/reopen) | Org | Org | — | — | — |
| Fire-Protection Impairments (Red-Tag) | Org | Org | Assigned sites | — | Read |
| Attachments (upload/delete) | Org | Org | Facility/Asset/Action (assigned) | Assigned actions only | — |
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

## 6. Reliability, Observability & Scalability Patterns

- **Database resilience:** SQL Server `CommandTimeout(30)` + `EnableRetryOnFailure(5, 10s)`; multi-step approval/token rotations wrap relational transactions inside `CreateExecutionStrategy().ExecuteAsync`.
- **Idempotency:** Optional `Idempotency-Key` header (`<= 128` chars) on `POST /inspections`, `/risks`, `/actions` backed by `IdempotencyRecords` (24-hour TTL pruned by `OverdueEscalationBackgroundService`).
- **Concurrency:** `rowversion` optimistic concurrency (`409 Conflict` on stale writes) + `SaveWithUniqueCodeRetryAsync` (3-attempt retry on unique-code collisions).
- **Graceful shutdown & backpressure:** `HostOptions.ShutdownTimeout = 20s`; `SemaphoreSlim(3,3)` + 10s timeout on QuestPDF (`503 Retry-After: 5`).
- **Observability:** `X-Correlation-Id` end-to-end (rendered in frontend `ErrorBanner`), Serilog structured request logging (paths only, no query strings), opt-in Application Insights telemetry, safe JSON `/health/live` & `/health/ready`.

## 7. Architecture Decision Records (ADRs)

- **ADR-001 — Pragmatic Clean Architecture (Modular Monolith, No MediatR):** Keeps compile-time layer boundaries strict without microservices or indirection overhead.
- **ADR-002 — Versioned `RiskScoringConfigs`:** Publishing new thresholds inserts a new version rather than mutating old rows, preserving audit accuracy of historical `RiskAssessments`.
- **ADR-003 — Server-Authoritative 5×5 Risk Scoring:** Clients submit only `Likelihood` (1–5) and `Severity` (1–5); backend computes score, classification, SLA, and explanation, reinforced by SQL Server `CHECK` constraints.
- **ADR-004 — Append-Only Persistence Boundary:** `AuditLogs`, `RiskAssessments`, and `ActionHistory` implement `IAppendOnly`; `AuditSaveChangesInterceptor` blocks `Modified`/`Deleted` states.
- **ADR-005 — Unique-Code Retry vs. SQL Server `SEQUENCE`:** Codes (`FAC-0001`, `RSK-2026-0001`) currently use indexed prefix `ORDER BY DESC LIMIT 1` + unique index + `SaveWithUniqueCodeRetryAsync` (3 attempts), avoiding provider-specific T-SQL drift until sustained write bursts justify migrating to SQL Server `SEQUENCE`.
- **ADR-006 — Same-Origin SWA Linked Backend:** `infra/main.bicep` uses Static Web Apps `Standard` + `linkedBackends` so `/api/*` shares the SPA origin, preserving `SameSite=Strict` refresh cookies in Azure without CORS credential fragility.
- **ADR-007 — Bounded Synchronous PDF vs. Async Queue:** QuestPDF renders fast (<500 ms for bounded 100-row reports) under `SemaphoreSlim(3,3)` + 10s wait timeout (`503`). Move to a durable async job queue + Blob output only when report portfolios exceed ~500 rows or P95 > 5 s.
- **ADR-008 — Evaluated Deferred Enterprise Capabilities:** MFA & Microsoft Entra ID SSO (recommended for regulated enterprise tenants), distributed rate limiting / Azure Front Door WAF (needed beyond 1 App Service instance), and Microsoft Defender for Storage malware scanning (enable on production Blob accounts) are intentionally deferred to avoid paid cloud infrastructure or unnecessary auth coupling in this portfolio release.

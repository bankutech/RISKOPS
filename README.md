# RiskOps

### Enterprise Property Risk Intelligence & Loss Prevention Platform

![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0_LTS-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?style=flat-square&logo=react&logoColor=0f172a)
![TypeScript 5.8](https://img.shields.io/badge/TypeScript-5.8-3178C6?style=flat-square&logo=typescript&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server-EF_Core_10-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)
![Azure Bicep](https://img.shields.io/badge/Azure-Key_Vault_%2B_MI_Bicep-0078D4?style=flat-square&logo=microsoftazure&logoColor=white)
![Independent Portfolio](https://img.shields.io/badge/Portfolio-Independent_Educational-475569?style=flat-square)

> **Independent Educational Portfolio Disclaimer:** RiskOps is inspired by the general domain of commercial property risk engineering and loss prevention (*"most losses are preventable"*). It is **not** affiliated with, endorsed by, or modeled on any proprietary system, data, or branding of FM (Factory Mutual) or any insurer. Risk scores are deterministic relative prioritization indicators and do **not** predict actual insurance losses, claim amounts, or financial damage.

---

## Table of Contents

1. [Project Identity & Overview](#1-project-identity--overview)
2. [Real-World Problem Statement](#2-real-world-problem-statement)
3. [Proposed Solution](#3-proposed-solution)
4. [Core Capabilities](#4-core-capabilities)
5. [Target Users & Role-Based Functionality](#5-target-users--role-based-functionality)
6. [Technology Stack](#6-technology-stack)
7. [System Architecture](#7-system-architecture)
8. [Data Flow & Application Lifecycle](#8-data-flow--application-lifecycle)
9. [Risk Scoring Methodology](#9-risk-scoring-methodology)
10. [Inspection & CAPA Workflows](#10-inspection--capa-workflows)
11. [Security Architecture](#11-security-architecture)
12. [Database Design](#12-database-design)
13. [Reporting & Analytics](#13-reporting--analytics)
14. [Infrastructure & Deployment Architecture](#14-infrastructure--deployment-architecture)
15. [Engineering Decisions, Verification & Limitations](#15-engineering-decisions-verification--limitations)
16. [Quickstart & Documentation](#16-quickstart--documentation)

---

## 1. Project Identity & Overview

**RiskOps** is a multi-tenant enterprise web platform engineered with **C# / ASP.NET Core 10 LTS**, **Microsoft SQL Server**, **React 19 + TypeScript**, and **Microsoft Azure IaC**. It serves as a single, audited system of record for identifying physical property and operational hazards, running standardized engineering inspections, calculating transparent risk scores, governing corrective and preventive actions (CAPA) to verified closure, and reporting portfolio-wide risk trends.

![RiskOps Executive Risk Intelligence Overview](docs/screenshots/overview.png)

---

## 2. Real-World Problem Statement

Organizations operating multiple industrial, manufacturing, cold-chain, or logistics sites frequently struggle with fragmented loss-prevention records:

- Equipment inventories live in static spreadsheets detached from maintenance history.
- Site inspection checklists sit in email attachments with no enforced review or approval workflow.
- Risk ratings are subjective, inconsistently calculated in client forms, and lose historical context once updated.
- Corrective actions lack clear ownership, independent verification, and automated overdue escalation.
- Leadership lacks real-time visibility into which facilities hold the highest concentration of critical, unmitigated risks.

---

## 3. Proposed Solution

RiskOps unifies the entire preventive risk-engineering loop onto one strongly typed, tenant-isolated, role-secured platform where the **backend is the sole authority** for every score, state transition, permission check, and audit event:

```text
Facility → Asset Inventory → Digital Inspection → Risk Finding (Server 5×5 Score)
    → Corrective Action (CAPA) → Evidence Upload → Independent Verification
    → Residual Risk Reassessment (Delta Tracking) → PDF / CSV Reports → Immutable Audit Trail
```

---

## 4. Core Capabilities

| Module | Implemented Functionality |
|---|---|
| **Organization & Facilities** | Multi-tenant organizations, facility registry (type, status, floor area, year built, occupants, operations), site manager assignment, full Edit/Delete modals with `rowversion` concurrency, dedicated facility overview with risk snapshot & audit feed |
| **Asset Inventory** | 7 industrial categories (Electrical, Fire Protection, Machinery, Water, Storage, Emergency, Building), server-side search/filter/sort/pagination, criticality & status tracking, maintenance activity logging, full Edit/Delete modals, linked inspection & risk history |
| **Digital Inspections** | Custom reusable inspection templates (CRUD + soft-deactivate), auto-populated loss-prevention checklists, facility asset multi-select scoping, optional recurring schedule (7–365 days; approving auto-spawns next `Draft` cycle once), `Idempotency-Key` deduplication, per-item evaluation, direct risk creation from failed items, enforced lifecycle with mandatory rework justification |
| **Risk Register & Engine** | Versioned 5×5 `Likelihood × Severity` scoring engine, **dry-run Threshold Impact Preview (`POST /admin/scoring-configs/preview-impact`)** showing band shifts before publishing, narrative score explanation + non-actuarial disclaimer, append-only reassessment trail, residual risk reduction delta badge (e.g., `20 → 3 (-85%)`), matrix drill-down filtering, formula-safe CSV export |
| **Fire-Protection Impairments (Red-Tag Permits)** | Dedicated `/impairments` workflow tracking temporary outages of sprinklers, fire pumps, alarms, and utilities (`Scheduled → Active → Restored` / `Cancelled`), linked facility & asset, fire-watch tracking, compensatory precautions, overdue detection, automatic `Critical` alert notifications when activated without fire watch, and active-permit banner on `Overview` |
| **Corrective Actions (CAPA)** | Linked to findings, optional prerequisite dependency (`dependsOnActionId` blocks verification with `409` until prerequisite completes), assignment, priority, due dates, progress tracking (0–100%), technical comments, evidence uploads, independent verification/rejection/reopen/cancellation workflow, **configurable per-org overdue escalation policy** (Tiers 1–3, reflected live on the actions header) via background worker |
| **In-App Notifications** | Live unread bell badge & drawer, per-category user preferences, click-to-navigate (`/`-validated relative links), mark read / mark all read, auto-alerts on inspection/CAPA assignments, submissions, reviews, and escalations, plus Admin organization-wide announcements |
| **Executive Dashboard & Analytics** | Live database KPIs, **Facility Risk Rankings** (weighted exposure index + disclaimer), **Reassessment Recommendations** (post-CAPA & >60d High/Critical), Inspection Completion %, CAPA On-Time Closure %, Avg Score Reduction %, Overdue PM Assets, interactive 5×5 matrix heatmap, facility comparison, 6-month trend, urgent overdue table, recent audit stream, context-aware PDF button (`Portfolio Executive PDF` ↔ `Facility Risk PDF`) |
| **Reports & Exports** | Server-side QuestPDF reports (`Facility Risk`, `Executive Summary`, `Inspection`, `Corrective Actions`, `Overdue Actions`, **`Asset Maintenance & Lifecycle`**, **`Historical Comparison`**) under a bounded concurrency gate, plus formula-safe CSV exports (`Risk Register`, `Corrective Actions`, `Historical Comparison`) |
| **Audit & Administration** | Immutable append-only audit trail with JSON before/after inspection, copyable JSON payloads, case-insensitive action filtering (Admin-only, recursive secret redaction), user/role/site management, org profile editor, self-service Change Password modal (with `SecurityStamp` rotation), versioned risk scoring thresholds + **what-if Impact Preview**, **CAPA escalation policy**, **inspection template builder (create/edit/deactivate)**, and **announcement broadcaster** |
| **Power-User UX** | Zero-dependency **`Ctrl+K` Command Palette** (native `<dialog>`) searching authorized routes + live facilities/assets/inspections/risks/actions, URL-synced filters across all 6 list pages, copyable error `Reference ID`, and clean **`@media print` field summaries** on inspection & risk detail pages |

![RiskOps Risk Finding Detail with Explainable Score Breakdown](docs/screenshots/risk-detail.png)

---

## 5. Target Users & Role-Based Functionality

All access boundaries are enforced server-side via ASP.NET Core Identity roles, tenant global query filters, and resource-level checks (`IFacilityAccessService`):

| Role | Scope | Primary Capabilities |
|---|---|---|
| **Administrator** | Organization-wide | Users, roles, facilities (incl. delete), versioned scoring thresholds, org profile, read-only Audit Logs, all operational workflows |
| **Risk Engineer** | Organization-wide | Conduct/submit/review/approve inspections, record/edit/reassess risks, create and independently verify/reopen CAPAs, upload technical evidence |
| **Facility Manager** | Assigned sites only | Manage site assets, monitor facility risks, assign/cancel CAPAs, upload facility/asset/action evidence, review site reports (`403` on unassigned sites) |
| **Maintenance Engineer** | Assigned CAPAs only | Log asset maintenance, update assigned CAPA progress/comments, upload completion evidence, submit for verification (cannot self-verify or upload to Facility/Asset/Inspection/RiskFinding) |
| **Management** | Organization-wide (RO) | Read-only executive dashboards, facility comparisons, analytics, and management PDF reports (writes rejected with `403`) |

---

## 6. Technology Stack

| Layer | Technologies |
|---|---|
| **Frontend** | React 19, TypeScript 5.8 (strict mode), Vite 6.4, React Router v7, TanStack Query v5, Recharts 2.15, Lucide Icons, custom CSS design system (`tokens.css`, `global.css`) |
| **Backend** | C#, ASP.NET Core 10.0 LTS Web API, Entity Framework Core 10.0.16, LINQ, FluentValidation 12.2.0, ASP.NET Core Identity, JWT Bearer + rotating `HttpOnly` refresh cookies, native OpenAPI 3.1 + Swagger UI, QuestPDF 2026.9.2 (Community License), Serilog, `Azure.Identity 1.21.0`, `Azure.Storage.Blobs 12.30.2` |
| **Database** | Microsoft SQL Server / Azure SQL Database (Code-First EF Core migrations `001`–`005`, `rowversion`, `CHECK` constraints, `ON DELETE NO ACTION` FKs, composite/unique indexes) |
| **Cloud Target** | Microsoft Azure Bicep (`infra/main.bicep`): App Service (Linux `.NET 10`, System-Assigned Managed Identity), Azure Key Vault (RBAC + purge protection), Azure SQL Database, private Blob Storage (RBAC + 14-day soft delete), Application Insights + Log Analytics, Static Web Apps (`Standard` + Linked Backend) |
| **Quality & DevOps** | xUnit, `WebApplicationFactory`, Vitest 5.1.2, React Testing Library, Playwright (headless Edge E2E), GitHub Actions CI (`sqlserver-smoke` with live API boot + PDF check, **`e2e` Playwright Chromium**, `docker`, `bicep`, NuGet/npm audits), manual OWASP ZAP baseline workflow |
| **AI / ML** | **None.** Risk scores and escalations are 100% deterministic, auditable engineering rules. |

---

## 7. System Architecture

RiskOps is structured as a **Pragmatic Clean Architecture modular monolith** with strictly inward compile-time dependencies (`RiskOps.Domain` has zero external NuGet packages), avoiding microservices and indirection bloat.

```mermaid
flowchart LR
    User["Authenticated Browser User"] --> Web["React 19 + TypeScript SPA<br/>(Azure Static Web Apps Standard<br/>+ staticwebapp.config.json)"]
    Web -->|"Same-origin /api/v1 via Linked Backend<br/>In-Memory JWT + HttpOnly SameSite=Strict Cookie"| Api["RiskOps.Api<br/>(ASP.NET Core 10 LTS, Managed Identity)"]
    Api --> App["RiskOps.Application<br/>(DTOs, Validators, Access Rules, Helpers)"]
    App --> Domain["RiskOps.Domain<br/>(Entities, Scoring Engine, State Machines)"]
    Api --> Infra["RiskOps.Infrastructure<br/>(EF Core 10, Identity, QuestPDF, Worker)"]
    Infra --> Sql[("Azure SQL Database /<br/>SQL Server 2022")]
    Infra --> Blob["Azure Blob Storage<br/>(Private, RBAC, 14d Soft Delete)"]
    Api --> KV["Azure Key Vault<br/>(RBAC, Purge Protection)"]
    Api --> AI["Application Insights<br/>+ Log Analytics (Opt-in)"]
```

---

## 8. Data Flow & Application Lifecycle

1. **Request entry:** Browser sends relative `/api/v1/*` requests (Vite proxy in dev; SWA Linked Backend in Azure) with an in-memory Bearer JWT (`Authorization` header) and `HttpOnly` cookie on `/api/v1/auth/*`.
2. **Middleware pipeline:** `CorrelationIdMiddleware` (`X-Correlation-Id`) → `SecurityHeadersMiddleware` (registered via `OnStarting` so 4xx/5xx retain headers) → `SerilogRequestLogging` (path only, query strings omitted) → `GlobalExceptionHandler` (RFC 9457 `ProblemDetails`, zero stack traces) → `RequestTimeouts` (30s default / 60s reports) → CORS → partitioned `RateLimiter` (`auth` per-IP, `uploads` per-user/IP) → Authentication & Authorization.
3. **Validation & domain rules:** FluentValidation checks schema, string/search lengths (200 chars), date ranges (`fromUtc <= toUtc`), and collection caps (200 IDs / 10 roles). Domain services compute scores and enforce state-machine transitions.
4. **Persistence & side effects:** EF Core applies fail-closed global tenant filters (`Guid.Empty` when unauthenticated), `rowversion` optimistic concurrency, `AuditSaveChangesInterceptor` (UTC timestamps + blocks `Modified`/`Deleted` on append-only entities), SQL `CHECK` constraints, and retry-on-failure (`5 × 10s`, 30s command timeout).
5. **Graceful shutdown:** `HostOptions.ShutdownTimeout` (20s) drains in-flight requests and PDF renders on `SIGTERM`.

---

## 9. Risk Scoring Methodology

Implemented solely inside [RiskScoringEngine.cs](src/RiskOps.Domain/Services/RiskScoringEngine.cs) — client-submitted scores or classifications are never accepted:

$$\text{Risk Score} = \text{Likelihood}\;(1\text{–}5) \times \text{Severity}\;(1\text{–}5) \in [1, 25]$$

| Band (Default v1) | Score Range | Default Target SLA | Action Guidance |
|---|---|---|---|
| **Low** | 1–4 | 90 days | Routine monitoring and preventive maintenance |
| **Moderate** | 5–9 | 60 days | Planned maintenance cycle risk reduction |
| **High** | 10–16 | 30 days | Prioritized engineering corrective action & tracking |
| **Critical** | 17–25 | 7 days | Immediate engineering attention, containment & executive escalation |

Thresholds and SLAs are configurable by Administrators via **versioned `RiskScoringConfigs`** (publishing creates a new version; historical `RiskAssessments` retain the exact version used). Every finding keeps an append-only reassessment trail so post-mitigation score reductions remain auditable.

---

## 10. Inspection & CAPA Workflows

![RiskOps Digital Inspections List](docs/screenshots/inspections.png)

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
    PendingVerification --> Completed: verify (Admin / RiskEngineer)
    PendingVerification --> Reopened: reject (reason required)
    Reopened --> Assigned: assign
    Reopened --> InProgress: start
    Completed --> Reopened: reopen (reason required)
    Open --> Cancelled: cancel (reason required)
    Assigned --> Cancelled: cancel
    InProgress --> Cancelled: cancel
    Reopened --> Cancelled: cancel
```

Overdue non-terminal actions are escalated automatically by `OverdueEscalationBackgroundService`: **Tier 1** (1–7 days overdue), **Tier 2** (8–14 days), and **Tier 3** (>14 days), while also pruning expired/revoked refresh tokens (>30 days) and expired `IdempotencyRecords` (>24 hours).

---

## 11. Security Architecture

Mapped against OWASP Top 10 (2021) in [docs/SECURITY.md](docs/SECURITY.md):

- **Authentication & Sessions:** ASP.NET Core Identity (`PBKDF2-HMAC-SHA512`), 5-attempt/15-min lockout (checked on login & refresh), 15-min JWT strictly in JS memory (never `localStorage`), single-flight rotating `HttpOnly`/`SameSite=Strict`/`Secure` refresh cookies stored SHA-256 hashed with replay revocation + `Auth.RefreshTokenReuseDetected` audit event, `Origin` CSRF allowlist check, `SecurityStamp` rotation on deactivation, and high-entropy non-placeholder `Jwt:SigningKey` startup guard.
- **Authorization & Isolation:** Fail-closed global tenant filters, role attributes + `IFacilityAccessService` resource checks on all reads and writes (incl. attachment write-role checks blocking `MaintenanceEngineer` uploads outside assigned actions).
- **Upload & Path Safety:** Extension allowlist (`.pdf`, `.png`, `.jpg`, `.jpeg`, `.webp`, `.txt`, `.csv`), magic-byte inspection, 10 MB cap, random GUID storage keys, trailing-separator path-traversal guard (rejects sibling prefixes, rooted keys, and `..`), orphan rollback on DB failure, `nosniff` + `Content-Disposition: attachment`.
- **Hardening & Supply Chain:** Kestrel `AddServerHeader = false`, 15 MB global cap, `appsettings.Production.json` disables demo seeding/Swagger/auto-migrate, `VITE_SHOW_DEMO_ACCOUNTS` gates dev hints off prod bundles, strict SPA CSP/HSTS in `staticwebapp.config.json`, recursive audit secret redaction, fully pinned NuGet packages (**0 CVEs**), and **`npm audit`: 0 vulnerabilities**.

---

## 12. Database Design

Defined via EF Core 10 Code-First in `RiskOpsDbContext` with 5 migrations (`001_InitialCreate.sql`, `002_AddPerformanceIndexes.sql`, `003_AddIdempotencyRecords.sql`, `004_AddEnterpriseFeatures.sql`, `005_AddImpairmentPermits.sql`, combined `full_idempotent.sql`):

- **24 domain & identity tables** (core 18 tables + `Notifications`, `NotificationPreferences`, `InspectionTemplates`, `InspectionTemplateItems`, `EscalationPolicies`, **`ImpairmentPermits`**, plus `Inspections` recurrence/template columns and `CorrectiveActions.DependsOnActionId`).
- **Integrity:** SQL Server `rowversion` optimistic concurrency, `CHECK` constraints (`Likelihood/Severity 1..5`, `Score = L * S`, `Progress 0..100`, `Escalation 0..3`, `Recurrence 7..365`, `EscalationPolicy Tier1/Tier2/Reminder`), `ON DELETE NO ACTION` cross-entity & self-referencing FKs (prevents Error 1785 multiple cascade paths), tenant-scoped unique indexes, and UTC `datetime2` timestamps. See [docs/database.md](docs/database.md).

---

## 13. Reporting & Analytics

- **Interactive Analytics:** `Overview` and `Analytics` pages render live SQL aggregations (KPIs, facility risk rankings, reassessment recommendations, 5×5 matrix drill-down, facility comparison, category breakdown, 6-month trend) with facility/date filters, `AbortSignal` cancellation, and route-level lazy loading keeping the **`407.45 kB` Recharts chunk** off non-chart routes (`index` bundle **`266.46 kB` / `81.34 kB` gzip**).
- **Server-Side PDF & CSV:** 7 QuestPDF report types (incl. `Asset Maintenance & Lifecycle` and `Historical Comparison`) under `SemaphoreSlim(3, 3)` with a 10-second timeout (`503 Retry-After: 5`) + formula-injection-neutralized CSV exports (`Risk Register`, `Corrective Actions`, `Historical Comparison`). On `Overview`, selecting a specific facility dynamically switches the report button from **`Portfolio Executive PDF`** to **`Facility Risk PDF`**.

![RiskOps Analytics & Risk Intelligence](docs/screenshots/analytics.png)

---

## 14. Infrastructure & Deployment Architecture

- **Azure Bicep (`infra/main.bicep`):** Linux App Service (`.NET 10`, `clientAffinityEnabled: false`, `http20Enabled: true`, `alwaysOn: true`, System-Assigned Managed Identity), Azure Key Vault (RBAC, 90d soft delete, purge protection, `@Microsoft.KeyVault` secret refs), Azure SQL Database (Basic, TLS 1.2+, TDE, automated PITR backups), private Blob Storage (`allowSharedKeyAccess: false`, RBAC `Storage Blob Data Contributor`, **14-day blob & container soft delete**), Application Insights + Log Analytics, and Static Web Apps (`Standard` SKU + `linkedBackends` for same-origin `/api/*`).
- **Container & CI/CD:** Multi-stage non-root [Dockerfile](Dockerfile) (`curl` healthcheck + QuestPDF Linux font libraries) with [.dockerignore](.dockerignore). [ci.yml](.github/workflows/ci.yml) runs Release build/test/publish, NuGet & npm vulnerability gates, a **SQL Server 2022 service container** running `full_idempotent.sql` twice + **live `RiskOps.Api` boot (`/health/ready`, JWT login, `/analytics/intelligence`, `/impairments`, and QuestPDF `%PDF` verification)**, **Playwright Chromium E2E**, `az bicep build`, and Docker image build + non-root `/health/live` smoke check on GitHub's temporary runners (no local Docker required). A manual-only [dast-zap.yml](.github/workflows/dast-zap.yml) workflow supports staging OWASP ZAP baseline scans.

---

## 15. Engineering Decisions, Verification & Limitations

### Verified Checks

| Check | Result |
|---|---|
| `dotnet build RiskOps.sln -c Release` | **0 warnings, 0 errors** (`5.40 s`) |
| `RiskOps.Tests.Unit` (xUnit, Release) | **68 / 68 passed** (`2 s`, incl. `ImpairmentWorkflow`, escalation policy, prerequisite & recurrence rules) |
| `RiskOps.Tests.Integration` (xUnit, Release, SQLite in-memory) | **35 / 35 passed** (`19 s`, incl. scoring impact preview, Red-Tag permit lifecycle/alerts/isolation, `SecurityStamp` rotation, case-insensitive audit filter, bulk CSV asset import) |
| `frontend` `tsc -b && vite build` | **0 errors** (`4.18 s`, `271.82 kB` entry JS / `82.94 kB` gzip) |
| `frontend` Vitest `v5.1.2` | **18 / 18 passed** (`6.37 s`, incl. `CommandPalette` `Ctrl+K` RBAC, `RiskMatrix` roving focus, `ReportsPage` scoping) |
| `frontend` Playwright E2E (headless Edge, 17 routes + 5-role + Red-Tag) | **4 / 4 passed** (`1.1 m`, URL filter reload, `Ctrl+K`, Preview Impact, Edit Template, a11y checks, Red-Tag permit lifecycle) |
| Dependency audits (NuGet transitive + `npm audit`) | **0 NuGet CVEs (6 projects) · 0 npm vulnerabilities** |

### Known Limitations & Unverified Infrastructure

- **Not run locally** (Windows 11 ARM64 host without live SQL Server, running Docker daemon, Azure CLI, or OWASP ZAP): live SQL Server 2022 DDL/execution plans, `docker build` runtime smoke test, `az bicep build`, OWASP ZAP baseline scan, and live Azure staging deployment (configured to run on GitHub Actions x64 runners / staging when authorized).
- **Evaluated & deferred enterprise items (ADR-008):** MFA / Microsoft Entra ID SSO, distributed edge rate limiting & Azure WAF (beyond 1 instance), Microsoft Defender for Storage malware scanning, SQL Server `SEQUENCE` code generation (currently unique-index + 3-attempt retry), and async background PDF job queue (currently bounded `SemaphoreSlim(3,3)`).
- **QuestPDF license:** Configured as `LicenseType.Community` (free for individual/educational/portfolio projects and orgs < \$1M USD annual revenue; commercial Enterprise license required above).

---

## 16. Quickstart & Documentation

```powershell
# 1. Generate local dev secrets (never committed)
.\scripts\setup-dev-secrets.ps1 -SqlPassword "<STRONG_SQL_PASSWORD>"

# 2. Apply SQL Server schema (use Azure SQL Free Offer or x64 SQL Server / Docker)
sqlcmd -S <server> -d RiskOpsDb -U <user> -P "<pw>" -I -b -i infra/sql/full_idempotent.sql

# 3. Start API (:5119, Swagger at /swagger) & React SPA (:5173)
dotnet run --project src/RiskOps.Api
cd frontend && npm ci && npm run dev
```

*(Quick reviewer demo without Docker or SQL Server: run `.\scripts\start-demo.ps1` to launch the isolated test-only `tests/RiskOps.E2eHost` sandbox + Vite UI with sample credentials printed in terminal. Playwright E2E: `cd frontend && npm run test:e2e`. See [CONTRIBUTING.md](CONTRIBUTING.md) for stack guardrails & PR checklist.)*

| Document | Contents |
|---|---|
| [docs/architecture.md](docs/architecture.md) | Clean Architecture, sequence & state diagrams, RBAC matrix, ADR-001 to ADR-008 |
| [docs/SECURITY.md](docs/SECURITY.md) | OWASP Top 10 (2021) matrix, upload security, residual risks |
| [docs/database.md](docs/database.md) | ER diagram, constraints, indexes, retention & privacy governance |
| [docs/api-contracts.md](docs/api-contracts.md) | REST `/api/v1/*` contract summary (plus `src/RiskOps.Api/RiskOps.Api.http`) |
| [docs/ENVIRONMENT.md](docs/ENVIRONMENT.md) | Dev / Test / Prod env vars, `user-secrets`, Key Vault mapping, `VITE_*` |
| [docs/deployment-azure.md](docs/deployment-azure.md) | Azure deployment guide, PITR/rollback/alerting runbook, ARM64 SQL guide |
| [docs/testing.md](docs/testing.md) | Test pyramid, verified results, and honest scope notes |

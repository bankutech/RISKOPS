# RiskOps

### Enterprise Property Risk Intelligence & Loss Prevention Platform

![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0_LTS-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?style=flat-square&logo=react&logoColor=0f172a)
![TypeScript 5.8](https://img.shields.io/badge/TypeScript-5.8-3178C6?style=flat-square&logo=typescript&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server-EF_Core_10-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)
![Azure Ready](https://img.shields.io/badge/Azure-Bicep_Template-0078D4?style=flat-square&logo=microsoftazure&logoColor=white)
![License Note](https://img.shields.io/badge/Portfolio-Independent_Educational-475569?style=flat-square)

**RiskOps** is a full-stack enterprise web platform built to help multi-site organizations identify physical and operational property risks, execute structured engineering inspections, compute explainable 5×5 risk scores, drive corrective and preventive actions (CAPA) to verified closure, generate PDF/CSV management reports, and preserve an immutable audit trail.

> **Independent Educational Portfolio Disclaimer:** RiskOps is inspired by the general domain of commercial property risk engineering and loss prevention (*"most losses are preventable"*). It is **not** affiliated with, endorsed by, or modeled on any proprietary system, data, or branding of FM (Factory Mutual) or any insurer. Risk scores are deterministic prioritization indicators and do **not** predict actual insurance losses, claim amounts, or financial damage.

---

## Table of Contents

- [Why RiskOps](#why-riskops)
- [Architecture](#architecture)
- [Technology Stack](#technology-stack)
- [Core Modules](#core-modules)
- [Roles & Access Control](#roles--access-control)
- [Engineering Highlights & Measured Results](#engineering-highlights--measured-results)
- [Repository Structure](#repository-structure)
- [Local Setup & Quickstart](#local-setup--quickstart)
- [Seeded Demo Environment](#seeded-demo-environment)
- [Testing & Verification](#testing--verification)
- [API, Azure & Deployment](#api-azure--deployment)
- [Documentation](#documentation)
- [Licensing & Known Limitations](#licensing--known-limitations)
- [Future Roadmap](#future-roadmap)

---

## Why RiskOps

Industrial and commercial operators often track facility equipment in spreadsheets, site surveys in documents, and remediation follow-ups in email threads—making it difficult to answer:

- *Which facilities carry the highest concentration of critical, unmitigated risk right now?*
- *Which corrective actions are overdue, and who owns them?*
- *Why did a finding receive its risk score, and how did remediation change that score over time?*
- *Who changed what record, and when?*

RiskOps unifies the complete workflow on a single relational system of record:

```text
Facility → Asset Inventory → Digital Inspection → Risk Finding (5×5 Score)
    → Corrective Action (CAPA) → Evidence Upload → Independent Verification
    → Residual Reassessment → Executive Analytics & PDF Reports → Immutable Audit Log
```

---

## Architecture

RiskOps follows **Pragmatic Clean Architecture** across four .NET 10 LTS projects with strict inward dependencies (`Domain` has zero external packages) paired with a route-split React 19 + TypeScript SPA.

```mermaid
flowchart LR
    Browser["Browser Client"] --> SPA["React 19 + TypeScript SPA<br/>(Vite / Azure Static Web Apps)"]
    SPA -->|"REST /api/v1<br/>In-Memory JWT + HttpOnly Cookie"| API["RiskOps.Api<br/>(ASP.NET Core 10 LTS)"]
    API --> APP["RiskOps.Application<br/>(DTOs, FluentValidation, Access Rules)"]
    APP --> DOM["RiskOps.Domain<br/>(Entities, Scoring Engine, State Machines)"]
    API --> INFRA["RiskOps.Infrastructure<br/>(EF Core 10, Identity, QuestPDF, Worker)"]
    INFRA --> SQL[("Microsoft SQL Server /<br/>Azure SQL Database")]
    INFRA --> STORE["Attachment Storage<br/>(Local Disk / Azure Blob)"]
    API --> AI["Application Insights<br/>(Opt-in Telemetry)"]
```

### Design Principles Applied
- **Backend as the sole authority:** Risk scores, workflow state transitions, role checks, tenant scoping, and audit events are always enforced server-side.
- **No unnecessary bloat:** No MediatR indirection, no Redis/Kubernetes/microservices until measured load justifies them, and no alternative backend stacks.
- **Fail-closed security:** Unauthenticated queries evaluate to an empty tenant scope; missing JWT signing keys fail fast on startup; errors return RFC 9457 `ProblemDetails` without stack traces.

---

## Technology Stack

| Layer | Technologies |
|---|---|
| **Frontend** | React 19, TypeScript 5.8 (strict mode), Vite 6, React Router v7, TanStack Query v5, Recharts, Lucide Icons, custom modern CSS design system |
| **Backend** | C#, ASP.NET Core 10 LTS Web API, Entity Framework Core 10, LINQ, FluentValidation, ASP.NET Core Identity, JWT Bearer + rotating `HttpOnly` refresh cookies, native OpenAPI 3.1 + Swagger UI, QuestPDF, Serilog |
| **Database** | Microsoft SQL Server (Code-First EF Core migrations, `rowversion` optimistic concurrency, `CHECK` constraints, composite/unique indexes, `ON DELETE NO ACTION` FK safety) |
| **Cloud Target** | Microsoft Azure (App Service, Azure SQL Database, Azure Blob Storage adapter, Application Insights hook, Static Web Apps) via `infra/main.bicep` |
| **Quality & DevOps** | xUnit, `WebApplicationFactory`, Vitest, React Testing Library, GitHub Actions CI, Docker, `dotnet-ef`, `sqlcmd` |

---

## Core Modules

| Module | Capabilities |
|---|---|
| **Organization & Facilities** | Multi-tenant organizations, facility registry, site types/statuses, floor area & operations metadata, manager assignments, dedicated facility overview with risk & audit feed |
| **Asset Management** | 7 industrial categories (Electrical, Fire Protection, Machinery, Water, Storage, Emergency, Building), search/filter/sort/paginate, criticality tracking, maintenance log & inspection/risk linkage |
| **Digital Inspections** | Auto-populated industrial loss-prevention checklists, asset scope selection, observations, attachments, strict lifecycle: `Draft → InProgress → Submitted → UnderReview → Approved` (plus rework return with mandatory notes) |
| **Risk Assessment Engine** | Configurable, versioned 5×5 `Likelihood × Severity` model (`1–4 Low`, `5–9 Moderate`, `10–16 High`, `17–25 Critical`), server-side scoring only, human-readable explanations, non-actuarial disclaimer, append-only reassessment history & residual delta tracking |
| **Corrective Actions (CAPA)** | Linked to findings, assignment, priority, due dates, progress %, technical comments, evidence uploads, verification/rejection/reopen/cancellation workflow, automated overdue identification & escalation Tiers 1–3 |
| **Monitoring Dashboard** | Live database KPIs, interactive 5×5 risk matrix heatmap (click any cell to drill down), facility comparison chart, 6-month trend chart, urgent overdue list, recent activity feed, facility & date filters |
| **Reporting & Analytics** | Server-side PDF reports (`Facility Risk`, `Executive Summary`, `Inspection`, `Corrective Actions`, `Overdue Actions`) via QuestPDF, plus formula-injection-safe CSV exports (bounded to 5,000 rows) |
| **Audit & Administration** | Append-only audit trail with JSON before/after inspection (Admin-only), user/role/site management, org profile editor, and versioned risk scoring threshold configurator |

---

## Roles & Access Control

All permissions are enforced on the backend via ASP.NET Core Identity roles, tenant global query filters, and resource-level authorization checks:

| Role | Scope & Key Capabilities |
|---|---|
| **Administrator** | Organization-wide management of users, roles, facilities, versioned scoring rules, audit logs, and all operational modules |
| **Risk Engineer** | Conducts/reviews/approves inspections, logs and reassesses risks, creates and independently verifies/reopens corrective actions |
| **Facility Manager** | Scoped strictly to **assigned facilities**; registers/manages assets, monitors risks, assigns corrective actions, reviews reports |
| **Maintenance Engineer** | Scoped strictly to **assigned corrective actions**; logs maintenance, updates progress, uploads evidence, submits for verification (cannot self-verify) |
| **Management** | Read-only executive access to dashboards, facility comparisons, analytics, and management reports (writes rejected with `403`) |

---

## Engineering Highlights & Measured Results

### Security
- **Zero JWTs in `localStorage`:** 15-minute access token held strictly in React memory; rotating `HttpOnly`, `SameSite=Strict`, `Secure` (non-dev) refresh token cookie stored SHA-256 hashed in SQL Server with replay/reuse revocation.
- **Upload Hardening:** Extension allowlist (`.pdf`, `.png`, `.jpg`, `.jpeg`, `.webp`, `.txt`, `.csv`), magic-byte header verification (blocks spoofed executables), 10 MB cap, random GUID storage keys outside webroot, orphan-file rollback if DB save fails, `X-Content-Type-Options: nosniff` downloads.
- **Append-Only Persistence Guard:** `AuditLogs`, `RiskAssessments`, and `ActionHistory` expose zero edit/delete endpoints and are blocked from `Modified`/`Deleted` states inside `AuditSaveChangesInterceptor`.
- **Partitioned Rate Limiting & Safe Errors:** Per-IP (`auth`) and per-user/IP (`uploads`) fixed-window limiters; RFC 9457 `ProblemDetails` global exception handler with correlation IDs and zero stack-trace leakage.
- **Zero Vulnerable & Fully Pinned NuGet Packages:** Every package reference is explicitly pinned (no `*` wildcards); `dotnet list RiskOps.sln package --vulnerable --include-transitive` reports **0 advisories** across all 6 projects (including `Azure.Identity 1.21.0`, `Microsoft.Bcl.Cryptography 10.0.16`, and `System.Text.Json 11.0.1`).
- **Recursive Audit Redaction & Defense-in-Depth Auth:** `AuditService` recursively redacts sensitive keys inside nested JSON objects/arrays; every mutating inspection/action endpoint enforces `EnsureFacilityAccessAsync`; `ErrorBanner` displays `correlationId` for end-to-end supportability.

### Performance & Scalability
- **Eliminated EF Core Cartesian Blowup & N+1 Queries:** Added `.AsSplitQuery()` on multi-collection detail loads, SQL `Select(...)` count projections on list endpoints, SQL `GroupBy` aggregates on facility summaries, narrow scalar projections on dashboards/reports, and batched `GetExistingActiveUserIdsAsync` manager validation.
- **Indexed Code Generation & Background Maintenance:** Prefix `ORDER BY DESC LIMIT 1` sequence lookups replace full-table scans; targeted composite indexes (`002_AddPerformanceIndexes.sql`) cover overdue escalation sweeps and >30-day expired `RefreshTokens` `ExecuteDeleteAsync` pruning.
- **Concurrent Code-Gen Retry & Optional Idempotency:** `SaveWithUniqueCodeRetryAsync` retries up to 3 attempts on unique-index code collisions across Facilities, Assets, Inspections, Risks, and Actions; critical `POST` endpoints (`/inspections`, `/risks`, `/actions`) accept an optional `Idempotency-Key` header (`<= 128` chars) backed by SQL `IdempotencyRecords` (24h retention pruned by `OverdueEscalationBackgroundService`).
- **Bounded Memory & Concurrency:** `SemaphoreSlim(3, 3)` gates concurrent native Skia PDF renders with a 10-second wait timeout (returns HTTP `503` + `Retry-After: 5` instead of hanging); CSV exports capped at `5,000` rows with truncation metadata.
- **Measured Frontend Code Splitting:** Converting 15 authenticated routes to `React.lazy` + `Suspense` reduced the Vite entry bundle from **`381.33 kB` (`100.01 kB` gzip)** to **`253.27 kB` (`78.17 kB` gzip)** (**−33.6%**), and kept the **`407.45 kB` Recharts chunk** strictly off `/login` and all non-chart CRUD routes. All 6 search inputs use `useDebouncedValue` (250 ms) with React Query `AbortSignal` cancellation; `AttachmentPanel` cancels stale requests with `AbortController`.

### Accessibility & UI Craft
- Calm enterprise design system (dark slate-graphite navigation rail, neutral light content surfaces, crisp hairline borders, tabular numerals).
- Native HTML `<dialog>` modals (top-layer, `Esc` dismissal, scroll containment), semantic sortable `<table>` headers (`aria-sort` on active column only), and responsive collapsible mobile navigation drawer.

---

## Repository Structure

```text
RISKOPS/
├── src/
│   ├── RiskOps.Domain/             # Entities, enums, RiskScoringEngine, state machines (0 deps)
│   ├── RiskOps.Application/        # DTOs, FluentValidation, access & file/code helpers
│   ├── RiskOps.Infrastructure/     # EF Core SQL Server DbContext, migrations, Identity, JWT,
│   │                               # QuestPDF, Local/Azure Blob storage, background worker, DataSeeder
│   └── RiskOps.Api/                # /api/v1 controllers, middleware, OpenAPI + Swagger UI, health checks
├── tests/
│   ├── RiskOps.Tests.Unit/         # 52 xUnit tests (scoring, workflows, uploads, CSV, code helpers)
│   └── RiskOps.Tests.Integration/  # 23 WebApplicationFactory tests (auth, reuse/CSRF, pw-change, tenants, RBAC, uploads, path traversal, idempotency, OpenAPI, health, PDF, audit, concurrency)
├── frontend/
│   ├── src/api/                    # Typed fetch client (in-memory JWT + silent refresh)
│   ├── src/auth/                   # AuthContext & role helpers
│   ├── src/components/             # AppShell, UiPrimitives, ErrorBoundary, ToastContext
│   ├── src/pages/                  # 16 lazy-loaded enterprise pages
│   ├── src/styles/                 # Custom modern CSS design system (tokens.css, global.css)
│   ├── src/utils/                  # Formatting & useDebouncedValue hook
│   └── src/test/                   # 10 Vitest + React Testing Library tests
├── infra/
│   ├── main.bicep                  # Azure IaC template (Key Vault + Managed Identity RBAC — not deployed)
│   └── sql/
│       ├── 001_InitialCreate.sql   # Initial SQL Server T-SQL migration script
│       ├── 002_AddPerformanceIndexes.sql # Additive index migration script
│       ├── 003_AddIdempotencyRecords.sql # Optional Idempotency-Key table migration script
│       └── full_idempotent.sql     # Complete idempotent SQL Server DDL script
├── scripts/
│   └── setup-dev-secrets.ps1       # Configures local dotnet user-secrets (never committed)
├── docs/                           # Architecture, database, API, Azure deployment & testing docs
├── Dockerfile                      # Multi-stage .NET 10 LTS non-root image
├── docker-compose.yml              # Local SQL Server Developer container config
└── .github/workflows/ci.yml        # GitHub Actions CI (.NET + React build & test)
```

---

## Local Setup & Quickstart

### Prerequisites
- **.NET 10 SDK** (or .NET 11 SDK with .NET 10 runtime; `global.json` rolls forward)
- **Node.js 20+** and npm
- **Microsoft SQL Server 2022+** or **Azure SQL Database** *(see ARM64 note below)*

### 1. Clone & Configure Local Secrets
No credentials or signing keys are committed to Git. Generate local dev secrets into `dotnet user-secrets`:

```powershell
.\scripts\setup-dev-secrets.ps1 -SqlPassword "<YOUR_LOCAL_SQL_PASSWORD>"
```

*(Alternatively, copy `.env.example` for environment-variable-based configuration.)*

### 2. Start Microsoft SQL Server
- **x64 Windows/Linux & Apple Silicon (Docker):**
  ```powershell
  docker compose up -d sqlserver
  ```
- **Windows 11 ARM64 Note:** Microsoft does not ship a native Windows ARM64 SQL Server engine or `linux/arm64` SQL Server 2022/2025 container (`azure-sql-edge` retired September 30, 2025). If QEMU `linux/amd64` emulation cannot start `mssql/server:2022-latest` on your ARM64 host, connect `ConnectionStrings:DefaultConnection` to a remote SQL Server instance or an **Azure SQL Database Free Offer** instance.

### 3. Apply Database Migrations
```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/RiskOps.Infrastructure --startup-project src/RiskOps.Api
# Or apply infra/sql/full_idempotent.sql directly using sqlcmd / SSMS
```

### 4. Start Backend API & Frontend
```powershell
# Terminal 1 — ASP.NET Core API (http://localhost:5119 · Swagger UI at /swagger)
dotnet run --project src/RiskOps.Api

# Terminal 2 — React + Vite SPA (http://localhost:5173 · proxies /api -> :5119)
cd frontend
npm install
npm run dev
```

---

## Seeded Demo Environment

When `Seed:Enabled=true` and `Seed:DemoUserPassword` is set in user secrets, startup seeds **two fictional organizations** (clearly labeled *Demo Data* in the UI and PDF reports): **Apex Industrial Holdings (Demo)** (5 facilities, 26 assets, 8 inspections, 16 risk findings, 15 corrective actions incl. T1–T3 overdue items, 6 months of history) and **Meridian Logistics Group (Demo)** (2 facilities, isolated second tenant).

| Email | Role | Access Scope |
|---|---|---|
| `admin@apexindustrial.demo` | Administrator | Full Apex organization + Audit Logs & Admin |
| `engineer@apexindustrial.demo` | Risk Engineer | Apex inspections, risks, CAPA verification |
| `manager@apexindustrial.demo` | Facility Manager | 3 of 5 Apex facilities (unassigned sites return `403`) |
| `maintenance@apexindustrial.demo` | Maintenance Engineer | Assigned corrective actions only |
| `executive@apexindustrial.demo` | Management | Read-only executive dashboards & reports |
| `admin@meridianlogistics.demo` | Administrator | Isolated Meridian tenant (cannot read Apex data) |

- *(All demo accounts share the password you configure locally via `Seed:DemoUserPassword`. In local Vite dev, set `VITE_SHOW_DEMO_ACCOUNTS=true` in `frontend/.env.development` to show the login prefill helper; production builds exclude it by default.)*

---

## Testing & Verification

```powershell
# Backend unit + integration tests
dotnet test RiskOps.sln

# NuGet vulnerability audit
dotnet list RiskOps.sln package --vulnerable --include-transitive

# Frontend strict type-check, production build & Vitest suite
cd frontend
npm run build
npm test
```

| Suite / Check | Last Verified Result |
|---|---|
| `RiskOps.Tests.Unit` (xUnit, Release) | **52 / 52 passed** (`2 s`) |
| `RiskOps.Tests.Integration` (xUnit, Release + `WebApplicationFactory`) | **23 / 23 passed** (`13 s`) |
| `dotnet build -c Release` & `dotnet publish` | **0 warnings, 0 errors** (`9.55 s`) |
| `frontend` Vitest `v5.1.2` + React Testing Library | **10 / 10 passed** (`3.66 s`) |
| `frontend` `tsc -b && vite build` | **0 errors** (`3.85 s`, entry JS `253.27 kB` / `78.17 kB` gzip, demo hints excluded) |
| Dependency vulnerability audits (NuGet + `npm audit`) | **0 NuGet CVEs · 0 npm vulnerabilities** |
| SQL Server EF Core migrations & idempotent scripts | `001_InitialCreate.sql`, `002_AddPerformanceIndexes.sql`, `003_AddIdempotencyRecords.sql`, `full_idempotent.sql` generated & inspected |

> **Honest Verification Scope:** On the Windows 11 ARM64 development host used to build this repository, no live SQL Server engine was running. Integration tests execute against an isolated **SQLite in-memory** database strictly inside `RiskOpsWebAppFactory` (the runtime API supports **SQL Server exclusively**). Live `dotnet ef database update`, `/health/ready`, SQL Server execution plans, interactive browser screenshots, and live Azure deployment have **not** been executed yet. See [docs/testing.md](docs/testing.md).

---

## API, Azure & Deployment

- **Interactive API Reference:** `/swagger` (Swagger UI) and `/openapi/v1.json` (OpenAPI 3.1) when running in Development or with `OpenApi:Enabled=true`.
- **Health Probes:** `/health/live` (liveness) and `/health/ready` (readiness incl. DB check).
- **Sample Requests:** [src/RiskOps.Api/RiskOps.Api.http](src/RiskOps.Api/RiskOps.Api.http) works directly with VS Code REST Client.
- **Azure Infrastructure:** [infra/main.bicep](infra/main.bicep) defines App Service (Linux `.NET 10`, System-Assigned Managed Identity), Azure Key Vault (RBAC, `@Microsoft.KeyVault` references), Azure SQL Database, private Blob Storage (`allowSharedKeyAccess: false`, RBAC `Storage Blob Data Contributor`), Application Insights + Log Analytics, and Static Web Apps. **No cloud resources have been provisioned, and Bicep has not been compiled with `az bicep build` because Azure CLI is not installed locally.** See [docs/deployment-azure.md](docs/deployment-azure.md).

---

## Documentation

- [System Architecture & Security Design](docs/architecture.md)
- [Security Audit & OWASP Top 10 Matrix](docs/SECURITY.md)
- [Database Schema & ER Diagram](docs/database.md)
- [REST API Contracts](docs/api-contracts.md)
- [Environment & Configuration Reference](docs/ENVIRONMENT.md)
- [Azure Deployment & ARM64 Local SQL Guide](docs/deployment-azure.md)
- [Testing & Verification Status](docs/testing.md)
- [Design Specification](docs/superpowers/specs/2026-12-15-riskops-design.md)

---

## Licensing & Known Limitations

- **QuestPDF:** Configured under `LicenseType.Community` (free for individuals, educational/portfolio projects, open-source, and organizations under \$1M USD annual gross revenue). Larger commercial organizations require a QuestPDF Professional/Enterprise license.
- **Deferred Scaling Items:** Leading-wildcard `LIKE '%term%'` search (upgrade to SQL Server Full-Text Search at >100k rows); `Next*CodeAsync` max-lookup codes (guarded by unique indexes + 3-attempt retry; replace with SQL Server `SEQUENCE` under heavy write bursts); synchronous PDF rendering (currently bounded by `SemaphoreSlim(3, 3)` with 10s wait / `503 Retry-After: 5`; move to background queue + Blob storage for large portfolios).

---

## Future Roadmap

1. Verify migrations, execution plans, and `/health/ready` against a live SQL Server / Azure SQL Database instance and capture application screenshots in `docs/screenshots/`.
2. Compile `infra/main.bicep` with `az bicep build` in CI and test deployment to a staging resource group.
3. Add Playwright browser E2E tests covering login, inspection approval, risk reassessment, and CAPA closure flows.
4. Offload large executive PDF exports to an asynchronous background job queue.

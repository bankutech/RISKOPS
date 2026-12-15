# RiskOps — Enterprise Property Risk Intelligence & Loss Prevention Platform

**RiskOps** is an independently engineered full-stack enterprise application for managing multi-facility asset inventories, structured field inspections, explainable 5×5 risk assessments, corrective and preventive actions (CAPA), executive risk analytics, PDF/CSV management reporting, and immutable audit trails.

> **Independent Educational Portfolio Disclaimer:** RiskOps is inspired by the general domain of commercial property risk engineering and loss prevention (*"most losses are preventable"*). It is **not** affiliated with, endorsed by, or modeled on any proprietary system of FM (Factory Mutual) or any insurer. Calculated risk scores are deterministic prioritization indicators and do **not** predict actual insurance losses, claim amounts, or financial damage.

---

## Technology Stack

| Layer | Technologies |
|---|---|
| **Frontend** | React 19, TypeScript 5.8, Vite 6, React Router v7, TanStack Query v5, Recharts, Lucide Icons, custom modern CSS design system |
| **Backend** | C#, ASP.NET Core 10 LTS Web API, Entity Framework Core 10, LINQ, FluentValidation, ASP.NET Core Identity, JWT Bearer + rotating `HttpOnly` refresh cookies, native OpenAPI 3.1 + Swagger UI, QuestPDF (Community License), Serilog |
| **Database** | Microsoft SQL Server (EF Core Code-First migrations, `rowversion` optimistic concurrency, T-SQL `CHECK` constraints, composite & unique indexes, explicit `NO ACTION` FK integrity) |
| **Cloud Target** | Microsoft Azure (App Service, Azure SQL Database, Azure Blob Storage adapter, Application Insights hook, Static Web Apps) — Bicep template provided in `infra/main.bicep` |
| **Testing & Tooling** | xUnit, `WebApplicationFactory`, Vitest, React Testing Library, GitHub Actions CI, Docker, `dotnet-ef`, `sqlcmd` |

---

## Key Engineering Highlights

- **Pragmatic Clean Architecture:** 4 backend layers (`Domain`, `Application`, `Infrastructure`, `Api`) with zero framework dependencies in `RiskOps.Domain` and zero unnecessary repository/MediatR bloat.
- **Explainable, Configurable 5×5 Risk Scoring Engine:** `Score = Likelihood (1–5) × Severity (1–5)`. Backend **always** calculates and classifies scores against versioned per-organization thresholds (`RiskScoringConfigs`), generating human-readable factor rationales and non-actuarial disclaimers. Clients cannot submit arbitrary calculated scores.
- **Server-Enforced Workflow State Machines:**
  - **Inspections:** `Draft → InProgress → Submitted → UnderReview → Approved` (plus `UnderReview → InProgress` rework with mandatory notes).
  - **Corrective Actions (CAPA):** `Open → Assigned → InProgress → PendingVerification → Completed` (plus `Reopened`, `Cancelled`, and automated overdue escalation Tiers 1/2/3 via `OverdueEscalationBackgroundService`).
- **Defense-in-Depth Security & Resource-Level RBAC:**
  - 5 roles: `Administrator`, `RiskEngineer`, `FacilityManager`, `MaintenanceEngineer`, `Management` (read-only).
  - **Zero JWTs in `localStorage`:** 15-min access token held in React memory + rotating `HttpOnly`, `SameSite=Strict`, `Secure` (non-dev) refresh token cookie hashed with SHA-256 in SQL Server, with replay/reuse revocation.
  - **Multi-tenant isolation:** EF Core global query filters scope tenant records by `OrganizationId` (fail-closed when unauthenticated). Two fictional tenants are seeded to verify isolation.
  - **Resource scoping:** Facility Managers are scoped strictly to assigned facilities; Maintenance Engineers are scoped strictly to assigned corrective actions.
  - **Secure uploads:** Extension allowlist, magic-byte signature verification (blocks spoofed executables), 10 MB cap, GUID storage keys outside webroot, `nosniff` authenticated downloads.
  - **Immutable append-only history:** `AuditLogs`, `RiskAssessments`, and `ActionHistory` have no edit/delete endpoints and are protected by `AuditSaveChangesInterceptor`.
- **Boardroom PDF & Safe CSV Reports:** Real server-side PDF reports (`Facility Risk`, `Executive Summary`, `Inspection`, `Corrective Actions`, `Overdue Actions`) generated from live database queries using **QuestPDF**, plus formula-injection-safe CSV exports.
- **Modern Accessible Enterprise UI:** Dark slate-graphite navigation rail, neutral light surfaces, tabular numerals, interactive 5×5 risk matrix drill-down, native HTML `<dialog>` modals, semantic sortable `<table>` headers (`aria-sort`), and responsive mobile navigation drawer.

---

## Repository Structure

```text
RISKOPS/
├── src/
│   ├── RiskOps.Domain/          # Entities, enums, RiskScoringEngine, state machines
│   ├── RiskOps.Application/     # Interfaces, DTOs, FluentValidation, access & file helpers
│   ├── RiskOps.Infrastructure/  # EF Core SQL Server DbContext, migrations, Identity, JWT, QuestPDF, Blob/Local storage, background worker, DataSeeder
│   └── RiskOps.Api/             # Versioned /api/v1 controllers, middleware, OpenAPI + Swagger UI, health checks
├── tests/
│   ├── RiskOps.Tests.Unit/      # xUnit domain scoring, workflow, file/CSV security tests
│   └── RiskOps.Tests.Integration/ # WebApplicationFactory end-to-end auth, RBAC, tenant, vertical slice, PDF & audit tests
├── frontend/                    # React 19 + TypeScript + Vite SPA + Vitest/RTL tests
├── infra/
│   ├── main.bicep               # Azure IaC template (not deployed)
│   └── sql/001_InitialCreate.sql # Idempotent SQL Server T-SQL migration script
├── scripts/
│   └── setup-dev-secrets.ps1    # Generates local dotnet user-secrets (never committed)
├── docs/                        # Architecture, DB, API, Azure deployment, and testing docs
├── Dockerfile                   # Multi-stage .NET 10 non-root container
├── docker-compose.yml           # Local SQL Server Developer container config
└── .github/workflows/ci.yml     # CI workflow (build + unit/integration + frontend tests)
```

---

## Local Setup

### Prerequisites
- .NET 10 SDK (or .NET 11 SDK with .NET 10 runtime; `global.json` rolls forward)
- Node.js 20+ and npm
- Microsoft SQL Server 2022+ / Azure SQL Database *(see Windows ARM64 note below)*

### 1. Configure Secrets (Never Commit Secrets)
```powershell
.\scripts\setup-dev-secrets.ps1 -SqlPassword "<YOUR_LOCAL_SQL_PASSWORD>"
```
This configures `Jwt:SigningKey`, `Seed:DemoUserPassword`, and `ConnectionStrings:DefaultConnection` in `dotnet user-secrets`.

### 2. Start Microsoft SQL Server
- **x64 Windows/Linux / Apple Silicon (Docker):**
  ```powershell
  # Set RISKOPS_SA_PASSWORD in .env (copy from .env.example)
  docker compose up -d sqlserver
  ```
- **Windows 11 ARM64 Note:** Microsoft does not provide a native ARM64 SQL Server engine or `linux/arm64` SQL Server 2022/2025 image (`azure-sql-edge` retired Sept 30, 2025). On Windows ARM64 hosts where QEMU emulation cannot boot `mssql/server:2022-latest`, point `ConnectionStrings:DefaultConnection` to a remote SQL Server instance or an Azure SQL Database Free Offer instance.

### 3. Apply SQL Server Migrations
```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/RiskOps.Infrastructure --startup-project src/RiskOps.Api
# Or apply infra/sql/001_InitialCreate.sql directly via sqlcmd / SSMS
```

### 4. Run Backend API & Frontend
```powershell
# Terminal 1 (API at http://localhost:5119, Swagger UI at /swagger)
dotnet run --project src/RiskOps.Api

# Terminal 2 (Frontend at http://localhost:5173, proxies /api -> :5119)
cd frontend
npm install
npm run dev
```

### Seeded Fictional Demo Accounts
Created only when `Seed:Enabled=true` and `Seed:DemoUserPassword` is set (uses your configured password):
- `admin@apexindustrial.demo` — Administrator (Apex Industrial Holdings — Demo)
- `engineer@apexindustrial.demo` — Risk Engineer (Apex)
- `manager@apexindustrial.demo` — Facility Manager (assigned to 3 of 5 Apex sites)
- `maintenance@apexindustrial.demo` — Maintenance Engineer (assigned actions only)
- `executive@apexindustrial.demo` — Management (read-only executive view)
- `admin@meridianlogistics.demo` — Administrator (Meridian Logistics Group — Demo, isolated second tenant)

---

## Automated Tests

```powershell
# Backend (unit + integration)
dotnet test RiskOps.sln

# Frontend (type-check + build + Vitest)
cd frontend
npm run build
npm test
```

See [docs/testing.md](docs/testing.md) for the exact verified test matrix and environment notes (including the honest distinction between live SQL Server execution and the in-memory test host).

---

## Documentation

- [Architecture & Security Design](docs/architecture.md)
- [Database Schema & ER Diagram](docs/database.md)
- [REST API Contracts](docs/api-contracts.md)
- [Azure Deployment Guide](docs/deployment-azure.md)
- [Testing & Verification Status](docs/testing.md)

## Licensing Notes

- **QuestPDF** is configured under `LicenseType.Community` (free for individual/educational/portfolio use and organizations under \$1M USD annual gross revenue). Commercial organizations above that threshold require a QuestPDF Professional/Enterprise license.

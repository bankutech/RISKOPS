# RiskOps — Production Readiness & Verification Report

## 1. Architecture Overview
```
React 19 + TypeScript + Vite 6 SPA (in-memory JWT, IndexedDB/localStorage offline queue)
        │  HTTPS / Same-Origin Proxy (/api/v1/*)
        ▼
ASP.NET Core 10 LTS API (RBAC, Rate Limiting 429, CorrelationId, ProblemDetails)
        │
        ├── RiskOps.Application (FluentValidation, DTOs, IEmailSender, Abstractions)
        ├── RiskOps.Domain (Workflows, RiskScoringEngine, Entities, Enums)
        └── RiskOps.Infrastructure (EF Core 10, AuditSaveChangesInterceptor, QuestPDF, SmtpEmailSender)
                │
                ▼
        SQL Server (Production/CI) / SQLite (Isolated Integration & E2E Host)
```

## 2. Verified Gates (Observed Local Results)
| Gate | Command | Result |
|---|---|---|
| Backend Unit & Integration | `dotnet test --no-restore` | **119 / 119 passed** (`68` unit + `51` integration) |
| Frontend Typecheck | `npm run typecheck` | **0 errors** (`tsc --noEmit` + `tsc -p tsconfig.node.json --noEmit`) |
| Frontend Unit Tests | `npm test -- --run` | **25 / 25 passed** (`planner.test.tsx` + `riskops.test.tsx`, `9.53s`) |
| Frontend Production Build | `npm run build` | **0 errors** (`vite build`, `sourcemap: false`, `console.*` stripped) |
| NuGet Vulnerability Scan | `dotnet list package --vulnerable --include-transitive` | **0 vulnerable packages** (all 6 projects) |
| npm Vulnerability Scan | `npm audit --omit=dev` | **0 vulnerabilities** |
| Playwright E2E | `$env:E2E_WEB_PORT='5179'; npx playwright test --reporter=list,html` | **6 / 6 passed** (HTML report at `frontend/playwright-report/index.html`) |

## 3. Explicit External Blockers & Unrun Checks
- **Local SQL Server**: `sqllocaldb` is not installed on this machine; SQL Server idempotency (`infra/sql/full_idempotent.sql`) is verified via the CI `sqlserver-smoke` job in `.github/workflows/ci.yml`, not locally.
- **Live Load Benchmark**: p50/p95 latency benchmarking against a multi-user synthetic load was not executed in this local pass.
- **Live SMTP / OIDC SSO**: `SmtpEmailSender` falls back to `ILogger` when `Smtp:Host` is unconfigured; Microsoft Entra ID OIDC SSO is deferred.

## 4. Release Decision
- **Portfolio / Recruiter Demo**: **READY** (all 119 backend tests, 25 frontend tests, 6 Playwright E2E journeys, and 0-vulnerability dependency scans pass).
- **Production Cloud Cutover**: **CONDITIONAL** — requires running `sqlserver-smoke` in CI/staging, configuring `Jwt:SigningKey`, `ConnectionStrings:DefaultConnection`, `Smtp:*`, and `Cors:AllowedOrigins` (HTTPS), and running a staging load baseline.

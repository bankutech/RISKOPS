# Contributing to RiskOps

Thank you for checking out **RiskOps** — an independent educational portfolio project demonstrating enterprise property risk intelligence and loss prevention engineering.

## Stack Guardrails

Please preserve the core stack when proposing changes:
- **Backend:** C# / ASP.NET Core 10 LTS / EF Core 10 / LINQ / Microsoft SQL Server (Clean Architecture modular monolith; `RiskOps.Domain` keeps zero external NuGet dependencies)
- **Frontend:** React 19 / TypeScript 5.8 (strict mode) / Vite 6 / custom CSS design tokens
- **Testing:** xUnit (unit + integration), Vitest + React Testing Library, Playwright E2E

Do **not** commit secrets, real customer data, `node_modules/`, `bin/`, `obj/`, or claims that the project is affiliated with FM or predicts insurance losses.

## Local Workflow

```powershell
# Backend build & tests
dotnet build RiskOps.sln -c Release
dotnet test RiskOps.sln -c Release

# Frontend build, unit tests & Playwright E2E
cd frontend
npm ci
npm run build
npm test
npm run test:e2e
```

## Pull Request Checklist

1. Changes stay scoped with clear root-cause reasoning.
2. Authorization, tenant isolation, and input validation are enforced server-side.
3. Database changes include an EF Core migration and idempotent T-SQL scripts under `infra/sql/`.
4. Relevant unit, integration, frontend, or Playwright E2E tests pass (never claim unexecuted checks passed).
5. Documentation under `docs/` and `README.md` stays aligned with actual implementation.

## Security Issues

Do **not** open public issues containing live secrets, tokens, or exploit payloads. Report vulnerabilities privately to the repository maintainer.

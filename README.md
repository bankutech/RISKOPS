# RiskOps

![.NET](https://img.shields.io/badge/.NET-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![React](https://img.shields.io/badge/React-20232A?style=flat-square&logo=react&logoColor=white)

## Overview

A property-risk analysis and loss-prevention portfolio project combining a .NET backend, relational data and React interfaces.

## Key components

- Domain, application, infrastructure and API projects separated in .NET.
- Frontend, integration-test and unit-test projects, and risk-workflow documentation.

## Project structure and technical reference

- [`frontend/package.json`](frontend/package.json)
- [`src/RiskOps.Api/RiskOps.Api.csproj`](src/RiskOps.Api/RiskOps.Api.csproj)
- [`src/RiskOps.Application/RiskOps.Application.csproj`](src/RiskOps.Application/RiskOps.Application.csproj)
- [`src/RiskOps.Domain/RiskOps.Domain.csproj`](src/RiskOps.Domain/RiskOps.Domain.csproj)
- [`src/RiskOps.Infrastructure/RiskOps.Infrastructure.csproj`](src/RiskOps.Infrastructure/RiskOps.Infrastructure.csproj)
- [`tests/RiskOps.E2eHost/RiskOps.E2eHost.csproj`](tests/RiskOps.E2eHost/RiskOps.E2eHost.csproj)
- [`docs/api-contracts.md`](docs/api-contracts.md)
- [`docs/architecture.md`](docs/architecture.md)
- [`docs/database.md`](docs/database.md)
- [`docs/testing.md`](docs/testing.md)
- [`docs/ENVIRONMENT.md`](docs/ENVIRONMENT.md)
- [`docs/SECURITY.md`](docs/SECURITY.md)

## Local development

Use a development environment and review the repository's configuration templates before running the application. Configure only your own local values; never commit credentials or use production records.

```bash
dotnet build RiskOps.sln
```

```bash
cd frontend
npm install
npm run dev
```

## Validation commands

The following scripts are declared in the project manifests; this documentation review did not execute them or establish passing results.

- `frontend/package.json`: `build`, `typecheck`, `test`

## Scope and limitations

An independent educational workbench, not an insurer's product, underwriting decision or formal engineering assessment.

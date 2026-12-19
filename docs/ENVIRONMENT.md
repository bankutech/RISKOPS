# RiskOps Environment & Configuration Reference

Never commit real secrets, connection strings, signing keys, or `.env` files to Git. See [.env.example](../.env.example) for a copyable template.

---

## 1. Environment Separation

| Environment | Config File / Source | Key Behavior |
|---|---|---|
| **Development** | `appsettings.Development.json` + `dotnet user-secrets` + optional `frontend/.env.development` | Auto-migrate (`SqlServer` only), optional demo seeding (requires `Seed:DemoUserPassword`), OpenAPI/Swagger enabled, non-`Secure` refresh cookie for `http://localhost`, demo email prefill helper enabled when `VITE_SHOW_DEMO_ACCOUNTS=true`. |
| **Testing** | `RiskOpsWebAppFactory` (`Testing:UseCustomDbProvider=true`) | Isolated SQLite in-memory database strictly inside `tests/RiskOps.Tests.Integration`; random test JWT key generated at runtime; background worker disabled during deterministic tests. |
| **Production** | `appsettings.Production.json` + Azure App Service App Settings / **Key Vault References** | `AutoMigrateOnStartup=false`, `Seed:Enabled=false`, `Seed:AllowInProduction=false`, `OpenApi:Enabled=false`, `Storage:Provider=AzureBlob`, `Secure` cookies, HSTS, strict HTTPS origins, demo-account hints stripped from Vite bundle. |

---

## 2. Backend Environment Variables (ASP.NET Core)

| Variable | Required in Prod | Default | Description |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Yes | `Production` (Dockerfile) | Selects environment config file and security posture. |
| `ConnectionStrings__DefaultConnection` | Yes | `""` | SQL Server / Azure SQL connection string (`Encrypt=True;TrustServerCertificate=False` in prod). Stored in Key Vault (`sql-connection-string`). |
| `Jwt__SigningKey` | Yes | `""` | High-entropy secret (>= 32 chars, >= 8 distinct chars; placeholders rejected on startup). Stored in Key Vault (`jwt-signing-key`). |
| `Jwt__Issuer` | No | `RiskOps.Api` | Expected JWT `iss` claim. |
| `Jwt__Audience` | No | `RiskOps.Web` | Expected JWT `aud` claim. |
| `Jwt__AccessTokenMinutes` | No | `15` | Access token lifetime (minutes). |
| `Jwt__RefreshTokenDays` | No | `7` | Rotating refresh cookie lifetime (days). |
| `Cors__AllowedOrigins__0` | Yes | `http://localhost:5173` | Primary allowed HTTPS origin (also enforced by CSRF `Origin` checks in `AuthController`). Additional origins use `__1`, `__2`, etc. (see `additionalCorsOrigin` in `infra/main.bicep`). |
| `ReverseProxy__Enabled` | Behind LB/App Service | `false` (`true` in Bicep) | Enables `X-Forwarded-For` / `X-Forwarded-Proto` (`ForwardLimit = 1`). Keep `false` if exposed directly to the internet. |
| `RateLimiting__AuthPermitPerMinute` | No | `20` | Per-IP login/refresh limit per minute. |
| `RateLimiting__UploadPermitPerMinute` | No | `30` | Per-user/IP attachment upload limit per minute. |
| `Storage__Provider` | Yes | `Local` (`AzureBlob` in prod) | `Local` (dev) or `AzureBlob` (prod). |
| `Storage__AzureBlobServiceUri` | When `AzureBlob` w/ MI | `""` | Preferred passwordless Blob URI (uses `DefaultAzureCredential` + `Storage Blob Data Contributor` RBAC). |
| `Storage__AzureBlobConnectionString` | Fallback only | `""` | Optional Azurite / non-MI connection string fallback. |
| `Storage__AzureBlobContainerName` | No | `riskops-attachments` | Private blob container name (`publicAccess: None`). |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | Optional | `""` | Activates Azure Application Insights telemetry when non-empty. |
| `Database__AutoMigrateOnStartup` | No | `false` | Prefer running `infra/sql/full_idempotent.sql` in CI/CD before deploying code. |
| `Database__FailFastOnStartupError` | No | `true` | Aborts startup if configured startup migration/seed fails. |
| `Seed__Enabled` | No | `false` | Demo seeding (blocked in Production unless `Seed__AllowInProduction=true`). |
| `Seed__AllowInProduction` | No | `false` | Explicit safety override; keep `false` in production. |
| `Seed__DemoUserPassword` | Dev seed only | `""` | Password applied to fictional demo accounts during dev seeding. |
| `OpenApi__Enabled` | No | `false` | Exposes `/openapi/v1.json` and `/swagger` outside Development. |
| `OverdueEscalation__Enabled` | No | `true` | Enables periodic overdue CAPA escalation + expired token/idempotency pruning. |
| `OverdueEscalation__IntervalMinutes` | No | `30` | Sweep interval in minutes (minimum 1). |

---

## 3. Frontend Build-Time Variables (Vite)

| Variable | Default | Description |
|---|---|---|
| `VITE_SHOW_DEMO_ACCOUNTS` | unset (`false`) | Set to `true` only in local `frontend/.env.development` (gitignored) to show the clickable demo-email prefill helper on `/login`. Excluded from production bundles when unset. |

*(No secrets or API keys belong in `VITE_*` variables — everything prefixed with `VITE_` is embedded publicly in client JS.)*

---

## 4. Docker Compose Variables (Optional — Not Needed Locally)

| Variable | Description |
|---|---|
| `RISKOPS_SA_PASSWORD` | Required only when starting `docker compose up -d sqlserver` on x64 hosts or Apple Silicon. Not needed when running GitHub Actions CI or connecting to Azure SQL. |

---

## 5. Setting Up Local Secrets (Windows / macOS / Linux)

```powershell
# Preferred local dev setup (stores secrets outside the repository in dotnet user-secrets)
.\scripts\setup-dev-secrets.ps1 -SqlPassword "<YOUR_SQL_PASSWORD>"
```

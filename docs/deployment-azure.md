# Microsoft Azure Deployment & Local ARM64 SQL Guide

> **Deployment Status:** Infrastructure templates (`infra/main.bicep`), `Dockerfile`, and CI workflows (`.github/workflows/ci.yml`) are prepared and ready to deploy. **No cloud resources have been provisioned** and no paid Azure services were created.

---

## 1. Target Azure Architecture

| Component | Azure Service | Purpose |
|---|---|---|
| Frontend SPA | **Azure Static Web Apps** (Free/Standard) | Serves built React/TypeScript assets (`frontend/dist`) over HTTPS |
| Backend API | **Azure App Service** (Linux, `.NET 10`) | Runs `RiskOps.Api` with health probe at `/health/ready` |
| Database | **Azure SQL Database** | Relational storage with EF Core migrations (`infra/sql/full_idempotent.sql`) |
| Attachments | **Azure Blob Storage** | Private container (`publicAccess: None`, `allowSharedKeyAccess: false`), RBAC via Managed Identity |
| Secrets | **Azure Key Vault** | RBAC-enabled vault storing SQL connection string & JWT signing key (referenced via `@Microsoft.KeyVault(SecretUri=...)`) |
| Observability | **Application Insights + Log Analytics** | Opt-in telemetry activated via `APPLICATIONINSIGHTS_CONNECTION_STRING` |

## 2. Deployment Steps (When Authorized)

1. **Authenticate & create resource group:**
   ```powershell
   az login
   az group create --name rg-riskops-prod --location centralindia
   ```
2. **Deploy infrastructure template (`infra/main.bicep`):**
   ```powershell
   az deployment group create `
     --resource-group rg-riskops-prod `
     --template-file infra/main.bicep `
     --parameters namePrefix=riskopsprod123 sqlAdminPassword="<STRONG_SQL_PW>" jwtSigningKey="<48_CHAR_CSPRNG_KEY>"
   ```
3. **Secret & Identity Hardening (Already in `infra/main.bicep`):**
   `infra/main.bicep` provisions an **Azure Key Vault** (`enableRbacAuthorization: true`), enables a **System-Assigned Managed Identity** on App Service, grants **Key Vault Secrets User** and **Storage Blob Data Contributor** built-in RBAC roles, sets `allowSharedKeyAccess: false` on Storage, and references secrets via `@Microsoft.KeyVault(SecretUri=...)` + `Storage__AzureBlobServiceUri` (zero storage account keys or inline secrets in `appSettings`). On first deployment, restart App Service once RBAC propagation finishes (typically 1–5 minutes) if Key Vault references initially show unresolved.
   > **Note:** Azure CLI / `bicep` CLI is not installed on this development host, so `infra/main.bicep` has been reviewed manually and **not** compiled via `az bicep build` or deployed.
4. **Apply SQL Server Migrations:**
   Keep `Database__AutoMigrateOnStartup=false` in production and apply `infra/sql/full_idempotent.sql` using `sqlcmd` or an EF Core migration bundle in your deployment pipeline:
   ```powershell
   sqlcmd -S <server>.database.windows.net -d RiskOpsDb -U riskopsadmin -P "<STRONG_SQL_PW>" -i infra/sql/full_idempotent.sql
   ```
5. **Deploy Backend & Frontend:**
   - Backend: `dotnet publish src/RiskOps.Api -c Release -o ./publish` → deploy ZIP to App Service (or build/push `Dockerfile`).
   - Frontend: `cd frontend && npm ci && npm run build` → deploy `frontend/dist` to Azure Static Web Apps and configure `/api/*` rewrite/proxy to the App Service hostname so `SameSite=Strict` refresh cookies remain same-origin.

## 3. Environment Variables Reference

See `.env.example` for the full list. Key production settings:
- `ASPNETCORE_ENVIRONMENT=Production`
- `ConnectionStrings__DefaultConnection` (Azure SQL connection string with `Encrypt=True;TrustServerCertificate=False`)
- `Jwt__SigningKey` (minimum 32 random chars from CSPRNG)
- `Storage__Provider=AzureBlob` + `Storage__AzureBlobServiceUri=https://<account>.blob.core.windows.net` (preferred Managed Identity; `Storage__AzureBlobConnectionString` remains available as a local Azurite fallback)
- `APPLICATIONINSIGHTS_CONNECTION_STRING` (optional)
- `Seed__Enabled=false` (never seed demo accounts in production)
- `Cors__AllowedOrigins__0=https://<your-swa>.azurestaticapps.net`

## 4. Troubleshooting

- **`/health/ready` returns 503:** Verify Azure SQL firewall rules allow App Service outbound IPs and `ConnectionStrings__DefaultConnection` is valid.
- **API refuses to start with `Jwt:SigningKey` error:** Fail-fast guard intentionally prevents launching without a >= 32-character signing key.
- **Attachments return 404 after App Service restart:** Confirm `Storage__Provider=AzureBlob` in production (local disk storage is ephemeral across container restarts).
- **401 loop on frontend refresh:** Ensure `Cors__AllowedOrigins` matches the frontend origin exactly and reverse-proxy/same-origin routing preserves the `riskops_refresh` cookie.

## 5. Local Development on Windows 11 ARM64

During local environment auditing on this Windows 11 ARM64 machine:
- Native Windows ARM64 SQL Server / LocalDB is not shipped by Microsoft.
- `mcr.microsoft.com/azure-sql-edge` (legacy ARM64 image) was officially retired on September 30, 2025.
- Docker Desktop was installed at `C:\Development\Docker\App` (existing `docker-desktop-data` distro preserved untouched); on startup it timed out on `wsl-keepalive in docker-desktop-data`.
- Native `windows-arm64` `sqlcmd` v1.11.0 was downloaded into `C:\Development\CLIs\sqlcmd` and added to User PATH.

**Recommended options to run a live SQL Server instance locally:**
1. Repair/restart Docker Desktop (without deleting `docker-desktop-data` if it contains data you need), then run `docker compose up -d sqlserver` (note: QEMU `linux/amd64` emulation on Windows ARM64 may still fail on SQL Server's reserved address-space check).
2. Provision an **Azure SQL Database Free Offer** instance in your own Azure account and set `ConnectionStrings:DefaultConnection` via `dotnet user-secrets`.
3. Connect to any existing x64 SQL Server 2022/2025 instance on your local network.

# RiskOps Security Architecture & OWASP Top 10 Assessment

> **Scope:** Independent educational portfolio application. This assessment documents implemented application-level controls and verified checks. No third-party penetration test or live Azure runtime scan has been performed yet.

---

## 1. OWASP Top 10 (2021) Controls Matrix

| Category | Status | Implemented Controls in RiskOps |
|---|---|---|
| **A01 Broken Access Control** | Mitigated | Role-based `[Authorize(Roles = ...)]` on controllers; fail-closed EF Core global tenant query filters (`Guid.Empty` when unauthenticated); `IFacilityAccessService` resource-level checks on Facilities, Assets, Inspections (all 9 mutating endpoints), Risks, Corrective Actions (incl. Verify/Reject), Impairments, and Attachments (blocking `MaintenanceEngineer` writes on `Facility`/`Asset`/`Inspection`/`RiskFinding`); non-admin dashboard and facility overview activity streams redact JSON diffs, metadata, correlation IDs, and client IPs in SQL projections and omit org-wide `Auth.*`/`User.*` events for restricted roles; path-traversal hardening in `LocalFileStorageService.ResolveSafePath` (separator boundary + `..` + rooted-key rejection); CSRF `Origin` check on cookie auth endpoints (`refresh`/`logout`) alongside `SameSite=Strict`. |
| **A02 Cryptographic Failures** | Mitigated | Zero custom crypto. Password hashing via ASP.NET Core Identity (`PBKDF2-HMAC-SHA512`); JWT signing via `HMAC-SHA256` with high-entropy >= 32-char secret (placeholder rejection on startup); refresh tokens stored SHA-256 hashed; TLS 1.2+ enforced in `infra/main.bicep` (SQL, Storage, App Service) + HSTS in non-dev; Azure Key Vault secret references + Managed Identity RBAC (`allowSharedKeyAccess: false`). |
| **A03 Injection** | Mitigated | Parameterized EF Core LINQ queries only (zero string-concatenated SQL); CSV formula-injection neutralization (`EscapeCsv` prefixes `= + - @ \t \r`); React JSX auto-escaping with zero `dangerouslySetInnerHTML`; FluentValidation + `PageQuery.Search` 200-char clamp + collection count caps (200 IDs / 10 roles) prevent oversized `IN (...)` parameter errors; `CHECK` constraints enforce domain invariants on SQL Server. |
| **A04 Insecure Design** | Mitigated | Server-side authoritative 5×5 risk scoring (client scores ignored); strict inspection & CAPA state machines; independent verification (`MaintenanceEngineer` cannot self-verify); append-only persistence guard (`AuditSaveChangesInterceptor` blocks `Modified`/`Deleted` on `AuditLog`, `RiskAssessment`, `ActionHistory`); optional SQL-backed `Idempotency-Key` header prevents duplicate field submissions; `SemaphoreSlim(3,3)` + 10s timeout (`503 Retry-After: 5`) bounds PDF rendering memory. |
| **A05 Security Misconfiguration** | Mitigated | `appsettings.Production.json` disables `AutoMigrateOnStartup`, `Seed:Enabled`, and `OpenApi:Enabled`; startup refuses demo seeding in Production without explicit `Seed:AllowInProduction=true`; Kestrel suppresses `Server` header and enforces 15 MB body cap; API sends `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, and strict CSP via `OnStarting` (preserved on 4xx/5xx); SPA ships matching headers in `frontend/public/staticwebapp.config.json`; demo account login hints excluded from production bundles. |
| **A06 Vulnerable & Outdated Components** | Mitigated | All NuGet package references pinned explicitly (zero wildcards); `dotnet list RiskOps.sln package --vulnerable --include-transitive` reports **0 advisories** across all 6 projects; unused frontend packages removed and `vitest` upgraded to `5.1.2`; `npm audit` reports **0 vulnerabilities**. CI enforces both checks on every push/PR. |
| **A07 Identification & Auth Failures** | Mitigated | Short-lived 15-minute JWT access tokens held strictly in JS memory (never `localStorage`/`sessionStorage`) carrying an Identity `security_stamp` claim validated via `JwtBearerEvents.OnTokenValidated` + `IUserSessionValidator` (15s cached state immediately evicted on password rotation, user deactivation, or role changes); atomic relational refresh-token rotation (`ExecuteUpdateAsync` inside transaction) with `HttpOnly`, `SameSite=Strict`, `Secure` (non-dev) cookies and replay/reuse detection revoking all active user sessions; Identity account lockout (5 failures / 15 min) enforced on both login and refresh; per-IP `auth` rate limiting (20/min) and post-authentication per-user `uploads` rate limiting (30/min). |
| **A08 Software & Data Integrity Failures** | Mitigated | Optimistic concurrency via SQL Server `rowversion` (`409 Conflict` on stale updates); `SaveWithUniqueCodeRetryAsync` handles concurrent unique-code collisions safely; SHA-256 checksum recorded for every uploaded attachment; magic-byte verification blocks spoofed extensions; orphan files deleted if DB metadata insert fails; `full_idempotent.sql` wraps every DDL statement in `IF NOT EXISTS`. |
| **A09 Logging & Monitoring Failures** | Mitigated | Serilog structured logging with `X-Correlation-Id` end-to-end propagation (surfaced in `ErrorBanner` on the frontend); opt-in Azure Application Insights telemetry; recursive JSON redaction in `AuditService.SerializeSanitized` strips `password`, `token`, `secret`, `signingKey` across nested objects/arrays; safe RFC 9457 `ProblemDetails` & safe JSON health probes never expose stack traces or connection strings. |
| **A10 Server-Side Request Forgery (SSRF)** | N/A (Low Surface) | The API makes no user-controlled outbound HTTP requests. Outbound targets are strictly configured infrastructure endpoints (SQL Server, Azure Blob Storage URI, Application Insights). |

---

## 2. File Upload Security

- **Allowlist:** `.pdf`, `.png`, `.jpg`, `.jpeg`, `.webp`, `.txt`, `.csv`
- **Size limit:** 10 MB per file (12 MB endpoint multipart limit, 15 MB Kestrel cap)
- **Magic-byte inspection:** Validates binary headers (`%PDF`, PNG signature, JPEG SOI, WEBP RIFF) and rejects NUL bytes in `.txt`/`.csv`.
- **Storage safety:** Stored under random GUID keys outside webroot (local) or in a private Azure Blob container (`publicAccess: None`, `allowSharedKeyAccess: false`), served exclusively via authorized API endpoints as downloads (`Content-Disposition: attachment`, `X-Content-Type-Options: nosniff`).
- **Rate limit:** Per-user/IP `uploads` bucket (30/min).

---

## 3. Residual Risks & Deferred Controls

- **MFA / Enterprise SSO (Entra ID / OIDC):** Not implemented in this portfolio release; recommended before handling regulated enterprise customer data.
- **Distributed Rate Limiting:** In-memory `RateLimiter` is per-instance; move to an edge gateway (Azure Front Door / WAF / APIM) when scaling beyond 1 App Service instance.
- **Malware Scanning:** Uploaded files are validated by extension, size, and magic bytes, not antivirus-scanned (enable Microsoft Defender for Storage on Azure Blob in production).
- **Dynamic Penetration Testing & Live Azure Audit:** Recommended after staging deployment (OWASP ZAP baseline scan + Defender for Cloud recommendations).

---

## 4. Reporting a Security Issue

Never commit credentials, keys, or `.env` files. For portfolio evaluation or forks, rotate all secrets immediately via `dotnet user-secrets` (local) or Azure Key Vault (cloud) if any secret is accidentally exposed.

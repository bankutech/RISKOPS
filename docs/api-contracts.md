# RiskOps REST API Contracts (`/api/v1`)

Interactive OpenAPI 3.1 schema: `GET /openapi/v1.json`  
Swagger UI (Development or `OpenApi:Enabled=true`): `GET /swagger`  
Health checks (Anonymous): `GET /health/live` · `GET /health/ready`

## Conventions
- JSON payloads with **string enums** (e.g., `"Critical"`, `"InProgress"`, `"PendingVerification"`).
- All timestamps are **ISO 8601 UTC**.
- Standard RFC 9457 `application/problem+json` error responses including `code` and `correlationId` (zero stack traces leaked).
- Paginated endpoints accept `?page=1&pageSize=20&search=&sortBy=&sortDir=asc|desc` (`pageSize` clamped to max `100`) and return `{ items, page, pageSize, totalCount, totalPages, hasPreviousPage, hasNextPage }`.
- Protected endpoints require `Authorization: Bearer <accessToken>` (15-min JWT kept in memory on web client).

## Endpoint Summary

| Group | Method & Path | Access | Notes |
|---|---|---|---|
| **Auth** | `POST /api/v1/auth/login` | Public (rate limited) | Issues JWT + `HttpOnly` refresh cookie |
| | `POST /api/v1/auth/refresh` | Public (cookie) | Rotates refresh token; detects reuse |
| | `POST /api/v1/auth/logout` | Public (cookie) | Revokes refresh token and clears cookie |
| | `GET /api/v1/auth/me` | Authenticated | Current user, roles, assigned facilities |
| | `POST /api/v1/auth/change-password` | Authenticated | Revokes active refresh tokens & rotates `SecurityStamp` |
| **Admin** | `GET /api/v1/admin/organization` | Authenticated | Current tenant profile |
| | `PUT /api/v1/admin/organization` | Administrator | Updates org profile |
| | `GET /api/v1/admin/roles` | Admin, RiskEng, FacMgr | Role catalog |
| | `GET /api/v1/admin/users` | Admin, RiskEng, FacMgr | Org users for dropdowns/admin |
| | `POST /api/v1/admin/users` | Administrator | Creates user + roles + facility assignments |
| | `PUT /api/v1/admin/users/{id}` | Administrator | Updates user; revokes sessions if deactivated |
| | `GET /api/v1/admin/scoring-configs` | Authenticated | Versioned threshold history |
| | `POST /api/v1/admin/scoring-configs/preview-impact` | Administrator | Read-only what-if simulation of band shifts across open findings |
| | `PUT /api/v1/admin/scoring-configs` | Administrator | Publishes new version (preserves history) |
| | `GET /api/v1/admin/escalation-policy` | Authenticated | Active CAPA overdue escalation thresholds |
| | `PUT /api/v1/admin/escalation-policy` | Administrator | Updates Tier 1 / Tier 2 / reminder lead days |
| **Facilities** | `GET /api/v1/facilities/options` | Authenticated | Dropdown list within user scope |
| | `GET /api/v1/facilities` | Authenticated | Paginated/filtered/sorted |
| | `GET /api/v1/facilities/{id}` | Scoped | Facility details (`403` if unassigned site) |
| | `GET /api/v1/facilities/{id}/overview` | Scoped | KPIs, asset breakdown, risk levels, audit feed |
| | `POST / PUT / DELETE /api/v1/facilities[/{id}]` | Administrator | Optimistic concurrency via `rowVersion` |
| **Assets** | `GET /api/v1/assets` | Authenticated | Search/filter/sort/paginate |
| | `GET /api/v1/assets/{id}` | Scoped | Spec + maintenance, inspection & risk histories |
| | `POST / PUT /api/v1/assets[/{id}]` | Admin, RiskEng, FacMgr | Auto-tagged `AST-0001` |
| | `POST /api/v1/assets/{id}/maintenance` | Non-Management | Logs maintenance outcome & updates dates |
| | `DELETE /api/v1/assets/{id}` | Admin, FacMgr | Blocked (`409`) if linked to risks/inspections |
| **Inspections** | `GET /api/v1/inspections` | Authenticated | Paginated/filtered/sorted |
| | `GET /api/v1/inspections/templates` | Authenticated | Custom org checklist templates (`?activeOnly=true`) |
| | `POST / PUT / DELETE /api/v1/inspections/templates[/{templateId}]` | Admin, RiskEng | CRUD (soft-deactivates if referenced) |
| | `GET /api/v1/inspections/{id}` | Scoped | Checklist items, assets, template/recurrence, next states |
| | `POST / PUT /api/v1/inspections[/{id}]` | Admin, RiskEng | Supports `templateId` & `recurrenceIntervalDays` (7–365) |
| | `POST / PUT / DELETE /api/v1/inspections/{id}/items[/{itemId}]` | Admin, RiskEng | Editable only while `Draft`/`InProgress` |
| | `POST /api/v1/inspections/{id}/start\|submit\|begin-review\|return\|approve` | Admin, RiskEng | Strict state-machine transitions; `approve` spawns next recurring `Draft` once |
| **Risks** | `GET /api/v1/risks` | Authenticated | Filters: facility, asset, level, category, status, `likelihood`, `severity` |
| | `GET /api/v1/risks/export/csv` | Authenticated | Formula-injection-safe CSV export |
| | `GET /api/v1/risks/{id}` | Scoped | Explanation, disclaimer, append-only history, CAPAs |
| | `POST / PUT /api/v1/risks[/{id}]` | Admin, RiskEng | Server **always** calculates score & level |
| | `POST /api/v1/risks/{id}/assess` | Admin, RiskEng | Appends reassessment / post-mitigation score |
| **Actions** | `GET /api/v1/actions` | Scoped | Filters: facility, risk, assignee, status, priority, `overdueOnly` |
| | `GET /api/v1/actions/export/csv` | Scoped | Formula-injection-safe CSV export |
| | `GET /api/v1/actions/{id}` | Scoped | Details, comments, append-only history |
| | `POST /api/v1/actions` | Admin, RiskEng, FacMgr | Creates action linked to risk finding (optional `dependsOnActionId`) |
| | `POST /api/v1/actions/{id}/assign\|cancel` | Admin, RiskEng, FacMgr | Audited transition + notifications |
| | `POST /api/v1/actions/{id}/start\|progress\|complete\|comments` | Scoped non-Management | Maintenance scoped strictly to assigned actions |
| | `POST /api/v1/actions/{id}/verify\|reject\|reopen` | Admin, RiskEng | Independent closure verification (`409` if prerequisite incomplete) |
| **Impairments** | `GET /api/v1/impairments` | Scoped | Filters: facility, status, `overdueOnly`, search |
| | `GET /api/v1/impairments/{id}` | Scoped | Single Red-Tag permit with allowed next states |
| | `POST /api/v1/impairments` | Admin, RiskEng, FacMgr | Creates `Scheduled` or immediately `Active` permit (`Critical` alert if no fire watch) |
| | `POST /api/v1/impairments/{id}/activate\|restore\|cancel` | Admin, RiskEng, FacMgr | State-machine transitions (`409` invalid) + audit + alerts |
| **Notifications** | `GET /api/v1/notifications` | Authenticated | Own inbox (paginated + `unreadCount`) |
| | `GET /api/v1/notifications/unread-count` | Authenticated | Lightweight unread badge poll |
| | `POST /api/v1/notifications/{id}/read` | Authenticated | Marks own notification read (`404` other users/tenants) |
| | `POST /api/v1/notifications/read-all` | Authenticated | Marks all own notifications read |
| | `GET / PUT /api/v1/notifications/preferences` | Authenticated | Per-category opt-in/out preferences |
| | `POST /api/v1/notifications/announcements` | Administrator | Org broadcast respecting prefs (relative `linkUrl` only) |
| **Attachments** | `GET / POST /api/v1/attachments` | Scoped | Multipart upload, magic-byte & size validation |
| | `GET /api/v1/attachments/{id}/download` | Scoped | Authenticated stream with `X-Content-Type-Options: nosniff` |
| | `DELETE /api/v1/attachments/{id}` | Uploader/Admin/RiskEng | Removes DB record & blob |
| **Analytics** | `GET /api/v1/analytics/dashboard` | Authenticated | Live KPIs, 5×5 matrix, comparisons, 6-mo trends |
| | `GET /api/v1/analytics/facilities` | Authenticated | Facility-wise risk comparison |
| | `GET /api/v1/analytics/intelligence` | Authenticated | Weighted facility rankings, completion/on-time/reduction KPIs, reassessment recommendations |
| **Reports** | `GET /api/v1/reports/catalog` | Authenticated | Available PDF & CSV reports |
| | `GET /api/v1/reports/facility-risk` | Scoped | PDF download (QuestPDF) |
| | `GET /api/v1/reports/executive-summary` | Scoped | PDF download |
| | `GET /api/v1/reports/corrective-actions` | Scoped | PDF download (`?overdueOnly=true|false`) |
| | `GET /api/v1/reports/asset-maintenance` | Scoped | Asset condition, overdue PM & service log PDF |
| | `GET /api/v1/reports/historical-comparison` | Scoped | Current vs prior window (`?windowDays=90&format=pdf\|csv`) |
| | `GET /api/v1/reports/inspections/{inspectionId}` | Scoped | PDF download |
| **Audit Logs** | `GET /api/v1/audit-logs` | Administrator | Append-only paginated audit trail (case-insensitive `actionType`; `403` others) |

Sample HTTP requests are included in `src/RiskOps.Api/RiskOps.Api.http`.

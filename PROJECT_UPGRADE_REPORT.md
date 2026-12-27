# RiskOps — recruiter-grade architecture audit and upgrade blueprint
**Audit date:** 27 December 2026 | **Checkout:** `C:\Development\Projects\RISKOPS` | **HEAD:** `b46503d` (fix(security,ui,perf): audit remediation, Swiss control-room UI, and /planner sandbox).  
**Scope:** tracked first-party files, current local source, workflows and available local checks; not a penetration test or certified industrial assessment. No source changes, dependency installation, deployment, production app startup, database mutation, or commits performed.

## 1. Executive verdict

RiskOps is a materially stronger portfolio project than a generic dashboard because it implements a domain-specific operational workflow: facilities, assets, inspections, risk findings, corrective actions, independent verification, impairment permits, reports, auditing and multi-tenant permissions. It combines ASP.NET Core 10/C#, EF Core/SQL Server (SQLite for isolated tests), React 19/TypeScript/Vite, TanStack Query, Recharts, Azure Bicep, Docker and a layered Domain/Application/Infrastructure/API design. The project is **not** presently proven production-ready or an ML/actuarial predictor. Its deterministic 5×5 likelihood/severity matrix is an explicit prioritization policy, not a probability estimator.

The new control-room UI and anonymous `/planner` are useful entry points, but the planner is still a single-browser risk-list sandbox; it should not be represented as a full industrial planning engine. A recruiter should see the real authorized workflow first, with the sandbox clearly distinguished. Prioritize reliable CI, field-grade offline work and security/data integrity before visual extras.

## 2. Scores (judgment, not measured performance)

| Area | Score / 10 | Evidence / why not 10 |
|---|---:|---|
| Domain & business value | 8 | CAPA, inspection, impairment workflows; no validated external customer impact |
| Backend architecture | 8 | layered domain/workflow engines and DTO validation; concurrency and atomicity need further proof |
| Frontend/UI | 7 | design refresh, rich operational views; planner still too shallow, no fresh browser review |
| Testing/CI | 6 | meaningful integration and browser suites; exact selector/report artifact failures unresolved in source |
| Security | 7 | JWT/refresh, MFA, role and tenant checks, email token body redaction; offline and queue policy gaps |
| Data/analytics | 7 | transparent risk/portfolio aggregation; no measured calibration or dataset validity |
| Deployment & operations | 5 | IaC, workflows, Docker exist; deployed staging/readiness/SLO not established |
| **Overall** | **69/100** | subjective static portfolio assessment, not certification or benchmark |

## 3. Evidence and regression findings

**Latest local changes:** `git show --stat -1` confirms jsdom upgrade in package/lock, remediation tests, authentication changes, new BackgroundEmailDispatcher, streamed file handling, score preview and control-room UI, 932-line Planner with 3 component tests. Old remote CI #16 at a44c7f0 had backend 106/106 tests, SQL and container checks passed, but frontend audit and one E2E failure; do not apply those historical numbers to this HEAD. jsdom 31.3.0 is now pinned by package/lock, which addresses the previously identified dependency path in source; current vulnerability scan is not verified.

| Priority | Confirmed source issue and impact | Exact fix | Acceptance evidence |
|---|---|---|---|
| P0 | `frontend/e2e/riskops.spec.ts:340` uses partial `getByLabel('Response for item 1')`; responsive mobile label also contains this text (`InspectionDetailPage.tsx` mobile/desktop controls). Previous #16 failed strict mode; current selector remains. | Scope locators to visible desktop table/mobile card and use exact names, preferably one shared semantic editor. | Desktop and 390px mobile separate journeys, all 5 roles complete and no duplicate interactive controls exposed. |
| P0 | `frontend/playwright.config.ts:11` only list reporter; `.github/workflows/ci.yml` expects `frontend/playwright-report/` HTML artifact. Failure diagnostics absent in #16. | Add list + HTML reporter (`open: never`), upload report and test-results on failure, include trace/screenshots. | Intentionally failing test produces downloadable trace and report; all 5 jobs green without disabling audit. |
| P0 | `Planner.tsx:66–84, 474–496` checks only subset of imported shape, omits owner/due/residual validation, unique IDs, version and import-size cap; accepts fractional likelihood/impact. Duplicate IDs compromise edit/remove identity; malformed residue can corrupt scores/render. | Strict schema, integer band validation, ISO date, bounded strings/amounts/rows/file size; reject invalid backup atomically with row-level messages; dedup or reject collisions. | Tests for invalid types, fractional scores, duplicate IDs, huge file and unsupported version; failed import leaves old data exactly intact. |
| P0 | `Planner.tsx:379–386` preset load replaces all items directly; JSON restore likewise at line 491; explicitly destructive operations lack confirmation. Save failures silently ignored at 299–302. | Preview import/preset, choose merge or replace, require confirmation when existing items, autosave status with quota failure and export fallback. | Existing plan survives canceled import and preset; quota failure visible; successful restore round-trips all fields. |
| P1 | `Planner.tsx:34,88,299` stores anonymous browser-wide localStorage; public route confirmed `App.tsx:78`. Intended sandbox is not tenant-isolated; shared browser can expose confidential risk notes. | Warn synthetic-only; private opt-in browser persistence and clear-on-exit; server-backed plans only behind auth with ownership/tenant isolation. | Anonymous sandbox cannot load private account records; shared browser/privacy tests; clear/export confirmed. |
| P1 | `Planner.tsx:38–43,343–354` fixed default bands and sum of ordinal scores; actual configured bands in `src/RiskOps.Domain/Services/RiskScoringEngine.cs:117–147`. Default seeder thresholds match, but live tenants can customize. Exposure reduction is ordinal point-change, not expected dollar loss. | Explicit default sandbox scoring scheme/version, label estimated ordinal prioritization delta; authenticated plan uses selected policy snapshot, no false claim of financial loss prevention. | All 25 cells against fixed test fixtures; user-configured thresholds isolated; baseline/target cards say scenario not observed. |
| P0 | `InspectionDetailPage.tsx:27–52,113–178` queue keyed only inspection ID, notes persisted in localStorage and storage exceptions swallowed. Reconnect flush can stop at first error, no server revision, no stable user binding. `AuthContext.tsx` logout clears token/user but does not purge queue. `InspectionsController.cs:540–577` UpdateItem overwrites fields without request version check. | Account + organization + inspection + item identifiers; store explicit transaction revision/ETag with durable idempotency key; pending/failed/conflict state, retry transient only; private offline opt-in + logout and storage quota handling; reject stale revision with 409. | Offline/reload/reconnect preserves every edit; two devices edit same record → conflict UI, explicit resolution; old user data never replayed under new user; 401 does not discard queue; no false saved notification. |
| P1 | `BackgroundEmailDispatcher.cs:26–37,50–90` queues in memory with FullMode.Wait; restart loses pending reset emails, saturated queue can block request, retry tasks not durable, SMTP no-host `SmtpEmailSender.cs:23–29` returns success while skipping delivery. Reset token body logging fixed at current HEAD. | Production mail readiness and explicit disabled status, durable outbox with TTL, bounded enqueue, retry schedule/dead letter, no raw token or body logs; secure reset URL with trusted origin. | Fake sender simulates failure and restart; expired reset messages not delivered; no secrets in logs; forgot-password response stays generic; actual sandbox email received if configured. |
| P1 | `AuthController.cs:126,468` time-limited MFA challenge binds user ID; no explicit persisted single-use challenge seen. DataProtection shared durable key config not located in inspected Program/DI. | Enforce single-use challenge with user/security stamp and atomic consumption; persist/rotate shared key ring in multi-instance environment. Add recovery procedure. | Reuse denied; expired/stale security stamp denied; sequential/parallel verification regression; restart and replica tests with test keys. |
| P1 | `frontend/vercel.json` excludes API from SPA rewrite and CSP only allows same-origin connect; sample API-proxy config separate. A static deployment alone is not proof backend works. | Document same-origin proxy contract and cookie/CSRF configuration; deploy only with approval. | Fresh production-like environment: login→refresh→logout, authorized API call, protected URL hard refresh, no cookie/CORS loop. |
| P1 | `README.md:245–246`, `docs/SECURITY.md:36`, `docs/architecture.md:111`, `docs/testing.md:13–14` contain stale all-pass historical scores and MFA-deferred statement despite implemented TOTP. | Generate versioned test tables from current CI, distinguish historical and local verification, update MFA versus deferred enterprise SSO. | Documentation has commit ID, date, real test outputs, limitations and no unsupported production claims. |

Security concerns above are source-review observations and threat hypotheses, not evidence of compromise. Existing isolation checks and role validation are strengths; keep them. Do not remove security controls just to make tests pass.

## 4. Upgrade the risk planner into an industrial decision workspace

### Product identity: RiskOps Field Assurance & Loss Prevention
Primary personas: facility manager, risk engineer, maintenance lead, EHS/operations supervisor and read-only management. Core workflow: create facility and asset register → inspection plan/template → mobile checklist with severity, evidence, asset and failure-mode link → review or return → verified risk finding → CAPA assignment, due date and budget → remediation evidence → independent verifier → residual assessment and revised priority → audit/PDF export. Keep the separate impairment permit workflow for fire protection outages and alert escalation. Never imply automated approval, insurance underwriting, loss/downtime prediction, or compliance certification.

**Planner V2 (authenticated, separate from existing anonymous demo):**
- Plan header: facility, scope, owner, reviewer, period, revision and draft/submitted/approved states. Attach evidence links and source record IDs, not duplicated sensitive data in browser.
- Asset tree + process area map: facility → zone → equipment → open risks, filters by status, owner, due, risk type and criticality. Tabulate count of unresolved and overdue items from actual server data.
- Inspection calendar and crew assignment: planned/actual dates, overdue indicator, template version, reviewer, offline status. Link to actual InspectionDetail instead of creating disconnected checklists.
- Decision board: corrective action workload, blocked/dependency chain, estimate and budget scenario, inspector and reviewer queues. Explicitly separate proposed mitigations from verified remediations; multiple alternatives compare estimated cost, ordinal change, effort and deadline. Show assumptions and missing evidence. Never calculate ROI without validated cost/loss inputs.
- Before/after scenario with per-asset residual risk and evidence lineage. Sum-of-ordinal score only labeled prioritization index; show distribution per risk band and unresolved critical counts rather than falsely predicting loss.
- Industrial example using **synthetic** manufacturing portfolio: switchgear inspection finds thermal hotspot → finding classified by tenant score policy → action assigned to qualified maintenance lead → reviewer inspects uploaded evidence → verified remediation changes residual score, audit records why. A second case shows red-tag impairment permit scheduled, activated, notified and restored. Do not provide field safety instructions or assert regulatory compliance.
- Prefer add thin feature modules and endpoints around existing Domain states; avoid writing duplicate risk/CAPA logic in React. Keep anonymous sandbox local, with explicitly synthetic preset packs and export.

### UI/UX acceptance criteria
- Swiss control-room layout: charcoal navigation, visible site/facility breadcrumb, consistent status legend, restrained accent; data-dense content grid, no marketing widgets inside operations. Use layout hierarchy rather than excessive gradients.
- Overview: critical queue, overdue CAPA, inspections today, permits open, downtime-risk indicators labeled proxy; trend axes and clickable cards link to filtered records. Display loading, zero state and stale-data timestamps.
- Planner: four-panel responsive design (context, scenario list, risk matrix, scenario inspector). Row keyboard navigation, accessible dialogs, focus restoration, empty/invalid/error states, destructive confirmations; motion 120–180 ms state transitions and subtle risk status change, respect reduced motion. Use existing chart theme and tokens rather than page-specific CSS.
- Field device: responsive checklist cards, 44px targets, touch-friendly controls, one-question-at-a-time optional mode, camera/file choice, evidence thumbnails, offline banner and retry/review panel. Prevent accidental losing unsaved work without forcing full-page reload.
- Risk detail: decision timeline, before/after bands, evidence drawer, reviewer identity, change rationale; export includes timestamps/versions. Role-restricted buttons hidden **and** server permission tested.
- Test at 390×844, 768×1024, 1440×900 light/dark with keyboard; target zero critical axe findings, no horizontal page overflow at supported widths; no duplicate IDs or CSS-only hidden focusable elements. These are targets to verify, not achieved measurements.

## 5. First-party folder/key-file upgrade inventory

| Folder/file group | Current role and planned work |
|---|---|
| Root README, CONTRIBUTING, global.json, RiskOps.sln, dotnet-tools.json | Version evidence/current setup, architecture ADR and demo instructions; lock supported SDK policy and CI version compatibility. |
| .github/workflows/ci.yml, dast-zap.yml | Restore frontend/E2E, dependency gates, measurable artifact retention; separate approved staging DAST with test accounts and explicit scope. |
| frontend/src/App.tsx, main.tsx, api/client.ts, auth/AuthContext.tsx | Route protection, request/session state; split public sandbox/authenticated routes, typed query errors, retry safe only, safe logout cache purge, auth recovery test. |
| frontend/src/components/AppShell.tsx, BrandMark, CommandPalette, NotificationCenter | Facility context, role-specific navigation, keyboard commands, unread status, accessible landmark/focus consistency. |
| frontend/src/components/UiPrimitives.tsx, ToastContext, ErrorBoundary | Reusable dialogs/tables/risk matrix with focus, optimistic errors, validation messages and correlation IDs. |
| frontend/src/pages/Planner.tsx | Extract typed domain/import-export functions, versioned schema, scenario components; preserve lightweight anonymous demo. Add authenticated plan feature module. |
| frontend/src/pages/OverviewPage.tsx, AnalyticsPage.tsx, RisksPage.tsx, RiskDetailPage.tsx | Filtered actionable KPIs, evidence/workflow timelines, deterministic-scoring labels, verified vs simulated data. |
| frontend/src/pages/Facilities*, Assets*, Inspections*, InspectionDetailPage.tsx | Asset/location drilldown, validation, field capture, offline/conflict reconciliation, template versioning and inspection review. |
| frontend/src/pages/Actions*, ImpairmentsPage.tsx, ReportsPage.tsx | CAPA dependencies, due/escalation and reviewer queue, permit lifecycle, accessible export jobs/status. |
| frontend/src/pages/AdministrationPage.tsx, AuditLogsPage.tsx, LoginPage.tsx | MFA enrollment/recovery, user access, tenant risk policy preview, audit privacy and session revocation. |
| frontend/src/styles/{tokens,global}.css, utils/{format,hooks,useChartTheme}.ts | Accessible typography, density, semantic colors, chart legend, dark/light and reduced-motion. |
| frontend/src/types/api.ts | Keep contract synchronized with DTO/OpenAPI (generated client considered after contracts stabilize). |
| frontend/src/test, e2e, playwright config, vite config, vercel configs | Unit/import/boundary and responsive workflow tests, artifact fixes, actual proxy tests, representative test data. |
| src/RiskOps.Domain/{Entities,Enums,Services,Workflows,Common} | Central business invariants, explicit state transitions, versioned scoring; add plan scenario domain only if justified; no duplicate logic. |
| src/RiskOps.Application/{Abstractions,DTOs,Common,Validators,Services} | Version/concurrency contracts, input constraints, idempotency, domain service orchestration, responsible email queue interface. |
| src/RiskOps.Api/Controllers/{Facilities,Assets,Inspections,Risks,Actions,Impairments}Controller.cs | Workflow resource boundaries, transaction/optimistic version and integration tests for tenant/role operations. |
| src/RiskOps.Api/Controllers/{Auth,Admin,Attachments,Analytics,AuditLogs,Notifications,Reports}Controller.cs | Session/MFA, risk configuration snapshots, secure uploads/quarantine, scoped reads, export receipts and background job status. |
| src/RiskOps.Api/Program.cs, Middleware/ApiMiddleware.cs, Services/CurrentUserService.cs, appsettings* | Startup readiness, secret-safe logs, auth/CSRF/CORS/rate-limit policy; production config validation, multi-instance data protection. |
| src/RiskOps.Infrastructure/Persistence/RiskOpsDbContext.cs, AuditSaveChangesInterceptor, DataSeeder, Identity | Keep default-deny tenant filters, version checks, append-only audit, synthetic seed isolation; test cross-tenant relational constraints and transaction boundaries. |
| src/RiskOps.Infrastructure/Persistence/Migrations, infra/sql | Never hand-edit prior deployed migrations; introduce additive new revisions, generate idempotent script, validate fresh and upgrade paths on SQL Server test environment. |
| src/RiskOps.Infrastructure/Services/{AuthAndDirectoryServices,BackgroundEmailDispatcher,SmtpEmailSender,FileStorageServices,NotificationService,QuestPdfReportService}.cs | Durable email/notification handling, private blobs, antivirus/quarantine decision, secure delivery, performance-bound reports, redaction and authorization. |
| tests/RiskOps.Tests.Unit, Integration, E2eHost | Preserve existing domain, workflow, security and auth tests; add concurrency, multi-tenant offline, import-schema, reset, SSRF/file controls and real SQL regression test. Never exercise production data. |
| infra/main.bicep, Dockerfile, compose, scripts/setup-dev-secrets.ps1, scripts/start-demo.ps1 | Reproducible approved staging IaC, nonroot image, key vault, rollback and restore; seed isolated demo. Review licenses and costs before provisioning. |
| docs/{architecture,database,api-contracts,ENVIRONMENT,SECURITY,USER_GUIDE,deployment-azure,testing}.md | Sync current source/CI, state scope, update user workflow screenshots after verified redesign, include known limitations. |

Generated node_modules, .git objects, bin/obj, caches, screenshots and lockfiles are not independent feature implementation targets; package lock is maintained via approved dependency updates.

## 6. Backend, security, data integrity and observability acceptance gates

- Tenant isolation: test Administrator, FacilityManager, RiskEngineer, MaintenanceEngineer, Management and two organizations across list, detail, upload, export and audit; negative requests should reveal no cross-tenant data. New scenario backend obeys same rules.
- Transactions: risk/state update and audit history should agree even when a write fails. Use server enforced state machine and RowVersion, idempotency on retryable writes. Test parallel edits, repeated requests, cancellation and rollback with synthetic test data.
- Authentication: MFA request/enrollment/disable/recovery, login rate limit, revoked JWT/refresh, expired tokens, account status, same-origin cookies and generic forgot-password response. Test raw reset token absence in structured logs.
- File controls: size, extension/magic bytes, authorization, private storage, user-safe filename, malware scanning/quarantine and untrusted CSV; document what infrastructure is not enabled. DAST only authorized staging; never claim pentest completed.
- Observability: request correlation, anonymous/no-secret structured logs, queue health, PDF processing and database query latency. Alert on error bursts, saturation and delivery dead-letter; establish baselines before promising SLOs.
- Performance targets for synthetic 25 concurrent users: p95 common reads <500 ms, p95 non-export writes <750 ms, no uncaught errors; measure with representative seeded data, include hardware/env. PDF and export separate timing and bounded concurrency; do not fabricate throughput.
- Recovery: reviewed staging deployment, database backup/restore and rollback drill; verify API and SQL health, secret rotation, least privilege; document actual RPO/RTO instead of inventing.
- No cloud resources, domain, paid subscriptions or authorization changes may be made without approval.

## 7. Delivery roadmap

**Days 1–3 — release gate:** fix stale E2E selector/report artifacts; implement strict planner validation and confirmation; expose save failures; verify dependency lock and current audit, frontend typecheck/build/tests and backend tests in isolated environment. Update README status with current commit and logs. Acceptance: no skips to conceal failures, all relevant checks recorded, known failure has regression test.

**Days 4–14 — strong domain workflow:** modularize Planner and add authenticated versioned scenarios; bind records to facilities/assets/inspection evidence and policy snapshot; fix offline conflicts/idempotency/storage privacy; enhance reset delivery and recovery; add cross-role/tenant tests and real SQL integration in ephemeral infrastructure; make every screen action meaningful, mobile keyboard navigation pass; demo walkthrough ready.

**Days 15–30 — engineering evidence:** approved staging, security scan and remediation, performance/load test, restore/rollback drill; synthetic demonstrations and feedback with at least three willing testers if available; record actual timings, observed usability problems and fixes; publish architecture diagrams, limitations, screenshots, and 90-second demo. Optional: private telemetry ingestion or ML only if consented/time-stamped labeled incident data exists, train/evaluate time-aware and avoid causal/actuarial claims; not needed for credible full-stack portfolio.

## 8. 90-second recruiter demo script
- 0–10s: Problem: dispersed inspection notes and incomplete corrective actions; RiskOps connects evidence, workflow and actual responsibility.
- 10–25s: Sign in as a synthetic risk engineer; choose facility and asset; open inspection. Show clear role and scoring context.
- 25–40s: Mark a checklist issue, create a risk linked to the asset/inspection and attach synthetic evidence.
- 40–55s: Assign corrective action, owner, due date and target mitigation; scenario displays ordinal change, not dollars predicted.
- 55–70s: Switch to independent verifier; accept evidence and record residual assessment, inspect the audit timeline. Show impairment permit notification if available.
- 70–82s: Management overview filters to critical and overdue risks; generate authorized report.
- 82–90s: Show architecture and latest real CI status; mention deterministic model, tenant boundaries, offline conflict work and one limitation. Use only verified steps; if a step has not passed E2E say so rather than fake a demo.

## 9. Honest resume bullets and interview preparation
Use the following based on current source; replace verbs with personal contributions you can explain. Do not claim production customer deployment, time saved, savings, certification, ML accuracy, or zero vulnerabilities absent evidence.

- Developed an industrial risk and inspection management platform with ASP.NET Core, EF Core/SQL Server and a React/TypeScript dashboard, connecting assets, findings, corrective actions and independent verification through explicit workflow states.
- Implemented a deterministic 5×5 risk-scoring policy with configurable thresholds, versioned assessments and residual-risk visualization, distinguishing prioritization from financial-loss prediction.
- Designed tenant-aware role-based authorization, token lifecycle/MFA, evidence uploads and audit capabilities; created domain, integration and Playwright checks for critical workflows.
- Prepared Docker and Azure Bicep infrastructure and GitHub Actions pipelines for build, testing, dependency checks and SQL Server smoke validation; report only results confirmed at the relevant commit.

**Q: Why not use ML?** A: Risk evaluation requires explainable policy; without labeled operational loss history, multiplying likelihood and severity produces an ordinal prioritization score, not predictive loss. ML is future research, with separate validation.
**Q: How do tenants remain isolated?** A: Server resource-level authorization and EF global tenant query filters. Tests need negative checks for every endpoint, including exports/attachments; client role hiding is UX only.
**Q: What happens when two engineers submit the same edit?** A: Existing entities use row-version checks in several updates; offline checklist items still need explicit revision and conflict handling. Proposed ETag/idempotency prevents silent overwrites and repeated effects.
**Q: Why an email queue?** A: Decouples delivery from reset request and reduces synchronous mail latency, but in-memory queue cannot guarantee restart delivery. Durable outbox/TTL and safe logging are next.
**Q: Is it deployed and production-ready?** A: Infrastructure templates and CI exist; old runs verified backend/SQL/container paths. Current staging and runtime security/load/recovery evidence must be obtained separately.
**Q: Why both Planner and actual inspection flow?** A: Sandbox demonstrates scenario scoring offline in browser; authenticated operations preserve tenant, evidence and workflow approval. They must not be conflated.
**Q: What is your strongest engineering tradeoff?** A: Domain state machines and transparent risk scoring over a black-box dashboard. Prioritize data integrity and user verification over feature count.

## 10. Runtime verification summary and limitations
The local package dependencies already existed. The frontend typecheck was attempted with no emit, and component tests were attempted without app startup; exact completion is appended below when available. Installed .NET SDK list showed 11.0.101 only, while global.json requests 10.0.405 with latestMajor roll-forward. Current backend runtime tests were not executed (no dependency restore, DB/app mutation, external changes allowed). Historical remote CI from a44c7f0 is useful for identifying the selector failure but does not validate b46503d. No new browser screenshot review, live Azure, SQL migration replay, actual SMTP, dynamic security scan, load benchmark or production evaluation. Reproduce safely on an isolated test environment after approval.

**Release checklist:** checklist concurrency reviewed, imported data validated, security gates not disabled, authenticated planner workflow integrated, claims traceable to evidence, actual CI green and documentation matches commit.

**Completed local check (27 Dec, HEAD b46503d):** npm run typecheck passed (both tsc no-emit invocations); npm test passed **25/25 tests in 2 files** (Vitest 5.1.2, 33.89 seconds). These are current frontend component/unit checks, not browser E2E or production performance measurements.

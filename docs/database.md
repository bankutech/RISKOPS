# RiskOps Database Schema (Microsoft SQL Server)

The relational schema is defined via EF Core 10 Code-First in `RiskOpsDbContext` and emitted as:
- Migrations: `*_InitialCreate.cs`, `*_AddPerformanceIndexes.cs`, `*_AddIdempotencyRecords.cs`, `*_AddEnterpriseFeatures.cs`, and `*_AddImpairmentPermits.cs` under `src/RiskOps.Infrastructure/Persistence/Migrations/`
- Idempotent T-SQL scripts: `infra/sql/001_InitialCreate.sql`, `infra/sql/002_AddPerformanceIndexes.sql`, `infra/sql/003_AddIdempotencyRecords.sql`, `infra/sql/004_AddEnterpriseFeatures.sql`, `infra/sql/005_AddImpairmentPermits.sql`, and combined `infra/sql/full_idempotent.sql`

## Entity-Relationship Diagram

```mermaid
erDiagram
    Organizations ||--o{ AspNetUsers : employs
    Organizations ||--o{ Facilities : owns
    Organizations ||--o{ RiskScoringConfigs : versions
    Facilities ||--o{ FacilityManagers : assigned_to
    AspNetUsers ||--o{ FacilityManagers : manages
    Facilities ||--o{ Assets : contains
    Assets ||--o{ AssetMaintenanceRecords : logs
    Facilities ||--o{ Inspections : conducts
    Inspections ||--o{ InspectionAssets : covers
    Assets ||--o{ InspectionAssets : included_in
    Inspections ||--o{ InspectionItems : evaluates
    Facilities ||--o{ RiskFindings : hosts
    Assets ||--o{ RiskFindings : exhibits
    Inspections ||--o{ RiskFindings : discovers
    RiskFindings ||--o{ RiskAssessments : tracks_history
    RiskScoringConfigs ||--o{ RiskAssessments : scored_with
    RiskFindings ||--o{ CorrectiveActions : remediated_by
    Facilities ||--o{ CorrectiveActions : scopes
    CorrectiveActions ||--o{ ActionComments : discusses
    CorrectiveActions ||--o{ ActionHistory : logs_transitions
    AspNetUsers ||--o{ RefreshTokens : holds
    Organizations ||--o{ IdempotencyRecords : deduplicates
    AspNetUsers ||--o{ Notifications : receives
    AspNetUsers ||--o| NotificationPreferences : configures
    Organizations ||--o{ InspectionTemplates : defines
    InspectionTemplates ||--o{ InspectionTemplateItems : contains
    InspectionTemplates ||--o{ Inspections : templates
    Inspections ||--o| Inspections : spawns_next_cycle
    CorrectiveActions ||--o| CorrectiveActions : depends_on
    Organizations ||--o| EscalationPolicies : tunes
    Facilities ||--o{ ImpairmentPermits : tags
    Assets ||--o{ ImpairmentPermits : impaired_by
```

## Key Relational Integrity Rules

1. **SQL Server Cascade Path Safety:** Cross-entity foreign keys explicitly specify `DeleteBehavior.Restrict` (`ON DELETE NO ACTION`) to eliminate SQL Server Error 1785 multiple-cascade-path failures. True owned child tables (`InspectionAssets`, `InspectionItems`, `AssetMaintenanceRecords`, `ActionComments`) cascade from their single parent.
2. **Optimistic Concurrency:** `Facilities`, `Assets`, `Inspections`, `RiskFindings`, `CorrectiveActions`, and `ImpairmentPermits` expose native SQL Server `rowversion` tokens. Updates pass `rowVersion` back and fail cleanly with HTTP `409 Conflict` when stale.
3. **Domain `CHECK` Constraints (SQL Server):**
   - `CK_RiskFindings_Likelihood`: `BETWEEN 1 AND 5`
   - `CK_RiskFindings_Severity`: `BETWEEN 1 AND 5`
   - `CK_RiskFindings_Score`: `[CurrentScore] = [CurrentLikelihood] * [CurrentSeverity]`
   - `CK_RiskAssessments_Likelihood` / `Severity` / `Score`: same invariants on immutable history
   - `CK_CorrectiveActions_Progress`: `BETWEEN 0 AND 100`
   - `CK_CorrectiveActions_Escalation`: `BETWEEN 0 AND 3`
   - `CK_Inspections_Recurrence`: `IS NULL OR BETWEEN 7 AND 365`
   - `CK_EscalationPolicies_Tier1`: `BETWEEN 1 AND 180`
   - `CK_EscalationPolicies_Tier2`: `> [Tier1MaxDays] AND <= 365`
   - `CK_EscalationPolicies_Reminder`: `BETWEEN 0 AND 30`
4. **Unique Constraints & Indexes:**
   - Unique `Organizations(Code)`, `RefreshTokens(TokenHash)`, `IdempotencyRecords(OrganizationId, UserId, RouteKey, IdempotencyKey)`, `NotificationPreferences(OrganizationId, UserId)`, `EscalationPolicies(OrganizationId)`, and `InspectionTemplates(OrganizationId, Name)`
   - Tenant-scoped unique codes: `(OrganizationId, Code)`, `(OrganizationId, AssetTag)`, `(OrganizationId, InspectionNumber)`, `(OrganizationId, FindingCode)`, `(OrganizationId, ActionCode)`, `(OrganizationId, PermitCode)`, `(OrganizationId, Version)`
   - Performance composite indexes on `(OrganizationId, FacilityId, CurrentLevel, Status)`, `(OrganizationId, FacilityId, Status, DueDate)`, `(OrganizationId, FacilityId, Status, ExpectedRestoreAt)`, `(OrganizationId, AssignedToUserId, Status)`, `(OrganizationId, IsOverdue, EscalationLevel)`, `(Status, DueDate, IsOverdue)`, `(ExpiresAt, RevokedAt)`, `IdempotencyRecords(CreatedAt)`, `Notifications(OrganizationId, RecipientUserId, IsRead, CreatedAt)`, `InspectionTemplates(OrganizationId, IsActive, InspectionType)`, `InspectionTemplateItems(OrganizationId, TemplateId, SortOrder)`, `Inspections(TemplateId)`, `Inspections(SpawnedNextInspectionId)`, `CorrectiveActions(DependsOnActionId)`, and `(OrganizationId, OccurredAt)`.
5. **UTC Timestamps:** Every `datetime2` timestamp is normalized and stored in UTC.
6. **Multi-Tenant Query Filters:** Every tenant entity defines an EF Core global query filter on `OrganizationId == CurrentOrgId` (fails closed to empty GUID when unauthenticated).
7. **Data Retention & Privacy Governance:**
   - `RefreshTokens`: automatically pruned by `OverdueEscalationBackgroundService` once expired or revoked for >30 days (stores SHA-256 hashes only, never raw tokens).
   - `IdempotencyRecords`: stores optional `Idempotency-Key` response payloads for duplicate-POST suppression on field creation routes; automatically pruned by `OverdueEscalationBackgroundService` after 24 hours.
   - `AuditLogs`: immutable by design; captures `UserEmail`, `IpAddress`, and recursively redacted before/after JSON (passwords/tokens/secrets redacted by `AuditService`). Before regulated GDPR/DPDP production deployment, configure an organization-specific retention/archival and IP-anonymization policy (and user de-identification rather than hard delete to preserve audit integrity).
   - User offboarding: accounts are soft-deactivated (`IsActive = false`), Identity `SecurityStamp` is rotated, and all active refresh tokens are revoked immediately rather than hard-deleting historical inspectors/actors.

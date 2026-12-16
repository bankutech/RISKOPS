# RiskOps Database Schema (Microsoft SQL Server)

The relational schema is defined via EF Core 10 Code-First in `RiskOpsDbContext` and emitted as:
- Migration: `src/RiskOps.Infrastructure/Persistence/Migrations/*_InitialCreate.cs`
- Idempotent T-SQL script: `infra/sql/001_InitialCreate.sql`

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
```

## Key Relational Integrity Rules

1. **SQL Server Cascade Path Safety:** Cross-entity foreign keys explicitly specify `DeleteBehavior.Restrict` (`ON DELETE NO ACTION`) to eliminate SQL Server Error 1785 multiple-cascade-path failures. True owned child tables (`InspectionAssets`, `InspectionItems`, `AssetMaintenanceRecords`, `ActionComments`) cascade from their single parent.
2. **Optimistic Concurrency:** `Facilities`, `Assets`, `Inspections`, `RiskFindings`, and `CorrectiveActions` expose native SQL Server `rowversion` tokens. Updates pass `rowVersion` back and fail cleanly with HTTP `409 Conflict` when stale.
3. **Domain `CHECK` Constraints (SQL Server):**
   - `CK_RiskFindings_Likelihood`: `BETWEEN 1 AND 5`
   - `CK_RiskFindings_Severity`: `BETWEEN 1 AND 5`
   - `CK_RiskFindings_Score`: `[CurrentScore] = [CurrentLikelihood] * [CurrentSeverity]`
   - `CK_RiskAssessments_Likelihood` / `Severity` / `Score`: same invariants on immutable history
   - `CK_CorrectiveActions_Progress`: `BETWEEN 0 AND 100`
   - `CK_CorrectiveActions_Escalation`: `BETWEEN 0 AND 3`
4. **Unique Constraints & Indexes:**
   - Unique `Organizations(Code)` and `RefreshTokens(TokenHash)`
   - Tenant-scoped unique codes: `(OrganizationId, Code)`, `(OrganizationId, AssetTag)`, `(OrganizationId, InspectionNumber)`, `(OrganizationId, FindingCode)`, `(OrganizationId, ActionCode)`, `(OrganizationId, Version)`
   - Performance composite indexes on `(OrganizationId, FacilityId, CurrentLevel, Status)`, `(OrganizationId, FacilityId, Status, DueDate)`, `(OrganizationId, AssignedToUserId, Status)`, `(OrganizationId, IsOverdue, EscalationLevel)`, and `(OrganizationId, OccurredAt)`.
5. **UTC Timestamps:** Every `datetime2` timestamp is normalized and stored in UTC.
6. **Multi-Tenant Query Filters:** Every tenant entity defines an EF Core global query filter on `OrganizationId == CurrentOrgId` (fails closed to empty GUID when unauthenticated).
7. **Data Retention & Privacy Governance:**
   - `RefreshTokens`: automatically pruned by `OverdueEscalationBackgroundService` once expired or revoked for >30 days (stores SHA-256 hashes only, never raw tokens).
   - `AuditLogs`: immutable by design; captures `UserEmail`, `IpAddress`, and sanitized before/after JSON (passwords/tokens redacted by `AuditService`). Before regulated GDPR/DPDP production deployment, configure an organization-specific retention/archival and IP-anonymization policy (and user de-identification rather than hard delete to preserve audit integrity).
   - User offboarding: accounts are soft-deactivated (`IsActive = false`) and all active refresh tokens are revoked immediately rather than hard-deleting historical inspectors/actors.

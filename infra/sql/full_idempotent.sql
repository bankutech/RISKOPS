IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] uniqueidentifier NOT NULL,
        [Description] nvarchar(300) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [Attachments] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [EntityType] int NOT NULL,
        [EntityId] uniqueidentifier NOT NULL,
        [FacilityId] uniqueidentifier NULL,
        [OriginalFileName] nvarchar(260) NOT NULL,
        [StoredFileKey] nvarchar(300) NOT NULL,
        [ContentType] nvarchar(150) NOT NULL,
        [SizeBytes] bigint NOT NULL,
        [Sha256Hash] nvarchar(64) NOT NULL,
        [StorageProvider] int NOT NULL,
        [UploadedByUserId] uniqueidentifier NOT NULL,
        [UploadedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Attachments] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NULL,
        [FacilityId] uniqueidentifier NULL,
        [UserId] uniqueidentifier NULL,
        [UserEmail] nvarchar(256) NULL,
        [ActionType] nvarchar(100) NOT NULL,
        [EntityType] nvarchar(100) NOT NULL,
        [EntityId] nvarchar(100) NOT NULL,
        [PreviousValueJson] nvarchar(max) NULL,
        [NewValueJson] nvarchar(max) NULL,
        [MetadataJson] nvarchar(max) NULL,
        [CorrelationId] nvarchar(80) NULL,
        [IpAddress] nvarchar(64) NULL,
        [OccurredAt] datetime2 NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [Organizations] (
        [Id] uniqueidentifier NOT NULL,
        [Code] nvarchar(40) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Industry] nvarchar(120) NOT NULL,
        [HeadquartersLocation] nvarchar(200) NOT NULL,
        [ContactEmail] nvarchar(256) NULL,
        [Description] nvarchar(1000) NULL,
        [IsDemoData] bit NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_Organizations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [FullName] nvarchar(150) NOT NULL,
        [JobTitle] nvarchar(120) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUsers_Organizations_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organizations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [Facilities] (
        [Id] uniqueidentifier NOT NULL,
        [Code] nvarchar(40) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Type] int NOT NULL,
        [Status] int NOT NULL,
        [AddressLine] nvarchar(300) NOT NULL,
        [City] nvarchar(120) NOT NULL,
        [StateProvince] nvarchar(120) NOT NULL,
        [Country] nvarchar(100) NOT NULL,
        [PostalCode] nvarchar(24) NOT NULL,
        [FloorAreaSqMeters] decimal(14,2) NOT NULL,
        [YearBuilt] int NULL,
        [OccupantCount] int NULL,
        [PrimaryOperations] nvarchar(500) NULL,
        [Notes] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Facilities] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Facilities_Organizations_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organizations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [RiskScoringConfigs] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [Version] int NOT NULL,
        [LowMax] int NOT NULL,
        [ModerateMax] int NOT NULL,
        [HighMax] int NOT NULL,
        [CriticalMin] int NOT NULL,
        [LowSlaDays] int NOT NULL,
        [ModerateSlaDays] int NOT NULL,
        [HighSlaDays] int NOT NULL,
        [CriticalSlaDays] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedById] uniqueidentifier NOT NULL,
        [Notes] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_RiskScoringConfigs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RiskScoringConfigs_Organizations_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organizations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] uniqueidentifier NOT NULL,
        [RoleId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] uniqueidentifier NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [RefreshTokens] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TokenHash] nvarchar(128) NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedByIp] nvarchar(64) NULL,
        [RevokedAt] datetime2 NULL,
        [RevokedByIp] nvarchar(64) NULL,
        [ReplacedByTokenHash] nvarchar(128) NULL,
        [RevocationReason] nvarchar(200) NULL,
        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [Assets] (
        [Id] uniqueidentifier NOT NULL,
        [FacilityId] uniqueidentifier NOT NULL,
        [AssetTag] nvarchar(40) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Category] int NOT NULL,
        [Status] int NOT NULL,
        [Criticality] int NOT NULL,
        [Manufacturer] nvarchar(120) NULL,
        [Model] nvarchar(120) NULL,
        [SerialNumber] nvarchar(120) NULL,
        [LocationWithinFacility] nvarchar(200) NULL,
        [InstalledAt] datetime2 NULL,
        [LastMaintenanceAt] datetime2 NULL,
        [NextMaintenanceAt] datetime2 NULL,
        [TechnicalNotes] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Assets] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Assets_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [FacilityManagers] (
        [FacilityId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [AssignedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_FacilityManagers] PRIMARY KEY ([FacilityId], [UserId]),
        CONSTRAINT [FK_FacilityManagers_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_FacilityManagers_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [Inspections] (
        [Id] uniqueidentifier NOT NULL,
        [InspectionNumber] nvarchar(40) NOT NULL,
        [FacilityId] uniqueidentifier NOT NULL,
        [LeadInspectorId] uniqueidentifier NOT NULL,
        [ReviewedById] uniqueidentifier NULL,
        [Title] nvarchar(200) NOT NULL,
        [Type] int NOT NULL,
        [Status] int NOT NULL,
        [ScheduledDate] datetime2 NOT NULL,
        [StartedAt] datetime2 NULL,
        [SubmittedAt] datetime2 NULL,
        [ReviewedAt] datetime2 NULL,
        [ApprovedAt] datetime2 NULL,
        [ScopeSummary] nvarchar(1500) NULL,
        [SummaryNotes] nvarchar(4000) NULL,
        [ReviewNotes] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Inspections] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Inspections_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [AssetMaintenanceRecords] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [AssetId] uniqueidentifier NOT NULL,
        [PerformedByUserId] uniqueidentifier NOT NULL,
        [PerformedAt] datetime2 NOT NULL,
        [MaintenanceType] nvarchar(120) NOT NULL,
        [Summary] nvarchar(2000) NOT NULL,
        [Outcome] int NOT NULL,
        [NextDueAt] datetime2 NULL,
        [WorkOrderReference] nvarchar(80) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_AssetMaintenanceRecords] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AssetMaintenanceRecords_Assets_AssetId] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [InspectionAssets] (
        [InspectionId] uniqueidentifier NOT NULL,
        [AssetId] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_InspectionAssets] PRIMARY KEY ([InspectionId], [AssetId]),
        CONSTRAINT [FK_InspectionAssets_Assets_AssetId] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InspectionAssets_Inspections_InspectionId] FOREIGN KEY ([InspectionId]) REFERENCES [Inspections] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [InspectionItems] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [InspectionId] uniqueidentifier NOT NULL,
        [AssetId] uniqueidentifier NULL,
        [Category] int NOT NULL,
        [Prompt] nvarchar(500) NOT NULL,
        [Response] int NOT NULL,
        [ObservationNotes] nvarchar(2000) NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_InspectionItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InspectionItems_Assets_AssetId] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InspectionItems_Inspections_InspectionId] FOREIGN KEY ([InspectionId]) REFERENCES [Inspections] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [RiskFindings] (
        [Id] uniqueidentifier NOT NULL,
        [FindingCode] nvarchar(40) NOT NULL,
        [FacilityId] uniqueidentifier NOT NULL,
        [AssetId] uniqueidentifier NULL,
        [InspectionId] uniqueidentifier NULL,
        [InspectionItemId] uniqueidentifier NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(4000) NOT NULL,
        [Category] int NOT NULL,
        [Status] int NOT NULL,
        [CurrentLikelihood] int NOT NULL,
        [CurrentSeverity] int NOT NULL,
        [CurrentScore] int NOT NULL,
        [CurrentLevel] int NOT NULL,
        [CurrentExplanation] nvarchar(1500) NOT NULL,
        [ScoringConfigVersion] int NOT NULL,
        [RecommendedAction] nvarchar(2000) NOT NULL,
        [IdentifiedAt] datetime2 NOT NULL,
        [IdentifiedById] uniqueidentifier NOT NULL,
        [LastAssessedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_RiskFindings] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_RiskFindings_Likelihood] CHECK ([CurrentLikelihood] BETWEEN 1 AND 5),
        CONSTRAINT [CK_RiskFindings_Score] CHECK ([CurrentScore] = [CurrentLikelihood] * [CurrentSeverity]),
        CONSTRAINT [CK_RiskFindings_Severity] CHECK ([CurrentSeverity] BETWEEN 1 AND 5),
        CONSTRAINT [FK_RiskFindings_Assets_AssetId] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RiskFindings_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RiskFindings_InspectionItems_InspectionItemId] FOREIGN KEY ([InspectionItemId]) REFERENCES [InspectionItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RiskFindings_Inspections_InspectionId] FOREIGN KEY ([InspectionId]) REFERENCES [Inspections] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [CorrectiveActions] (
        [Id] uniqueidentifier NOT NULL,
        [ActionCode] nvarchar(40) NOT NULL,
        [FacilityId] uniqueidentifier NOT NULL,
        [RiskFindingId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(4000) NOT NULL,
        [Priority] int NOT NULL,
        [Status] int NOT NULL,
        [AssignedToUserId] uniqueidentifier NULL,
        [CreatedByUserId] uniqueidentifier NOT NULL,
        [VerifiedByUserId] uniqueidentifier NULL,
        [DueDate] datetime2 NOT NULL,
        [StartedAt] datetime2 NULL,
        [SubmittedForVerificationAt] datetime2 NULL,
        [CompletedAt] datetime2 NULL,
        [VerifiedAt] datetime2 NULL,
        [CancelledAt] datetime2 NULL,
        [ProgressPercent] int NOT NULL,
        [CompletionNotes] nvarchar(4000) NULL,
        [VerificationNotes] nvarchar(2000) NULL,
        [RejectionReason] nvarchar(2000) NULL,
        [CancellationReason] nvarchar(2000) NULL,
        [IsOverdue] bit NOT NULL,
        [EscalationLevel] int NOT NULL,
        [LastEscalatedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_CorrectiveActions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CorrectiveActions_Escalation] CHECK ([EscalationLevel] BETWEEN 0 AND 3),
        CONSTRAINT [CK_CorrectiveActions_Progress] CHECK ([ProgressPercent] BETWEEN 0 AND 100),
        CONSTRAINT [FK_CorrectiveActions_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CorrectiveActions_RiskFindings_RiskFindingId] FOREIGN KEY ([RiskFindingId]) REFERENCES [RiskFindings] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [RiskAssessments] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RiskFindingId] uniqueidentifier NOT NULL,
        [RiskScoringConfigId] uniqueidentifier NOT NULL,
        [ScoringConfigVersion] int NOT NULL,
        [Type] int NOT NULL,
        [Likelihood] int NOT NULL,
        [Severity] int NOT NULL,
        [CalculatedScore] int NOT NULL,
        [RiskLevel] int NOT NULL,
        [Explanation] nvarchar(1500) NOT NULL,
        [Rationale] nvarchar(2000) NOT NULL,
        [EvidenceNotes] nvarchar(2000) NULL,
        [AssessedById] uniqueidentifier NOT NULL,
        [AssessedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_RiskAssessments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_RiskAssessments_Likelihood] CHECK ([Likelihood] BETWEEN 1 AND 5),
        CONSTRAINT [CK_RiskAssessments_Score] CHECK ([CalculatedScore] = [Likelihood] * [Severity]),
        CONSTRAINT [CK_RiskAssessments_Severity] CHECK ([Severity] BETWEEN 1 AND 5),
        CONSTRAINT [FK_RiskAssessments_RiskFindings_RiskFindingId] FOREIGN KEY ([RiskFindingId]) REFERENCES [RiskFindings] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RiskAssessments_RiskScoringConfigs_RiskScoringConfigId] FOREIGN KEY ([RiskScoringConfigId]) REFERENCES [RiskScoringConfigs] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [ActionComments] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [CorrectiveActionId] uniqueidentifier NOT NULL,
        [AuthorUserId] uniqueidentifier NOT NULL,
        [Body] nvarchar(2000) NOT NULL,
        [IsTechnicalNote] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ActionComments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ActionComments_CorrectiveActions_CorrectiveActionId] FOREIGN KEY ([CorrectiveActionId]) REFERENCES [CorrectiveActions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE TABLE [ActionHistory] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [CorrectiveActionId] uniqueidentifier NOT NULL,
        [FromStatus] int NULL,
        [ToStatus] int NOT NULL,
        [ChangedByUserId] uniqueidentifier NOT NULL,
        [Comment] nvarchar(2000) NULL,
        [ChangedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ActionHistory] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ActionHistory_CorrectiveActions_CorrectiveActionId] FOREIGN KEY ([CorrectiveActionId]) REFERENCES [CorrectiveActions] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ActionComments_CorrectiveActionId] ON [ActionComments] ([CorrectiveActionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ActionComments_OrganizationId_CorrectiveActionId_CreatedAt] ON [ActionComments] ([OrganizationId], [CorrectiveActionId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ActionHistory_CorrectiveActionId] ON [ActionHistory] ([CorrectiveActionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ActionHistory_OrganizationId_CorrectiveActionId_ChangedAt] ON [ActionHistory] ([OrganizationId], [CorrectiveActionId], [ChangedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUsers_OrganizationId_IsActive] ON [AspNetUsers] ([OrganizationId], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AssetMaintenanceRecords_AssetId] ON [AssetMaintenanceRecords] ([AssetId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AssetMaintenanceRecords_OrganizationId_AssetId_PerformedAt] ON [AssetMaintenanceRecords] ([OrganizationId], [AssetId], [PerformedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Assets_FacilityId] ON [Assets] ([FacilityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Assets_OrganizationId_AssetTag] ON [Assets] ([OrganizationId], [AssetTag]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Assets_OrganizationId_FacilityId_Category_Status] ON [Assets] ([OrganizationId], [FacilityId], [Category], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attachments_OrganizationId_EntityType_EntityId] ON [Attachments] ([OrganizationId], [EntityType], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityType_EntityId] ON [AuditLogs] ([EntityType], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_OrganizationId_ActionType] ON [AuditLogs] ([OrganizationId], [ActionType]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_OrganizationId_OccurredAt] ON [AuditLogs] ([OrganizationId], [OccurredAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_FacilityId] ON [CorrectiveActions] ([FacilityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CorrectiveActions_OrganizationId_ActionCode] ON [CorrectiveActions] ([OrganizationId], [ActionCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_OrganizationId_AssignedToUserId_Status] ON [CorrectiveActions] ([OrganizationId], [AssignedToUserId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_OrganizationId_FacilityId_Status_DueDate] ON [CorrectiveActions] ([OrganizationId], [FacilityId], [Status], [DueDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_OrganizationId_IsOverdue_EscalationLevel] ON [CorrectiveActions] ([OrganizationId], [IsOverdue], [EscalationLevel]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_RiskFindingId] ON [CorrectiveActions] ([RiskFindingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Facilities_OrganizationId_Code] ON [Facilities] ([OrganizationId], [Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Facilities_OrganizationId_Status_Type] ON [Facilities] ([OrganizationId], [Status], [Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FacilityManagers_OrganizationId_UserId] ON [FacilityManagers] ([OrganizationId], [UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FacilityManagers_UserId] ON [FacilityManagers] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InspectionAssets_AssetId] ON [InspectionAssets] ([AssetId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InspectionAssets_OrganizationId_AssetId] ON [InspectionAssets] ([OrganizationId], [AssetId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InspectionItems_AssetId] ON [InspectionItems] ([AssetId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InspectionItems_InspectionId] ON [InspectionItems] ([InspectionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InspectionItems_OrganizationId_InspectionId_SortOrder] ON [InspectionItems] ([OrganizationId], [InspectionId], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Inspections_FacilityId] ON [Inspections] ([FacilityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Inspections_OrganizationId_FacilityId_Status_ScheduledDate] ON [Inspections] ([OrganizationId], [FacilityId], [Status], [ScheduledDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Inspections_OrganizationId_InspectionNumber] ON [Inspections] ([OrganizationId], [InspectionNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Organizations_Code] ON [Organizations] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefreshTokens_TokenHash] ON [RefreshTokens] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_UserId_ExpiresAt] ON [RefreshTokens] ([UserId], [ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskAssessments_OrganizationId_RiskFindingId_AssessedAt] ON [RiskAssessments] ([OrganizationId], [RiskFindingId], [AssessedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskAssessments_RiskFindingId] ON [RiskAssessments] ([RiskFindingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskAssessments_RiskScoringConfigId] ON [RiskAssessments] ([RiskScoringConfigId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskFindings_AssetId] ON [RiskFindings] ([AssetId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskFindings_FacilityId] ON [RiskFindings] ([FacilityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskFindings_InspectionId] ON [RiskFindings] ([InspectionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskFindings_InspectionItemId] ON [RiskFindings] ([InspectionItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskFindings_OrganizationId_Category_IdentifiedAt] ON [RiskFindings] ([OrganizationId], [Category], [IdentifiedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskFindings_OrganizationId_FacilityId_CurrentLevel_Status] ON [RiskFindings] ([OrganizationId], [FacilityId], [CurrentLevel], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RiskFindings_OrganizationId_FindingCode] ON [RiskFindings] ([OrganizationId], [FindingCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RiskScoringConfigs_OrganizationId_IsActive] ON [RiskScoringConfigs] ([OrganizationId], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RiskScoringConfigs_OrganizationId_Version] ON [RiskScoringConfigs] ([OrganizationId], [Version]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215141127_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215141127_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215144518_AddPerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_ExpiresAt_RevokedAt] ON [RefreshTokens] ([ExpiresAt], [RevokedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215144518_AddPerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_Status_DueDate_IsOverdue] ON [CorrectiveActions] ([Status], [DueDate], [IsOverdue]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215144518_AddPerformanceIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215144518_AddPerformanceIndexes', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216083251_AddIdempotencyRecords'
)
BEGIN
    CREATE TABLE [IdempotencyRecords] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [RouteKey] nvarchar(100) NOT NULL,
        [IdempotencyKey] nvarchar(128) NOT NULL,
        [StatusCode] int NOT NULL,
        [ResponseJson] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_IdempotencyRecords] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216083251_AddIdempotencyRecords'
)
BEGIN
    CREATE INDEX [IX_IdempotencyRecords_CreatedAt] ON [IdempotencyRecords] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216083251_AddIdempotencyRecords'
)
BEGIN
    CREATE UNIQUE INDEX [IX_IdempotencyRecords_OrganizationId_UserId_RouteKey_IdempotencyKey] ON [IdempotencyRecords] ([OrganizationId], [UserId], [RouteKey], [IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216083251_AddIdempotencyRecords'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216083251_AddIdempotencyRecords', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Inspections] ADD [NextScheduledDate] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Inspections] ADD [RecurrenceIntervalDays] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Inspections] ADD [SpawnedNextInspectionId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Inspections] ADD [TemplateId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [CorrectiveActions] ADD [DependsOnActionId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE TABLE [EscalationPolicies] (
        [Id] uniqueidentifier NOT NULL,
        [Tier1MaxDays] int NOT NULL,
        [Tier2MaxDays] int NOT NULL,
        [ReminderLeadDays] int NOT NULL,
        [Notes] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_EscalationPolicies] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_EscalationPolicies_Reminder] CHECK ([ReminderLeadDays] BETWEEN 0 AND 30),
        CONSTRAINT [CK_EscalationPolicies_Tier1] CHECK ([Tier1MaxDays] BETWEEN 1 AND 180),
        CONSTRAINT [CK_EscalationPolicies_Tier2] CHECK ([Tier2MaxDays] > [Tier1MaxDays] AND [Tier2MaxDays] <= 365),
        CONSTRAINT [FK_EscalationPolicies_Organizations_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organizations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE TABLE [InspectionTemplates] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(160) NOT NULL,
        [InspectionType] int NOT NULL,
        [Description] nvarchar(600) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_InspectionTemplates] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE TABLE [NotificationPreferences] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [InspectionAssignmentsEnabled] bit NOT NULL,
        [ActionAssignmentsEnabled] bit NOT NULL,
        [EscalationAlertsEnabled] bit NOT NULL,
        [AnnouncementsEnabled] bit NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_NotificationPreferences] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NotificationPreferences_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE TABLE [Notifications] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RecipientUserId] uniqueidentifier NOT NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [Type] int NOT NULL,
        [Severity] int NOT NULL,
        [Title] nvarchar(160) NOT NULL,
        [Message] nvarchar(1000) NOT NULL,
        [LinkUrl] nvarchar(300) NULL,
        [IsRead] bit NOT NULL,
        [ReadAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Notifications_AspNetUsers_RecipientUserId] FOREIGN KEY ([RecipientUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE TABLE [InspectionTemplateItems] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [TemplateId] uniqueidentifier NOT NULL,
        [Category] int NOT NULL,
        [Prompt] nvarchar(500) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_InspectionTemplateItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InspectionTemplateItems_InspectionTemplates_TemplateId] FOREIGN KEY ([TemplateId]) REFERENCES [InspectionTemplates] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_Inspections_SpawnedNextInspectionId] ON [Inspections] ([SpawnedNextInspectionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_Inspections_TemplateId] ON [Inspections] ([TemplateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    EXEC(N'ALTER TABLE [Inspections] ADD CONSTRAINT [CK_Inspections_Recurrence] CHECK ([RecurrenceIntervalDays] IS NULL OR [RecurrenceIntervalDays] BETWEEN 7 AND 365)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_CorrectiveActions_DependsOnActionId] ON [CorrectiveActions] ([DependsOnActionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE UNIQUE INDEX [IX_EscalationPolicies_OrganizationId] ON [EscalationPolicies] ([OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_InspectionTemplateItems_OrganizationId_TemplateId_SortOrder] ON [InspectionTemplateItems] ([OrganizationId], [TemplateId], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_InspectionTemplateItems_TemplateId] ON [InspectionTemplateItems] ([TemplateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_InspectionTemplates_OrganizationId_IsActive_InspectionType] ON [InspectionTemplates] ([OrganizationId], [IsActive], [InspectionType]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InspectionTemplates_OrganizationId_Name] ON [InspectionTemplates] ([OrganizationId], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE UNIQUE INDEX [IX_NotificationPreferences_OrganizationId_UserId] ON [NotificationPreferences] ([OrganizationId], [UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_NotificationPreferences_UserId] ON [NotificationPreferences] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_Notifications_OrganizationId_RecipientUserId_IsRead_CreatedAt] ON [Notifications] ([OrganizationId], [RecipientUserId], [IsRead], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_Notifications_RecipientUserId] ON [Notifications] ([RecipientUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [CorrectiveActions] ADD CONSTRAINT [FK_CorrectiveActions_CorrectiveActions_DependsOnActionId] FOREIGN KEY ([DependsOnActionId]) REFERENCES [CorrectiveActions] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Inspections] ADD CONSTRAINT [FK_Inspections_InspectionTemplates_TemplateId] FOREIGN KEY ([TemplateId]) REFERENCES [InspectionTemplates] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Inspections] ADD CONSTRAINT [FK_Inspections_Inspections_SpawnedNextInspectionId] FOREIGN KEY ([SpawnedNextInspectionId]) REFERENCES [Inspections] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093037_AddEnterpriseFeatures'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216093037_AddEnterpriseFeatures', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217082146_AddImpairmentPermits'
)
BEGIN
    CREATE TABLE [ImpairmentPermits] (
        [Id] uniqueidentifier NOT NULL,
        [PermitCode] nvarchar(40) NOT NULL,
        [FacilityId] uniqueidentifier NOT NULL,
        [AssetId] uniqueidentifier NULL,
        [SystemAffected] nvarchar(160) NOT NULL,
        [Reason] nvarchar(1500) NOT NULL,
        [Status] int NOT NULL,
        [FireWatchAssigned] bit NOT NULL,
        [FireWatchOwner] nvarchar(120) NULL,
        [Precautions] nvarchar(2000) NOT NULL,
        [ScheduledStartAt] datetime2 NOT NULL,
        [ExpectedRestoreAt] datetime2 NOT NULL,
        [ActivatedAt] datetime2 NULL,
        [RestoredAt] datetime2 NULL,
        [RestorationNotes] nvarchar(1500) NULL,
        [CancelledAt] datetime2 NULL,
        [CancellationReason] nvarchar(1000) NULL,
        [CreatedByUserId] uniqueidentifier NOT NULL,
        [RestoredByUserId] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_ImpairmentPermits] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ImpairmentPermits_Assets_AssetId] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ImpairmentPermits_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217082146_AddImpairmentPermits'
)
BEGIN
    CREATE INDEX [IX_ImpairmentPermits_AssetId] ON [ImpairmentPermits] ([AssetId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217082146_AddImpairmentPermits'
)
BEGIN
    CREATE INDEX [IX_ImpairmentPermits_FacilityId] ON [ImpairmentPermits] ([FacilityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217082146_AddImpairmentPermits'
)
BEGIN
    CREATE INDEX [IX_ImpairmentPermits_OrganizationId_FacilityId_Status_ExpectedRestoreAt] ON [ImpairmentPermits] ([OrganizationId], [FacilityId], [Status], [ExpectedRestoreAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217082146_AddImpairmentPermits'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ImpairmentPermits_OrganizationId_PermitCode] ON [ImpairmentPermits] ([OrganizationId], [PermitCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217082146_AddImpairmentPermits'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217082146_AddImpairmentPermits', N'10.0.16');
END;

COMMIT;
GO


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


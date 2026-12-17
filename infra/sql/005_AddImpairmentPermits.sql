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


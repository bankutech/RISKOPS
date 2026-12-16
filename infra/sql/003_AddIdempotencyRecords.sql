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


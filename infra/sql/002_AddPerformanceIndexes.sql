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


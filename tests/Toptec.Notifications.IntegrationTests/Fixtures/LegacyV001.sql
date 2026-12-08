IF OBJECT_ID(N'[notifications].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'notifications') IS NULL EXEC(N'CREATE SCHEMA [notifications];');
    CREATE TABLE [notifications].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    IF SCHEMA_ID(N'notifications') IS NULL EXEC(N'CREATE SCHEMA [notifications];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    CREATE TABLE [notifications].[OutboxMessages] (
        [Id] uniqueidentifier NOT NULL,
        [SourceSystem] nvarchar(128) NOT NULL,
        [Channel] tinyint NOT NULL,
        [Recipient] nvarchar(512) NULL,
        [Payload] nvarchar(max) NOT NULL,
        [PayloadVersion] int NOT NULL,
        [PayloadHash] char(64) NOT NULL,
        [IdempotencyKey] nvarchar(256) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [CorrelationId] nvarchar(128) NULL,
        [Status] tinyint NOT NULL DEFAULT CAST(1 AS tinyint),
        [AttemptCount] int NOT NULL DEFAULT 0,
        [NextAttemptAt] datetimeoffset(7) NULL,
        [LockedUntil] datetimeoffset(7) NULL,
        [LockToken] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset(7) NOT NULL,
        [UpdatedAt] datetimeoffset(7) NOT NULL,
        [SentAt] datetimeoffset(7) NULL,
        [LastErrorCode] nvarchar(128) NULL,
        [LastError] nvarchar(2048) NULL,
        [ProviderMessageId] nvarchar(256) NULL,
        CONSTRAINT [PK_OutboxMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_OutboxMessages_AttemptCount] CHECK ([AttemptCount] >= 0),
        CONSTRAINT [CK_OutboxMessages_Channel] CHECK ([Channel] BETWEEN 1 AND 4),
        CONSTRAINT [CK_OutboxMessages_Lease] CHECK (([Status] = 2 AND [LockToken] IS NOT NULL AND [LockedUntil] IS NOT NULL) OR ([Status] <> 2 AND [LockToken] IS NULL AND [LockedUntil] IS NULL)),
        CONSTRAINT [CK_OutboxMessages_PayloadVersion] CHECK ([PayloadVersion] > 0),
        CONSTRAINT [CK_OutboxMessages_RetrySchedule] CHECK (([Status] = 3 AND [NextAttemptAt] IS NOT NULL) OR ([Status] <> 3 AND [NextAttemptAt] IS NULL)),
        CONSTRAINT [CK_OutboxMessages_Status] CHECK ([Status] BETWEEN 1 AND 5)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    CREATE TABLE [notifications].[SchemaVersions] (
        [Component] nvarchar(128) NOT NULL,
        [Version] int NOT NULL,
        [UpdatedAt] datetimeoffset(7) NOT NULL,
        CONSTRAINT [PK_SchemaVersions] PRIMARY KEY ([Component])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    INSERT INTO [notifications].[SchemaVersions]
        ([Component], [Version], [UpdatedAt])
    VALUES
        (N'Toptec.Notifications', 1, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'));
END;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    CREATE INDEX [IX_OutboxMessages_Claim] ON [notifications].[OutboxMessages] ([Status], [NextAttemptAt], [LockedUntil], [CreatedAt], [Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    CREATE UNIQUE INDEX [UX_OutboxMessages_Idempotency] ON [notifications].[OutboxMessages] ([SourceSystem], [Channel], [IdempotencyKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [notifications].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208102154_InitialOutbox'
)
BEGIN
    INSERT INTO [notifications].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261208102154_InitialOutbox', N'8.0.34');
END;
GO

COMMIT;
GO

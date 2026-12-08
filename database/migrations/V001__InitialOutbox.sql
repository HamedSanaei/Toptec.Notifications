-- V001: Initial notification schema (SQL Server).
-- Run externally against the intended database with DDL permissions.
-- Transactional, repeatable, and compatible with the original version-1 schema.
-- Never run inside an existing transaction. No runtime migrations are performed.
-- RAISERROR intentionally does not honor XACT_ABORT. Reject unsafe session
-- settings before changing them, without rolling back the caller's transaction.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Run notification migrations outside an existing transaction with IMPLICIT_TRANSACTIONS OFF.', 16, 1);
    RETURN;
END;
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @MigrationLock int;
    EXEC @MigrationLock = sys.sp_getapplock
        @Resource = N'Toptec.Notifications.SchemaMigration',
        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 60000;
    IF @MigrationLock < 0
        THROW 51011, 'Could not acquire the notification migration lock.', 1;

    IF OBJECT_ID(N'notifications.OutboxMessages', N'U') IS NULL
        AND OBJECT_ID(N'notifications.SchemaVersions', N'U') IS NULL
    BEGIN
        -- A legacy history table alone is not proof of an installed schema.
        IF OBJECT_ID(N'notifications.__EFMigrationsHistory', N'U') IS NOT NULL
            THROW 51012, 'Legacy history exists without the notification tables; inspect the database.', 1;
        IF SCHEMA_ID(N'notifications') IS NULL EXEC(N'CREATE SCHEMA [notifications];');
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
        CREATE TABLE [notifications].[SchemaVersions] (
            [Component] nvarchar(128) NOT NULL,
            [Version] int NOT NULL,
            [UpdatedAt] datetimeoffset(7) NOT NULL,
            CONSTRAINT [PK_SchemaVersions] PRIMARY KEY ([Component])
        );
        CREATE INDEX [IX_OutboxMessages_Claim] ON [notifications].[OutboxMessages] ([Status], [NextAttemptAt], [LockedUntil], [CreatedAt], [Id]);
        CREATE UNIQUE INDEX [UX_OutboxMessages_Idempotency] ON [notifications].[OutboxMessages] ([SourceSystem], [Channel], [IdempotencyKey]);
        INSERT INTO [notifications].[SchemaVersions] ([Component], [Version], [UpdatedAt])
        VALUES (N'Toptec.Notifications', 1, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'));
    END
    ELSE
    BEGIN
        -- Never recreate partial schemas, overwrite version markers, or delete legacy history.
        IF OBJECT_ID(N'notifications.OutboxMessages', N'U') IS NULL
            OR OBJECT_ID(N'notifications.SchemaVersions', N'U') IS NULL
            THROW 51013, 'Partial notification schema; inspect and repair before migrating.', 1;
        IF NOT EXISTS (SELECT 1 FROM [notifications].[SchemaVersions]
                       WHERE [Component] = N'Toptec.Notifications' AND [Version] = 1)
            THROW 51014, 'Unsupported or missing notification schema version.', 1;
    END;

    -- Validate required schema contract before accepting existing version 1.
    DECLARE @Outbox int = OBJECT_ID(N'notifications.OutboxMessages', N'U');
    DECLARE @Versions int = OBJECT_ID(N'notifications.SchemaVersions', N'U');
    IF EXISTS (
        SELECT 1 FROM (VALUES
            (@Outbox,N'Id',N'uniqueidentifier',16,0,0),
            (@Outbox,N'SourceSystem',N'nvarchar',256,0,0),
            (@Outbox,N'Channel',N'tinyint',1,0,0),
            (@Outbox,N'Recipient',N'nvarchar',1024,1,0),
            (@Outbox,N'Payload',N'nvarchar',-1,0,0),
            (@Outbox,N'PayloadVersion',N'int',4,0,0),
            (@Outbox,N'PayloadHash',N'char',64,0,0),
            (@Outbox,N'IdempotencyKey',N'nvarchar',512,0,0),
            (@Outbox,N'CorrelationId',N'nvarchar',256,1,0),
            (@Outbox,N'Status',N'tinyint',1,0,0),
            (@Outbox,N'AttemptCount',N'int',4,0,0),
            (@Outbox,N'NextAttemptAt',N'datetimeoffset',10,1,7),
            (@Outbox,N'LockedUntil',N'datetimeoffset',10,1,7),
            (@Outbox,N'LockToken',N'uniqueidentifier',16,1,0),
            (@Outbox,N'CreatedAt',N'datetimeoffset',10,0,7),
            (@Outbox,N'UpdatedAt',N'datetimeoffset',10,0,7),
            (@Outbox,N'SentAt',N'datetimeoffset',10,1,7),
            (@Outbox,N'LastErrorCode',N'nvarchar',256,1,0),
            (@Outbox,N'LastError',N'nvarchar',4096,1,0),
            (@Outbox,N'ProviderMessageId',N'nvarchar',512,1,0),
            (@Versions,N'Component',N'nvarchar',256,0,0),
            (@Versions,N'Version',N'int',4,0,0),
            (@Versions,N'UpdatedAt',N'datetimeoffset',10,0,7)
        ) AS expected([ObjectId],[Name],[Type],[Length],[Nullable],[Scale])
        LEFT JOIN sys.columns AS c ON c.object_id = expected.ObjectId AND c.name = expected.Name
        WHERE c.column_id IS NULL OR TYPE_NAME(c.system_type_id) <> expected.Type
            OR c.max_length <> expected.Length OR c.is_nullable <> expected.Nullable
            OR c.is_computed = 1 OR c.is_identity = 1
            OR (expected.Type = N'datetimeoffset' AND c.scale <> expected.Scale)
    ) THROW 51015, 'Notification schema columns do not match version 1.', 1;

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = @Outbox
        AND name = N'IdempotencyKey' AND collation_name = N'Latin1_General_100_BIN2')
        THROW 51016, 'Notification idempotency collation does not match version 1.', 1;

    IF EXISTS (
        SELECT 1 FROM (VALUES
            (@Outbox,N'PK_OutboxMessages',1,1,N'Id'),
            (@Versions,N'PK_SchemaVersions',1,1,N'Component'),
            (@Outbox,N'UX_OutboxMessages_Idempotency',1,0,N'SourceSystem,Channel,IdempotencyKey'),
            (@Outbox,N'IX_OutboxMessages_Claim',0,0,N'Status,NextAttemptAt,LockedUntil,CreatedAt,Id')
        ) AS expected([ObjectId],[Name],[IsUnique],[IsPrimaryKey],[Keys])
        LEFT JOIN sys.indexes AS i ON i.object_id = expected.ObjectId AND i.name = expected.Name
        OUTER APPLY (
            SELECT STRING_AGG(CONVERT(nvarchar(max), c.name), N',')
                   WITHIN GROUP (ORDER BY ic.key_ordinal) AS [Keys]
            FROM sys.index_columns AS ic
            JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
        ) AS actual
        WHERE i.index_id IS NULL OR i.is_unique <> expected.IsUnique OR i.is_disabled = 1
            OR i.has_filter = 1 OR i.ignore_dup_key = 1 OR i.is_hypothetical = 1
            OR i.is_primary_key <> expected.IsPrimaryKey OR ISNULL(actual.[Keys], N'') <> expected.[Keys]
    ) THROW 51017, 'Notification schema indexes do not match version 1.', 1;

    IF EXISTS (
        SELECT 1 FROM (VALUES
            (N'CK_OutboxMessages_AttemptCount'),(N'CK_OutboxMessages_Channel'),
            (N'CK_OutboxMessages_Lease'),(N'CK_OutboxMessages_PayloadVersion'),
            (N'CK_OutboxMessages_RetrySchedule'),(N'CK_OutboxMessages_Status')
        ) AS expected([Name])
        LEFT JOIN sys.check_constraints AS c ON c.parent_object_id = @Outbox AND c.name = expected.Name
        WHERE c.object_id IS NULL OR c.is_disabled = 1 OR c.is_not_trusted = 1
    ) THROW 51018, 'Required notification check constraints are missing or disabled.', 1;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

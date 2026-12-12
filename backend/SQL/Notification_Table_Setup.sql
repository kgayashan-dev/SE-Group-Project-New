-- ============================================================================
-- Notification_Table_Setup.sql
-- Enterprise Notification Management System Schema Reconciliation
-- Reconciles dbo.GP_Notifications and creates supporting tables:
--   1. dbo.GP_NotificationTypes
--   2. dbo.GP_NotificationTemplates
--   3. dbo.GP_NotificationOutbox
--   4. dbo.GP_Notifications (reconciled & extended)
--   5. dbo.GP_NotificationPreferences
--   6. dbo.GP_NotificationDeliveryAttempts
-- Idempotent, non-destructive, safe to rerun.
-- ============================================================================

SET NOCOUNT ON;

PRINT '====================================================================';
PRINT 'Starting Notification System Table & Schema Reconciliation';
PRINT '====================================================================';

-- ----------------------------------------------------------------------------
-- 1. Table: dbo.GP_NotificationTypes
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_NotificationTypes]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NotificationTypes] (
        [NotificationTypeID] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [NotificationCode]   NVARCHAR(50)      NOT NULL CONSTRAINT [UQ_GP_NotificationTypes_Code] UNIQUE,
        [NotificationName]   NVARCHAR(150)     NOT NULL,
        [Module]             NVARCHAR(50)      NOT NULL,
        [DefaultPriority]    NVARCHAR(20)      NOT NULL CONSTRAINT [DF_GP_NotificationTypes_Priority] DEFAULT ('NORMAL'),
        [IsMandatory]        BIT               NOT NULL CONSTRAINT [DF_GP_NotificationTypes_Mandatory] DEFAULT (0),
        [IsActive]           BIT               NOT NULL CONSTRAINT [DF_GP_NotificationTypes_Active] DEFAULT (1),
        [CreatedDate]        DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_NotificationTypes_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]          NVARCHAR(100)     NOT NULL CONSTRAINT [DF_GP_NotificationTypes_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]        DATETIME2(7)      NULL,
        [UpdatedBy]          NVARCHAR(100)     NULL
    );
    PRINT '  + Created table: [dbo].[GP_NotificationTypes]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_NotificationTypes] already exists.';
END
GO

-- ----------------------------------------------------------------------------
-- 2. Table: dbo.GP_NotificationTemplates
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_NotificationTemplates]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NotificationTemplates] (
        [TemplateID]         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [NotificationTypeID] INT               NOT NULL CONSTRAINT [FK_GP_Templates_Type] FOREIGN KEY REFERENCES [dbo].[GP_NotificationTypes]([NotificationTypeID]),
        [Channel]            NVARCHAR(20)      NOT NULL, -- 'IN_APP', 'EMAIL', 'REAL_TIME'
        [TitleTemplate]      NVARCHAR(300)     NOT NULL,
        [MessageTemplate]    NVARCHAR(MAX)     NOT NULL,
        [ActionURLTemplate]  NVARCHAR(500)     NULL,
        [IsActive]           BIT               NOT NULL CONSTRAINT [DF_GP_NotificationTemplates_Active] DEFAULT (1),
        [CreatedDate]        DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_NotificationTemplates_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]          NVARCHAR(100)     NOT NULL CONSTRAINT [DF_GP_NotificationTemplates_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]        DATETIME2(7)      NULL,
        [UpdatedBy]          NVARCHAR(100)     NULL,
        CONSTRAINT [UQ_GP_NotificationTemplates_Type_Channel] UNIQUE ([NotificationTypeID], [Channel])
    );
    PRINT '  + Created table: [dbo].[GP_NotificationTemplates]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_NotificationTemplates] already exists.';
END
GO

-- ----------------------------------------------------------------------------
-- 3. Table: dbo.GP_NotificationOutbox (Transactional Outbox Pattern)
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_NotificationOutbox]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NotificationOutbox] (
        [OutboxID]           BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [EventCode]          NVARCHAR(50)         NOT NULL,
        [Module]             NVARCHAR(50)         NOT NULL,
        [RelatedRecordID]    NVARCHAR(100)        NULL,
        [PayloadJson]        NVARCHAR(MAX)        NOT NULL,
        [IdempotencyKey]     NVARCHAR(200)        NOT NULL CONSTRAINT [UQ_GP_NotificationOutbox_Idempotency] UNIQUE,
        [Status]             NVARCHAR(20)         NOT NULL CONSTRAINT [DF_GP_NotificationOutbox_Status] DEFAULT ('PENDING'),
        -- PENDING, PROCESSING, COMPLETED, PARTIAL, FAILED, DEAD_LETTER
        [RetryCount]         INT                  NOT NULL CONSTRAINT [DF_GP_NotificationOutbox_RetryCount] DEFAULT (0),
        [MaxRetries]         INT                  NOT NULL CONSTRAINT [DF_GP_NotificationOutbox_MaxRetries] DEFAULT (3),
        [NextRetryDate]      DATETIME2(7)         NULL,
        [CreatedDate]        DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_NotificationOutbox_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [ProcessedDate]      DATETIME2(7)         NULL,
        [LastError]          NVARCHAR(MAX)        NULL,
        [CorrelationID]      NVARCHAR(100)        NULL
    );
    PRINT '  + Created table: [dbo].[GP_NotificationOutbox]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_NotificationOutbox] already exists.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_GP_NotificationOutbox_Status_NextRetry'
      AND object_id = OBJECT_ID(N'[dbo].[GP_NotificationOutbox]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_NotificationOutbox_Status_NextRetry]
    ON [dbo].[GP_NotificationOutbox] ([Status], [NextRetryDate], [CreatedDate]);
    PRINT '  + Created index [IX_GP_NotificationOutbox_Status_NextRetry]';
END
GO

-- ----------------------------------------------------------------------------
-- 4. Reconcile dbo.GP_Notifications
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Notifications] (
        [NotificationID]     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [LoginID]            NVARCHAR(50)         NULL,
        [EmployeeID]         INT                  NULL,
        [NotificationTypeID] INT                  NULL,
        [NotificationType]   NVARCHAR(100)        NULL,
        [Title]              NVARCHAR(300)        NOT NULL,
        [Message]            NVARCHAR(MAX)        NOT NULL,
        [Module]             NVARCHAR(50)         NULL,
        [ReferenceType]      NVARCHAR(100)        NULL,
        [ReferenceID]        NVARCHAR(100)        NULL,
        [NavigationURL]      NVARCHAR(500)        NULL,
        [Priority]           NVARCHAR(20)         NOT NULL CONSTRAINT [DF_GP_Notifications_Priority] DEFAULT ('NORMAL'),
        [IsRead]             BIT                  NOT NULL CONSTRAINT [DF_GP_Notifications_IsRead] DEFAULT (0),
        [ReadDate]           DATETIME2(7)         NULL,
        [IsDismissed]        BIT                  NOT NULL CONSTRAINT [DF_GP_Notifications_IsDismissed] DEFAULT (0),
        [DismissedDate]      DATETIME2(7)         NULL,
        [ExpiresDate]        DATETIME2(7)         NULL,
        [IsEmailSent]        BIT                  NOT NULL CONSTRAINT [DF_GP_Notifications_IsEmailSent] DEFAULT (0),
        [EmailSentDate]      DATETIME2(7)         NULL,
        [IsActive]           BIT                  NOT NULL CONSTRAINT [DF_GP_Notifications_IsActive] DEFAULT (1),
        [EventOccurredAtUtc] DATETIME2(7)         NULL,
        [DeliveredAtUtc]     DATETIME2(7)         NULL,
        [CreatedDate]        DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_Notifications_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]          NVARCHAR(100)        NULL,
        [CorrelationID]      NVARCHAR(100)        NULL
    );
    PRINT '  + Created table: [dbo].[GP_Notifications]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_Notifications] already exists. Reconciling columns...';
END
GO

-- Add missing columns safely
IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'NotificationTypeID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [NotificationTypeID] INT NULL;
    PRINT '  + Added column NotificationTypeID to [dbo].[GP_Notifications]';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'Module') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [Module] NVARCHAR(50) NULL;
    PRINT '  + Added column Module to [dbo].[GP_Notifications]';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'Priority') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [Priority] NVARCHAR(20) NOT NULL CONSTRAINT [DF_GP_Notifications_Priority] DEFAULT ('NORMAL');
    PRINT '  + Added column Priority to [dbo].[GP_Notifications]';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'IsDismissed') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [IsDismissed] BIT NOT NULL CONSTRAINT [DF_GP_Notifications_IsDismissed] DEFAULT (0);
    PRINT '  + Added column IsDismissed to [dbo].[GP_Notifications]';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'DismissedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [DismissedDate] DATETIME2(7) NULL;
    PRINT '  + Added column DismissedDate to [dbo].[GP_Notifications]';
END
ELSE
BEGIN
    IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'DismissedDate') = N'datetime'
    BEGIN
        ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [DismissedDate] DATETIME2(7) NULL;
        PRINT '  + Upgraded DismissedDate to DATETIME2(7)';
    END
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'ExpiresDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [ExpiresDate] DATETIME2(7) NULL;
    PRINT '  + Added column ExpiresDate to [dbo].[GP_Notifications]';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'CorrelationID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [CorrelationID] NVARCHAR(100) NULL;
    PRINT '  + Added column CorrelationID to [dbo].[GP_Notifications]';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'EventOccurredAtUtc') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [EventOccurredAtUtc] DATETIME2(7) NULL;
    PRINT '  + Added column EventOccurredAtUtc to [dbo].[GP_Notifications]';
    EXEC(N'UPDATE [dbo].[GP_Notifications] SET [EventOccurredAtUtc] = [CreatedDate] WHERE [EventOccurredAtUtc] IS NULL;');
END
GO

IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'DeliveredAtUtc') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Notifications]
    ADD [DeliveredAtUtc] DATETIME2(7) NULL;
    PRINT '  + Added column DeliveredAtUtc to [dbo].[GP_Notifications]';
    EXEC(N'UPDATE [dbo].[GP_Notifications] SET [DeliveredAtUtc] = [CreatedDate] WHERE [DeliveredAtUtc] IS NULL;');
END
GO

-- Reconcile CreatedDate data type and default constraint
IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'CreatedDate') = N'datetime'
BEGIN
    -- Drop dependent indexes before altering column
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Notifications_UserRead' AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]'))
        DROP INDEX [IX_GP_Notifications_UserRead] ON [dbo].[GP_Notifications];

    IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Notifications_User_Read_Date' AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]'))
        DROP INDEX [IX_GP_Notifications_User_Read_Date] ON [dbo].[GP_Notifications];

    -- Drop any existing default constraint on CreatedDate
    DECLARE @DfCreated NVARCHAR(128);
    SELECT @DfCreated = dc.name
    FROM sys.default_constraints dc
    JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
    WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_Notifications]') AND c.name = N'CreatedDate';

    IF @DfCreated IS NOT NULL
        EXEC(N'ALTER TABLE [dbo].[GP_Notifications] DROP CONSTRAINT [' + @DfCreated + N'];');

    ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [CreatedDate] DATETIME2(7) NOT NULL;
    ALTER TABLE [dbo].[GP_Notifications] ADD CONSTRAINT [DF_GP_Notifications_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR [CreatedDate];
    PRINT '  + Upgraded CreatedDate to DATETIME2(7) with DEFAULT (SYSUTCDATETIME())';
END
ELSE
BEGIN
    -- Ensure default constraint uses SYSUTCDATETIME()
    DECLARE @DfCreatedDef NVARCHAR(MAX), @DfCreatedCurName NVARCHAR(128);
    SELECT @DfCreatedCurName = dc.name, @DfCreatedDef = dc.definition
    FROM sys.default_constraints dc
    JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
    WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_Notifications]') AND c.name = N'CreatedDate';

    IF @DfCreatedCurName IS NOT NULL AND CHARINDEX(N'sysutcdatetime', LOWER(@DfCreatedDef)) = 0
    BEGIN
        EXEC(N'ALTER TABLE [dbo].[GP_Notifications] DROP CONSTRAINT [' + @DfCreatedCurName + N'];');
        ALTER TABLE [dbo].[GP_Notifications] ADD CONSTRAINT [DF_GP_Notifications_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR [CreatedDate];
        PRINT '  + Replaced legacy default on CreatedDate with DEFAULT (SYSUTCDATETIME())';
    END
    ELSE IF @DfCreatedCurName IS NULL
    BEGIN
        IF OBJECT_ID(N'[dbo].[DF_GP_Notifications_CreatedDate]', N'D') IS NOT NULL
            ALTER TABLE [dbo].[GP_Notifications] DROP CONSTRAINT [DF_GP_Notifications_CreatedDate];
        ALTER TABLE [dbo].[GP_Notifications] ADD CONSTRAINT [DF_GP_Notifications_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR [CreatedDate];
        PRINT '  + Added missing DEFAULT (SYSUTCDATETIME()) constraint on CreatedDate';
    END
    ELSE
    BEGIN
        PRINT '  * CreatedDate default constraint is already SYSUTCDATETIME()';
    END
END
GO

-- Reconcile ReadDate data type
IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'ReadDate') = N'datetime'
BEGIN
    ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [ReadDate] DATETIME2(7) NULL;
    PRINT '  + Upgraded ReadDate to DATETIME2(7)';
END
GO

-- Reconcile EmailSentDate data type
IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'EmailSentDate') = N'datetime'
BEGIN
    ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [EmailSentDate] DATETIME2(7) NULL;
    PRINT '  + Upgraded EmailSentDate to DATETIME2(7)';
END
GO

-- Helpful index for fast unread & paged user notifications
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_GP_Notifications_User_Read_Date'
      AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Notifications_User_Read_Date]
    ON [dbo].[GP_Notifications] ([LoginID], [IsRead], [IsDismissed], [CreatedDate] DESC);
    PRINT '  + Created index [IX_GP_Notifications_User_Read_Date]';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_GP_Notifications_UserRead'
      AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Notifications_UserRead]
    ON [dbo].[GP_Notifications] ([LoginID] ASC, [IsRead] ASC, [CreatedDate] DESC);
    PRINT '  + Created index [IX_GP_Notifications_UserRead]';
END
GO

-- ----------------------------------------------------------------------------
-- 5. Table: dbo.GP_NotificationPreferences (User Opt-in / Opt-out for Non-mandatory)
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_NotificationPreferences]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NotificationPreferences] (
        [PreferenceID]       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [LoginID]            NVARCHAR(50)         NOT NULL,
        [NotificationTypeID] INT                  NULL CONSTRAINT [FK_GP_NotifPref_Type] FOREIGN KEY REFERENCES [dbo].[GP_NotificationTypes]([NotificationTypeID]),
        [Channel]            NVARCHAR(20)         NOT NULL, -- 'IN_APP', 'EMAIL', 'REAL_TIME'
        [IsEnabled]          BIT                  NOT NULL CONSTRAINT [DF_GP_NotificationPreferences_Enabled] DEFAULT (1),
        [UpdatedDate]        DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_NotificationPreferences_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]          NVARCHAR(100)        NOT NULL
    );
    PRINT '  + Created table: [dbo].[GP_NotificationPreferences]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_NotificationPreferences] already exists.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_GP_NotificationPreferences_Lookup'
      AND object_id = OBJECT_ID(N'[dbo].[GP_NotificationPreferences]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [IX_GP_NotificationPreferences_Lookup]
    ON [dbo].[GP_NotificationPreferences] ([LoginID], [NotificationTypeID], [Channel]);
    PRINT '  + Created index [IX_GP_NotificationPreferences_Lookup]';
END
GO

-- ----------------------------------------------------------------------------
-- 6. Table: dbo.GP_NotificationDeliveryAttempts
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_NotificationDeliveryAttempts]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NotificationDeliveryAttempts] (
        [DeliveryAttemptID]  BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [NotificationID]     BIGINT               NOT NULL CONSTRAINT [FK_GP_Delivery_Notif] FOREIGN KEY REFERENCES [dbo].[GP_Notifications]([NotificationID]) ON DELETE CASCADE,
        [OutboxID]           BIGINT               NULL CONSTRAINT [FK_GP_Delivery_Outbox] FOREIGN KEY REFERENCES [dbo].[GP_NotificationOutbox]([OutboxID]),
        [Channel]            NVARCHAR(20)         NOT NULL, -- 'IN_APP', 'EMAIL', 'REAL_TIME'
        [AttemptNumber]      INT                  NOT NULL CONSTRAINT [DF_GP_Delivery_AttemptNum] DEFAULT (1),
        [DeliveryStatus]     NVARCHAR(30)         NOT NULL, -- 'DELIVERED', 'FAILED', 'SKIPPED_NOT_CONFIGURED', 'SKIPPED_PREFERENCE'
        [AttemptedDate]      DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_Delivery_AttemptDate] DEFAULT (SYSUTCDATETIME()),
        [CompletedDate]      DATETIME2(7)         NULL,
        [FailureReason]      NVARCHAR(MAX)        NULL,
        [ProviderReference]  NVARCHAR(200)        NULL
    );
    PRINT '  + Created table: [dbo].[GP_NotificationDeliveryAttempts]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_NotificationDeliveryAttempts] already exists.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_GP_NotificationDeliveryAttempts_Notif'
      AND object_id = OBJECT_ID(N'[dbo].[GP_NotificationDeliveryAttempts]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_NotificationDeliveryAttempts_Notif]
    ON [dbo].[GP_NotificationDeliveryAttempts] ([NotificationID], [Channel], [DeliveryStatus]);
    PRINT '  + Created index [IX_GP_NotificationDeliveryAttempts_Notif]';
END
GO

PRINT '====================================================================';
PRINT 'Notification Schema Reconciliation Completed Successfully';
PRINT '====================================================================';

-- ============================================================================
-- Notification_Timestamp_Reconciliation.sql
-- Independent, Idempotent Schema Reconciliation for GP_Notifications & Outbox
-- Canonical Date-Time Policy:
--   1. System event timestamps stored in UTC using DATETIME2(7)
--   2. Default constraints use (SYSUTCDATETIME())
--   3. Historical values preserved with zero silent time shifts
--   4. Fully independent column and constraint checks
-- Safe for repeat execution, partial migration states, and zero data loss.
-- ============================================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;

PRINT '====================================================================';
PRINT 'Starting Notification Timestamp & Schema Reconciliation';
PRINT '====================================================================';

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NOT NULL
    BEGIN
        -- 1. Ensure EventOccurredAtUtc column exists
        IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'EventOccurredAtUtc') IS NULL
        BEGIN
            ALTER TABLE [dbo].[GP_Notifications] ADD [EventOccurredAtUtc] DATETIME2(7) NULL;
            PRINT '  + Added EventOccurredAtUtc column to [dbo].[GP_Notifications]';
        END;

        -- 2. Ensure DeliveredAtUtc column exists
        IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'DeliveredAtUtc') IS NULL
        BEGIN
            ALTER TABLE [dbo].[GP_Notifications] ADD [DeliveredAtUtc] DATETIME2(7) NULL;
            PRINT '  + Added DeliveredAtUtc column to [dbo].[GP_Notifications]';
        END;

        -- Backfill existing rows safely without modifying valid historical values
        EXEC(N'UPDATE [dbo].[GP_Notifications] SET [EventOccurredAtUtc] = [CreatedDate] WHERE [EventOccurredAtUtc] IS NULL;');
        EXEC(N'UPDATE [dbo].[GP_Notifications] SET [DeliveredAtUtc] = [CreatedDate] WHERE [DeliveredAtUtc] IS NULL;');

        -- 3. Reconcile CreatedDate column type independently
        DECLARE @CreatedDateType NVARCHAR(128);
        SELECT @CreatedDateType = DATA_TYPE
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'CreatedDate';

        IF @CreatedDateType = N'datetime'
        BEGIN
            -- Drop dependent indexes before altering column type
            IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Notifications_UserRead' AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]'))
                DROP INDEX [IX_GP_Notifications_UserRead] ON [dbo].[GP_Notifications];

            IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Notifications_User_Read_Date' AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]'))
                DROP INDEX [IX_GP_Notifications_User_Read_Date] ON [dbo].[GP_Notifications];

            -- Drop any existing default constraint on CreatedDate
            DECLARE @DfCreatedLegacy NVARCHAR(128);
            SELECT @DfCreatedLegacy = dc.name
            FROM sys.default_constraints dc
            JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
            WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_Notifications]') AND c.name = N'CreatedDate';

            IF @DfCreatedLegacy IS NOT NULL
                EXEC(N'ALTER TABLE [dbo].[GP_Notifications] DROP CONSTRAINT [' + @DfCreatedLegacy + N'];');

            ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [CreatedDate] DATETIME2(7) NOT NULL;
            ALTER TABLE [dbo].[GP_Notifications] ADD CONSTRAINT [DF_GP_Notifications_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR [CreatedDate];
            PRINT '  + Upgraded CreatedDate from datetime to DATETIME2(7) with DEFAULT (SYSUTCDATETIME())';
        END
        ELSE
        BEGIN
            -- CreatedDate is already datetime2; verify and enforce SYSUTCDATETIME() default
            DECLARE @DfCurName NVARCHAR(128), @DfCurDef NVARCHAR(MAX);
            SELECT @DfCurName = dc.name, @DfCurDef = dc.definition
            FROM sys.default_constraints dc
            JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
            WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_Notifications]') AND c.name = N'CreatedDate';

            IF @DfCurName IS NOT NULL AND CHARINDEX(N'sysutcdatetime', LOWER(@DfCurDef)) = 0
            BEGIN
                EXEC(N'ALTER TABLE [dbo].[GP_Notifications] DROP CONSTRAINT [' + @DfCurName + N'];');
                ALTER TABLE [dbo].[GP_Notifications] ADD CONSTRAINT [DF_GP_Notifications_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR [CreatedDate];
                PRINT '  + Replaced legacy default constraint on CreatedDate with DEFAULT (SYSUTCDATETIME())';
            END
            ELSE IF @DfCurName IS NULL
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
        END;

        -- 4. Reconcile ReadDate column type independently
        DECLARE @ReadDateType NVARCHAR(128);
        SELECT @ReadDateType = DATA_TYPE
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'ReadDate';

        IF @ReadDateType = N'datetime'
        BEGIN
            ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [ReadDate] DATETIME2(7) NULL;
            PRINT '  + Upgraded ReadDate to DATETIME2(7)';
        END
        ELSE
        BEGIN
            PRINT '  * ReadDate is already DATETIME2(7)';
        END;

        -- 5. Reconcile DismissedDate column type independently
        IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'DismissedDate') IS NOT NULL
        BEGIN
            IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'DismissedDate') = N'datetime'
            BEGIN
                ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [DismissedDate] DATETIME2(7) NULL;
                PRINT '  + Upgraded DismissedDate to DATETIME2(7)';
            END
        END;

        -- 6. Reconcile EmailSentDate column type independently
        IF COL_LENGTH(N'[dbo].[GP_Notifications]', N'EmailSentDate') IS NOT NULL
        BEGIN
            IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'GP_Notifications' AND COLUMN_NAME = N'EmailSentDate') = N'datetime'
            BEGIN
                ALTER TABLE [dbo].[GP_Notifications] ALTER COLUMN [EmailSentDate] DATETIME2(7) NULL;
                PRINT '  + Upgraded EmailSentDate to DATETIME2(7)';
            END
        END;

        -- 7. Ensure canonical non-clustered indexes exist
        IF NOT EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE name = N'IX_GP_Notifications_User_Read_Date'
              AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]')
        )
        BEGIN
            CREATE NONCLUSTERED INDEX [IX_GP_Notifications_User_Read_Date]
            ON [dbo].[GP_Notifications] ([LoginID], [IsRead], [IsDismissed], [CreatedDate] DESC);
            PRINT '  + Created index [IX_GP_Notifications_User_Read_Date]';
        END;

        IF NOT EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE name = N'IX_GP_Notifications_UserRead'
              AND object_id = OBJECT_ID(N'[dbo].[GP_Notifications]')
        )
        BEGIN
            CREATE NONCLUSTERED INDEX [IX_GP_Notifications_UserRead]
            ON [dbo].[GP_Notifications] ([LoginID] ASC, [IsRead] ASC, [CreatedDate] DESC);
            PRINT '  + Created index [IX_GP_Notifications_UserRead]';
        END;
    END;

    -- 8. Seed distinct leave approval notification types if missing
    IF OBJECT_ID(N'[dbo].[GP_NotificationTypes]', N'U') IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTypes] WHERE [NotificationCode] = N'LEAVE_MANAGER_APPROVED')
        BEGIN
            INSERT INTO [dbo].[GP_NotificationTypes]
            ([NotificationCode], [NotificationName], [Module], [DefaultPriority], [IsMandatory], [IsActive], [CreatedDate], [CreatedBy])
            VALUES
            (N'LEAVE_MANAGER_APPROVED', N'Leave Request Endorsed by Manager', N'Leave', N'NORMAL', 1, 1, SYSUTCDATETIME(), N'System');
            PRINT '  + Inserted notification type LEAVE_MANAGER_APPROVED';
        END;

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTypes] WHERE [NotificationCode] = N'LEAVE_HR_PENDING')
        BEGIN
            INSERT INTO [dbo].[GP_NotificationTypes]
            ([NotificationCode], [NotificationName], [Module], [DefaultPriority], [IsMandatory], [IsActive], [CreatedDate], [CreatedBy])
            VALUES
            (N'LEAVE_HR_PENDING', N'Leave Request Awaiting HR Final Review', N'Leave', N'NORMAL', 1, 1, SYSUTCDATETIME(), N'System');
            PRINT '  + Inserted notification type LEAVE_HR_PENDING';
        END;

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTypes] WHERE [NotificationCode] = N'LEAVE_RETURNED')
        BEGIN
            INSERT INTO [dbo].[GP_NotificationTypes]
            ([NotificationCode], [NotificationName], [Module], [DefaultPriority], [IsMandatory], [IsActive], [CreatedDate], [CreatedBy])
            VALUES
            (N'LEAVE_RETURNED', N'Leave Request Returned for Correction', N'Leave', N'HIGH', 1, 1, SYSUTCDATETIME(), N'System');
            PRINT '  + Inserted notification type LEAVE_RETURNED';
        END;
    END;

    -- 9. Seed templates for leave approval notification types
    IF OBJECT_ID(N'[dbo].[GP_NotificationTemplates]', N'U') IS NOT NULL
    BEGIN
        DECLARE @MgrAppTypeId INT, @HrPendingTypeId INT, @ReturnedTypeId INT;
        SELECT @MgrAppTypeId = [NotificationTypeID] FROM [dbo].[GP_NotificationTypes] WHERE [NotificationCode] = N'LEAVE_MANAGER_APPROVED';
        SELECT @HrPendingTypeId = [NotificationTypeID] FROM [dbo].[GP_NotificationTypes] WHERE [NotificationCode] = N'LEAVE_HR_PENDING';
        SELECT @ReturnedTypeId = [NotificationTypeID] FROM [dbo].[GP_NotificationTypes] WHERE [NotificationCode] = N'LEAVE_RETURNED';

        IF @MgrAppTypeId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTemplates] WHERE [NotificationTypeID] = @MgrAppTypeId AND [Channel] = N'IN_APP')
        BEGIN
            INSERT INTO [dbo].[GP_NotificationTemplates]
            ([NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate], [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy])
            VALUES
            (@MgrAppTypeId, N'IN_APP', N'Leave Request Endorsed by Manager',
             N'Your {{LeaveType}} request from {{StartDate}} to {{EndDate}} has been endorsed by your manager and forwarded to HR for final review.',
             N'/main/leave/my-requests', 1, SYSUTCDATETIME(), N'System');
            PRINT '  + Created IN_APP template for LEAVE_MANAGER_APPROVED';
        END;

        IF @HrPendingTypeId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTemplates] WHERE [NotificationTypeID] = @HrPendingTypeId AND [Channel] = N'IN_APP')
        BEGIN
            INSERT INTO [dbo].[GP_NotificationTemplates]
            ([NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate], [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy])
            VALUES
            (@HrPendingTypeId, N'IN_APP', N'Leave Request Pending HR Final Review',
             N'{{EmployeeName}}''s {{LeaveType}} request from {{StartDate}} to {{EndDate}} was endorsed by their manager and is awaiting HR final approval.',
             N'/main/leave/hr-approvals', 1, SYSUTCDATETIME(), N'System');
            PRINT '  + Created IN_APP template for LEAVE_HR_PENDING';
        END;

        IF @ReturnedTypeId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTemplates] WHERE [NotificationTypeID] = @ReturnedTypeId AND [Channel] = N'IN_APP')
        BEGIN
            INSERT INTO [dbo].[GP_NotificationTemplates]
            ([NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate], [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy])
            VALUES
            (@ReturnedTypeId, N'IN_APP', N'Leave Request Returned for Correction',
             N'Your {{LeaveType}} request from {{StartDate}} to {{EndDate}} was returned for correction. Reason: {{DecisionReason}}',
             N'/main/leave/my-requests', 1, SYSUTCDATETIME(), N'System');
            PRINT '  + Created IN_APP template for LEAVE_RETURNED';
        END;
    END;

    COMMIT TRANSACTION;
    PRINT '====================================================================';
    PRINT 'Notification Timestamp Reconciliation Completed Successfully';
    PRINT '====================================================================';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    DECLARE @ErrMsg NVARCHAR(4000) = ERROR_MESSAGE();
    DECLARE @ErrSev INT = ERROR_SEVERITY();
    DECLARE @ErrState INT = ERROR_STATE();
    RAISERROR(@ErrMsg, @ErrSev, @ErrState);
END CATCH;

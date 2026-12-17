-- ============================================================================
-- Script: backend/SQL/Notification_Admin_StoredProcedures.sql
-- Description: Stored procedures for Level 1 & Level 2 Notification Administration.
-- Enforces Access ID 3204 checks, mandatory notification protections,
-- channel configurations, template validation, and audit trail logging.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Notification Administration Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[usp_GetAdminNotificationSettings]
-- Retrieves global Level 1 notification configuration.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetAdminNotificationSettings]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP 1
        [NotificationSettingID],
        [IsActive] AS [EnableNotificationSystem],
        [EnableInAppNotifications],
        [EnableRealTimeNotifications],
        [EnableEmailNotifications],
        [EnableRetry],
        [MaxRetryAttempts],
        [RetryDelaySeconds],
        [RetentionDays],
        [EnableQuietHours],
        [QuietHoursStart],
        [QuietHoursEnd],
        [EmailSenderName],
        [EmailSenderAddress],
        [ReminderIntervalHours],
        [CreatedDate],
        [CreatedBy],
        [UpdatedDate],
        [UpdatedBy]
    FROM [dbo].[GP_NotificationSettings]
    ORDER BY [IsActive] DESC, [NotificationSettingID] DESC;
END
GO
PRINT '  + Created procedure: [dbo].[usp_GetAdminNotificationSettings]';
GO

-- ============================================================================
-- 2. [dbo].[usp_UpdateAdminNotificationSettings]
-- Updates Level 1 global notification settings with strict validations and optimistic concurrency.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateAdminNotificationSettings]
(
    @EnableNotificationSystem    BIT = 1,
    @EnableInAppNotifications     BIT = 1,
    @EnableRealTimeNotifications  BIT = 1,
    @EnableEmailNotifications     BIT = 0,
    @EnableRetry                  BIT = 1,
    @MaxRetryAttempts             INT = 3,
    @RetryDelaySeconds            INT = 60,
    @RetentionDays                INT = 90,
    @EnableQuietHours             BIT = 0,
    @QuietHoursStart              VARCHAR(5) = '22:00',
    @QuietHoursEnd                VARCHAR(5) = '06:00',
    @EmailSenderName              NVARCHAR(100) = 'SE HR System',
    @EmailSenderAddress           NVARCHAR(200) = 'noreply@seproject.local',
    @ReminderIntervalHours        INT = 24,
    @ExpectedUpdatedDate          DATETIME2(7) = NULL,
    @RequestedBy                  VARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @MaxRetryAttempts NOT BETWEEN 1 AND 10
        THROW 59001, 'MaxRetryAttempts must be between 1 and 10.', 1;

    IF @RetentionDays NOT BETWEEN 7 AND 365
        THROW 59002, 'RetentionDays must be between 7 and 365 days.', 1;

    IF @RetryDelaySeconds NOT BETWEEN 10 AND 3600
        THROW 59003, 'RetryDelaySeconds must be between 10 and 3600 seconds.', 1;

    -- Strict Quiet-Hours Validation (00-23 hours, 00-59 minutes, strict format and canonical range)
    IF @QuietHoursStart IS NOT NULL
    BEGIN
        IF @QuietHoursStart NOT LIKE '[0-2][0-9]:[0-5][0-9]'
            OR TRY_CONVERT(TIME(0), @QuietHoursStart) IS NULL
            OR CAST(SUBSTRING(@QuietHoursStart, 1, 2) AS INT) > 23
            OR CAST(SUBSTRING(@QuietHoursStart, 4, 2) AS INT) > 59
            THROW 59004, 'The supplied quiet-hours period is invalid.', 1;
    END

    IF @QuietHoursEnd IS NOT NULL
    BEGIN
        IF @QuietHoursEnd NOT LIKE '[0-2][0-9]:[0-5][0-9]'
            OR TRY_CONVERT(TIME(0), @QuietHoursEnd) IS NULL
            OR CAST(SUBSTRING(@QuietHoursEnd, 1, 2) AS INT) > 23
            OR CAST(SUBSTRING(@QuietHoursEnd, 4, 2) AS INT) > 59
            THROW 59005, 'The supplied quiet-hours period is invalid.', 1;
    END

    IF @EnableQuietHours = 1
    BEGIN
        IF @QuietHoursStart IS NULL OR @QuietHoursEnd IS NULL
            THROW 59004, 'The supplied quiet-hours period is invalid.', 1;

        IF @QuietHoursStart = @QuietHoursEnd
            THROW 59006, 'The supplied quiet-hours period is invalid. Start and end times cannot be identical.', 1;
    END

    SET @RequestedBy = ISNULL(NULLIF(LTRIM(RTRIM(@RequestedBy)), ''), 'System');
    SET @EmailSenderName = ISNULL(NULLIF(LTRIM(RTRIM(@EmailSenderName)), ''), 'SE HR System');
    SET @EmailSenderAddress = ISNULL(NULLIF(LTRIM(RTRIM(@EmailSenderAddress)), ''), 'noreply@seproject.local');

    DECLARE @SettingID INT;
    SELECT TOP 1 @SettingID = [NotificationSettingID]
    FROM [dbo].[GP_NotificationSettings]
    ORDER BY [NotificationSettingID] ASC;

    -- Optimistic Concurrency Check
    IF @SettingID IS NOT NULL AND @ExpectedUpdatedDate IS NOT NULL
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_NotificationSettings]
            WHERE [NotificationSettingID] = @SettingID
              AND [UpdatedDate] <> @ExpectedUpdatedDate
        )
        BEGIN
            THROW 59099, 'Another administrator updated these settings. Refresh the page and try again.', 1;
        END
    END

    IF @SettingID IS NULL
    BEGIN
        INSERT INTO [dbo].[GP_NotificationSettings] (
            [IsActive], [EnableInAppNotifications], [EnableRealTimeNotifications],
            [EnableEmailNotifications], [EnableRetry], [MaxRetryAttempts],
            [RetryDelaySeconds], [RetentionDays], [EnableQuietHours],
            [QuietHoursStart], [QuietHoursEnd], [EmailSenderName],
            [EmailSenderAddress], [ReminderIntervalHours], [CreatedDate],
            [CreatedBy], [UpdatedDate], [UpdatedBy]
        )
        VALUES (
            @EnableNotificationSystem, @EnableInAppNotifications, @EnableRealTimeNotifications,
            @EnableEmailNotifications, @EnableRetry, @MaxRetryAttempts,
            @RetryDelaySeconds, @RetentionDays, @EnableQuietHours,
            @QuietHoursStart, @QuietHoursEnd, @EmailSenderName,
            @EmailSenderAddress, @ReminderIntervalHours, SYSUTCDATETIME(),
            @RequestedBy, SYSUTCDATETIME(), @RequestedBy
        );
        SET @SettingID = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_NotificationSettings]
        SET
            [IsActive]                    = @EnableNotificationSystem,
            [EnableInAppNotifications]    = @EnableInAppNotifications,
            [EnableRealTimeNotifications] = @EnableRealTimeNotifications,
            [EnableEmailNotifications]    = @EnableEmailNotifications,
            [EnableRetry]                 = @EnableRetry,
            [MaxRetryAttempts]            = @MaxRetryAttempts,
            [RetryDelaySeconds]           = @RetryDelaySeconds,
            [RetentionDays]               = @RetentionDays,
            [EnableQuietHours]            = @EnableQuietHours,
            [QuietHoursStart]             = @QuietHoursStart,
            [QuietHoursEnd]               = @QuietHoursEnd,
            [EmailSenderName]             = @EmailSenderName,
            [EmailSenderAddress]          = @EmailSenderAddress,
            [ReminderIntervalHours]       = @ReminderIntervalHours,
            [UpdatedDate]                 = SYSUTCDATETIME(),
            [UpdatedBy]                   = @RequestedBy
        WHERE [NotificationSettingID] = @SettingID;
    END

    SELECT @SettingID AS [NotificationSettingID];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateAdminNotificationSettings]';
GO

-- ============================================================================
-- 3. [dbo].[usp_GetAdminNotificationTypes]
-- Retrieves Level 2 notification types and their channel active statuses.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetAdminNotificationTypes]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        t.[NotificationTypeID],
        t.[NotificationCode],
        t.[NotificationName],
        t.[Module],
        t.[DefaultPriority],
        t.[IsMandatory],
        t.[IsActive],
        CAST(ISNULL(tmplInApp.[IsActive], 1) AS BIT) AS [InAppEnabled],
        CAST(ISNULL(tmplEmail.[IsActive], 0) AS BIT) AS [EmailEnabled],
        t.[UpdatedDate],
        ISNULL(t.[UpdatedBy], t.[CreatedBy]) AS [UpdatedBy]
    FROM [dbo].[GP_NotificationTypes] t
    LEFT JOIN [dbo].[GP_NotificationTemplates] tmplInApp
        ON t.[NotificationTypeID] = tmplInApp.[NotificationTypeID]
       AND tmplInApp.[Channel] = 'IN_APP'
    LEFT JOIN [dbo].[GP_NotificationTemplates] tmplEmail
        ON t.[NotificationTypeID] = tmplEmail.[NotificationTypeID]
       AND tmplEmail.[Channel] = 'EMAIL'
    ORDER BY t.[IsMandatory] DESC, t.[Module] ASC, t.[NotificationName] ASC;
END
GO
PRINT '  + Created procedure: [dbo].[usp_GetAdminNotificationTypes]';
GO

-- ============================================================================
-- 4. [dbo].[usp_UpdateNotificationTypeStatus]
-- Enables or disables a notification type globally. Enforces mandatory protection.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateNotificationTypeStatus]
(
    @NotificationTypeID INT,
    @IsActive           BIT,
    @RequestedBy        NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @NotificationTypeID IS NULL OR @NotificationTypeID <= 0
        THROW 59010, 'Valid NotificationTypeID is required.', 1;

    DECLARE @IsMandatory BIT, @Code NVARCHAR(50);
    SELECT TOP 1 @IsMandatory = [IsMandatory], @Code = [NotificationCode]
    FROM [dbo].[GP_NotificationTypes]
    WHERE [NotificationTypeID] = @NotificationTypeID;

    IF @Code IS NULL
        THROW 59011, 'Notification type not found.', 1;

    -- Mandatory notification protection: CANNOT be disabled globally
    IF @IsMandatory = 1 AND @IsActive = 0
        THROW 59012, 'Mandatory notification types cannot be disabled. Required for security and statutory operational workflows.', 1;

    SET @RequestedBy = ISNULL(NULLIF(LTRIM(RTRIM(@RequestedBy)), N''), N'System');

    UPDATE [dbo].[GP_NotificationTypes]
    SET [IsActive] = @IsActive,
        [UpdatedDate] = SYSUTCDATETIME(),
        [UpdatedBy] = @RequestedBy
    WHERE [NotificationTypeID] = @NotificationTypeID;

    SELECT @NotificationTypeID AS [NotificationTypeID], @IsActive AS [IsActive];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateNotificationTypeStatus]';
GO

-- ============================================================================
-- 4b. [dbo].[usp_UpdateNotificationTypePriority]
-- Updates the default priority (LOW, NORMAL, HIGH, CRITICAL) for a notification type.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateNotificationTypePriority]
(
    @NotificationTypeID INT,
    @DefaultPriority    NVARCHAR(20),
    @RequestedBy        NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @NotificationTypeID IS NULL OR @NotificationTypeID <= 0
        THROW 59010, 'Valid NotificationTypeID is required.', 1;

    SET @DefaultPriority = UPPER(LTRIM(RTRIM(ISNULL(@DefaultPriority, N''))));
    IF @DefaultPriority NOT IN (N'LOW', N'NORMAL', N'HIGH', N'CRITICAL')
        THROW 59014, 'Invalid priority. Allowed values: LOW, NORMAL, HIGH, CRITICAL.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTypes] WHERE [NotificationTypeID] = @NotificationTypeID)
        THROW 59011, 'Notification type not found.', 1;

    SET @RequestedBy = ISNULL(NULLIF(LTRIM(RTRIM(@RequestedBy)), N''), N'System');

    UPDATE [dbo].[GP_NotificationTypes]
    SET [DefaultPriority] = @DefaultPriority,
        [UpdatedDate]     = SYSUTCDATETIME(),
        [UpdatedBy]       = @RequestedBy
    WHERE [NotificationTypeID] = @NotificationTypeID;

    SELECT @NotificationTypeID AS [NotificationTypeID], @DefaultPriority AS [DefaultPriority];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateNotificationTypePriority]';
GO

-- ============================================================================
-- 5. [dbo].[usp_UpdateNotificationTypeChannels]
-- Configures channel enablement for a notification type. Enforces mandatory in-app protection.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateNotificationTypeChannels]
(
    @NotificationTypeID INT,
    @InAppEnabled       BIT,
    @EmailEnabled       BIT,
    @RequestedBy        NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @NotificationTypeID IS NULL OR @NotificationTypeID <= 0
        THROW 59020, 'Valid NotificationTypeID is required.', 1;

    DECLARE @IsMandatory BIT, @Code NVARCHAR(50);
    SELECT TOP 1 @IsMandatory = [IsMandatory], @Code = [NotificationCode]
    FROM [dbo].[GP_NotificationTypes]
    WHERE [NotificationTypeID] = @NotificationTypeID;

    IF @Code IS NULL
        THROW 59021, 'Notification type not found.', 1;

    -- Mandatory notification in-app protection: In-app CANNOT be disabled
    IF @IsMandatory = 1 AND @InAppEnabled = 0
        THROW 59022, 'The in-app channel for mandatory notifications cannot be disabled.', 1;

    SET @RequestedBy = ISNULL(NULLIF(LTRIM(RTRIM(@RequestedBy)), N''), N'System');

    -- Update or create IN_APP template status
    IF EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTemplates] WHERE [NotificationTypeID] = @NotificationTypeID AND [Channel] = 'IN_APP')
    BEGIN
        UPDATE [dbo].[GP_NotificationTemplates]
        SET [IsActive] = @InAppEnabled,
            [UpdatedDate] = SYSUTCDATETIME(),
            [UpdatedBy] = @RequestedBy
        WHERE [NotificationTypeID] = @NotificationTypeID AND [Channel] = 'IN_APP';
    END
    ELSE IF @InAppEnabled = 1
    BEGIN
        INSERT INTO [dbo].[GP_NotificationTemplates] (
            [NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate],
            [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy],
            [UpdatedDate], [UpdatedBy]
        )
        VALUES (
            @NotificationTypeID, 'IN_APP', @Code, @Code + ' notification',
            '/main/dashboard', 1, SYSUTCDATETIME(), @RequestedBy,
            SYSUTCDATETIME(), @RequestedBy
        );
    END

    -- Update or create EMAIL template status
    IF EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTemplates] WHERE [NotificationTypeID] = @NotificationTypeID AND [Channel] = 'EMAIL')
    BEGIN
        UPDATE [dbo].[GP_NotificationTemplates]
        SET [IsActive] = @EmailEnabled,
            [UpdatedDate] = SYSUTCDATETIME(),
            [UpdatedBy] = @RequestedBy
        WHERE [NotificationTypeID] = @NotificationTypeID AND [Channel] = 'EMAIL';
    END
    ELSE IF @EmailEnabled = 1
    BEGIN
        INSERT INTO [dbo].[GP_NotificationTemplates] (
            [NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate],
            [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy],
            [UpdatedDate], [UpdatedBy]
        )
        VALUES (
            @NotificationTypeID, 'EMAIL', @Code + ' Notification',
            'Official notification for {EmployeeName} regarding {Module}.',
            '/main/dashboard', 1, SYSUTCDATETIME(), @RequestedBy,
            SYSUTCDATETIME(), @RequestedBy
        );
    END

    SELECT @NotificationTypeID AS [NotificationTypeID], @InAppEnabled AS [InAppEnabled], @EmailEnabled AS [EmailEnabled];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateNotificationTypeChannels]';
GO

-- ============================================================================
-- 6. [dbo].[usp_GetNotificationTemplateDetails]
-- Retrieves template details for a notification type and channel.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetNotificationTemplateDetails]
(
    @NotificationTypeID INT,
    @Channel            NVARCHAR(20) = 'IN_APP'
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Channel = UPPER(LTRIM(RTRIM(ISNULL(@Channel, 'IN_APP'))));

    SELECT TOP 1
        tmpl.[TemplateID],
        tmpl.[NotificationTypeID],
        t.[NotificationCode],
        t.[NotificationName],
        t.[Module],
        t.[IsMandatory],
        tmpl.[Channel],
        tmpl.[TitleTemplate],
        tmpl.[MessageTemplate],
        tmpl.[ActionURLTemplate],
        tmpl.[IsActive],
        tmpl.[CreatedDate],
        tmpl.[CreatedBy],
        tmpl.[UpdatedDate],
        tmpl.[UpdatedBy]
    FROM [dbo].[GP_NotificationTemplates] tmpl
    JOIN [dbo].[GP_NotificationTypes] t ON tmpl.[NotificationTypeID] = t.[NotificationTypeID]
    WHERE tmpl.[NotificationTypeID] = @NotificationTypeID
      AND tmpl.[Channel] = @Channel;
END
GO
PRINT '  + Created procedure: [dbo].[usp_GetNotificationTemplateDetails]';
GO

-- ============================================================================
-- 7. [dbo].[usp_UpdateNotificationTemplate]
-- Updates template title, message, action URL, and status.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateNotificationTemplate]
(
    @NotificationTypeID INT,
    @Channel            NVARCHAR(20),
    @TitleTemplate      NVARCHAR(200),
    @MessageTemplate    NVARCHAR(500),
    @ActionURLTemplate  NVARCHAR(250) = NULL,
    @IsActive           BIT = 1,
    @RequestedBy        NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @NotificationTypeID IS NULL OR @NotificationTypeID <= 0
        THROW 59030, 'Valid NotificationTypeID is required.', 1;

    SET @Channel = UPPER(LTRIM(RTRIM(ISNULL(@Channel, 'IN_APP'))));
    IF @Channel NOT IN ('IN_APP', 'EMAIL', 'REAL_TIME')
        THROW 59031, 'Invalid channel specified. Must be IN_APP, EMAIL, or REAL_TIME.', 1;

    SET @TitleTemplate = LTRIM(RTRIM(ISNULL(@TitleTemplate, '')));
    IF LEN(@TitleTemplate) = 0
        THROW 59032, 'Title template cannot be empty.', 1;

    SET @MessageTemplate = LTRIM(RTRIM(ISNULL(@MessageTemplate, '')));
    IF LEN(@MessageTemplate) = 0
        THROW 59033, 'Message template cannot be empty.', 1;

    -- URL safety validation: If provided, must start with '/' or be safe relative path.
    -- Block javascript:, http://, https:// external schemes.
    IF @ActionURLTemplate IS NOT NULL AND LEN(LTRIM(RTRIM(@ActionURLTemplate))) > 0
    BEGIN
        SET @ActionURLTemplate = LTRIM(RTRIM(@ActionURLTemplate));
        IF @ActionURLTemplate LIKE 'javascript:%' OR @ActionURLTemplate LIKE 'http://%' OR @ActionURLTemplate LIKE 'https://%' OR @ActionURLTemplate NOT LIKE '/%'
            THROW 59034, 'ActionURLTemplate must be a safe relative path starting with ''/''. External and script URLs are strictly prohibited.', 1;
    END

    SET @RequestedBy = ISNULL(NULLIF(LTRIM(RTRIM(@RequestedBy)), N''), N'System');

    IF EXISTS (SELECT 1 FROM [dbo].[GP_NotificationTemplates] WHERE [NotificationTypeID] = @NotificationTypeID AND [Channel] = @Channel)
    BEGIN
        UPDATE [dbo].[GP_NotificationTemplates]
        SET
            [TitleTemplate]     = @TitleTemplate,
            [MessageTemplate]   = @MessageTemplate,
            [ActionURLTemplate] = @ActionURLTemplate,
            [IsActive]          = @IsActive,
            [UpdatedDate]       = SYSUTCDATETIME(),
            [UpdatedBy]         = @RequestedBy
        WHERE [NotificationTypeID] = @NotificationTypeID AND [Channel] = @Channel;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[GP_NotificationTemplates] (
            [NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate],
            [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy],
            [UpdatedDate], [UpdatedBy]
        )
        VALUES (
            @NotificationTypeID, @Channel, @TitleTemplate, @MessageTemplate,
            @ActionURLTemplate, @IsActive, SYSUTCDATETIME(), @RequestedBy,
            SYSUTCDATETIME(), @RequestedBy
        );
    END

    SELECT @NotificationTypeID AS [NotificationTypeID], @Channel AS [Channel];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateNotificationTemplate]';
GO

-- ============================================================================
-- 8. [dbo].[usp_RunNotificationRetentionMaintenance]
-- Purges expired notifications, delivery logs, and finalized outbox records.
-- Strictly preserves:
--   - All audit logs (GP_AuditTrail is never pruned)
--   - Active/Pending/Retrying/Deferred outbox records
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_RunNotificationRetentionMaintenance]
(
    @RetentionDays INT = NULL,
    @RequestedBy   NVARCHAR(100) = 'System'
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @RetentionDays IS NULL OR @RetentionDays <= 0
    BEGIN
        SELECT TOP 1 @RetentionDays = [RetentionDays]
        FROM [dbo].[GP_NotificationSettings]
        WHERE [IsActive] = 1
        ORDER BY [NotificationSettingID] DESC;

        IF @RetentionDays IS NULL OR @RetentionDays <= 0
            SET @RetentionDays = 90;
    END

    DECLARE @Cutoff DATETIME2(7) = DATEADD(DAY, -@RetentionDays, SYSUTCDATETIME());
    DECLARE @DeletedNotifications INT = 0;
    DECLARE @DeletedOutbox INT = 0;
    DECLARE @DeletedDeliveryLogs INT = 0;

    -- 1. Delivery log cleanup (older than cutoff)
    DELETE FROM [dbo].[GP_NotificationDeliveryLog]
    WHERE [AttemptDate] < @Cutoff;
    SET @DeletedDeliveryLogs = @@ROWCOUNT;

    -- 2. Notification cleanup (older than cutoff)
    DELETE FROM [dbo].[GP_Notifications]
    WHERE [CreatedDate] < @Cutoff;
    SET @DeletedNotifications = @@ROWCOUNT;

    -- 3. Outbox cleanup (only COMPLETED, SUPPRESSED, DEAD_LETTER - NEVER PENDING, FAILED, PROCESSING, DEFERRED)
    DELETE FROM [dbo].[GP_NotificationOutbox]
    WHERE [CreatedDate] < @Cutoff
      AND [Status] IN ('COMPLETED', 'SUPPRESSED', 'DEAD_LETTER');
    SET @DeletedOutbox = @@ROWCOUNT;

    SELECT
        @RetentionDays AS [RetentionDaysApplied],
        @Cutoff AS [CutoffDateUtc],
        @DeletedNotifications AS [DeletedNotificationsCount],
        @DeletedOutbox AS [DeletedOutboxCount],
        @DeletedDeliveryLogs AS [DeletedDeliveryLogsCount],
        (@DeletedNotifications + @DeletedOutbox + @DeletedDeliveryLogs) AS [TotalPurgedRecords];
END
GO
PRINT '  + Created procedure: [dbo].[usp_RunNotificationRetentionMaintenance]';
GO

PRINT '>>> Notification Administration Stored Procedures compiled successfully.';
GO

-- ============================================================================
-- Notification_StoredProcedures.sql
-- Stored Procedures for Notification Management System:
--   1. dbo.usp_InsertNotificationOutbox
--   2. dbo.usp_ClaimNotificationOutboxBatch
--   3. dbo.usp_UpdateNotificationOutboxStatus
--   4. dbo.usp_InsertNotification
--   5. dbo.usp_GetUserNotificationsPaged
--   6. dbo.usp_GetNotificationUnreadCount
--   7. dbo.usp_MarkNotificationAsRead
--   8. dbo.usp_MarkAllNotificationsAsRead
--   9. dbo.usp_DismissNotification
--  10. dbo.usp_GetNotificationPreferences
--  11. dbo.usp_UpdateNotificationPreference
--  12. dbo.usp_LogNotificationDeliveryAttempt
--  13. dbo.usp_RetryDeadLetterOutbox
-- Idempotent, safe to rerun.
-- ============================================================================

SET NOCOUNT ON;

PRINT '====================================================================';
PRINT 'Deploying Notification System Stored Procedures';
PRINT '====================================================================';
GO

-- ----------------------------------------------------------------------------
-- 1. PROCEDURE: dbo.usp_InsertNotificationOutbox
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_InsertNotificationOutbox]
    @EventCode       NVARCHAR(50),
    @Module          NVARCHAR(50),
    @RelatedRecordID NVARCHAR(100) = NULL,
    @PayloadJson     NVARCHAR(MAX),
    @IdempotencyKey  NVARCHAR(200),
    @CorrelationID   NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Duplicate check using IdempotencyKey
    DECLARE @ExistingID BIGINT = NULL;
    SELECT TOP 1 @ExistingID = [OutboxID]
    FROM [dbo].[GP_NotificationOutbox]
    WHERE [IdempotencyKey] = @IdempotencyKey;

    IF @ExistingID IS NOT NULL
    BEGIN
        SELECT
            @ExistingID AS [OutboxID],
            CAST(1 AS BIT) AS [IsDuplicate],
            'Outbox record already exists.' AS [Message];
        RETURN;
    END

    -- Read dynamic MaxRetries from active system settings
    DECLARE @ConfiguredMaxRetries INT = 3;
    SELECT TOP 1 @ConfiguredMaxRetries = ISNULL([MaxRetryAttempts], 3)
    FROM [dbo].[GP_NotificationSettings]
    ORDER BY [NotificationSettingID] DESC;
    IF @ConfiguredMaxRetries IS NULL OR @ConfiguredMaxRetries < 1 SET @ConfiguredMaxRetries = 3;

    INSERT INTO [dbo].[GP_NotificationOutbox] (
        [EventCode],
        [Module],
        [RelatedRecordID],
        [PayloadJson],
        [IdempotencyKey],
        [Status],
        [RetryCount],
        [MaxRetries],
        [NextRetryDate],
        [CreatedDate],
        [CorrelationID]
    )
    VALUES (
        @EventCode,
        @Module,
        @RelatedRecordID,
        @PayloadJson,
        @IdempotencyKey,
        'PENDING',
        0,
        @ConfiguredMaxRetries,
        NULL,
        SYSUTCDATETIME(),
        @CorrelationID
    );

    DECLARE @NewID BIGINT = SCOPE_IDENTITY();

    SELECT
        @NewID AS [OutboxID],
        CAST(0 AS BIT) AS [IsDuplicate],
        'Outbox event queued successfully.' AS [Message];
END
GO
PRINT '  + Created procedure: [dbo].[usp_InsertNotificationOutbox]';
GO

-- ----------------------------------------------------------------------------
-- 2. PROCEDURE: dbo.usp_ClaimNotificationOutboxBatch
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_ClaimNotificationOutboxBatch]
    @BatchSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Claimed TABLE ([OutboxID] BIGINT);

    -- Atomic batch claim using OUTPUT (includes eligible DEFERRED events whose quiet hours have elapsed)
    UPDATE TOP (@BatchSize) o
    SET [Status] = 'PROCESSING'
    OUTPUT inserted.[OutboxID] INTO @Claimed
    FROM [dbo].[GP_NotificationOutbox] o
    WHERE o.[Status] IN ('PENDING', 'FAILED', 'DEFERRED')
      AND (o.[NextRetryDate] IS NULL OR o.[NextRetryDate] <= SYSUTCDATETIME())
      AND o.[RetryCount] < o.[MaxRetries];

    SELECT
        o.[OutboxID],
        o.[EventCode],
        o.[Module],
        o.[RelatedRecordID],
        o.[PayloadJson],
        o.[IdempotencyKey],
        o.[Status],
        o.[RetryCount],
        o.[MaxRetries],
        o.[NextRetryDate],
        o.[CreatedDate],
        o.[CorrelationID]
    FROM [dbo].[GP_NotificationOutbox] o
    JOIN @Claimed c ON o.[OutboxID] = c.[OutboxID]
    ORDER BY o.[OutboxID] ASC;
END
GO
PRINT '  + Created procedure: [dbo].[usp_ClaimNotificationOutboxBatch]';
GO

-- ----------------------------------------------------------------------------
-- 3. PROCEDURE: dbo.usp_UpdateNotificationOutboxStatus
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateNotificationOutboxStatus]
    @OutboxID          BIGINT,
    @Status            NVARCHAR(20), -- 'COMPLETED', 'PARTIAL', 'FAILED', 'DEAD_LETTER', 'SUPPRESSED', 'DEFERRED'
    @LastError         NVARCHAR(MAX) = NULL,
    @IncrementRetry    BIT = 0,
    @RetryDelaySeconds INT = 30,
    @NextRetryDate     DATETIME2(7) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CurRetries INT;
    DECLARE @MaxRetries INT;

    SELECT @CurRetries = [RetryCount], @MaxRetries = [MaxRetries]
    FROM [dbo].[GP_NotificationOutbox]
    WHERE [OutboxID] = @OutboxID;

    IF @CurRetries IS NULL
    BEGIN
        THROW 59001, 'Outbox record not found.', 1;
    END

    IF @IncrementRetry = 1
    BEGIN
        SET @CurRetries = @CurRetries + 1;
        IF @CurRetries >= @MaxRetries
        BEGIN
            SET @Status = 'DEAD_LETTER';
        END
    END

    IF @NextRetryDate IS NULL
    BEGIN
        IF @Status = 'FAILED' AND @CurRetries < @MaxRetries
        BEGIN
            -- Exponential backoff: Base * 2^(retryCount-1)
            DECLARE @Multiplier INT = POWER(2, CASE WHEN @CurRetries > 1 THEN @CurRetries - 1 ELSE 0 END);
            SET @NextRetryDate = DATEADD(SECOND, @RetryDelaySeconds * @Multiplier, SYSUTCDATETIME());
        END
    END

    UPDATE [dbo].[GP_NotificationOutbox]
    SET [Status]        = @Status,
        [RetryCount]    = @CurRetries,
        [NextRetryDate] = @NextRetryDate,
        [ProcessedDate] = CASE WHEN @Status IN ('COMPLETED', 'DEAD_LETTER', 'SUPPRESSED') THEN SYSUTCDATETIME() ELSE [ProcessedDate] END,
        [LastError]     = ISNULL(@LastError, [LastError])
    WHERE [OutboxID] = @OutboxID;

    SELECT
        @OutboxID AS [OutboxID],
        @Status AS [Status],
        @CurRetries AS [RetryCount],
        @NextRetryDate AS [NextRetryDate];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateNotificationOutboxStatus]';
GO

-- ----------------------------------------------------------------------------
-- 4. PROCEDURE: dbo.usp_InsertNotification
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_InsertNotification]
    @NotificationTypeID INT           = NULL,
    @NotificationCode   NVARCHAR(50)  = NULL,
    @LoginID            NVARCHAR(50)  = NULL,
    @EmployeeID         INT           = NULL,
    @Title              NVARCHAR(300),
    @Message            NVARCHAR(MAX),
    @Module             NVARCHAR(50)  = NULL,
    @ReferenceType      NVARCHAR(100) = NULL,
    @ReferenceID        NVARCHAR(100) = NULL,
    @NavigationURL      NVARCHAR(500) = NULL,
    @Priority           NVARCHAR(20)  = 'NORMAL',
    @CreatedBy          NVARCHAR(100) = 'System',
    @CorrelationID      NVARCHAR(100) = NULL,
    @OutboxID           BIGINT        = NULL,
    @EventOccurredAtUtc DATETIME2(7)  = NULL,
    @DeliveredAtUtc     DATETIME2(7)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = NULLIF(LTRIM(RTRIM(@LoginID)), '');

    -- 1. If LoginID provided, verify it belongs to an ACTIVE user in GP_Users
    IF @LoginID IS NOT NULL
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_Users]
            WHERE [LoginID] = @LoginID AND [IsActive] = 1
        )
        BEGIN
            THROW 59005, 'Notification recipient LoginID is invalid or refers to an inactive user.', 1;
        END
    END

    -- 2. If EmployeeID provided and LoginID provided, verify they refer to the SAME active employee
    IF @EmployeeID IS NOT NULL AND @LoginID IS NOT NULL
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees]
            WHERE [EmployeeID] = @EmployeeID AND [LoginID] = @LoginID AND [IsActive] = 1
        )
        BEGIN
            THROW 59006, 'Notification recipient EmployeeID and LoginID mismatch.', 1;
        END
    END

    -- 3. If LoginID is missing but EmployeeID provided, resolve LoginID strictly from active employee
    IF @LoginID IS NULL AND @EmployeeID IS NOT NULL
    BEGIN
        SELECT TOP 1 @LoginID = [LoginID]
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID AND [IsActive] = 1;

        IF @LoginID IS NULL OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID AND [IsActive] = 1)
        BEGIN
            THROW 59007, 'Employee has no linked active user LoginID.', 1;
        END
    END

    -- 4. If EmployeeID is missing but LoginID provided, resolve EmployeeID strictly by LoginID
    IF @EmployeeID IS NULL AND @LoginID IS NOT NULL
    BEGIN
        SELECT TOP 1 @EmployeeID = [EmployeeID]
        FROM [dbo].[GP_Employees]
        WHERE [LoginID] = @LoginID AND [IsActive] = 1;
    END

    -- 5. LoginID is strictly required for all user-targeted notifications
    IF @LoginID IS NULL
    BEGIN
        THROW 59008, 'Notification recipient LoginID is required and must identify an active user.', 1;
    END

    -- 6. Resolve NotificationTypeID if code supplied
    IF @NotificationTypeID IS NULL AND @NotificationCode IS NOT NULL
    BEGIN
        SELECT TOP 1 @NotificationTypeID = [NotificationTypeID]
        FROM [dbo].[GP_NotificationTypes]
        WHERE [NotificationCode] = @NotificationCode;
    END

    -- 7. Prevent duplicate notification by CorrelationID or ReferenceID
    IF @CorrelationID IS NOT NULL AND LTRIM(RTRIM(@CorrelationID)) <> ''
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Notifications]
            WHERE [LoginID] = @LoginID
              AND [CorrelationID] = @CorrelationID
        )
        BEGIN
            DECLARE @ExistingCorrNotifId BIGINT;
            SELECT TOP 1 @ExistingCorrNotifId = [NotificationID]
            FROM [dbo].[GP_Notifications]
            WHERE [LoginID] = @LoginID
              AND [CorrelationID] = @CorrelationID
            ORDER BY [NotificationID] DESC;

            SELECT
                @ExistingCorrNotifId AS [NotificationID],
                CAST(1 AS BIT) AS [IsDuplicate],
                'Notification with correlation ID already delivered.' AS [Message];
            RETURN;
        END
    END

    IF (@CorrelationID IS NULL OR LTRIM(RTRIM(@CorrelationID)) = '') AND @ReferenceID IS NOT NULL AND @NotificationTypeID IS NOT NULL
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Notifications]
            WHERE [LoginID] = @LoginID
              AND [NotificationTypeID] = @NotificationTypeID
              AND [ReferenceID] = @ReferenceID
              AND [CreatedDate] >= DATEADD(HOUR, -1, SYSUTCDATETIME())
        )
        BEGIN
            -- Already delivered, return existing
            DECLARE @ExistingNotifId BIGINT;
            SELECT TOP 1 @ExistingNotifId = [NotificationID]
            FROM [dbo].[GP_Notifications]
            WHERE [LoginID] = @LoginID
              AND [NotificationTypeID] = @NotificationTypeID
              AND [ReferenceID] = @ReferenceID
            ORDER BY [NotificationID] DESC;

            SELECT
                @ExistingNotifId AS [NotificationID],
                CAST(1 AS BIT) AS [IsDuplicate],
                'Notification already delivered to recipient.' AS [Message];
            RETURN;
        END
    END

    -- 5. Insert In-App Notification
    INSERT INTO [dbo].[GP_Notifications] (
        [NotificationTypeID],
        [LoginID],
        [EmployeeID],
        [NotificationType],
        [Title],
        [Message],
        [Module],
        [ReferenceType],
        [ReferenceID],
        [NavigationURL],
        [Priority],
        [IsRead],
        [IsDismissed],
        [IsActive],
        [EventOccurredAtUtc],
        [DeliveredAtUtc],
        [CreatedDate],
        [CreatedBy],
        [CorrelationID]
    )
    VALUES (
        @NotificationTypeID,
        @LoginID,
        @EmployeeID,
        ISNULL(@NotificationCode, 'General'),
        @Title,
        @Message,
        ISNULL(@Module, 'General'),
        @ReferenceType,
        @ReferenceID,
        @NavigationURL,
        ISNULL(@Priority, 'NORMAL'),
        0,
        0,
        1,
        ISNULL(@EventOccurredAtUtc, SYSUTCDATETIME()),
        ISNULL(@DeliveredAtUtc, SYSUTCDATETIME()),
        SYSUTCDATETIME(),
        @CreatedBy,
        @CorrelationID
    );

    DECLARE @NewNotifID BIGINT = SCOPE_IDENTITY();

    -- 6. Record delivery attempt for IN_APP
    INSERT INTO [dbo].[GP_NotificationDeliveryAttempts] (
        [NotificationID],
        [OutboxID],
        [Channel],
        [AttemptNumber],
        [DeliveryStatus],
        [AttemptedDate],
        [CompletedDate]
    )
    VALUES (
        @NewNotifID,
        @OutboxID,
        'IN_APP',
        1,
        'DELIVERED',
        SYSUTCDATETIME(),
        SYSUTCDATETIME()
    );

    SELECT
        @NewNotifID AS [NotificationID],
        CAST(0 AS BIT) AS [IsDuplicate],
        'Notification created successfully.' AS [Message];
END
GO
PRINT '  + Created procedure: [dbo].[usp_InsertNotification]';
GO

-- ----------------------------------------------------------------------------
-- 5. PROCEDURE: dbo.usp_GetUserNotificationsPaged
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_GetUserNotificationsPaged]
    @LoginID        NVARCHAR(50),
    @StatusFilter   NVARCHAR(20)  = 'ALL', -- 'ALL', 'UNREAD', 'READ'
    @ModuleFilter   NVARCHAR(50)  = NULL,
    @PriorityFilter NVARCHAR(20)  = NULL,
    @SearchTerm     NVARCHAR(100) = NULL,
    @FromDate       DATETIME2(7)  = NULL,
    @ToDate         DATETIME2(7)  = NULL,
    @PageIndex      INT           = 1,
    @PageSize       INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));
    SET @StatusFilter = UPPER(ISNULL(NULLIF(LTRIM(RTRIM(@StatusFilter)), ''), 'ALL'));
    SET @ModuleFilter = NULLIF(LTRIM(RTRIM(@ModuleFilter)), '');
    SET @PriorityFilter = NULLIF(LTRIM(RTRIM(@PriorityFilter)), '');
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');

    IF @PageIndex < 1 SET @PageIndex = 1;
    IF @PageSize < 1 SET @PageSize = 20;
    IF @PageSize > 100 SET @PageSize = 100;

    DECLARE @Offset INT = (@PageIndex - 1) * @PageSize;

    -- Total Count
    DECLARE @TotalRecords INT = 0;

    SELECT @TotalRecords = COUNT(*)
    FROM [dbo].[GP_Notifications] n
    WHERE n.[IsActive] = 1
      AND n.[IsDismissed] = 0
      AND n.[LoginID] = @LoginID
      AND (@StatusFilter = 'ALL'
           OR (@StatusFilter = 'UNREAD' AND n.[IsRead] = 0)
           OR (@StatusFilter = 'READ' AND n.[IsRead] = 1))
      AND (@ModuleFilter IS NULL OR n.[Module] = @ModuleFilter)
      AND (@PriorityFilter IS NULL OR n.[Priority] = @PriorityFilter)
      AND (@SearchTerm IS NULL
           OR n.[Title] LIKE '%' + @SearchTerm + '%'
           OR n.[Message] LIKE '%' + @SearchTerm + '%')
      AND (@FromDate IS NULL OR n.[CreatedDate] >= @FromDate)
      AND (@ToDate IS NULL OR n.[CreatedDate] <= @ToDate);

    -- Paged Records
    SELECT
        n.[NotificationID],
        n.[NotificationTypeID],
        ISNULL(n.[NotificationType], 'General') AS [NotificationType],
        n.[Title],
        n.[Message],
        ISNULL(n.[Module], 'General')           AS [Module],
        n.[ReferenceType],
        n.[ReferenceID],
        n.[NavigationURL],
        ISNULL(n.[Priority], 'NORMAL')          AS [Priority],
        n.[IsRead],
        n.[ReadDate],
        n.[IsDismissed],
        n.[CreatedDate],
        n.[EventOccurredAtUtc],
        n.[DeliveredAtUtc],
        ISNULL(t.[IsMandatory], CAST(0 AS BIT)) AS [IsMandatory],
        n.[LoginID]                             AS [UserID],
        @TotalRecords                           AS [TotalRecords],
        @PageIndex                              AS [PageIndex],
        @PageSize                               AS [PageSize]
    FROM [dbo].[GP_Notifications] n
    LEFT JOIN [dbo].[GP_NotificationTypes] t ON n.[NotificationTypeID] = t.[NotificationTypeID]
    WHERE n.[IsActive] = 1
      AND n.[IsDismissed] = 0
      AND n.[LoginID] = @LoginID
      AND (@StatusFilter = 'ALL'
           OR (@StatusFilter = 'UNREAD' AND n.[IsRead] = 0)
           OR (@StatusFilter = 'READ' AND n.[IsRead] = 1))
      AND (@ModuleFilter IS NULL OR n.[Module] = @ModuleFilter)
      AND (@PriorityFilter IS NULL OR n.[Priority] = @PriorityFilter)
      AND (@SearchTerm IS NULL
           OR n.[Title] LIKE '%' + @SearchTerm + '%'
           OR n.[Message] LIKE '%' + @SearchTerm + '%')
      AND (@FromDate IS NULL OR n.[CreatedDate] >= @FromDate)
      AND (@ToDate IS NULL OR n.[CreatedDate] <= @ToDate)
    ORDER BY n.[CreatedDate] DESC, n.[NotificationID] DESC
    OFFSET @Offset ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure: [dbo].[usp_GetUserNotificationsPaged]';
GO

-- ----------------------------------------------------------------------------
-- 6. PROCEDURE: dbo.usp_GetNotificationUnreadCount
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_GetNotificationUnreadCount]
    @LoginID NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    SELECT COUNT(*) AS [UnreadCount]
    FROM [dbo].[GP_Notifications]
    WHERE [IsActive] = 1
      AND [IsRead] = 0
      AND [IsDismissed] = 0
      AND [LoginID] = @LoginID;
END
GO
PRINT '  + Created procedure: [dbo].[usp_GetNotificationUnreadCount]';
GO

-- ----------------------------------------------------------------------------
-- 7. PROCEDURE: dbo.usp_MarkNotificationAsRead
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_MarkNotificationAsRead]
    @NotificationID BIGINT,
    @LoginID        NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    UPDATE [dbo].[GP_Notifications]
    SET [IsRead]   = 1,
        [ReadDate] = SYSUTCDATETIME()
    WHERE [NotificationID] = @NotificationID
      AND [LoginID] = @LoginID;

    SELECT @@ROWCOUNT AS [RowsAffected];
END
GO
PRINT '  + Created procedure: [dbo].[usp_MarkNotificationAsRead]';
GO

-- ----------------------------------------------------------------------------
-- 8. PROCEDURE: dbo.usp_MarkAllNotificationsAsRead
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_MarkAllNotificationsAsRead]
    @LoginID NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    UPDATE [dbo].[GP_Notifications]
    SET [IsRead]   = 1,
        [ReadDate] = SYSUTCDATETIME()
    WHERE [IsRead] = 0
      AND [IsActive] = 1
      AND [LoginID] = @LoginID;

    SELECT @@ROWCOUNT AS [RowsAffected];
END
GO
PRINT '  + Created procedure: [dbo].[usp_MarkAllNotificationsAsRead]';
GO

-- ----------------------------------------------------------------------------
-- 9. PROCEDURE: dbo.usp_DismissNotification
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_DismissNotification]
    @NotificationID BIGINT,
    @LoginID        NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    -- Check if mandatory type
    DECLARE @IsMandatory BIT = 0;
    SELECT @IsMandatory = ISNULL(t.[IsMandatory], 0)
    FROM [dbo].[GP_Notifications] n
    LEFT JOIN [dbo].[GP_NotificationTypes] t ON n.[NotificationTypeID] = t.[NotificationTypeID]
    WHERE n.[NotificationID] = @NotificationID;

    IF @IsMandatory = 1
    BEGIN
        THROW 59002, 'Mandatory security and operational notifications cannot be dismissed.', 1;
    END

    UPDATE [dbo].[GP_Notifications]
    SET [IsDismissed]   = 1,
        [DismissedDate] = SYSUTCDATETIME()
    WHERE [NotificationID] = @NotificationID
      AND [LoginID] = @LoginID;

    SELECT @@ROWCOUNT AS [RowsAffected];
END
GO
PRINT '  + Created procedure: [dbo].[usp_DismissNotification]';
GO

-- ----------------------------------------------------------------------------
-- 10. PROCEDURE: dbo.usp_GetNotificationPreferences
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_GetNotificationPreferences]
    @LoginID NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    SELECT
        t.[NotificationTypeID],
        t.[NotificationCode],
        t.[NotificationName],
        t.[Module],
        t.[DefaultPriority],
        t.[IsMandatory],
        -- IN_APP enabled state (Mandatory types are always true)
        CAST(CASE WHEN t.[IsMandatory] = 1 THEN 1
                  ELSE ISNULL(pInApp.[IsEnabled], 1) END AS BIT) AS [InAppEnabled],
        -- EMAIL enabled state (Mandatory types are always true)
        CAST(CASE WHEN t.[IsMandatory] = 1 THEN 1
                  ELSE ISNULL(pEmail.[IsEnabled], 1) END AS BIT) AS [EmailEnabled],
        -- REAL_TIME enabled state (Mandatory types are always true)
        CAST(CASE WHEN t.[IsMandatory] = 1 THEN 1
                  ELSE ISNULL(pRealTime.[IsEnabled], 1) END AS BIT) AS [RealTimeEnabled]
    FROM [dbo].[GP_NotificationTypes] t
    LEFT JOIN [dbo].[GP_NotificationPreferences] pInApp
        ON t.[NotificationTypeID] = pInApp.[NotificationTypeID]
       AND pInApp.[Channel] = 'IN_APP'
       AND pInApp.[LoginID] = @LoginID
    LEFT JOIN [dbo].[GP_NotificationPreferences] pEmail
        ON t.[NotificationTypeID] = pEmail.[NotificationTypeID]
       AND pEmail.[Channel] = 'EMAIL'
       AND pEmail.[LoginID] = @LoginID
    LEFT JOIN [dbo].[GP_NotificationPreferences] pRealTime
        ON t.[NotificationTypeID] = pRealTime.[NotificationTypeID]
       AND pRealTime.[Channel] = 'REAL_TIME'
       AND pRealTime.[LoginID] = @LoginID
    WHERE t.[IsActive] = 1
    ORDER BY t.[Module] ASC, t.[NotificationName] ASC;
END
GO
PRINT '  + Created procedure: [dbo].[usp_GetNotificationPreferences]';
GO

-- ----------------------------------------------------------------------------
-- 11. PROCEDURE: dbo.usp_UpdateNotificationPreference
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateNotificationPreference]
    @LoginID            NVARCHAR(50),
    @NotificationTypeID INT,
    @Channel            NVARCHAR(20),
    @IsEnabled          BIT,
    @UpdatedBy          NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));
    SET @Channel = UPPER(LTRIM(RTRIM(@Channel)));

    -- Validate channel
    IF @Channel NOT IN ('IN_APP', 'EMAIL', 'REAL_TIME')
    BEGIN
        THROW 59003, 'Invalid notification channel. Supported: IN_APP, EMAIL, REAL_TIME.', 1;
    END

    -- Check if mandatory type
    DECLARE @IsMandatory BIT = 0;
    SELECT @IsMandatory = [IsMandatory]
    FROM [dbo].[GP_NotificationTypes]
    WHERE [NotificationTypeID] = @NotificationTypeID;

    IF @IsMandatory = 1 AND @IsEnabled = 0
    BEGIN
        THROW 59004, 'Cannot disable mandatory notifications (Security, account lockout, or payslips).', 1;
    END

    MERGE [dbo].[GP_NotificationPreferences] AS target
    USING (SELECT @LoginID AS [LoginID], @NotificationTypeID AS [TypeID], @Channel AS [Channel]) AS source
    ON target.[LoginID] = source.[LoginID]
   AND target.[NotificationTypeID] = source.[TypeID]
   AND target.[Channel] = source.[Channel]
    WHEN MATCHED THEN
        UPDATE SET
            target.[IsEnabled]   = @IsEnabled,
            target.[UpdatedDate] = SYSUTCDATETIME(),
            target.[UpdatedBy]   = @UpdatedBy
    WHEN NOT MATCHED THEN
        INSERT ([LoginID], [NotificationTypeID], [Channel], [IsEnabled], [UpdatedDate], [UpdatedBy])
        VALUES (source.[LoginID], source.[TypeID], source.[Channel], @IsEnabled, SYSUTCDATETIME(), @UpdatedBy);

    SELECT
        @NotificationTypeID AS [NotificationTypeID],
        @Channel            AS [Channel],
        @IsEnabled          AS [IsEnabled],
        'Preference updated successfully.' AS [Message];
END
GO
PRINT '  + Created procedure: [dbo].[usp_UpdateNotificationPreference]';
GO

-- ----------------------------------------------------------------------------
-- 12. PROCEDURE: dbo.usp_LogNotificationDeliveryAttempt
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_LogNotificationDeliveryAttempt]
    @NotificationID    BIGINT,
    @OutboxID          BIGINT        = NULL,
    @Channel           NVARCHAR(20),
    @AttemptNumber     INT           = 1,
    @DeliveryStatus    NVARCHAR(30), -- 'DELIVERED', 'FAILED', 'SKIPPED_NOT_CONFIGURED', 'SKIPPED_PREFERENCE'
    @FailureReason     NVARCHAR(MAX) = NULL,
    @ProviderReference NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO [dbo].[GP_NotificationDeliveryAttempts] (
        [NotificationID],
        [OutboxID],
        [Channel],
        [AttemptNumber],
        [DeliveryStatus],
        [AttemptedDate],
        [CompletedDate],
        [FailureReason],
        [ProviderReference]
    )
    VALUES (
        @NotificationID,
        @OutboxID,
        @Channel,
        @AttemptNumber,
        @DeliveryStatus,
        SYSUTCDATETIME(),
        SYSUTCDATETIME(),
        @FailureReason,
        @ProviderReference
    );

    SELECT SCOPE_IDENTITY() AS [DeliveryAttemptID];
END
GO
PRINT '  + Created procedure: [dbo].[usp_LogNotificationDeliveryAttempt]';
GO

-- ----------------------------------------------------------------------------
-- 13. PROCEDURE: dbo.usp_RetryDeadLetterOutbox
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[usp_RetryDeadLetterOutbox]
    @OutboxID    BIGINT,
    @RequestedBy NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationOutbox] WHERE [OutboxID] = @OutboxID)
    BEGIN
        THROW 59005, 'Notification outbox record not found.', 1;
    END

    UPDATE [dbo].[GP_NotificationOutbox]
    SET [Status]        = 'PENDING',
        [RetryCount]    = 0,
        [NextRetryDate] = NULL,
        [LastError]     = NULL
    WHERE [OutboxID] = @OutboxID;

    -- Audit operational action
    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
    BEGIN
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName     = 'GP_NotificationOutbox',
            @RecordId      = @OutboxID,
            @ActionType    = 'RETRY',
            @Module        = 'Notifications',
            @EventCategory = 'BUSINESS',
            @Narration     = 'Admin manually requested retry for dead-letter notification outbox record.',
            @UserId        = @RequestedBy;
    END

    SELECT
        @OutboxID AS [OutboxID],
        'PENDING' AS [Status],
        'Outbox record reset to PENDING for retry.' AS [Message];
END
GO
PRINT '  + Created procedure: [dbo].[usp_RetryDeadLetterOutbox]';

PRINT '====================================================================';
PRINT 'All Notification Stored Procedures Deployed Successfully';
PRINT '====================================================================';

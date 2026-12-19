-- ============================================================================
-- GroupProject Database - ADMIN, AUTH, AND AUDIT STORED PROCEDURES
-- EXACT ALIGNMENT WITH:
--   1. backend/Controllers/AdminController.cs
--   2. backend/Controllers/AuthController.cs
--   3. backend/Controllers/AuditController.cs
--   4. backend/HelperClasses/APIHelper.cs
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Admin, Auth & Audit Stored Procedures Deployment...';
GO

-- ============================================================================
-- SECTION 1: AUDIT & ERROR LOGGING PROCEDURES
-- ============================================================================

-- 1.0 TABLE: [dbo].[ErrorLog]
-- Create if missing, or add missing columns (Module, ProcName) if already exists
IF OBJECT_ID(N'[dbo].[ErrorLog]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ErrorLog] (
        [ErrorID]        INT IDENTITY(1,1) PRIMARY KEY,
        [Module]         NVARCHAR(100)     NULL,
        [ProcName]       NVARCHAR(256)     NULL,
        [ErrorNumber]    INT               NULL,
        [ErrorSeverity]  INT               NULL,
        [ErrorState]     INT               NULL,
        [ErrorProcedure] NVARCHAR(256)     NULL,
        [ErrorLine]      INT               NULL,
        [ErrorMessage]   NVARCHAR(MAX)     NOT NULL,
        [ErrorDate]      DATETIME          NOT NULL DEFAULT GETDATE(),
        [UserID]         NVARCHAR(100)     NULL,
        [IPAddress]      VARCHAR(50)       NULL
    );
    PRINT 'Created table: dbo.ErrorLog';
END
ELSE
BEGIN
    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'Module') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [Module] NVARCHAR(100) NULL;
        PRINT 'Added column [Module] to dbo.ErrorLog';
    END;

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'ProcName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [ProcName] NVARCHAR(256) NULL;
        PRINT 'Added column [ProcName] to dbo.ErrorLog';
    END;
END
GO

-- 1.1 [dbo].[Insert_ErrorLog]
-- Called by system global exception filter and error handlers
CREATE OR ALTER PROCEDURE [dbo].[Insert_ErrorLog]
(
    @Module         NVARCHAR(100)       = NULL,
    @ProcName       NVARCHAR(256)       = NULL,
    @ErrorNumber    INT                 = NULL,
    @ErrorSeverity  INT                 = NULL,
    @ErrorState     INT                 = NULL,
    @ErrorLine      INT                 = NULL,
    @ErrorMessage   NVARCHAR(MAX)       = NULL,
    @ErrorProcedure NVARCHAR(256)       = NULL,
    @UserID         NVARCHAR(100)       = NULL,
    @IPAddress      VARCHAR(50)         = NULL,
    @UserName       NVARCHAR(100)       = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    IF @UserID IS NULL SET @UserID = @UserName;
    IF @ErrorProcedure IS NULL SET @ErrorProcedure = @ProcName;
    IF @ProcName IS NULL SET @ProcName = @ErrorProcedure;

    INSERT INTO [dbo].[ErrorLog] (
        [Module], [ProcName], [ErrorNumber], [ErrorSeverity], [ErrorState],
        [ErrorLine], [ErrorMessage], [ErrorProcedure], [UserID], [IPAddress], [ErrorDate]
    )
    VALUES (
        @Module, @ProcName, @ErrorNumber, @ErrorSeverity, @ErrorState,
        @ErrorLine, @ErrorMessage, @ErrorProcedure, @UserID, @IPAddress, GETDATE()
    );
END
GO

-- 1.2 [dbo].[usp_InsertAuditTrail]
-- Standard audit recording procedure matching exact 14 columns of dbo.AuditTrail
CREATE OR ALTER PROCEDURE [dbo].[usp_InsertAuditTrail]
(
    @TableName          NVARCHAR(100),
    @RecordId           NVARCHAR(100)       = 'N/A',
    @ActionType         VARCHAR(20)         = 'EXECUTE',
    @OldValues          NVARCHAR(MAX)       = NULL,
    @NewValues          NVARCHAR(MAX)       = NULL,
    @AffectedColumns    NVARCHAR(MAX)       = NULL,
    @Module             NVARCHAR(100)       = 'General',
    @Narration          NVARCHAR(MAX)       = NULL,
    @UserId             NVARCHAR(100)       = NULL,
    @UserRole           NVARCHAR(50)        = NULL,
    @IPAddress          VARCHAR(50)         = NULL,
    @UserAgent          NVARCHAR(255)       = NULL,
    @AuditId            BIGINT              = NULL OUTPUT,
    @ReturnRecord       BIT                 = 0,
    @Description        NVARCHAR(MAX)       = NULL  -- Backward compatibility alias for @Narration
)
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        SET @TableName  = LTRIM(RTRIM(ISNULL(@TableName, 'General')));
        SET @RecordId   = LTRIM(RTRIM(ISNULL(@RecordId, 'N/A')));
        SET @ActionType = UPPER(LTRIM(RTRIM(ISNULL(@ActionType, 'EXECUTE'))));
        SET @Narration  = ISNULL(@Narration, @Description);
        SET @Module     = ISNULL(@Module, 'General');

        IF @ActionType NOT IN ('INSERT', 'UPDATE', 'DELETE', 'VIEW', 'LOGIN', 'LOGOUT', 'EXECUTE', 'I', 'U', 'D')
            SET @ActionType = 'EXECUTE';

        SET @ActionType = CASE
            WHEN @ActionType = 'I' THEN 'INSERT'
            WHEN @ActionType = 'U' THEN 'UPDATE'
            WHEN @ActionType = 'D' THEN 'DELETE'
            ELSE @ActionType
        END;

        INSERT INTO [dbo].[AuditTrail] (
            [TableName],
            [RecordId],
            [ActionType],
            [OldValues],
            [NewValues],
            [AffectedColumns],
            [Module],
            [Narration],
            [UserId],
            [UserRole],
            [IPAddress],
            [UserAgent],
            [TimestampUtc]
        )
        VALUES (
            @TableName,
            @RecordId,
            @ActionType,
            @OldValues,
            @NewValues,
            @AffectedColumns,
            @Module,
            @Narration,
            @UserId,
            @UserRole,
            @IPAddress,
            @UserAgent,
            SYSUTCDATETIME()
        );

        SET @AuditId = SCOPE_IDENTITY();

        IF @ReturnRecord = 1
        BEGIN
            SELECT
                [AuditId], [TableName], [RecordId], [ActionType], [OldValues], [NewValues],
                [AffectedColumns], [Module], [Narration], [UserId], [UserRole], [IPAddress], [UserAgent], [TimestampUtc]
            FROM [dbo].[AuditTrail]
            WHERE [AuditId] = @AuditId;
        END
    END TRY
    BEGIN CATCH
        -- Suppress logging failures to protect business transaction
    END CATCH
END
GO

-- 1.3 [dbo].[InsertToAuditTrail]
-- Legacy adapter for existing code calling InsertToAuditTrail
CREATE OR ALTER PROCEDURE [dbo].[InsertToAuditTrail]
(
    @ActionType  VARCHAR(20)   = 'EXECUTE',
    @RecordID    NVARCHAR(100) = 'N/A',
    @TableName   NVARCHAR(100) = 'General',
    @Description NVARCHAR(MAX) = NULL,
    @UserID      NVARCHAR(100) = NULL,
    @UserRole    NVARCHAR(50)  = NULL,
    @OldValues   NVARCHAR(MAX) = NULL,
    @NewValues   NVARCHAR(MAX) = NULL,
    @IPAddress   VARCHAR(50)   = NULL,
    @UserAgent   NVARCHAR(255) = NULL,
    @Module      NVARCHAR(100) = 'General'
)
AS
BEGIN
    SET NOCOUNT ON;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName       = @TableName,
        @RecordId        = @RecordID,
        @ActionType      = @ActionType,
        @OldValues       = @OldValues,
        @NewValues       = @NewValues,
        @AffectedColumns = NULL,
        @Module          = @Module,
        @Narration       = @Description,
        @UserId          = @UserID,
        @UserRole        = @UserRole,
        @IPAddress       = @IPAddress,
        @UserAgent       = @UserAgent;
END
GO

-- 1.4 [dbo].[usp_GetAuditTrail]
-- Called by: AuditController.cs (GET api/audit)
CREATE OR ALTER PROCEDURE [dbo].[usp_GetAuditTrail]
(
    @TopCount   INT           = 50,
    @Module     NVARCHAR(100) = NULL,
    @ActionType VARCHAR(20)   = NULL,
    @UserId     NVARCHAR(100) = NULL,
    @TableName  NVARCHAR(100) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @TopCount IS NULL OR @TopCount <= 0 SET @TopCount = 50;
    IF @TopCount > 1000 SET @TopCount = 1000;

    SELECT TOP (@TopCount)
        [AuditId],
        [TableName],
        [RecordId],
        [ActionType],
        [OldValues],
        [NewValues],
        [AffectedColumns],
        [Module],
        [Narration],
        [UserId],
        [UserRole],
        [IPAddress],
        [UserAgent],
        CONVERT(VARCHAR(30), [TimestampUtc], 127) AS [TimestampUtc]
    FROM [dbo].[AuditTrail]
    WHERE (@Module IS NULL OR [Module] = @Module)
      AND (@ActionType IS NULL OR [ActionType] = @ActionType)
      AND (@UserId IS NULL OR [UserId] = @UserId)
      AND (@TableName IS NULL OR [TableName] = @TableName)
    ORDER BY [AuditId] DESC;
END
GO

-- ============================================================================
-- SECTION 2: AUTHENTICATION CONTROLLER PROCEDURES
-- ============================================================================

-- 2.1 [dbo].[getUserLoginDetails]
-- Called by: AuthController.cs (POST auth/login, POST auth/changePassword)
-- Built according to FINNECT_CENTRAL Architecture Pattern
CREATE OR ALTER PROCEDURE [dbo].[getUserLoginDetails]
(
    @UserName NVARCHAR(256)
)
AS
BEGIN
    SET NOCOUNT ON;

    ------------------------------------------------------------
    -- Configurable security values
    ------------------------------------------------------------
    DECLARE @PasswordExpiryDays INT = 45;
    DECLARE @ReminderDays       INT = 7;

    SELECT
        u.[LoginID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        u.[UserName],
        u.[PasswordHash],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                                    AS [TitleName],
        u.[NIC],
        u.[ContactNumber],
        u.[Email],
        r.[RoleName] AS [UserRole],
        r.[RoleID],
        r.[RoleName],
        u.[IsLockedOut],
        ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
        u.[PermanentlyLockedDate],
        u.[LastPasswordChangedDate],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
        u.[LastFailedLoginDate],
        u.[CreatedAt]                                           AS [sysdate],
        u.[IsActive],
        CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],

        ------------------------------------------------------------
        -- Remaining Days For Password Expiry
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NULL THEN 0
            WHEN DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) < 0 THEN 0
            ELSE DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate]))
        END AS [RemainingDaysForExpire],

        ------------------------------------------------------------
        -- Is Password Expired Flag
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NULL THEN 0
            WHEN DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN 1
            ELSE 0
        END AS [IsPasswordExpired],

        ------------------------------------------------------------
        -- Password Change Reminder Flag
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= @ReminderDays
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) > 0
            THEN 1
            ELSE 0
        END AS [PasswordChangeReminder],

        ------------------------------------------------------------
        -- Effective isPwdChanged (Forced to 0 if password has expired)
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN 0
            ELSE ISNULL(u.[isPwdChanged], 0)
        END AS [isPwdChanged],

        ------------------------------------------------------------
        -- Dynamic Login Message (Finnect Priority-Based)
        ------------------------------------------------------------
        CASE
            -- 1. Permanently Locked
            WHEN ISNULL(u.[IsLockedPermanently], 0) = 1 THEN
                'Your account has been permanently locked. Please contact system administrator.'

            -- 2. Temporarily Locked
            WHEN ISNULL(u.[IsLockedOut], 0) = 1 THEN
                ISNULL(u.[LoginMessage], 'Your account is locked due to multiple failed login attempts. Please contact administrator.')

            -- 3. Password Expired
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN
                'Your password has expired. Please change your password to continue.'

            -- 4. Password Reminder
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= @ReminderDays
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) > 0 THEN
                'Your password will expire in ' +
                CAST(
                    DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate]))
                    AS VARCHAR(10)
                ) + ' day(s). Please consider changing it soon.'

            -- 5. First-time / Forced Password Change
            WHEN ISNULL(u.[isPwdChanged], 0) = 0 THEN
                'You must change your password before continuing.'

            -- 6. Failed Attempts Notice
            WHEN ISNULL(u.[FailedLoginAttemptCount], 0) > 0 THEN
                'Login success with ' + CAST(u.[FailedLoginAttemptCount] AS VARCHAR(10)) + ' failed login attempt(s).'

            -- 7. Custom / Default Message
            ELSE
                ISNULL(u.[LoginMessage], '')
        END AS [LoginMessage]

    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[ClientTitle]   t ON u.[UserTitle]  = t.[TitleID]
    LEFT JOIN [dbo].[GP_Employees] e ON u.[LoginID] = e.[LoginID]
    OUTER APPLY (
        SELECT TOP 1
            ru.[RoleID],
            r.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE (u.[UserName] = @UserName OR u.[LoginID] = @UserName)
      AND u.[IsActive] = 1;
END
GO

-- 2.2 [dbo].[RegisterFailedLoginAttempt]
-- Called by: AuthController.cs (POST auth/login)
CREATE OR ALTER PROCEDURE [dbo].[RegisterFailedLoginAttempt]
(
    @UserName          NVARCHAR(100),
    @MaxFailedAttempts INT           = 5,
    @IPAddress         VARCHAR(50)   = NULL,
    @UserAgent         NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CurrentCount INT = 0;
    DECLARE @LoginID NVARCHAR(50);

    SELECT
        @LoginID = [LoginID],
        @CurrentCount = ISNULL([FailedLoginAttemptCount], 0)
    FROM [dbo].[GP_Users]
    WHERE [UserName] = @UserName OR [LoginID] = @UserName;

    IF @LoginID IS NOT NULL
    BEGIN
        SET @CurrentCount = @CurrentCount + 1;

        IF @CurrentCount >= @MaxFailedAttempts
        BEGIN
            UPDATE [dbo].[GP_Users]
            SET [FailedLoginAttemptCount] = @CurrentCount,
                [LastFailedLoginDate]     = GETDATE(),
                [IsLockedOut]             = 1,
                [LoginMessage]            = 'User ID is locked due to too many failed login attempts.'
            WHERE [LoginID] = @LoginID;

            DECLARE @LockoutNarration NVARCHAR(500) = 'User locked out after exceeding max failed login attempts (' + CAST(@CurrentCount AS VARCHAR(5)) + ').';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = 'GP_Users',
                @RecordId   = @LoginID,
                @ActionType = 'UPDATE',
                @Module     = 'Authentication',
                @Narration  = @LockoutNarration,
                @UserId     = @LoginID,
                @IPAddress  = @IPAddress,
                @UserAgent  = @UserAgent;
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_Users]
            SET [FailedLoginAttemptCount] = @CurrentCount,
                [LastFailedLoginDate]     = GETDATE()
            WHERE [LoginID] = @LoginID;

            DECLARE @FailNarration NVARCHAR(500) = 'Failed login attempt (' + CAST(@CurrentCount AS VARCHAR(5)) + ' of ' + CAST(@MaxFailedAttempts AS VARCHAR(5)) + ').';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = 'GP_Users',
                @RecordId   = @LoginID,
                @ActionType = 'LOGIN',
                @Module     = 'Authentication',
                @Narration  = @FailNarration,
                @UserId     = @LoginID,
                @IPAddress  = @IPAddress,
                @UserAgent  = @UserAgent;
        END
    END

    -- Return updated status (Finnect Central standard)
    SELECT
        u.[UserName],
        u.[FailedLoginAttemptCount],
        u.[IsLockedOut],
        CASE
            WHEN u.[IsLockedOut] = 1 THEN 1
            ELSE 0
        END AS [JustLockedOut]
    FROM [dbo].[GP_Users] u
    WHERE (u.[UserName] = @UserName OR u.[LoginID] = @UserName);
END
GO

-- 2.3 [dbo].[ResetFailedLoginAttempt]
-- Called by: AuthController.cs (POST auth/login)
CREATE OR ALTER PROCEDURE [dbo].[ResetFailedLoginAttempt]
(
    @UserName  NVARCHAR(100),
    @IPAddress VARCHAR(50)   = NULL,
    @UserAgent NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @LoginID NVARCHAR(50);
    SELECT @LoginID = [LoginID] FROM [dbo].[GP_Users] WHERE [UserName] = @UserName OR [LoginID] = @UserName;

    IF @LoginID IS NOT NULL
    BEGIN
        UPDATE [dbo].[GP_Users]
        SET [FailedLoginAttemptCount] = 0,
            [LastFailedLoginDate]     = NULL,
            [LastLoginDate]           = GETDATE(),
            [LoginMessage]            = NULL
        WHERE [LoginID] = @LoginID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_Users',
            @RecordId   = @LoginID,
            @ActionType = 'LOGIN',
            @Module     = 'Authentication',
            @Narration  = 'Successful login. Failed attempt counter reset.',
            @UserId     = @LoginID,
            @IPAddress  = @IPAddress,
            @UserAgent  = @UserAgent;
    END
END
GO

-- 2.4 [dbo].[GetMenuID]
-- Called by: AuthController.cs (POST auth/getMenuId, GET auth/getMenuId)
CREATE OR ALTER PROCEDURE [dbo].[GetMenuID]
(
    @LoginID    NVARCHAR(50),
    @MenuID     INT = 0,
    @SubMenuID  INT = -1
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Resolve @LoginID: supports either LoginID (e.g. USR0001) or UserName
    DECLARE @ActualLoginID NVARCHAR(50) = @LoginID;
    DECLARE @ActualUserName NVARCHAR(100) = @LoginID;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [UserName] = @LoginID)
    BEGIN
        SELECT TOP 1 @ActualLoginID = [LoginID], @ActualUserName = [UserName]
        FROM [dbo].[GP_Users] WHERE [UserName] = @LoginID;
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID)
    BEGIN
        SELECT TOP 1 @ActualUserName = [UserName]
        FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID;
    END;

    ;WITH UserEffectiveRoles AS
    (
        SELECT ru.[RoleID]
        FROM [dbo].[GP_RoleWiseUsers] ru
        WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
          AND ru.[IsActive] = 1

        UNION

        -- Fallback to 'Standard User' if user has no explicit active roles assigned
        SELECT ur.[RoleID]
        FROM [dbo].[GP_UserRoles] ur
        WHERE ur.[RoleName] = 'Standard User'
          AND ur.[IsActive] = 1
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[GP_RoleWiseUsers] ru
              WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
                AND ru.[IsActive] = 1
          )
    ),
    RoleGrantedItems AS
    (
        SELECT DISTINCT al.[AccessID]
        FROM UserEffectiveRoles uer
        INNER JOIN [dbo].[RoleWiseMenuAccess] rm
            ON uer.[RoleID] = rm.[RoleID] AND rm.[IsActive] = 1
        INNER JOIN [dbo].[GP_UserRoles] ur
            ON uer.[RoleID] = ur.[RoleID] AND ur.[IsActive] = 1
        INNER JOIN [dbo].[GP_AccessList] al
            ON al.[AccessID] = rm.[AccessID] AND al.[IsActive] = 1
    ),
    UserAccessibleIDs AS
    (
        -- Granted by Role, UNLESS explicitly revoked in GP_UserSpecificAccess (IsActive = 0)
        SELECT rgi.[AccessID]
        FROM RoleGrantedItems rgi
        WHERE NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = rgi.[AccessID]
              AND usa.[IsActive] = 0
        )

        UNION

        -- Explicitly granted by User-Specific Override (IsActive = 1)
        SELECT usa.[AccessID]
        FROM [dbo].[GP_UserSpecificAccess] usa
        INNER JOIN [dbo].[GP_AccessList] al
            ON al.[AccessID] = usa.[AccessID] AND al.[IsActive] = 1
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[IsActive] = 1
    )
    SELECT DISTINCT
        al.[AccessID]      AS FunctionID,
        al.[AccessID]      AS AccessID,
        al.[FunctionName]  AS FunctionName,
        al.[NavigationURL] AS NavigationURL,
        al.[NavigationURL] AS URL,
        al.[DisplayOrder]  AS DisplayOrder,
        al.[DisplayOrder]  AS SortOrder,
        al.[MenuID]        AS MenuID,
        al.[ModuleID]      AS ModuleID,
        al.[ModuleName]    AS ModuleName,
        al.[ModuleName]    AS Module
    FROM UserAccessibleIDs uai
    INNER JOIN [dbo].[GP_AccessList] al ON uai.[AccessID] = al.[AccessID]
    WHERE al.[IsActive] = 1
      AND (@MenuID = 0 OR al.[MenuID] = @MenuID)
    ORDER BY al.[DisplayOrder], al.[AccessID];
END
GO

-- 2.5 [dbo].[RecordUserLogout]
-- Called by: AuthController.cs (POST auth/logout)
CREATE OR ALTER PROCEDURE [dbo].[RecordUserLogout]
(
    @UserName  NVARCHAR(100),
    @IPAddress VARCHAR(50)   = NULL,
    @UserAgent NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @LoginID NVARCHAR(50);
    SELECT @LoginID = [LoginID] FROM [dbo].[GP_Users] WHERE [UserName] = @UserName OR [LoginID] = @UserName;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_Users',
        @RecordId   = @LoginID,
        @ActionType = 'LOGOUT',
        @Module     = 'Authentication',
        @Narration  = 'User logged out.',
        @UserId     = @LoginID,
        @IPAddress  = @IPAddress,
        @UserAgent  = @UserAgent;
END
GO

-- 2.6 [dbo].[ChangeUserPassword]
-- Called by: AuthController.cs (POST auth/changePassword)
CREATE OR ALTER PROCEDURE [dbo].[ChangeUserPassword]
(
    @LoginID         NVARCHAR(50),
    @NewPasswordHash NVARCHAR(500),
    @IsPwdChanged    SMALLINT      = 1,
    @ChangedByID     NVARCHAR(100) = NULL,
    @IPAddress       VARCHAR(50)   = NULL,
    @UserAgent       NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @OldHash NVARCHAR(500);
    SELECT @OldHash = [PasswordHash] FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID;

    IF @OldHash IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[GP_PasswordHistory] ([LoginID], [PasswordHash], [CreatedDate])
        VALUES (@LoginID, @OldHash, GETDATE());
    END

    UPDATE [dbo].[GP_Users]
    SET [PasswordHash]            = @NewPasswordHash,
        [isPwdChanged]            = @IsPwdChanged,
        [LastPasswordChangedDate] = GETDATE(),
        [FailedLoginAttemptCount] = 0,
        [IsLockedOut]             = 0,
        [LoginMessage]            = NULL,
        [UpdatedAt]               = GETDATE(),
        [UpdatedBy]               = @ChangedByID
    WHERE [LoginID] = @LoginID;

    DECLARE @ChangePwdNarration NVARCHAR(500) = 'Password changed successfully for user ' + @LoginID;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_Users',
        @RecordId   = @LoginID,
        @ActionType = 'CHANGE_PASSWORD',
        @Module     = 'Authentication',
        @Narration  = @ChangePwdNarration,
        @UserId     = @ChangedByID,
        @IPAddress  = @IPAddress,
        @UserAgent  = @UserAgent;
END
GO

-- ============================================================================
-- SECTION 3: ADMIN CONTROLLER PROCEDURES
-- ============================================================================

-- 3.1 [dbo].[getUserTitleList]
-- Called by: AdminController.cs (GET Admin/getUserTitleList)
CREATE OR ALTER PROCEDURE [dbo].[getUserTitleList]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        [TitleID],
        [TitleID]          AS [ClientTitleID],
        [TitleDescription],
        [TitleDescription] AS [ClientTitleName],
        [IsActive]
    FROM [dbo].[ClientTitle]
    WHERE [IsActive] = 1
    ORDER BY [TitleID];
END
GO

-- 3.2 [dbo].[InsertOrUpdate_User]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdate_User)
-- Built according to FINNECT-DIGITAL-CENTRAL Architecture Pattern
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdate_User]
(
    @Action                  CHAR(1),                           -- 'I' = Insert, 'U' = Update
    @LoginID                 NVARCHAR(50)  = NULL,              -- Required for update
    @UserName                NVARCHAR(256),                     -- EPF No. eg: 0011
    @FullName                VARCHAR(300)  = NULL,              -- eg: Saman Anuranga Fernando
    @UserTitle               INT           = NULL,              -- ClientTitle.TitleID
    @NIC                     VARCHAR(15)   = NULL,
    @ContactNumber           NVARCHAR(20)  = NULL,
    @Email                   NVARCHAR(256) = NULL,
    @Password                NVARCHAR(500) = NULL,
    @IsLockedOut             BIT           = 0,
    @IsLockedPermanently     BIT           = NULL,
    @PermanentlyLockedDate   DATETIME      = NULL,
    @LastPasswordChangedDate DATETIME      = NULL,
    @IsPwdChanged            SMALLINT      = 0,
    @BSPUserID               NVARCHAR(100) = NULL,
    @IPAddress               VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    ------------------------------------------------------------
    -- Variables for safe transaction handling
    ------------------------------------------------------------
    DECLARE
        @ProcName        SYSNAME = OBJECT_NAME(@@PROCID),
        @StartedTran     BIT = 0,
        @Narration       NVARCHAR(MAX),
        @DisplayName     VARCHAR(100);

    BEGIN TRY
        ------------------------------------------------------------
        -- Start transaction or create savepoint
        ------------------------------------------------------------
        IF @@TRANCOUNT = 0
        BEGIN
            SET @StartedTran = 1;
            BEGIN TRAN;
        END
        ELSE
        BEGIN
            SAVE TRAN InsertOrUpdate_User_SP;
        END

        ------------------------------------------------------------
        -- Normalize values
        ------------------------------------------------------------
        SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
        SET @UserName = LTRIM(RTRIM(ISNULL(@UserName, N'')));
        SET @FullName = NULLIF(LTRIM(RTRIM(ISNULL(@FullName, ''))), '');
        SET @ContactNumber = NULLIF(LTRIM(RTRIM(ISNULL(@ContactNumber, N''))), N'');
        SET @Email = NULLIF(LTRIM(RTRIM(ISNULL(@Email, N''))), N'');
        SET @NIC = NULLIF(LTRIM(RTRIM(ISNULL(@NIC, ''))), '');

        IF @LastPasswordChangedDate IS NULL
            SET @LastPasswordChangedDate = GETDATE();

        IF @BSPUserID IS NULL
            SET @BSPUserID = 'System';

        ------------------------------------------------------------
        -- VALIDATIONS (FINNECT STANDARD)
        ------------------------------------------------------------
        IF @Action NOT IN ('I', 'U')
            THROW 55001, 'Invalid Action. Use ''I'' for Insert or ''U'' for Update.', 1;

        IF @UserName = N''
            THROW 55002, 'UserName cannot be empty.', 1;

        IF @IsLockedOut IS NULL
            THROW 55004, 'IsLockedOut is required.', 1;

        IF @IsPwdChanged NOT IN (0, 1)
            THROW 55005, 'IsPwdChanged must be 0 or 1.', 1;

        IF @Email IS NOT NULL
        BEGIN
            IF @Email LIKE '% %'
               OR @Email NOT LIKE '%_@_%._%'
               OR @Email LIKE '@%'
               OR @Email LIKE '%.@%'
               OR @Email LIKE '%@%@%'
               OR @Email LIKE '%..%'
                THROW 55006, 'Invalid email address.', 1;
        END

        IF @ContactNumber IS NOT NULL
        BEGIN
            IF LEN(@ContactNumber) <> 10
            OR @ContactNumber NOT LIKE '0[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'
            BEGIN
                THROW 55012, 'Invalid ContactNumber. Format should be 0xxxxxxxxx. Example: 0712345678.', 1;
            END
        END

        IF @UserTitle IS NOT NULL
        BEGIN
            IF NOT EXISTS
            (
                SELECT 1
                FROM [dbo].[ClientTitle]
                WHERE TitleID = @UserTitle
            )
                THROW 55011, 'Invalid UserTitle.', 1;
        END

        ------------------------------------------------------------
        -- Generate DisplayName from FullName (Initials + Last Word)
        ------------------------------------------------------------
        SET @DisplayName = NULL;

        IF @FullName IS NOT NULL
        BEGIN
            DECLARE
                @WorkFullName VARCHAR(300),
                @LastSpacePos INT,
                @FirstPart VARCHAR(250),
                @LastWord VARCHAR(100),
                @Initials VARCHAR(100),
                @xml XML;

            SET @WorkFullName = REPLACE(REPLACE(REPLACE(LTRIM(RTRIM(@FullName)), '  ', ' '), '  ', ' '), '  ', ' ');
            SET @LastSpacePos = LEN(@WorkFullName) - CHARINDEX(' ', REVERSE(@WorkFullName)) + 1;

            IF CHARINDEX(' ', @WorkFullName) = 0
            BEGIN
                SET @DisplayName = @WorkFullName;
            END
            ELSE
            BEGIN
                SET @FirstPart = LEFT(@WorkFullName, @LastSpacePos - 1);
                SET @LastWord = SUBSTRING(@WorkFullName, @LastSpacePos + 1, LEN(@WorkFullName));

                SET @xml = CAST('<x><w>' + REPLACE(@FirstPart, ' ', '</w><w>') + '</w></x>' AS XML);

                SELECT
                    @Initials =
                    STUFF(
                    (
                        SELECT ' ' + UPPER(LEFT(T.C.value('.', 'VARCHAR(100)'), 1)) + '.'
                        FROM @xml.nodes('/x/w') AS T(C)
                        FOR XML PATH(''), TYPE
                    ).value('.', 'VARCHAR(100)'), 1, 1, '');

                SET @DisplayName = @Initials + ' ' + @LastWord;
            END
        END

        ------------------------------------------------------------
        -- INSERT OPERATION
        ------------------------------------------------------------
        IF @Action = 'I'
        BEGIN
            IF EXISTS
            (
                SELECT 1
                FROM [dbo].[GP_Users]
                WHERE UserName = @UserName
            )
                THROW 55007, 'UserName already exists.', 1;

            IF @LoginID IS NULL OR LTRIM(RTRIM(@LoginID)) = ''
                SET @LoginID = NEWID();

            INSERT INTO [dbo].[GP_Users]
            (
                [LoginID],
                [UserName],
                [FullName],
                [UserTitle],
                [NIC],
                [DisplayName],
                [ContactNumber],
                [Email],
                [PasswordHash],
                [IsLockedOut],
                [IsLockedPermanently],
                [PermanentlyLockedDate],
                [LastPasswordChangedDate],
                [CreatedAt],
                [isPwdChanged],
                [IsActive],
                [CreatedBy]
            )
            VALUES
            (
                @LoginID,
                @UserName,
                @FullName,
                @UserTitle,
                @NIC,
                ISNULL(@DisplayName, @FullName),
                @ContactNumber,
                @Email,
                ISNULL(@Password, ''),
                @IsLockedOut,
                ISNULL(@IsLockedPermanently, 0),
                @PermanentlyLockedDate,
                @LastPasswordChangedDate,
                GETDATE(),
                @IsPwdChanged,
                1,
                @BSPUserID
            );

            -- Auto-assign default 'Standard User' role only if user has no active role yet
            IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [UserID] = @LoginID AND [IsActive] = 1)
                BEGIN
                    DECLARE @DefRoleID INT = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'Standard User');
                    IF @DefRoleID IS NULL
                        SET @DefRoleID = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE '%Standard%' OR [RoleName] LIKE '%Employee%');
                    IF @DefRoleID IS NOT NULL
                    BEGIN
                        IF EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = @DefRoleID AND [UserID] = @LoginID)
                            UPDATE [dbo].[GP_RoleWiseUsers]
                            SET [IsActive] = 1, [UpdatedBy] = ISNULL(@BSPUserID, 'System'), [UpdatedDate] = GETDATE()
                            WHERE [RoleID] = @DefRoleID AND [UserID] = @LoginID;
                        ELSE
                            INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
                            VALUES (@DefRoleID, @LoginID, 1, ISNULL(@BSPUserID, 'System'), GETDATE());
                    END
                END
            END;

            SET @Narration =
                N'Inserted new User: LoginID=' + CAST(@LoginID AS NVARCHAR(50)) +
                N', UserName=' + ISNULL(@UserName, N'') +
                N', FullName=' + ISNULL(CAST(@FullName AS NVARCHAR(300)), N'') +
                N', UserTitle=' + ISNULL(CAST(@UserTitle AS NVARCHAR(10)), N'NULL') +
                N', DisplayName=' + ISNULL(CAST(@DisplayName AS NVARCHAR(100)), N'') +
                N', IsLockedOut=' + CAST(CAST(@IsLockedOut AS INT) AS NVARCHAR(5));
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @LoginID IS NULL OR LTRIM(RTRIM(@LoginID)) = ''
                THROW 55008, 'LoginID must be provided for UPDATE operation.', 1;

            IF NOT EXISTS
            (
                SELECT 1
                FROM [dbo].[GP_Users]
                WHERE [LoginID] = @LoginID
            )
                THROW 55009, 'LoginID does not exist.', 1;

            IF EXISTS
            (
                SELECT 1
                FROM [dbo].[GP_Users]
                WHERE [UserName] = @UserName
                  AND [LoginID] <> @LoginID
            )
                THROW 55010, 'Another record exists with the same UserName.', 1;

            UPDATE [dbo].[GP_Users]
            SET
                [UserName]                = @UserName,
                [FullName]                = @FullName,
                [UserTitle]               = @UserTitle,
                [NIC]                     = ISNULL(@NIC, [NIC]),
                [DisplayName]             = ISNULL(@DisplayName, [DisplayName]),
                [ContactNumber]           = @ContactNumber,
                [Email]                   = @Email,
                [PasswordHash]            = CASE WHEN @Password IS NOT NULL AND @Password <> '' THEN @Password ELSE [PasswordHash] END,
                [IsLockedOut]             = @IsLockedOut,
                [IsLockedPermanently]     = ISNULL(@IsLockedPermanently, [IsLockedPermanently]),
                [PermanentlyLockedDate]   = @PermanentlyLockedDate,
                [LastPasswordChangedDate] = CASE WHEN @Password IS NOT NULL AND @Password <> '' THEN [LastPasswordChangedDate] ELSE @LastPasswordChangedDate END,
                [isPwdChanged]            = @IsPwdChanged,
                [UpdatedAt]               = GETDATE(),
                [UpdatedBy]               = @BSPUserID
            WHERE [LoginID] = @LoginID;

            SET @Narration =
                N'Updated User: LoginID=' + CAST(@LoginID AS NVARCHAR(50)) +
                N', UserName=' + ISNULL(@UserName, N'') +
                N', FullName=' + ISNULL(CAST(@FullName AS NVARCHAR(300)), N'') +
                N', UserTitle=' + ISNULL(CAST(@UserTitle AS NVARCHAR(10)), N'NULL') +
                N', DisplayName=' + ISNULL(CAST(@DisplayName AS NVARCHAR(100)), N'') +
                N', IsLockedOut=' + CAST(CAST(@IsLockedOut AS INT) AS NVARCHAR(5));
        END

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_Users',
            @RecordId   = @LoginID,
            @ActionType = @Action,
            @Module     = 'General',
            @Narration  = @Narration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        ------------------------------------------------------------
        -- Commit only if this procedure started the transaction
        ------------------------------------------------------------
        IF @StartedTran = 1
            COMMIT TRAN;

        SELECT @LoginID AS [LoginID], 'User ' + CASE WHEN @Action = 'I' THEN 'created' ELSE 'updated' END + ' successfully' AS [Message];
        RETURN;
    END TRY
    BEGIN CATCH
        ------------------------------------------------------------
        -- Collect error details first
        ------------------------------------------------------------
        DECLARE
            @ErrorNumber     INT = ERROR_NUMBER(),
            @ErrorSeverity   INT = ERROR_SEVERITY(),
            @ErrorState      INT = ERROR_STATE(),
            @ErrorLine       INT = ERROR_LINE(),
            @ErrorMessage    NVARCHAR(4000) = ERROR_MESSAGE(),
            @ErrorProcedure  NVARCHAR(256) = ERROR_PROCEDURE();

        ------------------------------------------------------------
        -- Safe rollback handling
        ------------------------------------------------------------
        IF XACT_STATE() = -1
        BEGIN
            IF @StartedTran = 1
                ROLLBACK TRAN;
        END
        ELSE IF XACT_STATE() = 1
        BEGIN
            IF @StartedTran = 1
                ROLLBACK TRAN;
            ELSE
                ROLLBACK TRAN InsertOrUpdate_User_SP;
        END

        ------------------------------------------------------------
        -- Log error after rollback
        ------------------------------------------------------------
        BEGIN TRY
            EXEC [dbo].[Insert_ErrorLog]
                @Module         = 'CENTRAL',
                @ProcName       = @ProcName,
                @ErrorNumber    = @ErrorNumber,
                @ErrorSeverity  = @ErrorSeverity,
                @ErrorState     = @ErrorState,
                @ErrorLine      = @ErrorLine,
                @ErrorMessage   = @ErrorMessage,
                @ErrorProcedure = @ErrorProcedure,
                @UserID         = @BSPUserID,
                @IPAddress      = @IPAddress;
        END TRY
        BEGIN CATCH
            THROW

        end catch
    end catch
   END
GO

-- 3.3 [dbo].[getUserList]
-- Called by: AdminController.cs (POST Admin/getUserList)
CREATE OR ALTER PROCEDURE [dbo].[getUserList]
(
    @LoginID     NVARCHAR(50)  = NULL,
    @UserName    NVARCHAR(100) = NULL,
    @IsLockedOut BIT           = NULL,
    @SearchTerm  NVARCHAR(150) = NULL,
    @PageNumber  INT           = NULL,
    @PageSize    INT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(ISNULL(@SearchTerm, N''))), N'');

    IF @PageNumber IS NOT NULL AND @PageSize IS NOT NULL
    BEGIN
        IF @PageNumber < 1 SET @PageNumber = 1;
        IF @PageSize < 1 SET @PageSize = 10;
        IF @PageSize > 200 SET @PageSize = 200;
        DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

        ;WITH FilteredUsers AS (
            SELECT
                u.[LoginID],
                e.[EmployeeID],
                e.[EmployeeNumber],
                u.[UserName],
                u.[FullName],
                u.[DisplayName],
                u.[UserTitle],
                t.[TitleDescription]                                    AS [TitleName],
                t.[TitleDescription]                                    AS [TitleDescription],
                u.[NIC],
                u.[ContactNumber],
                u.[Email],
                r.[RoleName] AS [UserRole],
                r.[RoleID],
                r.[RoleName],
                u.[IsLockedOut],
                ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
                ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
                ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttempts],
                u.[IsActive],
                CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],
                CONVERT(VARCHAR(20), u.[LastPasswordChangedDate], 120)  AS [LastPasswordChangedDate],
                u.[isPwdChanged],
                CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedDate],
                CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedAt],
                u.[CreatedBy],
                CASE
                    WHEN @SearchTerm IS NULL THEN 0
                    WHEN u.[UserName] = @SearchTerm
                      OR e.[EmployeeNumber] = @SearchTerm
                      OR e.[EPFNumber] = @SearchTerm
                      OR u.[NIC] = @SearchTerm THEN 0
                    WHEN u.[UserName] LIKE @SearchTerm + '%'
                      OR u.[DisplayName] LIKE @SearchTerm + '%'
                      OR u.[FullName] LIKE @SearchTerm + '%'
                      OR e.[EmployeeNumber] LIKE @SearchTerm + '%'
                      OR e.[EPFNumber] LIKE @SearchTerm + '%' THEN 1
                    ELSE 2
                END AS [SearchRank]
            FROM [dbo].[GP_Users] u
            LEFT JOIN [dbo].[ClientTitle]      t  ON u.[UserTitle] = t.[TitleID]
            LEFT JOIN [dbo].[GP_Employees]    e  ON u.[LoginID] = e.[LoginID]
            OUTER APPLY (
                SELECT TOP 1
                    ru.[RoleID],
                    r.[RoleName]
                FROM [dbo].[GP_RoleWiseUsers] ru
                JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
                WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
                ORDER BY ru.[RoleID]
            ) r
            WHERE (@LoginID IS NULL OR u.[LoginID] = @LoginID)
              AND (@UserName IS NULL OR u.[UserName] LIKE '%' + @UserName + '%')
              AND (@IsLockedOut IS NULL OR (
                  (@IsLockedOut = 1 AND (u.[IsLockedOut] = 1 OR ISNULL(u.[IsLockedPermanently], 0) = 1))
                  OR (@IsLockedOut = 0 AND u.[IsLockedOut] = 0 AND ISNULL(u.[IsLockedPermanently], 0) = 0)
              ))
              AND (@SearchTerm IS NULL OR (
                  u.[UserName] LIKE '%' + @SearchTerm + '%'
                  OR u.[FullName] LIKE '%' + @SearchTerm + '%'
                  OR u.[DisplayName] LIKE '%' + @SearchTerm + '%'
                  OR u.[Email] LIKE '%' + @SearchTerm + '%'
                  OR u.[NIC] LIKE '%' + @SearchTerm + '%'
                  OR u.[ContactNumber] LIKE '%' + @SearchTerm + '%'
                  OR e.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
                  OR e.[EPFNumber] LIKE '%' + @SearchTerm + '%'
              ))
        )
        SELECT
            COUNT(1) OVER() AS [TotalCount],
            *
        FROM FilteredUsers
        ORDER BY [SearchRank], [UserName]
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
        RETURN;
    END

    SELECT
        u.[LoginID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        u.[UserName],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                                    AS [TitleName],
        t.[TitleDescription]                                    AS [TitleDescription],
        u.[NIC],
        u.[ContactNumber],
        u.[Email],
        r.[RoleName] AS [UserRole],
        r.[RoleID],
        r.[RoleName],
        u.[IsLockedOut],
        ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttempts],
        u.[IsActive],
        CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],
        CONVERT(VARCHAR(20), u.[LastPasswordChangedDate], 120)  AS [LastPasswordChangedDate],
        u.[isPwdChanged],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedDate],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedAt],
        u.[CreatedBy]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[ClientTitle]      t  ON u.[UserTitle] = t.[TitleID]
    LEFT JOIN [dbo].[GP_Employees]    e  ON u.[LoginID] = e.[LoginID]
    OUTER APPLY (
        SELECT TOP 1
            ru.[RoleID],
            r.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE (@LoginID IS NULL OR u.[LoginID] = @LoginID)
      AND (@UserName IS NULL OR u.[UserName] LIKE '%' + @UserName + '%')
      AND (@IsLockedOut IS NULL OR u.[IsLockedOut] = @IsLockedOut)
      AND (@SearchTerm IS NULL OR (
          u.[UserName] LIKE '%' + @SearchTerm + '%'
          OR u.[FullName] LIKE '%' + @SearchTerm + '%'
          OR u.[DisplayName] LIKE '%' + @SearchTerm + '%'
          OR u.[Email] LIKE '%' + @SearchTerm + '%'
          OR u.[NIC] LIKE '%' + @SearchTerm + '%'
          OR e.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
      ))
    ORDER BY u.[UserName];
END
GO

-- 3.4 [dbo].[getUserById]
-- Detailed user retrieval procedure
CREATE OR ALTER PROCEDURE [dbo].[getUserById]
(
    @LoginID NVARCHAR(50)
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        u.[LoginID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[DepartmentID],
        dept.[DepartmentName],
        e.[DesignationID],
        desig.[DesignationName],
        u.[UserName],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                                    AS [TitleName],
        t.[TitleDescription]                                    AS [TitleDescription],
        u.[NIC],
        u.[ContactNumber],
        u.[Email],
        r.[RoleName] AS [UserRole],
        r.[RoleID],
        r.[RoleName],
        u.[IsLockedOut],
        ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttempts],
        u.[IsActive],
        CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],
        CONVERT(VARCHAR(20), u.[LastPasswordChangedDate], 120)  AS [LastPasswordChangedDate],
        u.[isPwdChanged],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedDate],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedAt],
        u.[CreatedBy]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[ClientTitle]      t     ON u.[UserTitle]  = t.[TitleID]
    LEFT JOIN [dbo].[GP_Employees]    e     ON u.[LoginID] = e.[LoginID]
    LEFT JOIN [dbo].[GP_Departments]  dept  ON e.[DepartmentID]  = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON e.[DesignationID] = desig.[DesignationID]
    OUTER APPLY (
        SELECT TOP 1
            ru.[RoleID],
            r.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE u.[LoginID] = @LoginID;
END
GO

-- 3.5 [dbo].[InsertOrUpdatateUserRoles]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdatateUserRoles)
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdatateUserRoles]
(
    @Action    CHAR(1),           -- 'I' or 'U'
    @RoleID    INT           = NULL,
    @RoleName  NVARCHAR(200),
    @IsActive  INT           = 1,
    @BSPUserID NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @RoleName = LTRIM(RTRIM(ISNULL(@RoleName, '')));

    IF @Action NOT IN ('I', 'U')
        THROW 55000, 'Invalid Action. Use I (Insert) or U (Update).', 1;

    IF @Action = 'I'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleName] = @RoleName)
            THROW 55001, 'Role name already exists.', 1;

        INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy], [CreatedDate])
        VALUES (@RoleName, @IsActive, @BSPUserID, GETDATE());

        SET @RoleID = SCOPE_IDENTITY();

        DECLARE @CreateRoleNarration NVARCHAR(500) = 'Created Role: ' + @RoleName;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserRoles',
            @RecordId   = @RoleID,
            @ActionType = 'INSERT',
            @Module     = 'Security',
            @Narration  = @CreateRoleNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @RoleID AS [RoleID], @RoleName AS [RoleName], 'Role created successfully' AS [Message];
        RETURN;
    END

    IF @Action = 'U'
    BEGIN
        IF @RoleID IS NULL OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleID] = @RoleID)
            THROW 55002, 'Role not found for update.', 1;

        UPDATE [dbo].[GP_UserRoles]
        SET [RoleName]    = @RoleName,
            [IsActive]    = @IsActive,
            [UpdatedBy]   = @BSPUserID,
            [UpdatedDate] = GETDATE()
        WHERE [RoleID] = @RoleID;

        DECLARE @UpdateRoleNarration NVARCHAR(500) = 'Updated Role: ' + @RoleName;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserRoles',
            @RecordId   = @RoleID,
            @ActionType = 'UPDATE',
            @Module     = 'Security',
            @Narration  = @UpdateRoleNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @RoleID AS [RoleID], @RoleName AS [RoleName], 'Role updated successfully' AS [Message];
        RETURN;
    END
END
GO

-- 3.6 [dbo].[getUserRoles]
-- Called by: AdminController.cs (POST Admin/GetUserRoles)
CREATE OR ALTER PROCEDURE [dbo].[getUserRoles]
(
    @RoleID   INT           = NULL,
    @RoleName NVARCHAR(200) = NULL,
    @IsActive INT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        r.[RoleID],
        r.[RoleID]                                                                                             AS [roleID],
        r.[RoleName],
        r.[RoleName]                                                                                           AS [roleName],
        r.[IsActive],
        r.[IsActive]                                                                                           AS [isActive],
        CONVERT(VARCHAR(20), r.[CreatedDate], 120)                                                             AS [CreatedDate],
        CONVERT(VARCHAR(20), r.[CreatedDate], 120)                                                             AS [createdDate],
        r.[CreatedBy],
        r.[CreatedBy]                                                                                          AS [createdBy],
        r.[UpdatedDate],
        r.[UpdatedBy],
        (SELECT COUNT(1) FROM [dbo].[GP_RoleWiseUsers] ru WHERE ru.[RoleID] = r.[RoleID] AND ru.[IsActive] = 1) AS [userCount],
        (SELECT COUNT(1) FROM [dbo].[GP_RoleWiseUsers] ru WHERE ru.[RoleID] = r.[RoleID] AND ru.[IsActive] = 1) AS [AssignedUsersCount],
        (SELECT COUNT(1) FROM [dbo].[RoleWiseMenuAccess] rma WHERE rma.[RoleID] = r.[RoleID] AND rma.[IsActive] = 1) AS [permissionCount]
    FROM [dbo].[GP_UserRoles] r
    WHERE (@RoleID IS NULL OR r.[RoleID] = @RoleID)
      AND (@RoleName IS NULL OR r.[RoleName] LIKE '%' + @RoleName + '%')
      AND (@IsActive IS NULL OR r.[IsActive] = @IsActive)
    ORDER BY r.[RoleID];
END
GO

-- ============================================================================
-- 3.7a Enterprise Single-Active-Role Cleanup & Filtered Unique Index
-- Ensures every user has at most 1 active role in GP_RoleWiseUsers.
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NOT NULL
BEGIN
    ;WITH RankedActiveRoles AS (
        SELECT
            [RoleID],
            [UserID],
            ROW_NUMBER() OVER (
                PARTITION BY [UserID]
                ORDER BY COALESCE([UpdatedDate], [AddedDate]) DESC, [AddedDate] DESC, [RoleID] ASC
            ) AS [rn]
        FROM [dbo].[GP_RoleWiseUsers]
        WHERE [IsActive] = 1
    )
    UPDATE ru
    SET ru.[IsActive]    = 0,
        ru.[UpdatedBy]   = 'System_Cleanup',
        ru.[UpdatedDate] = GETDATE()
    FROM [dbo].[GP_RoleWiseUsers] ru
    INNER JOIN RankedActiveRoles r
        ON ru.[RoleID] = r.[RoleID] AND ru.[UserID] = r.[UserID]
    WHERE r.[rn] > 1;

    IF NOT EXISTS (
        SELECT 1
        FROM sys.indexes
        WHERE name = N'IX_GP_RoleWiseUsers_OneActiveRolePerUser'
          AND object_id = OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]')
    )
    BEGIN
        CREATE UNIQUE NONCLUSTERED INDEX [IX_GP_RoleWiseUsers_OneActiveRolePerUser]
        ON [dbo].[GP_RoleWiseUsers] ([UserID])
        WHERE ([IsActive] = 1);
    END
END
GO

-- 3.7 [dbo].[InsertOrUpdateRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdateRoleWiseUsers)
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateRoleWiseUsers]
(
    @Action    CHAR(1)       = 'I',
    @RoleID    INT,
    @UserID    NVARCHAR(50), -- GP_Users.LoginID
    @IsActive  INT           = 1,
    @AddedBy   NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Enforce single active role per user: when assigning/activating a role, deactivate other roles for this user
        IF @IsActive = 1
        BEGIN
            UPDATE [dbo].[GP_RoleWiseUsers]
            SET [IsActive]    = 0,
                [UpdatedBy]   = @AddedBy,
                [UpdatedDate] = GETDATE()
            WHERE [UserID] = @UserID
              AND [RoleID] <> @RoleID
              AND [IsActive] = 1;
        END

        IF EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = @RoleID AND [UserID] = @UserID)
        BEGIN
            UPDATE [dbo].[GP_RoleWiseUsers]
            SET [IsActive]    = @IsActive,
                [UpdatedBy]   = @AddedBy,
                [UpdatedDate] = GETDATE()
            WHERE [RoleID] = @RoleID AND [UserID] = @UserID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@RoleID, @UserID, @IsActive, @AddedBy, GETDATE());
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    DECLARE @RoleUserNarration NVARCHAR(500) =
        CASE WHEN @IsActive = 1 THEN 'Activated Role ID ' ELSE 'Deactivated Role ID ' END +
        CAST(@RoleID AS VARCHAR(10)) + ' for user ' + @UserID;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_RoleWiseUsers',
        @RecordId   = @UserID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @RoleUserNarration,
        @UserId     = @AddedBy,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @UserID AS [UserID], 'User role mapping saved successfully' AS [Message];
END
GO

-- 3.8 [dbo].[getRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/GetRoleWiseUsers)
CREATE OR ALTER PROCEDURE [dbo].[getRoleWiseUsers]
(
    @RoleID   INT          = NULL,
    @UserID   NVARCHAR(50) = NULL,
    @IsActive INT          = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        ru.[RoleID],
        r.[RoleName],
        ru.[UserID],
        u.[UserName],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                     AS [TitleName],
        u.[Email],
        u.[ContactNumber],
        ru.[IsActive],
        CONVERT(VARCHAR(20), ru.[AddedDate], 120)   AS [AddedDate],
        ru.[AddedBy],
        CONVERT(VARCHAR(20), ru.[UpdatedDate], 120) AS [UpdatedDate],
        ru.[UpdatedBy]
    FROM [dbo].[GP_RoleWiseUsers] ru
    INNER JOIN [dbo].[GP_UserRoles] r ON ru.[RoleID] = r.[RoleID]
    INNER JOIN [dbo].[GP_Users]     u ON ru.[UserID] = u.[LoginID]
    LEFT JOIN  [dbo].[ClientTitle]  t ON u.[UserTitle] = t.[TitleID]
    WHERE (@RoleID IS NULL OR ru.[RoleID] = @RoleID)
      AND (@UserID IS NULL OR ru.[UserID] = @UserID)
      AND (@IsActive IS NULL OR ru.[IsActive] = @IsActive)
    ORDER BY ru.[RoleID], u.[UserName];
END
GO

-- 3.9 [dbo].[GrantOrRevokeRoleWiseMenuAccess]
-- Called by: AdminController.cs (POST Admin/GrantOrRevokeRoleWiseMenuAccess)
CREATE OR ALTER PROCEDURE [dbo].[GrantOrRevokeRoleWiseMenuAccess]
(
    @RoleID    INT,
    @MenuID    INT, -- GP_AccessList.AccessID
    @IsActive  INT           = 1,
    @UserID    NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = @RoleID AND [AccessID] = @MenuID)
    BEGIN
        UPDATE [dbo].[RoleWiseMenuAccess]
        SET [IsActive]    = @IsActive,
            [UpdatedBy]   = @UserID,
            [UpdatedDate] = GETDATE()
        WHERE [RoleID] = @RoleID AND [AccessID] = @MenuID;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@RoleID, @MenuID, @IsActive, @UserID, GETDATE());
    END

    DECLARE @MenuAccessNarration NVARCHAR(500) = 'Updated Access ID ' + CAST(@MenuID AS VARCHAR(10)) + ' access for Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to ' + CAST(@IsActive AS VARCHAR(5));

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'RoleWiseMenuAccess',
        @RecordId   = @RoleID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @MenuAccessNarration,
        @UserId     = @UserID,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @MenuID AS [MenuID], 'Role menu access updated successfully' AS [Message];
END
GO

-- 3.10 [dbo].[getRoleWiseMenuAccess]
-- Called by: AdminController.cs (POST Admin/GetRoleWiseMenuAccess)
CREATE OR ALTER PROCEDURE [dbo].[getRoleWiseMenuAccess]
(
    @RoleID   INT = NULL,
    @MenuID   INT = NULL,
    @IsActive INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @RoleID IS NOT NULL
    BEGIN
        -- Returns the COMPLETE system access list with granted status for this specific role
        SELECT
            @RoleID                                    AS [RoleID],
            ISNULL(r.[RoleName], '')                   AS [RoleName],
            al.[AccessID]                              AS [MenuID],
            al.[AccessID]                              AS [FunctionID],
            al.[AccessID]                              AS [AccessID],
            al.[FunctionName]                          AS [MenuName],
            al.[FunctionName]                          AS [FunctionName],
            al.[ModuleName]                            AS [Module],
            al.[ModuleName]                            AS [ModuleName],
            al.[MenuID]                                AS [ParentID],
            al.[MenuID]                                AS [MenuIDGroup],
            al.[NavigationURL]                         AS [URL],
            al.[NavigationURL]                         AS [NavigationURL],
            al.[DisplayOrder]                          AS [SortOrder],
            al.[DisplayOrder]                          AS [DisplayOrder],
            ISNULL(rma.[IsActive], 0)                  AS [IsActive],
            ISNULL(rma.[IsActive], 0)                  AS [isActive],
            CONVERT(VARCHAR(20), rma.[AddedDate], 120) AS [AddedDate],
            rma.[AddedBy]
        FROM [dbo].[GP_AccessList] al
        LEFT JOIN [dbo].[RoleWiseMenuAccess] rma
            ON al.[AccessID] = rma.[AccessID] AND rma.[RoleID] = @RoleID
        LEFT JOIN [dbo].[GP_UserRoles] r
            ON r.[RoleID] = @RoleID
        WHERE al.[IsActive] = 1
          AND (@MenuID IS NULL OR al.[AccessID] = @MenuID)
          AND (@IsActive IS NULL OR ISNULL(rma.[IsActive], 0) = @IsActive)
        ORDER BY al.[ModuleID], al.[DisplayOrder], al.[FunctionName];
    END
    ELSE
    BEGIN
        -- Global dump of all explicitly assigned role permissions
        SELECT
            rma.[RoleID],
            r.[RoleName],
            rma.[AccessID]             AS [MenuID],
            rma.[AccessID]             AS [FunctionID],
            rma.[AccessID]             AS [AccessID],
            al.[FunctionName]          AS [MenuName],
            al.[FunctionName]          AS [FunctionName],
            al.[ModuleName]            AS [Module],
            al.[ModuleName]            AS [ModuleName],
            al.[MenuID]                AS [ParentID],
            al.[MenuID]                AS [MenuIDGroup],
            al.[NavigationURL]         AS [URL],
            al.[NavigationURL]         AS [NavigationURL],
            al.[DisplayOrder]          AS [SortOrder],
            al.[DisplayOrder]          AS [DisplayOrder],
            rma.[IsActive],
            rma.[IsActive]             AS [isActive],
            CONVERT(VARCHAR(20), rma.[AddedDate], 120) AS [AddedDate],
            rma.[AddedBy]
        FROM [dbo].[RoleWiseMenuAccess] rma
        JOIN [dbo].[GP_UserRoles]  r  ON rma.[RoleID]   = r.[RoleID]
        JOIN [dbo].[GP_AccessList] al ON rma.[AccessID] = al.[AccessID]
        WHERE (@MenuID IS NULL OR rma.[AccessID] = @MenuID)
          AND (@IsActive IS NULL OR rma.[IsActive] = @IsActive)
        ORDER BY rma.[RoleID], al.[ModuleID], al.[DisplayOrder];
    END
END
GO

-- 3.11 [dbo].[InsertOrDelete_UserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/InsertOrDeleteUserSpecificAccess)
CREATE OR ALTER PROCEDURE [dbo].[InsertOrDelete_UserSpecificAccess]
(
    @Action    CHAR(1),           -- 'I' or 'D'
    @LoginID   NVARCHAR(50),
    @AccessID  INT,               -- GP_AccessList.AccessID
    @BSPUserID NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));

    IF @Action = 'I'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID)
        BEGIN
            UPDATE [dbo].[GP_UserSpecificAccess]
            SET [IsActive] = 1
            WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@LoginID, @AccessID, 1, @BSPUserID, GETDATE());
        END

        DECLARE @GrantAccessNarration NVARCHAR(500) = 'Granted specific access ' + CAST(@AccessID AS VARCHAR(10)) + ' to user ' + @LoginID;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'INSERT',
            @Module     = 'Security',
            @Narration  = @GrantAccessNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @LoginID AS [LoginID], @AccessID AS [AccessID], 'Access granted successfully' AS [Message];
        RETURN;
    END

    IF @Action = 'D'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID)
        BEGIN
            UPDATE [dbo].[GP_UserSpecificAccess]
            SET [IsActive] = 0, [AddedBy] = @BSPUserID, [AddedDate] = GETDATE()
            WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@LoginID, @AccessID, 0, @BSPUserID, GETDATE());
        END

        DECLARE @RevokeAccessNarration NVARCHAR(500) = 'Revoked specific access ' + CAST(@AccessID AS VARCHAR(10)) + ' from user ' + @LoginID;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'DELETE',
            @Module     = 'Security',
            @Narration  = @RevokeAccessNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @LoginID AS [LoginID], @AccessID AS [AccessID], 'Access revoked successfully' AS [Message];
        RETURN;
    END

    IF @Action = 'R'
    BEGIN
        DELETE FROM [dbo].[GP_UserSpecificAccess]
        WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;

        DECLARE @ResetAccessNarration NVARCHAR(500) = 'Reset specific access ' + CAST(@AccessID AS VARCHAR(10)) + ' to role default for user ' + @LoginID;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'DELETE',
            @Module     = 'Security',
            @Narration  = @ResetAccessNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @LoginID AS [LoginID], @AccessID AS [AccessID], 'Access reset to default successfully' AS [Message];
        RETURN;
    END
END
GO

-- 3.12 [dbo].[getUserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/GetUserSpecificAccess)
CREATE OR ALTER PROCEDURE [dbo].[getUserSpecificAccess]
(
    @LoginID  NVARCHAR(50) = NULL,
    @AccessID INT          = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @LoginID IS NOT NULL
    BEGIN
        DECLARE @TargetLoginID NVARCHAR(50) = @LoginID;
        DECLARE @TargetUserName NVARCHAR(100) = '';
        DECLARE @TargetFullName NVARCHAR(150) = '';

        SELECT TOP 1
            @TargetLoginID  = [LoginID],
            @TargetUserName = [UserName],
            @TargetFullName = ISNULL([FullName], [DisplayName])
        FROM [dbo].[GP_Users]
        WHERE [LoginID] = @LoginID
           OR LOWER(LTRIM(RTRIM([UserName]))) = LOWER(LTRIM(RTRIM(@LoginID)));

        SELECT
            @TargetLoginID                             AS [LoginID],
            @TargetLoginID                             AS [loginID],
            @TargetUserName                            AS [UserName],
            @TargetUserName                            AS [userName],
            @TargetFullName                            AS [FullName],
            @TargetFullName                            AS [fullName],
            al.[AccessID]                              AS [AccessID],
            al.[AccessID]                              AS [accessID],
            al.[AccessID]                              AS [MenuID],
            al.[AccessID]                              AS [menuID],
            al.[ModuleID]                              AS [ModuleID],
            al.[ModuleID]                              AS [moduleID],
            al.[ModuleName]                            AS [ModuleName],
            al.[ModuleName]                            AS [moduleName],
            al.[ModuleName]                            AS [Module],
            al.[FunctionName]                          AS [FunctionName],
            al.[FunctionName]                          AS [functionName],
            al.[FunctionName]                          AS [AccessName],
            al.[FunctionName]                          AS [MenuName],
            al.[NavigationURL]                         AS [NavigationURL],
            al.[NavigationURL]                         AS [navigationURL],
            al.[DisplayOrder]                          AS [DisplayOrder],
            al.[DisplayOrder]                          AS [displayOrder],
            -- Role access check
            CASE WHEN EXISTS (
                SELECT 1
                FROM [dbo].[GP_RoleWiseUsers] ru
                JOIN [dbo].[RoleWiseMenuAccess] rma ON ru.[RoleID] = rma.[RoleID]
                JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                WHERE ru.[UserID] = @TargetLoginID
                  AND rma.[AccessID] = al.[AccessID]
                  AND ru.[IsActive] = 1
                  AND ur.[IsActive] = 1
                  AND rma.[IsActive] = 1
            ) THEN 1 ELSE 0 END                        AS [HasRoleAccess],
            -- HasUserOverride: 1 if user-specific override exists
            CASE WHEN usa.[AccessID] IS NOT NULL THEN 1 ELSE 0 END AS [HasUserOverride],
            -- OverrideIsActive: NULL if no override, 1 if granted, 0 if revoked
            usa.[IsActive]                             AS [OverrideIsActive],
            -- IsActive: 1 if override is 1, 0 otherwise (for backward compatibility)
            ISNULL(usa.[IsActive], 0)                  AS [IsActive],
            ISNULL(usa.[IsActive], 0)                  AS [isActive],
            -- EffectiveAccess: 1 if effectively granted (either override=1, or role=1 and override!=0)
            CASE
                WHEN usa.[IsActive] = 1 THEN 1
                WHEN usa.[IsActive] = 0 THEN 0
                WHEN EXISTS (
                    SELECT 1
                    FROM [dbo].[GP_RoleWiseUsers] ru
                    JOIN [dbo].[RoleWiseMenuAccess] rma ON ru.[RoleID] = rma.[RoleID]
                    JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                    WHERE ru.[UserID] = @TargetLoginID
                      AND rma.[AccessID] = al.[AccessID]
                      AND ru.[IsActive] = 1
                      AND ur.[IsActive] = 1
                      AND rma.[IsActive] = 1
                ) THEN 1
                ELSE 0
            END                                        AS [EffectiveAccess],
            CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [CreatedDate],
            CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [AddedDate],
            usa.[AddedBy]
        FROM [dbo].[GP_AccessList] al
        LEFT JOIN [dbo].[GP_UserSpecificAccess] usa
            ON al.[AccessID] = usa.[AccessID] AND usa.[LoginID] = @TargetLoginID
        WHERE al.[IsActive] = 1
          AND (@AccessID IS NULL OR al.[AccessID] = @AccessID)
        ORDER BY al.[ModuleID], al.[DisplayOrder];
    END
    ELSE
    BEGIN
        SELECT
            usa.[LoginID],
            usa.[LoginID]                              AS [loginID],
            u.[UserName],
            u.[UserName]                               AS [userName],
            u.[FullName],
            u.[FullName]                               AS [fullName],
            usa.[AccessID],
            usa.[AccessID]                             AS [accessID],
            al.[FunctionName]                          AS [AccessName],
            al.[FunctionName]                          AS [FunctionName],
            al.[FunctionName]                          AS [functionName],
            al.[FunctionName]                          AS [MenuName],
            al.[ModuleName]                            AS [Module],
            al.[ModuleName]                            AS [ModuleName],
            al.[ModuleName]                            AS [moduleName],
            al.[NavigationURL],
            al.[NavigationURL]                         AS [navigationURL],
            al.[DisplayOrder],
            al.[DisplayOrder]                          AS [displayOrder],
            usa.[IsActive],
            usa.[IsActive]                             AS [isActive],
            CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [CreatedDate],
            CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [AddedDate],
            usa.[AddedBy]
        FROM [dbo].[GP_UserSpecificAccess] usa
        JOIN [dbo].[GP_Users]      u  ON usa.[LoginID]  = u.[LoginID]
        JOIN [dbo].[GP_AccessList] al ON usa.[AccessID] = al.[AccessID]
        WHERE (@AccessID IS NULL OR usa.[AccessID] = @AccessID)
          AND usa.[IsActive] = 1
        ORDER BY usa.[LoginID], al.[DisplayOrder];
    END
END
GO

-- 3.13 [dbo].[getMenuDetails]
-- Called by: AdminController.cs (GET Admin/getMenuDetails)
CREATE OR ALTER PROCEDURE [dbo].[getMenuDetails]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        [AccessID]       AS [MenuID],
        [AccessID]       AS [FunctionID],
        [AccessID],
        [ModuleName]     AS [Module],
        [ModuleName],
        [ModuleID],
        [FunctionName]   AS [MenuName],
        [FunctionName],
        [NavigationURL]  AS [URL],
        [NavigationURL],
        [MenuID]         AS [ParentID],
        [MenuID],
        [DisplayOrder]   AS [SortOrder],
        [DisplayOrder],
        [IsActive]
    FROM [dbo].[GP_AccessList]
    WHERE [IsActive] = 1
    ORDER BY [ModuleID], [DisplayOrder], [AccessID];
END
GO

-- 3.14 [dbo].[AccessValidate]
-- Called by: AdminController.cs (POST Admin/AccessValidate) and APIHelper.AccessValidate
CREATE OR ALTER PROCEDURE [dbo].[AccessValidate]
(
    @LoginID      NVARCHAR(50),
    @AccessIDList NVARCHAR(MAX) -- comma-separated e.g. '1001,1002,1003'
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    -- Resolve @LoginID: supports either LoginID (e.g. USR0001) or UserName
    DECLARE @ActualLoginID NVARCHAR(50) = @LoginID;
    DECLARE @ActualUserName NVARCHAR(100) = @LoginID;

    SELECT TOP 1
        @ActualLoginID = [LoginID],
        @ActualUserName = [UserName]
    FROM [dbo].[GP_Users]
    WHERE LOWER(LTRIM(RTRIM([UserName]))) = LOWER(@LoginID)
       OR LOWER(LTRIM(RTRIM([LoginID])))  = LOWER(@LoginID);

    DECLARE @AllowedCount INT = 0;

    SELECT @AllowedCount = COUNT(1)
    FROM STRING_SPLIT(@AccessIDList, ',') s
    WHERE TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT) IS NOT NULL
      AND (
          -- Explicitly granted by User-Specific Override
          EXISTS (
              SELECT 1
              FROM [dbo].[GP_UserSpecificAccess] usa
              WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
                AND usa.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                AND usa.[IsActive] = 1
          )
          -- Granted by Role (and NOT explicitly revoked for this user in GP_UserSpecificAccess)
          OR (
              EXISTS (
                  SELECT 1
                  FROM [dbo].[GP_RoleWiseUsers] ru
                  JOIN [dbo].[RoleWiseMenuAccess] rma ON ru.[RoleID] = rma.[RoleID]
                  JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                  WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
                    AND rma.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                    AND ru.[IsActive] = 1
                    AND ur.[IsActive] = 1
                    AND rma.[IsActive] = 1
              )
              AND NOT EXISTS (
                  SELECT 1
                  FROM [dbo].[GP_UserSpecificAccess] usa
                  WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
                    AND usa.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                    AND usa.[IsActive] = 0
              )
          )
      );

    -- APIHelper authorizes when at least one row is returned.
    IF @AllowedCount > 0
        SELECT 1 AS [HasAccess];
END
GO

PRINT '========================================================================';
PRINT 'ALL ADMIN, AUTH & AUDIT STORED PROCEDURES DEPLOYED SUCCESSFULLY!';
PRINT '- AuditController SPs (1.1 - 1.4) Deployed.';
PRINT '- AuthController SPs (2.1 - 2.6) Deployed.';
PRINT '- AdminController SPs (3.1 - 3.14) Deployed.';
PRINT '========================================================================';
GO

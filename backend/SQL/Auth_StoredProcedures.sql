-- ============================================================================
-- AUTHENTICATION STORED PROCEDURES
-- EXACT ALIGNMENT WITH: backend/Controllers/AuthController.cs
-- ARCHITECTURE: FINNECT-DIGITAL-CENTRAL COMPLIANT
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Deploying Authentication Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[RegisterFailedLoginAttempt]
-- Called by: AuthController.cs (POST auth/login) on password mismatch
-- Increments failed counter, locks out at threshold, logs to AuditTrail, and returns status
-- ============================================================================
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

-- ============================================================================
-- 2. [dbo].[ResetFailedLoginAttempt]
-- Called by: AuthController.cs (POST auth/login) on successful login
-- ============================================================================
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

-- ============================================================================
-- 3. [dbo].[getUserLoginDetails]
-- Called by: AuthController.cs (POST auth/login)
-- Full Finnect Digital Central password expiry, reminder, and status calculation
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[getUserLoginDetails]
(
    @UserName NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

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
        r.[RoleName]                                            AS [UserRole],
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

        CASE
            WHEN u.[LastPasswordChangedDate] IS NULL THEN 0
            WHEN DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) < 0 THEN 0
            ELSE DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate]))
        END AS [RemainingDaysForExpire],

        CASE
            WHEN u.[LastPasswordChangedDate] IS NULL THEN 0
            WHEN DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN 1
            ELSE 0
        END AS [IsPasswordExpired],

        CASE
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= @ReminderDays
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) > 0
            THEN 1
            ELSE 0
        END AS [PasswordChangeReminder],

        CASE
            WHEN u.[LastPasswordChangedDate] IS NOT NULL 
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN 0
            ELSE ISNULL(u.[isPwdChanged], 0)
        END AS [isPwdChanged],

        CASE
            WHEN ISNULL(u.[IsLockedPermanently], 0) = 1 THEN
                'Your account has been permanently locked. Please contact system administrator.'
            WHEN ISNULL(u.[IsLockedOut], 0) = 1 THEN
                ISNULL(u.[LoginMessage], 'Your account is locked due to multiple failed login attempts. Please contact administrator.')
            WHEN u.[LastPasswordChangedDate] IS NOT NULL 
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN
                'Your password has expired. Please change your password to continue.'
            WHEN u.[LastPasswordChangedDate] IS NOT NULL 
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= @ReminderDays
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) > 0 THEN
                'Your password will expire in ' +
                CAST(DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) AS VARCHAR(10)) + ' day(s). Please consider changing it soon.'
            WHEN ISNULL(u.[isPwdChanged], 0) = 0 THEN
                'You must change your password before continuing.'
            WHEN ISNULL(u.[FailedLoginAttemptCount], 0) > 0 THEN
                'Login success with ' + CAST(u.[FailedLoginAttemptCount] AS VARCHAR(10)) + ' failed login attempt(s).'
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

PRINT '>>> Authentication Stored Procedures deployed successfully.';
GO

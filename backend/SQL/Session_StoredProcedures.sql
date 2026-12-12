-- ============================================================================
-- SCRIPT: Session_StoredProcedures.sql
-- DESCRIPTION: Canonical stored procedures for server-side authenticated sessions,
--              idle/absolute expiration, token validation, activity touching,
--              and session revocation.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Deploying Session Management Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[usp_CreateUserSession]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_CreateUserSession]
(
    @SessionTokenHash    VARCHAR(64),
    @LoginID             NVARCHAR(50),
    @IdleMinutes         INT           = 30,
    @AbsoluteHours       INT           = 8,
    @IPAddress           VARCHAR(50)   = NULL,
    @UserAgent           NVARCHAR(255) = NULL,
    @AuthMethod          NVARCHAR(50)  = 'Password',
    @BindingTokenHash    VARBINARY(32) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc DATETIME2(7) = SYSUTCDATETIME();
    DECLARE @IdleExpiresUtc DATETIME2(7) = DATEADD(MINUTE, ISNULL(@IdleMinutes, 30), @NowUtc);
    DECLARE @AbsoluteExpiresUtc DATETIME2(7) = DATEADD(HOUR, ISNULL(@AbsoluteHours, 8), @NowUtc);
    DECLARE @SecurityStamp NVARCHAR(64);
    DECLARE @SessionGeneration NVARCHAR(64) = CONVERT(NVARCHAR(64), NEWID());
    DECLARE @UserName NVARCHAR(100);

    SELECT 
        @SecurityStamp = [SecurityStamp],
        @UserName = [UserName]
    FROM [dbo].[GP_Users]
    WHERE [LoginID] = @LoginID AND [IsActive] = 1;

    IF @SecurityStamp IS NULL OR LTRIM(RTRIM(@SecurityStamp)) = ''
    BEGIN
        SET @SecurityStamp = CONVERT(NVARCHAR(64), NEWID());
        UPDATE [dbo].[GP_Users]
        SET [SecurityStamp] = @SecurityStamp
        WHERE [LoginID] = @LoginID;
    END

    INSERT INTO [dbo].[GP_UserSessions] (
        [SessionTokenHash],
        [LoginID],
        [CreatedDateUtc],
        [LastActivityDateUtc],
        [IdleExpiresDateUtc],
        [AbsoluteExpiresDateUtc],
        [IPAddress],
        [UserAgent],
        [AuthenticationMethod],
        [SecurityStamp],
        [BindingTokenHash],
        [SessionGeneration],
        [IsActive]
    )
    VALUES (
        @SessionTokenHash,
        @LoginID,
        @NowUtc,
        @NowUtc,
        @IdleExpiresUtc,
        @AbsoluteExpiresUtc,
        @IPAddress,
        @UserAgent,
        ISNULL(@AuthMethod, 'Password'),
        @SecurityStamp,
        @BindingTokenHash,
        @SessionGeneration,
        1
    );

    DECLARE @UserSessionID BIGINT = SCOPE_IDENTITY();

    -- Audit trail entry
    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_UserSessions',
        @RecordId   = @LoginID,
        @ActionType = 'SESSION_CREATE',
        @Module     = 'Authentication',
        @Narration  = 'Authenticated user session created with fixation prevention.',
        @UserId     = @LoginID,
        @IPAddress  = @IPAddress,
        @UserAgent  = @UserAgent;

    SELECT 
        @UserSessionID           AS [UserSessionID],
        @LoginID                 AS [LoginID],
        @UserName                AS [UserName],
        @SecurityStamp           AS [SecurityStamp],
        @SessionGeneration       AS [SessionGeneration],
        @BindingTokenHash        AS [BindingTokenHash],
        @NowUtc                  AS [CreatedDateUtc],
        @IdleExpiresUtc          AS [IdleExpiresDateUtc],
        @AbsoluteExpiresUtc      AS [AbsoluteExpiresDateUtc];
END
GO

-- ============================================================================
-- 2. [dbo].[usp_ValidateUserSession]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_ValidateUserSession]
(
    @SessionTokenHash VARCHAR(64)
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc DATETIME2(7) = SYSUTCDATETIME();
    DECLARE @SessionID BIGINT;
    DECLARE @LoginID NVARCHAR(50);
    DECLARE @UserName NVARCHAR(100);
    DECLARE @UserRole NVARCHAR(50);
    DECLARE @SessionStamp NVARCHAR(64);
    DECLARE @UserStamp NVARCHAR(64);
    DECLARE @CreatedDateUtc DATETIME2(7);
    DECLARE @IdleExpiresUtc DATETIME2(7);
    DECLARE @AbsoluteExpiresUtc DATETIME2(7);
    DECLARE @IsActiveSession BIT;
    DECLARE @RevokedDateUtc DATETIME2(7);
    DECLARE @IsActiveUser BIT;
    DECLARE @IsLockedOut BIT;
    DECLARE @IsLockedPermanently BIT;
    DECLARE @BindingTokenHash VARBINARY(32);
    DECLARE @SessionGeneration NVARCHAR(64);

    SELECT 
        @SessionID          = s.[UserSessionID],
        @LoginID            = s.[LoginID],
        @SessionStamp       = s.[SecurityStamp],
        @CreatedDateUtc     = s.[CreatedDateUtc],
        @IdleExpiresUtc     = s.[IdleExpiresDateUtc],
        @AbsoluteExpiresUtc = s.[AbsoluteExpiresDateUtc],
        @IsActiveSession    = s.[IsActive],
        @RevokedDateUtc     = s.[RevokedDateUtc],
        @BindingTokenHash   = s.[BindingTokenHash],
        @SessionGeneration  = s.[SessionGeneration],
        @UserName           = u.[UserName],
        @UserRole           = ISNULL(r.[RoleName], 'User'),
        @UserStamp          = u.[SecurityStamp],
        @IsActiveUser       = u.[IsActive],
        @IsLockedOut        = u.[IsLockedOut],
        @IsLockedPermanently= u.[IsLockedPermanently]
    FROM [dbo].[GP_UserSessions] s
    LEFT JOIN [dbo].[GP_Users] u ON s.[LoginID] = u.[LoginID]
    OUTER APPLY (
        SELECT TOP 1
            rol.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles] rol ON ru.[RoleID] = rol.[RoleID] AND rol.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE s.[SessionTokenHash] = @SessionTokenHash;

    -- Case 1: Session not found
    IF @SessionID IS NULL
    BEGIN
        SELECT 
            0 AS [IsValid],
            'NotFound' AS [Reason],
            NULL AS [LoginID],
            NULL AS [UserName],
            NULL AS [UserRole],
            NULL AS [SecurityStamp],
            NULL AS [BindingTokenHash],
            NULL AS [SessionGeneration],
            NULL AS [CreatedDateUtc],
            NULL AS [IdleExpiresDateUtc],
            NULL AS [AbsoluteExpiresDateUtc];
        RETURN;
    END

    -- Case 2: Session explicitly revoked or marked inactive
    IF @IsActiveSession = 0 OR @RevokedDateUtc IS NOT NULL
    BEGIN
        SELECT 
            0 AS [IsValid],
            'Revoked' AS [Reason],
            @LoginID AS [LoginID],
            @UserName AS [UserName],
            @UserRole AS [UserRole],
            @SessionStamp AS [SecurityStamp],
            @BindingTokenHash AS [BindingTokenHash],
            @SessionGeneration AS [SessionGeneration],
            @CreatedDateUtc AS [CreatedDateUtc],
            @IdleExpiresUtc AS [IdleExpiresDateUtc],
            @AbsoluteExpiresUtc AS [AbsoluteExpiresDateUtc];
        RETURN;
    END

    -- Case 3: Idle timeout passed
    IF @NowUtc > @IdleExpiresUtc
    BEGIN
        UPDATE [dbo].[GP_UserSessions]
        SET [IsActive] = 0,
            [BindingTokenHash] = NULL,
            [RevocationReason] = 'IdleTimeout'
        WHERE [UserSessionID] = @SessionID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSessions',
            @RecordId   = @LoginID,
            @ActionType = 'SESSION_TIMEOUT',
            @Module     = 'Authentication',
            @Narration  = 'Session expired due to idle timeout.',
            @UserId     = @LoginID;

        SELECT 
            0 AS [IsValid],
            'IdleExpired' AS [Reason],
            @LoginID AS [LoginID],
            @UserName AS [UserName],
            @UserRole AS [UserRole],
            @SessionStamp AS [SecurityStamp],
            @BindingTokenHash AS [BindingTokenHash],
            @SessionGeneration AS [SessionGeneration],
            @CreatedDateUtc AS [CreatedDateUtc],
            @IdleExpiresUtc AS [IdleExpiresDateUtc],
            @AbsoluteExpiresUtc AS [AbsoluteExpiresDateUtc];
        RETURN;
    END

    -- Case 4: Absolute lifetime passed
    IF @NowUtc > @AbsoluteExpiresUtc
    BEGIN
        UPDATE [dbo].[GP_UserSessions]
        SET [IsActive] = 0,
            [BindingTokenHash] = NULL,
            [RevocationReason] = 'AbsoluteLifetimeExpired'
        WHERE [UserSessionID] = @SessionID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSessions',
            @RecordId   = @LoginID,
            @ActionType = 'SESSION_TIMEOUT',
            @Module     = 'Authentication',
            @Narration  = 'Session reached absolute maximum lifetime.',
            @UserId     = @LoginID;

        SELECT 
            0 AS [IsValid],
            'AbsoluteExpired' AS [Reason],
            @LoginID AS [LoginID],
            @UserName AS [UserName],
            @UserRole AS [UserRole],
            @SessionStamp AS [SecurityStamp],
            @BindingTokenHash AS [BindingTokenHash],
            @SessionGeneration AS [SessionGeneration],
            @CreatedDateUtc AS [CreatedDateUtc],
            @IdleExpiresUtc AS [IdleExpiresDateUtc],
            @AbsoluteExpiresUtc AS [AbsoluteExpiresDateUtc];
        RETURN;
    END

    -- Case 5: Security stamp mismatch (password changed, roles updated, or permissions modified)
    IF @UserStamp IS NULL OR @SessionStamp <> @UserStamp
    BEGIN
        UPDATE [dbo].[GP_UserSessions]
        SET [IsActive] = 0,
            [BindingTokenHash] = NULL,
            [RevocationReason] = 'SecurityStampRevoked'
        WHERE [UserSessionID] = @SessionID;

        SELECT 
            0 AS [IsValid],
            'SecurityStampRevoked' AS [Reason],
            @LoginID AS [LoginID],
            @UserName AS [UserName],
            @UserRole AS [UserRole],
            @SessionStamp AS [SecurityStamp],
            @BindingTokenHash AS [BindingTokenHash],
            @SessionGeneration AS [SessionGeneration],
            @CreatedDateUtc AS [CreatedDateUtc],
            @IdleExpiresUtc AS [IdleExpiresDateUtc],
            @AbsoluteExpiresUtc AS [AbsoluteExpiresDateUtc];
        RETURN;
    END

    -- Case 6: User disabled or locked
    IF @IsActiveUser = 0 OR @IsLockedOut = 1 OR @IsLockedPermanently = 1
    BEGIN
        UPDATE [dbo].[GP_UserSessions]
        SET [IsActive] = 0,
            [BindingTokenHash] = NULL,
            [RevocationReason] = 'UserDisabledOrLocked'
        WHERE [UserSessionID] = @SessionID;

        SELECT 
            0 AS [IsValid],
            'UserDisabledOrLocked' AS [Reason],
            @LoginID AS [LoginID],
            @UserName AS [UserName],
            @UserRole AS [UserRole],
            @SessionStamp AS [SecurityStamp],
            @BindingTokenHash AS [BindingTokenHash],
            @SessionGeneration AS [SessionGeneration],
            @CreatedDateUtc AS [CreatedDateUtc],
            @IdleExpiresUtc AS [IdleExpiresDateUtc],
            @AbsoluteExpiresUtc AS [AbsoluteExpiresDateUtc];
        RETURN;
    END

    -- Case 7: Valid active session
    SELECT 
        1 AS [IsValid],
        'Valid' AS [Reason],
        @LoginID AS [LoginID],
        @UserName AS [UserName],
        @UserRole AS [UserRole],
        @SessionStamp AS [SecurityStamp],
        @BindingTokenHash AS [BindingTokenHash],
        @SessionGeneration AS [SessionGeneration],
        @CreatedDateUtc AS [CreatedDateUtc],
        @IdleExpiresUtc AS [IdleExpiresDateUtc],
        @AbsoluteExpiresUtc AS [AbsoluteExpiresDateUtc];
END
GO

-- ============================================================================
-- 3. [dbo].[usp_TouchUserSession]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_TouchUserSession]
(
    @SessionTokenHash VARCHAR(64),
    @IdleMinutes      INT = 30,
    @ThrottleSeconds  INT = 60
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc DATETIME2(7) = SYSUTCDATETIME();

    -- Only update if last activity is older than throttle window to minimize database writes
    UPDATE [dbo].[GP_UserSessions]
    SET [LastActivityDateUtc] = @NowUtc,
        [IdleExpiresDateUtc]  = DATEADD(MINUTE, ISNULL(@IdleMinutes, 30), @NowUtc)
    WHERE [SessionTokenHash] = @SessionTokenHash
      AND [IsActive] = 1
      AND DATEDIFF(SECOND, [LastActivityDateUtc], @NowUtc) >= ISNULL(@ThrottleSeconds, 60);
END
GO

-- ============================================================================
-- 4. [dbo].[usp_RevokeUserSession]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_RevokeUserSession]
(
    @SessionTokenHash VARCHAR(64),
    @RevokedBy        NVARCHAR(50)  = NULL,
    @Reason           NVARCHAR(255) = 'UserLogout'
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc DATETIME2(7) = SYSUTCDATETIME();
    DECLARE @LoginID NVARCHAR(50);

    SELECT @LoginID = [LoginID]
    FROM [dbo].[GP_UserSessions]
    WHERE [SessionTokenHash] = @SessionTokenHash;

    IF @LoginID IS NOT NULL
    BEGIN
        UPDATE [dbo].[GP_UserSessions]
        SET [IsActive]         = 0,
            [BindingTokenHash] = NULL,
            [RevokedDateUtc]   = @NowUtc,
            [RevokedBy]        = @RevokedBy,
            [RevocationReason] = ISNULL(@Reason, 'UserLogout')
        WHERE [SessionTokenHash] = @SessionTokenHash
          AND [IsActive] = 1;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSessions',
            @RecordId   = @LoginID,
            @ActionType = 'SESSION_REVOKE',
            @Module     = 'Authentication',
            @Narration  = @Reason,
            @UserId     = @RevokedBy;
    END
END
GO

-- ============================================================================
-- 5. [dbo].[usp_RevokeAllUserSessions]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_RevokeAllUserSessions]
(
    @LoginID             NVARCHAR(50),
    @RevokedBy           NVARCHAR(50)  = NULL,
    @Reason              NVARCHAR(255) = 'PasswordOrRoleChange',
    @RotateSecurityStamp BIT           = 1
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc DATETIME2(7) = SYSUTCDATETIME();

    IF @RotateSecurityStamp = 1
    BEGIN
        UPDATE [dbo].[GP_Users]
        SET [SecurityStamp] = CONVERT(NVARCHAR(64), NEWID())
        WHERE [LoginID] = @LoginID;
    END

    UPDATE [dbo].[GP_UserSessions]
    SET [IsActive]         = 0,
        [BindingTokenHash] = NULL,
        [RevokedDateUtc]   = @NowUtc,
        [RevokedBy]        = @RevokedBy,
        [RevocationReason] = ISNULL(@Reason, 'PasswordOrRoleChange')
    WHERE [LoginID] = @LoginID
      AND [IsActive] = 1;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_UserSessions',
        @RecordId   = @LoginID,
        @ActionType = 'SESSION_REVOKE_ALL',
        @Module     = 'Authentication',
        @Narration  = @Reason,
        @UserId     = @RevokedBy;
END
GO

-- ============================================================================
-- 6. [dbo].[usp_ExpireUserSessions]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_ExpireUserSessions]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc DATETIME2(7) = SYSUTCDATETIME();
    DECLARE @ExpiredCount INT = 0;

    UPDATE [dbo].[GP_UserSessions]
    SET [IsActive] = 0,
        [BindingTokenHash] = NULL,
        [RevocationReason] = CASE 
            WHEN [AbsoluteExpiresDateUtc] < @NowUtc THEN 'AbsoluteLifetimeExpired'
            ELSE 'IdleTimeout'
        END
    WHERE [IsActive] = 1
      AND ([IdleExpiresDateUtc] < @NowUtc OR [AbsoluteExpiresDateUtc] < @NowUtc);

    SET @ExpiredCount = @@ROWCOUNT;

    SELECT @ExpiredCount AS [ExpiredSessionsCount];
END
GO

-- ============================================================================
-- 8. [dbo].[usp_UpdateSessionBinding]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateSessionBinding]
(
    @SessionTokenHash    VARCHAR(64),
    @BindingTokenHash    VARBINARY(32),
    @SessionGeneration   NVARCHAR(64) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @SessionGeneration IS NULL OR LTRIM(RTRIM(@SessionGeneration)) = ''
    BEGIN
        SET @SessionGeneration = CONVERT(NVARCHAR(64), NEWID());
    END

    UPDATE [dbo].[GP_UserSessions]
    SET [BindingTokenHash]  = @BindingTokenHash,
        [SessionGeneration] = @SessionGeneration,
        [LastActivityDateUtc] = SYSUTCDATETIME()
    WHERE [SessionTokenHash] = @SessionTokenHash
      AND [IsActive] = 1;

    SELECT @SessionGeneration AS [SessionGeneration];
END
GO

-- ============================================================================
-- 7. [dbo].[usp_ListActiveUserSessions]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_ListActiveUserSessions]
(
    @LoginID NVARCHAR(50) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        s.[UserSessionID],
        s.[LoginID],
        u.[UserName],
        u.[FullName],
        ISNULL(r.[RoleName], 'User') AS [UserRole],
        s.[CreatedDateUtc],
        s.[LastActivityDateUtc],
        s.[IdleExpiresDateUtc],
        s.[AbsoluteExpiresDateUtc],
        s.[IPAddress],
        s.[UserAgent],
        s.[AuthenticationMethod]
    FROM [dbo].[GP_UserSessions] s
    JOIN [dbo].[GP_Users] u ON s.[LoginID] = u.[LoginID]
    OUTER APPLY (
        SELECT TOP 1
            rol.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles] rol ON ru.[RoleID] = rol.[RoleID] AND rol.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE s.[IsActive] = 1
      AND s.[RevokedDateUtc] IS NULL
      AND s.[IdleExpiresDateUtc] >= SYSUTCDATETIME()
      AND s.[AbsoluteExpiresDateUtc] >= SYSUTCDATETIME()
      AND (@LoginID IS NULL OR s.[LoginID] = @LoginID)
    ORDER BY s.[LastActivityDateUtc] DESC;
END
GO

PRINT '>>> Session Management Stored Procedures deployed successfully.';
GO

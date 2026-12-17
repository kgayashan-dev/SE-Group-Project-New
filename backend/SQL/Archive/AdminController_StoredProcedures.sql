-- ============================================================================
-- GroupProject Database - ALL ADMIN CONTROLLER STORED PROCEDURES
-- EXACT ALIGNMENT WITH: backend/Controllers/AdminController.cs
-- ARCHITECTURE: FINNECT-DIGITAL-CENTRAL COMPLIANT
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Admin Controller Stored Procedures Deployment...';
GO

-- ============================================================================
-- 0. PREREQUISITES: AUDIT & ERROR LOGGING PROCEDURES
-- ============================================================================

-- 0.1 TABLE: [dbo].[ErrorLog]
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
END
GO

-- 0.2 [dbo].[Insert_ErrorLog]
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

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'CreatedDate') IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[ErrorLog] (
            [Module], [ProcName], [ErrorNumber], [ErrorSeverity], [ErrorState],
            [ErrorLine], [ErrorMessage], [ErrorProcedure], [UserID], [IPAddress], [CreatedDate]
        )
        VALUES (
            @Module, @ProcName, @ErrorNumber, @ErrorSeverity, @ErrorState,
            @ErrorLine, @ErrorMessage, @ErrorProcedure, @UserID, @IPAddress, SYSUTCDATETIME()
        );
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[ErrorLog] (
            [Module], [ProcName], [ErrorNumber], [ErrorSeverity], [ErrorState],
            [ErrorLine], [ErrorMessage], [ErrorProcedure], [UserID], [IPAddress], [ErrorDate]
        )
        VALUES (
            @Module, @ProcName, @ErrorNumber, @ErrorSeverity, @ErrorState,
            @ErrorLine, @ErrorMessage, @ErrorProcedure, @UserID, @IPAddress, GETDATE()
        );
    END
END
GO

-- 0.3 TABLE: [dbo].[AuditTrail]
IF OBJECT_ID(N'[dbo].[AuditTrail]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[AuditTrail] (
        [AuditId]           BIGINT IDENTITY(1,1)    NOT NULL PRIMARY KEY,
        [TableName]         NVARCHAR(100)           NOT NULL,
        [RecordId]          NVARCHAR(100)           NOT NULL DEFAULT 'N/A',
        [ActionType]        VARCHAR(20)             NOT NULL,
        [OldValues]         NVARCHAR(MAX)           NULL,
        [NewValues]         NVARCHAR(MAX)           NULL,
        [AffectedColumns]   NVARCHAR(MAX)           NULL,
        [Module]            NVARCHAR(100)           NULL DEFAULT 'General',
        [Narration]         NVARCHAR(MAX)           NULL,
        [UserId]            NVARCHAR(100)           NULL,
        [UserRole]          NVARCHAR(50)            NULL,
        [IPAddress]         VARCHAR(50)             NULL,
        [UserAgent]         NVARCHAR(255)           NULL,
        [TimestampUtc]      DATETIME2(7)            NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE NONCLUSTERED INDEX IX_AuditTrail_Table ON [dbo].[AuditTrail]([TableName], [TimestampUtc] DESC);
    CREATE NONCLUSTERED INDEX IX_AuditTrail_User  ON [dbo].[AuditTrail]([UserId], [TimestampUtc] DESC);
END
GO

-- 0.4 [dbo].[usp_InsertAuditTrail]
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
        -- Suppress audit logging failures to avoid aborting host transaction
    END CATCH
END
GO


-- ============================================================================
-- 1. [dbo].[getUserTitleList]
-- Called by: AdminController.cs (GET Admin/getUserTitleList)
-- Returns honorific titles from dbo.ClientTitle
-- ============================================================================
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

-- ============================================================================
-- 2. [dbo].[InsertOrUpdate_User]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdate_User)
-- Built according to FINNECT-DIGITAL-CENTRAL Architecture Pattern
-- Generates DisplayName (Initials + Surname) and uses NEWID()
-- ============================================================================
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

            -- Auto-assign default 'Standard User' role if table exists
            IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NOT NULL
            BEGIN
                DECLARE @DefRoleID INT = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'Standard User');
                IF @DefRoleID IS NULL
                    SET @DefRoleID = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE '%Standard%' OR [RoleName] LIKE '%Employee%');
                IF @DefRoleID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = @DefRoleID AND [UserID] = @LoginID)
                BEGIN
                    INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
                    VALUES (@DefRoleID, @LoginID, 1, ISNULL(@BSPUserID, 'System'), GETDATE());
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
            THROW;

        end catch


    END CATCH
END
GO

-- ============================================================================
-- 3. [dbo].[getUserList]
-- Called by: AdminController.cs (POST Admin/getUserList)
-- Lists system users with role assignment and honorific title
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[getUserList]
(
    @LoginID     NVARCHAR(50)  = NULL,
    @UserName    NVARCHAR(100) = NULL,
    @IsLockedOut BIT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        u.[LoginID],
        u.[LoginID]                                             AS [loginID],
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
        r.[RoleName]                                            AS [UserRole],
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
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [sysdate],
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
    ORDER BY u.[UserName];
END
GO

-- ============================================================================
-- 4. [dbo].[getUserById]
-- Single user profile retrieval joining employee, department & designation
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[getUserById]
(
    @LoginID NVARCHAR(50)
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        u.[LoginID],
        u.[LoginID]                                             AS [loginID],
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
        r.[RoleName]                                            AS [UserRole],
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
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [sysdate],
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

-- ============================================================================
-- 5. [dbo].[InsertOrUpdatateUserRoles]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdatateUserRoles)
-- Manages security roles in dbo.GP_UserRoles (RoleID, RoleName, IsActive)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdatateUserRoles]
(
    @Action    CHAR(1),           -- 'I' or 'U'
    @RoleID      INT           = NULL,
    @RoleName    NVARCHAR(200),
    @Description NVARCHAR(500) = NULL,
    @IsActive    INT           = 1,
    @BSPUserID   NVARCHAR(100) = NULL,
    @IPAddress   VARCHAR(100)  = NULL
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

        INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [Description], [IsActive], [CreatedBy], [CreatedDate])
        VALUES (@RoleName, @Description, @IsActive, @BSPUserID, GETDATE());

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
            [Description] = ISNULL(@Description, [Description]),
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

-- ============================================================================
-- 6. [dbo].[getUserRoles]
-- Called by: AdminController.cs (POST Admin/GetUserRoles)
-- Lists active roles with userCount & permissionCount
-- ============================================================================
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
        r.[Description],
        r.[Description]                                                                                        AS [description],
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
-- 7. [dbo].[InsertOrUpdateRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdateRoleWiseUsers)
-- Maps user to role in dbo.GP_RoleWiseUsers (Composite PK: RoleID, UserID)
-- ============================================================================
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

    DECLARE @RoleUserNarration NVARCHAR(500) = 'Assigned Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to user ' + @UserID;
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

-- ============================================================================
-- 8. [dbo].[getRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/GetRoleWiseUsers)
-- Lists user-to-role mappings joining GP_Users & ClientTitle
-- ============================================================================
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
        t.[TitleDescription]                     AS [UserTitleDescription],
        t.[TitleDescription]                     AS [userTitleDescription],
        ru.[RoleID]                              AS [roleID],
        r.[RoleName]                             AS [roleName],
        ru.[UserID]                              AS [userID],
        u.[UserName]                             AS [userName],
        u.[FullName]                             AS [fullName],
        u.[DisplayName]                          AS [displayName],
        u.[UserTitle]                            AS [userTitle],
        u.[Email]                                AS [email],
        u.[ContactNumber]                        AS [contactNumber],
        ru.[IsActive]                            AS [isActive],
        CONVERT(VARCHAR(20), ru.[AddedDate], 120) AS [addedDate],
        ru.[AddedBy]                             AS [addedBy],
        CONVERT(VARCHAR(20), ru.[UpdatedDate], 120) AS [updatedDate],
        ru.[UpdatedBy]                           AS [updatedBy],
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

-- ============================================================================
-- 9. [dbo].[GrantOrRevokeRoleWiseMenuAccess]
-- Called by: AdminController.cs (POST Admin/GrantOrRevokeRoleWiseMenuAccess)
-- Grants or revokes menu/function permission for a role in dbo.GP_RoleWiseMenuAccess
-- ============================================================================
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

    IF EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] = @RoleID AND [AccessID] = @MenuID)
    BEGIN
        UPDATE [dbo].[GP_RoleWiseMenuAccess]
        SET [IsActive]    = @IsActive,
            [UpdatedBy]   = @UserID,
            [UpdatedDate] = GETDATE()
        WHERE [RoleID] = @RoleID AND [AccessID] = @MenuID;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@RoleID, @MenuID, @IsActive, @UserID, GETDATE());
    END

    DECLARE @MenuAccessNarration NVARCHAR(500) = 'Updated Access ID ' + CAST(@MenuID AS VARCHAR(10)) + ' access for Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to ' + CAST(@IsActive AS VARCHAR(5));
    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_RoleWiseMenuAccess',
        @RecordId   = @RoleID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @MenuAccessNarration,
        @UserId     = @UserID,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @MenuID AS [MenuID], 'Role menu access updated successfully' AS [Message];
END
GO

-- ============================================================================
-- 10. [dbo].[getRoleWiseMenuAccess]
-- Called by: AdminController.cs (POST Admin/GetRoleWiseMenuAccess)
-- Lists granted menus for role with both PascalCase & camelCase aliases
-- ============================================================================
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
        ORDER BY al.[ModuleID], al.[DisplayOrder];
    END
    ELSE
    BEGIN
        SELECT 
            rma.[RoleID],
            r.[RoleName],
            rma.[AccessID]                             AS [MenuID],
            rma.[AccessID]                             AS [FunctionID],
            rma.[AccessID]                             AS [AccessID],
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
            rma.[IsActive],
            rma.[IsActive]                             AS [isActive],
            CONVERT(VARCHAR(20), rma.[AddedDate], 120) AS [AddedDate],
            rma.[AddedBy]
        FROM [dbo].[GP_RoleWiseMenuAccess] rma
        JOIN [dbo].[GP_UserRoles]  r  ON rma.[RoleID]   = r.[RoleID]
        JOIN [dbo].[GP_AccessList] al ON rma.[AccessID] = al.[AccessID]
        WHERE (@MenuID IS NULL OR rma.[AccessID] = @MenuID)
          AND (@IsActive IS NULL OR rma.[IsActive] = @IsActive)
        ORDER BY rma.[RoleID], al.[DisplayOrder];
    END
END
GO

-- ============================================================================
-- 11. [dbo].[InsertOrDelete_UserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/InsertOrDeleteUserSpecificAccess)
-- Grants or revokes user-specific override access in dbo.GP_UserSpecificAccess
-- ============================================================================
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
        UPDATE [dbo].[GP_UserSpecificAccess]
        SET [IsActive] = 0
        WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;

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
END
GO

-- ============================================================================
-- 12. [dbo].[getUserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/GetUserSpecificAccess)
-- Lists user-specific function grants
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[getUserSpecificAccess]
(
    @LoginID  NVARCHAR(50) = NULL,
    @AccessID INT          = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        usa.[LoginID],
        u.[UserName],
        u.[FullName],
        usa.[AccessID],
        al.[FunctionName] AS [AccessName],
        al.[FunctionName],
        al.[ModuleName]   AS [Module],
        al.[ModuleName],
        al.[NavigationURL],
        al.[DisplayOrder],
        usa.[IsActive],
        CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [CreatedDate],
        CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [AddedDate],
        usa.[AddedBy]
    FROM [dbo].[GP_UserSpecificAccess] usa
    JOIN [dbo].[GP_Users]      u  ON usa.[LoginID]  = u.[LoginID]
    JOIN [dbo].[GP_AccessList] al ON usa.[AccessID] = al.[AccessID]
    WHERE (@LoginID IS NULL OR usa.[LoginID] = @LoginID)
      AND (@AccessID IS NULL OR usa.[AccessID] = @AccessID)
      AND usa.[IsActive] = 1
    ORDER BY usa.[LoginID], al.[DisplayOrder];
END
GO

-- ============================================================================
-- 13. [dbo].[getMenuDetails]
-- Called by: AdminController.cs (GET Admin/getMenuDetails)
-- Returns entire navigation menu hierarchy from dbo.GP_AccessList
-- ============================================================================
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

-- ============================================================================
-- 14. [dbo].[AccessValidate]
-- Called by: AdminController.cs (POST Admin/AccessValidate) and APIHelper.AccessValidate
-- Evaluates whether user has access to any ID in the comma-separated list
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[AccessValidate]
(
    @LoginID      NVARCHAR(50),
    @AccessIDList NVARCHAR(MAX) -- comma-separated e.g. '1001,1002,1003'
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    -- Resolve @LoginID: supports either LoginID (GUID) or UserName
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
          -- Explicitly granted by User Specific Override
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
PRINT 'ALL ADMIN CONTROLLER STORED PROCEDURES DEPLOYED SUCCESSFULLY!';
PRINT '- [dbo].[getUserTitleList]';
PRINT '- [dbo].[InsertOrUpdate_User]';
PRINT '- [dbo].[getUserList]';
PRINT '- [dbo].[getUserById]';
PRINT '- [dbo].[InsertOrUpdatateUserRoles]';
PRINT '- [dbo].[getUserRoles]';
PRINT '- [dbo].[InsertOrUpdateRoleWiseUsers]';
PRINT '- [dbo].[getRoleWiseUsers]';
PRINT '- [dbo].[GrantOrRevokeRoleWiseMenuAccess]';
PRINT '- [dbo].[getRoleWiseMenuAccess]';
PRINT '- [dbo].[InsertOrDelete_UserSpecificAccess]';
PRINT '- [dbo].[getUserSpecificAccess]';
PRINT '- [dbo].[getMenuDetails]';
PRINT '- [dbo].[AccessValidate]';
PRINT '========================================================================';
GO

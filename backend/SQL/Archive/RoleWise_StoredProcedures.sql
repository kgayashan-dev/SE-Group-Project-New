-- ============================================================================
-- ROLE-WISE STORED PROCEDURES
-- EXACT ALIGNMENT WITH:
--   1. backend/Controllers/AdminController.cs
--      - POST Admin/InsertOrUpdateRoleWiseUsers
--      - POST Admin/GetRoleWiseUsers
--      - POST Admin/GrantOrRevokeRoleWiseMenuAccess
--      - POST Admin/GetRoleWiseMenuAccess
--   2. frontend/src/app/main/admin/role-access/page.tsx
--   3. frontend/src/app/main/admin/assign-roles/page.tsx
-- ARCHITECTURE: FINNECT-DIGITAL-CENTRAL COMPLIANT
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Role-Wise Stored Procedures Deployment...';
GO

-- ============================================================================
-- 1. TABLE CHECKS: dbo.GP_RoleWiseUsers & dbo.GP_RoleWiseMenuAccess
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_RoleWiseUsers] (
        [RoleID]        INT                 NOT NULL,
        [UserID]        NVARCHAR(50)        NOT NULL, -- Maps to GP_Users.LoginID
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        [UpdatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        CONSTRAINT PK_GP_RoleWiseUsers PRIMARY KEY ([RoleID], [UserID])
    );
    PRINT 'Created table: dbo.GP_RoleWiseUsers';
END
GO

IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_RoleWiseMenuAccess] (
        [RoleID]        INT                 NOT NULL,
        [AccessID]      INT                 NOT NULL, -- Maps to GP_AccessList.AccessID
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        [UpdatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        CONSTRAINT PK_GP_RoleWiseMenuAccess PRIMARY KEY ([RoleID], [AccessID])
    );
    PRINT 'Created table: dbo.GP_RoleWiseMenuAccess';
END
GO

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdateRoleWiseUsers)
-- Assigns or updates a user's role mapping in dbo.GP_RoleWiseUsers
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

    -- Audit trail logging (safe)
    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
    BEGIN
        DECLARE @RoleUserNarration NVARCHAR(500) = 'Assigned Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to user ' + @UserID;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_RoleWiseUsers',
            @RecordId   = @UserID,
            @ActionType = 'UPDATE',
            @Module     = 'Security',
            @Narration  = @RoleUserNarration,
            @UserId     = @AddedBy,
            @IPAddress  = @IPAddress;
    END

    SELECT @RoleID AS [RoleID], @UserID AS [UserID], 'User role mapping saved successfully' AS [Message];
END
GO

-- ============================================================================
-- 3. [dbo].[getRoleWiseUsers]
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
-- 4. [dbo].[GrantOrRevokeRoleWiseMenuAccess]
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

    -- Update or Insert in dbo.RoleWiseMenuAccess (Finnect Central standard)
    IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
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
    END

    -- If GP_RoleWiseMenuAccess exists as separate physical table, synchronize it
    IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') <> ISNULL(OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U'), -1)
    BEGIN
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
    END

    -- Audit trail logging (safe)
    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
    BEGIN
        DECLARE @MenuAccessNarration NVARCHAR(500) = 'Updated Access ID ' + CAST(@MenuID AS VARCHAR(10)) + ' access for Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to ' + CAST(@IsActive AS VARCHAR(5));

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'RoleWiseMenuAccess',
            @RecordId   = @RoleID,
            @ActionType = 'UPDATE',
            @Module     = 'Security',
            @Narration  = @MenuAccessNarration,
            @UserId     = @UserID,
            @IPAddress  = @IPAddress;
    END

    SELECT @RoleID AS [RoleID], @MenuID AS [MenuID], 'Role menu access updated successfully' AS [Message];
END
GO

-- ============================================================================
-- 5. [dbo].[getRoleWiseMenuAccess]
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

USE [GroupProject]; -- Replace with your database name if different
GO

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

GO

PRINT '>>> All 4 Role-Wise Stored Procedures deployed successfully:';
PRINT '  - [dbo].[InsertOrUpdateRoleWiseUsers]';
PRINT '  - [dbo].[getRoleWiseUsers]';
PRINT '  - [dbo].[GrantOrRevokeRoleWiseMenuAccess]';
PRINT '  - [dbo].[getRoleWiseMenuAccess]';
GO

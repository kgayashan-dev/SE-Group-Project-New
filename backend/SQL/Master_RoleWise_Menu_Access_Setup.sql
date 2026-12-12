-- ============================================================================
-- GroupProject Database - MASTER ROLE-WISE MENU ACCESS & GP_ACCESSLIST SETUP
-- ARCHITECTURE: EXACT FINNECT-DIGITAL-CENTRAL COMPLIANT
-- INCLUDES:
--   1. Prerequisites: AuditTrail, ErrorLog, usp_InsertAuditTrail
--   2. Tables: GP_AccessList, RoleWiseMenuAccess, GP_RoleWiseMenuAccess,
--              GP_UserRoles, GP_RoleWiseUsers, GP_UserSpecificAccess
--   3. Seed Data: All System Functions (Modules 1-7), Default Roles & Full Admin Grants
--   4. Stored Procedures:
--      - [dbo].[GrantOrRevokeRoleWiseMenuAccess]
--      - [dbo].[getRoleWiseMenuAccess]
--      - [dbo].[getMenuDetails]
--      - [dbo].[GetMenuID]
--      - [dbo].[AccessValidate]
--      - [dbo].[InsertOrUpdateRoleWiseUsers]
--      - [dbo].[getRoleWiseUsers]
--      - [dbo].[InsertOrDelete_UserSpecificAccess]
--      - [dbo].[getUserSpecificAccess]
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Master Role-Wise Menu Access & GP_AccessList Deployment...';
GO

-- ============================================================================
-- SECTION 0: AUDIT & ERROR LOGGING PREREQUISITES
-- ============================================================================

-- 0.1 TABLE: [dbo].[AuditTrail]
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
    PRINT 'Created table: dbo.AuditTrail';
END
GO

-- 0.2 PROCEDURE: [dbo].[usp_InsertAuditTrail]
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
    @Description        NVARCHAR(MAX)       = NULL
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
            [TableName], [RecordId], [ActionType], [OldValues], [NewValues],
            [AffectedColumns], [Module], [Narration], [UserId], [UserRole],
            [IPAddress], [UserAgent], [TimestampUtc]
        )
        VALUES (
            @TableName, @RecordId, @ActionType, @OldValues, @NewValues,
            @AffectedColumns, @Module, @Narration, @UserId, @UserRole,
            @IPAddress, @UserAgent, SYSUTCDATETIME()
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
        -- Suppress logging failure to protect business transaction
    END CATCH
END
GO


-- ============================================================================
-- SECTION 1: MASTER ACCESS & ROLES TABLES
-- ============================================================================

-- 1.1 TABLE: [dbo].[GP_AccessList] (Master System Functions & Menus)
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AccessList] (
        [AccessID]       INT                 PRIMARY KEY,
        [ModuleID]       INT                 NOT NULL,
        [ModuleName]     NVARCHAR(100)       NOT NULL,
        [FunctionName]   NVARCHAR(200)       NOT NULL,
        [NavigationURL]  NVARCHAR(500)       NULL,
        [MenuID]         INT                 NULL,
        [DisplayOrder]   INT                 NOT NULL DEFAULT 1,
        [SubMenuID]      INT                 NULL,
        [IsActive]       BIT                 NOT NULL DEFAULT 1
    );
    PRINT 'Created table: dbo.GP_AccessList';
END
GO

-- 1.2 TABLE: [dbo].[RoleWiseMenuAccess] (Finnect Digital Central Standard)
IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[RoleWiseMenuAccess] (
        [RoleID]        INT                 NOT NULL,
        [AccessID]      INT                 NOT NULL, -- Maps to GP_AccessList.AccessID
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        [UpdatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        CONSTRAINT PK_RoleWiseMenuAccess PRIMARY KEY ([RoleID], [AccessID])
    );
    PRINT 'Created table: dbo.RoleWiseMenuAccess';
END
GO

-- 1.3 COMPATIBILITY VIEW / TABLE: [dbo].[GP_RoleWiseMenuAccess]
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NULL AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'V') IS NULL
BEGIN
    EXEC('CREATE VIEW [dbo].[GP_RoleWiseMenuAccess] AS SELECT * FROM [dbo].[RoleWiseMenuAccess];');
    PRINT 'Created view: dbo.GP_RoleWiseMenuAccess -> dbo.RoleWiseMenuAccess';
END
ELSE IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    -- Synchronize existing records if it was created as a physical table
    INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate], [UpdatedBy], [UpdatedDate])
    SELECT src.[RoleID], src.[AccessID], src.[IsActive], src.[AddedBy], src.[AddedDate], src.[UpdatedBy], src.[UpdatedDate]
    FROM [dbo].[GP_RoleWiseMenuAccess] src
    WHERE NOT EXISTS (
        SELECT 1 FROM [dbo].[RoleWiseMenuAccess] dst
        WHERE dst.[RoleID] = src.[RoleID] AND dst.[AccessID] = src.[AccessID]
    );
END
GO

-- 1.4 TABLE: [dbo].[GP_UserRoles]
IF OBJECT_ID(N'[dbo].[GP_UserRoles]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_UserRoles] (
        [RoleID]        INT IDENTITY(1,1)   PRIMARY KEY,
        [RoleName]      NVARCHAR(200)       NOT NULL UNIQUE,
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [CreatedDate]   DATETIME            NOT NULL DEFAULT GETDATE(),
        [CreatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        [UpdatedBy]     NVARCHAR(100)       NULL
    );
    PRINT 'Created table: dbo.GP_UserRoles';
END
GO

-- 1.5 TABLE: [dbo].[GP_RoleWiseUsers]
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

-- 1.6 TABLE: [dbo].[GP_UserSpecificAccess]
IF OBJECT_ID(N'[dbo].[GP_UserSpecificAccess]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_UserSpecificAccess] (
        [LoginID]       NVARCHAR(50)        NOT NULL,
        [AccessID]      INT                 NOT NULL,
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        CONSTRAINT PK_GP_UserSpecificAccess PRIMARY KEY ([LoginID], [AccessID])
    );
    PRINT 'Created table: dbo.GP_UserSpecificAccess';
END
GO


-- ============================================================================
-- SECTION 2: SEED MASTER ACCESS LIST & DEFAULT ROLES
-- ============================================================================

-- 2.1 Seed System Functions into dbo.GP_AccessList
MERGE [dbo].[GP_AccessList] AS target
USING (VALUES
    -- Module 1: Administration
    (1001, 1, 'Administration', 'Dashboard Overview',    '/main/dashboard',          1, 1, 1),
    (1002, 1, 'Administration', 'User Management',       '/main/users',               1, 2, 1),
    (1003, 1, 'Administration', 'User Access Levels',    '/main/admin/user-access',   1, 3, 1),
    (1004, 1, 'Administration', 'Role-Wise Menu Access', '/main/admin/role-access',   1, 4, 1),
    (1005, 1, 'Administration', 'Assign User Roles',     '/main/admin/assign-roles',  1, 5, 1),
    (1008, 1, 'Administration', 'Create User Roles',     '/main/admin/roles',         1, 6, 1),

    -- Module 2: Security & Auditing
    (2001, 2, 'Security',       'View Audit Trail',      '/main/audit',               2, 1, 1),
    (2002, 2, 'Security',       'Lock / Unlock Users',   '/main/users',               2, 2, 1),
    (2003, 2, 'Security',       'Reset Passwords',       '/main/users',               2, 3, 1),

    -- Module 3: Operations & Reports
    (3001, 3, 'Operations',     'System Settings',       '/main/settings',            3, 1, 1),
    (3002, 3, 'Operations',     'Export User Reports',   '/main/reports',             3, 2, 1),

    -- Module 4: Human Resources
    (4001, 4, 'Human Resources','Employees Directory',   '/main/hr/employees',        4, 1, 1),
    (4002, 4, 'Human Resources','Departments',           '/main/hr/departments',      4, 2, 1),
    (4003, 4, 'Human Resources','Designations',          '/main/hr/designations',     4, 3, 1),
    (4004, 4, 'Human Resources','Organization Hierarchy','/main/hr/hierarchy',        4, 4, 1),
    (4007, 4, 'Human Resources','Job Level Management',  '/main/hr/job-levels',       4, 5, 1),

    -- Module 5: Leave Management
    (5001, 5, 'Leave Management','Apply for Leave',       '/main/leave/apply',         5, 1, 1),
    (5002, 5, 'Leave Management','Leave Approvals',       '/main/leave/approvals',     5, 2, 0),
    (5006, 5, 'Leave Management','Manager Leave Approvals','/main/leave/manager-approvals', 5, 2, 1),
    (5007, 5, 'Leave Management','HR Leave Approvals',     '/main/leave/hr-approvals',  5, 3, 1),
    (5003, 5, 'Leave Management','Leave Balances',        '/main/hr/leave-balances',   5, 4, 1),

    -- Module 6: Attendance & Biometrics
    (6001, 6, 'Attendance',     'Daily Attendance Logs', '/main/attendance/daily',    6, 1, 1),
    (6002, 6, 'Attendance',     'Biometric Punch Logs',  '/main/attendance/biometric',6, 2, 1),
    (6003, 6, 'Attendance',     'Shift Roster',          '/main/attendance/shifts',   6, 3, 1),

    -- Module 7: Payroll
    (7001, 7, 'Payroll',        'Payroll Processing',    '/main/payroll/process',     7, 1, 1),
    (7002, 7, 'Payroll',        'Salary Slips',          '/main/payroll/payslips',    7, 2, 1),
    (7003, 7, 'Payroll',        'Payroll Period Management', '/main/payroll/periods', 7, 3, 1),
    (7004, 7, 'Payroll',        'Salary Component Management', '/main/payroll/salary-components', 7, 4, 1),
    (7005, 7, 'Payroll',        'Employee Salary Configuration', '/main/payroll/employee-salaries', 7, 5, 1),
    (7006, 7, 'Payroll',        'Payroll Settings',      '/main/payroll/settings',    7, 6, 1)
) AS source ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
ON target.[AccessID] = source.[AccessID]
WHEN MATCHED THEN
    UPDATE SET
        target.[ModuleID]      = source.[ModuleID],
        target.[ModuleName]    = source.[ModuleName],
        target.[FunctionName]  = source.[FunctionName],
        target.[NavigationURL] = source.[NavigationURL],
        target.[MenuID]        = source.[MenuID],
        target.[DisplayOrder]  = source.[DisplayOrder],
        target.[IsActive]      = source.[IsActive]
WHEN NOT MATCHED THEN
    INSERT ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (source.[AccessID], source.[ModuleID], source.[ModuleName], source.[FunctionName], source.[NavigationURL], source.[MenuID], source.[DisplayOrder], source.[IsActive]);

PRINT 'Seeded and synchronized dbo.GP_AccessList.';
GO

-- 2.2 Seed Default Roles in dbo.GP_UserRoles
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'System Administrator')
    INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy]) VALUES ('System Administrator', 1, 'System');

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'HR Manager')
    INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy]) VALUES ('HR Manager', 1, 'System');

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'Standard User')
    INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy]) VALUES ('Standard User', 1, 'System');
GO

-- 2.3 Grant Full Menu Permissions to the System Administrator role
DECLARE @SystemAdministratorRoleID INT;

SELECT @SystemAdministratorRoleID = [RoleID]
FROM [dbo].[GP_UserRoles]
WHERE [RoleName] = N'System Administrator';

INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
SELECT @SystemAdministratorRoleID, al.[AccessID], 1, N'System', GETDATE()
FROM [dbo].[GP_AccessList] al
WHERE @SystemAdministratorRoleID IS NOT NULL
  AND NOT EXISTS (
    SELECT 1 FROM [dbo].[RoleWiseMenuAccess] rma
    WHERE rma.[RoleID] = @SystemAdministratorRoleID
      AND rma.[AccessID] = al.[AccessID]
);
PRINT 'Granted full menu permissions for the System Administrator role.';
GO


-- ============================================================================
-- SECTION 3: STORED PROCEDURES
-- ============================================================================

-- 3.1 [dbo].[GrantOrRevokeRoleWiseMenuAccess]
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

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- Update or Insert in dbo.RoleWiseMenuAccess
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

    -- If GP_RoleWiseMenuAccess exists as separate physical table, synchronize it
    IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') <> OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U')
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

    SET @AuditNarration =
        N'Updated Access ID ' + CAST(@MenuID AS NVARCHAR(10))
        + N' access for Role ID ' + CAST(@RoleID AS NVARCHAR(10))
        + N' to ' + CAST(@IsActive AS NVARCHAR(5));

    -- Audit trail logging
    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'RoleWiseMenuAccess',
        @RecordId   = @RoleID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @AuditNarration,
        @UserId     = @UserID,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @MenuID AS [MenuID], 'Role menu access updated successfully' AS [Message];
END
GO

-- 3.2 [dbo].[getRoleWiseMenuAccess]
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
        FROM [dbo].[RoleWiseMenuAccess] rma
        JOIN [dbo].[GP_UserRoles]  r  ON rma.[RoleID]   = r.[RoleID]
        JOIN [dbo].[GP_AccessList] al ON rma.[AccessID] = al.[AccessID]
        WHERE (@MenuID IS NULL OR rma.[AccessID] = @MenuID)
          AND (@IsActive IS NULL OR rma.[IsActive] = @IsActive)
        ORDER BY rma.[RoleID], al.[DisplayOrder];
    END
END
GO

-- 3.3 [dbo].[getMenuDetails]
-- Called by: AdminController.cs (GET Admin/getMenuDetails)
CREATE OR ALTER PROCEDURE [dbo].[getMenuDetails]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        al.[AccessID]       AS [FunctionID],
        al.[AccessID]       AS [AccessID],
        al.[FunctionName]   AS [FunctionName],
        al.[FunctionName]   AS [MenuName],
        al.[NavigationURL]  AS [NavigationURL],
        al.[NavigationURL]  AS [URL],
        al.[DisplayOrder]   AS [DisplayOrder],
        al.[DisplayOrder]   AS [SortOrder],
        al.[MenuID]         AS [MenuID],
        al.[MenuID]         AS [ParentID],
        al.[ModuleID]       AS [ModuleID],
        al.[ModuleName]     AS [ModuleName],
        al.[ModuleName]     AS [Module],
        al.[SubMenuID]      AS [SubMenuID],
        al.[IsActive]       AS [IsActive]
    FROM [dbo].[GP_AccessList] al
    WHERE al.[IsActive] = 1
    ORDER BY al.[ModuleID], al.[DisplayOrder], al.[AccessID];
END
GO

-- 3.4 [dbo].[GetMenuID]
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
        SELECT rgi.[AccessID]
        FROM RoleGrantedItems rgi
        WHERE NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = rgi.[AccessID]
              AND usa.[IsActive] = 0
        )

        UNION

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

-- 3.5 [dbo].[AccessValidate]
-- Called by: AdminController.cs & APIHelper.cs
CREATE OR ALTER PROCEDURE [dbo].[AccessValidate]
(
    @LoginID        NVARCHAR(50),
    @AccessIDList   NVARCHAR(MAX)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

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
          EXISTS (
              SELECT 1
              FROM [dbo].[GP_UserSpecificAccess] usa
              WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
                AND usa.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                AND usa.[IsActive] = 1
          )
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

-- 3.6 [dbo].[InsertOrUpdateRoleWiseUsers]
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

    DECLARE @AuditNarration NVARCHAR(MAX);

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

    SET @AuditNarration =
        N'Assigned Role ID ' + CAST(@RoleID AS NVARCHAR(10))
        + N' to user ' + @UserID;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_RoleWiseUsers',
        @RecordId   = @UserID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @AuditNarration,
        @UserId     = @AddedBy,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @UserID AS [UserID], 'User role mapping saved successfully' AS [Message];
END
GO

-- 3.7 [dbo].[getRoleWiseUsers]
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
        t.[TitleDescription]                        AS [TitleName],
        t.[TitleDescription]                        AS [UserTitleDescription],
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

-- 3.8 [dbo].[InsertOrDelete_UserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/InsertOrDeleteUserSpecificAccess)
CREATE OR ALTER PROCEDURE [dbo].[InsertOrDelete_UserSpecificAccess]
(
    @Action    CHAR(1),            -- 'I' = Insert/Grant, 'D' = Delete/Revoke
    @LoginID   NVARCHAR(50),
    @AccessID  INT,               -- GP_AccessList.AccessID
    @BSPUserID NVARCHAR(100),
    @IPAddress VARCHAR(100) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Action = UPPER(LTRIM(RTRIM(@Action)));

    IF @Action NOT IN ('I', 'D', 'R')
        THROW 55010, 'Invalid Action. Use I (grant), D (revoke), or R (reset).', 1;

    DECLARE @AuditNarration NVARCHAR(MAX);

    IF @Action = 'I'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID)
        BEGIN
            UPDATE [dbo].[GP_UserSpecificAccess]
            SET [IsActive]  = 1,
                [AddedBy]   = @BSPUserID,
                [AddedDate] = GETDATE()
            WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@LoginID, @AccessID, 1, @BSPUserID, GETDATE());
        END

        SET @AuditNarration =
            N'Granted specific AccessID ' + CAST(@AccessID AS NVARCHAR(10))
            + N' to user ' + @LoginID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'INSERT',
            @Module     = 'Security',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;
    END
    ELSE IF @Action = 'D'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID)
        BEGIN
            UPDATE [dbo].[GP_UserSpecificAccess]
            SET [IsActive]  = 0,
                [AddedBy]   = @BSPUserID,
                [AddedDate] = GETDATE()
            WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@LoginID, @AccessID, 0, @BSPUserID, GETDATE());
        END

        SET @AuditNarration =
            N'Revoked specific AccessID ' + CAST(@AccessID AS NVARCHAR(10))
            + N' from user ' + @LoginID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'DELETE',
            @Module     = 'Security',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;
    END
    ELSE IF @Action = 'R'
    BEGIN
        DELETE FROM [dbo].[GP_UserSpecificAccess]
        WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;

        SET @AuditNarration =
            N'Reset specific AccessID ' + CAST(@AccessID AS NVARCHAR(10))
            + N' to role default for user ' + @LoginID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'DELETE',
            @Module     = 'Security',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;
    END

    SELECT @LoginID AS [LoginID], @AccessID AS [AccessID], 'User access updated successfully' AS [Message];
END
GO

-- 3.9 [dbo].[getUserSpecificAccess]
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

PRINT '============================================================================';
PRINT '>>> Master Role-Wise Menu Access & GP_AccessList deployed successfully:';
PRINT '  - Tables: dbo.GP_AccessList, dbo.RoleWiseMenuAccess, dbo.GP_RoleWiseUsers, dbo.GP_UserSpecificAccess';
PRINT '  - View:   dbo.GP_RoleWiseMenuAccess -> dbo.RoleWiseMenuAccess';
PRINT '  - SPs:    GrantOrRevokeRoleWiseMenuAccess, getRoleWiseMenuAccess, getMenuDetails,';
PRINT '            GetMenuID, AccessValidate, InsertOrUpdateRoleWiseUsers, getRoleWiseUsers,';
PRINT '            InsertOrDelete_UserSpecificAccess, getUserSpecificAccess';
PRINT '============================================================================';
GO

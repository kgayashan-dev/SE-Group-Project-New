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

-- [dbo].[usp_InsertAuditTrail] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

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

-- [dbo].[GrantOrRevokeRoleWiseMenuAccess] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[getRoleWiseMenuAccess] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[getMenuDetails] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[GetMenuID] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[AccessValidate] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[InsertOrUpdateRoleWiseUsers] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[getRoleWiseUsers] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[InsertOrDelete_UserSpecificAccess] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[getUserSpecificAccess] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

PRINT '============================================================================';
PRINT '>>> Master Role-Wise Menu Access & GP_AccessList deployed successfully:';
PRINT '  - Tables: dbo.GP_AccessList, dbo.RoleWiseMenuAccess, dbo.GP_RoleWiseUsers, dbo.GP_UserSpecificAccess';
PRINT '  - View:   dbo.GP_RoleWiseMenuAccess -> dbo.RoleWiseMenuAccess';
PRINT '  - SPs:    GrantOrRevokeRoleWiseMenuAccess, getRoleWiseMenuAccess, getMenuDetails,';
PRINT '            GetMenuID, AccessValidate, InsertOrUpdateRoleWiseUsers, getRoleWiseUsers,';
PRINT '            InsertOrDelete_UserSpecificAccess, getUserSpecificAccess';
PRINT '============================================================================';
GO

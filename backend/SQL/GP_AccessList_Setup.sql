-- ============================================================================
-- GroupProject Database - GP_AccessList (System Functions & Menus)
-- EXACT ALIGNMENT WITH:
--   1. backend/Controllers/AdminController.cs (getMenuDetails, AccessValidate)
--   2. frontend/src/utils/access.ts (ACCESS_ID constants)
--   3. frontend/src/components/Sidebar.tsx
--   4. frontend/src/app/main/admin/role-access/page.tsx
-- ARCHITECTURE: FINNECT-DIGITAL-CENTRAL COMPLIANT
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing dbo.GP_AccessList Deployment...';
GO

-- ============================================================================
-- 1. TABLE DDL: [dbo].[GP_AccessList]
-- ============================================================================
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
ELSE
BEGIN
    PRINT 'Table dbo.GP_AccessList already exists.';
END
GO

-- ============================================================================
-- 2. SEED SYSTEM FUNCTIONS & MENUS
-- ============================================================================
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

    -- Module 3: System & Operations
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
    (6001, 6, 'Attendance',     'Daily Attendance Logs', '/main/attendance/daily',          6, 1, 1),
    (6002, 6, 'Attendance',     'Biometric Punch Logs',  '/main/attendance/biometric-logs', 6, 2, 1),
    (6003, 6, 'Attendance',     'Shift Roster',          '/main/hr/shift-assignments',      6, 3, 1),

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

-- ============================================================================
-- 3. ENSURE GP_RoleWiseMenuAccess HAS FULL PERMISSIONS FOR ROLE 1 (ADMIN)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
    SELECT 1, al.[AccessID], 1, 'System', GETDATE()
    FROM [dbo].[GP_AccessList] al
    WHERE NOT EXISTS (
        SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] rma 
        WHERE rma.[RoleID] = 1 AND rma.[AccessID] = al.[AccessID]
    );
    PRINT 'Granted full menu permissions for Role 1 (System Administrator).';
END
GO

-- ============================================================================
-- 4. VERIFY CONTENT
-- ============================================================================
SELECT 
    [AccessID],
    [ModuleID],
    [ModuleName],
    [FunctionName],
    [NavigationURL],
    [DisplayOrder],
    [IsActive]
FROM [dbo].[GP_AccessList]
ORDER BY [ModuleID], [DisplayOrder];
GO

PRINT '>>> dbo.GP_AccessList setup completed successfully.';
GO

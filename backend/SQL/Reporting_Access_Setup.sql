-- ============================================================================
-- GroupProject Database - Enterprise HR Reporting & Analytics Module
-- Script: backend/SQL/Reporting_Access_Setup.sql
-- Description: Canonical AccessID registration and role mappings for Reporting:
--              AccessID 3002: Reports Portal
--              AccessIDs 3101–3114: Report Categories, Export Formats & Sensitive Data
-- Architecture: FINNECT-DIGITAL COMPLIANT Idempotent Access Setup
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Enterprise Reporting Access Setup (AccessIDs 3002, 3101-3114)';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Register AccessIDs in dbo.GP_AccessList
-- ============================================================================
MERGE [dbo].[GP_AccessList] AS target
USING (VALUES
    -- Base Portal
    (3002, 3, 'Operations', 'Enterprise Reports Portal',        '/main/reports', 3, 2, 1),

    -- Category-Based Report Permissions
    (3101, 3, 'Operations', 'Reports — My Reports (Self)',       '/main/reports', 3, 10, 1),
    (3102, 3, 'Operations', 'Reports — Team Reports',           '/main/reports', 3, 11, 1),
    (3103, 3, 'Operations', 'Reports — HR Reports',             '/main/reports', 3, 12, 1),
    (3104, 3, 'Operations', 'Reports — Leave Reports',          '/main/reports', 3, 13, 1),
    (3105, 3, 'Operations', 'Reports — Attendance Reports',     '/main/reports', 3, 14, 1),
    (3106, 3, 'Operations', 'Reports — Shift Reports',          '/main/reports', 3, 15, 1),
    (3107, 3, 'Operations', 'Reports — Payroll Reports',        '/main/reports', 3, 16, 1),
    (3108, 3, 'Operations', 'Reports — Executive Analytics',    '/main/reports', 3, 17, 1),
    (3109, 3, 'Operations', 'Reports — Audit & Compliance',     '/main/reports', 3, 18, 1),

    -- Export Format Permissions
    (3110, 3, 'Operations', 'Reports — Export PDF',             '/main/reports', 3, 20, 1),
    (3111, 3, 'Operations', 'Reports — Export Excel',           '/main/reports', 3, 21, 1),
    (3112, 3, 'Operations', 'Reports — Export CSV',             '/main/reports', 3, 22, 1),

    -- Sensitive Data Permissions (Explicit Grant Only)
    (3113, 3, 'Operations', 'Reports — Sensitive Payroll Data', '/main/reports', 3, 30, 1),
    (3114, 3, 'Operations', 'Reports — Bank Account Information','/main/reports', 3, 31, 1)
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

PRINT '  + Synchronized AccessIDs in dbo.GP_AccessList.';
GO

-- ============================================================================
-- 2. Role-Wise Access Mapping
-- Role 1: Administrator (Note: Does NOT automatically receive 3107, 3113, 3114)
-- Role 2: HR Manager (HR, Leave, Attendance, Shift, Team, Executive)
-- Role 3: Payroll Officer (Payroll, Sensitive Payroll, Bank Information)
-- ============================================================================

-- Helper procedure or merge for RoleWiseMenuAccess
DECLARE @RoleMappings TABLE (
    [RoleID] INT,
    [AccessID] INT
);

INSERT INTO @RoleMappings ([RoleID], [AccessID])
VALUES
    -- Role 1: System Administrator (Operational and Audit, excluding Payroll sensitive)
    (1, 3002), (1, 3101), (1, 3102), (1, 3103), (1, 3104), (1, 3105), (1, 3106),
    (1, 3108), (1, 3109), (1, 3110), (1, 3111), (1, 3112),

    -- Role 2: HR Manager
    (2, 3002), (2, 3101), (2, 3102), (2, 3103), (2, 3104), (2, 3105), (2, 3106),
    (2, 3108), (2, 3110), (2, 3111), (2, 3112),

    -- Role 3: Payroll Officer / Manager (Explicit Payroll access)
    (3, 3002), (3, 3101), (3, 3107), (3, 3110), (3, 3111), (3, 3112), (3, 3113), (3, 3114);

-- Upsert into dbo.RoleWiseMenuAccess if it exists
IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    MERGE [dbo].[RoleWiseMenuAccess] AS target
    USING @RoleMappings AS source
    ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
    WHEN MATCHED THEN
        UPDATE SET target.[IsActive] = 1
    WHEN NOT MATCHED THEN
        INSERT ([RoleID], [AccessID], [IsActive])
        VALUES (source.[RoleID], source.[AccessID], 1);
    PRINT '  + Updated role mappings in dbo.RoleWiseMenuAccess.';
END
GO

-- Upsert into dbo.GP_RoleWiseMenuAccess if it exists
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
    SELECT m.[RoleID], m.[AccessID], 1, 'System', GETDATE()
    FROM (
        SELECT 1 AS [RoleID], 3002 AS [AccessID] UNION ALL
        SELECT 1, 3101 UNION ALL SELECT 1, 3102 UNION ALL SELECT 1, 3103 UNION ALL
        SELECT 1, 3104 UNION ALL SELECT 1, 3105 UNION ALL SELECT 1, 3106 UNION ALL
        SELECT 1, 3108 UNION ALL SELECT 1, 3109 UNION ALL SELECT 1, 3110 UNION ALL
        SELECT 1, 3111 UNION ALL SELECT 1, 3112 UNION ALL
        SELECT 2, 3002 UNION ALL SELECT 2, 3101 UNION ALL SELECT 2, 3102 UNION ALL
        SELECT 2, 3103 UNION ALL SELECT 2, 3104 UNION ALL SELECT 2, 3105 UNION ALL
        SELECT 2, 3106 UNION ALL SELECT 2, 3108 UNION ALL SELECT 2, 3110 UNION ALL
        SELECT 2, 3111 UNION ALL SELECT 2, 3112 UNION ALL
        SELECT 3, 3002 UNION ALL SELECT 3, 3101 UNION ALL SELECT 3, 3107 UNION ALL
        SELECT 3, 3110 UNION ALL SELECT 3, 3111 UNION ALL SELECT 3, 3112 UNION ALL
        SELECT 3, 3113 UNION ALL SELECT 3, 3114
    ) m
    WHERE NOT EXISTS (
        SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] rma
        WHERE rma.[RoleID] = m.[RoleID] AND rma.[AccessID] = m.[AccessID]
    );
    PRINT '  + Synchronized dbo.GP_RoleWiseMenuAccess.';
END
GO

-- Enforce Least-Privilege Role Access: Role 1 (System Administrator) must not have sensitive payroll/bank AccessIDs 3107, 3113, 3114
DELETE FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = 1 AND [AccessID] IN (3107, 3113, 3114);
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    DELETE FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] = 1 AND [AccessID] IN (3107, 3113, 3114);
END
GO

PRINT '==================================================================';
PRINT 'Enterprise Reporting Access Setup Complete';
PRINT '==================================================================';
GO

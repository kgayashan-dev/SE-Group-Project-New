-- ============================================================================
-- GroupProject Database - Operations System Settings Module
-- Script: backend/SQL/SystemSettings_Access_Setup.sql
-- Description: Canonical AccessID registration and role mappings for System Settings:
--              AccessID 3001: View System Settings (Portal)
--              AccessIDs 3201–3209: Granular Settings Management Permissions
-- Architecture: FINNECT-DIGITAL COMPLIANT Idempotent Access Setup
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting System Settings Access Setup (AccessIDs 3001, 3201-3209)';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Register AccessIDs in dbo.GP_AccessList
-- ============================================================================
MERGE [dbo].[GP_AccessList] AS target
USING (VALUES
    -- Base Portal
    (3001, 3, 'Operations', 'System Settings',                 '/main/settings', 3, 1, 1),

    -- Granular Settings Management Permissions
    (3201, 3, 'Operations', 'Settings — Manage Company Profile',  '/main/settings', 3, 40, 1),
    (3202, 3, 'Operations', 'Settings — Manage General Settings', '/main/settings', 3, 41, 1),
    (3203, 3, 'Operations', 'Settings — Manage Security Settings','/main/settings', 3, 42, 1),
    (3204, 3, 'Operations', 'Settings — Manage Notifications',    '/main/settings', 3, 43, 1),
    (3205, 3, 'Operations', 'Settings — Manage Integrations',     '/main/settings', 3, 44, 1),
    (3206, 3, 'Operations', 'Settings — Manage Document Policies','/main/settings', 3, 45, 1),
    (3207, 3, 'Operations', 'Settings — Manage Number Sequences', '/main/settings', 3, 46, 1),
    (3208, 3, 'Operations', 'Settings — View Audit History',      '/main/settings', 3, 47, 1),
    (3209, 3, 'Operations', 'Settings — Run Integration Health',  '/main/settings', 3, 48, 1)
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
-- Role 1: Administrator (All System Settings access: 3001, 3201-3209)
-- Role 2: HR Manager (General, Company, Notifications, Documents, Sequences, Audit: 3001, 3201, 3202, 3204, 3206, 3207, 3208)
-- ============================================================================
DECLARE @RoleMappings TABLE (
    [RoleID] INT,
    [AccessID] INT
);

INSERT INTO @RoleMappings ([RoleID], [AccessID])
VALUES
    -- Role 1: Administrator
    (1, 3001), (1, 3201), (1, 3202), (1, 3203), (1, 3204),
    (1, 3205), (1, 3206), (1, 3207), (1, 3208), (1, 3209),

    -- Role 2: HR Manager
    (2, 3001), (2, 3201), (2, 3202), (2, 3204), (2, 3206), (2, 3207), (2, 3208);

-- Upsert into dbo.RoleWiseMenuAccess if it exists
IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    MERGE [dbo].[RoleWiseMenuAccess] AS target
    USING @RoleMappings AS source
    ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
    WHEN MATCHED THEN
        UPDATE SET [IsActive] = 1, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = 'System'
    WHEN NOT MATCHED THEN
        INSERT ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (source.[RoleID], source.[AccessID], 1, 'System', SYSUTCDATETIME());

    PRINT '  + Synchronized permissions in dbo.RoleWiseMenuAccess.';
END
GO

PRINT '==================================================================';
PRINT 'System Settings Access Setup Completed Successfully';
PRINT '==================================================================';
GO

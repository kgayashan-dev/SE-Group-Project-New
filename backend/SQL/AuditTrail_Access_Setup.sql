-- ============================================================================
-- GroupProject Database - Security & Business Audit Trail Module
-- Script: backend/SQL/AuditTrail_Access_Setup.sql
-- Description: Canonical AccessID registration and role mappings for Audit Trail:
--              AccessID 2001: View Security Audit Trail (/main/audit)
--              AccessID 2004: View Business Audit Trail (/main/audit)
--              AccessID 2005: View Technical Error Log (/main/audit)
--              AccessID 2006: Export Audit Trail (/main/audit)
--              AccessID 2007: View Sensitive Audit Details (/main/audit)
-- Architecture: FINNECT-DIGITAL COMPLIANT Idempotent Access Setup
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Audit Trail Access Setup (AccessIDs 2001, 2004-2007)';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Register AccessIDs in dbo.GP_AccessList
-- ============================================================================
MERGE [dbo].[GP_AccessList] AS target
USING (VALUES
    -- 2001: Security Audit Trail
    (2001, 2, 'Security', 'View Security Audit Trail',     '/main/audit', 2, 1, 1),

    -- 2004: Business Audit Trail
    (2004, 2, 'Security', 'View Business Audit Trail',     '/main/audit', 2, 4, 1),

    -- 2005: Technical Error Log
    (2005, 2, 'Security', 'View Technical Error Log',      '/main/audit', 2, 5, 1),

    -- 2006: Export Audit Trail
    (2006, 2, 'Security', 'Export Audit Trail',             '/main/audit', 2, 6, 1),

    -- 2007: View Sensitive Audit Details
    (2007, 2, 'Security', 'View Sensitive Audit Details',   '/main/audit', 2, 7, 1)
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
-- Role 1: Administrator (All Audit permissions: 2001, 2004, 2005, 2006, 2007)
-- Role 2: HR Manager (Business Audit & Export: 2004, 2006)
-- Standard / Other Roles: None
-- ============================================================================
DECLARE @RoleMappings TABLE (
    [RoleID] INT,
    [AccessID] INT
);

INSERT INTO @RoleMappings ([RoleID], [AccessID])
VALUES
    -- Role 1: Administrator
    (1, 2001), (1, 2004), (1, 2005), (1, 2006), (1, 2007),

    -- Role 2: HR Manager
    (2, 2004), (2, 2006);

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
PRINT 'Audit Trail Access Setup Completed Successfully';
PRINT '==================================================================';
GO

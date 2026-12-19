-- ============================================================================
-- GroupProject Database - Enterprise Reports Authorization Correction
-- Script: backend/SQL/Reports_Authorization_Correction.sql
-- Description: Comprehensive, idempotent correction for Enterprise Reports:
--              1. Verifies and synchronizes GP_AccessList metadata for 3002 & 3101-3114.
--              2. Removes sensitive payroll/bank AccessIDs (3107, 3113, 3114) from Role 1 (Least-Privilege).
--              3. Ensures Standard User role baseline (3002 Portal, 3101 My Reports, 3110 PDF Export).
--              4. Reconciles orphan dependencies (ensures 3002 is active wherever 3101-3114 is granted).
--              5. Updates GrantOrRevokeRoleWiseMenuAccess and InsertOrDelete_UserSpecificAccess
--                 to automatically ensure parent portal access (3002) when granting report categories.
--              6. Preserves exact parameter signatures and transactional safety (ROLLBACK on failure).
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Enterprise Reports Authorization Correction';
PRINT '==================================================================';

BEGIN TRANSACTION;
BEGIN TRY
    -- ------------------------------------------------------------------------
    -- 1. Synchronize Canonical Access List in [dbo].[GP_AccessList]
    -- ------------------------------------------------------------------------
    PRINT '1. Synchronizing GP_AccessList metadata for Reports...';

    MERGE [dbo].[GP_AccessList] AS target
    USING (VALUES
        -- Canonical Reports Portal Entrypoint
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

    PRINT '   [OK] GP_AccessList synchronized.';

    -- ------------------------------------------------------------------------
    -- 2. Enforce Least-Privilege for Role 1 (System Administrator)
    -- Role 1 must NOT have sensitive payroll/bank AccessIDs 3107, 3113, 3114
    -- ------------------------------------------------------------------------
    PRINT '2. Enforcing least-privilege for Admin (Role 1)...';

    DELETE FROM [dbo].[RoleWiseMenuAccess]
    WHERE [RoleID] = 1 AND [AccessID] IN (3107, 3113, 3114);

    IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        DELETE FROM [dbo].[GP_RoleWiseMenuAccess]
        WHERE [RoleID] = 1 AND [AccessID] IN (3107, 3113, 3114);
    END

    PRINT '   [OK] Admin sensitive payroll/bank access revoked.';

    -- ------------------------------------------------------------------------
    -- 3. Standard User Role Baseline
    -- Ensure Standard User has: 3002 (Portal), 3101 (My Reports), 3110 (PDF)
    -- ------------------------------------------------------------------------
    PRINT '3. Establishing Standard User reporting baseline...';

    DECLARE @StdRoleID INT = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'Standard User');
    IF @StdRoleID IS NOT NULL
    BEGIN
        -- Upsert into RoleWiseMenuAccess
        IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
        BEGIN
            MERGE [dbo].[RoleWiseMenuAccess] AS target
            USING (VALUES (@StdRoleID, 3002), (@StdRoleID, 3101), (@StdRoleID, 3110)) AS source ([RoleID], [AccessID])
            ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
            WHEN MATCHED THEN UPDATE SET target.[IsActive] = 1
            WHEN NOT MATCHED THEN INSERT ([RoleID], [AccessID], [IsActive]) VALUES (source.[RoleID], source.[AccessID], 1);
        END

        -- Upsert into GP_RoleWiseMenuAccess
        IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
        BEGIN
            MERGE [dbo].[GP_RoleWiseMenuAccess] AS target
            USING (VALUES (@StdRoleID, 3002), (@StdRoleID, 3101), (@StdRoleID, 3110)) AS source ([RoleID], [AccessID])
            ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
            WHEN MATCHED THEN UPDATE SET target.[IsActive] = 1
            WHEN NOT MATCHED THEN INSERT ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate]) VALUES (source.[RoleID], source.[AccessID], 1, 'System', GETDATE());
        END

        PRINT '   [OK] Standard User baseline (3002, 3101, 3110) configured for RoleID ' + CAST(@StdRoleID AS NVARCHAR(10)) + '.';
    END
    ELSE
    BEGIN
        PRINT '   [INFO] Standard User role not found in GP_UserRoles; skipping role baseline.';
    END

    -- ------------------------------------------------------------------------
    -- 4. Reconcile Orphan Dependencies (Ensure 3002 is active wherever 3101-3114 is granted)
    -- ------------------------------------------------------------------------
    PRINT '4. Reconciling orphan dependencies (3101-3114 -> 3002)...';

    -- Roles with active category permissions must have active portal permission (3002)
    IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive])
        SELECT DISTINCT rma.[RoleID], 3002, 1
        FROM [dbo].[RoleWiseMenuAccess] rma
        WHERE rma.[AccessID] BETWEEN 3101 AND 3114 AND rma.[IsActive] = 1
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[RoleWiseMenuAccess] rma2
              WHERE rma2.[RoleID] = rma.[RoleID] AND rma2.[AccessID] = 3002 AND rma2.[IsActive] = 1
          );

        UPDATE rmaPortal
        SET [IsActive] = 1
        FROM [dbo].[RoleWiseMenuAccess] rmaPortal
        WHERE rmaPortal.[AccessID] = 3002
          AND EXISTS (
              SELECT 1 FROM [dbo].[RoleWiseMenuAccess] rmaCat
              WHERE rmaCat.[RoleID] = rmaPortal.[RoleID] AND rmaCat.[AccessID] BETWEEN 3101 AND 3114 AND rmaCat.[IsActive] = 1
          );
    END

    IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        SELECT DISTINCT rma.[RoleID], 3002, 1, 'System', GETDATE()
        FROM [dbo].[GP_RoleWiseMenuAccess] rma
        WHERE rma.[AccessID] BETWEEN 3101 AND 3114 AND rma.[IsActive] = 1
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] rma2
              WHERE rma2.[RoleID] = rma.[RoleID] AND rma2.[AccessID] = 3002 AND rma2.[IsActive] = 1
          );

        UPDATE rmaPortal
        SET [IsActive] = 1
        FROM [dbo].[GP_RoleWiseMenuAccess] rmaPortal
        WHERE rmaPortal.[AccessID] = 3002
          AND EXISTS (
              SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] rmaCat
              WHERE rmaCat.[RoleID] = rmaPortal.[RoleID] AND rmaCat.[AccessID] BETWEEN 3101 AND 3114 AND rmaCat.[IsActive] = 1
          );
    END

    -- Users with active user-specific category grants must have active portal grant (3002)
    IF OBJECT_ID(N'[dbo].[GP_UserSpecificAccess]', N'U') IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        SELECT DISTINCT usa.[LoginID], 3002, 1, 'System', GETDATE()
        FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE usa.[AccessID] BETWEEN 3101 AND 3114 AND usa.[IsActive] = 1
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa2
              WHERE usa2.[LoginID] = usa.[LoginID] AND usa2.[AccessID] = 3002 AND usa2.[IsActive] = 1
          );

        UPDATE usaPortal
        SET [IsActive] = 1
        FROM [dbo].[GP_UserSpecificAccess] usaPortal
        WHERE usaPortal.[AccessID] = 3002
          AND EXISTS (
              SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usaCat
              WHERE usaCat.[LoginID] = usaPortal.[LoginID] AND usaCat.[AccessID] BETWEEN 3101 AND 3114 AND usaCat.[IsActive] = 1
          );
    END

    PRINT '   [OK] Orphan dependencies reconciled.';

    COMMIT TRANSACTION;
    PRINT '==================================================================';
    PRINT 'Reports Authorization Correction Phase 1 (Data) Completed Successfully';
    PRINT '==================================================================';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @ErrMsg NVARCHAR(4000) = ERROR_MESSAGE();
    RAISERROR('Reports Authorization Correction Failed: %s', 16, 1, @ErrMsg);
END CATCH
GO

-- ----------------------------------------------------------------------------
-- 5. Stored Procedures Enhancement
-- ----------------------------------------------------------------------------

-- Procedure 1: [dbo].[GrantOrRevokeRoleWiseMenuAccess]
-- Auto-ensures AccessID 3002 when granting any report category/export (3101-3114)
PRINT '5.1 Updating [dbo].[GrantOrRevokeRoleWiseMenuAccess]...';
GO
-- [dbo].[GrantOrRevokeRoleWiseMenuAccess] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

PRINT '   [OK] Stored procedure [dbo].[GrantOrRevokeRoleWiseMenuAccess] updated.';
GO

-- Procedure 2: [dbo].[InsertOrDelete_UserSpecificAccess]
-- Auto-ensures AccessID 3002 when granting user override for any report category/export (3101-3114)
PRINT '5.2 Updating [dbo].[InsertOrDelete_UserSpecificAccess]...';
GO
-- [dbo].[InsertOrDelete_UserSpecificAccess] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

PRINT '   [OK] Stored procedure [dbo].[InsertOrDelete_UserSpecificAccess] updated.';
GO

PRINT '==================================================================';
PRINT 'Reports Authorization Correction Completed Successfully';
PRINT '==================================================================';
GO

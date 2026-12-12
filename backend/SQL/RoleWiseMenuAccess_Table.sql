-- ============================================================================
-- TABLE: [dbo].[RoleWiseMenuAccess]
-- ARCHITECTURE: EXACT FINNECT-DIGITAL-CENTRAL COMPLIANT
-- Maps Roles to Menu/Function Access IDs with full auditing and compatibility
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Deploying dbo.RoleWiseMenuAccess (Finnect Central Standard)...';
GO

-- ============================================================================
-- 1. TABLE CREATION: [dbo].[RoleWiseMenuAccess]
-- ============================================================================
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
ELSE
BEGIN
    PRINT 'Table dbo.RoleWiseMenuAccess already exists.';
END
GO

-- ============================================================================
-- 2. SEED DEFAULT PERMISSIONS FOR ROLE 1 (SYSTEM ADMINISTRATOR)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
    SELECT 1, al.[AccessID], 1, 'System', GETDATE()
    FROM [dbo].[GP_AccessList] al
    WHERE NOT EXISTS (
        SELECT 1 FROM [dbo].[RoleWiseMenuAccess] rma 
        WHERE rma.[RoleID] = 1 AND rma.[AccessID] = al.[AccessID]
    );
    PRINT 'Granted full menu permissions in dbo.RoleWiseMenuAccess for Role 1 (System Administrator).';
END
GO

-- ============================================================================
-- 3. SYNC FROM EXISTING dbo.GP_RoleWiseMenuAccess IF PRESENT
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate], [UpdatedBy], [UpdatedDate])
    SELECT src.[RoleID], src.[AccessID], src.[IsActive], src.[AddedBy], src.[AddedDate], src.[UpdatedBy], src.[UpdatedDate]
    FROM [dbo].[GP_RoleWiseMenuAccess] src
    WHERE NOT EXISTS (
        SELECT 1 FROM [dbo].[RoleWiseMenuAccess] dst 
        WHERE dst.[RoleID] = src.[RoleID] AND dst.[AccessID] = src.[AccessID]
    );
    PRINT 'Synchronized existing records from dbo.GP_RoleWiseMenuAccess into dbo.RoleWiseMenuAccess.';
END
ELSE IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'V') IS NULL
BEGIN
    -- Create view alias for backward compatibility
    EXEC('CREATE VIEW [dbo].[GP_RoleWiseMenuAccess] AS SELECT * FROM [dbo].[RoleWiseMenuAccess];');
    PRINT 'Created compatibility view: dbo.GP_RoleWiseMenuAccess -> dbo.RoleWiseMenuAccess';
END
GO

-- ============================================================================
-- 4. VERIFY RESULTS
-- ============================================================================
SELECT 
    rma.[RoleID],
    rma.[AccessID],
    rma.[IsActive],
    rma.[AddedBy],
    rma.[AddedDate]
FROM [dbo].[RoleWiseMenuAccess] rma
ORDER BY rma.[RoleID], rma.[AccessID];
GO

PRINT '>>> dbo.RoleWiseMenuAccess deployed and verified.';
GO

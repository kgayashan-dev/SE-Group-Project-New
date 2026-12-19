-- ============================================================================
-- GroupProject Database - Designation Table Setup
-- Script: backend/SQL/Designation_Table_Setup.sql
-- Description: Idempotent table setup for dbo.GP_Designations with JobLevelID support.
-- Safety: NEVER drops or recreates GP_Designations. Preserves all existing data.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Checking and preparing dbo.GP_Designations...';

-- 1. Create table only if it does not already exist
IF OBJECT_ID(N'[dbo].[GP_Designations]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Designations]
    (
        [DesignationID]   INT IDENTITY(1,1)   NOT NULL,
        [DesignationCode] NVARCHAR(50)        NOT NULL,
        [DesignationName] NVARCHAR(200)       NOT NULL,
        [DepartmentID]    INT                 NULL,
        [JobLevelID]      INT                 NOT NULL CONSTRAINT DF_GP_Designations_JobLevelID DEFAULT 1,
        [Description]     NVARCHAR(500)       NULL,
        [IsActive]        BIT                 NOT NULL CONSTRAINT DF_GP_Designations_IsActive DEFAULT 1,
        [CreatedDate]     DATETIME            NOT NULL CONSTRAINT DF_GP_Designations_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]       NVARCHAR(100)       NULL,
        [UpdatedDate]     DATETIME            NULL,
        [UpdatedBy]       NVARCHAR(100)       NULL,
        CONSTRAINT PK_GP_Designations PRIMARY KEY CLUSTERED ([DesignationID] ASC)
    );
    PRINT 'Created table [dbo].[GP_Designations].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_Designations] already exists.';
END
GO

-- 2. Safely add verified missing columns using COL_LENGTH
IF COL_LENGTH(N'[dbo].[GP_Designations]', N'DesignationCode') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [DesignationCode] NVARCHAR(50) NULL;
    PRINT 'Added column [DesignationCode] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'DesignationName') IS NULL
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_Designations]', N'DesignationTitle') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_Designations]
        ADD [DesignationName] NVARCHAR(200) NULL;
        EXEC sp_executesql N'
            UPDATE [dbo].[GP_Designations]
            SET [DesignationName] = [DesignationTitle]
            WHERE [DesignationName] IS NULL AND [DesignationTitle] IS NOT NULL;
        ';
        PRINT 'Added and populated [DesignationName] from [DesignationTitle].';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_Designations]
        ADD [DesignationName] NVARCHAR(200) NULL;
        PRINT 'Added column [DesignationName] to dbo.GP_Designations.';
    END
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'DesignationTitle') IS NOT NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations] ALTER COLUMN [DesignationTitle] NVARCHAR(200) NULL;
    PRINT 'Ensured legacy [DesignationTitle] is nullable on dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'DepartmentID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [DepartmentID] INT NULL;
    PRINT 'Added column [DepartmentID] to dbo.GP_Designations.';
END
GO

-- 3. Safely add and migrate JobLevelID
IF COL_LENGTH(N'[dbo].[GP_Designations]', N'JobLevelID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [JobLevelID] INT NULL;
    PRINT 'Added column [JobLevelID] to dbo.GP_Designations.';

    -- Migrate from legacy JobLevel column if it exists
    IF COL_LENGTH(N'[dbo].[GP_Designations]', N'JobLevel') IS NOT NULL
    BEGIN
        EXEC sp_executesql N'
            UPDATE [dbo].[GP_Designations]
            SET [JobLevelID] = [JobLevel]
            WHERE [JobLevelID] IS NULL AND [JobLevel] IS NOT NULL;
        ';
        PRINT 'Migrated legacy [JobLevel] values into [JobLevelID].';
    END

    -- Default any remaining nulls to 1
    EXEC sp_executesql N'
        UPDATE [dbo].[GP_Designations]
        SET [JobLevelID] = 1
        WHERE [JobLevelID] IS NULL;
    ';

    -- Add default constraint
    IF NOT EXISTS (
        SELECT 1 FROM sys.default_constraints 
        WHERE parent_object_id = OBJECT_ID(N'[dbo].[GP_Designations]') 
          AND name = N'DF_GP_Designations_JobLevelID'
    )
    BEGIN
        ALTER TABLE [dbo].[GP_Designations]
        ADD CONSTRAINT DF_GP_Designations_JobLevelID DEFAULT (1) FOR [JobLevelID];
        PRINT 'Added default constraint DF_GP_Designations_JobLevelID.';
    END
END
GO

-- Also ensure legacy JobLevel column exists if needed for backward-compatibility
IF COL_LENGTH(N'[dbo].[GP_Designations]', N'JobLevel') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [JobLevel] INT NOT NULL CONSTRAINT DF_GP_Designations_JobLevel DEFAULT (1);
    PRINT 'Added legacy compatibility column [JobLevel] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'Description') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [Description] NVARCHAR(500) NULL;
    PRINT 'Added column [Description] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'IsActive') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_Designations_IsActive_New DEFAULT 1;
    PRINT 'Added column [IsActive] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'CreatedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_Designations_CreatedDate_New DEFAULT GETDATE();
    PRINT 'Added column [CreatedDate] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'CreatedBy') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [CreatedBy] NVARCHAR(100) NULL;
    PRINT 'Added column [CreatedBy] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'UpdatedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [UpdatedDate] DATETIME NULL;
    PRINT 'Added column [UpdatedDate] to dbo.GP_Designations.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Designations]', N'UpdatedBy') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Designations]
    ADD [UpdatedBy] NVARCHAR(100) NULL;
    PRINT 'Added column [UpdatedBy] to dbo.GP_Designations.';
END
GO

-- 4. Safely create indexes if they do not exist
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Designations_Code' AND object_id = OBJECT_ID(N'[dbo].[GP_Designations]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Designations_Code]
    ON [dbo].[GP_Designations] ([DesignationCode])
    WHERE [DesignationCode] IS NOT NULL;
    PRINT 'Created index [IX_GP_Designations_Code].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Designations_Department_Active' AND object_id = OBJECT_ID(N'[dbo].[GP_Designations]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Designations_Department_Active]
    ON [dbo].[GP_Designations] ([DepartmentID], [IsActive]);
    PRINT 'Created index [IX_GP_Designations_Department_Active].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Designations_JobLevel_Active' AND object_id = OBJECT_ID(N'[dbo].[GP_Designations]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Designations_JobLevel_Active]
    ON [dbo].[GP_Designations] ([JobLevelID], [IsActive]);
    PRINT 'Created index [IX_GP_Designations_JobLevel_Active].';
END
GO

PRINT '>>> dbo.GP_Designations table setup verified and complete.';
GO

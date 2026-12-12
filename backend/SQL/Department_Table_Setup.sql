-- ============================================================================
-- GroupProject Database - Department Table Setup
-- Script: backend/SQL/Department_Table_Setup.sql
-- Description: Idempotent table setup for dbo.GP_Departments.
-- Safety: NEVER drops or recreates GP_Departments. Preserves all data.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Checking and preparing dbo.GP_Departments...';

-- 1. Create table only if it does not already exist
IF OBJECT_ID(N'[dbo].[GP_Departments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Departments]
    (
        [DepartmentID]        INT IDENTITY(1,1)   NOT NULL,
        [DepartmentCode]      NVARCHAR(50)        NOT NULL,
        [DepartmentName]      NVARCHAR(200)       NOT NULL,
        [Description]         NVARCHAR(500)       NULL,
        [ParentDepartmentID]  INT                 NULL,
        [DepartmentHeadID]    INT                 NULL,
        [IsActive]            BIT                 NOT NULL CONSTRAINT DF_GP_Departments_IsActive DEFAULT 1,
        [CreatedDate]         DATETIME            NOT NULL CONSTRAINT DF_GP_Departments_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]           NVARCHAR(100)       NULL,
        [UpdatedDate]         DATETIME            NULL,
        [UpdatedBy]           NVARCHAR(100)       NULL,
        CONSTRAINT PK_GP_Departments PRIMARY KEY CLUSTERED ([DepartmentID] ASC)
    );
    PRINT 'Created table [dbo].[GP_Departments].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_Departments] already exists.';
END
GO

-- 2. Safely add missing columns using COL_LENGTH
IF COL_LENGTH(N'[dbo].[GP_Departments]', N'DepartmentCode') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [DepartmentCode] NVARCHAR(50) NULL;
    PRINT 'Added column [DepartmentCode] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'DepartmentName') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [DepartmentName] NVARCHAR(200) NULL;
    PRINT 'Added column [DepartmentName] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'Description') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [Description] NVARCHAR(500) NULL;
    PRINT 'Added column [Description] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'ParentDepartmentID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [ParentDepartmentID] INT NULL;
    PRINT 'Added column [ParentDepartmentID] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'DepartmentHeadID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [DepartmentHeadID] INT NULL;
    PRINT 'Added column [DepartmentHeadID] to dbo.GP_Departments.';
END
GO

-- If ManagerEmployeeID exists, keep DepartmentHeadID aligned with it
IF COL_LENGTH(N'[dbo].[GP_Departments]', N'ManagerEmployeeID') IS NOT NULL
   AND COL_LENGTH(N'[dbo].[GP_Departments]', N'DepartmentHeadID') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        UPDATE [dbo].[GP_Departments]
        SET [DepartmentHeadID] = [ManagerEmployeeID]
        WHERE [DepartmentHeadID] IS NULL AND [ManagerEmployeeID] IS NOT NULL;
    ';
    PRINT 'Synchronized existing [ManagerEmployeeID] values to [DepartmentHeadID].';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'IsActive') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_Departments_IsActive_New DEFAULT 1;
    PRINT 'Added column [IsActive] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'CreatedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_Departments_CreatedDate_New DEFAULT GETDATE();
    PRINT 'Added column [CreatedDate] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'CreatedBy') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [CreatedBy] NVARCHAR(100) NULL;
    PRINT 'Added column [CreatedBy] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'UpdatedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [UpdatedDate] DATETIME NULL;
    PRINT 'Added column [UpdatedDate] to dbo.GP_Departments.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Departments]', N'UpdatedBy') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Departments]
    ADD [UpdatedBy] NVARCHAR(100) NULL;
    PRINT 'Added column [UpdatedBy] to dbo.GP_Departments.';
END
GO

-- 3. Safely create indexes if they do not exist
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Departments_Code' AND object_id = OBJECT_ID(N'[dbo].[GP_Departments]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Departments_Code]
    ON [dbo].[GP_Departments] ([DepartmentCode])
    WHERE [DepartmentCode] IS NOT NULL;
    PRINT 'Created index [IX_GP_Departments_Code].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Departments_Parent' AND object_id = OBJECT_ID(N'[dbo].[GP_Departments]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Departments_Parent]
    ON [dbo].[GP_Departments] ([ParentDepartmentID]);
    PRINT 'Created index [IX_GP_Departments_Parent].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Departments_Head' AND object_id = OBJECT_ID(N'[dbo].[GP_Departments]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Departments_Head]
    ON [dbo].[GP_Departments] ([DepartmentHeadID]);
    PRINT 'Created index [IX_GP_Departments_Head].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Departments_IsActive' AND object_id = OBJECT_ID(N'[dbo].[GP_Departments]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Departments_IsActive]
    ON [dbo].[GP_Departments] ([IsActive]);
    PRINT 'Created index [IX_GP_Departments_IsActive].';
END
GO

PRINT '>>> dbo.GP_Departments setup verified and complete.';
GO
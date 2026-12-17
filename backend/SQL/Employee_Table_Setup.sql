-- ============================================================================
-- GroupProject Database - Employee Table Setup
-- Script: backend/SQL/Employee_Table_Setup.sql
-- Description: Idempotent table setup for dbo.GP_Employees.
-- Safety: NEVER drops or recreates GP_Employees. Preserves all data.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Checking and preparing dbo.GP_Employees...';

-- 1. Create table only if it does not already exist
IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Employees]
    (
        [EmployeeID]            INT IDENTITY(1,1)   NOT NULL,
        [EmployeeNumber]        NVARCHAR(50)        NOT NULL,
        [LoginID]               NVARCHAR(50)        NULL,   -- User-link column (nullable)
        [BiometricEmployeeCode] NVARCHAR(100)       NULL,
        [FirstName]             NVARCHAR(150)       NOT NULL,
        [LastName]              NVARCHAR(150)       NULL,
        [DisplayName]           NVARCHAR(300)       NULL,
        [NIC]                   NVARCHAR(20)        NULL,
        [DateOfBirth]           DATE                NULL,
        [Gender]                NVARCHAR(30)        NULL,
        [Email]                 NVARCHAR(256)       NULL,
        [ContactNumber]         NVARCHAR(20)        NULL,
        [Address]               NVARCHAR(500)       NULL,
        [DepartmentID]          INT                 NULL,
        [DesignationID]         INT                 NULL,
        [ManagerEmployeeID]     INT                 NULL,
        [EmploymentType]        NVARCHAR(50)        NULL,
        [HireDate]              DATE                NULL,
        [TerminationDate]       DATE                NULL,
        [EmploymentStatus]      NVARCHAR(50)        NOT NULL CONSTRAINT DF_GP_Employees_EmploymentStatus DEFAULT N'Active',
        [IsActive]              BIT                 NOT NULL CONSTRAINT DF_GP_Employees_IsActive DEFAULT 1,
        [CreatedDate]           DATETIME            NOT NULL CONSTRAINT DF_GP_Employees_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]             NVARCHAR(100)       NULL,
        [UpdatedDate]           DATETIME            NULL,
        [UpdatedBy]             NVARCHAR(100)       NULL,
        CONSTRAINT PK_GP_Employees PRIMARY KEY CLUSTERED ([EmployeeID] ASC)
    )
    PRINT 'Created table [dbo].[GP_Employees].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_Employees] already exists.';
END
GO

-- 2. Confirm user-link column exists, safely adding it if missing and reconciling with legacy UserID
IF COL_LENGTH(N'[dbo].[GP_Employees]', N'LoginID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [LoginID] NVARCHAR(50) NULL;
    PRINT 'Added missing user-link column [LoginID] to dbo.GP_Employees.';
END
ELSE
BEGIN
    PRINT 'User-link column [LoginID] confirmed present in dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'UserID') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        UPDATE [dbo].[GP_Employees]
        SET [LoginID] = [UserID]
        WHERE [LoginID] IS NULL AND [UserID] IS NOT NULL;
    ';
    PRINT 'Reconciled canonical [LoginID] from legacy [UserID].';
END
GO

-- 3. Safely check other required columns using COL_LENGTH
IF COL_LENGTH(N'[dbo].[GP_Employees]', N'EmployeeNumber') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [EmployeeNumber] NVARCHAR(50) NULL;
    PRINT 'Added column [EmployeeNumber] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'FirstName') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [FirstName] NVARCHAR(150) NULL;
    PRINT 'Added column [FirstName] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'LastName') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [LastName] NVARCHAR(150) NULL;
    PRINT 'Added column [LastName] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'DisplayName') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [DisplayName] NVARCHAR(300) NULL;
    PRINT 'Added column [DisplayName] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'FullName') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        UPDATE [dbo].[GP_Employees]
        SET [DisplayName] = [FullName]
        WHERE [DisplayName] IS NULL AND [FullName] IS NOT NULL;
    ';
    PRINT 'Reconciled canonical [DisplayName] from legacy [FullName].';
END
GO

EXEC sp_executesql N'
    UPDATE [dbo].[GP_Employees]
    SET [DisplayName] = LTRIM(RTRIM(CONCAT([FirstName], '' '', ISNULL([LastName], ''''))))
    WHERE ([DisplayName] IS NULL OR LTRIM(RTRIM([DisplayName])) = '''')
      AND [FirstName] IS NOT NULL;
';
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'Email') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [Email] NVARCHAR(256) NULL;
    PRINT 'Added column [Email] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'WorkEmail') IS NOT NULL OR COL_LENGTH(N'[dbo].[GP_Employees]', N'PersonalEmail') IS NOT NULL
BEGIN
    DECLARE @EmailSyncSql NVARCHAR(MAX) = N'
        UPDATE [dbo].[GP_Employees]
        SET [Email] = COALESCE(
            NULLIF(LTRIM(RTRIM(' + CASE WHEN COL_LENGTH(N'[dbo].[GP_Employees]', N'WorkEmail') IS NOT NULL THEN N'[WorkEmail]' ELSE N'NULL' END + N')), ''''),
            NULLIF(LTRIM(RTRIM(' + CASE WHEN COL_LENGTH(N'[dbo].[GP_Employees]', N'PersonalEmail') IS NOT NULL THEN N'[PersonalEmail]' ELSE N'NULL' END + N')), '''')
        )
        WHERE [Email] IS NULL;
    ';
    EXEC sp_executesql @EmailSyncSql;
    PRINT 'Reconciled canonical [Email] from legacy [WorkEmail]/[PersonalEmail].';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'DepartmentID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [DepartmentID] INT NULL;
    PRINT 'Added column [DepartmentID] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'DesignationID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [DesignationID] INT NULL;
    PRINT 'Added column [DesignationID] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'HireDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [HireDate] DATE NULL;
    PRINT 'Added column [HireDate] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'EmploymentType') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [EmploymentType] NVARCHAR(50) NULL;
    PRINT 'Added column [EmploymentType] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'EmploymentStatus') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [EmploymentStatus] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_Employees_EmploymentStatus_New DEFAULT N'Active';
    PRINT 'Added column [EmploymentStatus] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'IsActive') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_Employees_IsActive_New DEFAULT 1;
    PRINT 'Added column [IsActive] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'JobLevelID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees]
    ADD [JobLevelID] INT NULL;
    PRINT 'Added column [JobLevelID] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'JobLevelID') IS NOT NULL
   AND OBJECT_ID(N'[dbo].[GP_Designations]', N'U') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        UPDATE e
        SET e.[JobLevelID] = d.[JobLevelID]
        FROM [dbo].[GP_Employees] e
        JOIN [dbo].[GP_Designations] d ON e.[DesignationID] = d.[DesignationID]
        WHERE e.[JobLevelID] IS NULL AND d.[JobLevelID] IS NOT NULL;
    ';
    PRINT 'Synchronized employee [JobLevelID] from assigned [DesignationID].';
END
GO

-- 4. Safely create indexes if they do not exist
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_EmployeeNumber' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_EmployeeNumber]
    ON [dbo].[GP_Employees] ([EmployeeNumber]);
    PRINT 'Created index [IX_GP_Employees_EmployeeNumber].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_LoginID' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_LoginID]
    ON [dbo].[GP_Employees] ([LoginID])
    WHERE [LoginID] IS NOT NULL;
    PRINT 'Created index [IX_GP_Employees_LoginID].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_DepartmentID' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_DepartmentID]
    ON [dbo].[GP_Employees] ([DepartmentID]);
    PRINT 'Created index [IX_GP_Employees_DepartmentID].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_DesignationID' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_DesignationID]
    ON [dbo].[GP_Employees] ([DesignationID]);
    PRINT 'Created index [IX_GP_Employees_DesignationID].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_IsActive' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_IsActive]
    ON [dbo].[GP_Employees] ([IsActive]);
    PRINT 'Created index [IX_GP_Employees_IsActive].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_ManagerEmployeeID' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_ManagerEmployeeID]
    ON [dbo].[GP_Employees] ([ManagerEmployeeID])
    WHERE [ManagerEmployeeID] IS NOT NULL;
    PRINT 'Created index [IX_GP_Employees_ManagerEmployeeID].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_Employees_JobLevelID' AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Employees_JobLevelID]
    ON [dbo].[GP_Employees] ([JobLevelID])
    WHERE [JobLevelID] IS NOT NULL;
    PRINT 'Created index [IX_GP_Employees_JobLevelID].';
END
GO

PRINT '>>> dbo.GP_Employees setup verified and complete.';
GO

-- 4b. Reconcile Sri Lankan EPF / ETF statutory membership columns
IF COL_LENGTH(N'[dbo].[GP_Employees]', N'EPFNumber') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees] ADD [EPFNumber] NVARCHAR(50) NULL;
    PRINT 'Added column [EPFNumber] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'EPFNumber') IS NOT NULL
   AND NOT EXISTS (
       SELECT 1 FROM sys.indexes
       WHERE name = N'UX_GP_Employees_EPFNumber'
         AND object_id = OBJECT_ID(N'[dbo].[GP_Employees]')
   )
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_GP_Employees_EPFNumber]
        ON [dbo].[GP_Employees] ([EPFNumber])
        WHERE [EPFNumber] IS NOT NULL;
    PRINT 'Created filtered unique index [UX_GP_Employees_EPFNumber] on dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'ETFNumber') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees] ADD [ETFNumber] NVARCHAR(50) NULL;
    PRINT 'Added column [ETFNumber] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'IsEpfApplicable') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees] ADD [IsEpfApplicable] BIT NOT NULL CONSTRAINT DF_GP_Employees_IsEpfApplicable DEFAULT 1;
    PRINT 'Added column [IsEpfApplicable] to dbo.GP_Employees.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_Employees]', N'IsEtfApplicable') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Employees] ADD [IsEtfApplicable] BIT NOT NULL CONSTRAINT DF_GP_Employees_IsEtfApplicable DEFAULT 1;
    PRINT 'Added column [IsEtfApplicable] to dbo.GP_Employees.';
END
GO

-- 5. Secure employee-document metadata. Binary files are stored outside wwwroot.
IF OBJECT_ID(N'[dbo].[GP_EmployeeDocuments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeDocuments]
    (
        [EmployeeDocumentID] BIGINT IDENTITY(1,1) NOT NULL,
        [EmployeeID]         INT                  NOT NULL,
        [DocumentType]       NVARCHAR(30)         NOT NULL,
        [OriginalFileName]   NVARCHAR(260)        NOT NULL,
        [StoredFileName]     NVARCHAR(100)        NOT NULL,
        [ContentType]        NVARCHAR(100)        NOT NULL,
        [FileSize]           BIGINT               NOT NULL,
        [Notes]              NVARCHAR(500)        NULL,
        [UploadedBy]         NVARCHAR(100)        NULL,
        [UploadedDate]       DATETIME2(0)         NOT NULL CONSTRAINT [DF_GP_EmployeeDocuments_UploadedDate] DEFAULT SYSUTCDATETIME(),
        [IsActive]           BIT                  NOT NULL CONSTRAINT [DF_GP_EmployeeDocuments_IsActive] DEFAULT 1,
        [ArchivedBy]         NVARCHAR(100)        NULL,
        [ArchivedDate]       DATETIME2(0)         NULL,
        CONSTRAINT [PK_GP_EmployeeDocuments] PRIMARY KEY CLUSTERED ([EmployeeDocumentID]),
        CONSTRAINT [FK_GP_EmployeeDocuments_Employee] FOREIGN KEY ([EmployeeID])
            REFERENCES [dbo].[GP_Employees] ([EmployeeID]),
        CONSTRAINT [CK_GP_EmployeeDocuments_Type] CHECK ([DocumentType] IN (N'NIC', N'BANK_BOOK', N'CONTRACT', N'CERTIFICATE', N'OTHER')),
        CONSTRAINT [CK_GP_EmployeeDocuments_FileSize] CHECK ([FileSize] > 0 AND [FileSize] <= 5242880)
    );

    CREATE UNIQUE NONCLUSTERED INDEX [UX_GP_EmployeeDocuments_StoredFileName]
        ON [dbo].[GP_EmployeeDocuments] ([StoredFileName]);

    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeDocuments_Employee_Active]
        ON [dbo].[GP_EmployeeDocuments] ([EmployeeID], [IsActive], [UploadedDate] DESC);

    PRINT 'Created table [dbo].[GP_EmployeeDocuments].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_EmployeeDocuments] already exists.';
END
GO

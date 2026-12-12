-- ============================================================================
-- GroupProject Database - Enterprise HR Reporting & Analytics Module
-- Script: backend/SQL/Reporting_Table_Setup.sql
-- Description: Canonical DDL and schema setup for Enterprise Reporting tables:
--              1. dbo.GP_ReportDefinitions
--              2. dbo.GP_ReportScopeAssignments
--              3. dbo.GP_ReportExportHistory
--              4. dbo.GP_ReportJobs
-- Architecture: FINNECT-DIGITAL Idempotent Schema Setup
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Enterprise Reporting Table Setup';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Table: dbo.GP_ReportDefinitions
-- Holds the enterprise report catalogue, categories, access constraints,
-- default and permitted scopes, sensitive data flags, and output format support.
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_ReportDefinitions]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_ReportDefinitions] (
        [ReportID]              INT IDENTITY(1,1)   NOT NULL PRIMARY KEY,
        [ReportCode]            NVARCHAR(50)        NOT NULL,
        [ReportName]            NVARCHAR(150)       NOT NULL,
        [Description]           NVARCHAR(500)       NULL,
        [ReportCategory]        NVARCHAR(50)        NOT NULL,
        [RequiredAccessID]      INT                 NOT NULL,
        [DefaultScope]          NVARCHAR(50)        NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_DefaultScope] DEFAULT ('SELF'),
        [AllowedScopes]         NVARCHAR(250)       NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_AllowedScopes] DEFAULT ('SELF'),
        [ContainsPersonalData]  BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_ContainsPersonalData] DEFAULT (0),
        [ContainsSalaryData]    BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_ContainsSalaryData] DEFAULT (0),
        [ContainsBankData]      BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_ContainsBankData] DEFAULT (0),
        [ContainsAuditData]     BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_ContainsAuditData] DEFAULT (0),
        [SupportsScreen]        BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_SupportsScreen] DEFAULT (1),
        [SupportsPDF]           BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_SupportsPDF] DEFAULT (1),
        [SupportsExcel]         BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_SupportsExcel] DEFAULT (1),
        [SupportsCSV]           BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_SupportsCSV] DEFAULT (1),
        [MaximumScreenRows]     INT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_MaximumScreenRows] DEFAULT (500),
        [MaximumExportRows]     INT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_MaximumExportRows] DEFAULT (50000),
        [SortOrder]             INT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_SortOrder] DEFAULT (0),
        [IsActive]              BIT                 NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_IsActive] DEFAULT (1),
        [CreatedDate]           DATETIME2(7)        NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]             NVARCHAR(100)       NULL,
        [UpdatedDate]           DATETIME2(7)        NOT NULL CONSTRAINT [DF_GP_ReportDefinitions_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]             NVARCHAR(100)       NULL
    );
    PRINT '  + Created table: [dbo].[GP_ReportDefinitions]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_ReportDefinitions] already exists.';
END
GO

-- Unique Index on ReportCode
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UQ_GP_ReportDefinitions_ReportCode' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_ReportDefinitions]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_ReportDefinitions_ReportCode]
    ON [dbo].[GP_ReportDefinitions] ([ReportCode]);
    PRINT '  + Created unique index [UQ_GP_ReportDefinitions_ReportCode]';
END
GO

-- Index on Category and IsActive
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_ReportDefinitions_Category_Active' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_ReportDefinitions]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_ReportDefinitions_Category_Active]
    ON [dbo].[GP_ReportDefinitions] ([ReportCategory], [IsActive], [SortOrder]);
    PRINT '  + Created index [IX_GP_ReportDefinitions_Category_Active]';
END
GO

-- ============================================================================
-- 2. Table: dbo.GP_ReportScopeAssignments
-- Stores explicit departmental/organizational scope assignments for HR users
-- where scope cannot be derived solely from line management hierarchy.
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_ReportScopeAssignments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_ReportScopeAssignments] (
        [ReportScopeAssignmentID] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [LoginID]                 NVARCHAR(100)     NOT NULL,
        [EmployeeID]              INT               NULL,
        [DepartmentID]            INT               NULL,
        [ScopeType]               NVARCHAR(50)      NOT NULL, -- 'DEPARTMENT', 'DEPARTMENT_TREE', 'ORGANIZATION'
        [EffectiveFrom]           DATE              NOT NULL,
        [EffectiveTo]             DATE              NULL,
        [IsActive]                BIT               NOT NULL CONSTRAINT [DF_GP_ReportScopeAssignments_IsActive] DEFAULT (1),
        [CreatedDate]             DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_ReportScopeAssignments_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]               NVARCHAR(100)     NULL,
        [UpdatedDate]             DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_ReportScopeAssignments_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]               NVARCHAR(100)     NULL
    );
    PRINT '  + Created table: [dbo].[GP_ReportScopeAssignments]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_ReportScopeAssignments] already exists.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_ReportScopeAssignments_Lookup' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_ReportScopeAssignments]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_ReportScopeAssignments_Lookup]
    ON [dbo].[GP_ReportScopeAssignments] ([LoginID], [IsActive], [EffectiveFrom], [EffectiveTo]);
    PRINT '  + Created index [IX_GP_ReportScopeAssignments_Lookup]';
END
GO

-- ============================================================================
-- 3. Table: dbo.GP_ReportExportHistory
-- Complete audit trail for report previews and document exports (PDF, Excel, CSV).
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_ReportExportHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_ReportExportHistory] (
        [ExportHistoryID]     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [ReportID]            INT                  NOT NULL,
        [ReportCode]          NVARCHAR(50)         NOT NULL,
        [RequestedBy]         NVARCHAR(100)        NOT NULL,
        [ResolvedEmployeeID]  INT                  NULL,
        [ResolvedScope]       NVARCHAR(50)         NOT NULL,
        [FilterJson]          NVARCHAR(MAX)        NULL,
        [ExportFormat]        NVARCHAR(20)         NOT NULL, -- 'PREVIEW', 'PDF', 'EXCEL', 'CSV'
        [RecordCount]         INT                  NOT NULL CONSTRAINT [DF_GP_ReportExportHistory_RecordCount] DEFAULT (0),
        [FileName]            NVARCHAR(255)        NULL,
        [RequestDate]         DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_ReportExportHistory_RequestDate] DEFAULT (SYSUTCDATETIME()),
        [CompletionDate]      DATETIME2(7)         NULL,
        [ExportStatus]        NVARCHAR(20)         NOT NULL CONSTRAINT [DF_GP_ReportExportHistory_ExportStatus] DEFAULT ('COMPLETED'),
        [FailureReason]       NVARCHAR(500)        NULL,
        [IPAddress]           NVARCHAR(50)         NULL,
        [UserAgent]           NVARCHAR(255)        NULL
    );
    PRINT '  + Created table: [dbo].[GP_ReportExportHistory]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_ReportExportHistory] already exists.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_ReportExportHistory_User_Date' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_ReportExportHistory]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_ReportExportHistory_User_Date]
    ON [dbo].[GP_ReportExportHistory] ([RequestedBy], [RequestDate] DESC);
    PRINT '  + Created index [IX_GP_ReportExportHistory_User_Date]';
END
GO

-- ============================================================================
-- 4. Table: dbo.GP_ReportJobs
-- Asynchronous report execution job tracking for large or long-running queries.
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_ReportJobs]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_ReportJobs] (
        [ReportJobID]         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [ReportID]            INT                  NOT NULL,
        [RequestedBy]         NVARCHAR(100)        NOT NULL,
        [ResolvedScope]       NVARCHAR(50)         NOT NULL,
        [FilterJson]          NVARCHAR(MAX)        NULL,
        [ExportFormat]        NVARCHAR(20)         NOT NULL,
        [JobStatus]           NVARCHAR(20)         NOT NULL CONSTRAINT [DF_GP_ReportJobs_JobStatus] DEFAULT ('COMPLETED'),
        [ProgressPercentage]  INT                  NOT NULL CONSTRAINT [DF_GP_ReportJobs_ProgressPercentage] DEFAULT (100),
        [RequestedDate]       DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_ReportJobs_RequestedDate] DEFAULT (SYSUTCDATETIME()),
        [StartedDate]         DATETIME2(7)         NULL,
        [CompletedDate]       DATETIME2(7)         NULL,
        [ExpiresDate]         DATETIME2(7)         NULL,
        [FileReference]       NVARCHAR(500)        NULL,
        [FailureReason]       NVARCHAR(500)        NULL
    );
    PRINT '  + Created table: [dbo].[GP_ReportJobs]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_ReportJobs] already exists.';
END
GO

PRINT '==================================================================';
PRINT 'Enterprise Reporting Table Setup Complete';
PRINT '==================================================================';
GO

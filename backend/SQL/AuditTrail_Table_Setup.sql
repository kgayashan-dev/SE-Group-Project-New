-- ============================================================================
-- Script: backend/SQL/AuditTrail_Table_Setup.sql
-- Module: Security & Business Audit Trail (FINNECT Central Enterprise Compliant)
-- Purpose: Harmonize and enhance dbo.AuditTrail and dbo.ErrorLog tables
--          Supports Security Audit Trail, Business Audit Trail, and Technical Error Log
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Audit Trail & Error Log Schema Harmonization';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Table: [dbo].[AuditTrail]
-- Reconciled Enterprise Schema (100% Backward Compatible with Existing Callers)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[AuditTrail]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[AuditTrail] (
        [AuditId]                BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [EventDateTime]          DATETIME2(7)         NOT NULL DEFAULT SYSUTCDATETIME(),
        [TimestampUtc]           DATETIME2(7)         NOT NULL DEFAULT SYSUTCDATETIME(),
        [CorrelationID]          NVARCHAR(100)        NULL,
        [Module]                 NVARCHAR(100)        NULL DEFAULT 'General',
        [EventCategory]          NVARCHAR(50)         NOT NULL DEFAULT 'BUSINESS',
        [ActionType]             VARCHAR(50)          NOT NULL,
        [TableName]              NVARCHAR(100)        NOT NULL,
        [RecordId]               NVARCHAR(100)        NOT NULL DEFAULT 'N/A',
        [PerformedByLoginID]     NVARCHAR(100)        NULL,
        [PerformedByEmployeeID]  INT                  NULL,
        [AffectedUserID]         NVARCHAR(100)        NULL,
        [UserId]                 NVARCHAR(100)        NULL,
        [UserRole]               NVARCHAR(50)         NULL,
        [IPAddress]              VARCHAR(50)          NULL,
        [UserAgent]              NVARCHAR(500)        NULL,
        [HttpMethod]             VARCHAR(10)          NULL,
        [RequestPath]            NVARCHAR(255)        NULL,
        [OldValues]              NVARCHAR(MAX)        NULL,
        [NewValues]              NVARCHAR(MAX)        NULL,
        [AffectedColumns]        NVARCHAR(MAX)        NULL,
        [Result]                 VARCHAR(20)          NOT NULL DEFAULT 'SUCCESS',
        [FailureReason]          NVARCHAR(1000)       NULL,
        [Narration]              NVARCHAR(MAX)        NULL,
        [Severity]               VARCHAR(20)          NOT NULL DEFAULT 'INFORMATION',
        [Source]                 NVARCHAR(50)         NOT NULL DEFAULT 'WEB_API'
    );
    PRINT '  + Created table: [dbo].[AuditTrail]';
END
ELSE
BEGIN
    -- Widen existing columns if needed
    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'ActionType') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ALTER COLUMN [ActionType] VARCHAR(50) NOT NULL;
        PRINT '  + Widened [ActionType] to VARCHAR(50).';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'UserAgent') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ALTER COLUMN [UserAgent] NVARCHAR(500) NULL;
        PRINT '  + Widened [UserAgent] to NVARCHAR(500).';
    END

    -- Add new harmonized columns if missing
    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'EventDateTime') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [EventDateTime] DATETIME2(7) NOT NULL DEFAULT SYSUTCDATETIME();
        PRINT '  + Added column [EventDateTime] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'CorrelationID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [CorrelationID] NVARCHAR(100) NULL;
        PRINT '  + Added column [CorrelationID] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'EventCategory') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [EventCategory] NVARCHAR(50) NOT NULL DEFAULT 'BUSINESS';
        PRINT '  + Added column [EventCategory] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'PerformedByLoginID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [PerformedByLoginID] NVARCHAR(100) NULL;
        PRINT '  + Added column [PerformedByLoginID] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'PerformedByEmployeeID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [PerformedByEmployeeID] INT NULL;
        PRINT '  + Added column [PerformedByEmployeeID] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'AffectedUserID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [AffectedUserID] NVARCHAR(100) NULL;
        PRINT '  + Added column [AffectedUserID] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'HttpMethod') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [HttpMethod] VARCHAR(10) NULL;
        PRINT '  + Added column [HttpMethod] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'RequestPath') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [RequestPath] NVARCHAR(255) NULL;
        PRINT '  + Added column [RequestPath] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'Result') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [Result] VARCHAR(20) NOT NULL DEFAULT 'SUCCESS';
        PRINT '  + Added column [Result] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'FailureReason') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [FailureReason] NVARCHAR(1000) NULL;
        PRINT '  + Added column [FailureReason] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'Severity') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [Severity] VARCHAR(20) NOT NULL DEFAULT 'INFORMATION';
        PRINT '  + Added column [Severity] to [dbo].[AuditTrail].';
    END

    IF COL_LENGTH(N'[dbo].[AuditTrail]', N'Source') IS NULL
    BEGIN
        ALTER TABLE [dbo].[AuditTrail] ADD [Source] NVARCHAR(50) NOT NULL DEFAULT 'WEB_API';
        PRINT '  + Added column [Source] to [dbo].[AuditTrail].';
    END
END
GO

-- Backfill legacy records to synchronize dual columns
UPDATE [dbo].[AuditTrail]
SET [EventDateTime] = [TimestampUtc]
WHERE [EventDateTime] IS NULL AND [TimestampUtc] IS NOT NULL;

UPDATE [dbo].[AuditTrail]
SET [TimestampUtc] = [EventDateTime]
WHERE [TimestampUtc] IS NULL AND [EventDateTime] IS NOT NULL;

UPDATE [dbo].[AuditTrail]
SET [PerformedByLoginID] = [UserId]
WHERE [PerformedByLoginID] IS NULL AND [UserId] IS NOT NULL;

UPDATE [dbo].[AuditTrail]
SET [UserId] = [PerformedByLoginID]
WHERE [UserId] IS NULL AND [PerformedByLoginID] IS NOT NULL;

UPDATE [dbo].[AuditTrail]
SET [EventCategory] = CASE
    WHEN [Module] IN ('Authentication', 'Security', 'User Administration') OR [ActionType] IN ('LOGIN', 'LOGOUT', 'LOCKOUT', 'PASSWORD_RESET', 'PASSWORD_CHANGE', 'UNAUTHORIZED_ACCESS', 'ACCESS_DENIED', 'VIEW_SENSITIVE') THEN 'SECURITY'
    WHEN [Module] = 'Reporting' OR [ActionType] LIKE 'REPORT_%' THEN 'REPORT'
    WHEN [ActionType] LIKE '%VIEW%' THEN 'DATA_ACCESS'
    ELSE 'BUSINESS'
END
WHERE [EventCategory] IS NULL OR [EventCategory] = '';
GO

-- Create Indexes for Paged Audit Queries
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditTrail_Category_Date' AND object_id = OBJECT_ID(N'[dbo].[AuditTrail]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_AuditTrail_Category_Date]
    ON [dbo].[AuditTrail] ([EventCategory], [EventDateTime] DESC)
    INCLUDE ([AuditId], [Module], [ActionType], [Result], [Severity], [PerformedByLoginID]);
    PRINT '  + Created index [IX_AuditTrail_Category_Date].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditTrail_Correlation' AND object_id = OBJECT_ID(N'[dbo].[AuditTrail]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_AuditTrail_Correlation]
    ON [dbo].[AuditTrail] ([CorrelationID])
    WHERE [CorrelationID] IS NOT NULL;
    PRINT '  + Created index [IX_AuditTrail_Correlation].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditTrail_ActionType' AND object_id = OBJECT_ID(N'[dbo].[AuditTrail]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_AuditTrail_ActionType]
    ON [dbo].[AuditTrail] ([ActionType], [EventDateTime] DESC);
    PRINT '  + Created index [IX_AuditTrail_ActionType].';
END
GO

-- ============================================================================
-- 2. Table: [dbo].[ErrorLog]
-- Reconciled Technical Error Log (with Correlation ID & Stack Trace)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[ErrorLog]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ErrorLog] (
        [ErrorLogID]     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [CorrelationId]  NVARCHAR(100)        NULL,
        [Module]         NVARCHAR(100)        NULL DEFAULT 'General',
        [ProcName]       NVARCHAR(256)        NULL,
        [ErrorNumber]    INT                  NULL,
        [ErrorSeverity]  INT                  NULL,
        [ErrorState]     INT                  NULL,
        [ErrorProcedure] NVARCHAR(256)        NULL,
        [ErrorLine]      INT                  NULL,
        [ErrorMessage]   NVARCHAR(MAX)        NOT NULL,
        [StackTrace]     NVARCHAR(MAX)        NULL,
        [RequestPath]    NVARCHAR(255)        NULL,
        [HttpMethod]     VARCHAR(10)          NULL,
        [ErrorDate]      DATETIME2(7)         NOT NULL DEFAULT SYSUTCDATETIME(),
        [UserID]         NVARCHAR(100)        NULL,
        [IPAddress]      VARCHAR(50)          NULL,
        [UserAgent]      NVARCHAR(500)        NULL
    );
    PRINT '  + Created table: [dbo].[ErrorLog]';
END
ELSE
BEGIN
    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'ErrorLogID') IS NOT NULL AND COL_LENGTH(N'[dbo].[ErrorLog]', N'ErrorID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [ErrorID] AS [ErrorLogID];
        PRINT '  + Added computed alias [ErrorID] to [dbo].[ErrorLog].';
    END

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'CorrelationId') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [CorrelationId] NVARCHAR(100) NULL;
        PRINT '  + Added column [CorrelationId] to [dbo].[ErrorLog].';
    END

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'StackTrace') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [StackTrace] NVARCHAR(MAX) NULL;
        PRINT '  + Added column [StackTrace] to [dbo].[ErrorLog].';
    END

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'RequestPath') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [RequestPath] NVARCHAR(255) NULL;
        PRINT '  + Added column [RequestPath] to [dbo].[ErrorLog].';
    END

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'HttpMethod') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [HttpMethod] VARCHAR(10) NULL;
        PRINT '  + Added column [HttpMethod] to [dbo].[ErrorLog].';
    END

    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'UserAgent') IS NULL
    BEGIN
        ALTER TABLE [dbo].[ErrorLog] ADD [UserAgent] NVARCHAR(500) NULL;
        PRINT '  + Added column [UserAgent] to [dbo].[ErrorLog].';
    END
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ErrorLog_Correlation' AND object_id = OBJECT_ID(N'[dbo].[ErrorLog]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_ErrorLog_Correlation]
    ON [dbo].[ErrorLog] ([CorrelationId])
    WHERE [CorrelationId] IS NOT NULL;
    PRINT '  + Created index [IX_ErrorLog_Correlation].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ErrorLog_Created' AND object_id = OBJECT_ID(N'[dbo].[ErrorLog]'))
BEGIN
    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'CreatedDate') IS NOT NULL
        CREATE NONCLUSTERED INDEX [IX_ErrorLog_Created] ON [dbo].[ErrorLog] ([CreatedDate] DESC);
    ELSE IF COL_LENGTH(N'[dbo].[ErrorLog]', N'ErrorDate') IS NOT NULL
        CREATE NONCLUSTERED INDEX [IX_ErrorLog_Created] ON [dbo].[ErrorLog] ([ErrorDate] DESC);
    PRINT '  + Created index [IX_ErrorLog_Created].';
END
GO

PRINT '==================================================================';
PRINT 'Audit Trail & Error Log Schema Setup Completed Successfully';
PRINT '==================================================================';
GO

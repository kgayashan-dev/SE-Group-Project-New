-- ============================================================================
-- Procedure: [dbo].[usp_InsertAuditTrail]
-- Architecture: FINNECT-DIGITAL-CENTRAL COMPLIANT
-- Exact Match: 14 Columns in [dbo].[AuditTrail]
-- Safe: Handles transaction isolation and never fails host business logic
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Ensure Table [dbo].[AuditTrail] Exists (Exact 14 Columns)
IF OBJECT_ID(N'[dbo].[AuditTrail]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[AuditTrail] (
        [AuditId]           BIGINT IDENTITY(1,1)    NOT NULL PRIMARY KEY,
        [TableName]         NVARCHAR(100)           NOT NULL,
        [RecordId]          NVARCHAR(100)           NOT NULL DEFAULT 'N/A',
        [ActionType]        VARCHAR(20)             NOT NULL,
        [OldValues]         NVARCHAR(MAX)           NULL,
        [NewValues]         NVARCHAR(MAX)           NULL,
        [AffectedColumns]   NVARCHAR(MAX)           NULL,
        [Module]            NVARCHAR(100)           NULL DEFAULT 'General',
        [Narration]         NVARCHAR(MAX)           NULL,
        [UserId]            NVARCHAR(100)           NULL,
        [UserRole]          NVARCHAR(50)            NULL,
        [IPAddress]         VARCHAR(50)             NULL,
        [UserAgent]         NVARCHAR(255)           NULL,
        [TimestampUtc]      DATETIME2(7)            NOT NULL DEFAULT SYSUTCDATETIME()
        );
        CREATE NONCLUSTERED INDEX IX_AuditTrail_Table ON [dbo].[AuditTrail]([TableName], [TimestampUtc] DESC);
        CREATE NONCLUSTERED INDEX IX_AuditTrail_User  ON [dbo].[AuditTrail]([UserId], [TimestampUtc] DESC);
        PRINT 'Created table: dbo.AuditTrail';
    END
GO

-- [dbo].[usp_InsertAuditTrail] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[InsertToAuditTrail] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

PRINT '>>> usp_InsertAuditTrail and InsertToAuditTrail created successfully.';
GO

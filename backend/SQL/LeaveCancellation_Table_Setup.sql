-- ============================================================================
-- GroupProject Database - Leave Cancellation Table Setup & Schema Reconciliation
-- Script: backend/SQL/LeaveCancellation_Table_Setup.sql
-- Description: Creates or reconciles dbo.GP_LeaveCancellationRequests table,
--              required indexes, constraints, and registers AccessID: 5005.
-- Follows authoritative Finnect Digital architecture and GEMINI.md guidelines.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '======================================================================';
PRINT 'STARTING LEAVE CANCELLATION TABLE SETUP & RECONCILIATION';
PRINT '======================================================================';
GO

-- ============================================================================
-- 1. Create or Reconcile [dbo].[GP_LeaveCancellationRequests]
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_LeaveCancellationRequests]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveCancellationRequests]
    (
        [CancellationRequestID] BIGINT IDENTITY(1,1) NOT NULL,
        [LeaveRequestID]        BIGINT                NOT NULL,
        [EmployeeID]            INT                   NOT NULL,
        [CancellationReason]    NVARCHAR(1000)        NOT NULL,
        [RequestDate]           DATETIME              NOT NULL CONSTRAINT DF_GP_LCR_RequestDate DEFAULT GETDATE(),
        [CancellationStatus]    NVARCHAR(50)          NOT NULL CONSTRAINT DF_GP_LCR_Status DEFAULT N'PENDING', -- PENDING, APPROVED, REJECTED
        [ReviewedBy]            NVARCHAR(100)         NULL,
        [ReviewedDate]          DATETIME              NULL,
        [ReviewerRemarks]       NVARCHAR(1000)        NULL,
        [IPAddress]             VARCHAR(50)           NULL,
        [UserAgent]             NVARCHAR(255)         NULL,
        [IsActive]              BIT                   NOT NULL CONSTRAINT DF_GP_LCR_IsActive DEFAULT 1,
        [CreatedDate]           DATETIME              NOT NULL CONSTRAINT DF_GP_LCR_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]             NVARCHAR(100)         NULL,
        [UpdatedDate]           DATETIME              NULL,
        [UpdatedBy]             NVARCHAR(100)         NULL,

        CONSTRAINT PK_GP_LeaveCancellationRequests PRIMARY KEY CLUSTERED ([CancellationRequestID] ASC)
    );
    PRINT 'Created table: [dbo].[GP_LeaveCancellationRequests].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_LeaveCancellationRequests] exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'LeaveRequestID') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [LeaveRequestID] BIGINT NOT NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'EmployeeID') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [EmployeeID] INT NOT NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'CancellationReason') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [CancellationReason] NVARCHAR(1000) NOT NULL CONSTRAINT DF_GP_LCR_Reason DEFAULT N'';

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'RequestDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [RequestDate] DATETIME NOT NULL CONSTRAINT DF_GP_LCR_RequestDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'CancellationStatus') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [CancellationStatus] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_LCR_Status DEFAULT N'PENDING';

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'ReviewedBy') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [ReviewedBy] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'ReviewedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [ReviewedDate] DATETIME NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'ReviewerRemarks') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [ReviewerRemarks] NVARCHAR(1000) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'IPAddress') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [IPAddress] VARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'UserAgent') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [UserAgent] NVARCHAR(255) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'IsActive') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_LCR_IsActive DEFAULT 1;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_LCR_CreatedDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [CreatedBy] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'UpdatedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [UpdatedDate] DATETIME NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveCancellationRequests]', N'UpdatedBy') IS NULL
        ALTER TABLE [dbo].[GP_LeaveCancellationRequests] ADD [UpdatedBy] NVARCHAR(100) NULL;

    PRINT 'Reconciliation of [dbo].[GP_LeaveCancellationRequests] complete.';
END
GO

-- ============================================================================
-- 2. Indexes for [dbo].[GP_LeaveCancellationRequests]
-- ============================================================================

-- Rule: Exactly ONE active PENDING cancellation request per LeaveRequestID
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UQ_GP_LeaveCancellationRequests_Pending' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveCancellationRequests]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_LeaveCancellationRequests_Pending]
    ON [dbo].[GP_LeaveCancellationRequests] ([LeaveRequestID])
    WHERE [CancellationStatus] = N'PENDING' AND [IsActive] = 1;
    PRINT 'Created unique index [UQ_GP_LeaveCancellationRequests_Pending].';
END
GO

-- Performance index for Employee's My Requests lookup
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_LeaveCancellationRequests_Employee' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveCancellationRequests]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveCancellationRequests_Employee]
    ON [dbo].[GP_LeaveCancellationRequests] ([EmployeeID], [CancellationStatus], [RequestDate] DESC);
    PRINT 'Created index [IX_GP_LeaveCancellationRequests_Employee].';
END
GO

-- Performance index for Approver queue lookup
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_LeaveCancellationRequests_Status_Date' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveCancellationRequests]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveCancellationRequests_Status_Date]
    ON [dbo].[GP_LeaveCancellationRequests] ([CancellationStatus], [RequestDate] DESC)
    INCLUDE ([LeaveRequestID], [EmployeeID], [ReviewedBy], [ReviewedDate]);
    PRINT 'Created index [IX_GP_LeaveCancellationRequests_Status_Date].';
END
GO

-- ============================================================================
-- 3. Register AccessID: 5005 (Leave Cancellation Approvals) in dbo.GP_AccessList
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 5005)
    BEGIN
        INSERT INTO [dbo].[GP_AccessList]
        (
            [AccessID],
            [ModuleID],
            [ModuleName],
            [FunctionName],
            [NavigationURL],
            [MenuID],
            [DisplayOrder],
            [SubMenuID],
            [IsActive]
        )
        VALUES
        (
            5005,
            5,
            N'Leave Management',
            N'Cancellation Approvals',
            N'/main/leave/cancellation-approvals',
            5,
            5,
            5,
            1
        );
        PRINT 'Inserted AccessID 5005 (Leave Cancellation Approvals) into dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [NavigationURL] = N'/main/leave/cancellation-approvals',
            [FunctionName]  = N'Cancellation Approvals',
            [ModuleName]    = N'Leave Management',
            [IsActive]      = 1
        WHERE [AccessID] = 5005;
        PRINT 'Updated AccessID 5005 in dbo.GP_AccessList.';
    END
END
GO

PRINT '======================================================================';
PRINT '>>> Leave Cancellation Table Setup completed successfully.';
PRINT '======================================================================';
GO

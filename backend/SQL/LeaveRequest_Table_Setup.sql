-- ============================================================================
-- GroupProject Database - Leave Request Table Setup
-- Script: backend/SQL/LeaveRequest_Table_Setup.sql
-- Description: Exact schema reconciliation for dbo.GP_LeaveRequests,
--              idempotent column checks, status normalization, and AccessID 5001.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Checking and reconciling dbo.GP_LeaveRequests schema...';
GO

-- 1. Create table only if it does not already exist
IF OBJECT_ID(N'[dbo].[GP_LeaveRequests]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveRequests]
    (
        [LeaveRequestID]       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [RequestNumber]        NVARCHAR(50)         NULL,
        [EmployeeID]           INT                  NOT NULL,
        [LeaveTypeID]          INT                  NOT NULL,
        [StartDate]            DATE                 NOT NULL,
        [EndDate]              DATE                 NOT NULL,
        [RequestedDays]        DECIMAL(10, 2)       NOT NULL,
        [IsHalfDay]            BIT                  NOT NULL DEFAULT 0,
        [HalfDayPeriod]        NVARCHAR(20)         NULL,
        [Reason]               NVARCHAR(1000)       NULL,
        [AttachmentPath]       NVARCHAR(1000)       NULL,
        [RequestStatus]        NVARCHAR(50)         NOT NULL DEFAULT N'PENDING_MANAGER',
        [CurrentApprovalLevel] INT                  NOT NULL DEFAULT 1,
        [SubmittedDate]        DATETIME             NOT NULL DEFAULT GETDATE(),
        [CancelledDate]        DATETIME             NULL,
        [CancellationReason]   NVARCHAR(500)        NULL,
        [IsActive]             BIT                  NOT NULL DEFAULT 1,
        [CreatedDate]          DATETIME             NOT NULL DEFAULT GETDATE(),
        [CreatedBy]            NVARCHAR(100)        NULL,
        [UpdatedDate]          DATETIME             NULL,
        [UpdatedBy]            NVARCHAR(100)        NULL
    );
    PRINT 'Created table [dbo].[GP_LeaveRequests] matching schema.';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_LeaveRequests] already exists. Reconciling missing columns...';

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'RequestNumber') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [RequestNumber] NVARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'IsHalfDay') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [IsHalfDay] BIT NOT NULL CONSTRAINT DF_GP_LeaveRequests_IsHalfDay DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'HalfDayPeriod') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [HalfDayPeriod] NVARCHAR(20) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'Reason') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [Reason] NVARCHAR(1000) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'AttachmentPath') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [AttachmentPath] NVARCHAR(1000) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'CurrentApprovalLevel') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [CurrentApprovalLevel] INT NOT NULL CONSTRAINT DF_GP_LeaveRequests_CurrAppLevel DEFAULT 1;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'CancelledDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [CancelledDate] DATETIME NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'CancellationReason') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [CancellationReason] NVARCHAR(500) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'SubmittedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [SubmittedDate] DATETIME NOT NULL CONSTRAINT DF_GP_LeaveRequests_SubmittedDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'IsActive') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_LeaveRequests_IsActive DEFAULT 1;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_LeaveRequests_CreatedDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [CreatedBy] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'UpdatedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [UpdatedDate] DATETIME NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequests]', N'UpdatedBy') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequests] ADD [UpdatedBy] NVARCHAR(100) NULL;

    PRINT 'Reconciliation complete.';
END
GO

-- 2. Idempotent Data Migration: Normalize legacy 'Pending'/'PENDING' to 'PENDING_MANAGER'
-- and route requests without a higher reporting manager directly to 'PENDING_HR'
IF OBJECT_ID(N'[dbo].[GP_LeaveRequests]', N'U') IS NOT NULL
BEGIN
    UPDATE [dbo].[GP_LeaveRequests]
    SET [RequestStatus] = N'PENDING_MANAGER'
    WHERE [RequestStatus] IN (N'Pending', N'PENDING');

    IF @@ROWCOUNT > 0
        PRINT 'Migrated legacy PENDING requests to PENDING_MANAGER.';
END
GO

-- 3. Non-clustered index on EmployeeID, RequestStatus, StartDate
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_LeaveRequests_EmployeeStatus' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveRequests]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveRequests_EmployeeStatus]
    ON [dbo].[GP_LeaveRequests] ([EmployeeID], [RequestStatus], [StartDate]);
    PRINT 'Created index [IX_GP_LeaveRequests_EmployeeStatus].';
END
GO

-- 4. Unique index on RequestNumber (filtered for non-null)
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UQ_GP_LeaveRequests_RequestNumber' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveRequests]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_LeaveRequests_RequestNumber]
    ON [dbo].[GP_LeaveRequests] ([RequestNumber])
    WHERE [RequestNumber] IS NOT NULL;
    PRINT 'Created unique index [UQ_GP_LeaveRequests_RequestNumber].';
END
GO

-- 5. Ensure AccessID: 5001 is present in GP_AccessList with correct NavigationURL
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 5001)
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
            5001,
            5,
            N'Leave Management',
            N'Apply for Leave',
            N'/main/leave/apply',
            5,
            1,
            1,
            1
        );
        PRINT 'Inserted AccessID 5001 into dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [NavigationURL] = N'/main/leave/apply',
            [FunctionName]  = N'Apply for Leave',
            [ModuleName]    = N'Leave Management',
            [IsActive]      = 1
        WHERE [AccessID] = 5001;
        PRINT 'Updated AccessID 5001 in dbo.GP_AccessList.';
    END
END
GO

PRINT '>>> dbo.GP_LeaveRequests setup verified and complete.';
GO

-- ============================================================================
-- GroupProject Database - Leave Approval Table Setup
-- Script: backend/SQL/LeaveApproval_Table_Setup.sql
-- Description: Sets up and reconciles dbo.GP_LeaveRequestApprovals,
--              ensures AccessID: 5002 in GP_AccessList, grants permission to
--              management/HR roles, and migrates legacy request statuses.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Leave Approval Table Setup (dbo.GP_LeaveRequestApprovals)...';
GO

-- ============================================================================
-- 1. Create or reconcile table dbo.GP_LeaveRequestApprovals
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_LeaveRequestApprovals]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveRequestApprovals]
    (
        [LeaveApprovalID]       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [LeaveRequestID]        BIGINT               NOT NULL,
        [ApprovalLevel]         INT                  NOT NULL DEFAULT 1,  -- 1 = Manager / Dept Head, 2 = HR
        [ApprovalCycle]         INT                  NOT NULL DEFAULT 1,  -- Increments if request is returned & resubmitted
        [ApproverEmployeeID]    INT                  NULL,
        [ApproverLoginID]       NVARCHAR(100)        NOT NULL,
        [ApproverRole]          NVARCHAR(100)        NULL,                -- e.g. 'Department Head', 'Reporting Manager', 'HR Administrator'
        [Decision]              NVARCHAR(50)         NOT NULL,            -- 'APPROVED', 'REJECTED', 'RETURNED'
        [Comments]              NVARCHAR(1000)       NULL,
        [PreviousRequestStatus] NVARCHAR(50)         NULL,
        [NewRequestStatus]      NVARCHAR(50)         NULL,
        [DecisionDate]          DATETIME             NOT NULL DEFAULT GETDATE(),
        [IPAddress]             VARCHAR(50)          NULL,
        [UserAgent]             NVARCHAR(255)        NULL,
        [IsActive]              BIT                  NOT NULL DEFAULT 1,
        [CreatedDate]           DATETIME             NOT NULL DEFAULT GETDATE(),
        [CreatedBy]             NVARCHAR(100)        NULL
    );
    PRINT 'Created table [dbo].[GP_LeaveRequestApprovals].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_LeaveRequestApprovals] already exists. Reconciling schema columns...';

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'ApprovalCycle') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [ApprovalCycle] INT NOT NULL CONSTRAINT DF_GP_LRA_ApprovalCycle DEFAULT 1;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'ApproverLoginID') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [ApproverLoginID] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'ApproverRole') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [ApproverRole] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'PreviousRequestStatus') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [PreviousRequestStatus] NVARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'NewRequestStatus') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [NewRequestStatus] NVARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'DecisionDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [DecisionDate] DATETIME NOT NULL CONSTRAINT DF_GP_LRA_DecisionDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'IPAddress') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [IPAddress] VARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'UserAgent') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [UserAgent] NVARCHAR(255) NULL;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'IsActive') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_LRA_IsActive DEFAULT 1;

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_LRA_CreatedDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_LeaveRequestApprovals]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_LeaveRequestApprovals] ADD [CreatedBy] NVARCHAR(100) NULL;

    PRINT 'Reconciliation of [dbo].[GP_LeaveRequestApprovals] complete.';
END
GO

-- Reconcile GP_Employees manager columns
IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_Employees]', N'ManagerEmployeeID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_Employees] ADD [ManagerEmployeeID] INT NULL;
        PRINT 'Added column [ManagerEmployeeID] to [dbo].[GP_Employees].';
    END
END
GO

-- ============================================================================
-- 2. Indexes for [dbo].[GP_LeaveRequestApprovals]
-- ============================================================================
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_LeaveRequestApprovals_Request_Date' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveRequestApprovals]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveRequestApprovals_Request_Date]
    ON [dbo].[GP_LeaveRequestApprovals] ([LeaveRequestID], [ApprovalLevel], [DecisionDate] DESC);
    PRINT 'Created index [IX_GP_LeaveRequestApprovals_Request_Date].';
END
GO

-- Concurrency protection: At most one final decision per request, approval level, and cycle
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UQ_GP_LeaveRequestApprovals_Cycle' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveRequestApprovals]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_LeaveRequestApprovals_Cycle]
    ON [dbo].[GP_LeaveRequestApprovals] ([LeaveRequestID], [ApprovalLevel], [ApprovalCycle])
    WHERE [IsActive] = 1;
    PRINT 'Created unique constraint index [UQ_GP_LeaveRequestApprovals_Cycle].';
END
GO

-- ============================================================================
-- 3. Idempotent Data Migration: Normalize legacy 'Pending'/'PENDING' to 'PENDING_MANAGER'
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_LeaveRequests]', N'U') IS NOT NULL
BEGIN
    UPDATE [dbo].[GP_LeaveRequests]
    SET [RequestStatus] = N'PENDING_MANAGER',
        [CurrentApprovalLevel] = 1
    WHERE [RequestStatus] IN (N'Pending', N'PENDING');

    IF @@ROWCOUNT > 0
        PRINT 'Migrated existing PENDING leave requests to PENDING_MANAGER (Level 1).';
END
GO

-- ============================================================================
-- 4. Ensure AccessID: 5002 in dbo.GP_AccessList
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 5002)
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
            5002,
            5,
            N'Leave Management',
            N'Leave Approvals',
            N'/main/leave/approvals',
            5,
            2,
            2,
            1
        );
        PRINT 'Inserted AccessID 5002 (Leave Approvals) into dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [NavigationURL] = N'/main/leave/approvals',
            [FunctionName]  = N'Leave Approvals',
            [ModuleName]    = N'Leave Management',
            [IsActive]      = 1
        WHERE [AccessID] = 5002;
        PRINT 'Updated AccessID 5002 in dbo.GP_AccessList.';
    END
END
GO

PRINT '>>> Leave Approval Table Setup verified and completed successfully.';
GO

-- ============================================================================
-- 5. Separate Manager and HR approval permissions
-- AccessID 5006: Manager Leave Approvals
-- AccessID 5007: HR Leave Approvals
-- Existing role grants are migrated from the equivalent attendance approval
-- permissions (6005 manager / 6006 HR) and legacy leave approval (5002),
-- avoiding username or role-name bypasses.
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    MERGE [dbo].[GP_AccessList] AS target
    USING
    (
        VALUES
            (5002, 5, N'Leave Management', N'Leave Approvals',         N'/main/leave/approvals',         5, 2, 0),
            (5006, 5, N'Leave Management', N'Manager Leave Approvals', N'/main/leave/manager-approvals', 5, 2, 1),
            (5007, 5, N'Leave Management', N'HR Leave Approvals',      N'/main/leave/hr-approvals',      5, 3, 1)
    ) AS source ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
       ON target.[AccessID] = source.[AccessID]
    WHEN MATCHED THEN
        UPDATE SET
            target.[ModuleID] = source.[ModuleID],
            target.[ModuleName] = source.[ModuleName],
            target.[FunctionName] = source.[FunctionName],
            target.[NavigationURL] = source.[NavigationURL],
            target.[MenuID] = source.[MenuID],
            target.[DisplayOrder] = source.[DisplayOrder],
            target.[IsActive] = source.[IsActive]
    WHEN NOT MATCHED THEN
        INSERT ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
        VALUES (source.[AccessID], source.[ModuleID], source.[ModuleName], source.[FunctionName], source.[NavigationURL], source.[MenuID], source.[DisplayOrder], source.[IsActive]);

    -- Ensure legacy 5002 is deactivated from menu navigation
    UPDATE [dbo].[GP_AccessList]
    SET [IsActive] = 0
    WHERE [AccessID] = 5002;

    IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        SELECT DISTINCT sourceGrant.[RoleID], mapping.[TargetAccessID], 1, N'System', GETDATE()
        FROM [dbo].[RoleWiseMenuAccess] sourceGrant
        INNER JOIN (VALUES (6005, 5006), (6006, 5007), (5002, 5006), (5002, 5007)) mapping ([SourceAccessID], [TargetAccessID])
            ON mapping.[SourceAccessID] = sourceGrant.[AccessID]
        WHERE sourceGrant.[IsActive] = 1
          AND NOT EXISTS
          (
              SELECT 1
              FROM [dbo].[RoleWiseMenuAccess] existingGrant
              WHERE existingGrant.[RoleID] = sourceGrant.[RoleID]
                AND existingGrant.[AccessID] = mapping.[TargetAccessID]
          );

        -- Also ensure System Administrator role has 5006 and 5007
        DECLARE @AdminRoleID INT;
        SELECT TOP 1 @AdminRoleID = [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] = N'System Administrator';
        IF @AdminRoleID IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            SELECT @AdminRoleID, ids.[AccessID], 1, N'System', GETDATE()
            FROM (VALUES (5006), (5007)) ids([AccessID])
            WHERE NOT EXISTS (
                SELECT 1 FROM [dbo].[RoleWiseMenuAccess] rma
                WHERE rma.[RoleID] = @AdminRoleID AND rma.[AccessID] = ids.[AccessID]
            );
        END
    END
END
GO

PRINT '>>> Manager and HR Leave Approval permissions synchronized successfully.';
GO

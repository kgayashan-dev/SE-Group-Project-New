-- ============================================================================
-- GroupProject Database - Employee Leave Balance Table Setup
-- Script: backend/SQL/EmployeeLeaveBalance_Table_Setup.sql
-- Description: Idempotent table setup for dbo.GP_EmployeeLeaveBalances.
-- Safety: NEVER drops or recreates GP_EmployeeLeaveBalances. Preserves all existing data.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Checking and preparing dbo.GP_EmployeeLeaveBalances...';

-- 1. Create table only if it does not already exist
IF OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeLeaveBalances]
    (
        [LeaveBalanceID]        BIGINT IDENTITY(1,1) NOT NULL,
        [EmployeeID]            INT                  NOT NULL,
        [LeaveTypeID]           INT                  NOT NULL,
        [LeaveYear]             INT                  NOT NULL,
        [AllocatedDays]         DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_AllocatedDays DEFAULT 0.00,
        [CarriedDays]           DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_CarriedDays DEFAULT 0.00,
        [UsedDays]              DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_UsedDays DEFAULT 0.00,
        [PendingDays]           DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_PendingDays DEFAULT 0.00,
        [AdjustedDays]          DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_AdjustedDays DEFAULT 0.00,
        [LastAdjustmentReason]  NVARCHAR(500)        NULL,
        [LastAdjustmentDate]    DATETIME             NULL,
        [IsActive]              BIT                  NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_IsActive DEFAULT 1,
        [CreatedDate]           DATETIME             NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]             NVARCHAR(200)        NULL,
        [UpdatedDate]           DATETIME             NULL,
        [UpdatedBy]             NVARCHAR(200)        NULL,
        CONSTRAINT PK_GP_EmployeeLeaveBalances PRIMARY KEY CLUSTERED ([LeaveBalanceID] ASC)
    );
    PRINT 'Created table [dbo].[GP_EmployeeLeaveBalances].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_EmployeeLeaveBalances] already exists.';
END
GO

-- 2. Safely add missing columns using COL_LENGTH checks
IF COL_LENGTH(N'[dbo].[GP_EmployeeLeaveBalances]', N'LastAdjustmentReason') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_EmployeeLeaveBalances]
    ADD [LastAdjustmentReason] NVARCHAR(500) NULL;
    PRINT 'Added column [LastAdjustmentReason] to dbo.GP_EmployeeLeaveBalances.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_EmployeeLeaveBalances]', N'LastAdjustmentDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_EmployeeLeaveBalances]
    ADD [LastAdjustmentDate] DATETIME NULL;
    PRINT 'Added column [LastAdjustmentDate] to dbo.GP_EmployeeLeaveBalances.';
END
GO

-- Ensure CarriedDays exists (supports either legacy or current column)
IF COL_LENGTH(N'[dbo].[GP_EmployeeLeaveBalances]', N'CarriedDays') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_EmployeeLeaveBalances]
    ADD [CarriedDays] DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_EmployeeLeaveBalances_CarriedDays DEFAULT 0.00;
    PRINT 'Added column [CarriedDays] to dbo.GP_EmployeeLeaveBalances.';
END
GO

-- 3. Unique index to guarantee one balance record per Employee + LeaveType + LeaveYear
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UX_GP_EmployeeLeaveBalances_Emp_Type_Year' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_GP_EmployeeLeaveBalances_Emp_Type_Year]
    ON [dbo].[GP_EmployeeLeaveBalances] ([EmployeeID], [LeaveTypeID], [LeaveYear]);
    PRINT 'Created unique index [UX_GP_EmployeeLeaveBalances_Emp_Type_Year].';
END
GO

-- 4. Create dbo.GP_LeaveBalanceAdjustments for tracking manual adjustment history
IF OBJECT_ID(N'[dbo].[GP_LeaveBalanceAdjustments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveBalanceAdjustments]
    (
        [AdjustmentID]           BIGINT IDENTITY(1,1) NOT NULL,
        [LeaveBalanceID]         BIGINT               NOT NULL,
        [EmployeeID]             INT                  NOT NULL,
        [LeaveTypeID]            INT                  NOT NULL,
        [LeaveYear]              INT                  NOT NULL,
        [PreviousAdjustmentDays] DECIMAL(10,2)        NOT NULL,
        [AdjustmentDays]         DECIMAL(10,2)        NOT NULL,
        [NewAdjustmentDays]      DECIMAL(10,2)        NOT NULL,
        [Reason]                 NVARCHAR(500)        NOT NULL,
        [CreatedDate]            DATETIME             NOT NULL CONSTRAINT DF_GP_LeaveBalanceAdjustments_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]              NVARCHAR(200)        NULL,
        CONSTRAINT PK_GP_LeaveBalanceAdjustments PRIMARY KEY CLUSTERED ([AdjustmentID] ASC)
    );
    PRINT 'Created table [dbo].[GP_LeaveBalanceAdjustments].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_LeaveBalanceAdjustments] already exists.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_LeaveBalanceAdjustments_BalanceID' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveBalanceAdjustments]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveBalanceAdjustments_BalanceID]
    ON [dbo].[GP_LeaveBalanceAdjustments] ([LeaveBalanceID]);
    PRINT 'Created index [IX_GP_LeaveBalanceAdjustments_BalanceID].';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_LeaveBalanceAdjustments_Emp_Year' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveBalanceAdjustments]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveBalanceAdjustments_Emp_Year]
    ON [dbo].[GP_LeaveBalanceAdjustments] ([EmployeeID], [LeaveYear]);
    PRINT 'Created index [IX_GP_LeaveBalanceAdjustments_Emp_Year].';
END
GO

-- 5. Performance Indexes on dbo.GP_EmployeeLeaveBalances
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_EmployeeLeaveBalances_Year_Active' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeLeaveBalances_Year_Active]
    ON [dbo].[GP_EmployeeLeaveBalances] ([LeaveYear], [IsActive])
    INCLUDE ([EmployeeID], [LeaveTypeID], [AllocatedDays], [CarriedDays], [UsedDays], [PendingDays], [AdjustedDays]);
    PRINT 'Created index [IX_GP_EmployeeLeaveBalances_Year_Active].';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_EmployeeLeaveBalances_Employee_Year' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeLeaveBalances_Employee_Year]
    ON [dbo].[GP_EmployeeLeaveBalances] ([EmployeeID], [LeaveYear]);
    PRINT 'Created index [IX_GP_EmployeeLeaveBalances_Employee_Year].';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_EmployeeLeaveBalances_LeaveType' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeLeaveBalances_LeaveType]
    ON [dbo].[GP_EmployeeLeaveBalances] ([LeaveTypeID]);
    PRINT 'Created index [IX_GP_EmployeeLeaveBalances_LeaveType].';
END
GO

-- 6. Ensure AccessID 5003 exists in GP_AccessList and is granted to Admin role dynamically
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    -- Update NavigationURL for Leave Balances (5003) to match modern HR route
    UPDATE [dbo].[GP_AccessList]
    SET [NavigationURL] = N'/main/hr/leave-balances'
    WHERE [AccessID] = 5003 AND [NavigationURL] NOT LIKE N'%/hr/%';

    -- Ensure RoleWiseMenuAccess has AccessID 5003 granted to Admin role (query by name, never assume RoleID = 1)
    IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        DECLARE @AdminRoleID INT;
        SELECT TOP 1 @AdminRoleID = [RoleID] 
        FROM [dbo].[GP_UserRoles] 
        WHERE [RoleName] IN (N'Admin', N'Administrator', N'System Administrator')
        ORDER BY [RoleID] ASC;

        IF @AdminRoleID IS NOT NULL
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = @AdminRoleID AND [AccessID] = 5003)
            BEGIN
                INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive])
                VALUES (@AdminRoleID, 5003, 1);
                PRINT 'Granted AccessID 5003 (Leave Balances) to Admin role.';
            END
        END
    END
END
GO

PRINT '>>> dbo.GP_EmployeeLeaveBalances table setup completed successfully.';
GO

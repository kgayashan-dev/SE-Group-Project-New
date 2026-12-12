-- ============================================================================
-- Script Name: EmployeeSalary_Table_Setup.sql
-- Description: Reconciles dbo.GP_EmployeeSalaryHistory table, creates
--               dbo.GP_EmployeeSalaryComponents table, indexes, and registers
--               AccessID 7005 in dbo.GP_AccessList.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Management (AccessID: 7005)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying EmployeeSalary_Table_Setup.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. RECONCILE TABLE: dbo.GP_EmployeeSalaryHistory
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_EmployeeSalaryHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeSalaryHistory] (
        [SalaryHistoryID] BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_EmployeeSalaryHistory PRIMARY KEY,
        [EmployeeID]      INT                  NOT NULL,
        [BasicSalary]     DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_BasicSalary DEFAULT 0.00,
        [CurrencyCode]    NVARCHAR(10)         NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_CurrencyCode DEFAULT 'LKR',
        [PayFrequency]    NVARCHAR(20)         NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_PayFrequency DEFAULT 'MONTHLY',
        [EffectiveFrom]   DATE                 NOT NULL,
        [EffectiveTo]     DATE                 NULL,
        [RevisionReason]  NVARCHAR(500)        NULL,
        [Remarks]         NVARCHAR(500)        NULL,
        [IsCurrent]       BIT                  NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_IsCurrent DEFAULT 1,
        [IsActive]        BIT                  NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_IsActive DEFAULT 1,
        [CreatedDate]     DATETIME             NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]       NVARCHAR(100)        NULL,
        [UpdatedDate]     DATETIME             NULL,
        [UpdatedBy]       NVARCHAR(100)        NULL,
        [ApprovedDate]    DATETIME             NULL,
        [ApprovedBy]      NVARCHAR(100)        NULL,
        CONSTRAINT FK_GP_EmployeeSalaryHistory_Employee FOREIGN KEY ([EmployeeID])
            REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT '  + Created table: dbo.GP_EmployeeSalaryHistory';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_EmployeeSalaryHistory exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'CurrencyCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [CurrencyCode] NVARCHAR(10) NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_CurrencyCode DEFAULT 'LKR';
        PRINT '  + Added column: CurrencyCode';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'PayFrequency') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [PayFrequency] NVARCHAR(20) NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_PayFrequency DEFAULT 'MONTHLY';
        PRINT '  + Added column: PayFrequency';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'RevisionReason') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [RevisionReason] NVARCHAR(500) NULL;
        PRINT '  + Added column: RevisionReason';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'Remarks') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [Remarks] NVARCHAR(500) NULL;
        PRINT '  + Added column: Remarks';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'IsCurrent') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [IsCurrent] BIT NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_IsCurrent DEFAULT 1;
        PRINT '  + Added column: IsCurrent';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'IsActive') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_IsActive DEFAULT 1;
        PRINT '  + Added column: IsActive';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'CreatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_EmployeeSalaryHistory_CreatedDate DEFAULT GETDATE();
        PRINT '  + Added column: CreatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'CreatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [CreatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: CreatedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'UpdatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [UpdatedDate] DATETIME NULL;
        PRINT '  + Added column: UpdatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'UpdatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [UpdatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: UpdatedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'ApprovedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [ApprovedDate] DATETIME NULL;
        PRINT '  + Added column: ApprovedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryHistory]', N'ApprovedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryHistory] ADD [ApprovedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: ApprovedBy';
    END
END
GO

-- Reconcile default sync between Remarks and RevisionReason
UPDATE [dbo].[GP_EmployeeSalaryHistory]
SET [RevisionReason] = [Remarks]
WHERE [RevisionReason] IS NULL AND [Remarks] IS NOT NULL;

UPDATE [dbo].[GP_EmployeeSalaryHistory]
SET [Remarks] = [RevisionReason]
WHERE [Remarks] IS NULL AND [RevisionReason] IS NOT NULL;
GO

-- Indexes on GP_EmployeeSalaryHistory
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_EmployeeSalaryHistory_EmployeeCurrent' AND object_id = OBJECT_ID(N'dbo.GP_EmployeeSalaryHistory'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeSalaryHistory_EmployeeCurrent]
        ON [dbo].[GP_EmployeeSalaryHistory]([EmployeeID], [IsCurrent], [IsActive]);
    PRINT '  + Created index: IX_GP_EmployeeSalaryHistory_EmployeeCurrent';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_EmployeeSalaryHistory_Dates' AND object_id = OBJECT_ID(N'dbo.GP_EmployeeSalaryHistory'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeSalaryHistory_Dates]
        ON [dbo].[GP_EmployeeSalaryHistory]([EmployeeID], [EffectiveFrom], [EffectiveTo]);
    PRINT '  + Created index: IX_GP_EmployeeSalaryHistory_Dates';
END
GO

-- ============================================================================
-- 2. TABLE: dbo.GP_EmployeeSalaryComponents
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_EmployeeSalaryComponents]', N'U') IS NULL
BEGIN
    -- Check whether parent table uses INT (legacy) or BIGINT SalaryHistoryID
    DECLARE @HistoryIdDataType sysname = 'BIGINT';
    SELECT @HistoryIdDataType = TYPE_NAME(c.user_type_id)
    FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id
    WHERE t.name = 'GP_EmployeeSalaryHistory' AND c.name = 'SalaryHistoryID';

    IF UPPER(ISNULL(@HistoryIdDataType, 'BIGINT')) = 'INT'
    BEGIN
        CREATE TABLE [dbo].[GP_EmployeeSalaryComponents] (
            [EmployeeSalaryComponentID] BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_EmployeeSalaryComponents PRIMARY KEY,
            [SalaryHistoryID]           INT                  NOT NULL,
            [SalaryComponentID]         INT                  NOT NULL,
            [OverrideCalculationType]   NVARCHAR(50)         NULL,
            [OverrideAmount]            DECIMAL(18,2)        NULL,
            [OverridePercentage]        DECIMAL(18,4)        NULL,
            [OverridePercentageBase]    NVARCHAR(50)         NULL,
            [EffectiveFrom]             DATE                 NULL,
            [EffectiveTo]               DATE                 NULL,
            [IsActive]                  BIT                  NOT NULL CONSTRAINT DF_GP_EmployeeSalaryComponents_IsActive DEFAULT 1,
            [CreatedDate]               DATETIME             NOT NULL CONSTRAINT DF_GP_EmployeeSalaryComponents_CreatedDate DEFAULT GETDATE(),
            [CreatedBy]                 NVARCHAR(100)        NULL,
            [UpdatedDate]               DATETIME             NULL,
            [UpdatedBy]                 NVARCHAR(100)        NULL,
            CONSTRAINT FK_GP_EmpSalComp_History FOREIGN KEY ([SalaryHistoryID])
                REFERENCES [dbo].[GP_EmployeeSalaryHistory]([SalaryHistoryID]) ON DELETE CASCADE,
            CONSTRAINT FK_GP_EmpSalComp_Component FOREIGN KEY ([SalaryComponentID])
                REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID])
        );
        PRINT '  + Created table: dbo.GP_EmployeeSalaryComponents (with INT SalaryHistoryID for legacy schema compatibility)';
    END
    ELSE
    BEGIN
        CREATE TABLE [dbo].[GP_EmployeeSalaryComponents] (
            [EmployeeSalaryComponentID] BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_EmployeeSalaryComponents PRIMARY KEY,
            [SalaryHistoryID]           BIGINT               NOT NULL,
            [SalaryComponentID]         INT                  NOT NULL,
            [OverrideCalculationType]   NVARCHAR(50)         NULL,
            [OverrideAmount]            DECIMAL(18,2)        NULL,
            [OverridePercentage]        DECIMAL(18,4)        NULL,
            [OverridePercentageBase]    NVARCHAR(50)         NULL,
            [EffectiveFrom]             DATE                 NULL,
            [EffectiveTo]               DATE                 NULL,
            [IsActive]                  BIT                  NOT NULL CONSTRAINT DF_GP_EmployeeSalaryComponents_IsActive DEFAULT 1,
            [CreatedDate]               DATETIME             NOT NULL CONSTRAINT DF_GP_EmployeeSalaryComponents_CreatedDate DEFAULT GETDATE(),
            [CreatedBy]                 NVARCHAR(100)        NULL,
            [UpdatedDate]               DATETIME             NULL,
            [UpdatedBy]                 NVARCHAR(100)        NULL,
            CONSTRAINT FK_GP_EmpSalComp_History FOREIGN KEY ([SalaryHistoryID])
                REFERENCES [dbo].[GP_EmployeeSalaryHistory]([SalaryHistoryID]) ON DELETE CASCADE,
            CONSTRAINT FK_GP_EmpSalComp_Component FOREIGN KEY ([SalaryComponentID])
                REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID])
        );
        PRINT '  + Created table: dbo.GP_EmployeeSalaryComponents';
    END
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_EmployeeSalaryComponents exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'OverrideCalculationType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [OverrideCalculationType] NVARCHAR(50) NULL;
        PRINT '  + Added column: OverrideCalculationType';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'OverrideAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [OverrideAmount] DECIMAL(18,2) NULL;
        PRINT '  + Added column: OverrideAmount';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'OverridePercentage') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [OverridePercentage] DECIMAL(18,4) NULL;
        PRINT '  + Added column: OverridePercentage';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'OverridePercentageBase') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [OverridePercentageBase] NVARCHAR(50) NULL;
        PRINT '  + Added column: OverridePercentageBase';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'EffectiveFrom') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [EffectiveFrom] DATE NULL;
        PRINT '  + Added column: EffectiveFrom';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'EffectiveTo') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [EffectiveTo] DATE NULL;
        PRINT '  + Added column: EffectiveTo';
    END

    IF COL_LENGTH(N'[dbo].[GP_EmployeeSalaryComponents]', N'IsActive') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeSalaryComponents] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_EmployeeSalaryComponents_IsActive DEFAULT 1;
        PRINT '  + Added column: IsActive';
    END
END
GO

-- Unique Index: 1 assignment per component per salary revision
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_EmpSalComp_Hist_Comp' AND object_id = OBJECT_ID(N'dbo.GP_EmployeeSalaryComponents'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_EmpSalComp_Hist_Comp]
        ON [dbo].[GP_EmployeeSalaryComponents]([SalaryHistoryID], [SalaryComponentID]);
    PRINT '  + Created unique index: UQ_GP_EmpSalComp_Hist_Comp';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_EmpSalComp_Component' AND object_id = OBJECT_ID(N'dbo.GP_EmployeeSalaryComponents'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmpSalComp_Component]
        ON [dbo].[GP_EmployeeSalaryComponents]([SalaryComponentID], [IsActive]);
    PRINT '  + Created index: IX_GP_EmpSalComp_Component';
END
GO

-- ============================================================================
-- 3. RECONCILE TABLE: dbo.GP_PayrollRecords (Ensure lock columns exist for legacy schemas)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollRecords]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollRecords] (
        [PayrollRecordID] BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollRecords PRIMARY KEY,
        [PayrollPeriodID] INT NOT NULL,
        [EmployeeID]      INT NOT NULL,
        [SalaryHistoryID] BIGINT NULL,
        [BasicSalary]     DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_BasicSalary DEFAULT 0.00,
        [WorkedDays]      DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_WorkedDays DEFAULT 0.00,
        [LeaveDays]       DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_LeaveDays DEFAULT 0.00,
        [UnpaidLeaveDays] DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_UnpaidLeaveDays DEFAULT 0.00,
        [OvertimeMinutes] INT NOT NULL CONSTRAINT DF_GP_PayrollRecords_OvertimeMinutes DEFAULT 0,
        [OvertimeAmount]  DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_OvertimeAmount DEFAULT 0.00,
        [AllowanceTotal]  DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_AllowanceTotal DEFAULT 0.00,
        [DeductionTotal]  DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_DeductionTotal DEFAULT 0.00,
        [GrossSalary]     DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_GrossSalary DEFAULT 0.00,
        [NetSalary]       DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_NetSalary DEFAULT 0.00,
        [PayrollStatus]   NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollRecords_PayrollStatus DEFAULT N'Draft',
        [PayslipNumber]   NVARCHAR(100) NULL,
        [PayslipPath]     NVARCHAR(1000) NULL,
        [IsFinalized]     BIT NOT NULL CONSTRAINT DF_GP_PayrollRecords_IsFinalized DEFAULT 0,
        [FinalizedDate]   DATETIME NULL,
        [CreatedDate]     DATETIME NOT NULL CONSTRAINT DF_GP_PayrollRecords_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]       NVARCHAR(100) NULL,
        [UpdatedDate]     DATETIME NULL,
        [UpdatedBy]       NVARCHAR(100) NULL
    );
    PRINT '  + Created table: dbo.GP_PayrollRecords';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollRecords exists. Reconciling lock columns...';

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'IsFinalized') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [IsFinalized] BIT NOT NULL CONSTRAINT DF_GP_PayrollRecords_IsFinalized DEFAULT 0;
        PRINT '  + Added column: GP_PayrollRecords.IsFinalized';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'SalaryHistoryID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [SalaryHistoryID] BIGINT NULL;
        PRINT '  + Added column: GP_PayrollRecords.SalaryHistoryID';
    END
END
GO

-- ============================================================================
-- 4. REGISTER ACCESSID 7005 IN dbo.GP_AccessList
-- ============================================================================
IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 7005)
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [ModuleID]      = 7,
        [ModuleName]    = N'Payroll',
        [FunctionName]  = N'Employee Salary Configuration',
        [NavigationURL] = N'/main/payroll/employee-salaries',
        [MenuID]        = 7,
        [DisplayOrder]  = 3,
        [IsActive]      = 1
    WHERE [AccessID] = 7005;
    PRINT '  = Reconciled AccessID 7005 -> Employee Salary Configuration (/main/payroll/employee-salaries)';
END
ELSE
BEGIN
    INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (7005, 7, N'Payroll', N'Employee Salary Configuration', N'/main/payroll/employee-salaries', 7, 3, 1);
    PRINT '  + Registered AccessID 7005 -> Employee Salary Configuration (/main/payroll/employee-salaries)';
END
GO

-- ============================================================================
-- 5. SEED ROLE PERMISSION NON-DESTRUCTIVELY (PRESERVING EXPLICIT DENIALS)
-- ============================================================================
DECLARE @AdminRoleID INT;

SELECT TOP 1 @AdminRoleID = [RoleID]
FROM [dbo].[GP_UserRoles]
WHERE LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator'
   OR LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator'
ORDER BY CASE
    WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator' THEN 1
    WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator' THEN 2
    ELSE 3
END;

IF @AdminRoleID IS NOT NULL
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
        WHERE [RoleID] = @AdminRoleID AND [AccessID] = 7005
    )
    BEGIN
        INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@AdminRoleID, 7005, 1, 'System', GETDATE());
        PRINT '  + Granted AccessID 7005 to Administrator RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10));
    END
    ELSE
    BEGIN
        PRINT '  = RoleWiseMenuAccess for Administrator and AccessID 7005 already exists (preserved).';
    END
END
GO

PRINT '==================================================================';
PRINT 'EmployeeSalary_Table_Setup.sql execution completed.';
PRINT '==================================================================';
GO

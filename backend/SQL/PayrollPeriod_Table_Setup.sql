-- ============================================================================
-- Script Name: PayrollPeriod_Table_Setup.sql
-- Description: Reconciles dbo.GP_PayrollPeriods table schema, status history,
--               indexes, legacy [Year]/[Month] compatibility, and registers
--               AccessID 7003 in dbo.GP_AccessList.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Management (AccessID: 7003)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying PayrollPeriod_Table_Setup.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. RECONCILE TABLE: dbo.GP_PayrollPeriods
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollPeriods]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollPeriods] (
        [PayrollPeriodID]       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollPeriods PRIMARY KEY,
        [PeriodCode]            NVARCHAR(50)      NOT NULL,
        [PeriodName]            NVARCHAR(100)     NOT NULL,
        [PayrollYear]           INT               NOT NULL,
        [PayrollMonth]          INT               NOT NULL,
        [Year]                  INT               NULL,
        [Month]                 INT               NULL,
        [StartDate]             DATE              NOT NULL,
        [EndDate]               DATE              NOT NULL,
        [PaymentDate]           DATE              NULL,
        [Status]                NVARCHAR(30)      NOT NULL CONSTRAINT DF_GP_PayrollPeriods_Status DEFAULT 'DRAFT',
        [PeriodStatus]          NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_PayrollPeriods_PeriodStatus DEFAULT 'DRAFT',
        [Notes]                 NVARCHAR(500)     NULL,
        [IsActive]              BIT               NOT NULL CONSTRAINT DF_GP_PayrollPeriods_IsActive DEFAULT 1,
        [CreatedDate]           DATETIME          NOT NULL CONSTRAINT DF_GP_PayrollPeriods_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]             NVARCHAR(100)     NULL,
        [UpdatedDate]           DATETIME          NULL,
        [UpdatedBy]             NVARCHAR(100)     NULL,
        [OpenedBy]              NVARCHAR(100)     NULL,
        [OpenedDate]            DATETIME          NULL,
        [ProcessingStartedBy]   NVARCHAR(100)     NULL,
        [ProcessingStartedDate] DATETIME          NULL,
        [ReviewedBy]            NVARCHAR(100)     NULL,
        [ReviewedDate]          DATETIME          NULL,
        [FinalizedBy]           NVARCHAR(100)     NULL,
        [FinalizedDate]         DATETIME          NULL,
        [ProcessedDate]         DATETIME          NULL,
        [ApprovedDate]          DATETIME          NULL,
        [ApprovedBy]            NVARCHAR(100)     NULL
    );
    PRINT '  + Created table: dbo.GP_PayrollPeriods';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollPeriods exists. Reconciling columns...';

    -- PeriodCode
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'PeriodCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [PeriodCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: PeriodCode';
    END

    -- PeriodName
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'PeriodName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [PeriodName] NVARCHAR(100) NULL;
        PRINT '  + Added column: PeriodName';
    END

    -- PayrollYear
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'PayrollYear') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [PayrollYear] INT NULL;
        PRINT '  + Added column: PayrollYear';
    END

    -- PayrollMonth
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'PayrollMonth') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [PayrollMonth] INT NULL;
        PRINT '  + Added column: PayrollMonth';
    END

    -- Legacy compatibility: Year column
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'Year') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [Year] INT NULL;
        PRINT '  + Added legacy column: Year';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ALTER COLUMN [Year] INT NULL;
        PRINT '  = Ensured legacy column Year is nullable.';
    END

    -- Legacy compatibility: Month column
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'Month') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [Month] INT NULL;
        PRINT '  + Added legacy column: Month';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ALTER COLUMN [Month] INT NULL;
        PRINT '  = Ensured legacy column Month is nullable.';
    END

    -- StartDate
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'StartDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [StartDate] DATE NULL;
        PRINT '  + Added column: StartDate';
    END

    -- EndDate
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'EndDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [EndDate] DATE NULL;
        PRINT '  + Added column: EndDate';
    END

    -- PaymentDate
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'PaymentDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [PaymentDate] DATE NULL;
        PRINT '  + Added column: PaymentDate';
    END

    -- Status
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'Status') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [Status] NVARCHAR(30) NULL;
        PRINT '  + Added column: Status';
    END

    -- PeriodStatus
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'PeriodStatus') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [PeriodStatus] NVARCHAR(50) NULL;
        PRINT '  + Added column: PeriodStatus';
    END

    -- Notes
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'Notes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [Notes] NVARCHAR(500) NULL;
        PRINT '  + Added column: Notes';
    END

    -- IsActive
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'IsActive') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_PayrollPeriods_IsActive DEFAULT 1;
        PRINT '  + Added column: IsActive';
    END

    -- Audit Columns
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'CreatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_PayrollPeriods_CreatedDate DEFAULT GETDATE();
        PRINT '  + Added column: CreatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'CreatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [CreatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: CreatedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'UpdatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [UpdatedDate] DATETIME NULL;
        PRINT '  + Added column: UpdatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'UpdatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [UpdatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: UpdatedBy';
    END

    -- Workflow Columns
    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'OpenedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [OpenedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: OpenedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'OpenedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [OpenedDate] DATETIME NULL;
        PRINT '  + Added column: OpenedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'ProcessingStartedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [ProcessingStartedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: ProcessingStartedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'ProcessingStartedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [ProcessingStartedDate] DATETIME NULL;
        PRINT '  + Added column: ProcessingStartedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'ReviewedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [ReviewedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: ReviewedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'ReviewedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [ReviewedDate] DATETIME NULL;
        PRINT '  + Added column: ReviewedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'FinalizedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [FinalizedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: FinalizedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollPeriods]', N'FinalizedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollPeriods] ADD [FinalizedDate] DATETIME NULL;
        PRINT '  + Added column: FinalizedDate';
    END
END
GO

-- Reconcile default values and bidirectional backfills
UPDATE [dbo].[GP_PayrollPeriods]
SET [PayrollYear] = [Year]
WHERE [PayrollYear] IS NULL AND [Year] IS NOT NULL;

UPDATE [dbo].[GP_PayrollPeriods]
SET [PayrollMonth] = [Month]
WHERE [PayrollMonth] IS NULL AND [Month] IS NOT NULL;

UPDATE [dbo].[GP_PayrollPeriods]
SET [Year] = [PayrollYear]
WHERE [Year] IS NULL AND [PayrollYear] IS NOT NULL;

UPDATE [dbo].[GP_PayrollPeriods]
SET [Month] = [PayrollMonth]
WHERE [Month] IS NULL AND [PayrollMonth] IS NOT NULL;

UPDATE [dbo].[GP_PayrollPeriods]
SET [PeriodCode] = 'PR-' + CAST([PayrollYear] AS VARCHAR(10)) + '-' + RIGHT('0' + CAST([PayrollMonth] AS VARCHAR(10)), 2)
WHERE [PeriodCode] IS NULL OR [PeriodCode] = '';

UPDATE [dbo].[GP_PayrollPeriods]
SET [Status] = UPPER(ISNULL(NULLIF([PeriodStatus], ''), 'DRAFT'))
WHERE [Status] IS NULL OR [Status] = '';

UPDATE [dbo].[GP_PayrollPeriods]
SET [PeriodStatus] = [Status]
WHERE [PeriodStatus] IS NULL OR [PeriodStatus] = '';
GO

-- Create or update synchronization trigger between legacy Year/Month and modern PayrollYear/PayrollMonth
CREATE OR ALTER TRIGGER [dbo].[trg_GP_PayrollPeriods_SyncYearMonth]
ON [dbo].[GP_PayrollPeriods]
AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL() > 1 RETURN;

    UPDATE p
    SET p.[Year] = syncValues.[ResolvedYear],
        p.[PayrollYear] = syncValues.[ResolvedYear],
        p.[Month] = syncValues.[ResolvedMonth],
        p.[PayrollMonth] = syncValues.[ResolvedMonth]
    FROM [dbo].[GP_PayrollPeriods] p
    INNER JOIN inserted i ON p.[PayrollPeriodID] = i.[PayrollPeriodID]
    LEFT JOIN deleted d ON p.[PayrollPeriodID] = d.[PayrollPeriodID]
    CROSS APPLY (
        SELECT
            CASE
                WHEN d.[PayrollPeriodID] IS NULL THEN COALESCE(i.[PayrollYear], i.[Year])
                WHEN ISNULL(i.[PayrollYear], -2147483648) <> ISNULL(d.[PayrollYear], -2147483648)
                    THEN i.[PayrollYear]
                WHEN ISNULL(i.[Year], -2147483648) <> ISNULL(d.[Year], -2147483648)
                    THEN i.[Year]
                ELSE COALESCE(i.[PayrollYear], i.[Year])
            END AS [ResolvedYear],
            CASE
                WHEN d.[PayrollPeriodID] IS NULL THEN COALESCE(i.[PayrollMonth], i.[Month])
                WHEN ISNULL(i.[PayrollMonth], -2147483648) <> ISNULL(d.[PayrollMonth], -2147483648)
                    THEN i.[PayrollMonth]
                WHEN ISNULL(i.[Month], -2147483648) <> ISNULL(d.[Month], -2147483648)
                    THEN i.[Month]
                ELSE COALESCE(i.[PayrollMonth], i.[Month])
            END AS [ResolvedMonth]
    ) syncValues
    WHERE (p.[Year] IS NULL AND p.[PayrollYear] IS NOT NULL)
       OR (p.[Month] IS NULL AND p.[PayrollMonth] IS NOT NULL)
       OR (p.[PayrollYear] IS NULL AND p.[Year] IS NOT NULL)
       OR (p.[PayrollMonth] IS NULL AND p.[Month] IS NOT NULL)
       OR (p.[Year] <> p.[PayrollYear])
       OR (p.[Month] <> p.[PayrollMonth]);
END
GO

-- ============================================================================
-- 2. CREATE TABLE: dbo.GP_PayrollPeriodStatusHistory
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollPeriodStatusHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollPeriodStatusHistory] (
        [HistoryID]        INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollPeriodStatusHistory PRIMARY KEY,
        [PayrollPeriodID]  INT               NOT NULL,
        [FromStatus]       NVARCHAR(30)      NULL,
        [ToStatus]         NVARCHAR(30)      NOT NULL,
        [TransitionDate]   DATETIME          NOT NULL CONSTRAINT DF_GP_PayrollPeriodStatusHistory_TransitionDate DEFAULT GETDATE(),
        [TransitionBy]     NVARCHAR(100)     NOT NULL,
        [Notes]            NVARCHAR(500)     NULL,
        [IPAddress]        VARCHAR(50)       NULL,
        CONSTRAINT FK_GP_PayrollPeriodStatusHistory_Period FOREIGN KEY ([PayrollPeriodID]) 
            REFERENCES [dbo].[GP_PayrollPeriods]([PayrollPeriodID]) ON DELETE CASCADE
    );
    PRINT '  + Created table: dbo.GP_PayrollPeriodStatusHistory';
END
GO

-- ============================================================================
-- 3. INDEXES
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_PayrollPeriods_PeriodCode' AND object_id = OBJECT_ID(N'dbo.GP_PayrollPeriods'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_PayrollPeriods_PeriodCode]
        ON [dbo].[GP_PayrollPeriods]([PeriodCode])
        WHERE [PeriodCode] IS NOT NULL;
    PRINT '  + Created unique index: UQ_GP_PayrollPeriods_PeriodCode';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_PayrollPeriods_YearMonth' AND object_id = OBJECT_ID(N'dbo.GP_PayrollPeriods'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_PayrollPeriods_YearMonth]
        ON [dbo].[GP_PayrollPeriods]([PayrollYear], [PayrollMonth]);
    PRINT '  + Created unique index: UQ_GP_PayrollPeriods_YearMonth';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollPeriods_Dates' AND object_id = OBJECT_ID(N'dbo.GP_PayrollPeriods'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollPeriods_Dates]
        ON [dbo].[GP_PayrollPeriods]([StartDate], [EndDate]);
    PRINT '  + Created index: IX_GP_PayrollPeriods_Dates';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollPeriods_Status' AND object_id = OBJECT_ID(N'dbo.GP_PayrollPeriods'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollPeriods_Status]
        ON [dbo].[GP_PayrollPeriods]([Status], [IsActive]);
    PRINT '  + Created index: IX_GP_PayrollPeriods_Status';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollPeriodStatusHistory_PeriodID' AND object_id = OBJECT_ID(N'dbo.GP_PayrollPeriodStatusHistory'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollPeriodStatusHistory_PeriodID]
        ON [dbo].[GP_PayrollPeriodStatusHistory]([PayrollPeriodID], [TransitionDate] DESC);
    PRINT '  + Created index: IX_GP_PayrollPeriodStatusHistory_PeriodID';
END
GO

-- ============================================================================
-- 4. RECONCILE / REGISTER ACCESSIDS IN dbo.GP_AccessList
-- ============================================================================
-- Preserve / Reconcile AccessID 7001 as Payroll Processing (/main/payroll/process)
IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 7001)
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [ModuleID]      = 7,
        [ModuleName]    = N'Payroll',
        [FunctionName]  = N'Payroll Processing',
        [NavigationURL] = N'/main/payroll/process',
        [MenuID]        = 7,
        [DisplayOrder]  = 5,
        [IsActive]      = 1
    WHERE [AccessID] = 7001;
    PRINT '  = Reconciled AccessID 7001 -> Payroll Processing (/main/payroll/process)';
END
ELSE
BEGIN
    INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (7001, 7, N'Payroll', N'Payroll Processing', N'/main/payroll/process', 7, 5, 1);
    PRINT '  + Registered AccessID 7001 -> Payroll Processing (/main/payroll/process)';
END
GO

-- Preserve / Ensure AccessID 7002 as Salary Slips (/main/payroll/payslips)
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 7002)
BEGIN
    INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (7002, 7, N'Payroll', N'Salary Slips', N'/main/payroll/payslips', 7, 6, 1);
    PRINT '  + Registered AccessID 7002 -> Salary Slips (/main/payroll/payslips)';
END
GO

-- Register / Reconcile AccessID 7003 as Payroll Period Management (/main/payroll/periods)
IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 7003)
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [ModuleID]      = 7,
        [ModuleName]    = N'Payroll',
        [FunctionName]  = N'Payroll Period Management',
        [NavigationURL] = N'/main/payroll/periods',
        [MenuID]        = 7,
        [DisplayOrder]  = 4,
        [IsActive]      = 1
    WHERE [AccessID] = 7003;
    PRINT '  = Reconciled AccessID 7003 -> Payroll Period Management (/main/payroll/periods)';
END
ELSE
BEGIN
    INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (7003, 7, N'Payroll', N'Payroll Period Management', N'/main/payroll/periods', 7, 4, 1);
    PRINT '  + Registered AccessID 7003 -> Payroll Period Management (/main/payroll/periods)';
END
GO

-- ============================================================================
-- 5. SEED ROLE PERMISSION FOR 7003 NON-DESTRUCTIVELY (PRESERVING EXPLICIT DENIALS)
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
    -- Grant AccessID 7003 (Payroll Period Management) to Administrator if no record exists
    IF NOT EXISTS (
        SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
        WHERE [RoleID] = @AdminRoleID AND [AccessID] = 7003
    )
    BEGIN
        INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@AdminRoleID, 7003, 1, 'System', GETDATE());
        PRINT '  + Granted AccessID 7003 to Administrator RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10));
    END
    ELSE
    BEGIN
        PRINT '  = RoleWiseMenuAccess for Administrator and AccessID 7003 already exists (preserved).';
    END
END
GO

PRINT '==================================================================';
PRINT 'PayrollPeriod_Table_Setup.sql execution completed.';
PRINT '==================================================================';
GO

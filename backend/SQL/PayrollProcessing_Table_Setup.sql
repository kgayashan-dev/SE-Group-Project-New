-- ============================================================================
-- Script Name: PayrollProcessing_Table_Setup.sql
-- Description: Reconciles dbo.GP_PayrollRecords and dbo.GP_PayrollItems, creates
--              dbo.GP_PayrollValidationResults, registers AccessID 7001,
--              and sets up performance and integrity indexes.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Processing & Calculation Engine (AccessID: 7001)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying PayrollProcessing_Table_Setup.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. RECONCILE TABLE: dbo.GP_PayrollRecords
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollRecords]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollRecords] (
        [PayrollRecordID]            BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollRecords PRIMARY KEY,
        [PayrollPeriodID]            INT                  NOT NULL,
        [EmployeeID]                 INT                  NOT NULL,
        [SalaryHistoryID]            BIGINT               NULL,
        [BasicSalary]                DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_BasicSalary DEFAULT 0.00,
        [ScheduledWorkingDays]       DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_ScheduledWorkingDays DEFAULT 0.00,
        [WorkedDays]                 DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_WorkedDays DEFAULT 0.00,
        [PaidLeaveDays]              DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_PaidLeaveDays DEFAULT 0.00,
        [UnpaidLeaveDays]            DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_UnpaidLeaveDays DEFAULT 0.00,
        [AbsentDays]                 DECIMAL(10,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_AbsentDays DEFAULT 0.00,
        [OvertimeMinutes]            INT                  NOT NULL CONSTRAINT DF_GP_PayrollRecords_OvertimeMinutes DEFAULT 0,
        [OvertimeAmount]             DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_OvertimeAmount DEFAULT 0.00,
        [TotalEarnings]              DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_TotalEarnings DEFAULT 0.00,
        [AllowanceTotal]             DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_AllowanceTotal DEFAULT 0.00,
        [DeductionTotal]             DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_DeductionTotal DEFAULT 0.00,
        [EmployeeContributionTotal]  DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmpContribTotal DEFAULT 0.00,
        [EmployerContributionTotal]  DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprContribTotal DEFAULT 0.00,
        [GrossSalary]                DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_GrossSalary DEFAULT 0.00,
        [TaxableEarnings]            DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_TaxableEarnings DEFAULT 0.00,
        [PensionableEarnings]        DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_PensionableEarnings DEFAULT 0.00,
        [NetSalary]                  DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_NetSalary DEFAULT 0.00,
        [EmployerPayrollCost]        DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprPayrollCost DEFAULT 0.00,
        [PayrollStatus]              NVARCHAR(50)         NOT NULL CONSTRAINT DF_GP_PayrollRecords_PayrollStatus DEFAULT 'DRAFT',
        [ValidationStatus]           NVARCHAR(50)         NOT NULL CONSTRAINT DF_GP_PayrollRecords_ValidationStatus DEFAULT 'VALID',
        [CalculationVersion]         INT                  NOT NULL CONSTRAINT DF_GP_PayrollRecords_CalculationVersion DEFAULT 1,
        [ProcessedDate]              DATETIME             NULL,
        [ProcessedBy]                NVARCHAR(100)        NULL,
        [PayslipNumber]              NVARCHAR(100)        NULL,
        [PayslipPath]                NVARCHAR(1000)       NULL,
        [IsFinalized]                BIT                  NOT NULL CONSTRAINT DF_GP_PayrollRecords_IsFinalized DEFAULT 0,
        [FinalizedDate]              DATETIME             NULL,
        [FinalizedBy]                NVARCHAR(100)        NULL,
        [CreatedDate]                DATETIME             NOT NULL CONSTRAINT DF_GP_PayrollRecords_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]                  NVARCHAR(100)        NULL,
        [UpdatedDate]                DATETIME             NULL,
        [UpdatedBy]                  NVARCHAR(100)        NULL,
        CONSTRAINT FK_GP_PayrollRecords_Period FOREIGN KEY ([PayrollPeriodID])
            REFERENCES [dbo].[GP_PayrollPeriods]([PayrollPeriodID]),
        CONSTRAINT FK_GP_PayrollRecords_Employee FOREIGN KEY ([EmployeeID])
            REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT '  + Created table: dbo.GP_PayrollRecords';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollRecords exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'ScheduledWorkingDays') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [ScheduledWorkingDays] DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_ScheduledWorkingDays DEFAULT 0.00;
        PRINT '  + Added column: ScheduledWorkingDays';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'PaidLeaveDays') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [PaidLeaveDays] DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_PaidLeaveDays DEFAULT 0.00;
        PRINT '  + Added column: PaidLeaveDays';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'AbsentDays') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [AbsentDays] DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_AbsentDays DEFAULT 0.00;
        PRINT '  + Added column: AbsentDays';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'TotalEarnings') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [TotalEarnings] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_TotalEarnings DEFAULT 0.00;
        PRINT '  + Added column: TotalEarnings';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployeeContributionTotal') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployeeContributionTotal] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmpContribTotal DEFAULT 0.00;
        PRINT '  + Added column: EmployeeContributionTotal';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployerContributionTotal') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployerContributionTotal] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprContribTotal DEFAULT 0.00;
        PRINT '  + Added column: EmployerContributionTotal';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'TaxableEarnings') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [TaxableEarnings] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_TaxableEarnings DEFAULT 0.00;
        PRINT '  + Added column: TaxableEarnings';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'PensionableEarnings') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [PensionableEarnings] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_PensionableEarnings DEFAULT 0.00;
        PRINT '  + Added column: PensionableEarnings';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployerPayrollCost') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployerPayrollCost] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprPayrollCost DEFAULT 0.00;
        PRINT '  + Added column: EmployerPayrollCost';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'ValidationStatus') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [ValidationStatus] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollRecords_ValidationStatus DEFAULT 'VALID';
        PRINT '  + Added column: ValidationStatus';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'CalculationVersion') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [CalculationVersion] INT NOT NULL CONSTRAINT DF_GP_PayrollRecords_CalculationVersion DEFAULT 1;
        PRINT '  + Added column: CalculationVersion';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'ProcessedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [ProcessedDate] DATETIME NULL;
        PRINT '  + Added column: ProcessedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'ProcessedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [ProcessedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: ProcessedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'FinalizedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [FinalizedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: FinalizedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'SettingID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [SettingID] INT NULL;
        PRINT '  + Added column: SettingID';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'ReadinessStatus') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [ReadinessStatus] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollRecords_ReadinessStatus DEFAULT 'READY';
        PRINT '  + Added column: ReadinessStatus';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'BlockingReason') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [BlockingReason] NVARCHAR(500) NULL;
        PRINT '  + Added column: BlockingReason';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EpfQualifyingEarnings') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EpfQualifyingEarnings] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EpfQualifying DEFAULT 0.00;
        PRINT '  + Added column: EpfQualifyingEarnings';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EtfQualifyingEarnings') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EtfQualifyingEarnings] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EtfQualifying DEFAULT 0.00;
        PRINT '  + Added column: EtfQualifyingEarnings';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployeeEpfRate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployeeEpfRate] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmpEpfRate DEFAULT 0.00;
        PRINT '  + Added column: EmployeeEpfRate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployerEpfRate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployerEpfRate] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprEpfRate DEFAULT 0.00;
        PRINT '  + Added column: EmployerEpfRate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployerEtfRate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployerEtfRate] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprEtfRate DEFAULT 0.00;
        PRINT '  + Added column: EmployerEtfRate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployeeEpfAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployeeEpfAmount] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmpEpfAmt DEFAULT 0.00;
        PRINT '  + Added column: EmployeeEpfAmount';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployerEpfAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployerEpfAmount] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprEpfAmt DEFAULT 0.00;
        PRINT '  + Added column: EmployerEpfAmount';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollRecords]', N'EmployerEtfAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] ADD [EmployerEtfAmount] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollRecords_EmprEtfAmt DEFAULT 0.00;
        PRINT '  + Added column: EmployerEtfAmount';
    END

    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollRecords_Setting')
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords] DROP CONSTRAINT FK_GP_PayrollRecords_Setting;
    END

    IF OBJECT_ID(N'[dbo].[GP_PayrollSettings]', N'U') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollRecords]
            ADD CONSTRAINT FK_GP_PayrollRecords_Setting FOREIGN KEY ([SettingID])
            REFERENCES [dbo].[GP_PayrollSettings]([SettingID])
            ON DELETE SET NULL;
        PRINT '  + Configured foreign key: FK_GP_PayrollRecords_Setting (ON DELETE SET NULL)';
    END
END
GO

-- Reconcile default TotalEarnings for existing records
UPDATE [dbo].[GP_PayrollRecords]
SET [TotalEarnings] = [AllowanceTotal] + [OvertimeAmount]
WHERE [TotalEarnings] = 0.00 AND ([AllowanceTotal] > 0 OR [OvertimeAmount] > 0);
GO

-- Unique Index on (PayrollPeriodID, EmployeeID)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_PayrollRecords_Period_Employee' AND object_id = OBJECT_ID(N'dbo.GP_PayrollRecords'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_PayrollRecords_Period_Employee]
        ON [dbo].[GP_PayrollRecords]([PayrollPeriodID], [EmployeeID]);
    PRINT '  + Created unique index: UQ_GP_PayrollRecords_Period_Employee';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollRecords_Period_Status' AND object_id = OBJECT_ID(N'dbo.GP_PayrollRecords'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollRecords_Period_Status]
        ON [dbo].[GP_PayrollRecords]([PayrollPeriodID], [PayrollStatus], [IsFinalized]);
    PRINT '  + Created index: IX_GP_PayrollRecords_Period_Status';
END
GO

-- ============================================================================
-- 2. RECONCILE TABLE: dbo.GP_PayrollItems
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollItems]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollItems] (
        [PayrollItemID]         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollItems PRIMARY KEY,
        [PayrollRecordID]       BIGINT               NOT NULL,
        [SalaryComponentID]     INT                  NULL,
        [ComponentCode]         NVARCHAR(50)         NULL,
        [ComponentName]         NVARCHAR(150)        NOT NULL,
        [ComponentType]         NVARCHAR(50)         NOT NULL CONSTRAINT DF_GP_PayrollItems_ComponentType DEFAULT 'EARNING',
        [ItemCode]              NVARCHAR(50)         NULL,
        [ItemName]              NVARCHAR(200)        NULL,
        [ItemType]              NVARCHAR(50)         NULL,
        [Quantity]              DECIMAL(18,4)        NULL,
        [Rate]                  DECIMAL(18,4)        NULL,
        [Amount]                DECIMAL(18,2)        NULL,
        [IsActive]              BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_IsActive DEFAULT 1,
        [CalculationType]       NVARCHAR(50)         NOT NULL CONSTRAINT DF_GP_PayrollItems_CalculationType DEFAULT 'FIXED',
        [PercentageBase]        NVARCHAR(50)         NOT NULL CONSTRAINT DF_GP_PayrollItems_PercentageBase DEFAULT 'NONE',
        [ConfiguredValue]       DECIMAL(18,4)        NOT NULL CONSTRAINT DF_GP_PayrollItems_ConfiguredValue DEFAULT 0.0000,
        [CalculationBaseAmount] DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollItems_CalcBaseAmount DEFAULT 0.00,
        [CalculatedAmount]      DECIMAL(18,2)        NOT NULL CONSTRAINT DF_GP_PayrollItems_CalculatedAmount DEFAULT 0.00,
        [CalculationOrder]      INT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_CalculationOrder DEFAULT 1,
        [Taxable]               BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_Taxable DEFAULT 0,
        [Pensionable]           BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_Pensionable DEFAULT 0,
        [GrossAffecting]        BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_GrossAffecting DEFAULT 1,
        [NetAffecting]          BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_NetAffecting DEFAULT 1,
        [EmployerContribution]  BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_EmployerContrib DEFAULT 0,
        [ManualAdjustment]      BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_ManualAdjustment DEFAULT 0,
        [RequiresManualEntry]   BIT                  NOT NULL CONSTRAINT DF_GP_PayrollItems_ReqManual DEFAULT 0,
        [Remarks]               NVARCHAR(500)        NULL,
        [CreatedDate]           DATETIME             NOT NULL CONSTRAINT DF_GP_PayrollItems_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]             NVARCHAR(100)        NULL,
        CONSTRAINT FK_GP_PayrollItems_Record FOREIGN KEY ([PayrollRecordID])
            REFERENCES [dbo].[GP_PayrollRecords]([PayrollRecordID]) ON DELETE CASCADE
    );
    PRINT '  + Created table: dbo.GP_PayrollItems';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollItems exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'SalaryComponentID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [SalaryComponentID] INT NULL;
        PRINT '  + Added column: SalaryComponentID';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ComponentCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [ComponentCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: ComponentCode';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ComponentName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [ComponentName] NVARCHAR(150) NULL;
        PRINT '  + Added column: ComponentName';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ComponentType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [ComponentType] NVARCHAR(50) NULL;
        PRINT '  + Added column: ComponentType';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'CalculationType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [CalculationType] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollItems_CalculationType DEFAULT 'FIXED';
        PRINT '  + Added column: CalculationType';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'PercentageBase') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [PercentageBase] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollItems_PercentageBase DEFAULT 'NONE';
        PRINT '  + Added column: PercentageBase';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ConfiguredValue') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [ConfiguredValue] DECIMAL(18,4) NOT NULL CONSTRAINT DF_GP_PayrollItems_ConfiguredValue DEFAULT 0.0000;
        PRINT '  + Added column: ConfiguredValue';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'CalculationBaseAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [CalculationBaseAmount] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollItems_CalcBaseAmount DEFAULT 0.00;
        PRINT '  + Added column: CalculationBaseAmount';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'CalculatedAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [CalculatedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_PayrollItems_CalculatedAmount DEFAULT 0.00;
        PRINT '  + Added column: CalculatedAmount';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'CalculationOrder') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [CalculationOrder] INT NOT NULL CONSTRAINT DF_GP_PayrollItems_CalculationOrder DEFAULT 1;
        PRINT '  + Added column: CalculationOrder';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'Taxable') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [Taxable] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_Taxable DEFAULT 0;
        PRINT '  + Added column: Taxable';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'Pensionable') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [Pensionable] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_Pensionable DEFAULT 0;
        PRINT '  + Added column: Pensionable';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'GrossAffecting') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [GrossAffecting] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_GrossAffecting DEFAULT 1;
        PRINT '  + Added column: GrossAffecting';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'NetAffecting') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [NetAffecting] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_NetAffecting DEFAULT 1;
        PRINT '  + Added column: NetAffecting';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'EmployerContribution') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [EmployerContribution] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_EmployerContrib DEFAULT 0;
        PRINT '  + Added column: EmployerContribution';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ManualAdjustment') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [ManualAdjustment] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_ManualAdjustment DEFAULT 0;
        PRINT '  + Added column: ManualAdjustment';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'RequiresManualEntry') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ADD [RequiresManualEntry] BIT NOT NULL CONSTRAINT DF_GP_PayrollItems_ReqManual DEFAULT 0;
        PRINT '  + Added column: RequiresManualEntry';
    END

    -- Relax legacy NOT NULL columns so they never fail on insertion
    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ItemType') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ALTER COLUMN [ItemType] NVARCHAR(50) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ItemName') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ALTER COLUMN [ItemName] NVARCHAR(200) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'Amount') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollItems] ALTER COLUMN [Amount] DECIMAL(18,2) NULL;
    END
END
GO

-- Reconcile legacy ItemName/ItemCode/Amount with ComponentName/ComponentCode/CalculatedAmount
IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ItemName') IS NOT NULL AND COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ComponentName') IS NOT NULL
BEGIN
    UPDATE [dbo].[GP_PayrollItems]
    SET [ComponentName] = [ItemName]
    WHERE [ComponentName] IS NULL AND [ItemName] IS NOT NULL;

    UPDATE [dbo].[GP_PayrollItems]
    SET [ItemName] = [ComponentName]
    WHERE [ItemName] IS NULL AND [ComponentName] IS NOT NULL;
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ItemCode') IS NOT NULL AND COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ComponentCode') IS NOT NULL
BEGIN
    UPDATE [dbo].[GP_PayrollItems]
    SET [ComponentCode] = [ItemCode]
    WHERE [ComponentCode] IS NULL AND [ItemCode] IS NOT NULL;

    UPDATE [dbo].[GP_PayrollItems]
    SET [ItemCode] = [ComponentCode]
    WHERE [ItemCode] IS NULL AND [ComponentCode] IS NOT NULL;
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ItemType') IS NOT NULL AND COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'ComponentType') IS NOT NULL
BEGIN
    UPDATE [dbo].[GP_PayrollItems]
    SET [ComponentType] = [ItemType]
    WHERE [ComponentType] IS NULL AND [ItemType] IS NOT NULL;

    UPDATE [dbo].[GP_PayrollItems]
    SET [ItemType] = [ComponentType]
    WHERE [ItemType] IS NULL AND [ComponentType] IS NOT NULL;
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'Amount') IS NOT NULL AND COL_LENGTH(N'[dbo].[GP_PayrollItems]', N'CalculatedAmount') IS NOT NULL
BEGIN
    UPDATE [dbo].[GP_PayrollItems]
    SET [CalculatedAmount] = [Amount]
    WHERE [CalculatedAmount] = 0.00 AND [Amount] <> 0.00;

    UPDATE [dbo].[GP_PayrollItems]
    SET [Amount] = [CalculatedAmount]
    WHERE [Amount] = 0.00 AND [CalculatedAmount] <> 0.00;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollItems_Record' AND object_id = OBJECT_ID(N'dbo.GP_PayrollItems'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollItems_Record]
        ON [dbo].[GP_PayrollItems]([PayrollRecordID], [CalculationOrder]);
    PRINT '  + Created index: IX_GP_PayrollItems_Record';
END
GO

-- ============================================================================
-- 3. CREATE TABLE: dbo.GP_PayrollValidationResults
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollValidationResults]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollValidationResults] (
        [ValidationResultID] BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollValidationResults PRIMARY KEY,
        [PayrollPeriodID]    INT                  NOT NULL,
        [EmployeeID]         INT                  NOT NULL,
        [PayrollRecordID]    BIGINT               NULL,
        [Severity]           NVARCHAR(20)         NOT NULL CONSTRAINT DF_GP_PayrollVal_Severity DEFAULT 'WARNING', -- 'ERROR', 'WARNING', 'INFO'
        [ValidationCode]     NVARCHAR(50)         NOT NULL,
        [Message]            NVARCHAR(500)        NOT NULL,
        [AffectedDate]       DATE                 NULL,
        [IsResolved]         BIT                  NOT NULL CONSTRAINT DF_GP_PayrollVal_IsResolved DEFAULT 0,
        [ResolutionNotes]    NVARCHAR(500)        NULL,
        [CreatedDate]        DATETIME             NOT NULL CONSTRAINT DF_GP_PayrollVal_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]          NVARCHAR(100)        NULL,
        CONSTRAINT FK_GP_PayrollVal_Period FOREIGN KEY ([PayrollPeriodID])
            REFERENCES [dbo].[GP_PayrollPeriods]([PayrollPeriodID]),
        CONSTRAINT FK_GP_PayrollVal_Employee FOREIGN KEY ([EmployeeID])
            REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT '  + Created table: dbo.GP_PayrollValidationResults';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollValidationResults exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_PayrollValidationResults]', N'AffectedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollValidationResults] ADD [AffectedDate] DATE NULL;
        PRINT '  + Added column: AffectedDate';
    END
END
GO

-- Reconcile dbo.GP_SalaryComponents calculation basis and employer cost flags
IF OBJECT_ID(N'[dbo].[GP_SalaryComponents]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsOvertimeBasis') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsOvertimeBasis] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsOvertimeBasis DEFAULT 0;
        PRINT '  + Added column: IsOvertimeBasis';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsUnpaidLeaveBasis') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsUnpaidLeaveBasis] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsUnpaidLeaveBasis DEFAULT 0;
        PRINT '  + Added column: IsUnpaidLeaveBasis';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsEPFBase') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsEPFBase] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsEPFBase DEFAULT 0;
        PRINT '  + Added column: IsEPFBase';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsETFBase') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsETFBase] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsETFBase DEFAULT 0;
        PRINT '  + Added column: IsETFBase';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'AffectsEmployerCost') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [AffectsEmployerCost] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_AffectsEmployerCost DEFAULT 0;
        PRINT '  + Added column: AffectsEmployerCost';
    END
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollValidationResults_Period_Emp' AND object_id = OBJECT_ID(N'dbo.GP_PayrollValidationResults'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollValidationResults_Period_Emp]
        ON [dbo].[GP_PayrollValidationResults]([PayrollPeriodID], [EmployeeID], [Severity]);
    PRINT '  + Created index: IX_GP_PayrollValidationResults_Period_Emp';
END
GO

-- ============================================================================
-- 4. CREATE / RECONCILE TABLE: dbo.GP_PayrollSettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollSettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollSettings] (
        [SettingID]                     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollSettings PRIMARY KEY,
        [SettingCode]                   NVARCHAR(50)      NOT NULL,
        [SettingName]                   NVARCHAR(150)     NOT NULL,
        [Description]                   NVARCHAR(500)     NULL,
        [StandardDailyHours]            DECIMAL(5,2)      NULL,
        [OvertimeMultiplier]            DECIMAL(5,2)      NULL,
        [OvertimeCalculationPolicy]     NVARCHAR(50)      NULL, -- 'BASIC_HOURLY', 'GROSS_HOURLY', 'NONE'
        [UnpaidLeaveCalculationPolicy]  NVARCHAR(50)      NULL, -- 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE'
        [MissingAttendancePolicy]       NVARCHAR(50)      NULL, -- 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT'
        [RequireApprovedAttendance]     BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_ReqAppAtt DEFAULT 1,
        [RequireApprovedOvertime]       BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_ReqAppOT DEFAULT 1,
        [OvertimeSalaryComponentID]     INT               NULL,
        [UnpaidLeaveSalaryComponentID]  INT               NULL,
        [EffectiveFrom]                 DATE              NULL,
        [EffectiveTo]                   DATE              NULL,
        [IsActive]                      BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_IsActive DEFAULT 0,
        [CreatedDate]                   DATETIME          NOT NULL CONSTRAINT DF_GP_PayrollSettings_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]                     NVARCHAR(100)     NULL,
        [UpdatedDate]                   DATETIME          NULL,
        [UpdatedBy]                     NVARCHAR(100)     NULL,
        CONSTRAINT FK_GP_PayrollSettings_OTComp FOREIGN KEY ([OvertimeSalaryComponentID])
            REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]),
        CONSTRAINT FK_GP_PayrollSettings_UnpaidComp FOREIGN KEY ([UnpaidLeaveSalaryComponentID])
            REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID])
    );
    PRINT '  + Created table: dbo.GP_PayrollSettings';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollSettings exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'SettingCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [SettingCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: SettingCode';
        EXEC(N'UPDATE [dbo].[GP_PayrollSettings] SET [SettingCode] = ''DEFAULT_POLICY'' WHERE [SettingCode] IS NULL;');
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'SettingName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [SettingName] NVARCHAR(150) NULL;
        PRINT '  + Added column: SettingName';
        EXEC(N'UPDATE [dbo].[GP_PayrollSettings] SET [SettingName] = ''Default Organizational Payroll Policy'' WHERE [SettingName] IS NULL;');
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'Description') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [Description] NVARCHAR(500) NULL;
        PRINT '  + Added column: Description';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EffectiveFrom') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EffectiveFrom] DATE NULL;
        PRINT '  + Added column: EffectiveFrom';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EffectiveTo') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EffectiveTo] DATE NULL;
        PRINT '  + Added column: EffectiveTo';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'StandardDailyHours') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [StandardDailyHours] DECIMAL(5,2) NULL;
        PRINT '  + Added column: StandardDailyHours';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [StandardDailyHours] DECIMAL(5,2) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeMultiplier') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeMultiplier] DECIMAL(5,2) NULL;
        PRINT '  + Added column: OvertimeMultiplier';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [OvertimeMultiplier] DECIMAL(5,2) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeCalculationPolicy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeCalculationPolicy] NVARCHAR(50) NULL;
        PRINT '  + Added column: OvertimeCalculationPolicy';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [OvertimeCalculationPolicy] NVARCHAR(50) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'UnpaidLeaveCalculationPolicy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [UnpaidLeaveCalculationPolicy] NVARCHAR(50) NULL;
        PRINT '  + Added column: UnpaidLeaveCalculationPolicy';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [UnpaidLeaveCalculationPolicy] NVARCHAR(50) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'MissingAttendancePolicy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [MissingAttendancePolicy] NVARCHAR(50) NULL;
        PRINT '  + Added column: MissingAttendancePolicy';
    END
    ELSE
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [MissingAttendancePolicy] NVARCHAR(50) NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'RequireApprovedAttendance') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [RequireApprovedAttendance] BIT NOT NULL CONSTRAINT DF_GP_PayrollSettings_ReqAppAtt DEFAULT 1;
        PRINT '  + Added column: RequireApprovedAttendance';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'RequireApprovedOvertime') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [RequireApprovedOvertime] BIT NOT NULL CONSTRAINT DF_GP_PayrollSettings_ReqAppOT DEFAULT 1;
        PRINT '  + Added column: RequireApprovedOvertime';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeSalaryComponentID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeSalaryComponentID] INT NULL;
        PRINT '  + Added column: OvertimeSalaryComponentID';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'UnpaidLeaveSalaryComponentID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [UnpaidLeaveSalaryComponentID] INT NULL;
        PRINT '  + Added column: UnpaidLeaveSalaryComponentID';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeMinimumMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeMinimumMinutes] INT NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTMin DEFAULT 0;
        PRINT '  + Added column: OvertimeMinimumMinutes';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeRoundingMethod') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeRoundingMethod] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTRound DEFAULT 'NONE';
        PRINT '  + Added column: OvertimeRoundingMethod';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeRoundingIntervalMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeRoundingIntervalMinutes] INT NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTInterval DEFAULT 1;
        PRINT '  + Added column: OvertimeRoundingIntervalMinutes';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeDailyThresholdMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeDailyThresholdMinutes] INT NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTDailyThresh DEFAULT 0;
        PRINT '  + Added column: OvertimeDailyThresholdMinutes';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeWeeklyThresholdMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeWeeklyThresholdMinutes] INT NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTWklyThresh DEFAULT 0;
        PRINT '  + Added column: OvertimeWeeklyThresholdMinutes';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'ExcludeBreakMinutesFromOvertime') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [ExcludeBreakMinutesFromOvertime] BIT NOT NULL CONSTRAINT DF_GP_PayrollSettings_ExclBreak DEFAULT 0;
        PRINT '  + Added column: ExcludeBreakMinutesFromOvertime';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'HolidayOvertimeMultiplier') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [HolidayOvertimeMultiplier] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollSettings_HolMult DEFAULT 2.00;
        PRINT '  + Added column: HolidayOvertimeMultiplier';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'RestDayOvertimeMultiplier') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [RestDayOvertimeMultiplier] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollSettings_RestMult DEFAULT 1.50;
        PRINT '  + Added column: RestDayOvertimeMultiplier';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'CurrencyRoundingScale') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [CurrencyRoundingScale] INT NOT NULL CONSTRAINT DF_GP_PayrollSettings_CurrScale DEFAULT 2;
        PRINT '  + Added column: CurrencyRoundingScale';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'CurrencyRoundingMethod') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [CurrencyRoundingMethod] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollSettings_CurrRound DEFAULT 'AWAY_FROM_ZERO';
        PRINT '  + Added column: CurrencyRoundingMethod';
    END

    -- Clean up any orphaned component references before adding foreign keys
    UPDATE s
    SET s.[OvertimeSalaryComponentID] = NULL
    FROM [dbo].[GP_PayrollSettings] s
    LEFT JOIN [dbo].[GP_SalaryComponents] c ON c.[SalaryComponentID] = s.[OvertimeSalaryComponentID]
    WHERE s.[OvertimeSalaryComponentID] IS NOT NULL AND c.[SalaryComponentID] IS NULL;

    UPDATE s
    SET s.[UnpaidLeaveSalaryComponentID] = NULL
    FROM [dbo].[GP_PayrollSettings] s
    LEFT JOIN [dbo].[GP_SalaryComponents] c ON c.[SalaryComponentID] = s.[UnpaidLeaveSalaryComponentID]
    WHERE s.[UnpaidLeaveSalaryComponentID] IS NOT NULL AND c.[SalaryComponentID] IS NULL;

    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollSettings_OTComp')
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] DROP CONSTRAINT FK_GP_PayrollSettings_OTComp;
    END

    IF OBJECT_ID(N'[dbo].[GP_SalaryComponents]', N'U') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings]
            ADD CONSTRAINT FK_GP_PayrollSettings_OTComp FOREIGN KEY ([OvertimeSalaryComponentID])
            REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);
        PRINT '  + Added foreign key: FK_GP_PayrollSettings_OTComp';
    END

    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollSettings_UnpaidComp')
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] DROP CONSTRAINT FK_GP_PayrollSettings_UnpaidComp;
    END

    IF OBJECT_ID(N'[dbo].[GP_SalaryComponents]', N'U') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings]
            ADD CONSTRAINT FK_GP_PayrollSettings_UnpaidComp FOREIGN KEY ([UnpaidLeaveSalaryComponentID])
            REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);
        PRINT '  + Added foreign key: FK_GP_PayrollSettings_UnpaidComp';
    END
END
GO

-- Enforce unique setting code
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_PayrollSettings_SettingCode' AND object_id = OBJECT_ID(N'dbo.GP_PayrollSettings'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_PayrollSettings_SettingCode]
        ON [dbo].[GP_PayrollSettings]([SettingCode])
        WHERE [SettingCode] IS NOT NULL;
    PRINT '  + Created unique index: UQ_GP_PayrollSettings_SettingCode';
END
GO

-- Enforce exactly one active organizational payroll setting via filtered unique index
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_PayrollSettings_SingleActive' AND object_id = OBJECT_ID(N'dbo.GP_PayrollSettings'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_PayrollSettings_SingleActive]
        ON [dbo].[GP_PayrollSettings]([IsActive])
        WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index: UQ_GP_PayrollSettings_SingleActive';
END
GO

-- ============================================================================
-- 5. REGISTER ACCESSID 7001 & 7006 IN GP_AccessList AND RoleWiseMenuAccess
-- ============================================================================
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'GP_AccessList')
BEGIN
    -- AccessID 7001 (Payroll Processing)
    IF NOT EXISTS (SELECT 1 FROM dbo.GP_AccessList WHERE AccessID = 7001)
    BEGIN
        INSERT INTO dbo.GP_AccessList (
            AccessID, ModuleID, ModuleName, FunctionName, NavigationURL, MenuID, DisplayOrder, SubMenuID, IsActive
        )
        VALUES (
            7001, 7, 'Payroll', 'Payroll Processing', '/main/payroll/process', 7, 5, 1, 1
        );
        PRINT '  + Registered AccessID 7001 in dbo.GP_AccessList';
    END
    ELSE
    BEGIN
        UPDATE dbo.GP_AccessList
        SET ModuleID      = 7,
            ModuleName    = 'Payroll',
            FunctionName  = 'Payroll Processing',
            NavigationURL = '/main/payroll/process',
            MenuID        = 7,
            DisplayOrder  = 5,
            SubMenuID     = 1,
            IsActive      = 1
        WHERE AccessID = 7001;
        PRINT '  = Reconciled AccessID 7001 in dbo.GP_AccessList';
    END

    -- AccessID 7006 (Payroll Settings Management)
    IF NOT EXISTS (SELECT 1 FROM dbo.GP_AccessList WHERE AccessID = 7006)
    BEGIN
        INSERT INTO dbo.GP_AccessList (
            AccessID, ModuleID, ModuleName, FunctionName, NavigationURL, MenuID, DisplayOrder, SubMenuID, IsActive
        )
        VALUES (
            7006, 7, 'Payroll', 'Payroll Settings', '/main/payroll/settings', 7, 1, 6, 1
        );
        PRINT '  + Registered AccessID 7006 in dbo.GP_AccessList';
    END
    ELSE
    BEGIN
        UPDATE dbo.GP_AccessList
        SET ModuleID      = 7,
            ModuleName    = 'Payroll',
            FunctionName  = 'Payroll Settings',
            NavigationURL = '/main/payroll/settings',
            MenuID        = 7,
            DisplayOrder  = 1,
            SubMenuID     = 6,
            IsActive      = 1
        WHERE AccessID = 7006;
        PRINT '  = Reconciled AccessID 7006 in dbo.GP_AccessList';
    END
END
GO

-- Ensure Administrator (RoleID 1), HR Manager (RoleID 2), and Payroll Officer (RoleID 3) have access in RoleWiseMenuAccess
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'RoleWiseMenuAccess')
BEGIN
    -- 7001
    IF NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = 1 AND AccessID = 7001)
        INSERT INTO dbo.RoleWiseMenuAccess (RoleID, AccessID, IsActive, AddedBy, AddedDate) VALUES (1, 7001, 1, 'System', GETDATE());
    ELSE
        UPDATE dbo.RoleWiseMenuAccess SET IsActive = 1 WHERE RoleID = 1 AND AccessID = 7001;

    IF NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = 2 AND AccessID = 7001)
        INSERT INTO dbo.RoleWiseMenuAccess (RoleID, AccessID, IsActive, AddedBy, AddedDate) VALUES (2, 7001, 1, 'System', GETDATE());
    ELSE
        UPDATE dbo.RoleWiseMenuAccess SET IsActive = 1 WHERE RoleID = 2 AND AccessID = 7001;

    -- 7006 (Payroll Settings)
    IF NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = 1 AND AccessID = 7006)
        INSERT INTO dbo.RoleWiseMenuAccess (RoleID, AccessID, IsActive, AddedBy, AddedDate) VALUES (1, 7006, 1, 'System', GETDATE());
    ELSE
        UPDATE dbo.RoleWiseMenuAccess SET IsActive = 1 WHERE RoleID = 1 AND AccessID = 7006;

    IF NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = 2 AND AccessID = 7006)
        INSERT INTO dbo.RoleWiseMenuAccess (RoleID, AccessID, IsActive, AddedBy, AddedDate) VALUES (2, 7006, 1, 'System', GETDATE());
    ELSE
        UPDATE dbo.RoleWiseMenuAccess SET IsActive = 1 WHERE RoleID = 2 AND AccessID = 7006;

    IF NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = 3 AND AccessID = 7006)
        INSERT INTO dbo.RoleWiseMenuAccess (RoleID, AccessID, IsActive, AddedBy, AddedDate) VALUES (3, 7006, 1, 'System', GETDATE());
    ELSE
        UPDATE dbo.RoleWiseMenuAccess SET IsActive = 1 WHERE RoleID = 3 AND AccessID = 7006;

    PRINT '  + Configured RoleWiseMenuAccess for AccessIDs 7001 & 7006';
END
GO

PRINT '==================================================================';
PRINT 'PayrollProcessing_Table_Setup.sql Completed Successfully.';
PRINT '==================================================================';
GO

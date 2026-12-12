-- ============================================================================
-- Script Name: PayrollSettings_Table_Setup.sql
-- Description: Creates and reconciles dbo.GP_PayrollSettings table, schema columns,
--              constraints, foreign keys, and unique indexes for enterprise
--              configurable, effective-dated payroll calculation policies.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Settings & Policy Hardening (AccessID: 7006)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying PayrollSettings_Table_Setup.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. TABLE: dbo.GP_PayrollSettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollSettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollSettings] (
        [SettingID]                       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_PayrollSettings PRIMARY KEY,
        [SettingCode]                     NVARCHAR(50)      NOT NULL,
        [SettingName]                     NVARCHAR(150)     NOT NULL,
        [Description]                     NVARCHAR(500)     NULL,
        [StandardDailyHours]              DECIMAL(5,2)      NULL CONSTRAINT DF_GP_PayrollSettings_StdDailyHours DEFAULT 8.00,
        [MissingAttendancePolicy]         NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_MissingAtt DEFAULT 'BLOCK_EMPLOYEE',
        [OvertimeCalculationPolicy]       NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTPolicy DEFAULT 'BASIC_HOURLY',
        [OvertimeMultiplier]              DECIMAL(5,2)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTMult DEFAULT 1.50,
        [OvertimeSalaryComponentID]       INT               NULL,
        [UnpaidLeaveCalculationPolicy]    NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_ULPolicy DEFAULT 'BASIC_FIXED_30_DAYS',
        [UnpaidLeaveSalaryComponentID]    INT               NULL,
        [RequireApprovedAttendance]       BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_ReqAppAtt DEFAULT 1,
        [RequireApprovedOvertime]         BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_ReqAppOT DEFAULT 1,
        [OvertimeMinimumMinutes]          INT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTMin DEFAULT 0,
        [OvertimeRoundingMethod]          NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTRound DEFAULT 'NONE',
        [OvertimeRoundingIntervalMinutes] INT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTInterval DEFAULT 1,
        [OvertimeDailyThresholdMinutes]   INT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTDailyThresh DEFAULT 0,
        [OvertimeWeeklyThresholdMinutes]  INT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTWklyThresh DEFAULT 0,
        [ExcludeBreakMinutesFromOvertime] BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_ExclBreak DEFAULT 0,
        [HolidayOvertimeMultiplier]       DECIMAL(5,2)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_HolMult DEFAULT 2.00,
        [RestDayOvertimeMultiplier]       DECIMAL(5,2)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_RestMult DEFAULT 1.50,
        [CurrencyRoundingScale]           INT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_CurrScale DEFAULT 2,
        [CurrencyRoundingMethod]          NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_PayrollSettings_CurrRound DEFAULT 'AWAY_FROM_ZERO',
        [EffectiveFrom]                   DATE              NOT NULL CONSTRAINT DF_GP_PayrollSettings_EffFrom DEFAULT '2026-01-01',
        [EffectiveTo]                     DATE              NULL,
        [IsActive]                        BIT               NOT NULL CONSTRAINT DF_GP_PayrollSettings_IsActive DEFAULT 0,
        [CreatedDate]                     DATETIME          NOT NULL CONSTRAINT DF_GP_PayrollSettings_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]                       NVARCHAR(100)     NULL,
        [UpdatedDate]                     DATETIME          NULL,
        [UpdatedBy]                       NVARCHAR(100)     NULL,
        CONSTRAINT FK_GP_PayrollSettings_OTComp FOREIGN KEY ([OvertimeSalaryComponentID])
            REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]),
        CONSTRAINT FK_GP_PayrollSettings_UnpaidComp FOREIGN KEY ([UnpaidLeaveSalaryComponentID])
            REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID])
    );
    PRINT '  + Created table: dbo.GP_PayrollSettings';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_PayrollSettings exists. Reconciling schema columns...';

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'SettingCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [SettingCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: SettingCode';
        EXEC(N'UPDATE [dbo].[GP_PayrollSettings] SET [SettingCode] = ''DEFAULT_POLICY'' WHERE [SettingCode] IS NULL;');
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [SettingCode] NVARCHAR(50) NOT NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'SettingName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [SettingName] NVARCHAR(150) NULL;
        PRINT '  + Added column: SettingName';
        EXEC(N'UPDATE [dbo].[GP_PayrollSettings] SET [SettingName] = ''Default Corporate Enterprise Payroll Policy'' WHERE [SettingName] IS NULL;');
        ALTER TABLE [dbo].[GP_PayrollSettings] ALTER COLUMN [SettingName] NVARCHAR(150) NOT NULL;
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'Description') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [Description] NVARCHAR(500) NULL;
        PRINT '  + Added column: Description';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'StandardDailyHours') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [StandardDailyHours] DECIMAL(5,2) NULL;
        PRINT '  + Added column: StandardDailyHours';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'MissingAttendancePolicy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [MissingAttendancePolicy] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollSettings_MissingAtt DEFAULT 'BLOCK_EMPLOYEE';
        PRINT '  + Added column: MissingAttendancePolicy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeCalculationPolicy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeCalculationPolicy] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTPolicy DEFAULT 'BASIC_HOURLY';
        PRINT '  + Added column: OvertimeCalculationPolicy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeMultiplier') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeMultiplier] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollSettings_OTMult DEFAULT 1.50;
        PRINT '  + Added column: OvertimeMultiplier';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'OvertimeSalaryComponentID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [OvertimeSalaryComponentID] INT NULL;
        PRINT '  + Added column: OvertimeSalaryComponentID';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'UnpaidLeaveCalculationPolicy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [UnpaidLeaveCalculationPolicy] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_PayrollSettings_ULPolicy DEFAULT 'BASIC_FIXED_30_DAYS';
        PRINT '  + Added column: UnpaidLeaveCalculationPolicy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'UnpaidLeaveSalaryComponentID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [UnpaidLeaveSalaryComponentID] INT NULL;
        PRINT '  + Added column: UnpaidLeaveSalaryComponentID';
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

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EffectiveFrom') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EffectiveFrom] DATE NOT NULL CONSTRAINT DF_GP_PayrollSettings_EffFrom DEFAULT '2026-01-01';
        PRINT '  + Added column: EffectiveFrom';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EffectiveTo') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EffectiveTo] DATE NULL;
        PRINT '  + Added column: EffectiveTo';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'IsActive') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_PayrollSettings_IsActive DEFAULT 0;
        PRINT '  + Added column: IsActive';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'CreatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_PayrollSettings_CreatedDate DEFAULT GETDATE();
        PRINT '  + Added column: CreatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'CreatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [CreatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: CreatedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'UpdatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [UpdatedDate] DATETIME NULL;
        PRINT '  + Added column: UpdatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'UpdatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_PayrollSettings] ADD [UpdatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: UpdatedBy';
    END
END
GO

-- ============================================================================
-- 2. FOREIGN KEYS & INDEXES
-- ============================================================================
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
    ALTER TABLE [dbo].[GP_PayrollSettings] WITH CHECK
        ADD CONSTRAINT FK_GP_PayrollSettings_OTComp FOREIGN KEY ([OvertimeSalaryComponentID])
        REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);
    PRINT '  + Added foreign key: FK_GP_PayrollSettings_OTComp';
END
GO

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollSettings_UnpaidComp')
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] DROP CONSTRAINT FK_GP_PayrollSettings_UnpaidComp;
END

IF OBJECT_ID(N'[dbo].[GP_SalaryComponents]', N'U') IS NOT NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] WITH CHECK
        ADD CONSTRAINT FK_GP_PayrollSettings_UnpaidComp FOREIGN KEY ([UnpaidLeaveSalaryComponentID])
        REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);
    PRINT '  + Added foreign key: FK_GP_PayrollSettings_UnpaidComp';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_PayrollSettings_Code' AND object_id = OBJECT_ID(N'dbo.GP_PayrollSettings'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_PayrollSettings_Code]
        ON [dbo].[GP_PayrollSettings]([SettingCode]);
    PRINT '  + Created unique index: UQ_GP_PayrollSettings_Code';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_PayrollSettings_Active' AND object_id = OBJECT_ID(N'dbo.GP_PayrollSettings'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_PayrollSettings_Active]
        ON [dbo].[GP_PayrollSettings]([IsActive], [EffectiveFrom], [EffectiveTo]);
    PRINT '  + Created index: IX_GP_PayrollSettings_Active';
END
GO

PRINT '==================================================================';
PRINT 'PayrollSettings_Table_Setup.sql Completed Successfully.';
PRINT '==================================================================';
GO

-- ============================================================================
-- 3. SRI LANKAN EPF / ETF STATUTORY CONFIGURATION COLUMNS
-- ============================================================================
IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EnableEpfEtf') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EnableEpfEtf] BIT NOT NULL CONSTRAINT DF_GP_PayrollSettings_EnableEpfEtf DEFAULT 1;
    PRINT '  + Added column: EnableEpfEtf';
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EmployeeEpfRate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EmployeeEpfRate] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollSettings_EmpEpfRate DEFAULT 8.00;
    PRINT '  + Added column: EmployeeEpfRate';
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EmployerEpfRate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EmployerEpfRate] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollSettings_EmprEpfRate DEFAULT 12.00;
    PRINT '  + Added column: EmployerEpfRate';
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EmployerEtfRate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EmployerEtfRate] DECIMAL(5,2) NOT NULL CONSTRAINT DF_GP_PayrollSettings_EmprEtfRate DEFAULT 3.00;
    PRINT '  + Added column: EmployerEtfRate';
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EmployeeEpfComponentID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EmployeeEpfComponentID] INT NULL;
    PRINT '  + Added column: EmployeeEpfComponentID';
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EmployerEpfComponentID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EmployerEpfComponentID] INT NULL;
    PRINT '  + Added column: EmployerEpfComponentID';
END
GO

IF COL_LENGTH(N'[dbo].[GP_PayrollSettings]', N'EmployerEtfComponentID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_PayrollSettings] ADD [EmployerEtfComponentID] INT NULL;
    PRINT '  + Added column: EmployerEtfComponentID';
END
GO

IF OBJECT_ID(N'[dbo].[GP_SalaryComponents]', N'U') IS NOT NULL
BEGIN
    DECLARE @DefEmpEpfCompID INT = (SELECT TOP 1 [SalaryComponentID] FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'DED-EPF8' AND [IsActive] = 1);
    DECLARE @DefEmprEpfCompID INT = (SELECT TOP 1 [SalaryComponentID] FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'CONT-EPF12' AND [IsActive] = 1);
    DECLARE @DefEmprEtfCompID INT = (SELECT TOP 1 [SalaryComponentID] FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'CONT-ETF3' AND [IsActive] = 1);

    IF @DefEmpEpfCompID IS NOT NULL
        UPDATE [dbo].[GP_PayrollSettings] SET [EmployeeEpfComponentID] = @DefEmpEpfCompID WHERE [EmployeeEpfComponentID] IS NULL;

    IF @DefEmprEpfCompID IS NOT NULL
        UPDATE [dbo].[GP_PayrollSettings] SET [EmployerEpfComponentID] = @DefEmprEpfCompID WHERE [EmployerEpfComponentID] IS NULL;

    IF @DefEmprEtfCompID IS NOT NULL
        UPDATE [dbo].[GP_PayrollSettings] SET [EmployerEtfComponentID] = @DefEmprEtfCompID WHERE [EmployerEtfComponentID] IS NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollSettings_EmpEpfComp')
        ALTER TABLE [dbo].[GP_PayrollSettings] WITH CHECK ADD CONSTRAINT FK_GP_PayrollSettings_EmpEpfComp FOREIGN KEY ([EmployeeEpfComponentID]) REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollSettings_EmprEpfComp')
        ALTER TABLE [dbo].[GP_PayrollSettings] WITH CHECK ADD CONSTRAINT FK_GP_PayrollSettings_EmprEpfComp FOREIGN KEY ([EmployerEpfComponentID]) REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_PayrollSettings_EmprEtfComp')
        ALTER TABLE [dbo].[GP_PayrollSettings] WITH CHECK ADD CONSTRAINT FK_GP_PayrollSettings_EmprEtfComp FOREIGN KEY ([EmployerEtfComponentID]) REFERENCES [dbo].[GP_SalaryComponents]([SalaryComponentID]);
END
GO

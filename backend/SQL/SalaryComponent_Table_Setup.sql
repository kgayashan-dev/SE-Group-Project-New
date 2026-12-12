-- ============================================================================
-- Script Name: SalaryComponent_Table_Setup.sql
-- Description: Creates and reconciles dbo.GP_SalaryComponents table, indexes,
--               and registers AccessID 7004 in dbo.GP_AccessList.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Management (AccessID: 7004)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying SalaryComponent_Table_Setup.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. TABLE: dbo.GP_SalaryComponents
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_SalaryComponents]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_SalaryComponents] (
        [SalaryComponentID]   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_SalaryComponents PRIMARY KEY,
        [ComponentCode]       NVARCHAR(50)      NOT NULL,
        [ComponentName]       NVARCHAR(150)     NOT NULL,
        [ComponentType]       NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_SalaryComponents_ComponentType DEFAULT 'EARNING',
        [CalculationType]     NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_SalaryComponents_CalculationType DEFAULT 'FIXED',
        [DefaultAmount]       DECIMAL(18,2)     NOT NULL CONSTRAINT DF_GP_SalaryComponents_DefaultAmount DEFAULT 0.00,
        [DefaultPercentage]   DECIMAL(18,4)     NOT NULL CONSTRAINT DF_GP_SalaryComponents_DefaultPercentage DEFAULT 0.0000,
        [PercentageBase]      NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_SalaryComponents_PercentageBase DEFAULT 'NONE',
        [IsTaxable]           BIT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsTaxable DEFAULT 0,
        [IsPensionable]       BIT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsPensionable DEFAULT 0,
        [IsRecurring]         BIT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsRecurring DEFAULT 1,
        [AffectsGrossSalary]  BIT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_AffectsGrossSalary DEFAULT 1,
        [AffectsNetSalary]    BIT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_AffectsNetSalary DEFAULT 1,
        [CalculationOrder]    INT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_CalculationOrder DEFAULT 1,
        [EffectiveFrom]       DATE              NOT NULL CONSTRAINT DF_GP_SalaryComponents_EffectiveFrom DEFAULT '2020-01-01',
        [EffectiveTo]         DATE              NULL,
        [IsActive]            BIT               NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsActive DEFAULT 1,
        [Description]         NVARCHAR(500)     NULL,
        [CreatedDate]         DATETIME          NOT NULL CONSTRAINT DF_GP_SalaryComponents_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]           NVARCHAR(100)     NULL,
        [UpdatedDate]         DATETIME          NULL,
        [UpdatedBy]           NVARCHAR(100)     NULL
    );
    PRINT '  + Created table: dbo.GP_SalaryComponents';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_SalaryComponents exists. Reconciling columns...';

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'ComponentCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [ComponentCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: ComponentCode';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'ComponentName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [ComponentName] NVARCHAR(150) NULL;
        PRINT '  + Added column: ComponentName';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'ComponentType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [ComponentType] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_SalaryComponents_ComponentType DEFAULT 'EARNING';
        PRINT '  + Added column: ComponentType';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'CalculationType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [CalculationType] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_SalaryComponents_CalculationType DEFAULT 'FIXED';
        PRINT '  + Added column: CalculationType';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'DefaultAmount') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [DefaultAmount] DECIMAL(18,2) NOT NULL CONSTRAINT DF_GP_SalaryComponents_DefaultAmount DEFAULT 0.00;
        PRINT '  + Added column: DefaultAmount';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'DefaultPercentage') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [DefaultPercentage] DECIMAL(18,4) NOT NULL CONSTRAINT DF_GP_SalaryComponents_DefaultPercentage DEFAULT 0.0000;
        PRINT '  + Added column: DefaultPercentage';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'PercentageBase') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [PercentageBase] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_SalaryComponents_PercentageBase DEFAULT 'NONE';
        PRINT '  + Added column: PercentageBase';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsTaxable') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsTaxable] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsTaxable DEFAULT 0;
        PRINT '  + Added column: IsTaxable';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsPensionable') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsPensionable] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsPensionable DEFAULT 0;
        PRINT '  + Added column: IsPensionable';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsRecurring') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsRecurring] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsRecurring DEFAULT 1;
        PRINT '  + Added column: IsRecurring';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'AffectsGrossSalary') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [AffectsGrossSalary] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_AffectsGrossSalary DEFAULT 1;
        PRINT '  + Added column: AffectsGrossSalary';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'AffectsNetSalary') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [AffectsNetSalary] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_AffectsNetSalary DEFAULT 1;
        PRINT '  + Added column: AffectsNetSalary';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'CalculationOrder') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [CalculationOrder] INT NOT NULL CONSTRAINT DF_GP_SalaryComponents_CalculationOrder DEFAULT 1;
        PRINT '  + Added column: CalculationOrder';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'EffectiveFrom') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [EffectiveFrom] DATE NOT NULL CONSTRAINT DF_GP_SalaryComponents_EffectiveFrom DEFAULT '2020-01-01';
        PRINT '  + Added column: EffectiveFrom';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'EffectiveTo') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [EffectiveTo] DATE NULL;
        PRINT '  + Added column: EffectiveTo';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsActive') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsActive DEFAULT 1;
        PRINT '  + Added column: IsActive';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'Description') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [Description] NVARCHAR(500) NULL;
        PRINT '  + Added column: Description';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'CreatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_SalaryComponents_CreatedDate DEFAULT GETDATE();
        PRINT '  + Added column: CreatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'CreatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [CreatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: CreatedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'UpdatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [UpdatedDate] DATETIME NULL;
        PRINT '  + Added column: UpdatedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'UpdatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SalaryComponents] ADD [UpdatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column: UpdatedBy';
    END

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

-- ============================================================================
-- 2. INDEXES
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_SalaryComponents_Code' AND object_id = OBJECT_ID(N'dbo.GP_SalaryComponents'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_SalaryComponents_Code]
        ON [dbo].[GP_SalaryComponents]([ComponentCode]);
    PRINT '  + Created unique index: UQ_GP_SalaryComponents_Code';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_SalaryComponents_Type' AND object_id = OBJECT_ID(N'dbo.GP_SalaryComponents'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_SalaryComponents_Type]
        ON [dbo].[GP_SalaryComponents]([ComponentType], [IsActive]);
    PRINT '  + Created index: IX_GP_SalaryComponents_Type';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_SalaryComponents_Order' AND object_id = OBJECT_ID(N'dbo.GP_SalaryComponents'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_SalaryComponents_Order]
        ON [dbo].[GP_SalaryComponents]([CalculationOrder], [IsActive]);
    PRINT '  + Created index: IX_GP_SalaryComponents_Order';
END
GO

-- ============================================================================
-- 3. REGISTER ACCESSID 7004 IN dbo.GP_AccessList
-- ============================================================================
IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 7004)
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [ModuleID]      = 7,
        [ModuleName]    = N'Payroll',
        [FunctionName]  = N'Salary Component Management',
        [NavigationURL] = N'/main/payroll/salary-components',
        [MenuID]        = 7,
        [DisplayOrder]  = 2,
        [IsActive]      = 1
    WHERE [AccessID] = 7004;
    PRINT '  = Reconciled AccessID 7004 -> Salary Component Management (/main/payroll/salary-components)';
END
ELSE
BEGIN
    INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (7004, 7, N'Payroll', N'Salary Component Management', N'/main/payroll/salary-components', 7, 2, 1);
    PRINT '  + Registered AccessID 7004 -> Salary Component Management (/main/payroll/salary-components)';
END
GO

-- ============================================================================
-- 4. SEED ROLE PERMISSION NON-DESTRUCTIVELY (PRESERVING EXPLICIT DENIALS)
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
        WHERE [RoleID] = @AdminRoleID AND [AccessID] = 7004
    )
    BEGIN
        INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@AdminRoleID, 7004, 1, 'System', GETDATE());
        PRINT '  + Granted AccessID 7004 to Administrator RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10));
    END
    ELSE
    BEGIN
        PRINT '  = RoleWiseMenuAccess for Administrator and AccessID 7004 already exists (preserved).';
    END
END
GO

PRINT '==================================================================';
PRINT 'SalaryComponent_Table_Setup.sql execution completed.';
PRINT '==================================================================';
GO

-- ============================================================================
-- 5. SRI LANKAN EPF / ETF ELIGIBILITY COLUMNS & STATUTORY COMPONENT SEED
-- ============================================================================
IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsEpfEligible') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsEpfEligible] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsEpfEligible DEFAULT 0;
    EXEC(N'
        UPDATE [dbo].[GP_SalaryComponents]
        SET [IsEpfEligible] = CASE
            WHEN [ComponentType] = ''EARNING'' AND [IsPensionable] = 1
                 AND UPPER([ComponentCode]) NOT LIKE ''%OT%''
                 AND UPPER([ComponentName]) NOT LIKE ''%OVERTIME%''
                 AND UPPER([ComponentName]) NOT LIKE ''%TRAVELLING%''
                 AND UPPER([ComponentName]) NOT LIKE ''%REIMBURSE%''
                 AND UPPER([ComponentName]) NOT LIKE ''%BONUS%''
            THEN 1 ELSE 0 END;
    ');
    PRINT '  + Added and initialized column: IsEpfEligible';
END
GO

IF COL_LENGTH(N'[dbo].[GP_SalaryComponents]', N'IsEtfEligible') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_SalaryComponents] ADD [IsEtfEligible] BIT NOT NULL CONSTRAINT DF_GP_SalaryComponents_IsEtfEligible DEFAULT 0;
    EXEC(N'
        UPDATE [dbo].[GP_SalaryComponents]
        SET [IsEtfEligible] = CASE
            WHEN [ComponentType] = ''EARNING'' AND [IsPensionable] = 1
                 AND UPPER([ComponentCode]) NOT LIKE ''%OT%''
                 AND UPPER([ComponentName]) NOT LIKE ''%OVERTIME%''
                 AND UPPER([ComponentName]) NOT LIKE ''%TRAVELLING%''
                 AND UPPER([ComponentName]) NOT LIKE ''%REIMBURSE%''
                 AND UPPER([ComponentName]) NOT LIKE ''%BONUS%''
            THEN 1 ELSE 0 END;
    ');
    PRINT '  + Added and initialized column: IsEtfEligible';
END
GO

-- Seed standard Sri Lankan EPF / ETF statutory components if absent
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'DED-EPF8')
BEGIN
    INSERT INTO [dbo].[GP_SalaryComponents] (
        [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
        [DefaultAmount], [DefaultPercentage], [PercentageBase],
        [IsTaxable], [IsPensionable], [IsEpfEligible], [IsEtfEligible],
        [IsRecurring], [AffectsGrossSalary], [AffectsNetSalary],
        [CalculationOrder], [EffectiveFrom], [IsActive], [Description], [CreatedBy]
    ) VALUES (
        N'DED-EPF8', N'Employee EPF (8%)', N'DEDUCTION', N'PERCENTAGE',
        0.00, 8.0000, N'PENSIONABLE_EARNINGS',
        0, 0, 0, 0,
        1, 0, 1,
        900, '2020-01-01', 1,
        N'Statutory Sri Lankan Employee Provident Fund contribution (8% of EPF-qualifying earnings, deducted from net pay).',
        N'System'
    );
    PRINT '  + Seeded statutory component: DED-EPF8';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'CONT-EPF12')
BEGIN
    INSERT INTO [dbo].[GP_SalaryComponents] (
        [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
        [DefaultAmount], [DefaultPercentage], [PercentageBase],
        [IsTaxable], [IsPensionable], [IsEpfEligible], [IsEtfEligible],
        [IsRecurring], [AffectsGrossSalary], [AffectsNetSalary],
        [CalculationOrder], [EffectiveFrom], [IsActive], [Description], [CreatedBy]
    ) VALUES (
        N'CONT-EPF12', N'Employer EPF (12%)', N'EMPLOYER_CONTRIBUTION', N'PERCENTAGE',
        0.00, 12.0000, N'PENSIONABLE_EARNINGS',
        0, 0, 0, 0,
        1, 0, 0,
        901, '2020-01-01', 1,
        N'Statutory Sri Lankan Employer Provident Fund contribution (12% of EPF-qualifying earnings, employer cost only).',
        N'System'
    );
    PRINT '  + Seeded statutory component: CONT-EPF12';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'CONT-ETF3')
BEGIN
    INSERT INTO [dbo].[GP_SalaryComponents] (
        [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
        [DefaultAmount], [DefaultPercentage], [PercentageBase],
        [IsTaxable], [IsPensionable], [IsEpfEligible], [IsEtfEligible],
        [IsRecurring], [AffectsGrossSalary], [AffectsNetSalary],
        [CalculationOrder], [EffectiveFrom], [IsActive], [Description], [CreatedBy]
    ) VALUES (
        N'CONT-ETF3', N'Employer ETF (3%)', N'EMPLOYER_CONTRIBUTION', N'PERCENTAGE',
        0.00, 3.0000, N'PENSIONABLE_EARNINGS',
        0, 0, 0, 0,
        1, 0, 0,
        902, '2020-01-01', 1,
        N'Statutory Sri Lankan Employees Trust Fund contribution (3% of ETF-qualifying earnings, employer cost only).',
        N'System'
    );
    PRINT '  + Seeded statutory component: CONT-ETF3';
END
GO

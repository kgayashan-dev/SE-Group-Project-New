-- ============================================================================
-- Script Name: SalaryComponent_StoredProcedures.sql
-- Description: Authoritative stored procedures for Salary Component Management:
--   1. dbo.InsertOrUpdateSalaryComponent
--   2. dbo.GetSalaryComponentList
--   3. dbo.GetSalaryComponentById
--   4. dbo.SetSalaryComponentActiveStatus
--   5. dbo.GetActiveSalaryComponentLookup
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
PRINT 'Deploying SalaryComponent_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.InsertOrUpdateSalaryComponent
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateSalaryComponent]
    @SalaryComponentID    INT              = NULL,
    @Action               CHAR(1)          = 'I',     -- 'I' = Insert, 'U' = Update
    @ComponentCode        NVARCHAR(50),
    @ComponentName        NVARCHAR(150),
    @ComponentType        NVARCHAR(50),
    @CalculationType      NVARCHAR(50),
    @DefaultAmount        DECIMAL(18,2)    = 0.00,
    @DefaultPercentage    DECIMAL(18,4)    = 0.0000,
    @PercentageBase       NVARCHAR(50)     = 'NONE',
    @IsTaxable            BIT              = 0,
    @IsPensionable        BIT              = 0,
    @IsEpfEligible        BIT              = 0,
    @IsEtfEligible        BIT              = 0,
    @IsRecurring          BIT              = 1,
    @AffectsGrossSalary   BIT              = 1,
    @AffectsNetSalary     BIT              = 1,
    @CalculationOrder     INT              = 1,
    @EffectiveFrom        DATE             = NULL,
    @EffectiveTo          DATE             = NULL,
    @IsActive             BIT              = 1,
    @Description          NVARCHAR(500)    = NULL,
    @BSPUserID            NVARCHAR(100)    = NULL,
    @IPAddress            VARCHAR(50)      = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @ComponentCode = LTRIM(RTRIM(ISNULL(@ComponentCode, '')));
    SET @ComponentName = LTRIM(RTRIM(ISNULL(@ComponentName, '')));
    SET @ComponentType = UPPER(LTRIM(RTRIM(ISNULL(@ComponentType, ''))));
    SET @CalculationType = UPPER(LTRIM(RTRIM(ISNULL(@CalculationType, ''))));
    SET @PercentageBase = UPPER(LTRIM(RTRIM(ISNULL(@PercentageBase, 'NONE'))));
    SET @EffectiveFrom = ISNULL(@EffectiveFrom, CAST(GETDATE() AS DATE));

    -- Basic Validations
    IF @Action NOT IN ('I', 'U')
        THROW 58114, 'Invalid Action specified. Must be ''I'' (Insert) or ''U'' (Update).', 1;

    IF @ComponentCode = ''
        THROW 58101, 'ComponentCode is required.', 1;

    IF @ComponentName = ''
        THROW 58102, 'ComponentName is required.', 1;

    IF @ComponentType NOT IN ('EARNING', 'DEDUCTION', 'EMPLOYER_CONTRIBUTION', 'INFORMATIONAL')
        THROW 58103, 'Invalid ComponentType. Must be EARNING, DEDUCTION, EMPLOYER_CONTRIBUTION, or INFORMATIONAL.', 1;

    IF @CalculationType NOT IN ('FIXED', 'PERCENTAGE', 'FORMULA', 'SYSTEM_CALCULATED')
        THROW 58104, 'Invalid CalculationType. Must be FIXED, PERCENTAGE, FORMULA, or SYSTEM_CALCULATED.', 1;

    IF @PercentageBase NOT IN ('BASIC_SALARY', 'GROSS_EARNINGS', 'PENSIONABLE_EARNINGS', 'TAXABLE_EARNINGS', 'NONE')
        THROW 58105, 'Invalid PercentageBase. Must be BASIC_SALARY, GROSS_EARNINGS, PENSIONABLE_EARNINGS, TAXABLE_EARNINGS, or NONE.', 1;

    IF @CalculationOrder IS NULL OR @CalculationOrder <= 0
        THROW 58106, 'CalculationOrder must be a positive integer greater than 0.', 1;

    IF @EffectiveTo IS NOT NULL AND @EffectiveTo < @EffectiveFrom
        THROW 58107, 'EffectiveTo cannot be earlier than EffectiveFrom.', 1;

    -- Type-specific calculation validations
    IF @CalculationType = 'FIXED'
    BEGIN
        IF @DefaultAmount < 0
            THROW 58109, 'Fixed components require a valid non-negative DefaultAmount.', 1;
        SET @DefaultPercentage = 0.0000;
        SET @PercentageBase = 'NONE';
    END
    ELSE IF @CalculationType = 'PERCENTAGE'
    BEGIN
        IF @DefaultPercentage < 0 OR @DefaultPercentage > 100
            THROW 58110, 'Percentage components require DefaultPercentage between 0 and 100.', 1;
        IF @PercentageBase = 'NONE'
            THROW 58110, 'Percentage components require a valid PercentageBase (cannot be NONE).', 1;
    END

    -- Net and Gross salary impact rules
    IF @ComponentType <> 'EARNING'
    BEGIN
        SET @IsEpfEligible = 0;
        SET @IsEtfEligible = 0;
    END

    IF @ComponentType = 'EMPLOYER_CONTRIBUTION'
    BEGIN
        SET @AffectsNetSalary = 0; -- Employer contributions must never reduce employee net salary
    END
    ELSE IF @ComponentType = 'INFORMATIONAL'
    BEGIN
        SET @AffectsGrossSalary = 0;
        SET @AffectsNetSalary = 0;
    END

    -- Duplicate Code Check
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_SalaryComponents]
        WHERE LOWER([ComponentCode]) = LOWER(@ComponentCode)
          AND (@Action = 'I' OR [SalaryComponentID] <> @SalaryComponentID)
    )
    BEGIN
        THROW 58108, 'Salary component with this ComponentCode already exists.', 1;
    END

    -- Update validations
    IF @Action = 'U'
    BEGIN
        IF @SalaryComponentID IS NULL OR @SalaryComponentID <= 0
            THROW 58113, 'Valid SalaryComponentID is required for update.', 1;

        DECLARE @ExistingType NVARCHAR(50);
        DECLARE @ExistingCalcType NVARCHAR(50);

        SELECT @ExistingType = [ComponentType],
               @ExistingCalcType = [CalculationType]
        FROM [dbo].[GP_SalaryComponents]
        WHERE [SalaryComponentID] = @SalaryComponentID;

        IF @ExistingType IS NULL
            THROW 58113, 'Salary component not found.', 1;

        -- Check if component is in financial use
        DECLARE @HasFinancialUsage BIT = 0;
        IF OBJECT_ID(N'[dbo].[GP_EmployeeSalaryComponents]', N'U') IS NOT NULL
        BEGIN
            IF EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeSalaryComponents] WHERE [SalaryComponentID] = @SalaryComponentID)
                SET @HasFinancialUsage = 1;
        END

        IF @HasFinancialUsage = 1 AND (@ExistingType <> @ComponentType OR @ExistingCalcType <> @CalculationType)
        BEGIN
            THROW 58115, 'Component type and calculation type cannot be modified once the component has financial usage.', 1;
        END
    END

    BEGIN TRY
        DECLARE @ResultID INT;
        DECLARE @AuditAction NVARCHAR(100);
        DECLARE @AuditNarration NVARCHAR(500);

        IF @Action = 'I'
        BEGIN
            INSERT INTO [dbo].[GP_SalaryComponents] (
                [ComponentCode],
                [ComponentName],
                [ComponentType],
                [CalculationType],
                [DefaultAmount],
                [DefaultPercentage],
                [PercentageBase],
                [IsTaxable],
                [IsPensionable],
                [IsEpfEligible],
                [IsEtfEligible],
                [IsRecurring],
                [AffectsGrossSalary],
                [AffectsNetSalary],
                [CalculationOrder],
                [EffectiveFrom],
                [EffectiveTo],
                [IsActive],
                [Description],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @ComponentCode,
                @ComponentName,
                @ComponentType,
                @CalculationType,
                @DefaultAmount,
                @DefaultPercentage,
                @PercentageBase,
                @IsTaxable,
                @IsPensionable,
                @IsEpfEligible,
                @IsEtfEligible,
                @IsRecurring,
                @AffectsGrossSalary,
                @AffectsNetSalary,
                @CalculationOrder,
                @EffectiveFrom,
                @EffectiveTo,
                @IsActive,
                @Description,
                GETDATE(),
                @BSPUserID
            );

            SET @ResultID = SCOPE_IDENTITY();
            SET @AuditAction = 'INSERT';
            SET @AuditNarration = 'Created salary component: ' + @ComponentCode + ' (' + @ComponentName + ') of type ' + @ComponentType + '.';
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_SalaryComponents]
            SET [ComponentCode]      = @ComponentCode,
                [ComponentName]      = @ComponentName,
                [ComponentType]      = @ComponentType,
                [CalculationType]    = @CalculationType,
                [DefaultAmount]      = @DefaultAmount,
                [DefaultPercentage]  = @DefaultPercentage,
                [PercentageBase]     = @PercentageBase,
                [IsTaxable]          = @IsTaxable,
                [IsPensionable]      = @IsPensionable,
                [IsEpfEligible]      = @IsEpfEligible,
                [IsEtfEligible]      = @IsEtfEligible,
                [IsRecurring]        = @IsRecurring,
                [AffectsGrossSalary] = @AffectsGrossSalary,
                [AffectsNetSalary]   = @AffectsNetSalary,
                [CalculationOrder]   = @CalculationOrder,
                [EffectiveFrom]      = @EffectiveFrom,
                [EffectiveTo]        = @EffectiveTo,
                [IsActive]           = @IsActive,
                [Description]        = @Description,
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
            WHERE [SalaryComponentID] = @SalaryComponentID;

            SET @ResultID = @SalaryComponentID;
            SET @AuditAction = 'UPDATE';
            SET @AuditNarration = 'Updated salary component: ' + @ComponentCode + ' (ID: ' + CAST(@SalaryComponentID AS VARCHAR) + ').';
        END

        -- Audit trail logging
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @RecordIDStr NVARCHAR(100) = CAST(@ResultID AS NVARCHAR(100));
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_SalaryComponents',
                @RecordId   = @RecordIDStr,
                @ActionType = @AuditAction,
                @Module     = N'Payroll',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        EXEC [dbo].[GetSalaryComponentById] @SalaryComponentID = @ResultID;
    END TRY
    BEGIN CATCH
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.InsertOrUpdateSalaryComponent';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetSalaryComponentList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetSalaryComponentList]
    @SearchText       NVARCHAR(100) = NULL,
    @ComponentType    NVARCHAR(50)  = NULL,
    @CalculationType  NVARCHAR(50)  = NULL,
    @IsActive         VARCHAR(10)   = 'ALL',   -- 'ALL', 'ACTIVE', 'INACTIVE'
    @IncludeExpired   BIT           = 1
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = LTRIM(RTRIM(ISNULL(@SearchText, '')));
    SET @ComponentType = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@ComponentType, '')))), '');
    SET @CalculationType = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@CalculationType, '')))), '');
    SET @IsActive = UPPER(LTRIM(RTRIM(ISNULL(@IsActive, 'ALL'))));

    SELECT 
        c.[SalaryComponentID],
        c.[ComponentCode],
        c.[ComponentName],
        c.[ComponentType],
        c.[CalculationType],
        c.[DefaultAmount],
        c.[DefaultPercentage],
        c.[PercentageBase],
        c.[IsTaxable],
        c.[IsPensionable],
        c.[IsEpfEligible],
        c.[IsEtfEligible],
        c.[IsRecurring],
        c.[AffectsGrossSalary],
        c.[AffectsNetSalary],
        c.[CalculationOrder],
        c.[EffectiveFrom],
        c.[EffectiveTo],
        c.[IsActive],
        c.[Description],
        c.[CreatedDate],
        c.[CreatedBy],
        c.[UpdatedDate],
        c.[UpdatedBy],
        -- Count of active employee assignments
        ISNULL((
            SELECT COUNT(DISTINCT esc.[SalaryHistoryID])
            FROM [dbo].[GP_EmployeeSalaryComponents] esc
            WHERE esc.[SalaryComponentID] = c.[SalaryComponentID]
              AND esc.[IsActive] = 1
        ), 0) AS [ActiveAssignmentCount]
    FROM [dbo].[GP_SalaryComponents] c
    WHERE (@SearchText = '' 
           OR c.[ComponentCode] LIKE '%' + @SearchText + '%' 
           OR c.[ComponentName] LIKE '%' + @SearchText + '%'
           OR c.[Description] LIKE '%' + @SearchText + '%')
      AND (@ComponentType IS NULL OR c.[ComponentType] = @ComponentType)
      AND (@CalculationType IS NULL OR c.[CalculationType] = @CalculationType)
      AND (
          @IsActive = 'ALL' 
          OR (@IsActive = 'ACTIVE' AND c.[IsActive] = 1)
          OR (@IsActive = 'INACTIVE' AND c.[IsActive] = 0)
      )
      AND (
          @IncludeExpired = 1
          OR (
              (c.[EffectiveTo] IS NULL OR c.[EffectiveTo] >= CAST(GETDATE() AS DATE))
              AND (c.[EffectiveFrom] IS NULL OR c.[EffectiveFrom] <= CAST(GETDATE() AS DATE))
          )
      )
    ORDER BY 
        c.[CalculationOrder] ASC,
        c.[ComponentName] ASC;
END
GO
PRINT '  + Created procedure dbo.GetSalaryComponentList';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetSalaryComponentById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetSalaryComponentById]
    @SalaryComponentID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @SalaryComponentID IS NULL OR @SalaryComponentID <= 0
        THROW 58113, 'Valid SalaryComponentID is required.', 1;

    SELECT 
        c.[SalaryComponentID],
        c.[ComponentCode],
        c.[ComponentName],
        c.[ComponentType],
        c.[CalculationType],
        c.[DefaultAmount],
        c.[DefaultPercentage],
        c.[PercentageBase],
        c.[IsTaxable],
        c.[IsPensionable],
        c.[IsEpfEligible],
        c.[IsEtfEligible],
        c.[IsRecurring],
        c.[AffectsGrossSalary],
        c.[AffectsNetSalary],
        c.[CalculationOrder],
        c.[EffectiveFrom],
        c.[EffectiveTo],
        c.[IsActive],
        c.[Description],
        c.[CreatedDate],
        c.[CreatedBy],
        c.[UpdatedDate],
        c.[UpdatedBy],
        ISNULL((
            SELECT COUNT(DISTINCT esc.[SalaryHistoryID])
            FROM [dbo].[GP_EmployeeSalaryComponents] esc
            WHERE esc.[SalaryComponentID] = c.[SalaryComponentID]
              AND esc.[IsActive] = 1
        ), 0) AS [ActiveAssignmentCount]
    FROM [dbo].[GP_SalaryComponents] c
    WHERE c.[SalaryComponentID] = @SalaryComponentID;

    IF @@ROWCOUNT = 0
        THROW 58113, 'Salary component not found.', 1;
END
GO
PRINT '  + Created procedure dbo.GetSalaryComponentById';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.SetSalaryComponentActiveStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SetSalaryComponentActiveStatus]
    @SalaryComponentID INT,
    @IsActive          BIT,
    @BSPUserID         NVARCHAR(100) = NULL,
    @IPAddress         VARCHAR(50)   = NULL,
    @Remarks           NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @SalaryComponentID IS NULL OR @SalaryComponentID <= 0
        THROW 58113, 'Valid SalaryComponentID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [SalaryComponentID] = @SalaryComponentID)
        THROW 58113, 'Salary component not found.', 1;

    -- Deactivation guard: Check if component is assigned to any CURRENT active employee configuration
    IF @IsActive = 0 AND OBJECT_ID(N'[dbo].[GP_EmployeeSalaryComponents]', N'U') IS NOT NULL
    BEGIN
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_EmployeeSalaryComponents] esc
            INNER JOIN [dbo].[GP_EmployeeSalaryHistory] esh ON esc.[SalaryHistoryID] = esh.[SalaryHistoryID]
            WHERE esc.[SalaryComponentID] = @SalaryComponentID
              AND esc.[IsActive] = 1
              AND esh.[IsCurrent] = 1
              AND esh.[IsActive] = 1
        )
        BEGIN
            THROW 58116, 'Cannot deactivate salary component that is actively assigned to current employee salary configurations.', 1;
        END
    END

    BEGIN TRY
        UPDATE [dbo].[GP_SalaryComponents]
        SET [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [SalaryComponentID] = @SalaryComponentID;

        -- Audit trail
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @ActionType NVARCHAR(50) = CASE WHEN @IsActive = 1 THEN 'ACTIVATE' ELSE 'DEACTIVATE' END;
            DECLARE @Narration NVARCHAR(500) = @ActionType + ' salary component ID: ' + CAST(@SalaryComponentID AS VARCHAR) + '. ' + ISNULL(@Remarks, '');
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_SalaryComponents',
                @RecordId   = @SalaryComponentID,
                @ActionType = @ActionType,
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        EXEC [dbo].[GetSalaryComponentById] @SalaryComponentID = @SalaryComponentID;
    END TRY
    BEGIN CATCH
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.SetSalaryComponentActiveStatus';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.GetActiveSalaryComponentLookup
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveSalaryComponentLookup]
    @ComponentType NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @ComponentType = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@ComponentType, '')))), '');

    SELECT 
        c.[SalaryComponentID],
        c.[ComponentCode],
        c.[ComponentName],
        c.[ComponentType],
        c.[CalculationType],
        c.[DefaultAmount],
        c.[DefaultPercentage],
        c.[PercentageBase],
        c.[IsTaxable],
        c.[IsPensionable],
        c.[IsEpfEligible],
        c.[IsEtfEligible],
        c.[IsRecurring],
        c.[AffectsGrossSalary],
        c.[AffectsNetSalary],
        c.[CalculationOrder],
        c.[EffectiveFrom],
        c.[EffectiveTo]
    FROM [dbo].[GP_SalaryComponents] c
    WHERE c.[IsActive] = 1
      AND (@ComponentType IS NULL OR c.[ComponentType] = @ComponentType)
      AND (c.[EffectiveFrom] IS NULL OR c.[EffectiveFrom] <= CAST(GETDATE() AS DATE))
      AND (c.[EffectiveTo] IS NULL OR c.[EffectiveTo] >= CAST(GETDATE() AS DATE))
    ORDER BY 
        c.[CalculationOrder] ASC,
        c.[ComponentName] ASC;
END
GO
PRINT '  + Created procedure dbo.GetActiveSalaryComponentLookup';
GO

PRINT '==================================================================';
PRINT 'SalaryComponent_StoredProcedures.sql execution completed.';
PRINT '==================================================================';
GO

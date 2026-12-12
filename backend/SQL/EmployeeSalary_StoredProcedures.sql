-- ============================================================================
-- Script Name: EmployeeSalary_StoredProcedures.sql
-- Description: Authoritative stored procedures for Employee Salary Configuration:
--   1. dbo.CreateEmployeeSalaryRevision
--   2. dbo.GetEmployeeSalaryConfiguration
--   3. dbo.GetEmployeeSalaryHistory
--   4. dbo.GetEmployeeSalaryComponentAssignments
--   5. dbo.SaveEmployeeSalaryComponentAssignment
--   6. dbo.RemoveEmployeeSalaryComponentAssignment
--   7. dbo.SetEmployeeSalaryRevisionActiveStatus
--   8. dbo.GetEmployeeSalaryPreview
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
PRINT 'Deploying EmployeeSalary_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.CreateEmployeeSalaryRevision
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[CreateEmployeeSalaryRevision]
    @EmployeeID             INT,
    @BasicSalary            DECIMAL(18,2),
    @CurrencyCode           NVARCHAR(10)  = 'LKR',
    @PayFrequency           NVARCHAR(20)  = 'MONTHLY',
    @EffectiveFrom          DATE,
    @EffectiveTo            DATE          = NULL,
    @RevisionReason         NVARCHAR(500) = NULL,
    @InitialComponentsJson  NVARCHAR(MAX) = NULL,
    @BSPUserID              NVARCHAR(100) = NULL,
    @IPAddress              VARCHAR(50)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @CurrencyCode = UPPER(LTRIM(RTRIM(ISNULL(@CurrencyCode, 'LKR'))));
    SET @PayFrequency = UPPER(LTRIM(RTRIM(ISNULL(@PayFrequency, 'MONTHLY'))));
    SET @RevisionReason = LTRIM(RTRIM(@RevisionReason));

    -- Validations
    IF @EmployeeID IS NULL OR @EmployeeID < 0
        THROW 58201, 'Valid EmployeeID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
        THROW 58201, 'Employee does not exist.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID AND [IsActive] = 1)
        THROW 58202, 'Employee is inactive. Salary revisions can only be created for active employees.', 1;

    IF @BasicSalary IS NULL OR @BasicSalary < 0
        THROW 58203, 'BasicSalary must be greater than or equal to zero.', 1;

    IF @EffectiveFrom IS NULL
        THROW 58204, 'EffectiveFrom date is required.', 1;

    IF @EffectiveTo IS NOT NULL AND @EffectiveTo < @EffectiveFrom
        THROW 58205, 'EffectiveTo cannot be earlier than EffectiveFrom.', 1;

    IF @CurrencyCode = ''
        THROW 58216, 'CurrencyCode is required.', 1;

    IF @PayFrequency NOT IN ('MONTHLY', 'WEEKLY', 'BI_WEEKLY')
        THROW 58217, 'PayFrequency must be MONTHLY, WEEKLY, or BI_WEEKLY.', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        -- Row lock existing active revisions for this employee to prevent concurrency races
        DECLARE @PrevRevisionID BIGINT;

        SELECT TOP 1 @PrevRevisionID = [SalaryHistoryID]
        FROM [dbo].[GP_EmployeeSalaryHistory] WITH (UPDLOCK, HOLDLOCK)
        WHERE [EmployeeID] = @EmployeeID
          AND [IsActive] = 1
          AND [IsCurrent] = 1
          AND [EffectiveFrom] < @EffectiveFrom
          AND [EffectiveTo] IS NULL
        ORDER BY [EffectiveFrom] DESC;

        -- Auto-close previous open-ended revision
        IF @PrevRevisionID IS NOT NULL
        BEGIN
            UPDATE [dbo].[GP_EmployeeSalaryHistory]
            SET [EffectiveTo] = DATEADD(DAY, -1, @EffectiveFrom),
                [IsCurrent]   = 0,
                [UpdatedDate] = GETDATE(),
                [UpdatedBy]   = @BSPUserID
            WHERE [SalaryHistoryID] = @PrevRevisionID;
        END

        -- Overlap check against all other active revisions for this employee
        DECLARE @CheckEnd DATE = ISNULL(@EffectiveTo, '9999-12-31');

        IF EXISTS (
            SELECT 1
            FROM [dbo].[GP_EmployeeSalaryHistory]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
              AND [SalaryHistoryID] <> ISNULL(@PrevRevisionID, -1)
              AND [EffectiveFrom] <= @CheckEnd
              AND ISNULL([EffectiveTo], '9999-12-31') >= @EffectiveFrom
        )
        BEGIN
            THROW 58206, 'Overlapping active salary revision found for this employee.', 1;
        END

        -- If creating a revision that is current as of today or future
        DECLARE @IsCurrent BIT = 1;
        IF @EffectiveTo IS NOT NULL AND @EffectiveTo < CAST(GETDATE() AS DATE)
            SET @IsCurrent = 0;

        -- Deactivate IsCurrent flag on other revisions if this new one is current
        IF @IsCurrent = 1
        BEGIN
            UPDATE [dbo].[GP_EmployeeSalaryHistory]
            SET [IsCurrent] = 0,
                [UpdatedDate] = GETDATE(),
                [UpdatedBy] = @BSPUserID
            WHERE [EmployeeID] = @EmployeeID
              AND [IsCurrent] = 1;
        END

        -- Insert new revision header
        INSERT INTO [dbo].[GP_EmployeeSalaryHistory] (
            [EmployeeID],
            [BasicSalary],
            [CurrencyCode],
            [PayFrequency],
            [EffectiveFrom],
            [EffectiveTo],
            [RevisionReason],
            [Remarks],
            [IsCurrent],
            [IsActive],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES (
            @EmployeeID,
            @BasicSalary,
            @CurrencyCode,
            @PayFrequency,
            @EffectiveFrom,
            @EffectiveTo,
            @RevisionReason,
            @RevisionReason,
            @IsCurrent,
            1,
            GETDATE(),
            @BSPUserID
        );

        DECLARE @NewSalaryHistoryID BIGINT = SCOPE_IDENTITY();

        -- Initial component assignments from JSON if supplied
        IF @InitialComponentsJson IS NOT NULL AND ISJSON(@InitialComponentsJson) = 1
        BEGIN
            -- Validate all component IDs exist and are active
            IF EXISTS (
                SELECT 1
                FROM OPENJSON(@InitialComponentsJson) WITH ([SalaryComponentID] INT) j
                LEFT JOIN [dbo].[GP_SalaryComponents] sc ON j.[SalaryComponentID] = sc.[SalaryComponentID]
                WHERE sc.[SalaryComponentID] IS NULL OR sc.[IsActive] = 0
            )
            BEGIN
                THROW 58210, 'One or more initial salary components are invalid or inactive.', 1;
            END

            -- Validate OverrideCalculationType must match base component CalculationType
            IF EXISTS (
                SELECT 1
                FROM OPENJSON(@InitialComponentsJson)
                WITH (
                    [SalaryComponentID]       INT,
                    [OverrideCalculationType] NVARCHAR(50)
                ) j
                INNER JOIN [dbo].[GP_SalaryComponents] sc ON j.[SalaryComponentID] = sc.[SalaryComponentID]
                WHERE NULLIF(UPPER(LTRIM(RTRIM(j.[OverrideCalculationType]))), '') IS NOT NULL
                  AND UPPER(LTRIM(RTRIM(j.[OverrideCalculationType]))) <> sc.[CalculationType]
            )
            BEGIN
                THROW 58220, 'Override calculation type must match the component base calculation type.', 1;
            END

            -- Validate OverridePercentageBase cannot be NONE for percentage calculation
            IF EXISTS (
                SELECT 1
                FROM OPENJSON(@InitialComponentsJson)
                WITH (
                    [SalaryComponentID]       INT,
                    [OverrideCalculationType] NVARCHAR(50),
                    [OverridePercentage]      DECIMAL(18,4),
                    [OverridePercentageBase]  NVARCHAR(50)
                ) j
                INNER JOIN [dbo].[GP_SalaryComponents] sc ON j.[SalaryComponentID] = sc.[SalaryComponentID]
                WHERE (
                    UPPER(LTRIM(RTRIM(ISNULL(j.[OverrideCalculationType], sc.[CalculationType])))) = 'PERCENTAGE'
                    OR j.[OverridePercentage] > 0
                )
                AND (
                    UPPER(LTRIM(RTRIM(ISNULL(j.[OverridePercentageBase], sc.[PercentageBase])))) = 'NONE'
                    OR ISNULL(j.[OverridePercentageBase], sc.[PercentageBase]) IS NULL
                )
            )
            BEGIN
                THROW 58221, 'Override percentage calculation requires a valid percentage base (cannot be NONE).', 1;
            END

            -- Validate amounts and percentages
            IF EXISTS (
                SELECT 1
                FROM OPENJSON(@InitialComponentsJson)
                WITH (
                    [OverrideAmount] DECIMAL(18,2)
                ) j
                WHERE j.[OverrideAmount] IS NOT NULL AND j.[OverrideAmount] < 0
            )
            BEGIN
                THROW 58213, 'OverrideAmount cannot be negative.', 1;
            END

            IF EXISTS (
                SELECT 1
                FROM OPENJSON(@InitialComponentsJson)
                WITH (
                    [OverridePercentage] DECIMAL(18,4)
                ) j
                WHERE j.[OverridePercentage] IS NOT NULL AND (j.[OverridePercentage] < 0 OR j.[OverridePercentage] > 100)
            )
            BEGIN
                THROW 58214, 'OverridePercentage must be between 0 and 100.', 1;
            END

            INSERT INTO [dbo].[GP_EmployeeSalaryComponents] (
                [SalaryHistoryID],
                [SalaryComponentID],
                [OverrideCalculationType],
                [OverrideAmount],
                [OverridePercentage],
                [OverridePercentageBase],
                [EffectiveFrom],
                [EffectiveTo],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            SELECT
                @NewSalaryHistoryID,
                j.[SalaryComponentID],
                NULLIF(UPPER(LTRIM(RTRIM(j.[OverrideCalculationType]))), ''),
                j.[OverrideAmount],
                j.[OverridePercentage],
                NULLIF(UPPER(LTRIM(RTRIM(j.[OverridePercentageBase]))), ''),
                @EffectiveFrom,
                @EffectiveTo,
                1,
                GETDATE(),
                @BSPUserID
            FROM OPENJSON(@InitialComponentsJson)
            WITH (
                [SalaryComponentID]       INT,
                [OverrideCalculationType] NVARCHAR(50),
                [OverrideAmount]          DECIMAL(18,2),
                [OverridePercentage]      DECIMAL(18,4),
                [OverridePercentageBase]  NVARCHAR(50)
            ) j
            INNER JOIN [dbo].[GP_SalaryComponents] sc ON j.[SalaryComponentID] = sc.[SalaryComponentID]
            WHERE sc.[IsActive] = 1;
        END

        -- Audit trail logging
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @Narration NVARCHAR(500) = 'Created salary revision (ID: ' + CAST(@NewSalaryHistoryID AS VARCHAR) + ') for Employee ID ' + CAST(@EmployeeID AS VARCHAR) + ' with Basic Salary: ' + CAST(@BasicSalary AS VARCHAR) + ' ' + @CurrencyCode + '.';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeSalaryHistory',
                @RecordId   = @NewSalaryHistoryID,
                @ActionType = N'INSERT',
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        EXEC [dbo].[GetEmployeeSalaryConfiguration]
            @EmployeeID = @EmployeeID,
            @SalaryHistoryID = @NewSalaryHistoryID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.CreateEmployeeSalaryRevision';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetEmployeeSalaryConfiguration
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeSalaryConfiguration]
    @EmployeeID      INT,
    @SalaryHistoryID BIGINT = NULL,
    @AsOfDate        DATE   = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID < 0
        THROW 58201, 'Valid EmployeeID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
        THROW 58201, 'Employee does not exist.', 1;

    DECLARE @TargetSalaryHistoryID BIGINT = @SalaryHistoryID;
    SET @AsOfDate = ISNULL(@AsOfDate, CAST(GETDATE() AS DATE));

    IF @TargetSalaryHistoryID IS NULL OR @TargetSalaryHistoryID <= 0
    BEGIN

        -- Locate effective revision as of date, or fallback to current active revision
        SELECT TOP 1 @TargetSalaryHistoryID = [SalaryHistoryID]
        FROM [dbo].[GP_EmployeeSalaryHistory]
        WHERE [EmployeeID] = @EmployeeID
          AND [IsActive] = 1
          AND [EffectiveFrom] <= @AsOfDate
          AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @AsOfDate)
        ORDER BY [EffectiveFrom] DESC, [SalaryHistoryID] DESC;

        -- If no exact date match, pick current active revision
        IF @TargetSalaryHistoryID IS NULL
        BEGIN
            SELECT TOP 1 @TargetSalaryHistoryID = [SalaryHistoryID]
            FROM [dbo].[GP_EmployeeSalaryHistory]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
              AND [IsCurrent] = 1
            ORDER BY [EffectiveFrom] DESC, [SalaryHistoryID] DESC;
        END

        -- If still not resolved, pick latest active revision
        IF @TargetSalaryHistoryID IS NULL
        BEGIN
            SELECT TOP 1 @TargetSalaryHistoryID = [SalaryHistoryID]
            FROM [dbo].[GP_EmployeeSalaryHistory]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
            ORDER BY [EffectiveFrom] DESC, [SalaryHistoryID] DESC;
        END
    END

    -- Resultset 1: Employee metadata & Salary Header
    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[DisplayName] AS [FullName],
        e.[Email],
        d.[DepartmentName],
        des.[DesignationName],
        h.[SalaryHistoryID],
        h.[BasicSalary],
        h.[CurrencyCode],
        h.[PayFrequency],
        h.[EffectiveFrom],
        h.[EffectiveTo],
        h.[RevisionReason],
        h.[Remarks],
        h.[IsCurrent],
        h.[IsActive],
        h.[CreatedDate],
        h.[CreatedBy],
        h.[UpdatedDate],
        h.[UpdatedBy],
        h.[ApprovedDate],
        h.[ApprovedBy],
        -- Finalized payroll reference lock indicator
        CASE
            WHEN EXISTS (
                SELECT 1 FROM [dbo].[GP_PayrollRecords] pr
                WHERE pr.[SalaryHistoryID] = h.[SalaryHistoryID]
                  AND pr.[IsFinalized] = 1
            ) THEN 1
            ELSE 0
        END AS [IsLockedByFinalizedPayroll]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_EmployeeSalaryHistory] h ON h.[SalaryHistoryID] = @TargetSalaryHistoryID
    WHERE e.[EmployeeID] = @EmployeeID;

    -- Resultset 2: Assigned Salary Components for this revision
    SELECT
        esc.[EmployeeSalaryComponentID],
        esc.[SalaryHistoryID],
        esc.[SalaryComponentID],
        sc.[ComponentCode],
        sc.[ComponentName],
        sc.[ComponentType],
        sc.[CalculationType] AS [DefaultCalculationType],
        ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) AS [EffectiveCalculationType],
        sc.[PercentageBase] AS [DefaultPercentageBase],
        ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase]) AS [EffectivePercentageBase],
        sc.[DefaultAmount],
        sc.[DefaultPercentage],
        esc.[OverrideAmount],
        esc.[OverridePercentage],
        esc.[OverrideCalculationType],
        esc.[OverridePercentageBase],
        -- Effective values
        ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]) AS [EffectiveAmount],
        ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) AS [EffectivePercentage],
        sc.[IsTaxable],
        sc.[IsPensionable],
        sc.[IsRecurring],
        sc.[AffectsGrossSalary],
        sc.[AffectsNetSalary],
        sc.[CalculationOrder],
        esc.[EffectiveFrom],
        esc.[EffectiveTo],
        esc.[IsActive],
        esc.[CreatedDate],
        esc.[CreatedBy],
        esc.[UpdatedDate],
        esc.[UpdatedBy]
    FROM [dbo].[GP_EmployeeSalaryComponents] esc
    INNER JOIN [dbo].[GP_SalaryComponents] sc ON esc.[SalaryComponentID] = sc.[SalaryComponentID]
    WHERE esc.[SalaryHistoryID] = @TargetSalaryHistoryID
      AND esc.[IsActive] = 1
      AND sc.[IsActive] = 1
      AND (sc.[EffectiveFrom] IS NULL OR sc.[EffectiveFrom] <= @AsOfDate)
      AND (sc.[EffectiveTo] IS NULL OR sc.[EffectiveTo] >= @AsOfDate)
      AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @AsOfDate)
      AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @AsOfDate)
    ORDER BY
        sc.[CalculationOrder] ASC,
        sc.[ComponentName] ASC;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeSalaryConfiguration';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetEmployeeSalaryHistory
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeSalaryHistory]
    @EmployeeID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID < 0
        THROW 58201, 'Valid EmployeeID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
        THROW 58201, 'Employee does not exist.', 1;

    SELECT
        h.[SalaryHistoryID],
        h.[EmployeeID],
        h.[BasicSalary],
        h.[CurrencyCode],
        h.[PayFrequency],
        h.[EffectiveFrom],
        h.[EffectiveTo],
        h.[RevisionReason],
        h.[Remarks],
        h.[IsCurrent],
        h.[IsActive],
        h.[CreatedDate],
        h.[CreatedBy],
        h.[UpdatedDate],
        h.[UpdatedBy],
        h.[ApprovedDate],
        h.[ApprovedBy],
        ISNULL((
            SELECT COUNT(*)
            FROM [dbo].[GP_EmployeeSalaryComponents] esc
            WHERE esc.[SalaryHistoryID] = h.[SalaryHistoryID]
              AND esc.[IsActive] = 1
        ), 0) AS [ActiveComponentCount],
        CASE
            WHEN EXISTS (
                SELECT 1 FROM [dbo].[GP_PayrollRecords] pr
                WHERE pr.[SalaryHistoryID] = h.[SalaryHistoryID]
                  AND pr.[IsFinalized] = 1
            ) THEN 1
            ELSE 0
        END AS [IsLockedByFinalizedPayroll]
    FROM [dbo].[GP_EmployeeSalaryHistory] h
    WHERE h.[EmployeeID] = @EmployeeID
    ORDER BY
        h.[EffectiveFrom] DESC,
        h.[SalaryHistoryID] DESC;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeSalaryHistory';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetEmployeeSalaryComponentAssignments
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeSalaryComponentAssignments]
    @SalaryHistoryID BIGINT
AS
BEGIN
    SET NOCOUNT ON;

    IF @SalaryHistoryID IS NULL OR @SalaryHistoryID <= 0
        THROW 58207, 'Valid SalaryHistoryID is required.', 1;

    SELECT
        esc.[EmployeeSalaryComponentID],
        esc.[SalaryHistoryID],
        esc.[SalaryComponentID],
        sc.[ComponentCode],
        sc.[ComponentName],
        sc.[ComponentType],
        sc.[CalculationType] AS [DefaultCalculationType],
        ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) AS [EffectiveCalculationType],
        sc.[PercentageBase] AS [DefaultPercentageBase],
        ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase]) AS [EffectivePercentageBase],
        sc.[DefaultAmount],
        sc.[DefaultPercentage],
        esc.[OverrideAmount],
        esc.[OverridePercentage],
        esc.[OverrideCalculationType],
        esc.[OverridePercentageBase],
        ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]) AS [EffectiveAmount],
        ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) AS [EffectivePercentage],
        sc.[IsTaxable],
        sc.[IsPensionable],
        sc.[IsRecurring],
        sc.[AffectsGrossSalary],
        sc.[AffectsNetSalary],
        sc.[CalculationOrder],
        esc.[EffectiveFrom],
        esc.[EffectiveTo],
        esc.[IsActive],
        esc.[CreatedDate],
        esc.[CreatedBy],
        esc.[UpdatedDate],
        esc.[UpdatedBy]
    FROM [dbo].[GP_EmployeeSalaryComponents] esc
    INNER JOIN [dbo].[GP_SalaryComponents] sc ON esc.[SalaryComponentID] = sc.[SalaryComponentID]
    WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
    ORDER BY
        sc.[CalculationOrder] ASC,
        sc.[ComponentName] ASC;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeSalaryComponentAssignments';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.SaveEmployeeSalaryComponentAssignment
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SaveEmployeeSalaryComponentAssignment]
    @EmployeeSalaryComponentID BIGINT        = NULL,
    @SalaryHistoryID           BIGINT,
    @SalaryComponentID         INT,
    @OverrideCalculationType   NVARCHAR(50)  = NULL,
    @OverrideAmount            DECIMAL(18,2) = NULL,
    @OverridePercentage        DECIMAL(18,4) = NULL,
    @OverridePercentageBase    NVARCHAR(50)  = NULL,
    @EffectiveFrom             DATE          = NULL,
    @EffectiveTo               DATE          = NULL,
    @IsActive                  BIT           = 1,
    @BSPUserID                 NVARCHAR(100) = NULL,
    @IPAddress                 VARCHAR(50)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @OverrideCalculationType = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@OverrideCalculationType, '')))), '');
    SET @OverridePercentageBase = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@OverridePercentageBase, '')))), '');

    -- Check Salary History exists
    IF @SalaryHistoryID IS NULL OR @SalaryHistoryID <= 0
        THROW 58207, 'Valid SalaryHistoryID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeSalaryHistory] WHERE [SalaryHistoryID] = @SalaryHistoryID)
        THROW 58207, 'Salary revision does not exist.', 1;

    -- Finalized payroll protection
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_PayrollRecords]
        WHERE [SalaryHistoryID] = @SalaryHistoryID AND [IsFinalized] = 1
    )
    BEGIN
        THROW 58208, 'This salary revision is referenced by finalized payroll records and cannot be modified.', 1;
    END

    -- Check Salary Component exists and is active
    IF @SalaryComponentID IS NULL OR @SalaryComponentID <= 0
        THROW 58209, 'Valid SalaryComponentID is required.', 1;

    DECLARE @CompIsActive BIT;
    DECLARE @CompType NVARCHAR(50);
    DECLARE @CompCalcType NVARCHAR(50);
    DECLARE @CompBase NVARCHAR(50);

    SELECT
        @CompIsActive = [IsActive],
        @CompType = [ComponentType],
        @CompCalcType = [CalculationType],
        @CompBase = [PercentageBase]
    FROM [dbo].[GP_SalaryComponents]
    WHERE [SalaryComponentID] = @SalaryComponentID;

    IF @CompIsActive IS NULL
        THROW 58209, 'Salary component does not exist.', 1;

    IF @CompIsActive = 0
        THROW 58210, 'Cannot assign an inactive salary component.', 1;

    -- Date range check
    IF @EffectiveTo IS NOT NULL AND @EffectiveFrom IS NOT NULL AND @EffectiveTo < @EffectiveFrom
        THROW 58205, 'EffectiveTo cannot be earlier than EffectiveFrom.', 1;

    -- Override Validations
    IF @OverrideCalculationType IS NOT NULL
    BEGIN
        IF @OverrideCalculationType <> @CompCalcType
            THROW 58220, 'Override calculation type must match the component base calculation type.', 1;
    END

    DECLARE @EffectiveCalcType NVARCHAR(50) = ISNULL(@OverrideCalculationType, @CompCalcType);
    IF @EffectiveCalcType = 'PERCENTAGE'
    BEGIN
        DECLARE @EffectiveBase NVARCHAR(50) = ISNULL(@OverridePercentageBase, @CompBase);
        IF @EffectiveBase = 'NONE' OR @EffectiveBase IS NULL
            THROW 58221, 'Override percentage calculation requires a valid percentage base (cannot be NONE).', 1;
    END

    IF @OverrideAmount IS NOT NULL AND @OverrideAmount < 0
        THROW 58213, 'OverrideAmount cannot be negative.', 1;

    IF @OverridePercentage IS NOT NULL AND (@OverridePercentage < 0 OR @OverridePercentage > 100)
        THROW 58214, 'OverridePercentage must be between 0 and 100.', 1;

    IF @OverridePercentage IS NOT NULL AND @OverridePercentage > 0
    BEGIN
        DECLARE @PctEffectiveBase NVARCHAR(50) = ISNULL(@OverridePercentageBase, @CompBase);
        IF @PctEffectiveBase = 'NONE' OR @PctEffectiveBase IS NULL
            THROW 58221, 'Percentage override requires a valid percentage base (cannot be NONE).', 1;
    END

    -- If an inactive assignment exists for this component and no ID was passed, reuse and reactivate it
    IF @EmployeeSalaryComponentID IS NULL OR @EmployeeSalaryComponentID <= 0
    BEGIN
        SELECT @EmployeeSalaryComponentID = [EmployeeSalaryComponentID]
        FROM [dbo].[GP_EmployeeSalaryComponents]
        WHERE [SalaryHistoryID] = @SalaryHistoryID
          AND [SalaryComponentID] = @SalaryComponentID
          AND [IsActive] = 0;
    END

    -- Check duplicate assignment on this revision
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_EmployeeSalaryComponents]
        WHERE [SalaryHistoryID] = @SalaryHistoryID
          AND [SalaryComponentID] = @SalaryComponentID
          AND [IsActive] = 1
          AND (@EmployeeSalaryComponentID IS NULL OR [EmployeeSalaryComponentID] <> @EmployeeSalaryComponentID)
    )
    BEGIN
        THROW 58211, 'This salary component is already assigned to this revision.', 1;
    END

    BEGIN TRY
        DECLARE @ResultID BIGINT;
        DECLARE @AuditAction NVARCHAR(50);

        IF @EmployeeSalaryComponentID IS NULL OR @EmployeeSalaryComponentID <= 0
        BEGIN
            INSERT INTO [dbo].[GP_EmployeeSalaryComponents] (
                [SalaryHistoryID],
                [SalaryComponentID],
                [OverrideCalculationType],
                [OverrideAmount],
                [OverridePercentage],
                [OverridePercentageBase],
                [EffectiveFrom],
                [EffectiveTo],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @SalaryHistoryID,
                @SalaryComponentID,
                @OverrideCalculationType,
                @OverrideAmount,
                @OverridePercentage,
                @OverridePercentageBase,
                @EffectiveFrom,
                @EffectiveTo,
                @IsActive,
                GETDATE(),
                @BSPUserID
            );

            SET @ResultID = SCOPE_IDENTITY();
            SET @AuditAction = 'INSERT';
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_EmployeeSalaryComponents]
            SET [SalaryComponentID]       = @SalaryComponentID,
                [OverrideCalculationType] = @OverrideCalculationType,
                [OverrideAmount]          = @OverrideAmount,
                [OverridePercentage]      = @OverridePercentage,
                [OverridePercentageBase]  = @OverridePercentageBase,
                [EffectiveFrom]           = @EffectiveFrom,
                [EffectiveTo]             = @EffectiveTo,
                [IsActive]                = @IsActive,
                [UpdatedDate]             = GETDATE(),
                [UpdatedBy]               = @BSPUserID
            WHERE [EmployeeSalaryComponentID] = @EmployeeSalaryComponentID;

            SET @ResultID = @EmployeeSalaryComponentID;
            SET @AuditAction = 'UPDATE';
        END

        -- Audit trail logging
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @Narration NVARCHAR(500) = @AuditAction + ' employee salary component assignment (ID: ' + CAST(@ResultID AS VARCHAR) + ') on SalaryHistoryID: ' + CAST(@SalaryHistoryID AS VARCHAR) + '.';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeSalaryComponents',
                @RecordId   = @ResultID,
                @ActionType = @AuditAction,
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        -- Return single assignment record
        SELECT
            esc.[EmployeeSalaryComponentID],
            esc.[SalaryHistoryID],
            esc.[SalaryComponentID],
            sc.[ComponentCode],
            sc.[ComponentName],
            sc.[ComponentType],
            ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) AS [EffectiveCalculationType],
            ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase]) AS [EffectivePercentageBase],
            ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]) AS [EffectiveAmount],
            ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) AS [EffectivePercentage],
            esc.[EffectiveFrom],
            esc.[EffectiveTo],
            esc.[IsActive]
        FROM [dbo].[GP_EmployeeSalaryComponents] esc
        INNER JOIN [dbo].[GP_SalaryComponents] sc ON esc.[SalaryComponentID] = sc.[SalaryComponentID]
        WHERE esc.[EmployeeSalaryComponentID] = @ResultID;
    END TRY
    BEGIN CATCH
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.SaveEmployeeSalaryComponentAssignment';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.RemoveEmployeeSalaryComponentAssignment
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[RemoveEmployeeSalaryComponentAssignment]
    @EmployeeSalaryComponentID BIGINT,
    @BSPUserID                 NVARCHAR(100) = NULL,
    @IPAddress                 VARCHAR(50)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @EmployeeSalaryComponentID IS NULL OR @EmployeeSalaryComponentID <= 0
        THROW 58212, 'Valid EmployeeSalaryComponentID is required.', 1;

    DECLARE @SalaryHistoryID BIGINT;
    DECLARE @SalaryComponentID INT;
    DECLARE @CurrentEffectiveFrom DATE;
    DECLARE @CurrentEffectiveTo DATE;
    DECLARE @CurrentIsActive BIT;

    SELECT
        @SalaryHistoryID = [SalaryHistoryID],
        @SalaryComponentID = [SalaryComponentID],
        @CurrentEffectiveFrom = [EffectiveFrom],
        @CurrentEffectiveTo = [EffectiveTo],
        @CurrentIsActive = [IsActive]
    FROM [dbo].[GP_EmployeeSalaryComponents]
    WHERE [EmployeeSalaryComponentID] = @EmployeeSalaryComponentID;

    IF @SalaryHistoryID IS NULL
        THROW 58212, 'Employee salary component assignment not found.', 1;

    -- Finalized payroll check
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_PayrollRecords]
        WHERE [SalaryHistoryID] = @SalaryHistoryID AND [IsFinalized] = 1
    )
    BEGIN
        THROW 58208, 'This salary revision is referenced by finalized payroll records and cannot be modified.', 1;
    END

    -- Check if already inactive (handle safely and consistently)
    IF @CurrentIsActive = 0
    BEGIN
        THROW 58222, 'Employee salary component assignment is already inactive.', 1;
    END

    -- Effective removal-date determination:
    -- If the assignment has already started, set EffectiveTo to current date unless an earlier valid EffectiveTo already exists.
    -- If it is future-dated and has not started, deactivate it without creating an invalid date range.
    -- Never set EffectiveTo earlier than EffectiveFrom.
    DECLARE @Today DATE = CAST(GETDATE() AS DATE);
    DECLARE @NewEffectiveTo DATE;

    IF @CurrentEffectiveFrom IS NULL OR @CurrentEffectiveFrom <= @Today
    BEGIN
        IF @CurrentEffectiveTo IS NOT NULL AND @CurrentEffectiveTo < @Today
            SET @NewEffectiveTo = @CurrentEffectiveTo;
        ELSE
            SET @NewEffectiveTo = @Today;
    END
    ELSE
    BEGIN
        -- Future dated assignment (@CurrentEffectiveFrom > @Today)
        IF @CurrentEffectiveTo IS NOT NULL AND @CurrentEffectiveTo >= @CurrentEffectiveFrom
            SET @NewEffectiveTo = @CurrentEffectiveTo;
        ELSE
            SET @NewEffectiveTo = @CurrentEffectiveFrom;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Soft removal: update status and effective date while preserving all historical references
        UPDATE [dbo].[GP_EmployeeSalaryComponents]
        SET [IsActive]      = 0,
            [EffectiveTo]   = @NewEffectiveTo,
            [UpdatedDate]   = GETDATE(),
            [UpdatedBy]     = @BSPUserID
        WHERE [EmployeeSalaryComponentID] = @EmployeeSalaryComponentID;

        -- Audit trail logging
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @Narration NVARCHAR(500) = 'Removed employee salary component assignment (ID: ' + CAST(@EmployeeSalaryComponentID AS VARCHAR) + ', HistoryID: ' + CAST(@SalaryHistoryID AS VARCHAR) + ', ComponentID: ' + CAST(@SalaryComponentID AS VARCHAR) + ') by user: ' + ISNULL(@BSPUserID, 'SYSTEM') + ' with effective removal date: ' + CONVERT(VARCHAR(10), @NewEffectiveTo, 120) + '.';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeSalaryComponents',
                @RecordId   = @EmployeeSalaryComponentID,
                @ActionType = N'REMOVE',
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        SELECT 1 AS [Success];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.RemoveEmployeeSalaryComponentAssignment';
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.SetEmployeeSalaryRevisionActiveStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SetEmployeeSalaryRevisionActiveStatus]
    @SalaryHistoryID BIGINT,
    @IsActive        BIT,
    @BSPUserID       NVARCHAR(100) = NULL,
    @IPAddress       VARCHAR(50)   = NULL,
    @Remarks         NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @SalaryHistoryID IS NULL OR @SalaryHistoryID <= 0
        THROW 58207, 'Valid SalaryHistoryID is required.', 1;

    DECLARE @EmployeeID INT;
    DECLARE @EffectiveFrom DATE;
    DECLARE @EffectiveTo DATE;

    SELECT
        @EmployeeID = [EmployeeID],
        @EffectiveFrom = [EffectiveFrom],
        @EffectiveTo = [EffectiveTo]
    FROM [dbo].[GP_EmployeeSalaryHistory]
    WHERE [SalaryHistoryID] = @SalaryHistoryID;

    IF @EmployeeID IS NULL
        THROW 58207, 'Salary revision not found.', 1;

    -- Finalized payroll protection
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_PayrollRecords]
        WHERE [SalaryHistoryID] = @SalaryHistoryID AND [IsFinalized] = 1
    )
    BEGIN
        THROW 58208, 'This salary revision is referenced by finalized payroll records and cannot be deactivated or altered.', 1;
    END

    -- If reactivating, check overlap against other active revisions
    IF @IsActive = 1
    BEGIN
        DECLARE @CheckEnd DATE = ISNULL(@EffectiveTo, '9999-12-31');
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_EmployeeSalaryHistory]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
              AND [SalaryHistoryID] <> @SalaryHistoryID
              AND [EffectiveFrom] <= @CheckEnd
              AND ISNULL([EffectiveTo], '9999-12-31') >= @EffectiveFrom
        )
        BEGIN
            THROW 58206, 'Cannot reactivate salary revision because it overlaps with another active revision.', 1;
        END
    END

    BEGIN TRY
        UPDATE [dbo].[GP_EmployeeSalaryHistory]
        SET [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [SalaryHistoryID] = @SalaryHistoryID;

        -- Audit trail logging
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @ActionType NVARCHAR(50) = CASE WHEN @IsActive = 1 THEN 'ACTIVATE' ELSE 'DEACTIVATE' END;
            DECLARE @Narration NVARCHAR(500) = @ActionType + ' salary revision ID: ' + CAST(@SalaryHistoryID AS VARCHAR) + '. ' + ISNULL(@Remarks, '');
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeSalaryHistory',
                @RecordId   = @SalaryHistoryID,
                @ActionType = @ActionType,
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        EXEC [dbo].[GetEmployeeSalaryConfiguration]
            @EmployeeID = @EmployeeID,
            @SalaryHistoryID = @SalaryHistoryID;
    END TRY
    BEGIN CATCH
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.SetEmployeeSalaryRevisionActiveStatus';
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetEmployeeSalaryPreview
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeSalaryPreview]
    @EmployeeID      INT,
    @SalaryHistoryID BIGINT = NULL,
    @AsOfDate        DATE   = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID < 0
        THROW 58201, 'Valid EmployeeID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
        THROW 58201, 'Employee does not exist.', 1;

    SET @AsOfDate = ISNULL(@AsOfDate, CAST(GETDATE() AS DATE));

    -- Resolve revision
    IF @SalaryHistoryID IS NULL OR @SalaryHistoryID <= 0
    BEGIN
        SELECT TOP 1 @SalaryHistoryID = [SalaryHistoryID]
        FROM [dbo].[GP_EmployeeSalaryHistory]
        WHERE [EmployeeID] = @EmployeeID
          AND (
              [IsActive] = 1
              OR (@AsOfDate < CAST(GETDATE() AS DATE) AND [EffectiveTo] IS NOT NULL AND [EffectiveTo] >= @AsOfDate)
          )
          AND [EffectiveFrom] <= @AsOfDate
          AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @AsOfDate)
        ORDER BY [EffectiveFrom] DESC, [SalaryHistoryID] DESC;

        IF @SalaryHistoryID IS NULL
        BEGIN
            SELECT TOP 1 @SalaryHistoryID = [SalaryHistoryID]
            FROM [dbo].[GP_EmployeeSalaryHistory]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
              AND [IsCurrent] = 1
            ORDER BY [EffectiveFrom] DESC, [SalaryHistoryID] DESC;
        END
    END

    DECLARE @BasicSalary DECIMAL(18,2) = 0.00;
    DECLARE @CurrencyCode NVARCHAR(10) = 'LKR';
    DECLARE @PayFrequency NVARCHAR(20) = 'MONTHLY';

    SELECT
        @BasicSalary = [BasicSalary],
        @CurrencyCode = [CurrencyCode],
        @PayFrequency = [PayFrequency]
    FROM [dbo].[GP_EmployeeSalaryHistory]
    WHERE [SalaryHistoryID] = @SalaryHistoryID;

    -- Temporary table to hold evaluated components
    DECLARE @Items TABLE (
        [SalaryComponentID]   INT,
        [ComponentCode]       NVARCHAR(50),
        [ComponentName]       NVARCHAR(150),
        [ComponentType]       NVARCHAR(50),
        [CalculationType]     NVARCHAR(50),
        [PercentageBase]      NVARCHAR(50),
        [CalculationOrder]    INT,
        [ConfiguredValue]     DECIMAL(18,4),
        [CalculatedAmount]    DECIMAL(18,2),
        [AffectsGrossSalary]  BIT,
        [AffectsNetSalary]    BIT,
        [IsTaxable]           BIT,
        [IsPensionable]       BIT,
        [RequiresManualEntry] BIT
    );

    -- 1. Insert fixed components first (must be active and within effective dates as of @AsOfDate)
    INSERT INTO @Items (
        [SalaryComponentID],
        [ComponentCode],
        [ComponentName],
        [ComponentType],
        [CalculationType],
        [PercentageBase],
        [CalculationOrder],
        [ConfiguredValue],
        [CalculatedAmount],
        [AffectsGrossSalary],
        [AffectsNetSalary],
        [IsTaxable],
        [IsPensionable],
        [RequiresManualEntry]
    )
    SELECT
        sc.[SalaryComponentID],
        sc.[ComponentCode],
        sc.[ComponentName],
        sc.[ComponentType],
        ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]),
        'NONE',
        sc.[CalculationOrder],
        ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]),
        ROUND(ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]), 2),
        sc.[AffectsGrossSalary],
        sc.[AffectsNetSalary],
        sc.[IsTaxable],
        sc.[IsPensionable],
        0
    FROM [dbo].[GP_EmployeeSalaryComponents] esc
    INNER JOIN [dbo].[GP_SalaryComponents] sc ON esc.[SalaryComponentID] = sc.[SalaryComponentID]
    WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
      AND (
          esc.[IsActive] = 1
          OR (@AsOfDate < CAST(GETDATE() AS DATE) AND esc.[EffectiveTo] IS NOT NULL AND esc.[EffectiveTo] >= @AsOfDate)
      )
      AND (
          sc.[IsActive] = 1
          OR (@AsOfDate < CAST(GETDATE() AS DATE) AND sc.[EffectiveTo] IS NOT NULL AND sc.[EffectiveTo] >= @AsOfDate)
      )
      AND (sc.[EffectiveFrom] IS NULL OR sc.[EffectiveFrom] <= @AsOfDate)
      AND (sc.[EffectiveTo] IS NULL OR sc.[EffectiveTo] >= @AsOfDate)
      AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @AsOfDate)
      AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @AsOfDate)
      AND ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) = 'FIXED';

    -- Compute preliminary base sums from FIXED earnings
    DECLARE @FixedEarningsTotal DECIMAL(18,2) = ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [AffectsGrossSalary] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @PreliminaryGross DECIMAL(18,2) = @BasicSalary + @FixedEarningsTotal;

    DECLARE @FixedPensionableTotal DECIMAL(18,2) = ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [IsPensionable] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @PreliminaryPensionable DECIMAL(18,2) = @BasicSalary + @FixedPensionableTotal;

    DECLARE @FixedTaxableTotal DECIMAL(18,2) = ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [IsTaxable] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @PreliminaryTaxable DECIMAL(18,2) = @BasicSalary + @FixedTaxableTotal;

    -- 2. Insert percentage components (evaluated against appropriate base)
    INSERT INTO @Items (
        [SalaryComponentID],
        [ComponentCode],
        [ComponentName],
        [ComponentType],
        [CalculationType],
        [PercentageBase],
        [CalculationOrder],
        [ConfiguredValue],
        [CalculatedAmount],
        [AffectsGrossSalary],
        [AffectsNetSalary],
        [IsTaxable],
        [IsPensionable],
        [RequiresManualEntry]
    )
    SELECT
        sc.[SalaryComponentID],
        sc.[ComponentCode],
        sc.[ComponentName],
        sc.[ComponentType],
        ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]),
        ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase]),
        sc.[CalculationOrder],
        ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]),
        ROUND(
            CASE ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase])
                WHEN 'BASIC_SALARY' THEN (@BasicSalary * (ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) / 100.0))
                WHEN 'GROSS_EARNINGS' THEN (@PreliminaryGross * (ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) / 100.0))
                WHEN 'PENSIONABLE_EARNINGS' THEN (@PreliminaryPensionable * (ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) / 100.0))
                WHEN 'TAXABLE_EARNINGS' THEN (@PreliminaryTaxable * (ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage]) / 100.0))
                ELSE 0.00
            END,
            2
        ),
        sc.[AffectsGrossSalary],
        sc.[AffectsNetSalary],
        sc.[IsTaxable],
        sc.[IsPensionable],
        0
    FROM [dbo].[GP_EmployeeSalaryComponents] esc
    INNER JOIN [dbo].[GP_SalaryComponents] sc ON esc.[SalaryComponentID] = sc.[SalaryComponentID]
    WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
      AND (
          esc.[IsActive] = 1
          OR (@AsOfDate < CAST(GETDATE() AS DATE) AND esc.[EffectiveTo] IS NOT NULL AND esc.[EffectiveTo] >= @AsOfDate)
      )
      AND (
          sc.[IsActive] = 1
          OR (@AsOfDate < CAST(GETDATE() AS DATE) AND sc.[EffectiveTo] IS NOT NULL AND sc.[EffectiveTo] >= @AsOfDate)
      )
      AND (sc.[EffectiveFrom] IS NULL OR sc.[EffectiveFrom] <= @AsOfDate)
      AND (sc.[EffectiveTo] IS NULL OR sc.[EffectiveTo] >= @AsOfDate)
      AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @AsOfDate)
      AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @AsOfDate)
      AND ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) = 'PERCENTAGE';

    -- 3. Insert FORMULA and SYSTEM_CALCULATED components (RequiresManualEntry = 1, CalculatedAmount = 0.00)
    INSERT INTO @Items (
        [SalaryComponentID],
        [ComponentCode],
        [ComponentName],
        [ComponentType],
        [CalculationType],
        [PercentageBase],
        [CalculationOrder],
        [ConfiguredValue],
        [CalculatedAmount],
        [AffectsGrossSalary],
        [AffectsNetSalary],
        [IsTaxable],
        [IsPensionable],
        [RequiresManualEntry]
    )
    SELECT
        sc.[SalaryComponentID],
        sc.[ComponentCode],
        sc.[ComponentName],
        sc.[ComponentType],
        ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]),
        ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase]),
        sc.[CalculationOrder],
        ISNULL(esc.[OverrideAmount], ISNULL(sc.[DefaultAmount], 0.00)),
        0.00,
        sc.[AffectsGrossSalary],
        sc.[AffectsNetSalary],
        sc.[IsTaxable],
        sc.[IsPensionable],
        1
    FROM [dbo].[GP_EmployeeSalaryComponents] esc
    INNER JOIN [dbo].[GP_SalaryComponents] sc ON esc.[SalaryComponentID] = sc.[SalaryComponentID]
    WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
      AND (
          esc.[IsActive] = 1
          OR (@AsOfDate < CAST(GETDATE() AS DATE) AND esc.[EffectiveTo] IS NOT NULL AND esc.[EffectiveTo] >= @AsOfDate)
      )
      AND (
          sc.[IsActive] = 1
          OR (@AsOfDate < CAST(GETDATE() AS DATE) AND sc.[EffectiveTo] IS NOT NULL AND sc.[EffectiveTo] >= @AsOfDate)
      )
      AND (sc.[EffectiveFrom] IS NULL OR sc.[EffectiveFrom] <= @AsOfDate)
      AND (sc.[EffectiveTo] IS NULL OR sc.[EffectiveTo] >= @AsOfDate)
      AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @AsOfDate)
      AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @AsOfDate)
      AND ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) NOT IN ('FIXED', 'PERCENTAGE');

    -- Summary Calculations (excluding manual entry items)
    DECLARE @TotalEarnings DECIMAL(18,2) = ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @TotalGrossEarnings DECIMAL(18,2) = @BasicSalary + ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [AffectsGrossSalary] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @TotalPensionableEarnings DECIMAL(18,2) = @BasicSalary + ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [IsPensionable] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @TotalTaxableEarnings DECIMAL(18,2) = @BasicSalary + ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EARNING' AND [IsTaxable] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @TotalDeductions DECIMAL(18,2) = ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'DEDUCTION' AND [AffectsNetSalary] = 1 AND [RequiresManualEntry] = 0
    ), 0.00);

    DECLARE @EstimatedNetSalary DECIMAL(18,2) = @TotalGrossEarnings - @TotalDeductions;

    DECLARE @TotalEmployerContributions DECIMAL(18,2) = ISNULL((
        SELECT SUM([CalculatedAmount])
        FROM @Items
        WHERE [ComponentType] = 'EMPLOYER_CONTRIBUTION' AND [RequiresManualEntry] = 0
    ), 0.00);

    -- Resultset 1: Summary totals
    SELECT
        @SalaryHistoryID AS [SalaryHistoryID],
        @EmployeeID AS [EmployeeID],
        @CurrencyCode AS [CurrencyCode],
        @PayFrequency AS [PayFrequency],
        @BasicSalary AS [BasicSalary],
        @TotalEarnings AS [TotalEarnings],
        @TotalGrossEarnings AS [TotalGrossEarnings],
        @TotalGrossEarnings AS [GrossSalary],
        @TotalPensionableEarnings AS [PensionableEarnings],
        @TotalTaxableEarnings AS [TaxableEarnings],
        @TotalDeductions AS [TotalDeductions],
        @EstimatedNetSalary AS [EstimatedNetSalary],
        @EstimatedNetSalary AS [NetSalary],
        @TotalEmployerContributions AS [TotalEmployerContributions],
        @TotalEmployerContributions AS [EmployerContributions];

    -- Resultset 2: Detailed item list
    SELECT
        [SalaryComponentID],
        [ComponentCode],
        [ComponentName],
        [ComponentType],
        [CalculationType],
        [PercentageBase],
        [CalculationOrder],
        [ConfiguredValue],
        [CalculatedAmount],
        [AffectsGrossSalary],
        [AffectsNetSalary],
        [IsTaxable],
        [IsPensionable],
        [RequiresManualEntry]
    FROM @Items
    ORDER BY
        CASE [ComponentType]
            WHEN 'EARNING' THEN 1
            WHEN 'DEDUCTION' THEN 2
            WHEN 'EMPLOYER_CONTRIBUTION' THEN 3
            ELSE 4
        END,
        [CalculationOrder] ASC,
        [ComponentName] ASC;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeSalaryPreview';
GO

PRINT '==================================================================';
PRINT 'EmployeeSalary_StoredProcedures.sql execution completed.';
PRINT '==================================================================';
GO

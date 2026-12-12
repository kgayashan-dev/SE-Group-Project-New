-- ============================================================================
-- Script Name: PayrollProcessing_StoredProcedures.sql
-- Description: Authoritative stored procedures for Payroll Processing and Calculation Engine.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Processing & Calculation Engine (AccessID: 7001)
-- Procedures :
--   1. dbo.GetPayrollProcessingPeriods
--   2. dbo.GetPayrollEligibleEmployees
--   3. dbo.ValidateEmployeePayroll
--   4. dbo.ProcessEmployeePayroll
--   5. dbo.ProcessPayrollBatch
--   6. dbo.GetPayrollProcessingSummary
--   7. dbo.GetPayrollProcessingResults
--   8. dbo.GetPayrollRecordDetails
--   9. dbo.RecalculateEmployeePayroll
--  10. dbo.FinalizeEmployeePayroll
--  11. dbo.FinalizePayrollPeriod
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying PayrollProcessing_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.GetPayrollProcessingPeriods
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollProcessingPeriods]
    @Status NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Normalize parameter: treat empty string or whitespace as NULL
    SET @Status = NULLIF(UPPER(LTRIM(RTRIM(@Status))), '');

    ;WITH PeriodNormalized AS (
        SELECT
            p.[PayrollPeriodID],
            p.[PeriodCode],
            p.[PeriodName],
            p.[PayrollYear],
            p.[PayrollMonth],
            p.[StartDate],
            p.[EndDate],
            p.[PaymentDate],
            UPPER(
                COALESCE(
                    NULLIF(LTRIM(RTRIM(p.[Status])), ''),
                    NULLIF(LTRIM(RTRIM(p.[PeriodStatus])), ''),
                    'DRAFT'
                )
            ) AS [EffectiveStatus],
            p.[IsActive],
            p.[Notes]
        FROM [dbo].[GP_PayrollPeriods] p
    )
    SELECT
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        p.[EffectiveStatus] AS [Status],
        p.[IsActive],
        p.[Notes],
        ISNULL(stats.[TotalEligibleCount], 0) AS [TotalEligibleCount],
        ISNULL(stats.[ProcessedCount], 0)     AS [ProcessedCount],
        ISNULL(stats.[FinalizedCount], 0)     AS [FinalizedCount],
        ISNULL(stats.[ErrorCount], 0)         AS [ErrorCount]
    FROM PeriodNormalized p
    OUTER APPLY (
        SELECT
            COUNT(r.[PayrollRecordID]) AS [ProcessedCount],
            SUM(CASE WHEN r.[IsFinalized] = 1 OR UPPER(LTRIM(RTRIM(r.[PayrollStatus]))) = 'FINALIZED' THEN 1 ELSE 0 END) AS [FinalizedCount],
            SUM(CASE WHEN UPPER(LTRIM(RTRIM(r.[ValidationStatus]))) = 'ERROR' THEN 1 ELSE 0 END) AS [ErrorCount],
            (SELECT COUNT(e.[EmployeeID])
             FROM [dbo].[GP_Employees] e
             WHERE e.[IsActive] = 1
               AND ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)) <= p.[EndDate]
               AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= p.[StartDate])) AS [TotalEligibleCount]
        FROM [dbo].[GP_PayrollRecords] r
        WHERE r.[PayrollPeriodID] = p.[PayrollPeriodID]
    ) stats
    WHERE (@Status = 'ALL')
       OR (@Status IS NULL AND p.[EffectiveStatus] IN ('OPEN', 'PROCESSING', 'REVIEWED'))
       OR (@Status IS NOT NULL AND p.[EffectiveStatus] = @Status)
    ORDER BY p.[PayrollYear] DESC, p.[PayrollMonth] DESC, p.[PayrollPeriodID] DESC;
END
GO
PRINT '  + Created procedure dbo.GetPayrollProcessingPeriods';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetPayrollEligibleEmployees
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollEligibleEmployees]
    @PayrollPeriodID INT,
    @DepartmentID    INT            = NULL,
    @EmployeeID      INT            = NULL,
    @SearchTerm      NVARCHAR(100)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
    BEGIN
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;
    END

    DECLARE @StartDate DATE;
    DECLARE @EndDate DATE;

    SELECT
        @StartDate = p.[StartDate],
        @EndDate   = p.[EndDate]
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

    IF @StartDate IS NULL
    BEGIN
        THROW 59003, 'Payroll period record not found.', 1;
    END

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    IF @SearchTerm IS NOT NULL SET @SearchTerm = '%' + @SearchTerm + '%';

    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[FirstName],
        e.[LastName],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        e.[DepartmentID],
        dept.[DepartmentName],
        e.[DesignationID],
        desig.[DesignationName],
        e.[IsActive] AS [EmployeeActive],
        e.[HireDate],
        e.[TerminationDate],
        sal.[SalaryHistoryID],
        sal.[BasicSalary],
        r.[PayrollRecordID],
        r.[SettingID],
        ISNULL(r.[ReadinessStatus], 'READY') AS [ReadinessStatus],
        r.[BlockingReason],
        r.[PayrollStatus],
        r.[ValidationStatus],
        r.[NetSalary],
        r.[GrossSalary],
        r.[IsFinalized],
        r.[ProcessedDate],
        (SELECT COUNT(*) FROM [dbo].[GP_PayrollValidationResults] v
         WHERE v.[PayrollPeriodID] = @PayrollPeriodID AND v.[EmployeeID] = e.[EmployeeID] AND v.[Severity] = 'ERROR' AND v.[IsResolved] = 0) AS [ErrorCount],
        (SELECT COUNT(*) FROM [dbo].[GP_PayrollValidationResults] v
         WHERE v.[PayrollPeriodID] = @PayrollPeriodID AND v.[EmployeeID] = e.[EmployeeID] AND v.[Severity] = 'WARNING' AND v.[IsResolved] = 0) AS [WarningCount]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    OUTER APPLY (
        SELECT TOP 1
            sh.[SalaryHistoryID],
            sh.[BasicSalary]
        FROM [dbo].[GP_EmployeeSalaryHistory] sh
        WHERE sh.[EmployeeID] = e.[EmployeeID]
          AND sh.[IsActive] = 1
          AND sh.[EffectiveFrom] <= @EndDate
          AND (sh.[EffectiveTo] IS NULL OR sh.[EffectiveTo] >= @StartDate)
        ORDER BY sh.[IsCurrent] DESC, sh.[EffectiveFrom] DESC, sh.[SalaryHistoryID] DESC
    ) sal
    LEFT JOIN [dbo].[GP_PayrollRecords] r
        ON r.[PayrollPeriodID] = @PayrollPeriodID AND r.[EmployeeID] = e.[EmployeeID]
    WHERE e.[IsActive] = 1
      AND ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)) <= @EndDate
      AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= @StartDate)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR e.[EmployeeID] = @EmployeeID)
      AND (@SearchTerm IS NULL OR (
          e.[EmployeeNumber] LIKE @SearchTerm
          OR e.[FirstName] LIKE @SearchTerm
          OR e.[LastName] LIKE @SearchTerm
          OR ISNULL(e.[DisplayName], '') LIKE @SearchTerm
          OR CONCAT(e.[FirstName], ' ', e.[LastName]) LIKE @SearchTerm
      ))
    ORDER BY dept.[DepartmentName], e.[EmployeeNumber];
END
GO
PRINT '  + Created procedure dbo.GetPayrollEligibleEmployees';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.ValidateEmployeePayroll
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ValidateEmployeePayroll]
    @PayrollPeriodID INT,
    @EmployeeID      INT,
    @BSPUserID       NVARCHAR(100),
    @ReturnSummary   BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
        THROW 59006, 'Valid positive EmployeeID is required.', 1;

    IF @BSPUserID IS NULL
        THROW 59002, 'User context (BSPUserID) is required.', 1;

    DECLARE @StartDate DATE;
    DECLARE @EndDate DATE;
    DECLARE @PeriodStatus NVARCHAR(50);

    SELECT
        @StartDate    = p.[StartDate],
        @EndDate      = p.[EndDate],
        @PeriodStatus = UPPER(ISNULL(p.[Status], p.[PeriodStatus]))
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

    IF @StartDate IS NULL
        THROW 59003, 'Payroll period record not found.', 1;

    -- Clear previous validation results for this period & employee
    DELETE FROM [dbo].[GP_PayrollValidationResults]
    WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID;

    -- 1. Check Employee Status & Employment Dates
    DECLARE @EmpActive BIT;
    DECLARE @JoiningDate DATE;
    DECLARE @ExitDate DATE;

    SELECT
        @EmpActive   = e.[IsActive],
        @JoiningDate = ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)),
        @ExitDate    = e.[TerminationDate]
    FROM [dbo].[GP_Employees] e
    WHERE e.[EmployeeID] = @EmployeeID;

    IF @EmpActive IS NULL
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'EMPLOYEE_NOT_FOUND', 'Employee record does not exist.', @BSPUserID
        );
        IF @ReturnSummary = 1
        BEGIN
            SELECT @PayrollPeriodID AS [PayrollPeriodID], @EmployeeID AS [EmployeeID], 1 AS [ErrorCount], 0 AS [WarningCount], 'ERROR' AS [OverallStatus];
        END
        RETURN;
    END

    IF @EmpActive = 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'WARNING', 'INACTIVE_EMPLOYEE', 'Employee is marked inactive in HR records.', @BSPUserID
        );
    END

    IF @JoiningDate > @EndDate
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'JOIN_DATE_AFTER_PERIOD', 'Employee joining date is after the payroll period end date.', @BSPUserID
        );
    END

    IF @ExitDate IS NOT NULL AND @ExitDate < @StartDate
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'TERMINATED_BEFORE_PERIOD', 'Employee exit/termination date is prior to the payroll period start date.', @BSPUserID
        );
    END

    -- 2. Check Organizational Payroll Settings (Single Active Policy Required)
    DECLARE @ActiveSettingsCount INT = 0;
    SELECT @ActiveSettingsCount = COUNT(*) FROM [dbo].[GP_PayrollSettings] WHERE [IsActive] = 1;

    DECLARE @SettingID INT = NULL;
    DECLARE @StdDailyHours DECIMAL(5,2) = NULL;
    DECLARE @OtMultiplier DECIMAL(5,2) = NULL;
    DECLARE @OtPolicy NVARCHAR(50) = NULL;
    DECLARE @UnpaidPolicy NVARCHAR(50) = NULL;
    DECLARE @MissingAttPolicy NVARCHAR(50) = NULL;
    DECLARE @ReqAppAtt BIT = 1;
    DECLARE @ReqAppOT BIT = 1;
    DECLARE @OtSalaryComponentID INT = NULL;
    DECLARE @UnpaidSalaryComponentID INT = NULL;
    DECLARE @ValEnableEpfEtf BIT = 1;
    DECLARE @ValEmpEpfRate DECIMAL(5,2) = 8.00;
    DECLARE @ValEmprEpfRate DECIMAL(5,2) = 12.00;
    DECLARE @ValEmprEtfRate DECIMAL(5,2) = 3.00;
    DECLARE @ValEmpEpfCompID INT = NULL;
    DECLARE @ValEmprEpfCompID INT = NULL;
    DECLARE @ValEmprEtfCompID INT = NULL;

    IF @ActiveSettingsCount = 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_PAYROLL_SETTINGS', 'No active organizational payroll settings or policy configured.', @BSPUserID
        );
    END
    ELSE IF @ActiveSettingsCount > 1
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'AMBIGUOUS_PAYROLL_SETTINGS', 'Multiple active organizational payroll settings found. Exactly one active policy is required.', @BSPUserID
        );
    END
    ELSE
    BEGIN
        SELECT TOP 1
            @SettingID                 = s.[SettingID],
            @StdDailyHours             = s.[StandardDailyHours],
            @OtMultiplier              = s.[OvertimeMultiplier],
            @OtPolicy                  = UPPER(LTRIM(RTRIM(s.[OvertimeCalculationPolicy]))),
            @UnpaidPolicy              = UPPER(LTRIM(RTRIM(s.[UnpaidLeaveCalculationPolicy]))),
            @MissingAttPolicy          = UPPER(LTRIM(RTRIM(s.[MissingAttendancePolicy]))),
            @ReqAppAtt                 = s.[RequireApprovedAttendance],
            @ReqAppOT                  = s.[RequireApprovedOvertime],
            @OtSalaryComponentID       = s.[OvertimeSalaryComponentID],
            @UnpaidSalaryComponentID   = s.[UnpaidLeaveSalaryComponentID],
            @ValEnableEpfEtf           = ISNULL(s.[EnableEpfEtf], 1),
            @ValEmpEpfRate             = ISNULL(s.[EmployeeEpfRate], 8.00),
            @ValEmprEpfRate            = ISNULL(s.[EmployerEpfRate], 12.00),
            @ValEmprEtfRate            = ISNULL(s.[EmployerEtfRate], 3.00),
            @ValEmpEpfCompID           = s.[EmployeeEpfComponentID],
            @ValEmprEpfCompID          = s.[EmployerEpfComponentID],
            @ValEmprEtfCompID          = s.[EmployerEtfComponentID]
        FROM [dbo].[GP_PayrollSettings] s
        WHERE s.[IsActive] = 1;

        IF @MissingAttPolicy IS NULL OR @MissingAttPolicy NOT IN ('BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING', 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_PAYROLL_SETTINGS', 'MissingAttendancePolicy in active payroll settings is unconfigured or invalid.', @BSPUserID
            );
        END

        IF @ValEnableEpfEtf = 1
        BEGIN
            IF @ValEmpEpfRate < 0 OR @ValEmpEpfRate > 100 OR @ValEmprEpfRate < 0 OR @ValEmprEpfRate > 100 OR @ValEmprEtfRate < 0 OR @ValEmprEtfRate > 100
               OR @ValEmpEpfCompID IS NULL OR @ValEmprEpfCompID IS NULL OR @ValEmprEtfCompID IS NULL
               OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [SalaryComponentID] = @ValEmpEpfCompID AND [IsActive] = 1 AND [ComponentType] = 'DEDUCTION')
               OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [SalaryComponentID] = @ValEmprEpfCompID AND [IsActive] = 1 AND [ComponentType] = 'EMPLOYER_CONTRIBUTION')
               OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_SalaryComponents] WHERE [SalaryComponentID] = @ValEmprEtfCompID AND [IsActive] = 1 AND [ComponentType] = 'EMPLOYER_CONTRIBUTION')
            BEGIN
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_EPF_ETF_CONFIG', 'EPF/ETF statutory rates or component mappings in active payroll settings are invalid or inactive.', @BSPUserID
                );
            END

            DECLARE @EmpEpfNum NVARCHAR(50) = NULL, @EmpEtfNum NVARCHAR(50) = NULL, @EmpEpfApp BIT = 1, @EmpEtfApp BIT = 1;
            SELECT TOP 1
                @EmpEpfNum = NULLIF(LTRIM(RTRIM([EPFNumber])), ''),
                @EmpEtfNum = NULLIF(LTRIM(RTRIM([ETFNumber])), ''),
                @EmpEpfApp = ISNULL([IsEpfApplicable], 1),
                @EmpEtfApp = ISNULL([IsEtfApplicable], 1)
            FROM [dbo].[GP_Employees]
            WHERE [EmployeeID] = @EmployeeID;

            IF @EmpEpfApp = 1 AND @EmpEpfNum IS NULL
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'WARNING', 'MISSING_EPF_MEMBERSHIP', 'Employee is EPF-applicable but has no EPF membership number recorded.', @BSPUserID
                );

            IF @EmpEtfApp = 1 AND @EmpEtfNum IS NULL
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'WARNING', 'MISSING_ETF_MEMBERSHIP', 'Employee is ETF-applicable but has no ETF membership number recorded.', @BSPUserID
                );

            IF @OtSalaryComponentID IS NOT NULL AND EXISTS (
                SELECT 1 FROM [dbo].[GP_SalaryComponents]
                WHERE [SalaryComponentID] = @OtSalaryComponentID AND ([IsEpfEligible] = 1 OR [IsEtfEligible] = 1)
            )
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'WARNING', 'OVERTIME_EPF_CLASSIFICATION_WARNING', 'Overtime component is marked EPF/ETF eligible; overtime is excluded from statutory EPF/ETF calculation by policy.', @BSPUserID
                );
        END
    END

    -- 3. Check Work Shifts Per Calendar Date (Mid-period change & overlap safety)
    DECLARE @EmpStartDate DATE = CASE WHEN @JoiningDate > @StartDate THEN @JoiningDate ELSE @StartDate END;
    DECLARE @EmpEndDate DATE = CASE WHEN @ExitDate IS NOT NULL AND @ExitDate < @EndDate THEN @ExitDate ELSE @EndDate END;
    DECLARE @CalculatedScheduledDays DECIMAL(10,2) = 0.00;
    DECLARE @DatesWithMultipleShifts INT = 0;
    DECLARE @DatesWithMissingShifts INT = 0;
    DECLARE @InactiveShiftDates INT = 0;

    IF @EmpStartDate <= @EmpEndDate
    BEGIN
        ;WITH DateSeq AS (
            SELECT @EmpStartDate AS [Dt]
            UNION ALL
            SELECT DATEADD(day, 1, [Dt])
            FROM DateSeq
            WHERE [Dt] < @EmpEndDate
        ),
        DateShiftCounts AS (
            SELECT
                d.[Dt],
                COUNT(sa.[AssignmentID]) AS [ActiveShiftCount]
            FROM DateSeq d
            LEFT JOIN [dbo].[GP_EmployeeShiftAssignments] sa
                ON sa.[EmployeeID] = @EmployeeID
               AND sa.[IsActive] = 1
               AND sa.[EffectiveFrom] <= d.[Dt]
               AND (sa.[EffectiveTo] IS NULL OR sa.[EffectiveTo] >= d.[Dt])
            GROUP BY d.[Dt]
        )
        SELECT
            @DatesWithMultipleShifts = COUNT(CASE WHEN [ActiveShiftCount] > 1 THEN 1 END),
            @DatesWithMissingShifts  = COUNT(CASE WHEN [ActiveShiftCount] = 0 THEN 1 END)
        FROM DateShiftCounts
        OPTION (MAXRECURSION 366);

        IF @DatesWithMultipleShifts > 0
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'MULTIPLE_ACTIVE_SHIFTS',
                'Employee has multiple active/overlapping work-shift assignments covering one or more dates in this period.', @BSPUserID
            );
        END

        IF @DatesWithMissingShifts > 0
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_SHIFT_ASSIGNMENT',
                'Employee has no active work-shift assignment covering one or more dates in this period.', @BSPUserID
            );
        END

        -- If shift assignments are unambiguous, evaluate daily working days with holiday logic
        IF @DatesWithMultipleShifts = 0 AND @DatesWithMissingShifts = 0
        BEGIN
            ;WITH DateSeq AS (
                SELECT @EmpStartDate AS [Dt]
                UNION ALL
                SELECT DATEADD(day, 1, [Dt])
                FROM DateSeq
                WHERE [Dt] < @EmpEndDate
            ),
            DailyEvaluation AS (
                SELECT
                    d.[Dt],
                    ws.[ShiftID],
                    ws.[IsActive] AS [ShiftActive],
                    -- Determine if d.Dt is a shift working day (anchor Monday 1900-01-01)
                    CASE
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 0 AND ws.[IsMonday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 1 AND ws.[IsTuesday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 2 AND ws.[IsWednesday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 3 AND ws.[IsThursday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 4 AND ws.[IsFriday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 5 AND ws.[IsSaturday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 6 AND ws.[IsSunday] = 1 THEN 1
                        ELSE 0
                    END AS [IsShiftWorkDay],
                    h.[HolidayID],
                    h.[IsHalfDay] AS [HolidayIsHalfDay]
                FROM DateSeq d
                JOIN [dbo].[GP_EmployeeShiftAssignments] sa
                    ON sa.[EmployeeID] = @EmployeeID
                   AND sa.[IsActive] = 1
                   AND sa.[EffectiveFrom] <= d.[Dt]
                   AND (sa.[EffectiveTo] IS NULL OR sa.[EffectiveTo] >= d.[Dt])
                JOIN [dbo].[GP_WorkShifts] ws
                    ON ws.[ShiftID] = sa.[ShiftID]
                OUTER APPLY (
                    SELECT TOP 1 h.[HolidayID], h.[IsHalfDay]
                    FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND (
                          h.[HolidayDate] = d.[Dt]
                          OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[Dt]) AND DAY(h.[HolidayDate]) = DAY(d.[Dt]))
                      )
                    ORDER BY CASE WHEN h.[HolidayDate] = d.[Dt] THEN 0 ELSE 1 END, h.[HolidayID]
                ) h
            )
            SELECT
                @InactiveShiftDates = COUNT(CASE WHEN [ShiftActive] = 0 THEN 1 END),
                @CalculatedScheduledDays = CAST(ISNULL(SUM(
                    CASE
                        -- Non-working day under effective shift: contributes 0.0 regardless of holiday
                        WHEN [IsShiftWorkDay] = 0 THEN 0.0
                        -- Working day under shift:
                        WHEN [HolidayID] IS NOT NULL THEN
                            CASE WHEN [HolidayIsHalfDay] = 1 THEN 0.5 ELSE 0.0 END
                        ELSE 1.0
                    END
                ), 0.00) AS DECIMAL(10,2))
            FROM DailyEvaluation
            OPTION (MAXRECURSION 366);

            IF @InactiveShiftDates > 0
            BEGIN
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_WORK_SHIFT',
                    'Assigned work shift for one or more dates is inactive or invalid.', @BSPUserID
                );
            END

            IF @CalculatedScheduledDays <= 0.00
            BEGIN
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'ERROR', 'ZERO_SCHEDULED_DAYS',
                    'Scheduled working days for employee in this period calculated to zero.', @BSPUserID
                );
            END
        END
    END

    -- 4. Check Salary Revision
    DECLARE @SalaryHistoryID BIGINT;
    DECLARE @BasicSalary DECIMAL(18,2);

    SELECT TOP 1
        @SalaryHistoryID = h.[SalaryHistoryID],
        @BasicSalary     = h.[BasicSalary]
    FROM [dbo].[GP_EmployeeSalaryHistory] h
    WHERE h.[EmployeeID] = @EmployeeID
      AND h.[IsActive] = 1
      AND h.[EffectiveFrom] <= @EndDate
      AND (h.[EffectiveTo] IS NULL OR h.[EffectiveTo] >= @StartDate)
    ORDER BY h.[IsCurrent] DESC, h.[EffectiveFrom] DESC, h.[SalaryHistoryID] DESC;

    IF @SalaryHistoryID IS NULL
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_SALARY_STRUCTURE', 'No active salary structure found for employee covering this period.', @BSPUserID
        );
    END
    ELSE IF @BasicSalary <= 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'ZERO_BASIC_SALARY', 'Basic salary in active salary structure is zero or negative.', @BSPUserID
        );
    END

    -- 5. Check Salary Components Calculation Types & Bases
    IF @SalaryHistoryID IS NOT NULL
    BEGIN
        DECLARE @UnsupportedCompCode NVARCHAR(50);
        DECLARE @UnsupportedCalcType NVARCHAR(50);

        SELECT TOP 1
            @UnsupportedCompCode = sc.[ComponentCode],
            @UnsupportedCalcType = ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])
        FROM [dbo].[GP_EmployeeSalaryComponents] esc
        JOIN [dbo].[GP_SalaryComponents] sc ON sc.[SalaryComponentID] = esc.[SalaryComponentID]
        WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
          AND esc.[IsActive] = 1
          AND sc.[IsActive] = 1
          AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @EndDate)
          AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @StartDate)
          AND UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])) NOT IN ('FIXED', 'PERCENTAGE', 'MANUAL');

        IF @UnsupportedCompCode IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'UNSUPPORTED_CALCULATION_TYPE',
                CONCAT('Salary component ', @UnsupportedCompCode, ' uses unsupported calculation type: ', @UnsupportedCalcType, '.'), @BSPUserID
            );
        END

        -- Validate Percentage Base
        DECLARE @InvalidBaseCompCode NVARCHAR(50);
        DECLARE @InvalidBase NVARCHAR(50);

        SELECT TOP 1
            @InvalidBaseCompCode = sc.[ComponentCode],
            @InvalidBase = UPPER(ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase]))
        FROM [dbo].[GP_EmployeeSalaryComponents] esc
        JOIN [dbo].[GP_SalaryComponents] sc ON sc.[SalaryComponentID] = esc.[SalaryComponentID]
        WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
          AND esc.[IsActive] = 1
          AND sc.[IsActive] = 1
          AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @EndDate)
          AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @StartDate)
          AND UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])) = 'PERCENTAGE'
          AND UPPER(ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase])) NOT IN ('BASIC', 'GROSS', 'PENSIONABLE', 'TAXABLE');

        IF @InvalidBaseCompCode IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_PERCENTAGE_BASE',
                CONCAT('Salary component ', @InvalidBaseCompCode, ' uses unsupported percentage base: ', @InvalidBase, '.'), @BSPUserID
            );
        END

        -- Check Negative Net Salary from Configured Fixed Components
        DECLARE @EstFixedEarnings DECIMAL(18,2) = 0.00;
        DECLARE @EstFixedDeductions DECIMAL(18,2) = 0.00;

        SELECT
            @EstFixedEarnings = ISNULL(SUM(CASE
                WHEN sc.[ComponentType] = 'EARNING' AND sc.[AffectsGrossSalary] = 1 THEN
                    CASE WHEN UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])) = 'FIXED'
                         THEN ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]) ELSE 0.00 END
                ELSE 0.00 END), 0.00),
            @EstFixedDeductions = ISNULL(SUM(CASE
                WHEN sc.[ComponentType] = 'DEDUCTION' AND sc.[AffectsNetSalary] = 1 THEN
                    CASE WHEN UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])) = 'FIXED'
                         THEN ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]) ELSE 0.00 END
                ELSE 0.00 END), 0.00)
        FROM [dbo].[GP_EmployeeSalaryComponents] esc
        JOIN [dbo].[GP_SalaryComponents] sc ON sc.[SalaryComponentID] = esc.[SalaryComponentID]
        WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
          AND esc.[IsActive] = 1
          AND sc.[IsActive] = 1
          AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @EndDate)
          AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @StartDate);

        IF (@BasicSalary + @EstFixedEarnings - @EstFixedDeductions) < 0
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'NEGATIVE_NET_SALARY',
                CONCAT('Configured salary deductions exceed earnings, resulting in negative net salary: ', (@BasicSalary + @EstFixedEarnings - @EstFixedDeductions)), @BSPUserID
            );
        END
    END

    -- 6. Check Attendance & Enforce Finalized Attendance
    DECLARE @AttendanceDaysCount INT = 0;
    DECLARE @UnfinalizedAttendanceCount INT = 0;
    DECLARE @OvertimeMinsTotal INT = 0;
    DECLARE @UnapprovedOvertimeMins INT = 0;

    SELECT
        @AttendanceDaysCount       = COUNT(DISTINCT a.[AttendanceDate]),
        @UnfinalizedAttendanceCount = SUM(CASE WHEN a.[IsFinalized] = 0 THEN 1 ELSE 0 END),
        @OvertimeMinsTotal         = ISNULL(SUM(CASE WHEN @ReqAppOT = 1 THEN (CASE WHEN a.[IsFinalized] = 1 THEN a.[OvertimeMinutes] ELSE 0 END) ELSE a.[OvertimeMinutes] END), 0),
        @UnapprovedOvertimeMins    = ISNULL(SUM(CASE WHEN a.[IsFinalized] = 0 AND a.[OvertimeMinutes] > 0 THEN a.[OvertimeMinutes] ELSE 0 END), 0)
    FROM [dbo].[GP_AttendanceRecords] a
    WHERE a.[EmployeeID] = @EmployeeID
      AND a.[AttendanceDate] BETWEEN @StartDate AND @EndDate;

    IF @AttendanceDaysCount = 0
    BEGIN
        IF @MissingAttPolicy IN ('BLOCK', 'BLOCK_EMPLOYEE', 'BLOCK_BATCH')
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_ATTENDANCE_BLOCK', 'No attendance logs recorded. Configured policy blocks payroll processing.', @BSPUserID
            );
        END
        ELSE IF @MissingAttPolicy IN ('DEDUCT_AS_ABSENT', 'MARK_ABSENT')
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'WARNING', 'MISSING_ATTENDANCE_ABSENT', 'No attendance logs recorded. Scheduled days will be marked absent per policy.', @BSPUserID
            );
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'WARNING', 'MISSING_ATTENDANCE_WARN', 'No attendance logs recorded for this period. Standard scheduled working days will apply.', @BSPUserID
            );
        END
    END

    -- Check Pending Attendance Corrections
    DECLARE @PendingCorrectionsCount INT = 0;
    IF OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]', N'U') IS NOT NULL
    BEGIN
        SELECT @PendingCorrectionsCount = COUNT(ac.[AttendanceCorrectionID])
        FROM [dbo].[GP_AttendanceCorrections] ac
        JOIN [dbo].[GP_AttendanceRecords] ar ON ar.[AttendanceRecordID] = ac.[AttendanceRecordID]
        WHERE ac.[EmployeeID] = @EmployeeID
          AND ac.[RequestStatus] IN ('PENDING', 'PENDING_MANAGER', 'PENDING_HR', 'SUBMITTED')
          AND ar.[AttendanceDate] BETWEEN @StartDate AND @EndDate;
    END

    IF @PendingCorrectionsCount > 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'PENDING_ATTENDANCE_CORRECTIONS',
            CONCAT('Employee has ', @PendingCorrectionsCount, ' pending attendance correction request(s) overlapping this payroll period.'), @BSPUserID
        );
    END

    -- Finalized Attendance Enforcement: When required, unfinalized attendance is a blocking ERROR
    IF @ReqAppAtt = 1 AND @UnfinalizedAttendanceCount > 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'UNAPPROVED_ATTENDANCE_EXISTS',
            CONCAT('Attendance approval is required, but employee has ', @UnfinalizedAttendanceCount, ' unfinalized attendance record(s) in this period.'), @BSPUserID
        );
    END

    -- 7. Check Overtime Policy & Configured Component
    IF @ReqAppOT = 1 AND @UnapprovedOvertimeMins > 0 AND (@OtPolicy IS NULL OR @OtPolicy <> 'NONE')
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'UNAPPROVED_OVERTIME',
            CONCAT('Employee has ', @UnapprovedOvertimeMins, ' minutes of overtime on unfinalized attendance record(s). Finalize attendance before calculating payroll.'), @BSPUserID
        );
    END

    IF @OvertimeMinsTotal > 0 AND (@OtPolicy IS NULL OR @OtPolicy <> 'NONE')
    BEGIN
        IF @StdDailyHours IS NULL OR @StdDailyHours <= 0
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_STANDARD_DAILY_HOURS', 'Employee has overtime minutes, but standard daily hours are missing, zero, or invalid in payroll settings.', @BSPUserID
            );
        END

        IF @OtMultiplier IS NULL OR @OtMultiplier <= 0 OR @OtPolicy IS NULL OR @OtPolicy NOT IN ('BASIC_HOURLY', 'GROSS_HOURLY')
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_OVERTIME_POLICY', 'Employee has overtime minutes, but overtime multiplier or calculation policy is not configured.', @BSPUserID
            );
        END

        IF @OtSalaryComponentID IS NULL
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_OVERTIME_COMPONENT', 'Overtime salary component is not configured in payroll settings.', @BSPUserID
            );
        END
        ELSE IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_SalaryComponents]
            WHERE [SalaryComponentID] = @OtSalaryComponentID AND [IsActive] = 1 AND [ComponentType] = 'EARNING'
        )
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_OVERTIME_COMPONENT', 'Configured OvertimeSalaryComponentID is missing, inactive, or not an EARNING component.', @BSPUserID
            );
        END
    END

    -- 8. Check Pending & Approved Leave Requests
    DECLARE @PendingLeavesCount INT = 0;
    SELECT @PendingLeavesCount = COUNT(lr.[LeaveRequestID])
    FROM [dbo].[GP_LeaveRequests] lr
    WHERE lr.[EmployeeID] = @EmployeeID
      AND lr.[IsActive] = 1
      AND lr.[RequestStatus] IN ('PENDING_MANAGER', 'PENDING_HR', 'PENDING')
      AND lr.[StartDate] <= @EndDate
      AND lr.[EndDate] >= @StartDate;

    IF @PendingLeavesCount > 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'PENDING_LEAVE_REQUESTS',
            CONCAT('Employee has ', @PendingLeavesCount, ' unapproved leave request(s) overlapping this payroll period.'), @BSPUserID
        );
    END

    -- Check Leave Types configuration for approved leaves
    DECLARE @InvalidLeaveTypeConfigCount INT = 0;
    DECLARE @HasApprovedUnpaidLeave BIT = 0;

    SELECT
        @InvalidLeaveTypeConfigCount = SUM(CASE WHEN lt.[IsPaid] IS NULL THEN 1 ELSE 0 END),
        @HasApprovedUnpaidLeave = MAX(CASE WHEN lt.[IsPaid] = 0 THEN 1 ELSE 0 END)
    FROM [dbo].[GP_LeaveRequests] lr
    JOIN [dbo].[GP_LeaveTypes] lt ON lt.[LeaveTypeID] = lr.[LeaveTypeID]
    WHERE lr.[EmployeeID] = @EmployeeID
      AND lr.[IsActive] = 1
      AND lr.[RequestStatus] = 'APPROVED'
      AND lr.[StartDate] <= @EndDate
      AND lr.[EndDate] >= @StartDate;

    IF @InvalidLeaveTypeConfigCount > 0
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_LEAVE_TYPE_CONFIG', 'Approved leave request references a leave type missing IsPaid classification.', @BSPUserID
        );
    END

    IF @HasApprovedUnpaidLeave = 1
    BEGIN
        IF @UnpaidPolicy IS NULL OR @UnpaidPolicy NOT IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS')
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'MISSING_UNPAID_LEAVE_POLICY', 'Employee has approved unpaid leave, but unpaid leave deduction policy is not configured.', @BSPUserID
            );
        END

        IF @UnpaidSalaryComponentID IS NULL
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_UNPAID_LEAVE_COMPONENT', 'Unpaid leave salary component is not configured in payroll settings.', @BSPUserID
            );
        END
        ELSE IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_SalaryComponents]
            WHERE [SalaryComponentID] = @UnpaidSalaryComponentID AND [IsActive] = 1 AND [ComponentType] = 'DEDUCTION'
        )
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'INVALID_UNPAID_LEAVE_COMPONENT', 'Configured UnpaidLeaveSalaryComponentID is missing, inactive, or not a DEDUCTION component.', @BSPUserID
            );
        END
    END

    -- 9. Check if Payroll Already Finalized
    DECLARE @IsFinalized BIT = 0;
    SELECT @IsFinalized = r.[IsFinalized]
    FROM [dbo].[GP_PayrollRecords] r
    WHERE r.[PayrollPeriodID] = @PayrollPeriodID AND r.[EmployeeID] = @EmployeeID;

    IF @IsFinalized = 1
    BEGIN
        INSERT INTO [dbo].[GP_PayrollValidationResults] (
            [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
        ) VALUES (
            @PayrollPeriodID, @EmployeeID, 'ERROR', 'ALREADY_FINALIZED',
            'Payroll record is already finalized and locked.', @BSPUserID
        );
    END

    -- 10. Determine Employee Readiness Status
    DECLARE @ReadinessStatus NVARCHAR(50) = 'READY';
    DECLARE @BlockingReason NVARCHAR(500) = NULL;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] = 'MISSING_PAYROLL_SETTINGS')
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_MISSING_PAYROLL_SETTINGS';
        SET @BlockingReason = 'No active organizational payroll policy is configured.';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] IN ('MISSING_SALARY_STRUCTURE', 'ZERO_BASIC_SALARY'))
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_MISSING_SALARY';
        SET @BlockingReason = 'No active salary structure or valid basic salary found.';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] IN ('MISSING_SHIFT_ASSIGNMENT', 'INVALID_WORK_SHIFT'))
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_MISSING_SHIFT';
        SET @BlockingReason = 'Missing or invalid work shift assignment during payroll period.';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] = 'PENDING_ATTENDANCE_CORRECTIONS')
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_PENDING_ATTENDANCE_CORRECTION';
        SET @BlockingReason = 'Pending attendance correction request(s) must be approved or rejected.';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] = 'PENDING_LEAVE_REQUESTS')
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_PENDING_LEAVE';
        SET @BlockingReason = 'Pending leave request(s) must be approved or rejected.';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] IN ('MISSING_ATTENDANCE_BLOCK', 'UNAPPROVED_ATTENDANCE_EXISTS'))
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_MISSING_ATTENDANCE';
        SET @BlockingReason = 'Attendance logs are missing or unapproved, blocking calculation per policy.';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [ValidationCode] IN ('AMBIGUOUS_PAYROLL_SETTINGS', 'INVALID_PAYROLL_SETTINGS', 'MULTIPLE_ACTIVE_SHIFTS', 'ZERO_SCHEDULED_DAYS', 'UNSUPPORTED_CALCULATION_TYPE', 'INVALID_PERCENTAGE_BASE', 'INVALID_OVERTIME_COMPONENT', 'INVALID_UNPAID_LEAVE_COMPONENT', 'INVALID_LEAVE_TYPE_CONFIG'))
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_INVALID_CONFIGURATION';
        SELECT TOP 1 @BlockingReason = [Message] FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [Severity] = 'ERROR';
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [Severity] = 'ERROR')
    BEGIN
        SET @ReadinessStatus = 'BLOCKED_OTHER';
        SELECT TOP 1 @BlockingReason = [Message] FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [Severity] = 'ERROR';
    END

    UPDATE [dbo].[GP_PayrollRecords]
    SET [ReadinessStatus] = @ReadinessStatus,
        [BlockingReason]  = @BlockingReason
    WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID;

    IF @ReturnSummary = 1
    BEGIN
        -- Return Validation Summary
        SELECT
            @PayrollPeriodID AS [PayrollPeriodID],
            @EmployeeID      AS [EmployeeID],
            ISNULL(SUM(CASE WHEN [Severity] = 'ERROR' AND [IsResolved] = 0 THEN 1 ELSE 0 END), 0)   AS [ErrorCount],
            ISNULL(SUM(CASE WHEN [Severity] = 'WARNING' AND [IsResolved] = 0 THEN 1 ELSE 0 END), 0) AS [WarningCount],
            CASE
                WHEN SUM(CASE WHEN [Severity] = 'ERROR' AND [IsResolved] = 0 THEN 1 ELSE 0 END) > 0 THEN 'ERROR'
                WHEN SUM(CASE WHEN [Severity] = 'WARNING' AND [IsResolved] = 0 THEN 1 ELSE 0 END) > 0 THEN 'WARNING'
                ELSE 'VALID'
            END AS [OverallStatus],
            @ReadinessStatus AS [ReadinessStatus],
            @BlockingReason  AS [BlockingReason]
        FROM [dbo].[GP_PayrollValidationResults]
        WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID;
    END
END
GO
PRINT '  + Created procedure dbo.ValidateEmployeePayroll';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.ProcessEmployeePayroll
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessEmployeePayroll]
    @PayrollPeriodID             INT,
    @EmployeeID                  INT,
    @ScheduledWorkingDaysOverride DECIMAL(10,2) = NULL,
    @BSPUserID                   NVARCHAR(100),
    @ReturnRecord                BIT           = 1,
    @PayrollRecordIDOutput       BIGINT        = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
        THROW 59006, 'Valid positive EmployeeID is required.', 1;

    IF @BSPUserID IS NULL
        THROW 59002, 'User context (BSPUserID) is required.', 1;

    -- Concurrency & Transaction Management (supports nesting safely)
    DECLARE @TranCountInit INT = @@TRANCOUNT;
    DECLARE @TranStartedHere BIT = 0;

    IF @TranCountInit = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @TranStartedHere = 1;
    END
    ELSE
    BEGIN
        SAVE TRANSACTION Tran_ProcessEmployeePayroll;
    END

    BEGIN TRY
        -- 1. Period State Check with Concurrency Lock
        DECLARE @StartDate DATE, @EndDate DATE, @PeriodStatus NVARCHAR(50);
        SELECT
            @StartDate    = p.[StartDate],
            @EndDate      = p.[EndDate],
            @PeriodStatus = UPPER(ISNULL(p.[Status], p.[PeriodStatus]))
        FROM [dbo].[GP_PayrollPeriods] p WITH (UPDLOCK, HOLDLOCK)
        WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

        IF @StartDate IS NULL
            THROW 59003, 'Payroll period record not found.', 1;

        IF @PeriodStatus = 'FINALIZED'
            THROW 59004, 'Payroll period is finalized and immutable. Processing is prohibited.', 1;

        IF @PeriodStatus NOT IN ('OPEN', 'PROCESSING', 'REVIEWED')
            THROW 59005, 'Payroll period must be in OPEN, PROCESSING, or REVIEWED status to calculate payroll.', 1;

        -- 2. Concurrency Lock & Check Existing Record Immutability
        DECLARE @ExistingRecordID BIGINT = NULL;
        DECLARE @IsRecordFinalized BIT = 0;

        SELECT
            @ExistingRecordID  = r.[PayrollRecordID],
            @IsRecordFinalized = r.[IsFinalized]
        FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
        WHERE r.[PayrollPeriodID] = @PayrollPeriodID AND r.[EmployeeID] = @EmployeeID;

        IF @IsRecordFinalized = 1
            THROW 59009, 'Payroll record is already finalized and cannot be recalculated.', 1;

        -- 3. Retrieve Active Salary Structure
        DECLARE @SalaryHistoryID BIGINT = NULL;
        DECLARE @BasicSalary DECIMAL(18,2) = 0.00;

        SELECT TOP 1
            @SalaryHistoryID = h.[SalaryHistoryID],
            @BasicSalary     = ISNULL(h.[BasicSalary], 0.00)
        FROM [dbo].[GP_EmployeeSalaryHistory] h
        WHERE h.[EmployeeID] = @EmployeeID
          AND h.[IsActive] = 1
          AND h.[EffectiveFrom] <= @EndDate
          AND (h.[EffectiveTo] IS NULL OR h.[EffectiveTo] >= @StartDate)
        ORDER BY h.[IsCurrent] DESC, h.[EffectiveFrom] DESC, h.[SalaryHistoryID] DESC;

        -- 4. Execute Pre-Processing Validation
        EXEC dbo.ValidateEmployeePayroll
            @PayrollPeriodID = @PayrollPeriodID,
            @EmployeeID      = @EmployeeID,
            @BSPUserID       = @BSPUserID,
            @ReturnSummary   = 0;

        -- Check if any blocking ERROR exists (excluding NEGATIVE_NET_SALARY which evaluates full line items)
        DECLARE @BlockerErrorCount INT = 0;
        DECLARE @FirstErrorMessage NVARCHAR(500) = NULL;

        SELECT
            @BlockerErrorCount = COUNT(*),
            @FirstErrorMessage = MIN([Message])
        FROM [dbo].[GP_PayrollValidationResults]
        WHERE [PayrollPeriodID] = @PayrollPeriodID
          AND [EmployeeID] = @EmployeeID
          AND [Severity] = 'ERROR'
          AND [ValidationCode] <> 'NEGATIVE_NET_SALARY'
          AND [IsResolved] = 0;

        IF @BlockerErrorCount > 0
        BEGIN
            -- Update or insert record in ERROR state so it can be tracked and resolved
            IF @ExistingRecordID IS NOT NULL
            BEGIN
                UPDATE [dbo].[GP_PayrollRecords]
                SET [ValidationStatus] = 'ERROR',
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy] = @BSPUserID
                WHERE [PayrollRecordID] = @ExistingRecordID;
            END
            ELSE
            BEGIN
                INSERT INTO [dbo].[GP_PayrollRecords] (
                    [PayrollPeriodID], [EmployeeID], [SalaryHistoryID], [BasicSalary],
                    [ScheduledWorkingDays], [WorkedDays], [PaidLeaveDays], [UnpaidLeaveDays],
                    [AbsentDays], [OvertimeMinutes], [OvertimeAmount], [TotalEarnings],
                    [AllowanceTotal], [DeductionTotal], [EmployeeContributionTotal],
                    [EmployerContributionTotal], [GrossSalary], [TaxableEarnings],
                    [PensionableEarnings], [NetSalary], [EmployerPayrollCost],
                    [PayrollStatus], [ValidationStatus], [CalculationVersion],
                    [ProcessedDate], [ProcessedBy], [CreatedDate], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, @SalaryHistoryID, ISNULL(@BasicSalary, 0.00),
                    0.00, 0.00, 0.00, 0.00,
                    0.00, 0, 0.00, 0.00,
                    0.00, 0.00, 0.00,
                    0.00, 0.00, 0.00,
                    0.00, 0.00, 0.00,
                    'DRAFT', 'ERROR', 1,
                    GETDATE(), @BSPUserID, GETDATE(), @BSPUserID
                );
            END;

            IF @TranStartedHere = 1
            BEGIN
                COMMIT TRANSACTION;
                SET @TranStartedHere = 0;
            END;
            SET @FirstErrorMessage = COALESCE(@FirstErrorMessage, N'Processing blocked due to unresolved validation errors.');
            THROW 59010, @FirstErrorMessage, 1;
        END

        IF @SalaryHistoryID IS NULL OR @BasicSalary <= 0
            THROW 59008, 'Employee does not have an active salary configuration with positive basic salary.', 1;

        -- 5. Retrieve Organizational Payroll Policy / Settings (Single Active Policy Guaranteed)
        DECLARE @SettingID INT = NULL;
        DECLARE @StandardDailyHours DECIMAL(5,2) = NULL;
        DECLARE @OvertimeMultiplier DECIMAL(5,2) = NULL;
        DECLARE @OvertimePolicy NVARCHAR(50) = NULL;
        DECLARE @UnpaidLeavePolicy NVARCHAR(50) = NULL;
        DECLARE @MissingAttendancePolicy NVARCHAR(50) = NULL;
        DECLARE @RequireApprovedAttendance BIT = 1;
        DECLARE @RequireApprovedOvertime BIT = 1;
        DECLARE @OvertimeSalaryComponentID INT = NULL;
        DECLARE @UnpaidLeaveSalaryComponentID INT = NULL;
        DECLARE @OvertimeMinimumMinutes INT = 0;
        DECLARE @OvertimeRoundingMethod NVARCHAR(50) = 'NONE';
        DECLARE @OvertimeRoundingIntervalMinutes INT = 1;
        DECLARE @HolidayOvertimeMultiplier DECIMAL(5,2) = 2.00;
        DECLARE @RestDayOvertimeMultiplier DECIMAL(5,2) = 1.50;
        DECLARE @CurrencyRoundingScale INT = 2;
        DECLARE @CurrencyRoundingMethod NVARCHAR(50) = 'AWAY_FROM_ZERO';
        DECLARE @EnableEpfEtf BIT = 1;
        DECLARE @EmployeeEpfRate DECIMAL(5,2) = 8.00;
        DECLARE @EmployerEpfRate DECIMAL(5,2) = 12.00;
        DECLARE @EmployerEtfRate DECIMAL(5,2) = 3.00;
        DECLARE @EmployeeEpfComponentID INT = NULL;
        DECLARE @EmployerEpfComponentID INT = NULL;
        DECLARE @EmployerEtfComponentID INT = NULL;

        SELECT TOP 1
            @SettingID                     = s.[SettingID],
            @StandardDailyHours            = s.[StandardDailyHours],
            @OvertimeMultiplier            = s.[OvertimeMultiplier],
            @OvertimePolicy                = UPPER(LTRIM(RTRIM(s.[OvertimeCalculationPolicy]))),
            @UnpaidLeavePolicy             = UPPER(LTRIM(RTRIM(s.[UnpaidLeaveCalculationPolicy]))),
            @MissingAttendancePolicy       = UPPER(LTRIM(RTRIM(s.[MissingAttendancePolicy]))),
            @RequireApprovedAttendance     = s.[RequireApprovedAttendance],
            @RequireApprovedOvertime       = s.[RequireApprovedOvertime],
            @OvertimeSalaryComponentID     = s.[OvertimeSalaryComponentID],
            @UnpaidLeaveSalaryComponentID  = s.[UnpaidLeaveSalaryComponentID],
            @OvertimeMinimumMinutes        = ISNULL(s.[OvertimeMinimumMinutes], 0),
            @OvertimeRoundingMethod        = UPPER(LTRIM(RTRIM(ISNULL(s.[OvertimeRoundingMethod], 'NONE')))),
            @OvertimeRoundingIntervalMinutes = CASE WHEN ISNULL(s.[OvertimeRoundingIntervalMinutes], 1) <= 0 THEN 1 ELSE s.[OvertimeRoundingIntervalMinutes] END,
            @HolidayOvertimeMultiplier     = ISNULL(s.[HolidayOvertimeMultiplier], 2.00),
            @RestDayOvertimeMultiplier     = ISNULL(s.[RestDayOvertimeMultiplier], 1.50),
            @CurrencyRoundingScale         = ISNULL(s.[CurrencyRoundingScale], 2),
            @CurrencyRoundingMethod        = UPPER(LTRIM(RTRIM(ISNULL(s.[CurrencyRoundingMethod], 'AWAY_FROM_ZERO')))),
            @EnableEpfEtf                  = ISNULL(s.[EnableEpfEtf], 1),
            @EmployeeEpfRate               = ISNULL(s.[EmployeeEpfRate], 8.00),
            @EmployerEpfRate               = ISNULL(s.[EmployerEpfRate], 12.00),
            @EmployerEtfRate               = ISNULL(s.[EmployerEtfRate], 3.00),
            @EmployeeEpfComponentID        = s.[EmployeeEpfComponentID],
            @EmployerEpfComponentID        = s.[EmployerEpfComponentID],
            @EmployerEtfComponentID        = s.[EmployerEtfComponentID]
        FROM [dbo].[GP_PayrollSettings] s
        WHERE s.[IsActive] = 1;

        -- Notice: Never assume eight working hours; keep @StandardDailyHours as NULL if not configured.

        -- 6. Calculate Scheduled Working Days (Per-Date Shift Resolution & Holiday Awareness)
        DECLARE @ScheduledDays DECIMAL(10,2) = 0.00;

        IF @ScheduledWorkingDaysOverride IS NOT NULL AND @ScheduledWorkingDaysOverride > 0
        BEGIN
            SET @ScheduledDays = @ScheduledWorkingDaysOverride;
        END
        ELSE
        BEGIN
            DECLARE @EmpHireDate DATE, @EmpTermDate DATE;
            SELECT
                @EmpHireDate = ISNULL([HireDate], CAST([CreatedDate] AS DATE)),
                @EmpTermDate = [TerminationDate]
            FROM [dbo].[GP_Employees]
            WHERE [EmployeeID] = @EmployeeID;

            DECLARE @EmpCalcStart DATE = CASE WHEN @EmpHireDate > @StartDate THEN @EmpHireDate ELSE @StartDate END;
            DECLARE @EmpCalcEnd DATE = CASE WHEN @EmpTermDate IS NOT NULL AND @EmpTermDate < @EndDate THEN @EmpTermDate ELSE @EndDate END;

            IF @EmpCalcStart <= @EmpCalcEnd
            BEGIN
                ;WITH DateRange AS (
                    SELECT @EmpCalcStart AS [Dt]
                    UNION ALL
                    SELECT DATEADD(day, 1, [Dt])
                    FROM DateRange
                    WHERE [Dt] < @EmpCalcEnd
                ),
                DailyShiftEval AS (
                    SELECT
                        d.[Dt],
                        ws.[ShiftID],
                        CASE
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 0 AND ws.[IsMonday] = 1 THEN 1
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 1 AND ws.[IsTuesday] = 1 THEN 1
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 2 AND ws.[IsWednesday] = 1 THEN 1
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 3 AND ws.[IsThursday] = 1 THEN 1
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 4 AND ws.[IsFriday] = 1 THEN 1
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 5 AND ws.[IsSaturday] = 1 THEN 1
                            WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 6 AND ws.[IsSunday] = 1 THEN 1
                            ELSE 0
                        END AS [IsShiftWorkDay],
                        h.[HolidayID],
                        h.[IsHalfDay] AS [HolidayIsHalfDay]
                    FROM DateRange d
                    JOIN [dbo].[GP_EmployeeShiftAssignments] sa
                        ON sa.[EmployeeID] = @EmployeeID
                       AND sa.[IsActive] = 1
                       AND sa.[EffectiveFrom] <= d.[Dt]
                       AND (sa.[EffectiveTo] IS NULL OR sa.[EffectiveTo] >= d.[Dt])
                    JOIN [dbo].[GP_WorkShifts] ws
                        ON ws.[ShiftID] = sa.[ShiftID] AND ws.[IsActive] = 1
                    OUTER APPLY (
                        SELECT TOP 1 h.[HolidayID], h.[IsHalfDay]
                        FROM [dbo].[GP_Holidays] h
                        WHERE h.[IsActive] = 1
                          AND (
                              h.[HolidayDate] = d.[Dt]
                              OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[Dt]) AND DAY(h.[HolidayDate]) = DAY(d.[Dt]))
                          )
                        ORDER BY CASE WHEN h.[HolidayDate] = d.[Dt] THEN 0 ELSE 1 END, h.[HolidayID]
                    ) h
                )
                SELECT @ScheduledDays = CAST(ISNULL(SUM(
                    CASE
                        -- Non-working day under shift contributes 0.0 regardless of holiday
                        WHEN [IsShiftWorkDay] = 0 THEN 0.0
                        -- Shift working day reduced by holiday
                        WHEN [HolidayID] IS NOT NULL THEN
                            CASE WHEN [HolidayIsHalfDay] = 1 THEN 0.5 ELSE 0.0 END
                        ELSE 1.0
                    END
                ), 0.00) AS DECIMAL(10,2))
                FROM DailyShiftEval
                OPTION (MAXRECURSION 366);
            END

            IF @ScheduledDays <= 0.00
                THROW 59013, 'Scheduled working days for employee calculated to zero or could not be determined.', 1;
        END

        -- 7. Calculate Approved Leaves (Shift and Holiday Aware)
        DECLARE @PaidLeaveDays DECIMAL(10,2) = 0.00;
        DECLARE @UnpaidLeaveDays DECIMAL(10,2) = 0.00;

        ;WITH ApprovedLeaves AS (
            SELECT
                lr.[LeaveRequestID],
                CASE WHEN lr.[StartDate] < @StartDate THEN @StartDate ELSE lr.[StartDate] END AS [EffStart],
                CASE WHEN lr.[EndDate] > @EndDate THEN @EndDate ELSE lr.[EndDate] END AS [EffEnd],
                lr.[IsHalfDay],
                lt.[IsPaid]
            FROM [dbo].[GP_LeaveRequests] lr
            JOIN [dbo].[GP_LeaveTypes] lt ON lt.[LeaveTypeID] = lr.[LeaveTypeID]
            WHERE lr.[EmployeeID] = @EmployeeID
              AND lr.[IsActive] = 1
              AND lr.[RequestStatus] = 'APPROVED'
              AND lr.[StartDate] <= @EndDate
              AND lr.[EndDate] >= @StartDate
        ),
        LeaveCalendar AS (
            SELECT [LeaveRequestID], [EffStart] AS [LeaveDate], [EffEnd], [IsHalfDay], [IsPaid]
            FROM ApprovedLeaves
            UNION ALL
            SELECT [LeaveRequestID], DATEADD(day, 1, [LeaveDate]), [EffEnd], [IsHalfDay], [IsPaid]
            FROM LeaveCalendar
            WHERE [LeaveDate] < [EffEnd]
        ),
        LeaveDailyEval AS (
            SELECT
                lc.[LeaveRequestID],
                lc.[LeaveDate],
                lc.[IsHalfDay],
                lc.[IsPaid],
                CASE
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 0 AND ws.[IsMonday] = 1 THEN 1
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 1 AND ws.[IsTuesday] = 1 THEN 1
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 2 AND ws.[IsWednesday] = 1 THEN 1
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 3 AND ws.[IsThursday] = 1 THEN 1
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 4 AND ws.[IsFriday] = 1 THEN 1
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 5 AND ws.[IsSaturday] = 1 THEN 1
                    WHEN ((DATEDIFF(day, '1900-01-01', lc.[LeaveDate]) % 7) + 7) % 7 = 6 AND ws.[IsSunday] = 1 THEN 1
                    ELSE 0
                END AS [IsShiftWorkDay],
                h.[HolidayID],
                h.[IsHalfDay] AS [HolidayIsHalfDay]
            FROM LeaveCalendar lc
            LEFT JOIN [dbo].[GP_EmployeeShiftAssignments] sa
                ON sa.[EmployeeID] = @EmployeeID
               AND sa.[IsActive] = 1
               AND sa.[EffectiveFrom] <= lc.[LeaveDate]
               AND (sa.[EffectiveTo] IS NULL OR sa.[EffectiveTo] >= lc.[LeaveDate])
            LEFT JOIN [dbo].[GP_WorkShifts] ws
                ON ws.[ShiftID] = sa.[ShiftID] AND ws.[IsActive] = 1
            OUTER APPLY (
                SELECT TOP 1 h.[HolidayID], h.[IsHalfDay]
                FROM [dbo].[GP_Holidays] h
                WHERE h.[IsActive] = 1
                  AND (
                      h.[HolidayDate] = lc.[LeaveDate]
                      OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(lc.[LeaveDate]) AND DAY(h.[HolidayDate]) = DAY(lc.[LeaveDate]))
                  )
                ORDER BY CASE WHEN h.[HolidayDate] = lc.[LeaveDate] THEN 0 ELSE 1 END, h.[HolidayID]
            ) h
        )
        SELECT
            @PaidLeaveDays = CAST(ISNULL(SUM(
                CASE WHEN [IsPaid] = 1 AND [IsShiftWorkDay] = 1 THEN
                    CASE
                        WHEN [HolidayID] IS NOT NULL AND [HolidayIsHalfDay] = 0 THEN 0.0
                        WHEN [HolidayID] IS NOT NULL AND [HolidayIsHalfDay] = 1 THEN 0.5
                        WHEN [IsHalfDay] = 1 THEN 0.5
                        ELSE 1.0
                    END
                ELSE 0.0 END
            ), 0.00) AS DECIMAL(10,2)),
            @UnpaidLeaveDays = CAST(ISNULL(SUM(
                CASE WHEN [IsPaid] = 0 AND [IsShiftWorkDay] = 1 THEN
                    CASE
                        WHEN [HolidayID] IS NOT NULL AND [HolidayIsHalfDay] = 0 THEN 0.0
                        WHEN [HolidayID] IS NOT NULL AND [HolidayIsHalfDay] = 1 THEN 0.5
                        WHEN [IsHalfDay] = 1 THEN 0.5
                        ELSE 1.0
                    END
                ELSE 0.0 END
            ), 0.00) AS DECIMAL(10,2))
        FROM LeaveDailyEval
        OPTION (MAXRECURSION 366);

        -- 8. Calculate Attendance Metrics (Deduplicated by AttendanceDate, Enforcing Finalized Condition)
        DECLARE @WorkedDays DECIMAL(10,2) = 0.00;
        DECLARE @AbsentDays DECIMAL(10,2) = 0.00;
        DECLARE @OvertimeMinutes INT = 0;
        DECLARE @AttendanceLogCount INT = 0;

        ;WITH DailyAttendance AS (
            SELECT
                a.[AttendanceDate],
                MAX(a.[AttendanceStatus]) AS [AttendanceStatus],
                MAX(CASE WHEN @RequireApprovedOvertime = 1 THEN
                        CASE WHEN a.[IsFinalized] = 1 THEN a.[OvertimeMinutes] ELSE 0 END
                    ELSE a.[OvertimeMinutes] END) AS [DailyOvertimeMinutes]
            FROM [dbo].[GP_AttendanceRecords] a
            WHERE a.[EmployeeID] = @EmployeeID
              AND a.[AttendanceDate] BETWEEN @StartDate AND @EndDate
              AND (
                  (@RequireApprovedAttendance = 1 AND a.[IsFinalized] = 1)
                  OR
                  (@RequireApprovedAttendance = 0 AND (a.[IsFinalized] = 1 OR a.[ProcessingStatus] = 'PROCESSED'))
              )
            GROUP BY a.[AttendanceDate]
        )
        SELECT
            @AttendanceLogCount = COUNT(*),
            @WorkedDays = CAST(ISNULL(SUM(CASE
                WHEN [AttendanceStatus] IN ('PRESENT', 'LATE', 'EARLY_DEPARTURE', 'LATE_AND_EARLY') THEN 1.0
                WHEN [AttendanceStatus] = 'HALF_DAY' THEN 0.5
                ELSE 0.0
            END), 0.00) AS DECIMAL(10,2)),
            @AbsentDays = CAST(ISNULL(SUM(CASE WHEN [AttendanceStatus] = 'ABSENT' THEN 1.0 ELSE 0.0 END), 0.00) AS DECIMAL(10,2)),
            @OvertimeMinutes = ISNULL(SUM([DailyOvertimeMinutes]), 0)
        FROM DailyAttendance;

        -- Apply Missing Attendance Policy if no attendance records exist
        IF @AttendanceLogCount = 0
        BEGIN
            IF @MissingAttendancePolicy IN ('DEDUCT_AS_ABSENT', 'MARK_ABSENT')
            BEGIN
                SET @WorkedDays = 0.00;
                SET @AbsentDays = @ScheduledDays - @PaidLeaveDays;
                IF @AbsentDays < 0.00 SET @AbsentDays = 0.00;
            END
            ELSE -- WARN_FULL_ATTENDANCE / IGNORE_WITH_WARNING
            BEGIN
                SET @WorkedDays = @ScheduledDays - @PaidLeaveDays - @UnpaidLeaveDays;
                IF @WorkedDays < 0.00 SET @WorkedDays = 0.00;
                SET @AbsentDays = 0.00;
            END
        END

        -- 9. Calculate Unpaid Leave Deduction & Overtime Amount
        DECLARE @DailyRate DECIMAL(18,4);
        IF @UnpaidLeavePolicy = 'BASIC_FIXED_30_DAYS'
        BEGIN
            SET @DailyRate = ROUND(@BasicSalary / 30.00, 4);
        END
        ELSE IF @UnpaidLeavePolicy = 'BASIC_CALENDAR_DAYS'
        BEGIN
            DECLARE @PeriodCalDays INT = DATEDIFF(day, @StartDate, @EndDate) + 1;
            SET @DailyRate = ROUND(@BasicSalary / NULLIF(@PeriodCalDays, 0), 4);
        END
        ELSE -- BASIC_SCHEDULED_DAYS or default
        BEGIN
            SET @DailyRate = ROUND(@BasicSalary / NULLIF(@ScheduledDays, 0), 4);
        END

        DECLARE @UnpaidLeaveDeduction DECIMAL(18,2) = 0.00;
        IF @UnpaidLeaveDays > 0 AND @UnpaidLeavePolicy <> 'NONE'
        BEGIN
            SET @UnpaidLeaveDeduction = ROUND(@DailyRate * @UnpaidLeaveDays, 2);
        END

        -- Overtime minutes adjustment & rounding
        IF @OvertimeMinutes < @OvertimeMinimumMinutes
        BEGIN
            SET @OvertimeMinutes = 0;
        END
        ELSE IF @OvertimeRoundingMethod <> 'NONE' AND @OvertimeRoundingIntervalMinutes > 1
        BEGIN
            IF @OvertimeRoundingMethod = 'FLOOR'
                SET @OvertimeMinutes = (@OvertimeMinutes / @OvertimeRoundingIntervalMinutes) * @OvertimeRoundingIntervalMinutes;
            ELSE IF @OvertimeRoundingMethod = 'CEILING'
                SET @OvertimeMinutes = ((@OvertimeMinutes + @OvertimeRoundingIntervalMinutes - 1) / @OvertimeRoundingIntervalMinutes) * @OvertimeRoundingIntervalMinutes;
            ELSE IF @OvertimeRoundingMethod = 'NEAREST'
                SET @OvertimeMinutes = ((@OvertimeMinutes + (@OvertimeRoundingIntervalMinutes / 2)) / @OvertimeRoundingIntervalMinutes) * @OvertimeRoundingIntervalMinutes;
        END

        IF @OvertimeMinutes > 0 AND (@StandardDailyHours IS NULL OR @StandardDailyHours <= 0)
        BEGIN
            THROW 59010, 'Employee has overtime minutes, but standard daily hours are missing, zero, or invalid in payroll settings.', 1;
        END

        DECLARE @HourlyRate DECIMAL(18,4) = 0.0000;
        DECLARE @OvertimeHours DECIMAL(18,4) = ROUND(CAST(@OvertimeMinutes AS DECIMAL(18,4)) / 60.0, 4);
        DECLARE @OvertimeAmount DECIMAL(18,2) = 0.00;

        -- 10. Table Variable for Item Breakdown Snapshots
        DECLARE @Items TABLE (
            [ItemIdx]               INT IDENTITY(1,1) PRIMARY KEY,
            [SalaryComponentID]     INT NOT NULL,
            [ComponentCode]         NVARCHAR(50) NOT NULL,
            [ComponentName]         NVARCHAR(150) NOT NULL,
            [ComponentType]         NVARCHAR(50) NOT NULL,
            [CalculationType]       NVARCHAR(50) NOT NULL,
            [PercentageBase]        NVARCHAR(50) NOT NULL,
            [ConfiguredValue]       DECIMAL(18,4) NOT NULL,
            [CalculationBaseAmount] DECIMAL(18,2) NOT NULL,
            [CalculatedAmount]      DECIMAL(18,2) NOT NULL,
            [CalculationOrder]      INT NOT NULL,
            [Taxable]               BIT NOT NULL,
            [Pensionable]           BIT NOT NULL,
            [IsEpfEligible]         BIT NOT NULL,
            [IsEtfEligible]         BIT NOT NULL,
            [GrossAffecting]        BIT NOT NULL,
            [NetAffecting]          BIT NOT NULL,
            [EmployerContribution]  BIT NOT NULL,
            [ManualAdjustment]      BIT NOT NULL,
            [RequiresManualEntry]   BIT NOT NULL,
            [Remarks]               NVARCHAR(500) NULL
        );

        -- Running accumulation bases for percentage components
        DECLARE @CurrentGross DECIMAL(18,2) = @BasicSalary;
        DECLARE @CurrentTaxable DECIMAL(18,2) = @BasicSalary;
        DECLARE @CurrentPensionable DECIMAL(18,2) = @BasicSalary;

        -- Load Employee Assigned Components sorted by CalculationOrder
        DECLARE @CompID INT, @CompCode NVARCHAR(50), @CompName NVARCHAR(150), @CompType NVARCHAR(50),
                @CalcType NVARCHAR(50), @PctBase NVARCHAR(50), @CfgVal DECIMAL(18,4), @CalcOrder INT,
                @IsTax BIT, @IsPen BIT, @IsEpfElig BIT, @IsEtfElig BIT, @GrossAff BIT, @NetAff BIT;

        DECLARE compCursor CURSOR LOCAL FAST_FORWARD FOR
            SELECT
                sc.[SalaryComponentID],
                sc.[ComponentCode],
                sc.[ComponentName],
                sc.[ComponentType],
                ISNULL(esc.[OverrideCalculationType], sc.[CalculationType]) AS [CalculationType],
                UPPER(ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase])) AS [PercentageBase],
                CASE
                    WHEN UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])) = 'PERCENTAGE'
                         THEN ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage])
                    ELSE ISNULL(esc.[OverrideAmount], sc.[DefaultAmount])
                END AS [ConfiguredValue],
                sc.[CalculationOrder],
                sc.[IsTaxable],
                sc.[IsPensionable],
                ISNULL(sc.[IsEpfEligible], sc.[IsPensionable]),
                ISNULL(sc.[IsEtfEligible], sc.[IsPensionable]),
                sc.[AffectsGrossSalary],
                sc.[AffectsNetSalary]
            FROM [dbo].[GP_EmployeeSalaryComponents] esc
            JOIN [dbo].[GP_SalaryComponents] sc
                ON sc.[SalaryComponentID] = esc.[SalaryComponentID]
            WHERE esc.[SalaryHistoryID] = @SalaryHistoryID
              AND esc.[IsActive] = 1
              AND sc.[IsActive] = 1
              AND sc.[SalaryComponentID] NOT IN (
                  ISNULL(@OvertimeSalaryComponentID, -1),
                  ISNULL(@UnpaidLeaveSalaryComponentID, -1),
                  CASE WHEN @EnableEpfEtf = 1 THEN ISNULL(@EmployeeEpfComponentID, -1) ELSE -1 END,
                  CASE WHEN @EnableEpfEtf = 1 THEN ISNULL(@EmployerEpfComponentID, -1) ELSE -1 END,
                  CASE WHEN @EnableEpfEtf = 1 THEN ISNULL(@EmployerEtfComponentID, -1) ELSE -1 END
              )
              AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @EndDate)
              AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @StartDate)
            ORDER BY sc.[CalculationOrder], sc.[SalaryComponentID];

        OPEN compCursor;
        FETCH NEXT FROM compCursor INTO
            @CompID, @CompCode, @CompName, @CompType, @CalcType, @PctBase, @CfgVal,
            @CalcOrder, @IsTax, @IsPen, @IsEpfElig, @IsEtfElig, @GrossAff, @NetAff;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            DECLARE @ItemCalcAmount DECIMAL(18,2) = 0.00;
            DECLARE @ItemBaseAmount DECIMAL(18,2) = 0.00;

            IF @CalcType = 'FIXED' OR @CalcType = 'MANUAL'
            BEGIN
                SET @ItemCalcAmount = ROUND(@CfgVal, 2);
                SET @ItemBaseAmount = @ItemCalcAmount;
            END
            ELSE IF @CalcType = 'PERCENTAGE'
            BEGIN
                IF @PctBase = 'GROSS'
                    SET @ItemBaseAmount = @CurrentGross;
                ELSE IF @PctBase = 'PENSIONABLE'
                    SET @ItemBaseAmount = @CurrentPensionable;
                ELSE IF @PctBase = 'TAXABLE'
                    SET @ItemBaseAmount = @CurrentTaxable;
                ELSE -- BASIC
                    SET @ItemBaseAmount = @BasicSalary;

                SET @ItemCalcAmount = ROUND(@ItemBaseAmount * (@CfgVal / 100.00), 2);
            END

            -- Accumulate running totals for subsequent ordered percentage calculations
            IF @CompType = 'EARNING'
            BEGIN
                IF @GrossAff = 1 SET @CurrentGross = @CurrentGross + @ItemCalcAmount;
                IF @IsTax = 1 SET @CurrentTaxable = @CurrentTaxable + @ItemCalcAmount;
                IF @IsPen = 1 SET @CurrentPensionable = @CurrentPensionable + @ItemCalcAmount;
            END

            INSERT INTO @Items (
                [SalaryComponentID], [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
                [PercentageBase], [ConfiguredValue], [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
                [Taxable], [Pensionable], [IsEpfEligible], [IsEtfEligible], [GrossAffecting], [NetAffecting], [EmployerContribution],
                [ManualAdjustment], [RequiresManualEntry], [Remarks]
            ) VALUES (
                @CompID, @CompCode, @CompName, @CompType, @CalcType,
                @PctBase, @CfgVal, @ItemBaseAmount, @ItemCalcAmount, @CalcOrder,
                @IsTax, @IsPen, @IsEpfElig, @IsEtfElig, @GrossAff, @NetAff,
                CASE WHEN @CompType = 'EMPLOYER_CONTRIBUTION' THEN 1 ELSE 0 END,
                CASE WHEN @CalcType = 'MANUAL' THEN 1 ELSE 0 END, 0, NULL
            );

            FETCH NEXT FROM compCursor INTO
                @CompID, @CompCode, @CompName, @CompType, @CalcType, @PctBase, @CfgVal,
                @CalcOrder, @IsTax, @IsPen, @IsEpfElig, @IsEtfElig, @GrossAff, @NetAff;
        END

        CLOSE compCursor;
        DEALLOCATE compCursor;

        -- Gross hourly uses configured gross-affecting earnings before overtime itself.
        IF @OvertimeMinutes > 0 AND @OvertimePolicy <> 'NONE'
        BEGIN
            SET @HourlyRate = ROUND((
                CASE WHEN @OvertimePolicy = 'GROSS_HOURLY' THEN @CurrentGross ELSE @BasicSalary END
                / NULLIF(@ScheduledDays, 0)
            ) / @StandardDailyHours, 4);
            SET @OvertimeAmount = ROUND(@OvertimeHours * @HourlyRate * @OvertimeMultiplier, 2);
        END

        -- 11. Overtime Line Item Integration (Using Configured Component)
        IF @OvertimeAmount > 0
        BEGIN
            IF @OvertimeSalaryComponentID IS NULL
                THROW 59017, 'Overtime occurred but OvertimeSalaryComponentID is not configured in payroll settings.', 1;

            DECLARE @OtCompCode NVARCHAR(50), @OtCompName NVARCHAR(150), @OtCalcOrder INT,
                    @OtTaxable BIT, @OtPensionable BIT, @OtGrossAff BIT, @OtNetAff BIT;

            SELECT
                @OtCompCode    = sc.[ComponentCode],
                @OtCompName    = sc.[ComponentName],
                @OtCalcOrder   = sc.[CalculationOrder],
                @OtTaxable     = sc.[IsTaxable],
                @OtPensionable = sc.[IsPensionable],
                @OtGrossAff    = sc.[AffectsGrossSalary],
                @OtNetAff      = sc.[AffectsNetSalary]
            FROM [dbo].[GP_SalaryComponents] sc
            WHERE sc.[SalaryComponentID] = @OvertimeSalaryComponentID
              AND sc.[IsActive] = 1
              AND sc.[ComponentType] = 'EARNING';

            IF @OtCompCode IS NULL
                THROW 59017, 'Configured OvertimeSalaryComponentID is missing, inactive, or not an EARNING component.', 1;

            IF EXISTS (SELECT 1 FROM @Items WHERE [SalaryComponentID] = @OvertimeSalaryComponentID)
            BEGIN
                UPDATE @Items
                SET [CalculatedAmount] = @OvertimeAmount,
                    [CalculationBaseAmount] = @BasicSalary,
                    [Remarks] = CONCAT(@OvertimeMinutes, ' mins @ ', @OvertimeMultiplier, 'x hourly rate')
                WHERE [SalaryComponentID] = @OvertimeSalaryComponentID;
            END
            ELSE
            BEGIN
                INSERT INTO @Items (
                    [SalaryComponentID], [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
                    [PercentageBase], [ConfiguredValue], [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
                    [Taxable], [Pensionable], [IsEpfEligible], [IsEtfEligible], [GrossAffecting], [NetAffecting], [EmployerContribution],
                    [ManualAdjustment], [RequiresManualEntry], [Remarks]
                ) VALUES (
                    @OvertimeSalaryComponentID, @OtCompCode, @OtCompName, 'EARNING', 'FIXED',
                    'NONE', @OvertimeAmount, @BasicSalary, @OvertimeAmount, @OtCalcOrder,
                    @OtTaxable, @OtPensionable, 0, 0, @OtGrossAff, @OtNetAff, 0,
                    0, 0, CONCAT(@OvertimeMinutes, ' mins @ ', @OvertimeMultiplier, 'x hourly rate')
                );
            END
        END

        -- 12. Unpaid Leave Line Item Integration (Using Configured Component)
        IF @UnpaidLeaveDeduction > 0
        BEGIN
            IF @UnpaidLeaveSalaryComponentID IS NULL
                THROW 59018, 'Unpaid leave occurred but UnpaidLeaveSalaryComponentID is not configured in payroll settings.', 1;

            DECLARE @UnpaidCompCode NVARCHAR(50), @UnpaidCompName NVARCHAR(150), @UnpaidCalcOrder INT,
                    @UnpaidTaxable BIT, @UnpaidPensionable BIT, @UnpaidGrossAff BIT, @UnpaidNetAff BIT;

            SELECT
                @UnpaidCompCode    = sc.[ComponentCode],
                @UnpaidCompName    = sc.[ComponentName],
                @UnpaidCalcOrder   = sc.[CalculationOrder],
                @UnpaidTaxable     = sc.[IsTaxable],
                @UnpaidPensionable = sc.[IsPensionable],
                @UnpaidGrossAff    = sc.[AffectsGrossSalary],
                @UnpaidNetAff      = sc.[AffectsNetSalary]
            FROM [dbo].[GP_SalaryComponents] sc
            WHERE sc.[SalaryComponentID] = @UnpaidLeaveSalaryComponentID
              AND sc.[IsActive] = 1
              AND sc.[ComponentType] = 'DEDUCTION';

            IF @UnpaidCompCode IS NULL
                THROW 59018, 'Configured UnpaidLeaveSalaryComponentID is missing, inactive, or not a DEDUCTION component.', 1;

            IF EXISTS (SELECT 1 FROM @Items WHERE [SalaryComponentID] = @UnpaidLeaveSalaryComponentID)
            BEGIN
                UPDATE @Items
                SET [CalculatedAmount] = @UnpaidLeaveDeduction,
                    [CalculationBaseAmount] = @BasicSalary,
                    [Remarks] = CONCAT('Proration: ', @UnpaidLeavePolicy, ' (Days: ', @UnpaidLeaveDays, ')')
                WHERE [SalaryComponentID] = @UnpaidLeaveSalaryComponentID;
            END
            ELSE
            BEGIN
                INSERT INTO @Items (
                    [SalaryComponentID], [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
                    [PercentageBase], [ConfiguredValue], [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
                    [Taxable], [Pensionable], [IsEpfEligible], [IsEtfEligible], [GrossAffecting], [NetAffecting], [EmployerContribution],
                    [ManualAdjustment], [RequiresManualEntry], [Remarks]
                ) VALUES (
                    @UnpaidLeaveSalaryComponentID, @UnpaidCompCode, @UnpaidCompName, 'DEDUCTION', 'FIXED',
                    'NONE', @UnpaidLeaveDeduction, @BasicSalary, @UnpaidLeaveDeduction, @UnpaidCalcOrder,
                    @UnpaidTaxable, @UnpaidPensionable, 0, 0, @UnpaidGrossAff, @UnpaidNetAff, 0,
                    0, 0, CONCAT('Proration: ', @UnpaidLeavePolicy, ' (Days: ', @UnpaidLeaveDays, ')')
                );
            END
        END

        -- 12b. Sri Lankan EPF & ETF Statutory Calculation & Item Integration
        DECLARE @IsEpfApplicable BIT = 1;
        DECLARE @IsEtfApplicable BIT = 1;
        SELECT TOP 1
            @IsEpfApplicable = ISNULL([IsEpfApplicable], 1),
            @IsEtfApplicable = ISNULL([IsEtfApplicable], 1)
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID;

        DECLARE @EarnedBasicForStatutory DECIMAL(18,2) = CASE
            WHEN @BasicSalary - @UnpaidLeaveDeduction > 0 THEN ROUND(@BasicSalary - @UnpaidLeaveDeduction, 2)
            ELSE 0.00
        END;

        DECLARE @EpfQualifyingEarnings DECIMAL(18,2) = ROUND(
            @EarnedBasicForStatutory + ISNULL((
                SELECT SUM([CalculatedAmount])
                FROM @Items
                WHERE [ComponentType] = 'EARNING'
                  AND [GrossAffecting] = 1
                  AND [IsEpfEligible] = 1
                  AND [SalaryComponentID] <> ISNULL(@OvertimeSalaryComponentID, -1)
            ), 0.00), 2);

        DECLARE @EtfQualifyingEarnings DECIMAL(18,2) = ROUND(
            @EarnedBasicForStatutory + ISNULL((
                SELECT SUM([CalculatedAmount])
                FROM @Items
                WHERE [ComponentType] = 'EARNING'
                  AND [GrossAffecting] = 1
                  AND [IsEtfEligible] = 1
                  AND [SalaryComponentID] <> ISNULL(@OvertimeSalaryComponentID, -1)
            ), 0.00), 2);

        DECLARE @EmployeeEpfAmount DECIMAL(18,2) = CASE
            WHEN @EnableEpfEtf = 1 AND @IsEpfApplicable = 1 AND @EpfQualifyingEarnings > 0
                THEN ROUND(@EpfQualifyingEarnings * (@EmployeeEpfRate / 100.0), 2)
            ELSE 0.00
        END;

        DECLARE @EmployerEpfAmount DECIMAL(18,2) = CASE
            WHEN @EnableEpfEtf = 1 AND @IsEpfApplicable = 1 AND @EpfQualifyingEarnings > 0
                THEN ROUND(@EpfQualifyingEarnings * (@EmployerEpfRate / 100.0), 2)
            ELSE 0.00
        END;

        DECLARE @EmployerEtfAmount DECIMAL(18,2) = CASE
            WHEN @EnableEpfEtf = 1 AND @IsEtfApplicable = 1 AND @EtfQualifyingEarnings > 0
                THEN ROUND(@EtfQualifyingEarnings * (@EmployerEtfRate / 100.0), 2)
            ELSE 0.00
        END;

        IF @EnableEpfEtf = 1
        BEGIN
            IF @IsEpfApplicable = 1 AND @EmployeeEpfComponentID IS NOT NULL
            BEGIN
                DECLARE @EmpEpfCode NVARCHAR(50), @EmpEpfName NVARCHAR(150), @EmpEpfOrder INT;
                SELECT @EmpEpfCode = [ComponentCode], @EmpEpfName = [ComponentName], @EmpEpfOrder = [CalculationOrder]
                FROM [dbo].[GP_SalaryComponents]
                WHERE [SalaryComponentID] = @EmployeeEpfComponentID AND [IsActive] = 1 AND [ComponentType] = 'DEDUCTION';

                IF @EmpEpfCode IS NOT NULL AND @EmployeeEpfAmount > 0
                BEGIN
                    INSERT INTO @Items (
                        [SalaryComponentID], [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
                        [PercentageBase], [ConfiguredValue], [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
                        [Taxable], [Pensionable], [IsEpfEligible], [IsEtfEligible], [GrossAffecting], [NetAffecting], [EmployerContribution],
                        [ManualAdjustment], [RequiresManualEntry], [Remarks]
                    ) VALUES (
                        @EmployeeEpfComponentID, @EmpEpfCode, @EmpEpfName, 'DEDUCTION', 'PERCENTAGE',
                        'EPF_QUALIFYING', @EmployeeEpfRate, @EpfQualifyingEarnings, @EmployeeEpfAmount, ISNULL(@EmpEpfOrder, 900),
                        0, 1, 0, 0, 0, 1, 0,
                        0, 0, CONCAT('Employee EPF @ ', @EmployeeEpfRate, '% on LKR ', @EpfQualifyingEarnings)
                    );
                END
            END

            IF @IsEpfApplicable = 1 AND @EmployerEpfComponentID IS NOT NULL
            BEGIN
                DECLARE @EmprEpfCode NVARCHAR(50), @EmprEpfName NVARCHAR(150), @EmprEpfOrder INT;
                SELECT @EmprEpfCode = [ComponentCode], @EmprEpfName = [ComponentName], @EmprEpfOrder = [CalculationOrder]
                FROM [dbo].[GP_SalaryComponents]
                WHERE [SalaryComponentID] = @EmployerEpfComponentID AND [IsActive] = 1 AND [ComponentType] = 'EMPLOYER_CONTRIBUTION';

                IF @EmprEpfCode IS NOT NULL AND @EmployerEpfAmount > 0
                BEGIN
                    INSERT INTO @Items (
                        [SalaryComponentID], [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
                        [PercentageBase], [ConfiguredValue], [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
                        [Taxable], [Pensionable], [IsEpfEligible], [IsEtfEligible], [GrossAffecting], [NetAffecting], [EmployerContribution],
                        [ManualAdjustment], [RequiresManualEntry], [Remarks]
                    ) VALUES (
                        @EmployerEpfComponentID, @EmprEpfCode, @EmprEpfName, 'EMPLOYER_CONTRIBUTION', 'PERCENTAGE',
                        'EPF_QUALIFYING', @EmployerEpfRate, @EpfQualifyingEarnings, @EmployerEpfAmount, ISNULL(@EmprEpfOrder, 901),
                        0, 0, 0, 0, 0, 0, 1,
                        0, 0, CONCAT('Employer EPF @ ', @EmployerEpfRate, '% on LKR ', @EpfQualifyingEarnings)
                    );
                END
            END

            IF @IsEtfApplicable = 1 AND @EmployerEtfComponentID IS NOT NULL
            BEGIN
                DECLARE @EmprEtfCode NVARCHAR(50), @EmprEtfName NVARCHAR(150), @EmprEtfOrder INT;
                SELECT @EmprEtfCode = [ComponentCode], @EmprEtfName = [ComponentName], @EmprEtfOrder = [CalculationOrder]
                FROM [dbo].[GP_SalaryComponents]
                WHERE [SalaryComponentID] = @EmployerEtfComponentID AND [IsActive] = 1 AND [ComponentType] = 'EMPLOYER_CONTRIBUTION';

                IF @EmprEtfCode IS NOT NULL AND @EmployerEtfAmount > 0
                BEGIN
                    INSERT INTO @Items (
                        [SalaryComponentID], [ComponentCode], [ComponentName], [ComponentType], [CalculationType],
                        [PercentageBase], [ConfiguredValue], [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
                        [Taxable], [Pensionable], [IsEpfEligible], [IsEtfEligible], [GrossAffecting], [NetAffecting], [EmployerContribution],
                        [ManualAdjustment], [RequiresManualEntry], [Remarks]
                    ) VALUES (
                        @EmployerEtfComponentID, @EmprEtfCode, @EmprEtfName, 'EMPLOYER_CONTRIBUTION', 'PERCENTAGE',
                        'ETF_QUALIFYING', @EmployerEtfRate, @EtfQualifyingEarnings, @EmployerEtfAmount, ISNULL(@EmprEtfOrder, 902),
                        0, 0, 0, 0, 0, 0, 1,
                        0, 0, CONCAT('Employer ETF @ ', @EmployerEtfRate, '% on LKR ', @EtfQualifyingEarnings)
                    );
                END
            END
        END

        -- 13. Compute Overall Totals (Respecting Financial Flags: AffectsGross, AffectsNet, EmprContrib)
        DECLARE @AllowanceTotal DECIMAL(18,2) = 0.00;
        DECLARE @TotalEarnings DECIMAL(18,2) = 0.00;
        DECLARE @DeductionTotal DECIMAL(18,2) = 0.00;
        DECLARE @EmpContribTotal DECIMAL(18,2) = 0.00;
        DECLARE @EmprContribTotal DECIMAL(18,2) = 0.00;
        DECLARE @GrossSalary DECIMAL(18,2) = 0.00;
        DECLARE @NetSalary DECIMAL(18,2) = 0.00;
        DECLARE @TaxableEarnings DECIMAL(18,2) = @BasicSalary;
        DECLARE @PensionableEarnings DECIMAL(18,2) = @BasicSalary;
        DECLARE @EmployerPayrollCost DECIMAL(18,2) = 0.00;
        DECLARE @NonGrossNetEarnings DECIMAL(18,2) = 0.00;

        SELECT
            @AllowanceTotal      = ISNULL(SUM(CASE WHEN [ComponentType] = 'EARNING' AND [SalaryComponentID] <> ISNULL(@OvertimeSalaryComponentID, -1) THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @TotalEarnings       = ISNULL(SUM(CASE WHEN [ComponentType] = 'EARNING' AND [GrossAffecting] = 1 THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @NonGrossNetEarnings = ISNULL(SUM(CASE WHEN [ComponentType] = 'EARNING' AND [GrossAffecting] = 0 AND [NetAffecting] = 1 THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @DeductionTotal      = ISNULL(SUM(CASE WHEN [ComponentType] = 'DEDUCTION' AND [NetAffecting] = 1 THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @EmpContribTotal     = ISNULL(SUM(CASE WHEN [ComponentType] = 'DEDUCTION' AND [Pensionable] = 1 THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @EmprContribTotal    = ISNULL(SUM(CASE WHEN [ComponentType] = 'EMPLOYER_CONTRIBUTION' THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @TaxableEarnings     = @BasicSalary + ISNULL(SUM(CASE WHEN [Taxable] = 1 AND [GrossAffecting] = 1 THEN [CalculatedAmount] ELSE 0.00 END), 0.00),
            @PensionableEarnings = @EpfQualifyingEarnings
        FROM @Items;

        SET @GrossSalary = ROUND(@BasicSalary + @TotalEarnings, 2);
        SET @NetSalary = ROUND(@GrossSalary - @DeductionTotal + @NonGrossNetEarnings, 2);
        SET @EmployerPayrollCost = ROUND(@GrossSalary + @EmprContribTotal, 2);

        -- Validation Check: Statutory EPF/ETF Contribution Reconciliation
        DECLARE @ItemEmpEpfSum DECIMAL(18,2) = ISNULL((SELECT SUM([CalculatedAmount]) FROM @Items WHERE [SalaryComponentID] = ISNULL(@EmployeeEpfComponentID, -1) AND [ComponentType] = 'DEDUCTION'), 0.00);
        DECLARE @ItemEmprEpfSum DECIMAL(18,2) = ISNULL((SELECT SUM([CalculatedAmount]) FROM @Items WHERE [SalaryComponentID] = ISNULL(@EmployerEpfComponentID, -1) AND [ComponentType] = 'EMPLOYER_CONTRIBUTION'), 0.00);
        DECLARE @ItemEmprEtfSum DECIMAL(18,2) = ISNULL((SELECT SUM([CalculatedAmount]) FROM @Items WHERE [SalaryComponentID] = ISNULL(@EmployerEtfComponentID, -1) AND [ComponentType] = 'EMPLOYER_CONTRIBUTION'), 0.00);

        IF ABS(@ItemEmpEpfSum - @EmployeeEpfAmount) > 0.01 OR ABS(@ItemEmprEpfSum - @EmployerEpfAmount) > 0.01 OR ABS(@ItemEmprEtfSum - @EmployerEtfAmount) > 0.01
        BEGIN
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, 'ERROR', 'CONTRIBUTION_MISMATCH',
                'Calculated EPF/ETF statutory amounts do not match payroll item breakdown.', @BSPUserID
            );
        END

        -- Validation Check: Negative Net Salary
        DECLARE @ValidationStatus NVARCHAR(50) = 'VALID';
        IF (SELECT COUNT(*) FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @EmployeeID AND [Severity] = 'WARNING' AND [IsResolved] = 0) > 0
        BEGIN
            SET @ValidationStatus = 'WARNING';
        END

        IF @NetSalary < 0
        BEGIN
            SET @ValidationStatus = 'ERROR';
            IF NOT EXISTS (
                SELECT 1 FROM [dbo].[GP_PayrollValidationResults]
                WHERE [PayrollPeriodID] = @PayrollPeriodID
                  AND [EmployeeID] = @EmployeeID
                  AND [ValidationCode] = 'NEGATIVE_NET_SALARY'
                  AND [IsResolved] = 0
            )
            BEGIN
                INSERT INTO [dbo].[GP_PayrollValidationResults] (
                    [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
                ) VALUES (
                    @PayrollPeriodID, @EmployeeID, 'ERROR', 'NEGATIVE_NET_SALARY',
                    CONCAT('Calculated net salary is negative: ', @NetSalary), @BSPUserID
                );
            END
        END

        -- 14. Persist Header Record into GP_PayrollRecords
        DECLARE @PayrollRecordID BIGINT = @ExistingRecordID;

        IF @PayrollRecordID IS NOT NULL
        BEGIN
            UPDATE [dbo].[GP_PayrollRecords]
            SET [SettingID]                 = @SettingID,
                [ReadinessStatus]           = 'READY',
                [BlockingReason]            = NULL,
                [SalaryHistoryID]           = @SalaryHistoryID,
                [BasicSalary]               = @BasicSalary,
                [ScheduledWorkingDays]      = @ScheduledDays,
                [WorkedDays]                = @WorkedDays,
                [PaidLeaveDays]             = @PaidLeaveDays,
                [UnpaidLeaveDays]           = @UnpaidLeaveDays,
                [AbsentDays]                = @AbsentDays,
                [OvertimeMinutes]           = @OvertimeMinutes,
                [OvertimeAmount]            = @OvertimeAmount,
                [TotalEarnings]             = @TotalEarnings,
                [AllowanceTotal]            = @AllowanceTotal,
                [DeductionTotal]            = @DeductionTotal,
                [EmployeeContributionTotal] = @EmpContribTotal,
                [EmployerContributionTotal] = @EmprContribTotal,
                [GrossSalary]               = @GrossSalary,
                [TaxableEarnings]           = @TaxableEarnings,
                [PensionableEarnings]       = @PensionableEarnings,
                [EpfQualifyingEarnings]     = @EpfQualifyingEarnings,
                [EtfQualifyingEarnings]     = @EtfQualifyingEarnings,
                [EmployeeEpfRate]           = CASE WHEN @EnableEpfEtf = 1 AND @IsEpfApplicable = 1 THEN @EmployeeEpfRate ELSE 0.00 END,
                [EmployerEpfRate]           = CASE WHEN @EnableEpfEtf = 1 AND @IsEpfApplicable = 1 THEN @EmployerEpfRate ELSE 0.00 END,
                [EmployerEtfRate]           = CASE WHEN @EnableEpfEtf = 1 AND @IsEtfApplicable = 1 THEN @EmployerEtfRate ELSE 0.00 END,
                [EmployeeEpfAmount]         = @EmployeeEpfAmount,
                [EmployerEpfAmount]         = @EmployerEpfAmount,
                [EmployerEtfAmount]         = @EmployerEtfAmount,
                [NetSalary]                 = @NetSalary,
                [EmployerPayrollCost]       = @EmployerPayrollCost,
                [PayrollStatus]             = 'DRAFT',
                [ValidationStatus]          = @ValidationStatus,
                [CalculationVersion]        = [CalculationVersion] + 1,
                [ProcessedDate]             = GETDATE(),
                [ProcessedBy]               = @BSPUserID,
                [UpdatedDate]               = GETDATE(),
                [UpdatedBy]                 = @BSPUserID
            WHERE [PayrollRecordID] = @PayrollRecordID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_PayrollRecords] (
                [PayrollPeriodID], [EmployeeID], [SettingID], [ReadinessStatus], [BlockingReason],
                [SalaryHistoryID], [BasicSalary],
                [ScheduledWorkingDays], [WorkedDays], [PaidLeaveDays], [UnpaidLeaveDays],
                [AbsentDays], [OvertimeMinutes], [OvertimeAmount], [TotalEarnings],
                [AllowanceTotal], [DeductionTotal], [EmployeeContributionTotal],
                [EmployerContributionTotal], [GrossSalary], [TaxableEarnings],
                [PensionableEarnings], [EpfQualifyingEarnings], [EtfQualifyingEarnings],
                [EmployeeEpfRate], [EmployerEpfRate], [EmployerEtfRate],
                [EmployeeEpfAmount], [EmployerEpfAmount], [EmployerEtfAmount],
                [NetSalary], [EmployerPayrollCost],
                [PayrollStatus], [ValidationStatus], [CalculationVersion],
                [ProcessedDate], [ProcessedBy], [CreatedDate], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @EmployeeID, @SettingID, 'READY', NULL,
                @SalaryHistoryID, @BasicSalary,
                @ScheduledDays, @WorkedDays, @PaidLeaveDays, @UnpaidLeaveDays,
                @AbsentDays, @OvertimeMinutes, @OvertimeAmount, @TotalEarnings,
                @AllowanceTotal, @DeductionTotal, @EmpContribTotal,
                @EmprContribTotal, @GrossSalary, @TaxableEarnings,
                @PensionableEarnings, @EpfQualifyingEarnings, @EtfQualifyingEarnings,
                CASE WHEN @EnableEpfEtf = 1 AND @IsEpfApplicable = 1 THEN @EmployeeEpfRate ELSE 0.00 END,
                CASE WHEN @EnableEpfEtf = 1 AND @IsEpfApplicable = 1 THEN @EmployerEpfRate ELSE 0.00 END,
                CASE WHEN @EnableEpfEtf = 1 AND @IsEtfApplicable = 1 THEN @EmployerEtfRate ELSE 0.00 END,
                @EmployeeEpfAmount, @EmployerEpfAmount, @EmployerEtfAmount,
                @NetSalary, @EmployerPayrollCost,
                'DRAFT', @ValidationStatus, 1,
                GETDATE(), @BSPUserID, GETDATE(), @BSPUserID
            );
            SET @PayrollRecordID = SCOPE_IDENTITY();
        END

        SET @PayrollRecordIDOutput = @PayrollRecordID;

        -- 15. Delete existing draft line items and insert fresh snapshot into GP_PayrollItems
        DELETE FROM [dbo].[GP_PayrollItems]
        WHERE [PayrollRecordID] = @PayrollRecordID;

        INSERT INTO [dbo].[GP_PayrollItems] (
            [PayrollRecordID], [SalaryComponentID], [ComponentCode], [ComponentName],
            [ComponentType], [CalculationType], [PercentageBase], [ConfiguredValue],
            [CalculationBaseAmount], [CalculatedAmount], [CalculationOrder],
            [Taxable], [Pensionable], [GrossAffecting], [NetAffecting],
            [EmployerContribution], [ManualAdjustment], [RequiresManualEntry],
            [Remarks], [ItemCode], [ItemName], [ItemType], [Amount], [CreatedDate], [CreatedBy]
        )
        SELECT
            @PayrollRecordID,
            [SalaryComponentID],
            [ComponentCode],
            [ComponentName],
            [ComponentType],
            [CalculationType],
            [PercentageBase],
            [ConfiguredValue],
            [CalculationBaseAmount],
            [CalculatedAmount],
            [CalculationOrder],
            [Taxable],
            [Pensionable],
            [GrossAffecting],
            [NetAffecting],
            [EmployerContribution],
            [ManualAdjustment],
            [RequiresManualEntry],
            [Remarks],
            [ComponentCode],
            [ComponentName],
            [ComponentType],
            [CalculatedAmount],
            GETDATE(),
            @BSPUserID
        FROM @Items
        ORDER BY [CalculationOrder], [ItemIdx];

        -- If net salary is negative, persist error draft and items, commit if started here, then throw 59010
        IF @NetSalary < 0
        BEGIN
            IF @TranStartedHere = 1
            BEGIN
                COMMIT TRANSACTION;
                SET @TranStartedHere = 0;
            END;

            THROW 59010, 'Calculated net salary is negative.', 1;
        END

        -- Commit if started here and calculation succeeded
        IF @TranStartedHere = 1
        BEGIN
            COMMIT TRANSACTION;
            SET @TranStartedHere = 0;
        END;
    END TRY
    BEGIN CATCH
        IF @TranStartedHere = 1
        BEGIN
            IF @@TRANCOUNT > 0
                ROLLBACK TRANSACTION;
        END
        ELSE IF @@TRANCOUNT > 0
        BEGIN
            ROLLBACK TRANSACTION Tran_ProcessEmployeePayroll;
        END;
        THROW;
    END CATCH

    -- Return full record if requested
    IF @ReturnRecord = 1
    BEGIN
        SELECT
            r.[PayrollRecordID],
            r.[PayrollPeriodID],
            r.[EmployeeID],
            e.[EmployeeNumber],
            COALESCE(
                NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
                NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
                'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
            ) AS [EmployeeName],
            e.[DepartmentID],
            dept.[DepartmentName],
            e.[DesignationID],
            desig.[DesignationName],
            r.[SalaryHistoryID],
            r.[BasicSalary],
            r.[ScheduledWorkingDays],
            r.[WorkedDays],
            r.[PaidLeaveDays],
            r.[UnpaidLeaveDays],
            r.[AbsentDays],
            r.[OvertimeMinutes],
            r.[OvertimeAmount],
            r.[TotalEarnings],
            r.[AllowanceTotal],
            r.[DeductionTotal],
            r.[EmployeeContributionTotal],
            r.[EmployerContributionTotal],
            r.[GrossSalary],
            r.[TaxableEarnings],
            r.[PensionableEarnings],
            r.[NetSalary],
            r.[EmployerPayrollCost],
            r.[PayrollStatus],
            r.[ValidationStatus],
            r.[CalculationVersion],
            r.[ProcessedDate],
            r.[ProcessedBy],
            r.[IsFinalized],
            r.[FinalizedDate],
            r.[FinalizedBy]
        FROM [dbo].[GP_PayrollRecords] r
        JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
        LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
        LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
        WHERE r.[PayrollRecordID] = @PayrollRecordID;
    END
END
GO
PRINT '  + Created procedure dbo.ProcessEmployeePayroll';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.ProcessPayrollBatch
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessPayrollBatch]
    @PayrollPeriodID INT,
    @EmployeeIDs     NVARCHAR(MAX) = NULL,
    @DepartmentID    INT           = NULL,
    @BSPUserID       NVARCHAR(100),
    @ProcessReadyOnly BIT          = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    IF @BSPUserID IS NULL
        THROW 59002, 'User context (BSPUserID) is required.', 1;

    DECLARE @StartDate DATE, @EndDate DATE, @PeriodStatus NVARCHAR(50);
    SELECT
        @StartDate    = p.[StartDate],
        @EndDate      = p.[EndDate],
        @PeriodStatus = UPPER(ISNULL(p.[Status], p.[PeriodStatus]))
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

    IF @StartDate IS NULL
        THROW 59003, 'Payroll period record not found.', 1;

    IF @PeriodStatus = 'FINALIZED'
        THROW 59004, 'Payroll period is finalized and immutable. Processing is prohibited.', 1;

    IF @PeriodStatus NOT IN ('OPEN', 'PROCESSING', 'REVIEWED')
        THROW 59005, 'Payroll period must be in OPEN, PROCESSING, or REVIEWED status.', 1;

    -- Retrieve active settings missing attendance policy
    DECLARE @MissingAttPolicy NVARCHAR(50) = 'BLOCK_EMPLOYEE';
    SELECT TOP 1 @MissingAttPolicy = UPPER(LTRIM(RTRIM(ISNULL(s.[MissingAttendancePolicy], 'BLOCK_EMPLOYEE'))))
    FROM [dbo].[GP_PayrollSettings] s
    WHERE s.[IsActive] = 1;

    -- Collect Target Employees
    DECLARE @TargetEmployees TABLE ([EmployeeID] INT PRIMARY KEY);

    IF @EmployeeIDs IS NOT NULL AND LTRIM(RTRIM(@EmployeeIDs)) <> ''
    BEGIN
        INSERT INTO @TargetEmployees ([EmployeeID])
        SELECT DISTINCT CAST(LTRIM(RTRIM(value)) AS INT)
        FROM STRING_SPLIT(@EmployeeIDs, ',')
        WHERE LTRIM(RTRIM(value)) <> '' AND ISNUMERIC(value) = 1;
    END
    ELSE
    BEGIN
        INSERT INTO @TargetEmployees ([EmployeeID])
        SELECT e.[EmployeeID]
        FROM [dbo].[GP_Employees] e
        WHERE e.[IsActive] = 1
          AND ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)) <= @EndDate
          AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= @StartDate)
          AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID);
    END

    DECLARE @TotalEligible INT = (SELECT COUNT(*) FROM @TargetEmployees);
    IF @TotalEligible = 0
        THROW 59011, 'No eligible employees found matching criteria.', 1;

    -- If BLOCK_BATCH: pre-validate all employees; if any has ERROR, halt!
    IF @MissingAttPolicy = 'BLOCK_BATCH'
    BEGIN
        DECLARE @BatchBlockerCount INT = 0;
        DECLARE chkCursor CURSOR LOCAL FAST_FORWARD FOR SELECT [EmployeeID] FROM @TargetEmployees;
        OPEN chkCursor;
        DECLARE @ChkEmpID INT;
        FETCH NEXT FROM chkCursor INTO @ChkEmpID;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            EXEC dbo.ValidateEmployeePayroll @PayrollPeriodID = @PayrollPeriodID, @EmployeeID = @ChkEmpID, @BSPUserID = @BSPUserID, @ReturnSummary = 0;
            IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @ChkEmpID AND [Severity] = 'ERROR' AND [IsResolved] = 0)
                SET @BatchBlockerCount = @BatchBlockerCount + 1;
            FETCH NEXT FROM chkCursor INTO @ChkEmpID;
        END
        CLOSE chkCursor;
        DEALLOCATE chkCursor;

        IF @BatchBlockerCount > 0
            THROW 59013, 'Batch calculation halted: one or more employees have blocking validation errors and policy is BLOCK_BATCH.', 1;
    END

    -- Automatically transition period from OPEN to PROCESSING
    IF @PeriodStatus = 'OPEN'
    BEGIN
        UPDATE [dbo].[GP_PayrollPeriods]
        SET [Status] = 'PROCESSING',
            [PeriodStatus] = 'PROCESSING',
            [ProcessingStartedDate] = GETDATE(),
            [ProcessingStartedBy] = @BSPUserID,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy] = @BSPUserID
        WHERE [PayrollPeriodID] = @PayrollPeriodID;
    END

    -- Process Each Employee in Cursor with isolated TRY/CATCH to record partial failures
    DECLARE @CurrEmpID INT;
    DECLARE @ProcessedCount INT = 0;
    DECLARE @SuccessCount INT = 0;
    DECLARE @FailureCount INT = 0;

    DECLARE empCursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT [EmployeeID] FROM @TargetEmployees;

    OPEN empCursor;
    FETCH NEXT FROM empCursor INTO @CurrEmpID;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @ProcessedCount = @ProcessedCount + 1;

        BEGIN TRY
            -- If BLOCK_EMPLOYEE or ProcessReadyOnly, validate first and skip if blocked
            IF @ProcessReadyOnly = 1 OR @MissingAttPolicy IN ('BLOCK', 'BLOCK_EMPLOYEE')
            BEGIN
                EXEC dbo.ValidateEmployeePayroll @PayrollPeriodID = @PayrollPeriodID, @EmployeeID = @CurrEmpID, @BSPUserID = @BSPUserID, @ReturnSummary = 0;

                IF EXISTS (SELECT 1 FROM [dbo].[GP_PayrollValidationResults] WHERE [PayrollPeriodID] = @PayrollPeriodID AND [EmployeeID] = @CurrEmpID AND [Severity] = 'ERROR' AND [IsResolved] = 0)
                BEGIN
                    SET @FailureCount = @FailureCount + 1;
                    FETCH NEXT FROM empCursor INTO @CurrEmpID;
                    CONTINUE;
                END
            END

            EXEC dbo.ProcessEmployeePayroll
                @PayrollPeriodID = @PayrollPeriodID,
                @EmployeeID = @CurrEmpID,
                @ScheduledWorkingDaysOverride = NULL,
                @BSPUserID = @BSPUserID,
                @ReturnRecord = 0;

            SET @SuccessCount = @SuccessCount + 1;
        END TRY
        BEGIN CATCH
            SET @FailureCount = @FailureCount + 1;

            -- Record error in GP_PayrollValidationResults if not already recorded
            INSERT INTO [dbo].[GP_PayrollValidationResults] (
                [PayrollPeriodID], [EmployeeID], [Severity], [ValidationCode], [Message], [CreatedBy]
            ) VALUES (
                @PayrollPeriodID, @CurrEmpID, 'ERROR', 'BATCH_CALCULATION_FAILED', ERROR_MESSAGE(), @BSPUserID
            );
        END CATCH

        FETCH NEXT FROM empCursor INTO @CurrEmpID;
    END

    CLOSE empCursor;
    DEALLOCATE empCursor;

    -- Return Batch Processing Summary
    SELECT
        @PayrollPeriodID AS [PayrollPeriodID],
        @TotalEligible   AS [TotalEligibleCount],
        @ProcessedCount  AS [ProcessedCount],
        @SuccessCount    AS [SuccessCount],
        @FailureCount    AS [FailureCount];
END
GO
PRINT '  + Created procedure dbo.ProcessPayrollBatch';
GO

-- ============================================================================
-- 5B. PROCEDURE: dbo.GetPayrollPreview
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollPreview]
    @PayrollPeriodID INT,
    @DepartmentID    INT           = NULL,
    @SearchTerm      NVARCHAR(100) = NULL,
    @ReadinessStatus NVARCHAR(50)  = 'ALL',
    @PageNumber      INT           = 1,
    @PageSize        INT           = 10
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    DECLARE @StartDate DATE, @EndDate DATE, @PeriodCode NVARCHAR(50), @PeriodName NVARCHAR(150);
    SELECT
        @PeriodCode = p.[PeriodCode],
        @PeriodName = p.[PeriodName],
        @StartDate  = p.[StartDate],
        @EndDate    = p.[EndDate]
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

    IF @StartDate IS NULL
        THROW 59003, 'Payroll period record not found.', 1;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @ReadinessStatus = UPPER(LTRIM(RTRIM(ISNULL(@ReadinessStatus, 'ALL'))));
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 SET @PageSize = 10;
    IF @PageSize > 500 SET @PageSize = 500;
    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    -- Load Active Payroll Settings
    DECLARE @StdDailyHours DECIMAL(5,2) = 8.00;
    DECLARE @OtPolicy NVARCHAR(50) = 'BASIC_HOURLY';
    DECLARE @OtMultiplier DECIMAL(5,2) = 1.50;
    DECLARE @UnpaidPolicy NVARCHAR(50) = 'BASIC_FIXED_30_DAYS';
    DECLARE @MissingAttPolicy NVARCHAR(50) = 'BLOCK_EMPLOYEE';
    DECLARE @ReqAppAtt BIT = 1;
    DECLARE @ReqAppOT BIT = 1;
    DECLARE @OtCompID INT = NULL;
    DECLARE @UnpaidCompID INT = NULL;

    SELECT TOP 1
        @StdDailyHours           = ISNULL(s.[StandardDailyHours], 8.00),
        @OtPolicy                = UPPER(LTRIM(RTRIM(ISNULL(s.[OvertimeCalculationPolicy], 'BASIC_HOURLY')))),
        @OtMultiplier            = ISNULL(s.[OvertimeMultiplier], 1.50),
        @UnpaidPolicy            = UPPER(LTRIM(RTRIM(ISNULL(s.[UnpaidLeaveCalculationPolicy], 'BASIC_FIXED_30_DAYS')))),
        @MissingAttPolicy        = UPPER(LTRIM(RTRIM(ISNULL(s.[MissingAttendancePolicy], 'BLOCK_EMPLOYEE')))),
        @ReqAppAtt               = s.[RequireApprovedAttendance],
        @ReqAppOT                = s.[RequireApprovedOvertime],
        @OtCompID                = s.[OvertimeSalaryComponentID],
        @UnpaidCompID            = s.[UnpaidLeaveSalaryComponentID]
    FROM [dbo].[GP_PayrollSettings] s
    WHERE s.[IsActive] = 1;

    -- Collect Target Eligible Employees
    DECLARE @Eligible TABLE (
        [EmployeeID] INT PRIMARY KEY,
        [EmployeeNumber] NVARCHAR(50),
        [FullName] NVARCHAR(200),
        [DepartmentID] INT,
        [DepartmentName] NVARCHAR(100),
        [DesignationName] NVARCHAR(100),
        [BasicSalary] DECIMAL(18,2),
        [SalaryHistoryID] BIGINT,
        [HireDate] DATE,
        [TerminationDate] DATE
    );

    INSERT INTO @Eligible
    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [FullName],
        e.[DepartmentID],
        dept.[DepartmentName],
        desig.[DesignationName],
        ISNULL(sal.[BasicSalary], 0.00),
        sal.[SalaryHistoryID],
        e.[HireDate],
        e.[TerminationDate]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    OUTER APPLY (
        SELECT TOP 1 sh.[SalaryHistoryID], sh.[BasicSalary]
        FROM [dbo].[GP_EmployeeSalaryHistory] sh
        WHERE sh.[EmployeeID] = e.[EmployeeID]
          AND sh.[IsActive] = 1
          AND sh.[EffectiveFrom] <= @EndDate
          AND (sh.[EffectiveTo] IS NULL OR sh.[EffectiveTo] >= @StartDate)
        ORDER BY sh.[IsCurrent] DESC, sh.[EffectiveFrom] DESC, sh.[SalaryHistoryID] DESC
    ) sal
    WHERE e.[IsActive] = 1
      AND ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)) <= @EndDate
      AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= @StartDate)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@SearchTerm IS NULL OR (
            e.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
         OR e.[FirstName] LIKE '%' + @SearchTerm + '%'
         OR e.[LastName] LIKE '%' + @SearchTerm + '%'
         OR e.[DisplayName] LIKE '%' + @SearchTerm + '%'
      ));

    -- Temp table for preview evaluated results
    DECLARE @PreviewRows TABLE (
        [EmployeeID]                  INT PRIMARY KEY,
        [EmployeeNumber]              NVARCHAR(50),
        [FullName]                    NVARCHAR(200),
        [DepartmentName]              NVARCHAR(100),
        [DesignationName]             NVARCHAR(100),
        [BasicSalary]                 DECIMAL(18,2),
        [ScheduledWorkingDays]        DECIMAL(10,2),
        [WorkedDays]                  DECIMAL(10,2),
        [OvertimeMinutes]             INT,
        [EstimatedOvertimeAmount]     DECIMAL(18,2),
        [EstimatedGrossSalary]        DECIMAL(18,2),
        [EstimatedDeductions]         DECIMAL(18,2),
        [EstimatedNetSalary]          DECIMAL(18,2),
        [EstimatedEmployerCost]       DECIMAL(18,2),
        [EstimatedUnpaidLeaveDeduction] DECIMAL(18,2),
        [ReadinessStatus]             NVARCHAR(50),
        [BlockingReason]              NVARCHAR(500)
    );

    -- Cursor to evaluate preview for each eligible employee
    DECLARE @CurEmpID INT, @CurEmpNum NVARCHAR(50), @CurFullName NVARCHAR(200),
            @CurDeptName NVARCHAR(100), @CurDesigName NVARCHAR(100),
            @CurBasic DECIMAL(18,2), @CurSalHistID BIGINT, @CurHire DATE, @CurTerm DATE;

    DECLARE previewCur CURSOR LOCAL FAST_FORWARD FOR
        SELECT [EmployeeID], [EmployeeNumber], [FullName], [DepartmentName], [DesignationName], [BasicSalary], [SalaryHistoryID], [HireDate], [TerminationDate]
        FROM @Eligible;

    OPEN previewCur;
    FETCH NEXT FROM previewCur INTO @CurEmpID, @CurEmpNum, @CurFullName, @CurDeptName, @CurDesigName, @CurBasic, @CurSalHistID, @CurHire, @CurTerm;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        DECLARE @EmpReadiness NVARCHAR(50) = 'READY';
        DECLARE @EmpBlockReason NVARCHAR(500) = NULL;
        DECLARE @EmpScheduledDays DECIMAL(10,2) = 0.00;
        DECLARE @EmpWorkedDays DECIMAL(10,2) = 0.00;
        DECLARE @EmpOTMins INT = 0;
        DECLARE @EmpUnpaidDays DECIMAL(10,2) = 0.00;
        DECLARE @EmpOTAmount DECIMAL(18,2) = 0.00;
        DECLARE @EmpULAmount DECIMAL(18,2) = 0.00;
        DECLARE @EmpAllowances DECIMAL(18,2) = 0.00;
        DECLARE @EmpFixedDeductions DECIMAL(18,2) = 0.00;
        DECLARE @EmpEmprCost DECIMAL(18,2) = 0.00;
        DECLARE @EmpNonGrossNet DECIMAL(18,2) = 0.00;

        -- Use the same dated shift and holiday calendar as ProcessEmployeePayroll.
        DECLARE @PreviewHireDate DATE = COALESCE(@CurHire,
            (SELECT CAST([CreatedDate] AS DATE) FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @CurEmpID));
        DECLARE @PreviewStart DATE = CASE WHEN @PreviewHireDate > @StartDate THEN @PreviewHireDate ELSE @StartDate END;
        DECLARE @PreviewEnd DATE = CASE WHEN @CurTerm IS NOT NULL AND @CurTerm < @EndDate THEN @CurTerm ELSE @EndDate END;
        IF @PreviewStart <= @PreviewEnd
        BEGIN
            ;WITH PreviewDates AS (
                SELECT @PreviewStart AS [Dt]
                UNION ALL
                SELECT DATEADD(day, 1, [Dt]) FROM PreviewDates WHERE [Dt] < @PreviewEnd
            ), PreviewSchedule AS (
                SELECT d.[Dt],
                    CASE
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 0 AND ws.[IsMonday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 1 AND ws.[IsTuesday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 2 AND ws.[IsWednesday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 3 AND ws.[IsThursday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 4 AND ws.[IsFriday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 5 AND ws.[IsSaturday] = 1 THEN 1
                        WHEN ((DATEDIFF(day, '1900-01-01', d.[Dt]) % 7) + 7) % 7 = 6 AND ws.[IsSunday] = 1 THEN 1
                        ELSE 0 END AS [IsWorkDay],
                    h.[HolidayID], h.[IsHalfDay] AS [HolidayIsHalfDay]
                FROM PreviewDates d
                JOIN [dbo].[GP_EmployeeShiftAssignments] sa
                    ON sa.[EmployeeID] = @CurEmpID AND sa.[IsActive] = 1
                   AND sa.[EffectiveFrom] <= d.[Dt]
                   AND (sa.[EffectiveTo] IS NULL OR sa.[EffectiveTo] >= d.[Dt])
                JOIN [dbo].[GP_WorkShifts] ws ON ws.[ShiftID] = sa.[ShiftID] AND ws.[IsActive] = 1
                OUTER APPLY (
                    SELECT TOP 1 h.[HolidayID], h.[IsHalfDay]
                    FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND (
                          h.[HolidayDate] = d.[Dt]
                          OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[Dt]) AND DAY(h.[HolidayDate]) = DAY(d.[Dt]))
                      )
                    ORDER BY CASE WHEN h.[HolidayDate] = d.[Dt] THEN 0 ELSE 1 END, h.[HolidayID]
                ) h
            )
            SELECT @EmpScheduledDays = CAST(ISNULL(SUM(CASE
                WHEN [IsWorkDay] = 0 THEN 0.0
                WHEN [HolidayID] IS NOT NULL THEN CASE WHEN [HolidayIsHalfDay] = 1 THEN 0.5 ELSE 0.0 END
                ELSE 1.0 END), 0.00) AS DECIMAL(10,2))
            FROM PreviewSchedule OPTION (MAXRECURSION 366);
        END

        IF @EmpScheduledDays <= 0
        BEGIN
            SET @EmpReadiness = 'BLOCKED_MISSING_SHIFT';
            SET @EmpBlockReason = 'No scheduled working days could be resolved from shifts and holidays.';
        END

        -- Check Settings
        IF @StdDailyHours IS NULL
        BEGIN
            SET @EmpReadiness = 'BLOCKED_MISSING_PAYROLL_SETTINGS';
            SET @EmpBlockReason = 'No active organizational payroll policy configured.';
        END
        -- Check Salary Structure
        ELSE IF @CurSalHistID IS NULL OR @CurBasic <= 0
        BEGIN
            SET @EmpReadiness = 'BLOCKED_MISSING_SALARY';
            SET @EmpBlockReason = 'No active salary structure or valid basic salary.';
        END
        ELSE
        BEGIN
            -- Check Shift assignment
            IF NOT EXISTS (
                SELECT 1 FROM [dbo].[GP_EmployeeShiftAssignments]
                WHERE [EmployeeID] = @CurEmpID AND [IsActive] = 1
                  AND [EffectiveFrom] <= @EndDate
                  AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @StartDate)
            )
            BEGIN
                SET @EmpReadiness = 'BLOCKED_MISSING_SHIFT';
                SET @EmpBlockReason = 'No active work shift assignment covering this period.';
            END
            ELSE
            BEGIN
                -- Check Pending Attendance Corrections
                IF OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]', N'U') IS NOT NULL AND EXISTS (
                    SELECT 1 FROM [dbo].[GP_AttendanceCorrections] ac
                    JOIN [dbo].[GP_AttendanceRecords] ar ON ar.[AttendanceRecordID] = ac.[AttendanceRecordID]
                    WHERE ac.[EmployeeID] = @CurEmpID
                      AND ac.[RequestStatus] IN ('PENDING', 'PENDING_MANAGER', 'PENDING_HR', 'SUBMITTED')
                      AND ar.[AttendanceDate] BETWEEN @StartDate AND @EndDate
                )
                BEGIN
                    SET @EmpReadiness = 'BLOCKED_PENDING_ATTENDANCE_CORRECTION';
                    SET @EmpBlockReason = 'Pending attendance correction request(s) must be approved or rejected.';
                END
                -- Check Pending Leaves
                ELSE IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_LeaveRequests] lr
                    WHERE lr.[EmployeeID] = @CurEmpID AND lr.[IsActive] = 1
                      AND lr.[RequestStatus] IN ('PENDING_MANAGER', 'PENDING_HR', 'PENDING')
                      AND lr.[StartDate] <= @EndDate AND lr.[EndDate] >= @StartDate
                )
                BEGIN
                    SET @EmpReadiness = 'BLOCKED_PENDING_LEAVE';
                    SET @EmpBlockReason = 'Pending leave request(s) must be approved or rejected.';
                END
                ELSE
                BEGIN
                    -- Check Attendance
                    DECLARE @AttLogCount INT = 0;
                    DECLARE @UnfinalizedAttCount INT = 0;
                    DECLARE @UnapprovedOTMins INT = 0;

                    SELECT
                        @AttLogCount = COUNT(DISTINCT a.[AttendanceDate]),
                        @UnfinalizedAttCount = SUM(CASE WHEN a.[IsFinalized] = 0 THEN 1 ELSE 0 END),
                        @UnapprovedOTMins = ISNULL(SUM(CASE WHEN a.[IsFinalized] = 0 AND a.[OvertimeMinutes] > 0 THEN a.[OvertimeMinutes] ELSE 0 END), 0)
                    FROM [dbo].[GP_AttendanceRecords] a
                    WHERE a.[EmployeeID] = @CurEmpID AND a.[AttendanceDate] BETWEEN @StartDate AND @EndDate;

                    SELECT
                        @EmpWorkedDays = CAST(ISNULL(SUM(CASE WHEN [AttendanceStatus] IN ('PRESENT', 'LATE', 'EARLY_DEPARTURE', 'LATE_AND_EARLY') THEN 1.0 WHEN [AttendanceStatus] = 'HALF_DAY' THEN 0.5 ELSE 0.0 END), 0.0) AS DECIMAL(10,2)),
                        @EmpOTMins = ISNULL(SUM([DailyOT]), 0)
                    FROM (
                        SELECT
                            a.[AttendanceDate],
                            MAX(a.[AttendanceStatus]) AS [AttendanceStatus],
                            MAX(CASE WHEN @ReqAppOT = 1 THEN (CASE WHEN a.[IsFinalized] = 1 THEN a.[OvertimeMinutes] ELSE 0 END) ELSE a.[OvertimeMinutes] END) AS [DailyOT]
                        FROM [dbo].[GP_AttendanceRecords] a
                        WHERE a.[EmployeeID] = @CurEmpID
                          AND a.[AttendanceDate] BETWEEN @StartDate AND @EndDate
                          AND (
                              (@ReqAppAtt = 1 AND a.[IsFinalized] = 1)
                              OR
                              (@ReqAppAtt = 0 AND (a.[IsFinalized] = 1 OR a.[ProcessingStatus] = 'PROCESSED'))
                          )
                        GROUP BY a.[AttendanceDate]
                    ) att;

                    IF @AttLogCount = 0 AND @MissingAttPolicy IN ('BLOCK', 'BLOCK_EMPLOYEE', 'BLOCK_BATCH')
                    BEGIN
                        SET @EmpReadiness = 'BLOCKED_MISSING_ATTENDANCE';
                        SET @EmpBlockReason = 'Missing attendance records block payroll calculation per policy.';
                    END
                    ELSE IF @ReqAppAtt = 1 AND @UnfinalizedAttCount > 0
                    BEGIN
                        SET @EmpReadiness = 'BLOCKED_MISSING_ATTENDANCE';
                        SET @EmpBlockReason = CONCAT('Employee has ', @UnfinalizedAttCount, ' unapproved attendance record(s).');
                    END
                    ELSE IF @ReqAppOT = 1 AND @UnapprovedOTMins > 0 AND (@OtPolicy IS NULL OR @OtPolicy <> 'NONE')
                    BEGIN
                        SET @EmpReadiness = 'BLOCKED_UNAPPROVED_OVERTIME';
                        SET @EmpBlockReason = CONCAT('Employee has ', @UnapprovedOTMins, ' minutes of overtime on unfinalized attendance record(s). Finalize attendance before processing.');
                    END
                END
            END
        END

        -- Calculate preview amounts
        -- Unpaid leaves
        SELECT @EmpUnpaidDays = ISNULL(SUM(
            CASE
                WHEN lr.[IsHalfDay] = 1 THEN 0.5
                ELSE (DATEDIFF(day, CASE WHEN lr.[StartDate] < @StartDate THEN @StartDate ELSE lr.[StartDate] END,
                                    CASE WHEN lr.[EndDate] > @EndDate THEN @EndDate ELSE lr.[EndDate] END) + 1) * 1.0
            END
        ), 0.00)
        FROM [dbo].[GP_LeaveRequests] lr
        JOIN [dbo].[GP_LeaveTypes] lt ON lt.[LeaveTypeID] = lr.[LeaveTypeID]
        WHERE lr.[EmployeeID] = @CurEmpID AND lr.[IsActive] = 1 AND lr.[RequestStatus] = 'APPROVED'
          AND lt.[IsPaid] = 0
          AND lr.[StartDate] <= @EndDate AND lr.[EndDate] >= @StartDate;

        DECLARE @DailyRatePreview DECIMAL(18,4) = ROUND(@CurBasic / 30.00, 4);
        IF @UnpaidPolicy = 'BASIC_SCHEDULED_DAYS' SET @DailyRatePreview = ROUND(@CurBasic / NULLIF(@EmpScheduledDays, 0), 4);
        IF @UnpaidPolicy = 'BASIC_CALENDAR_DAYS' SET @DailyRatePreview = ROUND(@CurBasic / NULLIF(DATEDIFF(day, @StartDate, @EndDate) + 1, 0), 4);

        IF @EmpUnpaidDays > 0 AND @UnpaidPolicy <> 'NONE' AND @DailyRatePreview IS NOT NULL
            SET @EmpULAmount = ROUND(@DailyRatePreview * @EmpUnpaidDays, 2);

        -- Mirror the calculation engine's ordered component bases and financial flags.
        DECLARE @PreviewGrossBase DECIMAL(18,2) = @CurBasic;
        DECLARE @PreviewTaxableBase DECIMAL(18,2) = @CurBasic;
        DECLARE @PreviewPensionableBase DECIMAL(18,2) = @CurBasic;
        DECLARE @PreviewCompType NVARCHAR(50), @PreviewCalcType NVARCHAR(50), @PreviewPctBase NVARCHAR(50);
        DECLARE @PreviewValue DECIMAL(18,4), @PreviewIsTax BIT, @PreviewIsPen BIT, @PreviewGrossAff BIT, @PreviewNetAff BIT;
        DECLARE @PreviewAmount DECIMAL(18,2), @PreviewBase DECIMAL(18,2);

        DECLARE previewComponents CURSOR LOCAL FAST_FORWARD FOR
            SELECT sc.[ComponentType],
                   UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])),
                   UPPER(ISNULL(esc.[OverridePercentageBase], sc.[PercentageBase])),
                   CASE WHEN UPPER(ISNULL(esc.[OverrideCalculationType], sc.[CalculationType])) = 'PERCENTAGE'
                        THEN ISNULL(esc.[OverridePercentage], sc.[DefaultPercentage])
                        ELSE ISNULL(esc.[OverrideAmount], sc.[DefaultAmount]) END,
                   sc.[IsTaxable], sc.[IsPensionable], sc.[AffectsGrossSalary], sc.[AffectsNetSalary]
            FROM [dbo].[GP_EmployeeSalaryComponents] esc
            JOIN [dbo].[GP_SalaryComponents] sc ON sc.[SalaryComponentID] = esc.[SalaryComponentID]
            WHERE esc.[SalaryHistoryID] = @CurSalHistID
              AND esc.[IsActive] = 1 AND sc.[IsActive] = 1
              AND sc.[SalaryComponentID] NOT IN (ISNULL(@OtCompID, -1), ISNULL(@UnpaidCompID, -1))
              AND (esc.[EffectiveFrom] IS NULL OR esc.[EffectiveFrom] <= @EndDate)
              AND (esc.[EffectiveTo] IS NULL OR esc.[EffectiveTo] >= @StartDate)
            ORDER BY sc.[CalculationOrder], sc.[SalaryComponentID];

        OPEN previewComponents;
        FETCH NEXT FROM previewComponents INTO @PreviewCompType, @PreviewCalcType, @PreviewPctBase,
            @PreviewValue, @PreviewIsTax, @PreviewIsPen, @PreviewGrossAff, @PreviewNetAff;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @PreviewBase = CASE @PreviewPctBase
                WHEN 'GROSS' THEN @PreviewGrossBase
                WHEN 'PENSIONABLE' THEN @PreviewPensionableBase
                WHEN 'TAXABLE' THEN @PreviewTaxableBase
                ELSE @CurBasic END;
            SET @PreviewAmount = CASE WHEN @PreviewCalcType = 'PERCENTAGE'
                THEN ROUND(@PreviewBase * @PreviewValue / 100.00, 2)
                ELSE ROUND(@PreviewValue, 2) END;

            IF @PreviewCompType = 'EARNING'
            BEGIN
                IF @PreviewGrossAff = 1
                BEGIN
                    SET @EmpAllowances = @EmpAllowances + @PreviewAmount;
                    SET @PreviewGrossBase = @PreviewGrossBase + @PreviewAmount;
                END
                ELSE IF @PreviewNetAff = 1
                    SET @EmpNonGrossNet = @EmpNonGrossNet + @PreviewAmount;
                IF @PreviewIsTax = 1 SET @PreviewTaxableBase = @PreviewTaxableBase + @PreviewAmount;
                IF @PreviewIsPen = 1 SET @PreviewPensionableBase = @PreviewPensionableBase + @PreviewAmount;
            END
            ELSE IF @PreviewCompType = 'DEDUCTION' AND @PreviewNetAff = 1
                SET @EmpFixedDeductions = @EmpFixedDeductions + @PreviewAmount;
            ELSE IF @PreviewCompType = 'EMPLOYER_CONTRIBUTION'
                SET @EmpEmprCost = @EmpEmprCost + @PreviewAmount;

            FETCH NEXT FROM previewComponents INTO @PreviewCompType, @PreviewCalcType, @PreviewPctBase,
                @PreviewValue, @PreviewIsTax, @PreviewIsPen, @PreviewGrossAff, @PreviewNetAff;
        END
        CLOSE previewComponents;
        DEALLOCATE previewComponents;

        IF @EmpOTMins > 0 AND @OtPolicy <> 'NONE' AND @StdDailyHours > 0 AND @EmpScheduledDays > 0
        BEGIN
            DECLARE @HHRatePreview DECIMAL(18,4) = ROUND((
                CASE WHEN @OtPolicy = 'GROSS_HOURLY' THEN @PreviewGrossBase ELSE @CurBasic END
                / NULLIF(@EmpScheduledDays, 0)) / @StdDailyHours, 4);
            SET @EmpOTAmount = ROUND((CAST(@EmpOTMins AS DECIMAL(18,4)) / 60.0) * @HHRatePreview * @OtMultiplier, 2);
        END

        DECLARE @EstGross DECIMAL(18,2) = ROUND(@CurBasic + @EmpAllowances + @EmpOTAmount, 2);
        DECLARE @EstDeds DECIMAL(18,2) = ROUND(@EmpFixedDeductions + @EmpULAmount, 2);
        DECLARE @EstNet DECIMAL(18,2) = ROUND(@EstGross - @EstDeds + @EmpNonGrossNet, 2);
        DECLARE @EstEmprCostTotal DECIMAL(18,2) = ROUND(@EstGross + @EmpEmprCost, 2);

        IF @EstNet < 0 AND @EmpReadiness = 'READY'
        BEGIN
            SET @EmpReadiness = 'BLOCKED_INVALID_CONFIGURATION';
            SET @EmpBlockReason = CONCAT('Estimated net salary is negative: ', @EstNet);
        END

        INSERT INTO @PreviewRows (
            [EmployeeID], [EmployeeNumber], [FullName], [DepartmentName], [DesignationName],
            [BasicSalary], [ScheduledWorkingDays], [WorkedDays], [OvertimeMinutes],
            [EstimatedOvertimeAmount], [EstimatedGrossSalary], [EstimatedDeductions],
            [EstimatedNetSalary], [EstimatedEmployerCost], [EstimatedUnpaidLeaveDeduction],
            [ReadinessStatus], [BlockingReason]
        ) VALUES (
            @CurEmpID, @CurEmpNum, @CurFullName, @CurDeptName, @CurDesigName,
            @CurBasic, @EmpScheduledDays, @EmpWorkedDays, @EmpOTMins,
            @EmpOTAmount, @EstGross, @EstDeds,
            @EstNet, @EstEmprCostTotal, @EmpULAmount,
            @EmpReadiness, @EmpBlockReason
        );

        FETCH NEXT FROM previewCur INTO @CurEmpID, @CurEmpNum, @CurFullName, @CurDeptName, @CurDesigName, @CurBasic, @CurSalHistID, @CurHire, @CurTerm;
    END

    CLOSE previewCur;
    DEALLOCATE previewCur;

    -- Result Set 1: Summary KPIs
    SELECT
        @PayrollPeriodID                                                     AS [PayrollPeriodID],
        @PeriodCode                                                          AS [PeriodCode],
        @PeriodName                                                          AS [PeriodName],
        COUNT(*)                                                             AS [TotalEligibleEmployees],
        SUM(CASE WHEN [ReadinessStatus] = 'READY' THEN 1 ELSE 0 END)         AS [ReadyCount],
        SUM(CASE WHEN [ReadinessStatus] <> 'READY' THEN 1 ELSE 0 END)        AS [BlockedCount],
        0                                                                    AS [WarningCount],
        ISNULL(SUM(CASE WHEN [ReadinessStatus] = 'READY' THEN [EstimatedGrossSalary] ELSE 0.00 END), 0.00) AS [EstimatedGrossSalary],
        ISNULL(SUM(CASE WHEN [ReadinessStatus] = 'READY' THEN [EstimatedNetSalary] ELSE 0.00 END), 0.00)   AS [EstimatedNetSalary],
        ISNULL(SUM(CASE WHEN [ReadinessStatus] = 'READY' THEN [EstimatedEmployerCost] ELSE 0.00 END), 0.00) AS [EstimatedEmployerCost],
        ISNULL(SUM(CASE WHEN [ReadinessStatus] = 'READY' THEN [EstimatedOvertimeAmount] ELSE 0.00 END), 0.00) AS [EstimatedOvertimeAmount],
        ISNULL(SUM(CASE WHEN [ReadinessStatus] = 'READY' THEN [EstimatedUnpaidLeaveDeduction] ELSE 0.00 END), 0.00) AS [EstimatedUnpaidLeaveDeduction]
    FROM @PreviewRows;

    -- Result Set 2: Paginated Rows
    ;WITH FilteredRows AS (
        SELECT
            r.*,
            COUNT(*) OVER() AS [TotalCount]
        FROM @PreviewRows r
        WHERE (@ReadinessStatus = 'ALL')
           OR (@ReadinessStatus = 'READY' AND r.[ReadinessStatus] = 'READY')
           OR (@ReadinessStatus = 'BLOCKED' AND r.[ReadinessStatus] <> 'READY')
           OR (@ReadinessStatus = r.[ReadinessStatus])
    )
    SELECT *
    FROM FilteredRows
    ORDER BY CASE WHEN [ReadinessStatus] = 'READY' THEN 1 ELSE 0 END, [EmployeeNumber]
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure dbo.GetPayrollPreview';
GO
GO
PRINT '  + Created procedure dbo.ProcessPayrollBatch';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.GetPayrollProcessingSummary
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollProcessingSummary]
    @PayrollPeriodID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    DECLARE @StartDate DATE, @EndDate DATE, @PeriodStatus NVARCHAR(50), @PeriodCode NVARCHAR(50), @PeriodName NVARCHAR(100);
    SELECT
        @PeriodCode   = p.[PeriodCode],
        @PeriodName   = p.[PeriodName],
        @StartDate    = p.[StartDate],
        @EndDate      = p.[EndDate],
        @PeriodStatus = UPPER(ISNULL(p.[Status], p.[PeriodStatus]))
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

    IF @StartDate IS NULL
        THROW 59003, 'Payroll period record not found.', 1;

    DECLARE @EligibleCount INT = 0;
    SELECT @EligibleCount = COUNT(e.[EmployeeID])
    FROM [dbo].[GP_Employees] e
    WHERE e.[IsActive] = 1
      AND ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)) <= @EndDate
      AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= @StartDate);

    SELECT
        @PayrollPeriodID AS [PayrollPeriodID],
        @PeriodCode      AS [PeriodCode],
        @PeriodName      AS [PeriodName],
        @PeriodStatus    AS [PeriodStatus],
        @StartDate       AS [StartDate],
        @EndDate         AS [EndDate],
        @EligibleCount   AS [TotalEligibleCount],
        ISNULL(SUM(CASE WHEN r.[PayrollStatus] = 'DRAFT' AND r.[IsFinalized] = 0 THEN 1 ELSE 0 END), 0) AS [DraftCount],
        ISNULL(SUM(CASE WHEN r.[IsFinalized] = 1 OR r.[PayrollStatus] = 'FINALIZED' THEN 1 ELSE 0 END), 0) AS [FinalizedCount],
        @EligibleCount - COUNT(r.[PayrollRecordID]) AS [PendingCount],
        ISNULL(SUM(CASE WHEN r.[ValidationStatus] = 'ERROR' THEN 1 ELSE 0 END), 0) AS [ErrorCount],
        ISNULL(SUM(CASE WHEN r.[ValidationStatus] = 'WARNING' THEN 1 ELSE 0 END), 0) AS [WarningCount],
        ISNULL(SUM(r.[BasicSalary]), 0.00)                 AS [TotalBasicSalary],
        ISNULL(SUM(r.[TotalEarnings]), 0.00)                AS [TotalEarnings],
        ISNULL(SUM(r.[AllowanceTotal]), 0.00)               AS [TotalAllowances],
        ISNULL(SUM(r.[DeductionTotal]), 0.00)               AS [TotalDeductions],
        ISNULL(SUM(r.[GrossSalary]), 0.00)                  AS [TotalGrossSalary],
        ISNULL(SUM(r.[NetSalary]), 0.00)                    AS [TotalNetSalary],
        ISNULL(SUM(r.[EmployeeContributionTotal]), 0.00)    AS [TotalEmployeeContributions],
        ISNULL(SUM(r.[EmployerContributionTotal]), 0.00)    AS [TotalEmployerContributions],
        ISNULL(SUM(r.[EmployerPayrollCost]), 0.00)          AS [TotalEmployerPayrollCost],
        ISNULL(SUM(r.[EmployeeEpfAmount]), 0.00)            AS [TotalEmployeeEpf],
        ISNULL(SUM(r.[EmployerEpfAmount]), 0.00)            AS [TotalEmployerEpf],
        ISNULL(SUM(r.[EmployerEtfAmount]), 0.00)            AS [TotalEmployerEtf],
        ISNULL(SUM(r.[EmployeeEpfAmount] + r.[EmployerEpfAmount] + r.[EmployerEtfAmount]), 0.00) AS [TotalStatutoryRemittance]
    FROM [dbo].[GP_PayrollRecords] r
    WHERE r.[PayrollPeriodID] = @PayrollPeriodID;
END
GO
PRINT '  + Created procedure dbo.GetPayrollProcessingSummary';
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.GetPayrollProcessingResults
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollProcessingResults]
    @PayrollPeriodID INT,
    @DepartmentID    INT           = NULL,
    @Status          NVARCHAR(50)  = NULL,
    @ValidationFilter NVARCHAR(50) = NULL,
    @SearchTerm      NVARCHAR(100) = NULL,
    @PageNumber      INT           = 1,
    @PageSize        INT           = 50
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 OR @PageSize > 500 SET @PageSize = 50;
    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    SET @Status = NULLIF(UPPER(LTRIM(RTRIM(@Status))), '');
    SET @ValidationFilter = NULLIF(UPPER(LTRIM(RTRIM(@ValidationFilter))), '');
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    IF @SearchTerm IS NOT NULL SET @SearchTerm = '%' + @SearchTerm + '%';

    SELECT
        r.[PayrollRecordID],
        r.[PayrollPeriodID],
        r.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        e.[DepartmentID],
        dept.[DepartmentName],
        e.[DesignationID],
        desig.[DesignationName],
        r.[SalaryHistoryID],
        r.[BasicSalary],
        r.[ScheduledWorkingDays],
        r.[WorkedDays],
        r.[PaidLeaveDays],
        r.[UnpaidLeaveDays],
        r.[AbsentDays],
        r.[OvertimeMinutes],
        r.[OvertimeAmount],
        r.[TotalEarnings],
        r.[AllowanceTotal],
        r.[DeductionTotal],
        r.[GrossSalary],
        r.[NetSalary],
        r.[EmployerPayrollCost],
        ISNULL(r.[EpfQualifyingEarnings], 0.00) AS [EpfQualifyingEarnings],
        ISNULL(r.[EtfQualifyingEarnings], 0.00) AS [EtfQualifyingEarnings],
        ISNULL(r.[EmployeeEpfAmount], 0.00)     AS [EmployeeEpfAmount],
        ISNULL(r.[EmployerEpfAmount], 0.00)     AS [EmployerEpfAmount],
        ISNULL(r.[EmployerEtfAmount], 0.00)     AS [EmployerEtfAmount],
        r.[PayrollStatus],
        r.[ValidationStatus],
        r.[CalculationVersion],
        r.[ProcessedDate],
        r.[IsFinalized],
        r.[FinalizedDate],
        COUNT(*) OVER() AS [TotalRecords]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    WHERE r.[PayrollPeriodID] = @PayrollPeriodID
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@Status IS NULL OR r.[PayrollStatus] = @Status)
      AND (@ValidationFilter IS NULL OR @ValidationFilter = 'ALL' OR r.[ValidationStatus] = @ValidationFilter)
      AND (@SearchTerm IS NULL OR (
          e.[EmployeeNumber] LIKE @SearchTerm
          OR e.[FirstName] LIKE @SearchTerm
          OR e.[LastName] LIKE @SearchTerm
          OR ISNULL(e.[DisplayName], '') LIKE @SearchTerm
          OR CONCAT(e.[FirstName], ' ', e.[LastName]) LIKE @SearchTerm
      ))
    ORDER BY dept.[DepartmentName], e.[EmployeeNumber]
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure dbo.GetPayrollProcessingResults';
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetPayrollRecordDetails
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollRecordDetails]
    @PayrollRecordID BIGINT = NULL,
    @PayrollPeriodID INT    = NULL,
    @EmployeeID      INT    = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollRecordID IS NULL AND (@PayrollPeriodID IS NULL OR @EmployeeID IS NULL)
        THROW 59001, 'Either PayrollRecordID or both PayrollPeriodID and EmployeeID are required.', 1;

    IF @PayrollRecordID IS NULL
    BEGIN
        SELECT @PayrollRecordID = r.[PayrollRecordID]
        FROM [dbo].[GP_PayrollRecords] r
        WHERE r.[PayrollPeriodID] = @PayrollPeriodID AND r.[EmployeeID] = @EmployeeID;
    END

    IF @PayrollRecordID IS NULL
        THROW 59007, 'Payroll record not found.', 1;

    -- 1. Result Set 1: Header
    SELECT
        r.[PayrollRecordID],
        r.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        r.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        e.[DepartmentID],
        dept.[DepartmentName],
        e.[DesignationID],
        desig.[DesignationName],
        r.[SalaryHistoryID],
        r.[BasicSalary],
        r.[ScheduledWorkingDays],
        r.[WorkedDays],
        r.[PaidLeaveDays],
        r.[UnpaidLeaveDays],
        r.[AbsentDays],
        r.[OvertimeMinutes],
        r.[OvertimeAmount],
        r.[TotalEarnings],
        r.[AllowanceTotal],
        r.[DeductionTotal],
        r.[EmployeeContributionTotal],
        r.[EmployerContributionTotal],
        r.[GrossSalary],
        r.[TaxableEarnings],
        r.[PensionableEarnings],
        ISNULL(r.[EpfQualifyingEarnings], 0.00) AS [EpfQualifyingEarnings],
        ISNULL(r.[EtfQualifyingEarnings], 0.00) AS [EtfQualifyingEarnings],
        ISNULL(r.[EmployeeEpfRate], 0.00)       AS [EmployeeEpfRate],
        ISNULL(r.[EmployerEpfRate], 0.00)       AS [EmployerEpfRate],
        ISNULL(r.[EmployerEtfRate], 0.00)       AS [EmployerEtfRate],
        ISNULL(r.[EmployeeEpfAmount], 0.00)     AS [EmployeeEpfAmount],
        ISNULL(r.[EmployerEpfAmount], 0.00)     AS [EmployerEpfAmount],
        ISNULL(r.[EmployerEtfAmount], 0.00)     AS [EmployerEtfAmount],
        r.[NetSalary],
        r.[EmployerPayrollCost],
        r.[PayrollStatus],
        r.[ValidationStatus],
        r.[CalculationVersion],
        r.[ProcessedDate],
        r.[ProcessedBy],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy],
        r.[CreatedDate],
        r.[CreatedBy]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_PayrollPeriods] p ON p.[PayrollPeriodID] = r.[PayrollPeriodID]
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    WHERE r.[PayrollRecordID] = @PayrollRecordID;

    -- 2. Result Set 2: Item Breakdown Snapshots
    SELECT
        i.[PayrollItemID],
        i.[PayrollRecordID],
        i.[SalaryComponentID],
        ISNULL(i.[ComponentCode], i.[ItemCode]) AS [ComponentCode],
        ISNULL(i.[ComponentName], i.[ItemName]) AS [ComponentName],
        ISNULL(i.[ComponentType], i.[ItemType]) AS [ComponentType],
        i.[CalculationType],
        i.[PercentageBase],
        i.[ConfiguredValue],
        i.[CalculationBaseAmount],
        ISNULL(i.[CalculatedAmount], i.[Amount]) AS [CalculatedAmount],
        i.[CalculationOrder],
        i.[Taxable],
        i.[Pensionable],
        i.[GrossAffecting],
        i.[NetAffecting],
        i.[EmployerContribution],
        i.[Remarks]
    FROM [dbo].[GP_PayrollItems] i
    WHERE i.[PayrollRecordID] = @PayrollRecordID
    ORDER BY i.[CalculationOrder], i.[PayrollItemID];

    -- 3. Result Set 3: Validation Messages
    SELECT
        v.[ValidationResultID],
        v.[PayrollPeriodID],
        v.[EmployeeID],
        v.[Severity],
        v.[ValidationCode],
        v.[Message],
        v.[IsResolved],
        v.[CreatedDate]
    FROM [dbo].[GP_PayrollValidationResults] v
    WHERE v.[PayrollPeriodID] = (SELECT [PayrollPeriodID] FROM [dbo].[GP_PayrollRecords] WHERE [PayrollRecordID] = @PayrollRecordID)
      AND v.[EmployeeID] = (SELECT [EmployeeID] FROM [dbo].[GP_PayrollRecords] WHERE [PayrollRecordID] = @PayrollRecordID)
    ORDER BY CASE v.[Severity] WHEN 'ERROR' THEN 1 WHEN 'WARNING' THEN 2 ELSE 3 END, v.[ValidationResultID];
END
GO
PRINT '  + Created procedure dbo.GetPayrollRecordDetails';
GO

-- ============================================================================
-- 9. PROCEDURE: dbo.RecalculateEmployeePayroll
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[RecalculateEmployeePayroll]
    @PayrollRecordID             BIGINT         = NULL,
    @PayrollPeriodID             INT            = NULL,
    @EmployeeID                  INT            = NULL,
    @ScheduledWorkingDaysOverride DECIMAL(10,2) = NULL,
    @BSPUserID                   NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @BSPUserID IS NULL
        THROW 59002, 'User context (BSPUserID) is required.', 1;

    IF @PayrollRecordID IS NULL AND (@PayrollPeriodID IS NULL OR @EmployeeID IS NULL)
        THROW 59001, 'Either PayrollRecordID or both PayrollPeriodID and EmployeeID are required.', 1;

    DECLARE @TranStarted BIT = 0;
    IF @@TRANCOUNT = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @TranStarted = 1;
    END

    BEGIN TRY
        IF @PayrollRecordID IS NOT NULL
        BEGIN
            SELECT
                @PayrollPeriodID = r.[PayrollPeriodID],
                @EmployeeID      = r.[EmployeeID]
            FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
            WHERE r.[PayrollRecordID] = @PayrollRecordID;
        END

        IF @PayrollPeriodID IS NULL OR @EmployeeID IS NULL
            THROW 59007, 'Payroll record not found.', 1;

        DECLARE @IsFinalized BIT = 0;
        SELECT @IsFinalized = r.[IsFinalized]
        FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
        WHERE r.[PayrollPeriodID] = @PayrollPeriodID AND r.[EmployeeID] = @EmployeeID;

        IF @IsFinalized = 1
            THROW 59009, 'Cannot recalculate a finalized and locked payroll record.', 1;

        -- Execute recalculation while maintaining outer transaction and locks
        EXEC dbo.ProcessEmployeePayroll
            @PayrollPeriodID = @PayrollPeriodID,
            @EmployeeID = @EmployeeID,
            @ScheduledWorkingDaysOverride = @ScheduledWorkingDaysOverride,
            @BSPUserID = @BSPUserID,
            @ReturnRecord = 1;

        IF @TranStarted = 1
        BEGIN
            COMMIT TRANSACTION;
            SET @TranStarted = 0;
        END
    END TRY
    BEGIN CATCH
        IF @TranStarted = 1 AND @@TRANCOUNT > 0
        BEGIN
            ROLLBACK TRANSACTION;
            SET @TranStarted = 0;
        END;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.RecalculateEmployeePayroll';
GO

-- ============================================================================
-- 10. PROCEDURE: dbo.FinalizeEmployeePayroll
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[FinalizeEmployeePayroll]
    @PayrollRecordID BIGINT        = NULL,
    @PayrollPeriodID INT           = NULL,
    @EmployeeID      INT           = NULL,
    @BSPUserID       NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @BSPUserID IS NULL
        THROW 59002, 'User context (BSPUserID) is required.', 1;

    IF @PayrollRecordID IS NULL AND (@PayrollPeriodID IS NULL OR @EmployeeID IS NULL)
        THROW 59001, 'Either PayrollRecordID or both PayrollPeriodID and EmployeeID are required.', 1;

    DECLARE @TranStarted BIT = 0;
    IF @@TRANCOUNT = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @TranStarted = 1;
    END

    BEGIN TRY
        IF @PayrollRecordID IS NOT NULL
        BEGIN
            SELECT
                @PayrollPeriodID = r.[PayrollPeriodID],
                @EmployeeID      = r.[EmployeeID]
            FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
            WHERE r.[PayrollRecordID] = @PayrollRecordID;
        END

        IF @PayrollPeriodID IS NULL OR @EmployeeID IS NULL
            THROW 59007, 'Payroll record not found.', 1;

        DECLARE @IsFinalized BIT = 0;
        SELECT
            @PayrollRecordID = r.[PayrollRecordID],
            @IsFinalized     = r.[IsFinalized]
        FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
        WHERE r.[PayrollPeriodID] = @PayrollPeriodID AND r.[EmployeeID] = @EmployeeID;

        IF @IsFinalized = 1
            THROW 59009, 'Payroll record is already finalized.', 1;

        -- Verify NO unresolved blocking ERROR exists
        DECLARE @UnresolvedErrorCount INT = 0;
        SELECT @UnresolvedErrorCount = COUNT(*)
        FROM [dbo].[GP_PayrollValidationResults]
        WHERE [PayrollPeriodID] = @PayrollPeriodID
          AND [EmployeeID] = @EmployeeID
          AND [Severity] = 'ERROR'
          AND [IsResolved] = 0;

        IF @UnresolvedErrorCount > 0
            THROW 59010, 'Cannot finalize payroll record with unresolved blocking validation errors.', 1;

        UPDATE [dbo].[GP_PayrollRecords]
        SET [IsFinalized]    = 1,
            [PayrollStatus]  = 'FINALIZED',
            [FinalizedDate]  = GETDATE(),
            [FinalizedBy]    = @BSPUserID,
            [UpdatedDate]    = GETDATE(),
            [UpdatedBy]      = @BSPUserID
        WHERE [PayrollRecordID] = @PayrollRecordID;

        IF @TranStarted = 1
        BEGIN
            COMMIT TRANSACTION;
            SET @TranStarted = 0;
        END
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    -- Return updated record
    SELECT
        r.[PayrollRecordID],
        r.[PayrollPeriodID],
        r.[EmployeeID],
        r.[PayrollStatus],
        r.[ValidationStatus],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy]
    FROM [dbo].[GP_PayrollRecords] r
    WHERE r.[PayrollRecordID] = @PayrollRecordID;
END
GO
PRINT '  + Created procedure dbo.FinalizeEmployeePayroll';
GO

-- ============================================================================
-- 11. PROCEDURE: dbo.FinalizePayrollPeriod
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[FinalizePayrollPeriod]
    @PayrollPeriodID INT,
    @BSPUserID       NVARCHAR(100),
    @IPAddress       NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    IF @BSPUserID IS NULL
        THROW 59002, 'User context (BSPUserID) is required.', 1;

    DECLARE @TranStarted BIT = 0;
    IF @@TRANCOUNT = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @TranStarted = 1;
    END

    BEGIN TRY
        DECLARE @StartDate DATE, @EndDate DATE, @PeriodStatus NVARCHAR(50), @PeriodCode NVARCHAR(50);
        SELECT
            @PeriodCode   = p.[PeriodCode],
            @StartDate    = p.[StartDate],
            @EndDate      = p.[EndDate],
            @PeriodStatus = UPPER(ISNULL(p.[Status], p.[PeriodStatus]))
        FROM [dbo].[GP_PayrollPeriods] p WITH (UPDLOCK, HOLDLOCK)
        WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

        IF @StartDate IS NULL
            THROW 59003, 'Payroll period record not found.', 1;

        IF @PeriodStatus = 'FINALIZED'
            THROW 59004, 'Payroll period is already finalized and locked.', 1;

        -- Verify exact employee coverage: every active eligible employee must have exactly 1 record
        DECLARE @MissingEligibleCount INT = 0;
        DECLARE @DuplicateRecordCount INT = 0;
        DECLARE @IneligibleRecordCount INT = 0;
        DECLARE @CalculatedCount INT = 0;

        ;WITH EligibleEmployees AS (
            SELECT e.[EmployeeID]
            FROM [dbo].[GP_Employees] e
            WHERE e.[IsActive] = 1
              AND ISNULL(e.[HireDate], CAST(e.[CreatedDate] AS DATE)) <= @EndDate
              AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= @StartDate)
        ),
        PeriodRecords AS (
            SELECT r.[EmployeeID], COUNT(*) AS [RecordCount]
            FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
            WHERE r.[PayrollPeriodID] = @PayrollPeriodID
            GROUP BY r.[EmployeeID]
        )
        SELECT
            @MissingEligibleCount  = COUNT(CASE WHEN ee.[EmployeeID] IS NOT NULL AND pr.[EmployeeID] IS NULL THEN 1 END),
            @DuplicateRecordCount  = COUNT(CASE WHEN pr.[RecordCount] > 1 THEN 1 END),
            @IneligibleRecordCount = COUNT(CASE WHEN pr.[EmployeeID] IS NOT NULL AND ee.[EmployeeID] IS NULL THEN 1 END),
            @CalculatedCount       = COUNT(pr.[EmployeeID])
        FROM EligibleEmployees ee
        FULL OUTER JOIN PeriodRecords pr ON pr.[EmployeeID] = ee.[EmployeeID];

        IF @CalculatedCount = 0
            THROW 59011, 'Cannot finalize period: no calculated payroll records found.', 1;

        IF @IneligibleRecordCount > 0
            THROW 59021, 'Cannot finalize period: one or more payroll records belong to employees outside the eligible employee set.', 1;

        IF @DuplicateRecordCount > 0
            THROW 59012, 'Cannot finalize period: duplicate payroll records exist for one or more employees.', 1;

        -- Verify NO calculated record has unresolved blocking errors or negative net salary
        IF EXISTS (
            SELECT 1
            FROM [dbo].[GP_PayrollRecords] r WITH (UPDLOCK, HOLDLOCK)
            WHERE r.[PayrollPeriodID] = @PayrollPeriodID
              AND (r.[ValidationStatus] = 'ERROR' OR r.[NetSalary] < 0)
        ) OR EXISTS (
            SELECT 1
            FROM [dbo].[GP_PayrollValidationResults] v
            WHERE v.[PayrollPeriodID] = @PayrollPeriodID
              AND v.[Severity] = 'ERROR'
              AND v.[IsResolved] = 0
        )
        BEGIN
            THROW 59010, 'Cannot finalize period: calculated employee records contain unresolved blocking validation errors.', 1;
        END

        IF @MissingEligibleCount > 0
            THROW 59011, 'Cannot finalize period: one or more eligible employees do not have a calculated payroll record.', 1;

        -- 1. Lock all payroll records for period
        UPDATE [dbo].[GP_PayrollRecords]
        SET [IsFinalized]   = 1,
            [PayrollStatus] = 'FINALIZED',
            [FinalizedDate] = GETDATE(),
            [FinalizedBy]   = @BSPUserID,
            [UpdatedDate]   = GETDATE(),
            [UpdatedBy]     = @BSPUserID
        WHERE [PayrollPeriodID] = @PayrollPeriodID;

        -- 2. Update Period Status to FINALIZED
        UPDATE [dbo].[GP_PayrollPeriods]
        SET [Status]        = 'FINALIZED',
            [PeriodStatus]  = 'FINALIZED',
            [FinalizedDate] = GETDATE(),
            [FinalizedBy]   = @BSPUserID,
            [UpdatedDate]   = GETDATE(),
            [UpdatedBy]     = @BSPUserID
        WHERE [PayrollPeriodID] = @PayrollPeriodID;

        -- 3. Audit Trail Logging
        IF OBJECT_ID(N'dbo.usp_InsertAuditTrail', N'P') IS NOT NULL
        BEGIN
            DECLARE @AuditNarration NVARCHAR(MAX) = N'Finalized and locked payroll period: ' + @PeriodCode + N' with ' + CAST(@CalculatedCount AS NVARCHAR(10)) + N' employee records.';
            EXEC dbo.usp_InsertAuditTrail
                @ActionType = N'FINALIZE_PAYROLL_PERIOD',
                @TableName  = N'GP_PayrollPeriods',
                @RecordId   = @PayrollPeriodID,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress,
                @Narration  = @AuditNarration;
        END

        IF @TranStarted = 1
        BEGIN
            COMMIT TRANSACTION;
            SET @TranStarted = 0;
        END
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    -- Return summary
    SELECT
        @PayrollPeriodID AS [PayrollPeriodID],
        @PeriodCode      AS [PeriodCode],
        'FINALIZED'      AS [Status],
        @CalculatedCount AS [FinalizedRecordCount],
        GETDATE()        AS [FinalizedDate],
        @BSPUserID       AS [FinalizedBy];
END
GO
PRINT '  + Created procedure dbo.FinalizePayrollPeriod';
GO

-- ============================================================================
-- 12. PROCEDURE: dbo.GetEpfEtfContributionReport
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEpfEtfContributionReport]
    @PayrollPeriodID INT,
    @DepartmentID    INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59001, 'Valid positive PayrollPeriodID is required.', 1;

    -- Result Set 1: Period Totals & Statutory Summary
    SELECT
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        UPPER(ISNULL(p.[Status], p.[PeriodStatus])) AS [PeriodStatus],
        COUNT(r.[PayrollRecordID]) AS [EmployeeCount],
        ISNULL(SUM(r.[BasicSalary]), 0.00) AS [TotalBasicSalary],
        ISNULL(SUM(r.[GrossSalary]), 0.00) AS [TotalGrossSalary],
        ISNULL(SUM(ISNULL(r.[EpfQualifyingEarnings], 0.00)), 0.00) AS [TotalEpfQualifyingEarnings],
        ISNULL(SUM(ISNULL(r.[EtfQualifyingEarnings], 0.00)), 0.00) AS [TotalEtfQualifyingEarnings],
        ISNULL(SUM(ISNULL(r.[EmployeeEpfAmount], 0.00)), 0.00) AS [TotalEmployeeEpf],
        ISNULL(SUM(ISNULL(r.[EmployerEpfAmount], 0.00)), 0.00) AS [TotalEmployerEpf],
        ISNULL(SUM(ISNULL(r.[EmployeeEpfAmount], 0.00) + ISNULL(r.[EmployerEpfAmount], 0.00)), 0.00) AS [TotalEpfRemittance],
        ISNULL(SUM(ISNULL(r.[EmployerEtfAmount], 0.00)), 0.00) AS [TotalEmployerEtf],
        ISNULL(SUM(ISNULL(r.[EmployeeEpfAmount], 0.00) + ISNULL(r.[EmployerEpfAmount], 0.00) + ISNULL(r.[EmployerEtfAmount], 0.00)), 0.00) AS [TotalStatutoryRemittance]
    FROM [dbo].[GP_PayrollPeriods] p
    LEFT JOIN [dbo].[GP_PayrollRecords] r ON r.[PayrollPeriodID] = p.[PayrollPeriodID]
    LEFT JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
    GROUP BY
        p.[PayrollPeriodID], p.[PeriodCode], p.[PeriodName], p.[PayrollYear], p.[PayrollMonth],
        p.[StartDate], p.[EndDate], UPPER(ISNULL(p.[Status], p.[PeriodStatus]));

    -- Result Set 2: Employee-Level EPF/ETF Reconciliation Rows
    SELECT
        r.[PayrollRecordID],
        r.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        e.[NIC],
        e.[EPFNumber],
        e.[ETFNumber],
        ISNULL(e.[IsEpfApplicable], 1) AS [IsEpfApplicable],
        ISNULL(e.[IsEtfApplicable], 1) AS [IsEtfApplicable],
        dept.[DepartmentName],
        r.[BasicSalary],
        r.[GrossSalary],
        r.[NetSalary],
        ISNULL(r.[EpfQualifyingEarnings], 0.00) AS [EpfQualifyingEarnings],
        ISNULL(r.[EtfQualifyingEarnings], 0.00) AS [EtfQualifyingEarnings],
        ISNULL(r.[EmployeeEpfRate], 0.00) AS [EmployeeEpfRate],
        ISNULL(r.[EmployerEpfRate], 0.00) AS [EmployerEpfRate],
        ISNULL(r.[EmployerEtfRate], 0.00) AS [EmployerEtfRate],
        ISNULL(r.[EmployeeEpfAmount], 0.00) AS [EmployeeEpfAmount],
        ISNULL(r.[EmployerEpfAmount], 0.00) AS [EmployerEpfAmount],
        ISNULL(r.[EmployeeEpfAmount], 0.00) + ISNULL(r.[EmployerEpfAmount], 0.00) AS [TotalEpfAmount],
        ISNULL(r.[EmployerEtfAmount], 0.00) AS [EmployerEtfAmount],
        ISNULL(r.[EmployeeEpfAmount], 0.00) + ISNULL(r.[EmployerEpfAmount], 0.00) + ISNULL(r.[EmployerEtfAmount], 0.00) AS [TotalStatutoryRemittance],
        r.[PayrollStatus],
        r.[IsFinalized]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    WHERE r.[PayrollPeriodID] = @PayrollPeriodID
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
    ORDER BY dept.[DepartmentName], e.[EmployeeNumber];
END
GO
PRINT '  + Created procedure dbo.GetEpfEtfContributionReport';
GO

PRINT '==================================================================';
PRINT 'PayrollProcessing_StoredProcedures.sql Completed Successfully.';
PRINT '==================================================================';
GO

-- ============================================================================
-- Script: Payslip_StoredProcedures.sql
-- Module: Payroll / Reports Foundation
-- Feature: Salary Slip / Payslip Generation (AccessID 7002)
-- Architecture: FINNECT-DIGITAL COMPLIANT Idempotent Stored Procedures
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Payslip Stored Procedures';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.GetEmployeePayslipData
-- ============================================================================
-- Returns authoritative finalized payslip snapshot data in 3 deterministic
-- result sets: Header (1), Line Items (2), and Attendance Baseline (3).
-- Strictly blocks unfinalized payroll records (error 59102).
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeePayslipData]
    @PayrollRecordID BIGINT,
    @RequestedBy     NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollRecordID IS NULL OR @PayrollRecordID <= 0
        THROW 59101, 'Valid positive PayrollRecordID is required.', 1;

    SET @RequestedBy = NULLIF(LTRIM(RTRIM(@RequestedBy)), '');
    IF @RequestedBy IS NULL
        THROW 59100, 'RequestedBy user identity is required for audit and authorization.', 1;

    -- Verify active company profile exists (blocking requirement 59103)
    DECLARE @CompanyID INT;
    DECLARE @CompanyName NVARCHAR(200);
    DECLARE @CompanyAddress NVARCHAR(250);
    DECLARE @CompanyPhone NVARCHAR(50);
    DECLARE @CompanyEmail NVARCHAR(100);
    DECLARE @CompanyRegistrationNumber NVARCHAR(50);

    SELECT TOP 1
        @CompanyID = c.[CompanyID],
        @CompanyName = NULLIF(LTRIM(RTRIM(c.[CompanyName])), ''),
        @CompanyAddress = NULLIF(LTRIM(RTRIM(
            CONCAT(
                c.[AddressLine1],
                CASE WHEN NULLIF(LTRIM(RTRIM(c.[AddressLine2])), '') IS NOT NULL THEN ', ' + LTRIM(RTRIM(c.[AddressLine2])) ELSE '' END,
                CASE WHEN NULLIF(LTRIM(RTRIM(c.[City])), '') IS NOT NULL THEN ', ' + LTRIM(RTRIM(c.[City])) ELSE '' END,
                CASE WHEN NULLIF(LTRIM(RTRIM(c.[Country])), '') IS NOT NULL THEN ', ' + LTRIM(RTRIM(c.[Country])) ELSE '' END
            )
        )), ''),
        @CompanyPhone = NULLIF(LTRIM(RTRIM(c.[Phone])), ''),
        @CompanyEmail = NULLIF(LTRIM(RTRIM(c.[Email])), ''),
        @CompanyRegistrationNumber = NULLIF(LTRIM(RTRIM(c.[RegistrationNumber])), '')
    FROM [dbo].[GP_CompanyProfile] c
    WHERE c.[IsActive] = 1;

    IF @CompanyID IS NULL OR @CompanyName IS NULL
        THROW 59103, 'Active company profile is not configured. Payslip generation and reporting cannot proceed.', 1;

    -- 1. Verify existence and finalized status
    DECLARE @IsFinalized BIT = 0;
    DECLARE @PayrollStatus NVARCHAR(50);
    DECLARE @EmployeeID INT;
    DECLARE @PayrollPeriodID INT;
    DECLARE @PeriodCode NVARCHAR(50);
    DECLARE @EmployeeNumber NVARCHAR(50);

    SELECT
        @IsFinalized     = r.[IsFinalized],
        @PayrollStatus   = UPPER(LTRIM(RTRIM(r.[PayrollStatus]))),
        @EmployeeID      = r.[EmployeeID],
        @PayrollPeriodID = r.[PayrollPeriodID],
        @PeriodCode      = p.[PeriodCode],
        @EmployeeNumber  = e.[EmployeeNumber]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_PayrollPeriods] p ON p.[PayrollPeriodID] = r.[PayrollPeriodID]
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    WHERE r.[PayrollRecordID] = @PayrollRecordID;

    IF @EmployeeID IS NULL
        THROW 59101, 'Payroll record not found.', 1;

    IF @IsFinalized = 0 OR @PayrollStatus <> 'FINALIZED'
        THROW 59102, 'Official payslips can only be generated for finalized payroll records.', 1;

    -- Result Set 1: Header & Company Details
    SELECT
        r.[PayrollRecordID],
        r.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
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
        e.[Email],
        e.[DateOfBirth],
        e.[DepartmentID],
        ISNULL(dept.[DepartmentName], 'Unassigned') AS [DepartmentName],
        e.[DesignationID],
        ISNULL(desig.[DesignationName], 'Staff')    AS [DesignationName],
        e.[BankName],
        e.[BankAccountNo] AS [BankAccountNumber],
        e.[BankBranch],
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
        COALESCE(
            NULLIF(LTRIM(RTRIM(r.[PayslipNumber])), ''),
            'PS-' + p.[PeriodCode] + '-' + e.[EmployeeNumber]
        ) AS [PayslipNumber],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy],
        r.[ProcessedDate],
        r.[ProcessedBy],
        -- Company Information
        @CompanyName                                                      AS [CompanyName],
        ISNULL(@CompanyAddress, '')                                       AS [CompanyAddress],
        ISNULL(@CompanyPhone, '')                                         AS [CompanyPhone],
        ISNULL(@CompanyEmail, '')                                         AS [CompanyEmail],
        ISNULL(@CompanyRegistrationNumber, '')                             AS [CompanyRegistrationNumber]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_PayrollPeriods] p ON p.[PayrollPeriodID] = r.[PayrollPeriodID]
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    WHERE r.[PayrollRecordID] = @PayrollRecordID;

    -- Result Set 2: Persisted Line Items Snapshot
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
      AND i.[IsActive] = 1
    ORDER BY i.[CalculationOrder], i.[PayrollItemID];

    -- Result Set 3: Attendance Baseline Summary
    SELECT
        r.[ScheduledWorkingDays],
        r.[WorkedDays],
        r.[PaidLeaveDays],
        r.[UnpaidLeaveDays],
        r.[AbsentDays],
        r.[OvertimeMinutes],
        r.[OvertimeAmount]
    FROM [dbo].[GP_PayrollRecords] r
    WHERE r.[PayrollRecordID] = @PayrollRecordID;
END
GO
PRINT '  + Created procedure dbo.GetEmployeePayslipData';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetEmployeePayslipHistory
-- ============================================================================
-- Returns paginated finalized payslips for an individual employee (self-service).
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeePayslipHistory]
    @EmployeeID INT,
    @Year       INT = NULL,
    @PageNumber INT = 1,
    @PageSize   INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
        THROW 59101, 'Valid positive EmployeeID is required.', 1;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 OR @PageSize > 100 SET @PageSize = 20;
    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    SELECT
        r.[PayrollRecordID],
        r.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        e.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        ISNULL(dept.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(desig.[DesignationName], 'Staff')    AS [DesignationName],
        r.[BasicSalary],
        r.[TotalEarnings],
        r.[AllowanceTotal],
        r.[DeductionTotal],
        r.[GrossSalary],
        r.[NetSalary],
        r.[ScheduledWorkingDays],
        r.[WorkedDays],
        r.[PaidLeaveDays],
        r.[UnpaidLeaveDays],
        r.[OvertimeMinutes],
        r.[OvertimeAmount],
        r.[PayrollStatus],
        r.[IsFinalized],
        r.[FinalizedDate],
        COALESCE(
            NULLIF(LTRIM(RTRIM(r.[PayslipNumber])), ''),
            'PS-' + p.[PeriodCode] + '-' + e.[EmployeeNumber]
        ) AS [PayslipNumber],
        COUNT(*) OVER() AS [TotalRecords]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_PayrollPeriods] p ON p.[PayrollPeriodID] = r.[PayrollPeriodID]
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    WHERE r.[EmployeeID] = @EmployeeID
      AND r.[IsFinalized] = 1
      AND r.[PayrollStatus] = 'FINALIZED'
      AND (@Year IS NULL OR p.[PayrollYear] = @Year)
    ORDER BY p.[PayrollYear] DESC, p.[PayrollMonth] DESC, r.[PayrollRecordID] DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure dbo.GetEmployeePayslipHistory';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetPayrollPeriodPayslipEmployees
-- ============================================================================
-- Returns paginated finalized payslip-ready employees for a payroll period.
-- Used by HR/payroll management (AccessID 7002).
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollPeriodPayslipEmployees]
    @PayrollPeriodID INT,
    @DepartmentID    INT           = NULL,
    @EmployeeID      INT           = NULL,
    @SearchTerm      NVARCHAR(100) = NULL,
    @PageNumber      INT           = 1,
    @PageSize        INT           = 50
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59101, 'Valid positive PayrollPeriodID is required.', 1;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 OR @PageSize > 500 SET @PageSize = 50;
    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    IF @SearchTerm IS NOT NULL SET @SearchTerm = '%' + @SearchTerm + '%';

    SELECT
        r.[PayrollRecordID],
        r.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        e.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        e.[DepartmentID],
        ISNULL(dept.[DepartmentName], 'Unassigned') AS [DepartmentName],
        e.[DesignationID],
        ISNULL(desig.[DesignationName], 'Staff')    AS [DesignationName],
        r.[BasicSalary],
        r.[TotalEarnings],
        r.[AllowanceTotal],
        r.[DeductionTotal],
        r.[GrossSalary],
        r.[NetSalary],
        r.[EmployerPayrollCost],
        r.[ScheduledWorkingDays],
        r.[WorkedDays],
        r.[OvertimeMinutes],
        r.[OvertimeAmount],
        r.[PayrollStatus],
        r.[ValidationStatus],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy],
        COALESCE(
            NULLIF(LTRIM(RTRIM(r.[PayslipNumber])), ''),
            'PS-' + p.[PeriodCode] + '-' + e.[EmployeeNumber]
        ) AS [PayslipNumber],
        COUNT(*) OVER() AS [TotalRecords]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_PayrollPeriods] p ON p.[PayrollPeriodID] = r.[PayrollPeriodID]
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    WHERE r.[PayrollPeriodID] = @PayrollPeriodID
      AND r.[IsFinalized] = 1
      AND r.[PayrollStatus] = 'FINALIZED'
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR e.[EmployeeID] = @EmployeeID)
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
PRINT '  + Created procedure dbo.GetPayrollPeriodPayslipEmployees';
GO

PRINT '==================================================================';
PRINT 'Payslip Stored Procedures Deployed Successfully.';
PRINT '==================================================================';
GO

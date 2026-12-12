-- ============================================================================
-- Script: Reports_StoredProcedures.sql
-- Module: Payroll / Reports Foundation
-- Feature: Payroll Register Report Export (AccessID 7002)
-- Architecture: FINNECT-DIGITAL COMPLIANT Idempotent Stored Procedures
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Reports Stored Procedures';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.GetPayrollRegisterReport
-- ============================================================================
-- Returns comprehensive payroll register data for a payroll period
-- in 2 result sets:
--   Result Set 1: Period Metadata and Summary Totals
--   Result Set 2: Finalized Employee Payroll Rows
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollRegisterReport]
    @PayrollPeriodID INT,
    @DepartmentID    INT           = NULL,
    @EmployeeID      INT           = NULL,
    @RequestedBy     NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        THROW 59101, 'Valid positive PayrollPeriodID is required.', 1;

    SET @RequestedBy = NULLIF(LTRIM(RTRIM(@RequestedBy)), '');
    IF @RequestedBy IS NULL
        THROW 59100, 'RequestedBy user identity is required for audit and authorization.', 1;

    -- Verify active company profile exists (blocking requirement 59103)
    DECLARE @CompanyID INT;
    DECLARE @CompanyName NVARCHAR(200);
    DECLARE @CompanyAddress NVARCHAR(250);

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
        )), '')
    FROM [dbo].[GP_CompanyProfile] c
    WHERE c.[IsActive] = 1;

    IF @CompanyID IS NULL OR @CompanyName IS NULL
        THROW 59103, 'Active company profile is not configured. Payslip generation and reporting cannot proceed.', 1;

    -- 1. Verify existence of payroll period
    DECLARE @PeriodCode NVARCHAR(50);
    DECLARE @PeriodName NVARCHAR(100);
    DECLARE @PayrollYear INT;
    DECLARE @PayrollMonth INT;
    DECLARE @StartDate DATE;
    DECLARE @EndDate DATE;
    DECLARE @PaymentDate DATE;
    DECLARE @PeriodStatus NVARCHAR(50);

    SELECT
        @PeriodCode   = p.[PeriodCode],
        @PeriodName   = p.[PeriodName],
        @PayrollYear  = p.[PayrollYear],
        @PayrollMonth = p.[PayrollMonth],
        @StartDate    = p.[StartDate],
        @EndDate      = p.[EndDate],
        @PaymentDate  = p.[PaymentDate],
        @PeriodStatus = p.[PeriodStatus]
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;

    IF @PeriodCode IS NULL
        THROW 59101, 'Payroll period not found.', 1;

    -- Result Set 1: Metadata & Filtered Summary Totals
    SELECT
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        p.[PeriodStatus],
        @CompanyName                                    AS [CompanyName],
        ISNULL(@CompanyAddress, '')                     AS [CompanyAddress],
        COUNT(r.[PayrollRecordID])                      AS [TotalRecordCount],
        ISNULL(SUM(r.[BasicSalary]), 0.00)              AS [TotalBasicSalary],
        ISNULL(SUM(r.[AllowanceTotal]), 0.00)           AS [TotalAllowances],
        ISNULL(SUM(r.[GrossSalary]), 0.00)              AS [TotalGrossSalary],
        ISNULL(SUM(r.[EmployeeContributionTotal]), 0.00)AS [TotalEmployeeContributions],
        ISNULL(SUM(r.[DeductionTotal]), 0.00)           AS [TotalDeductions],
        ISNULL(SUM(r.[NetSalary]), 0.00)                AS [TotalNetSalary],
        ISNULL(SUM(r.[EmployerContributionTotal]), 0.00)AS [TotalEmployerContributions],
        ISNULL(SUM(r.[EmployerPayrollCost]), 0.00)      AS [TotalEmployerPayrollCost],
        GETDATE()                                       AS [GeneratedDate],
        @RequestedBy                                    AS [GeneratedBy]
    FROM [dbo].[GP_PayrollPeriods] p
    LEFT JOIN [dbo].[GP_PayrollRecords] r
        ON r.[PayrollPeriodID] = p.[PayrollPeriodID]
       AND r.[IsFinalized] = 1
       AND r.[PayrollStatus] = 'FINALIZED'
       AND (@DepartmentID IS NULL OR EXISTS (SELECT 1 FROM [dbo].[GP_Employees] e1 WHERE e1.[EmployeeID] = r.[EmployeeID] AND e1.[DepartmentID] = @DepartmentID))
       AND (@EmployeeID IS NULL OR r.[EmployeeID] = @EmployeeID)
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID
    GROUP BY
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        p.[PeriodStatus];

    -- Result Set 2: Finalized Employee Rows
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
        e.[NIC],
        ISNULL(dept.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(desig.[DesignationName], 'Staff')    AS [DesignationName],
        e.[BankName],
        e.[BankAccountNo] AS [BankAccountNumber],
        e.[BankBranch],
        r.[ScheduledWorkingDays],
        r.[WorkedDays],
        r.[PaidLeaveDays],
        r.[UnpaidLeaveDays],
        r.[AbsentDays],
        r.[OvertimeMinutes],
        r.[OvertimeAmount],
        r.[BasicSalary],
        r.[AllowanceTotal],
        r.[GrossSalary],
        r.[EmployeeContributionTotal],
        r.[DeductionTotal],
        r.[NetSalary],
        r.[EmployerContributionTotal],
        r.[EmployerPayrollCost],
        COALESCE(
            NULLIF(LTRIM(RTRIM(r.[PayslipNumber])), ''),
            'PS-' + @PeriodCode + '-' + e.[EmployeeNumber]
        ) AS [PayslipNumber],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy]
    FROM [dbo].[GP_PayrollRecords] r
    JOIN [dbo].[GP_Employees] e ON e.[EmployeeID] = r.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON desig.[DesignationID] = e.[DesignationID]
    WHERE r.[PayrollPeriodID] = @PayrollPeriodID
      AND r.[IsFinalized] = 1
      AND r.[PayrollStatus] = 'FINALIZED'
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR r.[EmployeeID] = @EmployeeID)
    ORDER BY dept.[DepartmentName], e.[EmployeeNumber];
END
GO
PRINT '  + Created procedure dbo.GetPayrollRegisterReport';
GO

PRINT '==================================================================';
PRINT 'Reports Stored Procedures Deployed Successfully.';
PRINT '==================================================================';
GO

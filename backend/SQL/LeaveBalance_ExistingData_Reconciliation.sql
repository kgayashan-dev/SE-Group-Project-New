-- ============================================================================
-- GroupProject Database - Existing Data Leave Balance Reconciliation
-- Script: backend/SQL/LeaveBalance_ExistingData_Reconciliation.sql
-- Description: Reconciles all active employees with active leave types for
--              the current calendar year, ensuring zero missing balance rows.
-- Safety: Fully idempotent. Never overwrites or resets existing balances.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '============================================================================';
PRINT '>>> Starting Leave Balance Reconciliation for Existing Data...';
PRINT '============================================================================';
GO

DECLARE @CurrentYear INT = YEAR(GETDATE());
PRINT 'Target Leave Year: ' + CAST(@CurrentYear AS NVARCHAR(10));

-- ----------------------------------------------------------------------------
-- 1. PRE-RECONCILIATION AUDIT
-- ----------------------------------------------------------------------------
PRINT '--- Step 1: Pre-Reconciliation Audit ---';

DECLARE @ActiveEmployeesCount INT;
DECLARE @ActiveLeaveTypesCount INT;
DECLARE @ExpectedCombinationsCount INT;
DECLARE @ExistingBalancesCount INT;
DECLARE @MissingBalancesCount INT;
DECLARE @DuplicateBalancesCount INT;

SELECT @ActiveEmployeesCount = COUNT(1) 
FROM [dbo].[GP_Employees] 
WHERE [IsActive] = 1;

SELECT @ActiveLeaveTypesCount = COUNT(1) 
FROM [dbo].[GP_LeaveTypes] 
WHERE [IsActive] = 1;

SET @ExpectedCombinationsCount = @ActiveEmployeesCount * @ActiveLeaveTypesCount;

SELECT @ExistingBalancesCount = COUNT(1)
FROM [dbo].[GP_EmployeeLeaveBalances] b
INNER JOIN [dbo].[GP_Employees] e ON b.[EmployeeID] = e.[EmployeeID] AND e.[IsActive] = 1
INNER JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID] AND lt.[IsActive] = 1
WHERE b.[LeaveYear] = @CurrentYear 
  AND b.[IsActive] = 1;

SELECT @MissingBalancesCount = COUNT(1)
FROM [dbo].[GP_Employees] e
CROSS JOIN [dbo].[GP_LeaveTypes] lt
WHERE e.[IsActive] = 1
  AND lt.[IsActive] = 1
  AND NOT EXISTS (
      SELECT 1 
      FROM [dbo].[GP_EmployeeLeaveBalances] b
      WHERE b.[EmployeeID] = e.[EmployeeID]
        AND b.[LeaveTypeID] = lt.[LeaveTypeID]
        AND b.[LeaveYear] = @CurrentYear
        AND b.[IsActive] = 1
  );

SELECT @DuplicateBalancesCount = COUNT(1)
FROM (
    SELECT [EmployeeID], [LeaveTypeID], [LeaveYear]
    FROM [dbo].[GP_EmployeeLeaveBalances]
    WHERE [LeaveYear] = @CurrentYear AND [IsActive] = 1
    GROUP BY [EmployeeID], [LeaveTypeID], [LeaveYear]
    HAVING COUNT(1) > 1
) dupes;

PRINT '  Active Employees:       ' + CAST(@ActiveEmployeesCount AS NVARCHAR(10));
PRINT '  Active Leave Types:     ' + CAST(@ActiveLeaveTypesCount AS NVARCHAR(10));
PRINT '  Expected Combinations:  ' + CAST(@ExpectedCombinationsCount AS NVARCHAR(10));
PRINT '  Existing Active Rows:   ' + CAST(@ExistingBalancesCount AS NVARCHAR(10));
PRINT '  Missing Balance Rows:   ' + CAST(@MissingBalancesCount AS NVARCHAR(10));
PRINT '  Duplicate Combinations: ' + CAST(@DuplicateBalancesCount AS NVARCHAR(10));
GO

-- ----------------------------------------------------------------------------
-- 2. EXECUTE RECONCILIATION
-- ----------------------------------------------------------------------------
PRINT '--- Step 2: Executing Reconciliation via [dbo].[ReconcileMissingEmployeeLeaveBalances] ---';

DECLARE @CurrentYear INT = YEAR(GETDATE());
EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
    @LeaveYear    = @CurrentYear,
    @LeaveTypeID  = NULL,
    @DepartmentID = NULL,
    @EmployeeID   = NULL,
    @DryRun       = 0,
    @BSPUserID    = N'System_Migration',
    @IPAddress    = '127.0.0.1';
GO

-- ----------------------------------------------------------------------------
-- 3. POST-RECONCILIATION VERIFICATION
-- ----------------------------------------------------------------------------
PRINT '--- Step 3: Post-Reconciliation Verification ---';

DECLARE @CurrentYear INT = YEAR(GETDATE());
DECLARE @PostMissingCount INT;
DECLARE @PostDuplicateCount INT;

SELECT @PostMissingCount = COUNT(1)
FROM [dbo].[GP_Employees] e
CROSS JOIN [dbo].[GP_LeaveTypes] lt
WHERE e.[IsActive] = 1
  AND lt.[IsActive] = 1
  AND NOT EXISTS (
      SELECT 1 
      FROM [dbo].[GP_EmployeeLeaveBalances] b
      WHERE b.[EmployeeID] = e.[EmployeeID]
        AND b.[LeaveTypeID] = lt.[LeaveTypeID]
        AND b.[LeaveYear] = @CurrentYear
        AND b.[IsActive] = 1
  );

SELECT @PostDuplicateCount = COUNT(1)
FROM (
    SELECT [EmployeeID], [LeaveTypeID], [LeaveYear]
    FROM [dbo].[GP_EmployeeLeaveBalances]
    WHERE [LeaveYear] = @CurrentYear AND [IsActive] = 1
    GROUP BY [EmployeeID], [LeaveTypeID], [LeaveYear]
    HAVING COUNT(1) > 1
) dupes;

PRINT '  Post-Reconciliation Missing Balances:   ' + CAST(@PostMissingCount AS NVARCHAR(10));
PRINT '  Post-Reconciliation Duplicate Records:  ' + CAST(@PostDuplicateCount AS NVARCHAR(10));

IF @PostMissingCount > 0
BEGIN
    THROW 50099, 'Reconciliation failed: Missing balance records remain after execution.', 1;
END

IF @PostDuplicateCount > 0
BEGIN
    THROW 50098, 'Reconciliation failed: Duplicate balance records detected.', 1;
END

PRINT '============================================================================';
PRINT '>>> Leave Balance Reconciliation Completed Successfully with ZERO discrepancies.';
PRINT '============================================================================';
GO

-- ============================================================================
-- GroupProject Database - Enterprise Leave Reports Module
-- Script: backend/SQL/Leave_Reporting_StoredProcedures.sql
-- Description: Canonical Stored Procedures for 13 Enterprise Leave Reports
--              Enforces server-side data scoping via ResolveReportDataScope
--              and GetScopedEmployeeIDs with least privilege.
-- Architecture: FINNECT-DIGITAL COMPLIANT Parameterized Stored Procedures
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Enterprise Leave Reporting Stored Procedures';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.GetReport_EmployeeLeaveHistory
-- Category: LEAVE | Scope: SELF, DIRECT_REPORTS, DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeeLeaveHistory]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @EmployeeID       INT          = NULL,
    @DepartmentID     INT          = NULL,
    @LeaveTypeID      INT          = NULL,
    @RequestStatus    NVARCHAR(50) = NULL,
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'EMPLOYEE_LEAVE_HISTORY',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view employee leave history reports.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        lr.[RequestNumber],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        lr.[StartDate],
        lr.[EndDate],
        lr.[RequestedDays],
        lr.[IsHalfDay],
        ISNULL(lr.[HalfDayPeriod], 'Full Day') AS [HalfDayPeriod],
        lr.[RequestStatus],
        lr.[SubmittedDate],
        app.[ApprovalDate],
        ISNULL(cr.[CancellationStatus], CASE WHEN lr.[RequestStatus] = 'CANCELLED' THEN 'CANCELLED' ELSE 'NONE' END) AS [CancellationStatus],
        ISNULL(lr.[Reason], '') AS [Reason]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    OUTER APPLY (
        SELECT TOP 1 lra.[DecisionDate] AS [ApprovalDate]
        FROM [dbo].[GP_LeaveRequestApprovals] lra
        WHERE lra.[LeaveRequestID] = lr.[LeaveRequestID] AND lra.[Decision] = 'APPROVED'
        ORDER BY lra.[ApprovalLevel] DESC, lra.[DecisionDate] DESC
    ) app
    OUTER APPLY (
        SELECT TOP 1 lcr.[CancellationStatus]
        FROM [dbo].[GP_LeaveCancellationRequests] lcr
        WHERE lcr.[LeaveRequestID] = lr.[LeaveRequestID]
        ORDER BY lcr.[CancellationRequestID] DESC
    ) cr
    WHERE (@EmployeeID IS NULL OR lr.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR lr.[LeaveTypeID] = @LeaveTypeID)
      AND (@RequestStatus IS NULL OR lr.[RequestStatus] = @RequestStatus)
      AND (@StartDate IS NULL OR lr.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR lr.[StartDate] <= @EndDate)
    ORDER BY lr.[SubmittedDate] DESC, lr.[LeaveRequestID] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_EmployeeLeaveHistory]';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetReport_EmployeeLeaveBalance
-- Category: LEAVE | Scope: SELF, DIRECT_REPORTS, DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeeLeaveBalance]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @LeaveTypeID      INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NULL SET @Year = YEAR(GETDATE());

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'EMPLOYEE_LEAVE_BALANCE',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view employee leave balance reports.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        b.[LeaveYear] AS [LeaveYear],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        ISNULL(b.[AllocatedDays], 0.0) AS [AllocatedDays],
        ISNULL(b.[CarriedDays], 0.0) AS [CarriedDays],
        ISNULL(b.[AdjustedDays], 0.0) AS [AdjustedDays],
        (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) + ISNULL(b.[AdjustedDays], 0.0)) AS [TotalEntitlement],
        ISNULL(b.[UsedDays], 0.0) AS [UsedDays],
        ISNULL(b.[PendingDays], 0.0) AS [PendingDays],
        (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) + ISNULL(b.[AdjustedDays], 0.0) - ISNULL(b.[UsedDays], 0.0) - ISNULL(b.[PendingDays], 0.0)) AS [RemainingDays],
        ISNULL(b.[UpdatedDate], b.[CreatedDate]) AS [LastUpdated]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN #AllowedEmps ae ON b.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON b.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE b.[LeaveYear] = @Year
      AND (@EmployeeID IS NULL OR b.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR b.[LeaveTypeID] = @LeaveTypeID)
    ORDER BY d.[DepartmentName] ASC, e.[DisplayName] ASC, lt.[LeaveTypeName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_EmployeeLeaveBalance]';
GO

-- Reconcile dbo.GetReport_EmployeeLeaveBalances for backward compatibility with existing tests
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeeLeaveBalances]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL,
    @LeaveTypeID      INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;
    EXEC [dbo].[GetReport_EmployeeLeaveBalance]
        @LoginID = @LoginID,
        @RequestedScope = @RequestedScope,
        @Year = @Year,
        @DepartmentID = @DepartmentID,
        @EmployeeID = NULL,
        @LeaveTypeID = @LeaveTypeID;
END;
GO
PRINT '  * Reconciled alias procedure: [dbo].[GetReport_EmployeeLeaveBalances]';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetReport_EmployeeLeaveUtilization
-- Category: LEAVE | Scope: SELF, DIRECT_REPORTS, DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeeLeaveUtilization]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @LeaveTypeID      INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NULL SET @Year = YEAR(GETDATE());

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'EMPLOYEE_LEAVE_UTILIZATION',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view employee leave utilization reports.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        b.[LeaveYear],
        (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) + ISNULL(b.[AdjustedDays], 0.0)) AS [Entitlement],
        ISNULL(b.[UsedDays], 0.0) AS [UsedAmount],
        ISNULL(b.[PendingDays], 0.0) AS [PendingAmount],
        (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) + ISNULL(b.[AdjustedDays], 0.0) - ISNULL(b.[UsedDays], 0.0) - ISNULL(b.[PendingDays], 0.0)) AS [AvailableAmount],
        CAST(CASE 
            WHEN (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) + ISNULL(b.[AdjustedDays], 0.0)) > 0
            THEN ROUND((ISNULL(b.[UsedDays], 0.0) / (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) + ISNULL(b.[AdjustedDays], 0.0))) * 100.0, 2)
            ELSE 0.0 
        END AS DECIMAL(5,2)) AS [UtilizationPercentage]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN #AllowedEmps ae ON b.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON b.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE b.[LeaveYear] = @Year
      AND (@EmployeeID IS NULL OR b.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR b.[LeaveTypeID] = @LeaveTypeID)
    ORDER BY d.[DepartmentName] ASC, e.[DisplayName] ASC, lt.[LeaveTypeName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_EmployeeLeaveUtilization]';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetReport_LeaveRequestRegister
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveRequestRegister]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @LeaveTypeID      INT          = NULL,
    @RequestStatus    NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_REQUEST_REGISTER',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the leave request register.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        lr.[RequestNumber],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        lr.[StartDate],
        lr.[EndDate],
        lr.[RequestedDays],
        lr.[RequestStatus],
        lr.[SubmittedDate],
        ISNULL(lr.[Reason], '') AS [Reason]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE (@EmployeeID IS NULL OR lr.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR lr.[LeaveTypeID] = @LeaveTypeID)
      AND (@RequestStatus IS NULL OR lr.[RequestStatus] = @RequestStatus)
      AND (@StartDate IS NULL OR lr.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR lr.[StartDate] <= @EndDate)
    ORDER BY lr.[SubmittedDate] DESC, lr.[LeaveRequestID] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveRequestRegister]';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.GetReport_LeaveStatusSummary
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveStatusSummary]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @Year             INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NOT NULL AND @StartDate IS NULL
        SET @StartDate = DATEFROMPARTS(@Year, 1, 1);
    IF @Year IS NOT NULL AND @EndDate IS NULL
        SET @EndDate = DATEFROMPARTS(@Year, 12, 31);

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_STATUS_SUMMARY',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the leave status summary.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        ISNULL(d.[DepartmentCode], 'N/A') AS [DepartmentCode],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        COUNT(lr.[LeaveRequestID]) AS [TotalRequests],
        SUM(CASE WHEN lr.[RequestStatus] = 'DRAFT' THEN 1 ELSE 0 END) AS [DraftCount],
        SUM(CASE WHEN lr.[RequestStatus] = 'PENDING_MANAGER' THEN 1 ELSE 0 END) AS [PendingManagerCount],
        SUM(CASE WHEN lr.[RequestStatus] = 'PENDING_HR' THEN 1 ELSE 0 END) AS [PendingHRCount],
        SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN 1 ELSE 0 END) AS [ApprovedCount],
        SUM(CASE WHEN lr.[RequestStatus] = 'REJECTED' THEN 1 ELSE 0 END) AS [RejectedCount],
        SUM(CASE WHEN lr.[RequestStatus] = 'CANCELLED' THEN 1 ELSE 0 END) AS [CancelledCount],
        SUM(CASE WHEN lr.[RequestStatus] = 'RETURNED' THEN 1 ELSE 0 END) AS [ReturnedCount],
        ISNULL(SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END), 0.0) AS [TotalDaysApproved]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@StartDate IS NULL OR lr.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR lr.[StartDate] <= @EndDate)
    GROUP BY d.[DepartmentCode], d.[DepartmentName]
    ORDER BY d.[DepartmentName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveStatusSummary]';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.GetReport_LeaveByType
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveByType]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @LeaveTypeID      INT          = NULL,
    @Year             INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NOT NULL AND @StartDate IS NULL
        SET @StartDate = DATEFROMPARTS(@Year, 1, 1);
    IF @Year IS NOT NULL AND @EndDate IS NULL
        SET @EndDate = DATEFROMPARTS(@Year, 12, 31);

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_BY_TYPE',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the leave by type report.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        COUNT(lr.[LeaveRequestID]) AS [TotalRequests],
        ISNULL(SUM(lr.[RequestedDays]), 0.0) AS [TotalDaysRequested],
        ISNULL(SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END), 0.0) AS [TotalDaysApproved],
        COUNT(DISTINCT lr.[EmployeeID]) AS [EmployeeCount],
        COUNT(DISTINCT e.[DepartmentID]) AS [DepartmentCount]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR lr.[LeaveTypeID] = @LeaveTypeID)
      AND (@StartDate IS NULL OR lr.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR lr.[StartDate] <= @EndDate)
    GROUP BY lt.[LeaveTypeCode], lt.[LeaveTypeName]
    ORDER BY lt.[LeaveTypeName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveByType]';
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.GetReport_EmployeesOnLeave
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeesOnLeave]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @LeaveTypeID      INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @StartDate IS NULL SET @StartDate = CAST(GETDATE() AS DATE);
    IF @EndDate IS NULL SET @EndDate = DATEADD(DAY, 7, @StartDate);

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'EMPLOYEES_ON_LEAVE',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the employees on leave report.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(des.[DesignationName], 'Unassigned') AS [DesignationName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        lr.[StartDate],
        lr.[EndDate],
        DATEADD(DAY, 1, lr.[EndDate]) AS [ReturnDate],
        lr.[RequestedDays],
        lr.[RequestStatus] AS [CurrentStatus]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    WHERE lr.[RequestStatus] = 'APPROVED'
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR lr.[LeaveTypeID] = @LeaveTypeID)
      AND (lr.[StartDate] <= @EndDate AND lr.[EndDate] >= @StartDate)
    ORDER BY lr.[StartDate] ASC, d.[DepartmentName] ASC, e.[DisplayName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_EmployeesOnLeave]';
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetReport_DepartmentLeaveSummary
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_DepartmentLeaveSummary]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NULL SET @Year = YEAR(GETDATE());

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'DEPARTMENT_LEAVE_SUMMARY',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the department leave summary.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        d.[DepartmentCode],
        d.[DepartmentName],
        COUNT(DISTINCT e.[EmployeeID]) AS [ActiveEmployees],
        COUNT(DISTINCT lr.[LeaveRequestID]) AS [TotalLeaveRequests],
        ISNULL(SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END), 0.0) AS [ApprovedLeaveDays],
        CAST(CASE 
            WHEN COUNT(DISTINCT e.[EmployeeID]) > 0 
            THEN ROUND(ISNULL(SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END), 0.0) / COUNT(DISTINCT e.[EmployeeID]), 1)
            ELSE 0.0 
        END AS DECIMAL(5,1)) AS [AverageDaysPerEmployee],
        ISNULL(bal.[TotalEntitledDays], 0.0) AS [TotalEntitledDays],
        CAST(CASE 
            WHEN ISNULL(bal.[TotalEntitledDays], 0.0) > 0 
            THEN ROUND((ISNULL(SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END), 0.0) / bal.[TotalEntitledDays]) * 100.0, 2)
            ELSE 0.0 
        END AS DECIMAL(5,2)) AS [UtilizationPercentage]
    FROM [dbo].[GP_Departments] d
    INNER JOIN [dbo].[GP_Employees] e ON d.[DepartmentID] = e.[DepartmentID]
    INNER JOIN #AllowedEmps ae ON e.[EmployeeID] = ae.[EmployeeID]
    LEFT JOIN [dbo].[GP_LeaveRequests] lr ON e.[EmployeeID] = lr.[EmployeeID] 
        AND YEAR(lr.[StartDate]) = @Year
    OUTER APPLY (
        SELECT ISNULL(SUM(b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays]), 0.0) AS [TotalEntitledDays]
        FROM [dbo].[GP_EmployeeLeaveBalances] b
        INNER JOIN [dbo].[GP_Employees] be ON b.[EmployeeID] = be.[EmployeeID]
        WHERE be.[DepartmentID] = d.[DepartmentID] AND b.[LeaveYear] = @Year
    ) bal
    WHERE (@DepartmentID IS NULL OR d.[DepartmentID] = @DepartmentID)
    GROUP BY d.[DepartmentCode], d.[DepartmentName], bal.[TotalEntitledDays]
    ORDER BY d.[DepartmentName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_DepartmentLeaveSummary]';
GO

-- ============================================================================
-- 9. PROCEDURE: dbo.GetReport_LeaveCancellation
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveCancellation]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @RequestStatus    NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_CANCELLATION_REPORT',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view leave cancellation reports.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        cr.[CancellationRequestID] AS [CancellationID],
        lr.[RequestNumber],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        lr.[RequestedDays],
        cr.[RequestDate] AS [CancellationRequestDate],
        cr.[CancellationReason],
        cr.[CancellationStatus],
        ISNULL(cr.[ReviewedBy], 'Pending') AS [ReviewedBy],
        cr.[ReviewedDate],
        CASE WHEN cr.[CancellationStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END AS [RestoredBalance]
    FROM [dbo].[GP_LeaveCancellationRequests] cr
    INNER JOIN [dbo].[GP_LeaveRequests] lr ON cr.[LeaveRequestID] = lr.[LeaveRequestID]
    INNER JOIN #AllowedEmps ae ON cr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON cr.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE (@EmployeeID IS NULL OR cr.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@RequestStatus IS NULL OR cr.[CancellationStatus] = @RequestStatus)
      AND (@StartDate IS NULL OR CAST(cr.[RequestDate] AS DATE) >= @StartDate)
      AND (@EndDate IS NULL OR CAST(cr.[RequestDate] AS DATE) <= @EndDate)
    ORDER BY cr.[RequestDate] DESC, cr.[CancellationRequestID] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveCancellation]';
GO

-- ============================================================================
-- 10. PROCEDURE: dbo.GetReport_LeaveBalanceAdjustmentHistory
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveBalanceAdjustmentHistory]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @LeaveTypeID      INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NULL SET @Year = YEAR(GETDATE());

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_BALANCE_ADJUSTMENT_HISTORY',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view leave balance adjustment history.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        a.[AdjustmentID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        ISNULL(lt.[LeaveTypeName], 'Unknown') AS [LeaveTypeName],
        a.[LeaveYear],
        a.[PreviousAdjustmentDays],
        a.[AdjustmentDays],
        a.[NewAdjustmentDays],
        a.[Reason],
        ISNULL(a.[CreatedBy], 'System') AS [PerformedBy],
        a.[CreatedDate] AS [AdjustmentDate]
    FROM [dbo].[GP_LeaveBalanceAdjustments] a
    INNER JOIN #AllowedEmps ae ON a.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON a.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE a.[LeaveYear] = @Year
      AND (@EmployeeID IS NULL OR a.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR a.[LeaveTypeID] = @LeaveTypeID)
    ORDER BY a.[CreatedDate] DESC, a.[AdjustmentID] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveBalanceAdjustmentHistory]';
GO

-- ============================================================================
-- 11. PROCEDURE: dbo.GetReport_LeaveApprovalHistory
-- Category: LEAVE | Scope: SELF, DIRECT_REPORTS, DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveApprovalHistory]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @Decision         NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_APPROVAL_HISTORY',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view leave approval history.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = @EmployeeID;

    IF @EmployeeID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #AllowedEmps WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        DROP TABLE #AllowedEmps;
        THROW 59403, 'Access Denied: Requested employee is outside your authorized reporting data scope.', 1;
    END

    SELECT
        lra.[LeaveApprovalID] AS [ApprovalID],
        lr.[RequestNumber],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        lra.[ApprovalLevel],
        ISNULL(lra.[ApproverRole], CASE WHEN lra.[ApprovalLevel] = 1 THEN 'Reporting Manager' ELSE 'HR Administrator' END) AS [ApproverRole],
        COALESCE(appEmp.[DisplayName], CONCAT(appEmp.[FirstName], ' ', appEmp.[LastName]), lra.[ApproverRole], 'Approving Authority') AS [ApproverName],
        lra.[Decision],
        lra.[DecisionDate],
        ISNULL(lra.[Comments], '') AS [Comments]
    FROM [dbo].[GP_LeaveRequestApprovals] lra
    INNER JOIN [dbo].[GP_LeaveRequests] lr ON lra.[LeaveRequestID] = lr.[LeaveRequestID]
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Employees] appEmp ON lra.[ApproverEmployeeID] = appEmp.[EmployeeID]
    WHERE (@EmployeeID IS NULL OR lr.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@Decision IS NULL OR lra.[Decision] = @Decision)
      AND (@StartDate IS NULL OR CAST(lra.[DecisionDate] AS DATE) >= @StartDate)
      AND (@EndDate IS NULL OR CAST(lra.[DecisionDate] AS DATE) <= @EndDate)
    ORDER BY lra.[DecisionDate] DESC, lra.[LeaveApprovalID] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveApprovalHistory]';
GO

-- ============================================================================
-- 12. PROCEDURE: dbo.GetReport_LeaveApprovalTurnaround
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveApprovalTurnaround]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @RequestStatus    NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_APPROVAL_TURNAROUND',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view leave approval turnaround analytics.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        lr.[RequestNumber],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        lr.[SubmittedDate],
        CAST(CASE 
            WHEN mgrApp.[DecisionDate] IS NOT NULL 
            THEN ROUND(DATEDIFF(MINUTE, lr.[SubmittedDate], mgrApp.[DecisionDate]) / 60.0, 1)
            ELSE NULL 
        END AS DECIMAL(10,1)) AS [ManagerDecisionHours],
        CAST(CASE 
            WHEN hrApp.[DecisionDate] IS NOT NULL AND mgrApp.[DecisionDate] IS NOT NULL 
            THEN ROUND(DATEDIFF(MINUTE, mgrApp.[DecisionDate], hrApp.[DecisionDate]) / 60.0, 1)
            ELSE NULL 
        END AS DECIMAL(10,1)) AS [HRDecisionHours],
        CAST(ROUND(DATEDIFF(MINUTE, lr.[SubmittedDate], COALESCE(hrApp.[DecisionDate], mgrApp.[DecisionDate], GETDATE())) / 60.0, 1) AS DECIMAL(10,1)) AS [TotalProcessingHours],
        CASE 
            WHEN lr.[RequestStatus] = 'PENDING_MANAGER' THEN 'Pending Manager Decision'
            WHEN lr.[RequestStatus] = 'PENDING_HR' THEN 'Pending HR Approval'
            WHEN lr.[RequestStatus] = 'APPROVED' THEN 'Completed (Approved)'
            WHEN lr.[RequestStatus] = 'REJECTED' THEN 'Completed (Rejected)'
            WHEN lr.[RequestStatus] = 'CANCELLED' THEN 'Cancelled'
            WHEN lr.[RequestStatus] = 'RETURNED' THEN 'Returned for Correction'
            ELSE lr.[RequestStatus] 
        END AS [CurrentBottleneck],
        lr.[RequestStatus]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    OUTER APPLY (
        SELECT TOP 1 lra1.[DecisionDate]
        FROM [dbo].[GP_LeaveRequestApprovals] lra1
        WHERE lra1.[LeaveRequestID] = lr.[LeaveRequestID] AND lra1.[ApprovalLevel] = 1
        ORDER BY lra1.[LeaveApprovalID] DESC
    ) mgrApp
    OUTER APPLY (
        SELECT TOP 1 lra2.[DecisionDate]
        FROM [dbo].[GP_LeaveRequestApprovals] lra2
        WHERE lra2.[LeaveRequestID] = lr.[LeaveRequestID] AND lra2.[ApprovalLevel] = 2
        ORDER BY lra2.[LeaveApprovalID] DESC
    ) hrApp
    WHERE (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@RequestStatus IS NULL OR lr.[RequestStatus] = @RequestStatus)
      AND (@StartDate IS NULL OR lr.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR lr.[StartDate] <= @EndDate)
    ORDER BY lr.[SubmittedDate] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveApprovalTurnaround]';
GO

-- ============================================================================
-- 13. PROCEDURE: dbo.GetReport_LeaveTrendSummary
-- Category: LEAVE | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_LeaveTrendSummary]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Year IS NULL SET @Year = YEAR(GETDATE());

    DECLARE @ScopeResult TABLE (
        [IsAuthorized] BIT,
        [ResolvedEmployeeID] INT,
        [ResolvedScope] NVARCHAR(50),
        [CanViewPersonalData] BIT,
        [CanViewSalaryData] BIT,
        [CanViewBankData] BIT,
        [CanViewAuditData] BIT,
        [ScopeReason] NVARCHAR(500)
    );

    INSERT INTO @ScopeResult
    EXEC [dbo].[ResolveReportDataScope]
        @LoginID = @LoginID,
        @ReportCode = 'LEAVE_TREND_SUMMARY',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1
        @IsAuthorized = [IsAuthorized],
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view leave trend summary reports.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    ;WITH MonthSeries AS (
        SELECT 1 AS [MonthNumber]
        UNION ALL
        SELECT [MonthNumber] + 1 FROM MonthSeries WHERE [MonthNumber] < 12
    )
    SELECT
        m.[MonthNumber] AS [LeaveMonth],
        DATENAME(MONTH, DATEFROMPARTS(@Year, m.[MonthNumber], 1)) AS [MonthName],
        @Year AS [LeaveYear],
        COUNT(lr.[LeaveRequestID]) AS [TotalRequests],
        SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN 1 ELSE 0 END) AS [ApprovedRequests],
        SUM(CASE WHEN lr.[RequestStatus] = 'REJECTED' THEN 1 ELSE 0 END) AS [RejectedRequests],
        SUM(CASE WHEN lr.[RequestStatus] = 'CANCELLED' THEN 1 ELSE 0 END) AS [CancelledRequests],
        ISNULL(SUM(CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[RequestedDays] ELSE 0.0 END), 0.0) AS [TotalDaysApproved],
        COUNT(DISTINCT CASE WHEN lr.[RequestStatus] = 'APPROVED' THEN lr.[EmployeeID] END) AS [UniqueEmployeesOnLeave]
    FROM MonthSeries m
    LEFT JOIN [dbo].[GP_LeaveRequests] lr ON m.[MonthNumber] = MONTH(lr.[StartDate]) 
        AND YEAR(lr.[StartDate]) = @Year
        AND lr.[EmployeeID] IN (SELECT [EmployeeID] FROM #AllowedEmps)
    LEFT JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    WHERE (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
    GROUP BY m.[MonthNumber]
    ORDER BY m.[MonthNumber] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_LeaveTrendSummary]';
GO

PRINT '==================================================================';
PRINT 'Enterprise Leave Reporting Stored Procedures Deployment Complete';
PRINT '==================================================================';
GO

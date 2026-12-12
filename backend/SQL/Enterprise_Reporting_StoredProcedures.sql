-- ============================================================================
-- GroupProject Database - Enterprise HR Reporting & Analytics Module
-- Script: backend/SQL/Enterprise_Reporting_StoredProcedures.sql
-- Description: Canonical Stored Procedures for Phase 1 Reports, Export Auditing,
--              and Server-Enforced Dynamic Data Scoping.
-- Architecture: FINNECT-DIGITAL COMPLIANT Parameterized Stored Procedures
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Enterprise Reporting Stored Procedures';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.GetReport_MyAttendance
-- Category: MY_REPORTS | Scope: SELF only
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_MyAttendance]
    @LoginID    NVARCHAR(100),
    @StartDate  DATE = NULL,
    @EndDate    DATE = NULL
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
        @ReportCode = 'MY_ATTENDANCE',
        @RequestedScope = 'SELF';

    DECLARE @IsAuthorized BIT, @EmployeeID INT;
    SELECT TOP 1 @IsAuthorized = [IsAuthorized], @EmployeeID = [ResolvedEmployeeID] FROM @ScopeResult;

    IF @IsAuthorized = 0 OR @EmployeeID IS NULL
        THROW 59401, 'Access Denied: You are not authorized to view this personal attendance report.', 1;

    IF @StartDate IS NULL SET @StartDate = DATEADD(MONTH, -1, CAST(GETDATE() AS DATE));
    IF @EndDate IS NULL SET @EndDate = CAST(GETDATE() AS DATE);

    SELECT
        a.[AttendanceRecordID],
        a.[AttendanceDate],
        DATENAME(WEEKDAY, a.[AttendanceDate]) AS [DayOfWeek],
        ws.[ShiftCode],
        ws.[ShiftName],
        a.[FirstCheckIn] AS [InTime],
        a.[LastCheckOut] AS [OutTime],
        ISNULL(a.[WorkedMinutes], 0) AS [WorkedMinutes],
        ISNULL(a.[LateMinutes], 0) AS [LateMinutes],
        ISNULL(a.[EarlyDepartureMinutes], 0) AS [EarlyDepartureMinutes],
        ISNULL(a.[OvertimeMinutes], 0) AS [OvertimeMinutes],
        a.[AttendanceStatus],
        CASE WHEN a.[IsManualEntry] = 1 THEN 'MANUAL' ELSE 'BIOMETRIC' END AS [VerificationSource],
        a.[IsFinalized]
    FROM [dbo].[GP_AttendanceRecords] a
    LEFT JOIN [dbo].[GP_WorkShifts] ws ON a.[ShiftID] = ws.[ShiftID]
    WHERE a.[EmployeeID] = @EmployeeID
      AND a.[AttendanceDate] BETWEEN @StartDate AND @EndDate
    ORDER BY a.[AttendanceDate] DESC;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_MyAttendance]';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetReport_MyLeave
-- Category: MY_REPORTS | Scope: SELF only
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_MyLeave]
    @LoginID     NVARCHAR(100),
    @StartDate   DATE = NULL,
    @EndDate     DATE = NULL,
    @LeaveTypeID INT  = NULL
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
        @ReportCode = 'MY_LEAVE',
        @RequestedScope = 'SELF';

    DECLARE @IsAuthorized BIT, @EmployeeID INT;
    SELECT TOP 1 @IsAuthorized = [IsAuthorized], @EmployeeID = [ResolvedEmployeeID] FROM @ScopeResult;

    IF @IsAuthorized = 0 OR @EmployeeID IS NULL
        THROW 59401, 'Access Denied: You are not authorized to view this personal leave report.', 1;

    IF @StartDate IS NULL SET @StartDate = DATEADD(YEAR, -1, CAST(GETDATE() AS DATE));
    IF @EndDate IS NULL SET @EndDate = CAST(GETDATE() AS DATE);

    SELECT
        lr.[LeaveRequestID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lr.[StartDate],
        lr.[EndDate],
        lr.[RequestedDays] AS [NumberOfDays],
        lr.[Reason],
        lr.[RequestStatus] AS [Status],
        lr.[SubmittedDate] AS [AppliedDate],
        lra.[DecisionDate] AS [ReviewedDate],
        approver.[DisplayName] AS [ReviewedBy]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_LeaveRequestApprovals] lra ON lr.[LeaveRequestID] = lra.[LeaveRequestID]
    LEFT JOIN [dbo].[GP_Employees] approver ON lra.[ApproverEmployeeID] = approver.[EmployeeID]
    WHERE lr.[EmployeeID] = @EmployeeID
      AND (@LeaveTypeID IS NULL OR lr.[LeaveTypeID] = @LeaveTypeID)
      AND (lr.[StartDate] >= @StartDate OR lr.[EndDate] <= @EndDate)
    ORDER BY lr.[SubmittedDate] DESC;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_MyLeave]';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetReport_MyPayslips
-- Category: MY_REPORTS | Scope: SELF only
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_MyPayslips]
    @LoginID          NVARCHAR(100),
    @PayrollPeriodID  INT = NULL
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
        @ReportCode = 'MY_PAYSLIPS',
        @RequestedScope = 'SELF';

    DECLARE @IsAuthorized BIT, @EmployeeID INT;
    SELECT TOP 1 @IsAuthorized = [IsAuthorized], @EmployeeID = [ResolvedEmployeeID] FROM @ScopeResult;

    IF @IsAuthorized = 0 OR @EmployeeID IS NULL
        THROW 59401, 'Access Denied: You are not authorized to view personal payslip history.', 1;

    SELECT
        pr.[PayrollRecordID],
        pp.[PeriodCode],
        pp.[PeriodName],
        pp.[PayrollYear],
        pp.[PayrollMonth],
        pp.[PaymentDate],
        pr.[BasicSalary],
        pr.[AllowanceTotal],
        pr.[GrossSalary],
        pr.[DeductionTotal],
        pr.[NetSalary],
        pr.[WorkedDays],
        pr.[OvertimeAmount],
        pr.[PayrollStatus],
        pr.[IsFinalized],
        pr.[FinalizedDate]
    FROM [dbo].[GP_PayrollRecords] pr
    INNER JOIN [dbo].[GP_PayrollPeriods] pp ON pr.[PayrollPeriodID] = pp.[PayrollPeriodID]
    WHERE pr.[EmployeeID] = @EmployeeID
      AND (@PayrollPeriodID IS NULL OR pr.[PayrollPeriodID] = @PayrollPeriodID)
      AND pr.[IsFinalized] = 1
    ORDER BY pp.[PayrollYear] DESC, pp.[PayrollMonth] DESC;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_MyPayslips]';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetReport_TeamAttendance
-- Category: TEAM_REPORTS | Scope: DIRECT_REPORTS or REPORTING_TREE
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_TeamAttendance]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'DIRECT_REPORTS',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL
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
        @ReportCode = 'TEAM_ATTENDANCE',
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
        THROW 59401, 'Access Denied: You are not authorized to view team attendance reports.', 1;

    IF @StartDate IS NULL SET @StartDate = DATEADD(DAY, -7, CAST(GETDATE() AS DATE));
    IF @EndDate IS NULL SET @EndDate = CAST(GETDATE() AS DATE);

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
        a.[AttendanceRecordID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        d.[DepartmentCode],
        d.[DepartmentName],
        des.[DesignationName],
        a.[AttendanceDate],
        DATENAME(WEEKDAY, a.[AttendanceDate]) AS [DayOfWeek],
        ws.[ShiftName],
        a.[FirstCheckIn] AS [InTime],
        a.[LastCheckOut] AS [OutTime],
        ISNULL(a.[WorkedMinutes], 0) AS [WorkedMinutes],
        ISNULL(a.[LateMinutes], 0) AS [LateMinutes],
        ISNULL(a.[EarlyDepartureMinutes], 0) AS [EarlyDepartureMinutes],
        ISNULL(a.[OvertimeMinutes], 0) AS [OvertimeMinutes],
        a.[AttendanceStatus],
        a.[IsFinalized]
    FROM [dbo].[GP_AttendanceRecords] a
    INNER JOIN #AllowedEmps ae ON a.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_WorkShifts] ws ON a.[ShiftID] = ws.[ShiftID]
    WHERE a.[AttendanceDate] BETWEEN @StartDate AND @EndDate
    ORDER BY a.[AttendanceDate] DESC, e.[DisplayName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_TeamAttendance]';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.GetReport_TeamLeave
-- Category: TEAM_REPORTS | Scope: DIRECT_REPORTS or REPORTING_TREE
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_TeamLeave]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'DIRECT_REPORTS',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @LeaveTypeID      INT          = NULL,
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL,
    @ApprovalStatus   NVARCHAR(50) = NULL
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
        @ReportCode = 'TEAM_LEAVE',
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
        THROW 59401, 'Access Denied: You are not authorized to view team leave reports.', 1;

    IF @StartDate IS NULL SET @StartDate = DATEADD(MONTH, -3, CAST(GETDATE() AS DATE));
    IF @EndDate IS NULL SET @EndDate = CAST(GETDATE() AS DATE);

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
        lr.[LeaveRequestID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        d.[DepartmentName],
        des.[DesignationName],
        lt.[LeaveTypeName],
        lr.[StartDate],
        lr.[EndDate],
        lr.[RequestedDays] AS [NumberOfDays],
        lr.[Reason],
        lr.[RequestStatus] AS [Status],
        lr.[SubmittedDate] AS [AppliedDate]
    FROM [dbo].[GP_LeaveRequests] lr
    INNER JOIN #AllowedEmps ae ON lr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON lr.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON lr.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    WHERE (@LeaveTypeID IS NULL OR lr.[LeaveTypeID] = @LeaveTypeID)
      AND (@ApprovalStatus IS NULL OR lr.[RequestStatus] = @ApprovalStatus)
      AND (lr.[StartDate] >= @StartDate OR lr.[EndDate] <= @EndDate)
    ORDER BY lr.[SubmittedDate] DESC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_TeamLeave]';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.GetReport_EmployeeMaster
-- Category: HR_REPORTS | Scope: DEPARTMENT, DEPARTMENT_TREE, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeeMaster]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50)  = 'ORGANIZATION',
    @DepartmentID     INT           = NULL,
    @DesignationID    INT           = NULL,
    @JobLevelID       INT           = NULL,
    @EmploymentStatus NVARCHAR(50)  = NULL,
    @IncludeInactive  BIT           = 0,
    @SearchTerm       NVARCHAR(100) = NULL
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
        @ReportCode = 'HR_EMPLOYEE_MASTER',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1 
        @IsAuthorized = [IsAuthorized], 
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the employee master report.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [FullName],
        e.[Email],
        e.[ContactNumber],
        e.[HireDate],
        e.[NIC],
        d.[DepartmentCode],
        d.[DepartmentName],
        des.[DesignationCode],
        des.[DesignationName],
        jl.[JobLevelName],
        jl.[RankOrder],
        mgr.[DisplayName] AS [ReportingManagerName],
        e.[EmploymentType],
        e.[EmploymentStatus],
        e.[IsActive]
    FROM [dbo].[GP_Employees] e
    INNER JOIN #AllowedEmps ae ON e.[EmployeeID] = ae.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(e.[JobLevelID], des.[JobLevelID])
    LEFT JOIN [dbo].[GP_Employees] mgr ON e.[ManagerEmployeeID] = mgr.[EmployeeID]
    WHERE (@IncludeInactive = 1 OR e.[IsActive] = 1)
      AND (@DesignationID IS NULL OR e.[DesignationID] = @DesignationID)
      AND (@JobLevelID IS NULL OR jl.[JobLevelID] = @JobLevelID)
      AND (@EmploymentStatus IS NULL OR e.[EmploymentStatus] = @EmploymentStatus)
      AND (@SearchTerm IS NULL OR (
          e.[FirstName] LIKE '%' + @SearchTerm + '%'
          OR e.[LastName] LIKE '%' + @SearchTerm + '%'
          OR e.[DisplayName] LIKE '%' + @SearchTerm + '%'
          OR e.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
          OR e.[Email] LIKE '%' + @SearchTerm + '%'
      ))
    ORDER BY d.[DepartmentName] ASC, e.[DisplayName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_EmployeeMaster]';
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.GetReport_EmployeeLeaveBalances
-- Category: LEAVE_REPORTS | Scope: DEPARTMENT, DEPARTMENT_TREE, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_EmployeeLeaveBalances]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @Year             INT          = NULL,
    @DepartmentID     INT          = NULL,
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
        @ReportCode = 'HR_LEAVE_BALANCES',
        @RequestedScope = @RequestedScope,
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
        @FilterDepartmentID = @DepartmentID;

    SELECT
        b.[LeaveBalanceID] AS [BalanceID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        d.[DepartmentName],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        b.[LeaveYear] AS [Year],
        ISNULL(b.[AllocatedDays], 0.0) AS [EntitledDays],
        ISNULL(b.[CarriedDays], 0.0) AS [CarriedForwardDays],
        ISNULL(b.[UsedDays], 0.0) AS [TakenDays],
        ISNULL(b.[PendingDays], 0.0) AS [PendingApprovalDays],
        (ISNULL(b.[AllocatedDays], 0.0) + ISNULL(b.[CarriedDays], 0.0) - ISNULL(b.[UsedDays], 0.0) - ISNULL(b.[PendingDays], 0.0)) AS [AvailableBalance],
        ISNULL(b.[UpdatedDate], b.[CreatedDate]) AS [LastUpdated]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN #AllowedEmps ae ON b.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON b.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE b.[LeaveYear] = @Year
      AND (@LeaveTypeID IS NULL OR b.[LeaveTypeID] = @LeaveTypeID)
    ORDER BY d.[DepartmentName] ASC, e.[DisplayName] ASC, lt.[LeaveTypeName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_EmployeeLeaveBalances]';
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetReport_MonthlyAttendanceSummary
-- Category: ATTENDANCE_REPORTS | Scope: DEPARTMENT, DEPARTMENT_TREE, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_MonthlyAttendanceSummary]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @StartDate        DATE         = NULL,
    @EndDate          DATE         = NULL,
    @DepartmentID     INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @StartDate IS NULL SET @StartDate = DATEFROMPARTS(YEAR(GETDATE()), MONTH(GETDATE()), 1);
    IF @EndDate IS NULL SET @EndDate = EOMONTH(GETDATE());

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
        @ReportCode = 'ATTENDANCE_MONTHLY_SUMMARY',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50);
    SELECT TOP 1 
        @IsAuthorized = [IsAuthorized], 
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view attendance monthly summary reports.', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID;

    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        d.[DepartmentCode],
        d.[DepartmentName],
        COUNT(a.[AttendanceRecordID]) AS [TotalDaysRecorded],
        SUM(CASE WHEN a.[AttendanceStatus] IN ('PRESENT', 'LATE', 'EARLY_DEPARTURE') THEN 1 ELSE 0 END) AS [PresentDays],
        SUM(CASE WHEN a.[AttendanceStatus] = 'ABSENT' THEN 1 ELSE 0 END) AS [AbsentDays],
        SUM(CASE WHEN a.[AttendanceStatus] = 'ON_LEAVE' THEN 1 ELSE 0 END) AS [LeaveDays],
        SUM(CASE WHEN a.[AttendanceStatus] = 'HOLIDAY' THEN 1 ELSE 0 END) AS [HolidayDays],
        SUM(CASE WHEN a.[LateMinutes] > 0 THEN 1 ELSE 0 END) AS [LateDays],
        ISNULL(SUM(a.[LateMinutes]), 0) AS [TotalLateMinutes],
        ISNULL(SUM(a.[OvertimeMinutes]), 0) AS [TotalOvertimeMinutes],
        ISNULL(SUM(a.[WorkedMinutes]), 0) / 60.0 AS [TotalWorkedHours]
    FROM [dbo].[GP_Employees] e
    INNER JOIN #AllowedEmps ae ON e.[EmployeeID] = ae.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_AttendanceRecords] a ON e.[EmployeeID] = a.[EmployeeID] AND a.[AttendanceDate] BETWEEN @StartDate AND @EndDate
    GROUP BY e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName], e.[FirstName], e.[LastName], d.[DepartmentCode], d.[DepartmentName]
    ORDER BY d.[DepartmentName] ASC, [EmployeeName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_MonthlyAttendanceSummary]';
GO

-- ============================================================================
-- 9. PROCEDURE: dbo.GetReport_PayrollRegister
-- Category: PAYROLL_REPORTS | Scope: DEPARTMENT, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_PayrollRegister]
    @LoginID          NVARCHAR(100),
    @PayrollPeriodID  INT          = NULL,
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @DepartmentID     INT          = NULL,
    @EmployeeID       INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
    BEGIN
        SELECT TOP 1 @PayrollPeriodID = [PayrollPeriodID]
        FROM [dbo].[GP_PayrollPeriods]
        ORDER BY [StartDate] DESC;
    END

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
        @ReportCode = 'PAYROLL_REGISTER',
        @RequestedScope = @RequestedScope,
        @RequestedEmployeeID = @EmployeeID,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50), @CanViewSalaryData BIT, @CanViewBankData BIT;
    SELECT TOP 1 
        @IsAuthorized = [IsAuthorized], 
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope],
        @CanViewSalaryData = [CanViewSalaryData],
        @CanViewBankData = [CanViewBankData]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the payroll register.', 1;

    -- Enforce Sensitive Payroll Permission (AccessID 3113)
    IF @CanViewSalaryData = 0
        THROW 59403, 'Access Denied: You do not have permission to view sensitive payroll salary data (requires AccessID 3113).', 1;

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

    -- Result Set 1: Period Metadata & Aggregates (strictly scoped to allowed employees)
    SELECT
        pp.[PayrollPeriodID],
        pp.[PeriodCode],
        pp.[PeriodName],
        pp.[PayrollYear],
        pp.[PayrollMonth],
        pp.[StartDate],
        pp.[EndDate],
        pp.[PaymentDate],
        COUNT(pr.[PayrollRecordID]) AS [TotalEmployees],
        ISNULL(SUM(pr.[BasicSalary]), 0.00) AS [SumBasicSalary],
        ISNULL(SUM(pr.[GrossSalary]), 0.00) AS [SumGrossSalary],
        ISNULL(SUM(pr.[AllowanceTotal]), 0.00) AS [SumAllowances],
        ISNULL(SUM(pr.[DeductionTotal]), 0.00) AS [SumDeductions],
        ISNULL(SUM(pr.[NetSalary]), 0.00) AS [SumNetSalary],
        ISNULL(SUM(pr.[EmployerPayrollCost]), 0.00) AS [SumEmployerPayrollCost]
    FROM [dbo].[GP_PayrollPeriods] pp
    LEFT JOIN (
        SELECT r.*
        FROM [dbo].[GP_PayrollRecords] r
        INNER JOIN #AllowedEmps ae ON r.[EmployeeID] = ae.[EmployeeID]
        WHERE r.[IsFinalized] = 1
    ) pr ON pp.[PayrollPeriodID] = pr.[PayrollPeriodID]
    WHERE pp.[PayrollPeriodID] = @PayrollPeriodID
    GROUP BY pp.[PayrollPeriodID], pp.[PeriodCode], pp.[PeriodName], pp.[PayrollYear], pp.[PayrollMonth], pp.[StartDate], pp.[EndDate], pp.[PaymentDate];

    -- Result Set 2: Employee Detail Rows
    SELECT
        pr.[PayrollRecordID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
        d.[DepartmentCode],
        d.[DepartmentName],
        des.[DesignationName],
        CASE 
            WHEN @CanViewBankData = 1 THEN ISNULL(e.[NIC], '')
            ELSE CASE WHEN e.[NIC] IS NOT NULL THEN '***' + RIGHT(e.[NIC], 4) ELSE '' END
        END AS [NationalIDMasked],
        pr.[BasicSalary],
        pr.[AllowanceTotal],
        pr.[GrossSalary],
        pr.[DeductionTotal],
        pr.[NetSalary],
        pr.[EmployerPayrollCost],
        pr.[WorkedDays],
        pr.[OvertimeAmount],
        pr.[PayrollStatus],
        pr.[IsFinalized]
    FROM [dbo].[GP_PayrollRecords] pr
    INNER JOIN #AllowedEmps ae ON pr.[EmployeeID] = ae.[EmployeeID]
    INNER JOIN [dbo].[GP_Employees] e ON pr.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    WHERE pr.[PayrollPeriodID] = @PayrollPeriodID
      AND pr.[IsFinalized] = 1
    ORDER BY d.[DepartmentName] ASC, e.[DisplayName] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_PayrollRegister]';
GO

-- ============================================================================
-- 10. PROCEDURE: dbo.GetReport_PayrollSummary
-- Category: PAYROLL_REPORTS | Scope: ORGANIZATION, DEPARTMENT
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_PayrollSummary]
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
        @ReportCode = 'PAYROLL_SUMMARY',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT, @UserEmployeeID INT, @EffectiveScope NVARCHAR(50), @CanViewSalaryData BIT;
    SELECT TOP 1 
        @IsAuthorized = [IsAuthorized], 
        @UserEmployeeID = [ResolvedEmployeeID],
        @EffectiveScope = [ResolvedScope],
        @CanViewSalaryData = [CanViewSalaryData]
    FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the payroll summary report.', 1;

    -- Enforce Sensitive Payroll Permission (AccessID 3113)
    IF @CanViewSalaryData = 0
        THROW 59403, 'Access Denied: You do not have permission to view sensitive payroll salary data (requires AccessID 3113).', 1;

    CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
    INSERT INTO #AllowedEmps
    EXEC [dbo].[GetScopedEmployeeIDs]
        @LoginID = @LoginID,
        @ResolvedScope = @EffectiveScope,
        @ResolvedEmployeeID = @UserEmployeeID,
        @FilterDepartmentID = @DepartmentID,
        @FilterEmployeeID = NULL;

    SELECT
        pp.[PayrollPeriodID],
        pp.[PeriodCode],
        pp.[PeriodName],
        pp.[PayrollYear],
        pp.[PayrollMonth],
        pp.[StartDate],
        pp.[EndDate],
        pp.[PaymentDate],
        pp.[PeriodStatus],
        COUNT(pr.[PayrollRecordID]) AS [FinalizedHeadcount],
        ISNULL(SUM(pr.[BasicSalary]), 0.00) AS [TotalBasicSalary],
        ISNULL(SUM(pr.[AllowanceTotal]), 0.00) AS [TotalAllowances],
        ISNULL(SUM(pr.[GrossSalary]), 0.00) AS [TotalGrossSalary],
        ISNULL(SUM(pr.[DeductionTotal]), 0.00) AS [TotalDeductions],
        ISNULL(SUM(pr.[NetSalary]), 0.00) AS [TotalNetSalary],
        ISNULL(SUM(pr.[EmployerPayrollCost]), 0.00) AS [TotalEmployerCost]
    FROM [dbo].[GP_PayrollPeriods] pp
    LEFT JOIN (
        SELECT r.*
        FROM [dbo].[GP_PayrollRecords] r
        INNER JOIN #AllowedEmps ae ON r.[EmployeeID] = ae.[EmployeeID]
        WHERE r.[IsFinalized] = 1
    ) pr ON pp.[PayrollPeriodID] = pr.[PayrollPeriodID]
    WHERE pp.[PayrollYear] = @Year
    GROUP BY pp.[PayrollPeriodID], pp.[PeriodCode], pp.[PeriodName], pp.[PayrollYear], pp.[PayrollMonth], pp.[StartDate], pp.[EndDate], pp.[PaymentDate], pp.[PeriodStatus]
    ORDER BY pp.[PayrollMonth] ASC;

    DROP TABLE #AllowedEmps;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_PayrollSummary]';
GO

-- ============================================================================
-- 11. PROCEDURE: dbo.GetReport_OrganizationHierarchy
-- Category: HR_REPORTS | Scope: DEPARTMENT, DEPARTMENT_TREE, ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_OrganizationHierarchy]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50) = 'ORGANIZATION',
    @DepartmentID     INT          = NULL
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
        @ReportCode = 'ORG_HIERARCHY_REPORT',
        @RequestedScope = @RequestedScope,
        @RequestedDepartmentID = @DepartmentID;

    DECLARE @IsAuthorized BIT;
    SELECT TOP 1 @IsAuthorized = [IsAuthorized] FROM @ScopeResult;

    IF @IsAuthorized = 0
        THROW 59401, 'Access Denied: You are not authorized to view the organization hierarchy report.', 1;

    -- Return department hierarchy projection
    EXEC [dbo].[GetDepartmentHierarchy] @RootDepartmentID = @DepartmentID, @IncludeInactive = 0;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_OrganizationHierarchy]';
GO

-- ============================================================================
-- 12. PROCEDURE: dbo.GetReport_AuditTrail
-- Category: AUDIT_REPORTS | Scope: ORGANIZATION
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReport_AuditTrail]
    @LoginID          NVARCHAR(100),
    @RequestedScope   NVARCHAR(50)  = 'ORGANIZATION',
    @StartDate        DATE          = NULL,
    @EndDate          DATE          = NULL,
    @Module           NVARCHAR(50)  = NULL,
    @ActionType       NVARCHAR(50)  = NULL,
    @Action           NVARCHAR(50)  = NULL,
    @ModuleName       NVARCHAR(50)  = NULL,
    @SearchTerm       NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Module IS NULL SET @Module = @ModuleName;
    IF @ActionType IS NULL SET @ActionType = @Action;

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
        @ReportCode = 'AUDIT_TRAIL_REPORT',
        @RequestedScope = 'ORGANIZATION';

    DECLARE @IsAuthorized BIT, @CanViewAuditData BIT;
    SELECT TOP 1 @IsAuthorized = [IsAuthorized], @CanViewAuditData = [CanViewAuditData] FROM @ScopeResult;

    IF @IsAuthorized = 0 OR @CanViewAuditData = 0
        THROW 59401, 'Access Denied: You are not authorized to view system audit reports.', 1;

    IF @StartDate IS NULL SET @StartDate = DATEADD(DAY, -14, CAST(GETDATE() AS DATE));
    IF @EndDate IS NULL SET @EndDate = CAST(GETDATE() AS DATE);

    SELECT TOP 500
        a.[AuditId],
        a.[TimestampUtc] AS [Timestamp],
        a.[TableName],
        a.[RecordId],
        a.[ActionType],
        a.[Module],
        a.[Narration],
        a.[UserId],
        a.[UserRole],
        a.[IPAddress]
    FROM [dbo].[AuditTrail] a
    WHERE CAST(a.[TimestampUtc] AS DATE) BETWEEN @StartDate AND @EndDate
      AND (@Module IS NULL OR a.[Module] = @Module)
      AND (@ActionType IS NULL OR a.[ActionType] = @ActionType)
      AND (@SearchTerm IS NULL OR (
          a.[Narration] LIKE '%' + @SearchTerm + '%'
          OR a.[TableName] LIKE '%' + @SearchTerm + '%'
          OR a.[RecordId] LIKE '%' + @SearchTerm + '%'
          OR a.[UserId] LIKE '%' + @SearchTerm + '%'
      ))
    ORDER BY a.[TimestampUtc] DESC;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReport_AuditTrail]';
GO

-- ============================================================================
-- 13. PROCEDURE: dbo.LogReportExport
-- Records entry in dbo.GP_ReportExportHistory and dbo.AuditTrail
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[LogReportExport]
    @ReportCode          NVARCHAR(50),
    @RequestedBy         NVARCHAR(100) = NULL,
    @ExecutedBy          NVARCHAR(100) = NULL,
    @ResolvedEmployeeID  INT           = NULL,
    @ResolvedScope       NVARCHAR(50)  = 'NONE',
    @FilterJson          NVARCHAR(MAX) = NULL,
    @ExportFormat        NVARCHAR(20)  = 'SCREEN',
    @RecordCount         INT           = 0,
    @FileSizeBytes       BIGINT        = 0,
    @FileName            NVARCHAR(255) = NULL,
    @ExecutionDurationMs INT           = 0,
    @IsSuccess           BIT           = 1,
    @ExportStatus        NVARCHAR(20)  = NULL,
    @ErrorMessage        NVARCHAR(500) = NULL,
    @FailureReason       NVARCHAR(500) = NULL,
    @IPAddress           NVARCHAR(50)  = NULL,
    @UserAgent           NVARCHAR(255) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @RequestedBy IS NULL SET @RequestedBy = @ExecutedBy;
    IF @RequestedBy IS NULL SET @RequestedBy = 'System';
    IF @ExportStatus IS NULL
        SET @ExportStatus = CASE WHEN @IsSuccess = 1 THEN 'COMPLETED' ELSE 'FAILED' END;
    IF @FailureReason IS NULL SET @FailureReason = @ErrorMessage;

    DECLARE @ReportID INT;
    SELECT TOP 1 @ReportID = [ReportID] FROM [dbo].[GP_ReportDefinitions] WHERE [ReportCode] = @ReportCode;
    IF @ReportID IS NULL SET @ReportID = 0;

    INSERT INTO [dbo].[GP_ReportExportHistory] (
        [ReportID], [ReportCode], [RequestedBy], [ResolvedEmployeeID],
        [ResolvedScope], [FilterJson], [ExportFormat], [RecordCount],
        [FileName], [RequestDate], [CompletionDate], [ExportStatus],
        [FailureReason], [IPAddress], [UserAgent]
    ) VALUES (
        @ReportID, @ReportCode, @RequestedBy, @ResolvedEmployeeID,
        @ResolvedScope, @FilterJson, @ExportFormat, @RecordCount,
        @FileName, SYSUTCDATETIME(), SYSUTCDATETIME(), @ExportStatus,
        @FailureReason, @IPAddress, @UserAgent
    );

    SELECT SCOPE_IDENTITY() AS [ExportHistoryID];

    -- Log to system audit trail if completed
    IF @ExportStatus = 'COMPLETED'
    BEGIN
        DECLARE @AuditAction VARCHAR(20) = CASE 
            WHEN @ExportFormat = 'PDF' THEN 'REPORT_EXPORT_PDF'
            WHEN @ExportFormat = 'EXCEL' THEN 'REPORT_EXPORT_EXCEL'
            WHEN @ExportFormat = 'CSV' THEN 'REPORT_EXPORT_CSV'
            ELSE 'REPORT_VIEW'
        END;

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @AuditNarration NVARCHAR(500) = N'User generated ' + ISNULL(@ExportFormat, 'REPORT') + N' for report [' + ISNULL(@ReportCode, '') + N'] with ' + CAST(@RecordCount AS NVARCHAR(10)) + N' rows.';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName = 'GP_ReportDefinitions',
                @RecordId = @ReportCode,
                @ActionType = @AuditAction,
                @Module = 'Reporting',
                @Narration = @AuditNarration,
                @UserId = @RequestedBy,
                @UserRole = 'Authenticated',
                @IPAddress = @IPAddress,
                @UserAgent = @UserAgent;
        END
    END
END;
GO
PRINT '  + Created stored procedure: [dbo].[LogReportExport]';
GO

-- ============================================================================
-- 14. PROCEDURE: dbo.GetReportExportHistory
-- Retrieves export history for the authenticated user
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetReportExportHistory]
    @RequestedBy NVARCHAR(100) = NULL,
    @LoginID     NVARCHAR(100) = NULL,
    @TopCount    INT = 50,
    @Limit       INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @RequestedBy IS NULL SET @RequestedBy = @LoginID;
    IF @Limit IS NOT NULL SET @TopCount = @Limit;
    IF @TopCount IS NULL OR @TopCount < 1 SET @TopCount = 50;
    IF @TopCount > 200 SET @TopCount = 200;

    SELECT TOP (@TopCount)
        h.[ExportHistoryID],
        h.[ReportCode],
        ISNULL(d.[ReportName], h.[ReportCode]) AS [ReportName],
        ISNULL(d.[ReportCategory], 'GENERAL') AS [ReportCategory],
        h.[ResolvedScope],
        h.[ExportFormat],
        h.[RecordCount],
        h.[FileName],
        h.[RequestDate],
        h.[ExportStatus],
        h.[FailureReason]
    FROM [dbo].[GP_ReportExportHistory] h
    LEFT JOIN [dbo].[GP_ReportDefinitions] d ON h.[ReportCode] = d.[ReportCode]
    WHERE h.[RequestedBy] = @RequestedBy
    ORDER BY h.[RequestDate] DESC;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetReportExportHistory]';
GO

PRINT '==================================================================';
PRINT 'Enterprise Reporting Stored Procedures Deployment Complete';
PRINT '==================================================================';
GO

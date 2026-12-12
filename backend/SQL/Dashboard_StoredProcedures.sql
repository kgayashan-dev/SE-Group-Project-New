-- ============================================================================
-- Script Name: Dashboard_StoredProcedures.sql
-- Description: Authoritative stored procedures for Dashboard data retrieval.
-- Procedure  : dbo.usp_GetDashboardData
-- Security   : Returns scoped, aggregated datasets based on employee linkage.
-- Target DB  : GroupProject
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying Dashboard_StoredProcedures.sql...';
PRINT '==================================================================';
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_GetDashboardData]
    @LoginID NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @LoginID = LTRIM(RTRIM(ISNULL(@LoginID, '')));

    -- 1. Resolve Employee ID and details
    DECLARE @EmployeeID INT = NULL;
    DECLARE @EmployeeNumber NVARCHAR(50) = NULL;
    DECLARE @DisplayName NVARCHAR(300) = NULL;
    DECLARE @DepartmentName NVARCHAR(200) = NULL;
    DECLARE @DesignationName NVARCHAR(200) = NULL;
    DECLARE @HireDate DATE = NULL;

    SELECT TOP 1
        @EmployeeID = e.[EmployeeID],
        @EmployeeNumber = e.[EmployeeNumber],
        @DisplayName = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @DepartmentName = d.[DepartmentName],
        @DesignationName = des.[DesignationName],
        @HireDate = e.[HireDate]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    WHERE e.[LoginID] = @LoginID
       OR e.[LoginID] = (SELECT TOP 1 u.[LoginID] FROM [dbo].[GP_Users] u WHERE u.[UserName] = @LoginID);

    -- Fallback username and name if user exists without employee link
    DECLARE @UserName NVARCHAR(100) = @LoginID;
    DECLARE @UserFullName NVARCHAR(200) = NULL;
    SELECT TOP 1 
        @UserName = [UserName],
        @UserFullName = [FullName]
    FROM [dbo].[GP_Users]
    WHERE [UserName] = @LoginID OR [LoginID] = @LoginID;

    DECLARE @Today DATE = CAST(GETDATE() AS DATE);
    DECLARE @CurrentYear INT = YEAR(GETDATE());
    DECLARE @StartOfMonth DATE = DATEFROMPARTS(YEAR(GETDATE()), MONTH(GETDATE()), 1);

    -- ========================================================================
    -- Table 0: Employee Context, Current Shift & Today's Attendance
    -- ========================================================================
    SELECT
        @EmployeeID AS [EmployeeID],
        @EmployeeNumber AS [EmployeeNumber],
        ISNULL(@DisplayName, @UserFullName) AS [DisplayName],
        @DepartmentName AS [DepartmentName],
        @DesignationName AS [DesignationName],
        @HireDate AS [HireDate],
        -- Shift info
        ws.[ShiftID],
        ws.[ShiftCode],
        ws.[ShiftName],
        ws.[StartTime],
        ws.[EndTime],
        ws.[BreakDurationMinutes],
        ws.[LateGraceMinutes],
        -- Today Attendance info
        att.[AttendanceRecordID],
        att.[AttendanceDate],
        att.[FirstCheckIn],
        att.[LastCheckOut],
        ISNULL(att.[WorkedMinutes], 0) AS [WorkedMinutes],
        ISNULL(att.[LateMinutes], 0) AS [LateMinutes],
        ISNULL(att.[EarlyDepartureMinutes], 0) AS [EarlyDepartureMinutes],
        ISNULL(att.[OvertimeMinutes], 0) AS [OvertimeMinutes],
        ISNULL(att.[AttendanceStatus], 'NOT_RECORDED') AS [AttendanceStatus]
    FROM (SELECT 1 AS [Dummy]) dummy
    OUTER APPLY (
        SELECT TOP 1 s.*
        FROM [dbo].[GP_EmployeeShiftAssignments] esa
        JOIN [dbo].[GP_WorkShifts] s ON esa.[ShiftID] = s.[ShiftID]
        WHERE esa.[EmployeeID] = @EmployeeID
          AND esa.[IsActive] = 1
          AND @Today >= esa.[EffectiveFrom]
          AND (@EmployeeID IS NOT NULL)
          AND (esa.[EffectiveTo] IS NULL OR @Today <= esa.[EffectiveTo])
        ORDER BY esa.[EffectiveFrom] DESC, esa.[AssignmentID] DESC
    ) ws
    OUTER APPLY (
        SELECT TOP 1 a.*
        FROM [dbo].[GP_AttendanceRecords] a
        WHERE a.[EmployeeID] = @EmployeeID
          AND a.[AttendanceDate] = @Today
          AND (@EmployeeID IS NOT NULL)
    ) att;

    -- ========================================================================
    -- Table 1: Current Month Attendance Summary (Self)
    -- ========================================================================
    SELECT
        COUNT(CASE WHEN UPPER(a.[AttendanceStatus]) = 'PRESENT' THEN 1 END) AS [PresentDays],
        COUNT(CASE WHEN UPPER(a.[AttendanceStatus]) IN ('HALF_DAY', 'HALF-DAY') THEN 1 END) AS [HalfDays],
        COUNT(CASE WHEN UPPER(a.[AttendanceStatus]) = 'ABSENT' THEN 1 END) AS [AbsentDays],
        COUNT(CASE WHEN UPPER(a.[AttendanceStatus]) IN ('ON_LEAVE', 'ON-LEAVE', 'LEAVE') THEN 1 END) AS [OnLeaveDays],
        COUNT(CASE WHEN UPPER(a.[AttendanceStatus]) = 'HOLIDAY' THEN 1 END) AS [HolidayDays],
        ISNULL(SUM(a.[LateMinutes]), 0) AS [TotalLateMinutes],
        ISNULL(SUM(a.[WorkedMinutes]), 0) AS [TotalWorkedMinutes],
        ISNULL(SUM(a.[OvertimeMinutes]), 0) AS [TotalOvertimeMinutes]
    FROM [dbo].[GP_AttendanceRecords] a
    WHERE a.[EmployeeID] = @EmployeeID
      AND @EmployeeID IS NOT NULL
      AND a.[AttendanceDate] >= @StartOfMonth
      AND a.[AttendanceDate] <= @Today;

    -- ========================================================================
    -- Table 2: Leave Balances for Current Leave Year (Self)
    -- ========================================================================
    SELECT
        b.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        b.[AllocatedDays],
        b.[CarriedDays],
        b.[UsedDays],
        b.[PendingDays],
        b.[AdjustedDays],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE b.[EmployeeID] = @EmployeeID
      AND @EmployeeID IS NOT NULL
      AND b.[LeaveYear] = @CurrentYear
      AND b.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName] ASC;

    -- ========================================================================
    -- Table 3: Leave Request Status Counts (Self, Current Year)
    -- ========================================================================
    SELECT
        COUNT(CASE WHEN r.[RequestStatus] LIKE 'PENDING%' THEN 1 END) AS [PendingCount],
        COUNT(CASE WHEN r.[RequestStatus] = 'APPROVED' THEN 1 END) AS [ApprovedCount],
        COUNT(CASE WHEN r.[RequestStatus] = 'REJECTED' THEN 1 END) AS [RejectedCount],
        COUNT(CASE WHEN r.[RequestStatus] = 'CANCELLED' THEN 1 END) AS [CancelledCount],
        COUNT(*) AS [TotalCount]
    FROM [dbo].[GP_LeaveRequests] r
    WHERE r.[EmployeeID] = @EmployeeID
      AND @EmployeeID IS NOT NULL
      AND YEAR(r.[StartDate]) = @CurrentYear
      AND r.[IsActive] = 1;

    -- ========================================================================
    -- Table 4: Recent Leave Requests (Top 5, Self)
    -- ========================================================================
    SELECT TOP 5
        r.[LeaveRequestID],
        r.[RequestNumber],
        lt.[LeaveTypeName],
        r.[StartDate],
        r.[EndDate],
        r.[RequestedDays],
        r.[IsHalfDay],
        r.[HalfDayPeriod],
        r.[RequestStatus],
        r.[SubmittedDate]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE r.[EmployeeID] = @EmployeeID
      AND @EmployeeID IS NOT NULL
      AND r.[IsActive] = 1
    ORDER BY r.[SubmittedDate] DESC, r.[LeaveRequestID] DESC;

    -- ========================================================================
    -- Table 5: Upcoming Approved Leave (Next 30 Days, Self)
    -- ========================================================================
    SELECT
        r.[LeaveRequestID],
        r.[RequestNumber],
        lt.[LeaveTypeName],
        r.[StartDate],
        r.[EndDate],
        r.[RequestedDays],
        r.[IsHalfDay]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE r.[EmployeeID] = @EmployeeID
      AND @EmployeeID IS NOT NULL
      AND r.[RequestStatus] = 'APPROVED'
      AND r.[IsActive] = 1
      AND r.[EndDate] >= @Today
      AND r.[StartDate] <= DATEADD(DAY, 30, @Today)
    ORDER BY r.[StartDate] ASC;

    -- ========================================================================
    -- Table 6: Upcoming Active Holidays (Next 5)
    -- ========================================================================
    SELECT TOP 5
        h.[HolidayID],
        h.[HolidayCode],
        h.[HolidayName],
        h.[HolidayDate],
        h.[HolidayType],
        h.[IsHalfDay],
        h.[HalfDayPeriod],
        ISNULL(h.[IsPublicHoliday], 0) AS [IsPublicHoliday],
        ISNULL(h.[IsBankHoliday], 0) AS [IsBankHoliday],
        ISNULL(h.[IsMercantileHoliday], 0) AS [IsMercantileHoliday]
    FROM [dbo].[GP_Holidays] h
    WHERE h.[IsActive] = 1
      AND h.[HolidayDate] >= @Today
    ORDER BY h.[HolidayDate] ASC;

    -- ========================================================================
    -- Table 7: Manager Team Scope
    -- ========================================================================
    SELECT
        (SELECT COUNT(*) FROM [dbo].[GP_Employees] WHERE [ManagerEmployeeID] = @EmployeeID AND [IsActive] = 1 AND @EmployeeID IS NOT NULL) AS [DirectReportsCount],
        (SELECT COUNT(*) FROM [dbo].[GP_LeaveRequests] r JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
         WHERE e.[ManagerEmployeeID] = @EmployeeID AND r.[RequestStatus] = 'PENDING_MANAGER' AND r.[IsActive] = 1 AND @EmployeeID IS NOT NULL) AS [PendingLeaveApprovalsCount],
        (SELECT COUNT(*) FROM [dbo].[GP_AttendanceCorrections] c JOIN [dbo].[GP_Employees] e ON c.[EmployeeID] = e.[EmployeeID]
         WHERE (e.[ManagerEmployeeID] = @EmployeeID OR c.[ManagerEmployeeID] = @EmployeeID) AND c.[RequestStatus] = 'PENDING_MANAGER' AND @EmployeeID IS NOT NULL) AS [PendingAttendanceCorrectionsCount],
        (SELECT COUNT(DISTINCT r.[EmployeeID]) FROM [dbo].[GP_LeaveRequests] r JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
         WHERE e.[ManagerEmployeeID] = @EmployeeID AND r.[RequestStatus] = 'APPROVED' AND r.[IsActive] = 1 AND @Today BETWEEN r.[StartDate] AND r.[EndDate] AND @EmployeeID IS NOT NULL) AS [TeamOnLeaveTodayCount],
        (SELECT COUNT(DISTINCT a.[EmployeeID]) FROM [dbo].[GP_AttendanceRecords] a JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
         WHERE e.[ManagerEmployeeID] = @EmployeeID AND a.[AttendanceDate] = @Today AND UPPER(a.[AttendanceStatus]) = 'PRESENT' AND @EmployeeID IS NOT NULL) AS [TeamPresentTodayCount],
        (SELECT COUNT(DISTINCT a.[EmployeeID]) FROM [dbo].[GP_AttendanceRecords] a JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
         WHERE e.[ManagerEmployeeID] = @EmployeeID AND a.[AttendanceDate] = @Today AND UPPER(a.[AttendanceStatus]) = 'ABSENT' AND @EmployeeID IS NOT NULL) AS [TeamAbsentTodayCount],
        (SELECT COUNT(DISTINCT a.[EmployeeID]) FROM [dbo].[GP_AttendanceRecords] a JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
         WHERE e.[ManagerEmployeeID] = @EmployeeID AND a.[AttendanceDate] = @Today AND a.[LateMinutes] > 0 AND @EmployeeID IS NOT NULL) AS [TeamLateTodayCount];

    -- ========================================================================
    -- Table 8: HR Organization Scope
    -- ========================================================================
    SELECT
        (SELECT COUNT(*) FROM [dbo].[GP_Employees] WHERE [IsActive] = 1) AS [TotalActiveEmployees],
        (SELECT COUNT(*) FROM [dbo].[GP_Employees] WHERE [IsActive] = 1 AND [HireDate] >= @StartOfMonth) AS [NewHiresThisMonth],
        (SELECT COUNT(*) FROM [dbo].[GP_Departments] WHERE [IsActive] = 1) AS [DepartmentCount],
        (SELECT COUNT(*) FROM [dbo].[GP_LeaveRequests] WHERE [RequestStatus] = 'PENDING_HR' AND [IsActive] = 1) AS [PendingHRLeaveApprovals],
        (SELECT COUNT(*) FROM [dbo].[GP_LeaveCancellationRequests] WHERE [CancellationStatus] = 'PENDING' AND [IsActive] = 1) AS [PendingHRCancellations],
        (SELECT COUNT(*) FROM [dbo].[GP_AttendanceCorrections] WHERE [RequestStatus] = 'PENDING_HR') AS [PendingHRAttendanceCorrections],
        (SELECT COUNT(DISTINCT [EmployeeID]) FROM [dbo].[GP_LeaveRequests] WHERE [RequestStatus] = 'APPROVED' AND [IsActive] = 1 AND @Today BETWEEN [StartDate] AND [EndDate]) AS [OrgOnLeaveToday],
        (SELECT COUNT(*) FROM [dbo].[GP_Employees] e WHERE e.[IsActive] = 1 
         AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeShiftAssignments] esa WHERE esa.[EmployeeID] = e.[EmployeeID] AND esa.[IsActive] = 1 AND @Today >= esa.[EffectiveFrom] AND (esa.[EffectiveTo] IS NULL OR @Today <= esa.[EffectiveTo]))) AS [MissingShiftAssignments],
        (SELECT COUNT(*) FROM [dbo].[GP_AttendanceRecords] WHERE [AttendanceDate] = @Today AND (UPPER([AttendanceStatus]) = 'ABSENT' OR [LateMinutes] > 0)) AS [TodayAttendanceExceptions];

    -- ========================================================================
    -- Table 9: Payroll Scope (Metadata and Counts ONLY - NEVER SALARY AMOUNTS!)
    -- ========================================================================
    SELECT
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[Status] AS [PeriodStatus],
        (SELECT COUNT(*) FROM [dbo].[GP_Employees] WHERE [IsActive] = 1) AS [ActiveEmployeesCount],
        (SELECT COUNT(*) FROM [dbo].[GP_Employees] e WHERE e.[IsActive] = 1 
         AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeSalaryHistory] s WHERE s.[EmployeeID] = e.[EmployeeID] AND s.[IsCurrent] = 1)) AS [MissingSalaryConfigCount],
        ISNULL((SELECT COUNT(*) FROM [dbo].[GP_PayrollRecords] pr WHERE pr.[PayrollPeriodID] = p.[PayrollPeriodID] AND UPPER(pr.[PayrollStatus]) = 'DRAFT'), 0) AS [DraftRecordsCount],
        ISNULL((SELECT COUNT(*) FROM [dbo].[GP_PayrollRecords] pr WHERE pr.[PayrollPeriodID] = p.[PayrollPeriodID] AND UPPER(pr.[PayrollStatus]) = 'CALCULATED'), 0) AS [CalculatedRecordsCount],
        ISNULL((SELECT COUNT(*) FROM [dbo].[GP_PayrollRecords] pr WHERE pr.[PayrollPeriodID] = p.[PayrollPeriodID] AND UPPER(pr.[PayrollStatus]) = 'FINALIZED'), 0) AS [FinalizedRecordsCount],
        ISNULL((SELECT COUNT(*) FROM [dbo].[GP_PayrollValidationResults] vr WHERE vr.[PayrollPeriodID] = p.[PayrollPeriodID] AND vr.[Severity] = 'ERROR' AND vr.[IsResolved] = 0), 0) AS [ValidationErrorsCount]
    FROM (SELECT 1 AS [Dummy]) dummy
    OUTER APPLY (
        SELECT TOP 1 *
        FROM [dbo].[GP_PayrollPeriods]
        ORDER BY [PayrollYear] DESC, [PayrollMonth] DESC, [PayrollPeriodID] DESC
    ) p;

    -- ========================================================================
    -- Table 10: Administration & Security Operational Scope
    -- ========================================================================
    SELECT
        (SELECT COUNT(*) FROM [dbo].[GP_Users]) AS [TotalUsersCount],
        (SELECT COUNT(*) FROM [dbo].[GP_Users] WHERE [IsActive] = 1) AS [ActiveUsersCount],
        (SELECT COUNT(*) FROM [dbo].[GP_Users] WHERE [IsLockedOut] = 1 OR [IsLockedPermanently] = 1) AS [LockedUsersCount],
        (SELECT COUNT(*) FROM [dbo].[AuditTrail] WHERE [Module] = 'Auth' AND [ActionType] = 'LOGIN' AND [Result] = 'FAILURE' AND [TimestampUtc] >= DATEADD(HOUR, -24, SYSUTCDATETIME())) AS [FailedLoginsLast24Hours],
        (SELECT COUNT(*) FROM [dbo].[GP_NotificationOutbox] WHERE [Status] IN ('PENDING', 'DEFERRED', 'RETRY')) AS [NotificationOutboxPendingCount],
        (SELECT COUNT(*) FROM [dbo].[GP_NotificationOutbox] WHERE [Status] = 'FAILED') AS [NotificationOutboxFailedCount],
        (SELECT COUNT(*) FROM [dbo].[AuditTrail] WHERE [TimestampUtc] >= DATEADD(HOUR, -24, SYSUTCDATETIME())) AS [RecentAuditEventsCount];

END;
GO

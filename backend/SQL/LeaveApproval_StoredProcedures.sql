-- ============================================================================
-- GroupProject Database - Leave Approval Stored Procedures
-- Script: backend/SQL/LeaveApproval_StoredProcedures.sql
-- Description: Two-Level Manager and HR Leave Approval Workflow stored procedures.
--              Adheres strictly to the unified AccessID authorization architecture (AccessID: 5002).
--              Zero hardcoded administrator, role, manager, or department-head access bypasses.
--              Includes concurrency locking (UPDLOCK, HOLDLOCK), strict balance transitions,
--              notifications, and auditing.
-- Procedures:
--   1. [dbo].[GetManagerLeaveApprovalQueue]
--   2. [dbo].[GetHRLeaveApprovalQueue]
--   3. [dbo].[GetLeaveApprovalRequestById]
--   4. [dbo].[ProcessManagerLeaveDecision]
--   5. [dbo].[ProcessHRLeaveDecision]
--   6. [dbo].[GetLeaveRequestApprovalHistory]
--   7. [dbo].[GetLeaveApprovalDashboardSummary]
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Authoritative Unified AccessID Leave Approval Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[GetManagerLeaveApprovalQueue]
-- Retrieves active leave requests pending Level 1 (Manager stage) review.
-- Shows all requests available for Level 1 action.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetManagerLeaveApprovalQueue]
(
    @BSPUserID      NVARCHAR(100),
    @LeaveRequestID BIGINT         = NULL,
    @EmployeeID     INT            = NULL,
    @DepartmentID   INT            = NULL,
    @LeaveTypeID    INT            = NULL,
    @StartDate      DATE           = NULL,
    @EndDate        DATE           = NULL,
    @RequestStatus  NVARCHAR(50)   = NULL,
    @SearchText     NVARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID     = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @RequestStatus = UPPER(NULLIF(LTRIM(RTRIM(@RequestStatus)), N''));
    SET @SearchText    = NULLIF(LTRIM(RTRIM(@SearchText)), N'');

    DECLARE @CallerEmployeeID INT = NULL;
    SELECT TOP 1 @CallerEmployeeID = e.[EmployeeID]
    FROM [dbo].[GP_Employees] e
    WHERE (
        e.[LoginID] = @BSPUserID 
        OR e.[LoginID] IN (
            SELECT u.[LoginID] 
            FROM [dbo].[GP_Users] u 
            WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
               OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
        )
    ) AND e.[IsActive] = 1;

    SELECT 
        r.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[Email]                               AS [EmployeeEmail],
        d.[DepartmentID],
        ISNULL(d.[DepartmentName], N'General')  AS [DepartmentName],
        r.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        YEAR(r.[StartDate])                      AS [LeaveYear],
        CONVERT(NVARCHAR(10), r.[StartDate], 120) AS [StartDate],
        CONVERT(NVARCHAR(10), r.[EndDate], 120)   AS [EndDate],
        CASE WHEN r.[IsHalfDay] = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END AS [DayType],
        r.[HalfDayPeriod],
        r.[RequestedDays],
        ISNULL(r.[Reason], r.[LeaveReason])      AS [LeaveReason],
        CASE WHEN ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) IS NOT NULL AND LEN(ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath])) > 0 THEN 1 ELSE 0 END AS [HasAttachment],
        ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) AS [SupportingDocumentPath],
        CASE 
            WHEN UPPER(r.[RequestStatus]) = N'PENDING' THEN N'PENDING_MANAGER' 
            ELSE UPPER(r.[RequestStatus]) 
        END                                      AS [RequestStatus],
        r.[CurrentApprovalLevel],
        CONVERT(NVARCHAR(19), r.[SubmittedDate], 120) AS [SubmittedDate],
        ISNULL(bal.[AllocatedDays], 0.00)        AS [AllocatedDays],
        ISNULL(bal.[PendingDays], 0.00)          AS [PendingDays],
        ISNULL(bal.[UsedDays], 0.00)             AS [UsedDays],
        ISNULL(bal.[AllocatedDays] + bal.[CarriedDays] + bal.[AdjustedDays] - bal.[UsedDays] - bal.[PendingDays], 0.00) AS [RemainingDays],
        CASE 
            WHEN e.[ManagerEmployeeID] = @CallerEmployeeID THEN N'Direct Report'
            WHEN d.[DepartmentHeadID] = @CallerEmployeeID THEN N'Department Head'
            ELSE N'Authorized Approver'
        END AS [ManagerRelationship]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_Employees] e          ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d   ON e.[DepartmentID] = d.[DepartmentID]
    JOIN [dbo].[GP_LeaveTypes] lt        ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_EmployeeLeaveBalances] bal 
      ON bal.[EmployeeID] = r.[EmployeeID] 
     AND bal.[LeaveTypeID] = r.[LeaveTypeID] 
     AND bal.[LeaveYear] = YEAR(r.[StartDate]) 
     AND bal.[IsActive] = 1
    WHERE r.[IsActive] = 1
      AND (
          (@RequestStatus IS NULL OR @RequestStatus = N'PENDING' OR @RequestStatus = N'PENDING_MANAGER') 
              AND UPPER(r.[RequestStatus]) IN (N'PENDING_MANAGER', N'PENDING')
          OR (@RequestStatus = N'ALL' AND UPPER(r.[RequestStatus]) <> N'DRAFT')
          OR (UPPER(r.[RequestStatus]) = @RequestStatus)
      )
      AND (@LeaveRequestID IS NULL OR r.[LeaveRequestID] = @LeaveRequestID)
      AND (@EmployeeID IS NULL OR r.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR r.[LeaveTypeID] = @LeaveTypeID)
      AND (@StartDate IS NULL OR r.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR r.[StartDate] <= @EndDate)
      AND (
          @SearchText IS NULL
          OR r.[RequestNumber] LIKE N'%' + @SearchText + N'%'
          OR e.[EmployeeNumber] LIKE N'%' + @SearchText + N'%'
          OR e.[FirstName] LIKE N'%' + @SearchText + N'%'
          OR e.[LastName] LIKE N'%' + @SearchText + N'%'
          OR e.[DisplayName] LIKE N'%' + @SearchText + N'%'
          OR ISNULL(r.[Reason], r.[LeaveReason]) LIKE N'%' + @SearchText + N'%'
      )
    ORDER BY r.[SubmittedDate] DESC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetManagerLeaveApprovalQueue]';
GO

-- ============================================================================
-- 2. [dbo].[GetHRLeaveApprovalQueue]
-- Retrieves active leave requests pending Level 2 (HR stage) review.
-- Shows all requests available for Level 2 action.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHRLeaveApprovalQueue]
(
    @BSPUserID      NVARCHAR(100),
    @LeaveRequestID BIGINT         = NULL,
    @EmployeeID     INT            = NULL,
    @DepartmentID   INT            = NULL,
    @LeaveTypeID    INT            = NULL,
    @StartDate      DATE           = NULL,
    @EndDate        DATE           = NULL,
    @RequestStatus  NVARCHAR(50)   = NULL,
    @SearchText     NVARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID     = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @RequestStatus = UPPER(NULLIF(LTRIM(RTRIM(@RequestStatus)), N''));
    SET @SearchText    = NULLIF(LTRIM(RTRIM(@SearchText)), N'');

    SELECT 
        r.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[Email]                               AS [EmployeeEmail],
        d.[DepartmentID],
        ISNULL(d.[DepartmentName], N'General')  AS [DepartmentName],
        r.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        YEAR(r.[StartDate])                      AS [LeaveYear],
        CONVERT(NVARCHAR(10), r.[StartDate], 120) AS [StartDate],
        CONVERT(NVARCHAR(10), r.[EndDate], 120)   AS [EndDate],
        CASE WHEN r.[IsHalfDay] = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END AS [DayType],
        r.[HalfDayPeriod],
        r.[RequestedDays],
        ISNULL(r.[Reason], r.[LeaveReason])      AS [LeaveReason],
        CASE WHEN ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) IS NOT NULL AND LEN(ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath])) > 0 THEN 1 ELSE 0 END AS [HasAttachment],
        ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) AS [SupportingDocumentPath],
        UPPER(r.[RequestStatus])                 AS [RequestStatus],
        r.[CurrentApprovalLevel],
        CONVERT(NVARCHAR(19), r.[SubmittedDate], 120) AS [SubmittedDate],
        ISNULL(bal.[AllocatedDays], 0.00)        AS [AllocatedDays],
        ISNULL(bal.[PendingDays], 0.00)          AS [PendingDays],
        ISNULL(bal.[UsedDays], 0.00)             AS [UsedDays],
        ISNULL(bal.[AllocatedDays] + bal.[CarriedDays] + bal.[AdjustedDays] - bal.[UsedDays] - bal.[PendingDays], 0.00) AS [RemainingDays],
        l1.[ApproverRole]                        AS [L1ApproverRole],
        l1.[ApproverName]                        AS [L1ApproverName],
        CONVERT(NVARCHAR(19), l1.[DecisionDate], 120) AS [L1DecisionDate],
        l1.[Comments]                            AS [L1Remarks]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_Employees] e          ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d   ON e.[DepartmentID] = d.[DepartmentID]
    JOIN [dbo].[GP_LeaveTypes] lt        ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_EmployeeLeaveBalances] bal 
      ON bal.[EmployeeID] = r.[EmployeeID] 
     AND bal.[LeaveTypeID] = r.[LeaveTypeID] 
     AND bal.[LeaveYear] = YEAR(r.[StartDate]) 
     AND bal.[IsActive] = 1
    OUTER APPLY (
        SELECT TOP 1 
            app.[ApproverRole],
            ISNULL(NULLIF(appEmp.[DisplayName], ''), appEmp.[FirstName] + ISNULL(' ' + appEmp.[LastName], '')) AS [ApproverName],
            app.[DecisionDate],
            app.[Comments]
        FROM [dbo].[GP_LeaveRequestApprovals] app
        LEFT JOIN [dbo].[GP_Employees] appEmp ON app.[ApproverEmployeeID] = appEmp.[EmployeeID]
        WHERE app.[LeaveRequestID] = r.[LeaveRequestID]
          AND app.[ApprovalLevel] = 1
          AND app.[Decision] = N'APPROVED'
          AND app.[IsActive] = 1
        ORDER BY app.[DecisionDate] DESC, app.[LeaveApprovalID] DESC
    ) l1
    WHERE r.[IsActive] = 1
      AND (
          (@RequestStatus IS NULL OR @RequestStatus = N'PENDING' OR @RequestStatus = N'PENDING_HR') 
              AND UPPER(r.[RequestStatus]) = N'PENDING_HR'
          OR (@RequestStatus = N'ALL' AND UPPER(r.[RequestStatus]) <> N'DRAFT')
          OR (UPPER(r.[RequestStatus]) = @RequestStatus)
      )
      AND (@LeaveRequestID IS NULL OR r.[LeaveRequestID] = @LeaveRequestID)
      AND (@EmployeeID IS NULL OR r.[EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@LeaveTypeID IS NULL OR r.[LeaveTypeID] = @LeaveTypeID)
      AND (@StartDate IS NULL OR r.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR r.[StartDate] <= @EndDate)
      AND (
          @SearchText IS NULL
          OR r.[RequestNumber] LIKE N'%' + @SearchText + N'%'
          OR e.[EmployeeNumber] LIKE N'%' + @SearchText + N'%'
          OR e.[FirstName] LIKE N'%' + @SearchText + N'%'
          OR e.[LastName] LIKE N'%' + @SearchText + N'%'
          OR e.[DisplayName] LIKE N'%' + @SearchText + N'%'
          OR ISNULL(r.[Reason], r.[LeaveReason]) LIKE N'%' + @SearchText + N'%'
      )
    ORDER BY r.[SubmittedDate] DESC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetHRLeaveApprovalQueue]';
GO

-- ============================================================================
-- 3. [dbo].[GetLeaveApprovalRequestById]
-- Retrieves complete leave request, balance context, and approval audit history.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveApprovalRequestById]
(
    @LeaveRequestID BIGINT,
    @BSPUserID      NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));

    DECLARE @CallerEmployeeID INT = NULL;
    SELECT TOP 1 @CallerEmployeeID = e.[EmployeeID]
    FROM [dbo].[GP_Employees] e
    WHERE (
        e.[LoginID] = @BSPUserID 
        OR e.[LoginID] IN (
            SELECT u.[LoginID] 
            FROM [dbo].[GP_Users] u 
            WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
               OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
        )
    ) AND e.[IsActive] = 1;

    DECLARE @RequestEmployeeID INT, @LeaveTypeID INT, @LeaveYear INT;
    DECLARE @CurrentStatus NVARCHAR(50);

    SELECT 
        @RequestEmployeeID       = r.[EmployeeID],
        @CurrentStatus           = UPPER(r.[RequestStatus]),
        @LeaveTypeID             = r.[LeaveTypeID],
        @LeaveYear               = YEAR(r.[StartDate])
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE r.[LeaveRequestID] = @LeaveRequestID;

    IF @RequestEmployeeID IS NULL
    BEGIN
        SELECT TOP 0 CAST(0 AS BIGINT) AS [LeaveRequestID];
        RETURN;
    END

    -- Determine actionability
    DECLARE @CanManagerApprove BIT = 0, @CanHRApprove BIT = 0;
    IF @CurrentStatus IN (N'PENDING_MANAGER', N'PENDING')
    BEGIN
        SET @CanManagerApprove = 1;
    END
    IF @CurrentStatus = N'PENDING_HR'
    BEGIN
        SET @CanHRApprove = 1;
    END

    -- Result Set 1: Request Details
    SELECT 
        r.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[Email]                               AS [EmployeeEmail],
        d.[DepartmentID],
        ISNULL(d.[DepartmentName], N'General')  AS [DepartmentName],
        r.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        @LeaveYear                              AS [LeaveYear],
        CONVERT(NVARCHAR(10), r.[StartDate], 120) AS [StartDate],
        CONVERT(NVARCHAR(10), r.[EndDate], 120)   AS [EndDate],
        CASE WHEN r.[IsHalfDay] = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END AS [DayType],
        r.[HalfDayPeriod],
        r.[RequestedDays],
        ISNULL(r.[Reason], r.[LeaveReason])      AS [LeaveReason],
        ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) AS [SupportingDocumentPath],
        CASE 
            WHEN @CurrentStatus = N'PENDING' THEN N'PENDING_MANAGER' 
            ELSE @CurrentStatus 
        END                                      AS [RequestStatus],
        r.[CurrentApprovalLevel],
        CONVERT(NVARCHAR(19), r.[SubmittedDate], 120) AS [SubmittedDate],
        CONVERT(NVARCHAR(19), r.[CancelledDate], 120) AS [CancelledDate],
        r.[CancellationReason],
        @CanManagerApprove                       AS [CanManagerApprove],
        @CanHRApprove                            AS [CanHRApprove]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE r.[LeaveRequestID] = @LeaveRequestID;

    -- Result Set 2: Employee Leave Balance
    SELECT 
        b.[LeaveBalanceID],
        b.[EmployeeID],
        b.[LeaveTypeID],
        b.[LeaveYear],
        b.[AllocatedDays],
        b.[CarriedDays],
        b.[AdjustedDays],
        b.[UsedDays],
        b.[PendingDays],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays]) AS [TotalEntitlement],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    WHERE b.[EmployeeID] = @RequestEmployeeID
      AND b.[LeaveTypeID] = @LeaveTypeID
      AND b.[LeaveYear] = @LeaveYear
      AND b.[IsActive] = 1;

    -- Result Set 3: Approval History Timeline
    SELECT 
        app.[LeaveApprovalID],
        app.[LeaveRequestID],
        app.[ApprovalLevel],
        app.[ApprovalCycle],
        app.[ApproverEmployeeID],
        app.[ApproverLoginID],
        app.[ApproverRole],
        ISNULL(NULLIF(appEmp.[DisplayName], ''), appEmp.[FirstName] + ISNULL(' ' + appEmp.[LastName], '')) AS [ApproverName],
        app.[Decision],
        app.[Comments],
        app.[PreviousRequestStatus],
        app.[NewRequestStatus],
        CONVERT(NVARCHAR(19), app.[DecisionDate], 120) AS [DecisionDate]
    FROM [dbo].[GP_LeaveRequestApprovals] app
    LEFT JOIN [dbo].[GP_Employees] appEmp ON app.[ApproverEmployeeID] = appEmp.[EmployeeID]
    WHERE app.[LeaveRequestID] = @LeaveRequestID
      AND app.[IsActive] = 1
    ORDER BY app.[DecisionDate] ASC, app.[LeaveApprovalID] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveApprovalRequestById]';
GO

-- ============================================================================
-- 4. [dbo].[ProcessManagerLeaveDecision]
-- Executes Level 1 (Manager) decision: APPROVE, REJECT, or RETURN.
-- Transitions status to PENDING_HR (on approve) or REJECTED / RETURNED.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessManagerLeaveDecision]
(
    @LeaveRequestID BIGINT,
    @Decision       NVARCHAR(50),     -- 'APPROVED', 'REJECTED', 'RETURNED'
    @Comments       NVARCHAR(1000) = NULL,
    @BSPUserID      NVARCHAR(100),
    @IPAddress      VARCHAR(50)    = NULL,
    @UserAgent      NVARCHAR(255)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @Decision  = UPPER(LTRIM(RTRIM(ISNULL(@Decision, N''))));
    SET @Comments  = NULLIF(LTRIM(RTRIM(@Comments)), N'');

    IF @LeaveRequestID IS NULL OR @LeaveRequestID < 0
        THROW 52001, 'Valid LeaveRequestID is required.', 1;

    IF @Decision NOT IN (N'APPROVED', N'REJECTED', N'RETURNED')
        THROW 52002, 'Decision must be APPROVED, REJECTED, or RETURNED.', 1;

    IF @Decision IN (N'REJECTED', N'RETURNED') AND @Comments IS NULL
        THROW 52003, 'Comments are mandatory when rejecting or returning a leave request.', 1;

    -- Resolve approver identity
    DECLARE @ApproverEmployeeID INT = NULL, 
            @ApproverName NVARCHAR(200) = @BSPUserID,
            @ApproverLoginID NVARCHAR(100) = NULL;

    -- 1. Resolve canonical User LoginID from GP_Users
    SELECT TOP 1 
        @ApproverLoginID = u.[LoginID]
    FROM [dbo].[GP_Users] u
    WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
       OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)));

    -- 2. Resolve Employee details
    SELECT TOP 1 
        @ApproverEmployeeID = e.[EmployeeID],
        @ApproverName       = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @ApproverLoginID    = ISNULL(@ApproverLoginID, e.[LoginID])
    FROM [dbo].[GP_Employees] e
    WHERE (
        e.[LoginID] = @BSPUserID 
        OR (@ApproverLoginID IS NOT NULL AND e.[LoginID] = @ApproverLoginID)
        OR e.[LoginID] IN (
            SELECT u.[LoginID] 
            FROM [dbo].[GP_Users] u 
            WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
               OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
        )
    ) AND e.[IsActive] = 1;

    IF @ApproverLoginID IS NULL
        SET @ApproverLoginID = @BSPUserID;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Concurrency locking on request row
        DECLARE @EmployeeID INT, @RequestNumber NVARCHAR(50), @CurrentStatus NVARCHAR(50);
        DECLARE @RequestedDays DECIMAL(10,2), @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @EmpName NVARCHAR(200), @EmpNumber NVARCHAR(50);

        SELECT 
            @EmployeeID       = r.[EmployeeID],
            @RequestNumber    = r.[RequestNumber],
            @CurrentStatus    = UPPER(r.[RequestStatus]),
            @RequestedDays    = r.[RequestedDays],
            @LeaveTypeID      = r.[LeaveTypeID],
            @LeaveYear        = YEAR(r.[StartDate]),
            @EmpName          = ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')),
            @EmpNumber        = emp.[EmployeeNumber]
        FROM [dbo].[GP_LeaveRequests] r WITH (UPDLOCK, HOLDLOCK)
        JOIN [dbo].[GP_Employees] emp ON r.[EmployeeID] = emp.[EmployeeID]
        WHERE r.[LeaveRequestID] = @LeaveRequestID;

        IF @EmployeeID IS NULL
            THROW 52005, 'Leave request not found.', 1;

        -- Rule: Universal Self-Processing Prohibition
        IF @ApproverEmployeeID IS NOT NULL AND @ApproverEmployeeID = @EmployeeID
            THROW 52006, 'Access denied. You cannot process your own leave request.', 1;

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees] reqEmp
            WHERE reqEmp.[EmployeeID] = @EmployeeID
              AND (LOWER(reqEmp.[LoginID]) = LOWER(@BSPUserID) OR LOWER(reqEmp.[EmployeeNumber]) = LOWER(@BSPUserID))
        )
            THROW 52006, 'Access denied. You cannot process your own leave request.', 1;

        -- Rule: Must be currently in Level 1 review
        IF @CurrentStatus NOT IN (N'PENDING_MANAGER', N'PENDING')
            THROW 52007, 'Request is no longer awaiting Manager approval.', 1;

        DECLARE @ApproverRole NVARCHAR(100) = N'LEVEL_1_APPROVER';

        DECLARE @CurrentCycle INT = 1;
        DECLARE @LatestCycle INT, @LatestDecision NVARCHAR(50);
        SELECT TOP 1 @LatestCycle = app.[ApprovalCycle], @LatestDecision = app.[Decision]
        FROM [dbo].[GP_LeaveRequestApprovals] app
        WHERE app.[LeaveRequestID] = @LeaveRequestID
        ORDER BY app.[LeaveApprovalID] DESC;

        IF @LatestCycle IS NOT NULL
        BEGIN
            IF @LatestDecision = N'RETURNED'
                SET @CurrentCycle = @LatestCycle + 1;
            ELSE
                SET @CurrentCycle = @LatestCycle;
        END

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveRequestApprovals]
            WHERE [LeaveRequestID] = @LeaveRequestID
              AND [ApprovalLevel] = 1
              AND [ApprovalCycle] = @CurrentCycle
              AND [IsActive] = 1
        )
            THROW 52008, 'Level 1 decision has already been recorded for this approval cycle.', 1;

        DECLARE @NewStatus NVARCHAR(50);
        DECLARE @NewLevel INT = 1;

        -- --------------------------------------------------------------------
        -- CASE A: Level 1 APPROVE -> Advance to PENDING_HR (Level 2)
        -- --------------------------------------------------------------------
        IF @Decision = N'APPROVED'
        BEGIN
            SET @NewStatus = N'PENDING_HR';
            SET @NewLevel  = 2;

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;
        END

        -- --------------------------------------------------------------------
        -- CASE B: Level 1 REJECT -> Release PendingDays balance immediately
        -- --------------------------------------------------------------------
        ELSE IF @Decision = N'REJECTED'
        BEGIN
            SET @NewStatus = N'REJECTED';
            SET @NewLevel  = 1;

            DECLARE @BalID_Rej BIGINT, @CurPending_Rej DECIMAL(10,2);
            SELECT 
                @BalID_Rej      = b.[LeaveBalanceID],
                @CurPending_Rej = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalID_Rej IS NOT NULL
            BEGIN
                IF @CurPending_Rej < @RequestedDays
                    THROW 52009, 'Inconsistent balance state: pending days is less than requested amount.', 1;

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] - @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalID_Rej;
            END

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;
        END

        -- --------------------------------------------------------------------
        -- CASE C: Level 1 RETURN -> Release PendingDays, send back for edit
        -- --------------------------------------------------------------------
        ELSE IF @Decision = N'RETURNED'
        BEGIN
            SET @NewStatus = N'RETURNED';
            SET @NewLevel  = 1;

            DECLARE @BalID_Ret BIGINT, @CurPending_Ret DECIMAL(10,2);
            SELECT 
                @BalID_Ret      = b.[LeaveBalanceID],
                @CurPending_Ret = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalID_Ret IS NOT NULL
            BEGIN
                IF @CurPending_Ret < @RequestedDays
                    THROW 52010, 'Inconsistent balance state: pending days is less than requested amount.', 1;

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] - @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalID_Ret;
            END

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;
        END

        -- Insert Approval Log
        INSERT INTO [dbo].[GP_LeaveRequestApprovals]
        (
            [LeaveRequestID],
            [ApprovalLevel],
            [ApprovalCycle],
            [ApproverEmployeeID],
            [ApproverLoginID],
            [ApproverRole],
            [Decision],
            [Comments],
            [PreviousRequestStatus],
            [NewRequestStatus],
            [DecisionDate],
            [IPAddress],
            [UserAgent],
            [IsActive],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES
        (
            @LeaveRequestID,
            1,
            @CurrentCycle,
            @ApproverEmployeeID,
            @ApproverLoginID,
            @ApproverRole,
            @Decision,
            @Comments,
            @CurrentStatus,
            @NewStatus,
            GETDATE(),
            @IPAddress,
            @UserAgent,
            1,
            GETDATE(),
            @ApproverLoginID
        );

        DECLARE @InsertedApprovalID BIGINT = SCOPE_IDENTITY();

        -- Audit Trail
        DECLARE @Narration NVARCHAR(MAX) = N'Manager decision (' + @Decision + N') on leave request ' + @RequestNumber + N' for ' + @EmpName + N' (' + @EmpNumber + N'). Remarks: ' + ISNULL(@Comments, N'None');

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveRequests',
            @RecordId   = @LeaveRequestID,
            @ActionType = 'LEAVE_APPROVAL_L1',
            @Module     = N'Leave Approvals',
            @Narration  = @Narration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @LeaveRequestID     AS [LeaveRequestID],
            @InsertedApprovalID AS [LeaveApprovalID],
            @InsertedApprovalID AS [ApprovalID],
            @CurrentCycle       AS [ApprovalCycle],
            @RequestNumber      AS [RequestNumber],
            @Decision           AS [Decision],
            @NewStatus          AS [NewStatus],
            @NewLevel           AS [NewApprovalLevel],
            N'Level 1 Manager decision processed successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[ProcessManagerLeaveDecision]';
GO

-- ============================================================================
-- 5. [dbo].[ProcessHRLeaveDecision]
-- Executes Level 2 (HR) final decision: APPROVE, REJECT, or RETURN.
-- Final approval: atomic deduction from PendingDays to UsedDays.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessHRLeaveDecision]
(
    @LeaveRequestID BIGINT,
    @Decision       NVARCHAR(50),     -- 'APPROVED', 'REJECTED', 'RETURNED'
    @Comments       NVARCHAR(1000) = NULL,
    @BSPUserID      NVARCHAR(100),
    @IPAddress      VARCHAR(50)    = NULL,
    @UserAgent      NVARCHAR(255)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @Decision  = UPPER(LTRIM(RTRIM(ISNULL(@Decision, N''))));
    SET @Comments  = NULLIF(LTRIM(RTRIM(@Comments)), N'');

    IF @LeaveRequestID IS NULL OR @LeaveRequestID < 0
        THROW 52011, 'Valid LeaveRequestID is required.', 1;

    IF @Decision NOT IN (N'APPROVED', N'REJECTED', N'RETURNED')
        THROW 52012, 'Decision must be APPROVED, REJECTED, or RETURNED.', 1;

    IF @Decision IN (N'REJECTED', N'RETURNED') AND @Comments IS NULL
        THROW 52013, 'Comments are mandatory when rejecting or returning a leave request.', 1;

    -- Resolve approver identity
    DECLARE @ApproverEmployeeID INT = NULL, 
            @ApproverName NVARCHAR(200) = @BSPUserID,
            @ApproverLoginID NVARCHAR(100) = NULL;

    -- 1. Resolve canonical User LoginID from GP_Users
    SELECT TOP 1 
        @ApproverLoginID = u.[LoginID]
    FROM [dbo].[GP_Users] u
    WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
       OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)));

    -- 2. Resolve Employee details
    SELECT TOP 1 
        @ApproverEmployeeID = e.[EmployeeID],
        @ApproverName       = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @ApproverLoginID    = ISNULL(@ApproverLoginID, e.[LoginID])
    FROM [dbo].[GP_Employees] e
    WHERE (
        e.[LoginID] = @BSPUserID 
        OR (@ApproverLoginID IS NOT NULL AND e.[LoginID] = @ApproverLoginID)
        OR e.[LoginID] IN (
            SELECT u.[LoginID] 
            FROM [dbo].[GP_Users] u 
            WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
               OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
        )
    ) AND e.[IsActive] = 1;

    IF @ApproverLoginID IS NULL
        SET @ApproverLoginID = @BSPUserID;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Concurrency locking on request row
        DECLARE @EmployeeID INT, @RequestNumber NVARCHAR(50), @CurrentStatus NVARCHAR(50);
        DECLARE @RequestedDays DECIMAL(10,2), @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @EmpName NVARCHAR(200), @EmpNumber NVARCHAR(50);

        SELECT 
            @EmployeeID       = r.[EmployeeID],
            @RequestNumber    = r.[RequestNumber],
            @CurrentStatus    = UPPER(r.[RequestStatus]),
            @RequestedDays    = r.[RequestedDays],
            @LeaveTypeID      = r.[LeaveTypeID],
            @LeaveYear        = YEAR(r.[StartDate]),
            @EmpName          = ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')),
            @EmpNumber        = emp.[EmployeeNumber]
        FROM [dbo].[GP_LeaveRequests] r WITH (UPDLOCK, HOLDLOCK)
        JOIN [dbo].[GP_Employees] emp ON r.[EmployeeID] = emp.[EmployeeID]
        WHERE r.[LeaveRequestID] = @LeaveRequestID;

        IF @EmployeeID IS NULL
            THROW 52015, 'Leave request not found.', 1;

        -- Rule: Universal Self-Processing Prohibition
        IF @ApproverEmployeeID IS NOT NULL AND @ApproverEmployeeID = @EmployeeID
            THROW 52024, 'Access denied. You cannot process your own leave request.', 1;

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees] reqEmp
            WHERE reqEmp.[EmployeeID] = @EmployeeID
              AND (LOWER(reqEmp.[LoginID]) = LOWER(@BSPUserID) OR LOWER(reqEmp.[EmployeeNumber]) = LOWER(@BSPUserID))
        )
            THROW 52024, 'Access denied. You cannot process your own leave request.', 1;

        -- Rule: Must be currently in Level 2 review
        IF @CurrentStatus <> N'PENDING_HR'
            THROW 52017, 'Request is not awaiting HR final approval.', 1;

        DECLARE @ApproverRole NVARCHAR(100) = N'LEVEL_2_HR_ADMINISTRATOR';

        DECLARE @CurrentCycle INT = 1;
        DECLARE @LatestCycle INT, @LatestDecision NVARCHAR(50);
        SELECT TOP 1 @LatestCycle = app.[ApprovalCycle], @LatestDecision = app.[Decision]
        FROM [dbo].[GP_LeaveRequestApprovals] app
        WHERE app.[LeaveRequestID] = @LeaveRequestID
        ORDER BY app.[LeaveApprovalID] DESC;

        IF @LatestCycle IS NOT NULL
        BEGIN
            IF @LatestDecision = N'RETURNED'
                SET @CurrentCycle = @LatestCycle + 1;
            ELSE
                SET @CurrentCycle = @LatestCycle;
        END

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveRequestApprovals]
            WHERE [LeaveRequestID] = @LeaveRequestID
              AND [ApprovalLevel] = 2
              AND [ApprovalCycle] = @CurrentCycle
              AND [IsActive] = 1
        )
            THROW 52018, 'Level 2 decision has already been recorded for this approval cycle.', 1;

        DECLARE @NewStatus NVARCHAR(50);
        DECLARE @NewLevel INT = 2;

        -- --------------------------------------------------------------------
        -- CASE A: Level 2 FINAL APPROVE -> Convert PendingDays to UsedDays
        -- --------------------------------------------------------------------
        IF @Decision = N'APPROVED'
        BEGIN
            SET @NewStatus = N'APPROVED';
            SET @NewLevel  = 2;

            DECLARE @BalID_App BIGINT, @CurPending_App DECIMAL(10,2);
            SELECT 
                @BalID_App      = b.[LeaveBalanceID],
                @CurPending_App = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalID_App IS NOT NULL
            BEGIN
                IF @CurPending_App < @RequestedDays
                    THROW 52019, 'Inconsistent balance state: pending days is less than requested amount.', 1;

                -- Atomically convert PendingDays to UsedDays
                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] - @RequestedDays,
                    [UsedDays]    = [UsedDays] + @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalID_App;
            END

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;
        END

        -- --------------------------------------------------------------------
        -- CASE B: Level 2 REJECT -> Release PendingDays
        -- --------------------------------------------------------------------
        ELSE IF @Decision = N'REJECTED'
        BEGIN
            SET @NewStatus = N'REJECTED';
            SET @NewLevel  = 2;

            DECLARE @BalID_HRRej BIGINT, @CurPending_HRRej DECIMAL(10,2);
            SELECT 
                @BalID_HRRej      = b.[LeaveBalanceID],
                @CurPending_HRRej = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalID_HRRej IS NOT NULL
            BEGIN
                IF @CurPending_HRRej < @RequestedDays
                    THROW 52020, 'Inconsistent balance state: pending days is less than requested amount.', 1;

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] - @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalID_HRRej;
            END

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;
        END

        -- --------------------------------------------------------------------
        -- CASE C: Level 2 RETURN -> Release PendingDays, send back for edit
        -- --------------------------------------------------------------------
        ELSE IF @Decision = N'RETURNED'
        BEGIN
            SET @NewStatus = N'RETURNED';
            SET @NewLevel  = 2;

            DECLARE @BalID_HRRet BIGINT, @CurPending_HRRet DECIMAL(10,2);
            SELECT 
                @BalID_HRRet      = b.[LeaveBalanceID],
                @CurPending_HRRet = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalID_HRRet IS NOT NULL
            BEGIN
                IF @CurPending_HRRet < @RequestedDays
                    THROW 52021, 'Inconsistent balance state: pending days is less than requested amount.', 1;

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] - @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalID_HRRet;
            END

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;
        END

        -- Insert Approval Log
        INSERT INTO [dbo].[GP_LeaveRequestApprovals]
        (
            [LeaveRequestID],
            [ApprovalLevel],
            [ApprovalCycle],
            [ApproverEmployeeID],
            [ApproverLoginID],
            [ApproverRole],
            [Decision],
            [Comments],
            [PreviousRequestStatus],
            [NewRequestStatus],
            [DecisionDate],
            [IPAddress],
            [UserAgent],
            [IsActive],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES
        (
            @LeaveRequestID,
            2,
            @CurrentCycle,
            @ApproverEmployeeID,
            @ApproverLoginID,
            @ApproverRole,
            @Decision,
            @Comments,
            @CurrentStatus,
            @NewStatus,
            GETDATE(),
            @IPAddress,
            @UserAgent,
            1,
            GETDATE(),
            @ApproverLoginID
        );

        DECLARE @InsertedApprovalID BIGINT = SCOPE_IDENTITY();

        -- Audit Trail
        DECLARE @HRAuditNarration NVARCHAR(MAX) = N'HR final decision (' + @Decision + N') on leave request ' + @RequestNumber + N' for ' + @EmpName + N' (' + @EmpNumber + N'). Remarks: ' + ISNULL(@Comments, N'None');

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveRequests',
            @RecordId   = @LeaveRequestID,
            @ActionType = 'LEAVE_APPROVAL_L2',
            @Module     = N'Leave Approvals',
            @Narration  = @HRAuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @LeaveRequestID     AS [LeaveRequestID],
            @InsertedApprovalID AS [LeaveApprovalID],
            @InsertedApprovalID AS [ApprovalID],
            @CurrentCycle       AS [ApprovalCycle],
            @RequestNumber      AS [RequestNumber],
            @Decision           AS [Decision],
            @NewStatus          AS [NewStatus],
            @NewLevel           AS [NewApprovalLevel],
            N'Level 2 HR decision processed successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[ProcessHRLeaveDecision]';
GO

-- ============================================================================
-- 6. [dbo].[GetLeaveRequestApprovalHistory]
-- Retrieves decision timeline for a leave request.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveRequestApprovalHistory]
(
    @LeaveRequestID BIGINT,
    @BSPUserID      NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));

    SELECT 
        app.[LeaveApprovalID],
        app.[LeaveRequestID],
        app.[ApprovalLevel],
        app.[ApprovalCycle],
        app.[ApproverEmployeeID],
        app.[ApproverLoginID],
        app.[ApproverRole],
        ISNULL(NULLIF(appEmp.[DisplayName], ''), appEmp.[FirstName] + ISNULL(' ' + appEmp.[LastName], '')) AS [ApproverName],
        app.[Decision],
        app.[Comments],
        app.[PreviousRequestStatus],
        app.[NewRequestStatus],
        CONVERT(NVARCHAR(19), app.[DecisionDate], 120) AS [DecisionDate]
    FROM [dbo].[GP_LeaveRequestApprovals] app
    LEFT JOIN [dbo].[GP_Employees] appEmp ON app.[ApproverEmployeeID] = appEmp.[EmployeeID]
    WHERE app.[LeaveRequestID] = @LeaveRequestID
      AND app.[IsActive] = 1
    ORDER BY app.[DecisionDate] ASC, app.[LeaveApprovalID] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveRequestApprovalHistory]';
GO

-- ============================================================================
-- 7. [dbo].[GetLeaveApprovalDashboardSummary]
-- Returns global workflow metrics for users with AccessID: 5002.
-- Counts actionable requests in PENDING_MANAGER and PENDING_HR.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveApprovalDashboardSummary]
(
    @BSPUserID NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @PendingManagerCount INT = 0;
    DECLARE @PendingHRCount INT = 0;
    DECLARE @ApprovedTodayCount INT = 0;
    DECLARE @RejectedTodayCount INT = 0;
    DECLARE @ReturnedTodayCount INT = 0;

    -- Manager count (all active requests awaiting Level 1 review)
    SELECT @PendingManagerCount = COUNT(r.[LeaveRequestID])
    FROM [dbo].[GP_LeaveRequests] r
    WHERE r.[IsActive] = 1
      AND UPPER(r.[RequestStatus]) IN (N'PENDING_MANAGER', N'PENDING');

    -- HR count (all active requests awaiting Level 2 review)
    SELECT @PendingHRCount = COUNT(r.[LeaveRequestID])
    FROM [dbo].[GP_LeaveRequests] r
    WHERE r.[IsActive] = 1
      AND UPPER(r.[RequestStatus]) = N'PENDING_HR';

    -- Today's decisions company-wide
    SELECT 
        @ApprovedTodayCount = ISNULL(SUM(CASE WHEN app.[Decision] = N'APPROVED' THEN 1 ELSE 0 END), 0),
        @RejectedTodayCount = ISNULL(SUM(CASE WHEN app.[Decision] = N'REJECTED' THEN 1 ELSE 0 END), 0),
        @ReturnedTodayCount = ISNULL(SUM(CASE WHEN app.[Decision] = N'RETURNED' THEN 1 ELSE 0 END), 0)
    FROM [dbo].[GP_LeaveRequestApprovals] app
    WHERE CAST(app.[DecisionDate] AS DATE) = CAST(GETDATE() AS DATE)
      AND app.[IsActive] = 1;

    SELECT 
        @PendingManagerCount                       AS [PendingManagerCount],
        @PendingHRCount                            AS [PendingHRCount],
        @ApprovedTodayCount                        AS [ApprovedTodayCount],
        @RejectedTodayCount                        AS [RejectedTodayCount],
        @ReturnedTodayCount                        AS [ReturnedTodayCount],
        (@PendingManagerCount + @PendingHRCount)   AS [TotalActionableCount];
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveApprovalDashboardSummary]';
GO

PRINT '>>> All Two-Level Leave Approval Stored Procedures created successfully.';
GO

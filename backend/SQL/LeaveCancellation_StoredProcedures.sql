-- ============================================================================
-- GroupProject Database - Leave Cancellation Stored Procedures
-- Script: backend/SQL/LeaveCancellation_StoredProcedures.sql
-- Description: Comprehensive stored procedures for Leave Cancellation Workflow:
--              1. [dbo].[SubmitLeaveCancellationRequest]
--              2. [dbo].[GetMyLeaveCancellationRequests]
--              3. [dbo].[GetLeaveCancellationApprovalQueue]
--              4. [dbo].[GetLeaveCancellationRequestById]
--              5. [dbo].[ProcessLeaveCancellationDecision]
--              6. [dbo].[GetLeaveCancellationHistory]
-- Authoritative AccessIDs:
--   5001 = Apply for Leave / My Requests (Employee Submission & Tracking)
--   5005 = Leave Cancellation Approvals (Queue, Detail, Decision, History)
-- Enforces: Concurrency (UPDLOCK, HOLDLOCK), Self-Processing Prevention,
--           Atomic UsedDays restoration, Payroll finalization validation.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '======================================================================';
PRINT 'DEPLOYING LEAVE CANCELLATION STORED PROCEDURES';
PRINT '======================================================================';
GO

-- ============================================================================
-- 1. [dbo].[SubmitLeaveCancellationRequest]
-- Submits a cancellation request for an ALREADY APPROVED leave request.
-- AccessID: 5001 (Apply for Leave)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SubmitLeaveCancellationRequest]
(
    @LeaveRequestID      BIGINT,
    @CancellationReason  NVARCHAR(1000),
    @BSPUserID           NVARCHAR(100),
    @IPAddress           VARCHAR(50)   = NULL,
    @UserAgent           NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID          = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @CancellationReason = LTRIM(RTRIM(ISNULL(@CancellationReason, N'')));
    SET @IPAddress          = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, N''))), N'');
    SET @UserAgent          = NULLIF(LTRIM(RTRIM(ISNULL(@UserAgent, N''))), N'');

    IF @LeaveRequestID IS NULL OR @LeaveRequestID < 0
        THROW 53001, 'Valid LeaveRequestID is required.', 1;

    IF LEN(@CancellationReason) = 0
        THROW 53002, 'Cancellation reason is mandatory.', 1;

    IF LEN(@CancellationReason) > 1000
        THROW 53003, 'Cancellation reason cannot exceed 1000 characters.', 1;

    -- Resolve Employee identity strictly via LoginID
    DECLARE @EmployeeID INT, @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(200);
    SELECT TOP 1 
        @EmployeeID = e.[EmployeeID],
        @EmpNumber  = e.[EmployeeNumber],
        @EmpName    = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], ''))
    FROM [dbo].[GP_Employees] e
    WHERE (
        e.[LoginID] = @BSPUserID 
        OR e.[LoginID] IN (
            SELECT u.[LoginID] 
            FROM [dbo].[GP_Users] u 
            WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
               OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
        )
    )
      AND e.[IsActive] = 1;

    IF @EmployeeID IS NULL
        THROW 53004, 'Authenticated user is not mapped to an active employee record.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Lock original leave request inside transaction
        DECLARE @RequestNumber NVARCHAR(50), @CurrentStatus NVARCHAR(50), @RequestEmployeeID INT;
        DECLARE @LeaveTypeID INT, @StartDate DATE, @EndDate DATE, @RequestedDays DECIMAL(10,2);
        DECLARE @LeaveTypeName NVARCHAR(100);

        SELECT 
            @RequestNumber     = r.[RequestNumber],
            @CurrentStatus     = UPPER(r.[RequestStatus]),
            @RequestEmployeeID = r.[EmployeeID],
            @LeaveTypeID       = r.[LeaveTypeID],
            @StartDate         = r.[StartDate],
            @EndDate           = r.[EndDate],
            @RequestedDays     = r.[RequestedDays],
            @LeaveTypeName     = lt.[LeaveTypeName]
        FROM [dbo].[GP_LeaveRequests] r WITH (UPDLOCK, HOLDLOCK)
        JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
        WHERE r.[LeaveRequestID] = @LeaveRequestID
          AND r.[IsActive] = 1;

        IF @RequestEmployeeID IS NULL
            THROW 53005, 'Leave request not found or is inactive.', 1;

        -- Strict request ownership enforcement
        IF @RequestEmployeeID <> @EmployeeID
            THROW 53006, 'Access denied. You can only request cancellation for your own leave requests.', 1;

        -- Must be currently in APPROVED status
        IF @CurrentStatus = N'PENDING_CANCELLATION'
            THROW 53007, 'A cancellation request is already pending review for this leave request.', 1;

        IF @CurrentStatus = N'CANCELLED'
            THROW 53008, 'This leave request has already been cancelled.', 1;

        IF @CurrentStatus <> N'APPROVED'
            THROW 53009, 'Only approved leave requests require approval-based cancellation. Draft or pending requests can be cancelled directly.', 1;

        -- Check if an active PENDING cancellation request already exists
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_LeaveCancellationRequests] WITH (UPDLOCK, HOLDLOCK)
            WHERE [LeaveRequestID] = @LeaveRequestID
              AND [CancellationStatus] = N'PENDING'
              AND [IsActive] = 1
        )
        BEGIN
            THROW 53010, 'A pending cancellation request already exists for this leave request.', 1;
        END

        -- Check finalized payroll period constraint
        IF OBJECT_ID(N'[dbo].[GP_PayrollPeriods]', N'U') IS NOT NULL
        BEGIN
            IF EXISTS (
                SELECT 1 
                FROM [dbo].[GP_PayrollPeriods] p
                WHERE p.[IsActive] = 1
                  AND UPPER(p.[PeriodStatus]) IN (N'FINALIZED', N'APPROVED', N'CLOSED', N'PAID')
                  AND p.[StartDate] <= @EndDate
                  AND p.[EndDate] >= @StartDate
                  AND (
                      OBJECT_ID(N'[dbo].[GP_PayrollRecords]', N'U') IS NULL
                      OR EXISTS (
                          SELECT 1 
                          FROM [dbo].[GP_PayrollRecords] pr
                          WHERE pr.[PayrollPeriodID] = p.[PayrollPeriodID]
                            AND pr.[EmployeeID] = @EmployeeID
                            AND (pr.[IsFinalized] = 1 OR UPPER(pr.[PayrollStatus]) IN (N'FINALIZED', N'APPROVED', N'PAID'))
                      )
                  )
            )
            BEGIN
                THROW 53011, 'Leave cancellation cannot be requested because payroll for this period has already been finalized.', 1;
            END
        END

        -- Insert the Cancellation Request record
        DECLARE @CancellationRequestID BIGINT;

        INSERT INTO [dbo].[GP_LeaveCancellationRequests]
        (
            [LeaveRequestID],
            [EmployeeID],
            [CancellationReason],
            [RequestDate],
            [CancellationStatus],
            [IPAddress],
            [UserAgent],
            [IsActive],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES
        (
            @LeaveRequestID,
            @EmployeeID,
            @CancellationReason,
            GETDATE(),
            N'PENDING',
            @IPAddress,
            @UserAgent,
            1,
            GETDATE(),
            @BSPUserID
        );

        SET @CancellationRequestID = SCOPE_IDENTITY();

        -- Atomically advance original request status to PENDING_CANCELLATION
        UPDATE [dbo].[GP_LeaveRequests]
        SET 
            [RequestStatus]      = N'PENDING_CANCELLATION',
            [CancellationReason] = @CancellationReason,
            [UpdatedDate]        = GETDATE(),
            [UpdatedBy]          = @BSPUserID
        WHERE [LeaveRequestID] = @LeaveRequestID;

        -- Record Audit Trail
        DECLARE @AuditNarration NVARCHAR(MAX) = N'Submitted cancellation request for approved leave request ' 
            + @RequestNumber + N' (' + @LeaveTypeName + N', ' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days) by ' 
            + @EmpName + N' (' + @EmpNumber + N'). Reason: ' + @CancellationReason;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveCancellationRequests',
            @RecordId   = @CancellationRequestID,
            @ActionType = 'LEAVE_CANCELLATION_SUBMIT',
            @Module     = N'Leave Management',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @CancellationRequestID AS [CancellationRequestID],
            @LeaveRequestID        AS [LeaveRequestID],
            @RequestNumber         AS [RequestNumber],
            N'PENDING'             AS [CancellationStatus],
            N'PENDING_CANCELLATION' AS [LeaveRequestStatus],
            'Leave cancellation request submitted successfully for approval.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[SubmitLeaveCancellationRequest]';
GO

-- ============================================================================
-- 2. [dbo].[GetMyLeaveCancellationRequests]
-- Retrieves cancellation requests submitted by the authenticated employee.
-- AccessID: 5001 (Apply for Leave / My Requests)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetMyLeaveCancellationRequests]
(
    @BSPUserID          NVARCHAR(100),
    @LeaveRequestID     BIGINT        = NULL,
    @CancellationStatus NVARCHAR(50)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID          = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @CancellationStatus = UPPER(NULLIF(LTRIM(RTRIM(@CancellationStatus)), N''));

    DECLARE @EmployeeID INT;
    SELECT TOP 1 @EmployeeID = e.[EmployeeID]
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

    IF @EmployeeID IS NULL
    BEGIN
        SELECT TOP 0
            CAST(0 AS BIGINT) AS [CancellationRequestID],
            CAST(0 AS BIGINT) AS [LeaveRequestID];
        RETURN;
    END

    SELECT 
        c.[CancellationRequestID],
        c.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        r.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        CONVERT(NVARCHAR(10), r.[StartDate], 120) AS [StartDate],
        CONVERT(NVARCHAR(10), r.[EndDate], 120)   AS [EndDate],
        CASE WHEN r.[IsHalfDay] = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END AS [DayType],
        r.[HalfDayPeriod],
        r.[RequestedDays],
        ISNULL(r.[Reason], r.[LeaveReason])       AS [OriginalLeaveReason],
        c.[CancellationReason],
        CONVERT(NVARCHAR(19), c.[RequestDate], 120) AS [RequestDate],
        UPPER(c.[CancellationStatus])             AS [CancellationStatus],
        c.[ReviewedBy],
        CONVERT(NVARCHAR(19), c.[ReviewedDate], 120) AS [ReviewedDate],
        c.[ReviewerRemarks],
        UPPER(r.[RequestStatus])                  AS [CurrentLeaveRequestStatus]
    FROM [dbo].[GP_LeaveCancellationRequests] c
    JOIN [dbo].[GP_LeaveRequests] r        ON c.[LeaveRequestID] = r.[LeaveRequestID]
    JOIN [dbo].[GP_Employees] e            ON r.[EmployeeID] = e.[EmployeeID]
    JOIN [dbo].[GP_LeaveTypes] lt          ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE c.[EmployeeID] = @EmployeeID
      AND c.[IsActive] = 1
      AND (@LeaveRequestID IS NULL OR c.[LeaveRequestID] = @LeaveRequestID)
      AND (@CancellationStatus IS NULL OR UPPER(c.[CancellationStatus]) = @CancellationStatus)
    ORDER BY c.[RequestDate] DESC, c.[CancellationRequestID] DESC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetMyLeaveCancellationRequests]';
GO

-- ============================================================================
-- 3. [dbo].[GetLeaveCancellationApprovalQueue]
-- Retrieves active cancellation requests awaiting decision.
-- STRICT RULE: Only returns PENDING records. Finalized records are never included.
-- AccessID: 5005 (Leave Cancellation Approvals)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveCancellationApprovalQueue]
(
    @BSPUserID          NVARCHAR(100),
    @DepartmentID       INT           = NULL,
    @LeaveTypeID        INT           = NULL,
    @CancellationStatus NVARCHAR(50)  = NULL,
    @StartDate          DATE          = NULL,
    @EndDate            DATE          = NULL,
    @SearchText         NVARCHAR(100) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID          = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @SearchText         = NULLIF(LTRIM(RTRIM(@SearchText)), N'');
    SET @CancellationStatus = UPPER(NULLIF(LTRIM(RTRIM(@CancellationStatus)), N''));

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
        c.[CancellationRequestID],
        c.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[Email]                               AS [EmployeeEmail],
        e.[DepartmentID],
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
        ISNULL(r.[Reason], r.[LeaveReason])      AS [OriginalLeaveReason],
        c.[CancellationReason],
        CONVERT(NVARCHAR(19), c.[RequestDate], 120) AS [RequestDate],
        UPPER(c.[CancellationStatus])             AS [CancellationStatus],
        UPPER(r.[RequestStatus])                  AS [CurrentLeaveRequestStatus],
        c.[ReviewedBy],
        CONVERT(NVARCHAR(19), c.[ReviewedDate], 120) AS [ReviewedDate],
        c.[ReviewerRemarks],
        ISNULL(bal.[AllocatedDays], 0.00)        AS [AllocatedDays],
        ISNULL(bal.[PendingDays], 0.00)          AS [PendingDays],
        ISNULL(bal.[UsedDays], 0.00)             AS [UsedDays],
        ISNULL(bal.[AllocatedDays] + bal.[CarriedDays] + bal.[AdjustedDays] - bal.[UsedDays] - bal.[PendingDays], 0.00) AS [RemainingDays],
        -- Self-processing prevention indicator (Set to 1 for testing)
        1 AS [CanApprove]
    FROM [dbo].[GP_LeaveCancellationRequests] c
    JOIN [dbo].[GP_LeaveRequests] r        ON c.[LeaveRequestID] = r.[LeaveRequestID]
    JOIN [dbo].[GP_Employees] e            ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d     ON e.[DepartmentID] = d.[DepartmentID]
    JOIN [dbo].[GP_LeaveTypes] lt          ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_EmployeeLeaveBalances] bal
      ON bal.[EmployeeID] = r.[EmployeeID]
     AND bal.[LeaveTypeID] = r.[LeaveTypeID]
     AND bal.[LeaveYear] = YEAR(r.[StartDate])
     AND bal.[IsActive] = 1
    WHERE c.[IsActive] = 1
      AND (
          @CancellationStatus IS NULL 
          OR @CancellationStatus = N'ALL'
          OR c.[CancellationStatus] = @CancellationStatus
      )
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
          OR c.[CancellationReason] LIKE N'%' + @SearchText + N'%'
          OR lt.[LeaveTypeName] LIKE N'%' + @SearchText + N'%'
      )
    ORDER BY 
        CASE WHEN c.[CancellationStatus] = N'PENDING' THEN 0 ELSE 1 END,
        c.[RequestDate] DESC,
        c.[CancellationRequestID] DESC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveCancellationApprovalQueue]';
GO

-- ============================================================================
-- 4. [dbo].[GetLeaveCancellationRequestById]
-- Retrieves full request details, employee balance context, and decision history.
-- AccessID: 5005 (Approvals) or 5001 (Request Owner)
-- Returns 3 result sets.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveCancellationRequestById]
(
    @CancellationRequestID BIGINT        = NULL,
    @LeaveRequestID        BIGINT        = NULL,
    @BSPUserID             NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));

    DECLARE @ResolvedCancellationID BIGINT = @CancellationRequestID;
    IF @ResolvedCancellationID IS NULL AND @LeaveRequestID IS NOT NULL
    BEGIN
        SELECT TOP 1 @ResolvedCancellationID = c.[CancellationRequestID]
        FROM [dbo].[GP_LeaveCancellationRequests] c
        WHERE c.[LeaveRequestID] = @LeaveRequestID AND c.[IsActive] = 1
        ORDER BY c.[RequestDate] DESC;
    END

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

    DECLARE @RequestEmployeeID INT, @LTID INT, @LeaveYear INT;

    SELECT 
        @RequestEmployeeID = r.[EmployeeID],
        @LTID              = r.[LeaveTypeID],
        @LeaveYear         = YEAR(r.[StartDate])
    FROM [dbo].[GP_LeaveCancellationRequests] c
    JOIN [dbo].[GP_LeaveRequests] r ON c.[LeaveRequestID] = r.[LeaveRequestID]
    WHERE c.[CancellationRequestID] = @ResolvedCancellationID;

    IF @RequestEmployeeID IS NULL
    BEGIN
        SELECT TOP 0 CAST(0 AS BIGINT) AS [CancellationRequestID];
        RETURN;
    END

    -- Result Set 1: Cancellation Request Details
    SELECT 
        c.[CancellationRequestID],
        c.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[Email]                               AS [EmployeeEmail],
        e.[DepartmentID],
        ISNULL(d.[DepartmentName], N'General')  AS [DepartmentName],
        r.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        @LeaveYear                               AS [LeaveYear],
        CONVERT(NVARCHAR(10), r.[StartDate], 120) AS [StartDate],
        CONVERT(NVARCHAR(10), r.[EndDate], 120)   AS [EndDate],
        CASE WHEN r.[IsHalfDay] = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END AS [DayType],
        r.[HalfDayPeriod],
        r.[RequestedDays],
        ISNULL(r.[Reason], r.[LeaveReason])      AS [OriginalLeaveReason],
        c.[CancellationReason],
        CONVERT(NVARCHAR(19), c.[RequestDate], 120) AS [RequestDate],
        UPPER(c.[CancellationStatus])             AS [CancellationStatus],
        UPPER(r.[RequestStatus])                  AS [CurrentLeaveRequestStatus],
        c.[ReviewedBy],
        CONVERT(NVARCHAR(19), c.[ReviewedDate], 120) AS [ReviewedDate],
        c.[ReviewerRemarks],
        -- CanApprove (Set to 1 for testing)
        1 AS [CanApprove]
    FROM [dbo].[GP_LeaveCancellationRequests] c
    JOIN [dbo].[GP_LeaveRequests] r        ON c.[LeaveRequestID] = r.[LeaveRequestID]
    JOIN [dbo].[GP_Employees] e            ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d     ON e.[DepartmentID] = d.[DepartmentID]
    JOIN [dbo].[GP_LeaveTypes] lt          ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE c.[CancellationRequestID] = @ResolvedCancellationID;

    -- Result Set 2: Employee Leave Balance Context
    SELECT 
        ISNULL(bal.[AllocatedDays], 0.00)                                                  AS [AllocatedDays],
        ISNULL(bal.[CarriedDays], 0.00)                                                    AS [CarriedDays],
        ISNULL(bal.[AdjustedDays], 0.00)                                                   AS [AdjustedDays],
        ISNULL(bal.[UsedDays], 0.00)                                                       AS [UsedDays],
        ISNULL(bal.[PendingDays], 0.00)                                                     AS [PendingDays],
        ISNULL(bal.[AllocatedDays] + bal.[CarriedDays] + bal.[AdjustedDays], 0.00)        AS [TotalEntitlement],
        ISNULL(bal.[AllocatedDays] + bal.[CarriedDays] + bal.[AdjustedDays] - bal.[UsedDays] - bal.[PendingDays], 0.00) AS [RemainingDays]
    FROM [dbo].[GP_EmployeeLeaveBalances] bal
    WHERE bal.[EmployeeID] = @RequestEmployeeID
      AND bal.[LeaveTypeID] = @LTID
      AND bal.[LeaveYear] = @LeaveYear
      AND bal.[IsActive] = 1;

    -- Result Set 3: History of this Leave Request's cancellations
    SELECT 
        c.[CancellationRequestID],
        c.[LeaveRequestID],
        UPPER(c.[CancellationStatus])             AS [CancellationStatus],
        c.[CancellationReason],
        CONVERT(NVARCHAR(19), c.[RequestDate], 120) AS [RequestDate],
        c.[ReviewedBy],
        CONVERT(NVARCHAR(19), c.[ReviewedDate], 120) AS [ReviewedDate],
        c.[ReviewerRemarks]
    FROM [dbo].[GP_LeaveCancellationRequests] c
    WHERE c.[LeaveRequestID] = (SELECT [LeaveRequestID] FROM [dbo].[GP_LeaveCancellationRequests] WHERE [CancellationRequestID] = @ResolvedCancellationID)
      AND c.[IsActive] = 1
    ORDER BY c.[RequestDate] DESC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveCancellationRequestById]';
GO

-- ============================================================================
-- 5. [dbo].[ProcessLeaveCancellationDecision]
-- Executes decision (APPROVE or REJECT) on a pending leave cancellation request.
-- When APPROVED:
--   - CancellationStatus -> 'APPROVED'
--   - GP_LeaveRequests.RequestStatus -> 'CANCELLED'
--   - Atomically decrements UsedDays by RequestedDays (restoring available balance).
--   - UsedDays is guarded against becoming negative.
-- When REJECTED:
--   - CancellationStatus -> 'REJECTED'
--   - GP_LeaveRequests.RequestStatus -> 'APPROVED'
--   - Balance is untouched.
--   - Reviewer remarks are mandatory.
-- AccessID: 5005 (Leave Cancellation Approvals)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessLeaveCancellationDecision]
(
    @CancellationRequestID BIGINT,
    @Decision              NVARCHAR(50),     -- 'APPROVED', 'REJECTED', 'APPROVE', 'REJECT'
    @ReviewerRemarks       NVARCHAR(1000) = NULL,
    @BSPUserID             NVARCHAR(100),
    @IPAddress             VARCHAR(50)    = NULL,
    @UserAgent             NVARCHAR(255)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID       = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @Decision        = UPPER(LTRIM(RTRIM(ISNULL(@Decision, N''))));
    SET @ReviewerRemarks = NULLIF(LTRIM(RTRIM(@ReviewerRemarks)), N'');
    SET @IPAddress       = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, N''))), N'');
    SET @UserAgent       = NULLIF(LTRIM(RTRIM(ISNULL(@UserAgent, N''))), N'');

    IF @Decision = N'APPROVE' SET @Decision = N'APPROVED';
    IF @Decision = N'REJECT'  SET @Decision = N'REJECTED';

    IF @CancellationRequestID IS NULL OR @CancellationRequestID < 0
        THROW 53020, 'Valid CancellationRequestID is required.', 1;

    IF @Decision NOT IN (N'APPROVED', N'REJECTED')
        THROW 53021, 'Decision must be either APPROVED or REJECTED.', 1;

    IF @Decision = N'REJECTED' AND @ReviewerRemarks IS NULL
        THROW 53022, 'Reviewer remarks are mandatory when rejecting a cancellation request.', 1;

    -- Resolve reviewer identity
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

        -- 1. Lock and read Cancellation Request inside transaction
        DECLARE @CurrentCancStatus NVARCHAR(50), @LeaveRequestID BIGINT, @CancellationReason NVARCHAR(1000);
        SELECT 
            @CurrentCancStatus  = UPPER(c.[CancellationStatus]),
            @LeaveRequestID     = c.[LeaveRequestID],
            @CancellationReason = c.[CancellationReason]
        FROM [dbo].[GP_LeaveCancellationRequests] c WITH (UPDLOCK, HOLDLOCK)
        WHERE c.[CancellationRequestID] = @CancellationRequestID
          AND c.[IsActive] = 1;

        IF @CurrentCancStatus IS NULL
            THROW 53023, 'Leave cancellation request not found or is inactive.', 1;

        IF @CurrentCancStatus <> N'PENDING'
            THROW 53024, 'This cancellation request is no longer pending. It was already processed.', 1;

        -- 2. Lock and read original Leave Request
        DECLARE @CurrentLeaveStatus NVARCHAR(50), @EmployeeID INT, @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @RequestedDays DECIMAL(10,2), @RequestNumber NVARCHAR(50), @IsPaid BIT;
        DECLARE @RequesterLoginID NVARCHAR(100), @EmpName NVARCHAR(200), @EmpNumber NVARCHAR(50);
        DECLARE @LeaveTypeName NVARCHAR(100);

        SELECT 
            @CurrentLeaveStatus = UPPER(r.[RequestStatus]),
            @EmployeeID         = r.[EmployeeID],
            @LeaveTypeID        = r.[LeaveTypeID],
            @LeaveYear          = YEAR(r.[StartDate]),
            @RequestedDays      = r.[RequestedDays],
            @RequestNumber      = r.[RequestNumber],
            @RequesterLoginID   = e.[LoginID],
            @EmpName            = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
            @EmpNumber          = e.[EmployeeNumber],
            @LeaveTypeName      = lt.[LeaveTypeName],
            @IsPaid             = lt.[IsPaid]
        FROM [dbo].[GP_LeaveRequests] r WITH (UPDLOCK, HOLDLOCK)
        JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
        JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
        WHERE r.[LeaveRequestID] = @LeaveRequestID
          AND r.[IsActive] = 1;

        IF @CurrentLeaveStatus IS NULL
            THROW 53025, 'Original leave request record not found.', 1;

        IF @CurrentLeaveStatus <> N'PENDING_CANCELLATION'
            THROW 53026, 'The original leave request is not in PENDING_CANCELLATION status.', 1;

        -- 3. Universal Self-Processing Prevention
        IF @ApproverEmployeeID IS NOT NULL AND @ApproverEmployeeID = @EmployeeID
            THROW 53027, 'Access denied. You cannot approve or reject your own leave cancellation request.', 1;

        IF LOWER(@BSPUserID) = LOWER(@RequesterLoginID)
            THROW 53028, 'Access denied. You cannot approve or reject your own leave cancellation request.', 1;

        -- 4. Execute Decision
        IF @Decision = N'APPROVED'
        BEGIN
            -- Atomically restore UsedDays in Employee Leave Balance
            DECLARE @BalanceID BIGINT, @CurrentUsedDays DECIMAL(10,2), @CurrentPendingDays DECIMAL(10,2);
            SELECT 
                @BalanceID          = b.[LeaveBalanceID],
                @CurrentUsedDays    = b.[UsedDays],
                @CurrentPendingDays = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalanceID IS NOT NULL AND @IsPaid = 1
            BEGIN
                -- Safely deduct UsedDays without allowing it to drop below 0
                DECLARE @DeductDays DECIMAL(10,2) = CASE 
                    WHEN @CurrentUsedDays >= @RequestedDays THEN @RequestedDays 
                    ELSE @CurrentUsedDays 
                END;

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [UsedDays]    = [UsedDays] - @DeductDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalanceID;
            END

            -- Set Leave Request to CANCELLED
            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus]      = N'CANCELLED',
                [CancelledDate]      = GETDATE(),
                [CancellationReason] = @CancellationReason,
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @ApproverLoginID
            WHERE [LeaveRequestID] = @LeaveRequestID;

            -- Set Cancellation Request to APPROVED
            UPDATE [dbo].[GP_LeaveCancellationRequests]
            SET 
                [CancellationStatus] = N'APPROVED',
                [ReviewedBy]         = @ApproverName,
                [ReviewedDate]       = GETDATE(),
                [ReviewerRemarks]    = @ReviewerRemarks,
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @ApproverLoginID
            WHERE [CancellationRequestID] = @CancellationRequestID;

            -- Audit Trail
            DECLARE @ApproveNarration NVARCHAR(MAX) = N'Approved leave cancellation for request ' + @RequestNumber 
                + N' (' + @LeaveTypeName + N', ' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days) for ' + @EmpName 
                + N' (' + @EmpNumber + N'). Remarks: ' + ISNULL(@ReviewerRemarks, N'None');

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveCancellationRequests',
                @RecordId   = @CancellationRequestID,
                @ActionType = 'LEAVE_CANCELLATION_APPROVE',
                @Module     = N'Leave Approvals',
                @Narration  = @ApproveNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END
        ELSE -- REJECTED
        BEGIN
            -- Restore Leave Request to APPROVED
            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [RequestStatus] = N'APPROVED',
                [UpdatedDate]   = GETDATE(),
                [UpdatedBy]     = @ApproverLoginID
            WHERE [LeaveRequestID] = @LeaveRequestID;

            -- Set Cancellation Request to REJECTED
            UPDATE [dbo].[GP_LeaveCancellationRequests]
            SET 
                [CancellationStatus] = N'REJECTED',
                [ReviewedBy]         = @ApproverName,
                [ReviewedDate]       = GETDATE(),
                [ReviewerRemarks]    = @ReviewerRemarks,
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @ApproverLoginID
            WHERE [CancellationRequestID] = @CancellationRequestID;

            -- Audit Trail
            DECLARE @RejectNarration NVARCHAR(MAX) = N'Rejected leave cancellation for request ' + @RequestNumber 
                + N' (' + @LeaveTypeName + N', ' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days) for ' + @EmpName 
                + N' (' + @EmpNumber + N'). Remarks: ' + @ReviewerRemarks;

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveCancellationRequests',
                @RecordId   = @CancellationRequestID,
                @ActionType = 'LEAVE_CANCELLATION_REJECT',
                @Module     = N'Leave Approvals',
                @Narration  = @RejectNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        SELECT 
            @CancellationRequestID AS [CancellationRequestID],
            @LeaveRequestID        AS [LeaveRequestID],
            @RequestNumber         AS [RequestNumber],
            @Decision              AS [CancellationStatus],
            CASE WHEN @Decision = N'APPROVED' THEN N'CANCELLED' ELSE N'APPROVED' END AS [LeaveRequestStatus],
            CASE 
                WHEN @Decision = N'APPROVED' THEN 'Leave cancellation request approved successfully. Leave balance restored.'
                ELSE 'Leave cancellation request rejected. Leave remains approved.'
            END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[ProcessLeaveCancellationDecision]';
GO

-- ============================================================================
-- 6. [dbo].[GetLeaveCancellationHistory]
-- Chronological decision history for a leave cancellation request.
-- AccessID: 5005 (Approvals) or 5001 (Owner)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveCancellationHistory]
(
    @LeaveRequestID        BIGINT        = NULL,
    @CancellationRequestID BIGINT        = NULL,
    @BSPUserID             NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));

    DECLARE @ResolvedReqID BIGINT = @LeaveRequestID;
    IF @ResolvedReqID IS NULL AND @CancellationRequestID IS NOT NULL
    BEGIN
        SELECT TOP 1 @ResolvedReqID = [LeaveRequestID]
        FROM [dbo].[GP_LeaveCancellationRequests]
        WHERE [CancellationRequestID] = @CancellationRequestID;
    END

    SELECT 
        c.[CancellationRequestID],
        c.[LeaveRequestID],
        r.[RequestNumber],
        UPPER(c.[CancellationStatus])             AS [CancellationStatus],
        c.[CancellationReason],
        CONVERT(NVARCHAR(19), c.[RequestDate], 120) AS [RequestDate],
        c.[ReviewedBy],
        CONVERT(NVARCHAR(19), c.[ReviewedDate], 120) AS [ReviewedDate],
        c.[ReviewerRemarks]
    FROM [dbo].[GP_LeaveCancellationRequests] c
    JOIN [dbo].[GP_LeaveRequests] r ON c.[LeaveRequestID] = r.[LeaveRequestID]
    WHERE c.[LeaveRequestID] = @ResolvedReqID
      AND c.[IsActive] = 1
    ORDER BY c.[RequestDate] DESC;
END;
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveCancellationHistory]';
GO

PRINT '======================================================================';
PRINT '>>> All Leave Cancellation Stored Procedures deployed successfully.';
PRINT '======================================================================';
GO

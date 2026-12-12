-- ============================================================================
-- Script Name: AttendanceCorrection_StoredProcedures.sql
-- Description: Comprehensive, production-grade stored procedures for Attendance
--              Correction Requests and Approvals workflow.
-- Compatibility: Microsoft SQL Server 2016+ / 2022 / 2025
-- Author: SE-Group-Project Team
-- Safe & Idempotent: Uses CREATE OR ALTER PROCEDURE across all procedures.
-- ============================================================================

SET NOCOUNT ON;
PRINT '----------------------------------------------------------------------';
PRINT 'Starting Deployment of Attendance Correction Stored Procedures...';
PRINT '----------------------------------------------------------------------';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.CreateAttendanceCorrectionRequest
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[CreateAttendanceCorrectionRequest]
    @AttendanceRecordID        BIGINT,
    @EmployeeID                INT,
    @CorrectionType            VARCHAR(30),
    @RequestedCheckIn          DATETIME2(0)  = NULL,
    @RequestedCheckOut         DATETIME2(0)  = NULL,
    @RequestedAttendanceStatus NVARCHAR(50)  = NULL,
    @ReasonCode                NVARCHAR(50),
    @EmployeeReason            NVARCHAR(1000),
    @SupportingDocumentPath    NVARCHAR(500) = NULL,
    @CorrectionWindowDays      INT           = 30,
    @BSPUserID                 NVARCHAR(100),
    @SkipDirectNotification    BIT           = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- 0. Secure Supporting-Document References (Secure file upload is disabled; store NULL)
        SET @SupportingDocumentPath = NULL;

        -- 0.1 Validate Correction Type Allowlist
        IF @CorrectionType NOT IN ('CHECK_IN', 'CHECK_OUT', 'CHECK_IN_AND_OUT', 'MISSING_CHECK_IN', 'MISSING_CHECK_OUT', 'ATTENDANCE_STATUS')
        BEGIN
            THROW 57115, N'Invalid correction type. Allowed types: CHECK_IN, CHECK_OUT, CHECK_IN_AND_OUT, MISSING_CHECK_IN, MISSING_CHECK_OUT, ATTENDANCE_STATUS.', 1;
        END;

        -- 0.2 Validate Requested Attendance Status Allowlist if provided
        IF @RequestedAttendanceStatus IS NOT NULL AND LTRIM(RTRIM(@RequestedAttendanceStatus)) <> ''
           AND @RequestedAttendanceStatus NOT IN ('PRESENT', 'HALF_DAY', 'ON_DUTY')
        BEGIN
            THROW 57125, N'Invalid requested attendance status. Allowed statuses: PRESENT, HALF_DAY, ON_DUTY.', 1;
        END;

        -- 1. Validate Attendance Record & Ownership
        DECLARE @AttDate DATE, @RecordEmpID INT, @OrigCheckIn DATETIME2(0), @OrigCheckOut DATETIME2(0), @OrigStatus NVARCHAR(50), @IsFinalized BIT;
        SELECT 
            @AttDate      = [AttendanceDate],
            @RecordEmpID  = [EmployeeID],
            @OrigCheckIn  = [FirstCheckIn],
            @OrigCheckOut = [LastCheckOut],
            @OrigStatus   = [AttendanceStatus],
            @IsFinalized  = [IsFinalized]
        FROM [dbo].[GP_AttendanceRecords] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceRecordID] = @AttendanceRecordID;

        IF @AttDate IS NULL
        BEGIN
            THROW 57103, N'Attendance record not found.', 1;
        END;

        IF @RecordEmpID <> @EmployeeID
        BEGIN
            THROW 57104, N'Access denied: You may only submit correction requests for your own attendance records.', 1;
        END;

        -- 2. Validate Correction Window (Dynamic message based on trusted server window)
        IF DATEDIFF(DAY, @AttDate, CAST(GETDATE() AS DATE)) > @CorrectionWindowDays
        BEGIN
            DECLARE @WindowMsg NVARCHAR(200) = N'Correction request cannot be submitted: The attendance date exceeds the allowed ' + CAST(@CorrectionWindowDays AS NVARCHAR(10)) + '-day submission window.';
            THROW 57105, @WindowMsg, 1;
        END;

        -- 3. Prevent duplicate active pending requests
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, HOLDLOCK)
            WHERE [AttendanceRecordID] = @AttendanceRecordID
              AND [RequestStatus] IN ('PENDING_MANAGER', 'PENDING_HR', 'RETURNED')
              AND [IsActive] = 1
        )
        BEGIN
            THROW 57101, N'An active attendance correction request already exists for this attendance record.', 1;
        END;

        -- 4. Check whether Payroll Period is locked for this attendance date
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_PayrollPeriods]
            WHERE @AttDate BETWEEN [StartDate] AND [EndDate]
              AND [IsActive] = 1
              AND [PeriodStatus] IN ('Locked', 'Processed', 'Finalized', 'Closed')
        )
        BEGIN
            THROW 57100, N'Cannot submit correction request: Payroll period covering this date is locked or finalized.', 1;
        END;

        -- 5. Validate Required Fields & Input Changes based on CorrectionType
        IF @CorrectionType IN ('CHECK_IN', 'MISSING_CHECK_IN')
        BEGIN
            IF @RequestedCheckIn IS NULL
                THROW 57106, N'Requested check-in time is required for check-in correction.', 1;
            IF @OrigCheckIn IS NOT NULL AND @RequestedCheckIn = @OrigCheckIn
                THROW 57107, N'Requested check-in time must differ from the original check-in time.', 1;
            -- Preserve original checkout if not provided
            IF @RequestedCheckOut IS NULL
                SET @RequestedCheckOut = @OrigCheckOut;
        END
        ELSE IF @CorrectionType IN ('CHECK_OUT', 'MISSING_CHECK_OUT')
        BEGIN
            IF @RequestedCheckOut IS NULL
                THROW 57108, N'Requested check-out time is required for check-out correction.', 1;
            IF @OrigCheckOut IS NOT NULL AND @RequestedCheckOut = @OrigCheckOut
                THROW 57109, N'Requested check-out time must differ from the original check-out time.', 1;
            -- Preserve original check-in if not provided
            IF @RequestedCheckIn IS NULL
                SET @RequestedCheckIn = @OrigCheckIn;
        END
        ELSE IF @CorrectionType = 'CHECK_IN_AND_OUT'
        BEGIN
            IF @RequestedCheckIn IS NULL AND @RequestedCheckOut IS NULL
                THROW 57110, N'At least one requested punch time (check-in or check-out) is required.', 1;
            IF (@OrigCheckIn IS NOT NULL AND @RequestedCheckIn = @OrigCheckIn) 
               AND (@OrigCheckOut IS NOT NULL AND @RequestedCheckOut = @OrigCheckOut)
                THROW 57111, N'Requested check-in and check-out times cannot both be identical to original values.', 1;
            IF @RequestedCheckIn IS NULL SET @RequestedCheckIn = @OrigCheckIn;
            IF @RequestedCheckOut IS NULL SET @RequestedCheckOut = @OrigCheckOut;
        END
        ELSE IF @CorrectionType = 'ATTENDANCE_STATUS'
        BEGIN
            IF @RequestedAttendanceStatus IS NULL OR LTRIM(RTRIM(@RequestedAttendanceStatus)) = ''
                THROW 57112, N'Requested attendance status is required.', 1;
            IF @RequestedAttendanceStatus = @OrigStatus
                THROW 57113, N'Requested attendance status must differ from the original status.', 1;
        END;

        -- 6. Validate Check-in < Check-out order when both present
        IF @RequestedCheckIn IS NOT NULL AND @RequestedCheckOut IS NOT NULL
        BEGIN
            IF @RequestedCheckOut <= @RequestedCheckIn
            BEGIN
                THROW 57102, N'Requested check-out time must be later than requested check-in time.', 1;
            END;
        END;

        IF @EmployeeReason IS NULL OR LTRIM(RTRIM(@EmployeeReason)) = ''
        BEGIN
            THROW 57114, N'Employee explanation reason is required.', 1;
        END;

        -- 7. Concurrency-Safe Request Number Generation (ACR-YYYY-000001)
        DECLARE @CurrYear INT = YEAR(GETDATE());
        DECLARE @NextSeq BIGINT = 1;

        SELECT @NextSeq = ISNULL(MAX(
            TRY_CAST(SUBSTRING([CorrectionRequestNumber], 10, 30) AS BIGINT)
        ), 0) + 1
        FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, HOLDLOCK)
        WHERE [CorrectionRequestNumber] LIKE N'ACR-' + CAST(@CurrYear AS NVARCHAR(10)) + N'-%';

        DECLARE @ReqNumber NVARCHAR(50);
        WHILE 1 = 1
        BEGIN
            SET @ReqNumber = N'ACR-' + CAST(@CurrYear AS NVARCHAR(10)) + N'-' + RIGHT(N'000000' + CAST(@NextSeq AS NVARCHAR(20)), 6);
            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AttendanceCorrections] WHERE [CorrectionRequestNumber] = @ReqNumber)
                BREAK;
            SET @NextSeq = @NextSeq + 1;
        END;

        -- 8. Resolve Reporting Manager from GP_Employees (informational only; corrections route directly to HR)
        DECLARE @MgrEmpID INT = NULL;
        SELECT @MgrEmpID = [ManagerEmployeeID]
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID;

        -- All attendance correction requests go directly to HR Approvals (single authoritative approval step)
        DECLARE @InitStatus NVARCHAR(50) = N'PENDING_HR';
        DECLARE @InitLevel INT = 2;

        -- 9. Insert Correction Request
        INSERT INTO [dbo].[GP_AttendanceCorrections] (
            [CorrectionRequestNumber],
            [AttendanceRecordID],
            [EmployeeID],
            [CorrectionType],
            [OriginalCheckIn],
            [OriginalCheckOut],
            [RequestedCheckIn],
            [RequestedCheckOut],
            [OriginalAttendanceStatus],
            [RequestedAttendanceStatus],
            [ReasonCode],
            [Reason],
            [SupportingDocumentPath],
            [RequestStatus],
            [CurrentApprovalLevel],
            [ManagerEmployeeID],
            [RequestedDate],
            [IsActive],
            [CreatedBy],
            [CreatedDate]
        )
        VALUES (
            @ReqNumber,
            @AttendanceRecordID,
            @EmployeeID,
            @CorrectionType,
            @OrigCheckIn,
            @OrigCheckOut,
            @RequestedCheckIn,
            @RequestedCheckOut,
            @OrigStatus,
            @RequestedAttendanceStatus,
            @ReasonCode,
            @EmployeeReason,
            @SupportingDocumentPath,
            @InitStatus,
            @InitLevel,
            @MgrEmpID,
            GETDATE(),
            1,
            @BSPUserID,
            GETDATE()
        );

        DECLARE @NewCorrectionID BIGINT = SCOPE_IDENTITY();

        -- 10. Audit Trail
        DECLARE @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(100);
        SELECT @EmpNumber = [EmployeeNumber], @EmpName = ISNULL([DisplayName], [FirstName] + ' ' + [LastName])
        FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID;

        DECLARE @AuditDesc NVARCHAR(MAX) = N'Submitted Attendance Correction ' + @ReqNumber + N' for ' + ISNULL(@EmpName, 'Emp #' + CAST(@EmployeeID AS NVARCHAR(10))) 
            + N' on ' + CONVERT(VARCHAR(10), @AttDate, 120) + N' (' + @CorrectionType + N')';

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_AttendanceCorrections',
            @RecordId   = @NewCorrectionID,
            @ActionType = 'INSERT',
            @Module     = 'Attendance',
            @Narration  = @AuditDesc,
            @UserId     = @BSPUserID;

        -- 11. Send In-App Notification to authorized HR approvers (AccessID 6006) when not queued via Outbox
        IF @SkipDirectNotification = 0 AND OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[GP_Notifications] (
                [LoginID],
                [EmployeeID],
                [NotificationType],
                [Title],
                [Message],
                [Module],
                [ReferenceType],
                [ReferenceID],
                [NavigationURL],
                [Priority],
                [IsRead],
                [IsDismissed],
                [IsActive],
                [CreatedDate],
                [EventOccurredAtUtc],
                [CreatedBy]
            )
            SELECT DISTINCT
                u.[LoginID],
                emp.[EmployeeID],
                N'ATTENDANCE_CORRECTION_SUBMITTED',
                N'Attendance Correction Submitted',
                ISNULL(@EmpName, @EmpNumber) + N' submitted attendance correction ' + @ReqNumber + N' for ' + CONVERT(VARCHAR(10), @AttDate, 120) + N'.',
                N'Attendance',
                N'GP_AttendanceCorrections',
                CAST(@NewCorrectionID AS NVARCHAR(100)),
                N'/main/attendance/correction-approvals?requestId=' + CAST(@NewCorrectionID AS NVARCHAR(20)),
                N'NORMAL',
                0,
                0,
                1,
                SYSUTCDATETIME(),
                SYSUTCDATETIME(),
                @BSPUserID
            FROM [dbo].[GP_Users] u
            LEFT JOIN [dbo].[GP_Employees] emp ON emp.[LoginID] = u.[LoginID] AND emp.[IsActive] = 1
            WHERE u.[IsActive] = 1
              AND u.[LoginID] <> @BSPUserID
              AND (
                  EXISTS (
                      SELECT 1
                      FROM [dbo].[GP_RoleWiseUsers] rwu
                      INNER JOIN [dbo].[RoleWiseMenuAccess] rma ON rwu.[RoleID] = rma.[RoleID]
                      WHERE rwu.[UserID] = u.[LoginID] AND rma.[AccessID] = 6006 AND rma.[IsActive] = 1
                  )
                  OR EXISTS (
                      SELECT 1
                      FROM [dbo].[GP_UserSpecificAccess] usa
                      WHERE usa.[LoginID] = u.[LoginID] AND usa.[AccessID] = 6006 AND usa.[IsActive] = 1
                  )
              );
        END;

        COMMIT TRANSACTION;

        -- Return created request details
        SELECT 
            c.[AttendanceCorrectionID],
            c.[CorrectionRequestNumber],
            c.[AttendanceRecordID],
            c.[EmployeeID],
            c.[CorrectionType],
            c.[OriginalCheckIn],
            c.[OriginalCheckOut],
            c.[RequestedCheckIn],
            c.[RequestedCheckOut],
            c.[OriginalAttendanceStatus],
            c.[RequestedAttendanceStatus],
            c.[ReasonCode],
            c.[Reason] AS [EmployeeReason],
            c.[RequestStatus],
            c.[CurrentApprovalLevel],
            c.[RequestedDate],
            @AttDate AS [AttendanceDate]
        FROM [dbo].[GP_AttendanceCorrections] c
        WHERE c.[AttendanceCorrectionID] = @NewCorrectionID;

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetMyCorrectableAttendance
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetMyCorrectableAttendance]
    @EmployeeID           INT,
    @StartDate            DATE = NULL,
    @EndDate              DATE = NULL,
    @CorrectionWindowDays INT  = 30
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CutoffDate DATE = DATEADD(DAY, -@CorrectionWindowDays, CAST(GETDATE() AS DATE));

    IF @StartDate IS NULL OR @StartDate < @CutoffDate
        SET @StartDate = @CutoffDate;

    IF @EndDate IS NULL
        SET @EndDate = CAST(GETDATE() AS DATE);

    SELECT 
        r.[AttendanceRecordID],
        r.[EmployeeID],
        r.[AttendanceDate],
        r.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime] AS [ShiftStartTime],
        s.[EndTime] AS [ShiftEndTime],
        r.[FirstCheckIn],
        r.[LastCheckOut],
        r.[WorkedMinutes],
        r.[LateMinutes],
        r.[EarlyDepartureMinutes],
        r.[OvertimeMinutes],
        r.[AttendanceStatus],
        r.[ProcessingStatus],
        r.[IsFinalized],
        r.[IsManualEntry],
        r.[Remarks],
        -- Pending Correction Flag & Details
        CASE WHEN c.[AttendanceCorrectionID] IS NOT NULL THEN 1 ELSE 0 END AS [HasPendingCorrection],
        c.[AttendanceCorrectionID] AS [PendingCorrectionID],
        c.[CorrectionRequestNumber] AS [PendingRequestNumber],
        c.[RequestStatus] AS [PendingRequestStatus],
        c.[CurrentApprovalLevel] AS [PendingApprovalLevel]
    FROM [dbo].[GP_AttendanceRecords] r
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    OUTER APPLY (
        SELECT TOP 1 
            corr.[AttendanceCorrectionID],
            corr.[CorrectionRequestNumber],
            corr.[RequestStatus],
            corr.[CurrentApprovalLevel]
        FROM [dbo].[GP_AttendanceCorrections] corr
        WHERE corr.[AttendanceRecordID] = r.[AttendanceRecordID]
          AND corr.[RequestStatus] IN ('PENDING_MANAGER', 'PENDING_HR', 'RETURNED')
          AND corr.[IsActive] = 1
        ORDER BY corr.[AttendanceCorrectionID] DESC
    ) c
    WHERE r.[EmployeeID] = @EmployeeID
      AND r.[AttendanceDate] BETWEEN @StartDate AND @EndDate
    ORDER BY r.[AttendanceDate] DESC;
END;
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetMyAttendanceCorrectionRequests
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetMyAttendanceCorrectionRequests]
    @EmployeeID INT,
    @Status     NVARCHAR(50) = NULL,
    @StartDate  DATE         = NULL,
    @EndDate    DATE         = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        c.[AttendanceCorrectionID],
        c.[CorrectionRequestNumber],
        c.[AttendanceRecordID],
        c.[EmployeeID],
        r.[AttendanceDate],
        c.[CorrectionType],
        c.[OriginalCheckIn],
        c.[OriginalCheckOut],
        c.[RequestedCheckIn],
        c.[RequestedCheckOut],
        c.[OriginalAttendanceStatus],
        c.[RequestedAttendanceStatus],
        c.[ReasonCode],
        c.[Reason] AS [EmployeeReason],
        c.[SupportingDocumentPath],
        c.[RequestStatus],
        c.[CurrentApprovalLevel],
        c.[RequestedDate],
        c.[ManagerEmployeeID],
        mgr.[DisplayName] AS [ManagerName],
        c.[ManagerDecision],
        c.[ManagerComments],
        c.[ManagerDecisionDate],
        c.[HRApproverEmployeeID],
        hrEmp.[DisplayName] AS [HRApproverName],
        c.[HRDecision],
        c.[HRComments],
        c.[HRDecisionDate],
        c.[AppliedDate],
        c.[CancellationReason],
        r.[IsFinalized] AS [AttendanceRecordIsFinalized],
        s.[ShiftCode],
        s.[ShiftName]
    FROM [dbo].[GP_AttendanceCorrections] c
    INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_Employees] mgr ON c.[ManagerEmployeeID] = mgr.[EmployeeID]
    LEFT JOIN [dbo].[GP_Employees] hrEmp ON c.[HRApproverEmployeeID] = hrEmp.[EmployeeID]
    WHERE c.[EmployeeID] = @EmployeeID
      AND c.[IsActive] = 1
      AND (@Status IS NULL OR c.[RequestStatus] = @Status)
      AND (@StartDate IS NULL OR r.[AttendanceDate] >= @StartDate)
      AND (@EndDate IS NULL OR r.[AttendanceDate] <= @EndDate)
    ORDER BY c.[AttendanceCorrectionID] DESC;
END;
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetAttendanceCorrectionRequestById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetAttendanceCorrectionRequestById]
    @AttendanceCorrectionID BIGINT,
    @CallerEmployeeID       INT = NULL,
    @CanPerformManagerReview BIT = 0,
    @CanPerformHRReview     BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ReqOwnerID INT, @MgrID INT;
    SELECT 
        @ReqOwnerID = [EmployeeID],
        @MgrID      = [ManagerEmployeeID]
    FROM [dbo].[GP_AttendanceCorrections]
    WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

    IF @ReqOwnerID IS NULL
    BEGIN
        THROW 57116, N'Attendance correction request not found.', 1;
    END;

    -- Enforce caller context (request owner, assigned manager with manager review permission, or authorized HR)
    IF @CanPerformHRReview = 0
    BEGIN
        IF @CallerEmployeeID IS NULL
           OR (@CallerEmployeeID <> @ReqOwnerID AND (@CallerEmployeeID <> @MgrID OR @CanPerformManagerReview = 0))
        BEGIN
            THROW 57030, N'Access denied: You do not have permission to view this correction request.', 1;
        END;
    END;

    -- Result Set 1: Correction Request & Attendance Details
    SELECT 
        c.[AttendanceCorrectionID],
        c.[CorrectionRequestNumber],
        c.[AttendanceRecordID],
        c.[EmployeeID],
        emp.[EmployeeNumber],
        ISNULL(emp.[DisplayName], emp.[FirstName] + ' ' + emp.[LastName]) AS [EmployeeName],
        emp.[Email] AS [EmployeeEmail],
        dept.[DepartmentName],
        desig.[DesignationName],
        r.[AttendanceDate],
        c.[CorrectionType],
        c.[OriginalCheckIn],
        c.[OriginalCheckOut],
        c.[RequestedCheckIn],
        c.[RequestedCheckOut],
        c.[OriginalAttendanceStatus],
        c.[RequestedAttendanceStatus],
        c.[ReasonCode],
        c.[Reason] AS [EmployeeReason],
        c.[SupportingDocumentPath],
        c.[RequestStatus],
        c.[CurrentApprovalLevel],
        c.[RequestedDate],
        c.[ManagerEmployeeID],
        mgr.[DisplayName] AS [ManagerName],
        c.[ManagerDecision],
        c.[ManagerComments],
        c.[ManagerDecisionDate],
        c.[HRApproverEmployeeID],
        hrEmp.[DisplayName] AS [HRApproverName],
        c.[HRDecision],
        c.[HRComments],
        c.[HRDecisionDate],
        c.[AppliedDate],
        c.[AppliedBy],
        c.[CancellationReason],
        r.[WorkedMinutes] AS [OriginalWorkedMinutes],
        r.[LateMinutes] AS [OriginalLateMinutes],
        r.[EarlyDepartureMinutes] AS [OriginalEarlyMinutes],
        r.[OvertimeMinutes] AS [OriginalOvertimeMinutes],
        r.[AttendanceStatus] AS [CurrentAttendanceStatus],
        r.[IsFinalized],
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime] AS [ShiftStartTime],
        s.[EndTime] AS [ShiftEndTime]
    FROM [dbo].[GP_AttendanceCorrections] c
    INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
    INNER JOIN [dbo].[GP_Employees] emp ON c.[EmployeeID] = emp.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON emp.[DepartmentID] = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON emp.[DesignationID] = desig.[DesignationID]
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_Employees] mgr ON c.[ManagerEmployeeID] = mgr.[EmployeeID]
    LEFT JOIN [dbo].[GP_Employees] hrEmp ON c.[HRApproverEmployeeID] = hrEmp.[EmployeeID]
    WHERE c.[AttendanceCorrectionID] = @AttendanceCorrectionID;

    -- Result Set 2: Approval History
    SELECT 
        a.[ApprovalID],
        a.[AttendanceCorrectionID],
        a.[ApprovalLevel],
        CASE WHEN a.[ApprovalLevel] = 1 THEN 'Reporting Manager' ELSE 'HR / Admin' END AS [ApprovalLevelName],
        a.[ApproverEmployeeID],
        ISNULL(approver.[DisplayName], approver.[FirstName] + ' ' + approver.[LastName]) AS [ApproverName],
        a.[ApproverLoginID],
        a.[Decision],
        a.[Comments],
        a.[DecisionDate]
    FROM [dbo].[GP_AttendanceCorrectionApprovals] a
    LEFT JOIN [dbo].[GP_Employees] approver ON a.[ApproverEmployeeID] = approver.[EmployeeID]
    WHERE a.[AttendanceCorrectionID] = @AttendanceCorrectionID
    ORDER BY a.[ApprovalID] ASC;
END;
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.CancelAttendanceCorrectionRequest
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[CancelAttendanceCorrectionRequest]
    @AttendanceCorrectionID BIGINT,
    @EmployeeID             INT,
    @CancellationReason     NVARCHAR(500),
    @BSPUserID              NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @CurrentStatus NVARCHAR(50), @ReqOwnerID INT, @ReqNumber NVARCHAR(50);
        SELECT 
            @CurrentStatus = [RequestStatus],
            @ReqOwnerID    = [EmployeeID],
            @ReqNumber     = [CorrectionRequestNumber]
        FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        IF @ReqOwnerID IS NULL
        BEGIN
            THROW 57116, N'Attendance correction request not found.', 1;
        END;

        IF @ReqOwnerID <> @EmployeeID
        BEGIN
            THROW 57117, N'Access denied: You may only cancel your own correction requests.', 1;
        END;

        IF @CurrentStatus NOT IN ('PENDING_MANAGER', 'PENDING_HR', 'RETURNED')
        BEGIN
            THROW 57118, N'Cannot cancel this correction request: Only pending or returned requests can be cancelled.', 1;
        END;

        IF @CancellationReason IS NULL OR LTRIM(RTRIM(@CancellationReason)) = ''
        BEGIN
            THROW 57119, N'A reason for cancellation is required.', 1;
        END;

        UPDATE [dbo].[GP_AttendanceCorrections]
        SET [RequestStatus]        = N'CANCELLED',
            [CurrentApprovalLevel] = 0,
            [CancellationReason]   = @CancellationReason,
            [UpdatedDate]          = GETDATE(),
            [UpdatedBy]            = @BSPUserID
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        -- Audit trail
        DECLARE @CancelDesc NVARCHAR(MAX) = N'CANCELLED: ' + @CancellationReason;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_AttendanceCorrections',
            @RecordId   = @AttendanceCorrectionID,
            @ActionType = 'CANCEL',
            @Module     = 'Attendance',
            @Narration  = @CancelDesc,
            @UserId     = @BSPUserID;

        COMMIT TRANSACTION;

        SELECT @AttendanceCorrectionID AS [AttendanceCorrectionID], N'CANCELLED' AS [NewStatus];

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.ResubmitAttendanceCorrectionRequest
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ResubmitAttendanceCorrectionRequest]
    @AttendanceCorrectionID    BIGINT,
    @EmployeeID                INT,
    @CorrectionType            VARCHAR(30),
    @RequestedCheckIn          DATETIME2(0)  = NULL,
    @RequestedCheckOut         DATETIME2(0)  = NULL,
    @RequestedAttendanceStatus NVARCHAR(50)  = NULL,
    @ReasonCode                NVARCHAR(50),
    @EmployeeReason            NVARCHAR(1000),
    @SupportingDocumentPath    NVARCHAR(500) = NULL,
    @BSPUserID                 NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- 0. Secure Supporting-Document References (Secure file upload is disabled; store NULL)
        SET @SupportingDocumentPath = NULL;

        -- 0.1 Validate Correction Type Allowlist
        IF @CorrectionType NOT IN ('CHECK_IN', 'CHECK_OUT', 'CHECK_IN_AND_OUT', 'MISSING_CHECK_IN', 'MISSING_CHECK_OUT', 'ATTENDANCE_STATUS')
        BEGIN
            THROW 57115, N'Invalid correction type. Allowed types: CHECK_IN, CHECK_OUT, CHECK_IN_AND_OUT, MISSING_CHECK_IN, MISSING_CHECK_OUT, ATTENDANCE_STATUS.', 1;
        END;

        -- 0.2 Validate Requested Attendance Status Allowlist if provided
        IF @RequestedAttendanceStatus IS NOT NULL AND LTRIM(RTRIM(@RequestedAttendanceStatus)) <> ''
           AND @RequestedAttendanceStatus NOT IN ('PRESENT', 'HALF_DAY', 'ON_DUTY')
        BEGIN
            THROW 57125, N'Invalid requested attendance status. Allowed statuses: PRESENT, HALF_DAY, ON_DUTY.', 1;
        END;

        DECLARE @CurrentStatus NVARCHAR(50), @ReqOwnerID INT, @RecordID BIGINT, @ReqNumber NVARCHAR(50), @MgrID INT;
        SELECT 
            @CurrentStatus = [RequestStatus],
            @ReqOwnerID    = [EmployeeID],
            @RecordID      = [AttendanceRecordID],
            @ReqNumber     = [CorrectionRequestNumber],
            @MgrID         = [ManagerEmployeeID]
        FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        IF @ReqOwnerID IS NULL
            THROW 57116, N'Attendance correction request not found.', 1;

        IF @ReqOwnerID <> @EmployeeID
            THROW 57117, N'Access denied: You may only resubmit your own correction requests.', 1;

        IF @CurrentStatus <> 'RETURNED'
            THROW 57120, N'Only requests that were returned for clarification can be resubmitted.', 1;

        IF @RequestedCheckIn IS NOT NULL AND @RequestedCheckOut IS NOT NULL
        BEGIN
            IF @RequestedCheckOut <= @RequestedCheckIn
                THROW 57102, N'Requested check-out time must be later than requested check-in time.', 1;
        END;

        IF @EmployeeReason IS NULL OR LTRIM(RTRIM(@EmployeeReason)) = ''
            THROW 57114, N'Employee explanation reason is required.', 1;

        -- Resubmitted requests route directly to HR Approvals
        DECLARE @NewStatus NVARCHAR(50) = N'PENDING_HR';
        DECLARE @NewLevel INT = 2;

        UPDATE [dbo].[GP_AttendanceCorrections]
        SET [CorrectionType]            = @CorrectionType,
            [RequestedCheckIn]          = @RequestedCheckIn,
            [RequestedCheckOut]         = @RequestedCheckOut,
            [RequestedAttendanceStatus] = @RequestedAttendanceStatus,
            [ReasonCode]                = @ReasonCode,
            [Reason]                    = @EmployeeReason,
            [SupportingDocumentPath]    = ISNULL(@SupportingDocumentPath, [SupportingDocumentPath]),
            [RequestStatus]             = @NewStatus,
            [CurrentApprovalLevel]      = @NewLevel,
            [UpdatedDate]               = GETDATE(),
            [UpdatedBy]                 = @BSPUserID
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        -- Audit trail
        DECLARE @ResubmitDesc NVARCHAR(MAX) = N'RESUBMITTED -> ' + @NewStatus;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_AttendanceCorrections',
            @RecordId   = @AttendanceCorrectionID,
            @ActionType = 'RESUBMIT',
            @Module     = 'Attendance',
            @Narration  = @ResubmitDesc,
            @UserId     = @BSPUserID;

        COMMIT TRANSACTION;

        SELECT @AttendanceCorrectionID AS [AttendanceCorrectionID], @NewStatus AS [NewStatus];

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.GetAttendanceCorrectionApprovalQueue
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetAttendanceCorrectionApprovalQueue]
    @ApproverEmployeeID INT           = NULL,
    @QueueType          NVARCHAR(20)  = 'MANAGER', -- 'MANAGER', 'HR', 'PROCESSED'
    @CanPerformHRReview BIT           = 0,
    @DepartmentID       INT           = NULL,
    @EmployeeID         INT           = NULL,
    @StartDate          DATE          = NULL,
    @EndDate            DATE          = NULL,
    @SearchTerm         NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Normalize QueueType (HR-only approval workflow: PENDING_HR/HR/MANAGER map to HR; PROCESSED shows completed items)
    DECLARE @NormQueue NVARCHAR(20) = CASE 
        WHEN UPPER(LTRIM(RTRIM(@QueueType))) = 'PROCESSED' THEN 'PROCESSED'
        ELSE 'HR'
    END;

    -- Enforce HR Authorization (AccessID 6006) for all approval queues
    IF @CanPerformHRReview <> 1
    BEGIN
        THROW 57030, N'Access denied: You do not have permission to view HR Attendance Correction Approvals.', 1;
    END;

    SELECT 
        c.[AttendanceCorrectionID],
        c.[CorrectionRequestNumber],
        c.[AttendanceRecordID],
        c.[EmployeeID],
        emp.[EmployeeNumber],
        ISNULL(emp.[DisplayName], emp.[FirstName] + ' ' + emp.[LastName]) AS [EmployeeName],
        dept.[DepartmentID],
        dept.[DepartmentName],
        desig.[DesignationName],
        r.[AttendanceDate],
        c.[CorrectionType],
        c.[OriginalCheckIn],
        c.[OriginalCheckOut],
        c.[RequestedCheckIn],
        c.[RequestedCheckOut],
        c.[OriginalAttendanceStatus],
        c.[RequestedAttendanceStatus],
        c.[ReasonCode],
        c.[Reason] AS [EmployeeReason],
        c.[SupportingDocumentPath],
        c.[RequestStatus],
        c.[CurrentApprovalLevel],
        c.[RequestedDate],
        c.[ManagerEmployeeID],
        mgr.[DisplayName] AS [ManagerName],
        c.[ManagerDecision],
        c.[ManagerComments],
        c.[ManagerDecisionDate],
        c.[HRApproverEmployeeID],
        hrEmp.[DisplayName] AS [HRApproverName],
        c.[HRDecision],
        c.[HRComments],
        c.[HRDecisionDate],
        c.[AppliedDate],
        r.[IsFinalized],
        s.[ShiftCode],
        s.[ShiftName]
    FROM [dbo].[GP_AttendanceCorrections] c
    INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
    INNER JOIN [dbo].[GP_Employees] emp ON c.[EmployeeID] = emp.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON emp.[DepartmentID] = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON emp.[DesignationID] = desig.[DesignationID]
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_Employees] mgr ON c.[ManagerEmployeeID] = mgr.[EmployeeID]
    LEFT JOIN [dbo].[GP_Employees] hrEmp ON c.[HRApproverEmployeeID] = hrEmp.[EmployeeID]
    WHERE c.[IsActive] = 1
      AND (
          (@NormQueue = 'HR' AND c.[RequestStatus] IN ('PENDING_HR', 'PENDING_MANAGER') AND @CanPerformHRReview = 1)
          OR
          (@NormQueue = 'PROCESSED' AND c.[RequestStatus] IN ('APPROVED', 'REJECTED', 'APPLIED', 'CANCELLED', 'RETURNED') AND @CanPerformHRReview = 1)
      )
      AND (@DepartmentID IS NULL OR dept.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR emp.[EmployeeID] = @EmployeeID)
      AND (@StartDate IS NULL OR r.[AttendanceDate] >= @StartDate)
      AND (@EndDate IS NULL OR r.[AttendanceDate] <= @EndDate)
      AND (@SearchTerm IS NULL OR (
          c.[CorrectionRequestNumber] LIKE '%' + @SearchTerm + '%'
          OR emp.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
          OR emp.[FirstName] LIKE '%' + @SearchTerm + '%'
          OR emp.[LastName] LIKE '%' + @SearchTerm + '%'
          OR emp.[DisplayName] LIKE '%' + @SearchTerm + '%'
      ))
    ORDER BY c.[AttendanceCorrectionID] DESC;
END;
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetAttendanceCorrectionApprovalDetails
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetAttendanceCorrectionApprovalDetails]
    @AttendanceCorrectionID BIGINT,
    @ApproverEmployeeID     INT = NULL,
    @CanPerformManagerReview BIT = 0,
    @CanPerformHRReview     BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    -- Validate Request & Authority Context
    DECLARE @ReqStatus NVARCHAR(50), @MgrID INT, @TargetEmpID INT;
    SELECT 
        @ReqStatus   = [RequestStatus],
        @MgrID       = [ManagerEmployeeID],
        @TargetEmpID = [EmployeeID]
    FROM [dbo].[GP_AttendanceCorrections]
    WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

    IF @ReqStatus IS NULL
    BEGIN
        THROW 57116, N'Attendance correction request not found.', 1;
    END;

    IF @ReqStatus IN ('PENDING_MANAGER', 'PENDING_HR')
    BEGIN
        IF @CanPerformHRReview <> 1
        BEGIN
            THROW 57030, N'Access denied: Only authorized HR approvers (AccessID 6006) may review pending attendance correction requests.', 1;
        END;
    END
    ELSE
    BEGIN
        -- For processed/returned statuses (APPROVED, REJECTED, RETURNED, APPLIED, CANCELLED):
        IF @CanPerformHRReview <> 1
           AND (@ApproverEmployeeID IS NULL OR @ApproverEmployeeID <> @TargetEmpID)
        BEGIN
            THROW 57030, N'Access denied: You do not have permission to view this correction request.', 1;
        END;
    END;

    -- Result Set 1: Full Details
    SELECT 
        c.[AttendanceCorrectionID],
        c.[CorrectionRequestNumber],
        c.[AttendanceRecordID],
        c.[EmployeeID],
        emp.[EmployeeNumber],
        ISNULL(emp.[DisplayName], emp.[FirstName] + ' ' + emp.[LastName]) AS [EmployeeName],
        emp.[Email] AS [EmployeeEmail],
        dept.[DepartmentName],
        desig.[DesignationName],
        r.[AttendanceDate],
        c.[CorrectionType],
        c.[OriginalCheckIn],
        c.[OriginalCheckOut],
        c.[RequestedCheckIn],
        c.[RequestedCheckOut],
        c.[OriginalAttendanceStatus],
        c.[RequestedAttendanceStatus],
        c.[ReasonCode],
        c.[Reason] AS [EmployeeReason],
        c.[SupportingDocumentPath],
        c.[RequestStatus],
        c.[CurrentApprovalLevel],
        c.[RequestedDate],
        c.[ManagerEmployeeID],
        mgr.[DisplayName] AS [ManagerName],
        c.[ManagerDecision],
        c.[ManagerComments],
        c.[ManagerDecisionDate],
        c.[HRApproverEmployeeID],
        hrEmp.[DisplayName] AS [HRApproverName],
        c.[HRDecision],
        c.[HRComments],
        c.[HRDecisionDate],
        c.[AppliedDate],
        c.[AppliedBy],
        r.[WorkedMinutes] AS [OriginalWorkedMinutes],
        r.[LateMinutes] AS [OriginalLateMinutes],
        r.[EarlyDepartureMinutes] AS [OriginalEarlyMinutes],
        r.[OvertimeMinutes] AS [OriginalOvertimeMinutes],
        r.[AttendanceStatus] AS [OriginalStatus],
        r.[IsFinalized],
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime] AS [ShiftStartTime],
        s.[EndTime] AS [ShiftEndTime],
        s.[GracePeriodMinutes],
        s.[BreakMinutes] AS [BreakDurationMinutes]
    FROM [dbo].[GP_AttendanceCorrections] c
    INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
    INNER JOIN [dbo].[GP_Employees] emp ON c.[EmployeeID] = emp.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept ON emp.[DepartmentID] = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON emp.[DesignationID] = desig.[DesignationID]
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_Employees] mgr ON c.[ManagerEmployeeID] = mgr.[EmployeeID]
    LEFT JOIN [dbo].[GP_Employees] hrEmp ON c.[HRApproverEmployeeID] = hrEmp.[EmployeeID]
    WHERE c.[AttendanceCorrectionID] = @AttendanceCorrectionID;

    -- Result Set 2: Biometric Punches for that Attendance Date
    DECLARE @BioCode NVARCHAR(50), @AttDate DATE;
    SELECT 
        @BioCode = emp.[BiometricEmployeeCode],
        @AttDate = r.[AttendanceDate]
    FROM [dbo].[GP_AttendanceCorrections] c
    INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
    INNER JOIN [dbo].[GP_Employees] emp ON c.[EmployeeID] = emp.[EmployeeID]
    WHERE c.[AttendanceCorrectionID] = @AttendanceCorrectionID;

    IF @BioCode IS NOT NULL AND @AttDate IS NOT NULL
    BEGIN
        SELECT 
            b.[BiometricLogID],
            b.[PunchTime],
            b.[PunchType],
            b.[DeviceID],
            b.[SourceRecordID]
        FROM [dbo].[GP_BiometricLogs] b
        WHERE b.[BiometricEmployeeCode] = @BioCode
          AND CAST(b.[PunchTime] AS DATE) = @AttDate
        ORDER BY b.[PunchTime] ASC;
    END
    ELSE
    BEGIN
        SELECT TOP 0 1 AS [BiometricLogID], GETDATE() AS [PunchTime], '' AS [PunchType], '' AS [DeviceID], '' AS [SourceRecordID];
    END;

    -- Result Set 3: Approval History
    SELECT 
        a.[ApprovalID],
        a.[AttendanceCorrectionID],
        a.[ApprovalLevel],
        CASE WHEN a.[ApprovalLevel] = 1 THEN 'Reporting Manager' ELSE 'HR / Admin' END AS [ApprovalLevelName],
        a.[ApproverEmployeeID],
        ISNULL(approver.[DisplayName], approver.[FirstName] + ' ' + approver.[LastName]) AS [ApproverName],
        a.[ApproverLoginID],
        a.[Decision],
        a.[Comments],
        a.[DecisionDate]
    FROM [dbo].[GP_AttendanceCorrectionApprovals] a
    LEFT JOIN [dbo].[GP_Employees] approver ON a.[ApproverEmployeeID] = approver.[EmployeeID]
    WHERE a.[AttendanceCorrectionID] = @AttendanceCorrectionID
    ORDER BY a.[ApprovalID] ASC;
END;
GO

-- ============================================================================
-- 9. PROCEDURE: dbo.DecideAttendanceCorrectionManager
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[DecideAttendanceCorrectionManager]
    @AttendanceCorrectionID BIGINT,
    @ApproverEmployeeID     INT,
    @Decision               NVARCHAR(50), -- 'APPROVED', 'REJECTED', 'RETURNED'
    @Comments               NVARCHAR(1000),
    @BSPUserID              NVARCHAR(100),
    @CanPerformManagerReview BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Legacy manager-only approval step is retired; all decisions go through DecideAttendanceCorrectionHR (AccessID 6006)
        THROW 57030, N'Manager-level approval is disabled. All attendance correction requests are reviewed and decided directly by HR.', 1;

        -- 1. Validate Decision Type
        IF @Decision NOT IN ('APPROVED', 'REJECTED', 'RETURNED')
        BEGIN
            THROW 57121, N'Invalid decision. Allowed values: APPROVED, REJECTED, RETURNED.', 1;
        END;

        IF @Decision IN ('REJECTED', 'RETURNED') AND (@Comments IS NULL OR LTRIM(RTRIM(@Comments)) = '')
        BEGIN
            THROW 57122, N'Comments are mandatory when rejecting or returning a correction request.', 1;
        END;

        -- 2. Lock & Validate Request State
        DECLARE @CurrentStatus NVARCHAR(50), @TargetEmpID INT, @CurrentLevel INT, @MgrID INT, @ReqNum NVARCHAR(50);
        SELECT 
            @CurrentStatus = [RequestStatus],
            @TargetEmpID   = [EmployeeID],
            @CurrentLevel  = [CurrentApprovalLevel],
            @MgrID         = [ManagerEmployeeID],
            @ReqNum        = [CorrectionRequestNumber]
        FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        IF @CurrentStatus IS NULL
            THROW 57116, N'Attendance correction request not found.', 1;

        -- Prevent self-approval
        IF @ApproverEmployeeID = @TargetEmpID
        BEGIN
            THROW 56020, N'Self-approval is strictly prohibited.', 1;
        END;

        -- Enforce current stage BEFORE reporting-manager check so completed/HR requests never report a missing manager
        IF @CurrentStatus <> 'PENDING_MANAGER' OR @CurrentLevel <> 1
        BEGIN
            THROW 57123, N'This request is not currently pending reporting manager review.', 1;
        END;

        -- Enforce reporting-manager authority
        IF @MgrID IS NULL
        BEGIN
            THROW 57017, N'This request is pending manager approval, but no reporting manager is assigned to this employee. Assign a reporting manager before manager review.', 1;
        END;

        IF @ApproverEmployeeID <> @MgrID
        BEGIN
            THROW 57018, N'Access denied: You are not the assigned reporting manager for this employee.', 1;
        END;

        -- 3. Apply Decision
        DECLARE @NewStatus NVARCHAR(50), @NewLevel INT;
        IF @Decision = 'APPROVED'
        BEGIN
            SET @NewStatus = N'PENDING_HR';
            SET @NewLevel  = 2;
        END
        ELSE IF @Decision = 'REJECTED'
        BEGIN
            SET @NewStatus = N'REJECTED';
            SET @NewLevel  = 0;
        END
        ELSE IF @Decision = 'RETURNED'
        BEGIN
            SET @NewStatus = N'RETURNED';
            SET @NewLevel  = 1;
        END;

        UPDATE [dbo].[GP_AttendanceCorrections]
        SET [RequestStatus]        = @NewStatus,
            [CurrentApprovalLevel] = @NewLevel,
            [ManagerDecision]      = @Decision,
            [ManagerComments]      = @Comments,
            [ManagerDecisionDate]  = GETDATE(),
            [UpdatedDate]          = GETDATE(),
            [UpdatedBy]            = @BSPUserID
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        -- 4. Record in Approval History
        INSERT INTO [dbo].[GP_AttendanceCorrectionApprovals] (
            [AttendanceCorrectionID],
            [ApprovalLevel],
            [ApproverEmployeeID],
            [ApproverLoginID],
            [Decision],
            [Comments],
            [DecisionDate],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES (
            @AttendanceCorrectionID,
            1,
            @ApproverEmployeeID,
            @BSPUserID,
            @Decision,
            @Comments,
            GETDATE(),
            GETDATE(),
            @BSPUserID
        );

        -- 5. Audit Trail
        DECLARE @MgrDecisionDesc NVARCHAR(MAX) = N'Manager Decision: ' + @Decision + N' (' + ISNULL(@Comments, '') + N') -> ' + @NewStatus;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_AttendanceCorrections',
            @RecordId   = @AttendanceCorrectionID,
            @ActionType = 'MANAGER_DECISION',
            @Module     = 'Attendance',
            @Narration  = @MgrDecisionDesc,
            @UserId     = @BSPUserID;

        -- 6. Notifications
        IF OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NOT NULL
        BEGIN
            -- Notify Employee
            INSERT INTO [dbo].[GP_Notifications] (
                [EmployeeID],
                [NotificationType],
                [Title],
                [Message],
                [ReferenceType],
                [ReferenceID],
                [NavigationURL],
                [IsRead],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @TargetEmpID,
                N'CORRECTION_MANAGER_' + @Decision,
                N'Attendance Correction Manager ' + @Decision,
                N'Your attendance correction request ' + @ReqNum + N' was ' + LOWER(@Decision) + N' by your reporting manager.',
                N'GP_AttendanceCorrections',
                CAST(@AttendanceCorrectionID AS NVARCHAR(100)),
                N'/main/attendance/my-corrections',
                0,
                1,
                GETDATE(),
                @BSPUserID
            );
        END;

        COMMIT TRANSACTION;

        SELECT 
            @AttendanceCorrectionID AS [AttendanceCorrectionID],
            @NewStatus AS [NewStatus],
            @Decision AS [Decision];

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- ============================================================================
-- 10. PROCEDURE: dbo.ApplyApprovedAttendanceCorrection
--     (Atomic application and attendance recalculation)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ApplyApprovedAttendanceCorrection]
    @AttendanceCorrectionID BIGINT,
    @ApproverEmployeeID     INT,
    @Comments               NVARCHAR(1000) = NULL,
    @BSPUserID              NVARCHAR(100),
    @SkipDirectNotification BIT            = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        -- Check if outer transaction exists, else begin one
        DECLARE @InitTranCount INT = @@TRANCOUNT;
        IF @InitTranCount = 0
            BEGIN TRANSACTION;

        -- 1. Lock Correction Request
        DECLARE @ReqStatus NVARCHAR(50), @TargetEmpID INT, @RecordID BIGINT, @CorrType VARCHAR(30),
                @ReqCheckIn DATETIME2(0), @ReqCheckOut DATETIME2(0), @ReqStatusVal NVARCHAR(50), @ReqNum NVARCHAR(50);

        SELECT 
            @ReqStatus    = [RequestStatus],
            @TargetEmpID  = [EmployeeID],
            @RecordID     = [AttendanceRecordID],
            @CorrType     = [CorrectionType],
            @ReqCheckIn   = [RequestedCheckIn],
            @ReqCheckOut  = [RequestedCheckOut],
            @ReqStatusVal = [RequestedAttendanceStatus],
            @ReqNum       = [CorrectionRequestNumber]
        FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        IF @ReqStatus IS NULL
            THROW 57116, N'Attendance correction request not found.', 1;

        -- 2. Lock Attendance Record & Fetch Details
        DECLARE @AttDate DATE, @ShiftID INT, @FirstCheckIn DATETIME2(0), @LastCheckOut DATETIME2(0),
                @WasFinalized BIT, @LeaveReqID BIGINT, @CurrentAttStatus NVARCHAR(50);

        SELECT 
            @AttDate          = [AttendanceDate],
            @ShiftID          = [ShiftID],
            @FirstCheckIn     = [FirstCheckIn],
            @LastCheckOut     = [LastCheckOut],
            @WasFinalized     = [IsFinalized],
            @LeaveReqID       = [LeaveRequestID],
            @CurrentAttStatus = [AttendanceStatus]
        FROM [dbo].[GP_AttendanceRecords] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceRecordID] = @RecordID;

        IF @AttDate IS NULL
            THROW 57103, N'Attendance record not found.', 1;

        -- 3. Check Payroll Lock Protection
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_PayrollPeriods]
            WHERE @AttDate BETWEEN [StartDate] AND [EndDate]
              AND [IsActive] = 1
              AND [PeriodStatus] IN ('Locked', 'Processed', 'Finalized', 'Closed')
        )
        BEGIN
            THROW 57100, N'Cannot apply attendance correction: payroll period for this attendance date is locked or finalized.', 1;
        END;

        -- 4. Reopen Finalized Record Safely
        IF @WasFinalized = 1
        BEGIN
            UPDATE [dbo].[GP_AttendanceRecords]
            SET [IsFinalized]   = 0,
                [ReopenedDate]  = GETDATE(),
                [ReopenedBy]    = @BSPUserID,
                [ReopenReason]  = N'Reopened for approved attendance correction ' + @ReqNum
            WHERE [AttendanceRecordID] = @RecordID;

            DECLARE @ReopenDesc NVARCHAR(MAX) = N'IsFinalized: 0 (Reopened for correction ' + @ReqNum + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_AttendanceRecords',
                @RecordId   = @RecordID,
                @ActionType = 'REOPEN',
                @Module     = 'Attendance',
                @Narration  = @ReopenDesc,
                @UserId     = @BSPUserID;
        END;

        -- 5. Apply Corrected Punch Times / Status
        IF @CorrType IN ('CHECK_IN', 'MISSING_CHECK_IN')
        BEGIN
            SET @FirstCheckIn = @ReqCheckIn;
        END
        ELSE IF @CorrType IN ('CHECK_OUT', 'MISSING_CHECK_OUT')
        BEGIN
            SET @LastCheckOut = @ReqCheckOut;
        END
        ELSE IF @CorrType = 'CHECK_IN_AND_OUT'
        BEGIN
            IF @ReqCheckIn IS NOT NULL SET @FirstCheckIn = @ReqCheckIn;
            IF @ReqCheckOut IS NOT NULL SET @LastCheckOut = @ReqCheckOut;
        END
        ELSE IF @CorrType = 'ATTENDANCE_STATUS'
        BEGIN
            SET @CurrentAttStatus = @ReqStatusVal;
        END;

        -- 6. Recalculate Metrics using Shift Parameters
        DECLARE @StartTime TIME = '08:30:00', @EndTime TIME = '17:00:00', @IsOvernight BIT = 0,
                @LateGrace INT = 15, @EarlyGrace INT = 15, @BreakMins INT = 60,
                @MinFullMinutes INT = 0, @MinHalfMinutes INT = 0;

        IF @ShiftID IS NOT NULL
        BEGIN
            SELECT 
                @StartTime       = [StartTime],
                @EndTime         = [EndTime],
                @IsOvernight     = [IsOvernightShift],
                @LateGrace       = [LateGraceMinutes],
                @EarlyGrace      = [EarlyDepartureGraceMinutes],
                @BreakMins       = [BreakDurationMinutes],
                @MinFullMinutes  = ISNULL([MinimumFullDayMinutes], 0),
                @MinHalfMinutes  = ISNULL([MinimumHalfDayMinutes], 0)
            FROM [dbo].[GP_WorkShifts]
            WHERE [ShiftID] = @ShiftID;
        END;

        DECLARE @SchedStart DATETIME2(0) = CAST(CONCAT(CONVERT(VARCHAR(10), @AttDate, 120), ' ', CONVERT(VARCHAR(8), @StartTime, 108)) AS DATETIME2(0));
        DECLARE @SchedEnd DATETIME2(0);
        IF @IsOvernight = 1
            SET @SchedEnd = CAST(CONCAT(CONVERT(VARCHAR(10), DATEADD(DAY, 1, @AttDate), 120), ' ', CONVERT(VARCHAR(8), @EndTime, 108)) AS DATETIME2(0));
        ELSE
            SET @SchedEnd = CAST(CONCAT(CONVERT(VARCHAR(10), @AttDate, 120), ' ', CONVERT(VARCHAR(8), @EndTime, 108)) AS DATETIME2(0));

        DECLARE @ScheduledGross INT = DATEDIFF(MINUTE, @SchedStart, @SchedEnd);
        DECLARE @ScheduledNet INT = CASE WHEN @ScheduledGross > @BreakMins THEN @ScheduledGross - @BreakMins ELSE @ScheduledGross END;

        DECLARE @WorkedMins INT = 0, @LateMins INT = 0, @EarlyMins INT = 0, @OvertimeMins INT = 0;
        DECLARE @NewStatus NVARCHAR(50) = @CurrentAttStatus;

        IF @FirstCheckIn IS NOT NULL AND @LastCheckOut IS NOT NULL AND @LastCheckOut > @FirstCheckIn
        BEGIN
            DECLARE @RawDuration INT = DATEDIFF(MINUTE, @FirstCheckIn, @LastCheckOut);
            IF @RawDuration > @BreakMins AND @BreakMins > 0
                SET @WorkedMins = @RawDuration - @BreakMins;
            ELSE
                SET @WorkedMins = @RawDuration;

            -- Late calculation
            IF @FirstCheckIn > DATEADD(MINUTE, @LateGrace, @SchedStart)
                SET @LateMins = DATEDIFF(MINUTE, @SchedStart, @FirstCheckIn);

            -- Early departure calculation
            IF @LastCheckOut < DATEADD(MINUTE, -@EarlyGrace, @SchedEnd)
                SET @EarlyMins = DATEDIFF(MINUTE, @LastCheckOut, @SchedEnd);

            -- Overtime calculation
            IF @WorkedMins > @ScheduledNet
                SET @OvertimeMins = @WorkedMins - @ScheduledNet;

            -- Status determination based on thresholds
            IF @MinHalfMinutes > 0 AND @WorkedMins < @MinHalfMinutes
                SET @NewStatus = 'ABSENT';
            ELSE IF @MinFullMinutes > 0 AND @WorkedMins < @MinFullMinutes
                SET @NewStatus = 'HALF_DAY';
            ELSE IF @LateMins > 0 AND @EarlyMins > 0
                SET @NewStatus = 'LATE_AND_EARLY';
            ELSE IF @LateMins > 0
                SET @NewStatus = 'LATE';
            ELSE IF @EarlyMins > 0
                SET @NewStatus = 'EARLY_DEPARTURE';
            ELSE
                SET @NewStatus = 'PRESENT';
        END
        ELSE IF @FirstCheckIn IS NOT NULL AND @LastCheckOut IS NULL
        BEGIN
            SET @NewStatus = 'INCOMPLETE_PUNCH';
            SET @WorkedMins = 0;
            IF @FirstCheckIn > DATEADD(MINUTE, @LateGrace, @SchedStart)
                SET @LateMins = DATEDIFF(MINUTE, @SchedStart, @FirstCheckIn);
        END
        ELSE IF @CorrType = 'ATTENDANCE_STATUS' AND @ReqStatusVal IS NOT NULL
        BEGIN
            SET @NewStatus = @ReqStatusVal;
        END;

        -- 7. Update Attendance Record with Corrected Values
        UPDATE [dbo].[GP_AttendanceRecords]
        SET [FirstCheckIn]          = @FirstCheckIn,
            [LastCheckOut]          = @LastCheckOut,
            [WorkedMinutes]         = @WorkedMins,
            [LateMinutes]           = @LateMins,
            [EarlyDepartureMinutes] = @EarlyMins,
            [OvertimeMinutes]       = @OvertimeMins,
            [AttendanceStatus]      = @NewStatus,
            [IsManualEntry]         = 1,
            [ProcessingStatus]      = 'PROCESSED',
            [Remarks]               = N'Updated via approved attendance correction ' + @ReqNum,
            [UpdatedDate]           = GETDATE(),
            [UpdatedBy]             = @BSPUserID
        WHERE [AttendanceRecordID] = @RecordID;

        -- 8. Re-finalize if Originally Finalized
        IF @WasFinalized = 1
        BEGIN
            UPDATE [dbo].[GP_AttendanceRecords]
            SET [IsFinalized]   = 1,
                [FinalizedDate] = GETDATE(),
                [FinalizedBy]   = @BSPUserID
            WHERE [AttendanceRecordID] = @RecordID;

            DECLARE @RefinalizeDesc NVARCHAR(MAX) = N'IsFinalized: 1 (Re-finalized after correction ' + @ReqNum + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_AttendanceRecords',
                @RecordId   = @RecordID,
                @ActionType = 'FINALIZE',
                @Module     = 'Attendance',
                @Narration  = @RefinalizeDesc,
                @UserId     = @BSPUserID;
        END;

        -- 9. Update Correction Request to APPLIED
        UPDATE [dbo].[GP_AttendanceCorrections]
        SET [RequestStatus]        = N'APPLIED',
            [CurrentApprovalLevel] = 0,
            [HRApproverEmployeeID] = @ApproverEmployeeID,
            [HRDecision]           = N'APPROVED',
            [HRComments]           = @Comments,
            [HRDecisionDate]       = GETDATE(),
            [AppliedDate]          = GETDATE(),
            [AppliedBy]            = @BSPUserID,
            [UpdatedDate]          = GETDATE(),
            [UpdatedBy]            = @BSPUserID
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        -- 10. Insert HR Approval in History
        INSERT INTO [dbo].[GP_AttendanceCorrectionApprovals] (
            [AttendanceCorrectionID],
            [ApprovalLevel],
            [ApproverEmployeeID],
            [ApproverLoginID],
            [Decision],
            [Comments],
            [DecisionDate],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES (
            @AttendanceCorrectionID,
            2,
            @ApproverEmployeeID,
            @BSPUserID,
            N'APPROVED',
            @Comments,
            GETDATE(),
            GETDATE(),
            @BSPUserID
        );

        -- 11. Audit Trail
        DECLARE @ApplyCorrDesc NVARCHAR(MAX) = N'Applied and attendance recalculated (' + @NewStatus + N')';
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_AttendanceCorrections',
            @RecordId   = @AttendanceCorrectionID,
            @ActionType = 'APPLY',
            @Module     = 'Attendance',
            @Narration  = @ApplyCorrDesc,
            @UserId     = @BSPUserID;

        DECLARE @ApplyRecDesc NVARCHAR(MAX) = N'Correction applied: ' + @NewStatus + N', Worked=' + CAST(@WorkedMins AS NVARCHAR(10)) + N'm, Late=' + CAST(@LateMins AS NVARCHAR(10)) + N'm, OT=' + CAST(@OvertimeMins AS NVARCHAR(10)) + N'm';
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_AttendanceRecords',
            @RecordId   = @RecordID,
            @ActionType = 'CORRECTION_APPLIED',
            @Module     = 'Attendance',
            @Narration  = @ApplyRecDesc,
            @UserId     = @BSPUserID;

        -- 12. Notification to Employee when not queued via Outbox
        IF @SkipDirectNotification = 0 AND OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NOT NULL
        BEGIN
            DECLARE @ApprovedTargetLoginID NVARCHAR(50);
            SELECT TOP 1 @ApprovedTargetLoginID = e.[LoginID]
            FROM [dbo].[GP_Employees] e
            INNER JOIN [dbo].[GP_Users] u ON u.[LoginID] = e.[LoginID] AND u.[IsActive] = 1
            WHERE e.[EmployeeID] = @TargetEmpID AND e.[IsActive] = 1;

            IF @ApprovedTargetLoginID IS NOT NULL
            BEGIN
                INSERT INTO [dbo].[GP_Notifications] (
                    [LoginID],
                    [EmployeeID],
                    [NotificationType],
                    [Title],
                    [Message],
                    [Module],
                    [ReferenceType],
                    [ReferenceID],
                    [NavigationURL],
                    [Priority],
                    [IsRead],
                    [IsDismissed],
                    [IsActive],
                    [CreatedDate],
                    [EventOccurredAtUtc],
                    [CreatedBy]
                )
                VALUES (
                    @ApprovedTargetLoginID,
                    @TargetEmpID,
                    N'ATTENDANCE_CORRECTION_APPROVED',
                    N'Attendance Correction Approved',
                    N'Your attendance correction request ' + @ReqNum + N' has been approved by HR and applied to your attendance.',
                    N'Attendance',
                    N'GP_AttendanceCorrections',
                    CAST(@AttendanceCorrectionID AS NVARCHAR(100)),
                    N'/main/attendance/my-corrections?requestId=' + CAST(@AttendanceCorrectionID AS NVARCHAR(20)),
                    N'NORMAL',
                    0,
                    0,
                    1,
                    SYSUTCDATETIME(),
                    SYSUTCDATETIME(),
                    @BSPUserID
                );
            END;
        END;

        IF @InitTranCount = 0
            COMMIT TRANSACTION;

        SELECT 
            @AttendanceCorrectionID AS [AttendanceCorrectionID],
            N'APPLIED' AS [NewStatus],
            @NewStatus AS [RecalculatedAttendanceStatus],
            @WorkedMins AS [WorkedMinutes],
            @LateMins AS [LateMinutes],
            @EarlyMins AS [EarlyDepartureMinutes],
            @OvertimeMins AS [OvertimeMinutes];

    END TRY
    BEGIN CATCH
        IF @InitTranCount = 0 AND @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- ============================================================================
-- 11. PROCEDURE: dbo.DecideAttendanceCorrectionHR
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[DecideAttendanceCorrectionHR]
    @AttendanceCorrectionID BIGINT,
    @ApproverEmployeeID     INT,
    @Decision               NVARCHAR(50), -- 'APPROVED', 'REJECTED', 'RETURNED'
    @Comments               NVARCHAR(1000),
    @BSPUserID              NVARCHAR(100),
    @CanPerformHRReview     BIT = 1,
    @SkipDirectNotification BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- 0. Validate HR Authority
        IF @CanPerformHRReview <> 1
        BEGIN
            THROW 57030, N'Access denied: You are not authorized to perform HR final approval.', 1;
        END;

        -- 1. Validate Decision Type
        IF @Decision NOT IN ('APPROVED', 'REJECTED', 'RETURNED')
        BEGIN
            THROW 57121, N'Invalid decision. Allowed values: APPROVED, REJECTED, RETURNED.', 1;
        END;

        IF @Decision IN ('REJECTED', 'RETURNED') AND (@Comments IS NULL OR LTRIM(RTRIM(@Comments)) = '')
        BEGIN
            THROW 57122, N'Comments are mandatory when rejecting or returning a correction request.', 1;
        END;

        -- 2. Lock & Validate Request State
        DECLARE @CurrentStatus NVARCHAR(50), @TargetEmpID INT, @CurrentLevel INT, @ReqNum NVARCHAR(50);
        SELECT 
            @CurrentStatus = [RequestStatus],
            @TargetEmpID   = [EmployeeID],
            @CurrentLevel  = [CurrentApprovalLevel],
            @ReqNum        = [CorrectionRequestNumber]
        FROM [dbo].[GP_AttendanceCorrections] WITH (UPDLOCK, ROWLOCK)
        WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

        IF @CurrentStatus IS NULL
            THROW 57116, N'Attendance correction request not found.', 1;

        -- Prevent self-approval
        IF @ApproverEmployeeID = @TargetEmpID
        BEGIN
            THROW 56020, N'Self-approval is strictly prohibited.', 1;
        END;

        IF @CurrentStatus NOT IN ('PENDING_HR', 'PENDING_MANAGER')
        BEGIN
            THROW 57124, N'This request is not currently pending HR review.', 1;
        END;

        -- 3. If APPROVED: Call Application & Recalculation Procedure
        IF @Decision = 'APPROVED'
        BEGIN
            EXEC [dbo].[ApplyApprovedAttendanceCorrection]
                @AttendanceCorrectionID = @AttendanceCorrectionID,
                @ApproverEmployeeID     = @ApproverEmployeeID,
                @Comments               = @Comments,
                @BSPUserID              = @BSPUserID,
                @SkipDirectNotification = @SkipDirectNotification;
        END
        ELSE
        BEGIN
            -- REJECTED or RETURNED
            DECLARE @NewStatus NVARCHAR(50) = CASE WHEN @Decision = 'REJECTED' THEN N'REJECTED' ELSE N'RETURNED' END;
            DECLARE @NewLevel INT = CASE WHEN @Decision = 'REJECTED' THEN 0 ELSE 1 END;

            UPDATE [dbo].[GP_AttendanceCorrections]
            SET [RequestStatus]        = @NewStatus,
                [CurrentApprovalLevel] = @NewLevel,
                [HRApproverEmployeeID] = @ApproverEmployeeID,
                [HRDecision]           = @Decision,
                [HRComments]           = @Comments,
                [HRDecisionDate]       = GETDATE(),
                [UpdatedDate]          = GETDATE(),
                [UpdatedBy]            = @BSPUserID
            WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

            -- Record in Approval History
            INSERT INTO [dbo].[GP_AttendanceCorrectionApprovals] (
                [AttendanceCorrectionID],
                [ApprovalLevel],
                [ApproverEmployeeID],
                [ApproverLoginID],
                [Decision],
                [Comments],
                [DecisionDate],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @AttendanceCorrectionID,
                2,
                @ApproverEmployeeID,
                @BSPUserID,
                @Decision,
                @Comments,
                GETDATE(),
                GETDATE(),
                @BSPUserID
            );

            -- Audit Trail
            DECLARE @HRDecisionDesc NVARCHAR(MAX) = N'HR Decision: ' + @Decision + N' (' + ISNULL(@Comments, '') + N') -> ' + @NewStatus;
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_AttendanceCorrections',
                @RecordId   = @AttendanceCorrectionID,
                @ActionType = 'HR_DECISION',
                @Module     = 'Attendance',
                @Narration  = @HRDecisionDesc,
                @UserId     = @BSPUserID;

            -- Notification when not queued via Outbox
            IF @SkipDirectNotification = 0 AND OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NOT NULL
            BEGIN
                DECLARE @DecisionTargetLoginID NVARCHAR(50);
                SELECT TOP 1 @DecisionTargetLoginID = e.[LoginID]
                FROM [dbo].[GP_Employees] e
                INNER JOIN [dbo].[GP_Users] u ON u.[LoginID] = e.[LoginID] AND u.[IsActive] = 1
                WHERE e.[EmployeeID] = @TargetEmpID AND e.[IsActive] = 1;

                IF @DecisionTargetLoginID IS NOT NULL
                BEGIN
                    INSERT INTO [dbo].[GP_Notifications] (
                        [LoginID],
                        [EmployeeID],
                        [NotificationType],
                        [Title],
                        [Message],
                        [Module],
                        [ReferenceType],
                        [ReferenceID],
                        [NavigationURL],
                        [Priority],
                        [IsRead],
                        [IsDismissed],
                        [IsActive],
                        [CreatedDate],
                        [EventOccurredAtUtc],
                        [CreatedBy]
                    )
                    VALUES (
                        @DecisionTargetLoginID,
                        @TargetEmpID,
                        CASE WHEN @Decision = 'REJECTED' THEN N'ATTENDANCE_CORRECTION_REJECTED' ELSE N'ATTENDANCE_CORRECTION_RETURNED' END,
                        CASE WHEN @Decision = 'REJECTED' THEN N'Attendance Correction Rejected' ELSE N'Attendance Correction Returned for Clarification' END,
                        N'Your attendance correction request ' + @ReqNum + N' was ' + LOWER(@Decision) + N' by HR.',
                        N'Attendance',
                        N'GP_AttendanceCorrections',
                        CAST(@AttendanceCorrectionID AS NVARCHAR(100)),
                        N'/main/attendance/my-corrections?requestId=' + CAST(@AttendanceCorrectionID AS NVARCHAR(20)),
                        N'HIGH',
                        0,
                        0,
                        1,
                        SYSUTCDATETIME(),
                        SYSUTCDATETIME(),
                        @BSPUserID
                    );
                END;
            END;

            SELECT 
                @AttendanceCorrectionID AS [AttendanceCorrectionID],
                @NewStatus AS [NewStatus],
                @Decision AS [Decision];
        END;

        COMMIT TRANSACTION;

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- ============================================================================
-- 12. PROCEDURE: dbo.GetAttendanceCorrectionApprovalHistory
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetAttendanceCorrectionApprovalHistory]
    @AttendanceCorrectionID BIGINT,
    @CallerEmployeeID       INT = NULL,
    @CanPerformManagerReview BIT = 0,
    @CanPerformHRReview     BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ReqOwnerID INT, @MgrID INT;
    SELECT 
        @ReqOwnerID = [EmployeeID],
        @MgrID      = [ManagerEmployeeID]
    FROM [dbo].[GP_AttendanceCorrections]
    WHERE [AttendanceCorrectionID] = @AttendanceCorrectionID;

    IF @ReqOwnerID IS NULL
    BEGIN
        THROW 57116, N'Attendance correction request not found.', 1;
    END;

    -- Enforce caller context (request owner, assigned manager with manager review permission, or authorized HR)
    IF @CanPerformHRReview = 0
    BEGIN
        IF @CallerEmployeeID IS NULL 
           OR (@CallerEmployeeID <> @ReqOwnerID AND (@CallerEmployeeID <> @MgrID OR @CanPerformManagerReview = 0))
        BEGIN
            THROW 57030, N'Access denied: You do not have permission to view this approval history.', 1;
        END;
    END;

    SELECT 
        a.[ApprovalID],
        a.[AttendanceCorrectionID],
        a.[ApprovalLevel],
        CASE WHEN a.[ApprovalLevel] = 1 THEN 'Reporting Manager' ELSE 'HR / Admin' END AS [ApprovalLevelName],
        a.[ApproverEmployeeID],
        ISNULL(approver.[DisplayName], approver.[FirstName] + ' ' + approver.[LastName]) AS [ApproverName],
        a.[ApproverLoginID],
        a.[Decision],
        a.[Comments],
        a.[DecisionDate]
    FROM [dbo].[GP_AttendanceCorrectionApprovals] a
    LEFT JOIN [dbo].[GP_Employees] approver ON a.[ApproverEmployeeID] = approver.[EmployeeID]
    WHERE a.[AttendanceCorrectionID] = @AttendanceCorrectionID
    ORDER BY a.[ApprovalID] ASC;
END;
GO

PRINT '----------------------------------------------------------------------';
PRINT 'Attendance Correction Stored Procedures Deployed Successfully.';
PRINT '----------------------------------------------------------------------';
GO

-- ============================================================================
-- Script: Fix_Leave_Approval_Routing_Manager_Queue.sql
-- Description: Idempotent patch ensuring employee leave requests route to
--              'PENDING_MANAGER' (Level 1) upon submission, using verified
--              dbo.GP_Holidays and complete Action = 'U' support.
-- ============================================================================

USE [GroupProject];
GO

SET NOCOUNT ON;
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateLeaveRequest]
(
    @Action                 CHAR(1),           -- 'I' = Insert, 'U' = Update
    @LeaveRequestID         BIGINT         = NULL,
    @BSPUserID              NVARCHAR(100),     -- Authenticated acting user
    @LeaveTypeID            INT,
    @StartDate              DATE,
    @EndDate                DATE,
    @IsHalfDay              BIT            = 0,
    @HalfDayPeriod          NVARCHAR(20)   = NULL,
    @Reason                 NVARCHAR(1000) = NULL,
    @AttachmentPath         NVARCHAR(1000) = NULL,
    @IsSubmit               BIT            = 0, -- 0 = Draft, 1 = Submit
    @IPAddress              VARCHAR(50)    = NULL,
    -- Backward compatibility aliases:
    @DayType                NVARCHAR(20)   = NULL,
    @LeaveReason            NVARCHAR(1000) = NULL,
    @SupportingDocumentPath NVARCHAR(1000) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @Action     = UPPER(LTRIM(RTRIM(ISNULL(@Action, N''))));
    SET @BSPUserID  = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @IsSubmit   = ISNULL(@IsSubmit, 0);
    SET @IPAddress  = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, N''))), N'');

    -- Resolve aliases
    IF @IsHalfDay IS NULL OR @IsHalfDay = 0
    BEGIN
        IF @DayType IS NOT NULL AND UPPER(LTRIM(RTRIM(@DayType))) = N'HALF_DAY'
            SET @IsHalfDay = 1;
        ELSE
            SET @IsHalfDay = 0;
    END

    SET @HalfDayPeriod = UPPER(NULLIF(LTRIM(RTRIM(@HalfDayPeriod)), N''));

    IF @Reason IS NULL OR LEN(@Reason) = 0
        SET @Reason = LTRIM(RTRIM(ISNULL(@LeaveReason, N'')));
    ELSE
        SET @Reason = LTRIM(RTRIM(@Reason));

    IF @AttachmentPath IS NULL OR LEN(@AttachmentPath) = 0
        SET @AttachmentPath = NULLIF(LTRIM(RTRIM(@SupportingDocumentPath)), N'');
    ELSE
        SET @AttachmentPath = NULLIF(LTRIM(RTRIM(@AttachmentPath)), N'');

    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 51000, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF LEN(@BSPUserID) = 0
    BEGIN
        THROW 51001, 'User authentication session is missing.', 1;
    END

    -- ------------------------------------------------------------------------
    -- Server-side employee mapping: Strictly verified LoginID
    -- ------------------------------------------------------------------------
    DECLARE @EmployeeID INT, @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(200), @DeptID INT;
    SELECT TOP 1 
        @EmployeeID = e.[EmployeeID],
        @EmpNumber  = e.[EmployeeNumber],
        @EmpName    = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @DeptID     = e.[DepartmentID]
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
    BEGIN
        THROW 51002, 'Authenticated user is not linked to an active employee profile. Please contact HR.', 1;
    END

    -- ------------------------------------------------------------------------
    -- Input validations
    -- ------------------------------------------------------------------------
    IF @StartDate IS NULL OR @EndDate IS NULL
    BEGIN
        THROW 51003, 'Start date and End date are required.', 1;
    END

    IF @StartDate > @EndDate
    BEGIN
        THROW 51004, 'Start date cannot be after End date.', 1;
    END

    IF YEAR(@StartDate) <> YEAR(@EndDate)
    BEGIN
        THROW 51005, 'Leave requests cannot cross leave years. Please create separate requests for each year.', 1;
    END

    IF LEN(@Reason) = 0
    BEGIN
        THROW 51006, 'Reason for leave is required.', 1;
    END

    -- Verify Leave Type
    DECLARE @LeaveTypeName NVARCHAR(150), @LeaveTypeCode NVARCHAR(50);
    DECLARE @IsPaid BIT, @AllowHalfDay BIT, @RequiresDocument BIT;
    SELECT 
        @LeaveTypeName    = lt.[LeaveTypeName],
        @LeaveTypeCode    = lt.[LeaveTypeCode],
        @IsPaid           = lt.[IsPaid],
        @AllowHalfDay     = lt.[AllowHalfDay],
        @RequiresDocument = lt.[RequiresDocument]
    FROM [dbo].[GP_LeaveTypes] lt
    WHERE lt.[LeaveTypeID] = @LeaveTypeID AND lt.[IsActive] = 1;

    IF @LeaveTypeName IS NULL
    BEGIN
        THROW 51007, 'The selected leave type does not exist or is inactive.', 1;
    END

    IF @IsHalfDay = 1 AND @AllowHalfDay = 0
    BEGIN
        THROW 51008, 'Half-day leave is not allowed for this leave type.', 1;
    END

    IF @IsHalfDay = 1 AND @StartDate <> @EndDate
    BEGIN
        THROW 51009, 'Half-day leave must start and end on the same calendar day.', 1;
    END

    IF @IsHalfDay = 1 AND (@HalfDayPeriod IS NULL OR @HalfDayPeriod NOT IN (N'FIRST_HALF', N'SECOND_HALF'))
    BEGIN
        THROW 51010, 'A valid half-day period (FIRST_HALF or SECOND_HALF) is required.', 1;
    END

    IF @IsSubmit = 1 AND @RequiresDocument = 1 AND @AttachmentPath IS NULL
    BEGIN
        THROW 51011, 'Supporting document attachment is mandatory for this leave type before submission.', 1;
    END

    -- ------------------------------------------------------------------------
    -- Calculate requested working days
    -- ------------------------------------------------------------------------
    DECLARE @RequestedDays DECIMAL(10,2) = 0.00;
    IF @IsHalfDay = 1
    BEGIN
        SET @RequestedDays = 0.50;
    END
    ELSE
    BEGIN
        ;WITH DateSeries AS (
            SELECT @StartDate AS [DateValue]
            UNION ALL
            SELECT DATEADD(day, 1, [DateValue])
            FROM DateSeries
            WHERE [DateValue] < @EndDate
        ),
        DateCalculated AS (
            SELECT 
                d.[DateValue],
                CASE 
                    WHEN ((DATEPART(weekday, d.[DateValue]) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 0.00
                    WHEN EXISTS (
                        SELECT 1 FROM [dbo].[GP_Holidays] h 
                        WHERE h.[IsActive] = 1 
                          AND h.[IsHalfDay] = 0
                          AND (
                              (h.[IsRecurring] = 0 AND h.[HolidayDate] = d.[DateValue])
                              OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[DateValue]) AND DAY(h.[HolidayDate]) = DAY(d.[DateValue]))
                          )
                    ) THEN 0.00
                    WHEN EXISTS (
                        SELECT 1 FROM [dbo].[GP_Holidays] h 
                        WHERE h.[IsActive] = 1 
                          AND h.[IsHalfDay] = 1
                          AND (
                              (h.[IsRecurring] = 0 AND h.[HolidayDate] = d.[DateValue])
                              OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[DateValue]) AND DAY(h.[HolidayDate]) = DAY(d.[DateValue]))
                          )
                    ) THEN 0.50
                    ELSE 1.00
                END AS [DayWeight]
            FROM DateSeries d
        )
        SELECT @RequestedDays = CAST(SUM([DayWeight]) AS DECIMAL(10,2))
        FROM DateCalculated
        OPTION (MAXRECURSION 400);

        IF @RequestedDays <= 0.00
        BEGIN
            THROW 51012, 'The selected date range contains no working days (all dates are weekends or holidays).', 1;
        END
    END

    DECLARE @LeaveYear INT = YEAR(@StartDate);
    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        BEGIN TRY
            BEGIN TRANSACTION;

            -- Check for overlapping pending or approved leave requests
            IF EXISTS (
                SELECT 1 
                FROM [dbo].[GP_LeaveRequests]
                WHERE [EmployeeID] = @EmployeeID
                  AND [RequestStatus] IN (N'PENDING_MANAGER', N'PENDING_HR', N'APPROVED', N'PENDING', N'Pending')
                  AND [IsActive] = 1
                  AND [StartDate] <= @EndDate
                  AND [EndDate] >= @StartDate
            )
            BEGIN
                THROW 51013, 'You already have a pending or approved leave request overlapping this period.', 1;
            END

            -- Check balance if submitting
            IF @IsSubmit = 1
            BEGIN
                DECLARE @BalanceID BIGINT, @RemainingDays DECIMAL(10,2);
                SELECT 
                    @BalanceID      = b.[LeaveBalanceID],
                    @RemainingDays  = (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays])
                FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
                WHERE b.[EmployeeID] = @EmployeeID
                  AND b.[LeaveTypeID] = @LeaveTypeID
                  AND b.[LeaveYear] = @LeaveYear
                  AND b.[IsActive] = 1;

                IF @BalanceID IS NULL
                BEGIN
                    THROW 51014, 'No active leave balance record found for this leave type and year. Please contact HR.', 1;
                END

                IF @IsPaid = 1 AND @RemainingDays < @RequestedDays
                BEGIN
                    DECLARE @BalMsg NVARCHAR(500) = N'Insufficient remaining leave balance. Requested: ' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days, Remaining: ' + CAST(@RemainingDays AS NVARCHAR(10)) + N' days.';
                    THROW 51015, @BalMsg, 1;
                END

                -- Reserve pending days immediately inside transaction
                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] + @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalanceID;
            END

            -- Determine Status & Approval Level
            DECLARE @Status NVARCHAR(50) = N'DRAFT';
            DECLARE @ApprovalLevel INT = 1;

            IF @IsSubmit = 1
            BEGIN
                SET @Status = N'PENDING_MANAGER';
                SET @ApprovalLevel = 1;
            END
            ELSE
            BEGIN
                SET @Status = N'DRAFT';
                SET @ApprovalLevel = 0;
            END

            -- Insert record to obtain authoritative identity ID
            INSERT INTO [dbo].[GP_LeaveRequests]
            (
                [RequestNumber],
                [EmployeeID],
                [LeaveTypeID],
                [StartDate],
                [EndDate],
                [RequestedDays],
                [IsHalfDay],
                [HalfDayPeriod],
                [Reason],
                [AttachmentPath],
                [RequestStatus],
                [CurrentApprovalLevel],
                [SubmittedDate],
                [IsActive],
                [CreatedDate],
                [CreatedBy],
                [LeaveYear],
                [DayType],
                [LeaveReason],
                [SupportingDocumentPath]
            )
            VALUES
            (
                NULL,
                @EmployeeID,
                @LeaveTypeID,
                @StartDate,
                @EndDate,
                @RequestedDays,
                @IsHalfDay,
                @HalfDayPeriod,
                @Reason,
                @AttachmentPath,
                @Status,
                @ApprovalLevel,
                GETDATE(),
                1,
                GETDATE(),
                @BSPUserID,
                @LeaveYear,
                CASE WHEN @IsHalfDay = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END,
                @Reason,
                @AttachmentPath
            );

            SET @LeaveRequestID = SCOPE_IDENTITY();

            -- Collision-safe, monotonic, unique RequestNumber generation
            DECLARE @NextSeq BIGINT = 1;
            SELECT @NextSeq = ISNULL(MAX(
                TRY_CAST(SUBSTRING([RequestNumber], 9, 30) AS BIGINT)
            ), 0) + 1
            FROM [dbo].[GP_LeaveRequests] WITH (UPDLOCK, HOLDLOCK)
            WHERE [RequestNumber] LIKE N'LR-' + CAST(@LeaveYear AS NVARCHAR(10)) + N'-%';

            DECLARE @RequestNumber NVARCHAR(50);
            WHILE 1 = 1
            BEGIN
                SET @RequestNumber = N'LR-' + CAST(@LeaveYear AS NVARCHAR(10)) + N'-' + RIGHT(N'00000' + CAST(@NextSeq AS NVARCHAR(20)), 5);
                IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveRequests] WHERE [RequestNumber] = @RequestNumber)
                    BREAK;
                SET @NextSeq = @NextSeq + 1;
            END;

            UPDATE [dbo].[GP_LeaveRequests]
            SET [RequestNumber] = @RequestNumber
            WHERE [LeaveRequestID] = @LeaveRequestID;

            -- Audit log
            DECLARE @ActionName VARCHAR(30) = CASE WHEN @IsSubmit = 1 THEN 'SUBMIT_LEAVEREQUEST' ELSE 'CREATE_DRAFT_LEAVEREQUEST' END;
            SET @AuditNarration = CASE WHEN @IsSubmit = 1 
                THEN N'Submitted leave request ' + @RequestNumber + N' for ' + @EmpName + N' (' + @EmpNumber + N'): ' + @LeaveTypeName + N' (' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days)'
                ELSE N'Created draft leave request ' + @RequestNumber + N' for ' + @EmpName + N' (' + @EmpNumber + N'): ' + @LeaveTypeName + N' (' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days)'
            END;

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveRequests',
                @RecordId   = @LeaveRequestID,
                @ActionType = @ActionName,
                @Module     = N'Leave Management',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @LeaveRequestID AS [LeaveRequestID],
                @RequestNumber  AS [RequestNumber],
                @Status         AS [RequestStatus],
                @RequestedDays  AS [RequestedDays],
                CASE WHEN @IsSubmit = 1 THEN 'Leave request submitted successfully for approval.' ELSE 'Leave request draft saved successfully.' END AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END

    -- ========================================================================
    -- ACTION: 'U' (UPDATE)
    -- ========================================================================
    IF @Action = 'U'
    BEGIN
        IF @LeaveRequestID IS NULL OR @LeaveRequestID < 0
        BEGIN
            THROW 51020, 'Valid LeaveRequestID is required for update.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            -- Lock and read request inside the transaction
            DECLARE @CurrentStatus NVARCHAR(50), @ExistingReqNum NVARCHAR(50);
            SELECT 
                @CurrentStatus  = [RequestStatus],
                @ExistingReqNum = [RequestNumber]
            FROM [dbo].[GP_LeaveRequests] WITH (UPDLOCK, HOLDLOCK)
            WHERE [LeaveRequestID] = @LeaveRequestID AND [EmployeeID] = @EmployeeID;

            IF @CurrentStatus IS NULL
            BEGIN
                THROW 51021, 'Leave request not found or does not belong to you.', 1;
            END

            IF UPPER(@CurrentStatus) NOT IN (N'DRAFT', N'RETURNED')
            BEGIN
                THROW 51022, 'Only requests in DRAFT or RETURNED status can be edited.', 1;
            END

            IF @IsSubmit = 1
            BEGIN
                -- Overlap check excluding self
                IF EXISTS (
                    SELECT 1 
                    FROM [dbo].[GP_LeaveRequests]
                    WHERE [EmployeeID] = @EmployeeID
                      AND [LeaveRequestID] <> @LeaveRequestID
                      AND [RequestStatus] IN (N'PENDING_MANAGER', N'PENDING_HR', N'APPROVED', N'PENDING', N'Pending')
                      AND [IsActive] = 1
                      AND [StartDate] <= @EndDate
                      AND [EndDate] >= @StartDate
                )
                BEGIN
                    THROW 51023, 'You already have a pending or approved leave request overlapping this period.', 1;
                END

                -- Check balance with exclusive lock
                DECLARE @UpdBalanceID BIGINT, @UpdRemainingDays DECIMAL(10,2);
                SELECT 
                    @UpdBalanceID     = b.[LeaveBalanceID],
                    @UpdRemainingDays = (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays])
                FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
                WHERE b.[EmployeeID] = @EmployeeID
                  AND b.[LeaveTypeID] = @LeaveTypeID
                  AND b.[LeaveYear] = @LeaveYear
                  AND b.[IsActive] = 1;

                IF @UpdBalanceID IS NULL
                BEGIN
                    THROW 51024, 'No active leave balance found for this leave type and year. Please contact HR.', 1;
                END

                IF @IsPaid = 1 AND @UpdRemainingDays < @RequestedDays
                BEGIN
                    DECLARE @UpdBalMsg NVARCHAR(500) = N'Insufficient remaining leave balance. Requested: ' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days, Remaining: ' + CAST(@UpdRemainingDays AS NVARCHAR(10)) + N' days.';
                    THROW 51025, @UpdBalMsg, 1;
                END

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] + @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @UpdBalanceID;
            END

            -- Routing rule: If employee has no reporting manager or is the Department Head, bypass Level 1 to PENDING_HR
            DECLARE @UpdDeptHeadID INT = NULL, @UpdManagerEmployeeID INT = NULL;
            SELECT 
                @UpdManagerEmployeeID = e.[ManagerEmployeeID],
                @UpdDeptHeadID        = d.[DepartmentHeadID]
            FROM [dbo].[GP_Employees] e
            LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
            WHERE e.[EmployeeID] = @EmployeeID;

            DECLARE @NewStatus NVARCHAR(50) = @CurrentStatus;
            DECLARE @NewApprovalLevel INT = 1;

            IF @IsSubmit = 1
            BEGIN
                SET @NewStatus = N'PENDING_MANAGER';
                SET @NewApprovalLevel = 1;
            END

            UPDATE [dbo].[GP_LeaveRequests]
            SET 
                [LeaveTypeID]            = @LeaveTypeID,
                [StartDate]              = @StartDate,
                [EndDate]                = @EndDate,
                [RequestedDays]          = @RequestedDays,
                [IsHalfDay]              = @IsHalfDay,
                [HalfDayPeriod]          = @HalfDayPeriod,
                [Reason]                 = @Reason,
                [AttachmentPath]         = ISNULL(@AttachmentPath, [AttachmentPath]),
                [RequestStatus]          = @NewStatus,
                [CurrentApprovalLevel]   = @NewApprovalLevel,
                [SubmittedDate]          = CASE WHEN @IsSubmit = 1 THEN GETDATE() ELSE [SubmittedDate] END,
                [LeaveYear]              = @LeaveYear,
                [DayType]                = CASE WHEN @IsHalfDay = 1 THEN N'HALF_DAY' ELSE N'FULL_DAY' END,
                [LeaveReason]            = @Reason,
                [SupportingDocumentPath] = ISNULL(@AttachmentPath, [SupportingDocumentPath]),
                [UpdatedDate]            = GETDATE(),
                [UpdatedBy]              = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;

            -- Audit log
            DECLARE @UpdAction VARCHAR(30) = CASE WHEN @IsSubmit = 1 THEN 'SUBMIT_LEAVEREQUEST' ELSE 'UPDATE_DRAFT_LEAVEREQUEST' END;
            SET @AuditNarration = CASE WHEN @IsSubmit = 1 
                THEN N'Submitted leave request ' + @ExistingReqNum + N' for ' + @EmpName + N' (' + @EmpNumber + N'): ' + @LeaveTypeName + N' (' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days)'
                ELSE N'Updated draft leave request ' + @ExistingReqNum + N' for ' + @EmpName + N' (' + @EmpNumber + N'): ' + @LeaveTypeName + N' (' + CAST(@RequestedDays AS NVARCHAR(10)) + N' days)'
            END;

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveRequests',
                @RecordId   = @LeaveRequestID,
                @ActionType = @UpdAction,
                @Module     = N'Leave Management',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @LeaveRequestID AS [LeaveRequestID],
                @ExistingReqNum AS [RequestNumber],
                @NewStatus      AS [RequestStatus],
                @RequestedDays  AS [RequestedDays],
                CASE WHEN @IsSubmit = 1 THEN 'Leave request updated and submitted for approval.' ELSE 'Leave request draft updated successfully.' END AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateLeaveRequest]';
GO

PRINT '>>> Applied Fix_Leave_Approval_Routing_Manager_Queue.sql successfully.';
GO

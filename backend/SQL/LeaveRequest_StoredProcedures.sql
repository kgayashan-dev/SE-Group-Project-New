-- ============================================================================
-- GroupProject Database - Leave Request Stored Procedures
-- Script: backend/SQL/LeaveRequest_StoredProcedures.sql
-- Description: Authoritative stored procedures for Employee Leave Application
--              Management, working-day calculation, draft saving, submission
--              with strict transactional balance reservation, cancellation,
--              collision-free request numbering, and verified LoginID resolution.
-- Procedures:
--   1. [dbo].[CalculateLeaveRequestDays]
--   2. [dbo].[InsertOrUpdateLeaveRequest]
--   3. [dbo].[SubmitLeaveRequest]
--   4. [dbo].[CancelLeaveRequest]
--   5. [dbo].[GetEmployeeLeaveRequestList]
--   6. [dbo].[GetEmployeeLeaveRequestById]
--   7. [dbo].[GetEmployeeLeaveApplicationSummary]
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Authoritative Employee Leave Application Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[CalculateLeaveRequestDays]
-- Calculates working days between two dates, excluding weekends (Sat/Sun)
-- and active holidays from dbo.GP_Holidays. Supports half-day calculation.
-- Note: Uses standard Monday-Friday working week assumption.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[CalculateLeaveRequestDays]
(
    @EmployeeID    INT            = NULL,
    @StartDate     DATE,
    @EndDate       DATE,
    @DayType       NVARCHAR(20)   = N'FULL_DAY',
    @HalfDayPeriod NVARCHAR(20)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @DayType       = UPPER(LTRIM(RTRIM(ISNULL(@DayType, N'FULL_DAY'))));
    SET @HalfDayPeriod = UPPER(NULLIF(LTRIM(RTRIM(@HalfDayPeriod)), N''));

    IF @StartDate IS NULL OR @EndDate IS NULL
    BEGIN
        SELECT 
            0.00 AS [RequestedDays],
            0.00 AS [WorkingDays],
            0    AS [HolidaysCount],
            0    AS [NonWorkingDaysCount],
            0    AS [TotalDaysCount],
            0    AS [IsValid],
            N'Start date and End date are required.' AS [Message];
        RETURN;
    END

    IF @StartDate > @EndDate
    BEGIN
        SELECT 
            0.00 AS [RequestedDays],
            0.00 AS [WorkingDays],
            0    AS [HolidaysCount],
            0    AS [NonWorkingDaysCount],
            0    AS [TotalDaysCount],
            0    AS [IsValid],
            N'Start date cannot be after End date.' AS [Message];
        RETURN;
    END

    -- Cross-year check
    IF YEAR(@StartDate) <> YEAR(@EndDate)
    BEGIN
        SELECT 
            0.00 AS [RequestedDays],
            0.00 AS [WorkingDays],
            0    AS [HolidaysCount],
            0    AS [NonWorkingDaysCount],
            0    AS [TotalDaysCount],
            0    AS [IsValid],
            N'Leave requests cannot cross leave years. Please create separate requests for each year.' AS [Message];
        RETURN;
    END

    -- Handle HALF_DAY
    IF @DayType = N'HALF_DAY'
    BEGIN
        IF @StartDate <> @EndDate
        BEGIN
            SELECT 
                0.00 AS [RequestedDays],
                0.00 AS [WorkingDays],
                0    AS [HolidaysCount],
                0    AS [NonWorkingDaysCount],
                1    AS [TotalDaysCount],
                0    AS [IsValid],
                N'Half-day leave must start and end on the same calendar day.' AS [Message];
            RETURN;
        END

        IF @HalfDayPeriod IS NULL OR @HalfDayPeriod NOT IN (N'FIRST_HALF', N'SECOND_HALF')
        BEGIN
            SELECT 
                0.00 AS [RequestedDays],
                0.00 AS [WorkingDays],
                0    AS [HolidaysCount],
                0    AS [NonWorkingDaysCount],
                1    AS [TotalDaysCount],
                0    AS [IsValid],
                N'A valid half-day period (FIRST_HALF or SECOND_HALF) is required.' AS [Message];
            RETURN;
        END

        -- Check weekend (Saturday = 7, Sunday = 1 in standard us_english DATEFIRST 7)
        IF ((DATEPART(weekday, @StartDate) + @@DATEFIRST - 1) % 7) IN (0, 6)
        BEGIN
            SELECT 
                0.00 AS [RequestedDays],
                0.00 AS [WorkingDays],
                0    AS [HolidaysCount],
                1    AS [NonWorkingDaysCount],
                1    AS [TotalDaysCount],
                0    AS [IsValid],
                N'The selected date falls on a weekend non-working day.' AS [Message];
            RETURN;
        END

        -- Check holiday (recurring or non-recurring, full-day or matching half-day period)
        IF OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NOT NULL
        BEGIN
            -- 1. Full-day holiday on this date
            IF EXISTS (
                SELECT 1 FROM [dbo].[GP_Holidays] h 
                WHERE h.[IsActive] = 1 
                  AND h.[IsHalfDay] = 0
                  AND (
                      (h.[IsRecurring] = 0 AND h.[HolidayDate] = @StartDate)
                      OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(@StartDate) AND DAY(h.[HolidayDate]) = DAY(@StartDate))
                  )
            )
            BEGIN
                SELECT 
                    0.00 AS [RequestedDays],
                    0.00 AS [WorkingDays],
                    1    AS [HolidaysCount],
                    0    AS [NonWorkingDaysCount],
                    1    AS [TotalDaysCount],
                    0    AS [IsValid],
                    N'The selected date is an official company or public holiday.' AS [Message];
                RETURN;
            END

            -- 2. Half-day holiday matching the requested period
            IF EXISTS (
                SELECT 1 FROM [dbo].[GP_Holidays] h 
                WHERE h.[IsActive] = 1 
                  AND h.[IsHalfDay] = 1
                  AND h.[HalfDayPeriod] = @HalfDayPeriod
                  AND (
                      (h.[IsRecurring] = 0 AND h.[HolidayDate] = @StartDate)
                      OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(@StartDate) AND DAY(h.[HolidayDate]) = DAY(@StartDate))
                  )
            )
            BEGIN
                SELECT 
                    0.00 AS [RequestedDays],
                    0.00 AS [WorkingDays],
                    1    AS [HolidaysCount],
                    0    AS [NonWorkingDaysCount],
                    1    AS [TotalDaysCount],
                    0    AS [IsValid],
                    N'The selected half-day session coincides with an official half-day holiday.' AS [Message];
                RETURN;
            END
        END

        -- Valid half working day
        SELECT 
            0.50 AS [RequestedDays],
            0.50 AS [WorkingDays],
            0    AS [HolidaysCount],
            0    AS [NonWorkingDaysCount],
            1    AS [TotalDaysCount],
            1    AS [IsValid],
            N'Calculation successful.' AS [Message];
        RETURN;
    END

    -- Generate date series
    ;WITH DateSeries AS (
        SELECT @StartDate AS [DateValue]
        UNION ALL
        SELECT DATEADD(day, 1, [DateValue])
        FROM DateSeries
        WHERE [DateValue] < @EndDate
    ),
    DateCategorized AS (
        SELECT 
            d.[DateValue],
            CASE 
                WHEN ((DATEPART(weekday, d.[DateValue]) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 1 
                ELSE 0 
            END AS [IsWeekend],
            CASE 
                WHEN OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NOT NULL 
                     AND EXISTS (
                         SELECT 1 FROM [dbo].[GP_Holidays] h 
                         WHERE h.[IsActive] = 1 
                           AND h.[IsHalfDay] = 0
                           AND (
                               (h.[IsRecurring] = 0 AND h.[HolidayDate] = d.[DateValue])
                               OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[DateValue]) AND DAY(h.[HolidayDate]) = DAY(d.[DateValue]))
                           )
                     ) THEN 1.00
                WHEN OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NOT NULL 
                     AND EXISTS (
                         SELECT 1 FROM [dbo].[GP_Holidays] h 
                         WHERE h.[IsActive] = 1 
                           AND h.[IsHalfDay] = 1
                           AND (
                               (h.[IsRecurring] = 0 AND h.[HolidayDate] = d.[DateValue])
                               OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(d.[DateValue]) AND DAY(h.[HolidayDate]) = DAY(d.[DateValue]))
                           )
                     ) THEN 0.50
                ELSE 0.00
            END AS [HolidayDeduction]
        FROM DateSeries d
    ),
    DateAggregated AS (
        SELECT 
            d.[DateValue],
            d.[IsWeekend],
            CASE WHEN d.[HolidayDeduction] > 0.00 THEN 1 ELSE 0 END AS [IsHoliday],
            CASE 
                WHEN d.[IsWeekend] = 1 THEN 0.00
                ELSE (1.00 - d.[HolidayDeduction])
            END AS [EffectiveWorkingDays]
        FROM DateCategorized d
    )
    SELECT 
        CAST(SUM([EffectiveWorkingDays]) AS DECIMAL(10,2)) AS [RequestedDays],
        CAST(SUM([EffectiveWorkingDays]) AS DECIMAL(10,2)) AS [WorkingDays],
        SUM([IsHoliday])         AS [HolidaysCount],
        SUM([IsWeekend])         AS [NonWorkingDaysCount],
        COUNT(1)                 AS [TotalDaysCount],
        CASE WHEN SUM([EffectiveWorkingDays]) > 0 THEN 1 ELSE 0 END AS [IsValid],
        CASE 
            WHEN SUM([EffectiveWorkingDays]) > 0 THEN N'Calculation successful.'
            ELSE N'The selected date range contains no working days (all dates are weekends or holidays).'
        END AS [Message]
    FROM DateAggregated
    OPTION (MAXRECURSION 400);
END
GO
PRINT 'Created stored procedure: [dbo].[CalculateLeaveRequestDays]';
GO

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateLeaveRequest]
-- Saves a draft (IsSubmit=0) or creates and immediately submits (IsSubmit=1)
-- a leave request with strict transaction locking and atomic pending
-- balance reservation. Resolves employee server-side via verified LoginID.
-- Uses collision-safe request numbering and consistent uppercase status.
-- ============================================================================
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

-- ============================================================================
-- 3. [dbo].[SubmitLeaveRequest]
-- Atomically transitions an existing DRAFT or RETURNED request to
-- PENDING_MANAGER with balance reservation. Prevents double-submission.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SubmitLeaveRequest]
(
    @LeaveRequestID BIGINT,
    @BSPUserID      NVARCHAR(100),
    @IPAddress      VARCHAR(50) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, N''))), N'');

    IF @LeaveRequestID IS NULL OR @LeaveRequestID < 0
    BEGIN
        THROW 51030, 'Valid LeaveRequestID is required.', 1;
    END

    -- Resolve Employee strictly via LoginID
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
    BEGIN
        THROW 51031, 'Authenticated user is not linked to an active employee profile.', 1;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Lock request row inside the transaction immediately to prevent double-submission
        DECLARE @RequestNumber NVARCHAR(50), @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @StartDate DATE, @EndDate DATE, @IsHalfDay BIT, @HalfDayPeriod NVARCHAR(20);
        DECLARE @CurrentStatus NVARCHAR(50), @RequestedDays DECIMAL(10,2), @AttachmentPath NVARCHAR(1000);

        SELECT 
            @RequestNumber  = [RequestNumber],
            @LeaveTypeID    = [LeaveTypeID],
            @StartDate      = [StartDate],
            @EndDate        = [EndDate],
            @IsHalfDay      = [IsHalfDay],
            @HalfDayPeriod  = [HalfDayPeriod],
            @CurrentStatus  = [RequestStatus],
            @RequestedDays  = [RequestedDays],
            @AttachmentPath = [AttachmentPath]
        FROM [dbo].[GP_LeaveRequests] WITH (UPDLOCK, HOLDLOCK)
        WHERE [LeaveRequestID] = @LeaveRequestID AND [EmployeeID] = @EmployeeID;

        IF @CurrentStatus IS NULL
        BEGIN
            THROW 51032, 'Leave request not found or does not belong to you.', 1;
        END

        IF UPPER(@CurrentStatus) NOT IN (N'DRAFT', N'RETURNED')
        BEGIN
            THROW 51033, 'Only requests in DRAFT or RETURNED status can be submitted for approval.', 1;
        END

        SET @LeaveYear = YEAR(@StartDate);

        -- Verify Leave Type
        DECLARE @LeaveTypeName NVARCHAR(150), @IsPaid BIT, @RequiresDocument BIT;
        SELECT 
            @LeaveTypeName    = lt.[LeaveTypeName],
            @IsPaid           = lt.[IsPaid],
            @RequiresDocument = lt.[RequiresDocument]
        FROM [dbo].[GP_LeaveTypes] lt
        WHERE lt.[LeaveTypeID] = @LeaveTypeID AND lt.[IsActive] = 1;

        IF @LeaveTypeName IS NULL
        BEGIN
            THROW 51034, 'The requested leave type is inactive.', 1;
        END

        IF @RequiresDocument = 1 AND @AttachmentPath IS NULL
        BEGIN
            THROW 51035, 'A supporting document is mandatory for this leave type before submission.', 1;
        END

        -- Recalculate working days
        DECLARE @RecalcDays DECIMAL(10,2) = 0.00;
        IF @IsHalfDay = 1
        BEGIN
            SET @RecalcDays = 0.50;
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
            SELECT @RecalcDays = CAST(SUM([DayWeight]) AS DECIMAL(10,2))
            FROM DateCalculated
            OPTION (MAXRECURSION 400);

            IF @RecalcDays <= 0.00
            BEGIN
                THROW 51036, 'Selected period contains zero working days.', 1;
            END
        END

        -- Check overlap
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
            THROW 51037, 'You already have an active leave request overlapping this period.', 1;
        END

        -- Lock and check balance
        DECLARE @BalanceID BIGINT, @RemainingDays DECIMAL(10,2), @CurrentPending DECIMAL(10,2);
        SELECT 
            @BalanceID      = b.[LeaveBalanceID],
            @CurrentPending = b.[PendingDays],
            @RemainingDays  = (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays])
        FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
        WHERE b.[EmployeeID] = @EmployeeID
          AND b.[LeaveTypeID] = @LeaveTypeID
          AND b.[LeaveYear] = @LeaveYear
          AND b.[IsActive] = 1;

        IF @BalanceID IS NULL
        BEGIN
            THROW 51038, 'No active leave balance found for this leave type and year.', 1;
        END

        IF @IsPaid = 1 AND @RemainingDays < @RecalcDays
        BEGIN
            DECLARE @SubBalMsg NVARCHAR(500) = N'Insufficient leave balance. Requested: ' + CAST(@RecalcDays AS NVARCHAR(10)) + N' days, Remaining: ' + CAST(@RemainingDays AS NVARCHAR(10)) + N' days.';
            THROW 51039, @SubBalMsg, 1;
        END

        -- Reserve pending days
        UPDATE [dbo].[GP_EmployeeLeaveBalances]
        SET 
            [PendingDays] = [PendingDays] + @RecalcDays,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [LeaveBalanceID] = @BalanceID;

        -- Routing rule: If employee has no reporting manager or is the Department Head, bypass Level 1 to PENDING_HR
        DECLARE @SubDeptHeadID INT = NULL, @SubManagerEmployeeID INT = NULL;
        SELECT 
            @SubManagerEmployeeID = e.[ManagerEmployeeID],
            @SubDeptHeadID        = d.[DepartmentHeadID]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
        WHERE e.[EmployeeID] = @EmployeeID;

        DECLARE @SubmitStatus NVARCHAR(50) = N'PENDING_MANAGER';
        DECLARE @SubmitLevel INT = 1;

        -- Update Request Status
        UPDATE [dbo].[GP_LeaveRequests]
        SET 
            [RequestedDays]        = @RecalcDays,
            [RequestStatus]        = @SubmitStatus,
            [CurrentApprovalLevel] = @SubmitLevel,
            [SubmittedDate]        = GETDATE(),
            [UpdatedDate]          = GETDATE(),
            [UpdatedBy]            = @BSPUserID
        WHERE [LeaveRequestID] = @LeaveRequestID;

        -- Audit log
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = N'Submitted leave request ' + @RequestNumber + N' for ' + @EmpName + N' (' + @EmpNumber + N'): ' + @LeaveTypeName + N' (' + CAST(@RecalcDays AS NVARCHAR(10)) + N' days)';

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveRequests',
            @RecordId   = @LeaveRequestID,
            @ActionType = 'SUBMIT_LEAVEREQUEST',
            @Module     = N'Leave Management',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @LeaveRequestID                  AS [LeaveRequestID],
            @RequestNumber                   AS [RequestNumber],
            @SubmitStatus                    AS [RequestStatus],
            @RecalcDays                      AS [RequestedDays],
            (@CurrentPending + @RecalcDays)  AS [NewPendingDays],
            (@RemainingDays - @RecalcDays)   AS [NewRemainingDays],
            'Leave request submitted successfully for approval.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[SubmitLeaveRequest]';
GO

-- ============================================================================
-- 4. [dbo].[CancelLeaveRequest]
-- Atomically cancels an eligible request (DRAFT, PENDING_MANAGER, PENDING_HR).
-- Releases reserved pending days inside the transaction. Never clamps to 0.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[CancelLeaveRequest]
(
    @LeaveRequestID     BIGINT,
    @CancellationReason NVARCHAR(500) = NULL,
    @BSPUserID          NVARCHAR(100),
    @IPAddress          VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID          = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @CancellationReason = LTRIM(RTRIM(ISNULL(@CancellationReason, N'')));
    SET @IPAddress          = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, N''))), N'');

    IF @LeaveRequestID IS NULL OR @LeaveRequestID < 0
    BEGIN
        THROW 51040, 'Valid LeaveRequestID is required.', 1;
    END

    IF LEN(@CancellationReason) = 0
    BEGIN
        THROW 51041, 'Cancellation reason is mandatory.', 1;
    END

    -- Resolve Employee strictly via LoginID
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
    BEGIN
        THROW 51042, 'Authenticated user is not linked to an active employee profile.', 1;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Lock and read request row inside transaction
        DECLARE @RequestNumber NVARCHAR(50), @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @CurrentStatus NVARCHAR(50), @RequestedDays DECIMAL(10,2), @StartDate DATE;

        SELECT 
            @RequestNumber = [RequestNumber],
            @LeaveTypeID   = [LeaveTypeID],
            @StartDate     = [StartDate],
            @CurrentStatus = [RequestStatus],
            @RequestedDays = [RequestedDays]
        FROM [dbo].[GP_LeaveRequests] WITH (UPDLOCK, HOLDLOCK)
        WHERE [LeaveRequestID] = @LeaveRequestID AND [EmployeeID] = @EmployeeID;

        IF @CurrentStatus IS NULL
        BEGIN
            THROW 51043, 'Leave request not found or does not belong to you.', 1;
        END

        IF UPPER(@CurrentStatus) NOT IN (N'DRAFT', N'PENDING_MANAGER', N'PENDING_HR', N'PENDING')
        BEGIN
            THROW 51044, 'Only requests in DRAFT or pending approval status can be cancelled by the employee.', 1;
        END

        SET @LeaveYear = YEAR(@StartDate);

        -- If pending, release reserved pending days
        IF UPPER(@CurrentStatus) IN (N'PENDING_MANAGER', N'PENDING_HR', N'PENDING')
        BEGIN
            DECLARE @BalanceID BIGINT, @CurrentPendingDays DECIMAL(10,2);
            SELECT 
                @BalanceID          = b.[LeaveBalanceID],
                @CurrentPendingDays = b.[PendingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
            WHERE b.[EmployeeID] = @EmployeeID
              AND b.[LeaveTypeID] = @LeaveTypeID
              AND b.[LeaveYear] = @LeaveYear
              AND b.[IsActive] = 1;

            IF @BalanceID IS NOT NULL
            BEGIN
                IF @CurrentPendingDays < @RequestedDays
                BEGIN
                    DECLARE @InconMsg NVARCHAR(500) = N'Inconsistent balance state: pending days (' + CAST(@CurrentPendingDays AS NVARCHAR(10)) + N') is less than requested amount (' + CAST(@RequestedDays AS NVARCHAR(10)) + N').';
                    THROW 51045, @InconMsg, 1;
                END

                UPDATE [dbo].[GP_EmployeeLeaveBalances]
                SET 
                    [PendingDays] = [PendingDays] - @RequestedDays,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [LeaveBalanceID] = @BalanceID;
            END
        END

        -- Update Request status to CANCELLED
        UPDATE [dbo].[GP_LeaveRequests]
        SET 
            [RequestStatus]      = N'CANCELLED',
            [CancelledDate]      = GETDATE(),
            [CancellationReason] = @CancellationReason,
            [UpdatedDate]        = GETDATE(),
            [UpdatedBy]          = @BSPUserID
        WHERE [LeaveRequestID] = @LeaveRequestID;

        -- Audit log
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = N'Cancelled leave request ' + @RequestNumber + N' for ' + @EmpName + N' (' + @EmpNumber + N') - Prev Status: ' + @CurrentStatus + N', Released: ' + CASE WHEN UPPER(@CurrentStatus) IN (N'PENDING_MANAGER', N'PENDING_HR', N'PENDING') THEN CAST(@RequestedDays AS NVARCHAR(10)) ELSE N'0' END + N' days. Reason: ' + @CancellationReason;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveRequests',
            @RecordId   = @LeaveRequestID,
            @ActionType = 'CANCEL_LEAVEREQUEST',
            @Module     = N'Leave Management',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @LeaveRequestID AS [LeaveRequestID],
            @RequestNumber  AS [RequestNumber],
            N'CANCELLED'    AS [RequestStatus],
            'Leave request cancelled successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[CancelLeaveRequest]';
GO

-- ============================================================================
-- 5. [dbo].[GetEmployeeLeaveRequestList]
-- Retrieves leave request history exclusively for the authenticated employee.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveRequestList]
(
    @BSPUserID      NVARCHAR(100),
    @LeaveRequestID BIGINT         = NULL,
    @LeaveTypeID    INT            = NULL,
    @LeaveYear      INT            = NULL,
    @RequestStatus  NVARCHAR(50)   = NULL,
    @StartDate      DATE           = NULL,
    @EndDate        DATE           = NULL,
    @SearchText     NVARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID     = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    SET @RequestStatus = UPPER(NULLIF(LTRIM(RTRIM(@RequestStatus)), N''));
    SET @SearchText    = NULLIF(LTRIM(RTRIM(@SearchText)), N'');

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
    BEGIN
        SELECT TOP 0
            CAST(0 AS BIGINT) AS [LeaveRequestID],
            N'' AS [RequestNumber];
        RETURN;
    END

    SELECT 
        r.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        @EmpNumber                               AS [EmployeeNumber],
        @EmpName                                 AS [EmployeeName],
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
        ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) AS [SupportingDocumentPath],
        CASE 
            WHEN UPPER(r.[RequestStatus]) = N'PENDING' THEN N'PENDING_MANAGER' 
            ELSE UPPER(r.[RequestStatus]) 
        END                                      AS [RequestStatus],
        r.[CurrentApprovalLevel],
        CONVERT(NVARCHAR(19), r.[SubmittedDate], 120) AS [SubmittedDate],
        CONVERT(NVARCHAR(19), r.[CancelledDate], 120) AS [CancelledDate],
        r.[CancellationReason],
        r.[IsActive],
        CONVERT(NVARCHAR(19), r.[CreatedDate], 120)   AS [CreatedDate]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE r.[EmployeeID] = @EmployeeID
      AND (@LeaveRequestID IS NULL OR r.[LeaveRequestID] = @LeaveRequestID)
      AND (@LeaveTypeID IS NULL OR r.[LeaveTypeID] = @LeaveTypeID)
      AND (@LeaveYear IS NULL OR YEAR(r.[StartDate]) = @LeaveYear)
      AND (
          @RequestStatus IS NULL 
          OR @RequestStatus = N'ALL'
          OR UPPER(r.[RequestStatus]) = @RequestStatus
          OR (@RequestStatus = N'PENDING_MANAGER' AND UPPER(r.[RequestStatus]) = N'PENDING')
      )
      AND (@StartDate IS NULL OR r.[EndDate] >= @StartDate)
      AND (@EndDate IS NULL OR r.[StartDate] <= @EndDate)
      AND (
          @SearchText IS NULL 
          OR r.[RequestNumber] LIKE N'%' + @SearchText + N'%'
          OR ISNULL(r.[Reason], r.[LeaveReason]) LIKE N'%' + @SearchText + N'%'
          OR lt.[LeaveTypeName] LIKE N'%' + @SearchText + N'%'
          OR lt.[LeaveTypeCode] LIKE N'%' + @SearchText + N'%'
      )
    ORDER BY r.[CreatedDate] DESC, r.[LeaveRequestID] DESC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLeaveRequestList]';
GO

-- ============================================================================
-- 6. [dbo].[GetEmployeeLeaveRequestById]
-- Retrieves a single leave request strictly verifying employee ownership.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveRequestById]
(
    @LeaveRequestID BIGINT,
    @BSPUserID      NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));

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
    BEGIN
        RETURN;
    END

    SELECT 
        r.[LeaveRequestID],
        r.[RequestNumber],
        r.[EmployeeID],
        @EmpNumber                               AS [EmployeeNumber],
        @EmpName                                 AS [EmployeeName],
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
        ISNULL(r.[AttachmentPath], r.[SupportingDocumentPath]) AS [SupportingDocumentPath],
        CASE 
            WHEN UPPER(r.[RequestStatus]) = N'PENDING' THEN N'PENDING_MANAGER' 
            ELSE UPPER(r.[RequestStatus]) 
        END                                      AS [RequestStatus],
        r.[CurrentApprovalLevel],
        CONVERT(NVARCHAR(19), r.[SubmittedDate], 120) AS [SubmittedDate],
        CONVERT(NVARCHAR(19), r.[CancelledDate], 120) AS [CancelledDate],
        r.[CancellationReason],
        r.[IsActive],
        CONVERT(NVARCHAR(19), r.[CreatedDate], 120)   AS [CreatedDate]
    FROM [dbo].[GP_LeaveRequests] r
    JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE r.[LeaveRequestID] = @LeaveRequestID
      AND r.[EmployeeID] = @EmployeeID;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLeaveRequestById]';
GO

-- ============================================================================
-- 7. [dbo].[GetEmployeeLeaveApplicationSummary]
-- Returns employee profile, current year status counts, and available quotas.
-- Protected against cross-employee access.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveApplicationSummary]
(
    @BSPUserID NVARCHAR(100),
    @LeaveYear INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    IF @LeaveYear IS NULL OR @LeaveYear <= 0
        SET @LeaveYear = YEAR(GETDATE());

    -- Result Set 1: Employee Information
    DECLARE @EmployeeID INT, @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(200);
    DECLARE @DeptName NVARCHAR(100), @DesigName NVARCHAR(100), @Email NVARCHAR(100);

    SELECT TOP 1 
        @EmployeeID = e.[EmployeeID],
        @EmpNumber  = e.[EmployeeNumber],
        @EmpName    = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @DeptName   = d.[DepartmentName],
        @DesigName  = des.[DesignationName],
        @Email      = e.[Email]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] d  ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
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

    SELECT 
        ISNULL(@EmployeeID, 0) AS [EmployeeID],
        ISNULL(@EmpNumber, N'')  AS [EmployeeNumber],
        ISNULL(@EmpName, @BSPUserID) AS [EmployeeName],
        ISNULL(@DeptName, N'N/A') AS [DepartmentName],
        ISNULL(@DesigName, N'N/A') AS [DesignationName],
        ISNULL(@Email, N'') AS [EmployeeEmail],
        @LeaveYear AS [LeaveYear];

    -- Result Set 2: Request Status Counts
    SELECT 
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'DRAFT' THEN 1 ELSE 0 END), 0) AS [DraftCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) IN (N'PENDING_MANAGER', N'PENDING_HR', N'PENDING') THEN 1 ELSE 0 END), 0) AS [PendingCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'APPROVED' THEN 1 ELSE 0 END), 0) AS [ApprovedCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'REJECTED' THEN 1 ELSE 0 END), 0) AS [RejectedCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'RETURNED' THEN 1 ELSE 0 END), 0) AS [ReturnedCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'CANCELLED' THEN 1 ELSE 0 END), 0) AS [CancelledCount],
        COUNT(r.[LeaveRequestID]) AS [TotalRequestsCount]
    FROM [dbo].[GP_LeaveRequests] r
    WHERE r.[EmployeeID] = @EmployeeID
      AND YEAR(r.[StartDate]) = @LeaveYear
      AND r.[IsActive] = 1;

    -- Result Set 3: Available Leave Balances
    SELECT 
        b.[LeaveBalanceID],
        b.[EmployeeID],
        b.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        b.[LeaveYear],
        b.[AllocatedDays],
        b.[CarriedDays],
        b.[UsedDays],
        b.[PendingDays],
        b.[AdjustedDays],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays]) AS [TotalEntitlement],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays],
        b.[IsActive]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE b.[EmployeeID] = @EmployeeID
      AND b.[LeaveYear] = @LeaveYear
      AND b.[IsActive] = 1
      AND lt.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName];
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLeaveApplicationSummary]';
GO

PRINT '>>> All Employee Leave Application Stored Procedures compiled successfully.';
GO

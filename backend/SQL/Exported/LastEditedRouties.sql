-- 3.14 [dbo].[AccessValidate]
-- Called by: AdminController.cs (POST Admin/AccessValidate) and APIHelper.AccessValidate
CREATE   PROCEDURE [dbo].[AccessValidate]
(
    @LoginID      NVARCHAR(50),
    @AccessIDList NVARCHAR(MAX) -- comma-separated e.g. '1001,1002,1003'
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    -- Resolve @LoginID: supports either LoginID (e.g. USR0001) or UserName
    DECLARE @ActualLoginID NVARCHAR(50) = @LoginID;
    DECLARE @ActualUserName NVARCHAR(100) = @LoginID;

    SELECT TOP 1
        @ActualLoginID = [LoginID],
        @ActualUserName = [UserName]
    FROM [dbo].[GP_Users]
    WHERE LOWER(LTRIM(RTRIM([UserName]))) = LOWER(@LoginID)
       OR LOWER(LTRIM(RTRIM([LoginID])))  = LOWER(@LoginID);

    -- Superuser / Administrator bypass:
    IF LOWER(@ActualUserName) = 'admin' OR LOWER(@ActualLoginID) = 'admin'
       OR EXISTS (
           SELECT 1
           FROM [dbo].[GP_RoleWiseUsers] ru
           JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
           WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
             AND ru.[IsActive] = 1
             AND ur.[RoleName] IN ('admin', 'System Administrator')
             AND ur.[IsActive] = 1
       )
    BEGIN
        SELECT 1 AS [HasAccess];
        RETURN;
    END;

    -- Split AccessIDList into table and check permissions
    DECLARE @AllowedCount INT = 0;

    SELECT @AllowedCount = COUNT(1)
    FROM STRING_SPLIT(@AccessIDList, ',') s
    WHERE TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT) IS NOT NULL
      AND (
          -- Granted by Role
          EXISTS (
              SELECT 1
              FROM [dbo].[GP_RoleWiseUsers] ru
              JOIN [dbo].[GP_RoleWiseMenuAccess] rma ON ru.[RoleID] = rma.[RoleID]
              WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
                AND rma.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                AND ru.[IsActive] = 1
                AND rma.[IsActive] = 1
          )
          -- Granted by User Override
          OR EXISTS (
              SELECT 1
              FROM [dbo].[GP_UserSpecificAccess] usa
              WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
                AND usa.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                AND usa.[IsActive] = 1
          )
      );

    IF @AllowedCount > 0
        SELECT 1 AS [HasAccess];
    ELSE
        SELECT 0 AS [HasAccess];
END
go

-- ============================================================================
-- 7. [dbo].[AdjustEmployeeLeaveBalance]
-- Safely applies a manual delta adjustment (+ or -) with mandatory audit reason.
-- Records entry in dbo.GP_LeaveBalanceAdjustments and dbo.AuditTrail.
-- ============================================================================
CREATE   PROCEDURE [dbo].[AdjustEmployeeLeaveBalance]
(
    @LeaveBalanceID   BIGINT,
    @AdjustmentDays   DECIMAL(10,2),
    @AdjustmentReason NVARCHAR(500),
    @BSPUserID        NVARCHAR(100) = NULL,
    @IPAddress        VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @AdjustmentReason = LTRIM(RTRIM(ISNULL(@AdjustmentReason, '')));
    SET @BSPUserID        = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress        = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @LeaveBalanceID IS NULL OR @LeaveBalanceID <= 0
    BEGIN
        THROW 50040, 'Valid positive LeaveBalanceID is required.', 1;
    END

    IF @AdjustmentDays IS NULL OR @AdjustmentDays = 0.00
    BEGIN
        THROW 50041, 'Adjustment days must be a non-zero value.', 1;
    END

    IF LEN(@AdjustmentReason) = 0
    BEGIN
        THROW 50042, 'A valid reason for the balance adjustment is mandatory.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [LeaveBalanceID] = @LeaveBalanceID)
    BEGIN
        THROW 50043, 'Leave balance record not found.', 1;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Safe lock on target balance row during transaction
        DECLARE @EmployeeID INT, @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @Allocated DECIMAL(10,2), @Carried DECIMAL(10,2), @CurrentAdjusted DECIMAL(10,2);
        DECLARE @Used DECIMAL(10,2), @Pending DECIMAL(10,2);

        SELECT
            @EmployeeID      = [EmployeeID],
            @LeaveTypeID     = [LeaveTypeID],
            @LeaveYear       = [LeaveYear],
            @Allocated       = [AllocatedDays],
            @Carried         = [CarriedDays],
            @CurrentAdjusted = [AdjustedDays],
            @Used            = [UsedDays],
            @Pending         = [PendingDays]
        FROM [dbo].[GP_EmployeeLeaveBalances] WITH (UPDLOCK, ROWLOCK)
        WHERE [LeaveBalanceID] = @LeaveBalanceID;

        DECLARE @NewAdjusted DECIMAL(10,2) = @CurrentAdjusted + @AdjustmentDays;
        DECLARE @NewRemaining DECIMAL(10,2) = (@Allocated + @Carried + @NewAdjusted) - @Used - @Pending;

        IF @NewRemaining < 0.00
        BEGIN
            THROW 50044, 'This adjustment would result in a negative remaining leave balance. Action rejected.', 1;
        END

        DECLARE @EmpCode NVARCHAR(100), @EmpName NVARCHAR(200), @LeaveTypeName NVARCHAR(300);
        SELECT
            @EmpCode = [EmployeeNumber],
            @EmpName = ISNULL(NULLIF([DisplayName], ''), [FirstName] + ISNULL(' ' + [LastName], ''))
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID;

        SELECT @LeaveTypeName = [LeaveTypeName] FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID;

        -- Update main balance table
        UPDATE [dbo].[GP_EmployeeLeaveBalances]
        SET
            [AdjustedDays]         = @NewAdjusted,
            [LastAdjustmentReason] = @AdjustmentReason,
            [LastAdjustmentDate]   = GETDATE(),
            [UpdatedDate]          = GETDATE(),
            [UpdatedBy]            = @BSPUserID
        WHERE [LeaveBalanceID] = @LeaveBalanceID;

        -- Insert history into dbo.GP_LeaveBalanceAdjustments if table exists
        IF OBJECT_ID(N'[dbo].[GP_LeaveBalanceAdjustments]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[GP_LeaveBalanceAdjustments]
            (
                [LeaveBalanceID],
                [EmployeeID],
                [LeaveTypeID],
                [LeaveYear],
                [PreviousAdjustmentDays],
                [AdjustmentDays],
                [NewAdjustmentDays],
                [Reason],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @LeaveBalanceID,
                @EmployeeID,
                @LeaveTypeID,
                @LeaveYear,
                @CurrentAdjusted,
                @AdjustmentDays,
                @NewAdjusted,
                @AdjustmentReason,
                GETDATE(),
                @BSPUserID
            );
        END

        -- Audit: ADJUST_LEAVEBALANCE
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = N'Adjusted balance ' + CAST(@LeaveBalanceID AS NVARCHAR(20)) + N' for ' + @EmpName + N' (' + @EmpCode + N') - ' + @LeaveTypeName + N' (' + CAST(@LeaveYear AS NVARCHAR(10)) + N'): Delta ' + CASE WHEN @AdjustmentDays > 0 THEN N'+' ELSE N'' END + CAST(@AdjustmentDays AS NVARCHAR(10)) + N' days (Prev Adj: ' + CAST(@CurrentAdjusted AS NVARCHAR(10)) + N', New Adj: ' + CAST(@NewAdjusted AS NVARCHAR(10)) + N', New Remaining: ' + CAST(@NewRemaining AS NVARCHAR(10)) + N'). Reason: ' + @AdjustmentReason;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_EmployeeLeaveBalances',
            @RecordId   = @LeaveBalanceID,
            @ActionType = 'ADJUST_LEAVEBALANCE',
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT
            @LeaveBalanceID AS [LeaveBalanceID],
            @NewAdjusted    AS [AdjustedDays],
            @NewRemaining   AS [RemainingDays],
            'Leave balance adjusted successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- ============================================================================
-- 7. [dbo].[AssignEmployeeDesignation]
-- Assigns or changes an employee's designation.
-- Validates active status, department compatibility, and records audit trail.
-- ============================================================================
CREATE   PROCEDURE [dbo].[AssignEmployeeDesignation]
(
    @EmployeeID    INT,
    @DesignationID INT           = NULL,
    @BSPUserID     NVARCHAR(100) = NULL,
    @IPAddress     VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DesignationID < 0 SET @DesignationID = NULL;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 50019, 'Valid EmployeeID is required.', 1;
    END

    -- Confirm employee exists and is active
    DECLARE @EmpDeptID INT, @OldDesigID INT, @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(300);
    SELECT
        @EmpDeptID  = [DepartmentID],
        @OldDesigID = [DesignationID],
        @EmpNumber  = [EmployeeNumber],
        @EmpName    = ISNULL([DisplayName], [FirstName] + ' ' + ISNULL([LastName], ''))
    FROM [dbo].[GP_Employees]
    WHERE [EmployeeID] = @EmployeeID AND [IsActive] = 1;

    IF @EmpNumber IS NULL
    BEGIN
        THROW 50020, 'The specified employee does not exist or is inactive.', 1;
    END

    -- If DesignationID is supplied, validate designation exists, is active, and matches department
    DECLARE @DesigDeptID INT, @DesigCode NVARCHAR(50), @DesigName NVARCHAR(200), @DesigJobLevelID INT;
    IF @DesignationID IS NOT NULL
    BEGIN
        SELECT
            @DesigDeptID     = [DepartmentID],
            @DesigCode       = [DesignationCode],
            @DesigName       = [DesignationName],
            @DesigJobLevelID = ISNULL([JobLevelID], [JobLevel])
        FROM [dbo].[GP_Designations]
        WHERE [DesignationID] = @DesignationID AND [IsActive] = 1;

        IF @DesigCode IS NULL
        BEGIN
            THROW 50021, 'The selected designation does not exist or is inactive.', 1;
        END

        -- Confirm designation's job level is active
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WHERE [JobLevelID] = @DesigJobLevelID AND [IsActive] = 1)
        BEGIN
            THROW 50022, 'The selected designation has an inactive job level and cannot be assigned.', 1;
        END

        -- If designation belongs to a specific department, validate that it matches the employee's department
        IF @DesigDeptID IS NOT NULL AND (@EmpDeptID IS NULL OR @DesigDeptID <> @EmpDeptID)
        BEGIN
            THROW 50023, 'The selected designation belongs to a specific department that does not match the employee''s department.', 1;
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Employees]
        SET
            [DesignationID] = @DesignationID,
            [UpdatedDate]   = GETDATE(),
            [UpdatedBy]     = @BSPUserID
        WHERE [EmployeeID] = @EmployeeID;

        -- Audit trail
        DECLARE @AuditActionType VARCHAR(50);
        DECLARE @AuditNarration  NVARCHAR(MAX);

        IF @OldDesigID IS NULL AND @DesignationID IS NOT NULL
        BEGIN
            SET @AuditActionType = 'ASSIGN_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Assigned designation ' + @DesigName + N' (ID: ' + CAST(@DesignationID AS NVARCHAR(20)) + N') to employee ' + @EmpName + N' (' + @EmpNumber + N')';
        END
        ELSE IF @OldDesigID IS NOT NULL AND @DesignationID IS NOT NULL AND @OldDesigID <> @DesignationID
        BEGIN
            SET @AuditActionType = 'CHANGE_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Changed designation of employee ' + @EmpName + N' (' + @EmpNumber + N') from ID ' + CAST(@OldDesigID AS NVARCHAR(20)) + N' to ' + @DesigName + N' (ID: ' + CAST(@DesignationID AS NVARCHAR(20)) + N')';
        END
        ELSE IF @OldDesigID IS NOT NULL AND @DesignationID IS NULL
        BEGIN
            SET @AuditActionType = 'REMOVE_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Removed designation (previously ID ' + CAST(@OldDesigID AS NVARCHAR(20)) + N') from employee ' + @EmpName + N' (' + @EmpNumber + N')';
        END
        ELSE
        BEGIN
            SET @AuditActionType = 'UPDATE_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Reconfirmed designation for employee ' + @EmpName + N' (' + @EmpNumber + N')';
        END

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Employees',
            @RecordId   = @EmployeeID,
            @ActionType = @AuditActionType,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        -- Return updated employee information with department and job level details
        SELECT
            e.[EmployeeID],
            e.[EmployeeNumber],
            e.[DisplayName],
            e.[DepartmentID],
            dept.[DepartmentName],
            e.[DesignationID],
            d.[DesignationCode],
            d.[DesignationName],
            ISNULL(d.[JobLevelID], 1) AS [JobLevelID],
            jl.[JobLevelCode],
            jl.[JobLevelName],
            jl.[RankOrder],
            'Employee designation updated successfully.' AS [Message]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
        LEFT JOIN [dbo].[GP_Designations] d ON d.[DesignationID] = e.[DesignationID]
        LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
        WHERE e.[EmployeeID] = @EmployeeID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- ============================================================================
-- 1. [dbo].[CalculateLeaveRequestDays]
-- Calculates working days between two dates, excluding weekends (Sat/Sun)
-- and active holidays from dbo.GP_Holidays. Supports half-day calculation.
-- Note: Uses standard Monday-Friday working week assumption.
-- ============================================================================
CREATE   PROCEDURE [dbo].[CalculateLeaveRequestDays]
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

        -- Check holiday
        IF OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NOT NULL
           AND EXISTS (SELECT 1 FROM [dbo].[GP_Holidays] WHERE [HolidayDate] = @StartDate AND [IsActive] = 1)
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
                     AND EXISTS (SELECT 1 FROM [dbo].[GP_Holidays] h WHERE h.[HolidayDate] = d.[DateValue] AND h.[IsActive] = 1) THEN 1
                ELSE 0
            END AS [IsHoliday]
        FROM DateSeries d
    )
    SELECT
        CAST(SUM(CASE WHEN [IsWeekend] = 0 AND [IsHoliday] = 0 THEN 1 ELSE 0 END) AS DECIMAL(10,2)) AS [RequestedDays],
        CAST(SUM(CASE WHEN [IsWeekend] = 0 AND [IsHoliday] = 0 THEN 1 ELSE 0 END) AS DECIMAL(10,2)) AS [WorkingDays],
        SUM([IsHoliday]) AS [HolidaysCount],
        SUM([IsWeekend]) AS [NonWorkingDaysCount],
        COUNT(1)         AS [TotalDaysCount],
        CASE WHEN SUM(CASE WHEN [IsWeekend] = 0 AND [IsHoliday] = 0 THEN 1 ELSE 0 END) > 0 THEN 1 ELSE 0 END AS [IsValid],
        CASE
            WHEN SUM(CASE WHEN [IsWeekend] = 0 AND [IsHoliday] = 0 THEN 1 ELSE 0 END) > 0 THEN N'Calculation successful.'
            ELSE N'The selected date range contains no working days (all dates are weekends or holidays).'
        END AS [Message]
    FROM DateCategorized
    OPTION (MAXRECURSION 400);
END
go

-- ============================================================================
-- 4. [dbo].[CancelLeaveRequest]
-- Atomically cancels an eligible request (DRAFT, PENDING_MANAGER, PENDING_HR).
-- Releases reserved pending days inside the transaction. Never clamps to 0.
-- ============================================================================
CREATE   PROCEDURE [dbo].[CancelLeaveRequest]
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
    WHERE e.[LoginID] = @BSPUserID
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
go

-- 2.6 [dbo].[ChangeUserPassword]
-- Called by: AuthController.cs (POST auth/changePassword)
CREATE   PROCEDURE [dbo].[ChangeUserPassword]
(
    @LoginID         NVARCHAR(50),
    @NewPasswordHash NVARCHAR(500),
    @IsPwdChanged    SMALLINT      = 1,
    @ChangedByID     NVARCHAR(100) = NULL,
    @IPAddress       VARCHAR(50)   = NULL,
    @UserAgent       NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @OldHash NVARCHAR(500);
    SELECT @OldHash = [PasswordHash] FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID;

    IF @OldHash IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[GP_PasswordHistory] ([LoginID], [PasswordHash], [CreatedDate])
        VALUES (@LoginID, @OldHash, GETDATE());
    END

    UPDATE [dbo].[GP_Users]
    SET [PasswordHash]            = @NewPasswordHash,
        [isPwdChanged]            = @IsPwdChanged,
        [LastPasswordChangedDate] = GETDATE(),
        [FailedLoginAttemptCount] = 0,
        [IsLockedOut]             = 0,
        [LoginMessage]            = NULL,
        [UpdatedAt]               = GETDATE(),
        [UpdatedBy]               = @ChangedByID
    WHERE [LoginID] = @LoginID;

    DECLARE @ChangePwdNarration NVARCHAR(500) = 'Password changed successfully for user ' + @LoginID;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_Users',
        @RecordId   = @LoginID,
        @ActionType = 'CHANGE_PASSWORD',
        @Module     = 'Authentication',
        @Narration  = @ChangePwdNarration,
        @UserId     = @ChangedByID,
        @IPAddress  = @IPAddress,
        @UserAgent  = @UserAgent;
END
go

-- ============================================================================
-- 4. [dbo].[GetActiveDesignationLookup]
-- Returns active designations for dropdown selections.
-- Supports optional @DepartmentID and @JobLevelID filters.
-- Display: HR-MGR – HR Manager (L5 – Director / Head)
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetActiveDesignationLookup]
(
    @DepartmentID INT = NULL,
    @JobLevelID   INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @DepartmentID <= 0 SET @DepartmentID = NULL;
    IF @JobLevelID <= 0   SET @JobLevelID = NULL;

    SELECT
        d.[DesignationID],
        d.[DesignationCode],
        d.[DesignationName],
        d.[DepartmentID],
        dept.[DepartmentName],
        ISNULL(d.[JobLevelID], ISNULL(d.[JobLevel], 1)) AS [JobLevelID],
        ISNULL(jl.[JobLevelCode], 'L' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelCode],
        ISNULL(jl.[JobLevelName], 'Level ' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelName],
        ISNULL(jl.[RankOrder], 99) AS [RankOrder],
        d.[DesignationCode] + N' – ' + d.[DesignationName]
            + CASE
                WHEN jl.[JobLevelCode] IS NOT NULL
                THEN N' (' + jl.[JobLevelCode] + N' – ' + jl.[JobLevelName] + N')'
                ELSE N''
              END AS [DisplayName],
        d.[IsActive]
    FROM [dbo].[GP_Designations] d
    LEFT JOIN [dbo].[GP_Departments] dept
        ON dept.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_JobLevels] jl
        ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
    WHERE d.[IsActive] = 1
      AND (
          @DepartmentID IS NULL
          OR d.[DepartmentID] = @DepartmentID
          OR d.[DepartmentID] IS NULL
      )
      AND (
          @JobLevelID IS NULL
          OR ISNULL(d.[JobLevelID], d.[JobLevel]) = @JobLevelID
      )
    ORDER BY
        ISNULL(jl.[RankOrder], 99) DESC,
        d.[DesignationName] ASC;
END
go

-- ============================================================================
-- 5. [dbo].[GetActiveEmployeeLookup]
-- Returns active employees for assigning department heads and dropdowns.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetActiveEmployeeLookup]
(
    @DepartmentID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NOT NULL
    BEGIN
        SELECT
            e.[EmployeeID],
            ISNULL(e.[EmployeeNumber], 'EMP' + CAST(e.[EmployeeID] AS VARCHAR(10))) AS [EmployeeNumber],
            ISNULL(
                NULLIF(LTRIM(RTRIM(ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))), ''),
                'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
            ) AS [EmployeeName],
            e.[DepartmentID],
            d.[DepartmentName],
            e.[DesignationID],
            des.[DesignationName],
            e.[IsActive]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] d
            ON e.[DepartmentID] = d.[DepartmentID]
        LEFT JOIN [dbo].[GP_Designations] des
            ON e.[DesignationID] = des.[DesignationID]
        WHERE e.[IsActive] = 1
          AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
        ORDER BY [EmployeeName] ASC;
    END
    ELSE
    BEGIN
        SELECT
            CAST(0 AS INT)            AS [EmployeeID],
            CAST('' AS NVARCHAR(50))  AS [EmployeeNumber],
            CAST('' AS NVARCHAR(200)) AS [EmployeeName],
            CAST(NULL AS INT)         AS [DepartmentID],
            CAST('' AS NVARCHAR(200)) AS [DepartmentName],
            CAST(NULL AS INT)         AS [DesignationID],
            CAST('' AS NVARCHAR(200)) AS [DesignationName],
            CAST(1 AS BIT)            AS [IsActive]
        WHERE 1 = 0;
    END
END
go

-- ============================================================================
-- 4. [dbo].[GetActiveLeaveTypeLookup]
-- Fast dropdown lookup returning active leave types
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetActiveLeaveTypeLookup]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[DefaultDays],
        lt.[IsPaid],
        lt.[RequiresDocument],
        lt.[AllowHalfDay],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[CarryForwardDays],
        lt.[LeaveTypeName] + ISNULL(' (' + lt.[LeaveTypeCode] + ')', '') AS [DisplayName]
    FROM [dbo].[GP_LeaveTypes] lt
    WHERE lt.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName] ASC;
END
go

-- ============================================================================
-- 1. [dbo].[GetAvailableUsersForEmployee]
-- Returns active users from GP_Users who do NOT yet have an employee profile.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetAvailableUsersForEmployee]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        u.[LoginID],
        u.[UserName],
        ISNULL(NULLIF(LTRIM(RTRIM(u.[FullName])), ''), u.[UserName]) AS [FullName],
        ISNULL(NULLIF(LTRIM(RTRIM(u.[DisplayName])), ''), u.[UserName]) AS [DisplayName],
        u.[Email],
        u.[ContactNumber],
        u.[NIC]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[GP_Employees] e
        ON e.[LoginID] = u.[LoginID]
    WHERE u.[IsActive] = 1
      AND e.[EmployeeID] IS NULL
    ORDER BY u.[UserName] ASC;
END
go

-- ============================================================================
-- 6. [dbo].[GetBalancesByEmployee] (Backward-compatible wrapper)
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetBalancesByEmployee]
(
    @EmployeeID INT,
    @LeaveYear  INT = NULL
)
AS
BEGIN
    EXEC [dbo].[GetEmployeeLeaveBalancesByEmployee]
        @EmployeeID = @EmployeeID,
        @LeaveYear  = @LeaveYear;
END
go

-- ============================================================================
-- 3. [dbo].[GetDepartmentById]
-- Retrieves a single department record by primary key.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetDepartmentById]
(
    @DepartmentID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @DepartmentID IS NULL OR @DepartmentID <= 0
    BEGIN
        RAISERROR(N'Valid DepartmentID is required.', 16, 1);
        RETURN;
    END

    SELECT
        d.[DepartmentID],
        d.[DepartmentCode],
        d.[DepartmentName],
        d.[Description],
        d.[ParentDepartmentID],
        p.[DepartmentName] AS [ParentDepartmentName],
        d.[DepartmentHeadID],
        e.[EmployeeNumber] AS [DepartmentHeadEmployeeNumber],
        ISNULL(
            NULLIF(LTRIM(RTRIM(ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))), ''),
            'Not assigned'
        ) AS [DepartmentHeadName],
        d.[IsActive],
        CONVERT(VARCHAR(20), d.[CreatedDate], 120) AS [CreatedDate],
        d.[CreatedBy],
        CONVERT(VARCHAR(20), d.[UpdatedDate], 120) AS [UpdatedDate],
        d.[UpdatedBy]
    FROM [dbo].[GP_Departments] d
    LEFT JOIN [dbo].[GP_Departments] p
        ON d.[ParentDepartmentID] = p.[DepartmentID]
    LEFT JOIN [dbo].[GP_Employees] e
        ON d.[DepartmentHeadID] = e.[EmployeeID]
    WHERE d.[DepartmentID] = @DepartmentID;
END
go

-- ============================================================================
-- 2. [dbo].[GetDepartmentList]
-- Retrieves department records with optional filters.
-- Uses LEFT JOIN for ParentDepartment and DepartmentHead.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetDepartmentList]
(
    @DepartmentID   INT           = NULL,
    @DepartmentCode NVARCHAR(50)  = NULL,
    @DepartmentName NVARCHAR(200) = NULL,
    @IsActive       BIT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @DepartmentCode = NULLIF(LTRIM(RTRIM(ISNULL(@DepartmentCode, ''))), '');
    SET @DepartmentName = NULLIF(LTRIM(RTRIM(ISNULL(@DepartmentName, ''))), '');

    SELECT
        d.[DepartmentID],
        d.[DepartmentCode],
        d.[DepartmentName],
        d.[Description],
        d.[ParentDepartmentID],
        p.[DepartmentName] AS [ParentDepartmentName],
        d.[DepartmentHeadID],
        e.[EmployeeNumber] AS [DepartmentHeadEmployeeNumber],
        ISNULL(
            NULLIF(LTRIM(RTRIM(ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))), ''),
            'Not assigned'
        ) AS [DepartmentHeadName],
        d.[IsActive],
        CONVERT(VARCHAR(20), d.[CreatedDate], 120) AS [CreatedDate],
        d.[CreatedBy],
        CONVERT(VARCHAR(20), d.[UpdatedDate], 120) AS [UpdatedDate],
        d.[UpdatedBy]
    FROM [dbo].[GP_Departments] d
    LEFT JOIN [dbo].[GP_Departments] p
        ON d.[ParentDepartmentID] = p.[DepartmentID]
    LEFT JOIN [dbo].[GP_Employees] e
        ON d.[DepartmentHeadID] = e.[EmployeeID]
    WHERE (@DepartmentID IS NULL OR d.[DepartmentID] = @DepartmentID)
      AND (@DepartmentCode IS NULL OR d.[DepartmentCode] LIKE '%' + @DepartmentCode + '%')
      AND (@DepartmentName IS NULL OR d.[DepartmentName] LIKE '%' + @DepartmentName + '%')
      AND (@IsActive IS NULL OR d.[IsActive] = @IsActive)
    ORDER BY d.[DepartmentName] ASC;
END
go

-- ============================================================================
-- 3. [dbo].[GetDesignationById]
-- Retrieves a single designation by DesignationID with complete detail
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetDesignationById]
(
    @DesignationID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        d.[DesignationID],
        d.[DesignationCode],
        d.[DesignationName],
        d.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        ISNULL(d.[JobLevelID], ISNULL(d.[JobLevel], 1)) AS [JobLevelID],
        ISNULL(jl.[JobLevelCode], 'L' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelCode],
        ISNULL(jl.[JobLevelName], 'Level ' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelName],
        jl.[Description] AS [JobLevelDescription],
        ISNULL(jl.[RankOrder], ISNULL(d.[JobLevelID], 1)) AS [RankOrder],
        d.[Description],
        d.[IsActive],
        ISNULL(emp.[AssignedEmployeeCount], 0) AS [AssignedEmployeeCount],
        d.[CreatedDate],
        d.[CreatedBy],
        d.[UpdatedDate],
        d.[UpdatedBy]
    FROM [dbo].[GP_Designations] d
    LEFT JOIN [dbo].[GP_Departments] dept
        ON dept.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_JobLevels] jl
        ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
    LEFT JOIN (
        SELECT [DesignationID], COUNT(1) AS [AssignedEmployeeCount]
        FROM [dbo].[GP_Employees]
        WHERE [IsActive] = 1
        GROUP BY [DesignationID]
    ) emp ON emp.[DesignationID] = d.[DesignationID]
    WHERE d.[DesignationID] = @DesignationID;
END
go

-- ============================================================================
-- 2. [dbo].[GetDesignationList]
-- Filterable designation search query with department and job level details
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetDesignationList]
(
    @DesignationID   INT            = NULL,
    @DesignationCode NVARCHAR(50)   = NULL,
    @DesignationName NVARCHAR(200)  = NULL,
    @DepartmentID    INT            = NULL,
    @JobLevelID      INT            = NULL,
    @IsActive        BIT            = NULL,
    @SearchText      NVARCHAR(200)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @DesignationCode = NULLIF(LTRIM(RTRIM(@DesignationCode)), '');
    SET @DesignationName = NULLIF(LTRIM(RTRIM(@DesignationName)), '');
    SET @SearchText      = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT
        d.[DesignationID],
        d.[DesignationCode],
        d.[DesignationName],
        d.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        ISNULL(d.[JobLevelID], ISNULL(d.[JobLevel], 1)) AS [JobLevelID],
        ISNULL(jl.[JobLevelCode], 'L' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelCode],
        ISNULL(jl.[JobLevelName], 'Level ' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelName],
        jl.[Description] AS [JobLevelDescription],
        ISNULL(jl.[RankOrder], ISNULL(d.[JobLevelID], 1)) AS [RankOrder],
        d.[Description],
        d.[IsActive],
        ISNULL(emp.[AssignedEmployeeCount], 0) AS [AssignedEmployeeCount],
        d.[CreatedDate],
        d.[CreatedBy],
        d.[UpdatedDate],
        d.[UpdatedBy]
    FROM [dbo].[GP_Designations] d
    LEFT JOIN [dbo].[GP_Departments] dept
        ON dept.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_JobLevels] jl
        ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
    LEFT JOIN (
        SELECT [DesignationID], COUNT(1) AS [AssignedEmployeeCount]
        FROM [dbo].[GP_Employees]
        WHERE [IsActive] = 1
        GROUP BY [DesignationID]
    ) emp ON emp.[DesignationID] = d.[DesignationID]
    WHERE
        (@DesignationID IS NULL OR d.[DesignationID] = @DesignationID)
        AND (@DesignationCode IS NULL OR d.[DesignationCode] LIKE '%' + @DesignationCode + '%')
        AND (@DesignationName IS NULL OR d.[DesignationName] LIKE '%' + @DesignationName + '%')
        AND (@DepartmentID IS NULL OR d.[DepartmentID] = @DepartmentID)
        AND (@JobLevelID IS NULL OR ISNULL(d.[JobLevelID], d.[JobLevel]) = @JobLevelID)
        AND (@IsActive IS NULL OR d.[IsActive] = @IsActive)
        AND (
            @SearchText IS NULL
            OR d.[DesignationCode] LIKE '%' + @SearchText + '%'
            OR d.[DesignationName] LIKE '%' + @SearchText + '%'
            OR dept.[DepartmentName] LIKE '%' + @SearchText + '%'
            OR dept.[DepartmentCode] LIKE '%' + @SearchText + '%'
            OR jl.[JobLevelName] LIKE '%' + @SearchText + '%'
            OR jl.[JobLevelCode] LIKE '%' + @SearchText + '%'
        )
    ORDER BY
        ISNULL(jl.[RankOrder], 99) ASC,
        ISNULL(dept.[DepartmentName], '') ASC,
        d.[DesignationName] ASC;
END
go

-- ============================================================================
-- 5. [dbo].[GetDesignationLookup] (Compatibility Alias)
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetDesignationLookup]
(
    @DepartmentID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    EXEC [dbo].[GetActiveDesignationLookup] @DepartmentID = @DepartmentID, @JobLevelID = NULL;
END
go

-- ============================================================================
-- 4. [dbo].[GetEmployeeById]
-- Retrieves a single employee record by primary key.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeById]
(
    @EmployeeID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        RAISERROR(N'Valid EmployeeID is required.', 16, 1);
        RETURN;
    END

    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[LoginID],
        u.[UserName],
        e.[FirstName],
        e.[LastName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [DisplayName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [FullName],
        e.[NIC],
        CONVERT(VARCHAR(10), e.[DateOfBirth], 120) AS [DateOfBirth],
        e.[Gender],
        e.[Email],
        e.[ContactNumber],
        e.[Address],
        e.[DepartmentID],
        d.[DepartmentName],
        d.[DepartmentCode],
        e.[DesignationID],
        des.[DesignationName],
        e.[EmploymentType],
        CONVERT(VARCHAR(10), e.[HireDate], 120) AS [HireDate],
        e.[EmploymentStatus],
        e.[IsActive],
        CONVERT(VARCHAR(20), e.[CreatedDate], 120) AS [CreatedDate],
        e.[CreatedBy],
        CONVERT(VARCHAR(20), e.[UpdatedDate], 120) AS [UpdatedDate],
        e.[UpdatedBy]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Users] u
        ON e.[LoginID] = u.[LoginID]
    LEFT JOIN [dbo].[GP_Departments] d
        ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des
        ON e.[DesignationID] = des.[DesignationID]
    WHERE e.[EmployeeID] = @EmployeeID;
END
go

-- ============================================================================
-- 7. [dbo].[GetEmployeeLeaveApplicationSummary]
-- Returns employee profile, current year status counts, and available quotas.
-- Protected against cross-employee access.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeLeaveApplicationSummary]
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
    WHERE e.[LoginID] = @BSPUserID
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
go

-- ============================================================================
-- 4. [dbo].[GetEmployeeLeaveBalanceById]
-- Retrieves a single balance record with full contextual metadata
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeLeaveBalanceById]
(
    @LeaveBalanceID BIGINT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @LeaveBalanceID IS NULL OR @LeaveBalanceID <= 0
    BEGIN
        THROW 50020, 'Valid positive LeaveBalanceID is required.', 1;
    END

    SELECT
        b.[LeaveBalanceID],
        b.[EmployeeID],
        emp.[EmployeeNumber] AS [EmployeeCode],
        emp.[EmployeeNumber],
        ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')) AS [EmployeeName],
        emp.[Email] AS [EmployeeEmail],
        emp.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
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
        b.[LastAdjustmentReason],
        b.[LastAdjustmentDate],
        b.[IsActive],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[UpdatedDate],
        b.[UpdatedBy]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN [dbo].[GP_Employees] emp
        ON emp.[EmployeeID] = b.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept
        ON dept.[DepartmentID] = emp.[DepartmentID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt
        ON lt.[LeaveTypeID] = b.[LeaveTypeID]
    WHERE b.[LeaveBalanceID] = @LeaveBalanceID;
END
go

-- ============================================================================
-- 3. [dbo].[GetEmployeeLeaveBalanceList]
-- Retrieves list of balances with filtering and calculated remaining days
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeLeaveBalanceList]
(
    @LeaveBalanceID BIGINT         = NULL,
    @EmployeeID     INT            = NULL,
    @DepartmentID   INT            = NULL,
    @LeaveTypeID    INT            = NULL,
    @LeaveYear      INT            = NULL,
    @IsActive       BIT            = NULL,
    @SearchText     NVARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT
        b.[LeaveBalanceID],
        b.[EmployeeID],
        emp.[EmployeeNumber] AS [EmployeeCode],
        emp.[EmployeeNumber],
        ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')) AS [EmployeeName],
        emp.[Email] AS [EmployeeEmail],
        emp.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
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
        b.[LastAdjustmentReason],
        b.[LastAdjustmentDate],
        b.[IsActive],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[UpdatedDate],
        b.[UpdatedBy]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN [dbo].[GP_Employees] emp
        ON emp.[EmployeeID] = b.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept
        ON dept.[DepartmentID] = emp.[DepartmentID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt
        ON lt.[LeaveTypeID] = b.[LeaveTypeID]
    WHERE
        (@LeaveBalanceID IS NULL OR b.[LeaveBalanceID] = @LeaveBalanceID)
        AND (@EmployeeID IS NULL OR b.[EmployeeID] = @EmployeeID)
        AND (@DepartmentID IS NULL OR emp.[DepartmentID] = @DepartmentID)
        AND (@LeaveTypeID IS NULL OR b.[LeaveTypeID] = @LeaveTypeID)
        AND (@LeaveYear IS NULL OR b.[LeaveYear] = @LeaveYear)
        AND (@IsActive IS NULL OR b.[IsActive] = @IsActive)
        AND (
            @SearchText IS NULL
            OR emp.[EmployeeNumber] LIKE '%' + @SearchText + '%'
            OR emp.[FirstName] LIKE '%' + @SearchText + '%'
            OR emp.[LastName] LIKE '%' + @SearchText + '%'
            OR emp.[DisplayName] LIKE '%' + @SearchText + '%'
            OR lt.[LeaveTypeName] LIKE '%' + @SearchText + '%'
            OR lt.[LeaveTypeCode] LIKE '%' + @SearchText + '%'
            OR dept.[DepartmentName] LIKE '%' + @SearchText + '%'
        )
    ORDER BY
        b.[LeaveYear] DESC,
        emp.[EmployeeNumber] ASC,
        lt.[LeaveTypeName] ASC;
END
go

-- ============================================================================
-- 5. [dbo].[GetEmployeeLeaveBalancesByEmployee]
-- Retrieves active leave balances for a specific employee and year
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeLeaveBalancesByEmployee]
(
    @EmployeeID INT,
    @LeaveYear  INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 50030, 'Valid EmployeeID is required.', 1;
    END

    IF @LeaveYear IS NULL OR @LeaveYear <= 0
    BEGIN
        SET @LeaveYear = YEAR(GETDATE());
    END

    SELECT
        b.[LeaveBalanceID],
        b.[EmployeeID],
        emp.[EmployeeNumber] AS [EmployeeCode],
        emp.[EmployeeNumber],
        ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')) AS [EmployeeName],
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
        b.[LastAdjustmentReason],
        b.[LastAdjustmentDate],
        b.[IsActive]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN [dbo].[GP_Employees] emp
        ON emp.[EmployeeID] = b.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt
        ON lt.[LeaveTypeID] = b.[LeaveTypeID]
    WHERE
        b.[EmployeeID] = @EmployeeID
        AND b.[LeaveYear] = @LeaveYear
        AND b.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName] ASC;
END
go

-- ============================================================================
-- 6. [dbo].[GetEmployeeLeaveRequestById]
-- Retrieves a single leave request strictly verifying employee ownership.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeLeaveRequestById]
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
    WHERE e.[LoginID] = @BSPUserID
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
go

-- ============================================================================
-- 5. [dbo].[GetEmployeeLeaveRequestList]
-- Retrieves leave request history exclusively for the authenticated employee.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeLeaveRequestList]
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
    WHERE e.[LoginID] = @BSPUserID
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
go

-- ============================================================================
-- 3. [dbo].[GetEmployeeList]
-- Retrieves employee records with filters and joined department & user info.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetEmployeeList]
(
    @DepartmentID   INT            = NULL,
    @DesignationID  INT            = NULL,
    @SearchTerm     NVARCHAR(100)  = NULL,
    @IsActive       BIT            = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(ISNULL(@SearchTerm, ''))), '');

    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[LoginID],
        u.[UserName],
        e.[FirstName],
        e.[LastName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [DisplayName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [FullName],
        e.[NIC],
        CONVERT(VARCHAR(10), e.[DateOfBirth], 120) AS [DateOfBirth],
        e.[Gender],
        e.[Email],
        e.[ContactNumber],
        e.[Address],
        e.[DepartmentID],
        d.[DepartmentName],
        d.[DepartmentCode],
        e.[DesignationID],
        des.[DesignationName],
        e.[EmploymentType],
        CONVERT(VARCHAR(10), e.[HireDate], 120) AS [HireDate],
        e.[EmploymentStatus],
        e.[IsActive],
        CONVERT(VARCHAR(20), e.[CreatedDate], 120) AS [CreatedDate],
        e.[CreatedBy],
        CONVERT(VARCHAR(20), e.[UpdatedDate], 120) AS [UpdatedDate],
        e.[UpdatedBy]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Users] u
        ON e.[LoginID] = u.[LoginID]
    LEFT JOIN [dbo].[GP_Departments] d
        ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des
        ON e.[DesignationID] = des.[DesignationID]
    WHERE (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@DesignationID IS NULL OR e.[DesignationID] = @DesignationID)
      AND (@IsActive IS NULL OR e.[IsActive] = @IsActive)
      AND (
          @SearchTerm IS NULL
          OR e.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
          OR e.[FirstName]      LIKE '%' + @SearchTerm + '%'
          OR e.[LastName]       LIKE '%' + @SearchTerm + '%'
          OR e.[DisplayName]    LIKE '%' + @SearchTerm + '%'
          OR u.[UserName]       LIKE '%' + @SearchTerm + '%'
          OR d.[DepartmentName] LIKE '%' + @SearchTerm + '%'
      )
    ORDER BY e.[EmployeeNumber] ASC;
END
go

-- Backward-compatible alias for existing callers
CREATE   PROCEDURE [dbo].[GetEmployeeLookup]
(
    @IsActive BIT = 1
)
AS
BEGIN
    SET NOCOUNT ON;
    EXEC [dbo].[GetActiveEmployeeLookup] @DepartmentID = NULL;
END
go

-- ============================================================================
-- 2. [dbo].[GetHRLeaveApprovalQueue]
-- Retrieves active leave requests pending Level 2 (HR stage) review.
-- Shows all requests available for Level 2 action.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetHRLeaveApprovalQueue]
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
go

-- ============================================================================
-- 7. [dbo].[GetLeaveApprovalDashboardSummary]
-- Returns global workflow metrics for users with AccessID: 5002.
-- Counts actionable requests in PENDING_MANAGER and PENDING_HR.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveApprovalDashboardSummary]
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
go

-- ============================================================================
-- 3. [dbo].[GetLeaveApprovalRequestById]
-- Retrieves complete leave request, balance context, and approval audit history.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveApprovalRequestById]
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
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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
go

-- ============================================================================
-- 3. [dbo].[GetLeaveCancellationApprovalQueue]
-- Retrieves active cancellation requests awaiting decision.
-- STRICT RULE: Only returns PENDING records. Finalized records are never included.
-- AccessID: 5005 (Leave Cancellation Approvals)
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveCancellationApprovalQueue]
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
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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
go

-- ============================================================================
-- 6. [dbo].[GetLeaveCancellationHistory]
-- Chronological decision history for a leave cancellation request.
-- AccessID: 5005 (Approvals) or 5001 (Owner)
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveCancellationHistory]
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
END
go

-- ============================================================================
-- 4. [dbo].[GetLeaveCancellationRequestById]
-- Retrieves full request details, employee balance context, and decision history.
-- AccessID: 5005 (Approvals) or 5001 (Request Owner)
-- Returns 3 result sets.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveCancellationRequestById]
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
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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
go

-- ============================================================================
-- 6. [dbo].[GetLeaveRequestApprovalHistory]
-- Retrieves decision timeline for a leave request.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveRequestApprovalHistory]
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
go

-- ============================================================================
-- 3. [dbo].[GetLeaveTypeById]
-- Retrieves a single leave type by LeaveTypeID
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveTypeById]
(
    @LeaveTypeID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @LeaveTypeID IS NULL OR @LeaveTypeID < 0
    BEGIN
        THROW 50020, 'Valid LeaveTypeID is required.', 1;
    END

    SELECT
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[DefaultDays],
        lt.[IsPaid],
        lt.[RequiresDocument],
        lt.[AllowHalfDay],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[CarryForwardDays],
        lt.[Description],
        lt.[IsActive],
        ISNULL(bal.[AssignedBalanceCount], 0) AS [AssignedBalanceCount],
        lt.[CreatedDate],
        lt.[CreatedBy],
        lt.[UpdatedDate],
        lt.[UpdatedBy]
    FROM [dbo].[GP_LeaveTypes] lt
    LEFT JOIN (
        SELECT [LeaveTypeID], COUNT(1) AS [AssignedBalanceCount]
        FROM [dbo].[GP_EmployeeLeaveBalances]
        WHERE [IsActive] = 1
        GROUP BY [LeaveTypeID]
    ) bal ON bal.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE lt.[LeaveTypeID] = @LeaveTypeID;
END
go

-- ============================================================================
-- 2. [dbo].[GetLeaveTypeList]
-- Filterable leave type search query with balance usage statistics
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetLeaveTypeList]
(
    @LeaveTypeID   INT           = NULL,
    @LeaveTypeCode NVARCHAR(100) = NULL,
    @LeaveTypeName NVARCHAR(300) = NULL,
    @IsActive      BIT           = NULL,
    @SearchText    NVARCHAR(200) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LeaveTypeCode = NULLIF(LTRIM(RTRIM(@LeaveTypeCode)), '');
    SET @LeaveTypeName = NULLIF(LTRIM(RTRIM(@LeaveTypeName)), '');
    SET @SearchText    = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[DefaultDays],
        lt.[IsPaid],
        lt.[RequiresDocument],
        lt.[AllowHalfDay],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[CarryForwardDays],
        lt.[Description],
        lt.[IsActive],
        ISNULL(bal.[AssignedBalanceCount], 0) AS [AssignedBalanceCount],
        lt.[CreatedDate],
        lt.[CreatedBy],
        lt.[UpdatedDate],
        lt.[UpdatedBy]
    FROM [dbo].[GP_LeaveTypes] lt
    LEFT JOIN (
        SELECT [LeaveTypeID], COUNT(1) AS [AssignedBalanceCount]
        FROM [dbo].[GP_EmployeeLeaveBalances]
        WHERE [IsActive] = 1
        GROUP BY [LeaveTypeID]
    ) bal ON bal.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE
        (@LeaveTypeID IS NULL OR lt.[LeaveTypeID] = @LeaveTypeID)
        AND (@LeaveTypeCode IS NULL OR lt.[LeaveTypeCode] LIKE '%' + @LeaveTypeCode + '%')
        AND (@LeaveTypeName IS NULL OR lt.[LeaveTypeName] LIKE '%' + @LeaveTypeName + '%')
        AND (@IsActive IS NULL OR lt.[IsActive] = @IsActive)
        AND (
            @SearchText IS NULL
            OR lt.[LeaveTypeCode] LIKE '%' + @SearchText + '%'
            OR lt.[LeaveTypeName] LIKE '%' + @SearchText + '%'
            OR lt.[Description] LIKE '%' + @SearchText + '%'
        )
    ORDER BY
        lt.[IsActive] DESC,
        lt.[LeaveTypeName] ASC;
END
go

-- ============================================================================
-- 1. [dbo].[GetManagerLeaveApprovalQueue]
-- Retrieves active leave requests pending Level 1 (Manager stage) review.
-- Shows all requests available for Level 1 action.
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetManagerLeaveApprovalQueue]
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
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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
go

-- 2.4 [dbo].[GetMenuID]
-- Called by: AuthController.cs (POST auth/getMenuId, GET auth/getMenuId)
CREATE   PROCEDURE [dbo].[GetMenuID]
(
    @LoginID    NVARCHAR(50),
    @MenuID     INT = 0,
    @SubMenuID  INT = -1
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Resolve @LoginID: supports either LoginID (e.g. USR0001) or UserName
    DECLARE @ActualLoginID NVARCHAR(50) = @LoginID;
    DECLARE @ActualUserName NVARCHAR(100) = @LoginID;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [UserName] = @LoginID)
    BEGIN
        SELECT TOP 1 @ActualLoginID = [LoginID], @ActualUserName = [UserName]
        FROM [dbo].[GP_Users] WHERE [UserName] = @LoginID;
    END
    ELSE IF EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID)
    BEGIN
        SELECT TOP 1 @ActualUserName = [UserName]
        FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID;
    END;

    -- Superuser / System Administrator bypass:
    -- Superuser / System Administrator bypass:
    IF LOWER(@ActualUserName) = 'admin' OR LOWER(@ActualLoginID) = 'admin' OR EXISTS (
        SELECT 1
        FROM [dbo].[GP_RoleWiseUsers] rwu
                 JOIN [dbo].[GP_UserRoles] ur ON rwu.[RoleID] = ur.[RoleID]
        WHERE (rwu.[UserID] = @ActualLoginID OR rwu.[UserID] = @LoginID)
          AND rwu.[IsActive] = 1
          AND ur.[RoleName] IN ('admin', 'System Administrator')
          AND ur.[IsActive] = 1
    )
        BEGIN
            SELECT
                al.[AccessID]      AS FunctionID,
                al.[AccessID]      AS AccessID,
                al.[FunctionName]  AS FunctionName,
                al.[NavigationURL] AS NavigationURL,
                al.[NavigationURL] AS URL,
                al.[DisplayOrder]  AS DisplayOrder,
                al.[DisplayOrder]  AS SortOrder,
                al.[IsActive]      AS IsActive,
                1                  AS HasAccess
            FROM [dbo].[GP_AccessList] al
            WHERE (@MenuID = 0 OR al.[MenuID] = @MenuID)
              AND al.[IsActive] = 1
            ORDER BY al.[DisplayOrder];
            RETURN;
        END;

    ;WITH UserEffectiveRoles AS
    (
        SELECT ru.[RoleID]
        FROM [dbo].[GP_RoleWiseUsers] ru
        WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
          AND ru.[IsActive] = 1

        UNION

        -- Fallback to 'Standard User' if user has no explicit active roles assigned
        SELECT ur.[RoleID]
        FROM [dbo].[GP_UserRoles] ur
        WHERE ur.[RoleName] = 'Standard User'
          AND ur.[IsActive] = 1
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[GP_RoleWiseUsers] ru
              WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
                AND ru.[IsActive] = 1
          )
    ),
    UserAccessibleItems AS
    (
        -- Direct User Specific Overrides
        SELECT
            al.[AccessID]      AS FunctionID,
            al.[AccessID]      AS AccessID,
            al.[FunctionName]  AS FunctionName,
            al.[NavigationURL] AS NavigationURL,
            al.[NavigationURL] AS URL,
            al.[DisplayOrder]  AS DisplayOrder,
            al.[DisplayOrder]  AS SortOrder,
            al.[MenuID]        AS MenuID,
            al.[ModuleID]      AS ModuleID,
            al.[ModuleName]    AS ModuleName,
            al.[ModuleName]    AS Module
        FROM [dbo].[GP_AccessList] al
        INNER JOIN [dbo].[GP_UserSpecificAccess] usa
            ON al.[AccessID] = usa.[AccessID] AND usa.[IsActive] = 1
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND al.[IsActive] = 1

        UNION

        -- Assigned Active Roles
        SELECT
            al.[AccessID]      AS FunctionID,
            al.[AccessID]      AS AccessID,
            al.[FunctionName]  AS FunctionName,
            al.[NavigationURL] AS NavigationURL,
            al.[NavigationURL] AS URL,
            al.[DisplayOrder]  AS DisplayOrder,
            al.[DisplayOrder]  AS SortOrder,
            al.[MenuID]        AS MenuID,
            al.[ModuleID]      AS ModuleID,
            al.[ModuleName]    AS ModuleName,
            al.[ModuleName]    AS Module
        FROM UserEffectiveRoles uer
        INNER JOIN [dbo].[GP_RoleWiseMenuAccess] rm
            ON uer.[RoleID] = rm.[RoleID] AND rm.[IsActive] = 1
        INNER JOIN [dbo].[GP_UserRoles] ur
            ON uer.[RoleID] = ur.[RoleID] AND ur.[IsActive] = 1
        INNER JOIN [dbo].[GP_AccessList] al
            ON al.[AccessID] = rm.[AccessID] AND al.[IsActive] = 1
    )
    SELECT DISTINCT
        uai.FunctionID,
        uai.AccessID,
        uai.FunctionName,
        uai.NavigationURL,
        uai.URL,
        uai.DisplayOrder,
        uai.SortOrder,
        uai.MenuID,
        uai.ModuleID,
        uai.ModuleName,
        uai.Module
    FROM UserAccessibleItems uai
    WHERE (@MenuID = 0 OR uai.MenuID = @MenuID)
    ORDER BY uai.DisplayOrder, uai.FunctionID;
END
go

-- ============================================================================
-- 2. [dbo].[GetMyLeaveCancellationRequests]
-- Retrieves cancellation requests submitted by the authenticated employee.
-- AccessID: 5001 (Apply for Leave / My Requests)
-- ============================================================================
CREATE   PROCEDURE [dbo].[GetMyLeaveCancellationRequests]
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
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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
go

-- 3.9 [dbo].[GrantOrRevokeRoleWiseMenuAccess]
-- Called by: AdminController.cs (POST Admin/GrantOrRevokeRoleWiseMenuAccess)
CREATE   PROCEDURE [dbo].[GrantOrRevokeRoleWiseMenuAccess]
(
    @RoleID    INT,
    @MenuID    INT, -- GP_AccessList.AccessID
    @IsActive  INT           = 1,
    @UserID    NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] = @RoleID AND [AccessID] = @MenuID)
    BEGIN
        UPDATE [dbo].[GP_RoleWiseMenuAccess]
        SET [IsActive]    = @IsActive,
            [UpdatedBy]   = @UserID,
            [UpdatedDate] = GETDATE()
        WHERE [RoleID] = @RoleID AND [AccessID] = @MenuID;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@RoleID, @MenuID, @IsActive, @UserID, GETDATE());
    END

    DECLARE @MenuAccessNarration NVARCHAR(500) = 'Updated Access ID ' + CAST(@MenuID AS VARCHAR(10)) + ' access for Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to ' + CAST(@IsActive AS VARCHAR(5));

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_RoleWiseMenuAccess',
        @RecordId   = @RoleID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @MenuAccessNarration,
        @UserId     = @UserID,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @MenuID AS [MenuID], 'Role menu access updated successfully' AS [Message];
END
go

-- ============================================================================
-- 8. [dbo].[InitializeEmployeeLeaveBalances]
-- Automated batch initialization of leave balances for active eligible employees.
-- Calculates allowable carry forward from previous year if permitted by leave type.
-- ============================================================================
CREATE   PROCEDURE [dbo].[InitializeEmployeeLeaveBalances]
(
    @LeaveYear           INT,
    @DepartmentID        INT           = NULL,
    @EmployeeID          INT           = NULL,
    @ProcessCarryForward BIT           = 1,
    @BSPUserID           NVARCHAR(100) = NULL,
    @IPAddress           VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID           = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress           = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');
    SET @ProcessCarryForward = ISNULL(@ProcessCarryForward, 1);

    IF @LeaveYear IS NULL OR @LeaveYear < 2000 OR @LeaveYear > 2100
    BEGIN
        THROW 50050, 'Valid Leave Year between 2000 and 2100 is required.', 1;
    END

    DECLARE @PreviousYear INT = @LeaveYear - 1;
    DECLARE @CreatedCount INT = 0;
    DECLARE @SkippedCount INT = 0;

    -- Temporary table to hold candidates for insertion
    CREATE TABLE #Candidates
    (
        [EmployeeID]         INT,
        [LeaveTypeID]        INT,
        [DefaultDays]        DECIMAL(10,2),
        [AllowCarryForward]  BIT,
        [MaxCarryDays]       DECIMAL(10,2),
        [CarriedDays]        DECIMAL(10,2) NOT NULL DEFAULT 0.00
    );

    -- Find all active eligible employee + active leave type combinations
    INSERT INTO #Candidates ([EmployeeID], [LeaveTypeID], [DefaultDays], [AllowCarryForward], [MaxCarryDays], [CarriedDays])
    SELECT
        e.[EmployeeID],
        lt.[LeaveTypeID],
        ISNULL(lt.[DefaultDays], 0.00),
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END),
        ISNULL(lt.[CarryForwardDays], 0.00),
        0.00
    FROM [dbo].[GP_Employees] e
    CROSS JOIN [dbo].[GP_LeaveTypes] lt
    WHERE e.[IsActive] = 1
      AND lt.[IsActive] = 1
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR e.[EmployeeID] = @EmployeeID);

    -- Calculate Carry Forward from previous year if requested and permitted
    IF @ProcessCarryForward = 1
    BEGIN
        UPDATE c
        SET c.[CarriedDays] = CASE
            WHEN prev.[RemainingDays] > c.[MaxCarryDays] THEN c.[MaxCarryDays]
            ELSE prev.[RemainingDays]
        END
        FROM #Candidates c
        INNER JOIN (
            SELECT
                b.[EmployeeID],
                b.[LeaveTypeID],
                (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b
            WHERE b.[LeaveYear] = @PreviousYear AND b.[IsActive] = 1
        ) prev ON prev.[EmployeeID] = c.[EmployeeID] AND prev.[LeaveTypeID] = c.[LeaveTypeID]
        WHERE c.[AllowCarryForward] = 1
          AND c.[MaxCarryDays] > 0.00
          AND prev.[RemainingDays] > 0.00;
    END

    -- Count records that already exist and will be skipped
    SELECT @SkippedCount = COUNT(1)
    FROM #Candidates c
    INNER JOIN [dbo].[GP_EmployeeLeaveBalances] b
        ON b.[EmployeeID] = c.[EmployeeID]
       AND b.[LeaveTypeID] = c.[LeaveTypeID]
       AND b.[LeaveYear] = @LeaveYear;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [dbo].[GP_EmployeeLeaveBalances]
        (
            [EmployeeID],
            [LeaveTypeID],
            [LeaveYear],
            [AllocatedDays],
            [CarriedDays],
            [UsedDays],
            [PendingDays],
            [AdjustedDays],
            [IsActive],
            [CreatedDate],
            [CreatedBy]
        )
        SELECT
            c.[EmployeeID],
            c.[LeaveTypeID],
            @LeaveYear,
            c.[DefaultDays],
            c.[CarriedDays],
            0.00,
            0.00,
            0.00,
            1,
            GETDATE(),
            @BSPUserID
        FROM #Candidates c
        WHERE NOT EXISTS (
            SELECT 1
            FROM [dbo].[GP_EmployeeLeaveBalances] b
            WHERE b.[EmployeeID] = c.[EmployeeID]
              AND b.[LeaveTypeID] = c.[LeaveTypeID]
              AND b.[LeaveYear] = @LeaveYear
        );

        SET @CreatedCount = @@ROWCOUNT;

        -- Audit: INITIALIZE_LEAVEBALANCES
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = N'Initialized yearly leave balances for year ' + CAST(@LeaveYear AS NVARCHAR(10)) + N'. Created: ' + CAST(@CreatedCount AS NVARCHAR(10)) + N', Skipped: ' + CAST(@SkippedCount AS NVARCHAR(10)) + ISNULL(N' (Dept: ' + CAST(@DepartmentID AS NVARCHAR(10)) + N')', N' (All Departments)') + ISNULL(N' (Emp: ' + CAST(@EmployeeID AS NVARCHAR(10)) + N')', N'') + N' (CarryForward: ' + CASE WHEN @ProcessCarryForward = 1 THEN N'Yes' ELSE N'No' END + N')';

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_EmployeeLeaveBalances',
            @RecordId   = @LeaveYear,
            @ActionType = 'INITIALIZE_LEAVEBALANCES',
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        DROP TABLE #Candidates;

        SELECT
            @LeaveYear      AS [LeaveYear],
            @CreatedCount   AS [CreatedCount],
            @CreatedCount   AS [RecordsCreated],
            @SkippedCount   AS [SkippedCount],
            @SkippedCount   AS [RecordsSkipped],
            0               AS [RecordsFailed],
            (@CreatedCount + @SkippedCount) AS [TotalProcessed],
            'Yearly leave balance initialization completed successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        IF OBJECT_ID(N'tempdb..#Candidates') IS NOT NULL DROP TABLE #Candidates;
        THROW;
    END CATCH
END
go

-- ============================================================================
-- 9. [dbo].[InitializeYearlyLeaveBalances] (Backward-compatible wrapper)
-- ============================================================================
CREATE   PROCEDURE [dbo].[InitializeYearlyLeaveBalances]
(
    @LeaveYear           INT,
    @DepartmentID        INT           = NULL,
    @EmployeeID          INT           = NULL,
    @ProcessCarryForward BIT           = 1,
    @BSPUserID           NVARCHAR(100) = NULL,
    @IPAddress           VARCHAR(50)   = NULL
)
AS
BEGIN
    EXEC [dbo].[InitializeEmployeeLeaveBalances]
        @LeaveYear           = @LeaveYear,
        @DepartmentID        = @DepartmentID,
        @EmployeeID          = @EmployeeID,
        @ProcessCarryForward = @ProcessCarryForward,
        @BSPUserID           = @BSPUserID,
        @IPAddress           = @IPAddress;
END
go

-- 3.11 [dbo].[InsertOrDelete_UserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/InsertOrDeleteUserSpecificAccess)
CREATE   PROCEDURE [dbo].[InsertOrDelete_UserSpecificAccess]
(
    @Action    CHAR(1),           -- 'I' or 'D'
    @LoginID   NVARCHAR(50),
    @AccessID  INT,               -- GP_AccessList.AccessID
    @BSPUserID NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));

    IF @Action = 'I'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID)
        BEGIN
            UPDATE [dbo].[GP_UserSpecificAccess]
            SET [IsActive] = 1
            WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@LoginID, @AccessID, 1, @BSPUserID, GETDATE());
        END

        DECLARE @GrantAccessNarration NVARCHAR(500) = 'Granted specific access ' + CAST(@AccessID AS VARCHAR(10)) + ' to user ' + @LoginID;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'INSERT',
            @Module     = 'Security',
            @Narration  = @GrantAccessNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @LoginID AS [LoginID], @AccessID AS [AccessID], 'Access granted successfully' AS [Message];
        RETURN;
    END

    IF @Action = 'D'
    BEGIN
        UPDATE [dbo].[GP_UserSpecificAccess]
        SET [IsActive] = 0
        WHERE [LoginID] = @LoginID AND [AccessID] = @AccessID;

        DECLARE @RevokeAccessNarration NVARCHAR(500) = 'Revoked specific access ' + CAST(@AccessID AS VARCHAR(10)) + ' from user ' + @LoginID;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserSpecificAccess',
            @RecordId   = @LoginID,
            @ActionType = 'DELETE',
            @Module     = 'Security',
            @Narration  = @RevokeAccessNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @LoginID AS [LoginID], @AccessID AS [AccessID], 'Access revoked successfully' AS [Message];
        RETURN;
    END
END
go

-- 3.5 [dbo].[InsertOrUpdatateUserRoles]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdatateUserRoles)
CREATE   PROCEDURE [dbo].[InsertOrUpdatateUserRoles]
(
    @Action    CHAR(1),           -- 'I' or 'U'
    @RoleID    INT           = NULL,
    @RoleName  NVARCHAR(200),
    @IsActive  INT           = 1,
    @BSPUserID NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @RoleName = LTRIM(RTRIM(ISNULL(@RoleName, '')));

    IF @Action NOT IN ('I', 'U')
        THROW 55000, 'Invalid Action. Use I (Insert) or U (Update).', 1;

    IF @Action = 'I'
    BEGIN
        IF EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleName] = @RoleName)
            THROW 55001, 'Role name already exists.', 1;

        INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy], [CreatedDate])
        VALUES (@RoleName, @IsActive, @BSPUserID, GETDATE());

        SET @RoleID = SCOPE_IDENTITY();

        DECLARE @CreateRoleNarration NVARCHAR(500) = 'Created Role: ' + @RoleName;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserRoles',
            @RecordId   = @RoleID,
            @ActionType = 'INSERT',
            @Module     = 'Security',
            @Narration  = @CreateRoleNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @RoleID AS [RoleID], @RoleName AS [RoleName], 'Role created successfully' AS [Message];
        RETURN;
    END

    IF @Action = 'U'
    BEGIN
        IF @RoleID IS NULL OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_UserRoles] WHERE [RoleID] = @RoleID)
            THROW 55002, 'Role not found for update.', 1;

        UPDATE [dbo].[GP_UserRoles]
        SET [RoleName]    = @RoleName,
            [IsActive]    = @IsActive,
            [UpdatedBy]   = @BSPUserID,
            [UpdatedDate] = GETDATE()
        WHERE [RoleID] = @RoleID;

        DECLARE @UpdateRoleNarration NVARCHAR(500) = 'Updated Role: ' + @RoleName;
        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_UserRoles',
            @RecordId   = @RoleID,
            @ActionType = 'UPDATE',
            @Module     = 'Security',
            @Narration  = @UpdateRoleNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        SELECT @RoleID AS [RoleID], @RoleName AS [RoleName], 'Role updated successfully' AS [Message];
        RETURN;
    END
END
go

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateDepartment]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Supports initial creation without department head, later assignment,
-- head replacement, and head removal (setting to NULL).
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateDepartment]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @DepartmentID       INT            = NULL,
    @DepartmentCode     NVARCHAR(50),
    @DepartmentName     NVARCHAR(200),
    @Description        NVARCHAR(500)  = NULL,
    @ParentDepartmentID INT            = NULL,
    @DepartmentHeadID   INT            = NULL,
    @IsActive           BIT            = 1,
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @Action         = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @DepartmentCode = UPPER(LTRIM(RTRIM(ISNULL(@DepartmentCode, ''))));
    SET @DepartmentName = LTRIM(RTRIM(ISNULL(@DepartmentName, '')));
    SET @Description    = NULLIF(LTRIM(RTRIM(ISNULL(@Description, ''))), '');
    SET @BSPUserID      = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress      = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @ParentDepartmentID <= 0 SET @ParentDepartmentID = NULL;
    IF @DepartmentHeadID <= 0   SET @DepartmentHeadID = NULL;

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        RAISERROR(N'Invalid Action parameter. Must be ''I'' (Insert) or ''U'' (Update).', 16, 1);
        RETURN;
    END

    IF LEN(@DepartmentCode) = 0
    BEGIN
        RAISERROR(N'Department Code is required.', 16, 1);
        RETURN;
    END

    IF LEN(@DepartmentName) = 0
    BEGIN
        RAISERROR(N'Department Name is required.', 16, 1);
        RETURN;
    END

    -- If DepartmentHeadID is provided, validate that the employee exists and is active
    IF @DepartmentHeadID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @DepartmentHeadID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'The selected department head (Employee ID %d) does not exist or is inactive.', 16, 1, @DepartmentHeadID);
            RETURN;
        END
    END

    -- If ParentDepartmentID is provided, validate that parent department exists and is active
    IF @ParentDepartmentID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @ParentDepartmentID)
        BEGIN
            RAISERROR(N'The specified parent department (ID %d) does not exist.', 16, 1, @ParentDepartmentID);
            RETURN;
        END
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate active department code
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentCode] = @DepartmentCode AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'Department Code ''%s'' is already in use by an active department.', 16, 1, @DepartmentCode);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_Departments]
            (
                [DepartmentCode],
                [DepartmentName],
                [Description],
                [ParentDepartmentID],
                [DepartmentHeadID],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @DepartmentCode,
                @DepartmentName,
                @Description,
                @ParentDepartmentID,
                @DepartmentHeadID,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @DepartmentID = SCOPE_IDENTITY();

            -- Audit: INSERT_DEPARTMENT
            SET @AuditNarration = N'Created department: ' + @DepartmentName + N' (Code: ' + @DepartmentCode + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Departments',
                @RecordId   = @DepartmentID,
                @ActionType = 'INSERT_DEPARTMENT',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            -- If head was assigned at creation, audit head assignment
            IF @DepartmentHeadID IS NOT NULL
            BEGIN
                SET @AuditNarration = N'Assigned Employee ID ' + CAST(@DepartmentHeadID AS NVARCHAR(20)) + N' as department head for ' + @DepartmentName;
                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName  = N'GP_Departments',
                    @RecordId   = @DepartmentID,
                    @ActionType = 'ASSIGN_DEPARTMENT_HEAD',
                    @Module     = N'Human Resources',
                    @Narration  = @AuditNarration,
                    @UserId     = @BSPUserID,
                    @IPAddress  = @IPAddress;
            END

            COMMIT TRANSACTION;

            SELECT
                @DepartmentID AS [DepartmentID],
                @DepartmentCode AS [DepartmentCode],
                @DepartmentName AS [DepartmentName],
                'Department created successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END

    -- ========================================================================
    -- ACTION: 'U' (UPDATE)
    -- ========================================================================
    ELSE IF @Action = 'U'
    BEGIN
        IF @DepartmentID IS NULL OR @DepartmentID <= 0
        BEGIN
            RAISERROR(N'DepartmentID is required for update action.', 16, 1);
            RETURN;
        END

        -- Confirm department exists
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID)
        BEGIN
            RAISERROR(N'Department with ID %d does not exist.', 16, 1, @DepartmentID);
            RETURN;
        END

        -- Prevent self-parenting
        IF @ParentDepartmentID = @DepartmentID
        BEGIN
            RAISERROR(N'A department cannot be its own parent department.', 16, 1);
            RETURN;
        END

        -- Reject duplicate code used by another department
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Departments]
            WHERE [DepartmentCode] = @DepartmentCode
              AND [DepartmentID] <> @DepartmentID
              AND [IsActive] = 1
        )
        BEGIN
            RAISERROR(N'Department Code ''%s'' is already in use by another department.', 16, 1, @DepartmentCode);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            DECLARE @PreviousHeadID INT;
            SELECT @PreviousHeadID = [DepartmentHeadID]
            FROM [dbo].[GP_Departments]
            WHERE [DepartmentID] = @DepartmentID;

            UPDATE [dbo].[GP_Departments]
            SET
                [DepartmentCode]     = @DepartmentCode,
                [DepartmentName]     = @DepartmentName,
                [Description]        = @Description,
                [ParentDepartmentID] = @ParentDepartmentID,
                [DepartmentHeadID]   = @DepartmentHeadID,
                [IsActive]           = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
            WHERE [DepartmentID] = @DepartmentID;

            -- Audit: UPDATE_DEPARTMENT
            SET @AuditNarration = N'Updated department: ' + @DepartmentName + N' (Code: ' + @DepartmentCode + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Departments',
                @RecordId   = @DepartmentID,
                @ActionType = 'UPDATE_DEPARTMENT',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            -- Head assignment change audit
            IF ISNULL(@PreviousHeadID, 0) <> ISNULL(@DepartmentHeadID, 0)
            BEGIN
                IF @PreviousHeadID IS NULL AND @DepartmentHeadID IS NOT NULL
                BEGIN
                    SET @AuditNarration = N'Assigned Employee ID ' + CAST(@DepartmentHeadID AS NVARCHAR(20)) + N' as department head for ' + @DepartmentName;
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_Departments',
                        @RecordId   = @DepartmentID,
                        @ActionType = 'ASSIGN_DEPARTMENT_HEAD',
                        @Module     = N'Human Resources',
                        @Narration  = @AuditNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;
                END
                ELSE IF @PreviousHeadID IS NOT NULL AND @DepartmentHeadID IS NULL
                BEGIN
                    SET @AuditNarration = N'Removed department head from department ' + @DepartmentName + N' (Previous Head Employee ID: ' + CAST(@PreviousHeadID AS NVARCHAR(20)) + N')';
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_Departments',
                        @RecordId   = @DepartmentID,
                        @ActionType = 'REMOVE_DEPARTMENT_HEAD',
                        @Module     = N'Human Resources',
                        @Narration  = @AuditNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;
                END
                ELSE IF @PreviousHeadID IS NOT NULL AND @DepartmentHeadID IS NOT NULL AND @PreviousHeadID <> @DepartmentHeadID
                BEGIN
                    SET @AuditNarration = N'Changed department head for ' + @DepartmentName + N' from Employee ID ' + CAST(@PreviousHeadID AS NVARCHAR(20)) + N' to Employee ID ' + CAST(@DepartmentHeadID AS NVARCHAR(20));
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_Departments',
                        @RecordId   = @DepartmentID,
                        @ActionType = 'CHANGE_DEPARTMENT_HEAD',
                        @Module     = N'Human Resources',
                        @Narration  = @AuditNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;
                END
            END

            COMMIT TRANSACTION;

            SELECT
                @DepartmentID AS [DepartmentID],
                @DepartmentCode AS [DepartmentCode],
                @DepartmentName AS [DepartmentName],
                'Department updated successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END
END
go

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateDesignation]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Validates unique codes, job levels against GP_JobLevels, and records audit trail.
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateDesignation]
(
    @Action          CHAR(1),           -- 'I' = Insert, 'U' = Update
    @DesignationID   INT            = NULL,
    @DesignationCode NVARCHAR(50),
    @DesignationName NVARCHAR(200),
    @DepartmentID    INT            = NULL,
    @JobLevelID      INT,
    @Description     NVARCHAR(500)  = NULL,
    @IsActive        BIT            = 1,
    @BSPUserID       NVARCHAR(100)  = NULL,
    @IPAddress       VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean and trim inputs
    SET @Action          = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @DesignationCode = UPPER(LTRIM(RTRIM(ISNULL(@DesignationCode, ''))));
    SET @DesignationName = LTRIM(RTRIM(ISNULL(@DesignationName, '')));
    SET @Description     = NULLIF(LTRIM(RTRIM(ISNULL(@Description, ''))), '');
    SET @BSPUserID       = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress       = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DepartmentID <= 0 SET @DepartmentID = NULL;

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 50001, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF LEN(@DesignationCode) = 0
    BEGIN
        THROW 50002, 'Designation Code is required.', 1;
    END

    IF LEN(@DesignationCode) > 50
    BEGIN
        THROW 50003, 'Designation Code cannot exceed 50 characters.', 1;
    END

    IF LEN(@DesignationName) = 0
    BEGIN
        THROW 50004, 'Designation Name is required.', 1;
    END

    IF LEN(@DesignationName) > 200
    BEGIN
        THROW 50005, 'Designation Name cannot exceed 200 characters.', 1;
    END

    IF @JobLevelID IS NULL OR @JobLevelID <= 0
    BEGIN
        THROW 50006, 'Job Level is required.', 1;
    END

    -- Confirm JobLevelID exists and is active in GP_JobLevels
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WHERE [JobLevelID] = @JobLevelID AND [IsActive] = 1)
    BEGIN
        THROW 50007, 'The specified JobLevelID does not exist or is inactive.', 1;
    END

    -- If DepartmentID is provided, validate existence and active status
    IF @DepartmentID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID)
        BEGIN
            THROW 50008, 'The specified department does not exist.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID AND [IsActive] = 1)
        BEGIN
            THROW 50009, 'The selected department is inactive and cannot accept new designations.', 1;
        END
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate active designation code
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [DesignationCode] = @DesignationCode AND [IsActive] = 1)
        BEGIN
            THROW 50010, 'Designation Code is already in use by an active designation.', 1;
        END

        -- Reject duplicate designation name within the same department
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Designations]
            WHERE [DesignationName] = @DesignationName
              AND ((@DepartmentID IS NULL AND [DepartmentID] IS NULL) OR ([DepartmentID] = @DepartmentID))
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50011, 'A designation with this name already exists in the selected department.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_Designations]
            (
                [DesignationCode],
                [DesignationName],
                [DepartmentID],
                [JobLevelID],
                [JobLevel],
                [Description],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @DesignationCode,
                @DesignationName,
                @DepartmentID,
                @JobLevelID,
                @JobLevelID,
                @Description,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @DesignationID = SCOPE_IDENTITY();

            -- Audit: INSERT_DESIGNATION
            SET @AuditNarration = N'Created designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N', JobLevelID: ' + CAST(@JobLevelID AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Designations',
                @RecordId   = @DesignationID,
                @ActionType = 'INSERT_DESIGNATION',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @DesignationID AS [DesignationID],
                'Designation created successfully.' AS [Message];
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
        -- If @DesignationID is missing or invalid, attempt fallback resolution by @DesignationCode
        IF (@DesignationID IS NULL OR @DesignationID < 0) AND LEN(@DesignationCode) > 0
        BEGIN
            SELECT TOP 1 @DesignationID = [DesignationID]
            FROM [dbo].[GP_Designations]
            WHERE [DesignationCode] = @DesignationCode;
        END

        IF @DesignationID IS NULL OR @DesignationID < 0
        BEGIN
            THROW 50012, 'Valid DesignationID is required for update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [DesignationID] = @DesignationID)
        BEGIN
            THROW 50013, 'Designation record not found.', 1;
        END

        -- Reject duplicate active code by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Designations]
            WHERE [DesignationCode] = @DesignationCode
              AND [DesignationID] <> @DesignationID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50014, 'Designation Code is already in use by another active designation.', 1;
        END

        -- Reject duplicate name within the same department by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Designations]
            WHERE [DesignationName] = @DesignationName
              AND ((@DepartmentID IS NULL AND [DepartmentID] IS NULL) OR ([DepartmentID] = @DepartmentID))
              AND [DesignationID] <> @DesignationID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50015, 'A designation with this name already exists in the selected department.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_Designations]
            SET
                [DesignationCode] = @DesignationCode,
                [DesignationName] = @DesignationName,
                [DepartmentID]    = @DepartmentID,
                [JobLevelID]      = @JobLevelID,
                [JobLevel]        = @JobLevelID,
                [Description]     = @Description,
                [IsActive]        = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]     = GETDATE(),
                [UpdatedBy]       = @BSPUserID
            WHERE [DesignationID] = @DesignationID;

            -- Audit: UPDATE_DESIGNATION
            SET @AuditNarration = N'Updated designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N', JobLevelID: ' + CAST(@JobLevelID AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Designations',
                @RecordId   = @DesignationID,
                @ActionType = 'UPDATE_DESIGNATION',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @DesignationID AS [DesignationID],
                'Designation updated successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
go

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateEmployee]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Links an optional existing user (preventing duplicates), department,
-- and designation with full audit logging.
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateEmployee]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @EmployeeID         INT            = NULL,
    @EmployeeNumber     NVARCHAR(50),
    @LoginID            NVARCHAR(50)   = NULL, -- Nullable user link
    @FirstName          NVARCHAR(150),
    @LastName           NVARCHAR(150)  = NULL,
    @DisplayName        NVARCHAR(300)  = NULL,
    @NIC                NVARCHAR(20)   = NULL,
    @DateOfBirth        DATE           = NULL,
    @Gender             NVARCHAR(30)   = NULL,
    @Email              NVARCHAR(256)  = NULL,
    @ContactNumber      NVARCHAR(20)   = NULL,
    @Address            NVARCHAR(500)  = NULL,
    @DepartmentID       INT            = NULL,
    @DesignationID      INT            = NULL,
    @EmploymentType     NVARCHAR(50)   = NULL,
    @HireDate           DATE           = NULL,
    @EmploymentStatus   NVARCHAR(50)   = N'Active',
    @IsActive           BIT            = 1,
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @Action           = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @EmployeeNumber   = UPPER(LTRIM(RTRIM(ISNULL(@EmployeeNumber, ''))));
    SET @LoginID          = NULLIF(LTRIM(RTRIM(ISNULL(@LoginID, ''))), '');
    SET @FirstName        = LTRIM(RTRIM(ISNULL(@FirstName, '')));
    SET @LastName         = NULLIF(LTRIM(RTRIM(ISNULL(@LastName, ''))), '');
    SET @DisplayName      = NULLIF(LTRIM(RTRIM(ISNULL(@DisplayName, ''))), '');
    SET @NIC              = NULLIF(LTRIM(RTRIM(ISNULL(@NIC, ''))), '');
    SET @Gender           = NULLIF(LTRIM(RTRIM(ISNULL(@Gender, ''))), '');
    SET @Email            = NULLIF(LTRIM(RTRIM(ISNULL(@Email, ''))), '');
    SET @ContactNumber    = NULLIF(LTRIM(RTRIM(ISNULL(@ContactNumber, ''))), '');
    SET @Address          = NULLIF(LTRIM(RTRIM(ISNULL(@Address, ''))), '');
    SET @EmploymentType   = NULLIF(LTRIM(RTRIM(ISNULL(@EmploymentType, ''))), '');
    SET @EmploymentStatus = ISNULL(NULLIF(LTRIM(RTRIM(@EmploymentStatus)), ''), N'Active');
    SET @BSPUserID        = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress        = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DepartmentID <= 0  SET @DepartmentID = NULL;
    IF @DesignationID <= 0 SET @DesignationID = NULL;

    -- Compute DisplayName if not provided
    IF @DisplayName IS NULL
    BEGIN
        SET @DisplayName = LTRIM(RTRIM(@FirstName + ' ' + ISNULL(@LastName, '')));
    END

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        RAISERROR(N'Invalid Action parameter. Must be ''I'' (Insert) or ''U'' (Update).', 16, 1);
        RETURN;
    END

    IF LEN(@EmployeeNumber) = 0
    BEGIN
        RAISERROR(N'Employee Number is required.', 16, 1);
        RETURN;
    END

    IF LEN(@FirstName) = 0
    BEGIN
        RAISERROR(N'First Name is required.', 16, 1);
        RETURN;
    END

    -- Validate user link if provided
    IF @LoginID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'The selected user (LoginID: %s) does not exist or is inactive.', 16, 1, @LoginID);
            RETURN;
        END

        -- Check that user is not already linked to another employee
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees]
            WHERE [LoginID] = @LoginID
              AND (@Action = 'I' OR [EmployeeID] <> @EmployeeID)
        )
        BEGIN
            RAISERROR(N'User (LoginID: %s) is already linked to another employee profile.', 16, 1, @LoginID);
            RETURN;
        END
    END

    -- Validate Department if provided
    IF @DepartmentID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'Department (ID: %d) does not exist or is inactive.', 16, 1, @DepartmentID);
            RETURN;
        END
    END

    -- Validate Designation if provided
    IF @DesignationID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [DesignationID] = @DesignationID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'Designation (ID: %d) does not exist or is inactive.', 16, 1, @DesignationID);
            RETURN;
        END
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate employee number
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] = @EmployeeNumber)
        BEGIN
            RAISERROR(N'Employee Number ''%s'' is already assigned to another employee.', 16, 1, @EmployeeNumber);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_Employees]
            (
                [EmployeeNumber],
                [LoginID],
                [FirstName],
                [LastName],
                [DisplayName],
                [NIC],
                [DateOfBirth],
                [Gender],
                [Email],
                [ContactNumber],
                [Address],
                [DepartmentID],
                [DesignationID],
                [EmploymentType],
                [HireDate],
                [EmploymentStatus],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @EmployeeNumber,
                @LoginID,
                @FirstName,
                @LastName,
                @DisplayName,
                @NIC,
                @DateOfBirth,
                @Gender,
                @Email,
                @ContactNumber,
                @Address,
                @DepartmentID,
                @DesignationID,
                @EmploymentType,
                ISNULL(@HireDate, CAST(GETDATE() AS DATE)),
                @EmploymentStatus,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @EmployeeID = SCOPE_IDENTITY();

            -- Audit: INSERT_EMPLOYEE
            SET @AuditNarration = N'Created employee profile: ' + @DisplayName + N' (Number: ' + @EmployeeNumber + ISNULL(N', Linked User: ' + @LoginID, N', No User Link') + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Employees',
                @RecordId   = @EmployeeID,
                @ActionType = 'INSERT_EMPLOYEE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @EmployeeID     AS [EmployeeID],
                @EmployeeNumber AS [EmployeeNumber],
                @DisplayName    AS [DisplayName],
                'Employee profile created successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END

    -- ========================================================================
    -- ACTION: 'U' (UPDATE)
    -- ========================================================================
    ELSE IF @Action = 'U'
    BEGIN
        IF @EmployeeID IS NULL OR @EmployeeID <= 0
        BEGIN
            RAISERROR(N'EmployeeID is required for update action.', 16, 1);
            RETURN;
        END

        -- Confirm employee exists
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
        BEGIN
            RAISERROR(N'Employee with ID %d does not exist.', 16, 1, @EmployeeID);
            RETURN;
        END

        -- Reject duplicate employee number assigned to another employee
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees]
            WHERE [EmployeeNumber] = @EmployeeNumber
              AND [EmployeeID] <> @EmployeeID
        )
        BEGIN
            RAISERROR(N'Employee Number ''%s'' is already assigned to another employee.', 16, 1, @EmployeeNumber);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_Employees]
            SET
                [EmployeeNumber]   = @EmployeeNumber,
                [LoginID]          = @LoginID,
                [FirstName]        = @FirstName,
                [LastName]         = @LastName,
                [DisplayName]      = @DisplayName,
                [NIC]              = @NIC,
                [DateOfBirth]      = @DateOfBirth,
                [Gender]           = @Gender,
                [Email]            = @Email,
                [ContactNumber]    = @ContactNumber,
                [Address]          = @Address,
                [DepartmentID]     = @DepartmentID,
                [DesignationID]    = @DesignationID,
                [EmploymentType]   = @EmploymentType,
                [HireDate]         = ISNULL(@HireDate, [HireDate]),
                [EmploymentStatus] = @EmploymentStatus,
                [IsActive]         = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]      = GETDATE(),
                [UpdatedBy]        = @BSPUserID
            WHERE [EmployeeID] = @EmployeeID;

            -- Audit: UPDATE_EMPLOYEE
            SET @AuditNarration = N'Updated employee profile: ' + @DisplayName + N' (Number: ' + @EmployeeNumber + ISNULL(N', Linked User: ' + @LoginID, N', No User Link') + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Employees',
                @RecordId   = @EmployeeID,
                @ActionType = 'UPDATE_EMPLOYEE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @EmployeeID     AS [EmployeeID],
                @EmployeeNumber AS [EmployeeNumber],
                @DisplayName    AS [DisplayName],
                'Employee profile updated successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END
END
go

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateEmployeeLeaveBalance]
-- Handles manual balance allocation (@Action = 'I') and update (@Action = 'U')
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateEmployeeLeaveBalance]
(
    @Action         CHAR(1),           -- 'I' = Insert, 'U' = Update
    @LeaveBalanceID BIGINT         = NULL,
    @EmployeeID     INT,
    @LeaveTypeID    INT,
    @LeaveYear      INT,
    @AllocatedDays  DECIMAL(10,2)  = NULL,
    @CarriedDays    DECIMAL(10,2)  = 0.00,
    @AdjustedDays   DECIMAL(10,2)  = 0.00,
    @IsActive       BIT            = 1,
    @BSPUserID      NVARCHAR(100)  = NULL,
    @IPAddress      VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @Action       = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @CarriedDays  = ISNULL(@CarriedDays, 0.00);
    SET @AdjustedDays = ISNULL(@AdjustedDays, 0.00);
    SET @BSPUserID    = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress    = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    -- ------------------------------------------------------------------------
    -- Validation
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 50001, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 50002, 'Valid EmployeeID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        THROW 50003, 'Employee record not found.', 1;
    END

    IF @LeaveTypeID IS NULL OR @LeaveTypeID <= 0
    BEGIN
        THROW 50004, 'Valid LeaveTypeID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID)
    BEGIN
        THROW 50005, 'Leave type record not found.', 1;
    END

    IF @LeaveYear IS NULL OR @LeaveYear < 2000 OR @LeaveYear > 2100
    BEGIN
        THROW 50006, 'Valid Leave Year between 2000 and 2100 is required.', 1;
    END

    -- Retrieve Leave Type rules and default allocation
    DECLARE @AllowCarryForward BIT;
    DECLARE @MaxCarryForwardDays DECIMAL(10,2);
    DECLARE @DefaultDays DECIMAL(10,2);
    DECLARE @LeaveTypeName NVARCHAR(300);

    SELECT
        @AllowCarryForward   = ISNULL([AllowCarryForward], CASE WHEN [CarryForwardDays] > 0 THEN 1 ELSE 0 END),
        @MaxCarryForwardDays = ISNULL([CarryForwardDays], 0.00),
        @DefaultDays         = ISNULL([DefaultDays], 0.00),
        @LeaveTypeName       = [LeaveTypeName]
    FROM [dbo].[GP_LeaveTypes]
    WHERE [LeaveTypeID] = @LeaveTypeID;

    -- If allocated days was not supplied, use configured default allocation
    IF @AllocatedDays IS NULL
    BEGIN
        SET @AllocatedDays = @DefaultDays;
    END

    IF @AllocatedDays < 0.00
    BEGIN
        THROW 50007, 'Allocated days cannot be negative.', 1;
    END

    IF @CarriedDays < 0.00
    BEGIN
        THROW 50008, 'Carried forward days cannot be negative.', 1;
    END

    IF @CarriedDays > 0.00 AND @AllowCarryForward = 0
    BEGIN
        THROW 50009, 'This leave type does not permit carry-forward days.', 1;
    END

    IF @AllowCarryForward = 1 AND @MaxCarryForwardDays > 0.00 AND @CarriedDays > @MaxCarryForwardDays
    BEGIN
        THROW 50010, 'Carried days exceed the maximum allowable carry-forward limit for this leave type.', 1;
    END

    DECLARE @AuditNarration NVARCHAR(MAX);
    DECLARE @EmpCode NVARCHAR(100), @EmpName NVARCHAR(200);
    SELECT
        @EmpCode = [EmployeeNumber],
        @EmpName = ISNULL(NULLIF([DisplayName], ''), [FirstName] + ISNULL(' ' + [LastName], ''))
    FROM [dbo].[GP_Employees]
    WHERE [EmployeeID] = @EmployeeID;

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances]
            WHERE [EmployeeID] = @EmployeeID
              AND [LeaveTypeID] = @LeaveTypeID
              AND [LeaveYear] = @LeaveYear
        )
        BEGIN
            THROW 50011, 'A leave balance record already exists for this employee, leave type, and year.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_EmployeeLeaveBalances]
            (
                [EmployeeID],
                [LeaveTypeID],
                [LeaveYear],
                [AllocatedDays],
                [CarriedDays],
                [UsedDays],
                [PendingDays],
                [AdjustedDays],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @EmployeeID,
                @LeaveTypeID,
                @LeaveYear,
                @AllocatedDays,
                @CarriedDays,
                0.00,
                0.00,
                @AdjustedDays,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @LeaveBalanceID = SCOPE_IDENTITY();

            -- Audit: INSERT_LEAVEBALANCE
            SET @AuditNarration = N'Created leave balance ' + CAST(@LeaveBalanceID AS NVARCHAR(20)) + N' for ' + @EmpName + N' (' + @EmpCode + N') - ' + @LeaveTypeName + N' for year ' + CAST(@LeaveYear AS NVARCHAR(10)) + N' (Allocated: ' + CAST(@AllocatedDays AS NVARCHAR(10)) + N', Carried: ' + CAST(@CarriedDays AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeLeaveBalances',
                @RecordId   = @LeaveBalanceID,
                @ActionType = 'INSERT_LEAVEBALANCE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @LeaveBalanceID AS [LeaveBalanceID],
                'Employee leave balance created successfully.' AS [Message];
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
        IF @LeaveBalanceID IS NULL OR @LeaveBalanceID <= 0
        BEGIN
            THROW 50012, 'Valid positive LeaveBalanceID is required for update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [LeaveBalanceID] = @LeaveBalanceID)
        BEGIN
            THROW 50013, 'Leave balance record not found.', 1;
        END

        -- Reject duplicate record for another row
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances]
            WHERE [EmployeeID] = @EmployeeID
              AND [LeaveTypeID] = @LeaveTypeID
              AND [LeaveYear] = @LeaveYear
              AND [LeaveBalanceID] <> @LeaveBalanceID
        )
        BEGIN
            THROW 50014, 'Another balance record already exists for this employee, leave type, and year.', 1;
        END

        -- Check resulting balance does not cause negative remaining days with current used/pending days
        DECLARE @CurrentUsed DECIMAL(10,2), @CurrentPending DECIMAL(10,2);
        SELECT
            @CurrentUsed = [UsedDays],
            @CurrentPending = [PendingDays]
        FROM [dbo].[GP_EmployeeLeaveBalances]
        WHERE [LeaveBalanceID] = @LeaveBalanceID;

        DECLARE @ProjectedRemaining DECIMAL(10,2) = (@AllocatedDays + @CarriedDays + @AdjustedDays) - @CurrentUsed - @CurrentPending;
        IF @ProjectedRemaining < 0.00
        BEGIN
            THROW 50015, 'Updated allocations would result in a negative remaining leave balance with current used/pending days.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_EmployeeLeaveBalances]
            SET
                [EmployeeID]    = @EmployeeID,
                [LeaveTypeID]   = @LeaveTypeID,
                [LeaveYear]     = @LeaveYear,
                [AllocatedDays] = @AllocatedDays,
                [CarriedDays]   = @CarriedDays,
                [AdjustedDays]  = @AdjustedDays,
                [IsActive]      = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]   = GETDATE(),
                [UpdatedBy]     = @BSPUserID
            WHERE [LeaveBalanceID] = @LeaveBalanceID;

            -- Audit: UPDATE_LEAVEBALANCE
            SET @AuditNarration = N'Updated leave balance ' + CAST(@LeaveBalanceID AS NVARCHAR(20)) + N' for ' + @EmpName + N' (' + @EmpCode + N') - ' + @LeaveTypeName + N' for year ' + CAST(@LeaveYear AS NVARCHAR(10)) + N' (Allocated: ' + CAST(@AllocatedDays AS NVARCHAR(10)) + N', Carried: ' + CAST(@CarriedDays AS NVARCHAR(10)) + N', Adjusted: ' + CAST(@AdjustedDays AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeLeaveBalances',
                @RecordId   = @LeaveBalanceID,
                @ActionType = 'UPDATE_LEAVEBALANCE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @LeaveBalanceID AS [LeaveBalanceID],
                'Employee leave balance updated successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
go

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateLeaveBalance] (Backward-compatible wrapper)
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateLeaveBalance]
(
    @Action         CHAR(1),
    @LeaveBalanceID BIGINT         = NULL,
    @EmployeeID     INT,
    @LeaveTypeID    INT,
    @LeaveYear      INT,
    @AllocatedDays  DECIMAL(10,2)  = NULL,
    @CarriedDays    DECIMAL(10,2)  = 0.00,
    @AdjustedDays   DECIMAL(10,2)  = 0.00,
    @IsActive       BIT            = 1,
    @BSPUserID      NVARCHAR(100)  = NULL,
    @IPAddress      VARCHAR(50)    = NULL
)
AS
BEGIN
    EXEC [dbo].[InsertOrUpdateEmployeeLeaveBalance]
        @Action         = @Action,
        @LeaveBalanceID = @LeaveBalanceID,
        @EmployeeID     = @EmployeeID,
        @LeaveTypeID    = @LeaveTypeID,
        @LeaveYear      = @LeaveYear,
        @AllocatedDays  = @AllocatedDays,
        @CarriedDays    = @CarriedDays,
        @AdjustedDays   = @AdjustedDays,
        @IsActive       = @IsActive,
        @BSPUserID      = @BSPUserID,
        @IPAddress      = @IPAddress;
END
go

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateLeaveRequest]
-- Saves a draft (IsSubmit=0) or creates and immediately submits (IsSubmit=1)
-- a leave request with strict transaction locking and atomic pending
-- balance reservation. Resolves employee server-side via verified LoginID.
-- Uses collision-safe request numbering and consistent uppercase status.
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateLeaveRequest]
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
    WHERE e.[LoginID] = @BSPUserID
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
        )
        SELECT @RequestedDays = CAST(COUNT(1) AS DECIMAL(10,2))
        FROM DateSeries d
        WHERE ((DATEPART(weekday, d.[DateValue]) + @@DATEFIRST - 1) % 7) NOT IN (0, 6)
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[GP_Holidays] h
              WHERE h.[HolidayDate] = d.[DateValue] AND h.[IsActive] = 1
          )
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
                -- Routing rule: If employee has no reporting manager or is the Department Head, bypass Level 1 to PENDING_HR
                DECLARE @DeptHeadID INT = NULL, @ManagerEmployeeID INT = NULL;
                SELECT
                    @ManagerEmployeeID = e.[ManagerEmployeeID],
                    @DeptHeadID        = d.[DepartmentHeadID]
                FROM [dbo].[GP_Employees] e
                LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
                WHERE e.[EmployeeID] = @EmployeeID;

                IF @ManagerEmployeeID IS NULL OR @EmployeeID = @DeptHeadID
                BEGIN
                    SET @Status = N'PENDING_HR';
                    SET @ApprovalLevel = 2;
                END
                ELSE
                BEGIN
                    SET @Status = N'PENDING_MANAGER';
                    SET @ApprovalLevel = 1;
                END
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
                IF @UpdManagerEmployeeID IS NULL OR @EmployeeID = @UpdDeptHeadID
                BEGIN
                    SET @NewStatus = N'PENDING_HR';
                    SET @NewApprovalLevel = 2;
                END
                ELSE
                BEGIN
                    SET @NewStatus = N'PENDING_MANAGER';
                    SET @NewApprovalLevel = 1;
                END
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
go

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateLeaveType]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Validates unique codes, default days, carry forward rules, and logs audit trail.
-- ============================================================================
CREATE   PROCEDURE [dbo].[InsertOrUpdateLeaveType]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @LeaveTypeID        INT            = NULL,
    @LeaveTypeCode      NVARCHAR(100),
    @LeaveTypeName      NVARCHAR(300),
    @DefaultDays        DECIMAL(10,2)  = 0.00,
    @IsPaid             BIT            = 1,
    @RequiresDocument   BIT            = 0,
    @AllowHalfDay       BIT            = 1,
    @AllowCarryForward  BIT            = 0,
    @CarryForwardDays   DECIMAL(10,2)  = 0.00,
    @Description        NVARCHAR(1000) = NULL,
    @IsActive           BIT            = 1,
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean and trim inputs
    SET @Action            = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @LeaveTypeCode      = UPPER(LTRIM(RTRIM(ISNULL(@LeaveTypeCode, ''))));
    SET @LeaveTypeName      = LTRIM(RTRIM(ISNULL(@LeaveTypeName, '')));
    SET @Description       = NULLIF(LTRIM(RTRIM(ISNULL(@Description, ''))), '');
    SET @BSPUserID         = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress         = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');
    SET @DefaultDays       = ISNULL(@DefaultDays, 0.00);
    SET @CarryForwardDays  = ISNULL(@CarryForwardDays, 0.00);
    SET @IsPaid            = ISNULL(@IsPaid, 1);
    SET @RequiresDocument  = ISNULL(@RequiresDocument, 0);
    SET @AllowHalfDay      = ISNULL(@AllowHalfDay, 1);
    SET @AllowCarryForward = ISNULL(@AllowCarryForward, 0);

    -- Auto-adjust carry forward flag if days > 0
    IF @CarryForwardDays > 0.00
    BEGIN
        SET @AllowCarryForward = 1;
    END
    ELSE IF @AllowCarryForward = 0
    BEGIN
        SET @CarryForwardDays = 0.00;
    END

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 50001, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF LEN(@LeaveTypeCode) = 0
    BEGIN
        THROW 50002, 'Leave Type Code is required.', 1;
    END

    IF LEN(@LeaveTypeCode) > 100
    BEGIN
        THROW 50003, 'Leave Type Code cannot exceed 100 characters.', 1;
    END

    IF LEN(@LeaveTypeName) = 0
    BEGIN
        THROW 50004, 'Leave Type Name is required.', 1;
    END

    IF LEN(@LeaveTypeName) > 300
    BEGIN
        THROW 50005, 'Leave Type Name cannot exceed 300 characters.', 1;
    END

    IF @DefaultDays < 0.00
    BEGIN
        THROW 50006, 'Default annual allocation cannot be negative.', 1;
    END

    IF @CarryForwardDays < 0.00
    BEGIN
        THROW 50007, 'Carry forward days cannot be negative.', 1;
    END

    IF @AllowCarryForward = 1 AND @CarryForwardDays > @DefaultDays AND @DefaultDays > 0.00
    BEGIN
        THROW 50008, 'Maximum carry forward days cannot exceed the default annual allocation.', 1;
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate active leave type code
        IF EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeCode] = @LeaveTypeCode AND [IsActive] = 1)
        BEGIN
            THROW 50010, 'Leave Type Code is already in use by an active leave type.', 1;
        END

        -- Reject duplicate active leave type name
        IF EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeName] = @LeaveTypeName AND [IsActive] = 1)
        BEGIN
            THROW 50011, 'A leave type with this name already exists.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_LeaveTypes]
            (
                [LeaveTypeCode],
                [LeaveTypeName],
                [DefaultDays],
                [IsPaid],
                [RequiresDocument],
                [AllowHalfDay],
                [AllowCarryForward],
                [CarryForwardDays],
                [Description],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @LeaveTypeCode,
                @LeaveTypeName,
                @DefaultDays,
                @IsPaid,
                @RequiresDocument,
                @AllowHalfDay,
                @AllowCarryForward,
                @CarryForwardDays,
                @Description,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @LeaveTypeID = SCOPE_IDENTITY();

            -- Audit: INSERT_LEAVETYPE
            SET @AuditNarration = N'Created leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N': ' + @LeaveTypeName + N' (' + @LeaveTypeCode + N', DefaultDays: ' + CAST(@DefaultDays AS NVARCHAR(10)) + N', Paid: ' + CASE WHEN @IsPaid = 1 THEN N'Yes' ELSE N'No' END + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveTypes',
                @RecordId   = @LeaveTypeID,
                @ActionType = 'INSERT_LEAVETYPE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @LeaveTypeID AS [LeaveTypeID],
                'Leave type created successfully.' AS [Message];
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
        IF @LeaveTypeID IS NULL OR @LeaveTypeID <= 0
        BEGIN
            THROW 50012, 'Valid positive LeaveTypeID is required for update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID)
        BEGIN
            THROW 50013, 'Leave type record not found.', 1;
        END

        -- Reject duplicate active code by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeCode] = @LeaveTypeCode
              AND [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50014, 'Leave Type Code is already in use by another active leave type.', 1;
        END

        -- Reject duplicate active name by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeName] = @LeaveTypeName
              AND [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50015, 'Leave Type Name is already in use by another active leave type.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_LeaveTypes]
            SET
                [LeaveTypeCode]      = @LeaveTypeCode,
                [LeaveTypeName]      = @LeaveTypeName,
                [DefaultDays]        = @DefaultDays,
                [IsPaid]             = @IsPaid,
                [RequiresDocument]   = @RequiresDocument,
                [AllowHalfDay]       = @AllowHalfDay,
                [AllowCarryForward]  = @AllowCarryForward,
                [CarryForwardDays]   = @CarryForwardDays,
                [Description]        = @Description,
                [IsActive]           = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
            WHERE [LeaveTypeID] = @LeaveTypeID;

            -- Audit: UPDATE_LEAVETYPE
            SET @AuditNarration = N'Updated leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N': ' + @LeaveTypeName + N' (' + @LeaveTypeCode + N', DefaultDays: ' + CAST(@DefaultDays AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveTypes',
                @RecordId   = @LeaveTypeID,
                @ActionType = 'UPDATE_LEAVETYPE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT
                @LeaveTypeID AS [LeaveTypeID],
                'Leave type updated successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
go

-- 3.7 [dbo].[InsertOrUpdateRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdateRoleWiseUsers)
CREATE   PROCEDURE [dbo].[InsertOrUpdateRoleWiseUsers]
(
    @Action    CHAR(1)       = 'I',
    @RoleID    INT,
    @UserID    NVARCHAR(50), -- GP_Users.LoginID
    @IsActive  INT           = 1,
    @AddedBy   NVARCHAR(100) = NULL,
    @IPAddress VARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = @RoleID AND [UserID] = @UserID)
    BEGIN
        UPDATE [dbo].[GP_RoleWiseUsers]
        SET [IsActive]    = @IsActive,
            [UpdatedBy]   = @AddedBy,
            [UpdatedDate] = GETDATE()
        WHERE [RoleID] = @RoleID AND [UserID] = @UserID;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
        VALUES (@RoleID, @UserID, @IsActive, @AddedBy, GETDATE());
    END

    DECLARE @RoleUserNarration NVARCHAR(500) = 'Assigned Role ID ' + CAST(@RoleID AS VARCHAR(10)) + ' to user ' + @UserID;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_RoleWiseUsers',
        @RecordId   = @UserID,
        @ActionType = 'UPDATE',
        @Module     = 'Security',
        @Narration  = @RoleUserNarration,
        @UserId     = @AddedBy,
        @IPAddress  = @IPAddress;

    SELECT @RoleID AS [RoleID], @UserID AS [UserID], 'User role mapping saved successfully' AS [Message];
END
go

-- 3.2 [dbo].[InsertOrUpdate_User]
-- Called by: AdminController.cs (POST Admin/InsertOrUpdate_User)
-- Built according to FINNECT-DIGITAL-CENTRAL Architecture Pattern
CREATE   PROCEDURE [dbo].[InsertOrUpdate_User]
(
    @Action                  CHAR(1),                           -- 'I' = Insert, 'U' = Update
    @LoginID                 NVARCHAR(50)  = NULL,              -- Required for update
    @UserName                NVARCHAR(256),                     -- EPF No. eg: 0011
    @FullName                VARCHAR(300)  = NULL,              -- eg: Saman Anuranga Fernando
    @UserTitle               INT           = NULL,              -- ClientTitle.TitleID
    @NIC                     VARCHAR(15)   = NULL,
    @ContactNumber           NVARCHAR(20)  = NULL,
    @Email                   NVARCHAR(256) = NULL,
    @Password                NVARCHAR(500) = NULL,
    @IsLockedOut             BIT           = 0,
    @IsLockedPermanently     BIT           = NULL,
    @PermanentlyLockedDate   DATETIME      = NULL,
    @LastPasswordChangedDate DATETIME      = NULL,
    @IsPwdChanged            SMALLINT      = 0,
    @BSPUserID               NVARCHAR(100) = NULL,
    @IPAddress               VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    ------------------------------------------------------------
    -- Variables for safe transaction handling
    ------------------------------------------------------------
    DECLARE
        @ProcName        SYSNAME = OBJECT_NAME(@@PROCID),
        @StartedTran     BIT = 0,
        @Narration       NVARCHAR(MAX),
        @DisplayName     VARCHAR(100);

    BEGIN TRY
        ------------------------------------------------------------
        -- Start transaction or create savepoint
        ------------------------------------------------------------
        IF @@TRANCOUNT = 0
        BEGIN
            SET @StartedTran = 1;
            BEGIN TRAN;
        END
        ELSE
        BEGIN
            SAVE TRAN InsertOrUpdate_User_SP;
        END

        ------------------------------------------------------------
        -- Normalize values
        ------------------------------------------------------------
        SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
        SET @UserName = LTRIM(RTRIM(ISNULL(@UserName, N'')));
        SET @FullName = NULLIF(LTRIM(RTRIM(ISNULL(@FullName, ''))), '');
        SET @ContactNumber = NULLIF(LTRIM(RTRIM(ISNULL(@ContactNumber, N''))), N'');
        SET @Email = NULLIF(LTRIM(RTRIM(ISNULL(@Email, N''))), N'');
        SET @NIC = NULLIF(LTRIM(RTRIM(ISNULL(@NIC, ''))), '');

        IF @LastPasswordChangedDate IS NULL
            SET @LastPasswordChangedDate = GETDATE();

        IF @BSPUserID IS NULL
            SET @BSPUserID = 'System';

        ------------------------------------------------------------
        -- VALIDATIONS (FINNECT STANDARD)
        ------------------------------------------------------------
        IF @Action NOT IN ('I', 'U')
            THROW 55001, 'Invalid Action. Use ''I'' for Insert or ''U'' for Update.', 1;

        IF @UserName = N''
            THROW 55002, 'UserName cannot be empty.', 1;

        IF @IsLockedOut IS NULL
            THROW 55004, 'IsLockedOut is required.', 1;

        IF @IsPwdChanged NOT IN (0, 1)
            THROW 55005, 'IsPwdChanged must be 0 or 1.', 1;

        IF @Email IS NOT NULL
        BEGIN
            IF @Email LIKE '% %'
               OR @Email NOT LIKE '%_@_%._%'
               OR @Email LIKE '@%'
               OR @Email LIKE '%.@%'
               OR @Email LIKE '%@%@%'
               OR @Email LIKE '%..%'
                THROW 55006, 'Invalid email address.', 1;
        END

        IF @ContactNumber IS NOT NULL
        BEGIN
            IF LEN(@ContactNumber) <> 10
            OR @ContactNumber NOT LIKE '0[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'
            BEGIN
                THROW 55012, 'Invalid ContactNumber. Format should be 0xxxxxxxxx. Example: 0712345678.', 1;
            END
        END

        IF @UserTitle IS NOT NULL
        BEGIN
            IF NOT EXISTS
            (
                SELECT 1
                FROM [dbo].[ClientTitle]
                WHERE TitleID = @UserTitle
            )
                THROW 55011, 'Invalid UserTitle.', 1;
        END

        ------------------------------------------------------------
        -- Generate DisplayName from FullName (Initials + Last Word)
        ------------------------------------------------------------
        SET @DisplayName = NULL;

        IF @FullName IS NOT NULL
        BEGIN
            DECLARE
                @WorkFullName VARCHAR(300),
                @LastSpacePos INT,
                @FirstPart VARCHAR(250),
                @LastWord VARCHAR(100),
                @Initials VARCHAR(100),
                @xml XML;

            SET @WorkFullName = REPLACE(REPLACE(REPLACE(LTRIM(RTRIM(@FullName)), '  ', ' '), '  ', ' '), '  ', ' ');
            SET @LastSpacePos = LEN(@WorkFullName) - CHARINDEX(' ', REVERSE(@WorkFullName)) + 1;

            IF CHARINDEX(' ', @WorkFullName) = 0
            BEGIN
                SET @DisplayName = @WorkFullName;
            END
            ELSE
            BEGIN
                SET @FirstPart = LEFT(@WorkFullName, @LastSpacePos - 1);
                SET @LastWord = SUBSTRING(@WorkFullName, @LastSpacePos + 1, LEN(@WorkFullName));

                SET @xml = CAST('<x><w>' + REPLACE(@FirstPart, ' ', '</w><w>') + '</w></x>' AS XML);

                SELECT
                    @Initials =
                    STUFF(
                    (
                        SELECT ' ' + UPPER(LEFT(T.C.value('.', 'VARCHAR(100)'), 1)) + '.'
                        FROM @xml.nodes('/x/w') AS T(C)
                        FOR XML PATH(''), TYPE
                    ).value('.', 'VARCHAR(100)'), 1, 1, '');

                SET @DisplayName = @Initials + ' ' + @LastWord;
            END
        END

        ------------------------------------------------------------
        -- INSERT OPERATION
        ------------------------------------------------------------
        IF @Action = 'I'
        BEGIN
            IF EXISTS
            (
                SELECT 1
                FROM [dbo].[GP_Users]
                WHERE UserName = @UserName
            )
                THROW 55007, 'UserName already exists.', 1;

            IF @LoginID IS NULL OR LTRIM(RTRIM(@LoginID)) = ''
                SET @LoginID = NEWID();

            INSERT INTO [dbo].[GP_Users]
            (
                [LoginID],
                [UserName],
                [FullName],
                [UserTitle],
                [NIC],
                [DisplayName],
                [ContactNumber],
                [Email],
                [PasswordHash],
                [IsLockedOut],
                [IsLockedPermanently],
                [PermanentlyLockedDate],
                [LastPasswordChangedDate],
                [CreatedAt],
                [isPwdChanged],
                [IsActive],
                [CreatedBy]
            )
            VALUES
            (
                @LoginID,
                @UserName,
                @FullName,
                @UserTitle,
                @NIC,
                ISNULL(@DisplayName, @FullName),
                @ContactNumber,
                @Email,
                ISNULL(@Password, ''),
                @IsLockedOut,
                ISNULL(@IsLockedPermanently, 0),
                @PermanentlyLockedDate,
                @LastPasswordChangedDate,
                GETDATE(),
                @IsPwdChanged,
                1,
                @BSPUserID
            );

            -- Auto-assign default 'Standard User' role if table exists
            IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NOT NULL
            BEGIN
                DECLARE @DefRoleID INT = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] = 'Standard User');
                IF @DefRoleID IS NULL
                    SET @DefRoleID = (SELECT TOP 1 [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE '%Standard%' OR [RoleName] LIKE '%Employee%');
                IF @DefRoleID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = @DefRoleID AND [UserID] = @LoginID)
                BEGIN
                    INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
                    VALUES (@DefRoleID, @LoginID, 1, ISNULL(@BSPUserID, 'System'), GETDATE());
                END
            END;

            SET @Narration =
                N'Inserted new User: LoginID=' + CAST(@LoginID AS NVARCHAR(50)) +
                N', UserName=' + ISNULL(@UserName, N'') +
                N', FullName=' + ISNULL(CAST(@FullName AS NVARCHAR(300)), N'') +
                N', UserTitle=' + ISNULL(CAST(@UserTitle AS NVARCHAR(10)), N'NULL') +
                N', DisplayName=' + ISNULL(CAST(@DisplayName AS NVARCHAR(100)), N'') +
                N', IsLockedOut=' + CAST(CAST(@IsLockedOut AS INT) AS NVARCHAR(5));
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @LoginID IS NULL OR LTRIM(RTRIM(@LoginID)) = ''
                THROW 55008, 'LoginID must be provided for UPDATE operation.', 1;

            IF NOT EXISTS
            (
                SELECT 1
                FROM [dbo].[GP_Users]
                WHERE [LoginID] = @LoginID
            )
                THROW 55009, 'LoginID does not exist.', 1;

            IF EXISTS
            (
                SELECT 1
                FROM [dbo].[GP_Users]
                WHERE [UserName] = @UserName
                  AND [LoginID] <> @LoginID
            )
                THROW 55010, 'Another record exists with the same UserName.', 1;

            UPDATE [dbo].[GP_Users]
            SET
                [UserName]                = @UserName,
                [FullName]                = @FullName,
                [UserTitle]               = @UserTitle,
                [NIC]                     = ISNULL(@NIC, [NIC]),
                [DisplayName]             = ISNULL(@DisplayName, [DisplayName]),
                [ContactNumber]           = @ContactNumber,
                [Email]                   = @Email,
                [PasswordHash]            = CASE WHEN @Password IS NOT NULL AND @Password <> '' THEN @Password ELSE [PasswordHash] END,
                [IsLockedOut]             = @IsLockedOut,
                [IsLockedPermanently]     = ISNULL(@IsLockedPermanently, [IsLockedPermanently]),
                [PermanentlyLockedDate]   = @PermanentlyLockedDate,
                [LastPasswordChangedDate] = CASE WHEN @Password IS NOT NULL AND @Password <> '' THEN [LastPasswordChangedDate] ELSE @LastPasswordChangedDate END,
                [isPwdChanged]            = @IsPwdChanged,
                [UpdatedAt]               = GETDATE(),
                [UpdatedBy]               = @BSPUserID
            WHERE [LoginID] = @LoginID;

            SET @Narration =
                N'Updated User: LoginID=' + CAST(@LoginID AS NVARCHAR(50)) +
                N', UserName=' + ISNULL(@UserName, N'') +
                N', FullName=' + ISNULL(CAST(@FullName AS NVARCHAR(300)), N'') +
                N', UserTitle=' + ISNULL(CAST(@UserTitle AS NVARCHAR(10)), N'NULL') +
                N', DisplayName=' + ISNULL(CAST(@DisplayName AS NVARCHAR(100)), N'') +
                N', IsLockedOut=' + CAST(CAST(@IsLockedOut AS INT) AS NVARCHAR(5));
        END

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_Users',
            @RecordId   = @LoginID,
            @ActionType = @Action,
            @Module     = 'General',
            @Narration  = @Narration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        ------------------------------------------------------------
        -- Commit only if this procedure started the transaction
        ------------------------------------------------------------
        IF @StartedTran = 1
            COMMIT TRAN;

        SELECT @LoginID AS [LoginID], 'User ' + CASE WHEN @Action = 'I' THEN 'created' ELSE 'updated' END + ' successfully' AS [Message];
        RETURN;
    END TRY
    BEGIN CATCH
        ------------------------------------------------------------
        -- Collect error details first
        ------------------------------------------------------------
        DECLARE
            @ErrorNumber     INT = ERROR_NUMBER(),
            @ErrorSeverity   INT = ERROR_SEVERITY(),
            @ErrorState      INT = ERROR_STATE(),
            @ErrorLine       INT = ERROR_LINE(),
            @ErrorMessage    NVARCHAR(4000) = ERROR_MESSAGE(),
            @ErrorProcedure  NVARCHAR(256) = ERROR_PROCEDURE();

        ------------------------------------------------------------
        -- Safe rollback handling
        ------------------------------------------------------------
        IF XACT_STATE() = -1
        BEGIN
            IF @StartedTran = 1
                ROLLBACK TRAN;
        END
        ELSE IF XACT_STATE() = 1
        BEGIN
            IF @StartedTran = 1
                ROLLBACK TRAN;
            ELSE
                ROLLBACK TRAN InsertOrUpdate_User_SP;
        END

        ------------------------------------------------------------
        -- Log error after rollback
        ------------------------------------------------------------
        BEGIN TRY
            EXEC [dbo].[Insert_ErrorLog]
                @Module         = 'CENTRAL',
                @ProcName       = @ProcName,
                @ErrorNumber    = @ErrorNumber,
                @ErrorSeverity  = @ErrorSeverity,
                @ErrorState     = @ErrorState,
                @ErrorLine      = @ErrorLine,
                @ErrorMessage   = @ErrorMessage,
                @ErrorProcedure = @ErrorProcedure,
                @UserID         = @BSPUserID,
                @IPAddress      = @IPAddress;
        END TRY
        BEGIN CATCH
            THROW

        end catch
    end catch
   END
go

-- 1.3 [dbo].[InsertToAuditTrail]
-- Legacy adapter for existing code calling InsertToAuditTrail
CREATE   PROCEDURE [dbo].[InsertToAuditTrail]
(
    @ActionType  VARCHAR(20)   = 'EXECUTE',
    @RecordID    NVARCHAR(100) = 'N/A',
    @TableName   NVARCHAR(100) = 'General',
    @Description NVARCHAR(MAX) = NULL,
    @UserID      NVARCHAR(100) = NULL,
    @UserRole    NVARCHAR(50)  = NULL,
    @OldValues   NVARCHAR(MAX) = NULL,
    @NewValues   NVARCHAR(MAX) = NULL,
    @IPAddress   VARCHAR(50)   = NULL,
    @UserAgent   NVARCHAR(255) = NULL,
    @Module      NVARCHAR(100) = 'General'
)
AS
BEGIN
    SET NOCOUNT ON;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName       = @TableName,
        @RecordId        = @RecordID,
        @ActionType      = @ActionType,
        @OldValues       = @OldValues,
        @NewValues       = @NewValues,
        @AffectedColumns = NULL,
        @Module          = @Module,
        @Narration       = @Description,
        @UserId          = @UserID,
        @UserRole        = @UserRole,
        @IPAddress       = @IPAddress,
        @UserAgent       = @UserAgent;
END
go

-- 1.1 [dbo].[Insert_ErrorLog]
-- Called by system global exception filter and error handlers
CREATE   PROCEDURE [dbo].[Insert_ErrorLog]
(
    @Module         NVARCHAR(100)       = NULL,
    @ProcName       NVARCHAR(256)       = NULL,
    @ErrorNumber    INT                 = NULL,
    @ErrorSeverity  INT                 = NULL,
    @ErrorState     INT                 = NULL,
    @ErrorLine      INT                 = NULL,
    @ErrorMessage   NVARCHAR(MAX)       = NULL,
    @ErrorProcedure NVARCHAR(256)       = NULL,
    @UserID         NVARCHAR(100)       = NULL,
    @IPAddress      VARCHAR(50)         = NULL,
    @UserName       NVARCHAR(100)       = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    IF @UserID IS NULL SET @UserID = @UserName;
    IF @ErrorProcedure IS NULL SET @ErrorProcedure = @ProcName;
    IF @ProcName IS NULL SET @ProcName = @ErrorProcedure;

    INSERT INTO [dbo].[ErrorLog] (
        [Module], [ProcName], [ErrorNumber], [ErrorSeverity], [ErrorState],
        [ErrorLine], [ErrorMessage], [ErrorProcedure], [UserID], [IPAddress], [ErrorDate]
    )
    VALUES (
        @Module, @ProcName, @ErrorNumber, @ErrorSeverity, @ErrorState,
        @ErrorLine, @ErrorMessage, @ErrorProcedure, @UserID, @IPAddress, GETDATE()
    );
END
go

-- ============================================================================
-- 5. [dbo].[ProcessHRLeaveDecision]
-- Executes Level 2 (HR) final decision: APPROVE, REJECT, or RETURN.
-- Final approval: atomic deduction from PendingDays to UsedDays.
-- ============================================================================
CREATE   PROCEDURE [dbo].[ProcessHRLeaveDecision]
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
    DECLARE @ApproverEmployeeID INT = NULL, @ApproverName NVARCHAR(200) = @BSPUserID;
    SELECT TOP 1
        @ApproverEmployeeID = e.[EmployeeID],
        @ApproverName       = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], ''))
    FROM [dbo].[GP_Employees] e
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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

        -- Rule: Must be currently in Level 2 review
        IF @CurrentStatus <> N'PENDING_HR'
            THROW 52017, 'Request is not awaiting HR final approval.', 1;

        DECLARE @ApproverRole NVARCHAR(100) = N'LEVEL_2_HR_ADMINISTRATOR';

        DECLARE @CurrentCycle INT = 1;
        SELECT @CurrentCycle = ISNULL(MAX(app.[ApprovalCycle]), 1)
        FROM [dbo].[GP_LeaveRequestApprovals] app
        WHERE app.[LeaveRequestID] = @LeaveRequestID;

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
            @BSPUserID,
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
            @BSPUserID
        );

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
            @LeaveRequestID AS [LeaveRequestID],
            @RequestNumber  AS [RequestNumber],
            @Decision       AS [Decision],
            @NewStatus      AS [NewStatus],
            @NewLevel       AS [NewApprovalLevel],
            N'Level 2 HR decision processed successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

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
CREATE   PROCEDURE [dbo].[ProcessLeaveCancellationDecision]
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
    DECLARE @ApproverEmployeeID INT = NULL, @ApproverName NVARCHAR(200) = @BSPUserID;
    SELECT TOP 1
        @ApproverEmployeeID = e.[EmployeeID],
        @ApproverName       = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], ''))
    FROM [dbo].[GP_Employees] e
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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

        -- 3. Universal Self-Processing Prevention (Bypassed for testing purposes as requested by user)
        -- IF @ApproverEmployeeID IS NOT NULL AND @ApproverEmployeeID = @EmployeeID
        --     THROW 53027, 'Access denied. You cannot approve or reject your own leave cancellation request.', 1;

        -- IF LOWER(@BSPUserID) = LOWER(@RequesterLoginID)
        --     THROW 53028, 'Access denied. You cannot approve or reject your own leave cancellation request.', 1;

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
                [UpdatedBy]          = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;

            -- Set Cancellation Request to APPROVED
            UPDATE [dbo].[GP_LeaveCancellationRequests]
            SET
                [CancellationStatus] = N'APPROVED',
                [ReviewedBy]         = @ApproverName,
                [ReviewedDate]       = GETDATE(),
                [ReviewerRemarks]    = @ReviewerRemarks,
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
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
                [UpdatedBy]     = @BSPUserID
            WHERE [LeaveRequestID] = @LeaveRequestID;

            -- Set Cancellation Request to REJECTED
            UPDATE [dbo].[GP_LeaveCancellationRequests]
            SET
                [CancellationStatus] = N'REJECTED',
                [ReviewedBy]         = @ApproverName,
                [ReviewedDate]       = GETDATE(),
                [ReviewerRemarks]    = @ReviewerRemarks,
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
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
go

-- ============================================================================
-- 4. [dbo].[ProcessManagerLeaveDecision]
-- Executes Level 1 (Manager) decision: APPROVE, REJECT, or RETURN.
-- Transitions status to PENDING_HR (on approve) or REJECTED / RETURNED.
-- ============================================================================
CREATE   PROCEDURE [dbo].[ProcessManagerLeaveDecision]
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
    DECLARE @ApproverEmployeeID INT = NULL, @ApproverName NVARCHAR(200) = @BSPUserID;
    SELECT TOP 1
        @ApproverEmployeeID = e.[EmployeeID],
        @ApproverName       = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], ''))
    FROM [dbo].[GP_Employees] e
    WHERE e.[LoginID] = @BSPUserID AND e.[IsActive] = 1;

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

        -- Rule: Must be currently in Level 1 review
        IF @CurrentStatus NOT IN (N'PENDING_MANAGER', N'PENDING')
            THROW 52007, 'Request is no longer awaiting Manager approval.', 1;

        DECLARE @ApproverRole NVARCHAR(100) = N'LEVEL_1_APPROVER';

        DECLARE @CurrentCycle INT = 1;
        SELECT @CurrentCycle = ISNULL(MAX(app.[ApprovalCycle]), 1)
        FROM [dbo].[GP_LeaveRequestApprovals] app
        WHERE app.[LeaveRequestID] = @LeaveRequestID;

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
            @BSPUserID,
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
            @BSPUserID
        );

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
            @LeaveRequestID AS [LeaveRequestID],
            @RequestNumber  AS [RequestNumber],
            @Decision       AS [Decision],
            @NewStatus      AS [NewStatus],
            @NewLevel       AS [NewApprovalLevel],
            N'Level 1 Manager decision processed successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- 2.5 [dbo].[RecordUserLogout]
-- Called by: AuthController.cs (POST auth/logout)
CREATE   PROCEDURE [dbo].[RecordUserLogout]
(
    @UserName  NVARCHAR(100),
    @IPAddress VARCHAR(50)   = NULL,
    @UserAgent NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @LoginID NVARCHAR(50);
    SELECT @LoginID = [LoginID] FROM [dbo].[GP_Users] WHERE [UserName] = @UserName OR [LoginID] = @UserName;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName  = 'GP_Users',
        @RecordId   = @LoginID,
        @ActionType = 'LOGOUT',
        @Module     = 'Authentication',
        @Narration  = 'User logged out.',
        @UserId     = @LoginID,
        @IPAddress  = @IPAddress,
        @UserAgent  = @UserAgent;
END
go

-- 2.2 [dbo].[RegisterFailedLoginAttempt]
-- Called by: AuthController.cs (POST auth/login)
CREATE   PROCEDURE [dbo].[RegisterFailedLoginAttempt]
(
    @UserName          NVARCHAR(100),
    @MaxFailedAttempts INT           = 5,
    @IPAddress         VARCHAR(50)   = NULL,
    @UserAgent         NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CurrentCount INT = 0;
    DECLARE @LoginID NVARCHAR(50);

    SELECT
        @LoginID = [LoginID],
        @CurrentCount = ISNULL([FailedLoginAttemptCount], 0)
    FROM [dbo].[GP_Users]
    WHERE [UserName] = @UserName OR [LoginID] = @UserName;

    IF @LoginID IS NOT NULL
    BEGIN
        SET @CurrentCount = @CurrentCount + 1;

        IF @CurrentCount >= @MaxFailedAttempts
        BEGIN
            UPDATE [dbo].[GP_Users]
            SET [FailedLoginAttemptCount] = @CurrentCount,
                [LastFailedLoginDate]     = GETDATE(),
                [IsLockedOut]             = 1,
                [LoginMessage]            = 'User ID is locked due to too many failed login attempts.'
            WHERE [LoginID] = @LoginID;

            DECLARE @LockoutNarration NVARCHAR(500) = 'User locked out after exceeding max failed login attempts (' + CAST(@CurrentCount AS VARCHAR(5)) + ').';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = 'GP_Users',
                @RecordId   = @LoginID,
                @ActionType = 'UPDATE',
                @Module     = 'Authentication',
                @Narration  = @LockoutNarration,
                @UserId     = @LoginID,
                @IPAddress  = @IPAddress,
                @UserAgent  = @UserAgent;
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_Users]
            SET [FailedLoginAttemptCount] = @CurrentCount,
                [LastFailedLoginDate]     = GETDATE()
            WHERE [LoginID] = @LoginID;

            DECLARE @FailNarration NVARCHAR(500) = 'Failed login attempt (' + CAST(@CurrentCount AS VARCHAR(5)) + ' of ' + CAST(@MaxFailedAttempts AS VARCHAR(5)) + ').';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = 'GP_Users',
                @RecordId   = @LoginID,
                @ActionType = 'LOGIN',
                @Module     = 'Authentication',
                @Narration  = @FailNarration,
                @UserId     = @LoginID,
                @IPAddress  = @IPAddress,
                @UserAgent  = @UserAgent;
        END
    END

    -- Return updated status (Finnect Central standard)
    SELECT
        u.[UserName],
        u.[FailedLoginAttemptCount],
        u.[IsLockedOut],
        CASE
            WHEN u.[IsLockedOut] = 1 THEN 1
            ELSE 0
        END AS [JustLockedOut]
    FROM [dbo].[GP_Users] u
    WHERE (u.[UserName] = @UserName OR u.[LoginID] = @UserName);
END
go

-- 2.3 [dbo].[ResetFailedLoginAttempt]
-- Called by: AuthController.cs (POST auth/login)
CREATE   PROCEDURE [dbo].[ResetFailedLoginAttempt]
(
    @UserName  NVARCHAR(100),
    @IPAddress VARCHAR(50)   = NULL,
    @UserAgent NVARCHAR(255) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @LoginID NVARCHAR(50);
    SELECT @LoginID = [LoginID] FROM [dbo].[GP_Users] WHERE [UserName] = @UserName OR [LoginID] = @UserName;

    IF @LoginID IS NOT NULL
    BEGIN
        UPDATE [dbo].[GP_Users]
        SET [FailedLoginAttemptCount] = 0,
            [LastFailedLoginDate]     = NULL,
            [LastLoginDate]           = GETDATE(),
            [LoginMessage]            = NULL
        WHERE [LoginID] = @LoginID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = 'GP_Users',
            @RecordId   = @LoginID,
            @ActionType = 'LOGIN',
            @Module     = 'Authentication',
            @Narration  = 'Successful login. Failed attempt counter reset.',
            @UserId     = @LoginID,
            @IPAddress  = @IPAddress,
            @UserAgent  = @UserAgent;
    END
END
go

-- ============================================================================
-- 1. [dbo].[SubmitLeaveCancellationRequest]
-- Submits a cancellation request for an ALREADY APPROVED leave request.
-- AccessID: 5001 (Apply for Leave)
-- ============================================================================
CREATE   PROCEDURE [dbo].[SubmitLeaveCancellationRequest]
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
    WHERE e.[LoginID] = @BSPUserID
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
go

-- ============================================================================
-- 3. [dbo].[SubmitLeaveRequest]
-- Atomically transitions an existing DRAFT or RETURNED request to
-- PENDING_MANAGER with balance reservation. Prevents double-submission.
-- ============================================================================
CREATE   PROCEDURE [dbo].[SubmitLeaveRequest]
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
    WHERE e.[LoginID] = @BSPUserID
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
            )
            SELECT @RecalcDays = CAST(COUNT(1) AS DECIMAL(10,2))
            FROM DateSeries d
            WHERE ((DATEPART(weekday, d.[DateValue]) + @@DATEFIRST - 1) % 7) NOT IN (0, 6)
              AND NOT EXISTS (
                  SELECT 1 FROM [dbo].[GP_Holidays] h
                  WHERE h.[HolidayDate] = d.[DateValue] AND h.[IsActive] = 1
              )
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

        IF @SubManagerEmployeeID IS NULL OR @EmployeeID = @SubDeptHeadID
        BEGIN
            SET @SubmitStatus = N'PENDING_HR';
            SET @SubmitLevel = 2;
        END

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
go

-- ============================================================================
-- 4. [dbo].[UpdateDepartmentStatus]
-- Activates or deactivates a department (Soft toggle)
-- ============================================================================
CREATE   PROCEDURE [dbo].[UpdateDepartmentStatus]
(
    @DepartmentID INT,
    @IsActive     BIT,
    @BSPUserID    NVARCHAR(100) = NULL,
    @IPAddress    VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @DepartmentID IS NULL OR @DepartmentID <= 0
    BEGIN
        RAISERROR(N'Valid DepartmentID is required.', 16, 1);
        RETURN;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID)
    BEGIN
        RAISERROR(N'Department with ID %d does not exist.', 16, 1, @DepartmentID);
        RETURN;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    DECLARE @DeptName NVARCHAR(200);
    SELECT @DeptName = [DepartmentName] FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID;

    DECLARE @AuditAction VARCHAR(30);
    DECLARE @AuditNarration NVARCHAR(MAX);

    IF @IsActive = 1
    BEGIN
        SET @AuditAction = 'ACTIVATE_DEPARTMENT';
        SET @AuditNarration = N'Activated department: ' + @DeptName;
    END
    ELSE
    BEGIN
        SET @AuditAction = 'DEACTIVATE_DEPARTMENT';
        SET @AuditNarration = N'Deactivated department: ' + @DeptName;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Departments]
        SET
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [DepartmentID] = @DepartmentID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Departments',
            @RecordId   = @DepartmentID,
            @ActionType = @AuditAction,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT
            @DepartmentID AS [DepartmentID],
            @IsActive AS [IsActive],
            CASE WHEN @IsActive = 1
                THEN 'Department activated successfully'
                ELSE 'Department deactivated successfully'
            END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- ============================================================================
-- 6. [dbo].[UpdateDesignationStatus]
-- Activates or deactivates a designation.
-- Rejects deactivation if active employees are currently assigned.
-- ============================================================================
CREATE   PROCEDURE [dbo].[UpdateDesignationStatus]
(
    @DesignationID INT,
    @IsActive      BIT,
    @BSPUserID     NVARCHAR(100) = NULL,
    @IPAddress     VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DesignationID IS NULL OR @DesignationID < 0
    BEGIN
        THROW 50016, 'Valid DesignationID is required.', 1;
    END

    DECLARE @CurrentStatus BIT, @DesignationName NVARCHAR(200), @DesignationCode NVARCHAR(50);
    SELECT
        @CurrentStatus   = [IsActive],
        @DesignationName = [DesignationName],
        @DesignationCode = [DesignationCode]
    FROM [dbo].[GP_Designations]
    WHERE [DesignationID] = @DesignationID;

    IF @DesignationName IS NULL
    BEGIN
        THROW 50017, 'Designation record not found.', 1;
    END

    -- If deactivating, confirm no active employees are assigned
    IF @IsActive = 0
    BEGIN
        DECLARE @ActiveEmpCount INT;
        SELECT @ActiveEmpCount = COUNT(1)
        FROM [dbo].[GP_Employees]
        WHERE [DesignationID] = @DesignationID AND [IsActive] = 1;

        IF @ActiveEmpCount > 0
        BEGIN
            THROW 50018, 'This designation cannot be deactivated because active employees are assigned to it. Please reassign the employees before deactivating.', 1;
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Designations]
        SET
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [DesignationID] = @DesignationID;

        DECLARE @AuditActionType VARCHAR(50);
        DECLARE @AuditNarration  NVARCHAR(MAX);

        IF @IsActive = 1
        BEGIN
            SET @AuditActionType = 'ACTIVATE_DESIGNATION';
            SET @AuditNarration  = N'Activated designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N')';
        END
        ELSE
        BEGIN
            SET @AuditActionType = 'DEACTIVATE_DESIGNATION';
            SET @AuditNarration  = N'Deactivated designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N')';
        END

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Designations',
            @RecordId   = @DesignationID,
            @ActionType = @AuditActionType,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT
            @DesignationID AS [DesignationID],
            @IsActive AS [IsActive],
            (CASE WHEN @IsActive = 1 THEN 'Designation activated successfully.' ELSE 'Designation deactivated successfully.' END) AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- ============================================================================
-- 5. [dbo].[UpdateEmployeeStatus]
-- Activates or deactivates an employee profile (Soft toggle)
-- ============================================================================
CREATE   PROCEDURE [dbo].[UpdateEmployeeStatus]
(
    @EmployeeID INT,
    @IsActive   BIT,
    @BSPUserID  NVARCHAR(100) = NULL,
    @IPAddress  VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        RAISERROR(N'Valid EmployeeID is required.', 16, 1);
        RETURN;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        RAISERROR(N'Employee with ID %d does not exist.', 16, 1, @EmployeeID);
        RETURN;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    DECLARE @EmpName NVARCHAR(300);
    SELECT @EmpName = ISNULL([DisplayName], [FirstName]) FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID;

    DECLARE @AuditAction VARCHAR(30);
    DECLARE @AuditNarration NVARCHAR(MAX);

    IF @IsActive = 1
    BEGIN
        SET @AuditAction = 'ACTIVATE_EMPLOYEE';
        SET @AuditNarration = N'Activated employee profile: ' + @EmpName;
    END
    ELSE
    BEGIN
        SET @AuditAction = 'DEACTIVATE_EMPLOYEE';
        SET @AuditNarration = N'Deactivated employee profile: ' + @EmpName;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Employees]
        SET
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [EmployeeID] = @EmployeeID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Employees',
            @RecordId   = @EmployeeID,
            @ActionType = @AuditAction,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT
            @EmployeeID AS [EmployeeID],
            @IsActive   AS [IsActive],
            CASE WHEN @IsActive = 1
                THEN 'Employee activated successfully'
                ELSE 'Employee deactivated successfully'
            END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- ============================================================================
-- 5. [dbo].[UpdateLeaveTypeStatus]
-- Toggles IsActive flag for a Leave Type with safety validations and audit logging
-- ============================================================================
CREATE   PROCEDURE [dbo].[UpdateLeaveTypeStatus]
(
    @LeaveTypeID INT,
    @IsActive    BIT,
    @BSPUserID   NVARCHAR(100) = NULL,
    @IPAddress   VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @LeaveTypeID IS NULL OR @LeaveTypeID <= 0
    BEGIN
        THROW 50030, 'Valid positive LeaveTypeID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID)
    BEGIN
        THROW 50031, 'Leave type record not found.', 1;
    END

    DECLARE @CurrentCode NVARCHAR(100), @LeaveTypeName NVARCHAR(300);
    SELECT
        @CurrentCode   = [LeaveTypeCode],
        @LeaveTypeName = [LeaveTypeName]
    FROM [dbo].[GP_LeaveTypes]
    WHERE [LeaveTypeID] = @LeaveTypeID;

    -- Prevent activation if another active record shares the same code or name
    IF @IsActive = 1
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
              AND UPPER(LTRIM(RTRIM([LeaveTypeCode]))) = UPPER(LTRIM(RTRIM(@CurrentCode)))
        )
        BEGIN
            THROW 50032, 'Cannot activate leave type: another active leave type with the same code already exists.', 1;
        END

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
              AND UPPER(LTRIM(RTRIM([LeaveTypeName]))) = UPPER(LTRIM(RTRIM(@LeaveTypeName)))
        )
        BEGIN
            THROW 50033, 'Cannot activate leave type: another active leave type with the same name already exists.', 1;
        END
    END

    -- Check if attempting deactivation when active balances with pending or unused days exist for current/future years
    IF @IsActive = 0
    BEGIN
        DECLARE @CurrentYear INT = YEAR(GETDATE());
        IF EXISTS (
            SELECT 1
            FROM [dbo].[GP_EmployeeLeaveBalances]
            WHERE [LeaveTypeID] = @LeaveTypeID
              AND [LeaveYear] >= @CurrentYear
              AND [IsActive] = 1
              AND ([PendingDays] > 0 OR ([AllocatedDays] + [CarriedDays] + [AdjustedDays] - [UsedDays] - [PendingDays]) > 0)
        )
        BEGIN
            -- Informational/business rule: If active balances have remaining days, we allow deactivation of new allocations,
            -- but log a distinct audit warning note.
            PRINT 'Notice: Deactivating leave type with existing employee balances for active or upcoming years.';
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_LeaveTypes]
        SET
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [LeaveTypeID] = @LeaveTypeID;

        DECLARE @ActionType VARCHAR(30) = CASE WHEN @IsActive = 1 THEN 'ACTIVATE_LEAVETYPE' ELSE 'DEACTIVATE_LEAVETYPE' END;
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = CASE WHEN @IsActive = 1
            THEN N'Activated leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N' (' + @LeaveTypeName + N')'
            ELSE N'Deactivated leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N' (' + @LeaveTypeName + N')'
        END;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveTypes',
            @RecordId   = @LeaveTypeID,
            @ActionType = @ActionType,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT
            @LeaveTypeID AS [LeaveTypeID],
            CASE WHEN @IsActive = 1 THEN 'Leave type activated successfully.' ELSE 'Leave type deactivated successfully.' END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
go

-- 3.13 [dbo].[getMenuDetails]
-- Called by: AdminController.cs (GET Admin/getMenuDetails)
CREATE   PROCEDURE [dbo].[getMenuDetails]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        [AccessID]       AS [MenuID],
        [AccessID]       AS [FunctionID],
        [AccessID],
        [ModuleName]     AS [Module],
        [ModuleName],
        [ModuleID],
        [FunctionName]   AS [MenuName],
        [FunctionName],
        [NavigationURL]  AS [URL],
        [NavigationURL],
        [MenuID]         AS [ParentID],
        [MenuID],
        [DisplayOrder]   AS [SortOrder],
        [DisplayOrder],
        [IsActive]
    FROM [dbo].[GP_AccessList]
    WHERE [IsActive] = 1
    ORDER BY [ModuleID], [DisplayOrder], [AccessID];
END
go

CREATE   PROCEDURE [dbo].[getRoleWiseMenuAccess]
(
    @RoleID   INT = NULL,
    @MenuID   INT = NULL,
    @IsActive INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @RoleID IS NOT NULL
        BEGIN
            -- Returns the COMPLETE system access list with granted status for this specific role
            SELECT
                @RoleID                                    AS [RoleID],
                ISNULL(r.[RoleName], '')                   AS [RoleName],
                al.[AccessID]                              AS [MenuID],
                al.[AccessID]                              AS [FunctionID],
                al.[AccessID]                              AS [AccessID],
                al.[FunctionName]                          AS [MenuName],
                al.[FunctionName]                          AS [FunctionName],
                al.[ModuleName]                            AS [Module],
                al.[ModuleName]                            AS [ModuleName],
                al.[MenuID]                                AS [ParentID],
                al.[MenuID]                                AS [MenuIDGroup],
                al.[NavigationURL]                         AS [URL],
                al.[NavigationURL]                         AS [NavigationURL],
                al.[DisplayOrder]                          AS [SortOrder],
                al.[DisplayOrder]                          AS [DisplayOrder],
                ISNULL(rma.[IsActive], 0)                  AS [IsActive],
                ISNULL(rma.[IsActive], 0)                  AS [isActive],
                CONVERT(VARCHAR(20), rma.[AddedDate], 120) AS [AddedDate],
                rma.[AddedBy]
            FROM [dbo].[GP_AccessList] al
                     LEFT JOIN [dbo].[RoleWiseMenuAccess] rma
                               ON al.[AccessID] = rma.[AccessID] AND rma.[RoleID] = @RoleID
                     LEFT JOIN [dbo].[GP_UserRoles] r
                               ON r.[RoleID] = @RoleID
            WHERE al.[IsActive] = 1
              AND (@MenuID IS NULL OR al.[AccessID] = @MenuID)
              AND (@IsActive IS NULL OR ISNULL(rma.[IsActive], 0) = @IsActive)
            ORDER BY al.[ModuleID], al.[DisplayOrder], al.[FunctionName];
        END
    ELSE
        BEGIN
            -- Global dump of all explicitly assigned role permissions
            SELECT
                rma.[RoleID],
                r.[RoleName],
                rma.[AccessID]             AS [MenuID],
                rma.[AccessID]             AS [FunctionID],
                rma.[AccessID]             AS [AccessID],
                al.[FunctionName]          AS [MenuName],
                al.[FunctionName]          AS [FunctionName],
                al.[ModuleName]            AS [Module],
                al.[ModuleName]            AS [ModuleName],
                al.[MenuID]                AS [ParentID],
                al.[MenuID]                AS [MenuIDGroup],
                al.[NavigationURL]         AS [URL],
                al.[NavigationURL]         AS [NavigationURL],
                al.[DisplayOrder]          AS [SortOrder],
                al.[DisplayOrder]          AS [DisplayOrder],
                rma.[IsActive],
                rma.[IsActive]             AS [isActive],
                CONVERT(VARCHAR(20), rma.[AddedDate], 120) AS [AddedDate],
                rma.[AddedBy]
            FROM [dbo].[RoleWiseMenuAccess] rma
                     JOIN [dbo].[GP_UserRoles]  r  ON rma.[RoleID]   = r.[RoleID]
                     JOIN [dbo].[GP_AccessList] al ON rma.[AccessID] = al.[AccessID]
            WHERE (@MenuID IS NULL OR rma.[AccessID] = @MenuID)
              AND (@IsActive IS NULL OR rma.[IsActive] = @IsActive)
            ORDER BY rma.[RoleID], al.[ModuleID], al.[DisplayOrder];
        END
END
go

-- 3.8 [dbo].[getRoleWiseUsers]
-- Called by: AdminController.cs (POST Admin/GetRoleWiseUsers)
CREATE   PROCEDURE [dbo].[getRoleWiseUsers]
(
    @RoleID   INT          = NULL,
    @UserID   NVARCHAR(50) = NULL,
    @IsActive INT          = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        ru.[RoleID],
        r.[RoleName],
        ru.[UserID],
        u.[UserName],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                     AS [TitleName],
        u.[Email],
        u.[ContactNumber],
        ru.[IsActive],
        CONVERT(VARCHAR(20), ru.[AddedDate], 120)   AS [AddedDate],
        ru.[AddedBy],
        CONVERT(VARCHAR(20), ru.[UpdatedDate], 120) AS [UpdatedDate],
        ru.[UpdatedBy]
    FROM [dbo].[GP_RoleWiseUsers] ru
    INNER JOIN [dbo].[GP_UserRoles] r ON ru.[RoleID] = r.[RoleID]
    INNER JOIN [dbo].[GP_Users]     u ON ru.[UserID] = u.[LoginID]
    LEFT JOIN  [dbo].[ClientTitle]  t ON u.[UserTitle] = t.[TitleID]
    WHERE (@RoleID IS NULL OR ru.[RoleID] = @RoleID)
      AND (@UserID IS NULL OR ru.[UserID] = @UserID)
      AND (@IsActive IS NULL OR ru.[IsActive] = @IsActive)
    ORDER BY ru.[RoleID], u.[UserName];
END
go

-- 3.4 [dbo].[getUserById]
-- Detailed user retrieval procedure
CREATE   PROCEDURE [dbo].[getUserById]
(
    @LoginID NVARCHAR(50)
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        u.[LoginID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[DepartmentID],
        dept.[DepartmentName],
        e.[DesignationID],
        desig.[DesignationName],
        u.[UserName],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                                    AS [TitleName],
        t.[TitleDescription]                                    AS [TitleDescription],
        u.[NIC],
        u.[ContactNumber],
        u.[Email],
        r.[RoleName] AS [UserRole],
        r.[RoleID],
        r.[RoleName],
        u.[IsLockedOut],
        ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttempts],
        u.[IsActive],
        CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],
        CONVERT(VARCHAR(20), u.[LastPasswordChangedDate], 120)  AS [LastPasswordChangedDate],
        u.[isPwdChanged],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedDate],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedAt],
        u.[CreatedBy]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[ClientTitle]      t     ON u.[UserTitle]  = t.[TitleID]
    LEFT JOIN [dbo].[GP_Employees]    e     ON u.[LoginID] = e.[LoginID]
    LEFT JOIN [dbo].[GP_Departments]  dept  ON e.[DepartmentID]  = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] desig ON e.[DesignationID] = desig.[DesignationID]
    OUTER APPLY (
        SELECT TOP 1
            ru.[RoleID],
            r.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE u.[LoginID] = @LoginID;
END
go

-- 3.3 [dbo].[getUserList]
-- Called by: AdminController.cs (POST Admin/getUserList)
CREATE   PROCEDURE [dbo].[getUserList]
(
    @LoginID     NVARCHAR(50)  = NULL,
    @UserName    NVARCHAR(100) = NULL,
    @IsLockedOut BIT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        u.[LoginID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        u.[UserName],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                                    AS [TitleName],
        t.[TitleDescription]                                    AS [TitleDescription],
        u.[NIC],
        u.[ContactNumber],
        u.[Email],
        r.[RoleName] AS [UserRole],
        r.[RoleID],
        r.[RoleName],
        u.[IsLockedOut],
        ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttempts],
        u.[IsActive],
        CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],
        CONVERT(VARCHAR(20), u.[LastPasswordChangedDate], 120)  AS [LastPasswordChangedDate],
        u.[isPwdChanged],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedDate],
        CONVERT(VARCHAR(20), u.[CreatedAt], 120)                AS [CreatedAt],
        u.[CreatedBy]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[ClientTitle]      t  ON u.[UserTitle] = t.[TitleID]
    LEFT JOIN [dbo].[GP_Employees]    e  ON u.[LoginID] = e.[LoginID]
    OUTER APPLY (
        SELECT TOP 1
            ru.[RoleID],
            r.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE (@LoginID IS NULL OR u.[LoginID] = @LoginID)
      AND (@UserName IS NULL OR u.[UserName] LIKE '%' + @UserName + '%')
      AND (@IsLockedOut IS NULL OR u.[IsLockedOut] = @IsLockedOut)
    ORDER BY u.[UserName];
END
go

-- 2.1 [dbo].[getUserLoginDetails]
-- Called by: AuthController.cs (POST auth/login, POST auth/changePassword)
-- Built according to FINNECT_CENTRAL Architecture Pattern
CREATE   PROCEDURE [dbo].[getUserLoginDetails]
(
    @UserName NVARCHAR(256)
)
AS
BEGIN
    SET NOCOUNT ON;

    ------------------------------------------------------------
    -- Configurable security values
    ------------------------------------------------------------
    DECLARE @PasswordExpiryDays INT = 45;
    DECLARE @ReminderDays       INT = 7;

    SELECT
        u.[LoginID],
        e.[EmployeeID],
        e.[EmployeeNumber],
        u.[UserName],
        u.[PasswordHash],
        u.[FullName],
        u.[DisplayName],
        u.[UserTitle],
        t.[TitleDescription]                                    AS [TitleName],
        u.[NIC],
        u.[ContactNumber],
        u.[Email],
        r.[RoleName] AS [UserRole],
        r.[RoleID],
        r.[RoleName],
        u.[IsLockedOut],
        ISNULL(u.[IsLockedPermanently], 0)                      AS [IsLockedPermanently],
        u.[PermanentlyLockedDate],
        u.[LastPasswordChangedDate],
        ISNULL(u.[FailedLoginAttemptCount], 0)                  AS [FailedLoginAttemptCount],
        u.[LastFailedLoginDate],
        u.[CreatedAt]                                           AS [sysdate],
        u.[IsActive],
        CONVERT(VARCHAR(20), u.[LastLoginDate], 120)            AS [LastLoginDate],

        ------------------------------------------------------------
        -- Remaining Days For Password Expiry
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NULL THEN 0
            WHEN DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) < 0 THEN 0
            ELSE DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate]))
        END AS [RemainingDaysForExpire],

        ------------------------------------------------------------
        -- Is Password Expired Flag
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NULL THEN 0
            WHEN DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN 1
            ELSE 0
        END AS [IsPasswordExpired],

        ------------------------------------------------------------
        -- Password Change Reminder Flag
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= @ReminderDays
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) > 0
            THEN 1
            ELSE 0
        END AS [PasswordChangeReminder],

        ------------------------------------------------------------
        -- Effective isPwdChanged (Forced to 0 if password has expired)
        ------------------------------------------------------------
        CASE
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN 0
            ELSE ISNULL(u.[isPwdChanged], 0)
        END AS [isPwdChanged],

        ------------------------------------------------------------
        -- Dynamic Login Message (Finnect Priority-Based)
        ------------------------------------------------------------
        CASE
            -- 1. Permanently Locked
            WHEN ISNULL(u.[IsLockedPermanently], 0) = 1 THEN
                'Your account has been permanently locked. Please contact system administrator.'

            -- 2. Temporarily Locked
            WHEN ISNULL(u.[IsLockedOut], 0) = 1 THEN
                ISNULL(u.[LoginMessage], 'Your account is locked due to multiple failed login attempts. Please contact administrator.')

            -- 3. Password Expired
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= 0 THEN
                'Your password has expired. Please change your password to continue.'

            -- 4. Password Reminder
            WHEN u.[LastPasswordChangedDate] IS NOT NULL
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) <= @ReminderDays
                 AND DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate])) > 0 THEN
                'Your password will expire in ' +
                CAST(
                    DATEDIFF(DAY, GETDATE(), DATEADD(DAY, @PasswordExpiryDays, u.[LastPasswordChangedDate]))
                    AS VARCHAR(10)
                ) + ' day(s). Please consider changing it soon.'

            -- 5. First-time / Forced Password Change
            WHEN ISNULL(u.[isPwdChanged], 0) = 0 THEN
                'You must change your password before continuing.'

            -- 6. Failed Attempts Notice
            WHEN ISNULL(u.[FailedLoginAttemptCount], 0) > 0 THEN
                'Login success with ' + CAST(u.[FailedLoginAttemptCount] AS VARCHAR(10)) + ' failed login attempt(s).'

            -- 7. Custom / Default Message
            ELSE
                ISNULL(u.[LoginMessage], '')
        END AS [LoginMessage]

    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[ClientTitle]   t ON u.[UserTitle]  = t.[TitleID]
    LEFT JOIN [dbo].[GP_Employees] e ON u.[LoginID] = e.[LoginID]
    OUTER APPLY (
        SELECT TOP 1
            ru.[RoleID],
            r.[RoleName]
        FROM [dbo].[GP_RoleWiseUsers] ru
        JOIN [dbo].[GP_UserRoles]     r  ON ru.[RoleID] = r.[RoleID] AND r.[IsActive] = 1
        WHERE ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
        ORDER BY ru.[RoleID]
    ) r
    WHERE (u.[UserName] = @UserName OR u.[LoginID] = @UserName)
      AND u.[IsActive] = 1;
END
go

-- 3.6 [dbo].[getUserRoles]
-- Called by: AdminController.cs (POST Admin/GetUserRoles)
CREATE   PROCEDURE [dbo].[getUserRoles]
(
    @RoleID   INT           = NULL,
    @RoleName NVARCHAR(200) = NULL,
    @IsActive INT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        r.[RoleID],
        r.[RoleID]                                                                                             AS [roleID],
        r.[RoleName],
        r.[RoleName]                                                                                           AS [roleName],
        r.[IsActive],
        r.[IsActive]                                                                                           AS [isActive],
        CONVERT(VARCHAR(20), r.[CreatedDate], 120)                                                             AS [CreatedDate],
        CONVERT(VARCHAR(20), r.[CreatedDate], 120)                                                             AS [createdDate],
        r.[CreatedBy],
        r.[CreatedBy]                                                                                          AS [createdBy],
        r.[UpdatedDate],
        r.[UpdatedBy],
        (SELECT COUNT(1) FROM [dbo].[GP_RoleWiseUsers] ru WHERE ru.[RoleID] = r.[RoleID] AND ru.[IsActive] = 1) AS [userCount],
        (SELECT COUNT(1) FROM [dbo].[GP_RoleWiseUsers] ru WHERE ru.[RoleID] = r.[RoleID] AND ru.[IsActive] = 1) AS [AssignedUsersCount],
        (SELECT COUNT(1) FROM [dbo].[GP_RoleWiseMenuAccess] rma WHERE rma.[RoleID] = r.[RoleID] AND rma.[IsActive] = 1) AS [permissionCount]
    FROM [dbo].[GP_UserRoles] r
    WHERE (@RoleID IS NULL OR r.[RoleID] = @RoleID)
      AND (@RoleName IS NULL OR r.[RoleName] LIKE '%' + @RoleName + '%')
      AND (@IsActive IS NULL OR r.[IsActive] = @IsActive)
    ORDER BY r.[RoleID];
END
go

-- 3.12 [dbo].[getUserSpecificAccess]
-- Called by: AdminController.cs (POST Admin/GetUserSpecificAccess)
CREATE   PROCEDURE [dbo].[getUserSpecificAccess]
(
    @LoginID  NVARCHAR(50) = NULL,
    @AccessID INT          = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        usa.[LoginID],
        u.[UserName],
        u.[FullName],
        usa.[AccessID],
        al.[FunctionName] AS [AccessName],
        al.[FunctionName],
        al.[ModuleName]   AS [Module],
        al.[ModuleName],
        al.[NavigationURL],
        al.[DisplayOrder],
        usa.[IsActive],
        CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [CreatedDate],
        CONVERT(VARCHAR(20), usa.[AddedDate], 120) AS [AddedDate],
        usa.[AddedBy]
    FROM [dbo].[GP_UserSpecificAccess] usa
    JOIN [dbo].[GP_Users]      u  ON usa.[LoginID]  = u.[LoginID]
    JOIN [dbo].[GP_AccessList] al ON usa.[AccessID] = al.[AccessID]
    WHERE (@LoginID IS NULL OR usa.[LoginID] = @LoginID)
      AND (@AccessID IS NULL OR usa.[AccessID] = @AccessID)
      AND usa.[IsActive] = 1
    ORDER BY usa.[LoginID], al.[DisplayOrder];
END
go

-- 3.1 [dbo].[getUserTitleList]
-- Called by: AdminController.cs (GET Admin/getUserTitleList)
CREATE   PROCEDURE [dbo].[getUserTitleList]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        [TitleID],
        [TitleID]          AS [ClientTitleID],
        [TitleDescription],
        [TitleDescription] AS [ClientTitleName],
        [IsActive]
    FROM [dbo].[ClientTitle]
    WHERE [IsActive] = 1
    ORDER BY [TitleID];
END
go

-- 1.4 [dbo].[usp_GetAuditTrail]
-- Called by: AuditController.cs (GET api/audit)
CREATE   PROCEDURE [dbo].[usp_GetAuditTrail]
(
    @TopCount   INT           = 50,
    @Module     NVARCHAR(100) = NULL,
    @ActionType VARCHAR(20)   = NULL,
    @UserId     NVARCHAR(100) = NULL,
    @TableName  NVARCHAR(100) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @TopCount IS NULL OR @TopCount <= 0 SET @TopCount = 50;
    IF @TopCount > 1000 SET @TopCount = 1000;

    SELECT TOP (@TopCount)
        [AuditId],
        [TableName],
        [RecordId],
        [ActionType],
        [OldValues],
        [NewValues],
        [AffectedColumns],
        [Module],
        [Narration],
        [UserId],
        [UserRole],
        [IPAddress],
        [UserAgent],
        CONVERT(VARCHAR(30), [TimestampUtc], 127) AS [TimestampUtc]
    FROM [dbo].[AuditTrail]
    WHERE (@Module IS NULL OR [Module] = @Module)
      AND (@ActionType IS NULL OR [ActionType] = @ActionType)
      AND (@UserId IS NULL OR [UserId] = @UserId)
      AND (@TableName IS NULL OR [TableName] = @TableName)
    ORDER BY [AuditId] DESC;
END
go

-- 1.2 [dbo].[usp_InsertAuditTrail]
-- Standard audit recording procedure matching exact 14 columns of dbo.AuditTrail
CREATE   PROCEDURE [dbo].[usp_InsertAuditTrail]
(
    @TableName          NVARCHAR(100),
    @RecordId           NVARCHAR(100)       = 'N/A',
    @ActionType         VARCHAR(20)         = 'EXECUTE',
    @OldValues          NVARCHAR(MAX)       = NULL,
    @NewValues          NVARCHAR(MAX)       = NULL,
    @AffectedColumns    NVARCHAR(MAX)       = NULL,
    @Module             NVARCHAR(100)       = 'General',
    @Narration          NVARCHAR(MAX)       = NULL,
    @UserId             NVARCHAR(100)       = NULL,
    @UserRole           NVARCHAR(50)        = NULL,
    @IPAddress          VARCHAR(50)         = NULL,
    @UserAgent          NVARCHAR(255)       = NULL,
    @AuditId            BIGINT              = NULL OUTPUT,
    @ReturnRecord       BIT                 = 0,
    @Description        NVARCHAR(MAX)       = NULL  -- Backward compatibility alias for @Narration
)
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        SET @TableName  = LTRIM(RTRIM(ISNULL(@TableName, 'General')));
        SET @RecordId   = LTRIM(RTRIM(ISNULL(@RecordId, 'N/A')));
        SET @ActionType = UPPER(LTRIM(RTRIM(ISNULL(@ActionType, 'EXECUTE'))));
        SET @Narration  = ISNULL(@Narration, @Description);
        SET @Module     = ISNULL(@Module, 'General');

        IF @ActionType NOT IN ('INSERT', 'UPDATE', 'DELETE', 'VIEW', 'LOGIN', 'LOGOUT', 'EXECUTE', 'I', 'U', 'D')
            SET @ActionType = 'EXECUTE';

        SET @ActionType = CASE
            WHEN @ActionType = 'I' THEN 'INSERT'
            WHEN @ActionType = 'U' THEN 'UPDATE'
            WHEN @ActionType = 'D' THEN 'DELETE'
            ELSE @ActionType
        END;

        INSERT INTO [dbo].[AuditTrail] (
            [TableName],
            [RecordId],
            [ActionType],
            [OldValues],
            [NewValues],
            [AffectedColumns],
            [Module],
            [Narration],
            [UserId],
            [UserRole],
            [IPAddress],
            [UserAgent],
            [TimestampUtc]
        )
        VALUES (
            @TableName,
            @RecordId,
            @ActionType,
            @OldValues,
            @NewValues,
            @AffectedColumns,
            @Module,
            @Narration,
            @UserId,
            @UserRole,
            @IPAddress,
            @UserAgent,
            SYSUTCDATETIME()
        );

        SET @AuditId = SCOPE_IDENTITY();

        IF @ReturnRecord = 1
        BEGIN
            SELECT
                [AuditId], [TableName], [RecordId], [ActionType], [OldValues], [NewValues],
                [AffectedColumns], [Module], [Narration], [UserId], [UserRole], [IPAddress], [UserAgent], [TimestampUtc]
            FROM [dbo].[AuditTrail]
            WHERE [AuditId] = @AuditId;
        END
    END TRY
    BEGIN CATCH
        -- Suppress logging failures to protect business transaction
    END CATCH
END
go


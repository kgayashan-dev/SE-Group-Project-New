-- ============================================================================
-- Script: backend/SQL/LeaveCalendar_StoredProcedures.sql
-- Description: Authoritative stored procedure for My Leave & Holiday Calendar
-- Resolves authenticated employee, calculates day-level eligible leave days,
-- excludes non-working days/weekends/holidays from leave totals, preserves
-- holiday/leave overlap visibility, and returns active organization holidays.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Authoritative Leave & Holiday Calendar Stored Procedures...';
GO

-- ============================================================================
-- [dbo].[GetMyDashboardCalendar]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetMyDashboardCalendar]
(
    @BSPUserID NVARCHAR(100),
    @DateFrom  DATE = NULL,
    @DateTo    DATE = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));

    -- Default date range: current calendar year in Sri Lanka (UTC+05:30)
    DECLARE @Today DATE = CONVERT(DATE, TODATETIMEOFFSET(SYSUTCDATETIME(), '+05:30'));
    DECLARE @CurrentYear INT = YEAR(@Today);

    IF @DateFrom IS NULL
        SET @DateFrom = DATEFROMPARTS(@CurrentYear, 1, 1);
    IF @DateTo IS NULL
        SET @DateTo = DATEFROMPARTS(@CurrentYear, 12, 31);

    -- Validation 1: Start date cannot be after End date
    IF @DateFrom > @DateTo
    BEGIN
        SELECT 
            0 AS [IsValid],
            N'Start date cannot be after End date.' AS [Message],
            0 AS [IsLinkedToEmployee],
            0 AS [EmployeeID],
            N'' AS [EmployeeNumber],
            N'' AS [EmployeeName],
            @DateFrom AS [DateFrom],
            @DateTo   AS [DateTo],
            0.00 AS [ApprovedLeaveDays],
            0.00 AS [PastLeaveDays],
            0.00 AS [UpcomingLeaveDays],
            0    AS [HolidayCount];

        -- Empty Event sets
        SELECT TOP 0
            CAST(N'' AS NVARCHAR(100)) AS [EventID],
            CAST(N'' AS NVARCHAR(50))  AS [EventType],
            CAST(GETDATE() AS DATE)   AS [EventDate],
            CAST(N'' AS NVARCHAR(200)) AS [Title],
            CAST(0 AS BIGINT)         AS [LeaveRequestID],
            CAST(N'' AS NVARCHAR(50))  AS [RequestNumber],
            CAST(0 AS INT)            AS [LeaveTypeID],
            CAST(N'' AS NVARCHAR(50))  AS [LeaveTypeCode],
            CAST(0.0 AS DECIMAL(5,2)) AS [Duration],
            CAST(0 AS BIT)            AS [IsHalfDay],
            CAST(NULL AS NVARCHAR(20)) AS [HalfDayPeriod],
            CAST(N'' AS NVARCHAR(50))  AS [Status],
            CAST(NULL AS NVARCHAR(50)) AS [CancellationStatus],
            CAST(0 AS BIT)            AS [IsCancellationPending],
            CAST(0 AS BIT)            AS [IsHolidayOverlap],
            CAST(0 AS BIT)            AS [IsNonChargeable],
            CAST(NULL AS NVARCHAR(200)) AS [OverlappingHolidayTitle],
            CAST(N'' AS NVARCHAR(50))  AS [ColorKey];

        SELECT TOP 0
            CAST(N'' AS NVARCHAR(100)) AS [EventID],
            CAST(N'' AS NVARCHAR(50))  AS [EventType],
            CAST(GETDATE() AS DATE)   AS [EventDate],
            CAST(N'' AS NVARCHAR(200)) AS [Title],
            CAST(0 AS INT)            AS [HolidayID],
            CAST(N'' AS NVARCHAR(50))  AS [HolidayType],
            CAST(N'' AS NVARCHAR(50))  AS [SourceType],
            CAST(0 AS BIT)            AS [IsHalfDay],
            CAST(NULL AS NVARCHAR(20)) AS [HalfDayPeriod],
            CAST(0 AS BIT)            AS [IsBankHoliday],
            CAST(0 AS BIT)            AS [IsPublicHoliday],
            CAST(0 AS BIT)            AS [IsMercantileHoliday],
            CAST(0 AS BIT)            AS [IsRecurring],
            CAST(NULL AS NVARCHAR(500)) AS [Description],
            CAST(N'' AS NVARCHAR(50))  AS [ColorKey];
        RETURN;
    END

    -- Validation 2: Maximum date range 18 months (~550 days)
    IF DATEDIFF(day, @DateFrom, @DateTo) > 550
    BEGIN
        SELECT 
            0 AS [IsValid],
            N'Date range cannot exceed 18 months.' AS [Message],
            0 AS [IsLinkedToEmployee],
            0 AS [EmployeeID],
            N'' AS [EmployeeNumber],
            N'' AS [EmployeeName],
            @DateFrom AS [DateFrom],
            @DateTo   AS [DateTo],
            0.00 AS [ApprovedLeaveDays],
            0.00 AS [PastLeaveDays],
            0.00 AS [UpcomingLeaveDays],
            0    AS [HolidayCount];

        SELECT TOP 0
            CAST(N'' AS NVARCHAR(100)) AS [EventID],
            CAST(N'' AS NVARCHAR(50))  AS [EventType],
            CAST(GETDATE() AS DATE)   AS [EventDate],
            CAST(N'' AS NVARCHAR(200)) AS [Title],
            CAST(0 AS BIGINT)         AS [LeaveRequestID],
            CAST(N'' AS NVARCHAR(50))  AS [RequestNumber],
            CAST(0 AS INT)            AS [LeaveTypeID],
            CAST(N'' AS NVARCHAR(50))  AS [LeaveTypeCode],
            CAST(0.0 AS DECIMAL(5,2)) AS [Duration],
            CAST(0 AS BIT)            AS [IsHalfDay],
            CAST(NULL AS NVARCHAR(20)) AS [HalfDayPeriod],
            CAST(N'' AS NVARCHAR(50))  AS [Status],
            CAST(NULL AS NVARCHAR(50)) AS [CancellationStatus],
            CAST(0 AS BIT)            AS [IsCancellationPending],
            CAST(0 AS BIT)            AS [IsHolidayOverlap],
            CAST(0 AS BIT)            AS [IsNonChargeable],
            CAST(NULL AS NVARCHAR(200)) AS [OverlappingHolidayTitle],
            CAST(N'' AS NVARCHAR(50))  AS [ColorKey];

        SELECT TOP 0
            CAST(N'' AS NVARCHAR(100)) AS [EventID],
            CAST(N'' AS NVARCHAR(50))  AS [EventType],
            CAST(GETDATE() AS DATE)   AS [EventDate],
            CAST(N'' AS NVARCHAR(200)) AS [Title],
            CAST(0 AS INT)            AS [HolidayID],
            CAST(N'' AS NVARCHAR(50))  AS [HolidayType],
            CAST(N'' AS NVARCHAR(50))  AS [SourceType],
            CAST(0 AS BIT)            AS [IsHalfDay],
            CAST(NULL AS NVARCHAR(20)) AS [HalfDayPeriod],
            CAST(0 AS BIT)            AS [IsBankHoliday],
            CAST(0 AS BIT)            AS [IsPublicHoliday],
            CAST(0 AS BIT)            AS [IsMercantileHoliday],
            CAST(0 AS BIT)            AS [IsRecurring],
            CAST(NULL AS NVARCHAR(500)) AS [Description],
            CAST(N'' AS NVARCHAR(50))  AS [ColorKey];
        RETURN;
    END

    -- Step 1: Resolve authenticated employee
    DECLARE @EmployeeID INT = 0, @EmpNumber NVARCHAR(50) = N'', @EmpName NVARCHAR(200) = N'';
    DECLARE @IsLinkedToEmployee BIT = 0;

    SELECT TOP 1 
        @EmployeeID = e.[EmployeeID],
        @EmpNumber  = e.[EmployeeNumber],
        @EmpName    = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @IsLinkedToEmployee = 1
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

    -- Step 2: Build Range Calendar Dates
    IF OBJECT_ID('tempdb..#RangeDates') IS NOT NULL DROP TABLE #RangeDates;
    CREATE TABLE #RangeDates (
        [CalDate] DATE NOT NULL PRIMARY KEY,
        [Mod7]    INT  NOT NULL, -- 0=Sun, 1=Mon, 2=Tue, 3=Wed, 4=Thu, 5=Fri, 6=Sat
        [IsWeekend] BIT NOT NULL
    );

    ;WITH N10(n) AS (SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 1),
    N1000(n) AS (SELECT 1 FROM N10 a CROSS JOIN N10 b CROSS JOIN N10 c),
    DateGen AS (
        SELECT TOP (DATEDIFF(day, @DateFrom, @DateTo) + 1)
            DATEADD(day, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1, @DateFrom) AS [CalDate]
        FROM N1000
    )
    INSERT INTO #RangeDates ([CalDate], [Mod7], [IsWeekend])
    SELECT 
        d.[CalDate],
        ((DATEPART(weekday, d.[CalDate]) + @@DATEFIRST - 1) % 7) AS [Mod7],
        CASE WHEN ((DATEPART(weekday, d.[CalDate]) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 1 ELSE 0 END AS [IsWeekend]
    FROM DateGen d;

    -- Step 3: Collect Active Holidays in the Range
    IF OBJECT_ID('tempdb..#Holidays') IS NOT NULL DROP TABLE #Holidays;
    CREATE TABLE #Holidays (
        [HolidayID] INT NOT NULL,
        [HolidayDate] DATE NOT NULL,
        [HolidayName] NVARCHAR(200) NOT NULL,
        [HolidayType] NVARCHAR(50) NOT NULL,
        [SourceType] NVARCHAR(50) NOT NULL,
        [IsHalfDay] BIT NOT NULL,
        [HalfDayPeriod] NVARCHAR(20) NULL,
        [IsBankHoliday] BIT NOT NULL,
        [IsPublicHoliday] BIT NOT NULL,
        [IsMercantileHoliday] BIT NOT NULL,
        [IsRecurring] BIT NOT NULL,
        [Description] NVARCHAR(500) NULL,
        [ColorKey] NVARCHAR(50) NOT NULL,
        PRIMARY KEY ([HolidayID], [HolidayDate])
    );

    -- Non-recurring holidays
    INSERT INTO #Holidays (
        [HolidayID], [HolidayDate], [HolidayName], [HolidayType], [SourceType],
        [IsHalfDay], [HalfDayPeriod], [IsBankHoliday], [IsPublicHoliday], [IsMercantileHoliday],
        [IsRecurring], [Description], [ColorKey]
    )
    SELECT 
        h.[HolidayID],
        h.[HolidayDate],
        h.[HolidayName],
        UPPER(ISNULL(h.[HolidayType], N'PUBLIC')),
        UPPER(ISNULL(h.[SourceType], N'MANUAL')),
        ISNULL(h.[IsHalfDay], 0),
        UPPER(NULLIF(LTRIM(RTRIM(h.[HalfDayPeriod])), N'')),
        ISNULL(h.[IsBankHoliday], 0),
        ISNULL(h.[IsPublicHoliday], 0),
        ISNULL(h.[IsMercantileHoliday], 0),
        0 AS [IsRecurring],
        h.[Description],
        CASE 
            WHEN ISNULL(h.[IsHalfDay], 0) = 1 THEN N'HOLIDAY_HALF_DAY'
            WHEN UPPER(ISNULL(h.[SourceType], '')) = N'CBSL' THEN N'HOLIDAY_CBSL'
            WHEN UPPER(ISNULL(h.[HolidayType], '')) = N'BANK' OR ISNULL(h.[IsBankHoliday], 0) = 1 THEN N'HOLIDAY_BANK'
            WHEN UPPER(ISNULL(h.[HolidayType], '')) = N'MERCANTILE' OR ISNULL(h.[IsMercantileHoliday], 0) = 1 THEN N'HOLIDAY_MERCANTILE'
            WHEN UPPER(ISNULL(h.[HolidayType], '')) = N'COMPANY' THEN N'HOLIDAY_COMPANY'
            ELSE N'HOLIDAY_PUBLIC'
        END AS [ColorKey]
    FROM [dbo].[GP_Holidays] h
    WHERE h.[IsActive] = 1
      AND h.[IsRecurring] = 0
      AND h.[HolidayDate] >= @DateFrom
      AND h.[HolidayDate] <= @DateTo;

    -- Recurring holidays (evaluated for each distinct year in #RangeDates)
    DECLARE @MinYear INT = YEAR(@DateFrom);
    DECLARE @MaxYear INT = YEAR(@DateTo);

    ;WITH RecYears AS (
        SELECT @MinYear AS [Yr]
        UNION ALL
        SELECT [Yr] + 1 FROM RecYears WHERE [Yr] < @MaxYear
    )
    INSERT INTO #Holidays (
        [HolidayID], [HolidayDate], [HolidayName], [HolidayType], [SourceType],
        [IsHalfDay], [HalfDayPeriod], [IsBankHoliday], [IsPublicHoliday], [IsMercantileHoliday],
        [IsRecurring], [Description], [ColorKey]
    )
    SELECT 
        h.[HolidayID],
        DATEFROMPARTS(ry.[Yr], MONTH(h.[HolidayDate]), DAY(h.[HolidayDate])) AS [HolidayDate],
        h.[HolidayName],
        UPPER(ISNULL(h.[HolidayType], N'PUBLIC')),
        UPPER(ISNULL(h.[SourceType], N'MANUAL')),
        ISNULL(h.[IsHalfDay], 0),
        UPPER(NULLIF(LTRIM(RTRIM(h.[HalfDayPeriod])), N'')),
        ISNULL(h.[IsBankHoliday], 0),
        ISNULL(h.[IsPublicHoliday], 0),
        ISNULL(h.[IsMercantileHoliday], 0),
        1 AS [IsRecurring],
        h.[Description],
        CASE 
            WHEN ISNULL(h.[IsHalfDay], 0) = 1 THEN N'HOLIDAY_HALF_DAY'
            WHEN UPPER(ISNULL(h.[SourceType], '')) = N'CBSL' THEN N'HOLIDAY_CBSL'
            WHEN UPPER(ISNULL(h.[HolidayType], '')) = N'BANK' OR ISNULL(h.[IsBankHoliday], 0) = 1 THEN N'HOLIDAY_BANK'
            WHEN UPPER(ISNULL(h.[HolidayType], '')) = N'MERCANTILE' OR ISNULL(h.[IsMercantileHoliday], 0) = 1 THEN N'HOLIDAY_MERCANTILE'
            WHEN UPPER(ISNULL(h.[HolidayType], '')) = N'COMPANY' THEN N'HOLIDAY_COMPANY'
            ELSE N'HOLIDAY_PUBLIC'
        END AS [ColorKey]
    FROM [dbo].[GP_Holidays] h
    CROSS JOIN RecYears ry
    WHERE h.[IsActive] = 1
      AND h.[IsRecurring] = 1
      AND DATEFROMPARTS(ry.[Yr], MONTH(h.[HolidayDate]), DAY(h.[HolidayDate])) >= @DateFrom
      AND DATEFROMPARTS(ry.[Yr], MONTH(h.[HolidayDate]), DAY(h.[HolidayDate])) <= @DateTo
      AND NOT EXISTS (
          SELECT 1 FROM #Holidays ex 
          WHERE ex.[HolidayID] = h.[HolidayID] 
            AND ex.[HolidayDate] = DATEFROMPARTS(ry.[Yr], MONTH(h.[HolidayDate]), DAY(h.[HolidayDate]))
      );

    -- Step 4: Determine Working Days for Employee
    IF OBJECT_ID('tempdb..#EmployeeWorkDays') IS NOT NULL DROP TABLE #EmployeeWorkDays;
    CREATE TABLE #EmployeeWorkDays (
        [CalDate] DATE NOT NULL PRIMARY KEY,
        [IsWorkingDay] BIT NOT NULL
    );

    IF @IsLinkedToEmployee = 1
    BEGIN
        INSERT INTO #EmployeeWorkDays ([CalDate], [IsWorkingDay])
        SELECT 
            rd.[CalDate],
            CASE 
                -- If active shift assignment exists for this date, evaluate shift working flags
                WHEN sa.[ShiftID] IS NOT NULL THEN
                    CASE rd.[Mod7]
                        WHEN 1 THEN ws.[IsMonday]
                        WHEN 2 THEN ws.[IsTuesday]
                        WHEN 3 THEN ws.[IsWednesday]
                        WHEN 4 THEN ws.[IsThursday]
                        WHEN 5 THEN ws.[IsFriday]
                        WHEN 6 THEN ws.[IsSaturday]
                        WHEN 0 THEN ws.[IsSunday]
                        ELSE 0
                    END
                -- If no shift assignment, default to standard Monday-Friday working week
                ELSE 
                    CASE WHEN rd.[Mod7] IN (1, 2, 3, 4, 5) THEN 1 ELSE 0 END
            END AS [IsWorkingDay]
        FROM #RangeDates rd
        OUTER APPLY (
            SELECT TOP 1 esa.[ShiftID]
            FROM [dbo].[GP_EmployeeShiftAssignments] esa
            WHERE esa.[EmployeeID] = @EmployeeID
              AND esa.[IsActive] = 1
              AND esa.[EffectiveFrom] <= rd.[CalDate]
              AND (esa.[EffectiveTo] IS NULL OR esa.[EffectiveTo] >= rd.[CalDate])
            ORDER BY esa.[EffectiveFrom] DESC, esa.[ShiftAssignmentID] DESC
        ) sa
        LEFT JOIN [dbo].[GP_WorkShifts] ws ON sa.[ShiftID] = ws.[ShiftID];
    END

    -- Step 5: Gather Approved Leave Requests and Expand into Eligible Days
    IF OBJECT_ID('tempdb..#LeaveEvents') IS NOT NULL DROP TABLE #LeaveEvents;
    CREATE TABLE #LeaveEvents (
        [EventID] NVARCHAR(100) NOT NULL PRIMARY KEY,
        [EventType] NVARCHAR(50) NOT NULL,
        [EventDate] DATE NOT NULL,
        [Title] NVARCHAR(200) NOT NULL,
        [LeaveRequestID] BIGINT NOT NULL,
        [RequestNumber] NVARCHAR(50) NOT NULL,
        [LeaveTypeID] INT NOT NULL,
        [LeaveTypeCode] NVARCHAR(50) NOT NULL,
        [Duration] DECIMAL(5,2) NOT NULL,
        [IsHalfDay] BIT NOT NULL,
        [HalfDayPeriod] NVARCHAR(20) NULL,
        [Status] NVARCHAR(50) NOT NULL,
        [CancellationStatus] NVARCHAR(50) NULL,
        [IsCancellationPending] BIT NOT NULL,
        [IsHolidayOverlap] BIT NOT NULL,
        [IsNonChargeable] BIT NOT NULL,
        [OverlappingHolidayTitle] NVARCHAR(200) NULL,
        [ColorKey] NVARCHAR(50) NOT NULL
    );

    IF @IsLinkedToEmployee = 1
    BEGIN
        -- Find active approved leave requests spanning the range
        ;WITH ActiveApprovedRequests AS (
            SELECT 
                r.[LeaveRequestID],
                ISNULL(r.[RequestNumber], CONCAT(N'LR-', r.[LeaveRequestID])) AS [RequestNumber],
                r.[LeaveTypeID],
                lt.[LeaveTypeCode],
                ISNULL(lt.[LeaveTypeName], N'Leave') AS [LeaveTypeName],
                r.[StartDate],
                r.[EndDate],
                ISNULL(r.[IsHalfDay], 0) AS [IsHalfDay],
                UPPER(NULLIF(LTRIM(RTRIM(r.[HalfDayPeriod])), N'')) AS [HalfDayPeriod],
                UPPER(r.[RequestStatus]) AS [RequestStatus],
                can.[CancellationStatus],
                CASE WHEN UPPER(can.[CancellationStatus]) = N'PENDING' THEN 1 ELSE 0 END AS [IsCancellationPending]
            FROM [dbo].[GP_LeaveRequests] r
            JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
            OUTER APPLY (
                SELECT TOP 1 c.[CancellationStatus]
                FROM [dbo].[GP_LeaveCancellationRequests] c
                WHERE c.[LeaveRequestID] = r.[LeaveRequestID]
                  AND c.[IsActive] = 1
                ORDER BY c.[CancellationRequestID] DESC
            ) can
            WHERE r.[EmployeeID] = @EmployeeID
              AND r.[IsActive] = 1
              AND UPPER(r.[RequestStatus]) = N'APPROVED'
              AND (can.[CancellationStatus] IS NULL OR UPPER(can.[CancellationStatus]) <> N'APPROVED') -- Exclude fully cancelled
              AND r.[StartDate] <= @DateTo
              AND r.[EndDate] >= @DateFrom
        ),
        ExpandedDays AS (
            SELECT 
                req.[LeaveRequestID],
                req.[RequestNumber],
                req.[LeaveTypeID],
                req.[LeaveTypeCode],
                req.[LeaveTypeName],
                req.[IsHalfDay],
                req.[HalfDayPeriod],
                req.[RequestStatus],
                req.[CancellationStatus],
                req.[IsCancellationPending],
                rd.[CalDate] AS [EventDate],
                ewd.[IsWorkingDay],
                -- Check full holiday on this date
                hFull.[HolidayID] AS [FullHolidayID],
                hFull.[HolidayName] AS [FullHolidayName],
                -- Check half-day holiday on this date
                hHalf.[HolidayID] AS [HalfHolidayID],
                hHalf.[HolidayName] AS [HalfHolidayName],
                hHalf.[HalfDayPeriod] AS [HolidayHalfPeriod]
            FROM ActiveApprovedRequests req
            JOIN #RangeDates rd ON rd.[CalDate] >= req.[StartDate] AND rd.[CalDate] <= req.[EndDate]
            JOIN #EmployeeWorkDays ewd ON rd.[CalDate] = ewd.[CalDate]
            OUTER APPLY (
                SELECT TOP 1 h.[HolidayID], h.[HolidayName]
                FROM #Holidays h
                WHERE h.[HolidayDate] = rd.[CalDate]
                  AND h.[IsHalfDay] = 0
            ) hFull
            OUTER APPLY (
                SELECT TOP 1 h.[HolidayID], h.[HolidayName], h.[HalfDayPeriod]
                FROM #Holidays h
                WHERE h.[HolidayDate] = rd.[CalDate]
                  AND h.[IsHalfDay] = 1
            ) hHalf
        )
        INSERT INTO #LeaveEvents (
            [EventID], [EventType], [EventDate], [Title], [LeaveRequestID], [RequestNumber],
            [LeaveTypeID], [LeaveTypeCode], [Duration], [IsHalfDay], [HalfDayPeriod],
            [Status], [CancellationStatus], [IsCancellationPending], [IsHolidayOverlap],
            [IsNonChargeable], [OverlappingHolidayTitle], [ColorKey]
        )
        SELECT 
            CONCAT(N'LEAVE-', ed.[LeaveRequestID], N'-', CONVERT(NVARCHAR(10), ed.[EventDate], 23)) AS [EventID],
            N'APPROVED_LEAVE' AS [EventType],
            ed.[EventDate],
            ed.[LeaveTypeName] AS [Title],
            ed.[LeaveRequestID],
            ed.[RequestNumber],
            ed.[LeaveTypeID],
            ed.[LeaveTypeCode],
            -- Calculate Duration charged:
            CASE 
                -- If it's a non-working shift day or weekend, not charged
                WHEN ed.[IsWorkingDay] = 0 THEN 0.00
                -- If overlapping a full-day holiday, holiday takes precedence for charge -> non-chargeable (0.00)
                WHEN ed.[FullHolidayID] IS NOT NULL THEN 0.00
                -- If half-day leave and half-day holiday in the SAME period, non-chargeable
                WHEN ed.[IsHalfDay] = 1 AND ed.[HalfHolidayID] IS NOT NULL AND ed.[HalfDayPeriod] = ed.[HolidayHalfPeriod] THEN 0.00
                -- If half-day leave
                WHEN ed.[IsHalfDay] = 1 THEN 0.50
                -- If full day leave on a half-day holiday, employee only uses 0.50 leave
                WHEN ed.[HalfHolidayID] IS NOT NULL THEN 0.50
                -- Standard full day leave
                ELSE 1.00
            END AS [Duration],
            ed.[IsHalfDay],
            ed.[HalfDayPeriod],
            ed.[RequestStatus] AS [Status],
            ed.[CancellationStatus],
            ed.[IsCancellationPending],
            -- Overlap flag
            CASE 
                WHEN ed.[FullHolidayID] IS NOT NULL OR ed.[HalfHolidayID] IS NOT NULL THEN 1 
                ELSE 0 
            END AS [IsHolidayOverlap],
            -- Non-chargeable flag
            CASE 
                WHEN ed.[FullHolidayID] IS NOT NULL 
                     OR (ed.[IsHalfDay] = 1 AND ed.[HalfHolidayID] IS NOT NULL AND ed.[HalfDayPeriod] = ed.[HolidayHalfPeriod])
                     OR ed.[IsWorkingDay] = 0
                THEN 1 
                ELSE 0 
            END AS [IsNonChargeable],
            -- Overlapping holiday title
            COALESCE(ed.[FullHolidayName], ed.[HalfHolidayName]) AS [OverlappingHolidayTitle],
            -- ColorKey
            CASE 
                WHEN ed.[IsCancellationPending] = 1 THEN N'LEAVE_CANCELLATION_PENDING'
                WHEN ed.[FullHolidayID] IS NOT NULL OR (ed.[IsHalfDay] = 1 AND ed.[HalfHolidayID] IS NOT NULL AND ed.[HalfDayPeriod] = ed.[HolidayHalfPeriod]) THEN N'LEAVE_HOLIDAY_OVERLAP'
                WHEN ed.[IsHalfDay] = 1 THEN N'LEAVE_HALF_DAY'
                WHEN ed.[EventDate] >= @Today THEN N'LEAVE_UPCOMING'
                ELSE N'LEAVE_APPROVED'
            END AS [ColorKey]
        FROM ExpandedDays ed
        -- Only include dates that are either working days OR overlap with holidays (do not clutter with raw weekends)
        WHERE (ed.[IsWorkingDay] = 1 OR ed.[FullHolidayID] IS NOT NULL OR ed.[HalfHolidayID] IS NOT NULL);
    END

    -- Step 6: Calculate Summary Totals
    DECLARE @ApprovedLeaveDays DECIMAL(5,2) = 0.00;
    DECLARE @PastLeaveDays DECIMAL(5,2) = 0.00;
    DECLARE @UpcomingLeaveDays DECIMAL(5,2) = 0.00;
    DECLARE @HolidayCount INT = 0;

    SELECT 
        @ApprovedLeaveDays = ISNULL(SUM(CASE WHEN [IsNonChargeable] = 0 THEN [Duration] ELSE 0.00 END), 0.00),
        @PastLeaveDays     = ISNULL(SUM(CASE WHEN [IsNonChargeable] = 0 AND [EventDate] < @Today THEN [Duration] ELSE 0.00 END), 0.00),
        @UpcomingLeaveDays = ISNULL(SUM(CASE WHEN [IsNonChargeable] = 0 AND [EventDate] >= @Today THEN [Duration] ELSE 0.00 END), 0.00)
    FROM #LeaveEvents;

    SELECT @HolidayCount = COUNT(DISTINCT [HolidayID]) FROM #Holidays;

    -- ========================================================================
    -- RESULT SET 1: Profile, Metadata & Summary
    -- ========================================================================
    SELECT 
        1 AS [IsValid],
        CASE 
            WHEN @IsLinkedToEmployee = 1 THEN N'Success'
            ELSE N'Your user account is not linked to an active employee profile.'
        END AS [Message],
        @IsLinkedToEmployee AS [IsLinkedToEmployee],
        ISNULL(@EmployeeID, 0) AS [EmployeeID],
        ISNULL(@EmpNumber, N'') AS [EmployeeNumber],
        ISNULL(@EmpName, @BSPUserID) AS [EmployeeName],
        @DateFrom AS [DateFrom],
        @DateTo   AS [DateTo],
        @ApprovedLeaveDays AS [ApprovedLeaveDays],
        @PastLeaveDays     AS [PastLeaveDays],
        @UpcomingLeaveDays AS [UpcomingLeaveDays],
        @HolidayCount      AS [HolidayCount];

    -- ========================================================================
    -- RESULT SET 2: Day-Level Leave Events
    -- ========================================================================
    SELECT 
        [EventID],
        [EventType],
        [EventDate],
        [Title],
        [LeaveRequestID],
        [RequestNumber],
        [LeaveTypeID],
        [LeaveTypeCode],
        [Duration],
        [IsHalfDay],
        [HalfDayPeriod],
        [Status],
        [CancellationStatus],
        [IsCancellationPending],
        [IsHolidayOverlap],
        [IsNonChargeable],
        [OverlappingHolidayTitle],
        [ColorKey]
    FROM #LeaveEvents
    ORDER BY [EventDate] ASC, [LeaveRequestID] ASC;

    -- ========================================================================
    -- RESULT SET 3: Active Organization Holidays
    -- ========================================================================
    SELECT 
        CONCAT(N'HOLIDAY-', [HolidayID], N'-', CONVERT(NVARCHAR(10), [HolidayDate], 23)) AS [EventID],
        N'HOLIDAY' AS [EventType],
        [HolidayDate] AS [EventDate],
        [HolidayName] AS [Title],
        [HolidayID],
        [HolidayType],
        [SourceType],
        [IsHalfDay],
        [HalfDayPeriod],
        [IsBankHoliday],
        [IsPublicHoliday],
        [IsMercantileHoliday],
        [IsRecurring],
        [Description],
        [ColorKey]
    FROM #Holidays
    ORDER BY [HolidayDate] ASC, [HolidayID] ASC;

END
GO

PRINT 'Created stored procedure: [dbo].[GetMyDashboardCalendar]';
GO

PRINT '>>> Leave & Holiday Calendar Stored Procedures compiled successfully.';
GO

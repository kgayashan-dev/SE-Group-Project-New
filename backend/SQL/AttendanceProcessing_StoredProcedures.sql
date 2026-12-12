-- ============================================================================
-- Script Name : AttendanceProcessing_StoredProcedures.sql
-- Description : Stored Procedures for Biometric Log Integration & Daily Attendance Processing
--               - dbo.ImportBiometricPunchLogs
--               - dbo.GetBiometricPunchLogList
--               - dbo.GetUnmatchedBiometricCodes
--               - dbo.MarkBiometricLogProcessingResult
--               - dbo.ProcessDailyAttendance
--               - dbo.ProcessAttendanceDateRange
--               - dbo.ReprocessEmployeeAttendance
--               - dbo.GetDailyAttendanceList
--               - dbo.GetAttendanceRecordById
--               - dbo.GetEmployeeAttendanceHistory
--               - dbo.FinalizeAttendanceRecords
--               - dbo.ReopenAttendanceRecord
-- Target DB   : GroupProject (SQL Server 2025 Express)
-- Author      : SE-Group-Project Stabilization Team
-- Date        : 2026-11-01
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying AttendanceProcessing_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.ImportBiometricPunchLogs
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ImportBiometricPunchLogs]
    @PunchesJson NVARCHAR(MAX),
    @SourceMode  NVARCHAR(50) = 'CSV', -- 'CSV', 'JSON', 'API', 'EXTERNAL_DB'
    @BSPUserID   NVARCHAR(100),
    @IPAddress   VARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Validate input
    IF @PunchesJson IS NULL OR LTRIM(RTRIM(@PunchesJson)) = '' OR ISJSON(@PunchesJson) <> 1
    BEGIN
        THROW 57001, 'Invalid JSON payload provided for biometric punch logs import.', 1;
    END

    IF @BSPUserID IS NULL OR LTRIM(RTRIM(@BSPUserID)) = ''
    BEGIN
        SET @BSPUserID = 'System';
    END

    -- Temporary table for staged punches
    CREATE TABLE #StagedPunches (
        [StageID]               INT IDENTITY(1,1) PRIMARY KEY,
        [SourceRecordID]        NVARCHAR(150) NULL,
        [BiometricEmployeeCode] NVARCHAR(100) NOT NULL,
        [PunchTime]             DATETIME2(0) NOT NULL,
        [PunchType]             NVARCHAR(30) NULL,
        [DeviceID]              NVARCHAR(100) NULL,
        [DeviceName]            NVARCHAR(200) NULL,
        [LocationName]          NVARCHAR(200) NULL,
        [VerificationMethod]    NVARCHAR(50) NULL,
        [RawData]               NVARCHAR(MAX) NULL,
        [IsDuplicate]           BIT NOT NULL DEFAULT (0),
        [IsMatched]             BIT NOT NULL DEFAULT (0)
    );

    -- Parse JSON into staged table
    INSERT INTO #StagedPunches (
        [SourceRecordID],
        [BiometricEmployeeCode],
        [PunchTime],
        [PunchType],
        [DeviceID],
        [DeviceName],
        [LocationName],
        [VerificationMethod],
        [RawData]
    )
    SELECT
        NULLIF(LTRIM(RTRIM([sourceRecordId])), ''),
        LTRIM(RTRIM([biometricEmployeeCode])),
        CAST([punchTime] AS DATETIME2(0)),
        NULLIF(UPPER(LTRIM(RTRIM([punchType]))), ''),
        NULLIF(LTRIM(RTRIM([deviceId])), ''),
        NULLIF(LTRIM(RTRIM([deviceName])), ''),
        NULLIF(LTRIM(RTRIM([locationName])), ''),
        NULLIF(LTRIM(RTRIM([verificationMethod])), ''),
        NULLIF(LTRIM(RTRIM([rawData])), '')
    FROM OPENJSON(@PunchesJson)
    WITH (
        [sourceRecordId]        NVARCHAR(150) '$.sourceRecordId',
        [biometricEmployeeCode] NVARCHAR(100) '$.biometricEmployeeCode',
        [punchTime]             NVARCHAR(50)  '$.punchTime',
        [punchType]             NVARCHAR(30)  '$.punchType',
        [deviceId]              NVARCHAR(100) '$.deviceId',
        [deviceName]            NVARCHAR(200) '$.deviceName',
        [locationName]          NVARCHAR(200) '$.locationName',
        [verificationMethod]    NVARCHAR(50)  '$.verificationMethod',
        [rawData]               NVARCHAR(MAX) '$.rawData'
    )
    WHERE LTRIM(RTRIM(ISNULL([biometricEmployeeCode], ''))) <> ''
      AND ISDATE([punchTime]) = 1;

    DECLARE @TotalPunches INT = 0;
    SELECT @TotalPunches = COUNT(*) FROM #StagedPunches;

    IF @TotalPunches = 0
    BEGIN
        SELECT 
            0 AS [TotalCount],
            0 AS [InsertedCount],
            0 AS [DuplicateCount],
            0 AS [UnmatchedCount],
            'No valid punch records found in the payload.' AS [Message];
        RETURN;
    END

    -- Detect in-batch duplicates (keep earliest StageID)
    ;WITH BatchDups AS (
        SELECT 
            [StageID],
            ROW_NUMBER() OVER (
                PARTITION BY 
                    CASE WHEN [SourceRecordID] IS NOT NULL THEN [SourceRecordID] ELSE '' END,
                    [BiometricEmployeeCode],
                    [PunchTime],
                    ISNULL([DeviceID], ''),
                    ISNULL([PunchType], '')
                ORDER BY [StageID]
            ) AS [RowNo]
        FROM #StagedPunches
    )
    UPDATE s
    SET s.[IsDuplicate] = 1
    FROM #StagedPunches s
    INNER JOIN BatchDups bd ON s.[StageID] = bd.[StageID]
    WHERE bd.[RowNo] > 1;

    -- Detect duplicates against existing GP_BiometricLogs
    -- Case A: By SourceRecordID (when non-empty)
    UPDATE s
    SET s.[IsDuplicate] = 1
    FROM #StagedPunches s
    WHERE s.[SourceRecordID] IS NOT NULL 
      AND EXISTS (
          SELECT 1 
          FROM [dbo].[GP_BiometricLogs] b
          WHERE b.[SourceRecordID] = s.[SourceRecordID]
      );

    -- Case B: By composite natural key (EmployeeCode, PunchTime, DeviceID, PunchType)
    UPDATE s
    SET s.[IsDuplicate] = 1
    FROM #StagedPunches s
    WHERE s.[IsDuplicate] = 0
      AND EXISTS (
          SELECT 1 
          FROM [dbo].[GP_BiometricLogs] b
          WHERE b.[BiometricEmployeeCode] = s.[BiometricEmployeeCode]
            AND b.[PunchTime] = s.[PunchTime]
            AND ISNULL(b.[DeviceID], '') = ISNULL(s.[DeviceID], '')
            AND ISNULL(b.[PunchType], '') = ISNULL(s.[PunchType], '')
      );

    -- Mark if matched to an active employee
    UPDATE s
    SET s.[IsMatched] = 1
    FROM #StagedPunches s
    INNER JOIN [dbo].[GP_Employees] e ON s.[BiometricEmployeeCode] = e.[BiometricEmployeeCode]
    WHERE e.[IsActive] = 1;

    DECLARE @DuplicateCount INT = 0;
    SELECT @DuplicateCount = COUNT(*) FROM #StagedPunches WHERE [IsDuplicate] = 1;

    DECLARE @UnmatchedCount INT = 0;
    SELECT @UnmatchedCount = COUNT(DISTINCT [BiometricEmployeeCode]) FROM #StagedPunches WHERE [IsMatched] = 0;

    DECLARE @InsertedCount INT = 0;

    BEGIN TRANSACTION;
    BEGIN TRY
        -- Insert non-duplicate records
        INSERT INTO [dbo].[GP_BiometricLogs] (
            [SourceRecordID],
            [BiometricEmployeeCode],
            [PunchTime],
            [PunchType],
            [DeviceID],
            [DeviceName],
            [LocationName],
            [VerificationMethod],
            [RawData],
            [IsProcessed],
            [ProcessingMessage],
            [ImportedDate]
        )
        SELECT
            [SourceRecordID],
            [BiometricEmployeeCode],
            [PunchTime],
            [PunchType],
            [DeviceID],
            [DeviceName],
            [LocationName],
            [VerificationMethod],
            [RawData],
            0,
            CASE WHEN [IsMatched] = 1 THEN NULL ELSE 'Unmatched biometric employee code' END,
            GETDATE()
        FROM #StagedPunches
        WHERE [IsDuplicate] = 0;

        SET @InsertedCount = @@ROWCOUNT;

        -- Audit trail
        DECLARE @Narration NVARCHAR(MAX) = N'Biometric import (' + @SourceMode + N'): ' 
            + CAST(@InsertedCount AS NVARCHAR(10)) + N' inserted, '
            + CAST(@DuplicateCount AS NVARCHAR(10)) + N' duplicates skipped, '
            + CAST(@UnmatchedCount AS NVARCHAR(10)) + N' unmatched codes.';

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName   = 'GP_BiometricLogs',
            @RecordId    = 'IMPORT_BATCH',
            @ActionType  = 'IMPORT',
            @Module      = 'Attendance',
            @Narration   = @Narration,
            @UserId      = @BSPUserID,
            @IPAddress   = @IPAddress;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    -- Return summary
    SELECT 
        @TotalPunches   AS [TotalCount],
        @InsertedCount  AS [InsertedCount],
        @DuplicateCount AS [DuplicateCount],
        @UnmatchedCount AS [UnmatchedCount],
        'Import completed successfully.' AS [Message];
END
GO
PRINT '  + Created procedure dbo.ImportBiometricPunchLogs';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetBiometricPunchLogList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetBiometricPunchLogList]
    @StartDate             DATE          = NULL,
    @EndDate               DATE          = NULL,
    @BiometricEmployeeCode NVARCHAR(100) = NULL,
    @DeviceID              NVARCHAR(100) = NULL,
    @IsProcessed           BIT           = NULL,
    @IsMatchedOnly         BIT           = NULL, -- 1 = matched, 0 = unmatched, NULL = all
    @SearchText            NVARCHAR(100) = NULL,
    @PageNumber            INT           = 1,
    @PageSize              INT           = 50
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 SET @PageSize = 50;
    IF @PageSize > 500 SET @PageSize = 500;

    SET @BiometricEmployeeCode = NULLIF(LTRIM(RTRIM(@BiometricEmployeeCode)), '');
    SET @DeviceID = NULLIF(LTRIM(RTRIM(@DeviceID)), '');
    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    ;WITH FilteredLogs AS (
        SELECT
            b.[BiometricLogID],
            b.[SourceRecordID],
            b.[BiometricEmployeeCode],
            b.[PunchTime],
            CONVERT(VARCHAR(10), CAST(b.[PunchTime] AS DATE), 120) AS [PunchDateFormatted],
            CONVERT(VARCHAR(8), CAST(b.[PunchTime] AS TIME), 108) AS [PunchTimeFormatted],
            b.[PunchType],
            b.[DeviceID],
            b.[DeviceName],
            b.[LocationName],
            b.[VerificationMethod],
            b.[IsProcessed],
            b.[ProcessingMessage],
            b.[ImportedDate],
            CASE WHEN e.[EmployeeID] IS NOT NULL THEN 1 ELSE 0 END AS [IsMatched],
            e.[EmployeeID],
            e.[EmployeeNumber],
            ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
            d.[DepartmentName]
        FROM [dbo].[GP_BiometricLogs] b
        LEFT JOIN [dbo].[GP_Employees] e ON b.[BiometricEmployeeCode] = e.[BiometricEmployeeCode] AND e.[IsActive] = 1
        LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
        WHERE (@StartDate IS NULL OR CAST(b.[PunchTime] AS DATE) >= @StartDate)
          AND (@EndDate IS NULL OR CAST(b.[PunchTime] AS DATE) <= @EndDate)
          AND (@BiometricEmployeeCode IS NULL OR b.[BiometricEmployeeCode] = @BiometricEmployeeCode)
          AND (@DeviceID IS NULL OR b.[DeviceID] = @DeviceID)
          AND (@IsProcessed IS NULL OR b.[IsProcessed] = @IsProcessed)
          AND (@IsMatchedOnly IS NULL OR (@IsMatchedOnly = 1 AND e.[EmployeeID] IS NOT NULL) OR (@IsMatchedOnly = 0 AND e.[EmployeeID] IS NULL))
          AND (@SearchText IS NULL OR (
                b.[BiometricEmployeeCode] LIKE '%' + @SearchText + '%'
             OR b.[DeviceID] LIKE '%' + @SearchText + '%'
             OR b.[DeviceName] LIKE '%' + @SearchText + '%'
             OR e.[EmployeeNumber] LIKE '%' + @SearchText + '%'
             OR e.[FirstName] LIKE '%' + @SearchText + '%'
             OR e.[LastName] LIKE '%' + @SearchText + '%'
             OR e.[DisplayName] LIKE '%' + @SearchText + '%'
          ))
    )
    SELECT
        fl.*,
        COUNT(1) OVER () AS [TotalCount]
    FROM FilteredLogs fl
    ORDER BY fl.[PunchTime] DESC, fl.[BiometricLogID] DESC
    OFFSET @Offset ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure dbo.GetBiometricPunchLogList';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetUnmatchedBiometricCodes
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetUnmatchedBiometricCodes]
    @SearchText NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT
        b.[BiometricEmployeeCode],
        COUNT(1) AS [TotalPunches],
        MIN(b.[PunchTime]) AS [FirstPunchTime],
        MAX(b.[PunchTime]) AS [LastPunchTime],
        MAX(b.[DeviceID]) AS [SampleDeviceID],
        MAX(b.[LocationName]) AS [SampleLocation]
    FROM [dbo].[GP_BiometricLogs] b
    LEFT JOIN [dbo].[GP_Employees] e ON b.[BiometricEmployeeCode] = e.[BiometricEmployeeCode] AND e.[IsActive] = 1
    WHERE e.[EmployeeID] IS NULL
      AND (@SearchText IS NULL OR b.[BiometricEmployeeCode] LIKE '%' + @SearchText + '%')
    GROUP BY b.[BiometricEmployeeCode]
    ORDER BY COUNT(1) DESC, b.[BiometricEmployeeCode];
END
GO
PRINT '  + Created procedure dbo.GetUnmatchedBiometricCodes';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.MarkBiometricLogProcessingResult
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[MarkBiometricLogProcessingResult]
    @BiometricLogID     BIGINT,
    @IsProcessed        BIT,
    @ProcessingMessage  NVARCHAR(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dbo].[GP_BiometricLogs]
    SET [IsProcessed] = @IsProcessed,
        [ProcessingMessage] = @ProcessingMessage
    WHERE [BiometricLogID] = @BiometricLogID;
END
GO
PRINT '  + Created procedure dbo.MarkBiometricLogProcessingResult';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.ProcessDailyAttendance
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessDailyAttendance]
    @AttendanceDate    DATE,
    @DepartmentID      INT          = NULL,
    @EmployeeID        INT          = NULL,
    @OverwriteExisting BIT          = 0,
    @BSPUserID         NVARCHAR(100),
    @IPAddress         VARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @AttendanceDate IS NULL
    BEGIN
        SET @AttendanceDate = CAST(GETDATE() AS DATE);
    END

    IF @BSPUserID IS NULL OR LTRIM(RTRIM(@BSPUserID)) = ''
    BEGIN
        SET @BSPUserID = 'System';
    END

    -- Metrics counters
    DECLARE @TotalEmployees         INT = 0;
    DECLARE @ProcessedCount         INT = 0;
    DECLARE @PresentCount           INT = 0;
    DECLARE @LateCount              INT = 0;
    DECLARE @EarlyDepartureCount    INT = 0;
    DECLARE @AbsentCount            INT = 0;
    DECLARE @OnLeaveCount           INT = 0;
    DECLARE @HolidayCount           INT = 0;
    DECLARE @NonWorkingCount        INT = 0;
    DECLARE @IncompleteCount        INT = 0;
    DECLARE @NoShiftCount           INT = 0;
    DECLARE @SkippedFinalizedCount  INT = 0;

    -- Global Holiday check for this date
    DECLARE @GlobalIsHoliday BIT = 0;
    DECLARE @GlobalHolidayName NVARCHAR(200) = NULL;
    DECLARE @GlobalIsHalfDayHoliday BIT = 0;

    SELECT TOP 1
        @GlobalIsHoliday = 1,
        @GlobalHolidayName = [HolidayName],
        @GlobalIsHalfDayHoliday = [IsHalfDay]
    FROM [dbo].[GP_Holidays]
    WHERE [IsActive] = 1
      AND (
          [HolidayDate] = @AttendanceDate
          OR ([IsRecurring] = 1 AND MONTH([HolidayDate]) = MONTH(@AttendanceDate) AND DAY([HolidayDate]) = DAY(@AttendanceDate))
      )
    ORDER BY CASE WHEN [HolidayDate] = @AttendanceDate THEN 0 ELSE 1 END, [HolidayID];

    -- Day of week for AttendanceDate (1=Monday, 2=Tuesday, ..., 7=Sunday)
    DECLARE @DayOfWeekNum INT = ((DATEPART(dw, @AttendanceDate) + @@DATEFIRST - 2) % 7) + 1;

    -- Temporary table for eligible employees
    CREATE TABLE #EmployeesToProcess (
        [EmployeeID]            INT NOT NULL PRIMARY KEY,
        [EmployeeNumber]        NVARCHAR(50) NOT NULL,
        [BiometricEmployeeCode] NVARCHAR(100) NULL,
        [DepartmentID]          INT NULL
    );

    INSERT INTO #EmployeesToProcess ([EmployeeID], [EmployeeNumber], [BiometricEmployeeCode], [DepartmentID])
    SELECT [EmployeeID], [EmployeeNumber], LTRIM(RTRIM([BiometricEmployeeCode])), [DepartmentID]
    FROM [dbo].[GP_Employees]
    WHERE [IsActive] = 1
      AND (@EmployeeID IS NULL OR [EmployeeID] = @EmployeeID)
      AND (@DepartmentID IS NULL OR [DepartmentID] = @DepartmentID);

    SELECT @TotalEmployees = COUNT(*) FROM #EmployeesToProcess;

    IF @TotalEmployees = 0
    BEGIN
        SELECT 
            0 AS [TotalEmployees],
            0 AS [ProcessedCount],
            0 AS [PresentCount],
            0 AS [LateCount],
            0 AS [EarlyDepartureCount],
            0 AS [AbsentCount],
            0 AS [OnLeaveCount],
            0 AS [HolidayCount],
            0 AS [NonWorkingCount],
            0 AS [IncompleteCount],
            0 AS [NoShiftCount],
            0 AS [SkippedFinalizedCount],
            'No active employees found matching criteria.' AS [Message];
        RETURN;
    END

    -- Cursor or iteration over each employee
    DECLARE @CurEmpID INT;
    DECLARE @CurEmpCode NVARCHAR(100);

    DECLARE emp_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT [EmployeeID], [BiometricEmployeeCode] FROM #EmployeesToProcess;

    OPEN emp_cursor;
    FETCH NEXT FROM emp_cursor INTO @CurEmpID, @CurEmpCode;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        -- Check existing attendance record
        DECLARE @ExistingRecordID BIGINT = NULL;
        DECLARE @ExistingIsFinalized BIT = 0;

        SELECT TOP 1
            @ExistingRecordID = [AttendanceRecordID],
            @ExistingIsFinalized = [IsFinalized]
        FROM [dbo].[GP_AttendanceRecords]
        WHERE [EmployeeID] = @CurEmpID
          AND [AttendanceDate] = @AttendanceDate;

        IF @ExistingRecordID IS NOT NULL AND @ExistingIsFinalized = 1
        BEGIN
            SET @SkippedFinalizedCount = @SkippedFinalizedCount + 1;
            FETCH NEXT FROM emp_cursor INTO @CurEmpID, @CurEmpCode;
            CONTINUE;
        END

        IF @ExistingRecordID IS NOT NULL AND @ExistingIsFinalized = 0 AND @OverwriteExisting = 0
        BEGIN
            -- Do not overwrite unless requested
            FETCH NEXT FROM emp_cursor INTO @CurEmpID, @CurEmpCode;
            CONTINUE;
        END

        -- 1. Check Approved Leave for this employee
        DECLARE @IsOnLeave BIT = 0;
        DECLARE @LeaveReqID BIGINT = NULL;
        DECLARE @IsHalfDayLeave BIT = 0;

        SELECT TOP 1
            @IsOnLeave = 1,
            @LeaveReqID = [LeaveRequestID],
            @IsHalfDayLeave = [IsHalfDay]
        FROM [dbo].[GP_LeaveRequests]
        WHERE [EmployeeID] = @CurEmpID
          AND [RequestStatus] = 'APPROVED'
          AND [IsActive] = 1
          AND @AttendanceDate >= [StartDate]
          AND @AttendanceDate <= [EndDate];

        -- 2. Resolve Effective Work Shift
        DECLARE @ShiftAssignmentCount INT = 0;
        DECLARE @ShiftID INT = NULL;
        DECLARE @ShiftCode NVARCHAR(50) = NULL;
        DECLARE @StartTime TIME = NULL;
        DECLARE @EndTime TIME = NULL;
        DECLARE @IsOvernight BIT = 0;
        DECLARE @BreakMinutes INT = 0;
        DECLARE @LateGraceMinutes INT = 0;
        DECLARE @EarlyGraceMinutes INT = 0;
        DECLARE @MinFullDayMinutes INT = 0;
        DECLARE @MinHalfDayMinutes INT = 0;
        DECLARE @IsWorkingDayToday BIT = 1;

        SELECT @ShiftAssignmentCount = COUNT(1)
        FROM [dbo].[GP_EmployeeShiftAssignments] a
        INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
        WHERE a.[EmployeeID] = @CurEmpID
          AND a.[IsActive] = 1
          AND a.[EffectiveFrom] <= @AttendanceDate
          AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @AttendanceDate);

        IF @ShiftAssignmentCount > 1
        BEGIN
            -- Multiple conflicting shifts
            SET @NoShiftCount = @NoShiftCount + 1;
            
            IF @ExistingRecordID IS NOT NULL
            BEGIN
                UPDATE [dbo].[GP_AttendanceRecords]
                SET [ShiftID] = NULL,
                    [AttendanceStatus] = 'ERROR',
                    [ProcessingStatus] = 'CONFLICT_MULTIPLE_SHIFTS',
                    [Remarks] = 'Data integrity conflict: Multiple active shift assignments on this date.',
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy] = @BSPUserID
                WHERE [AttendanceRecordID] = @ExistingRecordID;
            END
            ELSE
            BEGIN
                INSERT INTO [dbo].[GP_AttendanceRecords] (
                    [EmployeeID], [AttendanceDate], [ShiftID], [AttendanceStatus], [ProcessingStatus], [Remarks], [CreatedBy]
                )
                VALUES (
                    @CurEmpID, @AttendanceDate, NULL, 'ERROR', 'CONFLICT_MULTIPLE_SHIFTS', 'Data integrity conflict: Multiple active shift assignments on this date.', @BSPUserID
                );
            END

            FETCH NEXT FROM emp_cursor INTO @CurEmpID, @CurEmpCode;
            CONTINUE;
        END

        IF @ShiftAssignmentCount = 1
        BEGIN
            SELECT TOP 1
                @ShiftID = s.[ShiftID],
                @ShiftCode = s.[ShiftCode],
                @StartTime = s.[StartTime],
                @EndTime = s.[EndTime],
                @IsOvernight = s.[IsOvernightShift],
                @BreakMinutes = s.[BreakDurationMinutes],
                @LateGraceMinutes = s.[LateGraceMinutes],
                @EarlyGraceMinutes = s.[EarlyDepartureGraceMinutes],
                @MinFullDayMinutes = s.[MinimumFullDayMinutes],
                @MinHalfDayMinutes = s.[MinimumHalfDayMinutes],
                @IsWorkingDayToday = CASE @DayOfWeekNum
                    WHEN 1 THEN s.[IsMonday]
                    WHEN 2 THEN s.[IsTuesday]
                    WHEN 3 THEN s.[IsWednesday]
                    WHEN 4 THEN s.[IsThursday]
                    WHEN 5 THEN s.[IsFriday]
                    WHEN 6 THEN s.[IsSaturday]
                    WHEN 7 THEN s.[IsSunday]
                    ELSE 1
                END
            FROM [dbo].[GP_EmployeeShiftAssignments] a
            INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
            WHERE a.[EmployeeID] = @CurEmpID
              AND a.[IsActive] = 1
              AND a.[EffectiveFrom] <= @AttendanceDate
              AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @AttendanceDate);
        END

        -- If no shift assigned
        IF @ShiftID IS NULL
        BEGIN
            SET @NoShiftCount = @NoShiftCount + 1;
            DECLARE @NoShiftStatus NVARCHAR(50) = CASE
                WHEN @IsOnLeave = 1 THEN 'ON_LEAVE'
                WHEN @GlobalIsHoliday = 1 THEN 'HOLIDAY'
                ELSE 'NO_SHIFT'
            END;

            IF @ExistingRecordID IS NOT NULL
            BEGIN
                UPDATE [dbo].[GP_AttendanceRecords]
                SET [ShiftID] = NULL,
                    [FirstCheckIn] = NULL,
                    [LastCheckOut] = NULL,
                    [WorkedMinutes] = 0,
                    [LateMinutes] = 0,
                    [EarlyDepartureMinutes] = 0,
                    [OvertimeMinutes] = 0,
                    [AttendanceStatus] = @NoShiftStatus,
                    [LeaveRequestID] = @LeaveReqID,
                    [ProcessingStatus] = 'NO_SHIFT_ASSIGNED',
                    [Remarks] = 'No work shift assigned for this date.',
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy] = @BSPUserID
                WHERE [AttendanceRecordID] = @ExistingRecordID;
            END
            ELSE
            BEGIN
                INSERT INTO [dbo].[GP_AttendanceRecords] (
                    [EmployeeID], [AttendanceDate], [ShiftID], [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                    [AttendanceStatus], [LeaveRequestID], [ProcessingStatus], [Remarks], [CreatedBy]
                )
                VALUES (
                    @CurEmpID, @AttendanceDate, NULL, 0, 0, 0, 0,
                    @NoShiftStatus, @LeaveReqID, 'NO_SHIFT_ASSIGNED', 'No work shift assigned for this date.', @BSPUserID
                );
            END

            FETCH NEXT FROM emp_cursor INTO @CurEmpID, @CurEmpCode;
            CONTINUE;
        END

        -- 3. Resolve Biometric Punches for this Shift
        -- Define shift boundaries:
        DECLARE @EndDateForShift DATE = CASE WHEN @IsOvernight = 1 THEN DATEADD(DAY, 1, @AttendanceDate) ELSE @AttendanceDate END;
        DECLARE @SchedStart DATETIME2(0) = CAST(CONVERT(VARCHAR(10), @AttendanceDate, 120) + ' ' + CONVERT(VARCHAR(8), @StartTime, 108) AS DATETIME2(0));
        DECLARE @SchedEnd   DATETIME2(0) = CAST(CONVERT(VARCHAR(10), @EndDateForShift, 120) + ' ' + CONVERT(VARCHAR(8), @EndTime, 108) AS DATETIME2(0));

        -- Punch capture window (allow 2 hrs before start, 4 hrs after end)
        DECLARE @WindowStart DATETIME2(0) = DATEADD(HOUR, -2, @SchedStart);
        DECLARE @WindowEnd   DATETIME2(0) = DATEADD(HOUR, 4, @SchedEnd);

        DECLARE @PunchCount INT = 0;
        DECLARE @FirstCheckIn DATETIME2(0) = NULL;
        DECLARE @LastCheckOut DATETIME2(0) = NULL;

        IF @CurEmpCode IS NOT NULL AND @CurEmpCode <> ''
        BEGIN
            -- Find punches in window
            SELECT 
                @PunchCount = COUNT(*),
                @FirstCheckIn = MIN([PunchTime]),
                @LastCheckOut = MAX([PunchTime])
            FROM [dbo].[GP_BiometricLogs]
            WHERE [BiometricEmployeeCode] = @CurEmpCode
              AND [PunchTime] >= @WindowStart
              AND [PunchTime] <= @WindowEnd;

            -- Check if separate IN/OUT punches are available
            DECLARE @ExplicitIn DATETIME2(0) = NULL;
            DECLARE @ExplicitOut DATETIME2(0) = NULL;

            SELECT @ExplicitIn = MIN([PunchTime])
            FROM [dbo].[GP_BiometricLogs]
            WHERE [BiometricEmployeeCode] = @CurEmpCode
              AND [PunchTime] >= @WindowStart
              AND [PunchTime] <= @WindowEnd
              AND [PunchType] = 'IN';

            SELECT @ExplicitOut = MAX([PunchTime])
            FROM [dbo].[GP_BiometricLogs]
            WHERE [BiometricEmployeeCode] = @CurEmpCode
              AND [PunchTime] >= @WindowStart
              AND [PunchTime] <= @WindowEnd
              AND [PunchType] = 'OUT';

            IF @ExplicitIn IS NOT NULL
                SET @FirstCheckIn = @ExplicitIn;
            IF @ExplicitOut IS NOT NULL AND @ExplicitOut > @FirstCheckIn
                SET @LastCheckOut = @ExplicitOut;

            -- Mark these logs as processed
            UPDATE [dbo].[GP_BiometricLogs]
            SET [IsProcessed] = 1,
                [ProcessingMessage] = 'Processed for AttendanceDate: ' + CONVERT(VARCHAR(10), @AttendanceDate, 120)
            WHERE [BiometricEmployeeCode] = @CurEmpCode
              AND [PunchTime] >= @WindowStart
              AND [PunchTime] <= @WindowEnd;
        END

        -- 4. Calculate Attendance Metrics
        DECLARE @WorkedMinutes INT = 0;
        DECLARE @LateMinutes INT = 0;
        DECLARE @EarlyMinutes INT = 0;
        DECLARE @OvertimeMinutes INT = 0;
        DECLARE @CalculatedStatus NVARCHAR(50) = 'PENDING';
        DECLARE @ProcStatus NVARCHAR(50) = 'PROCESSED';
        DECLARE @RemarksText NVARCHAR(1000) = NULL;

        -- Scheduled net shift duration
        DECLARE @ScheduledGrossMinutes INT = DATEDIFF(MINUTE, @SchedStart, @SchedEnd);
        DECLARE @ScheduledNetMinutes INT = CASE 
            WHEN @ScheduledGrossMinutes > @BreakMinutes THEN @ScheduledGrossMinutes - @BreakMinutes 
            ELSE @ScheduledGrossMinutes 
        END;

        IF @PunchCount = 0
        BEGIN
            -- No punches recorded
            IF @IsOnLeave = 1
            BEGIN
                SET @CalculatedStatus = 'ON_LEAVE';
                SET @OnLeaveCount = @OnLeaveCount + 1;
            END
            ELSE IF @GlobalIsHoliday = 1
            BEGIN
                SET @CalculatedStatus = 'HOLIDAY';
                SET @HolidayCount = @HolidayCount + 1;
            END
            ELSE IF @IsWorkingDayToday = 0
            BEGIN
                SET @CalculatedStatus = 'NON_WORKING_DAY';
                SET @NonWorkingCount = @NonWorkingCount + 1;
            END
            ELSE
            BEGIN
                SET @CalculatedStatus = 'ABSENT';
                SET @AbsentCount = @AbsentCount + 1;
            END
        END
        ELSE IF @PunchCount = 1 OR @FirstCheckIn = @LastCheckOut
        BEGIN
            -- Single punch recorded
            SET @CalculatedStatus = 'INCOMPLETE_PUNCH';
            SET @IncompleteCount = @IncompleteCount + 1;
            SET @WorkedMinutes = 0;
            SET @LastCheckOut = NULL; -- Clear checkout when only single punch

            -- Late calculation for single check-in punch
            IF @FirstCheckIn > DATEADD(MINUTE, @LateGraceMinutes, @SchedStart)
               AND @IsOnLeave = 0 AND @GlobalIsHoliday = 0
            BEGIN
                SET @LateMinutes = DATEDIFF(MINUTE, @SchedStart, @FirstCheckIn);
            END
            SET @RemarksText = 'Incomplete punch: only check-in punch recorded.';
        END
        ELSE
        BEGIN
            -- Both check-in and check-out exist
            DECLARE @RawDuration INT = DATEDIFF(MINUTE, @FirstCheckIn, @LastCheckOut);
            
            -- Deduct break duration once if raw work exceeds break duration
            IF @RawDuration > @BreakMinutes AND @BreakMinutes > 0
                SET @WorkedMinutes = @RawDuration - @BreakMinutes;
            ELSE
                SET @WorkedMinutes = @RawDuration;

            -- Late calculation
            IF @FirstCheckIn > DATEADD(MINUTE, @LateGraceMinutes, @SchedStart)
               AND @IsOnLeave = 0 AND @GlobalIsHoliday = 0
            BEGIN
                SET @LateMinutes = DATEDIFF(MINUTE, @SchedStart, @FirstCheckIn);
            END

            -- Early departure calculation
            IF @LastCheckOut < DATEADD(MINUTE, -@EarlyGraceMinutes, @SchedEnd)
               AND @IsOnLeave = 0 AND @GlobalIsHoliday = 0
            BEGIN
                SET @EarlyMinutes = DATEDIFF(MINUTE, @LastCheckOut, @SchedEnd);
            END

            -- Overtime calculation (Worked minutes exceeding scheduled net shift)
            IF @WorkedMinutes > @ScheduledNetMinutes
            BEGIN
                SET @OvertimeMinutes = @WorkedMinutes - @ScheduledNetMinutes;
            END

            -- Status determination based on thresholds
            IF @MinHalfDayMinutes > 0 AND @WorkedMinutes < @MinHalfDayMinutes
            BEGIN
                SET @CalculatedStatus = 'ABSENT';
                SET @AbsentCount = @AbsentCount + 1;
                SET @RemarksText = 'Worked duration below minimum half-day threshold.';
            END
            ELSE IF @MinFullDayMinutes > 0 AND @WorkedMinutes < @MinFullDayMinutes
            BEGIN
                SET @CalculatedStatus = 'HALF_DAY';
                SET @RemarksText = 'Worked duration below minimum full-day threshold.';
            END
            ELSE IF @LateMinutes > 0 AND @EarlyMinutes > 0
            BEGIN
                SET @CalculatedStatus = 'LATE_AND_EARLY';
                SET @LateCount = @LateCount + 1;
                SET @EarlyDepartureCount = @EarlyDepartureCount + 1;
            END
            ELSE IF @LateMinutes > 0
            BEGIN
                SET @CalculatedStatus = 'LATE';
                SET @LateCount = @LateCount + 1;
            END
            ELSE IF @EarlyMinutes > 0
            BEGIN
                SET @CalculatedStatus = 'EARLY_DEPARTURE';
                SET @EarlyDepartureCount = @EarlyDepartureCount + 1;
            END
            ELSE
            BEGIN
                SET @CalculatedStatus = 'PRESENT';
                SET @PresentCount = @PresentCount + 1;
            END
        END

        -- 5. Upsert Attendance Record
        IF @ExistingRecordID IS NOT NULL
        BEGIN
            UPDATE [dbo].[GP_AttendanceRecords]
            SET [ShiftID]               = @ShiftID,
                [FirstCheckIn]          = @FirstCheckIn,
                [LastCheckOut]          = @LastCheckOut,
                [WorkedMinutes]         = @WorkedMinutes,
                [LateMinutes]           = @LateMinutes,
                [EarlyDepartureMinutes] = @EarlyMinutes,
                [OvertimeMinutes]       = @OvertimeMinutes,
                [AttendanceStatus]      = @CalculatedStatus,
                [LeaveRequestID]        = @LeaveReqID,
                [ProcessingStatus]      = @ProcStatus,
                [Remarks]               = @RemarksText,
                [UpdatedDate]           = GETDATE(),
                [UpdatedBy]             = @BSPUserID
            WHERE [AttendanceRecordID] = @ExistingRecordID;
        END
        ELSE
        BEGIN
            INSERT INTO [dbo].[GP_AttendanceRecords] (
                [EmployeeID],
                [AttendanceDate],
                [ShiftID],
                [FirstCheckIn],
                [LastCheckOut],
                [WorkedMinutes],
                [LateMinutes],
                [EarlyDepartureMinutes],
                [OvertimeMinutes],
                [AttendanceStatus],
                [LeaveRequestID],
                [IsManualEntry],
                [ProcessingStatus],
                [Remarks],
                [IsFinalized],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @CurEmpID,
                @AttendanceDate,
                @ShiftID,
                @FirstCheckIn,
                @LastCheckOut,
                @WorkedMinutes,
                @LateMinutes,
                @EarlyMinutes,
                @OvertimeMinutes,
                @CalculatedStatus,
                @LeaveReqID,
                0,
                @ProcStatus,
                @RemarksText,
                0,
                GETDATE(),
                @BSPUserID
            );
        END

        SET @ProcessedCount = @ProcessedCount + 1;

        FETCH NEXT FROM emp_cursor INTO @CurEmpID, @CurEmpCode;
    END

    CLOSE emp_cursor;
    DEALLOCATE emp_cursor;

    -- Audit processing run
    DECLARE @AuditNarration NVARCHAR(MAX) = N'Processed attendance for ' + CONVERT(VARCHAR(10), @AttendanceDate, 120) 
        + N': ' + CAST(@ProcessedCount AS NVARCHAR(10)) + N' processed, '
        + CAST(@PresentCount AS NVARCHAR(10)) + N' present, '
        + CAST(@LateCount AS NVARCHAR(10)) + N' late, '
        + CAST(@AbsentCount AS NVARCHAR(10)) + N' absent, '
        + CAST(@SkippedFinalizedCount AS NVARCHAR(10)) + N' finalized skipped.';

    DECLARE @AuditRecordId NVARCHAR(100) = CONVERT(VARCHAR(10), @AttendanceDate, 120);

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName   = 'GP_AttendanceRecords',
        @RecordId    = @AuditRecordId,
        @ActionType  = 'PROCESS',
        @Module      = 'Attendance',
        @Narration   = @AuditNarration,
        @UserId      = @BSPUserID,
        @IPAddress   = @IPAddress;

    -- Return summary
    SELECT
        @TotalEmployees         AS [TotalEmployees],
        @ProcessedCount         AS [ProcessedCount],
        @PresentCount           AS [PresentCount],
        @LateCount              AS [LateCount],
        @EarlyDepartureCount    AS [EarlyDepartureCount],
        @AbsentCount            AS [AbsentCount],
        @OnLeaveCount           AS [OnLeaveCount],
        @HolidayCount           AS [HolidayCount],
        @NonWorkingCount        AS [NonWorkingCount],
        @IncompleteCount        AS [IncompleteCount],
        @NoShiftCount           AS [NoShiftCount],
        @SkippedFinalizedCount  AS [SkippedFinalizedCount],
        'Daily attendance processing complete.' AS [Message];
END
GO
PRINT '  + Created procedure dbo.ProcessDailyAttendance';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.ProcessAttendanceDateRange
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ProcessAttendanceDateRange]
    @StartDate         DATE,
    @EndDate           DATE,
    @DepartmentID      INT          = NULL,
    @EmployeeID        INT          = NULL,
    @OverwriteExisting BIT          = 0,
    @BSPUserID         NVARCHAR(100),
    @IPAddress         VARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @StartDate IS NULL OR @EndDate IS NULL
    BEGIN
        THROW 57005, 'StartDate and EndDate are required.', 1;
    END

    IF @EndDate < @StartDate
    BEGIN
        THROW 57006, 'EndDate cannot be earlier than StartDate.', 1;
    END

    IF DATEDIFF(DAY, @StartDate, @EndDate) > 31
    BEGIN
        THROW 57007, 'Date range cannot exceed 31 days per batch processing run.', 1;
    END

    DECLARE @CurrentDate DATE = @StartDate;
    DECLARE @DaysProcessed INT = 0;

    WHILE @CurrentDate <= @EndDate
    BEGIN
        EXEC [dbo].[ProcessDailyAttendance]
            @AttendanceDate    = @CurrentDate,
            @DepartmentID      = @DepartmentID,
            @EmployeeID        = @EmployeeID,
            @OverwriteExisting = @OverwriteExisting,
            @BSPUserID         = @BSPUserID,
            @IPAddress         = @IPAddress;

        SET @DaysProcessed = @DaysProcessed + 1;
        SET @CurrentDate = DATEADD(DAY, 1, @CurrentDate);
    END

    SELECT 
        @DaysProcessed AS [DaysProcessed],
        @StartDate     AS [StartDate],
        @EndDate       AS [EndDate],
        'Date range attendance processing completed successfully.' AS [Message];
END
GO
PRINT '  + Created procedure dbo.ProcessAttendanceDateRange';
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.ReprocessEmployeeAttendance
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ReprocessEmployeeAttendance]
    @EmployeeID        INT,
    @AttendanceDate    DATE,
    @ForceOverwrite    BIT          = 0,
    @BSPUserID         NVARCHAR(100),
    @IPAddress         VARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 57010, 'Valid EmployeeID is required.', 1;
    END

    IF @AttendanceDate IS NULL
    BEGIN
        THROW 57011, 'Valid AttendanceDate is required.', 1;
    END

    -- Check if finalized
    DECLARE @IsFinalized BIT = 0;
    SELECT @IsFinalized = [IsFinalized]
    FROM [dbo].[GP_AttendanceRecords]
    WHERE [EmployeeID] = @EmployeeID
      AND [AttendanceDate] = @AttendanceDate;

    IF @IsFinalized = 1 AND @ForceOverwrite = 0
    BEGIN
        THROW 57020, 'Cannot reprocess finalized attendance record. Reopen the record first.', 1;
    END

    -- Execute processing for single employee
    EXEC [dbo].[ProcessDailyAttendance]
        @AttendanceDate    = @AttendanceDate,
        @DepartmentID      = NULL,
        @EmployeeID        = @EmployeeID,
        @OverwriteExisting = 1,
        @BSPUserID         = @BSPUserID,
        @IPAddress         = @IPAddress;

    -- Return updated record
    SELECT TOP 1
        r.[AttendanceRecordID],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        d.[DepartmentName],
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        r.[AttendanceDate],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [ScheduledStartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108) AS [ScheduledEndTimeFormatted],
        r.[FirstCheckIn],
        r.[LastCheckOut],
        r.[WorkedMinutes],
        r.[LateMinutes],
        r.[EarlyDepartureMinutes],
        r.[OvertimeMinutes],
        r.[AttendanceStatus],
        r.[LeaveRequestID],
        r.[IsManualEntry],
        r.[ProcessingStatus],
        r.[Remarks],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy],
        r.[ReopenedDate],
        r.[ReopenedBy],
        r.[ReopenReason]
    FROM [dbo].[GP_AttendanceRecords] r
    INNER JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    WHERE r.[EmployeeID] = @EmployeeID
      AND r.[AttendanceDate] = @AttendanceDate;
END
GO
PRINT '  + Created procedure dbo.ReprocessEmployeeAttendance';
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetDailyAttendanceList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDailyAttendanceList]
    @AttendanceDate   DATE,
    @DepartmentID     INT           = NULL,
    @ShiftID          INT           = NULL,
    @AttendanceStatus NVARCHAR(50)  = NULL,
    @IsFinalized      BIT           = NULL,
    @SearchText       NVARCHAR(100) = NULL,
    @PageNumber       INT           = 1,
    @PageSize         INT           = 50
AS
BEGIN
    SET NOCOUNT ON;

    IF @AttendanceDate IS NULL
        SET @AttendanceDate = CAST(GETDATE() AS DATE);

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 SET @PageSize = 50;
    IF @PageSize > 500 SET @PageSize = 500;

    SET @AttendanceStatus = NULLIF(UPPER(LTRIM(RTRIM(@AttendanceStatus))), 'ALL');
    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    -- Return summary counts for requested date
    SELECT
        COUNT(1) AS [TotalRecords],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'PRESENT' THEN 1 ELSE 0 END), 0) AS [PresentCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] IN ('LATE', 'LATE_AND_EARLY') THEN 1 ELSE 0 END), 0) AS [LateCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] IN ('EARLY_DEPARTURE', 'LATE_AND_EARLY') THEN 1 ELSE 0 END), 0) AS [EarlyDepartureCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'ABSENT' THEN 1 ELSE 0 END), 0) AS [AbsentCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'ON_LEAVE' THEN 1 ELSE 0 END), 0) AS [OnLeaveCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'HOLIDAY' THEN 1 ELSE 0 END), 0) AS [HolidayCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'NON_WORKING_DAY' THEN 1 ELSE 0 END), 0) AS [NonWorkingCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'INCOMPLETE_PUNCH' THEN 1 ELSE 0 END), 0) AS [IncompleteCount],
        ISNULL(SUM(CASE WHEN r.[AttendanceStatus] = 'NO_SHIFT' THEN 1 ELSE 0 END), 0) AS [NoShiftCount],
        ISNULL(SUM(CASE WHEN r.[IsFinalized] = 1 THEN 1 ELSE 0 END), 0) AS [FinalizedCount]
    FROM [dbo].[GP_AttendanceRecords] r
    INNER JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
    WHERE r.[AttendanceDate] = @AttendanceDate
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@ShiftID IS NULL OR r.[ShiftID] = @ShiftID);

    -- Return paginated list
    ;WITH FilteredAttendance AS (
        SELECT
            r.[AttendanceRecordID],
            r.[EmployeeID],
            e.[EmployeeNumber],
            ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
            e.[BiometricEmployeeCode],
            d.[DepartmentID],
            d.[DepartmentName],
            s.[ShiftID],
            s.[ShiftCode],
            s.[ShiftName],
            s.[IsOvernightShift],
            r.[AttendanceDate],
            CONVERT(VARCHAR(5), s.[StartTime], 108) AS [ScheduledStartTimeFormatted],
            CONVERT(VARCHAR(5), s.[EndTime], 108) AS [ScheduledEndTimeFormatted],
            r.[FirstCheckIn],
            CONVERT(VARCHAR(8), CAST(r.[FirstCheckIn] AS TIME), 108) AS [FirstCheckInTimeFormatted],
            r.[LastCheckOut],
            CONVERT(VARCHAR(8), CAST(r.[LastCheckOut] AS TIME), 108) AS [LastCheckOutTimeFormatted],
            r.[WorkedMinutes],
            r.[LateMinutes],
            r.[EarlyDepartureMinutes],
            r.[OvertimeMinutes],
            r.[AttendanceStatus],
            r.[LeaveRequestID],
            r.[IsManualEntry],
            r.[ProcessingStatus],
            r.[Remarks],
            r.[IsFinalized],
            r.[FinalizedDate],
            r.[FinalizedBy],
            r.[ReopenedDate],
            r.[ReopenedBy],
            r.[ReopenReason]
        FROM [dbo].[GP_AttendanceRecords] r
        INNER JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
        LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
        LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
        WHERE r.[AttendanceDate] = @AttendanceDate
          AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
          AND (@ShiftID IS NULL OR r.[ShiftID] = @ShiftID)
          AND (@AttendanceStatus IS NULL OR r.[AttendanceStatus] = @AttendanceStatus)
          AND (@IsFinalized IS NULL OR r.[IsFinalized] = @IsFinalized)
          AND (@SearchText IS NULL OR (
                e.[EmployeeNumber] LIKE '%' + @SearchText + '%'
             OR e.[FirstName] LIKE '%' + @SearchText + '%'
             OR e.[LastName] LIKE '%' + @SearchText + '%'
             OR e.[DisplayName] LIKE '%' + @SearchText + '%'
             OR e.[BiometricEmployeeCode] LIKE '%' + @SearchText + '%'
             OR d.[DepartmentName] LIKE '%' + @SearchText + '%'
             OR s.[ShiftName] LIKE '%' + @SearchText + '%'
          ))
    )
    SELECT
        fa.*,
        COUNT(1) OVER () AS [FilteredCount]
    FROM FilteredAttendance fa
    ORDER BY fa.[EmployeeNumber] ASC
    OFFSET @Offset ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure dbo.GetDailyAttendanceList';
GO

-- ============================================================================
-- 9. PROCEDURE: dbo.GetAttendanceRecordById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetAttendanceRecordById]
    @AttendanceRecordID BIGINT
AS
BEGIN
    SET NOCOUNT ON;

    IF @AttendanceRecordID IS NULL OR @AttendanceRecordID <= 0
    BEGIN
        THROW 57015, 'Valid positive AttendanceRecordID is required.', 1;
    END

    -- 1. Main record details
    SELECT TOP 1
        r.[AttendanceRecordID],
        r.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[BiometricEmployeeCode],
        d.[DepartmentID],
        d.[DepartmentName],
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [ScheduledStartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108) AS [ScheduledEndTimeFormatted],
        s.[IsOvernightShift],
        s.[BreakDurationMinutes],
        s.[LateGraceMinutes],
        s.[EarlyDepartureGraceMinutes],
        r.[AttendanceDate],
        r.[FirstCheckIn],
        CONVERT(VARCHAR(8), CAST(r.[FirstCheckIn] AS TIME), 108) AS [FirstCheckInTimeFormatted],
        r.[LastCheckOut],
        CONVERT(VARCHAR(8), CAST(r.[LastCheckOut] AS TIME), 108) AS [LastCheckOutTimeFormatted],
        r.[WorkedMinutes],
        r.[LateMinutes],
        r.[EarlyDepartureMinutes],
        r.[OvertimeMinutes],
        r.[AttendanceStatus],
        r.[LeaveRequestID],
        lr.[RequestNumber] AS [LeaveRequestNumber],
        r.[IsManualEntry],
        r.[ProcessingStatus],
        r.[Remarks],
        r.[IsFinalized],
        r.[FinalizedDate],
        r.[FinalizedBy],
        r.[ReopenedDate],
        r.[ReopenedBy],
        r.[ReopenReason],
        r.[CreatedDate],
        r.[CreatedBy],
        r.[UpdatedDate],
        r.[UpdatedBy]
    FROM [dbo].[GP_AttendanceRecords] r
    INNER JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_LeaveRequests] lr ON r.[LeaveRequestID] = lr.[LeaveRequestID]
    WHERE r.[AttendanceRecordID] = @AttendanceRecordID;

    -- 2. Related punches
    SELECT 
        b.[BiometricLogID],
        b.[BiometricEmployeeCode],
        b.[PunchTime],
        CONVERT(VARCHAR(19), b.[PunchTime], 120) AS [PunchTimeFormatted],
        b.[PunchType],
        b.[DeviceID],
        b.[DeviceName],
        b.[LocationName],
        b.[VerificationMethod],
        b.[SourceRecordID]
    FROM [dbo].[GP_BiometricLogs] b
    INNER JOIN [dbo].[GP_AttendanceRecords] r ON r.[AttendanceRecordID] = @AttendanceRecordID
    INNER JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID] AND b.[BiometricEmployeeCode] = e.[BiometricEmployeeCode]
    WHERE b.[PunchTime] >= DATEADD(HOUR, -2, CAST(r.[AttendanceDate] AS DATETIME2(0)))
      AND b.[PunchTime] <= DATEADD(HOUR, 28, CAST(r.[AttendanceDate] AS DATETIME2(0)))
    ORDER BY b.[PunchTime] ASC;
END
GO
PRINT '  + Created procedure dbo.GetAttendanceRecordById';
GO

-- ============================================================================
-- 10. PROCEDURE: dbo.GetEmployeeAttendanceHistory
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeAttendanceHistory]
    @EmployeeID INT,
    @StartDate  DATE,
    @EndDate    DATE
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 57010, 'Valid EmployeeID is required.', 1;
    END

    IF @StartDate IS NULL OR @EndDate IS NULL
    BEGIN
        THROW 57005, 'StartDate and EndDate are required.', 1;
    END

    SELECT
        r.[AttendanceRecordID],
        r.[EmployeeID],
        r.[AttendanceDate],
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[IsOvernightShift],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [ScheduledStartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108) AS [ScheduledEndTimeFormatted],
        r.[FirstCheckIn],
        CONVERT(VARCHAR(8), CAST(r.[FirstCheckIn] AS TIME), 108) AS [FirstCheckInTimeFormatted],
        r.[LastCheckOut],
        CONVERT(VARCHAR(8), CAST(r.[LastCheckOut] AS TIME), 108) AS [LastCheckOutTimeFormatted],
        r.[WorkedMinutes],
        r.[LateMinutes],
        r.[EarlyDepartureMinutes],
        r.[OvertimeMinutes],
        r.[AttendanceStatus],
        r.[LeaveRequestID],
        r.[IsFinalized],
        r.[Remarks]
    FROM [dbo].[GP_AttendanceRecords] r
    LEFT JOIN [dbo].[GP_WorkShifts] s ON r.[ShiftID] = s.[ShiftID]
    WHERE r.[EmployeeID] = @EmployeeID
      AND r.[AttendanceDate] >= @StartDate
      AND r.[AttendanceDate] <= @EndDate
    ORDER BY r.[AttendanceDate] DESC;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeAttendanceHistory';
GO

-- ============================================================================
-- 11. PROCEDURE: dbo.FinalizeAttendanceRecords
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[FinalizeAttendanceRecords]
    @StartDate    DATE,
    @EndDate      DATE,
    @DepartmentID INT          = NULL,
    @EmployeeID   INT          = NULL,
    @BSPUserID    NVARCHAR(100),
    @IPAddress    VARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @StartDate IS NULL OR @EndDate IS NULL
    BEGIN
        THROW 57005, 'StartDate and EndDate are required.', 1;
    END

    IF @EndDate < @StartDate
    BEGIN
        THROW 57006, 'EndDate cannot be earlier than StartDate.', 1;
    END

    IF @BSPUserID IS NULL OR LTRIM(RTRIM(@BSPUserID)) = ''
        SET @BSPUserID = 'System';

    DECLARE @FinalizedCount INT = 0;

    BEGIN TRANSACTION;
    BEGIN TRY
        UPDATE r
        SET r.[IsFinalized]   = 1,
            r.[FinalizedDate] = GETDATE(),
            r.[FinalizedBy]   = @BSPUserID,
            r.[UpdatedDate]   = GETDATE(),
            r.[UpdatedBy]     = @BSPUserID
        FROM [dbo].[GP_AttendanceRecords] r
        INNER JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
        WHERE r.[AttendanceDate] >= @StartDate
          AND r.[AttendanceDate] <= @EndDate
          AND r.[IsFinalized] = 0
          AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
          AND (@EmployeeID IS NULL OR r.[EmployeeID] = @EmployeeID);

        SET @FinalizedCount = @@ROWCOUNT;

        -- Audit trail
        DECLARE @Narration NVARCHAR(MAX) = N'Finalized ' + CAST(@FinalizedCount AS NVARCHAR(10)) 
            + N' attendance records between ' + CONVERT(VARCHAR(10), @StartDate, 120) 
            + N' and ' + CONVERT(VARCHAR(10), @EndDate, 120) + N'.';

        DECLARE @AuditRangeRecordId NVARCHAR(100) = CONVERT(VARCHAR(10), @StartDate, 120) + N':' + CONVERT(VARCHAR(10), @EndDate, 120);

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName   = 'GP_AttendanceRecords',
            @RecordId    = @AuditRangeRecordId,
            @ActionType  = 'FINALIZE',
            @Module      = 'Attendance',
            @Narration   = @Narration,
            @UserId      = @BSPUserID,
            @IPAddress   = @IPAddress;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT 
        @FinalizedCount AS [FinalizedCount],
        @StartDate      AS [StartDate],
        @EndDate        AS [EndDate],
        'Attendance records finalized successfully.' AS [Message];
END
GO
PRINT '  + Created procedure dbo.FinalizeAttendanceRecords';
GO

-- ============================================================================
-- 12. PROCEDURE: dbo.ReopenAttendanceRecord
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ReopenAttendanceRecord]
    @AttendanceRecordID BIGINT,
    @ReopenReason       NVARCHAR(500),
    @BSPUserID          NVARCHAR(100),
    @IPAddress          VARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @AttendanceRecordID IS NULL OR @AttendanceRecordID <= 0
    BEGIN
        THROW 57015, 'Valid positive AttendanceRecordID is required.', 1;
    END

    SET @ReopenReason = LTRIM(RTRIM(ISNULL(@ReopenReason, '')));
    IF @ReopenReason = ''
    BEGIN
        THROW 57025, 'ReopenReason is required to reopen a finalized attendance record.', 1;
    END

    IF @BSPUserID IS NULL OR LTRIM(RTRIM(@BSPUserID)) = ''
        SET @BSPUserID = 'System';

    -- Verify record exists and is finalized
    DECLARE @IsFinalized BIT = 0;
    SELECT @IsFinalized = [IsFinalized]
    FROM [dbo].[GP_AttendanceRecords]
    WHERE [AttendanceRecordID] = @AttendanceRecordID;

    IF @IsFinalized IS NULL
    BEGIN
        THROW 57026, 'Attendance record not found.', 1;
    END

    IF @IsFinalized = 0
    BEGIN
        THROW 57027, 'Attendance record is already open (not finalized).', 1;
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        UPDATE [dbo].[GP_AttendanceRecords]
        SET [IsFinalized]  = 0,
            [ReopenedDate] = GETDATE(),
            [ReopenedBy]   = @BSPUserID,
            [ReopenReason] = @ReopenReason,
            [UpdatedDate]  = GETDATE(),
            [UpdatedBy]    = @BSPUserID
        WHERE [AttendanceRecordID] = @AttendanceRecordID;

        -- Audit trail
        DECLARE @Narration NVARCHAR(MAX) = N'Reopened attendance record ' + CAST(@AttendanceRecordID AS NVARCHAR(20)) 
            + N'. Reason: ' + @ReopenReason;

        DECLARE @AuditReopenRecordId NVARCHAR(100) = CAST(@AttendanceRecordID AS NVARCHAR(20));

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName   = 'GP_AttendanceRecords',
            @RecordId    = @AuditReopenRecordId,
            @ActionType  = 'REOPEN',
            @Module      = 'Attendance',
            @Narration   = @Narration,
            @UserId      = @BSPUserID,
            @IPAddress   = @IPAddress;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    -- Return updated record
    EXEC [dbo].[GetAttendanceRecordById] @AttendanceRecordID = @AttendanceRecordID;
END
GO
PRINT '  + Created procedure dbo.ReopenAttendanceRecord';
GO

PRINT '==================================================================';
PRINT 'AttendanceProcessing_StoredProcedures.sql deployment complete.';
PRINT '==================================================================';
GO

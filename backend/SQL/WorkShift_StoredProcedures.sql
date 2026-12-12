-- ============================================================================
-- Script Name : WorkShift_StoredProcedures.sql
-- Description : Authoritative Stored Procedures for Work Shift Management
--               Includes Insert/Update, List with filtering, Detail by ID,
--               Status Toggle with Uniqueness Verification, and Active Lookup.
-- Author      : SE-Group-Project Work Shift Management Team
-- Date        : 2026-11-01
-- Engine      : Microsoft SQL Server 2025 Express
-- Database    : GroupProject
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Authoritative Work Shift Stored Procedures...';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.InsertOrUpdateWorkShift
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateWorkShift]
    @Action                     VARCHAR(1),              -- 'I' = Insert, 'U' = Update
    @ShiftID                    INT             = NULL,  -- Required for Update
    @ShiftCode                  NVARCHAR(50),
    @ShiftName                  NVARCHAR(150),
    @Description                NVARCHAR(500)   = NULL,
    @StartTime                  TIME(0),
    @EndTime                    TIME(0),
    @BreakDurationMinutes       INT             = 0,
    @LateGraceMinutes           INT             = 0,
    @EarlyDepartureGraceMinutes INT             = 0,
    @MinimumFullDayMinutes      INT             = NULL,
    @MinimumHalfDayMinutes      INT             = NULL,
    @IsOvernightShift           BIT             = 0,
    @IsMonday                   BIT             = 1,
    @IsTuesday                  BIT             = 1,
    @IsWednesday                BIT             = 1,
    @IsThursday                 BIT             = 1,
    @IsFriday                   BIT             = 1,
    @IsSaturday                 BIT             = 0,
    @IsSunday                   BIT             = 0,
    @IsActive                   BIT             = 1,
    @BSPUserID                  NVARCHAR(100),
    @IPAddress                  VARCHAR(50)     = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- ------------------------------------------------------------------------
    -- 1. Validate Action
    -- ------------------------------------------------------------------------
    SET @Action = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 55001, 'Invalid Action specified. Must be ''I'' (Insert) or ''U'' (Update).', 1;
    END

    -- ------------------------------------------------------------------------
    -- 2. Normalize and Validate Required Inputs
    -- ------------------------------------------------------------------------
    SET @ShiftCode = UPPER(LTRIM(RTRIM(ISNULL(@ShiftCode, ''))));
    SET @ShiftName = LTRIM(RTRIM(ISNULL(@ShiftName, '')));
    SET @Description = NULLIF(LTRIM(RTRIM(@Description)), '');
    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));

    IF @ShiftCode = ''
    BEGIN
        THROW 55002, 'ShiftCode is required and cannot be empty.', 1;
    END

    IF @ShiftName = ''
    BEGIN
        THROW 55003, 'ShiftName is required and cannot be empty.', 1;
    END

    IF @StartTime IS NULL OR @EndTime IS NULL
    BEGIN
        THROW 55004, 'StartTime and EndTime are both required.', 1;
    END

    -- Grace and break durations cannot be negative
    SET @BreakDurationMinutes = ISNULL(@BreakDurationMinutes, 0);
    SET @LateGraceMinutes = ISNULL(@LateGraceMinutes, 0);
    SET @EarlyDepartureGraceMinutes = ISNULL(@EarlyDepartureGraceMinutes, 0);

    IF @BreakDurationMinutes < 0 OR @LateGraceMinutes < 0 OR @EarlyDepartureGraceMinutes < 0
    BEGIN
        THROW 55005, 'Break duration and grace periods cannot be negative values.', 1;
    END

    -- ------------------------------------------------------------------------
    -- 3. Duration & Overnight Calculations
    -- ------------------------------------------------------------------------
    SET @IsOvernightShift = ISNULL(@IsOvernightShift, 0);

    DECLARE @StartMins INT = DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), @StartTime);
    DECLARE @EndMins INT = DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), @EndTime);
    DECLARE @GrossMinutes INT;

    IF @IsOvernightShift = 1
    BEGIN
        IF @EndMins <= @StartMins
            SET @GrossMinutes = (1440 - @StartMins) + @EndMins;
        ELSE
            SET @GrossMinutes = @EndMins - @StartMins;
    END
    ELSE
    BEGIN
        IF @EndMins <= @StartMins
        BEGIN
            THROW 55006, 'End time must be after start time for a regular daytime shift. Enable Overnight Shift if the shift crosses midnight.', 1;
        END
        SET @GrossMinutes = @EndMins - @StartMins;
    END

    IF @GrossMinutes <= 0
    BEGIN
        THROW 55007, 'Gross shift duration must be greater than zero minutes.', 1;
    END

    DECLARE @NetMinutes INT = @GrossMinutes - @BreakDurationMinutes;
    IF @NetMinutes <= 0
    BEGIN
        THROW 55008, 'Break duration cannot be greater than or equal to total shift duration.', 1;
    END

    -- Minimum full-day and half-day default and validation
    IF @MinimumFullDayMinutes IS NULL OR @MinimumFullDayMinutes <= 0
    BEGIN
        SET @MinimumFullDayMinutes = @NetMinutes;
    END
    ELSE IF @MinimumFullDayMinutes > @NetMinutes
    BEGIN
        THROW 55009, 'Minimum full-day work minutes cannot exceed net scheduled shift duration.', 1;
    END

    IF @MinimumHalfDayMinutes IS NULL OR @MinimumHalfDayMinutes <= 0
    BEGIN
        SET @MinimumHalfDayMinutes = CAST(ROUND(@MinimumFullDayMinutes / 2.0, 0) AS INT);
    END
    ELSE IF @MinimumHalfDayMinutes > @MinimumFullDayMinutes
    BEGIN
        THROW 55010, 'Minimum half-day work minutes cannot exceed minimum full-day minutes.', 1;
    END

    -- Working days check: at least 1 working day must be enabled
    SET @IsMonday = ISNULL(@IsMonday, 0);
    SET @IsTuesday = ISNULL(@IsTuesday, 0);
    SET @IsWednesday = ISNULL(@IsWednesday, 0);
    SET @IsThursday = ISNULL(@IsThursday, 0);
    SET @IsFriday = ISNULL(@IsFriday, 0);
    SET @IsSaturday = ISNULL(@IsSaturday, 0);
    SET @IsSunday = ISNULL(@IsSunday, 0);

    IF @IsMonday = 0 AND @IsTuesday = 0 AND @IsWednesday = 0 AND @IsThursday = 0 
       AND @IsFriday = 0 AND @IsSaturday = 0 AND @IsSunday = 0
    BEGIN
        THROW 55011, 'At least one working day (Monday - Sunday) must be selected.', 1;
    END

    IF @BSPUserID = ''
    BEGIN
        THROW 55012, 'User context (BSPUserID) is required.', 1;
    END

    SET @IsActive = ISNULL(@IsActive, 1);

    -- ------------------------------------------------------------------------
    -- 4. Check ShiftCode Uniqueness for Active Shifts
    -- ------------------------------------------------------------------------
    IF @IsActive = 1
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_WorkShifts]
            WHERE [ShiftCode] = @ShiftCode
              AND [IsActive] = 1
              AND (@Action = 'I' OR [ShiftID] <> @ShiftID)
        )
        BEGIN
            DECLARE @ErrCodeMsg NVARCHAR(300) = N'An active work shift with code ''' + @ShiftCode + N''' already exists.';
            THROW 55013, @ErrCodeMsg, 1;
        END
    END

    -- ------------------------------------------------------------------------
    -- 5. Execute Action
    -- ------------------------------------------------------------------------
    DECLARE @AuditNarration NVARCHAR(MAX);
    DECLARE @AuditRecordID NVARCHAR(100);

    IF @Action = 'I'
    BEGIN
        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_WorkShifts] (
                [ShiftCode],
                [ShiftName],
                [Description],
                [StartTime],
                [EndTime],
                [BreakDurationMinutes],
                [LateGraceMinutes],
                [EarlyDepartureGraceMinutes],
                [MinimumFullDayMinutes],
                [MinimumHalfDayMinutes],
                [IsOvernightShift],
                [IsMonday],
                [IsTuesday],
                [IsWednesday],
                [IsThursday],
                [IsFriday],
                [IsSaturday],
                [IsSunday],
                [IsActive],
                [CreatedDate],
                [CreatedBy],
                [UpdatedDate],
                [UpdatedBy]
            )
            VALUES (
                @ShiftCode,
                @ShiftName,
                @Description,
                @StartTime,
                @EndTime,
                @BreakDurationMinutes,
                @LateGraceMinutes,
                @EarlyDepartureGraceMinutes,
                @MinimumFullDayMinutes,
                @MinimumHalfDayMinutes,
                @IsOvernightShift,
                @IsMonday,
                @IsTuesday,
                @IsWednesday,
                @IsThursday,
                @IsFriday,
                @IsSaturday,
                @IsSunday,
                @IsActive,
                GETDATE(),
                @BSPUserID,
                NULL,
                NULL
            );

            SET @ShiftID = SCOPE_IDENTITY();
            SET @AuditRecordID = CAST(@ShiftID AS NVARCHAR(100));

            SET @AuditNarration = N'Created work shift: ''' + @ShiftName + N''' (' + @ShiftCode + N') ' 
                + CONVERT(VARCHAR(5), @StartTime, 108) + N' - ' + CONVERT(VARCHAR(5), @EndTime, 108)
                + CASE WHEN @IsOvernightShift = 1 THEN N' [Overnight]' ELSE N' [Day]' END
                + N', Net Duration: ' + CAST(@NetMinutes AS NVARCHAR(20)) + N' mins';

            IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
            BEGIN
                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName  = N'GP_WorkShifts',
                    @RecordId   = @AuditRecordID,
                    @ActionType = 'INSERT',
                    @Module     = N'Human Resources',
                    @Narration  = @AuditNarration,
                    @UserId     = @BSPUserID,
                    @IPAddress  = @IPAddress;
            END

            COMMIT TRANSACTION;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0
                ROLLBACK TRANSACTION;
            THROW;
        END CATCH;

        SELECT 
            @ShiftID                    AS [ShiftID],
            @ShiftCode                  AS [ShiftCode],
            @ShiftName                  AS [ShiftName],
            @Description                AS [Description],
            @StartTime                  AS [StartTime],
            @EndTime                    AS [EndTime],
            @BreakDurationMinutes       AS [BreakDurationMinutes],
            @LateGraceMinutes           AS [LateGraceMinutes],
            @EarlyDepartureGraceMinutes AS [EarlyDepartureGraceMinutes],
            @MinimumFullDayMinutes      AS [MinimumFullDayMinutes],
            @MinimumHalfDayMinutes      AS [MinimumHalfDayMinutes],
            @IsOvernightShift           AS [IsOvernightShift],
            @IsMonday                   AS [IsMonday],
            @IsTuesday                  AS [IsTuesday],
            @IsWednesday                AS [IsWednesday],
            @IsThursday                 AS [IsThursday],
            @IsFriday                   AS [IsFriday],
            @IsSaturday                 AS [IsSaturday],
            @IsSunday                   AS [IsSunday],
            @IsActive                   AS [IsActive],
            N'Work shift created successfully.' AS [Message];
        RETURN;
    END
    ELSE IF @Action = 'U'
    BEGIN
        IF @ShiftID IS NULL OR @ShiftID <= 0
        BEGIN
            THROW 55014, 'ShiftID is required for Update action.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_WorkShifts] WHERE [ShiftID] = @ShiftID)
        BEGIN
            THROW 55015, 'Work shift record not found.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_WorkShifts]
            SET [ShiftCode]                  = @ShiftCode,
                [ShiftName]                  = @ShiftName,
                [Description]                = @Description,
                [StartTime]                  = @StartTime,
                [EndTime]                    = @EndTime,
                [BreakDurationMinutes]       = @BreakDurationMinutes,
                [LateGraceMinutes]           = @LateGraceMinutes,
                [EarlyDepartureGraceMinutes] = @EarlyDepartureGraceMinutes,
                [MinimumFullDayMinutes]      = @MinimumFullDayMinutes,
                [MinimumHalfDayMinutes]      = @MinimumHalfDayMinutes,
                [IsOvernightShift]           = @IsOvernightShift,
                [IsMonday]                   = @IsMonday,
                [IsTuesday]                  = @IsTuesday,
                [IsWednesday]                = @IsWednesday,
                [IsThursday]                 = @IsThursday,
                [IsFriday]                   = @IsFriday,
                [IsSaturday]                 = @IsSaturday,
                [IsSunday]                   = @IsSunday,
                [IsActive]                   = @IsActive,
                [UpdatedDate]                = GETDATE(),
                [UpdatedBy]                  = @BSPUserID
            WHERE [ShiftID] = @ShiftID;

            SET @AuditRecordID = CAST(@ShiftID AS NVARCHAR(100));

            SET @AuditNarration = N'Updated work shift ID ' + @AuditRecordID + N': ''' + @ShiftName + N''' (' + @ShiftCode + N') ' 
                + CONVERT(VARCHAR(5), @StartTime, 108) + N' - ' + CONVERT(VARCHAR(5), @EndTime, 108)
                + CASE WHEN @IsOvernightShift = 1 THEN N' [Overnight]' ELSE N' [Day]' END
                + N', Net Duration: ' + CAST(@NetMinutes AS NVARCHAR(20)) + N' mins';

            IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
            BEGIN
                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName  = N'GP_WorkShifts',
                    @RecordId   = @AuditRecordID,
                    @ActionType = 'UPDATE',
                    @Module     = N'Human Resources',
                    @Narration  = @AuditNarration,
                    @UserId     = @BSPUserID,
                    @IPAddress  = @IPAddress;
            END

            COMMIT TRANSACTION;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0
                ROLLBACK TRANSACTION;
            THROW;
        END CATCH;

        SELECT 
            @ShiftID                    AS [ShiftID],
            @ShiftCode                  AS [ShiftCode],
            @ShiftName                  AS [ShiftName],
            @Description                AS [Description],
            @StartTime                  AS [StartTime],
            @EndTime                    AS [EndTime],
            @BreakDurationMinutes       AS [BreakDurationMinutes],
            @LateGraceMinutes           AS [LateGraceMinutes],
            @EarlyDepartureGraceMinutes AS [EarlyDepartureGraceMinutes],
            @MinimumFullDayMinutes      AS [MinimumFullDayMinutes],
            @MinimumHalfDayMinutes      AS [MinimumHalfDayMinutes],
            @IsOvernightShift           AS [IsOvernightShift],
            @IsMonday                   AS [IsMonday],
            @IsTuesday                  AS [IsTuesday],
            @IsWednesday                AS [IsWednesday],
            @IsThursday                 AS [IsThursday],
            @IsFriday                   AS [IsFriday],
            @IsSaturday                 AS [IsSaturday],
            @IsSunday                   AS [IsSunday],
            @IsActive                   AS [IsActive],
            N'Work shift updated successfully.' AS [Message];
        RETURN;
    END
END
GO
PRINT '  + Created procedure: dbo.InsertOrUpdateWorkShift';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetWorkShiftList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetWorkShiftList]
    @SearchText         NVARCHAR(100) = NULL,
    @IsActive           BIT           = NULL,
    @IsOvernightShift   BIT           = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT 
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[Description],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108)   AS [EndTimeFormatted],
        s.[BreakDurationMinutes],
        s.[LateGraceMinutes],
        s.[EarlyDepartureGraceMinutes],
        s.[MinimumFullDayMinutes],
        s.[MinimumHalfDayMinutes],
        s.[IsOvernightShift],
        s.[IsMonday],
        s.[IsTuesday],
        s.[IsWednesday],
        s.[IsThursday],
        s.[IsFriday],
        s.[IsSaturday],
        s.[IsSunday],
        -- Gross and net calculations
        CASE 
            WHEN s.[IsOvernightShift] = 1 AND DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime]) <= DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])
            THEN (1440 - DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])) + DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime])
            ELSE DATEDIFF(MINUTE, s.[StartTime], s.[EndTime])
        END AS [GrossMinutes],
        CASE 
            WHEN s.[IsOvernightShift] = 1 AND DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime]) <= DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])
            THEN ((1440 - DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])) + DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime])) - s.[BreakDurationMinutes]
            ELSE DATEDIFF(MINUTE, s.[StartTime], s.[EndTime]) - s.[BreakDurationMinutes]
        END AS [NetWorkMinutes],
        -- Working Days Summary string
        STUFF(
            (CASE WHEN s.[IsMonday] = 1    THEN ', Mon' ELSE '' END) +
            (CASE WHEN s.[IsTuesday] = 1   THEN ', Tue' ELSE '' END) +
            (CASE WHEN s.[IsWednesday] = 1 THEN ', Wed' ELSE '' END) +
            (CASE WHEN s.[IsThursday] = 1  THEN ', Thu' ELSE '' END) +
            (CASE WHEN s.[IsFriday] = 1    THEN ', Fri' ELSE '' END) +
            (CASE WHEN s.[IsSaturday] = 1  THEN ', Sat' ELSE '' END) +
            (CASE WHEN s.[IsSunday] = 1    THEN ', Sun' ELSE '' END),
            1, 2, ''
        ) AS [WorkingDaysSummary],
        (CAST(s.[IsMonday] AS INT) + CAST(s.[IsTuesday] AS INT) + CAST(s.[IsWednesday] AS INT) + 
         CAST(s.[IsThursday] AS INT) + CAST(s.[IsFriday] AS INT) + CAST(s.[IsSaturday] AS INT) + CAST(s.[IsSunday] AS INT)) AS [WorkingDaysCount],
        s.[IsActive],
        s.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN s.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE s.[CreatedBy] END, 'System') AS [CreatedBy],
        s.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN s.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE s.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_WorkShifts] s
    LEFT JOIN [dbo].[GP_Users] cu
        ON s.[CreatedBy] = cu.[LoginID] OR s.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON s.[UpdatedBy] = uu.[LoginID] OR s.[UpdatedBy] = uu.[UserName]
    WHERE (@SearchText IS NULL 
           OR s.[ShiftCode] LIKE N'%' + @SearchText + N'%'
           OR s.[ShiftName] LIKE N'%' + @SearchText + N'%'
           OR s.[Description] LIKE N'%' + @SearchText + N'%')
      AND (@IsActive IS NULL OR s.[IsActive] = @IsActive)
      AND (@IsOvernightShift IS NULL OR s.[IsOvernightShift] = @IsOvernightShift)
    ORDER BY 
        s.[IsActive] DESC,
        s.[ShiftCode] ASC;
END
GO
PRINT '  + Created procedure: dbo.GetWorkShiftList';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetWorkShiftById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetWorkShiftById]
    @ShiftID INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @ShiftID IS NULL OR @ShiftID <= 0
    BEGIN
        THROW 55020, 'Invalid ShiftID specified.', 1;
    END

    SELECT 
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[Description],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108)   AS [EndTimeFormatted],
        s.[BreakDurationMinutes],
        s.[LateGraceMinutes],
        s.[EarlyDepartureGraceMinutes],
        s.[MinimumFullDayMinutes],
        s.[MinimumHalfDayMinutes],
        s.[IsOvernightShift],
        s.[IsMonday],
        s.[IsTuesday],
        s.[IsWednesday],
        s.[IsThursday],
        s.[IsFriday],
        s.[IsSaturday],
        s.[IsSunday],
        -- Gross and net calculations
        CASE 
            WHEN s.[IsOvernightShift] = 1 AND DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime]) <= DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])
            THEN (1440 - DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])) + DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime])
            ELSE DATEDIFF(MINUTE, s.[StartTime], s.[EndTime])
        END AS [GrossMinutes],
        CASE 
            WHEN s.[IsOvernightShift] = 1 AND DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime]) <= DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])
            THEN ((1440 - DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[StartTime])) + DATEDIFF(MINUTE, CAST('00:00:00' AS TIME(0)), s.[EndTime])) - s.[BreakDurationMinutes]
            ELSE DATEDIFF(MINUTE, s.[StartTime], s.[EndTime]) - s.[BreakDurationMinutes]
        END AS [NetWorkMinutes],
        STUFF(
            (CASE WHEN s.[IsMonday] = 1    THEN ', Mon' ELSE '' END) +
            (CASE WHEN s.[IsTuesday] = 1   THEN ', Tue' ELSE '' END) +
            (CASE WHEN s.[IsWednesday] = 1 THEN ', Wed' ELSE '' END) +
            (CASE WHEN s.[IsThursday] = 1  THEN ', Thu' ELSE '' END) +
            (CASE WHEN s.[IsFriday] = 1    THEN ', Fri' ELSE '' END) +
            (CASE WHEN s.[IsSaturday] = 1  THEN ', Sat' ELSE '' END) +
            (CASE WHEN s.[IsSunday] = 1    THEN ', Sun' ELSE '' END),
            1, 2, ''
        ) AS [WorkingDaysSummary],
        (CAST(s.[IsMonday] AS INT) + CAST(s.[IsTuesday] AS INT) + CAST(s.[IsWednesday] AS INT) + 
         CAST(s.[IsThursday] AS INT) + CAST(s.[IsFriday] AS INT) + CAST(s.[IsSaturday] AS INT) + CAST(s.[IsSunday] AS INT)) AS [WorkingDaysCount],
        s.[IsActive],
        s.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN s.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE s.[CreatedBy] END, 'System') AS [CreatedBy],
        s.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN s.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE s.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_WorkShifts] s
    LEFT JOIN [dbo].[GP_Users] cu
        ON s.[CreatedBy] = cu.[LoginID] OR s.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON s.[UpdatedBy] = uu.[LoginID] OR s.[UpdatedBy] = uu.[UserName]
    WHERE s.[ShiftID] = @ShiftID;
END
GO
PRINT '  + Created procedure: dbo.GetWorkShiftById';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.UpdateWorkShiftStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateWorkShiftStatus]
    @ShiftID    INT,
    @IsActive   BIT,
    @BSPUserID  NVARCHAR(100),
    @IPAddress  VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @ShiftID IS NULL OR @ShiftID <= 0
    BEGIN
        THROW 55030, 'Invalid ShiftID specified.', 1;
    END

    IF @IsActive IS NULL
    BEGIN
        THROW 55031, 'IsActive status flag is required.', 1;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));
    IF @BSPUserID = ''
    BEGIN
        THROW 55032, 'User context (BSPUserID) is required.', 1;
    END

    -- Retrieve current record info
    DECLARE @CurrentCode NVARCHAR(50);
    DECLARE @CurrentName NVARCHAR(150);
    DECLARE @CurrentStatus BIT;

    SELECT 
        @CurrentCode   = [ShiftCode],
        @CurrentName   = [ShiftName],
        @CurrentStatus = [IsActive]
    FROM [dbo].[GP_WorkShifts]
    WHERE [ShiftID] = @ShiftID;

    IF @CurrentCode IS NULL
    BEGIN
        THROW 55033, 'Work shift record not found.', 1;
    END

    -- If activating, ensure no duplicate active shift code exists
    IF @IsActive = 1 AND @CurrentStatus = 0
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_WorkShifts]
            WHERE [ShiftCode] = @CurrentCode
              AND [IsActive] = 1
              AND [ShiftID] <> @ShiftID
        )
        BEGIN
            DECLARE @ConflictMsg NVARCHAR(300) = N'Cannot activate work shift: an active shift with code ''' + @CurrentCode + N''' already exists.';
            THROW 55034, @ConflictMsg, 1;
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_WorkShifts]
        SET [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [ShiftID] = @ShiftID;

        DECLARE @StatusText NVARCHAR(20) = CASE WHEN @IsActive = 1 THEN N'ACTIVATED' ELSE N'DEACTIVATED' END;
        DECLARE @Narration NVARCHAR(MAX) = N'Work shift ' + @StatusText + N': ''' + @CurrentName + N''' (' + @CurrentCode + N') [ShiftID: ' + CAST(@ShiftID AS NVARCHAR(20)) + N']';

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_WorkShifts',
                @RecordId   = @ShiftID,
                @ActionType = 'UPDATE',
                @Module     = N'Human Resources',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;

    SELECT 
        @ShiftID      AS [ShiftID],
        @CurrentCode  AS [ShiftCode],
        @CurrentName  AS [ShiftName],
        @IsActive     AS [IsActive],
        CASE WHEN @IsActive = 1 THEN N'Work shift activated successfully.' ELSE N'Work shift deactivated successfully.' END AS [Message];
END
GO
PRINT '  + Created procedure: dbo.UpdateWorkShiftStatus';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.GetActiveWorkShiftLookup
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveWorkShiftLookup]
    @SearchText NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT 
        s.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108)   AS [EndTimeFormatted],
        s.[IsOvernightShift],
        s.[BreakDurationMinutes],
        s.[MinimumFullDayMinutes],
        s.[MinimumHalfDayMinutes],
        STUFF(
            (CASE WHEN s.[IsMonday] = 1    THEN ', Mon' ELSE '' END) +
            (CASE WHEN s.[IsTuesday] = 1   THEN ', Tue' ELSE '' END) +
            (CASE WHEN s.[IsWednesday] = 1 THEN ', Wed' ELSE '' END) +
            (CASE WHEN s.[IsThursday] = 1  THEN ', Thu' ELSE '' END) +
            (CASE WHEN s.[IsFriday] = 1    THEN ', Fri' ELSE '' END) +
            (CASE WHEN s.[IsSaturday] = 1  THEN ', Sat' ELSE '' END) +
            (CASE WHEN s.[IsSunday] = 1    THEN ', Sun' ELSE '' END),
            1, 2, ''
        ) AS [WorkingDaysSummary],
        s.[IsActive]
    FROM [dbo].[GP_WorkShifts] s
    WHERE s.[IsActive] = 1
      AND (@SearchText IS NULL 
           OR s.[ShiftCode] LIKE N'%' + @SearchText + N'%'
           OR s.[ShiftName] LIKE N'%' + @SearchText + N'%')
    ORDER BY 
        s.[ShiftName] ASC;
END
GO
PRINT '  + Created procedure: dbo.GetActiveWorkShiftLookup';
GO

PRINT '>>> WorkShift_StoredProcedures.sql completed successfully.';
GO

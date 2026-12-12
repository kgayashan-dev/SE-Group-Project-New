-- ============================================================================
-- Script Name: EmployeeShiftAssignment_StoredProcedures.sql
-- Description: Authoritative stored procedures for Employee Shift Assignment module.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Human Resources / Attendance Management (AccessID: 6003)
-- Procedures :
--   1. dbo.InsertOrUpdateEmployeeShiftAssignment
--   2. dbo.GetEmployeeShiftAssignmentList
--   3. dbo.GetEmployeeShiftAssignmentById
--   4. dbo.EndEmployeeShiftAssignment
--   5. dbo.UpdateEmployeeShiftAssignmentStatus
--   6. dbo.BulkAssignEmployeeShifts
--   7. dbo.GetEmployeeEffectiveShift
--   8. dbo.GetActiveEmployeeLookupForShiftAssignment
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying EmployeeShiftAssignment_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.InsertOrUpdateEmployeeShiftAssignment
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateEmployeeShiftAssignment]
    @Action          CHAR(1),                    -- 'I' (Insert) or 'U' (Update)
    @AssignmentID    INT              = NULL,    -- Required for 'U'
    @EmployeeID      INT,
    @ShiftID         INT,
    @EffectiveFrom   DATE,
    @EffectiveTo     DATE             = NULL,
    @AssignmentType  NVARCHAR(50)     = 'REGULAR',
    @Remarks         NVARCHAR(500)    = NULL,
    @IsActive        BIT              = 1,
    @BSPUserID       NVARCHAR(100),
    @IPAddress       VARCHAR(50)      = NULL,
    @AutoEndPrevious BIT              = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Normalize inputs
    SET @Action = UPPER(LTRIM(RTRIM(@Action)));
    SET @AssignmentType = ISNULL(NULLIF(LTRIM(RTRIM(@AssignmentType)), ''), 'REGULAR');
    SET @Remarks = NULLIF(LTRIM(RTRIM(@Remarks)), '');
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');
    SET @AutoEndPrevious = ISNULL(@AutoEndPrevious, 0);

    -- 1. Validate Action
    IF @Action IS NULL OR (@Action <> 'I' AND @Action <> 'U')
    BEGIN
        THROW 56001, 'Invalid Action specified. Must be ''I'' (Insert) or ''U'' (Update).', 1;
    END

    -- 2. Validate User Context
    IF @BSPUserID IS NULL
    BEGIN
        THROW 56011, 'User context (BSPUserID) is required.', 1;
    END

    -- 3. Validate Employee
    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 56002, 'Valid EmployeeID is required.', 1;
    END

    IF NOT EXISTS (
        SELECT 1 FROM [dbo].[GP_Employees] 
        WHERE [EmployeeID] = @EmployeeID 
          AND (COL_LENGTH('dbo.GP_Employees', 'EmploymentStatus') IS NULL OR [EmploymentStatus] = 'Active')
          AND (COL_LENGTH('dbo.GP_Employees', 'IsActive') IS NULL OR [IsActive] = 1)
    )
    BEGIN
        THROW 56003, 'Specified employee does not exist or is not active.', 1;
    END

    -- 4. Validate Shift
    IF @ShiftID IS NULL OR @ShiftID <= 0
    BEGIN
        THROW 56004, 'Valid ShiftID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_WorkShifts] WHERE [ShiftID] = @ShiftID AND [IsActive] = 1)
    BEGIN
        THROW 56005, 'Specified work shift does not exist or is inactive.', 1;
    END

    -- 5. Validate Dates
    IF @EffectiveFrom IS NULL
    BEGIN
        THROW 56006, 'EffectiveFrom date is required.', 1;
    END

    IF @EffectiveTo IS NOT NULL AND @EffectiveTo < @EffectiveFrom
    BEGIN
        THROW 56007, 'EffectiveTo date cannot be earlier than EffectiveFrom date.', 1;
    END

    -- 6. Validate Update parameters
    IF @Action = 'U'
    BEGIN
        IF @AssignmentID IS NULL OR @AssignmentID <= 0
        BEGIN
            THROW 56008, 'Valid positive AssignmentID is required for Update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeShiftAssignments] WHERE [AssignmentID] = @AssignmentID)
        BEGIN
            THROW 56009, 'Employee shift assignment record not found.', 1;
        END
    END

    -- Pre-transaction validation complete. NO DATA MUTATION HAS OCCURRED YET.
    -- Begin single transaction for AutoEndPrevious updates, overlap checks, insert/update, and audit trail.
    BEGIN TRANSACTION;
    BEGIN TRY
        -- Table variable to capture previous active overlapping assignments to auto-end/deactivate
        DECLARE @OverlappingPrevious TABLE (
            [AssignmentID]   INT,
            [ShiftID]        INT,
            [EffectiveFrom]  DATE,
            [EffectiveTo]    DATE,
            [ActionType]     VARCHAR(20), -- 'SHORTEN' or 'DEACTIVATE'
            [NewEffectiveTo] DATE
        );

        -- If AutoEndPrevious is requested on Insert (or Update) and assignment is to be active:
        IF @IsActive = 1 AND @AutoEndPrevious = 1
        BEGIN
            INSERT INTO @OverlappingPrevious ([AssignmentID], [ShiftID], [EffectiveFrom], [EffectiveTo], [ActionType], [NewEffectiveTo])
            SELECT
                [AssignmentID],
                [ShiftID],
                [EffectiveFrom],
                [EffectiveTo],
                CASE
                    WHEN [EffectiveFrom] < @EffectiveFrom AND DATEADD(DAY, -1, @EffectiveFrom) >= [EffectiveFrom] THEN 'SHORTEN'
                    ELSE 'DEACTIVATE'
                END,
                CASE
                    WHEN [EffectiveFrom] < @EffectiveFrom AND DATEADD(DAY, -1, @EffectiveFrom) >= [EffectiveFrom] THEN DATEADD(DAY, -1, @EffectiveFrom)
                    ELSE NULL
                END
            FROM [dbo].[GP_EmployeeShiftAssignments]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
              AND (@Action = 'I' OR [AssignmentID] <> @AssignmentID)
              AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @EffectiveFrom)
              AND (@EffectiveTo IS NULL OR [EffectiveFrom] <= @EffectiveTo);

            -- Apply SHORTEN: set EffectiveTo to the day before @EffectiveFrom
            UPDATE esa
            SET esa.[EffectiveTo] = op.[NewEffectiveTo],
                esa.[EndedDate]   = GETDATE(),
                esa.[EndedBy]     = @BSPUserID,
                esa.[UpdatedDate] = GETDATE(),
                esa.[UpdatedBy]   = @BSPUserID,
                esa.[Remarks]     = ISNULL(esa.[Remarks] + ' ', '') + '[Ended automatically for new shift assignment from ' + CONVERT(VARCHAR(10), @EffectiveFrom, 120) + ']'
            FROM [dbo].[GP_EmployeeShiftAssignments] esa
            INNER JOIN @OverlappingPrevious op ON esa.[AssignmentID] = op.[AssignmentID]
            WHERE op.[ActionType] = 'SHORTEN';

            -- Apply DEACTIVATE: deactivate assignments starting on or after @EffectiveFrom that overlap
            UPDATE esa
            SET esa.[IsActive]    = 0,
                esa.[UpdatedDate] = GETDATE(),
                esa.[UpdatedBy]   = @BSPUserID,
                esa.[Remarks]     = ISNULL(esa.[Remarks] + ' ', '') + '[Superseded by new shift assignment from ' + CONVERT(VARCHAR(10), @EffectiveFrom, 120) + ']'
            FROM [dbo].[GP_EmployeeShiftAssignments] esa
            INNER JOIN @OverlappingPrevious op ON esa.[AssignmentID] = op.[AssignmentID]
            WHERE op.[ActionType] = 'DEACTIVATE';

            -- Insert audit trail records for each automatically ended/deactivated previous assignment
            IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
            BEGIN
                DECLARE @PrevID INT, @PrevShiftID INT, @PrevFrom DATE, @PrevTo DATE, @PrevAction VARCHAR(20), @PrevNewTo DATE;
                DECLARE cur_prev CURSOR LOCAL FAST_FORWARD FOR
                    SELECT [AssignmentID], [ShiftID], [EffectiveFrom], [EffectiveTo], [ActionType], [NewEffectiveTo]
                    FROM @OverlappingPrevious;

                OPEN cur_prev;
                FETCH NEXT FROM cur_prev INTO @PrevID, @PrevShiftID, @PrevFrom, @PrevTo, @PrevAction, @PrevNewTo;

                WHILE @@FETCH_STATUS = 0
                BEGIN
                    DECLARE @PrevNarration NVARCHAR(500);
                    IF @PrevAction = 'SHORTEN'
                    BEGIN
                        SET @PrevNarration = 'Auto-ended shift assignment ID ' + CAST(@PrevID AS NVARCHAR(20)) +
                                             ' (ShiftID ' + CAST(@PrevShiftID AS NVARCHAR(20)) +
                                             ') for EmployeeID ' + CAST(@EmployeeID AS NVARCHAR(20)) +
                                             '. Shortened EffectiveTo from ' + ISNULL(CONVERT(VARCHAR(10), @PrevTo, 120), 'Ongoing') +
                                             ' to ' + CONVERT(VARCHAR(10), @PrevNewTo, 120) +
                                             ' due to new shift assignment (From ' + CONVERT(VARCHAR(10), @EffectiveFrom, 120) + ').';
                    END
                    ELSE
                    BEGIN
                        SET @PrevNarration = 'Auto-deactivated/superseded shift assignment ID ' + CAST(@PrevID AS NVARCHAR(20)) +
                                             ' (ShiftID ' + CAST(@PrevShiftID AS NVARCHAR(20)) +
                                             ') for EmployeeID ' + CAST(@EmployeeID AS NVARCHAR(20)) +
                                             ' (From: ' + CONVERT(VARCHAR(10), @PrevFrom, 120) +
                                             CASE WHEN @PrevTo IS NOT NULL THEN ' To: ' + CONVERT(VARCHAR(10), @PrevTo, 120) ELSE ' Ongoing' END +
                                             ') due to new shift assignment (From ' + CONVERT(VARCHAR(10), @EffectiveFrom, 120) + ').';
                    END

                    DECLARE @PrevRecordID NVARCHAR(100) = CAST(@PrevID AS NVARCHAR(100));
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_EmployeeShiftAssignments',
                        @RecordId   = @PrevRecordID,
                        @ActionType = 'UPDATE',
                        @Module     = N'Human Resources',
                        @Narration  = @PrevNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;

                    FETCH NEXT FROM cur_prev INTO @PrevID, @PrevShiftID, @PrevFrom, @PrevTo, @PrevAction, @PrevNewTo;
                END

                CLOSE cur_prev;
                DEALLOCATE cur_prev;
            END
        END

        -- 7. Overlap Conflict Check
        -- Two active assignments for the same employee must not overlap.
        -- Overlap condition: (ExistingTo IS NULL OR ExistingTo >= @EffectiveFrom)
        --               AND (@EffectiveTo IS NULL OR ExistingFrom <= @EffectiveTo)
        IF @IsActive = 1
        BEGIN
            IF EXISTS (
                SELECT 1
                FROM [dbo].[GP_EmployeeShiftAssignments]
                WHERE [EmployeeID] = @EmployeeID
                  AND [IsActive] = 1
                  AND (@Action = 'I' OR [AssignmentID] <> @AssignmentID)
                  AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @EffectiveFrom)
                  AND (@EffectiveTo IS NULL OR [EffectiveFrom] <= @EffectiveTo)
            )
            BEGIN
                THROW 56010, 'An active shift assignment already exists for this employee within the specified date range.', 1;
            END
        END

        DECLARE @ResultID INT;
        DECLARE @AuditAction NVARCHAR(100);
        DECLARE @AuditNarration NVARCHAR(500);

        IF @Action = 'I'
        BEGIN
            INSERT INTO [dbo].[GP_EmployeeShiftAssignments] (
                [EmployeeID],
                [ShiftID],
                [EffectiveFrom],
                [EffectiveTo],
                [AssignmentType],
                [Remarks],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @EmployeeID,
                @ShiftID,
                @EffectiveFrom,
                @EffectiveTo,
                @AssignmentType,
                @Remarks,
                @IsActive,
                GETDATE(),
                @BSPUserID
            );

            SET @ResultID = SCOPE_IDENTITY();
            SET @AuditAction = 'INSERT';
            SET @AuditNarration = 'Created shift assignment ID ' + CAST(@ResultID AS NVARCHAR(20)) +
                                  ' for EmployeeID ' + CAST(@EmployeeID AS NVARCHAR(20)) +
                                  ', ShiftID ' + CAST(@ShiftID AS NVARCHAR(20)) +
                                  ' (From: ' + CONVERT(VARCHAR(10), @EffectiveFrom, 120) +
                                  CASE WHEN @EffectiveTo IS NOT NULL THEN ' To: ' + CONVERT(VARCHAR(10), @EffectiveTo, 120) ELSE ' Ongoing' END + ').';
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_EmployeeShiftAssignments]
            SET [EmployeeID]     = @EmployeeID,
                [ShiftID]        = @ShiftID,
                [EffectiveFrom]  = @EffectiveFrom,
                [EffectiveTo]    = @EffectiveTo,
                [AssignmentType] = @AssignmentType,
                [Remarks]        = @Remarks,
                [IsActive]       = @IsActive,
                [UpdatedDate]    = GETDATE(),
                [UpdatedBy]      = @BSPUserID
            WHERE [AssignmentID] = @AssignmentID;

            SET @ResultID = @AssignmentID;
            SET @AuditAction = 'UPDATE';
            SET @AuditNarration = 'Updated shift assignment ID ' + CAST(@ResultID AS NVARCHAR(20)) +
                                  ' for EmployeeID ' + CAST(@EmployeeID AS NVARCHAR(20)) +
                                  ', ShiftID ' + CAST(@ShiftID AS NVARCHAR(20)) +
                                  ' (From: ' + CONVERT(VARCHAR(10), @EffectiveFrom, 120) +
                                  CASE WHEN @EffectiveTo IS NOT NULL THEN ' To: ' + CONVERT(VARCHAR(10), @EffectiveTo, 120) ELSE ' Ongoing' END + ').';
        END

        -- Audit Trail
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @AuditRecordID NVARCHAR(100) = CAST(@ResultID AS NVARCHAR(100));
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeShiftAssignments',
                @RecordId   = @AuditRecordID,
                @ActionType = @AuditAction,
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        -- Return full populated record
        EXEC [dbo].[GetEmployeeShiftAssignmentById] @AssignmentID = @ResultID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.InsertOrUpdateEmployeeShiftAssignment';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetEmployeeShiftAssignmentList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeShiftAssignmentList]
    @SearchText       NVARCHAR(100) = NULL,
    @DepartmentID     INT           = NULL,
    @EmployeeID       INT           = NULL,
    @ShiftID          INT           = NULL,
    @StatusFilter     VARCHAR(20)   = 'ALL', -- 'ALL', 'CURRENT', 'FUTURE', 'ENDED', 'INACTIVE'
    @EffectiveDate    DATE          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');
    SET @StatusFilter = ISNULL(NULLIF(UPPER(LTRIM(RTRIM(@StatusFilter))), ''), 'ALL');
    DECLARE @Today DATE = CAST(GETDATE() AS DATE);

    SELECT
        a.[AssignmentID],
        a.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[DepartmentID],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        a.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108) AS [EndTimeFormatted],
        s.[IsOvernightShift],
        s.[BreakDurationMinutes],
        s.[LateGraceMinutes],
        s.[EarlyDepartureGraceMinutes],
        s.[IsMonday],
        s.[IsTuesday],
        s.[IsWednesday],
        s.[IsThursday],
        s.[IsFriday],
        s.[IsSaturday],
        s.[IsSunday],
        a.[EffectiveFrom],
        a.[EffectiveTo],
        a.[AssignmentType],
        a.[Remarks],
        a.[IsActive],
        CASE 
            WHEN a.[IsActive] = 0 THEN 'INACTIVE'
            WHEN a.[EffectiveFrom] > @Today THEN 'FUTURE'
            WHEN a.[EffectiveTo] IS NOT NULL AND a.[EffectiveTo] < @Today THEN 'ENDED'
            ELSE 'CURRENT'
        END AS [DisplayStatus],
        a.[CreatedDate],
        a.[CreatedBy],
        a.[UpdatedDate],
        a.[UpdatedBy],
        a.[EndedDate],
        a.[EndedBy]
    FROM [dbo].[GP_EmployeeShiftAssignments] a
    INNER JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE 
        (@EmployeeID IS NULL OR a.[EmployeeID] = @EmployeeID)
        AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
        AND (@ShiftID IS NULL OR a.[ShiftID] = @ShiftID)
        AND (
            @EffectiveDate IS NULL 
            OR (
                a.[IsActive] = 1 
                AND a.[EffectiveFrom] <= @EffectiveDate 
                AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @EffectiveDate)
            )
        )
        AND (
            @SearchText IS NULL
            OR e.[EmployeeNumber] LIKE '%' + @SearchText + '%'
            OR e.[FirstName] LIKE '%' + @SearchText + '%'
            OR e.[LastName] LIKE '%' + @SearchText + '%'
            OR e.[DisplayName] LIKE '%' + @SearchText + '%'
            OR s.[ShiftCode] LIKE '%' + @SearchText + '%'
            OR s.[ShiftName] LIKE '%' + @SearchText + '%'
        )
        AND (
            @StatusFilter = 'ALL'
            OR (@StatusFilter = 'INACTIVE' AND a.[IsActive] = 0)
            OR (@StatusFilter = 'CURRENT'  AND a.[IsActive] = 1 AND a.[EffectiveFrom] <= @Today AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @Today))
            OR (@StatusFilter = 'FUTURE'   AND a.[IsActive] = 1 AND a.[EffectiveFrom] > @Today)
            OR (@StatusFilter = 'ENDED'    AND a.[IsActive] = 1 AND a.[EffectiveTo] IS NOT NULL AND a.[EffectiveTo] < @Today)
        )
    ORDER BY 
        CASE 
            WHEN a.[IsActive] = 1 AND a.[EffectiveFrom] <= @Today AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @Today) THEN 1
            WHEN a.[IsActive] = 1 AND a.[EffectiveFrom] > @Today THEN 2
            WHEN a.[IsActive] = 1 THEN 3
            ELSE 4
        END,
        a.[EffectiveFrom] DESC,
        a.[AssignmentID] DESC;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeShiftAssignmentList';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetEmployeeShiftAssignmentById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeShiftAssignmentById]
    @AssignmentID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @AssignmentID IS NULL OR @AssignmentID <= 0
    BEGIN
        THROW 56008, 'Valid positive AssignmentID is required.', 1;
    END

    DECLARE @Today DATE = CAST(GETDATE() AS DATE);

    SELECT TOP 1
        a.[AssignmentID],
        a.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[DepartmentID],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        a.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[Description] AS [ShiftDescription],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108) AS [EndTimeFormatted],
        s.[IsOvernightShift],
        s.[BreakDurationMinutes],
        s.[LateGraceMinutes],
        s.[EarlyDepartureGraceMinutes],
        s.[MinimumFullDayMinutes],
        s.[MinimumHalfDayMinutes],
        s.[IsMonday],
        s.[IsTuesday],
        s.[IsWednesday],
        s.[IsThursday],
        s.[IsFriday],
        s.[IsSaturday],
        s.[IsSunday],
        a.[EffectiveFrom],
        a.[EffectiveTo],
        a.[AssignmentType],
        a.[Remarks],
        a.[IsActive],
        CASE 
            WHEN a.[IsActive] = 0 THEN 'INACTIVE'
            WHEN a.[EffectiveFrom] > @Today THEN 'FUTURE'
            WHEN a.[EffectiveTo] IS NOT NULL AND a.[EffectiveTo] < @Today THEN 'ENDED'
            ELSE 'CURRENT'
        END AS [DisplayStatus],
        a.[CreatedDate],
        a.[CreatedBy],
        a.[UpdatedDate],
        a.[UpdatedBy],
        a.[EndedDate],
        a.[EndedBy]
    FROM [dbo].[GP_EmployeeShiftAssignments] a
    INNER JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    WHERE a.[AssignmentID] = @AssignmentID;
END
GO
PRINT '  + Created procedure dbo.GetEmployeeShiftAssignmentById';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.EndEmployeeShiftAssignment
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[EndEmployeeShiftAssignment]
    @AssignmentID INT,
    @EffectiveTo  DATE         = NULL,
    @BSPUserID    NVARCHAR(100),
    @IPAddress    VARCHAR(50)  = NULL,
    @Remarks      NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');
    SET @Remarks = NULLIF(LTRIM(RTRIM(@Remarks)), '');

    IF @AssignmentID IS NULL OR @AssignmentID <= 0
    BEGIN
        THROW 56008, 'Valid positive AssignmentID is required.', 1;
    END

    IF @BSPUserID IS NULL
    BEGIN
        THROW 56011, 'User context (BSPUserID) is required.', 1;
    END

    DECLARE @CurrentFrom DATE;
    DECLARE @CurrentTo DATE;
    DECLARE @IsActive BIT;
    DECLARE @EmployeeID INT;
    DECLARE @ShiftID INT;

    SELECT 
        @CurrentFrom = [EffectiveFrom],
        @CurrentTo = [EffectiveTo],
        @IsActive = [IsActive],
        @EmployeeID = [EmployeeID],
        @ShiftID = [ShiftID]
    FROM [dbo].[GP_EmployeeShiftAssignments]
    WHERE [AssignmentID] = @AssignmentID;

    IF @CurrentFrom IS NULL
    BEGIN
        THROW 56009, 'Employee shift assignment record not found.', 1;
    END

    IF @IsActive = 0
    BEGIN
        THROW 56013, 'Cannot end an inactive shift assignment.', 1;
    END

    -- Default to today if null
    IF @EffectiveTo IS NULL
        SET @EffectiveTo = CAST(GETDATE() AS DATE);

    IF @EffectiveTo < @CurrentFrom
    BEGIN
        THROW 56012, 'Effective end date cannot precede the effective start date.', 1;
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        UPDATE [dbo].[GP_EmployeeShiftAssignments]
        SET [EffectiveTo] = @EffectiveTo,
            [EndedDate]   = GETDATE(),
            [EndedBy]     = @BSPUserID,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID,
            [Remarks]     = CASE WHEN @Remarks IS NOT NULL THEN @Remarks ELSE [Remarks] END
        WHERE [AssignmentID] = @AssignmentID;

        DECLARE @Narration NVARCHAR(500) = 
            'Ended shift assignment ID ' + CAST(@AssignmentID AS NVARCHAR(20)) +
            ' for EmployeeID ' + CAST(@EmployeeID AS NVARCHAR(20)) +
            '. EffectiveTo set to ' + CONVERT(VARCHAR(10), @EffectiveTo, 120) + '.';

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @EndRecordID NVARCHAR(100) = CAST(@AssignmentID AS NVARCHAR(100));
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeShiftAssignments',
                @RecordId   = @EndRecordID,
                @ActionType = 'UPDATE',
                @Module     = N'Human Resources',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        EXEC [dbo].[GetEmployeeShiftAssignmentById] @AssignmentID = @AssignmentID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.EndEmployeeShiftAssignment';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.UpdateEmployeeShiftAssignmentStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateEmployeeShiftAssignmentStatus]
    @AssignmentID INT,
    @IsActive     BIT,
    @BSPUserID    NVARCHAR(100),
    @IPAddress    VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @AssignmentID IS NULL OR @AssignmentID <= 0
    BEGIN
        THROW 56008, 'Valid positive AssignmentID is required.', 1;
    END

    IF @IsActive IS NULL
    BEGIN
        THROW 56014, 'Active status flag (IsActive) is required.', 1;
    END

    IF @BSPUserID IS NULL
    BEGIN
        THROW 56011, 'User context (BSPUserID) is required.', 1;
    END

    DECLARE @CurrentFrom DATE;
    DECLARE @CurrentTo DATE;
    DECLARE @EmployeeID INT;
    DECLARE @ShiftID INT;

    SELECT 
        @CurrentFrom = [EffectiveFrom],
        @CurrentTo = [EffectiveTo],
        @EmployeeID = [EmployeeID],
        @ShiftID = [ShiftID]
    FROM [dbo].[GP_EmployeeShiftAssignments]
    WHERE [AssignmentID] = @AssignmentID;

    IF @CurrentFrom IS NULL
    BEGIN
        THROW 56009, 'Employee shift assignment record not found.', 1;
    END

    -- If reactivating, verify that reactivating will not cause an overlap!
    IF @IsActive = 1
    BEGIN
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_EmployeeShiftAssignments]
            WHERE [EmployeeID] = @EmployeeID
              AND [IsActive] = 1
              AND [AssignmentID] <> @AssignmentID
              AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @CurrentFrom)
              AND (@CurrentTo IS NULL OR [EffectiveFrom] <= @CurrentTo)
        )
        BEGIN
            THROW 56015, 'Cannot reactivate shift assignment because it overlaps with an existing active assignment for this employee.', 1;
        END
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        UPDATE [dbo].[GP_EmployeeShiftAssignments]
        SET [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [AssignmentID] = @AssignmentID;

        DECLARE @Narration NVARCHAR(500) = 
            CASE WHEN @IsActive = 1 THEN 'Reactivated' ELSE 'Deactivated' END +
            ' shift assignment ID ' + CAST(@AssignmentID AS NVARCHAR(20)) +
            ' for EmployeeID ' + CAST(@EmployeeID AS NVARCHAR(20)) + '.';

        DECLARE @StatusAction VARCHAR(50) = CASE WHEN @IsActive = 1 THEN 'ACTIVATE' ELSE 'DEACTIVATE' END;

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @StatusRecordID NVARCHAR(100) = CAST(@AssignmentID AS NVARCHAR(100));
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeShiftAssignments',
                @RecordId   = @StatusRecordID,
                @ActionType = @StatusAction,
                @Module     = N'Human Resources',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        EXEC [dbo].[GetEmployeeShiftAssignmentById] @AssignmentID = @AssignmentID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.UpdateEmployeeShiftAssignmentStatus';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.BulkAssignEmployeeShifts
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[BulkAssignEmployeeShifts]
    @EmployeeIDs        NVARCHAR(MAX),             -- Comma-separated list of EmployeeIDs
    @ShiftID            INT,
    @EffectiveFrom      DATE,
    @EffectiveTo        DATE          = NULL,
    @AssignmentType     NVARCHAR(50)  = 'REGULAR',
    @Remarks            NVARCHAR(500) = NULL,
    @ConflictStrategy   VARCHAR(20)   = 'SKIP',    -- 'SKIP' (create non-conflicting) or 'FAIL_ALL' (fail if any conflict)
    @BSPUserID          NVARCHAR(100),
    @IPAddress          VARCHAR(50)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @EmployeeIDs = NULLIF(LTRIM(RTRIM(@EmployeeIDs)), '');
    SET @AssignmentType = ISNULL(NULLIF(LTRIM(RTRIM(@AssignmentType)), ''), 'REGULAR');
    SET @Remarks = NULLIF(LTRIM(RTRIM(@Remarks)), '');
    SET @ConflictStrategy = ISNULL(NULLIF(UPPER(LTRIM(RTRIM(@ConflictStrategy))), ''), 'SKIP');
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @BSPUserID IS NULL
    BEGIN
        THROW 56011, 'User context (BSPUserID) is required.', 1;
    END

    IF @EmployeeIDs IS NULL
    BEGIN
        THROW 56020, 'At least one EmployeeID must be specified for bulk assignment.', 1;
    END

    IF @ShiftID IS NULL OR @ShiftID <= 0
    BEGIN
        THROW 56004, 'Valid ShiftID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_WorkShifts] WHERE [ShiftID] = @ShiftID AND [IsActive] = 1)
    BEGIN
        THROW 56005, 'Specified work shift does not exist or is inactive.', 1;
    END

    IF @EffectiveFrom IS NULL
    BEGIN
        THROW 56006, 'EffectiveFrom date is required.', 1;
    END

    IF @EffectiveTo IS NOT NULL AND @EffectiveTo < @EffectiveFrom
    BEGIN
        THROW 56007, 'EffectiveTo date cannot be earlier than EffectiveFrom date.', 1;
    END

    -- Parse Employee IDs into a table
    DECLARE @ParsedEmployees TABLE (
        EmployeeID INT PRIMARY KEY
    );

    INSERT INTO @ParsedEmployees (EmployeeID)
    SELECT DISTINCT TRY_CAST(LTRIM(RTRIM(value)) AS INT)
    FROM STRING_SPLIT(@EmployeeIDs, ',')
    WHERE TRY_CAST(LTRIM(RTRIM(value)) AS INT) IS NOT NULL 
      AND TRY_CAST(LTRIM(RTRIM(value)) AS INT) > 0;

    IF NOT EXISTS (SELECT 1 FROM @ParsedEmployees)
    BEGIN
        THROW 56020, 'No valid EmployeeIDs could be parsed.', 1;
    END

    -- Temporary table to collect outcomes
    DECLARE @Results TABLE (
        EmployeeID      INT,
        EmployeeNumber  NVARCHAR(50),
        EmployeeName    NVARCHAR(200),
        Status          VARCHAR(30), -- 'SUCCESS', 'SKIPPED_CONFLICT', 'FAILED_INACTIVE'
        Message         NVARCHAR(250),
        AssignmentID    INT NULL
    );

    -- Check if FAIL_ALL strategy and any conflict exists
    IF @ConflictStrategy = 'FAIL_ALL'
    BEGIN
        IF EXISTS (
            SELECT 1
            FROM @ParsedEmployees pe
            JOIN [dbo].[GP_EmployeeShiftAssignments] esa ON pe.EmployeeID = esa.EmployeeID
            WHERE esa.[IsActive] = 1
              AND (esa.[EffectiveTo] IS NULL OR esa.[EffectiveTo] >= @EffectiveFrom)
              AND (@EffectiveTo IS NULL OR esa.[EffectiveFrom] <= @EffectiveTo)
        )
        BEGIN
            THROW 56010, 'One or more selected employees have an overlapping shift assignment. Bulk assignment aborted (FAIL_ALL strategy).', 1;
        END
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @CurrentEmpID INT;
        DECLARE @EmpNumber NVARCHAR(50);
        DECLARE @EmpName NVARCHAR(200);
        DECLARE @IsEmpActive BIT;

        DECLARE empCursor CURSOR LOCAL FAST_FORWARD FOR
            SELECT 
                pe.EmployeeID, 
                e.[EmployeeNumber], 
                ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [FullName],
                CASE 
                    WHEN (COL_LENGTH('dbo.GP_Employees', 'EmploymentStatus') IS NOT NULL AND e.[EmploymentStatus] <> 'Active') THEN 0
                    WHEN (COL_LENGTH('dbo.GP_Employees', 'IsActive') IS NOT NULL AND e.[IsActive] = 0) THEN 0
                    ELSE 1
                END AS IsEmpActive
            FROM @ParsedEmployees pe
            LEFT JOIN [dbo].[GP_Employees] e ON pe.EmployeeID = e.EmployeeID;

        OPEN empCursor;
        FETCH NEXT FROM empCursor INTO @CurrentEmpID, @EmpNumber, @EmpName, @IsEmpActive;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            IF @EmpNumber IS NULL OR @IsEmpActive = 0
            BEGIN
                INSERT INTO @Results (EmployeeID, EmployeeNumber, EmployeeName, Status, Message, AssignmentID)
                VALUES (@CurrentEmpID, ISNULL(@EmpNumber, 'N/A'), ISNULL(@EmpName, 'Unknown'), 'FAILED_INACTIVE', 'Employee is inactive or not found.', NULL);
            END
            ELSE IF EXISTS (
                SELECT 1 
                FROM [dbo].[GP_EmployeeShiftAssignments]
                WHERE [EmployeeID] = @CurrentEmpID
                  AND [IsActive] = 1
                  AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= @EffectiveFrom)
                  AND (@EffectiveTo IS NULL OR [EffectiveFrom] <= @EffectiveTo)
            )
            BEGIN
                INSERT INTO @Results (EmployeeID, EmployeeNumber, EmployeeName, Status, Message, AssignmentID)
                VALUES (@CurrentEmpID, @EmpNumber, @EmpName, 'SKIPPED_CONFLICT', 'Overlapping shift assignment exists.', NULL);
            END
            ELSE
            BEGIN
                DECLARE @NewAssignmentID INT;

                INSERT INTO [dbo].[GP_EmployeeShiftAssignments] (
                    [EmployeeID],
                    [ShiftID],
                    [EffectiveFrom],
                    [EffectiveTo],
                    [AssignmentType],
                    [Remarks],
                    [IsActive],
                    [CreatedDate],
                    [CreatedBy]
                )
                VALUES (
                    @CurrentEmpID,
                    @ShiftID,
                    @EffectiveFrom,
                    @EffectiveTo,
                    @AssignmentType,
                    @Remarks,
                    1,
                    GETDATE(),
                    @BSPUserID
                );

                SET @NewAssignmentID = SCOPE_IDENTITY();

                INSERT INTO @Results (EmployeeID, EmployeeNumber, EmployeeName, Status, Message, AssignmentID)
                VALUES (@CurrentEmpID, @EmpNumber, @EmpName, 'SUCCESS', 'Assigned successfully.', @NewAssignmentID);
            END

            FETCH NEXT FROM empCursor INTO @CurrentEmpID, @EmpNumber, @EmpName, @IsEmpActive;
        END

        CLOSE empCursor;
        DEALLOCATE empCursor;

        -- Write bulk summary audit record
        DECLARE @SuccessCount INT = (SELECT COUNT(*) FROM @Results WHERE Status = 'SUCCESS');
        DECLARE @SkippedCount INT = (SELECT COUNT(*) FROM @Results WHERE Status <> 'SUCCESS');
        DECLARE @BulkNarration NVARCHAR(500) = 
            'Bulk assigned ShiftID ' + CAST(@ShiftID AS NVARCHAR(20)) +
            ': ' + CAST(@SuccessCount AS NVARCHAR(10)) + ' succeeded, ' +
            CAST(@SkippedCount AS NVARCHAR(10)) + ' skipped/failed. Effective: ' +
            CONVERT(VARCHAR(10), @EffectiveFrom, 120) + '.';

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeShiftAssignments',
                @RecordId   = '0',
                @ActionType = 'INSERT',
                @Module     = N'Human Resources',
                @Narration  = @BulkNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        SELECT * FROM @Results ORDER BY EmployeeNumber;
    END TRY
    BEGIN CATCH
        IF CURSOR_STATUS('local', 'empCursor') >= 0
        BEGIN
            CLOSE empCursor;
            DEALLOCATE empCursor;
        END
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.BulkAssignEmployeeShifts';
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.GetEmployeeEffectiveShift
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeEffectiveShift]
    @EmployeeID     INT,
    @AttendanceDate DATE
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 56002, 'Valid EmployeeID is required.', 1;
    END

    IF @AttendanceDate IS NULL
    BEGIN
        SET @AttendanceDate = CAST(GETDATE() AS DATE);
    END

    -- Check for integrity issues: multiple active overlapping assignments on that date
    DECLARE @MatchCount INT = 0;

    SELECT @MatchCount = COUNT(1)
    FROM [dbo].[GP_EmployeeShiftAssignments] a
    INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
    WHERE a.[EmployeeID] = @EmployeeID
      AND a.[IsActive] = 1
      AND a.[EffectiveFrom] <= @AttendanceDate
      AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @AttendanceDate);

    IF @MatchCount > 1
    BEGIN
        THROW 56025, 'Data integrity error: Multiple active shift assignments detected for employee on date.', 1;
    END

    -- Return the effective assignment record (0 rows if none assigned)
    SELECT TOP 1
        a.[AssignmentID],
        a.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        a.[ShiftID],
        s.[ShiftCode],
        s.[ShiftName],
        s.[StartTime],
        s.[EndTime],
        CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
        CONVERT(VARCHAR(5), s.[EndTime], 108) AS [EndTimeFormatted],
        s.[IsOvernightShift],
        s.[BreakDurationMinutes],
        s.[LateGraceMinutes],
        s.[EarlyDepartureGraceMinutes],
        s.[MinimumFullDayMinutes],
        s.[MinimumHalfDayMinutes],
        s.[IsMonday],
        s.[IsTuesday],
        s.[IsWednesday],
        s.[IsThursday],
        s.[IsFriday],
        s.[IsSaturday],
        s.[IsSunday],
        a.[EffectiveFrom],
        a.[EffectiveTo],
        a.[AssignmentType],
        a.[Remarks],
        a.[IsActive]
    FROM [dbo].[GP_EmployeeShiftAssignments] a
    INNER JOIN [dbo].[GP_Employees] e ON a.[EmployeeID] = e.[EmployeeID]
    INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
    WHERE a.[EmployeeID] = @EmployeeID
      AND a.[IsActive] = 1
      AND a.[EffectiveFrom] <= @AttendanceDate
      AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @AttendanceDate);
END
GO
PRINT '  + Created procedure dbo.GetEmployeeEffectiveShift';
GO

-- ============================================================================
-- 8. PROCEDURE: dbo.GetActiveEmployeeLookupForShiftAssignment
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveEmployeeLookupForShiftAssignment]
    @DepartmentID INT           = NULL,
    @SearchText   NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');
    DECLARE @Today DATE = CAST(GETDATE() AS DATE);

    SELECT 
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[DepartmentID],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        curr.[ShiftID] AS [CurrentShiftID],
        curr.[ShiftCode] AS [CurrentShiftCode],
        curr.[ShiftName] AS [CurrentShiftName],
        curr.[StartTimeFormatted] AS [CurrentStartTime],
        curr.[EndTimeFormatted] AS [CurrentEndTime]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    OUTER APPLY (
        SELECT TOP 1 
            s.[ShiftID],
            s.[ShiftCode],
            s.[ShiftName],
            CONVERT(VARCHAR(5), s.[StartTime], 108) AS [StartTimeFormatted],
            CONVERT(VARCHAR(5), s.[EndTime], 108) AS [EndTimeFormatted]
        FROM [dbo].[GP_EmployeeShiftAssignments] a
        INNER JOIN [dbo].[GP_WorkShifts] s ON a.[ShiftID] = s.[ShiftID]
        WHERE a.[EmployeeID] = e.[EmployeeID]
          AND a.[IsActive] = 1
          AND a.[EffectiveFrom] <= @Today
          AND (a.[EffectiveTo] IS NULL OR a.[EffectiveTo] >= @Today)
        ORDER BY a.[EffectiveFrom] DESC, a.[AssignmentID] DESC
    ) curr
    WHERE 
        (COL_LENGTH('dbo.GP_Employees', 'EmploymentStatus') IS NULL OR e.[EmploymentStatus] = 'Active')
        AND (COL_LENGTH('dbo.GP_Employees', 'IsActive') IS NULL OR e.[IsActive] = 1)
        AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
        AND (
            @SearchText IS NULL
            OR e.[EmployeeNumber] LIKE '%' + @SearchText + '%'
            OR e.[FirstName] LIKE '%' + @SearchText + '%'
            OR e.[LastName] LIKE '%' + @SearchText + '%'
            OR e.[DisplayName] LIKE '%' + @SearchText + '%'
        )
    ORDER BY e.[EmployeeNumber];
END
GO
PRINT '  + Created procedure dbo.GetActiveEmployeeLookupForShiftAssignment';
GO

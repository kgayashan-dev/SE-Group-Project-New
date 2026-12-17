-- ============================================================================
-- Script Name : Holiday_StoredProcedures.sql
-- Description : Authoritative Stored Procedures for Holiday Management
--               Includes Insert/Update, List with filtering, Detail by ID,
--               Active Lookup, and Status Toggle with Audit Logging.
-- Author      : SE-Group-Project Stabilization Team
-- Date        : 2026-10-25
-- Engine      : Microsoft SQL Server 2025 Express
-- Database    : GroupProject
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Authoritative Holiday Stored Procedures...';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.InsertOrUpdateHoliday
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateHoliday]
    @Action              VARCHAR(1),              -- 'I' = Insert, 'U' = Update
    @HolidayID           INT             = NULL,  -- Required for Update
    @HolidayCode         NVARCHAR(50)    = NULL,
    @HolidayName         NVARCHAR(200),
    @HolidayDate         DATE,
    @HolidayType         NVARCHAR(50)    = N'PUBLIC',
    @Description         NVARCHAR(1000)  = NULL,
    @IsHalfDay           BIT             = 0,
    @HalfDayPeriod       VARCHAR(20)     = NULL,  -- 'FIRST_HALF', 'SECOND_HALF', or NULL
    @IsRecurring         BIT             = 0,
    @ApplicableYear      INT             = NULL,
    @IsActive            BIT             = 1,
    @IsBankHoliday       BIT             = NULL,
    @IsPublicHoliday     BIT             = NULL,
    @IsMercantileHoliday BIT             = NULL,
    @BSPUserID           NVARCHAR(100),
    @IPAddress           VARCHAR(50)     = NULL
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
        THROW 54001, 'Invalid Action specified. Must be ''I'' (Insert) or ''U'' (Update).', 1;
    END

    -- ------------------------------------------------------------------------
    -- 2. Normalize and Validate Required Inputs
    -- ------------------------------------------------------------------------
    SET @HolidayCode = NULLIF(LTRIM(RTRIM(@HolidayCode)), '');
    SET @HolidayName = LTRIM(RTRIM(ISNULL(@HolidayName, '')));
    SET @Description = NULLIF(LTRIM(RTRIM(@Description)), '');
    SET @HolidayType = UPPER(LTRIM(RTRIM(ISNULL(@HolidayType, 'PUBLIC'))));
    SET @HalfDayPeriod = UPPER(NULLIF(LTRIM(RTRIM(@HalfDayPeriod)), ''));
    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));

    IF @HolidayName = ''
    BEGIN
        THROW 54002, 'HolidayName is required and cannot be empty.', 1;
    END

    IF @HolidayDate IS NULL
    BEGIN
        THROW 54003, 'HolidayDate is required.', 1;
    END

    IF @BSPUserID = ''
    BEGIN
        THROW 54004, 'User context (BSPUserID) is required.', 1;
    END

    -- Validate HolidayType
    IF @HolidayType NOT IN ('PUBLIC', 'COMPANY', 'MERCANTILE', 'OPTIONAL', 'BANK')
    BEGIN
        THROW 54005, 'Invalid HolidayType. Allowed values: PUBLIC, COMPANY, MERCANTILE, OPTIONAL, BANK.', 1;
    END

    -- Validate Half-Day logic
    SET @IsHalfDay = ISNULL(@IsHalfDay, 0);
    IF @IsHalfDay = 1
    BEGIN
        IF @HalfDayPeriod IS NULL OR @HalfDayPeriod NOT IN ('FIRST_HALF', 'SECOND_HALF')
        BEGIN
            THROW 54006, 'When IsHalfDay is enabled, HalfDayPeriod must be specified as ''FIRST_HALF'' or ''SECOND_HALF''.', 1;
        END
    END
    ELSE
    BEGIN
        -- Full day must have HalfDayPeriod as NULL
        SET @HalfDayPeriod = NULL;
    END

    SET @IsRecurring = ISNULL(@IsRecurring, 0);
    SET @IsActive = ISNULL(@IsActive, 1);

    IF @ApplicableYear IS NULL OR @ApplicableYear <= 0
    BEGIN
        SET @ApplicableYear = YEAR(@HolidayDate);
    END

    -- ------------------------------------------------------------------------
    -- 3. Check HolidayCode Uniqueness (if provided and active)
    -- ------------------------------------------------------------------------
    IF @HolidayCode IS NOT NULL AND @IsActive = 1
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Holidays]
            WHERE [HolidayCode] = @HolidayCode
              AND [IsActive] = 1
              AND (@Action = 'I' OR [HolidayID] <> @HolidayID)
        )
        BEGIN
            DECLARE @ErrCodeMsg NVARCHAR(300) = N'An active holiday with code ''' + @HolidayCode + N''' already exists.';
            THROW 54007, @ErrCodeMsg, 1;
        END
    END

    -- ------------------------------------------------------------------------
    -- 4. Check Duplicate Active Holiday on Effective Date
    -- ------------------------------------------------------------------------
    IF @IsActive = 1
    BEGIN
        IF @IsRecurring = 0
        BEGIN
            -- Non-recurring holiday
            IF @IsHalfDay = 0
            BEGIN
                -- Full-day holiday: cannot conflict with ANY active holiday on this date
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND (@Action = 'I' OR h.[HolidayID] <> @HolidayID)
                      AND (
                          (h.[IsRecurring] = 0 AND h.[HolidayDate] = @HolidayDate)
                          OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(@HolidayDate) AND DAY(h.[HolidayDate]) = DAY(@HolidayDate))
                      )
                )
                BEGIN
                    THROW 54008, 'An active holiday already exists covering the selected date.', 1;
                END
            END
            ELSE
            BEGIN
                -- Half-day holiday: cannot conflict with full-day, or with same half-day period
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND (@Action = 'I' OR h.[HolidayID] <> @HolidayID)
                      AND (
                          (h.[IsRecurring] = 0 AND h.[HolidayDate] = @HolidayDate)
                          OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(@HolidayDate) AND DAY(h.[HolidayDate]) = DAY(@HolidayDate))
                      )
                      AND (h.[IsHalfDay] = 0 OR h.[HalfDayPeriod] = @HalfDayPeriod)
                )
                BEGIN
                    THROW 54009, 'An active holiday already covers the selected date and half-day period.', 1;
                END
            END
        END
        ELSE
        BEGIN
            -- Recurring holiday (matches on Month and Day annually)
            IF @IsHalfDay = 0
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND (@Action = 'I' OR h.[HolidayID] <> @HolidayID)
                      AND MONTH(h.[HolidayDate]) = MONTH(@HolidayDate)
                      AND DAY(h.[HolidayDate]) = DAY(@HolidayDate)
                )
                BEGIN
                    THROW 54010, 'An active recurring holiday already exists for this calendar date (month and day).', 1;
                END
            END
            ELSE
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND (@Action = 'I' OR h.[HolidayID] <> @HolidayID)
                      AND MONTH(h.[HolidayDate]) = MONTH(@HolidayDate)
                      AND DAY(h.[HolidayDate]) = DAY(@HolidayDate)
                      AND (h.[IsHalfDay] = 0 OR h.[HalfDayPeriod] = @HalfDayPeriod)
                )
                BEGIN
                    THROW 54011, 'An active recurring holiday already covers this calendar date and half-day period.', 1;
                END
            END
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

            INSERT INTO [dbo].[GP_Holidays] (
                [HolidayCode],
                [HolidayName],
                [HolidayDate],
                [HolidayType],
                [Description],
                [IsHalfDay],
                [HalfDayPeriod],
                [IsRecurring],
                [ApplicableYear],
                [IsActive],
                [CreatedDate],
                [CreatedBy],
                [UpdatedDate],
                [UpdatedBy],
                [IsBankHoliday],
                [IsPublicHoliday],
                [IsMercantileHoliday],
                [SourceType],
                [IsManuallyModified]
            )
            VALUES (
                @HolidayCode,
                @HolidayName,
                @HolidayDate,
                @HolidayType,
                @Description,
                @IsHalfDay,
                @HalfDayPeriod,
                @IsRecurring,
                @ApplicableYear,
                @IsActive,
                GETDATE(),
                @BSPUserID,
                NULL,
                NULL,
                ISNULL(@IsBankHoliday, CASE WHEN @HolidayType = 'BANK' THEN 1 ELSE 0 END),
                ISNULL(@IsPublicHoliday, CASE WHEN @HolidayType = 'PUBLIC' THEN 1 ELSE 0 END),
                ISNULL(@IsMercantileHoliday, CASE WHEN @HolidayType = 'MERCANTILE' THEN 1 ELSE 0 END),
                N'MANUAL',
                0
            );

            SET @HolidayID = SCOPE_IDENTITY();
            SET @AuditRecordID = CAST(@HolidayID AS NVARCHAR(100));

            SET @AuditNarration = N'Created holiday: ''' + @HolidayName + N''' (' + @HolidayType 
                + N') on ' + CONVERT(NVARCHAR(10), @HolidayDate, 120)
                + CASE WHEN @IsHalfDay = 1 THEN N' [HalfDay: ' + ISNULL(@HalfDayPeriod, '') + N']' ELSE N' [FullDay]' END
                + CASE WHEN @IsRecurring = 1 THEN N' [Recurring]' ELSE N'' END;

            IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
            BEGIN
                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName  = N'GP_Holidays',
                    @RecordId   = @AuditRecordID,
                    @ActionType = 'INSERT_HOLIDAY',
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
            @HolidayID      AS [HolidayID],
            @HolidayCode    AS [HolidayCode],
            @HolidayName    AS [HolidayName],
            @HolidayDate    AS [HolidayDate],
            @HolidayType    AS [HolidayType],
            @IsHalfDay      AS [IsHalfDay],
            @HalfDayPeriod  AS [HalfDayPeriod],
            @IsRecurring    AS [IsRecurring],
            @IsActive       AS [IsActive],
            N'Holiday created successfully.' AS [Message];
        RETURN;
    END
    ELSE IF @Action = 'U'
    BEGIN
        IF @HolidayID IS NULL OR @HolidayID <= 0
        BEGIN
            THROW 54012, 'HolidayID is required for Update action.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Holidays] WHERE [HolidayID] = @HolidayID)
        BEGIN
            THROW 54013, 'Holiday record not found.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_Holidays]
            SET [HolidayCode]         = @HolidayCode,
                [HolidayName]         = @HolidayName,
                [HolidayDate]         = @HolidayDate,
                [HolidayType]         = @HolidayType,
                [Description]         = @Description,
                [IsHalfDay]           = @IsHalfDay,
                [HalfDayPeriod]       = @HalfDayPeriod,
                [IsRecurring]         = @IsRecurring,
                [ApplicableYear]      = @ApplicableYear,
                [IsActive]            = @IsActive,
                [IsBankHoliday]       = ISNULL(@IsBankHoliday, [IsBankHoliday]),
                [IsPublicHoliday]     = ISNULL(@IsPublicHoliday, [IsPublicHoliday]),
                [IsMercantileHoliday] = ISNULL(@IsMercantileHoliday, [IsMercantileHoliday]),
                [IsManuallyModified]  = 1,
                [UpdatedDate]         = GETDATE(),
                [UpdatedBy]           = @BSPUserID
            WHERE [HolidayID] = @HolidayID;

            SET @AuditRecordID = CAST(@HolidayID AS NVARCHAR(100));

            SET @AuditNarration = N'Updated holiday ID ' + @AuditRecordID + N': ''' + @HolidayName + N''' (' + @HolidayType 
                + N') on ' + CONVERT(NVARCHAR(10), @HolidayDate, 120)
                + CASE WHEN @IsHalfDay = 1 THEN N' [HalfDay: ' + ISNULL(@HalfDayPeriod, '') + N']' ELSE N' [FullDay]' END
                + CASE WHEN @IsRecurring = 1 THEN N' [Recurring]' ELSE N'' END;

            IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
            BEGIN
                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName  = N'GP_Holidays',
                    @RecordId   = @AuditRecordID,
                    @ActionType = 'UPDATE_HOLIDAY',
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
            @HolidayID      AS [HolidayID],
            @HolidayCode    AS [HolidayCode],
            @HolidayName    AS [HolidayName],
            @HolidayDate    AS [HolidayDate],
            @HolidayType    AS [HolidayType],
            @IsHalfDay      AS [IsHalfDay],
            @HalfDayPeriod  AS [HalfDayPeriod],
            @IsRecurring    AS [IsRecurring],
            @IsActive       AS [IsActive],
            N'Holiday updated successfully.' AS [Message];
        RETURN;
    END
END
GO
PRINT '  + Created procedure: dbo.InsertOrUpdateHoliday';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetHolidayList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHolidayList]
    @SearchText     NVARCHAR(100) = NULL,
    @ApplicableYear INT           = NULL,
    @HolidayType    NVARCHAR(50)  = NULL,
    @IsActive       BIT           = NULL,
    @DateFrom       DATE          = NULL,
    @DateTo         DATE          = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @SearchText  = NULLIF(LTRIM(RTRIM(@SearchText)), '');
    SET @HolidayType = NULLIF(UPPER(LTRIM(RTRIM(@HolidayType))), '');

    SELECT 
        h.[HolidayID],
        h.[HolidayCode],
        h.[HolidayName],
        h.[HolidayDate],
        h.[HolidayType],
        h.[Description],
        h.[IsHalfDay],
        h.[HalfDayPeriod],
        h.[IsRecurring],
        h.[ApplicableYear],
        h.[IsActive],
        h.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN h.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE h.[CreatedBy] END, 'System') AS [CreatedBy],
        h.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN h.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE h.[UpdatedBy] END, 'System') AS [UpdatedBy],
        h.[IsBankHoliday],
        h.[IsPublicHoliday],
        h.[IsMercantileHoliday],
        h.[SourceType],
        h.[SourceUrl],
        h.[ExternalKey],
        h.[SourceYear],
        h.[LastImportedDate],
        h.[ImportBatchID],
        h.[IsManuallyModified]
    FROM [dbo].[GP_Holidays] h
    LEFT JOIN [dbo].[GP_Users] cu
        ON h.[CreatedBy] = cu.[LoginID] OR h.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON h.[UpdatedBy] = uu.[LoginID] OR h.[UpdatedBy] = uu.[UserName]
    WHERE (@SearchText IS NULL 
           OR h.[HolidayName] LIKE N'%' + @SearchText + N'%'
           OR h.[HolidayCode] LIKE N'%' + @SearchText + N'%'
           OR h.[Description] LIKE N'%' + @SearchText + N'%')
      AND (@ApplicableYear IS NULL 
           OR h.[ApplicableYear] = @ApplicableYear 
           OR (h.[IsRecurring] = 1) 
           OR YEAR(h.[HolidayDate]) = @ApplicableYear)
      AND (@HolidayType IS NULL OR h.[HolidayType] = @HolidayType)
      AND (@IsActive IS NULL OR h.[IsActive] = @IsActive)
      AND (@DateFrom IS NULL OR h.[HolidayDate] >= @DateFrom)
      AND (@DateTo IS NULL OR h.[HolidayDate] <= @DateTo)
    ORDER BY 
        h.[HolidayDate] ASC,
        h.[HolidayName] ASC;
END
GO
PRINT '  + Created procedure: dbo.GetHolidayList';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetHolidayById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHolidayById]
    @HolidayID INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @HolidayID IS NULL OR @HolidayID <= 0
    BEGIN
        THROW 54020, 'Invalid HolidayID specified.', 1;
    END

    SELECT 
        h.[HolidayID],
        h.[HolidayCode],
        h.[HolidayName],
        h.[HolidayDate],
        h.[HolidayType],
        h.[Description],
        h.[IsHalfDay],
        h.[HalfDayPeriod],
        h.[IsRecurring],
        h.[ApplicableYear],
        h.[IsActive],
        h.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN h.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE h.[CreatedBy] END, 'System') AS [CreatedBy],
        h.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN h.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE h.[UpdatedBy] END, 'System') AS [UpdatedBy],
        h.[IsBankHoliday],
        h.[IsPublicHoliday],
        h.[IsMercantileHoliday],
        h.[SourceType],
        h.[SourceUrl],
        h.[ExternalKey],
        h.[SourceYear],
        h.[LastImportedDate],
        h.[ImportBatchID],
        h.[IsManuallyModified]
    FROM [dbo].[GP_Holidays] h
    LEFT JOIN [dbo].[GP_Users] cu
        ON h.[CreatedBy] = cu.[LoginID] OR h.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON h.[UpdatedBy] = uu.[LoginID] OR h.[UpdatedBy] = uu.[UserName]
    WHERE h.[HolidayID] = @HolidayID;
END
GO
PRINT '  + Created procedure: dbo.GetHolidayById';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetActiveHolidayLookup
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveHolidayLookup]
    @Year     INT  = NULL,
    @DateFrom DATE = NULL,
    @DateTo   DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT 
        h.[HolidayID],
        h.[HolidayCode],
        h.[HolidayName],
        h.[HolidayDate],
        h.[HolidayType],
        h.[Description],
        h.[IsHalfDay],
        h.[HalfDayPeriod],
        h.[IsRecurring],
        h.[ApplicableYear]
    FROM [dbo].[GP_Holidays] h
    WHERE h.[IsActive] = 1
      AND (
          @Year IS NULL 
          OR h.[ApplicableYear] = @Year 
          OR YEAR(h.[HolidayDate]) = @Year 
          OR h.[IsRecurring] = 1
      )
      AND (
          @DateFrom IS NULL 
          OR (h.[IsRecurring] = 0 AND h.[HolidayDate] >= @DateFrom)
          OR (h.[IsRecurring] = 1)
      )
      AND (
          @DateTo IS NULL 
          OR (h.[IsRecurring] = 0 AND h.[HolidayDate] <= @DateTo)
          OR (h.[IsRecurring] = 1)
      )
    ORDER BY 
        h.[HolidayDate] ASC,
        h.[HolidayName] ASC;
END
GO
PRINT '  + Created procedure: dbo.GetActiveHolidayLookup';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.UpdateHolidayStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateHolidayStatus]
    @HolidayID  INT,
    @IsActive   BIT,
    @BSPUserID  NVARCHAR(100),
    @IPAddress  VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @HolidayID IS NULL OR @HolidayID <= 0
    BEGIN
        THROW 54030, 'Invalid HolidayID specified.', 1;
    END

    IF @IsActive IS NULL
    BEGIN
        THROW 54031, 'IsActive status flag is required.', 1;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));
    IF @BSPUserID = ''
    BEGIN
        THROW 54032, 'User context (BSPUserID) is required.', 1;
    END

    -- Retrieve current record info
    DECLARE @CurrentDate DATE;
    DECLARE @CurrentName NVARCHAR(200);
    DECLARE @CurrentType NVARCHAR(50);
    DECLARE @CurrentHalfDay BIT;
    DECLARE @CurrentHalfPeriod VARCHAR(20);
    DECLARE @CurrentRecurring BIT;
    DECLARE @CurrentCode NVARCHAR(50);

    SELECT 
        @CurrentDate       = [HolidayDate],
        @CurrentName       = [HolidayName],
        @CurrentType       = [HolidayType],
        @CurrentHalfDay    = [IsHalfDay],
        @CurrentHalfPeriod = [HalfDayPeriod],
        @CurrentRecurring  = [IsRecurring],
        @CurrentCode       = [HolidayCode]
    FROM [dbo].[GP_Holidays]
    WHERE [HolidayID] = @HolidayID;

    IF @CurrentDate IS NULL
    BEGIN
        THROW 54033, 'Holiday record not found.', 1;
    END

    -- If activating, verify no conflict with other active holidays
    IF @IsActive = 1
    BEGIN
        -- Code check
        IF @CurrentCode IS NOT NULL AND EXISTS (
            SELECT 1 FROM [dbo].[GP_Holidays]
            WHERE [HolidayCode] = @CurrentCode
              AND [IsActive] = 1
              AND [HolidayID] <> @HolidayID
        )
        BEGIN
            THROW 54034, 'Cannot activate: Another active holiday already uses this HolidayCode.', 1;
        END

        -- Date conflict check
        IF @CurrentRecurring = 0
        BEGIN
            IF @CurrentHalfDay = 0
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND h.[HolidayID] <> @HolidayID
                      AND (
                          (h.[IsRecurring] = 0 AND h.[HolidayDate] = @CurrentDate)
                          OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(@CurrentDate) AND DAY(h.[HolidayDate]) = DAY(@CurrentDate))
                      )
                )
                BEGIN
                    THROW 54035, 'Cannot activate: Another active holiday already covers this date.', 1;
                END
            END
            ELSE
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND h.[HolidayID] <> @HolidayID
                      AND (
                          (h.[IsRecurring] = 0 AND h.[HolidayDate] = @CurrentDate)
                          OR (h.[IsRecurring] = 1 AND MONTH(h.[HolidayDate]) = MONTH(@CurrentDate) AND DAY(h.[HolidayDate]) = DAY(@CurrentDate))
                      )
                      AND (h.[IsHalfDay] = 0 OR h.[HalfDayPeriod] = @CurrentHalfPeriod)
                )
                BEGIN
                    THROW 54036, 'Cannot activate: Another active holiday already covers this date and half-day period.', 1;
                END
            END
        END
        ELSE
        BEGIN
            IF @CurrentHalfDay = 0
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND h.[HolidayID] <> @HolidayID
                      AND MONTH(h.[HolidayDate]) = MONTH(@CurrentDate)
                      AND DAY(h.[HolidayDate]) = DAY(@CurrentDate)
                )
                BEGIN
                    THROW 54037, 'Cannot activate: Another active recurring holiday already covers this calendar date.', 1;
                END
            END
            ELSE
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM [dbo].[GP_Holidays] h
                    WHERE h.[IsActive] = 1
                      AND h.[HolidayID] <> @HolidayID
                      AND MONTH(h.[HolidayDate]) = MONTH(@CurrentDate)
                      AND DAY(h.[HolidayDate]) = DAY(@CurrentDate)
                      AND (h.[IsHalfDay] = 0 OR h.[HalfDayPeriod] = @CurrentHalfPeriod)
                )
                BEGIN
                    THROW 54038, 'Cannot activate: Another active recurring holiday already covers this calendar date and half-day period.', 1;
                END
            END
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Holidays]
        SET [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [HolidayID] = @HolidayID;

        DECLARE @ActionName VARCHAR(20) = CASE WHEN @IsActive = 1 THEN 'ACTIVATE_HOLIDAY' ELSE 'DEACTIVATE_HOLIDAY' END;
        DECLARE @AuditRecordID NVARCHAR(100) = CAST(@HolidayID AS NVARCHAR(100));
        DECLARE @AuditNarration NVARCHAR(MAX) = CASE 
            WHEN @IsActive = 1 THEN N'Activated holiday ID ' + @AuditRecordID + N': ''' + @CurrentName + N''''
            ELSE N'Deactivated holiday ID ' + @AuditRecordID + N': ''' + @CurrentName + N''''
        END;

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Holidays',
                @RecordId   = @AuditRecordID,
                @ActionType = @ActionName,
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
        @HolidayID AS [HolidayID],
        @IsActive  AS [IsActive],
        CASE WHEN @IsActive = 1 THEN N'Holiday activated successfully.' ELSE N'Holiday deactivated successfully.' END AS [Message];
END
GO
PRINT '  + Created procedure: dbo.UpdateHolidayStatus';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.DeleteHoliday
-- Safely deletes a holiday if it is not within a finalized payroll period.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[DeleteHoliday]
(
    @HolidayID INT,
    @BSPUserID NVARCHAR(100),
    @IPAddress VARCHAR(50) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @HolidayID IS NULL OR @HolidayID <= 0
        THROW 54014, 'Holiday record not found.', 1;

    DECLARE @CurrentName NVARCHAR(150);
    DECLARE @CurrentDate DATE;

    SELECT TOP 1
        @CurrentName = [HolidayName],
        @CurrentDate = [HolidayDate]
    FROM [dbo].[GP_Holidays]
    WHERE [HolidayID] = @HolidayID;

    IF @CurrentName IS NULL
        THROW 54014, 'Holiday record not found.', 1;

    -- Prevent deleting holidays that belong to a finalized/locked payroll period
    IF OBJECT_ID(N'[dbo].[GP_PayrollPeriods]', N'U') IS NOT NULL
    BEGIN
        IF EXISTS (
            SELECT 1
            FROM [dbo].[GP_PayrollPeriods]
            WHERE [Status] IN ('FINALIZED', 'LOCKED')
              AND @CurrentDate BETWEEN [StartDate] AND [EndDate]
        )
        BEGIN
            THROW 54037, 'Cannot delete this holiday because it falls within a finalized payroll period. Deactivate it instead.', 1;
        END
    END

    SET @BSPUserID = ISNULL(NULLIF(LTRIM(RTRIM(@BSPUserID)), N''), N'System');

    BEGIN TRANSACTION;
    BEGIN TRY
        -- Detach any historical import batch item reference before deleting
        IF OBJECT_ID(N'[dbo].[GP_HolidayImportItems]', N'U') IS NOT NULL
        BEGIN
            UPDATE [dbo].[GP_HolidayImportItems]
            SET [MatchedHolidayID] = NULL
            WHERE [MatchedHolidayID] = @HolidayID;
        END

        DELETE FROM [dbo].[GP_Holidays]
        WHERE [HolidayID] = @HolidayID;

        DECLARE @AuditRecordID NVARCHAR(100) = CAST(@HolidayID AS NVARCHAR(100));
        DECLARE @AuditNarration NVARCHAR(MAX) = N'Deleted holiday ID ' + @AuditRecordID + N': ''' + @CurrentName + N''' (' + CONVERT(NVARCHAR(10), @CurrentDate, 23) + N')';

        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Holidays',
                @RecordId   = @AuditRecordID,
                @ActionType = 'DELETE_HOLIDAY',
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
        @HolidayID AS [HolidayID],
        N'Holiday deleted successfully.' AS [Message];
END
GO
PRINT '  + Created procedure: dbo.DeleteHoliday';
GO

PRINT '>>> Holiday_StoredProcedures.sql deployed successfully.';
GO

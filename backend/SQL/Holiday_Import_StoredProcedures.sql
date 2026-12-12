-- ============================================================================
-- Script Name : Holiday_Import_StoredProcedures.sql
-- Description : Stored Procedures for Live Sri Lankan Holiday Import and Synchronization
--               - SaveHolidayImportBatchPreview: Creates preview & detects conflicts
--               - ConfirmHolidayImportBatch: Action-safe transactional confirmation
--               - GetHolidayImportHistory: Retrieves past import batches
--               - GetHolidayImportBatchDetails: Retrieves item details of a batch
-- Author      : SE-Group-Project Stabilization Team
-- Date        : 2026-10-28
-- Engine      : Microsoft SQL Server 2025 Express
-- Database    : GroupProject
-- Supported Source Modes: 'CBSL_WEB', 'INDUWARA', 'CSV', 'JSON'
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Live Sri Lankan Holiday Import Stored Procedures...';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.SaveHolidayImportBatchPreview
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SaveHolidayImportBatchPreview]
    @BatchCode       NVARCHAR(50),
    @SourceMode      NVARCHAR(20),       -- 'CBSL_WEB', 'INDUWARA', 'CSV', 'JSON'
    @SourceUrl       NVARCHAR(1000) = NULL,
    @SourceFileName  NVARCHAR(260)  = NULL,
    @SourceYear      INT,
    @SourceHash      NVARCHAR(128)  = NULL,
    @ItemsJson       NVARCHAR(MAX),      -- JSON array of parsed holiday items
    @BSPUserID       NVARCHAR(100),
    @IPAddress       VARCHAR(50)    = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- 1. Validate Inputs
    SET @BatchCode = LTRIM(RTRIM(ISNULL(@BatchCode, '')));
    SET @SourceMode = UPPER(LTRIM(RTRIM(ISNULL(@SourceMode, 'CBSL_WEB'))));
    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));

    IF @BatchCode = ''
    BEGIN
        DECLARE @Prefix NVARCHAR(10) = CASE 
            WHEN @SourceMode = 'INDUWARA' THEN N'IND-'
            WHEN @SourceMode = 'CSV' THEN N'CSV-'
            WHEN @SourceMode = 'JSON' THEN N'JSON-'
            ELSE N'CBSL-'
        END;
        SET @BatchCode = @Prefix + CAST(@SourceYear AS NVARCHAR(10)) + N'-' + CONVERT(NVARCHAR(20), GETDATE(), 112) + REPLACE(CONVERT(NVARCHAR(20), GETDATE(), 108), ':', '');
    END

    IF @SourceYear < 2000 OR @SourceYear > 2100
    BEGIN
        THROW 54040, 'SourceYear must be a valid four-digit calendar year (2000-2100).', 1;
    END

    IF @BSPUserID = ''
    BEGIN
        THROW 54041, 'User context (BSPUserID) is required.', 1;
    END

    IF @ItemsJson IS NULL OR ISJSON(@ItemsJson) = 0
    BEGIN
        THROW 54042, 'ItemsJson must be a valid JSON array.', 1;
    END

    -- 2. Parse Items into Staging Temp Table
    CREATE TABLE #ParsedItems (
        [RowIndex]               INT IDENTITY(1,1),
        [RawDate]                NVARCHAR(100),
        [NormalizedDate]         DATE,
        [RawHolidayName]         NVARCHAR(300),
        [NormalizedHolidayName]  NVARCHAR(200),
        [RawClassification]      NVARCHAR(50),
        [IsBankHoliday]          BIT,
        [IsPublicHoliday]        BIT,
        [IsMercantileHoliday]    BIT,
        [DayOfWeekName]          NVARCHAR(20),
        [IsWeekend]              BIT,
        [ExternalKey]            NVARCHAR(300),
        [ItemStatus]             NVARCHAR(30),
        [StatusReason]           NVARCHAR(500),
        [MatchedHolidayID]       INT,
        [SelectedAction]         NVARCHAR(20),
        [IsSelected]             BIT
    );

    INSERT INTO #ParsedItems (
        [RawDate],
        [NormalizedDate],
        [RawHolidayName],
        [NormalizedHolidayName],
        [RawClassification],
        [IsBankHoliday],
        [IsPublicHoliday],
        [IsMercantileHoliday],
        [DayOfWeekName],
        [IsWeekend],
        [ExternalKey],
        [ItemStatus],
        [StatusReason],
        [MatchedHolidayID],
        [SelectedAction],
        [IsSelected]
    )
    SELECT
        LTRIM(RTRIM(JSON_VALUE(value, '$.rawDate'))),
        TRY_CONVERT(DATE, JSON_VALUE(value, '$.normalizedDate')),
        LTRIM(RTRIM(JSON_VALUE(value, '$.rawHolidayName'))),
        LTRIM(RTRIM(JSON_VALUE(value, '$.normalizedHolidayName'))),
        LTRIM(RTRIM(JSON_VALUE(value, '$.rawClassification'))),
        ISNULL(TRY_CONVERT(BIT, JSON_VALUE(value, '$.isBankHoliday')), 0),
        ISNULL(TRY_CONVERT(BIT, JSON_VALUE(value, '$.isPublicHoliday')), 0),
        ISNULL(TRY_CONVERT(BIT, JSON_VALUE(value, '$.isMercantileHoliday')), 0),
        LTRIM(RTRIM(JSON_VALUE(value, '$.dayOfWeekName'))),
        -- Deterministic weekend calculation independent of @@DATEFIRST:
        CASE 
            WHEN TRY_CONVERT(DATE, JSON_VALUE(value, '$.normalizedDate')) IS NOT NULL 
                 AND ((DATEPART(weekday, TRY_CONVERT(DATE, JSON_VALUE(value, '$.normalizedDate'))) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 1
            ELSE ISNULL(TRY_CONVERT(BIT, JSON_VALUE(value, '$.isWeekend')), 0)
        END,
        LTRIM(RTRIM(JSON_VALUE(value, '$.externalKey'))),
        'NEW',
        NULL,
        NULL,
        'IMPORT',
        1
    FROM OPENJSON(@ItemsJson);

    -- 3. Evaluate Status & Detect Conflicts
    ;WITH DateCounts AS (
        SELECT 
            NormalizedDate, 
            COUNT(*) AS DateCount 
        FROM #ParsedItems 
        WHERE NormalizedDate IS NOT NULL 
          AND IsWeekend = 0
          AND ((DATEPART(weekday, NormalizedDate) + @@DATEFIRST - 1) % 7) NOT IN (0, 6)
        GROUP BY NormalizedDate
    )
    UPDATE p
    SET 
        p.ItemStatus = CASE 
            WHEN p.NormalizedDate IS NULL THEN 'INVALID'
            WHEN YEAR(p.NormalizedDate) <> @SourceYear THEN 'INVALID'
            WHEN p.NormalizedHolidayName IS NULL OR p.NormalizedHolidayName = '' THEN 'INVALID'
            WHEN p.IsWeekend = 1 OR ((DATEPART(weekday, p.NormalizedDate) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 'WEEKEND_INFORMATIONAL'
            WHEN dc.DateCount > 1 THEN 'MERGE_REQUIRED'
            WHEN ex.HolidayID IS NULL THEN 'NEW'
            WHEN ex.IsRecurring = 1 OR ex.IsHalfDay = 1 THEN 'DATE_CONFLICT'
            WHEN ex.IsManuallyModified = 1 OR ex.SourceType = 'MANUAL' THEN 'MANUAL_CONFLICT'
            WHEN ex.HolidayName = p.NormalizedHolidayName 
                 AND ISNULL(ex.IsBankHoliday, 0) = p.IsBankHoliday 
                 AND ISNULL(ex.IsPublicHoliday, 0) = p.IsPublicHoliday 
                 AND ISNULL(ex.IsMercantileHoliday, 0) = p.IsMercantileHoliday THEN 'EXACT_MATCH'
            ELSE 'UPDATE_AVAILABLE'
        END,
        p.StatusReason = CASE 
            WHEN p.NormalizedDate IS NULL THEN N'Missing or invalid date format.'
            WHEN YEAR(p.NormalizedDate) <> @SourceYear THEN N'Holiday date year does not match selected import year (' + CAST(@SourceYear AS NVARCHAR(10)) + N').'
            WHEN p.NormalizedHolidayName IS NULL OR p.NormalizedHolidayName = '' THEN N'Holiday name is required.'
            WHEN p.IsWeekend = 1 OR ((DATEPART(weekday, p.NormalizedDate) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN N'Falls on Saturday/Sunday (non-working per organizational weekly policy).'
            WHEN dc.DateCount > 1 THEN N'Multiple holidays occur on this date in the import batch. They will be merged into a single operational record.'
            WHEN ex.HolidayID IS NULL THEN N'New holiday to be created.'
            WHEN ex.IsRecurring = 1 THEN N'An active recurring holiday already exists for this date. Manual review required.'
            WHEN ex.IsHalfDay = 1 THEN N'An active half-day holiday already exists for this date. Manual review required.'
            WHEN ex.IsManuallyModified = 1 OR ex.SourceType = 'MANUAL' THEN N'Holiday was manually created or customized by HR. Overwrite prevented by default.'
            WHEN ex.HolidayName = p.NormalizedHolidayName 
                 AND ISNULL(ex.IsBankHoliday, 0) = p.IsBankHoliday 
                 AND ISNULL(ex.IsPublicHoliday, 0) = p.IsPublicHoliday 
                 AND ISNULL(ex.IsMercantileHoliday, 0) = p.IsMercantileHoliday THEN N'Identical holiday already active in database.'
            ELSE CASE 
                WHEN @SourceMode = 'INDUWARA' THEN N'Updated name or classification flags available from Induwara.'
                WHEN @SourceMode = 'CSV' OR @SourceMode = 'JSON' THEN N'Updated name or classification flags available from file.'
                ELSE N'Updated name or classification flags available from CBSL.'
            END
        END,
        p.MatchedHolidayID = ex.HolidayID,
        p.SelectedAction = CASE 
            WHEN p.NormalizedDate IS NULL 
                 OR YEAR(p.NormalizedDate) <> @SourceYear 
                 OR p.NormalizedHolidayName IS NULL 
                 OR p.NormalizedHolidayName = '' THEN 'SKIP'
            WHEN p.IsWeekend = 1 OR ((DATEPART(weekday, p.NormalizedDate) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 'SKIP'
            WHEN dc.DateCount > 1 THEN 'MERGE'
            WHEN ex.HolidayID IS NULL THEN 'IMPORT'
            WHEN ex.IsRecurring = 1 OR ex.IsHalfDay = 1 THEN 'SKIP'
            WHEN ex.IsManuallyModified = 1 OR ex.SourceType = 'MANUAL' THEN 'SKIP'
            WHEN ex.HolidayName = p.NormalizedHolidayName 
                 AND ISNULL(ex.IsBankHoliday, 0) = p.IsBankHoliday 
                 AND ISNULL(ex.IsPublicHoliday, 0) = p.IsPublicHoliday 
                 AND ISNULL(ex.IsMercantileHoliday, 0) = p.IsMercantileHoliday THEN 'SKIP'
            ELSE 'OVERWRITE'
        END,
        p.IsSelected = CASE 
            WHEN p.NormalizedDate IS NULL 
                 OR YEAR(p.NormalizedDate) <> @SourceYear 
                 OR p.NormalizedHolidayName IS NULL 
                 OR p.NormalizedHolidayName = '' THEN 0
            WHEN p.IsWeekend = 1 OR ((DATEPART(weekday, p.NormalizedDate) + @@DATEFIRST - 1) % 7) IN (0, 6) THEN 0
            WHEN ex.HolidayName = p.NormalizedHolidayName 
                 AND ISNULL(ex.IsBankHoliday, 0) = p.IsBankHoliday 
                 AND ISNULL(ex.IsPublicHoliday, 0) = p.IsPublicHoliday 
                 AND ISNULL(ex.IsMercantileHoliday, 0) = p.IsMercantileHoliday THEN 0
            WHEN ex.IsManuallyModified = 1 OR ex.SourceType = 'MANUAL' THEN 0
            WHEN ex.IsRecurring = 1 OR ex.IsHalfDay = 1 THEN 0
            ELSE 1
        END
    FROM #ParsedItems p
    LEFT JOIN DateCounts dc ON p.NormalizedDate = dc.NormalizedDate
    LEFT JOIN [dbo].[GP_Holidays] ex 
        ON ex.[HolidayDate] = p.[NormalizedDate] 
       AND ex.[IsActive] = 1;

    -- 4. Calculate Summary Counts
    DECLARE @TotalCount       INT = (SELECT COUNT(*) FROM #ParsedItems);
    DECLARE @NewCount         INT = (SELECT COUNT(*) FROM #ParsedItems WHERE ItemStatus = 'NEW');
    DECLARE @ExactMatchCount  INT = (SELECT COUNT(*) FROM #ParsedItems WHERE ItemStatus = 'EXACT_MATCH');
    DECLARE @UpdateCount      INT = (SELECT COUNT(*) FROM #ParsedItems WHERE ItemStatus = 'UPDATE_AVAILABLE');
    DECLARE @ConflictCount    INT = (SELECT COUNT(*) FROM #ParsedItems WHERE ItemStatus IN ('MANUAL_CONFLICT', 'DATE_CONFLICT'));
    -- MergedCount counts distinct merged calendar dates:
    DECLARE @MergedCount      INT = (SELECT COUNT(DISTINCT NormalizedDate) FROM #ParsedItems WHERE ItemStatus = 'MERGE_REQUIRED');
    DECLARE @WeekendCount     INT = (SELECT COUNT(*) FROM #ParsedItems WHERE ItemStatus = 'WEEKEND_INFORMATIONAL');
    DECLARE @InvalidCount     INT = (SELECT COUNT(*) FROM #ParsedItems WHERE ItemStatus = 'INVALID');

    DECLARE @BatchID BIGINT;

    -- 5. Insert Batch Header & Items Transactionally
    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [dbo].[GP_HolidayImportBatches] (
            [BatchCode],
            [SourceMode],
            [SourceUrl],
            [SourceFileName],
            [SourceYear],
            [SourceHash],
            [Status],
            [TotalCount],
            [NewCount],
            [ExactMatchCount],
            [UpdateCount],
            [ConflictCount],
            [MergedCount],
            [WeekendCount],
            [InvalidCount],
            [InsertedCount],
            [UpdatedCount],
            [SkippedCount],
            [ExecutionNotes],
            [CreatedDate],
            [CreatedBy]
        )
        VALUES (
            @BatchCode,
            @SourceMode,
            @SourceUrl,
            @SourceFileName,
            @SourceYear,
            @SourceHash,
            'PREVIEWED',
            @TotalCount,
            @NewCount,
            @ExactMatchCount,
            @UpdateCount,
            @ConflictCount,
            @MergedCount,
            @WeekendCount,
            @InvalidCount,
            0,
            0,
            0,
            NULL,
            GETDATE(),
            @BSPUserID
        );

        SET @BatchID = SCOPE_IDENTITY();

        INSERT INTO [dbo].[GP_HolidayImportItems] (
            [BatchID],
            [RawDate],
            [NormalizedDate],
            [RawHolidayName],
            [NormalizedHolidayName],
            [RawClassification],
            [IsBankHoliday],
            [IsPublicHoliday],
            [IsMercantileHoliday],
            [DayOfWeekName],
            [IsWeekend],
            [ExternalKey],
            [ItemStatus],
            [StatusReason],
            [MatchedHolidayID],
            [SelectedAction],
            [IsSelected],
            [ExecutionResult],
            [ErrorMessage],
            [CreatedDate]
        )
        SELECT
            @BatchID,
            [RawDate],
            [NormalizedDate],
            [RawHolidayName],
            [NormalizedHolidayName],
            [RawClassification],
            [IsBankHoliday],
            [IsPublicHoliday],
            [IsMercantileHoliday],
            [DayOfWeekName],
            [IsWeekend],
            [ExternalKey],
            [ItemStatus],
            [StatusReason],
            [MatchedHolidayID],
            [SelectedAction],
            [IsSelected],
            NULL,
            NULL,
            GETDATE()
        FROM #ParsedItems
        ORDER BY [RowIndex];

        -- Audit Log
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @SourceLabel NVARCHAR(50) = CASE 
                WHEN @SourceMode = 'INDUWARA' THEN N'Induwara'
                WHEN @SourceMode = 'CSV' THEN N'CSV file'
                WHEN @SourceMode = 'JSON' THEN N'JSON file'
                ELSE N'CBSL'
            END;

            DECLARE @AuditNarration NVARCHAR(MAX) = N'Generated ' + @SourceLabel + N' holiday import preview for year ' 
                + CAST(@SourceYear AS NVARCHAR(10)) + N' (Batch: ' + @BatchCode + N'). Total: ' 
                + CAST(@TotalCount AS NVARCHAR(10)) + N', New: ' + CAST(@NewCount AS NVARCHAR(10)) 
                + N', Updates: ' + CAST(@UpdateCount AS NVARCHAR(10)) + N', Merged Dates: ' + CAST(@MergedCount AS NVARCHAR(10))
                + N', Weekend Informational: ' + CAST(@WeekendCount AS NVARCHAR(10))
                + N', Conflicts: ' + CAST(@ConflictCount AS NVARCHAR(10));

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_HolidayImportBatches',
                @RecordId   = @BatchID,
                @ActionType = 'HOLIDAY_IMPORT_PREVIEW',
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

    -- 6. Return Result Sets: Result 1 = Batch Summary, Result 2 = Item Details
    SELECT 
        b.[BatchID],
        b.[BatchCode],
        b.[SourceMode],
        b.[SourceUrl],
        b.[SourceFileName],
        b.[SourceYear],
        b.[SourceHash],
        b.[Status],
        b.[TotalCount],
        b.[NewCount],
        b.[ExactMatchCount],
        b.[UpdateCount],
        b.[ConflictCount],
        b.[MergedCount],
        b.[WeekendCount],
        b.[InvalidCount],
        b.[InsertedCount],
        b.[UpdatedCount],
        b.[SkippedCount],
        b.[CreatedDate],
        b.[CreatedBy]
    FROM [dbo].[GP_HolidayImportBatches] b
    WHERE b.[BatchID] = @BatchID;

    SELECT
        i.[ItemID],
        i.[BatchID],
        i.[RawDate],
        i.[NormalizedDate],
        i.[RawHolidayName],
        i.[NormalizedHolidayName],
        i.[RawClassification],
        i.[IsBankHoliday],
        i.[IsPublicHoliday],
        i.[IsMercantileHoliday],
        i.[DayOfWeekName],
        i.[IsWeekend],
        i.[ExternalKey],
        i.[ItemStatus],
        i.[StatusReason],
        i.[MatchedHolidayID],
        i.[SelectedAction],
        i.[IsSelected],
        i.[ExecutionResult],
        i.[ErrorMessage],
        i.[CreatedDate],
        ex.[HolidayName] AS [ExistingHolidayName],
        ex.[HolidayType] AS [ExistingHolidayType],
        ex.[IsBankHoliday] AS [ExistingIsBankHoliday],
        ex.[IsPublicHoliday] AS [ExistingIsPublicHoliday],
        ex.[IsMercantileHoliday] AS [ExistingIsMercantileHoliday],
        ex.[SourceType] AS [ExistingSourceType],
        ex.[IsManuallyModified] AS [ExistingIsManuallyModified]
    FROM [dbo].[GP_HolidayImportItems] i
    LEFT JOIN [dbo].[GP_Holidays] ex ON i.[MatchedHolidayID] = ex.[HolidayID]
    WHERE i.[BatchID] = @BatchID
    ORDER BY i.[NormalizedDate] ASC, i.[ItemID] ASC;
END
GO
PRINT '  + Created procedure: dbo.SaveHolidayImportBatchPreview';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.ConfirmHolidayImportBatch
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ConfirmHolidayImportBatch]
    @BatchID        BIGINT,
    @DecisionsJson  NVARCHAR(MAX) = NULL, -- Optional override array of [{itemId, selectedAction, isSelected}]
    @BSPUserID      NVARCHAR(100),
    @IPAddress      VARCHAR(50)    = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- 1. Validate Batch Exists
    IF @BatchID IS NULL OR @BatchID <= 0
    BEGIN
        THROW 54043, 'Valid BatchID is required.', 1;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));
    IF @BSPUserID = ''
    BEGIN
        THROW 54044, 'User context (BSPUserID) is required.', 1;
    END

    DECLARE @BatchStatus NVARCHAR(20);
    DECLARE @SourceMode NVARCHAR(20);
    DECLARE @SourceYear INT;
    DECLARE @SourceUrl NVARCHAR(1000);
    DECLARE @SourceHash NVARCHAR(128);
    DECLARE @BatchCode NVARCHAR(50);

    SELECT 
        @BatchStatus = [Status],
        @SourceMode = [SourceMode],
        @SourceYear = [SourceYear],
        @SourceUrl = [SourceUrl],
        @SourceHash = [SourceHash],
        @BatchCode = [BatchCode]
    FROM [dbo].[GP_HolidayImportBatches]
    WHERE [BatchID] = @BatchID;

    IF @BatchStatus IS NULL
    BEGIN
        THROW 54045, 'Holiday import batch not found.', 1;
    END

    IF @BatchStatus <> 'PREVIEWED'
    BEGIN
        DECLARE @StatusMsg NVARCHAR(200) = N'Only batches in ''PREVIEWED'' status can be confirmed. Current status: ' + ISNULL(@BatchStatus, N'UNKNOWN');
        THROW 54046, @StatusMsg, 1;
    END

    -- Validate DecisionsJson actions if supplied
    IF @DecisionsJson IS NOT NULL AND ISJSON(@DecisionsJson) = 1
    BEGIN
        IF EXISTS (
            SELECT 1 
            FROM OPENJSON(@DecisionsJson) WITH (
                [selectedAction] NVARCHAR(50) '$.selectedAction'
            )
            WHERE UPPER(LTRIM(RTRIM(ISNULL([selectedAction], '')))) NOT IN ('IMPORT', 'OVERWRITE', 'MERGE', 'SKIP')
        )
        BEGIN
            THROW 54048, 'Invalid selectedAction in decisions. Allowed values: IMPORT, OVERWRITE, MERGE, SKIP.', 1;
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- 2. Apply Custom Decisions if provided
        IF @DecisionsJson IS NOT NULL AND ISJSON(@DecisionsJson) = 1
        BEGIN
            UPDATE itm
            SET itm.[SelectedAction] = UPPER(LTRIM(RTRIM(dec.[selectedAction]))),
                itm.[IsSelected]     = dec.[isSelected]
            FROM [dbo].[GP_HolidayImportItems] itm
            JOIN OPENJSON(@DecisionsJson) WITH (
                [itemId]         BIGINT       '$.itemId',
                [selectedAction] NVARCHAR(20) '$.selectedAction',
                [isSelected]     BIT          '$.isSelected'
            ) dec ON itm.[ItemID] = dec.[itemId]
            WHERE itm.[BatchID] = @BatchID;
        END

        -- 3. Mark skipped items
        UPDATE [dbo].[GP_HolidayImportItems]
        SET [ExecutionResult] = 'SKIPPED',
            [ErrorMessage]    = CASE 
                WHEN [ItemStatus] = 'INVALID' THEN N'Item was marked INVALID during preview.'
                WHEN [SelectedAction] = 'SKIP' THEN N'Skipped by user decision.'
                ELSE N'Excluded from import selection.'
            END
        WHERE [BatchID] = @BatchID
          AND ([IsSelected] = 0 OR [SelectedAction] = 'SKIP' OR [ItemStatus] = 'INVALID');

        -- 4. Target source metadata and description
        DECLARE @TargetSourceType NVARCHAR(20) = CASE 
            WHEN @SourceMode = 'INDUWARA' THEN N'INDUWARA'
            WHEN @SourceMode = 'CSV' THEN N'CSV'
            WHEN @SourceMode = 'JSON' THEN N'JSON'
            ELSE N'CBSL'
        END;

        DECLARE @SourceDescription NVARCHAR(200) = CASE 
            WHEN @SourceMode = 'INDUWARA' THEN N'Induwara Sri Lanka Gazetted Holidays ' + CAST(@SourceYear AS NVARCHAR(10))
            WHEN @SourceMode = 'CSV' THEN N'Imported Holiday Data (CSV) ' + CAST(@SourceYear AS NVARCHAR(10))
            WHEN @SourceMode = 'JSON' THEN N'Imported Holiday Data (JSON) ' + CAST(@SourceYear AS NVARCHAR(10))
            ELSE N'CBSL Sri Lanka Bank & Public Holidays ' + CAST(@SourceYear AS NVARCHAR(10))
        END;

        -- Identify distinct non-skipped dates to process
        CREATE TABLE #DatesToProcess (
            [NormalizedDate] DATE PRIMARY KEY,
            [ItemCount]      INT,
            [Action]         NVARCHAR(20)
        );

        INSERT INTO #DatesToProcess ([NormalizedDate], [ItemCount], [Action])
        SELECT 
            [NormalizedDate],
            COUNT(*),
            MAX([SelectedAction])
        FROM [dbo].[GP_HolidayImportItems]
        WHERE [BatchID] = @BatchID
          AND [IsSelected] = 1
          AND [SelectedAction] IN ('IMPORT', 'OVERWRITE', 'MERGE')
          AND [NormalizedDate] IS NOT NULL
        GROUP BY [NormalizedDate];

        -- 5. Concurrency Protection & Live Revalidation:
        -- Acquire update locks on active GP_Holidays rows matching target dates
        CREATE TABLE #LockedHolidays (
            [HolidayID]          INT,
            [HolidayDate]        DATE,
            [HolidayName]        NVARCHAR(200),
            [IsActive]           BIT,
            [IsRecurring]        BIT,
            [IsHalfDay]          BIT,
            [IsManuallyModified] BIT,
            [SourceType]         NVARCHAR(20)
        );

        INSERT INTO #LockedHolidays (
            [HolidayID],
            [HolidayDate],
            [HolidayName],
            [IsActive],
            [IsRecurring],
            [IsHalfDay],
            [IsManuallyModified],
            [SourceType]
        )
        SELECT 
            [HolidayID],
            [HolidayDate],
            [HolidayName],
            [IsActive],
            [IsRecurring],
            [IsHalfDay],
            [IsManuallyModified],
            [SourceType]
        FROM [dbo].[GP_Holidays] WITH (UPDLOCK, HOLDLOCK)
        WHERE [HolidayDate] IN (SELECT [NormalizedDate] FROM #DatesToProcess)
          AND [IsActive] = 1;

        -- 6. Process each date in the batch
        DECLARE @CurDate DATE;
        DECLARE @CurCount INT;
        DECLARE @CurAction NVARCHAR(20);

        DECLARE date_cursor CURSOR LOCAL FAST_FORWARD FOR
            SELECT [NormalizedDate], [ItemCount], [Action] FROM #DatesToProcess;

        OPEN date_cursor;
        FETCH NEXT FROM date_cursor INTO @CurDate, @CurCount, @CurAction;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            DECLARE @LiveHolidayID INT = NULL;
            DECLARE @LiveIsRecurring BIT = 0;
            DECLARE @LiveIsHalfDay BIT = 0;
            DECLARE @LiveIsManual BIT = 0;
            DECLARE @LiveSourceType NVARCHAR(20) = NULL;

            SELECT 
                @LiveHolidayID          = [HolidayID],
                @LiveIsRecurring        = [IsRecurring],
                @LiveIsHalfDay          = [IsHalfDay],
                @LiveIsManual           = [IsManuallyModified],
                @LiveSourceType         = [SourceType]
            FROM #LockedHolidays
            WHERE [HolidayDate] = @CurDate;

            -- Combine Distinct Names deterministically
            DECLARE @MergedName NVARCHAR(200);
            SELECT @MergedName = SUBSTRING(STRING_AGG([DistinctName], ' / '), 1, 200)
            FROM (
                SELECT DISTINCT [NormalizedHolidayName] AS [DistinctName]
                FROM [dbo].[GP_HolidayImportItems]
                WHERE [BatchID] = @BatchID
                  AND [NormalizedDate] = @CurDate
                  AND [IsSelected] = 1
                  AND [SelectedAction] IN ('IMPORT', 'OVERWRITE', 'MERGE')
            ) dn;

            DECLARE @MergedIsBank BIT;
            DECLARE @MergedIsPublic BIT;
            DECLARE @MergedIsMercantile BIT;
            DECLARE @MergedType NVARCHAR(50);
            DECLARE @MergedKey NVARCHAR(300);
            DECLARE @HolidayCode NVARCHAR(50);

            SELECT 
                @MergedIsBank       = MAX(CAST([IsBankHoliday] AS INT)),
                @MergedIsPublic     = MAX(CAST([IsPublicHoliday] AS INT)),
                @MergedIsMercantile = MAX(CAST([IsMercantileHoliday] AS INT)),
                @MergedKey          = @TargetSourceType + N':' + CAST(@SourceYear AS NVARCHAR(10)) + N':' + CONVERT(NVARCHAR(10), @CurDate, 120)
            FROM [dbo].[GP_HolidayImportItems]
            WHERE [BatchID] = @BatchID
              AND [NormalizedDate] = @CurDate
              AND [IsSelected] = 1
              AND [SelectedAction] IN ('IMPORT', 'OVERWRITE', 'MERGE');

            -- Determine primary HolidayType
            IF @MergedIsPublic = 1
                SET @MergedType = N'PUBLIC';
            ELSE IF @MergedIsMercantile = 1
                SET @MergedType = N'MERCANTILE';
            ELSE IF @MergedIsBank = 1
                SET @MergedType = N'BANK';
            ELSE
                SET @MergedType = N'PUBLIC';

            -- ----------------------------------------------------------------
            -- ACTION 1: IMPORT (Strict Insert Only)
            -- ----------------------------------------------------------------
            IF @CurAction = 'IMPORT'
            BEGIN
                IF @LiveHolidayID IS NOT NULL
                BEGIN
                    -- A holiday already exists! IMPORT must NEVER overwrite!
                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [ExecutionResult]  = 'SKIPPED',
                        [ErrorMessage]     = N'An active holiday already exists on this date. Insert skipped to prevent accidental overwrite.',
                        [MatchedHolidayID] = @LiveHolidayID
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'IMPORT';
                END
                ELSE
                BEGIN
                    SET @HolidayCode = N'HOL-' + CONVERT(VARCHAR(8), @CurDate, 112);
                    IF EXISTS (SELECT 1 FROM [dbo].[GP_Holidays] WHERE [HolidayCode] = @HolidayCode AND [IsActive] = 1)
                    BEGIN
                        SET @HolidayCode = N'HOL-' + CONVERT(VARCHAR(8), @CurDate, 112) + N'-' + CAST(@BatchID AS NVARCHAR(10));
                    END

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
                        [SourceUrl],
                        [ExternalKey],
                        [SourceYear],
                        [SourceHash],
                        [LastImportedDate],
                        [ImportBatchID],
                        [IsManuallyModified]
                    )
                    VALUES (
                        @HolidayCode,
                        @MergedName,
                        @CurDate,
                        @MergedType,
                        @SourceDescription,
                        0,
                        NULL,
                        0,
                        YEAR(@CurDate),
                        1,
                        GETDATE(),
                        @BSPUserID,
                        NULL,
                        NULL,
                        @MergedIsBank,
                        @MergedIsPublic,
                        @MergedIsMercantile,
                        @TargetSourceType,
                        @SourceUrl,
                        @MergedKey,
                        @SourceYear,
                        @SourceHash,
                        GETDATE(),
                        @BatchID,
                        0
                    );

                    SET @LiveHolidayID = SCOPE_IDENTITY();

                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [MatchedHolidayID] = @LiveHolidayID,
                        [ExecutionResult]  = 'INSERTED',
                        [ErrorMessage]     = NULL
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'IMPORT';

                    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
                    BEGIN
                        DECLARE @InsNarration NVARCHAR(MAX) = @TargetSourceType + N' Import inserted holiday: ''' + @MergedName + N''' on ' + CONVERT(NVARCHAR(10), @CurDate, 120);
                        DECLARE @InsAction VARCHAR(50) = @TargetSourceType + '_HOLIDAY_INSERTED';

                        EXEC [dbo].[usp_InsertAuditTrail]
                            @TableName  = N'GP_Holidays',
                            @RecordId   = @LiveHolidayID,
                            @ActionType = @InsAction,
                            @Module     = N'Human Resources',
                            @Narration  = @InsNarration,
                            @UserId     = @BSPUserID,
                            @IPAddress  = @IPAddress;
                    END
                END
            END

            -- ----------------------------------------------------------------
            -- ACTION 2: OVERWRITE (Strict Explicit Update Only)
            -- ----------------------------------------------------------------
            ELSE IF @CurAction = 'OVERWRITE'
            BEGIN
                IF @LiveHolidayID IS NULL
                BEGIN
                    -- Target holiday for overwrite no longer exists!
                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [ExecutionResult] = 'SKIPPED',
                        [ErrorMessage]    = N'Target holiday for overwrite does not exist in active database. Skipped.'
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'OVERWRITE';
                END
                ELSE IF @LiveIsRecurring = 1 OR @LiveIsHalfDay = 1
                BEGIN
                    -- Recurring or Half-day holiday conflict!
                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [ExecutionResult]  = 'SKIPPED',
                        [ErrorMessage]     = N'Cannot overwrite active recurring or half-day holiday. Manual review required.',
                        [MatchedHolidayID] = @LiveHolidayID
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'OVERWRITE';
                END
                ELSE
                BEGIN
                    -- Perform authorized overwrite
                    UPDATE [dbo].[GP_Holidays]
                    SET [HolidayName]         = @MergedName,
                        [HolidayType]         = @MergedType,
                        [Description]         = @SourceDescription,
                        [IsBankHoliday]       = @MergedIsBank,
                        [IsPublicHoliday]     = @MergedIsPublic,
                        [IsMercantileHoliday] = @MergedIsMercantile,
                        [SourceType]          = @TargetSourceType,
                        [SourceUrl]           = @SourceUrl, -- Correctly update SourceUrl
                        [ExternalKey]         = @MergedKey,
                        [SourceYear]          = @SourceYear,
                        [SourceHash]          = @SourceHash,
                        [LastImportedDate]    = GETDATE(),
                        [ImportBatchID]       = @BatchID,
                        [IsManuallyModified]  = 0,
                        [UpdatedDate]         = GETDATE(),
                        [UpdatedBy]           = @BSPUserID
                    WHERE [HolidayID] = @LiveHolidayID;

                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [MatchedHolidayID] = @LiveHolidayID,
                        [ExecutionResult]  = 'UPDATED',
                        [ErrorMessage]     = NULL
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'OVERWRITE';

                    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
                    BEGIN
                        DECLARE @UpdNarration NVARCHAR(MAX) = @TargetSourceType + N' Import updated holiday ID ' + CAST(@LiveHolidayID AS NVARCHAR(10)) + N': ''' + @MergedName + N''' on ' + CONVERT(NVARCHAR(10), @CurDate, 120);
                        DECLARE @UpdAction VARCHAR(50) = @TargetSourceType + '_HOLIDAY_UPDATED';

                        EXEC [dbo].[usp_InsertAuditTrail]
                            @TableName  = N'GP_Holidays',
                            @RecordId   = @LiveHolidayID,
                            @ActionType = @UpdAction,
                            @Module     = N'Human Resources',
                            @Narration  = @UpdNarration,
                            @UserId     = @BSPUserID,
                            @IPAddress  = @IPAddress;
                    END
                END
            END

            -- ----------------------------------------------------------------
            -- ACTION 3: MERGE (Multi-Holiday Same-Date Combination)
            -- ----------------------------------------------------------------
            ELSE IF @CurAction = 'MERGE'
            BEGIN
                IF @LiveHolidayID IS NOT NULL
                BEGIN
                    -- Update existing record with merged data
                    UPDATE [dbo].[GP_Holidays]
                    SET [HolidayName]         = @MergedName,
                        [HolidayType]         = @MergedType,
                        [Description]         = @SourceDescription,
                        [IsBankHoliday]       = @MergedIsBank,
                        [IsPublicHoliday]     = @MergedIsPublic,
                        [IsMercantileHoliday] = @MergedIsMercantile,
                        [SourceType]          = @TargetSourceType,
                        [SourceUrl]           = @SourceUrl,
                        [ExternalKey]         = @MergedKey,
                        [SourceYear]          = @SourceYear,
                        [SourceHash]          = @SourceHash,
                        [LastImportedDate]    = GETDATE(),
                        [ImportBatchID]       = @BatchID,
                        [IsManuallyModified]  = 0,
                        [UpdatedDate]         = GETDATE(),
                        [UpdatedBy]           = @BSPUserID
                    WHERE [HolidayID] = @LiveHolidayID;

                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [MatchedHolidayID] = @LiveHolidayID,
                        [ExecutionResult]  = 'MERGED',
                        [ErrorMessage]     = NULL
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'MERGE';

                    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
                    BEGIN
                        DECLARE @MrgUpdNarration NVARCHAR(MAX) = @TargetSourceType + N' Import merged and updated holiday ID ' + CAST(@LiveHolidayID AS NVARCHAR(10)) + N': ''' + @MergedName + N''' on ' + CONVERT(NVARCHAR(10), @CurDate, 120);
                        DECLARE @MrgUpdAction VARCHAR(50) = @TargetSourceType + '_HOLIDAY_MERGED';

                        EXEC [dbo].[usp_InsertAuditTrail]
                            @TableName  = N'GP_Holidays',
                            @RecordId   = @LiveHolidayID,
                            @ActionType = @MrgUpdAction,
                            @Module     = N'Human Resources',
                            @Narration  = @MrgUpdNarration,
                            @UserId     = @BSPUserID,
                            @IPAddress  = @IPAddress;
                    END
                END
                ELSE
                BEGIN
                    -- Insert single new merged operational record
                    SET @HolidayCode = N'HOL-' + CONVERT(VARCHAR(8), @CurDate, 112);
                    IF EXISTS (SELECT 1 FROM [dbo].[GP_Holidays] WHERE [HolidayCode] = @HolidayCode AND [IsActive] = 1)
                    BEGIN
                        SET @HolidayCode = N'HOL-' + CONVERT(VARCHAR(8), @CurDate, 112) + N'-' + CAST(@BatchID AS NVARCHAR(10));
                    END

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
                        [SourceUrl],
                        [ExternalKey],
                        [SourceYear],
                        [SourceHash],
                        [LastImportedDate],
                        [ImportBatchID],
                        [IsManuallyModified]
                    )
                    VALUES (
                        @HolidayCode,
                        @MergedName,
                        @CurDate,
                        @MergedType,
                        @SourceDescription,
                        0,
                        NULL,
                        0,
                        YEAR(@CurDate),
                        1,
                        GETDATE(),
                        @BSPUserID,
                        NULL,
                        NULL,
                        @MergedIsBank,
                        @MergedIsPublic,
                        @MergedIsMercantile,
                        @TargetSourceType,
                        @SourceUrl,
                        @MergedKey,
                        @SourceYear,
                        @SourceHash,
                        GETDATE(),
                        @BatchID,
                        0
                    );

                    SET @LiveHolidayID = SCOPE_IDENTITY();

                    UPDATE [dbo].[GP_HolidayImportItems]
                    SET [MatchedHolidayID] = @LiveHolidayID,
                        [ExecutionResult]  = 'MERGED',
                        [ErrorMessage]     = NULL
                    WHERE [BatchID] = @BatchID
                      AND [NormalizedDate] = @CurDate
                      AND [IsSelected] = 1
                      AND [SelectedAction] = 'MERGE';

                    IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
                    BEGIN
                        DECLARE @MrgInsNarration NVARCHAR(MAX) = @TargetSourceType + N' Import merged and inserted holiday: ''' + @MergedName + N''' on ' + CONVERT(NVARCHAR(10), @CurDate, 120);
                        DECLARE @MrgInsAction VARCHAR(50) = @TargetSourceType + '_HOLIDAY_MERGED';

                        EXEC [dbo].[usp_InsertAuditTrail]
                            @TableName  = N'GP_Holidays',
                            @RecordId   = @LiveHolidayID,
                            @ActionType = @MrgInsAction,
                            @Module     = N'Human Resources',
                            @Narration  = @MrgInsNarration,
                            @UserId     = @BSPUserID,
                            @IPAddress  = @IPAddress;
                    END
                END
            END

            FETCH NEXT FROM date_cursor INTO @CurDate, @CurCount, @CurAction;
        END

        CLOSE date_cursor;
        DEALLOCATE date_cursor;

        -- 7. Calculate Final Accurate Execution Counts
        -- InsertedCount: distinct holiday records inserted
        DECLARE @InsertedFinal INT = (SELECT COUNT(DISTINCT [MatchedHolidayID]) FROM [dbo].[GP_HolidayImportItems] WHERE [BatchID] = @BatchID AND [ExecutionResult] = 'INSERTED');
        -- UpdatedCount: distinct holiday records updated
        DECLARE @UpdatedFinal  INT = (SELECT COUNT(DISTINCT [MatchedHolidayID]) FROM [dbo].[GP_HolidayImportItems] WHERE [BatchID] = @BatchID AND [ExecutionResult] = 'UPDATED');
        -- MergedCount: distinct calendar dates merged
        DECLARE @MergedFinal   INT = (SELECT COUNT(DISTINCT [NormalizedDate]) FROM [dbo].[GP_HolidayImportItems] WHERE [BatchID] = @BatchID AND [ExecutionResult] = 'MERGED');
        -- SkippedCount: items skipped or conflicted
        DECLARE @SkippedFinal  INT = (SELECT COUNT(*) FROM [dbo].[GP_HolidayImportItems] WHERE [BatchID] = @BatchID AND [ExecutionResult] IN ('SKIPPED', 'CONFLICT'));

        -- 8. Update Batch Header
        UPDATE [dbo].[GP_HolidayImportBatches]
        SET [Status]         = 'CONFIRMED',
            [ConfirmedDate]  = GETDATE(),
            [ConfirmedBy]    = @BSPUserID,
            [InsertedCount]  = @InsertedFinal,
            [UpdatedCount]   = @UpdatedFinal,
            [MergedCount]    = @MergedFinal,
            [SkippedCount]   = @SkippedFinal,
            [ExecutionNotes] = N'Confirmed successfully by ' + @BSPUserID + N' on ' + CONVERT(NVARCHAR(20), GETDATE(), 120)
        WHERE [BatchID] = @BatchID;

        -- Batch confirmation audit trail
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @BatchAuditAction VARCHAR(50) = @TargetSourceType + '_IMPORT_CONFIRMED';
            DECLARE @BatchAuditNarration NVARCHAR(MAX) = N'Confirmed ' + @TargetSourceType + N' holiday import batch ID ' 
                + CAST(@BatchID AS NVARCHAR(10)) + N' (' + @BatchCode + N'). Inserted: ' 
                + CAST(@InsertedFinal AS NVARCHAR(10)) + N', Updated: ' + CAST(@UpdatedFinal AS NVARCHAR(10)) 
                + N', Merged Dates: ' + CAST(@MergedFinal AS NVARCHAR(10)) + N', Skipped/Conflict: ' + CAST(@SkippedFinal AS NVARCHAR(10));

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_HolidayImportBatches',
                @RecordId   = @BatchID,
                @ActionType = @BatchAuditAction,
                @Module     = N'Human Resources',
                @Narration  = @BatchAuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF CURSOR_STATUS('local', 'date_cursor') >= 0
        BEGIN
            CLOSE date_cursor;
            DEALLOCATE date_cursor;
        END

        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;

    -- 9. Return Final Summary
    SELECT 
        b.[BatchID],
        b.[BatchCode],
        b.[SourceMode],
        b.[SourceYear],
        b.[Status],
        b.[TotalCount],
        b.[InsertedCount],
        b.[UpdatedCount],
        b.[MergedCount],
        b.[SkippedCount],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[ConfirmedDate],
        b.[ConfirmedBy],
        @TargetSourceType + N' holiday import batch confirmed successfully.' AS [Message]
    FROM [dbo].[GP_HolidayImportBatches] b
    WHERE b.[BatchID] = @BatchID;
END
GO
PRINT '  + Created procedure: dbo.ConfirmHolidayImportBatch';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetHolidayImportHistory
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHolidayImportHistory]
    @Year       INT           = NULL,
    @Limit      INT           = 50,
    @SourceMode NVARCHAR(20)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @Limit = ISNULL(@Limit, 50);
    IF @Limit <= 0 SET @Limit = 50;

    SELECT TOP (@Limit)
        b.[BatchID],
        b.[BatchCode],
        b.[SourceMode],
        b.[SourceUrl],
        b.[SourceFileName],
        b.[SourceYear],
        b.[Status],
        b.[TotalCount],
        b.[NewCount],
        b.[ExactMatchCount],
        b.[UpdateCount],
        b.[ConflictCount],
        b.[MergedCount],
        b.[WeekendCount],
        b.[InvalidCount],
        b.[InsertedCount],
        b.[UpdatedCount],
        b.[SkippedCount],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[ConfirmedDate],
        b.[ConfirmedBy]
    FROM [dbo].[GP_HolidayImportBatches] b
    WHERE (@Year IS NULL OR b.[SourceYear] = @Year)
      AND (@SourceMode IS NULL OR b.[SourceMode] = @SourceMode)
    ORDER BY b.[CreatedDate] DESC, b.[BatchID] DESC;
END
GO
PRINT '  + Created procedure: dbo.GetHolidayImportHistory';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetHolidayImportBatchDetails
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHolidayImportBatchDetails]
    @BatchID BIGINT
AS
BEGIN
    SET NOCOUNT ON;

    IF @BatchID IS NULL OR @BatchID <= 0
    BEGIN
        THROW 54047, 'Valid BatchID is required.', 1;
    END

    -- Result Set 1: Batch Header
    SELECT 
        b.[BatchID],
        b.[BatchCode],
        b.[SourceMode],
        b.[SourceUrl],
        b.[SourceFileName],
        b.[SourceYear],
        b.[SourceHash],
        b.[Status],
        b.[TotalCount],
        b.[NewCount],
        b.[ExactMatchCount],
        b.[UpdateCount],
        b.[ConflictCount],
        b.[MergedCount],
        b.[WeekendCount],
        b.[InvalidCount],
        b.[InsertedCount],
        b.[UpdatedCount],
        b.[SkippedCount],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[ConfirmedDate],
        b.[ConfirmedBy]
    FROM [dbo].[GP_HolidayImportBatches] b
    WHERE b.[BatchID] = @BatchID;

    -- Result Set 2: Batch Items with Live and Historical Information
    SELECT
        i.[ItemID],
        i.[BatchID],
        i.[RawDate],
        i.[NormalizedDate],
        i.[RawHolidayName],
        i.[NormalizedHolidayName],
        i.[RawClassification],
        i.[IsBankHoliday],
        i.[IsPublicHoliday],
        i.[IsMercantileHoliday],
        i.[DayOfWeekName],
        i.[IsWeekend],
        i.[ExternalKey],
        i.[ItemStatus],
        i.[StatusReason],
        i.[MatchedHolidayID],
        i.[SelectedAction],
        i.[IsSelected],
        i.[ExecutionResult],
        i.[ErrorMessage],
        i.[CreatedDate],
        ex.[HolidayName] AS [ExistingHolidayName],
        ex.[HolidayType] AS [ExistingHolidayType],
        ex.[IsBankHoliday] AS [ExistingIsBankHoliday],
        ex.[IsPublicHoliday] AS [ExistingIsPublicHoliday],
        ex.[IsMercantileHoliday] AS [ExistingIsMercantileHoliday],
        ex.[SourceType] AS [ExistingSourceType],
        ex.[IsManuallyModified] AS [ExistingIsManuallyModified]
    FROM [dbo].[GP_HolidayImportItems] i
    LEFT JOIN [dbo].[GP_Holidays] ex ON i.[MatchedHolidayID] = ex.[HolidayID]
    WHERE i.[BatchID] = @BatchID
    ORDER BY i.[NormalizedDate] ASC, i.[ItemID] ASC;
END
GO
PRINT '  + Created procedure: dbo.GetHolidayImportBatchDetails';
GO

PRINT '>>> Holiday_Import_StoredProcedures.sql completed successfully.';
GO

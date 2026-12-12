-- ============================================================================
-- Script Name : Holiday_Import_Table_Setup.sql
-- Description : Schema setup for Live Sri Lankan Holiday Import and Synchronization
--               - Adds source tracking and B/P/M classification columns to dbo.GP_Holidays
--               - Creates or reconciles dbo.GP_HolidayImportBatches
--               - Creates or reconciles dbo.GP_HolidayImportItems
--               - Adds performance indexes safely and idempotently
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

PRINT '>>> [1/3] Reconciling columns on dbo.GP_Holidays for Import/Sync tracking...';

-- IsBankHoliday
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'IsBankHoliday') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [IsBankHoliday] BIT NOT NULL CONSTRAINT DF_GP_Holidays_IsBankHoliday DEFAULT 0;
    PRINT '  + Added column: IsBankHoliday';
END

-- IsPublicHoliday
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'IsPublicHoliday') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [IsPublicHoliday] BIT NOT NULL CONSTRAINT DF_GP_Holidays_IsPublicHoliday DEFAULT 0;
    PRINT '  + Added column: IsPublicHoliday';
END

-- IsMercantileHoliday
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'IsMercantileHoliday') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [IsMercantileHoliday] BIT NOT NULL CONSTRAINT DF_GP_Holidays_IsMercantileHoliday DEFAULT 0;
    PRINT '  + Added column: IsMercantileHoliday';
END

-- SourceType (e.g. 'MANUAL', 'CBSL', 'INDUWARA', 'CSV', 'JSON')
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'SourceType') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [SourceType] NVARCHAR(20) NOT NULL CONSTRAINT DF_GP_Holidays_SourceType DEFAULT 'MANUAL';
    PRINT '  + Added column: SourceType';
END

-- SourceUrl
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'SourceUrl') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [SourceUrl] NVARCHAR(1000) NULL;
    PRINT '  + Added column: SourceUrl';
END

-- ExternalKey (e.g. CBSL:2026:2026-05-01:VESAK or INDUWARA:2026:2026-05-01:MAY_DAY)
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'ExternalKey') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [ExternalKey] NVARCHAR(300) NULL;
    PRINT '  + Added column: ExternalKey';
END

-- SourceYear
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'SourceYear') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [SourceYear] INT NULL;
    PRINT '  + Added column: SourceYear';
END

-- SourceHash
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'SourceHash') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [SourceHash] NVARCHAR(128) NULL;
    PRINT '  + Added column: SourceHash';
END

-- LastImportedDate
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'LastImportedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [LastImportedDate] DATETIME NULL;
    PRINT '  + Added column: LastImportedDate';
END

-- ImportBatchID
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'ImportBatchID') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [ImportBatchID] BIGINT NULL;
    PRINT '  + Added column: ImportBatchID';
END

-- IsManuallyModified (protects imported holidays edited by HR users from overwrite)
IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'IsManuallyModified') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Holidays] ADD [IsManuallyModified] BIT NOT NULL CONSTRAINT DF_GP_Holidays_IsManuallyModified DEFAULT 0;
    PRINT '  + Added column: IsManuallyModified';
END
GO

-- Index on SourceType and ExternalKey for fast lookup
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Holidays]') 
      AND name = N'IX_GP_Holidays_Source'
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Holidays_Source]
        ON [dbo].[GP_Holidays] ([SourceType], [ExternalKey])
        WHERE [ExternalKey] IS NOT NULL;
    PRINT '  + Created index: IX_GP_Holidays_Source';
END
GO

PRINT '>>> [2/3] Creating and reconciling dbo.GP_HolidayImportBatches table...';

IF OBJECT_ID(N'[dbo].[GP_HolidayImportBatches]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_HolidayImportBatches] (
        [BatchID]          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_HolidayImportBatches PRIMARY KEY,
        [BatchCode]        NVARCHAR(50)         NOT NULL,
        [SourceMode]       NVARCHAR(20)         NOT NULL, -- 'CBSL_WEB', 'INDUWARA', 'CSV', 'JSON'
        [SourceUrl]        NVARCHAR(1000)       NULL,
        [SourceFileName]   NVARCHAR(260)        NULL,
        [SourceYear]       INT                  NOT NULL,
        [SourceHash]       NVARCHAR(128)        NULL,
        [Status]           NVARCHAR(20)         NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_Status DEFAULT 'PREVIEWED', -- PREVIEWED, CONFIRMED, CANCELLED, FAILED
        [TotalCount]       INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_TotalCount DEFAULT 0,
        [NewCount]         INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_NewCount DEFAULT 0,
        [ExactMatchCount]  INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_ExactMatchCount DEFAULT 0,
        [UpdateCount]      INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_UpdateCount DEFAULT 0,
        [ConflictCount]    INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_ConflictCount DEFAULT 0,
        [MergedCount]      INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_MergedCount DEFAULT 0,
        [WeekendCount]     INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_WeekendCount DEFAULT 0,
        [InvalidCount]     INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_InvalidCount DEFAULT 0,
        [InsertedCount]    INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_InsertedCount DEFAULT 0,
        [UpdatedCount]     INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_UpdatedCount DEFAULT 0,
        [SkippedCount]     INT                  NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_SkippedCount DEFAULT 0,
        [ExecutionNotes]   NVARCHAR(MAX)        NULL,
        [CreatedDate]      DATETIME             NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]        NVARCHAR(200)        NOT NULL,
        [ConfirmedDate]    DATETIME             NULL,
        [ConfirmedBy]      NVARCHAR(200)        NULL
    );
    PRINT '  + Created table: dbo.GP_HolidayImportBatches';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_HolidayImportBatches exists. Reconciling all columns...';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'BatchCode') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [BatchCode] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_BatchCode DEFAULT '';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'SourceMode') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [SourceMode] NVARCHAR(20) NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_SourceMode DEFAULT 'CBSL_WEB';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'SourceUrl') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [SourceUrl] NVARCHAR(1000) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'SourceFileName') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [SourceFileName] NVARCHAR(260) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'SourceYear') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [SourceYear] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_SourceYear DEFAULT 2026;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'SourceHash') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [SourceHash] NVARCHAR(128) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'Status') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [Status] NVARCHAR(20) NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_Status DEFAULT 'PREVIEWED';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'TotalCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [TotalCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_TotalCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'NewCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [NewCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_NewCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'ExactMatchCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [ExactMatchCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_ExactMatchCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'UpdateCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [UpdateCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_UpdateCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'ConflictCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [ConflictCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_ConflictCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'MergedCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [MergedCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_MergedCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'WeekendCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [WeekendCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_WeekendCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'InvalidCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [InvalidCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_InvalidCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'InsertedCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [InsertedCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_InsertedCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'UpdatedCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [UpdatedCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_UpdatedCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'SkippedCount') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [SkippedCount] INT NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_SkippedCount DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'ExecutionNotes') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [ExecutionNotes] NVARCHAR(MAX) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_CreatedDate DEFAULT GETDATE();

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [CreatedBy] NVARCHAR(200) NOT NULL CONSTRAINT DF_GP_HolidayImportBatches_CreatedBy DEFAULT 'SYSTEM';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'ConfirmedDate') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [ConfirmedDate] DATETIME NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportBatches]', N'ConfirmedBy') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportBatches] ADD [ConfirmedBy] NVARCHAR(200) NULL;

    PRINT '  = Reconciled columns on dbo.GP_HolidayImportBatches.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_HolidayImportBatches]') 
      AND name = N'IX_GP_HolidayImportBatches_Year'
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_HolidayImportBatches_Year]
        ON [dbo].[GP_HolidayImportBatches] ([SourceYear], [Status], [CreatedDate] DESC);
    PRINT '  + Created index: IX_GP_HolidayImportBatches_Year';
END
GO

PRINT '>>> [3/3] Creating and reconciling dbo.GP_HolidayImportItems table...';

IF OBJECT_ID(N'[dbo].[GP_HolidayImportItems]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_HolidayImportItems] (
        [ItemID]                 BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_HolidayImportItems PRIMARY KEY,
        [BatchID]                BIGINT               NOT NULL CONSTRAINT FK_GP_HolidayImportItems_Batch FOREIGN KEY REFERENCES [dbo].[GP_HolidayImportBatches]([BatchID]) ON DELETE CASCADE,
        [RawDate]                NVARCHAR(100)        NULL,
        [NormalizedDate]         DATE                 NULL,
        [RawHolidayName]         NVARCHAR(300)        NOT NULL,
        [NormalizedHolidayName]  NVARCHAR(200)        NOT NULL,
        [RawClassification]      NVARCHAR(50)         NULL,
        [IsBankHoliday]          BIT                  NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsBankHoliday DEFAULT 0,
        [IsPublicHoliday]        BIT                  NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsPublicHoliday DEFAULT 0,
        [IsMercantileHoliday]    BIT                  NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsMercantileHoliday DEFAULT 0,
        [DayOfWeekName]          NVARCHAR(20)         NULL,
        [IsWeekend]              BIT                  NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsWeekend DEFAULT 0,
        [ExternalKey]            NVARCHAR(300)        NULL,
        [ItemStatus]             NVARCHAR(30)         NOT NULL, -- NEW, EXACT_MATCH, UPDATE_AVAILABLE, MANUAL_CONFLICT, DATE_CONFLICT, MERGE_REQUIRED, WEEKEND_INFORMATIONAL, INVALID
        [StatusReason]           NVARCHAR(500)        NULL,
        [MatchedHolidayID]       INT                  NULL,
        [SelectedAction]         NVARCHAR(20)         NOT NULL CONSTRAINT DF_GP_HolidayImportItems_SelectedAction DEFAULT 'IMPORT', -- IMPORT, SKIP, OVERWRITE, MERGE
        [IsSelected]             BIT                  NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsSelected DEFAULT 1,
        [ExecutionResult]        NVARCHAR(30)         NULL, -- INSERTED, UPDATED, MERGED, SKIPPED, FAILED
        [ErrorMessage]           NVARCHAR(1000)       NULL,
        [CreatedDate]            DATETIME             NOT NULL CONSTRAINT DF_GP_HolidayImportItems_CreatedDate DEFAULT GETDATE()
    );
    PRINT '  + Created table: dbo.GP_HolidayImportItems';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_HolidayImportItems exists. Reconciling all columns...';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'RawDate') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [RawDate] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'NormalizedDate') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [NormalizedDate] DATE NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'RawHolidayName') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [RawHolidayName] NVARCHAR(300) NOT NULL CONSTRAINT DF_GP_HolidayImportItems_RawHolidayName DEFAULT '';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'NormalizedHolidayName') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [NormalizedHolidayName] NVARCHAR(200) NOT NULL CONSTRAINT DF_GP_HolidayImportItems_NormalizedHolidayName DEFAULT '';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'RawClassification') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [RawClassification] NVARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'IsBankHoliday') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [IsBankHoliday] BIT NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsBankHoliday DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'IsPublicHoliday') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [IsPublicHoliday] BIT NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsPublicHoliday DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'IsMercantileHoliday') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [IsMercantileHoliday] BIT NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsMercantileHoliday DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'DayOfWeekName') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [DayOfWeekName] NVARCHAR(20) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'IsWeekend') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [IsWeekend] BIT NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsWeekend DEFAULT 0;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'ExternalKey') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [ExternalKey] NVARCHAR(300) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'ItemStatus') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [ItemStatus] NVARCHAR(30) NOT NULL CONSTRAINT DF_GP_HolidayImportItems_ItemStatus DEFAULT 'NEW';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'StatusReason') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [StatusReason] NVARCHAR(500) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'MatchedHolidayID') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [MatchedHolidayID] INT NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'SelectedAction') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [SelectedAction] NVARCHAR(20) NOT NULL CONSTRAINT DF_GP_HolidayImportItems_SelectedAction DEFAULT 'IMPORT';

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'IsSelected') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [IsSelected] BIT NOT NULL CONSTRAINT DF_GP_HolidayImportItems_IsSelected DEFAULT 1;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'ExecutionResult') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [ExecutionResult] NVARCHAR(30) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'ErrorMessage') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [ErrorMessage] NVARCHAR(1000) NULL;

    IF COL_LENGTH(N'[dbo].[GP_HolidayImportItems]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_HolidayImportItems] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_HolidayImportItems_CreatedDate DEFAULT GETDATE();

    PRINT '  = Reconciled columns on dbo.GP_HolidayImportItems.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_HolidayImportItems]') 
      AND name = N'IX_GP_HolidayImportItems_Batch'
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_HolidayImportItems_Batch]
        ON [dbo].[GP_HolidayImportItems] ([BatchID], [NormalizedDate]);
    PRINT '  + Created index: IX_GP_HolidayImportItems_Batch';
END
GO

PRINT '>>> Holiday_Import_Table_Setup.sql completed successfully.';
GO

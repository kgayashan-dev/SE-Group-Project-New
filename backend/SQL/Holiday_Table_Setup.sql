-- ============================================================================
-- Script Name : Holiday_Table_Setup.sql
-- Description : Reconciles dbo.GP_Holidays table schema, indexes, and
--               registers AccessID 4005 in dbo.GP_AccessList.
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

PRINT '>>> [1/4] Reconciling dbo.GP_Holidays table schema...';

IF OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Holidays] (
        [HolidayID]      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_Holidays PRIMARY KEY,
        [HolidayCode]    NVARCHAR(50)      NULL,
        [HolidayName]    NVARCHAR(200)     NOT NULL,
        [HolidayDate]    DATE              NOT NULL,
        [HolidayType]    NVARCHAR(50)      NOT NULL CONSTRAINT DF_GP_Holidays_Type DEFAULT 'PUBLIC',
        [Description]    NVARCHAR(1000)    NULL,
        [IsHalfDay]      BIT               NOT NULL CONSTRAINT DF_GP_Holidays_IsHalfDay DEFAULT 0,
        [HalfDayPeriod]  VARCHAR(20)       NULL,
        [IsRecurring]    BIT               NOT NULL CONSTRAINT DF_GP_Holidays_IsRecurring DEFAULT 0,
        [ApplicableYear] INT               NULL,
        [IsActive]       BIT               NOT NULL CONSTRAINT DF_GP_Holidays_IsActive DEFAULT 1,
        [CreatedDate]    DATETIME          NOT NULL CONSTRAINT DF_GP_Holidays_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]      NVARCHAR(200)     NULL,
        [UpdatedDate]    DATETIME          NULL,
        [UpdatedBy]      NVARCHAR(200)     NULL
    );
    PRINT '  + Created table: dbo.GP_Holidays';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_Holidays exists. Reconciling columns...';

    -- HolidayCode
    IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'HolidayCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_Holidays] ADD [HolidayCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: HolidayCode';
    END

    -- IsHalfDay
    IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'IsHalfDay') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_Holidays] ADD [IsHalfDay] BIT NOT NULL CONSTRAINT DF_GP_Holidays_IsHalfDay DEFAULT 0;
        PRINT '  + Added column: IsHalfDay';
    END

    -- HalfDayPeriod
    IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'HalfDayPeriod') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_Holidays] ADD [HalfDayPeriod] VARCHAR(20) NULL;
        PRINT '  + Added column: HalfDayPeriod';
    END

    -- ApplicableYear
    IF COL_LENGTH(N'[dbo].[GP_Holidays]', N'ApplicableYear') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_Holidays] ADD [ApplicableYear] INT NULL;
        PRINT '  + Added column: ApplicableYear';
    END
END
GO

PRINT '>>> [2/4] Backfilling ApplicableYear for existing records...';
UPDATE [dbo].[GP_Holidays]
SET [ApplicableYear] = YEAR([HolidayDate])
WHERE [ApplicableYear] IS NULL AND [HolidayDate] IS NOT NULL;
GO

PRINT '>>> [3/4] Reconciling indexes on dbo.GP_Holidays...';
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- Standard query index
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Holidays]') 
      AND name = N'IX_GP_Holidays_Date'
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_Holidays_Date]
        ON [dbo].[GP_Holidays] ([HolidayDate], [IsActive])
        INCLUDE ([HolidayName], [HolidayType], [IsHalfDay], [HalfDayPeriod], [IsRecurring]);
    PRINT '  + Created index: IX_GP_Holidays_Date';
END

-- Filtered unique index for HolidayCode (only active and non-null)
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Holidays]') 
      AND name = N'UQ_GP_Holidays_Code'
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_Holidays_Code]
        ON [dbo].[GP_Holidays] ([HolidayCode])
        WHERE [HolidayCode] IS NOT NULL AND [IsActive] = 1;
    PRINT '  + Created filtered unique index: UQ_GP_Holidays_Code';
END

-- Filtered unique index for non-recurring active full-day holidays on the same date
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Holidays]') 
      AND name = N'UQ_GP_Holidays_Active_NonRecurring_FullDay'
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_Holidays_Active_NonRecurring_FullDay]
        ON [dbo].[GP_Holidays] ([HolidayDate])
        WHERE [IsActive] = 1 AND [IsRecurring] = 0 AND [IsHalfDay] = 0;
    PRINT '  + Created filtered unique index: UQ_GP_Holidays_Active_NonRecurring_FullDay';
END
GO

PRINT '>>> [4/4] Registering AccessID 4005 in dbo.GP_AccessList...';

IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 4005)
    BEGIN
        INSERT INTO [dbo].[GP_AccessList] (
            [AccessID],
            [ModuleID],
            [ModuleName],
            [FunctionName],
            [NavigationURL],
            [MenuID],
            [DisplayOrder],
            [IsActive]
        )
        VALUES (
            4005,
            4,
            N'Human Resources',
            N'Holiday Management',
            N'/main/hr/holidays',
            4,
            5,
            1
        );
        PRINT '  + Registered AccessID 4005 (Holiday Management) in dbo.GP_AccessList';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [ModuleID]      = 4,
            [ModuleName]    = N'Human Resources',
            [FunctionName]  = N'Holiday Management',
            [NavigationURL] = N'/main/hr/holidays',
            [MenuID]        = 4,
            [DisplayOrder]  = 5,
            [IsActive]      = 1
        WHERE [AccessID] = 4005;
        PRINT '  = AccessID 4005 already registered. Synchronized attributes.';
    END
END
ELSE
BEGIN
    PRINT '  ! Warning: dbo.GP_AccessList does not exist yet.';
END
GO

PRINT '>>> Holiday_Table_Setup.sql completed successfully.';
GO

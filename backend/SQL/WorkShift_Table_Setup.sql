-- ============================================================================
-- Script Name : WorkShift_Table_Setup.sql
-- Description : Reconciles dbo.GP_WorkShifts table schema, working-day flags,
--               indexes, and registers AccessID 4006 in dbo.GP_AccessList.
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

PRINT '>>> [1/4] Reconciling dbo.GP_WorkShifts table schema...';

IF OBJECT_ID(N'[dbo].[GP_WorkShifts]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_WorkShifts] (
        [ShiftID]                     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_WorkShifts PRIMARY KEY,
        [ShiftCode]                   NVARCHAR(50)      NOT NULL,
        [ShiftName]                   NVARCHAR(150)     NOT NULL,
        [Description]                 NVARCHAR(500)     NULL,
        [StartTime]                   TIME(0)           NOT NULL,
        [EndTime]                     TIME(0)           NOT NULL,
        [BreakDurationMinutes]        INT               NOT NULL CONSTRAINT DF_GP_WorkShifts_BreakDurationMinutes DEFAULT 0,
        [LateGraceMinutes]            INT               NOT NULL CONSTRAINT DF_GP_WorkShifts_LateGraceMinutes DEFAULT 0,
        [EarlyDepartureGraceMinutes]  INT               NOT NULL CONSTRAINT DF_GP_WorkShifts_EarlyDepartureGraceMinutes DEFAULT 0,
        [MinimumFullDayMinutes]       INT               NULL,
        [MinimumHalfDayMinutes]       INT               NULL,
        [IsOvernightShift]            BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsOvernightShift DEFAULT 0,
        -- Working Days (Monday - Sunday)
        [IsMonday]                    BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsMonday DEFAULT 1,
        [IsTuesday]                   BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsTuesday DEFAULT 1,
        [IsWednesday]                 BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsWednesday DEFAULT 1,
        [IsThursday]                  BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsThursday DEFAULT 1,
        [IsFriday]                    BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsFriday DEFAULT 1,
        [IsSaturday]                  BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsSaturday DEFAULT 0,
        [IsSunday]                    BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsSunday DEFAULT 0,
        -- Status and Audit
        [IsActive]                    BIT               NOT NULL CONSTRAINT DF_GP_WorkShifts_IsActive DEFAULT 1,
        [CreatedDate]                 DATETIME          NOT NULL CONSTRAINT DF_GP_WorkShifts_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]                   NVARCHAR(100)     NULL,
        [UpdatedDate]                 DATETIME          NULL,
        [UpdatedBy]                   NVARCHAR(100)     NULL
    );
    PRINT '  + Created table: dbo.GP_WorkShifts';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_WorkShifts exists. Reconciling columns...';

    -- ShiftCode
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'ShiftCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [ShiftCode] NVARCHAR(50) NULL;
        PRINT '  + Added column: ShiftCode';
    END

    -- Description
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'Description') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [Description] NVARCHAR(500) NULL;
        PRINT '  + Added column: Description';
    END

    -- BreakDurationMinutes
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'BreakDurationMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [BreakDurationMinutes] INT NOT NULL CONSTRAINT DF_GP_WorkShifts_BreakDurationMinutes DEFAULT 0;
        PRINT '  + Added column: BreakDurationMinutes';

        -- Backfill from legacy BreakMinutes if present
        IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'BreakMinutes') IS NOT NULL
        BEGIN
            EXEC(N'UPDATE [dbo].[GP_WorkShifts] SET [BreakDurationMinutes] = ISNULL([BreakMinutes], 0) WHERE [BreakDurationMinutes] = 0;');
            PRINT '    = Backfilled BreakDurationMinutes from BreakMinutes';
        END
    END

    -- LateGraceMinutes
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'LateGraceMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [LateGraceMinutes] INT NOT NULL CONSTRAINT DF_GP_WorkShifts_LateGraceMinutes DEFAULT 0;
        PRINT '  + Added column: LateGraceMinutes';

        -- Backfill from legacy GracePeriodMinutes if present
        IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'GracePeriodMinutes') IS NOT NULL
        BEGIN
            EXEC(N'UPDATE [dbo].[GP_WorkShifts] SET [LateGraceMinutes] = ISNULL([GracePeriodMinutes], 0) WHERE [LateGraceMinutes] = 0;');
            PRINT '    = Backfilled LateGraceMinutes from GracePeriodMinutes';
        END
    END

    -- EarlyDepartureGraceMinutes
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'EarlyDepartureGraceMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [EarlyDepartureGraceMinutes] INT NOT NULL CONSTRAINT DF_GP_WorkShifts_EarlyDepartureGraceMinutes DEFAULT 0;
        PRINT '  + Added column: EarlyDepartureGraceMinutes';
    END

    -- MinimumFullDayMinutes
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'MinimumFullDayMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [MinimumFullDayMinutes] INT NULL;
        PRINT '  + Added column: MinimumFullDayMinutes';

        -- Backfill from legacy MinimumWorkMinutes if present
        IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'MinimumWorkMinutes') IS NOT NULL
        BEGIN
            EXEC(N'UPDATE [dbo].[GP_WorkShifts] SET [MinimumFullDayMinutes] = [MinimumWorkMinutes] WHERE [MinimumFullDayMinutes] IS NULL;');
            PRINT '    = Backfilled MinimumFullDayMinutes from MinimumWorkMinutes';
        END
    END

    -- MinimumHalfDayMinutes
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'MinimumHalfDayMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [MinimumHalfDayMinutes] INT NULL;
        PRINT '  + Added column: MinimumHalfDayMinutes';
    END

    -- IsOvernightShift
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsOvernightShift') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsOvernightShift] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsOvernightShift DEFAULT 0;
        PRINT '  + Added column: IsOvernightShift';

        -- Backfill from legacy IsNightShift if present
        IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsNightShift') IS NOT NULL
        BEGIN
            EXEC(N'UPDATE [dbo].[GP_WorkShifts] SET [IsOvernightShift] = ISNULL([IsNightShift], 0);');
            PRINT '    = Backfilled IsOvernightShift from IsNightShift';
        END
    END

    -- Working Day Flags
    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsMonday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsMonday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsMonday DEFAULT 1;
        PRINT '  + Added column: IsMonday';
    END

    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsTuesday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsTuesday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsTuesday DEFAULT 1;
        PRINT '  + Added column: IsTuesday';
    END

    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsWednesday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsWednesday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsWednesday DEFAULT 1;
        PRINT '  + Added column: IsWednesday';
    END

    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsThursday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsThursday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsThursday DEFAULT 1;
        PRINT '  + Added column: IsThursday';
    END

    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsFriday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsFriday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsFriday DEFAULT 1;
        PRINT '  + Added column: IsFriday';
    END

    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsSaturday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsSaturday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsSaturday DEFAULT 0;
        PRINT '  + Added column: IsSaturday';
    END

    IF COL_LENGTH(N'[dbo].[GP_WorkShifts]', N'IsSunday') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_WorkShifts] ADD [IsSunday] BIT NOT NULL CONSTRAINT DF_GP_WorkShifts_IsSunday DEFAULT 0;
        PRINT '  + Added column: IsSunday';
    END
END
GO

PRINT '>>> [2/4] Backfilling working days and default minimums for existing records...';
UPDATE [dbo].[GP_WorkShifts]
SET [IsMonday] = 1,
    [IsTuesday] = 1,
    [IsWednesday] = 1,
    [IsThursday] = 1,
    [IsFriday] = 1
WHERE [IsMonday] = 0 AND [IsTuesday] = 0 AND [IsWednesday] = 0 AND [IsThursday] = 0 AND [IsFriday] = 0 AND [IsSaturday] = 0 AND [IsSunday] = 0;
GO

PRINT '>>> [3/4] Reconciling indexes on dbo.GP_WorkShifts...';
GO

-- Standard query index
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_WorkShifts]') 
      AND name = N'IX_GP_WorkShifts_Times'
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_WorkShifts_Times]
        ON [dbo].[GP_WorkShifts] ([StartTime], [EndTime], [IsActive])
        INCLUDE ([ShiftCode], [ShiftName], [IsOvernightShift], [BreakDurationMinutes]);
    PRINT '  + Created index: IX_GP_WorkShifts_Times';
END

-- Filtered unique index for ShiftCode (only active and non-null)
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_WorkShifts]') 
      AND name = N'UQ_GP_WorkShifts_Code'
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_WorkShifts_Code]
        ON [dbo].[GP_WorkShifts] ([ShiftCode])
        WHERE [ShiftCode] IS NOT NULL AND [IsActive] = 1;
    PRINT '  + Created filtered unique index: UQ_GP_WorkShifts_Code';
END
GO

PRINT '>>> [4/4] Registering AccessID 4006 in dbo.GP_AccessList...';

IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 4006)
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
            4006,
            4,
            N'Human Resources',
            N'Work Shift Management',
            N'/main/hr/work-shifts',
            4,
            6,
            1
        );
        PRINT '  + Registered AccessID 4006 (Work Shift Management) in dbo.GP_AccessList';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [ModuleID]      = 4,
            [ModuleName]    = N'Human Resources',
            [FunctionName]  = N'Work Shift Management',
            [NavigationURL] = N'/main/hr/work-shifts',
            [MenuID]        = 4,
            [DisplayOrder]  = 6,
            [IsActive]      = 1
        WHERE [AccessID] = 4006;
        PRINT '  = AccessID 4006 already registered. Synchronized attributes.';
    END

    -- Grant AccessID 4006 strictly to System Administrator role (dynamically resolved by trusted role name)
    DECLARE @AdminRoleID INT = NULL;

    SELECT TOP 1 @AdminRoleID = [RoleID]
    FROM [dbo].[GP_UserRoles]
    WHERE LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator'
       OR LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator'
    ORDER BY CASE
        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator' THEN 1
        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator' THEN 2
        ELSE 3
    END;

    IF @AdminRoleID IS NOT NULL AND OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 4006
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 4006, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 4006 to System Administrator role (RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10)) + ') in dbo.RoleWiseMenuAccess';
        END
        ELSE
        BEGIN
            PRINT '  = System Administrator role (RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10)) + ') already has explicit AccessID 4006 in dbo.RoleWiseMenuAccess.';
        END
    END
    ELSE IF @AdminRoleID IS NULL
    BEGIN
        PRINT '  ! Warning: No administrator role (''System Administrator'' or ''Administrator'') could be resolved in dbo.GP_UserRoles. AccessID 4006 was not granted to any role.';
    END

    -- Synchronize GP_RoleWiseMenuAccess if it exists as a separate physical table
    IF @AdminRoleID IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') <> OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U')
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 4006
        )
        BEGIN
            INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 4006, 1, 'System', GETDATE());
            PRINT '  + Synchronized AccessID 4006 in dbo.GP_RoleWiseMenuAccess';
        END
    END
END
ELSE
BEGIN
    PRINT '  ! Warning: dbo.GP_AccessList does not exist yet.';
END
GO

PRINT '>>> WorkShift_Table_Setup.sql completed successfully.';
GO

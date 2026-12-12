-- ============================================================================
-- Script Name: EmployeeShiftAssignment_Table_Setup.sql
-- Description: Idempotent table setup, index definition, and permission registration
--              for Employee Shift Assignment module (AccessID: 6003).
-- Target DB  : GroupProject (SQL Server)
-- Module     : Human Resources / Attendance Management
-- Table      : dbo.GP_EmployeeShiftAssignments
-- AccessID   : 6003 ('/main/hr/shift-assignments')
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying EmployeeShiftAssignment_Table_Setup.sql...';
PRINT '==================================================================';

-- 1. Ensure Table dbo.GP_EmployeeShiftAssignments exists
IF OBJECT_ID(N'[dbo].[GP_EmployeeShiftAssignments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeShiftAssignments] (
        [AssignmentID]    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_EmployeeShiftAssignments PRIMARY KEY CLUSTERED,
        [EmployeeID]      INT NOT NULL,
        [ShiftID]         INT NOT NULL,
        [EffectiveFrom]   DATE NOT NULL,
        [EffectiveTo]     DATE NULL,
        [AssignmentType]  NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_EmployeeShiftAssignments_Type DEFAULT ('REGULAR'),
        [Remarks]         NVARCHAR(500) NULL,
        [IsActive]        BIT NOT NULL CONSTRAINT DF_GP_EmployeeShiftAssignments_IsActive DEFAULT (1),
        [CreatedDate]     DATETIME NOT NULL CONSTRAINT DF_GP_EmployeeShiftAssignments_CreatedDate DEFAULT (GETDATE()),
        [CreatedBy]       NVARCHAR(100) NULL,
        [UpdatedDate]     DATETIME NULL,
        [UpdatedBy]       NVARCHAR(100) NULL,
        [EndedDate]       DATETIME NULL,
        [EndedBy]         NVARCHAR(100) NULL
    );
    PRINT '  + Created table dbo.GP_EmployeeShiftAssignments with primary key [AssignmentID].';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_EmployeeShiftAssignments exists. Reconciling schema columns...';

    -- Reconcile Primary Key Column if it was named ShiftAssignmentID
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'AssignmentID') IS NULL 
       AND COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'ShiftAssignmentID') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [AssignmentID] AS CAST([ShiftAssignmentID] AS INT);
        PRINT '  + Added computed column [AssignmentID] AS CAST([ShiftAssignmentID] AS INT).';
    END
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'EmployeeID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [EmployeeID] INT NOT NULL DEFAULT (0);
        PRINT '  + Added column [EmployeeID].';
    END

    -- Ensure ShiftID
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'ShiftID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [ShiftID] INT NOT NULL DEFAULT (0);
        PRINT '  + Added column [ShiftID].';
    END

    -- Ensure EffectiveFrom
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'EffectiveFrom') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [EffectiveFrom] DATE NOT NULL DEFAULT (CAST(GETDATE() AS DATE));
        PRINT '  + Added column [EffectiveFrom].';
    END

    -- Ensure EffectiveTo
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'EffectiveTo') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [EffectiveTo] DATE NULL;
        PRINT '  + Added column [EffectiveTo].';
    END

    -- Ensure AssignmentType
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'AssignmentType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [AssignmentType] NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_EmployeeShiftAssignments_Type DEFAULT ('REGULAR');
        PRINT '  + Added column [AssignmentType].';
    END

    -- Ensure Remarks
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'Remarks') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [Remarks] NVARCHAR(500) NULL;
        PRINT '  + Added column [Remarks].';
    END

    -- Ensure IsActive
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'IsActive') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [IsActive] BIT NOT NULL CONSTRAINT DF_GP_EmployeeShiftAssignments_IsActive DEFAULT (1);
        PRINT '  + Added column [IsActive].';
    END

    -- Ensure CreatedDate
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'CreatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_EmployeeShiftAssignments_CreatedDate DEFAULT (GETDATE());
        PRINT '  + Added column [CreatedDate].';
    END

    -- Ensure CreatedBy
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'CreatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [CreatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column [CreatedBy].';
    END

    -- Ensure UpdatedDate
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'UpdatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [UpdatedDate] DATETIME NULL;
        PRINT '  + Added column [UpdatedDate].';
    END

    -- Ensure UpdatedBy
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'UpdatedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [UpdatedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column [UpdatedBy].';
    END

    -- Ensure EndedDate
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'EndedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [EndedDate] DATETIME NULL;
        PRINT '  + Added column [EndedDate].';
    END

    -- Ensure EndedBy
    IF COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'EndedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_EmployeeShiftAssignments] ADD [EndedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column [EndedBy].';
    END
END
GO

-- 2. Foreign Keys (if referenced tables exist)
IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_ShiftAssign_Emp')
BEGIN
    ALTER TABLE [dbo].[GP_EmployeeShiftAssignments]
    ADD CONSTRAINT FK_GP_ShiftAssign_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID]);
    PRINT '  + Added foreign key FK_GP_ShiftAssign_Emp.';
END
GO

IF OBJECT_ID(N'[dbo].[GP_WorkShifts]', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_GP_ShiftAssign_Shift')
BEGIN
    ALTER TABLE [dbo].[GP_EmployeeShiftAssignments]
    ADD CONSTRAINT FK_GP_ShiftAssign_Shift FOREIGN KEY ([ShiftID]) REFERENCES [dbo].[GP_WorkShifts]([ShiftID]);
    PRINT '  + Added foreign key FK_GP_ShiftAssign_Shift.';
END
GO

-- 3. Indexes
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_EmployeeShiftAssignments_EmpDates' AND object_id = OBJECT_ID(N'dbo.GP_EmployeeShiftAssignments'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeShiftAssignments_EmpDates]
    ON [dbo].[GP_EmployeeShiftAssignments] ([EmployeeID], [EffectiveFrom], [EffectiveTo], [IsActive])
    INCLUDE ([ShiftID], [AssignmentType]);
    PRINT '  + Created index IX_GP_EmployeeShiftAssignments_EmpDates.';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_EmployeeShiftAssignments_Shift' AND object_id = OBJECT_ID(N'dbo.GP_EmployeeShiftAssignments'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_EmployeeShiftAssignments_Shift]
    ON [dbo].[GP_EmployeeShiftAssignments] ([ShiftID], [IsActive])
    INCLUDE ([EmployeeID], [EffectiveFrom], [EffectiveTo]);
    PRINT '  + Created index IX_GP_EmployeeShiftAssignments_Shift.';
END
GO

-- 4. Register AccessID 6003 in dbo.GP_AccessList
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 6003)
    BEGIN
        INSERT INTO [dbo].[GP_AccessList] (
            [AccessID],
            [FunctionName],
            [NavigationURL],
            [MenuID],
            [DisplayOrder],
            [IsActive]
        )
        VALUES (
            6003,
            N'Shift Assignments',
            N'/main/hr/shift-assignments',
            4, -- Human Resources menu
            7, -- Ordered immediately below Work Shifts (DisplayOrder 6)
            1
        );
        PRINT '  + Registered AccessID 6003 (Shift Assignments) in dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [FunctionName]  = N'Shift Assignments',
            [NavigationURL] = N'/main/hr/shift-assignments',
            [MenuID]        = 4,
            [DisplayOrder]  = 7,
            [IsActive]      = 1
        WHERE [AccessID] = 6003;
        PRINT '  = AccessID 6003 already registered. Synchronized attributes.';
    END

    -- Grant AccessID 6003 strictly to System Administrator role (dynamically resolved by trusted role metadata)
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
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6003
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6003, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 6003 to System Administrator role (RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10)) + ') in dbo.RoleWiseMenuAccess';
        END
        ELSE
        BEGIN
            PRINT '  = System Administrator role (RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10)) + ') already has explicit AccessID 6003 in dbo.RoleWiseMenuAccess.';
        END
    END
    ELSE IF @AdminRoleID IS NULL
    BEGIN
        PRINT '  ! Warning: No administrator role (''System Administrator'' or ''Administrator'') could be resolved in dbo.GP_UserRoles. AccessID 6003 was not granted to any role.';
    END

    -- Synchronize GP_RoleWiseMenuAccess if it exists as a separate physical table
    IF @AdminRoleID IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') <> OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U')
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6003
        )
        BEGIN
            INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6003, 1, 'System', GETDATE());
            PRINT '  + Synchronized AccessID 6003 in dbo.GP_RoleWiseMenuAccess';
        END
    END
END
ELSE
BEGIN
    PRINT '  ! Warning: dbo.GP_AccessList does not exist yet.';
END
GO

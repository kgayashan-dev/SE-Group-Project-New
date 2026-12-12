-- ============================================================================
-- GroupProject Database - Leave Type Table Setup
-- Script: backend/SQL/LeaveType_Table_Setup.sql
-- Description: Idempotent table setup for dbo.GP_LeaveTypes with carry forward support.
-- Safety: NEVER drops or recreates GP_LeaveTypes. Preserves all existing data.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Checking and preparing dbo.GP_LeaveTypes...';

-- 1. Create table only if it does not already exist
IF OBJECT_ID(N'[dbo].[GP_LeaveTypes]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveTypes]
    (
        [LeaveTypeID]        INT IDENTITY(1,1)   NOT NULL,
        [LeaveTypeCode]      NVARCHAR(100)       NULL,
        [LeaveTypeName]      NVARCHAR(300)       NOT NULL,
        [DefaultDays]        DECIMAL(10,2)       NOT NULL CONSTRAINT DF_GP_LeaveTypes_DefaultDays DEFAULT 0.00,
        [IsPaid]             BIT                 NOT NULL CONSTRAINT DF_GP_LeaveTypes_IsPaid DEFAULT 1,
        [RequiresDocument]   BIT                 NOT NULL CONSTRAINT DF_GP_LeaveTypes_RequiresDocument DEFAULT 0,
        [AllowHalfDay]       BIT                 NOT NULL CONSTRAINT DF_GP_LeaveTypes_AllowHalfDay DEFAULT 1,
        [AllowCarryForward]  BIT                 NOT NULL CONSTRAINT DF_GP_LeaveTypes_AllowCarryForward DEFAULT 0,
        [CarryForwardDays]   DECIMAL(10,2)       NOT NULL CONSTRAINT DF_GP_LeaveTypes_CarryForwardDays DEFAULT 0.00,
        [Description]        NVARCHAR(1000)      NULL,
        [IsActive]           BIT                 NOT NULL CONSTRAINT DF_GP_LeaveTypes_IsActive DEFAULT 1,
        [CreatedDate]        DATETIME            NOT NULL CONSTRAINT DF_GP_LeaveTypes_CreatedDate DEFAULT GETDATE(),
        [CreatedBy]          NVARCHAR(200)       NULL,
        [UpdatedDate]        DATETIME            NULL,
        [UpdatedBy]          NVARCHAR(200)       NULL,
        CONSTRAINT PK_GP_LeaveTypes PRIMARY KEY CLUSTERED ([LeaveTypeID] ASC)
    )
    PRINT 'Created table [dbo].[GP_LeaveTypes].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_LeaveTypes] already exists.';
END
GO

-- 2. Safely add verified missing columns using COL_LENGTH
IF COL_LENGTH(N'[dbo].[GP_LeaveTypes]', N'AllowCarryForward') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_LeaveTypes]
    ADD [AllowCarryForward] BIT NOT NULL CONSTRAINT DF_GP_LeaveTypes_AllowCarryForward DEFAULT 0;
    PRINT 'Added column [AllowCarryForward] to dbo.GP_LeaveTypes.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_LeaveTypes]', N'RequiresDocument') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_LeaveTypes]
    ADD [RequiresDocument] BIT NOT NULL CONSTRAINT DF_GP_LeaveTypes_RequiresDocument DEFAULT 0;
    PRINT 'Added column [RequiresDocument] to dbo.GP_LeaveTypes.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_LeaveTypes]', N'AllowHalfDay') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_LeaveTypes]
    ADD [AllowHalfDay] BIT NOT NULL CONSTRAINT DF_GP_LeaveTypes_AllowHalfDay DEFAULT 1;
    PRINT 'Added column [AllowHalfDay] to dbo.GP_LeaveTypes.';
END
GO

IF COL_LENGTH(N'[dbo].[GP_LeaveTypes]', N'CarryForwardDays') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_LeaveTypes]
    ADD [CarryForwardDays] DECIMAL(10,2) NOT NULL CONSTRAINT DF_GP_LeaveTypes_CarryForwardDays DEFAULT 0.00;
    PRINT 'Added column [CarryForwardDays] to dbo.GP_LeaveTypes.';
END
GO

-- Sync AllowCarryForward with CarryForwardDays if CarryForwardDays > 0
IF COL_LENGTH(N'[dbo].[GP_LeaveTypes]', N'AllowCarryForward') IS NOT NULL 
   AND COL_LENGTH(N'[dbo].[GP_LeaveTypes]', N'CarryForwardDays') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        UPDATE [dbo].[GP_LeaveTypes]
        SET [AllowCarryForward] = 1
        WHERE [CarryForwardDays] > 0 AND [AllowCarryForward] = 0;
    ';
END
GO

-- 3. Indexes for performance and uniqueness
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_LeaveTypes_Code' AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveTypes]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveTypes_Code]
    ON [dbo].[GP_LeaveTypes] ([LeaveTypeCode])
    WHERE [LeaveTypeCode] IS NOT NULL;
    PRINT 'Created index [IX_GP_LeaveTypes_Code].';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_LeaveTypes_Active' AND object_id = OBJECT_ID(N'[dbo].[GP_LeaveTypes]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_LeaveTypes_Active]
    ON [dbo].[GP_LeaveTypes] ([IsActive], [LeaveTypeName]);
    PRINT 'Created index [IX_GP_LeaveTypes_Active].';
END
GO

-- 4. Seed Standard Leave Types if no active leave types exist
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes])
BEGIN
    PRINT 'Seeding standard organizational leave types...';
    INSERT INTO [dbo].[GP_LeaveTypes]
    (
        [LeaveTypeCode],
        [LeaveTypeName],
        [DefaultDays],
        [IsPaid],
        [RequiresDocument],
        [AllowHalfDay],
        [AllowCarryForward],
        [CarryForwardDays],
        [Description],
        [IsActive],
        [CreatedDate],
        [CreatedBy]
    )
    VALUES
    (N'ANNUAL',    N'Annual Leave',    14.00, 1, 0, 1, 1, 7.00,  N'Statutory annual vacation leave for permanent employees', 1, GETDATE(), N'System'),
    (N'CASUAL',    N'Casual Leave',    7.00,  1, 0, 1, 0, 0.00,  N'Paid leave for unforeseen short-notice personal matters', 1, GETDATE(), N'System'),
    (N'MEDICAL',   N'Medical Leave',   14.00, 1, 1, 0, 0, 0.00,  N'Paid sick leave requiring medical certificate verification', 1, GETDATE(), N'System'),
    (N'MATERNITY', N'Maternity Leave', 84.00, 1, 1, 0, 0, 0.00,  N'Paid statutory maternity benefit leave for eligible staff', 1, GETDATE(), N'System'),
    (N'PATERNITY', N'Paternity Leave', 5.00,  1, 1, 0, 0, 0.00,  N'Paid parental leave for eligible fathers', 1, GETDATE(), N'System'),
    (N'NOPAY',     N'No-Pay Leave',    0.00,  0, 0, 1, 0, 0.00,  N'Approved unpaid leave of absence without payroll entitlement', 1, GETDATE(), N'System');
    PRINT 'Seeded 6 standard leave types.';
END
ELSE
BEGIN
    PRINT 'Leave types already exist. Skipping seed data.';
END
GO

-- 5. Seed Access List entry for Leave Types (AccessID: 5004) and ensure AccessID: 5003 has correct URL
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    -- Update NavigationURL for Leave Balances (5003) to match modern HR route
    UPDATE [dbo].[GP_AccessList]
    SET [NavigationURL] = N'/main/hr/leave-balances'
    WHERE [AccessID] = 5003 AND [NavigationURL] NOT LIKE N'%/hr/%';

    -- Insert AccessID 5004 for Leave Types if missing
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 5004)
    BEGIN
        INSERT INTO [dbo].[GP_AccessList]
        (
            [AccessID],
            [ModuleID],
            [ModuleName],
            [FunctionName],
            [NavigationURL],
            [MenuID],
            [DisplayOrder],
            [SubMenuID],
            [IsActive]
        )
        VALUES
        (
            5004,
            5,
            N'Leave Management',
            N'Leave Types',
            N'/main/hr/leave-types',
            5,
            4,
            NULL,
            1
        );
        PRINT 'Added AccessID 5004 (Leave Types) to dbo.GP_AccessList.';
    END

    -- Ensure RoleWiseMenuAccess has AccessID 5003 and 5004 granted for Admin role (dynamically resolved)
    IF OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        DECLARE @AdminRoleID INT;
        SELECT TOP 1 @AdminRoleID = [RoleID] 
        FROM [dbo].[GP_UserRoles] 
        WHERE [RoleName] IN (N'Admin', N'Administrator', N'System Administrator')
        ORDER BY [RoleID] ASC;

        IF @AdminRoleID IS NOT NULL
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = @AdminRoleID AND [AccessID] = 5003)
            BEGIN
                INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive])
                VALUES (@AdminRoleID, 5003, 1);
                PRINT 'Granted AccessID 5003 (Leave Balances) to Admin role.';
            END

            IF NOT EXISTS (SELECT 1 FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = @AdminRoleID AND [AccessID] = 5004)
            BEGIN
                INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive])
                VALUES (@AdminRoleID, 5004, 1);
                PRINT 'Granted AccessID 5004 (Leave Types) to Admin role.';
            END
        END
    END
END
GO

PRINT '>>> dbo.GP_LeaveTypes table setup completed successfully.';
GO

-- ============================================================================
-- Script Name: AttendanceProcessing_Table_Setup.sql
-- Description: Idempotent table schema reconciliation, index definitions, and 
--              permission registrations for Attendance Processing & Biometric 
--              Punch Log Integration (AccessIDs: 6001, 6002).
-- Target DB  : GroupProject (SQL Server 2025 Express)
-- Module     : Attendance Management
-- Tables     : dbo.GP_BiometricLogs, dbo.GP_AttendanceRecords
-- AccessIDs  : 6001 ('/main/attendance/daily'), 6002 ('/main/attendance/biometric-logs')
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying AttendanceProcessing_Table_Setup.sql...';
PRINT '==================================================================';

-- ----------------------------------------------------------------------------
-- 1. Table Reconcile: dbo.GP_BiometricLogs
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_BiometricLogs]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_BiometricLogs] (
        [BiometricLogID]        BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_BiometricLogs PRIMARY KEY CLUSTERED,
        [SourceRecordID]        NVARCHAR(150) NULL,
        [BiometricEmployeeCode] NVARCHAR(100) NOT NULL,
        [PunchTime]             DATETIME2(0) NOT NULL,
        [PunchType]             NVARCHAR(30) NULL, -- 'IN', 'OUT', etc.
        [DeviceID]              NVARCHAR(100) NULL,
        [DeviceName]            NVARCHAR(200) NULL,
        [LocationName]          NVARCHAR(200) NULL,
        [VerificationMethod]    NVARCHAR(50) NULL, -- 'Fingerprint', 'Face', 'Card', 'Password'
        [RawData]               NVARCHAR(MAX) NULL,
        [IsProcessed]           BIT NOT NULL CONSTRAINT DF_GP_BiometricLogs_IsProcessed DEFAULT (0),
        [ProcessingMessage]     NVARCHAR(1000) NULL,
        [ImportedDate]          DATETIME NOT NULL CONSTRAINT DF_GP_BiometricLogs_ImportedDate DEFAULT (GETDATE())
    );
    PRINT '  + Created table dbo.GP_BiometricLogs.';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_BiometricLogs exists. Reconciling schema columns...';

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'SourceRecordID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [SourceRecordID] NVARCHAR(150) NULL;
        PRINT '  + Added column [SourceRecordID].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'BiometricEmployeeCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [BiometricEmployeeCode] NVARCHAR(100) NOT NULL DEFAULT ('');
        PRINT '  + Added column [BiometricEmployeeCode].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'PunchTime') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [PunchTime] DATETIME2(0) NOT NULL DEFAULT (SYSUTCDATETIME());
        PRINT '  + Added column [PunchTime].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'PunchType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [PunchType] NVARCHAR(30) NULL;
        PRINT '  + Added column [PunchType].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'DeviceID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [DeviceID] NVARCHAR(100) NULL;
        PRINT '  + Added column [DeviceID].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'DeviceName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [DeviceName] NVARCHAR(200) NULL;
        PRINT '  + Added column [DeviceName].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'LocationName') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [LocationName] NVARCHAR(200) NULL;
        PRINT '  + Added column [LocationName].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'VerificationMethod') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [VerificationMethod] NVARCHAR(50) NULL;
        PRINT '  + Added column [VerificationMethod].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'RawData') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [RawData] NVARCHAR(MAX) NULL;
        PRINT '  + Added column [RawData].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'IsProcessed') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [IsProcessed] BIT NOT NULL CONSTRAINT DF_GP_BiometricLogs_IsProcessed DEFAULT (0);
        PRINT '  + Added column [IsProcessed].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'ProcessingMessage') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [ProcessingMessage] NVARCHAR(1000) NULL;
        PRINT '  + Added column [ProcessingMessage].';
    END

    IF COL_LENGTH(N'dbo.GP_BiometricLogs', N'ImportedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_BiometricLogs] ADD [ImportedDate] DATETIME NOT NULL CONSTRAINT DF_GP_BiometricLogs_ImportedDate DEFAULT (GETDATE());
        PRINT '  + Added column [ImportedDate].';
    END
END
GO

-- Indexes for dbo.GP_BiometricLogs
-- 1. Unique index on SourceRecordID when provided and non-empty
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_BiometricLogs_SourceRecordID' AND object_id = OBJECT_ID(N'dbo.GP_BiometricLogs'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_BiometricLogs_SourceRecordID]
    ON [dbo].[GP_BiometricLogs] ([SourceRecordID])
    WHERE [SourceRecordID] IS NOT NULL AND [SourceRecordID] <> '';
    PRINT '  + Created unique index UQ_GP_BiometricLogs_SourceRecordID.';
END
GO

-- 2. Index for Employee + PunchTime queries
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_BiometricLogs_EmployeePunch' AND object_id = OBJECT_ID(N'dbo.GP_BiometricLogs'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_BiometricLogs_EmployeePunch]
    ON [dbo].[GP_BiometricLogs] ([BiometricEmployeeCode], [PunchTime])
    INCLUDE ([PunchType], [DeviceID], [IsProcessed]);
    PRINT '  + Created index IX_GP_BiometricLogs_EmployeePunch.';
END
GO

-- 3. Index for Processing queries
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_BiometricLogs_Processing' AND object_id = OBJECT_ID(N'dbo.GP_BiometricLogs'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_BiometricLogs_Processing]
    ON [dbo].[GP_BiometricLogs] ([IsProcessed], [PunchTime])
    INCLUDE ([BiometricEmployeeCode], [PunchType], [DeviceID]);
    PRINT '  + Created index IX_GP_BiometricLogs_Processing.';
END
GO

-- ----------------------------------------------------------------------------
-- 2. Table Reconcile: dbo.GP_AttendanceRecords
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[dbo].[GP_AttendanceRecords]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AttendanceRecords] (
        [AttendanceRecordID]    BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GP_AttendanceRecords PRIMARY KEY CLUSTERED,
        [EmployeeID]            INT NOT NULL,
        [AttendanceDate]        DATE NOT NULL,
        [ShiftID]               INT NULL,
        [FirstCheckIn]          DATETIME2(0) NULL,
        [LastCheckOut]          DATETIME2(0) NULL,
        [WorkedMinutes]         INT NOT NULL CONSTRAINT DF_GP_AttendanceRecords_WorkedMinutes DEFAULT (0),
        [LateMinutes]           INT NOT NULL CONSTRAINT DF_GP_AttendanceRecords_LateMinutes DEFAULT (0),
        [EarlyDepartureMinutes] INT NOT NULL CONSTRAINT DF_GP_AttendanceRecords_EarlyMinutes DEFAULT (0),
        [OvertimeMinutes]       INT NOT NULL CONSTRAINT DF_GP_AttendanceRecords_OvertimeMinutes DEFAULT (0),
        [AttendanceStatus]      NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_AttendanceRecords_Status DEFAULT ('PENDING'),
        [LeaveRequestID]        BIGINT NULL,
        [IsManualEntry]         BIT NOT NULL CONSTRAINT DF_GP_AttendanceRecords_IsManual DEFAULT (0),
        [ProcessingStatus]      NVARCHAR(50) NOT NULL CONSTRAINT DF_GP_AttendanceRecords_ProcessingStatus DEFAULT ('PROCESSED'),
        [Remarks]               NVARCHAR(1000) NULL,
        [IsFinalized]           BIT NOT NULL CONSTRAINT DF_GP_AttendanceRecords_IsFinalized DEFAULT (0),
        [FinalizedDate]         DATETIME NULL,
        [FinalizedBy]           NVARCHAR(100) NULL,
        [ReopenedDate]          DATETIME NULL,
        [ReopenedBy]            NVARCHAR(100) NULL,
        [ReopenReason]          NVARCHAR(500) NULL,
        [CreatedDate]           DATETIME NOT NULL CONSTRAINT DF_GP_AttendanceRecords_CreatedDate DEFAULT (GETDATE()),
        [CreatedBy]             NVARCHAR(100) NULL,
        [UpdatedDate]           DATETIME NULL,
        [UpdatedBy]             NVARCHAR(100) NULL
    );
    PRINT '  + Created table dbo.GP_AttendanceRecords.';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_AttendanceRecords exists. Reconciling schema columns...';

    -- Reconcile Primary Key Column if it was named RecordID
    IF COL_LENGTH(N'dbo.GP_AttendanceRecords', N'RecordID') IS NULL 
       AND COL_LENGTH(N'dbo.GP_AttendanceRecords', N'AttendanceRecordID') IS NOT NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceRecords] ADD [RecordID] AS CAST([AttendanceRecordID] AS INT);
        PRINT '  + Added computed column [RecordID] AS CAST([AttendanceRecordID] AS INT).';
    END

    IF COL_LENGTH(N'dbo.GP_AttendanceRecords', N'FinalizedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceRecords] ADD [FinalizedDate] DATETIME NULL;
        PRINT '  + Added column [FinalizedDate].';
    END

    IF COL_LENGTH(N'dbo.GP_AttendanceRecords', N'FinalizedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceRecords] ADD [FinalizedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column [FinalizedBy].';
    END

    IF COL_LENGTH(N'dbo.GP_AttendanceRecords', N'ReopenedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceRecords] ADD [ReopenedDate] DATETIME NULL;
        PRINT '  + Added column [ReopenedDate].';
    END

    IF COL_LENGTH(N'dbo.GP_AttendanceRecords', N'ReopenedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceRecords] ADD [ReopenedBy] NVARCHAR(100) NULL;
        PRINT '  + Added column [ReopenedBy].';
    END

    IF COL_LENGTH(N'dbo.GP_AttendanceRecords', N'ReopenReason') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceRecords] ADD [ReopenReason] NVARCHAR(500) NULL;
        PRINT '  + Added column [ReopenReason].';
    END
END
GO

-- Unique Index: Exactly one attendance record per employee per attendance date
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_AttendanceRecords_EmpDate' AND object_id = OBJECT_ID(N'dbo.GP_AttendanceRecords'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_AttendanceRecords_EmpDate]
    ON [dbo].[GP_AttendanceRecords] ([EmployeeID], [AttendanceDate]);
    PRINT '  + Created unique index UQ_GP_AttendanceRecords_EmpDate.';
END
GO

-- Index for Date + Status filtering
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceRecords_DateStatus' AND object_id = OBJECT_ID(N'dbo.GP_AttendanceRecords'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceRecords_DateStatus]
    ON [dbo].[GP_AttendanceRecords] ([AttendanceDate], [AttendanceStatus])
    INCLUDE ([EmployeeID], [ShiftID], [IsFinalized], [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes]);
    PRINT '  + Created index IX_GP_AttendanceRecords_DateStatus.';
END
GO

-- Index for Employee chronological history
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceRecords_EmpHistory' AND object_id = OBJECT_ID(N'dbo.GP_AttendanceRecords'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceRecords_EmpHistory]
    ON [dbo].[GP_AttendanceRecords] ([EmployeeID], [AttendanceDate] DESC)
    INCLUDE ([ShiftID], [AttendanceStatus], [IsFinalized], [WorkedMinutes], [LateMinutes]);
    PRINT '  + Created index IX_GP_AttendanceRecords_EmpHistory.';
END
GO

-- Index for Finalized status lookups
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceRecords_Finalized' AND object_id = OBJECT_ID(N'dbo.GP_AttendanceRecords'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceRecords_Finalized]
    ON [dbo].[GP_AttendanceRecords] ([IsFinalized], [AttendanceDate])
    INCLUDE ([EmployeeID], [AttendanceStatus]);
    PRINT '  + Created index IX_GP_AttendanceRecords_Finalized.';
END
GO

-- ----------------------------------------------------------------------------
-- 3. Register AccessIDs in dbo.GP_AccessList
-- ----------------------------------------------------------------------------
-- AccessID 6001: Daily Attendance
-- AccessID 6002: Biometric Punch Logs
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    -- AccessID 6001
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 6001)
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
            6001,
            N'Daily Attendance',
            N'/main/attendance/daily',
            6, -- Attendance Menu
            1,
            1
        );
        PRINT '  + Registered AccessID 6001 (Daily Attendance) in dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [FunctionName]  = N'Daily Attendance',
            [NavigationURL] = N'/main/attendance/daily',
            [MenuID]        = 6,
            [DisplayOrder]  = 1,
            [IsActive]      = 1
        WHERE [AccessID] = 6001;
        PRINT '  = AccessID 6001 synchronized in dbo.GP_AccessList.';
    END

    -- AccessID 6002
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 6002)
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
            6002,
            N'Biometric Punch Logs',
            N'/main/attendance/biometric-logs',
            6, -- Attendance Menu
            2,
            1
        );
        PRINT '  + Registered AccessID 6002 (Biometric Punch Logs) in dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [FunctionName]  = N'Biometric Punch Logs',
            [NavigationURL] = N'/main/attendance/biometric-logs',
            [MenuID]        = 6,
            [DisplayOrder]  = 2,
            [IsActive]      = 1
        WHERE [AccessID] = 6002;
        PRINT '  = AccessID 6002 synchronized in dbo.GP_AccessList.';
    END

    -- Dynamic Role Resolution: Grant 6001 and 6002 strictly to System Administrator role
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
        -- Grant 6001
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6001
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6001, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 6001 to System Administrator role (RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10)) + ') in dbo.RoleWiseMenuAccess';
        END

        -- Grant 6002
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6002
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6002, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 6002 to System Administrator role (RoleID ' + CAST(@AdminRoleID AS NVARCHAR(10)) + ') in dbo.RoleWiseMenuAccess';
        END
    END
    ELSE IF @AdminRoleID IS NULL
    BEGIN
        PRINT '  ! Warning: No administrator role (''System Administrator'' or ''Administrator'') could be resolved in dbo.GP_UserRoles. AccessIDs 6001 and 6002 were not granted to any role.';
    END

    -- Synchronize GP_RoleWiseMenuAccess if it exists as a separate physical table
    IF @AdminRoleID IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
       AND OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') <> OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U')
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6001
        )
        BEGIN
            INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6001, 1, 'System', GETDATE());
        END

        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6002
        )
        BEGIN
            INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6002, 1, 'System', GETDATE());
        END
    END
END
GO

PRINT '==================================================================';
PRINT 'AttendanceProcessing_Table_Setup.sql deployment complete.';
PRINT '==================================================================';
GO

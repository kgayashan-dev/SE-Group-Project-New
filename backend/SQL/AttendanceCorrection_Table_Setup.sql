-- ============================================================================
-- Script Name: AttendanceCorrection_Table_Setup.sql
-- Description: Reconciles dbo.GP_AttendanceCorrections, creates approval history
--              table dbo.GP_AttendanceCorrectionApprovals, establishes indexes,
--              and registers AccessIDs 6004, 6005, and 6006 in dbo.GP_AccessList.
-- Compatibility: Microsoft SQL Server 2016+ / 2022 / 2025 (Local Docker & Production)
-- Author: SE-Group-Project Team
-- Safe & Idempotent: Does NOT drop or recreate existing tables.
-- ============================================================================

SET NOCOUNT ON;
PRINT '----------------------------------------------------------------------';
PRINT 'Starting Attendance Correction Table Reconciliation & Setup...';
PRINT '----------------------------------------------------------------------';

-- ============================================================================
-- 1. Table: dbo.GP_AttendanceCorrections
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AttendanceCorrections] (
        [AttendanceCorrectionID]     BIGINT IDENTITY(1,1) PRIMARY KEY,
        [CorrectionRequestNumber]    NVARCHAR(50)         NULL,
        [AttendanceRecordID]         BIGINT               NOT NULL,
        [EmployeeID]                 INT                  NOT NULL,
        [CorrectionType]             VARCHAR(30)          NOT NULL DEFAULT 'CHECK_IN_AND_OUT',
        [OriginalCheckIn]            DATETIME2(0)         NULL,
        [OriginalCheckOut]           DATETIME2(0)         NULL,
        [RequestedCheckIn]           DATETIME2(0)         NULL,
        [RequestedCheckOut]          DATETIME2(0)         NULL,
        [OriginalAttendanceStatus]   NVARCHAR(50)         NULL,
        [RequestedAttendanceStatus]  NVARCHAR(50)         NULL,
        [ReasonCode]                 NVARCHAR(50)         NULL,
        [Reason]                     NVARCHAR(1000)       NOT NULL,
        [SupportingDocumentPath]     NVARCHAR(500)        NULL,
        [RequestStatus]              NVARCHAR(50)         NOT NULL DEFAULT N'PENDING_MANAGER',
        [CurrentApprovalLevel]       INT                  NOT NULL DEFAULT 1,
        [ApproverEmployeeID]         INT                  NULL,
        [ApproverLoginID]            NVARCHAR(50)         NULL,
        [ApprovalComments]           NVARCHAR(1000)       NULL,
        [DecisionDate]               DATETIME             NULL,
        [ManagerEmployeeID]          INT                  NULL,
        [ManagerDecision]            NVARCHAR(50)         NULL,
        [ManagerComments]            NVARCHAR(1000)       NULL,
        [ManagerDecisionDate]        DATETIME             NULL,
        [HRApproverEmployeeID]       INT                  NULL,
        [HRDecision]                 NVARCHAR(50)         NULL,
        [HRComments]                 NVARCHAR(1000)       NULL,
        [HRDecisionDate]             DATETIME             NULL,
        [AppliedDate]                DATETIME             NULL,
        [AppliedBy]                  NVARCHAR(100)        NULL,
        [CancellationReason]         NVARCHAR(500)        NULL,
        [RequestedDate]              DATETIME             NOT NULL DEFAULT GETDATE(),
        [IsActive]                   BIT                  NOT NULL DEFAULT 1,
        [CreatedBy]                  NVARCHAR(100)        NULL,
        [CreatedDate]                DATETIME             NOT NULL DEFAULT GETDATE(),
        [UpdatedDate]                DATETIME             NULL,
        [UpdatedBy]                  NVARCHAR(100)        NULL,
        CONSTRAINT FK_GP_AttCorr_Record FOREIGN KEY ([AttendanceRecordID]) REFERENCES [dbo].[GP_AttendanceRecords]([AttendanceRecordID]),
        CONSTRAINT FK_GP_AttCorr_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT '  + Created table dbo.GP_AttendanceCorrections.';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_AttendanceCorrections already exists. Reconciling columns...';

    -- Add missing columns safely
    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'CorrectionRequestNumber') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [CorrectionRequestNumber] NVARCHAR(50) NULL;
        PRINT '    + Added column CorrectionRequestNumber';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'CorrectionType') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [CorrectionType] VARCHAR(30) NOT NULL CONSTRAINT DF_GP_AttCorr_Type DEFAULT 'CHECK_IN_AND_OUT';
        PRINT '    + Added column CorrectionType';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'OriginalCheckIn') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [OriginalCheckIn] DATETIME2(0) NULL;
        PRINT '    + Added column OriginalCheckIn';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'OriginalCheckOut') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [OriginalCheckOut] DATETIME2(0) NULL;
        PRINT '    + Added column OriginalCheckOut';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'OriginalAttendanceStatus') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [OriginalAttendanceStatus] NVARCHAR(50) NULL;
        PRINT '    + Added column OriginalAttendanceStatus';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'RequestedAttendanceStatus') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [RequestedAttendanceStatus] NVARCHAR(50) NULL;
        PRINT '    + Added column RequestedAttendanceStatus';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'ReasonCode') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [ReasonCode] NVARCHAR(50) NULL;
        PRINT '    + Added column ReasonCode';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'SupportingDocumentPath') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [SupportingDocumentPath] NVARCHAR(500) NULL;
        PRINT '    + Added column SupportingDocumentPath';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'CurrentApprovalLevel') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [CurrentApprovalLevel] INT NOT NULL CONSTRAINT DF_GP_AttCorr_Level DEFAULT 1;
        PRINT '    + Added column CurrentApprovalLevel';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'ManagerEmployeeID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [ManagerEmployeeID] INT NULL;
        PRINT '    + Added column ManagerEmployeeID';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'ManagerDecision') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [ManagerDecision] NVARCHAR(50) NULL;
        PRINT '    + Added column ManagerDecision';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'ManagerComments') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [ManagerComments] NVARCHAR(1000) NULL;
        PRINT '    + Added column ManagerComments';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'ManagerDecisionDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [ManagerDecisionDate] DATETIME NULL;
        PRINT '    + Added column ManagerDecisionDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'HRApproverEmployeeID') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [HRApproverEmployeeID] INT NULL;
        PRINT '    + Added column HRApproverEmployeeID';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'HRDecision') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [HRDecision] NVARCHAR(50) NULL;
        PRINT '    + Added column HRDecision';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'HRComments') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [HRComments] NVARCHAR(1000) NULL;
        PRINT '    + Added column HRComments';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'HRDecisionDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [HRDecisionDate] DATETIME NULL;
        PRINT '    + Added column HRDecisionDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'AppliedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [AppliedDate] DATETIME NULL;
        PRINT '    + Added column AppliedDate';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'AppliedBy') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [AppliedBy] NVARCHAR(100) NULL;
        PRINT '    + Added column AppliedBy';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'CancellationReason') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [CancellationReason] NVARCHAR(500) NULL;
        PRINT '    + Added column CancellationReason';
    END

    IF COL_LENGTH(N'[dbo].[GP_AttendanceCorrections]', N'CreatedDate') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_AttendanceCorrections] ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_GP_AttCorr_CreatedDate DEFAULT GETDATE();
        PRINT '    + Added column CreatedDate';
    END
END;

-- ============================================================================
-- 2. Table: dbo.GP_AttendanceCorrectionApprovals (Approval History)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AttendanceCorrectionApprovals]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AttendanceCorrectionApprovals] (
        [ApprovalID]                 BIGINT IDENTITY(1,1) PRIMARY KEY,
        [AttendanceCorrectionID]     BIGINT               NOT NULL,
        [ApprovalLevel]              INT                  NOT NULL, -- 1 = Manager, 2 = HR
        [ApproverEmployeeID]         INT                  NOT NULL,
        [ApproverLoginID]            NVARCHAR(50)         NULL,
        [Decision]                   NVARCHAR(50)         NOT NULL, -- APPROVED, REJECTED, RETURNED
        [Comments]                   NVARCHAR(1000)       NULL,
        [DecisionDate]               DATETIME             NOT NULL DEFAULT GETDATE(),
        [CreatedDate]                DATETIME             NOT NULL DEFAULT GETDATE(),
        [CreatedBy]                  NVARCHAR(100)        NULL,
        CONSTRAINT FK_GP_AttCorrApp_Corr FOREIGN KEY ([AttendanceCorrectionID]) REFERENCES [dbo].[GP_AttendanceCorrections]([AttendanceCorrectionID]),
        CONSTRAINT FK_GP_AttCorrApp_Emp FOREIGN KEY ([ApproverEmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT '  + Created table dbo.GP_AttendanceCorrectionApprovals.';
END
ELSE
BEGIN
    PRINT '  = Table dbo.GP_AttendanceCorrectionApprovals already exists.';
END;

-- ============================================================================
-- 3. Indexes & Uniqueness Protections
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceCorrections_RecordStatus' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceCorrections_RecordStatus]
        ON [dbo].[GP_AttendanceCorrections]([AttendanceRecordID], [RequestStatus]);
    PRINT '  + Created index IX_GP_AttendanceCorrections_RecordStatus';
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceCorrections_EmpDate' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceCorrections_EmpDate]
        ON [dbo].[GP_AttendanceCorrections]([EmployeeID], [RequestedDate]);
    PRINT '  + Created index IX_GP_AttendanceCorrections_EmpDate';
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceCorrections_ReqNum' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceCorrections_ReqNum]
        ON [dbo].[GP_AttendanceCorrections]([CorrectionRequestNumber]);
    PRINT '  + Created index IX_GP_AttendanceCorrections_ReqNum';
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceCorrections_ManagerQueue' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceCorrections_ManagerQueue]
        ON [dbo].[GP_AttendanceCorrections]([ManagerEmployeeID], [CurrentApprovalLevel], [RequestStatus]);
    PRINT '  + Created index IX_GP_AttendanceCorrections_ManagerQueue';
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceCorrections_HRQueue' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceCorrections_HRQueue]
        ON [dbo].[GP_AttendanceCorrections]([CurrentApprovalLevel], [RequestStatus]);
    PRINT '  + Created index IX_GP_AttendanceCorrections_HRQueue';
END;

-- Filtered unique index: Prevent duplicate active pending requests for the same attendance record
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_GP_AttendanceCorrections_ActivePending' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_AttendanceCorrections_ActivePending]
        ON [dbo].[GP_AttendanceCorrections]([AttendanceRecordID])
        WHERE [RequestStatus] IN ('PENDING_MANAGER', 'PENDING_HR', 'RETURNED') AND [IsActive] = 1;
    PRINT '  + Created unique filtered index UQ_GP_AttendanceCorrections_ActivePending';
END;

-- Approval history index
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GP_AttendanceCorrectionApprovals_Corr' AND object_id = OBJECT_ID(N'[dbo].[GP_AttendanceCorrectionApprovals]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_AttendanceCorrectionApprovals_Corr]
        ON [dbo].[GP_AttendanceCorrectionApprovals]([AttendanceCorrectionID], [ApprovalLevel]);
    PRINT '  + Created index IX_GP_AttendanceCorrectionApprovals_Corr';
END;

-- ============================================================================
-- 4. Register AccessIDs in dbo.GP_AccessList
-- ============================================================================
-- AccessID 6004: My Attendance Corrections (Employee) -> /main/attendance/my-corrections
-- AccessID 6005: Attendance Correction Approvals (Manager/HR) -> /main/attendance/correction-approvals
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    -- AccessID 6004
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 6004)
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
            6004,
            6, -- Attendance Module
            N'Attendance',
            N'My Attendance Corrections',
            N'/main/attendance/my-corrections',
            6, -- Attendance Menu
            4,
            1
        );
        PRINT '  + Registered AccessID 6004 (My Attendance Corrections) in dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [ModuleID]      = 6,
            [ModuleName]    = N'Attendance',
            [FunctionName]  = N'My Attendance Corrections',
            [NavigationURL] = N'/main/attendance/my-corrections',
            [MenuID]        = 6,
            [DisplayOrder]  = 4,
            [IsActive]      = 1
        WHERE [AccessID] = 6004;
        PRINT '  = AccessID 6004 synchronized in dbo.GP_AccessList.';
    END

    -- AccessID 6005 (Retired Manager-only step; kept inactive for historical audit reference)
    IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 6005)
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [ModuleID]      = 6,
            [ModuleName]    = N'Attendance',
            [FunctionName]  = N'Manager Attendance Correction Approvals (Retired)',
            [NavigationURL] = N'/main/attendance/correction-approvals',
            [MenuID]        = 6,
            [DisplayOrder]  = 5,
            [IsActive]      = 0
        WHERE [AccessID] = 6005;
        PRINT '  = Retired AccessID 6005 (Manager Attendance Correction Approvals) in dbo.GP_AccessList.';
    END

    -- AccessID 6006 (HR Correction Approvals - Single Authoritative Approval Step)
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 6006)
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
            6006,
            6, -- Attendance Module
            N'Attendance',
            N'HR Correction Approvals',
            N'/main/attendance/correction-approvals',
            6, -- Attendance Menu
            6,
            1
        );
        PRINT '  + Registered AccessID 6006 (HR Correction Approvals) in dbo.GP_AccessList.';
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [ModuleID]      = 6,
            [ModuleName]    = N'Attendance',
            [FunctionName]  = N'HR Correction Approvals',
            [NavigationURL] = N'/main/attendance/correction-approvals',
            [MenuID]        = 6,
            [DisplayOrder]  = 6,
            [IsActive]      = 1
        WHERE [AccessID] = 6006;
        PRINT '  = AccessID 6006 (HR Correction Approvals) synchronized in dbo.GP_AccessList.';
    END

    -- Dynamic Role Resolution: Grant 6004 and 6006 to Administrator role
    DECLARE @AdminRoleID INT = NULL;

    SELECT TOP 1 @AdminRoleID = [RoleID]
    FROM [dbo].[GP_UserRoles]
    WHERE LTRIM(RTRIM(LOWER([RoleName]))) IN ('system administrators', 'system administrator', 'administrator')
    ORDER BY CASE
        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrators' THEN 1
        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator' THEN 2
        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator' THEN 3
        ELSE 4
    END;

    IF @AdminRoleID IS NOT NULL AND OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        -- Grant 6004
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6004
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6004, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 6004 to Administrator RoleID: ' + CAST(@AdminRoleID AS NVARCHAR(10));
        END

        -- Grant 6006
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
            WHERE [RoleID] = @AdminRoleID AND [AccessID] = 6006
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@AdminRoleID, 6006, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 6006 to Administrator RoleID: ' + CAST(@AdminRoleID AS NVARCHAR(10));
        END
    END

    -- Dynamic Role Resolution: Grant 6006 to HR Roles (do NOT grant 6006 to general Manager roles!)
    DECLARE @HrRoleID INT = NULL;
    SELECT TOP 1 @HrRoleID = [RoleID]
    FROM [dbo].[GP_UserRoles]
    WHERE (LTRIM(RTRIM(LOWER([RoleName]))) LIKE '%hr%' 
       OR LTRIM(RTRIM(LOWER([RoleName]))) LIKE '%human resource%')
      AND LTRIM(RTRIM(LOWER([RoleName]))) NOT LIKE '%system administrator%'
      AND LTRIM(RTRIM(LOWER([RoleName]))) NOT LIKE '%administrator%'
    ORDER BY [RoleID] ASC;

    IF @HrRoleID IS NOT NULL AND OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[RoleWiseMenuAccess]
            WHERE [RoleID] = @HrRoleID AND [AccessID] = 6006
        )
        BEGIN
            INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
            VALUES (@HrRoleID, 6006, 1, 'System', GETDATE());
            PRINT '  + Granted AccessID 6006 to HR RoleID: ' + CAST(@HrRoleID AS NVARCHAR(10));
        END
    END

    -- Migrate any existing active PENDING_MANAGER requests into PENDING_HR (Level 2) preserving all details and history
    UPDATE [dbo].[GP_AttendanceCorrections]
    SET [RequestStatus]        = N'PENDING_HR',
        [CurrentApprovalLevel] = 2,
        [UpdatedDate]          = GETDATE(),
        [UpdatedBy]            = 'SystemMigration'
    WHERE [IsActive] = 1
      AND [RequestStatus] = N'PENDING_MANAGER';
    IF @@ROWCOUNT > 0
        PRINT '  = Migrated active PENDING_MANAGER attendance correction requests to PENDING_HR.';
END;

PRINT '----------------------------------------------------------------------';
PRINT 'Attendance Correction Table Reconciliation & Setup Completed Successfully.';
PRINT '----------------------------------------------------------------------';
GO

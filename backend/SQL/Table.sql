/*
    GroupProject HR, Leave, Attendance and Payroll database tables

    Design decision:
      - Relationship/foreign-key ID columns are included.
      - No FOREIGN KEY ... REFERENCES constraints are created.
      - Relationships are resolved with joins using the ID columns.
      - Primary keys and identity columns are retained for stable identifiers.
      - The script is idempotent and skips tables that already exist.

    Review existing tables before execution. This script does not alter an
    existing table when its column structure differs from this definition.
*/

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO

SET QUOTED_IDENTIFIER ON;
GO

SET XACT_ABORT ON;
GO

PRINT 'Starting GroupProject HR table deployment...';
GO

/* ========================================================================== */
/* 01. AuditTrail                                                             */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[AuditTrail]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[AuditTrail]
        (
            [AuditId]         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [TableName]       NVARCHAR(100) NOT NULL,
            [RecordId]        NVARCHAR(100) NULL,
            [ActionType]      VARCHAR(20) NOT NULL,
            [OldValues]       NVARCHAR(MAX) NULL,
            [NewValues]       NVARCHAR(MAX) NULL,
            [AffectedColumns] NVARCHAR(MAX) NULL,
            [Module]          NVARCHAR(100) NULL,
            [Narration]       NVARCHAR(MAX) NULL,
            [UserId]          NVARCHAR(100) NULL,
            [UserRole]        NVARCHAR(100) NULL,
            [IPAddress]       VARCHAR(50) NULL,
            [UserAgent]       NVARCHAR(500) NULL,
            [TimestampUtc]    DATETIME2(7) NOT NULL DEFAULT SYSUTCDATETIME()
        );

        CREATE INDEX [IX_AuditTrail_TableDate]
            ON [dbo].[AuditTrail] ([TableName], [TimestampUtc] DESC);

        CREATE INDEX [IX_AuditTrail_UserDate]
            ON [dbo].[AuditTrail] ([UserId], [TimestampUtc] DESC);

        PRINT 'Created dbo.AuditTrail';
    END;
GO

/* ========================================================================== */
/* 02. ClientTitle                                                            */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[ClientTitle]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[ClientTitle]
        (
            [TitleID]          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [TitleDescription] NVARCHAR(50) NOT NULL,
            [IsActive]         BIT NOT NULL DEFAULT 1,
            [CreatedDate]      DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]        NVARCHAR(100) NULL,
            [UpdatedDate]      DATETIME NULL,
            [UpdatedBy]        NVARCHAR(100) NULL
        );

        PRINT 'Created dbo.ClientTitle';
    END;
GO

/* ========================================================================== */
/* 03. ErrorLog                                                               */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[ErrorLog]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[ErrorLog]
        (
            [ErrorLogID]    BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [Module]        NVARCHAR(100) NULL,
            [ProcName]      NVARCHAR(256) NULL,
            [ErrorNumber]   INT NULL,
            [ErrorSeverity] INT NULL,
            [ErrorState]    INT NULL,
            [ErrorLine]     INT NULL,
            [ErrorMessage]  NVARCHAR(MAX) NULL,
            [ErrorProcedure] NVARCHAR(256) NULL,
            [UserID]        NVARCHAR(100) NULL,
            [IPAddress]     VARCHAR(50) NULL,
            [CreatedDate]   DATETIME2(7) NOT NULL DEFAULT SYSUTCDATETIME()
        );

        PRINT 'Created dbo.ErrorLog';
    END;
GO

/* ========================================================================== */
/* 04. GP_UserRoles                                                           */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_UserRoles]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_UserRoles]
        (
            [RoleID]      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [RoleName]    NVARCHAR(200) NOT NULL,
            [Description] NVARCHAR(500) NULL,
            [IsActive]    BIT NOT NULL DEFAULT 1,
            [CreatedDate] DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]   NVARCHAR(100) NULL,
            [UpdatedDate] DATETIME NULL,
            [UpdatedBy]   NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_UserRoles_RoleName]
            ON [dbo].[GP_UserRoles] ([RoleName]);

        PRINT 'Created dbo.GP_UserRoles';
    END;
GO

/* ========================================================================== */
/* 05. GP_Users                                                               */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_Users]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_Users]
        (
            [LoginID]                 NVARCHAR(50) NOT NULL PRIMARY KEY,
            [UserName]                NVARCHAR(256) NOT NULL,
            [FullName]                VARCHAR(300) NULL,
            [UserTitle]               INT NULL,
            [NIC]                     VARCHAR(20) NULL,
            [DisplayName]             VARCHAR(150) NULL,
            [ContactNumber]           NVARCHAR(20) NULL,
            [Email]                   NVARCHAR(256) NULL,
            [PasswordHash]            NVARCHAR(500) NOT NULL,
            [FailedLoginAttemptCount] INT NOT NULL DEFAULT 0,
            [LastFailedLoginDate]     DATETIME NULL,
            [IsLockedOut]             BIT NOT NULL DEFAULT 0,
            [IsLockedPermanently]     BIT NOT NULL DEFAULT 0,
            [PermanentlyLockedDate]   DATETIME NULL,
            [LoginMessage]            NVARCHAR(500) NULL,
            [LastLoginDate]           DATETIME NULL,
            [LastPasswordChangedDate] DATETIME NULL,
            [IsPwdChanged]            SMALLINT NOT NULL DEFAULT 0,
            [IsActive]                BIT NOT NULL DEFAULT 1,
            [CreatedAt]               DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]               NVARCHAR(100) NULL,
            [UpdatedAt]               DATETIME NULL,
            [UpdatedBy]               NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_Users_UserName]
            ON [dbo].[GP_Users] ([UserName]);

        CREATE INDEX [IX_GP_Users_Email]
            ON [dbo].[GP_Users] ([Email]);

        PRINT 'Created dbo.GP_Users';
    END;
GO

/* ========================================================================== */
/* 06. GP_RoleWiseUsers                                                       */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_RoleWiseUsers]
        (
            [RoleWiseUserID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [RoleID]         INT NOT NULL,
            [UserID]         NVARCHAR(50) NOT NULL,
            [IsActive]       BIT NOT NULL DEFAULT 1,
            [AddedBy]        NVARCHAR(100) NULL,
            [AddedDate]      DATETIME NOT NULL DEFAULT GETDATE(),
            [UpdatedBy]      NVARCHAR(100) NULL,
            [UpdatedDate]    DATETIME NULL
        );

        CREATE INDEX [IX_GP_RoleWiseUsers_RoleUser]
            ON [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID]);

        PRINT 'Created dbo.GP_RoleWiseUsers';
    END;
GO

/* ========================================================================== */
/* 07. GP_Departments                                                         */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_Departments]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_Departments]
        (
            [DepartmentID]   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [DepartmentCode] NVARCHAR(50) NULL,
            [DepartmentName] NVARCHAR(200) NOT NULL,
            [Description]    NVARCHAR(500) NULL,
            [ManagerEmployeeID] INT NULL,
            [IsActive]       BIT NOT NULL DEFAULT 1,
            [CreatedDate]    DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]      NVARCHAR(100) NULL,
            [UpdatedDate]    DATETIME NULL,
            [UpdatedBy]      NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_Departments_Name]
            ON [dbo].[GP_Departments] ([DepartmentName]);

        PRINT 'Created dbo.GP_Departments';
    END;
GO

/* ========================================================================== */
/* 08. GP_Designations                                                        */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_Designations]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_Designations]
        (
            [DesignationID]   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [DesignationCode] NVARCHAR(50) NULL,
            [DesignationName] NVARCHAR(200) NOT NULL,
            [DepartmentID]    INT NULL,
            [Description]     NVARCHAR(500) NULL,
            [IsActive]        BIT NOT NULL DEFAULT 1,
            [CreatedDate]     DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]       NVARCHAR(100) NULL,
            [UpdatedDate]     DATETIME NULL,
            [UpdatedBy]       NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_Designations_Department]
            ON [dbo].[GP_Designations] ([DepartmentID], [DesignationName]);

        PRINT 'Created dbo.GP_Designations';
    END;
GO

/* ========================================================================== */
/* 09. GP_Employees                                                           */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_Employees]
        (
            [EmployeeID]          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [EmployeeNumber]      NVARCHAR(50) NOT NULL,
            [LoginID]             NVARCHAR(50) NULL,
            [BiometricEmployeeCode] NVARCHAR(100) NULL,
            [FirstName]           NVARCHAR(150) NOT NULL,
            [LastName]            NVARCHAR(150) NULL,
            [DisplayName]         NVARCHAR(300) NULL,
            [NIC]                 NVARCHAR(20) NULL,
            [DateOfBirth]         DATE NULL,
            [Gender]              NVARCHAR(30) NULL,
            [Email]               NVARCHAR(256) NULL,
            [ContactNumber]       NVARCHAR(20) NULL,
            [Address]             NVARCHAR(500) NULL,
            [DepartmentID]        INT NULL,
            [DesignationID]       INT NULL,
            [ManagerEmployeeID]   INT NULL,
            [EmploymentType]      NVARCHAR(50) NULL,
            [HireDate]            DATE NULL,
            [TerminationDate]     DATE NULL,
            [EmploymentStatus]    NVARCHAR(50) NOT NULL DEFAULT N'Active',
            [IsActive]            BIT NOT NULL DEFAULT 1,
            [CreatedDate]         DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]           NVARCHAR(100) NULL,
            [UpdatedDate]         DATETIME NULL,
            [UpdatedBy]           NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_Employees_EmployeeNumber]
            ON [dbo].[GP_Employees] ([EmployeeNumber]);

        CREATE INDEX [IX_GP_Employees_Department]
            ON [dbo].[GP_Employees] ([DepartmentID], [IsActive]);

        CREATE INDEX [IX_GP_Employees_BiometricCode]
            ON [dbo].[GP_Employees] ([BiometricEmployeeCode]);

        PRINT 'Created dbo.GP_Employees';
    END;
GO

/* ========================================================================== */
/* 09A. GP_EmployeeDocuments                                                  */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_EmployeeDocuments]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_EmployeeDocuments]
        (
            [EmployeeDocumentID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [EmployeeID]         INT NOT NULL,
            [DocumentType]       NVARCHAR(30) NOT NULL,
            [OriginalFileName]   NVARCHAR(260) NOT NULL,
            [StoredFileName]     NVARCHAR(100) NOT NULL,
            [ContentType]        NVARCHAR(100) NOT NULL,
            [FileSize]           BIGINT NOT NULL,
            [Notes]              NVARCHAR(500) NULL,
            [UploadedBy]         NVARCHAR(100) NULL,
            [UploadedDate]       DATETIME2(0) NOT NULL DEFAULT SYSUTCDATETIME(),
            [IsActive]           BIT NOT NULL DEFAULT 1,
            [ArchivedBy]         NVARCHAR(100) NULL,
            [ArchivedDate]       DATETIME2(0) NULL,
            CONSTRAINT [FK_GP_EmployeeDocuments_Employee] FOREIGN KEY ([EmployeeID])
                REFERENCES [dbo].[GP_Employees] ([EmployeeID]),
            CONSTRAINT [CK_GP_EmployeeDocuments_Type] CHECK ([DocumentType] IN (N'NIC', N'BANK_BOOK', N'CONTRACT', N'CERTIFICATE', N'OTHER')),
            CONSTRAINT [CK_GP_EmployeeDocuments_FileSize] CHECK ([FileSize] > 0 AND [FileSize] <= 5242880)
        );

        CREATE UNIQUE INDEX [UX_GP_EmployeeDocuments_StoredFileName]
            ON [dbo].[GP_EmployeeDocuments] ([StoredFileName]);

        CREATE INDEX [IX_GP_EmployeeDocuments_Employee_Active]
            ON [dbo].[GP_EmployeeDocuments] ([EmployeeID], [IsActive], [UploadedDate] DESC);

        PRINT 'Created dbo.GP_EmployeeDocuments';
    END;
GO

/* ========================================================================== */
/* 10. GP_LeaveTypes                                                          */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_LeaveTypes]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_LeaveTypes]
        (
            [LeaveTypeID]       INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [LeaveTypeCode]     NVARCHAR(50) NULL,
            [LeaveTypeName]     NVARCHAR(150) NOT NULL,
            [DefaultDays]       DECIMAL(10,2) NOT NULL DEFAULT 0,
            [IsPaid]            BIT NOT NULL DEFAULT 1,
            [RequiresDocument]  BIT NOT NULL DEFAULT 0,
            [AllowHalfDay]      BIT NOT NULL DEFAULT 1,
            [CarryForwardDays]  DECIMAL(10,2) NOT NULL DEFAULT 0,
            [Description]       NVARCHAR(500) NULL,
            [IsActive]          BIT NOT NULL DEFAULT 1,
            [CreatedDate]       DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]         NVARCHAR(100) NULL,
            [UpdatedDate]       DATETIME NULL,
            [UpdatedBy]         NVARCHAR(100) NULL
        );

        PRINT 'Created dbo.GP_LeaveTypes';
    END;
GO

/* ========================================================================== */
/* 11. GP_EmployeeLeaveBalances                                               */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_EmployeeLeaveBalances]
        (
            [LeaveBalanceID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [EmployeeID]     INT NOT NULL,
            [LeaveTypeID]    INT NOT NULL,
            [LeaveYear]      INT NOT NULL,
            [AllocatedDays]  DECIMAL(10,2) NOT NULL DEFAULT 0,
            [CarriedDays]    DECIMAL(10,2) NOT NULL DEFAULT 0,
            [UsedDays]       DECIMAL(10,2) NOT NULL DEFAULT 0,
            [PendingDays]    DECIMAL(10,2) NOT NULL DEFAULT 0,
            [AdjustedDays]   DECIMAL(10,2) NOT NULL DEFAULT 0,
            [IsActive]       BIT NOT NULL DEFAULT 1,
            [CreatedDate]    DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]      NVARCHAR(100) NULL,
            [UpdatedDate]    DATETIME NULL,
            [UpdatedBy]      NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_EmployeeLeaveBalances_EmployeeYear]
            ON [dbo].[GP_EmployeeLeaveBalances]
                ([EmployeeID], [LeaveYear], [LeaveTypeID]);

        PRINT 'Created dbo.GP_EmployeeLeaveBalances';
    END;
GO

/* ========================================================================== */
/* 12. GP_LeaveRequests                                                       */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_LeaveRequests]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_LeaveRequests]
        (
            [LeaveRequestID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [RequestNumber]  NVARCHAR(50) NULL,
            [EmployeeID]     INT NOT NULL,
            [LeaveTypeID]    INT NOT NULL,
            [StartDate]      DATE NOT NULL,
            [EndDate]        DATE NOT NULL,
            [RequestedDays]  DECIMAL(10,2) NOT NULL,
            [IsHalfDay]      BIT NOT NULL DEFAULT 0,
            [HalfDayPeriod]  NVARCHAR(20) NULL,
            [Reason]         NVARCHAR(1000) NULL,
            [AttachmentPath] NVARCHAR(1000) NULL,
            [RequestStatus]  NVARCHAR(50) NOT NULL DEFAULT N'Pending',
            [CurrentApprovalLevel] INT NOT NULL DEFAULT 1,
            [SubmittedDate]  DATETIME NOT NULL DEFAULT GETDATE(),
            [CancelledDate]  DATETIME NULL,
            [IsActive]       BIT NOT NULL DEFAULT 1,
            [CreatedDate]    DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]      NVARCHAR(100) NULL,
            [UpdatedDate]    DATETIME NULL,
            [UpdatedBy]      NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_LeaveRequests_EmployeeStatus]
            ON [dbo].[GP_LeaveRequests]
                ([EmployeeID], [RequestStatus], [StartDate]);

        PRINT 'Created dbo.GP_LeaveRequests';
    END;
GO

/* ========================================================================== */
/* 13. GP_LeaveRequestApprovals                                               */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_LeaveRequestApprovals]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_LeaveRequestApprovals]
        (
            [LeaveApprovalID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [LeaveRequestID]  BIGINT NOT NULL,
            [ApprovalLevel]   INT NOT NULL,
            [ApproverEmployeeID] INT NULL,
            [ApproverLoginID] NVARCHAR(50) NULL,
            [Decision]        NVARCHAR(50) NOT NULL DEFAULT N'Pending',
            [Comments]        NVARCHAR(1000) NULL,
            [DecisionDate]    DATETIME NULL,
            [IsActive]        BIT NOT NULL DEFAULT 1,
            [CreatedDate]     DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]       NVARCHAR(100) NULL,
            [UpdatedDate]     DATETIME NULL,
            [UpdatedBy]       NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_LeaveRequestApprovals_Request]
            ON [dbo].[GP_LeaveRequestApprovals]
                ([LeaveRequestID], [ApprovalLevel], [Decision]);

        PRINT 'Created dbo.GP_LeaveRequestApprovals';
    END;
GO

/* ========================================================================== */
/* 14. GP_WorkShifts                                                          */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_WorkShifts]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_WorkShifts]
        (
            [ShiftID]          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [ShiftCode]        NVARCHAR(50) NULL,
            [ShiftName]        NVARCHAR(150) NOT NULL,
            [StartTime]        TIME(0) NOT NULL,
            [EndTime]          TIME(0) NOT NULL,
            [BreakMinutes]     INT NOT NULL DEFAULT 0,
            [GracePeriodMinutes] INT NOT NULL DEFAULT 0,
            [MinimumWorkMinutes] INT NULL,
            [IsNightShift]     BIT NOT NULL DEFAULT 0,
            [IsActive]         BIT NOT NULL DEFAULT 1,
            [CreatedDate]      DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]        NVARCHAR(100) NULL,
            [UpdatedDate]      DATETIME NULL,
            [UpdatedBy]        NVARCHAR(100) NULL
        );

        PRINT 'Created dbo.GP_WorkShifts';
    END;
GO

/* ========================================================================== */
/* 15. GP_EmployeeShiftAssignments                                            */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_EmployeeShiftAssignments]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_EmployeeShiftAssignments]
        (
            [ShiftAssignmentID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [EmployeeID]        INT NOT NULL,
            [ShiftID]           INT NOT NULL,
            [EffectiveFrom]     DATE NOT NULL,
            [EffectiveTo]       DATE NULL,
            [IsActive]          BIT NOT NULL DEFAULT 1,
            [CreatedDate]       DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]         NVARCHAR(100) NULL,
            [UpdatedDate]       DATETIME NULL,
            [UpdatedBy]         NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_EmployeeShiftAssignments_Employee]
            ON [dbo].[GP_EmployeeShiftAssignments]
                ([EmployeeID], [EffectiveFrom], [EffectiveTo]);

        PRINT 'Created dbo.GP_EmployeeShiftAssignments';
    END;
GO

/* ========================================================================== */
/* 16. GP_Holidays                                                            */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_Holidays]
        (
            [HolidayID]   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [HolidayName] NVARCHAR(200) NOT NULL,
            [HolidayDate] DATE NOT NULL,
            [HolidayType] NVARCHAR(50) NULL,
            [Description] NVARCHAR(500) NULL,
            [IsRecurring] BIT NOT NULL DEFAULT 0,
            [IsActive]    BIT NOT NULL DEFAULT 1,
            [CreatedDate] DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]   NVARCHAR(100) NULL,
            [UpdatedDate] DATETIME NULL,
            [UpdatedBy]   NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_Holidays_Date]
            ON [dbo].[GP_Holidays] ([HolidayDate], [IsActive]);

        PRINT 'Created dbo.GP_Holidays';
    END;
GO

/* ========================================================================== */
/* 17. GP_BiometricLogs                                                       */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_BiometricLogs]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_BiometricLogs]
        (
            [BiometricLogID]       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [SourceRecordID]       NVARCHAR(150) NULL,
            [BiometricEmployeeCode] NVARCHAR(100) NOT NULL,
            [PunchTime]            DATETIME2(0) NOT NULL,
            [PunchType]            NVARCHAR(30) NULL,
            [DeviceID]             NVARCHAR(100) NULL,
            [DeviceName]           NVARCHAR(200) NULL,
            [LocationName]         NVARCHAR(200) NULL,
            [VerificationMethod]   NVARCHAR(50) NULL,
            [RawData]              NVARCHAR(MAX) NULL,
            [IsProcessed]          BIT NOT NULL DEFAULT 0,
            [ProcessingMessage]    NVARCHAR(1000) NULL,
            [ImportedDate]         DATETIME NOT NULL DEFAULT GETDATE()
        );

        CREATE INDEX [IX_GP_BiometricLogs_EmployeePunch]
            ON [dbo].[GP_BiometricLogs]
                ([BiometricEmployeeCode], [PunchTime]);

        CREATE INDEX [IX_GP_BiometricLogs_Processing]
            ON [dbo].[GP_BiometricLogs] ([IsProcessed], [ImportedDate]);

        PRINT 'Created dbo.GP_BiometricLogs';
    END;
GO

/* ========================================================================== */
/* 18. GP_AttendanceRecords                                                   */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_AttendanceRecords]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_AttendanceRecords]
        (
            [AttendanceRecordID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [EmployeeID]         INT NOT NULL,
            [AttendanceDate]     DATE NOT NULL,
            [ShiftID]            INT NULL,
            [FirstCheckIn]       DATETIME2(0) NULL,
            [LastCheckOut]       DATETIME2(0) NULL,
            [WorkedMinutes]      INT NOT NULL DEFAULT 0,
            [LateMinutes]        INT NOT NULL DEFAULT 0,
            [EarlyDepartureMinutes] INT NOT NULL DEFAULT 0,
            [OvertimeMinutes]    INT NOT NULL DEFAULT 0,
            [AttendanceStatus]   NVARCHAR(50) NOT NULL DEFAULT N'Pending',
            [LeaveRequestID]     BIGINT NULL,
            [IsManualEntry]      BIT NOT NULL DEFAULT 0,
            [ProcessingStatus]   NVARCHAR(50) NULL,
            [Remarks]            NVARCHAR(1000) NULL,
            [IsFinalized]        BIT NOT NULL DEFAULT 0,
            [CreatedDate]        DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]          NVARCHAR(100) NULL,
            [UpdatedDate]        DATETIME NULL,
            [UpdatedBy]          NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_AttendanceRecords_EmployeeDate]
            ON [dbo].[GP_AttendanceRecords]
                ([EmployeeID], [AttendanceDate]);

        CREATE INDEX [IX_GP_AttendanceRecords_StatusDate]
            ON [dbo].[GP_AttendanceRecords]
                ([AttendanceStatus], [AttendanceDate]);

        PRINT 'Created dbo.GP_AttendanceRecords';
    END;
GO

/* ========================================================================== */
/* 19. GP_AttendanceCorrections                                               */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_AttendanceCorrections]
        (
            [AttendanceCorrectionID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [AttendanceRecordID]     BIGINT NOT NULL,
            [EmployeeID]             INT NOT NULL,
            [RequestedCheckIn]       DATETIME2(0) NULL,
            [RequestedCheckOut]      DATETIME2(0) NULL,
            [Reason]                 NVARCHAR(1000) NOT NULL,
            [RequestStatus]          NVARCHAR(50) NOT NULL DEFAULT N'Pending',
            [ApproverEmployeeID]     INT NULL,
            [ApproverLoginID]        NVARCHAR(50) NULL,
            [ApprovalComments]       NVARCHAR(1000) NULL,
            [DecisionDate]           DATETIME NULL,
            [RequestedDate]          DATETIME NOT NULL DEFAULT GETDATE(),
            [IsActive]               BIT NOT NULL DEFAULT 1,
            [CreatedBy]              NVARCHAR(100) NULL,
            [UpdatedDate]            DATETIME NULL,
            [UpdatedBy]              NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_AttendanceCorrections_RecordStatus]
            ON [dbo].[GP_AttendanceCorrections]
                ([AttendanceRecordID], [RequestStatus]);

        PRINT 'Created dbo.GP_AttendanceCorrections';
    END;
GO

/* ========================================================================== */
/* 20. GP_EmployeeSalaryHistory                                               */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_EmployeeSalaryHistory]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_EmployeeSalaryHistory]
        (
            [SalaryHistoryID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [EmployeeID]      INT NOT NULL,
            [BasicSalary]     DECIMAL(18,2) NOT NULL,
            [CurrencyCode]    NVARCHAR(10) NOT NULL DEFAULT N'LKR',
            [EffectiveFrom]   DATE NOT NULL,
            [EffectiveTo]     DATE NULL,
            [IsCurrent]       BIT NOT NULL DEFAULT 1,
            [Remarks]         NVARCHAR(500) NULL,
            [CreatedDate]     DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]       NVARCHAR(100) NULL,
            [UpdatedDate]     DATETIME NULL,
            [UpdatedBy]       NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_EmployeeSalaryHistory_Employee]
            ON [dbo].[GP_EmployeeSalaryHistory]
                ([EmployeeID], [EffectiveFrom], [IsCurrent]);

        PRINT 'Created dbo.GP_EmployeeSalaryHistory';
    END;
GO

/* ========================================================================== */
/* 21. GP_PayrollPeriods                                                      */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_PayrollPeriods]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_PayrollPeriods]
        (
            [PayrollPeriodID] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [PeriodName]      NVARCHAR(100) NOT NULL,
            [PayrollYear]     INT NOT NULL,
            [PayrollMonth]    INT NOT NULL,
            [StartDate]       DATE NOT NULL,
            [EndDate]         DATE NOT NULL,
            [PaymentDate]     DATE NULL,
            [PeriodStatus]    NVARCHAR(50) NOT NULL DEFAULT N'Draft',
            [ProcessedDate]   DATETIME NULL,
            [ApprovedDate]    DATETIME NULL,
            [ApprovedBy]      NVARCHAR(100) NULL,
            [IsActive]        BIT NOT NULL DEFAULT 1,
            [CreatedDate]     DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]       NVARCHAR(100) NULL,
            [UpdatedDate]     DATETIME NULL,
            [UpdatedBy]       NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_PayrollPeriods_YearMonth]
            ON [dbo].[GP_PayrollPeriods]
                ([PayrollYear], [PayrollMonth]);

        PRINT 'Created dbo.GP_PayrollPeriods';
    END;
GO

/* ========================================================================== */
/* 22. GP_PayrollRecords                                                      */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_PayrollRecords]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_PayrollRecords]
        (
            [PayrollRecordID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [PayrollPeriodID] INT NOT NULL,
            [EmployeeID]      INT NOT NULL,
            [SalaryHistoryID] BIGINT NULL,
            [BasicSalary]     DECIMAL(18,2) NOT NULL DEFAULT 0,
            [WorkedDays]      DECIMAL(10,2) NOT NULL DEFAULT 0,
            [LeaveDays]       DECIMAL(10,2) NOT NULL DEFAULT 0,
            [UnpaidLeaveDays] DECIMAL(10,2) NOT NULL DEFAULT 0,
            [OvertimeMinutes] INT NOT NULL DEFAULT 0,
            [OvertimeAmount]  DECIMAL(18,2) NOT NULL DEFAULT 0,
            [AllowanceTotal]  DECIMAL(18,2) NOT NULL DEFAULT 0,
            [DeductionTotal]  DECIMAL(18,2) NOT NULL DEFAULT 0,
            [GrossSalary]     DECIMAL(18,2) NOT NULL DEFAULT 0,
            [NetSalary]       DECIMAL(18,2) NOT NULL DEFAULT 0,
            [PayrollStatus]   NVARCHAR(50) NOT NULL DEFAULT N'Draft',
            [PayslipNumber]   NVARCHAR(100) NULL,
            [PayslipPath]     NVARCHAR(1000) NULL,
            [IsFinalized]     BIT NOT NULL DEFAULT 0,
            [FinalizedDate]   DATETIME NULL,
            [CreatedDate]     DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]       NVARCHAR(100) NULL,
            [UpdatedDate]     DATETIME NULL,
            [UpdatedBy]       NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_PayrollRecords_PeriodEmployee]
            ON [dbo].[GP_PayrollRecords]
                ([PayrollPeriodID], [EmployeeID]);

        PRINT 'Created dbo.GP_PayrollRecords';
    END;
GO

/* ========================================================================== */
/* 23. GP_PayrollItems                                                        */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_PayrollItems]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_PayrollItems]
        (
            [PayrollItemID]   BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [PayrollRecordID] BIGINT NOT NULL,
            [ItemType]        NVARCHAR(50) NOT NULL,
            [ItemCode]        NVARCHAR(50) NULL,
            [ItemName]        NVARCHAR(200) NOT NULL,
            [Quantity]        DECIMAL(18,4) NULL,
            [Rate]            DECIMAL(18,4) NULL,
            [Amount]          DECIMAL(18,2) NOT NULL DEFAULT 0,
            [Remarks]         NVARCHAR(500) NULL,
            [IsActive]        BIT NOT NULL DEFAULT 1,
            [CreatedDate]     DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]       NVARCHAR(100) NULL,
            [UpdatedDate]     DATETIME NULL,
            [UpdatedBy]       NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_PayrollItems_Record]
            ON [dbo].[GP_PayrollItems]
                ([PayrollRecordID], [ItemType]);

        PRINT 'Created dbo.GP_PayrollItems';
    END;
GO

/* ========================================================================== */
/* 24. GP_Notifications                                                       */
/* ========================================================================== */

IF OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[GP_Notifications]
        (
            [NotificationID] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            [LoginID]        NVARCHAR(50) NULL,
            [EmployeeID]     INT NULL,
            [NotificationType] NVARCHAR(100) NULL,
            [Title]          NVARCHAR(300) NOT NULL,
            [Message]        NVARCHAR(MAX) NOT NULL,
            [ReferenceType]  NVARCHAR(100) NULL,
            [ReferenceID]    NVARCHAR(100) NULL,
            [NavigationURL]  NVARCHAR(500) NULL,
            [IsRead]         BIT NOT NULL DEFAULT 0,
            [ReadDate]       DATETIME NULL,
            [IsEmailSent]    BIT NOT NULL DEFAULT 0,
            [EmailSentDate]  DATETIME NULL,
            [IsActive]       BIT NOT NULL DEFAULT 1,
            [CreatedDate]    DATETIME NOT NULL DEFAULT GETDATE(),
            [CreatedBy]      NVARCHAR(100) NULL
        );

        CREATE INDEX [IX_GP_Notifications_UserRead]
            ON [dbo].[GP_Notifications]
                ([LoginID], [IsRead], [CreatedDate] DESC);

        PRINT 'Created dbo.GP_Notifications';
    END;
GO

/* ========================================================================== */
/* Seed basic lookup data                                                     */
/* ========================================================================== */

IF NOT EXISTS (SELECT 1 FROM [dbo].[ClientTitle] WHERE [TitleDescription] = N'Mr.')
    INSERT INTO [dbo].[ClientTitle] ([TitleDescription], [CreatedBy]) VALUES (N'Mr.', N'System');

IF NOT EXISTS (SELECT 1 FROM [dbo].[ClientTitle] WHERE [TitleDescription] = N'Ms.')
    INSERT INTO [dbo].[ClientTitle] ([TitleDescription], [CreatedBy]) VALUES (N'Ms.', N'System');

IF NOT EXISTS (SELECT 1 FROM [dbo].[ClientTitle] WHERE [TitleDescription] = N'Mrs.')
    INSERT INTO [dbo].[ClientTitle] ([TitleDescription], [CreatedBy]) VALUES (N'Mrs.', N'System');

IF NOT EXISTS (SELECT 1 FROM [dbo].[ClientTitle] WHERE [TitleDescription] = N'Dr.')
    INSERT INTO [dbo].[ClientTitle] ([TitleDescription], [CreatedBy]) VALUES (N'Dr.', N'System');
GO

DECLARE @DefaultRoles TABLE ([RoleName] NVARCHAR(200), [Description] NVARCHAR(500));

INSERT INTO @DefaultRoles ([RoleName], [Description])
VALUES
    (N'System Administrator', N'Full system administration access'),
    (N'HR Manager',           N'Employee, leave and attendance administration'),
    (N'Payroll Officer',      N'Payroll processing and payslip access'),
    (N'Line Manager',         N'Team leave and attendance approval access'),
    (N'Standard User',        N'Employee self-service access');

INSERT INTO [dbo].[GP_UserRoles]
(
    [RoleName],
    [Description],
    [IsActive],
    [CreatedBy]
)
SELECT
    source.[RoleName],
    source.[Description],
    1,
    N'System'
FROM @DefaultRoles AS source
WHERE NOT EXISTS
          (
              SELECT 1
              FROM [dbo].[GP_UserRoles] AS target
              WHERE target.[RoleName] = source.[RoleName]
          );
GO

DECLARE @DefaultLeaveTypes TABLE
                           (
                               [LeaveTypeCode] NVARCHAR(50),
                               [LeaveTypeName] NVARCHAR(150),
                               [DefaultDays] DECIMAL(10,2),
                               [IsPaid] BIT,
                               [RequiresDocument] BIT
                           );

INSERT INTO @DefaultLeaveTypes
(
    [LeaveTypeCode],
    [LeaveTypeName],
    [DefaultDays],
    [IsPaid],
    [RequiresDocument]
)
VALUES
    (N'ANNUAL',  N'Annual Leave',  14, 1, 0),
    (N'CASUAL',  N'Casual Leave',   7, 1, 0),
    (N'MEDICAL', N'Medical Leave',  7, 1, 1),
    (N'UNPAID',  N'Unpaid Leave',   0, 0, 0);

INSERT INTO [dbo].[GP_LeaveTypes]
(
    [LeaveTypeCode],
    [LeaveTypeName],
    [DefaultDays],
    [IsPaid],
    [RequiresDocument],
    [CreatedBy]
)
SELECT
    source.[LeaveTypeCode],
    source.[LeaveTypeName],
    source.[DefaultDays],
    source.[IsPaid],
    source.[RequiresDocument],
    N'System'
FROM @DefaultLeaveTypes AS source
WHERE NOT EXISTS
          (
              SELECT 1
              FROM [dbo].[GP_LeaveTypes] AS target
              WHERE target.[LeaveTypeCode] = source.[LeaveTypeCode]
          );
GO

/* ========================================================================== */
/* Verification                                                               */
/* ========================================================================== */

SELECT
    t.[name] AS [TableName],
    SUM(p.[rows]) AS [RowCount]
FROM [sys].[tables] AS t
         INNER JOIN [sys].[partitions] AS p
                    ON p.[object_id] = t.[object_id]
                        AND p.[index_id] IN (0, 1)
WHERE t.[name] IN
      (
       N'AuditTrail',
       N'ClientTitle',
       N'ErrorLog',
       N'GP_AttendanceCorrections',
       N'GP_AttendanceRecords',
       N'GP_BiometricLogs',
       N'GP_Departments',
       N'GP_Designations',
       N'GP_EmployeeLeaveBalances',
       N'GP_Employees',
       N'GP_EmployeeSalaryHistory',
       N'GP_EmployeeShiftAssignments',
       N'GP_Holidays',
       N'GP_LeaveRequestApprovals',
       N'GP_LeaveRequests',
       N'GP_LeaveTypes',
       N'GP_Notifications',
       N'GP_PayrollItems',
       N'GP_PayrollPeriods',
       N'GP_PayrollRecords',
       N'GP_RoleWiseUsers',
       N'GP_UserRoles',
       N'GP_Users',
       N'GP_WorkShifts'
          )
GROUP BY t.[name]
ORDER BY t.[name];
GO

PRINT 'GroupProject HR table deployment completed.';
GO

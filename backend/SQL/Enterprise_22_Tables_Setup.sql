-- ============================================================================
-- GroupProject Database - ALL 22 ENTERPRISE HR, ATTENDANCE & PAYROLL TABLES
-- FINNECT DIGITAL ARCHITECTURE COMPLIANT
-- ============================================================================
-- Complete Idempotent Schema Setup for:
--   1.  Users                     ([dbo].[GP_Users])
--   2.  Roles                     ([dbo].[GP_UserRoles])
--   3.  UserRoles                 ([dbo].[GP_RoleWiseUsers])
--   4.  Employees                 ([dbo].[GP_Employees])
--   5.  Departments               ([dbo].[GP_Departments])
--   6.  Positions                 ([dbo].[GP_Designations])
--   7.  LeaveTypes                ([dbo].[GP_LeaveTypes])
--   8.  EmployeeLeaveBalances     ([dbo].[GP_EmployeeLeaveBalances])
--   9.  LeaveRequests             ([dbo].[GP_LeaveRequests])
--   10. LeaveRequestApprovals     ([dbo].[GP_LeaveRequestApprovals])
--   11. BiometricLogs             ([dbo].[GP_BiometricLogs])
--   12. AttendanceRecords         ([dbo].[GP_AttendanceRecords])
--   13. AttendanceCorrections     ([dbo].[GP_AttendanceCorrections])
--   14. WorkShifts                ([dbo].[GP_WorkShifts])
--   15. EmployeeShiftAssignments  ([dbo].[GP_EmployeeShiftAssignments])
--   16. Holidays                  ([dbo].[GP_Holidays])
--   17. PayrollPeriods            ([dbo].[GP_PayrollPeriods])
--   18. EmployeeSalary            ([dbo].[GP_EmployeeSalaryHistory])
--   19. PayrollRecords            ([dbo].[GP_PayrollRecords])
--   20. PayrollItems              ([dbo].[GP_PayrollItems])
--   21. Notifications             ([dbo].[GP_Notifications])
--   22. AuditLogs                 ([dbo].[AuditTrail])
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing All 22 Enterprise Tables Setup...';
GO

-- ============================================================================
-- PREREQUISITE: [dbo].[ClientTitle] (User Honorifics)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[ClientTitle]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ClientTitle]
    (
        [TitleID]          INT IDENTITY (1,1) PRIMARY KEY,
        [TitleDescription] NVARCHAR(50) NOT NULL,
        [IsActive]         BIT          NOT NULL DEFAULT 1
    )
    PRINT 'Created table: dbo.ClientTitle';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[ClientTitle])
BEGIN
    INSERT INTO [dbo].[ClientTitle] ([TitleDescription], [IsActive])
    VALUES ('Mr.', 1), ('Mrs.', 1), ('Miss', 1), ('Dr.', 1), ('Prof.', 1), ('Rev.', 1);
    PRINT 'Seeded default titles into dbo.ClientTitle';
END
GO

-- ============================================================================
-- 1. TABLE: Users ([dbo].[GP_Users])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_Users]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Users] (
        [LoginID]                   NVARCHAR(50)    NOT NULL CONSTRAINT DF_GP_Users_LoginID DEFAULT (NEWID()) PRIMARY KEY,
        [EmployeeID]                INT             NULL,
        [UserName]                  NVARCHAR(100)   NOT NULL UNIQUE,
        [FullName]                  NVARCHAR(200)   NOT NULL,
        [DisplayName]               NVARCHAR(200)   NULL,
        [UserTitle]                 INT             NULL,
        [NIC]                       VARCHAR(15)     NULL,
        [ContactNumber]             NVARCHAR(20)    NULL,
        [Email]                     NVARCHAR(200)   NULL,
        [UserRole]                  NVARCHAR(50)    NOT NULL CONSTRAINT DF_GP_Users_UserRole DEFAULT 'User',
        [PasswordHash]              NVARCHAR(500)   NOT NULL,
        [isPwdChanged]              SMALLINT        NOT NULL DEFAULT 0,
        [IsLockedOut]               BIT             NOT NULL DEFAULT 0,
        [IsLockedPermanently]       BIT             NOT NULL DEFAULT 0,
        [FailedLoginAttemptCount]   INT             NOT NULL DEFAULT 0,
        [LastFailedLoginDate]       DATETIME        NULL,
        [PermanentlyLockedDate]     DATETIME        NULL,
        [LastPasswordChangedDate]   DATETIME        NULL,
        [LastLoginDate]             DATETIME        NULL,
        [PasswordChangeReminder]    INT             NOT NULL DEFAULT 0,
        [RemainingDaysForExpire]    INT             NOT NULL DEFAULT 90,
        [IsPasswordExpired]         SMALLINT        NOT NULL DEFAULT 0,
        [LoginMessage]              NVARCHAR(500)   NULL,
        [IsActive]                  BIT             NOT NULL DEFAULT 1,
        [CreatedAt]                 DATETIME        NOT NULL DEFAULT GETDATE(),
        [CreatedBy]                 NVARCHAR(100)   NULL,
        [UpdatedAt]                 DATETIME        NULL,
        [UpdatedBy]                 NVARCHAR(100)   NULL,
        CONSTRAINT FK_GP_Users_Title FOREIGN KEY ([UserTitle]) REFERENCES [dbo].[ClientTitle]([TitleID])
    );
    PRINT 'Created table: dbo.GP_Users';
END
ELSE
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'EmployeeID') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [EmployeeID] INT NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'DisplayName') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [DisplayName] NVARCHAR(200) NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'UserTitle') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [UserTitle] INT NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'NIC') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [NIC] VARCHAR(15) NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'ContactNumber') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [ContactNumber] NVARCHAR(20) NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'Email') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [Email] NVARCHAR(200) NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'isPwdChanged') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [isPwdChanged] SMALLINT NOT NULL DEFAULT 0;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'IsLockedOut') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [IsLockedOut] BIT NOT NULL DEFAULT 0;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'IsLockedPermanently') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [IsLockedPermanently] BIT NOT NULL DEFAULT 0;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'FailedLoginAttemptCount') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [FailedLoginAttemptCount] INT NOT NULL DEFAULT 0;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'LastFailedLoginDate') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [LastFailedLoginDate] DATETIME NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'PermanentlyLockedDate') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [PermanentlyLockedDate] DATETIME NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'LastPasswordChangedDate') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [LastPasswordChangedDate] DATETIME NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'LastLoginDate') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [LastLoginDate] DATETIME NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'RemainingDaysForExpire') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [RemainingDaysForExpire] INT NOT NULL DEFAULT 90;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'IsPasswordExpired') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [IsPasswordExpired] SMALLINT NOT NULL DEFAULT 0;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'LoginMessage') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [LoginMessage] NVARCHAR(500) NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'CreatedAt') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [CreatedAt] DATETIME NOT NULL DEFAULT GETDATE();
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [CreatedBy] NVARCHAR(100) NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'UpdatedAt') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [UpdatedAt] DATETIME NULL;
    IF COL_LENGTH(N'[dbo].[GP_Users]', N'UpdatedBy') IS NULL
        ALTER TABLE [dbo].[GP_Users] ADD [UpdatedBy] NVARCHAR(100) NULL;

    IF NOT EXISTS (
        SELECT 1 FROM sys.default_constraints dc
        JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
        WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_Users]') AND c.name = 'LoginID'
    )
    BEGIN
        ALTER TABLE [dbo].[GP_Users] 
        ADD CONSTRAINT DF_GP_Users_LoginID 
        DEFAULT (NEWID()) FOR [LoginID];
        PRINT 'Added default constraint DF_GP_Users_LoginID with NEWID() to dbo.GP_Users.';
    END;
END
GO

-- Seed Default Admin User if not exists
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [UserName] = 'admin' OR [LoginID] = 'USR0001')
BEGIN
    INSERT INTO [dbo].[GP_Users] (
        [LoginID], [UserName], [FullName], [DisplayName], [UserTitle],
        [NIC], [ContactNumber], [Email], [UserRole],
        [PasswordHash], [isPwdChanged], [IsLockedOut], [IsLockedPermanently],
        [FailedLoginAttemptCount], [RemainingDaysForExpire], [IsActive],
        [CreatedAt], [CreatedBy]
    )
    VALUES (
        'USR0001', 'admin', 'System Administrator', 'Administrator', 1,
        '199000000000', '0770000000', 'admin@groupproject.local', 'System Administrator',
        '$argon2id$v=19$m=65536,t=3,p=1$1YyR+3/vP44U1mEw98aC9w$QW19/c5TqH8rW7mH3YxX8G5w+9M9kP4mK5X2Y1Z0W8s', -- Admin@123
        1, 0, 0, 0, 90, 1, GETDATE(), 'System'
    );
    PRINT 'Seeded default admin user.';
END
GO

-- ============================================================================
-- 2. TABLE: Roles ([dbo].[GP_UserRoles])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_UserRoles]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_UserRoles] (
        [RoleID]        INT IDENTITY(1,1)   PRIMARY KEY,
        [RoleName]      NVARCHAR(200)       NOT NULL UNIQUE,
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [CreatedDate]   DATETIME            NOT NULL DEFAULT GETDATE(),
        [CreatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        [UpdatedBy]     NVARCHAR(100)       NULL
    );
    PRINT 'Created table: dbo.GP_UserRoles';
END
GO

INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy])
SELECT src.[RoleName], src.[IsActive], 'System'
FROM (VALUES
    ('System Administrator', 1),
    ('HR Manager', 1),
    ('Department Manager', 1),
    ('Standard Employee', 1)
) AS src ([RoleName], [IsActive])
WHERE NOT EXISTS (
    SELECT 1 FROM [dbo].[GP_UserRoles] ur WHERE ur.[RoleName] = src.[RoleName]
);
GO

-- ============================================================================
-- 3. TABLE: UserRoles ([dbo].[GP_RoleWiseUsers])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_RoleWiseUsers]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_RoleWiseUsers] (
        [RoleID]        INT                 NOT NULL,
        [UserID]        NVARCHAR(50)        NOT NULL, -- Maps to GP_Users.LoginID
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        [UpdatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        CONSTRAINT PK_GP_RoleWiseUsers PRIMARY KEY ([RoleID], [UserID]),
        CONSTRAINT FK_GP_RoleWiseUsers_Role FOREIGN KEY ([RoleID]) REFERENCES [dbo].[GP_UserRoles]([RoleID]),
        CONSTRAINT FK_GP_RoleWiseUsers_User FOREIGN KEY ([UserID]) REFERENCES [dbo].[GP_Users]([LoginID])
    );
    PRINT 'Created table: dbo.GP_RoleWiseUsers';
END
GO

-- Assign admin user to Role 1 (System Administrator)
INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy])
SELECT 1, u.[LoginID], 1, 'System'
FROM [dbo].[GP_Users] u
WHERE (u.[UserName] = 'admin' OR u.[LoginID] = 'USR0001')
  AND NOT EXISTS (
      SELECT 1 FROM [dbo].[GP_RoleWiseUsers] rwu WHERE rwu.[RoleID] = 1 AND rwu.[UserID] = u.[LoginID]
  );
GO

-- ============================================================================
-- 4. TABLE: Departments ([dbo].[GP_Departments])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_Departments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Departments] (
        [DepartmentID]        INT IDENTITY(1,1)   PRIMARY KEY,
        [DepartmentCode]      VARCHAR(20)         NOT NULL UNIQUE,
        [DepartmentName]      NVARCHAR(100)       NOT NULL,
        [ParentDepartmentID]  INT                 NULL,
        [DepartmentHeadID]    INT                 NULL,
        [IsActive]            BIT                 NOT NULL DEFAULT 1,
        [CreatedDate]         DATETIME            NOT NULL DEFAULT GETDATE(),
        [CreatedBy]           NVARCHAR(100)       NULL,
        [UpdatedDate]         DATETIME            NULL,
        [UpdatedBy]           NVARCHAR(100)       NULL,
        CONSTRAINT FK_GP_Departments_Parent FOREIGN KEY ([ParentDepartmentID]) 
            REFERENCES [dbo].[GP_Departments]([DepartmentID])
    );
    PRINT 'Created table: dbo.GP_Departments';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments])
BEGIN
    INSERT INTO [dbo].[GP_Departments] ([DepartmentCode], [DepartmentName], [CreatedBy])
    VALUES 
        ('EXEC', 'Executive Management', 'System'),
        ('IT',   'Information Technology', 'System'),
        ('HR',   'Human Resources', 'System'),
        ('FIN',  'Finance & Accounting', 'System'),
        ('OPS',  'Operations', 'System');
END
GO

-- ============================================================================
-- 5. TABLE: Positions ([dbo].[GP_Designations])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_Designations]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Designations] (
        [DesignationID]       INT IDENTITY(1,1)   PRIMARY KEY,
        [DesignationCode]     VARCHAR(20)         NOT NULL UNIQUE,
        [DesignationTitle]    NVARCHAR(100)       NOT NULL,
        [DepartmentID]        INT                 NULL,
        [JobLevel]            INT                 NOT NULL DEFAULT 1,
        [IsActive]            BIT                 NOT NULL DEFAULT 1,
        [CreatedDate]         DATETIME            NOT NULL DEFAULT GETDATE(),
        [CreatedBy]           NVARCHAR(100)       NULL,
        [UpdatedDate]         DATETIME            NULL,
        [UpdatedBy]           NVARCHAR(100)       NULL,
        CONSTRAINT FK_GP_Designations_Dept FOREIGN KEY ([DepartmentID]) 
            REFERENCES [dbo].[GP_Departments]([DepartmentID])
    );
    PRINT 'Created table: dbo.GP_Designations';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Designations])
BEGIN
    INSERT INTO [dbo].[GP_Designations] ([DesignationCode], [DesignationTitle], [JobLevel], [CreatedBy])
    VALUES 
        ('DIR', 'Managing Director', 5, 'System'),
        ('MGR', 'Department Manager', 4, 'System'),
        ('LEAD','Team Lead', 3, 'System'),
        ('SEN', 'Senior Officer', 2, 'System'),
        ('EXE', 'Executive', 1, 'System');
END
GO

-- ============================================================================
-- 6. TABLE: Employees ([dbo].[GP_Employees])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Employees] (
        [EmployeeID]              INT IDENTITY(1,1)   PRIMARY KEY,
        [EmployeeNumber]          NVARCHAR(50)        NOT NULL UNIQUE,
        [UserID]                  NVARCHAR(50)        NULL,
        [FirstName]               NVARCHAR(100)       NOT NULL,
        [LastName]                NVARCHAR(100)       NOT NULL,
        [FullName]                NVARCHAR(200)       NOT NULL,
        [CallingName]             NVARCHAR(100)       NULL,
        [NIC]                     VARCHAR(15)         NULL,
        [PassportNo]              VARCHAR(20)         NULL,
        [DateOfBirth]             DATE                NULL,
        [Gender]                  VARCHAR(10)         NULL,
        [MaritalStatus]           VARCHAR(20)         NULL,
        [BloodGroup]              VARCHAR(10)         NULL,
        [Nationality]             NVARCHAR(50)        NOT NULL DEFAULT 'Sri Lankan',
        [PersonalEmail]           NVARCHAR(100)       NULL,
        [WorkEmail]               NVARCHAR(100)       NULL,
        [ContactNumber]           VARCHAR(20)         NULL,
        [EmergencyContactName]    NVARCHAR(100)       NULL,
        [EmergencyContactNumber]  VARCHAR(20)         NULL,
        [PermanentAddress]        NVARCHAR(300)       NULL,
        [CurrentAddress]          NVARCHAR(300)       NULL,
        [DepartmentID]            INT                 NULL,
        [DesignationID]           INT                 NULL,
        [ReportingManagerID]      INT                 NULL,
        [EmploymentType]          VARCHAR(50)         NOT NULL DEFAULT 'Permanent',
        [EmploymentStatus]        VARCHAR(50)         NOT NULL DEFAULT 'Active',
        [DateOfJoining]           DATE                NOT NULL DEFAULT CAST(GETDATE() AS DATE),
        [DateOfConfirmation]      DATE                NULL,
        [DateOfExit]              DATE                NULL,
        [BasicSalary]             DECIMAL(18, 2)      NOT NULL DEFAULT 0.00,
        [Currency]                VARCHAR(10)         NOT NULL DEFAULT 'LKR',
        [BankName]                NVARCHAR(100)       NULL,
        [BankBranch]              NVARCHAR(100)       NULL,
        [BankAccountNo]           VARCHAR(50)         NULL,
        [BiometricDeviceID]       NVARCHAR(50)        NULL,
        [IsActive]                BIT                 NOT NULL DEFAULT 1,
        [CreatedDate]             DATETIME            NOT NULL DEFAULT GETDATE(),
        [CreatedBy]               NVARCHAR(100)       NULL,
        [UpdatedDate]             DATETIME            NULL,
        [UpdatedBy]               NVARCHAR(100)       NULL,
        CONSTRAINT FK_GP_Employees_Dept FOREIGN KEY ([DepartmentID]) 
            REFERENCES [dbo].[GP_Departments]([DepartmentID]),
        CONSTRAINT FK_GP_Employees_Desig FOREIGN KEY ([DesignationID]) 
            REFERENCES [dbo].[GP_Designations]([DesignationID]),
        CONSTRAINT FK_GP_Employees_Manager FOREIGN KEY ([ReportingManagerID]) 
            REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT 'Created table: dbo.GP_Employees';
END
GO

-- ============================================================================
-- 7. TABLE: LeaveTypes ([dbo].[GP_LeaveTypes])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_LeaveTypes]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveTypes] (
        [LeaveTypeID]      INT IDENTITY(1,1) PRIMARY KEY,
        [LeaveTypeCode]    VARCHAR(20)       NOT NULL UNIQUE,
        [LeaveTypeName]    NVARCHAR(100)     NOT NULL,
        [DefaultDays]      DECIMAL(5,1)      NOT NULL DEFAULT 0,
        [IsPaid]           BIT               NOT NULL DEFAULT 1,
        [RequiresDocument] BIT               NOT NULL DEFAULT 0,
        [IsActive]         BIT               NOT NULL DEFAULT 1,
        [CreatedDate]      DATETIME          NOT NULL DEFAULT GETDATE()
    );
    PRINT 'Created table: dbo.GP_LeaveTypes';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes])
BEGIN
    INSERT INTO [dbo].[GP_LeaveTypes] ([LeaveTypeCode], [LeaveTypeName], [DefaultDays], [IsPaid], [RequiresDocument])
    VALUES 
        ('ANNUAL',  'Annual Leave',  14.0, 1, 0),
        ('CASUAL',  'Casual Leave',   7.0, 1, 0),
        ('MEDICAL', 'Medical Leave', 14.0, 1, 1),
        ('MATERNITY','Maternity Leave',84.0,1, 1),
        ('NOPAY',   'No-Pay Leave',   0.0, 0, 0);
    PRINT 'Seeded default leave types.';
END
GO

-- ============================================================================
-- 8. TABLE: EmployeeLeaveBalances ([dbo].[GP_EmployeeLeaveBalances])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_EmployeeLeaveBalances]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeLeaveBalances] (
        [LeaveBalanceID] INT IDENTITY(1,1) PRIMARY KEY,
        [EmployeeID]     INT               NOT NULL,
        [LeaveTypeID]    INT               NOT NULL,
        [Year]           INT               NOT NULL,
        [AllocatedDays]  DECIMAL(5,1)      NOT NULL DEFAULT 0,
        [UsedDays]       DECIMAL(5,1)      NOT NULL DEFAULT 0,
        [PendingDays]    DECIMAL(5,1)      NOT NULL DEFAULT 0,
        [RemainingDays]  AS ([AllocatedDays] - [UsedDays] - [PendingDays]),
        [UpdatedAt]      DATETIME          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT UQ_GP_LeaveBalance UNIQUE ([EmployeeID], [LeaveTypeID], [Year]),
        CONSTRAINT FK_GP_LeaveBalance_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID]),
        CONSTRAINT FK_GP_LeaveBalance_Type FOREIGN KEY ([LeaveTypeID]) REFERENCES [dbo].[GP_LeaveTypes]([LeaveTypeID])
    );
    PRINT 'Created table: dbo.GP_EmployeeLeaveBalances';
END
GO

-- ============================================================================
-- 9. TABLE: LeaveRequests ([dbo].[GP_LeaveRequests])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_LeaveRequests]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveRequests] (
        [LeaveRequestID] INT IDENTITY(1,1) PRIMARY KEY,
        [EmployeeID]     INT               NOT NULL,
        [LeaveTypeID]    INT               NOT NULL,
        [StartDate]      DATE              NOT NULL,
        [EndDate]        DATE              NOT NULL,
        [IsHalfDay]      BIT               NOT NULL DEFAULT 0,
        [HalfDaySession] VARCHAR(20)       NULL,
        [RequestedDays]  DECIMAL(5,1)      NOT NULL,
        [Reason]         NVARCHAR(500)     NOT NULL,
        [Status]         VARCHAR(30)       NOT NULL DEFAULT 'Pending',
        [SubmittedAt]    DATETIME          NOT NULL DEFAULT GETDATE(),
        [CancelledAt]    DATETIME          NULL,
        CONSTRAINT FK_GP_LeaveReq_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID]),
        CONSTRAINT FK_GP_LeaveReq_Type FOREIGN KEY ([LeaveTypeID]) REFERENCES [dbo].[GP_LeaveTypes]([LeaveTypeID])
    );
    PRINT 'Created table: dbo.GP_LeaveRequests';
END
GO

-- ============================================================================
-- 10. TABLE: LeaveRequestApprovals ([dbo].[GP_LeaveRequestApprovals])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_LeaveRequestApprovals]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_LeaveRequestApprovals] (
        [ApprovalID]         INT IDENTITY(1,1) PRIMARY KEY,
        [LeaveRequestID]     INT               NOT NULL,
        [ApproverEmployeeID] INT               NOT NULL,
        [ApprovalLevel]      INT               NOT NULL DEFAULT 1,
        [Decision]           VARCHAR(30)       NOT NULL,
        [Comments]           NVARCHAR(500)     NULL,
        [DecisionAt]         DATETIME          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT FK_GP_LeaveApp_Req FOREIGN KEY ([LeaveRequestID]) REFERENCES [dbo].[GP_LeaveRequests]([LeaveRequestID]),
        CONSTRAINT FK_GP_LeaveApp_Approver FOREIGN KEY ([ApproverEmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT 'Created table: dbo.GP_LeaveRequestApprovals';
END
GO

-- ============================================================================
-- 11. TABLE: BiometricLogs ([dbo].[GP_BiometricLogs])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_BiometricLogs]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_BiometricLogs] (
        [BiometricLogID]        BIGINT IDENTITY(1,1) PRIMARY KEY,
        [BiometricEmployeeCode] NVARCHAR(50)         NOT NULL,
        [PunchTime]             DATETIME             NOT NULL,
        [PunchType]             VARCHAR(20)          NULL, -- 'IN', 'OUT'
        [DeviceID]              NVARCHAR(50)         NULL,
        [SourceRecordID]        NVARCHAR(100)        NULL,
        [ImportedAt]            DATETIME             NOT NULL DEFAULT GETDATE()
    );
    CREATE NONCLUSTERED INDEX IX_GP_BioLogs_Search ON [dbo].[GP_BiometricLogs]([BiometricEmployeeCode], [PunchTime]);
    PRINT 'Created table: dbo.GP_BiometricLogs';
END
GO

-- ============================================================================
-- 12. TABLE: WorkShifts ([dbo].[GP_WorkShifts])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_WorkShifts]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_WorkShifts] (
        [ShiftID]             INT IDENTITY(1,1) PRIMARY KEY,
        [ShiftCode]           VARCHAR(20)       NOT NULL UNIQUE,
        [ShiftName]           NVARCHAR(100)     NOT NULL,
        [StartTime]           TIME              NOT NULL,
        [EndTime]             TIME              NOT NULL,
        [GracePeriodMinutes]  INT               NOT NULL DEFAULT 15,
        [MinimumWorkMinutes]  INT               NOT NULL DEFAULT 480,
        [IsNightShift]        BIT               NOT NULL DEFAULT 0,
        [IsActive]            BIT               NOT NULL DEFAULT 1,
        [CreatedDate]         DATETIME          NOT NULL DEFAULT GETDATE()
    );
    PRINT 'Created table: dbo.GP_WorkShifts';
END
GO

IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_WorkShifts])
BEGIN
    INSERT INTO [dbo].[GP_WorkShifts] ([ShiftCode], [ShiftName], [StartTime], [EndTime], [GracePeriodMinutes])
    VALUES 
        ('DAY',   'Standard Day Shift',  '08:30:00', '17:30:00', 15),
        ('EARLY', 'Early Morning Shift', '07:00:00', '16:00:00', 15),
        ('NIGHT', 'Night Shift',         '22:00:00', '06:00:00', 15);
END
GO

-- ============================================================================
-- 13. TABLE: AttendanceRecords ([dbo].[GP_AttendanceRecords])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AttendanceRecords]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AttendanceRecords] (
        [AttendanceRecordID]  BIGINT IDENTITY(1,1) PRIMARY KEY,
        [EmployeeID]          INT                  NOT NULL,
        [AttendanceDate]      DATE                 NOT NULL,
        [ShiftID]             INT                  NULL,
        [CheckInTime]         DATETIME             NULL,
        [CheckOutTime]        DATETIME             NULL,
        [WorkHours]           DECIMAL(5,2)         NOT NULL DEFAULT 0.00,
        [OvertimeHours]       DECIMAL(5,2)         NOT NULL DEFAULT 0.00,
        [LateMinutes]         INT                  NOT NULL DEFAULT 0,
        [EarlyDepartureMinutes] INT                NOT NULL DEFAULT 0,
        [Status]              VARCHAR(30)          NOT NULL DEFAULT 'Absent', -- Present, Absent, Half-Day, On-Leave, Holiday
        [ProcessedAt]         DATETIME             NOT NULL DEFAULT GETDATE(),
        CONSTRAINT UQ_GP_Attendance UNIQUE ([EmployeeID], [AttendanceDate]),
        CONSTRAINT FK_GP_Att_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID]),
        CONSTRAINT FK_GP_Att_Shift FOREIGN KEY ([ShiftID]) REFERENCES [dbo].[GP_WorkShifts]([ShiftID])
    );
    PRINT 'Created table: dbo.GP_AttendanceRecords';
END
GO

-- ============================================================================
-- 14. TABLE: AttendanceCorrections ([dbo].[GP_AttendanceCorrections])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AttendanceCorrections]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AttendanceCorrections] (
        [CorrectionID]        INT IDENTITY(1,1) PRIMARY KEY,
        [AttendanceRecordID]  BIGINT            NULL,
        [EmployeeID]          INT               NOT NULL,
        [AttendanceDate]      DATE              NOT NULL,
        [RequestedCheckIn]    DATETIME          NULL,
        [RequestedCheckOut]   DATETIME          NULL,
        [Reason]              NVARCHAR(500)     NOT NULL,
        [Status]              VARCHAR(30)       NOT NULL DEFAULT 'Pending',
        [RequestedAt]         DATETIME          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT FK_GP_AttCorr_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT 'Created table: dbo.GP_AttendanceCorrections';
END
GO

-- ============================================================================
-- 15. TABLE: EmployeeShiftAssignments ([dbo].[GP_EmployeeShiftAssignments])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_EmployeeShiftAssignments]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeShiftAssignments] (
        [AssignmentID]   INT IDENTITY(1,1) PRIMARY KEY,
        [EmployeeID]     INT               NOT NULL,
        [ShiftID]        INT               NOT NULL,
        [EffectiveFrom]  DATE              NOT NULL,
        [EffectiveTo]    DATE              NULL,
        [IsActive]       BIT               NOT NULL DEFAULT 1,
        CONSTRAINT FK_GP_ShiftAssign_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID]),
        CONSTRAINT FK_GP_ShiftAssign_Shift FOREIGN KEY ([ShiftID]) REFERENCES [dbo].[GP_WorkShifts]([ShiftID])
    );
    PRINT 'Created table: dbo.GP_EmployeeShiftAssignments';
END
GO

-- ============================================================================
-- 16. TABLE: Holidays ([dbo].[GP_Holidays])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_Holidays]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Holidays] (
        [HolidayID]    INT IDENTITY(1,1) PRIMARY KEY,
        [HolidayName]  NVARCHAR(150)     NOT NULL,
        [HolidayDate]  DATE              NOT NULL,
        [IsRecurring]  BIT               NOT NULL DEFAULT 0,
        [HolidayType]  VARCHAR(50)       NOT NULL DEFAULT 'Mercantile',
        [IsActive]     BIT               NOT NULL DEFAULT 1
    );
    PRINT 'Created table: dbo.GP_Holidays';
END
GO

-- ============================================================================
-- 17. TABLE: PayrollPeriods ([dbo].[GP_PayrollPeriods])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollPeriods]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollPeriods] (
        [PayrollPeriodID] INT IDENTITY(1,1) PRIMARY KEY,
        [Year]            INT               NOT NULL,
        [Month]           INT               NOT NULL,
        [PeriodName]      VARCHAR(50)       NOT NULL,
        [StartDate]       DATE              NOT NULL,
        [EndDate]         DATE              NOT NULL,
        [Status]          VARCHAR(30)       NOT NULL DEFAULT 'Draft',
        [ProcessedAt]     DATETIME          NULL,
        [ProcessedBy]     NVARCHAR(100)     NULL,
        CONSTRAINT UQ_GP_PayrollPeriod UNIQUE ([Year], [Month])
    );
    PRINT 'Created table: dbo.GP_PayrollPeriods';
END
GO

-- ============================================================================
-- 18. TABLE: EmployeeSalary ([dbo].[GP_EmployeeSalaryHistory])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_EmployeeSalaryHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_EmployeeSalaryHistory] (
        [SalaryHistoryID] INT IDENTITY(1,1) PRIMARY KEY,
        [EmployeeID]      INT               NOT NULL,
        [BasicSalary]     DECIMAL(18,2)     NOT NULL,
        [EffectiveFrom]   DATE              NOT NULL,
        [EffectiveTo]     DATE              NULL,
        [IsCurrent]       BIT               NOT NULL DEFAULT 1,
        [ChangedBy]       NVARCHAR(100)     NULL,
        [ChangedDate]     DATETIME          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT FK_GP_SalaryHist_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT 'Created table: dbo.GP_EmployeeSalaryHistory';
END
GO

-- ============================================================================
-- 19. TABLE: PayrollRecords ([dbo].[GP_PayrollRecords])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollRecords]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollRecords] (
        [PayrollRecordID] BIGINT IDENTITY(1,1) PRIMARY KEY,
        [PayrollPeriodID] INT                  NOT NULL,
        [EmployeeID]      INT                  NOT NULL,
        [BasicSalary]     DECIMAL(18,2)        NOT NULL,
        [OvertimeHours]   DECIMAL(6,2)         NOT NULL DEFAULT 0.00,
        [OvertimeAmount]  DECIMAL(18,2)        NOT NULL DEFAULT 0.00,
        [AllowanceTotal]  DECIMAL(18,2)        NOT NULL DEFAULT 0.00,
        [GrossSalary]     DECIMAL(18,2)        NOT NULL,
        [EPFQualifyingSalary] DECIMAL(18,2)    NOT NULL DEFAULT 0.00,
        [EmployeeEPF_8]       DECIMAL(18,2)    NOT NULL DEFAULT 0.00,
        [EmployerEPF_12]      DECIMAL(18,2)    NOT NULL DEFAULT 0.00,
        [EmployerETF_3]       DECIMAL(18,2)    NOT NULL DEFAULT 0.00,
        [PAYE_APIT]           DECIMAL(18,2)    NOT NULL DEFAULT 0.00,
        [DeductionTotal]  DECIMAL(18,2)        NOT NULL DEFAULT 0.00,
        [NetSalary]       DECIMAL(18,2)        NOT NULL,
        [Status]          VARCHAR(30)          NOT NULL DEFAULT 'Calculated',
        [ProcessedAt]     DATETIME             NOT NULL DEFAULT GETDATE(),
        CONSTRAINT UQ_GP_PayrollRecord UNIQUE ([PayrollPeriodID], [EmployeeID]),
        CONSTRAINT FK_GP_PayRec_Period FOREIGN KEY ([PayrollPeriodID]) REFERENCES [dbo].[GP_PayrollPeriods]([PayrollPeriodID]),
        CONSTRAINT FK_GP_PayRec_Emp FOREIGN KEY ([EmployeeID]) REFERENCES [dbo].[GP_Employees]([EmployeeID])
    );
    PRINT 'Created table: dbo.GP_PayrollRecords';
END
GO

-- ============================================================================
-- 20. TABLE: PayrollItems ([dbo].[GP_PayrollItems])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PayrollItems]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PayrollItems] (
        [PayrollItemID]   BIGINT IDENTITY(1,1) PRIMARY KEY,
        [PayrollRecordID] BIGINT               NOT NULL,
        [ItemType]        VARCHAR(20)          NOT NULL, -- 'EARNING', 'DEDUCTION', 'CONTRIBUTION'
        [ItemName]        NVARCHAR(100)        NOT NULL,
        [Quantity]        DECIMAL(10,2)        NULL,
        [Rate]            DECIMAL(18,2)        NULL,
        [Amount]          DECIMAL(18,2)        NOT NULL,
        CONSTRAINT FK_GP_PayItem_Rec FOREIGN KEY ([PayrollRecordID]) REFERENCES [dbo].[GP_PayrollRecords]([PayrollRecordID])
    );
    PRINT 'Created table: dbo.GP_PayrollItems';
END
GO

-- ============================================================================
-- 21. TABLE: Notifications ([dbo].[GP_Notifications])
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_Notifications]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_Notifications] (
        [NotificationID]   BIGINT IDENTITY(1,1) PRIMARY KEY,
        [UserID]           NVARCHAR(50)         NOT NULL,
        [Title]            NVARCHAR(150)        NOT NULL,
        [Message]          NVARCHAR(500)        NOT NULL,
        [NotificationType] VARCHAR(50)          NOT NULL DEFAULT 'General',
        [ReferenceID]      NVARCHAR(100)        NULL,
        [IsRead]           BIT                  NOT NULL DEFAULT 0,
        [CreatedAt]        DATETIME             NOT NULL DEFAULT GETDATE(),
        [ReadAt]           DATETIME             NULL,
        CONSTRAINT FK_GP_Notify_User FOREIGN KEY ([UserID]) REFERENCES [dbo].[GP_Users]([LoginID])
    );
    PRINT 'Created table: dbo.GP_Notifications';
END
GO

-- ============================================================================
-- 22. TABLE: AuditLogs ([dbo].[AuditTrail] - Exact 14 Columns matching DataGrip)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[AuditTrail]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[AuditTrail] (
        [AuditId]           BIGINT IDENTITY(1,1)    NOT NULL PRIMARY KEY,
        [TableName]         NVARCHAR(100)           NOT NULL,
        [RecordId]          NVARCHAR(100)           NOT NULL DEFAULT 'N/A',
        [ActionType]        VARCHAR(20)             NOT NULL,
        [OldValues]         NVARCHAR(MAX)           NULL,
        [NewValues]         NVARCHAR(MAX)           NULL,
        [AffectedColumns]   NVARCHAR(MAX)           NULL,
        [Module]            NVARCHAR(100)           NULL DEFAULT 'General',
        [Narration]         NVARCHAR(MAX)           NULL,
        [UserId]            NVARCHAR(100)           NULL,
        [UserRole]          NVARCHAR(50)            NULL,
        [IPAddress]         VARCHAR(50)             NULL,
        [UserAgent]         NVARCHAR(255)           NULL,
        [TimestampUtc]      DATETIME2(7)            NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE NONCLUSTERED INDEX IX_AuditTrail_Table ON [dbo].[AuditTrail]([TableName], [TimestampUtc] DESC);
    CREATE NONCLUSTERED INDEX IX_AuditTrail_User  ON [dbo].[AuditTrail]([UserId], [TimestampUtc] DESC);
    PRINT 'Created table: dbo.AuditTrail';
END
GO

-- ============================================================================
-- SECTION 23: COMPATIBILITY VIEWS (Exposes unprefixed table names)
-- ============================================================================
CREATE OR ALTER VIEW [dbo].[Users] AS SELECT * FROM [dbo].[GP_Users];
GO
CREATE OR ALTER VIEW [dbo].[Roles] AS SELECT * FROM [dbo].[GP_UserRoles];
GO
CREATE OR ALTER VIEW [dbo].[UserRoles] AS SELECT * FROM [dbo].[GP_RoleWiseUsers];
GO
CREATE OR ALTER VIEW [dbo].[Employees] AS SELECT * FROM [dbo].[GP_Employees];
GO
CREATE OR ALTER VIEW [dbo].[Departments] AS SELECT * FROM [dbo].[GP_Departments];
GO
CREATE OR ALTER VIEW [dbo].[Positions] AS SELECT * FROM [dbo].[GP_Designations];
GO
CREATE OR ALTER VIEW [dbo].[LeaveTypes] AS SELECT * FROM [dbo].[GP_LeaveTypes];
GO
CREATE OR ALTER VIEW [dbo].[EmployeeLeaveBalances] AS SELECT * FROM [dbo].[GP_EmployeeLeaveBalances];
GO
CREATE OR ALTER VIEW [dbo].[LeaveRequests] AS SELECT * FROM [dbo].[GP_LeaveRequests];
GO
CREATE OR ALTER VIEW [dbo].[LeaveRequestApprovals] AS SELECT * FROM [dbo].[GP_LeaveRequestApprovals];
GO
CREATE OR ALTER VIEW [dbo].[BiometricLogs] AS SELECT * FROM [dbo].[GP_BiometricLogs];
GO
CREATE OR ALTER VIEW [dbo].[AttendanceRecords] AS SELECT * FROM [dbo].[GP_AttendanceRecords];
GO
CREATE OR ALTER VIEW [dbo].[AttendanceCorrections] AS SELECT * FROM [dbo].[GP_AttendanceCorrections];
GO
CREATE OR ALTER VIEW [dbo].[WorkShifts] AS SELECT * FROM [dbo].[GP_WorkShifts];
GO
CREATE OR ALTER VIEW [dbo].[EmployeeShiftAssignments] AS SELECT * FROM [dbo].[GP_EmployeeShiftAssignments];
GO
CREATE OR ALTER VIEW [dbo].[Holidays] AS SELECT * FROM [dbo].[GP_Holidays];
GO
CREATE OR ALTER VIEW [dbo].[PayrollPeriods] AS SELECT * FROM [dbo].[GP_PayrollPeriods];
GO
CREATE OR ALTER VIEW [dbo].[EmployeeSalary] AS SELECT * FROM [dbo].[GP_EmployeeSalaryHistory];
GO
CREATE OR ALTER VIEW [dbo].[PayrollRecords] AS SELECT * FROM [dbo].[GP_PayrollRecords];
GO
CREATE OR ALTER VIEW [dbo].[PayrollItems] AS SELECT * FROM [dbo].[GP_PayrollItems];
GO
CREATE OR ALTER VIEW [dbo].[Notifications] AS SELECT * FROM [dbo].[GP_Notifications];
GO
CREATE OR ALTER VIEW [dbo].[AuditLogs] AS SELECT * FROM [dbo].[AuditTrail];
GO

PRINT '========================================================================';
PRINT 'ALL 22 ENTERPRISE TABLES & INTEROPERABILITY VIEWS DEPLOYED SUCCESSFULLY!';
PRINT '========================================================================';
GO

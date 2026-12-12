-- ============================================================================
-- GroupProject Database - ALL SYSTEM TABLES SETUP SCRIPT
-- FINNECT DIGITAL ARCHITECTURE COMPLIANT
-- ============================================================================
-- Tables Created / Verified:
--   1.  [dbo].[ClientTitle]             - User honorifics / titles
--   2.  [dbo].[AuditTrail]              - Enterprise audit trail (Exact 14 columns)
--   3.  [dbo].[ErrorLog]                - Global error & exception logging
--   4.  [dbo].[GP_AccessList]           - Master system functions and menus
--   5.  [dbo].[GP_UserRoles]            - System security roles
--   6.  [dbo].[GP_Users]                - User authentication & credentials
--   7.  [dbo].[GP_PasswordHistory]      - Password history tracking
--   8.  [dbo].[GP_RoleWiseUsers]        - User-to-Role assignments
--   9.  [dbo].[GP_RoleWiseMenuAccess]   - Role-to-Menu permissions matrix
--   10. [dbo].[GP_UserSpecificAccess]   - User-specific permission overrides
--   11. [dbo].[GP_Departments]          - Organizational departments
--   12. [dbo].[GP_Designations]         - Organizational job titles & levels
--   13. [dbo].[GP_Employees]            - Employee master profile records
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing GroupProject Master Database Tables Setup...';
GO

-- ============================================================================
-- 1. TABLE: [dbo].[ClientTitle]
-- ============================================================================
IF OBJECT_ID(N'[dbo].[ClientTitle]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ClientTitle] (
        [TitleID]          INT IDENTITY(1,1) PRIMARY KEY,
        [TitleDescription] NVARCHAR(50)      NOT NULL,
        [IsActive]         BIT               NOT NULL DEFAULT 1
    );
    PRINT 'Created table: dbo.ClientTitle';
END
GO

-- Seed Default Titles
IF NOT EXISTS (SELECT 1 FROM [dbo].[ClientTitle])
BEGIN
    INSERT INTO [dbo].[ClientTitle] ([TitleDescription], [IsActive])
    VALUES 
        ('Mr.', 1),
        ('Mrs.', 1),
        ('Miss', 1),
        ('Dr.', 1),
        ('Prof.', 1),
        ('Rev.', 1);
    PRINT 'Seeded default titles into dbo.ClientTitle';
END
GO

-- ============================================================================
-- 2. TABLE: [dbo].[AuditTrail] (Exact 14 Columns matching DataGrip)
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
-- 3. TABLE: [dbo].[ErrorLog]
-- ============================================================================
IF OBJECT_ID(N'[dbo].[ErrorLog]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ErrorLog] (
        [ErrorID]        INT IDENTITY(1,1) PRIMARY KEY,
        [Module]         NVARCHAR(100)     NULL,
        [ProcName]       NVARCHAR(256)     NULL,
        [ErrorNumber]    INT               NULL,
        [ErrorSeverity]  INT               NULL,
        [ErrorState]     INT               NULL,
        [ErrorProcedure] NVARCHAR(256)     NULL,
        [ErrorLine]      INT               NULL,
        [ErrorMessage]   NVARCHAR(MAX)     NOT NULL,
        [ErrorDate]      DATETIME          NOT NULL DEFAULT GETDATE(),
        [UserID]         NVARCHAR(100)     NULL,
        [IPAddress]      VARCHAR(50)       NULL
    );
    PRINT 'Created table: dbo.ErrorLog';
END
ELSE
BEGIN
    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'Module') IS NULL
        ALTER TABLE [dbo].[ErrorLog] ADD [Module] NVARCHAR(100) NULL;
    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'ProcName') IS NULL
        ALTER TABLE [dbo].[ErrorLog] ADD [ProcName] NVARCHAR(256) NULL;
    IF COL_LENGTH(N'[dbo].[ErrorLog]', N'UserID') IS NULL AND COL_LENGTH(N'[dbo].[ErrorLog]', N'UserName') IS NOT NULL
        EXEC sp_rename '[dbo].[ErrorLog].[UserName]', 'UserID', 'COLUMN';
END
GO

-- ============================================================================
-- 4. TABLE: [dbo].[GP_AccessList] (Master System Functions & Menus)
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_AccessList] (
        [AccessID]       INT                 PRIMARY KEY,
        [ModuleID]       INT                 NOT NULL,
        [ModuleName]     NVARCHAR(100)       NOT NULL,
        [FunctionName]   NVARCHAR(200)       NOT NULL,
        [NavigationURL]  NVARCHAR(500)       NULL,
        [MenuID]         INT                 NULL,
        [DisplayOrder]   INT                 NOT NULL DEFAULT 1,
        [SubMenuID]      INT                 NULL,
        [IsActive]       BIT                 NOT NULL DEFAULT 1
    );
    PRINT 'Created table: dbo.GP_AccessList';
END
GO

-- Seed System Functions into dbo.GP_AccessList
INSERT INTO [dbo].[GP_AccessList] 
    ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
SELECT src.[AccessID], src.[ModuleID], src.[ModuleName], src.[FunctionName], src.[NavigationURL], src.[MenuID], src.[DisplayOrder], src.[IsActive]
FROM (VALUES
    (1001, 1, 'Administration', 'Dashboard Overview',   '/main/dashboard',          1, 1, 1),
    (1002, 1, 'Administration', 'User Management',      '/main/users',               1, 2, 1),
    (1003, 1, 'Administration', 'User Access Levels',   '/main/admin/user-access',   1, 3, 1),
    (1004, 1, 'Administration', 'Role-Wise Menu Access','/main/admin/role-access',   1, 4, 1),
    (1005, 1, 'Administration', 'Assign User Roles',    '/main/admin/assign-roles',  1, 5, 1),
    (1008, 1, 'Administration', 'Create User Roles',    '/main/admin/roles',         1, 6, 1),
    (2001, 2, 'Security',       'View Audit Trail',     '/main/audit',               2, 1, 1),
    (2002, 2, 'Security',       'Lock / Unlock Users',  '/main/users',               2, 2, 1),
    (2003, 2, 'Security',       'Reset Passwords',      '/main/users',               2, 3, 1),
    (3001, 3, 'Operations',     'System Settings',      '/main/settings',            3, 1, 1),
    (3002, 3, 'Operations',     'Export User Reports',  '/main/reports',             3, 2, 1)
) AS src ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
WHERE NOT EXISTS (
    SELECT 1 FROM [dbo].[GP_AccessList] al WHERE al.[AccessID] = src.[AccessID]
);
PRINT 'Verified and seeded dbo.GP_AccessList items.';
GO

-- ============================================================================
-- 5. TABLE: [dbo].[GP_UserRoles]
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

-- Seed Default Security Roles
INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy])
SELECT src.[RoleName], src.[IsActive], 'System'
FROM (VALUES
    ('System Administrator', 1),
    ('Branch Manager', 1),
    ('Operations Officer', 1),
    ('Standard User', 1)
) AS src ([RoleName], [IsActive])
WHERE NOT EXISTS (
    SELECT 1 FROM [dbo].[GP_UserRoles] ur WHERE ur.[RoleName] = src.[RoleName]
);
PRINT 'Verified default roles in dbo.GP_UserRoles.';
GO

-- ============================================================================
-- 6. TABLE: [dbo].[GP_Users]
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
    -- Ensure required columns exist if table was previously created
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

-- Seed Default Admin User if not exists (Password: Admin@123)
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
        1, 0, 0,
        0, 90, 1,
        GETDATE(), 'System'
    );
    PRINT 'Seeded default admin user (USR0001 / admin).';
END
GO

-- ============================================================================
-- 7. TABLE: [dbo].[GP_PasswordHistory]
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_PasswordHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PasswordHistory] (
        [ID]            INT             IDENTITY(1,1) PRIMARY KEY,
        [LoginID]       NVARCHAR(50)    NOT NULL,
        [PasswordHash]  NVARCHAR(500)   NOT NULL,
        [ChangedAt]     DATETIME        NOT NULL DEFAULT GETDATE(),
        [CreatedDate]   DATETIME        NOT NULL DEFAULT GETDATE(),
        [ChangedByID]   NVARCHAR(50)    NULL,
        [IPAddress]     VARCHAR(50)     NULL,
        CONSTRAINT FK_GP_PasswordHistory_User FOREIGN KEY ([LoginID]) REFERENCES [dbo].[GP_Users]([LoginID])
    );
    PRINT 'Created table: dbo.GP_PasswordHistory';
END
ELSE
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_PasswordHistory]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_PasswordHistory] ADD [CreatedDate] DATETIME NOT NULL DEFAULT GETDATE();
    IF COL_LENGTH(N'[dbo].[GP_PasswordHistory]', N'ChangedAt') IS NULL
        ALTER TABLE [dbo].[GP_PasswordHistory] ADD [ChangedAt] DATETIME NOT NULL DEFAULT GETDATE();
END
GO

-- ============================================================================
-- 8. TABLE: [dbo].[GP_RoleWiseUsers]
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

-- Map admin user to System Administrator role (RoleID = 1)
INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy])
SELECT 1, u.[LoginID], 1, 'System'
FROM [dbo].[GP_Users] u
WHERE (u.[UserName] = 'admin' OR u.[LoginID] = 'USR0001')
  AND NOT EXISTS (
      SELECT 1 FROM [dbo].[GP_RoleWiseUsers] rwu WHERE rwu.[RoleID] = 1 AND rwu.[UserID] = u.[LoginID]
  );
PRINT 'Mapped admin user to System Administrator role.';
GO

-- ============================================================================
-- 9. TABLE: [dbo].[GP_RoleWiseMenuAccess]
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_RoleWiseMenuAccess] (
        [RoleID]        INT                 NOT NULL,
        [AccessID]      INT                 NOT NULL,
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        [UpdatedBy]     NVARCHAR(100)       NULL,
        [UpdatedDate]   DATETIME            NULL,
        CONSTRAINT PK_GP_RoleWiseMenuAccess PRIMARY KEY ([RoleID], [AccessID]),
        CONSTRAINT FK_GP_RoleWiseMenuAccess_Role FOREIGN KEY ([RoleID]) REFERENCES [dbo].[GP_UserRoles]([RoleID]),
        CONSTRAINT FK_GP_RoleWiseMenuAccess_Access FOREIGN KEY ([AccessID]) REFERENCES [dbo].[GP_AccessList]([AccessID])
    );
    PRINT 'Created table: dbo.GP_RoleWiseMenuAccess';
END
GO

-- Grant full system access to System Administrator (RoleID = 1)
INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy])
SELECT 1, al.[AccessID], 1, 'System'
FROM [dbo].[GP_AccessList] al
WHERE NOT EXISTS (
    SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] rma WHERE rma.[RoleID] = 1 AND rma.[AccessID] = al.[AccessID]
);
PRINT 'Granted all system permissions to System Administrator role.';
GO

-- ============================================================================
-- 10. TABLE: [dbo].[GP_UserSpecificAccess]
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_UserSpecificAccess]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_UserSpecificAccess] (
        [LoginID]       NVARCHAR(50)        NOT NULL,
        [AccessID]      INT                 NOT NULL,
        [IsActive]      INT                 NOT NULL DEFAULT 1,
        [AddedBy]       NVARCHAR(100)       NULL,
        [AddedDate]     DATETIME            NOT NULL DEFAULT GETDATE(),
        CONSTRAINT PK_GP_UserSpecificAccess PRIMARY KEY ([LoginID], [AccessID]),
        CONSTRAINT FK_GP_UserSpecificAccess_User FOREIGN KEY ([LoginID]) REFERENCES [dbo].[GP_Users]([LoginID]),
        CONSTRAINT FK_GP_UserSpecificAccess_Access FOREIGN KEY ([AccessID]) REFERENCES [dbo].[GP_AccessList]([AccessID])
    );
    PRINT 'Created table: dbo.GP_UserSpecificAccess';
END
GO

-- ============================================================================
-- 11. TABLE: [dbo].[GP_Departments]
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

-- Seed Default Departments if empty
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments])
BEGIN
    INSERT INTO [dbo].[GP_Departments] ([DepartmentCode], [DepartmentName], [CreatedBy])
    VALUES 
        ('EXEC', 'Executive Management', 'System'),
        ('IT',   'Information Technology', 'System'),
        ('HR',   'Human Resources', 'System'),
        ('FIN',  'Finance & Accounting', 'System'),
        ('OPS',  'Operations', 'System');
    PRINT 'Seeded default departments.';
END
GO

-- ============================================================================
-- 12. TABLE: [dbo].[GP_Designations]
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

-- Seed Default Designations if empty
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Designations])
BEGIN
    INSERT INTO [dbo].[GP_Designations] ([DesignationCode], [DesignationTitle], [JobLevel], [CreatedBy])
    VALUES 
        ('DIR', 'Managing Director', 5, 'System'),
        ('MGR', 'Department Manager', 4, 'System'),
        ('LEAD','Team Lead', 3, 'System'),
        ('SEN', 'Senior Officer', 2, 'System'),
        ('EXE', 'Executive', 1, 'System');
    PRINT 'Seeded default designations.';
END
GO

-- ============================================================================
-- 13. TABLE: [dbo].[GP_Employees]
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

PRINT '========================================================================';
PRINT 'ALL 13 CORE SYSTEM TABLES CREATED & VERIFIED SUCCESSFULLY!';
PRINT '========================================================================';
GO

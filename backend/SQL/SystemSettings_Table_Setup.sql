-- ============================================================================
-- Script: SystemSettings_Table_Setup.sql
-- Module: Operations / System Settings Foundation
-- Feature: Authoritative System Settings Tables & Constraints
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of System Settings Table Setup';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Table: dbo.GP_CompanySettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_CompanySettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_CompanySettings] (
        [CompanySettingID]        INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [CompanyCode]             NVARCHAR(50)      NOT NULL,
        [CompanyName]             NVARCHAR(200)     NOT NULL,
        [RegistrationNumber]      NVARCHAR(100)     NULL,
        [TaxIdentificationNumber] NVARCHAR(100)     NULL,
        [AddressLine1]            NVARCHAR(200)     NULL,
        [AddressLine2]            NVARCHAR(200)     NULL,
        [City]                    NVARCHAR(100)     NULL,
        [District]                NVARCHAR(100)     NULL,
        [Country]                 NVARCHAR(100)     NULL,
        [PostalCode]              NVARCHAR(20)      NULL,
        [Phone]                   NVARCHAR(50)      NULL,
        [Email]                   NVARCHAR(100)     NULL,
        [Website]                 NVARCHAR(150)     NULL,
        [LogoPath]                NVARCHAR(255)     NULL,
        [ReportFooterText]        NVARCHAR(500)     NULL,
        [PayslipFooterText]       NVARCHAR(500)     NULL,
        [CurrencyCode]            VARCHAR(10)       NOT NULL CONSTRAINT [DF_GP_CompanySettings_CurrencyCode] DEFAULT ('LKR'),
        [CurrencySymbol]          NVARCHAR(10)      NOT NULL CONSTRAINT [DF_GP_CompanySettings_CurrencySymbol] DEFAULT (N'Rs.'),
        [IsActive]                BIT               NOT NULL CONSTRAINT [DF_GP_CompanySettings_IsActive] DEFAULT (1),
        [CreatedDate]             DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_CompanySettings_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]               VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_CompanySettings_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]             DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_CompanySettings_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]               VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_CompanySettings_UpdatedBy] DEFAULT ('System')
    );
    PRINT '  + Created table [dbo].[GP_CompanySettings]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_CompanySettings] already exists. Reconciling schema columns...';

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'CompanyCode') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [CompanyCode] NVARCHAR(50) NOT NULL CONSTRAINT [DF_GP_CompanySettings_CompanyCode] DEFAULT ('DEFAULT');

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'CompanyName') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [CompanyName] NVARCHAR(200) NOT NULL CONSTRAINT [DF_GP_CompanySettings_CompanyName] DEFAULT ('Company Name');

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'RegistrationNumber') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [RegistrationNumber] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'TaxIdentificationNumber') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [TaxIdentificationNumber] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'AddressLine1') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [AddressLine1] NVARCHAR(200) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'AddressLine2') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [AddressLine2] NVARCHAR(200) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'City') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [City] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'District') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [District] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'Country') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [Country] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'PostalCode') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [PostalCode] NVARCHAR(20) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'Phone') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [Phone] NVARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'Email') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [Email] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'Website') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [Website] NVARCHAR(150) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'LogoPath') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [LogoPath] NVARCHAR(255) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'ReportFooterText') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [ReportFooterText] NVARCHAR(500) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'PayslipFooterText') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [PayslipFooterText] NVARCHAR(500) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'CurrencyCode') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [CurrencyCode] VARCHAR(10) NOT NULL CONSTRAINT [DF_GP_CompanySettings_CurrencyCode] DEFAULT ('LKR');

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'CurrencySymbol') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [CurrencySymbol] NVARCHAR(10) NOT NULL CONSTRAINT [DF_GP_CompanySettings_CurrencySymbol] DEFAULT (N'Rs.');

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'IsActive') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [IsActive] BIT NOT NULL CONSTRAINT [DF_GP_CompanySettings_IsActive] DEFAULT (1);

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [CreatedDate] DATETIME2(7) NOT NULL CONSTRAINT [DF_GP_CompanySettings_CreatedDate] DEFAULT (SYSUTCDATETIME());

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [CreatedBy] VARCHAR(100) NOT NULL CONSTRAINT [DF_GP_CompanySettings_CreatedBy] DEFAULT ('System');

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'UpdatedDate') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [UpdatedDate] DATETIME2(7) NOT NULL CONSTRAINT [DF_GP_CompanySettings_UpdatedDate] DEFAULT (SYSUTCDATETIME());

    IF COL_LENGTH(N'[dbo].[GP_CompanySettings]', N'UpdatedBy') IS NULL
        ALTER TABLE [dbo].[GP_CompanySettings] ADD [UpdatedBy] VARCHAR(100) NOT NULL CONSTRAINT [DF_GP_CompanySettings_UpdatedBy] DEFAULT ('System');
END
GO

-- Single active company index
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_GP_CompanySettings_SingleActive'
      AND object_id = OBJECT_ID(N'[dbo].[GP_CompanySettings]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_CompanySettings_SingleActive]
    ON [dbo].[GP_CompanySettings] ([IsActive])
    WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index [UQ_GP_CompanySettings_SingleActive]';
END
GO

-- ============================================================================
-- Also reconcile GP_CompanyProfile if present to ensure 100% interoperability
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_CompanyProfile]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'District') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [District] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'TaxIdentificationNumber') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [TaxIdentificationNumber] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'ReportFooterText') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [ReportFooterText] NVARCHAR(500) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'PayslipFooterText') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [PayslipFooterText] NVARCHAR(500) NULL;

    PRINT '  + Reconciled [dbo].[GP_CompanyProfile] with extended reporting/footer columns.';
END
GO

-- ============================================================================
-- 2. Table: dbo.GP_GeneralSystemSettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_GeneralSystemSettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_GeneralSystemSettings] (
        [GeneralSettingID]        INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [TimeZone]                NVARCHAR(100)     NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_TimeZone] DEFAULT ('Asia/Colombo'),
        [CurrencyCode]            VARCHAR(10)       NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_CurrencyCode] DEFAULT ('LKR'),
        [CurrencySymbol]          NVARCHAR(10)      NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_CurrencySymbol] DEFAULT (N'Rs.'),
        [LocaleCode]              VARCHAR(20)       NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_LocaleCode] DEFAULT ('en-LK'),
        [DateFormat]              VARCHAR(30)       NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_DateFormat] DEFAULT ('dd-MMM-yyyy'),
        [TimeFormat]              VARCHAR(20)       NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_TimeFormat] DEFAULT ('HH:mm'),
        [FirstDayOfWeek]          VARCHAR(20)       NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_FirstDayOfWeek] DEFAULT ('MONDAY'),
        [FinancialYearStartMonth] TINYINT           NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_FYStartMonth] DEFAULT (1),
        [DefaultPageSize]         INT               NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_PageSize] DEFAULT (25),
        [DefaultExportRowLimit]   INT               NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_ExportLimit] DEFAULT (5000),
        [IsActive]                BIT               NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_IsActive] DEFAULT (1),
        [CreatedDate]             DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]               VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]             DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]               VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_GeneralSystemSettings_UpdatedBy] DEFAULT ('System'),
        CONSTRAINT [CK_GP_GeneralSystemSettings_FirstDay] CHECK ([FirstDayOfWeek] IN ('MONDAY', 'SUNDAY', 'SATURDAY')),
        CONSTRAINT [CK_GP_GeneralSystemSettings_FYMonth] CHECK ([FinancialYearStartMonth] BETWEEN 1 AND 12),
        CONSTRAINT [CK_GP_GeneralSystemSettings_PageSize] CHECK ([DefaultPageSize] BETWEEN 5 AND 500),
        CONSTRAINT [CK_GP_GeneralSystemSettings_ExportLimit] CHECK ([DefaultExportRowLimit] BETWEEN 100 AND 100000)
    );
    PRINT '  + Created table [dbo].[GP_GeneralSystemSettings]';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_GP_GeneralSystemSettings_SingleActive'
      AND object_id = OBJECT_ID(N'[dbo].[GP_GeneralSystemSettings]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_GeneralSystemSettings_SingleActive]
    ON [dbo].[GP_GeneralSystemSettings] ([IsActive])
    WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index [UQ_GP_GeneralSystemSettings_SingleActive]';
END
GO

-- ============================================================================
-- 3. Table: dbo.GP_SecuritySettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_SecuritySettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_SecuritySettings] (
        [SecuritySettingID]           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [MaximumFailedLoginAttempts]  INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_MaxFailed] DEFAULT (3),
        [SessionTimeoutMinutes]       INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_SessionTimeout] DEFAULT (30),
        [PasswordExpiryDays]          INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_PasswordExpiry] DEFAULT (45),
        [PasswordChangeReminderDays]  INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReminderDays] DEFAULT (7),
        [MinimumPasswordLength]       INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_MinLength] DEFAULT (8),
        [RequireUppercase]            BIT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReqUpper] DEFAULT (1),
        [RequireLowercase]            BIT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReqLower] DEFAULT (1),
        [RequireNumber]               BIT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReqNumber] DEFAULT (1),
        [RequireSpecialCharacter]     BIT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReqSpecial] DEFAULT (1),
        [PasswordHistoryCount]        INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_HistoryCount] DEFAULT (5),
        [TemporaryLockoutMinutes]     INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_LockoutMinutes] DEFAULT (15),
        [AllowPermanentLockout]       BIT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_AllowPermanent] DEFAULT (0),
        [RequireRecentAuthForSensitiveOps] BIT            NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReqRecentAuth] DEFAULT (1),
        [RecentAuthWindowMinutes]     INT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_RecentAuthMin] DEFAULT (15),
        [IsActive]                    BIT               NOT NULL CONSTRAINT [DF_GP_SecuritySettings_IsActive] DEFAULT (1),
        [CreatedDate]                 DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_SecuritySettings_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]                   VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_SecuritySettings_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]                 DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_SecuritySettings_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]                   VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_SecuritySettings_UpdatedBy] DEFAULT ('System'),
        CONSTRAINT [CK_GP_SecuritySettings_FailedAttempts] CHECK ([MaximumFailedLoginAttempts] BETWEEN 1 AND 20),
        CONSTRAINT [CK_GP_SecuritySettings_Timeout] CHECK ([SessionTimeoutMinutes] BETWEEN 5 AND 1440),
        CONSTRAINT [CK_GP_SecuritySettings_Expiry] CHECK ([PasswordExpiryDays] BETWEEN 0 AND 365),
        CONSTRAINT [CK_GP_SecuritySettings_Reminder] CHECK ([PasswordChangeReminderDays] >= 0 AND ([PasswordExpiryDays] = 0 OR [PasswordChangeReminderDays] < [PasswordExpiryDays])),
        CONSTRAINT [CK_GP_SecuritySettings_Length] CHECK ([MinimumPasswordLength] BETWEEN 6 AND 64),
        CONSTRAINT [CK_GP_SecuritySettings_History] CHECK ([PasswordHistoryCount] BETWEEN 0 AND 24),
        CONSTRAINT [CK_GP_SecuritySettings_LockoutMin] CHECK ([TemporaryLockoutMinutes] BETWEEN 1 AND 1440),
        CONSTRAINT [CK_GP_SecuritySettings_RecentAuthMin] CHECK ([RecentAuthWindowMinutes] BETWEEN 1 AND 1440)
    );
    PRINT '  + Created table [dbo].[GP_SecuritySettings]';
END
GO

IF OBJECT_ID(N'[dbo].[GP_SecuritySettings]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[dbo].[GP_SecuritySettings]', N'RequireRecentAuthForSensitiveOps') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SecuritySettings]
            ADD [RequireRecentAuthForSensitiveOps] BIT NOT NULL CONSTRAINT [DF_GP_SecuritySettings_ReqRecentAuth] DEFAULT (1);
        PRINT '  + Added [RequireRecentAuthForSensitiveOps] to [dbo].[GP_SecuritySettings]';
    END

    IF COL_LENGTH(N'[dbo].[GP_SecuritySettings]', N'RecentAuthWindowMinutes') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_SecuritySettings]
            ADD [RecentAuthWindowMinutes] INT NOT NULL
                CONSTRAINT [DF_GP_SecuritySettings_RecentAuthMin] DEFAULT (15)
                CONSTRAINT [CK_GP_SecuritySettings_RecentAuthMin] CHECK ([RecentAuthWindowMinutes] BETWEEN 1 AND 1440);
        PRINT '  + Added [RecentAuthWindowMinutes] to [dbo].[GP_SecuritySettings]';
    END
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_GP_SecuritySettings_SingleActive'
      AND object_id = OBJECT_ID(N'[dbo].[GP_SecuritySettings]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_SecuritySettings_SingleActive]
    ON [dbo].[GP_SecuritySettings] ([IsActive])
    WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index [UQ_GP_SecuritySettings_SingleActive]';
END
GO

-- ============================================================================
-- 4. Table: dbo.GP_NotificationSettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_NotificationSettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NotificationSettings] (
        [NotificationSettingID]           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [EnableInAppNotifications]        BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_InApp] DEFAULT (1),
        [EnableEmailNotifications]        BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_Email] DEFAULT (0),
        [LeaveApplicationNotification]    BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_LeaveApp] DEFAULT (1),
        [LeaveApprovalReminder]           BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_LeaveAppr] DEFAULT (1),
        [AttendanceExceptionNotification] BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_AttExc] DEFAULT (1),
        [PayrollCompletionNotification]   BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_PayCompl] DEFAULT (1),
        [EmailSenderName]                 NVARCHAR(100)     NOT NULL CONSTRAINT [DF_GP_NotificationSettings_SenderName] DEFAULT ('SE HR System'),
        [EmailSenderAddress]              NVARCHAR(200)     NOT NULL CONSTRAINT [DF_GP_NotificationSettings_SenderAddr] DEFAULT ('noreply@seproject.local'),
        [ReminderIntervalHours]           INT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_Interval] DEFAULT (24),
        [IsActive]                        BIT               NOT NULL CONSTRAINT [DF_GP_NotificationSettings_IsActive] DEFAULT (1),
        [CreatedDate]                     DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_NotificationSettings_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]                       VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_NotificationSettings_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]                     DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_NotificationSettings_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]                       VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_NotificationSettings_UpdatedBy] DEFAULT ('System'),
        CONSTRAINT [CK_GP_NotificationSettings_Interval] CHECK ([ReminderIntervalHours] BETWEEN 1 AND 168)
    );
    PRINT '  + Created table [dbo].[GP_NotificationSettings]';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_GP_NotificationSettings_SingleActive'
      AND object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_NotificationSettings_SingleActive]
    ON [dbo].[GP_NotificationSettings] ([IsActive])
    WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index [UQ_GP_NotificationSettings_SingleActive]';
END
GO

-- ============================================================================
-- 5. Table: dbo.GP_IntegrationSettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_IntegrationSettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_IntegrationSettings] (
        [IntegrationSettingID]           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IntegrationCode]                VARCHAR(50)       NOT NULL,
        [IntegrationName]                NVARCHAR(100)     NOT NULL,
        [IntegrationType]                VARCHAR(50)       NOT NULL,
        [IsEnabled]                      BIT               NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_IsEnabled] DEFAULT (0),
        [EndpointUrl]                    NVARCHAR(500)     NULL,
        [SynchronizationIntervalMinutes] INT               NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_Interval] DEFAULT (60),
        [LastSuccessfulSyncDate]         DATETIME2(7)      NULL,
        [LastFailedSyncDate]             DATETIME2(7)      NULL,
        [LastFailureSummary]             NVARCHAR(1000)    NULL,
        [ConfigurationStatus]            VARCHAR(50)       NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_ConfigStatus] DEFAULT ('CONFIGURED'),
        [IsActive]                       BIT               NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_IsActive] DEFAULT (1),
        [CreatedDate]                    DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]                      VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]                    DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]                      VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_IntegrationSettings_UpdatedBy] DEFAULT ('System'),
        CONSTRAINT [UQ_GP_IntegrationSettings_Code] UNIQUE ([IntegrationCode])
    );
    PRINT '  + Created table [dbo].[GP_IntegrationSettings]';
END
GO

-- ============================================================================
-- 6. Table: dbo.GP_DocumentPolicySettings
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_DocumentPolicySettings]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_DocumentPolicySettings] (
        [DocumentPolicyID]                     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [MaximumUploadSizeMB]                  INT               NOT NULL CONSTRAINT [DF_GP_DocPolicy_MaxSize] DEFAULT (10),
        [AllowedLeaveDocumentExtensions]       VARCHAR(200)      NOT NULL CONSTRAINT [DF_GP_DocPolicy_LeaveExt] DEFAULT ('.pdf,.png,.jpg,.jpeg'),
        [AllowedAttendanceDocumentExtensions]  VARCHAR(200)      NOT NULL CONSTRAINT [DF_GP_DocPolicy_AttExt] DEFAULT ('.pdf,.png,.jpg,.jpeg,.csv,.xlsx'),
        [DocumentRetentionDays]                INT               NOT NULL CONSTRAINT [DF_GP_DocPolicy_Retention] DEFAULT (365),
        [ReportMaximumExportRows]              INT               NOT NULL CONSTRAINT [DF_GP_DocPolicy_ExportRows] DEFAULT (25000),
        [StorageProvider]                      VARCHAR(50)       NOT NULL CONSTRAINT [DF_GP_DocPolicy_Storage] DEFAULT ('LOCAL_SECURE'),
        [IsActive]                             BIT               NOT NULL CONSTRAINT [DF_GP_DocPolicy_IsActive] DEFAULT (1),
        [CreatedDate]                          DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_DocPolicy_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]                            VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_DocPolicy_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]                          DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_DocPolicy_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]                            VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_DocPolicy_UpdatedBy] DEFAULT ('System'),
        CONSTRAINT [CK_GP_DocumentPolicySettings_UploadSize] CHECK ([MaximumUploadSizeMB] BETWEEN 1 AND 100),
        CONSTRAINT [CK_GP_DocumentPolicySettings_Retention] CHECK ([DocumentRetentionDays] BETWEEN 30 AND 3650),
        CONSTRAINT [CK_GP_DocumentPolicySettings_ExportRows] CHECK ([ReportMaximumExportRows] BETWEEN 100 AND 100000)
    );
    PRINT '  + Created table [dbo].[GP_DocumentPolicySettings]';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_GP_DocumentPolicySettings_SingleActive'
      AND object_id = OBJECT_ID(N'[dbo].[GP_DocumentPolicySettings]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_DocumentPolicySettings_SingleActive]
    ON [dbo].[GP_DocumentPolicySettings] ([IsActive])
    WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index [UQ_GP_DocumentPolicySettings_SingleActive]';
END
GO

-- ============================================================================
-- 7. Table: dbo.GP_NumberSequences
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_NumberSequences]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_NumberSequences] (
        [SequenceID]             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [SequenceCode]           VARCHAR(50)       NOT NULL,
        [SequenceName]           NVARCHAR(100)     NOT NULL,
        [PrefixFormat]           VARCHAR(50)       NOT NULL,
        [CurrentNumber]          BIGINT            NOT NULL CONSTRAINT [DF_GP_NumberSequences_CurrentNum] DEFAULT (0),
        [NumberPadding]          INT               NOT NULL CONSTRAINT [DF_GP_NumberSequences_Padding] DEFAULT (4),
        [ResetFrequency]         VARCHAR(20)       NOT NULL CONSTRAINT [DF_GP_NumberSequences_Reset] DEFAULT ('NEVER'),
        [LastResetYear]          INT               NULL,
        [LastResetMonth]         INT               NULL,
        [IsActive]               BIT               NOT NULL CONSTRAINT [DF_GP_NumberSequences_IsActive] DEFAULT (1),
        [CreatedDate]            DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_NumberSequences_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]              VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_NumberSequences_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]            DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_NumberSequences_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]              VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_NumberSequences_UpdatedBy] DEFAULT ('System'),
        CONSTRAINT [UQ_GP_NumberSequences_Code] UNIQUE ([SequenceCode]),
        CONSTRAINT [CK_GP_NumberSequences_Padding] CHECK ([NumberPadding] BETWEEN 2 AND 10),
        CONSTRAINT [CK_GP_NumberSequences_Reset] CHECK ([ResetFrequency] IN ('NEVER', 'YEARLY', 'MONTHLY'))
    );
    PRINT '  + Created table [dbo].[GP_NumberSequences]';
END
GO

-- ============================================================================
-- 8. Table: dbo.GP_SystemSettingAuditHistory
-- ============================================================================
IF OBJECT_ID(N'[dbo].[GP_SystemSettingAuditHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_SystemSettingAuditHistory] (
        [SettingAuditID]         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [SettingSection]         VARCHAR(50)          NOT NULL,
        [SettingRecordID]        INT                  NULL,
        [ActionType]             VARCHAR(20)          NOT NULL,
        [OldValues]              NVARCHAR(MAX)        NULL,
        [NewValues]              NVARCHAR(MAX)        NULL,
        [ChangedColumns]         NVARCHAR(500)        NULL,
        [ChangedBy]              VARCHAR(100)         NOT NULL,
        [ChangedDate]            DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_SysSettingAudit_Date] DEFAULT (SYSUTCDATETIME()),
        [IPAddress]              VARCHAR(50)          NULL,
        [UserAgent]              NVARCHAR(500)        NULL
    );
    PRINT '  + Created table [dbo].[GP_SystemSettingAuditHistory]';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_GP_SystemSettingAuditHistory_Section_Date'
      AND object_id = OBJECT_ID(N'[dbo].[GP_SystemSettingAuditHistory]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_SystemSettingAuditHistory_Section_Date]
    ON [dbo].[GP_SystemSettingAuditHistory] ([SettingSection], [ChangedDate] DESC);
    PRINT '  + Created index [IX_GP_SystemSettingAuditHistory_Section_Date]';
END
GO

PRINT '==================================================================';
PRINT 'System Settings Table Setup Completed Successfully';
PRINT '==================================================================';
GO

-- ============================================================================
-- GroupProject Database - Operations System Settings Module
-- Script: backend/SQL/SystemSettings_StoredProcedures.sql
-- Description: Authoritative Stored Procedures for System Settings Subsystems
-- Architecture: FINNECT-DIGITAL COMPLIANT Idempotent Routines
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of System Settings Stored Procedures';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. [dbo].[GetSystemSettingsOverview]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetSystemSettingsOverview]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CompanyConfigured BIT = 0;
    DECLARE @CompanyName NVARCHAR(200) = NULL;
    DECLARE @CompanyCode NVARCHAR(50) = NULL;
    DECLARE @CurrencyCode VARCHAR(10) = 'LKR';
    DECLARE @TimeZone NVARCHAR(100) = 'Asia/Colombo';
    DECLARE @PasswordExpiryDays INT = 45;
    DECLARE @MaxFailedAttempts INT = 3;
    DECLARE @InAppEnabled BIT = 1;
    DECLARE @EmailEnabled BIT = 0;
    DECLARE @ActiveIntegrations INT = 0;
    DECLARE @TotalIntegrations INT = 0;
    DECLARE @MaxUploadSizeMB INT = 10;
    DECLARE @ActiveSequences INT = 0;
    DECLARE @LastChangeDate DATETIME2(7) = NULL;
    DECLARE @LastChangeBy VARCHAR(100) = NULL;
    DECLARE @LastChangeSection VARCHAR(50) = NULL;

    -- Company
    SELECT TOP 1
        @CompanyConfigured = 1,
        @CompanyName = [CompanyName],
        @CompanyCode = [CompanyCode],
        @CurrencyCode = [CurrencyCode]
    FROM [dbo].[GP_CompanySettings]
    WHERE [IsActive] = 1;

    -- General
    SELECT TOP 1
        @TimeZone = [TimeZone],
        @CurrencyCode = ISNULL(@CurrencyCode, [CurrencyCode])
    FROM [dbo].[GP_GeneralSystemSettings]
    WHERE [IsActive] = 1;

    -- Security
    SELECT TOP 1
        @PasswordExpiryDays = [PasswordExpiryDays],
        @MaxFailedAttempts = [MaximumFailedLoginAttempts]
    FROM [dbo].[GP_SecuritySettings]
    WHERE [IsActive] = 1;

    -- Notifications
    SELECT TOP 1
        @InAppEnabled = [EnableInAppNotifications],
        @EmailEnabled = [EnableEmailNotifications]
    FROM [dbo].[GP_NotificationSettings]
    WHERE [IsActive] = 1;

    -- Integrations
    SELECT
        @TotalIntegrations = COUNT(*),
        @ActiveIntegrations = ISNULL(SUM(CASE WHEN [IsEnabled] = 1 THEN 1 ELSE 0 END), 0)
    FROM [dbo].[GP_IntegrationSettings]
    WHERE [IsActive] = 1;

    -- Documents
    SELECT TOP 1
        @MaxUploadSizeMB = [MaximumUploadSizeMB]
    FROM [dbo].[GP_DocumentPolicySettings]
    WHERE [IsActive] = 1;

    -- Sequences
    SELECT @ActiveSequences = COUNT(*)
    FROM [dbo].[GP_NumberSequences]
    WHERE [IsActive] = 1;

    -- Latest Audit
    SELECT TOP 1
        @LastChangeDate = [ChangedDate],
        @LastChangeBy = [ChangedBy],
        @LastChangeSection = [SettingSection]
    FROM [dbo].[GP_SystemSettingAuditHistory]
    ORDER BY [ChangedDate] DESC;

    SELECT
        @CompanyConfigured           AS [IsCompanyConfigured],
        @CompanyName                 AS [CompanyName],
        @CompanyCode                 AS [CompanyCode],
        @CurrencyCode                AS [CurrencyCode],
        @TimeZone                    AS [TimeZone],
        @PasswordExpiryDays          AS [PasswordExpiryDays],
        @MaxFailedAttempts           AS [MaximumFailedLoginAttempts],
        @InAppEnabled                AS [EnableInAppNotifications],
        @EmailEnabled                AS [EnableEmailNotifications],
        @ActiveIntegrations          AS [ActiveIntegrationsCount],
        @TotalIntegrations           AS [TotalIntegrationsCount],
        @MaxUploadSizeMB             AS [MaximumUploadSizeMB],
        @ActiveSequences             AS [ActiveSequencesCount],
        @LastChangeDate              AS [LastSettingsChangeDate],
        @LastChangeBy                AS [LastSettingsChangeBy],
        @LastChangeSection           AS [LastSettingsChangeSection];
END
GO
PRINT '  + Created procedure [dbo].[GetSystemSettingsOverview]';
GO

-- ============================================================================
-- 2. [dbo].[GetCompanySettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetCompanySettings]
(
    @CompanySettingID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @CompanySettingID IS NOT NULL
    BEGIN
        SELECT TOP 1
            [CompanySettingID], [CompanyCode], [CompanyName], [RegistrationNumber],
            [TaxIdentificationNumber], [AddressLine1], [AddressLine2], [City], [District],
            [Country], [PostalCode], [Phone], [Email], [Website], [LogoPath],
            [ReportFooterText], [PayslipFooterText], [CurrencyCode], [CurrencySymbol],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_CompanySettings]
        WHERE [CompanySettingID] = @CompanySettingID;
    END
    ELSE
    BEGIN
        SELECT TOP 1
            [CompanySettingID], [CompanyCode], [CompanyName], [RegistrationNumber],
            [TaxIdentificationNumber], [AddressLine1], [AddressLine2], [City], [District],
            [Country], [PostalCode], [Phone], [Email], [Website], [LogoPath],
            [ReportFooterText], [PayslipFooterText], [CurrencyCode], [CurrencySymbol],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_CompanySettings]
        WHERE [IsActive] = 1;
    END
END
GO
PRINT '  + Created procedure [dbo].[GetCompanySettings]';
GO

-- ============================================================================
-- 3. [dbo].[InsertOrUpdateCompanySettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateCompanySettings]
(
    @Action                  CHAR(1), -- 'I' or 'U'
    @CompanySettingID        INT = NULL,
    @CompanyCode             NVARCHAR(50),
    @CompanyName             NVARCHAR(200),
    @RegistrationNumber      NVARCHAR(100) = NULL,
    @TaxIdentificationNumber NVARCHAR(100) = NULL,
    @AddressLine1            NVARCHAR(200) = NULL,
    @AddressLine2            NVARCHAR(200) = NULL,
    @City                    NVARCHAR(100) = NULL,
    @District                NVARCHAR(100) = NULL,
    @Country                 NVARCHAR(100) = NULL,
    @PostalCode              NVARCHAR(20) = NULL,
    @Phone                   NVARCHAR(50) = NULL,
    @Email                   NVARCHAR(100) = NULL,
    @Website                 NVARCHAR(150) = NULL,
    @LogoPath                NVARCHAR(255) = NULL,
    @ReportFooterText        NVARCHAR(500) = NULL,
    @PayslipFooterText       NVARCHAR(500) = NULL,
    @CurrencyCode            VARCHAR(10) = 'LKR',
    @CurrencySymbol          NVARCHAR(10) = N'Rs.',
    @IsActive                BIT = 1,
    @RequestedBy             VARCHAR(100),
    @IPAddress               VARCHAR(50) = NULL,
    @UserAgent               NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Action NOT IN ('I', 'U')
        THROW 58010, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    SET @CompanyCode = NULLIF(LTRIM(RTRIM(@CompanyCode)), '');
    SET @CompanyName = NULLIF(LTRIM(RTRIM(@CompanyName)), '');
    SET @CurrencyCode = ISNULL(NULLIF(LTRIM(RTRIM(@CurrencyCode)), ''), 'LKR');
    SET @CurrencySymbol = ISNULL(NULLIF(LTRIM(RTRIM(@CurrencySymbol)), ''), N'Rs.');

    IF @CompanyCode IS NULL OR LEN(@CompanyCode) < 2
        THROW 58003, 'CompanyCode is required and must have at least 2 characters.', 1;

    IF @CompanyName IS NULL OR LEN(@CompanyName) < 2
        THROW 58003, 'CompanyName is required and must have at least 2 characters.', 1;

    IF @Email IS NOT NULL AND @Email NOT LIKE '%_@__%.__%'
        THROW 58009, 'Company email address is not in a valid format.', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @Action = 'I'
        BEGIN
            -- If setting active, deactivate existing active
            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_CompanySettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1;
            END

            INSERT INTO [dbo].[GP_CompanySettings] (
                [CompanyCode], [CompanyName], [RegistrationNumber], [TaxIdentificationNumber],
                [AddressLine1], [AddressLine2], [City], [District], [Country], [PostalCode],
                [Phone], [Email], [Website], [LogoPath], [ReportFooterText], [PayslipFooterText],
                [CurrencyCode], [CurrencySymbol], [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
            )
            VALUES (
                @CompanyCode, @CompanyName, @RegistrationNumber, @TaxIdentificationNumber,
                @AddressLine1, @AddressLine2, @City, @District, @Country, @PostalCode,
                @Phone, @Email, @Website, @LogoPath, @ReportFooterText, @PayslipFooterText,
                @CurrencyCode, @CurrencySymbol, @IsActive, SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
            );

            SET @CompanySettingID = SCOPE_IDENTITY();

            -- Audit log
            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'COMPANY', @CompanySettingID, 'INSERT',
                CONCAT('Code: ', @CompanyCode, ', Name: ', @CompanyName),
                'ALL_COLUMNS', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @CompanySettingID IS NULL OR @CompanySettingID <= 0
                THROW 58001, 'Valid CompanySettingID is required for update.', 1;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_CompanySettings] WHERE [CompanySettingID] = @CompanySettingID)
                THROW 58002, 'Company settings record not found.', 1;

            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_CompanySettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1 AND [CompanySettingID] <> @CompanySettingID;
            END

            UPDATE [dbo].[GP_CompanySettings]
            SET
                [CompanyCode]             = @CompanyCode,
                [CompanyName]             = @CompanyName,
                [RegistrationNumber]      = @RegistrationNumber,
                [TaxIdentificationNumber] = @TaxIdentificationNumber,
                [AddressLine1]            = @AddressLine1,
                [AddressLine2]            = @AddressLine2,
                [City]                    = @City,
                [District]                = @District,
                [Country]                 = @Country,
                [PostalCode]              = @PostalCode,
                [Phone]                   = @Phone,
                [Email]                   = @Email,
                [Website]                 = @Website,
                [LogoPath]                = @LogoPath,
                [ReportFooterText]        = @ReportFooterText,
                [PayslipFooterText]       = @PayslipFooterText,
                [CurrencyCode]            = @CurrencyCode,
                [CurrencySymbol]          = @CurrencySymbol,
                [IsActive]                = @IsActive,
                [UpdatedDate]             = SYSUTCDATETIME(),
                [UpdatedBy]               = @RequestedBy
            WHERE [CompanySettingID] = @CompanySettingID;

            -- Audit log
            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'COMPANY', @CompanySettingID, 'UPDATE',
                CONCAT('Code: ', @CompanyCode, ', Name: ', @CompanyName),
                'CompanyDetails', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END

        -- Synchronize GP_CompanyProfile to ensure reporting/payslip compatibility
        IF OBJECT_ID(N'[dbo].[GP_CompanyProfile]', N'U') IS NOT NULL AND @IsActive = 1
        BEGIN
            IF EXISTS (SELECT 1 FROM [dbo].[GP_CompanyProfile] WHERE [IsActive] = 1)
            BEGIN
                UPDATE [dbo].[GP_CompanyProfile]
                SET
                    [CompanyCode]            = @CompanyCode,
                    [CompanyName]            = @CompanyName,
                    [RegistrationNumber]     = @RegistrationNumber,
                    [TaxRegistrationNumber]  = @TaxIdentificationNumber,
                    [TaxIdentificationNumber]= @TaxIdentificationNumber,
                    [AddressLine1]           = @AddressLine1,
                    [AddressLine2]           = @AddressLine2,
                    [City]                   = @City,
                    [District]               = @District,
                    [Country]                = @Country,
                    [PostalCode]             = @PostalCode,
                    [Phone]                  = @Phone,
                    [Email]                  = @Email,
                    [Website]                = @Website,
                    [LogoPath]               = @LogoPath,
                    [ReportFooterText]       = @ReportFooterText,
                    [PayslipFooterText]      = @PayslipFooterText,
                    [CurrencyCode]           = @CurrencyCode,
                    [CurrencySymbol]         = @CurrencySymbol,
                    [UpdatedDate]            = SYSUTCDATETIME(),
                    [UpdatedBy]              = @RequestedBy
                WHERE [IsActive] = 1;
            END
            ELSE
            BEGIN
                INSERT INTO [dbo].[GP_CompanyProfile] (
                    [CompanyCode], [CompanyName], [RegistrationNumber], [TaxRegistrationNumber],
                    [TaxIdentificationNumber], [AddressLine1], [AddressLine2], [City], [District],
                    [Country], [PostalCode], [Phone], [Email], [Website], [LogoPath],
                    [ReportFooterText], [PayslipFooterText], [CurrencyCode], [CurrencySymbol],
                    [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
                )
                VALUES (
                    @CompanyCode, @CompanyName, @RegistrationNumber, @TaxIdentificationNumber,
                    @TaxIdentificationNumber, @AddressLine1, @AddressLine2, @City, @District,
                    @Country, @PostalCode, @Phone, @Email, @Website, @LogoPath,
                    @ReportFooterText, @PayslipFooterText, @CurrencyCode, @CurrencySymbol,
                    1, SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
                );
            END
        END

        COMMIT TRANSACTION;

        SELECT
            @CompanySettingID AS [CompanySettingID],
            'Company settings saved successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateCompanySettings]';
GO

-- ============================================================================
-- 4. [dbo].[GetGeneralSystemSettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetGeneralSystemSettings]
(
    @GeneralSettingID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @GeneralSettingID IS NOT NULL
    BEGIN
        SELECT TOP 1
            [GeneralSettingID], [TimeZone], [CurrencyCode], [CurrencySymbol],
            [LocaleCode], [DateFormat], [TimeFormat], [FirstDayOfWeek],
            [FinancialYearStartMonth], [DefaultPageSize], [DefaultExportRowLimit],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_GeneralSystemSettings]
        WHERE [GeneralSettingID] = @GeneralSettingID;
    END
    ELSE
    BEGIN
        SELECT TOP 1
            [GeneralSettingID], [TimeZone], [CurrencyCode], [CurrencySymbol],
            [LocaleCode], [DateFormat], [TimeFormat], [FirstDayOfWeek],
            [FinancialYearStartMonth], [DefaultPageSize], [DefaultExportRowLimit],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_GeneralSystemSettings]
        WHERE [IsActive] = 1;
    END
END
GO
PRINT '  + Created procedure [dbo].[GetGeneralSystemSettings]';
GO

-- ============================================================================
-- 5. [dbo].[InsertOrUpdateGeneralSystemSettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateGeneralSystemSettings]
(
    @Action                  CHAR(1), -- 'I' or 'U'
    @GeneralSettingID        INT = NULL,
    @TimeZone                NVARCHAR(100) = 'Asia/Colombo',
    @CurrencyCode            VARCHAR(10) = 'LKR',
    @CurrencySymbol          NVARCHAR(10) = N'Rs.',
    @LocaleCode              VARCHAR(20) = 'en-LK',
    @DateFormat              VARCHAR(30) = 'dd-MMM-yyyy',
    @TimeFormat              VARCHAR(20) = 'HH:mm',
    @FirstDayOfWeek          VARCHAR(20) = 'MONDAY',
    @FinancialYearStartMonth TINYINT = 1,
    @DefaultPageSize         INT = 25,
    @DefaultExportRowLimit   INT = 5000,
    @IsActive                BIT = 1,
    @RequestedBy             VARCHAR(100),
    @IPAddress               VARCHAR(50) = NULL,
    @UserAgent               NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Action NOT IN ('I', 'U')
        THROW 58010, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    SET @TimeZone = ISNULL(NULLIF(LTRIM(RTRIM(@TimeZone)), ''), 'Asia/Colombo');
    SET @CurrencyCode = ISNULL(NULLIF(LTRIM(RTRIM(@CurrencyCode)), ''), 'LKR');
    SET @CurrencySymbol = ISNULL(NULLIF(LTRIM(RTRIM(@CurrencySymbol)), ''), N'Rs.');
    SET @LocaleCode = ISNULL(NULLIF(LTRIM(RTRIM(@LocaleCode)), ''), 'en-LK');
    SET @DateFormat = ISNULL(NULLIF(LTRIM(RTRIM(@DateFormat)), ''), 'dd-MMM-yyyy');
    SET @TimeFormat = ISNULL(NULLIF(LTRIM(RTRIM(@TimeFormat)), ''), 'HH:mm');
    SET @FirstDayOfWeek = UPPER(ISNULL(NULLIF(LTRIM(RTRIM(@FirstDayOfWeek)), ''), 'MONDAY'));

    IF @FirstDayOfWeek NOT IN ('MONDAY', 'SUNDAY', 'SATURDAY')
        THROW 58006, 'FirstDayOfWeek must be MONDAY, SUNDAY, or SATURDAY.', 1;

    IF @FinancialYearStartMonth NOT BETWEEN 1 AND 12
        THROW 58005, 'FinancialYearStartMonth must be between 1 and 12.', 1;

    IF @DefaultPageSize NOT BETWEEN 5 AND 500
        THROW 58005, 'DefaultPageSize must be between 5 and 500.', 1;

    IF @DefaultExportRowLimit NOT BETWEEN 100 AND 100000
        THROW 58005, 'DefaultExportRowLimit must be between 100 and 100,000.', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @Action = 'I'
        BEGIN
            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_GeneralSystemSettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1;
            END

            INSERT INTO [dbo].[GP_GeneralSystemSettings] (
                [TimeZone], [CurrencyCode], [CurrencySymbol], [LocaleCode],
                [DateFormat], [TimeFormat], [FirstDayOfWeek], [FinancialYearStartMonth],
                [DefaultPageSize], [DefaultExportRowLimit], [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
            )
            VALUES (
                @TimeZone, @CurrencyCode, @CurrencySymbol, @LocaleCode,
                @DateFormat, @TimeFormat, @FirstDayOfWeek, @FinancialYearStartMonth,
                @DefaultPageSize, @DefaultExportRowLimit, @IsActive, SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
            );

            SET @GeneralSettingID = SCOPE_IDENTITY();

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'GENERAL', @GeneralSettingID, 'INSERT',
                CONCAT('TimeZone: ', @TimeZone, ', Currency: ', @CurrencyCode),
                'ALL_COLUMNS', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @GeneralSettingID IS NULL OR @GeneralSettingID <= 0
                THROW 58001, 'Valid GeneralSettingID is required for update.', 1;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_GeneralSystemSettings] WHERE [GeneralSettingID] = @GeneralSettingID)
                THROW 58002, 'General system settings record not found.', 1;

            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_GeneralSystemSettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1 AND [GeneralSettingID] <> @GeneralSettingID;
            END

            UPDATE [dbo].[GP_GeneralSystemSettings]
            SET
                [TimeZone]                = @TimeZone,
                [CurrencyCode]            = @CurrencyCode,
                [CurrencySymbol]          = @CurrencySymbol,
                [LocaleCode]              = @LocaleCode,
                [DateFormat]              = @DateFormat,
                [TimeFormat]              = @TimeFormat,
                [FirstDayOfWeek]          = @FirstDayOfWeek,
                [FinancialYearStartMonth] = @FinancialYearStartMonth,
                [DefaultPageSize]         = @DefaultPageSize,
                [DefaultExportRowLimit]   = @DefaultExportRowLimit,
                [IsActive]                = @IsActive,
                [UpdatedDate]             = SYSUTCDATETIME(),
                [UpdatedBy]               = @RequestedBy
            WHERE [GeneralSettingID] = @GeneralSettingID;

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'GENERAL', @GeneralSettingID, 'UPDATE',
                CONCAT('TimeZone: ', @TimeZone, ', Currency: ', @CurrencyCode),
                'GeneralSettings', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END

        COMMIT TRANSACTION;

        SELECT
            @GeneralSettingID AS [GeneralSettingID],
            'General settings saved successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateGeneralSystemSettings]';
GO

-- ============================================================================
-- 6. [dbo].[GetSecuritySettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetSecuritySettings]
(
    @SecuritySettingID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @SecuritySettingID IS NOT NULL
    BEGIN
        SELECT TOP 1
            [SecuritySettingID], [MaximumFailedLoginAttempts], [SessionTimeoutMinutes],
            [PasswordExpiryDays], [PasswordChangeReminderDays], [MinimumPasswordLength],
            [RequireUppercase], [RequireLowercase], [RequireNumber], [RequireSpecialCharacter],
            [PasswordHistoryCount], [TemporaryLockoutMinutes], [AllowPermanentLockout],
            [RequireRecentAuthForSensitiveOps], [RecentAuthWindowMinutes],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_SecuritySettings]
        WHERE [SecuritySettingID] = @SecuritySettingID;
    END
    ELSE
    BEGIN
        SELECT TOP 1
            [SecuritySettingID], [MaximumFailedLoginAttempts], [SessionTimeoutMinutes],
            [PasswordExpiryDays], [PasswordChangeReminderDays], [MinimumPasswordLength],
            [RequireUppercase], [RequireLowercase], [RequireNumber], [RequireSpecialCharacter],
            [PasswordHistoryCount], [TemporaryLockoutMinutes], [AllowPermanentLockout],
            [RequireRecentAuthForSensitiveOps], [RecentAuthWindowMinutes],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_SecuritySettings]
        WHERE [IsActive] = 1;
    END
END
GO
PRINT '  + Created procedure [dbo].[GetSecuritySettings]';
GO

-- ============================================================================
-- 7. [dbo].[InsertOrUpdateSecuritySettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateSecuritySettings]
(
    @Action                      CHAR(1), -- 'I' or 'U'
    @SecuritySettingID           INT = NULL,
    @MaximumFailedLoginAttempts  INT = 3,
    @SessionTimeoutMinutes       INT = 30,
    @PasswordExpiryDays          INT = 45,
    @PasswordChangeReminderDays  INT = 7,
    @MinimumPasswordLength       INT = 8,
    @RequireUppercase            BIT = 1,
    @RequireLowercase            BIT = 1,
    @RequireNumber               BIT = 1,
    @RequireSpecialCharacter     BIT = 1,
    @PasswordHistoryCount        INT = 5,
    @TemporaryLockoutMinutes          INT = 15,
    @AllowPermanentLockout            BIT = 0,
    @RequireRecentAuthForSensitiveOps BIT = 1,
    @RecentAuthWindowMinutes          INT = 15,
    @IsActive                         BIT = 1,
    @RequestedBy                 VARCHAR(100),
    @IPAddress                   VARCHAR(50) = NULL,
    @UserAgent                   NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Action NOT IN ('I', 'U')
        THROW 58010, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    IF @MaximumFailedLoginAttempts NOT BETWEEN 1 AND 20
        THROW 58005, 'MaximumFailedLoginAttempts must be between 1 and 20.', 1;

    IF @SessionTimeoutMinutes NOT BETWEEN 5 AND 1440
        THROW 58005, 'SessionTimeoutMinutes must be between 5 and 1440 minutes.', 1;

    IF @PasswordExpiryDays NOT BETWEEN 0 AND 365
        THROW 58005, 'PasswordExpiryDays must be between 0 and 365 days (0 disables expiry).', 1;

    IF @PasswordExpiryDays > 0 AND @PasswordChangeReminderDays >= @PasswordExpiryDays
        THROW 58007, 'Password change reminder days must be strictly less than the password expiry period.', 1;

    IF @MinimumPasswordLength NOT BETWEEN 6 AND 64
        THROW 58005, 'MinimumPasswordLength must be between 6 and 64 characters.', 1;

    IF @PasswordHistoryCount NOT BETWEEN 0 AND 24
        THROW 58005, 'PasswordHistoryCount must be between 0 and 24.', 1;

    IF @TemporaryLockoutMinutes NOT BETWEEN 1 AND 1440
        THROW 58005, 'TemporaryLockoutMinutes must be between 1 and 1440 minutes.', 1;

    IF @RecentAuthWindowMinutes NOT BETWEEN 1 AND 1440
        THROW 58005, 'RecentAuthWindowMinutes must be between 1 and 1440 minutes.', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @Action = 'I'
        BEGIN
            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_SecuritySettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1;
            END

            INSERT INTO [dbo].[GP_SecuritySettings] (
                [MaximumFailedLoginAttempts], [SessionTimeoutMinutes], [PasswordExpiryDays],
                [PasswordChangeReminderDays], [MinimumPasswordLength], [RequireUppercase],
                [RequireLowercase], [RequireNumber], [RequireSpecialCharacter],
                [PasswordHistoryCount], [TemporaryLockoutMinutes], [AllowPermanentLockout],
                [RequireRecentAuthForSensitiveOps], [RecentAuthWindowMinutes],
                [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
            )
            VALUES (
                @MaximumFailedLoginAttempts, @SessionTimeoutMinutes, @PasswordExpiryDays,
                @PasswordChangeReminderDays, @MinimumPasswordLength, @RequireUppercase,
                @RequireLowercase, @RequireNumber, @RequireSpecialCharacter,
                @PasswordHistoryCount, @TemporaryLockoutMinutes, @AllowPermanentLockout,
                @RequireRecentAuthForSensitiveOps, @RecentAuthWindowMinutes,
                @IsActive, SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
            );

            SET @SecuritySettingID = SCOPE_IDENTITY();

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'SECURITY', @SecuritySettingID, 'INSERT',
                CONCAT('MaxFailed: ', @MaximumFailedLoginAttempts, ', Expiry: ', @PasswordExpiryDays, ', MinLen: ', @MinimumPasswordLength),
                'ALL_COLUMNS', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @SecuritySettingID IS NULL OR @SecuritySettingID <= 0
                THROW 58001, 'Valid SecuritySettingID is required for update.', 1;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_SecuritySettings] WHERE [SecuritySettingID] = @SecuritySettingID)
                THROW 58002, 'Security settings record not found.', 1;

            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_SecuritySettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1 AND [SecuritySettingID] <> @SecuritySettingID;
            END

            UPDATE [dbo].[GP_SecuritySettings]
            SET
                [MaximumFailedLoginAttempts]  = @MaximumFailedLoginAttempts,
                [SessionTimeoutMinutes]       = @SessionTimeoutMinutes,
                [PasswordExpiryDays]          = @PasswordExpiryDays,
                [PasswordChangeReminderDays]  = @PasswordChangeReminderDays,
                [MinimumPasswordLength]       = @MinimumPasswordLength,
                [RequireUppercase]            = @RequireUppercase,
                [RequireLowercase]            = @RequireLowercase,
                [RequireNumber]               = @RequireNumber,
                [RequireSpecialCharacter]     = @RequireSpecialCharacter,
                [PasswordHistoryCount]        = @PasswordHistoryCount,
                [TemporaryLockoutMinutes]     = @TemporaryLockoutMinutes,
                [AllowPermanentLockout]       = @AllowPermanentLockout,
                [RequireRecentAuthForSensitiveOps] = @RequireRecentAuthForSensitiveOps,
                [RecentAuthWindowMinutes]     = @RecentAuthWindowMinutes,
                [IsActive]                    = @IsActive,
                [UpdatedDate]                 = SYSUTCDATETIME(),
                [UpdatedBy]                   = @RequestedBy
            WHERE [SecuritySettingID] = @SecuritySettingID;

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'SECURITY', @SecuritySettingID, 'UPDATE',
                CONCAT('MaxFailed: ', @MaximumFailedLoginAttempts, ', Expiry: ', @PasswordExpiryDays, ', MinLen: ', @MinimumPasswordLength),
                'SecurityPolicies', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END

        COMMIT TRANSACTION;

        SELECT
            @SecuritySettingID AS [SecuritySettingID],
            'Security settings saved successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateSecuritySettings]';
GO

-- ============================================================================
-- 8. [dbo].[GetNotificationSettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetNotificationSettings]
(
    @NotificationSettingID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @NotificationSettingID IS NOT NULL
    BEGIN
        SELECT TOP 1
            [NotificationSettingID], [EnableInAppNotifications], [EnableEmailNotifications],
            [LeaveApplicationNotification], [LeaveApprovalReminder],
            [AttendanceExceptionNotification], [PayrollCompletionNotification],
            [EmailSenderName], [EmailSenderAddress], [ReminderIntervalHours],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_NotificationSettings]
        WHERE [NotificationSettingID] = @NotificationSettingID;
    END
    ELSE
    BEGIN
        SELECT TOP 1
            [NotificationSettingID], [EnableInAppNotifications], [EnableEmailNotifications],
            [LeaveApplicationNotification], [LeaveApprovalReminder],
            [AttendanceExceptionNotification], [PayrollCompletionNotification],
            [EmailSenderName], [EmailSenderAddress], [ReminderIntervalHours],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_NotificationSettings]
        WHERE [IsActive] = 1;
    END
END
GO
PRINT '  + Created procedure [dbo].[GetNotificationSettings]';
GO

-- ============================================================================
-- 9. [dbo].[InsertOrUpdateNotificationSettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateNotificationSettings]
(
    @Action                          CHAR(1), -- 'I' or 'U'
    @NotificationSettingID           INT = NULL,
    @EnableInAppNotifications        BIT = 1,
    @EnableEmailNotifications        BIT = 0,
    @LeaveApplicationNotification    BIT = 1,
    @LeaveApprovalReminder           BIT = 1,
    @AttendanceExceptionNotification BIT = 1,
    @PayrollCompletionNotification   BIT = 1,
    @EmailSenderName                 NVARCHAR(100) = 'SE HR System',
    @EmailSenderAddress              NVARCHAR(200) = 'noreply@seproject.local',
    @ReminderIntervalHours           INT = 24,
    @IsActive                        BIT = 1,
    @RequestedBy                     VARCHAR(100),
    @IPAddress                       VARCHAR(50) = NULL,
    @UserAgent                       NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Action NOT IN ('I', 'U')
        THROW 58010, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    SET @EmailSenderName = ISNULL(NULLIF(LTRIM(RTRIM(@EmailSenderName)), ''), 'SE HR System');
    SET @EmailSenderAddress = ISNULL(NULLIF(LTRIM(RTRIM(@EmailSenderAddress)), ''), 'noreply@seproject.local');

    IF @EmailSenderAddress NOT LIKE '%_@__%.__%'
        THROW 58009, 'Email sender address is not in a valid format.', 1;

    IF @ReminderIntervalHours NOT BETWEEN 1 AND 168
        THROW 58005, 'ReminderIntervalHours must be between 1 and 168 hours (1 to 7 days).', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @Action = 'I'
        BEGIN
            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_NotificationSettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1;
            END

            INSERT INTO [dbo].[GP_NotificationSettings] (
                [EnableInAppNotifications], [EnableEmailNotifications],
                [LeaveApplicationNotification], [LeaveApprovalReminder],
                [AttendanceExceptionNotification], [PayrollCompletionNotification],
                [EmailSenderName], [EmailSenderAddress], [ReminderIntervalHours],
                [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
            )
            VALUES (
                @EnableInAppNotifications, @EnableEmailNotifications,
                @LeaveApplicationNotification, @LeaveApprovalReminder,
                @AttendanceExceptionNotification, @PayrollCompletionNotification,
                @EmailSenderName, @EmailSenderAddress, @ReminderIntervalHours,
                @IsActive, SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
            );

            SET @NotificationSettingID = SCOPE_IDENTITY();

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'NOTIFICATION', @NotificationSettingID, 'INSERT',
                CONCAT('InApp: ', @EnableInAppNotifications, ', Email: ', @EnableEmailNotifications),
                'ALL_COLUMNS', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @NotificationSettingID IS NULL OR @NotificationSettingID <= 0
                THROW 58001, 'Valid NotificationSettingID is required for update.', 1;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationSettings] WHERE [NotificationSettingID] = @NotificationSettingID)
                THROW 58002, 'Notification settings record not found.', 1;

            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_NotificationSettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1 AND [NotificationSettingID] <> @NotificationSettingID;
            END

            UPDATE [dbo].[GP_NotificationSettings]
            SET
                [EnableInAppNotifications]        = @EnableInAppNotifications,
                [EnableEmailNotifications]        = @EnableEmailNotifications,
                [LeaveApplicationNotification]    = @LeaveApplicationNotification,
                [LeaveApprovalReminder]           = @LeaveApprovalReminder,
                [AttendanceExceptionNotification] = @AttendanceExceptionNotification,
                [PayrollCompletionNotification]   = @PayrollCompletionNotification,
                [EmailSenderName]                 = @EmailSenderName,
                [EmailSenderAddress]              = @EmailSenderAddress,
                [ReminderIntervalHours]           = @ReminderIntervalHours,
                [IsActive]                        = @IsActive,
                [UpdatedDate]                     = SYSUTCDATETIME(),
                [UpdatedBy]                       = @RequestedBy
            WHERE [NotificationSettingID] = @NotificationSettingID;

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'NOTIFICATION', @NotificationSettingID, 'UPDATE',
                CONCAT('InApp: ', @EnableInAppNotifications, ', Email: ', @EnableEmailNotifications),
                'NotificationSettings', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END

        COMMIT TRANSACTION;

        SELECT
            @NotificationSettingID AS [NotificationSettingID],
            'Notification settings saved successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateNotificationSettings]';
GO

-- ============================================================================
-- 10. [dbo].[GetIntegrationSettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetIntegrationSettings]
(
    @IntegrationCode VARCHAR(50) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        [IntegrationSettingID], [IntegrationCode], [IntegrationName],
        [IntegrationType], [IsEnabled], [EndpointUrl],
        [SynchronizationIntervalMinutes], [LastSuccessfulSyncDate],
        [LastFailedSyncDate], [LastFailureSummary], [ConfigurationStatus],
        [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
    FROM [dbo].[GP_IntegrationSettings]
    WHERE (@IntegrationCode IS NULL OR [IntegrationCode] = @IntegrationCode)
    ORDER BY [IntegrationSettingID];
END
GO
PRINT '  + Created procedure [dbo].[GetIntegrationSettings]';
GO

-- ============================================================================
-- 11. [dbo].[InsertOrUpdateIntegrationSettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateIntegrationSettings]
(
    @IntegrationCode                VARCHAR(50),
    @IntegrationName                NVARCHAR(100) = NULL,
    @IsEnabled                      BIT,
    @EndpointUrl                    NVARCHAR(500) = NULL,
    @SynchronizationIntervalMinutes INT = 60,
    @ConfigurationStatus           VARCHAR(50) = 'CONFIGURED',
    @RequestedBy                    VARCHAR(100),
    @IPAddress                      VARCHAR(50) = NULL,
    @UserAgent                      NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @IntegrationCode = NULLIF(LTRIM(RTRIM(@IntegrationCode)), '');
    IF @IntegrationCode IS NULL
        THROW 58003, 'IntegrationCode is required.', 1;

    IF @SynchronizationIntervalMinutes NOT BETWEEN 1 AND 10080
        THROW 58005, 'SynchronizationIntervalMinutes must be between 1 and 10080 (1 week).', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_IntegrationSettings] WHERE [IntegrationCode] = @IntegrationCode)
            THROW 58002, 'Integration code not recognized or configured.', 1;

        UPDATE [dbo].[GP_IntegrationSettings]
        SET
            [IntegrationName]                = ISNULL(@IntegrationName, [IntegrationName]),
            [IsEnabled]                      = @IsEnabled,
            [EndpointUrl]                    = @EndpointUrl,
            [SynchronizationIntervalMinutes] = @SynchronizationIntervalMinutes,
            [ConfigurationStatus]            = ISNULL(@ConfigurationStatus, [ConfigurationStatus]),
            [UpdatedDate]                    = SYSUTCDATETIME(),
            [UpdatedBy]                      = @RequestedBy
        WHERE [IntegrationCode] = @IntegrationCode;

        INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
            [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
        )
        VALUES (
            'INTEGRATION',
            (SELECT TOP 1 [IntegrationSettingID] FROM [dbo].[GP_IntegrationSettings] WHERE [IntegrationCode] = @IntegrationCode),
            'UPDATE',
            CONCAT('Code: ', @IntegrationCode, ', Enabled: ', @IsEnabled, ', Interval: ', @SynchronizationIntervalMinutes),
            'IntegrationConfig', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
        );

        COMMIT TRANSACTION;

        SELECT
            @IntegrationCode AS [IntegrationCode],
            'Integration settings updated successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateIntegrationSettings]';
GO

-- ============================================================================
-- 12. [dbo].[UpdateIntegrationSyncStatus]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateIntegrationSyncStatus]
(
    @IntegrationCode   VARCHAR(50),
    @IsSuccess         BIT,
    @FailureSummary    NVARCHAR(1000) = NULL,
    @SyncDate          DATETIME2(7) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SyncDate = ISNULL(@SyncDate, SYSUTCDATETIME());

    IF @IsSuccess = 1
    BEGIN
        UPDATE [dbo].[GP_IntegrationSettings]
        SET
            [LastSuccessfulSyncDate] = @SyncDate,
            [LastFailureSummary]     = NULL,
            [ConfigurationStatus]    = 'HEALTHY',
            [UpdatedDate]            = @SyncDate,
            [UpdatedBy]              = 'System_HealthCheck'
        WHERE [IntegrationCode] = @IntegrationCode;
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_IntegrationSettings]
        SET
            [LastFailedSyncDate]     = @SyncDate,
            [LastFailureSummary]     = @FailureSummary,
            [ConfigurationStatus]    = 'ERROR',
            [UpdatedDate]            = @SyncDate,
            [UpdatedBy]              = 'System_HealthCheck'
        WHERE [IntegrationCode] = @IntegrationCode;
    END

    SELECT @IntegrationCode AS [IntegrationCode], @IsSuccess AS [IsSuccess];
END
GO
PRINT '  + Created procedure [dbo].[UpdateIntegrationSyncStatus]';
GO

-- ============================================================================
-- 13. [dbo].[GetDocumentPolicySettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDocumentPolicySettings]
(
    @DocumentPolicyID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @DocumentPolicyID IS NOT NULL
    BEGIN
        SELECT TOP 1
            [DocumentPolicyID], [MaximumUploadSizeMB], [AllowedLeaveDocumentExtensions],
            [AllowedAttendanceDocumentExtensions], [DocumentRetentionDays],
            [ReportMaximumExportRows], [StorageProvider],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_DocumentPolicySettings]
        WHERE [DocumentPolicyID] = @DocumentPolicyID;
    END
    ELSE
    BEGIN
        SELECT TOP 1
            [DocumentPolicyID], [MaximumUploadSizeMB], [AllowedLeaveDocumentExtensions],
            [AllowedAttendanceDocumentExtensions], [DocumentRetentionDays],
            [ReportMaximumExportRows], [StorageProvider],
            [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        FROM [dbo].[GP_DocumentPolicySettings]
        WHERE [IsActive] = 1;
    END
END
GO
PRINT '  + Created procedure [dbo].[GetDocumentPolicySettings]';
GO

-- ============================================================================
-- 14. [dbo].[InsertOrUpdateDocumentPolicySettings]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateDocumentPolicySettings]
(
    @Action                              CHAR(1), -- 'I' or 'U'
    @DocumentPolicyID                    INT = NULL,
    @MaximumUploadSizeMB                 INT = 10,
    @AllowedLeaveDocumentExtensions      VARCHAR(200) = '.pdf,.png,.jpg,.jpeg',
    @AllowedAttendanceDocumentExtensions VARCHAR(200) = '.pdf,.png,.jpg,.jpeg,.csv,.xlsx',
    @DocumentRetentionDays               INT = 365,
    @ReportMaximumExportRows             INT = 25000,
    @StorageProvider                     VARCHAR(50) = 'LOCAL_SECURE',
    @IsActive                            BIT = 1,
    @RequestedBy                         VARCHAR(100),
    @IPAddress                           VARCHAR(50) = NULL,
    @UserAgent                           NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Action NOT IN ('I', 'U')
        THROW 58010, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    IF @MaximumUploadSizeMB NOT BETWEEN 1 AND 100
        THROW 58005, 'MaximumUploadSizeMB must be between 1 and 100 MB.', 1;

    IF @DocumentRetentionDays NOT BETWEEN 30 AND 3650
        THROW 58005, 'DocumentRetentionDays must be between 30 and 3650 days.', 1;

    IF @ReportMaximumExportRows NOT BETWEEN 100 AND 100000
        THROW 58005, 'ReportMaximumExportRows must be between 100 and 100,000.', 1;

    SET @AllowedLeaveDocumentExtensions = ISNULL(NULLIF(LTRIM(RTRIM(@AllowedLeaveDocumentExtensions)), ''), '.pdf,.png,.jpg,.jpeg');
    SET @AllowedAttendanceDocumentExtensions = ISNULL(NULLIF(LTRIM(RTRIM(@AllowedAttendanceDocumentExtensions)), ''), '.pdf,.png,.jpg,.jpeg,.csv,.xlsx');
    SET @StorageProvider = ISNULL(NULLIF(LTRIM(RTRIM(@StorageProvider)), ''), 'LOCAL_SECURE');

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @Action = 'I'
        BEGIN
            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_DocumentPolicySettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1;
            END

            INSERT INTO [dbo].[GP_DocumentPolicySettings] (
                [MaximumUploadSizeMB], [AllowedLeaveDocumentExtensions],
                [AllowedAttendanceDocumentExtensions], [DocumentRetentionDays],
                [ReportMaximumExportRows], [StorageProvider],
                [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
            )
            VALUES (
                @MaximumUploadSizeMB, @AllowedLeaveDocumentExtensions,
                @AllowedAttendanceDocumentExtensions, @DocumentRetentionDays,
                @ReportMaximumExportRows, @StorageProvider,
                @IsActive, SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
            );

            SET @DocumentPolicyID = SCOPE_IDENTITY();

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'DOCUMENT', @DocumentPolicyID, 'INSERT',
                CONCAT('MaxSize: ', @MaximumUploadSizeMB, 'MB, Retention: ', @DocumentRetentionDays, 'd'),
                'ALL_COLUMNS', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @DocumentPolicyID IS NULL OR @DocumentPolicyID <= 0
                THROW 58001, 'Valid DocumentPolicyID is required for update.', 1;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_DocumentPolicySettings] WHERE [DocumentPolicyID] = @DocumentPolicyID)
                THROW 58002, 'Document policy settings record not found.', 1;

            IF @IsActive = 1
            BEGIN
                UPDATE [dbo].[GP_DocumentPolicySettings]
                SET [IsActive] = 0, [UpdatedDate] = SYSUTCDATETIME(), [UpdatedBy] = @RequestedBy
                WHERE [IsActive] = 1 AND [DocumentPolicyID] <> @DocumentPolicyID;
            END

            UPDATE [dbo].[GP_DocumentPolicySettings]
            SET
                [MaximumUploadSizeMB]                 = @MaximumUploadSizeMB,
                [AllowedLeaveDocumentExtensions]      = @AllowedLeaveDocumentExtensions,
                [AllowedAttendanceDocumentExtensions] = @AllowedAttendanceDocumentExtensions,
                [DocumentRetentionDays]               = @DocumentRetentionDays,
                [ReportMaximumExportRows]             = @ReportMaximumExportRows,
                [StorageProvider]                     = @StorageProvider,
                [IsActive]                            = @IsActive,
                [UpdatedDate]                         = SYSUTCDATETIME(),
                [UpdatedBy]                           = @RequestedBy
            WHERE [DocumentPolicyID] = @DocumentPolicyID;

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'DOCUMENT', @DocumentPolicyID, 'UPDATE',
                CONCAT('MaxSize: ', @MaximumUploadSizeMB, 'MB, Retention: ', @DocumentRetentionDays, 'd'),
                'DocumentPolicy', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END

        COMMIT TRANSACTION;

        SELECT
            @DocumentPolicyID AS [DocumentPolicyID],
            'Document policies saved successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateDocumentPolicySettings]';
GO

-- ============================================================================
-- 15. [dbo].[GetNumberSequenceList]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetNumberSequenceList]
(
    @SequenceCode VARCHAR(50) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        [SequenceID], [SequenceCode], [SequenceName], [PrefixFormat],
        [CurrentNumber], [NumberPadding], [ResetFrequency],
        [LastResetYear], [LastResetMonth],
        [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
    FROM [dbo].[GP_NumberSequences]
    WHERE (@SequenceCode IS NULL OR [SequenceCode] = @SequenceCode)
    ORDER BY [SequenceID];
END
GO
PRINT '  + Created procedure [dbo].[GetNumberSequenceList]';
GO

-- ============================================================================
-- 16. [dbo].[InsertOrUpdateNumberSequence]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateNumberSequence]
(
    @Action         CHAR(1), -- 'I' or 'U'
    @SequenceID     INT = NULL,
    @SequenceCode   VARCHAR(50),
    @SequenceName   NVARCHAR(100),
    @PrefixFormat   VARCHAR(50),
    @CurrentNumber  BIGINT = 0,
    @NumberPadding  INT = 4,
    @ResetFrequency VARCHAR(20) = 'NEVER',
    @IsActive       BIT = 1,
    @RequestedBy    VARCHAR(100),
    @IPAddress      VARCHAR(50) = NULL,
    @UserAgent      NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Action NOT IN ('I', 'U')
        THROW 58010, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    SET @SequenceCode = UPPER(NULLIF(LTRIM(RTRIM(@SequenceCode)), ''));
    SET @SequenceName = NULLIF(LTRIM(RTRIM(@SequenceName)), '');
    SET @PrefixFormat = NULLIF(LTRIM(RTRIM(@PrefixFormat)), '');
    SET @ResetFrequency = UPPER(ISNULL(NULLIF(LTRIM(RTRIM(@ResetFrequency)), ''), 'NEVER'));

    IF @SequenceCode IS NULL OR LEN(@SequenceCode) < 3
        THROW 58003, 'SequenceCode is required and must have at least 3 characters.', 1;

    IF @SequenceName IS NULL OR LEN(@SequenceName) < 3
        THROW 58003, 'SequenceName is required and must have at least 3 characters.', 1;

    IF @PrefixFormat IS NULL
        THROW 58003, 'PrefixFormat is required.', 1;

    IF @NumberPadding NOT BETWEEN 2 AND 10
        THROW 58005, 'NumberPadding must be between 2 and 10.', 1;

    IF @ResetFrequency NOT IN ('NEVER', 'YEARLY', 'MONTHLY')
        THROW 58006, 'ResetFrequency must be NEVER, YEARLY, or MONTHLY.', 1;

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @Action = 'I'
        BEGIN
            IF EXISTS (SELECT 1 FROM [dbo].[GP_NumberSequences] WHERE [SequenceCode] = @SequenceCode)
                THROW 58004, 'A number sequence with this SequenceCode already exists.', 1;

            INSERT INTO [dbo].[GP_NumberSequences] (
                [SequenceCode], [SequenceName], [PrefixFormat], [CurrentNumber],
                [NumberPadding], [ResetFrequency], [IsActive],
                [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
            )
            VALUES (
                @SequenceCode, @SequenceName, @PrefixFormat, @CurrentNumber,
                @NumberPadding, @ResetFrequency, @IsActive,
                SYSUTCDATETIME(), @RequestedBy, SYSUTCDATETIME(), @RequestedBy
            );

            SET @SequenceID = SCOPE_IDENTITY();

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'SEQUENCE', @SequenceID, 'INSERT',
                CONCAT('Code: ', @SequenceCode, ', Prefix: ', @PrefixFormat, ', Reset: ', @ResetFrequency),
                'ALL_COLUMNS', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END
        ELSE IF @Action = 'U'
        BEGIN
            IF @SequenceID IS NULL OR @SequenceID <= 0
                THROW 58001, 'Valid SequenceID is required for update.', 1;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NumberSequences] WHERE [SequenceID] = @SequenceID)
                THROW 58002, 'Number sequence record not found.', 1;

            IF EXISTS (SELECT 1 FROM [dbo].[GP_NumberSequences] WHERE [SequenceCode] = @SequenceCode AND [SequenceID] <> @SequenceID)
                THROW 58004, 'Another number sequence with this SequenceCode already exists.', 1;

            UPDATE [dbo].[GP_NumberSequences]
            SET
                [SequenceCode]   = @SequenceCode,
                [SequenceName]   = @SequenceName,
                [PrefixFormat]   = @PrefixFormat,
                [CurrentNumber]  = @CurrentNumber,
                [NumberPadding]  = @NumberPadding,
                [ResetFrequency] = @ResetFrequency,
                [IsActive]       = @IsActive,
                [UpdatedDate]    = SYSUTCDATETIME(),
                [UpdatedBy]      = @RequestedBy
            WHERE [SequenceID] = @SequenceID;

            INSERT INTO [dbo].[GP_SystemSettingAuditHistory] (
                [SettingSection], [SettingRecordID], [ActionType], [NewValues], [ChangedColumns], [ChangedBy], [ChangedDate], [IPAddress], [UserAgent]
            )
            VALUES (
                'SEQUENCE', @SequenceID, 'UPDATE',
                CONCAT('Code: ', @SequenceCode, ', Prefix: ', @PrefixFormat, ', Reset: ', @ResetFrequency),
                'SequenceDetails', @RequestedBy, SYSUTCDATETIME(), @IPAddress, @UserAgent
            );
        END

        COMMIT TRANSACTION;

        SELECT
            @SequenceID AS [SequenceID],
            'Number sequence saved successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[InsertOrUpdateNumberSequence]';
GO

-- ============================================================================
-- 17. [dbo].[GetNextNumberSequence]
-- Concurrency-safe atomic number generator and previewer
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetNextNumberSequence]
(
    @SequenceCode      VARCHAR(50),
    @PreviewOnly       BIT = 1,
    @GeneratedNumber   NVARCHAR(100) = NULL OUTPUT
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @SequenceCode = UPPER(NULLIF(LTRIM(RTRIM(@SequenceCode)), ''));
    IF @SequenceCode IS NULL
        THROW 58003, 'SequenceCode is required.', 1;

    DECLARE @SequenceID INT;
    DECLARE @PrefixFormat VARCHAR(50);
    DECLARE @CurrentNumber BIGINT;
    DECLARE @NumberPadding INT;
    DECLARE @ResetFrequency VARCHAR(20);
    DECLARE @LastResetYear INT;
    DECLARE @LastResetMonth INT;
    DECLARE @IsActive BIT;

    DECLARE @CurYear INT = YEAR(GETDATE());
    DECLARE @CurMonth INT = MONTH(GETDATE());
    DECLARE @NextNumber BIGINT;
    DECLARE @PaddedNumber VARCHAR(20);
    DECLARE @EvaluatedPrefix VARCHAR(50);

    BEGIN TRANSACTION;
    BEGIN TRY
        -- Fetch with rowlock & updlock to serialize concurrent requests
        SELECT
            @SequenceID     = [SequenceID],
            @PrefixFormat   = [PrefixFormat],
            @CurrentNumber  = [CurrentNumber],
            @NumberPadding  = [NumberPadding],
            @ResetFrequency = [ResetFrequency],
            @LastResetYear  = [LastResetYear],
            @LastResetMonth = [LastResetMonth],
            @IsActive       = [IsActive]
        FROM [dbo].[GP_NumberSequences] WITH (UPDLOCK, ROWLOCK)
        WHERE [SequenceCode] = @SequenceCode;

        IF @SequenceID IS NULL
            THROW 58002, 'Sequence code not found in GP_NumberSequences.', 1;

        IF @IsActive = 0
            THROW 58006, 'This number sequence is currently inactive.', 1;

        -- Evaluate Reset policy
        IF @ResetFrequency = 'YEARLY' AND (@LastResetYear IS NULL OR @LastResetYear < @CurYear)
        BEGIN
            SET @NextNumber = 1;
            IF @PreviewOnly = 0
            BEGIN
                UPDATE [dbo].[GP_NumberSequences]
                SET [CurrentNumber]  = 1,
                    [LastResetYear]  = @CurYear,
                    [LastResetMonth] = @CurMonth,
                    [UpdatedDate]    = SYSUTCDATETIME()
                WHERE [SequenceID] = @SequenceID;
            END
        END
        ELSE IF @ResetFrequency = 'MONTHLY' AND (@LastResetYear IS NULL OR @LastResetYear < @CurYear OR @LastResetMonth IS NULL OR @LastResetMonth < @CurMonth)
        BEGIN
            SET @NextNumber = 1;
            IF @PreviewOnly = 0
            BEGIN
                UPDATE [dbo].[GP_NumberSequences]
                SET [CurrentNumber]  = 1,
                    [LastResetYear]  = @CurYear,
                    [LastResetMonth] = @CurMonth,
                    [UpdatedDate]    = SYSUTCDATETIME()
                WHERE [SequenceID] = @SequenceID;
            END
        END
        ELSE
        BEGIN
            SET @NextNumber = @CurrentNumber + 1;
            IF @PreviewOnly = 0
            BEGIN
                UPDATE [dbo].[GP_NumberSequences]
                SET [CurrentNumber]  = @NextNumber,
                    [LastResetYear]  = @CurYear,
                    [LastResetMonth] = @CurMonth,
                    [UpdatedDate]    = SYSUTCDATETIME()
                WHERE [SequenceID] = @SequenceID;
            END
        END

        -- Build Formatted String
        -- Dynamic year and month token replacement
        SET @EvaluatedPrefix = @PrefixFormat;
        SET @EvaluatedPrefix = REPLACE(@EvaluatedPrefix, '{YYYY}', CAST(@CurYear AS VARCHAR(4)));
        SET @EvaluatedPrefix = REPLACE(@EvaluatedPrefix, '{YYYYMM}', CONCAT(CAST(@CurYear AS VARCHAR(4)), RIGHT('00' + CAST(@CurMonth AS VARCHAR(2)), 2)));
        SET @EvaluatedPrefix = REPLACE(@EvaluatedPrefix, '{YY}', RIGHT(CAST(@CurYear AS VARCHAR(4)), 2));

        -- Pad number
        SET @PaddedNumber = RIGHT(REPLICATE('0', @NumberPadding) + CAST(@NextNumber AS VARCHAR(20)), @NumberPadding);

        -- Assemble final code
        SET @GeneratedNumber = CONCAT(@EvaluatedPrefix, @PaddedNumber);

        COMMIT TRANSACTION;

        SELECT
            @SequenceCode     AS [SequenceCode],
            @GeneratedNumber  AS [GeneratedNumber],
            @NextNumber       AS [NextValue],
            @PreviewOnly      AS [IsPreview];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure [dbo].[GetNextNumberSequence]';
GO

-- ============================================================================
-- 18. [dbo].[GetSystemSettingsAuditHistory]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetSystemSettingsAuditHistory]
(
    @SettingSection VARCHAR(50) = NULL,
    @SearchTerm     NVARCHAR(100) = NULL,
    @FromDate       DATETIME2(7) = NULL,
    @ToDate         DATETIME2(7) = NULL,
    @PageNumber     INT = 1,
    @PageSize       INT = 20
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 OR @PageSize > 500 SET @PageSize = 20;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    DECLARE @SearchPattern NVARCHAR(105) = CASE WHEN @SearchTerm IS NOT NULL THEN '%' + @SearchTerm + '%' ELSE NULL END;

    DECLARE @TotalCount INT = 0;

    SELECT @TotalCount = COUNT(*)
    FROM [dbo].[GP_SystemSettingAuditHistory] a
    WHERE (@SettingSection IS NULL OR a.[SettingSection] = @SettingSection)
      AND (@SearchPattern IS NULL OR a.[NewValues] LIKE @SearchPattern OR a.[ChangedBy] LIKE @SearchPattern OR a.[ChangedColumns] LIKE @SearchPattern)
      AND (@FromDate IS NULL OR a.[ChangedDate] >= @FromDate)
      AND (@ToDate IS NULL OR a.[ChangedDate] <= @ToDate);

    SELECT
        a.[SettingAuditID],
        a.[SettingSection],
        a.[SettingRecordID],
        a.[ActionType],
        a.[NewValues],
        a.[ChangedColumns],
        a.[ChangedBy],
        a.[ChangedDate],
        a.[IPAddress],
        a.[UserAgent],
        @TotalCount AS [TotalCount]
    FROM [dbo].[GP_SystemSettingAuditHistory] a
    WHERE (@SettingSection IS NULL OR a.[SettingSection] = @SettingSection)
      AND (@SearchPattern IS NULL OR a.[NewValues] LIKE @SearchPattern OR a.[ChangedBy] LIKE @SearchPattern OR a.[ChangedColumns] LIKE @SearchPattern)
      AND (@FromDate IS NULL OR a.[ChangedDate] >= @FromDate)
      AND (@ToDate IS NULL OR a.[ChangedDate] <= @ToDate)
    ORDER BY a.[ChangedDate] DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END
GO
PRINT '  + Created procedure [dbo].[GetSystemSettingsAuditHistory]';
GO

-- ============================================================================
-- 19. [dbo].[GetSystemHealthSummary]
-- Non-destructive, fast diagnostic health probe
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetSystemHealthSummary]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CompanyConfigured BIT = 0;
    DECLARE @SecurityConfigured BIT = 0;
    DECLARE @GeneralConfigured BIT = 0;
    DECLARE @NotificationConfigured BIT = 0;
    DECLARE @DocumentConfigured BIT = 0;

    DECLARE @TotalIntegrations INT = 0;
    DECLARE @EnabledIntegrations INT = 0;
    DECLARE @BiometricEnabled BIT = 0;
    DECLARE @BiometricLastSync DATETIME2(7) = NULL;
    DECLARE @CbslEnabled BIT = 0;
    DECLARE @CbslLastSync DATETIME2(7) = NULL;
    DECLARE @EmailEnabled BIT = 0;
    DECLARE @ReportStorageEnabled BIT = 0;
    DECLARE @TotalSequences INT = 0;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_CompanySettings] WHERE [IsActive] = 1)
        SET @CompanyConfigured = 1;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_SecuritySettings] WHERE [IsActive] = 1)
        SET @SecurityConfigured = 1;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_GeneralSystemSettings] WHERE [IsActive] = 1)
        SET @GeneralConfigured = 1;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_NotificationSettings] WHERE [IsActive] = 1)
        SET @NotificationConfigured = 1;

    IF EXISTS (SELECT 1 FROM [dbo].[GP_DocumentPolicySettings] WHERE [IsActive] = 1)
        SET @DocumentConfigured = 1;

    SELECT
        @TotalIntegrations = COUNT(*),
        @EnabledIntegrations = ISNULL(SUM(CASE WHEN [IsEnabled] = 1 THEN 1 ELSE 0 END), 0)
    FROM [dbo].[GP_IntegrationSettings]
    WHERE [IsActive] = 1;

    SELECT TOP 1
        @BiometricEnabled = [IsEnabled],
        @BiometricLastSync = [LastSuccessfulSyncDate]
    FROM [dbo].[GP_IntegrationSettings]
    WHERE [IntegrationCode] = 'BIOMETRIC_ATTENDANCE';

    SELECT TOP 1
        @CbslEnabled = [IsEnabled],
        @CbslLastSync = [LastSuccessfulSyncDate]
    FROM [dbo].[GP_IntegrationSettings]
    WHERE [IntegrationCode] = 'CBSL_HOLIDAYS';

    SELECT TOP 1
        @EmailEnabled = [IsEnabled]
    FROM [dbo].[GP_IntegrationSettings]
    WHERE [IntegrationCode] = 'EMAIL_SERVICE';

    SELECT TOP 1
        @ReportStorageEnabled = [IsEnabled]
    FROM [dbo].[GP_IntegrationSettings]
    WHERE [IntegrationCode] = 'REPORT_STORAGE';

    SELECT @TotalSequences = COUNT(*)
    FROM [dbo].[GP_NumberSequences]
    WHERE [IsActive] = 1;

    SELECT
        CAST(1 AS BIT)                AS [DatabaseConnected],
        'HEALTHY'                     AS [ApiStatus],
        @CompanyConfigured            AS [CompanyProfileConfigured],
        @SecurityConfigured           AS [ActiveSecurityPolicyFound],
        @GeneralConfigured            AS [ActiveGeneralSettingsFound],
        @NotificationConfigured       AS [ActiveNotificationSettingsFound],
        @DocumentConfigured           AS [ActiveDocumentPolicyFound],
        @TotalIntegrations            AS [TotalIntegrationsCount],
        @EnabledIntegrations          AS [EnabledIntegrationsCount],
        @BiometricEnabled             AS [BiometricIntegrationEnabled],
        @BiometricLastSync            AS [BiometricLastSyncDate],
        @CbslEnabled                  AS [CbslIntegrationEnabled],
        @CbslLastSync                 AS [CbslLastSyncDate],
        @EmailEnabled                 AS [EmailIntegrationEnabled],
        @ReportStorageEnabled         AS [ReportStorageEnabled],
        @TotalSequences               AS [TotalNumberSequences];
END
GO
PRINT '  + Created procedure [dbo].[GetSystemHealthSummary]';
GO

PRINT '==================================================================';
PRINT 'System Settings Stored Procedures Deployment Completed';
PRINT '==================================================================';
GO

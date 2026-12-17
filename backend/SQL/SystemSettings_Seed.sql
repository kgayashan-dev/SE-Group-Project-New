-- ============================================================================
-- GroupProject Database - Operations System Settings Module
-- Script: backend/SQL/SystemSettings_Seed.sql
-- Description: Idempotent Seed Data for Default System Configuration
-- Architecture: Safe baseline defaults; zero destructive actions
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting System Settings Seed Data Deployment';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. Seed Company Settings (If no active record exists)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_CompanySettings] WHERE [IsActive] = 1)
BEGIN
    -- Check if GP_CompanyProfile already exists with an active record
    IF EXISTS (SELECT 1 FROM [dbo].[GP_CompanyProfile] WHERE [IsActive] = 1)
    BEGIN
        INSERT INTO [dbo].[GP_CompanySettings] (
            [CompanyCode], [CompanyName], [RegistrationNumber], [TaxIdentificationNumber],
            [AddressLine1], [AddressLine2], [City], [District], [Country], [PostalCode],
            [Phone], [Email], [Website], [LogoPath], [ReportFooterText], [PayslipFooterText],
            [CurrencyCode], [CurrencySymbol], [IsActive], [CreatedBy], [UpdatedBy]
        )
        SELECT TOP 1
            [CompanyCode], [CompanyName], [RegistrationNumber],
            ISNULL([TaxIdentificationNumber], [TaxRegistrationNumber]),
            [AddressLine1], [AddressLine2], [City], [District], [Country], [PostalCode],
            [Phone], [Email], [Website], [LogoPath],
            ISNULL([ReportFooterText], N'Confidential — For Internal Organizational Use Only'),
            ISNULL([PayslipFooterText], N'This is a computer-generated payslip and does not require an ink signature.'),
            [CurrencyCode], [CurrencySymbol], 1, 'System_Seed', 'System_Seed'
        FROM [dbo].[GP_CompanyProfile]
        WHERE [IsActive] = 1;

        PRINT '  + Seeded [dbo].[GP_CompanySettings] from existing active [dbo].[GP_CompanyProfile].';
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[GP_CompanySettings] (
            [CompanyCode], [CompanyName], [RegistrationNumber], [TaxIdentificationNumber],
            [AddressLine1], [AddressLine2], [City], [District], [Country], [PostalCode],
            [Phone], [Email], [Website], [LogoPath], [ReportFooterText], [PayslipFooterText],
            [CurrencyCode], [CurrencySymbol], [IsActive], [CreatedBy], [UpdatedBy]
        )
        VALUES (
            'SE_CORP', 'SE Enterprise Solutions (Pvt) Ltd', 'PV-00234567', 'TIN-9876543210',
            'Level 12, West Tower, World Trade Center', 'Echelon Square', 'Colombo', 'Colombo', 'Sri Lanka', '00100',
            '+94 11 234 5678', 'operations@seproject.local', 'https://www.seproject.local', '/assets/logo.png',
            N'Confidential — For Internal Organizational Use Only',
            N'This is a computer-generated payslip and does not require an ink signature.',
            'LKR', N'Rs.', 1, 'System_Seed', 'System_Seed'
        );

        PRINT '  + Seeded default corporate profile in [dbo].[GP_CompanySettings].';
    END
END
GO

-- ============================================================================
-- 2. Seed General System Settings (If no active record exists)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_GeneralSystemSettings] WHERE [IsActive] = 1)
BEGIN
    INSERT INTO [dbo].[GP_GeneralSystemSettings] (
        [TimeZone], [CurrencyCode], [CurrencySymbol], [LocaleCode],
        [DateFormat], [TimeFormat], [FirstDayOfWeek], [FinancialYearStartMonth],
        [DefaultPageSize], [DefaultExportRowLimit], [IsActive], [CreatedBy], [UpdatedBy]
    )
    VALUES (
        'Asia/Colombo', 'LKR', N'Rs.', 'en-LK',
        'dd-MMM-yyyy', 'HH:mm', 'MONDAY', 1,
        25, 5000, 1, 'System_Seed', 'System_Seed'
    );
    PRINT '  + Seeded default configuration in [dbo].[GP_GeneralSystemSettings].';
END
GO

-- ============================================================================
-- 3. Seed Security Settings (If no active record exists)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_SecuritySettings] WHERE [IsActive] = 1)
BEGIN
    INSERT INTO [dbo].[GP_SecuritySettings] (
        [MaximumFailedLoginAttempts], [SessionTimeoutMinutes], [PasswordExpiryDays],
        [PasswordChangeReminderDays], [MinimumPasswordLength], [RequireUppercase],
        [RequireLowercase], [RequireNumber], [RequireSpecialCharacter],
        [PasswordHistoryCount], [TemporaryLockoutMinutes], [AllowPermanentLockout],
        [IsActive], [CreatedBy], [UpdatedBy]
    )
    VALUES (
        3, 30, 45, 7, 8, 1, 1, 1, 1, 5, 15, 0, 1, 'System_Seed', 'System_Seed'
    );
    PRINT '  + Seeded default policy in [dbo].[GP_SecuritySettings].';
END
GO

-- ============================================================================
-- 4. Seed Notification Settings (If no active record exists)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_NotificationSettings] WHERE [IsActive] = 1)
BEGIN
    INSERT INTO [dbo].[GP_NotificationSettings] (
        [EnableInAppNotifications], [EnableEmailNotifications],
        [LeaveApplicationNotification], [LeaveApprovalReminder],
        [AttendanceExceptionNotification], [PayrollCompletionNotification],
        [EmailSenderName], [EmailSenderAddress], [ReminderIntervalHours],
        [IsActive], [CreatedBy], [UpdatedBy]
    )
    VALUES (
        1, 0, 1, 1, 1, 1, 'SE HR System', 'noreply@seproject.local', 24, 1, 'System_Seed', 'System_Seed'
    );
    PRINT '  + Seeded default settings in [dbo].[GP_NotificationSettings].';
END
GO

-- ============================================================================
-- 5. Seed Integration Settings (Idempotent Merge by Code)
-- ============================================================================
MERGE [dbo].[GP_IntegrationSettings] AS target
USING (VALUES
    ('BIOMETRIC_ATTENDANCE', 'Biometric Attendance Integration',    'LOCAL_DB_TABLE',     1, 'dbo.GP_BiometricLogs',                     15,   'CONFIGURED'),
    ('CBSL_HOLIDAYS',        'Central Bank Sri Lanka Holiday Sync', 'HOLIDAY_CALENDAR',   1, 'https://www.cbsl.gov.lk/holidays',        1440, 'CONFIGURED'),
    ('EMAIL_SERVICE',        'Corporate Transactional Mail Service','NOTIFICATION_EMAIL', 0, 'smtp://smtp.internal.local:587',         60,   'CONFIGURED'),
    ('REPORT_STORAGE',       'Enterprise Secure Document Vault',    'DOCUMENT_ARCHIVE',   1, 'vault://storage/reports/archive',         360,  'CONFIGURED')
) AS source ([IntegrationCode], [IntegrationName], [IntegrationType], [IsEnabled], [EndpointUrl], [SynchronizationIntervalMinutes], [ConfigurationStatus])
ON target.[IntegrationCode] = source.[IntegrationCode]
WHEN MATCHED THEN
    UPDATE SET
        target.[IntegrationName]                = source.[IntegrationName],
        target.[IntegrationType]                = source.[IntegrationType],
        target.[EndpointUrl]                    = CASE
                                                    WHEN target.[IntegrationCode] = 'BIOMETRIC_ATTENDANCE'
                                                         AND (target.[EndpointUrl] IS NULL OR target.[EndpointUrl] = 'http://biometric-hub.local/api/v1/logs')
                                                    THEN source.[EndpointUrl]
                                                    ELSE target.[EndpointUrl]
                                                  END,
        target.[SynchronizationIntervalMinutes] = source.[SynchronizationIntervalMinutes]
WHEN NOT MATCHED THEN
    INSERT ([IntegrationCode], [IntegrationName], [IntegrationType], [IsEnabled], [EndpointUrl], [SynchronizationIntervalMinutes], [ConfigurationStatus], [IsActive], [CreatedBy], [UpdatedBy])
    VALUES (source.[IntegrationCode], source.[IntegrationName], source.[IntegrationType], source.[IsEnabled], source.[EndpointUrl], source.[SynchronizationIntervalMinutes], source.[ConfigurationStatus], 1, 'System_Seed', 'System_Seed');

PRINT '  + Synchronized core integrations in [dbo].[GP_IntegrationSettings].';
GO

-- ============================================================================
-- 6. Seed Document Policy Settings (If no active record exists)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_DocumentPolicySettings] WHERE [IsActive] = 1)
BEGIN
    INSERT INTO [dbo].[GP_DocumentPolicySettings] (
        [MaximumUploadSizeMB], [AllowedLeaveDocumentExtensions],
        [AllowedAttendanceDocumentExtensions], [DocumentRetentionDays],
        [ReportMaximumExportRows], [StorageProvider], [IsActive], [CreatedBy], [UpdatedBy]
    )
    VALUES (
        10, '.pdf,.png,.jpg,.jpeg', '.pdf,.png,.jpg,.jpeg,.csv,.xlsx',
        365, 25000, 'LOCAL_SECURE', 1, 'System_Seed', 'System_Seed'
    );
    PRINT '  + Seeded default document policies in [dbo].[GP_DocumentPolicySettings].';
END
GO

-- ============================================================================
-- 7. Seed Number Sequences (Idempotent Merge by Code)
-- ============================================================================
MERGE [dbo].[GP_NumberSequences] AS target
USING (VALUES
    ('EMPLOYEE_NUMBER',       'Employee Identification Sequence',     'EMP-{YYYY}-',   100,  4, 'YEARLY'),
    ('LEAVE_REQUEST',         'Leave Application Number',             'LR-{YYYY}-',    500,  6, 'YEARLY'),
    ('PAYROLL_RUN',           'Payroll Calculation Run Batch',        'PAY-{YYYYMM}-', 10,   4, 'MONTHLY'),
    ('PAYSLIP',               'Employee Payslip Reference',           'PSL-{YYYYMM}-', 1000, 6, 'MONTHLY'),
    ('ATTENDANCE_CORRECTION', 'Attendance Punch Correction Request',  'AC-{YYYY}-',    50,   6, 'YEARLY')
) AS source ([SequenceCode], [SequenceName], [PrefixFormat], [CurrentNumber], [NumberPadding], [ResetFrequency])
ON target.[SequenceCode] = source.[SequenceCode]
WHEN MATCHED THEN
    UPDATE SET
        target.[SequenceName]    = source.[SequenceName],
        target.[PrefixFormat]    = source.[PrefixFormat],
        target.[NumberPadding]   = source.[NumberPadding],
        target.[ResetFrequency]  = source.[ResetFrequency]
WHEN NOT MATCHED THEN
    INSERT ([SequenceCode], [SequenceName], [PrefixFormat], [CurrentNumber], [NumberPadding], [ResetFrequency], [IsActive], [CreatedBy], [UpdatedBy])
    VALUES (source.[SequenceCode], source.[SequenceName], source.[PrefixFormat], source.[CurrentNumber], source.[NumberPadding], source.[ResetFrequency], 1, 'System_Seed', 'System_Seed');

PRINT '  + Synchronized core number sequences in [dbo].[GP_NumberSequences].';
GO

PRINT '==================================================================';
PRINT 'System Settings Seed Data Deployment Completed Successfully';
PRINT '==================================================================';
GO

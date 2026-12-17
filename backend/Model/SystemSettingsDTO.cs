using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// Carries system settings overview data between application layers.
public class SystemSettingsOverviewDTO
{
    public bool IsCompanyConfigured { get; set; }
    public string? CompanyName { get; set; }
    public string? CompanyCode { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string TimeZone { get; set; } = "Asia/Colombo";
    public int PasswordExpiryDays { get; set; } = 45;
    public int MaximumFailedLoginAttempts { get; set; } = 3;
    public bool EnableInAppNotifications { get; set; } = true;
    public bool EnableEmailNotifications { get; set; } = false;
    public int ActiveIntegrationsCount { get; set; }
    public int TotalIntegrationsCount { get; set; }
    public int MaximumUploadSizeMB { get; set; } = 10;
    public int ActiveSequencesCount { get; set; }
    public DateTime? LastSettingsChangeDate { get; set; }
    public string? LastSettingsChangeBy { get; set; }
    public string? LastSettingsChangeSection { get; set; }
}

// Carries company settings data between application layers.
public class CompanySettingsDTO
{
    public int CompanySettingID { get; set; }
    public string CompanyCode { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? RegistrationNumber { get; set; }
    public string? TaxIdentificationNumber { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? LogoPath { get; set; }
    public string? ReportFooterText { get; set; }
    public string? PayslipFooterText { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string CurrencySymbol { get; set; } = "Rs.";
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save company settings request data between application layers.
public class SaveCompanySettingsRequest
{
    public int? CompanySettingID { get; set; }

    [Required]
    [StringLength(50, MinimumLength = 2)]
    public string CompanyCode { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 2)]
    public string CompanyName { get; set; } = string.Empty;

    [StringLength(100)]
    public string? RegistrationNumber { get; set; }

    [StringLength(100)]
    public string? TaxIdentificationNumber { get; set; }

    [StringLength(200)]
    public string? AddressLine1 { get; set; }

    [StringLength(200)]
    public string? AddressLine2 { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(100)]
    public string? District { get; set; }

    [StringLength(100)]
    public string? Country { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    [StringLength(50)]
    public string? Phone { get; set; }

    [EmailAddress]
    [StringLength(100)]
    public string? Email { get; set; }

    [StringLength(150)]
    public string? Website { get; set; }

    [StringLength(255)]
    public string? LogoPath { get; set; }

    [StringLength(500)]
    public string? ReportFooterText { get; set; }

    [StringLength(500)]
    public string? PayslipFooterText { get; set; }

    [StringLength(10)]
    public string CurrencyCode { get; set; } = "LKR";

    [StringLength(10)]
    public string CurrencySymbol { get; set; } = "Rs.";

    public bool IsActive { get; set; } = true;
}

// Carries general system settings data between application layers.
public class GeneralSystemSettingsDTO
{
    public int GeneralSettingID { get; set; }
    public string TimeZone { get; set; } = "Asia/Colombo";
    public string CurrencyCode { get; set; } = "LKR";
    public string CurrencySymbol { get; set; } = "Rs.";
    public string LocaleCode { get; set; } = "en-LK";
    public string DateFormat { get; set; } = "dd-MMM-yyyy";
    public string TimeFormat { get; set; } = "HH:mm";
    public string FirstDayOfWeek { get; set; } = "MONDAY";
    public byte FinancialYearStartMonth { get; set; } = 1;
    public int DefaultPageSize { get; set; } = 25;
    public int DefaultExportRowLimit { get; set; } = 5000;
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save general settings request data between application layers.
public class SaveGeneralSettingsRequest
{
    public int? GeneralSettingID { get; set; }

    [Required]
    [StringLength(100)]
    public string TimeZone { get; set; } = "Asia/Colombo";

    [Required]
    [StringLength(10)]
    public string CurrencyCode { get; set; } = "LKR";

    [Required]
    [StringLength(10)]
    public string CurrencySymbol { get; set; } = "Rs.";

    [Required]
    [StringLength(20)]
    public string LocaleCode { get; set; } = "en-LK";

    [Required]
    [StringLength(30)]
    public string DateFormat { get; set; } = "dd-MMM-yyyy";

    [Required]
    [StringLength(20)]
    public string TimeFormat { get; set; } = "HH:mm";

    [Required]
    public string FirstDayOfWeek { get; set; } = "MONDAY";

    [Range(1, 12)]
    public byte FinancialYearStartMonth { get; set; } = 1;

    [Range(5, 500)]
    public int DefaultPageSize { get; set; } = 25;

    [Range(100, 100000)]
    public int DefaultExportRowLimit { get; set; } = 5000;

    public bool IsActive { get; set; } = true;
}

// Carries security settings data between application layers.
public class SecuritySettingsDTO
{
    public int SecuritySettingID { get; set; }
    public int MaximumFailedLoginAttempts { get; set; } = 3;
    public int SessionTimeoutMinutes { get; set; } = 30;
    public int PasswordExpiryDays { get; set; } = 45;
    public int PasswordChangeReminderDays { get; set; } = 7;
    public int MinimumPasswordLength { get; set; } = 8;
    public bool RequireUppercase { get; set; } = true;
    public bool RequireLowercase { get; set; } = true;
    public bool RequireNumber { get; set; } = true;
    public bool RequireSpecialCharacter { get; set; } = true;
    public int PasswordHistoryCount { get; set; } = 5;
    public int TemporaryLockoutMinutes { get; set; } = 15;
    public bool AllowPermanentLockout { get; set; } = false;
    public bool RequireRecentAuthForSensitiveOps { get; set; } = true;
    public int RecentAuthWindowMinutes { get; set; } = 15;
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save security settings request data between application layers.
public class SaveSecuritySettingsRequest
{
    public int? SecuritySettingID { get; set; }

    [Range(1, 20)]
    public int MaximumFailedLoginAttempts { get; set; } = 3;

    [Range(5, 1440)]
    public int SessionTimeoutMinutes { get; set; } = 30;

    [Range(0, 365)]
    public int PasswordExpiryDays { get; set; } = 45;

    [Range(0, 365)]
    public int PasswordChangeReminderDays { get; set; } = 7;

    [Range(6, 64)]
    public int MinimumPasswordLength { get; set; } = 8;

    public bool RequireUppercase { get; set; } = true;
    public bool RequireLowercase { get; set; } = true;
    public bool RequireNumber { get; set; } = true;
    public bool RequireSpecialCharacter { get; set; } = true;

    [Range(0, 24)]
    public int PasswordHistoryCount { get; set; } = 5;

    [Range(1, 1440)]
    public int TemporaryLockoutMinutes { get; set; } = 15;

    public bool AllowPermanentLockout { get; set; } = false;
    public bool RequireRecentAuthForSensitiveOps { get; set; } = true;

    [Range(1, 1440)]
    public int RecentAuthWindowMinutes { get; set; } = 15;

    public bool IsActive { get; set; } = true;
}

// Carries notification settings data between application layers.
public class NotificationSettingsDTO
{
    public int NotificationSettingID { get; set; }
    public bool EnableInAppNotifications { get; set; } = true;
    public bool EnableEmailNotifications { get; set; } = false;
    public bool LeaveApplicationNotification { get; set; } = true;
    public bool LeaveApprovalReminder { get; set; } = true;
    public bool AttendanceExceptionNotification { get; set; } = true;
    public bool PayrollCompletionNotification { get; set; } = true;
    public string EmailSenderName { get; set; } = "SE HR System";
    public string EmailSenderAddress { get; set; } = "noreply@seproject.local";
    public int ReminderIntervalHours { get; set; } = 24;
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save notification settings request data between application layers.
public class SaveNotificationSettingsRequest
{
    public int? NotificationSettingID { get; set; }
    public bool EnableInAppNotifications { get; set; } = true;
    public bool EnableEmailNotifications { get; set; } = false;
    public bool LeaveApplicationNotification { get; set; } = true;
    public bool LeaveApprovalReminder { get; set; } = true;
    public bool AttendanceExceptionNotification { get; set; } = true;
    public bool PayrollCompletionNotification { get; set; } = true;

    [Required]
    [StringLength(100)]
    public string EmailSenderName { get; set; } = "SE HR System";

    [Required]
    [EmailAddress]
    [StringLength(200)]
    public string EmailSenderAddress { get; set; } = "noreply@seproject.local";

    [Range(1, 168)]
    public int ReminderIntervalHours { get; set; } = 24;

    public bool IsActive { get; set; } = true;
}

// Carries integration setting data between application layers.
public class IntegrationSettingDTO
{
    public int IntegrationSettingID { get; set; }
    public string IntegrationCode { get; set; } = string.Empty;
    public string IntegrationName { get; set; } = string.Empty;
    public string IntegrationType { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public string? EndpointUrl { get; set; }
    public int SynchronizationIntervalMinutes { get; set; }
    public DateTime? LastSuccessfulSyncDate { get; set; }
    public DateTime? LastFailedSyncDate { get; set; }
    public string? LastFailureSummary { get; set; }
    public string ConfigurationStatus { get; set; } = "CONFIGURED";
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save integration setting request data between application layers.
public class SaveIntegrationSettingRequest
{
    [Required]
    [StringLength(50)]
    public string IntegrationCode { get; set; } = string.Empty;

    [StringLength(100)]
    public string? IntegrationName { get; set; }

    public bool IsEnabled { get; set; }

    [StringLength(500)]
    public string? EndpointUrl { get; set; }

    [Range(1, 10080)]
    public int SynchronizationIntervalMinutes { get; set; } = 60;

    [StringLength(50)]
    public string? ConfigurationStatus { get; set; }
}

// Carries document policy settings data between application layers.
public class DocumentPolicySettingsDTO
{
    public int DocumentPolicyID { get; set; }
    public int MaximumUploadSizeMB { get; set; } = 10;
    public string AllowedLeaveDocumentExtensions { get; set; } = ".pdf,.png,.jpg,.jpeg";
    public string AllowedAttendanceDocumentExtensions { get; set; } = ".pdf,.png,.jpg,.jpeg,.csv,.xlsx";
    public int DocumentRetentionDays { get; set; } = 365;
    public int ReportMaximumExportRows { get; set; } = 25000;
    public string StorageProvider { get; set; } = "LOCAL_SECURE";
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save document policy request data between application layers.
public class SaveDocumentPolicyRequest
{
    public int? DocumentPolicyID { get; set; }

    [Range(1, 100)]
    public int MaximumUploadSizeMB { get; set; } = 10;

    [Required]
    [StringLength(200)]
    public string AllowedLeaveDocumentExtensions { get; set; } = ".pdf,.png,.jpg,.jpeg";

    [Required]
    [StringLength(200)]
    public string AllowedAttendanceDocumentExtensions { get; set; } = ".pdf,.png,.jpg,.jpeg,.csv,.xlsx";

    [Range(30, 3650)]
    public int DocumentRetentionDays { get; set; } = 365;

    [Range(100, 100000)]
    public int ReportMaximumExportRows { get; set; } = 25000;

    [StringLength(50)]
    public string StorageProvider { get; set; } = "LOCAL_SECURE";

    public bool IsActive { get; set; } = true;
}

// Carries number sequence data between application layers.
public class NumberSequenceDTO
{
    public int SequenceID { get; set; }
    public string SequenceCode { get; set; } = string.Empty;
    public string SequenceName { get; set; } = string.Empty;
    public string PrefixFormat { get; set; } = string.Empty;
    public long CurrentNumber { get; set; }
    public int NumberPadding { get; set; } = 4;
    public string ResetFrequency { get; set; } = "NEVER";
    public int? LastResetYear { get; set; }
    public int? LastResetMonth { get; set; }
    public string? NextNumberPreview { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries save number sequence request data between application layers.
public class SaveNumberSequenceRequest
{
    public int? SequenceID { get; set; }

    [Required]
    [StringLength(50, MinimumLength = 3)]
    public string SequenceCode { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 3)]
    public string SequenceName { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string PrefixFormat { get; set; } = string.Empty;

    public long CurrentNumber { get; set; } = 0;

    [Range(2, 10)]
    public int NumberPadding { get; set; } = 4;

    [Required]
    public string ResetFrequency { get; set; } = "NEVER";

    public bool IsActive { get; set; } = true;
}

// Carries number sequence preview data between application layers.
public class NumberSequencePreviewDTO
{
    public string SequenceCode { get; set; } = string.Empty;
    public string GeneratedNumber { get; set; } = string.Empty;
    public long NextValue { get; set; }
    public bool IsPreview { get; set; }
}

// Carries settings audit record data between application layers.
public class SettingsAuditRecordDTO
{
    public long SettingAuditID { get; set; }
    public string SettingSection { get; set; } = string.Empty;
    public int? SettingRecordID { get; set; }
    public string ActionType { get; set; } = string.Empty;
    public string? NewValues { get; set; }
    public string? ChangedColumns { get; set; }
    public string ChangedBy { get; set; } = string.Empty;
    public DateTime ChangedDate { get; set; }
    public string? IPAddress { get; set; }
    public string? UserAgent { get; set; }
}

// Carries settings audit history response data between application layers.
public class SettingsAuditHistoryResponse
{
    public int TotalCount { get; set; }
    public List<SettingsAuditRecordDTO> Items { get; set; } = new();
}

// Carries system health summary data between application layers.
public class SystemHealthSummaryDTO
{
    public bool DatabaseConnected { get; set; } = true;
    public string ApiStatus { get; set; } = "HEALTHY";
    public bool CompanyProfileConfigured { get; set; }
    public bool ActiveSecurityPolicyFound { get; set; }
    public bool ActiveGeneralSettingsFound { get; set; }
    public bool ActiveNotificationSettingsFound { get; set; }
    public bool ActiveDocumentPolicyFound { get; set; }
    public int TotalIntegrationsCount { get; set; }
    public int EnabledIntegrationsCount { get; set; }
    public bool BiometricIntegrationEnabled { get; set; }
    public DateTime? BiometricLastSyncDate { get; set; }
    public bool CbslIntegrationEnabled { get; set; }
    public DateTime? CbslLastSyncDate { get; set; }
    public bool EmailIntegrationEnabled { get; set; }
    public bool ReportStorageEnabled { get; set; }
    public int TotalNumberSequences { get; set; }
}

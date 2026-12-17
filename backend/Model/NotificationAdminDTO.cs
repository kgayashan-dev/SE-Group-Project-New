using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using backend.HelperClasses;

namespace backend.Model;

// Level 1: Global Notification Settings DTO
public class AdminNotificationSettingsDTO
{
    [JsonPropertyName("notificationSettingId")]
    public int NotificationSettingID { get; set; }

    [JsonPropertyName("enableNotificationSystem")]
    public bool EnableNotificationSystem { get; set; } = true;

    [JsonPropertyName("enableInAppNotifications")]
    public bool EnableInAppNotifications { get; set; } = true;

    [JsonPropertyName("enableRealTimeNotifications")]
    public bool EnableRealTimeNotifications { get; set; } = true;

    [JsonPropertyName("enableEmailNotifications")]
    public bool EnableEmailNotifications { get; set; } = false;

    [JsonPropertyName("enableRetry")]
    public bool EnableRetry { get; set; } = true;

    [JsonPropertyName("maxRetryAttempts")]
    [Range(1, 10, ErrorMessage = "MaxRetryAttempts must be between 1 and 10.")]
    public int MaxRetryAttempts { get; set; } = 3;

    [JsonPropertyName("retryDelaySeconds")]
    [Range(10, 3600, ErrorMessage = "RetryDelaySeconds must be between 10 and 3600.")]
    public int RetryDelaySeconds { get; set; } = 60;

    [JsonPropertyName("retentionDays")]
    [Range(7, 365, ErrorMessage = "RetentionDays must be between 7 and 365.")]
    public int RetentionDays { get; set; } = 90;

    [JsonPropertyName("enableQuietHours")]
    public bool EnableQuietHours { get; set; } = false;

    [JsonPropertyName("quietHoursStart")]
    public string QuietHoursStart { get; set; } = "22:00";

    [JsonPropertyName("quietHoursEnd")]
    public string QuietHoursEnd { get; set; } = "06:00";

    [JsonPropertyName("emailSenderName")]
    public string EmailSenderName { get; set; } = "SE HR System";

    [JsonPropertyName("emailSenderAddress")]
    public string EmailSenderAddress { get; set; } = "noreply@seproject.local";

    [JsonPropertyName("reminderIntervalHours")]
    public int ReminderIntervalHours { get; set; } = 24;

    [JsonPropertyName("emailAvailable")]
    public bool EmailAvailable { get; set; } = false;

    [JsonPropertyName("updatedDate")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? UpdatedDate { get; set; }

    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; set; }
}

// Request DTO to update Level 1 Settings
public class UpdateAdminNotificationSettingsRequestDTO
{
    [JsonPropertyName("enableNotificationSystem")]
    public bool EnableNotificationSystem { get; set; } = true;

    [JsonPropertyName("enableInAppNotifications")]
    public bool EnableInAppNotifications { get; set; } = true;

    [JsonPropertyName("enableRealTimeNotifications")]
    public bool EnableRealTimeNotifications { get; set; } = true;

    [JsonPropertyName("enableEmailNotifications")]
    public bool EnableEmailNotifications { get; set; } = false;

    [JsonPropertyName("enableRetry")]
    public bool EnableRetry { get; set; } = true;

    [JsonPropertyName("maxRetryAttempts")]
    [Range(1, 10, ErrorMessage = "MaxRetryAttempts must be between 1 and 10.")]
    public int MaxRetryAttempts { get; set; } = 3;

    [JsonPropertyName("retryDelaySeconds")]
    [Range(10, 3600, ErrorMessage = "RetryDelaySeconds must be between 10 and 3600.")]
    public int RetryDelaySeconds { get; set; } = 60;

    [JsonPropertyName("retentionDays")]
    [Range(7, 365, ErrorMessage = "RetentionDays must be between 7 and 365.")]
    public int RetentionDays { get; set; } = 90;

    [JsonPropertyName("enableQuietHours")]
    public bool EnableQuietHours { get; set; } = false;

    [JsonPropertyName("quietHoursStart")]
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "QuietHoursStart must be in HH:mm 24-hour format.")]
    public string QuietHoursStart { get; set; } = "22:00";

    [JsonPropertyName("quietHoursEnd")]
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "QuietHoursEnd must be in HH:mm 24-hour format.")]
    public string QuietHoursEnd { get; set; } = "06:00";

    [JsonPropertyName("emailSenderName")]
    public string EmailSenderName { get; set; } = "SE HR System";

    [JsonPropertyName("emailSenderAddress")]
    public string EmailSenderAddress { get; set; } = "noreply@seproject.local";

    [JsonPropertyName("reminderIntervalHours")]
    public int ReminderIntervalHours { get; set; } = 24;

    [JsonPropertyName("expectedUpdatedDate")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? ExpectedUpdatedDate { get; set; }
}

// Level 2: Notification Type with Channel Statuses
public class AdminNotificationTypeItemDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("notificationCode")]
    public string NotificationCode { get; set; } = string.Empty;

    [JsonPropertyName("notificationName")]
    public string NotificationName { get; set; } = string.Empty;

    [JsonPropertyName("module")]
    public string Module { get; set; } = string.Empty;

    [JsonPropertyName("defaultPriority")]
    public string DefaultPriority { get; set; } = "NORMAL";

    [JsonPropertyName("isMandatory")]
    public bool IsMandatory { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }

    [JsonPropertyName("inAppEnabled")]
    public bool InAppEnabled { get; set; }

    [JsonPropertyName("emailEnabled")]
    public bool EmailEnabled { get; set; }

    [JsonPropertyName("updatedDate")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? UpdatedDate { get; set; }

    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; set; }
}

public class NotificationRetentionResultDTO
{
    [JsonPropertyName("retentionDaysApplied")]
    public int RetentionDaysApplied { get; set; } = 90;

    [JsonPropertyName("cutoffDateUtc")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? CutoffDateUtc { get; set; }

    [JsonPropertyName("deletedNotificationsCount")]
    public int DeletedNotificationsCount { get; set; }

    [JsonPropertyName("deletedOutboxCount")]
    public int DeletedOutboxCount { get; set; }

    [JsonPropertyName("deletedDeliveryLogsCount")]
    public int DeletedDeliveryLogsCount { get; set; }

    [JsonPropertyName("totalPurgedRecords")]
    public int TotalPurgedRecords { get; set; }
}

public class RunNotificationRetentionRequestDTO
{
    [JsonPropertyName("retentionDays")]
    [Range(7, 365, ErrorMessage = "RetentionDays must be between 7 and 365 days.")]
    public int? RetentionDays { get; set; }
}

// Request to toggle notification type active status
public class UpdateNotificationTypeStatusRequestDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }
}

// Request to update notification type default priority
public class UpdateNotificationTypePriorityRequestDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("defaultPriority")]
    public string DefaultPriority { get; set; } = "NORMAL";
}

// Request to update notification type channels
public class UpdateNotificationTypeChannelsRequestDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("inAppEnabled")]
    public bool InAppEnabled { get; set; }

    [JsonPropertyName("emailEnabled")]
    public bool EmailEnabled { get; set; }
}

// Level 2: Template Details DTO
public class NotificationTemplateDetailsDTO
{
    [JsonPropertyName("templateId")]
    public int TemplateID { get; set; }

    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("notificationCode")]
    public string NotificationCode { get; set; } = string.Empty;

    [JsonPropertyName("notificationName")]
    public string NotificationName { get; set; } = string.Empty;

    [JsonPropertyName("module")]
    public string Module { get; set; } = string.Empty;

    [JsonPropertyName("isMandatory")]
    public bool IsMandatory { get; set; }

    [JsonPropertyName("channel")]
    public string Channel { get; set; } = "IN_APP";

    [JsonPropertyName("titleTemplate")]
    public string TitleTemplate { get; set; } = string.Empty;

    [JsonPropertyName("messageTemplate")]
    public string MessageTemplate { get; set; } = string.Empty;

    [JsonPropertyName("actionUrlTemplate")]
    public string? ActionURLTemplate { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }

    [JsonPropertyName("availablePlaceholders")]
    public List<string> AvailablePlaceholders { get; set; } = new();

    [JsonPropertyName("updatedDate")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? UpdatedDate { get; set; }

    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; set; }
}

// Request to update Template
public class UpdateNotificationTemplateRequestDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("channel")]
    public string Channel { get; set; } = "IN_APP";

    [JsonPropertyName("titleTemplate")]
    [Required(ErrorMessage = "TitleTemplate is required.")]
    public string TitleTemplate { get; set; } = string.Empty;

    [JsonPropertyName("messageTemplate")]
    [Required(ErrorMessage = "MessageTemplate is required.")]
    public string MessageTemplate { get; set; } = string.Empty;

    [JsonPropertyName("actionUrlTemplate")]
    public string? ActionURLTemplate { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;
}

// Request to preview template
public class PreviewNotificationTemplateRequestDTO
{
    [JsonPropertyName("titleTemplate")]
    public string TitleTemplate { get; set; } = string.Empty;

    [JsonPropertyName("messageTemplate")]
    public string MessageTemplate { get; set; } = string.Empty;

    [JsonPropertyName("actionUrlTemplate")]
    public string? ActionURLTemplate { get; set; }

    [JsonPropertyName("samplePayload")]
    public Dictionary<string, object?>? SamplePayload { get; set; }
}

// Response for preview template
public class PreviewNotificationTemplateResponseDTO
{
    [JsonPropertyName("renderedTitle")]
    public string RenderedTitle { get; set; } = string.Empty;

    [JsonPropertyName("renderedMessage")]
    public string RenderedMessage { get; set; } = string.Empty;

    [JsonPropertyName("renderedActionUrl")]
    public string? RenderedActionURL { get; set; }

    [JsonPropertyName("unresolvedPlaceholders")]
    public List<string> UnresolvedPlaceholders { get; set; } = new();
}

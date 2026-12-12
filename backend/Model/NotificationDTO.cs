using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using backend.HelperClasses;

namespace backend.Model;

// Carries notification item data between application layers.
public class NotificationItemDTO
{
    [JsonPropertyName("notificationId")]
    public long NotificationID { get; set; }

    [JsonPropertyName("userId")]
    public string UserId { get; set; } = string.Empty;

    [JsonPropertyName("notificationTypeId")]
    public int? NotificationTypeID { get; set; }

    [JsonPropertyName("notificationType")]
    public string NotificationType { get; set; } = "General";

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("module")]
    public string Module { get; set; } = "General";

    [JsonPropertyName("referenceType")]
    public string? ReferenceType { get; set; }

    [JsonPropertyName("referenceId")]
    public string? ReferenceID { get; set; }

    [JsonPropertyName("actionUrl")]
    public string? NavigationURL { get; set; }

    [JsonIgnore]
    public string? ActionUrl
    {
        get => NavigationURL;
        set => NavigationURL = value;
    }

    [JsonPropertyName("priority")]
    public string Priority { get; set; } = "NORMAL";

    [JsonPropertyName("isRead")]
    public bool IsRead { get; set; }

    [JsonPropertyName("readDate")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? ReadDate { get; set; }

    [JsonPropertyName("readAtUtc")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? ReadAtUtc => ReadDate;

    [JsonPropertyName("isDismissed")]
    public bool IsDismissed { get; set; }

    [JsonPropertyName("dismissedDate")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? DismissedDate { get; set; }

    [JsonPropertyName("isMandatory")]
    public bool IsMandatory { get; set; }

    [JsonPropertyName("createdDate")]
    [JsonConverter(typeof(IsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset CreatedDate { get; set; }

    [JsonPropertyName("createdAtUtc")]
    [JsonConverter(typeof(IsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset CreatedAtUtc => CreatedDate;

    [JsonPropertyName("eventOccurredAtUtc")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? EventOccurredAtUtc { get; set; }

    [JsonPropertyName("deliveredAtUtc")]
    [JsonConverter(typeof(NullableIsoUtcDateTimeOffsetConverter))]
    public DateTimeOffset? DeliveredAtUtc { get; set; }
}

// Carries notification paged result data between application layers.
public class NotificationPagedResultDTO
{
    [JsonPropertyName("items")]
    public List<NotificationItemDTO> Items { get; set; } = new();

    [JsonPropertyName("totalCount")]
    public int TotalRecords { get; set; }

    [JsonIgnore]
    public int TotalCount
    {
        get => TotalRecords;
        set => TotalRecords = value;
    }

    [JsonPropertyName("unreadCount")]
    public int UnreadCount { get; set; }

    [JsonPropertyName("pageNumber")]
    public int PageIndex { get; set; } = 1;

    [JsonIgnore]
    public int PageNumber
    {
        get => PageIndex;
        set => PageIndex = value;
    }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; } = 20;

    [JsonPropertyName("totalPages")]
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalRecords / PageSize) : 0;
}

// Carries notification filter data between application layers.
public class NotificationFilterDTO
{
    public string Status { get; set; } = "ALL"; // ALL, UNREAD, READ
    public string? Module { get; set; }
    public string? Priority { get; set; }
    public string? Search { get; set; }
    public string? SearchTerm
    {
        get => Search;
        set => Search = value;
    }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int PageIndex { get; set; } = 1;
    public int PageNumber
    {
        get => PageIndex;
        set => PageIndex = value;
    }
    public int PageSize { get; set; } = 20;
}

// Carries notification outbox event data between application layers.
public class NotificationOutboxEventDTO
{
    public string EventCode { get; set; } = string.Empty;
    public string Module { get; set; } = "General";
    public string? RelatedRecordID { get; set; }
    public Dictionary<string, object?> Payload { get; set; } = new();
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? CorrelationID { get; set; }
}

// Carries notification preference item data between application layers.
public class NotificationPreferenceItemDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("notificationTypeCode")]
    public string NotificationCode { get; set; } = string.Empty;

    [JsonPropertyName("notificationTypeName")]
    public string NotificationName { get; set; } = string.Empty;

    [JsonPropertyName("module")]
    public string Module { get; set; } = string.Empty;

    [JsonPropertyName("defaultPriority")]
    public string DefaultPriority { get; set; } = "NORMAL";

    [JsonPropertyName("isMandatory")]
    public bool IsMandatory { get; set; }

    [JsonPropertyName("inAppEnabled")]
    public bool InAppEnabled { get; set; } = true;

    [JsonPropertyName("emailEnabled")]
    public bool EmailEnabled { get; set; } = true;

    [JsonPropertyName("realTimeEnabled")]
    public bool RealTimeEnabled { get; set; } = true;
}

// Carries update preference request data between application layers.
public class UpdatePreferenceRequestDTO
{
    [JsonPropertyName("notificationTypeId")]
    public int NotificationTypeID { get; set; }

    [JsonPropertyName("channel")]
    public string Channel { get; set; } = "IN_APP"; // IN_APP, EMAIL, REAL_TIME

    [JsonPropertyName("isEnabled")]
    public bool IsEnabled { get; set; }

    [JsonPropertyName("enabled")]
    public bool Enabled
    {
        get => IsEnabled;
        set => IsEnabled = value;
    }
}

// Carries notification count data between application layers.
public class NotificationCountDTO
{
    [JsonPropertyName("unreadCount")]
    public int UnreadCount { get; set; }

    [JsonPropertyName("totalCount")]
    public int TotalCount { get; set; }
}

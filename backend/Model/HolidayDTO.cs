using System;
using System.Text.Json.Serialization;

namespace backend.Model;

// Carries insert or update holiday request data between application layers.
public class InsertOrUpdateHolidayRequest
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "I"; // 'I' = Insert, 'U' = Update

    [JsonPropertyName("holidayId")]
    public int? HolidayId { get; set; }

    [JsonPropertyName("holidayCode")]
    public string? HolidayCode { get; set; }

    [JsonPropertyName("holidayName")]
    public string HolidayName { get; set; } = string.Empty;

    [JsonPropertyName("holidayDate")]
    public string HolidayDate { get; set; } = string.Empty; // YYYY-MM-DD

    [JsonPropertyName("holidayType")]
    public string HolidayType { get; set; } = "PUBLIC"; // PUBLIC, COMPANY, MERCANTILE, OPTIONAL

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("isHalfDay")]
    public bool IsHalfDay { get; set; } = false;

    [JsonPropertyName("halfDayPeriod")]
    public string? HalfDayPeriod { get; set; } // FIRST_HALF, SECOND_HALF

    [JsonPropertyName("isRecurring")]
    public bool IsRecurring { get; set; } = false;

    [JsonPropertyName("applicableYear")]
    public int? ApplicableYear { get; set; }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; } = true;

    [JsonPropertyName("isBankHoliday")]
    public bool? IsBankHoliday { get; set; }

    [JsonPropertyName("isPublicHoliday")]
    public bool? IsPublicHoliday { get; set; }

    [JsonPropertyName("isMercantileHoliday")]
    public bool? IsMercantileHoliday { get; set; }
}

// Carries holiday list request data between application layers.
public class HolidayListRequest
{
    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }

    [JsonPropertyName("applicableYear")]
    public int? ApplicableYear { get; set; }

    [JsonPropertyName("holidayType")]
    public string? HolidayType { get; set; }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; }

    [JsonPropertyName("dateFrom")]
    public string? DateFrom { get; set; }

    [JsonPropertyName("dateTo")]
    public string? DateTo { get; set; }
}

// Carries update holiday status request data between application layers.
public class UpdateHolidayStatusRequest
{
    [JsonPropertyName("holidayId")]
    public int HolidayId { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }
}

// Carries delete holiday request data between application layers.
public class DeleteHolidayRequest
{
    [JsonPropertyName("holidayId")]
    public int HolidayId { get; set; }
}

// Carries holiday response data between application layers.
public class HolidayResponse
{
    [JsonPropertyName("holidayId")]
    public int HolidayId { get; set; }

    [JsonPropertyName("holidayCode")]
    public string? HolidayCode { get; set; }

    [JsonPropertyName("holidayName")]
    public string HolidayName { get; set; } = string.Empty;

    [JsonPropertyName("holidayDate")]
    public string HolidayDate { get; set; } = string.Empty;

    [JsonPropertyName("holidayType")]
    public string HolidayType { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("isHalfDay")]
    public bool IsHalfDay { get; set; }

    [JsonPropertyName("halfDayPeriod")]
    public string? HalfDayPeriod { get; set; }

    [JsonPropertyName("isRecurring")]
    public bool IsRecurring { get; set; }

    [JsonPropertyName("applicableYear")]
    public int? ApplicableYear { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }

    [JsonPropertyName("createdDate")]
    public DateTime? CreatedDate { get; set; }

    [JsonPropertyName("createdBy")]
    public string? CreatedBy { get; set; }

    [JsonPropertyName("updatedDate")]
    public DateTime? UpdatedDate { get; set; }

    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; set; }

    [JsonPropertyName("isBankHoliday")]
    public bool IsBankHoliday { get; set; }

    [JsonPropertyName("isPublicHoliday")]
    public bool IsPublicHoliday { get; set; }

    [JsonPropertyName("isMercantileHoliday")]
    public bool IsMercantileHoliday { get; set; }

    [JsonPropertyName("sourceType")]
    public string SourceType { get; set; } = "MANUAL";

    [JsonPropertyName("sourceUrl")]
    public string? SourceUrl { get; set; }

    [JsonPropertyName("externalKey")]
    public string? ExternalKey { get; set; }

    [JsonPropertyName("sourceYear")]
    public int? SourceYear { get; set; }

    [JsonPropertyName("lastImportedDate")]
    public DateTime? LastImportedDate { get; set; }

    [JsonPropertyName("importBatchId")]
    public long? ImportBatchId { get; set; }

    [JsonPropertyName("isManuallyModified")]
    public bool IsManuallyModified { get; set; }
}

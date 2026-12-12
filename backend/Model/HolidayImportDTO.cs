using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace backend.Model;

// Defines the cbsl parsed holiday item behavior and data used by this feature.
public class CbslParsedHolidayItem
{
    [JsonPropertyName("rawDate")]
    public string RawDate { get; set; } = string.Empty;

    [JsonPropertyName("normalizedDate")]
    public string? NormalizedDate { get; set; }

    [JsonPropertyName("rawHolidayName")]
    public string RawHolidayName { get; set; } = string.Empty;

    [JsonPropertyName("normalizedHolidayName")]
    public string NormalizedHolidayName { get; set; } = string.Empty;

    [JsonPropertyName("rawClassification")]
    public string? RawClassification { get; set; }

    [JsonPropertyName("isBankHoliday")]
    public bool IsBankHoliday { get; set; }

    [JsonPropertyName("isPublicHoliday")]
    public bool IsPublicHoliday { get; set; }

    [JsonPropertyName("isMercantileHoliday")]
    public bool IsMercantileHoliday { get; set; }

    [JsonPropertyName("dayOfWeekName")]
    public string DayOfWeekName { get; set; } = string.Empty;

    [JsonPropertyName("isWeekend")]
    public bool IsWeekend { get; set; }

    [JsonPropertyName("externalKey")]
    public string ExternalKey { get; set; } = string.Empty;
}

// Carries online holiday item data between application layers.
public class OnlineHolidayItemDTO
{
    [JsonPropertyName("holidayDate")]
    public string HolidayDate { get; set; } = string.Empty;

    [JsonPropertyName("dayName")]
    public string DayName { get; set; } = string.Empty;

    [JsonPropertyName("holidayName")]
    public string HolidayName { get; set; } = string.Empty;

    [JsonPropertyName("isBankHoliday")]
    public bool IsBankHoliday { get; set; }

    [JsonPropertyName("isPublicHoliday")]
    public bool IsPublicHoliday { get; set; }

    [JsonPropertyName("isMercantileHoliday")]
    public bool IsMercantileHoliday { get; set; }

    [JsonPropertyName("sourceType")]
    public string SourceType { get; set; } = "CBSL";

    [JsonPropertyName("externalKey")]
    public string ExternalKey { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = "NEW"; // NEW, EXACT_MATCH, UPDATE_AVAILABLE, MANUAL_CONFLICT, DATE_CONFLICT, MERGE_REQUIRED, WEEKEND_INFORMATIONAL, INVALID

    [JsonPropertyName("statusReason")]
    public string? StatusReason { get; set; }

    [JsonPropertyName("canImport")]
    public bool CanImport { get; set; } = true;

    [JsonPropertyName("isWeekend")]
    public bool IsWeekend { get; set; }

    [JsonPropertyName("matchedHolidayId")]
    public int? MatchedHolidayId { get; set; }

    [JsonPropertyName("existingHolidayName")]
    public string? ExistingHolidayName { get; set; }

    [JsonPropertyName("existingHolidayType")]
    public string? ExistingHolidayType { get; set; }

    [JsonPropertyName("existingIsManuallyModified")]
    public bool? ExistingIsManuallyModified { get; set; }
}

// Carries get online holidays request data between application layers.
public class GetOnlineHolidaysRequest
{
    [JsonPropertyName("year")]
    public int Year { get; set; }

    [JsonPropertyName("holidayType")]
    public string HolidayType { get; set; } = "ALL"; // ALL, BANK, PUBLIC, MERCANTILE

    [JsonPropertyName("preferredSource")]
    public string? PreferredSource { get; set; } = "INDUWARA"; // INDUWARA (preferred, fast API) or CBSL
}

// Carries get online holidays response data between application layers.
public class GetOnlineHolidaysResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("year")]
    public int Year { get; set; }

    [JsonPropertyName("holidayType")]
    public string HolidayType { get; set; } = "ALL";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "CBSL";

    [JsonPropertyName("sourceName")]
    public string SourceName { get; set; } = "Central Bank of Sri Lanka";

    [JsonPropertyName("sourceUrl")]
    public string SourceUrl { get; set; } = string.Empty;

    [JsonPropertyName("lastVerified")]
    public string? LastVerified { get; set; }

    [JsonPropertyName("isFallback")]
    public bool IsFallback { get; set; }

    [JsonPropertyName("officialSourceUnavailable")]
    public bool OfficialSourceUnavailable { get; set; }

    [JsonPropertyName("totalInSource")]
    public int TotalInSource { get; set; }

    [JsonPropertyName("holidays")]
    public List<OnlineHolidayItemDTO> Holidays { get; set; } = new();

    [JsonPropertyName("attempts")]
    public List<backend.Services.HolidaySourceAttempt> Attempts { get; set; } = new();

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}

// Carries holiday import preview item data between application layers.
public class HolidayImportPreviewItemDTO
{
    [JsonPropertyName("itemId")]
    public long ItemId { get; set; }

    [JsonPropertyName("batchId")]
    public long BatchId { get; set; }

    [JsonPropertyName("rawDate")]
    public string? RawDate { get; set; }

    [JsonPropertyName("normalizedDate")]
    public string? NormalizedDate { get; set; }

    [JsonPropertyName("rawHolidayName")]
    public string RawHolidayName { get; set; } = string.Empty;

    [JsonPropertyName("normalizedHolidayName")]
    public string NormalizedHolidayName { get; set; } = string.Empty;

    [JsonPropertyName("rawClassification")]
    public string? RawClassification { get; set; }

    [JsonPropertyName("isBankHoliday")]
    public bool IsBankHoliday { get; set; }

    [JsonPropertyName("isPublicHoliday")]
    public bool IsPublicHoliday { get; set; }

    [JsonPropertyName("isMercantileHoliday")]
    public bool IsMercantileHoliday { get; set; }

    [JsonPropertyName("dayOfWeekName")]
    public string? DayOfWeekName { get; set; }

    [JsonPropertyName("isWeekend")]
    public bool IsWeekend { get; set; }

    [JsonPropertyName("externalKey")]
    public string? ExternalKey { get; set; }

    [JsonPropertyName("itemStatus")]
    public string ItemStatus { get; set; } = "NEW"; // NEW, EXACT_MATCH, UPDATE_AVAILABLE, MERGE_REQUIRED, MANUAL_CONFLICT, DATE_CONFLICT, WEEKEND_INFORMATIONAL, INVALID

    [JsonPropertyName("statusReason")]
    public string? StatusReason { get; set; }

    [JsonPropertyName("matchedHolidayId")]
    public int? MatchedHolidayId { get; set; }

    [JsonPropertyName("selectedAction")]
    public string SelectedAction { get; set; } = "IMPORT"; // IMPORT, OVERWRITE, MERGE, SKIP

    [JsonPropertyName("isSelected")]
    public bool IsSelected { get; set; } = true;

    [JsonPropertyName("executionResult")]
    public string? ExecutionResult { get; set; }

    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }

    [JsonPropertyName("createdDate")]
    public DateTime CreatedDate { get; set; }

    [JsonPropertyName("existingHolidayName")]
    public string? ExistingHolidayName { get; set; }

    [JsonPropertyName("existingHolidayType")]
    public string? ExistingHolidayType { get; set; }

    [JsonPropertyName("existingIsBankHoliday")]
    public bool? ExistingIsBankHoliday { get; set; }

    [JsonPropertyName("existingIsPublicHoliday")]
    public bool? ExistingIsPublicHoliday { get; set; }

    [JsonPropertyName("existingIsMercantileHoliday")]
    public bool? ExistingIsMercantileHoliday { get; set; }

    [JsonPropertyName("existingSourceType")]
    public string? ExistingSourceType { get; set; }

    [JsonPropertyName("existingIsManuallyModified")]
    public bool? ExistingIsManuallyModified { get; set; }
}

// Carries holiday import batch summary data between application layers.
public class HolidayImportBatchSummaryDTO
{
    [JsonPropertyName("batchId")]
    public long BatchId { get; set; }

    [JsonPropertyName("batchCode")]
    public string BatchCode { get; set; } = string.Empty;

    [JsonPropertyName("sourceMode")]
    public string SourceMode { get; set; } = "CBSL_WEB"; // CBSL_WEB, INDUWARA, CSV, JSON

    [JsonPropertyName("sourceUrl")]
    public string? SourceUrl { get; set; }

    [JsonPropertyName("sourceFileName")]
    public string? SourceFileName { get; set; }

    [JsonPropertyName("sourceYear")]
    public int SourceYear { get; set; }

    [JsonPropertyName("sourceHash")]
    public string? SourceHash { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "PREVIEWED";

    [JsonPropertyName("totalCount")]
    public int TotalCount { get; set; }

    [JsonPropertyName("newCount")]
    public int NewCount { get; set; }

    [JsonPropertyName("exactMatchCount")]
    public int ExactMatchCount { get; set; }

    [JsonPropertyName("updateCount")]
    public int UpdateCount { get; set; }

    [JsonPropertyName("conflictCount")]
    public int ConflictCount { get; set; }

    [JsonPropertyName("mergedCount")]
    public int MergedCount { get; set; }

    [JsonPropertyName("weekendCount")]
    public int WeekendCount { get; set; }

    [JsonPropertyName("invalidCount")]
    public int InvalidCount { get; set; }

    [JsonPropertyName("insertedCount")]
    public int InsertedCount { get; set; }

    [JsonPropertyName("updatedCount")]
    public int UpdatedCount { get; set; }

    [JsonPropertyName("skippedCount")]
    public int SkippedCount { get; set; }

    [JsonPropertyName("executionNotes")]
    public string? ExecutionNotes { get; set; }

    [JsonPropertyName("createdDate")]
    public DateTime CreatedDate { get; set; }

    [JsonPropertyName("createdBy")]
    public string CreatedBy { get; set; } = string.Empty;

    [JsonPropertyName("confirmedDate")]
    public DateTime? ConfirmedDate { get; set; }

    [JsonPropertyName("confirmedBy")]
    public string? ConfirmedBy { get; set; }
}

// Carries preview online import request data between application layers.
public class PreviewOnlineImportRequest
{
    [JsonPropertyName("year")]
    public int Year { get; set; }

    [JsonPropertyName("sourceMode")]
    public string SourceMode { get; set; } = "CBSL_WEB"; // CBSL_WEB, INDUWARA

    [JsonPropertyName("sourceUrl")]
    public string? SourceUrl { get; set; }

    [JsonPropertyName("sourceName")]
    public string? SourceName { get; set; }

    [JsonPropertyName("holidays")]
    public List<OnlineHolidayItemDTO> Holidays { get; set; } = new();
}

// Carries holiday import decision data between application layers.
public class HolidayImportDecisionDTO
{
    [JsonPropertyName("itemId")]
    public long ItemId { get; set; }

    [JsonPropertyName("selectedAction")]
    public string SelectedAction { get; set; } = "IMPORT"; // IMPORT, SKIP, OVERWRITE, MERGE

    [JsonPropertyName("isSelected")]
    public bool IsSelected { get; set; } = true;
}

// Carries confirm cbsl holiday import request data between application layers.
public class ConfirmCbslHolidayImportRequest
{
    [JsonPropertyName("batchId")]
    public long BatchId { get; set; }

    [JsonPropertyName("decisions")]
    public List<HolidayImportDecisionDTO>? Decisions { get; set; }
}

// Carries holiday file import request data between application layers.
public class HolidayFileImportRequest
{
    public IFormFile? File { get; set; }
    public int Year { get; set; }
}

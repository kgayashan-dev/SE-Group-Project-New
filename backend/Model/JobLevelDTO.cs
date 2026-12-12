using System.Text.Json.Serialization;

namespace backend.Model;

// Carries job level data between application layers.
public class JobLevelDTO
{
    [JsonPropertyName("jobLevelId")]
    public int JobLevelID { get; set; }

    [JsonPropertyName("jobLevelCode")]
    public string JobLevelCode { get; set; } = string.Empty;

    [JsonPropertyName("jobLevelName")]
    public string JobLevelName { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("rankOrder")]
    public int RankOrder { get; set; } = 1;

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;

    [JsonPropertyName("assignedDesignationCount")]
    public int AssignedDesignationCount { get; set; }

    [JsonPropertyName("createdDate")]
    public DateTime? CreatedDate { get; set; }

    [JsonPropertyName("createdBy")]
    public string? CreatedBy { get; set; }

    [JsonPropertyName("updatedDate")]
    public DateTime? UpdatedDate { get; set; }

    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; set; }
}

// Carries job level lookup data between application layers.
public class JobLevelLookupDTO
{
    [JsonPropertyName("jobLevelId")]
    public int JobLevelID { get; set; }

    [JsonPropertyName("jobLevelCode")]
    public string JobLevelCode { get; set; } = string.Empty;

    [JsonPropertyName("jobLevelName")]
    public string JobLevelName { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("rankOrder")]
    public int RankOrder { get; set; }

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;
}

// Carries get job level list request data between application layers.
public class GetJobLevelListRequest
{
    public string? SearchText { get; set; }
    public bool? IsActive { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

// Carries insert or update job level request data between application layers.
public class InsertOrUpdateJobLevelRequest
{
    public string? Action { get; set; }
    public int? JobLevelId { get; set; }
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public string? Description { get; set; }
    public int RankOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

// Carries update job level status request data between application layers.
public class UpdateJobLevelStatusRequest
{
    public int JobLevelId { get; set; }
    public bool IsActive { get; set; }
}

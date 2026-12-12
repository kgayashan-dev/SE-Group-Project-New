using System.Text.Json.Serialization;

namespace backend.Model;

// Carries insert or update designation request data between application layers.
public class InsertOrUpdateDesignationRequest
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "I"; // 'I' = Insert, 'U' = Update

    [JsonPropertyName("designationId")]
    public int? DesignationId { get; set; }

    [JsonPropertyName("designationCode")]
    public string DesignationCode { get; set; } = string.Empty;

    [JsonPropertyName("designationName")]
    public string DesignationName { get; set; } = string.Empty;

    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("jobLevelId")]
    public int JobLevelId { get; set; } = 1;

    // Backward-compatibility support for older requests using "jobLevel"
    [JsonPropertyName("jobLevel")]
    public int? LegacyJobLevel
    {
        get => JobLevelId;
        set { if (value.HasValue && value.Value > 0) JobLevelId = value.Value; }
    }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; } = true;
}

// Carries get designation list request data between application layers.
public class GetDesignationListRequest
{
    [JsonPropertyName("designationId")]
    public int? DesignationId { get; set; }

    [JsonPropertyName("designationCode")]
    public string? DesignationCode { get; set; }

    [JsonPropertyName("designationName")]
    public string? DesignationName { get; set; }

    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("jobLevelId")]
    public int? JobLevelId { get; set; }

    [JsonPropertyName("jobLevel")]
    public int? LegacyJobLevel
    {
        get => JobLevelId;
        set { if (value.HasValue) JobLevelId = value.Value; }
    }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; }

    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }
}

// Carries update designation status request data between application layers.
public class UpdateDesignationStatusRequest
{
    [JsonPropertyName("designationId")]
    public int? DesignationId { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }
}

// Carries assign employee designation request data between application layers.
public class AssignEmployeeDesignationRequest
{
    [JsonPropertyName("employeeId")]
    public int EmployeeId { get; set; }

    [JsonPropertyName("designationId")]
    public int? DesignationId { get; set; }
}

// Carries designation data between application layers.
public class DesignationDTO
{
    public int DesignationID { get; set; }
    public string DesignationCode { get; set; } = string.Empty;
    public string DesignationName { get; set; } = string.Empty;
    public int? DepartmentID { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int JobLevelID { get; set; } = 1;
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public string? JobLevelDescription { get; set; }
    public int RankOrder { get; set; } = 1;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public DateTime? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
    public int AssignedEmployeeCount { get; set; }
}

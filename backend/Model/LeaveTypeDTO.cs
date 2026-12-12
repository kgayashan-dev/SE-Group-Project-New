using System.Text.Json.Serialization;

namespace backend.Model;

// Carries insert or update leave type request data between application layers.
public class InsertOrUpdateLeaveTypeRequest
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "I"; // 'I' = Insert, 'U' = Update

    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("leaveTypeCode")]
    public string LeaveTypeCode { get; set; } = string.Empty;

    [JsonPropertyName("leaveTypeName")]
    public string LeaveTypeName { get; set; } = string.Empty;

    [JsonPropertyName("defaultDays")]
    public decimal DefaultDays { get; set; } = 0.00m;

    [JsonPropertyName("isPaid")]
    public bool IsPaid { get; set; } = true;

    [JsonPropertyName("requiresDocument")]
    public bool RequiresDocument { get; set; } = false;

    [JsonPropertyName("allowHalfDay")]
    public bool AllowHalfDay { get; set; } = true;

    [JsonPropertyName("allowCarryForward")]
    public bool AllowCarryForward { get; set; } = false;

    [JsonPropertyName("carryForwardDays")]
    public decimal CarryForwardDays { get; set; } = 0.00m;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; } = true;
}

// Carries get leave type list request data between application layers.
public class GetLeaveTypeListRequest
{
    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("leaveTypeCode")]
    public string? LeaveTypeCode { get; set; }

    [JsonPropertyName("leaveTypeName")]
    public string? LeaveTypeName { get; set; }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; }

    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }
}

// Carries update leave type status request data between application layers.
public class UpdateLeaveTypeStatusRequest
{
    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }
}

// Carries initialize leave type balances request data between application layers.
public class InitializeLeaveTypeBalancesRequest
{
    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("leaveYear")]
    public int? LeaveYear { get; set; }
}

// Carries leave type data between application layers.
public class LeaveTypeDTO
{
    public int LeaveTypeID { get; set; }
    public string LeaveTypeCode { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public decimal DefaultDays { get; set; }
    public bool IsPaid { get; set; }
    public bool RequiresDocument { get; set; }
    public bool AllowHalfDay { get; set; }
    public bool AllowCarryForward { get; set; }
    public decimal CarryForwardDays { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public int AssignedBalanceCount { get; set; }
    public DateTime? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Carries leave type lookup data between application layers.
public class LeaveTypeLookupDTO
{
    public int LeaveTypeID { get; set; }
    public string LeaveTypeCode { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public decimal DefaultDays { get; set; }
    public bool IsPaid { get; set; }
    public bool RequiresDocument { get; set; }
    public bool AllowHalfDay { get; set; }
    public bool AllowCarryForward { get; set; }
    public decimal CarryForwardDays { get; set; }
    public string DisplayName { get; set; } = string.Empty;
}

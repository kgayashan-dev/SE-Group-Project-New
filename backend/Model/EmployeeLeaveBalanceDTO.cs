using System.Text.Json.Serialization;

namespace backend.Model;

// Carries insert or update leave balance request data between application layers.
public class InsertOrUpdateLeaveBalanceRequest
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "I"; // 'I' = Insert, 'U' = Update

    [JsonPropertyName("leaveBalanceId")]
    public long? LeaveBalanceId { get; set; }

    [JsonPropertyName("employeeId")]
    public int EmployeeId { get; set; }

    [JsonPropertyName("leaveTypeId")]
    public int LeaveTypeId { get; set; }

    [JsonPropertyName("leaveYear")]
    public int LeaveYear { get; set; } = DateTime.UtcNow.Year;

    [JsonPropertyName("allocatedDays")]
    public decimal AllocatedDays { get; set; } = 0.00m;

    [JsonPropertyName("carriedDays")]
    public decimal CarriedDays { get; set; } = 0.00m;

    [JsonPropertyName("adjustedDays")]
    public decimal AdjustedDays { get; set; } = 0.00m;

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; } = true;
}

// Carries get employee leave balance list request data between application layers.
public class GetEmployeeLeaveBalanceListRequest
{
    [JsonPropertyName("leaveBalanceId")]
    public long? LeaveBalanceId { get; set; }

    [JsonPropertyName("employeeId")]
    public int? EmployeeId { get; set; }

    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("leaveYear")]
    public int? LeaveYear { get; set; }

    [JsonPropertyName("isActive")]
    public bool? IsActive { get; set; }

    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }
}

// Carries adjust leave balance request data between application layers.
public class AdjustLeaveBalanceRequest
{
    [JsonPropertyName("leaveBalanceId")]
    public long LeaveBalanceId { get; set; }

    [JsonPropertyName("adjustmentDays")]
    public decimal AdjustmentDays { get; set; }

    [JsonPropertyName("adjustmentReason")]
    public string AdjustmentReason { get; set; } = string.Empty;
}

// Carries initialize employee leave balances request data between application layers.
public class InitializeEmployeeLeaveBalancesRequest
{
    [JsonPropertyName("leaveYear")]
    public int LeaveYear { get; set; } = DateTime.UtcNow.Year;

    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("employeeId")]
    public int? EmployeeId { get; set; }

    [JsonPropertyName("processCarryForward")]
    public bool? ProcessCarryForward { get; set; } = true;
}

// Carries initialize yearly leave balances request data between application layers.
public class InitializeYearlyLeaveBalancesRequest : InitializeEmployeeLeaveBalancesRequest
{
}

// Carries reconcile missing employee leave balances request data between application layers.
public class ReconcileMissingEmployeeLeaveBalancesRequest
{
    [JsonPropertyName("leaveYear")]
    public int LeaveYear { get; set; } = DateTime.UtcNow.Year;

    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("employeeId")]
    public int? EmployeeId { get; set; }

    [JsonPropertyName("dryRun")]
    public bool? DryRun { get; set; } = false;
}

// Carries employee leave balance data between application layers.
public class EmployeeLeaveBalanceDTO
{
    public long LeaveBalanceID { get; set; }
    public int EmployeeID { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? EmployeeEmail { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int LeaveTypeID { get; set; }
    public string LeaveTypeCode { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public bool IsPaid { get; set; }
    public bool AllowHalfDay { get; set; }
    public bool RequiresDocument { get; set; }
    public int LeaveYear { get; set; }
    public decimal AllocatedDays { get; set; }
    public decimal CarriedDays { get; set; }
    public decimal UsedDays { get; set; }
    public decimal PendingDays { get; set; }
    public decimal AdjustedDays { get; set; }
    public decimal TotalEntitlement { get; set; }
    public decimal RemainingDays { get; set; }
    public string? LastAdjustmentReason { get; set; }
    public DateTime? LastAdjustmentDate { get; set; }
    public bool IsActive { get; set; }
    public DateTime? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

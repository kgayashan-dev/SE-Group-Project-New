using System.Text.Json.Serialization;

namespace backend.Model;

// Carries calculate leave days request data between application layers.
public class CalculateLeaveDaysRequest
{
    [JsonPropertyName("startDate")]
    public string StartDate { get; set; } = string.Empty;

    [JsonPropertyName("endDate")]
    public string EndDate { get; set; } = string.Empty;

    [JsonPropertyName("isHalfDay")]
    public bool IsHalfDay { get; set; } = false;

    [JsonPropertyName("dayType")]
    public string? DayType { get; set; } // Compatibility: FULL_DAY, HALF_DAY

    [JsonPropertyName("halfDayPeriod")]
    public string? HalfDayPeriod { get; set; } // FIRST_HALF, SECOND_HALF
}

// Carries calculate leave days response data between application layers.
public class CalculateLeaveDaysResponse
{
    [JsonPropertyName("requestedDays")]
    public decimal RequestedDays { get; set; }

    [JsonPropertyName("workingDays")]
    public decimal WorkingDays { get; set; }

    [JsonPropertyName("holidaysCount")]
    public int HolidaysCount { get; set; }

    [JsonPropertyName("nonWorkingDaysCount")]
    public int NonWorkingDaysCount { get; set; }

    [JsonPropertyName("totalDaysCount")]
    public int TotalDaysCount { get; set; }

    [JsonPropertyName("isValid")]
    public bool IsValid { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

// Defines the insert or update leave request behavior and data used by this feature.
public class InsertOrUpdateLeaveRequestModel
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "I"; // 'I' = Insert, 'U' = Update

    [JsonPropertyName("leaveRequestId")]
    public long? LeaveRequestId { get; set; }

    [JsonPropertyName("leaveTypeId")]
    public int LeaveTypeId { get; set; }

    [JsonPropertyName("startDate")]
    public string StartDate { get; set; } = string.Empty;

    [JsonPropertyName("endDate")]
    public string EndDate { get; set; } = string.Empty;

    [JsonPropertyName("isHalfDay")]
    public bool IsHalfDay { get; set; } = false;

    [JsonPropertyName("dayType")]
    public string? DayType { get; set; } // Compatibility: FULL_DAY, HALF_DAY

    [JsonPropertyName("halfDayPeriod")]
    public string? HalfDayPeriod { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [JsonPropertyName("leaveReason")]
    public string? LeaveReason { get; set; } // Compatibility alias for reason

    [JsonPropertyName("attachmentPath")]
    public string? AttachmentPath { get; set; }

    [JsonPropertyName("supportingDocumentPath")]
    public string? SupportingDocumentPath { get; set; } // Compatibility alias for attachmentPath

    [JsonPropertyName("isSubmit")]
    public bool IsSubmit { get; set; } = false; // false = save draft, true = submit
}

// Defines the submit leave request behavior and data used by this feature.
public class SubmitLeaveRequestModel
{
    [JsonPropertyName("leaveRequestId")]
    public long LeaveRequestId { get; set; }
}

// Defines the cancel leave request behavior and data used by this feature.
public class CancelLeaveRequestModel
{
    [JsonPropertyName("leaveRequestId")]
    public long LeaveRequestId { get; set; }

    [JsonPropertyName("cancellationReason")]
    public string CancellationReason { get; set; } = string.Empty;
}

// Defines the get employee leave request list filter behavior and data used by this feature.
public class GetEmployeeLeaveRequestListFilter
{
    [JsonPropertyName("leaveRequestId")]
    public long? LeaveRequestId { get; set; }

    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("leaveYear")]
    public int? LeaveYear { get; set; }

    [JsonPropertyName("requestStatus")]
    public string? RequestStatus { get; set; }

    [JsonPropertyName("startDate")]
    public string? StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public string? EndDate { get; set; }

    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }
}

// Carries leave request data between application layers.
public class LeaveRequestDTO
{
    // Exact columns from dbo.GP_LeaveRequests
    public long LeaveRequestID { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? EmployeeEmail { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentName { get; set; }
    public int LeaveTypeID { get; set; }
    public string LeaveTypeCode { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public bool IsPaid { get; set; }
    public bool AllowHalfDay { get; set; }
    public bool RequiresDocument { get; set; }
    public int LeaveYear { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public decimal RequestedDays { get; set; }
    public bool IsHalfDay { get; set; }
    public string DayType { get; set; } = "FULL_DAY";
    public string? HalfDayPeriod { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string LeaveReason { get; set; } = string.Empty;
    public string? AttachmentPath { get; set; }
    public string? SupportingDocumentPath { get; set; }
    public string RequestStatus { get; set; } = "Pending";
    public int CurrentApprovalLevel { get; set; } = 1;
    public DateTime? SubmittedDate { get; set; }
    public DateTime? CancelledDate { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

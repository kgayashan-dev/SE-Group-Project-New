using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace backend.Model;

// Defines the leave approval queue filter behavior and data used by this feature.
public class LeaveApprovalQueueFilter
{
    [JsonPropertyName("leaveRequestId")]
    public long? LeaveRequestId { get; set; }

    [JsonPropertyName("employeeId")]
    public int? EmployeeId { get; set; }

    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("startDate")]
    public string? StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public string? EndDate { get; set; }

    [JsonPropertyName("requestStatus")]
    public string? RequestStatus { get; set; }

    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }
}

// Carries process leave decision request data between application layers.
public class ProcessLeaveDecisionRequest
{
    private long _leaveRequestId = -1;

    [JsonPropertyName("leaveRequestId")]
    public long LeaveRequestId 
    { 
        get => _leaveRequestId; 
        set { if (value >= 0) _leaveRequestId = value; } 
    }

    [JsonPropertyName("requestId")]
    public long? RequestId 
    { 
        get => _leaveRequestId; 
        set { if (value.HasValue && value.Value >= 0) _leaveRequestId = value.Value; } 
    }

    [JsonPropertyName("id")]
    public long? Id 
    { 
        get => _leaveRequestId; 
        set { if (value.HasValue && value.Value >= 0) _leaveRequestId = value.Value; } 
    }

    [Required(ErrorMessage = "Decision is required.")]
    [RegularExpression("^(?i)(APPROVED|REJECTED|RETURNED)$", ErrorMessage = "Decision must be APPROVED, REJECTED, or RETURNED.")]
    [JsonPropertyName("decision")]
    public string Decision { get; set; } = string.Empty;

    [MaxLength(1000, ErrorMessage = "Comments cannot exceed 1000 characters.")]
    [JsonPropertyName("comments")]
    public string? Comments { get; set; }
}

// Defines the leave approval queue item behavior and data used by this feature.
public class LeaveApprovalQueueItem
{
    public long LeaveRequestID { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string EmployeeEmail { get; set; } = string.Empty;
    public int DepartmentID { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
    public int LeaveTypeID { get; set; }
    public string LeaveTypeCode { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public bool IsPaid { get; set; }
    public bool AllowHalfDay { get; set; }
    public bool RequiresDocument { get; set; }
    public int LeaveYear { get; set; }
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public string DayType { get; set; } = "FULL_DAY";
    public string? HalfDayPeriod { get; set; }
    public decimal RequestedDays { get; set; }
    public string LeaveReason { get; set; } = string.Empty;
    public bool HasAttachment { get; set; }
    public string? SupportingDocumentPath { get; set; }
    public string RequestStatus { get; set; } = "PENDING_MANAGER";
    public int CurrentApprovalLevel { get; set; }
    public string SubmittedDate { get; set; } = string.Empty;
    public decimal AllocatedDays { get; set; }
    public decimal PendingDays { get; set; }
    public decimal UsedDays { get; set; }
    public decimal RemainingDays { get; set; }
    public string? ManagerRelationship { get; set; }
    public string? L1ApproverRole { get; set; }
    public string? L1ApproverName { get; set; }
    public string? L1DecisionDate { get; set; }
    public string? L1Remarks { get; set; }
}

// Carries leave approval history item data between application layers.
public class LeaveApprovalHistoryItemDTO
{
    public long LeaveApprovalID { get; set; }
    public long LeaveRequestID { get; set; }
    public int ApprovalLevel { get; set; }
    public int ApprovalCycle { get; set; }
    public int? ApproverEmployeeID { get; set; }
    public string ApproverLoginID { get; set; } = string.Empty;
    public string ApproverRole { get; set; } = string.Empty;
    public string ApproverName { get; set; } = string.Empty;
    public string Decision { get; set; } = string.Empty;
    public string? Comments { get; set; }
    public string PreviousRequestStatus { get; set; } = string.Empty;
    public string NewRequestStatus { get; set; } = string.Empty;
    public string DecisionDate { get; set; } = string.Empty;
}

// Carries leave approval summary data between application layers.
public class LeaveApprovalSummaryDTO
{
    public int PendingManagerCount { get; set; }
    public int PendingHRCount { get; set; }
    public int ApprovedTodayCount { get; set; }
    public int RejectedTodayCount { get; set; }
    public int ReturnedTodayCount { get; set; }
    public int TotalActionableCount { get; set; }
}

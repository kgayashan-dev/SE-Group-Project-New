using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace backend.Model;

// Defines the submit leave cancellation request behavior and data used by this feature.
public class SubmitLeaveCancellationRequestModel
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

    [Required(ErrorMessage = "Cancellation reason is required.")]
    [MaxLength(1000, ErrorMessage = "Cancellation reason cannot exceed 1000 characters.")]
    [JsonPropertyName("cancellationReason")]
    public string CancellationReason { get; set; } = string.Empty;
}

// Defines the get my leave cancellation requests filter behavior and data used by this feature.
public class GetMyLeaveCancellationRequestsFilter
{
    [JsonPropertyName("leaveRequestId")]
    public long? LeaveRequestId { get; set; }

    [JsonPropertyName("cancellationStatus")]
    public string? CancellationStatus { get; set; }
}

// Defines the get leave cancellation queue filter behavior and data used by this feature.
public class GetLeaveCancellationQueueFilter
{
    [JsonPropertyName("departmentId")]
    public int? DepartmentId { get; set; }

    [JsonPropertyName("leaveTypeId")]
    public int? LeaveTypeId { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("cancellationStatus")]
    public string? CancellationStatus
    {
        get => Status;
        set => Status = value;
    }

    [JsonPropertyName("startDate")]
    public string? StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public string? EndDate { get; set; }

    [JsonPropertyName("searchText")]
    public string? SearchText { get; set; }

    [JsonPropertyName("searchQuery")]
    public string? SearchQuery
    {
        get => SearchText;
        set => SearchText = value;
    }
}

// Carries process leave cancellation decision request data between application layers.
public class ProcessLeaveCancellationDecisionRequest
{
    private long _cancellationRequestId = -1;

    [JsonPropertyName("cancellationRequestId")]
    public long CancellationRequestId
    {
        get => _cancellationRequestId;
        set { if (value >= 0) _cancellationRequestId = value; }
    }

    [JsonPropertyName("id")]
    public long? Id
    {
        get => _cancellationRequestId;
        set { if (value.HasValue && value.Value >= 0) _cancellationRequestId = value.Value; }
    }

    [Required(ErrorMessage = "Decision is required.")]
    [RegularExpression("^(?i)(APPROVED|REJECTED|APPROVE|REJECT)$", ErrorMessage = "Decision must be APPROVED or REJECTED.")]
    [JsonPropertyName("decision")]
    public string Decision { get; set; } = string.Empty;

    [MaxLength(1000, ErrorMessage = "Reviewer remarks cannot exceed 1000 characters.")]
    [JsonPropertyName("reviewerRemarks")]
    public string? ReviewerRemarks { get; set; }

    [JsonPropertyName("remarks")]
    public string? Remarks
    {
        get => ReviewerRemarks;
        set => ReviewerRemarks = value;
    }
}

// Defines the leave cancellation queue item behavior and data used by this feature.
public class LeaveCancellationQueueItem
{
    public long CancellationRequestID { get; set; }
    public long LeaveRequestID { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? EmployeeEmail { get; set; }
    public int? DepartmentID { get; set; }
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
    public string? OriginalLeaveReason { get; set; }
    public string CancellationReason { get; set; } = string.Empty;
    public string RequestDate { get; set; } = string.Empty;
    public string CancellationStatus { get; set; } = "PENDING";
    public string CurrentLeaveRequestStatus { get; set; } = "PENDING_CANCELLATION";
    public string? ReviewedBy { get; set; }
    public string? ReviewedDate { get; set; }
    public string? ReviewerRemarks { get; set; }
    public decimal AllocatedDays { get; set; }
    public decimal PendingDays { get; set; }
    public decimal UsedDays { get; set; }
    public decimal RemainingDays { get; set; }
    public int CanApprove { get; set; } = 1;
}

// Defines the leave cancellation dashboard summary behavior and data used by this feature.
public class LeaveCancellationDashboardSummary
{
    [JsonPropertyName("pendingCount")]
    public int PendingCount { get; set; }

    [JsonPropertyName("approvedTodayCount")]
    public int ApprovedTodayCount { get; set; }

    [JsonPropertyName("approvedCount")]
    public int ApprovedCount { get; set; }

    [JsonPropertyName("rejectedTodayCount")]
    public int RejectedTodayCount { get; set; }

    [JsonPropertyName("rejectedCount")]
    public int RejectedCount { get; set; }

    [JsonPropertyName("totalReviewedCount")]
    public int TotalReviewedCount { get; set; }

    [JsonPropertyName("totalCount")]
    public int TotalCount { get; set; }
}

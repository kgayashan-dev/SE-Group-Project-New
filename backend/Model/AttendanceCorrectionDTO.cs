using System;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// Carries create attendance correction request data between application layers.
public class CreateAttendanceCorrectionRequestDTO
{
    [Required]
    public long AttendanceRecordID { get; set; }

    [Required]
    [MaxLength(30)]
    [RegularExpression("^(CHECK_IN|CHECK_OUT|CHECK_IN_AND_OUT|MISSING_CHECK_IN|MISSING_CHECK_OUT|ATTENDANCE_STATUS)$", ErrorMessage = "Invalid correction type. Allowed types: CHECK_IN, CHECK_OUT, CHECK_IN_AND_OUT, MISSING_CHECK_IN, MISSING_CHECK_OUT, ATTENDANCE_STATUS.")]
    public string CorrectionType { get; set; } = string.Empty;

    public DateTime? RequestedCheckIn { get; set; }

    public DateTime? RequestedCheckOut { get; set; }

    [MaxLength(50)]
    [RegularExpression("^(PRESENT|HALF_DAY|ON_DUTY)$", ErrorMessage = "Invalid requested attendance status. Allowed statuses: PRESENT, HALF_DAY, ON_DUTY.")]
    public string? RequestedAttendanceStatus { get; set; }

    [Required]
    [MaxLength(50)]
    public string ReasonCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(1000)]
    public string EmployeeReason { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? SupportingDocumentPath { get; set; }
}

// Carries cancel attendance correction request data between application layers.
public class CancelAttendanceCorrectionRequestDTO
{
    [Required]
    public long AttendanceCorrectionID { get; set; }

    [Required]
    [MaxLength(500)]
    public string CancellationReason { get; set; } = string.Empty;
}

// Carries resubmit attendance correction request data between application layers.
public class ResubmitAttendanceCorrectionRequestDTO
{
    [Required]
    public long AttendanceCorrectionID { get; set; }

    [Required]
    [MaxLength(30)]
    [RegularExpression("^(CHECK_IN|CHECK_OUT|CHECK_IN_AND_OUT|MISSING_CHECK_IN|MISSING_CHECK_OUT|ATTENDANCE_STATUS)$", ErrorMessage = "Invalid correction type. Allowed types: CHECK_IN, CHECK_OUT, CHECK_IN_AND_OUT, MISSING_CHECK_IN, MISSING_CHECK_OUT, ATTENDANCE_STATUS.")]
    public string CorrectionType { get; set; } = string.Empty;

    public DateTime? RequestedCheckIn { get; set; }

    public DateTime? RequestedCheckOut { get; set; }

    [MaxLength(50)]
    [RegularExpression("^(PRESENT|HALF_DAY|ON_DUTY)$", ErrorMessage = "Invalid requested attendance status. Allowed statuses: PRESENT, HALF_DAY, ON_DUTY.")]
    public string? RequestedAttendanceStatus { get; set; }

    [Required]
    [MaxLength(50)]
    public string ReasonCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(1000)]
    public string EmployeeReason { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? SupportingDocumentPath { get; set; }
}

// Carries attendance correction decision data between application layers.
public class AttendanceCorrectionDecisionDTO
{
    [Required]
    public long AttendanceCorrectionID { get; set; }

    [Required]
    [RegularExpression("^(APPROVED|REJECTED|RETURNED)$", ErrorMessage = "Decision must be APPROVED, REJECTED, or RETURNED.")]
    public string Decision { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Comments { get; set; }
}

// Carries correctable attendance item data between application layers.
public class CorrectableAttendanceItemDTO
{
    public long AttendanceRecordID { get; set; }
    public int EmployeeID { get; set; }
    public DateTime AttendanceDate { get; set; }
    public int? ShiftID { get; set; }
    public string? ShiftCode { get; set; }
    public string? ShiftName { get; set; }
    public string? ShiftStartTime { get; set; }
    public string? ShiftEndTime { get; set; }
    public DateTime? FirstCheckIn { get; set; }
    public DateTime? LastCheckOut { get; set; }
    public int WorkedMinutes { get; set; }
    public int LateMinutes { get; set; }
    public int EarlyDepartureMinutes { get; set; }
    public int OvertimeMinutes { get; set; }
    public string AttendanceStatus { get; set; } = string.Empty;
    public string? ProcessingStatus { get; set; }
    public bool IsFinalized { get; set; }
    public bool IsManualEntry { get; set; }
    public string? Remarks { get; set; }
    public bool HasPendingCorrection { get; set; }
    public long? PendingCorrectionID { get; set; }
    public string? PendingRequestNumber { get; set; }
    public string? PendingRequestStatus { get; set; }
    public int? PendingApprovalLevel { get; set; }
}

// Carries attendance correction item data between application layers.
public class AttendanceCorrectionItemDTO
{
    public long AttendanceCorrectionID { get; set; }
    public string CorrectionRequestNumber { get; set; } = string.Empty;
    public long AttendanceRecordID { get; set; }
    public int EmployeeID { get; set; }
    public string? EmployeeNumber { get; set; }
    public string? EmployeeName { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentName { get; set; }
    public string? DesignationName { get; set; }
    public DateTime AttendanceDate { get; set; }
    public string CorrectionType { get; set; } = string.Empty;
    public DateTime? OriginalCheckIn { get; set; }
    public DateTime? OriginalCheckOut { get; set; }
    public DateTime? RequestedCheckIn { get; set; }
    public DateTime? RequestedCheckOut { get; set; }
    public string? OriginalAttendanceStatus { get; set; }
    public string? RequestedAttendanceStatus { get; set; }
    public string? ReasonCode { get; set; }
    public string EmployeeReason { get; set; } = string.Empty;
    public string? SupportingDocumentPath { get; set; }
    public string RequestStatus { get; set; } = string.Empty;
    public int CurrentApprovalLevel { get; set; }
    public DateTime RequestedDate { get; set; }
    public int? ManagerEmployeeID { get; set; }
    public string? ManagerName { get; set; }
    public string? ManagerDecision { get; set; }
    public string? ManagerComments { get; set; }
    public DateTime? ManagerDecisionDate { get; set; }
    public int? HRApproverEmployeeID { get; set; }
    public string? HRApproverName { get; set; }
    public string? HRDecision { get; set; }
    public string? HRComments { get; set; }
    public DateTime? HRDecisionDate { get; set; }
    public DateTime? AppliedDate { get; set; }
    public string? CancellationReason { get; set; }
    public bool? AttendanceRecordIsFinalized { get; set; }
    public string? ShiftCode { get; set; }
    public string? ShiftName { get; set; }
}

// Carries attendance correction approval history data between application layers.
public class AttendanceCorrectionApprovalHistoryDTO
{
    public long ApprovalID { get; set; }
    public long AttendanceCorrectionID { get; set; }
    public int ApprovalLevel { get; set; }
    public string ApprovalLevelName { get; set; } = string.Empty;
    public int ApproverEmployeeID { get; set; }
    public string? ApproverName { get; set; }
    public string? ApproverLoginID { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string? Comments { get; set; }
    public DateTime DecisionDate { get; set; }
}

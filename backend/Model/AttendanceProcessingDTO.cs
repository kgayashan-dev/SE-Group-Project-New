using System;
using System.Collections.Generic;

namespace backend.Model;

// Carries process daily attendance request data between application layers.
public class ProcessDailyAttendanceRequest
{
    public string AttendanceDate { get; set; } = string.Empty;
    public long? EmployeeId { get; set; }
    public bool OverwriteExisting { get; set; } = false;
}

// Carries process attendance date range request data between application layers.
public class ProcessAttendanceDateRangeRequest
{
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public int? DepartmentId { get; set; }
    public bool OverwriteExisting { get; set; } = false;
}

// Carries reprocess employee attendance request data between application layers.
public class ReprocessEmployeeAttendanceRequest
{
    public long EmployeeId { get; set; }
    public string AttendanceDate { get; set; } = string.Empty;
    public bool ForceOverwrite { get; set; } = false;
}

// Defines the daily attendance query behavior and data used by this feature.
public class DailyAttendanceQuery
{
    public string AttendanceDate { get; set; } = string.Empty;
    public int? DepartmentId { get; set; }
    public int? ShiftId { get; set; }
    public string? AttendanceStatus { get; set; }
    public bool? IsFinalized { get; set; }
    public string? SearchText { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

// Carries daily attendance summary data between application layers.
public class DailyAttendanceSummaryDTO
{
    public int TotalCount { get; set; }
    public int PresentCount { get; set; }
    public int LateCount { get; set; }
    public int EarlyDepartureCount { get; set; }
    public int AbsentCount { get; set; }
    public int OnLeaveCount { get; set; }
    public int HolidayCount { get; set; }
    public int IncompletePunchCount { get; set; }
    public int FinalizedCount { get; set; }
}

// Carries daily attendance record data between application layers.
public class DailyAttendanceRecordDTO
{
    public long AttendanceRecordID { get; set; }
    public string RecordID { get; set; } = string.Empty;
    public long EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? BiometricEmployeeCode { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentName { get; set; }
    public int? ShiftID { get; set; }
    public string? ShiftCode { get; set; }
    public string? ShiftName { get; set; }
    public string AttendanceDate { get; set; } = string.Empty;
    public string? ScheduledStartTime { get; set; }
    public string? ScheduledEndTime { get; set; }
    public bool IsOvernightShift { get; set; }
    public string? FirstCheckIn { get; set; }
    public string? LastCheckOut { get; set; }
    public int WorkedMinutes { get; set; }
    public int LateMinutes { get; set; }
    public int EarlyDepartureMinutes { get; set; }
    public int OvertimeMinutes { get; set; }
    public string AttendanceStatus { get; set; } = string.Empty;
    public long? LeaveRequestID { get; set; }
    public string? LeaveRequestNumber { get; set; }
    public string? LeaveTypeName { get; set; }
    public int? HolidayID { get; set; }
    public string? HolidayName { get; set; }
    public bool IsFinalized { get; set; }
    public string? FinalizedDate { get; set; }
    public string? FinalizedBy { get; set; }
    public string? ReopenedDate { get; set; }
    public string? ReopenedBy { get; set; }
    public string? ReopenReason { get; set; }
    public string? Remarks { get; set; }
    public int TotalRecords { get; set; }
}

// Carries daily attendance response data between application layers.
public class DailyAttendanceResponse
{
    public DailyAttendanceSummaryDTO Summary { get; set; } = new();
    public List<DailyAttendanceRecordDTO> Records { get; set; } = new();
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
}

// Carries attendance record detail response data between application layers.
public class AttendanceRecordDetailResponse
{
    public DailyAttendanceRecordDTO Record { get; set; } = new();
    public List<BiometricLogItemDTO> RelatedPunches { get; set; } = new();
}

// Carries finalize attendance request data between application layers.
public class FinalizeAttendanceRequest
{
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public long? EmployeeId { get; set; }
    public int? DepartmentId { get; set; }
}

// Carries reopen attendance request data between application layers.
public class ReopenAttendanceRequest
{
    public long AttendanceRecordId { get; set; }
    public string ReopenReason { get; set; } = string.Empty;
}

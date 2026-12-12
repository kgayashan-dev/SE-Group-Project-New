namespace backend.Model;

public class DashboardDataResponseDTO
{
    public DashboardEmployeeContextDTO? EmployeeContext { get; set; }
    public DashboardAttendanceSummaryDTO? MonthlyAttendance { get; set; }
    public List<DashboardLeaveBalanceDTO> LeaveBalances { get; set; } = new();
    public DashboardLeaveCountsDTO LeaveCounts { get; set; } = new();
    public List<DashboardRecentLeaveDTO> RecentLeaveRequests { get; set; } = new();
    public List<DashboardUpcomingLeaveDTO> UpcomingApprovedLeave { get; set; } = new();
    public List<DashboardHolidayDTO> UpcomingHolidays { get; set; } = new();
    public List<DashboardUpcomingBirthdayDTO> UpcomingBirthdays { get; set; } = new();
    public int UnreadNotificationCount { get; set; }

    // Role-Scoped Sections (Server-enforced: null if unauthorized)
    public DashboardManagerScopeDTO? ManagerScope { get; set; }
    public DashboardHRScopeDTO? HRScope { get; set; }
    public DashboardPayrollScopeDTO? PayrollScope { get; set; }
    public DashboardAdminScopeDTO? AdminScope { get; set; }
}

public class DashboardEmployeeContextDTO
{
    public string? EmployeeNumber { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public string? DesignationName { get; set; }
    public string? HireDate { get; set; }
    public DashboardShiftDTO? Shift { get; set; }
    public DashboardTodayAttendanceDTO? TodayAttendance { get; set; }
}

public class DashboardShiftDTO
{
    public int ShiftID { get; set; }
    public string ShiftCode { get; set; } = string.Empty;
    public string ShiftName { get; set; } = string.Empty;
    public string StartTime { get; set; } = string.Empty;
    public string EndTime { get; set; } = string.Empty;
    public int BreakDurationMinutes { get; set; }
    public int LateGraceMinutes { get; set; }
}

public class DashboardTodayAttendanceDTO
{
    public long? AttendanceRecordID { get; set; }
    public string? AttendanceDate { get; set; }
    public string? FirstCheckIn { get; set; }
    public string? LastCheckOut { get; set; }
    public int WorkedMinutes { get; set; }
    public int LateMinutes { get; set; }
    public int EarlyDepartureMinutes { get; set; }
    public int OvertimeMinutes { get; set; }
    public string AttendanceStatus { get; set; } = "NOT_RECORDED";
}

public class DashboardAttendanceSummaryDTO
{
    public int PresentDays { get; set; }
    public int HalfDays { get; set; }
    public int AbsentDays { get; set; }
    public int OnLeaveDays { get; set; }
    public int HolidayDays { get; set; }
    public int TotalLateMinutes { get; set; }
    public int TotalWorkedMinutes { get; set; }
    public int TotalOvertimeMinutes { get; set; }
}

public class DashboardLeaveBalanceDTO
{
    public int LeaveTypeID { get; set; }
    public string LeaveTypeCode { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public decimal AllocatedDays { get; set; }
    public decimal CarriedDays { get; set; }
    public decimal UsedDays { get; set; }
    public decimal PendingDays { get; set; }
    public decimal AdjustedDays { get; set; }
    public decimal RemainingDays { get; set; }
}

public class DashboardLeaveCountsDTO
{
    public int PendingCount { get; set; }
    public int ApprovedCount { get; set; }
    public int RejectedCount { get; set; }
    public int CancelledCount { get; set; }
    public int TotalCount { get; set; }
}

public class DashboardRecentLeaveDTO
{
    public long LeaveRequestID { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public decimal RequestedDays { get; set; }
    public bool IsHalfDay { get; set; }
    public string? HalfDayPeriod { get; set; }
    public string RequestStatus { get; set; } = string.Empty;
    public string? SubmittedDate { get; set; }
}

public class DashboardUpcomingLeaveDTO
{
    public long LeaveRequestID { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public string LeaveTypeName { get; set; } = string.Empty;
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public decimal RequestedDays { get; set; }
    public bool IsHalfDay { get; set; }
}

public class DashboardHolidayDTO
{
    public int HolidayID { get; set; }
    public string HolidayCode { get; set; } = string.Empty;
    public string HolidayName { get; set; } = string.Empty;
    public string HolidayDate { get; set; } = string.Empty;
    public string HolidayType { get; set; } = string.Empty;
    public bool IsHalfDay { get; set; }
    public string? HalfDayPeriod { get; set; }
    public bool IsPublicHoliday { get; set; }
    public bool IsBankHoliday { get; set; }
    public bool IsMercantileHoliday { get; set; }
}

public class DashboardManagerScopeDTO
{
    public int DirectReportsCount { get; set; }
    public int PendingLeaveApprovalsCount { get; set; }
    public int PendingAttendanceCorrectionsCount { get; set; }
    public int TeamOnLeaveTodayCount { get; set; }
    public int TeamPresentTodayCount { get; set; }
    public int TeamAbsentTodayCount { get; set; }
    public int TeamLateTodayCount { get; set; }
}

public class DashboardHRScopeDTO
{
    public int TotalActiveEmployees { get; set; }
    public int NewHiresThisMonth { get; set; }
    public int DepartmentCount { get; set; }
    public int PendingHRLeaveApprovals { get; set; }
    public int PendingHRCancellations { get; set; }
    public int PendingHRAttendanceCorrections { get; set; }
    public int OrgOnLeaveToday { get; set; }
    public int MissingShiftAssignments { get; set; }
    public int TodayAttendanceExceptions { get; set; }
}

public class DashboardPayrollScopeDTO
{
    public int? PayrollPeriodID { get; set; }
    public string? PeriodCode { get; set; }
    public string? PeriodName { get; set; }
    public int? PayrollYear { get; set; }
    public int? PayrollMonth { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
    public string? PeriodStatus { get; set; }
    public int ActiveEmployeesCount { get; set; }
    public int MissingSalaryConfigCount { get; set; }
    public int DraftRecordsCount { get; set; }
    public int CalculatedRecordsCount { get; set; }
    public int FinalizedRecordsCount { get; set; }
    public int ValidationErrorsCount { get; set; }
}

public class DashboardAdminScopeDTO
{
    public int TotalUsersCount { get; set; }
    public int ActiveUsersCount { get; set; }
    public int LockedUsersCount { get; set; }
    public int FailedLoginsLast24Hours { get; set; }
    public int NotificationOutboxPendingCount { get; set; }
    public int NotificationOutboxFailedCount { get; set; }
    public int RecentAuditEventsCount { get; set; }
}

public class DashboardUpcomingBirthdayDTO
{
    public string? EmployeeNumber { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public string? DesignationName { get; set; }
    public int BirthdayMonth { get; set; }
    public int BirthdayDay { get; set; }
    public int? TurningAge { get; set; }
    public string NextBirthdayDate { get; set; } = string.Empty;
    public int DaysUntilBirthday { get; set; }
    public bool IsToday { get; set; }
    public bool IsCurrentUser { get; set; }
}

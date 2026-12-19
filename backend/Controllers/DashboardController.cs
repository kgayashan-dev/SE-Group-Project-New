using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Notification;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles role-scoped dashboard data retrieval and security authorization.
public class DashboardController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly APIHelper _apiHelper;
    private readonly INotificationService? _notificationService;
    private readonly ILogger<DashboardController>? _logger;

    public DashboardController(
        DBAccess dba,
        APIHelper apiHelper,
        INotificationService? notificationService = null,
        ILogger<DashboardController>? logger = null)
    {
        _dba = dba;
        _apiHelper = apiHelper;
        _notificationService = notificationService;
        _logger = logger;
    }

    // Loads role-aware dashboard KPIs, pending approvals, leave summary, and upcoming holiday calendar for the signed-in user.
    [HttpGet("GetDashboardData")]
    public async Task<IActionResult> GetDashboardData()
    {
        try
        {
            var actingUserId = APIHelper.GetActingUserId(HttpContext);
            if (string.IsNullOrWhiteSpace(actingUserId))
            {
                return Unauthorized(new { message = "Authentication required to view dashboard." });
            }

            var hasDashboardAccess = _apiHelper.AccessValidate(1001, HttpContext)
                || _apiHelper.AccessValidate(5001, HttpContext)
                || _apiHelper.AccessValidate(1002, HttpContext);

            if (!hasDashboardAccess)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "You do not have permission to access the dashboard." });
            }

            // Determine server-side role scopes
            var isManager = _apiHelper.AccessValidate(new[] { 5002, 5006, 6005 }, HttpContext);
            var isHR = _apiHelper.AccessValidate(new[] { 4001, 4002, 5004, 5007, 6006 }, HttpContext);
            var isPayroll = _apiHelper.AccessValidate(new[] { 7001, 7003, 7006 }, HttpContext);
            var isAdmin = _apiHelper.AccessValidate(new[] { 1002, 1004, 1005, 2001, 3001, 3204 }, HttpContext);

            var ds = _dba.GetDataSet("[dbo].[usp_GetDashboardData]", new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = actingUserId }
            });

            if (ds == null || ds.Tables.Count < 11)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Unable to load dashboard data." });
            }

            var result = new DashboardDataResponseDTO();

            // Table 0: Employee Context, Shift, Today's Attendance
            var t0 = ds.Tables[0];
            if (t0.Rows.Count > 0)
            {
                var row = t0.Rows[0];
                var empId = row["EmployeeID"] != DBNull.Value ? (int?)Convert.ToInt32(row["EmployeeID"]) : null;
                var dispName = row["DisplayName"] != DBNull.Value ? row["DisplayName"].ToString() ?? "" : "";

                if (empId.HasValue || !string.IsNullOrWhiteSpace(dispName))
                {
                    result.EmployeeContext = new DashboardEmployeeContextDTO
                    {
                        EmployeeNumber = row["EmployeeNumber"] != DBNull.Value ? row["EmployeeNumber"].ToString() : null,
                        DisplayName = dispName,
                        DepartmentName = row["DepartmentName"] != DBNull.Value ? row["DepartmentName"].ToString() : null,
                        DesignationName = row["DesignationName"] != DBNull.Value ? row["DesignationName"].ToString() : null,
                        HireDate = row["HireDate"] != DBNull.Value ? Convert.ToDateTime(row["HireDate"]).ToString("yyyy-MM-dd") : null
                    };

                    if (row["ShiftID"] != DBNull.Value)
                    {
                        result.EmployeeContext.Shift = new DashboardShiftDTO
                        {
                            ShiftID = Convert.ToInt32(row["ShiftID"]),
                            ShiftCode = row["ShiftCode"]?.ToString() ?? "",
                            ShiftName = row["ShiftName"]?.ToString() ?? "",
                            StartTime = row["StartTime"] != DBNull.Value ? row["StartTime"].ToString() ?? "" : "",
                            EndTime = row["EndTime"] != DBNull.Value ? row["EndTime"].ToString() ?? "" : "",
                            BreakDurationMinutes = row["BreakDurationMinutes"] != DBNull.Value ? Convert.ToInt32(row["BreakDurationMinutes"]) : 0,
                            LateGraceMinutes = row["LateGraceMinutes"] != DBNull.Value ? Convert.ToInt32(row["LateGraceMinutes"]) : 0
                        };
                    }

                    result.EmployeeContext.TodayAttendance = new DashboardTodayAttendanceDTO
                    {
                        AttendanceRecordID = row["AttendanceRecordID"] != DBNull.Value ? Convert.ToInt64(row["AttendanceRecordID"]) : null,
                        AttendanceDate = row["AttendanceDate"] != DBNull.Value ? Convert.ToDateTime(row["AttendanceDate"]).ToString("yyyy-MM-dd") : null,
                        FirstCheckIn = row["FirstCheckIn"] != DBNull.Value ? Convert.ToDateTime(row["FirstCheckIn"]).ToString("HH:mm:ss") : null,
                        LastCheckOut = row["LastCheckOut"] != DBNull.Value ? Convert.ToDateTime(row["LastCheckOut"]).ToString("HH:mm:ss") : null,
                        WorkedMinutes = row["WorkedMinutes"] != DBNull.Value ? Convert.ToInt32(row["WorkedMinutes"]) : 0,
                        LateMinutes = row["LateMinutes"] != DBNull.Value ? Convert.ToInt32(row["LateMinutes"]) : 0,
                        EarlyDepartureMinutes = row["EarlyDepartureMinutes"] != DBNull.Value ? Convert.ToInt32(row["EarlyDepartureMinutes"]) : 0,
                        OvertimeMinutes = row["OvertimeMinutes"] != DBNull.Value ? Convert.ToInt32(row["OvertimeMinutes"]) : 0,
                        AttendanceStatus = row["AttendanceStatus"]?.ToString() ?? "NOT_RECORDED"
                    };
                }
            }

            // Table 1: Current Month Attendance Summary
            var t1 = ds.Tables[1];
            if (t1.Rows.Count > 0)
            {
                var row = t1.Rows[0];
                result.MonthlyAttendance = new DashboardAttendanceSummaryDTO
                {
                    PresentDays = row["PresentDays"] != DBNull.Value ? Convert.ToInt32(row["PresentDays"]) : 0,
                    HalfDays = row["HalfDays"] != DBNull.Value ? Convert.ToInt32(row["HalfDays"]) : 0,
                    AbsentDays = row["AbsentDays"] != DBNull.Value ? Convert.ToInt32(row["AbsentDays"]) : 0,
                    OnLeaveDays = row["OnLeaveDays"] != DBNull.Value ? Convert.ToInt32(row["OnLeaveDays"]) : 0,
                    HolidayDays = row["HolidayDays"] != DBNull.Value ? Convert.ToInt32(row["HolidayDays"]) : 0,
                    TotalLateMinutes = row["TotalLateMinutes"] != DBNull.Value ? Convert.ToInt32(row["TotalLateMinutes"]) : 0,
                    TotalWorkedMinutes = row["TotalWorkedMinutes"] != DBNull.Value ? Convert.ToInt32(row["TotalWorkedMinutes"]) : 0,
                    TotalOvertimeMinutes = row["TotalOvertimeMinutes"] != DBNull.Value ? Convert.ToInt32(row["TotalOvertimeMinutes"]) : 0
                };
            }

            // Table 2: Leave Balances
            var t2 = ds.Tables[2];
            foreach (DataRow r in t2.Rows)
            {
                result.LeaveBalances.Add(new DashboardLeaveBalanceDTO
                {
                    LeaveTypeID = Convert.ToInt32(r["LeaveTypeID"]),
                    LeaveTypeCode = r["LeaveTypeCode"]?.ToString() ?? "",
                    LeaveTypeName = r["LeaveTypeName"]?.ToString() ?? "",
                    AllocatedDays = Convert.ToDecimal(r["AllocatedDays"]),
                    CarriedDays = Convert.ToDecimal(r["CarriedDays"]),
                    UsedDays = Convert.ToDecimal(r["UsedDays"]),
                    PendingDays = Convert.ToDecimal(r["PendingDays"]),
                    AdjustedDays = Convert.ToDecimal(r["AdjustedDays"]),
                    RemainingDays = Convert.ToDecimal(r["RemainingDays"])
                });
            }

            // Table 3: Leave Request Status Counts
            var t3 = ds.Tables[3];
            if (t3.Rows.Count > 0)
            {
                var row = t3.Rows[0];
                result.LeaveCounts = new DashboardLeaveCountsDTO
                {
                    PendingCount = row["PendingCount"] != DBNull.Value ? Convert.ToInt32(row["PendingCount"]) : 0,
                    ApprovedCount = row["ApprovedCount"] != DBNull.Value ? Convert.ToInt32(row["ApprovedCount"]) : 0,
                    RejectedCount = row["RejectedCount"] != DBNull.Value ? Convert.ToInt32(row["RejectedCount"]) : 0,
                    CancelledCount = row["CancelledCount"] != DBNull.Value ? Convert.ToInt32(row["CancelledCount"]) : 0,
                    TotalCount = row["TotalCount"] != DBNull.Value ? Convert.ToInt32(row["TotalCount"]) : 0
                };
            }

            // Table 4: Recent Leave Requests (Self)
            var t4 = ds.Tables[4];
            foreach (DataRow r in t4.Rows)
            {
                result.RecentLeaveRequests.Add(new DashboardRecentLeaveDTO
                {
                    LeaveRequestID = Convert.ToInt64(r["LeaveRequestID"]),
                    RequestNumber = r["RequestNumber"]?.ToString() ?? "",
                    LeaveTypeName = r["LeaveTypeName"]?.ToString() ?? "",
                    StartDate = r["StartDate"] != DBNull.Value ? Convert.ToDateTime(r["StartDate"]).ToString("yyyy-MM-dd") : "",
                    EndDate = r["EndDate"] != DBNull.Value ? Convert.ToDateTime(r["EndDate"]).ToString("yyyy-MM-dd") : "",
                    RequestedDays = Convert.ToDecimal(r["RequestedDays"]),
                    IsHalfDay = r["IsHalfDay"] != DBNull.Value && Convert.ToBoolean(r["IsHalfDay"]),
                    HalfDayPeriod = r["HalfDayPeriod"] != DBNull.Value ? r["HalfDayPeriod"].ToString() : null,
                    RequestStatus = r["RequestStatus"]?.ToString() ?? "",
                    SubmittedDate = r["SubmittedDate"] != DBNull.Value ? Convert.ToDateTime(r["SubmittedDate"]).ToString("yyyy-MM-dd HH:mm:ss") : null
                });
            }

            // Table 5: Upcoming Approved Leave (Self)
            var t5 = ds.Tables[5];
            foreach (DataRow r in t5.Rows)
            {
                result.UpcomingApprovedLeave.Add(new DashboardUpcomingLeaveDTO
                {
                    LeaveRequestID = Convert.ToInt64(r["LeaveRequestID"]),
                    RequestNumber = r["RequestNumber"]?.ToString() ?? "",
                    LeaveTypeName = r["LeaveTypeName"]?.ToString() ?? "",
                    StartDate = r["StartDate"] != DBNull.Value ? Convert.ToDateTime(r["StartDate"]).ToString("yyyy-MM-dd") : "",
                    EndDate = r["EndDate"] != DBNull.Value ? Convert.ToDateTime(r["EndDate"]).ToString("yyyy-MM-dd") : "",
                    RequestedDays = Convert.ToDecimal(r["RequestedDays"]),
                    IsHalfDay = r["IsHalfDay"] != DBNull.Value && Convert.ToBoolean(r["IsHalfDay"])
                });
            }

            // Table 6: Upcoming Active Holidays
            var t6 = ds.Tables[6];
            foreach (DataRow r in t6.Rows)
            {
                result.UpcomingHolidays.Add(new DashboardHolidayDTO
                {
                    HolidayID = Convert.ToInt32(r["HolidayID"]),
                    HolidayCode = r["HolidayCode"]?.ToString() ?? "",
                    HolidayName = r["HolidayName"]?.ToString() ?? "",
                    HolidayDate = r["HolidayDate"] != DBNull.Value ? Convert.ToDateTime(r["HolidayDate"]).ToString("yyyy-MM-dd") : "",
                    HolidayType = r["HolidayType"]?.ToString() ?? "",
                    IsHalfDay = r["IsHalfDay"] != DBNull.Value && Convert.ToBoolean(r["IsHalfDay"]),
                    HalfDayPeriod = r["HalfDayPeriod"] != DBNull.Value ? r["HalfDayPeriod"].ToString() : null,
                    IsPublicHoliday = r["IsPublicHoliday"] != DBNull.Value && Convert.ToBoolean(r["IsPublicHoliday"]),
                    IsBankHoliday = r["IsBankHoliday"] != DBNull.Value && Convert.ToBoolean(r["IsBankHoliday"]),
                    IsMercantileHoliday = r["IsMercantileHoliday"] != DBNull.Value && Convert.ToBoolean(r["IsMercantileHoliday"])
                });
            }

            // Table 7: Manager Team Scope (Only returned if user manages a team or has manager approvals permission)
            var t7 = ds.Tables[7];
            if (t7.Rows.Count > 0)
            {
                var r = t7.Rows[0];
                var directReports = r["DirectReportsCount"] != DBNull.Value ? Convert.ToInt32(r["DirectReportsCount"]) : 0;
                if (isManager || directReports > 0)
                {
                    result.ManagerScope = new DashboardManagerScopeDTO
                    {
                        DirectReportsCount = directReports,
                        PendingLeaveApprovalsCount = r["PendingLeaveApprovalsCount"] != DBNull.Value ? Convert.ToInt32(r["PendingLeaveApprovalsCount"]) : 0,
                        PendingAttendanceCorrectionsCount = r["PendingAttendanceCorrectionsCount"] != DBNull.Value ? Convert.ToInt32(r["PendingAttendanceCorrectionsCount"]) : 0,
                        TeamOnLeaveTodayCount = r["TeamOnLeaveTodayCount"] != DBNull.Value ? Convert.ToInt32(r["TeamOnLeaveTodayCount"]) : 0,
                        TeamPresentTodayCount = r["TeamPresentTodayCount"] != DBNull.Value ? Convert.ToInt32(r["TeamPresentTodayCount"]) : 0,
                        TeamAbsentTodayCount = r["TeamAbsentTodayCount"] != DBNull.Value ? Convert.ToInt32(r["TeamAbsentTodayCount"]) : 0,
                        TeamLateTodayCount = r["TeamLateTodayCount"] != DBNull.Value ? Convert.ToInt32(r["TeamLateTodayCount"]) : 0
                    };
                }
            }

            // Table 8: HR Organization Scope (Only returned if user has HR permissions)
            if (isHR)
            {
                var t8 = ds.Tables[8];
                if (t8.Rows.Count > 0)
                {
                    var r = t8.Rows[0];
                    result.HRScope = new DashboardHRScopeDTO
                    {
                        TotalActiveEmployees = r["TotalActiveEmployees"] != DBNull.Value ? Convert.ToInt32(r["TotalActiveEmployees"]) : 0,
                        NewHiresThisMonth = r["NewHiresThisMonth"] != DBNull.Value ? Convert.ToInt32(r["NewHiresThisMonth"]) : 0,
                        DepartmentCount = r["DepartmentCount"] != DBNull.Value ? Convert.ToInt32(r["DepartmentCount"]) : 0,
                        PendingHRLeaveApprovals = r["PendingHRLeaveApprovals"] != DBNull.Value ? Convert.ToInt32(r["PendingHRLeaveApprovals"]) : 0,
                        PendingHRCancellations = r["PendingHRCancellations"] != DBNull.Value ? Convert.ToInt32(r["PendingHRCancellations"]) : 0,
                        PendingHRAttendanceCorrections = r["PendingHRAttendanceCorrections"] != DBNull.Value ? Convert.ToInt32(r["PendingHRAttendanceCorrections"]) : 0,
                        OrgOnLeaveToday = r["OrgOnLeaveToday"] != DBNull.Value ? Convert.ToInt32(r["OrgOnLeaveToday"]) : 0,
                        MissingShiftAssignments = r["MissingShiftAssignments"] != DBNull.Value ? Convert.ToInt32(r["MissingShiftAssignments"]) : 0,
                        TodayAttendanceExceptions = r["TodayAttendanceExceptions"] != DBNull.Value ? Convert.ToInt32(r["TodayAttendanceExceptions"]) : 0
                    };
                }
            }

            // Table 9: Payroll Scope (Metadata and Counts ONLY - NEVER SALARY AMOUNTS!)
            if (isPayroll)
            {
                var t9 = ds.Tables[9];
                if (t9.Rows.Count > 0)
                {
                    var r = t9.Rows[0];
                    result.PayrollScope = new DashboardPayrollScopeDTO
                    {
                        PayrollPeriodID = r["PayrollPeriodID"] != DBNull.Value ? Convert.ToInt32(r["PayrollPeriodID"]) : null,
                        PeriodCode = r["PeriodCode"] != DBNull.Value ? r["PeriodCode"].ToString() : null,
                        PeriodName = r["PeriodName"] != DBNull.Value ? r["PeriodName"].ToString() : null,
                        PayrollYear = r["PayrollYear"] != DBNull.Value ? Convert.ToInt32(r["PayrollYear"]) : null,
                        PayrollMonth = r["PayrollMonth"] != DBNull.Value ? Convert.ToInt32(r["PayrollMonth"]) : null,
                        StartDate = r["StartDate"] != DBNull.Value ? Convert.ToDateTime(r["StartDate"]).ToString("yyyy-MM-dd") : null,
                        EndDate = r["EndDate"] != DBNull.Value ? Convert.ToDateTime(r["EndDate"]).ToString("yyyy-MM-dd") : null,
                        PeriodStatus = r["PeriodStatus"] != DBNull.Value ? r["PeriodStatus"].ToString() : null,
                        ActiveEmployeesCount = r["ActiveEmployeesCount"] != DBNull.Value ? Convert.ToInt32(r["ActiveEmployeesCount"]) : 0,
                        MissingSalaryConfigCount = r["MissingSalaryConfigCount"] != DBNull.Value ? Convert.ToInt32(r["MissingSalaryConfigCount"]) : 0,
                        DraftRecordsCount = r["DraftRecordsCount"] != DBNull.Value ? Convert.ToInt32(r["DraftRecordsCount"]) : 0,
                        CalculatedRecordsCount = r["CalculatedRecordsCount"] != DBNull.Value ? Convert.ToInt32(r["CalculatedRecordsCount"]) : 0,
                        FinalizedRecordsCount = r["FinalizedRecordsCount"] != DBNull.Value ? Convert.ToInt32(r["FinalizedRecordsCount"]) : 0,
                        ValidationErrorsCount = r["ValidationErrorsCount"] != DBNull.Value ? Convert.ToInt32(r["ValidationErrorsCount"]) : 0
                    };
                }
            }

            // Table 10: Administration & Security Operational Scope (Only returned if user has Admin/Security permissions)
            if (isAdmin)
            {
                var t10 = ds.Tables[10];
                if (t10.Rows.Count > 0)
                {
                    var r = t10.Rows[0];
                    result.AdminScope = new DashboardAdminScopeDTO
                    {
                        TotalUsersCount = r["TotalUsersCount"] != DBNull.Value ? Convert.ToInt32(r["TotalUsersCount"]) : 0,
                        ActiveUsersCount = r["ActiveUsersCount"] != DBNull.Value ? Convert.ToInt32(r["ActiveUsersCount"]) : 0,
                        LockedUsersCount = r["LockedUsersCount"] != DBNull.Value ? Convert.ToInt32(r["LockedUsersCount"]) : 0,
                        FailedLoginsLast24Hours = r["FailedLoginsLast24Hours"] != DBNull.Value ? Convert.ToInt32(r["FailedLoginsLast24Hours"]) : 0,
                        NotificationOutboxPendingCount = r["NotificationOutboxPendingCount"] != DBNull.Value ? Convert.ToInt32(r["NotificationOutboxPendingCount"]) : 0,
                        NotificationOutboxFailedCount = r["NotificationOutboxFailedCount"] != DBNull.Value ? Convert.ToInt32(r["NotificationOutboxFailedCount"]) : 0,
                        RecentAuditEventsCount = r["RecentAuditEventsCount"] != DBNull.Value ? Convert.ToInt32(r["RecentAuditEventsCount"]) : 0
                    };
                }
            }

            // Birthdays are a separate role/user permission from the dashboard itself.
            if (_apiHelper.AccessValidate(1010, HttpContext))
            {
                try
                {
                    var bdayTable = _dba.GetData("[dbo].[GetUpcomingEmployeeBirthdays]", new[]
                    {
                        new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = actingUserId },
                        new SqlParameter("@DaysAhead", SqlDbType.Int) { Value = 30 }
                    });

                    if (bdayTable != null)
                    {
                        foreach (DataRow r in bdayTable.Rows)
                        {
                            result.UpcomingBirthdays.Add(new DashboardUpcomingBirthdayDTO
                            {
                                EmployeeNumber = r["EmployeeNumber"] != DBNull.Value ? r["EmployeeNumber"].ToString() : null,
                                DisplayName = r["DisplayName"]?.ToString() ?? "Employee",
                                DepartmentName = r["DepartmentName"] != DBNull.Value ? r["DepartmentName"].ToString() : null,
                                DesignationName = r["DesignationName"] != DBNull.Value ? r["DesignationName"].ToString() : null,
                                BirthdayMonth = r["BirthdayMonth"] != DBNull.Value ? Convert.ToInt32(r["BirthdayMonth"]) : 1,
                                BirthdayDay = r["BirthdayDay"] != DBNull.Value ? Convert.ToInt32(r["BirthdayDay"]) : 1,
                                TurningAge = r.Table.Columns.Contains("TurningAge") && r["TurningAge"] != DBNull.Value ? Convert.ToInt32(r["TurningAge"]) : null,
                                NextBirthdayDate = r["NextBirthdayDate"]?.ToString() ?? "",
                                DaysUntilBirthday = r["DaysUntilBirthday"] != DBNull.Value ? Convert.ToInt32(r["DaysUntilBirthday"]) : 0,
                                IsToday = r["IsToday"] != DBNull.Value && Convert.ToBoolean(r["IsToday"]),
                                IsCurrentUser = r["IsCurrentUser"] != DBNull.Value && Convert.ToBoolean(r["IsCurrentUser"])
                            });
                        }
                    }
                }
                catch (Exception bdayEx)
                {
                    _logger?.LogWarning(bdayEx, "Non-blocking failure loading upcoming birthdays.");
                }
            }

            // Retrieve unread notification count
            if (_notificationService != null)
            {
                try
                {
                    result.UnreadNotificationCount = await _notificationService.GetUnreadCountAsync(actingUserId);
                }
                catch
                {
                    // Non-blocking fallback
                    result.UnreadNotificationCount = 0;
                }
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error executing GetDashboardData");
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "An error occurred while loading dashboard data." });
        }
    }
}

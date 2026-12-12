// Provides type definitions and API client methods for dashboard data.
import { getApiBaseUrl } from "@/app/login/action";

export interface DashboardEmployeeContext {
  employeeNumber?: string | null;
  displayName: string;
  departmentName?: string | null;
  designationName?: string | null;
  hireDate?: string | null;
  shift?: DashboardShift | null;
  todayAttendance?: DashboardTodayAttendance | null;
}

export interface DashboardShift {
  shiftID: number;
  shiftCode: string;
  shiftName: string;
  startTime: string;
  endTime: string;
  breakDurationMinutes: number;
  lateGraceMinutes: number;
}

export interface DashboardTodayAttendance {
  attendanceRecordID?: number | null;
  attendanceDate?: string | null;
  firstCheckIn?: string | null;
  lastCheckOut?: string | null;
  workedMinutes: number;
  lateMinutes: number;
  earlyDepartureMinutes: number;
  overtimeMinutes: number;
  attendanceStatus: string;
}

export interface DashboardAttendanceSummary {
  presentDays: number;
  halfDays: number;
  absentDays: number;
  onLeaveDays: number;
  holidayDays: number;
  totalLateMinutes: number;
  totalWorkedMinutes: number;
  totalOvertimeMinutes: number;
}

export interface DashboardLeaveBalance {
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  allocatedDays: number;
  carriedDays: number;
  usedDays: number;
  pendingDays: number;
  adjustedDays: number;
  remainingDays: number;
}

export interface DashboardLeaveCounts {
  pendingCount: number;
  approvedCount: number;
  rejectedCount: number;
  cancelledCount: number;
  totalCount: number;
}

export interface DashboardRecentLeave {
  leaveRequestID: number;
  requestNumber: string;
  leaveTypeName: string;
  startDate: string;
  endDate: string;
  requestedDays: number;
  isHalfDay: boolean;
  halfDayPeriod?: string | null;
  requestStatus: string;
  submittedDate?: string | null;
}

export interface DashboardUpcomingLeave {
  leaveRequestID: number;
  requestNumber: string;
  leaveTypeName: string;
  startDate: string;
  endDate: string;
  requestedDays: number;
  isHalfDay: boolean;
}

export interface DashboardHoliday {
  holidayID: number;
  holidayCode: string;
  holidayName: string;
  holidayDate: string;
  holidayType: string;
  isHalfDay: boolean;
  halfDayPeriod?: string | null;
  isPublicHoliday: boolean;
  isBankHoliday: boolean;
  isMercantileHoliday: boolean;
}

export interface DashboardManagerScope {
  directReportsCount: number;
  pendingLeaveApprovalsCount: number;
  pendingAttendanceCorrectionsCount: number;
  teamOnLeaveTodayCount: number;
  teamPresentTodayCount: number;
  teamAbsentTodayCount: number;
  teamLateTodayCount: number;
}

export interface DashboardHRScope {
  totalActiveEmployees: number;
  newHiresThisMonth: number;
  departmentCount: number;
  pendingHRLeaveApprovals: number;
  pendingHRCancellations: number;
  pendingHRAttendanceCorrections: number;
  orgOnLeaveToday: number;
  missingShiftAssignments: number;
  todayAttendanceExceptions: number;
}

export interface DashboardPayrollScope {
  payrollPeriodID?: number | null;
  periodCode?: string | null;
  periodName?: string | null;
  payrollYear?: number | null;
  payrollMonth?: number | null;
  startDate?: string | null;
  endDate?: string | null;
  periodStatus?: string | null;
  activeEmployeesCount: number;
  missingSalaryConfigCount: number;
  draftRecordsCount: number;
  calculatedRecordsCount: number;
  finalizedRecordsCount: number;
  validationErrorsCount: number;
}

export interface DashboardAdminScope {
  totalUsersCount: number;
  activeUsersCount: number;
  lockedUsersCount: number;
  failedLoginsLast24Hours: number;
  notificationOutboxPendingCount: number;
  notificationOutboxFailedCount: number;
  recentAuditEventsCount: number;
}

export interface DashboardUpcomingBirthday {
  employeeNumber?: string | null;
  displayName: string;
  departmentName?: string | null;
  designationName?: string | null;
  birthdayMonth: number;
  birthdayDay: number;
  turningAge?: number | null;
  nextBirthdayDate: string;
  daysUntilBirthday: number;
  isToday: boolean;
  isCurrentUser: boolean;
}

export interface DashboardDataResponse {
  employeeContext: DashboardEmployeeContext | null;
  monthlyAttendance: DashboardAttendanceSummary | null;
  leaveBalances: DashboardLeaveBalance[];
  leaveCounts: DashboardLeaveCounts;
  recentLeaveRequests: DashboardRecentLeave[];
  upcomingApprovedLeave: DashboardUpcomingLeave[];
  upcomingHolidays: DashboardHoliday[];
  upcomingBirthdays?: DashboardUpcomingBirthday[];
  unreadNotificationCount: number;
  managerScope: DashboardManagerScope | null;
  hrScope: DashboardHRScope | null;
  payrollScope: DashboardPayrollScope | null;
  adminScope: DashboardAdminScope | null;
}

// Fetches the full dashboard data tailored to the authenticated user's permissions and scope.
export async function getDashboardData(): Promise<DashboardDataResponse> {
  const base = getApiBaseUrl();
  const res = await fetch(`${base}/api/Dashboard/GetDashboardData`, {
    method: "GET",
    credentials: "include",
    headers: {
      "Content-Type": "application/json",
    },
  });

  if (!res.ok) {
    if (res.status === 401) {
      throw new Error("Authentication required to view dashboard.");
    }
    if (res.status === 403) {
      throw new Error("You do not have permission to view the dashboard.");
    }
    throw new Error("Failed to load dashboard data. Please try again later.");
  }

  const json = await res.json();
  return json as DashboardDataResponse;
}

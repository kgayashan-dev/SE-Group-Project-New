"use client";
// Renders the role-scoped dashboard page and coordinates its data-loading, widgets, and user actions.

import { useEffect, useState, useCallback } from "react";
import Link from "next/link";
import {
  Users,
  ShieldCheck,
  CheckCircle2,
  Clock,
  CalendarPlus,
  FileCheck2,
  Building2,
  CalendarRange,
  ArrowRight,
  Shield,
  FileText,
  FolderKey,
  Briefcase,
  AlertTriangle,
  AlertCircle,
  CreditCard,
  DollarSign,
  Activity,
  Layers,
  Sparkles,
  RefreshCw,
} from "lucide-react";
import StatCard from "@/components/StatCard";
import { getStoredUser, getUserRole, UserProfile } from "@/utils/auth";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import { usePermissions } from "@/Contexts/PermissionContext";
import { useUser } from "@/Contexts/UserContext";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import DashboardHolidayCalendar from "@/components/DashboardHolidayCalendar";
import DashboardBirthdayPopover from "@/components/DashboardBirthdayPopover";
import { formatQuantity, formatDays, formatHours } from "@/utils/formatters";
import {
  getDashboardData,
  DashboardDataResponse,
  DashboardLeaveBalance,
  DashboardRecentLeave,
  DashboardUpcomingLeave,
  DashboardHoliday,
} from "@/utils/dashboard";
/** Renders the dashboard page interface and coordinates its page-level state and interactions. */
export default function DashboardPage() {
  const [user, setUser] = useState<UserProfile | null>(() => getStoredUser());
  const [currentTime, setCurrentTime] = useState<string>(() =>
    new Date().toLocaleTimeString("en-US", {
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
    }),
  );

  const [dashboardData, setDashboardData] = useState<DashboardDataResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const { hasPermission } = usePermissions();
  const { user: verifiedUser } = useUser();

  const detectedRole = verifiedUser?.roleDisplayName || verifiedUser?.roleName || user?.roleName || getUserRole(user?.userName || "");
  const designation = verifiedUser ? verifiedUser.designation?.trim() : user?.designation?.trim();

  const fetchData = useCallback(async () => {
    setLoading(true);
    setError(null);
    const stored = getStoredUser();
    if (stored) setUser(stored);

    try {
      const data = await getDashboardData();
      setDashboardData(data);
    } catch (err: unknown) {
      const message = err instanceof Error ? err.message : "Failed to load dashboard data.";
      setError(message);
    } finally {
      setLoading(false);
    }
  }, []);


  // Auto-refresh dashboard data and update current time every second
  useEffect(() => {
    let ignore = false;
    /** Runs the load logic used by this page. */
    const load = async () => {
      if (!ignore) {
        await fetchData();
      }
    };
    void load();

    const timer = setInterval(() => {
      if (!ignore) {
        setCurrentTime(
          new Date().toLocaleTimeString("en-US", {
            hour: "2-digit",
            minute: "2-digit",
            second: "2-digit",
          }),
        );
      }
    }, 1000);

    return () => {
      ignore = true;
      clearInterval(timer);
    };
  }, [fetchData]);

  // Dynamic Dashboard Title & Subtitle based on active server scopes
  const getDashboardTitle = () => {
    if (dashboardData?.adminScope) return "Enterprise Administration & Operations Dashboard";
    if (dashboardData?.hrScope) return "HR Workforce Governance & Operations Dashboard";
    if (dashboardData?.managerScope && dashboardData.managerScope.directReportsCount > 0)
      return "Manager Leadership & Team Approvals Dashboard";
    if (dashboardData?.payrollScope) return "Payroll Operations & Readiness Dashboard";
    return "Employee Self-Service & Workspace Dashboard";
  };

  /** Chooses the dashboard subtitle that matches the signed-in user's role. */
  const getDashboardSubtitle = () => {
    if (dashboardData?.adminScope)
      return "System security, user governance, notification telemetry & operational audit metrics";
    if (dashboardData?.hrScope)
      return "Staff directory, organizational compliance, approval queues & shift rosters";
    if (dashboardData?.managerScope && dashboardData.managerScope.directReportsCount > 0)
      return "Team attendance tracking, pending approval queues & departmental leave calendar";
    if (dashboardData?.payrollScope)
      return "Active pay cycle status, employee readiness records & calculation validation";
    return "Personal leave entitlements, attendance registers, shift rosters & holiday calendar";
  };

  // Helper formatting for status badges
  const getStatusBadgeClass = (status: string) => {
    const s = (status || "").toUpperCase();
    if (s.includes("APPROVED") || s === "PRESENT")
      return "bg-emerald-50 text-emerald-700 border-emerald-200";
    if (s.includes("PENDING"))
      return "bg-amber-50 text-amber-700 border-amber-200";
    if (s.includes("REJECT") || s === "ABSENT" || s === "FAILED")
      return "bg-rose-50 text-rose-700 border-rose-200";
    if (s.includes("CANCEL"))
      return "bg-slate-100 text-slate-600 border-slate-200";
    if (s.includes("HALF"))
      return "bg-blue-50 text-blue-700 border-blue-200";
    return "bg-slate-50 text-slate-600 border-slate-200";
  };

  // Calculations for leave balances
  const balances = dashboardData?.leaveBalances || [];
  const totalRemainingDays = balances.reduce((sum, b) => sum + (Number(b.remainingDays) || 0), 0);
  const totalUsedDays = balances.reduce((sum, b) => sum + (Number(b.usedDays) || 0), 0);
  const totalPendingDays = balances.reduce((sum, b) => sum + (Number(b.pendingDays) || 0), 0);

  const empContext = dashboardData?.employeeContext;
  const shift = empContext?.shift;
  const todayAtt = empContext?.todayAttendance;
  const monthlyAtt = dashboardData?.monthlyAttendance;
  const managerScope = dashboardData?.managerScope;
  const hrScope = dashboardData?.hrScope;
  const payrollScope = dashboardData?.payrollScope;
  const adminScope = dashboardData?.adminScope;

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.DASHBOARD}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell className="gap-2.5 pb-8">
        {/* ── Top Dark Page Header ─────────────────────────────── */}
        <DarkPageHeader
          icon={<Activity className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["System", "Dashboard"]}
          pageTitle={getDashboardTitle()}
          description={getDashboardSubtitle()}
          onRefresh={fetchData}
          isRefreshing={loading}
          actions={
            <div className="flex items-center gap-2">
              {hasPermission(ACCESS_ID.DASHBOARD_BIRTHDAYS) && (
                <DashboardBirthdayPopover
                  birthdays={dashboardData?.upcomingBirthdays ?? []}
                  loading={loading && !dashboardData}
                />
              )}
              <span className="hidden sm:inline-flex items-center gap-1.5 px-2.5 py-1 rounded-md text-[11px] font-mono bg-slate-800 text-slate-300 border border-slate-700">
                <CheckCircle2 className="w-3 h-3 text-emerald-400" />
                {currentTime}
              </span>
              {designation && (
                <span
                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded-md text-[11px] font-semibold bg-slate-800 text-slate-200 border border-slate-700 max-w-24 sm:max-w-36 lg:max-w-48"
                  title={`Designation: ${designation}`}
                >
                  <Briefcase className="w-3 h-3 text-cyan-400 shrink-0" />
                  <span className="truncate">{designation}</span>
                </span>
              )}
              <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-md text-[11px] font-semibold bg-blue-900/60 text-blue-200 border border-blue-700/60 uppercase tracking-wide" title={`User role: ${detectedRole}`}>
                <Shield className="w-3 h-3 text-blue-400" />
                {detectedRole}
              </span>
            </div>
          }
        />

        {/* ── Error Banner if any ──────────────────────────────── */}
        {error && (
          <div className="bg-rose-50 border border-rose-200 text-rose-800 rounded-xl p-3 flex items-center justify-between shadow-xs">
            <div className="flex items-center gap-2 text-xs">
              <AlertCircle className="w-4 h-4 text-rose-600 shrink-0" />
              <span>{error}</span>
            </div>
            <button
              onClick={fetchData}
              className="inline-flex items-center gap-1 px-2.5 py-1 bg-white border border-rose-300 text-rose-700 rounded-md text-xs font-medium hover:bg-rose-50 transition-colors"
            >
              <RefreshCw className="w-3 h-3" />
              Retry
            </button>
          </div>
        )}

        {/* ── Important Role-Scoped Stat Cards Grid ────────────── */}
        <section
          aria-label="Important Dashboard Statistics"
          className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-2"
        >
          {loading && !dashboardData ? (
            Array.from({ length: 4 }).map((_, i) => (
              <div
                key={`stat-skeleton-${i}`}
                className="bg-white rounded-xl border border-slate-200 p-3 h-24 animate-pulse flex flex-col justify-between"
              >
                <div className="h-3 w-24 bg-slate-200 rounded" />
                <div className="h-6 w-16 bg-slate-200 rounded" />
                <div className="h-2.5 w-32 bg-slate-100 rounded" />
              </div>
            ))
          ) : adminScope ? (
            <>
              <StatCard
                title="System Users"
                value={adminScope.totalUsersCount}
                subtitle={`${adminScope.activeUsersCount} Active credentials`}
                icon={<Users className="w-4 h-4" />}
                trend="up"
                trendValue="Online"
                color="blue"
              />
              <StatCard
                title="Account Security"
                value={adminScope.lockedUsersCount}
                subtitle={`${adminScope.failedLoginsLast24Hours} Failed logins (24h)`}
                icon={<ShieldCheck className="w-4 h-4" />}
                trend={adminScope.lockedUsersCount > 0 ? "down" : "neutral"}
                trendValue={adminScope.lockedUsersCount > 0 ? "Locked" : "Secure"}
                color={adminScope.lockedUsersCount > 0 ? "amber" : "green"}
              />
              <StatCard
                title="Outbox Health"
                value={adminScope.notificationOutboxPendingCount}
                subtitle={`${adminScope.notificationOutboxFailedCount} Failed queue`}
                icon={<Activity className="w-4 h-4" />}
                trend={adminScope.notificationOutboxFailedCount > 0 ? "down" : "neutral"}
                trendValue="Outbox"
                color={adminScope.notificationOutboxFailedCount > 0 ? "red" : "purple"}
              />
              <StatCard
                title="Security Audit"
                value={adminScope.recentAuditEventsCount}
                subtitle="Events recorded (24h)"
                icon={<FileText className="w-4 h-4" />}
                trend="up"
                trendValue="Audited"
                color="amber"
              />
            </>
          ) : hrScope ? (
            <>
              <StatCard
                title="Active Workforce"
                value={hrScope.totalActiveEmployees}
                subtitle={`${hrScope.newHiresThisMonth} New hires this month`}
                icon={<Users className="w-4 h-4" />}
                trend="up"
                trendValue="Active"
                color="blue"
              />
              <StatCard
                title="HR Approval Queue"
                value={hrScope.pendingHRLeaveApprovals}
                subtitle={`${hrScope.pendingHRCancellations} Cancellations • ${hrScope.pendingHRAttendanceCorrections} Corrections`}
                icon={<FileCheck2 className="w-4 h-4" />}
                trend={hrScope.pendingHRLeaveApprovals > 0 ? "down" : "neutral"}
                trendValue="Action required"
                color="amber"
              />
              <StatCard
                title="On Leave Today"
                value={hrScope.orgOnLeaveToday}
                subtitle="Organization-wide leaves"
                icon={<CalendarRange className="w-4 h-4" />}
                trend="neutral"
                trendValue="Active leaves"
                color="purple"
              />
              <StatCard
                title="Roster Exceptions"
                value={hrScope.missingShiftAssignments}
                subtitle={`${hrScope.todayAttendanceExceptions} Attendance exceptions today`}
                icon={<AlertTriangle className="w-4 h-4" />}
                trend={hrScope.missingShiftAssignments > 0 ? "down" : "neutral"}
                trendValue={hrScope.missingShiftAssignments > 0 ? "Unassigned" : "Clean"}
                color={hrScope.missingShiftAssignments > 0 ? "red" : "green"}
              />
            </>
          ) : managerScope && managerScope.directReportsCount > 0 ? (
            <>
              <StatCard
                title="Managed Team Size"
                value={managerScope.directReportsCount}
                subtitle="Direct reporting staff"
                icon={<Users className="w-4 h-4" />}
                trend="up"
                trendValue="Direct team"
                color="blue"
              />
              <StatCard
                title="Pending Approvals"
                value={managerScope.pendingLeaveApprovalsCount}
                subtitle={`${managerScope.pendingAttendanceCorrectionsCount} Attendance corrections`}
                icon={<FileCheck2 className="w-4 h-4" />}
                trend={managerScope.pendingLeaveApprovalsCount > 0 ? "down" : "neutral"}
                trendValue="Needs review"
                color="amber"
              />
              <StatCard
                title="Team On Leave Today"
                value={managerScope.teamOnLeaveTodayCount}
                subtitle="Approved team absences"
                icon={<CalendarRange className="w-4 h-4" />}
                trend="neutral"
                trendValue="Today"
                color="purple"
              />
              <StatCard
                title="Team Present Today"
                value={managerScope.teamPresentTodayCount}
                subtitle={`${managerScope.teamAbsentTodayCount} Absent • ${managerScope.teamLateTodayCount} Late`}
                icon={<CheckCircle2 className="w-4 h-4" />}
                trend="up"
                trendValue="Checked in"
                color="green"
              />
            </>
          ) : payrollScope ? (
            <>
              <StatCard
                title="Active Pay Cycle"
                value={payrollScope.periodCode || "None"}
                subtitle={payrollScope.periodStatus ? `Status: ${payrollScope.periodStatus}` : "No open period"}
                icon={<Briefcase className="w-4 h-4" />}
                trend="neutral"
                trendValue="Pay cycle"
                color="blue"
              />
              <StatCard
                title="Eligible Staff"
                value={payrollScope.activeEmployeesCount}
                subtitle={`${payrollScope.missingSalaryConfigCount} Missing salary config`}
                icon={<Users className="w-4 h-4" />}
                trend={payrollScope.missingSalaryConfigCount > 0 ? "down" : "neutral"}
                trendValue="Staff"
                color={payrollScope.missingSalaryConfigCount > 0 ? "amber" : "green"}
              />
              <StatCard
                title="Calculated Records"
                value={payrollScope.calculatedRecordsCount}
                subtitle={`${payrollScope.draftRecordsCount} Draft • ${payrollScope.finalizedRecordsCount} Finalized`}
                icon={<CheckCircle2 className="w-4 h-4" />}
                trend="up"
                trendValue="Payroll"
                color="purple"
              />
              <StatCard
                title="Validation Issues"
                value={payrollScope.validationErrorsCount}
                subtitle="Unresolved error rules"
                icon={<AlertCircle className="w-4 h-4" />}
                trend={payrollScope.validationErrorsCount > 0 ? "down" : "neutral"}
                trendValue={payrollScope.validationErrorsCount > 0 ? "Errors" : "Valid"}
                color={payrollScope.validationErrorsCount > 0 ? "red" : "green"}
              />
            </>
          ) : (
            <>
              <StatCard
                title="Remaining Leave Days"
                value={formatQuantity(totalRemainingDays)}
                subtitle="Available across all leave types"
                icon={<Clock className="w-4 h-4" />}
                trend="up"
                trendValue="Balance"
                color="blue"
              />
              <StatCard
                title="Pending Requests"
                value={formatQuantity(totalPendingDays)}
                subtitle={`${dashboardData?.leaveCounts.pendingCount || 0} Applications pending`}
                icon={<FileText className="w-4 h-4" />}
                trend={totalPendingDays > 0 ? "down" : "neutral"}
                trendValue="In review"
                color="amber"
              />
              <StatCard
                title="Leaves Utilized"
                value={formatQuantity(totalUsedDays)}
                subtitle="Approved leave days taken"
                icon={<CheckCircle2 className="w-4 h-4" />}
                trend="neutral"
                trendValue="Used"
                color="green"
              />
              <StatCard
                title="Today Attendance"
                value={todayAtt?.attendanceStatus || "Not Recorded"}
                subtitle={
                  todayAtt?.firstCheckIn
                    ? `In: ${todayAtt.firstCheckIn}${todayAtt.lastCheckOut ? ` • Out: ${todayAtt.lastCheckOut}` : ""}`
                    : shift ? `Shift: ${shift.startTime} - ${shift.endTime}` : "No punch recorded"
                }
                icon={<CalendarRange className="w-4 h-4" />}
                trend="neutral"
                trendValue="Status"
                color="purple"
              />
            </>
          )}
        </section>

        {/* ── Dynamic Permitted Quick Actions ───────────────────── */}
        <section
          aria-labelledby="quick-actions-heading"
          className="bg-white rounded-xl border border-slate-200 shadow-xs p-2.5 sm:p-3"
        >
          <div className="flex items-center justify-between mb-2 pb-1.5 border-b border-slate-100">
            <h2
              id="quick-actions-heading"
              className="text-xs font-bold text-slate-800 uppercase tracking-wider flex items-center gap-1.5"
            >
              <Activity className="w-3.5 h-3.5 text-blue-600" />
              Quick Actions & Shortcuts
            </h2>
            <span className="text-[11px] text-slate-400 font-medium">
              Scoped to your authorized system features
            </span>
          </div>

          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-6 gap-2">
            {/* Standard Self-Service Shortcuts */}
            {hasPermission(ACCESS_ID.APPLY_LEAVE) && (
              <Link
                href="/main/leave/apply"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-blue-50 group-hover:bg-blue-100 flex items-center justify-center text-blue-600 transition-colors">
                  <CalendarPlus className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-blue-700 truncate w-full">
                  Apply Leave
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.APPLY_LEAVE) && (
              <Link
                href="/main/leave/my-requests"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-indigo-50 group-hover:bg-indigo-100 flex items-center justify-center text-indigo-600 transition-colors">
                  <FileText className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-indigo-700 truncate w-full">
                  My Requests
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.DAILY_ATTENDANCE) && (
              <Link
                href="/main/attendance/daily"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-emerald-50 group-hover:bg-emerald-100 flex items-center justify-center text-emerald-600 transition-colors">
                  <Clock className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-emerald-700 truncate w-full">
                  Daily Attendance
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.MY_ATTENDANCE_CORRECTIONS) && (
              <Link
                href="/main/attendance/my-corrections"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-cyan-50 group-hover:bg-cyan-100 flex items-center justify-center text-cyan-600 transition-colors">
                  <CheckCircle2 className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-cyan-700 truncate w-full">
                  Corrections
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.SALARY_SLIPS) && (
              <Link
                href="/main/payroll/payslips"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-purple-50 group-hover:bg-purple-100 flex items-center justify-center text-purple-600 transition-colors">
                  <CreditCard className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-purple-700 truncate w-full">
                  My Payslips
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.REPORTS_MY) && (
              <Link
                href="/main/my-reports"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-sky-50 group-hover:bg-sky-100 flex items-center justify-center text-sky-600 transition-colors">
                  <Layers className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-sky-700 truncate w-full">
                  My Reports
                </span>
              </Link>
            )}

            {/* Manager Shortcuts */}
            {hasPermission(ACCESS_ID.MANAGER_LEAVE_APPROVALS) && (
              <Link
                href="/main/leave/manager-approvals"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-amber-200 bg-amber-50/40 hover:bg-amber-100/60 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-amber-100 flex items-center justify-center text-amber-700">
                  <FileCheck2 className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-amber-900 truncate w-full flex items-center justify-center gap-1">
                  Manager Approvals
                  {(managerScope?.pendingLeaveApprovalsCount ?? 0) > 0 && (
                    <span className="w-2 h-2 rounded-full bg-amber-500" />
                  )}
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.ATTENDANCE_CORRECTION_APPROVALS) && (
              <Link
                href="/main/attendance/correction-approvals"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-amber-200 hover:bg-amber-50/40 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-amber-50 group-hover:bg-amber-100 flex items-center justify-center text-amber-600 transition-colors">
                  <CheckCircle2 className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-amber-800 truncate w-full">
                  Team Corrections
                </span>
              </Link>
            )}

            {/* HR Shortcuts */}
            {hasPermission(ACCESS_ID.HR_LEAVE_APPROVALS) && (
              <Link
                href="/main/leave/hr-approvals"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-purple-200 bg-purple-50/40 hover:bg-purple-100/60 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-purple-100 flex items-center justify-center text-purple-700">
                  <FileCheck2 className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-purple-900 truncate w-full flex items-center justify-center gap-1">
                  HR Approvals
                  {(hrScope?.pendingHRLeaveApprovals ?? 0) > 0 && (
                    <span className="w-2 h-2 rounded-full bg-purple-500" />
                  )}
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.EMPLOYEES) && (
              <Link
                href="/main/hr/employees"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-blue-50 group-hover:bg-blue-100 flex items-center justify-center text-blue-600 transition-colors">
                  <Users className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-blue-700 truncate w-full">
                  Staff Directory
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.SHIFT_ASSIGNMENTS) && (
              <Link
                href="/main/hr/shift-assignments"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-teal-50 group-hover:bg-teal-100 flex items-center justify-center text-teal-600 transition-colors">
                  <CalendarRange className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-teal-700 truncate w-full">
                  Shift Assignments
                </span>
              </Link>
            )}

            {/* Payroll Shortcuts */}
            {hasPermission(ACCESS_ID.PAYROLL_PROCESSING) && (
              <Link
                href="/main/payroll/process"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-emerald-200 hover:bg-emerald-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-emerald-50 group-hover:bg-emerald-100 flex items-center justify-center text-emerald-600 transition-colors">
                  <DollarSign className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-emerald-700 truncate w-full">
                  Payroll Processing
                </span>
              </Link>
            )}

            {/* Admin Shortcuts */}
            {hasPermission(ACCESS_ID.USER_MANAGEMENT) && (
              <Link
                href="/main/users"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-blue-200 hover:bg-blue-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-blue-50 group-hover:bg-blue-100 flex items-center justify-center text-blue-600 transition-colors">
                  <Users className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-blue-700 truncate w-full">
                  Users Directory
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.ROLE_ACCESS) && (
              <Link
                href="/main/admin/role-access"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-indigo-200 hover:bg-indigo-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-indigo-50 group-hover:bg-indigo-100 flex items-center justify-center text-indigo-600 transition-colors">
                  <FolderKey className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-indigo-700 truncate w-full">
                  Role Permissions
                </span>
              </Link>
            )}

            {hasPermission(ACCESS_ID.AUDIT_TRAIL) && (
              <Link
                href="/main/audit"
                className="flex flex-col items-center gap-1.5 p-2 rounded-lg border border-slate-100 hover:border-amber-200 hover:bg-amber-50/50 transition-all text-center group"
              >
                <div className="w-8 h-8 rounded-lg bg-amber-50 group-hover:bg-amber-100 flex items-center justify-center text-amber-600 transition-colors">
                  <ShieldCheck className="w-4 h-4" />
                </div>
                <span className="text-[11px] font-semibold text-slate-700 group-hover:text-amber-700 truncate w-full">
                  Security Audit
                </span>
              </Link>
            )}
          </div>
        </section>

        {/* ── Main 2-Column Responsive Layout ─────────────────── */}
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-3">
          {/* ════ LEFT COLUMN: Main Operations & Personal Status (7/12) ════ */}
          <div className="lg:col-span-7 flex flex-col gap-3">
            {/* 1. Shift & Today's Attendance Overview */}
            <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
              <div className="flex items-center justify-between mb-2.5 pb-2 border-b border-slate-100">
                <div className="flex items-center gap-2">
                  <div className="w-7 h-7 rounded-lg bg-blue-50 flex items-center justify-center text-blue-600">
                    <Clock className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide">
                      Assigned Shift &amp; Today&apos;s Attendance
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      {empContext?.displayName || user?.fullName || "Employee"} •{" "}
                      {empContext?.departmentName || "General Staff"}
                    </p>
                  </div>
                </div>

                <span
                  className={`inline-flex items-center px-2 py-0.5 rounded text-[11px] font-semibold border ${getStatusBadgeClass(
                    todayAtt?.attendanceStatus || "NOT_RECORDED",
                  )}`}
                >
                  {todayAtt?.attendanceStatus || "NOT RECORDED"}
                </span>
              </div>

              <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 pt-1">
                <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                  <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                    Assigned Shift
                  </span>
                  <span className="text-xs font-semibold text-slate-800 block truncate">
                    {shift?.shiftName || "Standard General Shift"}
                  </span>
                  <span className="text-[10px] text-slate-500 font-mono">
                    {shift ? `${shift.startTime} - ${shift.endTime}` : "08:30 - 17:00"}
                  </span>
                </div>

                <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                  <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                    First Check-In
                  </span>
                  <span className="text-xs font-semibold text-slate-800 font-mono block">
                    {todayAtt?.firstCheckIn || "—"}
                  </span>
                  <span className="text-[10px] text-slate-500">
                    {todayAtt?.lateMinutes && todayAtt.lateMinutes > 0
                      ? `${todayAtt.lateMinutes}m late`
                      : "On schedule"}
                  </span>
                </div>

                <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                  <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                    Last Check-Out
                  </span>
                  <span className="text-xs font-semibold text-slate-800 font-mono block">
                    {todayAtt?.lastCheckOut || "—"}
                  </span>
                  <span className="text-[10px] text-slate-500">
                    {todayAtt?.earlyDepartureMinutes && todayAtt.earlyDepartureMinutes > 0
                      ? `${todayAtt.earlyDepartureMinutes}m early dep.`
                      : "Standard punch"}
                  </span>
                </div>

                <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                  <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                    Worked Hours
                  </span>
                  <span className="text-xs font-semibold text-slate-800 font-mono block">
                    {todayAtt?.workedMinutes
                      ? formatHours(todayAtt.workedMinutes / 60, "long")
                      : "0 hrs"}
                  </span>
                  <span className="text-[10px] text-slate-500">
                    {todayAtt?.overtimeMinutes && todayAtt.overtimeMinutes > 0
                      ? `+${formatHours(todayAtt.overtimeMinutes / 60, "short")} OT`
                      : "Standard hours"}
                  </span>
                </div>
              </div>
            </div>

            {/* 2. Leave Entitlements & Balance Breakdown */}
            <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
              <div className="flex items-center justify-between mb-2 pb-2 border-b border-slate-100">
                <div className="flex items-center gap-2">
                  <div className="w-7 h-7 rounded-lg bg-emerald-50 flex items-center justify-center text-emerald-600">
                    <CalendarPlus className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide">
                      Leave Balances & Entitlements
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Annual baseline quota reserves for current calendar year
                    </p>
                  </div>
                </div>

                {hasPermission(ACCESS_ID.APPLY_LEAVE) && (
                  <Link
                    href="/main/leave/apply"
                    className="inline-flex items-center gap-1 text-[11px] font-semibold text-blue-600 hover:text-blue-700 transition-colors"
                  >
                    Apply Now
                    <ArrowRight className="w-3 h-3" />
                  </Link>
                )}
              </div>

              {balances.length === 0 ? (
                <div className="py-6 text-center text-slate-400 text-xs">
                  No leave quotas allocated for current year.
                </div>
              ) : (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 pt-1">
                  {balances.map((b: DashboardLeaveBalance) => {
                    const percentUsed =
                      b.allocatedDays > 0
                        ? Math.min(100, Math.round((b.usedDays / b.allocatedDays) * 100))
                        : 0;

                    return (
                      <div
                        key={b.leaveTypeID}
                        className="p-2.5 rounded-lg border border-slate-100 bg-slate-50/50 hover:bg-slate-50 transition-colors"
                      >
                        <div className="flex items-center justify-between mb-1.5">
                          <span className="text-xs font-bold text-slate-800 truncate">
                            {b.leaveTypeName}
                          </span>
                          <span className="text-xs font-mono font-bold text-blue-700 bg-blue-50 px-2 py-0.5 rounded border border-blue-200">
                            {formatDays(b.remainingDays)} left
                          </span>
                        </div>

                        {/* Progress Bar */}
                        <div className="w-full bg-slate-200 h-1.5 rounded-full overflow-hidden mb-1.5">
                          <div
                            className={`h-full transition-all duration-300 ${
                              percentUsed > 80
                                ? "bg-rose-500"
                                : percentUsed > 50
                                ? "bg-amber-500"
                                : "bg-emerald-500"
                            }`}
                            style={{ width: `${percentUsed}%` }}
                          />
                        </div>

                        <div className="flex items-center justify-between text-[10px] text-slate-500">
                          <span>Allocated: {formatDays(b.allocatedDays)}</span>
                          <span>Used: {formatDays(b.usedDays)}</span>
                          {b.pendingDays > 0 && (
                            <span className="text-amber-600 font-semibold">
                              Pending: {formatDays(b.pendingDays)}
                            </span>
                          )}
                        </div>
                      </div>
                    );
                  })}
                </div>
              )}
            </div>

            {/* 3. Role-Scoped Overview Panel (Manager / HR / Payroll / Admin) */}
            {adminScope ? (
              <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
                <div className="flex items-center justify-between mb-2.5 pb-2 border-b border-slate-100">
                  <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                    <ShieldCheck className="w-4 h-4 text-indigo-600" />
                    Security & System Operations Telemetry
                  </h3>
                  <Link
                    href="/main/audit"
                    className="text-[11px] font-semibold text-blue-600 hover:text-blue-700 inline-flex items-center gap-1"
                  >
                    View Audit Logs <ArrowRight className="w-3 h-3" />
                  </Link>
                </div>

                <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Active Credentials
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {adminScope.activeUsersCount} / {adminScope.totalUsersCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Registered users</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Outbox Queue
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {adminScope.notificationOutboxPendingCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Pending / Deferred</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Security Audit (24h)
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {adminScope.recentAuditEventsCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Logged actions</span>
                  </div>
                </div>
              </div>
            ) : hrScope ? (
              <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
                <div className="flex items-center justify-between mb-2.5 pb-2 border-b border-slate-100">
                  <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                    <Building2 className="w-4 h-4 text-purple-600" />
                    Human Resources Governance Overview
                  </h3>
                  <Link
                    href="/main/leave/hr-approvals"
                    className="text-[11px] font-semibold text-purple-600 hover:text-purple-700 inline-flex items-center gap-1"
                  >
                    Open HR Queue <ArrowRight className="w-3 h-3" />
                  </Link>
                </div>

                <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Pending HR Approvals
                    </span>
                    <span className="text-sm font-bold text-purple-700">
                      {hrScope.pendingHRLeaveApprovals}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Awaiting review</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Roster Gaps
                    </span>
                    <span
                      className={`text-sm font-bold ${
                        hrScope.missingShiftAssignments > 0 ? "text-rose-600" : "text-emerald-600"
                      }`}
                    >
                      {hrScope.missingShiftAssignments}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Missing shift assignments</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      On Leave Today
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {hrScope.orgOnLeaveToday}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Staff on leave</span>
                  </div>
                </div>
              </div>
            ) : managerScope && managerScope.directReportsCount > 0 ? (
              <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
                <div className="flex items-center justify-between mb-2.5 pb-2 border-b border-slate-100">
                  <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                    <Users className="w-4 h-4 text-amber-600" />
                    Manager Team Approvals & Attendance
                  </h3>
                  <Link
                    href="/main/leave/manager-approvals"
                    className="text-[11px] font-semibold text-amber-700 hover:text-amber-800 inline-flex items-center gap-1"
                  >
                    Review Team <ArrowRight className="w-3 h-3" />
                  </Link>
                </div>

                <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
                  <div className="p-2.5 rounded-lg bg-amber-50/50 border border-amber-100">
                    <span className="text-[10px] uppercase font-bold text-amber-700 block mb-0.5">
                      Leave Approvals
                    </span>
                    <span className="text-sm font-bold text-amber-900">
                      {managerScope.pendingLeaveApprovalsCount}
                    </span>
                    <span className="text-[10px] text-amber-700 block">Pending review</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Corrections
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {managerScope.pendingAttendanceCorrectionsCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Pending review</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Team On Leave
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {managerScope.teamOnLeaveTodayCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Absent on leave</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Present Today
                    </span>
                    <span className="text-sm font-bold text-emerald-600">
                      {managerScope.teamPresentTodayCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">
                      {managerScope.teamLateTodayCount > 0 ? `${managerScope.teamLateTodayCount} late` : "On time"}
                    </span>
                  </div>
                </div>
              </div>
            ) : payrollScope ? (
              <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
                <div className="flex items-center justify-between mb-2.5 pb-2 border-b border-slate-100">
                  <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                    <Briefcase className="w-4 h-4 text-emerald-600" />
                    Payroll Readiness & Cycle Status
                  </h3>
                  <Link
                    href="/main/payroll/process"
                    className="text-[11px] font-semibold text-emerald-700 hover:text-emerald-800 inline-flex items-center gap-1"
                  >
                    Processing Engine <ArrowRight className="w-3 h-3" />
                  </Link>
                </div>

                <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Period Code
                    </span>
                    <span className="text-xs font-bold text-slate-800 block truncate">
                      {payrollScope.periodCode || "None Active"}
                    </span>
                    <span className="text-[10px] text-slate-500 block">
                      {payrollScope.periodStatus || "Draft"}
                    </span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Calculated
                    </span>
                    <span className="text-sm font-bold text-emerald-600">
                      {payrollScope.calculatedRecordsCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Ready records</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Salary Config
                    </span>
                    <span
                      className={`text-sm font-bold ${
                        payrollScope.missingSalaryConfigCount > 0 ? "text-amber-600" : "text-slate-800"
                      }`}
                    >
                      {payrollScope.missingSalaryConfigCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Missing config</span>
                  </div>

                  <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Validation
                    </span>
                    <span
                      className={`text-sm font-bold ${
                        payrollScope.validationErrorsCount > 0 ? "text-rose-600" : "text-emerald-600"
                      }`}
                    >
                      {payrollScope.validationErrorsCount}
                    </span>
                    <span className="text-[10px] text-slate-500 block">Errors detected</span>
                  </div>
                </div>
              </div>
            ) : null}

            {/* 4. Recent Leave Applications Table */}
            <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
              <div className="flex items-center justify-between mb-2 pb-2 border-b border-slate-100">
                <div className="flex items-center gap-2">
                  <div className="w-7 h-7 rounded-lg bg-blue-50 flex items-center justify-center text-blue-600">
                    <FileText className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide">
                      My Recent Leave Applications
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Last 5 submitted leave applications and current status
                    </p>
                  </div>
                </div>

                {hasPermission(ACCESS_ID.APPLY_LEAVE) && (
                  <Link
                    href="/main/leave/my-requests"
                    className="inline-flex items-center gap-1 text-[11px] font-semibold text-blue-600 hover:text-blue-700 transition-colors"
                  >
                    View All
                    <ArrowRight className="w-3 h-3" />
                  </Link>
                )}
              </div>

              {!dashboardData?.recentLeaveRequests || dashboardData.recentLeaveRequests.length === 0 ? (
                <div className="py-8 text-center text-slate-400 text-xs">
                  No recent leave requests found.
                </div>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-xs">
                    <thead>
                      <tr className="border-b border-slate-100 text-slate-400 text-[11px]">
                        <th className="py-1.5 font-medium">Request #</th>
                        <th className="py-1.5 font-medium">Type</th>
                        <th className="py-1.5 font-medium">Dates</th>
                        <th className="py-1.5 font-medium">Days</th>
                        <th className="py-1.5 font-medium">Status</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {dashboardData.recentLeaveRequests.map((r: DashboardRecentLeave) => (
                        <tr key={r.leaveRequestID} className="hover:bg-slate-50/60 transition-colors">
                          <td className="py-2 font-mono font-semibold text-slate-700">
                            {r.requestNumber}
                          </td>
                          <td className="py-2 text-slate-800 font-medium">
                            {r.leaveTypeName}
                            {r.isHalfDay && (
                              <span className="ml-1 text-[10px] text-blue-600 bg-blue-50 px-1 py-0.5 rounded font-mono">
                                {r.halfDayPeriod || "Half"}
                              </span>
                            )}
                          </td>
                          <td className="py-2 text-slate-600 font-mono text-[11px]">
                            {r.startDate === r.endDate ? r.startDate : `${r.startDate} → ${r.endDate}`}
                          </td>
                          <td className="py-2 text-slate-700 font-semibold font-mono">
                            {formatDays(r.requestedDays)}
                          </td>
                          <td className="py-2">
                            <span
                              className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-semibold border ${getStatusBadgeClass(
                                r.requestStatus,
                              )}`}
                            >
                              {r.requestStatus.replace(/_/g, " ")}
                            </span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          </div>

          {/* ════ RIGHT COLUMN: Scoped Calendar, Holidays & Attendance KPIs (5/12) ════ */}
          <div className="lg:col-span-5 flex flex-col gap-3">
            {/* 1. Reusable My Leave & Holiday Calendar Component */}
            <DashboardHolidayCalendar />

            {/* 2. Upcoming Approved Leave Widget */}
            <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
              <div className="flex items-center justify-between mb-2 pb-2 border-b border-slate-100">
                <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                  <CalendarRange className="w-4 h-4 text-emerald-600" />
                  Upcoming Approved Leave (Next 30 Days)
                </h3>
              </div>

              {!dashboardData?.upcomingApprovedLeave || dashboardData.upcomingApprovedLeave.length === 0 ? (
                <div className="py-5 text-center text-slate-400 text-xs">
                  No upcoming approved leaves in the next 30 days.
                </div>
              ) : (
                <div className="space-y-2 pt-1">
                  {dashboardData.upcomingApprovedLeave.map((u: DashboardUpcomingLeave) => (
                    <div
                      key={u.leaveRequestID}
                      className="p-2 rounded-lg bg-emerald-50/40 border border-emerald-100 flex items-center justify-between"
                    >
                      <div>
                        <span className="text-xs font-bold text-emerald-900 block">
                          {u.leaveTypeName}
                        </span>
                        <span className="text-[11px] font-mono text-emerald-700">
                          {u.startDate === u.endDate ? u.startDate : `${u.startDate} to ${u.endDate}`}
                        </span>
                      </div>
                      <span className="text-xs font-bold font-mono text-emerald-800 bg-emerald-100/80 px-2 py-0.5 rounded">
                        {formatDays(u.requestedDays, "short")}
                      </span>
                    </div>
                  ))}
                </div>
              )}
            </div>

            {/* 3. Upcoming Holidays Widget */}
            <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
              <div className="flex items-center justify-between mb-2 pb-2 border-b border-slate-100">
                <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                  <Sparkles className="w-4 h-4 text-amber-500" />
                  Upcoming Public & Mercantile Holidays
                </h3>
                {hasPermission(ACCESS_ID.HOLIDAYS) && (
                  <Link
                    href="/main/hr/holidays"
                    className="text-[11px] font-semibold text-blue-600 hover:text-blue-700 inline-flex items-center gap-1"
                  >
                    All Holidays <ArrowRight className="w-3 h-3" />
                  </Link>
                )}
              </div>

              {!dashboardData?.upcomingHolidays || dashboardData.upcomingHolidays.length === 0 ? (
                <div className="py-5 text-center text-slate-400 text-xs">
                  No upcoming holidays scheduled.
                </div>
              ) : (
                <div className="space-y-1.5 pt-0.5">
                  {dashboardData.upcomingHolidays.map((h: DashboardHoliday) => (
                    <div
                      key={h.holidayID}
                      className="p-2 rounded-lg bg-slate-50/70 border border-slate-100 flex items-center justify-between hover:bg-slate-50 transition-colors"
                    >
                      <div className="min-w-0 pr-2">
                        <span className="text-xs font-bold text-slate-800 block truncate">
                          {h.holidayName}
                        </span>
                        <span className="text-[11px] font-mono text-slate-500">
                          {h.holidayDate}
                        </span>
                      </div>
                      <span className="text-[10px] font-semibold text-amber-800 bg-amber-50 border border-amber-200 px-2 py-0.5 rounded shrink-0">
                        {h.holidayType || "PUBLIC"}
                      </span>
                    </div>
                  ))}
                </div>
              )}
            </div>

            {/* 4. Current Month Attendance Summary Card */}
            {monthlyAtt && (
              <div className="bg-white rounded-xl border border-slate-200 shadow-xs p-3.5">
                <div className="flex items-center justify-between mb-2 pb-2 border-b border-slate-100">
                  <h3 className="text-xs font-bold text-slate-800 uppercase tracking-wide flex items-center gap-1.5">
                    <Activity className="w-4 h-4 text-blue-600" />
                    Month Attendance Register (MTD)
                  </h3>
                </div>

                <div className="grid grid-cols-3 gap-2 pt-1 text-center">
                  <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Present
                    </span>
                    <span className="text-sm font-bold text-emerald-600">
                      {monthlyAtt.presentDays}
                    </span>
                  </div>

                  <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      On Leave
                    </span>
                    <span className="text-sm font-bold text-blue-600">
                      {monthlyAtt.onLeaveDays}
                    </span>
                  </div>

                  <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Absent
                    </span>
                    <span
                      className={`text-sm font-bold ${
                        monthlyAtt.absentDays > 0 ? "text-rose-600" : "text-slate-700"
                      }`}
                    >
                      {monthlyAtt.absentDays}
                    </span>
                  </div>

                  <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Holidays
                    </span>
                    <span className="text-sm font-bold text-amber-600">
                      {monthlyAtt.holidayDays}
                    </span>
                  </div>

                  <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Late (Mins)
                    </span>
                    <span
                      className={`text-sm font-bold ${
                        monthlyAtt.totalLateMinutes > 0 ? "text-amber-600" : "text-slate-700"
                      }`}
                    >
                      {monthlyAtt.totalLateMinutes}m
                    </span>
                  </div>

                  <div className="p-2 rounded-lg bg-slate-50 border border-slate-100">
                    <span className="text-[10px] uppercase font-bold text-slate-400 block mb-0.5">
                      Hours Worked
                    </span>
                    <span className="text-sm font-bold text-slate-800">
                      {formatHours(Math.round(monthlyAtt.totalWorkedMinutes / 60), "short")}
                    </span>
                  </div>
                </div>
              </div>
            )}
          </div>
        </div>
      </PageShell>
    </AuthGuardAccess>
  );
}

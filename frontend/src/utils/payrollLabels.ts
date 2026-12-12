// utils/payrollLabels.ts
// Plain-language label translators for payroll policies, statuses, and validation codes.
// Keeps technical codes available for "View details" / diagnostics while presenting
// clear HR-friendly descriptions on primary screens.

export function getOvertimePolicyLabel(code?: string | null): string {
  switch ((code ?? "").toUpperCase().trim()) {
    case "BASIC_HOURLY":
      return "Basic salary hourly rate";
    case "GROSS_HOURLY":
      return "Gross salary hourly rate";
    case "FIXED_HOURLY_RATE":
      return "Fixed hourly rate";
    case "NONE":
      return "No overtime pay";
    default:
      return code ? code.replace(/_/g, " ").toLowerCase() : "Not configured";
  }
}

export function getUnpaidLeavePolicyLabel(code?: string | null): string {
  switch ((code ?? "").toUpperCase().trim()) {
    case "BASIC_FIXED_30_DAYS":
      return "Basic salary ÷ 30 days";
    case "BASIC_SCHEDULED_DAYS":
      return "Basic salary ÷ scheduled working days";
    case "BASIC_CALENDAR_DAYS":
      return "Basic salary ÷ calendar days";
    case "GROSS_SCHEDULED_DAYS":
      return "Gross salary ÷ scheduled working days";
    case "GROSS_CALENDAR_DAYS":
      return "Gross salary ÷ calendar days";
    case "NONE":
      return "No unpaid leave deduction";
    default:
      return code ? code.replace(/_/g, " ").toLowerCase() : "Not configured";
  }
}

export function getMissingAttendancePolicyLabel(code?: string | null): string {
  switch ((code ?? "").toUpperCase().trim()) {
    case "BLOCK_EMPLOYEE":
    case "BLOCK":
      return "Hold employee until attendance is recorded";
    case "BLOCK_BATCH":
      return "Stop calculation if any attendance is missing";
    case "DEDUCT_AS_ABSENT":
    case "MARK_ABSENT":
      return "Count missing days as absent";
    case "IGNORE_WITH_WARNING":
    case "WARN_FULL_ATTENDANCE":
      return "Calculate with a warning";
    default:
      return code ? code.replace(/_/g, " ").toLowerCase() : "Not configured";
  }
}

export function getRoundingMethodLabel(code?: string | null): string {
  switch ((code ?? "").toUpperCase().trim()) {
    case "AWAY_FROM_ZERO":
      return "Standard half-up rounding";
    case "HALF_UP":
      return "Round half up";
    case "TRUNCATE":
      return "Truncate decimals";
    case "FLOOR":
      return "Round down";
    case "CEILING":
      return "Round up";
    case "NEAREST":
      return "Round to nearest interval";
    case "NONE":
      return "No rounding";
    default:
      return code ? code.replace(/_/g, " ").toLowerCase() : "Standard";
  }
}

export interface PlainIssueGuidance {
  title: string;
  description: string;
  href?: string;
  linkLabel?: string;
}

export function getPayrollIssueGuidance(code?: string | null, fallbackMessage?: string | null): PlainIssueGuidance {
  const normalized = (code ?? "").toUpperCase().trim();
  switch (normalized) {
    case "MISSING_PAYROLL_SETTINGS":
      return {
        title: "No active payroll settings",
        description: fallbackMessage || "Create and activate a payroll settings configuration before calculating payroll.",
        href: "/main/payroll/settings",
        linkLabel: "Open Payroll Settings",
      };
    case "MISSING_OVERTIME_COMPONENT":
    case "INVALID_OVERTIME_COMPONENT":
      return {
        title: "Overtime pay component not configured",
        description: fallbackMessage || "Select an active Earning component for overtime in Payroll Settings.",
        href: "/main/payroll/settings",
        linkLabel: "Fix in Payroll Settings",
      };
    case "UNAPPROVED_OVERTIME":
    case "BLOCKED_UNAPPROVED_OVERTIME":
      return {
        title: "Unfinalized overtime requires attendance finalization",
        description:
          fallbackMessage ||
          "Overtime hours on unfinalized attendance records block payroll until attendance is finalized.",
        href: "/main/attendance/daily",
        linkLabel: "Finalize Attendance",
      };
    case "MISSING_UNPAID_LEAVE_COMPONENT":
    case "INVALID_UNPAID_LEAVE_COMPONENT":
      return {
        title: "Unpaid leave deduction component not configured",
        description: fallbackMessage || "Select an active Deduction component for unpaid leave in Payroll Settings.",
        href: "/main/payroll/settings",
        linkLabel: "Fix in Payroll Settings",
      };
    case "INVALID_STANDARD_HOURS":
      return {
        title: "Standard daily working hours missing",
        description: fallbackMessage || "Set a valid daily working-hours value in Payroll Settings.",
        href: "/main/payroll/settings",
        linkLabel: "Update Payroll Settings",
      };
    case "MISSING_SALARY_STRUCTURE":
    case "BLOCKED_MISSING_SALARY":
      return {
        title: "Employee salary not configured",
        description: fallbackMessage || "Assign an active basic salary for this employee.",
        href: "/main/payroll/employee-salaries",
        linkLabel: "Configure Employee Salaries",
      };
    case "MISSING_SHIFT":
    case "BLOCKED_MISSING_SHIFT":
      return {
        title: "No work shift assigned",
        description: fallbackMessage || "Assign a work shift to this employee for the payroll period.",
        href: "/main/hr/shift-assignments",
        linkLabel: "Assign Work Shifts",
      };
    case "MISSING_ATTENDANCE_BLOCK":
    case "BLOCKED_MISSING_ATTENDANCE":
    case "UNAPPROVED_ATTENDANCE_EXISTS":
      return {
        title: "Attendance not finalized",
        description: fallbackMessage || "Process and finalize daily attendance records for this period.",
        href: "/main/attendance/daily",
        linkLabel: "Review Daily Attendance",
      };
    case "PENDING_ATTENDANCE_CORRECTIONS":
    case "BLOCKED_PENDING_ATTENDANCE_CORRECTION":
      return {
        title: "Pending attendance corrections",
        description: fallbackMessage || "Approve or reject pending attendance correction requests first.",
        href: "/main/attendance/correction-approvals",
        linkLabel: "Review Correction Approvals",
      };
    case "PENDING_LEAVES":
    case "BLOCKED_PENDING_LEAVE":
      return {
        title: "Pending leave requests",
        description: fallbackMessage || "Approve or reject pending leave requests overlapping this period.",
        href: "/main/leave/hr-approvals",
        linkLabel: "Review Leave Approvals",
      };
    case "NEGATIVE_NET_SALARY":
      return {
        title: "Deductions exceed earnings",
        description: fallbackMessage || "Review assigned salary deductions or allowances for this employee.",
        href: "/main/payroll/employee-salaries",
        linkLabel: "Adjust Employee Salary",
      };
    default:
      return {
        title: normalized ? normalized.replace(/_/g, " ").toLowerCase().replace(/^\w/, (c) => c.toUpperCase()) : "Issue found",
        description: fallbackMessage || "Review the configuration and try again.",
      };
  }
}

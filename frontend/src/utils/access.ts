// Provides shared access helpers used by frontend features.
// utils/access.ts
// Finnect Digital Architecture: System Function / Menu Access IDs
// Grounded in dbo.GP_AccessList in the database.

export const ACCESS_ID = {
  // Module 1: Administration
  DASHBOARD: 1001,
  USER_MANAGEMENT: 1002,
  USER_ACCESS: 1003,
  ROLE_ACCESS: 1004,
  ASSIGN_ROLES: 1005,
  CREATE_ROLES: 1008,
  NOTIFICATIONS: 1009,
  DASHBOARD_BIRTHDAYS: 1010,

  // Module 2: Security & Auditing
  AUDIT_TRAIL: 2001,
  LOCK_UNLOCK_USERS: 2002,
  RESET_PASSWORDS: 2003,
  VIEW_SECURITY_AUDIT: 2001,
  VIEW_BUSINESS_AUDIT: 2004,
  VIEW_ERROR_LOG: 2005,
  EXPORT_AUDIT: 2006,
  VIEW_SENSITIVE_AUDIT: 2007,

  // Module 3: Operations & Reports
  SYSTEM_SETTINGS: 3001,
  MANAGE_COMPANY_PROFILE: 3201,
  MANAGE_GENERAL_SETTINGS: 3202,
  MANAGE_SECURITY_SETTINGS: 3203,
  MANAGE_NOTIFICATION_SETTINGS: 3204,
  MANAGE_INTEGRATION_SETTINGS: 3205,
  MANAGE_DOCUMENT_POLICIES: 3206,
  MANAGE_NUMBER_SEQUENCES: 3207,
  VIEW_SETTINGS_AUDIT: 3208,
  RUN_INTEGRATION_HEALTH_CHECK: 3209,
  REPORTS: 3002, // Backward compatibility alias for REPORTS_PORTAL
  REPORTS_PORTAL: 3002, // Enterprise Reports Portal canonical entrypoint
  REPORTS_MY: 3101, // My Reports / Employee Self-Service Reports
  REPORTS_TEAM: 3102, // Team Reports / Direct Subordinates & Hierarchy
  REPORTS_HR: 3103, // HR Reports / Workforce & Department Analytics
  REPORTS_LEAVE: 3104, // Leave Reports / Organization-wide Leave Balances
  REPORTS_ATTENDANCE: 3105, // Attendance Reports / Monthly Registers & Metrics
  REPORTS_SHIFT: 3106, // Shift Reports / Roster & Schedule Tracking
  REPORTS_PAYROLL: 3107, // Payroll Reports / Registers & Summaries
  REPORTS_EXECUTIVE: 3108, // Executive Reports & High-Level Workforce KPIs
  REPORTS_AUDIT: 3109, // Audit & Compliance Reports
  REPORTS_EXPORT_PDF: 3110, // Report Export: PDF Format
  REPORTS_EXPORT_EXCEL: 3111, // Report Export: Excel Workbook
  REPORTS_EXPORT_CSV: 3112, // Report Export: CSV Spreadsheet
  REPORTS_SENSITIVE_PAYROLL: 3113, // Sensitive Payroll Data (Salaries/Rates)
  REPORTS_BANK_INFO: 3114, // Sensitive Bank & Payment Account Details

  // Module 4: Human Resources
  EMPLOYEES: 4001,
  DEPARTMENTS: 4002,
  DESIGNATIONS: 4003,
  ORGANIZATION_HIERARCHY: 4004,
  HIERARCHY: 4004,
  HOLIDAYS: 4005,
  WORK_SHIFTS: 4006,
  JOB_LEVELS: 4007,
  SHIFT_ASSIGNMENTS: 6003,

  // Module 5: Leave Management
  APPLY_LEAVE: 5001,
  LEAVE_APPROVALS: 5002,
  LEAVE_BALANCES: 5003,
  LEAVE_TYPES: 5004,
  LEAVE_CANCELLATION_APPROVALS: 5005,
  MANAGER_LEAVE_APPROVALS: 5006,
  HR_LEAVE_APPROVALS: 5007,


  // Module 6: Attendance Management
  DAILY_ATTENDANCE: 6001,
  BIOMETRIC_LOGS: 6002,
  MY_ATTENDANCE_CORRECTIONS: 6004,
  ATTENDANCE_CORRECTION_APPROVALS: 6005,
  ATTENDANCE_CORRECTION_HR_APPROVALS: 6006,

  // Module 7: Payroll Management
  PAYROLL_PROCESSING: 7001,
  SALARY_SLIPS: 7002,
  PAYROLL_PERIODS: 7003,
  SALARY_COMPONENTS: 7004,
  EMPLOYEE_SALARIES: 7005,
  PAYROLL_SETTINGS: 7006,
} as const;

export type AccessIdValue = (typeof ACCESS_ID)[keyof typeof ACCESS_ID];

export interface NavAccessItem {
  URL?: string;
  NavigationURL?: string;
  FunctionID?: number;
  AccessID?: number;
}

/**
 * Evaluates whether a given pathname is accessible to a user given their allowed menu items and role.
 * Used during cross-tab account switching to determine whether to refresh in-place or redirect.
 */
export function checkPathAccess(
  pathname: string,
  allowedItems: NavAccessItem[],
  roleName?: string
): boolean {
  if (!pathname || pathname === "/main/dashboard" || pathname === "/main" || pathname === "/main/") {
    return true;
  }
  if (roleName === "System Administrators") {
    return true;
  }

  const cleanPath = pathname.split("?")[0].toLowerCase().replace(/\/+$/, "");

  // Dashboard is always accessible to any authenticated user
  if (cleanPath === "/main/dashboard" || cleanPath === "/main") {
    return true;
  }

  // Check matching menu URLs
  return allowedItems.some((item) => {
    const rawUrl = item.NavigationURL || item.URL;
    if (!rawUrl || rawUrl === "#" || rawUrl === "/") return false;
    const itemPath = rawUrl.split("?")[0].toLowerCase().replace(/\/+$/, "");
    if (!itemPath) return false;
    return cleanPath === itemPath || cleanPath.startsWith(itemPath + "/");
  });
}

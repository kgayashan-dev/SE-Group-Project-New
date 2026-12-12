"use client";
// Provides the reusable sidebar interface used across the frontend.

import { useState, useMemo } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import {
  LayoutDashboard,
  Users,
  Settings,
  LogOut,
  Menu,
  X,
  ShieldCheck,
  Shield,
  UserCheck,
  KeyRound,
  FolderKey,
  ChevronRight,
  ChevronDown,
  Building2,
  Briefcase,
  GitFork,
  CalendarPlus,
  FileCheck2,
  Clock,
  CalendarCheck,
  Fingerprint,
  CalendarRange,
  CalendarDays,
  CalendarClock,
  Calculator,
  Receipt,
  FileText,
  FileX2,
  FileEdit,
  PanelLeftClose,
  Coins,
  Wallet,
  Sliders,
  BarChart3,
  FileSpreadsheet,
  TrendingUp,
  Bell,
  Layers3,
} from "lucide-react";
import NotificationBell from "./NotificationBell";
import { ChangePasswordDialog } from "./dialogs/ChangePasswordDialog";
import { usePermissions } from "@/Contexts/PermissionContext";
import { useSidebar } from "@/Contexts/SidebarContext";
import { SystemFunctionAccess } from "@/utils/loadnavdata";
import { clearStoredUser, getInitials } from "@/utils/auth";
import { logout } from "@/app/login/action";
import { notificationHub } from "@/utils/notifications";

interface NavGroup {
  sectionTitle?: string;
  items: NavItem[];
}

interface NavItem {
  label: string;
  href: string;
  icon: React.ReactNode;
  accessId?: number;
  displayOrder?: number;
}

const FRIENDLY_LABELS: Record<number, string> = {
  1001: "Dashboard",
  1002: "Users",
  1008: "User Roles",
  1005: "Assign Roles",
  1004: "Role Permissions",
  1003: "User Overrides",
  1009: "Notifications",
  2001: "Audit Trail",
  2004: "Audit Trail",
  3001: "Settings",
  3002: "Reports Overview",
  3101: "My Reports",
  3102: "Team Reports",
  3103: "HR Reports",
  3104: "Leave Reports",
  3105: "Attendance Reports",
  3106: "Shift Reports",
  3107: "Payroll Reports",
  3108: "Executive Reports",
  3109: "Audit Reports",
  4001: "Employees",
  4002: "Departments",
  4003: "Designations",
  4004: "Hierarchy",
  4005: "Holidays",
  4006: "Work Shifts",
  4007: "Job Levels",
  5001: "Apply Leave",
  5002: "Leave Approvals",
  5003: "Leave Balances",
  5004: "Leave Types",
  5005: "Cancellation Approvals",
  5006: "Manager Approvals",
  5007: "HR Approvals",
  6001: "Daily Attendance",
  6002: "Biometric Logs",
  6003: "Shift Assignments",
  6004: "My Corrections",
  6006: "HR Correction Approvals",
  7001: "Calculate Payroll",
  7002: "Payslips",
  7003: "Payroll Periods",
  7004: "Salary Components",
  7005: "Employee Salaries",
  7006: "Payroll Settings",
};

// Canonical sidebar order for Payroll items (workflow-logical sequence):
// 1. Payroll Settings  → configure policy first
// 2. Salary Components → define pay components
// 3. Employee Salaries → assign components to employees
// 4. Payroll Periods   → create & open periods
// 5. Payroll Processing→ run the batch calculation
// 6. Salary Slips      → view / download payslips
const PAYROLL_DISPLAY_ORDER: Record<number, number> = {
  7006: 1, // Payroll Settings
  7004: 2, // Salary Components
  7005: 3, // Employee Salaries
  7003: 4, // Payroll Periods
  7001: 5, // Payroll Processing
  7002: 6, // Salary Slips
};

// Returns the result produced by get menu icon.
function getMenuIcon(href: string, accessId?: number): React.ReactNode {
  const normalizedHref = href.toLowerCase().trim();

  if (normalizedHref === "/main" || normalizedHref === "/main/dashboard" || accessId === 1001) {
    return <LayoutDashboard className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/notifications") || accessId === 1009) {
    return <Bell className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/users")) {
    return <Users className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/admin/roles")) {
    return <Shield className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/admin/assign-roles")) {
    return <UserCheck className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/admin/role-access")) {
    return <FolderKey className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/admin/user-access")) {
    return <KeyRound className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/audit") || accessId === 2001 || accessId === 2004) {
    return <ShieldCheck className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/departments") || accessId === 4002) {
    return <Building2 className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/designations") || accessId === 4003) {
    return <Briefcase className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/hierarchy") || accessId === 4004) {
    return <GitFork className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/holidays") || accessId === 4005) {
    return <CalendarDays className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/work-shifts") || accessId === 4006) {
    return <Clock className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/job-levels") || accessId === 4007) {
    return <Layers3 className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/hr/employees") || accessId === 4001) {
    return <Users className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/leave/apply") || accessId === 5001) {
    return <CalendarPlus className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/leave/manager-approvals") || accessId === 5006) {
    return <Users className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/leave/hr-approvals") || accessId === 5007) {
    return <FileCheck2 className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/leave/approvals") || accessId === 5002) {
    return <FileCheck2 className="w-4 h-4" />;
  }

  if (normalizedHref.includes("/leave/cancellation-approvals") || accessId === 5005) {
    return <FileX2 className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/leave/balances") || normalizedHref.includes("/hr/leave-balances") || accessId === 5003) {
    return <Clock className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/leave-types") || normalizedHref.includes("/hr/leave-types") || accessId === 5004) {
    return <CalendarRange className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/attendance/daily") || accessId === 6001) {
    return <CalendarCheck className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/attendance/biometric") || accessId === 6002) {
    return <Fingerprint className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/shift-assignments") || normalizedHref.includes("/attendance/shifts") || accessId === 6003) {
    return <CalendarClock className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/attendance/my-corrections") || accessId === 6004) {
    return <FileEdit className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/attendance/correction-approvals") || accessId === 6006) {
    return <FileCheck2 className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/payroll/periods") || accessId === 7003) {
    return <CalendarRange className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/payroll/salary-components") || accessId === 7004) {
    return <Coins className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/payroll/employee-salaries") || accessId === 7005) {
    return <Wallet className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/payroll/settings") || accessId === 7006) {
    return <Sliders className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/payroll/process") || accessId === 7001) {
    return <Calculator className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/payroll/payslips") || accessId === 7002) {
    return <Receipt className="w-4 h-4" />;
  }
  if (normalizedHref.includes("/settings") || accessId === 3001) {
    return <Settings className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports" || accessId === 3002) {
    return <FileText className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/my-reports" || accessId === 3101) {
    return <FileSpreadsheet className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/team" || accessId === 3102) {
    return <Users className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/hr" || accessId === 3103) {
    return <Building2 className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/leave" || accessId === 3104) {
    return <CalendarPlus className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/attendance" || accessId === 3105) {
    return <CalendarCheck className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/shifts" || accessId === 3106) {
    return <CalendarClock className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/payroll" || accessId === 3107) {
    return <Calculator className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/executive" || accessId === 3108) {
    return <TrendingUp className="w-4 h-4" />;
  }
  if (normalizedHref === "/main/reports/audit" || accessId === 3109) {
    return <ShieldCheck className="w-4 h-4" />;
  }

  return <FolderKey className="w-4 h-4" />;
}

// Returns the result produced by get section header icon.
function getSectionHeaderIcon(title: string): React.ReactNode {
  const lower = title.toLowerCase();
  if (lower.includes("user") || lower.includes("admin")) return <Users className="w-3.5 h-3.5" />;
  if (lower.includes("human") || lower.includes("hr")) return <Building2 className="w-3.5 h-3.5" />;
  if (lower.includes("leave")) return <CalendarPlus className="w-3.5 h-3.5" />;
  if (lower.includes("attendance")) return <Clock className="w-3.5 h-3.5" />;
  if (lower.includes("payroll")) return <Calculator className="w-3.5 h-3.5" />;
  if (lower.includes("report")) return <BarChart3 className="w-3.5 h-3.5" />;
  if (lower.includes("security")) return <ShieldCheck className="w-3.5 h-3.5" />;
  if (lower.includes("operation")) return <FolderKey className="w-3.5 h-3.5" />;
  if (lower.includes("system")) return <Settings className="w-3.5 h-3.5" />;
  return <FolderKey className="w-3.5 h-3.5" />;
}

// Returns the result produced by get section title.
function getSectionTitle(perm: SystemFunctionAccess): string {
  const modName = perm.ModuleName || perm.Module;
  if (modName && modName.trim().length > 0) {
    const trimmed = modName.trim();
    if (trimmed.toLowerCase() === "administration") return "User Administration";
    if (trimmed.toLowerCase() === "operations & reports") return "Operations";
    return trimmed;
  }

  const id = Number(perm.FunctionID ?? perm.AccessID);
  if (id >= 1002 && id <= 1099) return "User Administration";
  if (id >= 2000 && id <= 2999) return "Security";
  if (id >= 3000 && id <= 3999) return "System";
  if (id >= 4000 && id <= 4999) return "Human Resources";
  if (id >= 5000 && id <= 5999) return "Leave Management";
  if (id >= 6000 && id <= 6999) return "Attendance";
  if (id >= 7000 && id <= 7999) return "Payroll";

  return "Other Functions";
}

interface SidebarProps {
  fullName: string;
  userName: string;
  role: string;
}

// Renders the sidebar interface and coordinates its data and user interactions.
export default function Sidebar({ fullName, userName, role }: SidebarProps) {
  const pathname = usePathname();
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [changePasswordOpen, setChangePasswordOpen] = useState(false);
  const { permissions, loading, hasPermission } = usePermissions();
  const { isSidebarHidden, toggleSidebar } = useSidebar();

  // Accordion state for sub-menus with user manual toggle overrides
  const [userToggledSections, setUserToggledSections] = useState<Record<string, boolean>>({});

  // Updates data through toggle section and keeps the state consistent.
  const toggleSection = (title: string, currentlyExpanded: boolean) => {
    setUserToggledSections((prev) => ({
      ...prev,
      [title]: !currentlyExpanded,
    }));
  };

  // Handles the logout workflow.
  const handleLogout = async () => {
    try {
      await notificationHub.disconnect();
    } catch {
      // Safe ignore
    }
    await logout();
    clearStoredUser();
    router.replace("/login");
  };

  const navGroups = useMemo<NavGroup[]>(() => {
    const groups: NavGroup[] = [];

    // Top-level Dashboard: Only display if the user has permission 1001 granted
    if (hasPermission(1001)) {
      groups.push({
        items: [
          {
            label: "Dashboard",
            href: "/main/dashboard",
            icon: <LayoutDashboard className="w-4 h-4" />,
            accessId: 1001,
            displayOrder: 1,
          },
        ],
      });
    }

    if (!permissions || permissions.length === 0) {
      return groups;
    }

    // Filter permitted items with a valid navigation URL, excluding root Dashboard and report items
    const otherItems = permissions.filter((perm) => {
      const id = Number(perm.FunctionID ?? perm.AccessID);
      const url = (perm.NavigationURL || perm.URL || "").trim().toLowerCase();
      if (id === 1001 || !url || url === "/main" || url === "/main/dashboard" || url === "#") {
        return false;
      }
      // Report Portal (3002) and report categories/exports/sensitive permissions (3101-3114)
      // are rendered exclusively under the dedicated top-level REPORTS navigation group
      if (id === 3002 || (id >= 3101 && id <= 3114)) {
        return false;
      }
      if (url === "/main/reports" || url === "/main/my-reports" || url.startsWith("/main/reports/")) {
        return false;
      }
      // Settings sub-permissions (3201-3209) are internal portal permissions
      if (id >= 3201 && id <= 3209) {
        return false;
      }
      // Audit sub-permissions (2005-2007) are internal permissions, not separate sidebar menu items
      if (id >= 2005 && id <= 2007) {
        return false;
      }
      // AccessID 5002 is retained only for backward-compatible API checks.
      // Navigation is separated into 5006 (Manager) and 5007 (HR).
      if (id === 5002) {
        return false;
      }
      return true;
    });

    // Group items by Section Title (Module)
    const moduleMap = new Map<string, NavItem[]>();
    const seenUrls = new Set<string>();

    for (const perm of otherItems) {
      const accessId = Number(perm.FunctionID ?? perm.AccessID);
      const href = perm.NavigationURL || perm.URL || "";
      if (!href || seenUrls.has(href.toLowerCase())) continue;
      seenUrls.add(href.toLowerCase());

      const label = FRIENDLY_LABELS[accessId] || perm.FunctionName;
      const sectionTitle = getSectionTitle(perm);

      if (!moduleMap.has(sectionTitle)) {
        moduleMap.set(sectionTitle, []);
      }

      moduleMap.get(sectionTitle)!.push({
        label,
        href,
        icon: getMenuIcon(href, accessId),
        accessId,
        displayOrder: PAYROLL_DISPLAY_ORDER[accessId] ?? perm.DisplayOrder ?? perm.SortOrder ?? 99,
      });
    }

    // Dedicated REPORTS Group: Visible only if at least one report child is authorized
    const reportItems: NavItem[] = [];

    // 3002: Enterprise Reports Portal Overview
    if (hasPermission(3002)) {
      reportItems.push({
        label: "Reports Overview",
        href: "/main/reports",
        icon: <FileText className="w-4 h-4" />,
        accessId: 3002,
        displayOrder: 1,
      });
    }

    // 3101: My Reports (Self-Service)
    if (hasPermission(3101)) {
      reportItems.push({
        label: "My Reports",
        href: "/main/my-reports",
        icon: <FileSpreadsheet className="w-4 h-4" />,
        accessId: 3101,
        displayOrder: 2,
      });
    }

    // 3102: Team Reports
    if (hasPermission(3102)) {
      reportItems.push({
        label: "Team Reports",
        href: "/main/reports/team",
        icon: <Users className="w-4 h-4" />,
        accessId: 3102,
        displayOrder: 3,
      });
    }

    // 3103: HR Reports
    if (hasPermission(3103)) {
      reportItems.push({
        label: "HR Reports",
        href: "/main/reports/hr",
        icon: <Building2 className="w-4 h-4" />,
        accessId: 3103,
        displayOrder: 4,
      });
    }

    // 3104: Leave Reports
    if (hasPermission(3104)) {
      reportItems.push({
        label: "Leave Reports",
        href: "/main/reports/leave",
        icon: <CalendarPlus className="w-4 h-4" />,
        accessId: 3104,
        displayOrder: 5,
      });
    }

    // 3105: Attendance Reports
    if (hasPermission(3105)) {
      reportItems.push({
        label: "Attendance Reports",
        href: "/main/reports/attendance",
        icon: <CalendarCheck className="w-4 h-4" />,
        accessId: 3105,
        displayOrder: 6,
      });
    }

    // 3106: Shift Reports
    if (hasPermission(3106)) {
      reportItems.push({
        label: "Shift Reports",
        href: "/main/reports/shifts",
        icon: <CalendarClock className="w-4 h-4" />,
        accessId: 3106,
        displayOrder: 7,
      });
    }

    // 3107: Payroll Reports
    if (hasPermission(3107)) {
      reportItems.push({
        label: "Payroll Reports",
        href: "/main/reports/payroll",
        icon: <Calculator className="w-4 h-4" />,
        accessId: 3107,
        displayOrder: 8,
      });
    }

    // 3108: Executive Reports
    if (hasPermission(3108)) {
      reportItems.push({
        label: "Executive Reports",
        href: "/main/reports/executive",
        icon: <TrendingUp className="w-4 h-4" />,
        accessId: 3108,
        displayOrder: 9,
      });
    }

    if (reportItems.length > 0) {
      moduleMap.set("Reports", reportItems);
    }

    // Canonical section order
    const SECTION_ORDER = [
      "User Administration",
      "Human Resources",
      "Leave Management",
      "Attendance",
      "Payroll",
      "Reports",
      "Security",
      "Operations",
      "System",
    ];

    const sortedSections = Array.from(moduleMap.entries()).sort(([a], [b]) => {
      const idxA = SECTION_ORDER.findIndex((s) => a.toLowerCase().includes(s.toLowerCase()));
      const idxB = SECTION_ORDER.findIndex((s) => b.toLowerCase().includes(s.toLowerCase()));
      return (idxA === -1 ? 99 : idxA) - (idxB === -1 ? 99 : idxB);
    });

    for (const [sectionTitle, items] of sortedSections) {
      items.sort((a, b) => (a.displayOrder ?? 99) - (b.displayOrder ?? 99));
      groups.push({
        sectionTitle,
        items,
      });
    }

    return groups;
  }, [permissions, hasPermission]);

  const sidebarContent = (
    <div className="flex flex-col h-full min-h-0 bg-white text-slate-800 overflow-hidden select-none">
      {/* Brand Header */}
      <div className="flex items-center justify-between px-3.5 py-3 border-b border-slate-200 shrink-0">
        <div className="flex items-center gap-2.5">
          <div className="w-7 h-7 rounded-lg bg-blue-600 flex items-center justify-center shadow-xs">
            <ShieldCheck className="w-4 h-4 text-white" />
          </div>
          <span className="text-sm font-bold tracking-tight text-slate-900">
            Group<span className="text-blue-600">Project</span>
          </span>
        </div>
        <button
          type="button"
          onClick={toggleSidebar}
          className="hidden md:flex p-1 rounded-md text-slate-400 hover:text-slate-600 hover:bg-slate-100 transition-colors"
          title="Hide Sidebar"
          aria-label="Hide Sidebar"
        >
          <PanelLeftClose className="w-4 h-4" />
        </button>
      </div>

      {/* User profile banner */}
      <div className="px-3.5 py-2.5 border-b border-slate-100 bg-slate-50/50 shrink-0">
        <div className="flex items-center gap-2.5">
          <div className="w-8 h-8 rounded-full bg-blue-600 flex items-center justify-center text-white text-xs font-bold shrink-0 shadow-xs">
            {getInitials(fullName || userName || "U")}
          </div>
          <div className="min-w-0">
            <p className="text-xs font-semibold text-slate-900 truncate leading-tight">
              {fullName || userName}
            </p>
            <p className="text-[11px] text-slate-500 truncate capitalize leading-tight mt-0.5">
              {role}
            </p>
          </div>
        </div>
      </div>

      {/* Navigation list with smooth scrolling & accordion sub-menus */}
      <nav className="flex-1 min-h-0 px-2.5 py-2 space-y-1 overflow-y-auto overflow-x-hidden scroll-smooth custom-scrollbar">
        {loading && navGroups.length <= 1 ? (
          <div className="space-y-2 px-2 py-2">
            <div className="h-3.5 bg-slate-200 rounded animate-pulse w-20"></div>
            <div className="h-7 bg-slate-100 rounded animate-pulse"></div>
            <div className="h-7 bg-slate-100 rounded animate-pulse"></div>
            <div className="h-3.5 bg-slate-200 rounded animate-pulse w-24 mt-3"></div>
            <div className="h-7 bg-slate-100 rounded animate-pulse"></div>
          </div>
        ) : (
          navGroups.map((group, groupIdx) => {
            if (group.items.length === 0) return null;

            // Standalone top items (e.g. Dashboard)
            if (!group.sectionTitle) {
              return (
                <div key={`navgroup-standalone-${groupIdx}`} className="mb-1">
                  {group.items.map((item) => {
                    const isActive =
                      pathname === item.href ||
                      (item.href === "/main/dashboard" && (pathname === "/main" || pathname === "/main/dashboard"));
                    return (
                      <Link
                        key={`navitem-${item.href}`}
                        href={item.href}
                        onClick={() => setOpen(false)}
                        className={`flex items-center gap-2.5 px-3 py-1.5 rounded-lg text-xs font-medium transition-all group ${
                          isActive
                            ? "bg-blue-50 text-blue-700 font-semibold"
                            : "text-slate-600 hover:bg-slate-100 hover:text-slate-900"
                        }`}
                      >
                        <span className={isActive ? "text-blue-600" : "text-slate-400 group-hover:text-slate-600"}>
                          {item.icon}
                        </span>
                        <span className="truncate">{item.label}</span>
                        {isActive && <ChevronRight className="w-3.5 h-3.5 ml-auto text-blue-500 shrink-0" />}
                      </Link>
                    );
                  })}
                </div>
              );
            }

            // Accordion module / sub-menu
            const hasActiveChild = group.items.some(
              (i) =>
                pathname === i.href ||
                (i.href !== "/main" &&
                  i.href !== "/main/dashboard" &&
                  i.href !== "/main/reports" &&
                  pathname.startsWith(i.href + "/"))
            );
            const isExpanded = userToggledSections[group.sectionTitle] !== undefined
              ? userToggledSections[group.sectionTitle]
              : true;

            return (
              <div key={`navgroup-${group.sectionTitle}`} className="pt-0.5">
                {/* Sub-menu Toggle Button */}
                <button
                  type="button"
                  onClick={() => toggleSection(group.sectionTitle!, isExpanded)}
                  className={`w-full flex items-center justify-between px-2.5 py-1.5 rounded-lg text-xs font-semibold transition-colors group ${
                    hasActiveChild ? "text-blue-700 bg-blue-50/50" : "text-slate-600 hover:bg-slate-100 hover:text-slate-900"
                  }`}
                >
                  <div className="flex items-center gap-2 min-w-0">
                    <span className={hasActiveChild ? "text-blue-600" : "text-slate-400 group-hover:text-slate-600"}>
                      {getSectionHeaderIcon(group.sectionTitle)}
                    </span>
                    <span className="truncate uppercase tracking-wider text-[11px] font-bold">
                      {group.sectionTitle}
                    </span>
                  </div>

                  <div className="flex items-center gap-1.5 shrink-0 ml-1">
                    <span className="text-[10px] text-slate-400 font-mono px-1.5 py-0.2 bg-slate-100 rounded-full">
                      {group.items.length}
                    </span>
                    <ChevronDown
                      className={`w-3.5 h-3.5 text-slate-400 transition-transform duration-200 ${
                        isExpanded ? "rotate-180 text-blue-600" : ""
                      }`}
                    />
                  </div>
                </button>

                {/* Sub-menu Child Items */}
                {isExpanded && (
                  <div className="space-y-0.5 pl-3.5 pr-1 py-0.5 mt-0.5 border-l-2 border-slate-100 ml-3">
                    {group.items.map((item) => {
                      const isActive = pathname === item.href;
                      return (
                        <Link
                          key={`navitem-${item.href}`}
                          href={item.href}
                          onClick={() => setOpen(false)}
                          className={`flex items-center gap-2 px-2.5 py-1.5 rounded-md text-xs font-medium transition-all group ${
                            isActive
                              ? "bg-blue-50 text-blue-700 font-semibold"
                              : "text-slate-600 hover:bg-slate-100/80 hover:text-slate-900"
                          }`}
                        >
                          <span
                            className={`shrink-0 ${
                              isActive ? "text-blue-600" : "text-slate-400 group-hover:text-slate-600"
                            }`}
                          >
                            {item.icon}
                          </span>
                          <span className="truncate">{item.label}</span>
                          {isActive && <ChevronRight className="w-3.5 h-3.5 ml-auto text-blue-500 shrink-0" />}
                        </Link>
                      );
                    })}
                  </div>
                )}
              </div>
            );
          })
        )}
      </nav>

      {/* Sign out */}
      <div className="px-2.5 py-2.5 border-t border-slate-100 shrink-0 bg-white">
        <button
          type="button"
          onClick={() => setChangePasswordOpen(true)}
          className="flex items-center gap-2.5 w-full px-3 py-2 rounded-lg text-xs font-medium text-slate-700 hover:bg-slate-100 transition-colors"
        >
          <KeyRound className="w-4 h-4 shrink-0" />
          <span>Change My Password</span>
        </button>
        <button
          onClick={handleLogout}
          className="flex items-center gap-2.5 w-full px-3 py-2 rounded-lg text-xs font-medium text-rose-600 hover:bg-rose-50 transition-colors"
        >
          <LogOut className="w-4 h-4 shrink-0" />
          <span>Sign out</span>
        </button>
      </div>
    </div>
  );

  return (
    <>
      <ChangePasswordDialog open={changePasswordOpen} onOpenChange={setChangePasswordOpen} />
      {/* Desktop sidebar */}
      <aside
        className={`${
          isSidebarHidden ? "hidden" : "hidden md:flex"
        } flex-col w-56 lg:w-60 shrink-0 bg-white border-r border-slate-200 h-full max-h-screen overflow-hidden transition-all duration-200`}
      >
        {sidebarContent}
      </aside>

      {/* Mobile top bar */}
      <div className="md:hidden fixed top-0 left-0 right-0 z-40 bg-white border-b border-slate-200 flex items-center justify-between px-4 py-2.5 shadow-xs">
        <div className="flex items-center gap-2">
          <div className="w-6 h-6 rounded-md bg-blue-600 flex items-center justify-center">
            <ShieldCheck className="w-3.5 h-3.5 text-white" />
          </div>
          <span className="text-xs font-bold text-slate-800">
            Group<span className="text-blue-600">Project</span>
          </span>
        </div>
        <div className="flex items-center gap-1.5">
          <NotificationBell />
          <button
            onClick={() => setOpen(true)}
            className="p-1.5 rounded-lg hover:bg-slate-100 text-slate-600"
          >
            <Menu className="w-5 h-5" />
          </button>
        </div>
      </div>

      {/* Mobile drawer */}
      {open && (
        <div className="md:hidden fixed inset-0 z-50 flex">
          <div
            className="absolute inset-0 bg-slate-900/40 backdrop-blur-xs"
            onClick={() => setOpen(false)}
          />
          <aside className="relative w-64 bg-white flex flex-col h-full max-h-screen shadow-xl overflow-hidden">
            <button
              onClick={() => setOpen(false)}
              className="absolute top-3.5 right-3.5 p-1 rounded-lg hover:bg-slate-100 text-slate-500"
            >
              <X className="w-5 h-5" />
            </button>
            {sidebarContent}
          </aside>
        </div>
      )}
    </>
  );
}

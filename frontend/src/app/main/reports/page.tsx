"use client";
// Renders the reports page and coordinates its data-loading and user actions.

import React, { useState, useEffect, useMemo, useCallback } from "react";
import Link from "next/link";
import {
  FileText,
  Users,
  Building2,
  CalendarPlus,
  CalendarCheck,
  CalendarClock,
  Calculator,
  TrendingUp,
  ShieldCheck,
  ChevronRight,
  ArrowUpRight,
} from "lucide-react";
import { usePermissions } from "@/Contexts/PermissionContext";
import { ACCESS_ID } from "@/utils/access";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { getApiBaseUrl } from "@/app/login/action";
import {
  ReportsPageShell,
  ReportCatalogue,
  ReportFilters,
  ReportPreview,
  ReportDefinition,
  ReportResult,
  LookupDepartment,
  LookupDesignation,
  LookupPayrollPeriod,
} from "./components";

interface CategoryCard {
  accessId: number;
  category: string;
  title: string;
  description: string;
  route: string;
  icon: React.ReactNode;
  badgeColor: string;
}

const CATEGORY_CARDS: CategoryCard[] = [
  {
    accessId: ACCESS_ID.REPORTS_TEAM,
    category: "TEAM_REPORTS",
    title: "Team Reports",
    description: "Attendance, punch logs, and leave activity for your direct team.",
    route: "/main/reports/team",
    icon: <Users className="w-5 h-5 text-blue-600" />,
    badgeColor: "bg-blue-50 text-blue-700 border-blue-200",
  },
  {
    accessId: ACCESS_ID.REPORTS_HR,
    category: "HR_REPORTS",
    title: "HR Reports",
    description: "Employee directory profiles, job levels, and department hierarchy.",
    route: "/main/reports/hr",
    icon: <Building2 className="w-5 h-5 text-indigo-600" />,
    badgeColor: "bg-indigo-50 text-indigo-700 border-indigo-200",
  },
  {
    accessId: ACCESS_ID.REPORTS_LEAVE,
    category: "LEAVE_REPORTS",
    title: "Leave Reports",
    description: "Leave balances, request history, approvals, and absence trends.",
    route: "/main/reports/leave",
    icon: <CalendarPlus className="w-5 h-5 text-emerald-600" />,
    badgeColor: "bg-emerald-50 text-emerald-700 border-emerald-200",
  },
  {
    accessId: ACCESS_ID.REPORTS_ATTENDANCE,
    category: "ATTENDANCE_REPORTS",
    title: "Attendance Reports",
    description: "Monthly attendance summaries, worked days, late arrivals, and overtime.",
    route: "/main/reports/attendance",
    icon: <CalendarCheck className="w-5 h-5 text-amber-600" />,
    badgeColor: "bg-amber-50 text-amber-700 border-amber-200",
  },
  {
    accessId: ACCESS_ID.REPORTS_SHIFT,
    category: "SHIFT_REPORTS",
    title: "Shift Reports",
    description: "Work-shift definitions, assigned rosters, and department coverage.",
    route: "/main/reports/shifts",
    icon: <CalendarClock className="w-5 h-5 text-cyan-600" />,
    badgeColor: "bg-cyan-50 text-cyan-700 border-cyan-200",
  },
  {
    accessId: ACCESS_ID.REPORTS_PAYROLL,
    category: "PAYROLL_REPORTS",
    title: "Payroll Reports",
    description: "Payroll registers, period totals, deductions, and statutory contributions.",
    route: "/main/reports/payroll",
    icon: <Calculator className="w-5 h-5 text-violet-600" />,
    badgeColor: "bg-violet-50 text-violet-700 border-violet-200",
  },
  {
    accessId: ACCESS_ID.REPORTS_EXECUTIVE,
    category: "EXECUTIVE_REPORTS",
    title: "Executive Analytics",
    description: "Organization-wide headcount trends, turnover metrics, and executive KPIs.",
    route: "/main/reports/executive",
    icon: <TrendingUp className="w-5 h-5 text-teal-600" />,
    badgeColor: "bg-teal-50 text-teal-700 border-teal-200",
  },
];

// Renders the enterprise reports portal page interface and coordinates its data and user interactions.
export default function EnterpriseReportsPortalPage() {
  const { hasPermission } = usePermissions();

  const [catalog, setCatalog] = useState<ReportDefinition[]>([]);
  const [selectedReport, setSelectedReport] = useState<ReportDefinition | null>(null);
  const [filterValues, setFilterValues] = useState<Record<string, string>>({});

  // Lookups
  const [departments, setDepartments] = useState<LookupDepartment[]>([]);
  const [designations, setDesignations] = useState<LookupDesignation[]>([]);
  const [payrollPeriods, setPayrollPeriods] = useState<LookupPayrollPeriod[]>([]);

  // Preview data
  const [previewData, setPreviewData] = useState<ReportResult | null>(null);
  const [pageNumber, setPageNumber] = useState<number>(1);
  const [pageSize, setPageSize] = useState<number>(50);

  // Loading & states
  const [isLoadingCatalog, setIsLoadingCatalog] = useState<boolean>(true);
  const [isRunningReport, setIsRunningReport] = useState<boolean>(false);
  const [exportingFormat, setExportingFormat] = useState<string | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const [alertMessage, setAlertMessage] = useState<{
    type: "success" | "error" | "info";
    text: string;
  } | null>(null);

  // Authorized Category Cards for this user
  const authorizedCategories = useMemo(() => {
    return CATEGORY_CARDS.filter((c) => hasPermission(c.accessId));
  }, [hasPermission]);

  const selectReport = useCallback((report: ReportDefinition) => {
    setSelectedReport(report);
    setPreviewData(null);
    setPreviewError(null);
    setPageNumber(1);

    const initialFilters: Record<string, string> = {};
    if (report.supportedFilters) {
      report.supportedFilters.forEach((f) => {
        if (f.defaultValue != null) {
          initialFilters[f.filterKey] = f.defaultValue;
        } else if (f.dataType === "select" && f.options && f.options.length > 0) {
          initialFilters[f.filterKey] = f.options[0].value;
        } else {
          initialFilters[f.filterKey] = "";
        }
      });
    }

    if (report.defaultScope) {
      initialFilters["RequestedScope"] = report.defaultScope;
    }

    setFilterValues(initialFilters);
  }, []);

  const loadData = useCallback(async () => {
    setIsLoadingCatalog(true);
    setAlertMessage(null);
    try {
      const baseUrl = await getApiBaseUrl();
      const [catRes, lookRes] = await Promise.all([
        fetch(`${baseUrl}/api/EnterpriseReports/catalog`, {
          credentials: "include",
          headers: { "Content-Type": "application/json" },
        }),
        fetch(`${baseUrl}/api/EnterpriseReports/lookups`, {
          credentials: "include",
          headers: { "Content-Type": "application/json" },
        }),
      ]);

      if (catRes.ok) {
        const catJson = await catRes.json();
        const allItems = Array.isArray(catJson.data) ? (catJson.data as ReportDefinition[]) : [];
        setCatalog(allItems);
        if (allItems.length > 0 && !selectedReport) {
          selectReport(allItems[0]);
        }
      }

      if (lookRes.ok) {
        const lookJson = await lookRes.json();
        if (lookJson.data) {
          setDepartments(lookJson.data.departments || []);
          setDesignations(lookJson.data.designations || []);
          setPayrollPeriods(lookJson.data.payrollPeriods || []);
        }
      }
    } catch (err) {
      setAlertMessage({
        type: "error",
        text: `Network error loading portal data: ${String(err)}`,
      });
    } finally {
      setIsLoadingCatalog(false);
    }
  }, [selectReport, selectedReport]);

  useEffect(() => {
    let ignore = false;
    // Handles the required workflow.
    const run = async () => {
      try {
        const baseUrl = await getApiBaseUrl();
        const [catRes, lookRes] = await Promise.all([
          fetch(`${baseUrl}/api/EnterpriseReports/catalog`, {
            credentials: "include",
            headers: { "Content-Type": "application/json" },
          }),
          fetch(`${baseUrl}/api/EnterpriseReports/lookups`, {
            credentials: "include",
            headers: { "Content-Type": "application/json" },
          }),
        ]);

        if (!ignore && catRes.ok) {
          const catJson = await catRes.json();
          const allItems = Array.isArray(catJson.data) ? (catJson.data as ReportDefinition[]) : [];
          setCatalog(allItems);
          if (allItems.length > 0) {
            selectReport(allItems[0]);
          }
        }

        if (!ignore && lookRes.ok) {
          const lookJson = await lookRes.json();
          if (lookJson.data) {
            setDepartments(lookJson.data.departments || []);
            setDesignations(lookJson.data.designations || []);
            setPayrollPeriods(lookJson.data.payrollPeriods || []);
          }
        }
      } catch (err) {
        if (!ignore) {
          setAlertMessage({
            type: "error",
            text: `Network error loading portal data: ${String(err)}`,
          });
        }
      } finally {
        if (!ignore) {
          setIsLoadingCatalog(false);
        }
      }
    };

    run();
    return () => {
      ignore = true;
    };
  }, [selectReport]);

  // Handles the preview workflow.
  const runPreview = async (targetPage = 1, targetPageSize = pageSize) => {
    if (!selectedReport) return;

    setIsRunningReport(true);
    setPreviewError(null);
    setPageNumber(targetPage);

    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        reportCode: selectedReport.reportCode,
        pageNumber: targetPage,
        pageSize: targetPageSize,
        requestedScope: filterValues["RequestedScope"] || selectedReport.defaultScope,
        departmentID: filterValues["DepartmentID"] ? Number(filterValues["DepartmentID"]) : null,
        designationID: filterValues["DesignationID"] ? Number(filterValues["DesignationID"]) : null,
        employeeID: filterValues["EmployeeID"] ? Number(filterValues["EmployeeID"]) : null,
        startDate: filterValues["StartDate"] || null,
        endDate: filterValues["EndDate"] || null,
        payrollPeriodID: filterValues["PayrollPeriodID"] ? Number(filterValues["PayrollPeriodID"]) : null,
        payrollYear: filterValues["PayrollYear"] ? Number(filterValues["PayrollYear"]) : null,
        payrollMonth: filterValues["PayrollMonth"] ? Number(filterValues["PayrollMonth"]) : null,
        leaveTypeID: filterValues["LeaveTypeID"] ? Number(filterValues["LeaveTypeID"]) : null,
        statusFilter: filterValues["Status"] || filterValues["StatusFilter"] || null,
        customFilters: filterValues,
      };

      const res = await fetch(`${baseUrl}/api/EnterpriseReports/${selectedReport.reportCode}/preview`, {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload),
      });

      if (res.ok) {
        const json = await res.json();
        setPreviewData(json.data);
      } else {
        const errJson = await res.json().catch(() => null);
        const errMsg = errJson?.message || "You do not have permission to view this report.";
        setPreviewError(errMsg);
      }
    } catch (err) {
      setPreviewError(`Failed to generate report preview: ${String(err)}`);
    } finally {
      setIsRunningReport(false);
    }
  };

  // Handles the export workflow.
  const runExport = async (format: "PDF" | "EXCEL" | "CSV") => {
    if (!selectedReport) return;

    setExportingFormat(format);
    setAlertMessage(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const endpoint =
        format === "PDF"
          ? "export/pdf"
          : format === "EXCEL"
          ? "export/excel"
          : "export/csv";

      const payload = {
        reportCode: selectedReport.reportCode,
        exportFormat: format,
        requestedScope: filterValues["RequestedScope"] || selectedReport.defaultScope,
        departmentID: filterValues["DepartmentID"] ? Number(filterValues["DepartmentID"]) : null,
        designationID: filterValues["DesignationID"] ? Number(filterValues["DesignationID"]) : null,
        employeeID: filterValues["EmployeeID"] ? Number(filterValues["EmployeeID"]) : null,
        startDate: filterValues["StartDate"] || null,
        endDate: filterValues["EndDate"] || null,
        payrollPeriodID: filterValues["PayrollPeriodID"] ? Number(filterValues["PayrollPeriodID"]) : null,
        payrollYear: filterValues["PayrollYear"] ? Number(filterValues["PayrollYear"]) : null,
        payrollMonth: filterValues["PayrollMonth"] ? Number(filterValues["PayrollMonth"]) : null,
        leaveTypeID: filterValues["LeaveTypeID"] ? Number(filterValues["LeaveTypeID"]) : null,
        statusFilter: filterValues["Status"] || filterValues["StatusFilter"] || null,
        customFilters: filterValues,
      };

      const res = await fetch(`${baseUrl}/api/EnterpriseReports/${selectedReport.reportCode}/${endpoint}`, {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload),
      });

      if (!res.ok) {
        const errJson = await res.json().catch(() => null);
        const errMsg = errJson?.message || `Failed to export ${format} report.`;
        setAlertMessage({ type: "error", text: errMsg });
        return;
      }

      const blob = await res.blob();
      let filename = `${selectedReport.reportCode}_${new Date().toISOString().slice(0, 10)}.${
        format === "PDF" ? "pdf" : format === "EXCEL" ? "xlsx" : "csv"
      }`;

      const contentDisposition = res.headers.get("content-disposition");
      if (contentDisposition) {
        const match = contentDisposition.match(/filename[^;=\n]*=((['"]).*?\2|[^;\n]*)/);
        if (match && match[1]) {
          filename = match[1].replace(/['"]/g, "").trim();
        }
      }

      const url = window.URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = filename;
      document.body.appendChild(a);
      a.click();
      window.URL.revokeObjectURL(url);
      document.body.removeChild(a);

      setAlertMessage({
        type: "success",
        text: `Report exported successfully: ${filename}`,
      });
    } catch (err) {
      setAlertMessage({
        type: "error",
        text: `Export failed: ${String(err)}`,
      });
    } finally {
      setExportingFormat(null);
    }
  };

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.REPORTS_PORTAL}>
      {/* Provides the shared structure and controls used by report pages. */}
      <ReportsPageShell
        pageTitle="Enterprise Reports Portal"
        breadcrumbs={["Reports", "Overview"]}
        description="Unified corporate reporting and analytics portal. Access organizational intelligence across authorized domains with server-enforced data scoping."
        icon={<FileText className="w-4 h-4 text-blue-400" />}
        alertMessage={alertMessage}
        onDismissAlert={() => setAlertMessage(null)}
        onRefresh={loadData}
      >
        {/* Category Cards Section */}
        {authorizedCategories.length > 0 && (
          <div className="space-y-1.5">
            <div className="flex items-center justify-between px-0.5">
              <span className="text-[11px] font-bold uppercase tracking-wider text-slate-700">
                Authorized Report Categories
              </span>
              <span className="text-[11px] text-slate-500 font-medium">
                {authorizedCategories.length} categories accessible
              </span>
            </div>
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2">
              {authorizedCategories.map((card) => {
                const categoryReportCount = catalog.filter((r) => r.reportCategory === card.category).length;
                return (
                  <Link
                    key={`card-${card.category}`}
                    href={card.route}
                    className="h-full px-3 py-2 bg-white rounded-lg border border-slate-200 hover:border-blue-400 hover:shadow-2xs transition-all flex flex-col justify-between group relative min-w-0"
                  >
                    <div className="min-w-0">
                      <div className="flex items-center justify-between gap-2">
                        <div className="flex items-center gap-2 min-w-0">
                          <div className="w-6 h-6 rounded-md bg-slate-50 flex items-center justify-center shrink-0 group-hover:bg-blue-50 transition-colors">
                            {card.icon}
                          </div>
                          <h4 className="text-xs font-bold text-slate-900 group-hover:text-blue-700 transition-colors truncate" title={card.title}>
                            {card.title}
                          </h4>
                        </div>
                        <ArrowUpRight className="w-3.5 h-3.5 text-slate-400 group-hover:text-blue-600 transition-colors shrink-0" />
                      </div>
                      <p className="text-[11px] text-slate-500 mt-1 leading-snug">
                        {card.description}
                      </p>
                    </div>

                    <div className="flex items-center justify-between pt-1.5 mt-1.5 border-t border-slate-100">
                      <span className="text-[10px] font-semibold text-slate-500 tabular-nums">
                        {categoryReportCount} {categoryReportCount === 1 ? "report" : "reports"}
                      </span>
                      <span className="text-[11px] font-semibold text-blue-600 group-hover:translate-x-0.5 transition-transform flex items-center gap-0.5">
                        Open <ChevronRight className="w-3 h-3 inline" />
                      </span>
                    </div>
                  </Link>
                );
              })}
            </div>
          </div>
        )}

        {/* Global Report Explorer Workspace */}
        <div className="pt-1 space-y-2.5">
          <div className="border-b border-slate-200 pb-1.5">
            <h3 className="text-[11px] font-bold uppercase tracking-wider text-slate-700">
              Interactive Report Explorer
            </h3>
            <p className="text-[11px] text-slate-500">
              Select any authorized corporate report to configure filters, generate live preview data, and export documents.
            </p>
          </div>

          {/* Lists the reports available in the selected reporting category. */}
          <ReportCatalogue
            reports={catalog}
            selectedReport={selectedReport}
            onSelectReport={selectReport}
            isLoading={isLoadingCatalog}
          />

          {selectedReport && (
            /* Collects the criteria used to narrow and generate the report. */
            <ReportFilters
              report={selectedReport}
              filterValues={filterValues}
              onFilterChange={(k, v) => setFilterValues((prev) => ({ ...prev, [k]: v }))}
              onResetFilters={() => selectedReport && selectReport(selectedReport)}
              onRunReport={() => runPreview(1)}
              isRunning={isRunningReport}
              departments={departments}
              designations={designations}
              payrollPeriods={payrollPeriods}
            />
          )}

          {/* Previews the report configuration before it is generated or exported. */}
          <ReportPreview
            report={selectedReport}
            data={previewData}
            isRunning={isRunningReport}
            exportingFormat={exportingFormat}
            onExport={runExport}
            onPageChange={(p) => runPreview(p, pageSize)}
            onPageSizeChange={(s) => {
              setPageSize(s);
              runPreview(1, s);
            }}
            errorMessage={previewError}
            onRetry={() => runPreview(pageNumber)}
          />
        </div>
      </ReportsPageShell>
    </AuthGuardAccess>
  );
}

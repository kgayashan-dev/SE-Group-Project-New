"use client";
// Provides the reusable category report view interface used across the frontend.

import React, { useState, useEffect, useCallback } from "react";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import ReportsPageShell from "./ReportsPageShell";
import ReportCatalogue from "./ReportCatalogue";
import ReportFilters from "./ReportFilters";
import ReportPreview from "./ReportPreview";
import {
  ReportDefinition,
  ReportResult,
  LookupDepartment,
  LookupDesignation,
  LookupPayrollPeriod,
} from "./types";

interface CategoryReportViewProps {
  category: string;
  requiredAccessId: number;
  title: string;
  description: string;
  breadcrumbs: string[];
  icon: React.ReactNode;
}

// Renders the category report view interface and coordinates its data and user interactions.
export default function CategoryReportView({
  category,
  requiredAccessId,
  title,
  description,
  breadcrumbs,
  icon,
}: CategoryReportViewProps) {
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

  // Loading & Action states
  const [isLoadingCatalog, setIsLoadingCatalog] = useState<boolean>(true);
  const [isRunningReport, setIsRunningReport] = useState<boolean>(false);
  const [exportingFormat, setExportingFormat] = useState<string | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);

  // Alerts
  const [alertMessage, setAlertMessage] = useState<{
    type: "success" | "error" | "info";
    text: string;
  } | null>(null);

  // -------------------------------------------------------------------------
  // Initialize Default Filters when selecting a Report
  // -------------------------------------------------------------------------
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

  // -------------------------------------------------------------------------
  // Load Catalog & Lookups on mount
  // -------------------------------------------------------------------------
  const loadData = useCallback(async () => {
    setIsLoadingCatalog(true);
    setAlertMessage(null);
    try {
      const baseUrl = await getApiBaseUrl();
      const [catRes, lookRes] = await Promise.all([
        fetch(`${baseUrl}/api/EnterpriseReports/catalog`, {
          credentials: "include",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        }),
        fetch(`${baseUrl}/api/EnterpriseReports/lookups`, {
          credentials: "include",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        }),
      ]);

      if (catRes.ok) {
        const catJson = await catRes.json();
        const allItems = Array.isArray(catJson.data) ? (catJson.data as ReportDefinition[]) : [];
        const categoryReports =
          category === "ALL"
            ? allItems
            : allItems.filter(
                (r) =>
                  r.reportCategory === category ||
                  ((category === "LEAVE" || category === "LEAVE_REPORTS") &&
                    (r.reportCategory === "LEAVE" || r.reportCategory === "LEAVE_REPORTS"))
              );
        setCatalog(categoryReports);

        if (categoryReports.length > 0) {
          selectReport(categoryReports[0]);
        }
      } else {
        setAlertMessage({
          type: "error",
          text: "Failed to load reports catalog. Please verify your permissions.",
        });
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
        text: `Network error loading report data: ${String(err)}`,
      });
    } finally {
      setIsLoadingCatalog(false);
    }
  }, [category, selectReport]);

  useEffect(() => {
    let ignore = false;
    // Handles the required workflow.
    const run = async () => {
      try {
        const baseUrl = await getApiBaseUrl();
        const [catRes, lookRes] = await Promise.all([
          fetch(`${baseUrl}/api/EnterpriseReports/catalog`, {
            credentials: "include",
            headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          }),
          fetch(`${baseUrl}/api/EnterpriseReports/lookups`, {
            credentials: "include",
            headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          }),
        ]);

        if (!ignore && catRes.ok) {
          const catJson = await catRes.json();
          const allItems = Array.isArray(catJson.data) ? (catJson.data as ReportDefinition[]) : [];
          const categoryReports =
            category === "ALL"
              ? allItems
              : allItems.filter((r) => r.reportCategory === category);
          setCatalog(categoryReports);

          if (categoryReports.length > 0) {
            selectReport(categoryReports[0]);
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
            text: `Network error loading report data: ${String(err)}`,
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
  }, [category, selectReport]);

  // -------------------------------------------------------------------------
  // Execute Report Preview
  // -------------------------------------------------------------------------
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
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify(payload),
      });

      if (res.ok) {
        const json = await res.json();
        setPreviewData(json.data);
      } else {
        const errJson = await res.json().catch(() => null);
        const errMsg =
          errJson?.message || "You do not have permission to view this report.";
        setPreviewError(errMsg);
      }
    } catch (err) {
      setPreviewError(`Failed to generate report preview: ${String(err)}`);
    } finally {
      setIsRunningReport(false);
    }
  };

  // -------------------------------------------------------------------------
  // Execute Export (PDF, Excel, CSV)
  // -------------------------------------------------------------------------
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
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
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

  // Handles the filter change workflow.
  const handleFilterChange = (key: string, value: string) => {
    setFilterValues((prev) => ({ ...prev, [key]: value }));
  };

  // Handles the reset filters workflow.
  const handleResetFilters = () => {
    if (selectedReport) {
      selectReport(selectedReport);
    }
  };

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={requiredAccessId}>
      {/* Provides the shared structure and controls used by report pages. */}
      <ReportsPageShell
        pageTitle={title}
        breadcrumbs={breadcrumbs}
        description={description}
        icon={icon}
        alertMessage={alertMessage}
        onDismissAlert={() => setAlertMessage(null)}
        onRefresh={loadData}
      >
        {/* Catalogue of available reports in this category */}
        <ReportCatalogue
          reports={catalog}
          selectedReport={selectedReport}
          onSelectReport={selectReport}
          isLoading={isLoadingCatalog}
        />

        {/* Dynamic Filters form */}
        {selectedReport && (
          /* Collects the criteria used to narrow and generate the report. */
          <ReportFilters
            report={selectedReport}
            filterValues={filterValues}
            onFilterChange={handleFilterChange}
            onResetFilters={handleResetFilters}
            onRunReport={() => runPreview(1)}
            isRunning={isRunningReport}
            departments={departments}
            designations={designations}
            payrollPeriods={payrollPeriods}
          />
        )}

        {/* Live Preview & Table */}
        <ReportPreview
          report={selectedReport}
          data={previewData}
          isRunning={isRunningReport}
          exportingFormat={exportingFormat}
          onExport={runExport}
          onPageChange={(newPage) => runPreview(newPage, pageSize)}
          onPageSizeChange={(newSize) => {
            setPageSize(newSize);
            runPreview(1, newSize);
          }}
          errorMessage={previewError}
          onRetry={() => runPreview(pageNumber)}
        />
      </ReportsPageShell>
    </AuthGuardAccess>
  );
}

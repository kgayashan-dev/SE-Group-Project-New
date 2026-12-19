"use client";
// Renders the process page and coordinates its data-loading and user actions.

import { useEffect, useState, useCallback, useMemo, useRef } from "react";
import Link from "next/link";
import {
  Calculator,
  Play,
  RefreshCw,
  Lock,
  CheckCircle2,
  AlertCircle,
  AlertTriangle,
  Calendar,
  DollarSign,
  TrendingUp,
  Layers,
  Users,
  Search,
  Filter,
  Eye,
  FileText,
  FileSpreadsheet,
  Clock,
  Sliders,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import { useAppToast } from "@/Contexts/ToastContext";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import Pagination from "@/components/data/Pagination";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import { ConfirmDialog } from "@/components/dialogs/ConfirmDialog";
import { FormDialog } from "@/components/dialogs/FormDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton, OutlineButton, buttonVariants } from "@/components/ui/button";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { normalizeApiError } from "@/utils/error";
import { formatDateTimeAmPm, formatPeriodDateTimeRange } from "@/utils/datetime";
import { formatCurrency, formatDays, formatMinutes } from "@/utils/formatters";
import {
  getOvertimePolicyLabel,
  getUnpaidLeavePolicyLabel,
  getMissingAttendancePolicyLabel,
  getPayrollIssueGuidance,
} from "@/utils/payrollLabels";
import {
  normalizeReadinessPayload,
  normalizePeriodSummary,
  normalizePayrollRecordRow,
  normalizePreviewPayload,
  normalizeRecordDetailsPayload,
  NormalizedRecordDetails,
  NormalizedReadinessInfo,
  NormalizedPeriodSummary,
  NormalizedPreviewData,
} from "@/utils/payrollProcessingMappers";
import { cn } from "@/lib/utils";

interface PayrollPeriodOption {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
  startDate: string;
  endDate: string;
  paymentDate: string | null;
  status: string;
  isActive: boolean;
  totalEligibleCount?: number;
  processedCount?: number;
  finalizedCount?: number;
  errorCount?: number;
}

interface PeriodSummary {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  periodStatus: string;
  startDate: string;
  endDate: string;
  totalEligibleCount: number;
  draftCount: number;
  finalizedCount: number;
  pendingCount: number;
  errorCount: number;
  warningCount: number;
  totalBasicSalary: number;
  totalEarnings: number;
  totalAllowances: number;
  totalDeductions: number;
  totalGrossSalary: number;
  totalNetSalary: number;
  totalEmployeeContributions: number;
  totalEmployerContributions: number;
  totalEmployerPayrollCost: number;
}

interface PayrollRecordItem {
  payrollRecordID: number;
  payrollPeriodID: number;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  departmentID?: number;
  departmentName?: string;
  designationID?: number;
  designationName?: string;
  salaryHistoryID?: number;
  basicSalary: number;
  scheduledWorkingDays: number;
  workedDays: number;
  paidLeaveDays: number;
  unpaidLeaveDays: number;
  overtimeMinutes: number;
  overtimeAmount: number;
  totalEarnings: number;
  allowanceTotal: number;
  deductionTotal: number;
  grossSalary: number;
  netSalary: number;
  employerPayrollCost: number;
  payrollStatus: string;
  validationStatus: string;
  calculationVersion: number;
  processedDate?: string;
  isFinalized: boolean;
  errorCount?: number;
  warningCount?: number;
}

interface PayrollSettingsReadinessInfo {
  isReady: boolean;
  activeCount: number;
  activeSettingCode?: string | null;
  activeSettingName?: string | null;
  issues?: { code: string; message: string; severity: string }[];
}

interface ActivePolicyInfo {
  settingID: number;
  settingCode: string;
  settingName: string;
  standardDailyHours: number;
  overtimeMultiplier: number;
  overtimeCalculationPolicy: string;
  unpaidLeaveCalculationPolicy: string;
  missingAttendancePolicy: string;
  requireApprovedAttendance: boolean;
  requireApprovedOvertime: boolean;
}

interface PayrollPreviewKPIs {
  totalEligibleEmployees: number;
  readyCount: number;
  blockedCount: number;
  totalEstimatedGross: number;
  totalEstimatedDeductions: number;
  totalEstimatedNet: number;
  totalEstimatedEmployerCost: number;
  totalEstimatedOvertimeMinutes: number;
  totalEstimatedOvertimeAmount: number;
  totalEstimatedUnpaidLeaveDeduction: number;
}

interface PayrollPreviewEmployeeItem {
  employeeID: number;
  employeeNumber: string;
  fullName: string;
  departmentName?: string | null;
  designationName?: string | null;
  basicSalary: number;
  scheduledWorkingDays: number;
  workedDays: number;
  overtimeMinutes: number;
  estimatedOvertimeAmount: number;
  estimatedGrossSalary: number;
  estimatedDeductions: number;
  estimatedNetSalary: number;
  estimatedEmployerCost: number;
  estimatedUnpaidLeaveDeduction: number;
  readinessStatus: string;
  blockingReason?: string | null;
}

interface PayrollPreviewData {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  startDate: string;
  endDate: string;
  kpis: PayrollPreviewKPIs;
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  employees: PayrollPreviewEmployeeItem[];
}

// Renders the payroll processing page interface and coordinates its data and user interactions.
export default function PayrollProcessingPage() {
  const [readiness, setReadiness] = useState<NormalizedReadinessInfo | null>(null);
  const [readinessStatus, setReadinessStatus] = useState<"loading" | "ready" | "blocked" | "error">("loading");
  const [readinessError, setReadinessError] = useState<string | null>(null);
  const [periods, setPeriods] = useState<PayrollPeriodOption[]>([]);
  const [selectedPeriodId, setSelectedPeriodId] = useState<number | null>(null);
  const [summary, setSummary] = useState<NormalizedPeriodSummary | null>(null);
  const [records, setRecords] = useState<PayrollRecordItem[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);

  // Filters & Pagination
  const [selectedEmployee, setSelectedEmployee] = useState<EmployeeLookupItem | null>(null);
  const [statusFilter, setStatusFilter] = useState<string>("ALL");
  const [validationFilter, setValidationFilter] = useState<string>("ALL");
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [pageNumber, setPageNumber] = useState<number>(1);
  const pageSize = 50;

  // Modals & Drawers
  const [detailsRecordId, setDetailsRecordId] = useState<number | null>(null);
  const handledQueryRecordRef = useRef<number | null>(null);
  const [detailsData, setDetailsData] = useState<NormalizedRecordDetails | null>(null);
  const [detailsError, setDetailsError] = useState<string | null>(null);
  const [loadingDetails, setLoadingDetails] = useState<boolean>(false);
  const [overrideDays, setOverrideDays] = useState<string>("");

  const [showBatchModal, setShowBatchModal] = useState<boolean>(false);
  const [showFinalizeModal, setShowFinalizeModal] = useState<boolean>(false);
  const [showPolicyDetails, setShowPolicyDetails] = useState<boolean>(false);
  const [finalizeNotes, setFinalizeNotes] = useState<string>("");

  // Policy & Preview State
  const [activePolicy, setActivePolicy] = useState<ActivePolicyInfo | null>(null);
  const [showPreviewModal, setShowPreviewModal] = useState<boolean>(false);
  const [loadingPreview, setLoadingPreview] = useState<boolean>(false);
  const [previewData, setPreviewData] = useState<NormalizedPreviewData | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const [previewFilter, setPreviewFilter] = useState<string>("ALL");
  const [previewPage, setPreviewPage] = useState<number>(1);
  const previewReqIdRef = useRef<number>(0);

  // EPF / ETF Reconciliation Report Modal
  const [showEpfEtfReportModal, setShowEpfEtfReportModal] = useState<boolean>(false);
  const [loadingEpfEtfReport, setLoadingEpfEtfReport] = useState<boolean>(false);
  const [exportingEpfEtfExcel, setExportingEpfEtfExcel] = useState<boolean>(false);
  const [epfEtfReportError, setEpfEtfReportError] = useState<string | null>(null);
  const [epfEtfReportData, setEpfEtfReportData] = useState<{
    summary: Record<string, unknown> | null;
    rows: Record<string, unknown>[];
  } | null>(null);

  // Loading & Alerts
  const [loading, setLoading] = useState<boolean>(false);
  const [processingAction, setProcessingAction] = useState<string | null>(null);
  const toast = useAppToast();
  const setMessage = useCallback((val: { text: string; type: "success" | "error" | "warning" } | null) => {
    if (val) {
      if (val.type === "success") {
        toast.success(val.text);
      } else if (val.type === "warning") {
        toast.warning(val.text);
      } else {
        toast.error(val.text);
      }
    }
  }, [toast]);
  const [refreshTrigger, setRefreshTrigger] = useState<number>(0);

  const handleOpenEpfEtfReport = useCallback(async () => {
    if (!selectedPeriodId) return;
    setShowEpfEtfReportModal(true);
    setLoadingEpfEtfReport(true);
    setEpfEtfReportError(null);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(
        `${baseUrl}/api/PayrollProcessing/GetEpfEtfReport?payrollPeriodId=${selectedPeriodId}`,
        { credentials: "include" }
      );
      const json = await res.json().catch(() => ({}));
      if (!res.ok || !json?.success) {
        const msg = json?.message || `Failed to load EPF & ETF reconciliation report (HTTP ${res.status}).`;
        setEpfEtfReportError(msg);
        toast.error(msg);
        setEpfEtfReportData(null);
        return;
      }
      setEpfEtfReportData({
        summary: json.data?.summary ?? null,
        rows: Array.isArray(json.data?.rows) ? json.data.rows : [],
      });
    } catch {
      const msg = "Failed to load EPF & ETF reconciliation report.";
      setEpfEtfReportError(msg);
      toast.error(msg);
      setEpfEtfReportData(null);
    } finally {
      setLoadingEpfEtfReport(false);
    }
  }, [selectedPeriodId, toast]);

  const handleDownloadEpfEtfCsv = useCallback(() => {
    if (!epfEtfReportData || epfEtfReportData.rows.length === 0) return;
    const headers = [
      "Employee Number",
      "Employee Name",
      "EPF No",
      "ETF No",
      "Department",
      "EPF Qualifying Earnings (LKR)",
      "Employee EPF 8% (LKR)",
      "Employer EPF 12% (LKR)",
      "Total EPF 20% (LKR)",
      "ETF Qualifying Earnings (LKR)",
      "Employer ETF 3% (LKR)",
      "Total Remittance (LKR)",
      "Status",
    ];
    /** Escapes a value so it can be safely included in a generated CSV row. */
    const escapeCsv = (val: unknown) => {
      const s = String(val ?? "");
      return s.includes(",") || s.includes('"') || s.includes("\n")
        ? `"${s.replace(/"/g, '""')}"`
        : s;
    };
    const lines = [
      headers.join(","),
      ...epfEtfReportData.rows.map((r) =>
        [
          r.employeeNumber ?? r.EmployeeNumber ?? "",
          r.employeeName ?? r.EmployeeName ?? "",
          r.epfNumber ?? r.EPFNumber ?? "",
          r.etfNumber ?? r.ETFNumber ?? "",
          r.departmentName ?? r.DepartmentName ?? "",
          Number(r.epfQualifyingEarnings ?? r.EpfQualifyingEarnings ?? 0).toFixed(2),
          Number(r.employeeEpfAmount ?? r.EmployeeEpfAmount ?? 0).toFixed(2),
          Number(r.employerEpfAmount ?? r.EmployerEpfAmount ?? 0).toFixed(2),
          Number(r.totalEpfAmount ?? r.TotalEpfAmount ?? 0).toFixed(2),
          Number(r.etfQualifyingEarnings ?? r.EtfQualifyingEarnings ?? 0).toFixed(2),
          Number(r.employerEtfAmount ?? r.EmployerEtfAmount ?? 0).toFixed(2),
          Number(r.totalStatutoryRemittance ?? r.TotalStatutoryRemittance ?? 0).toFixed(2),
          r.payrollStatus ?? r.PayrollStatus ?? "",
        ]
          .map(escapeCsv)
          .join(",")
      ),
    ];
    const blob = new Blob([lines.join("\n")], { type: "text/csv;charset=utf-8;" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    const periodCode = periods.find((p) => p.payrollPeriodID === selectedPeriodId)?.periodCode;
    link.download = `EPF_ETF_Reconciliation_${periodCode || selectedPeriodId}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  }, [epfEtfReportData, periods, selectedPeriodId]);

  const handleDownloadEpfEtfExcel = useCallback(async () => {
    if (!selectedPeriodId) return;
    setExportingEpfEtfExcel(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(
        `${baseUrl}/api/PayrollProcessing/ExportEpfEtfExcel?payrollPeriodId=${selectedPeriodId}`,
        { credentials: "include" }
      );
      if (!res.ok) {
        const json = await res.json().catch(() => ({}));
        toast.error(json?.message || `Failed to export EPF & ETF Excel report (HTTP ${res.status}).`);
        return;
      }
      const blob = await res.blob();
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      const periodCode = periods.find((p) => p.payrollPeriodID === selectedPeriodId)?.periodCode;
      link.download = `EPF_ETF_Reconciliation_${periodCode || selectedPeriodId}.xlsx`;
      link.click();
      URL.revokeObjectURL(url);
    } catch {
      toast.error("Failed to export EPF & ETF Excel report.");
    } finally {
      setExportingEpfEtfExcel(false);
    }
  }, [periods, selectedPeriodId, toast]);

  // Load Record Details
  const handleOpenDetails = useCallback(async (recordId: number) => {
    setDetailsRecordId(recordId);
    setDetailsData(null);
    setDetailsError(null);
    setLoadingDetails(true);
    setOverrideDays("");
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(
        `${baseUrl}/api/PayrollProcessing/GetRecordDetails?payrollRecordId=${recordId}`,
        { credentials: "include" }
      );
      let json: unknown = null;
      try {
        json = await res.json();
      } catch {
        json = null;
      }
      if (!res.ok) {
        const msg =
          json && typeof json === "object" && typeof (json as { message?: unknown }).message === "string"
            ? (json as { message: string }).message
            : `Failed to load payroll record details (HTTP ${res.status}).`;
        throw new Error(msg);
      }
      const parsed = normalizeRecordDetailsPayload(json);
      if (!parsed.ok) {
        setDetailsError(parsed.error);
        return;
      }
      setDetailsData(parsed.data);
      setOverrideDays(String(parsed.data.header.scheduledWorkingDays));
    } catch (err: unknown) {
      setDetailsError(normalizeApiError(err, "Failed to load record details"));
    } finally {
      setLoadingDetails(false);
    }
  }, []);

  // Load Periods
  useEffect(() => {
    let ignore = false;
    // Loads the data needed for fetch periods.
    async function fetchPeriods() {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/PayrollProcessing/GetProcessingPeriods?status=ALL`, {
          credentials: "include",
        });

        if (!res.ok) {
          const errorData = await res.json().catch(() => null);

          if (res.status === 401) {
            throw new Error("Your session has expired. Please log in again.");
          }

          if (res.status === 403) {
            throw new Error(
              errorData?.message ||
              "You do not have permission to access Payroll Processing."
            );
          }

          throw new Error(
            errorData?.message ||
            `Failed to load payroll periods. HTTP ${res.status}`
          );
        }

        const json = await res.json();
        const rawList = Array.isArray(json.data) ? (json.data as Record<string, unknown>[]) : [];
        const list: PayrollPeriodOption[] = rawList.map((item) => ({
          payrollPeriodID: Number(item.payrollPeriodID ?? item.PayrollPeriodID ?? 0),
          periodCode: String(item.periodCode ?? item.PeriodCode ?? ""),
          periodName: String(item.periodName ?? item.PeriodName ?? ""),
          payrollYear: Number(item.payrollYear ?? item.PayrollYear ?? 0),
          payrollMonth: Number(item.payrollMonth ?? item.PayrollMonth ?? 0),
          startDate: String(item.startDate ?? item.StartDate ?? ""),
          endDate: String(item.endDate ?? item.EndDate ?? ""),
          paymentDate: item.paymentDate ?? item.PaymentDate ? String(item.paymentDate ?? item.PaymentDate) : null,
          status: String(item.status ?? item.Status ?? ""),
          isActive: Boolean(item.isActive ?? item.IsActive ?? true),
          totalEligibleCount: Number(item.totalEligibleCount ?? item.TotalEligibleCount ?? 0),
          processedCount: Number(item.processedCount ?? item.ProcessedCount ?? 0),
          finalizedCount: Number(item.finalizedCount ?? item.FinalizedCount ?? 0),
          errorCount: Number(item.errorCount ?? item.ErrorCount ?? 0),
        }));

        if (!ignore) {
          setPeriods(list);
          if (list.length === 0) {
            setMessage({
              text: "No payroll periods are available. Create and open a payroll period before processing payroll.",
              type: "warning",
            });
            setSelectedPeriodId(null);
          } else {
            const urlParams = typeof window !== "undefined" ? new URLSearchParams(window.location.search) : null;
            const queryPeriodId = urlParams ? Number(urlParams.get("periodId")) : NaN;
            const queryRecordId = urlParams ? Number(urlParams.get("recordId")) : NaN;

            setSelectedPeriodId((prev) => {
              if (Number.isFinite(queryPeriodId) && queryPeriodId > 0 && list.some((p) => p.payrollPeriodID === queryPeriodId)) {
                return queryPeriodId;
              }
              if (prev && list.some((p) => p.payrollPeriodID === prev)) return prev;
              const active = list.find((p) => p.status === "OPEN" || p.status === "PROCESSING") || list[0];
              return active.payrollPeriodID;
            });

            if (Number.isFinite(queryRecordId) && queryRecordId > 0 && handledQueryRecordRef.current !== queryRecordId) {
              handledQueryRecordRef.current = queryRecordId;
              void Promise.resolve().then(() => handleOpenDetails(queryRecordId));
            }
          }
        }
      } catch (err: unknown) {
        if (!ignore) {
          setMessage({ text: normalizeApiError(err, "Failed to load payroll periods."), type: "error" });
          setPeriods([]);
          setSelectedPeriodId(null);
        }
      }
    }

    // Loads the data needed for fetch readiness.
    async function fetchReadiness() {
      if (!ignore) {
        setReadinessStatus("loading");
        setReadinessError(null);
      }
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/PayrollSettings/readiness`, { credentials: "include" });
        const json = await res.json().catch(() => null);
        if (!res.ok) {
          throw new Error(json?.message || `Failed to verify payroll settings (HTTP ${res.status}).`);
        }
        const normalized = normalizeReadinessPayload(json);
        if (!normalized) {
          throw new Error("Received an invalid readiness response from the server.");
        }
        if (!ignore) {
          setReadiness(normalized);
          setReadinessStatus(normalized.isReady ? "ready" : "blocked");
        }
      } catch (err: unknown) {
        console.error("Failed to check payroll settings readiness:", err);
        if (!ignore) {
          setReadiness(null);
          setReadinessStatus("error");
          setReadinessError(normalizeApiError(err, "Unable to verify payroll settings readiness."));
        }
      }
    }

    // Loads the data needed for fetch active policy.
    async function fetchActivePolicy() {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/PayrollSettings/active`, { credentials: "include" });
        if (res.ok) {
          const json = await res.json();
          if (!ignore && json.data) setActivePolicy(json.data);
        }
      } catch (err) {
        console.error("Failed to fetch active payroll settings:", err);
      }
    }

    fetchPeriods();
    fetchReadiness();
    fetchActivePolicy();
    return () => {
      ignore = true;
    };
  }, [refreshTrigger]);

  // Load Period Summary & Results
  useEffect(() => {
    if (!selectedPeriodId) return;
    let ignore = false;

    // Loads the data needed for fetch period data.
    async function fetchPeriodData() {
      setLoading(true);
      try {
        const baseUrl = await getApiBaseUrl();

        // Summary
        const sumRes = await fetch(
          `${baseUrl}/api/PayrollProcessing/GetSummary?payrollPeriodId=${selectedPeriodId}`,
          { credentials: "include" }
        );
        if (sumRes.ok) {
          const sJson = await sumRes.json();
          if (!ignore) {
            setSummary(normalizePeriodSummary(sJson?.data ?? null));
          }
        } else if (!ignore) {
          setSummary(null);
        }

        // Results
        let url = `${baseUrl}/api/PayrollProcessing/GetResults?payrollPeriodId=${selectedPeriodId}&pageNumber=${pageNumber}&pageSize=${pageSize}`;
        if (statusFilter && statusFilter !== "ALL") url += `&status=${encodeURIComponent(statusFilter)}`;
        if (validationFilter && validationFilter !== "ALL")
          url += `&validationFilter=${encodeURIComponent(validationFilter)}`;
        if (searchTerm) url += `&searchTerm=${encodeURIComponent(searchTerm)}`;
        if (selectedEmployee) url += `&employeeId=${selectedEmployee.employeeID}`;

        const resResults = await fetch(url, { credentials: "include" });
        if (resResults.ok) {
          const rJson = await resResults.json();
          const rawRows = Array.isArray(rJson?.data) ? (rJson.data as Record<string, unknown>[]) : [];
          if (!ignore) {
            setRecords(rawRows.map((row) => normalizePayrollRecordRow(row)));
            setTotalRecords(Number(rJson?.totalRecords ?? rJson?.TotalRecords ?? 0) || 0);
          }
        }
      } catch (err: unknown) {
        if (!ignore) {
          setMessage({ text: normalizeApiError(err, "Error loading period data"), type: "error" });
        }
      } finally {
        if (!ignore) {
          setLoading(false);
        }
      }
    }

    fetchPeriodData();
    return () => {
      ignore = true;
    };
  }, [selectedPeriodId, statusFilter, validationFilter, searchTerm, selectedEmployee, pageNumber, refreshTrigger]);

  const triggerRefresh = useCallback(() => {
    setRefreshTrigger((prev) => prev + 1);
  }, []);

  // Handles the close details workflow.
  const handleCloseDetails = () => {
    setDetailsRecordId(null);
    setDetailsData(null);
    setDetailsError(null);
  };

  // Process Single Employee
  const handleProcessSingle = async (employeeId: number) => {
    if (!selectedPeriodId) return;
    setProcessingAction(`single-${employeeId}`);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollProcessing/ProcessEmployee`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollPeriodID: selectedPeriodId,
          employeeID: employeeId,
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to process employee payroll.");
      }

      setMessage({ text: "Employee payroll processed successfully.", type: "success" });
      triggerRefresh();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error processing employee"), type: "error" });
    } finally {
      setProcessingAction(null);
    }
  };

  // Recalculate Record
  const handleRecalculateRecord = useCallback(async (recordId: number, employeeId: number) => {
    if (!selectedPeriodId) return;
    setProcessingAction(`recalc-${recordId}`);
    try {
      const baseUrl = await getApiBaseUrl();
      const parsedOverride = overrideDays ? parseFloat(overrideDays) : null;

      const res = await fetch(`${baseUrl}/api/PayrollProcessing/RecalculateRecord`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollRecordID: recordId,
          payrollPeriodID: selectedPeriodId,
          employeeID: employeeId,
          scheduledWorkingDaysOverride: parsedOverride && parsedOverride > 0 ? parsedOverride : null,
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to recalculate payroll record.");
      }

      setMessage({ text: "Payroll record recalculated successfully.", type: "success" });
      triggerRefresh();
      if (detailsRecordId === recordId) {
        await handleOpenDetails(recordId);
      }
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error recalculating record"), type: "error" });
    } finally {
      setProcessingAction(null);
    }
  }, [detailsRecordId, overrideDays, selectedPeriodId, triggerRefresh]);

  // Finalize Single Record
  const handleFinalizeRecord = useCallback(async (recordId: number, employeeId: number) => {
    if (!selectedPeriodId) return;
    setProcessingAction(`finalize-${recordId}`);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollProcessing/FinalizeRecord`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollRecordID: recordId,
          payrollPeriodID: selectedPeriodId,
          employeeID: employeeId,
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to finalize payroll record.");
      }

      setMessage({ text: "Payroll record finalized and locked.", type: "success" });
      triggerRefresh();
      if (detailsRecordId === recordId) {
        await handleOpenDetails(recordId);
      }
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error finalizing record"), type: "error" });
    } finally {
      setProcessingAction(null);
    }
  }, [detailsRecordId, selectedPeriodId, triggerRefresh]);

  // Run Batch Calculation (Supports all or ready-only)
  const handleRunBatch = async (processReadyOnly: boolean = false) => {
    if (!selectedPeriodId) return;
    setProcessingAction(processReadyOnly ? "batch-ready" : "batch");
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollProcessing/ProcessBatch`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollPeriodID: selectedPeriodId,
          employeeIDs: null,
          departmentID: null,
          processReadyOnly: processReadyOnly,
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Batch calculation failed.");
      }

      setShowBatchModal(false);
      setShowPreviewModal(false);
      const failures = json.data?.failureCount ?? json.data?.failedCount ?? 0;
      setMessage({
        text: `Batch processing complete. Processed: ${json.data?.processedCount || 0}, Errors: ${failures}`,
        type: failures > 0 ? "warning" : "success",
      });
      triggerRefresh();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error during batch processing"), type: "error" });
    } finally {
      setProcessingAction(null);
    }
  };

  // Open Preview Modal
  const handleOpenPreview = useCallback(async (filter: string = "ALL", page: number = 1) => {
    if (!selectedPeriodId) return;
    const reqId = ++previewReqIdRef.current;
    setLoadingPreview(true);
    setPreviewError(null);
    setShowPreviewModal(true);
    setPreviewFilter(filter);
    setPreviewPage(page);
    try {
      const baseUrl = await getApiBaseUrl();
      const params = new URLSearchParams({
        payrollPeriodId: String(selectedPeriodId),
        readinessStatus: filter,
        pageNumber: String(page),
        pageSize: "10",
      });
      if (selectedEmployee?.employeeNumber) {
        params.set("searchTerm", selectedEmployee.employeeNumber);
      } else if (searchTerm.trim()) {
        params.set("searchTerm", searchTerm.trim());
      }
      const res = await fetch(`${baseUrl}/api/PayrollProcessing/GetPreview?${params.toString()}`, {
        credentials: "include",
      });
      if (reqId !== previewReqIdRef.current) return;
      if (res.ok) {
        const json = await res.json().catch(() => null);
        const normalized = normalizePreviewPayload(json);
        if (!normalized) {
          const msg = "Preview response was incomplete or invalid. Please retry.";
          setPreviewData(null);
          setPreviewError(msg);
          setMessage({ text: msg, type: "error" });
        } else {
          setPreviewData(normalized);
          setPreviewError(null);
        }
      } else {
        const errJson = await res.json().catch(() => null);
        const msg = errJson?.message || `Failed to load payroll preview (HTTP ${res.status}).`;
        setPreviewData(null);
        setPreviewError(msg);
        setMessage({ text: msg, type: "error" });
      }
    } catch (err: unknown) {
      if (reqId !== previewReqIdRef.current) return;
      const msg = normalizeApiError(err, "Failed to load payroll preview.");
      setPreviewData(null);
      setPreviewError(msg);
      setMessage({ text: msg, type: "error" });
    } finally {
      if (reqId === previewReqIdRef.current) {
        setLoadingPreview(false);
      }
    }
  }, [selectedPeriodId, selectedEmployee, searchTerm]);

  // Finalize Period
  const handleFinalizePeriod = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedPeriodId) return;
    setProcessingAction("finalize-period");
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollProcessing/FinalizePeriod`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollPeriodID: selectedPeriodId,
          notes: finalizeNotes || null,
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to finalize payroll period.");
      }

      setShowFinalizeModal(false);
      setMessage({
        text: "Payroll period and all associated records have been permanently finalized and locked.",
        type: "success",
      });
      triggerRefresh();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error finalizing period"), type: "error" });
    } finally {
      setProcessingAction(null);
    }
  };

  const selectedPeriod = useMemo(() => {
    return periods.find((p) => p.payrollPeriodID === selectedPeriodId) || null;
  }, [periods, selectedPeriodId]);

  const periodOptions: SearchableSelectOption[] = useMemo(() => {
    return periods.map((p) => ({
      value: String(p.payrollPeriodID),
      label: p.periodName,
      description: `${p.periodCode} · ${p.status}`,
      keywords: [
        p.periodCode,
        p.periodName,
        String(p.payrollYear),
        String(p.payrollMonth),
        p.status,
      ],
    }));
  }, [periods]);

  const isPeriodFinalized = selectedPeriod?.status === "FINALIZED";
  const isPeriodCalculable =
    selectedPeriod?.status === "OPEN" ||
    selectedPeriod?.status === "PROCESSING" ||
    selectedPeriod?.status === "REVIEWED";
  const isSettingsReady = readinessStatus === "ready" && Boolean(readiness?.isReady);
  const canCalculate = Boolean(selectedPeriod && isPeriodCalculable && isSettingsReady);

  // DataTable column definitions
  const columns: ColumnDef<PayrollRecordItem>[] = useMemo(() => [
    {
      key: "employee",
      header: "Employee",
      render: (r) => (
        <div>
          <span className="font-semibold text-blue-600 block">{r.employeeNumber}</span>
          <span className="text-slate-800 font-medium">{r.employeeName}</span>
        </div>
      ),
    },
    {
      key: "department",
      header: "Department / Designation",
      render: (r) => (
        <div>
          <span className="text-slate-700 block">{r.departmentName || "Unassigned"}</span>
          <span className="text-[11px] text-slate-400">{r.designationName || "Staff"}</span>
        </div>
      ),
    },
    {
      key: "basicSalary",
      header: "Basic (LKR)",
      align: "right",
      render: (r) => (
        <span className="font-medium text-slate-800">
          {Number(r.basicSalary).toLocaleString(undefined, { minimumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "days",
      header: "Days (Sched/Work)",
      align: "center",
      render: (r) => (
        <div className="text-slate-600">
          <span>{r.scheduledWorkingDays}</span> /{" "}
          <span className="font-semibold text-slate-800">{r.workedDays}</span>
          {r.unpaidLeaveDays > 0 && (
            <span className="block text-[10px] text-rose-600 font-medium">
              {r.unpaidLeaveDays}d unpaid
            </span>
          )}
        </div>
      ),
    },
    {
      key: "allowances",
      header: "Allowances",
      align: "right",
      render: (r) => (
        <span className="text-emerald-700 font-medium">
          +{Number(r.totalEarnings).toLocaleString(undefined, { minimumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "deductions",
      header: "Deductions",
      align: "right",
      render: (r) => (
        <span className="text-rose-700 font-medium">
          -{Number(r.deductionTotal).toLocaleString(undefined, { minimumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "grossSalary",
      header: "Gross (LKR)",
      align: "right",
      render: (r) => (
        <span className="font-semibold text-slate-900">
          {Number(r.grossSalary).toLocaleString(undefined, { minimumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "netSalary",
      header: "Net (LKR)",
      align: "right",
      render: (r) => (
        <span className="font-bold text-emerald-700">
          {Number(r.netSalary).toLocaleString(undefined, { minimumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      align: "center",
      render: (r) => (
        <StatusBadge
          status={r.isFinalized ? "active" : "pending"}
          label={r.payrollStatus}
        />
      ),
    },
    {
      key: "validation",
      header: "Validation",
      align: "center",
      render: (r) => (
        <StatusBadge
          status={
            r.validationStatus === "ERROR"
              ? "error"
              : r.validationStatus === "WARNING"
              ? "warning"
              : "active"
          }
          label={r.validationStatus === "VALID" ? "Valid" : r.validationStatus}
        />
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "center",
      render: (r) => (
        <div className="flex items-center justify-center gap-1.5 whitespace-nowrap">
          <button
            type="button"
            onClick={() => handleOpenDetails(r.payrollRecordID)}
            className="p-1 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded-lg transition-colors"
            title="View breakdown & snapshot"
          >
            <Eye className="w-4 h-4" />
          </button>

          {!r.isFinalized && !isPeriodFinalized && (
            <>
              <button
                type="button"
                onClick={() => handleRecalculateRecord(r.payrollRecordID, r.employeeID)}
                disabled={processingAction === `recalc-${r.payrollRecordID}`}
                className="p-1 text-slate-500 hover:text-indigo-600 hover:bg-indigo-50 rounded-lg transition-colors"
                title="Recalculate record"
              >
                <RefreshCw
                  className={`w-4 h-4 ${
                    processingAction === `recalc-${r.payrollRecordID}` ? "animate-spin" : ""
                  }`}
                />
              </button>

              <button
                type="button"
                onClick={() => handleFinalizeRecord(r.payrollRecordID, r.employeeID)}
                disabled={
                  r.validationStatus === "ERROR" ||
                  processingAction === `finalize-${r.payrollRecordID}`
                }
                className={`p-1 rounded-lg transition-colors ${
                  r.validationStatus === "ERROR"
                    ? "text-slate-300 cursor-not-allowed"
                    : "text-slate-500 hover:text-purple-600 hover:bg-purple-50"
                }`}
                title={
                  r.validationStatus === "ERROR"
                    ? "Cannot finalize with errors"
                    : "Finalize this employee record"
                }
              >
                <Lock className="w-4 h-4" />
              </button>
            </>
          )}
        </div>
      ),
    },
  ], [handleFinalizeRecord, handleRecalculateRecord, isPeriodFinalized, processingAction]);

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.PAYROLL_PROCESSING}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<Calculator className="w-4 h-4" />}
          breadcrumbs={["Payroll", "Calculate Payroll"]}
          pageTitle="Calculate Payroll"
          description="Select a period, check readiness, calculate salaries, review results, finalize, and generate payslips."
          onRefresh={triggerRefresh}
          isRefreshing={loading}
          actions={
            isPeriodFinalized ? (
              <Link
                href="/main/payroll/payslips"
                className="inline-flex items-center gap-1.5 px-3.5 py-2 bg-blue-600 hover:bg-blue-700 text-white text-xs font-semibold rounded-lg shadow-xs transition-colors"
              >
                <FileText className="w-3.5 h-3.5" />
                <span>Generate Payslips</span>
              </Link>
            ) : (
              <PrimaryButton
                onClick={() => setShowBatchModal(true)}
                disabled={loading || !canCalculate || processingAction === "batch"}
              >
                <Play className="w-3.5 h-3.5 fill-white" />
                Calculate Payroll
              </PrimaryButton>
            )
          }
        />

        {/* Payroll Settings Readiness Error (Failed API Request) */}
        {readinessStatus === "error" && (
          <AppAlert
            variant="error"
            title="Unable to Verify Payroll Settings"
            message={
              <div className="flex flex-wrap items-center justify-between gap-3">
                <span>{readinessError || "Could not check payroll settings readiness."}</span>
                <SecondaryButton onClick={triggerRefresh} className="bg-white">
                  <RefreshCw className="w-3.5 h-3.5" />
                  Retry
                </SecondaryButton>
              </div>
            }
          />
        )}

        {/* Payroll Settings Readiness Blocker (Server Confirmed Not Ready) */}
        {readinessStatus === "blocked" && readiness && !readiness.isReady && (
          <AppAlert
            variant="warning"
            title={readiness.activeCount > 0 ? "Payroll Settings Incomplete" : "Payroll Settings Required"}
            message={
              <div className="space-y-2">
                <p>
                  {readiness.activeCount > 0
                    ? "The active payroll policy has incomplete rules that must be resolved before calculating payroll."
                    : "An active payroll settings configuration is required before calculating payroll."}
                </p>
                {readiness.issues.length > 0 && (
                  <ul className="list-disc pl-4 space-y-1 text-xs">
                    {readiness.issues.map((iss, i) => {
                      const guide = getPayrollIssueGuidance(iss.code, iss.message);
                      return (
                        <li key={iss.code != null ? `proc-iss-${iss.code}-${i}` : `proc-iss-idx-${i}`}>
                          <strong>{guide.title}:</strong> {guide.description}
                        </li>
                      );
                    })}
                  </ul>
                )}
                <div className="pt-1">
                  <Link
                    href="/main/payroll/settings"
                    className={buttonVariants({ variant: "warning", size: "sm" })}
                  >
                    <Sliders className="w-3.5 h-3.5" />
                    <span>Open Payroll Settings</span>
                  </Link>
                </div>
              </div>
            }
          />
        )}

        {/* Active Policy Compact Summary + Expandable Technical Details */}
        {activePolicy && (
          /* Groups related information and controls into a visual section. */
          <AppCard className="p-3">
            <div className="flex flex-wrap items-center justify-between gap-3 text-xs">
              <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                <span className="font-semibold text-slate-900">{activePolicy.settingName}</span>
                <StatusBadge status="active" label="Active" size="sm" />
                <span className="text-slate-600">
                  {activePolicy.standardDailyHours} hrs/day
                </span>
                <span className="text-slate-300">•</span>
                <span className="text-slate-600">
                  Overtime: <strong className="text-slate-800">{getOvertimePolicyLabel(activePolicy.overtimeCalculationPolicy)} ({activePolicy.overtimeMultiplier}×)</strong>
                </span>
                <span className="text-slate-300">•</span>
                <span className="text-slate-600">
                  Unpaid leave: <strong className="text-slate-800">{getUnpaidLeavePolicyLabel(activePolicy.unpaidLeaveCalculationPolicy)}</strong>
                </span>
              </div>

              <div className="flex items-center gap-2 shrink-0">
                <button
                  type="button"
                  onClick={() => setShowPolicyDetails((v) => !v)}
                  className="text-xs font-medium text-slate-600 hover:text-slate-900 underline underline-offset-2"
                >
                  {showPolicyDetails ? "Hide details" : "View details"}
                </button>
                <Link
                  href="/main/payroll/settings"
                  className="px-2.5 py-1 text-xs font-semibold text-blue-700 bg-blue-50 hover:bg-blue-100 border border-blue-200 rounded-md transition-colors"
                >
                  Payroll Settings
                </Link>
              </div>
            </div>

            {showPolicyDetails && (
              <div className="mt-2.5 pt-2.5 border-t border-slate-100 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-2 text-[11px] text-slate-600">
                <div>
                  <span className="text-slate-400">Policy Code:</span>{" "}
                  <span className="font-mono font-semibold text-slate-800">{activePolicy.settingCode}</span>
                </div>
                <div>
                  <span className="text-slate-400">Overtime Rule:</span>{" "}
                  <span className="font-mono text-slate-800">{activePolicy.overtimeCalculationPolicy}</span>
                </div>
                <div>
                  <span className="text-slate-400">Unpaid Leave Rule:</span>{" "}
                  <span className="font-mono text-slate-800">{activePolicy.unpaidLeaveCalculationPolicy}</span>
                </div>
                <div>
                  <span className="text-slate-400">Missing Attendance:</span>{" "}
                  <span>{getMissingAttendancePolicyLabel(activePolicy.missingAttendancePolicy)}</span>{" "}
                  <span className="font-mono text-slate-400">({activePolicy.missingAttendancePolicy})</span>
                </div>
              </div>
            )}
          </AppCard>
        )}

        {/* Period Selector & Control Header */}
        <AppCard>
          <div className="flex flex-wrap items-center justify-between gap-4">
            <div className="flex flex-wrap items-center gap-3">
              <label htmlFor="period-selector" className="text-xs font-semibold text-slate-700 whitespace-nowrap">
                Payroll Period:
              </label>
              <div className="min-w-[280px]">
                <SmartSelect
                  id="period-selector"
                  mode="auto"
                  options={periodOptions}
                  value={selectedPeriodId ? String(selectedPeriodId) : null}
                  onValueChange={(val) => {
                    setSelectedPeriodId(val ? Number(val) : null);
                  }}
                  placeholder={
                    periods.length === 0
                      ? "No payroll periods available"
                      : "Select a payroll period..."
                  }
                  searchPlaceholder="Search by name, code, year, status..."
                  emptyMessage="No matching payroll periods found."
                  disabled={periods.length === 0}
                  clearable={false}
                  ariaLabel="Payroll Period Selector"
                />
              </div>

              {selectedPeriod && (
                <div className="flex items-center gap-2">
                  <StatusBadge
                    status={
                      selectedPeriod.status === "FINALIZED"
                        ? "active"
                        : selectedPeriod.status === "PROCESSING"
                        ? "info"
                        : "pending"
                    }
                    label={selectedPeriod.status}
                  />
                  <span className="text-xs text-slate-600 bg-slate-50 border border-slate-200/80 px-2.5 py-1 rounded-md flex items-center gap-1.5 font-medium shadow-2xs">
                    <Calendar className="w-3.5 h-3.5 text-slate-500 shrink-0" />
                    <span>{formatDateTimeAmPm(selectedPeriod.startDate, { isEndDate: false })}</span>
                    <span className="text-slate-400">to</span>
                    <span>{formatDateTimeAmPm(selectedPeriod.endDate, { isEndDate: true })}</span>
                  </span>
                </div>
              )}
            </div>

            {/* Workflow Sequence Actions */}
            <div className="flex flex-wrap items-center gap-2">
              {!isPeriodFinalized ? (
                <>
                  <SecondaryButton
                    onClick={() => handleOpenPreview("ALL", 1)}
                    disabled={loading || !canCalculate}
                  >
                    <Eye className="w-3.5 h-3.5" />
                    Check Readiness
                  </SecondaryButton>

                  <SecondaryButton
                    onClick={() => handleRunBatch(true)}
                    disabled={loading || !canCalculate || processingAction?.startsWith("batch")}
                    className="border-emerald-300 text-emerald-700 hover:bg-emerald-50"
                  >
                    <CheckCircle2 className="w-3.5 h-3.5 text-emerald-600" />
                    Calculate Ready Only
                  </SecondaryButton>

                  <PrimaryButton
                    onClick={() => setShowBatchModal(true)}
                    disabled={loading || !canCalculate || processingAction === "batch"}
                  >
                    <Play className="w-3.5 h-3.5 fill-white" />
                    Calculate All
                  </PrimaryButton>

                  <button
                    type="button"
                    onClick={() => setShowFinalizeModal(true)}
                    disabled={loading || !summary || summary.draftCount === 0 || summary.errorCount > 0}
                    className={`px-3.5 py-2 text-xs font-semibold rounded-lg flex items-center gap-1.5 shadow-xs transition-colors ${
                      summary && summary.draftCount > 0 && summary.errorCount === 0
                        ? "text-white bg-purple-600 hover:bg-purple-700"
                        : "text-slate-400 bg-slate-100 cursor-not-allowed"
                    }`}
                  >
                    <Lock className="w-3.5 h-3.5" />
                    Finalize Period
                  </button>
                </>
              ) : (
                <Link
                  href="/main/payroll/payslips"
                  className="px-3.5 py-2 text-xs font-semibold text-white bg-blue-600 hover:bg-blue-700 rounded-lg flex items-center gap-1.5 shadow-xs transition-colors"
                >
                  <FileText className="w-3.5 h-3.5" />
                  Generate Payslips
                </Link>
              )}
            </div>
          </div>

          {/* Inline Disabled Reason + Sequence Guidance */}
          <div className="mt-3 pt-2.5 border-t border-slate-100 flex flex-wrap items-center justify-between gap-2 text-[11px] text-slate-500">
            <div className="flex flex-wrap items-center gap-1.5">
              <span className="font-semibold text-slate-700">Steps:</span>
              <span className={selectedPeriod ? "text-emerald-700 font-medium" : "text-slate-700 font-semibold"}>1. Select period</span>
              <span>→</span>
              <span>2. Check readiness</span>
              <span>→</span>
              <span className={summary && summary.draftCount > 0 ? "text-emerald-700 font-medium" : ""}>3. Calculate</span>
              <span>→</span>
              <span>4. Review results</span>
              <span>→</span>
              <span className={isPeriodFinalized ? "text-emerald-700 font-medium" : ""}>5. Finalize</span>
              <span>→</span>
              <Link href="/main/payroll/payslips" className="text-blue-600 hover:underline font-medium">
                6. Generate payslips
              </Link>
            </div>

            {/* Reason beside disabled actions */}
            <div className="text-right">
              {periods.length === 0 ? (
                <span>
                  No open payroll periods.{" "}
                  <Link href="/main/payroll/periods" className="text-blue-600 hover:underline font-semibold">
                    Create or open a period
                  </Link>
                </span>
              ) : selectedPeriod && !isPeriodFinalized && !isPeriodCalculable ? (
                <span>
                  Period is in {selectedPeriod.status} status.{" "}
                  <Link href="/main/payroll/periods" className="text-blue-600 hover:underline font-semibold">
                    Open it in Payroll Periods
                  </Link>{" "}
                  to calculate.
                </span>
              ) : readinessStatus === "error" ? (
                <span className="text-rose-600 font-medium">
                  Calculation paused until settings readiness check succeeds.
                </span>
              ) : readinessStatus === "blocked" ? (
                <span>
                  Calculation disabled until{" "}
                  <Link href="/main/payroll/settings" className="text-amber-700 hover:underline font-semibold">
                    Payroll Settings
                  </Link>{" "}
                  are valid and active.
                </span>
              ) : !isPeriodFinalized && summary && summary.totalEligibleCount === 0 ? (
                <span>No eligible employees found for this period.</span>
              ) : !isPeriodFinalized && summary && summary.errorCount > 0 ? (
                <span className="text-rose-600 font-medium">
                  Finalize disabled: resolve {summary.errorCount} error(s) first.
                </span>
              ) : !isPeriodFinalized && summary && summary.draftCount === 0 ? (
                <span>Finalize disabled until at least 1 employee is calculated.</span>
              ) : null}
            </div>
          </div>
        </AppCard>

        {/* Clean 4-Card Summary */}
        {summary && (
          <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
            {/* Groups related information and controls into a visual section. */}
            <AppCard>
              <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Employees</div>
              <div className="text-xl font-bold text-slate-900 mt-1">
                {summary.draftCount + summary.finalizedCount}{" "}
                <span className="text-xs font-normal text-slate-500">of {summary.totalEligibleCount} eligible</span>
              </div>
              <div className="text-xs text-slate-500 mt-0.5">
                {summary.draftCount} calculated · {summary.finalizedCount} finalized
              </div>
            </AppCard>

            {/* Groups related information and controls into a visual section. */}
            <AppCard>
              <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Total Gross</div>
              <div className="text-lg font-bold text-slate-900 mt-1 truncate">
                {formatCurrency(summary.totalGrossSalary || 0, "LKR")}
              </div>
              <div className="text-xs text-slate-500 mt-0.5">Basic + allowances + overtime</div>
            </AppCard>

            {/* Groups related information and controls into a visual section. */}
            <AppCard>
              <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Total Net</div>
              <div className="text-lg font-bold text-emerald-700 mt-1 truncate">
                {formatCurrency(summary.totalNetSalary || 0, "LKR")}
              </div>
              <div className="text-xs text-slate-500 mt-0.5">Take-home pay</div>
            </AppCard>

            {/* Groups related information and controls into a visual section. */}
            <AppCard>
              <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Issues</div>
              <div className="flex items-center gap-2 mt-1">
                <span className={`text-base font-bold ${summary.errorCount > 0 ? "text-rose-600" : "text-emerald-700"}`}>
                  {summary.errorCount} {summary.errorCount === 1 ? "error" : "errors"}
                </span>
                <span className="text-slate-300">·</span>
                <span className={`text-sm font-semibold ${summary.warningCount > 0 ? "text-amber-600" : "text-slate-500"}`}>
                  {summary.warningCount} {summary.warningCount === 1 ? "warning" : "warnings"}
                </span>
              </div>
              <div className="text-xs text-slate-500 mt-0.5">
                {summary.errorCount > 0 ? "Resolve errors before finalizing" : "Ready for review"}
              </div>
            </AppCard>
          </div>
        )}

        {/* Period Statutory EPF & ETF Totals Bar */}
        {summary && (
          /* Groups related information and controls into a visual section. */
          <AppCard className="p-3 bg-slate-50/70">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex flex-wrap items-center gap-4 text-xs">
                <div>
                  <span className="text-slate-500">Employee EPF (8%):</span>{" "}
                  <span className="font-bold text-slate-900">
                    {formatCurrency(summary.totalEmployeeEpf || 0, "LKR")}
                  </span>
                </div>
                <div>
                  <span className="text-slate-500">Employer EPF (12%):</span>{" "}
                  <span className="font-bold text-slate-900">
                    {formatCurrency(summary.totalEmployerEpf || 0, "LKR")}
                  </span>
                </div>
                <div>
                  <span className="text-slate-500">Employer ETF (3%):</span>{" "}
                  <span className="font-bold text-slate-900">
                    {formatCurrency(summary.totalEmployerEtf || 0, "LKR")}
                  </span>
                </div>
                <div>
                  <span className="text-slate-500">Total Statutory Remittance:</span>{" "}
                  <span className="font-bold text-blue-700">
                    {formatCurrency(summary.totalStatutoryRemittance || 0, "LKR")}
                  </span>
                </div>
              </div>
              <SecondaryButton size="xs" onClick={handleOpenEpfEtfReport}>
                <FileText className="w-3.5 h-3.5" />
                EPF / ETF Report
              </SecondaryButton>
            </div>
          </AppCard>
        )}

        {/* Employee Lookup & Filter Bar */}
        <AppCard>
          <div className="space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex-1 min-w-[280px] max-w-xl">
                <EmployeeLookupField
                  label="Search / Focus Employee"
                  placeholder="Filter calculations for a specific employee..."
                  selectedEmployee={selectedEmployee}
                  onSelect={(emp) => {
                    setSelectedEmployee(emp);
                    setPageNumber(1);
                  }}
                  onClear={() => {
                    setSelectedEmployee(null);
                    setPageNumber(1);
                  }}
                  activeOnly={true}
                />
              </div>

              {selectedEmployee && !isPeriodFinalized && (
                <div className="flex items-center gap-2 self-end mb-1">
                  <PrimaryButton
                    onClick={() => handleProcessSingle(selectedEmployee.employeeID)}
                    disabled={loading || !canCalculate || processingAction === `single-${selectedEmployee.employeeID}`}
                  >
                    <Calculator className="w-3.5 h-3.5" />
                    Calculate {selectedEmployee.employeeNumber}
                  </PrimaryButton>
                </div>
              )}
            </div>

            {/* Filter Pills */}
            <div className="flex flex-wrap items-center justify-between gap-3 pt-3 border-t border-slate-100">
              <div className="flex flex-wrap items-center gap-2 text-xs">
                <span className="font-semibold text-slate-500 flex items-center gap-1">
                  <Filter className="w-3.5 h-3.5" /> Status:
                </span>
                {["ALL", "DRAFT", "FINALIZED"].map((st) => (
                  <button
                    key={`status-filter-${st}`}
                    type="button"
                    onClick={() => {
                      setStatusFilter(st);
                      setPageNumber(1);
                    }}
                    className={`px-3 py-1 rounded-lg font-medium transition-colors ${
                      statusFilter === st ? "bg-blue-600 text-white font-semibold" : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                    }`}
                  >
                    {st}
                  </button>
                ))}

                <span className="font-semibold text-slate-500 ml-3 flex items-center gap-1">Health:</span>
                {["ALL", "VALID", "WARNING", "ERROR"].map((vf) => (
                  <button
                    key={`validation-filter-${vf}`}
                    type="button"
                    onClick={() => {
                      setValidationFilter(vf);
                      setPageNumber(1);
                    }}
                    className={`px-3 py-1 rounded-lg font-medium transition-colors ${
                      validationFilter === vf
                        ? "bg-slate-800 text-white font-semibold"
                        : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                    }`}
                  >
                    {vf}
                  </button>
                ))}
              </div>

              <div className="relative min-w-[220px]">
                <Search className="w-3.5 h-3.5 text-slate-400 absolute left-3 top-2.5" />
                <input
                  type="text"
                  placeholder="Quick search code/name..."
                  value={searchTerm}
                  onChange={(e) => {
                    setSearchTerm(e.target.value);
                    setPageNumber(1);
                  }}
                  className="w-full pl-8 pr-3 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500"
                />
              </div>
            </div>
          </div>
        </AppCard>

        {/* Results Table */}
        <AppCard
          title={
            <div className="flex items-center gap-2">
              <FileText className="w-4 h-4 text-blue-600" />
              <span>Calculated Payroll Records ({totalRecords})</span>
            </div>
          }
        >
          {/* Displays the current records with the configured columns, loading state, and row actions. */}
          <DataTable<PayrollRecordItem>
            data={records}
            columns={columns}
            rowKey={(r, i) => r.payrollRecordID != null ? `payroll-record-${r.payrollRecordID}` : `payroll-rec-idx-${i}`}
            isLoading={loading}
            emptyTitle="No Payroll Records Processed"
            emptyDescription="No payroll records processed yet for this period. Click 'Run Batch Calculation' to compute payroll."
          />

          {totalRecords > pageSize && (
            <div className="mt-4">
              <Pagination
                currentPage={pageNumber}
                totalPages={Math.ceil(totalRecords / pageSize)}
                totalRecords={totalRecords}
                pageSize={pageSize}
                onPageChange={(p) => setPageNumber(p)}
              />
            </div>
          )}
        </AppCard>

        {/* Detailed Item Breakdown Dialog */}
        {detailsRecordId !== null && (
          /* Shows the complete details of the selected record. */
          <DetailsDialog
            open={detailsRecordId !== null}
            onOpenChange={(open) => {
              if (!open) handleCloseDetails();
            }}
            title="Payroll Record Breakdown"
            description={
              detailsData
                ? `Record #${detailsRecordId} • ${detailsData.header.employeeNumber} - ${detailsData.header.employeeName}`
                : `Record #${detailsRecordId}`
            }
            maxWidth="max-w-4xl"
          >
            <div className="space-y-6 text-xs">
              {loadingDetails ? (
                <div className="py-16 text-center text-slate-400 animate-pulse">Loading record details...</div>
              ) : detailsError || !detailsData ? (
                <AppAlert
                  variant="error"
                  title="Unable to show this payroll record"
                  message={
                    <div className="space-y-2">
                      <p>{detailsError ?? "Payroll record details are unavailable."}</p>
                      <SecondaryButton onClick={() => handleOpenDetails(detailsRecordId)}>
                        <RefreshCw className="w-3.5 h-3.5" />
                        Retry
                      </SecondaryButton>
                    </div>
                  }
                />
              ) : (
                <>
                  {/* Top KPI row */}
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                    <div className="p-3 bg-slate-50 rounded-xl border border-slate-200">
                      <span className="text-[10px] font-semibold uppercase text-slate-500">Basic Salary</span>
                      <div className="text-base font-bold text-slate-900 mt-0.5">
                        {formatCurrency(detailsData.header.basicSalary)}
                      </div>
                    </div>

                    <div className="p-3 bg-slate-50 rounded-xl border border-slate-200">
                      <span className="text-[10px] font-semibold uppercase text-slate-500">Gross Salary</span>
                      <div className="text-base font-bold text-slate-900 mt-0.5">
                        {formatCurrency(detailsData.header.grossSalary)}
                      </div>
                    </div>

                    <div className="p-3 bg-emerald-50 rounded-xl border border-emerald-200">
                      <span className="text-[10px] font-semibold uppercase text-emerald-700">Net Pay</span>
                      <div className="text-base font-bold text-emerald-700 mt-0.5">
                        {formatCurrency(detailsData.header.netSalary)}
                      </div>
                    </div>

                    <div className="p-3 bg-purple-50 rounded-xl border border-purple-200">
                      <span className="text-[10px] font-semibold uppercase text-purple-700">Total Employer Cost</span>
                      <div className="text-base font-bold text-purple-700 mt-0.5">
                        {formatCurrency(detailsData.header.employerPayrollCost)}
                      </div>
                    </div>
                  </div>

                  {/* Statutory EPF & ETF Breakdown */}
                  <div className="p-3.5 bg-blue-50/50 rounded-xl border border-blue-200/80 space-y-2">
                    <div className="flex items-center justify-between text-xs font-bold uppercase text-blue-800">
                      <span>Sri Lankan EPF &amp; ETF Statutory Snapshot</span>
                      <span className="text-[10px] font-medium normal-case text-slate-500">
                        Employer EPF &amp; ETF are employer costs only (not deducted from net pay)
                      </span>
                    </div>
                    <div className="grid grid-cols-2 sm:grid-cols-5 gap-2 text-xs">
                      <div>
                        <span className="text-slate-500 block text-[10px]">EPF Qualifying Base</span>
                        <span className="font-semibold text-slate-800">
                          {formatCurrency(detailsData.header.epfQualifyingEarnings)}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-500 block text-[10px]">
                          Employee EPF ({detailsData.header.employeeEpfRate || 8}%)
                        </span>
                        <span className="font-semibold text-rose-700">
                          -{formatCurrency(detailsData.header.employeeEpfAmount)}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-500 block text-[10px]">
                          Employer EPF ({detailsData.header.employerEpfRate || 12}%)
                        </span>
                        <span className="font-semibold text-purple-700">
                          {formatCurrency(detailsData.header.employerEpfAmount)}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-500 block text-[10px]">ETF Qualifying Base</span>
                        <span className="font-semibold text-slate-800">
                          {formatCurrency(detailsData.header.etfQualifyingEarnings)}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-500 block text-[10px]">
                          Employer ETF ({detailsData.header.employerEtfRate || 3}%)
                        </span>
                        <span className="font-semibold text-purple-700">
                          {formatCurrency(detailsData.header.employerEtfAmount)}
                        </span>
                      </div>
                    </div>
                  </div>

                  {/* Attendance & Days Metric Section */}
                  <div className="p-4 bg-slate-50/70 rounded-xl border border-slate-200">
                    <h4 className="text-xs font-bold uppercase text-slate-600 mb-2 flex items-center gap-1.5">
                      <Clock className="w-3.5 h-3.5" /> Working Days &amp; Attendance
                    </h4>
                    <div className="grid grid-cols-2 sm:grid-cols-6 gap-2 text-xs">
                      <div>
                        <span className="text-slate-400">Scheduled:</span>{" "}
                        <span className="font-semibold text-slate-800">
                          {formatDays(detailsData.header.scheduledWorkingDays, "long")}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-400">Worked:</span>{" "}
                        <span className="font-semibold text-slate-800">
                          {formatDays(detailsData.header.workedDays, "long")}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-400">Paid Leave:</span>{" "}
                        <span className="font-semibold text-slate-800">
                          {detailsData.header.paidLeaveDays === null
                            ? "—"
                            : formatDays(detailsData.header.paidLeaveDays, "long")}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-400">Unpaid Leave:</span>{" "}
                        <span className="font-semibold text-rose-700">
                          {detailsData.header.unpaidLeaveDays === null
                            ? "—"
                            : formatDays(detailsData.header.unpaidLeaveDays, "long")}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-400">Overtime:</span>{" "}
                        <span className="font-semibold text-emerald-700">
                          {detailsData.header.overtimeMinutes === null
                            ? "—"
                            : formatMinutes(detailsData.header.overtimeMinutes, "long")}
                        </span>
                      </div>
                      <div>
                        <span className="text-slate-400">Calc Version:</span>{" "}
                        <span className="font-semibold text-slate-800">
                          {detailsData.header.calculationVersion === null
                            ? "—"
                            : `v${detailsData.header.calculationVersion}`}
                        </span>
                      </div>
                    </div>
                  </div>

                  {/* Validation Alerts */}
                  {detailsData.validations.length > 0 && (
                    <div className="space-y-2">
                      <h4 className="text-xs font-bold uppercase text-slate-600">Validation Insights</h4>
                      <div className="space-y-1.5">
                        {detailsData.validations.map((v, i) => {
                          const guide = getPayrollIssueGuidance(v.validationCode, v.message);
                          return (
                            <AppAlert
                              key={v.validationResultID != null ? `validation-${v.validationResultID}` : `validation-idx-${i}`}
                              variant={v.severity === "ERROR" ? "error" : v.severity === "WARNING" ? "warning" : "info"}
                              title={guide.title}
                              message={
                                <div className="space-y-1">
                                  <p>{v.message}</p>
                                  {v.validationCode && (
                                    <span className="block text-[10px] font-mono opacity-75">Code: {v.validationCode}</span>
                                  )}
                                </div>
                              }
                            />
                          );
                        })}
                      </div>
                    </div>
                  )}

                  {/* Line Items Snapshot */}
                  <div>
                    <h4 className="text-xs font-bold uppercase text-slate-600 mb-2 flex items-center gap-1.5">
                      <Layers className="w-3.5 h-3.5" /> Item Breakdown
                    </h4>
                    <div className="border border-slate-200 rounded-xl overflow-x-auto">
                      <table className="w-full text-left border-collapse text-xs">
                        <thead>
                          <tr className="bg-slate-100 text-[11px] font-semibold text-slate-600 uppercase border-b border-slate-200">
                            <th className="py-2.5 px-3">Component</th>
                            <th className="py-2.5 px-3">Type</th>
                            <th className="py-2.5 px-3">Calculation</th>
                            <th className="py-2.5 px-3 text-right">Base Amount</th>
                            <th className="py-2.5 px-3 text-right">Calculated</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100">
                          {detailsData.items.length === 0 ? (
                            <tr>
                              <td colSpan={5} className="py-6 px-3 text-center text-slate-400">
                                No salary components were applied to this record.
                              </td>
                            </tr>
                          ) : (
                            detailsData.items.map((item, i) => (
                              <tr
                                key={item.payrollItemID != null ? `payroll-item-${item.payrollItemID}` : `payroll-item-idx-${i}`}
                                className="hover:bg-slate-50"
                              >
                                <td className="py-2.5 px-3 font-medium text-slate-800">
                                  {item.componentName}
                                  {item.componentCode && (
                                    <span className="block text-[10px] text-slate-400 font-mono">
                                      {item.componentCode}
                                    </span>
                                  )}
                                </td>
                                <td className="py-2.5 px-3">
                                  <StatusBadge
                                    status={
                                      item.componentType === "EARNING"
                                        ? "active"
                                        : item.componentType === "DEDUCTION"
                                        ? "warning"
                                        : "info"
                                    }
                                    label={item.componentType}
                                  />
                                </td>
                                <td className="py-2.5 px-3 text-slate-600">
                                  {item.calculationType === "PERCENTAGE"
                                    ? item.configuredValue !== null
                                      ? `${item.configuredValue}% of ${item.percentageBase ?? "base"}`
                                      : "Percentage"
                                    : item.calculationType === "FIXED"
                                    ? "Fixed amount"
                                    : item.calculationType ?? "—"}
                                </td>
                                <td className="py-2.5 px-3 text-right text-slate-500">
                                  {item.calculationBaseAmount === null ? "—" : formatCurrency(item.calculationBaseAmount)}
                                </td>
                                <td
                                  className={`py-2.5 px-3 text-right font-semibold ${
                                    item.componentType === "EARNING"
                                      ? "text-emerald-700"
                                      : item.componentType === "DEDUCTION"
                                      ? "text-rose-700"
                                      : "text-purple-700"
                                  }`}
                                >
                                  {formatCurrency(item.calculatedAmount)}
                                </td>
                              </tr>
                            ))
                          )}
                        </tbody>
                      </table>
                    </div>
                  </div>

                  {/* Recalculate Override Box */}
                  {!detailsData.header.isFinalized && !isPeriodFinalized && (
                    <div className="p-4 bg-slate-50 rounded-xl border border-slate-200 flex flex-wrap items-center justify-between gap-3">
                      <div className="flex items-center gap-2 text-xs">
                        <label htmlFor="sched-days-override" className="font-medium text-slate-700">
                          Override Scheduled Days:
                        </label>
                        <TextInput
                          id="sched-days-override"
                          type="number"
                          step="0.5"
                          min={1}
                          max={31}
                          value={overrideDays}
                          onChange={(e) => setOverrideDays(e.target.value)}
                          className="w-24"
                        />
                      </div>

                      <div className="flex items-center gap-2">
                        <SecondaryButton
                          onClick={() =>
                            handleRecalculateRecord(
                              detailsData.header.payrollRecordID,
                              detailsData.header.employeeID
                            )
                          }
                          disabled={processingAction?.startsWith("recalc")}
                        >
                          <RefreshCw className="w-3.5 h-3.5" />
                          Recalculate
                        </SecondaryButton>

                        <PrimaryButton
                          onClick={() =>
                            handleFinalizeRecord(
                              detailsData.header.payrollRecordID,
                              detailsData.header.employeeID
                            )
                          }
                          disabled={
                            detailsData.header.validationStatus === "ERROR" ||
                            processingAction?.startsWith("finalize")
                          }
                          className="bg-purple-600 hover:bg-purple-700"
                        >
                          <Lock className="w-3.5 h-3.5" />
                          Finalize Record
                        </PrimaryButton>
                      </div>
                    </div>
                  )}
                </>
              )}
            </div>
          </DetailsDialog>
        )}

        {/* Batch Calculation Confirmation Modal */}
        <ConfirmDialog
          open={showBatchModal}
          onOpenChange={setShowBatchModal}
          title="Run Batch Payroll Calculation"
          message={`Are you sure you want to run batch calculations for period ${selectedPeriod?.periodCode}? This will evaluate active salary structures, read approved leaves, attendance logs, and calculate earnings, deductions, and statutory contributions for all eligible active employees.`}
          confirmLabel={processingAction === "batch" ? "Processing..." : "Start Batch"}
          variant="primary"
          isLoading={processingAction === "batch"}
          onConfirm={handleRunBatch}
        />

        {/* Finalize Period Confirmation Dialog */}
        <FormDialog
          open={showFinalizeModal}
          onOpenChange={setShowFinalizeModal}
          title="Finalize & Lock Payroll Period"
          description={`Period: ${selectedPeriod?.periodCode}`}
          onSubmit={handleFinalizePeriod}
          submitLabel={processingAction === "finalize-period" ? "Locking Period..." : "Confirm Finalize"}
          isSubmitting={processingAction === "finalize-period"}
          submitDisabled={summary ? summary.errorCount > 0 || summary.pendingCount > 0 : false}
          maxWidth="max-w-md"
        >
          <div className="space-y-4 text-xs">
            <AppAlert
              variant="warning"
              title="Irreversible Action"
              message="Finalizing a payroll period transitions all draft records to FINALIZED and locks them permanently. Recalculation or component changes will be prohibited."
            />

            {summary && summary.errorCount > 0 && (
              <AppAlert
                variant="error"
                title="Blocker Errors Detected"
                message={`${summary.errorCount} calculated record(s) contain unresolved errors. Period finalization will be blocked until these errors are resolved.`}
              />
            )}

            {summary && summary.pendingCount > 0 && (
              <AppAlert
                variant="warning"
                title="Incomplete Calculations"
                message={`${summary.pendingCount} eligible employee(s) have not been calculated yet. All eligible employees must be calculated before finalization.`}
              />
            )}

            <FormField label="Finalization Notes (Optional)">
              <TextArea
                rows={2}
                value={finalizeNotes}
                onChange={(e) => setFinalizeNotes(e.target.value)}
                placeholder="e.g., Reviewed and approved by HR Director."
              />
            </FormField>
          </div>
        </FormDialog>

        {/* Payroll Calculation Pre-Flight Readiness & Preview Dialog */}
        <DetailsDialog
          open={showPreviewModal}
          onOpenChange={(open) => {
            setShowPreviewModal(open);
            if (!open) {
              previewReqIdRef.current++;
              setLoadingPreview(false);
              setPreviewError(null);
            }
          }}
          title="Payroll Calculation Pre-Flight Readiness & Preview"
          description={`Period: ${selectedPeriod?.periodCode || "—"} (${formatPeriodDateTimeRange(selectedPeriod?.startDate, selectedPeriod?.endDate)}) — Preview is non-mutating and does not alter database state.`}
          maxWidth="max-w-6xl"
          actions={
            <div className="flex items-center gap-2">
              <SecondaryButton onClick={() => setShowPreviewModal(false)}>
                Close Preview
              </SecondaryButton>
              <PrimaryButton
                onClick={() => handleRunBatch(true)}
                disabled={
                  loadingPreview ||
                  Boolean(previewError) ||
                  !previewData ||
                  !isSettingsReady ||
                  (previewData.kpis?.readyCount ?? 0) <= 0 ||
                  Boolean(processingAction?.startsWith("batch"))
                }
                className="bg-emerald-600 hover:bg-emerald-700 text-white"
              >
                <CheckCircle2 className="w-3.5 h-3.5" />
                Process Ready Employees ({previewData?.kpis?.readyCount ?? 0})
              </PrimaryButton>
            </div>
          }
        >
          <div className="space-y-4">
            {loadingPreview ? (
              <div className="py-12 flex flex-col items-center justify-center gap-2 text-slate-500">
                <RefreshCw className="w-6 h-6 animate-spin text-blue-600" />
                <p className="text-xs">Evaluating organizational policy readiness and employee attendance...</p>
              </div>
            ) : previewError ? (
              <AppAlert
                variant="error"
                title="Unable to Load Payroll Preview"
                message={
                  <div className="flex flex-wrap items-center justify-between gap-3">
                    <span>{previewError}</span>
                    <SecondaryButton
                      onClick={() => handleOpenPreview(previewFilter, previewPage)}
                      className="bg-white"
                    >
                      <RefreshCw className="w-3.5 h-3.5" />
                      Retry
                    </SecondaryButton>
                  </div>
                }
              />
            ) : previewData ? (
              <>
                {(previewData.kpis?.readyCount ?? 0) === 0 && (
                  <AppAlert
                    variant="warning"
                    title="No Ready Employees in Preview"
                    message={
                      (previewData.kpis?.totalEligibleEmployees ?? 0) === 0
                        ? "No eligible employees were found for the selected period and filter."
                        : "All evaluated employees currently have readiness blockers. Resolve the listed blockers before processing."
                    }
                  />
                )}

                {/* Preview KPI Summary Cards */}
                <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-7 gap-2.5">
                  <div className="p-3 bg-slate-50 rounded-lg border border-slate-200">
                    <span className="text-[10px] uppercase font-bold text-slate-500">Total Eligible</span>
                    <div className="text-base font-bold text-slate-900 mt-0.5">{previewData.kpis?.totalEligibleEmployees ?? 0}</div>
                  </div>
                  <div className="p-3 bg-emerald-50/70 rounded-lg border border-emerald-200">
                    <span className="text-[10px] uppercase font-bold text-emerald-700">Ready</span>
                    <div className="text-base font-bold text-emerald-800 mt-0.5">{previewData.kpis?.readyCount ?? 0}</div>
                  </div>
                  <div className="p-3 bg-rose-50/70 rounded-lg border border-rose-200">
                    <span className="text-[10px] uppercase font-bold text-rose-700">Blocked</span>
                    <div className="text-base font-bold text-rose-800 mt-0.5">{previewData.kpis?.blockedCount ?? 0}</div>
                  </div>
                  <div className="p-3 bg-blue-50/50 rounded-lg border border-blue-200">
                    <span className="text-[10px] uppercase font-bold text-blue-700">Est. Gross</span>
                    <div className="text-base font-bold text-slate-900 mt-0.5">
                      {(Number(previewData.kpis?.totalEstimatedGross) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </div>
                  </div>
                  <div className="p-3 bg-amber-50/50 rounded-lg border border-amber-200">
                    <span className="text-[10px] uppercase font-bold text-amber-700">Est. Overtime</span>
                    <div className="text-base font-bold text-amber-900 mt-0.5">
                      {(Number(previewData.kpis?.totalEstimatedOvertimeAmount) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </div>
                  </div>
                  <div className="p-3 bg-purple-50/50 rounded-lg border border-purple-200">
                    <span className="text-[10px] uppercase font-bold text-purple-700">Est. Net Pay</span>
                    <div className="text-base font-bold text-purple-900 mt-0.5">
                      {(Number(previewData.kpis?.totalEstimatedNet) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </div>
                  </div>
                  <div className="p-3 bg-indigo-50/50 rounded-lg border border-indigo-200">
                    <span className="text-[10px] uppercase font-bold text-indigo-700">Employer Cost</span>
                    <div className="text-base font-bold text-indigo-900 mt-0.5">
                      {(Number(previewData.kpis?.totalEstimatedEmployerCost) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </div>
                  </div>
                </div>

                {/* Filter Pills */}
                <div className="flex items-center gap-2 pt-1">
                  <span className="text-xs font-semibold text-slate-500">Filter Status:</span>
                  {(["ALL", "READY", "BLOCKED"] as const).map((st) => (
                    <button
                      key={st}
                      type="button"
                      onClick={() => handleOpenPreview(st, 1)}
                      className={cn(
                        "px-2.5 py-1 text-xs rounded-md font-medium transition-colors cursor-pointer",
                        previewFilter === st
                          ? "bg-slate-800 text-white shadow-2xs"
                          : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                      )}
                    >
                      {st === "ALL"
                        ? `All (${previewData.kpis?.totalEligibleEmployees ?? 0})`
                        : st === "READY"
                        ? `Ready (${previewData.kpis?.readyCount ?? 0})`
                        : `Blocked (${previewData.kpis?.blockedCount ?? 0})`}
                    </button>
                  ))}
                </div>

                {/* Employee Preview Table */}
                <div className="border border-slate-200 rounded-lg overflow-x-auto">
                  <table className="w-full text-left text-xs border-collapse">
                    <thead>
                      <tr className="bg-slate-50/90 border-b border-slate-200 text-slate-600 font-semibold">
                        <th className="py-2.5 px-3">Employee</th>
                        <th className="py-2.5 px-3">Department</th>
                        <th className="py-2.5 px-3 text-right">Basic (LKR)</th>
                        <th className="py-2.5 px-3 text-right">Est. OT</th>
                        <th className="py-2.5 px-3 text-right">Est. Net (LKR)</th>
                        <th className="py-2.5 px-3 text-center">Readiness Status</th>
                        <th className="py-2.5 px-3">Policy Reason / Exception</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {(previewData.employees ?? []).length === 0 ? (
                        <tr>
                          <td colSpan={7} className="py-8 text-center text-slate-500">
                            No employees match the selected preview status filter.
                          </td>
                        </tr>
                      ) : (
                        (previewData.employees ?? []).map((emp, idx) => {
                          const empStatus = emp.readinessStatus || "BLOCKED";
                          return (
                            <tr key={emp.employeeID || `preview-emp-${idx}`} className="hover:bg-slate-50/80 transition-colors">
                              <td className="py-2 px-3 font-medium text-slate-900">
                                <div>{emp.fullName || "—"}</div>
                                <div className="text-[10px] text-slate-400 font-mono">{emp.employeeNumber || "—"}</div>
                              </td>
                              <td className="py-2 px-3 text-slate-600">{emp.departmentName || "—"}</td>
                              <td className="py-2 px-3 text-right font-mono">
                                {(Number(emp.basicSalary) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                              </td>
                              <td className="py-2 px-3 text-right font-mono text-amber-700">
                                {(Number(emp.estimatedOvertimeAmount) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                              </td>
                              <td className="py-2 px-3 text-right font-mono font-semibold text-emerald-700">
                                {(Number(emp.estimatedNetSalary) || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                              </td>
                              <td className="py-2 px-3 text-center">
                                <StatusBadge
                                  status={empStatus === "READY" ? "active" : "error"}
                                  label={empStatus === "READY" ? "Ready" : empStatus.replace("BLOCKED_", "")}
                                />
                              </td>
                              <td className="py-2 px-3 text-[11px] text-slate-500">
                                {emp.blockingReason ? (
                                  <span className="text-rose-700 font-medium">{emp.blockingReason}</span>
                                ) : (
                                  <span className="text-emerald-700 flex items-center gap-1">
                                    <CheckCircle2 className="w-3.5 h-3.5 text-emerald-600" />
                                    <span>Policy requirements verified</span>
                                  </span>
                                )}
                              </td>
                            </tr>
                          );
                        })
                      )}
                    </tbody>
                  </table>
                </div>

                {/* Preview Pagination */}
                {(previewData.totalCount ?? 0) > Math.max(1, previewData.pageSize ?? 10) && (
                  <div className="flex items-center justify-between text-xs text-slate-500 pt-2 border-t border-slate-100">
                    <span>
                      Showing {((Math.max(1, previewData.pageNumber ?? 1) - 1) * Math.max(1, previewData.pageSize ?? 10)) + 1} to{" "}
                      {Math.min(Math.max(1, previewData.pageNumber ?? 1) * Math.max(1, previewData.pageSize ?? 10), previewData.totalCount ?? 0)} of{" "}
                      {previewData.totalCount ?? 0} employees
                    </span>
                    <div className="flex items-center gap-1">
                      <SecondaryButton
                        onClick={() => handleOpenPreview(previewFilter, previewPage - 1)}
                        disabled={previewPage <= 1 || loadingPreview}
                        className="py-1 px-2.5 text-xs"
                      >
                        Previous
                      </SecondaryButton>
                      <SecondaryButton
                        onClick={() => handleOpenPreview(previewFilter, previewPage + 1)}
                        disabled={previewPage * Math.max(1, previewData.pageSize ?? 10) >= (previewData.totalCount ?? 0) || loadingPreview}
                        className="py-1 px-2.5 text-xs"
                      >
                        Next
                      </SecondaryButton>
                    </div>
                  </div>
                )}
              </>
            ) : (
              <div className="py-8 flex flex-col items-center justify-center gap-3 text-slate-500">
                <p className="text-xs">No preview data returned.</p>
                <SecondaryButton onClick={() => handleOpenPreview(previewFilter, previewPage)}>
                  <RefreshCw className="w-3.5 h-3.5" />
                  Retry
                </SecondaryButton>
              </div>
            )}
          </div>
        </DetailsDialog>

        {/* Modal: Sri Lankan EPF / ETF Contribution Reconciliation Report */}
        <DetailsDialog
          open={showEpfEtfReportModal}
          onOpenChange={setShowEpfEtfReportModal}
          title="EPF & ETF Contribution Reconciliation Report"
          description={selectedPeriod ? `${selectedPeriod.periodName} (${selectedPeriod.periodCode})` : "Statutory Remittance Breakdown"}
          maxWidth="max-w-5xl"
        >
          {loadingEpfEtfReport ? (
            <div className="py-10 flex items-center justify-center gap-2 text-xs text-slate-500">
              <RefreshCw className="w-4 h-4 animate-spin text-blue-600" />
              <span>Loading EPF &amp; ETF reconciliation report...</span>
            </div>
          ) : epfEtfReportError ? (
            <div className="py-6 space-y-3">
              <AppAlert variant="error" title="Unable to Load EPF & ETF Report" message={epfEtfReportError} />
              <div className="flex justify-center">
                <SecondaryButton size="sm" onClick={handleOpenEpfEtfReport}>
                  <RefreshCw className="w-3.5 h-3.5" />
                  Retry
                </SecondaryButton>
              </div>
            </div>
          ) : !epfEtfReportData || epfEtfReportData.rows.length === 0 ? (
            <div className="py-10 text-center text-xs text-slate-500">
              No calculated payroll records found for this period.
            </div>
          ) : (
            <div className="space-y-4">
              {epfEtfReportData.summary && (
                <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
                  <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg">
                    <span className="text-[10px] uppercase text-slate-500 font-semibold">Employee EPF (8%)</span>
                    <div className="text-sm font-bold text-slate-900 mt-0.5">
                      {formatCurrency(Number(epfEtfReportData.summary.totalEmployeeEpf ?? epfEtfReportData.summary.TotalEmployeeEpf ?? 0), "LKR")}
                    </div>
                  </div>
                  <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg">
                    <span className="text-[10px] uppercase text-slate-500 font-semibold">Employer EPF (12%)</span>
                    <div className="text-sm font-bold text-slate-900 mt-0.5">
                      {formatCurrency(Number(epfEtfReportData.summary.totalEmployerEpf ?? epfEtfReportData.summary.TotalEmployerEpf ?? 0), "LKR")}
                    </div>
                  </div>
                  <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg">
                    <span className="text-[10px] uppercase text-slate-500 font-semibold">Employer ETF (3%)</span>
                    <div className="text-sm font-bold text-slate-900 mt-0.5">
                      {formatCurrency(Number(epfEtfReportData.summary.totalEmployerEtf ?? epfEtfReportData.summary.TotalEmployerEtf ?? 0), "LKR")}
                    </div>
                  </div>
                  <div className="p-3 bg-blue-50 border border-blue-200 rounded-lg">
                    <span className="text-[10px] uppercase text-blue-700 font-semibold">Total Remittance</span>
                    <div className="text-sm font-bold text-blue-800 mt-0.5">
                      {formatCurrency(Number(epfEtfReportData.summary.totalStatutoryRemittance ?? epfEtfReportData.summary.TotalStatutoryRemittance ?? 0), "LKR")}
                    </div>
                  </div>
                </div>
              )}

              <div className="overflow-x-auto border border-slate-200 rounded-lg max-h-[380px]">
                <table className="w-full text-xs text-left">
                  <thead className="bg-slate-50 text-slate-600 font-semibold border-b border-slate-200 sticky top-0">
                    <tr>
                      <th className="px-3 py-2">Employee</th>
                      <th className="px-3 py-2">EPF / ETF No</th>
                      <th className="px-3 py-2 text-right">EPF Base</th>
                      <th className="px-3 py-2 text-right">Emp EPF (8%)</th>
                      <th className="px-3 py-2 text-right">Empr EPF (12%)</th>
                      <th className="px-3 py-2 text-right">Total EPF (20%)</th>
                      <th className="px-3 py-2 text-right">Empr ETF (3%)</th>
                      <th className="px-3 py-2 text-right">Total Remittance</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {epfEtfReportData.rows.map((r, idx) => (
                      <tr key={String(r.payrollRecordID ?? r.PayrollRecordID ?? idx)} className="hover:bg-slate-50/70">
                        <td className="px-3 py-2">
                          <div className="font-semibold text-slate-800">{String(r.employeeName ?? r.EmployeeName ?? "")}</div>
                          <div className="text-[10px] text-slate-500">{String(r.employeeNumber ?? r.EmployeeNumber ?? "")}</div>
                        </td>
                        <td className="px-3 py-2 font-mono text-[11px] text-slate-600">
                          <div>EPF: {String(r.epfNumber ?? r.EPFNumber ?? "—") || "—"}</div>
                          <div>ETF: {String(r.etfNumber ?? r.ETFNumber ?? "—") || "—"}</div>
                        </td>
                        <td className="px-3 py-2 text-right font-mono">{formatCurrency(Number(r.epfQualifyingEarnings ?? r.EpfQualifyingEarnings ?? 0), "LKR")}</td>
                        <td className="px-3 py-2 text-right font-mono text-rose-700">{formatCurrency(Number(r.employeeEpfAmount ?? r.EmployeeEpfAmount ?? 0), "LKR")}</td>
                        <td className="px-3 py-2 text-right font-mono">{formatCurrency(Number(r.employerEpfAmount ?? r.EmployerEpfAmount ?? 0), "LKR")}</td>
                        <td className="px-3 py-2 text-right font-mono font-semibold">{formatCurrency(Number(r.totalEpfAmount ?? r.TotalEpfAmount ?? 0), "LKR")}</td>
                        <td className="px-3 py-2 text-right font-mono">{formatCurrency(Number(r.employerEtfAmount ?? r.EmployerEtfAmount ?? 0), "LKR")}</td>
                        <td className="px-3 py-2 text-right font-mono font-bold text-blue-700">{formatCurrency(Number(r.totalStatutoryRemittance ?? r.TotalStatutoryRemittance ?? 0), "LKR")}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
          <div className="flex flex-wrap items-center justify-between gap-2 pt-3 mt-3 border-t border-slate-200">
            <span className="text-[11px] text-slate-500">
              Employee EPF (8%) is deducted from net pay; Employer EPF (12%) &amp; ETF (3%) are employer costs only.
            </span>
            <div className="flex items-center gap-2">
              <OutlineButton
                size="sm"
                onClick={handleDownloadEpfEtfExcel}
                loading={exportingEpfEtfExcel}
                disabled={!epfEtfReportData || epfEtfReportData.rows.length === 0 || exportingEpfEtfExcel}
                className="border-emerald-200 bg-emerald-50/70 text-emerald-700 hover:bg-emerald-100 hover:text-emerald-800"
              >
                {!exportingEpfEtfExcel && <FileSpreadsheet className="w-3.5 h-3.5" />}
                <span>Excel</span>
              </OutlineButton>
              <OutlineButton
                size="sm"
                onClick={handleDownloadEpfEtfCsv}
                disabled={!epfEtfReportData || epfEtfReportData.rows.length === 0}
              >
                <FileText className="w-3.5 h-3.5" />
                <span>CSV</span>
              </OutlineButton>
            </div>
          </div>
        </DetailsDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

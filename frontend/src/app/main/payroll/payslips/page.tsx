"use client";
// Renders the payslips page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import Link from "next/link";
import {
  FileText,
  Download,
  FileSpreadsheet,
  RefreshCw,
  Search,
  Eye,
  Building2,
  DollarSign,
  Users,
  CreditCard,
  Briefcase,
  Calendar,
  Layers,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import { useAppToast } from "@/Contexts/ToastContext";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import Pagination from "@/components/data/Pagination";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import { ConfirmDialog } from "@/components/dialogs/ConfirmDialog";
import { formatQuantity, formatCurrency } from "@/utils/formatters";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { getStoredUser } from "@/utils/auth";
import { normalizeApiError } from "@/utils/error";
import { formatDisplayDate } from "@/utils/datetime";

// Returns the result produced by get auth headers.
function getAuthHeaders(): Record<string, string> {
  const headers: Record<string, string> = {};
  if (typeof window !== "undefined") {
    const user = getStoredUser();
    if (user?.userName) {
      headers["X-User-ID"] = user.userName;
      headers["X-UserName"] = user.userName;
      if (user.roleName) {
        headers["X-User-Role"] = user.roleName;
      }
    }
  }
  return headers;
}

interface PayrollPeriodOption {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
  startDate: string;
  endDate: string;
  status: string;
  isActive: boolean;
}

interface PayslipEmployeeItem {
  payrollRecordId: number;
  payrollPeriodId: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
  startDate: string;
  endDate: string;
  paymentDate: string | null;
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  departmentId: number | null;
  departmentName: string;
  designationId: number | null;
  designationName: string;
  basicSalary: number;
  totalEarnings: number;
  allowanceTotal: number;
  deductionTotal: number;
  grossSalary: number;
  netSalary: number;
  employerPayrollCost: number;
  scheduledWorkingDays: number;
  workedDays: number;
  overtimeMinutes: number;
  overtimeAmount: number;
  payrollStatus: string;
  validationStatus: string;
  isFinalized: boolean;
  finalizedDate: string | null;
  finalizedBy: string | null;
  payslipNumber: string;
}

interface PayslipLineItem {
  payrollItemId: number;
  payrollRecordId: number;
  salaryComponentId: number | null;
  componentCode: string;
  componentName: string;
  componentType: string;
  calculationType: string;
  percentageBase: string | null;
  configuredValue: number;
  calculationBaseAmount: number;
  calculatedAmount: number;
  calculationOrder: number;
  taxable: boolean;
  pensionable: boolean;
  grossAffecting: boolean;
  netAffecting: boolean;
  employerContribution: boolean;
  remarks: string | null;
}

interface DetailedPayslip {
  payrollRecordId: number;
  payrollPeriodId: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
  startDate: string;
  endDate: string;
  paymentDate: string | null;
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  nic: string | null;
  email: string | null;
  departmentName: string;
  designationName: string;
  bankName: string | null;
  bankAccountNumber: string | null;
  bankBranch: string | null;
  scheduledWorkingDays: number;
  workedDays: number;
  paidLeaveDays: number;
  unpaidLeaveDays: number;
  absentDays: number;
  overtimeMinutes: number;
  overtimeAmount: number;
  basicSalary: number;
  totalEarnings: number;
  allowanceTotal: number;
  deductionTotal: number;
  employeeContributionTotal: number;
  employerContributionTotal: number;
  grossSalary: number;
  taxableEarnings: number;
  pensionableEarnings: number;
  netSalary: number;
  employerPayrollCost: number;
  epfNumber?: string | null;
  etfNumber?: string | null;
  epfQualifyingEarnings?: number;
  etfQualifyingEarnings?: number;
  employeeEpfRate?: number;
  employerEpfRate?: number;
  employerEtfRate?: number;
  employeeEpfAmount?: number;
  employerEpfAmount?: number;
  employerEtfAmount?: number;
  payrollStatus: string;
  validationStatus: string;
  payslipNumber: string;
  isFinalized: boolean;
  finalizedDate: string | null;
  finalizedBy: string | null;
  companyName: string;
  companyAddress: string;
  companyPhone: string;
  companyEmail: string;
  companyRegistrationNumber: string;
  items: PayslipLineItem[];
  netSalaryInWords: string;
}

// Renders the payslips page interface and coordinates its data and user interactions.
export default function PayslipsPage() {
  const [periods, setPeriods] = useState<PayrollPeriodOption[]>([]);
  const [selectedPeriodId, setSelectedPeriodId] = useState<number | null>(null);
  const [employees, setEmployees] = useState<PayslipEmployeeItem[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);

  // Filters & Search
  const [selectedEmployee, setSelectedEmployee] = useState<EmployeeLookupItem | null>(null);
  const [selectedDepartment, setSelectedDepartment] = useState<string>("ALL");
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [pageNumber, setPageNumber] = useState<number>(1);
  const pageSize = 50;

  // View Modal State
  const [viewRecordId, setViewRecordId] = useState<number | null>(null);
  const [detailedPayslip, setDetailedPayslip] = useState<DetailedPayslip | null>(null);
  const [loadingDetails, setLoadingDetails] = useState(false);

  // Bulk ZIP Dialog State
  const [showBulkZipModal, setShowBulkZipModal] = useState(false);

  // Loading & Alerts
  const [loading, setLoading] = useState(false);
  const [actionLoading, setActionLoading] = useState<string | null>(null);
  const toast = useAppToast();
  const setMessage = useCallback((val: { text: string; type: "success" | "error" | "info" } | null) => {
    if (val) {
      if (val.type === "success") {
        toast.success(val.text);
      } else if (val.type === "info") {
        toast.info(val.text);
      } else {
        toast.error(val.text);
      }
    }
  }, [toast]);
  const [refreshTrigger, setRefreshTrigger] = useState(0);

  // 1. Load Payroll Periods
  useEffect(() => {
    let ignore = false;
    // Loads the data needed for fetch periods.
    async function fetchPeriods() {
      try {
        const baseUrl = await getApiBaseUrl();
        const authHeaders = getAuthHeaders();

        let res = await fetch(`${baseUrl}/api/Payslip/periods?status=ALL`, {
          credentials: "include",
          headers: authHeaders,
        });

        if (!res.ok) {
          res = await fetch(`${baseUrl}/api/PayrollProcessing/GetProcessingPeriods?status=ALL`, {
            credentials: "include",
            headers: authHeaders,
          });
        }

        if (!res.ok) {
          res = await fetch(`${baseUrl}/api/PayrollPeriod/GetPayrollPeriodList`, {
            credentials: "include",
            headers: authHeaders,
          });
        }

        if (!res.ok) throw new Error("Failed to load payroll periods.");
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
          status: String(item.status ?? item.Status ?? item.periodStatus ?? item.PeriodStatus ?? ""),
          isActive: Boolean(item.isActive ?? item.IsActive ?? true),
        }));
        if (!ignore) {
          setPeriods(list);
          setSelectedPeriodId((prev) => {
            if (prev) return prev;
            if (list.length > 0) {
              const active = list.find((p) => p.status === "FINALIZED" || p.status === "REVIEWED") || list[0];
              return active.payrollPeriodID;
            }
            return null;
          });
        }
      } catch (err: unknown) {
        if (!ignore) {
          setMessage({ text: normalizeApiError(err, "Error loading periods"), type: "error" });
        }
      }
    }

    fetchPeriods();
    return () => {
      ignore = true;
    };
  }, [refreshTrigger]);

  // 2. Load Finalized Payslips for Selected Period
  useEffect(() => {
    if (!selectedPeriodId) return;

    let ignore = false;
    // Loads the data needed for load payslip records.
    async function loadPayslipRecords() {
      setLoading(true);
      try {
        const baseUrl = await getApiBaseUrl();
        let url = `${baseUrl}/api/Payslip/period/${selectedPeriodId}?pageNumber=${pageNumber}&pageSize=${pageSize}`;
        if (searchTerm) url += `&searchTerm=${encodeURIComponent(searchTerm)}`;
        if (selectedEmployee) url += `&employeeId=${selectedEmployee.employeeID}`;

        const res = await fetch(url, {
          credentials: "include",
          headers: getAuthHeaders(),
        });
        if (!res.ok) {
          const errJson = await res.json().catch(() => null);
          throw new Error(errJson?.message || "Failed to load payslip records.");
        }

        const json = await res.json();
        const paged = json.data || { items: [], totalCount: 0 };
        if (!ignore) {
          setEmployees(paged.items || []);
          setTotalRecords(paged.totalCount || 0);
        }
      } catch (err: unknown) {
        if (!ignore) {
          setMessage({ text: normalizeApiError(err, "Failed to load payslip records."), type: "error" });
          setEmployees([]);
          setTotalRecords(0);
        }
      } finally {
        if (!ignore) {
          setLoading(false);
        }
      }
    }

    loadPayslipRecords();
    return () => {
      ignore = true;
    };
  }, [selectedPeriodId, pageNumber, searchTerm, selectedEmployee, refreshTrigger]);

  const filteredEmployees = useMemo(() => {
    if (selectedDepartment === "ALL") return employees;
    return employees.filter((e) => e.departmentName === selectedDepartment);
  }, [employees, selectedDepartment]);

  const departmentOptions = useMemo(() => {
    const set = new Set<string>();
    employees.forEach((e) => {
      if (e.departmentName) set.add(e.departmentName);
    });
    return Array.from(set).sort();
  }, [employees]);

  const periodOptions: SearchableSelectOption[] = useMemo(() => {
    return periods.map((p) => ({
      value: String(p.payrollPeriodID),
      label: p.periodName,
      description: `${p.periodCode} · ${p.status}`,
      keywords: [p.periodCode, p.periodName, String(p.payrollYear), String(p.payrollMonth), p.status],
    }));
  }, [periods]);

  const departmentSelectOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Departments" },
      ...departmentOptions.map((dept) => ({
        value: dept,
        label: dept,
      })),
    ];
  }, [departmentOptions]);

  const periodTotals = useMemo(() => {
    return employees.reduce(
      (acc, cur) => {
        acc.basic += cur.basicSalary;
        acc.gross += cur.grossSalary;
        acc.deductions += cur.deductionTotal;
        acc.net += cur.netSalary;
        return acc;
      },
      { basic: 0, gross: 0, deductions: 0, net: 0 }
    );
  }, [employees]);

  const selectedPeriodObj = useMemo(() => {
    return periods.find((p) => p.payrollPeriodID === selectedPeriodId);
  }, [periods, selectedPeriodId]);

  // Handles the view payslip workflow.
  const handleViewPayslip = async (payrollRecordId: number) => {
    setViewRecordId(payrollRecordId);
    setLoadingDetails(true);
    setDetailedPayslip(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Payslip/${payrollRecordId}`, {
        credentials: "include",
        headers: getAuthHeaders(),
      });

      if (!res.ok) {
        const errJson = await res.json().catch(() => null);
        throw new Error(errJson?.message || "Failed to load payslip details.");
      }

      const json = await res.json();
      setDetailedPayslip(json.data || null);
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Failed to load payslip details."), type: "error" });
      setViewRecordId(null);
    } finally {
      setLoadingDetails(false);
    }
  };

  // Handles the download pdf workflow.
  const handleDownloadPdf = async (payrollRecordId: number, empNumber: string, periodCode: string) => {
    setActionLoading(`pdf-${payrollRecordId}`);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Payslip/${payrollRecordId}/pdf`, {
        credentials: "include",
        headers: getAuthHeaders(),
      });

      if (!res.ok) {
        const errJson = await res.json().catch(() => null);
        throw new Error(errJson?.message || "Failed to download payslip PDF.");
      }

      const blob = await res.blob();
      const downloadUrl = window.URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = downloadUrl;
      a.download = `Payslip_${periodCode}_${empNumber}.pdf`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.URL.revokeObjectURL(downloadUrl);
      setMessage({ text: `Payslip PDF for ${empNumber} downloaded successfully.`, type: "success" });
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Failed to download PDF."), type: "error" });
    } finally {
      setActionLoading(null);
    }
  };

  // Handles the export payroll register workflow.
  const handleExportPayrollRegister = async () => {
    if (!selectedPeriodId) {
      setMessage({ text: "Please select a payroll period first.", type: "error" });
      return;
    }

    setActionLoading("excel");
    try {
      const baseUrl = await getApiBaseUrl();
      let url = `${baseUrl}/api/Reports/payroll-register?payrollPeriodId=${selectedPeriodId}`;
      if (selectedEmployee) url += `&employeeId=${selectedEmployee.employeeID}`;

      const res = await fetch(url, {
        credentials: "include",
        headers: getAuthHeaders(),
      });
      if (!res.ok) {
        const errJson = await res.json().catch(() => null);
        throw new Error(errJson?.message || "Failed to export payroll register.");
      }

      const blob = await res.blob();
      const downloadUrl = window.URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = downloadUrl;
      a.download = `Payroll_Register_${selectedPeriodObj?.periodCode || selectedPeriodId}.xlsx`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.URL.revokeObjectURL(downloadUrl);
      setMessage({ text: "Payroll Register Excel report exported successfully.", type: "success" });
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Failed to export Excel report."), type: "error" });
    } finally {
      setActionLoading(null);
    }
  };

  // Handles the download bulk zip workflow.
  const handleDownloadBulkZip = async () => {
    if (!selectedPeriodId) return;
    setShowBulkZipModal(false);
    setActionLoading("zip");

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Payslip/period/${selectedPeriodId}/zip`, {
        credentials: "include",
        headers: getAuthHeaders(),
      });

      if (!res.ok) {
        const errJson = await res.json().catch(() => null);
        throw new Error(errJson?.message || "Failed to generate bulk payslips ZIP file.");
      }

      const blob = await res.blob();
      const downloadUrl = window.URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = downloadUrl;
      a.download = `Payslips_${selectedPeriodObj?.periodCode || selectedPeriodId}.zip`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.URL.revokeObjectURL(downloadUrl);
      setMessage({ text: "Bulk payslips ZIP archive downloaded successfully.", type: "success" });
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Failed to download bulk ZIP."), type: "error" });
    } finally {
      setActionLoading(null);
    }
  };

  const totalPages = Math.ceil(totalRecords / pageSize);

  // DataTable Columns
  const columns: ColumnDef<PayslipEmployeeItem>[] = useMemo(() => [
    {
      key: "empNo",
      header: "Emp No",
      render: (record) => (
        <span className="font-semibold text-blue-600 font-mono">
          {record.employeeNumber}
        </span>
      ),
    },
    {
      key: "empName",
      header: "Employee Name",
      render: (record) => (
        <span className="text-slate-900 font-medium">
          {record.employeeName}
        </span>
      ),
    },
    {
      key: "department",
      header: "Department / Designation",
      render: (record) => (
        <div>
          <span className="text-xs font-medium text-slate-800 block">{record.departmentName}</span>
          <span className="text-[11px] text-slate-500">{record.designationName}</span>
        </div>
      ),
    },
    {
      key: "workDays",
      header: "Work Days",
      align: "right",
      render: (record) => (
        <div className="text-slate-700">
          <span className="font-semibold text-slate-900">{formatQuantity(record.workedDays)}</span>
          <span className="text-slate-400"> / {formatQuantity(record.scheduledWorkingDays)}</span>
        </div>
      ),
    },
    {
      key: "basicSalary",
      header: "Basic (LKR)",
      align: "right",
      render: (record) => (
        <span className="text-slate-700 font-mono">
          {record.basicSalary.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "grossSalary",
      header: "Gross (LKR)",
      align: "right",
      render: (record) => (
        <span className="text-emerald-700 font-mono font-semibold">
          {record.grossSalary.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "deductions",
      header: "Deductions (LKR)",
      align: "right",
      render: (record) => (
        <span className="text-rose-600 font-mono">
          {record.deductionTotal.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "netSalary",
      header: "Net Take-Home",
      align: "right",
      render: (record) => (
        <span className="text-blue-700 font-mono text-xs font-bold">
          {record.netSalary.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
        </span>
      ),
    },
    {
      key: "payslipNo",
      header: "Payslip No",
      render: (record) => (
        <span className="text-slate-500 font-mono text-xs">
          {record.payslipNumber}
        </span>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "center",
      render: (record) => (
        <div className="flex items-center justify-center gap-1.5 whitespace-nowrap">
          <button
            type="button"
            onClick={() => handleViewPayslip(record.payrollRecordId)}
            className="p-1 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded-lg transition-colors"
            title="View Payslip Details"
          >
            <Eye className="w-4 h-4" />
          </button>
          <button
            type="button"
            onClick={() =>
              handleDownloadPdf(record.payrollRecordId, record.employeeNumber, record.periodCode)
            }
            disabled={actionLoading === `pdf-${record.payrollRecordId}`}
            className="p-1 text-blue-600 hover:text-blue-800 hover:bg-blue-50 rounded-lg transition-colors disabled:opacity-50"
            title="Download PDF"
          >
            {actionLoading === `pdf-${record.payrollRecordId}` ? (
              <RefreshCw className="w-4 h-4 animate-spin" />
            ) : (
              <Download className="w-4 h-4" />
            )}
          </button>
        </div>
      ),
    },
  ], [actionLoading]);

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={[ACCESS_ID.SALARY_SLIPS]}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Page Header */}
        <DarkPageHeader
          icon={<FileText className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["Payroll", "Payslips"]}
          pageTitle="Payslips"
          description="Review finalized payslips, download PDFs, and export the payroll register."
          onRefresh={() => setRefreshTrigger((prev) => prev + 1)}
          isRefreshing={loading}
          actions={
            <PrimaryButton
              onClick={() => setShowBulkZipModal(true)}
              disabled={!selectedPeriodId || employees.length === 0 || actionLoading === "zip"}
            >
              <Download className="w-3.5 h-3.5" />
              {actionLoading === "zip" ? "Compressing..." : "Download All (ZIP)"}
            </PrimaryButton>
          }
        />

        {/* Top Control Bar: Period Selection & Export Actions */}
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
                    setPageNumber(1);
                  }}
                  placeholder={
                    periods.length === 0
                      ? "No payroll periods available"
                      : "Select a Payroll Period"
                  }
                  searchPlaceholder="Search by name, code, year, status..."
                  emptyMessage="No matching payroll periods found."
                  disabled={periods.length === 0}
                  clearable={false}
                  ariaLabel="Payroll Period Selector"
                />
              </div>
            </div>

            {/* Export Actions + Disabled Reason */}
            <div className="flex flex-wrap items-center gap-2">
              <SecondaryButton
                onClick={handleExportPayrollRegister}
                disabled={!selectedPeriodId || employees.length === 0 || actionLoading === "excel"}
              >
                <FileSpreadsheet className="w-3.5 h-3.5 text-emerald-600" />
                {actionLoading === "excel" ? "Exporting..." : "Export Register (Excel)"}
              </SecondaryButton>

              {(!selectedPeriodId || employees.length === 0) && (
                <span className="text-[11px] text-slate-500">
                  {periods.length === 0 || employees.length === 0 ? (
                    <>
                      No finalized payslips yet.{" "}
                      <Link href="/main/payroll/process" className="text-blue-600 hover:underline font-medium">
                        Finalize in Calculate Payroll
                      </Link>
                    </>
                  ) : null}
                </span>
              )}
            </div>
          </div>
        </AppCard>

        {/* Clean 4-Card Summary */}
        <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
          {/* Groups related information and controls into a visual section. */}
          <AppCard>
            <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Finalized Payslips</div>
            <div className="text-xl font-bold text-slate-900 mt-1">{totalRecords}</div>
            <div className="text-xs text-slate-500 mt-0.5">Employees</div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard>
            <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Total Basic</div>
            <div className="text-lg font-bold text-slate-900 mt-1 truncate">
              LKR {periodTotals.basic.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
            </div>
            <div className="text-xs text-slate-500 mt-0.5">Base salary</div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard>
            <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Total Gross</div>
            <div className="text-lg font-bold text-emerald-700 mt-1 truncate">
              LKR {periodTotals.gross.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
            </div>
            <div className="text-xs text-slate-500 mt-0.5">
              Deductions: LKR {periodTotals.deductions.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard>
            <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Net Take-Home</div>
            <div className="text-lg font-bold text-blue-700 mt-1 truncate">
              LKR {periodTotals.net.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
            </div>
            <div className="text-xs text-slate-500 mt-0.5">Total payable</div>
          </AppCard>
        </div>

        {/* Filters Strip */}
        <AppCard>
          <div className="flex flex-col md:flex-row items-stretch md:items-center gap-3">
            {/* Department Filter */}
            <div className="flex items-center gap-2 min-w-[220px]">
              <Building2 className="w-4 h-4 text-slate-400 shrink-0" />
              <div className="flex-1">
                <SmartSelect
                  mode="auto"
                  options={departmentSelectOptions}
                  value={selectedDepartment}
                  onValueChange={(val) => {
                    setSelectedDepartment(val || "ALL");
                    setPageNumber(1);
                  }}
                  placeholder="All Departments"
                  searchPlaceholder="Search department..."
                  clearable={false}
                  ariaLabel="Department Filter"
                />
              </div>
            </div>

            {/* Employee Lookup */}
            <div className="min-w-[260px] flex-1">
              <EmployeeLookupField
                selectedEmployee={selectedEmployee}
                onSelect={(emp: EmployeeLookupItem) => {
                  setSelectedEmployee(emp);
                  setPageNumber(1);
                }}
                onClear={() => {
                  setSelectedEmployee(null);
                  setPageNumber(1);
                }}
                placeholder="Filter by specific employee..."
              />
            </div>

            {/* Search Term */}
            <div className="relative min-w-[220px]">
              <Search className="w-4 h-4 text-slate-400 absolute left-3 top-3" />
              <input
                type="text"
                placeholder="Search name, number..."
                value={searchTerm}
                onChange={(e) => {
                  setSearchTerm(e.target.value);
                  setPageNumber(1);
                }}
                className="bg-slate-50 border border-slate-300 text-slate-700 rounded-lg pl-9 pr-3 py-1.5 text-xs w-full focus:ring-2 focus:ring-blue-500 focus:outline-none placeholder:text-slate-400"
              />
            </div>

            {/* Reset Filters */}
            {(searchTerm || selectedEmployee || selectedDepartment !== "ALL") && (
              <SecondaryButton
                onClick={() => {
                  setSearchTerm("");
                  setSelectedEmployee(null);
                  setSelectedDepartment("ALL");
                  setPageNumber(1);
                }}
              >
                Clear
              </SecondaryButton>
            )}
          </div>
        </AppCard>

        {/* Payslips Table */}
        <AppCard
          title={
            <div className="flex items-center gap-2">
              <FileText className="w-4 h-4 text-blue-600" />
              <span>Finalized Payslip Records ({totalRecords})</span>
            </div>
          }
        >
          {/* Displays the current records with the configured columns, loading state, and row actions. */}
          <DataTable<PayslipEmployeeItem>
            data={filteredEmployees}
            columns={columns}
            rowKey={(record, i) => record.payrollRecordId != null ? `payslip-rec-${record.payrollRecordId}` : `payslip-idx-${i}`}
            isLoading={loading}
            emptyTitle="No Finalized Payslips Found"
            emptyDescription="No finalized payslips found for this period and filters."
          />

          {totalPages > 1 && (
            <div className="mt-4">
              <Pagination
                currentPage={pageNumber}
                totalPages={totalPages}
                totalRecords={totalRecords}
                pageSize={pageSize}
                onPageChange={(p) => setPageNumber(p)}
              />
            </div>
          )}
        </AppCard>

        {/* Modal: View Payslip Details */}
        {viewRecordId && (
          /* Shows the complete details of the selected record. */
          <DetailsDialog
            open={Boolean(viewRecordId)}
            onOpenChange={(open) => {
              if (!open) {
                setViewRecordId(null);
                setDetailedPayslip(null);
              }
            }}
            title={detailedPayslip?.companyName || "Payslip Details"}
            description={`Payslip #${detailedPayslip?.payslipNumber || "..."} — Period: ${detailedPayslip?.periodName} (${detailedPayslip?.periodCode})`}
            maxWidth="max-w-4xl"
          >
            <div className="space-y-5 text-xs">
              {loadingDetails ? (
                <div className="py-16 text-center text-slate-500">
                  <RefreshCw className="w-8 h-8 animate-spin mx-auto mb-2 text-blue-600" />
                  Loading payslip information...
                </div>
              ) : !detailedPayslip ? (
                <div className="py-16 text-center text-rose-600">Failed to load payslip data.</div>
              ) : (
                <>
                  <div className="flex justify-end">
                    <PrimaryButton
                      onClick={() =>
                        handleDownloadPdf(
                          detailedPayslip.payrollRecordId,
                          detailedPayslip.employeeNumber,
                          detailedPayslip.periodCode
                        )
                      }
                      disabled={actionLoading === `pdf-${detailedPayslip.payrollRecordId}`}
                    >
                      <Download className="w-3.5 h-3.5" />
                      Download PDF
                    </PrimaryButton>
                  </div>

                  {/* Employee & Bank Info Grid */}
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4 bg-slate-50 border border-slate-200 rounded-xl p-4">
                    <div className="space-y-2 text-xs">
                      <div className="flex justify-between">
                        <span className="text-slate-500">Employee Name:</span>
                        <span className="font-bold text-slate-900">{detailedPayslip.employeeName}</span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-slate-500">Employee Number:</span>
                        <span className="font-semibold text-slate-700">{detailedPayslip.employeeNumber}</span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-slate-500">Department:</span>
                        <span className="text-slate-700">{detailedPayslip.departmentName}</span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-slate-500">Designation:</span>
                        <span className="text-slate-700">{detailedPayslip.designationName}</span>
                      </div>
                    </div>

                    <div className="space-y-2 text-xs">
                      <div className="flex justify-between">
                        <span className="text-slate-500">NIC:</span>
                        <span className="text-slate-700">{detailedPayslip.nic || "—"}</span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-slate-500">Bank Name:</span>
                        <span className="text-slate-700">{detailedPayslip.bankName || "—"}</span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-slate-500">Account Number:</span>
                        <span className="text-slate-700">{detailedPayslip.bankAccountNumber || "—"}</span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-slate-500">Pay Date:</span>
                        <span className="text-slate-700">
                          {detailedPayslip.paymentDate
                            ? formatDisplayDate(detailedPayslip.paymentDate)
                            : "—"}
                        </span>
                      </div>
                    </div>
                  </div>

                  {/* Attendance Baseline Strip */}
                  <div className="grid grid-cols-3 md:grid-cols-6 gap-2 text-center text-xs">
                    <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5">
                      <div className="text-slate-500 text-[10px] font-medium uppercase">Sched Days</div>
                      <div className="font-bold text-slate-800 mt-0.5">
                        {formatQuantity(detailedPayslip.scheduledWorkingDays)}
                      </div>
                    </div>
                    <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5">
                      <div className="text-slate-500 text-[10px] font-medium uppercase">Worked Days</div>
                      <div className="font-bold text-emerald-700 mt-0.5">
                        {formatQuantity(detailedPayslip.workedDays)}
                      </div>
                    </div>
                    <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5">
                      <div className="text-slate-500 text-[10px] font-medium uppercase">Paid Leave</div>
                      <div className="font-bold text-slate-800 mt-0.5">
                        {formatQuantity(detailedPayslip.paidLeaveDays)}
                      </div>
                    </div>
                    <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5">
                      <div className="text-slate-500 text-[10px] font-medium uppercase">Unpaid Leave</div>
                      <div className="font-bold text-amber-600 mt-0.5">
                        {formatQuantity(detailedPayslip.unpaidLeaveDays)}
                      </div>
                    </div>
                    <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5">
                      <div className="text-slate-500 text-[10px] font-medium uppercase">Absent Days</div>
                      <div className="font-bold text-rose-600 mt-0.5">
                        {formatQuantity(detailedPayslip.absentDays)}
                      </div>
                    </div>
                    <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5">
                      <div className="text-slate-500 text-[10px] font-medium uppercase">Overtime</div>
                      <div className="font-bold text-blue-700 mt-0.5">
                        {detailedPayslip.overtimeMinutes > 0
                          ? `${Math.floor(detailedPayslip.overtimeMinutes / 60)}h ${
                              detailedPayslip.overtimeMinutes % 60
                            }m`
                          : "—"}
                      </div>
                    </div>
                  </div>

                  {/* Earnings & Deductions Tables */}
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    {/* Earnings */}
                    <div className="bg-white border border-slate-200 rounded-xl overflow-hidden shadow-2xs">
                      <div className="bg-slate-100 px-3.5 py-2 text-xs font-bold text-emerald-800 border-b border-slate-200 flex justify-between">
                        <span>EARNINGS & ALLOWANCES</span>
                        <span>AMOUNT (LKR)</span>
                      </div>
                      <div className="p-3.5 space-y-2 text-xs">
                        <div className="flex justify-between py-1 border-b border-slate-100">
                          <span className="text-slate-600 font-medium">Basic Salary</span>
                          <span className="font-mono text-slate-900 font-semibold">
                            {detailedPayslip.basicSalary.toLocaleString("en-US", {
                              minimumFractionDigits: 2,
                              maximumFractionDigits: 2,
                            })}
                          </span>
                        </div>

                        {detailedPayslip.overtimeAmount > 0 && (
                          <div className="flex justify-between py-1 border-b border-slate-100">
                            <span className="text-slate-600 font-medium">Overtime Pay</span>
                            <span className="font-mono text-slate-900 font-semibold">
                              {detailedPayslip.overtimeAmount.toLocaleString("en-US", {
                                minimumFractionDigits: 2,
                                maximumFractionDigits: 2,
                              })}
                            </span>
                          </div>
                        )}

                        {detailedPayslip.items
                          .filter((i) => i.componentType === "EARNING" || i.componentType === "ALLOWANCE")
                          .map((item, i) => (
                            <div
                              key={item.payrollItemId != null ? `payslip-earn-${item.payrollItemId}` : `payslip-earn-idx-${i}`}
                              className="flex justify-between py-1 border-b border-slate-100"
                            >
                              <span className="text-slate-600">{item.componentName}</span>
                              <span className="font-mono text-slate-900">
                                {item.calculatedAmount.toLocaleString("en-US", {
                                  minimumFractionDigits: 2,
                                  maximumFractionDigits: 2,
                                })}
                              </span>
                            </div>
                          ))}

                        <div className="flex justify-between pt-2.5 text-xs font-bold border-t border-slate-200 text-emerald-700">
                          <span>Gross Salary</span>
                          <span className="font-mono">
                            LKR{" "}
                            {detailedPayslip.grossSalary.toLocaleString("en-US", {
                              minimumFractionDigits: 2,
                              maximumFractionDigits: 2,
                            })}
                          </span>
                        </div>
                      </div>
                    </div>

                    {/* Deductions */}
                    <div className="bg-white border border-slate-200 rounded-xl overflow-hidden shadow-2xs">
                      <div className="bg-slate-100 px-3.5 py-2 text-xs font-bold text-rose-800 border-b border-slate-200 flex justify-between">
                        <span>DEDUCTIONS</span>
                        <span>AMOUNT (LKR)</span>
                      </div>
                      <div className="p-3.5 space-y-2 text-xs">
                        {detailedPayslip.items
                          .filter((i) => i.componentType === "DEDUCTION")
                          .map((item, i) => (
                            <div
                              key={item.payrollItemId != null ? `payslip-ded-${item.payrollItemId}` : `payslip-ded-idx-${i}`}
                              className="flex justify-between py-1 border-b border-slate-100"
                            >
                              <span className="text-slate-600">{item.componentName}</span>
                              <span className="font-mono text-slate-900">
                                {item.calculatedAmount.toLocaleString("en-US", {
                                  minimumFractionDigits: 2,
                                  maximumFractionDigits: 2,
                                })}
                              </span>
                            </div>
                          ))}

                        {detailedPayslip.deductionTotal === 0 && (
                          <div className="text-slate-400 py-3 text-center text-xs">No deductions for this period.</div>
                        )}

                        <div className="flex justify-between pt-2.5 text-xs font-bold border-t border-slate-200 text-rose-600">
                          <span>Total Deductions</span>
                          <span className="font-mono">
                            LKR{" "}
                            {detailedPayslip.deductionTotal.toLocaleString("en-US", {
                              minimumFractionDigits: 2,
                              maximumFractionDigits: 2,
                            })}
                          </span>
                        </div>
                      </div>
                    </div>
                  </div>

                  {/* Net Salary Highlight Card */}
                  <div className="bg-blue-50 border border-blue-200 rounded-xl p-4 flex flex-col md:flex-row items-start md:items-center justify-between gap-3 shadow-xs">
                    <div>
                      <div className="text-xs uppercase font-bold text-blue-900 tracking-wider">
                        Net Take-Home Salary
                      </div>
                      <div className="text-xs text-blue-700 italic mt-0.5">
                        Amount in Words: {detailedPayslip.netSalaryInWords}
                      </div>
                    </div>
                    <div className="text-2xl font-black text-blue-900 font-mono">
                      LKR{" "}
                      {detailedPayslip.netSalary.toLocaleString("en-US", {
                        minimumFractionDigits: 2,
                        maximumFractionDigits: 2,
                      })}
                    </div>
                  </div>

                  {/* Employer Contributions Note */}
                  <div className="bg-slate-50 border border-slate-200 rounded-xl p-3 text-xs text-slate-600 space-y-2">
                    <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 pb-2 border-b border-slate-200">
                      <div>
                        <span className="text-[10px] text-slate-500 block">EPF Qualifying Base</span>
                        <span className="font-semibold text-slate-800">
                          LKR {Number(detailedPayslip.epfQualifyingEarnings ?? 0).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                        </span>
                      </div>
                      <div>
                        <span className="text-[10px] text-slate-500 block">Employee EPF ({detailedPayslip.employeeEpfRate ?? 8}%)</span>
                        <span className="font-semibold text-rose-700">
                          LKR {Number(detailedPayslip.employeeEpfAmount ?? 0).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                        </span>
                      </div>
                      <div>
                        <span className="text-[10px] text-slate-500 block">Employer EPF ({detailedPayslip.employerEpfRate ?? 12}%)</span>
                        <span className="font-semibold text-slate-800">
                          LKR {Number(detailedPayslip.employerEpfAmount ?? 0).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                        </span>
                      </div>
                      <div>
                        <span className="text-[10px] text-slate-500 block">Employer ETF ({detailedPayslip.employerEtfRate ?? 3}%)</span>
                        <span className="font-semibold text-slate-800">
                          LKR {Number(detailedPayslip.employerEtfAmount ?? 0).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                        </span>
                      </div>
                    </div>
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div>
                        <span className="font-semibold text-slate-700">Employer Cost Contributions: </span>
                        Total LKR{" "}
                        {detailedPayslip.employerContributionTotal.toLocaleString("en-US", {
                          minimumFractionDigits: 2,
                          maximumFractionDigits: 2,
                        })}{" "}
                        (Total Payroll Cost: LKR{" "}
                        {detailedPayslip.employerPayrollCost.toLocaleString("en-US", {
                          minimumFractionDigits: 2,
                          maximumFractionDigits: 2,
                        })}
                        )
                        {(detailedPayslip.epfNumber || detailedPayslip.etfNumber) && (
                          <span className="ml-2 text-slate-500">
                            · EPF No: {detailedPayslip.epfNumber || "—"} · ETF No: {detailedPayslip.etfNumber || "—"}
                          </span>
                        )}
                      </div>
                      <span className="text-[11px] text-slate-500 italic">
                        * Employer contributions are borne by company and not deducted from salary.
                      </span>
                    </div>
                  </div>
                </>
              )}
            </div>
          </DetailsDialog>
        )}

        {/* Modal: Bulk ZIP Download Confirmation */}
        <ConfirmDialog
          open={showBulkZipModal}
          onOpenChange={setShowBulkZipModal}
          title="Download All Payslips"
          message={`You are about to generate and compress official PDF payslips for all ${totalRecords} finalized employees in period ${selectedPeriodObj?.periodName} (${selectedPeriodObj?.periodCode}). Generation takes place on-demand and packages all files into a single ZIP archive.`}
          confirmLabel="Confirm & Download ZIP"
          variant="primary"
          onConfirm={handleDownloadBulkZip}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

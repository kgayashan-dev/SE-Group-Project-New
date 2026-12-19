"use client";
// Renders the periods page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  CalendarRange,
  Plus,
  Search,
  Edit2,
  RefreshCw,
  Power,
  Clock,
  Calendar,
  ArrowRight,
  Filter,
  Lock,
  Play,
  FileCheck,
  History,
  Info,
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
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import { ConfirmDialog } from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import DateInput from "@/components/forms/DateInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { normalizeApiError } from "@/utils/error";
import { formatDisplayDateTime } from "@/utils/datetime";

export interface PayrollPeriod {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
  startDate: string;
  endDate: string;
  paymentDate: string | null;
  status: "DRAFT" | "OPEN" | "PROCESSING" | "REVIEWED" | "FINALIZED";
  notes: string | null;
  isActive: boolean;
  createdDate: string;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
  openedBy: string | null;
  openedDate: string | null;
  processingStartedBy: string | null;
  processingStartedDate: string | null;
  reviewedBy: string | null;
  reviewedDate: string | null;
  finalizedBy: string | null;
  finalizedDate: string | null;
}

export interface PayrollPeriodHistory {
  historyID: number;
  payrollPeriodID: number;
  fromStatus: string | null;
  toStatus: string;
  transitionDate: string;
  transitionBy: string;
  notes: string | null;
  ipAddress: string | null;
}

interface PeriodFormState {
  payrollPeriodID?: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
  startDate: string;
  endDate: string;
  paymentDate: string;
  notes: string;
  isActive: boolean;
  status?: string;
}

const MONTH_NAMES = [
  "January", "February", "March", "April", "May", "June",
  "July", "August", "September", "October", "November", "December"
];

// Converts data through normalize period into the expected format.
function normalizePeriod(raw: Record<string, unknown>): PayrollPeriod {
  // Returns the result produced by get prop.
  const getProp = (keys: string[]): unknown => {
    for (const k of keys) {
      if (raw[k] !== undefined) return raw[k];
      const lower = k.toLowerCase();
      for (const rawKey of Object.keys(raw)) {
        if (rawKey.toLowerCase() === lower) return raw[rawKey];
      }
    }
    return undefined;
  };

  // Returns the result produced by get str.
  const getStr = (keys: string[], def = ""): string => {
    const val = getProp(keys);
    if (val === undefined || val === null) return def;
    return String(val);
  };

  // Returns the result produced by get num.
  const getNum = (keys: string[], def = 0): number => {
    const val = getProp(keys);
    if (val === undefined || val === null || val === "") return def;
    const parsed = Number(val);
    return isNaN(parsed) ? def : parsed;
  };

  // Returns the result produced by get bool.
  const getBool = (keys: string[], def = false): boolean => {
    const val = getProp(keys);
    if (val === undefined || val === null) return def;
    if (typeof val === "boolean") return val;
    if (typeof val === "number") return val === 1;
    return String(val).toLowerCase() === "true" || String(val) === "1";
  };

  const rawStart = getStr(["startDate", "StartDate"]);
  const rawEnd = getStr(["endDate", "EndDate"]);
  const rawPay = getProp(["paymentDate", "PaymentDate"]) as string | null;

  const rawStatus = getStr(["status", "Status", "periodStatus", "PeriodStatus"], "DRAFT").toUpperCase();
  const validStatus = (["DRAFT", "OPEN", "PROCESSING", "REVIEWED", "FINALIZED"].includes(rawStatus)
    ? rawStatus
    : "DRAFT") as PayrollPeriod["status"];

  return {
    payrollPeriodID: getNum(["payrollPeriodID", "PayrollPeriodID", "id", "ID"]),
    periodCode: getStr(["periodCode", "PeriodCode"]),
    periodName: getStr(["periodName", "PeriodName"]),
    payrollYear: getNum(["payrollYear", "PayrollYear"]),
    payrollMonth: getNum(["payrollMonth", "PayrollMonth"]),
    startDate: rawStart ? rawStart.slice(0, 10) : "",
    endDate: rawEnd ? rawEnd.slice(0, 10) : "",
    paymentDate: rawPay ? String(rawPay).slice(0, 10) : null,
    status: validStatus,
    notes: (getProp(["notes", "Notes"]) as string | null) || null,
    isActive: getBool(["isActive", "IsActive"], true),
    createdDate: getStr(["createdDate", "CreatedDate"]),
    createdBy: (getProp(["createdBy", "CreatedBy"]) as string | null) || null,
    updatedDate: (getProp(["updatedDate", "UpdatedDate"]) as string | null) || null,
    updatedBy: (getProp(["updatedBy", "UpdatedBy"]) as string | null) || null,
    openedBy: (getProp(["openedBy", "OpenedBy"]) as string | null) || null,
    openedDate: (getProp(["openedDate", "OpenedDate"]) as string | null) || null,
    processingStartedBy: (getProp(["processingStartedBy", "ProcessingStartedBy"]) as string | null) || null,
    processingStartedDate: (getProp(["processingStartedDate", "ProcessingStartedDate"]) as string | null) || null,
    reviewedBy: (getProp(["reviewedBy", "ReviewedBy"]) as string | null) || null,
    reviewedDate: (getProp(["reviewedDate", "ReviewedDate"]) as string | null) || null,
    finalizedBy: (getProp(["finalizedBy", "FinalizedBy"]) as string | null) || null,
    finalizedDate: (getProp(["finalizedDate", "FinalizedDate"]) as string | null) || null,
  };
}

// Renders the payroll periods page interface and coordinates its data and user interactions.
export default function PayrollPeriodsPage() {
  const [periods, setPeriods] = useState<PayrollPeriod[]>([]);
  const [loading, setLoading] = useState(true);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const toast = useAppToast();
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters
  const [searchQuery, setSearchQuery] = useState("");
  const [selectedStatus, setSelectedStatus] = useState<"ALL" | "DRAFT" | "OPEN" | "PROCESSING" | "REVIEWED" | "FINALIZED">("ALL");
  const [selectedYear, setSelectedYear] = useState<string>("ALL");
  const [selectedMonth, setSelectedMonth] = useState<string>("ALL");
  const [selectedActive, setSelectedActive] = useState<"ALL" | "ACTIVE" | "INACTIVE">("ALL");

  // Form Modal (Add / Edit)
  const [isFormModalOpen, setIsFormModalOpen] = useState(false);
  const [isSubmittingForm, setIsSubmittingForm] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const initialYear = new Date().getFullYear();
  const initialMonth = new Date().getMonth() + 1;
  const initialStartDate = new Date(initialYear, initialMonth - 1, 1).toISOString().slice(0, 10);
  const initialEndDate = new Date(initialYear, initialMonth, 0).toISOString().slice(0, 10);

  const [formState, setFormState] = useState<PeriodFormState>({
    periodCode: `PR-${initialYear}-${String(initialMonth).padStart(2, "0")}`,
    periodName: `${MONTH_NAMES[initialMonth - 1]} ${initialYear} Payroll`,
    payrollYear: initialYear,
    payrollMonth: initialMonth,
    startDate: initialStartDate,
    endDate: initialEndDate,
    paymentDate: new Date(initialYear, initialMonth, 5).toISOString().slice(0, 10),
    notes: "",
    isActive: true,
  });

  // Status Transition Confirmation Modal
  const [transitionTarget, setTransitionTarget] = useState<{
    period: PayrollPeriod;
    targetStatus: "OPEN" | "PROCESSING" | "REVIEWED" | "FINALIZED";
  } | null>(null);
  const [transitionNotes, setTransitionNotes] = useState("");
  const [isTransitioning, setIsTransitioning] = useState(false);
  const [transitionError, setTransitionError] = useState<string | null>(null);

  // Active Toggle Confirmation Modal
  const [activeToggleTarget, setActiveToggleTarget] = useState<PayrollPeriod | null>(null);
  const [isTogglingActive, setIsTogglingActive] = useState(false);

  // Details & History Modal
  const [detailsPeriod, setDetailsPeriod] = useState<PayrollPeriod | null>(null);
  const [historyList, setHistoryList] = useState<PayrollPeriodHistory[]>([]);
  const [loadingHistory, setLoadingHistory] = useState(false);

  const [refreshTrigger, setRefreshTrigger] = useState(0);

  // Fetch Periods
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for load.
    async function load() {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/PayrollPeriod/GetPayrollPeriodList`, { credentials: "include" });
        if (!res.ok) {
          throw new Error(`Failed to load payroll periods (${res.status})`);
        }
        const data = await res.json();
        const items = Array.isArray(data.data) ? data.data : Array.isArray(data) ? data : [];
        if (!ignore) {
          setPeriods(items.map((item: Record<string, unknown>) => normalizePeriod(item)));
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading payroll periods"));
        }
      } finally {
        if (!ignore) {
          setLoading(false);
          setIsRefreshing(false);
        }
      }
    }

    load();
    return () => {
      ignore = true;
    };
  }, [refreshTrigger]);

  const fetchPeriods = useCallback(() => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  }, []);

  // Fetch History for details
  const fetchHistory = async (periodId: number) => {
    setLoadingHistory(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollPeriod/GetPayrollPeriodStatusHistory?payrollPeriodId=${periodId}`, {
        credentials: "include",
      });
      if (res.ok) {
        const data = await res.json();
        const items = Array.isArray(data.data) ? data.data : Array.isArray(data) ? data : [];
        setHistoryList(items);
      }
    } catch (err) {
      console.error("Error fetching status history:", err);
    } finally {
      setLoadingHistory(false);
    }
  };

  // KPIs
  const kpis = useMemo(() => {
    const total = periods.length;
    const openOrProcessing = periods.filter((p) => p.status === "OPEN" || p.status === "PROCESSING").length;
    const draft = periods.filter((p) => p.status === "DRAFT").length;
    const finalized = periods.filter((p) => p.status === "FINALIZED").length;
    return { total, openOrProcessing, draft, finalized };
  }, [periods]);

  // Distinct Years
  const distinctYears = useMemo(() => {
    const years = new Set<number>();
    periods.forEach((p) => {
      if (p.payrollYear) years.add(p.payrollYear);
    });
    years.add(new Date().getFullYear());
    years.add(new Date().getFullYear() + 1);
    return Array.from(years).sort((a, b) => b - a);
  }, [periods]);

  // Filtered Periods
  const filteredPeriods = useMemo(() => {
    return periods.filter((p) => {
      if (selectedStatus !== "ALL" && p.status !== selectedStatus) return false;
      if (selectedYear !== "ALL" && String(p.payrollYear) !== selectedYear) return false;
      if (selectedMonth !== "ALL" && String(p.payrollMonth) !== selectedMonth) return false;
      if (selectedActive === "ACTIVE" && !p.isActive) return false;
      if (selectedActive === "INACTIVE" && p.isActive) return false;

      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase().trim();
        const codeMatch = p.periodCode.toLowerCase().includes(q);
        const nameMatch = p.periodName.toLowerCase().includes(q);
        const notesMatch = p.notes ? p.notes.toLowerCase().includes(q) : false;
        if (!codeMatch && !nameMatch && !notesMatch) return false;
      }

      return true;
    });
  }, [periods, selectedStatus, selectedYear, selectedMonth, selectedActive, searchQuery]);

  // Open Add Modal
  const handleOpenAddModal = () => {
    const nextYear = new Date().getFullYear();
    const nextMonth = new Date().getMonth() + 1;
    const start = new Date(nextYear, nextMonth - 1, 1).toISOString().slice(0, 10);
    const end = new Date(nextYear, nextMonth, 0).toISOString().slice(0, 10);

    setFormState({
      periodCode: `PR-${nextYear}-${String(nextMonth).padStart(2, "0")}`,
      periodName: `${MONTH_NAMES[nextMonth - 1]} ${nextYear} Payroll`,
      payrollYear: nextYear,
      payrollMonth: nextMonth,
      startDate: start,
      endDate: end,
      paymentDate: new Date(nextYear, nextMonth, 5).toISOString().slice(0, 10),
      notes: "",
      isActive: true,
      status: "DRAFT",
    });
    setFormError(null);
    setIsFormModalOpen(true);
  };

  // Open Edit Modal
  const handleOpenEditModal = (period: PayrollPeriod) => {
    setFormState({
      payrollPeriodID: period.payrollPeriodID,
      periodCode: period.periodCode,
      periodName: period.periodName,
      payrollYear: period.payrollYear,
      payrollMonth: period.payrollMonth,
      startDate: period.startDate,
      endDate: period.endDate,
      paymentDate: period.paymentDate || "",
      notes: period.notes || "",
      isActive: period.isActive,
      status: period.status,
    });
    setFormError(null);
    setIsFormModalOpen(true);
  };

  // Submit Add / Edit Form
  const handleSubmitForm = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);
    setIsSubmittingForm(true);

    try {
      const isUpdate = Boolean(formState.payrollPeriodID);
      const action = isUpdate ? "U" : "I";

      const payload = {
        action,
        payrollPeriodID: formState.payrollPeriodID,
        periodCode: formState.periodCode.trim().toUpperCase(),
        periodName: formState.periodName.trim(),
        payrollYear: Number(formState.payrollYear),
        payrollMonth: Number(formState.payrollMonth),
        startDate: formState.startDate,
        endDate: formState.endDate,
        paymentDate: formState.paymentDate ? formState.paymentDate : null,
        notes: formState.notes.trim() || null,
        isActive: formState.isActive,
      };

      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollPeriod/SavePayrollPeriod`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (!res.ok) {
        throw new Error(data.message || `Failed to save payroll period (${res.status})`);
      }

      setIsFormModalOpen(false);
      setSuccessMsg(isUpdate ? "Payroll period updated successfully." : "Payroll period created successfully.");
      fetchPeriods();
    } catch (err: unknown) {
      setFormError(normalizeApiError(err, "Error saving payroll period."));
    } finally {
      setIsSubmittingForm(false);
    }
  };

  // Submit Status Transition
  const handleConfirmTransition = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!transitionTarget) return;
    setIsTransitioning(true);
    setTransitionError(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollPeriod/ChangePayrollPeriodStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollPeriodID: transitionTarget.period.payrollPeriodID,
          newStatus: transitionTarget.targetStatus,
          notes: transitionNotes.trim() || null,
        }),
      });

      const data = await res.json();
      if (!res.ok) {
        throw new Error(data.message || `Failed to transition status (${res.status})`);
      }

      setSuccessMsg(`Payroll period ${transitionTarget.period.periodCode} transitioned to ${transitionTarget.targetStatus} successfully.`);
      setTransitionTarget(null);
      setTransitionNotes("");
      fetchPeriods();
    } catch (err: unknown) {
      setTransitionError(normalizeApiError(err, "Error transitioning status."));
    } finally {
      setIsTransitioning(false);
    }
  };

  // Submit Active Status Toggle
  const handleConfirmActiveToggle = async () => {
    if (!activeToggleTarget) return;
    setIsTogglingActive(true);

    try {
      const baseUrl = await getApiBaseUrl();
      const targetActive = !activeToggleTarget.isActive;

      const res = await fetch(`${baseUrl}/api/PayrollPeriod/SetPayrollPeriodActiveStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          payrollPeriodID: activeToggleTarget.payrollPeriodID,
          isActive: targetActive,
        }),
      });

      const data = await res.json();
      if (!res.ok) {
        throw new Error(data.message || `Failed to toggle active status (${res.status})`);
      }

      setActiveToggleTarget(null);
      setSuccessMsg(targetActive ? "Payroll period activated successfully." : "Payroll period deactivated successfully.");
      fetchPeriods();
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error toggling status."));
    } finally {
      setIsTogglingActive(false);
    }
  };

  const columns: ColumnDef<PayrollPeriod>[] = [
    {
      key: "period",
      header: "Period",
      render: (p) => (
        <div>
          <div className="flex items-center gap-2 whitespace-nowrap">
            <span className="font-mono font-bold text-xs px-2 py-0.5 rounded bg-blue-50 text-blue-700 border border-blue-200">
              {p.periodCode}
            </span>
            <span className="font-semibold text-slate-900">{p.periodName}</span>
          </div>
          {p.notes && (
            <div className="text-[11px] text-slate-400 mt-1 italic truncate max-w-[280px]" title={p.notes}>
              {p.notes}
            </div>
          )}
        </div>
      ),
    },
    {
      key: "monthYear",
      header: "Year & Month",
      render: (p) => (
        <div className="whitespace-nowrap">
          <div className="font-medium text-slate-800">
            {MONTH_NAMES[p.payrollMonth - 1] || p.payrollMonth}
          </div>
          <div className="text-[11px] text-slate-400 mt-0.5">{p.payrollYear}</div>
        </div>
      ),
    },
    {
      key: "effectiveRange",
      header: "Effective Range",
      render: (p) => (
        <div className="flex items-center gap-1.5 text-xs text-slate-800 whitespace-nowrap">
          <span className="font-medium">{p.startDate}</span>
          <ArrowRight className="w-3 h-3 text-slate-400" />
          <span className="font-medium">{p.endDate}</span>
        </div>
      ),
    },
    {
      key: "paymentDate",
      header: "Payment Date",
      render: (p) => (
        <span className="text-xs font-medium text-slate-700 whitespace-nowrap">
          {p.paymentDate || "—"}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (p) => <StatusBadge status={p.status} dot size="sm" />,
    },
    {
      key: "active",
      header: "Active",
      render: (p) => <StatusBadge status={p.isActive ? "ACTIVE" : "INACTIVE"} size="sm" />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (p) => (
        <div className="flex items-center justify-end gap-1.5 whitespace-nowrap">
          {p.status === "DRAFT" && (
            <PrimaryButton
              size="sm"
              onClick={() => setTransitionTarget({ period: p, targetStatus: "OPEN" })}
              disabled={!p.isActive}
              className="text-[11px] h-7 px-2 bg-emerald-600 hover:bg-emerald-700"
              title={p.isActive ? "Open Period for Time Capture" : "Activate period first to open"}
            >
              <Play className="w-3 h-3 mr-1" />
              Open
            </PrimaryButton>
          )}

          {p.status === "OPEN" && (
            <PrimaryButton
              size="sm"
              onClick={() => setTransitionTarget({ period: p, targetStatus: "PROCESSING" })}
              className="text-[11px] h-7 px-2"
              title="Start Payroll Processing"
            >
              <Play className="w-3 h-3 mr-1" />
              Process
            </PrimaryButton>
          )}

          {p.status === "PROCESSING" && (
            <PrimaryButton
              size="sm"
              onClick={() => setTransitionTarget({ period: p, targetStatus: "REVIEWED" })}
              className="text-[11px] h-7 px-2 bg-indigo-600 hover:bg-indigo-700"
              title="Mark Calculations Reviewed"
            >
              <FileCheck className="w-3 h-3 mr-1" />
              Review
            </PrimaryButton>
          )}

          {p.status === "REVIEWED" && (
            <PrimaryButton
              size="xs"
              onClick={() => setTransitionTarget({ period: p, targetStatus: "FINALIZED" })}
              className="bg-purple-600 hover:bg-purple-700"
              title="Finalize Payroll Period (Immutable)"
            >
              <Lock />
              Finalize
            </PrimaryButton>
          )}

          {(p.status === "DRAFT" || p.status === "OPEN") && (
            <SecondaryButton
              size="xs"
              onClick={() => handleOpenEditModal(p)}
              className="px-2 text-slate-500 hover:text-blue-600"
              title={p.status === "OPEN" ? "Edit metadata (date boundaries locked)" : "Edit Period"}
            >
              <Edit2 className="w-3.5 h-3.5" />
            </SecondaryButton>
          )}

          {p.status === "DRAFT" && (
            <SecondaryButton
              size="sm"
              onClick={() => setActiveToggleTarget(p)}
              className={`p-1 h-7 ${
                p.isActive
                  ? "text-slate-500 hover:text-rose-600 hover:bg-rose-50"
                  : "text-slate-500 hover:text-emerald-600 hover:bg-emerald-50"
              }`}
              title={p.isActive ? "Deactivate Draft Period" : "Activate Draft Period"}
            >
              <Power className="w-3.5 h-3.5" />
            </SecondaryButton>
          )}

          <SecondaryButton
            size="sm"
            onClick={() => {
              setDetailsPeriod(p);
              fetchHistory(p.payrollPeriodID);
            }}
            className="p-1 h-7 text-slate-500 hover:text-slate-800"
            title="View Details & Status History"
          >
            <History className="w-3.5 h-3.5" />
          </SecondaryButton>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.PAYROLL_PERIODS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<CalendarRange className="w-4 h-4" />}
          breadcrumbs={["Payroll", "Payroll Periods"]}
          pageTitle="Payroll Periods"
          description="Create, open, and manage monthly payroll periods."
          onRefresh={fetchPeriods}
          isRefreshing={isRefreshing}
          actions={
            <PrimaryButton onClick={handleOpenAddModal} className="text-xs h-8">
              <Plus className="w-3.5 h-3.5 mr-1" />
              New Period
            </PrimaryButton>
          }
        />

        {/* Clean 4-Card Summary */}
        <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <p className="text-[11px] font-medium text-slate-500">Total Periods</p>
            <p className="text-lg font-bold text-slate-900 mt-0.5">{kpis.total}</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <p className="text-[11px] font-medium text-slate-500">Open / Processing</p>
            <p className="text-lg font-bold text-emerald-700 mt-0.5">{kpis.openOrProcessing}</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <p className="text-[11px] font-medium text-slate-500">Draft</p>
            <p className="text-lg font-bold text-slate-700 mt-0.5">{kpis.draft}</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <p className="text-[11px] font-medium text-slate-500">Finalized</p>
            <p className="text-lg font-bold text-purple-700 mt-0.5">{kpis.finalized}</p>
          </AppCard>
        </div>

        {/* Filter Controls Bar */}
        <AppCard className="p-3 space-y-2.5">
          <div className="flex flex-col md:flex-row gap-2.5 items-stretch md:items-center justify-between">
            <div className="relative flex-1 min-w-[220px]">
              <Search className="w-3.5 h-3.5 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
              <input
                type="text"
                placeholder="Search by Period Code, Name, or Notes..."
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                className="w-full pl-8 pr-3 py-1.5 text-xs rounded-lg border border-slate-200 bg-white placeholder-slate-400 text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <div className="flex items-center gap-1.5 min-w-[120px]">
              <Calendar className="w-3.5 h-3.5 text-slate-400 shrink-0" />
              <select
                value={selectedYear}
                onChange={(e) => setSelectedYear(e.target.value)}
                className="w-full py-1.5 px-2.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Years</option>
                {distinctYears.map((yr) => (
                  <option key={yr} value={yr}>
                    {yr}
                  </option>
                ))}
              </select>
            </div>

            <div className="flex items-center gap-1.5 min-w-[130px]">
              <Clock className="w-3.5 h-3.5 text-slate-400 shrink-0" />
              <select
                value={selectedMonth}
                onChange={(e) => setSelectedMonth(e.target.value)}
                className="w-full py-1.5 px-2.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Months</option>
                {MONTH_NAMES.map((name, idx) => (
                  <option key={`month-filter-${idx + 1}`} value={idx + 1}>
                    {name}
                  </option>
                ))}
              </select>
            </div>

            <div className="flex items-center gap-1.5 min-w-[120px]">
              <select
                value={selectedActive}
                onChange={(e) => setSelectedActive(e.target.value as "ALL" | "ACTIVE" | "INACTIVE")}
                className="w-full py-1.5 px-2.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Active</option>
                <option value="ACTIVE">Active Only</option>
                <option value="INACTIVE">Inactive Only</option>
              </select>
            </div>

            <SecondaryButton
              size="sm"
              onClick={fetchPeriods}
              disabled={isRefreshing}
              className="text-xs h-8 shrink-0"
              title="Refresh periods"
            >
              <RefreshCw className={`w-3.5 h-3.5 mr-1 ${isRefreshing ? "animate-spin" : ""}`} />
              Refresh
            </SecondaryButton>
          </div>

          {/* Status Pills */}
          <div className="flex flex-wrap items-center gap-1.5 pt-2 border-t border-slate-100">
            <span className="text-[11px] font-medium text-slate-400 flex items-center gap-1 mr-1">
              <Filter className="w-3 h-3" /> Status:
            </span>
            {(["ALL", "DRAFT", "OPEN", "PROCESSING", "REVIEWED", "FINALIZED"] as const).map((st) => (
              <button
                key={st}
                type="button"
                onClick={() => setSelectedStatus(st)}
                className={`px-2.5 py-1 text-xs font-semibold rounded-md transition-colors cursor-pointer ${
                  selectedStatus === st
                    ? "bg-blue-600 text-white shadow-xs"
                    : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                }`}
              >
                {st === "ALL" && "All"}
                {st === "DRAFT" && "Draft"}
                {st === "OPEN" && "Open"}
                {st === "PROCESSING" && "Processing"}
                {st === "REVIEWED" && "Reviewed"}
                {st === "FINALIZED" && "Finalized"}
              </button>
            ))}
          </div>
        </AppCard>

        {/* Periods Data Table */}
        <DataTable<PayrollPeriod>
          data={filteredPeriods}
          columns={columns}
          isLoading={loading}
          rowKey={(p, idx) => `payroll-period-${p.payrollPeriodID ?? idx}-${idx}`}
          emptyTitle="No payroll periods found"
          emptyDescription="Create a new period or adjust your search filters."
        />

        {/* Modal: Create / Edit Period */}
        <FormDialog
          open={isFormModalOpen}
          onOpenChange={setIsFormModalOpen}
          title={formState.payrollPeriodID ? "Edit Payroll Period" : "Create New Payroll Period"}
          description={
            formState.status === "OPEN"
              ? "Period is OPEN: Date boundaries are locked. You may update name, payment date, and notes."
              : "Define monthly payroll cycle and processing dates."
          }
          onSubmit={handleSubmitForm}
          isSubmitting={isSubmittingForm}
          submitLabel={formState.payrollPeriodID ? "Save Changes" : "Create Period"}
          maxWidth="max-w-lg"
        >
          <div className="space-y-3.5">
            {formError && (
              <AppAlert variant="error" title="Error" message={formError} />
            )}

            {formState.status === "OPEN" && (
              <div className="p-3 bg-amber-50 border border-amber-200 rounded-lg text-amber-800 text-xs flex items-start gap-2">
                <Info className="w-4 h-4 shrink-0 text-amber-600 mt-0.5" />
                <span>
                  This period is in <strong>OPEN</strong> status. Start date and end date are permanently locked to preserve time records.
                </span>
              </div>
            )}

            <div className="grid grid-cols-2 gap-3">
              <FormField label="Period Code" required>
                <TextInput
                  required
                  value={formState.periodCode}
                  onChange={(e) => setFormState({ ...formState, periodCode: e.target.value.toUpperCase() })}
                  placeholder="e.g. PR-2028-01"
                  className="font-mono"
                />
              </FormField>

              <FormField label="Period Name" required>
                <TextInput
                  required
                  value={formState.periodName}
                  onChange={(e) => setFormState({ ...formState, periodName: e.target.value })}
                  placeholder="e.g. January 2028 Payroll"
                />
              </FormField>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <FormField label="Payroll Year" required>
                <select
                  value={formState.payrollYear}
                  disabled={formState.status === "OPEN"}
                  onChange={(e) => {
                    const yr = Number(e.target.value);
                    setFormState({
                      ...formState,
                      payrollYear: yr,
                      periodCode: `PR-${yr}-${String(formState.payrollMonth).padStart(2, "0")}`,
                      periodName: `${MONTH_NAMES[formState.payrollMonth - 1]} ${yr} Payroll`,
                    });
                  }}
                  className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white focus:outline-none focus:ring-2 focus:ring-blue-500 disabled:bg-slate-100"
                >
                  {distinctYears.map((yr) => (
                    <option key={yr} value={yr}>
                      {yr}
                    </option>
                  ))}
                </select>
              </FormField>

              <FormField label="Payroll Month" required>
                <select
                  value={formState.payrollMonth}
                  disabled={formState.status === "OPEN"}
                  onChange={(e) => {
                    const mo = Number(e.target.value);
                    const s = new Date(formState.payrollYear, mo - 1, 1).toISOString().slice(0, 10);
                    const ed = new Date(formState.payrollYear, mo, 0).toISOString().slice(0, 10);
                    const pd = new Date(formState.payrollYear, mo, 5).toISOString().slice(0, 10);
                    setFormState({
                      ...formState,
                      payrollMonth: mo,
                      periodCode: `PR-${formState.payrollYear}-${String(mo).padStart(2, "0")}`,
                      periodName: `${MONTH_NAMES[mo - 1]} ${formState.payrollYear} Payroll`,
                      startDate: s,
                      endDate: ed,
                      paymentDate: pd,
                    });
                  }}
                  className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white focus:outline-none focus:ring-2 focus:ring-blue-500 disabled:bg-slate-100"
                >
                  {MONTH_NAMES.map((name, idx) => (
                    <option key={`modal-month-${idx + 1}`} value={idx + 1}>
                      {name}
                    </option>
                  ))}
                </select>
              </FormField>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <FormField label="Start Date" required>
                <DateInput
                  required
                  disabled={formState.status === "OPEN"}
                  value={formState.startDate}
                  onChange={(e) => setFormState({ ...formState, startDate: e.target.value })}
                />
              </FormField>

              <FormField label="End Date" required>
                <DateInput
                  required
                  disabled={formState.status === "OPEN"}
                  value={formState.endDate}
                  onChange={(e) => setFormState({ ...formState, endDate: e.target.value })}
                />
              </FormField>
            </div>

            <FormField label="Scheduled Payment Date" description="Payment date must be on or after the end date.">
              <DateInput
                value={formState.paymentDate}
                onChange={(e) => setFormState({ ...formState, paymentDate: e.target.value })}
              />
            </FormField>

            <FormField label="Notes / Remarks">
              <TextArea
                rows={2}
                value={formState.notes}
                onChange={(e) => setFormState({ ...formState, notes: e.target.value })}
                placeholder="Optional notes or instructions for this payroll cycle..."
              />
            </FormField>
          </div>
        </FormDialog>

        {/* Modal: Status Transition Confirmation */}
        <FormDialog
          open={!!transitionTarget}
          onOpenChange={(open) => {
            if (!open) setTransitionTarget(null);
          }}
          title={transitionTarget ? `Transition to ${transitionTarget.targetStatus}` : "Transition Status"}
          onSubmit={handleConfirmTransition}
          isSubmitting={isTransitioning}
          submitLabel={isTransitioning ? "Transitioning..." : "Confirm Transition"}
          maxWidth="max-w-md"
        >
          {transitionTarget && (
            <div className="space-y-3.5 text-xs">
              {transitionError && (
                <AppAlert variant="error" title="Error" message={transitionError} />
              )}

              <p className="text-slate-600 leading-relaxed">
                Are you sure you want to transition period{" "}
                <strong className="text-slate-900">{transitionTarget.period.periodCode}</strong> from{" "}
                <span className="font-semibold text-slate-700">{transitionTarget.period.status}</span> to{" "}
                <span className="font-semibold text-blue-700">{transitionTarget.targetStatus}</span>?
              </p>

              {transitionTarget.targetStatus === "OPEN" && (
                <div className="p-3 bg-emerald-50 border border-emerald-200 rounded-lg text-emerald-800 leading-relaxed">
                  Opening this period will lock its start and end date boundaries. Employees and managers will be able to log and approve attendance against this cycle.
                </div>
              )}

              {transitionTarget.targetStatus === "PROCESSING" && (
                <div className="p-3 bg-blue-50 border border-blue-200 rounded-lg text-blue-800 leading-relaxed">
                  Starting processing locks period editing while gross-to-net calculations are executed.
                </div>
              )}

              {transitionTarget.targetStatus === "REVIEWED" && (
                <div className="p-3 bg-indigo-50 border border-indigo-200 rounded-lg text-indigo-800 leading-relaxed">
                  Marking reviewed indicates that gross wages, deductions, and variance checks have been verified.
                </div>
              )}

              {transitionTarget.targetStatus === "FINALIZED" && (
                <div className="p-3 bg-purple-50 border border-purple-200 rounded-lg text-purple-900 leading-relaxed">
                  <strong>Warning: Finalized periods are permanent and immutable!</strong> Once finalized, a period cannot be edited, reopened, deactivated, or deleted under any circumstances.
                </div>
              )}

              <FormField label="Transition Notes (Optional)">
                <TextArea
                  rows={2}
                  value={transitionNotes}
                  onChange={(e) => setTransitionNotes(e.target.value)}
                  placeholder="Add an audit note for this status change..."
                />
              </FormField>
            </div>
          )}
        </FormDialog>

        {/* Modal: Active Status Toggle Confirmation */}
        <ConfirmDialog
          open={!!activeToggleTarget}
          onOpenChange={(open) => {
            if (!open) setActiveToggleTarget(null);
          }}
          title={activeToggleTarget?.isActive ? "Deactivate Period" : "Activate Period"}
          message={
            activeToggleTarget ? (
              <span>
                Are you sure you want to {activeToggleTarget.isActive ? "deactivate" : "activate"}{" "}
                <strong>{activeToggleTarget.periodCode}</strong>?
              </span>
            ) : ""
          }
          confirmLabel={activeToggleTarget?.isActive ? "Deactivate" : "Activate"}
          variant={activeToggleTarget?.isActive ? "danger" : "primary"}
          isLoading={isTogglingActive}
          onConfirm={handleConfirmActiveToggle}
        />

        {/* Modal: Period Details & Status History */}
        <DetailsDialog
          open={!!detailsPeriod}
          onOpenChange={(open) => {
            if (!open) setDetailsPeriod(null);
          }}
          title={detailsPeriod ? `${detailsPeriod.periodCode} - ${detailsPeriod.periodName}` : "Period Details"}
          maxWidth="max-w-2xl"
        >
          {detailsPeriod && (
            <div className="space-y-5 text-xs">
              {/* Status & Date Summary */}
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5 bg-slate-50 p-3.5 rounded-xl border border-slate-200/70">
                <div>
                  <span className="text-[10px] font-semibold text-slate-400 uppercase">Current Status</span>
                  <div className="mt-0.5 font-bold text-xs text-slate-800">{detailsPeriod.status}</div>
                </div>
                <div>
                  <span className="text-[10px] font-semibold text-slate-400 uppercase">Cycle</span>
                  <div className="mt-0.5 font-bold text-xs text-slate-800">
                    {MONTH_NAMES[detailsPeriod.payrollMonth - 1]} {detailsPeriod.payrollYear}
                  </div>
                </div>
                <div>
                  <span className="text-[10px] font-semibold text-slate-400 uppercase">Start Date</span>
                  <div className="mt-0.5 font-bold text-xs text-slate-800">{detailsPeriod.startDate}</div>
                </div>
                <div>
                  <span className="text-[10px] font-semibold text-slate-400 uppercase">End Date</span>
                  <div className="mt-0.5 font-bold text-xs text-slate-800">{detailsPeriod.endDate}</div>
                </div>
              </div>

              {/* Audit & Workflow Milestones */}
              <div className="space-y-2">
                <h4 className="font-bold text-slate-800 uppercase tracking-wider text-[11px]">
                  Workflow Milestones
                </h4>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs text-slate-600">
                  <div className="p-2.5 rounded-lg border border-slate-100 bg-slate-50/50">
                    <span className="text-[10px] font-medium text-slate-400">Created:</span>
                    <div className="font-semibold text-slate-800 mt-0.5">
                      {detailsPeriod.createdDate ? formatDisplayDateTime(detailsPeriod.createdDate) : "—"}{" "}
                      <span className="text-slate-400 font-normal">by {detailsPeriod.createdBy || "System"}</span>
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg border border-slate-100 bg-slate-50/50">
                    <span className="text-[10px] font-medium text-slate-400">Opened:</span>
                    <div className="font-semibold text-slate-800 mt-0.5">
                      {detailsPeriod.openedDate ? formatDisplayDateTime(detailsPeriod.openedDate) : "Not Opened"}{" "}
                      {detailsPeriod.openedBy && (
                        <span className="text-slate-400 font-normal">by {detailsPeriod.openedBy}</span>
                      )}
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg border border-slate-100 bg-slate-50/50">
                    <span className="text-[10px] font-medium text-slate-400">Processing Started:</span>
                    <div className="font-semibold text-slate-800 mt-0.5">
                      {detailsPeriod.processingStartedDate
                        ? formatDisplayDateTime(detailsPeriod.processingStartedDate)
                        : "Not Started"}{" "}
                      {detailsPeriod.processingStartedBy && (
                        <span className="text-slate-400 font-normal">by {detailsPeriod.processingStartedBy}</span>
                      )}
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg border border-slate-100 bg-slate-50/50">
                    <span className="text-[10px] font-medium text-slate-400">Reviewed:</span>
                    <div className="font-semibold text-slate-800 mt-0.5">
                      {detailsPeriod.reviewedDate
                        ? formatDisplayDateTime(detailsPeriod.reviewedDate)
                        : "Not Reviewed"}{" "}
                      {detailsPeriod.reviewedBy && (
                        <span className="text-slate-400 font-normal">by {detailsPeriod.reviewedBy}</span>
                      )}
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg border border-slate-100 bg-slate-50/50 sm:col-span-2">
                    <span className="text-[10px] font-medium text-slate-400">Finalized:</span>
                    <div className="font-semibold text-slate-800 mt-0.5">
                      {detailsPeriod.finalizedDate
                        ? formatDisplayDateTime(detailsPeriod.finalizedDate)
                        : "Not Finalized"}{" "}
                      {detailsPeriod.finalizedBy && (
                        <span className="text-slate-400 font-normal">by {detailsPeriod.finalizedBy}</span>
                      )}
                    </div>
                  </div>
                </div>
              </div>

              {/* Status Transition History Timeline */}
              <div className="space-y-2.5 pt-1">
                <h4 className="font-bold text-slate-800 uppercase tracking-wider text-[11px] flex items-center gap-1.5">
                  <History className="w-3.5 h-3.5 text-slate-500" />
                  Status Transition History
                </h4>

                {loadingHistory ? (
                  <div className="py-6 text-center text-slate-400 text-xs">
                    <RefreshCw className="w-4 h-4 animate-spin inline-block mr-1.5 text-blue-500" />
                    Loading history records...
                  </div>
                ) : historyList.length === 0 ? (
                  <div className="py-4 text-center text-slate-400 text-xs italic bg-slate-50 rounded-lg border border-slate-100">
                    No status transitions recorded.
                  </div>
                ) : (
                  <div className="space-y-2 relative pl-4 border-l-2 border-slate-200">
                    {historyList.map((h, i) => (
                      <div
                        key={
                          h.historyID != null
                            ? `history-${h.historyID}`
                            : `history-index-${i}`
                        }
                        className="relative group"
                      >
                        <div className="absolute -left-[21px] top-1.5 w-2.5 h-2.5 rounded-full bg-blue-500 ring-4 ring-white" />
                        <div className="bg-slate-50 p-2.5 rounded-lg border border-slate-200/60 text-xs">
                          <div className="flex items-center justify-between">
                            <div className="font-semibold text-slate-800 flex items-center gap-1.5">
                              <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-slate-200 text-slate-700">
                                {h.fromStatus || "START"}
                              </span>
                              <ArrowRight className="w-3 h-3 text-slate-400" />
                              <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-blue-100 text-blue-700 font-bold">
                                {h.toStatus}
                              </span>
                            </div>
                            <span className="text-[10px] text-slate-400">
                              {formatDisplayDateTime(h.transitionDate)}
                            </span>
                          </div>
                          <div className="text-[11px] text-slate-500 mt-1 flex items-center gap-2">
                            <span>By: <strong>{h.transitionBy}</strong></span>
                            {h.notes && <span>• <em>&ldquo;{h.notes}&rdquo;</em></span>}
                          </div>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          )}
        </DetailsDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

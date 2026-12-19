"use client";
// Renders the leave balances page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  Clock,
  Plus,
  SlidersHorizontal,
  ArrowUpDown,
  Info,
  Check,
  Zap,
  AlertCircle,
  Search,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import PageToolbar from "@/components/layout/PageToolbar";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import RecordSearchDialog, { rankSearchMatches } from "@/components/dialogs/RecordSearchDialog";
import { PrimaryButton } from "@/components/ui/button";
import FormField from "@/components/forms/FormField";
import NumberInput from "@/components/forms/NumberInput";
import TextArea from "@/components/forms/TextArea";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatQuantity, formatDays } from "@/utils/formatters";

export interface EmployeeLeaveBalance {
  leaveBalanceID: number;
  employeeID: number;
  employeeCode: string;
  employeeName: string;
  employeeEmail: string | null;
  departmentID: number | null;
  departmentCode: string | null;
  departmentName: string | null;
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  isPaid: boolean;
  allowHalfDay: boolean;
  requiresDocument: boolean;
  leaveYear: number;
  allocatedDays: number;
  carriedDays: number;
  usedDays: number;
  pendingDays: number;
  adjustedDays: number;
  totalEntitlement: number;
  remainingDays: number;
  lastAdjustmentReason: string | null;
  lastAdjustmentDate: string | null;
  isActive: boolean;
}

export interface DepartmentLookup {
  departmentID: number;
  departmentCode: string;
  departmentName: string;
}

export interface LeaveTypeLookup {
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  defaultDays: number;
  isPaid: boolean;
  displayName: string;
}

export interface EmployeeLookup {
  employeeID: number;
  employeeNumber: string;
  displayName: string;
  departmentID: number | null;
}

// Converts data through normalize balance into the expected format.
function normalizeBalance(raw: Record<string, unknown>): EmployeeLeaveBalance {
  const rawBalanceId =
    raw.LeaveBalanceID ??
    raw.leaveBalanceID ??
    raw.LeaveBalanceId ??
    raw.leaveBalanceId ??
    raw.BalanceID ??
    raw.balanceID ??
    raw.BalanceId ??
    raw.balanceId ??
    raw.Id ??
    raw.id ??
    0;

  const rawEmpId =
    raw.EmployeeID ??
    raw.employeeID ??
    raw.EmployeeId ??
    raw.employeeId ??
    raw.EmpID ??
    raw.empID ??
    0;

  const rawTypeId =
    raw.LeaveTypeID ??
    raw.leaveTypeID ??
    raw.LeaveTypeId ??
    raw.leaveTypeId ??
    raw.TypeID ??
    raw.typeID ??
    0;

  const allocated = Number(raw.AllocatedDays ?? raw.allocatedDays ?? 0);
  const carried = Number(raw.CarriedDays ?? raw.carriedDays ?? 0);
  const adjusted = Number(raw.AdjustedDays ?? raw.adjustedDays ?? 0);
  const used = Number(raw.UsedDays ?? raw.usedDays ?? 0);
  const pending = Number(raw.PendingDays ?? raw.pendingDays ?? 0);
  const total = Number(raw.TotalEntitlement ?? raw.totalEntitlement ?? allocated + carried + adjusted);
  const remaining = Number(
    raw.RemainingDays ?? raw.remainingDays ?? allocated + carried + adjusted - used - pending
  );

  // Normalizes the leave balance data into the expected format.
  return {
    leaveBalanceID: Number(rawBalanceId),
    employeeID: Number(rawEmpId),
    employeeCode: String(raw.EmployeeCode ?? raw.employeeCode ?? raw.EmployeeNumber ?? raw.employeeNumber ?? ""),
    employeeName: String(raw.EmployeeName ?? raw.employeeName ?? raw.DisplayName ?? "Employee"),
    employeeEmail: (raw.EmployeeEmail ?? raw.employeeEmail ?? null) as string | null,
    departmentID: raw.DepartmentID ? Number(raw.DepartmentID) : null,
    departmentCode: (raw.DepartmentCode ?? raw.departmentCode ?? null) as string | null,
    departmentName: (raw.DepartmentName ?? raw.departmentName ?? null) as string | null,
    leaveTypeID: Number(rawTypeId),
    leaveTypeCode: String(raw.LeaveTypeCode ?? raw.leaveTypeCode ?? ""),
    leaveTypeName: String(raw.LeaveTypeName ?? raw.leaveTypeName ?? ""),
    isPaid: Boolean(raw.IsPaid ?? raw.isPaid ?? true),
    allowHalfDay: Boolean(raw.AllowHalfDay ?? raw.allowHalfDay ?? true),
    requiresDocument: Boolean(raw.RequiresDocument ?? raw.requiresDocument ?? false),
    leaveYear: Number(raw.LeaveYear ?? raw.leaveYear ?? new Date().getFullYear()),
    allocatedDays: allocated,
    carriedDays: carried,
    usedDays: used,
    pendingDays: pending,
    adjustedDays: adjusted,
    totalEntitlement: total,
    remainingDays: remaining,
    lastAdjustmentReason: (raw.LastAdjustmentReason ?? raw.lastAdjustmentReason ?? null) as string | null,
    lastAdjustmentDate: (raw.LastAdjustmentDate ?? raw.lastAdjustmentDate ?? null) as string | null,
    isActive: Boolean(raw.IsActive ?? raw.isActive ?? true),
  };
}

// Renders the leave balance management page interface and coordinates its data and user interactions.
export default function LeaveBalanceManagementPage() {
  const currentCalendarYear = new Date().getFullYear();
  const [selectedYear, setSelectedYear] = useState<number>(currentCalendarYear);
  const [balances, setBalances] = useState<EmployeeLeaveBalance[]>([]);
  const toast = useAppToast();
  const [loading, setLoading] = useState<boolean>(true);
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [searchModalOpen, setSearchModalOpen] = useState<boolean>(false);
  const [selectedDept, setSelectedDept] = useState<string>("ALL");
  const [selectedLeaveType, setSelectedLeaveType] = useState<string>("ALL");
  const [statusFilter, setStatusFilter] = useState<string>("ALL");

  const setMessage = useCallback((msg: { text: string; type: "success" | "error" } | null) => {
    if (!msg) return;
    if (msg.type === "success") {
      toast.success(msg.text);
    } else {
      toast.error(msg.text);
    }
  }, [toast]);

  // Lookups
  const [departments, setDepartments] = useState<DepartmentLookup[]>([]);
  const [leaveTypes, setLeaveTypes] = useState<LeaveTypeLookup[]>([]);
  const [employees, setEmployees] = useState<EmployeeLookup[]>([]);

  // Modal 1: Initialize Yearly Balances
  const [isInitModalOpen, setIsInitModalOpen] = useState<boolean>(false);
  const [initYear, setInitYear] = useState<number>(currentCalendarYear);
  const [initDeptId, setInitDeptId] = useState<string>("ALL");
  const [initEmployeeId, setInitEmployeeId] = useState<string>("ALL");
  const [initProcessCarryForward, setInitProcessCarryForward] = useState<boolean>(true);
  const [initializing, setInitializing] = useState<boolean>(false);
  const [initSummary, setInitSummary] = useState<{
    leaveYear: number;
    createdCount: number;
    skippedCount: number;
    recordsFailed: number;
    totalProcessed: number;
  } | null>(null);

  // Modal 2: Adjust Balance
  const [isAdjustModalOpen, setIsAdjustModalOpen] = useState<boolean>(false);
  const [adjustTarget, setAdjustTarget] = useState<EmployeeLeaveBalance | null>(null);
  const [adjustDelta, setAdjustDelta] = useState<number>(0);
  const [adjustReason, setAdjustReason] = useState<string>("");
  const [adjusting, setAdjusting] = useState<boolean>(false);

  // Modal 3: Add / Edit Allocation
  const [isEditModalOpen, setIsEditModalOpen] = useState<boolean>(false);
  const [savingAllocation, setSavingAllocation] = useState<boolean>(false);
  const [editForm, setEditForm] = useState({
    action: "I" as "I" | "U",
    leaveBalanceId: null as number | null,
    employeeId: 0,
    leaveTypeId: 0,
    leaveYear: currentCalendarYear,
    allocatedDays: 14,
    carriedDays: 0,
    adjustedDays: 0,
    isActive: true,
  });

  // Fetch Lookups (Departments, Leave Types, Employees)
  useEffect(() => {
    let active = true;
    // Loads the data needed for load lookups.
    const loadLookups = async () => {
      try {
        const ltRes = await fetch(`${getApiBaseUrl()}/api/LeaveType/GetActiveLeaveTypeLookup`, {
          credentials: "include",
        });
        if (ltRes.ok && active) {
          const ltData = await ltRes.json();
          if (Array.isArray(ltData)) {
            setLeaveTypes(
              ltData.map((item: Record<string, unknown>) => ({
                leaveTypeID: Number(item.LeaveTypeID ?? item.leaveTypeID ?? 0),
                leaveTypeCode: String(item.LeaveTypeCode ?? item.leaveTypeCode ?? ""),
                leaveTypeName: String(item.LeaveTypeName ?? item.leaveTypeName ?? ""),
                defaultDays: Number(item.DefaultDays ?? item.defaultDays ?? 0),
                isPaid: Boolean(item.IsPaid ?? item.isPaid ?? true),
                displayName: String(item.DisplayName ?? item.displayName ?? item.LeaveTypeName ?? ""),
              }))
            );
          }
        }

        const deptRes = await fetch(`${getApiBaseUrl()}/api/Department/GetDepartmentList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({ isActive: true }),
        });
        if (deptRes.ok && active) {
          const deptData = await deptRes.json();
          if (Array.isArray(deptData)) {
            setDepartments(
              deptData.map((d: Record<string, unknown>) => ({
                departmentID: Number(d.DepartmentID ?? d.departmentID ?? 0),
                departmentCode: String(d.DepartmentCode ?? d.departmentCode ?? ""),
                departmentName: String(d.DepartmentName ?? d.departmentName ?? ""),
              }))
            );
          }
        }

        const empRes = await fetch(`${getApiBaseUrl()}/api/Employee/GetEmployeeList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({ isActive: true }),
        });
        if (empRes.ok && active) {
          const empData = await empRes.json();
          if (Array.isArray(empData)) {
            setEmployees(
              empData.map((e: Record<string, unknown>) => ({
                employeeID: Number(e.EmployeeID ?? e.employeeID ?? 0),
                employeeNumber: String(e.EmployeeNumber ?? e.employeeNumber ?? ""),
                displayName: String(e.DisplayName ?? e.displayName ?? e.FullName ?? "Employee"),
                departmentID: e.DepartmentID ? Number(e.DepartmentID) : null,
              }))
            );
          }
        }
      } catch {
        // Non-blocking lookup errors
      }
    };

    loadLookups();
    return () => {
      active = false;
    };
  }, []);

  const [loadKey, setLoadKey] = useState(0);

  // Fetch Leave Balances
  useEffect(() => {
    let active = true;
    // Loads the data needed for load balances.
    const loadBalances = async () => {
      try {
        const res = await fetch(`${getApiBaseUrl()}/api/EmployeeLeaveBalance/GetEmployeeLeaveBalanceList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            leaveYear: selectedYear,
            departmentId: selectedDept !== "ALL" ? Number(selectedDept) : null,
            leaveTypeId: selectedLeaveType !== "ALL" ? Number(selectedLeaveType) : null,
            isActive: statusFilter === "ALL" ? null : statusFilter === "ACTIVE",
            searchText: searchTerm.trim() ? searchTerm.trim() : null,
          }),
        });

        if (!res.ok) {
          throw new Error("Failed to load employee leave balances");
        }

        const data = await res.json();
        if (active) {
          if (Array.isArray(data)) {
            setBalances(data.map((item: Record<string, unknown>) => normalizeBalance(item)));
          } else {
            setBalances([]);
          }
        }
      } catch (err: unknown) {
        if (active) {
          setMessage({ text: normalizeApiError(err, "Error connecting to server"), type: "error" });
        }
      } finally {
        if (active) {
          setLoading(false);
        }
      }
    };

    loadBalances();
    return () => {
      active = false;
    };
  }, [selectedYear, selectedDept, selectedLeaveType, statusFilter, loadKey, searchTerm]);

  // Performs reload balances for this feature.
  const reloadBalances = () => {
    setLoading(true);
    setLoadKey((k) => k + 1);
  };

  // Filtered view
  const filteredBalances = useMemo(() => {
    return balances.filter((b) => {
      if (!searchTerm) return true;
      const lower = searchTerm.toLowerCase();
      return (
        b.employeeName.toLowerCase().includes(lower) ||
        b.employeeCode.toLowerCase().includes(lower) ||
        b.leaveTypeName.toLowerCase().includes(lower) ||
        b.leaveTypeCode.toLowerCase().includes(lower) ||
        (b.departmentName && b.departmentName.toLowerCase().includes(lower))
      );
    });
  }, [balances, searchTerm]);

  const deptFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Departments" },
      ...departments.map((d) => ({
        value: String(d.departmentID),
        label: d.departmentName,
        description: d.departmentCode,
        keywords: [d.departmentCode, d.departmentName],
      })),
    ];
  }, [departments]);

  const leaveTypeFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Leave Types" },
      ...leaveTypes.map((lt) => ({
        value: String(lt.leaveTypeID),
        label: lt.leaveTypeName,
        description: `${lt.leaveTypeCode} · ${lt.defaultDays} days (${lt.isPaid ? "Paid" : "Unpaid"})`,
        keywords: [lt.leaveTypeCode, lt.leaveTypeName],
      })),
    ];
  }, [leaveTypes]);

  const modalLeaveTypeOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "0", label: "Select Leave Category..." },
      ...leaveTypes.map((lt) => ({
        value: String(lt.leaveTypeID),
        label: lt.leaveTypeName,
        description: `${lt.leaveTypeCode} · ${lt.defaultDays} days default`,
        keywords: [lt.leaveTypeCode, lt.leaveTypeName],
      })),
    ];
  }, [leaveTypes]);

  const selectedAllocationEmployee: EmployeeLookupItem | null = useMemo(() => {
    if (!editForm.employeeId) return null;
    const match = employees.find((e) => e.employeeID === editForm.employeeId);
    if (match) {
      const dept = departments.find((d) => d.departmentID === match.departmentID);
      return {
        employeeID: match.employeeID,
        employeeNumber: match.employeeNumber,
        employeeName: match.displayName,
        departmentName: dept?.departmentName || "",
        designationName: "",
        email: "",
        isActive: true,
      };
    }
    return {
      employeeID: editForm.employeeId,
      employeeNumber: "",
      employeeName: "",
      departmentName: "",
      designationName: "",
      email: "",
      isActive: true,
    };
  }, [editForm.employeeId, employees, departments]);

  // Statistics
  const stats = useMemo(() => {
    const totalRecords = filteredBalances.length;
    const uniqueEmployees = new Set(filteredBalances.map((b) => b.employeeID)).size;
    const totalAllocated = filteredBalances.reduce((acc, b) => acc + b.allocatedDays, 0);
    const totalCarried = filteredBalances.reduce((acc, b) => acc + b.carriedDays, 0);
    const totalUsed = filteredBalances.reduce((acc, b) => acc + b.usedDays, 0);
    const totalPending = filteredBalances.reduce((acc, b) => acc + b.pendingDays, 0);
    const totalRemaining = filteredBalances.reduce((acc, b) => acc + b.remainingDays, 0);

    return {
      totalRecords,
      uniqueEmployees,
      totalAllocated,
      totalCarried,
      totalUsed,
      totalPending,
      totalRemaining,
    };
  }, [filteredBalances]);

  // Open Initialize Modal
  const handleOpenInitModal = () => {
    setInitYear(selectedYear);
    setInitDeptId("ALL");
    setInitEmployeeId("ALL");
    setInitProcessCarryForward(true);
    setIsInitModalOpen(true);
  };

  // Execute Batch Initialization
  const handleInitializeYear = async (e: React.FormEvent) => {
    e.preventDefault();
    setInitializing(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/EmployeeLeaveBalance/InitializeEmployeeLeaveBalances`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          leaveYear: Number(initYear),
          departmentId: initDeptId !== "ALL" ? Number(initDeptId) : null,
          employeeId: initEmployeeId !== "ALL" ? Number(initEmployeeId) : null,
          processCarryForward: initProcessCarryForward,
        }),
      });

      const result = await res.json();
      if (!res.ok) {
        throw new Error(result.message || "Initialization failed");
      }

      const created = Number(result.createdCount ?? result.recordsCreated ?? 0);
      const skipped = Number(result.skippedCount ?? result.recordsSkipped ?? 0);
      const failed = Number(result.recordsFailed ?? 0);
      const total = Number(result.totalProcessed ?? created + skipped);

      setInitSummary({
        leaveYear: result.leaveYear || initYear,
        createdCount: created,
        skippedCount: skipped,
        recordsFailed: failed,
        totalProcessed: total,
      });

      setMessage({
        text: `Initialized ${result.leaveYear}: Created ${created} new balance allocations (${skipped} already existed, ${failed} failed).`,
        type: "success",
      });
      setIsInitModalOpen(false);
      if (selectedYear !== initYear) {
        setSelectedYear(initYear);
      } else {
        reloadBalances();
      }
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error initializing balances"), type: "error" });
    } finally {
      setInitializing(false);
    }
  };

  // Open Manual Adjustment Modal
  const handleOpenAdjustModal = (balance: EmployeeLeaveBalance) => {
    setAdjustTarget(balance);
    setAdjustDelta(0);
    setAdjustReason("");
    setIsAdjustModalOpen(true);
  };

  // Execute Balance Adjustment
  const handleAdjustSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!adjustTarget) return;

    const balanceId = Number(adjustTarget.leaveBalanceID);
    if (!balanceId || balanceId <= 0) {
      setMessage({
        text: "Cannot adjust balance: The Leave Balance ID for this record is invalid or missing.",
        type: "error",
      });
      return;
    }

    if (adjustDelta === 0) {
      setMessage({ text: "Adjustment days must be a non-zero value.", type: "error" });
      return;
    }
    if (!adjustReason.trim()) {
      setMessage({ text: "A detailed reason for the adjustment is required.", type: "error" });
      return;
    }

    const projectedRemaining = adjustTarget.remainingDays + adjustDelta;
    if (projectedRemaining < 0) {
      setMessage({
        text: `Cannot reduce balance below 0. Current remaining is ${adjustTarget.remainingDays} days.`,
        type: "error",
      });
      return;
    }

    setAdjusting(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/EmployeeLeaveBalance/AdjustEmployeeLeaveBalance`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          leaveBalanceId: balanceId,
          adjustmentDays: Number(adjustDelta),
          adjustmentReason: adjustReason.trim(),
        }),
      });

      const result = await res.json();
      if (!res.ok) {
        throw new Error(result.message || "Failed to adjust leave balance");
      }

      setMessage({
        text: `Adjusted ${adjustTarget.employeeName} (${adjustTarget.leaveTypeCode}) by ${
          adjustDelta > 0 ? "+" : ""
        }${adjustDelta} days. New remaining balance: ${result.remainingDays} days.`,
        type: "success",
      });
      setIsAdjustModalOpen(false);
      reloadBalances();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error adjusting balance"), type: "error" });
    } finally {
      setAdjusting(false);
    }
  };

  // Open Allocate / Edit Modal
  const handleOpenAllocateModal = (existing?: EmployeeLeaveBalance) => {
    if (existing) {
      setEditForm({
        action: "U",
        leaveBalanceId: existing.leaveBalanceID,
        employeeId: existing.employeeID,
        leaveTypeId: existing.leaveTypeID,
        leaveYear: existing.leaveYear,
        allocatedDays: existing.allocatedDays,
        carriedDays: existing.carriedDays,
        adjustedDays: existing.adjustedDays,
        isActive: existing.isActive,
      });
    } else {
      setEditForm({
        action: "I",
        leaveBalanceId: null,
        employeeId: employees.length > 0 ? employees[0].employeeID : 0,
        leaveTypeId: leaveTypes.length > 0 ? leaveTypes[0].leaveTypeID : 0,
        leaveYear: selectedYear,
        allocatedDays: leaveTypes.length > 0 ? leaveTypes[0].defaultDays : 14,
        carriedDays: 0,
        adjustedDays: 0,
        isActive: true,
      });
    }
    setIsEditModalOpen(true);
  };

  // Submit Allocate / Edit
  const handleSaveAllocation = async (e: React.FormEvent) => {
    e.preventDefault();
    if (editForm.employeeId <= 0) {
      setMessage({ text: "Please select an employee.", type: "error" });
      return;
    }
    if (editForm.leaveTypeId <= 0) {
      setMessage({ text: "Please select a leave type.", type: "error" });
      return;
    }
    if (editForm.action === "U" && (!editForm.leaveBalanceId || editForm.leaveBalanceId <= 0)) {
      setMessage({ text: "A valid positive Leave Balance ID is required for update.", type: "error" });
      return;
    }

    setSavingAllocation(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/EmployeeLeaveBalance/InsertOrUpdateEmployeeLeaveBalance`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          action: editForm.action,
          leaveBalanceId: editForm.leaveBalanceId,
          employeeId: Number(editForm.employeeId),
          leaveTypeId: Number(editForm.leaveTypeId),
          leaveYear: Number(editForm.leaveYear),
          allocatedDays: Number(editForm.allocatedDays),
          carriedDays: Number(editForm.carriedDays),
          adjustedDays: Number(editForm.adjustedDays),
          isActive: Boolean(editForm.isActive),
        }),
      });

      const result = await res.json();
      if (!res.ok) {
        throw new Error(result.message || "Failed to save balance allocation");
      }

      setMessage({
        text: result.message || "Leave balance allocation saved successfully.",
        type: "success",
      });
      setIsEditModalOpen(false);
      reloadBalances();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error saving allocation"), type: "error" });
    } finally {
      setSavingAllocation(false);
    }
  };

  const columns: ColumnDef<EmployeeLeaveBalance>[] = [
    {
      key: "employee",
      header: "Employee",
      render: (b) => (
        <div className="flex items-center gap-2">
          <div className="w-6 h-6 rounded-full bg-indigo-100 text-indigo-700 font-bold text-[9.5px] flex items-center justify-center uppercase shrink-0">
            {b.employeeName.slice(0, 2)}
          </div>
          <div>
            <div className="font-semibold text-slate-900 leading-tight">
              {b.employeeName}
            </div>
            <div className="text-[10px] text-slate-400 font-mono">
              {b.employeeCode}
            </div>
          </div>
        </div>
      ),
    },
    {
      key: "department",
      header: "Department",
      render: (b) => (
        <span className="text-xs font-medium text-slate-700">
          {b.departmentName || "—"}
        </span>
      ),
    },
    {
      key: "leaveCategory",
      header: "Leave Category",
      render: (b) => (
        <div className="flex items-center gap-1.5">
          <span className="font-medium text-slate-800 text-xs">
            {b.leaveTypeName}
          </span>
          <span className="text-[10px] font-mono uppercase px-1.5 py-0.2 bg-slate-100 text-slate-600 rounded">
            {b.leaveTypeCode}
          </span>
        </div>
      ),
    },
    {
      key: "allocated",
      header: "Allocated",
      align: "center",
      render: (b) => (
        <span className="font-medium text-slate-800 text-xs">
          {formatQuantity(b.allocatedDays)}
        </span>
      ),
    },
    {
      key: "carried",
      header: "Carried",
      align: "center",
      render: (b) =>
        b.carriedDays > 0 ? (
          <span className="font-semibold text-purple-700 bg-purple-50 px-1 py-0.2 rounded border border-purple-200 text-[10.5px]">
            +{formatQuantity(b.carriedDays)}
          </span>
        ) : (
          <span className="text-slate-300 text-xs">0</span>
        ),
    },
    {
      key: "adjusted",
      header: "Adjusted",
      align: "center",
      render: (b) =>
        b.adjustedDays !== 0 ? (
          <span
            className={`font-semibold px-1 py-0.2 rounded border text-[10.5px] ${
              b.adjustedDays > 0
                ? "text-emerald-700 bg-emerald-50 border-emerald-200"
                : "text-rose-700 bg-rose-50 border-rose-200"
            }`}
            title={b.lastAdjustmentReason || "Manual adjustment"}
          >
            {b.adjustedDays > 0 ? `+${formatQuantity(b.adjustedDays)}` : formatQuantity(b.adjustedDays)}
          </span>
        ) : (
          <span className="text-slate-300 text-xs">0</span>
        ),
    },
    {
      key: "entitlement",
      header: "Entitlement",
      align: "center",
      render: (b) => (
        <span className="font-bold text-slate-900 text-xs">
          {formatQuantity(b.totalEntitlement)}
        </span>
      ),
    },
    {
      key: "usedPending",
      header: "Used / Pend.",
      align: "center",
      render: (b) => (
        <div className="text-xs">
          <span className="text-slate-700">{formatQuantity(b.usedDays)}</span>
          {b.pendingDays > 0 && (
            <span className="text-[10px] text-amber-600 ml-1 font-medium">
              (+{formatQuantity(b.pendingDays)})
            </span>
          )}
        </div>
      ),
    },
    {
      key: "remaining",
      header: "Remaining",
      align: "center",
      render: (b) => (
        <span
          className={`inline-flex items-center px-1.5 py-0.2 rounded-full text-[11px] font-bold border ${
            b.remainingDays > 5
              ? "bg-emerald-50 text-emerald-800 border-emerald-200"
              : b.remainingDays > 0
              ? "bg-amber-50 text-amber-800 border-amber-200"
              : "bg-rose-50 text-rose-800 border-rose-200"
          }`}
        >
          {formatDays(b.remainingDays, "short")}
        </span>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (b) => (
        <div className="flex items-center justify-end gap-1">
          <button
            type="button"
            onClick={() => handleOpenAdjustModal(b)}
            className="inline-flex items-center gap-1 px-2 py-0.5 text-[11px] font-medium text-indigo-700 bg-indigo-50 hover:bg-indigo-100 rounded border border-indigo-200 transition"
            title="Apply delta adjustment with audit reason"
          >
            <SlidersHorizontal className="w-2.5 h-2.5" />
            Adjust
          </button>
          <button
            type="button"
            onClick={() => handleOpenAllocateModal(b)}
            className="p-1 text-slate-400 hover:text-slate-600 hover:bg-slate-100 rounded transition"
            title="Edit Allocation"
          >
            <ArrowUpDown className="w-3.5 h-3.5" />
          </button>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.LEAVE_BALANCES}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          icon={<Clock className="w-4 h-4 text-indigo-400" />}
          breadcrumbs={["Human Resources", "Leave Balances"]}
          pageTitle="Employee Leave Balances"
          description="Monitor entitlements, carried-forward days, manual adjustments, and available quotas"
          onRefresh={reloadBalances}
          isRefreshing={loading}
          actions={
            <div className="flex items-center gap-1.5">
              <button
                type="button"
                onClick={handleOpenInitModal}
                className="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-indigo-200 bg-slate-800 border border-slate-700 rounded-md hover:bg-slate-700 shadow-xs transition"
              >
                <Zap className="w-3 h-3 text-indigo-400" />
                Initialize {selectedYear}
              </button>
              <button
                type="button"
                onClick={() => handleOpenAllocateModal()}
                className="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-white bg-indigo-600 rounded-md hover:bg-indigo-700 shadow-xs transition"
              >
                <Plus className="w-3 h-3" />
                Allocate Balance
              </button>
            </div>
          }
        />

        {/* Summary Metric Cards */}
        <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-1.5 sm:gap-2">
          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Staff Enrolled
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-slate-900">{stats.uniqueEmployees}</p>
            <p className="text-[10px] text-slate-400">{stats.totalRecords} entries</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Allocated Days
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-indigo-600">{formatQuantity(stats.totalAllocated)}</p>
            <p className="text-[10px] text-slate-400">Entitlement quota</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Carried Over
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-purple-600">{formatQuantity(stats.totalCarried)}</p>
            <p className="text-[10px] text-slate-400">From {selectedYear - 1}</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Used / Pending
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-amber-600">
              {formatQuantity(stats.totalUsed + stats.totalPending)}
            </p>
            <p className="text-[10px] text-slate-400">
              {formatQuantity(stats.totalUsed)} used, {formatQuantity(stats.totalPending)} pend
            </p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5 col-span-2 sm:col-span-1">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Available Remaining
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-emerald-600">{formatQuantity(stats.totalRemaining)}</p>
            <p className="text-[10px] text-slate-400">Net usable balance</p>
          </AppCard>
        </div>

        {/* Initialization Result Banner */}
        {initSummary && (
          <div className="bg-indigo-50 border border-indigo-200 rounded-lg p-2.5 shadow-xs flex flex-col sm:flex-row items-start sm:items-center justify-between gap-2 animate-in fade-in">
            <div className="flex items-center gap-2">
              <div className="w-7 h-7 rounded-md bg-indigo-600 text-white flex items-center justify-center shrink-0 font-bold">
                <Check className="w-3.5 h-3.5" />
              </div>
              <div>
                <h3 className="text-xs font-bold text-indigo-950">
                  Year {initSummary.leaveYear} Leave Initialization Summary
                </h3>
                <div className="flex flex-wrap items-center gap-2 mt-0.5 text-[11px] text-indigo-800">
                  <span>
                    Created: <strong>{initSummary.createdCount}</strong>
                  </span>
                  <span>•</span>
                  <span>
                    Skipped: <strong>{initSummary.skippedCount}</strong>
                  </span>
                  <span>•</span>
                  <span>
                    Failed: <strong>{initSummary.recordsFailed}</strong>
                  </span>
                  <span>•</span>
                  <span>
                    Total: <strong>{initSummary.totalProcessed}</strong>
                  </span>
                </div>
              </div>
            </div>
            <button
              type="button"
              onClick={() => setInitSummary(null)}
              className="px-2 py-0.5 bg-white hover:bg-indigo-100 text-indigo-700 text-xs font-semibold rounded border border-indigo-200 transition shrink-0"
            >
              Dismiss
            </button>
          </div>
        )}

        {/* Toolbar & Filters */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          onSearchSubmit={() => setSearchModalOpen(true)}
          searchPlaceholder="Search employee, ID, leave type..."
          count={filteredBalances.length}
          countLabel="balances"
          filters={
            <>
              <PrimaryButton
                type="button"
                size="sm"
                onClick={() => setSearchModalOpen(true)}
              >
                <Search className="w-3.5 h-3.5 mr-1" />
                <span>Search</span>
              </PrimaryButton>
              {/* Year Selector */}
              <div className="flex items-center gap-1">
                <span className="text-[11px] font-medium text-slate-500 uppercase tracking-wider">
                  Year:
                </span>
                <select
                  value={selectedYear}
                  onChange={(e) => setSelectedYear(Number(e.target.value))}
                  className="px-2 py-1 border border-slate-200 rounded-md text-xs font-semibold bg-indigo-50/50 text-indigo-900 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                >
                  {[currentCalendarYear + 1, currentCalendarYear, currentCalendarYear - 1, currentCalendarYear - 2].map(
                    (yr) => (
                      <option key={`year-${yr}`} value={yr}>
                        {yr}
                      </option>
                    )
                  )}
                </select>
              </div>

              {/* Department Filter */}
              <div className="w-[170px]">
                <SmartSelect
                  mode="auto"
                  options={deptFilterOptions}
                  value={selectedDept}
                  onValueChange={(val) => setSelectedDept(val || "ALL")}
                  placeholder="All Departments"
                  searchPlaceholder="Search departments..."
                  clearable={false}
                  ariaLabel="Filter by Department"
                />
              </div>

              {/* Leave Type Filter */}
              <div className="w-[170px]">
                <SmartSelect
                  mode="auto"
                  options={leaveTypeFilterOptions}
                  value={selectedLeaveType}
                  onValueChange={(val) => setSelectedLeaveType(val || "ALL")}
                  placeholder="All Leave Types"
                  searchPlaceholder="Search leave types..."
                  clearable={false}
                  ariaLabel="Filter by Leave Type"
                />
              </div>

              {/* Status Filter */}
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="px-2 py-1 border border-slate-200 rounded-md text-xs bg-white text-slate-700 focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="ALL">All Status</option>
                <option value="ACTIVE">Active</option>
                <option value="INACTIVE">Inactive</option>
              </select>
            </>
          }
          actions={
            (searchTerm || selectedDept !== "ALL" || selectedLeaveType !== "ALL" || statusFilter !== "ALL") && (
              <button
                type="button"
                onClick={() => {
                  setSearchTerm("");
                  setSelectedDept("ALL");
                  setSelectedLeaveType("ALL");
                  setStatusFilter("ALL");
                }}
                className="text-xs text-indigo-600 hover:text-indigo-800 font-medium px-2 py-1"
              >
                Clear Filters
              </button>
            )
          }
        />

        {/* Balances Data Table */}
        <AppCard className="overflow-hidden">
          {/* Displays the current records with the configured columns, loading state, and row actions. */}
          <DataTable<EmployeeLeaveBalance>
            data={filteredBalances}
            columns={columns}
            rowKey={(b, idx) => `leave-bal-${b.leaveBalanceID ?? idx}-${b.employeeID ?? idx}-${b.leaveTypeID ?? idx}-${idx}`}
            isLoading={loading}
            emptyDescription={
              searchTerm || selectedDept !== "ALL" || selectedLeaveType !== "ALL" || statusFilter !== "ALL"
                ? "No leave balances match your filter criteria."
                : `No leave balances found for ${selectedYear}. Click 'Initialize ${selectedYear}' to enroll active employees.`
            }
          />
        </AppCard>

        {/* Modal 1: Initialize Yearly Balances */}
        <FormDialog
          open={isInitModalOpen}
          onOpenChange={setIsInitModalOpen}
          title="Initialize Yearly Leave Balances"
          description="Batch enroll active employees with standard allowances."
          onSubmit={handleInitializeYear}
          isSubmitting={initializing}
          submitLabel="Confirm Initialization"
          maxWidth="max-w-lg"
        >
          <div className="space-y-3">
            <div className="p-2.5 bg-indigo-50/70 rounded-lg border border-indigo-100 text-[11px] text-indigo-900 space-y-1">
              <div className="font-semibold flex items-center gap-1">
                <Info className="w-3.5 h-3.5 text-indigo-600" /> Automated Process Details
              </div>
              <p>
                • Creates standard quota balances for each active employee across active leave categories.
              </p>
              <p>
                • Automatically computes eligible carry-forward days from {initYear - 1} balances according to policy limits.
              </p>
              <p>• Existing balances for {initYear} will not be overwritten.</p>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              <FormField label="Target Calendar Year" required>
                <NumberInput
                  required
                  min={2020}
                  max={2050}
                  value={initYear}
                  onChange={(e) => setInitYear(parseInt(e.target.value) || currentCalendarYear)}
                />
              </FormField>

              <FormField label="Target Department">
                <select
                  value={initDeptId}
                  onChange={(e) => {
                    setInitDeptId(e.target.value);
                    setInitEmployeeId("ALL");
                  }}
                  className="w-full px-2.5 py-1.5 border border-slate-300 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-indigo-500"
                >
                  <option value="ALL">All Departments (Entire Company)</option>
                  {departments.map((d, i) => (
                    <option
                      key={d.departmentID != null ? `init-dept-${d.departmentID}` : `init-dept-index-${i}`}
                      value={d.departmentID}
                    >
                      {d.departmentName}
                    </option>
                  ))}
                </select>
              </FormField>
            </div>

            <FormField label="Target Employee (Optional)">
              <select
                value={initEmployeeId}
                onChange={(e) => setInitEmployeeId(e.target.value)}
                className="w-full px-2.5 py-1.5 border border-slate-300 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-indigo-500"
              >
                <option value="ALL">All Active Employees in Scope</option>
                {employees
                  .filter((emp) => initDeptId === "ALL" || String(emp.departmentID) === initDeptId)
                  .map((emp, i) => (
                    <option
                      key={emp.employeeID != null ? `init-emp-${emp.employeeID}` : `init-emp-index-${i}`}
                      value={emp.employeeID}
                    >
                      {emp.employeeNumber} — {emp.displayName}
                    </option>
                  ))}
              </select>
            </FormField>

            <div className="p-2.5 bg-slate-50 rounded-lg border border-slate-200">
              <label className="flex items-start gap-2 cursor-pointer">
                <input
                  type="checkbox"
                  checked={initProcessCarryForward}
                  onChange={(e) => setInitProcessCarryForward(e.target.checked)}
                  className="mt-0.5 h-3.5 w-3.5 rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                />
                <div className="text-xs">
                  <span className="font-semibold text-slate-800 block text-xs">
                    Calculate Carry-Forward Days
                  </span>
                  <span className="text-slate-500 text-[11px]">
                    Transfer eligible positive unused balances from {initYear - 1} into {initYear} carried days.
                  </span>
                </div>
              </label>
            </div>

            <div className="p-2.5 bg-amber-50 rounded-lg border border-amber-200 text-xs text-amber-900 flex items-start gap-1.5">
              <AlertCircle className="w-3.5 h-3.5 text-amber-600 shrink-0 mt-0.5" />
              <div>
                <span className="font-semibold block text-amber-950 text-xs">Safe Batch Creation</span>
                Existing balances for {initYear} will be preserved and skipped. No duplicate records will be created.
              </div>
            </div>
          </div>
        </FormDialog>

        {/* Modal 2: Adjust Balance */}
        {adjustTarget && (
          /* Presents the form used to create or update a record. */
          <FormDialog
            open={isAdjustModalOpen}
            onOpenChange={setIsAdjustModalOpen}
            title="Manual Balance Adjustment"
            description={`${adjustTarget.employeeName} — ${adjustTarget.leaveTypeName} (${adjustTarget.leaveYear})`}
            onSubmit={handleAdjustSubmit}
            isSubmitting={adjusting}
            submitLabel="Apply Adjustment"
            maxWidth="max-w-md"
          >
            <div className="space-y-3">
              {/* Current Breakdown Banner */}
              <div className="grid grid-cols-3 gap-2 p-2 bg-slate-50 rounded-lg border border-slate-200 text-center">
                <div>
                  <span className="text-[10px] text-slate-400 uppercase font-semibold">Entitled</span>
                  <p className="font-bold text-slate-800 text-xs">
                    {formatQuantity(adjustTarget.totalEntitlement)}
                  </p>
                </div>
                <div>
                  <span className="text-[10px] text-slate-400 uppercase font-semibold">Used/Pnd</span>
                  <p className="font-bold text-slate-800 text-xs">
                    {formatQuantity(adjustTarget.usedDays + adjustTarget.pendingDays)}
                  </p>
                </div>
                <div>
                  <span className="text-[10px] text-slate-400 uppercase font-semibold">Remaining</span>
                  <p className="font-bold text-emerald-600 text-xs">
                    {formatQuantity(adjustTarget.remainingDays)}
                  </p>
                </div>
              </div>

              {/* Delta Adjustment */}
              <FormField
                label="Adjustment Days (+ or -)"
                required
                description="Positive adds days, negative deducts days."
              >
                <NumberInput
                  step="0.5"
                  required
                  placeholder="e.g. +2.0 or -1.5"
                  value={adjustDelta || ""}
                  onChange={(e) => setAdjustDelta(parseFloat(e.target.value) || 0)}
                />
                <div className="text-[11px] mt-1 text-slate-500">
                  Projected Remaining:{" "}
                  <strong
                    className={
                      adjustTarget.remainingDays + adjustDelta >= 0
                        ? "text-emerald-700"
                        : "text-rose-600"
                    }
                  >
                    {formatDays(adjustTarget.remainingDays + adjustDelta, "long")}
                  </strong>
                </div>
              </FormField>

              {/* Mandatory Audit Reason */}
              <FormField label="Reason for Adjustment" required>
                <TextArea
                  rows={2}
                  required
                  maxLength={500}
                  placeholder="Provide mandatory explanation for HR audit trail..."
                  value={adjustReason}
                  onChange={(e) => setAdjustReason(e.target.value)}
                />
              </FormField>
            </div>
          </FormDialog>
        )}

        {/* Modal 3: Allocate / Edit Balance */}
        <FormDialog
          open={isEditModalOpen}
          onOpenChange={setIsEditModalOpen}
          title={editForm.action === "I" ? "Allocate Leave Balance" : "Edit Allocation"}
          description={
            editForm.action === "I"
              ? "Assign standard or custom leave quota to an employee."
              : "Modify existing allocation properties."
          }
          onSubmit={handleSaveAllocation}
          isSubmitting={savingAllocation}
          submitLabel={editForm.action === "I" ? "Save Allocation" : "Update Allocation"}
          maxWidth="max-w-lg"
        >
          <div className="space-y-3">
            {/* Employee Selector */}
            <FormField label="Employee" required>
              <EmployeeLookupField
                selectedEmployee={selectedAllocationEmployee}
                onSelect={(emp: EmployeeLookupItem) =>
                  setEditForm({ ...editForm, employeeId: emp.employeeID })
                }
                onClear={() => setEditForm({ ...editForm, employeeId: 0 })}
                disabled={editForm.action === "U"}
                placeholder="Search and select employee..."
              />
            </FormField>

            {/* Leave Type and Year */}
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              <FormField label="Leave Category" required>
                <SmartSelect
                  mode="auto"
                  options={modalLeaveTypeOptions}
                  value={editForm.leaveTypeId ? String(editForm.leaveTypeId) : "0"}
                  onValueChange={(val) => {
                    const typeId = val ? Number(val) : 0;
                    const match = leaveTypes.find((lt) => lt.leaveTypeID === typeId);
                    setEditForm({
                      ...editForm,
                      leaveTypeId: typeId,
                      allocatedDays: match ? match.defaultDays : editForm.allocatedDays,
                    });
                  }}
                  placeholder="Select Leave Category..."
                  searchPlaceholder="Search leave category..."
                  disabled={editForm.action === "U"}
                  clearable={false}
                  ariaLabel="Leave Category"
                />
              </FormField>

              <FormField label="Leave Year" required>
                <NumberInput
                  required
                  min={2020}
                  max={2050}
                  disabled={editForm.action === "U"}
                  value={editForm.leaveYear}
                  onChange={(e) =>
                    setEditForm({ ...editForm, leaveYear: parseInt(e.target.value) || selectedYear })
                  }
                />
              </FormField>
            </div>

            {/* Days: Allocated and Carried */}
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              <FormField label="Allocated Days" required>
                <NumberInput
                  step="0.5"
                  min="0"
                  max="365"
                  required
                  value={editForm.allocatedDays}
                  onChange={(e) =>
                    setEditForm({ ...editForm, allocatedDays: parseFloat(e.target.value) || 0 })
                  }
                />
              </FormField>

              <FormField label="Carried Forward Days">
                <NumberInput
                  step="0.5"
                  min="0"
                  max="365"
                  value={editForm.carriedDays}
                  onChange={(e) =>
                    setEditForm({ ...editForm, carriedDays: parseFloat(e.target.value) || 0 })
                  }
                />
              </FormField>
            </div>
          </div>
        </FormDialog>
        {/* Provides an expanded search interface for locating records. */}
        <RecordSearchDialog<EmployeeLeaveBalance>
          open={searchModalOpen}
          onOpenChange={setSearchModalOpen}
          title="Employee Leave Balance Search"
          subtitle="Search and select an employee leave balance record"
          placeholder="Search by employee ID, name, email, department, or leave type..."
          readyDescription="Enter an employee ID, name, email, or leave type to start searching."
          itemLabel="balances"
          initialQuery={searchTerm.trim()}
          onSearch={async (q) =>
            rankSearchMatches(
              balances,
              q,
              (b) => [
                b.employeeCode,
                b.employeeName,
                b.employeeEmail,
                b.departmentName,
                b.leaveTypeName,
                b.leaveTypeCode,
              ],
              10
            )
          }
          getKey={(b, idx) => `bal-search-${b.leaveBalanceID}-${idx}`}
          getTitle={(b) => b.employeeName}
          getCode={(b) => `${b.employeeCode} · ${b.leaveTypeName}`}
          getSubtitle={(b) =>
            `${b.departmentName || "No dept"} • Remaining: ${formatDays(b.remainingDays)} / ${formatQuantity(b.totalEntitlement)}`
          }
          getStatus={(b) => ({
            status: b.isActive ? "success" : "neutral",
            label: b.isActive ? "Active" : "Inactive",
          })}
          onSelect={(b) => {
            setSearchTerm(b.employeeCode || b.employeeName);
          }}
          secondaryActionLabel="Adjust"
          onSecondaryAction={(b) => {
            setSearchTerm(b.employeeCode || b.employeeName);
            handleOpenAdjustModal(b);
          }}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

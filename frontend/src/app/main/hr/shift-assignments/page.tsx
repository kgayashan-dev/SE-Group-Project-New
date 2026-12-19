"use client";
// Renders the shift assignments page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback, useRef } from "react";
import Link from "next/link";
import {
  CalendarClock,
  Plus,
  Search,
  Edit2,
  AlertCircle,
  X,
  RefreshCw,
  Power,
  Users,
  Sun,
  Moon,
  Clock,
  Calendar,
  Layers,
  ArrowRight,
  UserCheck,
  CalendarOff,
  Building2,
  Filter,
  AlertTriangle,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import StatusBadge from "@/components/feedback/StatusBadge";
import { normalizeApiError } from "@/utils/error";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { useAppToast } from "@/Contexts/ToastContext";
import {
  ShiftLookupStatus,
  NormalizedWorkShiftOption,
  PayrollPeriodSummaryOption,
  classifyShiftLookupResponse,
  formatWorkShiftSelectOption,
  checkAssignmentAgainstPayrollPeriod,
} from "@/utils/workShiftLookup";

export interface ShiftAssignment {
  assignmentID: number;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  departmentID: number | null;
  departmentName: string;
  shiftID: number;
  shiftCode: string;
  shiftName: string;
  shiftDescription: string | null;
  startTime: string;
  endTime: string;
  startTimeFormatted: string;
  endTimeFormatted: string;
  isOvernightShift: boolean;
  breakDurationMinutes: number;
  lateGraceMinutes: number;
  earlyDepartureGraceMinutes: number;
  isMonday: boolean;
  isTuesday: boolean;
  isWednesday: boolean;
  isThursday: boolean;
  isFriday: boolean;
  isSaturday: boolean;
  isSunday: boolean;
  effectiveFrom: string;
  effectiveTo: string | null;
  assignmentType: string;
  remarks: string | null;
  isActive: boolean;
  displayStatus: "CURRENT" | "FUTURE" | "ENDED" | "INACTIVE";
  createdDate: string;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
  endedDate: string | null;
  endedBy: string | null;
}

export interface ActiveEmployee {
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  departmentID: number | null;
  departmentName: string;
  currentShiftID: number | null;
  currentShiftCode: string | null;
  currentShiftName: string | null;
  currentStartTime: string | null;
  currentEndTime: string | null;
}

export type ActiveShiftLookup = NormalizedWorkShiftOption;

interface SingleFormState {
  assignmentID?: number;
  employeeID: number | "";
  shiftID: number | "";
  effectiveFrom: string;
  effectiveTo: string;
  isOngoing: boolean;
  assignmentType: string;
  remarks: string;
  isActive: boolean;
  autoEndPrevious: boolean;
}

const INITIAL_SINGLE_FORM: SingleFormState = {
  employeeID: "",
  shiftID: "",
  effectiveFrom: new Date().toISOString().slice(0, 10),
  effectiveTo: "",
  isOngoing: true,
  assignmentType: "REGULAR",
  remarks: "",
  isActive: true,
  autoEndPrevious: false,
};

// Converts data through normalize assignment into the expected format.
function normalizeAssignment(raw: Record<string, unknown>): ShiftAssignment {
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

  // Returns the result produced by get bool.
  const getBool = (keys: string[], def = false): boolean => {
    const val = getProp(keys);
    if (val === undefined || val === null) return def;
    if (typeof val === "boolean") return val;
    if (typeof val === "number") return val === 1;
    return String(val).toLowerCase() === "true" || String(val) === "1";
  };

  // Returns the result produced by get num.
  const getNum = (keys: string[], def = 0): number => {
    const val = getProp(keys);
    if (val === undefined || val === null || val === "") return def;
    const parsed = Number(val);
    return isNaN(parsed) ? def : parsed;
  };

  // Returns the result produced by get str.
  const getStr = (keys: string[], def = ""): string => {
    const val = getProp(keys);
    if (val === undefined || val === null) return def;
    return String(val);
  };

  const rawFrom = getStr(["effectiveFrom", "EffectiveFrom"]);
  const rawTo = getProp(["effectiveTo", "EffectiveTo"]) as string | null;

  return {
    assignmentID: getNum(["assignmentID", "assignmentId", "AssignmentID", "AssignmentId", "ShiftAssignmentID", "shiftAssignmentId"]),
    employeeID: getNum(["employeeID", "employeeId", "EmployeeID", "EmployeeId"]),
    employeeNumber: getStr(["employeeNumber", "EmployeeNumber"]),
    employeeName: getStr(["employeeName", "EmployeeName"]),
    departmentID: getProp(["departmentID", "DepartmentID"]) != null ? getNum(["departmentID", "DepartmentID"]) : null,
    departmentName: getStr(["departmentName", "DepartmentName"], "Unassigned"),
    shiftID: getNum(["shiftID", "shiftId", "ShiftID", "ShiftId"]),
    shiftCode: getStr(["shiftCode", "ShiftCode"]),
    shiftName: getStr(["shiftName", "ShiftName"]),
    shiftDescription: (getProp(["shiftDescription", "ShiftDescription", "description", "Description"]) as string | null) || null,
    startTime: getStr(["startTime", "StartTime"]),
    endTime: getStr(["endTime", "EndTime"]),
    startTimeFormatted: getStr(["startTimeFormatted", "StartTimeFormatted"]) || "00:00",
    endTimeFormatted: getStr(["endTimeFormatted", "EndTimeFormatted"]) || "00:00",
    isOvernightShift: getBool(["isOvernightShift", "IsOvernightShift"]),
    breakDurationMinutes: getNum(["breakDurationMinutes", "BreakDurationMinutes"]),
    lateGraceMinutes: getNum(["lateGraceMinutes", "LateGraceMinutes"]),
    earlyDepartureGraceMinutes: getNum(["earlyDepartureGraceMinutes", "EarlyDepartureGraceMinutes"]),
    isMonday: getBool(["isMonday", "IsMonday"], true),
    isTuesday: getBool(["isTuesday", "IsTuesday"], true),
    isWednesday: getBool(["isWednesday", "IsWednesday"], true),
    isThursday: getBool(["isThursday", "IsThursday"], true),
    isFriday: getBool(["isFriday", "IsFriday"], true),
    isSaturday: getBool(["isSaturday", "IsSaturday"], false),
    isSunday: getBool(["isSunday", "IsSunday"], false),
    effectiveFrom: rawFrom ? rawFrom.slice(0, 10) : "",
    effectiveTo: rawTo ? rawTo.slice(0, 10) : null,
    assignmentType: getStr(["assignmentType", "AssignmentType"], "REGULAR"),
    remarks: (getProp(["remarks", "Remarks"]) as string | null) || null,
    isActive: getBool(["isActive", "IsActive"], true),
    displayStatus: (getStr(["displayStatus", "DisplayStatus"], "CURRENT").toUpperCase() as "CURRENT" | "FUTURE" | "ENDED" | "INACTIVE"),
    createdDate: getStr(["createdDate", "CreatedDate"]),
    createdBy: (getProp(["createdBy", "CreatedBy"]) as string | null) || null,
    updatedDate: (getProp(["updatedDate", "UpdatedDate"]) as string | null) || null,
    updatedBy: (getProp(["updatedBy", "UpdatedBy"]) as string | null) || null,
    endedDate: (getProp(["endedDate", "EndedDate"]) as string | null) || null,
    endedBy: (getProp(["endedBy", "EndedBy"]) as string | null) || null,
  };
}

// Renders the employee shift assignments page interface and coordinates its data and user interactions.
export default function EmployeeShiftAssignmentsPage() {
  const [assignments, setAssignments] = useState<ShiftAssignment[]>([]);
  const [loading, setLoading] = useState(true);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const toast = useAppToast();
  const toastRef = useRef(toast);
  useEffect(() => {
    toastRef.current = toast;
  }, [toast]);
  const shiftsReqIdRef = useRef(0);
  const [refreshTrigger, setRefreshTrigger] = useState(0);

  // Filters
  const [searchQuery, setSearchQuery] = useState("");
  const [selectedStatus, setSelectedStatus] = useState<"ALL" | "CURRENT" | "FUTURE" | "ENDED" | "INACTIVE">("ALL");
  const [selectedDepartment, setSelectedDepartment] = useState<string>("ALL");
  const [selectedShiftFilter, setSelectedShiftFilter] = useState<string>("ALL");
  const [filterEffectiveDate, setFilterEffectiveDate] = useState<string>("");

  // Lookups
  const [employeesLookup, setEmployeesLookup] = useState<ActiveEmployee[]>([]);
  const [shiftsLookup, setShiftsLookup] = useState<ActiveShiftLookup[]>([]);
  const [shiftsStatus, setShiftsStatus] = useState<ShiftLookupStatus>("loading");
  const [shiftsError, setShiftsError] = useState<string | null>(null);
  const [payrollPeriods, setPayrollPeriods] = useState<PayrollPeriodSummaryOption[]>([]);
  const [selectedPayrollPeriodId, setSelectedPayrollPeriodId] = useState<number | null>(null);

  // Modals
  const [isSingleModalOpen, setIsSingleModalOpen] = useState(false);
  const [isSubmittingSingle, setIsSubmittingSingle] = useState(false);
  const [singleModalError, setSingleModalError] = useState<string | null>(null);
  const [singleForm, setSingleForm] = useState<SingleFormState>(INITIAL_SINGLE_FORM);

  // End Assignment Modal
  const [endModalAssignment, setEndModalAssignment] = useState<ShiftAssignment | null>(null);
  const [endDateInput, setEndDateInput] = useState<string>("");
  const [endRemarksInput, setEndRemarksInput] = useState<string>("");
  const [isEnding, setIsEnding] = useState(false);
  const [endModalError, setEndModalError] = useState<string | null>(null);

  // Status Toggle Modal
  const [statusModalAssignment, setStatusModalAssignment] = useState<ShiftAssignment | null>(null);
  const [isTogglingStatus, setIsTogglingStatus] = useState(false);
  const [statusModalError, setStatusModalError] = useState<string | null>(null);

  // Bulk Assignment Modal
  const [isBulkModalOpen, setIsBulkModalOpen] = useState(false);
  const [bulkShiftId, setBulkShiftId] = useState<number | "">("");
  const [bulkEffectiveFrom, setBulkEffectiveFrom] = useState<string>(new Date().toISOString().slice(0, 10));
  const [bulkEffectiveTo, setBulkEffectiveTo] = useState<string>("");
  const [bulkIsOngoing, setBulkIsOngoing] = useState(true);
  const [bulkAssignmentType, setBulkAssignmentType] = useState("REGULAR");
  const [bulkRemarks, setBulkRemarks] = useState("");
  const [bulkConflictStrategy, setBulkConflictStrategy] = useState<"SKIP" | "FAIL_ALL">("SKIP");
  const [bulkSelectedEmployeeIds, setBulkSelectedEmployeeIds] = useState<number[]>([]);
  const [bulkFilterDept, setBulkFilterDept] = useState<string>("ALL");
  const [bulkSearchEmp, setBulkSearchEmp] = useState<string>("");
  const [isSubmittingBulk, setIsSubmittingBulk] = useState(false);
  const [bulkModalError, setBulkModalError] = useState<string | null>(null);
  const [bulkResultSummary, setBulkResultSummary] = useState<Array<{
    employeeID: number;
    employeeNumber: string;
    employeeName: string;
    status: string;
    message: string;
    assignmentID: number | null;
  }> | null>(null);

  // 1. Load active shifts lookup (stable callback — never depends on `toast` object identity)
  const loadShifts = useCallback(async () => {
    const reqId = ++shiftsReqIdRef.current;
    setShiftsStatus("loading");
    setShiftsError(null);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/WorkShift/GetActiveWorkShiftLookup`, {
        headers: getAuthHeaders(),
        credentials: "include",
        cache: "no-store",
      });
      if (reqId !== shiftsReqIdRef.current) return;
      const json = await res.json().catch(() => null);
      const classified = classifyShiftLookupResponse(res.status, res.ok, json);
      setShiftsLookup(classified.shifts);
      setShiftsStatus(classified.status);
      setShiftsError(classified.errorMessage);
      if (classified.status === "forbidden" || classified.status === "error") {
        toastRef.current.error(classified.errorMessage || "Active work shifts could not be loaded.");
      }
    } catch (e) {
      if (reqId !== shiftsReqIdRef.current) return;
      const msg = normalizeApiError(e, "Active work shifts could not be loaded.");
      setShiftsLookup([]);
      setShiftsStatus("error");
      setShiftsError(msg);
      toastRef.current.error(msg);
    }
  }, []);

  useEffect(() => {
    let cancelled = false;
    queueMicrotask(() => {
      if (!cancelled) void loadShifts();
    });
    return () => {
      cancelled = true;
    };
  }, [loadShifts, refreshTrigger]);

  // 1b. Optionally load open/processing payroll periods for effective-date coverage validation
  useEffect(() => {
    /** Loads payroll periods data and synchronizes it with the page state. */
    async function loadPayrollPeriods() {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/PayrollProcessing/GetProcessingPeriods`, {
          headers: getAuthHeaders(),
          credentials: "include",
          cache: "no-store",
        });
        if (!res.ok) return;
        const json = await res.json().catch(() => null);
        const rawList = Array.isArray(json?.data) ? json.data : Array.isArray(json) ? json : [];
        const mapped: PayrollPeriodSummaryOption[] = rawList
          .map((p: Record<string, unknown>) => ({
            payrollPeriodID: Number(p.payrollPeriodID ?? p.PayrollPeriodID ?? 0),
            periodCode: String(p.periodCode ?? p.PeriodCode ?? ""),
            periodName: String(p.periodName ?? p.PeriodName ?? ""),
            startDate: String(p.startDate ?? p.StartDate ?? "").slice(0, 10),
            endDate: String(p.endDate ?? p.EndDate ?? "").slice(0, 10),
            status: String(p.status ?? p.Status ?? "").toUpperCase(),
          }))
          .filter((p: PayrollPeriodSummaryOption) => p.payrollPeriodID > 0 && p.startDate && p.endDate);

        setPayrollPeriods(mapped);
        if (mapped.length > 0) {
          const preferred =
            mapped.find((p) => p.status === "PROCESSING") ??
            mapped.find((p) => p.status === "OPEN") ??
            mapped[0];
          setSelectedPayrollPeriodId((prev) => prev ?? preferred.payrollPeriodID);
        }
      } catch {
        // Optional helper: ignore if user lacks payroll period permissions or API is unreachable
      }
    }
    loadPayrollPeriods();
  }, []);

  // 2. Load active employees lookup
  useEffect(() => {
    // Loads the data needed for load employees.
    async function loadEmployees() {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/EmployeeShiftAssignment/GetActiveEmployeeLookup`, {
          headers: getAuthHeaders(),
          credentials: "include",
        });
        if (res.ok) {
          const json = await res.json();
          const list = Array.isArray(json.data) ? json.data : Array.isArray(json) ? json : [];
          setEmployeesLookup(
            list.map((e: Record<string, unknown>) => ({
              employeeID: Number(e.employeeID ?? e.EmployeeID),
              employeeNumber: String(e.employeeNumber ?? e.EmployeeNumber ?? ""),
              employeeName: String(e.employeeName ?? e.EmployeeName ?? ""),
              departmentID: e.departmentID != null ? Number(e.departmentID ?? e.DepartmentID) : null,
              departmentName: String(e.departmentName ?? e.DepartmentName ?? "Unassigned"),
              currentShiftID: e.currentShiftID != null ? Number(e.currentShiftID ?? e.CurrentShiftID) : null,
              currentShiftCode: (e.currentShiftCode ?? e.CurrentShiftCode ?? null) as string | null,
              currentShiftName: (e.currentShiftName ?? e.CurrentShiftName ?? null) as string | null,
              currentStartTime: (e.currentStartTime ?? e.CurrentStartTime ?? null) as string | null,
              currentEndTime: (e.currentEndTime ?? e.CurrentEndTime ?? null) as string | null,
            }))
          );
        }
      } catch (e) {
        console.error("Failed to load employee lookup", e);
      }
    }
    loadEmployees();
  }, [refreshTrigger]);

  // 3. Load assignments list
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for load.
    async function load() {
      try {
        setLoading(true);
        const baseUrl = await getApiBaseUrl();

        const params = new URLSearchParams();
        if (searchQuery.trim()) params.append("searchText", searchQuery.trim());
        if (selectedStatus !== "ALL") params.append("statusFilter", selectedStatus);
        if (selectedDepartment !== "ALL") params.append("departmentId", selectedDepartment);
        if (selectedShiftFilter !== "ALL") params.append("shiftId", selectedShiftFilter);
        if (filterEffectiveDate) params.append("effectiveDate", filterEffectiveDate);

        const res = await fetch(`${baseUrl}/api/EmployeeShiftAssignment/GetEmployeeShiftAssignmentList?${params.toString()}`, {
          method: "GET",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          credentials: "include",
        });

        if (!res.ok) {
          let msg = `Failed to load shift assignments (${res.status} ${res.statusText}).`;
          try {
            const errData = await res.json();
            if (errData.message) msg = errData.message;
            else if (errData.error) msg = errData.error;
          } catch {
            // ignore
          }
          throw new Error(msg);
        }

        const json = await res.json();
        const rawList = Array.isArray(json.data) ? json.data : Array.isArray(json) ? json : [];
        if (!ignore) {
          setAssignments(rawList.map((item: Record<string, unknown>) => normalizeAssignment(item)));
        }
      } catch (err: unknown) {
        if (!ignore) {
          const msg = err instanceof Error ? err.message : "Error loading shift assignments.";
          toastRef.current.error(msg);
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
  }, [searchQuery, selectedStatus, selectedDepartment, selectedShiftFilter, filterEffectiveDate, refreshTrigger]);

  // Handles the refresh workflow.
  const handleRefresh = () => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  };

  // Performs show message for this feature.
  const showMessage = (text: string, type: "success" | "error" = "success") => {
    if (type === "success") {
      toast.success(text);
    } else {
      toast.error(text);
    }
  };

  // Distinct department list for filtering
  const distinctDepartments = useMemo(() => {
    const map = new Map<number, string>();
    employeesLookup.forEach((e) => {
      if (e.departmentID && e.departmentName) {
        map.set(e.departmentID, e.departmentName);
      }
    });
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [employeesLookup]);

  const departmentFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Departments" },
      ...distinctDepartments.map((d) => ({
        value: String(d.id),
        label: d.name,
        description: d.name,
        keywords: [d.name],
      })),
    ];
  }, [distinctDepartments]);

  const shiftFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Shifts" },
      ...shiftsLookup.map((s) => formatWorkShiftSelectOption(s)),
    ];
  }, [shiftsLookup]);

  const modalShiftOptions: SearchableSelectOption[] = useMemo(() => {
    return shiftsLookup.map((s) => formatWorkShiftSelectOption(s));
  }, [shiftsLookup]);

  const bulkShiftOptions: SearchableSelectOption[] = useMemo(() => {
    return shiftsLookup.map((s) => formatWorkShiftSelectOption(s));
  }, [shiftsLookup]);

  const targetPayrollPeriod = useMemo(() => {
    if (!payrollPeriods.length) return null;
    return payrollPeriods.find((p) => p.payrollPeriodID === selectedPayrollPeriodId) ?? payrollPeriods[0];
  }, [payrollPeriods, selectedPayrollPeriodId]);

  const periodCoverageCheck = useMemo(() => {
    return checkAssignmentAgainstPayrollPeriod(
      singleForm.effectiveFrom,
      singleForm.effectiveTo,
      singleForm.isOngoing,
      targetPayrollPeriod
    );
  }, [singleForm.effectiveFrom, singleForm.effectiveTo, singleForm.isOngoing, targetPayrollPeriod]);

  const selectedModalEmployee: EmployeeLookupItem | null = useMemo(() => {
    if (!singleForm.employeeID) return null;
    const match = employeesLookup.find((e) => e.employeeID === singleForm.employeeID);
    if (match) {
      return {
        employeeID: match.employeeID,
        employeeNumber: match.employeeNumber,
        employeeName: match.employeeName,
        departmentName: match.departmentName,
        designationName: "",
        email: "",
        isActive: true,
      };
    }
    return {
      employeeID: Number(singleForm.employeeID),
      employeeNumber: "",
      employeeName: "",
      departmentName: "",
      designationName: "",
      email: "",
      isActive: true,
    };
  }, [singleForm.employeeID, employeesLookup]);

  // KPI calculations
  const kpis = useMemo(() => {
    let activeTotal = 0;
    let ongoingCurrent = 0;
    let futureTotal = 0;
    let expiringTotal = 0;

    for (const a of assignments) {
      if (a.isActive) {
        activeTotal++;
        if (a.displayStatus === "CURRENT") {
          if (!a.effectiveTo) ongoingCurrent++;
        } else if (a.displayStatus === "FUTURE") {
          futureTotal++;
        }
      }
      if (a.effectiveTo != null) {
        expiringTotal++;
      }
    }

    return { activeTotal, ongoingCurrent, futureTotal, expiringTotal };
  }, [assignments]);

  // Handlers for Single Add / Edit
  const openNewModal = () => {
    setSingleForm({
      ...INITIAL_SINGLE_FORM,
      effectiveFrom: new Date().toISOString().slice(0, 10),
    });
    setSingleModalError(null);
    setIsSingleModalOpen(true);
    if (shiftsStatus !== "ready") {
      loadShifts();
    }
  };

  // Opens the edit modal and prepares its data.
  const openEditModal = (a: ShiftAssignment) => {
    setSingleForm({
      assignmentID: a.assignmentID,
      employeeID: a.employeeID,
      shiftID: a.shiftID,
      effectiveFrom: a.effectiveFrom,
      effectiveTo: a.effectiveTo || "",
      isOngoing: !a.effectiveTo,
      assignmentType: a.assignmentType || "REGULAR",
      remarks: a.remarks || "",
      isActive: a.isActive,
      autoEndPrevious: false,
    });
    setSingleModalError(null);
    setIsSingleModalOpen(true);
    if (shiftsStatus !== "ready") {
      loadShifts();
    }
  };

  // Handles the single submit workflow.
  const handleSingleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSingleModalError(null);

    if (!singleForm.employeeID) {
      setSingleModalError("Please select an employee.");
      return;
    }
    if (!singleForm.shiftID) {
      setSingleModalError("Please select a work shift.");
      return;
    }
    if (!singleForm.effectiveFrom) {
      setSingleModalError("Effective From date is required.");
      return;
    }
    if (!singleForm.isOngoing && !singleForm.effectiveTo) {
      setSingleModalError("Effective To date is required when assignment is not ongoing.");
      return;
    }
    if (!singleForm.isOngoing && singleForm.effectiveTo && singleForm.effectiveTo < singleForm.effectiveFrom) {
      setSingleModalError("Effective To date cannot be earlier than Effective From date.");
      return;
    }

    setIsSubmittingSingle(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const isEdit = !!singleForm.assignmentID;

      const payload = {
        action: isEdit ? "U" : "I",
        assignmentId: isEdit ? singleForm.assignmentID : null,
        employeeId: Number(singleForm.employeeID),
        shiftId: Number(singleForm.shiftID),
        effectiveFrom: singleForm.effectiveFrom,
        effectiveTo: singleForm.isOngoing ? null : singleForm.effectiveTo,
        assignmentType: singleForm.assignmentType,
        remarks: singleForm.remarks.trim() || null,
        isActive: singleForm.isActive,
        autoEndPrevious: singleForm.autoEndPrevious,
      };

      const res = await fetch(`${baseUrl}/api/EmployeeShiftAssignment/InsertOrUpdateEmployeeShiftAssignment`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to save shift assignment.");
      }

      showMessage(isEdit ? "Employee shift assignment updated successfully" : "Employee shift assignment saved successfully", "success");
      setIsSingleModalOpen(false);
      handleRefresh();
    } catch (err: unknown) {
      setSingleModalError(normalizeApiError(err, "Error saving shift assignment."));
    } finally {
      setIsSubmittingSingle(false);
    }
  };

  // Handlers for Ending Assignment
  const openEndModal = (a: ShiftAssignment) => {
    setEndModalAssignment(a);
    const today = new Date().toISOString().slice(0, 10);
    setEndDateInput(today >= a.effectiveFrom ? today : a.effectiveFrom);
    setEndRemarksInput("");
    setEndModalError(null);
  };

  // Handles the end submit workflow.
  const handleEndSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!endModalAssignment) return;
    setEndModalError(null);

    if (!endDateInput) {
      setEndModalError("Effective end date is required.");
      return;
    }
    if (endDateInput < endModalAssignment.effectiveFrom) {
      setEndModalError("Effective end date cannot precede the effective start date.");
      return;
    }

    setIsEnding(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/EmployeeShiftAssignment/EndEmployeeShiftAssignment`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          assignmentId: endModalAssignment.assignmentID,
          effectiveTo: endDateInput,
          remarks: endRemarksInput.trim() || null,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to end shift assignment.");
      }

      showMessage("Employee shift assignment ended successfully", "success");
      setEndModalAssignment(null);
      handleRefresh();
    } catch (err: unknown) {
      setEndModalError(normalizeApiError(err, "Error ending shift assignment."));
    } finally {
      setIsEnding(false);
    }
  };

  // Handlers for Status Toggle
  const openStatusModal = (a: ShiftAssignment) => {
    setStatusModalAssignment(a);
    setStatusModalError(null);
  };

  // Handles the toggle status workflow.
  const handleToggleStatus = async () => {
    if (!statusModalAssignment) return;
    setIsTogglingStatus(true);
    setStatusModalError(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const newStatus = !statusModalAssignment.isActive;
      const res = await fetch(`${baseUrl}/api/EmployeeShiftAssignment/UpdateEmployeeShiftAssignmentStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          assignmentId: statusModalAssignment.assignmentID,
          isActive: newStatus,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to update status.");
      }

      showMessage(newStatus ? "Employee shift assignment activated successfully" : "Employee shift assignment deactivated successfully", "success");
      setStatusModalAssignment(null);
      handleRefresh();
    } catch (err: unknown) {
      setStatusModalError(normalizeApiError(err, "Error updating status."));
    } finally {
      setIsTogglingStatus(false);
    }
  };

  // Handlers for Bulk Assignment
  const openBulkModal = () => {
    setBulkShiftId("");
    setBulkEffectiveFrom(new Date().toISOString().slice(0, 10));
    setBulkEffectiveTo("");
    setBulkIsOngoing(true);
    setBulkAssignmentType("REGULAR");
    setBulkRemarks("");
    setBulkConflictStrategy("SKIP");
    setBulkSelectedEmployeeIds([]);
    setBulkFilterDept("ALL");
    setBulkSearchEmp("");
    setBulkModalError(null);
    setBulkResultSummary(null);
    setIsBulkModalOpen(true);
    if (shiftsStatus !== "ready") {
      loadShifts();
    }
  };

  const filteredEmployeesForBulk = useMemo(() => {
    return employeesLookup.filter((e) => {
      if (bulkFilterDept !== "ALL" && String(e.departmentID) !== bulkFilterDept) {
        return false;
      }
      if (bulkSearchEmp.trim()) {
        const query = bulkSearchEmp.toLowerCase();
        const matchNo = e.employeeNumber.toLowerCase().includes(query);
        const matchName = e.employeeName.toLowerCase().includes(query);
        if (!matchNo && !matchName) return false;
      }
      return true;
    });
  }, [employeesLookup, bulkFilterDept, bulkSearchEmp]);

  // Handles the toggle select all bulk workflow.
  const handleToggleSelectAllBulk = () => {
    const currentIds = filteredEmployeesForBulk.map((e) => e.employeeID);
    const allSelected = currentIds.every((id) => bulkSelectedEmployeeIds.includes(id));
    if (allSelected) {
      setBulkSelectedEmployeeIds((prev) => prev.filter((id) => !currentIds.includes(id)));
    } else {
      setBulkSelectedEmployeeIds((prev) => Array.from(new Set([...prev, ...currentIds])));
    }
  };

  // Handles the toggle emp bulk workflow.
  const handleToggleEmpBulk = (id: number) => {
    setBulkSelectedEmployeeIds((prev) =>
      prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]
    );
  };

  // Handles the bulk submit workflow.
  const handleBulkSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBulkModalError(null);
    setBulkResultSummary(null);

    if (bulkSelectedEmployeeIds.length === 0) {
      setBulkModalError("Please select at least one employee.");
      return;
    }
    if (!bulkShiftId) {
      setBulkModalError("Please select a work shift to assign.");
      return;
    }
    if (!bulkEffectiveFrom) {
      setBulkModalError("Effective From date is required.");
      return;
    }
    if (!bulkIsOngoing && !bulkEffectiveTo) {
      setBulkModalError("Effective To date is required when not ongoing.");
      return;
    }
    if (!bulkIsOngoing && bulkEffectiveTo && bulkEffectiveTo < bulkEffectiveFrom) {
      setBulkModalError("Effective To date cannot be earlier than Effective From date.");
      return;
    }

    setIsSubmittingBulk(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        employeeIds: bulkSelectedEmployeeIds,
        shiftId: Number(bulkShiftId),
        effectiveFrom: bulkEffectiveFrom,
        effectiveTo: bulkIsOngoing ? null : bulkEffectiveTo,
        assignmentType: bulkAssignmentType,
        remarks: bulkRemarks.trim() || null,
        conflictStrategy: bulkConflictStrategy,
      };

      const res = await fetch(`${baseUrl}/api/EmployeeShiftAssignment/BulkAssignEmployeeShifts`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Bulk shift assignment failed.");
      }

      const summaryList = Array.isArray(json.data) ? json.data : [];
      setBulkResultSummary(
        summaryList.map((item: Record<string, unknown>) => ({
          employeeID: Number(item.employeeID ?? item.EmployeeID),
          employeeNumber: String(item.employeeNumber ?? item.EmployeeNumber ?? ""),
          employeeName: String(item.employeeName ?? item.EmployeeName ?? ""),
          status: String(item.status ?? item.Status ?? ""),
          message: String(item.message ?? item.Message ?? ""),
          assignmentID: item.assignmentID != null ? Number(item.assignmentID ?? item.AssignmentID) : null,
        }))
      );

      const successCount = summaryList.filter((s: Record<string, unknown>) => (s.status ?? s.Status) === "SUCCESS").length;
      showMessage(`Bulk assignment completed: ${successCount} assigned successfully`, "success");
      handleRefresh();
    } catch (err: unknown) {
      setBulkModalError(normalizeApiError(err, "Error executing bulk assignment."));
    } finally {
      setIsSubmittingBulk(false);
    }
  };

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.SHIFT_ASSIGNMENTS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          icon={<CalendarClock className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["Human Resources", "Shift Assignments"]}
          pageTitle="Employee Shift Assignments"
          description="Assign work shifts to employees, track scheduling history, and manage effective date ranges."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={openBulkModal}
                className="flex items-center gap-1.5 px-2.5 py-1 text-blue-700 bg-blue-50 hover:bg-blue-100 rounded-md border border-blue-200 text-[11px] font-semibold transition-all shadow-xs cursor-pointer"
              >
                <Layers className="w-3.5 h-3.5" />
                <span>Bulk Assign</span>
              </button>
              <button
                type="button"
                onClick={openNewModal}
                className="flex items-center gap-1.5 px-2.5 py-1 bg-blue-600 hover:bg-blue-500 text-white rounded-md text-[11px] font-semibold transition-all shadow-xs cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                <span>New Assignment</span>
              </button>
            </div>
          }
        />

        <div className="space-y-2.5 w-full">

          {/* KPI Dashboard */}
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
            <div className="bg-white p-4 rounded-xl border border-slate-200 shadow-xs flex items-center gap-3.5">
              <div className="w-10 h-10 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center shrink-0">
                <CalendarClock className="w-5 h-5" />
              </div>
              <div>
                <p className="text-xs font-medium text-slate-500">Total Active Assignments</p>
                <p className="text-xl font-bold text-slate-900 mt-0.5">{kpis.activeTotal}</p>
              </div>
            </div>

            <div className="bg-white p-4 rounded-xl border border-slate-200 shadow-xs flex items-center gap-3.5">
              <div className="w-10 h-10 rounded-lg bg-emerald-50 text-emerald-600 flex items-center justify-center shrink-0">
                <UserCheck className="w-5 h-5" />
              </div>
              <div>
                <p className="text-xs font-medium text-slate-500">Current Ongoing Shifts</p>
                <p className="text-xl font-bold text-slate-900 mt-0.5">{kpis.ongoingCurrent}</p>
              </div>
            </div>

            <div className="bg-white p-4 rounded-xl border border-slate-200 shadow-xs flex items-center gap-3.5">
              <div className="w-10 h-10 rounded-lg bg-indigo-50 text-indigo-600 flex items-center justify-center shrink-0">
                <Clock className="w-5 h-5" />
              </div>
              <div>
                <p className="text-xs font-medium text-slate-500">Future Scheduled</p>
                <p className="text-xl font-bold text-slate-900 mt-0.5">{kpis.futureTotal}</p>
              </div>
            </div>

            <div className="bg-white p-4 rounded-xl border border-slate-200 shadow-xs flex items-center gap-3.5">
              <div className="w-10 h-10 rounded-lg bg-amber-50 text-amber-600 flex items-center justify-center shrink-0">
                <CalendarOff className="w-5 h-5" />
              </div>
              <div>
                <p className="text-xs font-medium text-slate-500">Expiring / Ended</p>
                <p className="text-xl font-bold text-slate-900 mt-0.5">{kpis.expiringTotal}</p>
              </div>
            </div>
          </div>

          {/* Filter Bar */}
          <div className="bg-white p-4 rounded-xl border border-slate-200 shadow-xs space-y-3.5">
            <div className="flex flex-col md:flex-row gap-3 items-stretch md:items-center justify-between">
              {/* Search box */}
              <div className="relative flex-1 min-w-[240px]">
                <Search className="w-4 h-4 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
                <input
                  type="text"
                  placeholder="Search by Employee #, Name, or Shift Code..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  className="w-full pl-9 pr-3.5 py-2 text-xs rounded-lg border border-slate-200 bg-white placeholder-slate-400 text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500 transition-colors"
                />
              </div>

              {/* Department Dropdown */}
              <div className="flex items-center gap-1.5 min-w-[200px]">
                <Building2 className="w-4 h-4 text-slate-400 shrink-0" />
                <div className="flex-1">
                  <SmartSelect
                    mode="auto"
                    options={departmentFilterOptions}
                    value={selectedDepartment}
                    onValueChange={(val) => setSelectedDepartment(val || "ALL")}
                    placeholder="All Departments"
                    searchPlaceholder="Search departments..."
                    clearable={false}
                    ariaLabel="Filter by Department"
                  />
                </div>
              </div>

              {/* Shift Filter Dropdown */}
              <div className="flex items-center gap-1.5 min-w-[200px]">
                <Clock className="w-4 h-4 text-slate-400 shrink-0" />
                <div className="flex-1">
                  <SmartSelect
                    mode="auto"
                    options={shiftFilterOptions}
                    value={selectedShiftFilter}
                    onValueChange={(val) => setSelectedShiftFilter(val || "ALL")}
                    placeholder="All Shifts"
                    searchPlaceholder="Search shifts..."
                    clearable={false}
                    ariaLabel="Filter by Shift"
                  />
                </div>
              </div>

              {/* Effective Date Filter */}
              <div className="flex items-center gap-1.5 min-w-[160px]">
                <Calendar className="w-4 h-4 text-slate-400 shrink-0" />
                <input
                  type="date"
                  value={filterEffectiveDate}
                  onChange={(e) => setFilterEffectiveDate(e.target.value)}
                  title="Filter active shift on this date"
                  className="w-full py-1.5 px-2.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                />
                {filterEffectiveDate && (
                  <button
                    type="button"
                    onClick={() => setFilterEffectiveDate("")}
                    className="p-1 text-slate-400 hover:text-slate-600 rounded"
                    title="Clear date"
                  >
                    <X className="w-3.5 h-3.5" />
                  </button>
                )}
              </div>

              {/* Refresh button */}
              <button
                type="button"
                onClick={handleRefresh}
                disabled={isRefreshing}
                className="inline-flex items-center justify-center gap-1.5 px-3 py-2 text-xs font-medium text-slate-600 hover:text-slate-900 bg-slate-50 hover:bg-slate-100 rounded-lg border border-slate-200 transition-colors shrink-0"
                title="Refresh assignments list"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${isRefreshing ? "animate-spin" : ""}`} />
                <span className="hidden sm:inline">Refresh</span>
              </button>
            </div>

            {/* Status Pills */}
            <div className="flex flex-wrap items-center gap-1.5 pt-2 border-t border-slate-100">
              <span className="text-[11px] font-medium text-slate-400 flex items-center gap-1 mr-1">
                <Filter className="w-3 h-3" /> Status:
              </span>
              {(["ALL", "CURRENT", "FUTURE", "ENDED", "INACTIVE"] as const).map((status) => (
                <button
                  key={status}
                  type="button"
                  onClick={() => setSelectedStatus(status)}
                  className={`px-2.5 py-1 text-xs font-semibold rounded-md transition-colors ${
                    selectedStatus === status
                      ? "bg-blue-600 text-white shadow-2xs"
                      : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                  }`}
                >
                  {status === "ALL" && "All"}
                  {status === "CURRENT" && "Current Active"}
                  {status === "FUTURE" && "Future Scheduled"}
                  {status === "ENDED" && "Ended"}
                  {status === "INACTIVE" && "Inactive"}
                </button>
              ))}
            </div>
          </div>

          {/* Assignments Table */}
          <div className="bg-white rounded-xl border border-slate-200 shadow-xs overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs border-collapse">
                <thead>
                  <tr className="bg-slate-50 border-b border-slate-200 text-slate-600 font-semibold uppercase tracking-wider text-[11px]">
                    <th className="py-3 px-4">Employee</th>
                    <th className="py-3 px-4">Assigned Work Shift</th>
                    <th className="py-3 px-4">Schedule & Days</th>
                    <th className="py-3 px-4">Effective Range</th>
                    <th className="py-3 px-4">Type</th>
                    <th className="py-3 px-4">Status</th>
                    <th className="py-3 px-4 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100 text-slate-700">
                  {loading ? (
                    <tr>
                      <td colSpan={7} className="py-12 text-center text-slate-400">
                        <div className="flex flex-col items-center justify-center gap-2">
                          <RefreshCw className="w-6 h-6 animate-spin text-blue-500" />
                          <span className="text-xs font-medium">Loading shift assignments...</span>
                        </div>
                      </td>
                    </tr>
                  ) : assignments.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="py-12 text-center text-slate-400">
                        <div className="flex flex-col items-center justify-center gap-2">
                          <CalendarClock className="w-8 h-8 text-slate-300" />
                          <span className="text-xs font-medium text-slate-500">No shift assignments found.</span>
                          <span className="text-[11px] text-slate-400">
                            Try adjusting your search criteria or create a new assignment.
                          </span>
                        </div>
                      </td>
                    </tr>
                  ) : (
                    assignments.map((a, i) => {
                      return (
                        <tr
                          key={
                            a.assignmentID != null
                              ? `shift-assignment-${a.assignmentID}`
                              : `shift-assignment-index-${i}`
                          }
                          className="hover:bg-slate-50/70 transition-colors"
                        >
                          {/* Employee Info */}
                          <td className="py-3.5 px-4">
                            <div className="font-semibold text-slate-900">{a.employeeName}</div>
                            <div className="text-[11px] text-slate-500 flex items-center gap-1.5 mt-0.5">
                              <span className="font-mono text-blue-700 font-medium">{a.employeeNumber}</span>
                              <span>•</span>
                              <span>{a.departmentName}</span>
                            </div>
                          </td>

                          {/* Shift Code & Name */}
                          <td className="py-3.5 px-4">
                            <div className="flex items-center gap-1.5">
                              <span className="font-mono font-bold text-xs px-2 py-0.5 rounded bg-blue-50 text-blue-700 border border-blue-200">
                                {a.shiftCode}
                              </span>
                              <span className="font-medium text-slate-800">{a.shiftName}</span>
                            </div>
                            <div className="text-[11px] text-slate-500 flex items-center gap-1.5 mt-1">
                              <Clock className="w-3 h-3 text-slate-400" />
                              <span>{a.startTimeFormatted} - {a.endTimeFormatted}</span>
                              {a.isOvernightShift ? (
                                <span className="inline-flex items-center gap-0.5 text-indigo-700 bg-indigo-50 px-1.5 py-0.2 rounded text-[10px] font-semibold border border-indigo-200">
                                  <Moon className="w-2.5 h-2.5" /> Overnight
                                </span>
                              ) : (
                                <span className="inline-flex items-center gap-0.5 text-amber-700 bg-amber-50 px-1.5 py-0.2 rounded text-[10px] font-semibold border border-amber-200">
                                  <Sun className="w-2.5 h-2.5" /> Day
                                </span>
                              )}
                            </div>
                          </td>

                          {/* Working Days */}
                          <td className="py-3.5 px-4">
                            <div className="flex items-center gap-1 text-[11px]">
                              {[
                                { dayKey: "Mon", key: "M", active: a.isMonday },
                                { dayKey: "Tue", key: "T", active: a.isTuesday },
                                { dayKey: "Wed", key: "W", active: a.isWednesday },
                                { dayKey: "Thu", key: "T", active: a.isThursday },
                                { dayKey: "Fri", key: "F", active: a.isFriday },
                                { dayKey: "Sat", key: "S", active: a.isSaturday },
                                { dayKey: "Sun", key: "S", active: a.isSunday },
                              ].map((d) => (
                                <span
                                  key={`day-${d.dayKey}`}
                                  className={`w-5 h-5 flex items-center justify-center rounded text-[10px] font-bold ${
                                    d.active
                                      ? "bg-slate-800 text-white"
                                      : "bg-slate-100 text-slate-300"
                                  }`}
                                >
                                  {d.key}
                                </span>
                              ))}
                            </div>
                            <div className="text-[10px] text-slate-400 mt-1">
                              Break: {a.breakDurationMinutes}m • Grace: {a.lateGraceMinutes}m
                            </div>
                          </td>

                          {/* Effective Range */}
                          <td className="py-3.5 px-4">
                            <div className="flex items-center gap-1.5 text-xs text-slate-800">
                              <span className="font-medium">{a.effectiveFrom}</span>
                              <ArrowRight className="w-3 h-3 text-slate-400" />
                              {a.effectiveTo ? (
                                <span className="font-medium text-slate-800">{a.effectiveTo}</span>
                              ) : (
                                <span className="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-2 py-0.5 rounded-full border border-emerald-200">
                                  Ongoing
                                </span>
                              )}
                            </div>
                            {a.remarks && (
                              <div className="text-[10px] text-slate-400 mt-0.5 italic truncate max-w-[200px]" title={a.remarks}>
                                {a.remarks}
                              </div>
                            )}
                          </td>

                          {/* Assignment Type */}
                          <td className="py-3.5 px-4">
                            <span className="text-[11px] font-semibold px-2 py-0.5 rounded bg-slate-100 text-slate-700 border border-slate-200">
                              {a.assignmentType}
                            </span>
                          </td>

                          {/* Status Badge */}
                          <td className="py-3.5 px-4">
                            {a.displayStatus === "CURRENT" && (
                              <StatusBadge status="ACTIVE" label="Current" />
                            )}
                            {a.displayStatus === "FUTURE" && (
                              <StatusBadge status="PENDING" label="Scheduled" />
                            )}
                            {a.displayStatus === "ENDED" && (
                              <StatusBadge status="EXPIRED" label="Ended" />
                            )}
                            {a.displayStatus === "INACTIVE" && (
                              <StatusBadge status="INACTIVE" label="Inactive" />
                            )}
                          </td>

                          {/* Actions */}
                          <td className="py-3.5 px-4 text-right">
                            <div className="flex items-center justify-end gap-1.5">
                              {/* Edit Button */}
                              <button
                                type="button"
                                onClick={() => openEditModal(a)}
                                className="p-1.5 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded-lg transition-colors"
                                title="Edit Assignment"
                              >
                                <Edit2 className="w-3.5 h-3.5" />
                              </button>

                              {/* End Assignment Button */}
                              {a.isActive && a.displayStatus !== "ENDED" && (
                                <button
                                  type="button"
                                  onClick={() => openEndModal(a)}
                                  className="p-1.5 text-slate-500 hover:text-amber-600 hover:bg-amber-50 rounded-lg transition-colors"
                                  title="End Assignment"
                                >
                                  <CalendarOff className="w-3.5 h-3.5" />
                                </button>
                              )}

                              {/* Status Toggle Button */}
                              <button
                                type="button"
                                onClick={() => openStatusModal(a)}
                                className={`p-1.5 rounded-lg transition-colors ${
                                  a.isActive
                                    ? "text-slate-400 hover:text-red-600 hover:bg-red-50"
                                    : "text-slate-400 hover:text-emerald-600 hover:bg-emerald-50"
                                }`}
                                title={a.isActive ? "Deactivate Assignment" : "Activate Assignment"}
                              >
                                <Power className="w-3.5 h-3.5" />
                              </button>
                            </div>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>

        {/* Modal: Add / Edit Single Assignment */}
        {isSingleModalOpen && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/40 backdrop-blur-xs animate-in fade-in">
            <div className="bg-white rounded-2xl shadow-xl border border-slate-200 w-full max-w-xl overflow-hidden animate-in zoom-in-95 duration-200">
              <div className="px-6 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50">
                <div className="flex items-center gap-2.5">
                  <div className="w-8 h-8 rounded-lg bg-blue-100 text-blue-700 flex items-center justify-center">
                    <CalendarClock className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-sm font-bold text-slate-900">
                      {singleForm.assignmentID ? "Edit Shift Assignment" : "New Shift Assignment"}
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Assign a work shift to an individual employee with effective dates.
                    </p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setIsSingleModalOpen(false)}
                  className="p-1.5 text-slate-400 hover:text-slate-600 rounded-lg hover:bg-slate-100"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              <form onSubmit={handleSingleSubmit} className="p-6 space-y-4 max-h-[80vh] overflow-y-auto">
                {singleModalError && (
                  <div className="p-3 bg-red-50 border border-red-200 rounded-lg flex items-start gap-2 text-red-800 text-xs">
                    <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
                    <div>
                      <div className="font-semibold">{singleModalError}</div>
                      {singleModalError.toLowerCase().includes("active shift assignment already exists") && (
                        <div className="text-[11px] text-red-700 mt-1">
                          Tip: Enable &quot;Automatically end current shift when new shift takes effect&quot; below, or edit the existing assignment from the table.
                        </div>
                      )}
                    </div>
                  </div>
                )}

                {/* Employee Selection */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Select Employee <span className="text-red-500">*</span>
                  </label>
                  <EmployeeLookupField
                    selectedEmployee={selectedModalEmployee}
                    onSelect={(emp: EmployeeLookupItem) => {
                      setSingleForm({
                        ...singleForm,
                        employeeID: emp.employeeID,
                      });
                    }}
                    onClear={() => {
                      setSingleForm({
                        ...singleForm,
                        employeeID: "",
                      });
                    }}
                    disabled={!!singleForm.assignmentID}
                    placeholder="Search employee by name, number, department..."
                  />

                  {/* Active Shift Notice & Auto-End Helper */}
                  {(() => {
                    const selEmp = employeesLookup.find((e) => e.employeeID === singleForm.employeeID);
                    if (!selEmp?.currentShiftCode || singleForm.assignmentID) return null;
                    return (
                      <div className="mt-2.5 p-3 bg-amber-50/90 border border-amber-200 rounded-lg text-amber-900 text-xs space-y-1.5 animate-in fade-in">
                        <div className="flex items-center gap-1.5 font-semibold text-amber-900">
                          <AlertTriangle className="w-3.5 h-3.5 text-amber-600 shrink-0" />
                          <span>Active Shift Detected: {selEmp.currentShiftCode} {selEmp.currentShiftName ? `(${selEmp.currentShiftName})` : ""}</span>
                        </div>
                        <p className="text-[11px] text-amber-800 leading-relaxed">
                          This employee already has an active ongoing shift assignment. Two active shifts cannot overlap.
                          Check the box below to transition smoothly without manual termination.
                        </p>
                        <label className="flex items-center gap-2 pt-1 font-semibold text-amber-950 cursor-pointer text-xs">
                          <input
                            type="checkbox"
                            checked={singleForm.autoEndPrevious}
                            onChange={(ev) =>
                              setSingleForm({ ...singleForm, autoEndPrevious: ev.target.checked })
                            }
                            className="rounded text-amber-600 focus:ring-amber-500"
                          />
                          <span>Automatically end current shift when new shift takes effect</span>
                        </label>
                      </div>
                    );
                  })()}
                </div>

                {/* Shift Selection */}
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <label className="block text-xs font-semibold text-slate-700">
                      Select Work Shift <span className="text-red-500">*</span>
                    </label>
                    {shiftsStatus !== "loading" && (
                      <button
                        type="button"
                        onClick={loadShifts}
                        className="inline-flex items-center gap-1 text-[11px] text-slate-500 hover:text-blue-600 transition-colors"
                      >
                        <RefreshCw className="w-3 h-3" />
                        Refresh
                      </button>
                    )}
                  </div>

                  {shiftsStatus === "loading" ? (
                    <div className="h-9 px-3 rounded-lg border border-slate-200 bg-slate-50 flex items-center gap-2 text-xs text-slate-500">
                      <RefreshCw className="w-3.5 h-3.5 animate-spin text-blue-600" />
                      <span>Loading active work shifts...</span>
                    </div>
                  ) : shiftsStatus === "forbidden" ? (
                    <div className="p-3 rounded-lg border border-red-200 bg-red-50 text-xs text-red-800 space-y-2">
                      <div className="flex items-start gap-2">
                        <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
                        <span>{shiftsError || "Access denied. Insufficient permissions to load active work shifts."}</span>
                      </div>
                      <button
                        type="button"
                        onClick={loadShifts}
                        className="inline-flex items-center gap-1.5 px-2.5 py-1 text-[11px] font-semibold text-red-700 bg-white border border-red-200 hover:bg-red-100 rounded-md transition-colors"
                      >
                        <RefreshCw className="w-3 h-3" />
                        Retry
                      </button>
                    </div>
                  ) : shiftsStatus === "error" ? (
                    <div className="p-3 rounded-lg border border-red-200 bg-red-50 text-xs text-red-800 space-y-2">
                      <div className="flex items-start gap-2">
                        <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
                        <span>{shiftsError || "Failed to load active work shifts."}</span>
                      </div>
                      <button
                        type="button"
                        onClick={loadShifts}
                        className="inline-flex items-center gap-1.5 px-2.5 py-1 text-[11px] font-semibold text-red-700 bg-white border border-red-200 hover:bg-red-100 rounded-md transition-colors"
                      >
                        <RefreshCw className="w-3 h-3" />
                        Retry
                      </button>
                    </div>
                  ) : shiftsStatus === "empty" ? (
                    <div className="p-3 rounded-lg border border-amber-200 bg-amber-50 text-xs text-amber-900 space-y-2">
                      <div className="flex items-start gap-2">
                        <AlertTriangle className="w-4 h-4 text-amber-600 shrink-0 mt-0.5" />
                        <span>No active work shifts exist. Activate or create a shift before assigning it to an employee.</span>
                      </div>
                      <div className="flex flex-wrap items-center gap-2">
                        <Link
                          href="/main/hr/work-shifts"
                          className="inline-flex items-center gap-1.5 px-2.5 py-1 text-[11px] font-semibold text-white bg-amber-600 hover:bg-amber-700 rounded-md transition-colors"
                        >
                          Open Work Shifts
                        </Link>
                        <button
                          type="button"
                          onClick={loadShifts}
                          className="inline-flex items-center gap-1.5 px-2.5 py-1 text-[11px] font-semibold text-amber-800 bg-white border border-amber-300 hover:bg-amber-100 rounded-md transition-colors"
                        >
                          <RefreshCw className="w-3 h-3" />
                          Retry
                        </button>
                      </div>
                    </div>
                  ) : (
                    <SmartSelect
                      mode="auto"
                      options={modalShiftOptions}
                      value={singleForm.shiftID ? String(singleForm.shiftID) : ""}
                      onValueChange={(val) =>
                        setSingleForm({
                          ...singleForm,
                          shiftID: val ? Number(val) : "",
                        })
                      }
                      placeholder="-- Choose active work shift --"
                      emptyMessage="No active work shifts exist."
                      searchPlaceholder="Search shifts..."
                      clearable={false}
                      contentClassName="max-h-56"
                      ariaLabel="Work Shift Selection"
                    />
                  )}
                </div>

                {/* Effective Dates */}
                <div className="space-y-2.5">
                  <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
                    <div>
                      <label className="block text-xs font-semibold text-slate-700 mb-1">
                        Effective From <span className="text-red-500">*</span>
                      </label>
                      <input
                        type="date"
                        value={singleForm.effectiveFrom}
                        onChange={(e) => setSingleForm({ ...singleForm, effectiveFrom: e.target.value })}
                        required
                        className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                      />
                    </div>

                    <div>
                      <div className="flex items-center justify-between mb-1">
                        <label className="block text-xs font-semibold text-slate-700">
                          Effective To
                        </label>
                        <label className="flex items-center gap-1.5 text-[11px] text-blue-700 font-medium cursor-pointer">
                          <input
                            type="checkbox"
                            checked={singleForm.isOngoing}
                            onChange={(e) =>
                              setSingleForm({
                                ...singleForm,
                                isOngoing: e.target.checked,
                                effectiveTo: e.target.checked ? "" : singleForm.effectiveTo,
                              })
                            }
                            className="rounded text-blue-600 focus:ring-blue-500"
                          />
                          Ongoing (No End Date)
                        </label>
                      </div>
                      <input
                        type="date"
                        value={singleForm.effectiveTo}
                        disabled={singleForm.isOngoing}
                        onChange={(e) => setSingleForm({ ...singleForm, effectiveTo: e.target.value })}
                        className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500 disabled:bg-slate-100 disabled:text-slate-400"
                      />
                    </div>
                  </div>

                  {payrollPeriods.length > 0 && targetPayrollPeriod && (
                    <div
                      className={`p-2.5 rounded-lg border text-[11px] space-y-1.5 ${
                        periodCoverageCheck?.severity === "warning"
                          ? "bg-amber-50/90 border-amber-200 text-amber-900"
                          : "bg-slate-50 border-slate-200 text-slate-700"
                      }`}
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <span className="font-semibold">
                          Payroll Period Check: {targetPayrollPeriod.periodName} ({targetPayrollPeriod.startDate} to {targetPayrollPeriod.endDate})
                        </span>
                        {payrollPeriods.length > 1 && (
                          <select
                            aria-label="Target Payroll Period"
                            value={targetPayrollPeriod.payrollPeriodID}
                            onChange={(e) => setSelectedPayrollPeriodId(Number(e.target.value))}
                            className="px-2 py-0.5 text-[11px] rounded border border-slate-200 bg-white text-slate-700"
                          >
                            {payrollPeriods.map((p) => (
                              <option key={p.payrollPeriodID} value={p.payrollPeriodID}>
                                {p.periodName} ({p.status})
                              </option>
                            ))}
                          </select>
                        )}
                      </div>
                      {periodCoverageCheck && (
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <span className="leading-relaxed">{periodCoverageCheck.message}</span>
                          {periodCoverageCheck.suggestedStartDate &&
                            singleForm.effectiveFrom !== periodCoverageCheck.suggestedStartDate && (
                              <button
                                type="button"
                                onClick={() =>
                                  setSingleForm({
                                    ...singleForm,
                                    effectiveFrom: periodCoverageCheck.suggestedStartDate!,
                                  })
                                }
                                className="px-2.5 py-1 text-[11px] font-semibold bg-white border border-amber-300 text-amber-900 hover:bg-amber-100 rounded-md transition-colors shrink-0"
                              >
                                Set Effective From to {periodCoverageCheck.suggestedStartDate}
                              </button>
                            )}
                        </div>
                      )}
                    </div>
                  )}
                </div>

                {/* Assignment Type & Active Status */}
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1">
                      Assignment Type
                    </label>
                    <select
                      value={singleForm.assignmentType}
                      onChange={(e) => setSingleForm({ ...singleForm, assignmentType: e.target.value })}
                      className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                    >
                      <option value="REGULAR">REGULAR (Permanent Shift)</option>
                      <option value="TEMPORARY">TEMPORARY (Special Cover)</option>
                      <option value="PROJECT">PROJECT (Specific Project)</option>
                      <option value="ROTATION">ROTATION (Shift Rotation)</option>
                    </select>
                  </div>

                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1">
                      Status
                    </label>
                    <div className="flex items-center gap-3 h-[38px]">
                      <label className="flex items-center gap-1.5 text-xs text-slate-700 cursor-pointer">
                        <input
                          type="radio"
                          name="singleActive"
                          checked={singleForm.isActive}
                          onChange={() => setSingleForm({ ...singleForm, isActive: true })}
                          className="text-blue-600 focus:ring-blue-500"
                        />
                        Active
                      </label>
                      <label className="flex items-center gap-1.5 text-xs text-slate-700 cursor-pointer">
                        <input
                          type="radio"
                          name="singleActive"
                          checked={!singleForm.isActive}
                          onChange={() => setSingleForm({ ...singleForm, isActive: false })}
                          className="text-blue-600 focus:ring-blue-500"
                        />
                        Inactive
                      </label>
                    </div>
                  </div>
                </div>

                {/* Remarks */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Remarks / Assignment Notes
                  </label>
                  <textarea
                    rows={2}
                    placeholder="Optional notes or authorization rationale..."
                    value={singleForm.remarks}
                    onChange={(e) => setSingleForm({ ...singleForm, remarks: e.target.value })}
                    className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                  />
                </div>

                {(() => {
                  const hasValidSelectedShift =
                    shiftsStatus === "ready" &&
                    Boolean(singleForm.shiftID) &&
                    shiftsLookup.some((s) => s.shiftID === Number(singleForm.shiftID));
                  const saveDisabledReason =
                    shiftsStatus === "loading"
                      ? "Wait for active work shifts to finish loading."
                      : shiftsStatus === "error" || shiftsStatus === "forbidden"
                      ? "Resolve the work shift lookup error above and select an active shift before saving."
                      : shiftsStatus === "empty"
                      ? "Create or activate a work shift in Work Shifts before saving an assignment."
                      : !hasValidSelectedShift
                      ? "Select an active work shift to enable saving."
                      : null;

                  return (
                    <div className="pt-3 border-t border-slate-100 space-y-2">
                      {saveDisabledReason && (
                        <p className="text-[11px] text-amber-700 text-right">{saveDisabledReason}</p>
                      )}
                      <div className="flex items-center justify-end gap-2.5">
                        <button
                          type="button"
                          onClick={() => setIsSingleModalOpen(false)}
                          className="px-4 py-2 text-xs font-medium text-slate-600 hover:text-slate-800 bg-slate-100 hover:bg-slate-200 rounded-lg transition-colors"
                        >
                          Cancel
                        </button>
                        <button
                          type="submit"
                          disabled={isSubmittingSingle || !hasValidSelectedShift}
                          className="inline-flex items-center gap-1.5 px-4 py-2 text-xs font-semibold text-white bg-blue-600 hover:bg-blue-700 rounded-lg shadow-xs transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
                        >
                          {isSubmittingSingle ? (
                            <>
                              <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                              Saving...
                            </>
                          ) : (
                            "Save Assignment"
                          )}
                        </button>
                      </div>
                    </div>
                  );
                })()}
              </form>
            </div>
          </div>
        )}

        {/* Modal: End Shift Assignment */}
        {endModalAssignment && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/40 backdrop-blur-xs animate-in fade-in">
            <div className="bg-white rounded-2xl shadow-xl border border-slate-200 w-full max-w-md overflow-hidden animate-in zoom-in-95 duration-200">
              <div className="px-6 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50">
                <div className="flex items-center gap-2">
                  <CalendarOff className="w-4 h-4 text-amber-600" />
                  <h3 className="text-sm font-bold text-slate-900">End Shift Assignment</h3>
                </div>
                <button
                  type="button"
                  onClick={() => setEndModalAssignment(null)}
                  className="p-1.5 text-slate-400 hover:text-slate-600 rounded-lg hover:bg-slate-100"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              <form onSubmit={handleEndSubmit} className="p-6 space-y-4">
                {endModalError && (
                  <div className="p-3 bg-red-50 border border-red-200 rounded-lg flex items-center gap-2 text-red-800 text-xs">
                    <AlertCircle className="w-4 h-4 text-red-600 shrink-0" />
                    <span>{endModalError}</span>
                  </div>
                )}

                <div className="bg-slate-50 p-3.5 rounded-lg border border-slate-200 text-xs space-y-1">
                  <div className="font-semibold text-slate-800">
                    {endModalAssignment.employeeName} ({endModalAssignment.employeeNumber})
                  </div>
                  <div className="text-slate-600">
                    Shift: <span className="font-medium text-slate-900">{endModalAssignment.shiftCode} - {endModalAssignment.shiftName}</span>
                  </div>
                  <div className="text-slate-500">
                    Effective From: <span className="font-mono">{endModalAssignment.effectiveFrom}</span>
                  </div>
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Effective End Date <span className="text-red-500">*</span>
                  </label>
                  <input
                    type="date"
                    value={endDateInput}
                    min={endModalAssignment.effectiveFrom}
                    onChange={(e) => setEndDateInput(e.target.value)}
                    required
                    className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                  />
                  <p className="text-[11px] text-slate-400 mt-1">
                    The assignment will cease to apply after this date.
                  </p>
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Ending Remarks (Optional)
                  </label>
                  <textarea
                    rows={2}
                    placeholder="Reason for ending assignment (e.g. transferred to morning shift)..."
                    value={endRemarksInput}
                    onChange={(e) => setEndRemarksInput(e.target.value)}
                    className="w-full px-3 py-2 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                  />
                </div>

                <div className="pt-3 border-t border-slate-100 flex items-center justify-end gap-2.5">
                  <button
                    type="button"
                    onClick={() => setEndModalAssignment(null)}
                    className="px-4 py-2 text-xs font-medium text-slate-600 hover:text-slate-800 bg-slate-100 hover:bg-slate-200 rounded-lg transition-colors"
                  >
                    Cancel
                  </button>
                  <button
                    type="submit"
                    disabled={isEnding}
                    className="inline-flex items-center gap-1.5 px-4 py-2 text-xs font-semibold text-white bg-amber-600 hover:bg-amber-700 rounded-lg shadow-xs transition-colors disabled:opacity-50"
                  >
                    {isEnding ? (
                      <>
                        <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                        Ending...
                      </>
                    ) : (
                      "Confirm End Assignment"
                    )}
                  </button>
                </div>
              </form>
            </div>
          </div>
        )}

        {/* Modal: Toggle Active Status */}
        {statusModalAssignment && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/40 backdrop-blur-xs animate-in fade-in">
            <div className="bg-white rounded-2xl shadow-xl border border-slate-200 w-full max-w-sm overflow-hidden animate-in zoom-in-95 duration-200 p-6 space-y-4">
              <div className="flex items-center gap-3">
                <div
                  className={`w-10 h-10 rounded-full flex items-center justify-center ${
                    statusModalAssignment.isActive ? "bg-red-50 text-red-600" : "bg-emerald-50 text-emerald-600"
                  }`}
                >
                  <Power className="w-5 h-5" />
                </div>
                <div>
                  <h3 className="text-sm font-bold text-slate-900">
                    {statusModalAssignment.isActive ? "Deactivate Assignment" : "Activate Assignment"}
                  </h3>
                  <p className="text-[11px] text-slate-500">
                    {statusModalAssignment.employeeName} ({statusModalAssignment.shiftCode})
                  </p>
                </div>
              </div>

              {statusModalError && (
                <div className="p-3 bg-red-50 border border-red-200 rounded-lg flex items-center gap-2 text-red-800 text-xs">
                  <AlertCircle className="w-4 h-4 text-red-600 shrink-0" />
                  <span>{statusModalError}</span>
                </div>
              )}

              <p className="text-xs text-slate-600">
                Are you sure you want to {statusModalAssignment.isActive ? "deactivate" : "activate"} this shift assignment?
                {statusModalAssignment.isActive
                  ? " The employee will not have this shift applied for attendance calculations while inactive."
                  : " System will verify that reactivating will not create an overlap."}
              </p>

              <div className="pt-2 flex items-center justify-end gap-2.5">
                <button
                  type="button"
                  onClick={() => setStatusModalAssignment(null)}
                  className="px-3.5 py-1.5 text-xs font-medium text-slate-600 hover:text-slate-800 bg-slate-100 hover:bg-slate-200 rounded-lg transition-colors"
                >
                  Cancel
                </button>
                <button
                  type="button"
                  onClick={handleToggleStatus}
                  disabled={isTogglingStatus}
                  className={`inline-flex items-center gap-1.5 px-3.5 py-1.5 text-xs font-semibold text-white rounded-lg shadow-xs transition-colors disabled:opacity-50 ${
                    statusModalAssignment.isActive
                      ? "bg-red-600 hover:bg-red-700"
                      : "bg-emerald-600 hover:bg-emerald-700"
                  }`}
                >
                  {isTogglingStatus ? (
                    <>
                      <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                      Updating...
                    </>
                  ) : statusModalAssignment.isActive ? (
                    "Deactivate"
                  ) : (
                    "Activate"
                  )}
                </button>
              </div>
            </div>
          </div>
        )}

        {/* Modal: Bulk Shift Assignment */}
        {isBulkModalOpen && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/40 backdrop-blur-xs animate-in fade-in">
            <div className="bg-white rounded-2xl shadow-xl border border-slate-200 w-full max-w-3xl overflow-hidden animate-in zoom-in-95 duration-200">
              <div className="px-6 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50">
                <div className="flex items-center gap-2.5">
                  <div className="w-8 h-8 rounded-lg bg-blue-100 text-blue-700 flex items-center justify-center">
                    <Layers className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-sm font-bold text-slate-900">Bulk Shift Assignment</h3>
                    <p className="text-[11px] text-slate-500">
                      Assign a single work shift to multiple employees across departments.
                    </p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setIsBulkModalOpen(false)}
                  className="p-1.5 text-slate-400 hover:text-slate-600 rounded-lg hover:bg-slate-100"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              <form onSubmit={handleBulkSubmit} className="p-6 space-y-4 max-h-[82vh] overflow-y-auto">
                {bulkModalError && (
                  <div className="p-3 bg-red-50 border border-red-200 rounded-lg flex items-center gap-2 text-red-800 text-xs">
                    <AlertCircle className="w-4 h-4 text-red-600 shrink-0" />
                    <span>{bulkModalError}</span>
                  </div>
                )}

                {/* Bulk Outcome Summary Table */}
                {bulkResultSummary && (
                  <div className="bg-slate-50 p-4 rounded-xl border border-slate-200 space-y-2">
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-bold text-slate-800">Bulk Assignment Outcome</span>
                      <span className="text-[11px] text-slate-500">
                        {bulkResultSummary.filter((s) => s.status === "SUCCESS").length} of{" "}
                        {bulkResultSummary.length} employees succeeded
                      </span>
                    </div>
                    <div className="max-h-40 overflow-y-auto border border-slate-200 rounded-lg bg-white">
                      <table className="w-full text-left text-xs">
                        <thead className="bg-slate-100 text-slate-600 text-[10px] font-semibold uppercase">
                          <tr>
                            <th className="py-2 px-3">Emp #</th>
                            <th className="py-2 px-3">Name</th>
                            <th className="py-2 px-3">Status</th>
                            <th className="py-2 px-3">Details</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100 text-[11px]">
                          {bulkResultSummary.map((item, idx) => (
                            <tr
                              key={
                                item.employeeID != null
                                  ? `bulk-res-${item.employeeID}`
                                  : `bulk-res-index-${idx}`
                              }
                            >
                              <td className="py-1.5 px-3 font-mono">{item.employeeNumber}</td>
                              <td className="py-1.5 px-3">{item.employeeName}</td>
                              <td className="py-1.5 px-3">
                                {item.status === "SUCCESS" ? (
                                  <span className="text-emerald-700 font-semibold">Success</span>
                                ) : item.status === "SKIPPED_CONFLICT" ? (
                                  <span className="text-amber-700 font-semibold">Skipped (Conflict)</span>
                                ) : (
                                  <span className="text-red-700 font-semibold">{item.status}</span>
                                )}
                              </td>
                              <td className="py-1.5 px-3 text-slate-500">{item.message}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  </div>
                )}

                {/* Step 1: Shift & Schedule Config */}
                <div className="p-4 bg-blue-50/50 rounded-xl border border-blue-100 space-y-3">
                  <div className="text-xs font-bold text-blue-900 flex items-center gap-1.5">
                    <Clock className="w-3.5 h-3.5 text-blue-700" /> 1. Work Shift & Effective Dates
                  </div>

                  <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-700 mb-1">
                        Select Work Shift <span className="text-red-500">*</span>
                      </label>
                      <SmartSelect
                        mode="auto"
                        options={bulkShiftOptions}
                        value={bulkShiftId ? String(bulkShiftId) : ""}
                        onValueChange={(val) => setBulkShiftId(val ? Number(val) : "")}
                        placeholder="-- Choose Shift --"
                        searchPlaceholder="Search shift..."
                        clearable={false}
                        ariaLabel="Bulk Work Shift Selection"
                      />
                    </div>

                    <div>
                      <label className="block text-[11px] font-semibold text-slate-700 mb-1">
                        Effective From <span className="text-red-500">*</span>
                      </label>
                      <input
                        type="date"
                        value={bulkEffectiveFrom}
                        onChange={(e) => setBulkEffectiveFrom(e.target.value)}
                        required
                        className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
                      />
                    </div>

                    <div>
                      <div className="flex items-center justify-between mb-1">
                        <label className="block text-[11px] font-semibold text-slate-700">
                          Effective To
                        </label>
                        <label className="flex items-center gap-1 text-[10px] text-blue-700 font-medium cursor-pointer">
                          <input
                            type="checkbox"
                            checked={bulkIsOngoing}
                            onChange={(e) => {
                              setBulkIsOngoing(e.target.checked);
                              if (e.target.checked) setBulkEffectiveTo("");
                            }}
                            className="rounded text-blue-600"
                          />
                          Ongoing
                        </label>
                      </div>
                      <input
                        type="date"
                        value={bulkEffectiveTo}
                        disabled={bulkIsOngoing}
                        onChange={(e) => setBulkEffectiveTo(e.target.value)}
                        className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500 disabled:bg-slate-100 disabled:text-slate-400"
                      />
                    </div>
                  </div>

                  <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2">
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-700 mb-1">
                        Conflict Handling Strategy
                      </label>
                      <select
                        value={bulkConflictStrategy}
                        onChange={(e) => setBulkConflictStrategy(e.target.value as "SKIP" | "FAIL_ALL")}
                        className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
                      >
                        <option value="SKIP">SKIP (Recommended: assign non-conflicting, skip overlaps)</option>
                        <option value="FAIL_ALL">FAIL_ALL (Abort entire batch if any employee has conflict)</option>
                      </select>
                    </div>

                    <div>
                      <label className="block text-[11px] font-semibold text-slate-700 mb-1">
                        Assignment Type
                      </label>
                      <select
                        value={bulkAssignmentType}
                        onChange={(e) => setBulkAssignmentType(e.target.value)}
                        className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-slate-200 bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
                      >
                        <option value="REGULAR">REGULAR</option>
                        <option value="TEMPORARY">TEMPORARY</option>
                        <option value="PROJECT">PROJECT</option>
                        <option value="ROTATION">ROTATION</option>
                      </select>
                    </div>
                  </div>
                </div>

                {/* Step 2: Employee Selection Table */}
                <div className="space-y-2">
                  <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                    <div className="text-xs font-bold text-slate-800 flex items-center gap-1.5">
                      <Users className="w-3.5 h-3.5 text-slate-600" /> 2. Select Employees ({bulkSelectedEmployeeIds.length} selected)
                    </div>

                    <div className="flex items-center gap-2">
                      <input
                        type="text"
                        placeholder="Filter employees..."
                        value={bulkSearchEmp}
                        onChange={(e) => setBulkSearchEmp(e.target.value)}
                        className="px-2.5 py-1 text-xs rounded-lg border border-slate-200 text-slate-800 placeholder-slate-400 w-36"
                      />
                      <div className="w-36">
                        <SmartSelect
                          mode="auto"
                          options={departmentFilterOptions}
                          value={bulkFilterDept}
                          onValueChange={(val) => setBulkFilterDept(val || "ALL")}
                          placeholder="All Depts"
                          searchPlaceholder="Search dept..."
                          clearable={false}
                          ariaLabel="Filter by Department"
                        />
                      </div>
                    </div>
                  </div>

                  <div className="max-h-52 overflow-y-auto border border-slate-200 rounded-lg bg-white">
                    <table className="w-full text-left text-xs">
                      <thead className="bg-slate-50 text-slate-600 text-[11px] font-semibold border-b border-slate-200 sticky top-0">
                        <tr>
                          <th className="py-2 px-3 w-8">
                            <input
                              type="checkbox"
                              checked={
                                filteredEmployeesForBulk.length > 0 &&
                                filteredEmployeesForBulk.every((e) =>
                                  bulkSelectedEmployeeIds.includes(e.employeeID)
                                )
                              }
                              onChange={handleToggleSelectAllBulk}
                              className="rounded text-blue-600"
                            />
                          </th>
                          <th className="py-2 px-3">Emp #</th>
                          <th className="py-2 px-3">Name</th>
                          <th className="py-2 px-3">Department</th>
                          <th className="py-2 px-3">Current Active Shift</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100 text-[11px]">
                        {filteredEmployeesForBulk.length === 0 ? (
                          <tr>
                            <td colSpan={5} className="py-6 text-center text-slate-400">
                              No employees matching filter.
                            </td>
                          </tr>
                        ) : (
                          filteredEmployeesForBulk.map((e) => {
                            const isChecked = bulkSelectedEmployeeIds.includes(e.employeeID);
                            return (
                              <tr
                                key={e.employeeID}
                                onClick={() => handleToggleEmpBulk(e.employeeID)}
                                className={`cursor-pointer transition-colors ${
                                  isChecked ? "bg-blue-50/60" : "hover:bg-slate-50"
                                }`}
                              >
                                <td className="py-2 px-3" onClick={(ev) => ev.stopPropagation()}>
                                  <input
                                    type="checkbox"
                                    checked={isChecked}
                                    onChange={() => handleToggleEmpBulk(e.employeeID)}
                                    className="rounded text-blue-600"
                                  />
                                </td>
                                <td className="py-2 px-3 font-mono font-medium text-blue-700">
                                  {e.employeeNumber}
                                </td>
                                <td className="py-2 px-3 font-semibold text-slate-800">{e.employeeName}</td>
                                <td className="py-2 px-3 text-slate-600">{e.departmentName}</td>
                                <td className="py-2 px-3">
                                  {e.currentShiftCode ? (
                                    <span className="text-[10px] font-semibold text-slate-700 bg-slate-100 px-1.5 py-0.5 rounded border border-slate-200">
                                      {e.currentShiftCode} ({e.currentStartTime} - {e.currentEndTime})
                                    </span>
                                  ) : (
                                    <span className="text-[10px] text-slate-400 italic">None</span>
                                  )}
                                </td>
                              </tr>
                            );
                          })
                        )}
                      </tbody>
                    </table>
                  </div>
                </div>

                <div className="pt-3 border-t border-slate-100 flex items-center justify-end gap-2.5">
                  <button
                    type="button"
                    onClick={() => setIsBulkModalOpen(false)}
                    className="px-4 py-2 text-xs font-medium text-slate-600 hover:text-slate-800 bg-slate-100 hover:bg-slate-200 rounded-lg transition-colors"
                  >
                    Close
                  </button>
                  <button
                    type="submit"
                    disabled={isSubmittingBulk || bulkSelectedEmployeeIds.length === 0}
                    className="inline-flex items-center gap-1.5 px-4 py-2 text-xs font-semibold text-white bg-blue-600 hover:bg-blue-700 rounded-lg shadow-xs transition-colors disabled:opacity-50"
                  >
                    {isSubmittingBulk ? (
                      <>
                        <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                        Processing Bulk Assignment...
                      </>
                    ) : (
                      `Assign to ${bulkSelectedEmployeeIds.length} Employees`
                    )}
                  </button>
                </div>
              </form>
            </div>
          </div>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

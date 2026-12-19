"use client";
import { formatDisplayDateTime } from "@/utils/datetime";
// Renders the daily page and coordinates its data-loading and user actions.

import React, { useState, useEffect, useMemo, useCallback } from "react";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import FormField from "@/components/forms/FormField";
import DateInput from "@/components/forms/DateInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { ACCESS_ID } from "@/utils/access";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import {
  CalendarCheck,
  Calendar,
  Clock,
  Play,
  CalendarRange,
  Lock,
  Unlock,
  RefreshCw,
  Search,
  CheckCircle2,
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  User,
  Moon,
  Sun,
  Layers,
  ArrowDownLeft,
  ArrowUpRight,
  Eye,
  ShieldAlert,
} from "lucide-react";

interface DailyAttendanceRecord {
  attendanceRecordID: number;
  recordID: string;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  biometricEmployeeCode: string | null;
  departmentID: number | null;
  departmentName: string | null;
  shiftID: number | null;
  shiftCode: string | null;
  shiftName: string | null;
  attendanceDate: string;
  scheduledStartTime: string | null;
  scheduledEndTime: string | null;
  isOvernightShift: boolean;
  firstCheckIn: string | null;
  lastCheckOut: string | null;
  workedMinutes: number;
  lateMinutes: number;
  earlyDepartureMinutes: number;
  overtimeMinutes: number;
  attendanceStatus: string;
  leaveRequestID: number | null;
  leaveRequestNumber: string | null;
  leaveTypeName: string | null;
  holidayID: number | null;
  holidayName: string | null;
  isFinalized: boolean;
  finalizedDate: string | null;
  finalizedBy: string | null;
  reopenedDate: string | null;
  reopenedBy: string | null;
  reopenReason: string | null;
  remarks: string | null;
}

interface DailyAttendanceSummary {
  totalCount: number;
  presentCount: number;
  lateCount: number;
  earlyDepartureCount: number;
  absentCount: number;
  onLeaveCount: number;
  holidayCount: number;
  incompletePunchCount: number;
  finalizedCount: number;
}

interface BiometricPunchItem {
  logID: number;
  sourceRecordID: string | null;
  biometricEmployeeCode: string;
  punchTime: string;
  punchType: string | null;
  deviceID: string | null;
  deviceName: string | null;
  location: string | null;
  verificationMethod: string | null;
  isProcessed: boolean;
}

interface DepartmentLookup {
  departmentID: number;
  departmentName: string;
}

interface ShiftLookup {
  shiftID: number;
  shiftCode: string;
  shiftName: string;
}

// Renders the daily attendance page interface and coordinates its data and user interactions.
export default function DailyAttendancePage() {
  const todayStr = new Date().toISOString().slice(0, 10);
  const [selectedDate, setSelectedDate] = useState<string>(todayStr);
  const [records, setRecords] = useState<DailyAttendanceRecord[]>([]);
  const [summary, setSummary] = useState<DailyAttendanceSummary>({
    totalCount: 0,
    presentCount: 0,
    lateCount: 0,
    earlyDepartureCount: 0,
    absentCount: 0,
    onLeaveCount: 0,
    holidayCount: 0,
    incompletePunchCount: 0,
    finalizedCount: 0,
  });

  const [loading, setLoading] = useState<boolean>(true);
  const [isRefreshing, setIsRefreshing] = useState<boolean>(false);
  const [refreshTrigger, setRefreshTrigger] = useState<number>(0);
  const toast = useAppToast();
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters
  const [searchText, setSearchText] = useState<string>("");
  const [selectedDepartment, setSelectedDepartment] = useState<string>("ALL");
  const [selectedShift, setSelectedShift] = useState<string>("ALL");
  const [selectedStatus, setSelectedStatus] = useState<string>("ALL");
  const [selectedFinalized, setSelectedFinalized] = useState<string>("ALL");
  const [pageNumber, setPageNumber] = useState<number>(1);
  const pageSize = 50;

  // Lookups
  const [departments, setDepartments] = useState<DepartmentLookup[]>([]);
  const [shifts, setShifts] = useState<ShiftLookup[]>([]);

  const departmentFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Departments" },
      ...departments.map((d) => ({
        value: String(d.departmentID),
        label: d.departmentName,
        keywords: [d.departmentName],
      })),
    ];
  }, [departments]);

  const shiftFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Shifts" },
      ...shifts.map((s) => ({
        value: String(s.shiftID),
        label: `${s.shiftCode} - ${s.shiftName}`,
        keywords: [s.shiftCode, s.shiftName],
      })),
    ];
  }, [shifts]);

  // Action Modals State
  const [isProcessingSingle, setIsProcessingSingle] = useState<boolean>(false);
  const [overwriteSingle, setOverwriteSingle] = useState<boolean>(false);

  // Date Range Processing Modal
  const [isRangeModalOpen, setIsRangeModalOpen] = useState<boolean>(false);
  const [rangeStartDate, setRangeStartDate] = useState<string>(todayStr);
  const [rangeEndDate, setRangeEndDate] = useState<string>(todayStr);
  const [rangeDepartmentId, setRangeDepartmentId] = useState<string>("ALL");
  const [rangeOverwrite, setRangeOverwrite] = useState<boolean>(false);
  const [isProcessingRange, setIsProcessingRange] = useState<boolean>(false);
  const [rangeModalError, setRangeModalError] = useState<string | null>(null);

  // Finalize Modal
  const [isFinalizeModalOpen, setIsFinalizeModalOpen] = useState<boolean>(false);
  const [finalizeStartDate, setFinalizeStartDate] = useState<string>(todayStr);
  const [finalizeEndDate, setFinalizeEndDate] = useState<string>(todayStr);
  const [finalizeDeptId, setFinalizeDeptId] = useState<string>("ALL");
  const [isFinalizing, setIsFinalizing] = useState<boolean>(false);
  const [finalizeModalError, setFinalizeModalError] = useState<string | null>(null);

  // Reopen Modal
  const [isReopenModalOpen, setIsReopenModalOpen] = useState<boolean>(false);
  const [reopenTargetRecord, setReopenTargetRecord] = useState<DailyAttendanceRecord | null>(null);
  const [reopenReasonInput, setReopenReasonInput] = useState<string>("");
  const [isReopening, setIsReopening] = useState<boolean>(false);
  const [reopenModalError, setReopenModalError] = useState<string | null>(null);

  // Record Details Modal (timeline + punches)
  const [isDetailsModalOpen, setIsDetailsModalOpen] = useState<boolean>(false);
  const [selectedDetailRecord, setSelectedDetailRecord] = useState<DailyAttendanceRecord | null>(null);
  const [relatedPunches, setRelatedPunches] = useState<BiometricPunchItem[]>([]);
  const [loadingDetails, setLoadingDetails] = useState<boolean>(false);

  // Handles the refresh workflow.
  const handleRefresh = () => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  };

  // Updates data through change date by days and keeps the state consistent.
  const changeDateByDays = (days: number) => {
    const d = new Date(selectedDate);
    d.setDate(d.getDate() + days);
    setSelectedDate(d.toISOString().slice(0, 10));
    setPageNumber(1);
  };

  // 1. Load lookups
  useEffect(() => {
    // Loads the data needed for load lookups.
    async function loadLookups() {
      try {
        const baseUrl = await getApiBaseUrl();
        // Load Departments
        const deptRes = await fetch(`${baseUrl}/api/Department/GetActiveDepartmentLookup`, {
          headers: getAuthHeaders(),
          credentials: "include",
        });
        if (deptRes.ok) {
          const deptJson = await deptRes.json();
          const rawDept = Array.isArray(deptJson.data) ? deptJson.data : Array.isArray(deptJson) ? deptJson : [];
          setDepartments(
            rawDept.map((d: Record<string, unknown>) => ({
              departmentID: Number(d.departmentId ?? d.departmentID ?? d.DepartmentID ?? d.value),
              departmentName: String(d.departmentName ?? d.DepartmentName ?? d.label ?? ""),
            }))
          );
        }

        // Load Active Shifts
        const shiftRes = await fetch(`${baseUrl}/api/WorkShift/GetActiveWorkShiftLookup`, {
          headers: getAuthHeaders(),
          credentials: "include",
        });
        if (shiftRes.ok) {
          const shiftJson = await shiftRes.json();
          const rawShifts = Array.isArray(shiftJson.data) ? shiftJson.data : Array.isArray(shiftJson) ? shiftJson : [];
          setShifts(
            rawShifts.map((s: Record<string, unknown>) => ({
              shiftID: Number(s.shiftId ?? s.shiftID ?? s.ShiftID ?? s.value),
              shiftCode: String(s.shiftCode ?? s.ShiftCode ?? ""),
              shiftName: String(s.shiftName ?? s.ShiftName ?? s.label ?? ""),
            }))
          );
        }
      } catch (e) {
        console.error("Failed to load departments or shifts lookup:", e);
      }
    }
    loadLookups();
  }, []);

  // 2. Fetch daily attendance list & KPI summary
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for load.
    async function load() {
      try {
        setLoading(true);
        const baseUrl = await getApiBaseUrl();
        const params = new URLSearchParams();
        params.append("attendanceDate", selectedDate);
        if (selectedDepartment !== "ALL") params.append("departmentId", selectedDepartment);
        if (selectedShift !== "ALL") params.append("shiftId", selectedShift);
        if (selectedStatus !== "ALL") params.append("attendanceStatus", selectedStatus);
        if (selectedFinalized === "YES") params.append("isFinalized", "true");
        if (selectedFinalized === "NO") params.append("isFinalized", "false");
        if (searchText.trim()) params.append("searchText", searchText.trim());
        params.append("pageNumber", pageNumber.toString());
        params.append("pageSize", pageSize.toString());

        const res = await fetch(`${baseUrl}/api/Attendance/GetDailyAttendanceList?${params.toString()}`, {
          method: "GET",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          credentials: "include",
        });

        if (!res.ok) {
          throw new Error(`Failed to load attendance list (${res.status})`);
        }

        const json = await res.json();
        const dataObj = json.data ?? {};
        const rawSummary = dataObj.summary ?? {};
        if (!ignore) {
          setSummary({
            totalCount: Number(rawSummary.totalCount ?? 0),
            presentCount: Number(rawSummary.presentCount ?? 0),
            lateCount: Number(rawSummary.lateCount ?? 0),
            earlyDepartureCount: Number(rawSummary.earlyDepartureCount ?? 0),
            absentCount: Number(rawSummary.absentCount ?? 0),
            onLeaveCount: Number(rawSummary.onLeaveCount ?? 0),
            holidayCount: Number(rawSummary.holidayCount ?? 0),
            incompletePunchCount: Number(rawSummary.incompletePunchCount ?? 0),
            finalizedCount: Number(rawSummary.finalizedCount ?? 0),
          });

          const rawRecords = Array.isArray(dataObj.records) ? dataObj.records : [];
          setRecords(
            rawRecords.map((item: Record<string, unknown>) => ({
              attendanceRecordID: Number(item.attendanceRecordID ?? item.AttendanceRecordID),
              recordID: String(item.recordID ?? item.RecordID ?? ""),
              employeeID: Number(item.employeeID ?? item.EmployeeID),
              employeeNumber: String(item.employeeNumber ?? item.EmployeeNumber ?? ""),
              employeeName: String(item.employeeName ?? item.EmployeeName ?? ""),
              biometricEmployeeCode: item.biometricEmployeeCode ? String(item.biometricEmployeeCode) : null,
              departmentID: item.departmentID != null ? Number(item.departmentID) : null,
              departmentName: item.departmentName ? String(item.departmentName) : null,
              shiftID: item.shiftID != null ? Number(item.shiftID) : null,
              shiftCode: item.shiftCode ? String(item.shiftCode) : null,
              shiftName: item.shiftName ? String(item.shiftName) : null,
              attendanceDate: String(item.attendanceDate ?? item.AttendanceDate ?? ""),
              scheduledStartTime: item.scheduledStartTime ? String(item.scheduledStartTime) : null,
              scheduledEndTime: item.scheduledEndTime ? String(item.scheduledEndTime) : null,
              isOvernightShift: Boolean(item.isOvernightShift ?? item.IsOvernightShift),
              firstCheckIn: item.firstCheckIn ? String(item.firstCheckIn) : null,
              lastCheckOut: item.lastCheckOut ? String(item.lastCheckOut) : null,
              workedMinutes: Number(item.workedMinutes ?? item.WorkedMinutes ?? 0),
              lateMinutes: Number(item.lateMinutes ?? item.LateMinutes ?? 0),
              earlyDepartureMinutes: Number(item.earlyDepartureMinutes ?? item.EarlyDepartureMinutes ?? 0),
              overtimeMinutes: Number(item.overtimeMinutes ?? item.OvertimeMinutes ?? 0),
              attendanceStatus: String(item.attendanceStatus ?? item.AttendanceStatus ?? ""),
              leaveRequestID: item.leaveRequestID != null ? Number(item.leaveRequestID) : null,
              leaveRequestNumber: item.leaveRequestNumber ? String(item.leaveRequestNumber) : null,
              leaveTypeName: item.leaveTypeName ? String(item.leaveTypeName) : null,
              holidayID: item.holidayID != null ? Number(item.holidayID) : null,
              holidayName: item.holidayName ? String(item.holidayName) : null,
              isFinalized: Boolean(item.isFinalized ?? item.IsFinalized),
              finalizedDate: item.finalizedDate ? String(item.finalizedDate) : null,
              finalizedBy: item.finalizedBy ? String(item.finalizedBy) : null,
              reopenedDate: item.reopenedDate ? String(item.reopenedDate) : null,
              reopenedBy: item.reopenedBy ? String(item.reopenedBy) : null,
              reopenReason: item.reopenReason ? String(item.reopenReason) : null,
              remarks: item.remarks ? String(item.remarks) : null,
            }))
          );
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading attendance records."));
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
  }, [selectedDate, selectedDepartment, selectedShift, selectedStatus, selectedFinalized, searchText, pageNumber, refreshTrigger]);

  // Handler: Process Single Date
  const handleProcessSingle = async () => {
    setIsProcessingSingle(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Attendance/ProcessDailyAttendance`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          attendanceDate: selectedDate,
          overwriteExisting: overwriteSingle,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to process attendance.");
      }

      setSuccessMsg(json.message || `Attendance processed for ${selectedDate}.`);
      handleRefresh();
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error processing attendance."));
    } finally {
      setIsProcessingSingle(false);
    }
  };

  // Handler: Process Date Range Submit
  const handleRangeSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setRangeModalError(null);
    if (!rangeStartDate || !rangeEndDate) {
      setRangeModalError("Start date and End date are required.");
      return;
    }
    if (rangeEndDate < rangeStartDate) {
      setRangeModalError("End date cannot precede Start date.");
      return;
    }

    setIsProcessingRange(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Attendance/ProcessAttendanceDateRange`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          startDate: rangeStartDate,
          endDate: rangeEndDate,
          departmentId: rangeDepartmentId !== "ALL" ? Number(rangeDepartmentId) : null,
          overwriteExisting: rangeOverwrite,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Date range processing failed.");
      }

      setSuccessMsg(json.message || "Date range attendance processing completed.");
      setIsRangeModalOpen(false);
      handleRefresh();
    } catch (err: unknown) {
      setRangeModalError(normalizeApiError(err, "Error during date range processing."));
    } finally {
      setIsProcessingRange(false);
    }
  };

  // Handler: Finalize Attendance Submit
  const handleFinalizeSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFinalizeModalError(null);
    if (!finalizeStartDate || !finalizeEndDate) {
      setFinalizeModalError("Start date and End date are required.");
      return;
    }
    if (finalizeEndDate < finalizeStartDate) {
      setFinalizeModalError("End date cannot precede Start date.");
      return;
    }

    setIsFinalizing(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Attendance/FinalizeAttendanceRecords`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          startDate: finalizeStartDate,
          endDate: finalizeEndDate,
          departmentId: finalizeDeptId !== "ALL" ? Number(finalizeDeptId) : null,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Finalization failed.");
      }

      setSuccessMsg(json.message || "Attendance records finalized successfully.");
      setIsFinalizeModalOpen(false);
      handleRefresh();
    } catch (err: unknown) {
      setFinalizeModalError(normalizeApiError(err, "Error finalizing records."));
    } finally {
      setIsFinalizing(false);
    }
  };

  // Handler: Single Employee Reprocess
  const handleReprocessEmployee = async (record: DailyAttendanceRecord) => {
    if (record.isFinalized) {
      setErrorMsg("Cannot reprocess a finalized record. Please reopen it first with a reason.");
      return;
    }

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Attendance/ReprocessEmployeeAttendance`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          employeeId: record.employeeID,
          attendanceDate: record.attendanceDate,
          forceOverwrite: true,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to reprocess attendance.");
      }

      setSuccessMsg(json.message || `Reprocessed attendance for ${record.employeeName}.`);
      handleRefresh();
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error reprocessing attendance."));
    }
  };

  // Handler: Open Reopen Modal
  const openReopenModal = (record: DailyAttendanceRecord) => {
    setReopenTargetRecord(record);
    setReopenReasonInput("");
    setReopenModalError(null);
    setIsReopenModalOpen(true);
  };

  // Handler: Submit Reopen
  const handleReopenSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reopenTargetRecord) return;
    setReopenModalError(null);

    const reason = reopenReasonInput.trim();
    if (!reason) {
      setReopenModalError("Reopen justification reason is required for audit trails.");
      return;
    }

    setIsReopening(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Attendance/ReopenAttendanceRecord`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          attendanceRecordId: reopenTargetRecord.attendanceRecordID,
          reopenReason: reason,
        }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to reopen attendance record.");
      }

      setSuccessMsg(json.message || `Attendance record reopened successfully.`);
      setIsReopenModalOpen(false);
      handleRefresh();
    } catch (err: unknown) {
      setReopenModalError(normalizeApiError(err, "Error reopening record."));
    } finally {
      setIsReopening(false);
    }
  };

  // Handler: Open Details Modal
  const openDetailsModal = async (record: DailyAttendanceRecord) => {
    setSelectedDetailRecord(record);
    setRelatedPunches([]);
    setIsDetailsModalOpen(true);
    setLoadingDetails(true);

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Attendance/GetAttendanceRecordById?attendanceRecordId=${record.attendanceRecordID}`, {
        method: "GET",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
      });

      if (res.ok) {
        const json = await res.json();
        const dataObj = json.data ?? {};
        const punchesList = Array.isArray(dataObj.relatedPunches) ? dataObj.relatedPunches : [];
        setRelatedPunches(
          punchesList.map((p: Record<string, unknown>) => ({
            logID: Number(p.logID ?? p.LogID),
            sourceRecordID: p.sourceRecordID ? String(p.sourceRecordID) : null,
            biometricEmployeeCode: String(p.biometricEmployeeCode ?? p.BiometricEmployeeCode ?? ""),
            punchTime: String(p.punchTime ?? p.PunchTime ?? ""),
            punchType: p.punchType ? String(p.punchType) : null,
            deviceID: p.deviceID ? String(p.deviceID) : null,
            deviceName: p.deviceName ? String(p.deviceName) : null,
            location: p.location ? String(p.location) : null,
            verificationMethod: p.verificationMethod ? String(p.verificationMethod) : null,
            isProcessed: Boolean(p.isProcessed ?? p.IsProcessed),
          }))
        );
      }
    } catch (e) {
      console.error("Failed to load attendance detail punches", e);
    } finally {
      setLoadingDetails(false);
    }
  };

  // Formats data through format minutes for display or further processing.
  const formatMinutes = (mins: number) => {
    if (mins <= 0) return "0m";
    const h = Math.floor(mins / 60);
    const m = mins % 60;
    if (h === 0) return `${m}m`;
    if (m === 0) return `${h}h`;
    return `${h}h ${m}m`;
  };

  // Builds the output for render status pill from the supplied data.
  const renderStatusPill = (status: string) => {
    switch (status) {
      case "PRESENT":
        return <StatusBadge status="ACTIVE" label="Present" dot size="sm" />;
      case "LATE":
        return <StatusBadge status="WARNING" label="Late Arrival" dot size="sm" />;
      case "EARLY_DEPARTURE":
        return <StatusBadge status="WARNING" label="Early Departure" dot size="sm" />;
      case "ABSENT":
        return <StatusBadge status="INACTIVE" label="Absent" dot size="sm" />;
      case "ON_LEAVE":
        return <StatusBadge status="PENDING" label="On Leave" dot size="sm" />;
      case "HOLIDAY":
        return <StatusBadge status="INFO" label="Holiday" dot size="sm" />;
      case "NON_WORKING_DAY":
        return <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-slate-100 text-slate-600 border border-slate-200">Rest Day</span>;
      case "INCOMPLETE_PUNCH":
        return <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-amber-50 text-amber-700 border border-amber-300">Single Punch</span>;
      case "NO_SHIFT":
        return <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-gray-100 text-gray-600 border border-gray-200">No Shift</span>;
      default:
        return <StatusBadge status={status} size="sm" />;
    }
  };

  const columns: ColumnDef<DailyAttendanceRecord>[] = [
    {
      key: "employee",
      header: "Employee",
      render: (r) => (
        <div className="flex items-center gap-2 whitespace-nowrap">
          {r.isFinalized ? (
            <span title="Finalized Record"><Lock className="w-3.5 h-3.5 text-purple-600 shrink-0" /></span>
          ) : (
            <span title="Unfinalized"><Unlock className="w-3.5 h-3.5 text-slate-300 shrink-0" /></span>
          )}
          <div className="flex flex-col">
            <span className="font-medium text-slate-900">{r.employeeName}</span>
            <div className="flex items-center gap-1 text-[10px] text-slate-500 font-mono">
              <span>{r.employeeNumber}</span>
              {r.biometricEmployeeCode && (
                <span className="text-slate-400">({r.biometricEmployeeCode})</span>
              )}
            </div>
          </div>
        </div>
      ),
    },
    {
      key: "department",
      header: "Department",
      render: (r) => <span className="text-slate-600 whitespace-nowrap">{r.departmentName || "—"}</span>,
    },
    {
      key: "shift",
      header: "Assigned Shift",
      render: (r) => (
        r.shiftName ? (
          <div className="flex items-center gap-1.5 whitespace-nowrap">
            {r.isOvernightShift ? (
              <span title="Overnight Shift"><Moon className="w-3 h-3 text-indigo-500 shrink-0" /></span>
            ) : (
              <span title="Day Shift"><Sun className="w-3 h-3 text-amber-500 shrink-0" /></span>
            )}
            <div className="flex flex-col">
              <span className="font-medium text-slate-800 text-[11px]">{r.shiftName}</span>
              <span className="text-[10px] text-slate-400">
                {r.scheduledStartTime?.slice(0, 5)} - {r.scheduledEndTime?.slice(0, 5)}
              </span>
            </div>
          </div>
        ) : (
          <span className="text-slate-400 italic text-[11px]">No Shift</span>
        )
      ),
    },
    {
      key: "firstCheckIn",
      header: "Check-In",
      render: (r) => (
        r.firstCheckIn ? (
          <span className="text-emerald-700 font-mono text-[11px] font-medium">
            {r.firstCheckIn.slice(11, 16)}
          </span>
        ) : (
          <span className="text-slate-300 font-mono text-[11px]">—</span>
        )
      ),
    },
    {
      key: "lastCheckOut",
      header: "Check-Out",
      render: (r) => (
        r.lastCheckOut ? (
          <span className="text-blue-700 font-mono text-[11px] font-medium">
            {r.lastCheckOut.slice(11, 16)}
          </span>
        ) : (
          <span className="text-slate-300 font-mono text-[11px]">—</span>
        )
      ),
    },
    {
      key: "workedMinutes",
      header: "Worked",
      render: (r) => (
        <span className="font-mono text-[11px] font-semibold text-slate-900 whitespace-nowrap">
          {r.workedMinutes > 0 ? formatMinutes(r.workedMinutes) : "0m"}
        </span>
      ),
    },
    {
      key: "lateMinutes",
      header: "Late / Early",
      render: (r) => (
        r.lateMinutes > 0 || r.earlyDepartureMinutes > 0 ? (
          <div className="flex flex-col text-[11px] font-mono whitespace-nowrap">
            {r.lateMinutes > 0 && (
              <span className="text-amber-600 font-medium">+{r.lateMinutes}m Late</span>
            )}
            {r.earlyDepartureMinutes > 0 && (
              <span className="text-orange-600 font-medium">-{r.earlyDepartureMinutes}m Early</span>
            )}
          </div>
        ) : (
          <span className="text-slate-300 font-mono text-[11px]">—</span>
        )
      ),
    },
    {
      key: "overtimeMinutes",
      header: "Overtime",
      render: (r) => (
        r.overtimeMinutes > 0 ? (
          <span className="font-semibold text-indigo-600 font-mono text-[11px] whitespace-nowrap">
            +{formatMinutes(r.overtimeMinutes)}
          </span>
        ) : (
          <span className="text-slate-300 font-mono text-[11px]">—</span>
        )
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (r) => (
        <div className="flex flex-col gap-0.5 whitespace-nowrap">
          {renderStatusPill(r.attendanceStatus)}
          {r.leaveTypeName && (
            <span className="text-[10px] text-blue-600 truncate max-w-[120px]">
              {r.leaveTypeName}
            </span>
          )}
          {r.holidayName && (
            <span className="text-[10px] text-purple-600 truncate max-w-[120px]">
              {r.holidayName}
            </span>
          )}
        </div>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (r) => (
        <div className="flex items-center justify-end gap-1 whitespace-nowrap">
          <SecondaryButton
            size="sm"
            onClick={() => openDetailsModal(r)}
            className="p-1 h-7 text-slate-500 hover:text-blue-600"
            title="View Record & Punches"
          >
            <Eye className="w-3.5 h-3.5" />
          </SecondaryButton>
          {!r.isFinalized ? (
            <SecondaryButton
              size="sm"
              onClick={() => handleReprocessEmployee(r)}
              className="p-1 h-7 text-slate-500 hover:text-emerald-600"
              title="Reprocess Attendance"
            >
              <RefreshCw className="w-3.5 h-3.5" />
            </SecondaryButton>
          ) : (
            <SecondaryButton
              size="sm"
              onClick={() => openReopenModal(r)}
              className="p-1 h-7 text-slate-500 hover:text-purple-600"
              title="Reopen Finalized Record"
            >
              <Unlock className="w-3.5 h-3.5" />
            </SecondaryButton>
          )}
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.DAILY_ATTENDANCE}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<CalendarCheck className="w-4 h-4" />}
          breadcrumbs={["Attendance", "Daily Attendance"]}
          pageTitle="Daily Attendance Management"
          description="Reconcile daily punch logs against shift schedules, inspect work hours, and finalize records."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <div className="flex items-center gap-2">
              <SecondaryButton
                onClick={() => setIsRangeModalOpen(true)}
                className="text-xs h-8"
              >
                <CalendarRange className="w-3.5 h-3.5 mr-1" />
                Date Range Processing
              </SecondaryButton>
              <SecondaryButton
                onClick={() => setIsFinalizeModalOpen(true)}
                className="text-xs h-8 text-emerald-800 bg-emerald-50 hover:bg-emerald-100 border-emerald-200"
              >
                <Lock className="w-3.5 h-3.5 mr-1" />
                Finalize Records
              </SecondaryButton>
              <PrimaryButton
                disabled={isProcessingSingle}
                onClick={handleProcessSingle}
                className="text-xs h-8"
              >
                {isProcessingSingle ? (
                  <>
                    <RefreshCw className="w-3.5 h-3.5 animate-spin mr-1" />
                    Processing...
                  </>
                ) : (
                  <>
                    <Play className="w-3.5 h-3.5 fill-current mr-1" />
                    Process Today
                  </>
                )}
              </PrimaryButton>
            </div>
          }
        />

        {/* Date Navigator & Filter Controls */}
        <AppCard className="p-3">
          <div className="flex flex-wrap items-center justify-between gap-3">
            {/* Date Picker & Day Toggles */}
            <div className="flex items-center gap-1.5">
              <SecondaryButton
                size="sm"
                onClick={() => changeDateByDays(-1)}
                className="p-1 h-8"
                title="Previous Day"
              >
                <ChevronLeft className="w-4 h-4" />
              </SecondaryButton>
              <div className="flex items-center gap-1.5 px-2.5 py-1 bg-slate-50 border border-slate-200 rounded-lg">
                <Calendar className="w-3.5 h-3.5 text-blue-600" />
                <input
                  type="date"
                  value={selectedDate}
                  onChange={(e) => {
                    setSelectedDate(e.target.value);
                    setPageNumber(1);
                  }}
                  className="text-xs font-semibold text-slate-800 bg-transparent focus:outline-none"
                />
              </div>
              <SecondaryButton
                size="sm"
                onClick={() => changeDateByDays(1)}
                className="p-1 h-8"
                title="Next Day"
              >
                <ChevronRight className="w-4 h-4" />
              </SecondaryButton>
              {selectedDate !== todayStr && (
                <button
                  type="button"
                  onClick={() => setSelectedDate(todayStr)}
                  className="text-[11px] font-medium text-blue-600 hover:underline px-1.5 cursor-pointer"
                >
                  Go to Today
                </button>
              )}
              <label className="flex items-center gap-1 text-[11px] text-slate-500 ml-2 cursor-pointer">
                <input
                  type="checkbox"
                  checked={overwriteSingle}
                  onChange={(e) => setOverwriteSingle(e.target.checked)}
                  className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                />
                <span>Force Overwrite</span>
              </label>
            </div>

            {/* Quick Filters */}
            <div className="flex flex-wrap items-center gap-2">
              <div className="relative min-w-[160px]">
                <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
                <input
                  type="text"
                  placeholder="Search employee..."
                  value={searchText}
                  onChange={(e) => setSearchText(e.target.value)}
                  className="w-full pl-7 pr-2.5 py-1.5 border border-slate-200 rounded-lg text-xs focus:outline-none focus:ring-2 focus:ring-blue-500"
                />
              </div>

              <div className="w-[170px]">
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

              <div className="w-[170px]">
                <SmartSelect
                  mode="auto"
                  options={shiftFilterOptions}
                  value={selectedShift}
                  onValueChange={(val) => setSelectedShift(val || "ALL")}
                  placeholder="All Shifts"
                  searchPlaceholder="Search shifts..."
                  clearable={false}
                  ariaLabel="Filter by Shift"
                />
              </div>

              <select
                value={selectedStatus}
                onChange={(e) => setSelectedStatus(e.target.value)}
                className="px-2.5 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Statuses</option>
                <option value="PRESENT">Present</option>
                <option value="LATE">Late Arrival</option>
                <option value="EARLY_DEPARTURE">Early Departure</option>
                <option value="ABSENT">Absent</option>
                <option value="ON_LEAVE">On Leave</option>
                <option value="HOLIDAY">Holiday</option>
                <option value="NON_WORKING_DAY">Rest Day</option>
                <option value="INCOMPLETE_PUNCH">Single Punch</option>
                <option value="NO_SHIFT">No Shift</option>
              </select>

              <select
                value={selectedFinalized}
                onChange={(e) => setSelectedFinalized(e.target.value)}
                className="px-2.5 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Finalized State</option>
                <option value="YES">Finalized Only</option>
                <option value="NO">Unfinalized Only</option>
              </select>
            </div>
          </div>
        </AppCard>

        {/* ── KPI Summary Cards ───────────────────────────────────── */}
        <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-2">
          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-[10px] font-medium text-slate-500 uppercase tracking-wider">Scheduled</p>
                <p className="text-lg font-bold text-slate-900 mt-0.5">{summary.totalCount}</p>
              </div>
              <div className="w-8 h-8 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center">
                <User className="w-4 h-4" />
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-[10px] font-medium text-slate-500 uppercase tracking-wider">Present</p>
                <p className="text-lg font-bold text-emerald-600 mt-0.5">{summary.presentCount}</p>
              </div>
              <div className="w-8 h-8 rounded-lg bg-emerald-50 text-emerald-600 flex items-center justify-center">
                <CheckCircle2 className="w-4 h-4" />
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-[10px] font-medium text-slate-500 uppercase tracking-wider">Late / Early</p>
                <p className="text-lg font-bold text-amber-600 mt-0.5">
                  {summary.lateCount} <span className="text-xs font-normal text-slate-400">/ {summary.earlyDepartureCount}</span>
                </p>
              </div>
              <div className="w-8 h-8 rounded-lg bg-amber-50 text-amber-600 flex items-center justify-center">
                <Clock className="w-4 h-4" />
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-[10px] font-medium text-slate-500 uppercase tracking-wider">Absent</p>
                <p className="text-lg font-bold text-rose-600 mt-0.5">{summary.absentCount}</p>
              </div>
              <div className="w-8 h-8 rounded-lg bg-rose-50 text-rose-600 flex items-center justify-center">
                <AlertCircle className="w-4 h-4" />
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-[10px] font-medium text-slate-500 uppercase tracking-wider">Leave / Holiday</p>
                <p className="text-lg font-bold text-blue-600 mt-0.5">
                  {summary.onLeaveCount} <span className="text-xs font-normal text-slate-400">/ {summary.holidayCount}</span>
                </p>
              </div>
              <div className="w-8 h-8 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center">
                <Calendar className="w-4 h-4" />
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-[10px] font-medium text-slate-500 uppercase tracking-wider">Finalized</p>
                <p className="text-lg font-bold text-purple-600 mt-0.5">
                  {summary.finalizedCount} <span className="text-xs font-normal text-slate-400">/ {summary.totalCount}</span>
                </p>
              </div>
              <div className="w-8 h-8 rounded-lg bg-purple-50 text-purple-600 flex items-center justify-center">
                <Lock className="w-4 h-4" />
              </div>
            </div>
          </AppCard>
        </div>

        {/* ── Attendance Table ─────────────────────────────────────── */}
        <DataTable<DailyAttendanceRecord>
          data={records}
          columns={columns}
          isLoading={loading}
          rowKey={(r, idx) => `att-rec-${r.attendanceRecordID ?? "none"}-${r.employeeID ?? idx}-${idx}`}
          emptyTitle={`No attendance records for ${selectedDate}`}
          emptyDescription="Click 'Process Today' to reconcile biometric punch logs for this date."
        />

        {/* Pagination bar */}
        <div className="flex items-center justify-between px-3 py-2 bg-slate-50 border border-slate-200 rounded-lg text-xs text-slate-500">
          <span>
            Showing {records.length} records for {selectedDate} (Page {pageNumber})
          </span>
          <div className="flex items-center gap-1">
            <SecondaryButton
              size="sm"
              disabled={pageNumber <= 1}
              onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
            >
              Previous
            </SecondaryButton>
            <SecondaryButton
              size="sm"
              disabled={records.length < pageSize}
              onClick={() => setPageNumber((p) => p + 1)}
            >
              Next
            </SecondaryButton>
          </div>
        </div>

        {/* ── Date Range Processing Modal ────────────────────────── */}
        <FormDialog
          open={isRangeModalOpen}
          onOpenChange={setIsRangeModalOpen}
          title="Date Range Attendance Processing"
          description="Reconcile biometric punch logs across a custom date span"
          onSubmit={handleRangeSubmit}
          isSubmitting={isProcessingRange}
          submitLabel={isProcessingRange ? "Processing Range..." : "Run Batch Processing"}
        >
          <div className="space-y-3">
            {rangeModalError && (
              <AppAlert variant="error" title="Error" message={rangeModalError} />
            )}

            <div className="grid grid-cols-2 gap-3">
              <FormField label="Start Date" required>
                <DateInput
                  value={rangeStartDate}
                  onChange={(e) => setRangeStartDate(e.target.value)}
                  required
                />
              </FormField>
              <FormField label="End Date" required>
                <DateInput
                  value={rangeEndDate}
                  onChange={(e) => setRangeEndDate(e.target.value)}
                  required
                />
              </FormField>
            </div>

            <FormField label="Department Filter">
              <SmartSelect
                mode="auto"
                options={departmentFilterOptions}
                value={rangeDepartmentId}
                onValueChange={(val) => setRangeDepartmentId(val || "ALL")}
                placeholder="All Departments"
                searchPlaceholder="Search departments..."
                clearable={false}
                ariaLabel="Department Filter"
              />
            </FormField>

            <div className="pt-1">
              <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
                <input
                  type="checkbox"
                  checked={rangeOverwrite}
                  onChange={(e) => setRangeOverwrite(e.target.checked)}
                  className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                />
                <span>Overwrite unfinalized existing attendance records</span>
              </label>
              <p className="text-[10px] text-slate-400 mt-0.5 ml-5">
                Finalized records are always protected from silent recalculation.
              </p>
            </div>
          </div>
        </FormDialog>

        {/* ── Finalize Attendance Modal ──────────────────────────── */}
        <FormDialog
          open={isFinalizeModalOpen}
          onOpenChange={setIsFinalizeModalOpen}
          title="Finalize Attendance Records"
          description="Lock verified attendance records against accidental changes or recalculation"
          onSubmit={handleFinalizeSubmit}
          isSubmitting={isFinalizing}
          submitLabel={isFinalizing ? "Finalizing..." : "Confirm Finalization"}
        >
          <div className="space-y-3">
            {finalizeModalError && (
              <AppAlert variant="error" title="Error" message={finalizeModalError} />
            )}

            <div className="grid grid-cols-2 gap-3">
              <FormField label="Start Date" required>
                <DateInput
                  value={finalizeStartDate}
                  onChange={(e) => setFinalizeStartDate(e.target.value)}
                  required
                />
              </FormField>
              <FormField label="End Date" required>
                <DateInput
                  value={finalizeEndDate}
                  onChange={(e) => setFinalizeEndDate(e.target.value)}
                  required
                />
              </FormField>
            </div>

            <FormField label="Department">
              <SmartSelect
                mode="auto"
                options={departmentFilterOptions}
                value={finalizeDeptId}
                onValueChange={(val) => setFinalizeDeptId(val || "ALL")}
                placeholder="All Departments"
                searchPlaceholder="Search departments..."
                clearable={false}
                ariaLabel="Department"
              />
            </FormField>

            <div className="p-2.5 rounded-lg bg-emerald-50 border border-emerald-200 text-[11px] text-emerald-900 flex items-start gap-2">
              <ShieldAlert className="w-4 h-4 text-emerald-700 shrink-0 mt-0.5" />
              <div>
                <strong>Audit & Integrity Protection:</strong> Once finalized, records cannot be recalculated or altered during normal daily imports. Any subsequent correction requires an authorized Reopen with recorded justification.
              </div>
            </div>
          </div>
        </FormDialog>

        {/* ── Reopen Finalized Record Modal ───────────────────────── */}
        <FormDialog
          open={isReopenModalOpen && !!reopenTargetRecord}
          onOpenChange={(open) => {
            if (!open) setIsReopenModalOpen(false);
          }}
          title="Reopen Finalized Record"
          description={
            reopenTargetRecord
              ? `Unlock record for ${reopenTargetRecord.employeeName} (${reopenTargetRecord.attendanceDate})`
              : "Unlock record"
          }
          onSubmit={handleReopenSubmit}
          isSubmitting={isReopening}
          submitLabel={isReopening ? "Reopening..." : "Confirm Reopen"}
        >
          <div className="space-y-3">
            {reopenModalError && (
              <AppAlert variant="error" title="Error" message={reopenModalError} />
            )}

            <FormField label="Reopen Reason / Justification" required>
              <TextArea
                rows={3}
                value={reopenReasonInput}
                onChange={(e) => setReopenReasonInput(e.target.value)}
                placeholder="Provide mandatory reason (e.g. Employee punch was delayed due to device network sync failure)..."
                required
              />
            </FormField>
            <p className="text-[10px] text-slate-400">
              This reason is recorded permanently in the system audit trail and linked to your user account.
            </p>
          </div>
        </FormDialog>

        {/* ── Record Details & Biometric Timeline Modal ──────────── */}
        <DetailsDialog
          open={isDetailsModalOpen && !!selectedDetailRecord}
          onOpenChange={(open) => {
            if (!open) setIsDetailsModalOpen(false);
          }}
          title={
            selectedDetailRecord
              ? `Attendance Details: ${selectedDetailRecord.employeeName}`
              : "Attendance Details"
          }
          description={
            selectedDetailRecord
              ? `Date: ${selectedDetailRecord.attendanceDate} • Record #${selectedDetailRecord.recordID || selectedDetailRecord.attendanceRecordID}`
              : ""
          }
          maxWidth="max-w-2xl"
        >
          {selectedDetailRecord && (
            <div className="space-y-4">
              {/* Metric breakdown summary grid */}
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 text-xs">
                <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-200">
                  <span className="text-[10px] text-slate-400 uppercase">Status</span>
                  <div className="mt-1">{renderStatusPill(selectedDetailRecord.attendanceStatus)}</div>
                </div>
                <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-200">
                  <span className="text-[10px] text-slate-400 uppercase">Worked Hours</span>
                  <p className="mt-1 font-bold text-slate-900">{formatMinutes(selectedDetailRecord.workedMinutes)}</p>
                </div>
                <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-200">
                  <span className="text-[10px] text-slate-400 uppercase">Late / Early</span>
                  <p className="mt-1 font-medium text-amber-700">
                    {selectedDetailRecord.lateMinutes}m / {selectedDetailRecord.earlyDepartureMinutes}m
                  </p>
                </div>
                <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-200">
                  <span className="text-[10px] text-slate-400 uppercase">Overtime</span>
                  <p className="mt-1 font-bold text-indigo-600">+{formatMinutes(selectedDetailRecord.overtimeMinutes)}</p>
                </div>
              </div>

              {/* Shift & Schedule card */}
              <div className="p-3 rounded-lg border border-slate-200 bg-white space-y-1.5 text-xs">
                <div className="flex items-center justify-between">
                  <span className="font-semibold text-slate-900 flex items-center gap-1.5">
                    <Clock className="w-3.5 h-3.5 text-blue-600" />
                    Shift Schedule
                  </span>
                  {selectedDetailRecord.isFinalized ? (
                    <span className="text-[10px] font-medium text-purple-700 bg-purple-50 px-2 py-0.5 rounded border border-purple-200">
                      Finalized ({selectedDetailRecord.finalizedBy})
                    </span>
                  ) : (
                    <span className="text-[10px] font-medium text-slate-600 bg-slate-100 px-2 py-0.5 rounded">
                      Unfinalized
                    </span>
                  )}
                </div>
                <div className="grid grid-cols-2 gap-2 pt-1 text-slate-600 text-[11px]">
                  <div>
                    <span className="text-slate-400">Shift Name:</span> {selectedDetailRecord.shiftName || "None"}
                  </div>
                  <div>
                    <span className="text-slate-400">Scheduled:</span> {selectedDetailRecord.scheduledStartTime?.slice(0, 5)} - {selectedDetailRecord.scheduledEndTime?.slice(0, 5)}
                  </div>
                  <div>
                    <span className="text-slate-400">First In:</span> {selectedDetailRecord.firstCheckIn || "No check-in"}
                  </div>
                  <div>
                    <span className="text-slate-400">Last Out:</span> {selectedDetailRecord.lastCheckOut || "No check-out"}
                  </div>
                </div>
              </div>

              {/* Reopen Audit Trail notice if present */}
              {selectedDetailRecord.reopenedDate && (
                <div className="p-2.5 rounded-lg bg-purple-50 border border-purple-200 text-xs text-purple-900 space-y-1">
                  <div className="flex items-center justify-between">
                    <span className="font-semibold">Reopened by {selectedDetailRecord.reopenedBy}</span>
                    <span className="text-[10px] text-purple-600">{formatDisplayDateTime(selectedDetailRecord.reopenedDate)}</span>
                  </div>
                  <p className="text-[11px] italic">&quot;{selectedDetailRecord.reopenReason}&quot;</p>
                </div>
              )}

              {/* Related Biometric Device Punches Timeline */}
              <div>
                <h4 className="text-xs font-semibold text-slate-900 mb-2 flex items-center gap-1.5">
                  <Layers className="w-3.5 h-3.5 text-blue-600" />
                  Related Raw Biometric Punches ({relatedPunches.length})
                </h4>

                {loadingDetails ? (
                  <div className="py-6 text-center text-slate-400 flex flex-col items-center justify-center gap-1">
                    <RefreshCw className="w-4 h-4 animate-spin text-blue-500" />
                    <span className="text-xs">Fetching raw device punches...</span>
                  </div>
                ) : relatedPunches.length === 0 ? (
                  <div className="p-4 rounded-lg border border-dashed border-slate-200 text-center text-xs text-slate-400">
                    No raw biometric punches recorded within this shift window.
                  </div>
                ) : (
                  <div className="overflow-x-auto rounded-lg border border-slate-200">
                    <table className="w-full text-left text-xs border-collapse">
                      <thead className="bg-slate-50 text-[11px] font-semibold text-slate-600 border-b border-slate-200">
                        <tr>
                          <th className="px-3 py-1.5">Punch Time</th>
                          <th className="px-3 py-1.5">Direction</th>
                          <th className="px-3 py-1.5">Device & Location</th>
                          <th className="px-3 py-1.5">Method</th>
                          <th className="px-3 py-1.5">Source ID</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100 font-mono text-[11px]">
                        {relatedPunches.map((p, i) => (
                          <tr
                            key={p.logID != null ? `punch-log-${p.logID}` : `punch-log-index-${i}`}
                            className="hover:bg-slate-50"
                          >
                            <td className="px-3 py-2 font-medium text-slate-900">{formatDisplayDateTime(p.punchTime)}</td>
                            <td className="px-3 py-2">
                              {p.punchType?.toUpperCase() === "IN" ? (
                                <span className="inline-flex items-center gap-0.5 text-[10px] font-semibold px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-700">
                                  <ArrowDownLeft className="w-3 h-3" /> IN
                                </span>
                              ) : (
                                <span className="inline-flex items-center gap-0.5 text-[10px] font-semibold px-2 py-0.5 rounded-full bg-blue-50 text-blue-700">
                                  <ArrowUpRight className="w-3 h-3" /> OUT
                                </span>
                              )}
                            </td>
                            <td className="px-3 py-2 text-slate-700 font-sans">
                              {p.deviceName || p.deviceID || "Terminal"} ({p.location || "Premises"})
                            </td>
                            <td className="px-3 py-2 text-slate-500 font-sans">{p.verificationMethod || "FINGERPRINT"}</td>
                            <td className="px-3 py-2 text-slate-400">{p.sourceRecordID || "—"}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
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

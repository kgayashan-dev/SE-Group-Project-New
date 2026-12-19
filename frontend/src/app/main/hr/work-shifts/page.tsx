"use client";
// Renders the work shifts page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo } from "react";
import {
  Clock,
  Plus,
  Edit2,
  Power,
  Sun,
  Moon,
  Timer,
  AlertTriangle,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import AppAlert from "@/components/feedback/AppAlert";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";

export interface WorkShift {
  shiftID: number;
  shiftCode: string;
  shiftName: string;
  description: string | null;
  startTime: string;
  endTime: string;
  startTimeFormatted: string;
  endTimeFormatted: string;
  breakDurationMinutes: number;
  lateGraceMinutes: number;
  earlyDepartureGraceMinutes: number;
  minimumFullDayMinutes: number | null;
  minimumHalfDayMinutes: number | null;
  isOvernightShift: boolean;
  isMonday: boolean;
  isTuesday: boolean;
  isWednesday: boolean;
  isThursday: boolean;
  isFriday: boolean;
  isSaturday: boolean;
  isSunday: boolean;
  grossMinutes: number;
  netWorkMinutes: number;
  workingDaysSummary: string;
  workingDaysCount: number;
  isActive: boolean;
  createdDate: string;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
}

interface WorkShiftListResponse {
  success: boolean;
  data: Record<string, unknown>[];
  message?: string;
}

// Converts data through normalize work shift into the expected format.
function normalizeWorkShift(shift: Record<string, unknown>): WorkShift {
  return Object.fromEntries(
    Object.entries(shift).map(([key, value]) => [
      key.charAt(0).toLowerCase() + key.slice(1),
      value,
    ]),
  ) as unknown as WorkShift;
}

interface FormState {
  shiftID?: number;
  shiftCode: string;
  shiftName: string;
  description: string;
  startTime: string;
  endTime: string;
  breakDurationMinutes: number;
  lateGraceMinutes: number;
  earlyDepartureGraceMinutes: number;
  minimumFullDayMinutes: number | "";
  minimumHalfDayMinutes: number | "";
  isOvernightShift: boolean;
  isMonday: boolean;
  isTuesday: boolean;
  isWednesday: boolean;
  isThursday: boolean;
  isFriday: boolean;
  isSaturday: boolean;
  isSunday: boolean;
  isActive: boolean;
}

const INITIAL_FORM: FormState = {
  shiftCode: "",
  shiftName: "",
  description: "",
  startTime: "08:30",
  endTime: "17:00",
  breakDurationMinutes: 60,
  lateGraceMinutes: 15,
  earlyDepartureGraceMinutes: 10,
  minimumFullDayMinutes: "",
  minimumHalfDayMinutes: "",
  isOvernightShift: false,
  isMonday: true,
  isTuesday: true,
  isWednesday: true,
  isThursday: true,
  isFriday: true,
  isSaturday: false,
  isSunday: false,
  isActive: true,
};

// Formats data through format minutes for display or further processing.
function formatMinutes(mins: number): string {
  const h = Math.floor(mins / 60);
  const m = mins % 60;
  if (h === 0) return `${m}m`;
  if (m === 0) return `${h}h`;
  return `${h}h ${m}m`;
}

// Calculates the result for compute live durations from the available data.
function computeLiveDurations(startTime: string, endTime: string, isOvernight: boolean, breakMins: number) {
  if (!startTime || !endTime) return { grossMinutes: 0, netMinutes: 0, isValid: false, error: "Select times" };
  const [sh, sm] = startTime.split(":").map(Number);
  const [eh, em] = endTime.split(":").map(Number);

  if (isNaN(sh) || isNaN(sm) || isNaN(eh) || isNaN(em)) {
    return { grossMinutes: 0, netMinutes: 0, isValid: false, error: "Invalid time format" };
  }

  const startTotal = sh * 60 + sm;
  let endTotal = eh * 60 + em;

  if (isOvernight) {
    if (endTotal <= startTotal) {
      endTotal += 24 * 60;
    } else {
      endTotal += 24 * 60;
    }
  } else {
    if (endTotal <= startTotal) {
      return {
        grossMinutes: 0,
        netMinutes: 0,
        isValid: false,
        error: "End time must be after start time (or enable Overnight Shift)",
      };
    }
  }

  const grossMinutes = endTotal - startTotal;
  const netMinutes = Math.max(0, grossMinutes - breakMins);

  if (breakMins >= grossMinutes) {
    return { grossMinutes, netMinutes: 0, isValid: false, error: "Break duration cannot exceed gross shift duration" };
  }

  return { grossMinutes, netMinutes, isValid: true, error: null };
}

// Renders the work shifts page interface and coordinates its data and user interactions.
export default function WorkShiftsPage() {
  const toast = useAppToast();
  const [shifts, setShifts] = useState<WorkShift[]>([]);
  const [loading, setLoading] = useState(true);
  const [searchQuery, setSearchQuery] = useState("");
  const [selectedStatus, setSelectedStatus] = useState<"ALL" | "ACTIVE" | "INACTIVE">("ALL");
  const [selectedType, setSelectedType] = useState<"ALL" | "DAY" | "OVERNIGHT">("ALL");

  const [refreshTrigger, setRefreshTrigger] = useState(0);
  const [isRefreshing, setIsRefreshing] = useState(false);

  // Modal State
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [form, setForm] = useState<FormState>(INITIAL_FORM);
  const [modalError, setModalError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  // Status toggle confirmation
  const [statusModalShift, setStatusModalShift] = useState<WorkShift | null>(null);
  const [isTogglingStatus, setIsTogglingStatus] = useState(false);

  // 1. Fetch Shifts list
  useEffect(() => {
    const controller = new AbortController();

    // Loads the data needed for load shifts.
    async function loadShifts() {
      setLoading(true);

      try {
        const res = await fetch(`${getApiBaseUrl()}/api/WorkShift/GetWorkShiftList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          signal: controller.signal,
          body: JSON.stringify({
            isActive: selectedStatus === "ALL" ? null : selectedStatus === "ACTIVE",
            searchText: searchQuery.trim() || null,
          }),
        });

        const result: WorkShiftListResponse = await res.json();

        if (!res.ok || !result.success) {
          throw new Error(result.message || "Failed to load work shifts.");
        }

        let filtered = Array.isArray(result.data)
          ? result.data.map(normalizeWorkShift)
          : [];

        if (selectedType === "DAY") {
          filtered = filtered.filter((shift) => !shift.isOvernightShift);
        } else if (selectedType === "OVERNIGHT") {
          filtered = filtered.filter((shift) => shift.isOvernightShift);
        }

        setShifts(filtered);
      } catch (err: unknown) {
        if (err instanceof DOMException && err.name === "AbortError") {
          return;
        }

        toast.error(normalizeApiError(err, "Failed to connect to backend server."));
      } finally {
        if (!controller.signal.aborted) {
          setLoading(false);
          setIsRefreshing(false);
        }
      }
    }

    loadShifts();
    return () => controller.abort();
  }, [selectedStatus, selectedType, searchQuery, refreshTrigger]);

  // Handles the refresh workflow.
  const handleRefresh = () => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  };

  // Performs show message for this feature.
  const showMessage = (text: string, type: "success" | "error") => {
    if (type === "success") {
      toast.success(text);
    } else {
      toast.error(text);
    }
  };

  const liveCalc = useMemo(() => {
    return computeLiveDurations(form.startTime, form.endTime, form.isOvernightShift, form.breakDurationMinutes);
  }, [form.startTime, form.endTime, form.isOvernightShift, form.breakDurationMinutes]);

  const stats = useMemo(() => {
    const total = shifts.length;
    const active = shifts.filter((s) => s.isActive).length;
    const dayCount = shifts.filter((s) => s.isActive && !s.isOvernightShift).length;
    const overnightCount = shifts.filter((s) => s.isActive && s.isOvernightShift).length;
    const avgNet =
      shifts.length > 0 ? Math.round(shifts.reduce((acc, s) => acc + s.netWorkMinutes, 0) / shifts.length) : 0;
    return { total, active, dayCount, overnightCount, avgNet };
  }, [shifts]);

  // Opens the create modal and prepares its data.
  const openCreateModal = () => {
    setForm(INITIAL_FORM);
    setModalError(null);
    setIsModalOpen(true);
  };

  // Opens the edit modal and prepares its data.
  const openEditModal = (shift: WorkShift) => {
    setForm({
      shiftID: shift.shiftID,
      shiftCode: shift.shiftCode,
      shiftName: shift.shiftName,
      description: shift.description || "",
      startTime: shift.startTime.substring(0, 5),
      endTime: shift.endTime.substring(0, 5),
      breakDurationMinutes: shift.breakDurationMinutes,
      lateGraceMinutes: shift.lateGraceMinutes,
      earlyDepartureGraceMinutes: shift.earlyDepartureGraceMinutes,
      minimumFullDayMinutes: shift.minimumFullDayMinutes ?? "",
      minimumHalfDayMinutes: shift.minimumHalfDayMinutes ?? "",
      isOvernightShift: shift.isOvernightShift,
      isMonday: shift.isMonday,
      isTuesday: shift.isTuesday,
      isWednesday: shift.isWednesday,
      isThursday: shift.isThursday,
      isFriday: shift.isFriday,
      isSaturday: shift.isSaturday,
      isSunday: shift.isSunday,
      isActive: shift.isActive,
    });
    setModalError(null);
    setIsModalOpen(true);
  };

  // Performs select days preset for this feature.
  const selectDaysPreset = (preset: "WEEKDAYS" | "MON_SAT" | "ALL") => {
    if (preset === "WEEKDAYS") {
      setForm((prev) => ({
        ...prev,
        isMonday: true,
        isTuesday: true,
        isWednesday: true,
        isThursday: true,
        isFriday: true,
        isSaturday: false,
        isSunday: false,
      }));
    } else if (preset === "MON_SAT") {
      setForm((prev) => ({
        ...prev,
        isMonday: true,
        isTuesday: true,
        isWednesday: true,
        isThursday: true,
        isFriday: true,
        isSaturday: true,
        isSunday: false,
      }));
    } else if (preset === "ALL") {
      setForm((prev) => ({
        ...prev,
        isMonday: true,
        isTuesday: true,
        isWednesday: true,
        isThursday: true,
        isFriday: true,
        isSaturday: true,
        isSunday: true,
      }));
    }
  };

  // Handles the save shift workflow.
  const handleSaveShift = async () => {
    setModalError(null);

    if (!form.shiftCode.trim()) {
      setModalError("Shift code is required.");
      return;
    }
    if (!form.shiftName.trim()) {
      setModalError("Shift name is required.");
      return;
    }
    if (!liveCalc.isValid) {
      setModalError(liveCalc.error || "Shift start/end times and break duration are invalid.");
      return;
    }

    const hasAnyDay =
      form.isMonday ||
      form.isTuesday ||
      form.isWednesday ||
      form.isThursday ||
      form.isFriday ||
      form.isSaturday ||
      form.isSunday;

    if (!hasAnyDay) {
      setModalError("Please select at least one applicable working day for this shift.");
      return;
    }

    setIsSubmitting(true);
    try {
      const payload = {
        action: form.shiftID ? "U" : "I",
        shiftID: form.shiftID || null,
        shiftCode: form.shiftCode.trim().toUpperCase(),
        shiftName: form.shiftName.trim(),
        description: form.description.trim() || null,
        startTime: `${form.startTime}:00`,
        endTime: `${form.endTime}:00`,
        breakDurationMinutes: form.breakDurationMinutes,
        lateGraceMinutes: form.lateGraceMinutes,
        earlyDepartureGraceMinutes: form.earlyDepartureGraceMinutes,
        minimumFullDayMinutes: form.minimumFullDayMinutes === "" ? null : Number(form.minimumFullDayMinutes),
        minimumHalfDayMinutes: form.minimumHalfDayMinutes === "" ? null : Number(form.minimumHalfDayMinutes),
        isOvernightShift: form.isOvernightShift,
        isMonday: form.isMonday,
        isTuesday: form.isTuesday,
        isWednesday: form.isWednesday,
        isThursday: form.isThursday,
        isFriday: form.isFriday,
        isSaturday: form.isSaturday,
        isSunday: form.isSunday,
        isActive: form.isActive,
      };

      const res = await fetch(`${getApiBaseUrl()}/api/WorkShift/InsertOrUpdateWorkShift`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (!res.ok) {
        throw new Error(data.message || "Failed to save work shift.");
      }

      setIsModalOpen(false);
      showMessage(data.message || `Work shift ${form.shiftID ? "updated" : "created"} successfully`, "success");
      setRefreshTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      setModalError(normalizeApiError(err, "Failed to save work shift."));
    } finally {
      setIsSubmitting(false);
    }
  };

  // Handles the confirm toggle status workflow.
  const handleConfirmToggleStatus = async () => {
    if (!statusModalShift) return;
    setIsTogglingStatus(true);
    const newStatus = !statusModalShift.isActive;

    try {
      const res = await fetch(`${getApiBaseUrl()}/api/WorkShift/UpdateWorkShiftStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          shiftID: statusModalShift.shiftID,
          isActive: newStatus,
        }),
      });

      const data = await res.json();
      if (!res.ok) {
        throw new Error(data.message || "Failed to update shift status.");
      }

      showMessage(`Work shift ${newStatus ? "activated" : "deactivated"} successfully`, "success");
      setStatusModalShift(null);
      setRefreshTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      toast.error(normalizeApiError(err, "Error updating shift status."));
      setStatusModalShift(null);
    } finally {
      setIsTogglingStatus(false);
    }
  };

  const columns: ColumnDef<WorkShift>[] = [
    {
      key: "shift",
      header: "Shift Code & Name",
      render: (shift) => (
        <div>
          <div className="font-semibold text-slate-900 leading-tight">{shift.shiftName}</div>
          <div className="flex items-center gap-1.5 mt-0.5">
            <span className="font-mono text-[10px] px-1.5 py-0.5 bg-slate-100 text-slate-700 rounded border border-slate-200">
              {shift.shiftCode}
            </span>
            {shift.description && (
              <span className="text-[10px] text-slate-400 truncate max-w-[200px]" title={shift.description}>
                {shift.description}
              </span>
            )}
          </div>
        </div>
      ),
    },
    {
      key: "hours",
      header: "Working Hours",
      render: (shift) => (
        <div>
          <div className="flex items-center gap-1.5 font-medium text-slate-800 text-xs">
            <span>{shift.startTimeFormatted}</span>
            <span className="text-slate-400">→</span>
            <span>{shift.endTimeFormatted}</span>
          </div>
          <div className="mt-0.5">
            {shift.isOvernightShift ? (
              <span className="inline-flex items-center gap-1 text-[10px] font-medium px-1.5 py-0.2 bg-purple-50 text-purple-700 border border-purple-200/60 rounded">
                <Moon className="w-2.5 h-2.5" />
                <span>Overnight</span>
              </span>
            ) : (
              <span className="inline-flex items-center gap-1 text-[10px] font-medium px-1.5 py-0.2 bg-amber-50 text-amber-700 border border-amber-200/60 rounded">
                <Sun className="w-2.5 h-2.5" />
                <span>Daytime</span>
              </span>
            )}
          </div>
        </div>
      ),
    },
    {
      key: "days",
      header: "Schedule Days",
      render: (shift) => (
        <div>
          <div className="flex items-center gap-0.5">
            {[
              { key: "isMonday", label: "M", val: shift.isMonday },
              { key: "isTuesday", label: "T", val: shift.isTuesday },
              { key: "isWednesday", label: "W", val: shift.isWednesday },
              { key: "isThursday", label: "T", val: shift.isThursday },
              { key: "isFriday", label: "F", val: shift.isFriday },
              { key: "isSaturday", label: "S", val: shift.isSaturday },
              { key: "isSunday", label: "S", val: shift.isSunday },
            ].map((d) => (
              <span
                key={`shift-day-${d.key}`}
                className={`w-4 h-4 rounded flex items-center justify-center text-[9.5px] font-bold ${
                  d.val
                    ? "bg-blue-100 text-blue-700 border border-blue-200"
                    : "bg-slate-100 text-slate-300"
                }`}
              >
                {d.label}
              </span>
            ))}
          </div>
          <div className="text-[10px] text-slate-400 mt-0.5">{shift.workingDaysCount} days / week</div>
        </div>
      ),
    },
    {
      key: "durations",
      header: "Durations",
      render: (shift) => (
        <div className="text-xs">
          <div>
            <span className="font-semibold text-slate-800">{formatMinutes(shift.netWorkMinutes)}</span>{" "}
            <span className="text-slate-400">net</span>
          </div>
          <div className="text-[10px] text-slate-400 mt-0.5">
            Gross: {formatMinutes(shift.grossMinutes)} • Break: {shift.breakDurationMinutes}m
          </div>
        </div>
      ),
    },
    {
      key: "grace",
      header: "Grace Periods",
      render: (shift) => (
        <div className="text-xs text-slate-600">
          <div>
            Late: <span className="font-medium text-slate-800">{shift.lateGraceMinutes}m</span>
          </div>
          <div className="mt-0.5">
            Early: <span className="font-medium text-slate-800">{shift.earlyDepartureGraceMinutes}m</span>
          </div>
        </div>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (shift) => <StatusBadge status={shift.isActive} />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (shift) => (
        <div className="inline-flex items-center gap-1">
          <button
            onClick={() => openEditModal(shift)}
            className="p-1 rounded text-slate-600 hover:text-blue-600 hover:bg-slate-100 transition-colors"
            title="Edit Work Shift"
          >
            <Edit2 className="w-3.5 h-3.5" />
          </button>
          <button
            onClick={() => setStatusModalShift(shift)}
            className={`p-1 rounded transition-colors ${
              shift.isActive
                ? "text-slate-400 hover:text-rose-600 hover:bg-rose-50"
                : "text-slate-400 hover:text-emerald-600 hover:bg-emerald-50"
            }`}
            title={shift.isActive ? "Deactivate Shift" : "Activate Shift"}
          >
            <Power className="w-3.5 h-3.5" />
          </button>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.WORK_SHIFTS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Header */}
        <DarkPageHeader
          icon={<Clock className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["Human Resources", "Work Shifts"]}
          pageTitle="Work Shift Management"
          description="Manage working hours, overnight shifts, working days, break durations, and attendance grace rules."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <button
              onClick={openCreateModal}
              className="flex items-center gap-1.5 px-2.5 py-1 bg-blue-600 hover:bg-blue-500 text-white rounded-md text-[11px] font-semibold transition-all shadow-xs cursor-pointer"
            >
              <Plus className="w-3.5 h-3.5" />
              <span>Add Work Shift</span>
            </button>
          }
        />

        {/* Stats Overview */}
        <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 text-xs">
          <div className="bg-white border border-slate-200 rounded-lg p-2.5 shadow-2xs flex items-center gap-2.5">
            <div className="p-1.5 rounded-md bg-blue-50 text-blue-600">
              <Clock className="w-4 h-4" />
            </div>
            <div>
              <div className="text-base font-bold text-slate-800">{stats.total}</div>
              <div className="text-[11px] text-slate-500 font-medium">Total Shifts</div>
            </div>
          </div>

          <div className="bg-white border border-slate-200 rounded-lg p-2.5 shadow-2xs flex items-center gap-2.5">
            <div className="p-1.5 rounded-md bg-amber-50 text-amber-600">
              <Sun className="w-4 h-4" />
            </div>
            <div>
              <div className="text-base font-bold text-slate-800">{stats.dayCount}</div>
              <div className="text-[11px] text-slate-500 font-medium">Active Daytime</div>
            </div>
          </div>

          <div className="bg-white border border-slate-200 rounded-lg p-2.5 shadow-2xs flex items-center gap-2.5">
            <div className="p-1.5 rounded-md bg-purple-50 text-purple-600">
              <Moon className="w-4 h-4" />
            </div>
            <div>
              <div className="text-base font-bold text-slate-800">{stats.overnightCount}</div>
              <div className="text-[11px] text-slate-500 font-medium">Active Overnight</div>
            </div>
          </div>

          <div className="bg-white border border-slate-200 rounded-lg p-2.5 shadow-2xs flex items-center gap-2.5">
            <div className="p-1.5 rounded-md bg-emerald-50 text-emerald-600">
              <Timer className="w-4 h-4" />
            </div>
            <div>
              <div className="text-base font-bold text-slate-800">{formatMinutes(stats.avgNet)}</div>
              <div className="text-[11px] text-slate-500 font-medium">Avg Scheduled Net</div>
            </div>
          </div>
        </div>

        {/* Search & Filters */}
        <PageToolbar
          searchValue={searchQuery}
          onSearchChange={setSearchQuery}
          searchPlaceholder="Search shifts by code, name, or description..."
          count={{ current: shifts.length, total: stats.total }}
          countLabel="shifts"
          filters={
            <div className="flex items-center gap-2">
              <select
                value={selectedStatus}
                onChange={(e) => setSelectedStatus(e.target.value as "ALL" | "ACTIVE" | "INACTIVE")}
                className="h-8 px-2 text-xs bg-white border border-slate-200 rounded-md text-slate-700 focus:outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Statuses</option>
                <option value="ACTIVE">Active Only</option>
                <option value="INACTIVE">Inactive Only</option>
              </select>

              <select
                value={selectedType}
                onChange={(e) => setSelectedType(e.target.value as "ALL" | "DAY" | "OVERNIGHT")}
                className="h-8 px-2 text-xs bg-white border border-slate-200 rounded-md text-slate-700 focus:outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Shift Types</option>
                <option value="DAY">Standard Day Shifts</option>
                <option value="OVERNIGHT">Overnight Shifts</option>
              </select>
            </div>
          }
        />

        {/* Shifts Table */}
        <DataTable
          columns={columns}
          data={shifts}
          rowKey={(shift, i) => (shift.shiftID != null ? `shift-${shift.shiftID}` : `shift-idx-${i}`)}
          isLoading={loading}
          emptyTitle="No work shifts found"
          emptyDescription={
            searchQuery || selectedStatus !== "ALL" || selectedType !== "ALL"
              ? "Try adjusting your search criteria or filter options."
              : "Get started by adding your organization's first work shift."
          }
        />

        {/* Add / Edit Work Shift Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={form.shiftID ? "Edit Work Shift" : "Add New Work Shift"}
          description="Configure schedule hours, working days, and grace policies."
          onSubmit={handleSaveShift}
          isSubmitting={isSubmitting}
          submitLabel={form.shiftID ? "Save Changes" : "Create Shift"}
          maxWidth="max-w-2xl"
        >
          <div className="space-y-3.5">
            {modalError && (
              <AppAlert variant="error" message={modalError} onDismiss={() => setModalError(null)} />
            )}

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Shift Code" required>
                <TextInput
                  required
                  maxLength={50}
                  placeholder="e.g. STD_0830"
                  value={form.shiftCode}
                  onChange={(e) => setForm({ ...form, shiftCode: e.target.value.toUpperCase() })}
                  className="uppercase font-mono"
                />
              </FormField>

              <FormField label="Shift Name" required>
                <TextInput
                  required
                  maxLength={150}
                  placeholder="e.g. Standard Morning Shift"
                  value={form.shiftName}
                  onChange={(e) => setForm({ ...form, shiftName: e.target.value })}
                />
              </FormField>
            </div>

            <FormField label="Description (Optional)">
              <TextInput
                maxLength={500}
                placeholder="Brief remarks or shift coverage notes..."
                value={form.description}
                onChange={(e) => setForm({ ...form, description: e.target.value })}
              />
            </FormField>

            {/* Shift Hours & Overnight Toggle */}
            <div className="bg-slate-50 border border-slate-200 rounded-lg p-3 space-y-2.5">
              <div className="flex items-center justify-between">
                <span className="text-xs font-semibold text-slate-700 flex items-center gap-1.5">
                  <Clock className="w-3.5 h-3.5 text-slate-500" />
                  Shift Timing & Day Cycle
                </span>
                <label className="inline-flex items-center gap-1.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    checked={form.isOvernightShift}
                    onChange={(e) => setForm({ ...form, isOvernightShift: e.target.checked })}
                    className="w-3.5 h-3.5 text-blue-600 rounded border-slate-300 focus:ring-blue-500"
                  />
                  <span className="text-xs font-medium text-purple-700 flex items-center gap-1">
                    <Moon className="w-3 h-3" />
                    Overnight Shift (crosses midnight)
                  </span>
                </label>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-2.5">
                <FormField label="Start Time" required>
                  <TextInput
                    type="time"
                    required
                    value={form.startTime}
                    onChange={(e) => setForm({ ...form, startTime: e.target.value })}
                    className="font-mono"
                  />
                </FormField>

                <FormField label="End Time" required>
                  <TextInput
                    type="time"
                    required
                    value={form.endTime}
                    onChange={(e) => setForm({ ...form, endTime: e.target.value })}
                    className="font-mono"
                  />
                </FormField>

                <FormField label="Break Duration (Mins)">
                  <TextInput
                    type="number"
                    min={0}
                    max={360}
                    value={form.breakDurationMinutes}
                    onChange={(e) =>
                      setForm({ ...form, breakDurationMinutes: Math.max(0, Number(e.target.value)) })
                    }
                  />
                </FormField>
              </div>

              {/* Live Duration Calculation Card */}
              <div
                className={`p-2 rounded-md text-xs flex items-center justify-between border ${
                  liveCalc.isValid
                    ? "bg-blue-50/70 border-blue-200 text-blue-900"
                    : "bg-rose-50 border-rose-200 text-rose-800"
                }`}
              >
                {liveCalc.isValid ? (
                  <>
                    <div className="flex items-center gap-2">
                      <span className="font-semibold">Calculated:</span>
                      <span>Gross: {formatMinutes(liveCalc.grossMinutes)}</span>
                      <span>•</span>
                      <span>Break: {form.breakDurationMinutes}m</span>
                      <span>•</span>
                      <span className="font-bold text-blue-700">Net Work: {formatMinutes(liveCalc.netMinutes)}</span>
                    </div>
                    <span className="text-[11px] text-blue-600 font-medium">
                      {form.isOvernightShift ? "🌙 Next Day End" : "☀️ Same Day"}
                    </span>
                  </>
                ) : (
                  <div className="flex items-center gap-1.5">
                    <AlertTriangle className="w-3.5 h-3.5 text-rose-600 shrink-0" />
                    <span>{liveCalc.error}</span>
                  </div>
                )}
              </div>
            </div>

            {/* Working Days Selector */}
            <div className="space-y-1.5">
              <div className="flex items-center justify-between">
                <label className="text-xs font-semibold text-slate-700">
                  Applicable Working Days <span className="text-rose-500">*</span>
                </label>
                <div className="flex items-center gap-1.5 text-[11px]">
                  <button
                    type="button"
                    onClick={() => selectDaysPreset("WEEKDAYS")}
                    className="px-2 py-0.5 rounded bg-slate-100 hover:bg-slate-200 text-slate-700 transition-colors"
                  >
                    Mon–Fri
                  </button>
                  <button
                    type="button"
                    onClick={() => selectDaysPreset("MON_SAT")}
                    className="px-2 py-0.5 rounded bg-slate-100 hover:bg-slate-200 text-slate-700 transition-colors"
                  >
                    Mon–Sat
                  </button>
                  <button
                    type="button"
                    onClick={() => selectDaysPreset("ALL")}
                    className="px-2 py-0.5 rounded bg-slate-100 hover:bg-slate-200 text-slate-700 transition-colors"
                  >
                    All 7
                  </button>
                </div>
              </div>

              <div className="grid grid-cols-7 gap-1">
                {[
                  { key: "isMonday", label: "Mon" },
                  { key: "isTuesday", label: "Tue" },
                  { key: "isWednesday", label: "Wed" },
                  { key: "isThursday", label: "Thu" },
                  { key: "isFriday", label: "Fri" },
                  { key: "isSaturday", label: "Sat" },
                  { key: "isSunday", label: "Sun" },
                ].map((d) => {
                  const isSelected = form[d.key as keyof FormState] as boolean;
                  return (
                    <button
                      key={d.key}
                      type="button"
                      onClick={() => setForm({ ...form, [d.key]: !isSelected })}
                      className={`py-1.5 rounded-md text-xs font-medium border flex flex-col items-center justify-center transition-all ${
                        isSelected
                          ? "bg-blue-600 text-white border-blue-700 shadow-2xs"
                          : "bg-white text-slate-600 border-slate-200 hover:bg-slate-50"
                      }`}
                    >
                      <span>{d.label}</span>
                      <span className="text-[10px] mt-0.5 opacity-80">{isSelected ? "✓" : "—"}</span>
                    </button>
                  );
                })}
              </div>
            </div>

            {/* Grace Periods & Minimum Attendance Hours */}
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div className="p-2.5 bg-slate-50 border border-slate-200 rounded-lg space-y-2">
                <span className="text-xs font-semibold text-slate-700 block">Attendance Grace Periods</span>
                <div className="grid grid-cols-2 gap-2">
                  <FormField label="Late Grace (Mins)">
                    <TextInput
                      type="number"
                      min={0}
                      max={180}
                      value={form.lateGraceMinutes}
                      onChange={(e) =>
                        setForm({ ...form, lateGraceMinutes: Math.max(0, Number(e.target.value)) })
                      }
                    />
                  </FormField>
                  <FormField label="Early Dept Grace (Mins)">
                    <TextInput
                      type="number"
                      min={0}
                      max={180}
                      value={form.earlyDepartureGraceMinutes}
                      onChange={(e) =>
                        setForm({
                          ...form,
                          earlyDepartureGraceMinutes: Math.max(0, Number(e.target.value)),
                        })
                      }
                    />
                  </FormField>
                </div>
              </div>

              <div className="p-2.5 bg-slate-50 border border-slate-200 rounded-lg space-y-2">
                <span className="text-xs font-semibold text-slate-700 block">Minimum Day Thresholds</span>
                <div className="grid grid-cols-2 gap-2">
                  <FormField label="Full Day (Mins)">
                    <TextInput
                      type="number"
                      min={0}
                      placeholder={liveCalc.isValid ? String(liveCalc.netMinutes) : "e.g. 480"}
                      value={form.minimumFullDayMinutes}
                      onChange={(e) =>
                        setForm({
                          ...form,
                          minimumFullDayMinutes: e.target.value === "" ? "" : Number(e.target.value),
                        })
                      }
                    />
                  </FormField>
                  <FormField label="Half Day (Mins)">
                    <TextInput
                      type="number"
                      min={0}
                      placeholder={
                        liveCalc.isValid ? String(Math.round(liveCalc.netMinutes / 2)) : "e.g. 240"
                      }
                      value={form.minimumHalfDayMinutes}
                      onChange={(e) =>
                        setForm({
                          ...form,
                          minimumHalfDayMinutes: e.target.value === "" ? "" : Number(e.target.value),
                        })
                      }
                    />
                  </FormField>
                </div>
              </div>
            </div>

            {/* Active Status */}
            <div className="flex items-center gap-2 pt-1">
              <input
                type="checkbox"
                id="isActiveShift"
                checked={form.isActive}
                onChange={(e) => setForm({ ...form, isActive: e.target.checked })}
                className="w-3.5 h-3.5 text-blue-600 rounded border-slate-300 focus:ring-blue-500 cursor-pointer"
              />
              <label htmlFor="isActiveShift" className="text-xs font-medium text-slate-700 cursor-pointer select-none">
                Work shift is Active and available for employee roster assignment
              </label>
            </div>
          </div>
        </FormDialog>

        {/* Status Toggle Confirmation Modal */}
        <ConfirmDialog
          open={Boolean(statusModalShift)}
          onOpenChange={(open) => !open && setStatusModalShift(null)}
          title={statusModalShift?.isActive ? "Deactivate Work Shift?" : "Activate Work Shift?"}
          message={
            <span>
              {statusModalShift?.isActive
                ? `Deactivating "${statusModalShift?.shiftName}" (${statusModalShift?.shiftCode}) will prevent it from being assigned to employees in future rosters. Existing assignments remain preserved.`
                : `Activating "${statusModalShift?.shiftName}" (${statusModalShift?.shiftCode}) makes it immediately selectable for employee attendance and roster schedules.`}
            </span>
          }
          confirmLabel={statusModalShift?.isActive ? "Deactivate Shift" : "Activate Shift"}
          variant={statusModalShift?.isActive ? "danger" : "primary"}
          isLoading={isTogglingStatus}
          onConfirm={handleConfirmToggleStatus}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

"use client";
import { formatDisplayDate, formatDisplayTime } from "@/utils/datetime";
// Renders the my corrections page and coordinates its data-loading and user actions.

import React, { useState, useEffect, useCallback, useRef } from "react";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import StatusBadge from "@/components/feedback/StatusBadge";
import AppAlert from "@/components/feedback/AppAlert";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import FormField from "@/components/forms/FormField";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton, DangerButton } from "@/components/ui/button";
import { ACCESS_ID } from "@/utils/access";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import {
  normalizeCorrectableAttendancePayload,
  normalizeCorrectionRequestsPayload,
  NormalizedCorrectableAttendanceRecord,
  NormalizedCorrectionRequestItem,
} from "@/utils/attendanceCorrectionMappers";
import {
  FileEdit,
  Calendar,
  CheckCircle2,
  Plus,
  Info,
  RefreshCw,
} from "lucide-react";

type CorrectableAttendanceRecord = NormalizedCorrectableAttendanceRecord;
type AttendanceCorrectionRequestItem = NormalizedCorrectionRequestItem;

const REASON_CODES = [
  { code: "MISSED_PUNCH", label: "Missed Punch / Forgot to Scan" },
  { code: "BIOMETRIC_DEVICE_ERROR", label: "Biometric Device Hardware / Connection Error" },
  { code: "OUT_OF_OFFICE_DUTY", label: "Official Work Duty / Offsite Assignment" },
  { code: "FORGOT_BADGE", label: "Forgot Badge / Temporary Credential Issue" },
  { code: "INCORRECT_LOG", label: "Incorrect Punch Direction / Log Discrepancy" },
  { code: "OTHER", label: "Other Business Reason" },
];

// Renders the my attendance corrections page interface and coordinates its data and user interactions.
export default function MyAttendanceCorrectionsPage() {
  const [activeTab, setActiveTab] = useState<"CORRECTABLE" | "REQUESTS">("CORRECTABLE");
  const [isRefreshing, setIsRefreshing] = useState(false);
  const toast = useAppToast();
  const toastRef = useRef(toast);
  useEffect(() => {
    toastRef.current = toast;
  }, [toast]);
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toastRef.current.error(msg);
  }, []);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toastRef.current.success(msg);
  }, []);

  const [loadError, setLoadError] = useState<string | null>(null);
  const [loadWarning, setLoadWarning] = useState<string | null>(null);

  // Filters for Correctable Records
  const [startDate, setStartDate] = useState<string>(() => {
    const d = new Date();
    d.setDate(d.getDate() - 30);
    return d.toISOString().split("T")[0];
  });
  const [endDate, setEndDate] = useState<string>(() => {
    return new Date().toISOString().split("T")[0];
  });
  const [correctableRecords, setCorrectableRecords] = useState<CorrectableAttendanceRecord[]>([]);
  const [loadingCorrectable, setLoadingCorrectable] = useState(false);

  // Filters for My Requests
  const [requestStatusFilter, setRequestStatusFilter] = useState<string>("ALL");
  const [myRequests, setMyRequests] = useState<AttendanceCorrectionRequestItem[]>([]);
  const [loadingRequests, setLoadingRequests] = useState(false);
  const [requestPage, setRequestPage] = useState(1);
  const [totalRequestCount, setTotalRequestCount] = useState(0);

  // Modals
  const [selectedRecordForCorrection, setSelectedRecordForCorrection] = useState<CorrectableAttendanceRecord | null>(null);
  const [correctionType, setCorrectionType] = useState<"CHECK_IN" | "CHECK_OUT" | "CHECK_IN_AND_OUT" | "MISSING_CHECK_IN" | "MISSING_CHECK_OUT" | "ATTENDANCE_STATUS">("CHECK_IN_AND_OUT");
  const [requestedCheckInTime, setRequestedCheckInTime] = useState("");
  const [requestedCheckOutTime, setRequestedCheckOutTime] = useState("");
  const [requestedStatus, setRequestedStatus] = useState("PRESENT");
  const [reasonCode, setReasonCode] = useState("MISSED_PUNCH");
  const [employeeReason, setEmployeeReason] = useState("");
  const [isSubmitting, setIsSubmitting] = useState(false);

  // Cancellation Modal
  const [cancelTargetRequest, setCancelTargetRequest] = useState<AttendanceCorrectionRequestItem | null>(null);
  const [cancelReason, setCancelReason] = useState("");
  const [isCancelling, setIsCancelling] = useState(false);

  // Resubmit Modal
  const [resubmitTargetRequest, setResubmitTargetRequest] = useState<AttendanceCorrectionRequestItem | null>(null);
  const [resubmitReason, setResubmitReason] = useState("");
  const [isResubmitting, setIsResubmitting] = useState(false);

  // Details Modal
  const [viewDetailsRequest, setViewDetailsRequest] = useState<AttendanceCorrectionRequestItem | null>(null);
  const [refreshTrigger, setRefreshTrigger] = useState(0);

  useEffect(() => {
    let ignore = false;

    if (activeTab === "CORRECTABLE") {
      // Loads the data needed for load correctable.
      async function loadCorrectable() {
        try {
          setLoadingCorrectable(true);
          setLoadError(null);
          setLoadWarning(null);
          const baseUrl = await getApiBaseUrl();
          const params = new URLSearchParams();
          if (startDate) params.append("startDate", startDate);
          if (endDate) params.append("endDate", endDate);

          const res = await fetch(`${baseUrl}/api/AttendanceCorrection/GetMyCorrectableAttendance?${params.toString()}`, {
            method: "GET",
            headers: getAuthHeaders(),
            credentials: "include",
          });

          if (!res.ok) {
            let msg = `Failed to load attendance records (${res.status}).`;
            try {
              const errJson = await res.json();
              if (errJson.message) msg = errJson.message;
            } catch {
              // fallback
            }
            throw new Error(msg);
          }

          const json = await res.json().catch(() => null);
          const normalized = normalizeCorrectableAttendancePayload(json);
          if (!ignore) {
            if (normalized.errorMessage && normalized.records.length === 0) {
              setCorrectableRecords([]);
              setLoadError(normalized.errorMessage);
            } else {
              setCorrectableRecords(normalized.records);
              setLoadError(null);
              if (normalized.malformedCount > 0 && normalized.errorMessage) {
                setLoadWarning(normalized.errorMessage);
              }
            }
          }
        } catch (err: unknown) {
          if (!ignore) {
            const msg = normalizeApiError(err, "Error loading correctable attendance.");
            setCorrectableRecords([]);
            setLoadError(msg);
            setErrorMsg(msg);
          }
        } finally {
          if (!ignore) {
            setLoadingCorrectable(false);
            setIsRefreshing(false);
          }
        }
      }

      loadCorrectable();
    } else {
      // Loads the data needed for load requests.
      async function loadRequests() {
        try {
          setLoadingRequests(true);
          setLoadError(null);
          setLoadWarning(null);
          const baseUrl = await getApiBaseUrl();
          const params = new URLSearchParams();
          if (requestStatusFilter !== "ALL") params.append("statusFilter", requestStatusFilter);
          params.append("pageNumber", requestPage.toString());
          params.append("pageSize", "20");

          const res = await fetch(`${baseUrl}/api/AttendanceCorrection/GetMyAttendanceCorrectionRequests?${params.toString()}`, {
            method: "GET",
            headers: getAuthHeaders(),
            credentials: "include",
          });

          if (!res.ok) {
            let msg = `Failed to load requests (${res.status}).`;
            try {
              const errJson = await res.json();
              if (errJson.message) msg = errJson.message;
            } catch {
              // fallback
            }
            throw new Error(msg);
          }

          const json = await res.json().catch(() => null);
          const normalized = normalizeCorrectionRequestsPayload(json);
          if (!ignore) {
            if (normalized.errorMessage) {
              setMyRequests([]);
              setTotalRequestCount(0);
              setLoadError(normalized.errorMessage);
            } else {
              setMyRequests(normalized.requests);
              setTotalRequestCount(normalized.totalCount);
              setLoadError(null);
            }
          }
        } catch (err: unknown) {
          if (!ignore) {
            const msg = normalizeApiError(err, "Error loading correction requests.");
            setMyRequests([]);
            setLoadError(msg);
            setErrorMsg(msg);
          }
        } finally {
          if (!ignore) {
            setLoadingRequests(false);
            setIsRefreshing(false);
          }
        }
      }

      loadRequests();
    }

    return () => {
      ignore = true;
    };
  }, [activeTab, startDate, endDate, requestStatusFilter, requestPage, refreshTrigger]);

  // Handles the refresh workflow.
  const handleRefresh = () => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  };

  // Opens the correction modal and prepares its data.
  const openCorrectionModal = (record: CorrectableAttendanceRecord) => {
    setSelectedRecordForCorrection(record);
    setCorrectionType("CHECK_IN_AND_OUT");
    setReasonCode("MISSED_PUNCH");
    setEmployeeReason("");

    if (record.firstCheckIn) {
      const dt = new Date(record.firstCheckIn);
      setRequestedCheckInTime(dt.toTimeString().slice(0, 5));
    } else if (record.shiftStartTime) {
      setRequestedCheckInTime(record.shiftStartTime.slice(0, 5));
    } else {
      setRequestedCheckInTime("08:30");
    }

    if (record.lastCheckOut) {
      const dt = new Date(record.lastCheckOut);
      setRequestedCheckOutTime(dt.toTimeString().slice(0, 5));
    } else if (record.shiftEndTime) {
      setRequestedCheckOutTime(record.shiftEndTime.slice(0, 5));
    } else {
      setRequestedCheckOutTime("17:00");
    }

    setRequestedStatus(record.attendanceStatus || "PRESENT");
  };

  // Handles the create correction workflow.
  const handleCreateCorrection = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedRecordForCorrection) return;

    if (!employeeReason.trim()) {
      setErrorMsg("Please provide an explanation for the correction.");
      return;
    }

    try {
      setIsSubmitting(true);
      setErrorMsg(null);
      const baseUrl = await getApiBaseUrl();

      const datePart = selectedRecordForCorrection.attendanceDate.split("T")[0];
      let reqCheckIn: string | null = null;
      let reqCheckOut: string | null = null;

      if (correctionType === "CHECK_IN" || correctionType === "MISSING_CHECK_IN" || correctionType === "CHECK_IN_AND_OUT") {
        reqCheckIn = `${datePart}T${requestedCheckInTime}:00`;
      }
      if (correctionType === "CHECK_OUT" || correctionType === "MISSING_CHECK_OUT" || correctionType === "CHECK_IN_AND_OUT") {
        reqCheckOut = `${datePart}T${requestedCheckOutTime}:00`;
      }

      const payload = {
        attendanceRecordID: selectedRecordForCorrection.attendanceRecordID,
        correctionType,
        requestedCheckIn: reqCheckIn,
        requestedCheckOut: reqCheckOut,
        requestedAttendanceStatus: correctionType === "ATTENDANCE_STATUS" ? requestedStatus : null,
        reasonCode,
        employeeReason: employeeReason.trim(),
      };

      const res = await fetch(`${baseUrl}/api/AttendanceCorrection/CreateAttendanceCorrectionRequest`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to submit correction request.");
      }

      setSuccessMsg(json.message || "Attendance correction request submitted successfully.");
      setSelectedRecordForCorrection(null);
      setRefreshTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error submitting correction."));
    } finally {
      setIsSubmitting(false);
    }
  };

  // Handles the cancel request workflow.
  const handleCancelRequest = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!cancelTargetRequest) return;
    if (!cancelReason.trim()) {
      setErrorMsg("Please state a cancellation reason.");
      return;
    }

    try {
      setIsCancelling(true);
      setErrorMsg(null);
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/AttendanceCorrection/CancelAttendanceCorrectionRequest`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          attendanceCorrectionID: cancelTargetRequest.attendanceCorrectionID,
          cancellationReason: cancelReason.trim(),
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to cancel request.");
      }

      setSuccessMsg(json.message || "Attendance correction request cancelled successfully.");
      setCancelTargetRequest(null);
      setCancelReason("");
      setRefreshTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error cancelling request."));
    } finally {
      setIsCancelling(false);
    }
  };

  // Handles the resubmit workflow.
  const handleResubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!resubmitTargetRequest) return;
    if (!resubmitReason.trim()) {
      setErrorMsg("Please explain your updates for resubmission.");
      return;
    }

    try {
      setIsResubmitting(true);
      setErrorMsg(null);
      const baseUrl = await getApiBaseUrl();
      const datePart = resubmitTargetRequest.attendanceDate.split("T")[0];

      let reqCheckIn = resubmitTargetRequest.requestedCheckIn;
      let reqCheckOut = resubmitTargetRequest.requestedCheckOut;

      if (requestedCheckInTime) {
        reqCheckIn = `${datePart}T${requestedCheckInTime}:00`;
      }
      if (requestedCheckOutTime) {
        reqCheckOut = `${datePart}T${requestedCheckOutTime}:00`;
      }

      const payload = {
        attendanceCorrectionID: resubmitTargetRequest.attendanceCorrectionID,
        correctionType: resubmitTargetRequest.correctionType,
        requestedCheckIn: reqCheckIn,
        requestedCheckOut: reqCheckOut,
        requestedAttendanceStatus: resubmitTargetRequest.requestedAttendanceStatus,
        reasonCode: resubmitTargetRequest.reasonCode,
        employeeReason: resubmitReason.trim(),
      };

      const res = await fetch(`${baseUrl}/api/AttendanceCorrection/ResubmitAttendanceCorrectionRequest`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || "Failed to resubmit request.");
      }

      setSuccessMsg(json.message || "Attendance correction request resubmitted successfully.");
      setResubmitTargetRequest(null);
      setResubmitReason("");
      setRefreshTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error resubmitting request."));
    } finally {
      setIsResubmitting(false);
    }
  };

  // Formats data through format time for display or further processing.
  const formatTime = (iso: string | null) => {
    if (!iso) return "—";
    try {
      return formatDisplayTime(iso, { includeSeconds: false });
    } catch {
      return iso;
    }
  };

  // Formats data through format date for display or further processing.
  const formatDate = (iso: string | null) => {
    if (!iso) return "—";
    try {
      const dateOnly = iso.slice(0, 10);
      const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(dateOnly);
      const parsed = match
        ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]))
        : new Date(iso);
      if (Number.isNaN(parsed.getTime())) return iso;
      return formatDisplayDate(iso);
    } catch {
      return iso;
    }
  };

  const correctableColumns: ColumnDef<CorrectableAttendanceRecord>[] = [
    {
      key: "attendanceDate",
      header: "Attendance Date",
      render: (r) => (
        <span className="font-medium text-slate-900 whitespace-nowrap">
          {formatDate(r.attendanceDate)}
        </span>
      ),
    },
    {
      key: "shift",
      header: "Shift Info",
      render: (r) => (
        <div className="whitespace-nowrap">
          <span className="font-semibold text-slate-700 leading-tight block">
            {r.shiftCode ? (r.shiftName ? `${r.shiftCode} - ${r.shiftName}` : r.shiftCode) : r.shiftName || "Unassigned"}
          </span>
          {r.shiftStartTime && (
            <span className="text-[10px] text-slate-400 block">
              {r.shiftStartTime.slice(0, 5)} - {r.shiftEndTime ? r.shiftEndTime.slice(0, 5) : ""}
            </span>
          )}
        </div>
      ),
    },
    {
      key: "firstCheckIn",
      header: "First In",
      render: (r) => (
        <span className="font-mono text-[11px] text-slate-800 whitespace-nowrap">
          {formatTime(r.firstCheckIn)}
        </span>
      ),
    },
    {
      key: "lastCheckOut",
      header: "Last Out",
      render: (r) => (
        <span className="font-mono text-[11px] text-slate-800 whitespace-nowrap">
          {formatTime(r.lastCheckOut)}
        </span>
      ),
    },
    {
      key: "workedMinutes",
      header: "Worked (Mins)",
      render: (r) => (
        <span className="font-mono text-[11px] whitespace-nowrap">
          {r.workedMinutes}m
          {r.overtimeMinutes > 0 && (
            <span className="text-emerald-600 text-[10px] ml-1">+{r.overtimeMinutes}m OT</span>
          )}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (r) => <StatusBadge status={r.attendanceStatus} size="sm" />,
    },
    {
      key: "eligibility",
      header: "Correction Eligibility",
      render: (r) => (
        r.isEligibleForCorrection ? (
          <span className="inline-flex items-center gap-1 text-[11px] font-medium text-emerald-700 whitespace-nowrap">
            <CheckCircle2 className="w-3.5 h-3.5 text-emerald-600" />
            Correctable
          </span>
        ) : (
          <span className="inline-flex items-center gap-1 text-[11px] font-medium text-amber-700" title={r.ineligibilityReason || ""}>
            <Info className="w-3.5 h-3.5 text-amber-600 shrink-0" />
            <span className="truncate max-w-[200px]">{r.ineligibilityReason || "Ineligible"}</span>
          </span>
        )
      ),
    },
    {
      key: "action",
      header: "Action",
      align: "right",
      render: (r) => (
        <div className="flex items-center justify-end whitespace-nowrap">
          {r.isEligibleForCorrection ? (
            <PrimaryButton
              size="sm"
              onClick={() => openCorrectionModal(r)}
              className="text-[11px] h-7 px-2"
            >
              <Plus className="w-3 h-3 mr-1" />
              Request Correction
            </PrimaryButton>
          ) : r.activeRequestNumber ? (
            <SecondaryButton
              size="sm"
              onClick={() => setActiveTab("REQUESTS")}
              className="text-[11px] h-7 px-2"
            >
              View #{r.activeRequestNumber}
            </SecondaryButton>
          ) : (
            <span className="text-[10px] text-slate-500">
              {r.isFinalized ? "Finalized" : r.isLockedPeriod ? "Period Locked" : "Unavailable"}
            </span>
          )}
        </div>
      ),
    },
  ];

  const requestColumns: ColumnDef<AttendanceCorrectionRequestItem>[] = [
    {
      key: "correctionRequestNumber",
      header: "Request #",
      render: (req) => (
        <span className="font-mono font-semibold text-blue-700 whitespace-nowrap">
          {req.correctionRequestNumber}
        </span>
      ),
    },
    {
      key: "attendanceDate",
      header: "Attendance Date",
      render: (req) => (
        <span className="font-medium text-slate-900 whitespace-nowrap">
          {formatDate(req.attendanceDate)}
        </span>
      ),
    },
    {
      key: "correctionType",
      header: "Correction Type",
      render: (req) => (
        <span className="font-medium text-slate-700 whitespace-nowrap">{req.correctionType}</span>
      ),
    },
    {
      key: "originalCheckInOut",
      header: "Original Check In/Out",
      render: (req) => (
        <span className="font-mono text-[11px] text-slate-500 whitespace-nowrap">
          {formatTime(req.originalCheckIn)} → {formatTime(req.originalCheckOut)}
        </span>
      ),
    },
    {
      key: "requestedCheckInOut",
      header: "Requested Check In/Out",
      render: (req) => (
        <span className="font-mono text-[11px] font-semibold text-slate-900 whitespace-nowrap">
          {formatTime(req.requestedCheckIn)} → {formatTime(req.requestedCheckOut)}
        </span>
      ),
    },
    {
      key: "reasonCode",
      header: "Reason Code",
      render: (req) => (
        <span className="text-[11px] text-slate-600 whitespace-nowrap">{req.reasonCode}</span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (req) => <StatusBadge status={req.correctionStatus} dot size="sm" />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (req) => (
        <div className="flex items-center justify-end gap-1.5 whitespace-nowrap">
          <SecondaryButton
            size="sm"
            onClick={() => setViewDetailsRequest(req)}
            className="text-[11px] h-7 px-2"
          >
            Details
          </SecondaryButton>
          {req.correctionStatus.startsWith("PENDING") && (
            <DangerButton
              size="sm"
              onClick={() => setCancelTargetRequest(req)}
              className="text-[11px] h-7 px-2"
            >
              Cancel
            </DangerButton>
          )}
          {req.correctionStatus === "RETURNED" && (
            <PrimaryButton
              size="sm"
              onClick={() => {
                setResubmitTargetRequest(req);
                if (req.requestedCheckIn) setRequestedCheckInTime(new Date(req.requestedCheckIn).toTimeString().slice(0, 5));
                if (req.requestedCheckOut) setRequestedCheckOutTime(new Date(req.requestedCheckOut).toTimeString().slice(0, 5));
              }}
              className="text-[11px] h-7 px-2 bg-amber-600 hover:bg-amber-700"
            >
              Resubmit
            </PrimaryButton>
          )}
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.MY_ATTENDANCE_CORRECTIONS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<FileEdit className="w-4 h-4" />}
          breadcrumbs={["Attendance", "My Corrections"]}
          pageTitle="My Attendance Corrections"
          description="Request corrections for missed punches, biometric issues, or duty travel, and track workflow approvals."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <div className="flex items-center gap-2">
              <SecondaryButton
                onClick={() => setActiveTab("CORRECTABLE")}
                className={`text-xs h-8 ${
                  activeTab === "CORRECTABLE"
                    ? "bg-blue-600 text-white hover:bg-blue-700 border-blue-600"
                    : ""
                }`}
              >
                Correct Attendance
              </SecondaryButton>
              <SecondaryButton
                onClick={() => setActiveTab("REQUESTS")}
                className={`text-xs h-8 ${
                  activeTab === "REQUESTS"
                    ? "bg-blue-600 text-white hover:bg-blue-700 border-blue-600"
                    : ""
                }`}
              >
                My Requests ({totalRequestCount})
              </SecondaryButton>
            </div>
          }
        />

        {loadError && (
          <AppAlert
            variant="error"
            title="Unable to Load Attendance Corrections"
            message={
              <div className="flex flex-wrap items-center justify-between gap-3">
                <span>{loadError}</span>
                <SecondaryButton onClick={handleRefresh} className="bg-white">
                  <RefreshCw className="w-3.5 h-3.5" />
                  Retry
                </SecondaryButton>
              </div>
            }
          />
        )}

        {!loadError && loadWarning && (
          <AppAlert
            variant="warning"
            title="Incomplete Attendance Records Excluded"
            message={loadWarning}
          />
        )}

        {/* TAB 1: CORRECTABLE ATTENDANCE */}
        {activeTab === "CORRECTABLE" && (
          <div className="space-y-2.5">
            {/* Groups related information and controls into a visual section. */}
            <AppCard className="p-3">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex flex-wrap items-center gap-3">
                  <div className="flex items-center gap-2">
                    <Calendar className="w-3.5 h-3.5 text-slate-500" />
                    <span className="text-xs font-medium text-slate-600">From:</span>
                    <input
                      type="date"
                      value={startDate}
                      onChange={(e) => setStartDate(e.target.value)}
                      className="text-xs border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none"
                    />
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="text-xs font-medium text-slate-600">To:</span>
                    <input
                      type="date"
                      value={endDate}
                      onChange={(e) => setEndDate(e.target.value)}
                      className="text-xs border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none"
                    />
                  </div>
                  <SecondaryButton
                    size="sm"
                    onClick={handleRefresh}
                    className="text-xs h-8"
                  >
                    Filter Records
                  </SecondaryButton>
                </div>
                <div className="text-xs text-slate-500">
                  Found <span className="font-semibold text-slate-800">{correctableRecords.length}</span> attendance days
                </div>
              </div>
            </AppCard>

            {/* Displays the current records with the configured columns, loading state, and row actions. */}
            <DataTable<CorrectableAttendanceRecord>
              data={correctableRecords}
              columns={correctableColumns}
              isLoading={loadingCorrectable}
              rowKey={(r, idx) => `my-corr-rec-${r.attendanceRecordID ?? idx}-${r.attendanceDate ?? idx}-${idx}`}
              emptyTitle="No Attendance Records"
              emptyDescription="No attendance records found within this date range."
            />
          </div>
        )}

        {/* TAB 2: MY REQUESTS */}
        {activeTab === "REQUESTS" && (
          <div className="space-y-2.5">
            {/* Groups related information and controls into a visual section. */}
            <AppCard className="p-3">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-2">
                  <span className="text-xs font-medium text-slate-600">Status:</span>
                  <select
                    value={requestStatusFilter}
                    onChange={(e) => {
                      setRequestStatusFilter(e.target.value);
                      setRequestPage(1);
                    }}
                    className="text-xs border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none bg-white text-slate-800"
                  >
                    <option value="ALL">All Statuses</option>
                    <option value="PENDING">Pending (All)</option>
                    <option value="PENDING_MANAGER">Pending Manager</option>
                    <option value="PENDING_HR">Pending HR</option>
                    <option value="APPROVED">Approved</option>
                    <option value="RETURNED">Returned for Clarification</option>
                    <option value="REJECTED">Rejected</option>
                    <option value="CANCELLED">Cancelled</option>
                  </select>
                </div>
                <div className="text-xs text-slate-500">
                  Total Requests: <span className="font-semibold text-slate-800">{totalRequestCount}</span>
                </div>
              </div>
            </AppCard>

            {/* Displays the current records with the configured columns, loading state, and row actions. */}
            <DataTable<AttendanceCorrectionRequestItem>
              data={myRequests}
              columns={requestColumns}
              isLoading={loadingRequests}
              rowKey={(req, idx) => `my-corr-req-${req.attendanceCorrectionID ?? idx}-${idx}`}
              emptyTitle="No Correction Requests"
              emptyDescription="No correction requests found matching filter."
            />
          </div>
        )}

        {/* MODAL: CREATE ATTENDANCE CORRECTION REQUEST */}
        <FormDialog
          open={!!selectedRecordForCorrection}
          onOpenChange={(open) => {
            if (!open) setSelectedRecordForCorrection(null);
          }}
          title={
            selectedRecordForCorrection
              ? `Request Attendance Correction (${formatDate(selectedRecordForCorrection.attendanceDate)})`
              : "Request Attendance Correction"
          }
          onSubmit={handleCreateCorrection}
          isSubmitting={isSubmitting}
          submitLabel={isSubmitting ? "Submitting..." : "Submit Request"}
        >
          {selectedRecordForCorrection && (
            <div className="space-y-3.5 text-xs">
              {/* Shift & Existing Punches Summary */}
              <div className="p-2.5 bg-slate-50 rounded-lg border border-slate-200 grid grid-cols-2 gap-2 text-[11px]">
                <div>
                  <span className="text-slate-400 block">Shift:</span>
                  <span className="font-semibold text-slate-800">{selectedRecordForCorrection.shiftName || "Standard Shift"}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Current Status:</span>
                  <span className="font-semibold text-slate-800">{selectedRecordForCorrection.attendanceStatus}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Original Check In:</span>
                  <span className="font-mono text-slate-700">{formatTime(selectedRecordForCorrection.firstCheckIn)}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Original Check Out:</span>
                  <span className="font-mono text-slate-700">{formatTime(selectedRecordForCorrection.lastCheckOut)}</span>
                </div>
              </div>

              {/* Correction Type */}
              <FormField label="Correction Type" required>
                <select
                  value={correctionType}
                  onChange={(e) =>
                    setCorrectionType(
                      e.target.value as "CHECK_IN" | "CHECK_OUT" | "CHECK_IN_AND_OUT" | "MISSING_CHECK_IN" | "MISSING_CHECK_OUT" | "ATTENDANCE_STATUS"
                    )
                  }
                  className="w-full border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none bg-white text-slate-800"
                >
                  <option value="CHECK_IN_AND_OUT">Both Check-In and Check-Out (CHECK_IN_AND_OUT)</option>
                  <option value="CHECK_IN">Check-In Adjustment (CHECK_IN)</option>
                  <option value="CHECK_OUT">Check-Out Adjustment (CHECK_OUT)</option>
                  <option value="MISSING_CHECK_IN">Missing Check-In (MISSING_CHECK_IN)</option>
                  <option value="MISSING_CHECK_OUT">Missing Check-Out (MISSING_CHECK_OUT)</option>
                  <option value="ATTENDANCE_STATUS">Attendance Status (ATTENDANCE_STATUS)</option>
                </select>
              </FormField>

              {/* Time Pickers */}
              {(correctionType === "CHECK_IN" || correctionType === "MISSING_CHECK_IN" || correctionType === "CHECK_IN_AND_OUT") && (
                <FormField label="Requested Check-In Time" required>
                  <input
                    type="time"
                    value={requestedCheckInTime}
                    onChange={(e) => setRequestedCheckInTime(e.target.value)}
                    required
                    className="w-full border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none"
                  />
                </FormField>
              )}

              {(correctionType === "CHECK_OUT" || correctionType === "MISSING_CHECK_OUT" || correctionType === "CHECK_IN_AND_OUT") && (
                <FormField label="Requested Check-Out Time" required>
                  <input
                    type="time"
                    value={requestedCheckOutTime}
                    onChange={(e) => setRequestedCheckOutTime(e.target.value)}
                    required
                    className="w-full border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none"
                  />
                </FormField>
              )}

              {correctionType === "ATTENDANCE_STATUS" && (
                <FormField label="Requested Status" required>
                  <select
                    value={requestedStatus}
                    onChange={(e) => setRequestedStatus(e.target.value)}
                    className="w-full border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none bg-white text-slate-800"
                  >
                    <option value="PRESENT">PRESENT</option>
                    <option value="ON_DUTY">ON_DUTY</option>
                    <option value="HALF_DAY">HALF_DAY</option>
                  </select>
                </FormField>
              )}

              {/* Reason Code */}
              <FormField label="Reason Category" required>
                <select
                  value={reasonCode}
                  onChange={(e) => setReasonCode(e.target.value)}
                  className="w-full border border-slate-200 rounded-lg px-2.5 py-1.5 focus:ring-2 focus:ring-blue-500 focus:outline-none bg-white text-slate-800"
                >
                  {REASON_CODES.map((rc) => (
                    <option key={`reason-${rc.code}`} value={rc.code}>
                      {rc.label}
                    </option>
                  ))}
                </select>
              </FormField>

              {/* Explanation */}
              <FormField label="Detailed Explanation" required>
                <TextArea
                  rows={3}
                  maxLength={500}
                  value={employeeReason}
                  onChange={(e) => setEmployeeReason(e.target.value)}
                  placeholder="Describe why the correction is needed (e.g. badge scanner failed at lobby entrance)..."
                  required
                />
                <span className="text-[10px] text-slate-400 block text-right mt-1">{employeeReason.length}/500</span>
              </FormField>
            </div>
          )}
        </FormDialog>

        {/* MODAL: VIEW DETAILS */}
        <DetailsDialog
          open={!!viewDetailsRequest}
          onOpenChange={(open) => {
            if (!open) setViewDetailsRequest(null);
          }}
          title={
            viewDetailsRequest
              ? `Request Details (${viewDetailsRequest.correctionRequestNumber})`
              : "Request Details"
          }
        >
          {viewDetailsRequest && (
            <div className="space-y-3 text-xs">
              <div className="grid grid-cols-2 gap-2 bg-slate-50 p-2.5 rounded-lg border border-slate-200">
                <div>
                  <span className="text-slate-400 block">Attendance Date:</span>
                  <span className="font-semibold text-slate-800">{formatDate(viewDetailsRequest.attendanceDate)}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Status:</span>
                  <StatusBadge status={viewDetailsRequest.correctionStatus} size="sm" />
                </div>
                <div>
                  <span className="text-slate-400 block">Correction Type:</span>
                  <span className="font-medium text-slate-800">{viewDetailsRequest.correctionType}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Reason Code:</span>
                  <span className="font-medium text-slate-800">{viewDetailsRequest.reasonCode}</span>
                </div>
              </div>

              <div className="border border-slate-200 rounded-lg p-2.5">
                <span className="font-medium text-slate-700 block mb-1">Time Comparison:</span>
                <div className="grid grid-cols-2 gap-2 text-[11px]">
                  <div>
                    <span className="text-slate-400 block">Original:</span>
                    <span className="font-mono text-slate-600">
                      {formatTime(viewDetailsRequest.originalCheckIn)} → {formatTime(viewDetailsRequest.originalCheckOut)}
                    </span>
                  </div>
                  <div>
                    <span className="text-slate-400 block">Requested:</span>
                    <span className="font-mono font-semibold text-blue-700">
                      {formatTime(viewDetailsRequest.requestedCheckIn)} → {formatTime(viewDetailsRequest.requestedCheckOut)}
                    </span>
                  </div>
                </div>
              </div>

              <div>
                <span className="font-medium text-slate-700 block mb-1">Employee Explanation:</span>
                <p className="text-slate-600 bg-slate-50 p-2 rounded-lg border border-slate-100">
                  {viewDetailsRequest.employeeReason}
                </p>
              </div>

              {viewDetailsRequest.managerComments && (
                <div>
                  <span className="font-medium text-slate-700 block mb-1">
                    Manager Decision ({viewDetailsRequest.managerDecision} by {viewDetailsRequest.managerEmployeeName}):
                  </span>
                  <p className="text-slate-600 bg-amber-50/50 p-2 rounded-lg border border-amber-100">
                    {viewDetailsRequest.managerComments}
                  </p>
                </div>
              )}

              {viewDetailsRequest.hrComments && (
                <div>
                  <span className="font-medium text-slate-700 block mb-1">
                    HR Decision ({viewDetailsRequest.hrDecision} by {viewDetailsRequest.hrEmployeeName}):
                  </span>
                  <p className="text-slate-600 bg-purple-50/50 p-2 rounded-lg border border-purple-100">
                    {viewDetailsRequest.hrComments}
                  </p>
                </div>
              )}
            </div>
          )}
        </DetailsDialog>

        {/* MODAL: CANCEL REQUEST */}
        <FormDialog
          open={!!cancelTargetRequest}
          onOpenChange={(open) => {
            if (!open) {
              setCancelTargetRequest(null);
              setCancelReason("");
            }
          }}
          title={
            cancelTargetRequest
              ? `Cancel Request (${cancelTargetRequest.correctionRequestNumber})`
              : "Cancel Request"
          }
          description="Are you sure you want to withdraw this attendance correction request?"
          onSubmit={handleCancelRequest}
          isSubmitting={isCancelling}
          submitLabel={isCancelling ? "Cancelling..." : "Confirm Cancellation"}
          maxWidth="max-w-md"
        >
          <div className="space-y-3">
            <FormField label="Cancellation Reason" required>
              <TextArea
                rows={3}
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
                placeholder="Provide reason for cancelling..."
                required
              />
            </FormField>
          </div>
        </FormDialog>

        {/* MODAL: RESUBMIT REQUEST */}
        <FormDialog
          open={!!resubmitTargetRequest}
          onOpenChange={(open) => {
            if (!open) {
              setResubmitTargetRequest(null);
              setResubmitReason("");
            }
          }}
          title={
            resubmitTargetRequest
              ? `Resubmit Request (${resubmitTargetRequest.correctionRequestNumber})`
              : "Resubmit Request"
          }
          onSubmit={handleResubmit}
          isSubmitting={isResubmitting}
          submitLabel={isResubmitting ? "Resubmitting..." : "Resubmit Request"}
          maxWidth="max-w-md"
        >
          {resubmitTargetRequest && (
            <div className="space-y-3 text-xs">
              <div className="bg-amber-50/70 p-2.5 rounded-lg border border-amber-200 text-[11px]">
                <span className="font-semibold text-amber-800 block mb-0.5">Reviewer Feedback:</span>
                <p className="text-amber-900">
                  {resubmitTargetRequest.returnReason || resubmitTargetRequest.managerComments || "Please clarify and resubmit."}
                </p>
              </div>

              <div className="grid grid-cols-2 gap-2">
                <FormField label="Check-In Time">
                  <input
                    type="time"
                    value={requestedCheckInTime}
                    onChange={(e) => setRequestedCheckInTime(e.target.value)}
                    className="w-full border border-slate-200 rounded-lg p-2 text-xs focus:ring-2 focus:ring-blue-500 focus:outline-none"
                  />
                </FormField>
                <FormField label="Check-Out Time">
                  <input
                    type="time"
                    value={requestedCheckOutTime}
                    onChange={(e) => setRequestedCheckOutTime(e.target.value)}
                    className="w-full border border-slate-200 rounded-lg p-2 text-xs focus:ring-2 focus:ring-blue-500 focus:outline-none"
                  />
                </FormField>
              </div>

              <FormField label="Clarification / Additional Explanation" required>
                <TextArea
                  rows={3}
                  value={resubmitReason}
                  onChange={(e) => setResubmitReason(e.target.value)}
                  placeholder="Provide additional details requested by manager/HR..."
                  required
                />
              </FormField>
            </div>
          )}
        </FormDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

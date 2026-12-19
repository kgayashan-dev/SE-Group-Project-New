"use client";
import { formatDisplayDate, formatDisplayTime } from "@/utils/datetime";
// Renders the correction approvals page and coordinates its data-loading and user actions.

import React, { useState, useEffect, useCallback, useRef } from "react";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import StatusBadge from "@/components/feedback/StatusBadge";
import AppAlert from "@/components/feedback/AppAlert";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import FormField from "@/components/forms/FormField";
import TextArea from "@/components/forms/TextArea";
import { useAppToast } from "@/Contexts/ToastContext";
import {
  PrimaryButton,
  SecondaryButton,
  DangerButton,
  SuccessButton,
  WarningButton,
} from "@/components/ui/button";
import { ACCESS_ID } from "@/utils/access";
import { usePermissions } from "@/Contexts/PermissionContext";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import { normalizeApiError } from "@/utils/error";
import {
  normalizeApprovalQueuePayload,
  normalizeApprovalDetailsPayload,
  getApprovalStageDecisionInfo,
  NormalizedApprovalQueueItem,
  NormalizedApprovalDetailsData,
} from "@/utils/attendanceCorrectionMappers";
import {
  FileCheck2,
  Clock,
  Search,
  CheckCircle2,
  RefreshCw,
  Ban,
  RotateCcw,
  Eye,
  Lock,
  Fingerprint,
  History,
} from "lucide-react";

type ApprovalQueueItem = NormalizedApprovalQueueItem;
type ApprovalDetailsData = NormalizedApprovalDetailsData;

// Renders the attendance correction approvals page interface and coordinates its data and user interactions.
export default function AttendanceCorrectionApprovalsPage() {
  const { hasPermission } = usePermissions();
  const hasHRAccess = hasPermission(ACCESS_ID.ATTENDANCE_CORRECTION_HR_APPROVALS);
  const hasManagerAccess = false;

  const [selectedQueue, setSelectedQueue] = useState<"PENDING_HR" | "PROCESSED">("PENDING_HR");

  const activeQueue: "PENDING_HR" | "PROCESSED" = selectedQueue;

  const [searchQuery, setSearchQuery] = useState("");
  const [startDate, setStartDate] = useState("");
  const [endDate, setEndDate] = useState("");
  const [currentPage, setCurrentPage] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [queueItems, setQueueItems] = useState<ApprovalQueueItem[]>([]);
  const [loading, setLoading] = useState(false);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [queueError, setQueueError] = useState<string | null>(null);
  const [queueWarning, setQueueWarning] = useState<string | null>(null);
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

  // Review Modal State
  const [selectedRequest, setSelectedRequest] = useState<ApprovalQueueItem | null>(null);
  const [detailsData, setDetailsData] = useState<ApprovalDetailsData | null>(null);
  const [loadingDetails, setLoadingDetails] = useState(false);
  const [detailsError, setDetailsError] = useState<string | null>(null);
  const [decisionComments, setDecisionComments] = useState("");
  const [isDeciding, setIsDeciding] = useState(false);

  const [refreshTrigger, setRefreshTrigger] = useState(0);

  useEffect(() => {
    let ignore = false;

    // Loads the data needed for load.
    async function load() {
      try {
        setLoading(true);
        setQueueError(null);
        setQueueWarning(null);
        const baseUrl = await getApiBaseUrl();
        const params = new URLSearchParams();
        params.append("queueType", activeQueue);
        if (startDate) params.append("startDate", startDate);
        if (endDate) params.append("endDate", endDate);
        params.append("pageNumber", currentPage.toString());
        params.append("pageSize", "20");

        const res = await fetch(`${baseUrl}/api/AttendanceCorrection/GetAttendanceCorrectionApprovalQueue?${params.toString()}`, {
          method: "GET",
          headers: getAuthHeaders(),
          credentials: "include",
        });

        if (!res.ok) {
          let msg = `Failed to load approval queue (${res.status}).`;
          try {
            const errJson = await res.json();
            if (errJson.message) msg = errJson.message;
          } catch {
            // fallback
          }
          throw new Error(msg);
        }

        const json = await res.json().catch(() => null);
        const normalized = normalizeApprovalQueuePayload(json);
        if (!ignore) {
          if (normalized.errorMessage && normalized.items.length === 0) {
            setQueueItems([]);
            setTotalCount(0);
            setQueueError(normalized.errorMessage);
          } else {
            setQueueItems(normalized.items);
            setTotalCount(normalized.totalCount);
            setQueueError(null);
            if (normalized.malformedCount > 0 && normalized.errorMessage) {
              setQueueWarning(normalized.errorMessage);
            }
          }
        }
      } catch (err: unknown) {
        if (!ignore) {
          const msg = normalizeApiError(err, "Error loading approval queue.");
          setQueueItems([]);
          setTotalCount(0);
          setQueueError(msg);
          setErrorMsg(msg);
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
  }, [activeQueue, startDate, endDate, currentPage, refreshTrigger, setErrorMsg]);

  // Handles the refresh workflow.
  const handleRefresh = () => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  };

  // Opens the review modal and prepares its data.
  const openReviewModal = async (item: ApprovalQueueItem) => {
    setSelectedRequest(item);
    setDetailsData(null);
    setDetailsError(null);
    setDecisionComments("");
    setLoadingDetails(true);

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/AttendanceCorrection/GetAttendanceCorrectionApprovalDetails?attendanceCorrectionID=${item.attendanceCorrectionID}`, {
        method: "GET",
        headers: getAuthHeaders(),
        credentials: "include",
      });

      const json = await res.json().catch(() => null);
      if (!res.ok) {
        throw new Error(json?.message || `Failed to load request details (HTTP ${res.status}).`);
      }

      const normalized = normalizeApprovalDetailsPayload(json, item);
      if (!normalized) {
        throw new Error("Approval details returned an incomplete payload.");
      }
      setDetailsData(normalized);
      setSelectedRequest(normalized.correction);
    } catch (err: unknown) {
      setDetailsData(null);
      setDetailsError(normalizeApiError(err, "Failed to load approval details."));
    } finally {
      setLoadingDetails(false);
    }
  };

  // Handles the decision workflow.
  const handleDecision = async (decision: "APPROVED" | "REJECTED" | "RETURNED") => {
    if (!selectedRequest) return;

    const stageInfo = getApprovalStageDecisionInfo(selectedRequest, { hasManagerAccess, hasHRAccess });
    if (!stageInfo.canDecide || !stageInfo.targetEndpoint) {
      setErrorMsg(stageInfo.readOnlyReason || "This request cannot be modified in its current stage.");
      return;
    }

    if (!decisionComments.trim()) {
      setErrorMsg("Approver comments are required for all decisions.");
      return;
    }

    try {
      setIsDeciding(true);
      setErrorMsg(null);
      const baseUrl = await getApiBaseUrl();

      const res = await fetch(`${baseUrl}/api/AttendanceCorrection/${stageInfo.targetEndpoint}`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          attendanceCorrectionID: selectedRequest.attendanceCorrectionID,
          decision,
          comments: decisionComments.trim(),
        }),
      });

      const json = await res.json();
      if (!res.ok) {
        throw new Error(json.message || `Failed to record ${decision.toLowerCase()} decision.`);
      }

      setSuccessMsg(json.message || `Correction request ${decision.toLowerCase()} successfully.`);
      setSelectedRequest(null);
      setDetailsData(null);
      setRefreshTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error processing decision."));
    } finally {
      setIsDeciding(false);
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

  const filteredItems = queueItems.filter((i) => {
    if (!searchQuery.trim()) return true;
    const q = searchQuery.toLowerCase();
    return (
      i.correctionRequestNumber.toLowerCase().includes(q) ||
      i.employeeName.toLowerCase().includes(q) ||
      i.employeeNumber.toLowerCase().includes(q) ||
      (i.departmentName && i.departmentName.toLowerCase().includes(q))
    );
  });

  const columns: ColumnDef<ApprovalQueueItem>[] = [
    {
      key: "correctionRequestNumber",
      header: "Request #",
      render: (item) => (
        <span className="font-mono font-semibold text-blue-700 whitespace-nowrap">
          {item.correctionRequestNumber}
        </span>
      ),
    },
    {
      key: "employee",
      header: "Employee",
      render: (item) => (
        <div className="whitespace-nowrap">
          <span className="font-semibold text-slate-900 block leading-tight">{item.employeeName}</span>
          <span className="text-[10px] text-slate-400 font-mono">
            {item.employeeNumber} • {item.departmentName || "General"}
          </span>
        </div>
      ),
    },
    {
      key: "attendanceDate",
      header: "Attendance Date",
      render: (item) => (
        <div className="whitespace-nowrap font-medium text-slate-800">
          {formatDate(item.attendanceDate)}
          <span className="text-[10px] text-slate-400 block">{item.shiftName || item.shiftCode}</span>
        </div>
      ),
    },
    {
      key: "correctionType",
      header: "Correction Type",
      render: (item) => (
        <span className="font-medium text-slate-700 whitespace-nowrap">{item.correctionType}</span>
      ),
    },
    {
      key: "originalCheckInOut",
      header: "Original Check In/Out",
      render: (item) => (
        <span className="font-mono text-[11px] text-slate-500 whitespace-nowrap">
          {formatTime(item.originalCheckIn)} → {formatTime(item.originalCheckOut)}
        </span>
      ),
    },
    {
      key: "requestedCheckInOut",
      header: "Requested Check In/Out",
      render: (item) => (
        <span className="font-mono text-[11px] font-semibold text-blue-700 whitespace-nowrap">
          {formatTime(item.requestedCheckIn)} → {formatTime(item.requestedCheckOut)}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status / Stage",
      render: (item) => (
        <div className="flex items-center gap-1.5 whitespace-nowrap">
          <StatusBadge status={item.correctionStatus} dot size="sm" />
          {item.isPayrollLocked && (
            <span className="px-1.5 py-0.5 rounded-full text-[9px] font-semibold bg-rose-100 text-rose-800 border border-rose-200 inline-flex items-center gap-0.5">
              <Lock className="w-2.5 h-2.5" />
              Payroll Closed
            </span>
          )}
        </div>
      ),
    },
    {
      key: "action",
      header: "Action",
      align: "right",
      render: (item) => {
        const isValidRow = Boolean(
          item.attendanceCorrectionID > 0 &&
            item.correctionRequestNumber &&
            item.employeeName &&
            item.attendanceDate
        );
        const rowStage = getApprovalStageDecisionInfo(item, { hasManagerAccess, hasHRAccess });
        return (
          <div className="flex items-center justify-end whitespace-nowrap">
            {rowStage.canDecide ? (
              <PrimaryButton
                size="sm"
                disabled={!isValidRow}
                onClick={() => openReviewModal(item)}
                className="text-[11px] h-7 px-2"
              >
                <Eye className="w-3 h-3 mr-1" />
                Review & Decide
              </PrimaryButton>
            ) : (
              <SecondaryButton
                size="sm"
                disabled={!isValidRow}
                onClick={() => openReviewModal(item)}
                className="text-[11px] h-7 px-2"
              >
                <Eye className="w-3 h-3 mr-1" />
                View Details
              </SecondaryButton>
            )}
          </div>
        );
      },
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.ATTENDANCE_CORRECTION_HR_APPROVALS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<FileCheck2 className="w-4 h-4" />}
          breadcrumbs={["Attendance", "HR Correction Approvals"]}
          pageTitle="HR Correction Approvals"
          description="Review employee attendance correction requests, verify against biometric logs, and apply final HR decisions."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <div className="flex items-center gap-1.5 bg-slate-800/80 p-1 rounded-lg border border-slate-700">
              {hasHRAccess && (
                <button
                  type="button"
                  onClick={() => {
                    setSelectedQueue("PENDING_HR");
                    setCurrentPage(1);
                  }}
                  className={`px-3 py-1 rounded-md text-[11px] font-semibold transition-all cursor-pointer ${
                    activeQueue === "PENDING_HR"
                      ? "bg-purple-600 text-white shadow-xs"
                      : "text-slate-300 hover:text-white"
                  }`}
                >
                  HR Approvals
                </button>
              )}
              <button
                type="button"
                onClick={() => {
                  setSelectedQueue("PROCESSED");
                  setCurrentPage(1);
                }}
                className={`px-3 py-1 rounded-md text-[11px] font-semibold transition-all cursor-pointer ${
                  activeQueue === "PROCESSED"
                    ? "bg-slate-700 text-white shadow-xs"
                    : "text-slate-300 hover:text-white"
                }`}
              >
                Processed
              </button>
            </div>
          }
        />

        {queueError && (
          <AppAlert
            variant="error"
            title="Unable to Load Approval Queue"
            message={
              <div className="flex flex-wrap items-center justify-between gap-3">
                <span>{queueError}</span>
                <SecondaryButton onClick={handleRefresh} className="bg-white">
                  <RefreshCw className="w-3.5 h-3.5" />
                  Retry
                </SecondaryButton>
              </div>
            }
          />
        )}

        {!queueError && queueWarning && (
          <AppAlert
            variant="warning"
            title="Incomplete Queue Records Excluded"
            message={queueWarning}
          />
        )}

        {/* Filter Toolbar */}
        <AppCard className="p-3">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex flex-wrap items-center gap-3">
              <div className="relative">
                <Search className="w-3.5 h-3.5 text-slate-400 absolute left-2.5 top-2.5" />
                <input
                  type="text"
                  placeholder="Search employee, request #..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  className="text-xs pl-8 pr-3 py-1.5 border border-slate-200 rounded-lg focus:ring-2 focus:ring-blue-500 focus:outline-none w-64"
                />
              </div>
              <div className="flex items-center gap-2">
                <span className="text-xs font-medium text-slate-600">Attendance Date From:</span>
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
              {(startDate || endDate) && (
                <button
                  type="button"
                  onClick={() => {
                    setStartDate("");
                    setEndDate("");
                  }}
                  className="text-xs text-blue-600 hover:text-blue-800 font-medium cursor-pointer"
                >
                  Clear Dates
                </button>
              )}
            </div>
            <div className="text-xs text-slate-500">
              Queue Count: <span className="font-semibold text-slate-800">{filteredItems.length}</span> (Total: {totalCount})
            </div>
          </div>
        </AppCard>

        {/* Table */}
        <DataTable<ApprovalQueueItem>
          data={filteredItems}
          columns={columns}
          isLoading={loading}
          rowKey={(item, idx) => `corr-appr-${item.attendanceCorrectionID ?? idx}-${idx}`}
          emptyTitle="No Correction Requests"
          emptyDescription="No correction requests in this queue matching filters."
        />

        {/* MODAL: REVIEW AND DECIDE */}
        <DetailsDialog
          open={!!selectedRequest}
          onOpenChange={(open) => {
            if (!open) {
              setSelectedRequest(null);
              setDetailsData(null);
            }
          }}
          title={
            selectedRequest
              ? `Review Request: ${selectedRequest.correctionRequestNumber}`
              : "Review Correction Request"
          }
          maxWidth="max-w-2xl"
        >
          {selectedRequest && (
            <div className="space-y-4 text-xs">
              {detailsError && (
                <AppAlert
                  variant="error"
                  title="Unable to Load Full Request Details"
                  message={
                    <div className="flex flex-wrap items-center justify-between gap-3">
                      <span>{detailsError}</span>
                      <SecondaryButton onClick={() => openReviewModal(selectedRequest)} className="bg-white">
                        <RefreshCw className="w-3.5 h-3.5" />
                        Retry
                      </SecondaryButton>
                    </div>
                  }
                />
              )}

              {/* Employee & Date Summary */}
              <div className="grid grid-cols-3 gap-3 bg-slate-50 p-3 rounded-lg border border-slate-200 text-[11px]">
                <div>
                  <span className="text-slate-400 block">Employee:</span>
                  <span className="font-semibold text-slate-900">{selectedRequest.employeeName}</span>
                  <span className="text-slate-500 font-mono block">{selectedRequest.employeeNumber}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Department:</span>
                  <span className="font-semibold text-slate-800">{selectedRequest.departmentName || "—"}</span>
                </div>
                <div>
                  <span className="text-slate-400 block">Attendance Date:</span>
                  <span className="font-semibold text-slate-800">{formatDate(selectedRequest.attendanceDate)}</span>
                  <span className="text-slate-500 block">{selectedRequest.shiftName || selectedRequest.shiftCode || "—"}</span>
                  {selectedRequest.createdDate && (
                    <span className="text-[10px] text-slate-400 block">
                      Requested: {formatDate(selectedRequest.createdDate)}
                    </span>
                  )}
                </div>
              </div>

              {/* Punch Comparison Box */}
              <div className="border border-slate-200 rounded-lg p-3">
                <h4 className="font-semibold text-slate-800 mb-2 flex items-center gap-1.5">
                  <Clock className="w-3.5 h-3.5 text-blue-600" />
                  Punch Comparison & Recalculation Impact
                </h4>
                <div className="grid grid-cols-2 gap-3 text-[11px]">
                  <div className="p-2.5 bg-slate-50 rounded-lg border border-slate-200">
                    <span className="text-slate-400 font-semibold block mb-1">ORIGINAL ATTENDANCE</span>
                    <div>Check In: <span className="font-mono font-semibold text-slate-800">{formatTime(selectedRequest.originalCheckIn)}</span></div>
                    <div>Check Out: <span className="font-mono font-semibold text-slate-800">{formatTime(selectedRequest.originalCheckOut)}</span></div>
                  </div>
                  <div className="p-2.5 bg-blue-50/60 rounded-lg border border-blue-200">
                    <span className="text-blue-700 font-semibold block mb-1">REQUESTED CORRECTION</span>
                    <div>Check In: <span className="font-mono font-semibold text-blue-900">{formatTime(selectedRequest.requestedCheckIn)}</span></div>
                    <div>Check Out: <span className="font-mono font-semibold text-blue-900">{formatTime(selectedRequest.requestedCheckOut)}</span></div>
                  </div>
                </div>
              </div>

              {/* Reason */}
              <div>
                <h4 className="font-semibold text-slate-800 mb-1">Reason & Explanation:</h4>
                <div className="bg-slate-50 p-2.5 rounded-lg border border-slate-200">
                  <span className="text-[10px] font-semibold text-blue-700 uppercase tracking-wider block mb-1">
                    {selectedRequest.reasonCode}
                  </span>
                  <p className="text-slate-700">{selectedRequest.employeeReason}</p>
                </div>
              </div>

              {/* Biometric Punch Logs Verification */}
              <div>
                <h4 className="font-semibold text-slate-800 mb-1 flex items-center gap-1">
                  <Fingerprint className="w-3.5 h-3.5 text-slate-600" />
                  Biometric Scanner Raw Punch Logs ({formatDate(selectedRequest.attendanceDate)})
                </h4>
                {loadingDetails ? (
                  <div className="text-center py-3 text-slate-400">Loading punch logs...</div>
                ) : detailsData?.biometricPunches && detailsData.biometricPunches.length > 0 ? (
                  <div className="border border-slate-200 rounded-lg overflow-hidden">
                    <table className="w-full text-left text-[11px]">
                      <thead className="bg-slate-50 text-slate-600 border-b border-slate-200">
                        <tr>
                          <th className="px-2.5 py-1.5">Punch Time</th>
                          <th className="px-2.5 py-1.5">Direction</th>
                          <th className="px-2.5 py-1.5">Device</th>
                          <th className="px-2.5 py-1.5">Verification</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100">
                        {detailsData.biometricPunches.map((p, i) => (
                          <tr key={p.logID != null ? `punch-${p.logID}` : `punch-index-${i}`}>
                            <td className="px-2.5 py-1.5 font-mono">{formatTime(p.punchTime)}</td>
                            <td className="px-2.5 py-1.5 font-semibold text-slate-700">{p.punchDirection}</td>
                            <td className="px-2.5 py-1.5 text-slate-600">{p.deviceName}</td>
                            <td className="px-2.5 py-1.5 text-slate-500">{p.verificationMethod}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                ) : (
                  <p className="text-[11px] text-slate-400 italic bg-slate-50 p-2 rounded-lg border border-slate-200">
                    No raw biometric punch logs found on this date for this employee.
                  </p>
                )}
              </div>

              {/* Approval History Timeline */}
              {detailsData?.approvalHistory && detailsData.approvalHistory.length > 0 && (
                <div>
                  <h4 className="font-semibold text-slate-800 mb-1 flex items-center gap-1">
                    <History className="w-3.5 h-3.5 text-slate-600" />
                    Approval History
                  </h4>
                  <div className="border border-slate-200 rounded-lg divide-y divide-slate-100 text-[11px]">
                    {detailsData.approvalHistory.map((h, i) => (
                      <div
                        key={h.approvalID != null ? `approval-${h.approvalID}` : `approval-index-${i}`}
                        className="p-2 flex items-center justify-between"
                      >
                        <div>
                          <span className="font-semibold text-slate-800">{h.approvalLevel}: {h.decision}</span>
                          <span className="text-slate-400 ml-2">by {h.approverName}</span>
                          <p className="text-slate-600 mt-0.5">{h.comments}</p>
                        </div>
                        <span className="text-slate-400 text-[10px]">{formatDate(h.createdDate)}</span>
                      </div>
                    ))}
                  </div>
                </div>
              )}

              {/* Decision Form or Read-Only Stage Notice */}
              {(() => {
                const modalStage = getApprovalStageDecisionInfo(selectedRequest, {
                  hasManagerAccess,
                  hasHRAccess,
                });

                if (!modalStage.canDecide) {
                  return (
                    <>
                      <AppAlert
                        variant="info"
                        title={`Status: ${selectedRequest.correctionStatus}`}
                        message={
                          modalStage.readOnlyReason ||
                          "No approval actions are available for this request in its current stage."
                        }
                      />
                    
                    </>
                  );
                }

                return (
                  <>
                    <div className="border-t border-slate-200 pt-3">
                      <FormField label="Approver Comments / Instructions" required>
                        <TextArea
                          rows={2}
                          value={decisionComments}
                          onChange={(e) => setDecisionComments(e.target.value)}
                          placeholder="Enter approval rationale, rejection reason, or clarification questions..."
                          required
                        />
                      </FormField>
                    </div>

                    {/* Footer Actions */}
                    <div className="pt-3 border-t border-slate-100 flex items-center justify-between">
                      <SecondaryButton onClick={() => setSelectedRequest(null)}>
                        Close
                      </SecondaryButton>
                      <div className="flex items-center gap-2">
                        <WarningButton
                          onClick={() => handleDecision("RETURNED")}
                          disabled={isDeciding || loadingDetails || Boolean(detailsError)}
                        >
                          <RotateCcw className="w-3.5 h-3.5" />
                          Return for Clarification
                        </WarningButton>
                        <DangerButton
                          onClick={() => handleDecision("REJECTED")}
                          disabled={isDeciding || loadingDetails || Boolean(detailsError)}
                        >
                          <Ban className="w-3.5 h-3.5" />
                          Reject
                        </DangerButton>
                        <SuccessButton
                          onClick={() => handleDecision("APPROVED")}
                          disabled={isDeciding || loadingDetails || Boolean(detailsError)}
                          loading={isDeciding}
                        >
                          {!isDeciding && <CheckCircle2 className="w-3.5 h-3.5" />}
                          Approve Request
                        </SuccessButton>
                      </div>
                    </div>
                  </>
                );
              })()}
            </div>
          )}
        </DetailsDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

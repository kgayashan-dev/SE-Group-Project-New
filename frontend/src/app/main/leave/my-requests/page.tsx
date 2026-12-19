"use client";
// Renders the my requests page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useTransition, useCallback } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
  ListFilter,
  CalendarPlus,
  Send,
  Edit3,
  Download,
  Ban,
  FileX2,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import PageToolbar from "@/components/layout/PageToolbar";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import DetailsDialog from "@/components/dialogs/DetailsDialog";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextArea from "@/components/forms/TextArea";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatQuantity, formatDays } from "@/utils/formatters";

interface LeaveRequestItem {
  leaveRequestID: number;
  requestNumber: string;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  isPaid: boolean;
  allowHalfDay: boolean;
  requiresDocument: boolean;
  leaveYear: number;
  startDate: string;
  endDate: string;
  dayType: string;
  halfDayPeriod: string | null;
  requestedDays: number;
  leaveReason: string;
  supportingDocumentPath: string | null;
  requestStatus: "DRAFT" | "PENDING" | "PENDING_MANAGER" | "PENDING_HR" | "APPROVED" | "REJECTED" | "RETURNED" | "CANCELLED" | "PENDING_CANCELLATION";
  submittedDate: string | null;
  cancelledDate: string | null;
  cancellationReason: string | null;
  createdDate: string;
}

// Converts data through normalize request into the expected format.
function normalizeRequest(raw: Record<string, unknown>): LeaveRequestItem {
  let status = String(raw.RequestStatus ?? raw.requestStatus ?? "DRAFT").toUpperCase();
  if (status === "PENDING") status = "PENDING_MANAGER";

  return {
    leaveRequestID: Number(raw.LeaveRequestID ?? raw.leaveRequestID ?? 0),
    requestNumber: String(raw.RequestNumber ?? raw.requestNumber ?? ""),
    employeeID: Number(raw.EmployeeID ?? raw.employeeID ?? 0),
    employeeNumber: String(raw.EmployeeNumber ?? raw.employeeNumber ?? ""),
    employeeName: String(raw.EmployeeName ?? raw.employeeName ?? ""),
    leaveTypeID: Number(raw.LeaveTypeID ?? raw.leaveTypeID ?? 0),
    leaveTypeCode: String(raw.LeaveTypeCode ?? raw.leaveTypeCode ?? ""),
    leaveTypeName: String(raw.LeaveTypeName ?? raw.leaveTypeName ?? ""),
    isPaid: Boolean(raw.IsPaid ?? raw.isPaid ?? true),
    allowHalfDay: Boolean(raw.AllowHalfDay ?? raw.allowHalfDay ?? true),
    requiresDocument: Boolean(raw.RequiresDocument ?? raw.requiresDocument ?? false),
    leaveYear: Number(raw.LeaveYear ?? raw.leaveYear ?? new Date().getFullYear()),
    startDate: String(raw.StartDate ?? raw.startDate ?? "").split("T")[0],
    endDate: String(raw.EndDate ?? raw.endDate ?? "").split("T")[0],
    dayType: String(raw.DayType ?? raw.dayType ?? "FULL_DAY"),
    halfDayPeriod: (raw.HalfDayPeriod ?? raw.halfDayPeriod ?? null) as string | null,
    requestedDays: Number(raw.RequestedDays ?? raw.requestedDays ?? 0),
    leaveReason: String(raw.LeaveReason ?? raw.leaveReason ?? raw.Reason ?? raw.reason ?? ""),
    supportingDocumentPath: (raw.SupportingDocumentPath ?? raw.supportingDocumentPath ?? raw.AttachmentPath ?? raw.attachmentPath ?? null) as string | null,
    requestStatus: status as LeaveRequestItem["requestStatus"],
    submittedDate: (raw.SubmittedDate ?? raw.submittedDate ?? null) as string | null,
    cancelledDate: (raw.CancelledDate ?? raw.cancelledDate ?? null) as string | null,
    cancellationReason: (raw.CancellationReason ?? raw.cancellationReason ?? null) as string | null,
    createdDate: String(raw.CreatedDate ?? raw.createdDate ?? ""),
  };
}

// Renders the my leave requests page interface and coordinates its data and user interactions.
export default function MyLeaveRequestsPage() {
  const router = useRouter();

  const [loading, setLoading] = useState(true);
  const [loadKey, setLoadKey] = useState(0);
  const toast = useAppToast();
  const [requests, setRequests] = useState<LeaveRequestItem[]>([]);
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters
  const [searchQuery, setSearchQuery] = useState("");
  const [statusFilter, setStatusFilter] = useState<string>("ALL");
  const [yearFilter, setYearFilter] = useState<string>("ALL");
  const [typeFilter, setTypeFilter] = useState<string>("ALL");

  // Modals
  const [viewItem, setViewItem] = useState<LeaveRequestItem | null>(null);
  const [cancelItem, setCancelItem] = useState<LeaveRequestItem | null>(null);
  const [cancellationReason, setCancellationReason] = useState("");
  const [cancelling, startCancelling] = useTransition();

  const [requestCancellationItem, setRequestCancellationItem] = useState<LeaveRequestItem | null>(null);
  const [requestCancellationReason, setRequestCancellationReason] = useState("");
  const [submittingCancellation, startSubmittingCancellation] = useTransition();

  const [submitItem, setSubmitItem] = useState<LeaveRequestItem | null>(null);
  const [submitting, startSubmitting] = useTransition();

  // Load Data
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for fetch requests.
    async function fetchRequests() {
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveRequest/GetMyLeaveRequests`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({}),
        });

        if (!res.ok) {
          const text = await res.text();
          let errText = "Failed to load leave requests.";
          try {
            const parsed = JSON.parse(text);
            errText = parsed.message || parsed.error || errText;
          } catch {
            if (res.status === 404) {
              errText = "API endpoint /Leave/GetMyLeaveRequests was not found (404).";
            } else if (res.status === 401) {
              errText = "Access denied. Insufficient permissions to view leave requests.";
            }
          }
          throw new Error(errText);
        }

        const data = await res.json();
        if (ignore) return;

        if (Array.isArray(data)) {
          setRequests(data.map(normalizeRequest));
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading requests."));
        }
      } finally {
        if (!ignore) setLoading(false);
      }
    }

    void fetchRequests();

    return () => {
      ignore = true;
    };
  }, [loadKey]);

  // Derived filter options
  const availableYears = useMemo(() => {
    const set = new Set<number>();
    requests.forEach((r) => {
      if (r.leaveYear) set.add(r.leaveYear);
    });
    return Array.from(set).sort((a, b) => b - a);
  }, [requests]);

  const availableTypes = useMemo(() => {
    const map = new Map<number, string>();
    requests.forEach((r) => {
      map.set(r.leaveTypeID, r.leaveTypeName);
    });
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [requests]);

  // Status counts for top metrics
  const counts = useMemo(() => {
    return {
      all: requests.length,
      draft: requests.filter((r) => r.requestStatus === "DRAFT").length,
      pending: requests.filter(
        (r) =>
          r.requestStatus === "PENDING" ||
          r.requestStatus === "PENDING_MANAGER" ||
          r.requestStatus === "PENDING_HR"
      ).length,
      approved: requests.filter((r) => r.requestStatus === "APPROVED").length,
      rejected: requests.filter((r) => r.requestStatus === "REJECTED").length,
      returned: requests.filter((r) => r.requestStatus === "RETURNED").length,
      cancelled: requests.filter((r) => r.requestStatus === "CANCELLED").length,
      pendingCancellation: requests.filter((r) => r.requestStatus === "PENDING_CANCELLATION").length,
    };
  }, [requests]);

  // Filtered List
  const filteredRequests = useMemo(() => {
    return requests.filter((r) => {
      if (statusFilter !== "ALL") {
        if (statusFilter === "PENDING") {
          if (
            r.requestStatus !== "PENDING" &&
            r.requestStatus !== "PENDING_MANAGER" &&
            r.requestStatus !== "PENDING_HR"
          ) {
            return false;
          }
        } else if (r.requestStatus !== statusFilter) {
          return false;
        }
      }
      if (yearFilter !== "ALL" && r.leaveYear !== Number(yearFilter)) return false;
      if (typeFilter !== "ALL" && r.leaveTypeID !== Number(typeFilter)) return false;

      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase();
        const matchesNumber = r.requestNumber.toLowerCase().includes(q);
        const matchesType = r.leaveTypeName.toLowerCase().includes(q) || r.leaveTypeCode.toLowerCase().includes(q);
        const matchesReason = r.leaveReason.toLowerCase().includes(q);
        if (!matchesNumber && !matchesType && !matchesReason) return false;
      }

      return true;
    });
  }, [requests, statusFilter, yearFilter, typeFilter, searchQuery]);

  // Handle Cancel
  const handleConfirmCancel = () => {
    if (!cancelItem) return;
    if (!cancellationReason.trim()) {
      setErrorMsg("Please provide a reason for cancelling this request.");
      return;
    }

    startCancelling(async () => {
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveRequest/CancelLeaveRequest`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            leaveRequestId: cancelItem.leaveRequestID,
            cancellationReason: cancellationReason.trim(),
          }),
        });

        const data = await res.json();
        if (!res.ok) {
          throw new Error(data.message || "Failed to cancel leave request.");
        }

        setSuccessMsg(data.message || "Leave request cancelled successfully.");
        setCancelItem(null);
        setCancellationReason("");
        setLoadKey((prev) => prev + 1);
      } catch (err: unknown) {
        setErrorMsg(normalizeApiError(err, "Error cancelling request."));
      }
    });
  };

  // Handle Request Cancellation for already approved leave
  const handleConfirmRequestCancellation = () => {
    if (!requestCancellationItem) return;
    if (!requestCancellationReason.trim()) {
      setErrorMsg("Please provide a reason for requesting leave cancellation.");
      return;
    }

    startSubmittingCancellation(async () => {
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveCancellation/SubmitCancellationRequest`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            leaveRequestId: requestCancellationItem.leaveRequestID,
            cancellationReason: requestCancellationReason.trim(),
          }),
        });

        const data = await res.json();
        if (!res.ok) {
          throw new Error(data.message || "Failed to submit cancellation request.");
        }

        setSuccessMsg(data.message || "Leave cancellation request submitted for approval.");
        setRequestCancellationItem(null);
        setRequestCancellationReason("");
        setLoadKey((prev) => prev + 1);
      } catch (err: unknown) {
        setErrorMsg(normalizeApiError(err, "Error submitting cancellation request."));
      }
    });
  };

  // Handle Quick Submit
  const handleConfirmSubmit = () => {
    if (!submitItem) return;

    startSubmitting(async () => {
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveRequest/SubmitLeaveRequest`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            leaveRequestId: submitItem.leaveRequestID,
          }),
        });

        const data = await res.json();
        if (!res.ok) {
          throw new Error(data.message || "Failed to submit leave request.");
        }

        setSuccessMsg(data.message || "Leave request submitted successfully!");
        setSubmitItem(null);
        setLoadKey((prev) => prev + 1);
      } catch (err: unknown) {
        setErrorMsg(normalizeApiError(err, "Error submitting request."));
      }
    });
  };

  // Download Supporting Document
  const handleDownload = async (leaveRequestId: number) => {
    try {
      const base = await getApiBaseUrl();
      const url = `${base}/api/LeaveRequest/DownloadSupportingDocument?leaveRequestId=${leaveRequestId}`;
      window.open(url, "_blank");
    } catch {
      setErrorMsg("Failed to download document.");
    }
  };

  const columns: ColumnDef<LeaveRequestItem>[] = [
    {
      key: "requestNumber",
      header: "Request #",
      render: (req) => (
        <span className="font-mono font-medium text-slate-900 whitespace-nowrap">
          {req.requestNumber || `#${req.leaveRequestID}`}
        </span>
      ),
    },
    {
      key: "leaveType",
      header: "Leave Type",
      render: (req) => (
        <div className="whitespace-nowrap">
          <div className="font-semibold text-slate-900 leading-tight">{req.leaveTypeName}</div>
          <div className="text-[10px] text-slate-400">
            {req.isPaid ? "Paid Leave" : "Unpaid Leave"} • {req.leaveTypeCode}
          </div>
        </div>
      ),
    },
    {
      key: "period",
      header: "Period",
      render: (req) => (
        <div className="whitespace-nowrap">
          <div className="font-medium text-slate-900 leading-tight">
            {req.startDate} {req.startDate !== req.endDate ? `to ${req.endDate}` : ""}
          </div>
          <div className="text-[10px] text-slate-400">
            {req.dayType === "HALF_DAY"
              ? `Half Day (${req.halfDayPeriod === "FIRST_HALF" ? "Morning" : "Afternoon"})`
              : "Full Day"}
          </div>
        </div>
      ),
    },
    {
      key: "days",
      header: "Working Days",
      render: (req) => (
        <span className="font-bold text-slate-900 whitespace-nowrap">
          {formatDays(req.requestedDays, "short")}
        </span>
      ),
    },
    {
      key: "reason",
      header: "Reason",
      render: (req) => (
        <div className="max-w-xs truncate text-slate-600" title={req.leaveReason}>
          {req.leaveReason}
        </div>
      ),
    },
    {
      key: "doc",
      header: "Doc",
      render: (req) =>
        req.supportingDocumentPath ? (
          <button
            type="button"
            onClick={() => handleDownload(req.leaveRequestID)}
            className="text-indigo-600 hover:text-indigo-800 hover:underline flex items-center gap-1 text-[10.5px] font-medium"
            title="Download document"
          >
            <Download className="w-2.5 h-2.5" />
            File
          </button>
        ) : (
          <span className="text-slate-300 text-xs">—</span>
        ),
    },
    {
      key: "status",
      header: "Status",
      render: (req) => <StatusBadge status={req.requestStatus} />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (req) => (
        <div className="flex items-center justify-end gap-1 whitespace-nowrap">
          <button
            type="button"
            onClick={() => setViewItem(req)}
            className="px-2 py-0.5 text-[11px] font-medium text-slate-700 hover:bg-slate-100 rounded transition-colors border border-slate-200"
          >
            View
          </button>

          {(req.requestStatus === "DRAFT" || req.requestStatus === "RETURNED") && (
            <button
              type="button"
              onClick={() => router.push(`/main/leave/apply?editRequestId=${req.leaveRequestID}`)}
              className="px-2 py-0.5 text-[11px] font-medium text-indigo-700 hover:bg-indigo-50 rounded transition-colors border border-indigo-200 flex items-center gap-0.5"
            >
              <Edit3 className="w-2.5 h-2.5" />
              Edit
            </button>
          )}

          {(req.requestStatus === "DRAFT" || req.requestStatus === "RETURNED") && (
            <button
              type="button"
              onClick={() => setSubmitItem(req)}
              className="px-2 py-0.5 text-[11px] font-semibold text-emerald-700 hover:bg-emerald-50 rounded transition-colors border border-emerald-200 flex items-center gap-0.5"
            >
              <Send className="w-2.5 h-2.5" />
              Submit
            </button>
          )}

          {(req.requestStatus === "DRAFT" ||
            req.requestStatus === "PENDING" ||
            req.requestStatus === "PENDING_MANAGER" ||
            req.requestStatus === "PENDING_HR" ||
            req.requestStatus === "RETURNED") && (
            <button
              type="button"
              onClick={() => {
                setCancelItem(req);
                setCancellationReason("");
              }}
              className="px-2 py-0.5 text-[11px] font-medium text-rose-700 hover:bg-rose-50 rounded transition-colors border border-rose-200 flex items-center gap-0.5"
            >
              <Ban className="w-2.5 h-2.5" />
              Cancel
            </button>
          )}

          {req.requestStatus === "APPROVED" && (
            <button
              type="button"
              onClick={() => {
                setRequestCancellationItem(req);
                setRequestCancellationReason("");
              }}
              className="px-2 py-0.5 text-[11px] font-semibold text-amber-700 hover:bg-amber-50 rounded transition-colors border border-amber-300 flex items-center gap-0.5"
              title="Request cancellation of this approved leave"
            >
              <FileX2 className="w-2.5 h-2.5" />
              Cancel Leave
            </button>
          )}

          {req.requestStatus === "PENDING_CANCELLATION" && (
            <span className="text-[10px] font-medium text-purple-700 bg-purple-50 px-1.5 py-0.5 rounded border border-purple-200">
              Review in progress
            </span>
          )}
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.APPLY_LEAVE}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          icon={<ListFilter className="w-4 h-4 text-indigo-400" />}
          breadcrumbs={["Leave Management", "My Requests"]}
          pageTitle="My Leave Requests"
          description="View your leave history, track pending approvals, and manage existing requests"
          onRefresh={() => setLoadKey((prev) => prev + 1)}
          isRefreshing={loading}
          actions={
            <Link
              href="/main/leave/apply"
              className="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-white bg-indigo-600 rounded-md hover:bg-indigo-700 shadow-xs transition"
            >
              <CalendarPlus className="w-3 h-3" />
              Apply Leave
            </Link>
          }
        />

        {/* Status Count Pills */}
        <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-8 gap-1.5 sm:gap-2">
          {[
            { label: "All Requests", count: counts.all, key: "ALL", color: "text-slate-900" },
            { label: "Drafts", count: counts.draft, key: "DRAFT", color: "text-slate-600" },
            { label: "Pending", count: counts.pending, key: "PENDING", color: "text-amber-600" },
            { label: "Approved", count: counts.approved, key: "APPROVED", color: "text-emerald-600" },
            { label: "Rejected", count: counts.rejected, key: "REJECTED", color: "text-rose-600" },
            { label: "Returned", count: counts.returned, key: "RETURNED", color: "text-sky-600" },
            { label: "Cancelled", count: counts.cancelled, key: "CANCELLED", color: "text-slate-400" },
            { label: "Cancelling", count: counts.pendingCancellation, key: "PENDING_CANCELLATION", color: "text-purple-600" },
          ].map((pill) => (
            <button
              key={`status-pill-${pill.key}`}
              type="button"
              onClick={() => setStatusFilter(pill.key)}
              className={`p-1.5 sm:p-2 rounded-lg border text-left transition-all shadow-xs ${
                statusFilter === pill.key
                  ? "border-indigo-500 bg-indigo-50/50 ring-2 ring-indigo-500/20"
                  : "border-slate-200 bg-white hover:border-slate-300"
              }`}
            >
              <div className="text-[9px] sm:text-[10px] font-semibold uppercase tracking-wider text-slate-500 truncate">{pill.label}</div>
              <div className={`text-sm sm:text-base font-bold mt-0.5 ${pill.color}`}>{pill.count}</div>
            </button>
          ))}
        </div>

        {/* Toolbar & Filters */}
        <PageToolbar
          searchValue={searchQuery}
          onSearchChange={setSearchQuery}
          searchPlaceholder="Search request #, reason..."
          count={filteredRequests.length}
          countLabel="requests"
          filters={
            <>
              {/* Status dropdown */}
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="px-2 py-1 rounded-md border border-slate-200 bg-white text-slate-700 text-xs focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="ALL">All Statuses</option>
                <option value="DRAFT">Draft</option>
                <option value="PENDING">Pending</option>
                <option value="APPROVED">Approved</option>
                <option value="REJECTED">Rejected</option>
                <option value="RETURNED">Returned</option>
                <option value="CANCELLED">Cancelled</option>
                <option value="PENDING_CANCELLATION">Cancellation Pending</option>
              </select>

              {/* Year dropdown */}
              <select
                value={yearFilter}
                onChange={(e) => setYearFilter(e.target.value)}
                className="px-2 py-1 rounded-md border border-slate-200 bg-white text-slate-700 text-xs focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="ALL">All Years</option>
                {availableYears.map((yr) => (
                  <option key={`year-${yr}`} value={yr}>
                    Year {yr}
                  </option>
                ))}
              </select>

              {/* Leave Type dropdown */}
              <select
                value={typeFilter}
                onChange={(e) => setTypeFilter(e.target.value)}
                className="px-2 py-1 rounded-md border border-slate-200 bg-white text-slate-700 text-xs focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="ALL">All Leave Types</option>
                {availableTypes.map((t, i) => (
                  <option key={t.id != null ? `type-${t.id}` : `type-index-${i}`} value={t.id}>
                    {t.name}
                  </option>
                ))}
              </select>
            </>
          }
          actions={
            (searchQuery || statusFilter !== "ALL" || yearFilter !== "ALL" || typeFilter !== "ALL") && (
              <button
                type="button"
                onClick={() => {
                  setSearchQuery("");
                  setStatusFilter("ALL");
                  setYearFilter("ALL");
                  setTypeFilter("ALL");
                }}
                className="text-xs text-indigo-600 hover:text-indigo-800 font-medium px-2 py-1"
              >
                Clear Filters
              </button>
            )
          }
        />

        {/* Requests Table */}
        <AppCard className="overflow-hidden">
          {/* Displays the current records with the configured columns, loading state, and row actions. */}
          <DataTable<LeaveRequestItem>
            data={filteredRequests}
            columns={columns}
            rowKey={(req, idx) => `my-leave-req-${req.leaveRequestID ?? idx}-${idx}`}
            isLoading={loading}
            emptyDescription={
              searchQuery || statusFilter !== "ALL" || yearFilter !== "ALL" || typeFilter !== "ALL"
                ? "No requests match your current filters. Try resetting search or filter options."
                : "You have not submitted any leave requests yet."
            }
          />
        </AppCard>

        {/* View Details Dialog */}
        {viewItem && (
          /* Shows the complete details of the selected record. */
          <DetailsDialog
            open={!!viewItem}
            onOpenChange={(open) => {
              if (!open) setViewItem(null);
            }}
            title={viewItem.requestNumber || `Request #${viewItem.leaveRequestID}`}
            description="Complete summary of your leave application."
          >
            <div className="space-y-2.5 text-xs">
              <div className="flex justify-between py-1 border-b border-slate-100">
                <span className="text-slate-500">Status:</span>
                <StatusBadge status={viewItem.requestStatus} />
              </div>
              <div className="flex justify-between py-1 border-b border-slate-100">
                <span className="text-slate-500">Leave Type:</span>
                <span className="font-semibold text-slate-900">
                  {viewItem.leaveTypeName} ({viewItem.leaveTypeCode})
                </span>
              </div>
              <div className="flex justify-between py-1 border-b border-slate-100">
                <span className="text-slate-500">Date Range:</span>
                <span className="text-slate-900 font-medium">
                  {viewItem.startDate} to {viewItem.endDate}
                </span>
              </div>
              <div className="flex justify-between py-1 border-b border-slate-100">
                <span className="text-slate-500">Duration Type:</span>
                <span className="text-slate-900">
                  {viewItem.dayType === "HALF_DAY"
                    ? `Half Day (${viewItem.halfDayPeriod === "FIRST_HALF" ? "Morning" : "Afternoon"})`
                    : "Full Day"}
                </span>
              </div>
              <div className="flex justify-between py-1 border-b border-slate-100">
                <span className="text-slate-500">Working Days:</span>
                <span className="font-bold text-indigo-600">{formatDays(viewItem.requestedDays, "long")}</span>
              </div>

              <div className="py-1 border-b border-slate-100 space-y-1">
                <span className="text-slate-500 block">Reason:</span>
                <p className="text-slate-900 bg-slate-50 p-2.5 rounded-lg border border-slate-100 text-xs leading-relaxed">
                  {viewItem.leaveReason}
                </p>
              </div>

              {viewItem.supportingDocumentPath && (
                <div className="flex justify-between items-center py-1 border-b border-slate-100">
                  <span className="text-slate-500">Attachment:</span>
                  <button
                    type="button"
                    onClick={() => handleDownload(viewItem.leaveRequestID)}
                    className="text-xs text-indigo-600 hover:underline flex items-center gap-1 font-medium"
                  >
                    <Download className="w-3.5 h-3.5" />
                    Download Document
                  </button>
                </div>
              )}

              {viewItem.cancelledDate && (
                <div className="py-1 border-b border-slate-100 space-y-1 text-rose-600">
                  <span className="text-xs font-semibold block">Cancellation Note:</span>
                  <p className="bg-rose-50 p-2 rounded-lg border border-rose-100 text-xs">
                    {viewItem.cancellationReason || "No cancellation reason recorded."}
                  </p>
                </div>
              )}
            </div>
          </DetailsDialog>
        )}

        {/* Cancel Confirmation Dialog */}
        {cancelItem && (
          /* Asks the user to confirm this potentially consequential action. */
          <ConfirmDialog
            open={!!cancelItem}
            onOpenChange={(open) => {
              if (!open) setCancelItem(null);
            }}
            title="Cancel Leave Request"
            message={
              <div className="space-y-2">
                <p>
                  Are you sure you want to cancel request <strong>{cancelItem.requestNumber}</strong>?
                </p>
                {cancelItem.requestStatus === "PENDING" && (
                  <div className="text-xs text-amber-800 bg-amber-50 p-2 rounded-lg border border-amber-200">
                    {cancelItem.requestedDays} day(s) reserved in pending days will be immediately released back to your available balance.
                  </div>
                )}
                <FormField label="Reason for Cancellation" required>
                  <TextArea
                    rows={2}
                    maxLength={500}
                    placeholder="Explain why this request is being cancelled..."
                    value={cancellationReason}
                    onChange={(e) => setCancellationReason(e.target.value)}
                  />
                </FormField>
              </div>
            }
            confirmLabel="Confirm Cancellation"
            variant="danger"
            isLoading={cancelling}
            onConfirm={handleConfirmCancel}
          />
        )}

        {/* Submit Confirmation Dialog */}
        {submitItem && (
          /* Asks the user to confirm this potentially consequential action. */
          <ConfirmDialog
            open={!!submitItem}
            onOpenChange={(open) => {
              if (!open) setSubmitItem(null);
            }}
            title="Submit for Approval"
            message={
              <div className="space-y-2">
                <p>
                  Submit request <strong>{submitItem.requestNumber}</strong> for {submitItem.requestedDays} day(s) of {submitItem.leaveTypeName}?
                </p>
                <div className="p-2.5 bg-indigo-50 border border-indigo-200 rounded-lg text-xs text-indigo-900 space-y-1">
                  <div>Period: <strong>{submitItem.startDate}</strong> to <strong>{submitItem.endDate}</strong></div>
                  <div>Status will update from <strong>{submitItem.requestStatus}</strong> to <strong>PENDING</strong> and reserve quota.</div>
                </div>
              </div>
            }
            confirmLabel="Confirm & Submit"
            variant="primary"
            isLoading={submitting}
            onConfirm={handleConfirmSubmit}
          />
        )}

        {/* Request Cancellation Dialog for Approved Leave */}
        {requestCancellationItem && (
          /* Asks the user to confirm this potentially consequential action. */
          <ConfirmDialog
            open={!!requestCancellationItem}
            onOpenChange={(open) => {
              if (!open) {
                setRequestCancellationItem(null);
                setRequestCancellationReason("");
              }
            }}
            title="Request Leave Cancellation"
            message={
              <div className="space-y-2">
                <div className="p-2.5 bg-amber-50/80 border border-amber-200 rounded-lg text-xs text-amber-900 space-y-1">
                  <div className="font-semibold text-amber-800">
                    Request {requestCancellationItem.requestNumber} ({requestCancellationItem.leaveTypeName})
                  </div>
                  <div>
                    Period: <strong>{requestCancellationItem.startDate}</strong> to <strong>{requestCancellationItem.endDate}</strong> ({requestCancellationItem.requestedDays} working day(s))
                  </div>
                  <div className="text-[11px] text-amber-700 pt-1 border-t border-amber-200/60">
                    This approved leave will be moved to <strong>Cancellation Pending</strong>. Upon approver confirmation, your used leave balance will be restored automatically.
                  </div>
                </div>
                <FormField label="Reason for Cancellation Request" required>
                  <TextArea
                    rows={2}
                    maxLength={500}
                    placeholder="Explain why you wish to cancel this approved leave..."
                    value={requestCancellationReason}
                    onChange={(e) => setRequestCancellationReason(e.target.value)}
                  />
                </FormField>
              </div>
            }
            confirmLabel="Submit Cancellation Request"
            variant="warning"
            isLoading={submittingCancellation}
            onConfirm={handleConfirmRequestCancellation}
          />
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

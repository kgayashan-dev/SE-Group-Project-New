"use client";
// Renders the cancellation approvals page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useTransition, useCallback } from "react";
import {
  FileX2,
  Clock,
  CheckCircle2,
  XCircle,
  Users,
  ShieldAlert,
  CornerDownRight,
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
import { PrimaryButton, DangerButton, SecondaryButton } from "@/components/ui/button";
import FormField from "@/components/forms/FormField";
import TextArea from "@/components/forms/TextArea";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatQuantity, formatDays } from "@/utils/formatters";
import { computeLeaveCancellationBalancePreview } from "@/utils/leaveCancellationPreview";
import { formatDisplayDateTime } from "@/utils/datetime";

interface CancellationQueueItem {
  cancellationRequestID: number;
  leaveRequestID: number;
  requestNumber: string;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  employeeEmail: string;
  departmentID: number;
  departmentName: string;
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  isPaid: boolean;
  allowHalfDay: boolean;
  leaveYear: number;
  startDate: string;
  endDate: string;
  dayType: string;
  halfDayPeriod: string | null;
  requestedDays: number;
  originalReason: string;
  cancellationReason: string;
  cancellationStatus: "PENDING" | "APPROVED" | "REJECTED";
  requestDate: string;
  allocatedDays: number;
  usedDays: number;
  pendingDays: number;
  remainingDays: number;
  canApprove: number; // 0 if self-request, 1 if can process
  reviewedBy?: string | null;
  reviewedDate?: string | null;
  reviewerRemarks?: string | null;
}

interface CancellationHistoryItem {
  cancellationRequestID: number;
  cancellationStatus: string;
  cancellationReason: string;
  requestDate: string;
  reviewedBy: string | null;
  reviewedDate: string | null;
  reviewerRemarks: string | null;
}

interface RequestDetailData {
  request: CancellationQueueItem;
  balance?: {
    allocatedDays: number;
    carriedDays: number;
    adjustedDays: number;
    usedDays: number;
    pendingDays: number;
    totalEntitlement: number;
    remainingDays: number;
  };
  history: CancellationHistoryItem[];
  canApprove: boolean;
}

interface DashboardSummary {
  pendingCount: number;
  approvedTodayCount: number;
  rejectedTodayCount: number;
  totalReviewedCount: number;
}

// Converts data through normalize queue item into the expected format.
function normalizeQueueItem(raw: Record<string, unknown>): CancellationQueueItem {
  return {
    cancellationRequestID: Number(raw.CancellationRequestID ?? raw.cancellationRequestID ?? raw.id ?? 0),
    leaveRequestID: Number(raw.LeaveRequestID ?? raw.leaveRequestID ?? 0),
    requestNumber: String(raw.RequestNumber ?? raw.requestNumber ?? ""),
    employeeID: Number(raw.EmployeeID ?? raw.employeeID ?? 0),
    employeeNumber: String(raw.EmployeeNumber ?? raw.employeeNumber ?? ""),
    employeeName: String(raw.EmployeeName ?? raw.employeeName ?? ""),
    employeeEmail: String(raw.EmployeeEmail ?? raw.employeeEmail ?? ""),
    departmentID: Number(raw.DepartmentID ?? raw.departmentID ?? 0),
    departmentName: String(raw.DepartmentName ?? raw.departmentName ?? "General"),
    leaveTypeID: Number(raw.LeaveTypeID ?? raw.leaveTypeID ?? 0),
    leaveTypeCode: String(raw.LeaveTypeCode ?? raw.leaveTypeCode ?? ""),
    leaveTypeName: String(raw.LeaveTypeName ?? raw.leaveTypeName ?? ""),
    isPaid: Boolean(raw.IsPaid ?? raw.isPaid ?? true),
    allowHalfDay: Boolean(raw.AllowHalfDay ?? raw.allowHalfDay ?? true),
    leaveYear: Number(raw.LeaveYear ?? raw.leaveYear ?? new Date().getFullYear()),
    startDate: String(raw.StartDate ?? raw.startDate ?? "").split("T")[0],
    endDate: String(raw.EndDate ?? raw.endDate ?? "").split("T")[0],
    dayType: String(raw.DayType ?? raw.dayType ?? "FULL_DAY"),
    halfDayPeriod: (raw.HalfDayPeriod ?? raw.halfDayPeriod ?? null) as string | null,
    requestedDays: Number(raw.RequestedDays ?? raw.requestedDays ?? 0),
    originalReason: String(raw.OriginalReason ?? raw.originalReason ?? ""),
    cancellationReason: String(raw.CancellationReason ?? raw.cancellationReason ?? ""),
    cancellationStatus: String(raw.CancellationStatus ?? raw.cancellationStatus ?? "PENDING") as CancellationQueueItem["cancellationStatus"],
    requestDate: String(raw.RequestDate ?? raw.requestDate ?? ""),
    allocatedDays: Number(raw.AllocatedDays ?? raw.allocatedDays ?? 0),
    usedDays: Number(raw.UsedDays ?? raw.usedDays ?? 0),
    pendingDays: Number(raw.PendingDays ?? raw.pendingDays ?? 0),
    remainingDays: Number(raw.RemainingDays ?? raw.remainingDays ?? 0),
    canApprove: Number(raw.CanApprove ?? raw.canApprove ?? 1),
    reviewedBy: (raw.ReviewedBy ?? raw.reviewedBy ?? null) as string | null,
    reviewedDate: (raw.ReviewedDate ?? raw.reviewedDate ?? null) as string | null,
    reviewerRemarks: (raw.ReviewerRemarks ?? raw.reviewerRemarks ?? null) as string | null,
  };
}

// Renders the leave cancellation approvals page interface and coordinates its data and user interactions.
export default function LeaveCancellationApprovalsPage() {
  const toast = useAppToast();
  const [loading, setLoading] = useState(true);
  const [loadKey, setLoadKey] = useState(0);
  const [queue, setQueue] = useState<CancellationQueueItem[]>([]);
  const [summary, setSummary] = useState<DashboardSummary | null>(null);
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters
  const [statusFilter, setStatusFilter] = useState<"PENDING" | "APPROVED" | "REJECTED" | "ALL">("PENDING");
  const [searchQuery, setSearchQuery] = useState("");
  const [departmentFilter, setDepartmentFilter] = useState<string>("ALL");
  const [leaveTypeFilter, setLeaveTypeFilter] = useState<string>("ALL");

  // Detail Modal
  const [detailItem, setDetailItem] = useState<RequestDetailData | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);

  // Decision Modal
  const [decisionModalItem, setDecisionModalItem] = useState<CancellationQueueItem | null>(null);
  const [decisionType, setDecisionType] = useState<"APPROVE" | "REJECT">("APPROVE");
  const [reviewerRemarks, setReviewerRemarks] = useState("");
  const [processing, startProcessing] = useTransition();

  // Load Queue & Summary
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for fetch data.
    async function fetchData() {
      setLoading(true);
      setErrorMsg(null);
      try {
        const base = await getApiBaseUrl();

        // Load Queue
        const resQueue = await fetch(`${base}/api/LeaveCancellation/GetCancellationApprovalQueue`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            status: statusFilter !== "ALL" ? statusFilter : null,
            cancellationStatus: statusFilter !== "ALL" ? statusFilter : null,
            departmentId: departmentFilter !== "ALL" ? Number(departmentFilter) : null,
            leaveTypeId: leaveTypeFilter !== "ALL" ? Number(leaveTypeFilter) : null,
            searchQuery: searchQuery.trim() || null,
          }),
        });

        if (!resQueue.ok) {
          const text = await resQueue.text();
          let err = "Failed to load cancellation approval queue.";
          try {
            const parsed = JSON.parse(text);
            err = parsed.message || parsed.error || err;
          } catch {
            if (resQueue.status === 401) {
              err = "Access denied (401). AccessID 5005 is required.";
            } else if (resQueue.status === 404) {
              err = "Endpoint /LeaveCancellation/GetCancellationApprovalQueue was not found (404).";
            }
          }
          throw new Error(err);
        }

        const dataQueue = await resQueue.json();
        if (ignore) return;

        if (Array.isArray(dataQueue)) {
          setQueue(dataQueue.map(normalizeQueueItem));
        }

        // Load Summary
        try {
          const resSummary = await fetch(`${base}/api/LeaveCancellation/GetDashboardSummary`, {
            method: "GET",
            credentials: "include",
          });
          if (resSummary.ok) {
            const dataSummary = await resSummary.json();
            if (!ignore) {
              setSummary({
                pendingCount: Number(dataSummary.pendingCount ?? dataSummary.PendingCount ?? 0),
                approvedTodayCount: Number(
                  dataSummary.approvedTodayCount ??
                  dataSummary.ApprovedTodayCount ??
                  dataSummary.approvedCount ??
                  dataSummary.ApprovedCount ??
                  0
                ),
                rejectedTodayCount: Number(
                  dataSummary.rejectedTodayCount ??
                  dataSummary.RejectedTodayCount ??
                  dataSummary.rejectedCount ??
                  dataSummary.RejectedCount ??
                  0
                ),
                totalReviewedCount: Number(
                  dataSummary.totalReviewedCount ??
                  dataSummary.TotalReviewedCount ??
                  dataSummary.totalCount ??
                  dataSummary.TotalCount ??
                  0
                ),
              });
            }
          }
        } catch {
          // Non-critical if summary fails
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading cancellation approval queue."));
        }
      } finally {
        if (!ignore) setLoading(false);
      }
    }

    fetchData();

    return () => {
      ignore = true;
    };
  }, [loadKey, departmentFilter, leaveTypeFilter, searchQuery, statusFilter]);

  // Derived filter options
  const availableDepartments = useMemo(() => {
    const map = new Map<number, string>();
    queue.forEach((q) => {
      if (q.departmentID && q.departmentName) {
        map.set(q.departmentID, q.departmentName);
      }
    });
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [queue]);

  const availableLeaveTypes = useMemo(() => {
    const map = new Map<number, string>();
    queue.forEach((q) => {
      if (q.leaveTypeID && q.leaveTypeName) {
        map.set(q.leaveTypeID, q.leaveTypeName);
      }
    });
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [queue]);

  // Fetch Full Detail
  const handleViewDetail = async (item: CancellationQueueItem) => {
    setLoadingDetail(true);
    setDetailItem({
      request: item,
      balance: undefined,
      history: [],
      canApprove: item.canApprove !== 0,
    });

    try {
      const base = await getApiBaseUrl();
      const res = await fetch(`${base}/api/LeaveCancellation/GetCancellationRequestById?cancellationRequestId=${item.cancellationRequestID}`, {
        method: "GET",
        credentials: "include",
      });

      if (!res.ok) {
        const text = await res.text();
        let err = "Failed to load cancellation details.";
        try {
          const parsed = JSON.parse(text);
          err = parsed.message || parsed.error || err;
        } catch {
          // ignore
        }
        throw new Error(err);
      }

      const data = await res.json();
      const rawReq = data.request || data.cancellationRequest || data.data || {};
      const normalized = normalizeQueueItem(rawReq);

      const mergedRequest: CancellationQueueItem = {
        ...item,
        ...normalized,
        requestNumber: normalized.requestNumber || item.requestNumber,
        employeeName: normalized.employeeName || item.employeeName,
        employeeNumber: normalized.employeeNumber || item.employeeNumber,
        leaveTypeName: normalized.leaveTypeName || item.leaveTypeName,
        leaveTypeCode: normalized.leaveTypeCode || item.leaveTypeCode,
        departmentName: (normalized.departmentName && normalized.departmentName !== "General") ? normalized.departmentName : item.departmentName,
        cancellationReason: normalized.cancellationReason || item.cancellationReason,
        startDate: normalized.startDate || item.startDate,
        endDate: normalized.endDate || item.endDate,
        requestedDays: normalized.requestedDays > 0 ? normalized.requestedDays : item.requestedDays,
      };

      setDetailItem({
        request: mergedRequest,
        balance: data.balance
          ? {
              allocatedDays: Number(data.balance.AllocatedDays ?? data.balance.allocatedDays ?? 0),
              carriedDays: Number(data.balance.CarriedDays ?? data.balance.carriedDays ?? 0),
              adjustedDays: Number(data.balance.AdjustedDays ?? data.balance.adjustedDays ?? 0),
              usedDays: Number(data.balance.UsedDays ?? data.balance.usedDays ?? 0),
              pendingDays: Number(data.balance.PendingDays ?? data.balance.pendingDays ?? 0),
              totalEntitlement: Number(data.balance.TotalEntitlement ?? data.balance.totalEntitlement ?? 0),
              remainingDays: Number(data.balance.RemainingDays ?? data.balance.remainingDays ?? 0),
            }
          : undefined,
        history: Array.isArray(data.history)
          ? data.history.map((h: Record<string, unknown>) => ({
              cancellationRequestID: Number(h.CancellationRequestID ?? h.cancellationRequestID ?? 0),
              cancellationStatus: String(h.CancellationStatus ?? h.cancellationStatus ?? ""),
              cancellationReason: String(h.CancellationReason ?? h.cancellationReason ?? ""),
              requestDate: String(h.RequestDate ?? h.requestDate ?? ""),
              reviewedBy: (h.ReviewedBy ?? h.reviewedBy ?? null) as string | null,
              reviewedDate: (h.ReviewedDate ?? h.reviewedDate ?? null) as string | null,
              reviewerRemarks: (h.ReviewerRemarks ?? h.reviewerRemarks ?? null) as string | null,
            }))
          : [],
        canApprove: Boolean(rawReq.CanApprove ?? rawReq.canApprove ?? (item.canApprove !== 0)),
      });
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error loading detail."));
    } finally {
      setLoadingDetail(false);
    }
  };

  // Open Decision Modal
  const handleOpenDecision = (item: CancellationQueueItem, type: "APPROVE" | "REJECT") => {
    setDecisionModalItem(item);
    setDecisionType(type);
    setReviewerRemarks("");
  };

  // Submit Decision
  const handleProcessDecision = () => {
    if (!decisionModalItem) return;

    if (decisionType === "REJECT" && !reviewerRemarks.trim()) {
      setErrorMsg("Reviewer remarks are required when rejecting a cancellation request.");
      return;
    }

    startProcessing(async () => {
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveCancellation/ProcessCancellationDecision`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            cancellationRequestId: decisionModalItem.cancellationRequestID,
            decision: decisionType,
            reviewerRemarks: reviewerRemarks.trim() || (decisionType === "APPROVE" ? "Approved leave cancellation." : ""),
          }),
        });

        const data = await res.json();
        if (!res.ok) {
          throw new Error(data.message || "Failed to process decision.");
        }

        setSuccessMsg(data.message || `Leave cancellation successfully ${decisionType === "APPROVE" ? "approved" : "rejected"}!`);
        setDecisionModalItem(null);
        setReviewerRemarks("");
        setDetailItem(null);
        setLoadKey((prev) => prev + 1);
      } catch (err: unknown) {
        setErrorMsg(normalizeApiError(err, "Error submitting decision."));
      }
    });
  };

  const columns: ColumnDef<CancellationQueueItem>[] = [
    {
      key: "requestNumber",
      header: "Request #",
      render: (item) => (
        <span className="font-mono font-medium text-slate-900 whitespace-nowrap">
          {item.requestNumber || `#${item.leaveRequestID}`}
        </span>
      ),
    },
    {
      key: "employee",
      header: "Employee",
      render: (item) => (
        <div className="whitespace-nowrap">
          <div className="font-semibold text-slate-900 leading-tight">{item.employeeName}</div>
          <div className="text-[10px] text-slate-400 flex items-center gap-1">
            <span>{item.employeeNumber}</span>
            <span>•</span>
            <span>{item.departmentName}</span>
          </div>
        </div>
      ),
    },
    {
      key: "leaveType",
      header: "Leave Type",
      render: (item) => (
        <div>
          <div className="font-medium text-slate-900 leading-tight">{item.leaveTypeName}</div>
          <div className="text-[10px] text-slate-400">{item.leaveTypeCode}</div>
        </div>
      ),
    },
    {
      key: "period",
      header: "Period",
      render: (item) => (
        <div className="whitespace-nowrap">
          <div className="font-medium text-slate-900 leading-tight">
            {item.startDate} {item.startDate !== item.endDate ? `to ${item.endDate}` : ""}
          </div>
          <div className="text-[10px] text-slate-400">
            {item.dayType === "HALF_DAY"
              ? `Half Day (${item.halfDayPeriod === "FIRST_HALF" ? "Morning" : "Afternoon"})`
              : "Full Day"}
          </div>
        </div>
      ),
    },
    {
      key: "days",
      header: "Days",
      render: (item) => (
        <span className="font-bold text-slate-900 whitespace-nowrap">
          {formatDays(item.requestedDays, "short")}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (item) => <StatusBadge status={item.cancellationStatus} dot />,
    },
    {
      key: "cancellationReason",
      header: "Cancellation Reason",
      render: (item) => (
        <span className="max-w-xs truncate text-slate-700 block" title={item.cancellationReason}>
          {item.cancellationReason}
        </span>
      ),
    },
    {
      key: "requestDate",
      header: "Requested On",
      render: (item) => (
        <span className="text-[10.5px] text-slate-500 whitespace-nowrap">
          {item.requestDate ? item.requestDate.split("T")[0] : "—"}
        </span>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (item) => (
        <div className="flex items-center justify-end gap-1 whitespace-nowrap">
          <SecondaryButton
            size="sm"
            onClick={() => handleViewDetail(item)}
            className="text-[11px] h-7 px-2"
          >
            Review
          </SecondaryButton>

          {item.cancellationStatus === "PENDING" && (
            <>
              {item.canApprove === 0 && (
                <span
                  className="inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded text-[10px] font-medium bg-amber-50 text-amber-800 border border-amber-200"
                  title="Notice: This is your own request (testing mode active)."
                >
                  <ShieldAlert className="w-2.5 h-2.5 text-amber-600" />
                  Self
                </span>
              )}
              <PrimaryButton
                size="sm"
                onClick={() => handleOpenDecision(item, "APPROVE")}
                className="text-[11px] h-7 px-2 bg-emerald-600 hover:bg-emerald-700"
              >
                <CheckCircle2 className="w-3 h-3 mr-1" />
                Approve
              </PrimaryButton>
              <DangerButton
                size="sm"
                onClick={() => handleOpenDecision(item, "REJECT")}
                className="text-[11px] h-7 px-2"
              >
                <XCircle className="w-3 h-3 mr-1" />
                Reject
              </DangerButton>
            </>
          )}
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.LEAVE_CANCELLATION_APPROVALS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<FileX2 className="w-4 h-4 text-amber-400" />}
          breadcrumbs={["Leave Management", "Cancellation Approvals"]}
          pageTitle="Leave Cancellation Approvals"
          description="Review and process employee requests to cancel previously approved leaves"
          onRefresh={() => setLoadKey((prev) => prev + 1)}
          isRefreshing={loading}
        />

        {/* Top Metric Cards */}
        <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
          <button
            type="button"
            onClick={() => setStatusFilter("PENDING")}
            className="text-left w-full cursor-pointer"
          >
            {/* Groups related information and controls into a visual section. */}
            <AppCard
              className={`p-3 transition-all ${
                statusFilter === "PENDING"
                  ? "border-amber-400 bg-amber-50/70 ring-2 ring-amber-400/50"
                  : "hover:bg-slate-50"
              }`}
            >
              <div className="flex items-center justify-between">
                <span className="text-[11px] font-semibold uppercase tracking-wider text-amber-700">Pending Requests</span>
                <Clock className="w-4 h-4 text-amber-600" />
              </div>
              <div className="text-xl font-bold mt-1 text-slate-900">{summary?.pendingCount ?? queue.length}</div>
              <div className="text-[10px] text-amber-700/80 mt-0.5">Awaiting decision • Click to filter</div>
            </AppCard>
          </button>

          <button
            type="button"
            onClick={() => setStatusFilter("APPROVED")}
            className="text-left w-full cursor-pointer"
          >
            {/* Groups related information and controls into a visual section. */}
            <AppCard
              className={`p-3 transition-all ${
                statusFilter === "APPROVED"
                  ? "border-emerald-400 bg-emerald-50/70 ring-2 ring-emerald-400/50"
                  : "hover:bg-slate-50"
              }`}
            >
              <div className="flex items-center justify-between">
                <span className="text-[11px] font-semibold uppercase tracking-wider text-emerald-700">Approved Today</span>
                <CheckCircle2 className="w-4 h-4 text-emerald-600" />
              </div>
              <div className="text-xl font-bold mt-1 text-slate-900">{summary?.approvedTodayCount ?? 0}</div>
              <div className="text-[10px] text-emerald-700/80 mt-0.5">Quota restored • Click to filter</div>
            </AppCard>
          </button>

          <button
            type="button"
            onClick={() => setStatusFilter("REJECTED")}
            className="text-left w-full cursor-pointer"
          >
            {/* Groups related information and controls into a visual section. */}
            <AppCard
              className={`p-3 transition-all ${
                statusFilter === "REJECTED"
                  ? "border-rose-400 bg-rose-50/70 ring-2 ring-rose-400/50"
                  : "hover:bg-slate-50"
              }`}
            >
              <div className="flex items-center justify-between">
                <span className="text-[11px] font-semibold uppercase tracking-wider text-rose-700">Rejected Today</span>
                <XCircle className="w-4 h-4 text-rose-600" />
              </div>
              <div className="text-xl font-bold mt-1 text-slate-900">{summary?.rejectedTodayCount ?? 0}</div>
              <div className="text-[10px] text-rose-700/80 mt-0.5">Remained approved • Click to filter</div>
            </AppCard>
          </button>

          <button
            type="button"
            onClick={() => setStatusFilter("ALL")}
            className="text-left w-full cursor-pointer"
          >
            {/* Groups related information and controls into a visual section. */}
            <AppCard
              className={`p-3 transition-all ${
                statusFilter === "ALL"
                  ? "border-slate-400 bg-slate-100 ring-2 ring-slate-400/50"
                  : "hover:bg-slate-50"
              }`}
            >
              <div className="flex items-center justify-between">
                <span className="text-[11px] font-semibold uppercase tracking-wider text-slate-500">Total Processed</span>
                <Users className="w-4 h-4 text-slate-400" />
              </div>
              <div className="text-xl font-bold mt-1 text-slate-900">{summary?.totalReviewedCount ?? 0}</div>
              <div className="text-[10px] text-slate-500 mt-0.5">All requests • Click to view all</div>
            </AppCard>
          </button>
        </div>

        {/* Toolbar & Filter Bar */}
        <PageToolbar
          searchValue={searchQuery}
          onSearchChange={setSearchQuery}
          searchPlaceholder="Search employee, request #, reason..."
          count={queue.length}
          countLabel="cancellation requests"
          filters={
            <div className="flex flex-wrap items-center gap-2">
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value as "PENDING" | "APPROVED" | "REJECTED" | "ALL")}
                className="px-2.5 py-1.5 rounded-lg border border-slate-300 bg-white text-slate-900 text-xs focus:outline-none focus:ring-2 focus:ring-blue-500 font-medium"
              >
                <option value="PENDING">Pending Only</option>
                <option value="APPROVED">Approved Only</option>
                <option value="REJECTED">Rejected Only</option>
                <option value="ALL">All Statuses</option>
              </select>

              <select
                value={departmentFilter}
                onChange={(e) => setDepartmentFilter(e.target.value)}
                className="px-2.5 py-1.5 rounded-lg border border-slate-300 bg-white text-slate-900 text-xs focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Departments</option>
                {availableDepartments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>

              <select
                value={leaveTypeFilter}
                onChange={(e) => setLeaveTypeFilter(e.target.value)}
                className="px-2.5 py-1.5 rounded-lg border border-slate-300 bg-white text-slate-900 text-xs focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Leave Types</option>
                {availableLeaveTypes.map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name}
                  </option>
                ))}
              </select>
            </div>
          }
        />

        {/* Data Table */}
        <DataTable<CancellationQueueItem>
          data={queue}
          columns={columns}
          isLoading={loading}
          rowKey={(item, idx) => `canc-appr-${item.cancellationRequestID ?? idx}-${idx}`}
          emptyTitle="No Cancellation Requests"
          emptyDescription={
            searchQuery || departmentFilter !== "ALL" || leaveTypeFilter !== "ALL"
              ? "No cancellation requests match your search filters."
              : statusFilter === "PENDING"
              ? "All employee leave cancellation requests have been reviewed."
              : "No cancellation requests found in this status."
          }
        />

        {/* Details Dialog */}
        <DetailsDialog
          open={!!detailItem || loadingDetail}
          onOpenChange={(open) => {
            if (!open) setDetailItem(null);
          }}
          title={
            detailItem
              ? `Cancellation Request for ${detailItem.request.requestNumber || `#${detailItem.request.leaveRequestID}`}`
              : "Cancellation Request Details"
          }
          maxWidth="max-w-2xl"
          actions={
            detailItem ? (
              detailItem.request.cancellationStatus === "PENDING" ? (
                <div className="flex flex-wrap items-center gap-2">
                  {detailItem.request.canApprove === 0 && (
                    <span className="text-xs font-medium text-amber-700 bg-amber-50 px-2.5 py-1.5 rounded-lg border border-amber-200 flex items-center gap-1">
                      <ShieldAlert className="w-3.5 h-3.5 text-amber-600" />
                      Self-Request (Testing)
                    </span>
                  )}
                  <DangerButton
                    onClick={() => {
                      const req = detailItem.request;
                      setDetailItem(null);
                      handleOpenDecision(req, "REJECT");
                    }}
                  >
                    Reject Cancellation
                  </DangerButton>
                  <PrimaryButton
                    onClick={() => {
                      const req = detailItem.request;
                      setDetailItem(null);
                      handleOpenDecision(req, "APPROVE");
                    }}
                    className="bg-emerald-600 hover:bg-emerald-700"
                  >
                    Approve Cancellation
                  </PrimaryButton>
                </div>
              ) : (
                <StatusBadge status={detailItem.request.cancellationStatus} size="md" dot />
              )
            ) : null
          }
        >
          {loadingDetail && !detailItem ? (
            <div className="p-8 text-center text-sm text-slate-500 animate-pulse">Loading request details...</div>
          ) : detailItem ? (
            <div className="space-y-4">
              {/* Employee & Leave Header Banner */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 p-3.5 bg-slate-50 rounded-xl border border-slate-200/80 text-xs">
                <div>
                  <span className="text-slate-400 uppercase font-semibold">Employee:</span>
                  <div className="font-bold text-slate-900 text-sm">{detailItem.request.employeeName || "Employee"}</div>
                  <div className="text-slate-500">
                    {detailItem.request.employeeNumber ? `${detailItem.request.employeeNumber} • ` : ""}{detailItem.request.departmentName || "General"}
                  </div>
                </div>
                <div>
                  <span className="text-slate-400 uppercase font-semibold">Leave Type:</span>
                  <div className="font-bold text-slate-900 text-sm">
                    {detailItem.request.leaveTypeName || "Leave Type"}{detailItem.request.leaveTypeCode ? ` (${detailItem.request.leaveTypeCode})` : ""}
                  </div>
                  <div className="text-slate-500">
                    {detailItem.request.startDate} {detailItem.request.startDate && detailItem.request.startDate !== detailItem.request.endDate ? `to ${detailItem.request.endDate}` : ""} ({detailItem.request.requestedDays} day(s))
                  </div>
                </div>
              </div>

              {/* Balance Restoration Preview */}
              {detailItem.balance && (() => {
                const preview = computeLeaveCancellationBalancePreview(
                  detailItem.request.cancellationStatus,
                  detailItem.request.requestedDays,
                  detailItem.balance
                );
                return (
                  <div className="p-3.5 bg-indigo-50/60 rounded-xl border border-indigo-100 text-xs space-y-2">
                    <div className="font-bold text-indigo-900 flex items-center justify-between">
                      <span>Leave Balance &amp; Restoration Preview</span>
                      <span className="text-indigo-600 font-mono">Year {detailItem.request.leaveYear}</span>
                    </div>
                    <div className="grid grid-cols-3 gap-2 text-center pt-1">
                      <div className="bg-white p-2 rounded-lg border border-indigo-100">
                        <span className="text-slate-500 text-[10px] uppercase font-semibold block">Total Entitlement</span>
                        <span className="font-bold text-slate-900 text-sm">{formatQuantity(preview.totalEntitlement)}</span>
                      </div>
                      <div className="bg-white p-2 rounded-lg border border-indigo-100">
                        <span className="text-slate-500 text-[10px] uppercase font-semibold block">Current Used</span>
                        <span className="font-bold text-rose-600 text-sm">{formatQuantity(preview.currentUsedDays)}</span>
                      </div>
                      <div className="bg-white p-2 rounded-lg border border-indigo-100">
                        <span className="text-slate-500 text-[10px] uppercase font-semibold block">Current Available</span>
                        <span className="font-bold text-emerald-600 text-sm">{formatQuantity(preview.currentAvailableDays)}</span>
                      </div>
                    </div>
                    <div className="text-[11px] text-indigo-700 bg-white/70 p-2 rounded-md border border-indigo-100 flex items-center gap-1.5">
                      <CornerDownRight className="w-3.5 h-3.5 text-indigo-600 shrink-0" />
                      {preview.status === "PENDING" ? (
                        preview.restorableDays > 0 ? (
                          <span>
                            Approving this cancellation will reduce Used Days from{" "}
                            <strong>{formatDays(preview.currentUsedDays, "long")}</strong> to{" "}
                            <strong>{formatDays(preview.projectedUsedDays, "long")}</strong> (restoring{" "}
                            <strong>{formatDays(preview.restorableDays, "long")}</strong>), increasing Available Days from{" "}
                            <strong>{formatDays(preview.currentAvailableDays, "long")}</strong> to{" "}
                            <strong>{formatDays(preview.projectedAvailableDays, "long")}</strong>.
                          </span>
                        ) : (
                          <span>
                            Current Used Days is 0, so approving this cancellation will keep Used Days at{" "}
                            <strong>{formatDays(preview.currentUsedDays, "long")}</strong> and Available Days at{" "}
                            <strong>{formatDays(preview.currentAvailableDays, "long")}</strong>.
                          </span>
                        )
                      ) : (
                        <span>{preview.summaryText}</span>
                      )}
                    </div>
                  </div>
                );
              })()}

              {/* Cancellation Reason */}
              <div className="space-y-1 text-xs">
                <span className="font-semibold text-slate-700 uppercase tracking-wider block">
                  Cancellation Reason (from Employee):
                </span>
                <div className="p-3 bg-amber-50/60 rounded-xl border border-amber-200 text-amber-900 text-xs leading-relaxed">
                  {detailItem.request.cancellationReason}
                </div>
              </div>

              {/* Original Reason */}
              {detailItem.request.originalReason && (
                <div className="space-y-1 text-xs">
                  <span className="font-semibold text-slate-500 uppercase tracking-wider block">
                    Original Leave Reason:
                  </span>
                  <div className="p-2.5 bg-slate-50 rounded-lg border border-slate-200 text-slate-600 text-xs">
                    {detailItem.request.originalReason}
                  </div>
                </div>
              )}

              {/* Prior History */}
              {detailItem.history && detailItem.history.length > 0 && (
                <div className="space-y-2 text-xs border-t border-slate-100 pt-3">
                  <span className="font-semibold text-slate-700 uppercase tracking-wider block">
                    Cancellation Audit History:
                  </span>
                  <div className="space-y-2 max-h-36 overflow-y-auto pr-1">
                    {detailItem.history.map((hist, idx) => (
                      <div
                        key={
                          hist.cancellationRequestID != null
                            ? `cancellation-history-${hist.cancellationRequestID}-${hist.cancellationStatus}-${idx}`
                            : `cancellation-history-index-${idx}`
                        }
                        className="p-2.5 rounded-lg border border-slate-200 bg-slate-50 text-[11px] space-y-1"
                      >
                        <div className="flex items-center justify-between font-semibold">
                          <StatusBadge status={hist.cancellationStatus} size="sm" />
                          <span className="text-slate-400 font-normal">
                            {hist.reviewedDate ? formatDisplayDateTime(hist.reviewedDate) : "Pending"}
                          </span>
                        </div>
                        {hist.reviewedBy && (
                          <div className="text-slate-500">Reviewed by: {hist.reviewedBy}</div>
                        )}
                        {hist.reviewerRemarks && (
                          <div className="text-slate-700 bg-white p-1.5 rounded border border-slate-100">
                            {hist.reviewerRemarks}
                          </div>
                        )}
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>
          ) : null}
        </DetailsDialog>

        {/* Decision Modal (Approve / Reject) */}
        {decisionModalItem && (
          <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-3 sm:p-4">
            <div className="bg-white rounded-2xl border border-slate-200 shadow-xl max-w-md w-full p-4 sm:p-5 space-y-3 animate-in fade-in duration-200">
              <div
                className={`flex items-center gap-2 ${
                  decisionType === "APPROVE" ? "text-emerald-600" : "text-rose-600"
                }`}
              >
                {decisionType === "APPROVE" ? (
                  <CheckCircle2 className="w-5 h-5" />
                ) : (
                  <XCircle className="w-5 h-5" />
                )}
                <h3 className="text-lg font-bold text-slate-900">
                  {decisionType === "APPROVE" ? "Approve Leave Cancellation" : "Reject Leave Cancellation"}
                </h3>
              </div>

              <div
                className={`p-3 rounded-lg text-xs space-y-1.5 ${
                  decisionType === "APPROVE"
                    ? "bg-emerald-50 border border-emerald-200 text-emerald-950"
                    : "bg-rose-50 border border-rose-200 text-rose-950"
                }`}
              >
                <div className="font-semibold">
                  Request: {decisionModalItem.requestNumber} ({decisionModalItem.leaveTypeName})
                </div>
                <div>
                  Employee: <strong>{decisionModalItem.employeeName}</strong> ({decisionModalItem.employeeNumber})
                </div>
                <div>
                  Period: <strong>{decisionModalItem.startDate}</strong> to <strong>{decisionModalItem.endDate}</strong> ({decisionModalItem.requestedDays} day(s))
                </div>
                <div className="pt-1 border-t border-slate-200/50 text-[11px]">
                  {decisionType === "APPROVE" ? (
                    <span>
                      Approving will mark the leave request as <strong>CANCELLED</strong> and restore{" "}
                      <strong>{decisionModalItem.requestedDays} working day(s)</strong> back to the employee&apos;s available quota.
                    </span>
                  ) : (
                    <span>
                      Rejecting will return the original leave request to <strong>APPROVED</strong>. Leave balances will remain unchanged.
                    </span>
                  )}
                </div>
              </div>

              {/* Reviewer Remarks */}
              <FormField
                label={`Reviewer Remarks ${decisionType === "REJECT" ? "(Mandatory)" : "(Optional)"}`}
                required={decisionType === "REJECT"}
              >
                <TextArea
                  rows={3}
                  maxLength={500}
                  placeholder={
                    decisionType === "REJECT"
                      ? "Explain why this leave cancellation request is being rejected..."
                      : "Add any optional comments for this approval..."
                  }
                  value={reviewerRemarks}
                  onChange={(e) => setReviewerRemarks(e.target.value)}
                />
              </FormField>

              <div className="flex items-center justify-end gap-2 pt-2">
                <SecondaryButton
                  disabled={processing}
                  onClick={() => {
                    setDecisionModalItem(null);
                    setReviewerRemarks("");
                  }}
                >
                  Dismiss
                </SecondaryButton>
                {decisionType === "APPROVE" ? (
                  <PrimaryButton
                    disabled={processing}
                    onClick={handleProcessDecision}
                    className="bg-emerald-600 hover:bg-emerald-700"
                  >
                    {processing ? "Processing..." : "Confirm Approval"}
                  </PrimaryButton>
                ) : (
                  <DangerButton
                    disabled={processing}
                    onClick={handleProcessDecision}
                  >
                    {processing ? "Processing..." : "Confirm Rejection"}
                  </DangerButton>
                )}
              </div>
            </div>
          </div>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

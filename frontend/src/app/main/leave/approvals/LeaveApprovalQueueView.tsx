"use client";
// Renders the approvals page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useTransition, useCallback } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import {
  FileCheck2,
  Download,
  Building2,
  ListFilter,
  Users,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { usePermissions } from "@/Contexts/PermissionContext";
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
import { OutlineButton, TextButton } from "@/components/ui/button";

interface ApprovalQueueItem {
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
  requiresDocument: boolean;
  leaveYear: number;
  startDate: string;
  endDate: string;
  dayType: string;
  halfDayPeriod: string | null;
  requestedDays: number;
  leaveReason: string;
  hasAttachment: boolean;
  supportingDocumentPath: string | null;
  requestStatus: "PENDING_MANAGER" | "PENDING_HR" | "APPROVED" | "REJECTED" | "RETURNED" | "CANCELLED" | "DRAFT";
  currentApprovalLevel: number;
  submittedDate: string;
  allocatedDays: number;
  pendingDays: number;
  usedDays: number;
  remainingDays: number;
  managerRelationship?: string;
  l1ApproverRole?: string;
  l1ApproverName?: string;
  l1DecisionDate?: string;
  l1Remarks?: string;
}

interface ApprovalHistoryItem {
  leaveApprovalID: number;
  leaveRequestID: number;
  approvalLevel: number;
  approvalCycle: number;
  approverEmployeeID: number | null;
  approverLoginID: string;
  approverRole: string;
  approverName: string;
  decision: "APPROVED" | "REJECTED" | "RETURNED";
  comments: string | null;
  previousRequestStatus: string;
  newRequestStatus: string;
  decisionDate: string;
}

interface RequestDetailData {
  request: ApprovalQueueItem;
  balance?: {
    allocatedDays: number;
    carriedDays: number;
    adjustedDays: number;
    usedDays: number;
    pendingDays: number;
    totalEntitlement: number;
    remainingDays: number;
  };
  history: ApprovalHistoryItem[];
  canManagerApprove?: boolean;
  canHRApprove?: boolean;
}

interface DashboardSummary {
  pendingManagerCount: number;
  pendingHRCount: number;
  approvedTodayCount: number;
  rejectedTodayCount: number;
  returnedTodayCount: number;
  totalActionableCount: number;
}

// Converts data through normalize queue item into the expected format.
function normalizeQueueItem(raw: Record<string, unknown>): ApprovalQueueItem {
  let status = String(raw.RequestStatus ?? raw.requestStatus ?? "PENDING_MANAGER").toUpperCase();
  if (status === "PENDING") status = "PENDING_MANAGER";

  const resolvedId = Number(
    raw.LeaveRequestID ??
    raw.leaveRequestID ??
    raw.LeaveRequestId ??
    raw.leaveRequestId ??
    raw.leaverequestid ??
    raw.requestId ??
    raw.RequestID ??
    raw.id ??
    raw.ID ??
    0
  );

  return {
    leaveRequestID: resolvedId,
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
    requiresDocument: Boolean(raw.RequiresDocument ?? raw.requiresDocument ?? false),
    leaveYear: Number(raw.LeaveYear ?? raw.leaveYear ?? new Date().getFullYear()),
    startDate: String(raw.StartDate ?? raw.startDate ?? "").split("T")[0],
    endDate: String(raw.EndDate ?? raw.endDate ?? "").split("T")[0],
    dayType: String(raw.DayType ?? raw.dayType ?? "FULL_DAY"),
    halfDayPeriod: (raw.HalfDayPeriod ?? raw.halfDayPeriod ?? null) as string | null,
    requestedDays: Number(raw.RequestedDays ?? raw.requestedDays ?? 0),
    leaveReason: String(raw.LeaveReason ?? raw.leaveReason ?? raw.Reason ?? ""),
    hasAttachment: Boolean(raw.HasAttachment ?? raw.hasAttachment ?? (raw.AttachmentPath != null)),
    supportingDocumentPath: (raw.SupportingDocumentPath ?? raw.supportingDocumentPath ?? raw.AttachmentPath ?? null) as string | null,
    requestStatus: status as ApprovalQueueItem["requestStatus"],
    currentApprovalLevel: Number(raw.CurrentApprovalLevel ?? raw.currentApprovalLevel ?? 1),
    submittedDate: String(raw.SubmittedDate ?? raw.submittedDate ?? ""),
    allocatedDays: Number(raw.AllocatedDays ?? raw.allocatedDays ?? 0),
    pendingDays: Number(raw.PendingDays ?? raw.pendingDays ?? 0),
    usedDays: Number(raw.UsedDays ?? raw.usedDays ?? 0),
    remainingDays: Number(raw.RemainingDays ?? raw.remainingDays ?? 0),
    managerRelationship: (raw.ManagerRelationship ?? raw.managerRelationship ?? undefined) as string | undefined,
    l1ApproverRole: (raw.L1ApproverRole ?? raw.l1ApproverRole ?? undefined) as string | undefined,
    l1ApproverName: (raw.L1ApproverName ?? raw.l1ApproverName ?? undefined) as string | undefined,
    l1DecisionDate: (raw.L1DecisionDate ?? raw.l1DecisionDate ?? undefined) as string | undefined,
    l1Remarks: (raw.L1Remarks ?? raw.l1Remarks ?? undefined) as string | undefined,
  };
}

interface LeaveApprovalsPageProps {
  forcedAuthority?: "MANAGER" | "HR";
}

// Renders the leave approvals queue view interface and coordinates its data and user interactions.
export default function LeaveApprovalQueueView({ forcedAuthority }: LeaveApprovalsPageProps = {}) {
  const pathname = usePathname();
  const router = useRouter();
  const { hasPermission, loading: permsLoading } = usePermissions();

  const forcedMode: "MANAGER" | "HR" | null =
    forcedAuthority ??
    (pathname.includes("/manager-approvals")
      ? "MANAGER"
      : pathname.includes("/hr-approvals")
      ? "HR"
      : null);

  const [selectedTab, setSelectedTab] = useState<"MANAGER" | "HR">(forcedMode ?? "MANAGER");
  const activeTab: "MANAGER" | "HR" = forcedMode ?? selectedTab;

  useEffect(() => {
    if (forcedAuthority) return;
    if (pathname === "/main/leave/approvals" && !permsLoading) {
      if (hasPermission(ACCESS_ID.MANAGER_LEAVE_APPROVALS)) {
        router.replace("/main/leave/manager-approvals");
      } else if (hasPermission(ACCESS_ID.HR_LEAVE_APPROVALS)) {
        router.replace("/main/leave/hr-approvals");
      }
    }
  }, [forcedAuthority, pathname, permsLoading, hasPermission, router]);

  const requiredPermission =
    activeTab === "HR" ? ACCESS_ID.HR_LEAVE_APPROVALS : ACCESS_ID.MANAGER_LEAVE_APPROVALS;
  const [loading, setLoading] = useState<boolean>(true);
  const [loadKey, setLoadKey] = useState<number>(0);
  const [items, setItems] = useState<ApprovalQueueItem[]>([]);
  const [summary, setSummary] = useState<DashboardSummary>({
    pendingManagerCount: 0,
    pendingHRCount: 0,
    approvedTodayCount: 0,
    rejectedTodayCount: 0,
    returnedTodayCount: 0,
    totalActionableCount: 0,
  });

  // Filter state
  const [searchQuery, setSearchQuery] = useState("");
  const [departmentFilter, setDepartmentFilter] = useState("ALL");
  const [leaveTypeFilter, setLeaveTypeFilter] = useState("ALL");
  const [statusFilter, setStatusFilter] = useState("PENDING");

  const toast = useAppToast();
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Modals
  const [viewDetail, setViewDetail] = useState<RequestDetailData | null>(null);

  // Decision Modal
  const [decisionItem, setDecisionItem] = useState<ApprovalQueueItem | null>(null);
  const [decisionType, setDecisionType] = useState<"APPROVED" | "REJECTED" | "RETURNED" | null>(null);
  const [decisionComments, setDecisionComments] = useState<string>("");
  const [processing, startTransition] = useTransition();

  // Load Dashboard Summary and Queue
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for load data.
    async function loadData() {
      setLoading(true);
      try {
        const base = await getApiBaseUrl();

        // 1. Fetch Dashboard Summary
        fetch(`${base}/api/LeaveApproval/GetDashboardSummary`, {
          credentials: "include",
        })
          .then((res) => (res.ok ? res.json() : null))
          .then((sumData) => {
            if (sumData && !ignore) {
              setSummary({
                pendingManagerCount: Number(sumData.pendingManagerCount ?? sumData.PendingManagerCount ?? 0),
                pendingHRCount: Number(sumData.pendingHRCount ?? sumData.PendingHRCount ?? 0),
                approvedTodayCount: Number(sumData.approvedTodayCount ?? sumData.ApprovedTodayCount ?? 0),
                rejectedTodayCount: Number(sumData.rejectedTodayCount ?? sumData.RejectedTodayCount ?? 0),
                returnedTodayCount: Number(sumData.returnedTodayCount ?? sumData.ReturnedTodayCount ?? 0),
                totalActionableCount: Number(sumData.totalActionableCount ?? sumData.TotalActionableCount ?? 0),
              });
            }
          })
          .catch(() => {});

        // 2. Fetch Active Queue
        const endpoint = activeTab === "MANAGER" ? "GetManagerQueue" : "GetHRQueue";
        const res = await fetch(`${base}/api/LeaveApproval/${endpoint}`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({}),
        });

        if (!res.ok) {
          const text = await res.text();
          let err = "Failed to load approval queue.";
          try {
            const parsed = JSON.parse(text);
            err = parsed.message || parsed.error || err;
          } catch {
            if (res.status === 401) {
              err = "Access denied. Insufficient permissions for Leave Approvals.";
            }
          }
          throw new Error(err);
        }

        const data = await res.json();
        if (ignore) return;

        if (Array.isArray(data)) {
          setItems(data.map(normalizeQueueItem));
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading approval queue."));
        }
      } finally {
        if (!ignore) setLoading(false);
      }
    }

    void loadData();

    return () => {
      ignore = true;
    };
  }, [activeTab, loadKey]);

  // Derived filter lookups
  const departments = useMemo(() => {
    const map = new Map<number, string>();
    items.forEach((i) => {
      if (i.departmentID && i.departmentName) {
        map.set(i.departmentID, i.departmentName);
      }
    });
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [items]);

  const leaveTypes = useMemo(() => {
    const map = new Map<number, string>();
    items.forEach((i) => {
      if (i.leaveTypeID && i.leaveTypeName) {
        map.set(i.leaveTypeID, i.leaveTypeName);
      }
    });
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [items]);

  // Filtered Queue Items
  const filteredItems = useMemo(() => {
    return items.filter((item) => {
      if (departmentFilter !== "ALL" && item.departmentID !== Number(departmentFilter)) return false;
      if (leaveTypeFilter !== "ALL" && item.leaveTypeID !== Number(leaveTypeFilter)) return false;

      if (statusFilter !== "ALL") {
        if (statusFilter === "PENDING") {
          const expected = activeTab === "MANAGER" ? "PENDING_MANAGER" : "PENDING_HR";
          if (item.requestStatus !== expected) return false;
        } else if (item.requestStatus !== statusFilter) {
          return false;
        }
      }

      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase();
        const matchesNum = item.requestNumber.toLowerCase().includes(q);
        const matchesEmp = item.employeeName.toLowerCase().includes(q) || item.employeeNumber.toLowerCase().includes(q);
        const matchesReason = item.leaveReason.toLowerCase().includes(q);
        const matchesType = item.leaveTypeName.toLowerCase().includes(q) || item.leaveTypeCode.toLowerCase().includes(q);
        if (!matchesNum && !matchesEmp && !matchesReason && !matchesType) return false;
      }

      return true;
    });
  }, [items, departmentFilter, leaveTypeFilter, statusFilter, searchQuery, activeTab]);

  // Open Full Details Dialog
  const handleOpenDetail = async (reqId: number) => {
    try {
      const base = await getApiBaseUrl();
      const res = await fetch(`${base}/api/LeaveApproval/GetRequestById?leaveRequestId=${reqId}`, {
        credentials: "include",
      });

      if (!res.ok) {
        const data = await res.json().catch(() => ({}));
        throw new Error(data.message || "Failed to load request details.");
      }

      const result = await res.json();
      if (result.request) {
        const req = normalizeQueueItem(result.request);
        const history: ApprovalHistoryItem[] = Array.isArray(result.history)
          ? result.history.map((h: Record<string, unknown>) => ({
              leaveApprovalID: Number(h.LeaveApprovalID ?? h.leaveApprovalID ?? 0),
              leaveRequestID: Number(h.LeaveRequestID ?? h.leaveRequestID ?? 0),
              approvalLevel: Number(h.ApprovalLevel ?? h.approvalLevel ?? 1),
              approvalCycle: Number(h.ApprovalCycle ?? h.approvalCycle ?? 1),
              approverEmployeeID: h.ApproverEmployeeID ? Number(h.ApproverEmployeeID) : null,
              approverLoginID: String(h.ApproverLoginID ?? h.approverLoginID ?? ""),
              approverRole: String(h.ApproverRole ?? h.approverRole ?? ""),
              approverName: String(h.ApproverName ?? h.approverName ?? "Approver"),
              decision: String(h.Decision ?? h.decision ?? "APPROVED").toUpperCase() as ApprovalHistoryItem["decision"],
              comments: (h.Comments ?? h.comments ?? null) as string | null,
              previousRequestStatus: String(h.PreviousRequestStatus ?? h.previousRequestStatus ?? ""),
              newRequestStatus: String(h.NewRequestStatus ?? h.newRequestStatus ?? ""),
              decisionDate: String(h.DecisionDate ?? h.decisionDate ?? ""),
            }))
          : [];

        setViewDetail({
          request: req,
          balance: result.balance
            ? {
                allocatedDays: Number(result.balance.AllocatedDays ?? result.balance.allocatedDays ?? 0),
                carriedDays: Number(result.balance.CarriedDays ?? result.balance.carriedDays ?? 0),
                adjustedDays: Number(result.balance.AdjustedDays ?? result.balance.adjustedDays ?? 0),
                usedDays: Number(result.balance.UsedDays ?? result.balance.usedDays ?? 0),
                pendingDays: Number(result.balance.PendingDays ?? result.balance.pendingDays ?? 0),
                totalEntitlement: Number(result.balance.TotalEntitlement ?? result.balance.totalEntitlement ?? 0),
                remainingDays: Number(result.balance.RemainingDays ?? result.balance.remainingDays ?? 0),
              }
            : undefined,
          history,
          canManagerApprove: Boolean(result.request.CanManagerApprove ?? result.request.canManagerApprove),
          canHRApprove: Boolean(result.request.CanHRApprove ?? result.request.canHRApprove),
        });
      }
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error loading details."));
    }
  };

  // Open Decision Dialog
  const handleOpenDecision = (item: ApprovalQueueItem, decision: "APPROVED" | "REJECTED" | "RETURNED") => {
    setDecisionItem(item);
    setDecisionType(decision);
    setDecisionComments("");
  };

  // Execute Decision
  const handleExecuteDecision = () => {
    if (!decisionItem || !decisionType) return;

    if ((decisionType === "REJECTED" || decisionType === "RETURNED") && !decisionComments.trim()) {
      setErrorMsg("Please provide comments explaining the reason for rejection or return.");
      return;
    }

    startTransition(async () => {
      try {
        const base = await getApiBaseUrl();
        const endpoint = activeTab === "MANAGER" ? "ProcessManagerDecision" : "ProcessHRDecision";

        const rawId =
          decisionItem.leaveRequestID ??
          (decisionItem as unknown as Record<string, unknown>).leaveRequestId ??
          (decisionItem as unknown as Record<string, unknown>).LeaveRequestId ??
          (decisionItem as unknown as Record<string, unknown>).LeaveRequestID ??
          (decisionItem as unknown as Record<string, unknown>).requestId ??
          (decisionItem as unknown as Record<string, unknown>).id;

        const reqId = rawId !== undefined && rawId !== null ? Number(rawId) : -1;

        if (reqId < 0 || isNaN(reqId)) {
          setErrorMsg("Valid leaveRequestId is required.");
          return;
        }

        const res = await fetch(`${base}/api/LeaveApproval/${endpoint}`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            leaveRequestId: reqId,
            decision: decisionType,
            comments: decisionComments.trim() || null,
          }),
        });

        const text = await res.text();
        let data: { message?: string } | null = null;
        try {
          data = text ? JSON.parse(text) : null;
        } catch {
          // Non-JSON response
        }

        if (!res.ok) {
          throw new Error(data?.message || text || "Failed to process approval decision.");
        }

        setSuccessMsg(data?.message || `Leave request ${decisionItem.requestNumber} was ${decisionType.toLowerCase()} successfully.`);
        setDecisionItem(null);
        setDecisionType(null);
        setDecisionComments("");
        setViewDetail(null);
        setLoadKey((k) => k + 1);
      } catch (err: unknown) {
        setErrorMsg(normalizeApiError(err, "Error processing decision."));
      }
    });
  };

  // Download Supporting Document
  const handleDownloadDoc = async (reqId: number, fileName?: string | null) => {
    try {
      const base = await getApiBaseUrl();
      const param = reqId >= 0 ? `leaveRequestId=${reqId}` : `fileName=${encodeURIComponent(fileName || "")}`;
      window.open(`${base}/api/LeaveApproval/DownloadSupportingDocument?${param}`, "_blank");
    } catch {
      setErrorMsg("Failed to download supporting document.");
    }
  };

  const columns: ColumnDef<ApprovalQueueItem>[] = [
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
          <div className="text-[10px] text-slate-400">
            {item.employeeNumber} • {item.departmentName}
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
          <div className="text-[10px] text-slate-400">
            {item.isPaid ? "Paid" : "Unpaid"} • {item.leaveTypeCode}
          </div>
        </div>
      ),
    },
    {
      key: "dates",
      header: "Dates",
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
      key: "remaining",
      header: "Remaining",
      render: (item) => (
        <div className="whitespace-nowrap">
          <div className="font-semibold text-indigo-600 leading-tight">{formatDays(item.remainingDays, "short")}</div>
          <div className="text-[10px] text-slate-400">
            {formatDays(item.pendingDays, "short")} pending
          </div>
        </div>
      ),
    },
    {
      key: "doc",
      header: "Doc",
      render: (item) =>
        item.hasAttachment ? (
          <TextButton
            type="button"
            onClick={() => handleDownloadDoc(item.leaveRequestID, item.supportingDocumentPath)}
            className="text-indigo-600 hover:text-indigo-800 text-[11px]"
            title="Download document"
          >
            <Download className="w-3 h-3" />
            File
          </TextButton>
        ) : (
          <span className="text-slate-300 text-xs">—</span>
        ),
    },
    {
      key: "status",
      header: "Status",
      render: (item) => <StatusBadge status={item.requestStatus} />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (item) => (
        <div className="flex items-center justify-end gap-1 whitespace-nowrap">
          <OutlineButton
            size="xs"
            onClick={() => handleOpenDetail(item.leaveRequestID)}
          >
            Review
          </OutlineButton>

          {/* Quick Actions if actionable */}
          {((activeTab === "MANAGER" && item.requestStatus === "PENDING_MANAGER") ||
            (activeTab === "HR" && item.requestStatus === "PENDING_HR")) && (
            <>
              <OutlineButton
                size="xs"
                onClick={() => handleOpenDecision(item, "APPROVED")}
                className="text-emerald-700 border-emerald-200 hover:bg-emerald-50 hover:text-emerald-800 hover:border-emerald-300"
              >
                Approve
              </OutlineButton>
              <OutlineButton
                size="xs"
                onClick={() => handleOpenDecision(item, "REJECTED")}
                className="text-rose-700 border-rose-200 hover:bg-rose-50 hover:text-rose-800 hover:border-rose-300"
              >
                Reject
              </OutlineButton>
              <OutlineButton
                size="xs"
                onClick={() => handleOpenDecision(item, "RETURNED")}
                className="text-amber-700 border-amber-200 hover:bg-amber-50 hover:text-amber-800 hover:border-amber-300"
              >
                Return
              </OutlineButton>
            </>
          )}
        </div>
      ),
    },
  ];

  const isManager = activeTab === "MANAGER";

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={requiredPermission}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          icon={<FileCheck2 className="w-4 h-4 text-indigo-400" />}
          breadcrumbs={["Leave Management", isManager ? "Manager Approvals" : "HR Approvals"]}
          pageTitle={isManager ? "Manager Leave Approvals" : "HR Final Leave Approvals"}
          description={
            isManager
              ? "Review requests from your reporting hierarchy and forward approved requests to HR."
              : "Complete the final HR review after manager approval and update leave balances."
          }
          onRefresh={() => setLoadKey((k) => k + 1)}
          isRefreshing={loading}
          actions={
            <Link
              href="/main/leave/my-requests"
              className="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-slate-200 bg-slate-800 border border-slate-700 rounded-md hover:bg-slate-700 shadow-xs transition"
            >
              <ListFilter className="w-3 h-3 text-slate-400" />
              My Requests
            </Link>
          }
        />

        {/* Summary Metric Cards */}
        <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-1.5 sm:gap-2">
          {isManager ? (
            /* Groups related information and controls into a visual section. */
            <AppCard className="p-2 sm:p-2.5">
              <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
                Pending Manager
              </span>
              <p className="mt-0.5 text-base sm:text-lg font-bold text-amber-600">{summary.pendingManagerCount}</p>
              <p className="text-[10px] text-slate-400">Level 1 review queue</p>
            </AppCard>
          ) : (
            /* Groups related information and controls into a visual section. */
            <AppCard className="p-2 sm:p-2.5">
              <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
                Pending HR
              </span>
              <p className="mt-0.5 text-base sm:text-lg font-bold text-indigo-600">{summary.pendingHRCount}</p>
              <p className="text-[10px] text-slate-400">Level 2 final review</p>
            </AppCard>
          )}

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Approved Today
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-emerald-600">{summary.approvedTodayCount}</p>
            <p className="text-[10px] text-slate-400">{isManager ? "Endorsed today" : "Finalized today"}</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Rejected Today
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-rose-600">{summary.rejectedTodayCount}</p>
            <p className="text-[10px] text-slate-400">Days released</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Returned Today
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-sky-600">{summary.returnedTodayCount}</p>
            <p className="text-[10px] text-slate-400">Sent for edit</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
              Actionable Total
            </span>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-slate-900">
              {isManager ? summary.pendingManagerCount : summary.pendingHRCount}
            </p>
            <p className="text-[10px] text-slate-400">Pending review</p>
          </AppCard>
        </div>

        {/* The legacy combined route keeps tabs; dedicated routes expose one authority only. */}
        {!forcedAuthority && !pathname.includes("/manager-approvals") && !pathname.includes("/hr-approvals") && <div className="border-b border-slate-200 flex items-center gap-3">
          <button
            type="button"
            onClick={() => {
              setSelectedTab("MANAGER");
              setStatusFilter("PENDING");
            }}
            className={`pb-1.5 text-xs sm:text-sm font-semibold flex items-center gap-1.5 border-b-2 transition-colors cursor-pointer ${
              activeTab === "MANAGER"
                ? "border-indigo-600 text-indigo-600"
                : "border-transparent text-slate-500 hover:text-slate-800"
            }`}
          >
            <Users className="w-3.5 h-3.5" />
            Manager Approval Queue
            {summary.pendingManagerCount > 0 && (
              <span className="px-1.5 py-0.2 rounded-full text-[10px] font-bold bg-amber-100 text-amber-800">
                {summary.pendingManagerCount}
              </span>
            )}
          </button>

          <button
            type="button"
            onClick={() => {
              setSelectedTab("HR");
              setStatusFilter("PENDING");
            }}
            className={`pb-1.5 text-xs sm:text-sm font-semibold flex items-center gap-1.5 border-b-2 transition-colors cursor-pointer ${
              activeTab === "HR"
                ? "border-indigo-600 text-indigo-600"
                : "border-transparent text-slate-500 hover:text-slate-800"
            }`}
          >
            <Building2 className="w-3.5 h-3.5" />
            HR Final Approval Queue
            {summary.pendingHRCount > 0 && (
              <span className="px-1.5 py-0.2 rounded-full text-[10px] font-bold bg-indigo-100 text-indigo-800">
                {summary.pendingHRCount}
              </span>
            )}
          </button>
        </div>}

        {/* Toolbar & Filters */}
        <PageToolbar
          searchValue={searchQuery}
          onSearchChange={setSearchQuery}
          searchPlaceholder="Search employee, request #, reason..."
          count={filteredItems.length}
          countLabel="requests"
          filters={
            <>
              {/* Department dropdown */}
              <select
                value={departmentFilter}
                onChange={(e) => setDepartmentFilter(e.target.value)}
                className="px-2 py-1 rounded-md border border-slate-200 bg-white text-slate-700 text-xs focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="ALL">All Departments</option>
                {departments.map((d, i) => (
                  <option key={d.id != null ? `dept-opt-${d.id}` : `dept-opt-index-${i}`} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>

              {/* Leave Type dropdown */}
              <select
                value={leaveTypeFilter}
                onChange={(e) => setLeaveTypeFilter(e.target.value)}
                className="px-2 py-1 rounded-md border border-slate-200 bg-white text-slate-700 text-xs focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="ALL">All Leave Types</option>
                {leaveTypes.map((t, i) => (
                  <option key={t.id != null ? `type-opt-${t.id}` : `type-opt-index-${i}`} value={t.id}>
                    {t.name}
                  </option>
                ))}
              </select>

              {/* Status dropdown */}
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="px-2 py-1 rounded-md border border-slate-200 bg-white text-slate-700 text-xs focus:outline-none focus:ring-1 focus:ring-indigo-500"
              >
                <option value="PENDING">Pending Action ({activeTab === "MANAGER" ? "Manager" : "HR"})</option>
                <option value="ALL">All Statuses</option>
                <option value="PENDING_MANAGER">Pending Manager</option>
                <option value="PENDING_HR">Pending HR</option>
                <option value="APPROVED">Approved</option>
                <option value="REJECTED">Rejected</option>
                <option value="RETURNED">Returned</option>
              </select>
            </>
          }
          actions={
            (searchQuery || departmentFilter !== "ALL" || leaveTypeFilter !== "ALL" || statusFilter !== "PENDING") && (
              <button
                type="button"
                onClick={() => {
                  setSearchQuery("");
                  setDepartmentFilter("ALL");
                  setLeaveTypeFilter("ALL");
                  setStatusFilter("PENDING");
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
          <DataTable<ApprovalQueueItem>
            data={filteredItems}
            columns={columns}
            rowKey={(item, idx) => `leave-appr-${item.leaveRequestID ?? idx}-${idx}`}
            isLoading={loading}
            emptyDescription={
              searchQuery || departmentFilter !== "ALL" || leaveTypeFilter !== "ALL" || statusFilter !== "PENDING"
                ? "No requests match your current filters. Try resetting search or filter options."
                : activeTab === "MANAGER"
                ? "You have no employee requests awaiting Level 1 manager review."
                : "There are no leave requests currently awaiting Level 2 HR final approval."
            }
          />
        </AppCard>

        {/* Request Details Dialog */}
        {viewDetail && (
          /* Shows the complete details of the selected record. */
          <DetailsDialog
            open={!!viewDetail}
            onOpenChange={(open) => {
              if (!open) setViewDetail(null);
            }}
            title={`Review Request: ${viewDetail.request.requestNumber || `#${viewDetail.request.leaveRequestID}`}`}
            description="Complete application summary and approval timeline."
            maxWidth="max-w-2xl"
          >
            <div className="space-y-3 text-xs">
              {/* Employee & Department Header */}
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5 p-2.5 bg-slate-50 rounded-lg border border-slate-200">
                <div>
                  <span className="text-slate-400 block font-medium">Employee:</span>
                  <span className="font-semibold text-slate-900">{viewDetail.request.employeeName}</span>
                </div>
                <div>
                  <span className="text-slate-400 block font-medium">Employee #:</span>
                  <span className="font-semibold text-slate-900">{viewDetail.request.employeeNumber}</span>
                </div>
                <div>
                  <span className="text-slate-400 block font-medium">Department:</span>
                  <span className="font-semibold text-slate-900">{viewDetail.request.departmentName}</span>
                </div>
                <div>
                  <span className="text-slate-400 block font-medium">Current Status:</span>
                  <StatusBadge status={viewDetail.request.requestStatus} />
                </div>
              </div>

              {/* Leave Request Particulars */}
              <div className="space-y-2">
                <div className="flex justify-between py-1 border-b border-slate-100">
                  <span className="text-slate-500">Leave Type:</span>
                  <span className="font-semibold text-slate-900">
                    {viewDetail.request.leaveTypeName} ({viewDetail.request.leaveTypeCode})
                  </span>
                </div>
                <div className="flex justify-between py-1 border-b border-slate-100">
                  <span className="text-slate-500">Period:</span>
                  <span className="text-slate-900 font-medium">
                    {viewDetail.request.startDate} to {viewDetail.request.endDate} (
                    {viewDetail.request.dayType === "HALF_DAY"
                      ? `Half Day - ${viewDetail.request.halfDayPeriod === "FIRST_HALF" ? "Morning" : "Afternoon"}`
                      : "Full Day"}
                    )
                  </span>
                </div>
                <div className="flex justify-between py-1 border-b border-slate-100">
                  <span className="text-slate-500">Working Days Requested:</span>
                  <span className="font-bold text-indigo-600">{formatDays(viewDetail.request.requestedDays, "long")}</span>
                </div>

                {viewDetail.balance && (
                  <div className="p-2.5 bg-indigo-50/50 rounded-lg border border-indigo-100 space-y-1">
                    <span className="font-semibold text-indigo-900 block">Employee Balance Context ({viewDetail.request.leaveYear}):</span>
                    <div className="grid grid-cols-3 sm:grid-cols-6 gap-2 text-center pt-1">
                      <div className="bg-white p-1.5 rounded border border-indigo-100">
                        <div className="text-[10px] text-slate-400">Allocated</div>
                        <div className="font-bold text-slate-900">{formatDays(viewDetail.balance.allocatedDays, "short")}</div>
                      </div>
                      <div className="bg-white p-1.5 rounded border border-indigo-100">
                        <div className="text-[10px] text-slate-400">Carried</div>
                        <div className="font-bold text-slate-900">{formatDays(viewDetail.balance.carriedDays, "short")}</div>
                      </div>
                      <div className="bg-white p-1.5 rounded border border-indigo-100">
                        <div className="text-[10px] text-slate-400">Adjusted</div>
                        <div className="font-bold text-slate-900">{formatDays(viewDetail.balance.adjustedDays, "short")}</div>
                      </div>
                      <div className="bg-white p-1.5 rounded border border-indigo-100">
                        <div className="text-[10px] text-slate-400">Used</div>
                        <div className="font-bold text-rose-600">{formatDays(viewDetail.balance.usedDays, "short")}</div>
                      </div>
                      <div className="bg-white p-1.5 rounded border border-indigo-100">
                        <div className="text-[10px] text-slate-400">Pending</div>
                        <div className="font-bold text-amber-600">{formatDays(viewDetail.balance.pendingDays, "short")}</div>
                      </div>
                      <div className="bg-white p-1.5 rounded border border-indigo-100">
                        <div className="text-[10px] text-slate-400">Available</div>
                        <div className="font-bold text-emerald-600">{formatDays(viewDetail.balance.remainingDays, "short")}</div>
                      </div>
                    </div>
                  </div>
                )}

                <div className="py-1 border-b border-slate-100 space-y-1">
                  <span className="text-slate-500 block">Reason for Leave:</span>
                  <p className="text-slate-900 bg-slate-50 p-2 rounded border border-slate-100 leading-relaxed">
                    {viewDetail.request.leaveReason}
                  </p>
                </div>

                {viewDetail.request.hasAttachment && (
                  <div className="flex justify-between items-center py-1 border-b border-slate-100">
                    <span className="text-slate-500">Supporting Document:</span>
                    <button
                      type="button"
                      onClick={() => handleDownloadDoc(viewDetail.request.leaveRequestID, viewDetail.request.supportingDocumentPath)}
                      className="text-xs text-indigo-600 hover:underline flex items-center gap-1 font-medium"
                    >
                      <Download className="w-3.5 h-3.5" />
                      Download Document
                    </button>
                  </div>
                )}

                {/* Approval History Timeline */}
                <div className="space-y-1.5 pt-1">
                  <span className="font-semibold uppercase tracking-wider text-slate-500 block text-[10.5px]">
                    Approval History & Timeline
                  </span>
                  {viewDetail.history.length === 0 ? (
                    <p className="text-slate-400 italic">No approval decisions recorded yet.</p>
                  ) : (
                    <div className="space-y-1.5 divide-y divide-slate-100">
                      {viewDetail.history.map((h) => (
                        <div
                          key={
                            h.leaveApprovalID != null
                              ? `leave-appr-${h.leaveApprovalID}`
                              : `leave-appr-${h.leaveRequestID}-${h.approvalCycle}-${h.approvalLevel}-${h.decisionDate}`
                          }
                          className="pt-1.5 flex items-start justify-between gap-3"
                        >
                          <div>
                            <span className="font-semibold text-slate-900">
                              Level {h.approvalLevel} ({h.approverRole}): {h.approverName}
                            </span>
                            <span className="text-slate-400 ml-2">Cycle {h.approvalCycle}</span>
                            {h.comments && (
                              <p className="mt-1 text-slate-600 bg-slate-50 p-1.5 rounded border border-slate-100">
                                {h.comments}
                              </p>
                            )}
                          </div>
                          <div className="text-right shrink-0">
                            <StatusBadge status={h.decision} />
                            <div className="text-[10px] text-slate-400 mt-0.5">{h.decisionDate}</div>
                          </div>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              </div>

              {/* Action Buttons in Modal */}
              {((activeTab === "MANAGER" && viewDetail.request.requestStatus === "PENDING_MANAGER") ||
                (activeTab === "HR" && viewDetail.request.requestStatus === "PENDING_HR")) && (
                <div className="pt-2 border-t border-slate-100 flex items-center justify-end gap-2">
                  <button
                    type="button"
                    onClick={() => handleOpenDecision(viewDetail.request, "REJECTED")}
                    className="px-3 py-1.5 text-xs font-medium rounded-md border border-rose-200 bg-rose-50 hover:bg-rose-100 text-rose-700 transition"
                  >
                    Reject Request
                  </button>
                  <button
                    type="button"
                    onClick={() => handleOpenDecision(viewDetail.request, "RETURNED")}
                    className="px-3 py-1.5 text-xs font-medium rounded-md border border-amber-200 bg-amber-50 hover:bg-amber-100 text-amber-700 transition"
                  >
                    Return for Edit
                  </button>
                  <button
                    type="button"
                    onClick={() => handleOpenDecision(viewDetail.request, "APPROVED")}
                    className="px-3.5 py-1.5 text-xs font-semibold rounded-md bg-emerald-600 hover:bg-emerald-700 text-white shadow-xs transition"
                  >
                    {activeTab === "MANAGER" ? "Approve (Forward to HR)" : "Final HR Approve"}
                  </button>
                </div>
              )}
            </div>
          </DetailsDialog>
        )}

        {/* Decision Confirmation Dialog */}
        {decisionItem && decisionType && (
          /* Asks the user to confirm this potentially consequential action. */
          <ConfirmDialog
            open={!!decisionItem && !!decisionType}
            onOpenChange={(open) => {
              if (!open) {
                setDecisionItem(null);
                setDecisionType(null);
              }
            }}
            title={`Confirm ${decisionType === "APPROVED" ? "Approval" : decisionType === "REJECTED" ? "Rejection" : "Return for Correction"}`}
            message={
              <div className="space-y-2 text-xs">
                <p>
                  Are you sure you want to {decisionType.toLowerCase()} request <strong>{decisionItem.requestNumber}</strong> for{" "}
                  <strong>{decisionItem.employeeName}</strong>?
                </p>

                <div
                  className={`p-2.5 rounded-lg border space-y-1 ${
                    decisionType === "APPROVED"
                      ? activeTab === "MANAGER"
                        ? "bg-indigo-50 border-indigo-200 text-indigo-900"
                        : "bg-emerald-50 border-emerald-200 text-emerald-900"
                      : decisionType === "REJECTED"
                      ? "bg-rose-50 border-rose-200 text-rose-900"
                      : "bg-amber-50 border-amber-200 text-amber-900"
                  }`}
                >
                  {decisionType === "APPROVED" && activeTab === "MANAGER" && (
                    <div>This will move the request to HR review. The {decisionItem.requestedDays} day(s) remain reserved in pending days.</div>
                  )}
                  {decisionType === "APPROVED" && activeTab === "HR" && (
                    <div>This will grant final approval and convert {decisionItem.requestedDays} reserved pending day(s) into used leave.</div>
                  )}
                  {decisionType === "REJECTED" && (
                    <div>This will reject the request and immediately release {decisionItem.requestedDays} day(s) back to available balance.</div>
                  )}
                  {decisionType === "RETURNED" && (
                    <div>This will return the request to the employee for correction and release {decisionItem.requestedDays} reserved day(s).</div>
                  )}
                </div>

                <FormField
                  label={decisionType === "APPROVED" ? "Comments (Optional)" : "Comments (Mandatory)"}
                  required={decisionType !== "APPROVED"}
                >
                  <TextArea
                    rows={2}
                    maxLength={1000}
                    placeholder={
                      decisionType === "APPROVED"
                        ? "Add optional approval notes or instructions..."
                        : "Explain the reason for rejecting or returning this request..."
                    }
                    value={decisionComments}
                    onChange={(e) => setDecisionComments(e.target.value)}
                  />
                </FormField>
              </div>
            }
            confirmLabel={`Confirm ${decisionType}`}
            variant={decisionType === "APPROVED" ? "primary" : decisionType === "REJECTED" ? "danger" : "warning"}
            isLoading={processing}
            onConfirm={handleExecuteDecision}
          />
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

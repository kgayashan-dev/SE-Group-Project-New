"use client";
// Renders the audit page and coordinates its data-loading and user actions.

import React, { useEffect, useState, useCallback, useMemo } from "react";
import {
  ShieldCheck,
  ShieldAlert,
  FileText,
  AlertTriangle,
  Download,
  RefreshCw,
  Eye,
  Copy,
  Check,
  Terminal,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import { ACCESS_ID } from "@/utils/access";
import { usePermissions } from "@/Contexts/PermissionContext";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import { useAppToast } from "@/Contexts/ToastContext";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { Pagination } from "@/components/data/Pagination";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import TextInput from "@/components/forms/TextInput";
import { StandardSelect } from "@/components/select";
import { SecondaryButton, OutlineButton, GhostButton } from "@/components/ui/button";
import { normalizeApiError } from "@/utils/error";
import { cn } from "@/lib/utils";
import { formatDisplayDateTime } from "@/utils/datetime";
/** Checks whether the supplied value is a valid UUID. */
const isUuid = (val?: string | null): boolean =>
  Boolean(val && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(val.trim()));

// ============================================================================
// TypeScript Interfaces
// ============================================================================

interface AuditTrailItem {
  auditId: number;
  eventDateTime: string;
  correlationId: string | null;
  module: string | null;
  eventCategory: string;
  actionType: string;
  tableName: string;
  recordId: string;
  performedByLoginID: string | null;
  actorDisplayName?: string | null;
  performedByEmployeeID: number | null;
  affectedUserID: string | null;
  userId: string | null;
  userRole: string | null;
  ipAddress: string | null;
  userAgent: string | null;
  httpMethod: string | null;
  requestPath: string | null;
  result: string;
  failureReason: string | null;
  narration: string | null;
  severity: string;
  source: string;
  hasValueDiff: boolean;
}

interface AuditDetailItem extends AuditTrailItem {
  oldValues: string | null;
  newValues: string | null;
  affectedColumns: string | null;
}

interface ErrorLogItem {
  errorId: number;
  correlationId: string | null;
  module: string | null;
  procName: string | null;
  errorNumber: number | null;
  errorSeverity: number | null;
  errorState: number | null;
  errorProcedure: string | null;
  errorLine: number | null;
  errorMessage: string;
  stackTrace: string | null;
  requestPath: string | null;
  httpMethod: string | null;
  errorDate: string;
  userId: string | null;
  actorDisplayName?: string | null;
  ipAddress: string | null;
  userAgent: string | null;
}

interface AuditLookups {
  modules: string[];
  categories: string[];
  actionTypes: string[];
  results: string[];
  severities: string[];
}

interface AuditTrailSummary {
  totalEntries: number;
  uniqueUsers: number;
  successCount: number;
  failedOrDeniedCount: number;
  warningOrErrorCount: number;
}

interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  summary?: AuditTrailSummary | null;
}

interface ParsedDiffRow {
  field: string;
  oldVal: string;
  newVal: string;
  isDifferent: boolean;
  isAdded: boolean;
  isRemoved: boolean;
  isSensitive: boolean;
}

// ============================================================================
// Main Component
// ============================================================================

export default function AuditTrailPage() {
  const { hasPermission, loading: permissionsLoading } = usePermissions();

  const canViewSecurity = hasPermission(ACCESS_ID.VIEW_SECURITY_AUDIT); // 2001
  const canViewBusiness = hasPermission(ACCESS_ID.VIEW_BUSINESS_AUDIT); // 2004
  const canViewErrors = hasPermission(ACCESS_ID.VIEW_ERROR_LOG); // 2005
  const canExport = hasPermission(ACCESS_ID.EXPORT_AUDIT); // 2006
  const canViewSensitive = hasPermission(ACCESS_ID.VIEW_SENSITIVE_AUDIT); // 2007

  const hasAnyAccess = canViewSecurity || canViewBusiness || canViewErrors;

  // Active Tab
  type TabType = "security" | "business" | "errors";
  const [userTab, setUserTab] = useState<TabType | null>(null);

  const activeTab: TabType = useMemo(() => {
    if (userTab) return userTab;
    if (canViewSecurity) return "security";
    if (canViewBusiness) return "business";
    if (canViewErrors) return "errors";
    return "security";
  }, [userTab, canViewSecurity, canViewBusiness, canViewErrors]);

  // Updates data through set active tab and keeps the state consistent.
  const setActiveTab = (tab: TabType) => {
    setUserTab(tab);
  };

  // Data states
  const [auditData, setAuditData] = useState<PagedResult<AuditTrailItem>>({
    items: [],
    totalCount: 0,
    pageNumber: 1,
    pageSize: 25,
    totalPages: 0,
  });

  const [errorData, setErrorData] = useState<PagedResult<ErrorLogItem>>({
    items: [],
    totalCount: 0,
    pageNumber: 1,
    pageSize: 25,
    totalPages: 0,
  });

  const [lookups, setLookups] = useState<AuditLookups>({
    modules: [],
    categories: [],
    actionTypes: [],
    results: [],
    severities: [],
  });

  // Filters state
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(25);
  const [searchTerm, setSearchTerm] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [selectedModule, setSelectedModule] = useState("");
  const [selectedAction, setSelectedAction] = useState("");
  const [selectedResult, setSelectedResult] = useState("");
  const [selectedSeverity, setSelectedSeverity] = useState("");
  const [startDate, setStartDate] = useState("");
  const [endDate, setEndDate] = useState("");
  const [sortField, setSortField] = useState<string>("eventDateTime");
  const [sortDirection, setSortDirection] = useState<"asc" | "desc">("desc");

  const handleSort = useCallback((field: string) => {
    setSortField((prevField) => {
      if (prevField === field) {
        setSortDirection((prevDir) => (prevDir === "asc" ? "desc" : "asc"));
        return prevField;
      }
      setSortDirection("asc");
      return field;
    });
  }, []);

  const hasActiveFilters = Boolean(
    searchTerm ||
      selectedModule ||
      selectedAction ||
      selectedResult ||
      selectedSeverity ||
      startDate ||
      endDate
  );

  const [loading, setLoading] = useState(false);
  const toast = useAppToast();
  const setErrorAlert = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const [copiedId, setCopiedId] = useState<string | null>(null);

  // Detail Modal State
  const [selectedAuditId, setSelectedAuditId] = useState<number | null>(null);
  const [auditDetail, setAuditDetail] = useState<AuditDetailItem | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);

  // Error Stack Trace Modal
  const [selectedError, setSelectedError] = useState<ErrorLogItem | null>(null);

  // Debounce search input
  useEffect(() => {
    const handler = setTimeout(() => {
      setDebouncedSearch(searchTerm);
      setPage(1);
    }, 400);
    return () => clearTimeout(handler);
  }, [searchTerm]);

  // Copy helper
  const handleCopy = (text: string) => {
    navigator.clipboard.writeText(text);
    setCopiedId(text);
    setTimeout(() => setCopiedId(null), 2000);
  };

  // Fetch Lookups
  useEffect(() => {
    if (!hasAnyAccess) return;
    // Loads the data needed for fetch lookups.
    const fetchLookups = async () => {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/Audit/lookups`, {
          credentials: "include",
        });
        if (res.ok) {
          const data = await res.json();
          setLookups(data);
        }
      } catch {
        // Lookups are optional enhancement; silently ignore
      }
    };
    fetchLookups();
  }, [hasAnyAccess]);

  // Fetch Audit Data
  const fetchAuditLogs = useCallback(async () => {
    if (!hasAnyAccess) return;
    setLoading(true);
    setErrorAlert(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const params = new URLSearchParams({
        pageNumber: page.toString(),
        pageSize: pageSize.toString(),
      });

      if (debouncedSearch) params.append("searchText", debouncedSearch);
      if (selectedModule) params.append("module", selectedModule);
      if (selectedAction) params.append("actionType", selectedAction);
      if (selectedResult) params.append("result", selectedResult);
      if (selectedSeverity) params.append("severity", selectedSeverity);
      if (startDate) params.append("startDate", startDate);
      if (endDate) params.append("endDate", endDate);

      if (activeTab === "errors") {
        const res = await fetch(`${baseUrl}/api/Audit/errors?${params.toString()}`, {
          credentials: "include",
        });
        if (!res.ok) {
          const errData = await res.json().catch(() => ({}));
          throw new Error(normalizeApiError(errData) || "Failed to load error logs");
        }
        const data = await res.json();
        setErrorData(data);
      } else {
        const endpoint = activeTab === "security" ? "security" : "business";
        const res = await fetch(`${baseUrl}/api/Audit/${endpoint}?${params.toString()}`, {
          credentials: "include",
        });
        if (!res.ok) {
          const errData = await res.json().catch(() => ({}));
          throw new Error(normalizeApiError(errData) || "Failed to load audit logs");
        }
        const data = await res.json();
        setAuditData(data);
      }
    } catch (err: unknown) {
      setErrorAlert(err instanceof Error ? err.message : "An error occurred fetching data.");
    } finally {
      setLoading(false);
    }
  }, [
    activeTab,
    page,
    pageSize,
    debouncedSearch,
    selectedModule,
    selectedAction,
    selectedResult,
    selectedSeverity,
    startDate,
    endDate,
    hasAnyAccess,
  ]);

  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load data.
    async function loadData() {
      await Promise.resolve();
      if (ignore) return;
      void fetchAuditLogs();
    }
    void loadData();
    return () => {
      ignore = true;
    };
  }, [fetchAuditLogs]);

  // Fetch Single Audit Detail
  const openDetailModal = async (auditId: number) => {
    setSelectedAuditId(auditId);
    setAuditDetail(null);
    setDetailLoading(true);
    setDetailError(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Audit/${auditId}`, {
        credentials: "include",
      });
      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(normalizeApiError(err) || "Failed to load audit details");
      }
      const data = await res.json();
      setAuditDetail(data);
    } catch (err: unknown) {
      setDetailError(err instanceof Error ? err.message : "Error loading detail");
    } finally {
      setDetailLoading(false);
    }
  };

  // Export Audit Data
  const handleExport = async (format: "csv" | "excel" | "pdf") => {
    try {
      const baseUrl = await getApiBaseUrl();
      const params = new URLSearchParams({
        format,
        category: activeTab === "security" ? "SECURITY" : activeTab === "business" ? "BUSINESS" : "",
      });

      if (debouncedSearch) params.append("searchText", debouncedSearch);
      if (selectedModule) params.append("module", selectedModule);
      if (selectedAction) params.append("actionType", selectedAction);
      if (selectedResult) params.append("result", selectedResult);
      if (selectedSeverity) params.append("severity", selectedSeverity);
      if (startDate) params.append("startDate", startDate);
      if (endDate) params.append("endDate", endDate);

      const res = await fetch(`${baseUrl}/api/Audit/export?${params.toString()}`, {
        credentials: "include",
      });

      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(normalizeApiError(err) || "Export failed");
      }

      const blob = await res.blob();
      const url = window.URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      const ext = format === "pdf" ? "pdf" : format === "excel" ? "xlsx" : "csv";
      a.download = `AuditTrail_${activeTab}_${new Date().toISOString().slice(0, 10)}.${ext}`;
      document.body.appendChild(a);
      a.click();
      window.URL.revokeObjectURL(url);
      document.body.removeChild(a);
    } catch (err: unknown) {
      setErrorAlert(err instanceof Error ? err.message : "Failed to export audit trail");
    }
  };

  // Reset Filters
  const handleResetFilters = () => {
    setSearchTerm("");
    setSelectedModule("");
    setSelectedAction("");
    setSelectedResult("");
    setSelectedSeverity("");
    setStartDate("");
    setEndDate("");
    setPage(1);
  };

  // Parse Diff Helper
  const parsedDiffRows = useMemo<ParsedDiffRow[]>(() => {
    if (!auditDetail) return [];
    const oldObj: Record<string, unknown> = {};
    const newObj: Record<string, unknown> = {};

    if (auditDetail.oldValues) {
      try {
        Object.assign(oldObj, JSON.parse(auditDetail.oldValues));
      } catch {
        // plain text fallback
      }
    }

    if (auditDetail.newValues) {
      try {
        Object.assign(newObj, JSON.parse(auditDetail.newValues));
      } catch {
        // plain text fallback
      }
    }

    const allKeys = Array.from(new Set([...Object.keys(oldObj), ...Object.keys(newObj)])).sort();
    if (allKeys.length === 0) return [];

    return allKeys.map((key) => {
      const hasOld = key in oldObj;
      const hasNew = key in newObj;
      const oldVal = hasOld ? (typeof oldObj[key] === "object" ? JSON.stringify(oldObj[key]) : String(oldObj[key] ?? "")) : "";
      const newVal = hasNew ? (typeof newObj[key] === "object" ? JSON.stringify(newObj[key]) : String(newObj[key] ?? "")) : "";
      const isDiff = oldVal !== newVal;
      const isSensitive = oldVal.includes("[REDACTED]") || newVal.includes("[REDACTED]");

      return {
        field: key,
        oldVal,
        newVal,
        isDifferent: isDiff,
        isAdded: !hasOld && hasNew,
        isRemoved: hasOld && !hasNew,
        isSensitive,
      };
    });
  }, [auditDetail]);

  const sortedAuditItems = useMemo(() => {
    const items = [...auditData.items];
    const dir = sortDirection === "asc" ? 1 : -1;
    items.sort((a, b) => {
      /** Extracts and normalizes the selected audit field for filtering. */
      const getVal = (row: AuditTrailItem): string => {
        switch (sortField) {
          case "actorDisplayName":
            return (row.actorDisplayName || row.performedByLoginID || row.userId || "System").toLowerCase();
          case "actionType":
            return (row.actionType || "").toLowerCase();
          case "result":
            return (row.result || "").toLowerCase();
          case "eventDateTime":
          default:
            return row.eventDateTime || "";
        }
      };
      const av = getVal(a);
      const bv = getVal(b);
      if (av < bv) return -1 * dir;
      if (av > bv) return 1 * dir;
      return 0;
    });
    return items;
  }, [auditData.items, sortField, sortDirection]);

  const sortedErrorItems = useMemo(() => {
    const items = [...errorData.items];
    const dir = sortDirection === "asc" ? 1 : -1;
    items.sort((a, b) => {
      const av = sortField === "procModule" ? (a.module || "").toLowerCase() : (a.errorDate || "");
      const bv = sortField === "procModule" ? (b.module || "").toLowerCase() : (b.errorDate || "");
      if (av < bv) return -1 * dir;
      if (av > bv) return 1 * dir;
      return 0;
    });
    return items;
  }, [errorData.items, sortField, sortDirection]);

  // Access Restriction Fallback
  if (!permissionsLoading && !hasAnyAccess) {
    return (
      /* Provides the shared page layout, spacing, and responsive structure. */
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          breadcrumbs={["Security", "Audit Trail"]}
          pageTitle="Audit Trail"
          description="Enterprise security events, business audit trail, and system diagnostic logs."
        />
        <div className="max-w-4xl mx-auto mt-8">
          {/* Groups related information and controls into a visual section. */}
          <AppCard title="Access Restricted" className="border-rose-200">
            <div className="flex items-start gap-4 p-4 text-rose-800 bg-rose-50 rounded-lg">
              <ShieldAlert className="w-8 h-8 text-rose-600 shrink-0 mt-0.5" />
              <div>
                <h3 className="font-semibold text-lg text-rose-900">Permission Required</h3>
                <p className="mt-1 text-sm text-rose-700">
                  You do not have authorization to view the Audit Trail or Technical Error Logs.
                </p>
                <p className="mt-2 text-xs font-mono text-rose-600 bg-rose-100/60 p-2 rounded">
                  Required Access IDs: 2001 (Security Audit), 2004 (Business Audit), or 2005 (Error Log)
                </p>
              </div>
            </div>
          </AppCard>
        </div>
      </PageShell>
    );
  }

  // Audit Columns Definition
  const auditColumns: ColumnDef<AuditTrailItem>[] = [
    {
      key: "eventDateTime",
      header: "Date / Time (IST)",
      sortable: true,
      render: (row: AuditTrailItem) => (
        <span
          className="text-[11px] font-medium text-slate-800 whitespace-nowrap tabular-nums"
          title={row.eventDateTime ? formatDisplayDateTime(row.eventDateTime, { includeTimezoneLabel: true }) : undefined}
        >
          {row.eventDateTime ? formatDisplayDateTime(row.eventDateTime) : "—"}
        </span>
      ),
    },
    {
      key: "actorDisplayName",
      header: "User",
      sortable: true,
      render: (row: AuditTrailItem) => {
        const rawFallback = row.performedByLoginID || row.userId;
        const safeFallback = rawFallback && !isUuid(rawFallback) ? rawFallback : "System User";
        const display = row.actorDisplayName || (rawFallback ? safeFallback : "System");
        return (
          <span
            className={cn(
              "block text-[11px] font-semibold truncate max-w-[155px]",
              display === "System" || display === "Unknown user" ? "text-slate-400 font-medium" : "text-slate-800"
            )}
            title={display}
          >
            {display}
          </span>
        );
      },
    },
    {
      key: "actionType",
      header: "Activity",
      sortable: true,
      render: (row: AuditTrailItem) => {
        const action = row.actionType.toUpperCase();
        let colorClass = "bg-slate-50 text-slate-700 border-slate-200";
        if (action.includes("LOGIN") || action.includes("SUCCESS") || action.includes("CREATE") || action.includes("INSERT")) {
          colorClass = "bg-emerald-50 text-emerald-700 border-emerald-200";
        } else if (action.includes("UPDATE") || action.includes("MODIFY") || action.includes("RESET") || action.includes("GRANT")) {
          colorClass = "bg-blue-50 text-blue-700 border-blue-200";
        } else if (action.includes("DELETE") || action.includes("LOCK") || action.includes("DENIED") || action.includes("FAIL")) {
          colorClass = "bg-rose-50 text-rose-700 border-rose-200";
        } else if (action.includes("VIEW") || action.includes("EXPORT")) {
          colorClass = "bg-indigo-50 text-indigo-700 border-indigo-200";
        }

        return (
          <div className="flex flex-col items-start gap-0.5 leading-tight">
            <span className={cn("px-1.5 py-0 text-[10px] font-semibold rounded border whitespace-nowrap", colorClass)}>
              {row.actionType}
            </span>
            <span className="text-[10px] text-slate-400 truncate max-w-[120px]" title={`${row.eventCategory} · ${row.module || "General"}`}>
              {row.module || row.eventCategory}
            </span>
          </div>
        );
      },
    },
    {
      key: "target",
      header: "Record",
      render: (row: AuditTrailItem) => (
        <div className="flex flex-col text-[11px] leading-tight max-w-[140px]">
          <span className="text-slate-800 font-medium truncate" title={row.tableName}>
            {row.tableName}
          </span>
          {row.recordId && !isUuid(row.recordId) && (
            <span className="text-slate-400 font-mono text-[10px] truncate" title={row.recordId}>
              {row.recordId}
            </span>
          )}
        </div>
      ),
    },
    {
      key: "narration",
      header: "Description",
      render: (row: AuditTrailItem) => (
        <div
          className="max-w-[240px] xl:max-w-[340px] truncate text-[11px] text-slate-700"
          title={row.narration || ""}
        >
          {row.narration || "—"}
        </div>
      ),
    },
    {
      key: "result",
      header: "Result",
      sortable: true,
      render: (row: AuditTrailItem) => (
        <StatusBadge
          status={
            row.result === "SUCCESS"
              ? "active"
              : row.result === "DENIED"
              ? "inactive"
              : row.result === "FAILURE"
              ? "error"
              : "warning"
          }
          label={row.result}
        />
      ),
    },
    {
      key: "source",
      header: "Source / IP",
      render: (row: AuditTrailItem) => (
        <div className="flex flex-col text-[11px] leading-tight whitespace-nowrap">
          <span className="text-slate-700 font-medium">
            {row.source === "WEB_API" ? "Web" : row.source || "Web"}
          </span>
          <span className="text-slate-400 font-mono text-[10px] tabular-nums">
            {row.ipAddress || "—"}
          </span>
        </div>
      ),
    },
    {
      key: "actions",
      header: "",
      align: "right",
      render: (row: AuditTrailItem) => (
        <div className="inline-flex items-center gap-1" onClick={(e) => e.stopPropagation()}>
          {row.correlationId && (
            <GhostButton
              size="icon"
              onClick={() => handleCopy(row.correlationId!)}
              className="h-6 w-6 text-slate-400 hover:text-blue-600"
              title={`Copy correlation ID: ${row.correlationId}`}
            >
              {copiedId === row.correlationId ? (
                <Check className="w-3 h-3 text-emerald-600" />
              ) : (
                <Copy className="w-3 h-3" />
              )}
            </GhostButton>
          )}
          <OutlineButton
            size="xs"
            onClick={() => openDetailModal(row.auditId)}
            className="text-blue-700 bg-blue-50/70 border-blue-200 hover:bg-blue-100 hover:text-blue-800 whitespace-nowrap"
          >
            <Eye />
            <span>Details</span>
          </OutlineButton>
        </div>
      ),
    },
  ];

  // Error Log Columns Definition
  const errorColumns: ColumnDef<ErrorLogItem>[] = [
    {
      key: "errorDate",
      header: "Timestamp",
      sortable: true,
      render: (row: ErrorLogItem) => (
        <span className="text-[11px] font-medium text-slate-800 whitespace-nowrap tabular-nums">
          {row.errorDate ? formatDisplayDateTime(row.errorDate) : "—"}
        </span>
      ),
    },
    {
      key: "procModule",
      header: "Module & Procedure",
      sortable: true,
      render: (row: ErrorLogItem) => (
        <div className="flex flex-col text-[11px] leading-tight max-w-[180px]">
          <span className="font-semibold text-slate-800 truncate">{row.module || "General"}</span>
          <span className="text-slate-400 font-mono text-[10px] truncate" title={row.procName || row.errorProcedure || ""}>
            {row.procName || row.errorProcedure || "—"}
          </span>
        </div>
      ),
    },
    {
      key: "errorMessage",
      header: "Error Message",
      render: (row: ErrorLogItem) => (
        <div className="max-w-md truncate text-[11px] text-rose-700 font-medium" title={row.errorMessage}>
          {row.errorMessage}
        </div>
      ),
    },
    {
      key: "userIp",
      header: "User / IP",
      render: (row: ErrorLogItem) => (
        <div className="flex flex-col text-[11px] leading-tight max-w-[150px]">
          <span className="text-slate-800 font-medium truncate">
            {row.actorDisplayName || (row.userId && !isUuid(row.userId) ? row.userId : row.userId ? "System User" : "System")}
          </span>
          <span className="text-slate-400 font-mono text-[10px] tabular-nums">{row.ipAddress || "—"}</span>
        </div>
      ),
    },
    {
      key: "actions",
      header: "",
      align: "right",
      render: (row: ErrorLogItem) => (
        <div className="inline-flex items-center gap-1" onClick={(e) => e.stopPropagation()}>
          {row.correlationId && (
            <GhostButton
              size="icon"
              onClick={() => handleCopy(row.correlationId!)}
              className="h-6 w-6 text-slate-400 hover:text-blue-600"
              title={`Copy correlation ID: ${row.correlationId}`}
            >
              {copiedId === row.correlationId ? <Check className="w-3 h-3 text-emerald-600" /> : <Copy className="w-3 h-3" />}
            </GhostButton>
          )}
          <OutlineButton
            size="xs"
            onClick={() => setSelectedError(row)}
            className="text-rose-700 bg-rose-50/70 border-rose-200 hover:bg-rose-100 hover:text-rose-800 whitespace-nowrap"
          >
            <Terminal />
            <span>Stack</span>
          </OutlineButton>
        </div>
      ),
    },
  ];

  return (
    /* Provides the shared page layout, spacing, and responsive structure. */
    <PageShell className="md:h-[calc(100vh-1.5rem)] md:overflow-hidden">
      {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
      <DarkPageHeader
        breadcrumbs={["Security", "Audit Trail"]}
        pageTitle="Audit Trail"
        description="Comprehensive enterprise security logging, transactional business audit trail, and system diagnostic telemetry."
        onRefresh={() => fetchAuditLogs()}
        isRefreshing={loading}
        actions={
          canExport && activeTab !== "errors" ? (
            <div className="flex items-center gap-1.5">
              <SecondaryButton
                size="sm"
                onClick={() => handleExport("csv")}
                className="bg-white/10 hover:bg-white/20 text-white border-white/20"
              >
                <Download />
                CSV
              </SecondaryButton>
              <SecondaryButton
                size="sm"
                onClick={() => handleExport("excel")}
                className="bg-white/10 hover:bg-white/20 text-white border-white/20"
              >
                <Download />
                Excel
              </SecondaryButton>
              <SecondaryButton
                size="sm"
                onClick={() => handleExport("pdf")}
                className="bg-white/10 hover:bg-white/20 text-white border-white/20"
              >
                <Download />
                PDF
              </SecondaryButton>
            </div>
          ) : undefined
        }
      />

      <div className="flex-1 min-h-0 flex flex-col gap-2.5">
        {/* Compact Category Tabs */}
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="inline-flex items-center gap-1 p-1 bg-slate-100 border border-slate-200 rounded-lg">
            {canViewSecurity && (
              <button
                type="button"
                onClick={() => {
                  setActiveTab("security");
                  setPage(1);
                }}
                className={cn(
                  "flex items-center gap-1.5 px-3 py-1.5 text-xs font-semibold rounded-md transition-colors",
                  activeTab === "security"
                    ? "bg-blue-600 text-white shadow-xs"
                    : "text-slate-600 hover:text-slate-900 hover:bg-white/70"
                )}
              >
                <ShieldCheck className="w-3.5 h-3.5" />
                <span>Security Events</span>
                {activeTab === "security" && auditData.totalCount > 0 && (
                  <span className="ml-0.5 px-1.5 py-0 text-[10px] bg-white/20 text-white rounded-full tabular-nums">
                    {auditData.totalCount}
                  </span>
                )}
              </button>
            )}

            {canViewBusiness && (
              <button
                type="button"
                onClick={() => {
                  setActiveTab("business");
                  setPage(1);
                }}
                className={cn(
                  "flex items-center gap-1.5 px-3 py-1.5 text-xs font-semibold rounded-md transition-colors",
                  activeTab === "business"
                    ? "bg-blue-600 text-white shadow-xs"
                    : "text-slate-600 hover:text-slate-900 hover:bg-white/70"
                )}
              >
                <FileText className="w-3.5 h-3.5" />
                <span>Business Changes</span>
                {activeTab === "business" && auditData.totalCount > 0 && (
                  <span className="ml-0.5 px-1.5 py-0 text-[10px] bg-white/20 text-white rounded-full tabular-nums">
                    {auditData.totalCount}
                  </span>
                )}
              </button>
            )}

            {canViewErrors && (
              <button
                type="button"
                onClick={() => {
                  setActiveTab("errors");
                  setPage(1);
                }}
                className={cn(
                  "flex items-center gap-1.5 px-3 py-1.5 text-xs font-semibold rounded-md transition-colors",
                  activeTab === "errors"
                    ? "bg-blue-600 text-white shadow-xs"
                    : "text-slate-600 hover:text-slate-900 hover:bg-white/70"
                )}
              >
                <AlertTriangle className="w-3.5 h-3.5" />
                <span>Technical Errors</span>
                {activeTab === "errors" && errorData.totalCount > 0 && (
                  <span className="ml-0.5 px-1.5 py-0 text-[10px] bg-white/20 text-white rounded-full tabular-nums">
                    {errorData.totalCount}
                  </span>
                )}
              </button>
            )}
          </div>

          {hasActiveFilters && (
            <button
              type="button"
              onClick={handleResetFilters}
              className="text-xs font-medium text-blue-600 hover:text-blue-800 hover:underline px-2 py-1"
            >
              Reset filters
            </button>
          )}
        </div>

        {/* Compact Single-Row Filter Bar */}
        <div className="bg-white border border-slate-200 rounded-lg p-2.5 shadow-2xs">
          <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-8 gap-2 items-end">
            <div>
              <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">From</label>
              <input
                type="date"
                value={startDate}
                onChange={(e) => {
                  setStartDate(e.target.value);
                  setPage(1);
                }}
                className="w-full text-xs h-8 px-2 border border-slate-300 rounded-md bg-white focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <div>
              <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">To</label>
              <input
                type="date"
                value={endDate}
                onChange={(e) => {
                  setEndDate(e.target.value);
                  setPage(1);
                }}
                className="w-full text-xs h-8 px-2 border border-slate-300 rounded-md bg-white focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <div>
              <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">Module</label>
              <StandardSelect
                value={selectedModule}
                placeholder="All modules"
                onValueChange={(val) => {
                  setSelectedModule(val || "");
                  setPage(1);
                }}
                options={lookups.modules.map((m) => ({ value: m, label: m }))}
              />
            </div>

            {activeTab !== "errors" && (
              <div>
                <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">Action</label>
                <StandardSelect
                  value={selectedAction}
                  placeholder="All actions"
                  onValueChange={(val) => {
                    setSelectedAction(val || "");
                    setPage(1);
                  }}
                  options={lookups.actionTypes.map((a) => ({ value: a, label: a }))}
                />
              </div>
            )}

            {activeTab !== "errors" && (
              <div>
                <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">Result</label>
                <StandardSelect
                  value={selectedResult}
                  placeholder="All results"
                  onValueChange={(val) => {
                    setSelectedResult(val || "");
                    setPage(1);
                  }}
                  options={[
                    { value: "SUCCESS", label: "SUCCESS" },
                    { value: "FAILURE", label: "FAILURE" },
                    { value: "DENIED", label: "DENIED" },
                    { value: "WARNING", label: "WARNING" },
                  ]}
                />
              </div>
            )}

            {activeTab !== "errors" && (
              <div>
                <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">Severity</label>
                <StandardSelect
                  value={selectedSeverity}
                  placeholder="All severities"
                  onValueChange={(val) => {
                    setSelectedSeverity(val || "");
                    setPage(1);
                  }}
                  options={[
                    { value: "INFORMATION", label: "INFORMATION" },
                    { value: "WARNING", label: "WARNING" },
                    { value: "ERROR", label: "ERROR" },
                    { value: "CRITICAL", label: "CRITICAL" },
                  ]}
                />
              </div>
            )}

            <div className={cn(activeTab === "errors" ? "col-span-2 sm:col-span-4 lg:col-span-5" : "col-span-2")}>
              <label className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wider mb-1">Search</label>
              <TextInput
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                placeholder="Description, record, user, correlation..."
                className="h-8 text-xs"
              />
            </div>
          </div>
        </div>

        {/* Small Summary Cards Strip (backed by filtered server counts) */}
        {activeTab === "errors" ? (
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-2">
            <div className="bg-white border border-slate-200 border-l-[3px] border-l-rose-500 rounded-md px-3 py-1.5 flex items-center justify-between">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500">Error Logs</span>
              <span className="text-sm font-bold text-rose-600 tabular-nums">{errorData.totalCount}</span>
            </div>
          </div>
        ) : (
          <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-2">
            <div className="bg-white border border-slate-200 border-l-[3px] border-l-blue-600 rounded-md px-3 py-1.5 flex items-center justify-between">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500">Entries</span>
              <span className="text-sm font-bold text-blue-700 tabular-nums">
                {auditData.summary?.totalEntries ?? auditData.totalCount}
              </span>
            </div>
            <div className="bg-white border border-slate-200 border-l-[3px] border-l-slate-500 rounded-md px-3 py-1.5 flex items-center justify-between">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500">Users</span>
              <span className="text-sm font-bold text-slate-800 tabular-nums">
                {auditData.summary?.uniqueUsers ?? "—"}
              </span>
            </div>
            <div className="bg-white border border-slate-200 border-l-[3px] border-l-emerald-500 rounded-md px-3 py-1.5 flex items-center justify-between">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500">Success</span>
              <span className="text-sm font-bold text-emerald-600 tabular-nums">
                {auditData.summary?.successCount ?? "—"}
              </span>
            </div>
            <div className="bg-white border border-slate-200 border-l-[3px] border-l-rose-500 rounded-md px-3 py-1.5 flex items-center justify-between">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500">Denied / Failed</span>
              <span className="text-sm font-bold text-rose-600 tabular-nums">
                {auditData.summary?.failedOrDeniedCount ?? "—"}
              </span>
            </div>
            <div className="bg-white border border-slate-200 border-l-[3px] border-l-amber-500 rounded-md px-3 py-1.5 flex items-center justify-between col-span-2 sm:col-span-1">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500">Warnings / Errors</span>
              <span className="text-sm font-bold text-amber-600 tabular-nums">
                {auditData.summary?.warningOrErrorCount ?? "—"}
              </span>
            </div>
          </div>
        )}

        {/* Dense Data Table */}
        <div className="flex-1 min-h-0 flex flex-col gap-2">
          {activeTab === "errors" ? (
            /* Displays the current records with the configured columns, loading state, and row actions. */
            <DataTable
              dense
              stickyHeader
              columns={errorColumns}
              data={sortedErrorItems}
              rowKey={(row) => row.errorId}
              isLoading={loading}
              sortField={sortField}
              sortDirection={sortDirection}
              onSort={handleSort}
              onRowClick={(row) => setSelectedError(row)}
              containerClassName="flex-1 min-h-0 flex flex-col"
              className="min-w-[780px]"
              emptyTitle="No error logs found"
              emptyDescription="No technical error log records match your filter criteria."
            />
          ) : (
            /* Displays the current records with the configured columns, loading state, and row actions. */
            <DataTable
              dense
              stickyHeader
              columns={auditColumns}
              data={sortedAuditItems}
              rowKey={(row) => row.auditId}
              isLoading={loading}
              sortField={sortField}
              sortDirection={sortDirection}
              onSort={handleSort}
              onRowClick={(row) => openDetailModal(row.auditId)}
              containerClassName="flex-1 min-h-0 flex flex-col"
              className="min-w-[920px]"
              emptyTitle="No audit records found"
              emptyDescription="No audit trail events match your filter criteria."
            />
          )}

          {/* Pagination */}
          <div className="shrink-0">
            <Pagination
              currentPage={page}
              totalPages={activeTab === "errors" ? errorData.totalPages : auditData.totalPages}
              totalRecords={activeTab === "errors" ? errorData.totalCount : auditData.totalCount}
              pageSize={pageSize}
              onPageChange={setPage}
              onPageSizeChange={(newSize) => {
                setPageSize(newSize);
                setPage(1);
              }}
            />
          </div>
        </div>
      </div>

      {/* ==================================================================== */}
      {/* Detail Diff Modal */}
      {/* ==================================================================== */}
      <DetailsDialog
        open={selectedAuditId !== null}
        onOpenChange={(open) => {
          if (!open) setSelectedAuditId(null);
        }}
        title={
          auditDetail
            ? `${auditDetail.actionType} — ${auditDetail.tableName}${
                auditDetail.recordId && !isUuid(auditDetail.recordId)
                  ? ` (${auditDetail.recordId})`
                  : ""
              }`
            : "Audit Event Details"
        }
        maxWidth="max-w-4xl"
      >
        {detailLoading ? (
          <div className="py-12 flex flex-col items-center justify-center gap-3">
            <RefreshCw className="w-8 h-8 text-blue-600 animate-spin" />
            <p className="text-sm text-slate-500">Loading audit details and value differences...</p>
          </div>
        ) : detailError ? (
          <AppAlert variant="error" message={detailError} />
        ) : auditDetail ? (
          <div className="space-y-5">
            {/* Metadata Summary Banner */}
            <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 p-3.5 bg-slate-50 border border-slate-200 rounded-lg text-xs">
              <div>
                <span className="text-slate-400 block font-medium">Event Time (IST)</span>
                <span className="font-semibold text-slate-800" title={auditDetail.eventDateTime}>
                  {auditDetail.eventDateTime
                    ? formatDisplayDateTime(auditDetail.eventDateTime, { includeTimezoneLabel: true })
                    : "—"}
                </span>
              </div>
              <div>
                <span className="text-slate-400 block font-medium">Performed By</span>
                <span className="font-semibold text-slate-800">
                  {auditDetail.actorDisplayName ||
                    (auditDetail.performedByLoginID && !isUuid(auditDetail.performedByLoginID)
                      ? auditDetail.performedByLoginID
                      : auditDetail.userId && !isUuid(auditDetail.userId)
                      ? auditDetail.userId
                      : auditDetail.performedByLoginID || auditDetail.userId
                      ? "System User"
                      : "System")}
                </span>
              </div>
              <div>
                <span className="text-slate-400 block font-medium">Result / Severity</span>
                <div className="flex items-center gap-1.5 mt-0.5">
                  <StatusBadge
                    status={auditDetail.result === "SUCCESS" ? "active" : "error"}
                    label={auditDetail.result}
                  />
                  <span className="text-[11px] font-mono text-slate-500">{auditDetail.severity}</span>
                </div>
              </div>
              <div>
                <span className="text-slate-400 block font-medium">Correlation ID</span>
                <span className="font-mono text-slate-700 text-[11px] block truncate" title={auditDetail.correlationId || ""}>
                  {auditDetail.correlationId || "—"}
                </span>
              </div>
            </div>

            {/* Request Telemetry */}
            <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 p-3 bg-slate-50/50 border border-slate-100 rounded-lg text-xs font-mono">
              <div>
                <span className="text-slate-400 block text-[11px]">IP Address</span>
                <span className="text-slate-700">{auditDetail.ipAddress || "—"}</span>
              </div>
              <div>
                <span className="text-slate-400 block text-[11px]">HTTP Request</span>
                <span className="text-slate-700">
                  {auditDetail.httpMethod ? `${auditDetail.httpMethod} ${auditDetail.requestPath || ""}` : "—"}
                </span>
              </div>
              <div>
                <span className="text-slate-400 block text-[11px]">Affected User</span>
                <span className="text-slate-700">{auditDetail.affectedUserID || "—"}</span>
              </div>
              <div>
                <span className="text-slate-400 block text-[11px]">Source</span>
                <span className="text-slate-700">{auditDetail.source}</span>
              </div>
            </div>

            {/* Narration */}
            {auditDetail.narration && (
              <div className="p-3 bg-blue-50/60 border border-blue-200/60 rounded-lg text-xs text-blue-900">
                <span className="font-semibold block mb-0.5">Audit Narration:</span>
                {auditDetail.narration}
              </div>
            )}

            {/* Failure Reason */}
            {auditDetail.failureReason && (
              <div className="p-3 bg-rose-50 border border-rose-200 rounded-lg text-xs text-rose-900">
                <span className="font-semibold block mb-0.5">Failure Reason:</span>
                {auditDetail.failureReason}
              </div>
            )}

            {/* Sensitive Data Notice */}
            {!canViewSensitive && (
              <div className="p-1 bg-amber-50 border border-amber-200 rounded text-xs text-amber-800 flex items-center gap-2">
                <ShieldCheck className="w-4 h-4 text-amber-600 shrink-0" />
                <span>
                  Sensitive fields, credentials, and bank account numbers are redacted in accordance with Access ID 2007.
                </span>
              </div>
            )}

            {/* Value Diff Comparison Table */}
            <div>
              <h4 className="text-xs font-bold uppercase tracking-wider text-slate-700 mb-2">
                Attribute Value Comparison (Previous vs New)
              </h4>

              {parsedDiffRows.length > 0 ? (
                <div className="border border-slate-200 rounded-lg overflow-hidden">
                  <table className="w-full text-xs divide-y divide-slate-200">
                    <thead className="bg-slate-100 font-semibold text-slate-700">
                      <tr>
                        <th className="px-1 py-1 text-left w-1/4">Field / Property</th>
                        <th className="px-1 py-1 text-left w-1/3">Previous Value</th>
                        <th className="px-1 py-1 text-left w-1/3">New Value</th>
                        <th className="px-1 py-1 text-center w-20">Status</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100 bg-white">
                      {parsedDiffRows.map((diff) => (
                        <tr
                          key={diff.field}
                          className={cn(
                            diff.isDifferent ? "bg-amber-50/40" : "",
                            "hover:bg-slate-50 transition-colors"
                          )}
                        >
                          <td className="px-1 py-1 font-mono font-medium text-slate-800 break-all">
                            {diff.field}
                          </td>
                          <td className="px-1 py-1 font-mono break-all text-slate-600">
                            {diff.oldVal ? (
                              <span
                                className={cn(
                                  diff.isDifferent ? "text-amber-900 line-through decoration-amber-500" : ""
                                )}
                              >
                                {diff.oldVal}
                              </span>
                            ) : (
                              <span className="text-slate-300 italic">—</span>
                            )}
                          </td>
                          <td className="px-1 py-1 font-mono break-all">
                            {diff.newVal ? (
                              <span className={cn(diff.isDifferent ? "text-emerald-700 font-bold" : "text-slate-600")}>
                                {diff.newVal}
                              </span>
                            ) : (
                              <span className="text-slate-300 italic">—</span>
                            )}
                          </td>
                          <td className="px-1 py-1 text-center">
                            {diff.isAdded ? (
                              <span className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-emerald-100 text-emerald-800">
                                ADDED
                              </span>
                            ) : diff.isRemoved ? (
                              <span className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-rose-100 text-rose-800">
                                REMOVED
                              </span>
                            ) : diff.isDifferent ? (
                              <span className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-amber-100 text-amber-800">
                                CHANGED
                              </span>
                            ) : (
                              <span className="text-[10px] text-slate-400">SAME</span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : (
                <div className="py-6 px-4 bg-slate-50 border border-slate-200 rounded-lg text-center text-xs text-slate-500">
                  No individual field differences recorded for this action.
                </div>
              )}
            </div>
          </div>
        ) : null}
      </DetailsDialog>

      {/* ==================================================================== */}
      {/* Error Log Stack Trace Modal */}
      {/* ==================================================================== */}
      <DetailsDialog
        open={selectedError !== null}
        onOpenChange={(open) => {
          if (!open) setSelectedError(null);
        }}
        title="Technical Error Diagnostic Trace"
        maxWidth="max-w-4xl"
      >
        {selectedError && (
          <div className="space-y-1">
            <div className="p-3 bg-rose-50 border border-rose-200 rounded-lg text-xs">
              <span className="font-bold text-rose-900 block mb-1">Error Message:</span>
              <p className="font-mono text-rose-800 break-words">{selectedError.errorMessage}</p>
            </div>

            <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 text-xs font-mono bg-slate-50 p-1 rounded border border-slate-200">
              <div>
                <span className="text-slate-400 block text-[11px]">Module:</span>
                <span className="text-slate-800 font-semibold">{selectedError.module || "General"}</span>
              </div>
              <div>
                <span className="text-slate-400 block text-[11px]">Procedure:</span>
                <span className="text-slate-800 truncate block">{selectedError.procName || selectedError.errorProcedure || "—"}</span>
              </div>
              <div>
                <span className="text-slate-400 block text-[11px]">Error Number:</span>
                <span className="text-slate-800">{selectedError.errorNumber ?? "—"}</span>
              </div>
              <div>
                <span className="text-slate-400 block text-[11px]">Correlation ID:</span>
                <span className="text-slate-800 truncate block">{selectedError.correlationId || "—"}</span>
              </div>
            </div>

            <div>
              <div className="flex items-center justify-between mb-1.5">
                <span className="text-xs font-bold text-slate-700 uppercase tracking-wider">Stack Trace:</span>
                {selectedError.stackTrace && (
                  <button
                    type="button"
                    onClick={() => handleCopy(selectedError.stackTrace!)}
                    className="text-xs text-blue-600 hover:text-blue-800 flex items-center gap-1"
                  >
                    <Copy className="w-3.5 h-3.5" />
                    <span>Copy Trace</span>
                  </button>
                )}
              </div>
              <pre className="p-3 bg-slate-900 text-slate-100 rounded-lg text-[11px] font-mono overflow-x-auto max-h-96 whitespace-pre-wrap">
                {selectedError.stackTrace || "No server stack trace captured for this error entry."}
              </pre>
            </div>
          </div>
        )}
      </DetailsDialog>
    </PageShell>
  );
}

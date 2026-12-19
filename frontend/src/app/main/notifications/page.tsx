"use client";
// Renders the employee notifications inbox page and coordinates data-loading and user actions.

import React, { useEffect, useState, useCallback } from "react";
import { useRouter } from "next/navigation";
import {
  Bell,
  CheckCheck,
  ExternalLink,
  Inbox,
  Lock,
  Search,
  CheckCircle2,
  Trash2,
  Clock,
} from "lucide-react";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import { useAppToast } from "@/Contexts/ToastContext";
import { SecondaryButton } from "@/components/ui/button";
import { StandardSelect } from "@/components/select";
import { Pagination } from "@/components/data/Pagination";
import {
  NotificationItem,
  fetchUserNotifications,
  markNotificationAsRead,
  markAllNotificationsAsRead,
  dismissNotification,
  notificationHub,
} from "@/utils/notifications";
import { formatRelativeTime, formatExactLocalDateTime, useLiveRelativeTime } from "@/utils/datetime";
import { cn } from "@/lib/utils";
/** Selects the badge label and colors used for a notification priority. */
function getPriorityBadge(priority: string) {
  const p = priority?.toUpperCase();
  switch (p) {
    case "CRITICAL":
      return <span className="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-bold bg-red-100 text-red-800 border border-red-200">CRITICAL</span>;
    case "HIGH":
      return <span className="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-bold bg-amber-100 text-amber-800 border border-amber-200">HIGH</span>;
    case "NORMAL":
      return <span className="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-semibold bg-blue-100 text-blue-800 border border-blue-200">NORMAL</span>;
    case "LOW":
    default:
      return <span className="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-medium bg-slate-100 text-slate-700 border border-slate-200">LOW</span>;
  }
}
/** Renders the notifications page interface and coordinates its page-level state and interactions. */
export default function NotificationsPage() {
  const router = useRouter();
  useLiveRelativeTime(30000);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const toast = useAppToast();
  const setAlert = useCallback((val: { variant: "success" | "error" | "info"; message: string } | null) => {
    if (val) {
      if (val.variant === "success") {
        toast.success(val.message);
      } else if (val.variant === "info") {
        toast.info(val.message);
      } else {
        toast.error(val.message);
      }
    }
  }, [toast]);

  // Inbox state
  const [notifications, setNotifications] = useState<NotificationItem[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [unreadCount, setUnreadCount] = useState(0);
  const [currentPage, setCurrentPage] = useState(1);
  const pageSize = 15;
  const [filterModule, setFilterModule] = useState<string>("ALL");
  const [filterPriority, setFilterPriority] = useState<string>("ALL");
  const [filterStatus, setFilterStatus] = useState<"ALL" | "UNREAD" | "READ">("ALL");
  const [searchTerm, setSearchTerm] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");

  // Load Notifications
  const loadNotifications = useCallback(async () => {
    setIsRefreshing(true);
    try {
      const res = await fetchUserNotifications({
        module: filterModule,
        priority: filterPriority,
        status: filterStatus,
        searchTerm: appliedSearch,
        pageNumber: currentPage,
        pageSize,
      });

      setNotifications(res.items || []);
      setTotalCount(res.totalCount || 0);
      setUnreadCount(res.unreadCount || 0);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg || "Failed to load notifications." });
    } finally {
      setIsRefreshing(false);
    }
  }, [filterModule, filterPriority, filterStatus, appliedSearch, currentPage, pageSize]);

  useEffect(() => {
    let ignore = false;
    /** Loads the current notification page and synchronizes the results with state. */
    async function loadData() {
      await Promise.resolve();
      if (ignore) return;
      void loadNotifications();
    }
    void loadData();
    return () => {
      ignore = true;
    };
  }, [loadNotifications]);

  // Real-time hook for inbox updates
  useEffect(() => {
    void notificationHub.connect();
    const unsub = notificationHub.subscribeNotifications(() => {
      void loadNotifications();
    });
    return () => {
      unsub();
    };
  }, [loadNotifications]);

  /** Handles the search submit interaction and applies the related state or API updates. */
  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setCurrentPage(1);
    setAppliedSearch(searchTerm.trim());
  };

  /** Handles the mark as read interaction and applies the related state or API updates. */
  const handleMarkAsRead = async (notificationId: number) => {
    try {
      const ok = await markNotificationAsRead(notificationId);
      if (ok) {
        setNotifications((prev) =>
          prev.map((n) =>
            n.notificationId === notificationId
              ? { ...n, isRead: true, readDate: new Date().toISOString() }
              : n
          )
        );
        setUnreadCount((c) => Math.max(0, c - 1));
      }
    } catch {
      setAlert({ variant: "error", message: "Failed to mark notification as read." });
    }
  };

  /** Handles the mark all read interaction and applies the related state or API updates. */
  const handleMarkAllRead = async () => {
    try {
      setIsRefreshing(true);
      const ok = await markAllNotificationsAsRead();
      if (ok) {
        setAlert({ variant: "success", message: "All notifications marked as read." });
        loadNotifications();
      }
    } catch {
      setAlert({ variant: "error", message: "Failed to mark all notifications as read." });
    } finally {
      setIsRefreshing(false);
    }
  };

  /** Handles the dismiss interaction and applies the related state or API updates. */
  const handleDismiss = async (item: NotificationItem) => {
    if (item.isMandatory) {
      setAlert({
        variant: "error",
        message: "Mandatory compliance and security notifications cannot be dismissed.",
      });
      return;
    }

    try {
      const res = await dismissNotification(item.notificationId);
      if (res.success) {
        setAlert({ variant: "success", message: res.message || "Notification dismissed." });
        setNotifications((prev) => prev.filter((n) => n.notificationId !== item.notificationId));
        setTotalCount((t) => Math.max(0, t - 1));
        if (!item.isRead) setUnreadCount((c) => Math.max(0, c - 1));
      } else {
        setAlert({ variant: "error", message: res.message || "Failed to dismiss notification." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg || "Failed to dismiss notification." });
    }
  };

  /** Handles the action click interaction and applies the related state or API updates. */
  const handleActionClick = (item: NotificationItem) => {
    if (!item.isRead) {
      markNotificationAsRead(item.notificationId).catch(() => {});
    }
    if (item.actionUrl && item.actionUrl.startsWith("/")) {
      router.push(item.actionUrl);
    }
  };

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.NOTIFICATIONS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          breadcrumbs={["Home", "Notifications"]}
          pageTitle="Notifications"
          description="Centralized employee notification inbox, real-time activity alerts, and updates."
          icon={<Bell className="w-4 h-4 text-blue-400" />}
          onRefresh={() => void loadNotifications()}
          isRefreshing={isRefreshing}
          actions={
            unreadCount > 0 ? (
              <SecondaryButton
                size="sm"
                onClick={handleMarkAllRead}
                disabled={isRefreshing}
                className="text-xs h-7 gap-1"
              >
                <CheckCheck className="w-3.5 h-3.5" />
                <span className="hidden sm:inline">Mark All as Read</span>
              </SecondaryButton>
            ) : null
          }
        />


        {/* Inbox Content */}
        <div className="mt-4 space-y-3">
          {/* Filter Bar */}
          <AppCard className="p-3">
            <form onSubmit={handleSearchSubmit} className="flex flex-wrap items-center gap-2.5">
              {/* Search */}
              <div className="relative flex-1 min-w-[200px]">
                <Search className="w-3.5 h-3.5 absolute left-2.5 top-1/2 -translate-y-1/2 text-slate-400" />
                <input
                  type="text"
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                  placeholder="Search by title, message, or ID..."
                  className="w-full pl-8 pr-3 py-1 text-xs border border-slate-300 rounded-md focus:outline-none focus:ring-1 focus:ring-blue-500 bg-white"
                />
              </div>

              {/* Module Filter */}
              <div className="w-36">
                <StandardSelect
                  value={filterModule}
                  clearable={false}
                  onValueChange={(val) => {
                    setFilterModule(val || "ALL");
                    setCurrentPage(1);
                  }}
                  options={[
                    { value: "ALL", label: "All Modules" },
                    { value: "Leave", label: "Leave" },
                    { value: "Attendance", label: "Attendance" },
                    { value: "Shifts", label: "Work Shifts" },
                    { value: "Payroll", label: "Payroll" },
                    { value: "Reports", label: "Reports" },
                    { value: "Security", label: "Security" },
                  ]}
                />
              </div>

              {/* Priority Filter */}
              <div className="w-32">
                <StandardSelect
                  value={filterPriority}
                  clearable={false}
                  onValueChange={(val) => {
                    setFilterPriority(val || "ALL");
                    setCurrentPage(1);
                  }}
                  options={[
                    { value: "ALL", label: "All Priorities" },
                    { value: "CRITICAL", label: "Critical" },
                    { value: "HIGH", label: "High" },
                    { value: "NORMAL", label: "Normal" },
                    { value: "LOW", label: "Low" },
                  ]}
                />
              </div>

              {/* Status Filter Buttons */}
              <div className="flex items-center gap-1 bg-slate-100 p-0.5 rounded-md border border-slate-200 text-xs">
                <button
                  type="button"
                  onClick={() => {
                    setFilterStatus("ALL");
                    setCurrentPage(1);
                  }}
                  className={`px-2.5 py-1 rounded text-[11px] font-medium transition-colors ${
                    filterStatus === "ALL"
                      ? "bg-white text-slate-900 shadow-xs font-semibold"
                      : "text-slate-500 hover:text-slate-900"
                  }`}
                >
                  All
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setFilterStatus("UNREAD");
                    setCurrentPage(1);
                  }}
                  className={`px-2.5 py-1 rounded text-[11px] font-medium transition-colors ${
                    filterStatus === "UNREAD"
                      ? "bg-white text-blue-700 shadow-xs font-semibold"
                      : "text-slate-500 hover:text-slate-900"
                  }`}
                >
                  Unread ({unreadCount})
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setFilterStatus("READ");
                    setCurrentPage(1);
                  }}
                  className={`px-2.5 py-1 rounded text-[11px] font-medium transition-colors ${
                    filterStatus === "READ"
                      ? "bg-white text-slate-900 shadow-xs font-semibold"
                      : "text-slate-500 hover:text-slate-900"
                  }`}
                >
                  Read
                </button>
              </div>

              <SecondaryButton type="submit" size="sm" className="text-xs h-7">
                Search
              </SecondaryButton>
            </form>
          </AppCard>

          {/* Notifications List */}
          <div className="space-y-2">
            {notifications.length === 0 ? (
              /* Groups related information and controls into a visual section. */
              <AppCard className="p-8 text-center text-slate-500">
                <div className="flex flex-col items-center justify-center space-y-2">
                  <Inbox className="w-10 h-10 text-slate-300 stroke-[1.5]" />
                  <p className="text-sm font-medium text-slate-700">No notifications found</p>
                  <p className="text-xs text-slate-400">
                    {filterStatus === "UNREAD"
                      ? "You're all caught up! No unread notifications."
                      : "There are no notifications matching your current filter criteria."}
                  </p>
                </div>
              </AppCard>
            ) : (
              notifications.map((item) => (
                <div
                  key={item.notificationId}
                  className={cn(
                    "p-3.5 rounded-xl border transition-all duration-150 flex flex-col sm:flex-row sm:items-start justify-between gap-3",
                    item.isRead
                      ? "bg-white/70 border-slate-200 text-slate-700 hover:bg-slate-50/80"
                      : "bg-blue-50/40 border-blue-200/80 text-slate-900 shadow-xs hover:bg-blue-50/70"
                  )}
                >
                  {/* Left Column: Details */}
                  <div className="flex items-start gap-3 flex-1 min-w-0">
                    {/* Unread indicator */}
                    <div className="mt-1 flex-shrink-0">
                      {item.isRead ? (
                        <div className="w-2 h-2 rounded-full bg-slate-300" />
                      ) : (
                        <div className="w-2.5 h-2.5 rounded-full bg-blue-600 ring-4 ring-blue-100" />
                      )}
                    </div>

                    <div className="space-y-1 flex-1 min-w-0">
                      <div className="flex flex-wrap items-center gap-1.5">
                        {getPriorityBadge(item.priority)}
                        <span className="px-2 py-0.5 rounded text-[10px] font-semibold bg-slate-100 text-slate-700 border border-slate-200">
                          {item.module}
                        </span>

                        {item.isMandatory && (
                          <span
                            className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10px] font-semibold bg-amber-50 text-amber-800 border border-amber-200"
                            title="Mandatory organizational compliance notification"
                          >
                            <Lock className="w-2.5 h-2.5" /> Mandatory
                          </span>
                        )}

                        <span
                          className="text-[11px] text-slate-400 flex items-center gap-1 ml-auto"
                          title={formatExactLocalDateTime(item.createdDate)}
                        >
                          <Clock className="w-3 h-3 text-slate-400" />
                          {formatRelativeTime(item.createdDate)}
                        </span>
                      </div>

                      <h4
                        className={cn(
                          "text-xs font-semibold leading-tight break-words",
                          item.isRead ? "text-slate-800" : "text-slate-950 font-bold"
                        )}
                      >
                        {item.title}
                      </h4>

                      <p className="text-xs text-slate-600 leading-relaxed whitespace-pre-wrap break-words">
                        {item.message}
                      </p>
                    </div>
                  </div>

                  {/* Right Column: Actions */}
                  <div className="flex items-center sm:flex-col sm:items-end gap-1.5 self-end sm:self-auto flex-shrink-0 pt-2 sm:pt-0">
                    {item.actionUrl && (
                      <button
                        type="button"
                        onClick={() => handleActionClick(item)}
                        className="inline-flex items-center gap-1 px-2.5 py-1 rounded text-xs font-semibold text-blue-700 bg-blue-50 border border-blue-200 hover:bg-blue-100 transition-colors"
                      >
                        <ExternalLink className="w-3 h-3" />
                        <span>Open</span>
                      </button>
                    )}

                    <div className="flex items-center gap-1">
                      {!item.isRead && (
                        <button
                          type="button"
                          onClick={() => handleMarkAsRead(item.notificationId)}
                          className="p-1 rounded text-slate-400 hover:text-blue-600 hover:bg-slate-100 transition-colors"
                          title="Mark as read"
                        >
                          <CheckCircle2 className="w-4 h-4" />
                        </button>
                      )}

                      {!item.isMandatory && (
                        <button
                          type="button"
                          onClick={() => handleDismiss(item)}
                          className="p-1 rounded text-slate-400 hover:text-red-600 hover:bg-slate-100 transition-colors"
                          title="Dismiss notification"
                        >
                          <Trash2 className="w-4 h-4" />
                        </button>
                      )}
                    </div>
                  </div>
                </div>
              ))
            )}
          </div>

          {/* Pagination */}
          {totalCount > pageSize && (
            <div className="pt-2">
              <Pagination
                currentPage={currentPage}
                totalPages={Math.max(1, Math.ceil(totalCount / pageSize))}
                totalRecords={totalCount}
                pageSize={pageSize}
                onPageChange={(page) => setCurrentPage(page)}
              />
            </div>
          )}
        </div>
      </PageShell>
    </AuthGuardAccess>
  );
}

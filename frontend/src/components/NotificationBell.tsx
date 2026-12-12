"use client";
// Provides the reusable notification bell interface used across the frontend.

import React, { useState, useEffect, useRef } from "react";
import { useRouter } from "next/navigation";
import { Bell, CheckCheck, ExternalLink, Sparkles, Clock } from "lucide-react";
import {
  NotificationItem,
  fetchUserNotifications,
  fetchUnreadCount,
  markNotificationAsRead,
  markAllNotificationsAsRead,
  notificationHub,
} from "@/utils/notifications";
import { formatRelativeTime, formatExactLocalDateTime, useLiveRelativeTime } from "@/utils/datetime";

// Returns the result produced by get priority color.
function getPriorityColor(priority: string): { bg: string; dot: string; text: string } {
  switch (priority?.toUpperCase()) {
    case "CRITICAL":
      return { bg: "bg-red-50 text-red-700 border-red-200", dot: "bg-red-500", text: "text-red-700" };
    case "HIGH":
      return { bg: "bg-amber-50 text-amber-700 border-amber-200", dot: "bg-amber-500", text: "text-amber-700" };
    case "NORMAL":
      return { bg: "bg-blue-50 text-blue-700 border-blue-200", dot: "bg-blue-500", text: "text-blue-700" };
    case "LOW":
    default:
      return { bg: "bg-slate-50 text-slate-600 border-slate-200", dot: "bg-slate-400", text: "text-slate-600" };
  }
}

// Renders the notification bell interface and coordinates its data and user interactions.
export default function NotificationBell() {
  const router = useRouter();
  useLiveRelativeTime(30000);
  const [isOpen, setIsOpen] = useState(false);
  const [unreadCount, setUnreadCount] = useState(0);
  const [notifications, setNotifications] = useState<NotificationItem[]>([]);
  const [filter, setFilter] = useState<"ALL" | "UNREAD">("ALL");
  const [isLoading, setIsLoading] = useState(false);
  const [isConnected, setIsConnected] = useState(false);
  const popoverRef = useRef<HTMLDivElement>(null);

  // Load unread count & initial list
  const refreshNotifications = async () => {
    try {

      // promise.all means that both fetchUnreadCount and fetchUserNotifications will be executed in parallel, 
      // and the results will be returned as an array.
      // The first element of the array will be the result of fetchUnreadCount, 
      // and the second element will be the result of fetchUserNotifications.
      // why we use Promise.all here is to improve performance by executing both asynchronous operations concurrently,
      // instead of waiting for one to finish before starting the other.
      const [count, paged] = await Promise.all([
        fetchUnreadCount(),
        fetchUserNotifications({ pageNumber: 1, pageSize: 10 }), // pageNumber means the page number for pagination
      ]);
      setUnreadCount(count);
      setNotifications(paged.items || []);
    } catch {
      // Graceful ignore
    }
  };

  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load data.
    async function loadData() {
      await Promise.resolve();
      if (ignore) return;
      void refreshNotifications();
    }
    void loadData();

    // SignalR subscription
    void notificationHub.connect();
    const unsubStatus = notificationHub.subscribeStatus((connected) => {
      if (!ignore) setIsConnected(connected);
    });

    const unsubCount = notificationHub.subscribeCount((count) => {
      if (!ignore) setUnreadCount(count);
    });

    const unsubNotification = notificationHub.subscribeNotifications((newItem) => {
      if (!ignore && newItem && typeof newItem.notificationId === "number" && newItem.notificationId > 0) {
        setNotifications((prev) => {
          const exists = prev.some((x) => x.notificationId === newItem.notificationId);
          if (exists) {
            return prev.map((x) => (x.notificationId === newItem.notificationId ? newItem : x)); // Update existing notification
          }
          if (!newItem.isRead) {
            setUnreadCount((c) => c + 1);
          }
          return [newItem, ...prev];
        });
      }
    });

    // 45-second polling fallback
    const interval = setInterval(() => {
      if (!ignore) void refreshNotifications();
    }, 45000);

    const handleIdentityChanged = () => {
      if (!ignore) {
        setNotifications([]);
        setUnreadCount(0);
        void refreshNotifications();
      }
    };
    window.addEventListener("auth:identity-changed", handleIdentityChanged);

    return () => {
      ignore = true;
      unsubStatus();
      unsubCount();
      unsubNotification();
      clearInterval(interval);
      window.removeEventListener("auth:identity-changed", handleIdentityChanged);
    };
  }, []);

  // Close on outside click
  useEffect(() => {
    // Handles the click outside workflow.
    function handleClickOutside(event: MouseEvent) {
      if (popoverRef.current && !popoverRef.current.contains(event.target as Node)) {
        setIsOpen(false);
      }
    }
    if (isOpen) {
      document.addEventListener("mousedown", handleClickOutside);
    }
    return () => {
      document.removeEventListener("mousedown", handleClickOutside);
    };
  }, [isOpen]);

  // Handles the mark all read workflow.
  const handleMarkAllRead = async () => {
    try {
      setIsLoading(true);
      const success = await markAllNotificationsAsRead();
      if (success) {
        setUnreadCount(0);
        setNotifications((prev) =>
          prev.map((n) => ({ ...n, isRead: true, readDate: new Date().toISOString() }))
        );
      }
    } finally {
      setIsLoading(false);
    }
  };

  // Handles the item click workflow.
  const handleItemClick = async (item: NotificationItem) => {
    if (!item.isRead) {
      try {
        await markNotificationAsRead(item.notificationId);
        setUnreadCount((c) => Math.max(0, c - 1));
        setNotifications((prev) =>
          prev.map((n) =>
            n.notificationId === item.notificationId
              ? { ...n, isRead: true, readDate: new Date().toISOString() }
              : n
          )
        );
      } catch {
        // Continue navigation even if read status fails
      }
    }

    setIsOpen(false);

    if (item.actionUrl && item.actionUrl.startsWith("/")) {
      router.push(item.actionUrl);
    }
  };

  const filteredItems = notifications.filter((item) => {
    if (!item || typeof item.notificationId !== "number" || item.notificationId <= 0) return false;
    if (filter === "UNREAD") return !item.isRead;
    return true;
  });

  return (
    <div className="relative inline-block" ref={popoverRef}>
      {/* Bell Trigger Button */}
      <button
        type="button"
        onClick={() => {
          setIsOpen(!isOpen);
          if (!isOpen) refreshNotifications();
        }}
        className="relative p-1.5 rounded-md text-slate-300 hover:text-white hover:bg-slate-800 transition-colors focus:outline-none focus:ring-2 focus:ring-blue-500/50"
        title="Notifications"
        aria-label={`Notifications (${unreadCount} unread)`}
      >
        <Bell className="w-4 h-4" />
        {unreadCount > 0 && (
          <span className="absolute -top-1 -right-1 min-w-[18px] h-[18px] px-1 flex items-center justify-center bg-red-600 text-white text-[10px] font-bold rounded-full border-2 border-[#1e293b] shadow-sm animate-in fade-in zoom-in duration-150">
            {unreadCount > 99 ? "99+" : unreadCount}
          </span>
        )}
      </button>

      {/* Popover Dropdown */}
      {isOpen && (
        <div className="absolute right-0 mt-2 w-80 sm:w-96 bg-white rounded-xl shadow-2xl border border-slate-200 overflow-hidden z-50 text-slate-800 animate-in fade-in slide-in-from-top-2 duration-150">
          {/* Header */}
          <div className="px-3.5 py-2.5 bg-slate-900 text-white flex items-center justify-between border-b border-slate-800">
            <div className="flex items-center gap-2">
              <span className="font-semibold text-xs tracking-wide">Notifications</span>
              {unreadCount > 0 && (
                <span className="px-1.5 py-0.5 text-[10px] font-bold bg-blue-600 text-white rounded-full">
                  {unreadCount}
                </span>
              )}
              <span
                className={`w-2 h-2 rounded-full ${
                  isConnected ? "bg-emerald-400" : "bg-slate-500"
                }`}
                title={isConnected ? "Real-time updates active" : "Polling fallback active"}
              />
            </div>
            {unreadCount > 0 && (
              <button
                type="button"
                onClick={handleMarkAllRead}
                disabled={isLoading}
                className="text-[11px] text-blue-400 hover:text-blue-300 flex items-center gap-1 font-medium transition-colors disabled:opacity-50"
              >
                <CheckCheck className="w-3.5 h-3.5" />
                Mark all read
              </button>
            )}
          </div>

          {/* Filter Pills */}
          <div className="px-3 py-1.5 bg-slate-50 border-b border-slate-200 flex items-center justify-between text-xs">
            <div className="flex items-center gap-1">
              <button
                type="button"
                onClick={() => setFilter("ALL")}
                className={`px-2 py-0.5 rounded text-[11px] font-medium transition-colors ${
                  filter === "ALL"
                    ? "bg-white text-slate-900 shadow-xs border border-slate-300"
                    : "text-slate-500 hover:text-slate-800"
                }`}
              >
                All
              </button>
              <button
                type="button"
                onClick={() => setFilter("UNREAD")}
                className={`px-2 py-0.5 rounded text-[11px] font-medium transition-colors ${
                  filter === "UNREAD"
                    ? "bg-white text-slate-900 shadow-xs border border-slate-300"
                    : "text-slate-500 hover:text-slate-800"
                }`}
              >
                Unread ({unreadCount})
              </button>
            </div>
          </div>

          {/* Notification Items List */}
          <div className="max-h-80 overflow-y-auto divide-y divide-slate-100">
            {filteredItems.length === 0 ? (
              <div className="p-6 text-center text-slate-400 flex flex-col items-center justify-center gap-1.5">
                <Sparkles className="w-6 h-6 text-slate-300 mb-1" />
                <p className="text-xs font-semibold text-slate-700">All caught up!</p>
                <p className="text-[11px] text-slate-400">No new notifications to display.</p>
              </div>
            ) : (
              filteredItems.map((item) => {
                const priorityBadge = getPriorityColor(item.priority);
                const displayTime = item.eventOccurredAtUtc || item.createdAtUtc || item.createdDate;
                return (
                  <div
                    key={item.notificationId}
                    onClick={() => handleItemClick(item)}
                    className={`p-3 transition-colors cursor-pointer hover:bg-slate-50/90 relative ${
                      !item.isRead ? "bg-blue-50/30" : "bg-white"
                    }`}
                  >
                    <div className="flex items-start gap-2.5">
                      {/* Priority Dot */}
                      <span
                        className={`w-2 h-2 rounded-full mt-1.5 shrink-0 ${priorityBadge.dot}`}
                        title={`Priority: ${item.priority}`}
                      />

                      <div className="flex-1 min-w-0">
                        {/* Header: Module + Time + Unread indicator */}
                        <div className="flex items-center justify-between gap-1 mb-0.5">
                          <span className="text-[10px] font-semibold uppercase tracking-wider text-slate-500 bg-slate-100 px-1.5 py-0.2 rounded border border-slate-200">
                            {item.module || "System"}
                          </span>
                          <span
                            className="text-[10px] text-slate-400 flex items-center gap-0.5 cursor-help"
                            title={formatExactLocalDateTime(displayTime)}
                          >
                            <Clock className="w-2.5 h-2.5" />
                            {formatRelativeTime(displayTime)}
                          </span>
                        </div>

                        {/* Title */}
                        <p className={`text-xs font-semibold ${!item.isRead ? "text-slate-900" : "text-slate-700"} truncate`}>
                          {item.title}
                        </p>

                        {/* Message Preview */}
                        <p className="text-[11px] text-slate-600 line-clamp-2 mt-0.5 leading-snug">
                          {item.message}
                        </p>
                      </div>

                      {/* Unread badge */}
                      {!item.isRead && (
                        <span className="w-2 h-2 rounded-full bg-blue-600 shrink-0 mt-1" />
                      )}
                    </div>
                  </div>
                );
              })
            )}
          </div>

          {/* Footer: View All Link */}
          <div className="px-3.5 py-2 bg-slate-50 border-t border-slate-200 flex items-center justify-center">
            <button
              type="button"
              onClick={() => {
                setIsOpen(false);
                router.push("/main/notifications");
              }}
              className="text-xs font-semibold text-blue-600 hover:text-blue-700 flex items-center gap-1.5 transition-colors"
            >
              Open Notification Center
              <ExternalLink className="w-3 h-3" />
            </button>
          </div>
        </div>
      )}
    </div>
  );
}

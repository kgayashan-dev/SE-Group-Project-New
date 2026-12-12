// Provides shared notifications helpers used by frontend features.
import * as signalR from "@microsoft/signalr";
import { getApiBaseUrl } from "@/app/login/action";
import { parseUtcTimestamp } from "./datetime";
import { apiFetch } from "./apiClient";

export interface NotificationItem {
  notificationId: number;
  userId: string;
  notificationType: string;
  title: string;
  message: string;
  module: string;
  priority: "LOW" | "NORMAL" | "HIGH" | "CRITICAL";
  isRead: boolean;
  readDate: string | null;
  readAtUtc?: string | null;
  isDismissed: boolean;
  dismissedDate: string | null;
  actionUrl: string | null;
  isMandatory: boolean;
  createdDate: string;
  createdAtUtc?: string;
  eventOccurredAtUtc?: string | null;
  deliveredAtUtc?: string | null;
}

export interface NotificationPagedResult {
  items: NotificationItem[];
  totalCount: number;
  unreadCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

export interface NotificationFilter {
  module?: string;
  priority?: string;
  status?: "ALL" | "UNREAD" | "READ";
  searchTerm?: string;
  fromDate?: string;
  toDate?: string;
  pageNumber?: number;
  pageSize?: number;
}

export interface NotificationPreferenceItem {
  notificationTypeId: number;
  notificationTypeCode: string;
  notificationTypeName: string;
  module: string;
  isMandatory: boolean;
  inAppEnabled: boolean;
  emailEnabled: boolean;
  realTimeEnabled: boolean;
}

export interface NotificationCountResult {
  unreadCount: number;
  totalCount: number;
}

// ----------------------------------------------------------------------
// Normalization and Deduplication
// ----------------------------------------------------------------------

export function normalizeNotificationItem(raw: unknown): NotificationItem | null {
  if (!raw || typeof raw !== "object") {
    if (process.env.NODE_ENV !== "production") {
      console.warn("[Notifications] Discarding non-object notification payload:", raw);
    }
    return null;
  }

  const obj = raw as Record<string, unknown>;

  // Resolve ID across common property namings (notificationId, notificationID, NotificationID, id)
  const rawId = obj.notificationId ?? obj.notificationID ?? obj.NotificationID ?? obj.id ?? obj.ID;
  const numId = typeof rawId === "number" ? rawId : typeof rawId === "string" ? parseInt(rawId, 10) : NaN;

  if (isNaN(numId) || !isFinite(numId) || numId <= 0) {
    if (process.env.NODE_ENV !== "production") {
      console.warn(
        "[Notifications] Notification payload discarded because it did not contain a valid positive notificationId:",
        raw
      );
    }
    return null;
  }

  // Resolve action URL across property namings (actionUrl, navigationURL, NavigationURL, url)
  const rawUrl = obj.actionUrl ?? obj.navigationURL ?? obj.NavigationURL ?? obj.url ?? null;
  const actionUrl = typeof rawUrl === "string" && rawUrl.trim().length > 0 ? rawUrl.trim() : null;

  // Resolve priority
  let priority: "LOW" | "NORMAL" | "HIGH" | "CRITICAL" = "NORMAL";
  const rawPriority = typeof obj.priority === "string" ? obj.priority.toUpperCase().trim() : "";
  if (rawPriority === "CRITICAL") priority = "CRITICAL";
  else if (rawPriority === "HIGH") priority = "HIGH";
  else if (rawPriority === "LOW") priority = "LOW";
  else priority = "NORMAL";

  // Normalize dates using canonical UTC parser
  const parsedCreated = parseUtcTimestamp(obj.createdDate ?? obj.createdAtUtc);
  if (!parsedCreated && process.env.NODE_ENV !== "production") {
    console.warn("[Notifications] Missing or invalid createdDate in notification payload:", obj);
  }
  const createdDate = parsedCreated ? parsedCreated.toISOString() : "";

  const parsedRead = parseUtcTimestamp(obj.readDate ?? obj.readAtUtc);
  const readDate = parsedRead ? parsedRead.toISOString() : null;

  const parsedDismissed = parseUtcTimestamp(obj.dismissedDate);
  const dismissedDate = parsedDismissed ? parsedDismissed.toISOString() : null;

  const parsedEvent = parseUtcTimestamp(obj.eventOccurredAtUtc);
  const eventOccurredAtUtc = parsedEvent ? parsedEvent.toISOString() : null;

  const parsedDeliv = parseUtcTimestamp(obj.deliveredAtUtc);
  const deliveredAtUtc = parsedDeliv ? parsedDeliv.toISOString() : null;

  // Returns the normalized notification item.
  return {
    notificationId: numId,
    userId: typeof obj.userId === "string" ? obj.userId : typeof obj.loginId === "string" ? obj.loginId : "",
    notificationType:
      typeof obj.notificationType === "string"
        ? obj.notificationType
        : typeof obj.eventCode === "string"
        ? obj.eventCode
        : "General",
    title: typeof obj.title === "string" ? obj.title : "",
    message: typeof obj.message === "string" ? obj.message : "",
    module: typeof obj.module === "string" ? obj.module : "General",
    priority,
    isRead: Boolean(obj.isRead),
    readDate,
    readAtUtc: readDate,
    isDismissed: Boolean(obj.isDismissed),
    dismissedDate,
    actionUrl,
    isMandatory: Boolean(obj.isMandatory),
    createdDate,
    createdAtUtc: createdDate,
    eventOccurredAtUtc,
    deliveredAtUtc,
  };
}

// Performs deduplicate notifications for this feature.
export function deduplicateNotifications(items: NotificationItem[]): NotificationItem[] {
  if (!Array.isArray(items)) return [];
  const map = new Map<number, NotificationItem>();

  for (const item of items) {
    if (!item || typeof item.notificationId !== "number" || item.notificationId <= 0) continue;
    map.set(item.notificationId, item);
  }

  return Array.from(map.values()).sort((a, b) => {
    const timeA = parseUtcTimestamp(a.createdDate)?.getTime() ?? 0;
    const timeB = parseUtcTimestamp(b.createdDate)?.getTime() ?? 0;
    if (timeA !== timeB) return timeB - timeA;
    return b.notificationId - a.notificationId;
  });
}

// ----------------------------------------------------------------------
// REST API Helpers
// ----------------------------------------------------------------------

export async function fetchUserNotifications(
  filter: NotificationFilter = {}
): Promise<NotificationPagedResult> {
  const baseUrl = getApiBaseUrl();
  const params = new URLSearchParams();

  if (filter.module && filter.module !== "ALL") params.append("module", filter.module);
  if (filter.priority && filter.priority !== "ALL") params.append("priority", filter.priority);
  if (filter.status && filter.status !== "ALL") params.append("status", filter.status);
  if (filter.searchTerm) params.append("searchTerm", filter.searchTerm);
  if (filter.fromDate) params.append("fromDate", filter.fromDate);
  if (filter.toDate) params.append("toDate", filter.toDate);
  params.append("pageNumber", (filter.pageNumber || 1).toString());
  params.append("pageSize", (filter.pageSize || 20).toString());

  const response = await apiFetch(`${baseUrl}/api/Notification?${params.toString()}`, {
    method: "GET",
    credentials: "include",
    headers: {
      Accept: "application/json",
    },
  });

  if (!response.ok) {
    throw new Error(`Failed to load notifications: ${response.statusText}`);
  }

  const result = await response.json();
  const data = result?.data ?? result;

  const rawItems = Array.isArray(data?.items)
    ? data.items
    : Array.isArray(result?.items)
    ? result.items
    : [];

  const validItems: NotificationItem[] = [];
  for (const raw of rawItems) {
    const norm = normalizeNotificationItem(raw);
    if (norm) validItems.push(norm);
  }
  const items = deduplicateNotifications(validItems);

  const totalCount =
    typeof data?.totalCount === "number"
      ? data.totalCount
      : typeof data?.totalRecords === "number"
      ? data.totalRecords
      : typeof result?.totalCount === "number"
      ? result.totalCount
      : items.length;

  const unreadCount =
    typeof data?.unreadCount === "number"
      ? data.unreadCount
      : typeof result?.unreadCount === "number"
      ? result.unreadCount
      : 0;

  const pageNumber =
    typeof data?.pageNumber === "number"
      ? data.pageNumber
      : typeof data?.pageIndex === "number"
      ? data.pageIndex
      : typeof filter.pageNumber === "number"
      ? filter.pageNumber
      : 1;

  const pageSize =
    typeof data?.pageSize === "number"
      ? data.pageSize
      : typeof filter.pageSize === "number"
      ? filter.pageSize
      : 20;

  const totalPages =
    typeof data?.totalPages === "number"
      ? data.totalPages
      : pageSize > 0
      ? Math.ceil(totalCount / pageSize)
      : 0;

  return {
    items,
    totalCount,
    unreadCount,
    pageNumber,
    pageSize,
    totalPages,
  };
}

// Loads the data needed for fetch unread count.
export async function fetchUnreadCount(): Promise<number> {
  try {
    const baseUrl = getApiBaseUrl();
    const response = await apiFetch(`${baseUrl}/api/Notification/unread-count`, {
      method: "GET",
      headers: {
        Accept: "application/json",
      },
    });

    if (!response.ok) return 0;
    const result = await response.json();
    return result.unreadCount ?? (result.data?.unreadCount ?? 0);
  } catch {
    return 0;
  }
}

// Updates the requested state through mark notification as read.
export async function markNotificationAsRead(notificationId: number): Promise<boolean> {
  const baseUrl = getApiBaseUrl();
  const response = await apiFetch(`${baseUrl}/api/Notification/${notificationId}/read`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json",
    },
  });

  return response.ok;
}

// Updates the requested state through mark all notifications as read.
export async function markAllNotificationsAsRead(): Promise<boolean> {
  const baseUrl = getApiBaseUrl();
  const response = await apiFetch(`${baseUrl}/api/Notification/read-all`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json",
    },
  });

  return response.ok;
}

// Safely completes the dismiss notification operation.
export async function dismissNotification(notificationId: number): Promise<{ success: boolean; message?: string }> {
  const baseUrl = getApiBaseUrl();
  const response = await apiFetch(`${baseUrl}/api/Notification/${notificationId}/dismiss`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json",
    },
  });

  const data = await response.json().catch(() => null);
  if (!response.ok) {
    return { success: false, message: data?.message || "Failed to dismiss notification." };
  }
  return { success: true, message: data?.message };
}

// Loads the data needed for fetch notification preferences.
export async function fetchNotificationPreferences(): Promise<NotificationPreferenceItem[]> {
  const baseUrl = getApiBaseUrl();
  const response = await apiFetch(`${baseUrl}/api/Notification/preferences`, {
    method: "GET",
    headers: {
      Accept: "application/json",
    },
  });

  if (!response.ok) {
    throw new Error(`Failed to load notification preferences: ${response.statusText}`);
  }

  const result = await response.json();
  const rawList = Array.isArray(result?.data) ? result.data : Array.isArray(result) ? result : [];

  return rawList.map((item: Record<string, unknown>) => ({
    notificationTypeId:
      typeof item.notificationTypeId === "number"
        ? item.notificationTypeId
        : typeof item.notificationTypeID === "number"
        ? item.notificationTypeID
        : 0,
    notificationTypeCode:
      typeof item.notificationTypeCode === "string"
        ? item.notificationTypeCode
        : typeof item.notificationCode === "string"
        ? item.notificationCode
        : "",
    notificationTypeName:
      typeof item.notificationTypeName === "string"
        ? item.notificationTypeName
        : typeof item.notificationName === "string"
        ? item.notificationName
        : "",
    module: typeof item.module === "string" ? item.module : "",
    isMandatory: Boolean(item.isMandatory),
    inAppEnabled: item.inAppEnabled !== undefined ? Boolean(item.inAppEnabled) : true,
    emailEnabled: item.emailEnabled !== undefined ? Boolean(item.emailEnabled) : true,
    realTimeEnabled: item.realTimeEnabled !== undefined ? Boolean(item.realTimeEnabled) : true,
  }));
}

// Updates data through update notification preference and keeps the state consistent.
export async function updateNotificationPreference(
  typeId: number,
  channel: "IN_APP" | "EMAIL" | "REAL_TIME",
  enabled: boolean
): Promise<{ success: boolean; message?: string }> {
  const baseUrl = getApiBaseUrl();
  const response = await apiFetch(`${baseUrl}/api/Notification/preferences`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json",
    },
    body: JSON.stringify({
      notificationTypeId: typeId,
      channel,
      isEnabled: enabled,
      enabled,
    }),
  });

  const data = await response.json().catch(() => null);
  if (!response.ok) {
    return { success: false, message: data?.message || "Failed to update notification preference." };
  }
  return { success: true, message: data?.message };
}

// ----------------------------------------------------------------------
// SignalR Real-Time Client Manager
// ----------------------------------------------------------------------

type NotificationCallback = (notification: NotificationItem) => void;
type CountCallback = (unreadCount: number) => void;
type StatusCallback = (isConnected: boolean) => void;

class NotificationSignalRClient {
  private connection: signalR.HubConnection | null = null;
  private notificationListeners: Set<NotificationCallback> = new Set();
  private countListeners: Set<CountCallback> = new Set();
  private statusListeners: Set<StatusCallback> = new Set();
  private isConnecting = false;
  private currentAccountIdentity: string | null = null;

  public async connect(accountIdentity?: string): Promise<void> {
    if (typeof window === "undefined") return;

    if (this.connection && this.connection.state === signalR.HubConnectionState.Connected) {
      if (
        accountIdentity &&
        this.currentAccountIdentity &&
        this.currentAccountIdentity.toLowerCase() !== accountIdentity.toLowerCase()
      ) {
        if (process.env.NODE_ENV !== "production") {
          console.warn(
            `[SignalR] Switching accounts from ${this.currentAccountIdentity} to ${accountIdentity}. Re-establishing connection...`
          );
        }
        await this.disconnect();
      } else {
        return;
      }
    }

    if (this.isConnecting) return;

    this.isConnecting = true;
    try {
      const baseUrl = getApiBaseUrl();
      const hubUrl = `${baseUrl}/hubs/notifications`;

      if (!this.connection) {
        this.connection = new signalR.HubConnectionBuilder()
          .withUrl(hubUrl, {
            withCredentials: true,
          })
          .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
          .configureLogging(signalR.LogLevel.None)
          .build();

        this.connection.on("ReceiveNotification", (raw: unknown) => {
          const item = normalizeNotificationItem(raw);
          if (!item) return;

          this.notificationListeners.forEach((cb) => {
            try {
              cb(item);
            } catch (err) {
              console.error("[SignalR] Notification listener error:", err);
            }
          });
        });

        // Handles the count workflow.
        const handleCount = (unreadCount: number) => {
          const count = typeof unreadCount === "number" && !isNaN(unreadCount) ? Math.max(0, unreadCount) : 0;
          this.countListeners.forEach((cb) => {
            try {
              cb(count);
            } catch (err) {
              console.error("[SignalR] Count listener error:", err);
            }
          });
        };

        this.connection.on("UpdateUnreadCount", handleCount);
        this.connection.on("NotificationCountUpdated", handleCount);

        this.connection.onreconnecting(() => {
          this.notifyStatus(false);
        });

        this.connection.onreconnected(() => {
          this.notifyStatus(true);
        });

        this.connection.onclose(() => {
          this.notifyStatus(false);
        });
      }

      if (this.connection.state === signalR.HubConnectionState.Disconnected) {
        await this.connection.start();
        this.currentAccountIdentity = accountIdentity || null;
        this.notifyStatus(true);
      } else if (this.connection.state === signalR.HubConnectionState.Connected) {
        this.currentAccountIdentity = accountIdentity || null;
        this.notifyStatus(true);
      }
    } catch {
      // Non-blocking: fallback to REST polling gracefully
      this.notifyStatus(false);
    } finally {
      this.isConnecting = false;
    }
  }

  public async disconnect(): Promise<void> {
    if (this.connection) {
      try {
        await this.connection.stop();
      } catch {
        // Safe ignore
      }
      this.connection = null;
    }
    this.currentAccountIdentity = null;
    this.notifyStatus(false);
  }

  public resetState(): void {
    this.countListeners.forEach((cb) => {
      try {
        cb(0);
      } catch {
        // Safe ignore
      }
    });
  }

  public removeAllSubscriptions(): void {
    this.notificationListeners.clear();
    this.countListeners.clear();
    this.statusListeners.clear();
  }

  public subscribeNotifications(callback: NotificationCallback): () => void {
    this.notificationListeners.add(callback);
    return () => {
      this.notificationListeners.delete(callback);
    };
  }

  public subscribeCount(callback: CountCallback): () => void {
    this.countListeners.add(callback);
    return () => {
      this.countListeners.delete(callback);
    };
  }

  public subscribeStatus(callback: StatusCallback): () => void {
    this.statusListeners.add(callback);
    callback(this.isConnected());
    return () => {
      this.statusListeners.delete(callback);
    };
  }

  public isConnected(): boolean {
    return this.connection?.state === signalR.HubConnectionState.Connected;
  }

  private notifyStatus(connected: boolean): void {
    this.statusListeners.forEach((cb) => {
      try {
        cb(connected);
      } catch {
        // Safe ignore
      }
    });
  }
}

export const notificationHub = new NotificationSignalRClient();

// Utility methods and API contracts for Notification Settings Administration.
// Requires Access ID 3204 (Manage Notification Settings).

import { getApiBaseUrl } from "@/app/login/action";
import { apiFetch } from "@/utils/apiClient";

export interface AdminNotificationSettings {
  notificationSettingId: number;
  enableNotificationSystem: boolean;
  enableInAppNotifications: boolean;
  enableRealTimeNotifications: boolean;
  enableEmailNotifications: boolean;
  enableRetry: boolean;
  maxRetryAttempts: number;
  retryDelaySeconds: number;
  retentionDays: number;
  enableQuietHours: boolean;
  quietHoursStart: string;
  quietHoursEnd: string;
  emailSenderName: string;
  emailSenderAddress: string;
  reminderIntervalHours: number;
  emailAvailable?: boolean;
  expectedUpdatedDate?: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
}

export interface AdminNotificationTypeItem {
  notificationTypeId: number;
  notificationCode: string;
  notificationName: string;
  module: string;
  defaultPriority: string;
  isMandatory: boolean;
  isActive: boolean;
  inAppEnabled: boolean;
  emailEnabled: boolean;
  updatedDate: string | null;
  updatedBy: string | null;
}

export interface NotificationTemplateDetails {
  templateId: number;
  notificationTypeId: number;
  notificationCode: string;
  notificationName: string;
  module: string;
  isMandatory: boolean;
  channel: string;
  titleTemplate: string;
  messageTemplate: string;
  actionUrlTemplate: string | null;
  isActive: boolean;
  availablePlaceholders: string[];
  updatedDate: string | null;
  updatedBy: string | null;
}

export interface PreviewTemplateResponse {
  renderedTitle: string;
  renderedMessage: string;
  renderedActionUrl: string | null;
  unresolvedPlaceholders: string[];
}

/**
 * Resilient fetch wrapper for notification admin API endpoints.
 * Safely parses response bodies, avoids 'Unexpected end of JSON input' on empty/non-JSON responses,
 * and provides clear error messages for 401, 403, 404, and 500 status codes.
 */
async function safeAdminFetch<T = unknown>(
  url: string,
  init?: RequestInit
): Promise<{ success: boolean; data?: T; message?: string }> {
  try {
    const res = await apiFetch(url, {
      ...init,
      headers: {
        "Content-Type": "application/json",
        Accept: "application/json",
        ...(init?.headers || {}),
      },
    });

    let json: Record<string, unknown> | null = null;
    const text = await res.text();
    if (text && text.trim().length > 0) {
      try {
        json = JSON.parse(text) as Record<string, unknown>;
      } catch {
        json = null;
      }
    }

    if (res.ok) {
      if (json && typeof json === "object") {
        return {
          success: json.success !== false,
          data: (json.data !== undefined ? json.data : json) as T,
          message: typeof json.message === "string" ? json.message : undefined,
        };
      }
      return { success: true, data: undefined };
    }

    // Handle distinct HTTP error statuses
    if (res.status === 401) {
      return {
        success: false,
        message: "Your session has expired. Please sign in again.",
      };
    }

    if (res.status === 403) {
      return {
        success: false,
        message: (json && typeof json.message === "string")
          ? json.message
          : "You do not have permission to change these settings.",
      };
    }

    if (res.status === 404) {
      return {
        success: false,
        message: "This feature is currently unavailable. Please try again later.",
      };
    }

    const msg =
      (json && (typeof json.message === "string" ? json.message : typeof json.error === "string" ? json.error : null)) ||
      "Something went wrong. Please try again.";

    return { success: false, message: msg };
  } catch (err: unknown) {
    const msg = err instanceof TypeError
      ? "Unable to reach the server. Please try again."
      : err instanceof Error
      ? err.message
      : "Connection error. Please try again.";
    return { success: false, message: msg };
  }
}

export async function fetchAdminNotificationSettings(): Promise<{ success: boolean; data?: AdminNotificationSettings; message?: string }> {
  return safeAdminFetch<AdminNotificationSettings>(`${getApiBaseUrl()}/api/NotificationAdmin/GetSettings`, {
    method: "GET",
  });
}

export async function updateAdminNotificationSettings(
  settings: Partial<AdminNotificationSettings>
): Promise<{ success: boolean; message?: string }> {
  return safeAdminFetch(`${getApiBaseUrl()}/api/NotificationAdmin/UpdateSettings`, {
    method: "POST",
    body: JSON.stringify(settings),
  });
}

export async function fetchAdminNotificationTypes(): Promise<{ success: boolean; data?: AdminNotificationTypeItem[]; message?: string }> {
  return safeAdminFetch<AdminNotificationTypeItem[]>(`${getApiBaseUrl()}/api/NotificationAdmin/GetNotificationTypes`, {
    method: "GET",
  });
}

export async function updateNotificationTypeStatus(
  notificationTypeId: number,
  isActive: boolean
): Promise<{ success: boolean; message?: string }> {
  return safeAdminFetch(`${getApiBaseUrl()}/api/NotificationAdmin/UpdateNotificationTypeStatus`, {
    method: "POST",
    body: JSON.stringify({ notificationTypeId, isActive }),
  });
}

export async function updateNotificationTypePriority(
  notificationTypeId: number,
  defaultPriority: "LOW" | "NORMAL" | "HIGH" | "CRITICAL"
): Promise<{ success: boolean; message?: string }> {
  return safeAdminFetch(`${getApiBaseUrl()}/api/NotificationAdmin/UpdateNotificationTypePriority`, {
    method: "POST",
    body: JSON.stringify({ notificationTypeId, defaultPriority }),
  });
}

export async function updateNotificationChannels(
  notificationTypeId: number,
  inAppEnabled: boolean,
  emailEnabled: boolean
): Promise<{ success: boolean; message?: string }> {
  return safeAdminFetch(`${getApiBaseUrl()}/api/NotificationAdmin/UpdateNotificationChannels`, {
    method: "POST",
    body: JSON.stringify({ notificationTypeId, inAppEnabled, emailEnabled }),
  });
}

export async function fetchNotificationTemplate(
  notificationTypeId: number,
  channel: string = "IN_APP"
): Promise<{ success: boolean; data?: NotificationTemplateDetails; message?: string }> {
  return safeAdminFetch<NotificationTemplateDetails>(
    `${getApiBaseUrl()}/api/NotificationAdmin/GetTemplate?notificationTypeId=${notificationTypeId}&channel=${encodeURIComponent(channel)}`,
    {
      method: "GET",
    }
  );
}

export async function updateNotificationTemplate(params: {
  notificationTypeId: number;
  channel: string;
  titleTemplate: string;
  messageTemplate: string;
  actionUrlTemplate?: string | null;
  isActive: boolean;
}): Promise<{ success: boolean; message?: string }> {
  return safeAdminFetch(`${getApiBaseUrl()}/api/NotificationAdmin/UpdateTemplate`, {
    method: "POST",
    body: JSON.stringify(params),
  });
}

export async function previewNotificationTemplate(params: {
  titleTemplate: string;
  messageTemplate: string;
  actionUrlTemplate?: string | null;
  samplePayload?: Record<string, unknown>;
}): Promise<{ success: boolean; data?: PreviewTemplateResponse; message?: string }> {
  return safeAdminFetch<PreviewTemplateResponse>(`${getApiBaseUrl()}/api/NotificationAdmin/PreviewTemplate`, {
    method: "POST",
    body: JSON.stringify(params),
  });
}

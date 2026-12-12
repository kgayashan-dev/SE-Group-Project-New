// utils/authSync.ts
// Cross-tab authentication and identity synchronization using BroadcastChannel and storage events.

export type AuthEventType =
  | "LOGIN_CHANGED"
  | "LOGOUT"
  | "SESSION_REVOKED"
  | "ACCESS_CHANGED"
  | "REAUTHENTICATED"
  | "CONNECTION_LOST"
  | "CONNECTION_RESTORED";

export interface AuthSyncEvent {
  type: AuthEventType;
  userName?: string;
  loginId?: string;
  sessionGeneration?: string;
  timestamp: number;
  origin?: string;
}

const CHANNEL_NAME = "group-project-auth";
const STORAGE_EVENT_KEY = "group-project-auth-event";

let _channel: BroadcastChannel | null = null;

function getChannel(): BroadcastChannel | null {
  if (typeof window === "undefined") return null;
  if (!_channel && typeof window.BroadcastChannel !== "undefined") {
    try {
      _channel = new BroadcastChannel(CHANNEL_NAME);
    } catch {
      _channel = null;
    }
  }
  return _channel;
}

/**
 * Broadcasts a safe authentication event to all other tabs on the same origin.
 * Payloads must NEVER include raw tokens, passwords, binding secrets, or CSRF tokens.
 */
export function broadcastAuthEvent(event: Omit<AuthSyncEvent, "origin">) {
  if (typeof window === "undefined") return;

  const payload: AuthSyncEvent = {
    ...event,
    origin: window.location.origin,
    timestamp: event.timestamp || Date.now(),
  };

  const channel = getChannel();
  if (channel) {
    try {
      channel.postMessage(payload);
    } catch {
      // Fallback to storage
    }
  }

  // Fallback to storage event for browsers without BroadcastChannel or for cross-context compatibility
  try {
    localStorage.setItem(
      STORAGE_EVENT_KEY,
      JSON.stringify({ ...payload, _t: Date.now() + Math.random() })
    );
  } catch {
    // Storage quota or private browsing suppression
  }
}

/**
 * Subscribes to authentication events emitted by other tabs.
 * Validates origin and safe payload structure.
 * Returns an unsubscribe cleanup function.
 */
export function subscribeToAuthEvents(
  listener: (event: AuthSyncEvent) => void
): () => void {
  if (typeof window === "undefined") {
    return () => {};
  }

  const currentOrigin = window.location.origin;

  const handleMessage = (event: MessageEvent) => {
    // If event.origin is set, verify it matches
    if (event.origin && event.origin !== currentOrigin) {
      return;
    }

    const data: AuthSyncEvent = event.data;
    if (!data || !data.type) return;

    if (data.origin && data.origin !== currentOrigin) {
      return;
    }

    listener(data);
  };

  const channel = getChannel();
  if (channel) {
    channel.addEventListener("message", handleMessage);
  }

  const handleStorage = (e: StorageEvent) => {
    if (e.key !== STORAGE_EVENT_KEY || !e.newValue) return;
    try {
      const data: AuthSyncEvent = JSON.parse(e.newValue);
      if (!data || !data.type) return;
      if (data.origin && data.origin !== currentOrigin) return;
      listener(data);
    } catch {
      // Ignore malformed storage values
    }
  };

  window.addEventListener("storage", handleStorage);

  return () => {
    if (channel) {
      channel.removeEventListener("message", handleMessage);
    }
    window.removeEventListener("storage", handleStorage);
  };
}

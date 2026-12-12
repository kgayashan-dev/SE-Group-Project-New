// utils/connectionManager.ts
// Centralized connection health and recovery manager with bounded exponential backoff,
// safe verification transition state, and cross-tab synchronization.

import { getApiBaseUrl } from "@/app/login/action";
import { broadcastAuthEvent, subscribeToAuthEvents, AuthSyncEvent } from "./authSync";
import { fetchWhoAmIWithStatus, clearStoredUser } from "./auth";
import { setFlashToast } from "./toast";
import { abortActiveRequests, triggerSessionExpiredRedirect } from "./apiClient";

export type ConnectionStatus = "ONLINE" | "RECONNECTING" | "VERIFYING";

type StatusListener = (status: ConnectionStatus) => void;

class ConnectionManager {
  private status: ConnectionStatus = "ONLINE";
  private listeners = new Set<StatusListener>();
  private probeTimer: ReturnType<typeof setTimeout> | null = null;
  private loginRedirectTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly outageRedirectDelay = 10000;
  private backoffDelay = 1000; // Start at 1s
  private readonly maxBackoffDelay = 10000; // Cap at 10s
  private isProbing = false;
  private consecutiveFailures = 0;
  private lastLossBroadcast = 0;

  constructor() {
    if (typeof window !== "undefined") {
      // Listen to cross-tab connection events
      subscribeToAuthEvents((event: AuthSyncEvent) => {
        if (event.type === "CONNECTION_LOST" && this.status === "ONLINE") {
          this.handleConnectionLost(false); // don't re-broadcast
        } else if (event.type === "CONNECTION_RESTORED" && this.status !== "ONLINE") {
          // Another tab's recovery does not prove this tab's session is valid.
          void this.probeImmediately();
        }
      });

      // Browser online / offline events
      window.addEventListener("online", () => {
        if (this.status === "RECONNECTING") {
          void this.probeImmediately();
        }
      });
      window.addEventListener("offline", () => {
        this.notifyConnectionLost("Browser detected network offline");
      });
    }
  }

  public getStatus(): ConnectionStatus {
    return this.status;
  }

  public isReconnecting(): boolean {
    return this.status === "RECONNECTING" || this.status === "VERIFYING";
  }

  public isVerifying(): boolean {
    return this.status === "VERIFYING";
  }

  public subscribe(listener: StatusListener): () => void {
    this.listeners.add(listener);
    listener(this.status);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /**
   * Called when an API request fails with a network exception, timeout, or 502/503/504.
   */
  public notifyConnectionLost(reason?: string): void {
    if (this.status === "RECONNECTING" || this.status === "VERIFYING") return;

    if (process.env.NODE_ENV !== "production") {
      console.warn(`[ConnectionManager] Connection lost (${reason || "API unreachable"}). Reconnecting...`);
    }

    this.handleConnectionLost(true);
  }

  private handleConnectionLost(broadcast: boolean): void {
    this.status = "RECONNECTING";
    this.backoffDelay = 1000;
    this.consecutiveFailures = 1;

    // Throttle cross-tab broadcast by 2000ms
    const now = Date.now();
    if (broadcast && now - this.lastLossBroadcast > 2000) {
      this.lastLossBroadcast = now;
      broadcastAuthEvent({
        type: "CONNECTION_LOST",
        timestamp: now,
      });
    }

    this.notifyListeners();
    if (typeof window !== "undefined" && window.location.pathname.startsWith("/main")) {
      this.loginRedirectTimer = setTimeout(() => {
        if (this.status === "ONLINE" || !window.location.pathname.startsWith("/main")) return;
        setFlashToast({
          type: "warning",
          title: "Connection lost",
          message: "The server is unavailable. Sign in again when the connection is restored.",
        });
        abortActiveRequests();
        clearStoredUser();
        window.location.replace("/login");
      }, this.outageRedirectDelay);
    }
    this.scheduleNextProbe();
  }

  /**
   * Safely marks connection restored after session and active identity are verified.
   */
  public notifyConnectionRestored(): void {
    if (this.status === "ONLINE") return;
    this.handleConnectionRestored(true);
  }

  private handleConnectionRestored(broadcast: boolean): void {
    this.status = "ONLINE";
    this.consecutiveFailures = 0;
    this.backoffDelay = 1000;
    if (this.loginRedirectTimer) {
      clearTimeout(this.loginRedirectTimer);
      this.loginRedirectTimer = null;
    }

    if (this.probeTimer) {
      clearTimeout(this.probeTimer);
      this.probeTimer = null;
    }
    this.isProbing = false;

    if (process.env.NODE_ENV !== "production") {
      console.info("[ConnectionManager] Connection restored & verified. Notifying listeners and dispatching api:recovered.");
    }

    const now = Date.now();
    if (broadcast) {
      broadcastAuthEvent({
        type: "CONNECTION_RESTORED",
        timestamp: now,
      });
    }

    this.notifyListeners();

    if (typeof window !== "undefined") {
      window.dispatchEvent(new CustomEvent("api:recovered", { detail: { timestamp: now } }));
    }
  }

  private notifyListeners(): void {
    this.listeners.forEach((listener) => {
      try {
        listener(this.status);
      } catch (err) {
        console.error("[ConnectionManager] Listener error:", err);
      }
    });
  }

  /**
   * Forces an immediate probe test, resetting backoff timer.
   */
  public async probeImmediately(): Promise<boolean> {
    if (this.probeTimer) {
      clearTimeout(this.probeTimer);
      this.probeTimer = null;
    }
    return this.executeProbe();
  }

  private scheduleNextProbe(): void {
    if (this.status === "ONLINE") return;
    if (this.probeTimer) {
      clearTimeout(this.probeTimer);
    }

    // Exponential backoff with small jitter: delay + random(0-500ms)
    const jitter = Math.floor(Math.random() * 500);
    const delay = Math.min(this.backoffDelay + jitter, this.maxBackoffDelay);

    this.probeTimer = setTimeout(() => {
      void this.executeProbe();
    }, delay);

    // Increase next delay: 1s -> 2s -> 4s -> 8s -> 10s max
    this.backoffDelay = Math.min(this.backoffDelay * 2, this.maxBackoffDelay);
  }

  private async executeProbe(): Promise<boolean> {
    if (this.isProbing || typeof window === "undefined") return false;
    this.isProbing = true;

    try {
      const controller = new AbortController();
      const timeoutId = setTimeout(() => controller.abort(), 4000);

      // Probe lightweight health endpoint
      const baseUrl = getApiBaseUrl();
      const response = await fetch(`${baseUrl}/api/Health`, {
        method: "GET",
        cache: "no-store",
        signal: controller.signal,
      });

      clearTimeout(timeoutId);

      if (response.ok) {
        // Server responded. Enter safe VERIFYING state BEFORE restoring the page or enabling actions.
        this.status = "VERIFYING";
        this.notifyListeners();

        // Validate server session before restoring the page
        const isAuthValid = await this.verifySessionBeforeRestoration();
        if (isAuthValid) {
          this.handleConnectionRestored(true);
          return true;
        } else {
          // Session expired or redirected; do not restore to ONLINE
          return false;
        }
      }
    } catch {
      // Server still unreachable
      this.status = "RECONNECTING";
      this.notifyListeners();
    } finally {
      this.isProbing = false;
    }

    this.consecutiveFailures++;
    this.scheduleNextProbe();
    return false;
  }

  /**
   * Verifies the server session before restoring the page.
   * If the session is invalid or expired (e.g. server restart 401),
   * purges cached credentials and redirects to /login without ever exposing
   * stale user data as "ONLINE".
   */
  private async verifySessionBeforeRestoration(): Promise<boolean> {
    if (typeof window === "undefined") return true;

    // If currently on login page, simple recovery to ONLINE is safe
    if (window.location.pathname.includes("/login")) {
      return true;
    }

    const cachedUserName = localStorage.getItem("UserName");
    // If unauthenticated visitor on a public route, simple restoration is safe
    if (!cachedUserName) {
      return true;
    }

    try {
      const result = await fetchWhoAmIWithStatus();
      const profile = result.profile;
      if (profile) {
        // Authenticated session is valid. Check for cross-tab account switch
        if (cachedUserName.toLowerCase() !== profile.userName.toLowerCase()) {
          if (process.env.NODE_ENV !== "production") {
            console.warn(
              `[Security] Account switch detected during reconnection: '${cachedUserName}' -> '${profile.userName}'`
            );
          }
          abortActiveRequests();
          clearStoredUser();
          localStorage.removeItem("userPermissions");
          setFlashToast({
            type: "warning",
            title: "Account Changed",
            message: `Account changed. You are now acting as ${profile.displayName || profile.userName}`,
            duration: 6000,
          });
          window.location.replace("/main/dashboard");
          return false;
        }
        return true;
      } else if (result.status === "UNAUTHENTICATED") {
        // Server returned 401 Unauthorized: session was wiped or expired!
        if (process.env.NODE_ENV !== "production") {
          console.warn("[Security] Session expired during outage. Redirecting to login without restoring page.");
        }
        triggerSessionExpiredRedirect("connectionManager recovery confirmed 401");
        return false;
      } else {
        // Transient error or network glitch; stay in RECONNECTING and retry
        this.status = "RECONNECTING";
        this.notifyListeners();
        return false;
      }
    } catch {
      // Verification call failed with network error; stay in RECONNECTING
      this.status = "RECONNECTING";
      this.notifyListeners();
      return false;
    }
  }
}

export const connectionManager = new ConnectionManager();

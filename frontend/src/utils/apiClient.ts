// Provides a canonical authenticated fetch wrapper and API client for the frontend application.
// Handles baseURL resolution, credentials, CSRF token attachment, single-retry upon CSRF expiry,
// and 401/reauthentication event dispatching.

import { getApiBaseUrl } from "@/app/login/action";
import { fetchCsrfToken, clearStoredUser } from "./auth";
import { dispatchGlobalToast, setFlashToast } from "./toast";
import { connectionManager } from "./connectionManager";

export interface ApiFetchOptions extends RequestInit {
  skipAuthRedirect?: boolean;
  skipCsrfRetry?: boolean;
  skipPermissionToast?: boolean;
  skipNetworkToast?: boolean;
  skipOfflineCheck?: boolean;
}

// Preserve reference to the pristine browser fetch
const _nativeFetch = typeof window !== "undefined" ? window.fetch.bind(window) : fetch;

// In-flight request cancellation registry
const _activeControllers = new Set<AbortController>();
let _isRedirectingToLogin = false;
let _isPageUnloading = false;

if (typeof window !== "undefined") {
  const handleUnload = () => {
    _isPageUnloading = true;
    abortActiveRequests("PAGE_UNLOADING");
  };
  window.addEventListener("beforeunload", handleUnload);
  window.addEventListener("pagehide", handleUnload);
  window.addEventListener("pageshow", () => {
    _isPageUnloading = false;
  });
}

/**
 * Triggers a single deduplicated session-expired cleanup and redirect to /login.
 * Prevents duplicate flash toasts and racing redirects when multiple requests fail with 401.
 */
export function triggerSessionExpiredRedirect(reason?: string): void {
  if (typeof window === "undefined") return;
  if (_isRedirectingToLogin || window.location.pathname.includes("/login")) {
    return;
  }
  _isRedirectingToLogin = true;

  if (process.env.NODE_ENV !== "production") {
    console.warn(`[Auth][${new Date().toISOString()}] Redirecting to /login (${reason || "Session expired"})`);
  }

  abortActiveRequests();
  clearStoredUser();
  localStorage.removeItem("userPermissions");
  setFlashToast({
    type: "info",
    title: "Session Expired",
    message: "Your session expired. Please sign in again.",
    duration: 5000,
  });
  window.location.replace("/login");
}

/**
 * Instantly aborts all active/pending HTTP requests.
 * Called during account switches and session expiry to prevent User A's pending
 * responses from leaking into or overwriting User B's state.
 */
export function abortActiveRequests(reason: "ACCOUNT_SWITCHED" | "PAGE_UNLOADING" = "ACCOUNT_SWITCHED"): void {
  _activeControllers.forEach((ctrl) => {
    try {
      ctrl.abort(reason);
    } catch {
      // Ignore abort errors
    }
  });
  _activeControllers.clear();
}

export async function ensureCsrfToken(force = false): Promise<string | null> {
  return fetchCsrfToken(force);
}

/**
 * Authoritative frontend API client wrapper.
 * Automatically attaches credentials: 'include' and X-CSRF-TOKEN on mutating requests (POST, PUT, PATCH, DELETE).
 * Safely handles FormData, JSON payloads, file downloads, cancellation, and single retry on CSRF expiry.
 */
export async function apiFetch(
  endpointOrUrl: string | RequestInfo | URL,
  options: ApiFetchOptions = {}
): Promise<Response> {
  const baseUrl = getApiBaseUrl();
  let url = typeof endpointOrUrl === "string"
    ? endpointOrUrl
    : endpointOrUrl instanceof URL
    ? endpointOrUrl.toString()
    : (endpointOrUrl as Request).url;

  if (url.startsWith("/")) {
    url = `${baseUrl}${url}`;
  }

  const method = (options.method || "GET").toUpperCase();
  const isMutating = ["POST", "PUT", "PATCH", "DELETE"].includes(method);

  const headers = new Headers(options.headers || {});

  // Add application/json Content-Type if payload is not FormData, Blob, or already typed
  if (options.body && !(options.body instanceof FormData) && !(options.body instanceof Blob)) {
    if (!headers.has("Content-Type")) {
      headers.set("Content-Type", "application/json");
    }
  }

  // Attach CSRF token on mutating requests (never on safe GET/HEAD requests)
  if (isMutating && !headers.has("X-CSRF-TOKEN")) {
    const token = await ensureCsrfToken();
    if (token) {
      headers.set("X-CSRF-TOKEN", token);
    }
  }

  // Prevent duplicate mutating submissions while connection is lost
  if (isMutating && connectionManager.isReconnecting() && !options.skipOfflineCheck) {
    if (typeof window !== "undefined") {
      dispatchGlobalToast({
        type: "warning",
        title: "Connection Lost",
        message: "Actions are temporarily paused while reconnecting to the server.",
      });
    }
    throw new Error("Connection lost. Actions are temporarily paused while reconnecting.");
  }

  const controller = new AbortController();
  _activeControllers.add(controller);

  if (options.signal) {
    if (options.signal.aborted) {
      controller.abort(options.signal.reason);
    } else {
      options.signal.addEventListener("abort", () => {
        controller.abort(options.signal?.reason);
      });
    }
  }

  const requestOptions: RequestInit = {
    ...options,
    method,
    headers,
    credentials: "include",
    signal: controller.signal,
  };

  let response: Response;
  try {
    response = await _nativeFetch(url, requestOptions);
    // If successful response from API while reconnecting, trigger safe verification probe
    if (response.ok) {
      if (connectionManager.isReconnecting() && !connectionManager.isVerifying()) {
        void connectionManager.probeImmediately();
      }
    } else if ([502, 503, 504].includes(response.status)) {
      connectionManager.notifyConnectionLost(`Server error ${response.status}`);
    }
  } catch (err) {
    const isAborted =
      _isPageUnloading ||
      controller.signal.aborted ||
      (err as Error)?.name === "AbortError";
    if (isAborted) {
      throw err;
    }
    // Network failure / timeout / connection refused
    const wasAlreadyReconnecting = connectionManager.isReconnecting();
    connectionManager.notifyConnectionLost(err instanceof Error ? err.message : "Network error");

    // Only dispatch toast if not already in reconnecting mode and not skipped
    if (typeof window !== "undefined" && !options.skipNetworkToast && !wasAlreadyReconnecting) {
      dispatchGlobalToast({
        type: "error",
        title: "Connection Lost",
        message: "The operation could not be completed. Please check your network connection and try again.",
      });
    }
    throw err;
  } finally {
    _activeControllers.delete(controller);
  }

  // Handle single retry if server returns CSRF invalid/expired response
  if (isMutating && response.status === 400 && !options.skipCsrfRetry) {
    const clone = response.clone();
    try {
      const data = await clone.json();
      if (data?.code === "CSRF_TOKEN_INVALID" || (data?.message && typeof data.message === "string" && data.message.toLowerCase().includes("antiforgery"))) {
        const freshToken = await fetchCsrfToken(true);
        if (freshToken) {
          headers.set("X-CSRF-TOKEN", freshToken);
          return await apiFetch(endpointOrUrl, {
            ...options,
            headers,
            skipCsrfRetry: true,
          });
        }
      }
    } catch {
      // Ignore json parse error
    }
  }

  // Handle 401 Unauthorized and 403 Forbidden:
  // 1. Check REAUTHENTICATION_REQUIRED first so sensitive actions open the reauth modal instead of logging out.
  // 2. Exclude auth-lifecycle endpoints (login, isAuthenticated, reauthenticate, WhoAmI, logout) from auto-redirect
  //    so AuthGuard / UserContext / connectionManager can handle them cleanly without racing.
  if (response.status === 401 || response.status === 403) {
    let isReauthRequired = false;
    const clone = response.clone();
    try {
      const data = await clone.json();
      if (data?.code === "REAUTHENTICATION_REQUIRED" || data?.reauthRequired) {
        isReauthRequired = true;
        if (typeof window !== "undefined") {
          window.dispatchEvent(
            new CustomEvent("auth:reauth-required", {
              detail: {
                message: data?.message || "Recent authentication required for this sensitive operation.",
              },
            })
          );
        }
      }
    } catch {
      // Ignore json parse error
    }

    if (response.status === 401 && !isReauthRequired) {
      const lowerUrl = url.toLowerCase();
      const isAuthLifecycleEndpoint =
        lowerUrl.includes("/api/auth/login") ||
        lowerUrl.includes("/api/auth/isauthenticated") ||
        lowerUrl.includes("/api/auth/reauthenticate") ||
        lowerUrl.includes("/api/auth/whoami") ||
        lowerUrl.includes("/api/auth/logout");

      if (process.env.NODE_ENV !== "production") {
        console.warn(`[ApiClient][${new Date().toISOString()}] HTTP 401 on ${method} ${url} (lifecycle=${isAuthLifecycleEndpoint})`);
      }

      if (!options.skipAuthRedirect && !isAuthLifecycleEndpoint && typeof window !== "undefined") {
        triggerSessionExpiredRedirect(`HTTP 401 from ${method} ${url}`);
      }
    } else if (response.status === 403 && !isReauthRequired && !options.skipPermissionToast && typeof window !== "undefined") {
      const lowerUrl = url.toLowerCase();
      const isAuthCheck = lowerUrl.includes("/api/auth/whoami") || lowerUrl.includes("/api/auth/isauthenticated");
      if (!isAuthCheck) {
        dispatchGlobalToast({
          type: "error",
          title: "Access Denied",
          message: "You do not have permission to perform this action.",
        });
      }
    }
  }

  return response;
}

// Global browser interceptor to ensure all existing pages sending raw fetch() are protected
if (typeof window !== "undefined" && !(window as unknown as { __apiFetchInterceptorInstalled?: boolean }).__apiFetchInterceptorInstalled) {
  (window as unknown as { __apiFetchInterceptorInstalled?: boolean }).__apiFetchInterceptorInstalled = true;
  const originalFetch = window.fetch;
  window.fetch = async function (input: RequestInfo | URL, init?: RequestInit): Promise<Response> {
    const url = typeof input === "string"
      ? input
      : input instanceof URL
      ? input.toString()
      : (input as Request).url;

    const isApiRequest = url.includes("/api/") || url.startsWith("/api");
    if (!isApiRequest) {
      return originalFetch(input, init);
    }

    return apiFetch(input, init);
  };
}

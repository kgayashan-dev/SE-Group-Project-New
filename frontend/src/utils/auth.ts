// Provides shared auth helpers and session security tokens used by frontend features.
// utils/auth.ts
// Client-side auth helpers — reads from localStorage and manages CSRF tokens.

import { getApiBaseUrl } from "@/app/login/action";

let _csrfToken: string | null = null;
let _inFlightCsrfPromise: Promise<string | null> | null = null;

/**
 * Sets the active antiforgery CSRF token issued by the server.
 */
export function setCsrfToken(token: string | null) {
  _csrfToken = token;
}

/**
 * Gets the currently stored antiforgery CSRF token.
 */
export function getCsrfToken(): string | null {
  return _csrfToken;
}

/**
 * Fetches a fresh antiforgery CSRF token from the backend.
 * Uses a shared in-flight promise to prevent concurrent duplicate token requests.
 */
export async function fetchCsrfToken(force = false): Promise<string | null> {
  if (typeof window === "undefined") return null;
  if (_csrfToken && !force) return _csrfToken;

  if (_inFlightCsrfPromise) {
    return _inFlightCsrfPromise;
  }

  _inFlightCsrfPromise = (async () => {
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Auth/csrf-token`, {
        method: "GET",
        credentials: "include",
        cache: "no-store",
      });
      if (res.ok) {
        const data = await res.json();
        if (data?.csrfToken) {
          _csrfToken = data.csrfToken;
          return data.csrfToken;
        }
      }
    } catch {
      // Suppress network error during initial boot
    } finally {
      _inFlightCsrfPromise = null;
    }
    return null;
  })();

  return _inFlightCsrfPromise;
}

/**
 * Returns header containing the antiforgery CSRF token for mutating requests (POST, PUT, PATCH, DELETE).
 */
export function getCsrfHeader(): Record<string, string> {
  const headers: Record<string, string> = {};
  if (_csrfToken) {
    headers["X-CSRF-TOKEN"] = _csrfToken;
  }
  return headers;
}

export interface UserProfile {
  userName: string;
  displayName: string;
  fullName: string;
  employeeNumber?: string | null;
  roleDisplayName: string;
  roleName: string;
  roles?: string[];
  approvedAccessIds?: number[];
  sessionGeneration?: string;
  authenticationTimestamp?: number;
  department?: string | null;
  designation?: string | null;
  profileInitials: string;
  isPwdChanged?: number;
  loginID?: string;
}

export type WhoAmIStatus = "OK" | "UNAUTHENTICATED" | "OFFLINE" | "ERROR";

export interface WhoAmIResult {
  profile: UserProfile | null;
  status: WhoAmIStatus;
  httpStatus?: number;
}

/**
 * Fetches the canonical authenticated user profile from /api/Auth/WhoAmI
 * while distinguishing a confirmed 401 from network/offline errors or transient 5xx responses.
 */
export async function fetchWhoAmIWithStatus(): Promise<WhoAmIResult> {
  if (typeof window === "undefined") {
    return { profile: null, status: "ERROR" };
  }

  try {
    const res = await fetch(`${getApiBaseUrl()}/api/Auth/WhoAmI`, {
      method: "GET",
      credentials: "include",
      cache: "no-store",
    });

    if (res.ok) {
      const data = await res.json();
      if (data?.userName) {
        return {
          status: "OK",
          httpStatus: res.status,
          profile: {
            userName: data.userName,
            displayName: data.displayName || data.userName,
            fullName: data.displayName || data.userName,
            employeeNumber: data.employeeNumber ?? null,
            roleDisplayName: data.roleDisplayName || "User",
            roleName: data.roleDisplayName || "User",
            roles: Array.isArray(data.roles) ? data.roles : [data.roleDisplayName || "User"],
            approvedAccessIds: Array.isArray(data.approvedAccessIds) ? data.approvedAccessIds : [],
            sessionGeneration: data.sessionGeneration ?? undefined,
            authenticationTimestamp: typeof data.authenticationTimestamp === "number" ? data.authenticationTimestamp : undefined,
            department: data.department ?? null,
            designation: data.designation ?? null,
            profileInitials: data.profileInitials || getInitials(data.displayName || data.userName),
            isPwdChanged: data.isPwdChanged,
          },
        };
      }
      return { profile: null, status: "ERROR", httpStatus: res.status };
    }

    if (process.env.NODE_ENV !== "production") {
      console.warn(`[Auth][${new Date().toISOString()}] GET /api/Auth/WhoAmI -> HTTP ${res.status}`);
    }

    if (res.status === 401) {
      return { profile: null, status: "UNAUTHENTICATED", httpStatus: 401 };
    }
    if ([502, 503, 504].includes(res.status)) {
      return { profile: null, status: "OFFLINE", httpStatus: res.status };
    }
    return { profile: null, status: "ERROR", httpStatus: res.status };
  } catch (err) {
    const isAbort =
      (err as Error)?.name === "AbortError" ||
      err === "ACCOUNT_SWITCHED" ||
      err === "PAGE_UNLOADING";
    if (process.env.NODE_ENV !== "production" && !isAbort) {
      console.warn(`[Auth][${new Date().toISOString()}] Failed to fetch WhoAmI profile (${isAbort ? "aborted" : "offline"}):`, err);
    }
    return { profile: null, status: isAbort ? "ERROR" : "OFFLINE" };
  }
}

/**
 * Fetches the canonical authenticated user profile from /api/Auth/WhoAmI.
 * Strictly derives profile from authenticated claims, never exposing Login GUIDs.
 */
export async function fetchWhoAmI(): Promise<UserProfile | null> {
  const result = await fetchWhoAmIWithStatus();
  return result.profile;
}

export function getStoredUser(): UserProfile | null {
  if (typeof window === "undefined") return null;
  const userName = localStorage.getItem("UserName");
  const displayName = localStorage.getItem("DisplayName") || localStorage.getItem("FullName");
  const roleName = localStorage.getItem("RoleName") || "User";
  if (!userName && !displayName) return null;
  return {
    userName: userName || "",
    displayName: displayName || userName || "",
    fullName: displayName || userName || "",
    roleDisplayName: roleName,
    roleName: roleName,
    profileInitials: getInitials(displayName || userName || "U"),
  };
}

// Safely completes the clear stored user operation and wipes cached security tokens.
export function clearStoredUser() {
  _csrfToken = null;
  if (typeof window === "undefined") return;
  const flashToast = sessionStorage.getItem("gp_flash_toast");
  localStorage.removeItem("FullName");
  localStorage.removeItem("DisplayName");
  localStorage.removeItem("UserName");
  localStorage.removeItem("loginID");
  localStorage.removeItem("RoleName");
  localStorage.removeItem("EmployeeNumber");
  localStorage.removeItem("Department");
  localStorage.removeItem("Designation");
  localStorage.removeItem("ProfileInitials");
  localStorage.removeItem("token");
  localStorage.removeItem("authToken");
  localStorage.removeItem("LoginMessage");
  localStorage.removeItem("expPass");
  localStorage.removeItem("userPermissions");
  sessionStorage.clear();
  if (flashToast) {
    try {
      sessionStorage.setItem("gp_flash_toast", flashToast);
    } catch {
      // ignore
    }
  }
}

// Returns the result produced by get initials.
export function getInitials(fullName: string): string {
  return fullName
    .split(" ")
    .filter(Boolean)
    .map((n) => n[0].toUpperCase())
    .slice(0, 2)
    .join("");
}

// Role detection based on username — extend as more roles are added
export type UserRole = "admin" | "user";

// Returns the result produced by get user role.
export function getUserRole(userName: string): UserRole {
  if (userName?.toLowerCase() === "admin") return "admin";
  return "user";
}

/**
 * Constructs canonical request headers for backend API requests.
 * Uses credentials: 'include' for authoritative cookie authentication,
 * and attaches CSRF tokens for write operations.
 */
export function getAuthHeaders(): Record<string, string> {
  const headers: Record<string, string> = {};
  if (_csrfToken) {
    headers["X-CSRF-TOKEN"] = _csrfToken;
  }
  return headers;
}

/**
 * Formats a user actor string (e.g. CreatedBy, UpdatedBy) for clean user presentation.
 * Explicitly prevents raw GUIDs (e.g. '05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3') from ever being
 * displayed to users, resolving them to the logged-in username or 'System'.
 */
export function formatUserActor(actor?: string | null): string {
  if (!actor || !actor.trim()) return "System";
  const trimmed = actor.trim();

  // If the actor is a GUID (e.g. 05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3)
  const isGuid = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/.test(trimmed);
  if (isGuid) {
    const user = getStoredUser();
    if (user?.loginID && user.loginID.toLowerCase() === trimmed.toLowerCase() && user.userName) {
      return user.userName;
    }
    return user?.userName || "System";
  }

  return trimmed;
}

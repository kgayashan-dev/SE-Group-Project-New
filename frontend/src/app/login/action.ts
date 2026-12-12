// Defines the action frontend behavior used by this application.
import { clearStoredUser, setCsrfToken, getCsrfHeader } from '@/utils/auth';
import { broadcastAuthEvent } from '@/utils/authSync';

// Returns the result produced by get api base url.
export const getApiBaseUrl = (): string => {
  let envUrl = process.env.NEXT_PUBLIC_API_URL?.trim();
  if (envUrl && envUrl.includes('0.0.0.0')) {
    envUrl = envUrl.replace('0.0.0.0', 'localhost');
  }

  if (typeof window !== 'undefined') {
    const host = window.location.hostname;
    if (host && host !== 'localhost' && host !== '0.0.0.0') {
      // Keep 127.0.0.1 and LAN hosts same-site with the API so SameSite=Lax cookies are sent
      return `http://${host}:5038`;
    }
  }
  return envUrl || 'http://localhost:5038';
};

export type LoginResult = {
  success: boolean;
  error?: string;
  data?: {
    message?: string;
    requirePasswordChange?: boolean;
    user?: LoginUser[];
  };
};

export type LoginUser = {
  loginID?: string;
  UserName?: string;
  FullName?: string;
  DisplayName?: string;
  Email?: string;
  IsLockedOut?: boolean;
  IsLockedPermanently?: boolean;
  isPwdChanged?: number;
  PasswordChangeReminder?: number;
  RemainingDaysForExpire?: number;
  IsPasswordExpired?: number;
  FailedLoginAttemptCount?: number;
  LoginMessage?: string;
  LastFailedLoginDate?: string | null;
  PermanentlyLockedDate?: string | null;
};

// Performs login for this feature.
export async function login(username: string, password: string): Promise<LoginResult> {
  const apiUrl = getApiBaseUrl();
  try {
    const response = await fetch(`${apiUrl}/api/Auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ username, password }),
      credentials: 'include',
    });

    if (!response.ok) {
      if ([502, 503, 504].includes(response.status)) {
        return {
          success: false,
          error: 'Cannot connect to the server. The backend API is currently unavailable. Please check if the server is running and try again.',
        };
      }
      let errorMessage = 'Login failed';
      try {
        const errorData = await response.json();
        errorMessage = errorData.message || errorMessage;
      } catch {
        errorMessage = response.statusText || errorMessage;
      }
      return { success: false, error: errorMessage };
    }

    const data = await response.json();
    if (data?.csrfToken) {
      setCsrfToken(data.csrfToken);
    }
    const userObj = data.user?.[0];
    const resolvedUsername = userObj?.UserName || username;
    broadcastAuthEvent({
      type: 'LOGIN_CHANGED',
      userName: resolvedUsername,
      sessionGeneration: data.sessionGeneration,
      timestamp: Date.now(),
    });
    return { success: true, data };
  } catch (error) {
    console.error('Login request failed for endpoint:', `${apiUrl}/api/Auth/login`, error);
    return {
      success: false,
      error: 'Cannot connect to the server. The backend API is currently unavailable. Please check if the server is running and try again.',
    };
  }
}

/**
 * Logs out user: calls backend /auth/logout if reachable, but ALWAYS clears
 * local/session storage and redirects to /login even if the server is offline or fails.
 */
export async function logout(): Promise<boolean> {
  const apiUrl = getApiBaseUrl();
  try {
    await fetch(`${apiUrl}/api/Auth/logout`, {
      method: 'POST',
      headers: {
        ...getCsrfHeader(),
      },
      credentials: 'include',
    });
  } catch {
    // Intentionally ignore fetch failure when server is restarting or offline
  } finally {
    clearStoredUser();
    broadcastAuthEvent({
      type: 'LOGOUT',
      timestamp: Date.now(),
    });
    if (typeof window !== 'undefined') {
      window.location.replace('/login');
    }
  }
  return true;
}

export type AuthSessionStatus = "AUTHENTICATED" | "UNAUTHENTICATED" | "OFFLINE";

/**
 * Verifies if the backend in-memory session is active with distinction between
 * active session, expired/invalid session, and offline/unreachable API server.
 */
export async function checkAuthStatus(): Promise<AuthSessionStatus> {
  const apiUrl = getApiBaseUrl();
  try {
    const controller = new AbortController();
    const timeoutId = setTimeout(() => controller.abort(), 6000);
    const response = await fetch(`${apiUrl}/api/Auth/isAuthenticated`, {
      method: 'GET',
      credentials: 'include',
      cache: 'no-store',
      signal: controller.signal,
    });
    clearTimeout(timeoutId);

    if (response.ok) {
      return "AUTHENTICATED";
    }
    if (process.env.NODE_ENV !== 'production') {
      console.warn(`[Auth][${new Date().toISOString()}] GET /api/Auth/isAuthenticated -> HTTP ${response.status}`);
    }
    if (response.status === 401) {
      return "UNAUTHENTICATED";
    }
    if ([502, 503, 504].includes(response.status)) {
      return "OFFLINE";
    }
    return "OFFLINE";
  } catch {
    // Network failure / timeout / connection refused
    if (process.env.NODE_ENV !== 'production') {
      console.warn(`[Auth][${new Date().toISOString()}] GET /api/Auth/isAuthenticated -> OFFLINE (network/timeout)`);
    }
    return "OFFLINE";
  }
}

/**
 * Verifies if the backend in-memory session is active.
 * Returns false if server was restarted, session expired, or server unreachable.
 */
export async function checkAuthentication(): Promise<boolean> {
  const status = await checkAuthStatus();
  return status === "AUTHENTICATED";
}

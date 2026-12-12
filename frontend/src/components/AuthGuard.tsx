"use client";
// Provides the reusable auth guard interface used across the frontend.

import { useEffect, useState, useCallback } from "react";
import { checkAuthStatus } from "@/app/login/action";
import { fetchCsrfToken, fetchWhoAmIWithStatus } from "@/utils/auth";
import { notificationHub } from "@/utils/notifications";
import { checkPathAccess } from "@/utils/access";
import { fetchMenuData } from "@/utils/loadnavdata";
import { connectionManager } from "@/utils/connectionManager";
import { triggerSessionExpiredRedirect } from "@/utils/apiClient";

// Renders the auth guard interface and coordinates its data and user interactions.
export default function AuthGuard({ children }: { children: React.ReactNode }) {
  const [isAuthenticated, setIsAuthenticated] = useState<boolean | null>(null);

  const verifyAndSynchronizeSession = useCallback(async () => {
    try {
      // 1. Validate server authentication cookie
      const authStatus = await checkAuthStatus();

      if (authStatus === "OFFLINE") {
        // API server is unavailable or restarting.
        // DO NOT treat as logout! Keep user on page if cached identity exists.
        connectionManager.notifyConnectionLost("AuthGuard could not reach API server");
        const cachedUser = typeof window !== "undefined" ? localStorage.getItem("UserName") : null;
        if (cachedUser) {
          setIsAuthenticated(true);
          return;
        } else {
          setIsAuthenticated(false);
          window.location.replace("/login");
          return;
        }
      }

      if (authStatus === "UNAUTHENTICATED") {
        await notificationHub.disconnect();
        setIsAuthenticated(false);
        triggerSessionExpiredRedirect("AuthGuard isAuthenticated returned 401");
        return;
      }

      // 2. Retrieve a fresh CSRF token
      await fetchCsrfToken(true);

      // 3. Call WhoAmI to resolve authoritative authenticated profile
      const whoAmIResult = await fetchWhoAmIWithStatus();
      const profile = whoAmIResult.profile;

      if (!profile) {
        if (whoAmIResult.status === "OFFLINE") {
          connectionManager.notifyConnectionLost("WhoAmI unreachable");
          setIsAuthenticated(true);
          return;
        }

        // Verify if failure was due to offline or transient error vs confirmed 401
        const recheckStatus = await checkAuthStatus();
        if (recheckStatus === "OFFLINE") {
          connectionManager.notifyConnectionLost("WhoAmI unreachable");
          setIsAuthenticated(true);
          return;
        }

        if (recheckStatus === "AUTHENTICATED" && whoAmIResult.status !== "UNAUTHENTICATED") {
          // Transient error or abort during navigation — do NOT falsely sign user out
          if (process.env.NODE_ENV !== "production") {
            console.warn("[AuthGuard] WhoAmI failed transiently while isAuthenticated=AUTHENTICATED; preserving session.");
          }
          setIsAuthenticated(true);
          return;
        }

        await notificationHub.disconnect();
        setIsAuthenticated(false);
        triggerSessionExpiredRedirect("AuthGuard WhoAmI confirmed unauthenticated");
        return;
      }

      // 4. Check for stale cached identity and replace it
      const cachedUser = typeof window !== "undefined" ? localStorage.getItem("UserName") : null;
      if (cachedUser && cachedUser.toLowerCase() !== profile.userName.toLowerCase()) {
        if (process.env.NODE_ENV !== "production") {
          console.warn(
            `[Security] Detected stale identity mismatch on refresh. Replacing cached user '${cachedUser}' with authenticated user '${profile.userName}'.`
          );
        }
        await notificationHub.disconnect();
        if (typeof window !== "undefined") {
          localStorage.removeItem("userPermissions");
          window.dispatchEvent(
            new CustomEvent("auth:identity-changed", { detail: { userName: profile.userName } })
          );
        }
      }

      // 5. Populate frontend display state strictly from WhoAmI
      if (typeof window !== "undefined") {
        localStorage.setItem("UserName", profile.userName);
        localStorage.setItem("FullName", profile.displayName);
        localStorage.setItem("DisplayName", profile.displayName);
        localStorage.setItem("RoleName", profile.roleDisplayName);
        if (profile.employeeNumber) localStorage.setItem("EmployeeNumber", profile.employeeNumber);
        if (profile.department) localStorage.setItem("Department", profile.department);
        if (profile.designation) localStorage.setItem("Designation", profile.designation);

        // Verify route authorization for newly resolved identity
        const currentPath = window.location.pathname;
        if (
          profile.roleDisplayName !== "System Administrators" &&
          profile.roleName !== "System Administrators" &&
          currentPath !== "/main/dashboard" &&
          currentPath !== "/main" &&
          currentPath.startsWith("/main")
        ) {
          const menuRes = await fetchMenuData("0");
          const allowed = menuRes.success && Array.isArray(menuRes.data) ? menuRes.data : [];
          localStorage.setItem("userPermissions", JSON.stringify(allowed));
          const isAccessible = checkPathAccess(currentPath, allowed, profile.roleDisplayName);
          if (!isAccessible) {
            window.location.replace("/main/dashboard");
            return;
          }
        }
      }

      // 6. Connect SignalR only after authoritative identity is verified
      await notificationHub.connect(profile.userName);

      // 7. Render protected pages and confirm verified connection restored
      setIsAuthenticated(true);
      if (connectionManager.isReconnecting()) {
        connectionManager.notifyConnectionRestored();
      }
    } catch (err) {
      if (process.env.NODE_ENV !== "production") {
        console.error("[AuthGuard] Authentication verification error:", err);
      }
      connectionManager.notifyConnectionLost("AuthGuard execution error");
      const cachedUser = typeof window !== "undefined" ? localStorage.getItem("UserName") : null;
      if (cachedUser) {
        setIsAuthenticated(true);
      } else {
        setIsAuthenticated(false);
        window.location.replace("/login");
      }
    }
  }, []);

  useEffect(() => {
    const initialCheck = window.setTimeout(() => {
      void verifyAndSynchronizeSession();
    }, 0);

    // Re-verify and refresh when the API recovers from an outage
    const handleRecovered = () => {
      void verifyAndSynchronizeSession();
    };

    if (typeof window !== "undefined") {
      window.addEventListener("api:recovered", handleRecovered);
    }

    return () => {
      window.clearTimeout(initialCheck);
      if (typeof window !== "undefined") {
        window.removeEventListener("api:recovered", handleRecovered);
      }
    };
  }, [verifyAndSynchronizeSession]);

  if (isAuthenticated === null || !isAuthenticated) {
    return (
      <div className="min-h-screen flex items-center justify-center bg-gray-50">
        <div className="flex flex-col items-center gap-3">
          <div className="animate-spin rounded-full h-10 w-10 border-b-2 border-blue-600" />
          <p className="text-sm text-gray-500 font-medium">Loading session...</p>
        </div>
      </div>
    );
  }

  return <>{children}</>;
}

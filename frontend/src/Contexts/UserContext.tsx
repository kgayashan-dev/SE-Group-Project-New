"use client";
// Provides shared authoritative user context state to the frontend component tree.

import React, { createContext, useContext, useEffect, useState, useCallback, useRef } from "react";
import { UserProfile, fetchWhoAmI, fetchWhoAmIWithStatus, clearStoredUser } from "@/utils/auth";
import { subscribeToAuthEvents, AuthSyncEvent } from "@/utils/authSync";
import { notificationHub } from "@/utils/notifications";
import { setFlashToast } from "@/utils/toast";
import { abortActiveRequests, triggerSessionExpiredRedirect } from "@/utils/apiClient";
import { loadAccessData } from "@/utils/loadnavdata";
import { checkPathAccess } from "@/utils/access";
import { checkAuthStatus } from "@/app/login/action";
import { connectionManager } from "@/utils/connectionManager";

interface UserContextType {
  user: UserProfile | null;
  loading: boolean;
  isSwitchingAccount: boolean;
  syncUser: () => Promise<UserProfile | null>;
  clearUser: () => void;
}

const UserContext = createContext<UserContextType>({
  user: null,
  loading: true,
  isSwitchingAccount: false,
  syncUser: async () => null,
  clearUser: () => {},
});

export const useUser = () => useContext(UserContext);

export const UserProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [loading, setLoading] = useState(true);
  const [isSwitchingAccount, setIsSwitchingAccount] = useState(false);
  const userRef = useRef<UserProfile | null>(null);
  const isSwitchingRef = useRef<boolean>(false);
  const isSyncingRef = useRef<boolean>(false);

  useEffect(() => {
    userRef.current = user;
  }, [user]);

  const lastFocusRevalidateRef = useRef<number>(0);

  const clearUser = useCallback(() => {
    setUser(null);
    userRef.current = null;
    clearStoredUser();
    void notificationHub.disconnect();
  }, []);

  const syncUser = useCallback(async (): Promise<UserProfile | null> => {
    if (isSwitchingRef.current || isSyncingRef.current) {
      return userRef.current;
    }
    isSyncingRef.current = true;

    try {
      const whoAmIResult = await fetchWhoAmIWithStatus();
      const serverProfile = whoAmIResult.profile;
      const prevUser = userRef.current;

      if (serverProfile) {
        // Check for verified cross-tab account switch
        const isAccountSwitch =
          prevUser &&
          prevUser.userName.toLowerCase() !== serverProfile.userName.toLowerCase();

        if (isAccountSwitch) {
          isSwitchingRef.current = true;
          setIsSwitchingAccount(true);

          if (process.env.NODE_ENV !== "production") {
            console.warn(
              `[Security] Detected cross-tab account switch: Previous='${prevUser.userName}', Current='${serverProfile.userName}'. Refreshing tab...`
            );
          }

          // 1. Immediately abort all in-flight requests under User A
          abortActiveRequests();

          // 2. Disconnect SignalR notification hub for User A
          await notificationHub.disconnect();

          // 3. Clear User A's cached state and permissions
          clearStoredUser();
          if (typeof window !== "undefined") {
            localStorage.removeItem("userPermissions");
          }

          // 4. Arm single-use account-change flash toast across refresh/redirect
          const targetName = serverProfile.displayName || serverProfile.userName;
          setFlashToast({
            type: "warning",
            title: "Account Changed",
            message: `Account changed. You are now acting as ${targetName}`,
            duration: 6000,
          });

          // 5. Determine whether User B can access the current page or needs redirect
          if (typeof window !== "undefined") {
            try {
              const menuResult = await loadAccessData();
              const allowedItems =
                menuResult.success && Array.isArray(menuResult.data) ? menuResult.data : [];
              localStorage.setItem("userPermissions", JSON.stringify(allowedItems));

              const currentPath = window.location.pathname;
              const isAccessible = checkPathAccess(
                currentPath,
                allowedItems,
                serverProfile.roleName || serverProfile.roleDisplayName
              );

              if (isAccessible) {
                window.location.reload();
              } else {
                window.location.replace("/main/dashboard");
              }
            } catch {
              window.location.replace("/main/dashboard");
            }
          }

          return serverProfile;
        }

        // Handle intra-user session generation change
        if (
          prevUser &&
          serverProfile.sessionGeneration &&
          prevUser.sessionGeneration !== serverProfile.sessionGeneration
        ) {
          if (process.env.NODE_ENV !== "production") {
            console.info("[Security] Session generation updated for current user.");
          }
          await notificationHub.disconnect();
          void notificationHub.connect(serverProfile.userName);
        }

        // Cache safe display metadata
        if (typeof window !== "undefined") {
          localStorage.setItem("UserName", serverProfile.userName);
          localStorage.setItem("FullName", serverProfile.displayName);
          localStorage.setItem("DisplayName", serverProfile.displayName);
          localStorage.setItem("RoleName", serverProfile.roleDisplayName);
          if (serverProfile.employeeNumber) localStorage.setItem("EmployeeNumber", serverProfile.employeeNumber);
          if (serverProfile.department) localStorage.setItem("Department", serverProfile.department);
          if (serverProfile.designation) localStorage.setItem("Designation", serverProfile.designation);
        }

        setUser(serverProfile);
        userRef.current = serverProfile;

        // Refresh permissions in storage
        if (typeof window !== "undefined") {
          try {
            const menuResult = await loadAccessData();
            const allowedItems =
              menuResult.success && Array.isArray(menuResult.data) ? menuResult.data : [];
            localStorage.setItem("userPermissions", JSON.stringify(allowedItems));
          } catch {
            // Non-blocking permission refresh
          }
        }

        return serverProfile;
      } else {
        if (whoAmIResult.status === "OFFLINE") {
          connectionManager.notifyConnectionLost("syncUser detected API offline");
          return userRef.current;
        }

        // Check if server is offline or still authenticated vs genuinely unauthenticated (401)
        const authStatus = await checkAuthStatus();
        if (authStatus === "OFFLINE") {
          connectionManager.notifyConnectionLost("syncUser detected API offline");
          return userRef.current;
        }

        if (authStatus === "AUTHENTICATED" && whoAmIResult.status !== "UNAUTHENTICATED") {
          // Transient error or abort during navigation — preserve active session
          if (process.env.NODE_ENV !== "production") {
            console.warn("[UserContext] WhoAmI failed transiently while isAuthenticated=AUTHENTICATED; keeping session.");
          }
          return userRef.current;
        }

        // Server confirmed unauthenticated (session expired or logged out)
        if (prevUser) {
          isSwitchingRef.current = true;
          setIsSwitchingAccount(true);
          await notificationHub.disconnect();
          setUser(null);
          userRef.current = null;
          triggerSessionExpiredRedirect("UserContext syncUser confirmed 401");
        } else {
          clearUser();
        }
        return null;
      }
    } catch {
      const authStatus = await checkAuthStatus();
      if (authStatus === "OFFLINE") {
        connectionManager.notifyConnectionLost("syncUser exception");
        return userRef.current;
      }
      if (authStatus === "AUTHENTICATED") {
        return userRef.current;
      }
      clearUser();
      return null;
    } finally {
      isSyncingRef.current = false;
      setLoading(false);
    }
  }, [clearUser]);

  // Initial load
  useEffect(() => {
    let isMounted = true;

    fetchWhoAmI()
      .then(async (serverProfile) => {
        if (!isMounted) return;
        if (serverProfile) {
          if (typeof window !== "undefined") {
            localStorage.setItem("UserName", serverProfile.userName);
            localStorage.setItem("FullName", serverProfile.displayName);
            localStorage.setItem("DisplayName", serverProfile.displayName);
            localStorage.setItem("RoleName", serverProfile.roleDisplayName);
            if (serverProfile.employeeNumber) localStorage.setItem("EmployeeNumber", serverProfile.employeeNumber);
            if (serverProfile.department) localStorage.setItem("Department", serverProfile.department);
            if (serverProfile.designation) localStorage.setItem("Designation", serverProfile.designation);
          }
          setUser(serverProfile);
          userRef.current = serverProfile;
        } else {
          setUser(null);
          userRef.current = null;
        }
      })
      .catch(() => {
        if (isMounted) {
          setUser(null);
          userRef.current = null;
        }
      })
      .finally(() => {
        if (isMounted) {
          setLoading(false);
        }
      });

    return () => {
      isMounted = false;
    };
  }, []);

  // Cross-Tab Synchronization via BroadcastChannel & storage events
  useEffect(() => {
    const unsubscribe = subscribeToAuthEvents(async (event: AuthSyncEvent) => {
      if (
        event.type === "LOGIN_CHANGED" ||
        event.type === "REAUTHENTICATED" ||
        event.type === "ACCESS_CHANGED"
      ) {
        await syncUser();
      } else if (event.type === "LOGOUT" || event.type === "SESSION_REVOKED") {
        if (!isSwitchingRef.current) {
          isSwitchingRef.current = true;
          setIsSwitchingAccount(true);
          abortActiveRequests();
          await notificationHub.disconnect();
          clearUser();
          setFlashToast({
            type: "info",
            title: "Signed Out in Another Tab",
            message: "You have been logged out from another tab.",
            duration: 4000,
          });
          if (typeof window !== "undefined" && !window.location.pathname.includes("/login")) {
            window.location.replace("/login");
          }
        }
      }
    });

    return () => {
      unsubscribe();
    };
  }, [syncUser, clearUser]);

  // Debounced Window Focus & Visibility Change Revalidation
  useEffect(() => {
    const handleRevalidation = () => {
      if (typeof document !== "undefined" && document.visibilityState !== "visible") {
        return;
      }

      const now = Date.now();
      // Debounce window focus revalidations by 2000ms
      if (now - lastFocusRevalidateRef.current < 2000) {
        return;
      }
      lastFocusRevalidateRef.current = now;

      void syncUser();
    };

    if (typeof window !== "undefined") {
      window.addEventListener("focus", handleRevalidation);
      document.addEventListener("visibilitychange", handleRevalidation);
      window.addEventListener("api:recovered", handleRevalidation);
    }

    return () => {
      if (typeof window !== "undefined") {
        window.removeEventListener("focus", handleRevalidation);
        document.removeEventListener("visibilitychange", handleRevalidation);
        window.removeEventListener("api:recovered", handleRevalidation);
      }
    };
  }, [syncUser]);

  return (
    <UserContext.Provider
      value={{ user, loading, isSwitchingAccount, syncUser, clearUser }}
    >
      {children}
    </UserContext.Provider>
  );
};

export const AuthenticatedUserProvider = UserProvider;

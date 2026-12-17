// Contexts/PermissionContext.tsx
// Finnect Digital Architecture: User Permission Context Provider
"use client";
// Provides shared permission context state to the frontend component tree.

import React, { createContext, useContext, useEffect, useState, useCallback } from "react";
import { usePathname } from "next/navigation";
import { loadAccessData, SystemFunctionAccess } from "@/utils/loadnavdata";

interface PermissionContextType {
  permissions: SystemFunctionAccess[];
  hasPermission: (permissionId: number) => boolean;
  loading: boolean;
  refreshPermissions: () => Promise<void>;
}

const PermissionContext = createContext<PermissionContextType>({
  permissions: [],
  hasPermission: () => false,
  loading: true,
  refreshPermissions: async () => {},
});

export const usePermissions = () => useContext(PermissionContext);

export const PermissionProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [permissions, setPermissions] = useState<SystemFunctionAccess[]>(() => {
    if (typeof window !== "undefined") {
      try {
        const cached = localStorage.getItem("userPermissions");
        if (cached) return JSON.parse(cached);
      } catch {
        // ignore JSON parse error in SSR or invalid storage
      }
    }
    return [];
  });
  const [loading, setLoading] = useState(true);
  const pathname = usePathname();

  const loadPermissions = useCallback(async () => {
    try {
      // Always fetch fresh authoritative permissions from server
      const result = await loadAccessData();
      if (result.success && Array.isArray(result.data)) {
        setPermissions(result.data);
        if (typeof window !== "undefined") {
          localStorage.setItem("userPermissions", JSON.stringify(result.data));
          window.dispatchEvent(new CustomEvent("permissionsUpdated", { detail: result.data }));
          // console.log("[PermissionContext] Synced permissions with server:", result.data.map(x => x.FunctionID));
        }
      } else {
        if (typeof window !== "undefined" && result.error !== "Request cancelled") {
          console.warn("[PermissionContext] loadAccessData failed or returned no data:", result.error);
        }
      }
    } catch (err) {
      if (typeof window !== "undefined") {
        console.error("[PermissionContext] Exception during loadPermissions:", err);
      }
    } finally {
      setLoading(false);
    }
  }, []);

  // Reload permissions on mount and whenever route changes
  useEffect(() => {
    let ignore = false;
    // Loads the data needed for fetch perms.
    const fetchPerms = async () => {
      if (!ignore) {
        await loadPermissions();
      }
    };
    void fetchPerms();
    return () => {
      ignore = true;
    };
  }, [pathname, loadPermissions]);

  // Reload permissions whenever the browser tab regains focus (debounced 2000ms)
  useEffect(() => {
    let lastFocus = 0;
    const handleFocus = () => {
      const now = Date.now();
      if (now - lastFocus < 2000) return;
      lastFocus = now;
      void loadPermissions();
    };
    window.addEventListener("focus", handleFocus);
    return () => window.removeEventListener("focus", handleFocus);
  }, [loadPermissions]);

  // Checks whether the permission meets the required conditions.
  const hasPermission = (permissionId: number): boolean => {
    return permissions.some((perm) => {
      const p = perm as unknown as Record<string, unknown>;
      const id = p.FunctionID ?? p.functionID ?? p.AccessID ?? p.accessID;
      return Number(id) === Number(permissionId);
    });
  };

  return (
    <PermissionContext.Provider
      value={{
        permissions,
        hasPermission,
        loading,
        refreshPermissions: loadPermissions,
      }}
    >
      {children}
    </PermissionContext.Provider>
  );
};

"use client";
// Renders the user access page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  UserCheck,
  Search,
  X,
  Plus,
  Trash2,
  RotateCcw,
  User,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import { useAppToast } from "@/Contexts/ToastContext";
import { normalizeApiError } from "@/utils/error";
import { usePermissions } from "@/Contexts/PermissionContext";
import { UserLookupField, UserLookupItem } from "@/components/lookup";

interface UserAccessOverrideItem {
  loginID: string;
  userName: string;
  fullName?: string;
  accessID: number;
  moduleID: number;
  moduleName: string;
  functionName: string;
  navigationURL?: string;
  displayOrder: number;
  hasRoleAccess: number;
  hasUserOverride: number;
  overrideIsActive: number | null;
  isActive: number;
  effectiveAccess: number;
  addedBy?: string;
  addedDate?: string;
}

type FilterMode = "ALL" | "OVERRIDES" | "ROLE_DEFAULT";

// Renders the user specific access page interface and coordinates its data and user interactions.
export default function UserSpecificAccessPage() {
  const { refreshPermissions } = usePermissions();
  const [selectedUser, setSelectedUser] = useState<UserLookupItem | null>(null);
  const [userOverrides, setUserOverrides] = useState<UserAccessOverrideItem[]>([]);
  const [selectedAvailableIds, setSelectedAvailableIds] = useState<Set<number>>(new Set());
  const [selectedActiveIds, setSelectedActiveIds] = useState<Set<number>>(new Set());
  const [loading, setLoading] = useState(false);
  const [processing, setProcessing] = useState(false);
  const [searchTerm, setSearchTerm] = useState("");
  const [moduleFilter, setModuleFilter] = useState<string>("ALL");
  const [filterMode, setFilterMode] = useState<FilterMode>("ALL");
  const [updatingAccessId, setUpdatingAccessId] = useState<number | null>(null);
  const [resettingAll, setResettingAll] = useState(false);
  const toast = useAppToast();
  const setMessage = useCallback((val: { text: string; type: "success" | "error" } | null) => {
    if (val) {
      if (val.type === "success") {
        toast.success(val.text);
      } else {
        toast.error(val.text);
      }
    }
  }, [toast]);

  // 1. Fetch User Specific Access for selected user
  const fetchUserAccess = useCallback(async (loginID: string) => {
    if (!loginID) {
      setUserOverrides([]);
      return;
    }
    setLoading(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Admin/GetUserSpecificAccess`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          loginID: loginID,
          accessID: null,
        }),
      });

      if (res.ok) {
        const rawData = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(rawData) ? rawData : [];

        const normalized: UserAccessOverrideItem[] = rawList.map((item) => ({
          loginID: String(item.loginID || item.LoginID || loginID),
          userName: String(item.userName || item.UserName || ""),
          fullName: item.fullName || item.FullName ? String(item.fullName || item.FullName) : undefined,
          accessID: Number(item.accessID ?? item.AccessID ?? item.menuID ?? item.MenuID ?? 0),
          moduleID: Number(item.moduleID ?? item.ModuleID ?? 0),
          moduleName: String(item.moduleName || item.ModuleName || item.Module || "General"),
          functionName: String(item.functionName || item.FunctionName || item.AccessName || item.MenuName || ""),
          navigationURL: item.navigationURL || item.NavigationURL ? String(item.navigationURL || item.NavigationURL) : "",
          displayOrder: Number(item.displayOrder ?? item.DisplayOrder ?? 0),
          hasRoleAccess: Number(item.hasRoleAccess ?? item.HasRoleAccess ?? 0),
          hasUserOverride: Number(item.hasUserOverride ?? item.HasUserOverride ?? 0),
          overrideIsActive:
            item.overrideIsActive !== undefined && item.overrideIsActive !== null
              ? Number(item.overrideIsActive)
              : item.hasUserOverride || item.HasUserOverride
              ? Number(item.isActive ?? item.IsActive ?? 0)
              : null,
          isActive: Number(item.isActive ?? item.IsActive ?? 0),
          effectiveAccess: Number(item.effectiveAccess ?? item.EffectiveAccess ?? (item.isActive ? 1 : 0)),
          addedBy: item.addedBy || item.AddedBy ? String(item.addedBy || item.AddedBy) : undefined,
          addedDate: item.addedDate || item.AddedDate ? String(item.addedDate || item.AddedDate) : undefined,
        }));

        setUserOverrides(normalized);
      } else {
        const err = await res.json();
        setMessage({ text: err.message || "Failed to load user permissions.", type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to connect to backend API."), type: "error" });
    } finally {
      setLoading(false);
    }
  }, []);

  // 2. Fetch Initial Default User
  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load initial user.
    const loadInitialUser = async () => {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/Admin/getUserList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({ loginID: null, userName: null, isLockedOut: null }),
        });
        if (res.ok && !ignore) {
          const data = await res.json();
          const list: Record<string, unknown>[] = Array.isArray(data) ? data : [];
          if (list.length > 0) {
            const u = list[0];
            const firstUser: UserLookupItem = {
              loginID: String(u.loginID || u.LoginID || ""),
              userName: String(u.userName || u.UserName || ""),
              fullName: String(u.fullName || u.FullName || u.displayName || u.DisplayName || ""),
              displayName: u.displayName || u.DisplayName ? String(u.displayName || u.DisplayName) : undefined,
              email: u.email || u.Email ? String(u.email || u.Email) : undefined,
              contactNumber: u.contactNumber || u.ContactNumber ? String(u.contactNumber || u.ContactNumber) : undefined,
              roleName: String(u.roleName || u.RoleName || u.userRole || u.UserRole || "Standard User"),
              roleID: Number(u.roleID || u.RoleID || 0),
              employeeNumber: u.employeeNumber || u.EmployeeNumber ? String(u.employeeNumber || u.EmployeeNumber) : undefined,
              isLockedOut: Boolean(u.isLockedOut ?? u.IsLockedOut ?? false),
              isActive: u.isActive !== undefined ? Boolean(u.isActive) : true,
            };
            setSelectedUser(firstUser);
            await fetchUserAccess(firstUser.loginID);
          }
        }
      } catch {
        // ignore initial failure
      }
    };

    void loadInitialUser();
    return () => {
      ignore = true;
    };
  }, [fetchUserAccess]);

  // Handle single override toggle / action
  const handleSetAccess = async (item: UserAccessOverrideItem, action: "I" | "D" | "R") => {
    if (!selectedUser?.loginID) return;
    setUpdatingAccessId(item.accessID);

    try {
      const baseUrl = await getApiBaseUrl();
      const isReportFunction = item.accessID >= 3101 && item.accessID <= 3114;
      const hasEffectivePortal = userOverrides.some(
        (u) => u.accessID === 3002 && u.effectiveAccess === 1
      );
      let autoGrantedPortal = false;

      // If granting override for report category/export and user lacks portal access, also grant 3002 override
      if (action === "I" && isReportFunction && !hasEffectivePortal) {
        await fetch(`${baseUrl}/api/Admin/InsertOrDeleteUserSpecificAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            action: "I",
            loginID: selectedUser.loginID,
            accessID: 3002,
          }),
        });
        autoGrantedPortal = true;
      }

      const payload = {
        action: action,
        loginID: selectedUser.loginID,
        accessID: item.accessID,
      };

      const res = await fetch(`${baseUrl}/api/Admin/InsertOrDeleteUserSpecificAccess`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      if (res.ok) {
        // Re-fetch to get exact database-computed EffectiveAccess & audit info
        await fetchUserAccess(selectedUser.loginID);
        void refreshPermissions();

        let msg =
          action === "I"
            ? `Granted override for "${item.functionName}".`
            : action === "D"
            ? `Denial override set for "${item.functionName}".`
            : `Reset "${item.functionName}" to role default.`;

        if (autoGrantedPortal) {
          msg += " Reports Portal (3002) was also automatically granted as a required prerequisite.";
        } else if (action === "D" && item.accessID === 3002) {
          const hasReportCategories = userOverrides.some(
            (u) => u.accessID >= 3101 && u.accessID <= 3114 && u.effectiveAccess === 1
          );
          if (hasReportCategories) {
            msg += " Notice: Explicit denial of Reports Portal (3002) renders report categories inaccessible to this user.";
          }
        }

        setMessage({ text: msg, type: "success" });
      } else {
        const err = await res.json();
        setMessage({ text: err.message || "Failed to update user access override.", type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Operation failed."), type: "error" });
    } finally {
      setUpdatingAccessId(null);
    }
  };

  // Reset all custom overrides for this user
  const handleResetAllOverrides = async () => {
    if (!selectedUser?.loginID) return;
    const overriddenItems = userOverrides.filter((x) => x.hasUserOverride === 1);
    if (overriddenItems.length === 0) return;

    if (
      !confirm(
        `Are you sure you want to reset all ${overriddenItems.length} custom override(s) for ${
          selectedUser.fullName || selectedUser.userName
        }? All permissions will revert to their role default.`
      )
    ) {
      return;
    }

    setResettingAll(true);
    try {
      const baseUrl = await getApiBaseUrl();
      for (const item of overriddenItems) {
        await fetch(`${baseUrl}/api/Admin/InsertOrDeleteUserSpecificAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            action: "R",
            loginID: selectedUser.loginID,
            accessID: item.accessID,
          }),
        });
      }

      await fetchUserAccess(selectedUser.loginID);
      void refreshPermissions();
      setMessage({
        text: `Successfully reset all overrides for ${selectedUser.fullName || selectedUser.userName}.`,
        type: "success",
      });
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to reset all overrides."), type: "error" });
    } finally {
      setResettingAll(false);
    }
  };

  // Bulk Grant selected denied/available functions
  const handleBulkGrant = async () => {
    if (!selectedUser?.loginID || selectedAvailableIds.size === 0) return;
    setProcessing(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const idsToGrant = new Set(selectedAvailableIds);
      const hasReportFunctions = Array.from(idsToGrant).some((id) => id >= 3101 && id <= 3114);
      const hasEffectivePortal = userOverrides.some(
        (u) => u.accessID === 3002 && u.effectiveAccess === 1
      );
      let autoGrantedPortal = false;
      if (hasReportFunctions && !hasEffectivePortal && !idsToGrant.has(3002)) {
        idsToGrant.add(3002);
        autoGrantedPortal = true;
      }

      for (const accessID of idsToGrant) {
        await fetch(`${baseUrl}/api/Admin/InsertOrDeleteUserSpecificAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            action: "I",
            loginID: selectedUser.loginID,
            accessID,
          }),
        });
      }

      await fetchUserAccess(selectedUser.loginID);
      void refreshPermissions();
      setSelectedAvailableIds(new Set());
      setMessage({
        text: `Granted ${idsToGrant.size} override(s) for ${selectedUser.fullName || selectedUser.userName}.${
          autoGrantedPortal ? " Reports Portal (3002) was also automatically granted." : ""
        }`,
        type: "success",
      });
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Bulk grant failed."), type: "error" });
    } finally {
      setProcessing(false);
    }
  };

  // Bulk Revoke selected active functions
  const handleBulkRevoke = async () => {
    if (!selectedUser?.loginID || selectedActiveIds.size === 0) return;
    setProcessing(true);
    try {
      const baseUrl = await getApiBaseUrl();
      for (const accessID of selectedActiveIds) {
        await fetch(`${baseUrl}/api/Admin/InsertOrDeleteUserSpecificAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            action: "D",
            loginID: selectedUser.loginID,
            accessID,
          }),
        });
      }

      await fetchUserAccess(selectedUser.loginID);
      void refreshPermissions();
      setSelectedActiveIds(new Set());
      setMessage({
        text: `Revoked ${selectedActiveIds.size} permission(s) for ${selectedUser.fullName || selectedUser.userName}.`,
        type: "success",
      });
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Bulk revoke failed."), type: "error" });
    } finally {
      setProcessing(false);
    }
  };

  // Available modules for dropdown
  const availableModules = useMemo(() => {
    const mods = new Set<string>();
    userOverrides.forEach((item) => {
      if (item.moduleName) mods.add(item.moduleName);
    });
    return Array.from(mods).sort();
  }, [userOverrides]);

  // Filtered lists split into Denied/Available (left) and Active/Effective (right)
  const { deniedList, activeList } = useMemo(() => {
    const term = searchTerm.toLowerCase();

    const filtered = userOverrides.filter((item) => {
      if (moduleFilter !== "ALL" && item.moduleName !== moduleFilter) return false;
      if (filterMode === "OVERRIDES" && item.hasUserOverride !== 1) return false;
      if (filterMode === "ROLE_DEFAULT" && item.hasUserOverride === 1) return false;

      if (!term) return true;
      return (
        item.functionName.toLowerCase().includes(term) ||
        item.moduleName.toLowerCase().includes(term) ||
        String(item.accessID).includes(term) ||
        (item.navigationURL && item.navigationURL.toLowerCase().includes(term))
      );
    });

    return {
      deniedList: filtered.filter((i) => i.effectiveAccess !== 1),
      activeList: filtered.filter((i) => i.effectiveAccess === 1),
    };
  }, [userOverrides, searchTerm, moduleFilter, filterMode]);

  // Statistics
  const totalFunctions = userOverrides.length;
  const roleGrantedCount = userOverrides.filter((x) => x.hasRoleAccess === 1).length;
  const directlyGrantedOverrides = userOverrides.filter(
    (x) => x.hasUserOverride === 1 && x.overrideIsActive === 1
  ).length;
  const explicitlyRevokedOverrides = userOverrides.filter(
    (x) => x.hasUserOverride === 1 && x.overrideIsActive === 0
  ).length;
  const totalOverridesCount = directlyGrantedOverrides + explicitlyRevokedOverrides;
  const effectiveGrantedCount = userOverrides.filter((x) => x.effectiveAccess === 1).length;
  const deniedCount = totalFunctions - effectiveGrantedCount;

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.USER_ACCESS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<UserCheck className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "User Overrides"]}
          pageTitle="User-Specific Access Overrides"
          description="Grant or revoke individual user permissions directly, overriding standard role-based access"
          onRefresh={() => selectedUser && fetchUserAccess(selectedUser.loginID)}
          isRefreshing={loading || processing}
        />

        {/* Top Stat Summary Bar (matches Rolewise Functions) */}
        <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 bg-white rounded-lg border border-slate-200 p-2 shadow-2xs text-xs">
          <div className="px-2.5 py-1.5 rounded-md bg-slate-50 border border-slate-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Total Functions</span>
            <span className="font-bold text-sm text-blue-600">{totalFunctions}</span>
          </div>
          <div className="px-2.5 py-1.5 rounded-md bg-emerald-50/60 border border-emerald-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Effective Active</span>
            <span className="font-bold text-sm text-emerald-600">{effectiveGrantedCount}</span>
          </div>
          <div className="px-2.5 py-1.5 rounded-md bg-blue-50/60 border border-blue-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Denied / Available</span>
            <span className="font-bold text-sm text-blue-700">{deniedCount}</span>
          </div>
          <div className="px-2.5 py-1.5 rounded-md bg-purple-50/60 border border-purple-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Custom Overrides</span>
            <span className="font-bold text-sm text-purple-700">{totalOverridesCount}</span>
          </div>
        </div>

        {/* User Selection, Filter & Search Toolbar */}
        <div className="bg-white rounded-lg border border-slate-200 p-2.5 shadow-2xs space-y-2 text-xs">
          <div className="grid grid-cols-1 md:grid-cols-12 gap-2 items-end">
            <div className="md:col-span-5">
              <UserLookupField
                label="Target User (Search & Select)"
                placeholder="Click Search to find a user by username, name, email, or role..."
                selectedUser={selectedUser}
                onSelect={(user) => {
                  setSelectedUser(user);
                  setSelectedAvailableIds(new Set());
                  setSelectedActiveIds(new Set());
                  void fetchUserAccess(user.loginID);
                  setMessage(null);
                }}
                onClear={() => {
                  setSelectedUser(null);
                  setUserOverrides([]);
                  setSelectedAvailableIds(new Set());
                  setSelectedActiveIds(new Set());
                }}
                pageSize={10}
              />
            </div>

            <div className="md:col-span-2">
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">Filter by Module</label>
              <select
                value={moduleFilter}
                onChange={(e) => setModuleFilter(e.target.value)}
                disabled={!selectedUser}
                className="w-full h-8 px-2.5 border border-slate-300 rounded-md text-xs bg-white text-slate-800 outline-none focus:border-blue-500 cursor-pointer disabled:bg-slate-50"
              >
                <option value="ALL">All Modules</option>
                {availableModules.map((m) => (
                  <option key={`module-opt-${m}`} value={m}>
                    {m}
                  </option>
                ))}
              </select>
            </div>

            <div className="md:col-span-2">
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">Override Status</label>
              <select
                value={filterMode}
                onChange={(e) => setFilterMode(e.target.value as FilterMode)}
                disabled={!selectedUser}
                className="w-full h-8 px-2.5 border border-slate-300 rounded-md text-xs bg-white text-slate-800 outline-none focus:border-blue-500 cursor-pointer disabled:bg-slate-50"
              >
                <option value="ALL">All ({totalFunctions})</option>
                <option value="OVERRIDES">Overrides Only ({totalOverridesCount})</option>
                <option value="ROLE_DEFAULT">Role Defaults ({totalFunctions - totalOverridesCount})</option>
              </select>
            </div>

            <div className="md:col-span-3">
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">Search Function</label>
              <div className="relative">
                <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400 pointer-events-none" />
                <input
                  type="text"
                  placeholder="Search by ID, name, URL..."
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                  disabled={!selectedUser}
                  className="w-full h-8 pl-8 pr-7 border border-slate-300 rounded-md text-xs outline-none focus:border-blue-500 disabled:bg-slate-50"
                />
                {searchTerm && (
                  <button
                    type="button"
                    onClick={() => setSearchTerm("")}
                    className="absolute right-2 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600 cursor-pointer"
                  >
                    <X className="w-3.5 h-3.5" />
                  </button>
                )}
              </div>
            </div>
          </div>

          {selectedUser && (
            <div className="flex items-center justify-between gap-2 flex-wrap pt-2 border-t border-slate-100 text-[11px]">
              <div className="flex items-center gap-1.5 flex-wrap">
                <span className="px-2 py-0.5 rounded-full bg-slate-100 text-slate-700 border border-slate-200">
                  User: <strong className="text-slate-900">{selectedUser.fullName || selectedUser.userName}</strong>{" "}
                  <span className="font-mono text-slate-500">(@{selectedUser.userName})</span>
                </span>
                <span className="px-2 py-0.5 rounded-full bg-purple-50 text-purple-700 border border-purple-200">
                  Role: <strong>{selectedUser.roleName || "No Role"}</strong> ({roleGrantedCount})
                </span>
                <span className="px-2 py-0.5 rounded-full bg-blue-50 text-blue-700 border border-blue-200 font-semibold">
                  Denied / Available: {deniedList.length}
                </span>
                <span className="px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-700 border border-emerald-200 font-semibold">
                  Active: {activeList.length}
                </span>
              </div>

              {totalOverridesCount > 0 && (
                <button
                  type="button"
                  disabled={resettingAll || loading || processing}
                  onClick={handleResetAllOverrides}
                  className="px-2.5 py-0.5 text-[11px] font-semibold text-rose-700 bg-rose-50 hover:bg-rose-100 border border-rose-200 rounded-md transition-colors flex items-center gap-1 cursor-pointer disabled:opacity-50"
                  title="Remove all custom overrides for this user and revert to role default"
                >
                  <RotateCcw className="w-3 h-3" />
                  {resettingAll ? "Resetting..." : `Reset All Overrides (${totalOverridesCount})`}
                </button>
              )}
            </div>
          )}
        </div>

        {/* Dual-Pane Denied/Available vs Active/Effective Tables */}
        {!selectedUser ? (
          <div className="bg-white rounded-lg border border-slate-200 p-12 text-center text-slate-500 shadow-2xs">
            <div className="max-w-md mx-auto space-y-3">
              <div className="w-12 h-12 rounded-full bg-blue-50 text-blue-600 flex items-center justify-center mx-auto">
                <User className="w-6 h-6" />
              </div>
              <h3 className="font-bold text-slate-900 text-base">Select a User to Manage Overrides</h3>
              <p className="text-xs text-slate-500 leading-relaxed">
                Use the search-and-select field above to find and select a system user. You can grant specific functions
                directly or revoke functions granted by their role.
              </p>
            </div>
          </div>
        ) : (
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-3 items-start">
            {/* LEFT PANE: Denied / Available Functions */}
            <div className="bg-white rounded-lg border border-slate-200 shadow-2xs overflow-hidden flex flex-col">
              <div className="bg-slate-50/90 px-3 py-2 border-b border-slate-200 flex items-center justify-between">
                <div>
                  <h3 className="font-semibold text-xs text-slate-900">Available / Denied Functions</h3>
                  <p className="text-[10px] text-slate-500">
                    Not currently active for &quot;{selectedUser.fullName || selectedUser.userName}&quot;.
                  </p>
                </div>
                <div className="flex items-center gap-1.5">
                  <span className="px-2 py-0.5 rounded-full bg-blue-100 text-blue-700 text-[10px] font-bold">
                    {deniedList.length} Available
                  </span>
                  {selectedAvailableIds.size > 0 && (
                    <button
                      type="button"
                      onClick={handleBulkGrant}
                      disabled={processing}
                      className="flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-emerald-600 hover:bg-emerald-700 text-white shadow-2xs transition-all cursor-pointer disabled:opacity-50"
                    >
                      <Plus className="w-3 h-3" />
                      Grant Selected ({selectedAvailableIds.size})
                    </button>
                  )}
                </div>
              </div>

              <div className="overflow-x-auto max-h-[620px] overflow-y-auto custom-scrollbar">
                <table className="w-full text-left text-xs border-collapse">
                  <thead className="bg-slate-100/90 sticky top-0 z-10 border-b border-slate-200 text-[10.5px] font-semibold text-slate-600 uppercase">
                    <tr>
                      <th className="py-1 px-2 w-7 text-center">
                        <input
                          type="checkbox"
                          checked={deniedList.length > 0 && selectedAvailableIds.size === deniedList.length}
                          onChange={(e) => {
                            if (e.target.checked) {
                              setSelectedAvailableIds(new Set(deniedList.map((i) => i.accessID)));
                            } else {
                              setSelectedAvailableIds(new Set());
                            }
                          }}
                          className="w-3 h-3 rounded border-slate-300 text-blue-600 focus:ring-0 cursor-pointer"
                        />
                      </th>
                      <th className="py-1 px-2">Module</th>
                      <th className="py-1 px-2">Function Name</th>
                      <th className="py-1 px-2 text-right">Action</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 text-[11px]">
                    {loading ? (
                      <tr>
                        <td colSpan={4} className="py-8 text-center text-slate-400">
                          Loading available functions...
                        </td>
                      </tr>
                    ) : deniedList.length === 0 ? (
                      <tr>
                        <td colSpan={4} className="py-8 text-center text-slate-400">
                          No denied or available functions match your filter.
                        </td>
                      </tr>
                    ) : (
                      deniedList.map((item, i) => {
                        const isChecked = selectedAvailableIds.has(item.accessID);
                        const isUpdating = updatingAccessId === item.accessID;
                        const hasOverride = item.hasUserOverride === 1;
                        const isExplicitRevoke = hasOverride && item.overrideIsActive === 0;
                        return (
                          <tr
                            key={item.accessID != null ? `avail-${item.accessID}` : `avail-index-${i}`}
                            className={`hover:bg-slate-50 transition-colors ${isChecked ? "bg-blue-50/40" : ""}`}
                          >
                            <td className="py-1 px-2 text-center">
                              <input
                                type="checkbox"
                                checked={isChecked}
                                onChange={() => {
                                  const isReportFunction = item.accessID >= 3101 && item.accessID <= 3114;
                                  const hasEffectivePortal = userOverrides.some(
                                    (u) => u.accessID === 3002 && u.effectiveAccess === 1
                                  );

                                  if (item.accessID === 3002 && isChecked) {
                                    const hasSelectedReportFunctions = Array.from(selectedAvailableIds).some(
                                      (id) => id >= 3101 && id <= 3114
                                    );
                                    if (hasSelectedReportFunctions) {
                                      setMessage({
                                        text: "Reports Portal (3002) is required while report category functions are selected.",
                                        type: "error",
                                      });
                                      return;
                                    }
                                  }

                                  setSelectedAvailableIds((prev) => {
                                    const next = new Set(prev);
                                    if (next.has(item.accessID)) {
                                      next.delete(item.accessID);
                                    } else {
                                      next.add(item.accessID);
                                      if (isReportFunction && !hasEffectivePortal) {
                                        next.add(3002);
                                        setMessage({
                                          text: "Reports Portal (3002) is required and has been automatically selected.",
                                          type: "success",
                                        });
                                      }
                                    }
                                    return next;
                                  });
                                }}
                                className="w-3 h-3 rounded border-slate-300 text-blue-600 focus:ring-0 cursor-pointer"
                              />
                            </td>
                            <td className="py-1 px-2 whitespace-nowrap text-slate-600 font-medium">
                              <span className="px-1.5 py-0.5 rounded bg-slate-100 text-slate-700 text-[10.5px]">
                                {item.moduleName}
                              </span>
                            </td>
                            <td className="py-1 px-2">
                              <div className="flex items-center gap-1.5 flex-wrap">
                                <span className="font-semibold text-slate-900 leading-tight">{item.functionName}</span>
                                {isExplicitRevoke && (
                                  <span className="px-1.5 py-0 rounded bg-rose-50 text-rose-700 border border-rose-200 text-[9.5px] font-semibold">
                                    Revoked Override
                                  </span>
                                )}
                              </div>
                              <div className="text-[10px] text-slate-400 font-mono truncate max-w-xs">
                                {item.navigationURL || `ID: ${item.accessID}`}
                              </div>
                            </td>
                            <td className="py-1 px-2 text-right whitespace-nowrap">
                              <div className="inline-flex items-center gap-1">
                                {hasOverride && (
                                  <button
                                    type="button"
                                    onClick={() => handleSetAccess(item, "R")}
                                    disabled={isUpdating || processing}
                                    className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10.5px] font-semibold bg-slate-100 hover:bg-slate-200 text-slate-600 border border-slate-200 transition-colors cursor-pointer disabled:opacity-50"
                                    title="Reset to role default"
                                  >
                                    <RotateCcw className="w-2.5 h-2.5" />
                                    Reset
                                  </button>
                                )}
                                <button
                                  type="button"
                                  onClick={() => handleSetAccess(item, "I")}
                                  disabled={isUpdating || processing}
                                  className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-emerald-600 hover:bg-emerald-700 text-white shadow-2xs transition-all cursor-pointer disabled:opacity-50"
                                >
                                  <Plus className="w-2.5 h-2.5 stroke-[3]" />
                                  {isUpdating ? "..." : "Grant"}
                                </button>
                              </div>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              </div>
            </div>

            {/* RIGHT PANE: Active / Effective Functions */}
            <div className="bg-white rounded-lg border border-slate-200 shadow-2xs overflow-hidden flex flex-col">
              <div className="bg-slate-50/90 px-3 py-2 border-b border-slate-200 flex items-center justify-between">
                <div>
                  <h3 className="font-semibold text-xs text-slate-900">Active / Assigned Functions</h3>
                  <p className="text-[10px] text-slate-500">
                    Currently effective for &quot;{selectedUser.fullName || selectedUser.userName}&quot;.
                  </p>
                </div>
                <div className="flex items-center gap-1.5">
                  <span className="px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-700 text-[10px] font-bold">
                    {activeList.length} Active
                  </span>
                  {selectedActiveIds.size > 0 && (
                    <button
                      type="button"
                      onClick={handleBulkRevoke}
                      disabled={processing}
                      className="flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-rose-600 hover:bg-rose-700 text-white shadow-2xs transition-all cursor-pointer disabled:opacity-50"
                    >
                      <Trash2 className="w-3 h-3" />
                      Revoke Selected ({selectedActiveIds.size})
                    </button>
                  )}
                </div>
              </div>

              <div className="overflow-x-auto max-h-[620px] overflow-y-auto custom-scrollbar">
                <table className="w-full text-left text-xs border-collapse">
                  <thead className="bg-slate-100/90 sticky top-0 z-10 border-b border-slate-200 text-[10.5px] font-semibold text-slate-600 uppercase">
                    <tr>
                      <th className="py-1 px-2 w-7 text-center">
                        <input
                          type="checkbox"
                          checked={activeList.length > 0 && selectedActiveIds.size === activeList.length}
                          onChange={(e) => {
                            if (e.target.checked) {
                              setSelectedActiveIds(new Set(activeList.map((i) => i.accessID)));
                            } else {
                              setSelectedActiveIds(new Set());
                            }
                          }}
                          className="w-3 h-3 rounded border-slate-300 text-rose-600 focus:ring-0 cursor-pointer"
                        />
                      </th>
                      <th className="py-1 px-2">Module</th>
                      <th className="py-1 px-2">Function Name</th>
                      <th className="py-1 px-2 text-right">Action</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 text-[11px]">
                    {loading ? (
                      <tr>
                        <td colSpan={4} className="py-8 text-center text-slate-400">
                          Loading active functions...
                        </td>
                      </tr>
                    ) : activeList.length === 0 ? (
                      <tr>
                        <td colSpan={4} className="py-8 text-center text-slate-400">
                          No active functions match your filter.
                        </td>
                      </tr>
                    ) : (
                      activeList.map((item, i) => {
                        const isChecked = selectedActiveIds.has(item.accessID);
                        const isUpdating = updatingAccessId === item.accessID;
                        const hasOverride = item.hasUserOverride === 1;
                        const isDirectGrant = hasOverride && item.overrideIsActive === 1;
                        return (
                          <tr
                            key={item.accessID != null ? `active-${item.accessID}` : `active-index-${i}`}
                            className={`hover:bg-slate-50 transition-colors ${isChecked ? "bg-rose-50/40" : ""}`}
                          >
                            <td className="py-1 px-2 text-center">
                              <input
                                type="checkbox"
                                checked={isChecked}
                                onChange={() => {
                                  setSelectedActiveIds((prev) => {
                                    const next = new Set(prev);
                                    if (next.has(item.accessID)) next.delete(item.accessID);
                                    else next.add(item.accessID);
                                    return next;
                                  });
                                }}
                                className="w-3 h-3 rounded border-slate-300 text-rose-600 focus:ring-0 cursor-pointer"
                              />
                            </td>
                            <td className="py-1 px-2 whitespace-nowrap text-slate-600 font-medium">
                              <span className="px-1.5 py-0.5 rounded bg-slate-100 text-slate-700 text-[10.5px]">
                                {item.moduleName}
                              </span>
                            </td>
                            <td className="py-1 px-2">
                              <div className="flex items-center gap-1.5 flex-wrap">
                                <span className="font-semibold text-slate-900 leading-tight">{item.functionName}</span>
                                {isDirectGrant && (
                                  <span className="px-1.5 py-0 rounded bg-emerald-50 text-emerald-700 border border-emerald-200 text-[9.5px] font-semibold">
                                    Direct Grant
                                  </span>
                                )}
                              </div>
                              <div className="text-[10px] text-slate-400 font-mono truncate max-w-xs">
                                {item.navigationURL || `ID: ${item.accessID}`}
                              </div>
                            </td>
                            <td className="py-1 px-2 text-right whitespace-nowrap">
                              <div className="inline-flex items-center gap-1">
                                {hasOverride && (
                                  <button
                                    type="button"
                                    onClick={() => handleSetAccess(item, "R")}
                                    disabled={isUpdating || processing}
                                    className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10.5px] font-semibold bg-slate-100 hover:bg-slate-200 text-slate-600 border border-slate-200 transition-colors cursor-pointer disabled:opacity-50"
                                    title="Reset to role default"
                                  >
                                    <RotateCcw className="w-2.5 h-2.5" />
                                    Reset
                                  </button>
                                )}
                                <button
                                  type="button"
                                  onClick={() => handleSetAccess(item, "D")}
                                  disabled={isUpdating || processing}
                                  className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-rose-600 hover:bg-rose-700 text-white shadow-2xs transition-all cursor-pointer disabled:opacity-50"
                                >
                                  <Trash2 className="w-2.5 h-2.5" />
                                  {isUpdating ? "..." : "Revoke"}
                                </button>
                              </div>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

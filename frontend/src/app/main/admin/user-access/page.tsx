"use client";
// Renders the user access page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  UserCheck,
  Search,
  X,
  FolderLock,
  Check,
  ShieldCheck,
  ShieldAlert,
  RotateCcw,
  Ban,
  User,
  Filter,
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

type FilterMode = "ALL" | "OVERRIDES" | "ROLE_DEFAULT" | "GRANTED" | "DENIED";

// Renders the user specific access page interface and coordinates its data and user interactions.
export default function UserSpecificAccessPage() {
  const { refreshPermissions } = usePermissions();
  const [selectedUser, setSelectedUser] = useState<UserLookupItem | null>(null);
  const [userOverrides, setUserOverrides] = useState<UserAccessOverrideItem[]>([]);
  const [loading, setLoading] = useState(false);
  const [searchTerm, setSearchTerm] = useState("");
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

  // Group by module with filters
  const groupedModules = useMemo(() => {
    const term = searchTerm.toLowerCase();

    const filtered = userOverrides.filter((item) => {
      // 1. Filter Mode
      if (filterMode === "OVERRIDES" && item.hasUserOverride !== 1) return false;
      if (filterMode === "ROLE_DEFAULT" && item.hasUserOverride === 1) return false;
      if (filterMode === "GRANTED" && item.effectiveAccess !== 1) return false;
      if (filterMode === "DENIED" && item.effectiveAccess === 1) return false;

      // 2. Search Term
      if (!term) return true;
      return (
        item.functionName.toLowerCase().includes(term) ||
        item.moduleName.toLowerCase().includes(term) ||
        String(item.accessID).includes(term) ||
        (item.navigationURL && item.navigationURL.toLowerCase().includes(term))
      );
    });

    const groups: { [key: string]: UserAccessOverrideItem[] } = {};
    filtered.forEach((item) => {
      const moduleKey = item.moduleName || "General Functions";
      if (!groups[moduleKey]) {
        groups[moduleKey] = [];
      }
      groups[moduleKey].push(item);
    });

    return groups;
  }, [userOverrides, searchTerm, filterMode]);

  // Statistics
  const totalFunctions = userOverrides.length;
  const roleGrantedCount = userOverrides.filter((x) => x.hasRoleAccess === 1).length;
  const directlyGrantedOverrides = userOverrides.filter(
    (x) => x.hasUserOverride === 1 && x.overrideIsActive === 1
  ).length;
  const explicitlyRevokedOverrides = userOverrides.filter(
    (x) => x.hasUserOverride === 1 && x.overrideIsActive === 0
  ).length;
  const effectiveGrantedCount = userOverrides.filter((x) => x.effectiveAccess === 1).length;

  return (
    <AuthGuardAccess requiredPermission={ACCESS_ID.USER_ACCESS}>
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<UserCheck className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "User Overrides"]}
          pageTitle="User-Specific Access Overrides"
          description="Grant or revoke individual user permissions directly, overriding standard role-based access"
          onRefresh={() => selectedUser && fetchUserAccess(selectedUser.loginID)}
          isRefreshing={loading}
        />


        {/* ── User Selection Bar with Search-and-Select Lookup ──── */}
        <div className="bg-white rounded-xl border border-slate-200 p-3 sm:p-4 shadow-2xs space-y-3">
          <div className="grid grid-cols-1 md:grid-cols-12 gap-3 items-end">
            <div className="md:col-span-7 lg:col-span-8">
              <UserLookupField
                label="Target User (Search & Select)"
                placeholder="Click Search to find a user by username, name, email, or role..."
                selectedUser={selectedUser}
                onSelect={(user) => {
                  setSelectedUser(user);
                  void fetchUserAccess(user.loginID);
                  setMessage(null);
                }}
                onClear={() => {
                  setSelectedUser(null);
                  setUserOverrides([]);
                }}
                pageSize={10}
              />
            </div>

            <div className="md:col-span-5 lg:col-span-4 flex items-center justify-end gap-2">
              {selectedUser && (directlyGrantedOverrides > 0 || explicitlyRevokedOverrides > 0) && (
                <button
                  type="button"
                  disabled={resettingAll || loading}
                  onClick={handleResetAllOverrides}
                  className="px-3 py-2 text-xs font-semibold text-rose-700 bg-rose-50 hover:bg-rose-100 border border-rose-200 rounded-lg transition-colors flex items-center gap-1.5 shadow-2xs disabled:opacity-50"
                  title="Remove all custom overrides for this user and revert to role default"
                >
                  <RotateCcw className="w-3.5 h-3.5" />
                  {resettingAll ? "Resetting..." : "Reset All Overrides"}
                </button>
              )}
            </div>
          </div>

          {/* Selected User Info Banner & Summary Chips */}
          {selectedUser && (
            <div className="pt-3 border-t border-slate-100 flex flex-wrap items-center justify-between gap-3 text-xs">
              <div className="flex items-center gap-2.5">
                <div className="w-8 h-8 rounded-full bg-blue-100 text-blue-700 flex items-center justify-center font-bold text-xs">
                  {(selectedUser.fullName || selectedUser.userName).substring(0, 2).toUpperCase()}
                </div>
                <div>
                  <div className="font-bold text-slate-900 flex items-center gap-2">
                    <span>{selectedUser.fullName || selectedUser.userName}</span>
                    <span className="text-[11px] font-mono text-slate-500 font-normal">
                      @{selectedUser.userName}
                    </span>
                    <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-purple-50 text-purple-700 border border-purple-200">
                      {selectedUser.roleName || "No Role"}
                    </span>
                  </div>
                  <div className="text-[11px] text-slate-500 flex items-center gap-2 mt-0.5">
                    {selectedUser.email && <span>{selectedUser.email}</span>}
                    {selectedUser.employeeNumber && (
                      <>
                        <span>•</span>
                        <span>Emp ID: {selectedUser.employeeNumber}</span>
                      </>
                    )}
                  </div>
                </div>
              </div>

              {/* Statistics Chips */}
              <div className="flex items-center gap-1.5 flex-wrap">
                <div className="px-2.5 py-1 bg-slate-50 border border-slate-200 rounded-lg text-[11px] font-medium text-slate-700">
                  Total: <span className="font-bold text-slate-900">{totalFunctions}</span>
                </div>
                <div className="px-2.5 py-1 bg-blue-50 border border-blue-200 rounded-lg text-[11px] font-medium text-blue-700">
                  Role: <span className="font-bold">{roleGrantedCount}</span>
                </div>
                <div className="px-2.5 py-1 bg-emerald-50 border border-emerald-200 rounded-lg text-[11px] font-medium text-emerald-700">
                  Direct Grant: <span className="font-bold">{directlyGrantedOverrides}</span>
                </div>
                {explicitlyRevokedOverrides > 0 && (
                  <div className="px-2.5 py-1 bg-rose-50 border border-rose-200 rounded-lg text-[11px] font-medium text-rose-700">
                    Revoked: <span className="font-bold">{explicitlyRevokedOverrides}</span>
                  </div>
                )}
                <div className="px-2.5 py-1 bg-slate-900 text-white rounded-lg text-[11px] font-medium">
                  Effective: <span className="font-bold text-emerald-400">{effectiveGrantedCount}</span>
                </div>
              </div>
            </div>
          )}
        </div>

        {/* ── Search & Filter Controls Bar ─────────────────────── */}
        {selectedUser && (
          <div className="bg-white rounded-xl border border-slate-200 p-2.5 sm:p-3 shadow-2xs flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
            {/* Search Input */}
            <div className="relative flex-1">
              <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
              <input
                type="text"
                placeholder="Search functions, modules, URLs, or Access IDs..."
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                className="w-full pl-8 pr-3 py-1.5 border border-slate-200 rounded-lg text-xs focus:outline-none focus:ring-2 focus:ring-blue-500 bg-slate-50/50"
              />
              {searchTerm && (
                <button
                  type="button"
                  onClick={() => setSearchTerm("")}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>

            {/* Filter Tabs */}
            <div className="flex items-center gap-1 overflow-x-auto pb-1 md:pb-0 text-xs shrink-0">
              <span className="text-[11px] font-semibold text-slate-400 flex items-center gap-1 mr-1">
                <Filter className="w-3 h-3" /> Filter:
              </span>
              <button
                type="button"
                onClick={() => setFilterMode("ALL")}
                className={`px-2.5 py-1 rounded-lg font-medium transition-colors ${
                  filterMode === "ALL"
                    ? "bg-slate-900 text-white shadow-2xs"
                    : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                }`}
              >
                All ({totalFunctions})
              </button>
              <button
                type="button"
                onClick={() => setFilterMode("OVERRIDES")}
                className={`px-2.5 py-1 rounded-lg font-medium transition-colors ${
                  filterMode === "OVERRIDES"
                    ? "bg-purple-700 text-white shadow-2xs"
                    : "bg-purple-50 text-purple-700 border border-purple-200 hover:bg-purple-100"
                }`}
              >
                Overrides Only ({directlyGrantedOverrides + explicitlyRevokedOverrides})
              </button>
              <button
                type="button"
                onClick={() => setFilterMode("ROLE_DEFAULT")}
                className={`px-2.5 py-1 rounded-lg font-medium transition-colors ${
                  filterMode === "ROLE_DEFAULT"
                    ? "bg-blue-700 text-white shadow-2xs"
                    : "bg-slate-100 text-slate-600 hover:bg-slate-200"
                }`}
              >
                Role Defaults ({totalFunctions - (directlyGrantedOverrides + explicitlyRevokedOverrides)})
              </button>
              <button
                type="button"
                onClick={() => setFilterMode("GRANTED")}
                className={`px-2.5 py-1 rounded-lg font-medium transition-colors ${
                  filterMode === "GRANTED"
                    ? "bg-emerald-700 text-white shadow-2xs"
                    : "bg-emerald-50 text-emerald-700 border border-emerald-200 hover:bg-emerald-100"
                }`}
              >
                Active ({effectiveGrantedCount})
              </button>
              <button
                type="button"
                onClick={() => setFilterMode("DENIED")}
                className={`px-2.5 py-1 rounded-lg font-medium transition-colors ${
                  filterMode === "DENIED"
                    ? "bg-rose-700 text-white shadow-2xs"
                    : "bg-rose-50 text-rose-700 border border-rose-200 hover:bg-rose-100"
                }`}
              >
                Denied ({totalFunctions - effectiveGrantedCount})
              </button>
            </div>
          </div>
        )}

        {/* ── Overrides Matrix Display ─────────────────────────── */}
        {!selectedUser ? (
          <div className="bg-white rounded-xl border border-slate-200 p-12 text-center text-slate-500 shadow-2xs">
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
        ) : loading ? (
          <div className="bg-white rounded-xl border border-slate-200 p-12 text-center text-slate-400 shadow-2xs">
            <div className="flex flex-col items-center gap-3">
              <div className="animate-spin rounded-full h-8 w-8 border-b-2 border-blue-600" />
              <span className="text-xs font-medium text-slate-600">Loading user-specific access matrix...</span>
            </div>
          </div>
        ) : Object.keys(groupedModules).length === 0 ? (
          <div className="bg-white rounded-xl border border-slate-200 p-8 text-center text-slate-500 text-xs shadow-2xs">
            No system functions match the current filter or search criteria.
          </div>
        ) : (
          <div className="space-y-3">
            {Object.entries(groupedModules).map(([moduleName, items]) => (
              <div
                key={`module-override-${moduleName}`}
                className="bg-white rounded-xl border border-slate-200 shadow-2xs overflow-hidden"
              >
                {/* Module Header */}
                <div className="bg-slate-50/90 px-3.5 py-2 border-b border-slate-200 flex items-center justify-between">
                  <div className="flex items-center gap-2">
                    <FolderLock className="w-4 h-4 text-blue-600" />
                    <h3 className="font-bold text-xs text-slate-900">{moduleName}</h3>
                  </div>
                  <div className="flex items-center gap-3 text-[11px] text-slate-500">
                    <span>
                      {items.filter((i) => i.effectiveAccess === 1).length} / {items.length} active
                    </span>
                    {items.some((i) => i.hasUserOverride === 1) && (
                      <span className="px-2 py-0.5 rounded-full bg-purple-50 text-purple-700 font-semibold border border-purple-200 text-[10px]">
                        {items.filter((i) => i.hasUserOverride === 1).length} custom override(s)
                      </span>
                    )}
                  </div>
                </div>

                {/* Function Items List */}
                <div className="divide-y divide-slate-100">
                  {items.map((item, itmIdx) => {
                    const isUpdating = updatingAccessId === item.accessID;
                    const hasOverride = item.hasUserOverride === 1;
                    const isDirectGrant = hasOverride && item.overrideIsActive === 1;
                    const isExplicitRevoke = hasOverride && item.overrideIsActive === 0;
                    const hasRoleAccess = item.hasRoleAccess === 1;
                    const effectiveAccess = item.effectiveAccess === 1;

                    return (
                      <div
                        key={
                          item.accessID != null
                            ? `access-override-${item.accessID}`
                            : `access-override-index-${itmIdx}`
                        }
                        className={`flex items-center justify-between px-3 py-2 transition-colors ${
                          isDirectGrant
                            ? "bg-emerald-50/20"
                            : isExplicitRevoke
                            ? "bg-rose-50/20"
                            : effectiveAccess
                            ? "hover:bg-slate-50/60"
                            : "hover:bg-slate-50/40 opacity-80"
                        }`}
                      >
                        {/* Function Details */}
                        <div className="flex items-start gap-2.5 min-w-0 flex-1 pr-3">
                          {/* Effective Access Icon */}
                          <div
                            className={`mt-0.5 w-4 h-4 rounded-md flex items-center justify-center shrink-0 border transition-colors ${
                              effectiveAccess
                                ? "bg-emerald-600 border-emerald-600 text-white"
                                : "bg-slate-100 border-slate-300 text-slate-400"
                            }`}
                            title={effectiveAccess ? "Access effectively granted" : "Access denied"}
                          >
                            {effectiveAccess ? (
                              <Check className="w-2.5 h-2.5 stroke-[3]" />
                            ) : (
                              <Ban className="w-2.5 h-2.5 text-slate-400" />
                            )}
                          </div>

                          <div className="min-w-0 flex-1">
                            <div className="flex items-center gap-2 flex-wrap">
                              <span
                                className={`text-xs font-semibold ${
                                  effectiveAccess ? "text-slate-900" : "text-slate-600"
                                }`}
                              >
                                {item.functionName}
                              </span>

                              {/* Access ID Pill */}
                              <span className="text-[10px] font-mono text-slate-400 bg-slate-100 px-1.5 py-0.2 rounded border border-slate-200">
                                ID: {item.accessID}
                              </span>

                              {/* Role Status Pill */}
                              <span
                                className={`text-[10px] font-medium px-1.5 py-0.2 rounded border ${
                                  hasRoleAccess
                                    ? "bg-blue-50 text-blue-700 border-blue-200"
                                    : "bg-slate-100 text-slate-500 border-slate-200"
                                }`}
                                title={
                                  hasRoleAccess
                                    ? `Permitted by assigned role (${selectedUser.roleName})`
                                    : `Not permitted by assigned role (${selectedUser.roleName})`
                                }
                              >
                                {hasRoleAccess ? "Role: Allowed" : "Role: Denied"}
                              </span>

                              {/* Override Status Pill */}
                              {isDirectGrant && (
                                <span className="inline-flex items-center gap-1 text-[10px] font-bold px-1.5 py-0.2 rounded bg-emerald-50 text-emerald-700 border border-emerald-200">
                                  <ShieldCheck className="w-3 h-3 text-emerald-600" />
                                  Directly Granted
                                </span>
                              )}
                              {isExplicitRevoke && (
                                <span className="inline-flex items-center gap-1 text-[10px] font-bold px-1.5 py-0.2 rounded bg-rose-50 text-rose-700 border border-rose-200">
                                  <ShieldAlert className="w-3 h-3 text-rose-600" />
                                  Explicitly Revoked
                                </span>
                              )}
                              {!hasOverride && (
                                <span className="text-[10px] text-slate-400">
                                  (Inherits from Role)
                                </span>
                              )}
                            </div>

                            {/* URL and Audit Info */}
                            <div className="flex items-center gap-2 text-[10.5px] text-slate-400 font-mono mt-0.5 truncate">
                              {item.navigationURL && (
                                <span className="text-slate-500 truncate">{item.navigationURL}</span>
                              )}
                              {item.addedDate && (
                                <>
                                  <span>•</span>
                                  <span className="text-slate-400">
                                    Override updated: {item.addedDate}
                                  </span>
                                </>
                              )}
                            </div>
                          </div>
                        </div>

                        {/* Action Buttons */}
                        <div className="flex items-center gap-1.5 shrink-0">
                          {isUpdating ? (
                            <div className="flex items-center gap-1.5 px-3 py-1">
                              <div className="animate-spin rounded-full h-3.5 w-3.5 border-b-2 border-blue-600" />
                              <span className="text-[11px] text-slate-500">Updating...</span>
                            </div>
                          ) : (
                            <>
                              {/* 1. Directly Grant Button */}
                              <button
                                type="button"
                                disabled={isUpdating}
                                onClick={() => handleSetAccess(item, "I")}
                                className={`px-2.5 py-1 text-[11px] font-semibold rounded-lg border transition-all ${
                                  isDirectGrant
                                    ? "bg-emerald-600 text-white border-emerald-600 shadow-2xs"
                                    : "bg-white text-slate-700 border-slate-200 hover:bg-emerald-50 hover:text-emerald-700 hover:border-emerald-300"
                                }`}
                                title="Explicitly grant this permission to this user"
                              >
                                Grant
                              </button>

                              {/* 2. Explicitly Revoke Button */}
                              <button
                                type="button"
                                disabled={isUpdating}
                                onClick={() => handleSetAccess(item, "D")}
                                className={`px-2.5 py-1 text-[11px] font-semibold rounded-lg border transition-all ${
                                  isExplicitRevoke
                                    ? "bg-rose-600 text-white border-rose-600 shadow-2xs"
                                    : "bg-white text-slate-700 border-slate-200 hover:bg-rose-50 hover:text-rose-700 hover:border-rose-300"
                                }`}
                                title="Explicitly revoke / block this permission for this user"
                              >
                                Revoke
                              </button>

                              {/* 3. Reset to Role Default (Only active/visible if override exists) */}
                              {hasOverride && (
                                <button
                                  type="button"
                                  disabled={isUpdating}
                                  onClick={() => handleSetAccess(item, "R")}
                                  className="px-2 py-1 text-[11px] font-semibold text-slate-500 hover:text-slate-800 bg-slate-100 hover:bg-slate-200 rounded-lg transition-colors flex items-center gap-1"
                                  title="Reset to role default (remove custom override)"
                                >
                                  <RotateCcw className="w-3 h-3" />
                                  Reset
                                </button>
                              )}
                            </>
                          )}
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>
            ))}
          </div>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

"use client";
// Renders the role access page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  ShieldCheck,
  Search,
  Plus,
  Trash2,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import { usePermissions } from "@/Contexts/PermissionContext";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import { useAppToast } from "@/Contexts/ToastContext";
import { normalizeApiError } from "@/utils/error";

interface RoleItem {
  RoleID: number;
  RoleName: string;
  IsActive: number;
}

interface MenuAccessItem {
  RoleID: number;
  RoleName: string;
  AccessID: number;
  ModuleID: number;
  ModuleName: string;
  FunctionName: string;
  NavigationURL?: string;
  MenuID?: number;
  DisplayOrder: number;
  IsActive: number;
  AddedBy?: string;
  AddedDate?: string;
}

// Renders the role wise menu access page interface and coordinates its data and user interactions.
export default function RoleWiseMenuAccessPage() {
  const { refreshPermissions } = usePermissions();
  const [roles, setRoles] = useState<RoleItem[]>([]);
  const [selectedRoleID, setSelectedRoleID] = useState<number>(1);
  const [menuAccessList, setMenuAccessList] = useState<MenuAccessItem[]>([]);
  const [selectedAvailableIds, setSelectedAvailableIds] = useState<Set<number>>(new Set());
  const [selectedAssignedIds, setSelectedAssignedIds] = useState<Set<number>>(new Set());
  const [loading, setLoading] = useState(true);
  const [processing, setProcessing] = useState(false);
  const [searchTerm, setSearchTerm] = useState("");
  const [moduleFilter, setModuleFilter] = useState<string>("ALL");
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

  // Fetch Roles
  const fetchRoles = useCallback(async () => {
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Admin/GetUserRoles`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({ roleID: null, roleName: null, isActive: 1 }),
      });
      if (res.ok) {
        const data = await res.json();
        const rawRoles = Array.isArray(data) ? data : [];
        const normalizedRoles: RoleItem[] = rawRoles.map((r: Record<string, unknown>) => ({
          RoleID: Number(r.RoleID ?? r.roleID ?? 0),
          RoleName: String(r.RoleName ?? r.roleName ?? ""),
          IsActive: Number(r.IsActive ?? r.isActive ?? 1),
        }));
        setRoles(normalizedRoles);
        if (normalizedRoles.length > 0 && !selectedRoleID) {
          setSelectedRoleID(normalizedRoles[0].RoleID);
        }
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to load roles."), type: "error" });
    }
  }, [selectedRoleID]);

  // Fetch Role Wise Menu Access Matrix for the selected role
  const fetchRoleAccess = useCallback(async (roleID: number) => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Admin/GetRoleWiseMenuAccess`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          roleID: roleID,
          menuID: null,
          isActive: null,
        }),
      });

      if (res.ok) {
        const data = await res.json();
        const raw = Array.isArray(data) ? data : [];
        const normalized: MenuAccessItem[] = raw.map((item: Record<string, unknown>) => ({
          RoleID: Number(item.RoleID ?? item.roleID ?? roleID),
          RoleName: String(item.RoleName ?? item.roleName ?? ""),
          AccessID: Number(item.AccessID ?? item.accessID ?? item.MenuID ?? item.menuID ?? 0),
          ModuleID: Number(item.ModuleID ?? item.moduleID ?? 0),
          ModuleName: String(item.ModuleName ?? item.moduleName ?? "General"),
          FunctionName: String(item.FunctionName ?? item.functionName ?? ""),
          NavigationURL: item.NavigationURL || item.navigationURL ? String(item.NavigationURL || item.navigationURL) : "",
          MenuID: Number(item.MenuID ?? item.menuID ?? item.AccessID ?? item.accessID ?? 0),
          DisplayOrder: Number(item.DisplayOrder ?? item.displayOrder ?? 0),
          IsActive: Number(item.IsActive ?? item.isActive ?? 0),
          AddedBy: item.AddedBy ? String(item.AddedBy) : undefined,
          AddedDate: item.AddedDate ? String(item.AddedDate) : undefined,
        }));
        setMenuAccessList(normalized);
      } else {
        const err = await res.json();
        setMessage({ text: normalizeApiError(err, "Failed to load permissions."), type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to connect to backend API."), type: "error" });
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load roles.
    const loadRoles = async () => {
      if (!ignore) {
        await fetchRoles();
      }
    };
    void loadRoles();
    return () => {
      ignore = true;
    };
  }, [fetchRoles]);

  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load access.
    const loadAccess = async () => {
      if (selectedRoleID && !ignore) {
        await fetchRoleAccess(selectedRoleID);
      }
    };
    void loadAccess();
    return () => {
      ignore = true;
    };
  }, [selectedRoleID, fetchRoleAccess]);

  // Unique Modules
  const availableModules = useMemo(() => {
    const set = new Set<string>();
    menuAccessList.forEach((m) => {
      if (m.ModuleName) set.add(m.ModuleName);
    });
    return Array.from(set).sort();
  }, [menuAccessList]);

  // Filtered lists
  const { availableList, assignedList } = useMemo(() => {
    const term = searchTerm.toLowerCase().trim();

    // Performs matches for this feature.
    const matches = (item: MenuAccessItem) => {
      if (moduleFilter !== "ALL" && item.ModuleName !== moduleFilter) {
        return false;
      }
      if (!term) return true;
      return (
        item.FunctionName.toLowerCase().includes(term) ||
        item.ModuleName.toLowerCase().includes(term) ||
        String(item.AccessID).includes(term) ||
        (item.NavigationURL && item.NavigationURL.toLowerCase().includes(term))
      );
    };

    const available = menuAccessList.filter((item) => item.IsActive === 0 && matches(item));
    const assigned = menuAccessList.filter((item) => item.IsActive === 1 && matches(item));

    return { availableList: available, assignedList: assigned };
  }, [menuAccessList, searchTerm, moduleFilter]);

  // Bulk Grant
  const handleBulkGrant = async () => {
    if (selectedAvailableIds.size === 0) return;
    setProcessing(true);
    const ids = Array.from(selectedAvailableIds);

    // Dependency check: if any report category/export function (3101-3114) is selected and portal 3002 is not assigned
    const isPortalAssigned = menuAccessList.some(
      (m) => m.AccessID === 3002 && m.IsActive === 1 && m.RoleID === selectedRoleID
    );
    const hasReportFunction = ids.some((id) => id >= 3101 && id <= 3114);
    let autoIncludedPortal = false;
    if (hasReportFunction && !isPortalAssigned && !ids.includes(3002)) {
      ids.push(3002);
      autoIncludedPortal = true;
    }

    try {
      const promises = ids.map((menuID) =>
        fetch(`${getApiBaseUrl()}/api/Admin/GrantOrRevokeRoleWiseMenuAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({ roleID: selectedRoleID, menuID, isActive: 1 }),
        })
      );
      await Promise.all(promises);
      const grantIdSet = new Set(ids);
      setMenuAccessList((prev) =>
        prev.map((item) =>
          grantIdSet.has(item.AccessID) && item.RoleID === selectedRoleID
            ? { ...item, IsActive: 1 }
            : item
        )
      );
      await refreshPermissions();
      setSelectedAvailableIds(new Set());
      const note = autoIncludedPortal
        ? " (Reports Portal 3002 was automatically included as a required prerequisite)"
        : "";
      setMessage({ text: `Granted ${ids.length} function(s)${note}.`, type: "success" });
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to grant permissions."), type: "error" });
    } finally {
      setProcessing(false);
    }
  };

  // Bulk Revoke
  const handleBulkRevoke = async () => {
    if (selectedAssignedIds.size === 0) return;
    setProcessing(true);
    const ids = Array.from(selectedAssignedIds);
    try {
      const promises = ids.map((menuID) =>
        fetch(`${getApiBaseUrl()}/api/Admin/GrantOrRevokeRoleWiseMenuAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({ roleID: selectedRoleID, menuID, isActive: 0 }),
        })
      );
      await Promise.all(promises);
      setMenuAccessList((prev) =>
        prev.map((item) =>
          selectedAssignedIds.has(item.AccessID) && item.RoleID === selectedRoleID
            ? { ...item, IsActive: 0 }
            : item
        )
      );
      await refreshPermissions();
      setSelectedAssignedIds(new Set());

      let note = "";
      if (ids.includes(3002)) {
        const remainingReportCategories = menuAccessList.some(
          (m) =>
            m.AccessID >= 3101 &&
            m.AccessID <= 3114 &&
            m.IsActive === 1 &&
            m.RoleID === selectedRoleID &&
            !ids.includes(m.AccessID)
        );
        if (remainingReportCategories) {
          note = " Warning: Revoking Reports Portal (3002) renders report categories inaccessible to this role.";
        }
      }

      setMessage({ text: `Revoked ${ids.length} function(s).${note}`, type: "success" });
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to revoke permissions."), type: "error" });
    } finally {
      setProcessing(false);
    }
  };

  // Single Item Action
  const handleToggleSingle = async (item: MenuAccessItem, grant: boolean) => {
    setProcessing(true);
    const nextStatus = grant ? 1 : 0;
    try {
      const isReportFunction = item.AccessID >= 3101 && item.AccessID <= 3114;
      const isPortalAssigned = menuAccessList.some(
        (m) => m.AccessID === 3002 && m.IsActive === 1 && m.RoleID === selectedRoleID
      );
      let autoGrantedPortal = false;

      // If granting a report category/export and portal is not yet assigned, also grant 3002
      if (grant && isReportFunction && !isPortalAssigned) {
        await fetch(`${getApiBaseUrl()}/api/Admin/GrantOrRevokeRoleWiseMenuAccess`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            roleID: selectedRoleID,
            menuID: 3002,
            isActive: 1,
          }),
        });
        autoGrantedPortal = true;
      }

      const res = await fetch(`${getApiBaseUrl()}/api/Admin/GrantOrRevokeRoleWiseMenuAccess`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          roleID: selectedRoleID,
          menuID: item.AccessID,
          isActive: nextStatus,
        }),
      });

      const data = await res.json();
      if (res.ok) {
        setMenuAccessList((prev) =>
          prev.map((m) => {
            if (m.RoleID === selectedRoleID) {
              if (m.AccessID === item.AccessID) return { ...m, IsActive: nextStatus };
              if (autoGrantedPortal && m.AccessID === 3002) return { ...m, IsActive: 1 };
            }
            return m;
          })
        );
        await refreshPermissions();

        let msg = `Function "${item.FunctionName}" ${grant ? "granted" : "revoked"} successfully.`;
        if (autoGrantedPortal) {
          msg += " Reports Portal (3002) was also automatically granted as a prerequisite.";
        } else if (!grant && item.AccessID === 3002) {
          const hasCategories = menuAccessList.some(
            (m) => m.AccessID >= 3101 && m.AccessID <= 3114 && m.IsActive === 1 && m.RoleID === selectedRoleID
          );
          if (hasCategories) {
            msg += " Notice: Without Reports Portal (3002), report categories assigned to this role will be inaccessible.";
          }
        }
        setMessage({ text: msg, type: "success" });
      } else {
        setMessage({ text: normalizeApiError(data, "Failed to update permission."), type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Operation failed."), type: "error" });
    } finally {
      setProcessing(false);
    }
  };

  const selectedRole = roles.find((r) => r.RoleID === selectedRoleID);
  const totalFunctions = menuAccessList.length;
  const assignedCount = menuAccessList.filter((m) => m.IsActive === 1).length;
  const availableCount = totalFunctions - assignedCount;

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.ROLE_ACCESS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<ShieldCheck className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "Roles & Functions"]}
          pageTitle="Rolewise Functions"
          description="Grant or revoke function access for roles"
          onRefresh={() => fetchRoleAccess(selectedRoleID)}
          isRefreshing={loading || processing}
        />

        {/* Top Stat Summary Bar */}
        <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 bg-white rounded-lg border border-slate-200 p-2 shadow-2xs text-xs">
          <div className="px-2.5 py-1.5 rounded-md bg-slate-50 border border-slate-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Total Functions</span>
            <span className="font-bold text-sm text-blue-600">{totalFunctions}</span>
          </div>
          <div className="px-2.5 py-1.5 rounded-md bg-emerald-50/60 border border-emerald-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Assigned</span>
            <span className="font-bold text-sm text-emerald-600">{assignedCount}</span>
          </div>
          <div className="px-2.5 py-1.5 rounded-md bg-blue-50/60 border border-blue-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Available</span>
            <span className="font-bold text-sm text-blue-700">{availableCount}</span>
          </div>
          <div className="px-2.5 py-1.5 rounded-md bg-purple-50/60 border border-purple-100 flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">Active Role</span>
            <span className="font-bold text-xs text-purple-700 truncate max-w-[120px]" title={selectedRole?.RoleName}>
              {selectedRole?.RoleName || "—"}
            </span>
          </div>
        </div>

        {/* Filter & Search Toolbar */}
        <div className="bg-white rounded-lg border border-slate-200 p-2.5 shadow-2xs space-y-2 text-xs">
          <div className="grid grid-cols-1 md:grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">Select Role</label>
              <select
                value={selectedRoleID}
                onChange={(e) => {
                  const newId = Number(e.target.value);
                  setSelectedRoleID(newId);
                  setSelectedAvailableIds(new Set());
                  setSelectedAssignedIds(new Set());
                }}
                className="w-full h-8 px-2.5 border border-slate-300 rounded-md text-xs font-medium bg-white text-slate-800 outline-none focus:border-blue-500 cursor-pointer"
              >
                {roles.map((r, i) => (
                  <option key={r.RoleID != null ? `role-opt-${r.RoleID}` : `role-opt-index-${i}`} value={r.RoleID}>
                    {r.RoleName}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">Filter by Module</label>
              <select
                value={moduleFilter}
                onChange={(e) => setModuleFilter(e.target.value)}
                className="w-full h-8 px-2.5 border border-slate-300 rounded-md text-xs bg-white text-slate-800 outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Modules</option>
                {availableModules.map((m) => (
                  <option key={`module-opt-${m}`} value={m}>
                    {m}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">Search Function</label>
              <div className="relative">
                <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400 pointer-events-none" />
                <input
                  type="text"
                  placeholder="Search by ID, name, URL..."
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                  className="w-full h-8 pl-8 pr-2.5 border border-slate-300 rounded-md text-xs outline-none focus:border-blue-500"
                />
              </div>
            </div>
          </div>

          <div className="flex items-center gap-1.5 flex-wrap pt-2 border-t border-slate-100 text-[11px]">
            <span className="px-2 py-0.5 rounded-full bg-slate-100 text-slate-700 border border-slate-200">
              Role: <strong className="text-slate-900">{selectedRole?.RoleName}</strong>
            </span>
            <span className="px-2 py-0.5 rounded-full bg-slate-100 text-slate-700 border border-slate-200">
              Module: <strong className="text-slate-900">{moduleFilter === "ALL" ? "All Modules" : moduleFilter}</strong>
            </span>
            <span className="px-2 py-0.5 rounded-full bg-blue-50 text-blue-700 border border-blue-200 font-semibold">
              Available: {availableList.length}
            </span>
            <span className="px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-700 border border-emerald-200 font-semibold">
              Assigned: {assignedList.length}
            </span>
          </div>
        </div>


        {/* Dual-Pane Available vs Assigned Tables */}
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-3 items-start">
          {/* LEFT PANE: Available Functions */}
          <div className="bg-white rounded-lg border border-slate-200 shadow-2xs overflow-hidden flex flex-col">
            <div className="bg-slate-50/90 px-3 py-2 border-b border-slate-200 flex items-center justify-between">
              <div>
                <h3 className="font-semibold text-xs text-slate-900">Available Functions</h3>
                <p className="text-[10px] text-slate-500">Not yet granted to &quot;{selectedRole?.RoleName}&quot;.</p>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="px-2 py-0.5 rounded-full bg-blue-100 text-blue-700 text-[10px] font-bold">
                  {availableList.length} Available
                </span>
                {selectedAvailableIds.size > 0 && (
                  <button
                    onClick={handleBulkGrant}
                    disabled={processing}
                    className="flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-emerald-600 hover:bg-emerald-700 text-white shadow-2xs transition-all cursor-pointer"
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
                        checked={availableList.length > 0 && selectedAvailableIds.size === availableList.length}
                        onChange={(e) => {
                          if (e.target.checked) {
                            setSelectedAvailableIds(new Set(availableList.map((i) => i.AccessID)));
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
                  ) : availableList.length === 0 ? (
                    <tr>
                      <td colSpan={4} className="py-8 text-center text-slate-400">
                        No available functions to grant.
                      </td>
                    </tr>
                  ) : (
                    availableList.map((item, i) => {
                      const isChecked = selectedAvailableIds.has(item.AccessID);
                      return (
                        <tr
                          key={item.AccessID != null ? `avail-${item.AccessID}` : `avail-index-${i}`}
                          className={`hover:bg-slate-50 transition-colors ${isChecked ? "bg-blue-50/40" : ""}`}
                        >
                          <td className="py-1 px-2 text-center">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => {
                                const isReportFunction = item.AccessID >= 3101 && item.AccessID <= 3114;
                                const isPortalAlreadyAssigned = menuAccessList.some(
                                  (m) => m.AccessID === 3002 && m.IsActive === 1 && m.RoleID === selectedRoleID
                                );

                                if (item.AccessID === 3002 && isChecked) {
                                  // Attempting to deselect portal while report functions are selected
                                  const hasSelectedReportFunctions = Array.from(selectedAvailableIds).some(
                                    (id) => id >= 3101 && id <= 3114
                                  );
                                  if (hasSelectedReportFunctions) {
                                    setMessage({
                                      text: "Reports Portal (3002) is required while report category or export functions are selected.",
                                      type: "error",
                                    });
                                    return;
                                  }
                                }

                                setSelectedAvailableIds((prev) => {
                                  const next = new Set(prev);
                                  if (next.has(item.AccessID)) {
                                    next.delete(item.AccessID);
                                  } else {
                                    next.add(item.AccessID);
                                    if (isReportFunction && !isPortalAlreadyAssigned) {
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
                              {item.ModuleName}
                            </span>
                          </td>
                          <td className="py-1 px-2">
                            <div className="font-semibold text-slate-900 leading-tight">{item.FunctionName}</div>
                            {item.NavigationURL && (
                              <div className="text-[10px] text-slate-400 font-mono truncate max-w-xs">{item.NavigationURL}</div>
                            )}
                          </td>
                          <td className="py-1 px-2 text-right whitespace-nowrap">
                            <button
                              onClick={() => handleToggleSingle(item, true)}
                              disabled={processing}
                              className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-emerald-600 hover:bg-emerald-700 text-white shadow-2xs transition-all cursor-pointer"
                            >
                              <Plus className="w-2.5 h-2.5 stroke-[3]" />
                              Grant
                            </button>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {/* RIGHT PANE: Assigned Functions */}
          <div className="bg-white rounded-lg border border-slate-200 shadow-2xs overflow-hidden flex flex-col">
            <div className="bg-slate-50/90 px-3 py-2 border-b border-slate-200 flex items-center justify-between">
              <div>
                <h3 className="font-semibold text-xs text-slate-900">Assigned Functions</h3>
                <p className="text-[10px] text-slate-500">Currently granted to &quot;{selectedRole?.RoleName}&quot;.</p>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-700 text-[10px] font-bold">
                  {assignedList.length} Assigned
                </span>
                {selectedAssignedIds.size > 0 && (
                  <button
                    onClick={handleBulkRevoke}
                    disabled={processing}
                    className="flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-rose-600 hover:bg-rose-700 text-white shadow-2xs transition-all cursor-pointer"
                  >
                    <Trash2 className="w-3 h-3" />
                    Revoke Selected ({selectedAssignedIds.size})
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
                        checked={assignedList.length > 0 && selectedAssignedIds.size === assignedList.length}
                        onChange={(e) => {
                          if (e.target.checked) {
                            setSelectedAssignedIds(new Set(assignedList.map((i) => i.AccessID)));
                          } else {
                            setSelectedAssignedIds(new Set());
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
                        Loading assigned functions...
                      </td>
                    </tr>
                  ) : assignedList.length === 0 ? (
                    <tr>
                      <td colSpan={4} className="py-8 text-center text-slate-400">
                        No assigned functions found for this role.
                      </td>
                    </tr>
                  ) : (
                    assignedList.map((item, i) => {
                      const isChecked = selectedAssignedIds.has(item.AccessID);
                      return (
                        <tr
                          key={item.AccessID != null ? `asgn-${item.AccessID}` : `asgn-index-${i}`}
                          className={`hover:bg-slate-50 transition-colors ${isChecked ? "bg-rose-50/40" : ""}`}
                        >
                          <td className="py-1 px-2 text-center">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => {
                                setSelectedAssignedIds((prev) => {
                                  const next = new Set(prev);
                                  if (next.has(item.AccessID)) next.delete(item.AccessID);
                                  else next.add(item.AccessID);
                                  return next;
                                });
                              }}
                              className="w-3 h-3 rounded border-slate-300 text-rose-600 focus:ring-0 cursor-pointer"
                            />
                          </td>
                          <td className="py-1 px-2 whitespace-nowrap text-slate-600 font-medium">
                            <span className="px-1.5 py-0.5 rounded bg-slate-100 text-slate-700 text-[10.5px]">
                              {item.ModuleName}
                            </span>
                          </td>
                          <td className="py-1 px-2">
                            <div className="font-semibold text-slate-900 leading-tight">{item.FunctionName}</div>
                            {item.NavigationURL && (
                              <div className="text-[10px] text-slate-400 font-mono truncate max-w-xs">{item.NavigationURL}</div>
                            )}
                          </td>
                          <td className="py-1 px-2 text-right whitespace-nowrap">
                            <button
                              onClick={() => handleToggleSingle(item, false)}
                              disabled={processing}
                              className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[11px] font-semibold bg-rose-600 hover:bg-rose-700 text-white shadow-2xs transition-all cursor-pointer"
                            >
                              <Trash2 className="w-2.5 h-2.5" />
                              Revoke
                            </button>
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
      </PageShell>
    </AuthGuardAccess>
  );
}

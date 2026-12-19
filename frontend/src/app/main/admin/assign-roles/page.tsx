/* eslint-disable @typescript-eslint/no-explicit-any */
"use client";
// Renders the assign roles page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  UserCheck,
  UserPlus,
  Shield,
  Search,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import { getInitials } from "@/utils/auth";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import { usePermissions } from "@/Contexts/PermissionContext";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import { useAppToast } from "@/Contexts/ToastContext";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import RecordSearchDialog, { rankSearchMatches } from "@/components/dialogs/RecordSearchDialog";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import FormField from "@/components/forms/FormField";
import { normalizeApiError } from "@/utils/error";
import { formatDisplayDate } from "@/utils/datetime";

interface RoleWiseUserItem {
  RoleID: number;
  RoleName: string;
  UserID: string; // LoginID
  UserName: string;
  FullName?: string;
  DisplayName?: string;
  UserTitle?: number;
  UserTitleDescription?: string;
  Email?: string;
  ContactNumber?: string;
  IsActive: number;
  isActive: boolean;
  AddedBy?: string;
  AddedDate?: string;
  UpdatedBy?: string;
  UpdatedDate?: string;

  // Backward-compatible lowercase aliases
  roleID: number;
  roleName: string;
  userID: string;
  userName: string;
  fullName?: string;
  displayName?: string;
  userTitle?: number;
  userTitleDescription?: string;
  email?: string;
  contactNumber?: string;
  // isActive: number;
  addedBy?: string;
  addedDate?: string;
  updatedBy?: string;
  updatedDate?: string;
}

interface RoleItem {
  RoleID: number;
  RoleName: string;
  IsActive: number;
  roleID: number;
  roleName: string;
  isActive: number;
}

interface UserMasterItem {
  LoginID: string;
  UserName: string;
  FullName?: string;
  DisplayName?: string;
  TitleDescription?: string;
  Email?: string;
  IsLockedOut?: boolean;
}

// Renders the assign roles page interface and coordinates its data and user interactions.
export default function AssignRolesPage() {
  const { refreshPermissions } = usePermissions();
  const [roleWiseUsers, setRoleWiseUsers] = useState<RoleWiseUserItem[]>([]);
  const [roles, setRoles] = useState<RoleItem[]>([]);
  const [allUsers, setAllUsers] = useState<UserMasterItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectedRoleFilter, setSelectedRoleFilter] = useState<string>("ALL");
  const [searchTerm, setSearchTerm] = useState("");
  const [searchModalOpen, setSearchModalOpen] = useState(false);
  const [statusFilter, setStatusFilter] = useState("ACTIVE");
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

  // Modal states
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [saving, setSaving] = useState(false);

  // Assignment Form State
  const [form, setForm] = useState({
    roleID: 1,
    userID: "",
    isActive: 1,
  });

  // Loads the data needed for fetch data.
  const fetchData = async () => {
    setLoading(true);
    try {
      const rwuPromise = fetch(`${getApiBaseUrl()}/api/Admin/GetRoleWiseUsers`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          roleID: null,
          userID: null,
          isActive: null,
        }),
      });

      // Fetch roles and users in parallel
      const rolesPromise = fetch(`${getApiBaseUrl()}/api/Admin/GetUserRoles`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({ roleID: null, roleName: null, isActive: 1 }),
      });

      

      const usersPromise = fetch(`${getApiBaseUrl()}/api/Admin/getUserList`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({ loginID: null, userName: null, isLockedOut: null }),
      });

      const [rwuRes, rolesRes, usersRes] = await Promise.all([rwuPromise, rolesPromise, usersPromise]);


      // Normalize RoleWiseUsers data
      if (rwuRes.ok) {
        const data = await rwuRes.json();
        const raw = Array.isArray(data) ? data : [];
        const normalized: RoleWiseUserItem[] = raw.map((u: any) => ({
          RoleID: u.RoleID ?? u.roleID ?? 0,
          RoleName: u.RoleName ?? u.roleName ?? "",
          UserID: u.UserID ?? u.userID ?? "",
          UserName: u.UserName ?? u.userName ?? "",
          FullName: u.FullName ?? u.fullName ?? "",
          DisplayName: u.DisplayName ?? u.displayName ?? "",
          UserTitle: u.UserTitle ?? u.userTitle,
          UserTitleDescription: u.UserTitleDescription ?? u.userTitleDescription ?? u.TitleName ?? u.titleName ?? "",
          Email: u.Email ?? u.email ?? "",
          ContactNumber: u.ContactNumber ?? u.contactNumber ?? "",
          IsActive: u.IsActive ?? u.isActive ?? 1,
          AddedBy: u.AddedBy ?? u.addedBy ?? "",
          AddedDate: u.AddedDate ?? u.addedDate ?? "",
          UpdatedBy: u.UpdatedBy ?? u.updatedBy ?? "",
          UpdatedDate: u.UpdatedDate ?? u.updatedDate ?? "",
          roleID: u.RoleID ?? u.roleID ?? 0,
          roleName: u.RoleName ?? u.roleName ?? "",
          userID: u.UserID ?? u.userID ?? "",
          userName: u.UserName ?? u.userName ?? "",
          fullName: u.FullName ?? u.fullName ?? "",
          displayName: u.DisplayName ?? u.displayName ?? "",
          userTitle: u.UserTitle ?? u.userTitle,
          userTitleDescription: u.UserTitleDescription ?? u.userTitleDescription ?? u.TitleName ?? u.titleName ?? "",
          email: u.Email ?? u.email ?? "",
          contactNumber: u.ContactNumber ?? u.contactNumber ?? "",
          isActive: Number(u.IsActive ?? u.isActive ?? 1) === 1 || u.IsActive === true || u.isActive === true,
          addedBy: u.AddedBy ?? u.addedBy ?? "",
          addedDate: u.AddedDate ?? u.addedDate ?? "",
          updatedBy: u.UpdatedBy ?? u.updatedBy ?? "",
          updatedDate: u.UpdatedDate ?? u.updatedDate ?? "",
        }));
        setRoleWiseUsers(normalized);
      }
      if (rolesRes.ok) {
        const data = await rolesRes.json();
        const rawRoles = Array.isArray(data) ? data : [];
        const normalizedRoles: RoleItem[] = rawRoles.map((r: any) => ({
          RoleID: r.RoleID ?? r.roleID ?? 0,
          RoleName: r.RoleName ?? r.roleName ?? "",
          IsActive: r.IsActive ?? r.isActive ?? 1,
          roleID: r.RoleID ?? r.roleID ?? 0,
          roleName: r.RoleName ?? r.roleName ?? "",
          isActive: r.IsActive ?? r.isActive ?? 1,
        }));
        setRoles(normalizedRoles);
        if (normalizedRoles.length > 0 && !form.roleID) {
          setForm((prev) => ({ ...prev, roleID: normalizedRoles[0].RoleID }));
        }
      }
      if (usersRes.ok) {
        const data = await usersRes.json();
        const rawUsers: UserMasterItem[] = Array.isArray(data) ? data : [];
        const uniqueUsers = Array.from(new Map(rawUsers.map((u) => [u.LoginID, u])).values());
        setAllUsers(uniqueUsers);
        if (uniqueUsers.length > 0 && !form.userID) {
          setForm((prev) => ({ ...prev, userID: uniqueUsers[0].LoginID }));
        }
      }

      if (!rwuRes.ok || !rolesRes.ok || !usersRes.ok) {
        const failedResponse = [rwuRes, rolesRes, usersRes].find((response) => !response.ok);
        setMessage({
          text: `Failed to load assignment data${failedResponse ? ` (${failedResponse.status})` : ""}.`,
          type: "error",
        });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to load data from server."), type: "error" });
    } finally {
      setLoading(false);
    }
  };

  // Fetch data on component mount / mount means 
  // when the component is first rendered to the DOM.
  // This is a good place to fetch data that the component needs to display.


  useEffect(() => {
    const timer = window.setTimeout(() => {
      void fetchData(); // this means that the fetchData function will be called after 0 milliseconds, which is effectively immediately after the component mounts.
    }, 0);
    return () => window.clearTimeout(timer); // this means that if the component unmounts before the fetchData is called, the timer will be cleared and fetchData won't be called.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Filtered listings
  const filteredAssignments = useMemo(() => {
    return roleWiseUsers.filter((item) => {
      const term = searchTerm.toLowerCase();
      const matchesSearch =
        !term ||
        item.userName?.toLowerCase().includes(term) ||
        item.fullName?.toLowerCase().includes(term) ||
        item.roleName?.toLowerCase().includes(term) ||
        item.email?.toLowerCase().includes(term);

      const matchesRole =
        selectedRoleFilter === "ALL" || item.roleID.toString() === selectedRoleFilter;

      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "ACTIVE" && item.isActive === true) ||
        (statusFilter === "INACTIVE" && item.isActive === false);

      return matchesSearch && matchesRole && matchesStatus;
    });
  }, [roleWiseUsers, searchTerm, selectedRoleFilter, statusFilter]);




  const roleFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Roles" },
      ...roles.map((r) => ({
        value: r.roleID.toString(),
        label: r.roleName,
        keywords: [r.roleName],
      })),
    ];
  }, [roles]);

  // Opens the assign modal and prepares its data.
  const openAssignModal = () => {
    setForm({
      roleID: roles[0]?.roleID || 1,
      userID: allUsers[0]?.LoginID || "",
      isActive: 1,
    });
    setIsModalOpen(true);
  };

  // Opens the modal pre-selected for changing a specific user's active role.
  const openChangeRoleModal = (item: RoleWiseUserItem) => {
    setForm({
      roleID: item.roleID || roles[0]?.roleID || 1,
      userID: item.userID,
      isActive: 1,
    });
    setIsModalOpen(true);
  };

  // Active role currently held by the user selected in the modal (for single-active-role notice).
  const activeRoleForSelectedUser = useMemo(() => {
    if (!form.userID) return null;
    return roleWiseUsers.find((r) => r.userID === form.userID && r.isActive === true) || null;
  }, [form.userID, roleWiseUsers]);

  const modalRoleOptions: SearchableSelectOption[] = useMemo(() => {
    return roles.map((r) => ({
      value: String(r.roleID),
      label: r.roleName,
      description: `Role #${r.roleID}`,
      keywords: [r.roleName, String(r.roleID)],
    }));
  }, [roles]);

  const modalUserOptions: SearchableSelectOption[] = useMemo(() => {
    return allUsers.map((u) => ({
      value: u.LoginID,
      label: `${u.FullName || u.UserName} (@${u.UserName})`,
      description: u.Email ? u.Email : `@${u.UserName}`,
      keywords: [u.UserName, u.FullName || "", u.Email || ""],
    }));
  }, [allUsers]);

  // Handles the save assignment workflow.
  const handleSaveAssignment = async () => {
    if (!form.roleID || !form.userID) {
      setMessage({ text: "Please select both a role and a user.", type: "error" });
      return;
    }

    setSaving(true);
    setMessage(null);

    try {
      const payload = {
        action: "I",
        roleID: Number(form.roleID),
        userID: form.userID,
        isActive: form.isActive,
      };

      const res = await fetch(`${getApiBaseUrl()}/api/Admin/InsertOrUpdateRoleWiseUsers`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (res.ok) {
        setMessage({ text: data.message || "User role assignment saved successfully!", type: "success" });
        setIsModalOpen(false);
        fetchData();
        void refreshPermissions();
      } else {
        setMessage({ text: normalizeApiError(data, "Failed to save assignment."), type: "error" });
      }
    } catch (err: any) {
      setMessage({ text: normalizeApiError(err, "Error saving assignment."), type: "error" });
    } finally {
      setSaving(false);
    }
  };

  // Handles the toggle status workflow.
  const handleToggleStatus = async (item: RoleWiseUserItem) => {
    try {

      
      const newStatus = item.isActive === true ? 0 : 1; // Toggle between 1 (active) and 0 (inactive)
      const payload = {
        action: "U",
        roleID: item.roleID,
        userID: item.userID,
        isActive: newStatus,
      };

      console.log(payload)

      const res = await fetch(`${getApiBaseUrl()}/api/Admin/InsertOrUpdateRoleWiseUsers`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (res.ok) {
        setMessage({
          text: `Role assignment ${newStatus === 1 ? "activated" : "deactivated"} successfully.`,
          type: "success",
        });
        fetchData();
        void refreshPermissions();
      } else {
        setMessage({ text: normalizeApiError(data, "Failed to update status."), type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Operation failed."), type: "error" });
    }
  };

  // Defines the columns for the data table displaying role assignments.
  const columns: ColumnDef<RoleWiseUserItem>[] = [
    {
      key: "user",
      header: "Assigned User",
      render: (item) => (
        <div className="flex items-center gap-2">
          <div className="w-6 h-6 rounded-full bg-blue-600 flex items-center justify-center text-white text-[9.5px] font-bold shrink-0">
            {getInitials(item.FullName || item.fullName || item.UserName || item.userName || "")}
          </div>
          <div className="min-w-0">
            <p className="font-semibold text-slate-800 truncate leading-tight">
              {item.userTitleDescription ? `${item.userTitleDescription} ` : ""}
              {item.fullName || item.userName}
            </p>
            <p className="text-[10px] text-slate-400">
              @{item.userName} 
            </p>
          </div>
        </div>
      ),
    },
    {
      key: "role",
      header: "Assigned Role",
      render: (item) => (
        <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded-full text-[11px] font-medium bg-blue-50 text-blue-700 border border-blue-200">
          <Shield className="w-3 h-3 text-blue-600" />
          <span>{item.roleName}</span>
        </span>
      ),
    },
    {
      key: "contact",
      header: "Contact Details",
      render: (item) => (
        <div>
          <div className="leading-tight text-slate-700">{item.email || "—"}</div>
          <div className="text-slate-400 text-[10px]">{item.contactNumber || "—"}</div>
        </div>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (item) => <StatusBadge status={item.isActive === true} />,
    },
    {
      key: "assignedDate",
      header: "Assigned Date",
      render: (item) => (
        <div className="text-slate-400">
          <div>{formatDisplayDate(item.addedDate)}</div>
          {item.addedBy && <div className="text-[10px]">By: {item.addedBy}</div>}
        </div>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (item) => (
        <div className="inline-flex items-center gap-1.5">
          <button
            type="button"
            onClick={() => openChangeRoleModal(item)}
            className="px-2 py-0.5 text-[11px] font-medium rounded border border-blue-200 text-blue-600 hover:bg-blue-50 transition-colors cursor-pointer"
          >
            Change Role
          </button>
          <button
            type="button"
            onClick={() => handleToggleStatus(item)}
            className={`px-2 py-0.5 text-[11px] font-medium rounded border transition-colors cursor-pointer ${
              item.isActive === true
                ? "border-rose-200 text-rose-600 hover:bg-rose-50"
                : "border-emerald-200 text-emerald-600 hover:bg-emerald-50"
            }`}
          >
            {item.isActive === true ? "Deactivate" : "Activate"}
          </button>
        </div>
      ),
    },
  ];
// Renders the assign roles page interface and coordinates its data and user interactions.
  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.ASSIGN_ROLES}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page title, navigation context, refresh status, and assign-user action. */}
        <DarkPageHeader
          icon={<UserCheck className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "Roles & Functions"]}
          pageTitle="Assign User Roles"
          description="Map user accounts to defined system roles to delegate administrative responsibilities"
          onRefresh={fetchData}
          isRefreshing={loading}
          actions={
            <button
              onClick={openAssignModal}
              className="flex items-center gap-1.5 px-2.5 py-1 bg-blue-600 hover:bg-blue-500 text-white text-[11px] font-semibold rounded-md shadow-xs transition-colors cursor-pointer"
            >
              <UserPlus className="w-3.5 h-3.5" />
              <span>Assign User</span>
            </button>
          }
        />


        {/* Lets administrators search assignments and narrow results by role or status. */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          onSearchSubmit={() => setSearchModalOpen(true)}
          searchPlaceholder="Search by username, full name, role or email..."
          count={{ current: filteredAssignments.length, total: roleWiseUsers.length }}
          countLabel="assignments"
          filters={
            <div className="flex flex-wrap items-center gap-2">
              <PrimaryButton
                type="button"
                size="sm"
                onClick={() => setSearchModalOpen(true)}
              >
                <Search className="w-3.5 h-3.5 mr-1" />
                <span>Search</span>
              </PrimaryButton>
              {searchTerm.trim() && (
                <SecondaryButton
                  type="button"
                  size="sm"
                  onClick={() => setSearchTerm("")}
                >
                  Clear
                </SecondaryButton>
              )}
              <div className="w-[180px]">
                <SmartSelect
                  mode="auto"
                  options={roleFilterOptions}
                  value={selectedRoleFilter}
                  onValueChange={(val) => setSelectedRoleFilter(val || "ALL")}
                  placeholder="All Roles"
                  searchPlaceholder="Search roles..."
                  clearable={false}
                  ariaLabel="Filter by Role"
                />
              </div>

              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="h-8 px-2 text-xs bg-white text-slate-700 border border-slate-200 rounded-md outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Status</option>
                <option value="ACTIVE">Active</option>
                <option value="INACTIVE">Inactive</option>
              </select>
            </div>
          }
        />

        {/* Assignments Data Table */}
        <DataTable
          columns={columns}
          data={filteredAssignments}
          rowKey={(item, idx) =>
            `role-user-${item.roleID ?? "r"}-${item.userID ?? idx}-${idx}`
          }
          isLoading={loading}
          emptyTitle="No role assignments found"
          emptyDescription="Try adjusting your filters or assign a user to a role."
        />

        {/* Assign / Change User Role Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title="Assign or Change User Role"
          description="Each user holds one active primary role at a time. Assigning a new active role replaces any previous active role."
          onSubmit={handleSaveAssignment}
          isSubmitting={saving}
          submitLabel="Save Assignment"
          maxWidth="max-w-md"
        >
          <div className="space-y-3">
            {form.isActive === 1 &&
              activeRoleForSelectedUser &&
              activeRoleForSelectedUser.roleID !== Number(form.roleID) && (
                <div className="rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-800">
                  This user currently holds <strong>{activeRoleForSelectedUser.roleName}</strong>. Saving will switch their active role and require them to sign in again.
                </div>
              )}
            <FormField label="Select Role" required>
              <SmartSelect
                mode="auto"
                options={modalRoleOptions}
                value={form.roleID ? String(form.roleID) : ""}
                onValueChange={(val) => setForm({ ...form, roleID: val ? Number(val) : 0 })}
                placeholder="Select Role..."
                searchPlaceholder="Search roles..."
                clearable={false}
                ariaLabel="Select Role"
              />
            </FormField>

            <FormField label="Select User" required>
              <SmartSelect
                mode="auto"
                options={modalUserOptions}
                value={form.userID || ""}
                onValueChange={(val) => setForm({ ...form, userID: val || "" })}
                placeholder="Select User..."
                searchPlaceholder="Search users..."
                clearable={false}
                ariaLabel="Select User"
              />
            </FormField>

            <FormField label="Status">
              <select
                value={form.isActive}
                onChange={(e) => setForm({ ...form, isActive: Number(e.target.value) })}
                className="w-full h-8 px-2 text-xs bg-white text-slate-800 border border-slate-300 rounded-md outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value={1}>Active</option>
                <option value={0}>Inactive</option>
              </select>
            </FormField>
          </div>
        </FormDialog>

        {/* Provides an expanded search interface for locating records. */}
        <RecordSearchDialog<RoleWiseUserItem>
          open={searchModalOpen}
          onOpenChange={setSearchModalOpen}
          title="Role Assignment Search"
          subtitle="Search and select a user role assignment"
          placeholder="Search by username, full name, role, or email..."
          readyDescription="Enter a username, full name, role, or email to start searching."
          itemLabel="assignments"
          initialQuery={searchTerm.trim()}
          onSearch={async (q) =>
            rankSearchMatches(
              roleWiseUsers,
              q,
              (item) => [
                item.userName || item.UserName,
                item.displayName || item.DisplayName,
                item.fullName || item.FullName,
                item.roleName || item.RoleName,
                item.email || item.Email,
                item.contactNumber || item.ContactNumber,
              ],
              10
            )
          }
          getKey={(item, idx) => `role-search-${item.roleID ?? "r"}-${item.userID ?? idx}-${idx}`}
          getTitle={(item) => item.displayName || item.DisplayName || item.fullName || item.FullName || item.userName || item.UserName}
          getCode={(item) => `@${item.userName || item.UserName} · ${item.roleName || item.RoleName}`}
          getSubtitle={(item) => [item.email || item.Email, item.contactNumber || item.ContactNumber].filter(Boolean).join(" • ") || "No contact details"}
          getStatus={(item) => ({
            status: Boolean(item.isActive ?? item.IsActive) ? "success" : "neutral",
            label: Boolean(item.isActive ?? item.IsActive) ? "Active" : "Inactive",
          })}
          onSelect={(item) => {
            setSearchTerm(item.userName || item.UserName || "");
          }}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

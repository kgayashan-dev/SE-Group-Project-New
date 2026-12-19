/* eslint-disable @typescript-eslint/no-explicit-any */
"use client";
// Renders the roles page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  Shield,
  Plus,
  Edit2,
  Users,
  Key,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import { useAppToast } from "@/Contexts/ToastContext";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import { normalizeApiError } from "@/utils/error";
import { formatDisplayDate } from "@/utils/datetime";
import { PrimaryButton } from "@/components/ui/button";

interface RoleItem {
  roleID: number;
  RoleID: number;
  roleName: string;
  CreatedDate: string;
  RoleName: string;
  isActive: number;
  IsActive: boolean;
  createdDate?: string;
  createdBy?: string;
  updatedDate?: string;
  updatedBy?: string;
  userCount?: number;
  permissionCount?: number;
}

// Renders the roles management page interface and coordinates its data and user interactions.
export default function RolesManagementPage() {
  const [roles, setRoles] = useState<RoleItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [searchTerm, setSearchTerm] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");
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
  const [modalMode, setModalMode] = useState<"I" | "U">("I");
  const [saving, setSaving] = useState(false);

  // Form state
  const [form, setForm] = useState({
    roleID: 0,
    roleName: "",
    isActive: 1,
  });
  // Loads the data needed for fetch roles.
  const fetchRoles = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Admin/GetUserRoles`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          roleID: null,
          roleName: null,
          isActive: null,
        }),
      });


      if (res.ok) {
        const data = await res.json();

      // console.log(res, 'res');

        setRoles(Array.isArray(data) ? data : []);
      } else {
        const err = await res.json();
        setMessage({ text: normalizeApiError(err, "Failed to load roles."), type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to connect to backend API."), type: "error" });
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    const controller = new AbortController();

    // Loads the data needed for load roles.
    const loadRoles = async () => {
      try {
        const res = await fetch(`${getApiBaseUrl()}/api/Admin/GetUserRoles`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          signal: controller.signal,
          body: JSON.stringify({ roleID: null, roleName: null, isActive: null }),
        });

        if (res.ok) {
          const data = await res.json();

          // IsActive = true 

          console.log(data, 'data');
          setRoles(Array.isArray(data) ? data : []);
        } else {
          const err = await res.json();
          setMessage({ text: normalizeApiError(err, "Failed to load roles."), type: "error" });
        }
      } catch (err) {
        if (!controller.signal.aborted) {
          setMessage({ text: normalizeApiError(err, "Failed to connect to backend API."), type: "error" });
        }
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    };

    loadRoles();
    return () => controller.abort();
  }, []);

  // Filtered roles
  const filteredRoles = useMemo(() => {
    return roles.filter((r) => {
      const term = searchTerm.toLowerCase();
      const roleName = r.RoleName || r.roleName || "";
      const matchesSearch = !term || roleName.toLowerCase().includes(term);
      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "ACTIVE" && r.isActive === 1) ||
        (statusFilter === "INACTIVE" && r.isActive === 0);
      return matchesSearch && matchesStatus;
    });
  }, [roles, searchTerm, statusFilter]);

  // Opens the create modal and prepares its data.
  const openCreateModal = () => {
    setModalMode("I");
    setForm({
      roleID: 0,
      roleName: "",
      isActive: 1,
    });
    setIsModalOpen(true);
  };

  // Opens the edit modal and prepares its data.
  const openEditModal = (role: RoleItem) => {
    setModalMode("U");
    setForm({
      roleID: role.RoleID || role.roleID || 0,
      roleName: role.RoleName || role.roleName || "",
      isActive: role.isActive,
    });
    setIsModalOpen(true);
  };

  // Handles the save workflow.
  const handleSave = async () => {
    if (!form.roleName.trim()) {
      setMessage({ text: "Role name cannot be empty.", type: "error" });
      return;
    }

    setSaving(true);
    setMessage(null);

    try {
      const payload = {
        action: modalMode,
        roleID: modalMode === "U" ? form.roleID : null,
        roleName: form.roleName.trim(),
        isActive: form.isActive,
      };

      // console.log(payload,"Payload")

      const res = await fetch(`${getApiBaseUrl()}/api/Admin/InsertOrUpdateUserRoles`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });
      const data = await res.json();
      if (res.ok) {
        setMessage({ text: data.message || "User role saved successfully!", type: "success" });
        setIsModalOpen(false);
        fetchRoles();
      } else {
        setMessage({ text: normalizeApiError(data, "Failed to save user role."), type: "error" });
      }
    } catch (err: any) {
      setMessage({ text: normalizeApiError(err, "Error saving role."), type: "error" });
    } finally {
      setSaving(false);
    }
  };

  const columns: ColumnDef<RoleItem>[] = [
    // {
    //   key: "roleID",
    //   header: "Role ID",
    //   width: "90px",
    //   render: (r) => <span className="font-mono text-[11px] font-bold text-slate-600">#{r.roleID}</span>,
    // },
    {
      key: "roleName",
      header: "Role Name",
      render: (r) => (
        <div>
          <div className="font-semibold text-slate-800 leading-tight">{r.RoleName || r.roleName}</div>
          {r.createdBy && (
            <div className="text-[10px] text-slate-400">Created by: {r.createdBy}</div>
          )}
        </div>
      ),
    },
    {
      key: "userCount",
      header: "Assigned Users",
      render: (r) => (
        <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded-full text-[11px] font-medium bg-blue-50 text-blue-700 border border-blue-100">
          <Users className="w-3 h-3" />
          <span>{r.userCount ?? 0} Users</span>
        </span>
      ),
    },
    {
      key: "permissionCount",
      header: "Active Permissions",
      render: (r) => (
        <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded-full text-[11px] font-medium bg-purple-50 text-purple-700 border border-purple-100">
          <Key className="w-3 h-3" />
          <span>{r.permissionCount ?? 0} Functions</span>
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (r) => <StatusBadge status={r.IsActive === true} />,
    },
    {
      key: "createdDate",
      header: "Created Date",
      render: (r) => (
        <span className="text-slate-400">
          {formatDisplayDate(r.CreatedDate)}
        </span>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (r) => (
        <button
          onClick={() => openEditModal(r)}
          className="p-1 text-slate-500 hover:text-blue-600 hover:bg-slate-100 rounded transition-colors"
          title="Edit Role"
        >
          <Edit2 className="w-3.5 h-3.5" />
        </button>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.CREATE_ROLES}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<Shield className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "Roles & Functions"]}
          pageTitle="User Roles Management"
          description="Define system roles to manage user authorization levels across the application"
          onRefresh={fetchRoles}
          isRefreshing={loading}
          actions={
            <PrimaryButton size="xs" onClick={openCreateModal}>
              <Plus />
              <span>Create Role</span>
            </PrimaryButton>
          }
        />


        {/* Search & Filter Toolbar */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          searchPlaceholder="Search roles by name..."
          count={{ current: filteredRoles.length, total: roles.length }}
          countLabel="roles"
          filters={
            <select
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              className="h-8 px-2 text-xs bg-white text-slate-700 border border-slate-200 rounded-md outline-none focus:border-blue-500 cursor-pointer"
            >
              <option value="ALL">All Status</option>
              <option value="ACTIVE">Active</option>
              <option value="INACTIVE">Inactive</option>
            </select>
          }
        />

        {/* Roles Data Table */}
        <DataTable
          columns={columns}
          data={filteredRoles}
          rowKey={(r, idx) => (r.roleID != null ? `role-${r.roleID}` : `role-idx-${idx}`)}
          isLoading={loading}
          emptyTitle="No roles found"
          emptyDescription="Try adjusting your search criteria."
        />

        {/* Create / Edit Role Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={modalMode === "I" ? "Create New User Role" : `Edit Role #${form.roleID}`}
          description={
            modalMode === "I"
              ? "Specify the name and status for the new application role."
              : "Update role details or change active status."
          }
          onSubmit={handleSave}
          isSubmitting={saving}
          submitLabel={modalMode === "I" ? "Create Role" : "Update Role"}
          maxWidth="max-w-md"
        >
          <div className="space-y-3">
            <FormField label="Role Name" required>
              <TextInput
                required
                placeholder="e.g. Finance Auditor"
                value={form.roleName}
                onChange={(e) => setForm({ ...form, roleName: e.target.value })}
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
      </PageShell>
    </AuthGuardAccess>
  );
}

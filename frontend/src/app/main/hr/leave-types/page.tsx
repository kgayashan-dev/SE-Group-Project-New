"use client";
// Renders the leave types page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  CalendarRange,
  Plus,
  Edit2,
  Power,
  FileText,
  Clock,
  FileCheck2,
  Calendar,
  CheckCircle2,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import PageToolbar from "@/components/layout/PageToolbar";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import NumberInput from "@/components/forms/NumberInput";
import TextArea from "@/components/forms/TextArea";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatQuantity, formatDays } from "@/utils/formatters";

export interface LeaveType {
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  defaultDays: number;
  isPaid: boolean;
  requiresDocument: boolean;
  allowHalfDay: boolean;
  allowCarryForward: boolean;
  carryForwardDays: number;
  description: string | null;
  isActive: boolean;
  assignedBalanceCount: number;
  createdDate: string | null;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
}

export interface LeaveTypeFormData {
  action: "I" | "U";
  leaveTypeId: number | null;
  leaveTypeCode: string;
  leaveTypeName: string;
  defaultDays: number;
  isPaid: boolean;
  requiresDocument: boolean;
  allowHalfDay: boolean;
  allowCarryForward: boolean;
  carryForwardDays: number;
  description: string;
  isActive: boolean;
}

// Converts data through normalize leave type into the expected format.
function normalizeLeaveType(raw: Record<string, unknown>): LeaveType {
  const rawId =
    raw.LeaveTypeID !== undefined && raw.LeaveTypeID !== null
      ? raw.LeaveTypeID
      : raw.leaveTypeID !== undefined && raw.leaveTypeID !== null
      ? raw.leaveTypeID
      : raw.LeaveTypeId !== undefined && raw.LeaveTypeId !== null
      ? raw.LeaveTypeId
      : raw.leaveTypeId !== undefined && raw.leaveTypeId !== null
      ? raw.leaveTypeId
      : raw.Id !== undefined && raw.Id !== null
      ? raw.Id
      : raw.id !== undefined && raw.id !== null
      ? raw.id
      : 0;

  const defaultDays = Number(raw.DefaultDays ?? raw.defaultDays ?? 0);
  const carryDays = Number(raw.CarryForwardDays ?? raw.carryForwardDays ?? 0);
  const allowCarry =
    raw.AllowCarryForward !== undefined && raw.AllowCarryForward !== null
      ? Boolean(raw.AllowCarryForward)
      : raw.allowCarryForward !== undefined && raw.allowCarryForward !== null
      ? Boolean(raw.allowCarryForward)
      : carryDays > 0;

  return {
    leaveTypeID: Number(rawId),
    leaveTypeCode: String(raw.LeaveTypeCode ?? raw.leaveTypeCode ?? ""),
    leaveTypeName: String(raw.LeaveTypeName ?? raw.leaveTypeName ?? ""),
    defaultDays,
    isPaid: Boolean(raw.IsPaid ?? raw.isPaid ?? true),
    requiresDocument: Boolean(raw.RequiresDocument ?? raw.requiresDocument ?? false),
    allowHalfDay: Boolean(raw.AllowHalfDay ?? raw.allowHalfDay ?? true),
    allowCarryForward: allowCarry,
    carryForwardDays: carryDays,
    description: (raw.Description ?? raw.description ?? null) as string | null,
    isActive: Boolean(raw.IsActive ?? raw.isActive ?? true),
    assignedBalanceCount: Number(raw.AssignedBalanceCount ?? raw.assignedBalanceCount ?? 0),
    createdDate: (raw.CreatedDate ?? raw.createdDate ?? null) as string | null,
    createdBy: (raw.CreatedBy ?? raw.createdBy ?? null) as string | null,
    updatedDate: (raw.UpdatedDate ?? raw.updatedDate ?? null) as string | null,
    updatedBy: (raw.UpdatedBy ?? raw.updatedBy ?? null) as string | null,
  };
}

// Renders the leave type management page interface and coordinates its data and user interactions.
export default function LeaveTypeManagementPage() {
  const [leaveTypes, setLeaveTypes] = useState<LeaveType[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const toast = useAppToast();
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [statusFilter, setStatusFilter] = useState<string>("ALL");
  const [paidFilter, setPaidFilter] = useState<string>("ALL");

  const setMessage = useCallback((msg: { text: string; type: "success" | "error" } | null) => {
    if (!msg) return;
    if (msg.type === "success") {
      toast.success(msg.text);
    } else {
      toast.error(msg.text);
    }
  }, [toast]);

  // Form modal state
  const [isModalOpen, setIsModalOpen] = useState<boolean>(false);
  const [saving, setSaving] = useState<boolean>(false);
  const [formData, setFormData] = useState<LeaveTypeFormData>({
    action: "I",
    leaveTypeId: null,
    leaveTypeCode: "",
    leaveTypeName: "",
    defaultDays: 14,
    isPaid: true,
    requiresDocument: false,
    allowHalfDay: true,
    allowCarryForward: false,
    carryForwardDays: 0,
    description: "",
    isActive: true,
  });

  // Status toggle confirmation modal state
  const [deactivateTarget, setDeactivateTarget] = useState<LeaveType | null>(null);
  const [updatingStatus, setUpdatingStatus] = useState<boolean>(false);

  const [loadKey, setLoadKey] = useState(0);

  // Fetch leave types
  useEffect(() => {
    let active = true;
    // Loads the data needed for load.
    const load = async () => {
      try {
        const res = await fetch(`${getApiBaseUrl()}/api/LeaveType/GetLeaveTypeList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            leaveTypeId: null,
            leaveTypeCode: null,
            leaveTypeName: null,
            isActive: null,
            searchText: null,
          }),
        });

        if (!res.ok) {
          throw new Error("Failed to load leave types");
        }

        const data = await res.json();
        if (active) {
          if (Array.isArray(data)) {
            setLeaveTypes(data.map((item: Record<string, unknown>) => normalizeLeaveType(item)));
          } else {
            setLeaveTypes([]);
          }
        }
      } catch (err: unknown) {
        if (active) {
          setMessage({ text: normalizeApiError(err, "Error connecting to server"), type: "error" });
        }
      } finally {
        if (active) {
          setLoading(false);
        }
      }
    };

    load();
    return () => {
      active = false;
    };
  }, [loadKey]);

  // Performs reload leave types for this feature.
  const reloadLeaveTypes = () => {
    setLoading(true);
    setLoadKey((k) => k + 1);
  };

  // Filtered leave types
  const filteredLeaveTypes = useMemo(() => {
    return leaveTypes.filter((lt) => {
      const matchesSearch =
        searchTerm === "" ||
        lt.leaveTypeName.toLowerCase().includes(searchTerm.toLowerCase()) ||
        lt.leaveTypeCode.toLowerCase().includes(searchTerm.toLowerCase()) ||
        (lt.description && lt.description.toLowerCase().includes(searchTerm.toLowerCase()));

      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "ACTIVE" && lt.isActive) ||
        (statusFilter === "INACTIVE" && !lt.isActive);

      const matchesPaid =
        paidFilter === "ALL" ||
        (paidFilter === "PAID" && lt.isPaid) ||
        (paidFilter === "UNPAID" && !lt.isPaid);

      return matchesSearch && matchesStatus && matchesPaid;
    });
  }, [leaveTypes, searchTerm, statusFilter, paidFilter]);

  // Statistics
  const stats = useMemo(() => {
    const total = leaveTypes.length;
    const active = leaveTypes.filter((t) => t.isActive).length;
    const paid = leaveTypes.filter((t) => t.isPaid).length;
    const carry = leaveTypes.filter((t) => t.allowCarryForward).length;
    return { total, active, paid, carry };
  }, [leaveTypes]);

  // Open modal for Create
  const handleOpenCreateModal = () => {
    setFormData({
      action: "I",
      leaveTypeId: null,
      leaveTypeCode: "",
      leaveTypeName: "",
      defaultDays: 14,
      isPaid: true,
      requiresDocument: false,
      allowHalfDay: true,
      allowCarryForward: false,
      carryForwardDays: 0,
      description: "",
      isActive: true,
    });
    setIsModalOpen(true);
  };

  // Open modal for Edit
  const handleOpenEditModal = (lt: LeaveType) => {
    setFormData({
      action: "U",
      leaveTypeId: lt.leaveTypeID,
      leaveTypeCode: lt.leaveTypeCode,
      leaveTypeName: lt.leaveTypeName,
      defaultDays: lt.defaultDays,
      isPaid: lt.isPaid,
      requiresDocument: lt.requiresDocument,
      allowHalfDay: lt.allowHalfDay,
      allowCarryForward: lt.allowCarryForward,
      carryForwardDays: lt.carryForwardDays,
      description: lt.description || "",
      isActive: lt.isActive,
    });
    setIsModalOpen(true);
  };

  // Handle Form Submission
  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!formData.leaveTypeCode.trim()) {
      setMessage({ text: "Leave Type Code is required.", type: "error" });
      return;
    }
    if (!formData.leaveTypeName.trim()) {
      setMessage({ text: "Leave Type Name is required.", type: "error" });
      return;
    }
    if (formData.defaultDays < 0) {
      setMessage({ text: "Default allocation cannot be negative.", type: "error" });
      return;
    }
    if (formData.allowCarryForward && formData.carryForwardDays < 0) {
      setMessage({ text: "Carry forward days cannot be negative.", type: "error" });
      return;
    }
    if (
      formData.allowCarryForward &&
      formData.defaultDays > 0 &&
      formData.carryForwardDays > formData.defaultDays
    ) {
      setMessage({
        text: "Maximum carry forward days cannot exceed the default annual allocation.",
        type: "error",
      });
      return;
    }

    setSaving(true);
    try {
      const payload = {
        action: formData.action,
        leaveTypeId: formData.leaveTypeId,
        leaveTypeCode: formData.leaveTypeCode.trim().toUpperCase(),
        leaveTypeName: formData.leaveTypeName.trim(),
        defaultDays: Number(formData.defaultDays),
        isPaid: Boolean(formData.isPaid),
        requiresDocument: Boolean(formData.requiresDocument),
        allowHalfDay: Boolean(formData.allowHalfDay),
        allowCarryForward: Boolean(formData.allowCarryForward),
        carryForwardDays: formData.allowCarryForward ? Number(formData.carryForwardDays) : 0,
        description: formData.description.trim() ? formData.description.trim() : null,
        isActive: Boolean(formData.isActive),
      };

      const res = await fetch(`${getApiBaseUrl()}/api/LeaveType/InsertOrUpdateLeaveType`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const result = await res.json();
      if (!res.ok) {
        throw new Error(result.message || "Failed to save leave type");
      }

      setMessage({
        text:
          result.message ||
          (formData.action === "I"
            ? "Leave type created successfully."
            : "Leave type updated successfully."),
        type: "success",
      });
      setIsModalOpen(false);
      reloadLeaveTypes();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "An error occurred while saving."), type: "error" });
    } finally {
      setSaving(false);
    }
  };

  // Toggle active/inactive status
  const handleToggleStatus = async (target: LeaveType) => {
    setUpdatingStatus(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/LeaveType/UpdateLeaveTypeStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          leaveTypeId: target.leaveTypeID,
          isActive: !target.isActive,
        }),
      });

      const result = await res.json();
      if (!res.ok) {
        throw new Error(result.message || "Failed to update leave type status");
      }

      setMessage({
        text:
          result.message ||
          `Leave type ${!target.isActive ? "activated" : "deactivated"} successfully.`,
        type: "success",
      });
      setDeactivateTarget(null);
      reloadLeaveTypes();
    } catch (err: unknown) {
      setMessage({ text: normalizeApiError(err, "Error updating status."), type: "error" });
    } finally {
      setUpdatingStatus(false);
    }
  };

  const columns: ColumnDef<LeaveType>[] = [
    {
      key: "leaveType",
      header: "Leave Type & Code",
      render: (lt) => (
        <div className="flex items-center gap-2">
          <div className="w-6 h-6 rounded-md bg-indigo-50 border border-indigo-100 flex items-center justify-center text-indigo-600 font-bold text-[9.5px] uppercase shrink-0">
            {lt.leaveTypeCode.slice(0, 3)}
          </div>
          <div>
            <div className="font-semibold text-slate-900 leading-tight">{lt.leaveTypeName}</div>
            <div className="text-[10px] font-mono text-indigo-600 tracking-wide">
              {lt.leaveTypeCode}
            </div>
            {lt.description && (
              <div className="text-[10px] text-slate-400 truncate max-w-xs" title={lt.description}>
                {lt.description}
              </div>
            )}
          </div>
        </div>
      ),
    },
    {
      key: "defaultDays",
      header: "Default Allocation",
      render: (lt) => (
        <div>
          <span className="font-bold text-slate-800 text-xs">
            {formatQuantity(lt.defaultDays)}
          </span>
          <span className="text-[10px] text-slate-400 ml-1">days/yr</span>
        </div>
      ),
    },
    {
      key: "entitlement",
      header: "Entitlement",
      render: (lt) =>
        lt.isPaid ? (
          <span className="inline-flex items-center px-1.5 py-0.5 rounded-full text-[10.5px] font-medium bg-emerald-50 text-emerald-800 border border-emerald-200">
            Paid
          </span>
        ) : (
          <span className="inline-flex items-center px-1.5 py-0.5 rounded-full text-[10.5px] font-medium bg-amber-50 text-amber-800 border border-amber-200">
            Unpaid
          </span>
        ),
    },
    {
      key: "halfDay",
      header: "Half-Day",
      render: (lt) =>
        lt.allowHalfDay ? (
          <span className="text-xs text-slate-700 font-medium">Allowed</span>
        ) : (
          <span className="text-xs text-slate-400">Full day only</span>
        ),
    },
    {
      key: "document",
      header: "Supporting Doc",
      render: (lt) =>
        lt.requiresDocument ? (
          <span className="inline-flex items-center gap-1 text-[10.5px] font-medium text-rose-600 bg-rose-50 px-1.5 py-0.5 rounded border border-rose-200">
            <FileText className="w-2.5 h-2.5" /> Required
          </span>
        ) : (
          <span className="text-xs text-slate-400">Not required</span>
        ),
    },
    {
      key: "carryForward",
      header: "Carry Forward",
      render: (lt) =>
        lt.allowCarryForward ? (
          <span className="inline-flex items-center font-medium text-purple-700 bg-purple-50 px-1.5 py-0.5 rounded border border-purple-200 text-[10.5px]">
            Up to {formatDays(lt.carryForwardDays, "short")}
          </span>
        ) : (
          <span className="text-xs text-slate-400">Disabled</span>
        ),
    },
    {
      key: "balances",
      header: "Assigned Balances",
      render: (lt) => (
        <span className="inline-flex items-center px-1.5 py-0.5 rounded text-[10.5px] font-medium bg-slate-100 text-slate-700 border border-slate-200">
          {lt.assignedBalanceCount} balances
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (lt) => <StatusBadge status={lt.isActive} />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (lt) => (
        <div className="flex items-center justify-end gap-1">
          <button
            type="button"
            onClick={() => handleOpenEditModal(lt)}
            className="p-1 text-slate-500 hover:text-indigo-600 hover:bg-slate-100 rounded transition"
            title="Edit Leave Type"
          >
            <Edit2 className="w-3.5 h-3.5" />
          </button>
          <button
            type="button"
            onClick={() => setDeactivateTarget(lt)}
            className={`p-1 rounded transition ${
              lt.isActive
                ? "text-slate-500 hover:text-red-600 hover:bg-red-50"
                : "text-slate-500 hover:text-green-600 hover:bg-green-50"
            }`}
            title={lt.isActive ? "Deactivate Leave Type" : "Activate Leave Type"}
          >
            <Power className="w-3.5 h-3.5" />
          </button>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.LEAVE_TYPES}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header */}
        <DarkPageHeader
          icon={<CalendarRange className="w-4 h-4 text-indigo-400" />}
          breadcrumbs={["Human Resources", "Leave Types"]}
          pageTitle="Leave Type Management"
          description="Configure organizational leave policies, annual allowances, and carry-forward rules"
          onRefresh={reloadLeaveTypes}
          isRefreshing={loading}
          actions={
            <button
              type="button"
              onClick={handleOpenCreateModal}
              className="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-white bg-indigo-600 rounded-md hover:bg-indigo-700 shadow-xs transition"
            >
              <Plus className="w-3 h-3" />
              Add Leave Type
            </button>
          }
        />

        {/* Summary Metric Cards */}
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-1.5 sm:gap-2">
          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <div className="flex items-center justify-between">
              <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
                Total Leave Types
              </span>
              <Calendar className="w-3.5 h-3.5 text-indigo-500" />
            </div>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-slate-900">{stats.total}</p>
            <p className="text-[10px] text-slate-500">Configured policies</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <div className="flex items-center justify-between">
              <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
                Active Types
              </span>
              <CheckCircle2 className="w-3.5 h-3.5 text-emerald-500" />
            </div>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-emerald-600">{stats.active}</p>
            <p className="text-[10px] text-slate-500">Available for applications</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <div className="flex items-center justify-between">
              <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
                Paid Leave Types
              </span>
              <FileCheck2 className="w-3.5 h-3.5 text-blue-500" />
            </div>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-blue-600">{stats.paid}</p>
            <p className="text-[10px] text-slate-500">Regular salary entitled</p>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-2 sm:p-2.5">
            <div className="flex items-center justify-between">
              <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500">
                Carry-Forward Enabled
              </span>
              <Clock className="w-3.5 h-3.5 text-purple-500" />
            </div>
            <p className="mt-0.5 text-base sm:text-lg font-bold text-purple-600">{stats.carry}</p>
            <p className="text-[10px] text-slate-500">Rolls days to next year</p>
          </AppCard>
        </div>

        {/* Toolbar & Filters */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          searchPlaceholder="Search code, name, description..."
          count={filteredLeaveTypes.length}
          countLabel="leave types"
          filters={
            <>
              <div className="flex items-center gap-1.5">
                <span className="text-[10px] sm:text-[11px] font-medium text-slate-500 uppercase tracking-wider">
                  Type:
                </span>
                <select
                  value={paidFilter}
                  onChange={(e) => setPaidFilter(e.target.value)}
                  className="px-2 py-1 border border-slate-200 rounded-md text-xs bg-white text-slate-700 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                >
                  <option value="ALL">All Entitlements</option>
                  <option value="PAID">Paid Leave</option>
                  <option value="UNPAID">Unpaid / No-Pay</option>
                </select>
              </div>

              <div className="flex items-center gap-1.5">
                <span className="text-[10px] sm:text-[11px] font-medium text-slate-500 uppercase tracking-wider">
                  Status:
                </span>
                <select
                  value={statusFilter}
                  onChange={(e) => setStatusFilter(e.target.value)}
                  className="px-2 py-1 border border-slate-200 rounded-md text-xs bg-white text-slate-700 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                >
                  <option value="ALL">All Status</option>
                  <option value="ACTIVE">Active Only</option>
                  <option value="INACTIVE">Inactive Only</option>
                </select>
              </div>
            </>
          }
          actions={
            (searchTerm || paidFilter !== "ALL" || statusFilter !== "ALL") && (
              <button
                type="button"
                onClick={() => {
                  setSearchTerm("");
                  setPaidFilter("ALL");
                  setStatusFilter("ALL");
                }}
                className="text-xs text-indigo-600 hover:text-indigo-800 font-medium px-2 py-1"
              >
                Clear Filters
              </button>
            )
          }
        />

        {/* Leave Types Data Table */}
        <AppCard className="overflow-hidden">
          {/* Displays the current records with the configured columns, loading state, and row actions. */}
          <DataTable<LeaveType>
            data={filteredLeaveTypes}
            columns={columns}
            rowKey={(lt, idx) => `leave-type-${lt.leaveTypeID ?? idx}-${idx}`}
            isLoading={loading}
            emptyDescription={
              searchTerm || statusFilter !== "ALL" || paidFilter !== "ALL"
                ? "No leave types match your filter criteria."
                : "No leave types configured. Click 'Add Leave Type' to create one."
            }
          />
        </AppCard>

        {/* Create / Edit Form Dialog */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={formData.action === "I" ? "Add New Leave Type" : "Edit Leave Type"}
          description={
            formData.action === "I"
              ? "Configure entitlement, paid policy, and carry-over limits."
              : `Updating ${formData.leaveTypeName} (${formData.leaveTypeCode})`
          }
          onSubmit={handleSubmit}
          isSubmitting={saving}
          submitLabel={formData.action === "I" ? "Create Leave Type" : "Save Changes"}
          maxWidth="max-w-xl"
        >
          <div className="space-y-3">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Leave Type Code" required>
                <TextInput
                  required
                  maxLength={100}
                  placeholder="e.g. ANNUAL, MEDICAL"
                  value={formData.leaveTypeCode}
                  onChange={(e) =>
                    setFormData({ ...formData, leaveTypeCode: e.target.value.toUpperCase() })
                  }
                  className="font-mono uppercase"
                />
              </FormField>

              <FormField label="Leave Type Name" required>
                <TextInput
                  required
                  maxLength={300}
                  placeholder="e.g. Annual Vacation Leave"
                  value={formData.leaveTypeName}
                  onChange={(e) =>
                    setFormData({ ...formData, leaveTypeName: e.target.value })
                  }
                />
              </FormField>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField
                label="Annual Allocation (Days)"
                required
                description="Standard yearly quota allocated to each employee."
              >
                <NumberInput
                  step="0.5"
                  min="0"
                  max="365"
                  required
                  value={formData.defaultDays}
                  onChange={(e) =>
                    setFormData({ ...formData, defaultDays: parseFloat(e.target.value) || 0 })
                  }
                />
              </FormField>

              <div>
                <label className="block text-[11px] font-semibold uppercase tracking-wider text-slate-700 mb-1">
                  Remuneration Status
                </label>
                <div className="flex items-center gap-3 mt-1.5">
                  <label className="flex items-center gap-1.5 text-xs text-slate-700 cursor-pointer">
                    <input
                      type="radio"
                      name="isPaid"
                      checked={formData.isPaid}
                      onChange={() => setFormData({ ...formData, isPaid: true })}
                      className="w-3.5 h-3.5 text-indigo-600"
                    />
                    <span>Paid Leave</span>
                  </label>
                  <label className="flex items-center gap-1.5 text-xs text-slate-700 cursor-pointer">
                    <input
                      type="radio"
                      name="isPaid"
                      checked={!formData.isPaid}
                      onChange={() => setFormData({ ...formData, isPaid: false })}
                      className="w-3.5 h-3.5 text-indigo-600"
                    />
                    <span>Unpaid (No-Pay)</span>
                  </label>
                </div>
              </div>
            </div>

            {/* Application Rules */}
            <div className="bg-slate-50 p-2.5 rounded-lg border border-slate-200 space-y-2">
              <span className="block text-[10.5px] font-semibold uppercase tracking-wider text-slate-600">
                Application Rules & Permissions
              </span>
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formData.allowHalfDay}
                    onChange={(e) =>
                      setFormData({ ...formData, allowHalfDay: e.target.checked })
                    }
                    className="w-3.5 h-3.5 rounded text-indigo-600 focus:ring-indigo-500"
                  />
                  <span>Allow Half-Day Applications</span>
                </label>

                <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formData.requiresDocument}
                    onChange={(e) =>
                      setFormData({ ...formData, requiresDocument: e.target.checked })
                    }
                    className="w-3.5 h-3.5 rounded text-indigo-600 focus:ring-indigo-500"
                  />
                  <span>Requires Supporting Document</span>
                </label>
              </div>
            </div>

            {/* Carry-Forward Section */}
            <div className="bg-purple-50/50 p-2.5 rounded-lg border border-purple-100 space-y-2">
              <div className="flex items-center justify-between">
                <div>
                  <span className="block text-[10.5px] font-semibold uppercase tracking-wider text-purple-900">
                    Yearly Carry-Forward Rules
                  </span>
                  <p className="text-[10px] text-purple-700">
                    Allow unspent days to automatically transfer into the next calendar year.
                  </p>
                </div>
                <label className="relative inline-flex items-center cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formData.allowCarryForward}
                    onChange={(e) => {
                      const checked = e.target.checked;
                      setFormData({
                        ...formData,
                        allowCarryForward: checked,
                        carryForwardDays: checked
                          ? formData.carryForwardDays > 0
                            ? formData.carryForwardDays
                            : Math.min(formData.defaultDays, 7)
                          : 0,
                      });
                    }}
                    className="sr-only peer"
                  />
                  <div className="w-8 h-4.5 bg-slate-200 peer-focus:outline-none rounded-full peer peer-checked:after:translate-x-full peer-checked:after:border-white after:content-[''] after:absolute after:top-[2px] after:left-[2px] after:bg-white after:border-slate-300 after:border after:rounded-full after:h-3.5 after:w-3.5 after:transition-all peer-checked:bg-purple-600"></div>
                </label>
              </div>

              {formData.allowCarryForward && (
                <div className="pt-2 border-t border-purple-200/60 flex flex-col sm:flex-row gap-2 items-start sm:items-center">
                  <div className="w-full sm:w-1/2">
                    <FormField label="Max Carry Forward Days" required>
                      <NumberInput
                        step="0.5"
                        min="0.5"
                        max={formData.defaultDays || 365}
                        value={formData.carryForwardDays}
                        onChange={(e) =>
                          setFormData({
                            ...formData,
                            carryForwardDays: parseFloat(e.target.value) || 0,
                          })
                        }
                      />
                    </FormField>
                  </div>
                  <p className="text-[10px] text-purple-700 sm:w-1/2 mt-2 sm:mt-0">
                    Cannot exceed default allocation ({formData.defaultDays} d).
                  </p>
                </div>
              )}
            </div>

            {/* Description */}
            <FormField label="Policy Description (Optional)">
              <TextArea
                rows={2}
                maxLength={1000}
                placeholder="Provide details on eligibility, statutory basis, or instructions..."
                value={formData.description}
                onChange={(e) => setFormData({ ...formData, description: e.target.value })}
              />
            </FormField>

            {/* Active Checkbox */}
            <div className="flex items-center gap-2 pt-0.5">
              <input
                type="checkbox"
                id="isActive"
                checked={formData.isActive}
                onChange={(e) => setFormData({ ...formData, isActive: e.target.checked })}
                className="w-3.5 h-3.5 rounded text-indigo-600 focus:ring-indigo-500"
              />
              <label htmlFor="isActive" className="text-xs font-medium text-slate-700 cursor-pointer">
                Active (Ready for allocations and employee leave applications)
              </label>
            </div>
          </div>
        </FormDialog>

        {/* Deactivation / Activation Confirm Dialog */}
        <ConfirmDialog
          open={!!deactivateTarget}
          onOpenChange={(open) => {
            if (!open) setDeactivateTarget(null);
          }}
          onConfirm={() => {
            if (deactivateTarget) void handleToggleStatus(deactivateTarget);
          }}
          title={deactivateTarget?.isActive ? "Deactivate Leave Type" : "Activate Leave Type"}
          message={
            deactivateTarget?.isActive
              ? `Are you sure you want to deactivate "${deactivateTarget.leaveTypeName}"? Employees will no longer be able to submit new applications under this category.`
              : `Are you sure you want to activate "${deactivateTarget?.leaveTypeName}"? It will become available for new allocations and requests.`
          }
          confirmLabel={deactivateTarget?.isActive ? "Confirm Deactivation" : "Confirm Activation"}
          variant={deactivateTarget?.isActive ? "danger" : "primary"}
          isLoading={updatingStatus}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

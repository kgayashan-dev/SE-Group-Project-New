"use client";
// Renders the departments page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo } from "react";
import {
  Building2,
  Plus,
  Edit2,
  GitFork,
  UserCheck,
  Power,
  AlertCircle,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import TextArea from "@/components/forms/TextArea";
import { normalizeApiError } from "@/utils/error";
import { formatUserActor } from "@/utils/auth";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatDisplayDate } from "@/utils/datetime";
import { PrimaryButton } from "@/components/ui/button";

export interface Department {
  DepartmentID: number;
  DepartmentCode: string;
  DepartmentName: string;
  Description?: string | null;
  ParentDepartmentID?: number | null;
  ParentDepartmentName?: string | null;
  DepartmentHeadID?: number | null;
  DepartmentHeadName?: string | null;
  IsActive: boolean | number;
  CreatedDate?: string;
  CreatedBy?: string;
  UpdatedDate?: string;
  UpdatedBy?: string;
}

export interface DepartmentFormData {
  action: "I" | "U";
  departmentId?: number | null;
  departmentCode: string;
  departmentName: string;
  description?: string;
  parentDepartmentId?: number | null;
  departmentHeadId?: number | null;
  isActive: boolean;
}

// Renders the department management page interface and coordinates its data and user interactions.
export default function DepartmentManagementPage() {
  const toast = useAppToast();
  const [departments, setDepartments] = useState<Department[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [statusFilter, setStatusFilter] = useState<string>("ALL");

  // Form modal state
  const [isModalOpen, setIsModalOpen] = useState<boolean>(false);
  const [saving, setSaving] = useState<boolean>(false);
  const [formData, setFormData] = useState<DepartmentFormData>({
    action: "I",
    departmentId: null,
    departmentCode: "",
    departmentName: "",
    description: "",
    parentDepartmentId: null,
    departmentHeadId: null,
    isActive: true,
  });

  // Deactivation confirmation modal state
  const [deactivateTarget, setDeactivateTarget] = useState<Department | null>(null);
  const [updatingStatus, setUpdatingStatus] = useState<boolean>(false);

  // Fetch departments list
  const fetchDepartments = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Department/GetDepartmentList`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          departmentId: null,
          departmentCode: null,
          departmentName: null,
          isActive: null,
        }),
      });

      if (res.ok) {
        const data = await res.json();
        const rawList = Array.isArray(data)
          ? data
          : data.departments && Array.isArray(data.departments)
          ? data.departments
          : [];
        setDepartments(rawList);
      } else {
        const err = await res.json();
        toast.error(normalizeApiError(err, "Failed to load departments."));
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "Failed to connect to backend server."));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void fetchDepartments();
    }, 0);
    return () => window.clearTimeout(timer);
  }, []);

  // Filtered departments
  const filteredDepartments = useMemo(() => {
    return departments.filter((dept) => {
      const term = searchTerm.toLowerCase().trim();
      const matchesSearch =
        !term ||
        dept.DepartmentCode?.toLowerCase().includes(term) ||
        dept.DepartmentName?.toLowerCase().includes(term) ||
        dept.ParentDepartmentName?.toLowerCase().includes(term) ||
        dept.DepartmentHeadName?.toLowerCase().includes(term);

      const isActive = dept.IsActive === true || dept.IsActive === 1;
      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "ACTIVE" && isActive) ||
        (statusFilter === "INACTIVE" && !isActive);

      return matchesSearch && matchesStatus;
    });
  }, [departments, searchTerm, statusFilter]);

  // Options for Parent Department Dropdown (excludes self and all descendants to prevent circular hierarchy)
  const parentDepartmentOptions: SearchableSelectOption[] = useMemo(() => {
    const descendantIds = new Set<number>();
    if (formData.action === "U" && formData.departmentId) {
      descendantIds.add(formData.departmentId);
      let added = true;
      while (added) {
        added = false;
        for (const d of departments) {
          if (d.ParentDepartmentID && descendantIds.has(d.ParentDepartmentID) && !descendantIds.has(d.DepartmentID)) {
            descendantIds.add(d.DepartmentID);
            added = true;
          }
        }
      }
    }

    return departments
      .filter((d) => {
        const isActive = d.IsActive === true || d.IsActive === 1;
        if (!isActive) return false;
        if (descendantIds.has(d.DepartmentID)) {
          return false;
        }
        return true;
      })
      .map((d) => ({
        value: String(d.DepartmentID),
        label: `${d.DepartmentCode} - ${d.DepartmentName}`,
        description: d.ParentDepartmentName ? `Parent: ${d.ParentDepartmentName}` : "Top-level department",
        keywords: [d.DepartmentCode, d.DepartmentName],
      }));
  }, [departments, formData.action, formData.departmentId]);

  // Selected Department Head representation
  const [selectedHead, setSelectedHead] = useState<EmployeeLookupItem | null>(null);

  // Opens the create modal and prepares its data.
  const openCreateModal = () => {
    setFormData({
      action: "I",
      departmentId: null,
      departmentCode: "",
      departmentName: "",
      description: "",
      parentDepartmentId: null,
      departmentHeadId: null,
      isActive: true,
    });
    setSelectedHead(null);
    setIsModalOpen(true);
  };

  // Opens the edit modal and prepares its data.
  const openEditModal = (dept: Department) => {
    setFormData({
      action: "U",
      departmentId: dept.DepartmentID,
      departmentCode: dept.DepartmentCode,
      departmentName: dept.DepartmentName,
      description: dept.Description || "",
      parentDepartmentId: dept.ParentDepartmentID || null,
      departmentHeadId: dept.DepartmentHeadID || null,
      isActive: dept.IsActive === true || dept.IsActive === 1,
    });

    if (dept.DepartmentHeadID && dept.DepartmentHeadName) {
      setSelectedHead({
        employeeID: dept.DepartmentHeadID,
        employeeNumber: "",
        employeeName: dept.DepartmentHeadName,
        departmentName: dept.DepartmentName,
        isActive: true,
      });
    } else {
      setSelectedHead(null);
    }

    setIsModalOpen(true);
  };

  // Submit Insert / Update
  const handleSaveDepartment = async () => {
    const code = formData.departmentCode.trim().toUpperCase();
    const name = formData.departmentName.trim();

    if (!code) {
      toast.warning("Department code is required.");
      return;
    }
    if (code.length > 50) {
      toast.warning("Department code cannot exceed 50 characters.");
      return;
    }
    if (!name) {
      toast.warning("Department name is required.");
      return;
    }
    if (name.length > 200) {
      toast.warning("Department name cannot exceed 200 characters.");
      return;
    }
    if (formData.description && formData.description.length > 500) {
      toast.warning("Description cannot exceed 500 characters.");
      return;
    }
    if (
      formData.action === "U" &&
      formData.parentDepartmentId &&
      formData.departmentId &&
      formData.parentDepartmentId === formData.departmentId
    ) {
      toast.warning("A department cannot be selected as its own parent.");
      return;
    }

    setSaving(true);

    try {
      const payload = {
        action: formData.action,
        departmentId: formData.departmentId,
        departmentCode: code,
        departmentName: name,
        description: formData.description?.trim() || null,
        parentDepartmentId: formData.parentDepartmentId ? Number(formData.parentDepartmentId) : null,
        departmentHeadId: formData.departmentHeadId ? Number(formData.departmentHeadId) : null,
        isActive: formData.isActive,
      };

      const res = await fetch(`${getApiBaseUrl()}/api/Department/InsertOrUpdateDepartment`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (res.ok) {
        toast.success(data.message || `Department ${formData.action === "I" ? "created" : "updated"} successfully!`);
        setIsModalOpen(false);
        void fetchDepartments();
      } else {
        toast.error(normalizeApiError(data, "Failed to save department."));
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "Operation failed. Could not communicate with server."));
    } finally {
      setSaving(false);
    }
  };

  // Toggle Department Status (Activate / Deactivate)
  const handleToggleStatus = async (department: Department) => {
    const isCurrentlyActive = department.IsActive === true || department.IsActive === 1;

    if (isCurrentlyActive) {
      setDeactivateTarget(department);
      return;
    }

    await executeStatusUpdate(department.DepartmentID, true);
  };

  // Handles the status update workflow.
  const executeStatusUpdate = async (departmentId: number, nextStatus: boolean) => {
    setUpdatingStatus(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Department/UpdateDepartmentStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          departmentId,
          isActive: nextStatus,
        }),
      });

      const data = await res.json();
      if (res.ok) {
        toast.success(data.message || `Department ${nextStatus ? "activated" : "deactivated"} successfully!`);
        setDeactivateTarget(null);
        void fetchDepartments();
      } else {
        toast.error(normalizeApiError(data, "Failed to update department status."));
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "Status update failed."));
    } finally {
      setUpdatingStatus(false);
    }
  };

  // Table column definitions for the departments data table.
  const columns: ColumnDef<Department>[] = [
    {
      key: "code",
      header: "Code",
      width: "100px",
      render: (dept) => (
        <span className="font-mono font-bold text-[11px] px-1.5 py-0.5 bg-slate-100 text-slate-800 rounded border border-slate-200">
          {dept.DepartmentCode}
        </span>
      ),
    },
    {
      key: "name",
      header: "Department Name & Details",
      render: (dept) => (
        <div>
          <div className="font-semibold text-slate-900 leading-tight">{dept.DepartmentName}</div>
          {dept.Description && (
            <p className="text-[10px] text-slate-500 line-clamp-1 max-w-sm mt-0.5">
              {dept.Description}
            </p>
          )}
        </div>
      ),
    },
    {
      key: "parent",
      header: "Parent Department",
      render: (dept) =>
        dept.ParentDepartmentName ? (
          <div className="flex items-center gap-1.5 text-xs text-slate-700">
            <GitFork className="w-3 h-3 text-blue-500 shrink-0" />
            <span>{dept.ParentDepartmentName}</span>
          </div>
        ) : (
          <span className="text-xs text-slate-400">— None (Top-Level)</span>
        ),
    },
    {
      key: "head",
      header: "Department Head",
      render: (dept) =>
        dept.DepartmentHeadName && dept.DepartmentHeadName !== "Unassigned" ? (
          <div className="flex items-center gap-1.5 text-xs text-slate-800 font-medium">
            <UserCheck className="w-3 h-3 text-emerald-600 shrink-0" />
            <span>{dept.DepartmentHeadName}</span>
          </div>
        ) : (
          <span className="text-xs text-slate-400 italic">Not Assigned</span>
        ),
    },
    {
      key: "status",
      header: "Status",
      render: (dept) => <StatusBadge status={dept.IsActive === true || dept.IsActive === 1} />,
    },
    {
      key: "created",
      header: "Created Date",
      render: (dept) => (
        <div className="text-xs text-slate-500">
          <div>{formatDisplayDate(dept.CreatedDate)}</div>
          {dept.CreatedBy && <div className="text-[10px] text-slate-400">By {formatUserActor(dept.CreatedBy)}</div>}
        </div>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (dept) => {
        const isActive = dept.IsActive === true || dept.IsActive === 1;
        return (
          <div className="flex items-center justify-end gap-1">
            <button
              onClick={() => openEditModal(dept)}
              className="p-1 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded transition-colors"
              title="Edit Department"
            >
              <Edit2 className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => handleToggleStatus(dept)}
              className={`p-1 rounded transition-colors ${
                isActive ? "text-rose-600 hover:bg-rose-50" : "text-emerald-600 hover:bg-emerald-50"
              }`}
              title={isActive ? "Deactivate Department" : "Activate Department"}
            >
              <Power className="w-3.5 h-3.5" />
            </button>
          </div>
        );
      },
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.DEPARTMENTS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<Building2 className="w-4 h-4" />}
          breadcrumbs={["Human Resources", "Departments"]}
          pageTitle="Department Management"
          description="Create, organize, and manage organizational departments and appointed department heads"
          onRefresh={() => {
            void fetchDepartments();
          }}
          isRefreshing={loading}
          actions={
            <PrimaryButton size="xs" onClick={openCreateModal}>
              <Plus />
              <span>Add Department</span>
            </PrimaryButton>
          }
        />

        {/* Search & Filter Toolbar */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          searchPlaceholder="Search by code, department name, parent or head..."
          count={{ current: filteredDepartments.length, total: departments.length }}
          countLabel="departments"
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

        {/* Departments Data Table */}
        <DataTable
          columns={columns}
          data={filteredDepartments}
          rowKey={(dept, idx) => (dept.DepartmentID != null ? `dept-${dept.DepartmentID}` : `dept-idx-${idx}`)}
          isLoading={loading}
          emptyTitle="No departments found"
          emptyDescription="Try adjusting your search criteria or add a new department."
        />

        {/* Unified Insert / Update Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={formData.action === "I" ? "Create New Department" : "Edit Department"}
          description={
            formData.action === "I"
              ? "Define a new organizational department and assign its hierarchy."
              : `Update department properties for code: ${formData.departmentCode}`
          }
          onSubmit={handleSaveDepartment}
          isSubmitting={saving}
          submitLabel={formData.action === "I" ? "Create Department" : "Save Changes"}
        >
          <div className="space-y-3">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Department Code" required>
                <TextInput
                  required
                  maxLength={50}
                  placeholder="e.g. IT, HR, FIN"
                  value={formData.departmentCode}
                  onChange={(e) =>
                    setFormData({ ...formData, departmentCode: e.target.value.toUpperCase() })
                  }
                  className="uppercase font-mono"
                />
              </FormField>

              <FormField label="Department Name" required>
                <TextInput
                  required
                  maxLength={200}
                  placeholder="e.g. Information Technology"
                  value={formData.departmentName}
                  onChange={(e) => setFormData({ ...formData, departmentName: e.target.value })}
                />
              </FormField>
            </div>

            <FormField label="Description" description="Optional, max 500 characters">
              <TextArea
                rows={3}
                maxLength={500}
                placeholder="Brief description of department responsibilities and scope..."
                value={formData.description || ""}
                onChange={(e) => setFormData({ ...formData, description: e.target.value })}
              />
            </FormField>

            <FormField label="Parent Department" description="Optional: select if this is a sub-department">
              <SmartSelect
                mode="auto"
                options={parentDepartmentOptions}
                value={formData.parentDepartmentId != null ? String(formData.parentDepartmentId) : null}
                onValueChange={(val) =>
                  setFormData({
                    ...formData,
                    parentDepartmentId: val ? Number(val) : null,
                  })
                }
                placeholder="None (Top-Level Department)"
                searchPlaceholder="Search parent department..."
                clearable={true}
                ariaLabel="Parent Department"
              />
            </FormField>

            <div>
              {formData.action === "I" ? (
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Appointed Department Head
                  </label>
                  <div className="px-3 py-2 border border-blue-100 bg-blue-50/50 rounded-lg text-xs text-blue-800 flex items-start gap-2">
                    <AlertCircle className="w-4 h-4 text-blue-600 shrink-0 mt-0.5" />
                    <span>
                      Departments must initially be created without a department head. Once employees are assigned to this department, you can edit and appoint a department head.
                    </span>
                  </div>
                </div>
              ) : (
                <EmployeeLookupField
                  label="Appointed Department Head"
                  placeholder="Click Search to assign department head..."
                  selectedEmployee={selectedHead}
                  onSelect={(emp) => {
                    setSelectedHead(emp);
                    setFormData({
                      ...formData,
                      departmentHeadId: emp.employeeID,
                    });
                  }}
                  onClear={() => {
                    setSelectedHead(null);
                    setFormData({
                      ...formData,
                      departmentHeadId: null,
                    });
                  }}
                  activeOnly={true}
                />
              )}
            </div>

            <FormField label="Operational Status">
              <select
                value={formData.isActive ? "1" : "0"}
                onChange={(e) => setFormData({ ...formData, isActive: e.target.value === "1" })}
                className="w-full h-8 px-2 text-xs bg-white text-slate-800 border border-slate-300 rounded-md outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="1">Active</option>
                <option value="0">Inactive</option>
              </select>
            </FormField>
          </div>
        </FormDialog>

        {/* Deactivation Confirmation Modal */}
        <ConfirmDialog
          open={Boolean(deactivateTarget)}
          onOpenChange={(open) => !open && setDeactivateTarget(null)}
          title="Confirm Deactivation"
          message={
            <span>
              Are you sure you want to deactivate department{" "}
              <strong>
                {deactivateTarget?.DepartmentName} ({deactivateTarget?.DepartmentCode})
              </strong>
              ? New employees and sub-departments will not be able to select it while inactive.
            </span>
          }
          confirmLabel="Deactivate Department"
          variant="danger"
          isLoading={updatingStatus}
          onConfirm={() => {
            if (deactivateTarget) {
              void executeStatusUpdate(deactivateTarget.DepartmentID, false);
            }
          }}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

"use client";
// Renders the designations page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo } from "react";
import {
  Briefcase,
  Plus,
  Edit2,
  Building2,
  Users,
  Power,
  Layers,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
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
import { useAppToast } from "@/Contexts/ToastContext";

export interface JobLevel {
  jobLevelID: number;
  jobLevelCode: string;
  jobLevelName: string;
  description: string | null;
  rankOrder: number;
  isActive: boolean;
}

export interface Designation {
  designationID: number;
  designationCode: string;
  designationName: string;
  departmentID: number | null;
  departmentCode: string | null;
  departmentName: string | null;
  jobLevelID: number;
  jobLevelCode: string;
  jobLevelName: string;
  rankOrder: number;
  description: string | null;
  isActive: boolean;
  assignedEmployeeCount: number;
  createdDate: string | null;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
}

export interface DesignationFormData {
  action: "I" | "U";
  designationID: number | null;
  designationCode: string;
  designationName: string;
  departmentID: number | null;
  jobLevelID: number | null;
  description: string;
  isActive: boolean;
}

export interface DepartmentLookup {
  DepartmentID: number;
  DepartmentCode: string;
  DepartmentName: string;
  IsActive?: boolean | number;
}

// Converts data through normalize job level into the expected format.
function normalizeJobLevel(raw: Record<string, unknown>): JobLevel {
  return {
    jobLevelID: Number(raw.JobLevelID ?? raw.jobLevelId ?? raw.jobLevelID ?? 1),
    jobLevelCode: String(raw.JobLevelCode ?? raw.jobLevelCode ?? `L${raw.JobLevelID ?? raw.jobLevelId ?? 1}`),
    jobLevelName: String(raw.JobLevelName ?? raw.jobLevelName ?? "Standard Level"),
    description: (raw.Description ?? raw.description ?? null) as string | null,
    rankOrder: Number(raw.RankOrder ?? raw.rankOrder ?? 1),
    isActive: Boolean(raw.IsActive ?? raw.isActive ?? true),
  };
}

// Converts data through normalize designation into the expected format.
function normalizeDesignation(raw: Record<string, unknown>): Designation {
  const levelId = Number(
    raw.JobLevelID ?? raw.jobLevelId ?? raw.JobLevel ?? raw.jobLevel ?? 1
  );
  const rawId =
    raw.DesignationID !== undefined && raw.DesignationID !== null
      ? raw.DesignationID
      : raw.designationID !== undefined && raw.designationID !== null
      ? raw.designationID
      : raw.DesignationId !== undefined && raw.DesignationId !== null
      ? raw.DesignationId
      : raw.designationId !== undefined && raw.designationId !== null
      ? raw.designationId
      : raw.Id !== undefined && raw.Id !== null
      ? raw.Id
      : raw.id !== undefined && raw.id !== null
      ? raw.id
      : 0;
  return {
    designationID: Number(rawId),
    designationCode: String(raw.DesignationCode ?? raw.designationCode ?? ""),
    designationName: String(raw.DesignationName ?? raw.designationName ?? ""),
    departmentID:
      raw.DepartmentID !== undefined && raw.DepartmentID !== null
        ? Number(raw.DepartmentID)
        : raw.departmentID !== undefined && raw.departmentID !== null
        ? Number(raw.departmentID)
        : null,
    departmentCode: (raw.DepartmentCode ?? raw.departmentCode ?? null) as string | null,
    departmentName: (raw.DepartmentName ?? raw.departmentName ?? null) as string | null,
    jobLevelID: levelId,
    jobLevelCode: String(raw.JobLevelCode ?? raw.jobLevelCode ?? `L${levelId}`),
    jobLevelName: String(raw.JobLevelName ?? raw.jobLevelName ?? `Level ${levelId}`),
    rankOrder: Number(raw.RankOrder ?? raw.rankOrder ?? 1),
    description: (raw.Description ?? raw.description ?? null) as string | null,
    isActive: Boolean(
      raw.IsActive !== undefined
        ? raw.IsActive === 1 || raw.IsActive === true
        : raw.isActive === 1 || raw.isActive === true
    ),
    assignedEmployeeCount: Number(
      raw.AssignedEmployeeCount ??
        raw.assignedEmployeeCount ??
        raw.EmployeeCount ??
        raw.employeeCount ??
        0
    ),
    createdDate: (raw.CreatedDate ?? raw.createdDate ?? null) as string | null,
    createdBy: (raw.CreatedBy ?? raw.createdBy ?? null) as string | null,
    updatedDate: (raw.UpdatedDate ?? raw.updatedDate ?? null) as string | null,
    updatedBy: (raw.UpdatedBy ?? raw.updatedBy ?? null) as string | null,
  };
}

// Renders the designation management page interface and coordinates its data and user interactions.
export default function DesignationManagementPage() {
  const [designations, setDesignations] = useState<Designation[]>([]);
  const [departments, setDepartments] = useState<DepartmentLookup[]>([]);
  const [jobLevels, setJobLevels] = useState<JobLevel[]>([]);
  const [loading, setLoading] = useState<boolean>(true);

  // Filters
  const [searchTerm, setSearchTerm] = useState<string>("");
  const toast = useAppToast();
  const [departmentFilter, setDepartmentFilter] = useState<string>("ALL");
  const [jobLevelFilter, setJobLevelFilter] = useState<string>("ALL");
  const [statusFilter, setStatusFilter] = useState<string>("ALL");

  // Form modal
  const [isModalOpen, setIsModalOpen] = useState<boolean>(false);
  const [saving, setSaving] = useState<boolean>(false);
  const [formData, setFormData] = useState<DesignationFormData>({
    action: "I",
    designationID: null,
    designationCode: "",
    designationName: "",
    departmentID: null,
    jobLevelID: null,
    description: "",
    isActive: true,
  });

  // Deactivate modal
  const [deactivateTarget, setDeactivateTarget] = useState<Designation | null>(null);
  const [updatingStatus, setUpdatingStatus] = useState<boolean>(false);

  // 1. Fetch Designations
  const fetchDesignations = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Designation/GetDesignationList`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          designationId: null,
          departmentId: null,
          jobLevelId: null,
          isActive: null,
        }),
      });

      if (res.ok) {
        const data = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(data)
          ? data
          : data.designations && Array.isArray(data.designations)
          ? data.designations
          : [];
        setDesignations(rawList.map(normalizeDesignation));
      } else {
        const err = await res.json();
        toast.error(normalizeApiError(err, "Failed to load designations."));
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "Failed to connect to backend server."));
    } finally {
      setLoading(false);
    }
  };

  // 2. Fetch Active Departments
  const fetchDepartments = async () => {
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Department/GetActiveDepartmentLookup`, {
        method: "GET",
        headers: getAuthHeaders(),
        credentials: "include",
      });

      if (res.ok) {
        const data = await res.json();
        const rawList: Array<Record<string, unknown>> = Array.isArray(data)
          ? data
          : Array.isArray(data?.data)
          ? data.data
          : [];
        setDepartments(rawList.map((item) => ({
          DepartmentID: Number(item.value ?? item.DepartmentID ?? item.departmentId ?? 0),
          DepartmentCode: String(item.description ?? item.DepartmentCode ?? item.departmentCode ?? ""),
          DepartmentName: String(item.label ?? item.DepartmentName ?? item.departmentName ?? "Department"),
          IsActive: Boolean(item.isActive ?? item.IsActive ?? true),
        })));
      } else {
        const error = await res.json().catch(() => ({}));
        setDepartments([]);
        toast.error(normalizeApiError(error, "Active departments could not be loaded."));
      }
    } catch (error) {
      setDepartments([]);
      toast.error(normalizeApiError(error, "Active departments could not be loaded."));
    }
  };

  // 3. Fetch Job Levels
  const fetchJobLevels = async () => {
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/JobLevel/GetActiveJobLevelLookup`, {
        method: "GET",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
      });

      if (res.ok) {
        const data = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(data)
          ? data
          : Array.isArray(data?.data)
          ? data.data
          : [];
        setJobLevels(rawList.map(normalizeJobLevel));
      } else {
        const error = await res.json().catch(() => ({}));
        setJobLevels([]);
        toast.error(normalizeApiError(error, "Job levels could not be loaded. Designations cannot be saved until this lookup is available."));
      }
    } catch (error) {
      setJobLevels([]);
      toast.error(normalizeApiError(error, "Job levels could not be loaded. Designations cannot be saved until this lookup is available."));
    }
  };

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void fetchDesignations();
      void fetchDepartments();
      void fetchJobLevels();
    }, 0);
    return () => window.clearTimeout(timer);
  }, []);

  // Filtered designations
  const filteredDesignations = useMemo(() => {
    return designations.filter((d) => {
      const term = searchTerm.toLowerCase().trim();
      const matchesSearch =
        !term ||
        d.designationCode.toLowerCase().includes(term) ||
        d.designationName.toLowerCase().includes(term) ||
        (d.departmentName && d.departmentName.toLowerCase().includes(term)) ||
        (d.jobLevelCode && d.jobLevelCode.toLowerCase().includes(term)) ||
        (d.jobLevelName && d.jobLevelName.toLowerCase().includes(term));

      const matchesDept =
        departmentFilter === "ALL" ||
        (departmentFilter === "GLOBAL" && d.departmentID === null) ||
        (d.departmentID !== null && d.departmentID.toString() === departmentFilter);

      const matchesLevel =
        jobLevelFilter === "ALL" || d.jobLevelID.toString() === jobLevelFilter;

      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "ACTIVE" && d.isActive) ||
        (statusFilter === "INACTIVE" && !d.isActive);

      return matchesSearch && matchesDept && matchesLevel && matchesStatus;
    });
  }, [designations, searchTerm, departmentFilter, jobLevelFilter, statusFilter]);

  // Options for Dropdowns
  const departmentFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Departments" },
      { value: "GLOBAL", label: "Global / All Departments" },
      ...departments.map((dept) => ({
        value: dept.DepartmentID.toString(),
        label: `${dept.DepartmentCode} – ${dept.DepartmentName}`,
        description: dept.DepartmentName,
        keywords: [dept.DepartmentCode, dept.DepartmentName],
      })),
    ];
  }, [departments]);

  const jobLevelFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "ALL", label: "All Job Levels" },
      ...jobLevels.map((jl) => ({
        value: jl.jobLevelID.toString(),
        label: `${jl.jobLevelCode} – ${jl.jobLevelName}`,
        description: jl.jobLevelName,
        keywords: [jl.jobLevelCode, jl.jobLevelName],
      })),
    ];
  }, [jobLevels]);

  const modalJobLevelOptions: SearchableSelectOption[] = useMemo(() => {
    return jobLevels.map((jl) => ({
      value: jl.jobLevelID.toString(),
      label: `${jl.jobLevelCode} – ${jl.jobLevelName}`,
      description: jl.jobLevelName,
      keywords: [jl.jobLevelCode, jl.jobLevelName],
    }));
  }, [jobLevels]);

  const modalDepartmentOptions: SearchableSelectOption[] = useMemo(() => {
    return [
      { value: "GLOBAL", label: "Global / Shared (No specific department)", description: "Applicable company-wide" },
      ...departments.map((dept) => ({
        value: dept.DepartmentID.toString(),
        label: `${dept.DepartmentCode} – ${dept.DepartmentName}`,
        description: dept.DepartmentName,
        keywords: [dept.DepartmentCode, dept.DepartmentName],
      })),
    ];
  }, [departments]);

  // Handles the open add workflow.
  const handleOpenAdd = () => {
    setFormData({
      action: "I",
      designationID: null,
      designationCode: "",
      designationName: "",
      departmentID: null,
      jobLevelID: jobLevels[0]?.jobLevelID || null,
      description: "",
      isActive: true,
    });
    setIsModalOpen(true);
  };

  // Handles the open edit workflow.
  const handleOpenEdit = (desig: Designation) => {
    setFormData({
      action: "U",
      designationID: desig.designationID,
      designationCode: desig.designationCode,
      designationName: desig.designationName,
      departmentID: desig.departmentID,
      jobLevelID: desig.jobLevelID || 1,
      description: desig.description || "",
      isActive: desig.isActive,
    });
    setIsModalOpen(true);
  };

  // Handles the submit form workflow.
  const handleSubmitForm = async () => {
    const code = formData.designationCode.trim().toUpperCase();
    const name = formData.designationName.trim();

    if (!code) {
      toast.warning("Designation Code is required.");
      return;
    }
    if (code.length > 50) {
      toast.warning("Designation Code cannot exceed 50 characters.");
      return;
    }
    if (!name) {
      toast.warning("Designation Name is required.");
      return;
    }
    if (name.length > 200) {
      toast.warning("Designation Name cannot exceed 200 characters.");
      return;
    }
    if (!formData.jobLevelID || formData.jobLevelID <= 0) {
      toast.warning("Please select a valid Job Level.");
      return;
    }

    if (
      formData.action === "U" &&
      (formData.designationID === null ||
        formData.designationID === undefined ||
        formData.designationID <= 0 ||
        isNaN(formData.designationID))
    ) {
      toast.error("Cannot update designation: Designation ID is missing.");
      return;
    }

    setSaving(true);

    try {
      const payload = {
        action: formData.action,
        designationId:
          formData.action === "U" &&
          formData.designationID !== null &&
          formData.designationID !== undefined &&
          formData.designationID > 0
            ? formData.designationID
            : null,
        designationCode: code,
        designationName: name,
        departmentId:
          formData.departmentID !== null &&
          formData.departmentID !== undefined &&
          formData.departmentID > 0
            ? formData.departmentID
            : null,
        jobLevelId: Number(formData.jobLevelID),
        description: formData.description.trim() || null,
        isActive: formData.isActive,
      };

      const res = await fetch(`${getApiBaseUrl()}/api/Designation/InsertOrUpdateDesignation`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const text = await res.text();
      let data: Record<string, unknown> = {};
      try {
        data = text ? JSON.parse(text) : {};
      } catch {
        // Response was not JSON
      }

      if (res.ok) {
        toast.success((data.message as string) || (formData.action === "I" ? "Designation created successfully." : "Designation updated successfully."));
        setIsModalOpen(false);
        await fetchDesignations();
      } else {
        toast.error(normalizeApiError(data, text || "Failed to save designation."));
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "Failed to save designation."));
    } finally {
      setSaving(false);
    }
  };

  // Handles the toggle status workflow.
  const handleToggleStatus = (desig: Designation) => {
    setDeactivateTarget(desig);
  };

  // Performs confirm status change for this feature.
  const confirmStatusChange = async () => {
    if (!deactivateTarget) return;

    const targetIsActive = !deactivateTarget.isActive;
    setUpdatingStatus(true);

    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Designation/UpdateDesignationStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          designationId: deactivateTarget.designationID,
          isActive: targetIsActive,
        }),
      });

      const text = await res.text();
      let data: Record<string, unknown> = {};
      try {
        data = text ? JSON.parse(text) : {};
      } catch {
        // Response was not JSON
      }

      if (res.ok) {
        toast.success(
          targetIsActive
            ? `Designation "${deactivateTarget.designationName}" activated successfully.`
            : `Designation "${deactivateTarget.designationName}" deactivated successfully.`
        );
        setDeactivateTarget(null);
        await fetchDesignations();
      } else {
        toast.error(normalizeApiError(data, text || "Failed to update designation status."));
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "Failed to contact server."));
    } finally {
      setUpdatingStatus(false);
    }
  };

  const columns: ColumnDef<Designation>[] = [
    {
      key: "designation",
      header: "Code & Title",
      render: (desig) => (
        <div>
          <div className="flex items-center gap-1.5">
            <span className="font-semibold text-slate-900 leading-tight">{desig.designationName}</span>
            <span className="px-1.5 py-0.5 text-[10px] font-mono font-medium bg-slate-100 text-slate-600 rounded">
              {desig.designationCode}
            </span>
          </div>
          {desig.description && (
            <p className="text-[10px] text-slate-500 truncate max-w-xs mt-0.5" title={desig.description}>
              {desig.description}
            </p>
          )}
        </div>
      ),
    },
    {
      key: "department",
      header: "Department",
      render: (desig) =>
        desig.departmentName ? (
          <div className="flex items-center gap-1.5 text-slate-700">
            <Building2 className="w-3 h-3 text-blue-500 shrink-0" />
            <span className="font-medium">{desig.departmentName}</span>
            {desig.departmentCode && (
              <span className="text-[10px] text-slate-400">({desig.departmentCode})</span>
            )}
          </div>
        ) : (
          <span className="inline-flex items-center gap-1 text-[10.5px] font-medium text-amber-700 bg-amber-50 px-1.5 py-0.5 rounded border border-amber-200">
            Global / All Departments
          </span>
        ),
    },
    {
      key: "level",
      header: "Job Level",
      align: "center",
      render: (desig) => (
        <span className="inline-flex items-center gap-1 text-[10.5px] font-semibold px-2 py-0.5 rounded-full bg-indigo-50 text-indigo-700 border border-indigo-200">
          <Layers className="w-2.5 h-2.5 text-indigo-500" />
          <span>{desig.jobLevelCode} – {desig.jobLevelName}</span>
        </span>
      ),
    },
    {
      key: "employees",
      header: "Employees",
      align: "center",
      render: (desig) => (
        <span
          className={`inline-flex items-center gap-1 text-[10.5px] font-medium px-2 py-0.5 rounded-full ${
            desig.assignedEmployeeCount > 0
              ? "bg-blue-50 text-blue-700 border border-blue-200"
              : "bg-slate-100 text-slate-600"
          }`}
        >
          <Users className="w-2.5 h-2.5" />
          <span>{desig.assignedEmployeeCount}</span>
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (desig) => <StatusBadge status={desig.isActive} />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (desig) => (
        <div className="flex items-center justify-end gap-1">
          <button
            onClick={() => handleOpenEdit(desig)}
            title="Edit designation"
            className="p-1 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded transition-colors"
          >
            <Edit2 className="w-3.5 h-3.5" />
          </button>
          <button
            onClick={() => handleToggleStatus(desig)}
            title={desig.isActive ? "Deactivate designation" : "Activate designation"}
            className={`p-1 rounded transition-colors ${
              desig.isActive
                ? "text-slate-400 hover:text-rose-600 hover:bg-rose-50"
                : "text-slate-400 hover:text-emerald-600 hover:bg-emerald-50"
            }`}
          >
            <Power className="w-3.5 h-3.5" />
          </button>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.DESIGNATIONS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<Briefcase className="w-4 h-4" />}
          breadcrumbs={["Human Resources", "Designations"]}
          pageTitle="Designation Management"
          description="Define job titles, hierarchy job levels, and organizational designations"
          onRefresh={() => {
            void fetchDesignations();
            void fetchDepartments();
            void fetchJobLevels();
          }}
          isRefreshing={loading}
          actions={
            <button
              onClick={handleOpenAdd}
              className="flex items-center gap-1.5 px-2.5 py-1 bg-blue-600 hover:bg-blue-500 text-white rounded-md text-[11px] font-semibold transition-all shadow-xs cursor-pointer"
            >
              <Plus className="w-3.5 h-3.5" />
              <span>Add Designation</span>
            </button>
          }
        />

        {/* Filters and Search Toolbar */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          searchPlaceholder="Search by code, title, department, or job level..."
          count={{ current: filteredDesignations.length, total: designations.length }}
          countLabel="designations"
          filters={
            <div className="flex flex-wrap items-center gap-2">
              <div className="w-[170px]">
                <SmartSelect
                  mode="auto"
                  options={departmentFilterOptions}
                  value={departmentFilter}
                  onValueChange={(val) => setDepartmentFilter(val || "ALL")}
                  placeholder="All Departments"
                  searchPlaceholder="Search departments..."
                  clearable={false}
                  ariaLabel="Filter by Department"
                />
              </div>

              <div className="w-[170px]">
                <SmartSelect
                  mode="auto"
                  options={jobLevelFilterOptions}
                  value={jobLevelFilter}
                  onValueChange={(val) => setJobLevelFilter(val || "ALL")}
                  placeholder="All Job Levels"
                  searchPlaceholder="Search job levels..."
                  clearable={false}
                  ariaLabel="Filter by Job Level"
                />
              </div>

              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="h-8 px-2 text-xs bg-white text-slate-700 border border-slate-200 rounded-md outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Status</option>
                <option value="ACTIVE">Active Only</option>
                <option value="INACTIVE">Inactive Only</option>
              </select>
            </div>
          }
        />

        {/* Data Table */}
        <DataTable
          columns={columns}
          data={filteredDesignations}
          rowKey={(desig, i) => (desig.designationID != null ? `desig-${desig.designationID}` : `desig-idx-${i}`)}
          isLoading={loading}
          emptyTitle="No designations found"
          emptyDescription="Try adjusting your search criteria or add your first organizational designation."
        />

        {/* Add / Edit Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={formData.action === "I" ? "Add New Designation" : "Edit Designation"}
          description={
            formData.action === "I"
              ? "Define a job title, assign its job level rank, and associate with a department."
              : `Update designation properties for code: ${formData.designationCode}`
          }
          onSubmit={handleSubmitForm}
          isSubmitting={saving}
          submitLabel={formData.action === "I" ? "Create Designation" : "Save Changes"}
        >
          <div className="space-y-3">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Designation Code" required>
                <TextInput
                  maxLength={50}
                  required
                  placeholder="e.g. HR-MGR"
                  value={formData.designationCode}
                  onChange={(e) =>
                    setFormData({ ...formData, designationCode: e.target.value.toUpperCase() })
                  }
                  className="uppercase font-mono"
                />
              </FormField>

              <FormField label="Job Level" required>
                <SmartSelect
                  mode="auto"
                  options={modalJobLevelOptions}
                  value={formData.jobLevelID ? String(formData.jobLevelID) : null}
                  onValueChange={(val) =>
                    setFormData({ ...formData, jobLevelID: val ? parseInt(val, 10) : null })
                  }
                  placeholder={jobLevels.length > 0 ? "Select Job Level..." : "No active job levels are available"}
                  searchPlaceholder="Search job levels..."
                  emptyMessage="No active job levels are available. Deploy or activate the Job Level master data first."
                  clearable={false}
                  ariaLabel="Job Level"
                />
              </FormField>
            </div>

            <FormField label="Designation Name" required>
              <TextInput
                maxLength={200}
                required
                placeholder="e.g. Human Resources Manager"
                value={formData.designationName}
                onChange={(e) => setFormData({ ...formData, designationName: e.target.value })}
              />
            </FormField>

            <FormField label="Department Association" description="Leave as Global if this designation can be held in any department.">
              <SmartSelect
                mode="auto"
                options={modalDepartmentOptions}
                value={
                  formData.departmentID !== null && formData.departmentID !== undefined && formData.departmentID > 0
                    ? String(formData.departmentID)
                    : "GLOBAL"
                }
                onValueChange={(val) =>
                  setFormData({
                    ...formData,
                    departmentID: val && val !== "GLOBAL" ? parseInt(val, 10) : null,
                  })
                }
                placeholder="Select Department..."
                searchPlaceholder="Search departments..."
                clearable={false}
                ariaLabel="Department Association"
              />
            </FormField>

            <FormField label="Description">
              <TextArea
                rows={2}
                maxLength={500}
                placeholder="Brief description of responsibilities or requirements..."
                value={formData.description}
                onChange={(e) => setFormData({ ...formData, description: e.target.value })}
              />
            </FormField>

            {formData.action === "U" && (
              <div className="flex items-center gap-2 pt-1">
                <input
                  type="checkbox"
                  id="isActiveToggle"
                  checked={formData.isActive}
                  onChange={(e) => setFormData({ ...formData, isActive: e.target.checked })}
                  className="w-3.5 h-3.5 text-blue-600 rounded border-slate-300 focus:ring-blue-500 cursor-pointer"
                />
                <label htmlFor="isActiveToggle" className="text-xs font-medium text-slate-700 cursor-pointer select-none">
                  Designation is Active
                </label>
              </div>
            )}
          </div>
        </FormDialog>

        {/* Deactivation Confirmation Modal */}
        <ConfirmDialog
          open={Boolean(deactivateTarget)}
          onOpenChange={(open) => !open && setDeactivateTarget(null)}
          title={deactivateTarget?.isActive ? "Deactivate Designation" : "Activate Designation"}
          message={
            deactivateTarget?.isActive ? (
              deactivateTarget.assignedEmployeeCount > 0 ? (
                <span>
                  Action Blocked: There are currently <strong>{deactivateTarget.assignedEmployeeCount} active employee(s)</strong> assigned to this designation. You must reassign these employees before deactivating this designation.
                </span>
              ) : (
                <span>
                  Are you sure you want to deactivate <strong>{deactivateTarget?.designationName}</strong>? Inactive designations cannot be assigned to employees.
                </span>
              )
            ) : (
              <span>
                Are you sure you want to activate <strong>{deactivateTarget?.designationName}</strong>? It will immediately become available for assignment to employees.
              </span>
            )
          }
          confirmLabel={deactivateTarget?.isActive ? "Yes, Deactivate" : "Yes, Activate"}
          variant={deactivateTarget?.isActive ? "danger" : "primary"}
          isLoading={updatingStatus}
          onConfirm={() => {
            if (deactivateTarget && !(deactivateTarget.isActive && deactivateTarget.assignedEmployeeCount > 0)) {
              void confirmStatusChange();
            }
          }}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

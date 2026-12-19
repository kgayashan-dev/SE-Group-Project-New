"use client";
// Renders the job levels page and coordinates its data-loading and user actions.

import { useCallback, useEffect, useState } from "react";
import { Edit2, Layers3, Plus, Power } from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import DarkPageHeader from "@/components/DarkPageHeader";
import AppAlert from "@/components/feedback/AppAlert";
import StatusBadge from "@/components/feedback/StatusBadge";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import FormDialog from "@/components/dialogs/FormDialog";
import FormField from "@/components/forms/FormField";
import TextArea from "@/components/forms/TextArea";
import TextInput from "@/components/forms/TextInput";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { Button, GhostButton, PrimaryButton } from "@/components/ui/button";
import { ACCESS_ID } from "@/utils/access";
import { getAuthHeaders } from "@/utils/auth";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";

interface JobLevel {
  jobLevelID: number;
  jobLevelCode: string;
  jobLevelName: string;
  description: string | null;
  rankOrder: number;
  assignedDesignationCount: number;
  isActive: boolean;
}

interface JobLevelForm {
  action: "I" | "U";
  jobLevelID: number | null;
  jobLevelCode: string;
  jobLevelName: string;
  description: string;
  rankOrder: number;
  isActive: boolean;
}

const EMPTY_FORM: JobLevelForm = {
  action: "I",
  jobLevelID: null,
  jobLevelCode: "",
  jobLevelName: "",
  description: "",
  rankOrder: 1,
  isActive: true,
};

// Converts data through normalize job level into the expected format.
function normalizeJobLevel(raw: Record<string, unknown>): JobLevel {
  return {
    jobLevelID: Number(raw.JobLevelID ?? raw.jobLevelID ?? raw.jobLevelId ?? 0),
    jobLevelCode: String(raw.JobLevelCode ?? raw.jobLevelCode ?? ""),
    jobLevelName: String(raw.JobLevelName ?? raw.jobLevelName ?? ""),
    description: (raw.Description ?? raw.description ?? null) as string | null,
    rankOrder: Number(raw.RankOrder ?? raw.rankOrder ?? 0),
    assignedDesignationCount: Number(raw.AssignedDesignationCount ?? raw.assignedDesignationCount ?? 0),
    isActive: raw.IsActive === true || raw.IsActive === 1 || raw.isActive === true || raw.isActive === 1,
  };
}

// Renders the job level management page interface and coordinates its data and user interactions.
export default function JobLevelManagementPage() {
  const toast = useAppToast();
  const [levels, setLevels] = useState<JobLevel[]>([]);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [searchText, setSearchText] = useState("");
  const [status, setStatus] = useState<"ALL" | "ACTIVE" | "INACTIVE">("ALL");
  const [page, setPage] = useState(1);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalPages, setTotalPages] = useState(0);
  const [formOpen, setFormOpen] = useState(false);
  const [form, setForm] = useState<JobLevelForm>(EMPTY_FORM);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [statusTarget, setStatusTarget] = useState<JobLevel | null>(null);
  const [changingStatus, setChangingStatus] = useState(false);

  const loadLevels = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    try {
      const response = await fetch(`${getApiBaseUrl()}/api/JobLevel/GetJobLevelList`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        signal,
        body: JSON.stringify({
          searchText: searchText.trim() || null,
          isActive: status === "ALL" ? null : status === "ACTIVE",
          pageNumber: page,
          pageSize: 20,
        }),
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok || result.success === false) throw new Error(normalizeApiError(result, "Failed to load job levels."));
      const rows: Record<string, unknown>[] = Array.isArray(result.data) ? result.data : [];
      setLevels(rows.map(normalizeJobLevel));
      setTotalRecords(Number(result.totalRecords ?? 0));
      setTotalPages(Number(result.totalPages ?? 0));
    } catch (error) {
      if (error instanceof DOMException && error.name === "AbortError") return;
      setLevels([]);
      toast.error(normalizeApiError(error, "Failed to load job levels."));
    } finally {
      if (!signal?.aborted) {
        setLoading(false);
        setRefreshing(false);
      }
    }
  }, [page, searchText, status]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadLevels(controller.signal), 250);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadLevels]);

  // Opens the add and prepares its data.
  const openAdd = () => {
    const nextRank = levels.length > 0 ? Math.max(...levels.map((level) => level.rankOrder)) + 1 : 1;
    setForm({ ...EMPTY_FORM, rankOrder: nextRank });
    setFormError(null);
    setFormOpen(true);
  };

  // Opens the edit and prepares its data.
  const openEdit = (level: JobLevel) => {
    setForm({
      action: "U",
      jobLevelID: level.jobLevelID,
      jobLevelCode: level.jobLevelCode,
      jobLevelName: level.jobLevelName,
      description: level.description ?? "",
      rankOrder: level.rankOrder,
      isActive: level.isActive,
    });
    setFormError(null);
    setFormOpen(true);
  };

  // Updates data through save level and keeps the state consistent.
  const saveLevel = async () => {
    const code = form.jobLevelCode.trim().toUpperCase();
    const name = form.jobLevelName.trim();
    if (!code) return setFormError("Job level code is required.");
    if (code.length > 20) return setFormError("Job level code cannot exceed 20 characters.");
    if (!name) return setFormError("Job level name is required.");
    if (name.length > 100) return setFormError("Job level name cannot exceed 100 characters.");
    if (form.description.trim().length > 500) return setFormError("Description cannot exceed 500 characters.");
    if (!Number.isInteger(form.rankOrder) || form.rankOrder <= 0) return setFormError("Rank order must be a positive whole number.");
    if (form.action === "U" && !form.jobLevelID) return setFormError("The selected Job Level ID is missing.");

    setSaving(true);
    setFormError(null);
    try {
      const response = await fetch(`${getApiBaseUrl()}/api/JobLevel/InsertOrUpdateJobLevel`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({
          action: form.action,
          jobLevelId: form.action === "U" ? form.jobLevelID : null,
          jobLevelCode: code,
          jobLevelName: name,
          description: form.description.trim() || null,
          rankOrder: form.rankOrder,
          isActive: form.isActive,
        }),
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok || result.success === false) {
        setFormError(normalizeApiError(result, "Failed to save job level."));
        return;
      }
      setFormOpen(false);
      toast.success(result.message || "Job level saved successfully.");
      await loadLevels();
    } catch (error) {
      setFormError(normalizeApiError(error, "Failed to save job level."));
    } finally {
      setSaving(false);
    }
  };

  // Updates data through change status and keeps the state consistent.
  const changeStatus = async () => {
    if (!statusTarget) return;
    const nextStatus = !statusTarget.isActive;
    setChangingStatus(true);
    try {
      const response = await fetch(`${getApiBaseUrl()}/api/JobLevel/UpdateJobLevelStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify({ jobLevelId: statusTarget.jobLevelID, isActive: nextStatus }),
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok || result.success === false) throw new Error(normalizeApiError(result, "Failed to update job level status."));
      setStatusTarget(null);
      toast.success(result.message || "Job level status updated successfully.");
      await loadLevels();
    } catch (error) {
      toast.error(normalizeApiError(error, "Failed to update job level status."));
    } finally {
      setChangingStatus(false);
    }
  };

  const columns: ColumnDef<JobLevel>[] = [
    {
      key: "level",
      header: "Job Level",
      render: (level) => (
        <div>
          <div className="font-semibold text-slate-900">{level.jobLevelName}</div>
          <span className="font-mono text-[10px] text-slate-500">{level.jobLevelCode}</span>
        </div>
      ),
    },
    { key: "description", header: "Description", render: (level) => <span className="text-slate-600">{level.description || "—"}</span> },
    { key: "rankOrder", header: "Rank", align: "center", render: (level) => <span className="font-semibold text-slate-700">{level.rankOrder}</span> },
    { key: "assignedDesignationCount", header: "Designations", align: "center", render: (level) => <span>{level.assignedDesignationCount}</span> },
    { key: "status", header: "Status", render: (level) => <StatusBadge status={level.isActive} /> },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (level) => (
        <div className="inline-flex gap-1">
          <GhostButton size="icon" onClick={() => openEdit(level)} title="Edit job level" className="h-7 w-7 text-slate-500 hover:bg-blue-50 hover:text-blue-600">
            <Edit2 className="h-3.5 w-3.5" />
          </GhostButton>
          <GhostButton size="icon" onClick={() => setStatusTarget(level)} title={level.isActive ? "Deactivate job level" : "Activate job level"} className="h-7 w-7 text-slate-500 hover:bg-slate-100 hover:text-slate-800">
            <Power className="h-3.5 w-3.5" />
          </GhostButton>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.JOB_LEVELS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<Layers3 className="h-4 w-4 text-blue-400" />}
          breadcrumbs={["Human Resources", "Job Levels"]}
          pageTitle="Job Level Management"
          description="Manage organizational seniority levels used by designations and hierarchy rules."
          onRefresh={() => { setRefreshing(true); void loadLevels(); }}
          isRefreshing={refreshing}
          actions={
            <PrimaryButton size="xs" onClick={openAdd}>
              <Plus /> Add Job Level
            </PrimaryButton>
          }
        />

        {/* Groups the search, filter, and page-level action controls. */}
        <PageToolbar
          searchValue={searchText}
          onSearchChange={(value) => { setSearchText(value); setPage(1); }}
          searchPlaceholder="Search by code, name, or description..."
          count={{ current: levels.length, total: totalRecords }}
          countLabel="job levels"
          filters={
            <select value={status} onChange={(event) => { setStatus(event.target.value as typeof status); setPage(1); }} className="h-8 rounded-md border border-slate-200 bg-white px-2 text-xs text-slate-700">
              <option value="ALL">All Statuses</option>
              <option value="ACTIVE">Active Only</option>
              <option value="INACTIVE">Inactive Only</option>
            </select>
          }
        />

        {/* Displays the current records with the configured columns, loading state, and row actions. */}
        <DataTable
          columns={columns}
          data={levels}
          rowKey={(level) => level.jobLevelID}
          isLoading={loading}
          emptyTitle="No job levels found"
          emptyDescription={searchText || status !== "ALL" ? "Try changing the search or status filter." : "Add the first job level to begin."}
        />

        {totalPages > 1 && (
          <div className="flex items-center justify-between rounded-lg border border-slate-200 bg-white px-3 py-2 text-xs">
            <span className="text-slate-500">Page {page} of {totalPages}</span>
            <div className="flex gap-2">
              <Button type="button" size="sm" variant="outline" disabled={page <= 1 || loading} onClick={() => setPage((value) => value - 1)}>Previous</Button>
              <Button type="button" size="sm" variant="outline" disabled={page >= totalPages || loading} onClick={() => setPage((value) => value + 1)}>Next</Button>
            </div>
          </div>
        )}

        {/* Presents the form used to create or update a record. */}
        <FormDialog
          open={formOpen}
          onOpenChange={setFormOpen}
          title={form.action === "I" ? "Add Job Level" : "Edit Job Level"}
          description="Configure the code, display name, and hierarchy rank."
          onSubmit={saveLevel}
          isSubmitting={saving}
          submitLabel={form.action === "I" ? "Create Job Level" : "Save Changes"}
        >
          <div className="space-y-3">
            {formError && <AppAlert variant="error" message={formError} onDismiss={() => setFormError(null)} />}
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <FormField label="Job Level Code" required>
                <TextInput value={form.jobLevelCode} maxLength={20} onChange={(event) => setForm((value) => ({ ...value, jobLevelCode: event.target.value.toUpperCase() }))} placeholder="e.g. L7" />
              </FormField>
              <FormField label="Rank Order" required>
                <TextInput type="number" min={1} step={1} value={form.rankOrder} onChange={(event) => setForm((value) => ({ ...value, rankOrder: Number(event.target.value) }))} />
              </FormField>
            </div>
            <FormField label="Job Level Name" required>
              <TextInput value={form.jobLevelName} maxLength={100} onChange={(event) => setForm((value) => ({ ...value, jobLevelName: event.target.value }))} placeholder="e.g. Vice President" />
            </FormField>
            <FormField label="Description">
              <TextArea value={form.description} maxLength={500} rows={3} onChange={(event) => setForm((value) => ({ ...value, description: event.target.value }))} placeholder="Describe the seniority or responsibility represented by this level." />
            </FormField>
            <label className="flex items-center gap-2 text-xs text-slate-700">
              <input type="checkbox" checked={form.isActive} onChange={(event) => setForm((value) => ({ ...value, isActive: event.target.checked }))} className="h-4 w-4 rounded border-slate-300 text-blue-600" />
              Active and available for designation assignment
            </label>
          </div>
        </FormDialog>

        {/* Asks the user to confirm this potentially consequential action. */}
        <ConfirmDialog
          open={Boolean(statusTarget)}
          onOpenChange={(open) => { if (!open) setStatusTarget(null); }}
          title={statusTarget?.isActive ? "Deactivate Job Level" : "Activate Job Level"}
          message={statusTarget ? `${statusTarget.isActive ? "Deactivate" : "Activate"} “${statusTarget.jobLevelCode} – ${statusTarget.jobLevelName}”? Active designation assignments prevent deactivation.` : ""}
          confirmLabel={statusTarget?.isActive ? "Deactivate" : "Activate"}
          variant={statusTarget?.isActive ? "warning" : "primary"}
          isLoading={changingStatus}
          onConfirm={changeStatus}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

"use client";
// Renders the settings page and coordinates its data-loading and user actions.

import React, { useEffect, useState, useCallback, useMemo } from "react";
import {
  Building2,
  Sliders,
  ShieldCheck,
  Bell,
  Network,
  FileCheck2,
  Binary,
  History,
  Activity,
  RefreshCw,
  Save,
  Plus,
  Edit2,
  Eye,
  Info,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import { usePermissions } from "@/Contexts/PermissionContext";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import { useAppToast } from "@/Contexts/ToastContext";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { Pagination } from "@/components/data/Pagination";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { ConfirmDialog } from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import NumberInput from "@/components/forms/NumberInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { StandardSelect, SearchableSelect } from "@/components/select";
import { normalizeApiError } from "@/utils/error";
import { cn } from "@/lib/utils";
import NotificationSettingsTab from "@/components/NotificationSettingsTab";
import { formatDisplayDate, formatDisplayDateTime } from "@/utils/datetime";

// ============================================================================
// TypeScript Interfaces
// ============================================================================

interface SystemOverview {
  isCompanyConfigured: boolean;
  companyName: string | null;
  companyCode: string | null;
  currencyCode: string;
  timeZone: string;
  passwordExpiryDays: number;
  maximumFailedLoginAttempts: number;
  enableInAppNotifications: boolean;
  enableEmailNotifications: boolean;
  activeIntegrationsCount: number;
  totalIntegrationsCount: number;
  maximumUploadSizeMB: number;
  activeSequencesCount: number;
  lastSettingsChangeDate: string | null;
  lastSettingsChangeBy: string | null;
  lastSettingsChangeSection: string | null;
}

interface CompanySettings {
  companySettingID: number;
  companyCode: string;
  companyName: string;
  registrationNumber: string | null;
  taxIdentificationNumber: string | null;
  addressLine1: string | null;
  addressLine2: string | null;
  city: string | null;
  district: string | null;
  country: string | null;
  postalCode: string | null;
  phone: string | null;
  email: string | null;
  website: string | null;
  logoPath: string | null;
  reportFooterText: string | null;
  payslipFooterText: string | null;
  currencyCode: string;
  currencySymbol: string;
  isActive: boolean;
}

interface GeneralSettings {
  generalSettingID: number;
  timeZone: string;
  currencyCode: string;
  currencySymbol: string;
  localeCode: string;
  dateFormat: string;
  timeFormat: string;
  firstDayOfWeek: string;
  financialYearStartMonth: number;
  defaultPageSize: number;
  defaultExportRowLimit: number;
  isActive: boolean;
}

interface SecuritySettings {
  securitySettingID: number;
  maximumFailedLoginAttempts: number;
  sessionTimeoutMinutes: number;
  passwordExpiryDays: number;
  passwordChangeReminderDays: number;
  minimumPasswordLength: number;
  requireUppercase: boolean;
  requireLowercase: boolean;
  requireNumber: boolean;
  requireSpecialCharacter: boolean;
  passwordHistoryCount: number;
  temporaryLockoutMinutes: number;
  allowPermanentLockout: boolean;
  requireRecentAuthForSensitiveOps: boolean;
  recentAuthWindowMinutes: number;
  isActive: boolean;
}

interface IntegrationSetting {
  integrationSettingID: number;
  integrationCode: string;
  integrationName: string;
  integrationType: string;
  isEnabled: boolean;
  endpointUrl: string | null;
  synchronizationIntervalMinutes: number;
  lastSuccessfulSyncDate: string | null;
  lastFailedSyncDate: string | null;
  lastFailureSummary: string | null;
  configurationStatus: string;
  isActive: boolean;
}

interface DocumentPolicies {
  documentPolicyID: number;
  maximumUploadSizeMB: number;
  allowedLeaveDocumentExtensions: string;
  allowedAttendanceDocumentExtensions: string;
  documentRetentionDays: number;
  reportMaximumExportRows: number;
  storageProvider: string;
  isActive: boolean;
}

interface NumberSequence {
  sequenceID: number;
  sequenceCode: string;
  sequenceName: string;
  prefixFormat: string;
  currentNumber: number;
  numberPadding: number;
  resetFrequency: string;
  lastResetYear: number | null;
  lastResetMonth: number | null;
  isActive: boolean;
}

interface AuditRecord {
  settingAuditID: number;
  settingSection: string;
  settingRecordID: number | null;
  actionType: string;
  newValues: string | null;
  changedColumns: string | null;
  changedBy: string;
  changedDate: string;
  ipAddress: string | null;
}
/** Checks whether the supplied value is a valid UUID. */
const isUuid = (val?: string | null): boolean =>
  !!val && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(val.trim());
/** Formats an audit actor identifier into a readable display name. */
const formatActorName = (val?: string | null): string => {
  if (!val || !val.trim()) return "System";
  return isUuid(val) ? "System User" : val;
};

type TabKey =
  | "overview"
  | "company"
  | "general"
  | "security"
  | "notifications"
  | "integrations"
  | "documents"
  | "sequences"
  | "audit";

// ============================================================================
// Safe API Fetch Helper
// ============================================================================

interface ApiResponse<T = unknown> {
  ok: boolean;
  success: boolean;
  data: T;
  message?: string;
  isHealthy?: boolean;
}
/** Requests JSON data and converts unsuccessful responses into consistent errors. */
async function safeFetchJson<T = unknown>(
  input: RequestInfo | URL,
  init?: RequestInit
): Promise<ApiResponse<T>> {
  try {
    const res = await fetch(input, init);
    let json: Record<string, unknown> | null = null;

    try {
      json = (await res.json()) as Record<string, unknown>;
    } catch {
      json = null;
    }

    if (res.ok && json && (json.success === undefined || json.success === true)) {
      return {
        ok: true,
        success: true,
        data: (json.data !== undefined ? json.data : json) as T,
        message: typeof json.message === "string" ? json.message : undefined,
        isHealthy: typeof json.isHealthy === "boolean" ? json.isHealthy : undefined,
      };
    }

    let defaultErrorMessage = `Request failed (HTTP ${res.status}).`;
    if (res.status === 404) {
      defaultErrorMessage = "Settings endpoint was not found on backend (HTTP 404). Please restart the backend API server ('dotnet run') to activate the newly compiled SystemSettingsController.";
    } else if (res.status === 401) {
      defaultErrorMessage = "Authentication session expired or required. Please log in again.";
    } else if (res.status === 403) {
      defaultErrorMessage = "Access Denied: You do not have permission to access or modify this settings subsystem.";
    } else if (res.status >= 500) {
      defaultErrorMessage = `Internal Server Error (HTTP ${res.status}). Please check backend service logs.`;
    }

    const message = (json && (typeof json.message === "string" ? json.message : typeof json.error === "string" ? json.error : null)) || defaultErrorMessage;

    return {
      ok: false,
      success: false,
      data: (json?.data ?? null) as T,
      message,
    };
  } catch (err: unknown) {
    const errMessage = err instanceof Error ? err.message : "An unexpected network error occurred.";
    return {
      ok: false,
      success: false,
      data: null as T,
      message: err instanceof TypeError
        ? `Cannot connect to backend API server at ${getApiBaseUrl()}. Please verify the backend is running.`
        : errMessage,
    };
  }
}

// ============================================================================
// Main Page Component
// ============================================================================

export default function SystemSettingsPage() {
  const { hasPermission } = usePermissions();

  // Tab State
  const [activeTab, setActiveTab] = useState<TabKey>("overview");
  const toast = useAppToast();
  const setPageAlert = useCallback((val: { type: "success" | "error" | "warning" | "info"; text: string } | null) => {
    if (val) {
      if (val.type === "success") {
        toast.success(val.text);
      } else if (val.type === "warning") {
        toast.warning(val.text);
      } else if (val.type === "info") {
        toast.info(val.text);
      } else {
        toast.error(val.text);
      }
    }
  }, [toast]);

  // Subsystem Data States
  const [overview, setOverview] = useState<SystemOverview | null>(null);
  const [company, setCompany] = useState<CompanySettings | null>(null);
  const [general, setGeneral] = useState<GeneralSettings | null>(null);
  const [security, setSecurity] = useState<SecuritySettings | null>(null);
  const [integrations, setIntegrations] = useState<IntegrationSetting[]>([]);
  const [documents, setDocuments] = useState<DocumentPolicies | null>(null);
  const [sequences, setSequences] = useState<NumberSequence[]>([]);
  const [auditList, setAuditList] = useState<AuditRecord[]>([]);
  const [auditTotal, setAuditTotal] = useState(0);
  const [auditPage, setAuditPage] = useState(1);
  const [auditSection, setAuditSection] = useState<string>("");
  const [auditSearch, setAuditSearch] = useState<string>("");

  // Loading States
  const [loadingTab, setLoadingTab] = useState<boolean>(false);
  const [savingTab, setSavingTab] = useState<boolean>(false);
  const [checkingHealthCode, setCheckingHealthCode] = useState<string | null>(null);

  // Dirty State Flags
  const [dirtyTabs, setDirtyTabs] = useState<Record<string, boolean>>({});

  // Modals & Dialogs
  const [securityConfirmOpen, setSecurityConfirmOpen] = useState(false);
  const [integrationModalOpen, setIntegrationModalOpen] = useState(false);
  const [selectedIntegration, setSelectedIntegration] = useState<IntegrationSetting | null>(null);
  const [sequenceModalOpen, setSequenceModalOpen] = useState(false);
  const [selectedSequence, setSelectedSequence] = useState<Partial<NumberSequence> | null>(null);
  const [previewNumber, setPreviewNumber] = useState<{ code: string; preview: string } | null>(null);

  // Mark tab dirty helper
  const markDirty = (tab: TabKey) => {
    setDirtyTabs((prev) => ({ ...prev, [tab]: true }));
  };

  // Safely completes the clear dirty operation.
  const clearDirty = (tab: TabKey) => {
    setDirtyTabs((prev) => ({ ...prev, [tab]: false }));
  };

  // ==========================================================================
  // Fetch Functions
  // ==========================================================================

  const fetchOverview = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<SystemOverview>(`${getApiBaseUrl()}/api/SystemSettings/overview`, { credentials: "include" });
      if (res.ok && res.data) {
        setOverview(res.data);
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load system overview." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Failed to connect to system settings service.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchCompany = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<CompanySettings>(`${getApiBaseUrl()}/api/SystemSettings/company`, { credentials: "include" });
      if (res.ok && res.data) {
        setCompany(res.data);
        clearDirty("company");
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load company profile." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching company profile.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchGeneral = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<GeneralSettings>(`${getApiBaseUrl()}/api/SystemSettings/general`, { credentials: "include" });
      if (res.ok && res.data) {
        setGeneral(res.data);
        clearDirty("general");
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load general settings." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching general settings.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchSecurity = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<SecuritySettings>(`${getApiBaseUrl()}/api/SystemSettings/security`, { credentials: "include" });
      if (res.ok && res.data) {
        setSecurity(res.data);
        clearDirty("security");
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load security policies." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching security policies.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchIntegrations = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<IntegrationSetting[]>(`${getApiBaseUrl()}/api/SystemSettings/integrations`, { credentials: "include" });
      if (res.ok) {
        setIntegrations(Array.isArray(res.data) ? res.data : []);
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load integrations." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching integrations.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchDocuments = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<DocumentPolicies>(`${getApiBaseUrl()}/api/SystemSettings/documents`, { credentials: "include" });
      if (res.ok && res.data) {
        setDocuments(res.data);
        clearDirty("documents");
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load document policies." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching document policies.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchSequences = useCallback(async () => {
    setLoadingTab(true);
    try {
      const res = await safeFetchJson<NumberSequence[]>(`${getApiBaseUrl()}/api/SystemSettings/sequences`, { credentials: "include" });
      if (res.ok) {
        setSequences(Array.isArray(res.data) ? res.data : []);
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load number sequences." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching number sequences.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  const fetchAudit = useCallback(async (page = 1, section = "", search = "") => {
    setLoadingTab(true);
    try {
      const params = new URLSearchParams({
        page: String(page),
        pageSize: "15",
      });
      if (section) params.append("section", section);
      if (search) params.append("search", search);

      const res = await safeFetchJson<{ items: AuditRecord[]; totalCount: number }>(`${getApiBaseUrl()}/api/SystemSettings/audit?${params.toString()}`, { credentials: "include" });
      if (res.ok && res.data) {
        setAuditList(res.data?.items || []);
        setAuditTotal(res.data?.totalCount || 0);
        setAuditPage(page);
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to load audit history." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Network error fetching audit history.") });
    } finally {
      setLoadingTab(false);
    }
  }, []);

  // Dispatch fetch based on active tab
  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load data.
    async function loadData() {
      await Promise.resolve();
      if (ignore) return;
      if (activeTab === "overview") void fetchOverview();
      else if (activeTab === "company") void fetchCompany();
      else if (activeTab === "general") void fetchGeneral();
      else if (activeTab === "security") void fetchSecurity();
      else if (activeTab === "integrations") void fetchIntegrations();
      else if (activeTab === "documents") void fetchDocuments();
      else if (activeTab === "sequences") void fetchSequences();
      else if (activeTab === "audit") void fetchAudit(1, auditSection, auditSearch);
    }
    void loadData();
    return () => {
      ignore = true;
    };
  }, [activeTab, fetchOverview, fetchCompany, fetchGeneral, fetchSecurity, fetchIntegrations, fetchDocuments, fetchSequences, fetchAudit, auditSection, auditSearch]);

  // Tab switcher with unsaved warning
  const handleTabChange = (targetTab: TabKey) => {
    if (dirtyTabs[activeTab]) {
      const confirmLeave = window.confirm("You have unsaved changes in the current tab. Are you sure you want to discard them and switch tabs?");
      if (!confirmLeave) return;
    }
    setPageAlert(null);
    setActiveTab(targetTab);
  };

  // ==========================================================================
  // Save Handlers
  // ==========================================================================

  const handleSaveCompany = async () => {
    if (!company) return;
    setSavingTab(true);
    setPageAlert(null);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/company`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(company),
      });
      if (res.ok) {
        setPageAlert({ type: "success", text: res.message || "Company profile saved successfully." });
        clearDirty("company");
        void fetchCompany();
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to save company profile." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error saving company profile.") });
    } finally {
      setSavingTab(false);
    }
  };

  // Handles the save general workflow.
  const handleSaveGeneral = async () => {
    if (!general) return;
    setSavingTab(true);
    setPageAlert(null);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/general`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(general),
      });
      if (res.ok) {
        setPageAlert({ type: "success", text: res.message || "General settings saved successfully." });
        clearDirty("general");
        void fetchGeneral();
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to save general settings." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error saving general settings.") });
    } finally {
      setSavingTab(false);
    }
  };

  // Handles the confirm security save workflow.
  const handleConfirmSecuritySave = async () => {
    if (!security) return;
    setSavingTab(true);
    setSecurityConfirmOpen(false);
    setPageAlert(null);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/security`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(security),
      });
      if (res.ok) {
        setPageAlert({ type: "success", text: res.message || "Security policies updated successfully." });
        clearDirty("security");
        void fetchSecurity();
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to save security settings." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error saving security settings.") });
    } finally {
      setSavingTab(false);
    }
  };

  // Handles the save documents workflow.
  const handleSaveDocuments = async () => {
    if (!documents) return;
    setSavingTab(true);
    setPageAlert(null);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/documents`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(documents),
      });
      if (res.ok) {
        setPageAlert({ type: "success", text: res.message || "Document policies saved successfully." });
        clearDirty("documents");
        void fetchDocuments();
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to save document policies." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error saving document policies.") });
    } finally {
      setSavingTab(false);
    }
  };

  // Handles the run health check workflow.
  const handleRunHealthCheck = async (code: string) => {
    setCheckingHealthCode(code);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/integrations/${code}/health-check`, {
        method: "POST",
        credentials: "include",
      });
      if (res.ok) {
        setPageAlert({
          type: res.isHealthy ? "success" : "warning",
          text: `[${code}] ${res.message || "Health check finished."}`,
        });
        void fetchIntegrations();
      } else {
        setPageAlert({ type: "error", text: res.message || "Health check failed." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error running integration health check.") });
    } finally {
      setCheckingHealthCode(null);
    }
  };

  // Handles the save integration modal workflow.
  const handleSaveIntegrationModal = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedIntegration) return;
    setSavingTab(true);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/integrations`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(selectedIntegration),
      });
      if (res.ok) {
        setPageAlert({ type: "success", text: "Integration updated successfully." });
        setIntegrationModalOpen(false);
        void fetchIntegrations();
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to update integration." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error saving integration.") });
    } finally {
      setSavingTab(false);
    }
  };

  // Handles the preview sequence workflow.
  const handlePreviewSequence = async (code: string) => {
    try {
      const res = await safeFetchJson<{ generatedNumber: string }>(`${getApiBaseUrl()}/api/SystemSettings/sequences/${code}/preview`, { credentials: "include" });
      if (res.ok && res.data) {
        setPreviewNumber({ code, preview: res.data.generatedNumber || "N/A" });
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to preview sequence." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error previewing sequence.") });
    }
  };

  // Handles the save sequence modal workflow.
  const handleSaveSequenceModal = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedSequence) return;
    setSavingTab(true);
    try {
      const res = await safeFetchJson(`${getApiBaseUrl()}/api/SystemSettings/sequences`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(selectedSequence),
      });
      if (res.ok) {
        setPageAlert({ type: "success", text: "Number sequence saved successfully." });
        setSequenceModalOpen(false);
        void fetchSequences();
      } else {
        setPageAlert({ type: "error", text: res.message || "Failed to save number sequence." });
      }
    } catch (err) {
      setPageAlert({ type: "error", text: normalizeApiError(err, "Error saving sequence.") });
    } finally {
      setSavingTab(false);
    }
  };

  // ==========================================================================
  // Permitted Tabs Calculation
  // ==========================================================================

  const tabItems = useMemo(() => {
    const list: { key: TabKey; label: string; icon: React.ReactNode; accessId: number }[] = [
      { key: "overview", label: "Overview", icon: <Activity className="w-4 h-4" />, accessId: ACCESS_ID.SYSTEM_SETTINGS },
      { key: "company", label: "Company Profile", icon: <Building2 className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_COMPANY_PROFILE },
      { key: "general", label: "General Settings", icon: <Sliders className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_GENERAL_SETTINGS },
      { key: "security", label: "Security Policies", icon: <ShieldCheck className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_SECURITY_SETTINGS },
      { key: "notifications", label: "Notifications", icon: <Bell className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_NOTIFICATION_SETTINGS },
      { key: "integrations", label: "Integrations", icon: <Network className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_INTEGRATION_SETTINGS },
      { key: "documents", label: "Document Policies", icon: <FileCheck2 className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_DOCUMENT_POLICIES },
      { key: "sequences", label: "Number Sequences", icon: <Binary className="w-4 h-4" />, accessId: ACCESS_ID.MANAGE_NUMBER_SEQUENCES },
      { key: "audit", label: "Audit History", icon: <History className="w-4 h-4" />, accessId: ACCESS_ID.VIEW_SETTINGS_AUDIT },
    ];

    // Filter permitted
    return list.filter((item) => hasPermission(item.accessId) || hasPermission(ACCESS_ID.SYSTEM_SETTINGS));
  }, [hasPermission]);

  // Options helpers
  const timeZoneOptions = [
    { value: "Asia/Colombo", label: "Asia/Colombo (UTC+05:30)" },
    { value: "UTC", label: "UTC (Coordinated Universal Time)" },
    { value: "Asia/Kolkata", label: "Asia/Kolkata (UTC+05:30)" },
    { value: "Asia/Singapore", label: "Asia/Singapore (UTC+08:00)" },
    { value: "Europe/London", label: "Europe/London (UTC+00:00 / BST)" },
    { value: "America/New_York", label: "America/New_York (UTC-05:00 / EDT)" },
  ];

  const dateFormatOptions = [
    { value: "dd-MMM-yyyy", label: "dd-MMM-yyyy (e.g. 08-Nov-2026)" },
    { value: "yyyy-MM-dd", label: "yyyy-MM-dd (e.g. 2026-11-08)" },
    { value: "dd/MM/yyyy", label: "dd/MM/yyyy (e.g. 08/11/2026)" },
    { value: "MM/dd/yyyy", label: "MM/dd/yyyy (e.g. 11/08/2026)" },
  ];

  const timeFormatOptions = [
    { value: "HH:mm", label: "24-Hour (e.g. 14:30)" },
    { value: "hh:mm a", label: "12-Hour AM/PM (e.g. 02:30 PM)" },
  ];

  const firstDayOptions = [
    { value: "MONDAY", label: "Monday" },
    { value: "SUNDAY", label: "Sunday" },
    { value: "SATURDAY", label: "Saturday" },
  ];

  const monthOptions = [
    { value: "1", label: "January (01)" },
    { value: "2", label: "February (02)" },
    { value: "3", label: "March (03)" },
    { value: "4", label: "April (04)" },
    { value: "5", label: "May (05)" },
    { value: "6", label: "June (06)" },
    { value: "7", label: "July (07)" },
    { value: "8", label: "August (08)" },
    { value: "9", label: "September (09)" },
    { value: "10", label: "October (10)" },
    { value: "11", label: "November (11)" },
    { value: "12", label: "December (12)" },
  ];

  const resetOptions = [
    { value: "NEVER", label: "Never (Continuous)" },
    { value: "YEARLY", label: "Yearly (Reset every Jan 1st)" },
    { value: "MONTHLY", label: "Monthly (Reset on 1st of month)" },
  ];

  // Sequence table columns
  const sequenceColumns: ColumnDef<NumberSequence>[] = [
    {
      key: "sequenceCode",
      header: "Code",
      render: (row) => <span className="font-mono font-semibold text-slate-800">{row.sequenceCode}</span>,
    },
    {
      key: "sequenceName",
      header: "Sequence Name",
      render: (row) => <span className="font-medium text-slate-700">{row.sequenceName}</span>,
    },
    {
      key: "prefixFormat",
      header: "Format Template",
      render: (row) => <span className="font-mono text-xs bg-slate-100 px-2 py-0.5 rounded text-slate-700">{row.prefixFormat}</span>,
    },
    {
      key: "currentNumber",
      header: "Current Value",
      render: (row) => <span className="font-mono font-medium text-slate-800">{row.currentNumber}</span>,
    },
    {
      key: "numberPadding",
      header: "Padding",
      render: (row) => <span className="text-xs text-slate-600">{row.numberPadding} digits</span>,
    },
    {
      key: "resetFrequency",
      header: "Reset Rule",
      render: (row) => <StatusBadge status={row.resetFrequency === "NEVER" ? "info" : "warning"} label={row.resetFrequency} />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (row) => (
        <div className="flex items-center justify-end gap-1.5">
          <SecondaryButton
            size="sm"
            onClick={() => void handlePreviewSequence(row.sequenceCode)}
            title="Preview next generated code"
          >
            <Eye className="w-3.5 h-3.5 mr-1" /> Preview
          </SecondaryButton>
          {hasPermission(ACCESS_ID.MANAGE_NUMBER_SEQUENCES) && (
            <SecondaryButton
              size="sm"
              onClick={() => {
                setSelectedSequence(row);
                setSequenceModalOpen(true);
              }}
              title="Edit sequence configuration"
            >
              <Edit2 className="w-3.5 h-3.5 mr-1" /> Edit
            </SecondaryButton>
          )}
        </div>
      ),
    },
  ];

  // Audit table columns
  const auditColumns: ColumnDef<AuditRecord>[] = [
    {
      key: "changedDate",
      header: "Date & Time",
      render: (row) => <span className="text-xs text-slate-600 font-mono">{formatDisplayDateTime(row.changedDate)}</span>,
    },
    {
      key: "settingSection",
      header: "Section",
      render: (row) => <StatusBadge status="neutral" label={row.settingSection} />,
    },
    {
      key: "actionType",
      header: "Action",
      render: (row) => (
        <StatusBadge
          status={row.actionType === "INSERT" ? "success" : row.actionType === "UPDATE" ? "info" : "neutral"}
          label={row.actionType}
        />
      ),
    },
    {
      key: "newValues",
      header: "Mutation Summary",
      render: (row) => <span className="text-xs text-slate-700 font-mono line-clamp-1">{row.newValues || "—"}</span>,
    },
    {
      key: "changedBy",
      header: "Changed By",
      render: (row) => <span className="font-medium text-slate-800 text-xs">{formatActorName(row.changedBy)}</span>,
    },
    {
      key: "ipAddress",
      header: "Client IP",
      render: (row) => <span className="font-mono text-xs text-slate-500">{row.ipAddress || "—"}</span>,
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.SYSTEM_SETTINGS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Page Header */}
        <DarkPageHeader
          breadcrumbs={["Operations", "System Settings"]}
          pageTitle="System Settings"
          description="Configure organization-wide application, security, notification and integration policies."
        />

        <div className="space-y-6 pt-2">

          {/* Navigation Tabs Bar */}
          <div className="border-b border-slate-200 bg-white rounded-t-xl px-2 pt-2 shadow-2xs overflow-x-auto scrollbar-thin">
            <nav className="flex space-x-1 min-w-max" aria-label="Settings Subsystems">
              {tabItems.map((item) => {
                const isActive = activeTab === item.key;
                const isDirty = !!dirtyTabs[item.key];
                return (
                  <button
                    key={item.key}
                    onClick={() => handleTabChange(item.key)}
                    className={cn(
                      "flex items-center gap-2 px-3.5 py-2.5 text-xs font-semibold rounded-t-lg transition-colors border-b-2 focus:outline-none",
                      isActive
                        ? "border-blue-600 text-blue-700 bg-blue-50/50"
                        : "border-transparent text-slate-600 hover:text-slate-900 hover:bg-slate-50"
                    )}
                  >
                    {item.icon}
                    <span>{item.label}</span>
                    {isDirty && (
                      <span className="w-2 h-2 rounded-full bg-amber-500" title="Unsaved changes" />
                    )}
                  </button>
                );
              })}
            </nav>
          </div>

          {/* Tab 1: Overview */}
          {activeTab === "overview" && (
            <div className="space-y-6">
              <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4">
                {/* Company Status */}
                <AppCard title="Company Profile" className="relative">
                  <div className="space-y-2">
                    <div className="flex items-center justify-between">
                      <span className="text-xs text-slate-500">Corporate Identity</span>
                      <StatusBadge
                        status={overview?.isCompanyConfigured ? "success" : "warning"}
                        label={overview?.isCompanyConfigured ? "Configured" : "Action Required"}
                      />
                    </div>
                    <div className="text-base font-semibold text-slate-900 truncate">
                      {overview?.companyName || "No Company Profile"}
                    </div>
                    <p className="text-[11px] text-slate-500">
                      Code: <span className="font-mono font-medium">{overview?.companyCode || "N/A"}</span> • {overview?.currencyCode || "LKR"}
                    </p>
                  </div>
                </AppCard>

                {/* Security Policy Status */}
                <AppCard title="Security Governance">
                  <div className="space-y-2">
                    <div className="flex items-center justify-between">
                      <span className="text-xs text-slate-500">Password Policy</span>
                      <StatusBadge status="info" label="Active" />
                    </div>
                    <div className="text-base font-semibold text-slate-900">
                      {overview?.passwordExpiryDays ? `${overview.passwordExpiryDays} Days Expiry` : "No Expiry"}
                    </div>
                    <p className="text-[11px] text-slate-500">
                      Max Failed Logins: <span className="font-medium text-slate-800">{overview?.maximumFailedLoginAttempts || 3}</span>
                    </p>
                  </div>
                </AppCard>

                {/* Integration Health */}
                <AppCard title="Integration Gateway">
                  <div className="space-y-2">
                    <div className="flex items-center justify-between">
                      <span className="text-xs text-slate-500">Subsystems</span>
                      <StatusBadge
                        status={overview && overview.activeIntegrationsCount > 0 ? "success" : "neutral"}
                        label={`${overview?.activeIntegrationsCount || 0} / ${overview?.totalIntegrationsCount || 0} Enabled`}
                      />
                    </div>
                    <div className="text-base font-semibold text-slate-900">
                      Biometric & CBSL Sync
                    </div>
                    <p className="text-[11px] text-slate-500">
                      Document Archive & Email Service
                    </p>
                  </div>
                </AppCard>

                {/* Last Change Audit */}
                <AppCard title="Configuration Audit">
                  <div className="space-y-2">
                    <div className="flex items-center justify-between">
                      <span className="text-xs text-slate-500">Latest Mutation</span>
                      <StatusBadge status="neutral" label={overview?.lastSettingsChangeSection || "SYSTEM"} />
                    </div>
                    <div className="text-xs font-medium text-slate-900 truncate">
                      By {formatActorName(overview?.lastSettingsChangeBy)}
                    </div>
                    <p className="text-[11px] text-slate-500 font-mono">
                      {overview?.lastSettingsChangeDate ? formatDisplayDate(overview.lastSettingsChangeDate) : "Initial Setup"}
                    </p>
                  </div>
                </AppCard>
              </div>

              {/* Informational Guidance Alert */}
              <div className="p-4 bg-slate-50 border border-slate-200 rounded-xl flex items-start gap-3">
                <Info className="w-5 h-5 text-blue-600 mt-0.5 shrink-0" />
                <div className="space-y-1">
                  <h4 className="text-xs font-semibold text-slate-900">Enterprise Operations System Configuration Scope</h4>
                  <p className="text-xs text-slate-600 leading-relaxed">
                    This module governs centralized, non-transactional system parameters. Business rules relating to
                    Leave policies, Attendance work shifts, and Payroll calculation models remain strictly isolated in their respective domain modules.
                  </p>
                </div>
              </div>
            </div>
          )}

          {/* Tab 2: Company Profile */}
          {activeTab === "company" && company && (
            /* Groups related information and controls into a visual section. */
            <AppCard
              title="Primary Company Organization Profile"
              footer={
                <div className="flex items-center justify-between w-full">
                  <span className="text-xs text-slate-500">
                    {dirtyTabs["company"] ? "Unsaved changes detected" : "All fields up to date"}
                  </span>
                  {hasPermission(ACCESS_ID.MANAGE_COMPANY_PROFILE) && (
                    <PrimaryButton
                      onClick={() => void handleSaveCompany()}
                      disabled={!dirtyTabs["company"] || savingTab}
                    >
                      <Save className="w-4 h-4 mr-1.5" /> Save Company Profile
                    </PrimaryButton>
                  )}
                </div>
              }
            >
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <FormField label="Company Code" required description="Unique organizational identifier">
                  <TextInput
                    value={company.companyCode}
                    onChange={(e) => {
                      setCompany({ ...company, companyCode: e.target.value.toUpperCase() });
                      markDirty("company");
                    }}
                    placeholder="e.g. SE_CORP"
                  />
                </FormField>

                <FormField label="Company Legal Name" required description="Appears on official reports & payslips">
                  <TextInput
                    value={company.companyName}
                    onChange={(e) => {
                      setCompany({ ...company, companyName: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. SE Enterprise Solutions (Pvt) Ltd"
                  />
                </FormField>

                <FormField label="Registration Number" description="Business registration reference">
                  <TextInput
                    value={company.registrationNumber || ""}
                    onChange={(e) => {
                      setCompany({ ...company, registrationNumber: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. PV-00234567"
                  />
                </FormField>

                <FormField label="Tax Identification Number (TIN)" description="Corporate tax reference">
                  <TextInput
                    value={company.taxIdentificationNumber || ""}
                    onChange={(e) => {
                      setCompany({ ...company, taxIdentificationNumber: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. TIN-9876543210"
                  />
                </FormField>

                <FormField label="Address Line 1">
                  <TextInput
                    value={company.addressLine1 || ""}
                    onChange={(e) => {
                      setCompany({ ...company, addressLine1: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="Street or building number"
                  />
                </FormField>

                <FormField label="Address Line 2">
                  <TextInput
                    value={company.addressLine2 || ""}
                    onChange={(e) => {
                      setCompany({ ...company, addressLine2: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="Suite, floor, or complex"
                  />
                </FormField>

                <FormField label="City">
                  <TextInput
                    value={company.city || ""}
                    onChange={(e) => {
                      setCompany({ ...company, city: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. Colombo"
                  />
                </FormField>

                <FormField label="District">
                  <TextInput
                    value={company.district || ""}
                    onChange={(e) => {
                      setCompany({ ...company, district: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. Colombo"
                  />
                </FormField>

                <FormField label="Country">
                  <TextInput
                    value={company.country || ""}
                    onChange={(e) => {
                      setCompany({ ...company, country: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. Sri Lanka"
                  />
                </FormField>

                <FormField label="Postal Code">
                  <TextInput
                    value={company.postalCode || ""}
                    onChange={(e) => {
                      setCompany({ ...company, postalCode: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="e.g. 00100"
                  />
                </FormField>

                <FormField label="Primary Phone Number">
                  <TextInput
                    value={company.phone || ""}
                    onChange={(e) => {
                      setCompany({ ...company, phone: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="+94 11 234 5678"
                  />
                </FormField>

                <FormField label="Corporate Email Address">
                  <TextInput
                    type="email"
                    value={company.email || ""}
                    onChange={(e) => {
                      setCompany({ ...company, email: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="operations@seproject.local"
                  />
                </FormField>

                <FormField label="Website URL">
                  <TextInput
                    value={company.website || ""}
                    onChange={(e) => {
                      setCompany({ ...company, website: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="https://www.seproject.local"
                  />
                </FormField>

                <FormField label="Logo Asset Path">
                  <TextInput
                    value={company.logoPath || ""}
                    onChange={(e) => {
                      setCompany({ ...company, logoPath: e.target.value });
                      markDirty("company");
                    }}
                    placeholder="/assets/logo.png"
                  />
                </FormField>

                <div className="md:col-span-2">
                  <FormField label="Official Report Footer Notice" description="Printed at bottom of all formal PDF/Excel registers">
                    <TextArea
                      value={company.reportFooterText || ""}
                      onChange={(e) => {
                        setCompany({ ...company, reportFooterText: e.target.value });
                        markDirty("company");
                      }}
                      rows={2}
                      placeholder="e.g. Confidential — For Internal Organizational Use Only"
                    />
                  </FormField>
                </div>

                <div className="md:col-span-2">
                  <FormField label="Payslip Footer Notice" description="Printed on employee payslips">
                    <TextArea
                      value={company.payslipFooterText || ""}
                      onChange={(e) => {
                        setCompany({ ...company, payslipFooterText: e.target.value });
                        markDirty("company");
                      }}
                      rows={2}
                      placeholder="e.g. This is a computer-generated payslip and does not require an ink signature."
                    />
                  </FormField>
                </div>
              </div>
            </AppCard>
          )}

          {/* Tab 3: General Settings */}
          {activeTab === "general" && general && (
            /* Groups related information and controls into a visual section. */
            <AppCard
              title="Regional & System Defaults"
              footer={
                <div className="flex items-center justify-between w-full">
                  <span className="text-xs text-slate-500">
                    {dirtyTabs["general"] ? "Unsaved changes detected" : "All fields up to date"}
                  </span>
                  {hasPermission(ACCESS_ID.MANAGE_GENERAL_SETTINGS) && (
                    <PrimaryButton
                      onClick={() => void handleSaveGeneral()}
                      disabled={!dirtyTabs["general"] || savingTab}
                    >
                      <Save className="w-4 h-4 mr-1.5" /> Save General Settings
                    </PrimaryButton>
                  )}
                </div>
              }
            >
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <FormField label="Default Time Zone" required>
                  <SearchableSelect
                    options={timeZoneOptions}
                    value={general.timeZone}
                    onValueChange={(val) => {
                      if (val) {
                        setGeneral({ ...general, timeZone: String(val) });
                        markDirty("general");
                      }
                    }}
                  />
                </FormField>

                <FormField label="Currency Code" required description="ISO currency code">
                  <TextInput
                    value={general.currencyCode}
                    onChange={(e) => {
                      setGeneral({ ...general, currencyCode: e.target.value.toUpperCase() });
                      markDirty("general");
                    }}
                    placeholder="LKR"
                  />
                </FormField>

                <FormField label="Currency Display Symbol" required>
                  <TextInput
                    value={general.currencySymbol}
                    onChange={(e) => {
                      setGeneral({ ...general, currencySymbol: e.target.value });
                      markDirty("general");
                    }}
                    placeholder="Rs."
                  />
                </FormField>

                <FormField label="System Locale Code" required>
                  <TextInput
                    value={general.localeCode}
                    onChange={(e) => {
                      setGeneral({ ...general, localeCode: e.target.value });
                      markDirty("general");
                    }}
                    placeholder="en-LK"
                  />
                </FormField>

                <FormField label="System Date Format" required>
                  <StandardSelect
                    options={dateFormatOptions}
                    value={general.dateFormat}
                    onValueChange={(val) => {
                      if (val) {
                        setGeneral({ ...general, dateFormat: String(val) });
                        markDirty("general");
                      }
                    }}
                  />
                </FormField>

                <FormField label="System Time Format" required>
                  <StandardSelect
                    options={timeFormatOptions}
                    value={general.timeFormat}
                    onValueChange={(val) => {
                      if (val) {
                        setGeneral({ ...general, timeFormat: String(val) });
                        markDirty("general");
                      }
                    }}
                  />
                </FormField>

                <FormField label="First Day of Working Week" required>
                  <StandardSelect
                    options={firstDayOptions}
                    value={general.firstDayOfWeek}
                    onValueChange={(val) => {
                      if (val) {
                        setGeneral({ ...general, firstDayOfWeek: String(val) });
                        markDirty("general");
                      }
                    }}
                  />
                </FormField>

                <FormField label="Financial Year Start Month" required>
                  <StandardSelect
                    options={monthOptions}
                    value={String(general.financialYearStartMonth)}
                    onValueChange={(val) => {
                      if (val) {
                        setGeneral({ ...general, financialYearStartMonth: Number(val) });
                        markDirty("general");
                      }
                    }}
                  />
                </FormField>

                <FormField label="Default Data Grid Page Size" required description="Items per page (5 - 500)">
                  <NumberInput
                    value={general.defaultPageSize}
                    onChange={(e) => {
                      setGeneral({ ...general, defaultPageSize: parseInt(e.target.value, 10) || 25 });
                      markDirty("general");
                    }}
                    min={5}
                    max={500}
                    step={5}
                  />
                </FormField>

                <FormField label="Maximum Export Row Limit" required description="Upper threshold for Excel/PDF exports">
                  <NumberInput
                    value={general.defaultExportRowLimit}
                    onChange={(e) => {
                      setGeneral({ ...general, defaultExportRowLimit: parseInt(e.target.value, 10) || 5000 });
                      markDirty("general");
                    }}
                    min={100}
                    max={100000}
                    step={1000}
                  />
                </FormField>
              </div>
            </AppCard>
          )}

          {/* Tab 4: Security Settings */}
          {activeTab === "security" && security && (
            /* Groups related information and controls into a visual section. */
            <AppCard
              title="Authentication & Password Security Governance"
              footer={
                <div className="flex items-center justify-between w-full">
                  <span className="text-xs text-slate-500">
                    {dirtyTabs["security"] ? "Unsaved policy changes" : "All policies enforced"}
                  </span>
                  {hasPermission(ACCESS_ID.MANAGE_SECURITY_SETTINGS) && (
                    <PrimaryButton
                      onClick={() => setSecurityConfirmOpen(true)}
                      disabled={!dirtyTabs["security"] || savingTab}
                    >
                      <ShieldCheck className="w-4 h-4 mr-1.5" /> Save Security Policies
                    </PrimaryButton>
                  )}
                </div>
              }
            >
              <div className="space-y-4">
                <AppAlert
                  variant="warning"
                  message="Notice: Security policy updates take immediate effect for all users across the system. Ensure compliance with corporate IT governance before adjusting lockout or expiry parameters."
                />

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <FormField label="Maximum Failed Login Attempts" required description="Account locks after exceeding threshold (1 - 20)">
                    <NumberInput
                      value={security.maximumFailedLoginAttempts}
                      onChange={(e) => {
                        setSecurity({ ...security, maximumFailedLoginAttempts: parseInt(e.target.value, 10) || 3 });
                        markDirty("security");
                      }}
                      min={1}
                      max={20}
                    />
                  </FormField>

                  <FormField label="Temporary Lockout Duration (Minutes)" required description="Cooldown period before user may retry (1 - 1440)">
                    <NumberInput
                      value={security.temporaryLockoutMinutes}
                      onChange={(e) => {
                        setSecurity({ ...security, temporaryLockoutMinutes: parseInt(e.target.value, 10) || 15 });
                        markDirty("security");
                      }}
                      min={1}
                      max={1440}
                    />
                  </FormField>

                  <FormField label="Session Idle Timeout (Minutes)" required description="Inactivity threshold before automatic logout (5 - 1440)">
                    <NumberInput
                      value={security.sessionTimeoutMinutes}
                      onChange={(e) => {
                        setSecurity({ ...security, sessionTimeoutMinutes: parseInt(e.target.value, 10) || 30 });
                        markDirty("security");
                      }}
                      min={5}
                      max={1440}
                    />
                  </FormField>

                  <FormField label="Password Expiry Period (Days)" required description="Days before password must be changed (0 to disable)">
                    <NumberInput
                      value={security.passwordExpiryDays}
                      onChange={(e) => {
                        setSecurity({ ...security, passwordExpiryDays: parseInt(e.target.value, 10) || 0 });
                        markDirty("security");
                      }}
                      min={0}
                      max={365}
                    />
                  </FormField>

                  <FormField label="Password Change Reminder Window (Days)" required description="Advance warning prompt days (must be < Expiry)">
                    <NumberInput
                      value={security.passwordChangeReminderDays}
                      onChange={(e) => {
                        setSecurity({ ...security, passwordChangeReminderDays: parseInt(e.target.value, 10) || 0 });
                        markDirty("security");
                      }}
                      min={0}
                      max={365}
                    />
                  </FormField>

                  <FormField label="Minimum Password Length" required description="Minimum character length (6 - 64)">
                    <NumberInput
                      value={security.minimumPasswordLength}
                      onChange={(e) => {
                        setSecurity({ ...security, minimumPasswordLength: parseInt(e.target.value, 10) || 8 });
                        markDirty("security");
                      }}
                      min={6}
                      max={64}
                    />
                  </FormField>

                  <FormField label="Password History Retained" required description="Number of previous passwords blocked (0 - 24)">
                    <NumberInput
                      value={security.passwordHistoryCount}
                      onChange={(e) => {
                        setSecurity({ ...security, passwordHistoryCount: parseInt(e.target.value, 10) || 0 });
                        markDirty("security");
                      }}
                      min={0}
                      max={24}
                    />
                  </FormField>
                </div>

                <div className="pt-4 border-t border-slate-200">
                  <h4 className="text-xs font-semibold text-slate-800 mb-3">Password Complexity Requirements</h4>
                  <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 gap-3">
                    <label className="flex items-center gap-2 p-3 bg-slate-50 border border-slate-200 rounded-lg cursor-pointer hover:bg-slate-100 transition-colors">
                      <input
                        type="checkbox"
                        checked={security.requireUppercase}
                        onChange={(e) => {
                          setSecurity({ ...security, requireUppercase: e.target.checked });
                          markDirty("security");
                        }}
                        className="rounded text-blue-600 focus:ring-blue-500"
                      />
                      <span className="text-xs font-medium text-slate-700">Require Uppercase (A-Z)</span>
                    </label>

                    <label className="flex items-center gap-2 p-3 bg-slate-50 border border-slate-200 rounded-lg cursor-pointer hover:bg-slate-100 transition-colors">
                      <input
                        type="checkbox"
                        checked={security.requireLowercase}
                        onChange={(e) => {
                          setSecurity({ ...security, requireLowercase: e.target.checked });
                          markDirty("security");
                        }}
                        className="rounded text-blue-600 focus:ring-blue-500"
                      />
                      <span className="text-xs font-medium text-slate-700">Require Lowercase (a-z)</span>
                    </label>

                    <label className="flex items-center gap-2 p-3 bg-slate-50 border border-slate-200 rounded-lg cursor-pointer hover:bg-slate-100 transition-colors">
                      <input
                        type="checkbox"
                        checked={security.requireNumber}
                        onChange={(e) => {
                          setSecurity({ ...security, requireNumber: e.target.checked });
                          markDirty("security");
                        }}
                        className="rounded text-blue-600 focus:ring-blue-500"
                      />
                      <span className="text-xs font-medium text-slate-700">Require Number (0-9)</span>
                    </label>

                    <label className="flex items-center gap-2 p-3 bg-slate-50 border border-slate-200 rounded-lg cursor-pointer hover:bg-slate-100 transition-colors">
                      <input
                        type="checkbox"
                        checked={security.requireSpecialCharacter}
                        onChange={(e) => {
                          setSecurity({ ...security, requireSpecialCharacter: e.target.checked });
                          markDirty("security");
                        }}
                        className="rounded text-blue-600 focus:ring-blue-500"
                      />
                      <span className="text-xs font-medium text-slate-700">Require Symbol (!@#$)</span>
                    </label>
                  </div>
                </div>

                <div className="pt-4 border-t border-slate-200 space-y-3">
                  <div>
                    <h4 className="text-xs font-semibold text-slate-800">Step-Up Re-authentication (Sensitive Operations)</h4>
                    <p className="text-[11px] text-slate-500 mt-0.5">
                      Controls when administrators must re-enter their password before creating/editing users, changing roles, finalizing payroll, or modifying security policies. Updating this setting always requires password confirmation.
                    </p>
                  </div>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4 items-start">
                    <label className="flex items-start gap-2.5 p-3 bg-slate-50 border border-slate-200 rounded-lg cursor-pointer hover:bg-slate-100 transition-colors">
                      <input
                        type="checkbox"
                        checked={security.requireRecentAuthForSensitiveOps ?? true}
                        onChange={(e) => {
                          setSecurity({ ...security, requireRecentAuthForSensitiveOps: e.target.checked });
                          markDirty("security");
                        }}
                        className="mt-0.5 rounded text-blue-600 focus:ring-blue-500"
                      />
                      <div>
                        <span className="block text-xs font-medium text-slate-800">
                          Require Recent Password Confirmation
                        </span>
                        <span className="block text-[11px] text-slate-500 mt-0.5">
                          {(security.requireRecentAuthForSensitiveOps ?? true)
                            ? "Enabled — prompts for password once the window expires."
                            : "Temporarily disabled — bulk admin/HR insertions will not prompt for password."}
                        </span>
                      </div>
                    </label>

                    <FormField
                      label="Re-authentication Window (Minutes)"
                      description="How long a password confirmation stays valid (1 - 1440)"
                    >
                      <NumberInput
                        value={security.recentAuthWindowMinutes ?? 15}
                        onChange={(e) => {
                          setSecurity({ ...security, recentAuthWindowMinutes: parseInt(e.target.value, 10) || 15 });
                          markDirty("security");
                        }}
                        min={1}
                        max={1440}
                        disabled={!(security.requireRecentAuthForSensitiveOps ?? true)}
                      />
                    </FormField>
                  </div>
                </div>
              </div>
            </AppCard>
          )}

          {/* Tab 5: Notification Settings */}
          {activeTab === "notifications" && (
            <NotificationSettingsTab />
          )}

          {/* Tab 6: Integration Settings */}
          {activeTab === "integrations" && (
            <div className="space-y-4">
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                {integrations.map((item) => (
                  /* Groups related information and controls into a visual section. */
                  <AppCard key={item.integrationCode} title={item.integrationName} className="relative">
                    <div className="space-y-3">
                      <div className="flex items-center justify-between">
                        <span className="font-mono text-xs font-semibold text-slate-800">{item.integrationCode}</span>
                        <div className="flex items-center gap-2">
                          <StatusBadge status={item.isEnabled ? "success" : "neutral"} label={item.isEnabled ? "Enabled" : "Disabled"} />
                          <StatusBadge
                            status={item.configurationStatus === "HEALTHY" ? "success" : item.configurationStatus === "CONFIGURED" ? "info" : "danger"}
                            label={item.configurationStatus}
                          />
                        </div>
                      </div>

                      <div className="text-xs text-slate-600 space-y-1">
                        <p>
                          <span className="text-slate-400">
                            {item.integrationCode === "BIOMETRIC_ATTENDANCE" || item.integrationType === "LOCAL_DB_TABLE"
                              ? "Source Table:"
                              : "Endpoint:"}
                          </span>{" "}
                          <span className="font-mono text-[11px] text-slate-700">{item.endpointUrl || "Not Configured"}</span>
                        </p>
                        <p>
                          <span className="text-slate-400">Sync Interval:</span> {item.synchronizationIntervalMinutes} minutes
                        </p>
                        <p>
                          <span className="text-slate-400">Last Successful Sync:</span>{" "}
                          {item.lastSuccessfulSyncDate ? formatDisplayDateTime(item.lastSuccessfulSyncDate) : "Never"}
                        </p>
                        {item.lastFailureSummary && (
                          <p className="text-rose-600 font-mono text-[11px]">
                            Last Failure: {item.lastFailureSummary}
                          </p>
                        )}
                      </div>

                      <div className="pt-2 border-t border-slate-100 flex items-center justify-end gap-2">
                        {hasPermission(ACCESS_ID.RUN_INTEGRATION_HEALTH_CHECK) && (
                          <SecondaryButton
                            size="sm"
                            onClick={() => void handleRunHealthCheck(item.integrationCode)}
                            disabled={checkingHealthCode === item.integrationCode}
                          >
                            <RefreshCw className={cn("w-3.5 h-3.5 mr-1.5", checkingHealthCode === item.integrationCode && "animate-spin")} />
                            {checkingHealthCode === item.integrationCode ? "Testing..." : "Test Health"}
                          </SecondaryButton>
                        )}
                        {hasPermission(ACCESS_ID.MANAGE_INTEGRATION_SETTINGS) && (
                          <SecondaryButton
                            size="sm"
                            onClick={() => {
                              setSelectedIntegration({ ...item });
                              setIntegrationModalOpen(true);
                            }}
                          >
                            <Edit2 className="w-3.5 h-3.5 mr-1.5" /> Edit
                          </SecondaryButton>
                        )}
                      </div>
                    </div>
                  </AppCard>
                ))}
              </div>
            </div>
          )}

          {/* Tab 7: Document Policies */}
          {activeTab === "documents" && documents && (
            /* Groups related information and controls into a visual section. */
            <AppCard
              title="Document Upload, Storage & Retention Policies"
              footer={
                <div className="flex items-center justify-between w-full">
                  <span className="text-xs text-slate-500">
                    {dirtyTabs["documents"] ? "Unsaved policy changes" : "All document policies active"}
                  </span>
                  {hasPermission(ACCESS_ID.MANAGE_DOCUMENT_POLICIES) && (
                    <PrimaryButton
                      onClick={() => void handleSaveDocuments()}
                      disabled={!dirtyTabs["documents"] || savingTab}
                    >
                      <Save className="w-4 h-4 mr-1.5" /> Save Document Policies
                    </PrimaryButton>
                  )}
                </div>
              }
            >
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <FormField label="Maximum File Upload Size (MB)" required description="Enforced on both server and client (1 - 100 MB)">
                  <NumberInput
                    value={documents.maximumUploadSizeMB}
                    onChange={(e) => {
                      setDocuments({ ...documents, maximumUploadSizeMB: parseInt(e.target.value, 10) || 10 });
                      markDirty("documents");
                    }}
                    min={1}
                    max={100}
                  />
                </FormField>

                <FormField label="Storage Provider Backend" description="Managed secure storage provider">
                  <div className="pt-2">
                    <StatusBadge status="info" label={documents.storageProvider} />
                  </div>
                </FormField>

                <FormField label="Allowed Leave Document Extensions" required description="Comma-separated permitted extensions">
                  <TextInput
                    value={documents.allowedLeaveDocumentExtensions}
                    onChange={(e) => {
                      setDocuments({ ...documents, allowedLeaveDocumentExtensions: e.target.value });
                      markDirty("documents");
                    }}
                    placeholder=".pdf,.png,.jpg,.jpeg"
                  />
                </FormField>

                <FormField label="Allowed Attendance Document Extensions" required description="Comma-separated permitted extensions">
                  <TextInput
                    value={documents.allowedAttendanceDocumentExtensions}
                    onChange={(e) => {
                      setDocuments({ ...documents, allowedAttendanceDocumentExtensions: e.target.value });
                      markDirty("documents");
                    }}
                    placeholder=".pdf,.png,.jpg,.jpeg,.csv,.xlsx"
                  />
                </FormField>

                <FormField label="Document Retention Period (Days)" required description="Days documents are preserved before archive eligibility (30 - 3650)">
                  <NumberInput
                    value={documents.documentRetentionDays}
                    onChange={(e) => {
                      setDocuments({ ...documents, documentRetentionDays: parseInt(e.target.value, 10) || 365 });
                      markDirty("documents");
                    }}
                    min={30}
                    max={3650}
                  />
                </FormField>

                <FormField label="Report Maximum Export Rows" required description="Maximum allowed rows in single export batch (100 - 100,000)">
                  <NumberInput
                    value={documents.reportMaximumExportRows}
                    onChange={(e) => {
                      setDocuments({ ...documents, reportMaximumExportRows: parseInt(e.target.value, 10) || 25000 });
                      markDirty("documents");
                    }}
                    min={100}
                    max={100000}
                    step={1000}
                  />
                </FormField>
              </div>
            </AppCard>
          )}

          {/* Tab 8: Number Sequences */}
          {activeTab === "sequences" && (
            /* Groups related information and controls into a visual section. */
            <AppCard
              title="Business Entity Number Sequences"
              footer={
                <div className="flex items-center justify-between w-full">
                  <span className="text-xs text-slate-500">
                    Sequences guarantee concurrency-safe, non-duplicate unique identification codes.
                  </span>
                  {hasPermission(ACCESS_ID.MANAGE_NUMBER_SEQUENCES) && (
                    <PrimaryButton
                      onClick={() => {
                        setSelectedSequence({
                          sequenceCode: "",
                          sequenceName: "",
                          prefixFormat: "DOC-{YYYY}-",
                          currentNumber: 0,
                          numberPadding: 4,
                          resetFrequency: "YEARLY",
                          isActive: true,
                        });
                        setSequenceModalOpen(true);
                      }}
                    >
                      <Plus className="w-4 h-4 mr-1.5" /> New Sequence
                    </PrimaryButton>
                  )}
                </div>
              }
            >
              {/* Displays the current records with the configured columns, loading state, and row actions. */}
              <DataTable
                columns={sequenceColumns}
                data={sequences}
                rowKey={(row) => row.sequenceID}
                emptyTitle="No Number Sequences Configured"
                emptyDescription="Number sequences manage automated numbering formats for employees, leaves, and payroll."
              />
            </AppCard>
          )}

          {/* Tab 9: Audit History */}
          {activeTab === "audit" && (
            /* Groups related information and controls into a visual section. */
            <AppCard title="System Settings Configuration Audit History">
              <div className="space-y-4">
                {/* Filters */}
                <div className="flex flex-col sm:flex-row items-center gap-3">
                  <div className="w-full sm:w-60">
                    <StandardSelect
                      options={[
                        { value: "", label: "All Settings Sections" },
                        { value: "COMPANY", label: "Company Profile" },
                        { value: "GENERAL", label: "General Settings" },
                        { value: "SECURITY", label: "Security Policies" },
                        { value: "NOTIFICATION", label: "Notifications" },
                        { value: "INTEGRATION", label: "Integrations" },
                        { value: "DOCUMENT", label: "Document Policies" },
                        { value: "SEQUENCE", label: "Number Sequences" },
                      ]}
                      value={auditSection}
                      onValueChange={(val) => {
                        setAuditSection(val ? String(val) : "");
                        void fetchAudit(1, val ? String(val) : "", auditSearch);
                      }}
                      placeholder="Filter by section..."
                    />
                  </div>

                  <div className="w-full sm:flex-1">
                    <TextInput
                      value={auditSearch}
                      onChange={(e) => setAuditSearch(e.target.value)}
                      onKeyDown={(e) => {
                        if (e.key === "Enter") {
                          void fetchAudit(1, auditSection, auditSearch);
                        }
                      }}
                      placeholder="Search changed values, user or columns (Press Enter)..."
                    />
                  </div>

                  <SecondaryButton
                    onClick={() => void fetchAudit(1, auditSection, auditSearch)}
                    disabled={loadingTab}
                  >
                    Search
                  </SecondaryButton>
                </div>

                {/* Audit Table */}
                <DataTable
                  columns={auditColumns}
                  data={auditList}
                  rowKey={(row) => row.settingAuditID}
                  emptyTitle="No Audit Records Found"
                  emptyDescription="Modifications to system settings will appear here with user details and timestamps."
                />

                {/* Pagination */}
                {auditTotal > 0 && (
                  <Pagination
                    currentPage={auditPage}
                    totalPages={Math.ceil(auditTotal / 15)}
                    totalRecords={auditTotal}
                    pageSize={15}
                    onPageChange={(p) => void fetchAudit(p, auditSection, auditSearch)}
                  />
                )}
              </div>
            </AppCard>
          )}
        </div>

        {/* Security Confirmation Dialog */}
        <ConfirmDialog
          open={securityConfirmOpen}
          onOpenChange={setSecurityConfirmOpen}
          title="Confirm Security Policy Mutation"
          variant="warning"
          confirmLabel="Enforce Security Policies"
          message={
            <div className="space-y-2 text-xs text-slate-600">
              <p>
                You are about to modify <strong>organization-wide security governance parameters</strong>.
              </p>
              <ul className="list-disc pl-5 space-y-1">
                <li>Failed login thresholds will immediately apply to user lockouts.</li>
                <li>Session timeouts and password expiry windows will affect active user sessions.</li>
                <li>This action will be permanently recorded in the system audit trail.</li>
              </ul>
              <p className="font-semibold text-slate-800 pt-1">
                Do you wish to commit these security changes?
              </p>
            </div>
          }
          onConfirm={handleConfirmSecuritySave}
        />

        {/* Integration Edit Modal */}
        {selectedIntegration && (
          /* Presents the form used to create or update a record. */
          <FormDialog
            open={integrationModalOpen}
            onOpenChange={setIntegrationModalOpen}
            title={`Configure Integration: ${selectedIntegration.integrationName}`}
            onSubmit={handleSaveIntegrationModal}
            submitLabel="Save Integration"
            isSubmitting={savingTab}
          >
            <div className="space-y-4">
              <FormField label="Integration Code">
                <TextInput value={selectedIntegration.integrationCode} disabled />
              </FormField>

              <FormField label="Integration Name" required>
                <TextInput
                  value={selectedIntegration.integrationName}
                  onChange={(e) => setSelectedIntegration({ ...selectedIntegration, integrationName: e.target.value })}
                />
              </FormField>

              <FormField
                label={
                  selectedIntegration.integrationCode === "BIOMETRIC_ATTENDANCE" ||
                  selectedIntegration.integrationType === "LOCAL_DB_TABLE"
                    ? "Local / Datacenter Table Name"
                    : "Endpoint URL"
                }
                description={
                  selectedIntegration.integrationCode === "BIOMETRIC_ATTENDANCE" ||
                  selectedIntegration.integrationType === "LOCAL_DB_TABLE"
                    ? "Local or same-datacenter SQL table used to read biometric punch logs (e.g. dbo.GP_BiometricLogs)"
                    : "Target API endpoint or service URL"
                }
              >
                <TextInput
                  value={selectedIntegration.endpointUrl || ""}
                  onChange={(e) => setSelectedIntegration({ ...selectedIntegration, endpointUrl: e.target.value })}
                  placeholder={
                    selectedIntegration.integrationCode === "BIOMETRIC_ATTENDANCE" ||
                    selectedIntegration.integrationType === "LOCAL_DB_TABLE"
                      ? "dbo.GP_BiometricLogs"
                      : "https://service.internal.local/api"
                  }
                />
              </FormField>

              <FormField label="Sync Interval (Minutes)" required description="Frequency of scheduled synchronization (1 - 10080)">
                <NumberInput
                  value={selectedIntegration.synchronizationIntervalMinutes}
                  onChange={(e) => setSelectedIntegration({ ...selectedIntegration, synchronizationIntervalMinutes: parseInt(e.target.value, 10) || 60 })}
                  min={1}
                  max={10080}
                />
              </FormField>

              <label className="flex items-center gap-2 p-3 bg-slate-50 border border-slate-200 rounded-lg cursor-pointer">
                <input
                  type="checkbox"
                  checked={selectedIntegration.isEnabled}
                  onChange={(e) => setSelectedIntegration({ ...selectedIntegration, isEnabled: e.target.checked })}
                  className="rounded text-blue-600 focus:ring-blue-500"
                />
                <span className="text-xs font-semibold text-slate-800">Enable Integration Subsystem</span>
              </label>
            </div>
          </FormDialog>
        )}

        {/* Number Sequence Modal */}
        {selectedSequence && (
          /* Presents the form used to create or update a record. */
          <FormDialog
            open={sequenceModalOpen}
            onOpenChange={setSequenceModalOpen}
            title={selectedSequence.sequenceID ? `Edit Sequence: ${selectedSequence.sequenceCode}` : "Create New Number Sequence"}
            onSubmit={handleSaveSequenceModal}
            submitLabel="Save Sequence"
            isSubmitting={savingTab}
          >
            <div className="space-y-4">
              <FormField label="Sequence Code" required description="Unique alphanumeric identifier">
                <TextInput
                  value={selectedSequence.sequenceCode || ""}
                  onChange={(e) => setSelectedSequence({ ...selectedSequence, sequenceCode: e.target.value.toUpperCase() })}
                  disabled={!!selectedSequence.sequenceID}
                  placeholder="e.g. DOC_INVOICE"
                />
              </FormField>

              <FormField label="Sequence Name" required>
                <TextInput
                  value={selectedSequence.sequenceName || ""}
                  onChange={(e) => setSelectedSequence({ ...selectedSequence, sequenceName: e.target.value })}
                  placeholder="e.g. Outward Invoice Reference"
                />
              </FormField>

              <FormField label="Prefix Format" required description="Supported tokens: {YYYY}, {YYYYMM}, {YY}">
                <TextInput
                  value={selectedSequence.prefixFormat || ""}
                  onChange={(e) => setSelectedSequence({ ...selectedSequence, prefixFormat: e.target.value })}
                  placeholder="e.g. INV-{YYYY}-"
                />
              </FormField>

              <div className="grid grid-cols-2 gap-4">
                <FormField label="Current Counter" required description="Next number starts after this">
                  <NumberInput
                    value={selectedSequence.currentNumber || 0}
                    onChange={(e) => setSelectedSequence({ ...selectedSequence, currentNumber: parseInt(e.target.value, 10) || 0 })}
                    min={0}
                  />
                </FormField>

                <FormField label="Digit Padding" required description="Padded width (2 - 10)">
                  <NumberInput
                    value={selectedSequence.numberPadding || 4}
                    onChange={(e) => setSelectedSequence({ ...selectedSequence, numberPadding: parseInt(e.target.value, 10) || 4 })}
                    min={2}
                    max={10}
                  />
                </FormField>
              </div>

              <FormField label="Reset Frequency" required>
                <StandardSelect
                  options={resetOptions}
                  value={selectedSequence.resetFrequency || "NEVER"}
                  onValueChange={(val) => {
                    if (val) setSelectedSequence({ ...selectedSequence, resetFrequency: String(val) });
                  }}
                />
              </FormField>
            </div>
          </FormDialog>
        )}

        {/* Next Number Preview Dialog */}
        {previewNumber && (
          /* Presents the form used to create or update a record. */
          <FormDialog
            open={!!previewNumber}
            onOpenChange={() => setPreviewNumber(null)}
            title={`Preview Sequence: ${previewNumber.code}`}
            submitLabel="Close"
            onSubmit={(e) => {
              e.preventDefault();
              setPreviewNumber(null);
            }}
          >
            <div className="p-4 bg-slate-50 border border-slate-200 rounded-xl space-y-2 text-center">
              <span className="text-xs text-slate-500">Projected Next Number</span>
              <div className="text-2xl font-mono font-bold text-blue-700 tracking-wide">
                {previewNumber.preview}
              </div>
              <p className="text-[11px] text-slate-400">
                Note: This was a read-only preview. The sequence counter was not incremented in the database.
              </p>
            </div>
          </FormDialog>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

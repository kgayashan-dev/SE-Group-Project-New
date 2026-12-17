"use client";

import React, { useState, useEffect, useCallback } from "react";
import {
  Lock,
  Save,
  Clock,
  ShieldAlert,
  FileCode,
  Eye,
  ExternalLink,
} from "lucide-react";
import { usePermissions } from "@/Contexts/PermissionContext";
import { ACCESS_ID } from "@/utils/access";
import AppCard from "@/components/layout/AppCard";
import { useAppToast } from "@/Contexts/ToastContext";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import NumberInput from "@/components/forms/NumberInput";
import { StandardSelect } from "@/components/select";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { cn } from "@/lib/utils";
import {
  AdminNotificationSettings,
  AdminNotificationTypeItem,
  NotificationTemplateDetails,
  PreviewTemplateResponse,
  fetchAdminNotificationSettings,
  updateAdminNotificationSettings,
  fetchAdminNotificationTypes,
  updateNotificationTypeStatus,
  updateNotificationTypePriority,
  updateNotificationChannels,
  fetchNotificationTemplate,
  updateNotificationTemplate,
  previewNotificationTemplate,
} from "@/utils/notificationAdmin";

export default function NotificationSettingsTab() {
  const { hasPermission } = usePermissions();
  const canManage = hasPermission(ACCESS_ID.MANAGE_NOTIFICATION_SETTINGS);

  const [loading, setLoading] = useState(false);
  const [savingGlobal, setSavingGlobal] = useState(false);
  const toast = useAppToast();
  const setAlert = useCallback((val: { variant: "success" | "error" | "info"; message: string } | null) => {
    if (val) {
      if (val.variant === "success") {
        toast.success(val.message);
      } else if (val.variant === "info") {
        toast.info(val.message);
      } else {
        toast.error(val.message);
      }
    }
  }, [toast]);

  // Level 1: Global Settings
  const [settings, setSettings] = useState<AdminNotificationSettings | null>(null);
  const [isDirty, setIsDirty] = useState(false);

  // Level 2: Types & Channels
  const [types, setTypes] = useState<AdminNotificationTypeItem[]>([]);
  const [typeModuleFilter, setTypeModuleFilter] = useState("ALL");
  const [typeSearch, setTypeSearch] = useState("");

  // Level 2: Template Management Modal
  const [templateModalOpen, setTemplateModalOpen] = useState(false);
  const [selectedType, setSelectedType] = useState<AdminNotificationTypeItem | null>(null);
  const [templateChannel, setTemplateChannel] = useState<string>("IN_APP");
  const [templateDetails, setTemplateDetails] = useState<NotificationTemplateDetails | null>(null);
  const [templateLoading, setTemplateLoading] = useState(false);
  const [templateSaving, setTemplateSaving] = useState(false);
  const [previewData, setPreviewData] = useState<PreviewTemplateResponse | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);

  // Load Data
  const loadData = useCallback(async () => {
    if (!canManage) return;
    setLoading(true);
    try {
      const [settingsRes, typesRes] = await Promise.all([
        fetchAdminNotificationSettings(),
        fetchAdminNotificationTypes(),
      ]);

      if (settingsRes.success && settingsRes.data) {
        setSettings(settingsRes.data);
        setIsDirty(false);
      } else {
        setAlert({ variant: "error", message: settingsRes.message || "Failed to load notification settings." });
      }

      if (typesRes.success && typesRes.data) {
        setTypes(typesRes.data);
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    } finally {
      setLoading(false);
    }
  }, [canManage]);

  useEffect(() => {
    let ignore = false;
    async function init() {
      await Promise.resolve();
      if (ignore) return;
      void loadData();
    }
    void init();
    return () => {
      ignore = true;
    };
  }, [loadData]);

  // Save Level 1 Settings
  const handleSaveGlobalSettings = async () => {
    if (!settings) return;

    // Validate ranges
    if (settings.maxRetryAttempts < 1 || settings.maxRetryAttempts > 10) {
      setAlert({ variant: "error", message: "Max Retry Attempts must be between 1 and 10." });
      return;
    }
    if (settings.retentionDays < 7 || settings.retentionDays > 365) {
      setAlert({ variant: "error", message: "Retention Days must be between 7 and 365." });
      return;
    }
    if (settings.retryDelaySeconds < 10 || settings.retryDelaySeconds > 3600) {
      setAlert({ variant: "error", message: "Retry Delay must be between 10 and 3600 seconds." });
      return;
    }

    setSavingGlobal(true);
    try {
      const res = await updateAdminNotificationSettings({
        ...settings,
        expectedUpdatedDate: settings.updatedDate,
      });
      if (res.success) {
        setAlert({ variant: "success", message: res.message || "Global notification settings saved successfully." });
        setIsDirty(false);
        void loadData();
      } else {
        setAlert({ variant: "error", message: res.message || "Failed to save settings." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    } finally {
      setSavingGlobal(false);
    }
  };

  // Toggle Type Active Status
  const handleToggleTypeStatus = async (item: AdminNotificationTypeItem) => {
    if (item.isMandatory) {
      setAlert({
        variant: "error",
        message: `'${item.notificationName}' is mandatory and cannot be turned off.`,
      });
      return;
    }

    const newStatus = !item.isActive;
    try {
      const res = await updateNotificationTypeStatus(item.notificationTypeId, newStatus);
      if (res.success) {
        setTypes((prev) =>
          prev.map((t) => (t.notificationTypeId === item.notificationTypeId ? { ...t, isActive: newStatus } : t))
        );
        setAlert({
          variant: "success",
          message: `'${item.notificationName}' ${newStatus ? "enabled" : "disabled"}.`,
        });
      } else {
        setAlert({ variant: "error", message: res.message || "Failed to update notification type." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    }
  };

  // Update Priority
  const handleChangePriority = async (
    item: AdminNotificationTypeItem,
    newPriority: "LOW" | "NORMAL" | "HIGH" | "CRITICAL"
  ) => {
    if (item.defaultPriority === newPriority) return;
    try {
      const res = await updateNotificationTypePriority(item.notificationTypeId, newPriority);
      if (res.success) {
        setTypes((prev) =>
          prev.map((t) =>
            t.notificationTypeId === item.notificationTypeId
              ? { ...t, defaultPriority: newPriority }
              : t
          )
        );
        setAlert({
          variant: "success",
          message: `Priority for '${item.notificationName}' set to ${newPriority}.`,
        });
      } else {
        setAlert({ variant: "error", message: res.message || "Failed to update notification priority." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    }
  };

  // Toggle Channels
  const handleToggleChannel = async (
    item: AdminNotificationTypeItem,
    channel: "IN_APP" | "EMAIL",
    currentVal: boolean
  ) => {
    const newVal = !currentVal;
    if (channel === "IN_APP" && item.isMandatory && !newVal) {
      setAlert({
        variant: "error",
        message: `In-App alerts for '${item.notificationName}' cannot be turned off.`,
      });
      return;
    }

    const inApp = channel === "IN_APP" ? newVal : item.inAppEnabled;
    const email = channel === "EMAIL" ? newVal : item.emailEnabled;

    try {
      const res = await updateNotificationChannels(item.notificationTypeId, inApp, email);
      if (res.success) {
        setTypes((prev) =>
          prev.map((t) =>
            t.notificationTypeId === item.notificationTypeId
              ? { ...t, inAppEnabled: inApp, emailEnabled: email }
              : t
          )
        );
        setAlert({
          variant: "success",
          message: `Channels updated for '${item.notificationName}'.`,
        });
      } else {
        setAlert({ variant: "error", message: res.message || "Failed to update notification channels." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    }
  };

  // Open Template Modal
  const handleOpenTemplateModal = async (item: AdminNotificationTypeItem) => {
    setSelectedType(item);
    setTemplateChannel("IN_APP");
    setTemplateModalOpen(true);
    await loadTemplate(item.notificationTypeId, "IN_APP");
  };

  const loadTemplate = async (typeId: number, channel: string) => {
    setTemplateLoading(true);
    setPreviewData(null);
    setPreviewError(null);
    try {
      const res = await fetchNotificationTemplate(typeId, channel);
      if (res.success && res.data) {
        setTemplateDetails(res.data);
        void runPreview(res.data.titleTemplate, res.data.messageTemplate, res.data.actionUrlTemplate);
      } else {
        setAlert({ variant: "error", message: res.message || "Template not found." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    } finally {
      setTemplateLoading(false);
    }
  };

  const runPreview = async (title: string, message: string, url: string | null | undefined) => {
    try {
      const res = await previewNotificationTemplate({
        titleTemplate: title,
        messageTemplate: message,
        actionUrlTemplate: url,
      });
      if (res.success && res.data) {
        setPreviewData(res.data);
        setPreviewError(null);
      } else {
        setPreviewError(res.message || "Preview generation failed.");
      }
    } catch {
      setPreviewError("Failed to generate live preview.");
    }
  };

  const handleSaveTemplate = async () => {
    if (!templateDetails) return;

    if (!templateDetails.titleTemplate.trim()) {
      setAlert({ variant: "error", message: "Title template cannot be empty." });
      return;
    }
    if (!templateDetails.messageTemplate.trim()) {
      setAlert({ variant: "error", message: "Message template cannot be empty." });
      return;
    }

    if (templateDetails.actionUrlTemplate) {
      const u = templateDetails.actionUrlTemplate.trim();
      if (!u.startsWith("/") || u.startsWith("javascript:") || u.startsWith("http://") || u.startsWith("https://")) {
        setAlert({
          variant: "error",
          message: "Link must start with '/' (for example, /main/leave/my-requests).",
        });
        return;
      }
    }

    setTemplateSaving(true);
    try {
      const res = await updateNotificationTemplate({
        notificationTypeId: templateDetails.notificationTypeId,
        channel: templateDetails.channel,
        titleTemplate: templateDetails.titleTemplate,
        messageTemplate: templateDetails.messageTemplate,
        actionUrlTemplate: templateDetails.actionUrlTemplate,
        isActive: templateDetails.isActive,
      });

      if (res.success) {
        setAlert({ variant: "success", message: res.message || "Notification template updated successfully." });
        setTemplateModalOpen(false);
      } else {
        setAlert({ variant: "error", message: res.message || "Failed to update template." });
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : String(err);
      setAlert({ variant: "error", message: msg });
    } finally {
      setTemplateSaving(false);
    }
  };

  if (!canManage) {
    return (
      <AppCard title="Notification Settings Access Control">
        <div className="p-6 text-center space-y-3">
          <div className="inline-flex p-3 rounded-full bg-red-100 text-red-600 mb-2">
            <ShieldAlert className="w-8 h-8" />
          </div>
          <h3 className="text-base font-semibold text-slate-900">Access Restricted</h3>
          <p className="text-xs text-slate-500 max-w-md mx-auto">
            You do not have permission to manage notification settings.
          </p>
        </div>
      </AppCard>
    );
  }

  const filteredTypes = types.filter((t) => {
    const matchesModule = typeModuleFilter === "ALL" || t.module.toUpperCase() === typeModuleFilter.toUpperCase();
    const matchesSearch =
      !typeSearch.trim() ||
      t.notificationName.toLowerCase().includes(typeSearch.toLowerCase()) ||
      t.notificationCode.toLowerCase().includes(typeSearch.toLowerCase());
    return matchesModule && matchesSearch;
  });

  return (
    <div className="space-y-6">

      {/* Level 1: Global Subsystem Controls */}
      <AppCard
        title="Level 1: Global Subsystem Controls"
        footer={
          <div className="flex items-center justify-between w-full">
            <span className="text-xs text-slate-500">
              {isDirty ? "Unsaved changes in global notification settings" : "Global settings synchronized"}
            </span>
            <PrimaryButton
              onClick={handleSaveGlobalSettings}
              disabled={!isDirty || savingGlobal || loading}
            >
              <Save className="w-4 h-4 mr-1.5" />
              {savingGlobal ? "Saving..." : "Save Global Settings"}
            </PrimaryButton>
          </div>
        }
      >
        {settings ? (
          <div className="space-y-5">
            {/* Master Switch & Channel Gateways */}
            <div className="grid grid-cols-1 md:grid-cols-4 gap-3">
              <label className="flex items-start gap-3 p-3.5 bg-slate-50 border border-slate-200 rounded-xl cursor-pointer hover:bg-slate-100/70 transition-colors">
                <input
                  type="checkbox"
                  checked={settings.enableNotificationSystem}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, enableNotificationSystem: e.target.checked });
                    setIsDirty(true);
                  }}
                  className="mt-1 rounded text-blue-600 focus:ring-blue-500"
                />
                <div>
                  <span className="text-xs font-semibold text-slate-800">System Master Status</span>
                  <p className="text-[11px] text-slate-500">Master switch. Mandatory notifications remain active.</p>
                </div>
              </label>

              <label className="flex items-start gap-3 p-3.5 bg-slate-50 border border-slate-200 rounded-xl cursor-pointer hover:bg-slate-100/70 transition-colors">
                <input
                  type="checkbox"
                  checked={settings.enableInAppNotifications}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, enableInAppNotifications: e.target.checked });
                    setIsDirty(true);
                  }}
                  className="mt-1 rounded text-blue-600 focus:ring-blue-500"
                />
                <div>
                  <span className="text-xs font-semibold text-slate-800">In-App Channel</span>
                  <p className="text-[11px] text-slate-500">Enable in-app notification inbox & bell.</p>
                </div>
              </label>

              <label className="flex items-start gap-3 p-3.5 bg-slate-50 border border-slate-200 rounded-xl cursor-pointer hover:bg-slate-100/70 transition-colors">
                <input
                  type="checkbox"
                  checked={settings.enableRealTimeNotifications}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, enableRealTimeNotifications: e.target.checked });
                    setIsDirty(true);
                  }}
                  className="mt-1 rounded text-blue-600 focus:ring-blue-500"
                />
                <div>
                  <span className="text-xs font-semibold text-slate-800">Real-Time SignalR</span>
                  <p className="text-[11px] text-slate-500">Push instant updates over WebSockets.</p>
                </div>
              </label>

              <label className={cn(
                "flex items-start gap-3 p-3.5 border rounded-xl transition-colors",
                settings.emailAvailable
                  ? "bg-slate-50 border-slate-200 cursor-pointer hover:bg-slate-100/70"
                  : "bg-slate-100/60 border-slate-200 cursor-not-allowed opacity-80"
              )}>
                <input
                  type="checkbox"
                  disabled={!settings.emailAvailable}
                  checked={Boolean(settings.emailAvailable && settings.enableEmailNotifications)}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    if (!settings.emailAvailable) return;
                    setSettings({ ...settings, enableEmailNotifications: e.target.checked });
                    setIsDirty(true);
                  }}
                  className="mt-1 rounded text-blue-600 focus:ring-blue-500 disabled:opacity-50"
                />
                <div>
                  <span className="text-xs font-semibold text-slate-800">
                    Email Gateway {!settings.emailAvailable && <span className="ml-1 text-[10px] text-amber-600 font-normal">(Unavailable)</span>}
                  </span>
                  <p className="text-[11px] text-slate-500">
                    {settings.emailAvailable
                      ? "Dispatch outward emails via corporate SMTP."
                      : "Email delivery is not configured"}
                  </p>
                </div>
              </label>
            </div>

            {/* Reliability & Retention */}
            <div className="grid grid-cols-1 md:grid-cols-4 gap-4 pt-2">
              <label className="flex items-center gap-2 p-3 bg-white border border-slate-200 rounded-lg cursor-pointer hover:bg-slate-50 self-end">
                <input
                  type="checkbox"
                  checked={settings.enableRetry}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, enableRetry: e.target.checked });
                    setIsDirty(true);
                  }}
                  className="rounded text-blue-600"
                />
                <span className="text-xs font-medium text-slate-700">Enable Automatic Outbox Retries</span>
              </label>

              <FormField label="Max Retry Attempts" description="1 to 10 attempts before dead-letter">
                <NumberInput
                  value={settings.maxRetryAttempts}
                  min={1}
                  max={10}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, maxRetryAttempts: parseInt(e.target.value, 10) || 3 });
                    setIsDirty(true);
                  }}
                />
              </FormField>

              <FormField label="Retry Delay (Seconds)" description="10 to 3600 seconds">
                <NumberInput
                  value={settings.retryDelaySeconds}
                  min={10}
                  max={3600}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, retryDelaySeconds: parseInt(e.target.value, 10) || 60 });
                    setIsDirty(true);
                  }}
                />
              </FormField>

              <FormField label="Data Retention (Days)" description="Purge threshold (7 to 365 days)">
                <NumberInput
                  value={settings.retentionDays}
                  min={7}
                  max={365}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, retentionDays: parseInt(e.target.value, 10) || 90 });
                    setIsDirty(true);
                  }}
                />
              </FormField>
            </div>

            {/* Quiet Hours Policy (Sri Lanka Time) */}
            <div className="pt-2 p-4 bg-slate-50 border border-slate-200 rounded-xl space-y-3">
              <div className="flex items-center justify-between">
                <div className="flex items-center gap-2">
                  <Clock className="w-4 h-4 text-blue-600" />
                  <span className="text-xs font-semibold text-slate-800">Quiet Hours Schedule (Asia/Colombo UTC+05:30)</span>
                </div>
                <label className="flex items-center gap-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={settings.enableQuietHours}
                    onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                      setSettings({ ...settings, enableQuietHours: e.target.checked });
                      setIsDirty(true);
                    }}
                    className="rounded text-blue-600"
                  />
                  <span className="text-xs font-medium text-slate-700">Enable Quiet Hours</span>
                </label>
              </div>

              {settings.enableQuietHours && (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 pt-1">
                  <FormField label="Quiet Hours Start" description="24-hour format (HH:mm)">
                    <TextInput
                      value={settings.quietHoursStart}
                      onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                        setSettings({ ...settings, quietHoursStart: e.target.value });
                        setIsDirty(true);
                      }}
                      placeholder="22:00"
                    />
                  </FormField>
                  <FormField label="Quiet Hours End" description="24-hour format (HH:mm)">
                    <TextInput
                      value={settings.quietHoursEnd}
                      onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                        setSettings({ ...settings, quietHoursEnd: e.target.value });
                        setIsDirty(true);
                      }}
                      placeholder="06:00"
                    />
                  </FormField>
                </div>
              )}
              <p className="text-[11px] text-slate-500">
                <strong>Statutory Guard:</strong> Mandatory operational notifications (e.g., account lockouts, leave approvals) bypass quiet hours to guarantee timely notice.
              </p>
            </div>

            {/* Sender Gateway Details */}
            <div className="pt-2 grid grid-cols-1 md:grid-cols-3 gap-4">
              <FormField label="Email Sender Display Name">
                <TextInput
                  value={settings.emailSenderName}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, emailSenderName: e.target.value });
                    setIsDirty(true);
                  }}
                  placeholder="SE HR System"
                />
              </FormField>

              <FormField label="Email Sender Address">
                <TextInput
                  type="email"
                  value={settings.emailSenderAddress}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, emailSenderAddress: e.target.value });
                    setIsDirty(true);
                  }}
                  placeholder="noreply@seproject.local"
                />
              </FormField>

              <FormField
                label="Reminder Interval (Hours)"
                description="Reserved for automated reminder engine (currently dormant)"
              >
                <NumberInput
                  disabled
                  value={settings.reminderIntervalHours}
                  min={1}
                  max={168}
                  onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                    setSettings({ ...settings, reminderIntervalHours: parseInt(e.target.value, 10) || 24 });
                    setIsDirty(true);
                  }}
                  className="bg-slate-100/70 text-slate-500 cursor-not-allowed"
                />
              </FormField>
            </div>
          </div>
        ) : (
          <div className="py-8 text-center text-xs text-slate-400">Loading settings...</div>
        )}
      </AppCard>

      {/* Level 2: Notification Types & Channel Configuration */}
      <AppCard title="Level 2: Notification Types & Channel Configuration">
        <div className="space-y-4">
          {/* Filter Bar */}
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-2">
              <span className="text-xs font-semibold text-slate-700">Filter Module:</span>
              <div className="w-40">
                <StandardSelect
                  value={typeModuleFilter}
                  clearable={false}
                  onValueChange={(val) => setTypeModuleFilter(val || "ALL")}
                  options={[
                    { value: "ALL", label: "All Modules" },
                    { value: "Leave", label: "Leave" },
                    { value: "Attendance", label: "Attendance" },
                    { value: "Shifts", label: "Work Shifts" },
                    { value: "Payroll", label: "Payroll" },
                    { value: "Reports", label: "Reports" },
                    { value: "Security", label: "Security" },
                  ]}
                />
              </div>
            </div>

            <div className="w-64">
              <TextInput
                value={typeSearch}
                onChange={(e: React.ChangeEvent<HTMLInputElement>) => setTypeSearch(e.target.value)}
                placeholder="Search type name or code..."
              />
            </div>
          </div>

          {/* Table */}
          <div className="overflow-x-auto border border-slate-200 rounded-lg">
            <table className="w-full text-xs text-left">
              <thead className="bg-slate-50 text-slate-700 font-semibold border-b border-slate-200">
                <tr>
                  <th className="py-2.5 px-3">Event Type</th>
                  <th className="py-2.5 px-3">Module</th>
                  <th className="py-2.5 px-3">Priority</th>
                  <th className="py-2.5 px-3">Mandatory</th>
                  <th className="py-2.5 px-3 text-center">Global Status</th>
                  <th className="py-2.5 px-3 text-center">In-App</th>
                  <th className="py-2.5 px-3 text-center">Email</th>
                  <th className="py-2.5 px-3 text-center">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filteredTypes.map((t) => (
                  <tr key={t.notificationTypeId} className="hover:bg-slate-50/70 transition-colors">
                    <td className="py-2.5 px-3">
                      <span className="font-semibold text-slate-800">{t.notificationName}</span>
                      <span className="block text-[10px] text-slate-400 font-mono mt-0.5">{t.notificationCode}</span>
                    </td>
                    <td className="py-2.5 px-3">
                      <span className="px-2 py-0.5 rounded text-[10px] font-semibold bg-slate-100 text-slate-700 border border-slate-200">
                        {t.module}
                      </span>
                    </td>
                    <td className="py-2.5 px-3">
                      <select
                        value={t.defaultPriority}
                        onChange={(e) =>
                          void handleChangePriority(
                            t,
                            e.target.value as "LOW" | "NORMAL" | "HIGH" | "CRITICAL"
                          )
                        }
                        aria-label={`Priority for ${t.notificationName}`}
                        className={cn(
                          "rounded px-2 py-0.5 text-[10px] font-bold border cursor-pointer focus:outline-none focus:ring-2 focus:ring-blue-500/30",
                          t.defaultPriority === "CRITICAL"
                            ? "bg-red-100 text-red-800 border-red-200"
                            : t.defaultPriority === "HIGH"
                            ? "bg-amber-100 text-amber-800 border-amber-200"
                            : t.defaultPriority === "LOW"
                            ? "bg-slate-100 text-slate-700 border-slate-200"
                            : "bg-blue-100 text-blue-800 border-blue-200"
                        )}
                      >
                        <option value="LOW">LOW</option>
                        <option value="NORMAL">NORMAL</option>
                        <option value="HIGH">HIGH</option>
                        <option value="CRITICAL">CRITICAL</option>
                      </select>
                    </td>
                    <td className="py-2.5 px-3">
                      {t.isMandatory ? (
                        <span className="inline-flex items-center gap-1 text-[11px] font-semibold text-amber-700 bg-amber-50 px-2 py-0.5 rounded border border-amber-200">
                          <Lock className="w-3 h-3" /> Mandatory
                        </span>
                      ) : (
                        <span className="inline-flex items-center text-[11px] font-medium text-slate-500 bg-slate-100 px-2 py-0.5 rounded">
                          Optional
                        </span>
                      )}
                    </td>

                    {/* Global Active */}
                    <td className="py-2.5 px-3 text-center">
                      <input
                        type="checkbox"
                        checked={t.isActive}
                        disabled={t.isMandatory}
                        onChange={() => handleToggleTypeStatus(t)}
                        className={cn(
                          "w-4 h-4 rounded text-blue-600 focus:ring-blue-500",
                          t.isMandatory ? "cursor-not-allowed opacity-50" : "cursor-pointer"
                        )}
                        title={t.isMandatory ? "Mandatory: Cannot be deactivated globally" : "Toggle active status"}
                      />
                    </td>

                    {/* In-App Channel */}
                    <td className="py-2.5 px-3 text-center">
                      <input
                        type="checkbox"
                        checked={t.inAppEnabled}
                        disabled={t.isMandatory}
                        onChange={() => handleToggleChannel(t, "IN_APP", t.inAppEnabled)}
                        className={cn(
                          "w-4 h-4 rounded text-blue-600 focus:ring-blue-500",
                          t.isMandatory ? "cursor-not-allowed opacity-50" : "cursor-pointer"
                        )}
                        title={t.isMandatory ? "Mandatory: In-App channel is permanently locked" : "Toggle In-App channel"}
                      />
                    </td>

                    {/* Email Channel */}
                    <td className="py-2.5 px-3 text-center">
                      <input
                        type="checkbox"
                        disabled={!settings?.emailAvailable}
                        checked={Boolean(settings?.emailAvailable && t.emailEnabled)}
                        onChange={() => handleToggleChannel(t, "EMAIL", t.emailEnabled)}
                        className={cn(
                          "w-4 h-4 rounded text-emerald-600 focus:ring-emerald-500",
                          !settings?.emailAvailable ? "cursor-not-allowed opacity-40" : "cursor-pointer"
                        )}
                        title={
                          !settings?.emailAvailable
                            ? "Email delivery is not configured on this system"
                            : "Toggle Email channel"
                        }
                      />
                    </td>

                    {/* Actions */}
                    <td className="py-2.5 px-3 text-center">
                      <SecondaryButton
                        size="sm"
                        onClick={() => handleOpenTemplateModal(t)}
                        className="text-[11px] h-7 gap-1"
                      >
                        <FileCode className="w-3 h-3 text-blue-600" />
                        <span>Template</span>
                      </SecondaryButton>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </AppCard>

      {/* Level 2: Template Management Modal */}
      <FormDialog
        open={templateModalOpen}
        onOpenChange={setTemplateModalOpen}
        title={`Edit Template: ${selectedType?.notificationName || ""}`}
        description="Configure titles, message templates, action deep-links, and test placeholder replacements."
        maxWidth="max-w-2xl"
        footer={
          <div className="flex items-center justify-between w-full">
            <SecondaryButton onClick={() => setTemplateModalOpen(false)}>Cancel</SecondaryButton>
            <PrimaryButton onClick={handleSaveTemplate} disabled={templateSaving || templateLoading}>
              <Save className="w-4 h-4 mr-1.5" />
              {templateSaving ? "Saving..." : "Save Template"}
            </PrimaryButton>
          </div>
        }
      >
        {templateDetails ? (
          <div className="space-y-4">
            {/* Channel Switcher */}
            <div className="flex items-center gap-2 border-b border-slate-200 pb-2">
              <span className="text-xs font-semibold text-slate-700">Channel:</span>
              <button
                type="button"
                onClick={() => {
                  setTemplateChannel("IN_APP");
                  if (selectedType) void loadTemplate(selectedType.notificationTypeId, "IN_APP");
                }}
                className={cn(
                  "px-3 py-1 text-xs font-semibold rounded-md transition-colors",
                  templateChannel === "IN_APP" ? "bg-blue-600 text-white" : "bg-slate-100 text-slate-700 hover:bg-slate-200"
                )}
              >
                In-App
              </button>
              <button
                type="button"
                onClick={() => {
                  setTemplateChannel("EMAIL");
                  if (selectedType) void loadTemplate(selectedType.notificationTypeId, "EMAIL");
                }}
                className={cn(
                  "px-3 py-1 text-xs font-semibold rounded-md transition-colors",
                  templateChannel === "EMAIL" ? "bg-blue-600 text-white" : "bg-slate-100 text-slate-700 hover:bg-slate-200"
                )}
              >
                Email
              </button>
            </div>

            {/* Template Inputs */}
            <FormField label="Title Template" required>
              <TextInput
                value={templateDetails.titleTemplate}
                onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                  const val = e.target.value;
                  setTemplateDetails({ ...templateDetails, titleTemplate: val });
                  void runPreview(val, templateDetails.messageTemplate, templateDetails.actionUrlTemplate);
                }}
              />
            </FormField>

            <FormField label="Message Template" required>
              <textarea
                value={templateDetails.messageTemplate}
                rows={3}
                onChange={(e: React.ChangeEvent<HTMLTextAreaElement>) => {
                  const val = e.target.value;
                  setTemplateDetails({ ...templateDetails, messageTemplate: val });
                  void runPreview(templateDetails.titleTemplate, val, templateDetails.actionUrlTemplate);
                }}
                className="w-full text-xs p-2.5 border border-slate-300 rounded-md focus:outline-none focus:ring-1 focus:ring-blue-500 font-sans"
              />
            </FormField>

            <FormField
              label="Action Navigation URL"
              description="Must be a safe relative route starting with '/' (e.g. /main/leave/my-requests). External and script URLs are blocked."
            >
              <TextInput
                value={templateDetails.actionUrlTemplate || ""}
                onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
                  const val = e.target.value;
                  setTemplateDetails({ ...templateDetails, actionUrlTemplate: val });
                  void runPreview(templateDetails.titleTemplate, templateDetails.messageTemplate, val);
                }}
                placeholder="/main/leave/my-requests"
              />
            </FormField>

            {/* Available Placeholders */}
            <div>
              <span className="text-xs font-semibold text-slate-700 block mb-1.5">Available Template Placeholders:</span>
              <div className="flex flex-wrap gap-1.5">
                {(templateDetails.availablePlaceholders || []).map((ph) => (
                  <button
                    key={ph}
                    type="button"
                    onClick={() => {
                      const newMsg = templateDetails.messageTemplate + " " + ph;
                      setTemplateDetails({ ...templateDetails, messageTemplate: newMsg });
                      void runPreview(templateDetails.titleTemplate, newMsg, templateDetails.actionUrlTemplate);
                    }}
                    className="px-2 py-0.5 rounded text-[10px] font-mono bg-slate-100 text-blue-700 border border-slate-200 hover:bg-blue-50 transition-colors"
                    title="Click to append placeholder"
                  >
                    {ph}
                  </button>
                ))}
              </div>
            </div>

            {/* Live Preview Card */}
            <div className="p-3.5 bg-slate-50 border border-slate-200 rounded-lg space-y-2">
              <div className="flex items-center gap-1.5 text-xs font-semibold text-slate-800">
                <Eye className="w-3.5 h-3.5 text-blue-600" />
                <span>Live Template Preview (Sample Context)</span>
              </div>

              {previewData ? (
                <div className="bg-white p-3 rounded border border-slate-200 space-y-1.5">
                  <div className="text-xs font-bold text-slate-900">{previewData.renderedTitle}</div>
                  <div className="text-xs text-slate-700 whitespace-pre-wrap">{previewData.renderedMessage}</div>
                  {previewData.renderedActionUrl && (
                    <div className="text-[11px] text-blue-600 flex items-center gap-1 mt-1 font-mono">
                      <ExternalLink className="w-3 h-3" />
                      <span>{previewData.renderedActionUrl}</span>
                    </div>
                  )}

                  {previewData.unresolvedPlaceholders.length > 0 && (
                    <div className="mt-2 text-[11px] text-amber-700 bg-amber-50 p-1.5 rounded border border-amber-200">
                      Unresolved: {previewData.unresolvedPlaceholders.join(", ")}
                    </div>
                  )}
                </div>
              ) : previewError ? (
                <div className="text-xs text-red-600">{previewError}</div>
              ) : (
                <div className="text-xs text-slate-400">Rendering preview...</div>
              )}
            </div>
          </div>
        ) : (
          <div className="py-6 text-center text-xs text-slate-400">Loading template details...</div>
        )}
      </FormDialog>
    </div>
  );
}

"use client";
// Renders the enhanced payroll settings configuration interface with structured sections,
// comprehensive readiness diagnostics, distinct Save Draft / Validate / Activate actions,
// and full compliance with enterprise design standards.

import React, { useEffect, useState, useCallback, useMemo, useRef } from "react";
import Link from "next/link";
import {
  Sliders,
  Plus,
  Search,
  Edit2,
  CheckCircle2,
  AlertTriangle,
  AlertCircle,
  Power,
  Eye,
  Calendar,
  Activity,
  Clock,
  ShieldCheck,
  Zap,
  CalendarX,
  Info,
  FileText,
  Check,
  ArrowRight,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import { useAppToast } from "@/Contexts/ToastContext";
import {
  formatHours,
  formatMultiplier,
} from "@/utils/formatters";
import {
  getOvertimePolicyLabel,
  getUnpaidLeavePolicyLabel,
  getMissingAttendancePolicyLabel,
  getPayrollIssueGuidance,
} from "@/utils/payrollLabels";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import { ConfirmDialog } from "@/components/dialogs/ConfirmDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import NumberInput from "@/components/forms/NumberInput";
import DateInput from "@/components/forms/DateInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton } from "@/components/ui/button";
import { Button } from "@/components/ui/button";
import {
  SmartSelect,
  SearchableSelect,
  SearchableSelectOption,
} from "@/components/select";
import { normalizeApiError } from "@/utils/error";
import { cn } from "@/lib/utils";
import { formatDisplayDate, formatDisplayDateTime } from "@/utils/datetime";

// ---------------------------------------------------------------------------
// TypeScript Interfaces matching backend DTOs & Enhanced UX Models
// ---------------------------------------------------------------------------

export interface PayrollSettingsListItem {
  settingID: number;
  settingCode: string;
  settingName: string;
  description: string | null;
  standardDailyHours: number;
  overtimeCalculationPolicy: string;
  overtimeMultiplier: number;
  overtimeSalaryComponentID: number | null;
  overtimeComponentCode: string | null;
  overtimeComponentName: string | null;
  unpaidLeaveCalculationPolicy: string;
  unpaidLeaveSalaryComponentID: number | null;
  unpaidLeaveComponentCode: string | null;
  unpaidLeaveComponentName: string | null;
  missingAttendancePolicy: string;
  requireApprovedAttendance: boolean;
  requireApprovedOvertime: boolean;
  effectiveFrom: string;
  effectiveTo: string | null;
  isActive: boolean;
  isConfigurationReady: boolean;
  readinessSummary: string | null;
  createdDate: string;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
  overtimeMinimumMinutes?: number;
  overtimeRoundingMethod?: string;
  overtimeRoundingIntervalMinutes?: number;
  overtimeDailyThresholdMinutes?: number;
  overtimeWeeklyThresholdMinutes?: number;
  excludeBreakMinutesFromOvertime?: boolean;
  holidayOvertimeMultiplier?: number;
  restDayOvertimeMultiplier?: number;
  currencyRoundingScale?: number;
  currencyRoundingMethod?: string;
  enableEpfEtf?: boolean;
  employeeEpfRate?: number;
  employerEpfRate?: number;
  employerEtfRate?: number;
  employeeEpfComponentID?: number | null;
  employeeEpfComponentCode?: string | null;
  employeeEpfComponentName?: string | null;
  employerEpfComponentID?: number | null;
  employerEpfComponentCode?: string | null;
  employerEpfComponentName?: string | null;
  employerEtfComponentID?: number | null;
  employerEtfComponentCode?: string | null;
  employerEtfComponentName?: string | null;
}

export interface PayrollSettingsValidationItem {
  code: string;
  message: string;
  severity: "ERROR" | "WARNING";
  fieldName?: string | null;
}

export interface PayrollSettingsReadinessResponse {
  isReady: boolean;
  activeCount: number;
  activeSettingID: number | null;
  activeSettingCode: string | null;
  activeSettingName: string | null;
  activeEffectiveFrom: string | null;
  activeEffectiveTo: string | null;
  errorCount: number;
  warningCount: number;
  issues: PayrollSettingsValidationItem[];
}

export interface PayrollSalaryComponentLookupItem {
  salaryComponentID: number;
  componentCode: string;
  componentName: string;
  componentType: string;
  calculationType: string;
  isActive: boolean;
}

export interface ConfigurationEvaluation {
  status: "ACTIVE" | "VALID" | "DRAFT";
  statusLabel: string;
  isValid: boolean;
  blockers: string[];
  warnings: string[];
}

export type FormSectionKey =
  | "general"
  | "attendance"
  | "leave"
  | "overtime"
  | "rules"
  | "checklist";

// ---------------------------------------------------------------------------
// Policy Enumeration Options with Enterprise Explanations
// ---------------------------------------------------------------------------

const OVERTIME_POLICY_OPTIONS: SearchableSelectOption[] = [
  {
    value: "BASIC_HOURLY",
    label: "Basic Hourly Rate (Recommended Statutory)",
    description: "(Basic Salary / Scheduled Monthly Hours) × Multiplier × OT Hours",
  },
  {
    value: "GROSS_HOURLY",
    label: "Gross Hourly Rate",
    description: "(Gross Salary / Scheduled Monthly Hours) × Multiplier × OT Hours",
  },
  {
    value: "NONE",
    label: "No Overtime (Disabled)",
    description: "Recorded overtime minutes will not generate payroll earnings",
  },
];

const UNPAID_LEAVE_POLICY_OPTIONS: SearchableSelectOption[] = [
  {
    value: "BASIC_FIXED_30_DAYS",
    label: "Basic / 30 Days (Recommended Enterprise Standard)",
    description: "Daily Deduction = (Basic Salary / 30.00) × Unpaid Absence Days",
  },
  {
    value: "BASIC_SCHEDULED_DAYS",
    label: "Basic / Scheduled Working Days",
    description: "Daily Deduction = (Basic Salary / Scheduled Days in Period) × Unpaid Days",
  },
  {
    value: "BASIC_CALENDAR_DAYS",
    label: "Basic / Calendar Days in Month",
    description: "Daily Deduction = (Basic Salary / Total Calendar Days in Month) × Unpaid Days",
  },
  {
    value: "GROSS_SCHEDULED_DAYS",
    label: "Gross / Scheduled Working Days",
    description: "Daily Deduction = (Gross Salary / Scheduled Days in Period) × Unpaid Days",
  },
  {
    value: "GROSS_CALENDAR_DAYS",
    label: "Gross / Calendar Days in Month",
    description: "Daily Deduction = (Gross Salary / Total Calendar Days in Month) × Unpaid Days",
  },
  {
    value: "NONE",
    label: "No Deduction (Recorded Only)",
    description: "Unpaid absences are tracked for records only without deducting salary",
  },
];

const MISSING_ATTENDANCE_POLICY_OPTIONS: SearchableSelectOption[] = [
  {
    value: "BLOCK_EMPLOYEE",
    label: "Block Employee Calculation (Recommended)",
    description: "Halts calculation for affected employee until attendance logs are reviewed and regularized",
  },
  {
    value: "BLOCK_BATCH",
    label: "Block Entire Batch Run",
    description: "Stops the entire period payroll process if any employee has unrecorded attendance",
  },
  {
    value: "MARK_ABSENT",
    label: "Deduct as Unpaid Absence",
    description: "Treats unrecorded working days as unpaid absence and applies deduction",
  },
  {
    value: "IGNORE_WITH_WARNING",
    label: "Assume Full Attendance (Warning Only)",
    description: "Compensates unrecorded days as full attendance and flags a warning in the calculation audit log",
  },
];

const OVERTIME_ROUNDING_OPTIONS: SearchableSelectOption[] = [
  {
    value: "NONE",
    label: "Exact Logged Minutes (No Rounding)",
    description: "Overtime is calculated using exact recorded biometric minutes",
  },
  {
    value: "ROUND_DOWN",
    label: "Round Down to Interval (Floor)",
    description: "Truncate to nearest configured interval (e.g. 15 mins)",
  },
  {
    value: "ROUND_UP",
    label: "Round Up to Interval (Ceiling)",
    description: "Round up to nearest configured interval (e.g. 15 mins)",
  },
  {
    value: "ROUND_NEAREST",
    label: "Round to Nearest Interval",
    description: "Round to closest interval (e.g. 15 mins)",
  },
];

const CURRENCY_ROUNDING_OPTIONS: SearchableSelectOption[] = [
  {
    value: "AWAY_FROM_ZERO",
    label: "Commercial Rounding (Half Up / Away from Zero)",
    description: "Standard financial practice: 0.005 rounds up to 0.01 (Default for LKR)",
  },
  {
    value: "HALF_EVEN",
    label: "Banker's Rounding (Round to Nearest Even)",
    description: "Minimizes cumulative statistical bias by rounding 0.005 to nearest even digit",
  },
  {
    value: "TRUNCATE",
    label: "Truncate / Floor",
    description: "Discards fractional cents below the scale without rounding up",
  },
];

// Helper: Formats ISO date string to YYYY-MM-DD for <input type="date">
function toIsoDateInput(d: string | null | undefined): string {
  if (!d) return "";
  const m = d.trim().match(/^(\d{4}-\d{2}-\d{2})/);
  return m ? m[1] : "";
}

// Helper: Formats date for display ("10 Dec 2026")
function formatDate(d: string | null | undefined): string {
  return formatDisplayDate(d, "—");
}

// ---------------------------------------------------------------------------
// Main Component: PayrollSettingsPage
// ---------------------------------------------------------------------------

export default function PayrollSettingsPage() {
  const [settings, setSettings] = useState<PayrollSettingsListItem[]>([]);
  const [readiness, setReadiness] = useState<PayrollSettingsReadinessResponse | null>(null);
  const [earningComponents, setEarningComponents] = useState<PayrollSalaryComponentLookupItem[]>([]);
  const [deductionComponents, setDeductionComponents] = useState<PayrollSalaryComponentLookupItem[]>([]);

  // Filters & Page State
  const [statusFilter, setStatusFilter] = useState<string>("ALL");
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [loading, setLoading] = useState<boolean>(true);
  const [isRefreshing, setIsRefreshing] = useState<boolean>(false);
  const toast = useAppToast();

  // Modals & Active Workflows
  const [showAddEditModal, setShowAddEditModal] = useState<boolean>(false);
  const [editingSetting, setEditingSetting] = useState<PayrollSettingsListItem | null>(null);
  const [showDetailsModal, setShowDetailsModal] = useState<boolean>(false);
  const [viewingSetting, setViewingSetting] = useState<PayrollSettingsListItem | null>(null);
  const [showActivateModal, setShowActivateModal] = useState<boolean>(false);
  const [settingToActivate, setSettingToActivate] = useState<PayrollSettingsListItem | null>(null);
  const [actionInProgress, setActionInProgress] = useState<boolean>(false);

  // Form Section Navigation
  const [activeFormSection, setActiveFormSection] = useState<FormSectionKey>("general");

  // Input Focus Refs for Quick Remediation
  const settingCodeInputRef = useRef<HTMLInputElement>(null);
  const settingNameInputRef = useRef<HTMLInputElement>(null);
  const standardDailyHoursInputRef = useRef<HTMLInputElement>(null);
  const overtimeMultiplierInputRef = useRef<HTMLInputElement>(null);
  const effectiveFromInputRef = useRef<HTMLInputElement>(null);
  const effectiveToInputRef = useRef<HTMLInputElement>(null);

  // Form State
  const initialFormState = {
    settingCode: "",
    settingName: "",
    description: "",
    standardDailyHours: 8.0,
    overtimeCalculationPolicy: "BASIC_HOURLY",
    overtimeMultiplier: 1.5,
    holidayOvertimeMultiplier: 2.0,
    restDayOvertimeMultiplier: 1.5,
    overtimeMinimumMinutes: 0,
    overtimeRoundingMethod: "NONE",
    overtimeRoundingIntervalMinutes: 1,
    overtimeSalaryComponentID: "" as string | number,
    unpaidLeaveCalculationPolicy: "BASIC_FIXED_30_DAYS",
    unpaidLeaveSalaryComponentID: "" as string | number,
    missingAttendancePolicy: "BLOCK_EMPLOYEE",
    requireApprovedAttendance: true,
    requireApprovedOvertime: true,
    currencyRoundingScale: 2,
    currencyRoundingMethod: "AWAY_FROM_ZERO",
    enableEpfEtf: true,
    employeeEpfRate: 8.0,
    employerEpfRate: 12.0,
    employerEtfRate: 3.0,
    employeeEpfComponentID: "" as string | number,
    employerEpfComponentID: "" as string | number,
    employerEtfComponentID: "" as string | number,
    effectiveFrom: new Date().toISOString().split("T")[0],
    effectiveTo: "",
  };

  const [formData, setFormData] = useState(initialFormState);
  const [formErrors, setFormErrors] = useState<Record<string, string>>({});
  const [formValidationNotice, setFormValidationNotice] = useState<{
    type: "success" | "error" | "warning";
    message: string;
    blockers: string[];
  } | null>(null);

  // -------------------------------------------------------------------------
  // Data Fetching: Readiness, Salary Components, Settings List
  // -------------------------------------------------------------------------

  const fetchReadiness = useCallback(async () => {
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollSettings/readiness`, {
        credentials: "include",
      });
      if (res.ok) {
        const json = await res.json();
        const raw = json.data || json;
        const errors: PayrollSettingsValidationItem[] = Array.isArray(raw.errors) ? raw.errors : [];
        const warnings: PayrollSettingsValidationItem[] = Array.isArray(raw.warnings) ? raw.warnings : [];
        const combinedIssues = [...errors, ...warnings];

        const normalized: PayrollSettingsReadinessResponse = {
          isReady: Boolean(raw.isReady),
          activeCount: raw.activeSettingsCount ?? raw.activeCount ?? 0,
          activeSettingID: raw.settingID ?? raw.activeSettingID ?? null,
          activeSettingCode: raw.settingCode ?? raw.activeSettingCode ?? null,
          activeSettingName: raw.settingName ?? raw.activeSettingName ?? null,
          activeEffectiveFrom: raw.effectiveFrom ?? raw.activeEffectiveFrom ?? null,
          activeEffectiveTo: raw.effectiveTo ?? raw.activeEffectiveTo ?? null,
          errorCount: errors.length || raw.errorCount || 0,
          warningCount: warnings.length || raw.warningCount || 0,
          issues: combinedIssues.length > 0 ? combinedIssues : (Array.isArray(raw.issues) ? raw.issues : []),
        };
        setReadiness(normalized);
      }
    } catch (err) {
      console.error("Failed to fetch payroll settings readiness:", err);
    }
  }, []);

  const fetchSalaryComponents = useCallback(async () => {
    try {
      const baseUrl = await getApiBaseUrl();
      const [earnRes, dedRes] = await Promise.all([
        fetch(`${baseUrl}/api/PayrollSettings/salary-components?componentType=EARNING`, { credentials: "include" }),
        fetch(`${baseUrl}/api/PayrollSettings/salary-components?componentType=DEDUCTION`, { credentials: "include" }),
      ]);

      if (earnRes.ok) {
        const json = await earnRes.json();
        const items = Array.isArray(json) ? json : (json.data || []);
        setEarningComponents(Array.isArray(items) ? items : []);
      } else {
        setEarningComponents([]);
      }

      if (dedRes.ok) {
        const json = await dedRes.json();
        const items = Array.isArray(json) ? json : (json.data || []);
        setDeductionComponents(Array.isArray(items) ? items : []);
      } else {
        setDeductionComponents([]);
      }
    } catch (err) {
      console.error("Failed to fetch salary components:", err);
      setEarningComponents([]);
      setDeductionComponents([]);
    }
  }, []);

  const fetchSettings = useCallback(async () => {
    try {
      const baseUrl = await getApiBaseUrl();
      const q = new URLSearchParams();
      if (statusFilter !== "ALL") q.append("status", statusFilter);
      if (searchTerm.trim()) q.append("searchTerm", searchTerm.trim());
      q.append("pageNumber", "1");
      q.append("pageSize", "100");

      const res = await fetch(`${baseUrl}/api/PayrollSettings?${q.toString()}`, {
        credentials: "include",
      });

      if (res.ok) {
        const json = await res.json();
        const items = json.data?.records || json.data?.items || json.records || json.items || (Array.isArray(json) ? json : []);
        setSettings(Array.isArray(items) ? items : []);
      } else {
        const errData = await res.json().catch(() => ({}));
        toast.error(errData.message || `Failed to load payroll settings (HTTP ${res.status}).`);
        setSettings([]);
      }
    } catch (err) {
      console.error("Failed to load payroll settings:", err);
      toast.error("Network error loading payroll settings. Ensure the backend server is running.");
      setSettings([]);
    } finally {
      setLoading(false);
      setIsRefreshing(false);
    }
  }, [statusFilter, searchTerm, toast]);

  const handleRefresh = async () => {
    setIsRefreshing(true);
    await Promise.all([fetchReadiness(), fetchSettings(), fetchSalaryComponents()]);
  };

  useEffect(() => {
    async function init() {
      try {
        await Promise.all([fetchReadiness(), fetchSettings(), fetchSalaryComponents()]);
      } catch (err) {
        console.error("Initialization error:", err);
      }
    }
    init();
  }, [fetchReadiness, fetchSettings, fetchSalaryComponents]);

  // Active policy derived from settings
  const activeSetting = useMemo(() => {
    const list = Array.isArray(settings) ? settings : [];
    return list.find((s) => s.isActive) || null;
  }, [settings]);

  // Component options for select dropdowns
  const overtimeComponentOptions = useMemo<SearchableSelectOption[]>(() => {
    const list = Array.isArray(earningComponents) ? earningComponents : [];
    return list.map((c) => ({
      value: String(c.salaryComponentID),
      label: `${c.componentCode} — ${c.componentName}`,
      description: `Type: ${c.componentType} (${c.calculationType})`,
      keywords: [c.componentCode, c.componentName, c.calculationType],
    }));
  }, [earningComponents]);

  const unpaidLeaveComponentOptions = useMemo<SearchableSelectOption[]>(() => {
    const list = Array.isArray(deductionComponents) ? deductionComponents : [];
    return list.map((c) => ({
      value: String(c.salaryComponentID),
      label: `${c.componentCode} — ${c.componentName}`,
      description: `Type: ${c.componentType} (${c.calculationType})`,
      keywords: [c.componentCode, c.componentName, c.calculationType],
    }));
  }, [deductionComponents]);

  // -------------------------------------------------------------------------
  // Configuration Status & Blocker Evaluator
  // -------------------------------------------------------------------------

  const evaluateSetting = useCallback(
    (item: PayrollSettingsListItem): ConfigurationEvaluation => {
      if (item.isActive) {
        return {
          status: "ACTIVE",
          statusLabel: "Active Policy",
          isValid: true,
          blockers: [],
          warnings: [],
        };
      }

      const blockers: string[] = [];
      const warnings: string[] = [];

      // Daily hours check
      if (!item.standardDailyHours || item.standardDailyHours <= 0 || item.standardDailyHours > 24) {
        blockers.push("Standard Daily Hours must be between 0.25 and 24.00 hrs.");
      }

      // Overtime checks
      if (item.overtimeCalculationPolicy !== "NONE") {
        if (!item.overtimeMultiplier || item.overtimeMultiplier <= 0) {
          blockers.push("Overtime multiplier must be greater than 0 (e.g. 1.5x).");
        }
        if (!item.overtimeSalaryComponentID) {
          blockers.push("Overtime requires an active EARNING salary component.");
        }
      }

      // Unpaid leave checks
      if (item.unpaidLeaveCalculationPolicy !== "NONE") {
        if (!item.unpaidLeaveSalaryComponentID) {
          blockers.push("Unpaid leave requires an active DEDUCTION salary component.");
        }
      }

      // Effective date checks
      if (!item.effectiveFrom) {
        blockers.push("Effective From date is required.");
      }
      if (item.effectiveFrom && item.effectiveTo) {
        const fromT = new Date(item.effectiveFrom).getTime();
        const toT = new Date(item.effectiveTo).getTime();
        if (!isNaN(fromT) && !isNaN(toT) && toT < fromT) {
          blockers.push("Effective To date cannot be earlier than Effective From.");
        }
      }
      if (item.effectiveTo) {
        const toT = new Date(item.effectiveTo).getTime();
        const todayT = new Date().setHours(0, 0, 0, 0);
        if (!isNaN(toT) && toT < todayT) {
          blockers.push("Configuration has expired (Effective To is in the past).");
        }
      }

      const isValid = blockers.length === 0;

      return {
        status: isValid ? "VALID" : "DRAFT",
        statusLabel: isValid ? "Valid Draft (Ready)" : "Incomplete Draft",
        isValid,
        blockers,
        warnings,
      };
    },
    []
  );

  // Form evaluation in real-time
  const formEvaluation = useMemo<ConfigurationEvaluation>(() => {
    const blockers: string[] = [];
    const warnings: string[] = [];

    if (!formData.settingCode.trim()) {
      blockers.push("Setting Code is required.");
    } else if (!/^[A-Z0-9_-]+$/.test(formData.settingCode.trim())) {
      blockers.push("Setting Code may only contain uppercase letters, numbers, hyphens, and underscores.");
    }

    if (!formData.settingName.trim()) {
      blockers.push("Setting Name is required.");
    }

    if (
      !formData.standardDailyHours ||
      Number(formData.standardDailyHours) < 0.25 ||
      Number(formData.standardDailyHours) > 24
    ) {
      blockers.push("Standard Daily Hours must be between 0.25 and 24.00 hrs.");
    }

    if (formData.overtimeCalculationPolicy !== "NONE") {
      if (!formData.overtimeMultiplier || Number(formData.overtimeMultiplier) <= 0) {
        blockers.push("Overtime multiplier must be greater than 0 (e.g. 1.5x).");
      }
      if (!formData.overtimeSalaryComponentID) {
        blockers.push("Overtime requires an active EARNING salary component.");
      }
    }

    if (formData.unpaidLeaveCalculationPolicy !== "NONE") {
      if (!formData.unpaidLeaveSalaryComponentID) {
        blockers.push("Unpaid leave requires an active DEDUCTION salary component.");
      }
    }

    if (!formData.effectiveFrom) {
      blockers.push("Effective From date is required.");
    }

    if (formData.effectiveFrom && formData.effectiveTo) {
      const fromTime = new Date(formData.effectiveFrom).getTime();
      const toTime = new Date(formData.effectiveTo).getTime();
      if (!isNaN(fromTime) && !isNaN(toTime) && toTime < fromTime) {
        blockers.push("Effective To date cannot be earlier than Effective From.");
      }
    }

    if (formData.effectiveTo) {
      const toTime = new Date(formData.effectiveTo).getTime();
      const todayTime = new Date().setHours(0, 0, 0, 0);
      if (!isNaN(toTime) && toTime < todayTime) {
        blockers.push("Configuration has expired (Effective To is in the past).");
      }
    }

    const isValid = blockers.length === 0;

    return {
      status: editingSetting?.isActive ? "ACTIVE" : isValid ? "VALID" : "DRAFT",
      statusLabel: editingSetting?.isActive
        ? "Active Policy"
        : isValid
        ? "Valid (Ready for Activation)"
        : "Incomplete Draft",
      isValid,
      blockers,
      warnings,
    };
  }, [formData, editingSetting]);

  // Filtered settings
  const filteredSettings = useMemo(() => {
    return settings.filter((item) => {
      const evaluation = evaluateSetting(item);
      if (statusFilter === "ACTIVE") return item.isActive;
      if (statusFilter === "VALID") return !item.isActive && evaluation.isValid;
      if (statusFilter === "DRAFT") return !item.isActive && !evaluation.isValid;
      return true;
    });
  }, [settings, statusFilter, evaluateSetting]);

  // Valid draft configuration candidates for immediate activation
  const validDrafts = useMemo(() => {
    return settings.filter((item) => !item.isActive && evaluateSetting(item).isValid);
  }, [settings, evaluateSetting]);

  // -------------------------------------------------------------------------
  // Modal Open Handlers: Create, Edit, Details, Activate
  // -------------------------------------------------------------------------

  const openAddModal = () => {
    setEditingSetting(null);
    const earnList = Array.isArray(earningComponents) ? earningComponents : [];
    const dedList = Array.isArray(deductionComponents) ? deductionComponents : [];
    setFormData({
      ...initialFormState,
      overtimeSalaryComponentID: earnList[0]?.salaryComponentID ? String(earnList[0].salaryComponentID) : "",
      unpaidLeaveSalaryComponentID: dedList[0]?.salaryComponentID ? String(dedList[0].salaryComponentID) : "",
    });
    setFormErrors({});
    setFormValidationNotice(null);
    setActiveFormSection("general");
    setShowAddEditModal(true);
  };

  const openEditModal = useCallback((item: PayrollSettingsListItem) => {
    setEditingSetting(item);
    setFormData({
      settingCode: item.settingCode,
      settingName: item.settingName,
      description: item.description || "",
      standardDailyHours: item.standardDailyHours,
      overtimeCalculationPolicy: item.overtimeCalculationPolicy,
      overtimeMultiplier: item.overtimeMultiplier ?? 1.5,
      holidayOvertimeMultiplier: item.holidayOvertimeMultiplier ?? 2.0,
      restDayOvertimeMultiplier: item.restDayOvertimeMultiplier ?? 1.5,
      overtimeMinimumMinutes: item.overtimeMinimumMinutes ?? 0,
      overtimeRoundingMethod: item.overtimeRoundingMethod ?? "NONE",
      overtimeRoundingIntervalMinutes: item.overtimeRoundingIntervalMinutes ?? 1,
      overtimeSalaryComponentID: item.overtimeSalaryComponentID ? String(item.overtimeSalaryComponentID) : "",
      unpaidLeaveCalculationPolicy: item.unpaidLeaveCalculationPolicy,
      unpaidLeaveSalaryComponentID: item.unpaidLeaveSalaryComponentID ? String(item.unpaidLeaveSalaryComponentID) : "",
      missingAttendancePolicy: item.missingAttendancePolicy,
      requireApprovedAttendance: item.requireApprovedAttendance,
      requireApprovedOvertime: item.requireApprovedOvertime,
      currencyRoundingScale: item.currencyRoundingScale ?? 2,
      currencyRoundingMethod: item.currencyRoundingMethod ?? "AWAY_FROM_ZERO",
      enableEpfEtf: item.enableEpfEtf ?? true,
      employeeEpfRate: item.employeeEpfRate ?? 8.0,
      employerEpfRate: item.employerEpfRate ?? 12.0,
      employerEtfRate: item.employerEtfRate ?? 3.0,
      employeeEpfComponentID: item.employeeEpfComponentID ? String(item.employeeEpfComponentID) : "",
      employerEpfComponentID: item.employerEpfComponentID ? String(item.employerEpfComponentID) : "",
      employerEtfComponentID: item.employerEtfComponentID ? String(item.employerEtfComponentID) : "",
      effectiveFrom: toIsoDateInput(item.effectiveFrom),
      effectiveTo: item.effectiveTo ? toIsoDateInput(item.effectiveTo) : "",
    });
    setFormErrors({});
    setFormValidationNotice(null);
    setActiveFormSection("general");
    setShowAddEditModal(true);
  }, []);

  const openDetailsModal = useCallback((item: PayrollSettingsListItem) => {
    setViewingSetting(item);
    setShowDetailsModal(true);
  }, []);

  const openActivateModal = useCallback(
    (item: PayrollSettingsListItem) => {
      const evaluation = evaluateSetting(item);
      if (!evaluation.isValid) {
        toast.error(
          `Cannot activate configuration '${item.settingCode}'. Blocking issues: ${evaluation.blockers.join(" • ")}`
        );
        return;
      }
      setSettingToActivate(item);
      setShowActivateModal(true);
    },
    [evaluateSetting, toast]
  );

  // -------------------------------------------------------------------------
  // Form Field Validation Logic
  // -------------------------------------------------------------------------

  const runFieldValidation = (): boolean => {
    const errors: Record<string, string> = {};

    // General Section
    if (!formData.settingCode.trim()) {
      errors.settingCode = "Setting Code is required.";
    } else if (formData.settingCode.trim().length > 50) {
      errors.settingCode = "Setting Code cannot exceed 50 characters.";
    } else if (!/^[A-Z0-9_-]+$/.test(formData.settingCode.trim())) {
      errors.settingCode = "Setting Code may only contain uppercase letters, numbers, hyphens, and underscores.";
    }

    if (!formData.settingName.trim()) {
      errors.settingName = "Setting Name is required.";
    } else if (formData.settingName.trim().length > 150) {
      errors.settingName = "Setting Name cannot exceed 150 characters.";
    }

    if (!formData.effectiveFrom) {
      errors.effectiveFrom = "Effective From date is required.";
    }

    if (formData.effectiveFrom && formData.effectiveTo) {
      const fromTime = new Date(formData.effectiveFrom).getTime();
      const toTime = new Date(formData.effectiveTo).getTime();
      if (!isNaN(fromTime) && !isNaN(toTime) && toTime < fromTime) {
        errors.effectiveTo = "Effective To date cannot be earlier than Effective From date.";
      }
    }

    if (formData.effectiveTo) {
      const toTime = new Date(formData.effectiveTo).getTime();
      const todayTime = new Date().setHours(0, 0, 0, 0);
      if (!isNaN(toTime) && toTime < todayTime) {
        errors.effectiveTo = "Configuration has expired (Effective To is in the past).";
      }
    }

    // Attendance & Working Days Section
    if (
      !formData.standardDailyHours ||
      Number(formData.standardDailyHours) < 0.25 ||
      Number(formData.standardDailyHours) > 24
    ) {
      errors.standardDailyHours = "Standard Daily Hours must be between 0.25 and 24.00 hrs.";
    }

    // Overtime Section
    if (formData.overtimeCalculationPolicy !== "NONE") {
      if (!formData.overtimeMultiplier || Number(formData.overtimeMultiplier) <= 0) {
        errors.overtimeMultiplier = "Overtime Multiplier must be greater than 0 (e.g. 1.50).";
      }
      if (!formData.overtimeSalaryComponentID) {
        errors.overtimeSalaryComponentID = "Overtime Salary Component is required when policy is active.";
      }
    }

    // Leave & Absence Section
    if (formData.unpaidLeaveCalculationPolicy !== "NONE") {
      if (!formData.unpaidLeaveSalaryComponentID) {
        errors.unpaidLeaveSalaryComponentID = "Unpaid Leave Salary Component is required when policy is active.";
      }
    }

    setFormErrors(errors);

    // Auto-focus first invalid control
    if (errors.settingCode) {
      setActiveFormSection("general");
      settingCodeInputRef.current?.focus();
    } else if (errors.settingName) {
      setActiveFormSection("general");
      settingNameInputRef.current?.focus();
    } else if (errors.effectiveFrom) {
      setActiveFormSection("general");
      effectiveFromInputRef.current?.focus();
    } else if (errors.effectiveTo) {
      setActiveFormSection("general");
      effectiveToInputRef.current?.focus();
    } else if (errors.standardDailyHours) {
      setActiveFormSection("attendance");
      standardDailyHoursInputRef.current?.focus();
    } else if (errors.overtimeMultiplier) {
      setActiveFormSection("overtime");
      overtimeMultiplierInputRef.current?.focus();
    } else if (errors.overtimeSalaryComponentID) {
      setActiveFormSection("overtime");
    } else if (errors.unpaidLeaveSalaryComponentID) {
      setActiveFormSection("leave");
    }

    return Object.keys(errors).length === 0;
  };

  // -------------------------------------------------------------------------
  // Distinct Actions: Save Draft, Validate, and Activate
  // -------------------------------------------------------------------------

  // 1. Action: Validate Configuration (Diagnostic Pre-Flight)
  const handleValidateForm = () => {
    const isValid = runFieldValidation();
    if (isValid) {
      setFormValidationNotice({
        type: "success",
        message: "All configuration rules are valid. This policy is ready for immediate activation.",
        blockers: [],
      });
      setActiveFormSection("checklist");
      toast.success("Configuration validation passed with 0 blocking issues.");
    } else {
      setFormValidationNotice({
        type: "error",
        message: `Validation failed with ${formEvaluation.blockers.length} blocking issue(s). Review highlighted fields below.`,
        blockers: formEvaluation.blockers,
      });
      toast.warning(`Validation incomplete: ${formEvaluation.blockers.length} issue(s) need attention.`);
    }
  };

  // 2. Action: Save Draft (Persists record without forcing immediate activation)
  const handleSaveDraft = async () => {
    // Save draft requires at least Setting Code and Setting Name
    const minimalErrors: Record<string, string> = {};
    if (!formData.settingCode.trim()) {
      minimalErrors.settingCode = "Setting Code is required to save a draft.";
    }
    if (!formData.settingName.trim()) {
      minimalErrors.settingName = "Setting Name is required to save a draft.";
    }

    if (Object.keys(minimalErrors).length > 0) {
      setFormErrors((prev) => ({ ...prev, ...minimalErrors }));
      setActiveFormSection("general");
      settingCodeInputRef.current?.focus();
      toast.error("Please provide a Setting Code and Setting Name to save draft.");
      return;
    }

    setActionInProgress(true);

    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        settingID: editingSetting ? editingSetting.settingID : null,
        settingCode: formData.settingCode.trim().toUpperCase(),
        settingName: formData.settingName.trim(),
        description: formData.description.trim() || null,
        standardDailyHours: Number(formData.standardDailyHours || 8.0),
        overtimeCalculationPolicy: formData.overtimeCalculationPolicy,
        overtimeMultiplier:
          formData.overtimeCalculationPolicy === "NONE" ? 1.0 : Number(formData.overtimeMultiplier || 1.5),
        overtimeSalaryComponentID:
          formData.overtimeCalculationPolicy === "NONE"
            ? null
            : formData.overtimeSalaryComponentID
            ? Number(formData.overtimeSalaryComponentID)
            : null,
        holidayOvertimeMultiplier: Number(formData.holidayOvertimeMultiplier || 2.0),
        restDayOvertimeMultiplier: Number(formData.restDayOvertimeMultiplier || 1.5),
        overtimeMinimumMinutes: Number(formData.overtimeMinimumMinutes || 0),
        overtimeRoundingMethod: formData.overtimeRoundingMethod || "NONE",
        overtimeRoundingIntervalMinutes: Number(formData.overtimeRoundingIntervalMinutes || 1),
        unpaidLeaveCalculationPolicy: formData.unpaidLeaveCalculationPolicy,
        unpaidLeaveSalaryComponentID:
          formData.unpaidLeaveCalculationPolicy === "NONE"
            ? null
            : formData.unpaidLeaveSalaryComponentID
            ? Number(formData.unpaidLeaveSalaryComponentID)
            : null,
        missingAttendancePolicy: formData.missingAttendancePolicy,
        requireApprovedAttendance: formData.requireApprovedAttendance,
        requireApprovedOvertime: formData.requireApprovedOvertime,
        currencyRoundingScale: Number(formData.currencyRoundingScale || 2),
        currencyRoundingMethod: formData.currencyRoundingMethod || "AWAY_FROM_ZERO",
        enableEpfEtf: Boolean(formData.enableEpfEtf),
        employeeEpfRate: Number(formData.employeeEpfRate ?? 8),
        employerEpfRate: Number(formData.employerEpfRate ?? 12),
        employerEtfRate: Number(formData.employerEtfRate ?? 3),
        employeeEpfComponentID: formData.employeeEpfComponentID ? Number(formData.employeeEpfComponentID) : null,
        employerEpfComponentID: formData.employerEpfComponentID ? Number(formData.employerEpfComponentID) : null,
        employerEtfComponentID: formData.employerEtfComponentID ? Number(formData.employerEtfComponentID) : null,
        effectiveFrom: formData.effectiveFrom || new Date().toISOString().split("T")[0],
        effectiveTo: formData.effectiveTo ? formData.effectiveTo : null,
        action: editingSetting ? "U" : "I",
      };

      const res = await fetch(`${baseUrl}/api/PayrollSettings`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json().catch(() => ({}));

      if (res.ok) {
        toast.success(
          editingSetting
            ? `Draft configuration '${payload.settingCode}' updated successfully.`
            : `Draft configuration '${payload.settingCode}' created. Status: Inactive Draft.`
        );
        setShowAddEditModal(false);
        await handleRefresh();
      } else {
        toast.error(data.message || `Failed to save payroll settings (HTTP ${res.status}).`);
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "An error occurred while saving draft settings."));
    } finally {
      setActionInProgress(false);
    }
  };

  // 3. Action: Save and Activate (Validates fully, saves, and confirms activation)
  const handleSaveAndActivate = async () => {
    const isValid = runFieldValidation();
    if (!isValid) {
      setFormValidationNotice({
        type: "error",
        message: "Cannot activate configuration. Please correct the blocking issues shown below.",
        blockers: formEvaluation.blockers,
      });
      toast.error("Cannot activate: Resolve all validation blockers before activating.");
      return;
    }

    setActionInProgress(true);

    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        settingID: editingSetting ? editingSetting.settingID : null,
        settingCode: formData.settingCode.trim().toUpperCase(),
        settingName: formData.settingName.trim(),
        description: formData.description.trim() || null,
        standardDailyHours: Number(formData.standardDailyHours),
        overtimeCalculationPolicy: formData.overtimeCalculationPolicy,
        overtimeMultiplier:
          formData.overtimeCalculationPolicy === "NONE" ? 1.0 : Number(formData.overtimeMultiplier),
        overtimeSalaryComponentID:
          formData.overtimeCalculationPolicy === "NONE"
            ? null
            : formData.overtimeSalaryComponentID
            ? Number(formData.overtimeSalaryComponentID)
            : null,
        holidayOvertimeMultiplier: Number(formData.holidayOvertimeMultiplier || 2.0),
        restDayOvertimeMultiplier: Number(formData.restDayOvertimeMultiplier || 1.5),
        overtimeMinimumMinutes: Number(formData.overtimeMinimumMinutes || 0),
        overtimeRoundingMethod: formData.overtimeRoundingMethod || "NONE",
        overtimeRoundingIntervalMinutes: Number(formData.overtimeRoundingIntervalMinutes || 1),
        unpaidLeaveCalculationPolicy: formData.unpaidLeaveCalculationPolicy,
        unpaidLeaveSalaryComponentID:
          formData.unpaidLeaveCalculationPolicy === "NONE"
            ? null
            : formData.unpaidLeaveSalaryComponentID
            ? Number(formData.unpaidLeaveSalaryComponentID)
            : null,
        missingAttendancePolicy: formData.missingAttendancePolicy,
        requireApprovedAttendance: formData.requireApprovedAttendance,
        requireApprovedOvertime: formData.requireApprovedOvertime,
        currencyRoundingScale: Number(formData.currencyRoundingScale || 2),
        currencyRoundingMethod: formData.currencyRoundingMethod || "AWAY_FROM_ZERO",
        enableEpfEtf: Boolean(formData.enableEpfEtf),
        employeeEpfRate: Number(formData.employeeEpfRate ?? 8),
        employerEpfRate: Number(formData.employerEpfRate ?? 12),
        employerEtfRate: Number(formData.employerEtfRate ?? 3),
        employeeEpfComponentID: formData.employeeEpfComponentID ? Number(formData.employeeEpfComponentID) : null,
        employerEpfComponentID: formData.employerEpfComponentID ? Number(formData.employerEpfComponentID) : null,
        employerEtfComponentID: formData.employerEtfComponentID ? Number(formData.employerEtfComponentID) : null,
        effectiveFrom: formData.effectiveFrom,
        effectiveTo: formData.effectiveTo ? formData.effectiveTo : null,
        action: editingSetting ? "U" : "I",
      };

      // Step A: Save setting
      const res = await fetch(`${baseUrl}/api/PayrollSettings`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json().catch(() => ({}));

      if (!res.ok) {
        toast.error(data.message || `Failed to save configuration (HTTP ${res.status}).`);
        setActionInProgress(false);
        return;
      }

      const savedItem = data.data as PayrollSettingsListItem;
      const targetSettingId = savedItem?.settingID || editingSetting?.settingID;

      if (!targetSettingId) {
        toast.error("Could not determine saved configuration ID for activation.");
        setActionInProgress(false);
        return;
      }

      // Step B: Atomically activate setting
      const activateRes = await fetch(`${baseUrl}/api/PayrollSettings/status`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          settingID: targetSettingId,
          isActive: true,
          allowDeactivationWithoutReplacement: false,
        }),
      });

      const activateData = await activateRes.json().catch(() => ({}));

      if (activateRes.ok) {
        toast.success(
          `Configuration '${payload.settingCode}' is now the active organizational calculation policy! All prior settings were atomically superseded.`
        );
        setShowAddEditModal(false);
        await handleRefresh();
      } else {
        toast.error(activateData.message || `Failed to activate configuration (HTTP ${activateRes.status}).`);
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "An error occurred during save and activation."));
    } finally {
      setActionInProgress(false);
    }
  };

  // 4. Action: Activate from List Table via Confirm Dialog
  const handleActivate = async () => {
    if (!settingToActivate) return;

    setActionInProgress(true);

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/PayrollSettings/status`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          settingID: settingToActivate.settingID,
          isActive: true,
          allowDeactivationWithoutReplacement: false,
        }),
      });

      const data = await res.json().catch(() => ({}));

      if (res.ok) {
        toast.success(
          `Configuration '${settingToActivate.settingCode}' is now the active calculation policy. All prior settings were atomically deactivated.`
        );
        setShowActivateModal(false);
        setSettingToActivate(null);
        await handleRefresh();
      } else {
        toast.error(data.message || `Failed to activate configuration (HTTP ${res.status}).`);
      }
    } catch (err) {
      toast.error(normalizeApiError(err, "An error occurred while activating configuration."));
    } finally {
      setActionInProgress(false);
    }
  };

  // -------------------------------------------------------------------------
  // DataTable Columns Definition
  // -------------------------------------------------------------------------

  const columns: ColumnDef<PayrollSettingsListItem>[] = useMemo(
    () => [
      {
        key: "code",
        header: "Configuration Policy",
        className: "py-2 px-3.5 align-middle min-w-[180px]",
        headerClassName: "px-3.5 py-2.5",
        render: (item) => (
          <div className="min-w-0">
            <div className="font-mono text-xs font-bold text-slate-900 truncate">
              {item.settingCode}
            </div>
            <div className="text-xs text-slate-600 font-normal truncate max-w-[220px] mt-0.5" title={item.settingName}>
              {item.settingName}
            </div>
          </div>
        ),
      },
      {
        key: "effectivePeriod",
        header: "Effective Period",
        className: "py-2 px-3.5 align-middle whitespace-nowrap",
        headerClassName: "px-3.5 py-2.5",
        render: (item) => (
          <div className="inline-flex items-center gap-1.5 text-xs text-slate-700 tabular-nums whitespace-nowrap">
            <Calendar className="w-3.5 h-3.5 text-slate-400 shrink-0" aria-hidden="true" />
            <span>{formatDate(item.effectiveFrom)}</span>
            <ArrowRight className="w-3 h-3 text-slate-400 shrink-0" aria-hidden="true" />
            <span>{item.effectiveTo ? formatDate(item.effectiveTo) : "Continuous"}</span>
          </div>
        ),
      },
      {
        key: "standardHours",
        header: "Daily Hours",
        className: "py-2 px-3 align-middle whitespace-nowrap",
        headerClassName: "px-3 py-2.5",
        render: (item) => (
          <span className="text-xs font-semibold text-slate-900 tabular-nums whitespace-nowrap">
            {formatHours(item.standardDailyHours, "long")}/day
          </span>
        ),
      },
      {
        key: "overtimePolicy",
        header: "Overtime",
        className: "py-2 px-3 align-middle min-w-[150px]",
        headerClassName: "px-3 py-2.5",
        render: (item) => (
          <div title={item.overtimeCalculationPolicy}>
            <span className="font-medium text-slate-800 block text-xs leading-snug">
              {getOvertimePolicyLabel(item.overtimeCalculationPolicy)}
            </span>
            {item.overtimeCalculationPolicy !== "NONE" && (
              <div className="text-[11px] text-slate-500 flex items-center gap-1.5 mt-0.5 flex-wrap">
                <span className="font-semibold text-blue-700 tabular-nums">{formatMultiplier(item.overtimeMultiplier)}</span>
                {item.overtimeComponentCode && (
                  <span className="bg-slate-100 px-1.5 py-0.5 rounded text-slate-700 font-mono text-[10px]">
                    {item.overtimeComponentCode}
                  </span>
                )}
              </div>
            )}
          </div>
        ),
      },
      {
        key: "unpaidLeavePolicy",
        header: "Unpaid Leave",
        className: "py-2 px-3 align-middle min-w-[140px]",
        headerClassName: "px-3 py-2.5",
        render: (item) => (
          <div title={item.unpaidLeaveCalculationPolicy}>
            <span className="font-medium text-slate-800 block text-xs leading-snug">
              {getUnpaidLeavePolicyLabel(item.unpaidLeaveCalculationPolicy)}
            </span>
            {item.unpaidLeaveCalculationPolicy !== "NONE" && item.unpaidLeaveComponentCode && (
              <span className="bg-slate-100 px-1.5 py-0.5 rounded text-slate-700 font-mono inline-block mt-0.5 text-[10px]">
                {item.unpaidLeaveComponentCode}
              </span>
            )}
          </div>
        ),
      },
      {
        key: "missingAttendance",
        header: "Attendance Rule",
        className: "py-2 px-3 align-middle min-w-[145px]",
        headerClassName: "px-3 py-2.5",
        render: (item) => (
          <div title={item.missingAttendancePolicy}>
            <span className="inline-block px-2 py-0.5 bg-slate-100 text-slate-800 rounded text-[11px] font-medium leading-snug">
              {getMissingAttendancePolicyLabel(item.missingAttendancePolicy)}
            </span>
            <span className="block text-[10px] text-slate-500 mt-0.5">
              Finalized Att: {item.requireApprovedAttendance ? "Required" : "Optional"}
            </span>
          </div>
        ),
      },
      {
        key: "status",
        header: "Status",
        className: "py-2 px-3 align-middle whitespace-nowrap",
        headerClassName: "px-3 py-2.5",
        render: (item) => {
          const evalRes = evaluateSetting(item);
          return (
            <div title={!item.isActive && !evalRes.isValid ? evalRes.blockers.join("\n") : undefined}>
              <StatusBadge
                status={item.isActive ? "active" : evalRes.isValid ? "info" : "warning"}
                label={
                  item.isActive
                    ? "Active"
                    : evalRes.isValid
                    ? "Valid Draft"
                    : `Incomplete (${evalRes.blockers.length})`
                }
              />
            </div>
          );
        },
      },
      {
        key: "actions",
        header: "Actions",
        align: "right",
        className: "py-2 px-3.5 align-middle whitespace-nowrap",
        headerClassName: "px-3.5 py-2.5 text-right",
        render: (item) => {
          const evalRes = evaluateSetting(item);
          return (
            <div className="inline-flex items-center justify-end gap-1.5 whitespace-nowrap">
              <button
                type="button"
                onClick={() => openDetailsModal(item)}
                className="p-1.5 text-slate-500 hover:text-slate-900 hover:bg-slate-100 rounded-md transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
                title="View Full Rules & Diagnostics"
                aria-label={`View details for ${item.settingCode}`}
              >
                <Eye className="w-4 h-4" />
              </button>
              <button
                type="button"
                onClick={() => openEditModal(item)}
                className="p-1.5 text-blue-600 hover:text-blue-800 hover:bg-blue-50 rounded-md transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
                title="Edit Configuration"
                aria-label={`Edit ${item.settingCode}`}
              >
                <Edit2 className="w-4 h-4" />
              </button>
              {item.isActive ? (
                <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded text-[11px] font-semibold bg-emerald-50 text-emerald-700 border border-emerald-200">
                  <Check className="w-3 h-3 text-emerald-600 shrink-0" aria-hidden="true" />
                  Active
                </span>
              ) : (
                <button
                  type="button"
                  onClick={() => openActivateModal(item)}
                  disabled={!evalRes.isValid}
                  className={cn(
                    "inline-flex items-center gap-1 px-2.5 py-1 rounded text-xs font-semibold transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500",
                    evalRes.isValid
                      ? "bg-emerald-600 text-white hover:bg-emerald-500 shadow-2xs"
                      : "bg-slate-100 text-slate-400 cursor-not-allowed"
                  )}
                  title={
                    evalRes.isValid
                      ? "Activate this policy (atomically deactivates current active policy)"
                      : `Cannot activate: ${evalRes.blockers.join(" • ")}`
                  }
                  aria-label={`Activate ${item.settingCode}`}
                >
                  <Power className="w-3.5 h-3.5 shrink-0" aria-hidden="true" />
                  <span>Activate</span>
                </button>
              )}
            </div>
          );
        },
      },
    ],
    [evaluateSetting, openActivateModal, openDetailsModal, openEditModal]
  );

  return (
    <AuthGuardAccess requiredPermission={ACCESS_ID.PAYROLL_SETTINGS}>
      <PageShell>
        <DarkPageHeader
          icon={<Sliders className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["Payroll", "Payroll Settings"]}
          pageTitle="Payroll Settings"
          description="Configure working hours, overtime rules, leave deductions, and attendance policies."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <PrimaryButton onClick={openAddModal}>
              <Plus className="w-3.5 h-3.5" />
              New Configuration
            </PrimaryButton>
          }
        />

        {/* Readiness Diagnostic */}
        {readiness && (
          <AppCard
            className={cn(
              "transition-all",
              readiness.isReady
                ? "bg-emerald-50/50 border-emerald-200"
                : "bg-amber-50/70 border-amber-300"
            )}
          >
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
              <div className="flex items-start gap-3">
                <div
                  className={cn(
                    "p-2 rounded-lg shrink-0 mt-0.5",
                    readiness.isReady
                      ? "bg-emerald-100 text-emerald-700"
                      : "bg-amber-100 text-amber-700"
                  )}
                >
                  {readiness.isReady ? (
                    <CheckCircle2 className="w-4 h-4" />
                  ) : (
                    <AlertTriangle className="w-4 h-4" />
                  )}
                </div>
                <div>
                  <div className="flex items-center gap-2 flex-wrap">
                    <h3 className="text-sm font-bold text-slate-900">
                      {readiness.isReady
                        ? "Payroll Calculation Ready"
                        : "Active Configuration Required"}
                    </h3>
                    <StatusBadge
                      status={readiness.isReady ? "active" : "warning"}
                      label={readiness.isReady ? "Ready" : "Action Needed"}
                    />
                  </div>
                  <p className="text-xs text-slate-600 mt-1 max-w-2xl leading-relaxed">
                    {readiness.isReady ? (
                      <>
                        Active policy:{" "}
                        <strong className="text-slate-900">{readiness.activeSettingName}</strong>{" "}
                        (Effective {formatDate(readiness.activeEffectiveFrom)} to{" "}
                        {formatDate(readiness.activeEffectiveTo)}).
                      </>
                    ) : (
                      <>
                        No active payroll settings policy is selected. Activate a valid configuration below to enable{" "}
                        <Link href="/main/payroll/process" className="text-amber-900 underline font-semibold">
                          Calculate Payroll
                        </Link>
                        .
                      </>
                    )}
                  </p>
                </div>
              </div>

              {!readiness.isReady ? (
                <div className="flex items-center gap-2 self-start sm:self-center shrink-0">
                  {validDrafts.length > 0 ? (
                    <PrimaryButton
                      onClick={() => openActivateModal(validDrafts[0])}
                      className="bg-emerald-600 hover:bg-emerald-700 text-white"
                    >
                      <Power className="w-3.5 h-3.5" />
                      Activate {validDrafts[0].settingName}
                    </PrimaryButton>
                  ) : (
                    <PrimaryButton
                      onClick={openAddModal}
                      className="bg-amber-600 hover:bg-amber-700 text-white"
                    >
                      <Plus className="w-3.5 h-3.5" />
                      Create & Activate Policy
                    </PrimaryButton>
                  )}
                </div>
              ) : (
                <Link
                  href="/main/payroll/process"
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-white hover:bg-emerald-50 text-emerald-800 border border-emerald-200 text-xs font-semibold rounded-lg transition-colors shrink-0"
                >
                  <span>Go to Calculate Payroll</span>
                  <ArrowRight className="w-3.5 h-3.5" />
                </Link>
              )}
            </div>

            {readiness.issues && readiness.issues.length > 0 && (
              <div className="mt-3 pt-3 border-t border-amber-200/80 space-y-2">
                <p className="text-[11px] font-semibold uppercase tracking-wider text-amber-900">
                  Items Blocking Calculation
                </p>
                <div className="grid grid-cols-1 md:grid-cols-2 gap-2 text-xs">
                  {readiness.issues.map((issue, idx) => {
                    const guide = getPayrollIssueGuidance(issue.code, issue.message);
                    return (
                      <div
                        key={`readiness-issue-${issue.code}-${idx}`}
                        className="flex items-start gap-2 p-2 bg-white/90 rounded-lg border border-amber-200 text-slate-800"
                      >
                        <StatusBadge
                          status={issue.severity === "ERROR" ? "error" : "warning"}
                          label={issue.severity === "ERROR" ? "Blocker" : "Warning"}
                        />
                        <div className="min-w-0">
                          <span className="font-semibold text-slate-900 block truncate">{guide.title}</span>
                          <span className="text-xs text-slate-600 leading-snug">{guide.description}</span>
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>
            )}
          </AppCard>
        )}

        {/* ----------------------------------------------------------------- */}
        {/* Active Policy Quick Parameters Card                               */}
        {/* ----------------------------------------------------------------- */}
        {activeSetting && (
          <AppCard
            title={
              <div className="flex items-center gap-2">
                <Activity className="w-4 h-4 text-blue-600" />
                <span className="text-xs font-bold uppercase tracking-wider text-slate-700">
                  Active Policy Parameters
                </span>
                <span className="px-2 py-0.5 bg-blue-50 text-blue-700 border border-blue-200 text-xs font-semibold rounded-full font-mono">
                  {activeSetting.settingCode}
                </span>
              </div>
            }
            actions={
              <div className="flex items-center gap-3">
                <button
                  type="button"
                  onClick={() => openDetailsModal(activeSetting)}
                  className="text-xs font-medium text-slate-600 hover:text-slate-900 inline-flex items-center gap-1 hover:underline"
                >
                  <Eye className="w-3.5 h-3.5" />
                  <span>Inspect Rules</span>
                </button>
                <button
                  type="button"
                  onClick={() => openEditModal(activeSetting)}
                  className="text-xs font-medium text-blue-600 hover:text-blue-800 inline-flex items-center gap-1 hover:underline"
                >
                  <Edit2 className="w-3.5 h-3.5" />
                  <span>Edit Policy</span>
                </button>
              </div>
            }
          >
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
              {/* Tile 1: Daily Working Hours */}
              <div className="p-3.5 bg-slate-50 border border-slate-100 rounded-lg">
                <span className="text-[10px] font-semibold text-slate-500 uppercase tracking-wider block">
                  Standard Daily Hours
                </span>
                <div className="flex items-baseline gap-1 mt-1">
                  <span className="text-xl font-bold text-slate-900">
                    {formatHours(activeSetting.standardDailyHours, "long")}
                  </span>
                  <span className="text-xs text-slate-500">/day</span>
                </div>
                <span className="text-xs text-slate-400 mt-1 block">
                  Baseline for scheduled hours & hourly rates
                </span>
              </div>

              {/* Tile 2: Overtime Policy */}
              <div className="p-3.5 bg-slate-50 border border-slate-100 rounded-lg">
                <span className="text-[10px] font-semibold text-slate-500 uppercase tracking-wider block">
                  Overtime Calculation
                </span>
                <div className="mt-1">
                  <span className="text-xs font-bold text-slate-900 block truncate">
                    {getOvertimePolicyLabel(activeSetting.overtimeCalculationPolicy)}
                  </span>
                  <div className="flex items-center gap-1.5 mt-1">
                    <span className="text-xs font-semibold text-blue-700">
                      Multiplier: {formatMultiplier(activeSetting.overtimeMultiplier)}
                    </span>
                    {activeSetting.overtimeComponentName && (
                      <span className="text-[11px] text-emerald-700 font-medium truncate max-w-[140px]">
                        ({activeSetting.overtimeComponentName})
                      </span>
                    )}
                  </div>
                </div>
                <span className="text-xs text-slate-400 mt-1 block">
                  Finalized Attendance for OT: {activeSetting.requireApprovedOvertime ? "Required" : "Optional"}
                </span>
              </div>

              {/* Tile 3: Unpaid Leave Policy */}
              <div className="p-3.5 bg-slate-50 border border-slate-100 rounded-lg">
                <span className="text-[10px] font-semibold text-slate-500 uppercase tracking-wider block">
                  Unpaid Leave Deduction
                </span>
                <div className="mt-1">
                  <span className="text-xs font-bold text-slate-900 block truncate">
                    {getUnpaidLeavePolicyLabel(activeSetting.unpaidLeaveCalculationPolicy)}
                  </span>
                  {activeSetting.unpaidLeaveComponentName && (
                    <span className="text-[11px] text-rose-700 font-medium inline-block mt-1 truncate max-w-[160px]">
                      {activeSetting.unpaidLeaveComponentName}
                    </span>
                  )}
                </div>
                <span className="text-xs text-slate-400 mt-1 block">
                  Daily deduction formula
                </span>
              </div>

              {/* Tile 4: Attendance & Approval Requirements */}
              <div className="p-3.5 bg-slate-50 border border-slate-100 rounded-lg">
                <span className="text-[10px] font-semibold text-slate-500 uppercase tracking-wider block">
                  Missing Attendance
                </span>
                <div className="mt-1">
                  <span className="text-xs font-bold text-slate-900 block truncate">
                    {getMissingAttendancePolicyLabel(activeSetting.missingAttendancePolicy)}
                  </span>
                  <div className="flex items-center gap-1 mt-1 text-xs text-slate-600">
                    <span>Approved Attendance:</span>
                    <span className="font-semibold text-slate-900">
                      {activeSetting.requireApprovedAttendance ? "Required" : "Optional"}
                    </span>
                  </div>
                </div>
                <span className="text-xs text-slate-400 mt-1 block">
                  Effective: {formatDate(activeSetting.effectiveFrom)}
                </span>
              </div>
            </div>
          </AppCard>
        )}

        {/* ----------------------------------------------------------------- */}
        {/* Configuration List & Filters                                      */}
        {/* ----------------------------------------------------------------- */}
        <AppCard>
          <div className="flex flex-col sm:flex-row items-center justify-between gap-3 pb-4 border-b border-slate-100">
            <div className="flex items-center gap-3 w-full sm:w-auto">
              <div className="relative w-full sm:w-64">
                <Search className="w-4 h-4 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
                <input
                  type="text"
                  placeholder="Search code or policy name..."
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                  className="w-full pl-9 pr-3 py-1.5 bg-white border border-slate-300 rounded-lg text-xs placeholder-slate-400 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-600 transition-all"
                />
              </div>

              {/* Status Filter Pills */}
              <div className="flex items-center bg-slate-100 p-0.5 rounded-lg text-xs shrink-0">
                {(["ALL", "ACTIVE", "VALID", "DRAFT"] as const).map((st) => (
                  <button
                    key={`filter-status-${st}`}
                    type="button"
                    onClick={() => setStatusFilter(st)}
                    className={cn(
                      "px-3 py-1 rounded-md font-medium transition-all",
                      statusFilter === st
                        ? "bg-white text-slate-900 shadow-2xs font-semibold"
                        : "text-slate-600 hover:text-slate-900"
                    )}
                  >
                    {st === "ALL"
                      ? "All"
                      : st === "ACTIVE"
                      ? "Active"
                      : st === "VALID"
                      ? "Valid Drafts"
                      : "Incomplete"}
                  </button>
                ))}
              </div>
            </div>

            <div className="text-xs text-slate-500 shrink-0">
              Showing <span className="font-semibold text-slate-900">{filteredSettings.length}</span> of{" "}
              <span className="font-semibold text-slate-900">{settings.length}</span> configuration(s)
            </div>
          </div>

          <div className="pt-2">
            <DataTable<PayrollSettingsListItem>
              data={filteredSettings}
              columns={columns}
              rowKey={(item, idx) => (item.settingID != null ? `setting-${item.settingID}` : `setting-idx-${idx}`)}
              isLoading={loading}
              className="min-w-[960px]"
              emptyTitle="No Payroll Settings Found"
              emptyDescription="Create a new configuration to establish corporate calculation parameters."
            />
          </div>
        </AppCard>

        {/* ----------------------------------------------------------------- */}
        {/* Modal: New / Edit Configuration Form with 5 Clear Sections         */}
        {/* ----------------------------------------------------------------- */}
        <FormDialog
          open={showAddEditModal}
          onOpenChange={setShowAddEditModal}
          title={
            editingSetting
              ? `Edit Payroll Configuration: ${editingSetting.settingCode}`
              : "New Payroll Settings Configuration"
          }
          description="Establish organizational calculation parameters, overtime & unpaid leave policies, and attendance reconciliation rules."
          maxWidth="max-w-4xl"
          footer={
            <div className="w-full flex flex-col sm:flex-row sm:items-center justify-between gap-2.5">
              {/* Status and Diagnostics summary */}
              <div className="flex flex-wrap items-center gap-2">
                <StatusBadge
                  status={formEvaluation.isValid ? "info" : "warning"}
                  label={formEvaluation.isValid ? "Ready to Activate" : `${formEvaluation.blockers.length} Blocker(s)`}
                />
                <button
                  type="button"
                  onClick={() => setActiveFormSection("checklist")}
                  className="text-xs text-blue-600 hover:text-blue-800 hover:underline flex items-center gap-1 font-medium"
                >
                  <ShieldCheck className="w-3.5 h-3.5" />
                  <span>Validation Checklist</span>
                </button>
              </div>

              {/* Distinct Actions: Cancel, Validate, Save Draft, Activate Policy */}
              <div className="flex flex-wrap items-center justify-end gap-2">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setShowAddEditModal(false)}
                  disabled={actionInProgress}
                >
                  Cancel
                </Button>
                <Button
                  type="button"
                  variant="secondary"
                  size="sm"
                  onClick={handleValidateForm}
                  disabled={actionInProgress}
                  className="text-slate-700 bg-slate-100 hover:bg-slate-200"
                >
                  <CheckCircle2 className="w-3.5 h-3.5 mr-1 text-slate-600" />
                  Validate
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={handleSaveDraft}
                  disabled={actionInProgress}
                  className="border-slate-300 text-slate-800 hover:bg-slate-50"
                >
                  Save Draft
                </Button>
                <Button
                  type="button"
                  size="sm"
                  onClick={handleSaveAndActivate}
                  disabled={actionInProgress || !formEvaluation.isValid}
                  className={cn(
                    "min-w-[120px]",
                    formEvaluation.isValid
                      ? "bg-emerald-600 hover:bg-emerald-700 text-white shadow-2xs"
                      : "bg-slate-200 text-slate-400 cursor-not-allowed"
                  )}
                  title={
                    formEvaluation.isValid
                      ? "Save and immediately activate this policy"
                      : `Cannot activate: ${formEvaluation.blockers.join(" • ")}`
                  }
                >
                  <Power className="w-3.5 h-3.5 mr-1" />
                  Activate Policy
                </Button>
              </div>
            </div>
          }
        >
          <div className="space-y-5">
            {/* Warning if editing active policy */}
            {editingSetting?.isActive && (
              <AppAlert
                variant="warning"
                message="You are modifying the currently ACTIVE organizational policy. Any changes will immediately govern upcoming payroll calculations and period finalizations."
              />
            )}

            {/* Validation Notice Banner */}
            {formValidationNotice && (
              <AppAlert
                variant={formValidationNotice.type}
                message={formValidationNotice.message}
              />
            )}

            {/* Section Navigation Tabs (wraps cleanly on laptop/mobile) */}
            <div className="border-b border-slate-200 pb-2.5">
              <div className="flex flex-wrap items-center gap-1.5 text-xs">
                {[
                  { key: "general", label: "1. General", icon: FileText },
                  { key: "attendance", label: "2. Attendance & Working Days", icon: Clock },
                  { key: "leave", label: "3. Leave & Absence", icon: CalendarX },
                  { key: "overtime", label: "4. Overtime", icon: Zap },
                  { key: "rules", label: "5. Calculation Rules", icon: Sliders },
                  { key: "checklist", label: "Validation Checklist", icon: ShieldCheck },
                ].map((sec) => {
                  const Icon = sec.icon;
                  const isActive = activeFormSection === sec.key;
                  return (
                    <button
                      key={`form-section-${sec.key}`}
                      type="button"
                      onClick={() => setActiveFormSection(sec.key as FormSectionKey)}
                      className={cn(
                        "flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg font-medium whitespace-nowrap transition-all",
                        isActive
                          ? "bg-blue-600 text-white shadow-2xs font-semibold"
                          : "text-slate-600 hover:text-slate-900 hover:bg-slate-100"
                      )}
                    >
                      <Icon className="w-3.5 h-3.5 shrink-0" />
                      <span>{sec.label}</span>
                    </button>
                  );
                })}
              </div>
            </div>

            {/* ------------------------------------------------------------- */}
            {/* SECTION 1: GENERAL                                            */}
            {/* ------------------------------------------------------------- */}
            {activeFormSection === "general" && (
              <div className="space-y-4">
                <div className="flex items-center gap-2 pb-2 border-b border-slate-100">
                  <div className="p-1.5 bg-blue-50 text-blue-600 rounded-lg shrink-0">
                    <FileText className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-800">
                      General Configuration
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Define unique identification codes, policy display names, and policy validity dates.
                    </p>
                  </div>
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <FormField
                    label="Setting Code"
                    required
                    error={formErrors.settingCode}
                    description="Unique uppercase identifier (alphanumeric, dashes, underscores). Example: CORP_STD_POLICY."
                  >
                    <TextInput
                      ref={settingCodeInputRef}
                      placeholder="e.g. CORP_STD_POLICY"
                      value={formData.settingCode}
                      onChange={(e) => {
                        const val = e.target.value.toUpperCase();
                        setFormData((prev) => ({ ...prev, settingCode: val }));
                        if (formErrors.settingCode) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.settingCode;
                            return next;
                          });
                        }
                      }}
                      error={Boolean(formErrors.settingCode)}
                      disabled={Boolean(editingSetting?.isActive)}
                      required
                    />
                  </FormField>

                  <FormField
                    label="Setting Name"
                    required
                    error={formErrors.settingName}
                    description="Descriptive policy title shown in payroll registers, selection lists, and audit reports."
                  >
                    <TextInput
                      ref={settingNameInputRef}
                      placeholder="e.g. Corporate Standard Hardened Payroll Policy"
                      value={formData.settingName}
                      onChange={(e) => {
                        const val = e.target.value;
                        setFormData((prev) => ({ ...prev, settingName: val }));
                        if (formErrors.settingName) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.settingName;
                            return next;
                          });
                        }
                      }}
                      error={Boolean(formErrors.settingName)}
                      required
                    />
                  </FormField>
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <FormField
                    label="Effective From"
                    required
                    error={formErrors.effectiveFrom}
                    description="Start date from which this configuration governs payroll calculation periods."
                  >
                    <DateInput
                      ref={effectiveFromInputRef}
                      value={formData.effectiveFrom}
                      onChange={(e) => {
                        const val = e.target.value;
                        setFormData((prev) => ({ ...prev, effectiveFrom: val }));
                        if (formErrors.effectiveFrom || formErrors.effectiveTo) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.effectiveFrom;
                            if (formData.effectiveTo && new Date(formData.effectiveTo) >= new Date(val)) {
                              delete next.effectiveTo;
                            }
                            return next;
                          });
                        }
                      }}
                      error={Boolean(formErrors.effectiveFrom)}
                      required
                    />
                  </FormField>

                  <FormField
                    label="Effective To (Optional)"
                    error={formErrors.effectiveTo}
                    description={
                      formData.effectiveTo
                        ? "Closing expiration date. Must be on or after Effective From."
                        : "Leave empty for open-ended policies (remains active until superseded)."
                    }
                  >
                    <DateInput
                      ref={effectiveToInputRef}
                      value={formData.effectiveTo}
                      onChange={(e) => {
                        const val = e.target.value;
                        setFormData((prev) => ({ ...prev, effectiveTo: val }));
                        if (formErrors.effectiveTo) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.effectiveTo;
                            return next;
                          });
                        }
                      }}
                      error={Boolean(formErrors.effectiveTo)}
                    />
                  </FormField>
                </div>

                <div className="space-y-1">
                  <FormField
                    label="Description & Business Rationale (Optional)"
                    description="Describe collective bargaining agreements, employment tiers, or operational notes."
                  >
                    <TextArea
                      rows={2}
                      maxLength={500}
                      placeholder="e.g. Standard corporate baseline policy: BLOCK_EMPLOYEE missing attendance, BASIC_HOURLY 1.5x OT..."
                      value={formData.description}
                      onChange={(e) =>
                        setFormData((prev) => ({ ...prev, description: e.target.value }))
                      }
                    />
                  </FormField>
                  <div className="flex justify-end">
                    <span className="text-[10px] text-slate-400">
                      {formData.description.length}/500 characters
                    </span>
                  </div>
                </div>

                <div className="flex justify-end pt-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("attendance")}
                    className="text-xs"
                  >
                    <span>Next: Attendance and Working Days</span>
                    <ArrowRight className="w-3.5 h-3.5 ml-1" />
                  </Button>
                </div>
              </div>
            )}

            {/* ------------------------------------------------------------- */}
            {/* SECTION 2: ATTENDANCE AND WORKING DAYS                        */}
            {/* ------------------------------------------------------------- */}
            {activeFormSection === "attendance" && (
              <div className="space-y-4">
                <div className="flex items-center gap-2 pb-2 border-b border-slate-100">
                  <div className="p-1.5 bg-indigo-50 text-indigo-600 rounded-lg shrink-0">
                    <Clock className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-800">
                      Attendance and Working Days
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Establish baseline daily work duration and specify how unrecorded attendance days are reconciled.
                    </p>
                  </div>
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4 items-start">
                  <FormField
                    label="Standard Daily Hours"
                    required
                    error={formErrors.standardDailyHours}
                    description="Normal paid working hours per day (default 8 hrs). Used for hourly rates."
                  >
                    <NumberInput
                      ref={standardDailyHoursInputRef}
                      step="0.25"
                      min={0.25}
                      max={24.0}
                      value={formData.standardDailyHours}
                      onChange={(e) => {
                        const val = Number(e.target.value);
                        setFormData((prev) => ({ ...prev, standardDailyHours: val }));
                        if (formErrors.standardDailyHours) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.standardDailyHours;
                            return next;
                          });
                        }
                      }}
                      error={Boolean(formErrors.standardDailyHours)}
                      required
                    />
                  </FormField>

                  <FormField
                    label="Missing Attendance Policy"
                    required
                    description="Action taken when an employee has no recorded attendance on a working day."
                  >
                    <SmartSelect
                      options={MISSING_ATTENDANCE_POLICY_OPTIONS}
                      value={formData.missingAttendancePolicy}
                      clearable={false}
                      onValueChange={(v: string | null) =>
                        setFormData((prev) => ({
                          ...prev,
                          missingAttendancePolicy: v || "BLOCK_EMPLOYEE",
                        }))
                      }
                      modal={true}
                    />
                  </FormField>
                </div>

                {/* Require Approved Attendance Checkbox Card */}
                <label
                  className={cn(
                    "flex items-start gap-3 p-3.5 rounded-xl border transition-all cursor-pointer select-none",
                    formData.requireApprovedAttendance
                      ? "bg-emerald-50/40 border-emerald-300 ring-1 ring-emerald-200/50"
                      : "bg-slate-50/50 border-slate-200 hover:bg-slate-50 hover:border-slate-300"
                  )}
                >
                  <input
                    type="checkbox"
                    checked={formData.requireApprovedAttendance}
                    onChange={(e) =>
                      setFormData((prev) => ({
                        ...prev,
                        requireApprovedAttendance: e.target.checked,
                      }))
                    }
                    className="w-4 h-4 mt-0.5 text-blue-600 rounded border-slate-300 focus:ring-blue-500/20"
                  />
                  <div className="space-y-1 min-w-0">
                    <div className="flex items-center gap-2">
                      <span className="text-xs font-semibold text-slate-900">
                        Require Approved Attendance Records
                      </span>
                      <span
                        className={cn(
                          "px-1.5 py-0.5 rounded text-[10px] font-semibold uppercase tracking-wider",
                          formData.requireApprovedAttendance
                            ? "bg-emerald-100 text-emerald-800"
                            : "bg-slate-200 text-slate-600"
                        )}
                      >
                        {formData.requireApprovedAttendance ? "Enforced" : "Optional"}
                      </span>
                    </div>
                    <p className="text-[11px] text-slate-500 leading-snug">
                      When enforced, only finalized and manager-approved attendance records flow into the payroll engine. Unapproved draft logs will not be calculated.
                    </p>
                  </div>
                </label>

                <div className="flex justify-between pt-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("general")}
                    className="text-xs"
                  >
                    Back: General
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("leave")}
                    className="text-xs"
                  >
                    <span>Next: Leave and Absence</span>
                    <ArrowRight className="w-3.5 h-3.5 ml-1" />
                  </Button>
                </div>
              </div>
            )}

            {/* ------------------------------------------------------------- */}
            {/* SECTION 3: LEAVE AND ABSENCE                                  */}
            {/* ------------------------------------------------------------- */}
            {activeFormSection === "leave" && (
              <div className="space-y-4">
                <div className="flex items-center justify-between pb-2 border-b border-slate-100">
                  <div className="flex items-center gap-2">
                    <div className="p-1.5 bg-rose-50 text-rose-600 rounded-lg shrink-0">
                      <CalendarX className="w-4 h-4" />
                    </div>
                    <div>
                      <h3 className="text-xs font-bold uppercase tracking-wider text-slate-800">
                        Leave and Absence Policies
                      </h3>
                      <p className="text-[11px] text-slate-500">
                        Configure absence deduction formula and designated salary component for unpaid leave days.
                      </p>
                    </div>
                  </div>
                  <StatusBadge
                    status={formData.unpaidLeaveCalculationPolicy === "NONE" ? "inactive" : "active"}
                    label={formData.unpaidLeaveCalculationPolicy === "NONE" ? "Deductions Disabled" : "Active Formula"}
                  />
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <FormField
                    label="Unpaid Leave Deduction Formula"
                    required
                    description={
                      formData.unpaidLeaveCalculationPolicy === "NONE"
                        ? "Unpaid absences are recorded for metrics only without reducing basic pay."
                        : formData.unpaidLeaveCalculationPolicy === "BASIC_FIXED_30_DAYS"
                        ? "Enterprise standard: Daily Deduction = (Basic Salary / 30) × Unpaid Days."
                        : formData.unpaidLeaveCalculationPolicy === "BASIC_SCHEDULED_DAYS"
                        ? "Daily Deduction = (Basic Salary / Scheduled Working Days in Period) × Unpaid Days."
                        : "Daily Deduction = (Basic Salary / Total Calendar Days in Month) × Unpaid Days."
                    }
                  >
                    <SmartSelect
                      options={UNPAID_LEAVE_POLICY_OPTIONS}
                      value={formData.unpaidLeaveCalculationPolicy}
                      clearable={false}
                      onValueChange={(v: string | null) => {
                        const val = v || "NONE";
                        setFormData((prev) => ({
                          ...prev,
                          unpaidLeaveCalculationPolicy: val,
                          ...(val === "NONE" ? { unpaidLeaveSalaryComponentID: "" } : {}),
                        }));
                        if (val === "NONE") {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.unpaidLeaveSalaryComponentID;
                            return next;
                          });
                        }
                      }}
                      modal={true}
                    />
                  </FormField>

                  <FormField
                    label="Unpaid Leave Salary Component (DEDUCTION)"
                    required={formData.unpaidLeaveCalculationPolicy !== "NONE"}
                    error={formErrors.unpaidLeaveSalaryComponentID}
                    description={
                      formData.unpaidLeaveCalculationPolicy === "NONE"
                        ? "Disabled when unpaid leave policy is set to NONE."
                        : "Designated active DEDUCTION salary component debited on the payslip."
                    }
                  >
                    <SearchableSelect
                      disabled={formData.unpaidLeaveCalculationPolicy === "NONE"}
                      clearable={false}
                      placeholder={
                        formData.unpaidLeaveCalculationPolicy === "NONE"
                          ? "Unpaid leave disabled — no component required"
                          : "Search and select active DEDUCTION component..."
                      }
                      options={unpaidLeaveComponentOptions}
                      value={
                        formData.unpaidLeaveSalaryComponentID
                          ? String(formData.unpaidLeaveSalaryComponentID)
                          : null
                      }
                      onValueChange={(v: string | null) => {
                        setFormData((prev) => ({
                          ...prev,
                          unpaidLeaveSalaryComponentID: v ? Number(v) : "",
                        }));
                        if (formErrors.unpaidLeaveSalaryComponentID) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.unpaidLeaveSalaryComponentID;
                            return next;
                          });
                        }
                      }}
                      modal={true}
                    />
                  </FormField>
                </div>

                {formData.unpaidLeaveCalculationPolicy === "NONE" && (
                  <div className="flex items-center gap-2 p-3 bg-slate-100 border border-slate-200 rounded-lg text-xs text-slate-600">
                    <Info className="w-4 h-4 text-slate-500 shrink-0" />
                    <span>
                      Unpaid leave deduction is disabled. Unpaid leave records will not reduce base earnings.
                    </span>
                  </div>
                )}

                <div className="flex justify-between pt-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("attendance")}
                    className="text-xs"
                  >
                    Back: Attendance
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("overtime")}
                    className="text-xs"
                  >
                    <span>Next: Overtime</span>
                    <ArrowRight className="w-3.5 h-3.5 ml-1" />
                  </Button>
                </div>
              </div>
            )}

            {/* ------------------------------------------------------------- */}
            {/* SECTION 4: OVERTIME                                           */}
            {/* ------------------------------------------------------------- */}
            {activeFormSection === "overtime" && (
              <div className="space-y-4">
                <div className="flex items-center justify-between pb-2 border-b border-slate-100">
                  <div className="flex items-center gap-2">
                    <div className="p-1.5 bg-amber-50 text-amber-600 rounded-lg shrink-0">
                      <Zap className="w-4 h-4" />
                    </div>
                    <div>
                      <h3 className="text-xs font-bold uppercase tracking-wider text-slate-800">
                        Overtime Calculation Rules
                      </h3>
                      <p className="text-[11px] text-slate-500">
                        Configure hourly rate basis, rate multipliers, minute thresholds, and designated earning component.
                      </p>
                    </div>
                  </div>
                  <StatusBadge
                    status={formData.overtimeCalculationPolicy === "NONE" ? "inactive" : "active"}
                    label={formData.overtimeCalculationPolicy === "NONE" ? "Overtime Disabled" : "Active Policy"}
                  />
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <FormField
                    label="Overtime Calculation Method"
                    required
                    description={
                      formData.overtimeCalculationPolicy === "NONE"
                        ? "Overtime is disabled. Biometric overtime hours will not generate pay."
                        : formData.overtimeCalculationPolicy === "BASIC_HOURLY"
                        ? "(Basic Salary / Scheduled Hours) × Multiplier × Overtime Hours"
                        : "(Gross Salary / Scheduled Hours) × Multiplier × Overtime Hours"
                    }
                  >
                    <SmartSelect
                      options={OVERTIME_POLICY_OPTIONS}
                      value={formData.overtimeCalculationPolicy}
                      clearable={false}
                      onValueChange={(v: string | null) => {
                        const val = v || "NONE";
                        setFormData((prev) => ({
                          ...prev,
                          overtimeCalculationPolicy: val,
                          ...(val === "NONE" ? { overtimeSalaryComponentID: "" } : {}),
                        }));
                        if (val === "NONE") {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.overtimeMultiplier;
                            delete next.overtimeSalaryComponentID;
                            return next;
                          });
                        }
                      }}
                      modal={true}
                    />
                  </FormField>

                  <FormField
                    label="Standard Overtime Multiplier"
                    required={formData.overtimeCalculationPolicy !== "NONE"}
                    error={formErrors.overtimeMultiplier}
                    description="Statutory default: 1.50x (150% of hourly rate). Multiplied against regular overtime hours."
                  >
                    <NumberInput
                      ref={overtimeMultiplierInputRef}
                      step="0.1"
                      min={0.1}
                      max={10.0}
                      disabled={formData.overtimeCalculationPolicy === "NONE"}
                      value={formData.overtimeMultiplier}
                      onChange={(e) => {
                        const val = Number(e.target.value);
                        setFormData((prev) => ({ ...prev, overtimeMultiplier: val }));
                        if (formErrors.overtimeMultiplier) {
                          setFormErrors((prev) => {
                            const next = { ...prev };
                            delete next.overtimeMultiplier;
                            return next;
                          });
                        }
                      }}
                      error={Boolean(formErrors.overtimeMultiplier)}
                      required={formData.overtimeCalculationPolicy !== "NONE"}
                    />
                  </FormField>
                </div>

                <FormField
                  label="Overtime Salary Component (EARNING)"
                  required={formData.overtimeCalculationPolicy !== "NONE"}
                  error={formErrors.overtimeSalaryComponentID}
                  description={
                    formData.overtimeCalculationPolicy === "NONE"
                      ? "Not required when overtime calculation is disabled."
                      : "The active EARNING component credited on payslips and payroll registers."
                  }
                >
                  <SearchableSelect
                    disabled={formData.overtimeCalculationPolicy === "NONE"}
                    clearable={false}
                    placeholder={
                      formData.overtimeCalculationPolicy === "NONE"
                        ? "Overtime disabled — no component required"
                        : "Search and select active EARNING salary component..."
                    }
                    options={overtimeComponentOptions}
                    value={
                      formData.overtimeSalaryComponentID
                        ? String(formData.overtimeSalaryComponentID)
                        : null
                    }
                    onValueChange={(v: string | null) => {
                      setFormData((prev) => ({
                        ...prev,
                        overtimeSalaryComponentID: v ? Number(v) : "",
                      }));
                      if (formErrors.overtimeSalaryComponentID) {
                        setFormErrors((prev) => {
                          const next = { ...prev };
                          delete next.overtimeSalaryComponentID;
                          return next;
                        });
                      }
                    }}
                    modal={true}
                  />
                </FormField>

                {formData.overtimeCalculationPolicy !== "NONE" && (
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4 pt-3 border-t border-slate-100">
                    <FormField
                      label="Holiday Overtime Multiplier"
                      description="Multiplier applied to public holiday overtime hours (statutory standard: 2.00x)."
                    >
                      <NumberInput
                        step="0.1"
                        min={1.0}
                        max={10.0}
                        value={formData.holidayOvertimeMultiplier}
                        onChange={(e) =>
                          setFormData((prev) => ({ ...prev, holidayOvertimeMultiplier: Number(e.target.value) }))
                        }
                      />
                    </FormField>

                    <FormField
                      label="Rest Day / Weekend Overtime Multiplier"
                      description="Multiplier applied to rest day overtime hours (default: 1.50x)."
                    >
                      <NumberInput
                        step="0.1"
                        min={1.0}
                        max={10.0}
                        value={formData.restDayOvertimeMultiplier}
                        onChange={(e) =>
                          setFormData((prev) => ({ ...prev, restDayOvertimeMultiplier: Number(e.target.value) }))
                        }
                      />
                    </FormField>

                    <FormField
                      label="Overtime Rounding Method"
                      description="How fractional minute increments are rounded before computing earnings."
                    >
                      <SmartSelect
                        options={OVERTIME_ROUNDING_OPTIONS}
                        value={formData.overtimeRoundingMethod}
                        clearable={false}
                        onValueChange={(v) =>
                          setFormData((prev) => ({ ...prev, overtimeRoundingMethod: v || "NONE" }))
                        }
                        modal={true}
                      />
                    </FormField>

                    <FormField
                      label="Minimum Daily Overtime Threshold (Minutes)"
                      description="Minimum minutes worked beyond regular hours before overtime pay is triggered (e.g. 15 mins)."
                    >
                      <NumberInput
                        step="1"
                        min={0}
                        max={120}
                        value={formData.overtimeMinimumMinutes}
                        onChange={(e) =>
                          setFormData((prev) => ({ ...prev, overtimeMinimumMinutes: Number(e.target.value) }))
                        }
                      />
                    </FormField>
                  </div>
                )}

                {/* Require Approved Overtime Checkbox Card */}
                <label
                  className={cn(
                    "flex items-start gap-3 p-3.5 rounded-xl border transition-all cursor-pointer select-none",
                    formData.requireApprovedOvertime
                      ? "bg-emerald-50/40 border-emerald-300 ring-1 ring-emerald-200/50"
                      : "bg-slate-50/50 border-slate-200 hover:bg-slate-50 hover:border-slate-300"
                  )}
                >
                  <input
                    type="checkbox"
                    checked={formData.requireApprovedOvertime}
                    onChange={(e) =>
                      setFormData((prev) => ({
                        ...prev,
                        requireApprovedOvertime: e.target.checked,
                      }))
                    }
                    className="w-4 h-4 mt-0.5 text-blue-600 rounded border-slate-300 focus:ring-blue-500/20"
                  />
                  <div className="space-y-1 min-w-0">
                    <div className="flex items-center gap-2">
                      <span className="text-xs font-semibold text-slate-900">
                        Require Finalized Attendance for Overtime
                      </span>
                      <span
                        className={cn(
                          "px-1.5 py-0.5 rounded text-[10px] font-semibold uppercase tracking-wider",
                          formData.requireApprovedOvertime
                            ? "bg-emerald-100 text-emerald-800"
                            : "bg-slate-200 text-slate-600"
                        )}
                      >
                        {formData.requireApprovedOvertime ? "Enforced" : "Optional"}
                      </span>
                    </div>
                    <p className="text-[11px] text-slate-500 leading-snug">
                      When enforced, only overtime on finalized attendance records flows into gross pay. Overtime on unfinalized attendance blocks calculation until attendance is finalized.
                    </p>
                  </div>
                </label>

                <div className="flex justify-between pt-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("leave")}
                    className="text-xs"
                  >
                    Back: Leave
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("rules")}
                    className="text-xs"
                  >
                    <span>Next: Payroll Calculation Rules</span>
                    <ArrowRight className="w-3.5 h-3.5 ml-1" />
                  </Button>
                </div>
              </div>
            )}

            {/* ------------------------------------------------------------- */}
            {/* SECTION 5: PAYROLL CALCULATION RULES                          */}
            {/* ------------------------------------------------------------- */}
            {activeFormSection === "rules" && (
              <div className="space-y-4">
                <div className="flex items-center gap-2 pb-2 border-b border-slate-100">
                  <div className="p-1.5 bg-emerald-50 text-emerald-600 rounded-lg shrink-0">
                    <Sliders className="w-4 h-4" />
                  </div>
                  <div>
                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-800">
                      Payroll Calculation Rules
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Configure monetary rounding scale, rounding methods, and net salary solvency rules.
                    </p>
                  </div>
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <FormField
                    label="Currency Rounding Method"
                    description="Mathematical rounding algorithm applied to monetary sums, deductions, and net salary."
                  >
                    <SmartSelect
                      options={CURRENCY_ROUNDING_OPTIONS}
                      value={formData.currencyRoundingMethod}
                      clearable={false}
                      onValueChange={(v) =>
                        setFormData((prev) => ({ ...prev, currencyRoundingMethod: v || "AWAY_FROM_ZERO" }))
                      }
                      modal={true}
                    />
                  </FormField>

                  <FormField
                    label="Currency Decimal Scale"
                    description="Precision scale for monetary values (statutory standard: 2 decimal places in LKR)."
                  >
                    <NumberInput
                      step="1"
                      min={0}
                      max={4}
                      value={formData.currencyRoundingScale}
                      onChange={(e) =>
                        setFormData((prev) => ({ ...prev, currencyRoundingScale: Number(e.target.value) }))
                      }
                    />
                  </FormField>
                </div>

                {/* Sri Lankan EPF / ETF Statutory Configuration */}
                <div className="p-3.5 bg-blue-50/40 border border-blue-200/80 rounded-xl space-y-3">
                  <div className="flex items-center justify-between gap-2">
                    <div>
                      <h4 className="text-xs font-bold text-slate-900">Sri Lankan EPF &amp; ETF Statutory Rules</h4>
                      <p className="text-[11px] text-slate-500">
                        Employee EPF (8%) is deducted from net pay; Employer EPF (12%) and Employer ETF (3%) are recorded as employer cost only.
                      </p>
                    </div>
                    <label className="flex items-center gap-2 cursor-pointer shrink-0">
                      <input
                        type="checkbox"
                        checked={formData.enableEpfEtf}
                        onChange={(e) => setFormData((prev) => ({ ...prev, enableEpfEtf: e.target.checked }))}
                        className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                      />
                      <span className="text-xs font-semibold text-slate-800">Enable EPF / ETF</span>
                    </label>
                  </div>

                  {formData.enableEpfEtf && (
                    <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
                      <FormField label="Employee EPF Rate (%)" description="Deducted from net pay (standard: 8%).">
                        <NumberInput
                          step="0.01"
                          min={0}
                          max={100}
                          value={formData.employeeEpfRate}
                          onChange={(e) => setFormData((prev) => ({ ...prev, employeeEpfRate: Number(e.target.value) }))}
                        />
                      </FormField>
                      <FormField label="Employer EPF Rate (%)" description="Employer contribution only (standard: 12%).">
                        <NumberInput
                          step="0.01"
                          min={0}
                          max={100}
                          value={formData.employerEpfRate}
                          onChange={(e) => setFormData((prev) => ({ ...prev, employerEpfRate: Number(e.target.value) }))}
                        />
                      </FormField>
                      <FormField label="Employer ETF Rate (%)" description="Employer contribution only (standard: 3%).">
                        <NumberInput
                          step="0.01"
                          min={0}
                          max={100}
                          value={formData.employerEtfRate}
                          onChange={(e) => setFormData((prev) => ({ ...prev, employerEtfRate: Number(e.target.value) }))}
                        />
                      </FormField>
                    </div>
                  )}
                </div>

                {/* Net Salary Protection Callout */}
                <div className="p-3.5 bg-slate-50 border border-slate-200 rounded-xl space-y-1.5">
                  <div className="flex items-center gap-2 text-xs font-semibold text-slate-900">
                    <ShieldCheck className="w-4 h-4 text-blue-600" />
                    <span>Statutory Net Salary Solvency Gate</span>
                  </div>
                  <p className="text-xs text-slate-600 leading-relaxed">
                    The payroll engine strictly prohibits negative net pay. If deductions exceed gross earnings for any employee, calculation pre-flight validation automatically raises error{" "}
                    <code className="px-1 py-0.5 bg-slate-200 text-slate-800 rounded font-mono text-[10px]">
                      NEGATIVE_NET_SALARY
                    </code>
                    , preventing finalization until reconciled.
                  </p>
                </div>

                <div className="flex justify-between pt-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("overtime")}
                    className="text-xs"
                  >
                    Back: Overtime
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("checklist")}
                    className="text-xs"
                  >
                    <span>View Validation Checklist</span>
                    <ArrowRight className="w-3.5 h-3.5 ml-1" />
                  </Button>
                </div>
              </div>
            )}

            {/* ------------------------------------------------------------- */}
            {/* SECTION 6: VALIDATION CHECKLIST & READINESS DIAGNOSTICS       */}
            {/* ------------------------------------------------------------- */}
            {activeFormSection === "checklist" && (
              <div className="space-y-4">
                <div className="flex items-center justify-between pb-2 border-b border-slate-100">
                  <div className="flex items-center gap-2">
                    <div className="p-1.5 bg-blue-50 text-blue-600 rounded-lg shrink-0">
                      <ShieldCheck className="w-4 h-4" />
                    </div>
                    <div>
                      <h3 className="text-xs font-bold uppercase tracking-wider text-slate-800">
                        Pre-Activation Validation Checklist
                      </h3>
                      <p className="text-[11px] text-slate-500">
                        Examine whether all statutory policies and salary component links meet activation requirements.
                      </p>
                    </div>
                  </div>
                  <StatusBadge
                    status={formEvaluation.isValid ? "info" : "warning"}
                    label={formEvaluation.isValid ? "ALL RULES VALID" : `${formEvaluation.blockers.length} BLOCKERS`}
                  />
                </div>

                <div className="space-y-2">
                  {/* Item 1: Setting Code & Name */}
                  <div className="flex items-start gap-2.5 p-3 rounded-lg border bg-white border-slate-200">
                    {formData.settingCode.trim() && formData.settingName.trim() ? (
                      <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0 mt-0.5" />
                    ) : (
                      <AlertCircle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
                    )}
                    <div className="min-w-0">
                      <span className="text-xs font-semibold text-slate-900 block">
                        Configuration Identity
                      </span>
                      <span className="text-[11px] text-slate-500">
                        {formData.settingCode.trim() && formData.settingName.trim()
                          ? `Code: [${formData.settingCode.trim()}] "${formData.settingName.trim()}"`
                          : "Setting Code and Name are required."}
                      </span>
                    </div>
                  </div>

                  {/* Item 2: Standard Daily Hours */}
                  <div className="flex items-start gap-2.5 p-3 rounded-lg border bg-white border-slate-200">
                    {formData.standardDailyHours > 0 && formData.standardDailyHours <= 24 ? (
                      <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0 mt-0.5" />
                    ) : (
                      <AlertCircle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
                    )}
                    <div className="min-w-0">
                      <span className="text-xs font-semibold text-slate-900 block">
                        Standard Daily Hours
                      </span>
                      <span className="text-[11px] text-slate-500">
                        {formData.standardDailyHours > 0 && formData.standardDailyHours <= 24
                          ? `${formatHours(formData.standardDailyHours, "long")} per scheduled working day.`
                          : "Must be between 0.25 and 24.00 hours."}
                      </span>
                    </div>
                  </div>

                  {/* Item 3: Overtime Policy & Component */}
                  <div className="flex items-start gap-2.5 p-3 rounded-lg border bg-white border-slate-200">
                    {formData.overtimeCalculationPolicy === "NONE" ||
                    (formData.overtimeMultiplier > 0 && Boolean(formData.overtimeSalaryComponentID)) ? (
                      <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0 mt-0.5" />
                    ) : (
                      <AlertCircle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
                    )}
                    <div className="min-w-0">
                      <span className="text-xs font-semibold text-slate-900 block">
                        Overtime Calculation Engine
                      </span>
                      <span className="text-[11px] text-slate-500">
                        {formData.overtimeCalculationPolicy === "NONE"
                          ? "Disabled. Overtime minutes will not generate pay."
                          : formData.overtimeMultiplier > 0 && Boolean(formData.overtimeSalaryComponentID)
                          ? `${formData.overtimeCalculationPolicy} formula with ${formatMultiplier(formData.overtimeMultiplier)} multiplier linked to active EARNING component.`
                          : "Requires positive multiplier and designated active EARNING salary component."}
                      </span>
                    </div>
                  </div>

                  {/* Item 4: Unpaid Leave Policy & Component */}
                  <div className="flex items-start gap-2.5 p-3 rounded-lg border bg-white border-slate-200">
                    {formData.unpaidLeaveCalculationPolicy === "NONE" || Boolean(formData.unpaidLeaveSalaryComponentID) ? (
                      <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0 mt-0.5" />
                    ) : (
                      <AlertCircle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
                    )}
                    <div className="min-w-0">
                      <span className="text-xs font-semibold text-slate-900 block">
                        Unpaid Leave Deduction Engine
                      </span>
                      <span className="text-[11px] text-slate-500">
                        {formData.unpaidLeaveCalculationPolicy === "NONE"
                          ? "Disabled. Unpaid absences are informational only."
                          : Boolean(formData.unpaidLeaveSalaryComponentID)
                          ? `${formData.unpaidLeaveCalculationPolicy} formula linked to active DEDUCTION salary component.`
                          : "Requires designated active DEDUCTION salary component."}
                      </span>
                    </div>
                  </div>

                  {/* Item 5: Effective Dates */}
                  <div className="flex items-start gap-2.5 p-3 rounded-lg border bg-white border-slate-200">
                    {formData.effectiveFrom &&
                    (!formData.effectiveTo || new Date(formData.effectiveTo) >= new Date(formData.effectiveFrom)) &&
                    (!formData.effectiveTo || new Date(formData.effectiveTo).getTime() >= new Date().setHours(0, 0, 0, 0)) ? (
                      <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0 mt-0.5" />
                    ) : (
                      <AlertCircle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
                    )}
                    <div className="min-w-0">
                      <span className="text-xs font-semibold text-slate-900 block">
                        Effective Period & Validity Window
                      </span>
                      <span className="text-[11px] text-slate-500">
                        {formData.effectiveFrom
                          ? `Effective from ${formData.effectiveFrom} ${
                              formData.effectiveTo ? `to ${formData.effectiveTo}` : "(continuous / open-ended)"
                            }.`
                          : "Effective From date is required."}
                      </span>
                    </div>
                  </div>
                </div>

                <div className="flex justify-between pt-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setActiveFormSection("rules")}
                    className="text-xs"
                  >
                    Back: Calculation Rules
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    onClick={handleSaveAndActivate}
                    disabled={!formEvaluation.isValid || actionInProgress}
                    className={cn(
                      "text-xs",
                      formEvaluation.isValid
                        ? "bg-emerald-600 hover:bg-emerald-700 text-white"
                        : "bg-slate-200 text-slate-400 cursor-not-allowed"
                    )}
                  >
                    <Power className="w-3.5 h-3.5 mr-1" />
                    Confirm & Activate Policy
                  </Button>
                </div>
              </div>
            )}
          </div>
        </FormDialog>

        {/* ----------------------------------------------------------------- */}
        {/* Modal: Activation Confirmation Dialog                              */}
        {/* ----------------------------------------------------------------- */}
        {settingToActivate && (
          <ConfirmDialog
            open={showActivateModal}
            onOpenChange={setShowActivateModal}
            title="Activate Payroll Configuration"
            message={`Are you sure you want to activate configuration '${settingToActivate.settingCode}' (${settingToActivate.settingName}) as the active organizational policy? All prior active configurations will be atomically deactivated.`}
            confirmLabel="Confirm Activation"
            variant="primary"
            isLoading={actionInProgress}
            onConfirm={handleActivate}
          />
        )}

        {/* ----------------------------------------------------------------- */}
        {/* Modal: View Details Dialog                                         */}
        {/* ----------------------------------------------------------------- */}
        {viewingSetting && (
          <DetailsDialog
            open={showDetailsModal}
            onOpenChange={setShowDetailsModal}
            title={`Configuration Details: ${viewingSetting.settingCode}`}
            description={viewingSetting.settingName}
            maxWidth="max-w-3xl"
          >
            <div className="space-y-4 text-xs text-slate-700">
              {viewingSetting.description && (
                <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg text-xs text-slate-600">
                  <span className="font-semibold text-slate-700 block mb-0.5">Description & Purpose:</span>
                  {viewingSetting.description}
                </div>
              )}

              {/* Status & Identity Summary */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 bg-slate-50 p-4 rounded-xl border border-slate-200">
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Configuration Code</span>
                  <span className="font-mono font-bold text-slate-900 text-sm">
                    {viewingSetting.settingCode}
                  </span>
                </div>
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Engine Status</span>
                  <div className="mt-0.5">
                    <StatusBadge
                      status={viewingSetting.isActive ? "active" : "inactive"}
                      label={viewingSetting.isActive ? "ACTIVE (Governing Policy)" : "INACTIVE DRAFT"}
                    />
                  </div>
                </div>
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Standard Daily Hours</span>
                  <span className="font-semibold text-slate-900 text-xs">
                    {formatHours(viewingSetting.standardDailyHours, "long")}/day
                  </span>
                </div>
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Missing Attendance Handling</span>
                  <span className="font-semibold text-slate-900 text-xs">
                    {viewingSetting.missingAttendancePolicy}
                  </span>
                </div>
              </div>

              {/* Calculation Rules Breakdown */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                {/* Overtime Box */}
                <div className="p-3.5 bg-amber-50/50 border border-amber-200/80 rounded-xl space-y-2">
                  <div className="flex items-center gap-1.5 text-amber-900 font-bold text-xs uppercase tracking-wider">
                    <Zap className="w-3.5 h-3.5 text-amber-600" />
                    <span>Overtime Policy</span>
                  </div>
                  <div>
                    <span className="text-slate-500 text-[10px] block">Method</span>
                    <span className="font-semibold text-slate-900">{viewingSetting.overtimeCalculationPolicy}</span>
                  </div>
                  {viewingSetting.overtimeCalculationPolicy !== "NONE" && (
                    <>
                      <div>
                        <span className="text-slate-500 text-[10px] block">Multiplier</span>
                        <span className="font-semibold text-slate-900">{formatMultiplier(viewingSetting.overtimeMultiplier)}</span>
                      </div>
                      <div>
                        <span className="text-slate-500 text-[10px] block">Salary Component (EARNING)</span>
                        <span className="font-mono text-xs font-semibold text-amber-800">
                          {viewingSetting.overtimeComponentCode || "—"} ({viewingSetting.overtimeComponentName || "Unspecified"})
                        </span>
                      </div>
                    </>
                  )}
                </div>

                {/* Unpaid Leave Box */}
                <div className="p-3.5 bg-rose-50/50 border border-rose-200/80 rounded-xl space-y-2">
                  <div className="flex items-center gap-1.5 text-rose-900 font-bold text-xs uppercase tracking-wider">
                    <CalendarX className="w-3.5 h-3.5 text-rose-600" />
                    <span>Unpaid Leave Policy</span>
                  </div>
                  <div>
                    <span className="text-slate-500 text-[10px] block">Method</span>
                    <span className="font-semibold text-slate-900">{viewingSetting.unpaidLeaveCalculationPolicy}</span>
                  </div>
                  {viewingSetting.unpaidLeaveCalculationPolicy !== "NONE" && (
                    <div>
                      <span className="text-slate-500 text-[10px] block">Salary Component (DEDUCTION)</span>
                      <span className="font-mono text-xs font-semibold text-rose-800">
                        {viewingSetting.unpaidLeaveComponentCode || "—"} ({viewingSetting.unpaidLeaveComponentName || "Unspecified"})
                      </span>
                    </div>
                  )}
                </div>
              </div>

              {/* Governance & Validity */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 bg-slate-50 p-4 rounded-xl border border-slate-200">
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Attendance Requirement</span>
                  <span className="font-semibold text-slate-900 text-xs">
                    {viewingSetting.requireApprovedAttendance ? "Enforce Approved/Finalized Only" : "Draft Records Allowed"}
                  </span>
                </div>
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Overtime Requirement</span>
                  <span className="font-semibold text-slate-900 text-xs">
                    {viewingSetting.requireApprovedOvertime ? "Finalized Attendance Overtime Only" : "Unfinalized Attendance Overtime Allowed"}
                  </span>
                </div>
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Effective From</span>
                  <span className="font-semibold text-slate-900 text-xs">{formatDate(viewingSetting.effectiveFrom)}</span>
                </div>
                <div>
                  <span className="text-slate-400 text-[10px] uppercase font-semibold block">Effective To</span>
                  <span className="font-semibold text-slate-900 text-xs">
                    {viewingSetting.effectiveTo ? formatDate(viewingSetting.effectiveTo) : "Continuous (No expiry)"}
                  </span>
                </div>
              </div>

              {/* Audit Metadata */}
              <div className="bg-slate-50 p-3 rounded-lg border border-slate-200 text-[11px] text-slate-500 space-y-1">
                <div className="flex justify-between">
                  <span>Created:</span>
                  <span className="font-medium text-slate-700">
                    {formatDisplayDateTime(viewingSetting.createdDate)} by {viewingSetting.createdBy || "System"}
                  </span>
                </div>
                {viewingSetting.updatedDate && (
                  <div className="flex justify-between">
                    <span>Last Modified:</span>
                    <span className="font-medium text-slate-700">
                      {formatDisplayDateTime(viewingSetting.updatedDate)} by {viewingSetting.updatedBy || "System"}
                    </span>
                  </div>
                )}
              </div>
            </div>
          </DetailsDialog>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

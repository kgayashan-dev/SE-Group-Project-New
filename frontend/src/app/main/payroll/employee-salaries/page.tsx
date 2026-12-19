"use client";
// Renders the employee salaries page and coordinates its data-loading and user actions.

import { useEffect, useState, useCallback, useRef, useMemo } from "react";
import {
  Wallet,
  Plus,
  History,
  TrendingUp,
  TrendingDown,
  Coins,
  Layers,
  Trash2,
  Edit2,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatPercentage, formatCurrency } from "@/utils/formatters";
import StatusBadge from "@/components/feedback/StatusBadge";
import EmptyState from "@/components/feedback/EmptyState";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import NumberInput from "@/components/forms/NumberInput";
import DateInput from "@/components/forms/DateInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { getStoredUser } from "@/utils/auth";
import { normalizeApiError } from "@/utils/error";
import { formatUserActor } from "@/utils/auth";
import { formatDisplayDate } from "@/utils/datetime";

// Returns the result produced by get auth headers.
function getAuthHeaders(): Record<string, string> {
  const headers: Record<string, string> = {};
  if (typeof window !== "undefined") {
    const user = getStoredUser();
    if (user?.userName) {
      headers["X-User-ID"] = user.userName;
      headers["X-UserName"] = user.userName;
      if (user.roleName) {
        headers["X-User-Role"] = user.roleName;
      }
    }
  }
  return headers;
}

interface SalaryHistoryItem {
  salaryHistoryID?: number;
  SalaryHistoryID?: number;
  basicSalary?: number;
  BasicSalary?: number;
  currencyCode?: string;
  CurrencyCode?: string;
  payFrequency?: string;
  PayFrequency?: string;
  effectiveFrom?: string;
  EffectiveFrom?: string;
  effectiveTo?: string | null;
  EffectiveTo?: string | null;
  revisionReason?: string;
  RevisionReason?: string;
  isCurrent?: boolean;
  IsCurrent?: boolean;
  isActive?: boolean;
  IsActive?: boolean;
  isLockedByFinalizedPayroll?: boolean;
  IsLockedByFinalizedPayroll?: boolean;
  createdDate?: string;
  CreatedDate?: string;
  createdBy?: string;
  CreatedBy?: string;
}

interface SalaryHeader {
  salaryHistoryID: number;
  employeeID: number;
  employeeNumber: string;
  fullName: string;
  email?: string;
  departmentName?: string;
  designationName?: string;
  basicSalary: number;
  currencyCode: string;
  payFrequency: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  revisionReason: string | null;
  isCurrent: boolean;
  isActive: boolean;
  isLockedByFinalizedPayroll: boolean;
}

interface AssignedComponent {
  employeeSalaryComponentID: number;
  salaryHistoryID: number;
  salaryComponentID: number;
  componentCode: string;
  componentName: string;
  componentType: "EARNING" | "DEDUCTION" | "EMPLOYER_CONTRIBUTION" | "INFORMATIONAL";
  defaultCalculationType: string;
  effectiveCalculationType: string;
  defaultPercentageBase: string;
  effectivePercentageBase: string;
  defaultAmount: number;
  defaultPercentage: number;
  overrideAmount: number | null;
  overridePercentage: number | null;
  effectiveAmount: number;
  effectivePercentage: number;
  isTaxable: boolean;
  isPensionable: boolean;
  isRecurring: boolean;
  affectsGrossSalary: boolean;
  affectsNetSalary: boolean;
  calculationOrder: number;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  isActive: boolean;
}

interface CalculationPreview {
  summary: {
    salaryHistoryID: number;
    employeeID: number;
    currencyCode: string;
    payFrequency: string;
    basicSalary: number;
    totalEarnings: number;
    totalGrossEarnings: number;
    totalDeductions: number;
    estimatedNetSalary: number;
    totalEmployerContributions: number;
  };
  items: Array<{
    salaryComponentID: number;
    componentCode: string;
    componentName: string;
    componentType: string;
    calculationType: string;
    percentageBase: string;
    calculationOrder: number;
    configuredValue: number;
    calculatedAmount: number;
    affectsGrossSalary: boolean;
    affectsNetSalary: boolean;
  }>;
}

interface ActiveComponentLookup {
  salaryComponentID: number;
  componentCode: string;
  componentName: string;
  componentType: string;
  calculationType: string;
  defaultAmount: number;
  defaultPercentage: number;
  percentageBase: string;
  affectsGrossSalary: boolean;
  affectsNetSalary: boolean;
  calculationOrder: number;
}

// Renders the employee salary configuration page interface and coordinates its data and user interactions.
export default function EmployeeSalaryConfigurationPage() {
  const [selectedEmployee, setSelectedEmployee] = useState<EmployeeLookupItem | null>(null);
  const [selectedEmployeeId, setSelectedEmployeeId] = useState<number | null>(null);
  const [isRefreshing, setIsRefreshing] = useState<boolean>(false);
  const toast = useAppToast();
  const setMessage = useCallback((msg: { type: "success" | "error"; text: string } | null) => {
    if (msg) {
      if (msg.type === "success") {
        toast.success(msg.text);
      } else {
        toast.error(msg.text);
      }
    }
  }, [toast]);

  // Active configuration data
  const [salaryHeader, setSalaryHeader] = useState<SalaryHeader | null>(null);
  const [assignedComponents, setAssignedComponents] = useState<AssignedComponent[]>([]);
  const [preview, setPreview] = useState<CalculationPreview | null>(null);
  const [loadingConfig, setLoadingConfig] = useState<boolean>(false);

  // Available components for dropdown
  const [availableComponents, setAvailableComponents] = useState<ActiveComponentLookup[]>([]);

  const componentSelectOptions: SearchableSelectOption[] = useMemo(() => {
    return availableComponents.map((c) => ({
      value: String(c.salaryComponentID),
      label: `${c.componentCode} - ${c.componentName}`,
      description: `${c.componentType} · ${c.calculationType}`,
      keywords: [c.componentCode, c.componentName, c.componentType],
    }));
  }, [availableComponents]);

  // Modals
  const [isRevisionModalOpen, setIsRevisionModalOpen] = useState<boolean>(false);
  const [isAssignModalOpen, setIsAssignModalOpen] = useState<boolean>(false);
  const [isHistoryModalOpen, setIsHistoryModalOpen] = useState<boolean>(false);
  const [historyList, setHistoryList] = useState<SalaryHistoryItem[]>([]);

  // Revision Form State
  const [revBasicSalary, setRevBasicSalary] = useState<string>("0.00");
  const [revCurrency, setRevCurrency] = useState<string>("LKR");
  const [revPayFrequency, setRevPayFrequency] = useState<string>("MONTHLY");
  const [revEffectiveFrom, setRevEffectiveFrom] = useState<string>("");
  const [revEffectiveTo, setRevEffectiveTo] = useState<string>("");
  const [revReason, setRevReason] = useState<string>("");
  const [revSubmitting, setRevSubmitting] = useState<boolean>(false);
  const [revError, setRevError] = useState<string | null>(null);

  // Component Assignment Form State
  const [editingAssignmentId, setEditingAssignmentId] = useState<number | null>(null);
  const [selectedComponentId, setSelectedComponentId] = useState<number | null>(null);
  const [assignOverrideAmount, setAssignOverrideAmount] = useState<string>("");
  const [assignOverridePercentage, setAssignOverridePercentage] = useState<string>("");
  const [assignSubmitting, setAssignSubmitting] = useState<boolean>(false);
  const [assignError, setAssignError] = useState<string | null>(null);

  // Fetch available salary components
  useEffect(() => {
    // Loads the data needed for load active components.
    const loadActiveComponents = async () => {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/SalaryComponent/GetActiveSalaryComponentLookup`, {
          credentials: "include",
          headers: getAuthHeaders(),
        });
        if (res.ok) {
          const json = await res.json();
          if (Array.isArray(json.data)) {
            const list: Record<string, unknown>[] = json.data;
            setAvailableComponents(
              list.map((x) => ({
                salaryComponentID: Number(x.salaryComponentID ?? x.SalaryComponentID),
                componentCode: String(x.componentCode ?? x.ComponentCode ?? ""),
                componentName: String(x.componentName ?? x.ComponentName ?? ""),
                componentType: (x.componentType ?? x.ComponentType) as ActiveComponentLookup["componentType"],
                calculationType: (x.calculationType ?? x.CalculationType) as ActiveComponentLookup["calculationType"],
                defaultAmount: Number(x.defaultAmount ?? x.DefaultAmount ?? 0),
                defaultPercentage: Number(x.defaultPercentage ?? x.DefaultPercentage ?? 0),
                percentageBase: String(x.percentageBase ?? x.PercentageBase ?? "NONE"),
                affectsGrossSalary: Boolean(x.affectsGrossSalary ?? x.AffectsGrossSalary),
                affectsNetSalary: Boolean(x.affectsNetSalary ?? x.AffectsNetSalary),
                calculationOrder: Number(x.calculationOrder ?? x.CalculationOrder ?? 1),
              }))
            );
          }
        }
      } catch (err) {
        console.error("Error loading active components lookup:", err);
      }
    };
    loadActiveComponents();
  }, []);

  // Sequence counter to prevent stale asynchronous responses from overwriting newer selections
  const loadConfigSeqRef = useRef<number>(0);

  // Load employee configuration
  const loadEmployeeSalaryConfig = useCallback(async (empId: number) => {
    const currentSeq = ++loadConfigSeqRef.current;
    try {
      setLoadingConfig(true);
      const baseUrl = await getApiBaseUrl();
      const authHeaders = getAuthHeaders();

      // 1. Get current configuration
      const resConfig = await fetch(`${baseUrl}/api/EmployeeSalary/GetEmployeeSalaryConfiguration?employeeId=${empId}`, {
        credentials: "include",
        headers: authHeaders,
      });

      if (!resConfig.ok) {
        const errorJson = await resConfig.json().catch(() => null);
        throw new Error(errorJson?.message || `Failed to load employee salary configuration (${resConfig.status})`);
      }

      const jsonConfig = await resConfig.json();
      if (currentSeq !== loadConfigSeqRef.current) return;

      if (jsonConfig.success && jsonConfig.data) {
        const headerData = jsonConfig.data.header;
        if (headerData) {
          setSalaryHeader({
            salaryHistoryID: headerData.salaryHistoryID ?? headerData.SalaryHistoryID,
            employeeID: headerData.employeeID ?? headerData.EmployeeID,
            employeeNumber: headerData.employeeNumber ?? headerData.EmployeeNumber,
            fullName: headerData.fullName ?? headerData.FullName,
            email: headerData.email ?? headerData.Email,
            departmentName: headerData.departmentName ?? headerData.DepartmentName,
            designationName: headerData.designationName ?? headerData.DesignationName,
            basicSalary: Number(headerData.basicSalary ?? headerData.BasicSalary ?? 0),
            currencyCode: headerData.currencyCode ?? headerData.CurrencyCode ?? "LKR",
            payFrequency: headerData.payFrequency ?? headerData.PayFrequency ?? "MONTHLY",
            effectiveFrom: headerData.effectiveFrom ?? headerData.EffectiveFrom,
            effectiveTo: headerData.effectiveTo ?? headerData.EffectiveTo,
            revisionReason: headerData.revisionReason ?? headerData.RevisionReason,
            isCurrent: Boolean(headerData.isCurrent ?? headerData.IsCurrent),
            isActive: Boolean(headerData.isActive ?? headerData.IsActive),
            isLockedByFinalizedPayroll: Boolean(headerData.isLockedByFinalizedPayroll ?? headerData.IsLockedByFinalizedPayroll),
          });
        } else {
          setSalaryHeader(null);
        }

        const compList: Record<string, unknown>[] = Array.isArray(jsonConfig.data.components) ? jsonConfig.data.components : [];
        setAssignedComponents(
          compList.map((c) => ({
            employeeSalaryComponentID: Number(c.employeeSalaryComponentID ?? c.EmployeeSalaryComponentID),
            salaryHistoryID: Number(c.salaryHistoryID ?? c.SalaryHistoryID),
            salaryComponentID: Number(c.salaryComponentID ?? c.SalaryComponentID),
            componentCode: String(c.componentCode ?? c.ComponentCode ?? ""),
            componentName: String(c.componentName ?? c.ComponentName ?? ""),
            componentType: (c.componentType ?? c.ComponentType) as AssignedComponent["componentType"],
            defaultCalculationType: (c.defaultCalculationType ?? c.DefaultCalculationType) as AssignedComponent["defaultCalculationType"],
            effectiveCalculationType: (c.effectiveCalculationType ?? c.EffectiveCalculationType) as AssignedComponent["effectiveCalculationType"],
            defaultPercentageBase: String(c.defaultPercentageBase ?? c.DefaultPercentageBase ?? "NONE"),
            effectivePercentageBase: String(c.effectivePercentageBase ?? c.EffectivePercentageBase ?? "NONE"),
            defaultAmount: Number(c.defaultAmount ?? c.DefaultAmount ?? 0),
            defaultPercentage: Number(c.defaultPercentage ?? c.DefaultPercentage ?? 0),
            overrideAmount: c.overrideAmount != null ? Number(c.overrideAmount) : null,
            overridePercentage: c.overridePercentage != null ? Number(c.overridePercentage) : null,
            effectiveAmount: Number(c.effectiveAmount ?? c.EffectiveAmount ?? 0),
            effectivePercentage: Number(c.effectivePercentage ?? c.EffectivePercentage ?? 0),
            isTaxable: Boolean(c.isTaxable ?? c.IsTaxable),
            isPensionable: Boolean(c.isPensionable ?? c.IsPensionable),
            isRecurring: Boolean(c.isRecurring ?? c.IsRecurring),
            affectsGrossSalary: Boolean(c.affectsGrossSalary ?? c.AffectsGrossSalary),
            affectsNetSalary: Boolean(c.affectsNetSalary ?? c.AffectsNetSalary),
            calculationOrder: Number(c.calculationOrder ?? c.CalculationOrder ?? 1),
            effectiveFrom: String(c.effectiveFrom ?? c.EffectiveFrom ?? ""),
            effectiveTo: c.effectiveTo ? String(c.effectiveTo) : null,
            isActive: Boolean(c.isActive ?? c.IsActive),
          }))
        );
      }

      // 2. Get Calculation Preview
      const resPreview = await fetch(`${baseUrl}/api/EmployeeSalary/GetEmployeeSalaryPreview?employeeId=${empId}`, {
        credentials: "include",
        headers: authHeaders,
      });

      if (resPreview.ok) {
        const jsonPreview = await resPreview.json();
        if (currentSeq !== loadConfigSeqRef.current) return;

        if (jsonPreview.success && jsonPreview.data) {
          const s = jsonPreview.data.summary;
          const items: Record<string, unknown>[] = Array.isArray(jsonPreview.data.items) ? jsonPreview.data.items : [];
          if (s) {
            setPreview({
              summary: {
                salaryHistoryID: s.salaryHistoryID ?? s.SalaryHistoryID,
                employeeID: s.employeeID ?? s.EmployeeID,
                currencyCode: s.currencyCode ?? s.CurrencyCode ?? "LKR",
                payFrequency: s.payFrequency ?? s.PayFrequency ?? "MONTHLY",
                basicSalary: Number(s.basicSalary ?? s.BasicSalary ?? 0),
                totalEarnings: Number(s.totalEarnings ?? s.TotalEarnings ?? 0),
                totalGrossEarnings: Number(s.totalGrossEarnings ?? s.TotalGrossEarnings ?? 0),
                totalDeductions: Number(s.totalDeductions ?? s.TotalDeductions ?? 0),
                estimatedNetSalary: Number(s.estimatedNetSalary ?? s.EstimatedNetSalary ?? 0),
                totalEmployerContributions: Number(s.totalEmployerContributions ?? s.TotalEmployerContributions ?? 0),
              },
              items: items.map((i) => ({
                salaryComponentID: Number(i.salaryComponentID ?? i.SalaryComponentID),
                componentCode: String(i.componentCode ?? i.ComponentCode ?? ""),
                componentName: String(i.componentName ?? i.ComponentName ?? ""),
                componentType: String(i.componentType ?? i.ComponentType ?? ""),
                calculationType: String(i.calculationType ?? i.CalculationType ?? ""),
                percentageBase: String(i.percentageBase ?? i.PercentageBase ?? "NONE"),
                calculationOrder: Number(i.calculationOrder ?? i.CalculationOrder ?? 1),
                configuredValue: Number(i.configuredValue ?? i.ConfiguredValue ?? 0),
                calculatedAmount: Number(i.calculatedAmount ?? i.CalculatedAmount ?? 0),
                affectsGrossSalary: Boolean(i.affectsGrossSalary ?? i.AffectsGrossSalary),
                affectsNetSalary: Boolean(i.affectsNetSalary ?? i.AffectsNetSalary),
              })),
            });
          }
        }
      }
    } catch (err: unknown) {
      if (currentSeq !== loadConfigSeqRef.current) return;
      setMessage({ type: "error", text: normalizeApiError(err, "Error loading configuration.") });
    } finally {
      if (currentSeq === loadConfigSeqRef.current) {
        setLoadingConfig(false);
      }
    }
  }, []);

  // Handles the select employee workflow.
  const handleSelectEmployee = (emp: EmployeeLookupItem) => {
    // Clear old employee's salary data to prevent stale data display
    setSalaryHeader(null);
    setAssignedComponents([]);
    setPreview(null);
    setHistoryList([]);
    setMessage(null);

    setSelectedEmployee(emp);
    setSelectedEmployeeId(emp.employeeID);
    loadEmployeeSalaryConfig(emp.employeeID);
  };

  // Handles the clear employee workflow.
  const handleClearEmployee = () => {
    loadConfigSeqRef.current++;
    setSelectedEmployee(null);
    setSelectedEmployeeId(null);
    setSalaryHeader(null);
    setAssignedComponents([]);
    setPreview(null);
    setHistoryList([]);
    setMessage(null);
  };

  // Handles the refresh workflow.
  const handleRefresh = () => {
    if (selectedEmployeeId != null) {
      setIsRefreshing(true);
      loadEmployeeSalaryConfig(selectedEmployeeId).finally(() => setIsRefreshing(false));
    }
  };

  // Open Revision Modal
  const handleOpenRevisionModal = () => {
    setRevBasicSalary(salaryHeader?.basicSalary ? salaryHeader.basicSalary.toFixed(2) : "0.00");
    setRevCurrency(salaryHeader?.currencyCode || "LKR");
    setRevPayFrequency(salaryHeader?.payFrequency || "MONTHLY");
    setRevEffectiveFrom(new Date().toISOString().split("T")[0]);
    setRevEffectiveTo("");
    setRevReason("");
    setRevError(null);
    setIsRevisionModalOpen(true);
  };

  // Handles the save revision workflow.
  const handleSaveRevision = async (e: React.FormEvent) => {
    e.preventDefault();
    if (selectedEmployeeId == null) return;

    const bSalary = parseFloat(revBasicSalary);
    if (isNaN(bSalary) || bSalary < 0) {
      setRevError("Basic salary must be greater than or equal to zero.");
      return;
    }

    if (!revEffectiveFrom) {
      setRevError("Effective-from date is required.");
      return;
    }

    try {
      setRevSubmitting(true);
      setRevError(null);
      const baseUrl = await getApiBaseUrl();

      const payload = {
        employeeID: selectedEmployeeId,
        basicSalary: bSalary,
        currencyCode: revCurrency,
        payFrequency: revPayFrequency,
        effectiveFrom: revEffectiveFrom,
        effectiveTo: revEffectiveTo || null,
        revisionReason: revReason.trim() || null,
      };

      const res = await fetch(`${baseUrl}/api/EmployeeSalary/CreateEmployeeSalaryRevision`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok || !json.success) {
        throw new Error(json.message || "Failed to create salary revision.");
      }

      setMessage({
        type: "success",
        text: "New salary revision created successfully. Previous open-ended period safely closed.",
      });
      setIsRevisionModalOpen(false);
      loadEmployeeSalaryConfig(selectedEmployeeId);
    } catch (err: unknown) {
      setRevError(normalizeApiError(err, "Error creating revision."));
    } finally {
      setRevSubmitting(false);
    }
  };

  // Component Assignment Modal Handlers
  const handleOpenAssignModal = useCallback((assignment?: AssignedComponent) => {
    if (assignment) {
      setEditingAssignmentId(assignment.employeeSalaryComponentID);
      setSelectedComponentId(assignment.salaryComponentID);
      setAssignOverrideAmount(assignment.overrideAmount != null ? assignment.overrideAmount.toFixed(2) : "");
      setAssignOverridePercentage(assignment.overridePercentage != null ? assignment.overridePercentage.toFixed(2) : "");
    } else {
      setEditingAssignmentId(null);
      setSelectedComponentId(availableComponents[0]?.salaryComponentID || null);
      setAssignOverrideAmount("");
      setAssignOverridePercentage("");
    }
    setAssignError(null);
    setIsAssignModalOpen(true);
  }, [availableComponents]);

  // Handles the save assignment workflow.
  const handleSaveAssignment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!salaryHeader || !selectedComponentId) return;

    try {
      setAssignSubmitting(true);
      setAssignError(null);
      const baseUrl = await getApiBaseUrl();

      const compMeta = availableComponents.find((c) => c.salaryComponentID === selectedComponentId);
      const isFixed = compMeta?.calculationType === "FIXED";

      const payload = {
        employeeSalaryComponentID: editingAssignmentId,
        salaryHistoryID: salaryHeader.salaryHistoryID,
        salaryComponentID: selectedComponentId,
        overrideAmount: isFixed && assignOverrideAmount !== "" ? parseFloat(assignOverrideAmount) : null,
        overridePercentage: !isFixed && assignOverridePercentage !== "" ? parseFloat(assignOverridePercentage) : null,
        isActive: true,
      };

      const res = await fetch(`${baseUrl}/api/EmployeeSalary/SaveEmployeeSalaryComponentAssignment`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok || !json.success) {
        throw new Error(json.message || "Failed to save component assignment.");
      }

      setMessage({
        type: "success",
        text: `Salary component ${editingAssignmentId ? "updated" : "assigned"} successfully.`,
      });
      setIsAssignModalOpen(false);
      if (selectedEmployeeId != null) loadEmployeeSalaryConfig(selectedEmployeeId);
    } catch (err: unknown) {
      setAssignError(normalizeApiError(err, "Error saving assignment."));
    } finally {
      setAssignSubmitting(false);
    }
  };

  const handleRemoveAssignment = useCallback(async (assignmentId: number) => {
    if (!confirm("Are you sure you want to remove this salary component assignment? It will be deactivated and excluded from current payroll calculations while preserving historical records.")) return;

    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/EmployeeSalary/RemoveEmployeeSalaryComponentAssignment`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        credentials: "include",
        body: JSON.stringify(assignmentId),
      });

      const json = await res.json();
      if (!res.ok || !json.success) {
        throw new Error(json.message || "Failed to remove component assignment.");
      }

      setMessage({ type: "success", text: "Salary component assignment removed successfully." });
      if (selectedEmployeeId != null) loadEmployeeSalaryConfig(selectedEmployeeId);
    } catch (err: unknown) {
      setMessage({ type: "error", text: normalizeApiError(err, "Error removing assignment.") });
    }
  }, [loadEmployeeSalaryConfig, selectedEmployeeId]);

  // Open Revision History Modal
  const handleOpenHistoryModal = async () => {
    if (selectedEmployeeId == null) return;
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/EmployeeSalary/GetEmployeeSalaryHistory?employeeId=${selectedEmployeeId}`, {
        credentials: "include",
        headers: getAuthHeaders(),
      });
      if (res.ok) {
        const json = await res.json();
        setHistoryList(Array.isArray(json.data) ? json.data : []);
        setIsHistoryModalOpen(true);
      }
    } catch (err) {
      console.error("Error loading revision history:", err);
    }
  };

  // Columns for Assigned Components DataTable
  const componentColumns: ColumnDef<AssignedComponent>[] = useMemo(() => [
    {
      key: "component",
      header: "Component",
      render: (comp) => (
        <div>
          <span className="font-bold text-slate-900">{comp.componentCode}</span>
          <p className="text-slate-500 text-xs">{comp.componentName}</p>
        </div>
      ),
    },
    {
      key: "type",
      header: "Type",
      render: (comp) => (
        <StatusBadge
          status={
            comp.componentType === "EARNING"
              ? "active"
              : comp.componentType === "DEDUCTION"
              ? "warning"
              : "info"
          }
          label={(comp.componentType || "").replace(/_/g, " ")}
        />
      ),
    },
    {
      key: "calculationMethod",
      header: "Calculation Method",
      render: (comp) => (
        <div>
          <span className="font-medium text-slate-800 text-xs">{comp.effectiveCalculationType}</span>
          {comp.effectiveCalculationType === "PERCENTAGE" && (
            <p className="text-[11px] text-slate-500">Base: {(comp.effectivePercentageBase || "").replace(/_/g, " ")}</p>
          )}
        </div>
      ),
    },
    {
      key: "assignedValue",
      header: "Assigned / Override",
      render: (comp) => (
        <div>
          {comp.effectiveCalculationType === "PERCENTAGE" ? (
            <div className="flex items-center gap-1.5">
              <span className="font-bold text-blue-700">{formatPercentage(comp.effectivePercentage)}</span>
              {comp.overridePercentage != null && (
                <span className="px-1.5 py-0.5 bg-purple-50 text-purple-700 text-[10px] rounded font-semibold border border-purple-200">
                  Override
                </span>
              )}
            </div>
          ) : (
            <div className="flex items-center gap-1.5">
              <span className="font-bold text-slate-900">{formatCurrency(comp.effectiveAmount, salaryHeader?.currencyCode || "LKR")}</span>
              {comp.overrideAmount != null && (
                <span className="px-1.5 py-0.5 bg-purple-50 text-purple-700 text-[10px] rounded font-semibold border border-purple-200">
                  Override
                </span>
              )}
            </div>
          )}
        </div>
      ),
    },
    {
      key: "calculatedAmount",
      header: "Calculated Amount",
      render: (comp) => {
        const previewItem = preview?.items.find((x) => x.salaryComponentID === comp.salaryComponentID);
        const calcAmt = previewItem ? previewItem.calculatedAmount : comp.effectiveAmount;
        const isEarning = comp.componentType === "EARNING";
        const isDeduction = comp.componentType === "DEDUCTION";
        return (
          <span className={`font-bold ${isEarning ? "text-emerald-700" : isDeduction ? "text-amber-700" : "text-slate-900"}`}>
            {isEarning ? "+" : isDeduction ? "-" : ""}
            {formatCurrency(calcAmt)}
          </span>
        );
      },
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (comp) => {
        if (salaryHeader?.isLockedByFinalizedPayroll) {
          return <span className="text-xs text-slate-400 italic">Locked</span>;
        }
        return (
          <div className="flex items-center justify-end gap-1.5">
            <button
              type="button"
              onClick={() => handleOpenAssignModal(comp)}
              className="p-1 hover:bg-slate-100 text-blue-600 rounded transition-colors"
              title="Edit Override"
            >
              <Edit2 className="w-4 h-4" />
            </button>
            <button
              type="button"
              onClick={() => handleRemoveAssignment(comp.employeeSalaryComponentID)}
              className="p-1 hover:bg-rose-50 text-rose-500 rounded transition-colors"
              title="Remove assignment"
            >
              <Trash2 className="w-4 h-4" />
            </button>
          </div>
        );
      },
    },
  ], [handleOpenAssignModal, handleRemoveAssignment, preview, salaryHeader]);

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.EMPLOYEE_SALARIES}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<Wallet className="w-4 h-4" />}
          breadcrumbs={["Payroll", "Employee Salaries"]}
          pageTitle="Employee Salaries"
          description="Set basic pay, assign allowances and deductions, and preview estimated net salary."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            selectedEmployeeId != null ? (
              <PrimaryButton onClick={handleOpenRevisionModal}>
                <Plus className="w-3.5 h-3.5" />
                New Salary Revision
              </PrimaryButton>
            ) : undefined
          }
        />


        {/* Employee Selection Bar */}
        <AppCard>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex-1 min-w-[280px] max-w-xl">
              <EmployeeLookupField
                label="Selected Employee"
                placeholder="Click Search to find an employee by name, code, department..."
                selectedEmployee={selectedEmployee}
                onSelect={handleSelectEmployee}
                onClear={handleClearEmployee}
                activeOnly={true}
              />
            </div>

            {selectedEmployeeId != null && (
              <div className="flex items-center gap-2 self-end sm:self-center">
                <SecondaryButton onClick={handleOpenHistoryModal}>
                  <History className="w-3.5 h-3.5" />
                  Revision History
                </SecondaryButton>
                <PrimaryButton onClick={handleOpenRevisionModal}>
                  <Plus className="w-3.5 h-3.5" />
                  New Salary Revision
                </PrimaryButton>
              </div>
            )}
          </div>
        </AppCard>

        {selectedEmployeeId == null ? (
          /* Groups related information and controls into a visual section. */
          <AppCard>
            {/* Explains that no matching information is currently available. */}
            <EmptyState
              icon={<Wallet className="w-8 h-8 text-blue-600" />}
              title="No Employee Selected"
              description="Please search and select an active employee using the employee search selector above to view, configure, or revise their base salary and recurring salary components."
            />
          </AppCard>
        ) : loadingConfig ? (
          /* Groups related information and controls into a visual section. */
          <AppCard>
            <div className="py-12 text-center text-slate-400">Loading salary configuration...</div>
          </AppCard>
        ) : !salaryHeader ? (
          /* Groups related information and controls into a visual section. */
          <AppCard>
            {/* Explains that no matching information is currently available. */}
            <EmptyState
              icon={<Coins className="w-8 h-8 text-amber-600" />}
              title="No Active Salary Configured"
              description="This employee does not currently have an active base salary record."
              action={
                <PrimaryButton onClick={handleOpenRevisionModal}>
                  <Plus className="w-3.5 h-3.5" />
                  Configure Initial Salary
                </PrimaryButton>
              }
            />
          </AppCard>
        ) : (
          <div className="space-y-4">
            {/* Employee Summary Card */}
            <AppCard>
              <div className="flex flex-wrap items-center justify-between gap-4">
                <div className="flex items-center gap-3">
                  <div className="w-11 h-11 rounded-full bg-blue-100 text-blue-700 font-bold text-sm flex items-center justify-center">
                    {salaryHeader.fullName.charAt(0)}
                  </div>
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="font-bold text-slate-900 text-sm">{salaryHeader.fullName}</span>
                      <span className="px-2 py-0.5 bg-slate-100 text-slate-700 text-xs font-mono rounded">
                        {salaryHeader.employeeNumber}
                      </span>
                      {salaryHeader.isLockedByFinalizedPayroll && (
                        <StatusBadge
                          status="error"
                          label="Locked (Finalized Payroll)"
                        />
                      )}
                    </div>
                    <p className="text-slate-500 text-xs mt-0.5">
                      {salaryHeader.designationName || "Staff"} • {salaryHeader.departmentName || "General"}
                    </p>
                  </div>
                </div>

                <div className="flex items-center gap-6 text-xs">
                  <div className="text-right">
                    <span className="text-slate-400 block text-[10px] font-semibold uppercase tracking-wider">Base Compensation</span>
                    <span className="font-bold text-slate-900 text-lg">
                      {formatCurrency(salaryHeader.basicSalary, salaryHeader.currencyCode)}
                    </span>
                    <span className="text-slate-500 text-xs block">/{salaryHeader.payFrequency.toLowerCase()}</span>
                  </div>

                  <div className="border-l border-slate-200 pl-6 text-left">
                    <span className="text-slate-400 block text-[10px] font-semibold uppercase tracking-wider">Effective Period</span>
                    <span className="font-medium text-slate-800 text-xs block">
                      {salaryHeader.effectiveFrom ? salaryHeader.effectiveFrom.split("T")[0] : "-"}
                    </span>
                    <span className="text-slate-500 block text-xs">
                      to {salaryHeader.effectiveTo ? salaryHeader.effectiveTo.split("T")[0] : "Present"}
                    </span>
                  </div>
                </div>
              </div>
            </AppCard>

            {/* Financial Calculation Preview Cards */}
            {preview && (
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
                {/* Groups related information and controls into a visual section. */}
                <AppCard>
                  <div className="flex items-center gap-3">
                    <div className="w-10 h-10 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center shrink-0">
                      <Coins className="w-5 h-5" />
                    </div>
                    <div>
                      <p className="text-xs font-semibold text-slate-500">Configured Basic Salary</p>
                      <p className="text-lg font-bold text-slate-900 mt-0.5">
                        {formatCurrency(preview.summary.basicSalary, preview.summary.currencyCode)}
                      </p>
                    </div>
                  </div>
                </AppCard>

                {/* Groups related information and controls into a visual section. */}
                <AppCard>
                  <div className="flex items-center gap-3">
                    <div className="w-10 h-10 rounded-lg bg-emerald-50 text-emerald-600 flex items-center justify-center shrink-0">
                      <TrendingUp className="w-5 h-5" />
                    </div>
                    <div>
                      <p className="text-xs font-semibold text-slate-500">Total Gross Earnings</p>
                      <p className="text-lg font-bold text-emerald-600 mt-0.5">
                        {formatCurrency(preview.summary.totalGrossEarnings, preview.summary.currencyCode)}
                      </p>
                      <span className="text-xs text-slate-400">+{formatCurrency(preview.summary.totalEarnings)} allowances</span>
                    </div>
                  </div>
                </AppCard>

                {/* Groups related information and controls into a visual section. */}
                <AppCard>
                  <div className="flex items-center gap-3">
                    <div className="w-10 h-10 rounded-lg bg-amber-50 text-amber-600 flex items-center justify-center shrink-0">
                      <TrendingDown className="w-5 h-5" />
                    </div>
                    <div>
                      <p className="text-xs font-semibold text-slate-500">Total Deductions</p>
                      <p className="text-lg font-bold text-amber-600 mt-0.5">
                        {formatCurrency(preview.summary.totalDeductions, preview.summary.currencyCode)}
                      </p>
                    </div>
                  </div>
                </AppCard>

                {/* Groups related information and controls into a visual section. */}
                <AppCard>
                  <div className="flex items-center gap-3">
                    <div className="w-10 h-10 rounded-lg bg-purple-50 text-purple-600 flex items-center justify-center shrink-0">
                      <Wallet className="w-5 h-5" />
                    </div>
                    <div>
                      <p className="text-xs font-semibold text-slate-500">Estimated Configured Net</p>
                      <p className="text-lg font-bold text-purple-700 mt-0.5">
                        {formatCurrency(preview.summary.estimatedNetSalary, preview.summary.currencyCode)}
                      </p>
                    </div>
                  </div>
                </AppCard>
              </div>
            )}

            {/* Employer Contributions Note Banner */}
            {preview && preview.summary.totalEmployerContributions > 0 && (
              <AppAlert
                variant="info"
                title="Employer Contributions"
                message={`${formatCurrency(preview.summary.totalEmployerContributions, preview.summary.currencyCode)} (e.g. EPF Employer 12%, ETF 3%). Note: Employer contributions are borne by the company and do not reduce the employee's net salary.`}
              />
            )}

            {/* Assigned Components Table */}
            <AppCard
              title={
                <div className="flex items-center gap-2">
                  <Layers className="w-4 h-4 text-slate-600" />
                  <span>Assigned Salary Components</span>
                  <span className="px-2 py-0.5 bg-slate-200 text-slate-700 text-xs font-semibold rounded-full">
                    {assignedComponents.length}
                  </span>
                </div>
              }
              actions={
                !salaryHeader.isLockedByFinalizedPayroll ? (
                  <PrimaryButton onClick={() => handleOpenAssignModal()}>
                    <Plus className="w-3.5 h-3.5" />
                    Add Component
                  </PrimaryButton>
                ) : undefined
              }
            >
              {/* Displays the current records with the configured columns, loading state, and row actions. */}
              <DataTable<AssignedComponent>
                data={assignedComponents}
                columns={componentColumns}
                rowKey={(comp, idx) => comp.employeeSalaryComponentID != null ? `comp-${comp.employeeSalaryComponentID}` : `comp-idx-${idx}`}
                emptyTitle="No Recurring Components"
                emptyDescription="No recurring components assigned to this salary revision."
              />
            </AppCard>
          </div>
        )}

        {/* New Salary Revision Dialog */}
        <FormDialog
          open={isRevisionModalOpen}
          onOpenChange={setIsRevisionModalOpen}
          title="Create New Salary Revision"
          description="Creating a new salary revision will safely close the previous open-ended revision as of the day before the new Effective From date."
          onSubmit={handleSaveRevision}
          submitLabel={revSubmitting ? "Saving..." : "Create Salary Revision"}
          isSubmitting={revSubmitting}
          maxWidth="max-w-lg"
        >
          {revError && (
            <div className="mb-4">
              <AppAlert variant="error" message={revError} onDismiss={() => setRevError(null)} />
            </div>
          )}

          <div className="space-y-4">
            <FormField label="New Basic Salary (LKR)" required>
              <NumberInput
                step="0.01"
                min={0}
                value={revBasicSalary}
                onChange={(e) => setRevBasicSalary(e.target.value)}
                required
              />
            </FormField>

            <div className="grid grid-cols-2 gap-4">
              <FormField label="Effective From" required>
                <DateInput
                  value={revEffectiveFrom}
                  onChange={(e) => setRevEffectiveFrom(e.target.value)}
                  required
                />
              </FormField>

              <FormField label="Effective To (Optional)">
                <DateInput
                  value={revEffectiveTo}
                  onChange={(e) => setRevEffectiveTo(e.target.value)}
                />
              </FormField>
            </div>

            <FormField label="Revision Reason / Remarks">
              <TextArea
                rows={2}
                value={revReason}
                onChange={(e) => setRevReason(e.target.value)}
                placeholder="e.g. Annual Merit Increment, Promotion, Structural Adjustment..."
              />
            </FormField>
          </div>
        </FormDialog>

        {/* Component Assignment Dialog */}
        <FormDialog
          open={isAssignModalOpen}
          onOpenChange={setIsAssignModalOpen}
          title={editingAssignmentId ? "Edit Component Override" : "Assign Recurring Salary Component"}
          description="Configure fixed or percentage-based salary component additions and overrides."
          onSubmit={handleSaveAssignment}
          submitLabel={assignSubmitting ? "Saving..." : "Save Assignment"}
          isSubmitting={assignSubmitting}
          maxWidth="max-w-md"
        >
          {assignError && (
            <div className="mb-4">
              <AppAlert variant="error" message={assignError} onDismiss={() => setAssignError(null)} />
            </div>
          )}

          <div className="space-y-4">
            <FormField label="Select Component" required>
              <SmartSelect
                mode="auto"
                options={componentSelectOptions}
                value={selectedComponentId != null ? String(selectedComponentId) : null}
                onValueChange={(val) => setSelectedComponentId(val ? Number(val) : null)}
                placeholder="Select Component..."
                searchPlaceholder="Search components..."
                disabled={editingAssignmentId != null}
                clearable={false}
                ariaLabel="Select Salary Component"
              />
            </FormField>

            {/* Show default info */}
            {selectedComponentId && (
              <div className="p-3 bg-slate-50 rounded-lg border border-slate-200 text-slate-600 space-y-1 text-xs">
                {(() => {
                  const sel = availableComponents.find((c) => c.salaryComponentID === selectedComponentId);
                  if (!sel) return null;
                  return (
                    <>
                      <div className="flex justify-between">
                        <span>Calculation Type:</span>
                        <span className="font-semibold text-slate-800">{sel.calculationType}</span>
                      </div>
                      <div className="flex justify-between">
                        <span>Default Value:</span>
                        <span className="font-semibold text-slate-800">
                          {sel.calculationType === "PERCENTAGE"
                            ? `${formatPercentage(sel.defaultPercentage)} of ${sel.percentageBase}`
                            : formatCurrency(sel.defaultAmount)}
                        </span>
                      </div>
                    </>
                  );
                })()}
              </div>
            )}

            {/* Overrides */}
            {(() => {
              const sel = availableComponents.find((c) => c.salaryComponentID === selectedComponentId);
              if (!sel) return null;

              if (sel.calculationType === "FIXED") {
                return (
                  <FormField
                    label="Override Amount (LKR) (Optional)"
                    description="Leave blank to use default amount."
                  >
                    <TextInput
                      type="number"
                      step="0.01"
                      min={0}
                      placeholder={sel.defaultAmount.toFixed(2)}
                      value={assignOverrideAmount}
                      onChange={(e) => setAssignOverrideAmount(e.target.value)}
                    />
                  </FormField>
                );
              }

              if (sel.calculationType === "PERCENTAGE") {
                return (
                  <FormField
                    label="Override Percentage (%) (Optional)"
                    description="Leave blank to use default percentage."
                  >
                    <TextInput
                      type="number"
                      step="0.01"
                      min={0}
                      max={100}
                      placeholder={sel.defaultPercentage.toFixed(2)}
                      value={assignOverridePercentage}
                      onChange={(e) => setAssignOverridePercentage(e.target.value)}
                    />
                  </FormField>
                );
              }

              return null;
            })()}
          </div>
        </FormDialog>

        {/* Revision History Dialog */}
        <DetailsDialog
          open={isHistoryModalOpen}
          onOpenChange={setIsHistoryModalOpen}
          title="Salary Revision History"
          description="Complete chronological record of all base salary adjustments for this employee."
          maxWidth="max-w-2xl"
        >
          <div className="max-h-[60vh] overflow-y-auto space-y-3">
            {historyList.length === 0 ? (
              <p className="text-center text-slate-400 text-xs py-6">No historical salary revisions found.</p>
            ) : (
              historyList.map((h: SalaryHistoryItem, idx: number) => {
                const histId = h.salaryHistoryID ?? h.SalaryHistoryID;
                const basic = Number(h.basicSalary ?? h.BasicSalary ?? 0);
                const curr = h.currencyCode ?? h.CurrencyCode ?? "LKR";
                const isCur = Boolean(h.isCurrent ?? h.IsCurrent);
                const isLocked = Boolean(h.isLockedByFinalizedPayroll ?? h.IsLockedByFinalizedPayroll);
                const fromDate = (h.effectiveFrom ?? h.EffectiveFrom ?? "").split("T")[0];
                const toRaw = h.effectiveTo ?? h.EffectiveTo;
                const toDate = toRaw ? toRaw.split("T")[0] : "Present";
                const createdDateStr = h.createdDate ?? h.CreatedDate;

                return (
                  <div
                    key={histId != null ? `salary-history-${histId}` : `salary-history-index-${idx}`}
                    className={`p-3.5 rounded-xl border transition-all ${
                      isCur ? "border-blue-200 bg-blue-50/40" : "border-slate-200 bg-white"
                    }`}
                  >
                    <div className="flex items-center justify-between text-xs">
                      <div>
                        <div className="flex items-center gap-2">
                          <span className="font-bold text-slate-900 text-sm">{formatCurrency(basic, curr)}</span>
                          {isCur && (
                            <StatusBadge status="active" label="Current Active" />
                          )}
                          {isLocked && (
                            <StatusBadge
                              status="error"
                              label="Locked"
                            />
                          )}
                        </div>
                        <p className="text-slate-500 text-xs mt-0.5">
                          Effective: <strong>{fromDate}</strong> to <strong>{toDate}</strong>
                        </p>
                      </div>

                      <div className="text-right text-xs text-slate-400">
                        <div>Created: {createdDateStr ? formatDisplayDate(createdDateStr) : "N/A"}</div>
                        <div>By: {formatUserActor(h.createdBy ?? h.CreatedBy)}</div>
                      </div>
                    </div>

                    {(h.revisionReason ?? h.RevisionReason) && (
                      <p className="text-slate-600 text-xs mt-2 pt-2 border-t border-slate-100">
                        <em>Reason:</em> {h.revisionReason ?? h.RevisionReason}
                      </p>
                    )}
                  </div>
                );
              })
            )}
          </div>
        </DetailsDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

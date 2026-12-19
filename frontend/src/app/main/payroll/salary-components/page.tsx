"use client";
// Renders the salary components page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  Coins,
  Plus,
  Search,
  Edit2,
  Power,
  Info,
  Layers,
  TrendingUp,
  TrendingDown,
  Building,
  DollarSign,
  Percent,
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
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import NumberInput from "@/components/forms/NumberInput";
import DateInput from "@/components/forms/DateInput";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { normalizeApiError } from "@/utils/error";
import { formatDisplayDateTime } from "@/utils/datetime";

export interface SalaryComponent {
  salaryComponentID: number;
  componentCode: string;
  componentName: string;
  componentType: "EARNING" | "DEDUCTION" | "EMPLOYER_CONTRIBUTION" | "INFORMATIONAL";
  calculationType: "FIXED" | "PERCENTAGE" | "FORMULA" | "SYSTEM_CALCULATED";
  defaultAmount: number;
  defaultPercentage: number;
  percentageBase: string;
  isTaxable: boolean;
  isPensionable: boolean;
  isEpfEligible: boolean;
  isEtfEligible: boolean;
  isRecurring: boolean;
  affectsGrossSalary: boolean;
  affectsNetSalary: boolean;
  calculationOrder: number;
  effectiveFrom: string;
  effectiveTo: string | null;
  isActive: boolean;
  description: string | null;
  createdDate: string;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
  activeAssignmentCount: number;
}

// Converts data through normalize salary component into the expected format.
function normalizeSalaryComponent(raw: Record<string, unknown>): SalaryComponent {
  // Returns the result produced by get prop.
  const getProp = (keys: string[]): unknown => {
    for (const k of keys) {
      if (raw[k] !== undefined) return raw[k];
      const lower = k.toLowerCase();
      for (const rawKey of Object.keys(raw)) {
        if (rawKey.toLowerCase() === lower) return raw[rawKey];
      }
    }
    return undefined;
  };

  // Returns the result produced by get str.
  const getStr = (keys: string[], def = ""): string => {
    const val = getProp(keys);
    if (val === undefined || val === null) return def;
    return String(val);
  };

  // Returns the result produced by get num.
  const getNum = (keys: string[], def = 0): number => {
    const val = getProp(keys);
    if (val === undefined || val === null || val === "") return def;
    const parsed = Number(val);
    return isNaN(parsed) ? def : parsed;
  };

  // Returns the result produced by get bool.
  const getBool = (keys: string[], def = false): boolean => {
    const val = getProp(keys);
    if (val === undefined || val === null) return def;
    if (typeof val === "boolean") return val;
    if (typeof val === "number") return val === 1;
    return String(val).toLowerCase() === "true" || String(val) === "1";
  };

  return {
    salaryComponentID: getNum(["salaryComponentID", "SalaryComponentID"]),
    componentCode: getStr(["componentCode", "ComponentCode"]),
    componentName: getStr(["componentName", "ComponentName"]),
    componentType: (getStr(["componentType", "ComponentType"], "EARNING")) as SalaryComponent["componentType"],
    calculationType: (getStr(["calculationType", "CalculationType"], "FIXED")) as SalaryComponent["calculationType"],
    defaultAmount: getNum(["defaultAmount", "DefaultAmount"], 0),
    defaultPercentage: getNum(["defaultPercentage", "DefaultPercentage"], 0),
    percentageBase: getStr(["percentageBase", "PercentageBase"], "NONE"),
    isTaxable: getBool(["isTaxable", "IsTaxable"], false),
    isPensionable: getBool(["isPensionable", "IsPensionable"], false),
    isEpfEligible: getBool(["isEpfEligible", "IsEpfEligible"], false),
    isEtfEligible: getBool(["isEtfEligible", "IsEtfEligible"], false),
    isRecurring: getBool(["isRecurring", "IsRecurring"], true),
    affectsGrossSalary: getBool(["affectsGrossSalary", "AffectsGrossSalary"], true),
    affectsNetSalary: getBool(["affectsNetSalary", "AffectsNetSalary"], true),
    calculationOrder: getNum(["calculationOrder", "CalculationOrder"], 1),
    effectiveFrom: getStr(["effectiveFrom", "EffectiveFrom"]),
    effectiveTo: getProp(["effectiveTo", "EffectiveTo"]) ? getStr(["effectiveTo", "EffectiveTo"]) : null,
    isActive: getBool(["isActive", "IsActive"], true),
    description: (getProp(["description", "Description"]) as string | null) || null,
    createdDate: getStr(["createdDate", "CreatedDate"]),
    createdBy: (getProp(["createdBy", "CreatedBy"]) as string | null) || null,
    updatedDate: (getProp(["updatedDate", "UpdatedDate"]) as string | null) || null,
    updatedBy: (getProp(["updatedBy", "UpdatedBy"]) as string | null) || null,
    activeAssignmentCount: getNum(["activeAssignmentCount", "ActiveAssignmentCount"], 0),
  };
}

// Renders the salary components page interface and coordinates its data and user interactions.
export default function SalaryComponentsPage() {
  const [components, setComponents] = useState<SalaryComponent[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [isRefreshing, setIsRefreshing] = useState<boolean>(false);
  const toast = useAppToast();
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters
  const [searchText, setSearchText] = useState<string>("");
  const [typeFilter, setTypeFilter] = useState<string>("ALL");
  const [calcTypeFilter, setCalcTypeFilter] = useState<string>("ALL");
  const [activeFilter, setActiveFilter] = useState<string>("ALL");

  // Modals
  const [isAddEditModalOpen, setIsAddEditModalOpen] = useState<boolean>(false);
  const [isEditing, setIsEditing] = useState<boolean>(false);
  const [selectedComponent, setSelectedComponent] = useState<SalaryComponent | null>(null);
  const [isDetailsModalOpen, setIsDetailsModalOpen] = useState<boolean>(false);
  const [isToggleModalOpen, setIsToggleModalOpen] = useState<boolean>(false);

  // Form State
  const [formCode, setFormCode] = useState<string>("");
  const [formName, setFormName] = useState<string>("");
  const [formType, setFormType] = useState<"EARNING" | "DEDUCTION" | "EMPLOYER_CONTRIBUTION" | "INFORMATIONAL">("EARNING");
  const [formCalcType, setFormCalcType] = useState<"FIXED" | "PERCENTAGE" | "FORMULA" | "SYSTEM_CALCULATED">("FIXED");
  const [formDefaultAmount, setFormDefaultAmount] = useState<string>("0.00");
  const [formDefaultPercentage, setFormDefaultPercentage] = useState<string>("0.00");
  const [formPercentageBase, setFormPercentageBase] = useState<string>("BASIC_SALARY");
  const [formIsTaxable, setFormIsTaxable] = useState<boolean>(false);
  const [formIsPensionable, setFormIsPensionable] = useState<boolean>(false);
  const [formIsEpfEligible, setFormIsEpfEligible] = useState<boolean>(false);
  const [formIsEtfEligible, setFormIsEtfEligible] = useState<boolean>(false);
  const [formIsRecurring, setFormIsRecurring] = useState<boolean>(true);
  const [formAffectsGross, setFormAffectsGross] = useState<boolean>(true);
  const [formAffectsNet, setFormAffectsNet] = useState<boolean>(true);
  const [formCalcOrder, setFormCalcOrder] = useState<string>("1");
  const [formEffectiveFrom, setFormEffectiveFrom] = useState<string>("");
  const [formEffectiveTo, setFormEffectiveTo] = useState<string>("");
  const [formDescription, setFormDescription] = useState<string>("");
  const [formIsActive, setFormIsActive] = useState<boolean>(true);
  const [formSubmitting, setFormSubmitting] = useState<boolean>(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Toggle active status state
  const [targetToggleComponent, setTargetToggleComponent] = useState<SalaryComponent | null>(null);
  const [toggleRemarks, setToggleRemarks] = useState<string>("");
  const [toggleSubmitting, setToggleSubmitting] = useState<boolean>(false);
  const [toggleError, setToggleError] = useState<string | null>(null);

  const [refreshTrigger, setRefreshTrigger] = useState<number>(0);

  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load.
    async function load() {
      try {
        setIsRefreshing(true);
        const baseUrl = await getApiBaseUrl();
        const params = new URLSearchParams();
        if (searchText.trim()) params.append("searchText", searchText.trim());
        if (typeFilter !== "ALL") params.append("componentType", typeFilter);
        if (calcTypeFilter !== "ALL") params.append("calculationType", calcTypeFilter);
        if (activeFilter !== "ALL") params.append("isActive", activeFilter);
        params.append("includeExpired", "true");

        const res = await fetch(`${baseUrl}/api/SalaryComponent/GetSalaryComponentList?${params.toString()}`, {
          method: "GET",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
        });

        if (!res.ok) {
          throw new Error(`Failed to load salary components (${res.status})`);
        }

        const json = await res.json();
        if (!ignore) {
          if (json.success && Array.isArray(json.data)) {
            setComponents(json.data.map((item: Record<string, unknown>) => normalizeSalaryComponent(item)));
          } else {
            setComponents([]);
          }
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading salary components."));
        }
      } finally {
        if (!ignore) {
          setLoading(false);
          setIsRefreshing(false);
        }
      }
    }
    load();
    return () => {
      ignore = true;
    };
  }, [searchText, typeFilter, calcTypeFilter, activeFilter, refreshTrigger]);

  const fetchComponents = useCallback(() => {
    setRefreshTrigger((prev) => prev + 1);
  }, []);

  // KPIs
  const kpis = useMemo(() => {
    return {
      total: components.length,
      earnings: components.filter((c) => c.componentType === "EARNING").length,
      deductions: components.filter((c) => c.componentType === "DEDUCTION").length,
      employer: components.filter((c) => c.componentType === "EMPLOYER_CONTRIBUTION").length,
    };
  }, [components]);

  // Handles the open add modal workflow.
  const handleOpenAddModal = () => {
    setIsEditing(false);
    setSelectedComponent(null);
    setFormCode("");
    setFormName("");
    setFormType("EARNING");
    setFormCalcType("FIXED");
    setFormDefaultAmount("0.00");
    setFormDefaultPercentage("0.00");
    setFormPercentageBase("BASIC_SALARY");
    setFormIsTaxable(false);
    setFormIsPensionable(false);
    setFormIsEpfEligible(false);
    setFormIsEtfEligible(false);
    setFormIsRecurring(true);
    setFormAffectsGross(true);
    setFormAffectsNet(true);
    setFormCalcOrder("1");
    setFormEffectiveFrom(new Date().toISOString().split("T")[0]);
    setFormEffectiveTo("");
    setFormDescription("");
    setFormIsActive(true);
    setFormError(null);
    setIsAddEditModalOpen(true);
  };

  // Handles the open edit modal workflow.
  const handleOpenEditModal = (comp: SalaryComponent) => {
    setIsEditing(true);
    setSelectedComponent(comp);
    setFormCode(comp.componentCode);
    setFormName(comp.componentName);
    setFormType(comp.componentType);
    setFormCalcType(comp.calculationType);
    setFormDefaultAmount(comp.defaultAmount.toFixed(2));
    setFormDefaultPercentage(comp.defaultPercentage.toFixed(2));
    setFormPercentageBase(comp.percentageBase || "BASIC_SALARY");
    setFormIsTaxable(comp.isTaxable);
    setFormIsPensionable(comp.isPensionable);
    setFormIsEpfEligible(comp.isEpfEligible);
    setFormIsEtfEligible(comp.isEtfEligible);
    setFormIsRecurring(comp.isRecurring);
    setFormAffectsGross(comp.affectsGrossSalary);
    setFormAffectsNet(comp.affectsNetSalary);
    setFormCalcOrder(comp.calculationOrder.toString());
    setFormEffectiveFrom(comp.effectiveFrom ? comp.effectiveFrom.split("T")[0] : "");
    setFormEffectiveTo(comp.effectiveTo ? comp.effectiveTo.split("T")[0] : "");
    setFormDescription(comp.description || "");
    setFormIsActive(comp.isActive);
    setFormError(null);
    setIsAddEditModalOpen(true);
  };

  // Handles the open details modal workflow.
  const handleOpenDetailsModal = (comp: SalaryComponent) => {
    setSelectedComponent(comp);
    setIsDetailsModalOpen(true);
  };

  // Handles the open toggle modal workflow.
  const handleOpenToggleModal = (comp: SalaryComponent) => {
    setTargetToggleComponent(comp);
    setToggleRemarks("");
    setToggleError(null);
    setIsToggleModalOpen(true);
  };

  // Handles the save component workflow.
  const handleSaveComponent = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!formCode.trim()) {
      setFormError("Component code is required.");
      return;
    }
    if (!formName.trim()) {
      setFormError("Component name is required.");
      return;
    }

    const orderNum = parseInt(formCalcOrder, 10);
    if (isNaN(orderNum) || orderNum <= 0) {
      setFormError("Calculation order must be a positive integer.");
      return;
    }

    const amountNum = parseFloat(formDefaultAmount);
    if (formCalcType === "FIXED" && (isNaN(amountNum) || amountNum < 0)) {
      setFormError("Default amount must be a non-negative number.");
      return;
    }

    const pctNum = parseFloat(formDefaultPercentage);
    if (formCalcType === "PERCENTAGE" && (isNaN(pctNum) || pctNum < 0 || pctNum > 100)) {
      setFormError("Default percentage must be between 0 and 100.");
      return;
    }

    try {
      setFormSubmitting(true);
      const baseUrl = await getApiBaseUrl();
      const payload = {
        salaryComponentID: isEditing ? selectedComponent?.salaryComponentID : null,
        action: isEditing ? "U" : "I",
        componentCode: formCode.trim().toUpperCase(),
        componentName: formName.trim(),
        componentType: formType,
        calculationType: formCalcType,
        defaultAmount: formCalcType === "FIXED" ? amountNum : 0,
        defaultPercentage: formCalcType === "PERCENTAGE" ? pctNum : 0,
        percentageBase: formCalcType === "PERCENTAGE" ? formPercentageBase : "NONE",
        isTaxable: formIsTaxable,
        isPensionable: formIsPensionable,
        isEpfEligible: formType === "EARNING" ? formIsEpfEligible : false,
        isEtfEligible: formType === "EARNING" ? formIsEtfEligible : false,
        isRecurring: formIsRecurring,
        affectsGrossSalary: formType === "INFORMATIONAL" ? false : formAffectsGross,
        affectsNetSalary: formType === "EMPLOYER_CONTRIBUTION" || formType === "INFORMATIONAL" ? false : formAffectsNet,
        calculationOrder: orderNum,
        effectiveFrom: formEffectiveFrom || null,
        effectiveTo: formEffectiveTo || null,
        isActive: formIsActive,
        description: formDescription.trim() || null,
      };

      const res = await fetch(`${baseUrl}/api/SalaryComponent/SaveSalaryComponent`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const json = await res.json();
      if (!res.ok || !json.success) {
        throw new Error(json.message || "Failed to save salary component.");
      }

      setSuccessMsg(`Salary component ${isEditing ? "updated" : "created"} successfully.`);
      setIsAddEditModalOpen(false);
      fetchComponents();
    } catch (err: unknown) {
      setFormError(normalizeApiError(err, "Error saving component."));
    } finally {
      setFormSubmitting(false);
    }
  };

  // Handles the toggle active workflow.
  const handleToggleActive = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!targetToggleComponent) return;
    try {
      setToggleSubmitting(true);
      setToggleError(null);
      const baseUrl = await getApiBaseUrl();
      const newStatus = !targetToggleComponent.isActive;

      const res = await fetch(`${baseUrl}/api/SalaryComponent/SetSalaryComponentActiveStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          salaryComponentID: targetToggleComponent.salaryComponentID,
          isActive: newStatus,
          remarks: toggleRemarks.trim() || null,
        }),
      });

      const json = await res.json();
      if (!res.ok || !json.success) {
        throw new Error(json.message || "Failed to update component status.");
      }

      setSuccessMsg(`Salary component ${newStatus ? "activated" : "deactivated"} successfully.`);
      setIsToggleModalOpen(false);
      fetchComponents();
    } catch (err: unknown) {
      setToggleError(normalizeApiError(err, "Error updating component status."));
    } finally {
      setToggleSubmitting(false);
    }
  };

  const columns: ColumnDef<SalaryComponent>[] = [
    {
      key: "component",
      header: "Component",
      render: (comp) => (
        <div>
          <span className="font-bold text-slate-900">{comp.componentCode}</span>
          <p className="text-slate-600 font-medium text-[11px] leading-tight">{comp.componentName}</p>
          {comp.description && (
            <p className="text-slate-400 text-[10px] truncate max-w-xs">{comp.description}</p>
          )}
        </div>
      ),
    },
    {
      key: "type",
      header: "Type",
      render: (comp) => {
        const isEarning = comp.componentType === "EARNING";
        const isDeduction = comp.componentType === "DEDUCTION";
        const isEmployer = comp.componentType === "EMPLOYER_CONTRIBUTION";

        const badgeClass = isEarning
          ? "bg-emerald-50 text-emerald-700 border-emerald-200"
          : isDeduction
          ? "bg-amber-50 text-amber-700 border-amber-200"
          : isEmployer
          ? "bg-blue-50 text-blue-700 border-blue-200"
          : "bg-purple-50 text-purple-700 border-purple-200";

        return (
          <span className={`inline-flex px-2 py-0.5 rounded-full text-[10px] font-bold border whitespace-nowrap ${badgeClass}`}>
            {(comp.componentType || "").replace(/_/g, " ")}
          </span>
        );
      },
    },
    {
      key: "calculationType",
      header: "Calculation Method",
      render: (comp) => (
        <div className="flex items-center gap-1.5 whitespace-nowrap">
          {comp.calculationType === "PERCENTAGE" ? (
            <Percent className="w-3.5 h-3.5 text-blue-500" />
          ) : (
            <DollarSign className="w-3.5 h-3.5 text-slate-500" />
          )}
          <div>
            <span className="font-semibold text-slate-800">{comp.calculationType}</span>
            {comp.calculationType === "PERCENTAGE" && (
              <p className="text-[10px] text-slate-500">Base: {(comp.percentageBase || "").replace(/_/g, " ")}</p>
            )}
          </div>
        </div>
      ),
    },
    {
      key: "defaultValue",
      header: "Default Value",
      render: (comp) => (
        <span className="whitespace-nowrap">
          {comp.calculationType === "FIXED" ? (
            <span className="font-bold text-slate-900">{formatCurrency(comp.defaultAmount)}</span>
          ) : comp.calculationType === "PERCENTAGE" ? (
            <span className="font-bold text-blue-700">{formatPercentage(comp.defaultPercentage || 0)}</span>
          ) : (
            <span className="text-slate-400 italic">System</span>
          )}
        </span>
      ),
    },
    {
      key: "impactFlags",
      header: "Impact & Flags",
      render: (comp) => (
        <div className="flex flex-wrap gap-1 max-w-[180px]">
          {comp.affectsGrossSalary && (
            <span className="px-1.5 py-0.5 bg-slate-100 text-slate-700 text-[9px] font-semibold rounded">
              Gross
            </span>
          )}
          {comp.affectsNetSalary && (
            <span className="px-1.5 py-0.5 bg-slate-100 text-slate-700 text-[9px] font-semibold rounded">
              Net
            </span>
          )}
          {comp.isTaxable && (
            <span className="px-1.5 py-0.5 bg-rose-50 text-rose-700 text-[9px] font-semibold rounded">
              Taxable
            </span>
          )}
          {comp.isPensionable && (
            <span className="px-1.5 py-0.5 bg-emerald-50 text-emerald-700 text-[9px] font-semibold rounded">
              Pensionable
            </span>
          )}
          {comp.isEpfEligible && (
            <span className="px-1.5 py-0.5 bg-sky-50 text-sky-700 text-[9px] font-semibold rounded">
              EPF Eligible
            </span>
          )}
          {comp.isEtfEligible && (
            <span className="px-1.5 py-0.5 bg-indigo-50 text-indigo-700 text-[9px] font-semibold rounded">
              ETF Eligible
            </span>
          )}
        </div>
      ),
    },
    {
      key: "calculationOrder",
      header: "Order",
      render: (comp) => (
        <span className="font-semibold text-slate-700 font-mono">
          #{comp.calculationOrder}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (comp) => <StatusBadge status={comp.isActive ? "ACTIVE" : "INACTIVE"} dot size="sm" />,
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (comp) => (
        <div className="flex items-center justify-end gap-1 whitespace-nowrap">
          <SecondaryButton
            size="sm"
            onClick={() => handleOpenDetailsModal(comp)}
            className="p-1 h-7 text-slate-500 hover:text-slate-800"
            title="View Details"
          >
            <Info className="w-3.5 h-3.5" />
          </SecondaryButton>
          <SecondaryButton
            size="sm"
            onClick={() => handleOpenEditModal(comp)}
            className="p-1 h-7 text-blue-600 hover:text-blue-800"
            title="Edit Component"
          >
            <Edit2 className="w-3.5 h-3.5" />
          </SecondaryButton>
          <SecondaryButton
            size="sm"
            onClick={() => handleOpenToggleModal(comp)}
            className={`p-1 h-7 ${
              comp.isActive
                ? "text-slate-400 hover:text-rose-600 hover:bg-rose-50"
                : "text-slate-400 hover:text-emerald-600 hover:bg-emerald-50"
            }`}
            title={comp.isActive ? "Deactivate Component" : "Activate Component"}
          >
            <Power className="w-3.5 h-3.5" />
          </SecondaryButton>
        </div>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.SALARY_COMPONENTS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<Coins className="w-4 h-4" />}
          breadcrumbs={["Payroll", "Salary Components"]}
          pageTitle="Salary Components"
          description="Define earnings, deductions, and employer contributions used in employee salaries."
          onRefresh={fetchComponents}
          isRefreshing={isRefreshing}
          actions={
            <PrimaryButton onClick={handleOpenAddModal} className="text-xs h-8">
              <Plus className="w-3.5 h-3.5 mr-1" />
              New Component
            </PrimaryButton>
          }
        />


        {/* KPI Cards */}
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-2">
          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center gap-3">
              <div className="w-9 h-9 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center shrink-0">
                <Layers className="w-4 h-4" />
              </div>
              <div>
                <p className="text-[11px] font-medium text-slate-500">Total Components</p>
                <p className="text-lg font-bold text-slate-900 mt-0.5">{kpis.total}</p>
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center gap-3">
              <div className="w-9 h-9 rounded-lg bg-emerald-50 text-emerald-600 flex items-center justify-center shrink-0">
                <TrendingUp className="w-4 h-4" />
              </div>
              <div>
                <p className="text-[11px] font-medium text-slate-500">Earnings</p>
                <p className="text-lg font-bold text-slate-900 mt-0.5">{kpis.earnings}</p>
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center gap-3">
              <div className="w-9 h-9 rounded-lg bg-amber-50 text-amber-600 flex items-center justify-center shrink-0">
                <TrendingDown className="w-4 h-4" />
              </div>
              <div>
                <p className="text-[11px] font-medium text-slate-500">Deductions</p>
                <p className="text-lg font-bold text-slate-900 mt-0.5">{kpis.deductions}</p>
              </div>
            </div>
          </AppCard>

          {/* Groups related information and controls into a visual section. */}
          <AppCard className="p-3">
            <div className="flex items-center gap-3">
              <div className="w-9 h-9 rounded-lg bg-indigo-50 text-indigo-600 flex items-center justify-center shrink-0">
                <Building className="w-4 h-4" />
              </div>
              <div>
                <p className="text-[11px] font-medium text-slate-500">Employer Contributions</p>
                <p className="text-lg font-bold text-slate-900 mt-0.5">{kpis.employer}</p>
              </div>
            </div>
          </AppCard>
        </div>

        {/* Filter Bar */}
        <AppCard className="p-3">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex flex-wrap items-center gap-2.5 flex-1 min-w-[280px]">
              <div className="relative flex-1 min-w-[200px] max-w-md">
                <Search className="w-3.5 h-3.5 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                <input
                  type="text"
                  placeholder="Search code, name, or description..."
                  value={searchText}
                  onChange={(e) => setSearchText(e.target.value)}
                  className="w-full pl-8 pr-3 py-1.5 border border-slate-200 rounded-lg text-xs bg-slate-50 focus:bg-white focus:outline-none focus:ring-2 focus:ring-blue-500 transition-all"
                />
              </div>

              <select
                value={typeFilter}
                onChange={(e) => setTypeFilter(e.target.value)}
                className="px-2.5 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Types</option>
                <option value="EARNING">Earnings</option>
                <option value="DEDUCTION">Deductions</option>
                <option value="EMPLOYER_CONTRIBUTION">Employer Contributions</option>
                <option value="INFORMATIONAL">Informational</option>
              </select>

              <select
                value={calcTypeFilter}
                onChange={(e) => setCalcTypeFilter(e.target.value)}
                className="px-2.5 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="ALL">All Calculation Methods</option>
                <option value="FIXED">Fixed Amount</option>
                <option value="PERCENTAGE">Percentage</option>
                <option value="SYSTEM_CALCULATED">System Calculated</option>
              </select>
            </div>

            <div className="flex items-center gap-1 bg-slate-100 p-1 rounded-lg">
              {(["ALL", "ACTIVE", "INACTIVE"] as const).map((mode) => (
                <button
                  key={mode}
                  type="button"
                  onClick={() => setActiveFilter(mode)}
                  className={`px-3 py-1 text-xs font-semibold rounded-md transition-all cursor-pointer ${
                    activeFilter === mode
                      ? "bg-white text-slate-800 shadow-xs"
                      : "text-slate-600 hover:text-slate-900"
                  }`}
                >
                  {mode === "ALL" ? "All" : mode === "ACTIVE" ? "Active" : "Inactive"}
                </button>
              ))}
            </div>
          </div>
        </AppCard>

        {/* Table Container */}
        <DataTable<SalaryComponent>
          data={components}
          columns={columns}
          isLoading={loading}
          rowKey={(comp, idx) => `salary-comp-${comp.salaryComponentID ?? idx}-${idx}`}
          emptyTitle="No salary components found"
          emptyDescription="No salary components found matching your filter criteria."
        />

        {/* Add / Edit Component Modal */}
        <FormDialog
          open={isAddEditModalOpen}
          onOpenChange={setIsAddEditModalOpen}
          title={isEditing ? `Edit Salary Component: ${selectedComponent?.componentCode}` : "Create New Salary Component"}
          description="Define salary calculation rules, default rates, and statutory categorization."
          onSubmit={handleSaveComponent}
          isSubmitting={formSubmitting}
          submitLabel={isEditing ? "Update Component" : "Create Component"}
          maxWidth="max-w-2xl"
        >
          <div className="space-y-3.5">
            {formError && (
              <AppAlert variant="error" title="Error" message={formError} />
            )}

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Component Code" required>
                <TextInput
                  placeholder="e.g. BASIC_SALARY, TRAV_ALLOW"
                  value={formCode}
                  onChange={(e) => setFormCode(e.target.value.toUpperCase())}
                  disabled={isEditing}
                  required
                  className="font-mono"
                />
              </FormField>

              <FormField label="Component Name" required>
                <TextInput
                  placeholder="e.g. Travelling Allowance"
                  value={formName}
                  onChange={(e) => setFormName(e.target.value)}
                  required
                />
              </FormField>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Component Type" required>
                <select
                  value={formType}
                  onChange={(e) => {
                    const newType = e.target.value as SalaryComponent["componentType"];
                    setFormType(newType);
                    if (newType === "EMPLOYER_CONTRIBUTION") setFormAffectsNet(false);
                    if (newType === "INFORMATIONAL") {
                      setFormAffectsGross(false);
                      setFormAffectsNet(false);
                    }
                  }}
                  className="w-full px-3 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
                >
                  <option value="EARNING">Earning</option>
                  <option value="DEDUCTION">Deduction</option>
                  <option value="EMPLOYER_CONTRIBUTION">Employer Contribution</option>
                  <option value="INFORMATIONAL">Informational</option>
                </select>
              </FormField>

              <FormField label="Calculation Method" required>
                <select
                  value={formCalcType}
                  onChange={(e) => setFormCalcType(e.target.value as SalaryComponent["calculationType"])}
                  className="w-full px-3 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
                >
                  <option value="FIXED">Fixed Amount</option>
                  <option value="PERCENTAGE">Percentage</option>
                  <option value="SYSTEM_CALCULATED">System Calculated</option>
                </select>
              </FormField>
            </div>

            {/* Dynamic Default Values */}
            {formCalcType === "FIXED" ? (
              <FormField label="Default Amount (LKR)">
                <NumberInput
                  step="0.01"
                  min="0"
                  value={formDefaultAmount}
                  onChange={(e) => setFormDefaultAmount(e.target.value)}
                />
              </FormField>
            ) : formCalcType === "PERCENTAGE" ? (
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <FormField label="Default Percentage (%)">
                  <NumberInput
                    step="0.01"
                    min="0"
                    max="100"
                    value={formDefaultPercentage}
                    onChange={(e) => setFormDefaultPercentage(e.target.value)}
                  />
                </FormField>
                <FormField label="Percentage Base">
                  <select
                    value={formPercentageBase}
                    onChange={(e) => setFormPercentageBase(e.target.value)}
                    className="w-full px-3 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  >
                    <option value="BASIC_SALARY">Basic Salary</option>
                    <option value="GROSS_EARNINGS">Gross Earnings</option>
                    <option value="PENSIONABLE_EARNINGS">Pensionable Earnings</option>
                    <option value="TAXABLE_EARNINGS">Taxable Earnings</option>
                  </select>
                </FormField>
              </div>
            ) : null}

            {/* Flags Checkboxes */}
            <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg space-y-2">
              <p className="text-[10px] font-bold uppercase tracking-wider text-slate-500">
                Financial Impact & Statutory Flags
              </p>
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
                <label className="flex items-center gap-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formAffectsGross}
                    onChange={(e) => setFormAffectsGross(e.target.checked)}
                    disabled={formType === "INFORMATIONAL"}
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span className="text-slate-700 text-xs">Affects Gross</span>
                </label>

                <label className="flex items-center gap-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formAffectsNet}
                    onChange={(e) => setFormAffectsNet(e.target.checked)}
                    disabled={formType === "EMPLOYER_CONTRIBUTION" || formType === "INFORMATIONAL"}
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span className="text-slate-700 text-xs">Affects Net</span>
                </label>

                <label className="flex items-center gap-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formIsTaxable}
                    onChange={(e) => setFormIsTaxable(e.target.checked)}
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span className="text-slate-700 text-xs">Taxable</span>
                </label>

                <label className="flex items-center gap-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={formIsPensionable}
                    onChange={(e) => setFormIsPensionable(e.target.checked)}
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span className="text-slate-700 text-xs">Pensionable</span>
                </label>

                <label className={`flex items-center gap-2 ${formType === "EARNING" ? "cursor-pointer" : "opacity-50 cursor-not-allowed"}`}>
                  <input
                    type="checkbox"
                    disabled={formType !== "EARNING"}
                    checked={formType === "EARNING" && formIsEpfEligible}
                    onChange={(e) => setFormIsEpfEligible(e.target.checked)}
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span className="text-slate-700 text-xs">EPF Eligible (8% / 12%)</span>
                </label>

                <label className={`flex items-center gap-2 ${formType === "EARNING" ? "cursor-pointer" : "opacity-50 cursor-not-allowed"}`}>
                  <input
                    type="checkbox"
                    disabled={formType !== "EARNING"}
                    checked={formType === "EARNING" && formIsEtfEligible}
                    onChange={(e) => setFormIsEtfEligible(e.target.checked)}
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span className="text-slate-700 text-xs">ETF Eligible (3%)</span>
                </label>
              </div>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
              <FormField label="Calculation Order">
                <NumberInput
                  min="1"
                  value={formCalcOrder}
                  onChange={(e) => setFormCalcOrder(e.target.value)}
                />
              </FormField>

              <FormField label="Effective From">
                <DateInput
                  value={formEffectiveFrom}
                  onChange={(e) => setFormEffectiveFrom(e.target.value)}
                />
              </FormField>

              <FormField label="Effective To (Optional)">
                <DateInput
                  value={formEffectiveTo}
                  onChange={(e) => setFormEffectiveTo(e.target.value)}
                />
              </FormField>
            </div>

            <FormField label="Description / Notes">
              <TextArea
                rows={2}
                value={formDescription}
                onChange={(e) => setFormDescription(e.target.value)}
                placeholder="Provide any additional policy or calculation context..."
              />
            </FormField>
          </div>
        </FormDialog>

        {/* Details Modal */}
        <DetailsDialog
          open={isDetailsModalOpen && !!selectedComponent}
          onOpenChange={(open) => {
            if (!open) setIsDetailsModalOpen(false);
          }}
          title={selectedComponent ? `${selectedComponent.componentName} (${selectedComponent.componentCode})` : "Component Details"}
          maxWidth="max-w-lg"
        >
          {selectedComponent && (
            <div className="space-y-4 text-xs">
              <div className="grid grid-cols-2 gap-3 p-3 bg-slate-50 rounded-xl border border-slate-200">
                <div>
                  <span className="text-slate-400 block text-[10px]">Type</span>
                  <span className="font-semibold text-slate-800">{selectedComponent.componentType}</span>
                </div>
                <div>
                  <span className="text-slate-400 block text-[10px]">Calculation Method</span>
                  <span className="font-semibold text-slate-800">{selectedComponent.calculationType}</span>
                </div>
                <div>
                  <span className="text-slate-400 block text-[10px]">Default Value</span>
                  <span className="font-bold text-slate-900">
                    {selectedComponent.calculationType === "PERCENTAGE"
                      ? `${formatPercentage(selectedComponent.defaultPercentage || 0)} of ${(selectedComponent.percentageBase || "").replace(/_/g, " ")}`
                      : formatCurrency(selectedComponent.defaultAmount)}
                  </span>
                </div>
                <div>
                  <span className="text-slate-400 block text-[10px]">Active Assignments</span>
                  <span className="font-bold text-blue-600">{selectedComponent.activeAssignmentCount} Employees</span>
                </div>
              </div>

              <div className="space-y-2">
                <p className="font-semibold text-slate-700 text-[11px]">Audit & Effective Range</p>
                <div className="grid grid-cols-2 gap-2 text-slate-600">
                  <div>Effective From: <span className="font-medium text-slate-800">{selectedComponent.effectiveFrom ? selectedComponent.effectiveFrom.split("T")[0] : "—"}</span></div>
                  <div>Effective To: <span className="font-medium text-slate-800">{selectedComponent.effectiveTo ? selectedComponent.effectiveTo.split("T")[0] : "Open-ended"}</span></div>
                  <div>Created By: <span className="font-medium text-slate-800">{selectedComponent.createdBy || "System"}</span></div>
                  <div>Created Date: <span className="font-medium text-slate-800">{formatDisplayDateTime(selectedComponent.createdDate)}</span></div>
                </div>
              </div>

              {selectedComponent.description && (
                <div className="pt-2 border-t border-slate-100">
                  <p className="font-semibold text-slate-700 text-[11px] mb-1">Description</p>
                  <p className="text-slate-600 bg-slate-50 p-2.5 rounded-lg border border-slate-100">
                    {selectedComponent.description}
                  </p>
                </div>
              )}
            </div>
          )}
        </DetailsDialog>

        {/* Toggle Active Status Modal */}
        <FormDialog
          open={isToggleModalOpen && !!targetToggleComponent}
          onOpenChange={(open) => {
            if (!open) setIsToggleModalOpen(false);
          }}
          title={targetToggleComponent?.isActive ? "Deactivate Salary Component?" : "Activate Salary Component?"}
          description={
            targetToggleComponent?.isActive
              ? `Are you sure you want to deactivate ${targetToggleComponent.componentCode} (${targetToggleComponent.componentName})? Inactive components cannot be assigned to new employee salary configurations.`
              : `Are you sure you want to reactivate ${targetToggleComponent?.componentCode} (${targetToggleComponent?.componentName})? It will become available for new employee assignments.`
          }
          onSubmit={handleToggleActive}
          isSubmitting={toggleSubmitting}
          submitLabel={targetToggleComponent?.isActive ? "Deactivate" : "Activate"}
          maxWidth="max-w-md"
        >
          <div className="space-y-3">
            {toggleError && (
              <AppAlert variant="error" title="Error" message={toggleError} />
            )}

            <FormField label="Reason / Remarks">
              <TextInput
                placeholder="Enter reason for status change..."
                value={toggleRemarks}
                onChange={(e) => setToggleRemarks(e.target.value)}
              />
            </FormField>
          </div>
        </FormDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

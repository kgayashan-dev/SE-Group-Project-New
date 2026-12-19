"use client";
// Renders the hierarchy page and coordinates its data-loading and user actions.

import React, { useEffect, useState, useCallback, useMemo } from "react";
import Link from "next/link";
import {
  GitFork,
  Building2,
  Users,
  ShieldAlert,
  AlertTriangle,
  CheckCircle2,
  ChevronRight,
  ChevronDown,
  Search,
  X,
  ExternalLink,
  ZoomIn,
  ZoomOut,
  RotateCcw,
  Award,
  RefreshCw,
  Network,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import { useAppToast } from "@/Contexts/ToastContext";

// ---------------------------------------------------------------------------
// TypeScript Interfaces matching HierarchyDTOs
// ---------------------------------------------------------------------------

export interface DepartmentHierarchyNode {
  departmentID: number;
  departmentCode: string;
  departmentName: string;
  description: string | null;
  parentDepartmentID: number | null;
  parentDepartmentName: string | null;
  hierarchyLevel: number;
  sortPath: string;
  isActive: boolean;
  departmentHeadID: number | null;
  departmentHeadEmployeeNumber: string | null;
  departmentHeadName: string | null;
  departmentHeadDesignation: string | null;
  departmentHeadIsActive: boolean | null;
  activeEmployeeCount: number;
  childDepartmentCount: number;
  integrityWarning: string | null;
  cycleDetected: boolean;
}

export interface EmployeeHierarchyNode {
  employeeID: number;
  employeeNumber: string;
  displayName: string;
  firstName: string | null;
  lastName: string | null;
  email: string | null;
  departmentID: number | null;
  departmentCode: string | null;
  departmentName: string | null;
  designationID: number | null;
  designationCode: string | null;
  designationTitle: string | null;
  jobLevelID: number | null;
  jobLevelCode: string | null;
  jobLevelName: string | null;
  rankOrder: number | null;
  reportingManagerEmployeeID: number | null;
  reportingManagerEmployeeNumber: string | null;
  reportingManagerName: string | null;
  hierarchyDepth: number;
  sortPath: string;
  directReportCount: number;
  isActive: boolean;
  employmentStatus: string | null;
  integrityWarning: string | null;
  cycleDetected: boolean;
}

export interface ManagerChainItem {
  stepNumber: number;
  managerEmployeeID: number;
  managerEmployeeNumber: string;
  managerName: string;
  departmentCode: string | null;
  departmentName: string | null;
  designationTitle: string | null;
  jobLevelCode: string | null;
  jobLevelName: string | null;
  rankOrder: number | null;
  isActive: boolean;
  employmentStatus: string | null;
  cycleDetected: boolean;
}

export interface DirectReportItem {
  employeeID: number;
  employeeNumber: string;
  displayName: string;
  firstName: string | null;
  lastName: string | null;
  email: string | null;
  hireDate: string | null;
  departmentID: number | null;
  departmentCode: string | null;
  departmentName: string | null;
  designationID: number | null;
  designationTitle: string | null;
  jobLevelID: number | null;
  jobLevelCode: string | null;
  jobLevelName: string | null;
  rankOrder: number | null;
  directReportCount: number;
  isActive: boolean;
  employmentStatus: string | null;
}

export interface EmployeeDetails {
  employeeID: number;
  employeeNumber: string;
  displayName: string;
  firstName: string | null;
  lastName: string | null;
  email: string | null;
  contactNumber: string | null;
  hireDate: string | null;
  employmentType: string | null;
  employmentStatus: string | null;
  isActive: boolean;
  departmentID: number | null;
  departmentCode: string | null;
  departmentName: string | null;
  departmentHeadID: number | null;
  departmentHeadName: string | null;
  designationID: number | null;
  designationCode: string | null;
  designationTitle: string | null;
  jobLevelID: number | null;
  jobLevelCode: string | null;
  jobLevelName: string | null;
  rankOrder: number | null;
  reportingManagerEmployeeID: number | null;
  reportingManagerEmployeeNumber: string | null;
  reportingManagerName: string | null;
  reportingManagerDesignation: string | null;
  activeDirectReportsCount: number;
  totalDirectReportsCount: number;
  managerChain: ManagerChainItem[];
  directReports: DirectReportItem[];
  warnings: string[];
}

export interface UpwardDepartmentStep {
  stepNumber: number;
  departmentID: number;
  departmentCode: string;
  departmentName: string;
  parentDepartmentID: number | null;
  cycleDetected: boolean;
}

export interface ChildDepartmentItem {
  departmentID: number;
  departmentCode: string;
  departmentName: string;
  isActive: boolean;
  departmentHeadID: number | null;
  departmentHeadName: string | null;
  activeEmployeeCount: number;
}

export interface DepartmentMemberItem {
  employeeID: number;
  employeeNumber: string;
  displayName: string;
  designationName: string | null;
  jobLevelName: string | null;
  rankOrder: number | null;
  managerEmployeeID: number | null;
  managerName: string | null;
  isActive: boolean;
}

export interface DepartmentDetails {
  departmentID: number;
  departmentCode: string;
  departmentName: string;
  description: string | null;
  parentDepartmentID: number | null;
  parentDepartmentCode: string | null;
  parentDepartmentName: string | null;
  departmentHeadID: number | null;
  departmentHeadEmployeeNumber: string | null;
  departmentHeadName: string | null;
  departmentHeadDesignation: string | null;
  departmentHeadIsActive: boolean | null;
  isActive: boolean;
  activeEmployeeCount: number;
  totalEmployeeCount: number;
  activeChildDepartmentsCount: number;
  parentChain: UpwardDepartmentStep[];
  childDepartments: ChildDepartmentItem[];
  members: DepartmentMemberItem[];
  warnings: string[];
}

export interface HierarchyIntegrityIssue {
  issueID: number;
  entityType: string;
  entityID: number;
  entityCode: string | null;
  entityName: string | null;
  issueType: string;
  severity: string;
  explanation: string;
  suggestedCorrection: string;
  navigationURL: string;
}

type ViewMode = "chart" | "dept-tree" | "emp-tree" | "issues";

// ---------------------------------------------------------------------------
// Tree Node Structures for Hierarchical Views
// ---------------------------------------------------------------------------

interface DeptTreeNode extends DepartmentHierarchyNode {
  children: DeptTreeNode[];
}

interface EmpTreeNode extends EmployeeHierarchyNode {
  children: EmpTreeNode[];
}

// Renders the hierarchy page interface and coordinates its data and user interactions.
export default function HierarchyPage() {
  // View mode
  const [viewMode, setViewMode] = useState<ViewMode>("chart");

  // Raw data
  const [departments, setDepartments] = useState<DepartmentHierarchyNode[]>([]);
  const [employees, setEmployees] = useState<EmployeeHierarchyNode[]>([]);
  const [issues, setIssues] = useState<HierarchyIntegrityIssue[]>([]);

  // Loading & Refreshing states
  const toast = useAppToast();
  const [loading, setLoading] = useState(true);
  const [isRefreshing, setIsRefreshing] = useState(false);

  // Filters
  const [searchTerm, setSearchTerm] = useState("");
  const [includeInactive, setIncludeInactive] = useState(false);
  const [selectedDeptFilter, setSelectedDeptFilter] = useState<number | null>(null);
  const [issueSeverityFilter, setIssueSeverityFilter] = useState<string>("ALL");

  // Expand / Collapse state
  const [expandedDeptIds, setExpandedDeptIds] = useState<Set<number>>(new Set());
  const [expandedEmpIds, setExpandedEmpIds] = useState<Set<number>>(new Set());

  // Visual chart zoom state
  const [zoomLevel, setZoomLevel] = useState(1);

  // Side Drawer state
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [selectedDrawerNode, setSelectedDrawerNode] = useState<{
    type: "EMPLOYEE" | "DEPARTMENT";
    id: number;
  } | null>(null);
  const [employeeDetails, setEmployeeDetails] = useState<EmployeeDetails | null>(null);
  const [departmentDetails, setDepartmentDetails] = useState<DepartmentDetails | null>(null);
  const [detailsLoading, setDetailsLoading] = useState(false);

  // -------------------------------------------------------------------------
  // Data Fetching
  // -------------------------------------------------------------------------

  const fetchDepartments = useCallback(async () => {
    try {
      const baseUrl = await getApiBaseUrl();
      const params = new URLSearchParams();
      if (includeInactive) params.append("includeInactive", "true");
      params.append("maximumDepth", "50");

      const res = await fetch(`${baseUrl}/api/Hierarchy/departments?${params.toString()}`, {
        credentials: "include",
      });
      if (res.ok) {
        const json = await res.json();
        const data: DepartmentHierarchyNode[] = json.data || [];
        setDepartments(data);
        // Expand root departments by default
        const roots = new Set(data.filter((d) => !d.parentDepartmentID).map((d) => d.departmentID));
        setExpandedDeptIds(roots);
      }
    } catch (err) {
      console.error("Error fetching department hierarchy:", err);
      toast.error("Failed to load department hierarchy.");
    }
  }, [includeInactive]);

  const fetchEmployees = useCallback(async () => {
    try {
      const baseUrl = await getApiBaseUrl();
      const params = new URLSearchParams();
      if (includeInactive) params.append("includeInactive", "true");
      if (selectedDeptFilter) params.append("departmentId", selectedDeptFilter.toString());
      if (searchTerm.trim()) params.append("searchText", searchTerm.trim());
      params.append("maximumDepth", "50");

      const res = await fetch(`${baseUrl}/api/Hierarchy/employees?${params.toString()}`, {
        credentials: "include",
      });
      if (res.ok) {
        const json = await res.json();
        const data: EmployeeHierarchyNode[] = json.data || [];
        setEmployees(data);
        // Expand top level managers by default
        const roots = new Set(data.filter((e) => !e.reportingManagerEmployeeID || e.hierarchyDepth === 1).map((e) => e.employeeID));
        setExpandedEmpIds(roots);
      }
    } catch (err) {
      console.error("Error fetching employee hierarchy:", err);
    }
  }, [includeInactive, selectedDeptFilter, searchTerm]);

  const fetchIntegrityIssues = useCallback(async () => {
    try {
      const baseUrl = await getApiBaseUrl();
      const params = new URLSearchParams();
      if (selectedDeptFilter) params.append("departmentId", selectedDeptFilter.toString());
      if (issueSeverityFilter !== "ALL") params.append("severity", issueSeverityFilter);

      const res = await fetch(`${baseUrl}/api/Hierarchy/integrity?${params.toString()}`, {
        credentials: "include",
      });
      if (res.ok) {
        const json = await res.json();
        setIssues(json.data || []);
      }
    } catch (err) {
      console.error("Error fetching hierarchy integrity issues:", err);
    }
  }, [selectedDeptFilter, issueSeverityFilter]);

  useEffect(() => {
    let ignore = false;
    // Handles the required workflow.
    const run = async () => {
      await Promise.all([fetchDepartments(), fetchEmployees(), fetchIntegrityIssues()]);
      if (!ignore) {
        setLoading(false);
        setIsRefreshing(false);
      }
    };
    run();
    return () => {
      ignore = true;
    };
  }, [fetchDepartments, fetchEmployees, fetchIntegrityIssues]);

  // Handles the refresh workflow.
  const handleRefresh = async () => {
    setIsRefreshing(true);
    await Promise.all([fetchDepartments(), fetchEmployees(), fetchIntegrityIssues()]);
    setIsRefreshing(false);
  };

  // -------------------------------------------------------------------------
  // Drawer Node Details Fetching
  // -------------------------------------------------------------------------

  const openNodeDrawer = async (type: "EMPLOYEE" | "DEPARTMENT", id: number) => {
    setSelectedDrawerNode({ type, id });
    setDrawerOpen(true);
    setDetailsLoading(true);
    setEmployeeDetails(null);
    setDepartmentDetails(null);

    try {
      const baseUrl = await getApiBaseUrl();
      if (type === "EMPLOYEE") {
        const res = await fetch(`${baseUrl}/api/Hierarchy/employee/${id}`, {
          credentials: "include",
        });
        if (res.ok) {
          const json = await res.json();
          setEmployeeDetails(json.data);
        }
      } else {
        const res = await fetch(`${baseUrl}/api/Hierarchy/department/${id}`, {
          credentials: "include",
        });
        if (res.ok) {
          const json = await res.json();
          setDepartmentDetails(json.data);
        }
      }
    } catch (err) {
      console.error("Error fetching node details:", err);
    } finally {
      setDetailsLoading(false);
    }
  };

  // Closes the drawer and clears temporary state.
  const closeDrawer = () => {
    setDrawerOpen(false);
    setSelectedDrawerNode(null);
    setEmployeeDetails(null);
    setDepartmentDetails(null);
  };

  // -------------------------------------------------------------------------
  // Tree Construction Helpers
  // -------------------------------------------------------------------------

  const deptTree = useMemo(() => {
    const map = new Map<number, DeptTreeNode>();
    const roots: DeptTreeNode[] = [];

    // Initialize map
    departments.forEach((d) => {
      map.set(d.departmentID, { ...d, children: [] });
    });

    // Link parents & children
    departments.forEach((d) => {
      const node = map.get(d.departmentID)!;
      if (d.parentDepartmentID && map.has(d.parentDepartmentID)) {
        map.get(d.parentDepartmentID)!.children.push(node);
      } else {
        roots.push(node);
      }
    });

    return roots;
  }, [departments]);

  const empTree = useMemo(() => {
    const map = new Map<number, EmpTreeNode>();
    const roots: EmpTreeNode[] = [];

    // Initialize map
    employees.forEach((e) => {
      map.set(e.employeeID, { ...e, children: [] });
    });

    // Link managers & subordinates
    employees.forEach((e) => {
      const node = map.get(e.employeeID)!;
      if (e.reportingManagerEmployeeID && map.has(e.reportingManagerEmployeeID)) {
        map.get(e.reportingManagerEmployeeID)!.children.push(node);
      } else {
        roots.push(node);
      }
    });

    return roots;
  }, [employees]);

  // -------------------------------------------------------------------------
  // Expand / Collapse Handlers
  // -------------------------------------------------------------------------

  const toggleDeptExpand = (id: number) => {
    setExpandedDeptIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  // Updates data through toggle emp expand and keeps the state consistent.
  const toggleEmpExpand = (id: number) => {
    setExpandedEmpIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  // Performs expand all depts for this feature.
  const expandAllDepts = () => {
    setExpandedDeptIds(new Set(departments.map((d) => d.departmentID)));
  };

  // Performs collapse all depts for this feature.
  const collapseAllDepts = () => {
    setExpandedDeptIds(new Set());
  };

  // Performs expand all emps for this feature.
  const expandAllEmps = () => {
    setExpandedEmpIds(new Set(employees.map((e) => e.employeeID)));
  };

  // Performs collapse all emps for this feature.
  const collapseAllEmps = () => {
    setExpandedEmpIds(new Set());
  };

  // -------------------------------------------------------------------------
  // Metrics & Counters
  // -------------------------------------------------------------------------

  const activeDeptCount = departments.filter((d) => d.isActive).length;
  const activeEmpCount = employees.filter((e) => e.isActive).length;
  const errorIssuesCount = issues.filter((i) => i.severity === "ERROR").length;
  const warningIssuesCount = issues.filter((i) => i.severity === "WARNING").length;

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={[ACCESS_ID.ORGANIZATION_HIERARCHY, ACCESS_ID.DESIGNATIONS]}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          icon={<GitFork className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["Human Resources", "Organization & Employee Hierarchy"]}
          pageTitle="Organization & Employee Hierarchy"
          description="Explore organizational department structures, managerial reporting lines, and diagnostic hierarchy anomaly warnings."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <div className="flex items-center gap-2">
              <Link
                href="/main/hr/departments"
                className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-slate-800 hover:bg-slate-700 text-slate-200 text-xs font-medium rounded-lg border border-slate-700 transition-colors shrink-0"
              >
                <Building2 className="w-3.5 h-3.5" />
                <span>Departments</span>
              </Link>
              <Link
                href="/main/hr/employees"
                className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-blue-600 hover:bg-blue-500 text-white text-xs font-medium rounded-lg shadow-xs transition-colors shrink-0"
              >
                <Users className="w-3.5 h-3.5" />
                <span>Employees</span>
              </Link>
            </div>
          }
        />

        {/* ================================================================= */}
        {/* KPI Summary Cards                                                 */}
        {/* ================================================================= */}
        <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
          {/* Card 1: Departments */}
          <div className="p-3.5 bg-white border border-slate-200 rounded-xl shadow-2xs">
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wide">
                Departments
              </span>
              <Building2 className="w-4 h-4 text-slate-400" />
            </div>
            <div className="mt-2 flex items-baseline gap-2">
              <span className="text-2xl font-bold text-slate-900">{activeDeptCount}</span>
              <span className="text-xs text-slate-500 font-medium">/ {departments.length} total</span>
            </div>
            <span className="text-[11px] text-slate-400 mt-0.5 block truncate">
              {departments.filter((d) => d.parentDepartmentID == null).length} Root Organization Units
            </span>
          </div>

          {/* Card 2: Employees */}
          <div className="p-3.5 bg-white border border-slate-200 rounded-xl shadow-2xs">
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wide">
                Workforce
              </span>
              <Users className="w-4 h-4 text-slate-400" />
            </div>
            <div className="mt-2 flex items-baseline gap-2">
              <span className="text-2xl font-bold text-slate-900">{activeEmpCount}</span>
              <span className="text-xs text-slate-500 font-medium">/ {employees.length} total</span>
            </div>
            <span className="text-[11px] text-slate-400 mt-0.5 block truncate">
              {employees.filter((e) => e.reportingManagerEmployeeID == null).length} Executive Roots
            </span>
          </div>

          {/* Card 3: Department Heads */}
          <div className="p-3.5 bg-white border border-slate-200 rounded-xl shadow-2xs">
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wide">
                Appointed Heads
              </span>
              <Award className="w-4 h-4 text-emerald-500" />
            </div>
            <div className="mt-2 flex items-baseline gap-2">
              <span className="text-2xl font-bold text-emerald-600">
                {departments.filter((d) => d.departmentHeadID != null).length}
              </span>
              <span className="text-xs text-slate-500 font-medium">/ {departments.length} depts</span>
            </div>
            <span className="text-[11px] text-slate-400 mt-0.5 block truncate">
              {departments.filter((d) => d.departmentHeadID == null && d.isActive).length} Vacant Head Roles
            </span>
          </div>

          {/* Card 4: Integrity Warnings */}
          <div
            onClick={() => setViewMode("issues")}
            className="p-3.5 bg-white border border-slate-200 rounded-xl shadow-2xs cursor-pointer hover:border-amber-300 transition-colors"
          >
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wide">
                Integrity Diagnostics
              </span>
              <ShieldAlert
                className={`w-4 h-4 ${
                  errorIssuesCount > 0
                    ? "text-rose-500"
                    : warningIssuesCount > 0
                    ? "text-amber-500"
                    : "text-slate-400"
                }`}
              />
            </div>
            <div className="mt-2 flex items-baseline gap-2">
              <span
                className={`text-2xl font-bold ${
                  errorIssuesCount > 0
                    ? "text-rose-600"
                    : warningIssuesCount > 0
                    ? "text-amber-600"
                    : "text-emerald-600"
                }`}
              >
                {issues.length}
              </span>
              <span className="text-xs text-slate-500 font-medium">findings</span>
            </div>
            <span className="text-[11px] text-slate-400 mt-0.5 block truncate">
              {errorIssuesCount} Errors &bull; {warningIssuesCount} Warnings
            </span>
          </div>
        </div>

        {/* ================================================================= */}
        {/* Navigation View Switcher & Global Filters                         */}
        {/* ================================================================= */}
        <div className="bg-white border border-slate-200 rounded-xl shadow-2xs p-3 space-y-3">
          <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
            {/* View Selector Tabs */}
            <div className="flex items-center bg-slate-100 p-0.5 rounded-lg text-xs font-medium shrink-0">
              <button
                type="button"
                onClick={() => setViewMode("chart")}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-md transition-all ${
                  viewMode === "chart"
                    ? "bg-white text-slate-900 shadow-2xs font-semibold"
                    : "text-slate-600 hover:text-slate-900"
                }`}
              >
                <Network className="w-3.5 h-3.5" />
                <span>Organization Chart</span>
              </button>

              <button
                type="button"
                onClick={() => setViewMode("dept-tree")}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-md transition-all ${
                  viewMode === "dept-tree"
                    ? "bg-white text-slate-900 shadow-2xs font-semibold"
                    : "text-slate-600 hover:text-slate-900"
                }`}
              >
                <Building2 className="w-3.5 h-3.5" />
                <span>Department Tree</span>
                <span className="px-1.5 py-0.2 bg-slate-200 text-slate-700 text-[10px] rounded-full">
                  {departments.length}
                </span>
              </button>

              <button
                type="button"
                onClick={() => setViewMode("emp-tree")}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-md transition-all ${
                  viewMode === "emp-tree"
                    ? "bg-white text-slate-900 shadow-2xs font-semibold"
                    : "text-slate-600 hover:text-slate-900"
                }`}
              >
                <Users className="w-3.5 h-3.5" />
                <span>Reporting Tree</span>
                <span className="px-1.5 py-0.2 bg-slate-200 text-slate-700 text-[10px] rounded-full">
                  {employees.length}
                </span>
              </button>

              <button
                type="button"
                onClick={() => setViewMode("issues")}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-md transition-all ${
                  viewMode === "issues"
                    ? "bg-white text-slate-900 shadow-2xs font-semibold"
                    : "text-slate-600 hover:text-slate-900"
                }`}
              >
                <ShieldAlert className="w-3.5 h-3.5 text-amber-500" />
                <span>Integrity Diagnostics</span>
                {issues.length > 0 && (
                  <span
                    className={`px-1.5 py-0.2 text-[10px] rounded-full font-bold ${
                      errorIssuesCount > 0
                        ? "bg-rose-100 text-rose-700"
                        : "bg-amber-100 text-amber-700"
                    }`}
                  >
                    {issues.length}
                  </span>
                )}
              </button>
            </div>

            {/* Quick Actions per View */}
            <div className="flex items-center gap-2">
              {viewMode === "chart" && (
                <div className="flex items-center gap-1 bg-slate-100 rounded-lg p-0.5 text-xs">
                  <button
                    type="button"
                    onClick={() => setZoomLevel((z) => Math.max(0.6, z - 0.1))}
                    className="p-1 text-slate-600 hover:text-slate-900 rounded"
                    title="Zoom Out"
                  >
                    <ZoomOut className="w-3.5 h-3.5" />
                  </button>
                  <span className="text-[11px] font-semibold text-slate-600 px-1">
                    {Math.round(zoomLevel * 100)}%
                  </span>
                  <button
                    type="button"
                    onClick={() => setZoomLevel((z) => Math.min(1.4, z + 0.1))}
                    className="p-1 text-slate-600 hover:text-slate-900 rounded"
                    title="Zoom In"
                  >
                    <ZoomIn className="w-3.5 h-3.5" />
                  </button>
                  <button
                    type="button"
                    onClick={() => setZoomLevel(1)}
                    className="p-1 text-slate-500 hover:text-slate-900 rounded"
                    title="Reset Zoom"
                  >
                    <RotateCcw className="w-3.5 h-3.5" />
                  </button>
                </div>
              )}

              {viewMode === "dept-tree" && (
                <div className="flex items-center gap-1 text-xs">
                  <button
                    type="button"
                    onClick={expandAllDepts}
                    className="px-2 py-1 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded-md font-medium"
                  >
                    Expand All
                  </button>
                  <button
                    type="button"
                    onClick={collapseAllDepts}
                    className="px-2 py-1 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded-md font-medium"
                  >
                    Collapse All
                  </button>
                </div>
              )}

              {viewMode === "emp-tree" && (
                <div className="flex items-center gap-1 text-xs">
                  <button
                    type="button"
                    onClick={expandAllEmps}
                    className="px-2 py-1 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded-md font-medium"
                  >
                    Expand All
                  </button>
                  <button
                    type="button"
                    onClick={collapseAllEmps}
                    className="px-2 py-1 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded-md font-medium"
                  >
                    Collapse All
                  </button>
                </div>
              )}
            </div>
          </div>

          {/* Filter Bar */}
          <div className="pt-2 border-t border-slate-100 grid grid-cols-1 sm:grid-cols-12 gap-3 items-center">
            {/* Search Input */}
            <div className="sm:col-span-5 relative">
              <Search className="w-3.5 h-3.5 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                placeholder="Search departments, employees, designations..."
                className="w-full pl-9 pr-3 py-1.5 bg-slate-50 border border-slate-200 rounded-lg text-xs text-slate-900 placeholder:text-slate-400 focus:outline-hidden focus:border-blue-500 focus:bg-white transition-all"
              />
              {searchTerm && (
                <button
                  type="button"
                  onClick={() => setSearchTerm("")}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600"
                >
                  <X className="w-3 h-3" />
                </button>
              )}
            </div>

            {/* Department Filter */}
            <div className="sm:col-span-4">
              <select
                value={selectedDeptFilter ?? ""}
                onChange={(e) =>
                  setSelectedDeptFilter(e.target.value ? Number(e.target.value) : null)
                }
                className="w-full py-1.5 px-3 bg-slate-50 border border-slate-200 rounded-lg text-xs text-slate-800 focus:outline-hidden focus:border-blue-500 focus:bg-white"
              >
                <option value="">All Departments</option>
                {departments.map((d) => (
                  <option key={`filter-dept-${d.departmentID}`} value={d.departmentID}>
                    {d.departmentCode} - {d.departmentName}
                  </option>
                ))}
              </select>
            </div>

            {/* Inactive Checkbox Toggle */}
            <div className="sm:col-span-3 flex items-center justify-end gap-2">
              <label className="flex items-center gap-2 cursor-pointer select-none">
                <input
                  type="checkbox"
                  checked={includeInactive}
                  onChange={(e) => setIncludeInactive(e.target.checked)}
                  className="rounded border-slate-300 text-blue-600 focus:ring-blue-500 w-3.5 h-3.5"
                />
                <span className="text-xs text-slate-600 font-medium">Show Inactive</span>
              </label>
            </div>
          </div>
        </div>

        {/* ================================================================= */}
        {/* Main Workspace Area                                               */}
        {/* ================================================================= */}

        {loading ? (
          <div className="p-12 text-center bg-white border border-slate-200 rounded-xl shadow-2xs">
            <RefreshCw className="w-6 h-6 text-blue-500 animate-spin mx-auto mb-2" />
            <p className="text-xs font-semibold text-slate-700">Loading organizational hierarchy...</p>
            <p className="text-[11px] text-slate-400 mt-0.5">
              Tracing department parentage, supervisor reporting chains, and anomaly diagnostics.
            </p>
          </div>
        ) : (
          <div className="relative">
            {/* VIEW 1: ORGANIZATION CHART */}
            {viewMode === "chart" && (
              <div
                className="bg-slate-50/70 border border-slate-200 rounded-xl p-6 min-h-[500px] overflow-auto shadow-2xs"
                style={{ transform: `scale(${zoomLevel})`, transformOrigin: "top center" }}
              >
                {deptTree.length === 0 ? (
                  <div className="p-12 text-center text-slate-400 text-xs">
                    No department structure found for the specified filters.
                  </div>
                ) : (
                  <div className="flex flex-col items-center gap-8">
                    {deptTree.map((rootNode) => (
                      <DepartmentOrgChartNode
                        key={`org-root-${rootNode.departmentID}`}
                        node={rootNode}
                        onSelectNode={(id) => openNodeDrawer("DEPARTMENT", id)}
                        expandedIds={expandedDeptIds}
                        onToggleExpand={toggleDeptExpand}
                      />
                    ))}
                  </div>
                )}
              </div>
            )}

            {/* VIEW 2: DEPARTMENT TREE */}
            {viewMode === "dept-tree" && (
              <div className="bg-white border border-slate-200 rounded-xl shadow-2xs p-4">
                <div className="flex items-center justify-between pb-3 border-b border-slate-100 mb-3">
                  <div className="flex items-center gap-2">
                    <Building2 className="w-4 h-4 text-slate-600" />
                    <span className="text-xs font-bold text-slate-800 uppercase tracking-wider">
                      Department Structure Tree
                    </span>
                  </div>
                  <span className="text-xs text-slate-500">
                    Showing <strong className="text-slate-900">{departments.length}</strong> departments
                  </span>
                </div>

                {deptTree.length === 0 ? (
                  <div className="p-8 text-center text-slate-400 text-xs">
                    No departments match current filters.
                  </div>
                ) : (
                  <div className="space-y-1">
                    {deptTree.map((node) => (
                      <DepartmentTreeItem
                        key={`dept-tree-${node.departmentID}`}
                        node={node}
                        level={0}
                        expandedIds={expandedDeptIds}
                        onToggleExpand={toggleDeptExpand}
                        onSelect={(id) => openNodeDrawer("DEPARTMENT", id)}
                      />
                    ))}
                  </div>
                )}
              </div>
            )}

            {/* VIEW 3: EMPLOYEE REPORTING TREE */}
            {viewMode === "emp-tree" && (
              <div className="bg-white border border-slate-200 rounded-xl shadow-2xs p-4">
                <div className="flex items-center justify-between pb-3 border-b border-slate-100 mb-3">
                  <div className="flex items-center gap-2">
                    <Users className="w-4 h-4 text-blue-600" />
                    <span className="text-xs font-bold text-slate-800 uppercase tracking-wider">
                      Managerial Reporting Hierarchy
                    </span>
                  </div>
                  <span className="text-xs text-slate-500">
                    Showing <strong className="text-slate-900">{employees.length}</strong> employees
                  </span>
                </div>

                {empTree.length === 0 ? (
                  <div className="p-8 text-center text-slate-400 text-xs">
                    No employees match current filters.
                  </div>
                ) : (
                  <div className="space-y-1">
                    {empTree.map((node) => (
                      <EmployeeTreeItem
                        key={`emp-tree-${node.employeeID}`}
                        node={node}
                        level={0}
                        expandedIds={expandedEmpIds}
                        onToggleExpand={toggleEmpExpand}
                        onSelect={(id) => openNodeDrawer("EMPLOYEE", id)}
                      />
                    ))}
                  </div>
                )}
              </div>
            )}

            {/* VIEW 4: INTEGRITY ISSUES */}
            {viewMode === "issues" && (
              <div className="space-y-3">
                {/* Severity Filter Pills */}
                <div className="bg-white border border-slate-200 rounded-xl p-3 flex items-center justify-between shadow-2xs">
                  <div className="flex items-center gap-2">
                    <span className="text-xs font-semibold text-slate-700">Filter by Severity:</span>
                    <div className="flex items-center bg-slate-100 p-0.5 rounded-lg text-xs">
                      {(["ALL", "ERROR", "WARNING", "INFO"] as const).map((sev) => (
                        <button
                          key={`sev-${sev}`}
                          type="button"
                          onClick={() => setIssueSeverityFilter(sev)}
                          className={`px-2.5 py-1 rounded-md font-medium transition-all ${
                            issueSeverityFilter === sev
                              ? "bg-white text-slate-900 shadow-2xs font-semibold"
                              : "text-slate-600 hover:text-slate-900"
                          }`}
                        >
                          {sev}
                        </button>
                      ))}
                    </div>
                  </div>

                  <span className="text-xs text-slate-500">
                    Total: <strong className="text-slate-900">{issues.length}</strong> diagnosed issues
                  </span>
                </div>

                {issues.length === 0 ? (
                  <div className="p-12 text-center bg-white border border-emerald-200 rounded-xl shadow-2xs">
                    <CheckCircle2 className="w-8 h-8 text-emerald-500 mx-auto mb-2" />
                    <h3 className="text-sm font-semibold text-slate-900">
                      No Hierarchy Integrity Issues Detected
                    </h3>
                    <p className="text-xs text-slate-500 mt-1 max-w-md mx-auto">
                      All department parent-child references, employee reporting lines, department head assignments,
                      and job level ranks are verified and conform to organizational rules.
                    </p>
                  </div>
                ) : (
                  <div className="bg-white border border-slate-200 rounded-xl shadow-2xs overflow-hidden">
                    <div className="overflow-x-auto">
                      <table className="w-full text-left text-xs border-collapse">
                        <thead>
                          <tr className="bg-slate-50 border-b border-slate-200 text-slate-600 font-semibold">
                            <th className="py-2.5 px-3">Severity</th>
                            <th className="py-2.5 px-3">Entity Type</th>
                            <th className="py-2.5 px-3">Code / Name</th>
                            <th className="py-2.5 px-3">Issue Type</th>
                            <th className="py-2.5 px-3">Explanation</th>
                            <th className="py-2.5 px-3">Suggested Correction</th>
                            <th className="py-2.5 px-3 text-right">Action</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100">
                          {issues.map((issue) => (
                            <tr key={`issue-${issue.issueID}`} className="hover:bg-slate-50/70 transition-colors">
                              <td className="py-2.5 px-3">
                                <span
                                  className={`px-2 py-0.5 rounded text-[10px] font-bold inline-block ${
                                    issue.severity === "ERROR"
                                      ? "bg-rose-100 text-rose-800 border border-rose-200"
                                      : issue.severity === "WARNING"
                                      ? "bg-amber-100 text-amber-800 border border-amber-200"
                                      : "bg-blue-100 text-blue-800 border border-blue-200"
                                  }`}
                                >
                                  {issue.severity}
                                </span>
                              </td>
                              <td className="py-2.5 px-3">
                                <span className="font-semibold text-slate-700">
                                  {issue.entityType}
                                </span>
                              </td>
                              <td className="py-2.5 px-3">
                                <div className="font-mono text-[11px] font-bold text-slate-900">
                                  {issue.entityCode || `#${issue.entityID}`}
                                </div>
                                <div className="text-[11px] text-slate-500 truncate max-w-[150px]">
                                  {issue.entityName}
                                </div>
                              </td>
                              <td className="py-2.5 px-3">
                                <span className="font-mono text-[10px] bg-slate-100 px-1.5 py-0.5 rounded text-slate-700">
                                  {issue.issueType}
                                </span>
                              </td>
                              <td className="py-2.5 px-3 max-w-xs">
                                <p className="text-[11px] text-slate-700 leading-snug">
                                  {issue.explanation}
                                </p>
                              </td>
                              <td className="py-2.5 px-3 max-w-xs">
                                <p className="text-[11px] text-slate-500 leading-snug">
                                  {issue.suggestedCorrection}
                                </p>
                              </td>
                              <td className="py-2.5 px-3 text-right">
                                <Link
                                  href={issue.navigationURL}
                                  className="inline-flex items-center gap-1 px-2.5 py-1 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded text-[11px] font-semibold transition-colors"
                                >
                                  <span>Fix</span>
                                  <ExternalLink className="w-3 h-3" />
                                </Link>
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  </div>
                )}
              </div>
            )}
          </div>
        )}

        {/* ================================================================= */}
        {/* Node Details Slide-over Drawer                                    */}
        {/* ================================================================= */}
        {drawerOpen && (
          <div className="fixed inset-0 z-50 overflow-hidden flex justify-end">
            <div
              className="fixed inset-0 bg-slate-900/30 backdrop-blur-2xs transition-opacity"
              onClick={closeDrawer}
            />

            <div className="relative w-full max-w-md bg-white shadow-2xl flex flex-col z-10 animate-in slide-in-from-right duration-200">
              {/* Drawer Header */}
              <div className="p-4 border-b border-slate-200 flex items-center justify-between bg-slate-50/70">
                <div className="flex items-center gap-2.5">
                  <div className="w-8 h-8 rounded-lg bg-blue-100 text-blue-700 flex items-center justify-center font-bold text-xs">
                    {selectedDrawerNode?.type === "EMPLOYEE" ? (
                      <Users className="w-4 h-4" />
                    ) : (
                      <Building2 className="w-4 h-4" />
                    )}
                  </div>
                  <div>
                    <h3 className="text-xs font-bold text-slate-900">
                      {selectedDrawerNode?.type === "EMPLOYEE"
                        ? "Employee Hierarchy Details"
                        : "Department Hierarchy Details"}
                    </h3>
                    <p className="text-[11px] text-slate-500">
                      Node ID #{selectedDrawerNode?.id}
                    </p>
                  </div>
                </div>

                <button
                  type="button"
                  onClick={closeDrawer}
                  className="p-1 rounded-md text-slate-400 hover:text-slate-600 hover:bg-slate-100 transition-colors"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              {/* Drawer Body */}
              <div className="flex-1 overflow-y-auto p-4 space-y-4">
                {detailsLoading ? (
                  <div className="p-8 text-center text-xs text-slate-500">
                    <RefreshCw className="w-5 h-5 animate-spin mx-auto text-blue-500 mb-2" />
                    Loading node details...
                  </div>
                ) : selectedDrawerNode?.type === "EMPLOYEE" && employeeDetails ? (
                  <EmployeeDrawerContent details={employeeDetails} onSelectNode={openNodeDrawer} />
                ) : selectedDrawerNode?.type === "DEPARTMENT" && departmentDetails ? (
                  <DepartmentDrawerContent details={departmentDetails} onSelectNode={openNodeDrawer} />
                ) : (
                  <div className="p-8 text-center text-slate-400 text-xs">
                    Failed to load node details.
                  </div>
                )}
              </div>

              {/* Drawer Footer */}
              <div className="p-3 border-t border-slate-200 bg-slate-50/50 flex items-center justify-between">
                {selectedDrawerNode?.type === "EMPLOYEE" ? (
                  <Link
                    href={`/main/hr/employees`}
                    className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-blue-600 hover:bg-blue-500 text-white rounded-lg text-xs font-medium shadow-2xs transition-colors"
                  >
                    <span>Edit in Employee Master</span>
                    <ExternalLink className="w-3 h-3" />
                  </Link>
                ) : (
                  <Link
                    href={`/main/hr/departments`}
                    className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-blue-600 hover:bg-blue-500 text-white rounded-lg text-xs font-medium shadow-2xs transition-colors"
                  >
                    <span>Edit in Department Master</span>
                    <ExternalLink className="w-3 h-3" />
                  </Link>
                )}

                <button
                  type="button"
                  onClick={closeDrawer}
                  className="px-3 py-1.5 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded-lg text-xs font-medium transition-colors"
                >
                  Close
                </button>
              </div>
            </div>
          </div>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

// ---------------------------------------------------------------------------
// Component 1: Organization Chart Visual Node
// ---------------------------------------------------------------------------

function DepartmentOrgChartNode({
  node,
  onSelectNode,
  expandedIds,
  onToggleExpand,
}: {
  node: DeptTreeNode;
  onSelectNode: (id: number) => void;
  expandedIds: Set<number>;
  onToggleExpand: (id: number) => void;
}) {
  const isExpanded = expandedIds.has(node.departmentID);
  const hasChildren = node.children.length > 0;

  return (
    <div className="flex flex-col items-center">
      {/* Node Card */}
      <div
        className={`w-64 bg-white border rounded-xl p-3 shadow-2xs transition-all relative ${
          node.cycleDetected
            ? "border-rose-400 bg-rose-50/30"
            : !node.isActive
            ? "border-slate-300 opacity-60"
            : node.integrityWarning
            ? "border-amber-300"
            : "border-slate-200 hover:border-blue-400"
        }`}
      >
        <div className="flex items-start justify-between gap-2">
          <div className="flex items-center gap-1.5">
            <Building2 className="w-4 h-4 text-blue-600 shrink-0" />
            <span className="font-mono text-xs font-bold text-slate-900">
              {node.departmentCode}
            </span>
          </div>
          <span
            className={`px-1.5 py-0.2 rounded text-[10px] font-semibold ${
              node.isActive ? "bg-emerald-100 text-emerald-800" : "bg-slate-100 text-slate-600"
            }`}
          >
            {node.isActive ? "Active" : "Inactive"}
          </span>
        </div>

        <h4 className="text-xs font-semibold text-slate-800 mt-1 truncate" title={node.departmentName}>
          {node.departmentName}
        </h4>

        {/* Head of Department */}
        <div className="mt-2 pt-2 border-t border-slate-100 text-[11px]">
          <div className="text-slate-400 font-medium">Department Head:</div>
          {node.departmentHeadName ? (
            <div className="font-semibold text-slate-800 truncate">
              {node.departmentHeadName}
              {node.departmentHeadDesignation && (
                <span className="font-normal text-slate-500 block truncate text-[10px]">
                  {node.departmentHeadDesignation}
                </span>
              )}
            </div>
          ) : (
            <span className="text-amber-600 font-medium italic">No Head Appointed</span>
          )}
        </div>

        {/* Counts & Actions */}
        <div className="mt-2.5 flex items-center justify-between text-[11px] text-slate-500">
          <span className="flex items-center gap-1 font-semibold text-slate-700">
            <Users className="w-3 h-3 text-slate-400" />
            {node.activeEmployeeCount} employees
          </span>

          <button
            type="button"
            onClick={(e) => {
              e.stopPropagation();
              onSelectNode(node.departmentID);
            }}
            className="text-blue-600 hover:text-blue-800 font-medium hover:underline text-[10px]"
          >
            Details &rarr;
          </button>
        </div>

        {/* Expand / Collapse Badge */}
        {hasChildren && (
          <button
            type="button"
            onClick={(e) => {
              e.stopPropagation();
              onToggleExpand(node.departmentID);
            }}
            className="absolute -bottom-3 left-1/2 -translate-x-1/2 bg-white border border-slate-300 rounded-full w-5 h-5 flex items-center justify-center text-slate-600 hover:bg-slate-100 shadow-2xs z-10"
          >
            {isExpanded ? <ChevronDown className="w-3 h-3" /> : <ChevronRight className="w-3 h-3" />}
          </button>
        )}
      </div>

      {/* Children Tree */}
      {hasChildren && isExpanded && (
        <div className="pt-6 relative flex gap-6">
          {node.children.map((child) => (
            <DepartmentOrgChartNode
              key={`org-child-${child.departmentID}`}
              node={child}
              onSelectNode={onSelectNode}
              expandedIds={expandedIds}
              onToggleExpand={onToggleExpand}
            />
          ))}
        </div>
      )}
    </div>
  );
}

// ---------------------------------------------------------------------------
// Component 2: Department Tree Item
// ---------------------------------------------------------------------------

function DepartmentTreeItem({
  node,
  level,
  expandedIds,
  onToggleExpand,
  onSelect,
}: {
  node: DeptTreeNode;
  level: number;
  expandedIds: Set<number>;
  onToggleExpand: (id: number) => void;
  onSelect: (id: number) => void;
}) {
  const isExpanded = expandedIds.has(node.departmentID);
  const hasChildren = node.children.length > 0;

  return (
    <div>
      <div
        className={`flex items-center justify-between p-2 rounded-lg hover:bg-slate-50 transition-colors border border-transparent hover:border-slate-200 cursor-pointer ${
          level > 0 ? "ml-5" : ""
        }`}
        onClick={() => onSelect(node.departmentID)}
      >
        <div className="flex items-center gap-2 min-w-0">
          {hasChildren ? (
            <button
              type="button"
              onClick={(e) => {
                e.stopPropagation();
                onToggleExpand(node.departmentID);
              }}
              className="p-1 text-slate-400 hover:text-slate-600 rounded"
            >
              {isExpanded ? <ChevronDown className="w-3.5 h-3.5" /> : <ChevronRight className="w-3.5 h-3.5" />}
            </button>
          ) : (
            <div className="w-5.5" />
          )}

          <Building2 className="w-3.5 h-3.5 text-slate-500 shrink-0" />
          <span className="font-mono text-xs font-bold text-slate-900">
            {node.departmentCode}
          </span>
          <span className="text-xs font-semibold text-slate-800 truncate">
            {node.departmentName}
          </span>

          {node.departmentHeadName && (
            <span className="text-[11px] text-slate-500 bg-slate-100 px-2 py-0.5 rounded-full truncate">
              Head: <strong className="text-slate-700">{node.departmentHeadName}</strong>
            </span>
          )}

          {node.integrityWarning && (
            <span
              className="text-[10px] font-semibold text-amber-700 bg-amber-50 border border-amber-200 px-1.5 py-0.2 rounded"
              title={node.integrityWarning}
            >
              Warning
            </span>
          )}
        </div>

        <div className="flex items-center gap-3 shrink-0 text-xs">
          <span className="text-[11px] text-slate-500">
            {node.activeEmployeeCount} employees
          </span>
          <span
            className={`px-1.5 py-0.5 rounded text-[10px] font-semibold ${
              node.isActive ? "bg-emerald-50 text-emerald-700 border border-emerald-200" : "bg-slate-100 text-slate-500"
            }`}
          >
            {node.isActive ? "Active" : "Inactive"}
          </span>
        </div>
      </div>

      {hasChildren && isExpanded && (
        <div className="space-y-1">
          {node.children.map((child) => (
            <DepartmentTreeItem
              key={`dept-sub-${child.departmentID}`}
              node={child}
              level={level + 1}
              expandedIds={expandedIds}
              onToggleExpand={onToggleExpand}
              onSelect={onSelect}
            />
          ))}
        </div>
      )}
    </div>
  );
}

// ---------------------------------------------------------------------------
// Component 3: Employee Tree Item
// ---------------------------------------------------------------------------

function EmployeeTreeItem({
  node,
  level,
  expandedIds,
  onToggleExpand,
  onSelect,
}: {
  node: EmpTreeNode;
  level: number;
  expandedIds: Set<number>;
  onToggleExpand: (id: number) => void;
  onSelect: (id: number) => void;
}) {
  const isExpanded = expandedIds.has(node.employeeID);
  const hasChildren = node.children.length > 0;

  return (
    <div>
      <div
        className={`flex items-center justify-between p-2 rounded-lg hover:bg-slate-50 transition-colors border border-transparent hover:border-slate-200 cursor-pointer ${
          level > 0 ? "ml-5" : ""
        }`}
        onClick={() => onSelect(node.employeeID)}
      >
        <div className="flex items-center gap-2 min-w-0">
          {hasChildren ? (
            <button
              type="button"
              onClick={(e) => {
                e.stopPropagation();
                onToggleExpand(node.employeeID);
              }}
              className="p-1 text-slate-400 hover:text-slate-600 rounded"
            >
              {isExpanded ? <ChevronDown className="w-3.5 h-3.5" /> : <ChevronRight className="w-3.5 h-3.5" />}
            </button>
          ) : (
            <div className="w-5.5" />
          )}

          <div className="w-6 h-6 rounded-full bg-blue-100 text-blue-700 flex items-center justify-center font-bold text-[10px] shrink-0">
            {node.displayName.charAt(0)}
          </div>

          <span className="font-mono text-xs font-bold text-slate-900">
            {node.employeeNumber}
          </span>

          <span className="text-xs font-semibold text-slate-800 truncate">
            {node.displayName}
          </span>

          {node.designationTitle && (
            <span className="text-[11px] text-slate-500 truncate">
              &bull; {node.designationTitle}
            </span>
          )}

          {node.jobLevelName && (
            <span className="text-[10px] font-semibold bg-slate-100 text-slate-700 px-1.5 py-0.5 rounded">
              {node.jobLevelName} {node.rankOrder != null && `(R${node.rankOrder})`}
            </span>
          )}

          {node.departmentCode && (
            <span className="text-[10px] font-medium bg-blue-50 text-blue-700 px-1.5 py-0.5 rounded">
              {node.departmentCode}
            </span>
          )}

          {node.integrityWarning && (
            <span
              className="text-[10px] font-semibold text-amber-700 bg-amber-50 border border-amber-200 px-1.5 py-0.2 rounded"
              title={node.integrityWarning}
            >
              Warning
            </span>
          )}
        </div>

        <div className="flex items-center gap-3 shrink-0 text-xs">
          {node.directReportCount > 0 && (
            <span className="text-[11px] font-semibold text-slate-600 bg-slate-100 px-2 py-0.5 rounded-full">
              {node.directReportCount} reports
            </span>
          )}

          <span
            className={`px-1.5 py-0.5 rounded text-[10px] font-semibold ${
              node.isActive ? "bg-emerald-50 text-emerald-700 border border-emerald-200" : "bg-slate-100 text-slate-500"
            }`}
          >
            {node.isActive ? "Active" : "Inactive"}
          </span>
        </div>
      </div>

      {hasChildren && isExpanded && (
        <div className="space-y-1">
          {node.children.map((child) => (
            <EmployeeTreeItem
              key={`emp-sub-${child.employeeID}`}
              node={child}
              level={level + 1}
              expandedIds={expandedIds}
              onToggleExpand={onToggleExpand}
              onSelect={onSelect}
            />
          ))}
        </div>
      )}
    </div>
  );
}

// ---------------------------------------------------------------------------
// Component 4: Employee Drawer Content
// ---------------------------------------------------------------------------

function EmployeeDrawerContent({
  details,
  onSelectNode,
}: {
  details: EmployeeDetails;
  onSelectNode: (type: "EMPLOYEE" | "DEPARTMENT", id: number) => void;
}) {
  return (
    <div className="space-y-4 text-xs">
      {/* Profile Card */}
      <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg">
        <div className="flex items-center gap-3">
          <div className="w-12 h-12 rounded-full bg-blue-600 text-white font-bold text-base flex items-center justify-center shrink-0">
            {details.displayName.charAt(0)}
          </div>
          <div className="min-w-0">
            <h4 className="text-sm font-bold text-slate-900 truncate">{details.displayName}</h4>
            <p className="font-mono text-xs text-blue-700 font-semibold">{details.employeeNumber}</p>
            <p className="text-slate-500 text-[11px] truncate">
              {details.designationTitle || "No designation"} &bull; {details.departmentName || "No department"}
            </p>
          </div>
        </div>

        <div className="mt-3 pt-3 border-t border-slate-200 grid grid-cols-2 gap-2 text-[11px]">
          <div>
            <span className="text-slate-400 block">Job Level:</span>
            <span className="font-semibold text-slate-800">
              {details.jobLevelName || "Unassigned"} {details.rankOrder != null && `(Rank ${details.rankOrder})`}
            </span>
          </div>
          <div>
            <span className="text-slate-400 block">Status:</span>
            <span className={`font-semibold ${details.isActive ? "text-emerald-700" : "text-rose-700"}`}>
              {details.isActive ? "Active" : "Inactive"} ({details.employmentStatus || "N/A"})
            </span>
          </div>
          <div>
            <span className="text-slate-400 block">Email:</span>
            <span className="font-medium text-slate-700 truncate block">{details.email || "N/A"}</span>
          </div>
          <div>
            <span className="text-slate-400 block">Contact:</span>
            <span className="font-medium text-slate-700">{details.contactNumber || "N/A"}</span>
          </div>
        </div>
      </div>

      {/* Warnings Alert */}
      {details.warnings && details.warnings.length > 0 && (
        <div className="p-3 bg-amber-50 border border-amber-200 rounded-lg space-y-1">
          <div className="flex items-center gap-1.5 font-bold text-amber-800 text-xs">
            <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
            <span>Integrity Diagnostic Notes</span>
          </div>
          {details.warnings.map((w, idx) => (
            <p key={`emp-warn-${idx}`} className="text-[11px] text-amber-900 leading-snug">
              &bull; {w}
            </p>
          ))}
        </div>
      )}

      {/* Upward Manager Chain */}
      <div className="space-y-2">
        <h5 className="font-bold text-slate-800 uppercase tracking-wider text-[11px] flex items-center justify-between">
          <span>Upward Manager Chain</span>
          <span className="text-slate-400 font-normal">{details.managerChain.length} steps</span>
        </h5>

        {details.managerChain.length === 0 ? (
          <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg text-slate-500 text-[11px]">
            No reporting manager assigned (Top Executive / Organization Root).
          </div>
        ) : (
          <div className="space-y-1.5">
            {details.managerChain.map((step) => (
              <div
                key={`mgr-step-${step.stepNumber}-${step.managerEmployeeID}`}
                onClick={() => onSelectNode("EMPLOYEE", step.managerEmployeeID)}
                className="p-2 bg-white border border-slate-200 rounded-lg flex items-center justify-between hover:border-blue-400 hover:bg-blue-50/20 cursor-pointer transition-colors"
              >
                <div className="flex items-center gap-2">
                  <span className="w-5 h-5 rounded-full bg-slate-100 font-bold text-[10px] flex items-center justify-center text-slate-600">
                    {step.stepNumber}
                  </span>
                  <div>
                    <span className="font-semibold text-slate-800 block text-xs">{step.managerName}</span>
                    <span className="text-[10px] text-slate-500">
                      {step.managerEmployeeNumber} &bull; {step.designationTitle || "No title"}
                    </span>
                  </div>
                </div>

                <div className="text-right">
                  <span className="text-[10px] bg-slate-100 px-1.5 py-0.5 rounded font-mono text-slate-700">
                    {step.departmentCode}
                  </span>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Direct Reports */}
      <div className="space-y-2">
        <h5 className="font-bold text-slate-800 uppercase tracking-wider text-[11px] flex items-center justify-between">
          <span>Direct Subordinates</span>
          <span className="text-slate-400 font-normal">
            {details.activeDirectReportsCount} active / {details.totalDirectReportsCount} total
          </span>
        </h5>

        {details.directReports.length === 0 ? (
          <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg text-slate-500 text-[11px]">
            No direct reports assigned.
          </div>
        ) : (
          <div className="space-y-1.5 max-h-48 overflow-y-auto">
            {details.directReports.map((sub) => (
              <div
                key={`sub-emp-${sub.employeeID}`}
                onClick={() => onSelectNode("EMPLOYEE", sub.employeeID)}
                className="p-2 bg-white border border-slate-200 rounded-lg flex items-center justify-between hover:border-blue-400 hover:bg-blue-50/20 cursor-pointer transition-colors"
              >
                <div>
                  <span className="font-semibold text-slate-800 block text-xs">{sub.displayName}</span>
                  <span className="text-[10px] text-slate-500">
                    {sub.employeeNumber} &bull; {sub.designationTitle || "No title"}
                  </span>
                </div>

                <div className="flex items-center gap-2">
                  {sub.directReportCount > 0 && (
                    <span className="text-[10px] bg-slate-100 px-1.5 py-0.5 rounded font-semibold text-slate-600">
                      {sub.directReportCount} subs
                    </span>
                  )}
                  <span
                    className={`w-2 h-2 rounded-full ${
                      sub.isActive ? "bg-emerald-500" : "bg-slate-300"
                    }`}
                  />
                </div>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}

// ---------------------------------------------------------------------------
// Component 5: Department Drawer Content
// ---------------------------------------------------------------------------

function DepartmentDrawerContent({
  details,
  onSelectNode,
}: {
  details: DepartmentDetails;
  onSelectNode: (type: "EMPLOYEE" | "DEPARTMENT", id: number) => void;
}) {
  return (
    <div className="space-y-4 text-xs">
      {/* Overview Card */}
      <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg">
        <div className="flex items-center justify-between">
          <span className="font-mono text-xs font-bold text-blue-700">{details.departmentCode}</span>
          <span
            className={`px-2 py-0.5 rounded-full text-[10px] font-semibold ${
              details.isActive ? "bg-emerald-100 text-emerald-800" : "bg-slate-200 text-slate-600"
            }`}
          >
            {details.isActive ? "Active" : "Inactive"}
          </span>
        </div>

        <h4 className="text-sm font-bold text-slate-900 mt-1">{details.departmentName}</h4>
        {details.description && <p className="text-slate-500 text-[11px] mt-0.5">{details.description}</p>}

        <div className="mt-3 pt-3 border-t border-slate-200 grid grid-cols-2 gap-2 text-[11px]">
          <div>
            <span className="text-slate-400 block">Total Employees:</span>
            <span className="font-semibold text-slate-800">
              {details.activeEmployeeCount} active / {details.totalEmployeeCount} total
            </span>
          </div>
          <div>
            <span className="text-slate-400 block">Child Departments:</span>
            <span className="font-semibold text-slate-800">
              {details.activeChildDepartmentsCount} units
            </span>
          </div>
        </div>
      </div>

      {/* Department Head Card */}
      <div className="p-3 bg-white border border-slate-200 rounded-lg">
        <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wide block">
          Appointed Department Head
        </span>
        {details.departmentHeadID ? (
          <div
            onClick={() => onSelectNode("EMPLOYEE", details.departmentHeadID!)}
            className="mt-2 flex items-center justify-between cursor-pointer hover:bg-slate-50 p-1.5 rounded transition-colors"
          >
            <div className="flex items-center gap-2">
              <div className="w-7 h-7 rounded-full bg-emerald-100 text-emerald-700 flex items-center justify-center font-bold text-xs">
                {details.departmentHeadName?.charAt(0)}
              </div>
              <div>
                <span className="font-semibold text-slate-900 block text-xs">
                  {details.departmentHeadName}
                </span>
                <span className="text-[10px] text-slate-500">
                  {details.departmentHeadEmployeeNumber} &bull; {details.departmentHeadDesignation || "Head"}
                </span>
              </div>
            </div>

            <ChevronRight className="w-3.5 h-3.5 text-slate-400" />
          </div>
        ) : (
          <div className="mt-2 text-amber-700 font-medium italic text-xs">
            No department head is currently appointed.
          </div>
        )}
      </div>

      {/* Warnings */}
      {details.warnings && details.warnings.length > 0 && (
        <div className="p-3 bg-amber-50 border border-amber-200 rounded-lg space-y-1">
          <div className="flex items-center gap-1.5 font-bold text-amber-800 text-xs">
            <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
            <span>Hierarchy Diagnostics</span>
          </div>
          {details.warnings.map((w, idx) => (
            <p key={`dept-warn-${idx}`} className="text-[11px] text-amber-900 leading-snug">
              &bull; {w}
            </p>
          ))}
        </div>
      )}

      {/* Parent Organization Chain */}
      <div className="space-y-2">
        <h5 className="font-bold text-slate-800 uppercase tracking-wider text-[11px]">
          Parent Organization Chain
        </h5>

        {details.parentChain.length === 0 ? (
          <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg text-slate-500 text-[11px]">
            This is a root organizational unit (no parent department).
          </div>
        ) : (
          <div className="space-y-1.5">
            {details.parentChain.map((step) => (
              <div
                key={`parent-step-${step.stepNumber}-${step.departmentID}`}
                onClick={() => onSelectNode("DEPARTMENT", step.departmentID)}
                className="p-2 bg-white border border-slate-200 rounded-lg flex items-center justify-between hover:border-blue-400 hover:bg-blue-50/20 cursor-pointer transition-colors"
              >
                <div className="flex items-center gap-2">
                  <span className="w-5 h-5 rounded-full bg-slate-100 font-bold text-[10px] flex items-center justify-center text-slate-600">
                    {step.stepNumber}
                  </span>
                  <div>
                    <span className="font-semibold text-slate-800 block text-xs">{step.departmentName}</span>
                    <span className="font-mono text-[10px] text-blue-700">{step.departmentCode}</span>
                  </div>
                </div>
                <ChevronRight className="w-3.5 h-3.5 text-slate-400" />
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Child Departments */}
      <div className="space-y-2">
        <h5 className="font-bold text-slate-800 uppercase tracking-wider text-[11px]">
          Immediate Child Departments ({details.childDepartments.length})
        </h5>

        {details.childDepartments.length === 0 ? (
          <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg text-slate-500 text-[11px]">
            No subordinate child departments.
          </div>
        ) : (
          <div className="space-y-1.5 max-h-48 overflow-y-auto">
            {details.childDepartments.map((child) => (
              <div
                key={`child-dept-${child.departmentID}`}
                onClick={() => onSelectNode("DEPARTMENT", child.departmentID)}
                className="p-2 bg-white border border-slate-200 rounded-lg flex items-center justify-between hover:border-blue-400 hover:bg-blue-50/20 cursor-pointer transition-colors"
              >
                <div>
                  <span className="font-semibold text-slate-800 block text-xs">{child.departmentName}</span>
                  <span className="font-mono text-[10px] text-blue-700">{child.departmentCode}</span>
                </div>
                <span className="text-[11px] text-slate-500">{child.activeEmployeeCount} employees</span>
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Department Members */}
      <div className="space-y-2">
        <h5 className="font-bold text-slate-800 uppercase tracking-wider text-[11px]">
          Department Members ({details.members.length})
        </h5>

        {details.members.length === 0 ? (
          <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg text-slate-500 text-[11px]">
            Zero active employees assigned to this department.
          </div>
        ) : (
          <div className="space-y-1 max-h-48 overflow-y-auto">
            {details.members.map((m) => (
              <div
                key={`dept-mem-${m.employeeID}`}
                onClick={() => onSelectNode("EMPLOYEE", m.employeeID)}
                className="p-1.5 bg-white border border-slate-100 rounded flex items-center justify-between hover:bg-slate-50 cursor-pointer text-[11px]"
              >
                <div className="truncate">
                  <span className="font-semibold text-slate-800 mr-1.5">{m.displayName}</span>
                  <span className="text-slate-400 font-mono text-[10px]">({m.employeeNumber})</span>
                </div>
                <span className="text-slate-500 text-[10px] shrink-0">{m.designationName || "Staff"}</span>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}

"use client";
// Provides the reusable report filters interface used across the frontend.

import React from "react";
import { Filter, RefreshCw, RotateCcw, Play } from "lucide-react";
import { EmployeeLookupField } from "@/components/lookup";
import {
  ReportDefinition,
  LookupDepartment,
  LookupDesignation,
  LookupPayrollPeriod,
} from "./types";

interface ReportFiltersProps {
  report: ReportDefinition;
  filterValues: Record<string, string>;
  onFilterChange: (key: string, value: string) => void;
  onResetFilters: () => void;
  onRunReport: () => void;
  isRunning?: boolean;
  departments: LookupDepartment[];
  designations: LookupDesignation[];
  payrollPeriods: LookupPayrollPeriod[];
}

// Renders the report filters interface and coordinates its data and user interactions.
export default function ReportFilters({
  report,
  filterValues,
  onFilterChange,
  onResetFilters,
  onRunReport,
  isRunning,
  departments,
  designations,
  payrollPeriods,
}: ReportFiltersProps) {
  const allowedScopesList = report.allowedScopes
    ? report.allowedScopes.split(",").map((s) => s.trim()).filter(Boolean)
    : [];

  const hasMultipleScopes = allowedScopesList.length > 1;

  return (
    <div className="bg-white p-2.5 rounded-lg border border-slate-200 shadow-2xs space-y-2">
      {/* Header bar of filters */}
      <div className="flex items-center justify-between border-b border-slate-100 pb-1">
        <div className="flex items-center gap-1.5 text-[11px] font-bold uppercase tracking-wider text-slate-700">
          <Filter className="w-3.5 h-3.5 text-blue-600" />
          <span>Report Parameters & Filters</span>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={onResetFilters}
            disabled={isRunning}
            className="inline-flex items-center gap-1 text-[11px] font-medium text-slate-500 hover:text-slate-800 transition"
          >
            <RotateCcw className="w-3 h-3" />
            Reset
          </button>
        </div>
      </div>

      {/* Grid of Dynamic Controls */}
      <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-3 lg:grid-cols-4 gap-2">
        {/* Scope selector if multiple scopes permitted */}
        {hasMultipleScopes && (
          <div className="space-y-1">
            <label className="text-[11px] font-semibold text-slate-700 block">
              Organizational Scope
            </label>
            <select
              value={filterValues["RequestedScope"] || report.defaultScope}
              onChange={(e) => onFilterChange("RequestedScope", e.target.value)}
              className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800"
            >
              {allowedScopesList.map((scope) => (
                <option key={`scope-${scope}`} value={scope}>
                  {scope.replace(/_/g, " ")}
                </option>
              ))}
            </select>
          </div>
        )}

        {/* Dynamic Filters configured on the report definition */}
        {report.supportedFilters?.map((filter, idx) => (
          <div
            key={filter.filterKey ? `filter-${filter.filterKey}` : `filter-idx-${idx}`}
            className="space-y-1"
          >
            <label className="text-[11px] font-semibold text-slate-700 block">
              {filter.label} {filter.isRequired && <span className="text-rose-500">*</span>}
            </label>

            {/* Date input */}
            {filter.dataType === "date" && (
              <input
                type="date"
                value={filterValues[filter.filterKey] ?? ""}
                onChange={(e) => onFilterChange(filter.filterKey, e.target.value)}
                className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800"
              />
            )}

            {/* Static select */}
            {filter.dataType === "select" && (
              <select
                value={filterValues[filter.filterKey] ?? ""}
                onChange={(e) => onFilterChange(filter.filterKey, e.target.value)}
                className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800"
              >
                {filter.options?.map((opt, oi) => (
                  <option key={`opt-${filter.filterKey}-${opt.value}-${oi}`} value={opt.value}>
                    {opt.label}
                  </option>
                ))}
              </select>
            )}

            {/* Department lookup */}
            {filter.dataType === "department" && (
              <select
                value={filterValues[filter.filterKey] ?? ""}
                onChange={(e) => onFilterChange(filter.filterKey, e.target.value)}
                className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800"
              >
                <option value="">All Departments</option>
                {departments.map((d) => (
                  <option key={`dept-opt-${d.departmentID}`} value={d.departmentID}>
                    {d.departmentName} ({d.departmentCode})
                  </option>
                ))}
              </select>
            )}

            {/* Designation lookup */}
            {filter.dataType === "designation" && (
              <select
                value={filterValues[filter.filterKey] ?? ""}
                onChange={(e) => onFilterChange(filter.filterKey, e.target.value)}
                className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800"
              >
                <option value="">All Designations</option>
                {designations.map((des) => (
                  <option key={`des-opt-${des.designationID}`} value={des.designationID}>
                    {des.designationName}
                  </option>
                ))}
              </select>
            )}

            {/* Payroll period lookup */}
            {filter.dataType === "payroll_period" && (
              <select
                value={filterValues[filter.filterKey] ?? ""}
                onChange={(e) => onFilterChange(filter.filterKey, e.target.value)}
                className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800"
              >
                <option value="">Latest Active Period</option>
                {payrollPeriods.map((p) => (
                  <option key={`pp-opt-${p.payrollPeriodID}`} value={p.payrollPeriodID}>
                    {p.periodName} ({p.periodCode})
                  </option>
                ))}
              </select>
            )}

            {/* Text / Search / Number */}
            {(filter.dataType === "text" || filter.dataType === "number") && (
              <input
                type={filter.dataType === "number" ? "number" : "text"}
                value={filterValues[filter.filterKey] ?? ""}
                onChange={(e) => onFilterChange(filter.filterKey, e.target.value)}
                placeholder={`Enter ${filter.label.toLowerCase()}...`}
                className="w-full px-2.5 py-1.5 text-xs bg-slate-50 border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-blue-500 focus:bg-white text-slate-800 placeholder-slate-400"
              />
            )}

            {/* Employee Lookup Field */}
            {filter.dataType === "employee" && (
              <EmployeeLookupField
                label=""
                placeholder="Click Search to find employee..."
                activeOnly={false}
                selectedEmployee={
                  filterValues[filter.filterKey]
                    ? {
                        employeeID: parseInt(filterValues[filter.filterKey], 10) || 0,
                        employeeNumber: filterValues[`${filter.filterKey}_Display`] || filterValues[filter.filterKey],
                        employeeName: filterValues[`${filter.filterKey}_Name`] || `Employee #${filterValues[filter.filterKey]}`,
                        departmentName: filterValues[`${filter.filterKey}_Dept`] || undefined,
                        designationName: filterValues[`${filter.filterKey}_Desig`] || undefined,
                        isActive: true
                      }
                    : null
                }
                onSelect={(emp) => {
                  onFilterChange(filter.filterKey, String(emp.employeeID));
                  onFilterChange(`${filter.filterKey}_Display`, emp.employeeNumber);
                  onFilterChange(`${filter.filterKey}_Name`, emp.employeeName);
                  onFilterChange(`${filter.filterKey}_Dept`, emp.departmentName || "");
                  onFilterChange(`${filter.filterKey}_Desig`, emp.designationName || "");
                }}
                onClear={() => {
                  onFilterChange(filter.filterKey, "");
                  onFilterChange(`${filter.filterKey}_Display`, "");
                  onFilterChange(`${filter.filterKey}_Name`, "");
                  onFilterChange(`${filter.filterKey}_Dept`, "");
                  onFilterChange(`${filter.filterKey}_Desig`, "");
                }}
                apiEndpoint={
                  report.reportCategory === "LEAVE" || report.reportCategory === "LEAVE_REPORTS"
                    ? `/api/EnterpriseLeaveReports/employees?requestedScope=${encodeURIComponent(filterValues["Scope"] || report.defaultScope || "")}`
                    : `/api/EnterpriseReports/employees?reportCode=${encodeURIComponent(report.reportCode)}&requestedScope=${encodeURIComponent(filterValues["Scope"] || report.defaultScope || "")}`
                }
              />
            )}
          </div>
        ))}
      </div>

      {/* Action footer */}
      <div className="flex items-center justify-end gap-2 pt-1.5 border-t border-slate-100">
        <button
          type="button"
          onClick={onRunReport}
          disabled={isRunning}
          className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-blue-600 hover:bg-blue-700 text-white text-xs font-semibold rounded-lg shadow-xs transition disabled:opacity-50"
        >
          {isRunning ? (
            <>
              <RefreshCw className="w-3.5 h-3.5 animate-spin" />
              Generating...
            </>
          ) : (
            <>
              <Play className="w-3.5 h-3.5 fill-current" />
              Run Report
            </>
          )}
        </button>
      </div>
    </div>
  );
}

"use client";
// Provides the reusable employee lookup field interface used across the frontend.

import React, { useCallback, useMemo } from "react";
import { SearchSelectLookup } from "./SearchSelectLookup";
import { EmployeeLookupItem, LookupColumn, LookupSearchRequest, LookupSearchResult } from "./types";
import { getApiBaseUrl } from "@/app/login/action";
import { getStoredUser } from "@/utils/auth";

export interface EmployeeLookupFieldProps {
  label?: string;
  placeholder?: string;
  selectedEmployee: EmployeeLookupItem | null;
  onSelect: (employee: EmployeeLookupItem) => void;
  onClear?: () => void;
  disabled?: boolean;
  required?: boolean;
  error?: string;
  activeOnly?: boolean;
  pageSize?: number;
  className?: string;
  departmentId?: number | null;
  excludeEmployeeId?: number | null;
  apiEndpoint?: string; // Optional custom endpoint, defaults to /api/Employee/lookup
}

// Renders the employee lookup field interface and coordinates its data and user interactions.
export function EmployeeLookupField({
  label = "Employee",
  placeholder = "Click Search to find an employee...",
  selectedEmployee,
  onSelect,
  onClear,
  disabled = false,
  required = false,
  error,
  activeOnly = true,
  pageSize = 10,
  className = "",
  departmentId,
  excludeEmployeeId,
  apiEndpoint,
}: EmployeeLookupFieldProps) {
  // Columns definition
  const columns: LookupColumn<EmployeeLookupItem>[] = useMemo(
    () => [
      {
        key: "employeeNumber",
        label: "Employee Code",
        className: "font-semibold text-slate-900 w-32",
        render: (record) => (
          <span className="font-mono text-[11px] font-bold text-slate-900">
            {record.employeeNumber}
          </span>
        ),
      },
      {
        key: "employeeName",
        label: "Full Name",
        className: "font-medium text-slate-800",
      },
      {
        key: "departmentName",
        label: "Department",
        className: "text-slate-600",
        render: (record) =>
          record.departmentName && record.departmentName !== "Unassigned" ? (
            <span className="text-slate-700">{record.departmentName}</span>
          ) : (
            <span className="text-slate-400 italic">Unassigned</span>
          ),
      },
      {
        key: "designationName",
        label: "Designation",
        className: "text-slate-600",
        render: (record) =>
          record.designationName && record.designationName !== "Unassigned" ? (
            <span className="text-slate-700">{record.designationName}</span>
          ) : (
            <span className="text-slate-400 italic">Unassigned</span>
          ),
      },
      {
        key: "employmentStatus",
        label: "Status",
        className: "w-24",
        render: (record) => {
          const isActive = record.isActive;
          return (
            <span
              className={`inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-bold border ${
                isActive
                  ? "bg-emerald-50 text-emerald-700 border-emerald-200"
                  : "bg-slate-100 text-slate-600 border-slate-200"
              }`}
            >
              {record.employmentStatus || (isActive ? "Active" : "Inactive")}
            </span>
          );
        },
      },
    ],
    []
  );

  // Load records from backend
  const loadRecords = useCallback(
    async (request: LookupSearchRequest): Promise<LookupSearchResult<EmployeeLookupItem>> => {
      const baseUrl = await getApiBaseUrl();
      const rawEndpoint = apiEndpoint
        ? (apiEndpoint.startsWith("http") ? apiEndpoint : `${baseUrl}${apiEndpoint.startsWith("/") ? "" : "/"}${apiEndpoint}`)
        : `${baseUrl}/api/Employee/lookup`;

      const origin = typeof window !== "undefined" ? window.location.origin : "http://localhost:3000";
      const url = new URL(rawEndpoint, origin);
      url.searchParams.set("search", request.search || "");
      url.searchParams.set("pageNumber", String(request.pageNumber || 1));
      url.searchParams.set("pageSize", String(request.pageSize || 10));
      url.searchParams.set("activeOnly", String(request.activeOnly ?? activeOnly));
      if (departmentId && departmentId > 0) {
        url.searchParams.set("departmentId", String(departmentId));
      }
      if (excludeEmployeeId && excludeEmployeeId > 0) {
        url.searchParams.set("excludeEmployeeId", String(excludeEmployeeId));
      }

      const authHeaders: Record<string, string> = {};
      const user = getStoredUser();
      if (user?.userName) {
        authHeaders["X-User-ID"] = user.userName;
        authHeaders["X-UserName"] = user.userName;
        if (user.roleName) {
          authHeaders["X-User-Role"] = user.roleName;
        }
      }

      let res = await fetch(url.toString(), {
        credentials: "include",
        headers: authHeaders,
      });

      // Fallback to EmployeeSalary endpoint if /api/Employee/lookup returns 404 or 401
      if (!res.ok && res.status === 404 && !apiEndpoint) {
        const fallbackEndpoint = `${baseUrl}/api/EmployeeSalary/SearchEmployeeLookup`;
        const fallbackUrl = new URL(fallbackEndpoint, origin);
        fallbackUrl.searchParams.set("search", request.search || "");
        fallbackUrl.searchParams.set("pageNumber", String(request.pageNumber || 1));
        fallbackUrl.searchParams.set("pageSize", String(request.pageSize || 10));
        fallbackUrl.searchParams.set("activeOnly", String(request.activeOnly ?? activeOnly));
        res = await fetch(fallbackUrl.toString(), {
          credentials: "include",
          headers: authHeaders,
        });
      }

      if (!res.ok) {
        let errorMsg = `Server error (${res.status})`;
        try {
          const errJson = await res.json();
          if (errJson?.message) errorMsg = errJson.message;
        } catch {
          // ignore json parse error
        }
        throw new Error(errorMsg);
      }

      const json = await res.json();
      const pagedData = json.data;
      const rawItems: Array<Record<string, unknown>> = Array.isArray(pagedData?.items)
        ? pagedData.items
        : [];
      const items: EmployeeLookupItem[] = rawItems.map((item) => ({
        employeeID: Number(item.employeeId ?? item.employeeID ?? item.EmployeeID ?? 0),
        employeeNumber: String(item.employeeNumber ?? item.EmployeeNumber ?? ""),
        employeeName: String(item.employeeName ?? item.EmployeeName ?? "Employee profile is not linked."),
        departmentID:
          item.departmentId != null || item.departmentID != null || item.DepartmentID != null
            ? Number(item.departmentId ?? item.departmentID ?? item.DepartmentID)
            : null,
        departmentName: String(item.departmentName ?? item.DepartmentName ?? "Unassigned"),
        designationID:
          item.designationId != null || item.designationID != null || item.DesignationID != null
            ? Number(item.designationId ?? item.designationID ?? item.DesignationID)
            : null,
        designationName: String(item.designationName ?? item.DesignationName ?? "Unassigned"),
        employmentStatus: String(item.employmentStatus ?? item.EmploymentStatus ?? "Active"),
        isActive: Boolean(item.isActive ?? item.IsActive ?? true),
      }));

      return {
        items,
        pageNumber: pagedData?.pageNumber || 1,
        pageSize: pagedData?.pageSize || 10,
        totalRecords: pagedData?.totalRecords || 0,
        totalPages: pagedData?.totalPages || 0,
      };
    },
    [apiEndpoint, activeOnly, departmentId, excludeEmployeeId]
  );

  // Display texts matching:
  // Employee Name
  // Employee Number · Department · Designation
  const selectedDisplayText = selectedEmployee
    ? selectedEmployee.employeeName
    : "";

  const selectedSecondaryText = selectedEmployee
    ? `${selectedEmployee.employeeNumber} · ${
        selectedEmployee.departmentName && selectedEmployee.departmentName !== "Unassigned"
          ? selectedEmployee.departmentName
          : "Dept: Unassigned"
      } · ${
        selectedEmployee.designationName && selectedEmployee.designationName !== "Unassigned"
          ? selectedEmployee.designationName
          : "Desig: Unassigned"
      }`
    : undefined;

  return (
    <SearchSelectLookup<EmployeeLookupItem>
      label={label}
      placeholder={placeholder}
      selectedValue={selectedEmployee}
      selectedDisplayText={selectedDisplayText}
      selectedSecondaryText={selectedSecondaryText}
      columns={columns}
      rowKey={(r) => `emp-lookup-${r.employeeID}`}
      loadRecords={loadRecords}
      onSelect={onSelect}
      onClear={onClear}
      disabled={disabled}
      required={required}
      error={error}
      searchPlaceholder="Search by name, employee code, department, designation, email..."
      emptyMessage="No employees found matching the search criteria."
      modalTitle="Search & Select Employee"
      className={className}
      pageSize={pageSize}
      activeOnly={activeOnly}
    />
  );
}

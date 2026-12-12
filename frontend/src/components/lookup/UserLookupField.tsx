"use client";
// Provides the reusable user lookup field interface used across the frontend.

import React, { useCallback, useMemo } from "react";
import { SearchSelectLookup } from "./SearchSelectLookup";
import { LookupColumn, LookupSearchRequest, LookupSearchResult } from "./types";
import { getApiBaseUrl } from "@/app/login/action";
import { Shield, User } from "lucide-react";

export interface UserLookupItem extends Record<string, unknown> {
  loginID: string;
  userName: string;
  fullName?: string;
  displayName?: string;
  email?: string;
  contactNumber?: string;
  roleName?: string;
  roleID?: number;
  employeeNumber?: string;
  isLockedOut?: boolean;
  isActive: boolean;
}

export interface UserLookupFieldProps {
  label?: string;
  placeholder?: string;
  selectedUser: UserLookupItem | null;
  onSelect: (user: UserLookupItem) => void;
  onClear?: () => void;
  disabled?: boolean;
  required?: boolean;
  error?: string;
  activeOnly?: boolean;
  pageSize?: number;
  className?: string;
}

// Renders the user lookup field interface and coordinates its data and user interactions.
export function UserLookupField({
  label = "Select User",
  placeholder = "Click Search to find and select a user...",
  selectedUser,
  onSelect,
  onClear,
  disabled = false,
  required = false,
  error,
  activeOnly = true,
  pageSize = 10,
  className = "",
}: UserLookupFieldProps) {
  // Define columns for the search and select modal
  const columns: LookupColumn<UserLookupItem>[] = useMemo(
    () => [
      {
        key: "userName",
        label: "User Name",
        className: "font-semibold text-slate-900 w-36",
        render: (record) => (
          <div className="flex items-center gap-1.5">
            <User className="w-3.5 h-3.5 text-blue-500 shrink-0" />
            <span className="font-mono text-[11px] font-bold text-slate-900">
              @{record.userName}
            </span>
          </div>
        ),
      },
      {
        key: "fullName",
        label: "Full Name",
        className: "font-medium text-slate-800",
        render: (record) => (
          <div>
            <div className="font-medium text-slate-900">{record.fullName || record.userName}</div>
            {record.email && (
              <div className="text-[10px] text-slate-400 font-normal">{record.email}</div>
            )}
          </div>
        ),
      },
      {
        key: "roleName",
        label: "Assigned Role",
        className: "w-44",
        render: (record) => (
          <div className="flex items-center gap-1 text-xs">
            <Shield className="w-3 h-3 text-purple-500 shrink-0" />
            <span className="font-medium text-purple-900 bg-purple-50 px-2 py-0.5 rounded-md border border-purple-200 text-[11px]">
              {record.roleName || "No Role"}
            </span>
          </div>
        ),
      },
      {
        key: "employeeNumber",
        label: "Employee #",
        className: "w-28 text-slate-600",
        render: (record) => (
          <span className="font-mono text-[11px]">
            {record.employeeNumber || "—"}
          </span>
        ),
      },
      {
        key: "status",
        label: "Status",
        className: "w-24 text-center",
        render: (record) => {
          if (record.isLockedOut) {
            return (
              <span className="inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-bold bg-rose-50 text-rose-700 border border-rose-200">
                Locked
              </span>
            );
          }
          return (
            <span
              className={`inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-bold border ${
                record.isActive
                  ? "bg-emerald-50 text-emerald-700 border-emerald-200"
                  : "bg-slate-100 text-slate-600 border-slate-200"
              }`}
            >
              {record.isActive ? "Active" : "Inactive"}
            </span>
          );
        },
      },
    ],
    []
  );

  // Load user records from backend
  const loadRecords = useCallback(
    async (request: LookupSearchRequest): Promise<LookupSearchResult<UserLookupItem>> => {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/Admin/getUserList`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          loginID: null,
          userName: null,
          isLockedOut: null,
        }),
      });

      if (!res.ok) {
        let errorMsg = `Server error (${res.status})`;
        try {
          const errJson = await res.json();
          if (errJson?.message) errorMsg = errJson.message;
        } catch {
          // ignore
        }
        throw new Error(errorMsg);
      }

      const data = await res.json();
      const rawList: Record<string, unknown>[] = Array.isArray(data) ? data : [];

      // Normalize items
      const allUsers: UserLookupItem[] = rawList.map((u) => {
        const loginID = String(u.loginID || u.LoginID || "");
        const userName = String(u.userName || u.UserName || "");
        const fullName = String(
          u.fullName || u.FullName || u.displayName || u.DisplayName || userName
        );
        const displayName = u.displayName || u.DisplayName ? String(u.displayName || u.DisplayName) : undefined;
        const email = u.email || u.Email ? String(u.email || u.Email) : undefined;
        const contactNumber = u.contactNumber || u.ContactNumber ? String(u.contactNumber || u.ContactNumber) : undefined;
        const roleName = String(u.roleName || u.RoleName || u.userRole || u.UserRole || "Standard User");
        const roleID = Number(u.roleID || u.RoleID || 0);
        const employeeNumber = u.employeeNumber || u.EmployeeNumber ? String(u.employeeNumber || u.EmployeeNumber) : undefined;
        const isLockedOut = Boolean(u.isLockedOut ?? u.IsLockedOut ?? false);
        const isActive = u.isActive !== undefined ? Boolean(u.isActive) : (u.IsActive !== undefined ? Boolean(u.IsActive) : true);

        return {
          loginID,
          userName,
          fullName,
          displayName,
          email,
          contactNumber,
          roleName,
          roleID,
          employeeNumber,
          isLockedOut,
          isActive,
        };
      });

      // Filter by activeOnly if requested
      let filtered = (activeOnly ?? true) ? allUsers.filter((u) => u.isActive) : allUsers;

      // Filter by search query
      const query = (request.search || "").trim().toLowerCase();
      if (query) {
        filtered = filtered.filter(
          (u) =>
            u.userName.toLowerCase().includes(query) ||
            (u.fullName && u.fullName.toLowerCase().includes(query)) ||
            (u.displayName && u.displayName.toLowerCase().includes(query)) ||
            (u.email && u.email.toLowerCase().includes(query)) ||
            (u.roleName && u.roleName.toLowerCase().includes(query)) ||
            (u.employeeNumber && u.employeeNumber.toLowerCase().includes(query))
        );
      }

      // Pagination
      const pageNum = Math.max(1, request.pageNumber || 1);
      const size = Math.max(1, request.pageSize || pageSize || 10);
      const totalRecords = filtered.length;
      const totalPages = Math.max(1, Math.ceil(totalRecords / size));
      const pagedItems = filtered.slice((pageNum - 1) * size, pageNum * size);

      return {
        items: pagedItems,
        pageNumber: pageNum,
        pageSize: size,
        totalRecords,
        totalPages,
      };
    },
    [activeOnly, pageSize]
  );

  // Display texts for selected state
  const selectedDisplayText = selectedUser
    ? `${selectedUser.fullName || selectedUser.userName} (@${selectedUser.userName})`
    : "";

  const selectedSecondaryText = selectedUser
    ? `${selectedUser.roleName || "No Role"}${
        selectedUser.email ? ` • ${selectedUser.email}` : ""
      }${selectedUser.employeeNumber ? ` • Emp: ${selectedUser.employeeNumber}` : ""}`
    : undefined;

  return (
    <SearchSelectLookup<UserLookupItem>
      label={label}
      placeholder={placeholder}
      selectedValue={selectedUser}
      selectedDisplayText={selectedDisplayText}
      selectedSecondaryText={selectedSecondaryText}
      columns={columns}
      rowKey={(r) => `user-lookup-${r.loginID}`}
      loadRecords={loadRecords}
      onSelect={onSelect}
      onClear={onClear}
      disabled={disabled}
      required={required}
      error={error}
      searchPlaceholder="Search by username, full name, email, role, or employee number..."
      emptyMessage="No matching system users found."
      modalTitle="Search & Select User"
      ariaLabel={label || "User selection lookup"}
      className={className}
      pageSize={pageSize}
      activeOnly={activeOnly}
    />
  );
}

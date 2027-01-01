/* eslint-disable @typescript-eslint/no-explicit-any */
"use client";
// Renders the users page and coordinates its data-loading and user actions.

import { useEffect, useState, useCallback } from "react";
import {
  Users,
  UserPlus,
  Lock,
  Unlock,
  Edit2,
  Eye,
  EyeOff,
  Search,
} from "lucide-react";
import { getInitials } from "@/utils/auth";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import { useAppToast } from "@/Contexts/ToastContext";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import DetailsDialog from "@/components/dialogs/DetailsDialog";
import RecordSearchDialog from "@/components/dialogs/RecordSearchDialog";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import { normalizeApiError } from "@/utils/error";
import { parseSriLankanNic } from "@/utils/sriLankanNic";
import { formatDisplayDate, formatDisplayDateTime } from "@/utils/datetime";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";

interface UserItem {
  LoginID: string;
  UserName: string;
  FullName?: string;
  DisplayName?: string;
  UserTitle?: number;
  TitleDescription?: string;
  NIC?: string;
  ContactNumber?: string;
  Email?: string;
  isPwdChanged?: number;
  IsLockedOut: boolean;
  IsLockedPermanently?: boolean;
  PermanentlyLockedDate?: string | null;
  LastPasswordChangedDate?: string | null;
  CreatedDate?: string | null;
  CreatedAt?: string | null;
}

interface TitleItem {
  TitleID: number;
  TitleDescription: string;
}

// Renders the users page interface and coordinates its data and user interactions.
export default function UsersPage() {
  const [users, setUsers] = useState<UserItem[]>([]);
  const [titles, setTitles] = useState<TitleItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [searchTerm, setSearchTerm] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [totalCount, setTotalCount] = useState(0);
  const toast = useAppToast();
  const setMessage = useCallback((val: { text: string; type: "success" | "error" } | null) => {
    if (val) {
      if (val.type === "success") {
        toast.success(val.text);
      } else {
        toast.error(val.text);
      }
    }
  }, [toast]);

  // Modal states
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [modalMode, setModalMode] = useState<"I" | "U">("I");
  const [showPassword, setShowPassword] = useState(false);
  const [saving, setSaving] = useState(false);

  // Lock modal state
  const [lockTarget, setLockTarget] = useState<UserItem | null>(null);
  const [isLocking, setIsLocking] = useState(false);
  const [inquiryUser, setInquiryUser] = useState<UserItem | null>(null);
  const [searchModalOpen, setSearchModalOpen] = useState(false);
  const [unlinkedEmployees, setUnlinkedEmployees] = useState<
    Array<{
      EmployeeID: number;
      EmployeeNumber: string;
      EPFNumber?: string | null;
      DisplayName: string;
      FirstName?: string;
      LastName?: string | null;
      NIC?: string | null;
      DateOfBirth?: string | null;
      Gender?: string | null;
      Email?: string | null;
      ContactNumber?: string | null;
      Address?: string | null;
      DepartmentID?: number | null;
      DesignationID?: number | null;
      ManagerEmployeeID?: number | null;
      EmploymentType?: string | null;
      HireDate?: string | null;
      EmploymentStatus?: string | null;
      IsActive?: boolean | number;
      ETFNumber?: string | null;
      IsEpfApplicable?: boolean | number;
      IsEtfApplicable?: boolean | number;
    }>
  >([]);
  const [selectedEmployeeId, setSelectedEmployeeId] = useState<string>("");
  const [createEmployeeProfile, setCreateEmployeeProfile] = useState<boolean>(true);
  const [newEmployeeEpf, setNewEmployeeEpf] = useState<string>("");

  // Form state
  const [form, setForm] = useState({
    loginID: "",
    userName: "",
    fullName: "",
    displayName: "",
    userTitle: 1,
    nic: "",
    contactNumber: "",
    email: "",
    password: "",
    isLockedOut: false,
    isLockedPermanently: false,
  });

  // Loads the data needed for fetch users (server-side top 10 + search + pagination).
  const fetchUsers = useCallback(
    async (
      targetPage = page,
      targetPageSize = pageSize,
      targetSearch = debouncedSearch,
      targetStatus = statusFilter
    ) => {
      setLoading(true);
      try {
        const isLockedOut =
          targetStatus === "LOCKED" ? true : targetStatus === "ACTIVE" ? false : null;
        const res = await fetch(`${getApiBaseUrl()}/api/Admin/getUserList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            loginID: null,
            userName: null,
            isLockedOut,
            searchTerm: targetSearch.trim() || null,
            pageNumber: targetPage,
            pageSize: targetPageSize,
          }),
        });

        if (res.ok) {
          const data = await res.json();
          const rawList: UserItem[] = Array.isArray(data)
            ? data
            : Array.isArray(data?.items)
            ? data.items
            : [];
          const unique = Array.from(new Map(rawList.map((item) => [item.LoginID, item])).values());
          setUsers(unique);
          setTotalCount(
            typeof data?.totalCount === "number" ? data.totalCount : unique.length
          );
        } else {
          const err = await res.json();
          setMessage({ text: normalizeApiError(err, "Failed to load users."), type: "error" });
        }
      } catch (err) {
        setMessage({ text: normalizeApiError(err, "Failed to connect to backend API."), type: "error" });
      } finally {
        setLoading(false);
      }
    },
    [page, pageSize, debouncedSearch, statusFilter, setMessage]
  );

  // Loads the data needed for fetch titles.
  const fetchTitles = async () => {
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Admin/getUserTitleList`, { credentials: "include" });
      if (res.ok) {
        const data = await res.json();
        if (Array.isArray(data) && data.length > 0) {
          setTitles(data);
          setForm((prev) => ({ ...prev, userTitle: data[0].TitleID }));
        }
      }
    } catch {
      setTitles([
        { TitleID: 1, TitleDescription: "Mr." },
        { TitleID: 2, TitleDescription: "Mrs." },
        { TitleID: 3, TitleDescription: "Miss" },
        { TitleID: 4, TitleDescription: "Ms." },
        { TitleID: 5, TitleDescription: "Dr." },
        { TitleID: 6, TitleDescription: "Prof." },
        { TitleID: 7, TitleDescription: "Rev." },
      ]);
    }
  };

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchTerm);
      setPage(1);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [searchTerm]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void fetchUsers(page, pageSize, debouncedSearch, statusFilter);
    }, 0);
    return () => window.clearTimeout(timer);
  }, [page, pageSize, debouncedSearch, statusFilter, fetchUsers]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void fetchTitles();
    }, 0);
    return () => window.clearTimeout(timer);
  }, []);

  const filteredUsers = users;

  // Opens the create modal and prepares its data.
  const openCreateModal = async () => {
    setModalMode("I");
    setSelectedEmployeeId("");
    setCreateEmployeeProfile(true);
    setNewEmployeeEpf("");
    setForm({
      loginID: "",
      userName: "",
      fullName: "",
      displayName: "",
      userTitle: titles[0]?.TitleID || 1,
      nic: "",
      contactNumber: "",
      email: "",
      password: "",
      isLockedOut: false,
      isLockedPermanently: false,
    });
    setShowPassword(false);
    setIsModalOpen(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Employee/GetEmployeeList`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({ isActive: true }),
      });
      if (res.ok) {
        const json = await res.json();
        const rows = Array.isArray(json.data) ? json.data : [];
        setUnlinkedEmployees(rows.filter((e: any) => !e.LoginID && !e.loginId));
      }
    } catch {
      // Non-fatal: manual user creation remains available
    }
  };

  // Opens the edit modal and prepares its data.
  const openEditModal = (user: UserItem) => {
    setModalMode("U");
    setForm({
      loginID: user.LoginID,
      userName: user.UserName,
      fullName: user.FullName || "",
      displayName: user.DisplayName || "",
      userTitle: user.UserTitle || titles[0]?.TitleID || 1,
      nic: user.NIC || "",
      contactNumber: user.ContactNumber || "",
      email: user.Email || "",
      password: "", // Keep existing password if blank
      isLockedOut: Boolean(user.IsLockedOut),
      isLockedPermanently: Boolean(user.IsLockedPermanently),
    });
    setShowPassword(false);
    setIsModalOpen(true);
  };

  // Handles the save workflow.
  const handleSave = async () => {
    setSaving(true);
    setMessage(null);

    try {
      const payload = {
        action: modalMode,
        loginID: modalMode === "U" ? form.loginID : null,
        userName: form.userName.trim(),
        fullName: form.fullName.trim() || null,
        userTitle: Number(form.userTitle) || null,
        nic: form.nic ? form.nic.trim() : null,
        contactNumber: form.contactNumber ? form.contactNumber.trim() : null,
        email: form.email ? form.email.trim() : null,
        password: form.password ? form.password.trim() : null,
        isLockedOut: form.isLockedOut,
        isLockedPermanently: form.isLockedPermanently,
        isPwdChanged: form.password ? 0 : 1,
      };

      const res = await fetch(`${getApiBaseUrl()}/api/Admin/InsertOrUpdate_User`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (res.ok) {
        const createdLoginId: string | null = data.loginID || data.LoginID || null;
        let linkNote = "";

        if (modalMode === "I" && createdLoginId) {
          const selectedEmp = unlinkedEmployees.find((e) => String(e.EmployeeID) === selectedEmployeeId);
          if (selectedEmp) {
            const empRes = await fetch(`${getApiBaseUrl()}/api/Employee/InsertOrUpdateEmployee`, {
              method: "POST",
              headers: { "Content-Type": "application/json" },
              credentials: "include",
              body: JSON.stringify({
                action: "U",
                employeeId: selectedEmp.EmployeeID,
                employeeNumber: selectedEmp.EmployeeNumber,
                loginId: createdLoginId,
                firstName: selectedEmp.FirstName || selectedEmp.DisplayName,
                lastName: selectedEmp.LastName || null,
                displayName: selectedEmp.DisplayName,
                nic: selectedEmp.NIC || null,
                dateOfBirth: selectedEmp.DateOfBirth || null,
                gender: selectedEmp.Gender || null,
                email: selectedEmp.Email || null,
                contactNumber: selectedEmp.ContactNumber || null,
                address: selectedEmp.Address || null,
                departmentId: selectedEmp.DepartmentID || null,
                designationId: selectedEmp.DesignationID || null,
                managerEmployeeId: selectedEmp.ManagerEmployeeID || null,
                employmentType: selectedEmp.EmploymentType || "Full-Time",
                hireDate: selectedEmp.HireDate || null,
                employmentStatus: selectedEmp.EmploymentStatus || "Active",
                isActive: selectedEmp.IsActive !== false && selectedEmp.IsActive !== 0,
                epfNumber: selectedEmp.EPFNumber || null,
                etfNumber: selectedEmp.ETFNumber || null,
                isEpfApplicable: selectedEmp.IsEpfApplicable !== false && selectedEmp.IsEpfApplicable !== 0,
                isEtfApplicable: selectedEmp.IsEtfApplicable !== false && selectedEmp.IsEtfApplicable !== 0,
              }),
            });
            linkNote = empRes.ok
              ? ` Linked to employee ${selectedEmp.EmployeeNumber}.`
              : " User created, but employee linking failed — link manually in HR → Employees.";
          } else if (createEmployeeProfile) {
            const nameParts = (form.fullName || form.userName).trim().split(/\s+/);
            const firstName = nameParts[0] || form.userName.trim();
            const lastName = nameParts.slice(1).join(" ") || null;
            const epfToSet = newEmployeeEpf.trim().toUpperCase() || null;
            const parsedNic = parseSriLankanNic(form.nic);
            const empRes = await fetch(`${getApiBaseUrl()}/api/Employee/InsertOrUpdateEmployee`, {
              method: "POST",
              headers: { "Content-Type": "application/json" },
              credentials: "include",
              body: JSON.stringify({
                action: "I",
                employeeNumber: null,
                loginId: createdLoginId,
                firstName,
                lastName,
                displayName: form.fullName.trim() || form.userName.trim(),
                nic: form.nic.trim() || null,
                dateOfBirth: parsedNic.valid ? parsedNic.dateOfBirth || null : null,
                gender: parsedNic.valid ? parsedNic.gender || null : null,
                email: form.email.trim() || null,
                contactNumber: form.contactNumber.trim() || null,
                epfNumber: epfToSet,
                employmentType: "Full-Time",
                isEpfApplicable: true,
                isEtfApplicable: true,
                employmentStatus: "Active",
                isActive: true,
              }),
            });
            const empJson = await empRes.json().catch(() => ({}));
            linkNote = empRes.ok
              ? ` Created employee profile ${empJson.data?.EmployeeNumber || ""}.`
              : ` User created, but employee profile creation failed: ${empJson.message || "check HR → Employees"}.`;
          }
        }

        setMessage({ text: (data.message || "User saved successfully!") + linkNote, type: "success" });
        setIsModalOpen(false);
        fetchUsers();
      } else {
        setMessage({ text: normalizeApiError(data, "Failed to save user."), type: "error" });
      }
    } catch (err: any) {
      setMessage({ text: normalizeApiError(err, "Error saving user."), type: "error" });
    } finally {
      setSaving(false);
    }
  };

  // Handles the toggle lock workflow.
  const handleToggleLock = async () => {
    if (!lockTarget) return;
    setIsLocking(true);

    try {
      const isCurrentlyLocked = lockTarget.IsLockedOut || lockTarget.IsLockedPermanently;
      const payload = {
        action: "U",
        loginID: lockTarget.LoginID,
        userName: lockTarget.UserName,
        fullName: lockTarget.FullName || null,
        userTitle: lockTarget.UserTitle || null,
        nic: lockTarget.NIC || null,
        contactNumber: lockTarget.ContactNumber || null,
        email: lockTarget.Email || null,
        password: null,
        isLockedOut: !isCurrentlyLocked,
        isLockedPermanently: false,
        isPwdChanged: 1,
      };

      const res = await fetch(`${getApiBaseUrl()}/api/Admin/InsertOrUpdate_User`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (res.ok) {
        setMessage({
          text: `User "${lockTarget.UserName}" ${isCurrentlyLocked ? "unlocked" : "locked"} successfully.`,
          type: "success",
        });
        setLockTarget(null);
        fetchUsers();
      } else {
        setMessage({ text: normalizeApiError(data, "Failed to update lock status."), type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Operation failed."), type: "error" });
    } finally {
      setIsLocking(false);
    }
  };

  const columns: ColumnDef<UserItem>[] = [
    {
      key: "user",
      header: "User",
      render: (u) => (
        <div className="flex items-center gap-2">
          <div className="w-6 h-6 rounded-full bg-blue-600 flex items-center justify-center text-white text-[9.5px] font-bold shrink-0">
            {getInitials(u.FullName || u.UserName)}
          </div>
          <div className="min-w-0">
            <p className="font-semibold text-slate-800 truncate leading-tight">
              {u.TitleDescription ? `${u.TitleDescription} ` : ""}
              {u.FullName || u.UserName}
            </p>
            <p className="text-[10px] text-slate-400">
              @{u.UserName} {u.DisplayName && `• ${u.DisplayName}`}
            </p>
          </div>
        </div>
      ),
    },
    {
      key: "contact",
      header: "Contact & Email",
      render: (u) => (
        <div>
          <div className="leading-tight text-slate-700">{u.Email || "—"}</div>
          <div className="text-slate-400 text-[10px]">{u.ContactNumber || "—"}</div>
        </div>
      ),
    },
    {
      key: "nic",
      header: "NIC",
      render: (u) => <span className="font-mono text-slate-600">{u.NIC || "—"}</span>,
    },
    {
      key: "status",
      header: "Status",
      render: (u) => {
        const isLocked = u.IsLockedOut || u.IsLockedPermanently;
        return isLocked ? (
          <StatusBadge status="Locked" label="Locked" />
        ) : (
          <StatusBadge status="Active" label="Active" />
        );
      },
    },
    {
      key: "created",
      header: "Created Date",
      render: (u) => (
        <span className="text-slate-400">
          {u.CreatedDate || u.CreatedAt
            ? formatDisplayDate(u.CreatedDate || u.CreatedAt)
            : "—"}
        </span>
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (u) => {
        const isLocked = u.IsLockedOut || u.IsLockedPermanently;
        return (
          <div className="flex items-center justify-end gap-1">
            <button
              onClick={() => setInquiryUser(u)}
              className="p-1 text-slate-500 hover:text-indigo-600 hover:bg-indigo-50 rounded transition-colors"
              title="View User Inquiry"
            >
              <Eye className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => openEditModal(u)}
              className="p-1 text-slate-500 hover:text-blue-600 hover:bg-slate-100 rounded transition-colors"
              title="Edit User"
            >
              <Edit2 className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => setLockTarget(u)}
              className={`p-1 rounded transition-colors ${
                isLocked
                  ? "text-emerald-600 hover:bg-emerald-50"
                  : "text-amber-600 hover:bg-amber-50"
              }`}
              title={isLocked ? "Unlock User" : "Lock User"}
            >
              {isLocked ? <Unlock className="w-3.5 h-3.5" /> : <Lock className="w-3.5 h-3.5" />}
            </button>
          </div>
        );
      },
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.USER_MANAGEMENT}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<Users className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "Users"]}
          pageTitle="User Management"
          description="Create and maintain user accounts, credentials, and lockout statuses"
          onRefresh={() => void fetchUsers(page, pageSize, debouncedSearch, statusFilter)}
          isRefreshing={loading}
          actions={
            <PrimaryButton size="xs" onClick={openCreateModal}>
              <UserPlus />
              <span>Add User</span>
            </PrimaryButton>
          }
        />


        {/* Search & Filter Toolbar */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          onSearchSubmit={() => {
            setPage(1);
            setDebouncedSearch(searchTerm.trim());
            void fetchUsers(1, pageSize, searchTerm.trim(), statusFilter);
          }}
          searchPlaceholder="Search by ID, username, name, email, NIC..."
          count={{ current: filteredUsers.length, total: totalCount }}
          countLabel="users"
          filters={
            <>
              <PrimaryButton
                type="button"
                size="sm"
                onClick={() => setSearchModalOpen(true)}
              >
                <Search className="w-3.5 h-3.5 mr-1" />
                <span>Search</span>
              </PrimaryButton>
              {(searchTerm.trim() || debouncedSearch.trim()) && (
                <SecondaryButton
                  type="button"
                  size="sm"
                  onClick={() => {
                    setSearchTerm("");
                    setDebouncedSearch("");
                    setPage(1);
                    void fetchUsers(1, pageSize, "", statusFilter);
                  }}
                  disabled={loading}
                >
                  Clear
                </SecondaryButton>
              )}
              <select
                value={statusFilter}
                onChange={(e) => {
                  setStatusFilter(e.target.value);
                  setPage(1);
                }}
                className="h-8 px-2 text-xs bg-white text-slate-700 border border-slate-200 rounded-md outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Status</option>
                <option value="ACTIVE">Active</option>
                <option value="LOCKED">Locked</option>
              </select>
            </>
          }
        />

        {/* Users Data Table */}
        <DataTable
          columns={columns}
          data={filteredUsers}
          rowKey={(u, i) => (u.LoginID != null ? `user-${u.LoginID}` : u.UserName ? `user-${u.UserName}` : `user-idx-${i}`)}
          isLoading={loading}
          emptyTitle="No users found"
          emptyDescription="Try adjusting your search query or status filter."
        />

        {/* {!loading && totalCount > pageSize && (
          <p className="text-[11px] text-slate-500 px-1">
            Showing top {pageSize} matching users. Use search to find others.
          </p>
        )} */}

        <RecordSearchDialog<UserItem>
          open={searchModalOpen}
          onOpenChange={setSearchModalOpen}
          title="User Search"
          subtitle="Search and select a user by ID, username, name, NIC, or email"
          placeholder="Search by username, employee ID, name, NIC, email, or contact..."
          readyDescription="Enter a username, employee ID, name, NIC, or email to start searching."
          itemLabel="users"
          initialQuery={searchTerm.trim()}
          onSearch={async (q) => {
            const baseUrl = await getApiBaseUrl();
            const res = await fetch(`${baseUrl}/api/Admin/getUserList`, {
              method: "POST",
              headers: { "Content-Type": "application/json" },
              credentials: "include",
              body: JSON.stringify({
                searchTerm: q,
                pageNumber: 1,
                pageSize: 10,
              }),
            });
            const data = await res.json();
            if (res.ok && data && Array.isArray(data.items)) {
              return {
                items: data.items,
                totalCount: typeof data.totalCount === "number" ? data.totalCount : data.items.length,
              };
            }
            if (res.ok && Array.isArray(data)) {
              return { items: data.slice(0, 10), totalCount: data.length };
            }
            return { items: [], totalCount: 0 };
          }}
          getKey={(u, idx) => u.LoginID || u.UserName || `user-search-${idx}`}
          getTitle={(u) => u.DisplayName || u.FullName || u.UserName}
          getCode={(u) => `@${u.UserName}`}
          getSubtitle={(u) => [u.Email, u.NIC, u.ContactNumber].filter(Boolean).join(" • ") || "No contact details"}
          getStatus={(u) => {
            const isLocked = Boolean(u.IsLockedOut) || Boolean(u.IsLockedPermanently);
            return { status: isLocked ? "danger" : "success", label: isLocked ? "Locked" : "Active" };
          }}
          onSelect={(u) => {
            setSearchTerm(u.UserName || "");
            setDebouncedSearch(u.UserName || "");
            setPage(1);
            setInquiryUser(u);
          }}
          secondaryActionLabel="Edit"
          onSecondaryAction={(u) => {
            setSearchTerm(u.UserName || "");
            setDebouncedSearch(u.UserName || "");
            setPage(1);
            openEditModal(u);
          }}
        />

        {/* Shows the complete details of the selected record. */}
        <DetailsDialog
          open={Boolean(inquiryUser)}
          onOpenChange={(open) => !open && setInquiryUser(null)}
          title="User Inquiry"
          description={inquiryUser ? `@${inquiryUser.UserName}` : undefined}
          maxWidth="max-w-2xl"
          actions={
            inquiryUser ? (
              <button
                type="button"
                onClick={() => {
                  const user = inquiryUser;
                  setInquiryUser(null);
                  openEditModal(user);
                }}
                className="h-8 px-3 inline-flex items-center gap-1.5 rounded-md bg-blue-600 text-white text-xs font-semibold hover:bg-blue-700"
              >
                <Edit2 className="w-3.5 h-3.5" /> Edit User
              </button>
            ) : null
          }
        >
          {inquiryUser && (
            <div className="space-y-4">
              <div className="flex items-center gap-3 p-3 rounded-lg border border-slate-200 bg-slate-50/70">
                <div className="w-10 h-10 rounded-full bg-blue-600 flex items-center justify-center text-white text-sm font-bold shrink-0">
                  {getInitials(inquiryUser.FullName || inquiryUser.UserName)}
                </div>
                <div className="min-w-0 flex-1">
                  <p className="text-sm font-semibold text-slate-900 truncate">
                    {inquiryUser.TitleDescription ? `${inquiryUser.TitleDescription} ` : ""}{inquiryUser.FullName || inquiryUser.UserName}
                  </p>
                  <p className="text-[11px] text-slate-500">@{inquiryUser.UserName}{inquiryUser.DisplayName ? ` · ${inquiryUser.DisplayName}` : ""}</p>
                </div>
                <StatusBadge
                  status={inquiryUser.IsLockedOut || inquiryUser.IsLockedPermanently ? "Locked" : "Active"}
                  label={inquiryUser.IsLockedOut || inquiryUser.IsLockedPermanently ? "Locked" : "Active"}
                />
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-x-6 gap-y-3">
                {[
                  // ["Login ID", inquiryUser.LoginID],
                  ["Username", inquiryUser.UserName],
                  ["Full Name", inquiryUser.FullName],
                  ["Display Name", inquiryUser.DisplayName],
                  ["Title", inquiryUser.TitleDescription],
                  ["NIC", inquiryUser.NIC],
                  ["Email", inquiryUser.Email],
                  ["Contact Number", inquiryUser.ContactNumber],
                  ["Password Changed", inquiryUser.isPwdChanged ? "Yes" : "No"],
                  ["Last Password Change", inquiryUser.LastPasswordChangedDate ? formatDisplayDateTime(inquiryUser.LastPasswordChangedDate) : null],
                  ["Permanent Lock", inquiryUser.IsLockedPermanently ? "Yes" : "No"],
                  ["Permanent Lock Date", inquiryUser.PermanentlyLockedDate ? formatDisplayDateTime(inquiryUser.PermanentlyLockedDate) : null],
                  ["Created Date", inquiryUser.CreatedDate || inquiryUser.CreatedAt ? formatDisplayDateTime(inquiryUser.CreatedDate || inquiryUser.CreatedAt) : null],
                ].map(([label, value]) => (
                  <div key={label as string} className="border-b border-slate-100 pb-2">
                    <p className="text-[10px] uppercase tracking-wide text-slate-400 font-semibold">{label}</p>
                    <p className="text-xs text-slate-800 mt-0.5 break-words">{value || "—"}</p>
                  </div>
                ))}
              </div>
            </div>
          )}
        </DetailsDialog>

        {/* Add / Edit User Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={modalMode === "I" ? "Create New User" : `Edit User: ${form.userName}`}
          description={
            modalMode === "I"
              ? "Provide account details and credentials for the new user."
              : "Update profile information or reset password."
          }
          onSubmit={handleSave}
          isSubmitting={saving}
          submitLabel={modalMode === "I" ? "Create User" : "Update User"}
        >
          <div className="space-y-3">
            {modalMode === "I" && (
              <FormField
                label="Employee Profile (Optional)"
                description="Selecting an unlinked employee pre-fills their Login Username from their EPF Number when available. For employees without an EPF Number, enter a fallback username (e.g. Employee Number or email)."
              >
                <select
                  value={selectedEmployeeId}
                  onChange={(e) => {
                    const idStr = e.target.value;
                    setSelectedEmployeeId(idStr);
                    const emp = unlinkedEmployees.find((x) => String(x.EmployeeID) === idStr);
                    if (emp) {
                      setCreateEmployeeProfile(false);
                      setForm((prev) => ({
                        ...prev,
                        userName: emp.EPFNumber ? String(emp.EPFNumber).trim() : prev.userName,
                        fullName: prev.fullName || emp.DisplayName || "",
                        displayName: prev.displayName || emp.DisplayName || "",
                        nic: prev.nic || emp.NIC || "",
                        email: prev.email || emp.Email || "",
                        contactNumber: prev.contactNumber || emp.ContactNumber || "",
                      }));
                    }
                  }}
                  className="w-full h-8 px-2 text-xs bg-white text-slate-800 border border-slate-300 rounded-md outline-none focus:border-blue-500"
                >
                  <option value="">-- Independent user or create new employee below --</option>
                  {unlinkedEmployees.map((emp) => (
                    <option key={emp.EmployeeID} value={String(emp.EmployeeID)}>
                      {emp.EmployeeNumber} — {emp.DisplayName}{emp.EPFNumber ? ` (EPF: ${emp.EPFNumber})` : " (No EPF yet)"}
                    </option>
                  ))}
                </select>
                {selectedEmployeeId && (() => {
                  const sel = unlinkedEmployees.find((x) => String(x.EmployeeID) === selectedEmployeeId);
                  if (sel?.EPFNumber && form.userName.trim() && sel.EPFNumber.trim().toUpperCase() !== form.userName.trim().toUpperCase()) {
                    return (
                      <p className="mt-1 text-[11px] text-amber-700 bg-amber-50 border border-amber-200 rounded px-2 py-1">
                        Notice: Employee {sel.EmployeeNumber} has EPF Number <strong>{sel.EPFNumber}</strong>, which differs from username <strong>{form.userName}</strong>. Neither value will be silently overwritten.
                      </p>
                    );
                  }
                  return null;
                })()}
                {!selectedEmployeeId && (
                  <div className="mt-2 p-2.5 bg-slate-50 border border-slate-200 rounded-md space-y-2">
                    <label className="flex items-center gap-2 cursor-pointer text-xs font-medium text-slate-700">
                      <input
                        type="checkbox"
                        checked={createEmployeeProfile}
                        onChange={(e) => {
                          const checked = e.target.checked;
                          setCreateEmployeeProfile(checked);
                          if (checked && !newEmployeeEpf && /^\d/.test(form.userName.trim())) {
                            setNewEmployeeEpf(form.userName.trim().toUpperCase());
                          }
                        }}
                        className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                      />
                      <span>Also create a new Employee Profile (auto-generates Employee Number)</span>
                    </label>
                    {createEmployeeProfile && (
                      <FormField
                        label="EPF Number for New Employee (Optional)"
                        description="Prefilled from Login Username if EPF-style, leave blank if not yet assigned."
                      >
                        <TextInput
                          placeholder="e.g. EPF-00123 or 0011"
                          value={newEmployeeEpf}
                          onChange={(e) => setNewEmployeeEpf(e.target.value.toUpperCase())}
                          className="uppercase font-mono"
                        />
                      </FormField>
                    )}
                  </div>
                )}
              </FormField>
            )}

            <div className="grid grid-cols-3 gap-2.5">
              <FormField label="Title">
                <select
                  value={form.userTitle}
                  onChange={(e) => setForm({ ...form, userTitle: Number(e.target.value) })}
                  className="w-full h-8 px-2 text-xs bg-white text-slate-800 border border-slate-300 rounded-md outline-none focus:border-blue-500"
                >
                  {titles.map((t, idx) => (
                    <option key={`title-${t.TitleID || idx}`} value={t.TitleID}>
                      {t.TitleDescription}
                    </option>
                  ))}
                </select>
              </FormField>

              <div className="col-span-2">
                <FormField
                  label="Login Username (Default: EPF Number)"
                  description={
                    modalMode === "U"
                      ? "Existing login usernames are locked to preserve account security and audit history."
                      : "Defaults to the employee's EPF Number when assigned, or use their Employee Number or email if none exists yet."
                  }
                  required
                >
                  <TextInput
                    required
                    disabled={modalMode === "U"}
                    placeholder="e.g. EPF-00123 or 0011"
                    value={form.userName}
                    onChange={(e) => setForm({ ...form, userName: e.target.value })}
                  />
                </FormField>
              </div>
            </div>

            <FormField label="Full Name">
              <TextInput
                placeholder="e.g. Saman Fernando"
                value={form.fullName}
                onChange={(e) => setForm({ ...form, fullName: e.target.value })}
              />
            </FormField>

            <div className="grid grid-cols-2 gap-2.5">
              <FormField label="NIC (Sri Lankan)">
                <TextInput
                  placeholder="e.g. 199512345678 or 951234567V"
                  value={form.nic}
                  onChange={(e) => setForm({ ...form, nic: e.target.value })}
                />
                {(() => {
                  const raw = form.nic.trim();
                  if (!raw) return null;
                  const parsed = parseSriLankanNic(raw);
                  if (parsed.valid) {
                    return (
                      <p className="mt-1 text-[11px] font-medium text-emerald-700">
                        ✓ Derived ({parsed.format}): DOB {parsed.dateOfBirth} · {parsed.gender}
                      </p>
                    );
                  }
                  if (raw.length >= 10) {
                    return (
                      <p className="mt-1 text-[11px] font-medium text-amber-700">
                        {parsed.error}
                      </p>
                    );
                  }
                  return null;
                })()}
              </FormField>

              <FormField label="Contact No.">
                <TextInput
                  placeholder="07xxxxxxxx"
                  value={form.contactNumber}
                  onChange={(e) => setForm({ ...form, contactNumber: e.target.value })}
                />
              </FormField>
            </div>

            <FormField label="Email">
              <TextInput
                type="email"
                placeholder="user@example.com"
                value={form.email}
                onChange={(e) => setForm({ ...form, email: e.target.value })}
              />
            </FormField>

            <FormField
              label={modalMode === "I" ? "Password" : "New Password (leave blank to keep current)"}
              required={modalMode === "I"}
            >
              <div className="relative">
                <TextInput
                  type={showPassword ? "text" : "password"}
                  required={modalMode === "I"}
                  placeholder="Password (Argon2 hashed)"
                  value={form.password}
                  onChange={(e) => setForm({ ...form, password: e.target.value })}
                  className="pr-8"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword(!showPassword)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600 p-0.5"
                >
                  {showPassword ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                </button>
              </div>
            </FormField>

            <div className="flex items-center gap-2 pt-1">
              <input
                type="checkbox"
                id="modalLock"
                checked={form.isLockedOut}
                onChange={(e) => setForm({ ...form, isLockedOut: e.target.checked })}
                className="w-3.5 h-3.5 rounded border-slate-300 text-blue-600 focus:ring-blue-500"
              />
              <label htmlFor="modalLock" className="text-xs text-slate-700 font-medium select-none cursor-pointer">
                Account is locked out
              </label>
            </div>
          </div>
        </FormDialog>

        {/* Lock / Unlock Confirmation Dialog */}
        <ConfirmDialog
          open={Boolean(lockTarget)}
          onOpenChange={(open) => !open && setLockTarget(null)}
          title={lockTarget?.IsLockedOut ? "Unlock Account" : "Lock Account"}
          message={
            lockTarget?.IsLockedOut
              ? `Are you sure you want to unlock user "${lockTarget?.UserName}"? They will regain access to the system.`
              : `Are you sure you want to lock user "${lockTarget?.UserName}"? They will not be able to log in until unlocked.`
          }
          confirmLabel={lockTarget?.IsLockedOut ? "Confirm Unlock" : "Confirm Lock"}
          variant={lockTarget?.IsLockedOut ? "warning" : "danger"}
          isLoading={isLocking}
          onConfirm={handleToggleLock}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

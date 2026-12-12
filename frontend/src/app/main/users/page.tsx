/* eslint-disable @typescript-eslint/no-explicit-any */
"use client";
// Renders the users page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  Users,
  UserPlus,
  Lock,
  Unlock,
  Edit2,
  Eye,
  EyeOff,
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
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import { normalizeApiError } from "@/utils/error";
import { parseSriLankanNic } from "@/utils/sriLankanNic";
import { formatDisplayDate, formatDisplayDateTime } from "@/utils/datetime";
import { PrimaryButton } from "@/components/ui/button";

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
  const [statusFilter, setStatusFilter] = useState("ALL");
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

  // Loads the data needed for fetch users.
  const fetchUsers = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiBaseUrl()}/api/Admin/getUserList`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          loginID: null,
          userName: null,
          isLockedOut: null,
        }),
      });

      if (res.ok) {
        const data = await res.json();
        const rawList: UserItem[] = Array.isArray(data) ? data : [];
        const unique = Array.from(new Map(rawList.map((item) => [item.LoginID, item])).values());
        setUsers(unique);
      } else {
        const err = await res.json();
        setMessage({ text: normalizeApiError(err, "Failed to load users."), type: "error" });
      }
    } catch (err) {
      setMessage({ text: normalizeApiError(err, "Failed to connect to backend API."), type: "error" });
    } finally {
      setLoading(false);
    }
  };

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
      void fetchUsers();
      void fetchTitles();
    }, 0);
    return () => window.clearTimeout(timer);
  }, []);

  // Filtered users
  const filteredUsers = useMemo(() => {
    return users.filter((u) => {
      const term = searchTerm.toLowerCase();
      const matchesSearch =
        !term ||
        u.UserName?.toLowerCase().includes(term) ||
        u.FullName?.toLowerCase().includes(term) ||
        u.Email?.toLowerCase().includes(term) ||
        u.NIC?.toLowerCase().includes(term);

      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "LOCKED" && (u.IsLockedOut || u.IsLockedPermanently)) ||
        (statusFilter === "ACTIVE" && !u.IsLockedOut && !u.IsLockedPermanently);

      return matchesSearch && matchesStatus;
    });
  }, [users, searchTerm, statusFilter]);

  // Opens the create modal and prepares its data.
  const openCreateModal = () => {
    setModalMode("I");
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
        setMessage({ text: data.message || "User saved successfully!", type: "success" });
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
    <AuthGuardAccess requiredPermission={ACCESS_ID.USER_MANAGEMENT}>
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<Users className="w-4 h-4" />}
          breadcrumbs={["Users & Access", "Users"]}
          pageTitle="User Management"
          description="Create and maintain user accounts, credentials, and lockout statuses"
          onRefresh={fetchUsers}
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
          searchPlaceholder="Search by username, full name, email, NIC..."
          count={{ current: filteredUsers.length, total: users.length }}
          countLabel="users"
          filters={
            <select
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              className="h-8 px-2 text-xs bg-white text-slate-700 border border-slate-200 rounded-md outline-none focus:border-blue-500 cursor-pointer"
            >
              <option value="ALL">All Status</option>
              <option value="ACTIVE">Active</option>
              <option value="LOCKED">Locked</option>
            </select>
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

        {/* Shows account, identity, contact, password, and lock details in read-only form. */}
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
                <FormField label="Username / EPF" required>
                  <TextInput
                    required
                    disabled={modalMode === "U"}
                    placeholder="e.g. 0011"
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

"use client";
// Renders the employees page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback } from "react";
import {
  Users,
  Plus,
  Edit2,
  Building2,
  Briefcase,
  UserCheck,
  Mail,
  Phone,
  Power,
  FileText,
  Upload,
  Download,
  Archive,
  Loader2,
  Eye,
  Search,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import { getAuthHeaders } from "@/utils/auth";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { EmployeeLookupField, EmployeeLookupItem } from "@/components/lookup";
import PageShell from "@/components/layout/PageShell";
import PageToolbar from "@/components/layout/PageToolbar";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import FormDialog from "@/components/dialogs/FormDialog";
import ConfirmDialog from "@/components/dialogs/ConfirmDialog";
import DetailsDialog from "@/components/dialogs/DetailsDialog";
import RecordSearchDialog, { rankSearchMatches } from "@/components/dialogs/RecordSearchDialog";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import FormField from "@/components/forms/FormField";
import TextInput from "@/components/forms/TextInput";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import { parseSriLankanNic } from "@/utils/sriLankanNic";
import { formatDisplayDate, formatDisplayDateTime } from "@/utils/datetime";

export interface Employee {
  EmployeeID: number;
  EmployeeNumber: string;
  LoginID?: string | null;
  UserName?: string | null;
  FirstName: string;
  LastName?: string | null;
  DisplayName?: string | null;
  FullName?: string | null;
  NIC?: string | null;
  DateOfBirth?: string | null;
  Gender?: string | null;
  Email?: string | null;
  ContactNumber?: string | null;
  Address?: string | null;
  DepartmentID?: number | null;
  DepartmentName?: string | null;
  DepartmentCode?: string | null;
  DesignationID?: number | null;
  DesignationName?: string | null;
  ManagerEmployeeID?: number | null;
  ManagerEmployeeNumber?: string | null;
  ManagerName?: string | null;
  EmploymentType?: string | null;
  HireDate?: string | null;
  EmploymentStatus: string;
  IsActive: boolean | number;
  EPFNumber?: string | null;
  ETFNumber?: string | null;
  IsEpfApplicable?: boolean | number;
  IsEtfApplicable?: boolean | number;
  CreatedDate?: string;
  CreatedBy?: string;
  UpdatedDate?: string;
  UpdatedBy?: string;
}

export interface EmployeeFormData {
  action: "I" | "U";
  employeeId?: number | null;
  employeeNumber: string;
  loginId?: string | null;
  firstName: string;
  lastName?: string;
  displayName?: string;
  nic?: string;
  dateOfBirth?: string;
  gender?: string;
  email?: string;
  contactNumber?: string;
  address?: string;
  departmentId?: number | null;
  departmentName?: string | null;
  designationId?: number | null;
  designationName?: string | null;
  managerEmployeeId?: number | null;
  employmentType?: string;
  hireDate?: string;
  employmentStatus?: string;
  isActive: boolean;
  epfNumber?: string;
  etfNumber?: string;
  isEpfApplicable?: boolean;
  isEtfApplicable?: boolean;
}

interface EmployeeDocument {
  employeeDocumentID: number;
  employeeID: number;
  documentType: string;
  originalFileName: string;
  contentType: string;
  fileSize: number;
  notes?: string | null;
  uploadedBy?: string | null;
  uploadedDate: string;
}

interface DocumentPreview {
  document: EmployeeDocument;
  url: string;
}

// Converts data through normalize employee document into the expected format.
function normalizeEmployeeDocument(
  raw: Record<string, unknown>,
): EmployeeDocument {
  return {
    employeeDocumentID: Number(
      raw.EmployeeDocumentID ?? raw.employeeDocumentID ?? 0,
    ),
    employeeID: Number(raw.EmployeeID ?? raw.employeeID ?? 0),
    documentType: String(raw.DocumentType ?? raw.documentType ?? "OTHER"),
    originalFileName: String(
      raw.OriginalFileName ?? raw.originalFileName ?? "document",
    ),
    contentType: String(
      raw.ContentType ?? raw.contentType ?? "application/octet-stream",
    ),
    fileSize: Number(raw.FileSize ?? raw.fileSize ?? 0),
    notes: (raw.Notes ?? raw.notes ?? null) as string | null,
    uploadedBy: (raw.UploadedBy ?? raw.uploadedBy ?? null) as string | null,
    uploadedDate: String(raw.UploadedDate ?? raw.uploadedDate ?? ""),
  };
}

// Converts a document size in bytes into a short KB or MB label for display.
function formatFileSize(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return "0 KB";
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

// Checks whether the guid meets the required conditions.
function isGuid(str: string | null | undefined): boolean {
  if (!str) return false;
  return /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/.test(
    str.trim(),
  );
}

// Converts data through normalize employee into the expected format.
function normalizeEmployee(raw: Record<string, unknown>): Employee {
  const empId = Number(
    raw.EmployeeID ?? raw.employeeID ?? raw.EmployeeId ?? raw.employeeId ?? 0,
  );
  const deptId =
    raw.DepartmentID !== undefined && raw.DepartmentID !== null
      ? Number(raw.DepartmentID)
      : raw.departmentID !== undefined && raw.departmentID !== null
        ? Number(raw.departmentID)
        : raw.DepartmentId !== undefined && raw.DepartmentId !== null
          ? Number(raw.DepartmentId)
          : raw.departmentId !== undefined && raw.departmentId !== null
            ? Number(raw.departmentId)
            : null;

  const desigId =
    raw.DesignationID !== undefined && raw.DesignationID !== null
      ? Number(raw.DesignationID)
      : raw.designationID !== undefined && raw.designationID !== null
        ? Number(raw.designationID)
        : raw.DesignationId !== undefined && raw.DesignationId !== null
          ? Number(raw.DesignationId)
          : raw.designationId !== undefined && raw.designationId !== null
            ? Number(raw.designationId)
            : null;

  const mgrId =
    raw.ManagerEmployeeID !== undefined && raw.ManagerEmployeeID !== null
      ? Number(raw.ManagerEmployeeID)
      : raw.managerEmployeeID !== undefined && raw.managerEmployeeID !== null
        ? Number(raw.managerEmployeeID)
        : raw.ManagerEmployeeId !== undefined && raw.ManagerEmployeeId !== null
          ? Number(raw.ManagerEmployeeId)
          : raw.managerEmployeeId !== undefined &&
              raw.managerEmployeeId !== null
            ? Number(raw.managerEmployeeId)
            : null;

  const firstName = String(raw.FirstName ?? raw.firstName ?? "");
  const lastName =
    raw.LastName != null
      ? String(raw.LastName)
      : raw.lastName != null
        ? String(raw.lastName)
        : "";
  const displayName =
    raw.DisplayName != null
      ? String(raw.DisplayName)
      : raw.displayName != null
        ? String(raw.displayName)
        : `${firstName} ${lastName}`.trim();

  return {
    EmployeeID: empId,
    EmployeeNumber: String(raw.EmployeeNumber ?? raw.employeeNumber ?? ""),
    LoginID: (raw.LoginID ??
      raw.loginID ??
      raw.LoginId ??
      raw.loginId ??
      null) as string | null,
    UserName: (raw.UserName ??
      raw.userName ??
      raw.Username ??
      raw.username ??
      null) as string | null,
    FirstName: firstName,
    LastName: lastName,
    DisplayName: displayName,
    FullName: (raw.FullName ?? raw.fullName ?? displayName) as string,
    NIC: (raw.NIC ?? raw.nic ?? null) as string | null,
    DateOfBirth: (raw.DateOfBirth ?? raw.dateOfBirth ?? null) as string | null,
    Gender: (raw.Gender ?? raw.gender ?? null) as string | null,
    Email: (raw.Email ?? raw.email ?? null) as string | null,
    ContactNumber: (raw.ContactNumber ?? raw.contactNumber ?? null) as
      | string
      | null,
    Address: (raw.Address ?? raw.address ?? null) as string | null,
    DepartmentID: deptId,
    DepartmentName: (raw.DepartmentName ?? raw.departmentName ?? null) as
      | string
      | null,
    DepartmentCode: (raw.DepartmentCode ?? raw.departmentCode ?? null) as
      | string
      | null,
    DesignationID: desigId,
    DesignationName: (raw.DesignationName ?? raw.designationName ?? null) as
      | string
      | null,
    ManagerEmployeeID: mgrId,
    ManagerEmployeeNumber: (raw.ManagerEmployeeNumber ??
      raw.managerEmployeeNumber ??
      null) as string | null,
    ManagerName: (raw.ManagerName ?? raw.managerName ?? null) as string | null,
    EmploymentType: String(
      raw.EmploymentType ?? raw.employmentType ?? "Full-Time",
    ),
    HireDate: (raw.HireDate ?? raw.hireDate ?? null) as string | null,
    EmploymentStatus: String(
      raw.EmploymentStatus ?? raw.employmentStatus ?? "Active",
    ),
    IsActive: Boolean(raw.IsActive ?? raw.isActive ?? true),
    EPFNumber: (raw.EPFNumber ?? raw.epfNumber ?? null) as string | null,
    ETFNumber: (raw.ETFNumber ?? raw.etfNumber ?? null) as string | null,
    IsEpfApplicable: Boolean(raw.IsEpfApplicable ?? raw.isEpfApplicable ?? true),
    IsEtfApplicable: Boolean(raw.IsEtfApplicable ?? raw.isEtfApplicable ?? true),
    CreatedDate: (raw.CreatedDate ?? raw.createdDate ?? undefined) as
      | string
      | undefined,
    CreatedBy: (raw.CreatedBy ?? raw.createdBy ?? undefined) as
      | string
      | undefined,
    UpdatedDate: (raw.UpdatedDate ?? raw.updatedDate ?? undefined) as
      | string
      | undefined,
    UpdatedBy: (raw.UpdatedBy ?? raw.updatedBy ?? undefined) as
      | string
      | undefined,
  };
}

export interface AvailableUser {
  LoginID: string;
  UserName: string;
  FullName?: string | null;
  DisplayName?: string | null;
  Email?: string | null;
  ContactNumber?: string | null;
  NIC?: string | null;
}

export interface DepartmentLookup {
  DepartmentID: number;
  DepartmentCode: string;
  DepartmentName: string;
  IsActive: boolean | number;
}

export interface DesignationLookup {
  DesignationID: number;
  DesignationCode: string;
  DesignationName: string;
  DepartmentID?: number | null;
  DepartmentName?: string | null;
  JobLevel?: number;
  DisplayName?: string;
  IsActive?: boolean | number;
}

// Converts data through normalize designation lookup into the expected format.
function normalizeDesignationLookup(
  raw: Record<string, unknown>,
): DesignationLookup {
  const id = Number(
    raw.DesignationID ??
      raw.designationID ??
      raw.DesignationId ??
      raw.designationId ??
      raw.Id ??
      raw.id ??
      0,
  );
  const deptId =
    raw.DepartmentID !== undefined && raw.DepartmentID !== null
      ? Number(raw.DepartmentID)
      : raw.departmentID !== undefined && raw.departmentID !== null
        ? Number(raw.departmentID)
        : raw.DepartmentId !== undefined && raw.DepartmentId !== null
          ? Number(raw.DepartmentId)
          : raw.departmentId !== undefined && raw.departmentId !== null
            ? Number(raw.departmentId)
            : null;

  const code = String(raw.DesignationCode ?? raw.designationCode ?? "");
  const name = String(
    raw.DesignationName ??
      raw.designationName ??
      raw.DesignationTitle ??
      raw.designationTitle ??
      "",
  );
  const dispName = String(
    raw.DisplayName ??
      raw.displayName ??
      (code && name ? `${code} – ${name}` : name || code || "Designation"),
  );

  return {
    DesignationID: id,
    DesignationCode: code,
    DesignationName: name,
    DepartmentID: deptId,
    DepartmentName: (raw.DepartmentName ?? raw.departmentName ?? null) as
      | string
      | null,
    DisplayName: dispName,
    IsActive: Boolean(raw.IsActive ?? raw.isActive ?? true),
  };
}

// Converts data through normalize department lookup into the expected format.
function normalizeDepartmentLookup(
  raw: Record<string, unknown>,
): DepartmentLookup {
  const id = Number(
    raw.DepartmentID ??
      raw.departmentID ??
      raw.DepartmentId ??
      raw.departmentId ??
      raw.value ??
      raw.Id ??
      raw.id ??
      0,
  );
  return {
    DepartmentID: id,
    DepartmentCode: String(
      raw.DepartmentCode ?? raw.departmentCode ?? raw.description ?? "",
    ),
    DepartmentName: String(
      raw.DepartmentName ?? raw.departmentName ?? raw.label ?? "Department",
    ),
    IsActive: Boolean(raw.IsActive ?? raw.isActive ?? true),
  };
}

// Converts data through normalize available user into the expected format.
function normalizeAvailableUser(raw: Record<string, unknown>): AvailableUser {
  return {
    LoginID: String(
      raw.LoginID ?? raw.loginID ?? raw.LoginId ?? raw.loginId ?? "",
    ),
    UserName: String(
      raw.UserName ?? raw.userName ?? raw.Username ?? raw.username ?? "",
    ),
    FullName: (raw.FullName ??
      raw.fullName ??
      raw.DisplayName ??
      raw.displayName ??
      null) as string | null,
    DisplayName: (raw.DisplayName ?? raw.displayName ?? null) as string | null,
    Email: (raw.Email ?? raw.email ?? null) as string | null,
    ContactNumber: (raw.ContactNumber ?? raw.contactNumber ?? null) as
      | string
      | null,
    NIC: (raw.NIC ?? raw.nic ?? null) as string | null,
  };
}

// Renders the employee management page interface and coordinates its data and user interactions.
export default function EmployeeManagementPage() {
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [availableUsers, setAvailableUsers] = useState<AvailableUser[]>([]);
  const [departments, setDepartments] = useState<DepartmentLookup[]>([]);
  const [designations, setDesignations] = useState<DesignationLookup[]>([]);
  const toast = useAppToast();
  const [loading, setLoading] = useState<boolean>(true);
  const [searchTerm, setSearchTerm] = useState<string>("");
  const [searchModalOpen, setSearchModalOpen] = useState<boolean>(false);
  const [statusFilter, setStatusFilter] = useState<string>("ALL");
  const [departmentFilter, setDepartmentFilter] = useState<string>("ALL");

  const setMessage = useCallback((msg: { text: string; type: "success" | "error" | "warning" } | null) => {
    if (!msg) return;
    if (msg.type === "success") {
      toast.success(msg.text);
    } else if (msg.type === "warning") {
      toast.warning(msg.text);
    } else {
      toast.error(msg.text);
    }
  }, [toast]);

  // Form modal state
  const [isModalOpen, setIsModalOpen] = useState<boolean>(false);
  const [saving, setSaving] = useState<boolean>(false);
  const [formData, setFormData] = useState<EmployeeFormData>({
    action: "I",
    employeeId: null,
    employeeNumber: "",
    loginId: null,
    firstName: "",
    lastName: "",
    displayName: "",
    nic: "",
    dateOfBirth: "",
    gender: "",
    email: "",
    contactNumber: "",
    address: "",
    departmentId: null,
    designationId: null,
    managerEmployeeId: null,
    employmentType: "Full-Time",
    hireDate: new Date().toISOString().split("T")[0],
    employmentStatus: "Active",
    isActive: true,
    epfNumber: "",
    etfNumber: "",
    isEpfApplicable: true,
    isEtfApplicable: true,
  });

  // Deactivation confirmation modal state
  const [deactivateTarget, setDeactivateTarget] = useState<Employee | null>(
    null,
  );
  const [updatingStatus, setUpdatingStatus] = useState<boolean>(false);
  const [selectedManager, setSelectedManager] =
    useState<EmployeeLookupItem | null>(null);
  const [employeeDocuments, setEmployeeDocuments] = useState<
    EmployeeDocument[]
  >([]);
  const [documentsLoading, setDocumentsLoading] = useState(false);
  const [documentUploading, setDocumentUploading] = useState(false);
  const [documentType, setDocumentType] = useState("NIC");
  const [documentNotes, setDocumentNotes] = useState("");
  const [documentFile, setDocumentFile] = useState<File | null>(null);
  const [inquiryEmployee, setInquiryEmployee] = useState<Employee | null>(null);
  const [documentPreview, setDocumentPreview] =
    useState<DocumentPreview | null>(null);
  const [documentPreviewLoading, setDocumentPreviewLoading] = useState<
    number | null
  >(null);
  const [employeesWithDocuments, setEmployeesWithDocuments] = useState<
    Set<number>
  >(new Set());

  useEffect(() => {
    return () => {
      if (documentPreview?.url) URL.revokeObjectURL(documentPreview.url);
    };
  }, [documentPreview]);

  const departmentOptions: SearchableSelectOption[] = useMemo(() => {
    const list: SearchableSelectOption[] = departments.map((d) => ({
      value: String(d.DepartmentID),
      label: d.DepartmentName,
      description: d.DepartmentCode,
      keywords: [d.DepartmentCode, d.DepartmentName],
    }));

    if (
      formData.departmentId != null &&
      Number(formData.departmentId) > 0 &&
      !list.some((opt) => opt.value === String(formData.departmentId))
    ) {
      list.unshift({
        value: String(formData.departmentId),
        label:
          formData.departmentName || `Department #${formData.departmentId}`,
        description: "Assigned",
      });
    }

    return list;
  }, [departments, formData.departmentId, formData.departmentName]);

  const designationOptions: SearchableSelectOption[] = useMemo(() => {
    const filtered = designations.filter((des) => {
      if (!formData.departmentId) return true;
      if (des.DepartmentID === null || des.DepartmentID === undefined)
        return true;
      return Number(des.DepartmentID) === Number(formData.departmentId);
    });

    const list: SearchableSelectOption[] = filtered.map((des) => ({
      value: String(des.DesignationID),
      label:
        des.DisplayName ||
        (des.DesignationCode && des.DesignationName
          ? `${des.DesignationCode} – ${des.DesignationName}`
          : des.DesignationName || `Designation #${des.DesignationID}`),
      description:
        des.DepartmentID === null || des.DepartmentID === undefined
          ? "Global"
          : des.DepartmentName || undefined,
    }));

    if (
      formData.designationId != null &&
      Number(formData.designationId) > 0 &&
      !list.some((opt) => opt.value === String(formData.designationId))
    ) {
      list.unshift({
        value: String(formData.designationId),
        label:
          formData.designationName || `Designation #${formData.designationId}`,
        description: "Assigned",
      });
    }

    return list;
  }, [
    designations,
    formData.departmentId,
    formData.designationId,
    formData.designationName,
  ]);

  const departmentFilterOptions: SearchableSelectOption[] = useMemo(() => {
    return [{ value: "ALL", label: "All Departments" }, ...departmentOptions];
  }, [departmentOptions]);

  const availableUserOptions: SearchableSelectOption[] = useMemo(
    () =>
      availableUsers.map((user) => ({
        value: user.LoginID,
        label:
          user.DisplayName || user.FullName || user.UserName || "Unnamed user",
        description:
          user.Email ||
          (user.UserName ? `@${user.UserName}` : "Available system user"),
        keywords: [
          user.UserName,
          user.FullName || "",
          user.DisplayName || "",
          user.Email || "",
        ],
      })),
    [availableUsers],
  );

  // Fetch employee list
  const fetchEmployees = async () => {
    setLoading(true);
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/GetEmployeeList`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          credentials: "include",
          body: JSON.stringify({
            departmentId: null,
            designationId: null,
            searchTerm: null,
            isActive: null,
          }),
        },
      );

      if (res.ok) {
        const data = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(data)
          ? data
          : data.employees || [];
        setEmployees(rawList.map(normalizeEmployee));
      } else {
        const err = await res.json();
        setMessage({
          text: normalizeApiError(err, "Failed to load employee directory."),
          type: "error",
        });
      }
    } catch (err) {
      setMessage({
        text: normalizeApiError(err, "Network connection error."),
        type: "error",
      });
    } finally {
      setLoading(false);
    }
  };

  // Loads all document counts at once so icons appear only for employees with documents.
  const fetchEmployeeDocumentCounts = async () => {
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/document-counts`,
        {
          headers: getAuthHeaders(),
          credentials: "include",
        },
      );
      if (!res.ok) {
        setEmployeesWithDocuments(new Set());
        return;
      }

      const result = await res.json();
      const rows: Record<string, unknown>[] = Array.isArray(result?.data)
        ? result.data
        : [];
      setEmployeesWithDocuments(
        new Set(
          rows
            .filter(
              (row) => Number(row.DocumentCount ?? row.documentCount ?? 0) > 0,
            )
            .map((row) => Number(row.EmployeeID ?? row.employeeID ?? 0))
            .filter((employeeId) => employeeId > 0),
        ),
      );
    } catch {
      setEmployeesWithDocuments(new Set());
    }
  };

  // Fetch departments
  const fetchDepartments = async () => {
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Department/GetActiveDepartmentLookup`,
        {
          method: "GET",
          headers: getAuthHeaders(),
          credentials: "include",
        },
      );

      if (res.ok) {
        const data = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(data)
          ? data
          : data.data && Array.isArray(data.data)
            ? data.data
            : [];
        setDepartments(rawList.map(normalizeDepartmentLookup));
      } else {
        // Resilient fallback: GetDepartmentList
        const fbRes = await fetch(
          `${getApiBaseUrl()}/api/Department/GetDepartmentList`,
          {
            method: "POST",
            headers: {
              "Content-Type": "application/json",
              ...getAuthHeaders(),
            },
            credentials: "include",
            body: JSON.stringify({ isActive: true }),
          },
        );
        if (fbRes.ok) {
          const fbData = await fbRes.json();
          const rawFb: Record<string, unknown>[] = Array.isArray(fbData)
            ? fbData
            : fbData.data || [];
          setDepartments(rawFb.map(normalizeDepartmentLookup));
          return;
        }
        const error = await res.json().catch(() => ({}));
        setMessage({
          text: normalizeApiError(error, "Failed to load active departments."),
          type: "error",
        });
      }
    } catch (error) {
      try {
        const fbRes = await fetch(
          `${getApiBaseUrl()}/api/Department/GetDepartmentList`,
          {
            method: "POST",
            headers: {
              "Content-Type": "application/json",
              ...getAuthHeaders(),
            },
            credentials: "include",
            body: JSON.stringify({ isActive: true }),
          },
        );
        if (fbRes.ok) {
          const fbData = await fbRes.json();
          const rawFb: Record<string, unknown>[] = Array.isArray(fbData)
            ? fbData
            : fbData.data || [];
          setDepartments(rawFb.map(normalizeDepartmentLookup));
          return;
        }
      } catch {
        // ignore fallback error
      }
      setMessage({
        text: normalizeApiError(error, "Failed to load active departments."),
        type: "error",
      });
    }
  };

  // Fetch designations
  const fetchDesignations = async () => {
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Designation/GetActiveDesignationLookup`,
        {
          method: "GET",
          headers: getAuthHeaders(),
          credentials: "include",
        },
      );

      if (res.ok) {
        const data = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(data)
          ? data
          : Array.isArray(data?.data)
            ? data.data
            : [];
        setDesignations(rawList.map(normalizeDesignationLookup));
      } else {
        // Resilient fallback: GetDesignationList
        const fbRes = await fetch(
          `${getApiBaseUrl()}/api/Designation/GetDesignationList`,
          {
            method: "POST",
            headers: {
              "Content-Type": "application/json",
              ...getAuthHeaders(),
            },
            credentials: "include",
            body: JSON.stringify({ isActive: true }),
          },
        );
        if (fbRes.ok) {
          const fbData = await fbRes.json();
          const rawFb: Record<string, unknown>[] = Array.isArray(fbData)
            ? fbData
            : fbData.data || [];
          setDesignations(rawFb.map(normalizeDesignationLookup));
          return;
        }
        const error = await res.json().catch(() => ({}));
        setDesignations([]);
        setMessage({
          text: normalizeApiError(error, "Failed to load active designations."),
          type: "error",
        });
      }
    } catch (error) {
      try {
        const fbRes = await fetch(
          `${getApiBaseUrl()}/api/Designation/GetDesignationList`,
          {
            method: "POST",
            headers: {
              "Content-Type": "application/json",
              ...getAuthHeaders(),
            },
            credentials: "include",
            body: JSON.stringify({ isActive: true }),
          },
        );
        if (fbRes.ok) {
          const fbData = await fbRes.json();
          const rawFb: Record<string, unknown>[] = Array.isArray(fbData)
            ? fbData
            : fbData.data || [];
          setDesignations(rawFb.map(normalizeDesignationLookup));
          return;
        }
      } catch {
        // ignore fallback error
      }
      setDesignations([]);
      setMessage({
        text: normalizeApiError(error, "Failed to load active designations."),
        type: "error",
      });
    }
  };

  // Fetch unlinked active users
  const fetchAvailableUsers = async () => {
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/GetAvailableUsersForEmployee`,
        {
          method: "GET",
          headers: getAuthHeaders(),
          credentials: "include",
        },
      );

      if (res.ok) {
        const data = await res.json();
        const rawList: Record<string, unknown>[] = Array.isArray(data)
          ? data
          : Array.isArray(data?.data)
            ? data.data
            : [];
        setAvailableUsers(rawList.map(normalizeAvailableUser));
      } else {
        const error = await res.json().catch(() => ({}));
        setMessage({
          text: normalizeApiError(
            error,
            "Failed to load users available for employee registration.",
          ),
          type: "error",
        });
      }
    } catch (error) {
      setMessage({
        text: normalizeApiError(
          error,
          "Failed to load users available for employee registration.",
        ),
        type: "error",
      });
    }
  };

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void fetchEmployees();
      void fetchDepartments();
      void fetchDesignations();
      void fetchAvailableUsers();
      void fetchEmployeeDocumentCounts();
    }, 0);
    return () => window.clearTimeout(timer);
  }, []);

  // Filtered employees
  const filteredEmployees = useMemo(() => {
    return employees.filter((emp) => {
      const term = searchTerm.toLowerCase().trim();
      const matchesSearch =
        !term ||
        emp.EmployeeNumber?.toLowerCase().includes(term) ||
        emp.FirstName?.toLowerCase().includes(term) ||
        emp.LastName?.toLowerCase().includes(term) ||
        emp.DisplayName?.toLowerCase().includes(term) ||
        emp.UserName?.toLowerCase().includes(term) ||
        emp.NIC?.toLowerCase().includes(term) ||
        emp.DepartmentName?.toLowerCase().includes(term) ||
        emp.DesignationName?.toLowerCase().includes(term);

      const isActive = emp.IsActive === true || emp.IsActive === 1;
      const matchesStatus =
        statusFilter === "ALL" ||
        (statusFilter === "ACTIVE" && isActive) ||
        (statusFilter === "INACTIVE" && !isActive);

      const matchesDept =
        departmentFilter === "ALL" ||
        (emp.DepartmentID != null &&
          String(emp.DepartmentID) === departmentFilter);

      return matchesSearch && matchesStatus && matchesDept;
    });
  }, [employees, searchTerm, statusFilter, departmentFilter]);

  // Loads active document details for one employee from the protected document API.
  const fetchEmployeeDocuments = async (employeeId: number) => {
    setDocumentsLoading(true);
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/${employeeId}/documents`,
        {
          headers: getAuthHeaders(),
          credentials: "include",
        },
      );
      const result = await res.json().catch(() => null);
      if (!res.ok) {
        setEmployeeDocuments([]);
        setMessage({
          text: normalizeApiError(result, "Failed to load employee documents."),
          type: "error",
        });
        return;
      }

      const rawList: Record<string, unknown>[] = Array.isArray(result?.data)
        ? result.data
        : Array.isArray(result)
          ? result
          : [];
      setEmployeeDocuments(rawList.map(normalizeEmployeeDocument));
    } catch (error) {
      setEmployeeDocuments([]);
      setMessage({
        text: normalizeApiError(error, "Failed to load employee documents."),
        type: "error",
      });
    } finally {
      setDocumentsLoading(false);
    }
  };

  // Uploads the selected file and its details as multipart data for the current employee.
  const handleUploadEmployeeDocument = async () => {
    const employeeId = formData.employeeId;
    if (!employeeId || !documentFile) {
      setMessage({
        text: "Select a document before uploading.",
        type: "error",
      });
      return;
    }
    if (documentFile.size > 5 * 1024 * 1024) {
      setMessage({
        text: "The selected document exceeds the 5 MB limit.",
        type: "error",
      });
      return;
    }

    const payload = new FormData();
    payload.append("file", documentFile);
    payload.append("documentType", documentType);
    if (documentNotes.trim()) payload.append("notes", documentNotes.trim());

    setDocumentUploading(true);
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/${employeeId}/documents`,
        {
          method: "POST",
          headers: getAuthHeaders(),
          credentials: "include",
          body: payload,
        },
      );
      const result = await res.json().catch(() => null);
      if (!res.ok) {
        setMessage({
          text: normalizeApiError(
            result,
            "Failed to upload employee document.",
          ),
          type: "error",
        });
        return;
      }

      setDocumentFile(null);
      setDocumentNotes("");
      setMessage({
        text: result?.message || "Employee document uploaded successfully.",
        type: "success",
      });
      await fetchEmployeeDocuments(employeeId);
      await fetchEmployeeDocumentCounts();
    } catch (error) {
      setMessage({
        text: normalizeApiError(error, "Failed to upload employee document."),
        type: "error",
      });
    } finally {
      setDocumentUploading(false);
    }
  };

  // Handles the download employee document workflow.
  const handleDownloadEmployeeDocument = async (document: EmployeeDocument) => {
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/${document.employeeID}/documents/${document.employeeDocumentID}/download`,
        { headers: getAuthHeaders(), credentials: "include" },
      );
      if (!res.ok) {
        const error = await res.json().catch(() => null);
        setMessage({
          text: normalizeApiError(
            error,
            "Failed to download employee document.",
          ),
          type: "error",
        });
        return;
      }

      const blob = await res.blob();
      const objectUrl = URL.createObjectURL(blob);
      const link = window.document.createElement("a");
      link.href = objectUrl;
      link.download = document.originalFileName;
      window.document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(objectUrl);
    } catch (error) {
      setMessage({
        text: normalizeApiError(error, "Failed to download employee document."),
        type: "error",
      });
    }
  };

  // Loads a protected PDF or image as a blob and opens it in the preview dialog.
  const handlePreviewEmployeeDocument = async (document: EmployeeDocument) => {
    setDocumentPreviewLoading(document.employeeDocumentID);
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/${document.employeeID}/documents/${document.employeeDocumentID}/download`,
        { headers: getAuthHeaders(), credentials: "include" },
      );
      if (!res.ok) {
        const error = await res.json().catch(() => null);
        setMessage({
          text: normalizeApiError(error, "Failed to open employee document."),
          type: "error",
        });
        return;
      }

      const blob = await res.blob();
      if (blob.type !== "application/pdf" && !blob.type.startsWith("image/")) {
        setMessage({
          text: "This document type cannot be previewed. Download it instead.",
          type: "error",
        });
        return;
      }

      setDocumentPreview({ document, url: URL.createObjectURL(blob) });
    } catch (error) {
      setMessage({
        text: normalizeApiError(error, "Failed to open employee document."),
        type: "error",
      });
    } finally {
      setDocumentPreviewLoading(null);
    }
  };

  // Handles the open employee inquiry workflow.
  const handleOpenEmployeeInquiry = (employee: Employee) => {
    setInquiryEmployee(employee);
    setEmployeeDocuments([]);
    void fetchEmployeeDocuments(employee.EmployeeID);
  };

  // Hides an archived document while retaining its physical file for recovery and audit.
  const handleArchiveEmployeeDocument = async (document: EmployeeDocument) => {
    if (
      !window.confirm(
        `Archive "${document.originalFileName}"? It will no longer appear on the employee profile.`,
      )
    )
      return;

    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/${document.employeeID}/documents/${document.employeeDocumentID}`,
        { method: "DELETE", headers: getAuthHeaders(), credentials: "include" },
      );
      const result = await res.json().catch(() => null);
      if (!res.ok) {
        setMessage({
          text: normalizeApiError(
            result,
            "Failed to archive employee document.",
          ),
          type: "error",
        });
        return;
      }

      setEmployeeDocuments((items) =>
        items.filter(
          (item) => item.employeeDocumentID !== document.employeeDocumentID,
        ),
      );
      setMessage({
        text: result?.message || "Employee document archived successfully.",
        type: "success",
      });
      await fetchEmployeeDocumentCounts();
    } catch (error) {
      setMessage({
        text: normalizeApiError(error, "Failed to archive employee document."),
        type: "error",
      });
    }
  };

  // Handles the open add workflow.
  const handleOpenAdd = () => {
    setSelectedManager(null);
    setEmployeeDocuments([]);
    setDocumentFile(null);
    setDocumentNotes("");
    setFormData({
      action: "I",
      employeeId: null,
      employeeNumber: "",
      loginId: null,
      firstName: "",
      lastName: "",
      displayName: "",
      nic: "",
      dateOfBirth: "",
      gender: "",
      email: "",
      contactNumber: "",
      address: "",
      departmentId: null,
      departmentName: null,
      designationId: null,
      designationName: null,
      managerEmployeeId: null,
      employmentType: "Full-Time",
      hireDate: new Date().toISOString().split("T")[0],
      employmentStatus: "Active",
      isActive: true,
      epfNumber: "",
      etfNumber: "",
      isEpfApplicable: true,
      isEtfApplicable: true,
    });
    setIsModalOpen(true);
  };

  // Handles the open edit workflow.
  const handleOpenEdit = (emp: Employee) => {
    setEmployeeDocuments([]);
    setDocumentFile(null);
    setDocumentNotes("");
    const mgr = employees.find((e) => e.EmployeeID === emp.ManagerEmployeeID);
    setSelectedManager(
      mgr
        ? {
            employeeID: mgr.EmployeeID,
            employeeNumber: mgr.EmployeeNumber,
            employeeName:
              mgr.DisplayName || `${mgr.FirstName} ${mgr.LastName || ""}`,
            departmentID: mgr.DepartmentID,
            departmentName: mgr.DepartmentName || "",
            designationID: mgr.DesignationID,
            designationName: mgr.DesignationName || "",
            isActive: mgr.IsActive === true || mgr.IsActive === 1,
          }
        : emp.ManagerEmployeeID != null && emp.ManagerName
          ? {
              employeeID: Number(emp.ManagerEmployeeID),
              employeeNumber: emp.ManagerEmployeeNumber || "",
              employeeName: emp.ManagerName,
              departmentID: null,
              departmentName: "",
              designationID: null,
              designationName: "",
              isActive: true,
            }
          : null,
    );

    const deptId = emp.DepartmentID != null ? Number(emp.DepartmentID) : null;
    const desigId =
      emp.DesignationID != null ? Number(emp.DesignationID) : null;

    setFormData({
      action: "U",
      employeeId: emp.EmployeeID,
      employeeNumber: emp.EmployeeNumber,
      loginId: emp.LoginID || null,
      firstName: emp.FirstName,
      lastName: emp.LastName || "",
      displayName: emp.DisplayName || "",
      nic: emp.NIC || "",
      dateOfBirth: emp.DateOfBirth || "",
      gender: emp.Gender || "",
      email: emp.Email || "",
      contactNumber: emp.ContactNumber || "",
      address: emp.Address || "",
      departmentId: deptId,
      departmentName: emp.DepartmentName || null,
      designationId: desigId,
      designationName: emp.DesignationName || null,
      managerEmployeeId:
        emp.ManagerEmployeeID != null ? Number(emp.ManagerEmployeeID) : null,
      employmentType: emp.EmploymentType || "Full-Time",
      hireDate: emp.HireDate || "",
      employmentStatus: emp.EmploymentStatus || "Active",
      isActive: emp.IsActive === true || emp.IsActive === 1,
      epfNumber: emp.EPFNumber || "",
      etfNumber: emp.ETFNumber || "",
      isEpfApplicable: emp.IsEpfApplicable !== false && emp.IsEpfApplicable !== 0,
      isEtfApplicable: emp.IsEtfApplicable !== false && emp.IsEtfApplicable !== 0,
    });

    setIsModalOpen(true);
    void fetchEmployeeDocuments(emp.EmployeeID);
  };

  // Distinguishes EPF-style usernames (e.g. 0011, EPF-00123) from system/service accounts (e.g. admin, adm_user_dee311)
  const isLikelyEpfIdentifier = (val?: string | null): boolean => {
    const s = (val || "").trim();
    if (!s || s.length < 2 || s.length > 30) return false;
    if (/^(admin|system|adm_|test_|sec_|payroll_|hrapprover_|manager_|employee_|notif_)/i.test(s)) return false;
    return /^[A-Za-z0-9/-]+$/.test(s) && /\d/.test(s);
  };

  // Handles the select user workflow.
  const handleSelectUser = (loginId: string) => {
    if (!loginId) {
      setFormData((prev) => ({ ...prev, loginId: null }));
      return;
    }

    const matched = availableUsers.find((u) => u.LoginID === loginId);
    if (matched) {
      const nameParts = (matched.FullName || matched.UserName || "")
        .trim()
        .split(" ");
      const firstName = nameParts[0] || matched.UserName;
      const lastName = nameParts.slice(1).join(" ") || "";
      const epfFromUsername = isLikelyEpfIdentifier(matched.UserName)
        ? matched.UserName.trim().toUpperCase()
        : "";

      setFormData((prev) => {
        const nextNic = prev.nic || matched.NIC || "";
        const parsedNic = parseSriLankanNic(nextNic);
        return {
          ...prev,
          loginId: matched.LoginID,
          firstName: prev.firstName || firstName,
          lastName: prev.lastName || lastName,
          displayName:
            prev.displayName ||
            matched.DisplayName ||
            matched.FullName ||
            matched.UserName,
          email: prev.email || matched.Email || "",
          epfNumber: prev.epfNumber?.trim() ? prev.epfNumber : epfFromUsername,
          contactNumber: prev.contactNumber || matched.ContactNumber || "",
          nic: nextNic,
          dateOfBirth: prev.dateOfBirth || (parsedNic.valid ? parsedNic.dateOfBirth || "" : ""),
          gender: prev.gender || (parsedNic.valid ? parsedNic.gender || "" : ""),
        };
      });
    } else {
      setFormData((prev) => ({ ...prev, loginId }));
    }
  };

  // Handles the department change workflow.
  const handleDepartmentChange = (newDeptId: number | null) => {
    const selectedDept = departments.find((d) => d.DepartmentID === newDeptId);
    if (formData.designationId != null && newDeptId != null) {
      const currentDesig = designations.find(
        (d) => Number(d.DesignationID) === Number(formData.designationId),
      );
      if (
        currentDesig &&
        currentDesig.DepartmentID !== null &&
        currentDesig.DepartmentID !== undefined &&
        Number(currentDesig.DepartmentID) !== Number(newDeptId)
      ) {
        setMessage({
          text: `Cleared designation "${currentDesig.DesignationName}" because it belongs to a different department.`,
          type: "error",
        });
        setFormData((prev) => ({
          ...prev,
          departmentId: newDeptId,
          departmentName: selectedDept?.DepartmentName || null,
          designationId: null,
          designationName: null,
        }));
        return;
      }
    }

    setFormData((prev) => ({
      ...prev,
      departmentId: newDeptId,
      departmentName: selectedDept?.DepartmentName || null,
    }));
  };

  // Handles the submit workflow.
  const handleSubmit = async () => {
    if (formData.action === "U" && !formData.employeeNumber.trim()) {
      setMessage({ text: "Employee Number is required.", type: "error" });
      return;
    }
    const trimmedEpf = formData.epfNumber?.trim().toUpperCase() || "";
    if (trimmedEpf && !/^[A-Z0-9/-]{2,30}$/.test(trimmedEpf)) {
      setMessage({
        text: "EPF Number must be 2 to 30 alphanumeric characters (letters, numbers, hyphen, or slash).",
        type: "error",
      });
      return;
    }
    if (!formData.firstName.trim()) {
      setMessage({ text: "First Name is required.", type: "error" });
      return;
    }

    setSaving(true);
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/InsertOrUpdateEmployee`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          credentials: "include",
          body: JSON.stringify({
            action: formData.action,
            employeeId: formData.employeeId,
            employeeNumber:
              formData.action === "I"
                ? null
                : formData.employeeNumber.trim().toUpperCase(),
            loginId: formData.loginId || null,
            firstName: formData.firstName.trim(),
            lastName: formData.lastName?.trim() || null,
            displayName: formData.displayName?.trim() || null,
            nic: formData.nic?.trim() || null,
            dateOfBirth: formData.dateOfBirth || null,
            gender: formData.gender || null,
            email: formData.email?.trim() || null,
            contactNumber: formData.contactNumber?.trim() || null,
            address: formData.address?.trim() || null,
            departmentId:
              formData.departmentId != null && Number(formData.departmentId) > 0
                ? Number(formData.departmentId)
                : null,
            designationId:
              formData.designationId != null &&
              Number(formData.designationId) > 0
                ? Number(formData.designationId)
                : null,
            managerEmployeeId:
              formData.managerEmployeeId != null &&
              Number(formData.managerEmployeeId) > 0
                ? Number(formData.managerEmployeeId)
                : null,
            employmentType: formData.employmentType || "Full-Time",
            hireDate: formData.hireDate || null,
            employmentStatus: formData.employmentStatus || "Active",
            isActive: formData.isActive,
            epfNumber: formData.epfNumber?.trim() || null,
            etfNumber: formData.etfNumber?.trim() || null,
            isEpfApplicable: formData.isEpfApplicable ?? true,
            isEtfApplicable: formData.isEtfApplicable ?? true,
          }),
        },
      );

      if (res.ok) {
        setIsModalOpen(false);
        setMessage({
          text:
            formData.action === "I"
              ? "Employee profile created successfully."
              : "Employee profile updated successfully.",
          type: "success",
        });
        await fetchEmployees();
      } else {
        const err = await res.json();
        setMessage({
          text: normalizeApiError(err, "Failed to save employee profile."),
          type: "error",
        });
      }
    } catch (err) {
      setMessage({
        text: normalizeApiError(err, "Operation failed."),
        type: "error",
      });
    } finally {
      setSaving(false);
    }
  };

  // Handles the toggle status workflow.
  const handleToggleStatus = async (emp: Employee) => {
    const isCurrentlyActive = emp.IsActive === true || emp.IsActive === 1;
    if (isCurrentlyActive) {
      setDeactivateTarget(emp);
      return;
    }
    await executeStatusUpdate(emp.EmployeeID, true);
  };

  /** Updates an employee's status and refreshes the list after a successful request. */
  const executeStatusUpdate = async (
    employeeId: number,
    nextStatus: boolean,
  ) => {
    setUpdatingStatus(true);
    try {
      const res = await fetch(
        `${getApiBaseUrl()}/api/Employee/UpdateEmployeeStatus`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          credentials: "include",
          body: JSON.stringify({
            employeeId,
            isActive: nextStatus,
          }),
        },
      );

      if (res.ok) {
        setDeactivateTarget(null);
        setMessage({
          text: `Employee status ${nextStatus ? "activated" : "deactivated"} successfully.`,
          type: "success",
        });
        await fetchEmployees();
      } else {
        const err = await res.json();
        setMessage({
          text: normalizeApiError(err, "Failed to update employee status."),
          type: "error",
        });
      }
    } catch (err) {
      setMessage({
        text: normalizeApiError(err, "Status update failed."),
        type: "error",
      });
    } finally {
      setUpdatingStatus(false);
    }
  };

  // console.log("Filtered designations:", designationOptions);

  const columns: ColumnDef<Employee>[] = [
    {
      key: "employee",
      header: "Employee",
      render: (emp) => (
        <div className="min-w-0">
          <div className="flex items-center gap-1.5">
            <span className="font-mono text-[10px] font-bold bg-blue-50 text-blue-700 px-1.5 py-0.5 rounded border border-blue-200">
              {emp.EmployeeNumber}
            </span>
            <p className="font-semibold text-slate-900 truncate leading-tight">
              {emp.DisplayName || `${emp.FirstName} ${emp.LastName || ""}`}
            </p>
          </div>
          {emp.NIC && (
            <p className="text-[10px] text-slate-400 font-mono mt-0.5">
              NIC: {emp.NIC}
            </p>
          )}
        </div>
      ),
    },
    {
      key: "user",
      header: "Linked User",
      render: (emp) => {
        const isRawGuid = isGuid(emp.UserName);
        if (emp.UserName && !isRawGuid) {
          return (
            <div className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10.5px] font-semibold bg-indigo-50 text-indigo-700 border border-indigo-200">
              <UserCheck className="w-2.5 h-2.5" />
              <span>@{emp.UserName}</span>
            </div>
          );
        }
        if (emp.LoginID || isRawGuid) {
          return (
            <div className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10.5px] font-medium bg-slate-100 text-slate-700 border border-slate-200">
              <UserCheck className="w-2.5 h-2.5 text-slate-500" />
              <span>Linked Account</span>
            </div>
          );
        }
        return (
          <span className="text-[10.5px] text-slate-400 italic">
            No User Link
          </span>
        );
      },
    },
    {
      key: "department",
      header: "Department",
      render: (emp) =>
        emp.DepartmentName ? (
          <div className="flex items-center gap-1.5 text-slate-800 font-medium">
            <Building2 className="w-3 h-3 text-slate-400" />
            <span>{emp.DepartmentName}</span>
          </div>
        ) : (
          <span className="text-slate-400">Unassigned</span>
        ),
    },
    {
      key: "designation",
      header: "Designation",
      render: (emp) =>
        emp.DesignationName ? (
          <div className="flex items-center gap-1.5 text-slate-700">
            <Briefcase className="w-3 h-3 text-slate-400" />
            <span>{emp.DesignationName}</span>
          </div>
        ) : (
          <span className="text-slate-400">—</span>
        ),
    },
    {
      key: "manager",
      header: "Reporting Manager",
      render: (emp) =>
        emp.ManagerName ? (
          <div className="flex items-center gap-1.5 text-slate-800">
            <UserCheck className="w-3 h-3 text-blue-500 shrink-0" />
            <span className="font-medium truncate max-w-[130px]">
              {emp.ManagerName}
            </span>
          </div>
        ) : (
          <span className="text-[10px] text-amber-700 bg-amber-50 px-1.5 py-0.5 rounded border border-amber-200">
            Direct to HR
          </span>
        ),
    },
    {
      key: "contact",
      header: "Contact",
      render: (emp) => (
        <div className="text-slate-500 text-xs">
          {emp.Email && (
            <div className="flex items-center gap-1 text-slate-600 truncate max-w-[160px]">
              <Mail className="w-2.5 h-2.5 text-slate-400 shrink-0" />
              <span className="truncate">{emp.Email}</span>
            </div>
          )}
          {emp.ContactNumber && (
            <div className="flex items-center gap-1 text-slate-600">
              <Phone className="w-2.5 h-2.5 text-slate-400 shrink-0" />
              <span>{emp.ContactNumber}</span>
            </div>
          )}
          {!emp.Email && !emp.ContactNumber && (
            <span className="text-slate-400">—</span>
          )}
        </div>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (emp) => (
        <StatusBadge status={emp.IsActive === true || emp.IsActive === 1} />
      ),
    },
    {
      key: "actions",
      header: "Actions",
      align: "right",
      render: (emp) => {
        const isActive = emp.IsActive === true || emp.IsActive === 1;
        return (
          <div className="flex items-center justify-end gap-1">
            {employeesWithDocuments.has(emp.EmployeeID) && (
              <button
                onClick={() => handleOpenEmployeeInquiry(emp)}
                className="p-1 text-rose-600 hover:text-rose-700 hover:bg-rose-50 rounded transition-colors"
                title="View Employee Documents"
                aria-label={`View documents for ${emp.DisplayName || emp.EmployeeNumber}`}
              >
                <FileText className="w-3.5 h-3.5" />
              </button>
            )}
            <button
              onClick={() => handleOpenEmployeeInquiry(emp)}
              className="p-1 text-slate-500 hover:text-indigo-600 hover:bg-indigo-50 rounded transition-colors"
              title="View Employee Inquiry"
            >
              <Eye className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => handleOpenEdit(emp)}
              className="p-1 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded transition-colors"
              title="Edit Employee"
            >
              <Edit2 className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => void handleToggleStatus(emp)}
              className={`p-1 rounded transition-colors ${
                isActive
                  ? "text-slate-500 hover:text-rose-600 hover:bg-rose-50"
                  : "text-slate-400 hover:text-emerald-600 hover:bg-emerald-50"
              }`}
              title={isActive ? "Deactivate Employee" : "Activate Employee"}
            >
              <Power className="w-3.5 h-3.5" />
            </button>
          </div>
        );
      },
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.EMPLOYEES}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Top Dark Header Banner */}
        <DarkPageHeader
          icon={<Users className="w-4 h-4" />}
          breadcrumbs={["Human Resources", "Employees"]}
          pageTitle="Employee Directory"
          description="Register employee profiles, link system users, and manage department assignments"
          onRefresh={() => {
            void fetchEmployees();
            void fetchDepartments();
            void fetchDesignations();
            void fetchEmployeeDocumentCounts();
          }}
          isRefreshing={loading}
          actions={
            <button
              onClick={handleOpenAdd}
              className="flex items-center gap-1.5 px-2.5 py-1 bg-blue-600 hover:bg-blue-500 text-white rounded-md text-[11px] font-semibold transition-all shadow-xs cursor-pointer"
            >
              <Plus className="w-3.5 h-3.5" />
              <span>Register Employee</span>
            </button>
          }
        />

        {/* Filter & Search Toolbar */}
        <PageToolbar
          searchValue={searchTerm}
          onSearchChange={setSearchTerm}
          onSearchSubmit={() => setSearchModalOpen(true)}
          searchPlaceholder="Search by Employee #, EPF #, Name, User, or Department..."
          count={{ current: filteredEmployees.length, total: employees.length }}
          countLabel="employees"
          filters={
            <div className="flex items-center gap-2 flex-wrap">
              <PrimaryButton
                type="button"
                size="sm"
                onClick={() => setSearchModalOpen(true)}
              >
                <Search className="w-3.5 h-3.5 mr-1" />
                <span>Search</span>
              </PrimaryButton>
              {searchTerm.trim() && (
                <SecondaryButton
                  type="button"
                  size="sm"
                  onClick={() => setSearchTerm("")}
                >
                  Clear
                </SecondaryButton>
              )}
              <div className="min-w-[170px]">
                <SmartSelect
                  mode="auto"
                  options={departmentFilterOptions}
                  value={departmentFilter}
                  onValueChange={(val) => setDepartmentFilter(val || "ALL")}
                  placeholder="All Departments"
                  searchPlaceholder="Search department..."
                  clearable={false}
                  ariaLabel="Department Filter"
                />
              </div>

              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="h-8 px-2 text-xs bg-white text-slate-700 border border-slate-200 rounded-md outline-none focus:border-blue-500 cursor-pointer"
              >
                <option value="ALL">All Status</option>
                <option value="ACTIVE">Active Only</option>
                <option value="INACTIVE">Inactive Only</option>
              </select>
            </div>
          }
        />

        {/* Employees Table */}
        <DataTable
          columns={columns}
          data={filteredEmployees}
          rowKey={(emp, i) =>
            emp.EmployeeID != null ? `emp-${emp.EmployeeID}` : `emp-idx-${i}`
          }
          isLoading={loading}
          emptyTitle="No employee profiles found"
          emptyDescription={
            searchTerm || statusFilter !== "ALL" || departmentFilter !== "ALL"
              ? "Try adjusting your search criteria."
              : "Click 'Register Employee' to create the first employee profile."
          }
        />

        {/* Provides an expanded search interface for locating records. */}
        <RecordSearchDialog<Employee>
          open={searchModalOpen}
          onOpenChange={setSearchModalOpen}
          title="Employee Search"
          subtitle="Search and select an employee for inquiry or edit"
          placeholder="Search by employee #, EPF #, name, username, NIC, email, or department..."
          readyDescription="Enter an employee number, EPF number, name, NIC, or email to start searching."
          itemLabel="employees"
          initialQuery={searchTerm.trim()}
          onSearch={async (q) =>
            rankSearchMatches(
              employees,
              q,
              (emp) => [
                emp.EmployeeNumber,
                emp.EPFNumber,
                emp.UserName,
                emp.DisplayName,
                emp.FullName,
                `${emp.FirstName} ${emp.LastName || ""}`,
                emp.NIC,
                emp.Email,
                emp.ContactNumber,
                emp.DepartmentName,
              ],
              10
            )
          }
          getKey={(emp, idx) => (emp.EmployeeID != null ? `emp-search-${emp.EmployeeID}` : `emp-search-${idx}`)}
          getTitle={(emp) => emp.DisplayName || emp.FullName || `${emp.FirstName} ${emp.LastName || ""}`.trim()}
          getCode={(emp) => [emp.EmployeeNumber, emp.EPFNumber ? `EPF ${emp.EPFNumber}` : null].filter(Boolean).join(" · ")}
          getSubtitle={(emp) =>
            [emp.DesignationName, emp.DepartmentName, emp.Email || emp.ContactNumber].filter(Boolean).join(" • ") ||
            "No department or contact"
          }
          getStatus={(emp) => ({
            status: Boolean(emp.IsActive) ? "success" : "danger",
            label: Boolean(emp.IsActive) ? "Active" : "Inactive",
          })}
          onSelect={(emp) => {
            setSearchTerm(emp.EmployeeNumber || "");
            handleOpenEmployeeInquiry(emp);
          }}
          secondaryActionLabel="Edit"
          onSecondaryAction={(emp) => {
            setSearchTerm(emp.EmployeeNumber || "");
            handleOpenEdit(emp);
          }}
        />

        {/* Shows employee profile information and documents without entering edit mode. */}
        <DetailsDialog
          open={Boolean(inquiryEmployee)}
          onOpenChange={(open) => !open && setInquiryEmployee(null)}
          title="Employee Inquiry"
          description={
            inquiryEmployee
              ? `${inquiryEmployee.EmployeeNumber} · ${inquiryEmployee.DisplayName || `${inquiryEmployee.FirstName} ${inquiryEmployee.LastName || ""}`}`
              : undefined
          }
          maxWidth="max-w-3xl"
          actions={
            inquiryEmployee ? (
              <button
                type="button"
                onClick={() => {
                  const employee = inquiryEmployee;
                  setInquiryEmployee(null);
                  handleOpenEdit(employee);
                }}
                className="h-8 px-3 inline-flex items-center gap-1.5 rounded-md bg-blue-600 text-white text-xs font-semibold hover:bg-blue-700"
              >
                <Edit2 className="w-3.5 h-3.5" /> Edit Employee
              </button>
            ) : null
          }
        >
          {inquiryEmployee && (
            <div className="space-y-4">
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                <div className="sm:col-span-2 p-3 rounded-lg border border-slate-200 bg-slate-50/60">
                  <p className="text-[10px] uppercase tracking-wide text-slate-400 font-semibold">
                    Employee
                  </p>
                  <p className="text-sm font-semibold text-slate-900 mt-1">
                    {inquiryEmployee.DisplayName ||
                      `${inquiryEmployee.FirstName} ${inquiryEmployee.LastName || ""}`}
                  </p>
                  <p className="text-[11px] text-slate-500 mt-0.5">
                    {inquiryEmployee.EmployeeNumber} ·{" "}
                    {inquiryEmployee.EmploymentType ||
                      "Employment type not set"}
                  </p>
                </div>
                <div className="p-3 rounded-lg border border-slate-200 bg-white">
                  <p className="text-[10px] uppercase tracking-wide text-slate-400 font-semibold">
                    Status
                  </p>
                  <div className="mt-1.5">
                    <StatusBadge
                      status={
                        inquiryEmployee.IsActive === true ||
                        inquiryEmployee.IsActive === 1
                      }
                    />
                  </div>
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-x-6 gap-y-3">
                {[
                  ["NIC", inquiryEmployee.NIC],
                  ["Date of Birth", inquiryEmployee.DateOfBirth],
                  ["Gender", inquiryEmployee.Gender],
                  [
                    "Linked User",
                    inquiryEmployee.UserName || inquiryEmployee.LoginID,
                  ],
                  ["Email", inquiryEmployee.Email],
                  ["Contact Number", inquiryEmployee.ContactNumber],
                  ["Department", inquiryEmployee.DepartmentName],
                  ["Designation", inquiryEmployee.DesignationName],
                  ["Reporting Manager", inquiryEmployee.ManagerName],
                  [
                    "Hire Date",
                    inquiryEmployee.HireDate
                      ? formatDisplayDate(inquiryEmployee.HireDate)
                      : null,
                  ],
                  ["Employment Status", inquiryEmployee.EmploymentStatus],
                  ["Address", inquiryEmployee.Address],
                ].map(([label, value]) => (
                  <div
                    key={label as string}
                    className="border-b border-slate-100 pb-2"
                  >
                    <p className="text-[10px] uppercase tracking-wide text-slate-400 font-semibold">
                      {label}
                    </p>
                    <p className="text-xs text-slate-800 mt-0.5 break-words">
                      {value || "—"}
                    </p>
                  </div>
                ))}
              </div>

              <div className="border border-slate-200 rounded-lg overflow-hidden">
                <div className="px-3 py-2 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
                  <div className="flex items-center gap-1.5 font-semibold text-slate-800">
                    <FileText className="w-3.5 h-3.5 text-blue-600" /> Documents
                  </div>
                  <span className="text-[10px] text-slate-500">
                    {employeeDocuments.length} active
                  </span>
                </div>
                {documentsLoading ? (
                  <div className="p-5 flex items-center justify-center gap-2 text-slate-500">
                    <Loader2 className="w-4 h-4 animate-spin" /> Loading
                    documents...
                  </div>
                ) : employeeDocuments.length === 0 ? (
                  <div className="p-5 text-center text-slate-400">
                    No employee documents available.
                  </div>
                ) : (
                  <div className="divide-y divide-slate-100">
                    {employeeDocuments.map((document) => (
                      <div
                        key={document.employeeDocumentID}
                        className="p-3 flex items-center justify-between gap-3"
                      >
                        <div className="min-w-0">
                          <div className="flex items-center gap-2">
                            <span className="text-[10px] font-bold text-blue-700 bg-blue-50 border border-blue-100 rounded px-1.5 py-0.5">
                              {document.documentType.replaceAll("_", " ")}
                            </span>
                            <span className="font-medium text-slate-800 truncate">
                              {document.originalFileName}
                            </span>
                          </div>
                          <p className="text-[10px] text-slate-500 mt-1">
                            {formatFileSize(document.fileSize)}
                            {document.uploadedDate
                              ? ` · ${formatDisplayDateTime(document.uploadedDate)}`
                              : ""}
                          </p>
                          {document.notes && (
                            <p className="text-[10px] text-slate-500 mt-0.5">
                              {document.notes}
                            </p>
                          )}
                        </div>
                        <div className="flex items-center gap-1 shrink-0">
                          <button
                            type="button"
                            onClick={() =>
                              void handlePreviewEmployeeDocument(document)
                            }
                            disabled={
                              documentPreviewLoading ===
                              document.employeeDocumentID
                            }
                            className="p-1.5 rounded text-slate-500 hover:text-indigo-700 hover:bg-indigo-50 disabled:opacity-50"
                            title="Preview PDF or image"
                          >
                            {documentPreviewLoading ===
                            document.employeeDocumentID ? (
                              <Loader2 className="w-3.5 h-3.5 animate-spin" />
                            ) : (
                              <Eye className="w-3.5 h-3.5" />
                            )}
                          </button>
                          <button
                            type="button"
                            onClick={() =>
                              void handleDownloadEmployeeDocument(document)
                            }
                            className="p-1.5 rounded text-slate-500 hover:text-blue-700 hover:bg-blue-50"
                            title="Download document"
                          >
                            <Download className="w-3.5 h-3.5" />
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          )}
        </DetailsDialog>

        {/* Displays authenticated PDF and image blobs without exposing public file URLs. */}
        <DetailsDialog
          open={Boolean(documentPreview)}
          onOpenChange={(open) => !open && setDocumentPreview(null)}
          title={
            documentPreview?.document.originalFileName || "Document Preview"
          }
          description={
            documentPreview
              ? `${documentPreview.document.documentType.replaceAll("_", " ")} · ${formatFileSize(documentPreview.document.fileSize)}`
              : undefined
          }
          maxWidth="max-w-5xl"
          actions={
            documentPreview ? (
              <button
                type="button"
                onClick={() =>
                  void handleDownloadEmployeeDocument(documentPreview.document)
                }
                className="h-8 px-3 inline-flex items-center gap-1.5 rounded-md bg-blue-600 text-white text-xs font-semibold hover:bg-blue-700"
              >
                <Download className="w-3.5 h-3.5" /> Download
              </button>
            ) : null
          }
        >
          {documentPreview &&
            (documentPreview.document.contentType === "application/pdf" ? (
              <iframe
                src={documentPreview.url}
                title={documentPreview.document.originalFileName}
                className="w-full h-[68vh] rounded-md border border-slate-200 bg-slate-50"
              />
            ) : (
              // eslint-disable-next-line @next/next/no-img-element
              <img
                src={documentPreview.url}
                alt={documentPreview.document.originalFileName}
                className="max-w-full max-h-[68vh] mx-auto object-contain rounded-md border border-slate-200"
              />
            ))}
        </DetailsDialog>

        {/* Register / Edit Employee Modal */}
        <FormDialog
          open={isModalOpen}
          onOpenChange={setIsModalOpen}
          title={
            formData.action === "I"
              ? "Register Employee Profile"
              : "Edit Employee Profile"
          }
          description={
            formData.action === "I"
              ? "Provide personal, departmental, and supervisory information for the new employee."
              : `Update profile for employee #${formData.employeeNumber}`
          }
          onSubmit={handleSubmit}
          isSubmitting={saving}
          preventOutsideDismiss
          submitLabel={
            formData.action === "I" ? "Register Employee" : "Save Changes"
          }
          maxWidth="max-w-3xl"
        >
          <div className="space-y-3">
            {/* Optional Link User */}
            {formData.action === "I" && (
              <div className="p-2.5 bg-blue-50/70 border border-blue-200 rounded-lg space-y-1.5">
                <label className="block text-xs font-semibold text-blue-900 flex items-center gap-1.5">
                  <UserCheck className="w-3.5 h-3.5 text-blue-600" />
                  Create from Existing System User (Optional)
                </label>
                <SmartSelect
                  mode="auto"
                  options={availableUserOptions}
                  value={formData.loginId || null}
                  onValueChange={(value) => handleSelectUser(value || "")}
                  placeholder={
                    availableUsers.length > 0
                      ? "Search and select an unlinked user..."
                      : "No unlinked active users are available"
                  }
                  searchPlaceholder="Search by name, username, or email..."
                  emptyMessage="No unlinked active users match your search. You can create an independent employee profile."
                  clearable
                  ariaLabel="Existing system user"
                />
                <p className="text-[10px] text-blue-700">
                  <strong>With system access:</strong> Select an active user to link their login and prefill EPF Number if their username is EPF-based.{" "}
                  <strong>Without system access:</strong> Leave unselected and enter EPF Number directly below (no login account will be created).
                </p>
              </div>
            )}

            {(() => {
              const linkedUser =
                formData.action === "I"
                  ? availableUsers.find((u) => u.LoginID === formData.loginId)
                  : employees.find((e) => e.EmployeeID === formData.employeeId);
              const linkedUsername =
                formData.action === "I"
                  ? (linkedUser as AvailableUser | undefined)?.UserName
                  : (linkedUser as Employee | undefined)?.UserName;
              const currentEpf = (formData.epfNumber || "").trim().toUpperCase();
              if (
                linkedUsername &&
                currentEpf &&
                isLikelyEpfIdentifier(linkedUsername) &&
                linkedUsername.trim().toUpperCase() !== currentEpf
              ) {
                return (
                  <div className="p-2.5 bg-amber-50 border border-amber-200 rounded-lg text-[11px] text-amber-800">
                    <strong>EPF / Username Mismatch:</strong> Linked login username is{" "}
                    <code className="font-mono font-semibold">{linkedUsername}</code>, while Employee EPF Number is{" "}
                    <code className="font-mono font-semibold">{currentEpf}</code>. Saving updates only the audited employee EPF Number and preserves the existing login username.
                  </div>
                );
              }
              return null;
            })()}

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField
                label="Employee Number (Internal ID)"
                description={
                  formData.action === "I"
                    ? "Auto-generated automatically when saved. Distinct from EPF Number and Login Username."
                    : "Permanent internal HR & payroll ID (preserved across EPF and account changes)."
                }
              >
                <TextInput
                  readOnly
                  disabled
                  placeholder="Auto-generated on save (e.g. EMP00015)"
                  value={
                    formData.action === "I"
                      ? ""
                      : formData.employeeNumber
                  }
                  className="uppercase font-mono bg-slate-100 text-slate-600 cursor-not-allowed"
                />
              </FormField>

              <FormField label="National Identity Card (NIC)">
                <TextInput
                  maxLength={20}
                  placeholder="e.g. 199512345678 or 951234567V"
                  value={formData.nic || ""}
                  onChange={(e) => {
                    const val = e.target.value;
                    const parsed = parseSriLankanNic(val);
                    setFormData((prev) => {
                      const previousNic = parseSriLankanNic(prev.nic);
                      return {
                        ...prev,
                        nic: val,
                        dateOfBirth: parsed.valid
                          ? parsed.dateOfBirth || ""
                          : previousNic.valid && prev.dateOfBirth === previousNic.dateOfBirth
                            ? ""
                            : prev.dateOfBirth,
                        gender: parsed.valid
                          ? parsed.gender || ""
                          : previousNic.valid && prev.gender === previousNic.gender
                            ? ""
                            : prev.gender,
                      };
                    });
                  }}
                />
                {(() => {
                  const raw = (formData.nic || "").trim();
                  if (!raw) return null;
                  const parsed = parseSriLankanNic(raw);
                  if (parsed.valid) {
                    return (
                      <p className="mt-1 text-[11px] font-medium text-emerald-700">
                        ✓ Sri Lankan NIC ({parsed.format}): DOB {parsed.dateOfBirth} · {parsed.gender}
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
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField
                label="Date of Birth"
                description="Filled automatically from the NIC when available"
              >
                <TextInput
                  type="date"
                  value={formData.dateOfBirth || ""}
                  onChange={(e) =>
                    setFormData({ ...formData, dateOfBirth: e.target.value })
                  }
                />
              </FormField>

              <FormField
                label="Gender"
                description="Filled automatically from the NIC when available"
              >
                <select
                  value={formData.gender || ""}
                  onChange={(e) =>
                    setFormData({ ...formData, gender: e.target.value })
                  }
                  className="w-full h-9 px-3 rounded-lg border border-slate-200 bg-white text-xs text-slate-800 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500"
                >
                  <option value="">Select gender...</option>
                  <option value="Male">Male</option>
                  <option value="Female">Female</option>
                  <option value="Other">Other</option>
                </select>
              </FormField>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="First Name" required>
                <TextInput
                  required
                  maxLength={150}
                  placeholder="e.g. Kasun"
                  value={formData.firstName}
                  onChange={(e) =>
                    setFormData({ ...formData, firstName: e.target.value })
                  }
                />
              </FormField>

              <FormField label="Last Name">
                <TextInput
                  maxLength={150}
                  placeholder="e.g. Perera"
                  value={formData.lastName || ""}
                  onChange={(e) =>
                    setFormData({ ...formData, lastName: e.target.value })
                  }
                />
              </FormField>
            </div>

            <FormField
              label="Display Name"
              description="Shown on department head and payslips"
            >
              <TextInput
                maxLength={300}
                placeholder="e.g. Kasun Perera"
                value={formData.displayName || ""}
                onChange={(e) =>
                  setFormData({ ...formData, displayName: e.target.value })
                }
              />
            </FormField>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Assigned Department">
                <SmartSelect
                  mode="auto"
                  options={departmentOptions}
                  value={
                    formData.departmentId != null
                      ? String(formData.departmentId)
                      : null
                  }
                  onValueChange={(val) => {
                    const num = val ? Number(val) : null;
                    handleDepartmentChange(num);
                  }}
                  placeholder="Select Department..."
                  searchPlaceholder="Search departments..."
                  clearable={true}
                  ariaLabel="Assigned Department"
                />
              </FormField>

              <FormField label="Designation">
                <SmartSelect
                  mode="auto"
                  options={designationOptions}
                  value={
                    formData.designationId != null
                      ? String(formData.designationId)
                      : null
                  }
                  onValueChange={(val) => {
                    const num = val ? Number(val) : null;
                    const selectedDes = designations.find(
                      (d) => d.DesignationID === num,
                    );
                    setFormData((prev) => ({
                      ...prev,
                      designationId: num,
                      designationName: selectedDes?.DesignationName || null,
                    }));
                  }}
                  placeholder="Select Designation..."
                  searchPlaceholder="Search designations..."
                  clearable={true}
                  ariaLabel="Designation"
                />
              </FormField>
            </div>

            <FormField
              label="Reporting Manager / Supervisor"
              description="Leave requests submitted by this employee route to the selected manager for Level 1 approval."
            >
              <EmployeeLookupField
                label=""
                placeholder="Click Search to assign manager..."
                selectedEmployee={selectedManager}
                onSelect={(emp) => {
                  if (
                    formData.employeeId &&
                    emp.employeeID === formData.employeeId
                  ) {
                    setMessage({
                      text: "An employee cannot be their own reporting manager.",
                      type: "error",
                    });
                    return;
                  }
                  setSelectedManager(emp);
                  setFormData((prev) => ({
                    ...prev,
                    managerEmployeeId: emp.employeeID,
                  }));
                }}
                onClear={() => {
                  setSelectedManager(null);
                  setFormData((prev) => ({ ...prev, managerEmployeeId: null }));
                }}
                activeOnly={true}
                excludeEmployeeId={formData.employeeId}
              />
            </FormField>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Email">
                <TextInput
                  type="email"
                  maxLength={256}
                  placeholder="kasun.p@example.com"
                  value={formData.email || ""}
                  onChange={(e) =>
                    setFormData({ ...formData, email: e.target.value })
                  }
                />
              </FormField>

              <FormField label="Contact Number">
                <TextInput
                  maxLength={20}
                  placeholder="+94 77 123 4567"
                  value={formData.contactNumber || ""}
                  onChange={(e) =>
                    setFormData({ ...formData, contactNumber: e.target.value })
                  }
                />
              </FormField>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <FormField label="Date of Joining / Hire Date">
                <TextInput
                  type="date"
                  value={formData.hireDate || ""}
                  onChange={(e) =>
                    setFormData({ ...formData, hireDate: e.target.value })
                  }
                />
              </FormField>

              <FormField label="Operational Status">
                <select
                  value={formData.isActive ? "1" : "0"}
                  onChange={(e) =>
                    setFormData({
                      ...formData,
                      isActive: e.target.value === "1",
                    })
                  }
                  className="w-full h-8 px-2 text-xs bg-white text-slate-800 border border-slate-300 rounded-md outline-none focus:border-blue-500 cursor-pointer"
                >
                  <option value="1">Active</option>
                  <option value="0">Inactive</option>
                </select>
              </FormField>
            </div>

            <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg space-y-2.5">
              <div className="text-xs font-semibold text-slate-800">
                Statutory EPF / ETF Membership
              </div>
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <FormField
                  label="EPF Number (Statutory / Default Login)"
                  description="Unique EPF identifier. Used as the default login username when creating a user account (existing logins are never renamed automatically)."
                >
                  <TextInput
                    maxLength={30}
                    placeholder="e.g. EPF-00123 or 0011"
                    value={formData.epfNumber || ""}
                    onChange={(e) =>
                      setFormData({ ...formData, epfNumber: e.target.value.toUpperCase() })
                    }
                    className="uppercase font-mono"
                  />
                </FormField>
                <FormField
                  label="ETF Number"
                  description="Optional statutory ETF member number."
                >
                  <TextInput
                    maxLength={30}
                    placeholder="e.g. ETF-00123"
                    value={formData.etfNumber || ""}
                    onChange={(e) =>
                      setFormData({ ...formData, etfNumber: e.target.value.toUpperCase() })
                    }
                    className="uppercase font-mono"
                  />
                </FormField>
              </div>
              <div className="flex flex-wrap gap-4 pt-1">
                <label className="flex items-center gap-2 cursor-pointer text-xs text-slate-700">
                  <input
                    type="checkbox"
                    checked={formData.isEpfApplicable ?? true}
                    onChange={(e) =>
                      setFormData({ ...formData, isEpfApplicable: e.target.checked })
                    }
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span>EPF Applicable (8% Employee / 12% Employer)</span>
                </label>
                <label className="flex items-center gap-2 cursor-pointer text-xs text-slate-700">
                  <input
                    type="checkbox"
                    checked={formData.isEtfApplicable ?? true}
                    onChange={(e) =>
                      setFormData({ ...formData, isEtfApplicable: e.target.checked })
                    }
                    className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
                  />
                  <span>ETF Applicable (3% Employer)</span>
                </label>
              </div>
            </div>

            <div className="border border-slate-200 rounded-lg overflow-hidden">
              <div className="px-3 py-2 bg-slate-50 border-b border-slate-200 flex items-center justify-between gap-2">
                <div>
                  <div className="flex items-center gap-1.5 text-xs font-semibold text-slate-800">
                    <FileText className="w-3.5 h-3.5 text-blue-600" />
                    Employee Documents
                  </div>
                  <p className="text-[10px] text-slate-500 mt-0.5">
                    NIC, bank book, contract, certificate, or other supporting
                    records.
                  </p>
                </div>
                <span className="text-[10px] text-slate-500">
                  PDF/JPG/PNG · Max 5 MB
                </span>
              </div>

              {formData.action === "I" || !formData.employeeId ? (
                <div className="p-3 text-[11px] text-slate-500 bg-amber-50/40">
                  Save the employee profile first, then reopen it to attach
                  documents.
                </div>
              ) : (
                <div className="p-3 space-y-3">
                  <div className="grid grid-cols-1 sm:grid-cols-[140px_1fr_auto] gap-2 items-end">
                    <FormField label="Document Type">
                      <select
                        value={documentType}
                        onChange={(e) => setDocumentType(e.target.value)}
                        className="w-full h-8 px-2 text-xs bg-white text-slate-800 border border-slate-300 rounded-md outline-none focus:border-blue-500"
                      >
                        <option value="NIC">NIC Copy</option>
                        <option value="BANK_BOOK">Bank Book Copy</option>
                        <option value="CONTRACT">Employment Contract</option>
                        <option value="CERTIFICATE">Certificate</option>
                        <option value="OTHER">Other</option>
                      </select>
                    </FormField>

                    <FormField label="Select File">
                      <input
                        key={`employee-document-${formData.employeeId}-${employeeDocuments.length}`}
                        type="file"
                        accept=".pdf,.jpg,.jpeg,.png,application/pdf,image/jpeg,image/png"
                        onChange={(e) =>
                          setDocumentFile(e.target.files?.[0] || null)
                        }
                        className="block w-full text-[11px] text-slate-600 file:mr-2 file:h-8 file:px-2.5 file:border-0 file:border-r file:border-slate-200 file:bg-slate-50 file:text-[11px] file:font-semibold file:text-slate-700 border border-slate-300 rounded-md bg-white"
                      />
                    </FormField>

                    <button
                      type="button"
                      onClick={() => void handleUploadEmployeeDocument()}
                      disabled={!documentFile || documentUploading}
                      className="h-8 px-3 inline-flex items-center justify-center gap-1.5 rounded-md bg-blue-600 text-white text-[11px] font-semibold hover:bg-blue-700 disabled:opacity-50 disabled:cursor-not-allowed"
                    >
                      {documentUploading ? (
                        <Loader2 className="w-3.5 h-3.5 animate-spin" />
                      ) : (
                        <Upload className="w-3.5 h-3.5" />
                      )}
                      Select
                    </button>
                  </div>

                  <FormField
                    label="Document Notes"
                    description="Optional (up to 500 characters)"
                  >
                    <TextInput
                      maxLength={500}
                      placeholder="e.g. Verified against original on 10 Nov 2026"
                      value={documentNotes}
                      onChange={(e) => setDocumentNotes(e.target.value)}
                    />
                  </FormField>

                  <div className="border border-slate-200 rounded-md divide-y divide-slate-100">
                    {documentsLoading ? (
                      <div className="p-4 flex items-center justify-center gap-2 text-[11px] text-slate-500">
                        <Loader2 className="w-3.5 h-3.5 animate-spin" /> Loading
                        documents...
                      </div>
                    ) : employeeDocuments.length === 0 ? (
                      <div className="p-4 text-center text-[11px] text-slate-400">
                        No employee documents have been uploaded.
                      </div>
                    ) : (
                      employeeDocuments.map((document) => (
                        <div
                          key={document.employeeDocumentID}
                          className="p-2.5 flex items-center justify-between gap-3"
                        >
                          <div className="flex items-start gap-2 min-w-0">
                            <FileText className="w-4 h-4 mt-0.5 text-blue-500 shrink-0" />
                            <div className="min-w-0">
                              <div className="flex items-center gap-1.5 flex-wrap">
                                <span className="text-[10px] font-bold text-blue-700 bg-blue-50 border border-blue-100 rounded px-1.5 py-0.5">
                                  {document.documentType.replaceAll("_", " ")}
                                </span>
                                <span className="text-xs font-medium text-slate-800 truncate">
                                  {document.originalFileName}
                                </span>
                              </div>
                              <p className="text-[10px] text-slate-500 mt-0.5">
                                {formatFileSize(document.fileSize)}
                                {document.uploadedDate
                                  ? ` · ${formatDisplayDateTime(document.uploadedDate)}`
                                  : ""}
                                {document.uploadedBy
                                  ? ` · ${document.uploadedBy}`
                                  : ""}
                              </p>
                              {document.notes && (
                                <p className="text-[10px] text-slate-500 mt-0.5 truncate">
                                  {document.notes}
                                </p>
                              )}
                            </div>
                          </div>
                          <div className="flex items-center gap-1 shrink-0">
                            <button
                              type="button"
                              onClick={() =>
                                void handlePreviewEmployeeDocument(document)
                              }
                              disabled={
                                documentPreviewLoading ===
                                document.employeeDocumentID
                              }
                              className="p-1.5 rounded text-slate-500 hover:text-indigo-700 hover:bg-indigo-50 disabled:opacity-50"
                              title="Preview PDF or image"
                            >
                              {documentPreviewLoading ===
                              document.employeeDocumentID ? (
                                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                              ) : (
                                <Eye className="w-3.5 h-3.5" />
                              )}
                            </button>
                            <button
                              type="button"
                              onClick={() =>
                                void handleDownloadEmployeeDocument(document)
                              }
                              className="p-1.5 rounded text-slate-500 hover:text-blue-700 hover:bg-blue-50"
                              title="Download document"
                            >
                              <Download className="w-3.5 h-3.5" />
                            </button>
                            <button
                              type="button"
                              onClick={() =>
                                void handleArchiveEmployeeDocument(document)
                              }
                              className="p-1.5 rounded text-slate-500 hover:text-amber-700 hover:bg-amber-50"
                              title="Archive document"
                            >
                              <Archive className="w-3.5 h-3.5" />
                            </button>
                          </div>
                        </div>
                      ))
                    )}
                  </div>
                </div>
              )}
            </div>
          </div>
        </FormDialog>

        {/* Deactivation Confirmation Modal */}
        <ConfirmDialog
          open={Boolean(deactivateTarget)}
          onOpenChange={(open) => !open && setDeactivateTarget(null)}
          title="Deactivate Employee Profile?"
          message={
            <span>
              Are you sure you want to deactivate{" "}
              <strong>
                {deactivateTarget?.DisplayName || deactivateTarget?.FirstName} (
                {deactivateTarget?.EmployeeNumber})
              </strong>
              ? Inactive employees cannot be appointed as department heads or
              approve requests.
            </span>
          }
          confirmLabel="Yes, Deactivate"
          variant="danger"
          isLoading={updatingStatus}
          onConfirm={() => {
            if (deactivateTarget) {
              void executeStatusUpdate(deactivateTarget.EmployeeID, false);
            }
          }}
        />
      </PageShell>
    </AuthGuardAccess>
  );
}

"use client";
// Renders the apply page and coordinates its data-loading and user actions.

import { useEffect, useState, useTransition, useMemo, useCallback } from "react";
import Link from "next/link";
import { useSearchParams, useRouter } from "next/navigation";
import {
  Calendar,
  ListFilter,
  FileText,
  UploadCloud,
  FileCheck2,
  RefreshCw,
  Send,
  Save,
  RotateCcw,
  Calculator,
  Info,
  Clock,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import FormField from "@/components/forms/FormField";
import TextArea from "@/components/forms/TextArea";
import { SmartSelect, SearchableSelectOption } from "@/components/select";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import { formatQuantity, formatDays } from "@/utils/formatters";

interface EmployeeProfile {
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  employeeEmail: string;
  departmentName: string;
  leaveYear: number;
}

interface LeaveTypeBalance {
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  defaultDays: number;
  isPaid: boolean;
  allowHalfDay: boolean;
  requiresDocument: boolean;
  allowCarryForward: boolean;
  carryForwardDays: number;
  allocatedDays: number;
  carriedDays: number;
  adjustedDays: number;
  usedDays: number;
  pendingDays: number;
  totalEntitlement: number;
  remainingDays: number;
}

interface EligibleLeaveType {
  leaveTypeID: number;
  leaveTypeCode: string;
  leaveTypeName: string;
  description?: string;
  isPaid: boolean;
  allowHalfDay: boolean;
  requiresDocument: boolean;
  allowCarryForward: boolean;
  defaultDays: number;
  hasBalance: boolean;
  isEligible: boolean;
  isSelectable: boolean;
  allocatedDays: number;
  carriedDays: number;
  adjustedDays: number;
  usedDays: number;
  pendingDays: number;
  totalEntitlement: number;
  remainingDays: number;
  unavailableReason?: string | null;
}

interface CalculationResult {
  requestedDays: number;
  workingDays: number;
  holidaysCount: number;
  nonWorkingDaysCount: number;
  totalDaysCount: number;
  isValid: boolean;
  message: string;
}

// Renders the apply leave page interface and coordinates its data and user interactions.
export default function ApplyLeavePage() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const editRequestId = searchParams.get("editRequestId");

  const [loading, setLoading] = useState(true);
  const [loadKey, setLoadKey] = useState(0);
  const [employee, setEmployee] = useState<EmployeeProfile | null>(null);
  const [balances, setBalances] = useState<LeaveTypeBalance[]>([]);
  const [eligibleTypes, setEligibleTypes] = useState<EligibleLeaveType[]>([]);

  const leaveTypeOptions: SearchableSelectOption[] = useMemo(() => {
    const list = eligibleTypes.length > 0
      ? eligibleTypes
      : balances.map((b) => ({
          ...b,
          hasBalance: true,
          isEligible: true,
          isSelectable: true,
          unavailableReason: null,
        }));

    return [
      { value: "", label: "-- Select a Leave Type --" },
      ...list.map((lt) => ({
        value: String(lt.leaveTypeID),
        label: `${lt.leaveTypeName} (${lt.leaveTypeCode})`,
        description: lt.isSelectable
          ? `${formatDays(lt.remainingDays, "long")} available · ${lt.isPaid ? "Paid" : "Unpaid"}`
          : (lt.unavailableReason || "Your leave balance has not been initialized. Please contact HR."),
        disabled: !lt.isSelectable,
        keywords: [lt.leaveTypeCode, lt.leaveTypeName],
      })),
    ];
  }, [eligibleTypes, balances]);

  // Form State
  const [leaveTypeId, setLeaveTypeId] = useState<number | "">("");
  const [dayType, setDayType] = useState<"FULL_DAY" | "HALF_DAY">("FULL_DAY");
  const [halfDayPeriod, setHalfDayPeriod] = useState<"FIRST_HALF" | "SECOND_HALF">("FIRST_HALF");
  const [startDate, setStartDate] = useState("");
  const [endDate, setEndDate] = useState("");
  const [leaveReason, setLeaveReason] = useState("");
  const [supportingDocumentPath, setSupportingDocumentPath] = useState("");
  const [uploadedFileName, setUploadedFileName] = useState("");

  // Feedback State
  const toast = useAppToast();
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);
  const [calculating, setCalculating] = useState(false);
  const [calcResult, setCalcResult] = useState<CalculationResult | null>(null);
  const [uploadingDoc, setUploadingDoc] = useState(false);

  const [isSubmitting, startSubmitting] = useTransition();
  const [isDrafting, startDrafting] = useTransition();

  const selectedType = useMemo(() => {
    if (!leaveTypeId) return null;
    const matchEligible = eligibleTypes.find((t) => t.leaveTypeID === leaveTypeId);
    if (matchEligible) return matchEligible;
    const matchBalance = balances.find((b) => b.leaveTypeID === leaveTypeId);
    if (matchBalance) {
      return {
        ...matchBalance,
        hasBalance: true,
        isEligible: true,
        isSelectable: true,
        unavailableReason: null,
      };
    }
    return null;
  }, [leaveTypeId, eligibleTypes, balances]);

  // Load Employee and Balance Profile
  useEffect(() => {
    let ignore = false;

    // Loads the data needed for fetch data.
    async function fetchData() {
      setLoading(true);
      setErrorMsg(null);
      try {
        const base = await getApiBaseUrl();
        const currentYear = new Date().getFullYear();
        const res = await fetch(`${base}/api/LeaveRequest/GetMyLeaveApplicationSummary?leaveYear=${currentYear}`, {
          method: "GET",
          credentials: "include",
        });

        if (!res.ok) {
          const text = await res.text();
          let errText = "Failed to load leave profile.";
          try {
            const parsed = JSON.parse(text);
            errText = parsed.message || parsed.error || errText;
          } catch {
            if (res.status === 404) {
              errText = "API endpoint /Leave/GetMyLeaveApplicationSummary was not found (404).";
            } else if (res.status === 401) {
              errText = "Access denied. Insufficient permissions for Leave Application.";
            }
          }
          throw new Error(errText);
        }

        const data = await res.json();
        if (ignore) return;

        if (data.employee) {
          setEmployee({
            employeeID: Number(data.employee.EmployeeID || data.employee.employeeID || 0),
            employeeNumber: String(data.employee.EmployeeNumber || data.employee.employeeNumber || ""),
            employeeName: String(data.employee.EmployeeName || data.employee.employeeName || ""),
            employeeEmail: String(data.employee.EmployeeEmail || data.employee.employeeEmail || ""),
            departmentName: String(data.employee.DepartmentName || data.employee.departmentName || ""),
            leaveYear: Number(data.employee.LeaveYear || data.employee.leaveYear || currentYear),
          });
        }

        if (Array.isArray(data.balances)) {
          const normalized: LeaveTypeBalance[] = data.balances.map((b: Record<string, unknown>) => ({
            leaveTypeID: Number(b.LeaveTypeID || b.leaveTypeID || 0),
            leaveTypeCode: String(b.LeaveTypeCode || b.leaveTypeCode || ""),
            leaveTypeName: String(b.LeaveTypeName || b.leaveTypeName || ""),
            defaultDays: Number(b.DefaultDays || b.defaultDays || 0),
            isPaid: Boolean(b.IsPaid ?? b.isPaid ?? true),
            allowHalfDay: Boolean(b.AllowHalfDay ?? b.allowHalfDay ?? true),
            requiresDocument: Boolean(b.RequiresDocument ?? b.requiresDocument ?? false),
            allowCarryForward: Boolean(b.AllowCarryForward ?? b.allowCarryForward ?? false),
            carryForwardDays: Number(b.CarryForwardDays || b.carryForwardDays || 0),
            allocatedDays: Number(b.AllocatedDays || b.allocatedDays || 0),
            carriedDays: Number(b.CarriedDays || b.carriedDays || 0),
            adjustedDays: Number(b.AdjustedDays || b.adjustedDays || 0),
            usedDays: Number(b.UsedDays || b.usedDays || 0),
            pendingDays: Number(b.PendingDays || b.pendingDays || 0),
            totalEntitlement: Number(b.TotalEntitlement || b.totalEntitlement || 0),
            remainingDays: Number(b.RemainingDays || b.remainingDays || 0),
          }));
          setBalances(normalized);
        }

        if (Array.isArray(data.leaveTypes)) {
          const normalizedTypes: EligibleLeaveType[] = data.leaveTypes.map((t: Record<string, unknown>) => ({
            leaveTypeID: Number(t.LeaveTypeID || t.leaveTypeID || 0),
            leaveTypeCode: String(t.LeaveTypeCode || t.leaveTypeCode || ""),
            leaveTypeName: String(t.LeaveTypeName || t.leaveTypeName || ""),
            description: t.Description != null || t.description != null ? String(t.Description ?? t.description) : undefined,
            isPaid: Boolean(t.IsPaid ?? t.isPaid ?? true),
            allowHalfDay: Boolean(t.AllowHalfDay ?? t.allowHalfDay ?? true),
            requiresDocument: Boolean(t.RequiresDocument ?? t.requiresDocument ?? false),
            allowCarryForward: Boolean(t.AllowCarryForward ?? t.allowCarryForward ?? false),
            defaultDays: Number(t.DefaultDays || t.defaultDays || 0),
            hasBalance: Boolean(t.HasBalance ?? t.hasBalance ?? false),
            isEligible: Boolean(t.IsEligible ?? t.isEligible ?? true),
            isSelectable: Boolean(t.IsSelectable ?? t.isSelectable ?? false),
            allocatedDays: Number(t.AllocatedDays || t.allocatedDays || 0),
            carriedDays: Number(t.CarriedDays || t.carriedDays || 0),
            adjustedDays: Number(t.AdjustedDays || t.adjustedDays || 0),
            usedDays: Number(t.UsedDays || t.usedDays || 0),
            pendingDays: Number(t.PendingDays || t.pendingDays || 0),
            totalEntitlement: Number(t.TotalEntitlement || t.totalEntitlement || 0),
            remainingDays: Number(t.RemainingDays || t.remainingDays || 0),
            unavailableReason: t.UnavailableReason != null || t.unavailableReason != null ? String(t.UnavailableReason ?? t.unavailableReason) : null,
          }));
          setEligibleTypes(normalizedTypes);
        } else {
          try {
            const typesRes = await fetch(`${base}/api/LeaveRequest/GetMyEligibleLeaveTypes?leaveYear=${currentYear}`, {
              method: "GET",
              credentials: "include",
            });
            if (typesRes.ok) {
              const typesData = await typesRes.json();
              if (Array.isArray(typesData)) {
                const normalizedTypes: EligibleLeaveType[] = typesData.map((t: Record<string, unknown>) => ({
                  leaveTypeID: Number(t.LeaveTypeID || t.leaveTypeID || 0),
                  leaveTypeCode: String(t.LeaveTypeCode || t.leaveTypeCode || ""),
                  leaveTypeName: String(t.LeaveTypeName || t.leaveTypeName || ""),
                  description: t.Description != null || t.description != null ? String(t.Description ?? t.description) : undefined,
                  isPaid: Boolean(t.IsPaid ?? t.isPaid ?? true),
                  allowHalfDay: Boolean(t.AllowHalfDay ?? t.allowHalfDay ?? true),
                  requiresDocument: Boolean(t.RequiresDocument ?? t.requiresDocument ?? false),
                  allowCarryForward: Boolean(t.AllowCarryForward ?? t.allowCarryForward ?? false),
                  defaultDays: Number(t.DefaultDays || t.defaultDays || 0),
                  hasBalance: Boolean(t.HasBalance ?? t.hasBalance ?? false),
                  isEligible: Boolean(t.IsEligible ?? t.isEligible ?? true),
                  isSelectable: Boolean(t.IsSelectable ?? t.isSelectable ?? false),
                  allocatedDays: Number(t.AllocatedDays || t.allocatedDays || 0),
                  carriedDays: Number(t.CarriedDays || t.carriedDays || 0),
                  adjustedDays: Number(t.AdjustedDays || t.adjustedDays || 0),
                  usedDays: Number(t.UsedDays || t.usedDays || 0),
                  pendingDays: Number(t.PendingDays || t.pendingDays || 0),
                  totalEntitlement: Number(t.TotalEntitlement || t.totalEntitlement || 0),
                  remainingDays: Number(t.RemainingDays || t.remainingDays || 0),
                  unavailableReason: t.UnavailableReason != null || t.unavailableReason != null ? String(t.UnavailableReason ?? t.unavailableReason) : null,
                }));
                setEligibleTypes(normalizedTypes);
              }
            }
          } catch {
            // Ignore fallback failure
          }
        }

        // If editRequestId is provided, load the draft request
        if (editRequestId) {
          const reqRes = await fetch(`${base}/api/LeaveRequest/GetMyLeaveRequestById?leaveRequestId=${editRequestId}`, {
            method: "GET",
            credentials: "include",
          });
          if (reqRes.ok) {
            const reqData = await reqRes.json();
            if (!ignore && reqData) {
              setLeaveTypeId(Number(reqData.LeaveTypeID || reqData.leaveTypeID));
              const isHD = Boolean(reqData.IsHalfDay ?? reqData.isHalfDay ?? false);
              const dType = String(reqData.DayType || reqData.dayType || (isHD ? "HALF_DAY" : "FULL_DAY"));
              setDayType(dType === "HALF_DAY" ? "HALF_DAY" : "FULL_DAY");
              if (reqData.HalfDayPeriod || reqData.halfDayPeriod) {
                setHalfDayPeriod(String(reqData.HalfDayPeriod || reqData.halfDayPeriod) as "FIRST_HALF" | "SECOND_HALF");
              }
              const sDate = String(reqData.StartDate || reqData.startDate || "").split("T")[0];
              const eDate = String(reqData.EndDate || reqData.endDate || "").split("T")[0];
              setStartDate(sDate);
              setEndDate(eDate);
              setLeaveReason(String(reqData.Reason || reqData.reason || reqData.LeaveReason || reqData.leaveReason || ""));
              const doc = String(reqData.AttachmentPath || reqData.attachmentPath || reqData.SupportingDocumentPath || reqData.supportingDocumentPath || "");
              if (doc) {
                setSupportingDocumentPath(doc);
                setUploadedFileName(doc);
              }
            }
          }
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Failed to load leave application data."));
        }
      } finally {
        if (!ignore) setLoading(false);
      }
    }

    void fetchData();

    return () => {
      ignore = true;
    };
  }, [loadKey, editRequestId]);

  // Recalculate working days whenever dates or dayType changes
  useEffect(() => {
    let ignore = false;

    if (!startDate || !endDate) {
      return;
    }

    if (startDate > endDate) {
      return;
    }

    // Calculates the result for calculate days from the available data.
    async function calculateDays() {
      setCalculating(true);
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveRequest/CalculateLeaveDays`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            startDate,
            endDate,
            isHalfDay: dayType === "HALF_DAY",
            dayType,
            halfDayPeriod: dayType === "HALF_DAY" ? halfDayPeriod : null,
          }),
        });

        if (res.ok) {
          const result: CalculationResult = await res.json();
          if (!ignore) {
            setCalcResult(result);
          }
        }
      } catch {
        // Calculation error handled gracefully
      } finally {
        if (!ignore) setCalculating(false);
      }
    }

    const timer = setTimeout(calculateDays, 300);
    return () => {
      ignore = true;
      clearTimeout(timer);
    };
  }, [startDate, endDate, dayType, halfDayPeriod]);

  // Handle Document Upload
  const handleFileUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;

    if (file.size > 5 * 1024 * 1024) {
      setErrorMsg("Supporting document size must not exceed 5 MB.");
      return;
    }

    const allowed = [".pdf", ".jpg", ".jpeg", ".png"];
    const ext = "." + file.name.split(".").pop()?.toLowerCase();
    if (!allowed.includes(ext)) {
      setErrorMsg("Only PDF, JPG, and PNG files are accepted.");
      return;
    }

    setUploadingDoc(true);
    setErrorMsg(null);

    try {
      const base = await getApiBaseUrl();
      const formData = new FormData();
      formData.append("file", file);

      const res = await fetch(`${base}/api/LeaveRequest/UploadSupportingDocument`, {
        method: "POST",
        credentials: "include",
        body: formData,
      });

      const data = await res.json();
      if (!res.ok) {
        throw new Error(data.message || "Failed to upload file.");
      }

      setSupportingDocumentPath(data.filePath);
      setUploadedFileName(data.fileName);
      setSuccessMsg("Supporting document uploaded successfully.");
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Error uploading file."));
    } finally {
      setUploadingDoc(false);
    }
  };

  // Form Submission or Draft Saving
  const handleSubmitOrDraft = async (submitNow: boolean) => {
    setErrorMsg(null);
    setSuccessMsg(null);

    if (!leaveTypeId) {
      setErrorMsg("Please select a leave type.");
      return;
    }

    if (selectedType && !selectedType.isSelectable) {
      setErrorMsg(
        selectedType.unavailableReason ||
          "Your leave balance has not been initialized. Please contact HR."
      );
      return;
    }

    if (!startDate || !endDate) {
      setErrorMsg("Start date and End date are required.");
      return;
    }

    if (startDate > endDate) {
      setErrorMsg("Start date cannot be after End date.");
      return;
    }

    const startYear = new Date(startDate).getFullYear();
    const endYear = new Date(endDate).getFullYear();
    if (startYear !== endYear) {
      setErrorMsg("Leave requests cannot cross leave years. Please create separate requests for each year.");
      return;
    }

    if (dayType === "HALF_DAY" && startDate !== endDate) {
      setErrorMsg("Half-day leave must start and end on the same calendar day.");
      return;
    }

    if (!leaveReason.trim()) {
      setErrorMsg("Please provide a reason for the leave request.");
      return;
    }

    if (submitNow && selectedType?.requiresDocument && !supportingDocumentPath) {
      setErrorMsg(`Supporting documentation is mandatory for ${selectedType.leaveTypeName} before submission.`);
      return;
    }

    const action = editRequestId ? "U" : "I";
    const body = {
      action,
      leaveRequestId: editRequestId ? Number(editRequestId) : null,
      leaveTypeId: Number(leaveTypeId),
      startDate,
      endDate,
      isHalfDay: dayType === "HALF_DAY",
      dayType,
      halfDayPeriod: dayType === "HALF_DAY" ? halfDayPeriod : null,
      reason: leaveReason.trim(),
      leaveReason: leaveReason.trim(),
      attachmentPath: supportingDocumentPath || null,
      supportingDocumentPath: supportingDocumentPath || null,
      isSubmit: submitNow,
    };

    const runner = submitNow ? startSubmitting : startDrafting;

    runner(async () => {
      try {
        const base = await getApiBaseUrl();
        const res = await fetch(`${base}/api/LeaveRequest/InsertOrUpdateLeaveRequest`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify(body),
        });

        const data = await res.json();
        if (!res.ok) {
          throw new Error(data.message || "Failed to process leave request.");
        }

        setSuccessMsg(
          submitNow
            ? `Leave request (${data.data?.requestNumber || "Submitted"}) submitted successfully for approval.`
            : `Leave request (${data.data?.requestNumber || "Draft"}) saved successfully.`
        );

        setTimeout(() => {
          router.push("/main/leave/my-requests");
        }, 1500);
      } catch (err: unknown) {
        setErrorMsg(normalizeApiError(err, "Error saving request."));
      }
    });
  };

  // Handles the reset workflow.
  const handleReset = () => {
    setLeaveTypeId("");
    setDayType("FULL_DAY");
    setHalfDayPeriod("FIRST_HALF");
    setStartDate("");
    setEndDate("");
    setLeaveReason("");
    setSupportingDocumentPath("");
    setUploadedFileName("");
    setCalcResult(null);
    setErrorMsg(null);
    setSuccessMsg(null);
  };

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.APPLY_LEAVE}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Dark Page Header */}
        <DarkPageHeader
          icon={<Calendar className="w-4 h-4 text-indigo-400" />}
          breadcrumbs={["Leave Management", "Apply Leave"]}
          pageTitle={editRequestId ? "Edit Leave Request" : "Submit Leave Application"}
          description="Submit leave requests, reserve eligible working days, and manage your quota"
          onRefresh={() => setLoadKey((k) => k + 1)}
          isRefreshing={loading}
          actions={
            <Link
              href="/main/leave/my-requests"
              className="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-slate-200 bg-slate-800 border border-slate-700 rounded-md hover:bg-slate-700 shadow-xs transition"
            >
              <ListFilter className="w-3 h-3 text-slate-400" />
              My Requests
            </Link>
          }
        />

        {/* Available Leave Balance Quota Cards */}
        <div className="space-y-1.5">
          <div className="flex items-center justify-between">
            <h2 className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-500 flex items-center gap-1.5">
              <Clock className="w-3.5 h-3.5 text-indigo-600" />
              Available Leave Balances ({employee?.leaveYear || new Date().getFullYear()})
            </h2>
            {employee && (
              <span className="text-[10px] sm:text-[11px] text-slate-500 font-medium">
                {employee.employeeName} ({employee.employeeNumber}) • {employee.departmentName || "General Staff"}
              </span>
            )}
          </div>

          {loading ? (
            <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-2">
              {[1, 2, 3, 4, 5].map((i) => (
                <div key={`skeleton-${i}`} className="bg-white p-2.5 rounded-lg border border-slate-200 shadow-xs animate-pulse h-16" />
              ))}
            </div>
          ) : (eligibleTypes.length === 0 && balances.length === 0) ? (
            /* Groups related information and controls into a visual section. */
            <AppCard className="p-3 text-center">
              <p className="text-xs text-slate-500">
                No leave policies are currently active. Please contact HR.
              </p>
            </AppCard>
          ) : (
            <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-2">
              {(eligibleTypes.length > 0 ? eligibleTypes : balances.map((b) => ({
                ...b,
                hasBalance: true,
                isEligible: true,
                isSelectable: true,
                unavailableReason: null,
              }))).map((bal, idx) => {
                const isSelected = bal.leaveTypeID === leaveTypeId;
                const isSelectable = bal.isSelectable;
                return (
                  <button
                    key={
                      bal.leaveTypeID != null
                        ? `leave-balance-${bal.leaveTypeID}`
                        : `leave-balance-index-${idx}`
                    }
                    type="button"
                    disabled={!isSelectable}
                    onClick={() => {
                      if (isSelectable) setLeaveTypeId(bal.leaveTypeID);
                    }}
                    className={`p-2 sm:p-2.5 rounded-lg border shadow-xs transition-all text-left ${
                      !isSelectable
                        ? "border-slate-200 bg-slate-50/70 opacity-60 cursor-not-allowed"
                        : isSelected
                        ? "cursor-pointer border-indigo-600 ring-2 ring-indigo-500/20 bg-indigo-50/40"
                        : "cursor-pointer border-slate-200 bg-white hover:border-slate-300 hover:bg-slate-50/50"
                    }`}
                  >
                    <div className="flex items-center justify-between">
                      <span className="text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider text-slate-600 truncate">
                        {bal.leaveTypeName}
                      </span>
                      {!isSelectable ? (
                        <span className="text-[8px] font-semibold text-slate-600 bg-slate-200 px-1 py-0.2 rounded shrink-0">
                          Not Init
                        </span>
                      ) : bal.requiresDocument ? (
                        <span className="text-[8px] font-semibold text-amber-700 bg-amber-50 px-1 py-0.2 rounded border border-amber-200 shrink-0">
                          Doc Req
                        </span>
                      ) : null}
                    </div>

                    <div className="mt-0.5 flex items-baseline justify-between">
                      <div>
                        {isSelectable ? (
                          <>
                            <span className="text-base sm:text-lg font-bold text-slate-900">
                              {formatQuantity(bal.remainingDays)}
                            </span>
                            <span className="text-[10px] text-slate-500 ml-1">left</span>
                          </>
                        ) : (
                          <span className="text-[11px] font-medium text-amber-800">
                            Uninitialized
                          </span>
                        )}
                      </div>
                      {isSelectable && bal.pendingDays > 0 && (
                        <span className="text-[10px] text-amber-600 font-medium">
                          {formatQuantity(bal.pendingDays)} pend
                        </span>
                      )}
                    </div>

                    <div className="mt-1 pt-1 border-t border-slate-100 text-[9px] sm:text-[10px] text-slate-400 flex justify-between">
                      {isSelectable ? (
                        <>
                          <span>Quota: {formatQuantity(bal.allocatedDays)}</span>
                          <span>Used: {formatQuantity(bal.usedDays)}</span>
                        </>
                      ) : (
                        <span className="text-slate-500 truncate" title={bal.unavailableReason || "Contact HR"}>
                          {bal.unavailableReason || "Contact HR to initialize"}
                        </span>
                      )}
                    </div>
                  </button>
                );
              })}
            </div>
          )}
        </div>

        {/* Main Application Form and Helpers */}
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-2 sm:gap-2.5 items-start">
          {/* Form Inputs (Left 2 Columns) */}
          <AppCard className="lg:col-span-2 p-2.5 sm:p-3 space-y-2.5">
            <h2 className="text-xs sm:text-sm font-bold text-slate-900 flex items-center gap-1.5 border-b border-slate-100 pb-2">
              <FileText className="w-3.5 h-3.5 text-indigo-600" />
              Leave Request Details
            </h2>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-2.5">
              {/* Leave Type Select */}
              <div className="md:col-span-2">
                <FormField label="Leave Type" required>
                  <SmartSelect
                    mode="auto"
                    options={leaveTypeOptions}
                    value={leaveTypeId ? String(leaveTypeId) : ""}
                    onValueChange={(val) => setLeaveTypeId(val ? Number(val) : "")}
                    placeholder="-- Select a Leave Type --"
                    searchPlaceholder="Search leave type..."
                    clearable={false}
                    ariaLabel="Select Leave Type"
                  />
                </FormField>
              </div>

              {/* Duration Type Segmented Control */}
              <div>
                <FormField label="Duration Type" required>
                  <div className="grid grid-cols-2 gap-1.5">
                    <button
                      type="button"
                      onClick={() => setDayType("FULL_DAY")}
                      className={`py-1 px-2.5 text-xs font-semibold rounded-md border transition-all ${
                        dayType === "FULL_DAY"
                          ? "bg-indigo-600 text-white border-indigo-600 shadow-xs"
                          : "bg-white text-slate-700 border-slate-300 hover:bg-slate-50"
                      }`}
                    >
                      Full Day(s)
                    </button>
                    <button
                      type="button"
                      disabled={Boolean(selectedType && !selectedType.allowHalfDay)}
                      onClick={() => {
                        setDayType("HALF_DAY");
                        if (startDate) setEndDate(startDate);
                      }}
                      className={`py-1 px-2.5 text-xs font-semibold rounded-md border transition-all ${
                        dayType === "HALF_DAY"
                          ? "bg-indigo-600 text-white border-indigo-600 shadow-xs"
                          : selectedType && !selectedType.allowHalfDay
                          ? "opacity-40 cursor-not-allowed bg-slate-100 text-slate-400 border-slate-200"
                          : "bg-white text-slate-700 border-slate-300 hover:bg-slate-50"
                      }`}
                    >
                      Half Day (0.5d)
                    </button>
                  </div>
                </FormField>
              </div>

              {/* Half Day Period Selector */}
              {dayType === "HALF_DAY" ? (
                <div className="animate-in fade-in">
                  <FormField label="Half-Day Period" required>
                    <select
                      value={halfDayPeriod}
                      onChange={(e) => setHalfDayPeriod(e.target.value as "FIRST_HALF" | "SECOND_HALF")}
                      className="w-full px-2.5 py-1.5 text-xs bg-white border border-slate-300 rounded-md text-slate-900 focus:outline-none focus:ring-1 focus:ring-indigo-500 focus:border-indigo-500 transition"
                    >
                      <option value="FIRST_HALF">First Half (Morning Session)</option>
                      <option value="SECOND_HALF">Second Half (Afternoon Session)</option>
                    </select>
                  </FormField>
                </div>
              ) : (
                <div className="hidden md:block" />
              )}

              {/* Start Date */}
              <div>
                <FormField label="Start Date" required>
                  <input
                    type="date"
                    value={startDate}
                    onChange={(e) => {
                      setStartDate(e.target.value);
                      if (dayType === "HALF_DAY") {
                        setEndDate(e.target.value);
                      }
                    }}
                    className="w-full px-2.5 py-1.5 text-xs bg-white border border-slate-300 rounded-md text-slate-900 focus:outline-none focus:ring-1 focus:ring-indigo-500 focus:border-indigo-500 transition"
                  />
                </FormField>
              </div>

              {/* End Date */}
              <div>
                <FormField label="End Date" required>
                  <input
                    type="date"
                    disabled={dayType === "HALF_DAY"}
                    value={endDate}
                    min={startDate}
                    onChange={(e) => setEndDate(e.target.value)}
                    className={`w-full px-2.5 py-1.5 text-xs bg-white border border-slate-300 rounded-md text-slate-900 focus:outline-none focus:ring-1 focus:ring-indigo-500 focus:border-indigo-500 transition ${
                      dayType === "HALF_DAY" ? "bg-slate-100 cursor-not-allowed opacity-75" : ""
                    }`}
                  />
                </FormField>
              </div>

              {/* Leave Reason Textarea */}
              <div className="md:col-span-2">
                <FormField label="Reason for Leave" required>
                  <TextArea
                    rows={2}
                    maxLength={1000}
                    value={leaveReason}
                    onChange={(e) => setLeaveReason(e.target.value)}
                    placeholder="Please state the purpose of your leave request clearly..."
                  />
                </FormField>
              </div>

              {/* Supporting Document Upload */}
              <div className="md:col-span-2">
                <FormField
                  label={
                    selectedType?.requiresDocument
                      ? "Supporting Documentation (Mandatory)"
                      : "Supporting Documentation (Optional)"
                  }
                  required={selectedType?.requiresDocument}
                  description="Accepted formats: PDF, JPG, PNG up to 5MB"
                >
                  {supportingDocumentPath ? (
                    <div className="flex items-center justify-between p-2 bg-indigo-50/50 border border-indigo-200 rounded-md">
                      <div className="flex items-center gap-2">
                        <FileCheck2 className="w-4 h-4 text-indigo-600" />
                        <div>
                          <p className="text-xs font-semibold text-indigo-900">{uploadedFileName}</p>
                          <p className="text-[10px] text-indigo-700">Document attached and verified</p>
                        </div>
                      </div>
                      <button
                        type="button"
                        onClick={() => {
                          setSupportingDocumentPath("");
                          setUploadedFileName("");
                        }}
                        className="text-slate-400 hover:text-red-600 p-1 text-[11px] font-semibold"
                      >
                        Remove
                      </button>
                    </div>
                  ) : (
                    <label className="flex items-center justify-center gap-2 p-2.5 border border-dashed border-slate-300 rounded-md hover:border-indigo-400 hover:bg-slate-50/50 transition cursor-pointer">
                      <UploadCloud className="w-4 h-4 text-slate-400" />
                      <span className="text-xs font-medium text-slate-700">
                        {uploadingDoc ? "Uploading..." : "Click to select a supporting file"}
                      </span>
                      <span className="text-[10px] text-slate-400">(Max 5MB)</span>
                      <input
                        type="file"
                        disabled={uploadingDoc}
                        onChange={handleFileUpload}
                        accept=".pdf,.jpg,.jpeg,.png"
                        className="hidden"
                      />
                    </label>
                  )}
                </FormField>
              </div>
            </div>

            {/* Action Buttons */}
            <div className="pt-2 border-t border-slate-100 flex flex-wrap items-center justify-between gap-2">
              <button
                type="button"
                onClick={handleReset}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs font-medium text-slate-600 hover:text-slate-900 transition"
              >
                <RotateCcw className="w-3.5 h-3.5" />
                Reset
              </button>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  disabled={isDrafting || isSubmitting}
                  onClick={() => handleSubmitOrDraft(false)}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 bg-white border border-slate-300 rounded-md hover:bg-slate-50 shadow-xs transition disabled:opacity-50"
                >
                  <Save className="w-3.5 h-3.5 text-slate-500" />
                  {isDrafting ? "Saving..." : "Save Draft"}
                </button>

                <button
                  type="button"
                  disabled={isSubmitting || isDrafting}
                  onClick={() => handleSubmitOrDraft(true)}
                  className="inline-flex items-center gap-1.5 px-3.5 py-1.5 text-xs font-semibold text-white bg-indigo-600 rounded-md hover:bg-indigo-700 shadow-xs transition disabled:opacity-50"
                >
                  <Send className="w-3.5 h-3.5" />
                  {isSubmitting ? "Submitting..." : "Submit for Approval"}
                </button>
              </div>
            </div>
          </AppCard>

          {/* Right Column: Live Calculation Breakdown & Policy Guidance */}
          <div className="space-y-2">
            {/* Calculation Breakdown Card */}
            <AppCard className="p-2.5 sm:p-3 space-y-1.5">
              <h3 className="text-xs sm:text-sm font-bold text-slate-900 flex items-center gap-1.5 border-b border-slate-100 pb-1">
                <Calculator className="w-3.5 h-3.5 text-indigo-600" />
                Calculation Breakdown
              </h3>

              {calculating ? (
                <div className="flex items-center justify-center p-4 text-xs text-slate-400 gap-1.5">
                  <RefreshCw className="w-3.5 h-3.5 animate-spin text-indigo-600" />
                  Calculating working days...
                </div>
              ) : calcResult ? (
                <div className="space-y-2">
                  <div className="p-2.5 bg-indigo-50/60 rounded-md border border-indigo-100 text-center">
                    <span className="text-[10px] uppercase font-semibold tracking-wider text-indigo-900">
                      Total Working Days Deducted
                    </span>
                    <p className="text-2xl font-bold text-indigo-600 mt-0.5">
                      {formatQuantity(calcResult.requestedDays)}{" "}
                      <span className="text-xs font-medium text-slate-500">
                        {calcResult.requestedDays === 1 ? "day" : "days"}
                      </span>
                    </p>
                  </div>

                  <div className="space-y-1 text-xs text-slate-600">
                    <div className="flex justify-between py-0.5 border-b border-slate-100">
                      <span>Calendar Span:</span>
                      <strong className="text-slate-900">{calcResult.totalDaysCount} day(s)</strong>
                    </div>
                    <div className="flex justify-between py-0.5 border-b border-slate-100">
                      <span>Weekends Excluded:</span>
                      <strong className="text-slate-900">{calcResult.nonWorkingDaysCount} day(s)</strong>
                    </div>
                    <div className="flex justify-between py-0.5 border-b border-slate-100">
                      <span>Official Holidays Excluded:</span>
                      <strong className="text-slate-900">{calcResult.holidaysCount} day(s)</strong>
                    </div>
                  </div>

                  {!calcResult.isValid && (
                    <div className="p-2 bg-red-50 border border-red-200 rounded-md text-xs text-red-800 font-medium">
                      {calcResult.message}
                    </div>
                  )}
                </div>
              ) : (
                <p className="text-xs text-slate-500 leading-relaxed">
                  Select leave dates on the left to preview net working days excluding weekends & holidays.
                </p>
              )}
            </AppCard>

            {/* Policy Reference Card */}
            <AppCard className="p-2.5 sm:p-3 space-y-1.5">
              <h3 className="text-xs sm:text-sm font-bold text-slate-900 flex items-center gap-1.5 border-b border-slate-100 pb-1">
                <Info className="w-3.5 h-3.5 text-indigo-600" />
                Policy Quick Reference
              </h3>

              {selectedType ? (
                <div className="space-y-1.5 text-xs text-slate-600">
                  <div className="flex items-center justify-between">
                    <span>Classification:</span>
                    <span
                      className={`font-semibold px-1.5 py-0.2 rounded text-[10px] ${
                        selectedType.isPaid
                          ? "bg-emerald-50 text-emerald-700 border border-emerald-200"
                          : "bg-amber-50 text-amber-700 border border-amber-200"
                      }`}
                    >
                      {selectedType.isPaid ? "Paid Leave" : "Unpaid / No-Pay"}
                    </span>
                  </div>

                  <div className="flex items-center justify-between">
                    <span>Half-Day Permitted:</span>
                    <strong className="text-slate-900">
                      {selectedType.allowHalfDay ? "Yes (0.5d)" : "No"}
                    </strong>
                  </div>

                  <div className="flex items-center justify-between">
                    <span>Medical Cert:</span>
                    <strong className="text-slate-900">
                      {selectedType.requiresDocument ? "Mandatory" : "Optional"}
                    </strong>
                  </div>

                  <div className="flex items-center justify-between">
                    <span>Annual Allowance:</span>
                    <strong className="text-slate-900">{formatDays(selectedType.defaultDays, "short")}/yr</strong>
                  </div>

                  <div className="flex items-center justify-between">
                    <span>Available Balance:</span>
                    <strong className="text-indigo-600 text-xs sm:text-sm font-bold">
                      {formatDays(selectedType.remainingDays, "long")}
                    </strong>
                  </div>
                </div>
              ) : (
                <p className="text-xs text-slate-500 leading-relaxed">
                  Select a leave type from the dropdown above to inspect document mandates, half-day allowance, and quota limits.
                </p>
              )}
            </AppCard>
          </div>
        </div>
      </PageShell>
    </AuthGuardAccess>
  );
}

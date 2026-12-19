"use client";
import { formatDisplayDateTime } from "@/utils/datetime";
// Renders the biometric logs page and coordinates its data-loading and user actions.

import React, { useState, useEffect, useCallback } from "react";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import AppCard from "@/components/layout/AppCard";
import AppAlert from "@/components/feedback/AppAlert";
import StatusBadge from "@/components/feedback/StatusBadge";
import DataTable, { ColumnDef } from "@/components/data/DataTable";
import { FormDialog } from "@/components/dialogs/FormDialog";
import { DetailsDialog } from "@/components/dialogs/DetailsDialog";
import TextArea from "@/components/forms/TextArea";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import { ACCESS_ID } from "@/utils/access";
import { getApiBaseUrl } from "@/app/login/action";
import { normalizeApiError } from "@/utils/error";
import { useAppToast } from "@/Contexts/ToastContext";
import {
  Fingerprint,
  Upload,
  RefreshCw,
  Search,
  CheckCircle2,
  AlertCircle,
  AlertTriangle,
  HelpCircle,
  ArrowDownLeft,
  ArrowUpRight,
} from "lucide-react";

interface BiometricLog {
  logID: number;
  sourceRecordID: string | null;
  biometricEmployeeCode: string;
  employeeID: number | null;
  employeeNumber: string | null;
  employeeName: string | null;
  punchTime: string;
  punchType: string | null;
  deviceID: string | null;
  deviceName: string | null;
  location: string | null;
  verificationMethod: string | null;
  isProcessed: boolean;
  processedTime: string | null;
  processingErrorMessage: string | null;
  isMatched: boolean;
  createdDate: string;
}

interface UnmatchedCode {
  biometricEmployeeCode: string;
  punchCount: number;
  firstPunchTime: string | null;
  lastPunchTime: string | null;
  sampleDeviceId: string | null;
  sampleLocation: string | null;
}

// Renders the biometric logs page interface and coordinates its data and user interactions.
export default function BiometricLogsPage() {
  const [logs, setLogs] = useState<BiometricLog[]>([]);
  const [totalCount, setTotalCount] = useState<number>(0);
  const [loading, setLoading] = useState<boolean>(true);
  const [isRefreshing, setIsRefreshing] = useState<boolean>(false);
  const [refreshTrigger, setRefreshTrigger] = useState<number>(0);
  const toast = useAppToast();
  const setErrorMsg = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMsg = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters
  const [searchText, setSearchText] = useState<string>("");
  const [startDate, setStartDate] = useState<string>("");
  const [endDate, setEndDate] = useState<string>("");
  const [filterProcessed, setFilterProcessed] = useState<string>("ALL");
  const [filterMatched, setFilterMatched] = useState<string>("ALL");
  const [pageNumber, setPageNumber] = useState<number>(1);
  const pageSize = 50;

  // Import Modal State
  const [isImportModalOpen, setIsImportModalOpen] = useState<boolean>(false);
  const [importJsonInput, setImportJsonInput] = useState<string>("");
  const [isImporting, setIsImporting] = useState<boolean>(false);
  const [importModalError, setImportModalError] = useState<string | null>(null);

  // Unmatched Modal State
  const [isUnmatchedModalOpen, setIsUnmatchedModalOpen] = useState<boolean>(false);
  const [unmatchedCodes, setUnmatchedCodes] = useState<UnmatchedCode[]>([]);
  const [loadingUnmatched, setLoadingUnmatched] = useState<boolean>(false);

  // Handles the refresh workflow.
  const handleRefresh = () => {
    setIsRefreshing(true);
    setRefreshTrigger((prev) => prev + 1);
  };

  useEffect(() => {
    let ignore = false;

    // Loads the data needed for load.
    async function load() {
      try {
        setLoading(true);
        const baseUrl = await getApiBaseUrl();
        const params = new URLSearchParams();
        if (startDate) params.append("startDate", startDate);
        if (endDate) params.append("endDate", endDate);
        if (searchText.trim()) params.append("searchText", searchText.trim());
        if (filterProcessed === "YES") params.append("isProcessed", "true");
        if (filterProcessed === "NO") params.append("isProcessed", "false");
        if (filterMatched === "YES") params.append("isMatched", "true");
        if (filterMatched === "NO") params.append("isMatched", "false");
        params.append("pageNumber", pageNumber.toString());
        params.append("pageSize", pageSize.toString());

        const res = await fetch(`${baseUrl}/api/BiometricLog/GetBiometricPunchLogList?${params.toString()}`, {
          method: "GET",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
        });

        if (!res.ok) {
          throw new Error(`Failed to load biometric logs (${res.status})`);
        }

        const json = await res.json();
        const rawData = Array.isArray(json.data) ? json.data : [];
        if (!ignore) {
          setLogs(
            rawData.map((item: Record<string, unknown>) => ({
              logID: Number(item.logID ?? item.LogID),
              sourceRecordID: item.sourceRecordID ? String(item.sourceRecordID) : null,
              biometricEmployeeCode: String(item.biometricEmployeeCode ?? item.BiometricEmployeeCode ?? ""),
              employeeID: item.employeeID != null ? Number(item.employeeID) : null,
              employeeNumber: item.employeeNumber ? String(item.employeeNumber) : null,
              employeeName: item.employeeName ? String(item.employeeName) : null,
              punchTime: String(item.punchTime ?? item.PunchTime ?? ""),
              punchType: item.punchType ? String(item.punchType) : null,
              deviceID: item.deviceID ? String(item.deviceID) : null,
              deviceName: item.deviceName ? String(item.deviceName) : null,
              location: item.location ? String(item.location) : null,
              verificationMethod: item.verificationMethod ? String(item.verificationMethod) : null,
              isProcessed: Boolean(item.isProcessed ?? item.IsProcessed),
              processedTime: item.processedTime ? String(item.processedTime) : null,
              processingErrorMessage: item.processingErrorMessage ? String(item.processingErrorMessage) : null,
              isMatched: Boolean(item.isMatched ?? item.IsMatched),
              createdDate: String(item.createdDate ?? item.CreatedDate ?? ""),
            }))
          );
          setTotalCount(Number(json.totalCount ?? 0));
        }
      } catch (err: unknown) {
        if (!ignore) {
          setErrorMsg(normalizeApiError(err, "Error loading biometric logs."));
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
  }, [startDate, endDate, searchText, filterProcessed, filterMatched, pageNumber, refreshTrigger]);

  // Loads the data needed for load unmatched codes.
  const loadUnmatchedCodes = async () => {
    setIsUnmatchedModalOpen(true);
    setLoadingUnmatched(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/BiometricLog/GetUnmatchedBiometricCodes`, {
        method: "GET",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
      });
      if (!res.ok) throw new Error("Failed to load unmatched codes.");
      const json = await res.json();
      const rawData = Array.isArray(json.data) ? json.data : [];
      setUnmatchedCodes(
        rawData.map((item: Record<string, unknown>) => ({
          biometricEmployeeCode: String(item.biometricEmployeeCode ?? item.BiometricEmployeeCode ?? ""),
          punchCount: Number(item.punchCount ?? item.PunchCount ?? 0),
          firstPunchTime: item.firstPunchTime ? String(item.firstPunchTime) : null,
          lastPunchTime: item.lastPunchTime ? String(item.lastPunchTime) : null,
          sampleDeviceId: item.sampleDeviceId ? String(item.sampleDeviceId) : null,
          sampleLocation: item.sampleLocation ? String(item.sampleLocation) : null,
        }))
      );
    } catch (err: unknown) {
      setErrorMsg(normalizeApiError(err, "Failed to load unmatched codes."));
    } finally {
      setLoadingUnmatched(false);
    }
  };

  // Handles the import submit workflow.
  const handleImportSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setImportModalError(null);

    let punches: Array<Record<string, unknown>> = [];
    try {
      const trimmed = importJsonInput.trim();
      if (!trimmed) {
        setImportModalError("Please paste or provide JSON punch records.");
        return;
      }
      const parsed = JSON.parse(trimmed);
      punches = Array.isArray(parsed) ? parsed : [parsed];
    } catch {
      setImportModalError("Invalid JSON format. Expected an array of punch objects.");
      return;
    }

    if (punches.length === 0) {
      setImportModalError("At least one punch record is required.");
      return;
    }

    setIsImporting(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/BiometricLog/ImportBiometricPunchLogs`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({ punches }),
      });

      const json = await res.json();
      if (!res.ok || json.success === false) {
        throw new Error(json.message || "Failed to import biometric punch logs.");
      }

      setSuccessMsg(json.message || "Biometric punch logs imported successfully.");
      setIsImportModalOpen(false);
      setImportJsonInput("");
      handleRefresh();
    } catch (err: unknown) {
      setImportModalError(normalizeApiError(err, "Error importing punch logs."));
    } finally {
      setIsImporting(false);
    }
  };

  const sampleJsonTemplate = `[
  {
    "sourceRecordId": "DEVICE_PUNCH_001",
    "biometricEmployeeCode": "BIO_EMP_01",
    "punchTime": "${new Date().toISOString().slice(0, 10)} 08:30:00",
    "punchType": "IN",
    "deviceId": "DEV_MAIN_GATE",
    "deviceName": "Main Entrance Turnstile",
    "location": "Headquarters Gate 1",
    "verificationMethod": "FINGERPRINT"
  },
  {
    "sourceRecordId": "DEVICE_PUNCH_002",
    "biometricEmployeeCode": "BIO_EMP_01",
    "punchTime": "${new Date().toISOString().slice(0, 10)} 17:30:00",
    "punchType": "OUT",
    "deviceId": "DEV_MAIN_GATE",
    "deviceName": "Main Entrance Turnstile",
    "location": "Headquarters Gate 1",
    "verificationMethod": "FINGERPRINT"
  }
]`;

  const columns: ColumnDef<BiometricLog>[] = [
    {
      key: "punchTime",
      header: "Punch Time",
      render: (log) => (
        <span className="font-mono text-[11px] text-slate-900 whitespace-nowrap">
          {formatDisplayDateTime(log.punchTime)}
        </span>
      ),
    },
    {
      key: "biometricEmployeeCode",
      header: "Biometric Code",
      render: (log) => (
        <span className="font-mono text-[11px] font-semibold px-2 py-0.5 rounded bg-slate-100 text-slate-800 border border-slate-200 whitespace-nowrap">
          {log.biometricEmployeeCode}
        </span>
      ),
    },
    {
      key: "employee",
      header: "Employee",
      render: (log) => (
        log.isMatched && log.employeeName ? (
          <div className="flex flex-col whitespace-nowrap">
            <span className="font-medium text-slate-900 leading-tight">{log.employeeName}</span>
            <span className="text-[10px] text-slate-500 font-mono">{log.employeeNumber}</span>
          </div>
        ) : (
          <span className="inline-flex items-center gap-1 text-[10px] font-medium text-amber-700 bg-amber-50 px-2 py-0.5 rounded border border-amber-200 whitespace-nowrap">
            <AlertTriangle className="w-3 h-3 text-amber-600" />
            Unmatched Code
          </span>
        )
      ),
    },
    {
      key: "punchType",
      header: "Direction",
      render: (log) => (
        log.punchType?.toUpperCase() === "IN" ? (
          <span className="inline-flex items-center gap-0.5 text-[10px] font-semibold px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-700 border border-emerald-200 whitespace-nowrap">
            <ArrowDownLeft className="w-3 h-3 text-emerald-600" />
            IN
          </span>
        ) : log.punchType?.toUpperCase() === "OUT" ? (
          <span className="inline-flex items-center gap-0.5 text-[10px] font-semibold px-2 py-0.5 rounded-full bg-blue-50 text-blue-700 border border-blue-200 whitespace-nowrap">
            <ArrowUpRight className="w-3 h-3 text-blue-600" />
            OUT
          </span>
        ) : (
          <span className="text-slate-400 text-[11px] whitespace-nowrap">Auto / Any</span>
        )
      ),
    },
    {
      key: "deviceLocation",
      header: "Device & Location",
      render: (log) => (
        <div className="flex flex-col max-w-[200px]">
          <span className="text-slate-800 font-medium truncate">
            {log.deviceName || log.deviceID || "Default Terminal"}
          </span>
          <span className="text-[10px] text-slate-500 truncate">
            {log.location || "On-Premises"}
          </span>
        </div>
      ),
    },
    {
      key: "verificationMethod",
      header: "Method",
      render: (log) => (
        <span className="text-[11px] text-slate-600 whitespace-nowrap">
          {log.verificationMethod || "FINGERPRINT"}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      render: (log) => (
        log.isProcessed ? (
          <StatusBadge status="ACTIVE" label="Reconciled" dot size="sm" />
        ) : log.processingErrorMessage ? (
          <span
            className="inline-flex items-center gap-1 text-[10px] font-medium text-rose-700 bg-rose-50 px-2 py-0.5 rounded-full border border-rose-200 cursor-help whitespace-nowrap"
            title={log.processingErrorMessage}
          >
            <AlertCircle className="w-3 h-3 text-rose-600" />
            Error
          </span>
        ) : (
          <StatusBadge status="PENDING" label="Pending" dot size="sm" />
        )
      ),
    },
    {
      key: "sourceRecordID",
      header: "Source Ref",
      render: (log) => (
        <span className="text-[10px] font-mono text-slate-400 whitespace-nowrap truncate max-w-[120px] block" title={log.sourceRecordID || ""}>
          {log.sourceRecordID || "—"}
        </span>
      ),
    },
  ];

  return (
    /* Restricts this page to users with the required access permission. */
    <AuthGuardAccess requiredPermission={ACCESS_ID.BIOMETRIC_LOGS}>
      {/* Provides the shared page layout, spacing, and responsive structure. */}
      <PageShell>
        {/* Displays the page identity, navigation context, refresh control, and primary actions. */}
        <DarkPageHeader
          icon={<Fingerprint className="w-4 h-4" />}
          breadcrumbs={["Attendance", "Biometric Punch Logs"]}
          pageTitle="Biometric Punch Logs"
          description="Import, inspect, and monitor raw biometric device punch logs and employee mappings."
          onRefresh={handleRefresh}
          isRefreshing={isRefreshing}
          actions={
            <div className="flex items-center gap-2">
              <SecondaryButton
                onClick={loadUnmatchedCodes}
                className="text-xs h-8 text-amber-700 bg-amber-50 hover:bg-amber-100 border-amber-200"
              >
                <HelpCircle className="w-3.5 h-3.5 mr-1" />
                Unmatched Codes
              </SecondaryButton>
              <PrimaryButton
                onClick={() => setIsImportModalOpen(true)}
                className="text-xs h-8"
              >
                <Upload className="w-3.5 h-3.5 mr-1" />
                Import Punches
              </PrimaryButton>
            </div>
          }
        />


        {/* ── Filters Bar ─────────────────────────────────────────── */}
        <AppCard className="p-3">
          <div className="flex flex-wrap items-center gap-2.5">
            <div className="relative flex-1 min-w-[200px]">
              <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
              <input
                type="text"
                placeholder="Search employee, biometric code, device, location..."
                value={searchText}
                onChange={(e) => setSearchText(e.target.value)}
                className="w-full pl-8 pr-3 py-1.5 border border-slate-200 rounded-lg text-xs focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <div className="flex items-center gap-1 text-xs text-slate-500">
              <span>From:</span>
              <input
                type="date"
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
                className="px-2 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <div className="flex items-center gap-1 text-xs text-slate-500">
              <span>To:</span>
              <input
                type="date"
                value={endDate}
                onChange={(e) => setEndDate(e.target.value)}
                className="px-2 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <select
              value={filterProcessed}
              onChange={(e) => setFilterProcessed(e.target.value)}
              className="px-2.5 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
            >
              <option value="ALL">All Processing</option>
              <option value="YES">Processed</option>
              <option value="NO">Unprocessed</option>
            </select>

            <select
              value={filterMatched}
              onChange={(e) => setFilterMatched(e.target.value)}
              className="px-2.5 py-1.5 border border-slate-200 rounded-lg text-xs bg-white text-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-500"
            >
              <option value="ALL">All Mappings</option>
              <option value="YES">Matched Employee</option>
              <option value="NO">Unmatched Code</option>
            </select>

            {(searchText || startDate || endDate || filterProcessed !== "ALL" || filterMatched !== "ALL") && (
              <button
                type="button"
                onClick={() => {
                  setSearchText("");
                  setStartDate("");
                  setEndDate("");
                  setFilterProcessed("ALL");
                  setFilterMatched("ALL");
                  setPageNumber(1);
                }}
                className="text-[11px] text-blue-600 hover:text-blue-800 underline px-1 cursor-pointer"
              >
                Reset
              </button>
            )}
          </div>
        </AppCard>

        {/* ── Table Container ─────────────────────────────────────── */}
        <DataTable<BiometricLog>
          data={logs}
          columns={columns}
          isLoading={loading}
          rowKey={(log, idx) => `bio-log-${log.logID ?? idx}-${idx}`}
          emptyTitle="No punch logs found"
          emptyDescription={
            searchText || startDate || endDate
              ? "Try adjusting your filters or date range."
              : "Click 'Import Punches' to import biometric punch records."
          }
        />

        {/* Pagination Footer */}
        <div className="flex items-center justify-between px-3 py-2 bg-slate-50 border border-slate-200 rounded-lg text-xs text-slate-500">
          <span>
            Showing {logs.length} of {totalCount} records (Page {pageNumber})
          </span>
          <div className="flex items-center gap-1">
            <SecondaryButton
              size="sm"
              disabled={pageNumber <= 1}
              onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
            >
              Previous
            </SecondaryButton>
            <SecondaryButton
              size="sm"
              disabled={logs.length < pageSize}
              onClick={() => setPageNumber((p) => p + 1)}
            >
              Next
            </SecondaryButton>
          </div>
        </div>

        {/* ── Import Punches Modal ───────────────────────────────── */}
        <FormDialog
          open={isImportModalOpen}
          onOpenChange={setIsImportModalOpen}
          title="Import Biometric Punches"
          description="Import punch events from external terminal logs or backup payloads"
          onSubmit={handleImportSubmit}
          isSubmitting={isImporting}
          submitLabel={isImporting ? "Importing..." : "Confirm Import"}
          maxWidth="max-w-2xl"
        >
          <div className="space-y-3">
            {importModalError && (
              <AppAlert variant="error" title="Error" message={importModalError} />
            )}

            <div>
              <div className="flex items-center justify-between mb-1">
                <label className="text-xs font-medium text-slate-700">JSON Punch Records Array</label>
                <button
                  type="button"
                  onClick={() => setImportJsonInput(sampleJsonTemplate)}
                  className="text-[11px] text-blue-600 hover:underline cursor-pointer"
                >
                  Fill Sample Data
                </button>
              </div>
              <TextArea
                rows={12}
                value={importJsonInput}
                onChange={(e) => setImportJsonInput(e.target.value)}
                placeholder="Paste JSON array containing punches..."
                className="font-mono text-xs bg-slate-50"
              />
              <p className="text-[10px] text-slate-400 mt-1">
                Required fields per punch: <code className="font-semibold text-slate-600">biometricEmployeeCode</code> and <code className="font-semibold text-slate-600">punchTime</code>. Duplicates are automatically suppressed by SourceRecordID or composite key.
              </p>
            </div>
          </div>
        </FormDialog>

        {/* ── Unmatched Codes Modal ──────────────────────────────── */}
        <DetailsDialog
          open={isUnmatchedModalOpen}
          onOpenChange={setIsUnmatchedModalOpen}
          title="Unmatched Biometric Employee Codes"
          description="Terminal codes received with no matching BiometricEmployeeCode in Employee Profiles"
          maxWidth="max-w-2xl"
        >
          {loadingUnmatched ? (
            <div className="py-8 text-center text-slate-400 flex flex-col items-center justify-center gap-2">
              <RefreshCw className="w-5 h-5 animate-spin text-amber-500" />
              <span>Loading unmatched codes...</span>
            </div>
          ) : unmatchedCodes.length === 0 ? (
            <div className="py-8 text-center text-slate-400 flex flex-col items-center justify-center gap-2">
              <CheckCircle2 className="w-8 h-8 text-emerald-500" />
              <span className="font-semibold text-slate-700">All biometric codes are matched!</span>
              <span className="text-xs text-slate-400">
                Every imported punch corresponds to an active employee profile.
              </span>
            </div>
          ) : (
            <div className="space-y-3">
              <div className="p-2.5 rounded-lg bg-amber-50/70 border border-amber-200 text-xs text-amber-900">
                Found <strong>{unmatchedCodes.length}</strong> distinct biometric code(s) recorded by terminals that have not yet been assigned to an employee profile in <strong>Human Resources → Employees</strong>.
              </div>

              <div className="overflow-x-auto rounded-lg border border-slate-200">
                <table className="w-full text-left text-xs border-collapse">
                  <thead className="bg-slate-50 text-[11px] font-semibold text-slate-600 border-b border-slate-200">
                    <tr>
                      <th className="px-3 py-2">Biometric Code</th>
                      <th className="px-3 py-2 text-center">Punches</th>
                      <th className="px-3 py-2">First Recorded</th>
                      <th className="px-3 py-2">Last Recorded</th>
                      <th className="px-3 py-2">Sample Device</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {unmatchedCodes.map((item, i) => (
                      <tr
                        key={
                          item.biometricEmployeeCode != null
                            ? `unmatched-${item.biometricEmployeeCode}`
                            : `unmatched-index-${i}`
                        }
                        className="hover:bg-slate-50"
                      >
                        <td className="px-3 py-2 font-mono font-semibold text-slate-800">
                          {item.biometricEmployeeCode}
                        </td>
                        <td className="px-3 py-2 text-center font-semibold text-blue-600">
                          {item.punchCount}
                        </td>
                        <td className="px-3 py-2 text-[11px] text-slate-600">
                          {item.firstPunchTime || "—"}
                        </td>
                        <td className="px-3 py-2 text-[11px] text-slate-600">
                          {item.lastPunchTime || "—"}
                        </td>
                        <td className="px-3 py-2 text-[11px] text-slate-600">
                          {item.sampleDeviceId || item.sampleLocation || "—"}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </DetailsDialog>
      </PageShell>
    </AuthGuardAccess>
  );
}

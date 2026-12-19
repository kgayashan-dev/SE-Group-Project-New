"use client";
// Provides the reusable reports page shell interface used across the frontend.

import React, { useState, useEffect } from "react";
import { History, FileText } from "lucide-react";
import PageShell from "@/components/layout/PageShell";
import DarkPageHeader from "@/components/DarkPageHeader";
import { useAppToast } from "@/Contexts/ToastContext";
import ReportExportHistoryModal from "./ReportExportHistoryModal";
import { ReportExportHistoryItem } from "./types";
import { getApiBaseUrl } from "@/app/login/action";

interface ReportsPageShellProps {
  pageTitle: string;
  breadcrumbs: string[];
  description: string;
  icon?: React.ReactNode;
  alertMessage?: { type: "success" | "error" | "info"; text: string } | null;
  onDismissAlert?: () => void;
  onRefresh?: () => void;
  children: React.ReactNode;
}

// Renders the reports page shell interface and coordinates its data and user interactions.
export default function ReportsPageShell({
  pageTitle,
  breadcrumbs,
  description,
  icon,
  alertMessage,
  onDismissAlert,
  onRefresh,
  children,
}: ReportsPageShellProps) {
  const [isHistoryOpen, setIsHistoryOpen] = useState(false);
  const [history, setHistory] = useState<ReportExportHistoryItem[]>([]);
  const [isLoadingHistory, setIsLoadingHistory] = useState(false);
  const toast = useAppToast();

  useEffect(() => {
    if (alertMessage) {
      if (alertMessage.type === "success") {
        toast.success(alertMessage.text);
      } else if (alertMessage.type === "info") {
        toast.info(alertMessage.text);
      } else {
        toast.error(alertMessage.text);
      }
      onDismissAlert?.();
    }
  }, [alertMessage, toast, onDismissAlert]);

  // Loads the data needed for load export history.
  const loadExportHistory = async () => {
    setIsLoadingHistory(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/EnterpriseReports/exports/history?limit=50`, {
        credentials: "include",
        headers: { "Content-Type": "application/json" },
      });
      if (res.ok) {
        const json = await res.json();
        setHistory(Array.isArray(json.data) ? json.data : []);
      }
    } catch {
      // Background history loading errors ignored
    } finally {
      setIsLoadingHistory(false);
    }
  };

  // Handles the open history workflow.
  const handleOpenHistory = () => {
    setIsHistoryOpen(true);
    loadExportHistory();
  };

  return (
    /* Provides the shared page layout, spacing, and responsive structure. */
    <PageShell>
      {/* Dark Page Header */}
      <DarkPageHeader
        icon={icon || <FileText className="w-4 h-4 text-blue-400" />}
        breadcrumbs={breadcrumbs}
        pageTitle={pageTitle}
        description={description}
        onRefresh={onRefresh}
        actions={
          <button
            type="button"
            onClick={handleOpenHistory}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-semibold rounded-lg bg-slate-800 text-slate-200 hover:bg-slate-700 hover:text-white border border-slate-700 transition"
          >
            <History className="w-3.5 h-3.5 text-blue-400" />
            <span>Export History</span>
          </button>
        }
      />


      {/* Content */}
      <div className="space-y-4">{children}</div>

      {/* Export History Modal */}
      <ReportExportHistoryModal
        isOpen={isHistoryOpen}
        onClose={() => setIsHistoryOpen(false)}
        history={history}
        isLoading={isLoadingHistory}
        onRefresh={loadExportHistory}
      />
    </PageShell>
  );
}

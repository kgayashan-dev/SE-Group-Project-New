"use client";
// Provides the reusable report empty state interface used across the frontend.

import React from "react";
import { FileSearch, AlertCircle, ShieldAlert, Loader2, RefreshCw } from "lucide-react";

interface ReportEmptyStateProps {
  type: "select-report" | "no-data" | "loading" | "access-denied" | "error";
  title?: string;
  message?: string;
  correlationId?: string;
  onRetry?: () => void;
}

// Renders the report empty state interface and coordinates its data and user interactions.
export default function ReportEmptyState({
  type,
  title,
  message,
  correlationId,
  onRetry,
}: ReportEmptyStateProps) {
  if (type === "loading") {
    return (
      <div className="flex flex-col items-center justify-center py-8 px-3 text-center bg-white rounded-lg border border-slate-200">
        <Loader2 className="w-10 h-10 text-blue-600 animate-spin mb-3" />
        <h4 className="text-sm font-semibold text-slate-800">
          {title || "Generating Report Preview..."}
        </h4>
        <p className="text-xs text-slate-500 max-w-sm mt-1">
          {message || "Querying authorized dataset, applying data scoping and column security masking."}
        </p>
      </div>
    );
  }

  if (type === "select-report") {
    return (
      <div className="flex flex-col items-center justify-center py-8 px-3 text-center bg-white rounded-lg border border-dashed border-slate-300">
        <div className="w-12 h-12 rounded-full bg-blue-50 text-blue-600 flex items-center justify-center mb-3">
          <FileSearch className="w-6 h-6" />
        </div>
        <h4 className="text-sm font-semibold text-slate-800">
          {title || "Select a Report"}
        </h4>
        <p className="text-xs text-slate-500 max-w-sm mt-1">
          {message || "Choose a report from the catalogue above to configure filters and preview results."}
        </p>
      </div>
    );
  }

  if (type === "access-denied") {
    return (
      <div className="flex flex-col items-center justify-center py-8 px-3 text-center bg-white rounded-lg border border-rose-200 bg-rose-50/20">
        <div className="w-12 h-12 rounded-full bg-rose-100 text-rose-600 flex items-center justify-center mb-3">
          <ShieldAlert className="w-6 h-6" />
        </div>
        <h4 className="text-sm font-semibold text-slate-900">
          {title || "Access Restricted"}
        </h4>
        <p className="text-xs text-slate-600 max-w-md mt-1">
          {message || "You do not have permission to view this report. Please contact your administrator if you require access."}
        </p>
        {correlationId && (
          <p className="text-[11px] font-mono text-slate-400 mt-2">
            Reference ID: {correlationId}
          </p>
        )}
      </div>
    );
  }

  if (type === "error") {
    return (
      <div className="flex flex-col items-center justify-center py-8 px-3 text-center bg-white rounded-lg border border-rose-200">
        <div className="w-12 h-12 rounded-full bg-rose-50 text-rose-600 flex items-center justify-center mb-3">
          <AlertCircle className="w-6 h-6" />
        </div>
        <h4 className="text-sm font-semibold text-slate-900">
          {title || "Unable to Load Report"}
        </h4>
        <p className="text-xs text-slate-600 max-w-md mt-1">
          {message || "An error occurred while generating this report. Please check your filter values and try again."}
        </p>
        {correlationId && (
          <p className="text-[11px] font-mono text-slate-400 mt-2">
            Reference ID: {correlationId}
          </p>
        )}
        {onRetry && (
          <button
            type="button"
            onClick={onRetry}
            className="mt-4 inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 bg-slate-100 hover:bg-slate-200 rounded-lg transition"
          >
            <RefreshCw className="w-3.5 h-3.5" />
            Retry Query
          </button>
        )}
      </div>
    );
  }

  // "no-data"
  return (
    <div className="flex flex-col items-center justify-center py-8 px-3 text-center bg-white rounded-lg border border-slate-200">
      <div className="w-12 h-12 rounded-full bg-amber-50 text-amber-600 flex items-center justify-center mb-3">
        <FileSearch className="w-6 h-6" />
      </div>
      <h4 className="text-sm font-semibold text-slate-800">
        {title || "No Records Found"}
      </h4>
      <p className="text-xs text-slate-500 max-w-md mt-1">
        {message || "No records matched your selected criteria. Try selecting a broader date range or clearing filters."}
      </p>
    </div>
  );
}

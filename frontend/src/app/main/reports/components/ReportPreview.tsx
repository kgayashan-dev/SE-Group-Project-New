"use client";
// Provides the reusable report preview interface used across the frontend.

import React from "react";
import { ReportDefinition, ReportResult } from "./types";
import ReportExportActions from "./ReportExportActions";
import ReportResultsTable from "./ReportResultsTable";
import ReportEmptyState from "./ReportEmptyState";

interface ReportPreviewProps {
  report: ReportDefinition | null;
  data: ReportResult | null;
  isRunning: boolean;
  exportingFormat: string | null;
  onExport: (format: "PDF" | "EXCEL" | "CSV") => void;
  onPageChange: (newPage: number) => void;
  onPageSizeChange?: (newSize: number) => void;
  errorMessage?: string | null;
  onRetry?: () => void;
}

// Renders the report preview interface and coordinates its data and user interactions.
export default function ReportPreview({
  report,
  data,
  isRunning,
  exportingFormat,
  onExport,
  onPageChange,
  onPageSizeChange,
  errorMessage,
  onRetry,
}: ReportPreviewProps) {
  if (!report) {
    return <ReportEmptyState type="select-report" />;
  }

  return (
    <div className="space-y-2">
      {/* Action / Toolbar Header above table */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
        <div>
          <h3 className="text-sm font-bold text-slate-900">{report.reportName}</h3>
          <p className="text-xs text-slate-500">
            {data ? (
              <span>
                Found <strong>{data.totalCount}</strong> records matching criteria
              </span>
            ) : (
              "Configure filters above and click 'Run Report' to preview data"
            )}
          </p>
        </div>

        {/* Export Action Buttons */}
        <ReportExportActions
          report={report}
          onExport={onExport}
          exportingFormat={exportingFormat}
          disabled={isRunning || !data || data.rows.length === 0}
        />
      </div>

      {/* Main Preview Area */}
      {isRunning ? (
        <ReportEmptyState type="loading" />
      ) : errorMessage ? (
        <ReportEmptyState
          type={errorMessage.toLowerCase().includes("permission") ? "access-denied" : "error"}
          message={errorMessage}
          onRetry={onRetry}
        />
      ) : !data ? (
        <ReportEmptyState
          type="select-report"
          title="Ready to Preview"
          message="Configure your desired filters and click 'Run Report' to query live data."
        />
      ) : data.rows.length === 0 ? (
        <ReportEmptyState type="no-data" />
      ) : (
        /* Displays the rows returned by the generated report. */
        <ReportResultsTable
          data={data}
          onPageChange={onPageChange}
          onPageSizeChange={onPageSizeChange}
          isRunning={isRunning}
        />
      )}
    </div>
  );
}

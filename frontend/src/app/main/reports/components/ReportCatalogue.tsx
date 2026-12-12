"use client";
// Provides the reusable report catalogue interface used across the frontend.

import React from "react";
import { FileText, Shield, Check, Lock } from "lucide-react";
import { ReportDefinition } from "./types";

interface ReportCatalogueProps {
  reports: ReportDefinition[];
  selectedReport: ReportDefinition | null;
  onSelectReport: (report: ReportDefinition) => void;
  isLoading?: boolean;
}

// Renders the report catalogue interface and coordinates its data and user interactions.
export default function ReportCatalogue({
  reports,
  selectedReport,
  onSelectReport,
  isLoading,
}: ReportCatalogueProps) {
  if (isLoading) {
    return (
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-2">
        {[1, 2, 3, 4].map((i) => (
          <div key={i} className="h-16 bg-slate-100 rounded-lg animate-pulse" />
        ))}
      </div>
    );
  }

  if (reports.length === 0) {
    return null;
  }

  // If only 1 report, show a compact header banner
  if (reports.length === 1) {
    const r = reports[0];
    return (
      <div className="bg-white rounded-lg border border-slate-200 px-2.5 py-1.5 flex items-center justify-between gap-2">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-1.5">
            <h3 className="text-xs font-bold text-slate-900">{r.reportName}</h3>
            {r.containsSalaryData && (
              <span className="inline-flex items-center gap-1 px-1.5 py-0 rounded text-[10px] font-semibold bg-amber-50 text-amber-700 border border-amber-200">
                <Lock className="w-2.5 h-2.5" />
                Sensitive Payroll
              </span>
            )}
            {r.containsBankData && (
              <span className="inline-flex items-center gap-1 px-1.5 py-0 rounded text-[10px] font-semibold bg-emerald-50 text-emerald-700 border border-emerald-200">
                <Shield className="w-2.5 h-2.5" />
                Bank Details
              </span>
            )}
          </div>
          {r.description && (
            <p className="text-[11px] text-slate-500 mt-0.5 truncate" title={r.description}>{r.description}</p>
          )}
        </div>
      </div>
    );
  }

  // Multiple reports in this category: render compact selectable summary cards
  return (
    <div className="space-y-1.5">
      <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-500 px-0.5">
        Available Reports ({reports.length})
      </div>
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-2">
        {reports.map((report) => {
          const isSelected = selectedReport?.reportCode === report.reportCode;
          return (
            <button
              key={report.reportCode}
              type="button"
              onClick={() => onSelectReport(report)}
              className={`h-full text-left px-2.5 py-2 rounded-lg border transition-all flex flex-col justify-between group relative min-w-0 ${
                isSelected
                  ? "bg-blue-50/70 border-blue-400 shadow-2xs ring-1 ring-blue-300"
                  : "bg-white border-slate-200 hover:border-slate-300 hover:bg-slate-50/60"
              }`}
            >
              <div className="min-w-0">
                <div className="flex items-start justify-between gap-1.5">
                  <div className="flex items-start gap-1.5 min-w-0">
                    <div
                      className={`w-6 h-6 rounded-md flex items-center justify-center shrink-0 mt-0.5 ${
                        isSelected
                          ? "bg-blue-600 text-white"
                          : "bg-slate-100 text-slate-600 group-hover:bg-slate-200"
                      }`}
                    >
                      <FileText className="w-3 h-3" />
                    </div>
                    <span
                      className="text-[11.5px] font-bold text-slate-900 group-hover:text-blue-700 transition-colors line-clamp-2 leading-snug"
                      title={report.reportName}
                    >
                      {report.reportName}
                    </span>
                  </div>
                  <div className="flex items-center gap-1 shrink-0 mt-0.5">
                    <span className="text-[9.5px] font-mono text-slate-500 bg-slate-100 px-1.5 py-0.5 rounded">
                      {report.defaultScope}
                    </span>
                    {isSelected && (
                      <span className="w-4 h-4 rounded-full bg-blue-600 text-white flex items-center justify-center shrink-0">
                        <Check className="w-2.5 h-2.5" />
                      </span>
                    )}
                  </div>
                </div>

                {report.description && (
                  <p className="text-[11px] text-slate-500 mt-1 leading-snug">
                    {report.description}
                  </p>
                )}
              </div>

              {(report.containsSalaryData || report.containsBankData) && (
                <div className="flex flex-wrap items-center gap-1 mt-1.5">
                  {report.containsSalaryData && (
                    <span className="text-[9.5px] font-medium bg-amber-50 text-amber-700 px-1.5 py-0 rounded border border-amber-200">
                      Salary Data
                    </span>
                  )}
                  {report.containsBankData && (
                    <span className="text-[9.5px] font-medium bg-emerald-50 text-emerald-700 px-1.5 py-0 rounded border border-emerald-200">
                      Bank Info
                    </span>
                  )}
                </div>
              )}
            </button>
          );
        })}
      </div>
    </div>
  );
}

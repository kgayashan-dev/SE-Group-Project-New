"use client";
// Provides the reusable report export history modal interface used across the frontend.

import React from "react";
import { History, X, RefreshCw } from "lucide-react";
import { ReportExportHistoryItem } from "./types";
import { formatDisplayDateTime } from "@/utils/datetime";

interface ReportExportHistoryModalProps {
  isOpen: boolean;
  onClose: () => void;
  history: ReportExportHistoryItem[];
  isLoading: boolean;
  onRefresh?: () => void;
}

// Renders the report export history modal interface and coordinates its data and user interactions.
export default function ReportExportHistoryModal({
  isOpen,
  onClose,
  history,
  isLoading,
  onRefresh,
}: ReportExportHistoryModalProps) {
  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 bg-slate-900/60 z-50 flex items-center justify-center p-3 sm:p-6 backdrop-blur-xs">
      <div className="bg-white rounded-2xl shadow-xl max-w-4xl w-full max-h-[85vh] flex flex-col overflow-hidden animate-in fade-in-50 zoom-in-95">
        {/* Modal Header */}
        <div className="p-4 bg-slate-800 text-white flex items-center justify-between">
          <div className="flex items-center gap-2">
            <History className="w-5 h-5 text-blue-400" />
            <h3 className="font-bold text-sm">Report Export History & Audit Log</h3>
          </div>
          <div className="flex items-center gap-2">
            {onRefresh && (
              <button
                type="button"
                onClick={onRefresh}
                className="p-1 rounded-lg hover:bg-slate-700 text-slate-300 hover:text-white transition-colors"
                title="Refresh History"
              >
                <RefreshCw className={`w-4 h-4 ${isLoading ? "animate-spin" : ""}`} />
              </button>
            )}
            <button
              type="button"
              onClick={onClose}
              className="p-1 rounded-lg hover:bg-slate-700 text-slate-300 hover:text-white transition-colors"
            >
              <X className="w-5 h-5" />
            </button>
          </div>
        </div>

        {/* Modal Content */}
        <div className="p-4 overflow-y-auto flex-1 space-y-3">
          <p className="text-xs text-slate-500">
            Immutable audit log of generated report exports across PDF, Excel, and CSV formats.
          </p>

          {isLoading ? (
            <div className="p-12 text-center text-slate-500">
              <RefreshCw className="w-6 h-6 mx-auto animate-spin text-blue-600 mb-2" />
              <span className="text-xs">Loading export logs...</span>
            </div>
          ) : history.length === 0 ? (
            <div className="p-8 text-center text-slate-400 bg-slate-50 rounded-xl">
              <History className="w-8 h-8 mx-auto text-slate-300 mb-2" />
              <span className="text-xs">No export records found for your account.</span>
            </div>
          ) : (
            <div className="border border-slate-200 rounded-xl overflow-hidden">
              <table className="w-full text-left text-xs">
                <thead className="bg-slate-50 border-b border-slate-200 text-slate-600 font-semibold">
                  <tr>
                    <th className="py-2.5 px-3">Date & Time</th>
                    <th className="py-2.5 px-3">Report</th>
                    <th className="py-2.5 px-3">Scope</th>
                    <th className="py-2.5 px-3">Format</th>
                    <th className="py-2.5 px-3 text-right">Records</th>
                    <th className="py-2.5 px-3">File Name</th>
                    <th className="py-2.5 px-3 text-center">Status</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {history.map((item, hi) => (
                    <tr
                      key={item.exportHistoryID ? `hist-${item.exportHistoryID}` : `hist-idx-${hi}`}
                      className="hover:bg-slate-50/70"
                    >
                      <td className="py-2.5 px-3 whitespace-nowrap text-slate-600">
                        {formatDisplayDateTime(item.requestDate)}
                      </td>
                      <td className="py-2.5 px-3 font-semibold text-slate-900">
                        {item.reportName}
                        <span className="block text-[10px] text-slate-400 font-mono">
                          {item.reportCode}
                        </span>
                      </td>
                      <td className="py-2.5 px-3 text-slate-600 font-mono text-[11px]">
                        {item.resolvedScope}
                      </td>
                      <td className="py-2.5 px-3">
                        <span
                          className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                            item.exportFormat === "PDF"
                              ? "bg-rose-100 text-rose-800"
                              : item.exportFormat === "EXCEL"
                              ? "bg-emerald-100 text-emerald-800"
                              : "bg-slate-100 text-slate-800"
                          }`}
                        >
                          {item.exportFormat}
                        </span>
                      </td>
                      <td className="py-2.5 px-3 text-right font-mono text-slate-700">
                        {item.recordCount}
                      </td>
                      <td className="py-2.5 px-3 text-slate-600 font-mono text-[11px] truncate max-w-[180px]">
                        {item.fileName || "—"}
                      </td>
                      <td className="py-2.5 px-3 text-center">
                        <span
                          className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                            item.exportStatus === "COMPLETED"
                              ? "bg-emerald-100 text-emerald-800"
                              : "bg-rose-100 text-rose-800"
                          }`}
                        >
                          {item.exportStatus}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>

        {/* Modal Footer */}
        <div className="p-3 bg-slate-50 border-t border-slate-200 flex justify-end">
          <button
            type="button"
            onClick={onClose}
            className="px-4 py-2 text-xs font-semibold text-slate-700 bg-white border border-slate-300 hover:bg-slate-100 rounded-lg transition-colors"
          >
            Close
          </button>
        </div>
      </div>
    </div>
  );
}

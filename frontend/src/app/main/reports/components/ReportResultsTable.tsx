"use client";
import { formatDisplayTime } from "@/utils/datetime";
// Provides the reusable report results table interface used across the frontend.

import React from "react";
import { ChevronLeft, ChevronRight, Shield, Layers } from "lucide-react";
import { ReportResult } from "./types";
import {
  formatCount,
  formatQuantity,
  formatDays,
  formatHours,
  formatMinutes,
  formatCurrency,
  formatPercentage,
  formatMultiplier,
} from "@/utils/formatters";

interface ReportResultsTableProps {
  data: ReportResult;
  onPageChange: (newPage: number) => void;
  onPageSizeChange?: (newSize: number) => void;
  isRunning?: boolean;
}

// Renders the report results table interface and coordinates its data and user interactions.
export default function ReportResultsTable({
  data,
  onPageChange,
  onPageSizeChange,
  isRunning,
}: ReportResultsTableProps) {
  const { columns, rows, summaryTotals, pageNumber, pageSize, totalCount, totalPages, metadata } = data;

  const startIdx = (pageNumber - 1) * pageSize + 1;
  const endIdx = Math.min(pageNumber * pageSize, totalCount);

  return (
    <div className="bg-white rounded-lg border border-slate-200 shadow-2xs overflow-hidden">
      {/* Top Meta Bar */}
      <div className="px-3 py-1.5 bg-slate-50 border-b border-slate-200 flex flex-wrap items-center justify-between gap-2 text-xs">
        <div className="flex items-center gap-2.5">
          <span className="font-bold text-slate-800">
            {metadata.reportName || "Report Preview"}
          </span>
          <span className="text-slate-400">|</span>
          <span className="text-slate-500 font-medium">
            Showing <strong className="text-slate-700">{totalCount > 0 ? startIdx : 0}-{endIdx}</strong> of{" "}
            <strong className="text-slate-700">{totalCount}</strong> records
          </span>
          {metadata.resolvedScope && (
            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-semibold bg-blue-50 text-blue-700 border border-blue-200">
              <Layers className="w-2.5 h-2.5" />
              Scope: {metadata.resolvedScope}
            </span>
          )}
        </div>

        {/* Top Pagination Controls */}
        {totalPages > 1 && (
          <div className="flex items-center gap-1.5">
            <span className="text-slate-500 text-[11px]">
              Page {pageNumber} of {totalPages}
            </span>
            <button
              type="button"
              onClick={() => onPageChange(pageNumber - 1)}
              disabled={pageNumber <= 1 || isRunning}
              className="p-1 rounded-md text-slate-600 hover:bg-slate-200 disabled:opacity-30 disabled:pointer-events-none transition"
              aria-label="Previous Page"
            >
              <ChevronLeft className="w-4 h-4" />
            </button>
            <button
              type="button"
              onClick={() => onPageChange(pageNumber + 1)}
              disabled={pageNumber >= totalPages || isRunning}
              className="p-1 rounded-md text-slate-600 hover:bg-slate-200 disabled:opacity-30 disabled:pointer-events-none transition"
              aria-label="Next Page"
            >
              <ChevronRight className="w-4 h-4" />
            </button>
          </div>
        )}
      </div>

      {/* Table Content */}
      <div className="overflow-x-auto max-h-[550px] scrollbar-thin">
        <table className="w-full text-left text-xs border-collapse">
          <thead className="bg-slate-800 text-white sticky top-0 z-10">
            <tr>
              <th className="py-1.5 px-2.5 font-semibold text-[11px] text-slate-300 w-10 text-center">
                #
              </th>
              {columns.map((c, ci) => (
                <th
                  key={`th-${c.key}-${ci}`}
                  className={`py-1.5 px-2.5 font-semibold text-[11px] whitespace-nowrap ${
                    c.alignment === "right"
                      ? "text-right"
                      : c.alignment === "center"
                      ? "text-center"
                      : "text-left"
                  }`}
                >
                  <span className="inline-flex items-center gap-1">
                    {c.header}
                    {c.isSensitive && (
                      <span title="Sensitive field with security protection">
                        <Shield className="w-3 h-3 text-amber-400 inline" />
                      </span>
                    )}
                  </span>
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {rows.map((row, ri) => (
              <tr
                key={`row-${pageNumber}-${ri}`}
                className="hover:bg-blue-50/40 odd:bg-white even:bg-slate-50/50 transition-colors"
              >
                <td className="py-1.5 px-2.5 text-[11px] font-mono text-slate-400 text-center">
                  {startIdx + ri}
                </td>
                {columns.map((c, ci) => {
                  const rawVal = row[c.key];
                  const isNull = rawVal === null || rawVal === undefined;
                  let displayVal = isNull ? "—" : String(rawVal);

                  if (!isNull) {
                    const numVal = typeof rawVal === "number" ? rawVal : Number(rawVal);
                    const isNum = !isNaN(numVal) && String(rawVal).trim() !== "";

                    if (displayVal.includes("••••")) {
                      // Already masked server-side
                      displayVal = "••••••";
                    } else if (c.dataType === "currency" && isNum) {
                      displayVal = formatCurrency(numVal);
                    } else if (c.dataType === "days" && isNum) {
                      displayVal = formatDays(numVal, "long");
                    } else if (c.dataType === "hours" && isNum) {
                      displayVal = formatHours(numVal, "long");
                    } else if (c.dataType === "minutes" && isNum) {
                      displayVal = formatMinutes(numVal, "long");
                    } else if (c.dataType === "quantity" && isNum) {
                      displayVal = formatQuantity(numVal);
                    } else if (c.dataType === "count" && isNum) {
                      displayVal = formatCount(numVal);
                    } else if (c.dataType === "percentage" && isNum) {
                      displayVal = formatPercentage(numVal);
                    } else if (c.dataType === "multiplier" && isNum) {
                      displayVal = formatMultiplier(numVal);
                    } else if (c.dataType === "number" && isNum) {
                      displayVal = numVal % 1 === 0 ? formatCount(numVal) : formatQuantity(numVal);
                    } else if (c.dataType === "date" && typeof rawVal === "string") {
                      displayVal = rawVal.split("T")[0];
                    }
                  }

                  const isMasked = displayVal === "••••••";

                  return (
                    <td
                      key={`cell-${ri}-${c.key}-${ci}`}
                      className={`py-2 px-3 text-[11px] whitespace-nowrap ${
                        c.alignment === "right"
                          ? "text-right font-mono"
                          : c.alignment === "center"
                          ? "text-center"
                          : "text-left"
                      } ${isNull ? "text-slate-300" : isMasked ? "text-amber-600 font-mono" : "text-slate-800"}`}
                    >
                      {c.dataType === "badge" ? (
                        <span
                          className={`px-1.5 py-0.5 rounded text-[10px] font-semibold ${
                            displayVal === "Active" ||
                            displayVal === "Approved" ||
                            displayVal === "true" ||
                            displayVal === "True"
                              ? "bg-emerald-100 text-emerald-800"
                              : displayVal === "Terminated" ||
                                displayVal === "Rejected" ||
                                displayVal === "Inactive"
                              ? "bg-rose-100 text-rose-800"
                              : "bg-slate-100 text-slate-700"
                          }`}
                        >
                          {displayVal}
                        </span>
                      ) : isMasked ? (
                        <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded bg-amber-50 text-amber-700 font-mono text-[10px] border border-amber-200">
                          ••••••
                        </span>
                      ) : (
                        displayVal
                      )}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>

          {/* Summary Totals Footer */}
          {summaryTotals && Object.keys(summaryTotals).length > 0 && (
            <tfoot className="bg-slate-100 font-bold border-t-2 border-slate-300 sticky bottom-0 z-10">
              <tr>
                <td className="py-1.5 px-2.5 text-[11px] text-center font-bold text-slate-700">
                  TOTAL
                </td>
                {columns.map((c, ci) => {
                  const totalVal = summaryTotals[c.key];
                  return (
                    <td
                      key={`total-${c.key}-${ci}`}
                      className={`py-1.5 px-2.5 text-[11px] font-mono font-bold ${
                        c.alignment === "right" ? "text-right" : "text-left"
                      } text-slate-900`}
                    >
                      {totalVal !== undefined
                        ? (c.dataType === "currency"
                            ? formatCurrency(totalVal)
                            : c.dataType === "days"
                            ? formatDays(totalVal, "long")
                            : c.dataType === "hours"
                            ? formatHours(totalVal, "long")
                            : c.dataType === "minutes"
                            ? formatMinutes(totalVal, "long")
                            : c.dataType === "count"
                            ? formatCount(totalVal)
                            : c.dataType === "quantity"
                            ? formatQuantity(totalVal)
                            : c.dataType === "percentage"
                            ? formatPercentage(totalVal)
                            : c.dataType === "multiplier"
                            ? formatMultiplier(totalVal)
                            : totalVal % 1 === 0
                            ? formatCount(totalVal)
                            : formatQuantity(totalVal))
                        : ci === 0
                        ? "TOTALS"
                        : ""}
                    </td>
                  );
                })}
              </tr>
            </tfoot>
          )}
        </table>
      </div>

      {/* Bottom Pagination & Page Size Bar */}
      <div className="px-3 py-2 bg-slate-50 border-t border-slate-200 flex flex-wrap items-center justify-between gap-2 text-xs text-slate-600">
        <div className="flex items-center gap-2">
          <span>Rows per page:</span>
          <select
            value={pageSize}
            onChange={(e) => onPageSizeChange?.(Number(e.target.value))}
            className="px-2 py-1 bg-white border border-slate-200 rounded text-xs font-semibold text-slate-700 focus:outline-none focus:ring-1 focus:ring-blue-500"
          >
            <option value={25}>25</option>
            <option value={50}>50</option>
            <option value={100}>100</option>
          </select>
          <span className="text-slate-400 text-[11px] ml-2">
            Generated at {formatDisplayTime(metadata.generatedAt)}
          </span>
        </div>

        {totalPages > 1 && (
          <div className="flex items-center gap-1.5">
            <button
              type="button"
              onClick={() => onPageChange(pageNumber - 1)}
              disabled={pageNumber <= 1 || isRunning}
              className="px-2.5 py-1 rounded bg-white border border-slate-200 hover:bg-slate-100 disabled:opacity-40 disabled:pointer-events-none text-xs font-medium transition"
            >
              Previous
            </button>
            <span className="text-xs font-semibold px-2">
              {pageNumber} / {totalPages}
            </span>
            <button
              type="button"
              onClick={() => onPageChange(pageNumber + 1)}
              disabled={pageNumber >= totalPages || isRunning}
              className="px-2.5 py-1 rounded bg-white border border-slate-200 hover:bg-slate-100 disabled:opacity-40 disabled:pointer-events-none text-xs font-medium transition"
            >
              Next
            </button>
          </div>
        )}
      </div>
    </div>
  );
}

"use client";
// Provides the reusable data table interface used across the frontend.

import React from "react";
import { ArrowUpDown, ArrowUp, ArrowDown } from "lucide-react";
import { cn } from "@/lib/utils";
import TableSkeleton from "./TableSkeleton";
import EmptyState from "../feedback/EmptyState";

export interface ColumnDef<T> {
  key: string;
  header: React.ReactNode;
  render?: (row: T, index: number) => React.ReactNode;
  sortable?: boolean;
  align?: "left" | "center" | "right";
  width?: string;
  className?: string;
  headerClassName?: string;
}

export interface DataTableProps<T> {
  columns: ColumnDef<T>[];
  data: T[];
  rowKey: (row: T, index: number) => string | number;
  isLoading?: boolean;
  skeletonRows?: number;
  emptyState?: React.ReactNode;
  emptyTitle?: string;
  emptyDescription?: string;
  sortField?: string;
  sortDirection?: "asc" | "desc";
  onSort?: (field: string) => void;
  onRowClick?: (row: T) => void;
  stickyHeader?: boolean;
  dense?: boolean;
  containerClassName?: string;
  className?: string;
}

export function DataTable<T>({
  columns,
  data,
  rowKey,
  isLoading = false,
  skeletonRows = 5,
  emptyState,
  emptyTitle = "No records found",
  emptyDescription = "There are no matching items to display.",
  sortField,
  sortDirection,
  onSort,
  onRowClick,
  stickyHeader = false,
  dense = false,
  containerClassName,
  className,
}: DataTableProps<T>) {
  if (isLoading) {
    return (
      <div className={cn("w-full bg-white rounded-lg border border-slate-200 overflow-hidden", containerClassName)}>
        <TableSkeleton columns={columns.length} rows={skeletonRows} />
      </div>
    );
  }

  if (!data || data.length === 0) {
    return (
      <div className={cn("w-full bg-white rounded-lg border border-slate-200 overflow-hidden", containerClassName)}>
        {emptyState || (
          <EmptyState title={emptyTitle} description={emptyDescription} minHeight="min-h-[220px]" />
        )}
      </div>
    );
  }

  return (
    <div
      className={cn(
        "w-full bg-white rounded-lg border border-slate-200 overflow-hidden shadow-2xs",
        containerClassName
      )}
    >
      <div className={cn("overflow-x-auto w-full custom-scrollbar", stickyHeader && "flex-1 min-h-0 overflow-y-auto")}>
        <table className={cn("w-full text-left text-xs border-collapse", className)}>
          <thead>
            <tr className="bg-slate-50/80 border-b border-slate-200 text-slate-700 font-semibold select-none">
              {columns.map((col) => {
                const isSorted = sortField === col.key;
                const canSort = col.sortable && onSort;

                let alignClass = "text-left";
                if (col.align === "center") alignClass = "text-center";
                if (col.align === "right") alignClass = "text-right";

                return (
                  <th
                    key={`col-head-${col.key}`}
                    style={col.width ? { width: col.width } : undefined}
                    className={cn(
                      "px-3 py-2 font-semibold text-slate-700 uppercase tracking-wider text-[11px]",
                      alignClass,
                      canSort && "cursor-pointer hover:bg-slate-100/80 transition-colors",
                      stickyHeader && "sticky top-0 bg-slate-50/95 backdrop-blur z-10",
                      col.headerClassName
                    )}
                    onClick={() => {
                      if (canSort) onSort(col.key);
                    }}
                  >
                    <div
                      className={cn(
                        "inline-flex items-center gap-1.5",
                        col.align === "center" && "justify-center w-full",
                        col.align === "right" && "justify-end w-full"
                      )}
                    >
                      <span>{col.header}</span>
                      {canSort && (
                        <span className="text-slate-400">
                          {isSorted ? (
                            sortDirection === "asc" ? (
                              <ArrowUp className="w-3 h-3 text-blue-600" />
                            ) : (
                              <ArrowDown className="w-3 h-3 text-blue-600" />
                            )
                          ) : (
                            <ArrowUpDown className="w-3 h-3 text-slate-300 hover:text-slate-500" />
                          )}
                        </span>
                      )}
                    </div>
                  </th>
                );
              })}
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 text-slate-700">
            {(() => {
              const seenKeys = new Map<string, number>();

              return data.map((row, index) => {
                let rawKey: string | number | undefined | null;
                try {
                  rawKey = typeof rowKey === "function" ? rowKey(row, index) : index;
                } catch {
                  rawKey = index;
                }

                if (rawKey === undefined || rawKey === null || rawKey === "") {
                  rawKey = index;
                }

                const baseKey = String(rawKey);
                const count = seenKeys.get(baseKey) ?? 0;
                seenKeys.set(baseKey, count + 1);

                // If a key has been encountered more than once in this render pass,
                // append occurrence count and index to guarantee strictly unique React keys.
                const uniqueRowKey = count === 0 ? baseKey : `${baseKey}-dup-${count}-${index}`;
                const isClickable = Boolean(onRowClick);

                return (
                  <tr
                    key={`row-${uniqueRowKey}`}
                    onClick={() => {
                      if (onRowClick) onRowClick(row);
                    }}
                    className={cn(
                      "h-[38px] transition-colors",
                      isClickable ? "cursor-pointer hover:bg-blue-50/40" : "hover:bg-slate-50/70"
                    )}
                  >
                    {columns.map((col, colIdx) => {
                      let alignClass = "text-left";
                      if (col.align === "center") alignClass = "text-center";
                      if (col.align === "right") alignClass = "text-right";

                      const renderedValue = col.render
                        ? col.render(row, index)
                        : (row as Record<string, unknown>)[col.key] !== undefined
                        ? String((row as Record<string, unknown>)[col.key] ?? "")
                        : null;

                      return (
                        <td
                          key={`cell-${uniqueRowKey}-${col.key || colIdx}`}
                          className={cn(
                            dense ? "px-2.5 py-1.5" : "px-3 py-1.5",
                            "text-xs tabular-nums align-middle",
                            alignClass,
                            col.className
                          )}
                        >
                          {renderedValue}
                        </td>
                      );
                    })}
                  </tr>
                );
              });
            })()}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export default DataTable;

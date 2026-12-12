"use client";
// Provides the reusable lookup modal interface used across the frontend.

import React, { useState, useEffect, useRef, useCallback } from "react";
import * as DialogPrimitive from "@radix-ui/react-dialog";
import {
  Search,
  X,
  Loader2,
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  Check,
  RefreshCw,
} from "lucide-react";
import { LookupModalProps, LookupColumn } from "./types";

 
function LookupModalDialog<T extends Record<string, unknown>>({
  title,
  columns,
  rowKey,
  loadRecords,
  onSelect,
  onClose,
  searchPlaceholder = "Search by code, name, department, designation...",
  emptyMessage = "No matching records found. Try adjusting your search term.",
  pageSize = 10,
  activeOnly = true,
}: LookupModalProps<T>) {
  const [searchTerm, setSearchTerm] = useState("");
  const [activeSearch, setActiveSearch] = useState("");
  const [pageNumber, setPageNumber] = useState(1);
  const [items, setItems] = useState<T[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalPages, setTotalPages] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const searchInputRef = useRef<HTMLInputElement>(null);
  const requestSeqRef = useRef<number>(0);

  // Fetch data
  const fetchData = useCallback(
    async (searchQuery: string, page: number) => {
      const currentSeq = ++requestSeqRef.current;
      setLoading(true);
      setError(null);

      try {
        const result = await loadRecords({
          search: searchQuery.trim(),
          pageNumber: page,
          pageSize,
          activeOnly,
        });

        // Prevent race condition: Ignore response if a newer request was dispatched
        if (currentSeq !== requestSeqRef.current) return;

        setItems(result.items || []);
        setTotalRecords(result.totalRecords || 0);
        setTotalPages(result.totalPages || 0);
        setPageNumber(result.pageNumber || page);
      } catch (err: unknown) {
        if (currentSeq !== requestSeqRef.current) return;
        const msg = err instanceof Error ? err.message : "Failed to load records.";
        setError(msg);
        setItems([]);
        setTotalRecords(0);
        setTotalPages(0);
      } finally {
        if (currentSeq === requestSeqRef.current) {
          setLoading(false);
        }
      }
    },
    [loadRecords, pageSize, activeOnly]
  );

  // When modal dialog mounts, fetch initial records and focus search input
  useEffect(() => {
    let ignore = false;
    // Performs init for this feature.
    async function init() {
      try {
        const result = await loadRecords({
          search: "",
          pageNumber: 1,
          pageSize,
          activeOnly,
        });
        if (ignore) return;
        setItems(result.items || []);
        setTotalRecords(result.totalRecords || 0);
        setTotalPages(result.totalPages || 0);
        setPageNumber(result.pageNumber || 1);
      } catch (err: unknown) {
        if (ignore) return;
        const msg = err instanceof Error ? err.message : "Failed to load records.";
        setError(msg);
      } finally {
        if (!ignore) {
          setLoading(false);
        }
      }
    }
    init();

    const timer = setTimeout(() => {
      searchInputRef.current?.focus();
    }, 50);

    return () => {
      ignore = true;
      clearTimeout(timer);
    };
  }, [loadRecords, pageSize, activeOnly]);

  // Trigger search
  const handleSearchSubmit = (e?: React.FormEvent | React.SyntheticEvent) => {
    if (e) {
      e.preventDefault();
      e.stopPropagation();
    }
    setActiveSearch(searchTerm);
    setPageNumber(1);
    fetchData(searchTerm, 1);
  };

  // Reset search
  const handleReset = () => {
    setSearchTerm("");
    setActiveSearch("");
    setPageNumber(1);
    fetchData("", 1);
    searchInputRef.current?.focus();
  };

  // Change page
  const handlePageChange = (newPage: number) => {
    if (newPage < 1 || newPage > totalPages || newPage === pageNumber || loading) return;
    setPageNumber(newPage);
    fetchData(activeSearch, newPage);
  };

  const startRecord = totalRecords > 0 ? (pageNumber - 1) * pageSize + 1 : 0;
  const endRecord = Math.min(pageNumber * pageSize, totalRecords);

  return (
    <DialogPrimitive.Content
      className="fixed left-1/2 top-1/2 z-[70] w-[calc(100%-2rem)] max-w-4xl -translate-x-1/2 -translate-y-1/2 outline-none"
      onOpenAutoFocus={(event) => event.preventDefault()}
    >
      <div
        className="bg-white rounded-2xl shadow-2xl border border-slate-200 w-full max-w-4xl max-h-[90vh] flex flex-col overflow-hidden animate-in zoom-in-95 duration-150"
      >
        {/* Header */}
        <div className="flex items-center justify-between px-6 py-4 border-b border-slate-100 bg-slate-50/70 shrink-0">
          <div>
            <DialogPrimitive.Title className="text-base font-bold text-slate-800">
              {title}
            </DialogPrimitive.Title>
            <DialogPrimitive.Description className="text-xs text-slate-500 mt-0.5">
              Type keywords and press Enter or click Search to find matching records.
            </DialogPrimitive.Description>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 text-slate-400 hover:text-slate-600 hover:bg-slate-100 rounded-lg transition-colors cursor-pointer"
            aria-label="Close dialog"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Search Toolbar */}
        <div className="p-4 border-b border-slate-100 bg-white shrink-0">
          <div role="search" className="flex items-center gap-2">
            <div className="relative flex-1">
              <Search className="w-4 h-4 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
              <input
                ref={searchInputRef}
                type="text"
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === "Enter") {
                    e.preventDefault();
                     e.stopPropagation();
                    handleSearchSubmit();
                  }
                }}
                placeholder={searchPlaceholder}
                className="w-full pl-9 pr-8 py-2 border border-slate-200 rounded-lg text-xs bg-slate-50/50 focus:bg-white focus:outline-hidden focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500 transition-all text-slate-800"
              />
              {searchTerm && (
                <button
                  type="button"
                  onClick={() => setSearchTerm("")}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600 p-0.5 rounded cursor-pointer"
                  title="Clear input"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>

            <button
              type="button"
              onClick={() => handleSearchSubmit()}
              disabled={loading}
              className="flex items-center gap-1.5 px-4 py-2 bg-blue-600 hover:bg-blue-700 disabled:bg-blue-400 text-white rounded-lg text-xs font-semibold shadow-xs transition-colors shrink-0 cursor-pointer"
            >
              {loading ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <Search className="w-3.5 h-3.5" />
              )}
              <span>Search</span>
            </button>

            {(searchTerm || activeSearch) && (
              <button
                type="button"
                onClick={handleReset}
                disabled={loading}
                className="flex items-center gap-1.5 px-3 py-2 border border-slate-200 hover:bg-slate-50 text-slate-600 rounded-lg text-xs font-medium transition-colors shrink-0 cursor-pointer"
                title="Reset search criteria"
              >
                <RefreshCw className="w-3 h-3" />
                <span>Reset</span>
              </button>
            )}
          </div>

          {activeSearch && (
            <div className="mt-2 text-[11px] text-slate-500 flex items-center justify-between">
              <span>
                Search results for: <span className="font-semibold text-slate-800">&quot;{activeSearch}&quot;</span>
              </span>
              <span>{totalRecords} record(s) found</span>
            </div>
          )}
        </div>

        {/* Results Table Area */}
        <div className="flex-1 overflow-auto min-h-[300px] relative bg-white">
          {loading ? (
            <div className="absolute inset-0 bg-white/70 backdrop-blur-2xs flex flex-col items-center justify-center z-10">
              <Loader2 className="w-6 h-6 text-blue-600 animate-spin mb-2" />
              <p className="text-xs text-slate-500 font-medium">Searching records...</p>
            </div>
          ) : null}

          {error ? (
            <div className="p-8 text-center">
              <div className="w-10 h-10 rounded-full bg-rose-50 text-rose-600 flex items-center justify-center mx-auto mb-2">
                <AlertCircle className="w-5 h-5" />
              </div>
              <h4 className="text-xs font-bold text-slate-800">Search Error</h4>
              <p className="text-xs text-rose-600 mt-1 max-w-md mx-auto">{error}</p>
              <button
                type="button"
                onClick={() => fetchData(activeSearch, pageNumber)}
                className="mt-3 px-3 py-1.5 bg-slate-100 hover:bg-slate-200 text-slate-700 text-xs font-semibold rounded-lg transition-colors cursor-pointer"
              >
                Retry Search
              </button>
            </div>
          ) : items.length === 0 && !loading ? (
            <div className="p-12 text-center">
              <div className="w-10 h-10 rounded-full bg-slate-100 text-slate-400 flex items-center justify-center mx-auto mb-2">
                <Search className="w-5 h-5" />
              </div>
              <h4 className="text-xs font-bold text-slate-700">No Records Found</h4>
              <p className="text-xs text-slate-500 mt-1 max-w-sm mx-auto">{emptyMessage}</p>
            </div>
          ) : (
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/50 sticky top-0 z-1 text-[11px] font-bold text-slate-500 uppercase tracking-wider">
                  {columns.map((col: LookupColumn<T>) => (
                    <th key={String(col.key)} className={`py-2.5 px-4 ${col.className || ""}`}>
                      {col.label}
                    </th>
                  ))}
                  <th className="py-2.5 px-4 text-right w-24">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 text-xs">
                {(() => {
                  const seenKeys = new Map<string, number>();

                  return items.map((item, index) => {
                    const rawKey = typeof rowKey === "function" ? rowKey(item) : item[rowKey as keyof T];
                    const baseKey = rawKey != null ? String(rawKey) : `index-${index}`;
                    const count = seenKeys.get(baseKey) ?? 0;
                    seenKeys.set(baseKey, count + 1);

                    const key = count === 0 ? `row-${baseKey}` : `row-${baseKey}-dup-${count}-${index}`;
                    return (
                      <tr
                        key={key}
                        className="hover:bg-blue-50/40 transition-colors group cursor-pointer"
                        onClick={() => {
                          onSelect(item);
                          onClose();
                        }}
                      >
                        {columns.map((col: LookupColumn<T>, colIdx) => (
                          <td key={`cell-${key}-${String(col.key || colIdx)}`} className={`py-2.5 px-4 ${col.className || ""}`}>
                            {col.render ? col.render(item) : String(item[col.key as keyof T] ?? "-")}
                          </td>
                        ))}
                        <td className="py-2.5 px-4 text-right">
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation();
                              onSelect(item);
                              onClose();
                            }}
                            className="inline-flex items-center gap-1 px-2.5 py-1 bg-blue-50 hover:bg-blue-600 text-blue-700 hover:text-white rounded-md text-[11px] font-bold transition-all shadow-2xs group-hover:bg-blue-600 group-hover:text-white cursor-pointer"
                          >
                            <Check className="w-3 h-3" />
                            <span>Select</span>
                          </button>
                        </td>
                      </tr>
                    );
                  });
                })()}
              </tbody>
            </table>
          )}
        </div>

        {/* Footer with Pagination */}
        <div className="flex items-center justify-between px-6 py-3 border-t border-slate-100 bg-slate-50/70 text-xs text-slate-500 shrink-0">
          <div>
            {totalRecords > 0 ? (
              <span>
                Showing <strong className="text-slate-700">{startRecord}</strong> to{" "}
                <strong className="text-slate-700">{endRecord}</strong> of{" "}
                <strong className="text-slate-700">{totalRecords}</strong> records
              </span>
            ) : (
              <span>0 records</span>
            )}
          </div>

          {totalPages > 1 && (
            <div className="flex items-center gap-1">
              <button
                type="button"
                onClick={() => handlePageChange(1)}
                disabled={pageNumber === 1 || loading}
                className="p-1.5 border border-slate-200 rounded-lg hover:bg-white disabled:opacity-30 disabled:hover:bg-transparent transition-colors cursor-pointer"
                title="First Page"
              >
                <ChevronsLeft className="w-3.5 h-3.5" />
              </button>
              <button
                type="button"
                onClick={() => handlePageChange(pageNumber - 1)}
                disabled={pageNumber === 1 || loading}
                className="p-1.5 border border-slate-200 rounded-lg hover:bg-white disabled:opacity-30 disabled:hover:bg-transparent transition-colors cursor-pointer"
                title="Previous Page"
              >
                <ChevronLeft className="w-3.5 h-3.5" />
              </button>

              <span className="px-2 text-xs font-semibold text-slate-700">
                Page {pageNumber} of {totalPages}
              </span>

              <button
                type="button"
                onClick={() => handlePageChange(pageNumber + 1)}
                disabled={pageNumber >= totalPages || loading}
                className="p-1.5 border border-slate-200 rounded-lg hover:bg-white disabled:opacity-30 disabled:hover:bg-transparent transition-colors cursor-pointer"
                title="Next Page"
              >
                <ChevronRight className="w-3.5 h-3.5" />
              </button>
              <button
                type="button"
                onClick={() => handlePageChange(totalPages)}
                disabled={pageNumber >= totalPages || loading}
                className="p-1.5 border border-slate-200 rounded-lg hover:bg-white disabled:opacity-30 disabled:hover:bg-transparent transition-colors cursor-pointer"
                title="Last Page"
              >
                <ChevronsRight className="w-3.5 h-3.5" />
              </button>
            </div>
          )}
        </div>
      </div>
    </DialogPrimitive.Content>
  );
}

export function LookupModal<T extends Record<string, unknown>>(props: LookupModalProps<T>) {
  const { isOpen, triggerRef } = props;

  // Restore focus to trigger element when closed
  const prevOpenRef = useRef(isOpen);
  useEffect(() => {
    if (prevOpenRef.current && !isOpen) {
      triggerRef?.current?.focus();
    }
    prevOpenRef.current = isOpen;
  }, [isOpen, triggerRef]);

  return (
    <DialogPrimitive.Root
      open={isOpen}
      onOpenChange={(open) => {
        if (!open) props.onClose();
      }}
    >
      <DialogPrimitive.Portal>
        <DialogPrimitive.Overlay className="fixed inset-0 z-[60] bg-slate-900/40 backdrop-blur-xs animate-in fade-in duration-150" />
        <LookupModalDialog {...props} />
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}

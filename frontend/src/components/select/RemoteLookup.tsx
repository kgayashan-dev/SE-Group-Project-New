"use client";
// Provides the reusable remote lookup interface used across the frontend.

import React, { useState, useEffect, useRef, useCallback, useId } from "react";
import {
  Search,
  X,
  Loader2,
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  Check,
  ChevronsUpDown,
} from "lucide-react";
import {
  Popover,
  PopoverTrigger,
  PopoverContent,
} from "@/components/ui/popover";
import { RemoteLookupProps, LookupPage } from "./types";
import { cn } from "@/lib/utils";

export function RemoteLookup<T>({
  value,
  onSelect,
  fetchItems,
  getItemValue,
  getItemLabel,
  renderItem,
  placeholder = "Select an item...",
  searchPlaceholder = "Type to search...",
  minimumSearchLength = 0,
  pageSize = 10,
  disabled = false,
  clearable = true,
  className = "",
  ariaLabel,
  emptyMessage = "No matching records found.",
  error,
  required = false,
  label,
}: RemoteLookupProps<T>) {
  const [open, setOpen] = useState(false);
  const contentId = useId();
  const [searchTerm, setSearchTerm] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [pageNumber, setPageNumber] = useState(1);
  const [items, setItems] = useState<T[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalPages, setTotalPages] = useState(0);
  const [loading, setLoading] = useState(false);
  const [fetchError, setFetchError] = useState<string | null>(null);

  const abortControllerRef = useRef<AbortController | null>(null);
  const requestSeqRef = useRef<number>(0);
  const searchInputRef = useRef<HTMLInputElement>(null);

  // Debounce search input (300ms)
  useEffect(() => {
    const handler = setTimeout(() => {
      setDebouncedSearch(searchTerm);
      setPageNumber(1);
    }, 300);

    return () => clearTimeout(handler);
  }, [searchTerm]);

  // Execute remote fetch with cancellation and stale response guard
  const executeFetch = useCallback(
    async (term: string, page: number) => {
      if (term.length < minimumSearchLength) {
        setItems([]);
        setTotalRecords(0);
        setTotalPages(0);
        setLoading(false);
        return;
      }

      // Cancel previous in-flight request
      if (abortControllerRef.current) {
        abortControllerRef.current.abort();
      }
      const controller = new AbortController();
      abortControllerRef.current = controller;

      const currentSeq = ++requestSeqRef.current;
      setLoading(true);
      setFetchError(null);

      try {
        const result: LookupPage<T> = await fetchItems(
          term,
          page,
          pageSize,
          controller.signal
        );

        // Stale response guard
        if (currentSeq !== requestSeqRef.current) return;

        setItems(result.items || []);
        setTotalRecords(result.totalRecords || 0);
        setTotalPages(result.totalPages || 0);
        setPageNumber(result.pageNumber || page);
      } catch (err: unknown) {
        if (err instanceof DOMException && err.name === "AbortError") {
          return; // Ignore aborted requests
        }
        if (currentSeq !== requestSeqRef.current) return;

        const msg = err instanceof Error ? err.message : "Failed to load records.";
        setFetchError(msg);
        setItems([]);
        setTotalRecords(0);
        setTotalPages(0);
      } finally {
        if (currentSeq === requestSeqRef.current) {
          setLoading(false);
        }
      }
    },
    [fetchItems, minimumSearchLength, pageSize]
  );

  // Handles the open change workflow.
  const handleOpenChange = (nextOpen: boolean) => {
    setOpen(nextOpen);
    if (!nextOpen) {
      setSearchTerm("");
      setDebouncedSearch("");
      setPageNumber(1);
    }
  };

  // Trigger fetch when popover opens, or when debouncedSearch/pageNumber changes
  useEffect(() => {
    if (!open) return;
    let active = true;
    void Promise.resolve().then(() => {
      if (active) {
        void executeFetch(debouncedSearch, pageNumber);
      }
    });
    return () => {
      active = false;
    };
  }, [open, debouncedSearch, pageNumber, executeFetch]);

  // Auto-focus search input when opened
  useEffect(() => {
    if (open) {
      const timer = setTimeout(() => {
        searchInputRef.current?.focus();
      }, 50);
      return () => clearTimeout(timer);
    }
  }, [open]);

  // Handles the clear workflow.
  const handleClear = (e: React.MouseEvent) => {
    e.stopPropagation();
    e.preventDefault();
    if (disabled) return;
    onSelect(null);
  };

  const selectedDisplay = value ? getItemLabel(value) : "";

  return (
    <div className={cn("space-y-1 w-full", className)}>
      {label && (
        <label className="block text-xs font-semibold text-slate-700">
          {label}
          {required && <span className="text-rose-500 ml-0.5">*</span>}
        </label>
      )}

      <Popover open={open} onOpenChange={handleOpenChange}>
        <PopoverTrigger asChild>
          <button
            type="button"
            role="combobox"
            aria-expanded={open}
            aria-controls={open ? contentId : undefined}
            aria-haspopup="listbox"
            aria-label={ariaLabel || label || placeholder}
            disabled={disabled}
            className={cn(
              "flex h-9 w-full items-center justify-between rounded-lg border border-slate-200 bg-white px-3 py-2 text-xs text-slate-800 shadow-2xs transition-colors",
              "hover:border-blue-400 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500",
              error ? "border-rose-300 bg-rose-50/20" : "",
              disabled && "cursor-not-allowed bg-slate-50 text-slate-400 border-slate-200"
            )}
          >
            <span
              className={cn(
                "truncate text-left flex-1 mr-2",
                !value ? "text-slate-400 font-normal" : "font-medium text-slate-800"
              )}
            >
              {selectedDisplay || placeholder}
            </span>

            <div className="flex items-center gap-1 shrink-0 text-slate-400">
              {clearable && value && !disabled && (
                <span
                  role="button"
                  tabIndex={0}
                  onClick={handleClear}
                  className="rounded p-0.5 hover:bg-slate-100 hover:text-slate-600 focus:outline-none"
                  aria-label="Clear selection"
                  title="Clear"
                >
                  <X className="h-3 w-3" />
                </span>
              )}
              <ChevronsUpDown className="h-3.5 w-3.5 opacity-60" />
            </div>
          </button>
        </PopoverTrigger>

        <PopoverContent
          id={contentId}
          align="start"
          sideOffset={4}
          className="p-0 z-50 w-[var(--radix-popover-trigger-width)] min-w-[280px] max-w-[95vw] shadow-xl border-slate-200 bg-white rounded-xl overflow-hidden"
        >
          {/* Search Box */}
          <div className="flex items-center border-b border-slate-100 px-3 py-2 bg-slate-50/50">
            <Search className="mr-2 h-4 w-4 shrink-0 text-slate-400" />
            <input
              ref={searchInputRef}
              type="text"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              placeholder={searchPlaceholder}
              className="flex h-7 w-full rounded-md bg-transparent text-xs outline-none placeholder:text-slate-400 text-slate-800"
            />
            {searchTerm && (
              <button
                type="button"
                onClick={() => setSearchTerm("")}
                className="text-slate-400 hover:text-slate-600 p-0.5"
              >
                <X className="h-3 w-3" />
              </button>
            )}
          </div>

          {/* Results List */}
          <div className="max-h-60 overflow-y-auto p-1 custom-scrollbar text-xs">
            {loading ? (
              <div className="flex items-center justify-center gap-2 py-8 text-slate-400">
                <Loader2 className="h-4 w-4 animate-spin text-blue-500" />
                <span>Loading records...</span>
              </div>
            ) : fetchError ? (
              <div className="flex items-center gap-2 p-3 text-rose-600 bg-rose-50 rounded-lg m-1">
                <AlertCircle className="h-4 w-4 shrink-0" />
                <span className="truncate">{fetchError}</span>
              </div>
            ) : items.length === 0 ? (
              <div className="py-8 text-center text-slate-400">
                {emptyMessage}
              </div>
            ) : (
              <div className="space-y-0.5">
                {items.map((item) => {
                  const itemVal = getItemValue(item);
                  const isSelected =
                    value !== null &&
                    value !== undefined &&
                    String(getItemValue(value)) === String(itemVal);

                  return (
                    <div
                      key={`remote-item-${itemVal}`}
                      onClick={() => {
                        onSelect(item);
                        setOpen(false);
                      }}
                      className={cn(
                        "flex items-center justify-between py-2 px-2.5 rounded-lg cursor-pointer transition-colors",
                        isSelected
                          ? "bg-blue-50 text-blue-900 font-medium"
                          : "text-slate-700 hover:bg-slate-50"
                      )}
                    >
                      <div className="flex-1 min-w-0 pr-2">
                        {renderItem ? renderItem(item) : getItemLabel(item)}
                      </div>
                      <Check
                        className={cn(
                          "h-3.5 w-3.5 shrink-0 text-blue-600",
                          isSelected ? "opacity-100" : "opacity-0"
                        )}
                      />
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          {/* Pagination Controls */}
          {totalPages > 1 && (
            <div className="flex items-center justify-between border-t border-slate-100 px-3 py-1.5 bg-slate-50/60 text-[11px] text-slate-500">
              <span>
                Page {pageNumber} of {totalPages} ({totalRecords} records)
              </span>
              <div className="flex items-center gap-1">
                <button
                  type="button"
                  disabled={pageNumber <= 1 || loading}
                  onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
                  className="p-1 rounded hover:bg-slate-200 disabled:opacity-40 transition-colors"
                  aria-label="Previous page"
                >
                  <ChevronLeft className="h-3.5 w-3.5" />
                </button>
                <button
                  type="button"
                  disabled={pageNumber >= totalPages || loading}
                  onClick={() => setPageNumber((p) => Math.min(totalPages, p + 1))}
                  className="p-1 rounded hover:bg-slate-200 disabled:opacity-40 transition-colors"
                  aria-label="Next page"
                >
                  <ChevronRight className="h-3.5 w-3.5" />
                </button>
              </div>
            </div>
          )}
        </PopoverContent>
      </Popover>

      {error && <p className="text-[11px] text-rose-500 font-medium">{error}</p>}
    </div>
  );
}

"use client";
// Provides the reusable search select lookup interface used across the frontend.

import React, { useState, useRef } from "react";
import { Search, X, AlertCircle } from "lucide-react";
import { SearchSelectLookupProps } from "./types";
import { LookupModal } from "./LookupModal";

export function SearchSelectLookup<T extends Record<string, unknown>>({
  label,
  placeholder = "Click Search to select a record...",
  selectedValue,
  selectedDisplayText,
  selectedSecondaryText,
  columns,
  rowKey,
  loadRecords,
  onSelect,
  onClear,
  disabled = false,
  required = false,
  error,
  searchPlaceholder,
  emptyMessage,
  modalTitle,
  ariaLabel,
  className = "",
  pageSize = 10,
  activeOnly = true,
}: SearchSelectLookupProps<T>) {
  const [isModalOpen, setIsModalOpen] = useState(false);
  const triggerButtonRef = useRef<HTMLButtonElement>(null);

  const hasValue = selectedValue != null || Boolean(selectedDisplayText);

  return (
    <div className={`space-y-1.5 ${className}`}>
      {/* Label */}
      {label && (
        <label className="block text-xs font-semibold text-slate-700">
          {label}
          {required && <span className="text-rose-500 ml-0.5">*</span>}
        </label>
      )}

      {/* Input Group */}
      <div
        className={`relative flex items-center justify-between border rounded-lg text-xs transition-all ${
          disabled
            ? "bg-slate-100 border-slate-200 text-slate-400 cursor-not-allowed"
            : error
            ? "bg-rose-50/20 border-rose-300 text-slate-800 hover:border-rose-400"
            : "bg-white border-slate-200 text-slate-800 hover:border-blue-400 focus-within:ring-2 focus-within:ring-blue-500/20 focus-within:border-blue-500 shadow-2xs"
        }`}
      >
        <button
          type="button"
          disabled={disabled}
          onClick={() => setIsModalOpen(true)}
          className={`flex-1 text-left px-3 py-2 truncate focus:outline-hidden ${
            disabled ? "cursor-not-allowed text-slate-400" : "cursor-pointer font-medium"
          }`}
          aria-label={ariaLabel || label || "Lookup selector"}
        >
          <span
            className={`truncate ${
              hasValue ? "text-slate-900 font-medium" : "text-slate-400 font-normal"
            }`}
          >
            {selectedDisplayText || placeholder}
          </span>
        </button>

        <div className="flex items-center gap-1 shrink-0 pr-2">
          {hasValue && onClear && !disabled && (
            <button
              type="button"
              onClick={onClear}
              className="p-1 rounded-md text-slate-400 hover:text-rose-600 hover:bg-rose-50 transition-colors cursor-pointer"
              title="Clear selection"
              aria-label="Clear selection"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          )}

          <button
            ref={triggerButtonRef}
            type="button"
            disabled={disabled}
            onClick={() => setIsModalOpen(true)}
            className="p-1 text-slate-400 hover:text-blue-600 transition-colors cursor-pointer disabled:cursor-not-allowed disabled:text-slate-300"
            title={hasValue ? "Change selection" : "Search"}
            aria-label={hasValue ? "Change selection" : "Search"}
          >
            <Search className="w-3.5 h-3.5" />
          </button>
        </div>
      </div>

      {/* Secondary Information */}
      {selectedSecondaryText && hasValue && (
        <p className="text-[11px] text-slate-500 pl-1 font-medium flex items-center gap-1.5">
          <span>{selectedSecondaryText}</span>
        </p>
      )}

      {/* Validation Error Message */}
      {error && (
        <p className="text-[11px] text-rose-600 pl-1 flex items-center gap-1">
          <AlertCircle className="w-3 h-3 shrink-0" />
          <span>{error}</span>
        </p>
      )}

      {/* Modal Dialog */}
      <LookupModal<T>
        isOpen={isModalOpen}
        title={modalTitle || `Search ${label || "Record"}`}
        columns={columns}
        rowKey={rowKey}
        loadRecords={loadRecords}
        onSelect={onSelect}
        onClose={() => setIsModalOpen(false)}
        searchPlaceholder={searchPlaceholder}
        emptyMessage={emptyMessage}
        pageSize={pageSize}
        activeOnly={activeOnly}
        triggerRef={triggerButtonRef}
      />
    </div>
  );
}

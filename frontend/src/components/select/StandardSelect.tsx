"use client";
// Provides the reusable standard select interface used across the frontend.

import React from "react";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelectProps } from "./types";
import { X } from "lucide-react";
import { cn } from "@/lib/utils";

// Renders the standard select interface and coordinates its data and user interactions.
export function StandardSelect({
  options,
  value,
  onValueChange,
  placeholder = "Select an option...",
  emptyMessage = "No options available.",
  disabled = false,
  loading = false,
  clearable = false,
  required = false,
  className = "",
  contentClassName = "",
  id,
  ariaLabel,
}: SearchableSelectProps) {
  const currentValue = value !== null && value !== undefined ? String(value) : "";
  const validOptions = options.filter((opt) => opt.value !== "");
  const selectedOption = validOptions.find((opt) => opt.value === currentValue);

  // Handles the clear workflow.
  const handleClear = (e: React.MouseEvent) => {
    e.stopPropagation();
    e.preventDefault();
    if (disabled || loading) return;
    onValueChange(null);
  };

  return (
    <div className={cn("relative w-full", className)}>
      <Select
        value={currentValue}
        onValueChange={(val) => {
          onValueChange(val === "" ? null : val);
        }}
        disabled={disabled || loading}
        required={required}
      >
        <div className="relative flex items-center w-full min-h-[36px]">
          <SelectTrigger
            id={id}
            aria-label={ariaLabel || placeholder}
            className={cn(
              "h-9 min-h-[36px] w-full text-xs bg-white border-slate-200 text-slate-800 shadow-2xs",
              "hover:border-blue-400 focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500",
              validOptions.length === 0 && "text-slate-400 italic",
              clearable && currentValue && !disabled && "pr-8"
            )}
          >
            <SelectValue placeholder={validOptions.length === 0 ? emptyMessage : placeholder}>
              {selectedOption ? (
                <span className="truncate block">{selectedOption.label}</span>
              ) : null}
            </SelectValue>
          </SelectTrigger>

          {clearable && currentValue && !disabled && !loading && (
            <button
              type="button"
              onClick={handleClear}
              className="absolute right-7 p-0.5 rounded text-slate-400 hover:text-slate-600 hover:bg-slate-100 transition-colors z-10"
              aria-label="Clear selection"
              title="Clear"
            >
              <X className="h-3 w-3" />
            </button>
          )}
        </div>

        <SelectContent
          className={cn(
            "z-[100] w-auto min-w-[max(220px,var(--radix-select-trigger-width))] max-w-[min(calc(100vw-2rem),32rem)] max-h-64 overflow-y-auto bg-white border-slate-200 shadow-xl rounded-xl",
            contentClassName
          )}
        >
          {validOptions.length === 0 ? (
            <div className="py-3 px-3 text-center text-xs text-slate-400 italic">
              {emptyMessage}
            </div>
          ) : (
            validOptions.map((opt) => (
              <SelectItem
                key={`std-opt-${opt.value}`}
                value={opt.value}
                disabled={opt.disabled}
                className="text-xs py-2 items-start text-slate-700 focus:bg-blue-50 focus:text-blue-900"
              >
                <span className="block font-medium whitespace-normal break-words leading-snug">
                  {opt.label}
                </span>
                {opt.description && (
                  <span className="block text-[11px] text-slate-500 whitespace-normal break-words leading-snug mt-0.5">
                    {opt.description}
                  </span>
                )}
              </SelectItem>
            ))
          )}
        </SelectContent>
      </Select>
    </div>
  );
}

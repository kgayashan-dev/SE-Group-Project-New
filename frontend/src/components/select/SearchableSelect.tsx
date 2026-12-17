"use client";
// Provides the reusable searchable select interface used across the frontend.

import React, { useState, useMemo, useRef, useId } from "react";
import { Check, ChevronsUpDown, X, Loader2 } from "lucide-react";
import {
  Popover,
  PopoverTrigger,
  PopoverContent,
} from "@/components/ui/popover";
import {
  Command,
  CommandInput,
  CommandList,
  CommandEmpty,
  CommandGroup,
  CommandItem,
} from "@/components/ui/command";
import { SearchableSelectProps } from "./types";
import { cn } from "@/lib/utils";

// Renders the searchable select interface and coordinates its data and user interactions.
export function SearchableSelect({
  options,
  value,
  onValueChange,
  placeholder = "Select an option...",
  searchPlaceholder = "Search...",
  emptyMessage = "No matching options found.",
  disabled = false,
  loading = false,
  clearable = false,
  required = false,
  className = "",
  contentClassName = "",
  name,
  id,
  ariaLabel,
  modal = false,
}: SearchableSelectProps) {
  const [open, setOpen] = useState(false);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const contentId = useId();

  // Find currently selected option
  const selectedOption = useMemo(() => {
    if (value === null || value === undefined || value === "") return null;
    return options.find((opt) => String(opt.value) === String(value)) || null;
  }, [options, value]);

  // Handle clearing
  const handleClear = (e: React.MouseEvent) => {
    e.stopPropagation();
    e.preventDefault();
    if (disabled || loading) return;
    onValueChange(null);
  };

  // Custom filter function for Command: checks label, value, description, and keywords
  const customFilter = (itemValue: string, search: string, keywords?: string[]) => {
    const q = search.toLowerCase().trim();
    if (!q) return 1;

    // Search across value and keywords
    if (itemValue.toLowerCase().includes(q)) return 1;
    if (keywords && keywords.some((k) => k.toLowerCase().includes(q))) return 1;

    return 0;
  };

  return (
    <div className={cn("relative w-full", className)}>
      <Popover open={open} onOpenChange={setOpen} modal={modal}>
        <PopoverTrigger asChild>
          <button
            ref={triggerRef}
            id={id}
            name={name}
            type="button"
            role="combobox"
            aria-expanded={open}
            aria-controls={open ? contentId : undefined}
            aria-haspopup="listbox"
            aria-label={ariaLabel || placeholder}
            aria-required={required}
            disabled={disabled || loading}
            className={cn(
              "flex h-9 min-h-[36px] w-full items-center justify-between rounded-lg border border-slate-200 bg-white px-3 py-2 text-xs text-slate-800 shadow-2xs transition-colors",
              "hover:border-blue-400 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-500",
              "disabled:cursor-not-allowed disabled:bg-slate-50 disabled:text-slate-400 disabled:border-slate-200"
            )}
          >
            <span
              className={cn(
                "truncate text-left flex-1 mr-2",
                !selectedOption ? "text-slate-400 font-normal" : "font-medium text-slate-800"
              )}
            >
              {selectedOption ? selectedOption.label : (options.length === 0 ? emptyMessage : placeholder)}
            </span>

            <div className="flex items-center gap-1 shrink-0 text-slate-400">
              {loading && <Loader2 className="h-3.5 w-3.5 animate-spin text-blue-500" />}

              {!loading && clearable && selectedOption && !disabled && (
                <span
                  role="button"
                  tabIndex={0}
                  onClick={handleClear}
                  onKeyDown={(e) => {
                    if (e.key === "Enter" || e.key === " ") {
                      handleClear(e as unknown as React.MouseEvent);
                    }
                  }}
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
          className={cn(
            "p-0 z-50 w-[var(--radix-popover-trigger-width)] min-w-[220px] max-w-[95vw] shadow-xl border-slate-200 bg-white rounded-xl overflow-hidden",
            contentClassName
          )}
        >
          <Command filter={customFilter}>
            <CommandInput placeholder={searchPlaceholder} />
            <CommandList className="max-h-60 overflow-y-auto p-1 custom-scrollbar">
              <CommandEmpty>{emptyMessage}</CommandEmpty>
              <CommandGroup>
                {options.map((option) => {
                  const isSelected = selectedOption?.value === option.value;
                  const itemKeywords = [
                    option.label,
                    option.description || "",
                    ...(option.keywords || []),
                  ].filter(Boolean);

                  return (
                    <CommandItem
                      key={`opt-${option.value}`}
                      value={option.value}
                      keywords={itemKeywords}
                      disabled={option.disabled}
                      onSelect={() => {
                        onValueChange(option.value);
                        setOpen(false);
                        triggerRef.current?.focus();
                      }}
                      className={cn(
                        "flex items-center justify-between py-2 px-2.5 rounded-lg text-xs cursor-pointer",
                        isSelected ? "bg-blue-50 text-blue-900 font-medium" : "text-slate-700",
                        option.disabled && "opacity-40 cursor-not-allowed"
                      )}
                    >
                      <div className="flex flex-col min-w-0 pr-2">
                        <span className="truncate">{option.label}</span>
                        {option.description && (
                          <span className="text-[11px] text-slate-400 truncate">
                            {option.description}
                          </span>
                        )}
                      </div>
                      <Check
                        className={cn(
                          "h-3.5 w-3.5 shrink-0 text-blue-600 transition-opacity",
                          isSelected ? "opacity-100" : "opacity-0"
                        )}
                      />
                    </CommandItem>
                  );
                })}
              </CommandGroup>
            </CommandList>
          </Command>
        </PopoverContent>
      </Popover>
    </div>
  );
}

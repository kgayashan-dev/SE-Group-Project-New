"use client";

import React, { useState, useEffect } from "react";
import { Search, X } from "lucide-react";
import { PrimaryButton, SecondaryButton } from "@/components/ui/button";
import StatusBadge from "@/components/feedback/StatusBadge";
import { getInitials } from "@/utils/auth";

export interface RecordSearchResult<T> {
  items: T[];
  totalCount: number;
}

export interface RecordSearchDialogProps<T> {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  subtitle: string;
  placeholder: string;
  readyDescription: string;
  itemLabel?: string;
  minChars?: number;
  maxResults?: number;
  initialQuery?: string;
  onSearch: (query: string) => Promise<RecordSearchResult<T>>;
  getKey: (item: T, index: number) => string;
  getTitle: (item: T) => string;
  getCode?: (item: T) => string | null | undefined;
  getSubtitle?: (item: T) => string | null | undefined;
  getStatus?: (item: T) => { label: string; status: "success" | "danger" | "warning" | "info" | "neutral" } | null;
  onSelect: (item: T) => void;
  secondaryActionLabel?: string;
  onSecondaryAction?: (item: T) => void;
}

export function rankSearchMatches<T>(
  items: T[],
  query: string,
  getFields: (item: T) => Array<string | null | undefined>,
  maxResults = 10
): RecordSearchResult<T> {
  const q = query.trim().toLowerCase();
  if (!q) return { items: items.slice(0, maxResults), totalCount: items.length };

  const scored: Array<{ item: T; rank: number }> = [];
  for (const item of items) {
    const fields = getFields(item)
      .filter((f): f is string => typeof f === "string" && f.trim().length > 0)
      .map((f) => f.trim().toLowerCase());

    let bestRank = 3;
    for (const field of fields) {
      if (field === q) {
        bestRank = 0;
        break;
      }
      if (field.startsWith(q)) {
        bestRank = Math.min(bestRank, 1);
      } else if (field.includes(q)) {
        bestRank = Math.min(bestRank, 2);
      }
    }
    if (bestRank < 3) {
      scored.push({ item, rank: bestRank });
    }
  }

  scored.sort((a, b) => a.rank - b.rank);
  return {
    items: scored.slice(0, maxResults).map((s) => s.item),
    totalCount: scored.length,
  };
}

export function RecordSearchDialog<T>({
  open,
  onOpenChange,
  title,
  subtitle,
  placeholder,
  readyDescription,
  itemLabel = "records",
  minChars = 2,
  maxResults = 10,
  initialQuery = "",
  onSearch,
  getKey,
  getTitle,
  getCode,
  getSubtitle,
  getStatus,
  onSelect,
  secondaryActionLabel,
  onSecondaryAction,
}: RecordSearchDialogProps<T>) {
  const [query, setQuery] = useState(initialQuery);
  const [results, setResults] = useState<T[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(false);
  const [searched, setSearched] = useState(false);

  useEffect(() => {
    if (open) {
      const timer = window.setTimeout(() => {
        setQuery(initialQuery);
        setResults([]);
        setTotalCount(0);
        setSearched(false);
      }, 0);
      return () => window.clearTimeout(timer);
    }
  }, [open, initialQuery]);

  if (!open) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const q = query.trim();
    if (q.length < minChars) return;
    setLoading(true);
    setSearched(true);
    try {
      const res = await onSearch(q);
      setResults(res.items.slice(0, maxResults));
      setTotalCount(res.totalCount);
    } catch {
      setResults([]);
      setTotalCount(0);
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center pt-16 p-4 bg-slate-900/50 backdrop-blur-xs">
      <div className="bg-white rounded-2xl w-full max-w-3xl shadow-2xl border border-slate-200 overflow-hidden">
        {/* Header */}
        <div className="bg-gradient-to-r from-slate-900 to-blue-600 px-5 py-3.5 flex items-center justify-between text-white">
          <div className="flex items-center gap-3">
            <div className="w-9 h-9 rounded-lg bg-white/15 flex items-center justify-center">
              <Search className="w-4 h-4 text-white" />
            </div>
            <div>
              <h3 className="text-sm font-bold">{title}</h3>
              <p className="text-[11px] text-blue-100">{subtitle}</p>
            </div>
          </div>
          <button
            type="button"
            onClick={() => onOpenChange(false)}
            className="p-1.5 rounded-lg text-white/80 hover:text-white hover:bg-white/15 transition-colors"
            aria-label="Close search"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Search Input Bar */}
        <div className="p-4 border-b border-slate-200 bg-white">
          <form onSubmit={handleSubmit} className="flex items-center gap-2">
            <input
              type="text"
              autoFocus
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder={placeholder}
              className="flex-1 h-10 px-3.5 text-xs bg-white border border-blue-400 rounded-lg outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-blue-600"
            />
            <PrimaryButton
              type="submit"
              size="default"
              disabled={loading || query.trim().length < minChars}
              className="h-10 px-4"
            >
              <Search className="w-3.5 h-3.5 mr-1.5" />
              <span>{loading ? "Searching..." : "Search"}</span>
            </PrimaryButton>
          </form>
          <p className="text-[11px] text-slate-500 mt-1.5">
            Enter at least {minChars} characters to search (shows top {maxResults} closest matches)
          </p>
        </div>

        {/* Results Body */}
        <div className="p-4 min-h-[260px] max-h-[420px] overflow-y-auto bg-slate-50/40">
          {loading ? (
            <div className="py-16 text-center text-xs text-slate-500">
              Searching matching {itemLabel}...
            </div>
          ) : !searched ? (
            <div className="py-12 text-center space-y-2">
              <div className="w-12 h-12 rounded-full bg-blue-50 text-blue-600 flex items-center justify-center mx-auto">
                <Search className="w-5 h-5" />
              </div>
              <h4 className="text-sm font-bold text-slate-800">Ready to search</h4>
              <p className="text-xs text-slate-500 max-w-sm mx-auto">{readyDescription}</p>
            </div>
          ) : results.length === 0 ? (
            <div className="py-12 text-center space-y-1">
              <h4 className="text-sm font-semibold text-slate-800">No matching {itemLabel} found</h4>
              <p className="text-xs text-slate-500">Try a different ID, name, or keyword.</p>
            </div>
          ) : (
            <div className="space-y-2">
              <div className="flex items-center justify-between text-[11px] text-slate-500 px-1 pb-1">
                {/* <span>
                  Showing top <strong className="text-slate-700">{results.length}</strong> of{" "}
                  <strong className="text-slate-700">{totalCount}</strong> matching {itemLabel}
                </span> */}
              </div>
              <div className="divide-y divide-slate-200 rounded-xl border border-slate-200 bg-white overflow-hidden">
                {results.map((item, idx) => {
                  const itemTitle = getTitle(item);
                  const code = getCode ? getCode(item) : null;
                  const sub = getSubtitle ? getSubtitle(item) : null;
                  const badge = getStatus ? getStatus(item) : null;

                  return (
                    <div
                      key={getKey(item, idx)}
                      onClick={() => {
                        onOpenChange(false);
                        onSelect(item);
                      }}
                      className="flex items-center justify-between gap-3 px-3.5 py-2.5 hover:bg-blue-50/60 cursor-pointer transition-colors"
                    >
                      <div className="flex items-center gap-3 min-w-0">
                        <div className="w-8 h-8 rounded-full bg-blue-600 text-white text-xs font-bold flex items-center justify-center shrink-0">
                          {getInitials(itemTitle)}
                        </div>
                        <div className="min-w-0">
                          <div className="flex items-center gap-2">
                            <span className="text-xs font-semibold text-slate-900 truncate">
                              {itemTitle}
                            </span>
                            {code && (
                              <span className="text-[11px] font-mono text-slate-500 shrink-0">
                                {code}
                              </span>
                            )}
                          </div>
                          {sub && (
                            <div className="text-[11px] text-slate-500 truncate">{sub}</div>
                          )}
                        </div>
                      </div>
                      <div className="flex items-center gap-2 shrink-0">
                        {badge && <StatusBadge status={badge.status} label={badge.label} />}
                        {secondaryActionLabel && onSecondaryAction && (
                          <SecondaryButton
                            type="button"
                            size="sm"
                            onClick={(e) => {
                              e.stopPropagation();
                              onOpenChange(false);
                              onSecondaryAction(item);
                            }}
                          >
                            {secondaryActionLabel}
                          </SecondaryButton>
                        )}
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}

export default RecordSearchDialog;

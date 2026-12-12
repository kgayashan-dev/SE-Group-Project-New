"use client";
// Provides the reusable dark page header interface used across the frontend.

import React from "react";
import { RefreshCw, PanelLeftClose, PanelLeft } from "lucide-react";
import { useSidebar } from "@/Contexts/SidebarContext";
import NotificationBell from "./NotificationBell";

export interface DarkPageHeaderProps {
  icon?: React.ReactNode;
  breadcrumbs: string[];
  pageTitle: string;
  description?: string;
  onRefresh?: () => void;
  isRefreshing?: boolean;
  actions?: React.ReactNode;
  className?: string;
}

// Renders the dark page header interface and coordinates its data and user interactions.
export default function DarkPageHeader({
  icon,
  breadcrumbs,
  pageTitle,
  description,
  onRefresh,
  isRefreshing = false,
  actions,
  className = "",
}: DarkPageHeaderProps) {
  const { isSidebarHidden, toggleSidebar } = useSidebar();

  return (
    <header
      className={`bg-[var(--color-bg-header)] text-[var(--color-text-inverse)] px-2.5 sm:px-3 py-1.5 rounded-lg flex items-center justify-between shadow-xs border border-slate-800/80 transition-all ${className}`}
    >
      {/* Left: Sidebar Toggle + Icon + Breadcrumbs + Description */}
      <div className="flex items-center gap-2 min-w-0 flex-1 mr-2 text-xs">
        {/* Sidebar Toggle Button */}
        <button
          type="button"
          onClick={toggleSidebar}
          className="p-1 rounded-md text-slate-400 hover:text-white hover:bg-slate-800 transition-colors shrink-0 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--color-primary-ring)]"
          title={isSidebarHidden ? "Show Sidebar" : "Hide Sidebar"}
          aria-label={isSidebarHidden ? "Show Sidebar" : "Hide Sidebar"}
        >
          {isSidebarHidden ? (
            <PanelLeft className="w-4 h-4 text-blue-400" />
          ) : (
            <PanelLeftClose className="w-4 h-4" />
          )}
        </button>

        {/* Custom Page Icon */}
        {icon && <span className="shrink-0 text-blue-400">{icon}</span>}

        {/* Breadcrumbs */}
        <nav
          aria-label="Breadcrumb"
          className="flex items-center gap-1.5 min-w-0 overflow-hidden text-ellipsis whitespace-nowrap"
        >
          {breadcrumbs.map((crumb, idx) => (
            <React.Fragment key={`crumb-${crumb}-${idx}`}>
              <span className="text-slate-400 truncate hidden xs:inline">{crumb}</span>
              <span aria-hidden="true" className="text-slate-500 hidden xs:inline">›</span>
            </React.Fragment>
          ))}
          <h1 className="font-semibold text-white truncate">{pageTitle}</h1>
        </nav>

        {/* Subtitle / Description */}
        {/* {description && (
          <span className="hidden lg:inline text-slate-400 text-[11px] ml-2 pl-2 border-l border-slate-700 truncate max-w-md">
            {description}
          </span>
        )} */}
      </div>

      {/* Right: Actions and/or Refresh button */}
      <div className="flex items-center gap-1.5 shrink-0">
        <NotificationBell />
        {actions}

        {onRefresh && (
          <button
            type="button"
            onClick={onRefresh}
            disabled={isRefreshing}
            className="flex items-center gap-1.5 px-2.5 py-1 text-[11px] font-semibold text-slate-200 hover:text-white bg-slate-800/90 hover:bg-slate-700 rounded-md border border-slate-700 transition-colors disabled:opacity-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--color-primary-ring)]"
            title="Refresh Data"
          >
            <RefreshCw className={`w-3 h-3 ${isRefreshing ? "animate-spin" : ""}`} />
            <span className="hidden sm:inline">Refresh</span>
          </button>
        )}
      </div>
    </header>
  );
}

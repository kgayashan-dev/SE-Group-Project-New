"use client";
// Provides the reusable app alert interface used across the frontend.

import React from "react";
import {
  CheckCircle2,
  AlertCircle,
  AlertTriangle,
  Info,
  X,
  RotateCcw,
} from "lucide-react";
import { cn } from "@/lib/utils";

export type AlertVariant = "success" | "error" | "warning" | "info";

export interface AppAlertProps {
  variant?: AlertVariant;
  title?: React.ReactNode;
  message?: React.ReactNode;
  children?: React.ReactNode;
  onDismiss?: () => void;
  onRetry?: () => void;
  retryLabel?: string;
  className?: string;
}

const variantStyles: Record<
  AlertVariant,
  { container: string; icon: string; iconComponent: React.ComponentType<{ className?: string }> }
> = {
  success: {
    container: "bg-emerald-50 border-emerald-200 text-emerald-900",
    icon: "text-emerald-600",
    iconComponent: CheckCircle2,
  },
  error: {
    container: "bg-rose-50 border-rose-200 text-rose-900",
    icon: "text-rose-600",
    iconComponent: AlertCircle,
  },
  warning: {
    container: "bg-amber-50 border-amber-200 text-amber-900",
    icon: "text-amber-600",
    iconComponent: AlertTriangle,
  },
  info: {
    container: "bg-blue-50 border-blue-200 text-blue-900",
    icon: "text-blue-600",
    iconComponent: Info,
  },
};

// Renders the app alert interface and coordinates its data and user interactions.
export function AppAlert({
  variant = "info",
  title,
  message,
  children,
  onDismiss,
  onRetry,
  retryLabel = "Retry",
  className,
}: AppAlertProps) {
  const current = variantStyles[variant] || variantStyles.info;
  const IconComponent = current.iconComponent;
  const content = message || children;

  if (!content && !title) return null;

  return (
    <div
      role="alert"
      className={cn(
        "rounded-lg border px-3 py-2 text-xs flex items-start gap-2.5 transition-all shadow-2xs",
        current.container,
        className
      )}
    >
      <IconComponent className={cn("w-4 h-4 shrink-0 mt-0.5", current.icon)} />

      <div className="flex-1 min-w-0">
        {title && <div className="font-semibold mb-0.5">{title}</div>}
        {content && <div className="leading-relaxed break-words">{content}</div>}
      </div>

      <div className="flex items-center gap-1.5 shrink-0 ml-1">
        {onRetry && (
          <button
            type="button"
            onClick={onRetry}
            className="inline-flex items-center gap-1 text-[11px] font-semibold underline hover:no-underline px-1.5 py-0.5 rounded cursor-pointer transition-colors"
          >
            <RotateCcw className="w-3 h-3" />
            {retryLabel}
          </button>
        )}

        {onDismiss && (
          <button
            type="button"
            onClick={onDismiss}
            className="p-1 rounded-md hover:bg-black/5 opacity-70 hover:opacity-100 transition-opacity"
            title="Dismiss"
            aria-label="Dismiss alert"
          >
            <X className="w-3.5 h-3.5" />
          </button>
        )}
      </div>
    </div>
  );
}

export default AppAlert;

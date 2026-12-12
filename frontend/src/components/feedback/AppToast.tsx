"use client";

import React from "react";
import { CheckCircle2, AlertTriangle, AlertCircle, Info, X } from "lucide-react";
import { ToastItem, ToastType } from "@/Contexts/ToastContext";
import { cn } from "@/lib/utils";

export interface AppToastProps {
  item: ToastItem;
  onDismiss: (id: string) => void;
  onPause: (id: string) => void;
  onResume: (id: string) => void;
}

const variantStyles: Record<
  ToastType,
  {
    container: string;
    iconColor: string;
    closeColor: string;
    badgeBg: string;
    icon: React.ComponentType<{ className?: string }>;
    role: "status" | "alert";
    ariaLive: "polite" | "assertive";
  }
> = {
  success: {
    container: "bg-emerald-50 border-emerald-300 text-emerald-950 shadow-emerald-950/10",
    iconColor: "text-emerald-600",
    closeColor: "text-emerald-700 hover:text-emerald-950 hover:bg-emerald-100/80",
    badgeBg: "bg-emerald-200/80 text-emerald-900",
    icon: CheckCircle2,
    role: "status",
    ariaLive: "polite",
  },
  warning: {
    container: "bg-amber-50 border-amber-300 text-amber-950 shadow-amber-950/10",
    iconColor: "text-amber-600",
    closeColor: "text-amber-700 hover:text-amber-950 hover:bg-amber-100/80",
    badgeBg: "bg-amber-200/80 text-amber-900",
    icon: AlertTriangle,
    role: "alert",
    ariaLive: "assertive",
  },
  error: {
    container: "bg-rose-50 border-rose-300 text-rose-950 shadow-rose-950/10",
    iconColor: "text-rose-600",
    closeColor: "text-rose-700 hover:text-rose-950 hover:bg-rose-100/80",
    badgeBg: "bg-rose-200/80 text-rose-900",
    icon: AlertCircle,
    role: "alert",
    ariaLive: "assertive",
  },
  info: {
    container: "bg-blue-50 border-blue-300 text-blue-950 shadow-blue-950/10",
    iconColor: "text-blue-600",
    closeColor: "text-blue-700 hover:text-blue-950 hover:bg-blue-100/80",
    badgeBg: "bg-blue-200/80 text-blue-900",
    icon: Info,
    role: "status",
    ariaLive: "polite",
  },
};

export function AppToast({ item, onDismiss, onPause, onResume }: AppToastProps) {
  const current = variantStyles[item.type] || variantStyles.info;
  const IconComponent = current.icon;

  return (
    <div
      role={current.role}
      aria-live={current.ariaLive}
      aria-atomic="true"
      onMouseEnter={() => onPause(item.id)}
      onMouseLeave={() => onResume(item.id)}
      onFocus={() => onPause(item.id)}
      onBlur={() => onResume(item.id)}
      tabIndex={0}
      data-toast-id={item.id}
      className={cn(
        "pointer-events-auto flex items-start gap-3 w-full max-w-lg rounded-xl border p-3.5 shadow-lg",
        "transition-all duration-200 ease-out",
        "focus:outline-none focus-visible:ring-2 focus-visible:ring-slate-400 focus-visible:ring-offset-2",
        "motion-safe:animate-in motion-safe:fade-in motion-safe:slide-in-from-top-3",
        current.container
      )}
    >
      <IconComponent className={cn("w-5 h-5 shrink-0 mt-0.5", current.iconColor)} aria-hidden="true" />

      <div className="flex-1 min-w-0 pr-1">
        {item.title && (
          <div className="font-semibold text-xs tracking-tight mb-0.5">
            {item.title}
          </div>
        )}
        <div className="text-xs font-normal leading-relaxed break-words">
          {item.message}
        </div>
      </div>

      {item.repeatCount && item.repeatCount > 1 && (
        <span
          className={cn(
            "shrink-0 inline-flex items-center px-1.5 py-0.5 rounded-full text-[10px] font-bold tracking-tight",
            current.badgeBg
          )}
          title={`Repeated ${item.repeatCount} times`}
        >
          ×{item.repeatCount}
        </span>
      )}

      <button
        type="button"
        onClick={(e) => {
          e.stopPropagation();
          onDismiss(item.id);
        }}
        aria-label="Dismiss notification"
        className={cn(
          "shrink-0 p-1 rounded-md transition-colors cursor-pointer -mr-1 -mt-0.5",
          current.closeColor
        )}
      >
        <X className="w-4 h-4" />
      </button>
    </div>
  );
}

export default AppToast;

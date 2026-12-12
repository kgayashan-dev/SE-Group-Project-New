"use client";
// Provides the reusable confirm dialog interface used across the frontend.

import React from "react";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { AlertCircle, AlertTriangle, Info, Loader2 } from "lucide-react";
import { cn } from "@/lib/utils";

export type ConfirmVariant = "danger" | "warning" | "primary";

export interface ConfirmDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  message: React.ReactNode;
  confirmLabel?: string;
  cancelLabel?: string;
  variant?: ConfirmVariant;
  isLoading?: boolean;
  onConfirm: () => void | Promise<void>;
  maxWidth?: string;
}

// Renders the confirm dialog interface and coordinates its data and user interactions.
export function ConfirmDialog({
  open,
  onOpenChange,
  title,
  message,
  confirmLabel = "Confirm",
  cancelLabel = "Cancel",
  variant = "danger",
  isLoading = false,
  onConfirm,
  maxWidth = "max-w-md",
}: ConfirmDialogProps) {
  let icon = <AlertCircle className="w-5 h-5 text-rose-600" />;
  let confirmBtnClass = "bg-rose-600 hover:bg-rose-700 text-white";

  if (variant === "warning") {
    icon = <AlertTriangle className="w-5 h-5 text-amber-600" />;
    confirmBtnClass = "bg-amber-600 hover:bg-amber-700 text-white";
  } else if (variant === "primary") {
    icon = <Info className="w-5 h-5 text-blue-600" />;
    confirmBtnClass = "bg-blue-600 hover:bg-blue-700 text-white";
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className={cn("p-4 sm:p-5 gap-3", maxWidth)}>
        <DialogHeader className="flex flex-row items-start gap-3 space-y-0 text-left">
          <div className="shrink-0 p-1.5 rounded-full bg-slate-100">
            {icon}
          </div>
          <div className="flex-1 min-w-0">
            <DialogTitle className="text-sm font-semibold text-slate-900">
              {title}
            </DialogTitle>
            <DialogDescription asChild>
              <div className="text-xs text-slate-600 mt-1 leading-relaxed">
                {message}
              </div>
            </DialogDescription>
          </div>
        </DialogHeader>

        <DialogFooter className="mt-2 flex items-center justify-end gap-2 pt-2 border-t border-slate-100">
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => onOpenChange(false)}
            disabled={isLoading}
          >
            {cancelLabel}
          </Button>
          <Button
            type="button"
            size="sm"
            onClick={onConfirm}
            disabled={isLoading}
            className={cn("min-w-[80px]", confirmBtnClass)}
          >
            {isLoading ? (
              <span className="flex items-center gap-1.5">
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                <span>Processing...</span>
              </span>
            ) : (
              confirmLabel
            )}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

export default ConfirmDialog;

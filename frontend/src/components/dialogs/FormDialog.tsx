"use client";
// Provides the reusable form dialog interface used across the frontend.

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
import { Loader2, X } from "lucide-react";
import { cn } from "@/lib/utils";

export interface FormDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description?: string;
  children: React.ReactNode;
  onSubmit?: (e: React.FormEvent) => void;
  submitLabel?: string;
  cancelLabel?: string;
  isSubmitting?: boolean;
  submitDisabled?: boolean;
  preventOutsideDismiss?: boolean;
  maxWidth?: string;
  footer?: React.ReactNode;
}

// Renders the form dialog interface and coordinates its data and user interactions.
export function FormDialog({
  open,
  onOpenChange,
  title,
  description,
  children,
  onSubmit,
  submitLabel = "Save Changes",
  cancelLabel = "Cancel",
  isSubmitting = false,
  submitDisabled = false,
  preventOutsideDismiss = false,
  maxWidth = "max-w-lg",
  footer,
}: FormDialogProps) {
  const content = (
    <>
      <DialogHeader className="border-b border-slate-100 pb-3 shrink-0">
        <DialogTitle className="text-sm font-semibold text-slate-800">
          {title}
        </DialogTitle>
        {description && (
          <DialogDescription className="text-xs text-slate-500 mt-0.5">
            {description}
          </DialogDescription>
        )}
      </DialogHeader>

      <div className="py-3 flex-1 min-h-0 overflow-y-auto px-0.5 custom-scrollbar">
        {children}
      </div>

      <DialogFooter className="border-t border-slate-100 pt-3 shrink-0 flex items-center justify-end gap-2">
        {footer ? (
          footer
        ) : (
          <>
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => onOpenChange(false)}
              disabled={isSubmitting}
            >
              {cancelLabel}
            </Button>
            {onSubmit && (
              <Button
                type="submit"
                size="sm"
                disabled={isSubmitting || submitDisabled}
                className="bg-blue-600 hover:bg-blue-700 text-white min-w-[90px]"
              >
                {isSubmitting ? (
                  <span className="flex items-center gap-1.5">
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    <span>Saving...</span>
                  </span>
                ) : (
                  submitLabel
                )}
              </Button>
            )}
          </>
        )}
      </DialogFooter>
    </>
  );

  return (
    <Dialog
      open={open}
      onOpenChange={(nextOpen) => {
        if (!nextOpen && preventOutsideDismiss) return;
        onOpenChange(nextOpen);
      }}
    >
      <DialogContent
        className={cn("flex flex-col max-h-[92vh] p-4 sm:p-5 gap-0", maxWidth)}
        showCloseButton={!preventOutsideDismiss}
        onInteractOutside={(event) => {
          if (preventOutsideDismiss) event.preventDefault();
        }}
      >
        {preventOutsideDismiss && (
          <button
            type="button"
            onClick={() => onOpenChange(false)}
            disabled={isSubmitting}
            className="absolute right-4 top-4 rounded-lg p-1 text-slate-400 opacity-70 transition-opacity hover:opacity-100 hover:bg-slate-100 focus:outline-none focus:ring-2 focus:ring-blue-500/20 disabled:pointer-events-none"
            aria-label="Close"
          >
            <X className="h-4 w-4" />
          </button>
        )}
        {onSubmit ? (
          <form
            onSubmit={(e) => {
              e.preventDefault();
              onSubmit(e);
            }}
            className="contents"
          >
            {content}
          </form>
        ) : (
          content
        )}
      </DialogContent>
    </Dialog>
  );
}

export default FormDialog;

"use client";

import React, { useState } from "react";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { ShieldAlert, Loader2, Eye, EyeOff } from "lucide-react";
import { apiFetch } from "@/utils/apiClient";
import { setCsrfToken } from "@/utils/auth";

export interface ReauthenticationDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSuccess: () => void;
  title?: string;
  description?: string;
}

export function ReauthenticationDialog({
  open,
  onOpenChange,
  onSuccess,
  title = "Confirm Your Password",
  description = "This sensitive administrative operation requires recent authentication. Please confirm your password to proceed.",
}: ReauthenticationDialogProps) {
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const handleOpenChange = (nextOpen: boolean) => {
    if (!nextOpen) {
      setPassword("");
      setShowPassword(false);
      setErrorMessage(null);
      setIsSubmitting(false);
    }
    onOpenChange(nextOpen);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!password.trim() || isSubmitting) return;

    setIsSubmitting(true);
    setErrorMessage(null);

    try {
      const res = await apiFetch("/api/Auth/reauthenticate", {
        method: "POST",
        body: JSON.stringify({ password }),
        skipAuthRedirect: true,
      });

      if (!res.ok) {
        const data = await res.json().catch(() => ({}));
        setErrorMessage(data?.message || "Invalid password. Please try again.");
        setIsSubmitting(false);
        return;
      }

      const data = await res.json();
      if (data?.csrfToken) {
        setCsrfToken(data.csrfToken);
      }

      handleOpenChange(false);
      onSuccess();
    } catch {
      setErrorMessage("Network error occurred. Please try again.");
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogContent className="max-w-md p-5 gap-4">
        <form onSubmit={handleSubmit} className="space-y-4">
          <DialogHeader className="flex flex-row items-start gap-3 space-y-0 text-left">
            <div className="shrink-0 p-2 rounded-full bg-amber-100 text-amber-600">
              <ShieldAlert className="w-5 h-5" />
            </div>
            <div>
              <DialogTitle className="text-base font-semibold text-slate-900">
                {title}
              </DialogTitle>
              <DialogDescription className="text-xs text-slate-500 mt-1">
                {description}
              </DialogDescription>
            </div>
          </DialogHeader>

          {errorMessage && (
            <div
              role="alert"
              className="text-xs text-rose-600 bg-rose-50 border border-rose-200 rounded-md p-2.5"
            >
              {errorMessage}
            </div>
          )}

          <div className="space-y-1.5">
            <label
              htmlFor="reauth-password-input"
              className="text-xs font-medium text-slate-700"
            >
              Current Password
            </label>
            <div className="relative">
              <input
                id="reauth-password-input"
                type={showPassword ? "text" : "password"}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
                autoFocus
                disabled={isSubmitting}
                autoComplete="current-password"
                placeholder="Enter your current password"
                className="w-full text-xs px-3 py-2 border border-slate-300 rounded-md focus:outline-none focus:ring-2 focus:ring-blue-500 pr-9"
              />
              <button
                type="button"
                tabIndex={-1}
                onClick={() => setShowPassword(!showPassword)}
                className="absolute inset-y-0 right-0 px-2.5 flex items-center text-slate-400 hover:text-slate-600"
              >
                {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
              </button>
            </div>
          </div>

          <DialogFooter className="flex items-center justify-end gap-2 pt-2 border-t border-slate-100">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={isSubmitting}
              onClick={() => onOpenChange(false)}
            >
              Cancel
            </Button>
            <Button
              type="submit"
              size="sm"
              disabled={isSubmitting || !password.trim()}
              className="bg-blue-600 hover:bg-blue-700 text-white"
            >
              {isSubmitting ? (
                <>
                  <Loader2 className="w-3.5 h-3.5 mr-1.5 animate-spin" />
                  Verifying...
                </>
              ) : (
                "Confirm & Proceed"
              )}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

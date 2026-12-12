"use client";

import { useState, type FormEvent } from "react";
import { Eye, EyeOff } from "lucide-react";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { OutlineButton, PrimaryButton } from "@/components/ui/button";
import { apiFetch } from "@/utils/apiClient";
import { setCsrfToken } from "@/utils/auth";
import { broadcastAuthEvent } from "@/utils/authSync";
import { setFlashToast } from "@/utils/toast";

type Props = { open: boolean; onOpenChange: (open: boolean) => void };

export function ChangePasswordDialog({ open, onOpenChange }: Props) {
  const [currentPassword, setCurrentPassword] = useState("");
  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [visible, setVisible] = useState({ current: false, new: false, confirm: false });
  const [error, setError] = useState("");
  const [submitting, setSubmitting] = useState(false);

  const close = (nextOpen: boolean) => {
    if (submitting) return;
    if (!nextOpen) {
      setCurrentPassword("");
      setPassword("");
      setConfirmPassword("");
      setVisible({ current: false, new: false, confirm: false });
      setError("");
    }
    onOpenChange(nextOpen);
  };

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (submitting) return;
    if (password !== confirmPassword) {
      setError("New password and confirmation do not match.");
      return;
    }
    setSubmitting(true);
    setError("");
    try {
      const response = await apiFetch("/api/Auth/PasswordChange", {
        method: "POST",
        body: JSON.stringify({ currentPassword, password, confirmPassword }),
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) {
        setError(result?.message || "Could not change your password. Please try again.");
        return;
      }
      if (result?.csrfToken) setCsrfToken(result.csrfToken);
      broadcastAuthEvent({ type: "REAUTHENTICATED", timestamp: Date.now(), sessionGeneration: result?.sessionGeneration });
      setFlashToast({ type: "success", title: "Password changed", message: "Your password was changed successfully." });
      window.location.reload();
    } catch {
      setError("Could not connect to the server. Please try again.");
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle>Change My Password</DialogTitle>
          <DialogDescription>Enter your current password and choose a new one.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          {error && <div role="alert" className="rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm text-rose-700">{error}</div>}
          <label className="block text-sm font-medium text-slate-700">
            Current password
            <span className="relative mt-1 block">
              <input type={visible.current ? "text" : "password"} autoComplete="current-password" required value={currentPassword} onChange={(e) => setCurrentPassword(e.target.value)} disabled={submitting} className="w-full rounded-lg border border-slate-300 px-3 py-2 pr-10" />
              <button type="button" aria-label={visible.current ? "Hide current password" : "Show current password"} aria-pressed={visible.current} onClick={() => setVisible((prev) => ({ ...prev, current: !prev.current }))} className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700">
                {visible.current ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
              </button>
            </span>
          </label>
          <label className="block text-sm font-medium text-slate-700">
            New password
            <span className="relative mt-1 block">
              <input type={visible.new ? "text" : "password"} autoComplete="new-password" required minLength={8} value={password} onChange={(e) => setPassword(e.target.value)} disabled={submitting} className="w-full rounded-lg border border-slate-300 px-3 py-2 pr-10" />
              <button type="button" aria-label={visible.new ? "Hide new password" : "Show new password"} aria-pressed={visible.new} onClick={() => setVisible((prev) => ({ ...prev, new: !prev.new }))} className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700">
                {visible.new ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
              </button>
            </span>
          </label>
          <label className="block text-sm font-medium text-slate-700">
            Confirm new password
            <span className="relative mt-1 block">
              <input type={visible.confirm ? "text" : "password"} autoComplete="new-password" required minLength={8} value={confirmPassword} onChange={(e) => setConfirmPassword(e.target.value)} disabled={submitting} className="w-full rounded-lg border border-slate-300 px-3 py-2 pr-10" />
              <button type="button" aria-label={visible.confirm ? "Hide confirmation password" : "Show confirmation password"} aria-pressed={visible.confirm} onClick={() => setVisible((prev) => ({ ...prev, confirm: !prev.confirm }))} className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700">
                {visible.confirm ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
              </button>
            </span>
          </label>
          <p className="text-xs text-slate-500">Use at least 8 characters, including uppercase, lowercase, a number and a special character.</p>
          <div className="flex justify-end gap-2">
            <OutlineButton type="button" onClick={() => close(false)} disabled={submitting}>
              Cancel
            </OutlineButton>
            <PrimaryButton type="submit" loading={submitting}>
              {submitting ? "Changing..." : "Change password"}
            </PrimaryButton>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  );
}

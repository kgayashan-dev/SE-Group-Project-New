"use client";

import React, { useEffect, useRef, useSyncExternalStore } from "react";
import { createPortal } from "react-dom";
import { useAppToast } from "@/Contexts/ToastContext";
import { AppToast } from "./AppToast";

const emptySubscribe = () => () => {};

export function AppToastViewport() {
  const { toasts, dismiss, pauseToast, resumeToast } = useAppToast();
  const mounted = useSyncExternalStore(emptySubscribe, () => true, () => false);
  const containerRef = useRef<HTMLDivElement>(null);

  // Handle clicking outside the toast container to dismiss the active/latest toast
  useEffect(() => {
    if (toasts.length === 0) return;

    const handlePointerDown = (event: PointerEvent) => {
      if (!containerRef.current) return;

      const target = event.target as Node | null;
      if (!target) return;

      // If the click is inside the toast container, do not dismiss via outside click
      if (containerRef.current.contains(target)) {
        return;
      }

      // Check if clicking inside a dialog overlay or interactive modal to avoid interfering with dialog actions
      const insideDialog = (target as HTMLElement).closest?.('[role="dialog"], [role="alertdialog"], [data-radix-portal]');
      if (insideDialog) {
        // If clicking inside a modal or dialog, don't dismiss toast to preserve dialog focus
        return;
      }

      // User clicked outside the toast viewport on the general page: dismiss the active (top) toast
      dismiss();
    };

    document.addEventListener("pointerdown", handlePointerDown, { passive: true });
    return () => {
      document.removeEventListener("pointerdown", handlePointerDown);
    };
  }, [toasts.length, dismiss]);

  // Handle Escape key to dismiss top toast
  useEffect(() => {
    if (toasts.length === 0) return;

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        // Do not intercept Escape if an active modal dialog is currently open
        const activeModal = document.querySelector('[role="dialog"][data-state="open"], [role="alertdialog"][data-state="open"]');
        if (activeModal) {
          return;
        }

        event.preventDefault();
        dismiss();
      }
    };

    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [toasts.length, dismiss]);

  if (!mounted || typeof document === "undefined" || toasts.length === 0) {
    return null;
  }

  return createPortal(
    <div
      ref={containerRef}
      aria-label="Notifications"
      className="fixed top-5 left-1/2 -translate-x-1/2 z-[9999] pointer-events-none flex flex-col items-center gap-2.5 w-[calc(100vw-32px)] sm:w-full sm:max-w-md md:max-w-lg transition-all"
    >
      {toasts.map((toast) => (
        <AppToast
          key={toast.id}
          item={toast}
          onDismiss={dismiss}
          onPause={pauseToast}
          onResume={resumeToast}
        />
      ))}
    </div>,
    document.body
  );
}

export default AppToastViewport;

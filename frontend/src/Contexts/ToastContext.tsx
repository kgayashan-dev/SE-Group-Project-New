"use client";

import React, { createContext, useContext, useState, useCallback, useRef, useEffect } from "react";
import { AppToastViewport } from "@/components/feedback/AppToastViewport";
import { consumeFlashToast } from "@/utils/toast";

export type ToastType = "success" | "warning" | "error" | "info";

export interface ToastItem {
  id: string;
  type: ToastType;
  title?: string;
  message: string;
  duration?: number | null; // null or 0 means persistent
  createdAt: number;
  repeatCount?: number;
}

export interface ToastOptions {
  type?: ToastType;
  title?: string;
  message: string;
  duration?: number | null;
}

export interface ToastContextValue {
  show: (options: ToastOptions | string, type?: ToastType) => string;
  success: (message: string, title?: string, duration?: number | null) => string;
  warning: (message: string, title?: string, duration?: number | null) => string;
  error: (message: string, title?: string, duration?: number | null) => string;
  info: (message: string, title?: string, duration?: number | null) => string;
  dismiss: (id?: string) => void;
  dismissAll: () => void;
  toasts: ToastItem[];
  pauseToast: (id: string) => void;
  resumeToast: (id: string) => void;
}

const ToastContext = createContext<ToastContextValue | undefined>(undefined);

const DEFAULT_DURATIONS: Record<ToastType, number> = {
  success: 3500,
  info: 4000,
  warning: 5000,
  error: 7000,
};

const MAX_VISIBLE_TOASTS = 3;
const DEDUPLICATION_WINDOW_MS = 2000;

let toastIdCounter = 0;
function generateToastId(): string {
  toastIdCounter += 1;
  return `app-toast-${Date.now()}-${toastIdCounter}`;
}

export function AppToastProvider({ children }: { children: React.ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const timersRef = useRef<Map<string, { timerId: NodeJS.Timeout; remaining: number; startedAt: number }>>(new Map());
  const toastsRef = useRef<ToastItem[]>([]);
  useEffect(() => {
    toastsRef.current = toasts;
  }, [toasts]);

  const clearToastTimer = useCallback((id: string) => {
    const entry = timersRef.current.get(id);
    if (entry) {
      clearTimeout(entry.timerId);
      timersRef.current.delete(id);
    }
  }, []);

  const dismiss = useCallback((id?: string) => {
    if (id) {
      clearToastTimer(id);
      setToasts((prev) => prev.filter((t) => t.id !== id));
    } else {
      // Dismiss the latest / top toast
      setToasts((prev) => {
        if (prev.length === 0) return prev;
        const [first, ...rest] = prev;
        clearToastTimer(first.id);
        return rest;
      });
    }
  }, [clearToastTimer]);

  const dismissAll = useCallback(() => {
    timersRef.current.forEach((entry) => clearTimeout(entry.timerId));
    timersRef.current.clear();
    setToasts([]);
  }, []);

  const startToastTimer = useCallback((id: string, duration: number) => {
    clearToastTimer(id);
    if (duration <= 0) return;

    const timerId = setTimeout(() => {
      dismiss(id);
    }, duration);

    timersRef.current.set(id, {
      timerId,
      remaining: duration,
      startedAt: Date.now(),
    });
  }, [clearToastTimer, dismiss]);

  const pauseToast = useCallback((id: string) => {
    const entry = timersRef.current.get(id);
    if (entry) {
      clearTimeout(entry.timerId);
      const elapsed = Date.now() - entry.startedAt;
      const remaining = Math.max(0, entry.remaining - elapsed);
      timersRef.current.set(id, {
        timerId: entry.timerId,
        remaining,
        startedAt: Date.now(),
      });
    }
  }, []);

  const resumeToast = useCallback((id: string) => {
    const entry = timersRef.current.get(id);
    if (entry && entry.remaining > 0) {
      clearTimeout(entry.timerId);
      const timerId = setTimeout(() => {
        dismiss(id);
      }, entry.remaining);

      timersRef.current.set(id, {
        timerId,
        remaining: entry.remaining,
        startedAt: Date.now(),
      });
    }
  }, [dismiss]);

  const show = useCallback((options: ToastOptions | string, explicitType?: ToastType): string => {
    const opt: ToastOptions = typeof options === "string"
      ? { message: options, type: explicitType || "info" }
      : { ...options, type: options.type || explicitType || "info" };

    const type = opt.type || "info";
    const rawMessage = (opt.message || "").trim();
    if (!rawMessage) return "";

    const duration = opt.duration === null || opt.duration === 0
      ? null
      : (typeof opt.duration === "number" ? opt.duration : DEFAULT_DURATIONS[type]);

    const now = Date.now();

    // Check for rapid identical duplicate within DEDUPLICATION_WINDOW_MS
    const existingIndex = toastsRef.current.findIndex(
      (t) => t.type === type && t.message === rawMessage && (now - t.createdAt) < DEDUPLICATION_WINDOW_MS
    );

    if (existingIndex !== -1) {
      const existing = toastsRef.current[existingIndex];
      const newRepeat = (existing.repeatCount || 1) + 1;

      setToasts((prev) => {
        const updated = [...prev];
        updated[existingIndex] = {
          ...existing,
          repeatCount: newRepeat,
          createdAt: now,
        };
        return updated;
      });

      // Reset auto-dismiss timer on duplicate trigger
      if (duration !== null && duration > 0) {
        startToastTimer(existing.id, duration);
      }
      return existing.id;
    }

    const id = generateToastId();
    const newToast: ToastItem = {
      id,
      type,
      title: opt.title,
      message: rawMessage,
      duration,
      createdAt: now,
      repeatCount: 1,
    };

    setToasts((prev) => {
      // Prepend newest to show at top, clamp stack to MAX_VISIBLE_TOASTS
      const next = [newToast, ...prev];
      if (next.length > MAX_VISIBLE_TOASTS) {
        const removed = next.slice(MAX_VISIBLE_TOASTS);
        removed.forEach((t) => clearToastTimer(t.id));
        return next.slice(0, MAX_VISIBLE_TOASTS);
      }
      return next;
    });

    if (duration !== null && duration > 0) {
      startToastTimer(id, duration);
    }

    return id;
  }, [clearToastTimer, startToastTimer]);

  const success = useCallback((message: string, title?: string, duration?: number | null) => {
    return show({ type: "success", title, message, duration });
  }, [show]);

  const warning = useCallback((message: string, title?: string, duration?: number | null) => {
    return show({ type: "warning", title, message, duration });
  }, [show]);

  const error = useCallback((message: string, title?: string, duration?: number | null) => {
    return show({ type: "error", title, message, duration });
  }, [show]);

  const info = useCallback((message: string, title?: string, duration?: number | null) => {
    return show({ type: "info", title, message, duration });
  }, [show]);

  // Global event listener so non-react utilities can dispatch notifications cleanly
  useEffect(() => {
    const handleGlobalToast = (e: Event) => {
      const customEvent = e as CustomEvent<{
        type?: ToastType;
        title?: string;
        message: string;
        duration?: number | null;
      }>;
      if (customEvent.detail && customEvent.detail.message) {
        show(customEvent.detail);
      }
    };

    window.addEventListener("app:toast", handleGlobalToast);
    return () => {
      window.removeEventListener("app:toast", handleGlobalToast);
    };
  }, [show]);

  // Check and display single-use flash toasts preserved across page refresh or redirect
  useEffect(() => {
    const flash = consumeFlashToast();
    if (flash) {
      show(flash);
    }
  }, [show]);

  // Clean up all timers on unmount
  useEffect(() => {
    const currentTimers = timersRef.current;
    return () => {
      currentTimers.forEach((entry) => clearTimeout(entry.timerId));
      currentTimers.clear();
    };
  }, []);

  const value: ToastContextValue = {
    show,
    success,
    warning,
    error,
    info,
    dismiss,
    dismissAll,
    toasts,
    pauseToast,
    resumeToast,
  };

  return (
    <ToastContext.Provider value={value}>
      {children}
      <AppToastViewport />
    </ToastContext.Provider>
  );
}

export function useAppToast(): ToastContextValue {
  const context = useContext(ToastContext);
  if (!context) {
    throw new Error("useAppToast must be used within an AppToastProvider");
  }
  return context;
}

export { dispatchGlobalToast } from "@/utils/toast";

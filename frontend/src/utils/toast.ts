// Global toast event dispatcher for non-React contexts (e.g. apiClient, background handlers)

export type ToastType = "success" | "warning" | "error" | "info";

export interface GlobalToastDetail {
  type?: ToastType;
  title?: string;
  message: string;
  duration?: number | null;
}

export const FLASH_TOAST_KEY = "gp_flash_toast";

/**
 * Stores a single-use flash toast in tab-isolated sessionStorage so it survives
 * an immediate page refresh or redirect and is displayed exactly once upon landing.
 */
export function setFlashToast(options: GlobalToastDetail | string, type?: ToastType): void {
  if (typeof window === "undefined") return;
  const detail: GlobalToastDetail =
    typeof options === "string"
      ? { message: options, type: type || "info" }
      : { ...options, type: options.type || type || "info" };

  try {
    sessionStorage.setItem(FLASH_TOAST_KEY, JSON.stringify(detail));
  } catch {
    // Suppress storage quota or private-mode restrictions
  }
}

/**
 * Reads and immediately purges the flash toast from sessionStorage, ensuring it
 * is shown exactly once and never reappears on ordinary focus or refresh.
 */
export function consumeFlashToast(): GlobalToastDetail | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = sessionStorage.getItem(FLASH_TOAST_KEY);
    if (!raw) return null;
    sessionStorage.removeItem(FLASH_TOAST_KEY);
    const parsed = JSON.parse(raw);
    if (parsed && typeof parsed.message === "string") {
      return parsed as GlobalToastDetail;
    }
  } catch {
    // Ignore JSON parse errors
  }
  return null;
}

/**
 * Dispatches a global toast event that is caught and presented by the root AppToastProvider.
 */
export function dispatchGlobalToast(
  options: GlobalToastDetail | string,
  type?: ToastType
): void {
  if (typeof window === "undefined") return;
  const detail: GlobalToastDetail =
    typeof options === "string"
      ? { message: options, type: type || "info" }
      : { ...options, type: options.type || type || "info" };

  window.dispatchEvent(
    new CustomEvent("app:toast", {
      detail,
    })
  );
}

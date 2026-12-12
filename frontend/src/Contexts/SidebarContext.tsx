"use client";
// Provides shared sidebar context state to the frontend component tree.

import { createContext, useContext, useCallback, useSyncExternalStore } from "react";

interface SidebarContextType {
  isSidebarHidden: boolean;
  toggleSidebar: () => void;
  setSidebarHidden: (hidden: boolean) => void;
}

const SidebarContext = createContext<SidebarContextType>({
  isSidebarHidden: false,
  toggleSidebar: () => {},
  setSidebarHidden: () => {},
});

const SIDEBAR_STORAGE_KEY = "sidebar_hidden";
const SIDEBAR_EVENT = "sidebar_hidden_change";

// Performs subscribe for this feature.
function subscribe(callback: () => void): () => void {
  if (typeof window === "undefined") return () => {};
  window.addEventListener("storage", callback);
  window.addEventListener(SIDEBAR_EVENT, callback);
  return () => {
    window.removeEventListener("storage", callback);
    window.removeEventListener(SIDEBAR_EVENT, callback);
  };
}

// Returns the result produced by get snapshot.
function getSnapshot(): boolean {
  if (typeof window === "undefined") return false;
  try {
    return localStorage.getItem(SIDEBAR_STORAGE_KEY) === "true";
  } catch {
    return false;
  }
}

// Returns the result produced by get server snapshot.
function getServerSnapshot(): boolean {
  return false;
}

// Renders the sidebar provider interface and coordinates its data and user interactions.
export function SidebarProvider({ children }: { children: React.ReactNode }) {
  const isSidebarHidden = useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);

  const setSidebarHidden = useCallback((hidden: boolean) => {
    try {
      localStorage.setItem(SIDEBAR_STORAGE_KEY, String(hidden));
      window.dispatchEvent(new Event(SIDEBAR_EVENT));
    } catch {
      // Ignore localStorage write errors in private/restricted mode
    }
  }, []);

  const toggleSidebar = useCallback(() => {
    setSidebarHidden(!getSnapshot());
  }, [setSidebarHidden]);

  return (
    <SidebarContext.Provider
      value={{
        isSidebarHidden,
        toggleSidebar,
        setSidebarHidden,
      }}
    >
      {children}
    </SidebarContext.Provider>
  );
}

// Performs use sidebar for this feature.
export function useSidebar() {
  return useContext(SidebarContext);
}

"use client";
// Defines the layout frontend behavior used by this application.

import { useState, useEffect } from "react";
import AuthGuard from "@/components/AuthGuard";
import { UserProvider, useUser } from "@/Contexts/UserContext";
import { PermissionProvider } from "@/Contexts/PermissionContext";
import { SidebarProvider } from "@/Contexts/SidebarContext";
import Sidebar from "@/components/Sidebar";
import { getUserRole } from "@/utils/auth";
import { ReauthenticationDialog } from "@/components/dialogs";
import ConnectionBanner from "@/components/ConnectionBanner";
/** Renders the main layout inner interface and coordinates its page-level state and interactions. */
function MainLayoutInner({ children }: { children: React.ReactNode }) {
  const { user, isSwitchingAccount } = useUser();
  const [reauthOpen, setReauthOpen] = useState(false);
  const [reauthDescription, setReauthDescription] = useState<string | undefined>(undefined);

  useEffect(() => {
    /** Handles the reauth interaction and applies the related state or API updates. */
    const handleReauth = (e: Event) => {
      const customEvent = e as CustomEvent<{ message?: string }>;
      setReauthDescription(customEvent.detail?.message);
      setReauthOpen(true);
    };

    window.addEventListener("auth:reauth-required", handleReauth);
    return () => {
      window.removeEventListener("auth:reauth-required", handleReauth);
    };
  }, []);

  if (isSwitchingAccount) {
    return (
      <div className="fixed inset-0 z-[99999] flex flex-col items-center justify-center bg-slate-900 text-white">
        <div className="w-10 h-10 border-4 border-cyan-400 border-t-transparent rounded-full animate-spin mb-4" />
        <p className="text-base font-semibold text-slate-100">Switching Account...</p>
        <p className="text-xs text-slate-400 mt-1">Synchronizing verified session</p>
      </div>
    );
  }

  const role = user?.roleDisplayName || user?.roleName || getUserRole(user?.userName || "");

  return (
    <div className="fixed inset-0 flex overflow-hidden bg-slate-100">
      <ConnectionBanner />
      {/* Sidebar */}
      <Sidebar
        fullName={user?.displayName || user?.fullName || ""}
        userName={user?.userName || ""}
        role={role}
      />

      {/* Main content viewport */}
      <main className="flex-1 flex flex-col min-w-0 h-full overflow-y-auto overflow-x-hidden transition-all duration-300 custom-scrollbar">
        {/* Mobile top spacing */}
        <div className="md:hidden h-12 shrink-0" />
        <div className="flex-1 p-1.5 sm:p-2 lg:p-2.5 w-full max-w-none">
          {children}
        </div>
      </main>

      <ReauthenticationDialog
        open={reauthOpen}
        onOpenChange={setReauthOpen}
        description={reauthDescription}
        onSuccess={() => {
          setReauthOpen(false);
        }}
      />
    </div>
  );
}

// Renders the main layout interface and coordinates its data and user interactions.
export default function MainLayout({ children }: { children: React.ReactNode }) {
  return (
    /* Ensures that only authenticated users can view this page. */
    <AuthGuard>
      <UserProvider>
        <PermissionProvider>
          <SidebarProvider>
            <MainLayoutInner>{children}</MainLayoutInner>
          </SidebarProvider>
        </PermissionProvider>
      </UserProvider>
    </AuthGuard>
  );
}

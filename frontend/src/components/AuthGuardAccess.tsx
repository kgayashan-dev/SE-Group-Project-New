// components/AuthGuardAccess.tsx
// Finnect Digital Architecture: Page-level User Access ID Guard
"use client";
// Provides the reusable auth guard access interface used across the frontend.

import { usePermissions } from "@/Contexts/PermissionContext";
import { ShieldAlert, ArrowLeft } from "lucide-react";
import Link from "next/link";
import React from "react";

// Renders the auth guard access interface and coordinates its data and user interactions.
export default function AuthGuardAccess({
  children,
  requiredPermission,
}: {
  children: React.ReactNode;
  requiredPermission: number | number[];
}) {
  const { hasPermission, loading } = usePermissions();

  if (loading) {
    return (
      <div className="flex h-64 items-center justify-center">
        <div className="h-8 w-8 animate-spin rounded-full border-b-2 border-indigo-600"></div>
      </div>
    );
  }

  const isAllowed = Array.isArray(requiredPermission)
    ? requiredPermission.some((p) => hasPermission(p))
    : hasPermission(requiredPermission);


    console.log(isAllowed)
    console.log(isAllowed)
  const displayPermission = Array.isArray(requiredPermission)
    ? requiredPermission.join(" / ")
    : requiredPermission;

  if (!isAllowed) {
    return (
      <div className="flex flex-col items-center justify-center min-h-[50vh] p-8 text-center bg-white rounded-xl shadow-sm border border-gray-100 max-w-lg mx-auto mt-12">
        <div className="w-16 h-16 bg-red-50 text-red-600 rounded-full flex items-center justify-center mb-4">
          <ShieldAlert className="w-8 h-8" />
        </div>
        <h2 className="text-xl font-bold text-gray-900 mb-2">Access Restricted</h2>
        <p className="text-sm text-gray-600 mb-6">
          You do not have authorization to view this feature (Access ID:{" "}
          <span className="font-mono font-semibold text-gray-800">{displayPermission}</span>).
          Please contact your system administrator to assign the necessary role or permission.
        </p>
        {hasPermission(1001) ? (
          <Link
            href="/main/dashboard"
            className="inline-flex items-center gap-2 px-4 py-2 bg-indigo-600 text-white text-sm font-medium rounded-lg hover:bg-indigo-700 transition"
          >
            <ArrowLeft className="w-4 h-4" />
            Back to Dashboard
          </Link>
        ) : (
          <p className="text-xs text-slate-500 font-medium">
            Please choose an authorized module from the sidebar navigation.
          </p>
        )}
      </div>
    );
  }

  return <>{children}</>;
}

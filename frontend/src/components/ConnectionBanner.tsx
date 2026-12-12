"use client";
// components/ConnectionBanner.tsx
// Displays a non-intrusive top banner when connection to backend API is lost,
// alerting the user and indicating that actions requiring the API are temporarily paused.

import React, { useEffect, useState } from "react";
import { WifiOff, RefreshCw } from "lucide-react";
import { connectionManager, ConnectionStatus } from "@/utils/connectionManager";

export default function ConnectionBanner() {
  const [status, setStatus] = useState<ConnectionStatus>(connectionManager.getStatus());
  const [retrying, setRetrying] = useState(false);

  useEffect(() => {
    const unsubscribe = connectionManager.subscribe((newStatus) => {
      setStatus(newStatus);
      if (newStatus === "ONLINE") {
        setRetrying(false);
      }
    });
    return () => {
      unsubscribe();
    };
  }, []);

  if (status === "ONLINE") {
    return null;
  }

  const handleRetryNow = async () => {
    setRetrying(true);
    try {
      await connectionManager.probeImmediately();
    } finally {
      setRetrying(false);
    }
  };

  const isVerifying = status === "VERIFYING";

  return (
    <div
      role="alert"
      aria-live="assertive"
      className="fixed inset-0 z-[99990] flex flex-col items-center justify-center gap-4 bg-slate-950/95 px-6 text-center text-white"
    >
      <div className="flex items-center gap-3">
        {isVerifying ? (
          <RefreshCw className="w-5 h-5 text-amber-400 shrink-0 animate-spin" />
        ) : (
          <WifiOff className="w-5 h-5 text-amber-400 shrink-0 animate-pulse" />
        )}
        <span className="font-bold">
          {isVerifying ? "Connection restored. Verifying session…" : "Connection lost. Reconnecting…"}
        </span>
      </div>
      <p className="max-w-md text-sm text-slate-200">
        {isVerifying
          ? "Checking your session before reopening the application."
          : "The server is unavailable. You will return to sign in if the connection does not recover shortly."}
      </p>

      <button
        type="button"
        onClick={handleRetryNow}
        disabled={retrying || isVerifying}
        className="flex items-center gap-1.5 rounded-md bg-amber-400 px-3 py-2 text-xs font-semibold text-slate-950 transition-colors hover:bg-amber-300 disabled:opacity-50"
      >
        <RefreshCw className={`w-3.5 h-3.5 ${retrying || isVerifying ? "animate-spin" : ""}`} />
        <span>{isVerifying ? "Verifying…" : retrying ? "Checking…" : "Retry Now"}</span>
      </button>
    </div>
  );
}

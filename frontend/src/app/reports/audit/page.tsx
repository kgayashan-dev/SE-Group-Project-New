"use client";
// Redirects /reports/audit bookmarks to the canonical /main/audit viewer.

import { useEffect } from "react";
import { useRouter } from "next/navigation";
/** Renders the legacy audit reports redirect page interface and coordinates its page-level state and interactions. */
export default function LegacyAuditReportsRedirectPage() {
  const router = useRouter();

  useEffect(() => {
    router.replace("/main/audit");
  }, [router]);

  return (
    <div className="flex min-h-[240px] items-center justify-center text-xs text-slate-500">
      Redirecting to Audit Trail...
    </div>
  );
}

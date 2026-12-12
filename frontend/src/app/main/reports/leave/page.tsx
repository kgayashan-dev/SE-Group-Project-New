"use client";
// Renders the leave page and coordinates its data-loading and user actions.

import React from "react";
import { CalendarPlus } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the leave reports page interface and coordinates its data and user interactions.
export default function LeaveReportsPage() {
  return (
    <CategoryReportView
      category="LEAVE"
      requiredAccessId={ACCESS_ID.REPORTS_LEAVE}
      title="Enterprise Leave Reports"
      description="Organization-wide leave entitlements, balance histories, utilization analytics, approval turnaround, and audit reports across your authorized data scope."
      breadcrumbs={["Reports", "Leave Reports"]}
      icon={<CalendarPlus className="w-5 h-5 text-blue-500" />}
    />
  );
}

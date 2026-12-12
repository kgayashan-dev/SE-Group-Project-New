"use client";
// Renders the shifts page and coordinates its data-loading and user actions.

import React from "react";
import { CalendarClock } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the shift reports page interface and coordinates its data and user interactions.
export default function ShiftReportsPage() {
  return (
    <CategoryReportView
      category="SHIFT_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_SHIFT}
      title="Shift Reports"
      description="Work-shift definitions, employee roster schedules, shift change tracking, and departmental shift coverage."
      breadcrumbs={["Reports", "Shift Reports"]}
      icon={<CalendarClock className="w-5 h-5 text-blue-500" />}
    />
  );
}

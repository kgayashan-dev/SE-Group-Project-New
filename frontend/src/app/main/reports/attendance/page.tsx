"use client";
// Renders the attendance page and coordinates its data-loading and user actions.

import React from "react";
import { CalendarCheck } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the attendance reports page interface and coordinates its data and user interactions.
export default function AttendanceReportsPage() {
  return (
    <CategoryReportView
      category="ATTENDANCE_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_ATTENDANCE}
      title="Attendance Reports"
      description="Aggregated monthly attendance registers, scheduled working days, present/absent days, late arrivals, and approved overtime summaries."
      breadcrumbs={["Reports", "Attendance Reports"]}
      icon={<CalendarCheck className="w-5 h-5 text-blue-500" />}
    />
  );
}

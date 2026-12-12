"use client";
// Renders the my reports page and coordinates its data-loading and user actions.

import React from "react";
import { FileSpreadsheet } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../reports/components";

// Renders the my reports page interface and coordinates its data and user interactions.
export default function MyReportsPage() {
  return (
    <CategoryReportView
      category="MY_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_MY}
      title="My Reports"
      description="Personal employee self-service reporting covering your attendance details, leave history, and finalized payslips."
      breadcrumbs={["Reports", "My Reports"]}
      icon={<FileSpreadsheet className="w-5 h-5 text-blue-500" />}
    />
  );
}

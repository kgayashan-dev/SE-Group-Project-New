"use client";
// Renders the hr page and coordinates its data-loading and user actions.

import React from "react";
import { Building2 } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the hrreports page interface and coordinates its data and user interactions.
export default function HRReportsPage() {
  return (
    <CategoryReportView
      category="HR_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_HR}
      title="HR Reports"
      description="Workforce master records, organization hierarchy, department distributions, designations, and employee status tracking."
      breadcrumbs={["Reports", "HR Reports"]}
      icon={<Building2 className="w-5 h-5 text-blue-500" />}
    />
  );
}

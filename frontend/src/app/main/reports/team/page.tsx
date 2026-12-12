"use client";
// Renders the team page and coordinates its data-loading and user actions.

import React from "react";
import { Users } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the team reports page interface and coordinates its data and user interactions.
export default function TeamReportsPage() {
  return (
    <CategoryReportView
      category="TEAM_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_TEAM}
      title="Team Reports"
      description="Line manager operational reporting covering subordinate attendance tracking, leave requests, and scheduled absences across your reporting hierarchy."
      breadcrumbs={["Reports", "Team Reports"]}
      icon={<Users className="w-5 h-5 text-blue-500" />}
    />
  );
}

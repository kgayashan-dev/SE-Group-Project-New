"use client";
// Renders the executive page and coordinates its data-loading and user actions.

import React from "react";
import { TrendingUp } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the executive reports page interface and coordinates its data and user interactions.
export default function ExecutiveReportsPage() {
  return (
    <CategoryReportView
      category="EXECUTIVE_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_EXECUTIVE}
      title="Executive Analytics"
      description="Executive macro analytics on workforce headcounts, turnover rates, department distributions, and strategic workforce KPIs."
      breadcrumbs={["Reports", "Executive Analytics"]}
      icon={<TrendingUp className="w-5 h-5 text-blue-500" />}
    />
  );
}

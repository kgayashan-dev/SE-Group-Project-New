"use client";
// Renders the payroll page and coordinates its data-loading and user actions.

import React from "react";
import { Calculator } from "lucide-react";
import { ACCESS_ID } from "@/utils/access";
import { CategoryReportView } from "../components";

// Renders the payroll reports page interface and coordinates its data and user interactions.
export default function PayrollReportsPage() {
  return (
    <CategoryReportView
      category="PAYROLL_REPORTS"
      requiredAccessId={ACCESS_ID.REPORTS_PAYROLL}
      title="Payroll Reports"
      description="Comprehensive finalized payroll ledgers detailing basic salaries, allowances, statutory deductions (EPF/ETF), employer costs, and net pay distributions."
      breadcrumbs={["Reports", "Payroll Reports"]}
      icon={<Calculator className="w-5 h-5 text-blue-500" />}
    />
  );
}

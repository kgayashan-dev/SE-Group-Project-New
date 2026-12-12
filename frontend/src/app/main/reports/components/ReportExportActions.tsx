"use client";
// Provides the reusable report export actions interface used across the frontend.

import React from "react";
import { FileText, FileSpreadsheet, FileCode } from "lucide-react";
import { usePermissions } from "@/Contexts/PermissionContext";
import { ACCESS_ID } from "@/utils/access";
import { OutlineButton } from "@/components/ui/button";
import { ReportDefinition } from "./types";

interface ReportExportActionsProps {
  report: ReportDefinition;
  onExport: (format: "PDF" | "EXCEL" | "CSV") => void;
  exportingFormat: string | null;
  disabled?: boolean;
}

// Renders the report export actions interface and coordinates its data and user interactions.
export default function ReportExportActions({
  report,
  onExport,
  exportingFormat,
  disabled,
}: ReportExportActionsProps) {
  const { hasPermission } = usePermissions();

  const canExportPdf = hasPermission(ACCESS_ID.REPORTS_EXPORT_PDF) && report.supportsPDF;
  const canExportExcel = hasPermission(ACCESS_ID.REPORTS_EXPORT_EXCEL) && report.supportsExcel;
  const canExportCsv = hasPermission(ACCESS_ID.REPORTS_EXPORT_CSV) && report.supportsCSV;

  if (!canExportPdf && !canExportExcel && !canExportCsv) {
    return null;
  }

  return (
    <div className="flex items-center gap-1.5 flex-wrap">
      {/* PDF Export Button */}
      {canExportPdf && (
        <OutlineButton
          size="sm"
          onClick={() => onExport("PDF")}
          disabled={disabled || exportingFormat !== null}
          loading={exportingFormat === "PDF"}
          className="border-rose-200 bg-rose-50/70 text-rose-700 hover:bg-rose-100 hover:text-rose-800"
          title="Export to Adobe PDF (QuestPDF)"
        >
          {exportingFormat !== "PDF" && <FileText />}
          <span>PDF</span>
        </OutlineButton>
      )}

      {/* Excel Export Button */}
      {canExportExcel && (
        <OutlineButton
          size="sm"
          onClick={() => onExport("EXCEL")}
          disabled={disabled || exportingFormat !== null}
          loading={exportingFormat === "EXCEL"}
          className="border-emerald-200 bg-emerald-50/70 text-emerald-700 hover:bg-emerald-100 hover:text-emerald-800"
          title="Export to Microsoft Excel (ClosedXML)"
        >
          {exportingFormat !== "EXCEL" && <FileSpreadsheet />}
          <span>Excel</span>
        </OutlineButton>
      )}

      {/* CSV Export Button */}
      {canExportCsv && (
        <OutlineButton
          size="sm"
          onClick={() => onExport("CSV")}
          disabled={disabled || exportingFormat !== null}
          loading={exportingFormat === "CSV"}
          title="Export to CSV text spreadsheet"
        >
          {exportingFormat !== "CSV" && <FileCode />}
          <span>CSV</span>
        </OutlineButton>
      )}
    </div>
  );
}

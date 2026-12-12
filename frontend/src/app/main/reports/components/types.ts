// Provides the reusable types interface used across the frontend.
// ---------------------------------------------------------------------------
// Enterprise HR Reporting Module — Types and Interfaces
// ---------------------------------------------------------------------------

export interface ReportFilterOption {
  value: string;
  label: string;
}

export interface ReportFilterDefinition {
  filterKey: string;
  label: string;
  dataType: string;
  isRequired: boolean;
  defaultValue?: string | null;
  options?: ReportFilterOption[];
}

export interface ReportDefinition {
  reportID: number;
  reportCode: string;
  reportName: string;
  description: string | null;
  reportCategory: string;
  requiredAccessID: number;
  defaultScope: string;
  allowedScopes: string;
  containsPersonalData: boolean;
  containsSalaryData: boolean;
  containsBankData: boolean;
  containsAuditData: boolean;
  supportsScreen: boolean;
  supportsPDF: boolean;
  supportsExcel: boolean;
  supportsCSV: boolean;
  maximumScreenRows: number;
  maximumExportRows: number;
  sortOrder: number;
  isActive: boolean;
  supportedFilters: ReportFilterDefinition[];
}

export interface ReportColumn {
  key: string;
  header: string;
  dataType: string;
  alignment: string;
  isSensitive: boolean;
}

export interface ReportMetadata {
  reportCode: string;
  reportName: string;
  reportCategory: string;
  generatedAt: string;
  requestedBy: string;
  resolvedScope: string;
  scopeReason: string;
  totalRecords: number;
  appliedFilters: Record<string, string>;
}

export interface ReportResult {
  metadata: ReportMetadata;
  columns: ReportColumn[];
  rows: Record<string, unknown>[];
  summaryTotals: Record<string, number>;
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface ReportExportHistoryItem {
  exportHistoryID: number;
  reportCode: string;
  reportName: string;
  reportCategory: string;
  resolvedScope: string;
  exportFormat: string;
  recordCount: number;
  fileName: string | null;
  requestDate: string;
  exportStatus: string;
  failureReason: string | null;
}

export interface LookupDepartment {
  departmentID: number;
  departmentCode: string;
  departmentName: string;
}

export interface LookupDesignation {
  designationID: number;
  designationCode: string;
  designationName: string;
}

export interface LookupPayrollPeriod {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  payrollYear: number;
  payrollMonth: number;
}

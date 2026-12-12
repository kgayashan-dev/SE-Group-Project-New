// utils/payrollProcessingMappers.ts
// Normalizes PayrollSettings/readiness and PayrollProcessing API responses
// across camelCase POCO responses and PascalCase ExpandoObject responses.

export interface NormalizedReadinessIssue {
  code: string;
  message: string;
  severity: string;
  fieldName?: string | null;
}

export interface NormalizedReadinessInfo {
  isReady: boolean;
  activeCount: number;
  activeSettingCode?: string | null;
  activeSettingName?: string | null;
  effectiveFrom?: string | null;
  effectiveTo?: string | null;
  issues: NormalizedReadinessIssue[];
}

export interface NormalizedPeriodSummary {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  periodStatus: string;
  startDate: string;
  endDate: string;
  totalEligibleCount: number;
  draftCount: number;
  finalizedCount: number;
  pendingCount: number;
  errorCount: number;
  warningCount: number;
  totalBasicSalary: number;
  totalEarnings: number;
  totalAllowances: number;
  totalDeductions: number;
  totalGrossSalary: number;
  totalNetSalary: number;
  totalEmployeeContributions: number;
  totalEmployerContributions: number;
  totalEmployerPayrollCost: number;
  totalEmployeeEpf: number;
  totalEmployerEpf: number;
  totalEmployerEtf: number;
  totalStatutoryRemittance: number;
}

function toSafeNumber(val: unknown, fallback = 0): number {
  if (val === null || val === undefined || val === "") return fallback;
  const n = Number(val);
  return Number.isFinite(n) ? n : fallback;
}

function toSafeBool(val: unknown, fallback = false): boolean {
  if (val === null || val === undefined) return fallback;
  if (typeof val === "boolean") return val;
  if (typeof val === "number") return val !== 0;
  if (typeof val === "string") return val.toLowerCase() === "true" || val === "1";
  return Boolean(val);
}

/**
 * Unwraps `{ success, data }` from `GET /api/PayrollSettings/readiness` and maps
 * `isReady`, `activeSettingsCount`, `errors`, `warnings`, and `issues` safely.
 */
export function normalizeReadinessPayload(rawJson: unknown): NormalizedReadinessInfo | null {
  if (!rawJson || typeof rawJson !== "object") return null;
  const outer = rawJson as Record<string, unknown>;
  const payload =
    outer.data && typeof outer.data === "object"
      ? (outer.data as Record<string, unknown>)
      : outer;

  if (
    payload.isReady === undefined &&
    payload.IsReady === undefined &&
    payload.activeSettingsCount === undefined &&
    payload.ActiveSettingsCount === undefined
  ) {
    return null;
  }

  const rawErrors = Array.isArray(payload.errors)
    ? payload.errors
    : Array.isArray(payload.Errors)
    ? payload.Errors
    : [];
  const rawWarnings = Array.isArray(payload.warnings)
    ? payload.warnings
    : Array.isArray(payload.Warnings)
    ? payload.Warnings
    : [];
  const rawIssues = Array.isArray(payload.issues)
    ? payload.issues
    : Array.isArray(payload.Issues)
    ? payload.Issues
    : [];

  const combinedRaw = [...rawErrors, ...rawWarnings, ...rawIssues];
  const issues: NormalizedReadinessIssue[] = combinedRaw
    .filter((item): item is Record<string, unknown> => Boolean(item && typeof item === "object"))
    .map((item) => ({
      code: String(item.code ?? item.Code ?? "UNKNOWN"),
      message: String(item.message ?? item.Message ?? ""),
      severity: String(item.severity ?? item.Severity ?? "ERROR").toUpperCase(),
      fieldName: (item.fieldName ?? item.FieldName ?? null) as string | null,
    }));

  return {
    isReady: toSafeBool(payload.isReady ?? payload.IsReady, false),
    activeCount: toSafeNumber(
      payload.activeSettingsCount ?? payload.ActiveSettingsCount ?? payload.activeCount,
      0
    ),
    activeSettingCode: (payload.settingCode ?? payload.SettingCode ?? payload.activeSettingCode ?? null) as string | null,
    activeSettingName: (payload.settingName ?? payload.SettingName ?? payload.activeSettingName ?? null) as string | null,
    effectiveFrom: (payload.effectiveFrom ?? payload.EffectiveFrom ?? null) as string | null,
    effectiveTo: (payload.effectiveTo ?? payload.EffectiveTo ?? null) as string | null,
    issues,
  };
}

/**
 * Normalizes `GET /api/PayrollProcessing/GetSummary` (`data` is an ExpandoObject with PascalCase keys).
 * Guarantees numeric fields are never `NaN` or `undefined`.
 */
export function normalizePeriodSummary(raw: unknown): NormalizedPeriodSummary | null {
  if (!raw || typeof raw !== "object") return null;
  const r = raw as Record<string, unknown>;
  return {
    payrollPeriodID: toSafeNumber(r.payrollPeriodID ?? r.PayrollPeriodID),
    periodCode: String(r.periodCode ?? r.PeriodCode ?? ""),
    periodName: String(r.periodName ?? r.PeriodName ?? ""),
    periodStatus: String(r.periodStatus ?? r.PeriodStatus ?? ""),
    startDate: String(r.startDate ?? r.StartDate ?? ""),
    endDate: String(r.endDate ?? r.EndDate ?? ""),
    totalEligibleCount: toSafeNumber(r.totalEligibleCount ?? r.TotalEligibleCount),
    draftCount: toSafeNumber(r.draftCount ?? r.DraftCount),
    finalizedCount: toSafeNumber(r.finalizedCount ?? r.FinalizedCount),
    pendingCount: toSafeNumber(r.pendingCount ?? r.PendingCount),
    errorCount: toSafeNumber(r.errorCount ?? r.ErrorCount),
    warningCount: toSafeNumber(r.warningCount ?? r.WarningCount),
    totalBasicSalary: toSafeNumber(r.totalBasicSalary ?? r.TotalBasicSalary),
    totalEarnings: toSafeNumber(r.totalEarnings ?? r.TotalEarnings),
    totalAllowances: toSafeNumber(r.totalAllowances ?? r.TotalAllowances),
    totalDeductions: toSafeNumber(r.totalDeductions ?? r.TotalDeductions),
    totalGrossSalary: toSafeNumber(r.totalGrossSalary ?? r.TotalGrossSalary),
    totalNetSalary: toSafeNumber(r.totalNetSalary ?? r.TotalNetSalary),
    totalEmployeeContributions: toSafeNumber(r.totalEmployeeContributions ?? r.TotalEmployeeContributions),
    totalEmployerContributions: toSafeNumber(r.totalEmployerContributions ?? r.TotalEmployerContributions),
    totalEmployerPayrollCost: toSafeNumber(r.totalEmployerPayrollCost ?? r.TotalEmployerPayrollCost),
    totalEmployeeEpf: toSafeNumber(r.totalEmployeeEpf ?? r.TotalEmployeeEpf),
    totalEmployerEpf: toSafeNumber(r.totalEmployerEpf ?? r.TotalEmployerEpf),
    totalEmployerEtf: toSafeNumber(r.totalEmployerEtf ?? r.TotalEmployerEtf),
    totalStatutoryRemittance: toSafeNumber(r.totalStatutoryRemittance ?? r.TotalStatutoryRemittance),
  };
}

export function normalizePayrollRecordRow<T extends Record<string, unknown>>(raw: T) {
  const r = raw as Record<string, unknown>;
  return {
    payrollRecordID: toSafeNumber(r.payrollRecordID ?? r.PayrollRecordID),
    payrollPeriodID: toSafeNumber(r.payrollPeriodID ?? r.PayrollPeriodID),
    employeeID: toSafeNumber(r.employeeID ?? r.EmployeeID),
    employeeNumber: String(r.employeeNumber ?? r.EmployeeNumber ?? ""),
    employeeName: String(r.employeeName ?? r.EmployeeName ?? ""),
    departmentID: r.departmentID ?? r.DepartmentID ? toSafeNumber(r.departmentID ?? r.DepartmentID) : undefined,
    departmentName: (r.departmentName ?? r.DepartmentName ?? undefined) as string | undefined,
    designationID: r.designationID ?? r.DesignationID ? toSafeNumber(r.designationID ?? r.DesignationID) : undefined,
    designationName: (r.designationName ?? r.DesignationName ?? undefined) as string | undefined,
    salaryHistoryID: r.salaryHistoryID ?? r.SalaryHistoryID ? toSafeNumber(r.salaryHistoryID ?? r.SalaryHistoryID) : undefined,
    basicSalary: toSafeNumber(r.basicSalary ?? r.BasicSalary),
    scheduledWorkingDays: toSafeNumber(r.scheduledWorkingDays ?? r.ScheduledWorkingDays),
    workedDays: toSafeNumber(r.workedDays ?? r.WorkedDays),
    paidLeaveDays: toSafeNumber(r.paidLeaveDays ?? r.PaidLeaveDays),
    unpaidLeaveDays: toSafeNumber(r.unpaidLeaveDays ?? r.UnpaidLeaveDays),
    overtimeMinutes: toSafeNumber(r.overtimeMinutes ?? r.OvertimeMinutes),
    overtimeAmount: toSafeNumber(r.overtimeAmount ?? r.OvertimeAmount),
    totalEarnings: toSafeNumber(r.totalEarnings ?? r.TotalEarnings),
    allowanceTotal: toSafeNumber(r.allowanceTotal ?? r.AllowanceTotal),
    deductionTotal: toSafeNumber(r.deductionTotal ?? r.DeductionTotal),
    grossSalary: toSafeNumber(r.grossSalary ?? r.GrossSalary),
    netSalary: toSafeNumber(r.netSalary ?? r.NetSalary),
    employerPayrollCost: toSafeNumber(r.employerPayrollCost ?? r.EmployerPayrollCost),
    payrollStatus: String(r.payrollStatus ?? r.PayrollStatus ?? "DRAFT"),
    validationStatus: String(r.validationStatus ?? r.ValidationStatus ?? "VALID"),
    calculationVersion: toSafeNumber(r.calculationVersion ?? r.CalculationVersion, 1),
    processedDate: (r.processedDate ?? r.ProcessedDate ?? undefined) as string | undefined,
    isFinalized: toSafeBool(r.isFinalized ?? r.IsFinalized, false),
    errorCount: toSafeNumber(r.errorCount ?? r.ErrorCount),
    warningCount: toSafeNumber(r.warningCount ?? r.WarningCount),
  };
}

export interface NormalizedPreviewKPIs {
  totalEligibleEmployees: number;
  readyCount: number;
  blockedCount: number;
  totalEstimatedGross: number;
  totalEstimatedDeductions: number;
  totalEstimatedNet: number;
  totalEstimatedEmployerCost: number;
  totalEstimatedOvertimeMinutes: number;
  totalEstimatedOvertimeAmount: number;
  totalEstimatedUnpaidLeaveDeduction: number;
}

export interface NormalizedPreviewEmployeeItem {
  employeeID: number;
  employeeNumber: string;
  fullName: string;
  departmentName?: string | null;
  designationName?: string | null;
  basicSalary: number;
  scheduledWorkingDays: number;
  workedDays: number;
  overtimeMinutes: number;
  estimatedOvertimeAmount: number;
  estimatedGrossSalary: number;
  estimatedDeductions: number;
  estimatedNetSalary: number;
  estimatedEmployerCost: number;
  estimatedUnpaidLeaveDeduction: number;
  readinessStatus: string;
  blockingReason?: string | null;
}

export interface NormalizedPreviewData {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  startDate: string;
  endDate: string;
  kpis: NormalizedPreviewKPIs;
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  employees: NormalizedPreviewEmployeeItem[];
}

/**
 * Validates and normalizes `GET /api/PayrollProcessing/GetPreview` responses.
 * Accepts `kpis`, `kpIs` (default System.Text.Json camelCase for `KPIs`), or `KPIs`.
 * Returns `null` if the payload is missing a valid KPIs object or `employees` array.
 */
export function normalizePreviewPayload(rawJson: unknown): NormalizedPreviewData | null {
  if (!rawJson || typeof rawJson !== "object" || Array.isArray(rawJson)) return null;
  const outer = rawJson as Record<string, unknown>;
  if (outer.success === false) return null;

  const payload =
    outer.data && typeof outer.data === "object" && !Array.isArray(outer.data)
      ? (outer.data as Record<string, unknown>)
      : outer;

  const rawKpis = payload.kpis ?? payload.kpIs ?? payload.KPIs;
  const rawEmployees = payload.employees ?? payload.Employees;

  if (
    !rawKpis ||
    typeof rawKpis !== "object" ||
    Array.isArray(rawKpis) ||
    !Array.isArray(rawEmployees)
  ) {
    return null;
  }

  const k = rawKpis as Record<string, unknown>;
  const kpis: NormalizedPreviewKPIs = {
    totalEligibleEmployees: toSafeNumber(k.totalEligibleEmployees ?? k.TotalEligibleEmployees, 0),
    readyCount: toSafeNumber(k.readyCount ?? k.ReadyCount, 0),
    blockedCount: toSafeNumber(k.blockedCount ?? k.BlockedCount, 0),
    totalEstimatedGross: toSafeNumber(k.totalEstimatedGross ?? k.TotalEstimatedGross, 0),
    totalEstimatedDeductions: toSafeNumber(k.totalEstimatedDeductions ?? k.TotalEstimatedDeductions, 0),
    totalEstimatedNet: toSafeNumber(k.totalEstimatedNet ?? k.TotalEstimatedNet, 0),
    totalEstimatedEmployerCost: toSafeNumber(k.totalEstimatedEmployerCost ?? k.TotalEstimatedEmployerCost, 0),
    totalEstimatedOvertimeMinutes: toSafeNumber(
      k.totalEstimatedOvertimeMinutes ?? k.TotalEstimatedOvertimeMinutes,
      0
    ),
    totalEstimatedOvertimeAmount: toSafeNumber(
      k.totalEstimatedOvertimeAmount ?? k.TotalEstimatedOvertimeAmount,
      0
    ),
    totalEstimatedUnpaidLeaveDeduction: toSafeNumber(
      k.totalEstimatedUnpaidLeaveDeduction ?? k.TotalEstimatedUnpaidLeaveDeduction,
      0
    ),
  };

  const employees: NormalizedPreviewEmployeeItem[] = rawEmployees
    .filter((item): item is Record<string, unknown> => Boolean(item && typeof item === "object" && !Array.isArray(item)))
    .map((emp) => ({
      employeeID: toSafeNumber(emp.employeeID ?? emp.EmployeeID, 0),
      employeeNumber: String(emp.employeeNumber ?? emp.EmployeeNumber ?? ""),
      fullName: String(emp.fullName ?? emp.FullName ?? ""),
      departmentName: (emp.departmentName ?? emp.DepartmentName ?? null) as string | null,
      designationName: (emp.designationName ?? emp.DesignationName ?? null) as string | null,
      basicSalary: toSafeNumber(emp.basicSalary ?? emp.BasicSalary, 0),
      scheduledWorkingDays: toSafeNumber(emp.scheduledWorkingDays ?? emp.ScheduledWorkingDays, 0),
      workedDays: toSafeNumber(emp.workedDays ?? emp.WorkedDays, 0),
      overtimeMinutes: toSafeNumber(emp.overtimeMinutes ?? emp.OvertimeMinutes, 0),
      estimatedOvertimeAmount: toSafeNumber(
        emp.estimatedOvertimeAmount ?? emp.EstimatedOvertimeAmount,
        0
      ),
      estimatedGrossSalary: toSafeNumber(emp.estimatedGrossSalary ?? emp.EstimatedGrossSalary, 0),
      estimatedDeductions: toSafeNumber(emp.estimatedDeductions ?? emp.EstimatedDeductions, 0),
      estimatedNetSalary: toSafeNumber(emp.estimatedNetSalary ?? emp.EstimatedNetSalary, 0),
      estimatedEmployerCost: toSafeNumber(emp.estimatedEmployerCost ?? emp.EstimatedEmployerCost, 0),
      estimatedUnpaidLeaveDeduction: toSafeNumber(
        emp.estimatedUnpaidLeaveDeduction ?? emp.EstimatedUnpaidLeaveDeduction,
        0
      ),
      readinessStatus: String(emp.readinessStatus ?? emp.ReadinessStatus ?? "READY"),
      blockingReason: (emp.blockingReason ?? emp.BlockingReason ?? null) as string | null,
    }));

  const pageSize = Math.max(1, toSafeNumber(payload.pageSize ?? payload.PageSize, 10));
  const pageNumber = Math.max(1, toSafeNumber(payload.pageNumber ?? payload.PageNumber, 1));
  const totalCount = Math.max(0, toSafeNumber(payload.totalCount ?? payload.TotalCount, employees.length));

  return {
    payrollPeriodID: toSafeNumber(payload.payrollPeriodID ?? payload.PayrollPeriodID, 0),
    periodCode: String(payload.periodCode ?? payload.PeriodCode ?? ""),
    periodName: String(payload.periodName ?? payload.PeriodName ?? ""),
    startDate: String(payload.startDate ?? payload.StartDate ?? ""),
    endDate: String(payload.endDate ?? payload.EndDate ?? ""),
    kpis,
    totalCount,
    pageNumber,
    pageSize,
    employees,
  };
}

// ---------------------------------------------------------------------------
// Payroll Record Breakdown (GET /api/PayrollProcessing/GetRecordDetails)
// ---------------------------------------------------------------------------
// The API returns `{ success, data: { header, items, validations } }`. Each row
// is a SQL DataRow converted to an ExpandoObject, so System.Text.Json emits the
// stored-procedure column names unchanged (PascalCase, e.g. `EmployeeNumber`,
// `BasicSalary`) and SQL DECIMAL values as JSON numbers. Both casings are read.
// Required financial / attendance values are never defaulted to zero: when one
// is missing or non-numeric the payload is rejected with the offending fields.

export interface NormalizedRecordDetailsHeader {
  payrollRecordID: number;
  payrollPeriodID: number | null;
  periodCode: string | null;
  periodName: string | null;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  departmentName: string | null;
  designationName: string | null;
  basicSalary: number;
  grossSalary: number;
  netSalary: number;
  employerPayrollCost: number;
  totalEarnings: number | null;
  allowanceTotal: number | null;
  deductionTotal: number | null;
  overtimeAmount: number | null;
  epfQualifyingEarnings: number;
  etfQualifyingEarnings: number;
  employeeEpfRate: number;
  employerEpfRate: number;
  employerEtfRate: number;
  employeeEpfAmount: number;
  employerEpfAmount: number;
  employerEtfAmount: number;
  scheduledWorkingDays: number;
  workedDays: number;
  paidLeaveDays: number | null;
  unpaidLeaveDays: number | null;
  absentDays: number | null;
  overtimeMinutes: number | null;
  calculationVersion: number | null;
  payrollStatus: string | null;
  validationStatus: string | null;
  isFinalized: boolean;
}

export interface NormalizedRecordDetailsItem {
  payrollItemID: number | null;
  componentCode: string | null;
  componentName: string;
  componentType: string;
  calculationType: string | null;
  percentageBase: string | null;
  configuredValue: number | null;
  calculationBaseAmount: number | null;
  calculatedAmount: number;
  calculationOrder: number | null;
}

export interface NormalizedRecordDetailsValidation {
  validationResultID: number | null;
  severity: string;
  validationCode: string;
  message: string;
}

export interface NormalizedRecordDetails {
  header: NormalizedRecordDetailsHeader;
  items: NormalizedRecordDetailsItem[];
  validations: NormalizedRecordDetailsValidation[];
}

export type RecordDetailsParseResult =
  | { ok: true; data: NormalizedRecordDetails }
  | { ok: false; error: string; missingFields: string[] };

/** Reads `camelCase` first, then `PascalCase` (ExpandoObject keys are emitted unchanged). */
function pick(row: Record<string, unknown>, camelKey: string): unknown {
  if (row[camelKey] !== undefined) return row[camelKey];
  const pascal = camelKey.charAt(0).toUpperCase() + camelKey.slice(1);
  return row[pascal];
}

/** Strict numeric parse: returns null for missing, empty, or non-finite values. */
function toNumberOrNull(val: unknown): number | null {
  if (val === null || val === undefined) return null;
  if (typeof val === "string" && val.trim() === "") return null;
  if (typeof val !== "number" && typeof val !== "string") return null;
  const n = Number(val);
  return Number.isFinite(n) ? n : null;
}

function toTextOrNull(val: unknown): string | null {
  if (val === null || val === undefined) return null;
  const s = String(val).trim();
  return s === "" ? null : s;
}

function asRecord(val: unknown): Record<string, unknown> | null {
  return val && typeof val === "object" && !Array.isArray(val) ? (val as Record<string, unknown>) : null;
}

export function normalizeRecordDetailsPayload(rawJson: unknown): RecordDetailsParseResult {
  const envelope = asRecord(rawJson);
  if (!envelope) {
    return { ok: false, error: "The server returned an empty response for this payroll record.", missingFields: [] };
  }
  if (envelope.success === false) {
    const msg = toTextOrNull(envelope.message) ?? "The server could not load this payroll record.";
    return { ok: false, error: msg, missingFields: [] };
  }

  const data = asRecord(envelope.data ?? envelope.Data);
  // Tolerate a header delivered as a single-row array.
  const rawHeader = data ? (pick(data, "header") as unknown) : null;
  const header = asRecord(Array.isArray(rawHeader) ? rawHeader[0] : rawHeader);
  if (!data || !header) {
    return {
      ok: false,
      error: "Payroll record details were not found. The record may have been recalculated or removed.",
      missingFields: ["header"],
    };
  }

  const missing: string[] = [];
  const requiredNumber = (key: string, label: string): number => {
    const n = toNumberOrNull(pick(header, key));
    if (n === null) missing.push(label);
    return n ?? 0;
  };
  const requiredText = (key: string, label: string): string => {
    const s = toTextOrNull(pick(header, key));
    if (s === null) missing.push(label);
    return s ?? "";
  };

  const normalizedHeader: NormalizedRecordDetailsHeader = {
    payrollRecordID: requiredNumber("payrollRecordID", "Payroll record ID"),
    payrollPeriodID: toNumberOrNull(pick(header, "payrollPeriodID")),
    periodCode: toTextOrNull(pick(header, "periodCode")),
    periodName: toTextOrNull(pick(header, "periodName")),
    employeeID: requiredNumber("employeeID", "Employee ID"),
    employeeNumber: requiredText("employeeNumber", "Employee number"),
    employeeName: requiredText("employeeName", "Employee name"),
    departmentName: toTextOrNull(pick(header, "departmentName")),
    designationName: toTextOrNull(pick(header, "designationName")),
    basicSalary: requiredNumber("basicSalary", "Basic salary"),
    grossSalary: requiredNumber("grossSalary", "Gross salary"),
    netSalary: requiredNumber("netSalary", "Net pay"),
    employerPayrollCost: requiredNumber("employerPayrollCost", "Total employer cost"),
    totalEarnings: toNumberOrNull(pick(header, "totalEarnings")),
    allowanceTotal: toNumberOrNull(pick(header, "allowanceTotal")),
    deductionTotal: toNumberOrNull(pick(header, "deductionTotal")),
    overtimeAmount: toNumberOrNull(pick(header, "overtimeAmount")),
    epfQualifyingEarnings: toSafeNumber(pick(header, "epfQualifyingEarnings")),
    etfQualifyingEarnings: toSafeNumber(pick(header, "etfQualifyingEarnings")),
    employeeEpfRate: toSafeNumber(pick(header, "employeeEpfRate")),
    employerEpfRate: toSafeNumber(pick(header, "employerEpfRate")),
    employerEtfRate: toSafeNumber(pick(header, "employerEtfRate")),
    employeeEpfAmount: toSafeNumber(pick(header, "employeeEpfAmount")),
    employerEpfAmount: toSafeNumber(pick(header, "employerEpfAmount")),
    employerEtfAmount: toSafeNumber(pick(header, "employerEtfAmount")),
    scheduledWorkingDays: requiredNumber("scheduledWorkingDays", "Scheduled working days"),
    workedDays: requiredNumber("workedDays", "Worked days"),
    paidLeaveDays: toNumberOrNull(pick(header, "paidLeaveDays")),
    unpaidLeaveDays: toNumberOrNull(pick(header, "unpaidLeaveDays")),
    absentDays: toNumberOrNull(pick(header, "absentDays")),
    overtimeMinutes: toNumberOrNull(pick(header, "overtimeMinutes")),
    calculationVersion: toNumberOrNull(pick(header, "calculationVersion")),
    payrollStatus: toTextOrNull(pick(header, "payrollStatus")),
    validationStatus: toTextOrNull(pick(header, "validationStatus")),
    isFinalized: toSafeBool(pick(header, "isFinalized"), false),
  };

  const rawItems = pick(data, "items");
  const items: NormalizedRecordDetailsItem[] = [];
  if (rawItems !== undefined && rawItems !== null && !Array.isArray(rawItems)) {
    missing.push("Item breakdown");
  } else {
    (Array.isArray(rawItems) ? rawItems : []).forEach((raw, idx) => {
      const it = asRecord(raw);
      if (!it) {
        missing.push(`Item ${idx + 1}`);
        return;
      }
      const name = toTextOrNull(pick(it, "componentName")) ?? toTextOrNull(pick(it, "componentCode"));
      const amount = toNumberOrNull(pick(it, "calculatedAmount"));
      if (amount === null) missing.push(`Calculated amount for ${name ?? `item ${idx + 1}`}`);
      items.push({
        payrollItemID: toNumberOrNull(pick(it, "payrollItemID")),
        componentCode: toTextOrNull(pick(it, "componentCode")),
        componentName: name ?? `Item ${idx + 1}`,
        componentType: toTextOrNull(pick(it, "componentType"))?.toUpperCase() ?? "UNKNOWN",
        calculationType: toTextOrNull(pick(it, "calculationType"))?.toUpperCase() ?? null,
        percentageBase: toTextOrNull(pick(it, "percentageBase")),
        configuredValue: toNumberOrNull(pick(it, "configuredValue")),
        calculationBaseAmount: toNumberOrNull(pick(it, "calculationBaseAmount")),
        calculatedAmount: amount ?? 0,
        calculationOrder: toNumberOrNull(pick(it, "calculationOrder")),
      });
    });
  }

  const rawValidations = pick(data, "validations");
  const validations: NormalizedRecordDetailsValidation[] = (Array.isArray(rawValidations) ? rawValidations : [])
    .map((raw) => asRecord(raw))
    .filter((v): v is Record<string, unknown> => v !== null)
    .map((v) => ({
      validationResultID: toNumberOrNull(pick(v, "validationResultID")),
      severity: toTextOrNull(pick(v, "severity"))?.toUpperCase() ?? "INFO",
      validationCode: toTextOrNull(pick(v, "validationCode")) ?? "",
      message: toTextOrNull(pick(v, "message")) ?? "",
    }));

  if (missing.length > 0) {
    return {
      ok: false,
      error: `Payroll record details are incomplete: missing or invalid ${missing.join(", ")}. Totals are not shown to avoid displaying incorrect amounts.`,
      missingFields: missing,
    };
  }

  return { ok: true, data: { header: normalizedHeader, items, validations } };
}

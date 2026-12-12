import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createRequire } from "node:module";

const frontendDir = path.resolve(import.meta.dirname, "..");
const outDir = fs.mkdtempSync(path.join(os.tmpdir(), "payroll-mappers-"));

try {
  execFileSync(
    "npx",
    [
      "tsc",
      "--module",
      "commonjs",
      "--target",
      "es2020",
      "--esModuleInterop",
      "--skipLibCheck",
      "--outDir",
      outDir,
      "src/utils/payrollProcessingMappers.ts",
    ],
    { cwd: frontendDir, stdio: "pipe" }
  );

  const require = createRequire(import.meta.url);
  const {
    normalizeReadinessPayload,
    normalizePeriodSummary,
    normalizePayrollRecordRow,
    normalizePreviewPayload,
    normalizeRecordDetailsPayload,
  } = require(path.join(outDir, "payrollProcessingMappers.js"));

  // 1. Active ready policy wrapped in { success: true, data: ... }
  const activeReady = normalizeReadinessPayload({
    success: true,
    data: {
      isReady: true,
      activeSettingsCount: 1,
      settingID: 4,
      settingCode: "STD_123",
      settingName: "Corporate Std",
      errors: [],
      warnings: [],
    },
  });
  assert.ok(activeReady);
  assert.equal(activeReady.isReady, true);
  assert.equal(activeReady.activeCount, 1);
  assert.equal(activeReady.activeSettingCode, "STD_123");
  assert.equal(activeReady.activeSettingName, "Corporate Std");
  assert.equal(activeReady.issues.length, 0);

  // 2. Missing policy
  const missingPolicy = normalizeReadinessPayload({
    success: true,
    data: {
      isReady: false,
      activeSettingsCount: 0,
      errors: [{ code: "MISSING_PAYROLL_SETTINGS", message: "No active payroll settings found.", severity: "ERROR" }],
      warnings: [],
    },
  });
  assert.ok(missingPolicy);
  assert.equal(missingPolicy.isReady, false);
  assert.equal(missingPolicy.activeCount, 0);
  assert.equal(missingPolicy.issues.length, 1);
  assert.equal(missingPolicy.issues[0].code, "MISSING_PAYROLL_SETTINGS");
  assert.equal(missingPolicy.issues[0].severity, "ERROR");

  // 3. Incomplete policy (active setting exists but has validation errors & warnings)
  const incompletePolicy = normalizeReadinessPayload({
    success: true,
    data: {
      isReady: false,
      activeSettingsCount: 1,
      settingCode: "STD_123",
      settingName: "Corporate Std",
      errors: [{ code: "INVALID_DAILY_HOURS", message: "Standard daily hours must be positive.", severity: "ERROR" }],
      warnings: [{ code: "MISSING_OT_COMPONENT", message: "Overtime component not mapped.", severity: "WARNING" }],
    },
  });
  assert.ok(incompletePolicy);
  assert.equal(incompletePolicy.isReady, false);
  assert.equal(incompletePolicy.activeCount, 1);
  assert.equal(incompletePolicy.issues.length, 2);
  assert.equal(incompletePolicy.issues[0].severity, "ERROR");
  assert.equal(incompletePolicy.issues[1].severity, "WARNING");

  // 4. API failure / null / empty payload -> returns null (never treated as ready or missing settings)
  for (const bad of [null, undefined, {}]) {
    const res = normalizeReadinessPayload(bad);
    assert.equal(res, null);
  }

  // 5. Period with zero employees (PascalCase ExpandoObject)
  const zeroEmp = normalizePeriodSummary({
    TotalEligibleCount: 0,
    DraftCount: 0,
    FinalizedCount: 0,
    PendingCount: 0,
    ErrorCount: 0,
    WarningCount: 0,
    TotalGrossSalary: 0,
    TotalNetSalary: 0,
  });
  assert.ok(zeroEmp);
  assert.equal(zeroEmp.totalEligibleCount, 0);
  assert.equal(zeroEmp.draftCount + zeroEmp.finalizedCount, 0);
  assert.equal(zeroEmp.totalGrossSalary, 0);
  assert.equal(zeroEmp.totalNetSalary, 0);

  // 6. December 2026 PROCESSING period (PascalCase ExpandoObject)
  const decSummary = normalizePeriodSummary({
    PayrollPeriodID: 12,
    PeriodCode: "PR-2026-12",
    PeriodName: "December 2026 Payroll",
    PeriodStatus: "PROCESSING",
    TotalEligibleCount: 12,
    DraftCount: 8,
    FinalizedCount: 0,
    PendingCount: 4,
    ErrorCount: 2,
    WarningCount: 1,
    TotalGrossSalary: 1250000.5,
    TotalNetSalary: 1120000.25,
  });
  assert.ok(decSummary);
  assert.equal(decSummary.totalEligibleCount, 12);
  assert.equal(decSummary.draftCount, 8);
  assert.equal(decSummary.finalizedCount, 0);
  assert.equal(decSummary.draftCount + decSummary.finalizedCount, 8);
  assert.equal(Number.isNaN(decSummary.draftCount + decSummary.finalizedCount), false);
  assert.equal(decSummary.errorCount, 2);
  assert.equal(decSummary.warningCount, 1);
  assert.equal(decSummary.totalGrossSalary, 1250000.5);
  assert.equal(decSummary.totalNetSalary, 1120000.25);

  // 7. GetResults PascalCase ExpandoObject row
  const row = normalizePayrollRecordRow({
    PayrollRecordID: 101,
    EmployeeID: 7,
    EmployeeNumber: "EMP007",
    EmployeeName: "Kamal Perera",
    DepartmentName: "Engineering",
    DesignationName: "Software Engineer",
    PayrollStatus: "DRAFT",
    ValidationStatus: "WARNING",
    BasicSalary: 100000,
    GrossSalary: 115000,
    DeductionTotal: 10000,
    NetSalary: 105000,
    ErrorCount: 0,
    WarningCount: 1,
    WorkedDays: 22,
    UnpaidLeaveDays: 0,
    OvertimeMinutes: 330,
    IsFinalized: false,
  });
  assert.equal(row.payrollRecordID, 101);
  assert.equal(row.employeeNumber, "EMP007");
  assert.equal(row.employeeName, "Kamal Perera");
  assert.equal(row.payrollStatus, "DRAFT");
  assert.equal(row.validationStatus, "WARNING");
  assert.equal(row.netSalary, 105000);
  assert.equal(row.overtimeMinutes, 330);

  // 8. Valid preview with `kpis` (and legacy `kpIs` from default System.Text.Json)
  for (const kpiKey of ["kpis", "kpIs"]) {
    const validPreview = normalizePreviewPayload({
      success: true,
      data: {
        payrollPeriodID: 12,
        periodCode: "PR-2026-12",
        periodName: "December 2026 Payroll",
        startDate: "2026-12-01",
        endDate: "2026-12-31",
        [kpiKey]: {
          totalEligibleEmployees: 5,
          readyCount: 3,
          blockedCount: 2,
          totalEstimatedGross: 500000,
          totalEstimatedDeductions: 10000,
          totalEstimatedNet: 490000,
          totalEstimatedEmployerCost: 560000,
          totalEstimatedOvertimeAmount: 15000,
        },
        totalCount: 5,
        pageNumber: 1,
        pageSize: 10,
        employees: [
          {
            employeeID: 1,
            employeeNumber: "EMP001",
            fullName: "Nimal Silva",
            departmentName: "Engineering",
            basicSalary: 150000,
            estimatedOvertimeAmount: 5000,
            estimatedNetSalary: 150000,
            readinessStatus: "READY",
            blockingReason: null,
          },
          {
            employeeID: 2,
            employeeNumber: "EMP002",
            fullName: "Kasun Fernando",
            departmentName: "Finance",
            basicSalary: 120000,
            estimatedOvertimeAmount: 0,
            estimatedNetSalary: 120000,
            readinessStatus: "BLOCKED_MISSING_ATTENDANCE",
            blockingReason: "Unapproved attendance records exist for this period.",
          },
        ],
      },
    });
    assert.ok(validPreview, `Expected validPreview for key ${kpiKey}`);
    assert.equal(validPreview.kpis.totalEligibleEmployees, 5);
    assert.equal(validPreview.kpis.readyCount, 3);
    assert.equal(validPreview.kpis.blockedCount, 2);
    assert.equal(validPreview.employees.length, 2);
    assert.equal(validPreview.employees[1].readinessStatus, "BLOCKED_MISSING_ATTENDANCE");
    assert.ok(validPreview.employees[1].blockingReason);
  }

  // 9. Zero ready employees (all blocked) -> valid preview, readyCount === 0
  const zeroReadyPreview = normalizePreviewPayload({
    success: true,
    data: {
      payrollPeriodID: 12,
      kpis: { totalEligibleEmployees: 2, readyCount: 0, blockedCount: 2 },
      employees: [
        { employeeID: 2, employeeNumber: "EMP002", fullName: "Blocked User", readinessStatus: "BLOCKED_NO_SALARY", blockingReason: "No active salary." },
      ],
    },
  });
  assert.ok(zeroReadyPreview);
  assert.equal(zeroReadyPreview.kpis.readyCount, 0);
  assert.equal(zeroReadyPreview.kpis.blockedCount, 2);
  assert.equal(Number.isNaN(zeroReadyPreview.kpis.totalEstimatedNet), false);

  // 10. Missing `kpis`, missing `employees`, or API failure -> returns null (never crashes)
  assert.equal(normalizePreviewPayload({ success: true, data: { employees: [] } }), null);
  assert.equal(normalizePreviewPayload({ success: true, data: { kpis: { readyCount: 1 } } }), null);
  assert.equal(normalizePreviewPayload({ success: true, data: { kpis: { readyCount: 1 }, employees: null } }), null);
  assert.equal(normalizePreviewPayload({ success: false, message: "Server error" }), null);
  assert.equal(normalizePreviewPayload(null), null);
  assert.equal(normalizePreviewPayload(undefined), null);

  // 11. Payroll Record Breakdown: real GetRecordDetails shape for record 30872.
  //     Columns/values copied from `EXEC dbo.GetPayrollRecordDetails @PayrollRecordID = 30872`.
  //     DataRow -> ExpandoObject keys are emitted unchanged (PascalCase); DECIMAL -> JSON number.
  const record30872 = {
    success: true,
    message: "Payroll record details retrieved successfully.",
    data: {
      header: {
        PayrollRecordID: 30872, PayrollPeriodID: 4302, PeriodCode: "PR-2026-12", PeriodName: "December 2026 Payroll",
        PayrollYear: 2026, PayrollMonth: 12, StartDate: "2026-12-01T00:00:00", EndDate: "2026-12-31T00:00:00",
        EmployeeID: 1, EmployeeNumber: "EMP00002", EmployeeName: "N. Perera",
        DepartmentID: 1, DepartmentName: "InformationTechnology", DesignationID: 1, DesignationName: "IT admin",
        SalaryHistoryID: 30930, BasicSalary: 100000.0, ScheduledWorkingDays: 23.0, WorkedDays: 9.0,
        PaidLeaveDays: 0.0, UnpaidLeaveDays: 0.0, AbsentDays: 0.0, OvertimeMinutes: 0, OvertimeAmount: 0.0,
        TotalEarnings: 10000.0, AllowanceTotal: 10000.0, DeductionTotal: 0.0,
        EmployeeContributionTotal: 0.0, EmployerContributionTotal: 0.0, GrossSalary: 110000.0,
        TaxableEarnings: 100000.0, PensionableEarnings: 100000.0, NetSalary: 110000.0, EmployerPayrollCost: 110000.0,
        PayrollStatus: "DRAFT", ValidationStatus: "VALID", CalculationVersion: 2,
        ProcessedDate: "2026-12-09T16:51:47.083", ProcessedBy: "N. Perera",
        IsFinalized: false, FinalizedDate: null, FinalizedBy: null,
        CreatedDate: "2026-12-09T15:58:56.76", CreatedBy: "N. Perera",
      },
      items: [
        {
          PayrollItemID: 31881, PayrollRecordID: 30872, SalaryComponentID: 4316, ComponentCode: "TRANSPORT",
          ComponentName: "Allowance", ComponentType: "EARNING", CalculationType: "FIXED", PercentageBase: "NONE",
          ConfiguredValue: 10000.0, CalculationBaseAmount: 10000.0, CalculatedAmount: 10000.0, CalculationOrder: 1,
          Taxable: false, Pensionable: false, GrossAffecting: true, NetAffecting: true, EmployerContribution: false, Remarks: null,
        },
      ],
      validations: [],
    },
  };
  const details = normalizeRecordDetailsPayload(record30872);
  assert.equal(details.ok, true, details.ok ? "" : details.error);
  const h = details.data.header;
  // Must match the main Calculate Payroll table row for record 30872.
  const tableRow = normalizePayrollRecordRow(record30872.data.header);
  assert.equal(h.payrollRecordID, 30872);
  assert.equal(h.employeeNumber, "EMP00002");
  assert.equal(h.employeeName, "N. Perera");
  assert.equal(h.employeeID, 1);
  assert.equal(h.basicSalary, 100000);
  assert.equal(h.grossSalary, 110000);
  assert.equal(h.netSalary, 110000);
  assert.equal(h.employerPayrollCost, 110000);
  assert.equal(h.scheduledWorkingDays, 23);
  assert.equal(h.workedDays, 9);
  assert.equal(h.paidLeaveDays, 0);
  assert.equal(h.unpaidLeaveDays, 0);
  assert.equal(h.overtimeMinutes, 0);
  assert.equal(h.calculationVersion, 2);
  assert.equal(h.isFinalized, false);
  for (const key of ["basicSalary", "grossSalary", "netSalary", "employerPayrollCost", "scheduledWorkingDays", "workedDays", "employeeNumber", "employeeName"]) {
    assert.equal(h[key], tableRow[key], `modal ${key} must match table row`);
  }
  assert.equal(details.data.items.length, 1);
  const item = details.data.items[0];
  assert.equal(item.componentName, "Allowance");
  assert.equal(item.componentCode, "TRANSPORT");
  assert.equal(item.componentType, "EARNING");
  assert.equal(item.calculationType, "FIXED");
  assert.equal(item.calculationBaseAmount, 10000);
  assert.equal(item.calculatedAmount, 10000);
  assert.equal(details.data.validations.length, 0);
  // Every value the modal renders is a real number/string — never NaN or undefined.
  for (const [k, v] of Object.entries(h)) {
    assert.notEqual(v, undefined, `header.${k} is undefined`);
    if (typeof v === "number") assert.equal(Number.isNaN(v), false, `header.${k} is NaN`);
  }

  // 12. camelCase payload (if JSON naming policy changes) maps identically.
  const camel = normalizeRecordDetailsPayload({
    success: true,
    data: {
      header: { payrollRecordID: 30872, employeeID: 1, employeeNumber: "EMP00002", employeeName: "N. Perera",
        basicSalary: "100000.00", grossSalary: "110000.00", netSalary: "110000.00", employerPayrollCost: "110000.00",
        scheduledWorkingDays: "23.00", workedDays: "9.00" },
      items: [{ componentName: "Allowance", componentType: "EARNING", calculatedAmount: "10000.00" }],
      validations: [],
    },
  });
  assert.equal(camel.ok, true);
  assert.equal(camel.data.header.grossSalary, 110000);
  // Optional attendance fields absent -> null (rendered as "—"), not undefined/NaN/0.
  assert.equal(camel.data.header.paidLeaveDays, null);
  assert.equal(camel.data.header.overtimeMinutes, null);
  assert.equal(camel.data.header.calculationVersion, null);
  assert.equal(camel.data.items[0].calculationBaseAmount, null);

  // 13. Missing required financial data is rejected, never silently shown as LKR 0.00.
  const noGross = structuredClone(record30872);
  delete noGross.data.header.GrossSalary;
  noGross.data.header.NetSalary = null;
  const noGrossResult = normalizeRecordDetailsPayload(noGross);
  assert.equal(noGrossResult.ok, false);
  assert.ok(noGrossResult.missingFields.includes("Gross salary"));
  assert.ok(noGrossResult.missingFields.includes("Net pay"));

  const badItem = structuredClone(record30872);
  badItem.data.items[0].CalculatedAmount = "abc";
  const badItemResult = normalizeRecordDetailsPayload(badItem);
  assert.equal(badItemResult.ok, false);
  assert.ok(badItemResult.missingFields.some((f) => f.includes("Allowance")));

  // 14. Missing header, API failure, and null payloads return errors instead of crashing.
  assert.equal(normalizeRecordDetailsPayload({ success: true, data: { header: null, items: [], validations: [] } }).ok, false);
  const failed = normalizeRecordDetailsPayload({ success: false, message: "Payroll record not found." });
  assert.equal(failed.ok, false);
  assert.equal(failed.error, "Payroll record not found.");
  assert.equal(normalizeRecordDetailsPayload(null).ok, false);
  assert.equal(normalizeRecordDetailsPayload(undefined).ok, false);

  console.log("ALL PAYROLL PROCESS MAPPER TESTS PASSED (14/14 scenarios)");
} finally {
  fs.rmSync(outDir, { recursive: true, force: true });
}

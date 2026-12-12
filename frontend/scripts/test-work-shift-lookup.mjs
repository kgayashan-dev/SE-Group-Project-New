import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createRequire } from "node:module";

const frontendDir = path.resolve(import.meta.dirname, "..");
const outDir = fs.mkdtempSync(path.join(os.tmpdir(), "workshift-lookup-"));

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
      "src/utils/workShiftLookup.ts",
    ],
    { cwd: frontendDir, stdio: "pipe" }
  );

  const require = createRequire(import.meta.url);
  const {
    classifyShiftLookupResponse,
    formatWorkShiftSelectOption,
    checkAssignmentAgainstPayrollPeriod,
  } = require(path.join(outDir, "workShiftLookup.js"));

  // 1. Active shift + 2. Inactive shift filtered out
  const readyRes = classifyShiftLookupResponse(200, true, {
    success: true,
    data: [
      {
        shiftID: 310,
        shiftCode: "STD_1",
        shiftName: "Standard Day Shift",
        startTimeFormatted: "08:30",
        endTimeFormatted: "17:00",
        isOvernightShift: false,
        workingDaysSummary: "Mon, Tue, Wed, Thu, Fri",
        breakDurationMinutes: 60,
        isActive: true,
      },
      {
        shiftID: 999,
        shiftCode: "OLD_1",
        shiftName: "Retired Shift",
        startTimeFormatted: "09:00",
        endTimeFormatted: "18:00",
        isOvernightShift: false,
        workingDaysSummary: "Mon, Tue",
        isActive: false,
      },
    ],
  });
  assert.equal(readyRes.status, "ready");
  assert.equal(readyRes.shifts.length, 1);
  assert.equal(readyRes.shifts[0].shiftID, 310);

  const opt = formatWorkShiftSelectOption(readyRes.shifts[0]);
  assert.equal(opt.value, "310");
  assert.equal(opt.label, "STD_1 - Standard Day Shift");
  assert.equal(opt.description, "08:30 - 17:00 · Mon, Tue, Wed, Thu, Fri");

  // 3. No active shifts exist
  const emptyRes = classifyShiftLookupResponse(200, true, { success: true, data: [] });
  assert.equal(emptyRes.status, "empty");
  assert.equal(emptyRes.shifts.length, 0);

  // Also when only inactive shifts were returned -> empty
  const onlyInactiveRes = classifyShiftLookupResponse(200, true, {
    success: true,
    data: [{ shiftID: 999, shiftCode: "OLD", shiftName: "Old", isActive: false }],
  });
  assert.equal(onlyInactiveRes.status, "empty");

  // 4. Failed lookup (HTTP 500 or malformed JSON)
  const err500 = classifyShiftLookupResponse(500, false, { message: "Database error" });
  assert.equal(err500.status, "error");
  assert.equal(err500.errorMessage, "Database error");

  const malformed = classifyShiftLookupResponse(200, true, { success: false, message: "Broken" });
  assert.equal(malformed.status, "error");

  // 5. Access denied (HTTP 403)
  const forbidden = classifyShiftLookupResponse(403, false, {
    message: "Access denied. Insufficient permissions for Work Shift lookup.",
  });
  assert.equal(forbidden.status, "forbidden");
  assert.match(forbidden.errorMessage, /Access denied/);

  // 6. Payroll period coverage check (2026-12-09 vs December 2026 2026-12-01..2026-12-31)
  const decPeriod = {
    payrollPeriodID: 12,
    periodCode: "PR-2026-12",
    periodName: "December 2026 Payroll",
    startDate: "2026-12-01",
    endDate: "2026-12-31",
    status: "PROCESSING",
  };
  const midMonth = checkAssignmentAgainstPayrollPeriod("2026-12-09", "", true, decPeriod);
  assert.ok(midMonth);
  assert.equal(midMonth.severity, "warning");
  assert.equal(midMonth.uncoveredBeforeStartDays, true);
  assert.equal(midMonth.suggestedStartDate, "2026-12-01");
  assert.match(midMonth.message, /2026-12-09/);

  const fullPeriod = checkAssignmentAgainstPayrollPeriod("2026-12-01", "", true, decPeriod);
  assert.ok(fullPeriod);
  assert.equal(fullPeriod.severity, "info");
  assert.equal(fullPeriod.coversFullPeriod, true);

  console.log("ALL WORK SHIFT LOOKUP & PERIOD COVERAGE TESTS PASSED (6/6 scenarios)");
} finally {
  fs.rmSync(outDir, { recursive: true, force: true });
}

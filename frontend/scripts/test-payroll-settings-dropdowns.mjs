import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";

const frontendDir = path.resolve(import.meta.dirname, "..");
const settingsPagePath = path.join(frontendDir, "src/app/main/payroll/settings/page.tsx");
const standardSelectPath = path.join(frontendDir, "src/components/select/StandardSelect.tsx");
const searchableSelectPath = path.join(frontendDir, "src/components/select/SearchableSelect.tsx");
const labelsPath = path.join(frontendDir, "src/utils/payrollLabels.ts");

const settingsSrc = fs.readFileSync(settingsPagePath, "utf8");
const standardSelectSrc = fs.readFileSync(standardSelectPath, "utf8");
const searchableSelectSrc = fs.readFileSync(searchableSelectPath, "utf8");
const labelsSrc = fs.readFileSync(labelsPath, "utf8");

// 1. Select components must gate the clear (×) button behind `clearable`
assert.match(
  standardSelectSrc,
  /\{clearable\s*&&\s*currentValue\s*&&\s*!disabled\s*&&\s*!loading\s*&&\s*\(/,
  "StandardSelect must only render clear button when clearable is true"
);
assert.match(
  searchableSelectSrc,
  /\{!loading\s*&&\s*clearable\s*&&\s*selectedOption\s*&&\s*!disabled\s*&&\s*\(/,
  "SearchableSelect must only render clear button when clearable is true"
);

// 2. Every required / non-nullable dropdown in Payroll Settings must pass clearable={false}
const requiredDropdownChecks = [
  { name: "Missing Attendance Policy", anchor: "MISSING_ATTENDANCE_POLICY_OPTIONS" },
  { name: "Unpaid Leave Calculation Policy", anchor: "UNPAID_LEAVE_POLICY_OPTIONS" },
  { name: "Unpaid Leave Salary Component", anchor: "options={unpaidLeaveComponentOptions}" },
  { name: "Overtime Calculation Policy", anchor: "OVERTIME_POLICY_OPTIONS" },
  { name: "Overtime Salary Component", anchor: "options={overtimeComponentOptions}" },
  { name: "Overtime Rounding Method", anchor: "OVERTIME_ROUNDING_OPTIONS" },
  { name: "Currency Rounding Method", anchor: "CURRENCY_ROUNDING_OPTIONS" },
];

for (const check of requiredDropdownChecks) {
  const idx = settingsSrc.lastIndexOf(check.anchor);
  assert.ok(idx !== -1, `Could not find dropdown for ${check.name} (${check.anchor})`);
  const block = settingsSrc.slice(Math.max(0, idx - 500), idx + 450);
  assert.ok(
    block.includes("clearable={false}"),
    `${check.name} dropdown must set clearable={false} so users cannot clear a required value`
  );
}

// 3. Selected value preservation in Edit/View state & no stale "manager-approved overtime" wording
assert.ok(
  settingsSrc.includes("missingAttendancePolicy: item.missingAttendancePolicy"),
  "Editing an existing configuration must preserve missingAttendancePolicy"
);
assert.ok(
  settingsSrc.includes("Require Finalized Attendance for Overtime"),
  "Overtime checkbox must be labeled 'Require Finalized Attendance for Overtime'"
);
assert.ok(
  !settingsSrc.includes("manager-approved overtime"),
  "Settings page must not claim separate manager-approved overtime exists"
);
assert.ok(
  labelsSrc.includes('case "UNAPPROVED_OVERTIME":') && labelsSrc.includes('case "BLOCKED_UNAPPROVED_OVERTIME":'),
  "payrollLabels.ts must provide finalized-attendance guidance for UNAPPROVED_OVERTIME and BLOCKED_UNAPPROVED_OVERTIME"
);

// 4. Redesigned configuration table checks: ArrowRight icon, readable policy labels, horizontal scroll min-width, focus-visible rings
assert.ok(
  !settingsSrc.includes("→"),
  "Effective Period column must use ArrowRight icon instead of raw '→' text"
);
assert.ok(
  settingsSrc.includes("getOvertimePolicyLabel(item.overtimeCalculationPolicy)") &&
    settingsSrc.includes("getUnpaidLeavePolicyLabel(item.unpaidLeaveCalculationPolicy)") &&
    settingsSrc.includes("getMissingAttendancePolicyLabel(item.missingAttendancePolicy)"),
  "Configuration table must render readable policy labels"
);
assert.ok(
  settingsSrc.includes('className="min-w-[960px]"') &&
    settingsSrc.includes("focus-visible:ring-2"),
  "Configuration table must support horizontal scroll on narrow screens and keyboard focus-visible rings on actions"
);

console.log("ALL PAYROLL SETTINGS REQUIRED DROPDOWN, OVERTIME LABEL & TABLE TESTS PASSED (5/5 checks)");

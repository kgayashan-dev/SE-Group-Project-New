import assert from "node:assert/strict";

/**
 * Unit Test Suite for Unified Enterprise Number Formatting Utilities
 *
 * Verifies formatting compliance across:
 * - Whole-number counts without decimal places (e.g., 22 employees, 5 records, 22 scheduled days).
 * - Meaningful fractions for leave days, worked days, and hours (0.5 day, 1 day, 2 days, 2.5 days, 7.5 hrs)
 *   without forcing a trailing .0 on whole values.
 * - Days with unit: singular "day" for 1 or 0.5; "days" for other quantities (2, 2.5, 3, 24.5).
 * - Hours with unit: singular "hr" for 1 or 0.5; "hrs" for other quantities (7.5, 8, 160).
 * - Monetary amounts with two decimal places and correct currency label (e.g. LKR 1,000.25, LKR 0.00).
 * - Percentages and multipliers formatted according to actual precision without unnecessary trailing zeros.
 * - Representative values: 0, 5, 5.5, 1000, 1000.25, and leave values: 1, 0.5, 2.5, 24.5.
 * - Immutability of calculation values (only presentation strings change).
 */

// Implementation matching frontend/src/utils/formatters.ts
function formatCount(value) {
  if (value === null || value === undefined || value === "") return "0";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "0";
  return new Intl.NumberFormat("en-US", {
    maximumFractionDigits: 0,
  }).format(Math.round(num));
}

function formatQuantity(value, maxDecimals = 2) {
  if (value === null || value === undefined || value === "") return "0";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "0";
  return new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: maxDecimals,
  }).format(num);
}

function formatDays(value, unit = "none") {
  const qty = formatQuantity(value, 2);
  if (!unit || unit === "none") return qty;
  const num = typeof value === "number" ? value : Number(value);
  if (unit === "short") return `${qty} d`;
  return `${qty} ${num === 1 || num === 0.5 ? "day" : "days"}`;
}

function formatHours(value, unit = "none") {
  const qty = formatQuantity(value, 2);
  if (!unit || unit === "none") return qty;
  const num = typeof value === "number" ? value : Number(value);
  if (unit === "short") return `${qty}h`;
  return `${qty} ${num === 1 || num === 0.5 ? "hr" : "hrs"}`;
}

function formatMinutes(value, unit = "none") {
  const cnt = formatCount(value);
  if (!unit || unit === "none") return cnt;
  return `${cnt} mins`;
}

function formatCurrency(value, currency = "LKR", options) {
  if (value === null || value === undefined || value === "") {
    return options?.showSymbol === false ? "0.00" : `${currency} 0.00`;
  }

  let num;
  let detectedCurrency = currency;

  if (typeof value === "number") {
    num = value;
  } else {
    const str = String(value).trim();
    if (!str) return options?.showSymbol === false ? "0.00" : `${currency} 0.00`;

    const prefixMatch = str.match(/^((?:[A-Za-z$€£¥.]+\s*)+)(-?[\d,]+(?:\.\d+)?)$/);
    if (prefixMatch) {
      const candidateCode = prefixMatch[1].trim().split(/\s+/)[0];
      if (candidateCode && /^[A-Za-z]{3}$/i.test(candidateCode)) {
        detectedCurrency = candidateCode.toUpperCase();
      }
      num = Number(prefixMatch[2].replace(/,/g, ""));
    } else {
      const cleaned = str.replace(/^[A-Za-z$€£¥.\s]+/, "").replace(/,/g, "");
      num = Number(cleaned);
    }
  }

  if (isNaN(num)) {
    return options?.showSymbol === false ? "0.00" : `${currency} 0.00`;
  }

  const formatted = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(num);

  const finalCurrency = currency || detectedCurrency || "LKR";
  return options?.showSymbol === false ? formatted : `${finalCurrency} ${formatted}`;
}

function formatPercentage(value, maxDecimals = 4) {
  if (value === null || value === undefined || value === "") return "0%";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "0%";
  const formatted = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: maxDecimals,
  }).format(num);
  return `${formatted}%`;
}

function formatMultiplier(value, maxDecimals = 2) {
  if (value === null || value === undefined || value === "") return "1x";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "1x";
  const formatted = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: maxDecimals,
  }).format(num);
  return `${formatted}x`;
}

console.log("Starting Enterprise Number Formatting Unit Tests...\n");

// 1. Representative Values Verification: 0, 5, 5.5, 1000, 1000.25
console.log("Test 1: Representative values across standard formats");

// Value 0
assert.equal(formatCount(0), "0");
assert.equal(formatQuantity(0), "0");
assert.equal(formatDays(0), "0");
assert.equal(formatDays(0, "short"), "0 d");
assert.equal(formatDays(0, "long"), "0 days");
assert.equal(formatHours(0, "short"), "0h");
assert.equal(formatHours(0, "long"), "0 hrs");
assert.equal(formatCurrency(0), "LKR 0.00");
assert.equal(formatPercentage(0), "0%");
assert.equal(formatMultiplier(0), "0x");

// Value 5
assert.equal(formatCount(5), "5");
assert.equal(formatQuantity(5), "5");
assert.equal(formatDays(5), "5");
assert.equal(formatDays(5, "short"), "5 d");
assert.equal(formatDays(5, "long"), "5 days");
assert.equal(formatHours(5, "short"), "5h");
assert.equal(formatHours(5, "long"), "5 hrs");
assert.equal(formatCurrency(5), "LKR 5.00");
assert.equal(formatPercentage(5), "5%");
assert.equal(formatMultiplier(5), "5x");

// Value 5.5 (meaningful fraction: must NOT force trailing .00 or .0)
assert.equal(formatCount(5.5), "6"); // Counts are rounded whole numbers
assert.equal(formatQuantity(5.5), "5.5"); // Quantities preserve fraction
assert.equal(formatDays(5.5), "5.5");
assert.equal(formatDays(5.5, "short"), "5.5 d");
assert.equal(formatDays(5.5, "long"), "5.5 days");
assert.equal(formatHours(5.5, "short"), "5.5h");
assert.equal(formatHours(5.5, "long"), "5.5 hrs");
assert.equal(formatCurrency(5.5), "LKR 5.50"); // Currencies enforce 2 decimals
assert.equal(formatPercentage(5.5), "5.5%"); // Percentages preserve actual fraction
assert.equal(formatMultiplier(5.5), "5.5x");

// Value 1000
assert.equal(formatCount(1000), "1,000");
assert.equal(formatQuantity(1000), "1,000");
assert.equal(formatDays(1000), "1,000");
assert.equal(formatCurrency(1000), "LKR 1,000.00");
assert.equal(formatPercentage(1000), "1,000%");

// Value 1000.25
assert.equal(formatCount(1000.25), "1,000");
assert.equal(formatQuantity(1000.25), "1,000.25");
assert.equal(formatCurrency(1000.25), "LKR 1,000.25");
assert.equal(formatPercentage(1000.25), "1,000.25%");

console.log("✓ Representative values verified successfully.");

// 2. Singular vs Plural Units for Days and Hours
console.log("\nTest 2: Singular vs Plural Units for Days and Hours");
assert.equal(formatDays(1, "long"), "1 day");
assert.equal(formatDays(0.5, "long"), "0.5 day"); // Half day uses singular "0.5 day"
assert.equal(formatDays(2, "long"), "2 days");
assert.equal(formatDays(2.5, "long"), "2.5 days");
assert.equal(formatDays(3, "long"), "3 days");
assert.equal(formatDays(24.5, "long"), "24.5 days");

assert.equal(formatHours(1, "long"), "1 hr");
assert.equal(formatHours(0.5, "long"), "0.5 hr");
assert.equal(formatHours(1.5, "long"), "1.5 hrs");
assert.equal(formatHours(7.5, "long"), "7.5 hrs");
assert.equal(formatHours(8, "long"), "8 hrs");
assert.equal(formatHours(160, "long"), "160 hrs");

assert.equal(formatMinutes(480, "long"), "480 mins");
console.log("✓ Singular and plural unit formatting verified.");

// 3. Employee Leave History Specific Verification (Requested Days: 1, 0.5, 2.5, total: 4 and 24.5)
console.log("\nTest 3: Employee Leave History Specific Verification");
const leaveRequests = [
  { requestNumber: "LR-001", requestedDays: 1.0 },
  { requestNumber: "LR-002", requestedDays: 0.5 },
  { requestNumber: "LR-003", requestedDays: 2.5 },
];

const formattedRowDays = leaveRequests.map((r) => formatDays(r.requestedDays, "long"));
assert.equal(formattedRowDays[0], "1 day");
assert.equal(formattedRowDays[1], "0.5 day");
assert.equal(formattedRowDays[2], "2.5 days");

const calculatedTotal = leaveRequests.reduce((sum, r) => sum + r.requestedDays, 0);
assert.equal(calculatedTotal, 4.0);
const formattedTotal = formatDays(calculatedTotal, "long");
assert.equal(formattedTotal, "4 days");

// Also verify 24.5 days total as reported in user screenshot
const screenshotTotal = 24.5;
const formattedScreenshotTotal = formatDays(screenshotTotal, "long");
assert.equal(formattedScreenshotTotal, "24.5 days", "Total must be '24.5 days', NEVER 'LKR 24.50'");
assert.notEqual(formattedScreenshotTotal, "LKR 24.50");
assert.notEqual(formattedScreenshotTotal, "24.50");

console.log("✓ Employee Leave History requested days and totals verified.");

// 4. Trailing Zero Elimination for Quantities & Multipliers
console.log("\nTest 4: Trailing Zero Elimination for Quantities & Multipliers");
assert.equal(formatQuantity(22.0), "22", "Must NOT format 22 as 22.0");
assert.equal(formatQuantity(7.0), "7", "Must NOT format 7 as 7.0");
assert.equal(formatQuantity(0.5), "0.5");
assert.equal(formatQuantity(7.75), "7.75");
assert.equal(formatMultiplier(1.5), "1.5x");
assert.equal(formatMultiplier(2.0), "2x", "Must NOT format 2.0x as 2.00x");
assert.equal(formatPercentage(12.5), "12.5%");
assert.equal(formatPercentage(8.0), "8%", "Must NOT format 8.0% as 8.00%");
console.log("✓ Trailing zero suppression verified.");

// 5. Currency Precision and Symbol Rules
console.log("\nTest 5: Currency Precision and Symbol Rules");
assert.equal(formatCurrency(150000), "LKR 150,000.00");
assert.equal(formatCurrency(150000.5), "LKR 150,000.50");
assert.equal(formatCurrency(150000.75, "USD"), "USD 150,000.75");
assert.equal(formatCurrency(150000.75, "LKR", { showSymbol: false }), "150,000.75");

// LKR LKR duplicate prevention & string resilience:
assert.equal(formatCurrency("LKR 150,000.00"), "LKR 150,000.00", "Must NOT duplicate to 'LKR LKR 150,000.00'");
assert.equal(formatCurrency("LKR LKR 150,000.00"), "LKR 150,000.00", "Must strip accidental multiple 'LKR LKR ' prefixes");
assert.equal(formatCurrency("150,000.00"), "LKR 150,000.00", "Must handle strings with commas");
assert.equal(formatCurrency(formatCurrency(150000)), "LKR 150,000.00", "Must be idempotent across nested formatCurrency calls");
assert.equal(formatCurrency("LKR 150,000.00", "LKR", { showSymbol: false }), "150,000.00");
console.log("✓ Currency precision, symbol options, and LKR LKR duplicate prevention verified.");

// 6. Value Immutability Test (Calculation vs Presentation)
console.log("\nTest 6: Calculation Values Remain Unchanged");
const rawCalculations = {
  scheduledWorkingDays: 22,
  workedDays: 21.5,
  paidLeaveDays: 0.5,
  basicSalary: 75000.0,
  overtimeHours: 7.5,
  overtimeMultiplier: 1.5,
};

// Calculations retain float/number integrity
const totalDays = rawCalculations.workedDays + rawCalculations.paidLeaveDays;
assert.equal(totalDays, 22);
assert.equal(typeof totalDays, "number");

// Presentation outputs
const displaySummary = {
  scheduled: formatDays(rawCalculations.scheduledWorkingDays, "long"),
  worked: formatDays(rawCalculations.workedDays, "long"),
  paidLeave: formatDays(rawCalculations.paidLeaveDays, "long"),
  basicSalary: formatCurrency(rawCalculations.basicSalary),
  overtime: formatHours(rawCalculations.overtimeHours, "short"),
  multiplier: formatMultiplier(rawCalculations.overtimeMultiplier),
};

assert.equal(displaySummary.scheduled, "22 days");
assert.equal(displaySummary.worked, "21.5 days");
assert.equal(displaySummary.paidLeave, "0.5 day");
assert.equal(displaySummary.basicSalary, "LKR 75,000.00");
assert.equal(displaySummary.overtime, "7.5h");
assert.equal(displaySummary.multiplier, "1.5x");

// Verify raw calculations are unchanged
assert.equal(rawCalculations.scheduledWorkingDays, 22);
assert.equal(rawCalculations.workedDays, 21.5);
assert.equal(rawCalculations.paidLeaveDays, 0.5);

console.log("✓ Calculation values immutable; presentation formatted accurately.");

// 7. Null, Undefined, and Empty Safety
console.log("\nTest 7: Null and Undefined Robustness");
assert.equal(formatCount(null), "0");
assert.equal(formatCount(undefined), "0");
assert.equal(formatQuantity(null), "0");
assert.equal(formatQuantity(undefined), "0");
assert.equal(formatCurrency(null), "LKR 0.00");
assert.equal(formatCurrency(undefined), "LKR 0.00");
assert.equal(formatPercentage(null), "0%");
assert.equal(formatPercentage(undefined), "0%");
assert.equal(formatMultiplier(null), "1x");
assert.equal(formatMultiplier(undefined), "1x");
console.log("✓ Null/undefined safety verified.");

console.log("\nAll Enterprise Number Formatting tests passed successfully!");

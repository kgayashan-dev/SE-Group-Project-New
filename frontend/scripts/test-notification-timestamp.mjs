/**
 * Automated Verification Suite for Notification Timestamp, Timezone, and Relative-Time Calculation
 *
 * Verifies the Canonical Date-Time Policy:
 * - UTC storage and parsing
 * - Asia/Colombo (UTC+05:30) timezone conversion
 * - Relative time formatting (Just now, 5m ago, 2h ago, Yesterday, Xd ago)
 * - Safe handling of legacy dates, null, invalid, and future timestamps
 */

/**
 * Automated Verification Suite for Notification Timestamp, Timezone, and Relative-Time Calculation
 *
 * Verifies the Canonical Date-Time Policy:
 * - UTC storage and parsing
 * - Asia/Colombo (UTC+05:30) timezone conversion
 * - Relative time formatting (Just now, 5m ago, 2h ago, Yesterday, Xd ago)
 * - Safe handling of legacy dates, null, invalid, and future timestamps
 */

import assert from "assert";
import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";
import Module from "module";

// Set process timezone to Sri Lanka (Asia/Colombo / UTC+05:30) for deterministic local-time testing
process.env.TZ = "Asia/Colombo";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const projectRoot = path.resolve(__dirname, "..");

// Configure Babel compilation for TypeScript in Node (using Next.js's built-in babel)
const babel = await import("next/dist/compiled/babel/core.js").then((m) => m.default || m);

const origResolve = Module._resolveFilename;
Module._resolveFilename = function (request, parent, isMain, options) {
  if (request.startsWith("@/")) {
    const candidate = path.resolve(projectRoot, "src", request.substring(2));
    const extensions = ["", ".ts", ".tsx", ".js", ".jsx", "/index.ts", "/index.tsx", "/index.js"];
    for (const ext of extensions) {
      if (fs.existsSync(candidate + ext) && !fs.statSync(candidate + ext).isDirectory()) {
        return origResolve.call(this, candidate + ext, parent, isMain, options);
      }
    }
    return origResolve.call(this, candidate, parent, isMain, options);
  }
  return origResolve.call(this, request, parent, isMain, options);
};

Module._extensions[".ts"] = function (module, filename) {
  const content = fs.readFileSync(filename, "utf8");
  const transformed = babel.transformSync(content, {
    presets: [
      [path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-env"), { targets: { node: "current" }, modules: "commonjs" }],
      path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-typescript"),
      [path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-react"), { runtime: "classic" }]
    ],
    filename
  });
  return module._compile(transformed.code, filename);
};
Module._extensions[".tsx"] = Module._extensions[".ts"];

const req = Module.createRequire(import.meta.url);

const {
  parseUtcTimestamp,
  formatRelativeTime,
  formatExactLocalDateTime,
} = req(path.resolve(projectRoot, "src/utils/datetime.ts"));

const {
  normalizeNotificationItem,
  deduplicateNotifications,
} = req(path.resolve(projectRoot, "src/utils/notifications.ts"));

console.log("========================================================");
console.log("  Running Notification Timestamp & Timezone Test Suite");
console.log("========================================================");

let passed = 0;
let failed = 0;

function runTest(name, fn) {
  try {
    fn();
    console.log(`  ✓ ${name}`);
    passed++;
  } catch (err) {
    console.error(`  ✗ ${name}`);
    console.error(`    ${err.message}`);
    failed++;
  }
}

// Fixed controlled "now" timestamp: 2026-11-18T11:30:00.000+05:30 (06:00:00.000Z UTC)
const controlledNow = new Date("2026-11-18T06:00:00.000Z");

// ----------------------------------------------------------------------
// Scenario 1: A notification created now displays 'Just now'
// ----------------------------------------------------------------------
runTest("Scenario 1: Notification created now displays 'Just now'", () => {
  const createdNow = "2026-11-18T06:00:00.000Z";
  const result = formatRelativeTime(createdNow, { now: controlledNow });
  assert.strictEqual(result, "Just now", `Expected 'Just now', got '${result}'`);
});

// ----------------------------------------------------------------------
// Scenario 2: A notification created five minutes ago displays approximately 5m ago
// ----------------------------------------------------------------------
runTest("Scenario 2: Notification created 5 minutes ago displays '5m ago' and verbose '5 minutes ago'", () => {
  const fiveMinAgo = "2026-11-18T05:55:00.000Z"; // 5 min before controlledNow
  const shortResult = formatRelativeTime(fiveMinAgo, { now: controlledNow });
  const verboseResult = formatRelativeTime(fiveMinAgo, { now: controlledNow, verbose: true });
  assert.strictEqual(shortResult, "5m ago", `Expected '5m ago', got '${shortResult}'`);
  assert.strictEqual(verboseResult, "5 minutes ago", `Expected '5 minutes ago', got '${verboseResult}'`);
});

// ----------------------------------------------------------------------
// Scenario 3: UTC timestamp conversion to Asia/Colombo produces correct local date and time
// ----------------------------------------------------------------------
runTest("Scenario 3: UTC timestamp conversion to Asia/Colombo produces exact local date and time", () => {
  // 05:52:47 UTC + 05:30 = 11:22:47 local Colombo time
  const utcStr = "2026-11-18T05:52:47.380Z";
  const exact = formatExactLocalDateTime(utcStr);
  assert.ok(exact.includes("11:22"), `Expected local time 11:22, got '${exact}'`);
  assert.ok(exact.includes("Nov 18, 2026") || exact.includes("18 Nov 2026"), `Expected date Nov 18, 2026, got '${exact}'`);
});

// ----------------------------------------------------------------------
// Scenario 4: A timestamp crossing midnight converts correctly
// ----------------------------------------------------------------------
runTest("Scenario 4: Timestamp crossing midnight converts correctly to next calendar day in Colombo", () => {
  // 2026-11-17T20:30:00Z UTC + 05:30 = 2026-11-18 02:00:00 AM Colombo time
  const utcMidnightCross = "2026-11-17T20:30:00.000Z";
  const parsed = parseUtcTimestamp(utcMidnightCross);
  assert.ok(parsed !== null, "Parsed Date must not be null");
  const exact = formatExactLocalDateTime(utcMidnightCross);
  assert.ok(exact.includes("Nov 18, 2026") || exact.includes("18 Nov 2026"), `Expected calendar date Nov 18, got '${exact}'`);
  assert.ok(exact.includes("02:00") || exact.includes("2:00"), `Expected time 02:00 AM, got '${exact}'`);
});

// ----------------------------------------------------------------------
// Scenario 5: An approval today does not display 5h ago due to timezone misinterpretation
// ----------------------------------------------------------------------
runTest("Scenario 5: Approval created 1 minute ago does NOT display '5h ago'", () => {
  // Notification created 1 minute before now (05:59:00Z)
  const oneMinAgoUtc = "2026-11-18T05:59:00.000Z";
  const result = formatRelativeTime(oneMinAgoUtc, { now: controlledNow });
  assert.strictEqual(result, "1m ago", `Expected '1m ago', got '${result}'`);
  assert.notStrictEqual(result, "5h ago", "Must not display 5h ago!");
});

// ----------------------------------------------------------------------
// Scenario 6: A timestamp with 'Z' suffix is parsed correctly
// ----------------------------------------------------------------------
runTest("Scenario 6: Timestamp with 'Z' suffix is parsed as UTC", () => {
  const withZ = "2026-11-18T06:00:00Z";
  const parsed = parseUtcTimestamp(withZ);
  assert.ok(parsed !== null);
  assert.strictEqual(parsed.getTime(), controlledNow.getTime());
});

// ----------------------------------------------------------------------
// Scenario 7: A timestamp with explicit +05:30 offset is parsed correctly
// ----------------------------------------------------------------------
runTest("Scenario 7: Timestamp with explicit +05:30 offset parses to exact matching UTC instant", () => {
  const withOffset = "2026-11-18T11:30:00.000+05:30";
  const parsed = parseUtcTimestamp(withOffset);
  assert.ok(parsed !== null);
  assert.strictEqual(parsed.getTime(), controlledNow.getTime(), "Explicit offset instant must equal controlledNow");
});

// ----------------------------------------------------------------------
// Scenario 8: Legacy timestamp without offset follows documented compatibility rule
// ----------------------------------------------------------------------
runTest("Scenario 8: Legacy timestamp without offset is safely interpreted as UTC", () => {
  const legacyBare = "2026-11-18T06:00:00.000";
  const parsed = parseUtcTimestamp(legacyBare);
  assert.ok(parsed !== null);
  assert.strictEqual(parsed.getTime(), controlledNow.getTime(), "Legacy bare timestamp must be interpreted as UTC");
  const rel = formatRelativeTime(legacyBare, { now: controlledNow });
  assert.strictEqual(rel, "Just now");
});

// ----------------------------------------------------------------------
// Scenario 9: Invalid and null timestamps do not crash the UI
// ----------------------------------------------------------------------
runTest("Scenario 9: Invalid, null, and non-date inputs safely return fallback and do not throw", () => {
  assert.strictEqual(parseUtcTimestamp(null), null);
  assert.strictEqual(parseUtcTimestamp(undefined), null);
  assert.strictEqual(parseUtcTimestamp(""), null);
  assert.strictEqual(parseUtcTimestamp("not-a-date"), null);
  assert.strictEqual(formatRelativeTime(null), "—");
  assert.strictEqual(formatRelativeTime("invalid"), "—");
  assert.strictEqual(formatExactLocalDateTime(null), "—");
  assert.strictEqual(formatExactLocalDateTime("junk-date"), "—");
});

// ----------------------------------------------------------------------
// Scenario 10: Future timestamps are handled safely
// ----------------------------------------------------------------------
runTest("Scenario 10: Future timestamps (clock skew) safely return 'Just now' instead of negative values", () => {
  // Timestamp 2 minutes in the future
  const futureUtc = "2026-11-18T06:02:00.000Z";
  const rel = formatRelativeTime(futureUtc, { now: controlledNow });
  assert.strictEqual(rel, "Just now", `Expected 'Just now' for future timestamp, got '${rel}'`);
  assert.ok(!rel.includes("-"), "Must never produce negative times");
});

// ----------------------------------------------------------------------
// Scenario 11: normalizeNotificationItem ensures canonical ISO UTC date string
// ----------------------------------------------------------------------
runTest("Scenario 11: normalizeNotificationItem normalizes dates to canonical ISO 8601 UTC with Z", () => {
  const raw = {
    notificationId: 101,
    title: "Test Leave Approved",
    message: "Your leave was approved",
    createdDate: "2026-11-18T05:55:00", // Bare legacy string
  };
  const normalized = normalizeNotificationItem(raw);
  assert.ok(normalized !== null);
  assert.ok(normalized.createdDate.endsWith("Z"), "Normalized createdDate must end with 'Z'");
  assert.strictEqual(normalized.createdDate, "2026-11-18T05:55:00.000Z");
});

// ----------------------------------------------------------------------
// Scenario 12: deduplicateNotifications removes duplicate IDs and sorts descending by time
// ----------------------------------------------------------------------
runTest("Scenario 12: deduplicateNotifications removes duplicates and sorts descending", () => {
  const items = [
    { notificationId: 1, title: "Older", message: "m1", module: "Leave", priority: "NORMAL", isRead: false, readDate: null, isDismissed: false, dismissedDate: null, actionUrl: null, isMandatory: false, createdDate: "2026-11-18T05:00:00.000Z" },
    { notificationId: 2, title: "Newer", message: "m2", module: "Leave", priority: "NORMAL", isRead: false, readDate: null, isDismissed: false, dismissedDate: null, actionUrl: null, isMandatory: false, createdDate: "2026-11-18T05:50:00.000Z" },
    { notificationId: 1, title: "Duplicate Older", message: "m1", module: "Leave", priority: "NORMAL", isRead: false, readDate: null, isDismissed: false, dismissedDate: null, actionUrl: null, isMandatory: false, createdDate: "2026-11-18T05:00:00.000Z" },
  ];
  const deduped = deduplicateNotifications(items);
  assert.strictEqual(deduped.length, 2, "Must deduplicate items with identical notificationId");
  assert.strictEqual(deduped[0].notificationId, 2, "Newer item must be first");
  assert.strictEqual(deduped[1].notificationId, 1, "Older item must be second");
});

// ----------------------------------------------------------------------
// Scenario 13: Yesterday and day-range formatting
// ----------------------------------------------------------------------
runTest("Scenario 13: Yesterday (24h-48h) and multiple days formatting", () => {
  const yesterday = "2026-11-17T05:00:00.000Z";
  assert.strictEqual(formatRelativeTime(yesterday, { now: controlledNow }), "Yesterday");

  const threeDaysAgo = "2026-11-15T05:00:00.000Z";
  assert.strictEqual(formatRelativeTime(threeDaysAgo, { now: controlledNow }), "3d ago");
  assert.strictEqual(formatRelativeTime(threeDaysAgo, { now: controlledNow, verbose: true }), "3 days ago");
});

// ----------------------------------------------------------------------
// Scenario 14: Missing or invalid createdDate does not invent current time
// ----------------------------------------------------------------------
runTest("Scenario 14: Missing or invalid createdDate does not invent current time and produces '—'", () => {
  const malformed = {
    notificationId: 999,
    title: "Corrupt Item",
    message: "No valid date",
    createdDate: "invalid-string",
  };
  const normalized = normalizeNotificationItem(malformed);
  assert.ok(normalized !== null);
  assert.strictEqual(normalized.createdDate, "", "Malformed date must result in empty string, not current time");
  const rel = formatRelativeTime(normalized.createdDate, { now: controlledNow });
  assert.strictEqual(rel, "—", "Malformed date must render '—' and not hide data corruption");
});

console.log("========================================================");
console.log(`  Summary: ${passed} Passed, ${failed} Failed`);
console.log("========================================================");

if (failed > 0) {
  process.exit(1);
}

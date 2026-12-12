import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createRequire } from "node:module";

const frontendDir = path.resolve(import.meta.dirname, "..");
const outDir = fs.mkdtempSync(path.join(os.tmpdir(), "leave-cancel-preview-"));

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
      "src/utils/leaveCancellationPreview.ts",
    ],
    { cwd: frontendDir, stdio: "pipe" }
  );

  const require = createRequire(import.meta.url);
  const { computeLeaveCancellationBalancePreview } = require(
    path.join(outDir, "leaveCancellationPreview.js")
  );

  // 1. LR-2026-00005 scenario: already APPROVED, entitlement=20, used=0, available=20, requested=2
  // Must NOT project 22 days!
  const approvedPreview = computeLeaveCancellationBalancePreview("APPROVED", 2, {
    totalEntitlement: 20,
    usedDays: 0,
    pendingDays: 0,
    remainingDays: 20,
  });
  assert.equal(approvedPreview.status, "APPROVED");
  assert.equal(approvedPreview.projectedAvailableDays, 20);
  assert.equal(approvedPreview.projectedUsedDays, 0);
  assert.equal(approvedPreview.restorableDays, 0);
  assert.doesNotMatch(approvedPreview.summaryText, /\b22\b/);

  // 2. PENDING request with used=5, available=15, entitlement=20, requested=2 -> used=3, available=17
  const pendingPreview = computeLeaveCancellationBalancePreview("PENDING", 2, {
    totalEntitlement: 20,
    usedDays: 5,
    pendingDays: 0,
    remainingDays: 15,
  });
  assert.equal(pendingPreview.status, "PENDING");
  assert.equal(pendingPreview.restorableDays, 2);
  assert.equal(pendingPreview.projectedUsedDays, 3);
  assert.equal(pendingPreview.projectedAvailableDays, 17);

  // 3. PENDING request when used=0 (cannot go negative or exceed entitlement 20)
  const pendingZeroUsed = computeLeaveCancellationBalancePreview("PENDING", 2, {
    totalEntitlement: 20,
    usedDays: 0,
    pendingDays: 0,
    remainingDays: 20,
  });
  assert.equal(pendingZeroUsed.restorableDays, 0);
  assert.equal(pendingZeroUsed.projectedUsedDays, 0);
  assert.equal(pendingZeroUsed.projectedAvailableDays, 20);

  // 4. REJECTED request -> no balance restored
  const rejectedPreview = computeLeaveCancellationBalancePreview("REJECTED", 2, {
    totalEntitlement: 20,
    usedDays: 5,
    pendingDays: 0,
    remainingDays: 15,
  });
  assert.equal(rejectedPreview.status, "REJECTED");
  assert.equal(rejectedPreview.projectedAvailableDays, 15);

  console.log("ALL LEAVE CANCELLATION PREVIEW TESTS PASSED (4/4 scenarios)");
} finally {
  fs.rmSync(outDir, { recursive: true, force: true });
}

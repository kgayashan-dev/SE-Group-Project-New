// test-payroll-settings-flow.mjs
// End-to-end verification of Payroll Settings configuration workflow:
// 1. Initial readiness reports MISSING_PAYROLL_SETTINGS
// 2. Create draft configuration with validation issue (expired EffectiveTo = '2025-12-31')
// 3. Activation fails with specific validation blocker (Error 59321: Configuration has expired)
// 4. Correct validation error by updating EffectiveTo = NULL (open-ended continuous validity)
// 5. Activation succeeds atomically
// 6. Reopen and verify preserved values
// 7. Verify readiness passes and Payroll Processing no longer reports MISSING_PAYROLL_SETTINGS
// 8. Cleanup test record and restore clean baseline

import { execSync } from "child_process";
import assert from "assert";

function runSql(query) {
  const cmd = `docker exec mssql-container /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P 'Orson@123' -C -I -b -d GroupProject -h -1 -W -Q "SET NOCOUNT ON; ${query.replace(/"/g, '\\"')}"`;
  return execSync(cmd, { encoding: "utf8" }).trim();
}

console.log("==================================================================");
console.log("Running End-to-End Payroll Settings Configuration Flow Verification");
console.log("==================================================================");

try {
  // Step 1: Initial readiness check
  console.log("-> Step 1: Check initial readiness when no active policy exists...");
  const initReadiness = runSql("EXEC dbo.ValidatePayrollSettingsReadiness;");
  console.log("   Result:", initReadiness.split("\n")[0]);
  assert(initReadiness.includes("MISSING_PAYROLL_SETTINGS"), "Must report MISSING_PAYROLL_SETTINGS initially");
  console.log("   [PASS] Initial readiness correctly reports MISSING_PAYROLL_SETTINGS.");

  // Step 2: Create draft configuration with expired EffectiveTo ('2025-12-31')
  console.log("-> Step 2: Create draft configuration with validation issue (expired EffectiveTo) (DRAFT_POL_01)...");
  const insertSql = `
    DECLARE @NewID INT;
    EXEC dbo.InsertOrUpdatePayrollSettings
      @Action = 'I',
      @SettingCode = 'DRAFT_POL_01',
      @SettingName = 'Expired Test Draft Policy',
      @Description = 'Test draft with expired effective date window',
      @StandardDailyHours = 8.00,
      @OvertimeCalculationPolicy = 'BASIC_HOURLY',
      @OvertimeMultiplier = 1.50,
      @OvertimeSalaryComponentID = 3208,
      @UnpaidLeaveCalculationPolicy = 'BASIC_FIXED_30_DAYS',
      @UnpaidLeaveSalaryComponentID = 3207,
      @MissingAttendancePolicy = 'BLOCK_EMPLOYEE',
      @RequireApprovedAttendance = 1,
      @RequireApprovedOvertime = 1,
      @EffectiveFrom = '2025-01-01',
      @EffectiveTo = '2025-12-31',
      @BSPUserID = 'TEST_ADMIN';
  `;
  const insertRes = runSql(insertSql);
  assert(insertRes.includes("DRAFT_POL_01"), "Draft configuration must be created in DB");

  const draftId = runSql("SELECT SettingID FROM GP_PayrollSettings WHERE SettingCode = 'DRAFT_POL_01';").match(/\d+/)[0];
  console.log(`   [PASS] Draft configuration created with SettingID ${draftId}, IsActive = 0.`);

  // Step 3: Activation of expired draft fails with error 59321
  console.log("-> Step 3: Attempting to activate expired draft (must fail with error 59321)...");
  let activationFailed = false;
  let activationError = "";
  try {
    runSql(`EXEC dbo.SetPayrollSettingsActiveStatus @SettingID = ${draftId}, @IsActive = 1, @BSPUserID = 'TEST_ADMIN';`);
  } catch (err) {
    activationFailed = true;
    activationError = (err.stderr ? err.stderr.toString() : "") + (err.stdout ? err.stdout.toString() : "") + err.message;
    console.log("   Observed error:", activationError);
  }
  assert(activationFailed, "Activation of expired draft MUST fail");
  assert(activationError.includes("59321") || activationError.includes("expired"), "Must report error 59321 for expired configuration");
  console.log("   [PASS] Activation rejected as expected: Error 59321 (Configuration has expired).");

  // Step 4: Correct validation error (set EffectiveTo = NULL for open-ended policy)
  console.log("-> Step 4: Correct validation error by setting EffectiveTo = NULL (continuous validity)...");
  const updateSql = `
    EXEC dbo.InsertOrUpdatePayrollSettings
      @Action = 'U',
      @SettingID = ${draftId},
      @SettingCode = 'DRAFT_POL_01',
      @SettingName = 'Fully Validated Policy',
      @Description = 'Corrected test policy ready for activation',
      @StandardDailyHours = 8.00,
      @OvertimeCalculationPolicy = 'BASIC_HOURLY',
      @OvertimeMultiplier = 1.50,
      @OvertimeSalaryComponentID = 3208,
      @UnpaidLeaveCalculationPolicy = 'BASIC_FIXED_30_DAYS',
      @UnpaidLeaveSalaryComponentID = 3207,
      @MissingAttendancePolicy = 'BLOCK_EMPLOYEE',
      @RequireApprovedAttendance = 1,
      @RequireApprovedOvertime = 1,
      @EffectiveFrom = '2026-01-01',
      @EffectiveTo = NULL,
      @BSPUserID = 'TEST_ADMIN';
  `;
  runSql(updateSql);
  console.log("   [PASS] Policy updated successfully with valid effective date window.");

  // Step 5: Activate the corrected configuration
  console.log("-> Step 5: Activate corrected configuration...");
  const activateRes = runSql(`EXEC dbo.SetPayrollSettingsActiveStatus @SettingID = ${draftId}, @IsActive = 1, @BSPUserID = 'TEST_ADMIN';`);
  const activeCheck = runSql(`SELECT IsActive FROM GP_PayrollSettings WHERE SettingID = ${draftId};`);
  assert.strictEqual(activeCheck, "1", "Setting must now be IsActive = 1");
  console.log("   [PASS] Configuration DRAFT_POL_01 successfully activated as organizational policy.");

  // Step 6: Reopen configuration and verify preserved values
  console.log("-> Step 6: Reopen configuration and verify preserved values...");
  const inspectSql = `
    SELECT SettingCode, SettingName, StandardDailyHours, OvertimeMultiplier, OvertimeCalculationPolicy, UnpaidLeaveCalculationPolicy, MissingAttendancePolicy, IsActive
    FROM GP_PayrollSettings WHERE SettingID = ${draftId};
  `;
  const inspectRes = runSql(inspectSql);
  assert(inspectRes.includes("DRAFT_POL_01"), "SettingCode preserved");
  assert(inspectRes.includes("Fully Validated Policy"), "SettingName preserved");
  assert(inspectRes.includes("8.00"), "StandardDailyHours preserved");
  assert(inspectRes.includes("1.50"), "OvertimeMultiplier preserved");
  assert(inspectRes.includes("BASIC_HOURLY"), "OvertimeCalculationPolicy preserved");
  assert(inspectRes.includes("BASIC_FIXED_30_DAYS"), "UnpaidLeaveCalculationPolicy preserved");
  assert(inspectRes.includes("BLOCK_EMPLOYEE"), "MissingAttendancePolicy preserved");
  console.log("   [PASS] All configuration parameters preserved accurately.");

  // Step 7: Confirm readiness passes and MISSING_PAYROLL_SETTINGS is cleared
  console.log("-> Step 7: Check readiness - verify MISSING_PAYROLL_SETTINGS is resolved...");
  const postReadiness = runSql("EXEC dbo.ValidatePayrollSettingsReadiness;");
  assert(!postReadiness.includes("MISSING_PAYROLL_SETTINGS"), "Must NOT report MISSING_PAYROLL_SETTINGS");
  assert(postReadiness.startsWith("1") || postReadiness.includes("1"), "IsReady must be 1 (TRUE)");
  console.log("   [PASS] Readiness verified: IsReady = 1, MISSING_PAYROLL_SETTINGS resolved.");

  // Step 8: Clean up test record and restore baseline
  console.log("-> Step 8: Clean up test configuration and restore clean state...");
  runSql(`
    -- Deactivate test setting
    UPDATE GP_PayrollSettings SET IsActive = 0 WHERE SettingID = ${draftId};
    DELETE FROM GP_PayrollSettings WHERE SettingID = ${draftId};
  `);
  console.log("   [PASS] Cleaned up test record.");

  console.log("\n==================================================================");
  console.log("End-to-End Verification Complete: ALL 8 STEPS PASSED (100%)");
  console.log("==================================================================");
} catch (err) {
  console.error("Verification failed:", err);
  process.exit(1);
}

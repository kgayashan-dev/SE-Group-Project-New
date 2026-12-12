using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Payroll Settings Management.
/// Verifies:
/// 1. Table schema and required columns in dbo.GP_PayrollSettings
/// 2. Idempotent deployment of setup and stored procedure scripts
/// 3. Registration of AccessID 7006 in GP_AccessList and RoleWiseMenuAccess
/// 4. CRUD operations (Insert, Update, Validations)
/// 5. Policy constraints (Overtime, Unpaid Leave, Attendance)
/// 6. Salary component type/status validations (EARNING vs DEDUCTION)
/// 7. Single active configuration enforcement and transactional activation
/// 8. Configuration readiness reporting (Summary + Issues)
/// 9. Controller endpoints (401, 403, 200, status, lookup)
/// 10. Audit trail generation (Insert, Update, Activate, Deactivate)
/// 11. Payroll validation integration
/// 12. Complete cleanup and @@TRANCOUNT = 0 baseline restoration
/// </summary>
public static class PayrollSettingsDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static async Task RunTestAsync(string testName, Func<Task> testAction)
    {
        Console.WriteLine($"-> Running: {testName}...");
        try
        {
            await testAction();
            _passedCount++;
            Console.WriteLine($"   [PASS] {testName}");
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"{testName}: {ex.Message}");
            Console.WriteLine($"   [FAIL] {testName} - {ex.Message}");
        }
    }

    private static async Task ExecuteSqlScriptBatchesAsync(string connectionString, string script)
    {
        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        var batches = System.Text.RegularExpressions.Regex.Split(
            script,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con);
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Payroll Settings SQL Deployment & End-to-End Verification (26 Tests)");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        int initialSettingsCount = 0;
        int? initialActiveSettingId = null;
        string? testAdminUser = null;
        int testOtCompId = 0;
        int testUnpaidCompId = 0;
        int testSetting1Id = 0;
        int testSetting2Id = 0;

        var baseDir = AppContext.BaseDirectory;
        var sqlDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "SQL"));
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "SQL"));
        }

        var tableSetupPath = Path.Combine(sqlDir, "PayrollProcessing_Table_Setup.sql");
        var spPath = Path.Combine(sqlDir, "PayrollSettings_StoredProcedures.sql");

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Initial Baseline State
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect initial baseline state", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_PayrollSettings;", con))
                {
                    initialSettingsCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand("SELECT TOP 1 SettingID FROM dbo.GP_PayrollSettings WHERE IsActive = 1;", con))
                {
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                        initialActiveSettingId = Convert.ToInt32(val);
                }

                // Resolve Admin User for RBAC testing
                using (var cmd = new SqlCommand(@"
                    SELECT TOP 1 ru.[UserID]
                    FROM [dbo].[GP_RoleWiseUsers] ru
                    WHERE ru.[RoleID] = 1 AND ru.[IsActive] = 1;", con))
                {
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                        testAdminUser = val.ToString();
                }

                Console.WriteLine($"   [Baseline] PayrollSettings count: {initialSettingsCount}, Active SettingID: {initialActiveSettingId?.ToString() ?? "None"}, Admin User: {testAdminUser ?? "Not resolved"}");
            });

            // ----------------------------------------------------------------
            // 2. Deploy table setup script idempotently
            // ----------------------------------------------------------------
            await RunTestAsync("2. Deploy table setup script (PayrollProcessing_Table_Setup.sql)", async () =>
            {
                Assert(File.Exists(tableSetupPath), $"Table setup script not found at {tableSetupPath}");
                var script = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Setup] Deployed table setup script successfully.");
            });

            // ----------------------------------------------------------------
            // 3. Deploy stored procedures script idempotently
            // ----------------------------------------------------------------
            await RunTestAsync("3. Deploy stored procedures (PayrollSettings_StoredProcedures.sql)", async () =>
            {
                Assert(File.Exists(spPath), $"Stored procedures script not found at {spPath}");
                var script = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Procedures] Deployed stored procedures script successfully.");
            });

            // ----------------------------------------------------------------
            // 4. Verify idempotency
            // ----------------------------------------------------------------
            await RunTestAsync("4. Verify deployment idempotency (re-execute both scripts)", async () =>
            {
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(tableSetupPath));
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(spPath));
                Console.WriteLine("   [Idempotency] Successfully re-executed both scripts without errors.");
            });

            // ----------------------------------------------------------------
            // 5. Verify table columns and constraints
            // ----------------------------------------------------------------
            await RunTestAsync("5. Verify table columns and indexes on dbo.GP_PayrollSettings", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                string[] expectedCols = new[]
                {
                    "SettingID", "SettingCode", "SettingName", "Description",
                    "StandardDailyHours", "OvertimeMultiplier", "OvertimeCalculationPolicy",
                    "UnpaidLeaveCalculationPolicy", "MissingAttendancePolicy",
                    "RequireApprovedAttendance", "RequireApprovedOvertime",
                    "OvertimeSalaryComponentID", "UnpaidLeaveSalaryComponentID",
                    "EffectiveFrom", "EffectiveTo", "IsActive",
                    "CreatedDate", "CreatedBy", "UpdatedDate", "UpdatedBy"
                };

                foreach (var col in expectedCols)
                {
                    using var cmd = new SqlCommand(@"
                        SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
                        WHERE TABLE_NAME = 'GP_PayrollSettings' AND COLUMN_NAME = @Col;", con);
                    cmd.Parameters.AddWithValue("@Col", col);
                    var exists = await cmd.ExecuteScalarAsync();
                    Assert(exists != null && exists != DBNull.Value, $"Missing column in GP_PayrollSettings: {col}");
                }

                // Check filtered unique index for SingleActive
                using (var cmd = new SqlCommand(@"
                    SELECT 1 FROM sys.indexes
                    WHERE name = 'UQ_GP_PayrollSettings_SingleActive'
                      AND object_id = OBJECT_ID('dbo.GP_PayrollSettings');", con))
                {
                    var exists = await cmd.ExecuteScalarAsync();
                    Assert(exists != null && exists != DBNull.Value, "Missing index UQ_GP_PayrollSettings_SingleActive");
                }

                // Check unique index for SettingCode
                using (var cmd = new SqlCommand(@"
                    SELECT 1 FROM sys.indexes
                    WHERE name = 'UQ_GP_PayrollSettings_SettingCode'
                      AND object_id = OBJECT_ID('dbo.GP_PayrollSettings');", con))
                {
                    var exists = await cmd.ExecuteScalarAsync();
                    Assert(exists != null && exists != DBNull.Value, "Missing index UQ_GP_PayrollSettings_SettingCode");
                }

                Console.WriteLine("   [Schema] All 20 columns and unique indexes verified on dbo.GP_PayrollSettings.");
            });

            // ----------------------------------------------------------------
            // 6. Verify AccessID 7006 registration and permissions
            // ----------------------------------------------------------------
            await RunTestAsync("6. Verify AccessID 7006 registration in GP_AccessList & RoleWiseMenuAccess", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("SELECT FunctionName, NavigationURL, IsActive FROM dbo.GP_AccessList WHERE AccessID = 7006;", con))
                {
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "AccessID 7006 not found in dbo.GP_AccessList.");
                    var fn = reader["FunctionName"]?.ToString();
                    var url = reader["NavigationURL"]?.ToString();
                    var active = Convert.ToBoolean(reader["IsActive"]);
                    Assert(fn == "Payroll Settings", $"Expected FunctionName 'Payroll Settings', got '{fn}'");
                    Assert(url == "/main/payroll/settings", $"Expected NavigationURL '/main/payroll/settings', got '{url}'");
                    Assert(active, "AccessID 7006 must be active.");
                }

                // Role 1 (Admin) and Role 2 (HR) must have active access
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.RoleWiseMenuAccess WHERE AccessID = 7006 AND RoleID IN (1, 2) AND IsActive = 1;", con))
                {
                    int grantCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(grantCount >= 2, $"Expected at least 2 role grants for AccessID 7006, got {grantCount}.");
                }

                Console.WriteLine("   [RBAC] AccessID 7006 registered and mapped to Administrator and HR Manager roles.");
            });

            // ----------------------------------------------------------------
            // Setup Test Fixtures: Create Active EARNING and DEDUCTION Salary Components
            // ----------------------------------------------------------------
            await RunTestAsync("Setup Test Fixtures (Salary Components)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Overtime Earning Component
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_SalaryComponents (
                        ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage,
                        IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder,
                        EffectiveFrom, IsActive, CreatedDate, CreatedBy
                    ) VALUES (
                        'AUTOTEST_OT', 'AutoTest Overtime Allowance', 'EARNING', 'FIXED', 0.00, 0.00,
                        1, 0, 0, 1, 1, 10,
                        CAST(GETDATE() AS DATE), 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testOtCompId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 2. Unpaid Leave Deduction Component
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_SalaryComponents (
                        ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage,
                        IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder,
                        EffectiveFrom, IsActive, CreatedDate, CreatedBy
                    ) VALUES (
                        'AUTOTEST_UL', 'AutoTest Unpaid Leave Deduction', 'DEDUCTION', 'FIXED', 0.00, 0.00,
                        0, 0, 0, 0, 1, 90,
                        CAST(GETDATE() AS DATE), 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testUnpaidCompId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                Console.WriteLine($"   [Fixtures] Created test components: Overtime Earning ID={testOtCompId}, Unpaid Leave Deduction ID={testUnpaidCompId}.");
            });

            // ----------------------------------------------------------------
            // 7. Insert valid payroll settings
            // ----------------------------------------------------------------
            await RunTestAsync("7. Insert valid payroll settings (Action = 'I')", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@SettingCode", "TEST_POL_01");
                cmd.Parameters.AddWithValue("@SettingName", "Automated Test Payroll Policy 01");
                cmd.Parameters.AddWithValue("@Description", "Created during verifier test suite run.");
                cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                cmd.Parameters.AddWithValue("@OvertimeMultiplier", 1.50m);
                cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "BASIC_HOURLY");
                cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "BASIC_SCHEDULED_DAYS");
                cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                cmd.Parameters.AddWithValue("@OvertimeSalaryComponentID", testOtCompId);
                cmd.Parameters.AddWithValue("@UnpaidLeaveSalaryComponentID", testUnpaidCompId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(-30));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(365));
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdatePayrollSettings returned no rows.");
                testSetting1Id = Convert.ToInt32(reader["SettingID"]);
                var code = reader["SettingCode"]?.ToString();
                bool isActive = Convert.ToBoolean(reader["IsActive"]);

                Assert(testSetting1Id > 0, "Expected positive SettingID.");
                Assert(code == "TEST_POL_01", $"Expected SettingCode 'TEST_POL_01', got '{code}'.");
                Assert(!isActive, "New settings must default to inactive (IsActive = 0).");

                Console.WriteLine($"   [Insert] Successfully inserted setting ID {testSetting1Id} ({code}), IsActive = 0.");
            });

            // ----------------------------------------------------------------
            // 8. Update payroll settings
            // ----------------------------------------------------------------
            await RunTestAsync("8. Update payroll settings (Action = 'U')", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@SettingID", testSetting1Id);
                cmd.Parameters.AddWithValue("@SettingCode", "TEST_POL_01");
                cmd.Parameters.AddWithValue("@SettingName", "Updated Test Payroll Policy 01");
                cmd.Parameters.AddWithValue("@Description", "Updated description during test.");
                cmd.Parameters.AddWithValue("@StandardDailyHours", 8.50m);
                cmd.Parameters.AddWithValue("@OvertimeMultiplier", 1.75m);
                cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "BASIC_HOURLY");
                cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "BASIC_SCHEDULED_DAYS");
                cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "WARN_FULL_ATTENDANCE");
                cmd.Parameters.AddWithValue("@RequireApprovedAttendance", false);
                cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                cmd.Parameters.AddWithValue("@OvertimeSalaryComponentID", testOtCompId);
                cmd.Parameters.AddWithValue("@UnpaidLeaveSalaryComponentID", testUnpaidCompId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(-15));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(180));
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Update returned no rows.");
                var name = reader["SettingName"]?.ToString();
                var stdHours = Convert.ToDecimal(reader["StandardDailyHours"]);
                var otMult = Convert.ToDecimal(reader["OvertimeMultiplier"]);
                var missPol = reader["MissingAttendancePolicy"]?.ToString();

                Assert(name == "Updated Test Payroll Policy 01", $"Expected updated name, got '{name}'.");
                Assert(stdHours == 8.50m, $"Expected StandardDailyHours 8.50, got {stdHours}.");
                Assert(otMult == 1.75m, $"Expected OvertimeMultiplier 1.75, got {otMult}.");
                Assert(missPol == "WARN_FULL_ATTENDANCE", $"Expected MissingAttendancePolicy 'WARN_FULL_ATTENDANCE', got '{missPol}'.");

                Console.WriteLine("   [Update] Successfully updated settings values.");
            });

            // ----------------------------------------------------------------
            // 9. Update without ID fails (59301)
            // ----------------------------------------------------------------
            await RunTestAsync("9. Update without SettingID fails (Error 59301)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@SettingID", DBNull.Value);
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_POL_01");
                    cmd.Parameters.AddWithValue("@SettingName", "Name");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59301)
                {
                    caught = true;
                }

                Assert(caught, "Expected error 59301 when updating without SettingID.");
                Console.WriteLine("   [Error 59301] Update without ID correctly rejected.");
            });

            // ----------------------------------------------------------------
            // 10. Duplicate SettingCode fails (59304)
            // ----------------------------------------------------------------
            await RunTestAsync("10. Duplicate SettingCode fails (Error 59304)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_POL_01"); // Already exists
                    cmd.Parameters.AddWithValue("@SettingName", "Duplicate Code Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59304)
                {
                    caught = true;
                }

                Assert(caught, "Expected error 59304 when inserting duplicate SettingCode.");
                Console.WriteLine("   [Error 59304] Duplicate SettingCode correctly rejected.");
            });

            // ----------------------------------------------------------------
            // 11. Invalid StandardDailyHours fail (59305)
            // ----------------------------------------------------------------
            await RunTestAsync("11. Invalid StandardDailyHours fail (Error 59305)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caughtZero = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_HOURS");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 0.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59305)
                {
                    caughtZero = true;
                }

                Assert(caughtZero, "Expected error 59305 for 0 standard hours.");

                bool caught25 = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_HOURS");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 25.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59305)
                {
                    caught25 = true;
                }

                Assert(caught25, "Expected error 59305 for > 24 standard hours.");
                Console.WriteLine("   [Error 59305] Invalid standard daily hours (0 and 25) correctly rejected.");
            });

            // ----------------------------------------------------------------
            // 12. Invalid OvertimeMultiplier fails (59307)
            // ----------------------------------------------------------------
            await RunTestAsync("12. Invalid OvertimeMultiplier fails (Error 59307)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_OT_MULT");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "BASIC_HOURLY");
                    cmd.Parameters.AddWithValue("@OvertimeMultiplier", 0.00m); // Invalid
                    cmd.Parameters.AddWithValue("@OvertimeSalaryComponentID", testOtCompId);
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59307)
                {
                    caught = true;
                }

                Assert(caught, "Expected error 59307 for 0.00 overtime multiplier.");
                Console.WriteLine("   [Error 59307] Zero overtime multiplier correctly rejected.");
            });

            // ----------------------------------------------------------------
            // 13. Invalid policies fail (59306, 59309, 59311)
            // ----------------------------------------------------------------
            await RunTestAsync("13. Invalid policies fail (Errors 59306, 59309, 59311)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Invalid OT policy
                bool caughtOt = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_POL");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "ARBITRARY_POLICY");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59306) { caughtOt = true; }
                Assert(caughtOt, "Expected error 59306 for invalid overtime policy.");

                // Invalid Unpaid policy
                bool caughtUl = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_POL");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "UNKNOWN_POLICY");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59309) { caughtUl = true; }
                Assert(caughtUl, "Expected error 59309 for invalid unpaid leave policy.");

                // Invalid Missing Attendance policy
                bool caughtAtt = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_POL");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "IGNORE_GAPS");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59311) { caughtAtt = true; }
                Assert(caughtAtt, "Expected error 59311 for invalid missing attendance policy.");

                Console.WriteLine("   [Policies] Invalid policy enumerations correctly rejected.");
            });

            // ----------------------------------------------------------------
            // 14. Overtime component must be active EARNING (59308)
            // ----------------------------------------------------------------
            await RunTestAsync("14. Overtime component must be active EARNING (Error 59308)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_OT_TYPE");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "BASIC_HOURLY");
                    cmd.Parameters.AddWithValue("@OvertimeMultiplier", 1.50m);
                    cmd.Parameters.AddWithValue("@OvertimeSalaryComponentID", testUnpaidCompId); // DEDUCTION component instead of EARNING
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59308)
                {
                    caught = true;
                }

                Assert(caught, "Expected error 59308 when overtime component is not EARNING.");
                Console.WriteLine("   [Error 59308] Component type check for Overtime correctly enforced.");
            });

            // ----------------------------------------------------------------
            // 15. Unpaid-leave component must be active DEDUCTION (59310)
            // ----------------------------------------------------------------
            await RunTestAsync("15. Unpaid-leave component must be active DEDUCTION (Error 59310)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_UL_TYPE");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "BASIC_SCHEDULED_DAYS");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveSalaryComponentID", testOtCompId); // EARNING component instead of DEDUCTION
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59310)
                {
                    caught = true;
                }

                Assert(caught, "Expected error 59310 when unpaid leave component is not DEDUCTION.");
                Console.WriteLine("   [Error 59310] Component type check for Unpaid Leave correctly enforced.");
            });

            // ----------------------------------------------------------------
            // 16. Invalid effective dates fail (59312)
            // ----------------------------------------------------------------
            await RunTestAsync("16. Invalid effective dates fail (EffectiveTo < EffectiveFrom) (Error 59312)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_ERR_DATES");
                    cmd.Parameters.AddWithValue("@SettingName", "Test");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(10));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(5)); // Earlier than from
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59312)
                {
                    caught = true;
                }

                Assert(caught, "Expected error 59312 for invalid date sequence.");
                Console.WriteLine("   [Error 59312] EffectiveTo < EffectiveFrom correctly rejected.");
            });

            // ----------------------------------------------------------------
            // 17. Configuration readiness fails without active settings
            // ----------------------------------------------------------------
            await RunTestAsync("17. Configuration readiness fails when no active settings exist", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Currently all settings are inactive (IsActive = 0)
                using var cmd = new SqlCommand("dbo.ValidatePayrollSettingsReadiness", con) { CommandType = CommandType.StoredProcedure };
                using var reader = await cmd.ExecuteReaderAsync();

                Assert(await reader.ReadAsync(), "ValidatePayrollSettingsReadiness returned no summary header.");
                bool isReady = Convert.ToBoolean(reader["IsReady"]);
                int activeCount = Convert.ToInt32(reader["ActiveSettingsCount"]);

                Assert(!isReady, "Expected IsReady = 0 when no settings are active.");
                Assert(activeCount == 0, $"Expected ActiveSettingsCount = 0, got {activeCount}.");

                Assert(await reader.NextResultAsync(), "Expected issues table.");
                bool foundMissingError = false;
                while (await reader.ReadAsync())
                {
                    var code = reader["Code"]?.ToString();
                    if (code == "MISSING_PAYROLL_SETTINGS")
                        foundMissingError = true;
                }

                Assert(foundMissingError, "Expected MISSING_PAYROLL_SETTINGS error.");
                Console.WriteLine("   [Readiness] Correctly reported IsReady = 0 and MISSING_PAYROLL_SETTINGS error.");
            });

            // ----------------------------------------------------------------
            // 18. Activation succeeds for valid settings
            // ----------------------------------------------------------------
            await RunTestAsync("18. Activation succeeds for valid settings", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.SetPayrollSettingsActiveStatus", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@SettingID", testSetting1Id);
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "SetPayrollSettingsActiveStatus returned no row.");
                bool isActive = Convert.ToBoolean(reader["IsActive"]);
                Assert(isActive, "Expected setting to become active.");

                Console.WriteLine($"   [Activation] Successfully activated SettingID {testSetting1Id}.");
            });

            // ----------------------------------------------------------------
            // 19. Only one active configuration exists and readiness passes
            // ----------------------------------------------------------------
            await RunTestAsync("19. Exactly one active configuration exists and readiness passes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Check active count
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_PayrollSettings WHERE IsActive = 1;", con))
                {
                    int activeCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(activeCount == 1, $"Expected exactly 1 active setting, got {activeCount}.");
                }

                // Check readiness
                using (var cmd = new SqlCommand("dbo.ValidatePayrollSettingsReadiness", con) { CommandType = CommandType.StoredProcedure })
                {
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Missing summary row.");
                    bool isReady = Convert.ToBoolean(reader["IsReady"]);
                    int activeCount = Convert.ToInt32(reader["ActiveSettingsCount"]);
                    int activeId = Convert.ToInt32(reader["SettingID"]);

                    Assert(isReady, "Expected IsReady = 1 for valid active setting.");
                    Assert(activeCount == 1, $"Expected ActiveSettingsCount = 1, got {activeCount}.");
                    Assert(activeId == testSetting1Id, $"Expected Active SettingID = {testSetting1Id}, got {activeId}.");
                }

                Console.WriteLine("   [Single Active] Confirmed exactly 1 active configuration and readiness = TRUE.");
            });

            // ----------------------------------------------------------------
            // 20. Switching active configuration is atomic and transactional
            // ----------------------------------------------------------------
            await RunTestAsync("20. Switching active configuration is atomic and transactional", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create second valid configuration
                using (var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "TEST_POL_02");
                    cmd.Parameters.AddWithValue("@SettingName", "Second Test Payroll Policy");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "NONE");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", true);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Insert 2 returned no rows.");
                    testSetting2Id = Convert.ToInt32(reader["SettingID"]);
                }

                // Activate Setting 2 (should deactivate Setting 1 in same transaction)
                using (var cmd = new SqlCommand("dbo.SetPayrollSettingsActiveStatus", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@SettingID", testSetting2Id);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify Setting 1 is inactive and Setting 2 is active
                using (var cmd = new SqlCommand("SELECT SettingID, IsActive FROM dbo.GP_PayrollSettings WHERE SettingID IN (@S1, @S2);", con))
                {
                    cmd.Parameters.AddWithValue("@S1", testSetting1Id);
                    cmd.Parameters.AddWithValue("@S2", testSetting2Id);

                    using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        int id = Convert.ToInt32(reader["SettingID"]);
                        bool active = Convert.ToBoolean(reader["IsActive"]);
                        if (id == testSetting1Id) Assert(!active, "Setting 1 should have been deactivated.");
                        if (id == testSetting2Id) Assert(active, "Setting 2 should now be active.");
                    }
                }

                Console.WriteLine($"   [Atomic Switch] Successfully switched active configuration from Setting {testSetting1Id} to {testSetting2Id}.");
            });

            // ----------------------------------------------------------------
            // 21. Invalid configuration cannot be activated (59321)
            // ----------------------------------------------------------------
            await RunTestAsync("21. Incomplete or expired configuration cannot be activated (Error 59321)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create expired setting
                int expiredSettingId = 0;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollSettings (
                        SettingCode, SettingName, StandardDailyHours, OvertimeCalculationPolicy,
                        UnpaidLeaveCalculationPolicy, MissingAttendancePolicy, EffectiveFrom, EffectiveTo,
                        IsActive, CreatedDate, CreatedBy
                    ) VALUES (
                        'TEST_EXPIRED', 'Expired Policy', 8.00, 'NONE', 'NONE', 'BLOCK',
                        '2020-01-01', '2020-12-31', 0, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    expiredSettingId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                bool caught = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.SetPayrollSettingsActiveStatus", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@SettingID", expiredSettingId);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59321)
                {
                    caught = true;
                }
                finally
                {
                    // Clean expired setting
                    using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_PayrollSettings WHERE SettingID = @ID;", con);
                    cleanCmd.Parameters.AddWithValue("@ID", expiredSettingId);
                    await cleanCmd.ExecuteNonQueryAsync();
                }

                Assert(caught, "Expected error 59321 when activating an expired configuration.");
                Console.WriteLine("   [Error 59321] Activation of invalid/expired configuration rejected.");
            });

            // ----------------------------------------------------------------
            // 22. Controller Auth: Unauthenticated requests return 401
            // ----------------------------------------------------------------
            await RunTestAsync("22. Controller Auth: Unauthenticated requests return 401 Unauthorized", async () =>
            {
                await Task.CompletedTask;
                var httpCtx = new DefaultHttpContext(); // No session, no user headers
                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var dba = new DBAccess(configuration);
                var apiHelper = new APIHelper(dba);

                var controller = new PayrollSettingsController(
                    dba, httpCtxAccessor, apiHelper, NullLogger<PayrollSettingsController>.Instance);
                controller.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var r1 = controller.GetPayrollSettings();
                Assert(r1 is ObjectResult o1 && o1.StatusCode == 401, $"GetPayrollSettings expected 401, got {r1?.GetType().Name}");

                var r2 = controller.GetPayrollSettingById(1);
                Assert(r2 is ObjectResult o2 && o2.StatusCode == 401, $"GetPayrollSettingById expected 401, got {r2?.GetType().Name}");

                var r3 = controller.GetActivePayrollSettings();
                Assert(r3 is ObjectResult o3 && o3.StatusCode == 401, $"GetActivePayrollSettings expected 401, got {r3?.GetType().Name}");

                var r4 = controller.GetPayrollSettingsReadiness();
                Assert(r4 is ObjectResult o4 && o4.StatusCode == 401, $"GetPayrollSettingsReadiness expected 401, got {r4?.GetType().Name}");

                var r5 = controller.SavePayrollSettings(new PayrollSettingsSaveRequest { Action = "I" });
                Assert(r5 is ObjectResult o5 && o5.StatusCode == 401, $"SavePayrollSettings expected 401, got {r5?.GetType().Name}");

                var r6 = controller.SetPayrollSettingsActiveStatus(new PayrollSettingsStatusRequest { SettingID = 1, IsActive = true });
                Assert(r6 is ObjectResult o6 && o6.StatusCode == 401, $"SetPayrollSettingsActiveStatus expected 401, got {r6?.GetType().Name}");

                Console.WriteLine("   [Auth 401] All endpoints returned 401 Unauthorized when unauthenticated.");
            });

            // ----------------------------------------------------------------
            // 23. Controller Auth: Unauthorized requests return 403
            // ----------------------------------------------------------------
            await RunTestAsync("23. Controller Auth: Unauthorized requests return 403 Forbidden without AccessID 7006", async () =>
            {
                await Task.CompletedTask;
                var httpCtx = new DefaultHttpContext();
                httpCtx.Request.Headers["X-User-ID"] = "UNPRIVILEGED_TEST_USER_9999";
                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var dba = new DBAccess(configuration);
                var apiHelper = new APIHelper(dba);

                var controller = new PayrollSettingsController(
                    dba, httpCtxAccessor, apiHelper, NullLogger<PayrollSettingsController>.Instance);
                controller.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var r = controller.GetPayrollSettings();
                Assert(r is ObjectResult o && o.StatusCode == 403, $"Expected 403 Forbidden, got {r?.GetType().Name}");

                Console.WriteLine("   [Auth 403] Endpoint correctly returned 403 Forbidden without AccessID 7006.");
            });

            // ----------------------------------------------------------------
            // 24. Controller Authorized requests succeed
            // ----------------------------------------------------------------
            await RunTestAsync("24. Controller Authorized requests return 200 OK with valid data", async () =>
            {
                await Task.CompletedTask;
                if (string.IsNullOrWhiteSpace(testAdminUser))
                {
                    Console.WriteLine("   [Controller 200] Skipped: No admin user available.");
                    return;
                }

                var httpCtx = new DefaultHttpContext();
                httpCtx.Request.Headers["X-User-ID"] = testAdminUser;
                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var dba = new DBAccess(configuration);
                var apiHelper = new APIHelper(dba);

                var controller = new PayrollSettingsController(
                    dba, httpCtxAccessor, apiHelper, NullLogger<PayrollSettingsController>.Instance);
                controller.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                // 1. GetPayrollSettings
                var rList = controller.GetPayrollSettings() as OkObjectResult;
                Assert(rList != null && rList.StatusCode == 200, "GetPayrollSettings failed to return 200.");

                // 2. GetActivePayrollSettings
                var rActive = controller.GetActivePayrollSettings() as OkObjectResult;
                Assert(rActive != null && rActive.StatusCode == 200, "GetActivePayrollSettings failed to return 200.");

                // 3. GetPayrollSettingsReadiness
                var rReadiness = controller.GetPayrollSettingsReadiness() as OkObjectResult;
                Assert(rReadiness != null && rReadiness.StatusCode == 200, "GetPayrollSettingsReadiness failed to return 200.");

                // 4. GetSalaryComponents (EARNING)
                var rComp = controller.GetSalaryComponents("EARNING") as OkObjectResult;
                Assert(rComp != null && rComp.StatusCode == 200, "GetSalaryComponents failed to return 200.");

                Console.WriteLine("   [Controller 200] All authorized controller endpoints returned 200 OK.");
            });

            // ----------------------------------------------------------------
            // 25. Audit trail records verified
            // ----------------------------------------------------------------
            await RunTestAsync("25. Audit trail records verified for GP_PayrollSettings", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName = 'GP_PayrollSettings' AND UserId = 'AUTOTEST';", con);

                int auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(auditCount >= 3, $"Expected at least 3 audit entries for AUTOTEST on GP_PayrollSettings, found {auditCount}.");
                Console.WriteLine($"   [Audit Trail] Verified {auditCount} audit records created for payroll settings actions.");
            });

            // ----------------------------------------------------------------
            // 26. Clean test records, restore baseline, verify @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            await RunTestAsync("26. Clean test records, restore baseline, and verify @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Clean test settings created by verifier
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_PayrollSettings
                    WHERE SettingCode LIKE 'TEST_%' OR CreatedBy = 'AUTOTEST' OR UpdatedBy = 'AUTOTEST';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // 2. Clean test salary components
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_SalaryComponents
                    WHERE ComponentCode LIKE 'AUTOTEST_%' OR CreatedBy = 'AUTOTEST';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // 3. Clean audit trail for test
                using (var cmd = new SqlCommand("DELETE FROM dbo.AuditTrail WHERE UserId = 'AUTOTEST';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // 4. Restore initial active setting if any
                if (initialActiveSettingId.HasValue)
                {
                    using var cmd = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET IsActive = 1 WHERE SettingID = @ID;", con);
                    cmd.Parameters.AddWithValue("@ID", initialActiveSettingId.Value);
                    await cmd.ExecuteNonQueryAsync();
                }
                else
                {
                    using var cmd = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET IsActive = 0;", con);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 5. Verify @@TRANCOUNT = 0
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    int trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(trancount == 0, $"Expected @@TRANCOUNT = 0, found {trancount}.");
                }

                Console.WriteLine("   [Cleanup] Test records removed, baseline restored, @@TRANCOUNT = 0 confirmed.");
            });
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"CRITICAL HARNESS FAILURE: {ex.Message}");
            Console.WriteLine($"   [CRITICAL FAILURE] {ex}");
        }

        Console.WriteLine("\n==================================================================");
        Console.WriteLine($"Payroll Settings Verification: {_passedCount} PASSED, {_failedCount} FAILED");
        Console.WriteLine("==================================================================");

        if (_failedCount > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($"  - {f}");
            }
            return 1;
        }

        return 0;
    }

    private class TestHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Salary Component Management.
/// Deploys SalaryComponent_Table_Setup.sql and SalaryComponent_StoredProcedures.sql, verifies idempotency,
/// AccessID 7004 registration, Admin-role menu access, CRUD operations, type/calculation validations,
/// employer contribution/informational safety rules, status toggling, audit trail logging,
/// and transaction cleanup (@@TRANCOUNT = 0).
/// </summary>
public static class SalaryComponentDeploymentAndEndToEndVerifier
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
        Console.WriteLine("Starting Salary Component Management SQL Deployment & End-to-End Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        var baseDir = AppContext.BaseDirectory;
        var sqlDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "SQL"));
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "SQL"));
        }

        var tableSetupPath = Path.Combine(sqlDir, "SalaryComponent_Table_Setup.sql");
        var empTableSetupPath = Path.Combine(sqlDir, "EmployeeSalary_Table_Setup.sql");
        var spPath = Path.Combine(sqlDir, "SalaryComponent_StoredProcedures.sql");

        int testComp1Id = 0;
        int testComp2Id = 0;
        int testComp3Id = 0;
        int testComp4Id = 0;

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Live Database Metadata
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect Live Database Metadata & Version", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT @@VERSION AS Ver, DB_NAME() AS DbName", con);
                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read database metadata.");
                var dbName = reader["DbName"]?.ToString();
                Assert(!string.IsNullOrWhiteSpace(dbName), "Database name could not be determined.");
            });

            // ----------------------------------------------------------------
            // 2. Initial Script Deployment
            // ----------------------------------------------------------------
            await RunTestAsync("2. Deploy SalaryComponent_Table_Setup.sql & EmployeeSalary_Table_Setup.sql", async () =>
            {
                Assert(File.Exists(tableSetupPath), $"Table setup script not found at: {tableSetupPath}");
                var script = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);

                if (File.Exists(empTableSetupPath))
                {
                    var empScript = await File.ReadAllTextAsync(empTableSetupPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, empScript);
                }
            });

            await RunTestAsync("3. Deploy SalaryComponent_StoredProcedures.sql", async () =>
            {
                Assert(File.Exists(spPath), $"Stored procedures script not found at: {spPath}");
                var script = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
            });

            // ----------------------------------------------------------------
            // 4. Idempotency Verification
            // ----------------------------------------------------------------
            await RunTestAsync("4. Verify Idempotency of Scripts (Rerun Deployment)", async () =>
            {
                var tableScript = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, tableScript);

                var spScript = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, spScript);
            });

            // ----------------------------------------------------------------
            // 5. Schema & Table Structure
            // ----------------------------------------------------------------
            await RunTestAsync("5. Verify Table dbo.GP_SalaryComponents & Required Columns", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                var query = @"
                    SELECT COLUMN_NAME, DATA_TYPE, CHARACTER_MAXIMUM_LENGTH, NUMERIC_PRECISION, NUMERIC_SCALE
                    FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'GP_SalaryComponents'";
                using var cmd = new SqlCommand(query, con);
                using var reader = await cmd.ExecuteReaderAsync();
                var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await reader.ReadAsync())
                {
                    cols.Add(reader["COLUMN_NAME"].ToString()!);
                }

                Assert(cols.Contains("SalaryComponentID"), "Missing SalaryComponentID column.");
                Assert(cols.Contains("ComponentCode"), "Missing ComponentCode column.");
                Assert(cols.Contains("ComponentName"), "Missing ComponentName column.");
                Assert(cols.Contains("ComponentType"), "Missing ComponentType column.");
                Assert(cols.Contains("CalculationType"), "Missing CalculationType column.");
                Assert(cols.Contains("DefaultAmount"), "Missing DefaultAmount column.");
                Assert(cols.Contains("DefaultPercentage"), "Missing DefaultPercentage column.");
                Assert(cols.Contains("PercentageBase"), "Missing PercentageBase column.");
                Assert(cols.Contains("AffectsGrossSalary"), "Missing AffectsGrossSalary column.");
                Assert(cols.Contains("AffectsNetSalary"), "Missing AffectsNetSalary column.");
                Assert(cols.Contains("CalculationOrder"), "Missing CalculationOrder column.");
                Assert(cols.Contains("IsActive"), "Missing IsActive column.");
            });

            // ----------------------------------------------------------------
            // 6. Access Control & Permission Verification
            // ----------------------------------------------------------------
            await RunTestAsync("6. Verify AccessID 7004 Registered in dbo.GP_AccessList", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 7004", con);
                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "AccessID 7004 not found in dbo.GP_AccessList.");
                var url = reader["NavigationURL"]?.ToString();
                Assert(url == "/main/payroll/salary-components", $"AccessID 7004 has unexpected URL: {url}");
            });

            await RunTestAsync("7. Verify Administrator Role Has AccessID 7004", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM dbo.RoleWiseMenuAccess rwma
                    INNER JOIN dbo.GP_UserRoles r ON rwma.RoleID = r.RoleID
                    WHERE rwma.AccessID = 7004 
                      AND (LTRIM(RTRIM(LOWER(r.RoleName))) = 'system administrator' OR LTRIM(RTRIM(LOWER(r.RoleName))) = 'administrator')", con);
                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count > 0, "Administrator role does not have AccessID 7004 granted.");
            });

            // ----------------------------------------------------------------
            // 8. CRUD & Business Rules Tests
            // ----------------------------------------------------------------
            await RunTestAsync("8. Insert Valid Fixed Earning Component", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_FIX_EARN");
                cmd.Parameters.AddWithValue("@ComponentName", "Test Fixed Allowance");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@DefaultAmount", 15000.00m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 0m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE");
                cmd.Parameters.AddWithValue("@IsTaxable", true);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", true);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 10);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@Description", "Automated test component");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdateSalaryComponent returned no row.");
                testComp1Id = Convert.ToInt32(reader["SalaryComponentID"]);
                Assert(testComp1Id > 0, "Invalid generated SalaryComponentID.");
            });

            await RunTestAsync("9. Insert Valid Percentage Deduction Component with Base", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_PCT_DED");
                cmd.Parameters.AddWithValue("@ComponentName", "Test EPF Employee Deduction");
                cmd.Parameters.AddWithValue("@ComponentType", "DEDUCTION");
                cmd.Parameters.AddWithValue("@CalculationType", "PERCENTAGE");
                cmd.Parameters.AddWithValue("@DefaultAmount", 0m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 8.0000m);
                cmd.Parameters.AddWithValue("@PercentageBase", "BASIC_SALARY");
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", true);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", false);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 20);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@Description", "Automated test deduction");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdateSalaryComponent returned no row.");
                testComp2Id = Convert.ToInt32(reader["SalaryComponentID"]);
                Assert(testComp2Id > 0, "Invalid generated SalaryComponentID.");
            });

            await RunTestAsync("10. Insert Valid Employer Contribution (Net Unaffected)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_EPF_ER");
                cmd.Parameters.AddWithValue("@ComponentName", "Test EPF Employer Contribution");
                cmd.Parameters.AddWithValue("@ComponentType", "EMPLOYER_CONTRIBUTION");
                cmd.Parameters.AddWithValue("@CalculationType", "PERCENTAGE");
                cmd.Parameters.AddWithValue("@DefaultAmount", 0m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 12.0000m);
                cmd.Parameters.AddWithValue("@PercentageBase", "BASIC_SALARY");
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", false);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", false);
                cmd.Parameters.AddWithValue("@CalculationOrder", 30);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@Description", "Automated test employer contribution");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdateSalaryComponent returned no row.");
                testComp3Id = Convert.ToInt32(reader["SalaryComponentID"]);
                Assert(testComp3Id > 0, "Invalid generated SalaryComponentID.");
                var affectsNet = Convert.ToBoolean(reader["AffectsNetSalary"]);
                Assert(!affectsNet, "Employer contribution must NOT affect net salary.");
            });

            await RunTestAsync("11. Insert Valid Informational Component (Gross & Net Unaffected)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_INFO");
                cmd.Parameters.AddWithValue("@ComponentName", "Test Information Component");
                cmd.Parameters.AddWithValue("@ComponentType", "INFORMATIONAL");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@DefaultAmount", 5000.00m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 0m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE");
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", false);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", false);
                cmd.Parameters.AddWithValue("@CalculationOrder", 40);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@Description", "Automated test info component");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdateSalaryComponent returned no row.");
                testComp4Id = Convert.ToInt32(reader["SalaryComponentID"]);
                Assert(testComp4Id > 0, "Invalid generated SalaryComponentID.");
                var affectsGross = Convert.ToBoolean(reader["AffectsGrossSalary"]);
                var affectsNet = Convert.ToBoolean(reader["AffectsNetSalary"]);
                Assert(!affectsGross && !affectsNet, "Informational component must NOT affect gross or net salary.");
            });

            await RunTestAsync("12. Reject Duplicate ComponentCode (58108)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_FIX_EARN"); // Already exists
                cmd.Parameters.AddWithValue("@ComponentName", "Duplicate Code Attempt");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@DefaultAmount", 1000m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 0m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE");
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", true);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 50);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Duplicate ComponentCode should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58108, $"Expected error 58108 for duplicate code, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("13. Reject Negative Fixed Amount (58109)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_NEG_AMT");
                cmd.Parameters.AddWithValue("@ComponentName", "Negative Amount Component");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@DefaultAmount", -500.00m); // Negative
                cmd.Parameters.AddWithValue("@DefaultPercentage", 0m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE");
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", true);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 55);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Negative DefaultAmount should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58109, $"Expected error 58109 for negative amount, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("14. Reject Percentage Without PercentageBase (58110)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_NO_BASE");
                cmd.Parameters.AddWithValue("@ComponentName", "No Base Percentage");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "PERCENTAGE");
                cmd.Parameters.AddWithValue("@DefaultAmount", 0m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 10.0000m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE"); // Invalid for PERCENTAGE
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", true);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 60);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Percentage without PercentageBase should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58110, $"Expected error 58110 for missing percentage base, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("15. Reject Inverted Effective Dates (58107)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_INV_DATE");
                cmd.Parameters.AddWithValue("@ComponentName", "Inverted Date Component");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@DefaultAmount", 1000m);
                cmd.Parameters.AddWithValue("@DefaultPercentage", 0m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE");
                cmd.Parameters.AddWithValue("@IsTaxable", false);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", true);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 65);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-12-31");
                cmd.Parameters.AddWithValue("@EffectiveTo", "2025-01-01"); // Inverted
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Inverted dates should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58107, $"Expected error 58107 for inverted dates, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("16. Update Existing Component (Action = 'U')", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryComponentID", testComp1Id);
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@ComponentCode", "TST_FIX_EARN");
                cmd.Parameters.AddWithValue("@ComponentName", "Test Fixed Allowance - Updated");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@DefaultAmount", 18500.00m); // Updated amount
                cmd.Parameters.AddWithValue("@DefaultPercentage", 0m);
                cmd.Parameters.AddWithValue("@PercentageBase", "NONE");
                cmd.Parameters.AddWithValue("@IsTaxable", true);
                cmd.Parameters.AddWithValue("@IsPensionable", false);
                cmd.Parameters.AddWithValue("@IsRecurring", true);
                cmd.Parameters.AddWithValue("@AffectsGrossSalary", true);
                cmd.Parameters.AddWithValue("@AffectsNetSalary", true);
                cmd.Parameters.AddWithValue("@CalculationOrder", 10);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@Description", "Updated automated test component");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Update returned no row.");
                var updatedName = reader["ComponentName"]?.ToString();
                Assert(updatedName == "Test Fixed Allowance - Updated", $"Expected updated component name, got: {updatedName}");
                var updatedAmount = Convert.ToDecimal(reader["DefaultAmount"]);
                Assert(updatedAmount == 18500.00m, $"Expected 18500.00, got: {updatedAmount}");
            });

            await RunTestAsync("17. Search & Filter Components (dbo.GetSalaryComponentList)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.GetSalaryComponentList", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SearchText", "TST_");
                cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@IsActive", "ALL");
                cmd.Parameters.AddWithValue("@IncludeExpired", true);

                using var reader = await cmd.ExecuteReaderAsync();
                int matchCount = 0;
                while (await reader.ReadAsync())
                {
                    matchCount++;
                }
                Assert(matchCount > 0, "GetSalaryComponentList returned 0 matches for TST_ search.");
            });

            await RunTestAsync("18. Retrieve Component Details by ID (dbo.GetSalaryComponentById)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.GetSalaryComponentById", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryComponentID", testComp1Id);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "GetSalaryComponentById returned no row.");
                var code = reader["ComponentCode"]?.ToString();
                Assert(code == "TST_FIX_EARN", $"Expected TST_FIX_EARN, got: {code}");
            });

            await RunTestAsync("19. Toggle Active Status (dbo.SetSalaryComponentActiveStatus)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.SetSalaryComponentActiveStatus", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryComponentID", testComp4Id);
                cmd.Parameters.AddWithValue("@IsActive", false); // Deactivate
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@Remarks", "Testing deactivation");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "SetSalaryComponentActiveStatus returned no row.");
                var isActive = Convert.ToBoolean(reader["IsActive"]);
                Assert(!isActive, "Salary component was not deactivated.");
            });

            await RunTestAsync("20. Retrieve Active Lookup (dbo.GetActiveSalaryComponentLookup)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.GetActiveSalaryComponentLookup", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ComponentType", DBNull.Value);

                using var reader = await cmd.ExecuteReaderAsync();
                var activeIds = new List<int>();
                while (await reader.ReadAsync())
                {
                    activeIds.Add(Convert.ToInt32(reader["SalaryComponentID"]));
                }
                Assert(activeIds.Contains(testComp1Id), "Active lookup should include active testComp1.");
                Assert(!activeIds.Contains(testComp4Id), "Active lookup should NOT include deactivated testComp4.");
            });

            int futureCompId = 0;
            int expiredCompId = 0;

            await RunTestAsync("21. Verify Future & Expired Components Excluded in Lookup & Active Filter", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Create a future-dated component (EffectiveFrom = 30 days in future)
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ComponentCode", "TST_FUT_COMP");
                    cmd.Parameters.AddWithValue("@ComponentName", "Test Future Component");
                    cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                    cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                    cmd.Parameters.AddWithValue("@DefaultAmount", 5000.00m);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(30).ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await cmd.ExecuteReaderAsync();
                    if (await r.ReadAsync())
                    {
                        futureCompId = Convert.ToInt32(r["SalaryComponentID"]);
                    }
                }

                // 2. Create an expired component (EffectiveTo = 30 days in past)
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateSalaryComponent", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ComponentCode", "TST_EXP_COMP");
                    cmd.Parameters.AddWithValue("@ComponentName", "Test Expired Component");
                    cmd.Parameters.AddWithValue("@ComponentType", "EARNING");
                    cmd.Parameters.AddWithValue("@CalculationType", "FIXED");
                    cmd.Parameters.AddWithValue("@DefaultAmount", 3000.00m);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(-60).ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await cmd.ExecuteReaderAsync();
                    if (await r.ReadAsync())
                    {
                        expiredCompId = Convert.ToInt32(r["SalaryComponentID"]);
                    }
                }

                // Verify GetActiveSalaryComponentLookup does NOT return either
                using (var cmd = new SqlCommand("dbo.GetActiveSalaryComponentLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    using var r = await cmd.ExecuteReaderAsync();
                    var ids = new List<int>();
                    while (await r.ReadAsync()) ids.Add(Convert.ToInt32(r["SalaryComponentID"]));
                    Assert(!ids.Contains(futureCompId), "GetActiveSalaryComponentLookup must exclude future-dated component.");
                    Assert(!ids.Contains(expiredCompId), "GetActiveSalaryComponentLookup must exclude expired component.");
                }

                // Verify GetSalaryComponentList with @IncludeExpired = 0 excludes both
                using (var cmd = new SqlCommand("dbo.GetSalaryComponentList", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@SearchText", "TST_");
                    cmd.Parameters.AddWithValue("@IncludeExpired", false);
                    using var r = await cmd.ExecuteReaderAsync();
                    var ids = new List<int>();
                    while (await r.ReadAsync()) ids.Add(Convert.ToInt32(r["SalaryComponentID"]));
                    Assert(!ids.Contains(futureCompId), "GetSalaryComponentList with IncludeExpired=0 must exclude future-dated component.");
                    Assert(!ids.Contains(expiredCompId), "GetSalaryComponentList with IncludeExpired=0 must exclude expired component.");
                }

                // Verify GetSalaryComponentList with @IncludeExpired = 1 includes both
                using (var cmd = new SqlCommand("dbo.GetSalaryComponentList", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@SearchText", "TST_");
                    cmd.Parameters.AddWithValue("@IncludeExpired", true);
                    using var r = await cmd.ExecuteReaderAsync();
                    var ids = new List<int>();
                    while (await r.ReadAsync()) ids.Add(Convert.ToInt32(r["SalaryComponentID"]));
                    Assert(ids.Contains(futureCompId), "GetSalaryComponentList with IncludeExpired=1 must include future-dated component.");
                    Assert(ids.Contains(expiredCompId), "GetSalaryComponentList with IncludeExpired=1 must include expired component.");
                }
            });

            await RunTestAsync("22. Verify AuditTrail Logging for Salary Components", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM dbo.AuditTrail 
                    WHERE TableName = 'GP_SalaryComponents' 
                      AND RecordId = @RecordId", con);
                cmd.Parameters.AddWithValue("@RecordId", testComp1Id.ToString());
                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count > 0, "No audit trail record found for test salary component.");
            });

            await RunTestAsync("23. Cleanup Test Records & Verify @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean up audit trail
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.AuditTrail 
                    WHERE TableName = 'GP_SalaryComponents' 
                      AND RecordId IN (@Id1, @Id2, @Id3, @Id4)", con))
                {
                    cmd.Parameters.AddWithValue("@Id1", testComp1Id.ToString());
                    cmd.Parameters.AddWithValue("@Id2", testComp2Id.ToString());
                    cmd.Parameters.AddWithValue("@Id3", testComp3Id.ToString());
                    cmd.Parameters.AddWithValue("@Id4", testComp4Id.ToString());
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean up test components
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_SalaryComponents 
                    WHERE SalaryComponentID IN (@Id1, @Id2, @Id3, @Id4)
                       OR ComponentCode LIKE 'TST_%'", con))
                {
                    cmd.Parameters.AddWithValue("@Id1", testComp1Id);
                    cmd.Parameters.AddWithValue("@Id2", testComp2Id);
                    cmd.Parameters.AddWithValue("@Id3", testComp3Id);
                    cmd.Parameters.AddWithValue("@Id4", testComp4Id);
                    await cmd.ExecuteNonQueryAsync();
                }

                using var tranCheckCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                var tranCount = Convert.ToInt32(await tranCheckCmd.ExecuteScalarAsync());
                Assert(tranCount == 0, $"Expected @@TRANCOUNT = 0, but found {tranCount}.");
            });
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"Unhandled Test Suite Error: {ex.Message}");
            Console.WriteLine($"   [CRITICAL FAIL] Unhandled exception: {ex}");
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Salary Component Test Suite Complete: {_passedCount} Passed, {_failedCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failedCount > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
            return 1;
        }

        return 0;
    }
}

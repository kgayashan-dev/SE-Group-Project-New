using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Employee Salary Configuration.
/// Deploys EmployeeSalary_Table_Setup.sql and EmployeeSalary_StoredProcedures.sql, verifies idempotency,
/// AccessID 7005 registration, Admin-role menu access, CRUD operations, salary revision auto-closing,
/// component assignment overrides, gross/net preview calculations, employer contribution separation,
/// finalized payroll immutability (58208), audit trail logging, and transaction cleanup (@@TRANCOUNT = 0).
/// </summary>
public static class EmployeeSalaryDeploymentAndEndToEndVerifier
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
        Console.WriteLine("Starting Employee Salary Configuration SQL Deployment & End-to-End Verification");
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

        var empTableSetupPath = Path.Combine(sqlDir, "Employee_Table_Setup.sql");
        var tableSetupPath = Path.Combine(sqlDir, "EmployeeSalary_Table_Setup.sql");
        var spPath = Path.Combine(sqlDir, "EmployeeSalary_StoredProcedures.sql");
        var lookupSpPath = Path.Combine(sqlDir, "EmployeeLookup_StoredProcedures.sql");

        int testEmployeeId = 0;
        bool createdTestEmployee = false;
        int lkupActiveEmpId = 0;
        int lkupInactiveEmpId = 0;
        int testCompAllowanceId = 0;
        int testCompDeductionId = 0;
        int testCompEmployerId = 0;
        long testHistory1Id = 0;
        long testHistory2Id = 0;
        long testAssignment1Id = 0;

        try
        {
            // ----------------------------------------------------------------
            // 1. Initial Script Deployment
            // ----------------------------------------------------------------
            await RunTestAsync("1. Deploy Employee_Table_Setup.sql & EmployeeSalary_Table_Setup.sql", async () =>
            {
                if (File.Exists(empTableSetupPath))
                {
                    var empScript = await File.ReadAllTextAsync(empTableSetupPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, empScript);
                }
                Assert(File.Exists(tableSetupPath), $"Table setup script not found at: {tableSetupPath}");
                var script = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
            });

            await RunTestAsync("2. Deploy EmployeeSalary_StoredProcedures.sql & EmployeeLookup_StoredProcedures.sql", async () =>
            {
                Assert(File.Exists(spPath), $"Stored procedures script not found at: {spPath}");
                var script = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);

                Assert(File.Exists(lookupSpPath), $"Lookup stored procedures script not found at: {lookupSpPath}");
                var lookupScript = await File.ReadAllTextAsync(lookupSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, lookupScript);
            });

            // ----------------------------------------------------------------
            // 3. Idempotency Verification
            // ----------------------------------------------------------------
            await RunTestAsync("3. Verify Idempotency of Scripts (Rerun Deployment)", async () =>
            {
                if (File.Exists(empTableSetupPath))
                {
                    var empScript = await File.ReadAllTextAsync(empTableSetupPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, empScript);
                }
                var tableScript = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, tableScript);

                var spScript = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, spScript);

                var lookupScript = await File.ReadAllTextAsync(lookupSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, lookupScript);
            });

            // ----------------------------------------------------------------
            // 4. Schema & Table Structure
            // ----------------------------------------------------------------
            await RunTestAsync("4. Verify Tables & Required Columns", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Check GP_EmployeeSalaryHistory
                var q1 = @"
                    SELECT COLUMN_NAME
                    FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'GP_EmployeeSalaryHistory'";
                using var cmd1 = new SqlCommand(q1, con);
                using var r1 = await cmd1.ExecuteReaderAsync();
                var hCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await r1.ReadAsync())
                {
                    hCols.Add(r1["COLUMN_NAME"].ToString()!);
                }
                r1.Close();

                Assert(hCols.Contains("SalaryHistoryID"), "Missing SalaryHistoryID column.");
                Assert(hCols.Contains("EmployeeID"), "Missing EmployeeID column.");
                Assert(hCols.Contains("BasicSalary"), "Missing BasicSalary column.");
                Assert(hCols.Contains("EffectiveFrom"), "Missing EffectiveFrom column.");
                Assert(hCols.Contains("EffectiveTo"), "Missing EffectiveTo column.");
                Assert(hCols.Contains("IsCurrent"), "Missing IsCurrent column.");

                // Check GP_EmployeeSalaryComponents
                var q2 = @"
                    SELECT COLUMN_NAME
                    FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'GP_EmployeeSalaryComponents'";
                using var cmd2 = new SqlCommand(q2, con);
                using var r2 = await cmd2.ExecuteReaderAsync();
                var cCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await r2.ReadAsync())
                {
                    cCols.Add(r2["COLUMN_NAME"].ToString()!);
                }
                r2.Close();

                Assert(cCols.Contains("EmployeeSalaryComponentID"), "Missing EmployeeSalaryComponentID column.");
                Assert(cCols.Contains("SalaryHistoryID"), "Missing SalaryHistoryID column.");
                Assert(cCols.Contains("SalaryComponentID"), "Missing SalaryComponentID column.");
                Assert(cCols.Contains("OverrideAmount"), "Missing OverrideAmount column.");
                Assert(cCols.Contains("OverridePercentage"), "Missing OverridePercentage column.");
                Assert(cCols.Contains("IsActive"), "Missing IsActive column.");

                // Check GP_PayrollRecords reconciliation (Issue 2)
                var q3 = @"
                    SELECT COLUMN_NAME
                    FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'GP_PayrollRecords'";
                using var cmd3 = new SqlCommand(q3, con);
                using var r3 = await cmd3.ExecuteReaderAsync();
                var pCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await r3.ReadAsync())
                {
                    pCols.Add(r3["COLUMN_NAME"].ToString()!);
                }
                r3.Close();

                Assert(pCols.Contains("IsFinalized"), "GP_PayrollRecords must contain IsFinalized column.");
                Assert(pCols.Contains("SalaryHistoryID"), "GP_PayrollRecords must contain SalaryHistoryID column.");

                // Verify Foreign Key & Data Type compatibility between GP_EmployeeSalaryHistory & GP_EmployeeSalaryComponents (Issue 1)
                var qType = @"
                    SELECT
                        t1.DATA_TYPE AS H_Type,
                        t2.DATA_TYPE AS C_Type
                    FROM INFORMATION_SCHEMA.COLUMNS t1
                    CROSS JOIN INFORMATION_SCHEMA.COLUMNS t2
                    WHERE t1.TABLE_NAME = 'GP_EmployeeSalaryHistory' AND t1.COLUMN_NAME = 'SalaryHistoryID'
                      AND t2.TABLE_NAME = 'GP_EmployeeSalaryComponents' AND t2.COLUMN_NAME = 'SalaryHistoryID'";
                using var cmdType = new SqlCommand(qType, con);
                using var rType = await cmdType.ExecuteReaderAsync();
                Assert(await rType.ReadAsync(), "Could not retrieve SalaryHistoryID data types.");
                var hType = rType["H_Type"]?.ToString();
                var cType = rType["C_Type"]?.ToString();
                Assert(string.Equals(hType, cType, StringComparison.OrdinalIgnoreCase),
                    $"Parent GP_EmployeeSalaryHistory.SalaryHistoryID ({hType}) and child GP_EmployeeSalaryComponents.SalaryHistoryID ({cType}) must have identical data types for foreign key integrity.");
            });

            // ----------------------------------------------------------------
            // 5. Access Control & Permission Verification
            // ----------------------------------------------------------------
            await RunTestAsync("5. Verify AccessID 7005 Registered in dbo.GP_AccessList", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 7005", con);
                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "AccessID 7005 not found in dbo.GP_AccessList.");
                var url = reader["NavigationURL"]?.ToString();
                Assert(url == "/main/payroll/employee-salaries", $"AccessID 7005 has unexpected URL: {url}");
            });

            await RunTestAsync("6. Verify Administrator Role Has AccessID 7005", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.RoleWiseMenuAccess rwma
                    INNER JOIN dbo.GP_UserRoles r ON rwma.RoleID = r.RoleID
                    WHERE rwma.AccessID = 7005
                      AND (LTRIM(RTRIM(LOWER(r.RoleName))) = 'system administrator' OR LTRIM(RTRIM(LOWER(r.RoleName))) = 'administrator')", con);
                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count > 0, "Administrator role does not have AccessID 7005 granted.");
            });

            // ----------------------------------------------------------------
            // 6a-6f. Search-and-Select Employee Lookup End-to-End Verification
            // ----------------------------------------------------------------
            await RunTestAsync("6a. Verify dbo.SearchEmployeesLookup Procedure Existence & Canonical Columns", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Verify procedure existence
                using var pCmd = new SqlCommand("SELECT COUNT(*) FROM sys.procedures WHERE name = 'SearchEmployeesLookup'", con);
                var pCount = Convert.ToInt32(await pCmd.ExecuteScalarAsync());
                Assert(pCount > 0, "Stored procedure dbo.SearchEmployeesLookup does not exist.");

                // 2. Verify canonical columns on dbo.GP_Employees
                var expectedCols = new[]
                {
                    "EmployeeID", "EmployeeNumber", "FirstName", "LastName", "DisplayName",
                    "Email", "LoginID", "DepartmentID", "DesignationID", "EmploymentStatus", "IsActive"
                };
                foreach (var col in expectedCols)
                {
                    using var cCmd = new SqlCommand($"SELECT COL_LENGTH('dbo.GP_Employees', '{col}')", con);
                    var len = await cCmd.ExecuteScalarAsync();
                    Assert(len != null && len != DBNull.Value, $"Required canonical column [{col}] is missing from dbo.GP_Employees.");
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after schema verification.");
            });

            await RunTestAsync("6b. Setup Search-and-Select Test Employees (Active & Inactive Records)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clear previous test records if any
                using (var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeNumber IN ('EMP_LKUP_ACT_901', 'EMP_LKUP_INACT_902')", con))
                {
                    await cleanCmd.ExecuteNonQueryAsync();
                }

                // 1. Active employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (
                        EmployeeNumber, FirstName, LastName, DisplayName, Email, LoginID,
                        DepartmentID, DesignationID, EmploymentStatus, IsActive, CreatedDate, CreatedBy
                    )
                    VALUES (
                        'EMP_LKUP_ACT_901', 'TestAlpha', 'SearchUser', 'TestAlpha SearchUser', 'test.alpha@example.com', 't_alookup',
                        1, 1, 'Active', 1, GETDATE(), 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    lkupActiveEmpId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(lkupActiveEmpId > 0, "Failed to insert active lookup test employee.");
                }

                // 2. Inactive employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (
                        EmployeeNumber, FirstName, LastName, DisplayName, Email, LoginID,
                        DepartmentID, DesignationID, EmploymentStatus, IsActive, CreatedDate, CreatedBy
                    )
                    VALUES (
                        'EMP_LKUP_INACT_902', 'TestBeta', 'InactiveUser', 'TestBeta InactiveUser', 'test.beta.inact@example.com', 't_binact',
                        1, 1, 'Terminated', 0, GETDATE(), 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    lkupInactiveEmpId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(lkupInactiveEmpId > 0, "Failed to insert inactive lookup test employee.");
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after seeding lookup employees.");
            });

            await RunTestAsync("6c. Verify Partial Matching Across All Supported Fields & Result Validation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test 8 distinct search tokens matching canonical columns
                var searchTestCases = new (string SearchToken, string FieldDesc)[]
                {
                    ("EMP_LKUP_ACT", "EmployeeNumber"),
                    ("TestAlpha", "FirstName"),
                    ("SearchUser", "LastName"),
                    ("TestAlpha SearchUser", "DisplayName"),
                    ("InformationTechnology", "DepartmentName"),
                    ("IT admin", "DesignationName"),
                    ("test.alpha@", "Email"),
                    ("t_alookup", "LoginID")
                };

                foreach (var tc in searchTestCases)
                {
                    using var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", tc.SearchToken);
                    cmd.Parameters.AddWithValue("@PageNumber", 1);
                    cmd.Parameters.AddWithValue("@PageSize", 20);
                    cmd.Parameters.AddWithValue("@ActiveOnly", true);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count > 0, $"Expected at least 1 match for {tc.FieldDesc} search '{tc.SearchToken}', got 0.");

                    bool foundExpected = false;
                    var seenIds = new HashSet<int>();
                    foreach (DataRow row in dt.Rows)
                    {
                        var rowId = Convert.ToInt32(row["EmployeeID"]);
                        Assert(!seenIds.Contains(rowId), $"Duplicate EmployeeID {rowId} returned in results for '{tc.SearchToken}'.");
                        seenIds.Add(rowId);

                        if (rowId == lkupActiveEmpId)
                        {
                            foundExpected = true;
                            Assert(row["EmployeeNumber"].ToString() == "EMP_LKUP_ACT_901", "EmployeeNumber mismatch on matched row.");
                            Assert(row["EmployeeName"].ToString()!.Contains("TestAlpha"), "EmployeeName missing TestAlpha.");
                        }
                    }

                    Assert(foundExpected, $"Search by {tc.FieldDesc} ('{tc.SearchToken}') did not return test EmployeeID {lkupActiveEmpId}.");

                    // Verify sensitive fields are NOT exposed
                    Assert(!dt.Columns.Contains("BasicSalary"), "Sensitive column [BasicSalary] leaked in lookup output.");
                    Assert(!dt.Columns.Contains("Salary"), "Sensitive column [Salary] leaked in lookup output.");
                    Assert(!dt.Columns.Contains("BankAccountNumber"), "Sensitive column [BankAccountNumber] leaked in lookup output.");
                    Assert(!dt.Columns.Contains("BankCode"), "Sensitive column [BankCode] leaked in lookup output.");
                    Assert(!dt.Columns.Contains("NIC"), "Sensitive column [NIC] leaked in lookup output.");
                    Assert(!dt.Columns.Contains("SalaryHistoryID"), "Sensitive column [SalaryHistoryID] leaked in lookup output.");
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after partial search verifications.");
            });

            await RunTestAsync("6d. Verify Search-and-Select Pagination, Clamping, TotalPages & Empty Filter Handling", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Empty search pagination
                using (var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", DBNull.Value);
                    cmd.Parameters.AddWithValue("@PageNumber", 1);
                    cmd.Parameters.AddWithValue("@PageSize", 5);
                    cmd.Parameters.AddWithValue("@ActiveOnly", true);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count <= 5, $"PageSize 5 exceeded: got {dt.Rows.Count} rows.");
                    Assert(dt.Rows.Count > 0, "Expected at least 1 employee in database for empty search.");

                    var total = Convert.ToInt32(dt.Rows[0]["TotalRecords"]);
                    var pages = Convert.ToInt32(dt.Rows[0]["TotalPages"]);
                    Assert(total >= dt.Rows.Count, $"TotalRecords ({total}) must be >= returned rows ({dt.Rows.Count}).");
                    var expectedPages = (int)Math.Ceiling((double)total / 5.0);
                    Assert(pages == expectedPages, $"TotalPages mismatch: expected {expectedPages}, got {pages}.");
                }

                // 2. Page-size clamping (clamp > 100 to 100)
                using (var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", DBNull.Value);
                    cmd.Parameters.AddWithValue("@PageNumber", 1);
                    cmd.Parameters.AddWithValue("@PageSize", 150); // should clamp to 100
                    cmd.Parameters.AddWithValue("@ActiveOnly", true);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count <= 100, $"PageSize 150 was not clamped to 100: got {dt.Rows.Count} rows.");
                }

                // 3. Page-number normalization (< 1 normalized to 1)
                using (var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", DBNull.Value);
                    cmd.Parameters.AddWithValue("@PageNumber", -5); // normalized to 1
                    cmd.Parameters.AddWithValue("@PageSize", 10);
                    cmd.Parameters.AddWithValue("@ActiveOnly", true);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count > 0, "Negative PageNumber did not normalize to 1.");
                }

                // 4. Non-matching search token (empty result)
                using (var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", "XYZ999_NON_EXISTENT_TOKEN_123");
                    cmd.Parameters.AddWithValue("@PageNumber", 1);
                    cmd.Parameters.AddWithValue("@PageSize", 20);
                    cmd.Parameters.AddWithValue("@ActiveOnly", true);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count == 0, $"Expected 0 rows for non-existent token, got {dt.Rows.Count}.");
                }

                // 5. Deterministic ordering and non-overlapping pagination check
                using var cmdRun1 = new SqlCommand("dbo.SearchEmployeesLookup", con);
                cmdRun1.CommandType = CommandType.StoredProcedure;
                cmdRun1.Parameters.AddWithValue("@Search", DBNull.Value);
                cmdRun1.Parameters.AddWithValue("@PageNumber", 1);
                cmdRun1.Parameters.AddWithValue("@PageSize", 10);
                cmdRun1.Parameters.AddWithValue("@ActiveOnly", true);
                using var da1 = new SqlDataAdapter(cmdRun1);
                var dt1 = new DataTable();
                da1.Fill(dt1);

                using var cmdRun2 = new SqlCommand("dbo.SearchEmployeesLookup", con);
                cmdRun2.CommandType = CommandType.StoredProcedure;
                cmdRun2.Parameters.AddWithValue("@Search", DBNull.Value);
                cmdRun2.Parameters.AddWithValue("@PageNumber", 1);
                cmdRun2.Parameters.AddWithValue("@PageSize", 10);
                cmdRun2.Parameters.AddWithValue("@ActiveOnly", true);
                using var da2 = new SqlDataAdapter(cmdRun2);
                var dt2 = new DataTable();
                da2.Fill(dt2);

                Assert(dt1.Rows.Count == dt2.Rows.Count, "Repeated query row count mismatch.");
                for (int i = 0; i < dt1.Rows.Count; i++)
                {
                    var id1 = Convert.ToInt32(dt1.Rows[i]["EmployeeID"]);
                    var id2 = Convert.ToInt32(dt2.Rows[i]["EmployeeID"]);
                    Assert(id1 == id2, $"Deterministic ordering mismatch at index {i}: {id1} vs {id2}.");
                }

                // Check page 1 vs page 2 non-overlap
                using var cmdPage2 = new SqlCommand("dbo.SearchEmployeesLookup", con);
                cmdPage2.CommandType = CommandType.StoredProcedure;
                cmdPage2.Parameters.AddWithValue("@Search", DBNull.Value);
                cmdPage2.Parameters.AddWithValue("@PageNumber", 2);
                cmdPage2.Parameters.AddWithValue("@PageSize", 5);
                cmdPage2.Parameters.AddWithValue("@ActiveOnly", true);
                using var daP2 = new SqlDataAdapter(cmdPage2);
                var dtP2 = new DataTable();
                daP2.Fill(dtP2);

                if (dtP2.Rows.Count > 0 && dt1.Rows.Count >= 5)
                {
                    var p1Ids = new HashSet<int>();
                    for (int i = 0; i < Math.Min(5, dt1.Rows.Count); i++)
                    {
                        p1Ids.Add(Convert.ToInt32(dt1.Rows[i]["EmployeeID"]));
                    }
                    foreach (DataRow row in dtP2.Rows)
                    {
                        var p2Id = Convert.ToInt32(row["EmployeeID"]);
                        Assert(!p1Ids.Contains(p2Id), $"Page 2 contained overlapping EmployeeID {p2Id} from Page 1.");
                    }
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after pagination tests.");
            });

            await RunTestAsync("6e. Verify Active-Only Filtering vs Inactive Inclusion", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Search for inactive employee with ActiveOnly = 1 (default) -> should return 0 rows
                using (var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", "EMP_LKUP_INACT_902");
                    cmd.Parameters.AddWithValue("@PageNumber", 1);
                    cmd.Parameters.AddWithValue("@PageSize", 10);
                    cmd.Parameters.AddWithValue("@ActiveOnly", true);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count == 0, $"Expected 0 rows for inactive employee with ActiveOnly=true, got {dt.Rows.Count}.");
                }

                // 2. Search for inactive employee with ActiveOnly = 0 -> should return inactive record
                using (var cmd = new SqlCommand("dbo.SearchEmployeesLookup", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Search", "EMP_LKUP_INACT_902");
                    cmd.Parameters.AddWithValue("@PageNumber", 1);
                    cmd.Parameters.AddWithValue("@PageSize", 10);
                    cmd.Parameters.AddWithValue("@ActiveOnly", false);

                    using var da = new SqlDataAdapter(cmd);
                    var dt = new DataTable();
                    da.Fill(dt);

                    Assert(dt.Rows.Count == 1, $"Expected 1 row for inactive employee with ActiveOnly=false, got {dt.Rows.Count}.");
                    var returnedId = Convert.ToInt32(dt.Rows[0]["EmployeeID"]);
                    Assert(returnedId == lkupInactiveEmpId, $"Expected EmployeeID {lkupInactiveEmpId}, got {returnedId}.");
                    Assert(Convert.ToBoolean(dt.Rows[0]["IsActive"]) == false, "Expected IsActive = false for inactive record.");
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after active filter tests.");
            });

            await RunTestAsync("6f. Verify Lookup Access Authorization & Inactive Permissions", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Verify legitimate consumer AccessIDs exist in dbo.GP_AccessList
                var authorizedAccessIds = new[] { 1001, 1002, 1003, 1005, 4001, 4002, 5002, 5003, 6001, 6002, 6003, 6005, 6006, 7001, 7002, 7005 };
                foreach (var aid in authorizedAccessIds)
                {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AccessList WHERE AccessID = @AID", con);
                    cmd.Parameters.AddWithValue("@AID", aid);
                    var exists = Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
                    Assert(exists, $"Required consumer AccessID {aid} missing from dbo.GP_AccessList.");
                }

                // Verify management permissions for inactive disclosure are defined (1002, 4001, 7001, 7005)
                var mgmtAccessIds = new[] { 1002, 4001, 7001, 7005 };
                foreach (var maid in mgmtAccessIds)
                {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AccessList WHERE AccessID = @AID", con);
                    cmd.Parameters.AddWithValue("@AID", maid);
                    var exists = Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
                    Assert(exists, $"Management AccessID {maid} missing from dbo.GP_AccessList.");
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after authorization tests.");
            });

            // ----------------------------------------------------------------
            // 7. Find or Seed Test Data (Employee & Salary Components)
            // ----------------------------------------------------------------
            await RunTestAsync("7. Setup Prerequisite Test Employee & Components", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Find or insert active test employee
                using (var empCmd = new SqlCommand(@"
                    SELECT TOP 1 [EmployeeID] FROM [dbo].[GP_Employees]
                    WHERE (COL_LENGTH('dbo.GP_Employees', 'EmploymentStatus') IS NULL OR [EmploymentStatus] = 'Active')
                      AND (COL_LENGTH('dbo.GP_Employees', 'IsActive') IS NULL OR [IsActive] = 1)
                    ORDER BY [EmployeeID];", con))
                {
                    var val = await empCmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                    {
                        testEmployeeId = Convert.ToInt32(val);
                    }
                }

                if (testEmployeeId <= 0)
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Employees] ([EmployeeNumber], [FirstName], [LastName], [DisplayName], [EmploymentStatus], [IsActive])
                        VALUES ('EMP_TEST_SALARY_1', 'Test', 'SalaryOne', 'Test Salary One', 'Active', 1);
                        SELECT SCOPE_IDENTITY();", con);
                    testEmployeeId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdTestEmployee = true;
                }

                Console.WriteLine($"   [Prereq] Selected EmployeeID: {testEmployeeId}");

                // Create test allowance component
                using (var c1Cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_FIX_ALLW')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_FIX_ALLW', 'Test Fixed Allowance', 'EARNING', 'FIXED', 15000.00, 0, 'NONE', 1, 0, 1, 1, 1, 10, '2025-01-01', 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_FIX_ALLW';", con))
                {
                    testCompAllowanceId = Convert.ToInt32(await c1Cmd.ExecuteScalarAsync());
                }

                // Create test deduction component (EPF 8%)
                using (var c2Cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_DED_EPF')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_DED_EPF', 'Test EPF 8%', 'DEDUCTION', 'PERCENTAGE', 0, 8.0000, 'BASIC_SALARY', 0, 1, 1, 0, 1, 20, '2025-01-01', 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_DED_EPF';", con))
                {
                    testCompDeductionId = Convert.ToInt32(await c2Cmd.ExecuteScalarAsync());
                }

                // Create test employer contribution (EPF 12%)
                using (var c3Cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_ER_EPF')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_ER_EPF', 'Test EPF Employer 12%', 'EMPLOYER_CONTRIBUTION', 'PERCENTAGE', 0, 12.0000, 'BASIC_SALARY', 0, 0, 1, 0, 0, 30, '2025-01-01', 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_ER_EPF';", con))
                {
                    testCompEmployerId = Convert.ToInt32(await c3Cmd.ExecuteScalarAsync());
                }
            });

            // ----------------------------------------------------------------
            // 8. Validation Rejections
            // ----------------------------------------------------------------
            await RunTestAsync("8. Reject Invalid EmployeeID (58201)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", 9999999);
                cmd.Parameters.AddWithValue("@BasicSalary", 50000.00m);
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Non-existent EmployeeID should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58201, $"Expected error 58201 for non-existent employee, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("9. Reject Negative Basic Salary (58203)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@BasicSalary", -1000.00m);
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Negative BasicSalary should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58203, $"Expected error 58203 for negative basic salary, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("10. Reject Inverted Effective Dates (58205)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@BasicSalary", 100000.00m);
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-12-31");
                cmd.Parameters.AddWithValue("@EffectiveTo", "2025-01-01"); // Inverted
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Inverted effective dates should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58205, $"Expected error 58205 for inverted dates, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("10a. Reject OverrideCalculationType Mismatch in InitialComponentsJson (58220)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@BasicSalary", 80000.00m);
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                // Mismatched calculation type: component is FIXED, but JSON specifies PERCENTAGE
                string badJson = $"[{{\"SalaryComponentID\":{testCompAllowanceId},\"OverrideCalculationType\":\"PERCENTAGE\",\"OverridePercentage\":10.0,\"OverridePercentageBase\":\"BASIC_SALARY\"}}]";
                cmd.Parameters.AddWithValue("@InitialComponentsJson", badJson);

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Mismatched OverrideCalculationType in InitialComponentsJson should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58220, $"Expected error 58220 for calculation type mismatch, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("10b. Reject Percentage with NONE Base in InitialComponentsJson (58221)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@BasicSalary", 80000.00m);
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                // Invalid percentage base: specifies NONE for a percentage calculation
                string badJson = $"[{{\"SalaryComponentID\":{testCompDeductionId},\"OverrideCalculationType\":\"PERCENTAGE\",\"OverridePercentage\":8.0,\"OverridePercentageBase\":\"NONE\"}}]";
                cmd.Parameters.AddWithValue("@InitialComponentsJson", badJson);

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Percentage with NONE base in InitialComponentsJson should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58221, $"Expected error 58221 for NONE percentage base, got: {ex.Number} - {ex.Message}");
                }
            });

            // ----------------------------------------------------------------
            // 11. Create Salary Revision 1
            // ----------------------------------------------------------------
            await RunTestAsync("11. Create Initial Open-Ended Salary Revision 1", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@BasicSalary", 100000.00m);
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2025-01-01");
                cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                cmd.Parameters.AddWithValue("@RevisionReason", "Initial automated test salary revision");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "CreateEmployeeSalaryRevision returned no header row.");
                testHistory1Id = Convert.ToInt64(reader["SalaryHistoryID"]);
                Assert(testHistory1Id > 0, "Invalid generated SalaryHistoryID.");
                var isCurrent = Convert.ToBoolean(reader["IsCurrent"]);
                Assert(isCurrent, "Initial revision must be marked IsCurrent = 1.");
            });

            // ----------------------------------------------------------------
            // 12. Component Assignments
            // ----------------------------------------------------------------
            await RunTestAsync("12. Assign Fixed Allowance Component to Revision 1", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                cmd.Parameters.AddWithValue("@SalaryComponentID", testCompAllowanceId);
                cmd.Parameters.AddWithValue("@OverrideCalculationType", "FIXED");
                cmd.Parameters.AddWithValue("@OverrideAmount", 15000.00m);
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "SaveEmployeeSalaryComponentAssignment returned no row.");
                testAssignment1Id = Convert.ToInt64(reader["EmployeeSalaryComponentID"]);
                Assert(testAssignment1Id > 0, "Invalid generated EmployeeSalaryComponentID.");
            });

            await RunTestAsync("13. Assign Percentage Deduction Component to Revision 1", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                cmd.Parameters.AddWithValue("@SalaryComponentID", testCompDeductionId);
                cmd.Parameters.AddWithValue("@OverrideCalculationType", "PERCENTAGE");
                cmd.Parameters.AddWithValue("@OverridePercentage", 8.0000m);
                cmd.Parameters.AddWithValue("@OverridePercentageBase", "BASIC_SALARY");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "SaveEmployeeSalaryComponentAssignment returned no row.");
            });

            await RunTestAsync("14. Assign Employer Contribution Component to Revision 1", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                cmd.Parameters.AddWithValue("@SalaryComponentID", testCompEmployerId);
                cmd.Parameters.AddWithValue("@OverrideCalculationType", "PERCENTAGE");
                cmd.Parameters.AddWithValue("@OverridePercentage", 12.0000m);
                cmd.Parameters.AddWithValue("@OverridePercentageBase", "BASIC_SALARY");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "SaveEmployeeSalaryComponentAssignment returned no row.");
            });

            await RunTestAsync("14a. Reject OverrideCalculationType Mismatch in SaveEmployeeSalaryComponentAssignment (58220)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                cmd.Parameters.AddWithValue("@SalaryComponentID", testCompAllowanceId); // FIXED base
                cmd.Parameters.AddWithValue("@OverrideCalculationType", "PERCENTAGE"); // Mismatched!
                cmd.Parameters.AddWithValue("@OverridePercentage", 10.0000m);
                cmd.Parameters.AddWithValue("@OverridePercentageBase", "BASIC_SALARY");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Mismatched OverrideCalculationType in SaveEmployeeSalaryComponentAssignment should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58220, $"Expected error 58220 for calculation type mismatch, got: {ex.Number} - {ex.Message}");
                }
            });

            await RunTestAsync("14b. Reject Percentage Override with NONE Base in SaveEmployeeSalaryComponentAssignment (58221)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                cmd.Parameters.AddWithValue("@SalaryComponentID", testCompDeductionId); // PERCENTAGE base
                cmd.Parameters.AddWithValue("@OverrideCalculationType", "PERCENTAGE");
                cmd.Parameters.AddWithValue("@OverridePercentage", 8.0000m);
                cmd.Parameters.AddWithValue("@OverridePercentageBase", "NONE"); // Invalid base!
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Percentage override with NONE base in SaveEmployeeSalaryComponentAssignment should have been rejected.");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 58221, $"Expected error 58221 for NONE percentage base, got: {ex.Number} - {ex.Message}");
                }
            });

            // ----------------------------------------------------------------
            // 15. Preview Calculation Verification
            // ----------------------------------------------------------------
            await RunTestAsync("15. Verify Mathematical Correctness of Salary Preview", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);

                using var da = new SqlDataAdapter(cmd);
                var ds = new DataSet();
                da.Fill(ds);

                Assert(ds.Tables.Count >= 2, "Expected at least 2 result sets from GetEmployeeSalaryPreview.");
                var summaryTable = ds.Tables[0];
                Assert(summaryTable.Rows.Count > 0, "No summary row returned.");
                var row = summaryTable.Rows[0];

                var basic = Convert.ToDecimal(row["BasicSalary"]);
                var gross = Convert.ToDecimal(row["GrossSalary"]);
                var deductions = Convert.ToDecimal(row["TotalDeductions"]);
                var net = Convert.ToDecimal(row["NetSalary"]);
                var employer = Convert.ToDecimal(row["EmployerContributions"]);
                var pensionable = Convert.ToDecimal(row["PensionableEarnings"]);
                var taxable = Convert.ToDecimal(row["TaxableEarnings"]);

                // Expected: Basic = 100,000.00
                // Allowance = 15,000.00 -> Gross = 115,000.00
                // EPF 8% = 8,000.00 -> Deductions = 8,000.00
                // Net = 115,000.00 - 8,000.00 = 107,000.00
                // Employer EPF 12% = 12,000.00 (separate)
                // Pensionable = 100,000.00 (Allowance has IsPensionable = 0)
                // Taxable = 115,000.00 (Allowance has IsTaxable = 1)
                Assert(basic == 100000.00m, $"Expected Basic 100000.00, got: {basic}");
                Assert(gross == 115000.00m, $"Expected Gross 115000.00, got: {gross}");
                Assert(deductions == 8000.00m, $"Expected Deductions 8000.00, got: {deductions}");
                Assert(net == 107000.00m, $"Expected Net 107000.00, got: {net}");
                Assert(employer == 12000.00m, $"Expected Employer 12000.00, got: {employer}");
                Assert(pensionable == 100000.00m, $"Expected PensionableEarnings 100000.00, got: {pensionable}");
                Assert(taxable == 115000.00m, $"Expected TaxableEarnings 115000.00, got: {taxable}");
            });

            int testFormulaCompId = 0;
            long testFormulaAssignmentId = 0;

            await RunTestAsync("15a. Verify FORMULA Component Flagged RequiresManualEntry and Excluded from Totals", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Create a FORMULA component
                using (var cCmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_FORM_PERF')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_FORM_PERF', 'Test Performance Incentive Formula', 'EARNING', 'FORMULA', 25000.00, 0, 'NONE', 1, 0, 1, 1, 1, 15, '2025-01-01', 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_FORM_PERF';", con))
                {
                    testFormulaCompId = Convert.ToInt32(await cCmd.ExecuteScalarAsync());
                }

                // 2. Assign to Revision 1
                using (var aCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    aCmd.CommandType = CommandType.StoredProcedure;
                    aCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    aCmd.Parameters.AddWithValue("@SalaryComponentID", testFormulaCompId);
                    aCmd.Parameters.AddWithValue("@OverrideCalculationType", "FORMULA");
                    aCmd.Parameters.AddWithValue("@OverrideAmount", 25000.00m);
                    aCmd.Parameters.AddWithValue("@IsActive", true);
                    aCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await aCmd.ExecuteReaderAsync();
                    if (await r.ReadAsync())
                    {
                        testFormulaAssignmentId = Convert.ToInt64(r["EmployeeSalaryComponentID"]);
                    }
                }

                // 3. Call GetEmployeeSalaryPreview
                using (var prevCmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con))
                {
                    prevCmd.CommandType = CommandType.StoredProcedure;
                    prevCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    prevCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);

                    using var da = new SqlDataAdapter(prevCmd);
                    var ds = new DataSet();
                    da.Fill(ds);

                    // Verify in Resultset 2: item appears with RequiresManualEntry = true and CalculatedAmount = 0.00
                    var itemsTable = ds.Tables[1];
                    bool foundFormula = false;
                    foreach (DataRow itemRow in itemsTable.Rows)
                    {
                        if (Convert.ToInt32(itemRow["SalaryComponentID"]) == testFormulaCompId)
                        {
                            foundFormula = true;
                            Assert(Convert.ToBoolean(itemRow["RequiresManualEntry"]), "FORMULA component must have RequiresManualEntry = 1.");
                            Assert(Convert.ToDecimal(itemRow["CalculatedAmount"]) == 0.00m, "FORMULA component CalculatedAmount must be 0.00.");
                            Assert(Convert.ToDecimal(itemRow["ConfiguredValue"]) == 25000.00m, "FORMULA component ConfiguredValue must reflect default/override.");
                        }
                    }
                    Assert(foundFormula, "FORMULA component was not found in preview items.");

                    // Verify in Resultset 1: GrossSalary is still 115000.00 (not 140000.00)
                    var summaryRow = ds.Tables[0].Rows[0];
                    var gross = Convert.ToDecimal(summaryRow["GrossSalary"]);
                    Assert(gross == 115000.00m, $"Gross salary should exclude manual entry formula amount, expected 115000.00, got: {gross}");
                }

                // Clean up assignment
                using (var delCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    delCmd.CommandType = CommandType.StoredProcedure;
                    delCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testFormulaAssignmentId);
                    delCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await delCmd.ExecuteNonQueryAsync();
                }
            });

            int testFutureCompId = 0;
            int testExpiredCompId = 0;
            long testFutureAssignId = 0;
            long testExpiredAssignId = 0;

            await RunTestAsync("15b. Verify Future & Expired Components Excluded in Preview & Configuration", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Future component
                using (var cCmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_FUT_EARN')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_FUT_EARN', 'Test Future Earning', 'EARNING', 'FIXED', 50000.00, 0, 'NONE', 1, 1, 1, 1, 1, 12, DATEADD(day, 30, GETDATE()), 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_FUT_EARN';", con))
                {
                    testFutureCompId = Convert.ToInt32(await cCmd.ExecuteScalarAsync());
                }

                // 2. Expired component
                using (var cCmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_EXP_EARN')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, EffectiveTo, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_EXP_EARN', 'Test Expired Earning', 'EARNING', 'FIXED', 30000.00, 0, 'NONE', 1, 1, 1, 1, 1, 13, DATEADD(day, -60, GETDATE()), DATEADD(day, -30, GETDATE()), 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_EXP_EARN';", con))
                {
                    testExpiredCompId = Convert.ToInt32(await cCmd.ExecuteScalarAsync());
                }

                // Assign both to Revision 1
                using (var aCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    aCmd.CommandType = CommandType.StoredProcedure;
                    aCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    aCmd.Parameters.AddWithValue("@SalaryComponentID", testFutureCompId);
                    aCmd.Parameters.AddWithValue("@OverrideCalculationType", "FIXED");
                    aCmd.Parameters.AddWithValue("@OverrideAmount", 50000.00m);
                    aCmd.Parameters.AddWithValue("@IsActive", true);
                    aCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await aCmd.ExecuteReaderAsync();
                    if (await r.ReadAsync()) testFutureAssignId = Convert.ToInt64(r["EmployeeSalaryComponentID"]);
                }

                using (var aCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    aCmd.CommandType = CommandType.StoredProcedure;
                    aCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    aCmd.Parameters.AddWithValue("@SalaryComponentID", testExpiredCompId);
                    aCmd.Parameters.AddWithValue("@OverrideCalculationType", "FIXED");
                    aCmd.Parameters.AddWithValue("@OverrideAmount", 30000.00m);
                    aCmd.Parameters.AddWithValue("@IsActive", true);
                    aCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await aCmd.ExecuteReaderAsync();
                    if (await r.ReadAsync()) testExpiredAssignId = Convert.ToInt64(r["EmployeeSalaryComponentID"]);
                }

                // Call Preview as of today
                using (var prevCmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con))
                {
                    prevCmd.CommandType = CommandType.StoredProcedure;
                    prevCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    prevCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    prevCmd.Parameters.AddWithValue("@AsOfDate", DateTime.Today.ToString("yyyy-MM-dd"));

                    using var da = new SqlDataAdapter(prevCmd);
                    var ds = new DataSet();
                    da.Fill(ds);

                    var itemsTable = ds.Tables[1];
                    foreach (DataRow r in itemsTable.Rows)
                    {
                        var compId = Convert.ToInt32(r["SalaryComponentID"]);
                        Assert(compId != testFutureCompId, "Future component must not appear in preview as of today.");
                        Assert(compId != testExpiredCompId, "Expired component must not appear in preview as of today.");
                    }
                    var gross = Convert.ToDecimal(ds.Tables[0].Rows[0]["GrossSalary"]);
                    Assert(gross == 115000.00m, $"Gross salary must not be inflated by future/expired components, expected 115000.00, got {gross}");
                }

                // Call Configuration as of today
                using (var cfgCmd = new SqlCommand("dbo.GetEmployeeSalaryConfiguration", con))
                {
                    cfgCmd.CommandType = CommandType.StoredProcedure;
                    cfgCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    cfgCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    cfgCmd.Parameters.AddWithValue("@AsOfDate", DateTime.Today.ToString("yyyy-MM-dd"));

                    using var da = new SqlDataAdapter(cfgCmd);
                    var ds = new DataSet();
                    da.Fill(ds);

                    var componentsTable = ds.Tables[1];
                    foreach (DataRow r in componentsTable.Rows)
                    {
                        var compId = Convert.ToInt32(r["SalaryComponentID"]);
                        Assert(compId != testFutureCompId, "Future component must not appear in active configuration as of today.");
                        Assert(compId != testExpiredCompId, "Expired component must not appear in active configuration as of today.");
                    }
                }

                // Clean up assignments
                using (var delCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    delCmd.CommandType = CommandType.StoredProcedure;
                    delCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testFutureAssignId);
                    delCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await delCmd.ExecuteNonQueryAsync();
                }
                using (var delCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    delCmd.CommandType = CommandType.StoredProcedure;
                    delCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testExpiredAssignId);
                    delCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await delCmd.ExecuteNonQueryAsync();
                }
            });

            int testPensionableCompId = 0;
            int testPensionableDedId = 0;
            long testPensAssignId = 0;
            long testPensDedAssignId = 0;

            await RunTestAsync("15c. Verify Pensionable & Taxable Earnings Dynamic Bases Calculation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Create a pensionable earning component (20,000)
                using (var cCmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_PENS_ALLW')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_PENS_ALLW', 'Test Pensionable Allowance', 'EARNING', 'FIXED', 20000.00, 0, 'NONE', 1, 1, 1, 1, 1, 11, '2025-01-01', 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_PENS_ALLW';", con))
                {
                    testPensionableCompId = Convert.ToInt32(await cCmd.ExecuteScalarAsync());
                }

                // 2. Create deduction component based on PENSIONABLE_EARNINGS (10%)
                using (var cCmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_DED_PENS')
                    BEGIN
                        INSERT INTO dbo.GP_SalaryComponents
                        (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, IsRecurring, AffectsGrossSalary, AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                        VALUES
                        ('TST_DED_PENS', 'Test Pension Fund 10%', 'DEDUCTION', 'PERCENTAGE', 0, 10.0000, 'PENSIONABLE_EARNINGS', 0, 0, 1, 0, 1, 25, '2025-01-01', 1, 'AUTOTEST', GETDATE());
                    END
                    SELECT SalaryComponentID FROM dbo.GP_SalaryComponents WHERE ComponentCode = 'TST_DED_PENS';", con))
                {
                    testPensionableDedId = Convert.ToInt32(await cCmd.ExecuteScalarAsync());
                }

                // Assign both to Revision 1
                using (var aCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    aCmd.CommandType = CommandType.StoredProcedure;
                    aCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    aCmd.Parameters.AddWithValue("@SalaryComponentID", testPensionableCompId);
                    aCmd.Parameters.AddWithValue("@OverrideCalculationType", "FIXED");
                    aCmd.Parameters.AddWithValue("@OverrideAmount", 20000.00m);
                    aCmd.Parameters.AddWithValue("@IsActive", true);
                    aCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await aCmd.ExecuteReaderAsync();
                    if (await r.ReadAsync()) testPensAssignId = Convert.ToInt64(r["EmployeeSalaryComponentID"]);
                }

                using (var aCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    aCmd.CommandType = CommandType.StoredProcedure;
                    aCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    aCmd.Parameters.AddWithValue("@SalaryComponentID", testPensionableDedId);
                    aCmd.Parameters.AddWithValue("@OverrideCalculationType", "PERCENTAGE");
                    aCmd.Parameters.AddWithValue("@OverridePercentage", 10.0000m);
                    aCmd.Parameters.AddWithValue("@OverridePercentageBase", "PENSIONABLE_EARNINGS");
                    aCmd.Parameters.AddWithValue("@IsActive", true);
                    aCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var r = await aCmd.ExecuteReaderAsync();
                    if (await r.ReadAsync()) testPensDedAssignId = Convert.ToInt64(r["EmployeeSalaryComponentID"]);
                }

                // Run preview
                // Current revision 1:
                // Basic = 100,000.00
                // TST_FIX_ALLW = 15,000.00 (IsTaxable = 1, IsPensionable = 0)
                // TST_PENS_ALLW = 20,000.00 (IsTaxable = 1, IsPensionable = 1)
                // Gross = 100,000 + 15,000 + 20,000 = 135,000.00
                // PensionableEarnings = 100,000 + 20,000 = 120,000.00 (TST_FIX_ALLW excluded!)
                // TaxableEarnings = 100,000 + 15,000 + 20,000 = 135,000.00
                // Deductions:
                //   TST_DED_EPF (8% of BASIC_SALARY) = 8,000.00
                //   TST_DED_PENS (10% of PENSIONABLE_EARNINGS = 10% of 120,000) = 12,000.00
                // Total Deductions = 20,000.00
                // Net Salary = 135,000 - 20,000 = 115,000.00
                using (var prevCmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con))
                {
                    prevCmd.CommandType = CommandType.StoredProcedure;
                    prevCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    prevCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);

                    using var da = new SqlDataAdapter(prevCmd);
                    var ds = new DataSet();
                    da.Fill(ds);

                    var summaryRow = ds.Tables[0].Rows[0];
                    var gross = Convert.ToDecimal(summaryRow["GrossSalary"]);
                    var pensionable = Convert.ToDecimal(summaryRow["PensionableEarnings"]);
                    var taxable = Convert.ToDecimal(summaryRow["TaxableEarnings"]);
                    var deductions = Convert.ToDecimal(summaryRow["TotalDeductions"]);
                    var net = Convert.ToDecimal(summaryRow["NetSalary"]);

                    Assert(gross == 135000.00m, $"Expected Gross 135000.00, got: {gross}");
                    Assert(pensionable == 120000.00m, $"Expected PensionableEarnings 120000.00 (only IsPensionable=1), got: {pensionable}");
                    Assert(taxable == 135000.00m, $"Expected TaxableEarnings 135000.00, got: {taxable}");
                    Assert(deductions == 20000.00m, $"Expected Deductions 20000.00 (8000 + 12000), got: {deductions}");
                    Assert(net == 115000.00m, $"Expected Net 115000.00, got: {net}");

                    // Check item-level calculated amount for TST_DED_PENS
                    var itemsTable = ds.Tables[1];
                    foreach (DataRow r in itemsTable.Rows)
                    {
                        if (Convert.ToInt32(r["SalaryComponentID"]) == testPensionableDedId)
                        {
                            var dedAmt = Convert.ToDecimal(r["CalculatedAmount"]);
                            Assert(dedAmt == 12000.00m, $"Expected 10% of 120000 = 12000.00, got: {dedAmt}");
                        }
                    }
                }

                // Clean up assignments
                using (var delCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    delCmd.CommandType = CommandType.StoredProcedure;
                    delCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testPensAssignId);
                    delCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await delCmd.ExecuteNonQueryAsync();
                }
                using (var delCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    delCmd.CommandType = CommandType.StoredProcedure;
                    delCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testPensDedAssignId);
                    delCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await delCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 16. Revision 2 & Auto-close of Revision 1
            // ----------------------------------------------------------------
            await RunTestAsync("16. Create Revision 2 & Verify Revision 1 Auto-Closure", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("dbo.CreateEmployeeSalaryRevision", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                cmd.Parameters.AddWithValue("@BasicSalary", 125000.00m); // Incremented
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@PayFrequency", "MONTHLY");
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2026-01-01");
                cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                cmd.Parameters.AddWithValue("@RevisionReason", "Annual increment revision");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "CreateEmployeeSalaryRevision returned no header row for Revision 2.");
                testHistory2Id = Convert.ToInt64(reader["SalaryHistoryID"]);
                Assert(testHistory2Id > testHistory1Id, "Revision 2 ID should be greater than Revision 1.");
                var isCurrent2 = Convert.ToBoolean(reader["IsCurrent"]);
                Assert(isCurrent2, "Revision 2 must be IsCurrent = 1.");
                reader.Close();

                // Now verify Revision 1 was closed with EffectiveTo = '2025-12-31' and IsCurrent = 0
                using var chkCmd = new SqlCommand(@"
                    SELECT EffectiveTo, IsCurrent
                    FROM dbo.GP_EmployeeSalaryHistory
                    WHERE SalaryHistoryID = @SalaryHistoryID", con);
                chkCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                using var chkReader = await chkCmd.ExecuteReaderAsync();
                Assert(await chkReader.ReadAsync(), "Failed to read Revision 1 record.");
                var rev1IsCurrent = Convert.ToBoolean(chkReader["IsCurrent"]);
                var rev1EffTo = Convert.ToDateTime(chkReader["EffectiveTo"]);
                Assert(!rev1IsCurrent, "Revision 1 should have been marked IsCurrent = 0.");
                Assert(rev1EffTo.ToString("yyyy-MM-dd") == "2025-12-31", $"Expected Revision 1 EffectiveTo '2025-12-31', got '{rev1EffTo:yyyy-MM-dd}'.");
            });

            // ----------------------------------------------------------------
            // 17. Finalized Payroll Immutability Protection (58208)
            // ----------------------------------------------------------------
            await RunTestAsync("17. Verify Finalized Payroll Protection (58208)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Resolve or create a mock period
                int mockPeriodId = 1;
                using (var pCmd = new SqlCommand("SELECT TOP 1 [PayrollPeriodID] FROM [dbo].[GP_PayrollPeriods] ORDER BY [PayrollPeriodID]", con))
                {
                    var pVal = await pCmd.ExecuteScalarAsync();
                    if (pVal != null && pVal != DBNull.Value)
                    {
                        mockPeriodId = Convert.ToInt32(pVal);
                    }
                    else
                    {
                        using var insPCmd = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_PayrollPeriods]
                            ([PeriodCode], [PeriodName], [PayrollYear], [PayrollMonth], [StartDate], [EndDate], [PaymentDate], [Status], [IsActive], [CreatedBy], [CreatedDate])
                            VALUES
                            ('PR_TEST_MOCK', 'Test Mock Period', 2025, 1, '2025-01-01', '2025-01-31', '2025-01-31', 'FINALIZED', 1, 'AUTOTEST', GETDATE());
                            SELECT SCOPE_IDENTITY();", con);
                        mockPeriodId = Convert.ToInt32(await insPCmd.ExecuteScalarAsync());
                    }
                }

                // Insert mock finalized payroll record referencing Revision 1
                long mockPayrollRecordId = 0;
                using (var insMockCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollRecords
                    ([PayrollPeriodID], [EmployeeID], [SalaryHistoryID], [BasicSalary], [GrossSalary], [NetSalary], [IsFinalized], [CreatedBy], [CreatedDate])
                    VALUES
                    (@PeriodID, @EmployeeID, @SalaryHistoryID, 100000.00, 115000.00, 107000.00, 1, 'AUTOTEST', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    insMockCmd.Parameters.AddWithValue("@PeriodID", mockPeriodId);
                    insMockCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    insMockCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                    mockPayrollRecordId = Convert.ToInt64(await insMockCmd.ExecuteScalarAsync());
                }

                try
                {
                    // Attempt to add a component to finalized Revision 1
                    using (var failCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                    {
                        failCmd.CommandType = CommandType.StoredProcedure;
                        failCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                        failCmd.Parameters.AddWithValue("@SalaryComponentID", testCompAllowanceId);
                        failCmd.Parameters.AddWithValue("@OverrideCalculationType", "FIXED");
                        failCmd.Parameters.AddWithValue("@OverrideAmount", 20000.00m);
                        failCmd.Parameters.AddWithValue("@IsActive", true);
                        failCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                        try
                        {
                            await failCmd.ExecuteNonQueryAsync();
                            throw new Exception("Finalized salary revision component modification should have been rejected.");
                        }
                        catch (SqlException ex)
                        {
                            Assert(ex.Number == 58208, $"Expected error 58208 for finalized revision, got: {ex.Number} - {ex.Message}");
                        }
                    }

                    // Attempt to deactivate finalized Revision 1
                    using (var failCmd2 = new SqlCommand("dbo.SetEmployeeSalaryRevisionActiveStatus", con))
                    {
                        failCmd2.CommandType = CommandType.StoredProcedure;
                        failCmd2.Parameters.AddWithValue("@SalaryHistoryID", testHistory1Id);
                        failCmd2.Parameters.AddWithValue("@IsActive", false);
                        failCmd2.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                        try
                        {
                            await failCmd2.ExecuteNonQueryAsync();
                            throw new Exception("Finalized salary revision status toggle should have been rejected.");
                        }
                        catch (SqlException ex)
                        {
                            Assert(ex.Number == 58208, $"Expected error 58208 for finalized revision status toggle, got: {ex.Number} - {ex.Message}");
                        }
                    }

                    // Attempt to soft-remove component assignment on finalized Revision 1 (Requirement 10 & 12)
                    using (var failCmd3 = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                    {
                        failCmd3.CommandType = CommandType.StoredProcedure;
                        failCmd3.Parameters.AddWithValue("@EmployeeSalaryComponentID", testAssignment1Id);
                        failCmd3.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                        try
                        {
                            await failCmd3.ExecuteNonQueryAsync();
                            throw new Exception("Finalized salary revision assignment removal should have been rejected.");
                        }
                        catch (SqlException ex)
                        {
                            Assert(ex.Number == 58208, $"Expected error 58208 for finalized revision removal, got: {ex.Number} - {ex.Message}");
                        }
                    }

                    using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
                    {
                        var trCount = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                        Assert(trCount == 0, $"Expected @@TRANCOUNT = 0 after rejected removal, got: {trCount}");
                    }
                }
                finally
                {
                    // Clean up mock payroll record
                    using var delMockCmd = new SqlCommand("DELETE FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @Id", con);
                    delMockCmd.Parameters.AddWithValue("@Id", mockPayrollRecordId);
                    await delMockCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 17a. Soft-Removal of Component Assignment (Requirements 1-9, 11-12)
            // ----------------------------------------------------------------
            long testSoftRemoveAssignmentId = 0;
            await RunTestAsync("17a. Safe Soft-Removal of Component Assignment (Date Rules, Preview & Audit)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Assign Fixed Allowance (15,000.00) to Revision 2 (EffectiveFrom = 2026-01-01)
                using (var assignCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    assignCmd.CommandType = CommandType.StoredProcedure;
                    assignCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory2Id);
                    assignCmd.Parameters.AddWithValue("@SalaryComponentID", testCompAllowanceId);
                    assignCmd.Parameters.AddWithValue("@OverrideCalculationType", "FIXED");
                    assignCmd.Parameters.AddWithValue("@OverrideAmount", 15000.00m);
                    assignCmd.Parameters.AddWithValue("@EffectiveFrom", "2026-01-01");
                    assignCmd.Parameters.AddWithValue("@IsActive", true);
                    assignCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var reader = await assignCmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to assign component to Revision 2 for soft-removal test.");
                    testSoftRemoveAssignmentId = Convert.ToInt64(reader["EmployeeSalaryComponentID"]);
                    Assert(testSoftRemoveAssignmentId > 0, "Invalid generated EmployeeSalaryComponentID.");
                }

                // Verify preview before removal includes the allowance
                using (var prevBeforeCmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con))
                {
                    prevBeforeCmd.CommandType = CommandType.StoredProcedure;
                    prevBeforeCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    prevBeforeCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory2Id);
                    prevBeforeCmd.Parameters.AddWithValue("@AsOfDate", DateTime.Today);

                    using var da = new SqlDataAdapter(prevBeforeCmd);
                    var ds = new DataSet();
                    da.Fill(ds);
                    Assert(ds.Tables.Count >= 2, "Expected summary and items from preview before removal.");
                    var grossBefore = Convert.ToDecimal(ds.Tables[0].Rows[0]["TotalGrossEarnings"]);
                    Assert(grossBefore == 140000.00m, $"Expected Gross before removal = 140000.00, got: {grossBefore}");
                }

                // 2. Perform Soft-Removal via dbo.RemoveEmployeeSalaryComponentAssignment
                using (var remCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    remCmd.CommandType = CommandType.StoredProcedure;
                    remCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testSoftRemoveAssignmentId);
                    remCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    var res = await remCmd.ExecuteScalarAsync();
                    Assert(Convert.ToInt32(res) == 1, "RemoveEmployeeSalaryComponentAssignment did not return success = 1.");
                }

                // Requirement 12: Verify @@TRANCOUNT is 0 after successful removal
                using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
                {
                    var trCount = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                    Assert(trCount == 0, $"Expected @@TRANCOUNT = 0 after removal, got: {trCount}");
                }

                // Requirements 2, 3, 4, 5: Verify DB row remains present, IsActive=0, UpdatedDate & UpdatedBy populated, references preserved
                using (var chkRowCmd = new SqlCommand(@"
                    SELECT EmployeeSalaryComponentID, SalaryHistoryID, SalaryComponentID, IsActive, EffectiveFrom, EffectiveTo, UpdatedDate, UpdatedBy
                    FROM dbo.GP_EmployeeSalaryComponents
                    WHERE EmployeeSalaryComponentID = @Id", con))
                {
                    chkRowCmd.Parameters.AddWithValue("@Id", testSoftRemoveAssignmentId);
                    using var rReader = await chkRowCmd.ExecuteReaderAsync();
                    Assert(await rReader.ReadAsync(), "Database row was physically deleted! Must be soft-removed.");
                    var isActive = Convert.ToBoolean(rReader["IsActive"]);
                    Assert(!isActive, "IsActive must be 0 after soft removal.");
                    var rowHistId = Convert.ToInt64(rReader["SalaryHistoryID"]);
                    var rowCompId = Convert.ToInt32(rReader["SalaryComponentID"]);
                    Assert(rowHistId == testHistory2Id, $"SalaryHistoryID changed! Expected {testHistory2Id}, got {rowHistId}");
                    Assert(rowCompId == testCompAllowanceId, $"SalaryComponentID changed! Expected {testCompAllowanceId}, got {rowCompId}");
                    Assert(rReader["UpdatedDate"] != DBNull.Value, "UpdatedDate should be populated.");
                    Assert(rReader["UpdatedBy"]?.ToString() == "AUTOTEST", $"UpdatedBy should be 'AUTOTEST', got '{rReader["UpdatedBy"]}'.");
                    var effTo = Convert.ToDateTime(rReader["EffectiveTo"]).Date;
                    Assert(effTo == DateTime.Today, $"EffectiveTo should be set to today ({DateTime.Today:yyyy-MM-dd}), got {effTo:yyyy-MM-dd}.");
                }

                // Requirement 6: Verify assignment disappears from current configuration
                using (var cfgCmd = new SqlCommand("dbo.GetEmployeeSalaryConfiguration", con))
                {
                    cfgCmd.CommandType = CommandType.StoredProcedure;
                    cfgCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    cfgCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory2Id);

                    using var da = new SqlDataAdapter(cfgCmd);
                    var ds = new DataSet();
                    da.Fill(ds);
                    Assert(ds.Tables.Count >= 2, "Expected 2 tables from configuration.");
                    var compRows = ds.Tables[1].Select($"EmployeeSalaryComponentID = {testSoftRemoveAssignmentId}");
                    Assert(compRows.Length == 0, "Soft-removed assignment still appears in current configuration!");
                }

                // Requirement 7: Verify it no longer affects current salary preview
                using (var prevCurCmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con))
                {
                    prevCurCmd.CommandType = CommandType.StoredProcedure;
                    prevCurCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    prevCurCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory2Id);
                    prevCurCmd.Parameters.AddWithValue("@AsOfDate", DateTime.Today);

                    using var da = new SqlDataAdapter(prevCurCmd);
                    var ds = new DataSet();
                    da.Fill(ds);
                    var grossAfter = Convert.ToDecimal(ds.Tables[0].Rows[0]["TotalGrossEarnings"]);
                    Assert(grossAfter == 125000.00m, $"Current preview should exclude removed allowance! Expected 125000.00, got: {grossAfter}");
                }

                // Requirement 8: Verify historical preview includes the assignment within its valid period
                using (var prevHistCmd = new SqlCommand("dbo.GetEmployeeSalaryPreview", con))
                {
                    prevHistCmd.CommandType = CommandType.StoredProcedure;
                    prevHistCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    prevHistCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory2Id);
                    prevHistCmd.Parameters.AddWithValue("@AsOfDate", "2026-01-15");

                    using var da = new SqlDataAdapter(prevHistCmd);
                    var ds = new DataSet();
                    da.Fill(ds);
                    var grossHist = Convert.ToDecimal(ds.Tables[0].Rows[0]["TotalGrossEarnings"]);
                    Assert(grossHist == 140000.00m, $"Historical preview on 2026-01-15 should include active historical allowance! Expected 140000.00, got: {grossHist}");
                }

                // Requirement 9: Removing an already inactive assignment is rejected consistently with 58222
                using (var remAgainCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    remAgainCmd.CommandType = CommandType.StoredProcedure;
                    remAgainCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", testSoftRemoveAssignmentId);
                    remAgainCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    try
                    {
                        await remAgainCmd.ExecuteNonQueryAsync();
                        throw new Exception("Removing an already inactive assignment should be rejected.");
                    }
                    catch (SqlException ex)
                    {
                        Assert(ex.Number == 58222, $"Expected error 58222 for already inactive assignment, got: {ex.Number} - {ex.Message}");
                    }
                }

                // Requirement 12: Verify @@TRANCOUNT is 0 after rejected removal
                using (var trCmd2 = new SqlCommand("SELECT @@TRANCOUNT", con))
                {
                    var trCount = Convert.ToInt32(await trCmd2.ExecuteScalarAsync());
                    Assert(trCount == 0, $"Expected @@TRANCOUNT = 0 after error 58222, got: {trCount}");
                }

                // Requirement 11: Verify AuditTrail record created
                using (var auditCmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName = 'GP_EmployeeSalaryComponents'
                      AND RecordId = @Id
                      AND ActionType IN ('REMOVE', 'DEACTIVATE', 'EXECUTE')
                      AND Narration LIKE '%Removed employee salary component assignment%'", con))
                {
                    auditCmd.Parameters.AddWithValue("@Id", testSoftRemoveAssignmentId.ToString());
                    var aCount = Convert.ToInt32(await auditCmd.ExecuteScalarAsync());
                    Assert(aCount > 0, "AuditTrail record for REMOVE action was not created!");
                }
            });

            // ----------------------------------------------------------------
            // 17b. Future-Dated Assignment Soft-Removal (Never EffectiveTo < EffectiveFrom)
            // ----------------------------------------------------------------
            await RunTestAsync("17b. Future-Dated Assignment Soft-Removal Date Bounds", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime futureStart = DateTime.Today.AddDays(30);
                long futureAssignmentId = 0;

                // Create future-dated assignment
                using (var assignCmd = new SqlCommand("dbo.SaveEmployeeSalaryComponentAssignment", con))
                {
                    assignCmd.CommandType = CommandType.StoredProcedure;
                    assignCmd.Parameters.AddWithValue("@SalaryHistoryID", testHistory2Id);
                    assignCmd.Parameters.AddWithValue("@SalaryComponentID", testCompDeductionId);
                    assignCmd.Parameters.AddWithValue("@OverrideCalculationType", "PERCENTAGE");
                    assignCmd.Parameters.AddWithValue("@OverridePercentage", 5.0000m);
                    assignCmd.Parameters.AddWithValue("@OverridePercentageBase", "BASIC_SALARY");
                    assignCmd.Parameters.AddWithValue("@EffectiveFrom", futureStart);
                    assignCmd.Parameters.AddWithValue("@IsActive", true);
                    assignCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var reader = await assignCmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to create future-dated component assignment.");
                    futureAssignmentId = Convert.ToInt64(reader["EmployeeSalaryComponentID"]);
                }

                // Soft-remove future-dated assignment
                using (var remCmd = new SqlCommand("dbo.RemoveEmployeeSalaryComponentAssignment", con))
                {
                    remCmd.CommandType = CommandType.StoredProcedure;
                    remCmd.Parameters.AddWithValue("@EmployeeSalaryComponentID", futureAssignmentId);
                    remCmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    await remCmd.ExecuteNonQueryAsync();
                }

                // Verify date bounds: EffectiveTo is NEVER earlier than EffectiveFrom
                using (var chkCmd = new SqlCommand(@"
                    SELECT EffectiveFrom, EffectiveTo, IsActive
                    FROM dbo.GP_EmployeeSalaryComponents
                    WHERE EmployeeSalaryComponentID = @Id", con))
                {
                    chkCmd.Parameters.AddWithValue("@Id", futureAssignmentId);
                    using var reader = await chkCmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to read future assignment record.");
                    var effFrom = Convert.ToDateTime(reader["EffectiveFrom"]).Date;
                    var effTo = Convert.ToDateTime(reader["EffectiveTo"]).Date;
                    var isActive = Convert.ToBoolean(reader["IsActive"]);

                    Assert(!isActive, "Future assignment should be IsActive = 0.");
                    Assert(effTo >= effFrom, $"EffectiveTo ({effTo:yyyy-MM-dd}) must not be earlier than EffectiveFrom ({effFrom:yyyy-MM-dd}).");
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                var trCount = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(trCount == 0, $"Expected @@TRANCOUNT = 0, got: {trCount}");
            });

            // ----------------------------------------------------------------
            // 18. Retrieve History & Configuration Procedures
            // ----------------------------------------------------------------
            await RunTestAsync("18. Retrieve Salary History & Configuration Lists", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test GetEmployeeSalaryHistory
                using (var hCmd = new SqlCommand("dbo.GetEmployeeSalaryHistory", con))
                {
                    hCmd.CommandType = CommandType.StoredProcedure;
                    hCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    using var hReader = await hCmd.ExecuteReaderAsync();
                    int count = 0;
                    while (await hReader.ReadAsync()) count++;
                    Assert(count >= 2, $"Expected at least 2 revisions in history, got {count}.");
                }

                // Test GetEmployeeSalaryConfiguration
                using (var cCmd = new SqlCommand("dbo.GetEmployeeSalaryConfiguration", con))
                {
                    cCmd.CommandType = CommandType.StoredProcedure;
                    cCmd.Parameters.AddWithValue("@EmployeeID", testEmployeeId);
                    cCmd.Parameters.AddWithValue("@AsOfDate", "2026-02-01");
                    using var da = new SqlDataAdapter(cCmd);
                    var ds = new DataSet();
                    da.Fill(ds);
                    Assert(ds.Tables.Count >= 2, "Expected header and components tables from GetEmployeeSalaryConfiguration.");
                    Assert(ds.Tables[0].Rows.Count > 0, "No active salary revision found as of date.");
                    var curBasic = Convert.ToDecimal(ds.Tables[0].Rows[0]["BasicSalary"]);
                    Assert(curBasic == 125000.00m, $"Expected Basic 125000.00 as of 2026-02-01, got: {curBasic}");
                }
            });

            // ----------------------------------------------------------------
            // 19. Audit Trail Verification
            // ----------------------------------------------------------------
            await RunTestAsync("19. Verify AuditTrail Logging for Employee Salaries", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName = 'GP_EmployeeSalaryHistory'
                      AND RecordId = @RecordId", con);
                cmd.Parameters.AddWithValue("@RecordId", testHistory1Id.ToString());
                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count > 0, "No audit trail record found for test salary revision.");
            });

            // ----------------------------------------------------------------
            // 20. Cleanup Test Records & Transaction Verification
            // ----------------------------------------------------------------
            await RunTestAsync("20. Cleanup Test Salary Records & Verify @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean up audit trail
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.AuditTrail
                    WHERE TableName IN ('GP_EmployeeSalaryHistory', 'GP_EmployeeSalaryComponents')
                      AND RecordId IN (@H1, @H2, @A1)", con))
                {
                    cmd.Parameters.AddWithValue("@H1", testHistory1Id.ToString());
                    cmd.Parameters.AddWithValue("@H2", testHistory2Id.ToString());
                    cmd.Parameters.AddWithValue("@A1", testAssignment1Id.ToString());
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean up component assignments
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_EmployeeSalaryComponents
                    WHERE SalaryHistoryID IN (@H1, @H2)", con))
                {
                    cmd.Parameters.AddWithValue("@H1", testHistory1Id);
                    cmd.Parameters.AddWithValue("@H2", testHistory2Id);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean up salary history revisions
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_EmployeeSalaryHistory
                    WHERE SalaryHistoryID IN (@H1, @H2)", con))
                {
                    cmd.Parameters.AddWithValue("@H1", testHistory1Id);
                    cmd.Parameters.AddWithValue("@H2", testHistory2Id);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean up test components
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_SalaryComponents
                    WHERE ComponentCode LIKE 'TST_%'", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean up test employee if created
                if (createdTestEmployee && testEmployeeId > 0)
                {
                    using var delEmpCmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeID = @ID", con);
                    delEmpCmd.Parameters.AddWithValue("@ID", testEmployeeId);
                    await delEmpCmd.ExecuteNonQueryAsync();
                }

                // Clean up lookup test employees if created
                if (lkupActiveEmpId > 0 || lkupInactiveEmpId > 0)
                {
                    using var delLookupEmpCmd = new SqlCommand(@"
                        DELETE FROM dbo.GP_Employees
                        WHERE EmployeeID IN (@AId, @IId)
                           OR EmployeeNumber IN ('EMP_LKUP_ACT_901', 'EMP_LKUP_INACT_902')", con);
                    delLookupEmpCmd.Parameters.AddWithValue("@AId", lkupActiveEmpId);
                    delLookupEmpCmd.Parameters.AddWithValue("@IId", lkupInactiveEmpId);
                    await delLookupEmpCmd.ExecuteNonQueryAsync();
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
        Console.WriteLine($"Employee Salary Test Suite Complete: {_passedCount} Passed, {_failedCount} Failed");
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

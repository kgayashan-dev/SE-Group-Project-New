using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Payroll Period Management.
/// Deploys PayrollPeriod_Table_Setup.sql and PayrollPeriod_StoredProcedures.sql, verifies idempotency,
/// AccessID 7003 registration, Admin-role menu access, CRUD operations, lifecycle state transitions
/// (DRAFT -> OPEN -> PROCESSING -> REVIEWED -> FINALIZED), date boundary locking, finalized immutability,
/// overlap protections, duplicate constraints, audit trail logging, and transaction cleanup (@@TRANCOUNT = 0).
/// </summary>
public static class PayrollPeriodDeploymentAndEndToEndVerifier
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
        Console.WriteLine("Starting Payroll Period Management SQL Deployment & End-to-End Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        int initialPeriodCount = 0;
        int? adminRoleId = null;
        int testPeriod1Id = 0;
        int testPeriod2Id = 0;

        var baseDir = AppContext.BaseDirectory;
        var sqlDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "SQL"));
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "SQL"));
        }

        var tableSetupPath = Path.Combine(sqlDir, "PayrollPeriod_Table_Setup.sql");
        var spPath = Path.Combine(sqlDir, "PayrollPeriod_StoredProcedures.sql");

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Live Database Metadata
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect Live Database Metadata & Version", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT DB_NAME() AS DatabaseName, @@SERVERNAME AS ServerName, @@VERSION AS SqlServerVersion;", con);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read database metadata.");
                var dbName = reader["DatabaseName"]?.ToString() ?? "";
                var serverName = reader["ServerName"]?.ToString() ?? "";
                var version = reader["SqlServerVersion"]?.ToString() ?? "";

                Assert(!string.IsNullOrWhiteSpace(dbName), "Database name must not be empty.");
                Console.WriteLine($"   [DB] Database: {dbName}, Server: {serverName}");
                Console.WriteLine($"   [DB] Version : {version.Split('\n')[0]}");
            });

            // ----------------------------------------------------------------
            // 2. Baseline Count
            // ----------------------------------------------------------------
            await RunTestAsync("2. Check Baseline Existing Counts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    IF OBJECT_ID(N'dbo.GP_PayrollPeriods', N'U') IS NOT NULL
                        SELECT COUNT(*) FROM dbo.GP_PayrollPeriods;
                    ELSE
                        SELECT 0;", con);

                initialPeriodCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Console.WriteLine($"   [Baseline] Existing PayrollPeriods Count = {initialPeriodCount}");
            });

            // ----------------------------------------------------------------
            // 3. Deploy PayrollPeriod_Table_Setup.sql
            // ----------------------------------------------------------------
            await RunTestAsync("3. Deploy PayrollPeriod_Table_Setup.sql", async () =>
            {
                Assert(File.Exists(tableSetupPath), $"PayrollPeriod_Table_Setup.sql not found at {tableSetupPath}");
                var script = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Deploy] PayrollPeriod_Table_Setup.sql executed successfully.");
            });

            // ----------------------------------------------------------------
            // 4. Deploy PayrollPeriod_StoredProcedures.sql
            // ----------------------------------------------------------------
            await RunTestAsync("4. Deploy PayrollPeriod_StoredProcedures.sql", async () =>
            {
                Assert(File.Exists(spPath), $"PayrollPeriod_StoredProcedures.sql not found at {spPath}");
                var script = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Deploy] PayrollPeriod_StoredProcedures.sql executed successfully.");
            });

            // ----------------------------------------------------------------
            // 5. Idempotent Rerun (Second Execution)
            // ----------------------------------------------------------------
            await RunTestAsync("5. Idempotent Rerun (Second Execution)", async () =>
            {
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(tableSetupPath));
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(spPath));
                Console.WriteLine("   [Deploy] Both scripts executed a second time without error.");
            });

            // ----------------------------------------------------------------
            // 6. Verify Table Schema, Indexes, Trigger, and Payroll AccessID Mapping
            // ----------------------------------------------------------------
            await RunTestAsync("6. Verify Table Schema, Indexes, Trigger, and AccessID Mapping", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var expectedCols = new[]
                {
                    "PayrollPeriodID", "PeriodCode", "PeriodName", "PayrollYear", "PayrollMonth",
                    "Year", "Month",
                    "StartDate", "EndDate", "PaymentDate", "Status", "PeriodStatus", "Notes",
                    "IsActive", "CreatedDate", "CreatedBy", "UpdatedDate", "UpdatedBy",
                    "OpenedBy", "OpenedDate", "ProcessingStartedBy", "ProcessingStartedDate",
                    "ReviewedBy", "ReviewedDate", "FinalizedBy", "FinalizedDate"
                };

                foreach (var col in expectedCols)
                {
                    using var cmd = new SqlCommand($"SELECT COL_LENGTH(N'dbo.GP_PayrollPeriods', N'{col}')", con);
                    var len = await cmd.ExecuteScalarAsync();
                    Assert(len != null && len != DBNull.Value, $"Column '{col}' is missing in dbo.GP_PayrollPeriods.");
                }

                // Check History Table
                using (var cmd = new SqlCommand("SELECT OBJECT_ID(N'dbo.GP_PayrollPeriodStatusHistory', N'U')", con))
                {
                    var id = await cmd.ExecuteScalarAsync();
                    Assert(id != null && id != DBNull.Value, "Table dbo.GP_PayrollPeriodStatusHistory is missing.");
                }

                // Check Synchronization Trigger
                using (var cmd = new SqlCommand("SELECT OBJECT_ID(N'dbo.trg_GP_PayrollPeriods_SyncYearMonth', N'TR')", con))
                {
                    var trgId = await cmd.ExecuteScalarAsync();
                    Assert(trgId != null && trgId != DBNull.Value, "Trigger dbo.trg_GP_PayrollPeriods_SyncYearMonth is missing.");
                    Console.WriteLine("   [Schema] Verified trigger dbo.trg_GP_PayrollPeriods_SyncYearMonth exists.");
                }

                // Check AccessID 7001 is preserved as Payroll Processing
                using (var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 7001", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "AccessID 7001 is missing in dbo.GP_AccessList.");
                    var navUrl = reader["NavigationURL"]?.ToString();
                    Assert(navUrl == "/main/payroll/process", $"AccessID 7001 should be /main/payroll/process, found {navUrl}");
                    Console.WriteLine($"   [Security] AccessID 7001 preserved: {reader["FunctionName"]} -> {navUrl}");
                }

                // Check AccessID 7002 is preserved as Salary Slips
                using (var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 7002", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "AccessID 7002 is missing in dbo.GP_AccessList.");
                    var navUrl = reader["NavigationURL"]?.ToString();
                    Assert(navUrl == "/main/payroll/payslips", $"AccessID 7002 should be /main/payroll/payslips, found {navUrl}");
                    Console.WriteLine($"   [Security] AccessID 7002 preserved: {reader["FunctionName"]} -> {navUrl}");
                }

                // Check AccessID 7003 is registered for Payroll Period Management
                using (var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 7003", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "AccessID 7003 is not registered in dbo.GP_AccessList.");
                    var navUrl = reader["NavigationURL"]?.ToString();
                    Assert(navUrl == "/main/payroll/periods", $"Unexpected NavigationURL for 7003: {navUrl}");
                    Console.WriteLine($"   [Security] AccessID 7003 verified: {reader["FunctionName"]} -> {navUrl}");
                }

                // Dynamically resolve Administrator Role
                using (var cmd = new SqlCommand(@"
                    SELECT TOP 1 [RoleID]
                    FROM [dbo].[GP_UserRoles]
                    WHERE LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator'
                       OR LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator'
                    ORDER BY CASE
                        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'system administrator' THEN 1
                        WHEN LTRIM(RTRIM(LOWER([RoleName]))) = 'administrator' THEN 2
                        ELSE 3
                    END;", con))
                {
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                        adminRoleId = Convert.ToInt32(val);
                }

                Assert(adminRoleId.HasValue, "No administrator role found in dbo.GP_UserRoles.");

                // Check RoleWiseMenuAccess grant for Admin Role on 7003
                using (var cmd = new SqlCommand("SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID = 7003 AND IsActive = 1", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", adminRoleId!.Value);
                    var exists = await cmd.ExecuteScalarAsync();
                    Assert(exists != null && exists != DBNull.Value, $"RoleID {adminRoleId.Value} is not granted AccessID 7003.");
                    Console.WriteLine($"   [Security] Verified AccessID 7003 granted to Administrator RoleID: {adminRoleId.Value}");
                }
            });

            // ----------------------------------------------------------------
            // 7. Verify Stored Procedure Objects & Parameter Contracts
            // ----------------------------------------------------------------
            await RunTestAsync("7. Verify Stored Procedure Objects & Parameters", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var spList = new Dictionary<string, int>
                {
                    { "dbo.InsertOrUpdatePayrollPeriod", 13 },
                    { "dbo.GetPayrollPeriodList", 5 },
                    { "dbo.GetPayrollPeriodById", 1 },
                    { "dbo.ChangePayrollPeriodStatus", 5 },
                    { "dbo.SetPayrollPeriodActiveStatus", 5 },
                    { "dbo.GetPayrollPeriodStatusHistory", 1 }
                };

                foreach (var kvp in spList)
                {
                    using var cmd = new SqlCommand(@"
                        SELECT COUNT(*) FROM sys.parameters
                        WHERE object_id = OBJECT_ID(@ProcName);", con);
                    cmd.Parameters.AddWithValue("@ProcName", kvp.Key);
                    var pCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(pCount == kvp.Value, $"{kvp.Key} has {pCount} parameters, expected {kvp.Value}.");
                    Console.WriteLine($"   [SQL Contract] Verified {kvp.Key}: {pCount} parameters match controller");
                }
            });

            // ----------------------------------------------------------------
            // 8. Test Database-Driven Authorization Safely
            // ----------------------------------------------------------------
            await RunTestAsync("8. Test Database-Driven Authorization & User Override Safely", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                string testAdminUser = "";
                using (var cmd = new SqlCommand(@"
                    SELECT TOP 1 ru.[UserID]
                    FROM [dbo].[GP_RoleWiseUsers] ru
                    WHERE ru.[RoleID] = @AdminRoleID AND ru.[IsActive] = 1;", con))
                {
                    cmd.Parameters.AddWithValue("@AdminRoleID", adminRoleId!.Value);
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                        testAdminUser = val.ToString() ?? "";
                }

                Assert(!string.IsNullOrWhiteSpace(testAdminUser), $"No active user found assigned to Administrator role {adminRoleId!.Value}.");

                using (var tran = con.BeginTransaction("SafeAuthTestTran7003"))
                {
                    try
                    {
                        // 8a. Role-granted user receives AccessID 7003
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "7003");
                            using var reader = await cmd.ExecuteReaderAsync();
                            Assert(await reader.ReadAsync(), $"AccessValidate returned no rows for role-granted admin user '{testAdminUser}'.");
                            var hasAccess = Convert.ToBoolean(reader["HasAccess"]);
                            Assert(hasAccess, $"Role-granted admin user '{testAdminUser}' was denied access to AccessID 7003.");
                            Console.WriteLine($"   [RBAC Safe] Role-granted user '{testAdminUser}' granted access to 7003 (HasAccess = 1).");
                        }

                        // 8b. Unprivileged user denied access
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", "UNPRIVILEGED_USER_NO_ACCESS_XYZ");
                            cmd.Parameters.AddWithValue("@AccessIDList", "7003");
                            using var reader = await cmd.ExecuteReaderAsync();
                            bool hasRow = await reader.ReadAsync();
                            bool hasAccess = hasRow && Convert.ToBoolean(reader["HasAccess"]);
                            Assert(!hasAccess, "Unprivileged user should NOT have access to 7003.");
                            Console.WriteLine("   [RBAC Safe] Unprivileged user correctly denied AccessID 7003 (HasAccess = 0).");
                        }

                        tran.Rollback();
                        Console.WriteLine("   [RBAC Safe] Successfully rolled back authorization test transaction.");
                    }
                    catch
                    {
                        tran.Rollback();
                        throw;
                    }
                }
            });

            // ----------------------------------------------------------------
            // 9. Test Insert Payroll Period in DRAFT Status
            // ----------------------------------------------------------------
            await RunTestAsync("9. Test Insert Payroll Period in DRAFT Status", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-01");
                cmd.Parameters.AddWithValue("@PeriodName", "January 2028 Test Period");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 1);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 1, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 1, 31));
                cmd.Parameters.AddWithValue("@PaymentDate", new DateTime(2028, 2, 5));
                cmd.Parameters.AddWithValue("@Notes", "Draft period for testing");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Insert failed: no record returned.");
                testPeriod1Id = Convert.ToInt32(reader["PayrollPeriodID"]);
                var status = reader["Status"]?.ToString();
                var isActive = Convert.ToBoolean(reader["IsActive"]);

                Assert(testPeriod1Id > 0, "Expected positive PayrollPeriodID.");
                Assert(status == "DRAFT", $"Expected status DRAFT, got {status}.");
                Assert(isActive, "Expected period to be active.");
                Console.WriteLine($"   [CRUD] Inserted DRAFT Period ID = {testPeriod1Id}, Code = 'PR-TEST-2028-01'");
            });

            // ----------------------------------------------------------------
            // 10. Test Update Payroll Period in DRAFT Status
            // ----------------------------------------------------------------
            await RunTestAsync("10. Test Update Payroll Period in DRAFT Status", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-01");
                cmd.Parameters.AddWithValue("@PeriodName", "January 2028 Test Period (Updated)");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 1);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 1, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 1, 31));
                cmd.Parameters.AddWithValue("@PaymentDate", new DateTime(2028, 2, 7)); // changed payment date
                cmd.Parameters.AddWithValue("@Notes", "Updated draft notes");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Update failed: no record returned.");
                var pName = reader["PeriodName"]?.ToString();
                Assert(pName == "January 2028 Test Period (Updated)", "Expected updated period name.");
                Console.WriteLine($"   [CRUD] Successfully updated DRAFT Period ID = {testPeriod1Id}");
            });

            // ----------------------------------------------------------------
            // 11. Test List & Filtering
            // ----------------------------------------------------------------
            await RunTestAsync("11. Test List & Filtering", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetPayrollPeriodList", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@SearchText", "PR-TEST-2028-01");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@StatusFilter", "DRAFT");
                cmd.Parameters.AddWithValue("@ActiveFilter", "ACTIVE");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Filter test failed: record not found in list.");
                var code = reader["PeriodCode"]?.ToString();
                Assert(code == "PR-TEST-2028-01", $"Unexpected period code: {code}");
                Console.WriteLine("   [List] Filtered list successfully retrieved test period.");
            });

            // ----------------------------------------------------------------
            // 12. Test Details By ID
            // ----------------------------------------------------------------
            await RunTestAsync("12. Test Details By ID", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetPayrollPeriodById", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Details test failed: record not found.");
                Assert(Convert.ToInt32(reader["PayrollPeriodID"]) == testPeriod1Id, "ID mismatch.");
                Console.WriteLine($"   [Details] Verified details for Period ID = {testPeriod1Id}");
            });

            // ----------------------------------------------------------------
            // 13. Test Valid Status Transition: DRAFT -> OPEN
            // ----------------------------------------------------------------
            await RunTestAsync("13. Test Valid Status Transition: DRAFT -> OPEN", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@NewStatus", "OPEN");
                cmd.Parameters.AddWithValue("@Notes", "Opening January 2028 period for time entry");
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Status change failed: no record returned.");
                var status = reader["Status"]?.ToString();
                var openedBy = reader["OpenedBy"]?.ToString();
                Assert(status == "OPEN", $"Expected status OPEN, got {status}.");
                Assert(openedBy == "SYSTEM_TEST_RUNNER", "Expected OpenedBy to be recorded.");
                Console.WriteLine($"   [Lifecycle] Transitioned Period ID {testPeriod1Id} to OPEN");
            });

            // ----------------------------------------------------------------
            // 14. Test OPEN Period Date Boundary Lock
            // ----------------------------------------------------------------
            await RunTestAsync("14. Test OPEN Period Date Boundary Lock", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-01");
                cmd.Parameters.AddWithValue("@PeriodName", "Attempt Date Boundary Change");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 1);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 1, 5)); // modified start date!
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 1, 31));
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58017 when altering date boundaries of an OPEN period.");
                }
                catch (SqlException ex) when (ex.Number == 58017)
                {
                    Console.WriteLine("   [Security] Error 58017 correctly caught: Date boundaries locked on OPEN period.");
                }
            });

            // ----------------------------------------------------------------
            // 15. Test Valid Status Transition: OPEN -> PROCESSING
            // ----------------------------------------------------------------
            await RunTestAsync("15. Test Valid Status Transition: OPEN -> PROCESSING", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@NewStatus", "PROCESSING");
                cmd.Parameters.AddWithValue("@Notes", "Commencing payroll calculations");
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Status change failed: no record returned.");
                var status = reader["Status"]?.ToString();
                var procBy = reader["ProcessingStartedBy"]?.ToString();
                Assert(status == "PROCESSING", $"Expected status PROCESSING, got {status}.");
                Assert(procBy == "SYSTEM_TEST_RUNNER", "Expected ProcessingStartedBy to be recorded.");
                Console.WriteLine($"   [Lifecycle] Transitioned Period ID {testPeriod1Id} to PROCESSING");
            });

            // ----------------------------------------------------------------
            // 16. Test PROCESSING Period Edit Lock
            // ----------------------------------------------------------------
            await RunTestAsync("16. Test PROCESSING Period Edit Lock", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-01");
                cmd.Parameters.AddWithValue("@PeriodName", "Attempt Edit in PROCESSING");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 1);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 1, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 1, 31));
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58016 when editing a PROCESSING period.");
                }
                catch (SqlException ex) when (ex.Number == 58016)
                {
                    Console.WriteLine("   [Security] Error 58016 correctly caught: Editing locked in PROCESSING state.");
                }
            });

            // ----------------------------------------------------------------
            // 17. Test Valid Status Transition: PROCESSING -> REVIEWED
            // ----------------------------------------------------------------
            await RunTestAsync("17. Test Valid Status Transition: PROCESSING -> REVIEWED", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@NewStatus", "REVIEWED");
                cmd.Parameters.AddWithValue("@Notes", "Reviewed calculations and variances");
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Status change failed: no record returned.");
                var status = reader["Status"]?.ToString();
                var revBy = reader["ReviewedBy"]?.ToString();
                Assert(status == "REVIEWED", $"Expected status REVIEWED, got {status}.");
                Assert(revBy == "SYSTEM_TEST_RUNNER", "Expected ReviewedBy to be recorded.");
                Console.WriteLine($"   [Lifecycle] Transitioned Period ID {testPeriod1Id} to REVIEWED");
            });

            // ----------------------------------------------------------------
            // 18. Test Valid Status Transition: REVIEWED -> FINALIZED
            // ----------------------------------------------------------------
            await RunTestAsync("18. Test Valid Status Transition: REVIEWED -> FINALIZED", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@NewStatus", "FINALIZED");
                cmd.Parameters.AddWithValue("@Notes", "Final payroll approved and locked");
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Status change failed: no record returned.");
                var status = reader["Status"]?.ToString();
                var finBy = reader["FinalizedBy"]?.ToString();
                Assert(status == "FINALIZED", $"Expected status FINALIZED, got {status}.");
                Assert(finBy == "SYSTEM_TEST_RUNNER", "Expected FinalizedBy to be recorded.");
                Console.WriteLine($"   [Lifecycle] Transitioned Period ID {testPeriod1Id} to FINALIZED");
            });

            // ----------------------------------------------------------------
            // 19. Test Finalized Period Immutability: Reject Edit
            // ----------------------------------------------------------------
            await RunTestAsync("19. Test Finalized Period Immutability: Reject Edit", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-01");
                cmd.Parameters.AddWithValue("@PeriodName", "Attempt Edit in FINALIZED");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 1);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 1, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 1, 31));
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58015 when editing a FINALIZED period.");
                }
                catch (SqlException ex) when (ex.Number == 58015)
                {
                    Console.WriteLine("   [Security] Error 58015 correctly caught: Finalized period is immutable.");
                }
            });

            // ----------------------------------------------------------------
            // 20. Test Finalized Period Immutability: Reject Transition
            // ----------------------------------------------------------------
            await RunTestAsync("20. Test Finalized Period Immutability: Reject Transition", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@NewStatus", "OPEN"); // Attempt reopening
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58020 when transitioning a FINALIZED period.");
                }
                catch (SqlException ex) when (ex.Number == 58020)
                {
                    Console.WriteLine("   [Security] Error 58020 correctly caught: Reopening finalized period blocked.");
                }
            });

            // ----------------------------------------------------------------
            // 21. Test Finalized Period Immutability: Reject Deactivation
            // ----------------------------------------------------------------
            await RunTestAsync("21. Test Finalized Period Immutability: Reject Deactivation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.SetPayrollPeriodActiveStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);
                cmd.Parameters.AddWithValue("@IsActive", false);
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58022 when deactivating a FINALIZED period.");
                }
                catch (SqlException ex) when (ex.Number == 58022)
                {
                    Console.WriteLine("   [Security] Error 58022 correctly caught: Deactivating finalized period blocked.");
                }
            });

            // ----------------------------------------------------------------
            // 22. Test Duplicate Period Code Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("22. Test Duplicate Period Code Rejection", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-01"); // Duplicate!
                cmd.Parameters.AddWithValue("@PeriodName", "Another January Period");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 2);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 2, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 2, 28));
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58011 for duplicate period code.");
                }
                catch (SqlException ex) when (ex.Number == 58011)
                {
                    Console.WriteLine("   [Validation] Error 58011 correctly caught: Duplicate PeriodCode rejected.");
                }
            });

            // ----------------------------------------------------------------
            // 23. Test Duplicate Year/Month Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("23. Test Duplicate Year/Month Rejection", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-DIFF");
                cmd.Parameters.AddWithValue("@PeriodName", "Duplicate Year Month");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028); // Duplicate Year
                cmd.Parameters.AddWithValue("@PayrollMonth", 1);  // Duplicate Month
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 2, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 2, 28));
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58012 for duplicate year/month.");
                }
                catch (SqlException ex) when (ex.Number == 58012)
                {
                    Console.WriteLine("   [Validation] Error 58012 correctly caught: Duplicate Year/Month rejected.");
                }
            });

            // ----------------------------------------------------------------
            // 24. Test Invalid Date Range Rejection (StartDate > EndDate)
            // ----------------------------------------------------------------
            await RunTestAsync("24. Test Invalid Date Range Rejection (StartDate > EndDate)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-INV-DATE");
                cmd.Parameters.AddWithValue("@PeriodName", "Inverted Dates");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 2);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 2, 28));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 2, 1)); // Inverted!
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58009 for inverted date range.");
                }
                catch (SqlException ex) when (ex.Number == 58009)
                {
                    Console.WriteLine("   [Validation] Error 58009 correctly caught: Inverted date range rejected.");
                }
            });

            // ----------------------------------------------------------------
            // 25. Test Invalid Payment Date Rejection (PaymentDate < EndDate)
            // ----------------------------------------------------------------
            await RunTestAsync("25. Test Invalid Payment Date Rejection (PaymentDate < EndDate)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-INV-PAY");
                cmd.Parameters.AddWithValue("@PeriodName", "Inverted Payment Date");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 2);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 2, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 2, 28));
                cmd.Parameters.AddWithValue("@PaymentDate", new DateTime(2028, 2, 20)); // Before EndDate!
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58010 for payment date earlier than end date.");
                }
                catch (SqlException ex) when (ex.Number == 58010)
                {
                    Console.WriteLine("   [Validation] Error 58010 correctly caught: Payment date before end date rejected.");
                }
            });

            // ----------------------------------------------------------------
            // 26. Test Overlapping Date Range Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("26. Test Overlapping Date Range Rejection", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-OVERLAP");
                cmd.Parameters.AddWithValue("@PeriodName", "Overlapping Period");
                cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                cmd.Parameters.AddWithValue("@PayrollMonth", 2);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 1, 15)); // Overlaps with 2028-01-01 to 2028-01-31!
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 2, 15));
                cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 58013 for overlapping active payroll periods.");
                }
                catch (SqlException ex) when (ex.Number == 58013)
                {
                    Console.WriteLine("   [Validation] Error 58013 correctly caught: Overlapping date range rejected.");
                }
            });

            // ----------------------------------------------------------------
            // 27. Test Invalid Status Transition (DRAFT -> FINALIZED directly)
            // ----------------------------------------------------------------
            await RunTestAsync("27. Test Invalid Status Transition (DRAFT -> FINALIZED directly)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create a second test period in DRAFT
                using (var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@PeriodCode", "PR-TEST-2028-02");
                    cmd.Parameters.AddWithValue("@PeriodName", "February 2028 Test Period");
                    cmd.Parameters.AddWithValue("@PayrollYear", 2028);
                    cmd.Parameters.AddWithValue("@PayrollMonth", 2);
                    cmd.Parameters.AddWithValue("@StartDate", new DateTime(2028, 2, 1));
                    cmd.Parameters.AddWithValue("@EndDate", new DateTime(2028, 2, 28));
                    cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to create period 2.");
                    testPeriod2Id = Convert.ToInt32(reader["PayrollPeriodID"]);
                }

                // Attempt DRAFT -> FINALIZED directly
                using (var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                })
                {
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod2Id);
                    cmd.Parameters.AddWithValue("@NewStatus", "FINALIZED");
                    cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                    try
                    {
                        await cmd.ExecuteNonQueryAsync();
                        throw new Exception("Expected error 58021 for invalid status transition DRAFT -> FINALIZED.");
                    }
                    catch (SqlException ex) when (ex.Number == 58021)
                    {
                        Console.WriteLine("   [Lifecycle] Error 58021 correctly caught: Direct jump DRAFT -> FINALIZED rejected.");
                    }
                }
            });

            // ----------------------------------------------------------------
            // 28. Test DRAFT Period Activation and Deactivation
            // ----------------------------------------------------------------
            await RunTestAsync("28. Test DRAFT Period Activation and Deactivation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Deactivate DRAFT period 2
                using (var cmd = new SqlCommand("dbo.SetPayrollPeriodActiveStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                })
                {
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod2Id);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Deactivation failed.");
                    Assert(!Convert.ToBoolean(reader["IsActive"]), "Expected IsActive = false.");
                    Console.WriteLine($"   [Status Toggle] Period {testPeriod2Id} deactivated.");
                }

                // Attempt to OPEN inactive DRAFT period -> Should be rejected
                using (var cmd = new SqlCommand("dbo.ChangePayrollPeriodStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                })
                {
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod2Id);
                    cmd.Parameters.AddWithValue("@NewStatus", "OPEN");
                    cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                    try
                    {
                        await cmd.ExecuteNonQueryAsync();
                        throw new Exception("Expected error 58019 when opening inactive period.");
                    }
                    catch (SqlException ex) when (ex.Number == 58019)
                    {
                        Console.WriteLine("   [Security] Error 58019 caught: Cannot open an inactive period.");
                    }
                }

                // Reactivate period 2
                using (var cmd = new SqlCommand("dbo.SetPayrollPeriodActiveStatus", con)
                {
                    CommandType = CommandType.StoredProcedure
                })
                {
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod2Id);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Reactivation failed.");
                    Assert(Convert.ToBoolean(reader["IsActive"]), "Expected IsActive = true.");
                    Console.WriteLine($"   [Status Toggle] Period {testPeriod2Id} reactivated.");
                }
            });

            // ----------------------------------------------------------------
            // 29. Test Status History Retrieval
            // ----------------------------------------------------------------
            await RunTestAsync("29. Test Status History Retrieval", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetPayrollPeriodStatusHistory", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriod1Id);

                using var reader = await cmd.ExecuteReaderAsync();
                int historyCount = 0;
                while (await reader.ReadAsync())
                {
                    historyCount++;
                }

                // Period 1 went through: DRAFT, OPEN, PROCESSING, REVIEWED, FINALIZED (5 entries)
                Assert(historyCount >= 5, $"Expected at least 5 history records, found {historyCount}.");
                Console.WriteLine($"   [History] Verified {historyCount} status history records for Period ID {testPeriod1Id}");
            });

            // ----------------------------------------------------------------
            // 30. Test Audit Trail Entries for Payroll Periods
            // ----------------------------------------------------------------
            await RunTestAsync("30. Test Audit Trail Entries for Payroll Periods", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM dbo.AuditTrail
                    WHERE TableName = 'GP_PayrollPeriods' AND RecordId = @RecordId;", con);
                cmd.Parameters.AddWithValue("@RecordId", testPeriod1Id.ToString());

                var auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(auditCount >= 5, $"Expected at least 5 audit records for period {testPeriod1Id}, found {auditCount}.");
                Console.WriteLine($"   [Audit] Verified {auditCount} audit records in dbo.AuditTrail.");
            });

            // ----------------------------------------------------------------
            // 31. Test Transaction Rollback Safety (Forced Error)
            // ----------------------------------------------------------------
            await RunTestAsync("31. Test Transaction Rollback Safety on Forced Error", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                try
                {
                    // Attempt an insert with an invalid year to trigger THROW
                    using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollPeriod", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@PeriodCode", "PR-FORCED-FAIL");
                    cmd.Parameters.AddWithValue("@PeriodName", "Forced Fail Period");
                    cmd.Parameters.AddWithValue("@PayrollYear", 1990); // Invalid!
                    cmd.Parameters.AddWithValue("@PayrollMonth", 5);
                    cmd.Parameters.AddWithValue("@StartDate", new DateTime(1990, 5, 1));
                    cmd.Parameters.AddWithValue("@EndDate", new DateTime(1990, 5, 31));
                    cmd.Parameters.AddWithValue("@BSPUserID", "SYSTEM_TEST_RUNNER");

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException)
                {
                    // Expected
                }

                // Confirm @@TRANCOUNT = 0
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT", con))
                {
                    var tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(tc == 0, $"Expected @@TRANCOUNT = 0 after error, found {tc}.");
                    Console.WriteLine("   [Rollback Safety] Verified @@TRANCOUNT = 0 after transaction exception.");
                }
            });

            // ----------------------------------------------------------------
            // 32. Confirm Final @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            await RunTestAsync("32. Confirm @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                var tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0, found {tc}.");
                Console.WriteLine("   [Cleanliness] Verified @@TRANCOUNT = 0 across connection.");
            });

            // ----------------------------------------------------------------
            // 33. Clean up Test Data & Restore Baseline
            // ----------------------------------------------------------------
            await RunTestAsync("33. Clean up Test Data & Restore Baseline", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_PayrollPeriodStatusHistory WHERE PayrollPeriodID IN (@Id1, @Id2);
                    DELETE FROM dbo.GP_PayrollPeriods WHERE PayrollPeriodID IN (@Id1, @Id2);
                    DELETE FROM dbo.AuditTrail WHERE TableName = 'GP_PayrollPeriods' AND RecordId IN (CAST(@Id1 AS NVARCHAR(100)), CAST(@Id2 AS NVARCHAR(100)));", con))
                {
                    cmd.Parameters.AddWithValue("@Id1", testPeriod1Id);
                    cmd.Parameters.AddWithValue("@Id2", testPeriod2Id);
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_PayrollPeriods", con))
                {
                    var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count == initialPeriodCount, $"Expected baseline count {initialPeriodCount}, found {count}.");
                    Console.WriteLine($"   [Cleanup] Baseline restored to {initialPeriodCount} records.");
                }

                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT", con))
                {
                    var tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(tc == 0, $"Expected @@TRANCOUNT = 0 after cleanup, found {tc}.");
                    Console.WriteLine("   [Cleanup] @@TRANCOUNT = 0 verified (no dangling transactions).");
                }
            });

            // ----------------------------------------------------------------
            // 34. Isolated Legacy-Schema Compatibility & Idempotency Test
            // ----------------------------------------------------------------
            await RunTestAsync("34. Isolated Legacy-Schema Compatibility & Idempotency", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                const string legacyTableName = "dbo.GP_PayrollPeriods_LegacyCompatTest";

                // Ensure clean state for test table
                using (var cmd = new SqlCommand($"IF OBJECT_ID(N'{legacyTableName}', N'U') IS NOT NULL DROP TABLE {legacyTableName};", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                try
                {
                    // 1. Create table matching exact Enterprise_22_Tables_Setup.sql legacy schema
                    using (var cmd = new SqlCommand($@"
                        CREATE TABLE {legacyTableName} (
                            [PayrollPeriodID] INT IDENTITY(1,1) PRIMARY KEY,
                            [Year]            INT               NOT NULL,
                            [Month]           INT               NOT NULL,
                            [PeriodName]      VARCHAR(50)       NOT NULL,
                            [StartDate]       DATE              NOT NULL,
                            [EndDate]         DATE              NOT NULL,
                            [Status]          VARCHAR(30)       NOT NULL DEFAULT 'Draft',
                            [ProcessedAt]     DATETIME          NULL,
                            [ProcessedBy]     NVARCHAR(100)     NULL,
                            CONSTRAINT UQ_GP_PayrollPeriod_LegacyCompatTest UNIQUE ([Year], [Month])
                        );", con))
                    {
                        await cmd.ExecuteNonQueryAsync();
                    }

                    // 2. Insert a legacy record using ONLY legacy columns
                    using (var cmd = new SqlCommand($@"
                        INSERT INTO {legacyTableName} ([Year], [Month], [PeriodName], [StartDate], [EndDate], [Status])
                        VALUES (2025, 6, 'June 2025 Legacy Period', '2025-06-01', '2025-06-30', 'Draft');", con))
                    {
                        await cmd.ExecuteNonQueryAsync();
                    }

                    // 3. Run migration / reconciliation logic on this isolated test table
                    async Task RunMigrationOnTestTableAsync()
                    {
                        // 3a. Reconcile columns
                        using (var colCmd = new SqlCommand($@"
                            -- PeriodCode
                            IF COL_LENGTH(N'{legacyTableName}', N'PeriodCode') IS NULL
                                ALTER TABLE {legacyTableName} ADD [PeriodCode] NVARCHAR(50) NULL;

                            -- PayrollYear
                            IF COL_LENGTH(N'{legacyTableName}', N'PayrollYear') IS NULL
                                ALTER TABLE {legacyTableName} ADD [PayrollYear] INT NULL;

                            -- PayrollMonth
                            IF COL_LENGTH(N'{legacyTableName}', N'PayrollMonth') IS NULL
                                ALTER TABLE {legacyTableName} ADD [PayrollMonth] INT NULL;

                            -- PaymentDate
                            IF COL_LENGTH(N'{legacyTableName}', N'PaymentDate') IS NULL
                                ALTER TABLE {legacyTableName} ADD [PaymentDate] DATE NULL;

                            -- PeriodStatus
                            IF COL_LENGTH(N'{legacyTableName}', N'PeriodStatus') IS NULL
                                ALTER TABLE {legacyTableName} ADD [PeriodStatus] NVARCHAR(50) NULL;

                            -- Notes
                            IF COL_LENGTH(N'{legacyTableName}', N'Notes') IS NULL
                                ALTER TABLE {legacyTableName} ADD [Notes] NVARCHAR(500) NULL;

                            -- IsActive
                            IF COL_LENGTH(N'{legacyTableName}', N'IsActive') IS NULL
                                ALTER TABLE {legacyTableName} ADD [IsActive] BIT NOT NULL CONSTRAINT DF_LegacyCompatTest_IsActive DEFAULT 1;

                            -- CreatedDate
                            IF COL_LENGTH(N'{legacyTableName}', N'CreatedDate') IS NULL
                                ALTER TABLE {legacyTableName} ADD [CreatedDate] DATETIME NOT NULL CONSTRAINT DF_LegacyCompatTest_CreatedDate DEFAULT GETDATE();

                            -- Ensure legacy Year and Month are NULLable so modern inserts without Year/Month succeed
                            IF COL_LENGTH(N'{legacyTableName}', N'Year') IS NOT NULL
                                ALTER TABLE {legacyTableName} ALTER COLUMN [Year] INT NULL;

                            IF COL_LENGTH(N'{legacyTableName}', N'Month') IS NOT NULL
                                ALTER TABLE {legacyTableName} ALTER COLUMN [Month] INT NULL;
                        ", con))
                        {
                            await colCmd.ExecuteNonQueryAsync();
                        }

                        // 3b. Bidirectional backfill (separate batch so new columns are recognized by compiler)
                        using (var backfillCmd = new SqlCommand($@"
                            UPDATE {legacyTableName}
                            SET [PayrollYear] = [Year]
                            WHERE [PayrollYear] IS NULL AND [Year] IS NOT NULL;

                            UPDATE {legacyTableName}
                            SET [PayrollMonth] = [Month]
                            WHERE [PayrollMonth] IS NULL AND [Month] IS NOT NULL;

                            UPDATE {legacyTableName}
                            SET [Year] = [PayrollYear]
                            WHERE [Year] IS NULL AND [PayrollYear] IS NOT NULL;

                            UPDATE {legacyTableName}
                            SET [Month] = [PayrollMonth]
                            WHERE [Month] IS NULL AND [PayrollMonth] IS NOT NULL;

                            UPDATE {legacyTableName}
                            SET [PeriodCode] = 'PR-' + CAST([PayrollYear] AS VARCHAR(10)) + '-' + RIGHT('0' + CAST([PayrollMonth] AS VARCHAR(10)), 2)
                            WHERE [PeriodCode] IS NULL OR [PeriodCode] = '';
                        ", con))
                        {
                            await backfillCmd.ExecuteNonQueryAsync();
                        }
                    }

                    await RunMigrationOnTestTableAsync();

                    // 4. Verify existing legacy data was preserved and backfilled
                    using (var verifyCmd = new SqlCommand($@"
                        SELECT [Year], [Month], [PayrollYear], [PayrollMonth], [PeriodCode]
                        FROM {legacyTableName}
                        WHERE [PeriodName] = 'June 2025 Legacy Period';", con))
                    using (var reader = await verifyCmd.ExecuteReaderAsync())
                    {
                        Assert(await reader.ReadAsync(), "Legacy record was lost during reconciliation!");
                        Assert(Convert.ToInt32(reader["Year"]) == 2025, "Legacy Year column corrupted.");
                        Assert(Convert.ToInt32(reader["Month"]) == 6, "Legacy Month column corrupted.");
                        Assert(Convert.ToInt32(reader["PayrollYear"]) == 2025, "PayrollYear not backfilled from legacy Year.");
                        Assert(Convert.ToInt32(reader["PayrollMonth"]) == 6, "PayrollMonth not backfilled from legacy Month.");
                        Assert(reader["PeriodCode"].ToString() == "PR-2025-06", "PeriodCode not generated correctly.");
                    }

                    // 5. Create synchronization trigger on test table
                    using (var trigCmd = new SqlCommand($@"
                        CREATE OR ALTER TRIGGER [dbo].[trg_LegacyCompatTest_SyncYearMonth]
                        ON {legacyTableName}
                        AFTER INSERT, UPDATE
                        AS
                        BEGIN
                            SET NOCOUNT ON;
                            IF TRIGGER_NESTLEVEL() > 1 RETURN;

                            UPDATE p
                            SET p.[Year] = syncValues.[ResolvedYear],
                                p.[PayrollYear] = syncValues.[ResolvedYear],
                                p.[Month] = syncValues.[ResolvedMonth],
                                p.[PayrollMonth] = syncValues.[ResolvedMonth]
                            FROM {legacyTableName} p
                            INNER JOIN inserted i ON p.[PayrollPeriodID] = i.[PayrollPeriodID]
                            LEFT JOIN deleted d ON p.[PayrollPeriodID] = d.[PayrollPeriodID]
                            CROSS APPLY (
                                SELECT
                                    CASE
                                        WHEN d.[PayrollPeriodID] IS NULL THEN COALESCE(i.[PayrollYear], i.[Year])
                                        WHEN ISNULL(i.[PayrollYear], -2147483648) <> ISNULL(d.[PayrollYear], -2147483648)
                                            THEN i.[PayrollYear]
                                        WHEN ISNULL(i.[Year], -2147483648) <> ISNULL(d.[Year], -2147483648)
                                            THEN i.[Year]
                                        ELSE COALESCE(i.[PayrollYear], i.[Year])
                                    END AS [ResolvedYear],
                                    CASE
                                        WHEN d.[PayrollPeriodID] IS NULL THEN COALESCE(i.[PayrollMonth], i.[Month])
                                        WHEN ISNULL(i.[PayrollMonth], -2147483648) <> ISNULL(d.[PayrollMonth], -2147483648)
                                            THEN i.[PayrollMonth]
                                        WHEN ISNULL(i.[Month], -2147483648) <> ISNULL(d.[Month], -2147483648)
                                            THEN i.[Month]
                                        ELSE COALESCE(i.[PayrollMonth], i.[Month])
                                    END AS [ResolvedMonth]
                            ) syncValues
                            WHERE (p.[Year] IS NULL AND p.[PayrollYear] IS NOT NULL)
                               OR (p.[Month] IS NULL AND p.[PayrollMonth] IS NOT NULL)
                               OR (p.[PayrollYear] IS NULL AND p.[Year] IS NOT NULL)
                               OR (p.[PayrollMonth] IS NULL AND p.[Month] IS NOT NULL)
                               OR (p.[Year] <> p.[PayrollYear])
                               OR (p.[Month] <> p.[PayrollMonth]);
                        END;", con))
                    {
                        await trigCmd.ExecuteNonQueryAsync();
                    }

                    // 6. Test insert specifying modern columns (PayrollYear, PayrollMonth) WITHOUT providing legacy Year / Month
                    using (var insertModernCmd = new SqlCommand($@"
                        INSERT INTO {legacyTableName} ([PeriodCode], [PeriodName], [PayrollYear], [PayrollMonth], [StartDate], [EndDate], [Status], [IsActive])
                        VALUES ('PR-2025-07', 'July 2025 Modern Period', 2025, 7, '2025-07-01', '2025-07-31', 'DRAFT', 1);", con))
                    {
                        var rows = await insertModernCmd.ExecuteNonQueryAsync();
                        Assert(rows == 1, "Modern insert failed on legacy-reconciled table!");
                    }

                    // 7. Verify synchronization trigger populated legacy Year and Month
                    using (var verifySyncCmd = new SqlCommand($@"
                        SELECT [Year], [Month], [PayrollYear], [PayrollMonth]
                        FROM {legacyTableName}
                        WHERE [PeriodCode] = 'PR-2025-07';", con))
                    using (var reader = await verifySyncCmd.ExecuteReaderAsync())
                    {
                        Assert(await reader.ReadAsync(), "Modern inserted row not found!");
                        Assert(Convert.ToInt32(reader["Year"]) == 2025, "Trigger failed to sync legacy Year from PayrollYear.");
                        Assert(Convert.ToInt32(reader["Month"]) == 7, "Trigger failed to sync legacy Month from PayrollMonth.");
                    }

                    // 8. Verify reverse synchronization: legacy Year/Month updates modern columns
                    using (var updateLegacyCmd = new SqlCommand($@"
                        UPDATE {legacyTableName}
                        SET [Year] = 2026, [Month] = 8
                        WHERE [PeriodCode] = 'PR-2025-07';", con))
                    {
                        var rows = await updateLegacyCmd.ExecuteNonQueryAsync();
                        Assert(rows == 1, "Legacy Year/Month update did not affect the expected row.");
                    }

                    using (var verifyReverseSyncCmd = new SqlCommand($@"
                        SELECT [Year], [Month], [PayrollYear], [PayrollMonth]
                        FROM {legacyTableName}
                        WHERE [PeriodCode] = 'PR-2025-07';", con))
                    using (var reader = await verifyReverseSyncCmd.ExecuteReaderAsync())
                    {
                        Assert(await reader.ReadAsync(), "Legacy-updated row not found!");
                        Assert(Convert.ToInt32(reader["PayrollYear"]) == 2026, "Trigger failed to sync PayrollYear from legacy Year.");
                        Assert(Convert.ToInt32(reader["PayrollMonth"]) == 8, "Trigger failed to sync PayrollMonth from legacy Month.");
                    }

                    // 9. Test Idempotency: re-running migration logic a second time does not fail or alter data
                    await RunMigrationOnTestTableAsync();

                    using (var countCmd = new SqlCommand($"SELECT COUNT(*) FROM {legacyTableName};", con))
                    {
                        var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                        Assert(count == 2, $"Expected 2 rows after idempotent second migration, found {count}.");
                    }

                    Console.WriteLine("   [Legacy Compat] Verified legacy table migration, preservation, modern insert compatibility, bidirectional sync, and idempotency.");
                }
                finally
                {
                    // Clean up isolated test table and trigger
                    using var cleanCmd = new SqlCommand($@"
                        IF OBJECT_ID(N'[dbo].[trg_LegacyCompatTest_SyncYearMonth]', N'TR') IS NOT NULL
                            DROP TRIGGER [dbo].[trg_LegacyCompatTest_SyncYearMonth];
                        IF OBJECT_ID(N'{legacyTableName}', N'U') IS NOT NULL
                            DROP TABLE {legacyTableName};", con);
                    await cleanCmd.ExecuteNonQueryAsync();
                    Console.WriteLine("   [Legacy Compat] Cleaned up isolated test objects successfully.");
                }
            });
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"CRITICAL HARNESS FAILURE: {ex.Message}");
            Console.WriteLine($"\n[CRITICAL FAILURE] {ex}");
        }

        Console.WriteLine("\n==================================================================");
        Console.WriteLine($"Payroll Period Verification Complete: {_passedCount} PASSED, {_failedCount} FAILED");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($"  - {f}");
            }
        }

        return _failedCount == 0 ? 0 : 1;
    }
}

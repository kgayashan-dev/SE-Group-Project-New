using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Work Shift Management.
/// Deploys WorkShift_Table_Setup.sql and WorkShift_StoredProcedures.sql, verifies idempotency,
/// checks constraints, runs end-to-end CRUD, tests overnight calculations, and validates audit trails.
/// </summary>
public static class WorkShiftDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Work Shift Management SQL Deployment & End-to-End Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        int initialShiftCount = 0;
        int? adminRoleId = null;

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Live Database Metadata & Version
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect Live Database Metadata & Version", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT
                        DB_NAME() AS DatabaseName,
                        @@SERVERNAME AS ServerName,
                        @@VERSION AS SqlServerVersion;", con);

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
            // 2. Baseline Non-sensitive Count
            // ----------------------------------------------------------------
            await RunTestAsync("2. Check Baseline Existing Counts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    IF OBJECT_ID(N'dbo.GP_WorkShifts', N'U') IS NOT NULL
                        SELECT COUNT(*) FROM dbo.GP_WorkShifts;
                    ELSE
                        SELECT 0;", con);

                initialShiftCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Console.WriteLine($"   [Baseline] Existing WorkShifts Count = {initialShiftCount}");
            });

            // ----------------------------------------------------------------
            // 3. Deploy WorkShift_Table_Setup.sql
            // ----------------------------------------------------------------
            var baseDir = AppContext.BaseDirectory;
            var sqlDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "SQL"));
            if (!Directory.Exists(sqlDir))
            {
                sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "SQL"));
            }

            var tableSetupPath = Path.Combine(sqlDir, "WorkShift_Table_Setup.sql");
            var spPath = Path.Combine(sqlDir, "WorkShift_StoredProcedures.sql");

            await RunTestAsync("3. Deploy WorkShift_Table_Setup.sql", async () =>
            {
                Assert(File.Exists(tableSetupPath), $"WorkShift_Table_Setup.sql not found at {tableSetupPath}");
                var script = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Deploy] WorkShift_Table_Setup.sql executed successfully.");
            });

            // ----------------------------------------------------------------
            // 4. Deploy WorkShift_StoredProcedures.sql
            // ----------------------------------------------------------------
            await RunTestAsync("4. Deploy WorkShift_StoredProcedures.sql", async () =>
            {
                Assert(File.Exists(spPath), $"WorkShift_StoredProcedures.sql not found at {spPath}");
                var script = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Deploy] WorkShift_StoredProcedures.sql executed successfully.");
            });

            // ----------------------------------------------------------------
            // 5. Test Idempotency (Rerun both scripts)
            // ----------------------------------------------------------------
            await RunTestAsync("5. Idempotent Rerun (Second Execution)", async () =>
            {
                var tableScript = await File.ReadAllTextAsync(tableSetupPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, tableScript);

                var spScript = await File.ReadAllTextAsync(spPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, spScript);
                Console.WriteLine("   [Deploy] Both scripts executed a second time without error.");
            });

            // ----------------------------------------------------------------
            // 6. Verify Table Structure, Indexes, and Access List
            // ----------------------------------------------------------------
            await RunTestAsync("6. Verify Table Schema, Indexes, and AccessID 4006", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Check Table
                using (var cmd = new SqlCommand("SELECT OBJECT_ID(N'dbo.GP_WorkShifts', N'U')", con))
                {
                    var objId = await cmd.ExecuteScalarAsync();
                    Assert(objId != null && objId != DBNull.Value, "dbo.GP_WorkShifts table does not exist.");
                }

                // Check Columns
                var expectedCols = new[]
                {
                    "ShiftID", "ShiftCode", "ShiftName", "Description", "StartTime", "EndTime",
                    "BreakDurationMinutes", "LateGraceMinutes", "EarlyDepartureGraceMinutes",
                    "MinimumFullDayMinutes", "MinimumHalfDayMinutes", "IsOvernightShift",
                    "IsMonday", "IsTuesday", "IsWednesday", "IsThursday", "IsFriday", "IsSaturday", "IsSunday",
                    "IsActive", "CreatedDate", "CreatedBy", "UpdatedDate", "UpdatedBy"
                };

                foreach (var col in expectedCols)
                {
                    using var cmd = new SqlCommand($"SELECT COL_LENGTH(N'dbo.GP_WorkShifts', N'{col}')", con);
                    var len = await cmd.ExecuteScalarAsync();
                    Assert(len != null && len != DBNull.Value, $"Column '{col}' is missing in dbo.GP_WorkShifts.");
                }

                // Check Indexes
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.indexes
                    WHERE object_id = OBJECT_ID(N'dbo.GP_WorkShifts')
                      AND name IN (N'IX_GP_WorkShifts_Times', N'UQ_GP_WorkShifts_Code');", con))
                {
                    var indexCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(indexCount >= 2, $"Expected at least 2 indexes on GP_WorkShifts, found {indexCount}.");
                }

                // Check AccessID 4006
                using (var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 4006", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "AccessID 4006 is not registered in dbo.GP_AccessList.");
                    var navUrl = reader["NavigationURL"]?.ToString();
                    Assert(navUrl == "/main/hr/work-shifts", $"Unexpected NavigationURL: {navUrl}");
                    Console.WriteLine($"   [Security] AccessID 4006 found: {reader["FunctionName"]} -> {navUrl}");
                }

                // Dynamically resolve Administrator Role strictly through trusted role metadata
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

                if (!adminRoleId.HasValue)
                    throw new InvalidOperationException("No administrator role ('System Administrator' or 'Administrator') found in dbo.GP_UserRoles.");

                int resolvedAdminRoleId = adminRoleId.Value;

                // Check RoleWiseMenuAccess grant for Admin Role
                using (var cmd = new SqlCommand("SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID = 4006 AND IsActive = 1", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", resolvedAdminRoleId);
                    var exists = await cmd.ExecuteScalarAsync();
                    Assert(exists != null && exists != DBNull.Value, $"RoleID {resolvedAdminRoleId} is not granted AccessID 4006.");
                    Console.WriteLine($"   [Security] Verified AccessID 4006 granted to dynamically resolved Administrator RoleID: {resolvedAdminRoleId}");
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
                    { "dbo.InsertOrUpdateWorkShift", 23 },
                    { "dbo.GetWorkShiftList", 3 },
                    { "dbo.GetWorkShiftById", 1 },
                    { "dbo.UpdateWorkShiftStatus", 4 },
                    { "dbo.GetActiveWorkShiftLookup", 1 }
                };

                foreach (var kvp in spList)
                {
                    using var cmd = new SqlCommand(@"
                        SELECT COUNT(*)
                        FROM sys.parameters
                        WHERE object_id = OBJECT_ID(@SpName);", con);
                    cmd.Parameters.AddWithValue("@SpName", kvp.Key);
                    var paramCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(paramCount == kvp.Value, $"Procedure {kvp.Key} has {paramCount} parameters; expected {kvp.Value}.");
                    Console.WriteLine($"   [SQL Contract] Verified {kvp.Key}: {paramCount} parameters match controller");
                }
            });

            // ----------------------------------------------------------------
            // 8. Test Database-Driven Authorization (dbo.AccessValidate) Safely
            // ----------------------------------------------------------------
            await RunTestAsync("8. Test Database-Driven Authorization & User Override", async () =>
            {
                if (!adminRoleId.HasValue)
                    throw new InvalidOperationException("Admin RoleID was not resolved; cannot perform authorization test.");

                int resolvedAdminRoleId = adminRoleId.Value;

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Find a user belonging to Admin Role
                string testAdminUser = "";
                using (var cmd = new SqlCommand(@"
                    SELECT TOP 1 ru.[UserID]
                    FROM [dbo].[GP_RoleWiseUsers] ru
                    WHERE ru.[RoleID] = @AdminRoleID AND ru.[IsActive] = 1;", con))
                {
                    cmd.Parameters.AddWithValue("@AdminRoleID", resolvedAdminRoleId);
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                        testAdminUser = val.ToString() ?? "";
                }

                Assert(!string.IsNullOrWhiteSpace(testAdminUser), $"No active user found assigned to Administrator role {resolvedAdminRoleId}.");

                // Capture pre-test state of the selected user's AccessID 4006 assignment
                bool preTestHadUserSpecific = false;
                bool preTestUserSpecificIsActive = false;
                using (var cmd = new SqlCommand(@"
                    SELECT [IsActive]
                    FROM [dbo].[GP_UserSpecificAccess]
                    WHERE [LoginID] = @LoginID AND [AccessID] = 4006;", con))
                {
                    cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                    {
                        preTestHadUserSpecific = true;
                        preTestUserSpecificIsActive = Convert.ToBoolean(val);
                    }
                }

                // Run temporary override assertions inside an explicit SQL transaction rolled back on completion
                using (var tran = con.BeginTransaction("SafeAuthTestTran"))
                {
                    try
                    {
                        // 8a. Role-granted user receives AccessID 4006
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "4006");
                            using var reader = await cmd.ExecuteReaderAsync();
                            Assert(await reader.ReadAsync(), $"AccessValidate returned no rows for role-granted admin user '{testAdminUser}'.");
                            var hasAccess = Convert.ToBoolean(reader["HasAccess"]);
                            Assert(hasAccess, $"Role-granted admin user '{testAdminUser}' was denied access to AccessID 4006.");
                            Console.WriteLine($"   [RBAC Safe] Role-granted user '{testAdminUser}' granted access (HasAccess = 1).");
                        }

                        // 8b. Inactive user-specific override test: explicitly revoke 4006 inside transaction
                        using (var cmd = new SqlCommand("DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = 4006;", con, tran))
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        using (var cmd = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                            VALUES (@LoginID, 4006, 0, 'AUTOTEST_SAFE', GETDATE());", con, tran))
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        // Re-test AccessValidate: inactive override denies access
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "4006");
                            using var reader = await cmd.ExecuteReaderAsync();
                            bool hasRow = await reader.ReadAsync();
                            bool hasAccess = hasRow && Convert.ToBoolean(reader["HasAccess"]);
                            Assert(!hasAccess, "Inactive user-specific override failed to deny access in AccessValidate.");
                            Console.WriteLine("   [RBAC Safe] Inactive user-specific override verified: denies access (Access Denied).");
                        }

                        // 8c. Active user-specific grant test: verify active user-specific grant works according to existing authorization design
                        string nonRoleUser = "TEMP_TEST_NON_ROLE_USER_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                        using (var cmd = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                            VALUES (@LoginID, 4006, 1, 'AUTOTEST_SAFE', GETDATE());", con, tran))
                        {
                            cmd.Parameters.AddWithValue("@LoginID", nonRoleUser);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", nonRoleUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "4006");
                            using var reader = await cmd.ExecuteReaderAsync();
                            Assert(await reader.ReadAsync(), $"AccessValidate returned no rows for active user-specific grant on '{nonRoleUser}'.");
                            var hasAccess = Convert.ToBoolean(reader["HasAccess"]);
                            Assert(hasAccess, "Active user-specific grant failed to allow access.");
                            Console.WriteLine($"   [RBAC Safe] Active user-specific grant verified: '{nonRoleUser}' granted access (HasAccess = 1).");
                        }

                        // 8d. Unprivileged or nonexistent user is denied
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", "NON_EXISTENT_UNPRIVILEGED_USER_9999");
                            cmd.Parameters.AddWithValue("@AccessIDList", "4006");
                            using var reader = await cmd.ExecuteReaderAsync();
                            bool hasRow = await reader.ReadAsync();
                            bool hasAccess = hasRow && Convert.ToBoolean(reader["HasAccess"]);
                            Assert(!hasAccess, "Unprivileged nonexistent user was unexpectedly granted AccessID 4006.");
                            Console.WriteLine("   [RBAC Safe] Unprivileged/non-existent user correctly denied AccessID 4006 (HasAccess = 0).");
                        }
                    }
                    finally
                    {
                        // Always roll back the transaction
                        await tran.RollbackAsync();
                        Console.WriteLine("   [RBAC Safe] Successfully rolled back authorization test transaction.");
                    }
                }

                // 8e. Post-test assertions: confirm no test records leak and original state is intact
                using (var cmd = new SqlCommand(@"
                    SELECT [IsActive]
                    FROM [dbo].[GP_UserSpecificAccess]
                    WHERE [LoginID] = @LoginID AND [AccessID] = 4006;", con))
                {
                    cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                    var val = await cmd.ExecuteScalarAsync();
                    if (preTestHadUserSpecific)
                    {
                        Assert(val != null && val != DBNull.Value && Convert.ToBoolean(val) == preTestUserSpecificIsActive,
                            $"Pre-test user-specific access state for '{testAdminUser}' was not preserved.");
                    }
                    else
                    {
                        Assert(val == null || val == DBNull.Value,
                            $"Temporary user-specific access record leaked for '{testAdminUser}' after rollback.");
                    }
                }

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_UserSpecificAccess] WHERE [AddedBy] = 'AUTOTEST_SAFE';", con))
                {
                    int leakedCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(leakedCount == 0, $"Expected 0 AUTOTEST_SAFE records in GP_UserSpecificAccess after rollback, found {leakedCount}.");
                }

                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    int trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(trancount == 0, $"Expected @@TRANCOUNT = 0 after authorization test, found {trancount}.");
                    Console.WriteLine("   [RBAC Safe] Verified @@TRANCOUNT = 0 and real administrator permissions completely unaltered.");
                }
            });

            // ----------------------------------------------------------------
            // 9. Test Daytime Shift Insert & Calculations
            // ----------------------------------------------------------------
            int dayShiftId = 0;
            await RunTestAsync("9. Test Insert Daytime Work Shift (8:30 - 17:00, 60m break)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con)
                {
                    CommandType = CommandType.StoredProcedure
                };

                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_DAY");
                cmd.Parameters.AddWithValue("@ShiftName", "Test Day Shift");
                cmd.Parameters.AddWithValue("@Description", "Automated test day shift");
                cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("08:30:00"));
                cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("17:00:00"));
                cmd.Parameters.AddWithValue("@BreakDurationMinutes", 60);
                cmd.Parameters.AddWithValue("@LateGraceMinutes", 15);
                cmd.Parameters.AddWithValue("@EarlyDepartureGraceMinutes", 10);
                cmd.Parameters.AddWithValue("@IsOvernightShift", false);
                cmd.Parameters.AddWithValue("@IsMonday", true);
                cmd.Parameters.AddWithValue("@IsTuesday", true);
                cmd.Parameters.AddWithValue("@IsWednesday", true);
                cmd.Parameters.AddWithValue("@IsThursday", true);
                cmd.Parameters.AddWithValue("@IsFriday", true);
                cmd.Parameters.AddWithValue("@IsSaturday", false);
                cmd.Parameters.AddWithValue("@IsSunday", false);
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdateWorkShift returned no rows.");
                dayShiftId = Convert.ToInt32(reader["ShiftID"]);
                Assert(dayShiftId > 0, "ShiftID must be positive.");
                Assert(reader["ShiftCode"]?.ToString() == "WS_TEST_DAY", "ShiftCode mismatch.");
                Assert(reader["Message"]?.ToString() == "Work shift created successfully.", "Unexpected return message.");
                Console.WriteLine($"   [CRUD] Inserted Day Shift: ID = {dayShiftId}");
            });

            // ----------------------------------------------------------------
            // 10. Test Overnight Shift Insert (22:00 - 06:00, 45m break)
            // ----------------------------------------------------------------
            int nightShiftId = 0;
            await RunTestAsync("10. Test Insert Overnight Work Shift (22:00 - 06:00, 45m break)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con)
                {
                    CommandType = CommandType.StoredProcedure
                };

                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_NIGHT");
                cmd.Parameters.AddWithValue("@ShiftName", "Test Overnight Shift");
                cmd.Parameters.AddWithValue("@Description", "Automated test overnight shift across midnight");
                cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("22:00:00"));
                cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("06:00:00"));
                cmd.Parameters.AddWithValue("@BreakDurationMinutes", 45);
                cmd.Parameters.AddWithValue("@LateGraceMinutes", 15);
                cmd.Parameters.AddWithValue("@EarlyDepartureGraceMinutes", 15);
                cmd.Parameters.AddWithValue("@IsOvernightShift", true);
                cmd.Parameters.AddWithValue("@IsMonday", true);
                cmd.Parameters.AddWithValue("@IsTuesday", true);
                cmd.Parameters.AddWithValue("@IsWednesday", true);
                cmd.Parameters.AddWithValue("@IsThursday", true);
                cmd.Parameters.AddWithValue("@IsFriday", true);
                cmd.Parameters.AddWithValue("@IsSaturday", true);
                cmd.Parameters.AddWithValue("@IsSunday", false);
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "InsertOrUpdateWorkShift overnight returned no rows.");
                nightShiftId = Convert.ToInt32(reader["ShiftID"]);
                Assert(nightShiftId > 0, "ShiftID must be positive.");
                Assert(reader["ShiftCode"]?.ToString() == "WS_TEST_NIGHT", "ShiftCode mismatch.");
                Console.WriteLine($"   [CRUD] Inserted Overnight Shift: ID = {nightShiftId}");
            });

            // ----------------------------------------------------------------
            // 11. Test Comprehensive Validation Rejections
            // ----------------------------------------------------------------
            await RunTestAsync("11. Test Validation Rejections (times, breaks, days, codes, minimums)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 11a. Day shift where EndTime <= StartTime without overnight flag
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_INV1");
                    cmd.Parameters.AddWithValue("@ShiftName", "Invalid Shift 1");
                    cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("17:00:00"));
                    cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("08:00:00"));
                    cmd.Parameters.AddWithValue("@IsOvernightShift", false);
                    cmd.Parameters.AddWithValue("@IsMonday", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Expected error 55006 for daytime shift with EndTime <= StartTime.");
                }
                catch (SqlException ex) when (ex.Number == 55006)
                {
                    Console.WriteLine("   [Validation OK] Error 55006 caught: EndTime <= StartTime requires overnight flag.");
                }

                // 11b. BreakDuration >= ShiftDuration
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_INV2");
                    cmd.Parameters.AddWithValue("@ShiftName", "Invalid Shift 2");
                    cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("09:00:00"));
                    cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("10:00:00")); // 60 mins
                    cmd.Parameters.AddWithValue("@BreakDurationMinutes", 60); // Break = 60 mins
                    cmd.Parameters.AddWithValue("@IsOvernightShift", false);
                    cmd.Parameters.AddWithValue("@IsMonday", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Expected error 55008 for break >= shift duration.");
                }
                catch (SqlException ex) when (ex.Number == 55008)
                {
                    Console.WriteLine("   [Validation OK] Error 55008 caught: Break duration cannot exceed shift duration.");
                }

                // 11c. No working days selected
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_INV3");
                    cmd.Parameters.AddWithValue("@ShiftName", "Invalid Shift 3");
                    cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("09:00:00"));
                    cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("17:00:00"));
                    cmd.Parameters.AddWithValue("@IsMonday", false);
                    cmd.Parameters.AddWithValue("@IsTuesday", false);
                    cmd.Parameters.AddWithValue("@IsWednesday", false);
                    cmd.Parameters.AddWithValue("@IsThursday", false);
                    cmd.Parameters.AddWithValue("@IsFriday", false);
                    cmd.Parameters.AddWithValue("@IsSaturday", false);
                    cmd.Parameters.AddWithValue("@IsSunday", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Expected error 55011 for no working days.");
                }
                catch (SqlException ex) when (ex.Number == 55011)
                {
                    Console.WriteLine("   [Validation OK] Error 55011 caught: At least one working day must be selected.");
                }

                // 11d. Duplicate ShiftCode on insert
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_DAY"); // duplicate
                    cmd.Parameters.AddWithValue("@ShiftName", "Duplicate Day Shift");
                    cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("08:30:00"));
                    cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("17:00:00"));
                    cmd.Parameters.AddWithValue("@IsMonday", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Expected error 55013 for duplicate shift code.");
                }
                catch (SqlException ex) when (ex.Number == 55013)
                {
                    Console.WriteLine("   [Validation OK] Error 55013 caught: Duplicate active shift code rejected.");
                }

                // 11e. Negative durations
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_NEG");
                    cmd.Parameters.AddWithValue("@ShiftName", "Negative Break Shift");
                    cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("08:30:00"));
                    cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("17:00:00"));
                    cmd.Parameters.AddWithValue("@BreakDurationMinutes", -10);
                    cmd.Parameters.AddWithValue("@IsMonday", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Expected error 55005 for negative break duration.");
                }
                catch (SqlException ex) when (ex.Number == 55005)
                {
                    Console.WriteLine("   [Validation OK] Error 55005 caught: Negative break duration rejected.");
                }

                // 11f. Minimum full day > scheduled net duration
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_EXCEED");
                    cmd.Parameters.AddWithValue("@ShiftName", "Exceeding Threshold Shift");
                    cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("09:00:00"));
                    cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("17:00:00")); // 480m net
                    cmd.Parameters.AddWithValue("@MinimumFullDayMinutes", 999);
                    cmd.Parameters.AddWithValue("@IsMonday", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Expected error 55009 for MinimumFullDay > Net.");
                }
                catch (SqlException ex) when (ex.Number == 55009)
                {
                    Console.WriteLine("   [Validation OK] Error 55009 caught: Minimum full day cannot exceed net duration.");
                }
            });

            // ----------------------------------------------------------------
            // 12. Test Update Work Shift
            // ----------------------------------------------------------------
            await RunTestAsync("12. Test Update Work Shift Details", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateWorkShift", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@ShiftID", dayShiftId);
                cmd.Parameters.AddWithValue("@ShiftCode", "WS_TEST_DAY");
                cmd.Parameters.AddWithValue("@ShiftName", "Updated Day Shift Name");
                cmd.Parameters.AddWithValue("@Description", "Updated description for test");
                cmd.Parameters.AddWithValue("@StartTime", TimeSpan.Parse("08:00:00"));
                cmd.Parameters.AddWithValue("@EndTime", TimeSpan.Parse("16:30:00"));
                cmd.Parameters.AddWithValue("@BreakDurationMinutes", 45);
                cmd.Parameters.AddWithValue("@LateGraceMinutes", 20);
                cmd.Parameters.AddWithValue("@EarlyDepartureGraceMinutes", 15);
                cmd.Parameters.AddWithValue("@IsOvernightShift", false);
                cmd.Parameters.AddWithValue("@IsMonday", true);
                cmd.Parameters.AddWithValue("@IsTuesday", true);
                cmd.Parameters.AddWithValue("@IsWednesday", true);
                cmd.Parameters.AddWithValue("@IsThursday", true);
                cmd.Parameters.AddWithValue("@IsFriday", true);
                cmd.Parameters.AddWithValue("@IsSaturday", false);
                cmd.Parameters.AddWithValue("@IsSunday", false);
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Update returned no rows.");
                Assert(reader["ShiftName"]?.ToString() == "Updated Day Shift Name", "ShiftName was not updated.");
                Assert(reader["Message"]?.ToString() == "Work shift updated successfully.", "Unexpected return message.");
                Console.WriteLine("   [CRUD] Updated Day Shift successfully.");
            });

            // ----------------------------------------------------------------
            // 13. Test GetWorkShiftById & GetWorkShiftList
            // ----------------------------------------------------------------
            await RunTestAsync("13. Test GetWorkShiftById & GetWorkShiftList with summary calculations", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 13a. By ID
                using (var cmd = new SqlCommand("dbo.GetWorkShiftById", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@ShiftID", dayShiftId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "GetWorkShiftById returned no rows.");
                    Assert(reader["ShiftCode"]?.ToString() == "WS_TEST_DAY", "Code mismatch.");
                    var netMinutes = Convert.ToInt32(reader["NetWorkMinutes"]);
                    // 08:00 to 16:30 = 8.5h = 510m. Net = 510 - 45 = 465m.
                    Assert(netMinutes == 465, $"Expected NetWorkMinutes = 465, got {netMinutes}");
                    var daysSummary = reader["WorkingDaysSummary"]?.ToString() ?? "";
                    Assert(daysSummary.Contains("Mon") && daysSummary.Contains("Fri"), $"WorkingDaysSummary mismatch: {daysSummary}");
                    Console.WriteLine($"   [Query] Shift {dayShiftId}: Net = {netMinutes} mins, Days = '{daysSummary}'");
                }

                // 13b. List with search text
                using (var cmd = new SqlCommand("dbo.GetWorkShiftList", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@SearchText", "WS_TEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    int count = 0;
                    while (await reader.ReadAsync())
                        count++;
                    Assert(count >= 2, $"Expected at least 2 test shifts returned, got {count}");
                    Console.WriteLine($"   [Query] GetWorkShiftList found {count} matching test shifts.");
                }
            });

            // ----------------------------------------------------------------
            // 14. Test Status Toggle & Deactivation/Activation Conflict Prevention
            // ----------------------------------------------------------------
            await RunTestAsync("14. Test Status Toggle & Re-activation Uniqueness", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Deactivate day shift
                using (var cmd = new SqlCommand("dbo.UpdateWorkShiftStatus", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@ShiftID", dayShiftId);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "UpdateWorkShiftStatus returned no rows.");
                    Assert(Convert.ToBoolean(reader["IsActive"]) == false, "Shift status was not set to false.");
                    Console.WriteLine($"   [Status] Shift {dayShiftId} successfully deactivated.");
                }

                // Reactivate day shift
                using (var cmd = new SqlCommand("dbo.UpdateWorkShiftStatus", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@ShiftID", dayShiftId);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST_USER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "UpdateWorkShiftStatus returned no rows.");
                    Assert(Convert.ToBoolean(reader["IsActive"]) == true, "Shift status was not reactivated.");
                    Console.WriteLine($"   [Status] Shift {dayShiftId} successfully reactivated.");
                }
            });

            // ----------------------------------------------------------------
            // 15. Test GetActiveWorkShiftLookup
            // ----------------------------------------------------------------
            await RunTestAsync("15. Test GetActiveWorkShiftLookup", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetActiveWorkShiftLookup", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@SearchText", "WS_TEST");
                using var reader = await cmd.ExecuteReaderAsync();
                int lookupCount = 0;
                while (await reader.ReadAsync())
                    lookupCount++;

                Assert(lookupCount >= 2, $"Expected at least 2 active test shifts in lookup, got {lookupCount}");
                Console.WriteLine($"   [Lookup] GetActiveWorkShiftLookup returned {lookupCount} active records.");
                reader.Close();

                using var allCmd = new SqlCommand("dbo.GetActiveWorkShiftLookup", con) { CommandType = CommandType.StoredProcedure };
                allCmd.Parameters.AddWithValue("@SearchText", DBNull.Value);
                using var allReader = await allCmd.ExecuteReaderAsync();
                var payloadList = new List<object>();
                int totalActive = 0;
                while (await allReader.ReadAsync())
                {
                    totalActive++;
                    var id = allReader["ShiftID"] != DBNull.Value ? Convert.ToInt32(allReader["ShiftID"]) : 0;
                    var code = allReader["ShiftCode"]?.ToString() ?? "";
                    var name = allReader["ShiftName"]?.ToString() ?? "";
                    var start = allReader["StartTimeFormatted"]?.ToString() ?? "";
                    var end = allReader["EndTimeFormatted"]?.ToString() ?? "";
                    var isOvernight = allReader["IsOvernightShift"] != DBNull.Value && Convert.ToBoolean(allReader["IsOvernightShift"]);
                    var isActive = allReader["IsActive"] == DBNull.Value || Convert.ToBoolean(allReader["IsActive"]);
                    var workingDays = allReader["WorkingDaysSummary"] != DBNull.Value ? allReader["WorkingDaysSummary"]?.ToString() : null;
                    var breakMins = allReader["BreakDurationMinutes"] != DBNull.Value ? Convert.ToInt32(allReader["BreakDurationMinutes"]) : 0;
                    payloadList.Add(new
                    {
                        value = id.ToString(),
                        label = $"{code} – {name}",
                        description = $"{start} - {end}" + (isOvernight ? " (Overnight)" : ""),
                        isActive,
                        shiftID = id,
                        shiftCode = code,
                        shiftName = name,
                        startTimeFormatted = start,
                        endTimeFormatted = end,
                        isOvernightShift = isOvernight,
                        workingDaysSummary = workingDays,
                        breakDurationMinutes = breakMins
                    });
                    Console.WriteLine($"   [Active Shift] ID={id}, Code={code}, Name={name}, Hours={start}-{end}, Days={workingDays}");
                }
                Assert(totalActive >= 1, $"Expected at least 1 active shift in GetActiveWorkShiftLookup(NULL), got {totalActive}");
                var json = System.Text.Json.JsonSerializer.Serialize(
                    new { success = true, data = payloadList },
                    new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }
                );
                Assert(json.Contains("\"shiftID\""), "Serialized lookup JSON must contain canonical shiftID property.");
            });

            // ----------------------------------------------------------------
            // 15b. Live HTTP GetActiveWorkShiftLookup against running backend (port 5038)
            // ----------------------------------------------------------------
            await RunTestAsync("15b. Live HTTP GetActiveWorkShiftLookup against running backend", async () =>
            {
                using var probeClient = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false })
                {
                    Timeout = TimeSpan.FromSeconds(5)
                };
                bool serverUp = false;
                try
                {
                    var probeRes = await probeClient.GetAsync("http://127.0.0.1:5038/api/WorkShift/GetActiveWorkShiftLookup");
                    serverUp = true;
                    Assert(probeRes.StatusCode == System.Net.HttpStatusCode.Unauthorized, $"Expected 401 when unauthenticated, got {(int)probeRes.StatusCode}");
                }
                catch
                {
                    Console.WriteLine("   [Live HTTP] Backend port 5038 not listening; skipping live HTTP call.");
                }

                if (!serverUp) return;

                var tempLoginId = "WS_HTTP_VERIFY_01";
                var tempUserName = "WsHttpVerify01";
                var tempPassword = "VerifyShift!2026";
                var tempHash = backend.HelperClasses.CryptoHelper.PasswordHash(tempPassword, 3);

                using (var con = new SqlConnection(connectionString))
                {
                    await con.OpenAsync();
                    using (var cmd = new SqlCommand(@"
                        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID)
                        BEGIN
                            INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [FullName], [PasswordHash], [IsActive], [isPwdChanged], [FailedLoginAttemptCount], [IsLockedOut], [SecurityStamp])
                            VALUES (@LoginID, @UserName, 'WS HTTP Verify', @Hash, 1, 1, 0, 0, NEWID());
                        END
                        ELSE
                        BEGIN
                            UPDATE [dbo].[GP_Users] SET [UserName] = @UserName, [PasswordHash] = @Hash, [IsActive] = 1, [IsLockedOut] = 0, [FailedLoginAttemptCount] = 0 WHERE [LoginID] = @LoginID;
                        END
                        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = 6003)
                        BEGIN
                            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive]) VALUES (@LoginID, 6003, 1);
                        END
                        ELSE
                        BEGIN
                            UPDATE [dbo].[GP_UserSpecificAccess] SET [IsActive] = 1 WHERE [LoginID] = @LoginID AND [AccessID] = 6003;
                        END", con))
                    {
                        cmd.Parameters.AddWithValue("@LoginID", tempLoginId);
                        cmd.Parameters.AddWithValue("@UserName", tempUserName);
                        cmd.Parameters.AddWithValue("@Hash", tempHash);
                        await cmd.ExecuteNonQueryAsync();
                    }
                }

                try
                {
                    var cookies = new System.Net.CookieContainer();
                    using var handler = new System.Net.Http.HttpClientHandler { UseProxy = false, CookieContainer = cookies };
                    using var client = new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:5038") };

                    var loginPayload = System.Text.Json.JsonSerializer.Serialize(new { username = tempUserName, password = tempPassword });
                    var loginRes = await client.PostAsync("/api/Auth/login", new System.Net.Http.StringContent(loginPayload, System.Text.Encoding.UTF8, "application/json"));
                    var loginBody = await loginRes.Content.ReadAsStringAsync();
                    Assert(loginRes.IsSuccessStatusCode, $"Login failed with {(int)loginRes.StatusCode}: {loginBody}");

                    var lookupRes = await client.GetAsync("/api/WorkShift/GetActiveWorkShiftLookup");
                    var lookupBody = await lookupRes.Content.ReadAsStringAsync();
                    Assert(lookupRes.StatusCode == System.Net.HttpStatusCode.OK, $"Expected HTTP 200 from GetActiveWorkShiftLookup, got {(int)lookupRes.StatusCode}: {lookupBody}");

                    using var doc = System.Text.Json.JsonDocument.Parse(lookupBody);
                    Assert(doc.RootElement.TryGetProperty("success", out var succ) && succ.GetBoolean(), "Expected success=true in lookup response.");
                    Assert(doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == System.Text.Json.JsonValueKind.Array, "Expected data array in lookup response.");
                    Assert(dataArr.GetArrayLength() >= 1, "Expected at least 1 active shift from live HTTP lookup.");
                    var first = dataArr[0];
                    Assert(first.TryGetProperty("shiftID", out _), "Expected canonical shiftID property in live HTTP response.");
                    Assert(!first.TryGetProperty("shiftId", out _), "Duplicate shiftId property must not be present.");
                    Console.WriteLine($"   [Live HTTP 200] GetActiveWorkShiftLookup returned {dataArr.GetArrayLength()} active shifts cleanly.");
                }
                finally
                {
                    using var con = new SqlConnection(connectionString);
                    await con.OpenAsync();
                    using var cleanupCmd = new SqlCommand(@"
                        DELETE FROM [dbo].[GP_UserSessions] WHERE [LoginID] = @LoginID;
                        DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID;
                        DELETE FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID;", con);
                    cleanupCmd.Parameters.AddWithValue("@LoginID", tempLoginId);
                    await cleanupCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 16. Verify Audit Trail Entries
            // ----------------------------------------------------------------
            await RunTestAsync("16. Verify Audit Trail Entries for Work Shifts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM dbo.AuditTrail 
                    WHERE TableName = 'GP_WorkShifts'
                      AND RecordId IN (@DayId, @NightId);", con);

                cmd.Parameters.AddWithValue("@DayId", dayShiftId.ToString());
                cmd.Parameters.AddWithValue("@NightId", nightShiftId.ToString());

                int auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(auditCount >= 3, $"Expected at least 3 audit records (2 inserts, 1 update/toggle), got {auditCount}");
                Console.WriteLine($"   [Audit] Verified {auditCount} audit trail entries in dbo.AuditTrail for test shifts.");
            });

            // ----------------------------------------------------------------
            // 17. Clean up test records & Restore Baseline
            // ----------------------------------------------------------------
            await RunTestAsync("17. Clean up Test Data & Restore Baseline", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean audit trails
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.AuditTrail 
                    WHERE TableName = 'GP_WorkShifts' 
                      AND RecordId IN (@DayId, @NightId);", con))
                {
                    cmd.Parameters.AddWithValue("@DayId", dayShiftId.ToString());
                    cmd.Parameters.AddWithValue("@NightId", nightShiftId.ToString());
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean work shifts
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_WorkShifts 
                    WHERE ShiftCode LIKE 'WS_TEST%';", con))
                {
                    int deleted = await cmd.ExecuteNonQueryAsync();
                    Console.WriteLine($"   [Cleanup] Removed {deleted} test work shifts.");
                }

                // Verify baseline count restored
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_WorkShifts;", con))
                {
                    int currentCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(currentCount == initialShiftCount, $"Expected count {initialShiftCount}, but found {currentCount}.");
                    Console.WriteLine($"   [Cleanup] Baseline restored to {currentCount} records.");
                }

                // Verify no open transactions
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    int trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(trancount == 0, $"Expected @@TRANCOUNT = 0, but found {trancount}.");
                    Console.WriteLine("   [Cleanup] @@TRANCOUNT = 0 verified (no dangling transactions).");
                }
            });
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"Unhandled Runner Exception: {ex.Message}");
            Console.WriteLine($"   [FATAL] {ex}");
        }

        Console.WriteLine();
        Console.WriteLine("==================================================================");
        Console.WriteLine($"Work Shift Deployment & Verification Complete: {_passedCount} PASSED, {_failedCount} FAILED");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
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

    private static async Task RunTestAsync(string testName, Func<Task> testFunc)
    {
        Console.WriteLine($"-> Running: {testName}...");
        try
        {
            await testFunc();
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

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static async Task ExecuteSqlScriptBatchesAsync(string connectionString, string script)
    {
        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        var batches = Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        foreach (var rawBatch in batches)
        {
            var batch = rawBatch.Trim();
            if (string.IsNullOrWhiteSpace(batch))
                continue;

            // Strip USE [Database] statements because we already connect directly to target database
            if (Regex.IsMatch(batch, @"^\s*USE\s+\[?[^\]\s]+\]?\s*;?\s*$", RegexOptions.IgnoreCase))
                continue;

            using var cmd = new SqlCommand(batch, con);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}

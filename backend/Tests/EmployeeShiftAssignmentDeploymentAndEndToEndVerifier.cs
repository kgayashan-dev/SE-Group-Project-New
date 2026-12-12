using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

public static class EmployeeShiftAssignmentDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Employee Shift Assignment SQL Deployment & Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        int initialAssignmentCount = 0;
        int? adminRoleId = null;
        int testEmpId = 0;
        int testEmp2Id = 0;
        int testShiftId = 0;
        int testInactiveShiftId = 0;

        List<int> createdAssignmentIds = new();
        List<int> createdShiftIds = new();
        List<int> createdEmployeeIds = new();

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Live Database Metadata & Version
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect Live Database Metadata & Version", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand(@"
                    SELECT
                        DB_NAME() AS DatabaseName,
                        @@SERVERNAME AS ServerName,
                        @@VERSION AS SqlServerVersion;", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "Failed to read database metadata.");
                    var dbName = reader["DatabaseName"]?.ToString() ?? "";
                    var serverName = reader["ServerName"]?.ToString() ?? "";
                    var version = reader["SqlServerVersion"]?.ToString() ?? "";

                    Assert(!string.IsNullOrWhiteSpace(dbName), "Database name must not be empty.");
                    Console.WriteLine($"   [DB] Database: {dbName}, Server: {serverName}");
                    Console.WriteLine($"   [DB] Version : {version.Split('\n')[0]}");
                }

                // Print columns of GP_EmployeeShiftAssignments
                using (var cCmd = new SqlCommand(@"
                    SELECT COLUMN_NAME, DATA_TYPE 
                    FROM INFORMATION_SCHEMA.COLUMNS 
                    WHERE TABLE_NAME = 'GP_EmployeeShiftAssignments'
                    ORDER BY ORDINAL_POSITION;", con))
                using (var cReader = await cCmd.ExecuteReaderAsync())
                {
                    Console.Write("   [Metadata GP_EmployeeShiftAssignments]: ");
                    while (await cReader.ReadAsync())
                    {
                        Console.Write($"{cReader["COLUMN_NAME"]} ({cReader["DATA_TYPE"]}), ");
                    }
                    Console.WriteLine();
                }

                // Print columns of GP_Employees
                using (var cCmd = new SqlCommand(@"
                    SELECT COLUMN_NAME, DATA_TYPE 
                    FROM INFORMATION_SCHEMA.COLUMNS 
                    WHERE TABLE_NAME = 'GP_Employees'
                    ORDER BY ORDINAL_POSITION;", con))
                using (var cReader = await cCmd.ExecuteReaderAsync())
                {
                    Console.Write("   [Metadata GP_Employees]: ");
                    while (await cReader.ReadAsync())
                    {
                        Console.Write($"{cReader["COLUMN_NAME"]} ({cReader["DATA_TYPE"]}), ");
                    }
                    Console.WriteLine();
                }
            });

            // ----------------------------------------------------------------
            // 2. Check Baseline Existing Counts
            // ----------------------------------------------------------------
            await RunTestAsync("2. Check Baseline Existing Counts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var exists = await CheckTableExistsAsync(con, "dbo.GP_EmployeeShiftAssignments");
                if (exists)
                {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_EmployeeShiftAssignments;", con);
                    initialAssignmentCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }
                Console.WriteLine($"   [Baseline] Existing ShiftAssignments Count = {initialAssignmentCount}");
            });

            // ----------------------------------------------------------------
            // 3. Deploy EmployeeShiftAssignment_Table_Setup.sql
            // ----------------------------------------------------------------
            await RunTestAsync("3. Deploy EmployeeShiftAssignment_Table_Setup.sql", async () =>
            {
                var sqlPath = FindScriptPath("backend/SQL/EmployeeShiftAssignment_Table_Setup.sql");
                Assert(File.Exists(sqlPath), $"Script not found: {sqlPath}");

                var script = await File.ReadAllTextAsync(sqlPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Deploy] EmployeeShiftAssignment_Table_Setup.sql executed successfully.");
            });

            // ----------------------------------------------------------------
            // 4. Deploy EmployeeShiftAssignment_StoredProcedures.sql
            // ----------------------------------------------------------------
            await RunTestAsync("4. Deploy EmployeeShiftAssignment_StoredProcedures.sql", async () =>
            {
                var sqlPath = FindScriptPath("backend/SQL/EmployeeShiftAssignment_StoredProcedures.sql");
                Assert(File.Exists(sqlPath), $"Script not found: {sqlPath}");

                var script = await File.ReadAllTextAsync(sqlPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Deploy] EmployeeShiftAssignment_StoredProcedures.sql executed successfully.");
            });

            // ----------------------------------------------------------------
            // 5. Idempotent Rerun (Second Execution)
            // ----------------------------------------------------------------
            await RunTestAsync("5. Idempotent Rerun (Second Execution)", async () =>
            {
                var setupPath = FindScriptPath("backend/SQL/EmployeeShiftAssignment_Table_Setup.sql");
                var procPath = FindScriptPath("backend/SQL/EmployeeShiftAssignment_StoredProcedures.sql");

                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(setupPath));
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(procPath));
                Console.WriteLine("   [Deploy] Both scripts executed a second time without error.");
            });

            // ----------------------------------------------------------------
            // 6. Verify Table Schema, Indexes, and AccessID 6003
            // ----------------------------------------------------------------
            await RunTestAsync("6. Verify Table Schema, Indexes, and AccessID 6003", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var expectedCols = new[]
                {
                    "AssignmentID", "EmployeeID", "ShiftID", "EffectiveFrom", "EffectiveTo",
                    "AssignmentType", "Remarks", "IsActive", "CreatedDate", "CreatedBy",
                    "UpdatedDate", "UpdatedBy", "EndedDate", "EndedBy"
                };

                foreach (var col in expectedCols)
                {
                    using var cmd = new SqlCommand($"SELECT COL_LENGTH(N'dbo.GP_EmployeeShiftAssignments', N'{col}')", con);
                    var len = await cmd.ExecuteScalarAsync();
                    Assert(len != null && len != DBNull.Value, $"Column '{col}' is missing in dbo.GP_EmployeeShiftAssignments.");
                }

                // Check Indexes
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.indexes
                    WHERE object_id = OBJECT_ID(N'dbo.GP_EmployeeShiftAssignments')
                      AND name IN (N'IX_GP_EmployeeShiftAssignments_EmpDates', N'IX_GP_EmployeeShiftAssignments_Shift');", con))
                {
                    var indexCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(indexCount >= 2, $"Expected at least 2 indexes on GP_EmployeeShiftAssignments, found {indexCount}.");
                }

                // Check AccessID 6003 in GP_AccessList
                using (var cmd = new SqlCommand("SELECT FunctionName, NavigationURL FROM dbo.GP_AccessList WHERE AccessID = 6003", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "AccessID 6003 is not registered in dbo.GP_AccessList.");
                    var navUrl = reader["NavigationURL"]?.ToString();
                    Assert(navUrl == "/main/hr/shift-assignments", $"Unexpected NavigationURL: {navUrl}");
                    Console.WriteLine($"   [Security] AccessID 6003 found: {reader["FunctionName"]} -> {navUrl}");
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
                using (var cmd = new SqlCommand("SELECT 1 FROM dbo.RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID = 6003 AND IsActive = 1", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", resolvedAdminRoleId);
                    var exists = await cmd.ExecuteScalarAsync();
                    Assert(exists != null && exists != DBNull.Value, $"RoleID {resolvedAdminRoleId} is not granted AccessID 6003.");
                    Console.WriteLine($"   [Security] Verified AccessID 6003 granted to dynamically resolved Administrator RoleID: {resolvedAdminRoleId}");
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
                    { "dbo.InsertOrUpdateEmployeeShiftAssignment", 12 },
                    { "dbo.GetEmployeeShiftAssignmentList", 6 },
                    { "dbo.GetEmployeeShiftAssignmentById", 1 },
                    { "dbo.EndEmployeeShiftAssignment", 5 },
                    { "dbo.UpdateEmployeeShiftAssignmentStatus", 4 },
                    { "dbo.BulkAssignEmployeeShifts", 9 },
                    { "dbo.GetEmployeeEffectiveShift", 2 },
                    { "dbo.GetActiveEmployeeLookupForShiftAssignment", 2 }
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
            // 8. Test Database-Driven Authorization & User Override Safely
            // ----------------------------------------------------------------
            await RunTestAsync("8. Test Database-Driven Authorization & User Override Safely", async () =>
            {
                if (!adminRoleId.HasValue)
                    throw new InvalidOperationException("Admin RoleID was not resolved; cannot perform authorization test.");

                int resolvedAdminRoleId = adminRoleId.Value;

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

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

                // Capture pre-test state of the selected user's AccessID 6003 assignment
                bool preTestHadUserSpecific = false;
                bool preTestUserSpecificIsActive = false;
                using (var cmd = new SqlCommand(@"
                    SELECT [IsActive]
                    FROM [dbo].[GP_UserSpecificAccess]
                    WHERE [LoginID] = @LoginID AND [AccessID] = 6003;", con))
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
                using (var tran = con.BeginTransaction("SafeAuthTestTran6003"))
                {
                    try
                    {
                        // 8a. Role-granted user receives AccessID 6003
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "6003");
                            using var reader = await cmd.ExecuteReaderAsync();
                            Assert(await reader.ReadAsync(), $"AccessValidate returned no rows for role-granted admin user '{testAdminUser}'.");
                            var hasAccess = Convert.ToBoolean(reader["HasAccess"]);
                            Assert(hasAccess, $"Role-granted admin user '{testAdminUser}' was denied access to AccessID 6003.");
                            Console.WriteLine($"   [RBAC Safe] Role-granted user '{testAdminUser}' granted access to 6003 (HasAccess = 1).");
                        }

                        // 8b. Inactive user-specific override test: explicitly revoke 6003 inside transaction
                        using (var cmd = new SqlCommand("DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID AND [AccessID] = 6003;", con, tran))
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        using (var cmd = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                            VALUES (@LoginID, 6003, 0, 'AUTOTEST_SAFE_6003', GETDATE());", con, tran))
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        // Re-test AccessValidate: inactive override denies access
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "6003");
                            using var reader = await cmd.ExecuteReaderAsync();
                            bool hasRow = await reader.ReadAsync();
                            bool hasAccess = hasRow && Convert.ToBoolean(reader["HasAccess"]);
                            Assert(!hasAccess, "Inactive user-specific override failed to deny access in AccessValidate for 6003.");
                            Console.WriteLine("   [RBAC Safe] Inactive user-specific override verified: denies access to 6003 (Access Denied).");
                        }

                        // 8c. Active user-specific grant test: verify active user-specific grant works
                        string nonRoleUser = "TEMP_TEST_NON_ROLE_USER_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                        using (var cmd = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                            VALUES (@LoginID, 6003, 1, 'AUTOTEST_SAFE_6003', GETDATE());", con, tran))
                        {
                            cmd.Parameters.AddWithValue("@LoginID", nonRoleUser);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", nonRoleUser);
                            cmd.Parameters.AddWithValue("@AccessIDList", "6003");
                            using var reader = await cmd.ExecuteReaderAsync();
                            Assert(await reader.ReadAsync(), $"AccessValidate returned no rows for active user-specific grant on '{nonRoleUser}'.");
                            var hasAccess = Convert.ToBoolean(reader["HasAccess"]);
                            Assert(hasAccess, "Active user-specific grant failed to allow access.");
                            Console.WriteLine($"   [RBAC Safe] Active user-specific grant verified: '{nonRoleUser}' granted 6003 access (HasAccess = 1).");
                        }

                        // 8d. Unprivileged or nonexistent user is denied
                        using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                        {
                            cmd.Parameters.AddWithValue("@LoginID", "NON_EXISTENT_UNPRIVILEGED_USER_9999");
                            cmd.Parameters.AddWithValue("@AccessIDList", "6003");
                            using var reader = await cmd.ExecuteReaderAsync();
                            bool hasRow = await reader.ReadAsync();
                            bool hasAccess = hasRow && Convert.ToBoolean(reader["HasAccess"]);
                            Assert(!hasAccess, "Unprivileged nonexistent user was unexpectedly granted AccessID 6003.");
                            Console.WriteLine("   [RBAC Safe] Unprivileged/non-existent user correctly denied AccessID 6003 (HasAccess = 0).");
                        }
                    }
                    finally
                    {
                        await tran.RollbackAsync();
                        Console.WriteLine("   [RBAC Safe] Successfully rolled back authorization test transaction.");
                    }
                }

                // 8e. Post-test assertions: confirm no test records leak and original state is intact
                using (var cmd = new SqlCommand(@"
                    SELECT [IsActive]
                    FROM [dbo].[GP_UserSpecificAccess]
                    WHERE [LoginID] = @LoginID AND [AccessID] = 6003;", con))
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

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_UserSpecificAccess] WHERE [AddedBy] = 'AUTOTEST_SAFE_6003';", con))
                {
                    int leakedCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(leakedCount == 0, $"Expected 0 AUTOTEST_SAFE_6003 records in GP_UserSpecificAccess after rollback, found {leakedCount}.");
                }

                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    int trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(trancount == 0, $"Expected @@TRANCOUNT = 0 after authorization test, found {trancount}.");
                    Console.WriteLine("   [RBAC Safe] Verified @@TRANCOUNT = 0 and real administrator permissions completely unaltered.");
                }
            });

            // ----------------------------------------------------------------
            // Setup Test Employee and Test Shifts
            // ----------------------------------------------------------------
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();

                // Create dedicated test employee 1
                var emp1Num = "EMP_TEST_ASSIGN_1_" + Guid.NewGuid().ToString("N")[..8];
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] ([EmployeeNumber], [FirstName], [LastName], [DisplayName], [EmploymentStatus], [IsActive])
                    VALUES (@EmpNum, 'Test', 'AssignmentOne', 'Test Assignment One', 'Active', 1);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", emp1Num);
                    testEmpId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmployeeIds.Add(testEmpId);
                }

                // Create dedicated test employee 2
                var emp2Num = "EMP_TEST_ASSIGN_2_" + Guid.NewGuid().ToString("N")[..8];
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] ([EmployeeNumber], [FirstName], [LastName], [DisplayName], [EmploymentStatus], [IsActive])
                    VALUES (@EmpNum, 'Test', 'AssignmentTwo', 'Test Assignment Two', 'Active', 1);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", emp2Num);
                    testEmp2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmployeeIds.Add(testEmp2Id);
                }

                // Find or insert active test shift
                using (var cmd = new SqlCommand("SELECT TOP 1 [ShiftID] FROM [dbo].[GP_WorkShifts] WHERE [IsActive] = 1;", con))
                {
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value)
                    {
                        testShiftId = Convert.ToInt32(val);
                    }
                }

                if (testShiftId <= 0)
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_WorkShifts] ([ShiftCode], [ShiftName], [StartTime], [EndTime], [BreakDurationMinutes], [IsActive], [CreatedBy])
                        VALUES ('WS_TEST_FOR_ASSIGN', 'Test Shift For Assign', '08:30', '17:00', 60, 1, 'AUTOTEST');
                        SELECT SCOPE_IDENTITY();", con);
                    testShiftId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testShiftId);
                }

                // Create an inactive test shift for validation testing
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_WorkShifts] ([ShiftCode], [ShiftName], [StartTime], [EndTime], [BreakDurationMinutes], [IsActive], [CreatedBy])
                    VALUES ('WS_INACTIVE_TEST_99', 'Inactive Test Shift', '09:00', '18:00', 60, 0, 'AUTOTEST');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testInactiveShiftId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testInactiveShiftId);
                }

                Console.WriteLine($"   [Context] Using Test Employee1 = {testEmpId}, Employee2 = {testEmp2Id}, Active Shift = {testShiftId}, Inactive Shift = {testInactiveShiftId}");
            }

            int ongoingAssignmentId = 0;
            int futureAssignmentId = 0;
            int tempAssignmentId = 0;

            // ----------------------------------------------------------------
            // 9. Test Insert an Ongoing Assignment (EffectiveTo = null)
            // ----------------------------------------------------------------
            await RunTestAsync("9. Test Insert Ongoing Shift Assignment (EffectiveTo = null)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpId);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today);
                cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                cmd.Parameters.AddWithValue("@AssignmentType", "REGULAR");
                cmd.Parameters.AddWithValue("@Remarks", "Automated test ongoing assignment");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read inserted assignment record.");
                ongoingAssignmentId = Convert.ToInt32(reader["AssignmentID"]);
                createdAssignmentIds.Add(ongoingAssignmentId);
                Assert(ongoingAssignmentId > 0, "Invalid AssignmentID returned.");
                Assert(reader["DisplayStatus"]?.ToString() == "CURRENT", $"Expected CURRENT, got {reader["DisplayStatus"]}");
                Console.WriteLine($"   [CRUD] Inserted Ongoing Assignment ID = {ongoingAssignmentId}, Status = CURRENT");
            });

            // ----------------------------------------------------------------
            // 10. Test Insert Future Assignment for Employee 2
            // ----------------------------------------------------------------
            await RunTestAsync("10. Test Insert Future Shift Assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(30));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(60));
                cmd.Parameters.AddWithValue("@AssignmentType", "PROJECT");
                cmd.Parameters.AddWithValue("@Remarks", "Automated test future assignment");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read future assignment record.");
                futureAssignmentId = Convert.ToInt32(reader["AssignmentID"]);
                createdAssignmentIds.Add(futureAssignmentId);
                Assert(reader["DisplayStatus"]?.ToString() == "FUTURE", $"Expected FUTURE, got {reader["DisplayStatus"]}");
                Console.WriteLine($"   [CRUD] Inserted Future Assignment ID = {futureAssignmentId}, Status = FUTURE");
            });

            // ----------------------------------------------------------------
            // 11. Test Insert Temporary Past/Ended Assignment
            // ----------------------------------------------------------------
            await RunTestAsync("11. Test Insert Temporary Ended Assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(-60));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(-30));
                cmd.Parameters.AddWithValue("@AssignmentType", "TEMPORARY");
                cmd.Parameters.AddWithValue("@Remarks", "Automated test ended assignment");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read temporary assignment record.");
                tempAssignmentId = Convert.ToInt32(reader["AssignmentID"]);
                createdAssignmentIds.Add(tempAssignmentId);
                Assert(reader["DisplayStatus"]?.ToString() == "ENDED", $"Expected ENDED, got {reader["DisplayStatus"]}");
                Console.WriteLine($"   [CRUD] Inserted Ended Assignment ID = {tempAssignmentId}, Status = ENDED");
            });

            // ----------------------------------------------------------------
            // 12. Test Update Shift Assignment
            // ----------------------------------------------------------------
            await RunTestAsync("12. Test Update Shift Assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@AssignmentID", tempAssignmentId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(-65));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(-25));
                cmd.Parameters.AddWithValue("@AssignmentType", "ROTATION");
                cmd.Parameters.AddWithValue("@Remarks", "Updated remarks test");
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read updated assignment record.");
                Assert(reader["AssignmentType"]?.ToString() == "ROTATION", "AssignmentType not updated.");
                Console.WriteLine($"   [CRUD] Successfully updated Assignment ID = {tempAssignmentId}");
            });

            // ----------------------------------------------------------------
            // 13. Test Validation Rejections (Missing ID, Inactive Shift/Emp, Overlap, Dates)
            // ----------------------------------------------------------------
            await RunTestAsync("13. Test Validation Rejections", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 13a. Missing AssignmentID on Update
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@AssignmentID", DBNull.Value);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpId);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Failed to reject update without AssignmentID.");
                }
                catch (SqlException ex) when (ex.Number == 56008)
                {
                    Console.WriteLine("   [Validation OK] Error 56008 caught: Missing AssignmentID on update.");
                }

                // 13b. Inactive Shift
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                    cmd.Parameters.AddWithValue("@ShiftID", testInactiveShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(100));
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Failed to reject inactive shift assignment.");
                }
                catch (SqlException ex) when (ex.Number == 56005)
                {
                    Console.WriteLine("   [Validation OK] Error 56005 caught: Inactive shift rejected.");
                }

                // 13c. End date before start date
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(100));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(90)); // Earlier!
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Failed to reject EffectiveTo < EffectiveFrom.");
                }
                catch (SqlException ex) when (ex.Number == 56007)
                {
                    Console.WriteLine("   [Validation OK] Error 56007 caught: EffectiveTo < EffectiveFrom rejected.");
                }

                // 13d. Overlapping assignment for testEmpId (already has ongoing assignment from today)
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpId);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(5));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(15));
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Failed to reject overlapping shift assignment.");
                }
                catch (SqlException ex) when (ex.Number == 56010)
                {
                    Console.WriteLine("   [Validation OK] Error 56010 caught: Overlapping assignment rejected.");
                }
            });

            // ----------------------------------------------------------------
            // 14. Test Allow Adjacent Non-Overlapping Ranges
            // ----------------------------------------------------------------
            int adjacentAssignmentId = 0;
            await RunTestAsync("14. Test Allow Adjacent Non-Overlapping Ranges", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Employee 2 currently has:
                // Range A: Today-65 to Today-25
                // Range B: Today+30 to Today+60
                // We should be able to insert Range C: Today-24 to Today-1 (adjacent to Range A without overlapping!)
                using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(-24));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(-1));
                cmd.Parameters.AddWithValue("@AssignmentType", "REGULAR");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to insert adjacent non-overlapping assignment.");
                adjacentAssignmentId = Convert.ToInt32(reader["AssignmentID"]);
                createdAssignmentIds.Add(adjacentAssignmentId);
                Console.WriteLine($"   [Range] Adjacent non-overlapping assignment inserted: ID = {adjacentAssignmentId}");
            });

            // ----------------------------------------------------------------
            // 15. Test End Shift Assignment
            // ----------------------------------------------------------------
            await RunTestAsync("15. Test End Employee Shift Assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // End the ongoing assignment at today + 10 days
                using var cmd = new SqlCommand("dbo.EndEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@AssignmentID", ongoingAssignmentId);
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(10));
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");
                cmd.Parameters.AddWithValue("@Remarks", "Ending ongoing shift");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to read ended assignment record.");
                var effTo = Convert.ToDateTime(reader["EffectiveTo"]);
                Assert(effTo.Date == DateTime.Today.AddDays(10), "EffectiveTo was not updated.");
                Console.WriteLine($"   [End Assignment] Successfully ended assignment {ongoingAssignmentId}. New EffectiveTo = {effTo:yyyy-MM-dd}");
            });

            // ----------------------------------------------------------------
            // 16. Test Update Shift Assignment Status (Deactivate / Reactivate)
            // ----------------------------------------------------------------
            await RunTestAsync("16. Test Status Toggle & Reactivation Conflict Guard", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 16a. Deactivate
                using (var cmd = new SqlCommand("dbo.UpdateEmployeeShiftAssignmentStatus", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AssignmentID", adjacentAssignmentId);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to read deactivated record.");
                    Assert(!Convert.ToBoolean(reader["IsActive"]), "Record is not deactivated.");
                    Console.WriteLine($"   [Status] Assignment {adjacentAssignmentId} deactivated.");
                }

                // 16b. Reactivate
                using (var cmd = new SqlCommand("dbo.UpdateEmployeeShiftAssignmentStatus", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AssignmentID", adjacentAssignmentId);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to read reactivated record.");
                    Assert(Convert.ToBoolean(reader["IsActive"]), "Record is not reactivated.");
                    Console.WriteLine($"   [Status] Assignment {adjacentAssignmentId} reactivated.");
                }
            });

            // ----------------------------------------------------------------
            // 17. Test GetEmployeeShiftAssignmentList & Filters
            // ----------------------------------------------------------------
            await RunTestAsync("17. Test List & Filtering", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetEmployeeShiftAssignmentList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@StatusFilter", "ALL");

                using var reader = await cmd.ExecuteReaderAsync();
                int rowCount = 0;
                while (await reader.ReadAsync())
                {
                    rowCount++;
                }
                Assert(rowCount >= 2, $"Expected at least 2 assignments for Employee2, got {rowCount}.");
                Console.WriteLine($"   [List] Retrieved {rowCount} assignments for Employee2.");
            });

            // ----------------------------------------------------------------
            // 18. Test GetEmployeeEffectiveShift
            // ----------------------------------------------------------------
            await RunTestAsync("18. Test GetEmployeeEffectiveShift for Attendance Date", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test date where testEmpId has an active assignment (Today)
                using (var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpId);
                    cmd.Parameters.AddWithValue("@AttendanceDate", DateTime.Today);

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Expected effective shift for testEmpId on Today.");
                    var shiftCode = reader["ShiftCode"]?.ToString();
                    var startTime = reader["StartTimeFormatted"]?.ToString();
                    Assert(!string.IsNullOrWhiteSpace(shiftCode), "ShiftCode is empty.");
                    Console.WriteLine($"   [Effective Shift] Employee {testEmpId} on {DateTime.Today:yyyy-MM-dd} resolved to Shift: {shiftCode} ({startTime})");
                }

                // Test date where testEmpId has NO assignment (Today + 100 days)
                using (var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpId);
                    cmd.Parameters.AddWithValue("@AttendanceDate", DateTime.Today.AddDays(100));

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(!await reader.ReadAsync(), "Expected NO effective shift for testEmpId on Today + 100 days.");
                    Console.WriteLine("   [Effective Shift] Unassigned future date returned 0 rows as expected.");
                }
            });

            // ----------------------------------------------------------------
            // 19. Test BulkAssignEmployeeShifts
            // ----------------------------------------------------------------
            await RunTestAsync("19. Test BulkAssignEmployeeShifts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Bulk assign to Employee 1 and Employee 2 for a future date range (Today + 200 to Today + 210)
                var empList = $"{testEmpId},{testEmp2Id}";

                using var cmd = new SqlCommand("dbo.BulkAssignEmployeeShifts", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EmployeeIDs", empList);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(200));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(210));
                cmd.Parameters.AddWithValue("@AssignmentType", "BULK");
                cmd.Parameters.AddWithValue("@ConflictStrategy", "SKIP");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                int successCount = 0;
                while (await reader.ReadAsync())
                {
                    var status = reader["Status"]?.ToString();
                    var newId = reader["AssignmentID"] != DBNull.Value ? Convert.ToInt32(reader["AssignmentID"]) : 0;
                    if (status == "SUCCESS" && newId > 0)
                    {
                        successCount++;
                        createdAssignmentIds.Add(newId);
                    }
                }
                Assert(successCount == 2, $"Expected 2 bulk assignments created, got {successCount}.");
                Console.WriteLine($"   [Bulk] Successfully bulk assigned 2 employees for range {DateTime.Today.AddDays(200):yyyy-MM-dd} - {DateTime.Today.AddDays(210):yyyy-MM-dd}.");
            });

            // ----------------------------------------------------------------
            // 20. Test Bulk Conflict Handling (SKIP Strategy)
            // ----------------------------------------------------------------
            await RunTestAsync("20. Test Bulk Conflict Handling (SKIP Strategy)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Re-attempting the exact same bulk range with SKIP strategy: should skip both!
                var empList = $"{testEmpId},{testEmp2Id}";

                using var cmd = new SqlCommand("dbo.BulkAssignEmployeeShifts", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EmployeeIDs", empList);
                cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", DateTime.Today.AddDays(200));
                cmd.Parameters.AddWithValue("@EffectiveTo", DateTime.Today.AddDays(210));
                cmd.Parameters.AddWithValue("@AssignmentType", "BULK");
                cmd.Parameters.AddWithValue("@ConflictStrategy", "SKIP");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                int skippedCount = 0;
                while (await reader.ReadAsync())
                {
                    var status = reader["Status"]?.ToString();
                    if (status == "SKIPPED_CONFLICT")
                    {
                        skippedCount++;
                    }
                }
                Assert(skippedCount == 2, $"Expected 2 skipped conflicts, got {skippedCount}.");
                Console.WriteLine("   [Bulk Conflict] Conflict detection correctly skipped 2 overlapping assignments.");
            });

            // ----------------------------------------------------------------
            // 21. Test GetActiveEmployeeLookupForShiftAssignment
            // ----------------------------------------------------------------
            await RunTestAsync("21. Test Employee Lookup with Active Shift Resolution", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetActiveEmployeeLookupForShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                using var reader = await cmd.ExecuteReaderAsync();
                bool foundEmp = false;
                while (await reader.ReadAsync())
                {
                    int empId = Convert.ToInt32(reader["EmployeeID"]);
                    if (empId == testEmpId)
                    {
                        foundEmp = true;
                        var currentShift = reader["CurrentShiftCode"]?.ToString();
                        Console.WriteLine($"   [Lookup] Found test employee {empId}: Current Active Shift = '{currentShift}'");
                        break;
                    }
                }
                Assert(foundEmp, "Test employee not returned in active employee lookup.");
            });

            // ----------------------------------------------------------------
            // 22. Verify Audit Trail Entries
            // ----------------------------------------------------------------
            await RunTestAsync("22. Verify Audit Trail Entries for Shift Assignments", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName = 'GP_EmployeeShiftAssignments'
                      AND UserID = 'AUTOTEST';", con);

                var auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(auditCount >= 5, $"Expected at least 5 audit records, found {auditCount}.");
                Console.WriteLine($"   [Audit] Verified {auditCount} audit trail entries for shift assignments.");
            });

            // ================================================================
            // FOCUSED TRANSACTION-SAFETY & OVERLAP-CORRECTION REGRESSION SUITE
            // ================================================================
            int testRegShift2Id = 0;
            int regOngoingAId = 0;
            int regOngoingBId = 0;
            int regShortenAId = 0;
            int regShortenBId = 0;
            int regScenarioAId = 0;
            int regScenarioBId = 0;
            int regScenarioCId = 0;
            int regSameDateAId = 0;
            int regSameDateBId = 0;
            int regRollbackAId = 0;

            int testEmpReg1 = 0; // for Regression 1 (Replace ongoing)
            int testEmpReg2 = 0; // for Regression 2 (Shorten overlapping)
            int testEmpReg3 = 0; // for Regression 3 (Scenario Oct/Nov/Dec), 12 (Effective shift), 13 (Attendance)
            int testEmpReg4 = 0; // for Regression 4 (Temp before future)
            int testEmpReg5 = 0; // for Regression 5 (Adjacent ranges)
            int testEmpReg6 = 0; // for Regression 6 (Reject overlap AutoEnd=0)
            int testEmpReg7 = 0; // for Regression 7 (Same start date)
            int testEmpReg8 = 0; // for Regression 8, 9, 10 (Rollback force fail)

            List<long> createdAttendanceRecordIds = new();

            // Setup dedicated regression test shift 2 & isolated employees
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_WorkShifts] ([ShiftCode], [ShiftName], [StartTime], [EndTime], [BreakDurationMinutes], [IsActive], [CreatedBy])
                    VALUES ('WS_REG_TEST_2', 'Reg Test Shift 2', '13:00', '21:00', 60, 1, 'AUTOTEST');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testRegShift2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testRegShift2Id);
                }

                async Task<int> CreateRegEmployeeAsync(string empNum, string name)
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Employees] ([EmployeeNumber], [FirstName], [LastName], [DisplayName], [EmploymentStatus], [IsActive])
                        VALUES (@Num, @First, 'RegTest', @Disp, 'Active', 1);
                        SELECT SCOPE_IDENTITY();", con);
                    cmd.Parameters.AddWithValue("@Num", empNum);
                    cmd.Parameters.AddWithValue("@First", name);
                    cmd.Parameters.AddWithValue("@Disp", name + " RegTest");
                    var id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmployeeIds.Add(id);
                    return id;
                }

                testEmpReg1 = await CreateRegEmployeeAsync("EMP_REG_1", "EmpReg1");
                testEmpReg2 = await CreateRegEmployeeAsync("EMP_REG_2", "EmpReg2");
                testEmpReg3 = await CreateRegEmployeeAsync("EMP_REG_3", "EmpReg3");
                testEmpReg4 = await CreateRegEmployeeAsync("EMP_REG_4", "EmpReg4");
                testEmpReg5 = await CreateRegEmployeeAsync("EMP_REG_5", "EmpReg5");
                testEmpReg6 = await CreateRegEmployeeAsync("EMP_REG_6", "EmpReg6");
                testEmpReg7 = await CreateRegEmployeeAsync("EMP_REG_7", "EmpReg7");
                testEmpReg8 = await CreateRegEmployeeAsync("EMP_REG_8", "EmpReg8");
            }

            // ----------------------------------------------------------------
            // 23. Regression 1: Replace an ongoing assignment with a new ongoing assignment
            // ----------------------------------------------------------------
            await RunTestAsync("23. Replace an ongoing assignment with a new ongoing assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Initial ongoing assignment from 2026-06-01
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg1);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 6, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                    cmd.Parameters.AddWithValue("@AssignmentType", "REGULAR");
                    cmd.Parameters.AddWithValue("@Remarks", "Regression ongoing A");
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert initial ongoing assignment.");
                    regOngoingAId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regOngoingAId);
                }

                // 2. Replacement ongoing assignment from 2026-07-01 with AutoEndPrevious = 1
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg1);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 7, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                    cmd.Parameters.AddWithValue("@AssignmentType", "REGULAR");
                    cmd.Parameters.AddWithValue("@Remarks", "Regression ongoing B (Replacement)");
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert replacement ongoing assignment.");
                    regOngoingBId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regOngoingBId);
                }

                // Verify Assignment A ended at 2026-06-30
                using (var cmd = new SqlCommand("SELECT EffectiveFrom, EffectiveTo, IsActive, EndedDate, EndedBy FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con))
                {
                    cmd.Parameters.AddWithValue("@ID", regOngoingAId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Assignment A not found.");
                    var effTo = Convert.ToDateTime(reader["EffectiveTo"]);
                    var isActive = Convert.ToBoolean(reader["IsActive"]);
                    var endedBy = reader["EndedBy"]?.ToString();
                    Assert(effTo == new DateTime(2026, 6, 30), $"Expected 2026-06-30, got {effTo:yyyy-MM-dd}");
                    Assert(isActive, "Assignment A should remain IsActive = 1 (historical).");
                    Assert(endedBy == "AUTOTEST", "EndedBy must be set to acting user.");
                    Console.WriteLine($"   [Regression 1] Ongoing A successfully auto-ended to {effTo:yyyy-MM-dd} (one day before Ongoing B start).");
                }
            });

            // ----------------------------------------------------------------
            // 24. Regression 2: Shorten an overlapping previous assignment
            // ----------------------------------------------------------------
            await RunTestAsync("24. Shorten an overlapping previous assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Assignment from 2026-08-01 to 2026-08-31
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg2);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 8, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2026, 8, 31));
                    cmd.Parameters.AddWithValue("@AssignmentType", "REGULAR");
                    cmd.Parameters.AddWithValue("@Remarks", "Regression shorten A");
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert assignment for shortening.");
                    regShortenAId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regShortenAId);
                }

                // 2. Overlapping assignment starting 2026-08-15 to 2026-08-25 with AutoEndPrevious = 1
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg2);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 8, 15));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2026, 8, 25));
                    cmd.Parameters.AddWithValue("@AssignmentType", "REGULAR");
                    cmd.Parameters.AddWithValue("@Remarks", "Regression shorten B");
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert overlapping assignment.");
                    regShortenBId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regShortenBId);
                }

                // Verify Assignment A shortened to 2026-08-14
                using (var cmd = new SqlCommand("SELECT EffectiveTo, IsActive FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con))
                {
                    cmd.Parameters.AddWithValue("@ID", regShortenAId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Assignment A not found.");
                    var effTo = Convert.ToDateTime(reader["EffectiveTo"]);
                    Assert(effTo == new DateTime(2026, 8, 14), $"Expected 2026-08-14, got {effTo:yyyy-MM-dd}");
                    Console.WriteLine($"   [Regression 2] Overlapping A successfully shortened to {effTo:yyyy-MM-dd}.");
                }
            });

            // ----------------------------------------------------------------
            // 25. Regression 3: Preserve a non-overlapping future assignment
            // ----------------------------------------------------------------
            await RunTestAsync("25. Preserve a non-overlapping future assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Setup Scenario:
                // Assignment A: 01-Oct-2026 to 31-Oct-2026
                // Assignment B: 01-Dec-2026 onward
                // New Assignment C: 01-Nov-2026 to 15-Nov-2026 with AutoEndPrevious = 1
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 10, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2026, 10, 31));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert Oct assignment A.");
                    regScenarioAId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regScenarioAId);
                }

                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 12, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert Dec future assignment B.");
                    regScenarioBId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regScenarioBId);
                }

                // Insert Assignment C (Nov 1 to Nov 15) with AutoEndPrevious = 1
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 11, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2026, 11, 15));
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", true);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert Nov assignment C.");
                    regScenarioCId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regScenarioCId);
                }

                // Verify Assignment B (Dec 1 onward) is PRESERVED UNCHANGED
                using (var cmd = new SqlCommand("SELECT EffectiveFrom, EffectiveTo, IsActive, EndedDate FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con))
                {
                    cmd.Parameters.AddWithValue("@ID", regScenarioBId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Assignment B not found.");
                    var effFrom = Convert.ToDateTime(reader["EffectiveFrom"]);
                    var effTo = reader["EffectiveTo"];
                    var isActive = Convert.ToBoolean(reader["IsActive"]);
                    var endedDate = reader["EndedDate"];

                    Assert(effFrom == new DateTime(2026, 12, 1), $"Expected 2026-12-01, got {effFrom:yyyy-MM-dd}");
                    Assert(effTo == DBNull.Value, "Assignment B EffectiveTo should remain NULL (ongoing).");
                    Assert(isActive, "Assignment B must remain IsActive = 1.");
                    Assert(endedDate == DBNull.Value, "Assignment B EndedDate must remain NULL.");
                    Console.WriteLine("   [Regression 3] Non-overlapping future assignment B (01-Dec onward) was preserved completely intact.");
                }
            });

            // ----------------------------------------------------------------
            // 26. Regression 4: Insert a temporary assignment before a future assignment
            // ----------------------------------------------------------------
            await RunTestAsync("26. Insert a temporary assignment before a future assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Future assignment: 2027-01-01 to 2027-01-31
                int futId = 0;
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg4);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 1, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 1, 31));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert Jan 2027 future assignment.");
                    futId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(futId);
                }

                // Temporary assignment before future: 2026-12-10 to 2026-12-20
                int tempId = 0;
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg4);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2026, 12, 10));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2026, 12, 20));
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", true);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert temporary assignment.");
                    tempId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(tempId);
                }

                // Verify future assignment is active and preserved
                using (var cmd = new SqlCommand("SELECT IsActive, EffectiveFrom, EffectiveTo FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con))
                {
                    cmd.Parameters.AddWithValue("@ID", futId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Future assignment not found.");
                    Assert(Convert.ToBoolean(reader["IsActive"]), "Future assignment must remain active.");
                    Console.WriteLine("   [Regression 4] Temporary assignment inserted before future assignment without conflict.");
                }
            });

            // ----------------------------------------------------------------
            // 27. Regression 5: Allow adjacent ranges
            // ----------------------------------------------------------------
            await RunTestAsync("27. Allow adjacent ranges", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Assignment ending 2027-02-28
                int adj1Id = 0;
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg5);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 2, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 2, 28));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert Feb 2027 assignment.");
                    adj1Id = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(adj1Id);
                }

                // Adjacent assignment starting 2027-03-01 with AutoEndPrevious = 0
                int adj2Id = 0;
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg5);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 3, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 3, 31));
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", false);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert adjacent March 2027 assignment.");
                    adj2Id = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(adj2Id);
                }

                Console.WriteLine($"   [Regression 5] Adjacent ranges (Feb ends 2027-02-28, Mar starts 2027-03-01) allowed without false overlap.");
            });

            // ----------------------------------------------------------------
            // 28. Regression 6: Reject overlapping ranges when AutoEndPrevious = 0
            // ----------------------------------------------------------------
            await RunTestAsync("28. Reject overlapping ranges when AutoEndPrevious = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Assignment: 2027-04-01 to 2027-04-30
                int aprId = 0;
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg6);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 4, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 4, 30));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert April 2027 assignment.");
                    aprId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(aprId);
                }

                // Attempt overlapping insert with AutoEndPrevious = 0
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg6);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 4, 15));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 4, 20));
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", false);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                    Assert(false, "Overlapping assignment must be rejected when AutoEndPrevious = 0.");
                }
                catch (SqlException ex) when (ex.Number == 56010)
                {
                    Console.WriteLine("   [Regression 6] Error 56010 caught: Overlapping range correctly rejected when AutoEndPrevious = 0.");
                }
            });

            // ----------------------------------------------------------------
            // 29. Regression 7: Resolve a same-start-date replacement atomically
            // ----------------------------------------------------------------
            await RunTestAsync("29. Resolve a same-start-date replacement atomically", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Assignment A: 2027-05-01 to 2027-05-31
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg7);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 5, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 5, 31));
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert May 2027 assignment A.");
                    regSameDateAId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regSameDateAId);
                }

                // Replacement B starting on the EXACT SAME DATE: 2027-05-01 to 2027-05-15 with AutoEndPrevious = 1
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg7);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 5, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", new DateTime(2027, 5, 15));
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", true);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert May 2027 replacement B.");
                    regSameDateBId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regSameDateBId);
                }

                // Verify Assignment A is deactivated (IsActive = 0)
                using (var cmd = new SqlCommand("SELECT IsActive, Remarks FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con))
                {
                    cmd.Parameters.AddWithValue("@ID", regSameDateAId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Assignment A not found.");
                    var isActive = Convert.ToBoolean(reader["IsActive"]);
                    var remarks = reader["Remarks"]?.ToString() ?? "";
                    Assert(!isActive, "Assignment A must be deactivated (IsActive = 0).");
                    Assert(remarks.Contains("Superseded"), "Remarks should record supersede event.");
                    Console.WriteLine("   [Regression 7] Same-start-date replacement resolved atomically (previous assignment deactivated without overlap).");
                }
            });

            // ----------------------------------------------------------------
            // 30. Regression 8, 9, 10: Forced insert failure after auto-ending stage, verify rollback and zero audit records
            // ----------------------------------------------------------------
            await RunTestAsync("30. Force insert failure after auto-end and confirm rollback integrity", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Setup assignment to be auto-ended: 2027-06-01 onward (ongoing)
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg8);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftId);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 6, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Failed to insert June ongoing assignment.");
                    regRollbackAId = Convert.ToInt32(reader["AssignmentID"]);
                    createdAssignmentIds.Add(regRollbackAId);
                }

                // Create a temporary trigger that fires AFTER INSERT and throws on marker text
                using (var cmd = new SqlCommand(@"
                    CREATE OR ALTER TRIGGER [dbo].[trg_TestForceInsertFailure]
                    ON [dbo].[GP_EmployeeShiftAssignments]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (SELECT 1 FROM inserted WHERE [Remarks] LIKE '%FORCE_FAIL_TEST%')
                        BEGIN
                            THROW 59999, 'Forced test insert failure for rollback verification.', 1;
                        END
                    END;", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                bool failureCaught = false;
                try
                {
                    // Attempt insert with AutoEndPrevious = 1 and Remarks = 'FORCE_FAIL_TEST'
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployeeShiftAssignment", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg8);
                    cmd.Parameters.AddWithValue("@ShiftID", testRegShift2Id);
                    cmd.Parameters.AddWithValue("@EffectiveFrom", new DateTime(2027, 7, 1));
                    cmd.Parameters.AddWithValue("@EffectiveTo", DBNull.Value);
                    cmd.Parameters.AddWithValue("@AutoEndPrevious", true);
                    cmd.Parameters.AddWithValue("@Remarks", "FORCE_FAIL_TEST");
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 59999)
                {
                    failureCaught = true;
                    Console.WriteLine("   [Regression 8] Forced error 59999 caught after auto-end stage.");
                }
                finally
                {
                    // Drop temporary test trigger
                    using var dropCmd = new SqlCommand("DROP TRIGGER IF EXISTS [dbo].[trg_TestForceInsertFailure];", con);
                    await dropCmd.ExecuteNonQueryAsync();
                }

                Assert(failureCaught, "Forced failure was not caught.");

                // Regression 9: Confirm Assignment A remained completely unchanged!
                using (var cmd = new SqlCommand("SELECT EffectiveFrom, EffectiveTo, IsActive, EndedDate, EndedBy FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con))
                {
                    cmd.Parameters.AddWithValue("@ID", regRollbackAId);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Assignment A not found.");
                    var effFrom = Convert.ToDateTime(reader["EffectiveFrom"]);
                    var effTo = reader["EffectiveTo"];
                    var isActive = Convert.ToBoolean(reader["IsActive"]);
                    var endedDate = reader["EndedDate"];
                    var endedBy = reader["EndedBy"];

                    Assert(effFrom == new DateTime(2027, 6, 1), $"Expected 2027-06-01, got {effFrom:yyyy-MM-dd}");
                    Assert(effTo == DBNull.Value, "EffectiveTo must remain NULL (unshortened).");
                    Assert(isActive, "IsActive must remain 1.");
                    Assert(endedDate == DBNull.Value, "EndedDate must remain NULL.");
                    Assert(endedBy == DBNull.Value, "EndedBy must remain NULL.");
                    Console.WriteLine("   [Regression 9] Previous assignment verified completely unchanged after forced failure rollback.");
                }

                // Regression 10: Confirm no automatic-change audit records survived rollback!
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName = 'GP_EmployeeShiftAssignments'
                      AND Narration LIKE '%FORCE_FAIL_TEST%';", con))
                {
                    var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count == 0, $"Expected 0 audit records for failed operation, found {count}.");
                    Console.WriteLine("   [Regression 10] Zero audit records survived rollback as expected.");
                }

                // Confirm @@TRANCOUNT = 0
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    var trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(trancount == 0, $"Expected @@TRANCOUNT = 0 after error catch, found {trancount}.");
                    Console.WriteLine("   [Regression 10] @@TRANCOUNT = 0 verified after rollback.");
                }
            });

            // ----------------------------------------------------------------
            // 31. Regression 11: Confirm successful automatic changes are audited
            // ----------------------------------------------------------------
            await RunTestAsync("31. Confirm successful automatic changes are audited", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName = 'GP_EmployeeShiftAssignments'
                      AND UserID = 'AUTOTEST'
                      AND (Narration LIKE '%Auto-ended%' OR Narration LIKE '%Auto-deactivated%');", con);

                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count >= 2, $"Expected at least 2 auto-end/deactivate audit records, found {count}.");
                Console.WriteLine($"   [Regression 11] Verified {count} automatic change audit trail records.");
            });

            // ----------------------------------------------------------------
            // 32. Regression 12: Confirm effective-shift lookup returns the correct shift for each date
            // ----------------------------------------------------------------
            await RunTestAsync("32. Confirm effective-shift lookup returns the correct shift for each date", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Scenario from Regression 3:
                // Assignment A: Oct 1-31 (Shift 1 = testShiftId)
                // Assignment C: Nov 1-15 (Shift 2 = testRegShift2Id)
                // Assignment B: Dec 1 onward (Shift 1 = testShiftId)

                // Date 1: 2026-10-15 -> returns Shift 1
                using (var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@AttendanceDate", new DateTime(2026, 10, 15));
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Expected shift on 2026-10-15.");
                    Assert(Convert.ToInt32(reader["ShiftID"]) == testShiftId, "Expected Shift 1 on Oct 15.");
                }

                // Date 2: 2026-11-10 -> returns Shift 2
                using (var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@AttendanceDate", new DateTime(2026, 11, 10));
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Expected shift on 2026-11-10.");
                    Assert(Convert.ToInt32(reader["ShiftID"]) == testRegShift2Id, "Expected Shift 2 on Nov 10.");
                }

                // Date 3: 2026-11-20 -> unassigned gap returns 0 rows
                using (var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@AttendanceDate", new DateTime(2026, 11, 20));
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(!await reader.ReadAsync(), "Expected NO active shift in Nov 16-30 gap.");
                }

                // Date 4: 2026-12-05 -> returns Shift 1
                using (var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpReg3);
                    cmd.Parameters.AddWithValue("@AttendanceDate", new DateTime(2026, 12, 5));
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Expected shift on 2026-12-05.");
                    Assert(Convert.ToInt32(reader["ShiftID"]) == testShiftId, "Expected Shift 1 on Dec 05.");
                }

                Console.WriteLine("   [Regression 12] Effective-shift lookup verified across all 4 date checkpoints.");
            });

            // ----------------------------------------------------------------
            // 33. Regression 13: Confirm attendance processing resolves the correct shift after assignments change
            // ----------------------------------------------------------------
            await RunTestAsync("33. Confirm attendance processing resolves the correct shift", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Call ProcessDailyAttendance for testEmpReg3 on 2026-11-10
                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", new DateTime(2026, 11, 10));
                    cmd.Parameters.AddWithValue("@OverwriteExisting", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Query AttendanceRecord for testEmpReg3 on 2026-11-10
                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceRecordID, ShiftID, AttendanceStatus
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = '2026-11-10';", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmpReg3);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Expected attendance record generated for test employee.");
                    var attId = Convert.ToInt64(reader["AttendanceRecordID"]);
                    var resolvedShiftId = Convert.ToInt32(reader["ShiftID"]);
                    createdAttendanceRecordIds.Add(attId);

                    Assert(resolvedShiftId == testRegShift2Id, $"Expected resolved ShiftID {testRegShift2Id}, got {resolvedShiftId}.");
                    Console.WriteLine($"   [Regression 13] Daily attendance correctly resolved ShiftID {resolvedShiftId} (WS_REG_TEST_2) for 2026-11-10.");
                }
            });

            // ----------------------------------------------------------------
            // 34. Regression 14: Confirm @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            await RunTestAsync("34. Confirm @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
                var trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(trancount == 0, $"Expected @@TRANCOUNT = 0, found {trancount}.");
                Console.WriteLine("   [Regression 14] @@TRANCOUNT = 0 verified.");
            });

            // ----------------------------------------------------------------
            // 35. Regression 15: Clean up Test Data & Restore Baseline
            // ----------------------------------------------------------------
            await RunTestAsync("35. Clean up Test Data & Restore Baseline", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean created attendance records
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_AttendanceRecords WHERE AttendanceDate = '2026-11-10' OR CreatedBy = 'AUTOTEST' OR UpdatedBy = 'AUTOTEST';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean created assignments
                foreach (var id in createdAssignmentIds)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", id);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean created shifts
                foreach (var sId in createdShiftIds)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_WorkShifts WHERE ShiftID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", sId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean created employees
                foreach (var eId in createdEmployeeIds)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", eId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean audit test records
                using (var cmd = new SqlCommand("DELETE FROM dbo.AuditTrail WHERE TableName = 'GP_EmployeeShiftAssignments' AND UserID = 'AUTOTEST'", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Check final count matches baseline
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_EmployeeShiftAssignments;", con))
                {
                    var currentCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(currentCount == initialAssignmentCount, $"Expected count {initialAssignmentCount}, but found {currentCount}.");
                    Console.WriteLine($"   [Cleanup] Baseline restored to {currentCount} records.");
                }

                // Verify no dangling transactions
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
            _failures.Add($"CRITICAL HARNESS FAILURE: {ex.Message}");
            Console.WriteLine($"   [CRITICAL FAILURE] {ex}");
        }

        Console.WriteLine("\n==================================================================");
        Console.WriteLine($"Employee Shift Assignment Verification Complete: {_passedCount} PASSED, {_failedCount} FAILED");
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

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static string FindScriptPath(string relativePath)
    {
        var current = Directory.GetCurrentDirectory();
        while (!string.IsNullOrEmpty(current))
        {
            var target = Path.Combine(current, relativePath);
            if (File.Exists(target)) return target;

            var targetWithoutBackend = relativePath.StartsWith("backend/")
                ? Path.Combine(current, relativePath.Substring(8))
                : target;
            if (File.Exists(targetWithoutBackend)) return targetWithoutBackend;

            var parent = Directory.GetParent(current);
            current = parent?.FullName;
        }
        return relativePath;
    }

    private static async Task<bool> CheckTableExistsAsync(SqlConnection con, string tableName)
    {
        using var cmd = new SqlCommand("SELECT OBJECT_ID(@TableName, 'U');", con);
        cmd.Parameters.AddWithValue("@TableName", tableName);
        var result = await cmd.ExecuteScalarAsync();
        return result != null && result != DBNull.Value;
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
            await cmd.ExecuteNonQueryAsync();
        }
    }
}

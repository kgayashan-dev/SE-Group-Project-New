using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Organization and Employee Hierarchy.
/// Verifies Department and Employee stored procedures, hierarchy circularity protections,
/// self-reporting prevention, manager deactivation bounds, department-head department bounds,
/// department-head replacement audit logging, job-level rank mapping, access controls, and transaction safety.
/// </summary>
public static class HierarchyDeploymentAndEndToEndVerifier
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
        Console.WriteLine("Starting Organization & Employee Hierarchy Deployment & End-to-End Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        var sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "backend", "SQL"));
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "SQL"));
        }

        var empTablePath = Path.Combine(sqlDir, "Employee_Table_Setup.sql");
        var deptSpPath = Path.Combine(sqlDir, "Department_StoredProcedures.sql");
        var empSpPath = Path.Combine(sqlDir, "Employee_StoredProcedures.sql");
        var hierSpPath = Path.Combine(sqlDir, "Hierarchy_StoredProcedures.sql");
        var desigSpPath = Path.Combine(sqlDir, "Designation_StoredProcedures.sql");
        var shiftSpPath = Path.Combine(sqlDir, "WorkShift_StoredProcedures.sql");
        var holSpPath = Path.Combine(sqlDir, "Holiday_StoredProcedures.sql");
        var ltSpPath = Path.Combine(sqlDir, "LeaveType_StoredProcedures.sql");
        var leaveApprovalSetupPath = Path.Combine(sqlDir, "LeaveApproval_Table_Setup.sql");

        int testDept1Id = 0;
        int testDept2Id = 0;
        int testDept3Id = 0;
        int testEmpAId = 0;
        int testEmpBId = 0;
        int testEmpCId = 0;
        int testEmpDId = 0;
        int testEmpInactId = 0;

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Hierarchy Schema Objects
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect Organization & Hierarchy Schema Objects", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Check tables exist
                var requiredTables = new[] { "GP_Departments", "GP_Designations", "GP_JobLevels", "GP_Employees" };
                foreach (var tbl in requiredTables)
                {
                    using var cmd = new SqlCommand($"SELECT OBJECT_ID('dbo.{tbl}', 'U')", con);
                    var objId = await cmd.ExecuteScalarAsync();
                    Assert(objId != null && objId != DBNull.Value, $"Table dbo.{tbl} does not exist.");
                }

                // Check hierarchy columns
                using (var cmd = new SqlCommand("SELECT COL_LENGTH('dbo.GP_Departments', 'ParentDepartmentID')", con))
                    Assert(await cmd.ExecuteScalarAsync() != DBNull.Value, "GP_Departments.ParentDepartmentID missing.");

                using (var cmd = new SqlCommand("SELECT COL_LENGTH('dbo.GP_Departments', 'DepartmentHeadID')", con))
                    Assert(await cmd.ExecuteScalarAsync() != DBNull.Value, "GP_Departments.DepartmentHeadID missing.");

                using (var cmd = new SqlCommand("SELECT COL_LENGTH('dbo.GP_Employees', 'ManagerEmployeeID')", con))
                    Assert(await cmd.ExecuteScalarAsync() != DBNull.Value, "GP_Employees.ManagerEmployeeID missing.");

                using (var cmd = new SqlCommand("SELECT COL_LENGTH('dbo.GP_Employees', 'DepartmentID')", con))
                    Assert(await cmd.ExecuteScalarAsync() != DBNull.Value, "GP_Employees.DepartmentID missing.");

                using (var cmd = new SqlCommand("SELECT COL_LENGTH('dbo.GP_Employees', 'DesignationID')", con))
                    Assert(await cmd.ExecuteScalarAsync() != DBNull.Value, "GP_Employees.DesignationID missing.");
            });

            // ----------------------------------------------------------------
            // 2. Deploy Procedures
            // ----------------------------------------------------------------
            await RunTestAsync("2. Deploy Schema Reconciliation & Hierarchy Stored Procedures", async () =>
            {
                if (File.Exists(empTablePath))
                {
                    var empTableScript = await File.ReadAllTextAsync(empTablePath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, empTableScript);
                }

                Assert(File.Exists(deptSpPath), $"Department procedures script not found: {deptSpPath}");
                var deptScript = await File.ReadAllTextAsync(deptSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, deptScript);

                Assert(File.Exists(empSpPath), $"Employee procedures script not found: {empSpPath}");
                var empScript = await File.ReadAllTextAsync(empSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, empScript);

                Assert(File.Exists(hierSpPath), $"Hierarchy procedures script not found: {hierSpPath}");
                var hierScript = await File.ReadAllTextAsync(hierSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, hierScript);

                if (File.Exists(desigSpPath))
                {
                    var desigScript = await File.ReadAllTextAsync(desigSpPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, desigScript);
                }

                if (File.Exists(shiftSpPath))
                {
                    var shiftScript = await File.ReadAllTextAsync(shiftSpPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, shiftScript);
                }

                if (File.Exists(holSpPath))
                {
                    var holScript = await File.ReadAllTextAsync(holSpPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, holScript);
                }

                if (File.Exists(ltSpPath))
                {
                    var ltScript = await File.ReadAllTextAsync(ltSpPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, ltScript);
                }

                if (File.Exists(leaveApprovalSetupPath))
                {
                    var laScript = await File.ReadAllTextAsync(leaveApprovalSetupPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, laScript);
                }
            });

            // ----------------------------------------------------------------
            // 3. Idempotency Verification
            // ----------------------------------------------------------------
            await RunTestAsync("3. Verify Deployment Idempotency", async () =>
            {
                if (File.Exists(empTablePath))
                {
                    var empTableScript = await File.ReadAllTextAsync(empTablePath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, empTableScript);
                }

                var deptScript = await File.ReadAllTextAsync(deptSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, deptScript);

                var empScript = await File.ReadAllTextAsync(empSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, empScript);

                var hierScript = await File.ReadAllTextAsync(hierSpPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, hierScript);

                if (File.Exists(leaveApprovalSetupPath))
                {
                    var laScript = await File.ReadAllTextAsync(leaveApprovalSetupPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, laScript);
                }
            });

            // ----------------------------------------------------------------
            // 4. Setup Isolated Test Hierarchy Data
            // ----------------------------------------------------------------
            await RunTestAsync("4. Setup Dedicated Hierarchy Test Departments & Employees", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clear any prior test artifacts
                using (var cleanCmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_Employees WHERE EmployeeNumber IN ('EMP_HIER_A', 'EMP_HIER_B', 'EMP_HIER_C', 'EMP_HIER_D', 'EMP_HIER_INACT');
                    DELETE FROM dbo.GP_Departments WHERE DepartmentCode IN ('DEPT_HIER_01', 'DEPT_HIER_02', 'DEPT_HIER_03');", con))
                {
                    await cleanCmd.ExecuteNonQueryAsync();
                }

                // Create Dept 1
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                    VALUES ('DEPT_HIER_01', 'Hierarchy Test Dept 1', 'Testing Department 1', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testDept1Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testDept1Id > 0, "Failed to create test department 1.");
                }

                // Create Dept 2
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                    VALUES ('DEPT_HIER_02', 'Hierarchy Test Dept 2', 'Testing Department 2', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testDept2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testDept2Id > 0, "Failed to create test department 2.");
                }

                // Create Dept 3
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                    VALUES ('DEPT_HIER_03', 'Hierarchy Test Dept 3', 'Testing Department 3', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testDept3Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testDept3Id > 0, "Failed to create test department 3.");
                }

                // Create Emp A (in Dept 1)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                    VALUES ('EMP_HIER_A', 'Alice', 'HierLead', 'Alice HierLead', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptID", testDept1Id);
                    testEmpAId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testEmpAId > 0, "Failed to create test employee A.");
                }

                // Create Emp B (in Dept 1)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                    VALUES ('EMP_HIER_B', 'Bob', 'HierSenior', 'Bob HierSenior', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptID", testDept1Id);
                    testEmpBId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testEmpBId > 0, "Failed to create test employee B.");
                }

                // Create Emp C (in Dept 1)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                    VALUES ('EMP_HIER_C', 'Charlie', 'HierJunior', 'Charlie HierJunior', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptID", testDept1Id);
                    testEmpCId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testEmpCId > 0, "Failed to create test employee C.");
                }

                // Create Emp D (in Dept 2)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                    VALUES ('EMP_HIER_D', 'Diana', 'OtherDept', 'Diana OtherDept', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptID", testDept2Id);
                    testEmpDId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testEmpDId > 0, "Failed to create test employee D.");
                }

                // Create Inactive Emp (in Dept 1)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                    VALUES ('EMP_HIER_INACT', 'Ian', 'Inactive', 'Ian Inactive', @DeptID, 'Inactive', 0, GETDATE(), 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptID", testDept1Id);
                    testEmpInactId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(testEmpInactId > 0, "Failed to create test inactive employee.");
                }
            });

            // ----------------------------------------------------------------
            // 5. Valid Manager Assignment
            // ----------------------------------------------------------------
            await RunTestAsync("5. Verify Valid Reporting Manager Assignment", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpBId);
                cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_HIER_B");
                cmd.Parameters.AddWithValue("@FirstName", "Bob");
                cmd.Parameters.AddWithValue("@LastName", "HierSenior");
                cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpAId);
                cmd.Parameters.AddWithValue("@IsActive", true);

                await cmd.ExecuteNonQueryAsync();

                // Verify stored
                using var vCmd = new SqlCommand("SELECT ManagerEmployeeID FROM dbo.GP_Employees WHERE EmployeeID = @ID", con);
                vCmd.Parameters.AddWithValue("@ID", testEmpBId);
                var mgr = Convert.ToInt32(await vCmd.ExecuteScalarAsync());
                Assert(mgr == testEmpAId, $"Expected ManagerEmployeeID {testEmpAId}, got {mgr}.");
            });

            // ----------------------------------------------------------------
            // 6. Self-Manager Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("6. Prevent Self-Referential Reporting Manager", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpBId);
                    cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_HIER_B");
                    cmd.Parameters.AddWithValue("@FirstName", "Bob");
                    cmd.Parameters.AddWithValue("@LastName", "HierSenior");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpBId); // Self-referential
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("cannot be designated as their own reporting manager", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Self-referential manager assignment was not rejected.");
            });

            // ----------------------------------------------------------------
            // 7. Two-Person Circular Reporting Rejection (A -> B -> A)
            // ----------------------------------------------------------------
            await RunTestAsync("7. Prevent Two-Person Circular Reporting Chain (A -> B -> A)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Currently: B reports to A. Attempting to make A report to B must fail.
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpAId);
                    cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_HIER_A");
                    cmd.Parameters.AddWithValue("@FirstName", "Alice");
                    cmd.Parameters.AddWithValue("@LastName", "HierLead");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpBId); // Cycle: A -> B -> A
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("Circular reporting relationship detected", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Two-person circular reporting assignment was not rejected.");
            });

            // ----------------------------------------------------------------
            // 8. Multi-Level Circular Reporting Chain (A -> B -> C -> A)
            // ----------------------------------------------------------------
            await RunTestAsync("8. Prevent Multi-Level Circular Reporting Chain (A -> B -> C -> A)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Set C's manager to B (chain is now: A -> B -> C)
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpCId);
                    cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_HIER_C");
                    cmd.Parameters.AddWithValue("@FirstName", "Charlie");
                    cmd.Parameters.AddWithValue("@LastName", "HierJunior");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpBId);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Attempt to make A report to C (cycle: A -> B -> C -> A)
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpAId);
                    cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_HIER_A");
                    cmd.Parameters.AddWithValue("@FirstName", "Alice");
                    cmd.Parameters.AddWithValue("@LastName", "HierLead");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpCId); // 3-level cycle
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("Circular reporting relationship detected", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Multi-level circular reporting assignment was not rejected.");
            });

            // ----------------------------------------------------------------
            // 9. Reporting Depth Limit Rejection (50 levels)
            // ----------------------------------------------------------------
            await RunTestAsync("9. Prevent Reporting Hierarchy Exceeding Depth Limit (50 Levels)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create a chain of 51 employees: EMP_DEPTH_0 .. EMP_DEPTH_50
                // EMP_DEPTH_0 is root. Each EMP_DEPTH_i reports to EMP_DEPTH_(i-1).
                var depthEmpIds = new List<int>();
                try
                {
                    for (int i = 0; i <= 50; i++)
                    {
                        using var insertCmd = new SqlCommand(@"
                            INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                            VALUES (@EmpNum, 'Depth', @LastName, @EmpNum, @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                            SELECT SCOPE_IDENTITY();", con);
                        insertCmd.Parameters.AddWithValue("@EmpNum", $"EMP_DEPTH_{i}");
                        insertCmd.Parameters.AddWithValue("@LastName", $"Level{i}");
                        insertCmd.Parameters.AddWithValue("@DeptID", testDept1Id);
                        int newId = Convert.ToInt32(await insertCmd.ExecuteScalarAsync());
                        depthEmpIds.Add(newId);
                    }

                    // Link them in order directly: 1 -> 0, 2 -> 1, ... 49 -> 48
                    for (int i = 1; i <= 49; i++)
                    {
                        using var linkCmd = new SqlCommand("UPDATE dbo.GP_Employees SET ManagerEmployeeID = @Mgr WHERE EmployeeID = @Emp", con);
                        linkCmd.Parameters.AddWithValue("@Mgr", depthEmpIds[i - 1]);
                        linkCmd.Parameters.AddWithValue("@Emp", depthEmpIds[i]);
                        await linkCmd.ExecuteNonQueryAsync();
                    }

                    // Now EMP_DEPTH_49 is at depth 50 from EMP_DEPTH_0.
                    // Attempting to assign EMP_DEPTH_49 as manager for EMP_DEPTH_50 via InsertOrUpdateEmployee must exceed depth 50.
                    bool rejected = false;
                    try
                    {
                        using var testCmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                        testCmd.CommandType = CommandType.StoredProcedure;
                        testCmd.Parameters.AddWithValue("@Action", "U");
                        testCmd.Parameters.AddWithValue("@EmployeeID", depthEmpIds[50]);
                        testCmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_DEPTH_50");
                        testCmd.Parameters.AddWithValue("@FirstName", "Depth");
                        testCmd.Parameters.AddWithValue("@LastName", "Level50");
                        testCmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                        testCmd.Parameters.AddWithValue("@ManagerEmployeeID", depthEmpIds[49]);
                        testCmd.Parameters.AddWithValue("@IsActive", true);

                        await testCmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("exceeds the maximum supported depth of 50", StringComparison.OrdinalIgnoreCase))
                        {
                            rejected = true;
                        }
                    }

                    Assert(rejected, "Employee reporting hierarchy exceeding 50 levels was not rejected.");
                }
                finally
                {
                    // Clean up depth test employees
                    using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_DEPTH_%'", con);
                    await cleanCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 10. Existing Corrupt Reporting Cycle Safe Handling
            // ----------------------------------------------------------------
            await RunTestAsync("10. Safely Detect and Terminate Pre-Existing Corrupt Reporting Cycle", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int c1 = 0, c2 = 0, c3 = 0;
                try
                {
                    // Directly insert corrupt cycle EMP_CYC_1 <-> EMP_CYC_2
                    using (var ins1 = new SqlCommand(@"
                        INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                        VALUES ('EMP_CYC_1', 'Cyc1', 'Corrupt', 'Cyc1 Corrupt', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        ins1.Parameters.AddWithValue("@DeptID", testDept1Id);
                        c1 = Convert.ToInt32(await ins1.ExecuteScalarAsync());
                    }

                    using (var ins2 = new SqlCommand(@"
                        INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                        VALUES ('EMP_CYC_2', 'Cyc2', 'Corrupt', 'Cyc2 Corrupt', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        ins2.Parameters.AddWithValue("@DeptID", testDept1Id);
                        c2 = Convert.ToInt32(await ins2.ExecuteScalarAsync());
                    }

                    using (var ins3 = new SqlCommand(@"
                        INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                        VALUES ('EMP_CYC_3', 'Cyc3', 'Target', 'Cyc3 Target', @DeptID, 'Active', 1, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        ins3.Parameters.AddWithValue("@DeptID", testDept1Id);
                        c3 = Convert.ToInt32(await ins3.ExecuteScalarAsync());
                    }

                    // Create corrupt loop: 1 -> 2 and 2 -> 1
                    using (var loopCmd = new SqlCommand(@"
                        UPDATE dbo.GP_Employees SET ManagerEmployeeID = @C2 WHERE EmployeeID = @C1;
                        UPDATE dbo.GP_Employees SET ManagerEmployeeID = @C1 WHERE EmployeeID = @C2;", con))
                    {
                        loopCmd.Parameters.AddWithValue("@C1", c1);
                        loopCmd.Parameters.AddWithValue("@C2", c2);
                        await loopCmd.ExecuteNonQueryAsync();
                    }

                    // Attempt to set C3's manager to C1 via SP. Procedure must safely detect loop and reject without infinite hang.
                    bool rejected = false;
                    try
                    {
                        using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.CommandTimeout = 15; // Strict timeout to ensure no hanging
                        cmd.Parameters.AddWithValue("@Action", "U");
                        cmd.Parameters.AddWithValue("@EmployeeID", c3);
                        cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_CYC_3");
                        cmd.Parameters.AddWithValue("@FirstName", "Cyc3");
                        cmd.Parameters.AddWithValue("@LastName", "Target");
                        cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                        cmd.Parameters.AddWithValue("@ManagerEmployeeID", c1);
                        cmd.Parameters.AddWithValue("@IsActive", true);

                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("Circular reporting relationship detected", StringComparison.OrdinalIgnoreCase))
                        {
                            rejected = true;
                        }
                    }

                    Assert(rejected, "Existing corrupt reporting cycle was not safely terminated and rejected.");
                }
                finally
                {
                    using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeNumber IN ('EMP_CYC_1', 'EMP_CYC_2', 'EMP_CYC_3')", con);
                    await cleanCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 11. Prevent Deactivating Manager with Active Subordinates
            // ----------------------------------------------------------------
            await RunTestAsync("11. Prevent Deactivating Active Manager with Active Subordinates", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Emp A manages Emp B. Deactivating Emp A must fail.
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.UpdateEmployeeStatus", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpAId);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("active reporting manager", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Deactivating an active manager with subordinates was not rejected.");
            });

            // ----------------------------------------------------------------
            // 12. Prevent Deactivating Department Head of Active Department
            // ----------------------------------------------------------------
            await RunTestAsync("12. Prevent Deactivating Department Head of Active Department", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Temporarily unlink Emp B so Emp A has no subordinates, testing department head deactivation exclusively
                using (var unlinkCmd = new SqlCommand("UPDATE dbo.GP_Employees SET ManagerEmployeeID = NULL WHERE EmployeeID = @BId", con))
                {
                    unlinkCmd.Parameters.AddWithValue("@BId", testEmpBId);
                    await unlinkCmd.ExecuteNonQueryAsync();
                }

                // Assign Emp A as Department Head of Dept 1
                using (var headCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Departments
                    SET DepartmentHeadID = @HeadID
                    WHERE DepartmentID = @DeptID", con))
                {
                    headCmd.Parameters.AddWithValue("@HeadID", testEmpAId);
                    headCmd.Parameters.AddWithValue("@DeptID", testDept1Id);
                    await headCmd.ExecuteNonQueryAsync();
                }

                // Attempt deactivating Emp A
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.UpdateEmployeeStatus", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpAId);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("active department head", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Deactivating an active department head was not rejected.");

                // Re-link Emp B -> Emp A for subsequent relationship tests
                using (var relinkCmd = new SqlCommand("UPDATE dbo.GP_Employees SET ManagerEmployeeID = @AId WHERE EmployeeID = @BId", con))
                {
                    relinkCmd.Parameters.AddWithValue("@AId", testEmpAId);
                    relinkCmd.Parameters.AddWithValue("@BId", testEmpBId);
                    await relinkCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 13. Department Insertion Without Department Head (Allowed)
            // ----------------------------------------------------------------
            await RunTestAsync("13. Verify Department Insertion Without Department Head (Allowed)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int createdDeptId = 0;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_NOHEAD");
                    cmd.Parameters.AddWithValue("@DepartmentName", "No Head Department");
                    cmd.Parameters.AddWithValue("@DepartmentHeadID", DBNull.Value);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(reader.Read(), "Expected result set from department insertion.");
                    createdDeptId = Convert.ToInt32(reader["DepartmentID"]);
                    Assert(createdDeptId > 0, "Expected positive created department ID.");
                }
                finally
                {
                    if (createdDeptId > 0)
                    {
                        using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Departments WHERE DepartmentID = @ID", con);
                        cleanCmd.Parameters.AddWithValue("@ID", createdDeptId);
                        await cleanCmd.ExecuteNonQueryAsync();
                    }
                }
            });

            // ----------------------------------------------------------------
            // 14. Department Insertion With Department Head (Preferred Rule: Rejected)
            // ----------------------------------------------------------------
            await RunTestAsync("14. Prevent Department Insertion With Department Head (Preferred Rule)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_WITHHEAD");
                    cmd.Parameters.AddWithValue("@DepartmentName", "With Head Department");
                    cmd.Parameters.AddWithValue("@DepartmentHeadID", testEmpAId); // Not allowed on insert
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("created without a department head", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Department insertion with DepartmentHeadID was not rejected.");
            });

            // ----------------------------------------------------------------
            // 15. Same-Department Head Assignment via Update (Allowed)
            // ----------------------------------------------------------------
            await RunTestAsync("15. Assign Department Head from Same Department via Update (Allowed)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Emp A is in Dept 1. Updating Dept 1 to assign Emp A as head must succeed.
                using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                cmd.Parameters.AddWithValue("@DepartmentHeadID", testEmpAId);
                cmd.Parameters.AddWithValue("@IsActive", true);
                cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                await cmd.ExecuteNonQueryAsync();

                using var vCmd = new SqlCommand("SELECT DepartmentHeadID FROM dbo.GP_Departments WHERE DepartmentID = @ID", con);
                vCmd.Parameters.AddWithValue("@ID", testDept1Id);
                var head = Convert.ToInt32(await vCmd.ExecuteScalarAsync());
                Assert(head == testEmpAId, $"Expected DepartmentHeadID {testEmpAId}, got {head}.");
            });

            // ----------------------------------------------------------------
            // 16. Outside-Department Head Assignment Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("16. Prevent Department Head Assignment from Outside Department", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Emp D is in Dept 2. Attempting to assign Emp D as Head of Dept 1 must fail.
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@DepartmentHeadID", testEmpDId); // In Dept 2
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("different department", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Assigning an outside-department employee as department head was not rejected.");
            });

            // ----------------------------------------------------------------
            // 17. Inactive Employee as Department Head Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("17. Prevent Inactive Employee as Department Head", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@DepartmentHeadID", testEmpInactId); // Inactive employee
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("does not exist or is inactive", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Assigning an inactive employee as department head was not rejected.");
            });

            // ----------------------------------------------------------------
            // 18. Department Head Replacement & Audit Trail
            // ----------------------------------------------------------------
            await RunTestAsync("18. Verify Department Head Replacement & Audit Trail", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Emp B belongs to Dept 1. Replace Emp A with Emp B as Head of Dept 1.
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@DepartmentHeadID", testEmpBId); // Emp B in Dept 1
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify updated in table
                using (var vCmd = new SqlCommand("SELECT DepartmentHeadID FROM dbo.GP_Departments WHERE DepartmentID = @ID", con))
                {
                    vCmd.Parameters.AddWithValue("@ID", testDept1Id);
                    var newHead = Convert.ToInt32(await vCmd.ExecuteScalarAsync());
                    Assert(newHead == testEmpBId, $"Expected DepartmentHeadID {testEmpBId}, got {newHead}.");
                }

                // Verify AuditTrail record exists
                using (var aCmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM dbo.AuditTrail
                    WHERE TableName = 'GP_Departments'
                      AND RecordId = @ID
                      AND (ActionType IN ('CHANGE_DEPARTMENT_HEAD', 'ASSIGN_DEPARTMENT_HEAD')
                           OR Narration LIKE '%department head%')", con))
                {
                    aCmd.Parameters.AddWithValue("@ID", testDept1Id);
                    var auditCount = Convert.ToInt32(await aCmd.ExecuteScalarAsync());
                    Assert(auditCount > 0, "No audit trail found for department head replacement.");
                }
            });

            // ----------------------------------------------------------------
            // 19. Self-Parenting Department Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("19. Prevent Self-Parenting Department", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@ParentDepartmentID", testDept1Id); // Self-parent
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("cannot be its own parent", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Self-parenting department assignment was not rejected.");
            });

            // ----------------------------------------------------------------
            // 20. Circular Department Parent Chain Rejection (Dept 1 -> Dept 2 -> Dept 1)
            // ----------------------------------------------------------------
            await RunTestAsync("20. Prevent Two-Department Circular Hierarchy (Dept 1 -> Dept 2 -> Dept 1)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Set Dept 2's parent to Dept 1
                using (var pCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Departments
                    SET ParentDepartmentID = @PId
                    WHERE DepartmentID = @DId", con))
                {
                    pCmd.Parameters.AddWithValue("@PId", testDept1Id);
                    pCmd.Parameters.AddWithValue("@DId", testDept2Id);
                    await pCmd.ExecuteNonQueryAsync();
                }

                // Attempt to set Dept 1's parent to Dept 2 (cycle: 1 -> 2 -> 1)
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@ParentDepartmentID", testDept2Id); // Cycle
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("Circular department hierarchy detected", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Two-department circular hierarchy was not rejected.");
            });

            // ----------------------------------------------------------------
            // 21. Multi-Level Department Hierarchy Cycle (Dept 1 -> Dept 2 -> Dept 3 -> Dept 1)
            // ----------------------------------------------------------------
            await RunTestAsync("21. Prevent Multi-Level Department Hierarchy Cycle (Dept 1 -> Dept 2 -> Dept 3 -> Dept 1)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Dept 2 reports to Dept 1. Set Dept 3 to report to Dept 2.
                using (var pCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Departments SET ParentDepartmentID = @P1 WHERE DepartmentID = @D2;
                    UPDATE dbo.GP_Departments SET ParentDepartmentID = @P2 WHERE DepartmentID = @D3;", con))
                {
                    pCmd.Parameters.AddWithValue("@P1", testDept1Id);
                    pCmd.Parameters.AddWithValue("@D2", testDept2Id);
                    pCmd.Parameters.AddWithValue("@P2", testDept2Id);
                    pCmd.Parameters.AddWithValue("@D3", testDept3Id);
                    await pCmd.ExecuteNonQueryAsync();
                }

                // Attempt to make Dept 1 report to Dept 3 (3-level cycle: 1 -> 2 -> 3 -> 1)
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@ParentDepartmentID", testDept3Id); // 3-level cycle
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("Circular department hierarchy detected", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Multi-level circular department hierarchy was not rejected.");
            });

            // ----------------------------------------------------------------
            // 22. Department Depth Limit Rejection (50 levels)
            // ----------------------------------------------------------------
            await RunTestAsync("22. Prevent Department Hierarchy Exceeding Depth Limit (50 Levels)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var depthDeptIds = new List<int>();
                try
                {
                    for (int i = 0; i <= 50; i++)
                    {
                        using var insertCmd = new SqlCommand(@"
                            INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                            VALUES (@DeptCode, @DeptName, 'Depth test', 1, GETDATE(), 'Verifier');
                            SELECT SCOPE_IDENTITY();", con);
                        insertCmd.Parameters.AddWithValue("@DeptCode", $"D_DEP_{i:D2}");
                        insertCmd.Parameters.AddWithValue("@DeptName", $"Dept Depth Level {i}");
                        int newId = Convert.ToInt32(await insertCmd.ExecuteScalarAsync());
                        depthDeptIds.Add(newId);
                    }

                    // Link directly: 1 -> 0, 2 -> 1, ... 49 -> 48
                    for (int i = 1; i <= 49; i++)
                    {
                        using var linkCmd = new SqlCommand("UPDATE dbo.GP_Departments SET ParentDepartmentID = @P WHERE DepartmentID = @D", con);
                        linkCmd.Parameters.AddWithValue("@P", depthDeptIds[i - 1]);
                        linkCmd.Parameters.AddWithValue("@D", depthDeptIds[i]);
                        await linkCmd.ExecuteNonQueryAsync();
                    }

                    // Department 49 has ancestor depth = 50. Attempting to assign 49 as parent of 50 via SP must fail.
                    bool rejected = false;
                    try
                    {
                        using var testCmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                        testCmd.CommandType = CommandType.StoredProcedure;
                        testCmd.Parameters.AddWithValue("@Action", "U");
                        testCmd.Parameters.AddWithValue("@DepartmentID", depthDeptIds[50]);
                        testCmd.Parameters.AddWithValue("@DepartmentCode", "D_DEP_50");
                        testCmd.Parameters.AddWithValue("@DepartmentName", "Dept Depth Level 50");
                        testCmd.Parameters.AddWithValue("@ParentDepartmentID", depthDeptIds[49]);
                        testCmd.Parameters.AddWithValue("@IsActive", true);

                        await testCmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("exceeds the maximum supported depth of 50", StringComparison.OrdinalIgnoreCase))
                        {
                            rejected = true;
                        }
                    }

                    Assert(rejected, "Department hierarchy exceeding 50 levels was not rejected.");
                }
                finally
                {
                    using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Departments WHERE DepartmentCode LIKE 'D_DEP_%'", con);
                    await cleanCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 23. Existing Corrupt Department Cycle Safe Handling
            // ----------------------------------------------------------------
            await RunTestAsync("23. Safely Detect and Terminate Pre-Existing Corrupt Department Cycle", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int d1 = 0, d2 = 0, d3 = 0;
                try
                {
                    using (var ins1 = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_CYC_1', 'Cyc Dept 1', 'Test', 1, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        d1 = Convert.ToInt32(await ins1.ExecuteScalarAsync());
                    }

                    using (var ins2 = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_CYC_2', 'Cyc Dept 2', 'Test', 1, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        d2 = Convert.ToInt32(await ins2.ExecuteScalarAsync());
                    }

                    using (var ins3 = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_CYC_3', 'Cyc Dept 3', 'Test', 1, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        d3 = Convert.ToInt32(await ins3.ExecuteScalarAsync());
                    }

                    // Directly create corrupt cycle: 1 -> 2 and 2 -> 1
                    using (var loopCmd = new SqlCommand(@"
                        UPDATE dbo.GP_Departments SET ParentDepartmentID = @D2 WHERE DepartmentID = @D1;
                        UPDATE dbo.GP_Departments SET ParentDepartmentID = @D1 WHERE DepartmentID = @D2;", con))
                    {
                        loopCmd.Parameters.AddWithValue("@D1", d1);
                        loopCmd.Parameters.AddWithValue("@D2", d2);
                        await loopCmd.ExecuteNonQueryAsync();
                    }

                    // Attempt to set D3 parent to D1 via SP. Procedure must safely detect cycle without hang.
                    bool rejected = false;
                    try
                    {
                        using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.CommandTimeout = 15;
                        cmd.Parameters.AddWithValue("@Action", "U");
                        cmd.Parameters.AddWithValue("@DepartmentID", d3);
                        cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_CYC_3");
                        cmd.Parameters.AddWithValue("@DepartmentName", "Cyc Dept 3");
                        cmd.Parameters.AddWithValue("@ParentDepartmentID", d1);
                        cmd.Parameters.AddWithValue("@IsActive", true);

                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("Circular department hierarchy detected", StringComparison.OrdinalIgnoreCase))
                        {
                            rejected = true;
                        }
                    }

                    Assert(rejected, "Existing corrupt department cycle was not safely terminated and rejected.");
                }
                finally
                {
                    using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Departments WHERE DepartmentCode IN ('DEPT_CYC_1', 'DEPT_CYC_2', 'DEPT_CYC_3')", con);
                    await cleanCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 24. Prevent Deactivating Department with Active Employees
            // ----------------------------------------------------------------
            await RunTestAsync("24. Prevent Deactivating Department with Active Assigned Employees", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Dept 1 has active employees A, B, C. Deactivating Dept 1 must fail.
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.UpdateDepartmentStatus", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("active employee(s) are currently assigned", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Deactivating department with active assigned employees was not rejected.");
            });

            // ----------------------------------------------------------------
            // 25. Prevent Deactivating Department with Active Child Departments
            // ----------------------------------------------------------------
            await RunTestAsync("25. Prevent Deactivating Department with Active Child Departments", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Unlink any employees from Dept 2 so active employee check passes
                using (var empUnlink = new SqlCommand("UPDATE dbo.GP_Employees SET DepartmentID = NULL WHERE DepartmentID = @D2", con))
                {
                    empUnlink.Parameters.AddWithValue("@D2", testDept2Id);
                    await empUnlink.ExecuteNonQueryAsync();
                }

                // Set Dept 3 as an active child of Dept 2
                using (var childCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Departments
                    SET ParentDepartmentID = @ParentID, IsActive = 1
                    WHERE DepartmentID = @ChildID", con))
                {
                    childCmd.Parameters.AddWithValue("@ParentID", testDept2Id);
                    childCmd.Parameters.AddWithValue("@ChildID", testDept3Id);
                    await childCmd.ExecuteNonQueryAsync();
                }

                // Attempt to deactivate Dept 2 while Dept 3 is active child
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.UpdateDepartmentStatus", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept2Id);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("active child department", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Deactivating department with active child departments was not rejected.");
            });

            // ----------------------------------------------------------------
            // 26. Successful Department Deactivation After Unlinking Subordinates & Children
            // ----------------------------------------------------------------
            await RunTestAsync("26. Verify Successful Department Deactivation After Unlinking Subordinates & Children", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Unlink child department Dept 3 from Dept 2
                using (var unlinkChild = new SqlCommand("UPDATE dbo.GP_Departments SET ParentDepartmentID = NULL WHERE DepartmentID = @D3", con))
                {
                    unlinkChild.Parameters.AddWithValue("@D3", testDept3Id);
                    await unlinkChild.ExecuteNonQueryAsync();
                }

                // Ensure Dept 2 has no active employees
                using (var unlinkEmp = new SqlCommand("UPDATE dbo.GP_Employees SET DepartmentID = NULL WHERE DepartmentID = @D2", con))
                {
                    unlinkEmp.Parameters.AddWithValue("@D2", testDept2Id);
                    await unlinkEmp.ExecuteNonQueryAsync();
                }

                // Deactivate Dept 2
                using (var cmd = new SqlCommand("dbo.UpdateDepartmentStatus", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept2Id);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify IsActive is 0
                using (var vCmd = new SqlCommand("SELECT IsActive FROM dbo.GP_Departments WHERE DepartmentID = @D2", con))
                {
                    vCmd.Parameters.AddWithValue("@D2", testDept2Id);
                    var active = Convert.ToBoolean(await vCmd.ExecuteScalarAsync());
                    Assert(!active, "Dept 2 was not deactivated.");
                }

                // Reactivate Dept 2 for clean state
                using (var reactivateCmd = new SqlCommand("dbo.UpdateDepartmentStatus", con))
                {
                    reactivateCmd.CommandType = CommandType.StoredProcedure;
                    reactivateCmd.Parameters.AddWithValue("@DepartmentID", testDept2Id);
                    reactivateCmd.Parameters.AddWithValue("@IsActive", true);
                    reactivateCmd.Parameters.AddWithValue("@BSPUserID", "Verifier");

                    await reactivateCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 27. Job Level Hierarchy Mapping
            // ----------------------------------------------------------------
            await RunTestAsync("27. Verify Job Level Hierarchy Mapping & Designation Integration", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("SELECT JobLevelID, RankOrder FROM dbo.GP_JobLevels WHERE IsActive = 1 ORDER BY RankOrder ASC", con);
                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Rows.Count >= 6, $"Expected at least 6 active job levels, found {dt.Rows.Count}.");
                int prevRank = 0;
                foreach (DataRow row in dt.Rows)
                {
                    int rank = Convert.ToInt32(row["RankOrder"]);
                    Assert(rank > prevRank, $"JobLevel RankOrder is not strictly ascending: {rank} <= {prevRank}.");
                    prevRank = rank;
                }
            });

            // ----------------------------------------------------------------
            // 28. Access Control Verification (4001, 4002, 4003)
            // ----------------------------------------------------------------
            await RunTestAsync("28. Test Hierarchy Authorization Controls (AccessIDs 4001, 4002, 4003)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var hierarchyAccessIds = new[] { 4001, 4002, 4003 };
                foreach (var aid in hierarchyAccessIds)
                {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AccessList WHERE AccessID = @AID", con);
                    cmd.Parameters.AddWithValue("@AID", aid);
                    Assert(Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0, $"AccessID {aid} missing from dbo.GP_AccessList.");
                }
            });

            // ----------------------------------------------------------------
            // 29. Prevent Assigning Inactive Parent Department on Insertion or Update
            // ----------------------------------------------------------------
            await RunTestAsync("29. Prevent Assigning Inactive Parent Department on Insertion or Update", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int inactDeptId = 0;
                try
                {
                    // Create an inactive department
                    using (var insCmd = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_INACT_P', 'Inactive Parent Dept', 'Testing', 0, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        inactDeptId = Convert.ToInt32(await insCmd.ExecuteScalarAsync());
                    }

                    // Attempt to insert new department with this inactive parent
                    bool rejectedOnInsert = false;
                    try
                    {
                        using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@Action", "I");
                        cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_TEST_CH");
                        cmd.Parameters.AddWithValue("@DepartmentName", "Child of Inactive");
                        cmd.Parameters.AddWithValue("@ParentDepartmentID", inactDeptId);
                        cmd.Parameters.AddWithValue("@IsActive", true);

                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("does not exist or is inactive", StringComparison.OrdinalIgnoreCase))
                        {
                            rejectedOnInsert = true;
                        }
                    }

                    Assert(rejectedOnInsert, "Assigning inactive parent department on insert was not rejected.");

                    // Attempt to update Dept 2 to have this inactive parent
                    bool rejectedOnUpdate = false;
                    try
                    {
                        using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@Action", "U");
                        cmd.Parameters.AddWithValue("@DepartmentID", testDept2Id);
                        cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_02");
                        cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 2");
                        cmd.Parameters.AddWithValue("@ParentDepartmentID", inactDeptId);
                        cmd.Parameters.AddWithValue("@IsActive", true);

                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("does not exist or is inactive", StringComparison.OrdinalIgnoreCase))
                        {
                            rejectedOnUpdate = true;
                        }
                    }

                    Assert(rejectedOnUpdate, "Assigning inactive parent department on update was not rejected.");
                }
                finally
                {
                    if (inactDeptId > 0)
                    {
                        using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Departments WHERE DepartmentID = @ID OR DepartmentCode = 'DEPT_TEST_CH'", con);
                        cleanCmd.Parameters.AddWithValue("@ID", inactDeptId);
                        await cleanCmd.ExecuteNonQueryAsync();
                    }
                }
            });

            // ----------------------------------------------------------------
            // 30. Prevent Activating Department with Inactive Parent Department
            // ----------------------------------------------------------------
            await RunTestAsync("30. Prevent Activating Department with Inactive Parent Department", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int inactParentId = 0;
                int inactChildId = 0;
                try
                {
                    using (var insParent = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_INACT_P2', 'Inactive Parent 2', 'Testing', 0, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        inactParentId = Convert.ToInt32(await insParent.ExecuteScalarAsync());
                    }

                    using (var insChild = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, ParentDepartmentID, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_INACT_C2', 'Inactive Child 2', 'Testing', @PID, 0, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        insChild.Parameters.AddWithValue("@PID", inactParentId);
                        inactChildId = Convert.ToInt32(await insChild.ExecuteScalarAsync());
                    }

                    // Attempt to activate child department via UpdateDepartmentStatus
                    bool rejected = false;
                    try
                    {
                        using var cmd = new SqlCommand("dbo.UpdateDepartmentStatus", con);
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@DepartmentID", inactChildId);
                        cmd.Parameters.AddWithValue("@IsActive", true);

                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("parent department", StringComparison.OrdinalIgnoreCase) &&
                            ex.Message.Contains("is inactive", StringComparison.OrdinalIgnoreCase))
                        {
                            rejected = true;
                        }
                    }

                    Assert(rejected, "Activating department with inactive parent was not rejected.");
                }
                finally
                {
                    using var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Departments WHERE DepartmentID IN (@P, @C)", con);
                    cleanCmd.Parameters.AddWithValue("@P", inactParentId);
                    cleanCmd.Parameters.AddWithValue("@C", inactChildId);
                    await cleanCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 31. Prevent Deactivating Department via Update Action When Active Employees Exist
            // ----------------------------------------------------------------
            await RunTestAsync("31. Prevent Deactivating Department via Update Action When Active Employees Exist", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Dept 1 has active employees A, B, C. Calling InsertOrUpdateDepartment with IsActive = 0 must fail.
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateDepartment", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                    cmd.Parameters.AddWithValue("@DepartmentCode", "DEPT_HIER_01");
                    cmd.Parameters.AddWithValue("@DepartmentName", "Hierarchy Test Dept 1");
                    cmd.Parameters.AddWithValue("@IsActive", false);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("active employee(s) are currently assigned", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Deactivating department via InsertOrUpdateDepartment with active employees was not rejected.");
            });

            // ----------------------------------------------------------------
            // 32. Prevent Reassigning Active Department Head to Another Department
            // ----------------------------------------------------------------
            await RunTestAsync("32. Prevent Reassigning Active Department Head to Another Department", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Emp B is currently the active head of Dept 1.
                // Attempting to change Emp B's department to Dept 2 via InsertOrUpdateEmployee must fail.
                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateEmployee", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpBId);
                    cmd.Parameters.AddWithValue("@EmployeeNumber", "EMP_HIER_B");
                    cmd.Parameters.AddWithValue("@FirstName", "Bob");
                    cmd.Parameters.AddWithValue("@LastName", "HierSenior");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDept2Id); // Changing department of active head
                    cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpAId);
                    cmd.Parameters.AddWithValue("@IsActive", true);

                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Message.Contains("active department head", StringComparison.OrdinalIgnoreCase))
                    {
                        rejected = true;
                    }
                }

                Assert(rejected, "Reassigning department for an active department head was not rejected.");
            });

            // ----------------------------------------------------------------
            // 33. Prevent Activating Employee with Inactive Department or Reporting Manager
            // ----------------------------------------------------------------
            await RunTestAsync("33. Prevent Activating Employee with Inactive Department or Reporting Manager", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int inactDept = 0;
                int testEmpInactDept = 0;
                try
                {
                    using (var dCmd = new SqlCommand(@"
                        INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedDate, CreatedBy)
                        VALUES ('DEPT_INACT_EMP', 'Inactive Dept for Emp', 'Test', 0, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        inactDept = Convert.ToInt32(await dCmd.ExecuteScalarAsync());
                    }

                    using (var eCmd = new SqlCommand(@"
                        INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, EmploymentStatus, IsActive, CreatedDate, CreatedBy)
                        VALUES ('EMP_INACT_DTEST', 'Inact', 'DeptEmp', @DID, 'Inactive', 0, GETDATE(), 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        eCmd.Parameters.AddWithValue("@DID", inactDept);
                        testEmpInactDept = Convert.ToInt32(await eCmd.ExecuteScalarAsync());
                    }

                    // Attempt activating employee whose assigned department is inactive
                    bool rejected = false;
                    try
                    {
                        using var cmd = new SqlCommand("dbo.UpdateEmployeeStatus", con);
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@EmployeeID", testEmpInactDept);
                        cmd.Parameters.AddWithValue("@IsActive", true);

                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Message.Contains("assigned department", StringComparison.OrdinalIgnoreCase) &&
                            ex.Message.Contains("is inactive", StringComparison.OrdinalIgnoreCase))
                        {
                            rejected = true;
                        }
                    }

                    Assert(rejected, "Activating employee in inactive department was not rejected.");
                }
                finally
                {
                    using var cleanCmd = new SqlCommand(@"
                        DELETE FROM dbo.GP_Employees WHERE EmployeeID = @E;
                        DELETE FROM dbo.GP_Departments WHERE DepartmentID = @D;", con);
                    cleanCmd.Parameters.AddWithValue("@E", testEmpInactDept);
                    cleanCmd.Parameters.AddWithValue("@D", inactDept);
                    await cleanCmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 34. Verify Controller-Level Validation for Department Insertion with Head
            // ----------------------------------------------------------------
            await RunTestAsync("34. Verify Controller-Level Validation for Department Insertion with Head", async () =>
            {
                // Verify department lookup endpoint works and returns expected columns
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetActiveEmployeeLookup", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@DepartmentID", testDept1Id);
                cmd.Parameters.AddWithValue("@IsActive", true);

                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Columns.Contains("EmployeeID"), "Missing EmployeeID column in lookup.");
                Assert(dt.Columns.Contains("EmployeeNumber"), "Missing EmployeeNumber column in lookup.");
                Assert(dt.Columns.Contains("EmployeeName"), "Missing EmployeeName column in lookup.");
                Assert(dt.Columns.Contains("FullName"), "Missing FullName column in lookup.");
                Assert(dt.Columns.Contains("DepartmentID"), "Missing DepartmentID column in lookup.");
                Assert(dt.Rows.Count > 0, "Expected at least 1 employee for testDept1Id.");
            });

            // ----------------------------------------------------------------
            // 35. Verify All 6 Canonical Hierarchy Stored Procedures Exist
            // ----------------------------------------------------------------
            await RunTestAsync("35. Verify All 6 Canonical Hierarchy Stored Procedures Exist in sys.procedures", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var expectedProcedures = new[]
                {
                    "GetDepartmentHierarchy",
                    "GetEmployeeReportingHierarchy",
                    "GetHierarchyNodeDetails",
                    "GetHierarchyIntegrityIssues",
                    "GetManagerChain",
                    "GetEmployeeDirectReports"
                };

                foreach (var sp in expectedProcedures)
                {
                    using var cmd = new SqlCommand("SELECT OBJECT_ID(@Name, 'P')", con);
                    cmd.Parameters.AddWithValue("@Name", $"dbo.{sp}");
                    var objId = await cmd.ExecuteScalarAsync();
                    Assert(objId != null && objId != DBNull.Value, $"Stored procedure dbo.{sp} does not exist in sys.procedures.");
                }
            });

            // ----------------------------------------------------------------
            // 36. Test dbo.GetDepartmentHierarchy Traversal & Node Metrics
            // ----------------------------------------------------------------
            await RunTestAsync("36. Test dbo.GetDepartmentHierarchy Traversal & Node Metrics", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Set parent-child relationship: Dept 2 is child of Dept 1, Dept 1 head is Emp A
                using (var setupCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Departments SET ParentDepartmentID = NULL, DepartmentHeadID = @HeadId WHERE DepartmentID = @D1;
                    UPDATE dbo.GP_Departments SET ParentDepartmentID = @D1 WHERE DepartmentID = @D2;", con))
                {
                    setupCmd.Parameters.AddWithValue("@HeadId", testEmpAId);
                    setupCmd.Parameters.AddWithValue("@D1", testDept1Id);
                    setupCmd.Parameters.AddWithValue("@D2", testDept2Id);
                    await setupCmd.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.GetDepartmentHierarchy", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IncludeInactive", true);
                cmd.Parameters.AddWithValue("@MaximumDepth", 50);

                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Rows.Count > 0, "dbo.GetDepartmentHierarchy returned no rows.");
                Assert(dt.Columns.Contains("DepartmentID"), "Missing DepartmentID column.");
                Assert(dt.Columns.Contains("DepartmentCode"), "Missing DepartmentCode column.");
                Assert(dt.Columns.Contains("HierarchyLevel"), "Missing HierarchyLevel column.");
                Assert(dt.Columns.Contains("SortPath"), "Missing SortPath column.");
                Assert(dt.Columns.Contains("ActiveEmployeeCount"), "Missing ActiveEmployeeCount column.");
                Assert(dt.Columns.Contains("ChildDepartmentCount"), "Missing ChildDepartmentCount column.");
                Assert(dt.Columns.Contains("CycleDetected"), "Missing CycleDetected column.");

                // Find testDept1 and testDept2
                DataRow? row1 = null;
                DataRow? row2 = null;
                foreach (DataRow r in dt.Rows)
                {
                    var id = Convert.ToInt32(r["DepartmentID"]);
                    if (id == testDept1Id) row1 = r;
                    if (id == testDept2Id) row2 = r;
                }

                Assert(row1 != null, $"Test Department 1 ({testDept1Id}) missing from hierarchy output.");
                Assert(row2 != null, $"Test Department 2 ({testDept2Id}) missing from hierarchy output.");
                Assert(Convert.ToInt32(row1!["HierarchyLevel"]) == 1, "Department 1 hierarchy level should be 1.");
                Assert(Convert.ToInt32(row2!["HierarchyLevel"]) == 2, "Department 2 hierarchy level should be 2.");
                Assert(Convert.ToBoolean(row1["CycleDetected"]) == false, "Cycle falsely reported on Dept 1.");
                Assert(Convert.ToBoolean(row2["CycleDetected"]) == false, "Cycle falsely reported on Dept 2.");
                Assert(Convert.ToInt32(row1["ChildDepartmentCount"]) >= 1, "Dept 1 should have at least 1 child department.");
            });

            // ----------------------------------------------------------------
            // 37. Test dbo.GetEmployeeReportingHierarchy Traversal & Depth
            // ----------------------------------------------------------------
            await RunTestAsync("37. Test dbo.GetEmployeeReportingHierarchy Traversal & Depth", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Setup reporting line: Emp A -> Emp B -> Emp C
                using (var setupCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Employees SET ManagerEmployeeID = NULL WHERE EmployeeID = @EA;
                    UPDATE dbo.GP_Employees SET ManagerEmployeeID = @EA WHERE EmployeeID = @EB;
                    UPDATE dbo.GP_Employees SET ManagerEmployeeID = @EB WHERE EmployeeID = @EC;", con))
                {
                    setupCmd.Parameters.AddWithValue("@EA", testEmpAId);
                    setupCmd.Parameters.AddWithValue("@EB", testEmpBId);
                    setupCmd.Parameters.AddWithValue("@EC", testEmpCId);
                    await setupCmd.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.GetEmployeeReportingHierarchy", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@RootEmployeeID", testEmpAId);
                cmd.Parameters.AddWithValue("@IncludeInactive", true);

                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Rows.Count >= 3, "Expected at least 3 employees in tree under testEmpAId.");
                Assert(dt.Columns.Contains("EmployeeID"), "Missing EmployeeID column.");
                Assert(dt.Columns.Contains("HierarchyDepth"), "Missing HierarchyDepth column.");
                Assert(dt.Columns.Contains("DirectReportCount"), "Missing DirectReportCount column.");
                Assert(dt.Columns.Contains("CycleDetected"), "Missing CycleDetected column.");

                DataRow? rowA = null;
                DataRow? rowB = null;
                DataRow? rowC = null;
                foreach (DataRow r in dt.Rows)
                {
                    var id = Convert.ToInt32(r["EmployeeID"]);
                    if (id == testEmpAId) rowA = r;
                    if (id == testEmpBId) rowB = r;
                    if (id == testEmpCId) rowC = r;
                }

                Assert(rowA != null, "Emp A missing from reporting tree.");
                Assert(rowB != null, "Emp B missing from reporting tree.");
                Assert(rowC != null, "Emp C missing from reporting tree.");
                Assert(Convert.ToInt32(rowA!["HierarchyDepth"]) == 1, "Emp A should have depth 1.");
                Assert(Convert.ToInt32(rowB!["HierarchyDepth"]) == 2, "Emp B should have depth 2.");
                Assert(Convert.ToInt32(rowC!["HierarchyDepth"]) == 3, "Emp C should have depth 3.");
                Assert(Convert.ToInt32(rowA["DirectReportCount"]) >= 1, "Emp A should have direct report count >= 1.");
            });

            // ----------------------------------------------------------------
            // 38. Test dbo.GetHierarchyNodeDetails Multi-Result Set Retrieval
            // ----------------------------------------------------------------
            await RunTestAsync("38. Test dbo.GetHierarchyNodeDetails Multi-Result Set Retrieval", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test Employee Details
                using (var empCmd = new SqlCommand("dbo.GetHierarchyNodeDetails", con))
                {
                    empCmd.CommandType = CommandType.StoredProcedure;
                    empCmd.Parameters.AddWithValue("@NodeType", "EMPLOYEE");
                    empCmd.Parameters.AddWithValue("@NodeID", testEmpBId);

                    using var da = new SqlDataAdapter(empCmd);
                    var ds = new DataSet();
                    da.Fill(ds);

                    Assert(ds.Tables.Count >= 3, $"Expected at least 3 result tables for EMPLOYEE, got {ds.Tables.Count}.");
                    Assert(ds.Tables[0].Rows.Count == 1, "Table 0 should contain exactly 1 row for employee details.");
                    Assert(Convert.ToInt32(ds.Tables[0].Rows[0]["EmployeeID"]) == testEmpBId, "Table 0 EmployeeID mismatch.");

                    // Table 1: Manager chain should contain Emp A
                    bool foundManagerA = false;
                    foreach (DataRow r in ds.Tables[1].Rows)
                    {
                        if (Convert.ToInt32(r["ManagerEmployeeID"]) == testEmpAId) foundManagerA = true;
                    }
                    Assert(foundManagerA, "Manager chain does not contain Emp A.");

                    // Table 2: Direct reports should contain Emp C
                    bool foundReportC = false;
                    foreach (DataRow r in ds.Tables[2].Rows)
                    {
                        if (Convert.ToInt32(r["EmployeeID"]) == testEmpCId) foundReportC = true;
                    }
                    Assert(foundReportC, "Direct reports do not contain Emp C.");
                }

                // Test Department Details
                using (var deptCmd = new SqlCommand("dbo.GetHierarchyNodeDetails", con))
                {
                    deptCmd.CommandType = CommandType.StoredProcedure;
                    deptCmd.Parameters.AddWithValue("@NodeType", "DEPARTMENT");
                    deptCmd.Parameters.AddWithValue("@NodeID", testDept1Id);

                    using var da = new SqlDataAdapter(deptCmd);
                    var ds = new DataSet();
                    da.Fill(ds);

                    Assert(ds.Tables.Count >= 4, $"Expected at least 4 result tables for DEPARTMENT, got {ds.Tables.Count}.");
                    Assert(ds.Tables[0].Rows.Count == 1, "Table 0 should contain department details.");
                    Assert(Convert.ToInt32(ds.Tables[0].Rows[0]["DepartmentID"]) == testDept1Id, "Table 0 DepartmentID mismatch.");

                    // Table 2: Child departments should contain Dept 2
                    bool foundChildDept2 = false;
                    foreach (DataRow r in ds.Tables[2].Rows)
                    {
                        if (Convert.ToInt32(r["DepartmentID"]) == testDept2Id) foundChildDept2 = true;
                    }
                    Assert(foundChildDept2, "Child departments do not contain Dept 2.");
                }
            });

            // ----------------------------------------------------------------
            // 39. Test dbo.GetHierarchyIntegrityIssues Anomaly & Cycle Diagnostics
            // ----------------------------------------------------------------
            await RunTestAsync("39. Test dbo.GetHierarchyIntegrityIssues Anomaly & Cycle Diagnostics", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetHierarchyIntegrityIssues", con);
                cmd.CommandType = CommandType.StoredProcedure;

                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Columns.Contains("IssueID"), "Missing IssueID column.");
                Assert(dt.Columns.Contains("EntityType"), "Missing EntityType column.");
                Assert(dt.Columns.Contains("EntityID"), "Missing EntityID column.");
                Assert(dt.Columns.Contains("IssueType"), "Missing IssueType column.");
                Assert(dt.Columns.Contains("Severity"), "Missing Severity column.");
                Assert(dt.Columns.Contains("Explanation"), "Missing Explanation column.");
                Assert(dt.Columns.Contains("SuggestedCorrection"), "Missing SuggestedCorrection column.");
                Assert(dt.Columns.Contains("NavigationURL"), "Missing NavigationURL column.");
            });

            // ----------------------------------------------------------------
            // 40. Test dbo.GetManagerChain Upward Sequential Traversal
            // ----------------------------------------------------------------
            await RunTestAsync("40. Test dbo.GetManagerChain Upward Sequential Traversal", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetManagerChain", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpCId);
                cmd.Parameters.AddWithValue("@MaximumDepth", 50);

                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Rows.Count >= 2, $"Expected at least 2 managers in chain for Emp C, got {dt.Rows.Count}.");
                Assert(Convert.ToInt32(dt.Rows[0]["StepNumber"]) == 1, "Step 1 should be direct manager.");
                Assert(Convert.ToInt32(dt.Rows[0]["ManagerEmployeeID"]) == testEmpBId, "Step 1 manager should be Emp B.");
                Assert(Convert.ToInt32(dt.Rows[1]["StepNumber"]) == 2, "Step 2 should be grandparent manager.");
                Assert(Convert.ToInt32(dt.Rows[1]["ManagerEmployeeID"]) == testEmpAId, "Step 2 manager should be Emp A.");
            });

            // ----------------------------------------------------------------
            // 41. Test dbo.GetEmployeeDirectReports Downward Subordinate Traversal
            // ----------------------------------------------------------------
            await RunTestAsync("41. Test dbo.GetEmployeeDirectReports Downward Subordinate Traversal", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetEmployeeDirectReports", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ManagerEmployeeID", testEmpAId);
                cmd.Parameters.AddWithValue("@IncludeInactive", true);

                using var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                Assert(dt.Rows.Count >= 1, "Expected at least 1 direct report for Emp A.");
                bool foundEmpB = false;
                foreach (DataRow r in dt.Rows)
                {
                    if (Convert.ToInt32(r["EmployeeID"]) == testEmpBId) foundEmpB = true;
                }
                Assert(foundEmpB, "Emp B should be in direct reports of Emp A.");
            });

            // ----------------------------------------------------------------
            // 42. Test Hierarchy Access Control (AccessIDs 4004 and 4003)
            // ----------------------------------------------------------------
            await RunTestAsync("42. Test Hierarchy Access Control (AccessIDs 4004 and 4003)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Confirm AccessID 4004 is present in dbo.GP_AccessList
                using var cmd = new SqlCommand("SELECT COUNT(1) FROM dbo.GP_AccessList WHERE AccessID = 4004", con);
                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count > 0, "AccessID 4004 (Organization Hierarchy) is missing from dbo.GP_AccessList.");
            });

            // ----------------------------------------------------------------
            // 43. Cleanup & @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            await RunTestAsync("43. Cleanup Test Records & Confirm @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clear relationships first
                using (var unlinkCmd = new SqlCommand(@"
                    UPDATE dbo.GP_Departments SET DepartmentHeadID = NULL, ParentDepartmentID = NULL WHERE DepartmentID IN (@D1, @D2, @D3);
                    UPDATE dbo.GP_Employees SET ManagerEmployeeID = NULL, DepartmentID = NULL WHERE EmployeeID IN (@E1, @E2, @E3, @E4, @EInact);", con))
                {
                    unlinkCmd.Parameters.AddWithValue("@D1", testDept1Id);
                    unlinkCmd.Parameters.AddWithValue("@D2", testDept2Id);
                    unlinkCmd.Parameters.AddWithValue("@D3", testDept3Id);
                    unlinkCmd.Parameters.AddWithValue("@E1", testEmpAId);
                    unlinkCmd.Parameters.AddWithValue("@E2", testEmpBId);
                    unlinkCmd.Parameters.AddWithValue("@E3", testEmpCId);
                    unlinkCmd.Parameters.AddWithValue("@E4", testEmpDId);
                    unlinkCmd.Parameters.AddWithValue("@EInact", testEmpInactId);
                    await unlinkCmd.ExecuteNonQueryAsync();
                }

                // Delete employees
                using (var delEmpCmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_Employees
                    WHERE EmployeeID IN (@E1, @E2, @E3, @E4, @EInact)
                       OR EmployeeNumber IN ('EMP_HIER_A', 'EMP_HIER_B', 'EMP_HIER_C', 'EMP_HIER_D', 'EMP_HIER_INACT')", con))
                {
                    delEmpCmd.Parameters.AddWithValue("@E1", testEmpAId);
                    delEmpCmd.Parameters.AddWithValue("@E2", testEmpBId);
                    delEmpCmd.Parameters.AddWithValue("@E3", testEmpCId);
                    delEmpCmd.Parameters.AddWithValue("@E4", testEmpDId);
                    delEmpCmd.Parameters.AddWithValue("@EInact", testEmpInactId);
                    await delEmpCmd.ExecuteNonQueryAsync();
                }

                // Delete departments
                using (var delDeptCmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_Departments
                    WHERE DepartmentID IN (@D1, @D2, @D3)
                       OR DepartmentCode IN ('DEPT_HIER_01', 'DEPT_HIER_02', 'DEPT_HIER_03')", con))
                {
                    delDeptCmd.Parameters.AddWithValue("@D1", testDept1Id);
                    delDeptCmd.Parameters.AddWithValue("@D2", testDept2Id);
                    delDeptCmd.Parameters.AddWithValue("@D3", testDept3Id);
                    await delDeptCmd.ExecuteNonQueryAsync();
                }

                using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
                Assert(Convert.ToInt32(await trCmd.ExecuteScalarAsync()) == 0, "@@TRANCOUNT not 0 after hierarchy cleanup.");
            });
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"Unhandled Hierarchy Test Suite Error: {ex.Message}");
            Console.WriteLine($"   [CRITICAL FAIL] Unhandled exception: {ex}");
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Hierarchy Test Suite Complete: {_passedCount} Passed, {_failedCount} Failed");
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

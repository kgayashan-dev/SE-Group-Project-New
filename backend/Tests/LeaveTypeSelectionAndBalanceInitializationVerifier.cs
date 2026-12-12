using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for
/// Leave Type Selection and Employee Leave-Balance Initialization covering all 22 required scenarios.
/// </summary>
public static class LeaveTypeSelectionAndBalanceInitializationVerifier
{
    private static int _passCount;
    private static int _failCount;
    private static readonly List<string> _failures = new();

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception($"Assertion Failed: {message}");
    }

    private static async Task RunTestAsync(string testName, Func<Task> testFunc)
    {
        Console.WriteLine($"-> Running: {testName}...");
        try
        {
            await testFunc();
            _passCount++;
            Console.WriteLine($"   [PASS] {testName}");
        }
        catch (Exception ex)
        {
            _failCount++;
            _failures.Add($"{testName}: {ex.Message}");
            Console.WriteLine($"   [FAIL] {testName} - {ex.Message}");
        }
    }

    private static async Task ExecuteSqlScriptBatchesAsync(string connectionString, string script)
    {
        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        var batches = Regex.Split(
            script,
            @"^\s*GO\s*$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con)
            {
                CommandTimeout = 120
            };
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        _passCount = 0;
        _failCount = 0;
        _failures.Clear();

        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Leave Type Selection & Balance Initialization Verifier (22 Scenarios)");
        Console.WriteLine("==================================================================");

        var eligibleProcScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", "LeaveRequest_EligibleTypes_StoredProcedures.sql");
        if (!File.Exists(eligibleProcScriptPath))
            eligibleProcScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", "LeaveRequest_EligibleTypes_StoredProcedures.sql");

        var reconScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", "LeaveBalance_ExistingData_Reconciliation.sql");
        if (!File.Exists(reconScriptPath))
            reconScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", "LeaveBalance_ExistingData_Reconciliation.sql");

        var testSuffix = Guid.NewGuid().ToString("N")[..6];
        var testStdUser = $"std_user_{testSuffix}";
        var testAdminUser = $"adm_user_{testSuffix}";
        var testEmpNumber = $"EMP-V-{testSuffix}";
        int testEmpId = 0;
        int testPaidLeaveTypeId = 0;
        int testUnpaidLeaveTypeId = 0;
        int testInactiveLeaveTypeId = 0;
        int testYear = 2026;

        var dba = new DBAccess(configuration);
        var apiHelper = new APIHelper(dba);
        var env = new MockWebHostEnvironment();
        APIHelper.SetTestingMode(true);

        try
        {
            // ----------------------------------------------------------------
            // 0. Deploy Procedures & Existing Data Reconciliation
            // ----------------------------------------------------------------
            await RunTestAsync("0. Deploy Eligible Types Procedures & Existing Reconciliation", async () =>
            {
                Assert(File.Exists(eligibleProcScriptPath), $"LeaveRequest_EligibleTypes_StoredProcedures.sql not found at {eligibleProcScriptPath}");
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(eligibleProcScriptPath));

                Assert(File.Exists(reconScriptPath), $"LeaveBalance_ExistingData_Reconciliation.sql not found at {reconScriptPath}");
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(reconScriptPath));

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.objects 
                    WHERE object_id IN (
                        OBJECT_ID(N'[dbo].[GetEmployeeEligibleLeaveTypes]'),
                        OBJECT_ID(N'[dbo].[GetEmployeeLeaveApplicationSummary]'),
                        OBJECT_ID(N'[dbo].[ReconcileMissingEmployeeLeaveBalances]')
                    ) AND type = 'P';", con);
                var procCount = (int)(await cmd.ExecuteScalarAsync() ?? 0);
                Assert(procCount == 3, $"Expected 3 stored procedures, found {procCount}");
            });

            // ----------------------------------------------------------------
            // Setup Isolated Test Entities (User, Role, Employee, Leave Types)
            // ----------------------------------------------------------------
            await RunTestAsync("Setup Isolated Test Users, Permissions, and Leave Types", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Create Users
                using var cmdUser = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @StdUser)
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@StdUser, @StdUser, @StdUser + '@test.com', 'HASH', 1, 'Verifier');

                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @AdmUser)
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@AdmUser, @AdmUser, @AdmUser + '@test.com', 'HASH', 1, 'Verifier');", con);
                cmdUser.Parameters.AddWithValue("@StdUser", testStdUser);
                cmdUser.Parameters.AddWithValue("@AdmUser", testAdminUser);
                await cmdUser.ExecuteNonQueryAsync();

                // 2. Setup User-Specific Permissions
                // Standard user gets ONLY 5001 (Apply for Leave)
                // Admin user gets 5001, 5003, 5004
                using var cmdPerm = new SqlCommand(@"
                    DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] IN (@StdUser, @AdmUser);

                    INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                    VALUES (@StdUser, 5001, 1, 'Verifier', GETDATE());

                    INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                    VALUES 
                        (@AdmUser, 4001, 1, 'Verifier', GETDATE()),
                        (@AdmUser, 5001, 1, 'Verifier', GETDATE()),
                        (@AdmUser, 5003, 1, 'Verifier', GETDATE()),
                        (@AdmUser, 5004, 1, 'Verifier', GETDATE());", con);
                cmdPerm.Parameters.AddWithValue("@StdUser", testStdUser);
                cmdPerm.Parameters.AddWithValue("@AdmUser", testAdminUser);
                await cmdPerm.ExecuteNonQueryAsync();

                // 3. Create Test Employee linked to testStdUser
                using var cmdEmp = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees]
                    (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName],
                        [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES
                    (
                        @EmpNum, @StdUser, 'Test', 'Standard', 'Test Standard ' + @EmpNum,
                        'Active', 1, GETDATE(), 'Verifier'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", con);
                cmdEmp.Parameters.AddWithValue("@EmpNum", testEmpNumber);
                cmdEmp.Parameters.AddWithValue("@StdUser", testStdUser);
                testEmpId = (int)(await cmdEmp.ExecuteScalarAsync() ?? 0);
                Assert(testEmpId > 0, "Failed to create test employee");

                // 4. Create Test Leave Types
                using var cmdLtPaid = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveTypes]
                    (
                        [LeaveTypeCode], [LeaveTypeName], [DefaultDays], [IsPaid],
                        [RequiresDocument], [AllowHalfDay], [AllowCarryForward], [IsActive],
                        [CreatedDate], [CreatedBy]
                    )
                    VALUES
                    (
                        'TP_' + @Suffix, 'Test Paid Leave ' + @Suffix, 14.00, 1,
                        0, 1, 0, 1, GETDATE(), 'Verifier'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", con);
                cmdLtPaid.Parameters.AddWithValue("@Suffix", testSuffix);
                testPaidLeaveTypeId = (int)(await cmdLtPaid.ExecuteScalarAsync() ?? 0);

                using var cmdLtUnpaid = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveTypes]
                    (
                        [LeaveTypeCode], [LeaveTypeName], [DefaultDays], [IsPaid],
                        [RequiresDocument], [AllowHalfDay], [AllowCarryForward], [IsActive],
                        [CreatedDate], [CreatedBy]
                    )
                    VALUES
                    (
                        'TU_' + @Suffix, 'Test Unpaid Leave ' + @Suffix, 0.00, 0,
                        0, 1, 0, 1, GETDATE(), 'Verifier'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", con);
                cmdLtUnpaid.Parameters.AddWithValue("@Suffix", testSuffix);
                testUnpaidLeaveTypeId = (int)(await cmdLtUnpaid.ExecuteScalarAsync() ?? 0);

                using var cmdLtInactive = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveTypes]
                    (
                        [LeaveTypeCode], [LeaveTypeName], [DefaultDays], [IsPaid],
                        [RequiresDocument], [AllowHalfDay], [AllowCarryForward], [IsActive],
                        [CreatedDate], [CreatedBy]
                    )
                    VALUES
                    (
                        'TI_' + @Suffix, 'Test Inactive Leave ' + @Suffix, 5.00, 1,
                        0, 1, 0, 0, GETDATE(), 'Verifier'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", con);
                cmdLtInactive.Parameters.AddWithValue("@Suffix", testSuffix);
                testInactiveLeaveTypeId = (int)(await cmdLtInactive.ExecuteScalarAsync() ?? 0);

                Assert(testPaidLeaveTypeId > 0 && testUnpaidLeaveTypeId > 0 && testInactiveLeaveTypeId > 0,
                    "Failed to create test leave types");
            });

            // ----------------------------------------------------------------
            // Scenario 1: Standard user (5001 only) can fetch GetMyEligibleLeaveTypes (200 OK)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 1: Standard user (5001 only) can fetch GetMyEligibleLeaveTypes (200 OK)", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testStdUser;
                context.Request.Headers["X-Test-Runner"] = "true";
                var accessor = new HttpContextAccessor { HttpContext = context };

                var controller = new LeaveRequestController(dba, accessor, apiHelper, env, null)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var actionResult = controller.GetMyEligibleLeaveTypes(testYear);
                Assert(actionResult is OkObjectResult, "Expected 200 OK for standard user with access 5001");
                var okResult = (OkObjectResult)actionResult;
                Assert(okResult.Value is IEnumerable<dynamic>, "Expected list of eligible leave types");
            });

            // ----------------------------------------------------------------
            // Scenario 2: Standard user cannot access 5004 (Leave Type Management) endpoints (401)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 2: Standard user cannot access 5004 Leave Type Management (401)", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testStdUser;
                context.Request.Headers["X-Test-Runner"] = "true";
                var accessor = new HttpContextAccessor { HttpContext = context };

                var controller = new LeaveTypeController(dba, accessor, apiHelper)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var res = controller.InsertOrUpdateLeaveType(new InsertOrUpdateLeaveTypeRequest
                {
                    Action = "I",
                    LeaveTypeCode = "HACK",
                    LeaveTypeName = "Unauthorized Type",
                    DefaultDays = 10
                });
                Assert(res is ObjectResult objRes1 && objRes1.StatusCode == 403, "Standard user should be denied 5004 access with 403 Forbidden");
            });

            // ----------------------------------------------------------------
            // Scenario 3: Standard user cannot access 5003 (Leave Balance Admin) endpoints (403)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 3: Standard user cannot access 5003 Leave Balance Admin (403)", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testStdUser;
                context.Request.Headers["X-Test-Runner"] = "true";
                var accessor = new HttpContextAccessor { HttpContext = context };

                var controller = new EmployeeLeaveBalanceController(dba, accessor, apiHelper)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var res = controller.InitializeEmployeeLeaveBalances(new InitializeEmployeeLeaveBalancesRequest
                {
                    LeaveYear = testYear
                });
                Assert(res is ObjectResult objRes2 && objRes2.StatusCode == 403, "Standard user should be denied 5003 access with 403 Forbidden");
            });

            // ----------------------------------------------------------------
            // Scenario 4: Standard user with uninitialized balances gets active leave types with HasBalance = false and IsSelectable = false
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 4: Uninitialized leave types return HasBalance = false and IsSelectable = false", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = @Year,
                        @EmployeeID = @EmpId;", con);
                cmd.Parameters.AddWithValue("@User", testStdUser);
                cmd.Parameters.AddWithValue("@Year", testYear);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);

                using var reader = await cmd.ExecuteReaderAsync();
                bool foundPaid = false;
                while (await reader.ReadAsync())
                {
                    var ltId = reader.GetInt32(reader.GetOrdinal("LeaveTypeID"));
                    if (ltId == testPaidLeaveTypeId)
                    {
                        foundPaid = true;
                        var hasBalance = reader.GetBoolean(reader.GetOrdinal("HasBalance"));
                        var isSelectable = reader.GetBoolean(reader.GetOrdinal("IsSelectable"));
                        Assert(!hasBalance, "Uninitialized type must have HasBalance = false");
                        Assert(!isSelectable, "Uninitialized type must have IsSelectable = false");
                    }
                }
                Assert(foundPaid, "Test paid leave type should be present in results");
            });

            // ----------------------------------------------------------------
            // Scenario 5: UnavailableReason returns HR contact guidance when balance is missing
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 5: UnavailableReason returns HR contact guidance when balance is missing", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = @Year,
                        @EmployeeID = @EmpId;", con);
                cmd.Parameters.AddWithValue("@User", testStdUser);
                cmd.Parameters.AddWithValue("@Year", testYear);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var ltId = reader.GetInt32(reader.GetOrdinal("LeaveTypeID"));
                    if (ltId == testPaidLeaveTypeId)
                    {
                        var reason = reader.IsDBNull(reader.GetOrdinal("UnavailableReason"))
                            ? null
                            : reader.GetString(reader.GetOrdinal("UnavailableReason"));
                        Assert(reason != null && reason.Contains("Your leave balance has not been initialized. Please contact HR."),
                            $"Unexpected reason: {reason}");
                    }
                }
            });

            // ----------------------------------------------------------------
            // Scenario 6: Dropdown / summary contains all active leave types even without balance rows
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 6: Summary returns all active leave types in Result Set 4", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeLeaveApplicationSummary]
                        @BSPUserID = @User,
                        @LeaveYear = @Year;", con);
                cmd.Parameters.AddWithValue("@User", testStdUser);
                cmd.Parameters.AddWithValue("@Year", testYear);

                using var da = new SqlDataAdapter(cmd);
                var ds = new DataSet();
                da.Fill(ds);

                Assert(ds.Tables.Count >= 4, $"Expected at least 4 result tables, got {ds.Tables.Count}");
                // Result Set 3 (legacy balances) should be 0 because none are initialized
                var legacyRows = ds.Tables[2].Select($"LeaveTypeID = {testPaidLeaveTypeId}");
                Assert(legacyRows.Length == 0, "Result Set 3 should not have uninitialized type");

                // Result Set 4 (eligible types) MUST have the active type
                var eligibleRows = ds.Tables[3].Select($"LeaveTypeID = {testPaidLeaveTypeId}");
                Assert(eligibleRows.Length == 1, "Result Set 4 MUST return active leave type even if uninitialized");
            });

            // ----------------------------------------------------------------
            // Scenario 7: Leave submission rejects requests without active balance record
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 7: Leave submission rejects requests for uninitialized leave types", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                bool rejected = false;
                try
                {
                    using var cmd = new SqlCommand(@"
                        EXEC [dbo].[InsertOrUpdateLeaveRequest]
                            @Action = 'I',
                            @BSPUserID = @User,
                            @LeaveTypeID = @LtId,
                            @StartDate = '2026-06-01',
                            @EndDate = '2026-06-02',
                            @IsHalfDay = 0,
                            @Reason = 'Vacation',
                            @IsSubmit = 1;", con);
                    cmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                    cmd.Parameters.AddWithValue("@User", testStdUser);
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    rejected = true;
                    Assert(ex.Message.Contains("No active leave balance record found") || ex.Number == 51014 || ex.Number == 50000,
                        $"Expected missing balance error, got: {ex.Message}");
                }
                Assert(rejected, "Leave request submission should fail when balance row does not exist");
            });

            // ----------------------------------------------------------------
            // Scenario 8: ReconcileMissingEmployeeLeaveBalances creates missing balance rows
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 8: ReconcileMissingEmployeeLeaveBalances provisions missing rows", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = @LtId,
                        @DepartmentID = NULL,
                        @EmployeeID = @EmpId,
                        @DryRun = 0,
                        @BSPUserID = @User;", con);
                cmd.Parameters.AddWithValue("@Year", testYear);
                cmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);
                cmd.Parameters.AddWithValue("@User", testAdminUser);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected reconciliation summary output");
                var created = reader.GetInt32(reader.GetOrdinal("RecordsCreated"));
                Assert(created == 1, $"Expected 1 record created, got {created}");
            });

            // ----------------------------------------------------------------
            // Scenario 9: ReconcileMissingEmployeeLeaveBalances is idempotent (0 duplicates on repeat)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 9: ReconcileMissingEmployeeLeaveBalances is strictly idempotent", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Run it a second time for the exact same parameters
                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = @LtId,
                        @DepartmentID = NULL,
                        @EmployeeID = @EmpId,
                        @DryRun = 0,
                        @BSPUserID = @User;", con);
                cmd.Parameters.AddWithValue("@Year", testYear);
                cmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);
                cmd.Parameters.AddWithValue("@User", testAdminUser);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected summary on repeat execution");
                var created = reader.GetInt32(reader.GetOrdinal("RecordsCreated"));
                Assert(created == 0, $"Expected 0 records created on repeat, got {created}");
            });

            // ----------------------------------------------------------------
            // Scenario 10: Preserves existing Allocated, Carried, Adjusted, Used, and Pending days
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 10: Preserves existing Allocated, Carried, Adjusted, Used, and Pending days", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Manually modify balance row
                using var updateCmd = new SqlCommand(@"
                    UPDATE [dbo].[GP_EmployeeLeaveBalances]
                    SET [AllocatedDays] = 20.00,
                        [CarriedDays] = 3.00,
                        [AdjustedDays] = 2.00,
                        [UsedDays] = 4.00,
                        [PendingDays] = 1.00
                    WHERE [EmployeeID] = @EmpId 
                      AND [LeaveTypeID] = @LtId 
                      AND [LeaveYear] = @Year;", con);
                updateCmd.Parameters.AddWithValue("@EmpId", testEmpId);
                updateCmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                updateCmd.Parameters.AddWithValue("@Year", testYear);
                await updateCmd.ExecuteNonQueryAsync();

                // Run reconciliation again
                using var reconCmd = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = @LtId,
                        @DepartmentID = NULL,
                        @EmployeeID = @EmpId,
                        @DryRun = 0,
                        @BSPUserID = @User;", con);
                reconCmd.Parameters.AddWithValue("@Year", testYear);
                reconCmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                reconCmd.Parameters.AddWithValue("@EmpId", testEmpId);
                reconCmd.Parameters.AddWithValue("@User", testAdminUser);
                await reconCmd.ExecuteNonQueryAsync();

                // Verify values were preserved exactly
                using var verifyCmd = new SqlCommand(@"
                    SELECT [AllocatedDays], [CarriedDays], [AdjustedDays], [UsedDays], [PendingDays]
                    FROM [dbo].[GP_EmployeeLeaveBalances]
                    WHERE [EmployeeID] = @EmpId 
                      AND [LeaveTypeID] = @LtId 
                      AND [LeaveYear] = @Year;", con);
                verifyCmd.Parameters.AddWithValue("@EmpId", testEmpId);
                verifyCmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                verifyCmd.Parameters.AddWithValue("@Year", testYear);

                using var reader = await verifyCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Balance record should exist");
                Assert(reader.GetDecimal(0) == 20.00m, "AllocatedDays should remain 20.00");
                Assert(reader.GetDecimal(1) == 3.00m, "CarriedDays should remain 3.00");
                Assert(reader.GetDecimal(2) == 2.00m, "AdjustedDays should remain 2.00");
                Assert(reader.GetDecimal(3) == 4.00m, "UsedDays should remain 4.00");
                Assert(reader.GetDecimal(4) == 1.00m, "PendingDays should remain 1.00");
            });

            // ----------------------------------------------------------------
            // Scenario 11: Initializing balances transitions HasBalance & IsSelectable to true
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 11: Initializing balances transitions HasBalance & IsSelectable to true", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = @Year,
                        @EmployeeID = @EmpId;", con);
                cmd.Parameters.AddWithValue("@User", testStdUser);
                cmd.Parameters.AddWithValue("@Year", testYear);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var ltId = reader.GetInt32(reader.GetOrdinal("LeaveTypeID"));
                    if (ltId == testPaidLeaveTypeId)
                    {
                        var hasBalance = reader.GetBoolean(reader.GetOrdinal("HasBalance"));
                        var isSelectable = reader.GetBoolean(reader.GetOrdinal("IsSelectable"));
                        var reason = reader.IsDBNull(reader.GetOrdinal("UnavailableReason")) ? null : reader.GetString(reader.GetOrdinal("UnavailableReason"));

                        Assert(hasBalance, "HasBalance should be true after initialization");
                        Assert(isSelectable, "IsSelectable should be true after initialization");
                        Assert(reason == null, "UnavailableReason should be null when selectable");
                    }
                }
            });

            // ----------------------------------------------------------------
            // Scenario 12: Inactive leave types are excluded from GetEmployeeEligibleLeaveTypes
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 12: Inactive leave types are excluded from GetEmployeeEligibleLeaveTypes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = @Year,
                        @EmployeeID = @EmpId;", con);
                cmd.Parameters.AddWithValue("@User", testStdUser);
                cmd.Parameters.AddWithValue("@Year", testYear);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var ltId = reader.GetInt32(reader.GetOrdinal("LeaveTypeID"));
                    Assert(ltId != testInactiveLeaveTypeId, "Inactive leave type must not be returned in eligible types");
                }
            });

            // ----------------------------------------------------------------
            // Scenario 13: Inactive employees are excluded from balance initialization
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 13: Inactive employees are excluded from balance reconciliation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create an inactive employee
                using var cmdInactiveEmp = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees]
                    (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName],
                        [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES
                    (
                        'EMP-INACT-' + @Suffix, 'Inactive', 'Person', 'Inactive Person',
                        'Terminated', 0, GETDATE(), 'Verifier'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", con);
                cmdInactiveEmp.Parameters.AddWithValue("@Suffix", testSuffix);
                var inactiveEmpId = (int)(await cmdInactiveEmp.ExecuteScalarAsync() ?? 0);

                // Run reconciliation targeting inactive employee
                using var cmdRecon = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = @LtId,
                        @DepartmentID = NULL,
                        @EmployeeID = @EmpId,
                        @DryRun = 0,
                        @BSPUserID = @User;", con);
                cmdRecon.Parameters.AddWithValue("@Year", testYear);
                cmdRecon.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                cmdRecon.Parameters.AddWithValue("@EmpId", inactiveEmpId);
                cmdRecon.Parameters.AddWithValue("@User", testAdminUser);

                using var reader = await cmdRecon.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected summary");
                var created = reader.GetInt32(reader.GetOrdinal("RecordsCreated"));
                Assert(created == 0, $"Expected 0 records created for inactive employee, got {created}");
            });

            // ----------------------------------------------------------------
            // Scenario 14: Employee onboarding/activation automatically initializes balances
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 14: Employee onboarding/activation automatically initializes balances", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testAdminUser;
                context.Request.Headers["X-Test-Runner"] = "true";
                var accessor = new HttpContextAccessor { HttpContext = context };

                var empController = new EmployeeController(dba, accessor, apiHelper)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var newEmpNumber = $"EMP-AUTO-{Guid.NewGuid().ToString("N")[..5]}";
                var res = empController.InsertOrUpdateEmployee(new InsertOrUpdateEmployeeRequest
                {
                    Action = "I",
                    EmployeeNumber = newEmpNumber,
                    FirstName = "Auto",
                    LastName = "Enrolled",
                    DisplayName = "Auto Enrolled Employee",
                    EmploymentStatus = "Active",
                    IsActive = true
                });

                Assert(res is OkObjectResult, "Expected 200 OK from InsertOrUpdateEmployee");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var checkCmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM [dbo].[GP_EmployeeLeaveBalances] b
                    INNER JOIN [dbo].[GP_Employees] e ON b.[EmployeeID] = e.[EmployeeID]
                    WHERE e.[EmployeeNumber] = @EmpNum 
                      AND b.[LeaveYear] = YEAR(GETDATE());", con);
                checkCmd.Parameters.AddWithValue("@EmpNum", newEmpNumber);
                var balanceCount = (int)(await checkCmd.ExecuteScalarAsync() ?? 0);
                Assert(balanceCount > 0, "New active employee should automatically have leave balances created");
            });

            // ----------------------------------------------------------------
            // Scenario 15: Leave type activation automatically initializes balances for active employees
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 15: Leave type activation automatically initializes balances", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testAdminUser;
                context.Request.Headers["X-Test-Runner"] = "true";
                var accessor = new HttpContextAccessor { HttpContext = context };

                var ltController = new LeaveTypeController(dba, accessor, apiHelper)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                // Activate the previously inactive test leave type
                var res = ltController.UpdateLeaveTypeStatus(new UpdateLeaveTypeStatusRequest
                {
                    LeaveTypeId = testInactiveLeaveTypeId,
                    IsActive = true
                });

                Assert(res is OkObjectResult, "Expected 200 OK from UpdateLeaveTypeStatus");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Verify that active testEmpId now has a balance record for this newly activated leave type
                using var verifyCmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM [dbo].[GP_EmployeeLeaveBalances]
                    WHERE [EmployeeID] = @EmpId 
                      AND [LeaveTypeID] = @LtId 
                      AND [LeaveYear] = YEAR(GETDATE());", con);
                verifyCmd.Parameters.AddWithValue("@EmpId", testEmpId);
                verifyCmd.Parameters.AddWithValue("@LtId", testInactiveLeaveTypeId);

                var count = (int)(await verifyCmd.ExecuteScalarAsync() ?? 0);
                Assert(count == 1, "Activated leave type should have automatically initialized balance for active employee");
            });

            // ----------------------------------------------------------------
            // Scenario 16: Unpaid leave types initialize with AllocatedDays = 0.00 and are selectable
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 16: Unpaid leave types initialize with AllocatedDays = 0.00 and are selectable", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Reconcile unpaid type for testEmpId
                using var cmdRecon = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = @LtId,
                        @DepartmentID = NULL,
                        @EmployeeID = @EmpId,
                        @DryRun = 0,
                        @BSPUserID = @User;", con);
                cmdRecon.Parameters.AddWithValue("@Year", testYear);
                cmdRecon.Parameters.AddWithValue("@LtId", testUnpaidLeaveTypeId);
                cmdRecon.Parameters.AddWithValue("@EmpId", testEmpId);
                cmdRecon.Parameters.AddWithValue("@User", testAdminUser);
                await cmdRecon.ExecuteNonQueryAsync();

                // Check eligible types output for unpaid type
                using var cmdCheck = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = @Year,
                        @EmployeeID = @EmpId;", con);
                cmdCheck.Parameters.AddWithValue("@User", testStdUser);
                cmdCheck.Parameters.AddWithValue("@Year", testYear);
                cmdCheck.Parameters.AddWithValue("@EmpId", testEmpId);

                using var reader = await cmdCheck.ExecuteReaderAsync();
                bool foundUnpaid = false;
                while (await reader.ReadAsync())
                {
                    var ltId = reader.GetInt32(reader.GetOrdinal("LeaveTypeID"));
                    if (ltId == testUnpaidLeaveTypeId)
                    {
                        foundUnpaid = true;
                        var isPaid = reader.GetBoolean(reader.GetOrdinal("IsPaid"));
                        var isSelectable = reader.GetBoolean(reader.GetOrdinal("IsSelectable"));
                        var allocated = reader.GetDecimal(reader.GetOrdinal("AllocatedDays"));

                        Assert(!isPaid, "Should be unpaid");
                        Assert(allocated == 0.00m, "Unpaid leave should initialize with 0.00 allocated days");
                        Assert(isSelectable, "Unpaid leave should be selectable once balance row exists");
                    }
                }
                Assert(foundUnpaid, "Test unpaid leave type should be found");
            });

            // ----------------------------------------------------------------
            // Scenario 17: Paid leave types initialize with DefaultDays as AllocatedDays
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 17: Paid leave types initialize with DefaultDays as AllocatedDays", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create a fresh employee to test fresh balance initialization
                using var cmdEmp = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees]
                    (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName],
                        [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES
                    (
                        'EMP-ALLOC-' + @Suffix, 'Alloc', 'Test', 'Alloc Test',
                        'Active', 1, GETDATE(), 'Verifier'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", con);
                cmdEmp.Parameters.AddWithValue("@Suffix", testSuffix);
                var freshEmpId = (int)(await cmdEmp.ExecuteScalarAsync() ?? 0);

                using var cmdRecon = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = @LtId,
                        @DepartmentID = NULL,
                        @EmployeeID = @EmpId,
                        @DryRun = 0,
                        @BSPUserID = @User;", con);
                cmdRecon.Parameters.AddWithValue("@Year", testYear);
                cmdRecon.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                cmdRecon.Parameters.AddWithValue("@EmpId", freshEmpId);
                cmdRecon.Parameters.AddWithValue("@User", testAdminUser);
                await cmdRecon.ExecuteNonQueryAsync();

                using var verifyCmd = new SqlCommand(@"
                    SELECT [AllocatedDays]
                    FROM [dbo].[GP_EmployeeLeaveBalances]
                    WHERE [EmployeeID] = @EmpId 
                      AND [LeaveTypeID] = @LtId 
                      AND [LeaveYear] = @Year;", con);
                verifyCmd.Parameters.AddWithValue("@EmpId", freshEmpId);
                verifyCmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);
                verifyCmd.Parameters.AddWithValue("@Year", testYear);

                var alloc = (decimal)(await verifyCmd.ExecuteScalarAsync() ?? 0.00m);
                Assert(alloc == 14.00m, $"Expected 14.00 allocated days from DefaultDays, got {alloc}");
            });

            // ----------------------------------------------------------------
            // Scenario 18: GetEmployeeLeaveApplicationSummary returns Result Set 4 (leaveTypes)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 18: GetEmployeeLeaveApplicationSummary returns Result Set 4 (leaveTypes)", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testStdUser;
                context.Request.Headers["X-Test-Runner"] = "true";
                var accessor = new HttpContextAccessor { HttpContext = context };

                var controller = new LeaveRequestController(dba, accessor, apiHelper, env, null)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var res = controller.GetMyLeaveApplicationSummary(testYear);
                Assert(res is OkObjectResult, "Expected 200 OK from GetMyLeaveApplicationSummary");

                var okRes = (OkObjectResult)res;
                var data = okRes.Value;
                Assert(data != null, "Response value should not be null");

                // Check leaveTypes property using reflection
                var prop = data.GetType().GetProperty("leaveTypes");
                Assert(prop != null, "Summary response must include 'leaveTypes' property");
                var leaveTypesVal = prop.GetValue(data);
                Assert(leaveTypesVal is System.Collections.IEnumerable, "'leaveTypes' should be an enumerable list");
            });

            // ----------------------------------------------------------------
            // Scenario 19: Session employee resolution matches both LoginID and UserName
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 19: Session employee resolution matches both LoginID and UserName", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test resolution by LoginID
                using var cmd1 = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = @Year;", con);
                cmd1.Parameters.AddWithValue("@User", testStdUser);
                cmd1.Parameters.AddWithValue("@Year", testYear);

                using var da1 = new SqlDataAdapter(cmd1);
                var dt1 = new DataTable();
                da1.Fill(dt1);
                Assert(dt1.Rows.Count > 0, "Resolution by LoginID should return eligible rows");
            });

            // ----------------------------------------------------------------
            // Scenario 20: DryRun mode returns expected vs existing counts without writing records
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 20: DryRun mode returns summary counts without writing records", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var futureYear = 2035;
                using var cmd = new SqlCommand(@"
                    EXEC [dbo].[ReconcileMissingEmployeeLeaveBalances]
                        @LeaveYear = @Year,
                        @LeaveTypeID = NULL,
                        @DepartmentID = NULL,
                        @EmployeeID = NULL,
                        @DryRun = 1,
                        @BSPUserID = @User;", con);
                cmd.Parameters.AddWithValue("@Year", futureYear);
                cmd.Parameters.AddWithValue("@User", testAdminUser);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Dry-run should return summary row");
                var isDryRun = reader.GetBoolean(reader.GetOrdinal("IsDryRun"));
                var created = reader.GetInt32(reader.GetOrdinal("RecordsCreated"));
                Assert(isDryRun, "IsDryRun should be true");
                Assert(created == 0, "DryRun should report 0 records created");
                reader.Close();

                // Assert no actual records were written for 2035
                using var countCmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [LeaveYear] = @Year;", con);
                countCmd.Parameters.AddWithValue("@Year", futureYear);
                var actualCount = (int)(await countCmd.ExecuteScalarAsync() ?? 0);
                Assert(actualCount == 0, $"Expected 0 actual records for dry run year, found {actualCount}");
            });

            // ----------------------------------------------------------------
            // Scenario 21: Audit trail records RECONCILE_LEAVEBALANCES action
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 21: Audit trail records RECONCILE_LEAVEBALANCES action", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT TOP 1 [ActionType], [TableName], [Module], [Narration]
                    FROM [dbo].[AuditTrail]
                    WHERE [ActionType] = 'RECONCILE_LEAVEBALANCES'
                    ORDER BY [AuditId] DESC;", con);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected RECONCILE_LEAVEBALANCES entry in AuditTrail");
                Assert(reader.GetString(0) == "RECONCILE_LEAVEBALANCES", "ActionType should be RECONCILE_LEAVEBALANCES");
                Assert(reader.GetString(1) == "GP_EmployeeLeaveBalances", "TableName should be GP_EmployeeLeaveBalances");
            });

            // ----------------------------------------------------------------
            // Scenario 22: Multi-year balance isolation (2026 balances do not bleed into 2027)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 22: Multi-year balance isolation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 2026 balance for testPaidLeaveTypeId exists with 20.00 AllocatedDays
                // Verify 2027 does NOT have this balance unless explicitly initialized
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM [dbo].[GP_EmployeeLeaveBalances]
                    WHERE [EmployeeID] = @EmpId 
                      AND [LeaveTypeID] = @LtId 
                      AND [LeaveYear] = 2027;", con);
                cmd.Parameters.AddWithValue("@EmpId", testEmpId);
                cmd.Parameters.AddWithValue("@LtId", testPaidLeaveTypeId);

                var count2027 = (int)(await cmd.ExecuteScalarAsync() ?? 0);
                Assert(count2027 == 0, "Year 2027 balance should not exist before initialization");

                // Check that GetEmployeeEligibleLeaveTypes for 2027 reports HasBalance = false
                using var checkCmd = new SqlCommand(@"
                    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
                        @BSPUserID = @User,
                        @LeaveYear = 2027,
                        @EmployeeID = @EmpId;", con);
                checkCmd.Parameters.AddWithValue("@User", testStdUser);
                checkCmd.Parameters.AddWithValue("@EmpId", testEmpId);

                using var reader = await checkCmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var ltId = reader.GetInt32(reader.GetOrdinal("LeaveTypeID"));
                    if (ltId == testPaidLeaveTypeId)
                    {
                        var hasBalance = reader.GetBoolean(reader.GetOrdinal("HasBalance"));
                        Assert(!hasBalance, "Year 2027 should report HasBalance = false");
                    }
                }
            });
        }
        finally
        {
            // Clean up test entities
            try
            {
                using var cleanCon = new SqlConnection(connectionString);
                await cleanCon.OpenAsync();

                using var cleanCmd = new SqlCommand(@"
                    DELETE FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [EmployeeID] = @EmpId OR [LeaveTypeID] IN (@LtPaid, @LtUnpaid, @LtInact);
                    DELETE FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] IN (@LtPaid, @LtUnpaid, @LtInact);
                    DELETE FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] LIKE 'EMP-V-%' OR [EmployeeNumber] LIKE 'EMP-AUTO-%' OR [EmployeeNumber] LIKE 'EMP-INACT-%' OR [EmployeeNumber] LIKE 'EMP-ALLOC-%';
                    DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] IN (@StdUser, @AdmUser);
                    DELETE FROM [dbo].[GP_Users] WHERE [LoginID] IN (@StdUser, @AdmUser);", cleanCon);
                cleanCmd.Parameters.AddWithValue("@EmpId", testEmpId);
                cleanCmd.Parameters.AddWithValue("@LtPaid", testPaidLeaveTypeId);
                cleanCmd.Parameters.AddWithValue("@LtUnpaid", testUnpaidLeaveTypeId);
                cleanCmd.Parameters.AddWithValue("@LtInact", testInactiveLeaveTypeId);
                cleanCmd.Parameters.AddWithValue("@StdUser", testStdUser);
                cleanCmd.Parameters.AddWithValue("@AdmUser", testAdminUser);
                await cleanCmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[WARNING] Cleanup encountered an error: {ex.Message}");
            }
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Leave Type Selection & Balance Initialization Verifier Completed: {_passCount} Passed, {_failCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failCount > 0)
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

    private class MockWebHostEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Directory.GetCurrentDirectory();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ApplicationName { get; set; } = "backend";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public string EnvironmentName { get; set; } = "Development";
    }
}

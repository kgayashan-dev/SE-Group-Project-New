using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Reporting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous verifier suite for Enterprise Leave Reports Module:
/// Covers 28 test scenarios across authorization, catalog, scopes, employee lookups,
/// all 13 canonical leave report executions, corporate exports (PDF, Excel, CSV),
/// formula sanitization, read-only data guarantees, and regression verification.
/// </summary>
public static class EnterpriseLeaveReportsVerifier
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

        var batches = Regex.Split(
            script,
            @"^\s*GO\s*$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con) { CommandTimeout = 120 };
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static DefaultHttpContext CreateAuthenticatedContext(string userId, int roleId, int[] accessIds)
    {
        var httpCtx = new DefaultHttpContext();
        httpCtx.Request.Headers["X-Test-Runner"] = "true";
        httpCtx.Request.Headers["X-User-ID"] = userId;
        httpCtx.Request.Headers["X-UserName"] = userId;
        httpCtx.Request.Headers["X-User-Role"] = roleId.ToString();
        httpCtx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("127.0.0.1");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Name, userId),
            new(ClaimTypes.Role, roleId.ToString())
        };
        foreach (var aid in accessIds)
        {
            claims.Add(new Claim("access", aid.ToString()));
            claims.Add(new Claim("AccessID", aid.ToString()));
        }

        var identity = new ClaimsIdentity(claims, "TestAuth");
        httpCtx.User = new ClaimsPrincipal(identity);
        httpCtx.Items["UserID"] = userId;
        httpCtx.Items["AccessIDs"] = accessIds;
        return httpCtx;
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Enterprise Leave Reports Module Deployment & Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        APIHelper.SetTestingMode(true);

        var scriptDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "SQL");
        if (!Directory.Exists(scriptDir))
        {
            scriptDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
        }
        var seedScriptPath = Path.GetFullPath(Path.Combine(scriptDir, "Leave_Reporting_Definition_Seed.sql"));
        var spScriptPath = Path.GetFullPath(Path.Combine(scriptDir, "Leave_Reporting_StoredProcedures.sql"));

        string pfx = "lvrpt_" + Guid.NewGuid().ToString("N")[..6] + "_";
        string userStd = pfx + "std";
        string userMgr = pfx + "mgr";
        string userHr = pfx + "hr";
        string userAdmin = pfx + "admin";
        string userOutside = pfx + "outside";

        int dept1Id = 0;
        int dept2Id = 0;
        int desigId = 0;
        int empMgrId = 0;
        int empSubId = 0;
        int empOutsideId = 0;
        int empInactiveId = 0;
        int leaveTypeId1 = 1;
        int leaveTypeId2 = 2;

        int roleStdId = 77101;
        int roleMgrId = 77102;
        int roleHrId = 77103;
        int roleAdminId = 77104;

        try
        {
            // ----------------------------------------------------------------
            // Step 0: Deploy SQL Scripts Idempotently
            // ----------------------------------------------------------------
            await RunTestAsync("0. Deploy Leave_Reporting_Definition_Seed.sql and Leave_Reporting_StoredProcedures.sql", async () =>
            {
                Assert(File.Exists(seedScriptPath), $"Leave_Reporting_Definition_Seed.sql not found at {seedScriptPath}");
                var seedScript = await File.ReadAllTextAsync(seedScriptPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, seedScript);

                Assert(File.Exists(spScriptPath), $"Leave_Reporting_StoredProcedures.sql not found at {spScriptPath}");
                var spScript = await File.ReadAllTextAsync(spScriptPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, spScript);

                var entSpPath = Path.GetFullPath(Path.Combine(scriptDir, "Enterprise_Reporting_StoredProcedures.sql"));
                if (File.Exists(entSpPath))
                {
                    var entSp = await File.ReadAllTextAsync(entSpPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, entSp);
                }
            });

            // ----------------------------------------------------------------
            // Setup Test Fixtures
            // ----------------------------------------------------------------
            await RunTestAsync("Setup: Create Test Organization, Users, Roles, Employees, and Leave Data", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Departments
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Departments] ([DepartmentCode], [DepartmentName], [IsActive], [CreatedBy])
                    VALUES (@C1, @N1, 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@C1", pfx + "D1");
                    cmd.Parameters.AddWithValue("@N1", "Engineering " + pfx);
                    dept1Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Departments] ([DepartmentCode], [DepartmentName], [IsActive], [CreatedBy])
                    VALUES (@C2, @N2, 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@C2", pfx + "D2");
                    cmd.Parameters.AddWithValue("@N2", "Finance " + pfx);
                    dept2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 2. Designation
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Designations] ([DesignationCode], [DesignationName], [IsActive], [CreatedBy])
                    VALUES (@C, @N, 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@C", pfx + "DES");
                    cmd.Parameters.AddWithValue("@N", "Staff Engineer " + pfx);
                    desigId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 3. Manager Employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName], [Email],
                        [DepartmentID], [DesignationID], [EmploymentStatus], [IsActive], [CreatedBy], [UpdatedBy]
                    ) VALUES (
                        @EmpNum, @Login, 'LeaveMgr', 'Lead', 'Leave Manager', @Email,
                        @DeptID, @DesigID, 'Active', 1, 'Verifier', 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", pfx + "EMP_MGR");
                    cmd.Parameters.AddWithValue("@Login", userMgr);
                    cmd.Parameters.AddWithValue("@Email", userMgr + "@test.com");
                    cmd.Parameters.AddWithValue("@DeptID", dept1Id);
                    cmd.Parameters.AddWithValue("@DesigID", desigId);
                    empMgrId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 4. Subordinate Employee (Reports to Manager)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName], [Email],
                        [DepartmentID], [DesignationID], [ManagerEmployeeID], [EmploymentStatus], [IsActive], [CreatedBy], [UpdatedBy]
                    ) VALUES (
                        @EmpNum, @Login, 'LeaveSub', 'Staff', 'Leave Subordinate', @Email,
                        @DeptID, @DesigID, @ManagerID, 'Active', 1, 'Verifier', 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", pfx + "EMP_SUB");
                    cmd.Parameters.AddWithValue("@Login", userStd);
                    cmd.Parameters.AddWithValue("@Email", userStd + "@test.com");
                    cmd.Parameters.AddWithValue("@DeptID", dept1Id);
                    cmd.Parameters.AddWithValue("@DesigID", desigId);
                    cmd.Parameters.AddWithValue("@ManagerID", empMgrId);
                    empSubId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 5. Outside Employee (Different Department, Not Under Manager)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName], [Email],
                        [DepartmentID], [DesignationID], [EmploymentStatus], [IsActive], [CreatedBy], [UpdatedBy]
                    ) VALUES (
                        @EmpNum, @Login, 'OutsideEmp', 'Person', 'Outside Person', @Email,
                        @DeptID, @DesigID, 'Active', 1, 'Verifier', 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", pfx + "EMP_OUT");
                    cmd.Parameters.AddWithValue("@Login", userOutside);
                    cmd.Parameters.AddWithValue("@Email", userOutside + "@test.com");
                    cmd.Parameters.AddWithValue("@DeptID", dept2Id);
                    cmd.Parameters.AddWithValue("@DesigID", desigId);
                    empOutsideId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 6. Inactive Historical Employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName], [Email],
                        [DepartmentID], [DesignationID], [EmploymentStatus], [IsActive], [CreatedBy], [UpdatedBy]
                    ) VALUES (
                        @EmpNum, @Login, 'HistEmp', 'Past', 'Historical Person', @Email,
                        @DeptID, @DesigID, 'Terminated', 0, 'Verifier', 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", pfx + "EMP_INACT");
                    cmd.Parameters.AddWithValue("@Login", pfx + "inact");
                    cmd.Parameters.AddWithValue("@Email", pfx + "inact@test.com");
                    cmd.Parameters.AddWithValue("@DeptID", dept1Id);
                    cmd.Parameters.AddWithValue("@DesigID", desigId);
                    empInactiveId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 7. Users in GP_Users
                var users = new[]
                {
                    (userStd, userStd + "@test.com"),
                    (userMgr, userMgr + "@test.com"),
                    (userHr, userHr + "@test.com"),
                    (userAdmin, userAdmin + "@test.com"),
                    (userOutside, userOutside + "@test.com"),
                    (pfx + "inact", pfx + "inact@test.com")
                };
                foreach (var (uName, uEmail) in users)
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@Login, @Login, @Email, 'TEST_HASH', 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@Login", uName);
                    cmd.Parameters.AddWithValue("@Email", uEmail);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 8. Roles and Permissions in GP_UserRoles and RoleWiseMenuAccess
                // Std User: 3101 only (My Reports)
                // Mgr User: 3002 + 3102 (Portal + Team Reports)
                // HR User: 3002 + 3104 (Portal + Leave Reports, no export)
                // Admin User: 3002 + 3104 + 3110 + 3111 + 3112 (Portal + Leave + PDF + Excel + CSV)
                var roleAssignments = new (string uName, int[] aids)[]
                {
                    (userStd, new[] { 3101 }),
                    (userMgr, new[] { 3002, 3102 }),
                    (userHr, new[] { 3002, 3104 }),
                    (userAdmin, new[] { 3002, 3104, 3110, 3111, 3112 })
                };

                int idx = 0;
                foreach (var (uName, aids) in roleAssignments)
                {
                    int rId;
                    using (var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive])
                        VALUES (@RName, 1);
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        cmd.Parameters.AddWithValue("@RName", "Role_" + uName);
                        rId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    }

                    if (idx == 0) roleStdId = rId;
                    else if (idx == 1) roleMgrId = rId;
                    else if (idx == 2) roleHrId = rId;
                    else if (idx == 3) roleAdminId = rId;
                    idx++;

                    using (var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive])
                        VALUES (@RID, @UID, 1);", con))
                    {
                        cmd.Parameters.AddWithValue("@RID", rId);
                        cmd.Parameters.AddWithValue("@UID", uName);
                        await cmd.ExecuteNonQueryAsync();
                    }

                    foreach (var aid in aids)
                    {
                        using var cmd = new SqlCommand(@"
                            IF NOT EXISTS (SELECT 1 FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = @RID AND [AccessID] = @AID)
                                INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive]) VALUES (@RID, @AID, 1);
                            IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
                            BEGIN
                                IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] = @RID AND [AccessID] = @AID)
                                    INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive]) VALUES (@RID, @AID, 1);
                            END", con);
                        cmd.Parameters.AddWithValue("@RID", rId);
                        cmd.Parameters.AddWithValue("@AID", aid);
                        await cmd.ExecuteNonQueryAsync();
                    }
                }

                // 9. Leave Balances for Subordinate and Inactive Employee
                int currentYear = DateTime.Today.Year;
                long balanceId = 0;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_EmployeeLeaveBalances] (
                        [EmployeeID], [LeaveTypeID], [LeaveYear], [AllocatedDays], [CarriedDays],
                        [AdjustedDays], [UsedDays], [PendingDays], [IsActive], [CreatedBy]
                    ) VALUES (
                        @EmpID, @LT, @Year, 14, 2, 0, 3, 1, 1, 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", empSubId);
                    cmd.Parameters.AddWithValue("@LT", leaveTypeId1);
                    cmd.Parameters.AddWithValue("@Year", currentYear);
                    balanceId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_EmployeeLeaveBalances] (
                        [EmployeeID], [LeaveTypeID], [LeaveYear], [AllocatedDays], [CarriedDays],
                        [AdjustedDays], [UsedDays], [PendingDays], [IsActive], [CreatedBy]
                    ) VALUES (
                        @EmpID, @LT, @Year, 7, 0, 1, 2, 0, 1, 'Verifier'
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", empInactiveId);
                    cmd.Parameters.AddWithValue("@LT", leaveTypeId2);
                    cmd.Parameters.AddWithValue("@Year", currentYear);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 10. Sample Leave Requests and Approvals (Values 1.0, 0.5, 2.5 days; total = 4.0 days)
                int leaveReqId = 0;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveRequests] (
                        [RequestNumber], [EmployeeID], [LeaveTypeID], [StartDate], [EndDate],
                        [RequestedDays], [Reason], [RequestStatus], [SubmittedDate], [IsActive], [CreatedBy]
                    ) VALUES 
                    (
                        @ReqNum1, @EmpID, @LT, @Start1, @End1, 1.0, '=FormulaInjectionTest Reason', 'Approved', GETDATE(), 1, 'Verifier'
                    ),
                    (
                        @ReqNum2, @EmpID, @LT, @Start2, @End2, 0.5, 'Doctor appointment', 'Approved', GETDATE(), 1, 'Verifier'
                    ),
                    (
                        @ReqNum3, @EmpID, @LT, @Start3, @End3, 2.5, 'Family vacation', 'Approved', GETDATE(), 1, 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@ReqNum1", pfx + "REQ001");
                    cmd.Parameters.AddWithValue("@ReqNum2", pfx + "REQ002");
                    cmd.Parameters.AddWithValue("@ReqNum3", pfx + "REQ003");
                    cmd.Parameters.AddWithValue("@EmpID", empSubId);
                    cmd.Parameters.AddWithValue("@LT", leaveTypeId1);
                    cmd.Parameters.AddWithValue("@Start1", DateTime.Today.AddDays(-10));
                    cmd.Parameters.AddWithValue("@End1", DateTime.Today.AddDays(-10));
                    cmd.Parameters.AddWithValue("@Start2", DateTime.Today.AddDays(-7));
                    cmd.Parameters.AddWithValue("@End2", DateTime.Today.AddDays(-7));
                    cmd.Parameters.AddWithValue("@Start3", DateTime.Today.AddDays(-4));
                    cmd.Parameters.AddWithValue("@End3", DateTime.Today.AddDays(-2));
                    leaveReqId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveRequestApprovals] (
                        [LeaveRequestID], [ApprovalLevel], [ApproverEmployeeID], [ApproverLoginID], [ApproverRole], [Decision], [Comments], [DecisionDate]
                    ) VALUES (
                        @ReqID, 1, @ApprID, 'verifier_mgr', 'Reporting Manager', 'APPROVED', '+FormulaComments', GETDATE()
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@ReqID", leaveReqId);
                    cmd.Parameters.AddWithValue("@ApprID", empMgrId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 11. Sample Leave Cancellation
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveCancellationRequests] (
                        [LeaveRequestID], [EmployeeID], [CancellationReason],
                        [CancellationStatus], [RequestDate], [IsActive], [CreatedBy]
                    ) VALUES (
                        @ReqID, @EmpID, 'Travel rescheduled', 'Approved', GETDATE(), 1, 'Verifier'
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@ReqID", leaveReqId);
                    cmd.Parameters.AddWithValue("@EmpID", empSubId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 12. Sample Leave Balance Adjustment
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveBalanceAdjustments] (
                        [LeaveBalanceID], [EmployeeID], [LeaveTypeID], [LeaveYear],
                        [PreviousAdjustmentDays], [AdjustmentDays], [NewAdjustmentDays],
                        [Reason], [CreatedBy]
                    ) VALUES (
                        @BalID, @EmpID, @LT, @Year, 0, 1, 1, 'Annual Bonus Leave', 'Verifier'
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@BalID", balanceId);
                    cmd.Parameters.AddWithValue("@EmpID", empSubId);
                    cmd.Parameters.AddWithValue("@LT", leaveTypeId1);
                    cmd.Parameters.AddWithValue("@Year", currentYear);
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // Services & Controller wiring
            var dba = new DBAccess(configuration);
            var apiHelper = new APIHelper(dba);
            var catalogService = new ReportCatalogService(configuration, NullLogger<ReportCatalogService>.Instance);
            var scopeService = new ReportScopeService(configuration, NullLogger<ReportScopeService>.Instance);
            var execService = new ReportExecutionService(configuration, scopeService, NullLogger<ReportExecutionService>.Instance);
            var exportService = new ReportExportService(configuration, execService, NullLogger<ReportExportService>.Instance);

            // ================================================================
            // TEST 1: Standard Employee Cannot Access Enterprise Leave Catalog
            // ================================================================
            await RunTestAsync("1. Standard Employee (3101 only) cannot access /api/EnterpriseLeaveReports/catalog (403)", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userStd, roleStdId, new[] { 3101 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var actionRes = await ctrl.GetLeaveCatalog();
                Assert(actionRes is ObjectResult obj && obj.StatusCode == 403, "Standard employee must be rejected with 403 Forbidden from leave reports catalog.");
            });

            // ================================================================
            // TEST 2: Standard Employee Cannot Access Scoped Employee Search
            // ================================================================
            await RunTestAsync("2. Standard Employee cannot access scoped employees /api/EnterpriseLeaveReports/employees (403)", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userStd, roleStdId, new[] { 3101 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var actionRes = await ctrl.GetScopedEmployees();
                Assert(actionRes is ObjectResult obj && obj.StatusCode == 403, "Standard employee must be rejected with 403 Forbidden from scoped employee search.");
            });

            // ================================================================
            // TEST 3: Standard Employee Can Access Only Own Leave Reports (3101)
            // ================================================================
            await RunTestAsync("3. Standard Employee can access only own leave reports (MY_LEAVE with scope SELF)", async () =>
            {
                var cat = await catalogService.GetCatalogAsync(userStd);
                Assert(cat != null && cat.Count > 0, "Standard employee should have personal reports.");
                Assert(cat.Any(r => r.ReportCode == "MY_LEAVE"), "Standard employee catalog must include MY_LEAVE.");
                Assert(!cat.Any(r => r.ReportCode == "EMPLOYEE_LEAVE_HISTORY"), "Standard employee catalog must NOT include EMPLOYEE_LEAVE_HISTORY.");
                Assert(!cat.Any(r => r.ReportCode == "LEAVE_REQUEST_REGISTER"), "Standard employee catalog must NOT include LEAVE_REQUEST_REGISTER.");

                var scope = await scopeService.ResolveScopeAsync("MY_LEAVE", "ORGANIZATION", userStd);
                Assert(scope.IsAuthorized, "Standard employee must be authorized for MY_LEAVE.");
                Assert(scope.ResolvedScope == "SELF", $"Standard employee scope must be locked to SELF, got {scope.ResolvedScope}");
            });

            // ================================================================
            // TEST 4: Reporting Manager Sees Only Hierarchy Employees in Scoped Lookup
            // ================================================================
            await RunTestAsync("4. Reporting Manager sees only hierarchy employees in scoped lookup (DIRECT_REPORTS)", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userMgr, roleMgrId, new[] { 3002, 3102 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var entCtrl = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseReportsController>.Instance);

                var actionRes = await entCtrl.GetScopedEmployees(search: pfx);
                Assert(actionRes is OkObjectResult, "Manager scoped employee search must succeed.");
                var ok = (OkObjectResult)actionRes;
                Assert(ok.Value != null, "Manager scoped employee search returned null Value.");

                dynamic val = ok.Value;
                var items = (IEnumerable<object>)val.data.items;
                var empList = items.Cast<dynamic>().ToList();

                Assert(empList.Any(e => (int)e.employeeID == empSubId), "Subordinate must be present in manager scoped employee list.");
                Assert(!empList.Any(e => (int)e.employeeID == empOutsideId), "Outside employee must NOT be present in manager scoped employee list.");
            });

            // ================================================================
            // TEST 5: Manager / Privileged User Cannot Request Employee Outside Scope
            // ================================================================
            await RunTestAsync("5. Manager or HR requesting report for outside employee throws 59403 / Access Denied", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[GetReport_EmployeeLeaveHistory]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userHr);
                cmd.Parameters.AddWithValue("@RequestedScope", "DEPARTMENT");
                cmd.Parameters.AddWithValue("@DepartmentID", dept1Id);
                cmd.Parameters.AddWithValue("@EmployeeID", empOutsideId); // Outside employee belongs to dept2Id

                bool threw59403 = false;
                try
                {
                    using var rdr = await cmd.ExecuteReaderAsync();
                }
                catch (SqlException ex) when (ex.Number == 59403)
                {
                    threw59403 = true;
                }
                Assert(threw59403, "Stored procedure must throw 59403 when employee outside authorized scope is requested.");
            });

            // ================================================================
            // TEST 6: Privileged HR User Sees Approved HR Scope
            // ================================================================
            await RunTestAsync("6. Privileged HR user (3002 + 3104) has authorized scope (ORGANIZATION / DEPARTMENT)", async () =>
            {
                var scope = await scopeService.ResolveScopeAsync("EMPLOYEE_LEAVE_HISTORY", "ORGANIZATION", userHr);
                Assert(scope.IsAuthorized, "HR user must be authorized for EMPLOYEE_LEAVE_HISTORY.");
                Assert(scope.ResolvedScope == "ORGANIZATION", $"HR user resolved scope expected ORGANIZATION, got {scope.ResolvedScope}");
            });

            // ================================================================
            // TEST 7: Fully Privileged Administrator Can Search All Authorized Employees
            // ================================================================
            await RunTestAsync("7. Fully Privileged Administrator can search all authorized employees", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userAdmin, roleAdminId, new[] { 3002, 3104, 3110, 3111, 3112 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var actionRes = await ctrl.GetScopedEmployees(search: pfx);
                Assert(actionRes is OkObjectResult, "Admin scoped employee search must succeed.");
                var ok = (OkObjectResult)actionRes;
                Assert(ok.Value != null, "Admin scoped employee search returned null Value.");

                dynamic val = ok.Value;
                var items = (IEnumerable<object>)val.data.items;
                var empList = items.Cast<dynamic>().ToList();

                Assert(empList.Any(e => (int)e.employeeID == empSubId), "Subordinate must be present in admin employee search.");
                Assert(empList.Any(e => (int)e.employeeID == empOutsideId), "Outside employee must be present in admin employee search.");
                Assert(empList.Any(e => (int)e.employeeID == empMgrId), "Manager must be present in admin employee search.");
            });

            // ================================================================
            // TEST 8 & 9: All 13 Canonical Leave Reports Present and Active
            // ================================================================
            await RunTestAsync("8 & 9. All 13 Canonical Leave Reports (and HR_LEAVE_BALANCES) present in catalog", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userAdmin, roleAdminId, new[] { 3002, 3104, 3110, 3111, 3112 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var actionRes = await ctrl.GetLeaveCatalog();
                Assert(actionRes is OkObjectResult, "Admin leave catalog fetch must succeed.");
                var ok = (OkObjectResult)actionRes;
                Assert(ok.Value != null, "Admin leave catalog fetch returned null Value.");

                dynamic val = ok.Value;
                var list = (List<ReportDefinitionDTO>)val.data;

                var expectedReports = new[]
                {
                    "EMPLOYEE_LEAVE_HISTORY",
                    "EMPLOYEE_LEAVE_BALANCE",
                    "EMPLOYEE_LEAVE_UTILIZATION",
                    "LEAVE_REQUEST_REGISTER",
                    "LEAVE_STATUS_SUMMARY",
                    "LEAVE_BY_TYPE",
                    "EMPLOYEES_ON_LEAVE",
                    "DEPARTMENT_LEAVE_SUMMARY",
                    "LEAVE_CANCELLATION_REPORT",
                    "LEAVE_BALANCE_ADJUSTMENT_HISTORY",
                    "LEAVE_APPROVAL_HISTORY",
                    "LEAVE_APPROVAL_TURNAROUND",
                    "LEAVE_TREND_SUMMARY"
                };

                foreach (var rep in expectedReports)
                {
                    Assert(list.Any(r => r.ReportCode == rep), $"Canonical report {rep} must be present in leave catalog.");
                }

                Assert(list.Count >= 13, $"Leave catalog must contain at least 13 reports, got {list.Count}");
            });

            // ================================================================
            // TEST 10-22: Execution of All 13 Canonical Leave Reports
            // ================================================================
            var reportsToTest = new (string Code, Dictionary<string, string?> Filters)[]
            {
                ("EMPLOYEE_LEAVE_HISTORY", new() { ["EmployeeID"] = empSubId.ToString() }),
                ("EMPLOYEE_LEAVE_BALANCE", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("EMPLOYEE_LEAVE_UTILIZATION", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("LEAVE_REQUEST_REGISTER", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("LEAVE_STATUS_SUMMARY", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("LEAVE_BY_TYPE", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("EMPLOYEES_ON_LEAVE", new() { ["StartDate"] = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"), ["EndDate"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd") }),
                ("DEPARTMENT_LEAVE_SUMMARY", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("LEAVE_CANCELLATION_REPORT", new() { ["StartDate"] = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"), ["EndDate"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd") }),
                ("LEAVE_BALANCE_ADJUSTMENT_HISTORY", new() { ["Year"] = DateTime.Today.Year.ToString() }),
                ("LEAVE_APPROVAL_HISTORY", new() { ["StartDate"] = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"), ["EndDate"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd") }),
                ("LEAVE_APPROVAL_TURNAROUND", new() { ["StartDate"] = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"), ["EndDate"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd") }),
                ("LEAVE_TREND_SUMMARY", new() { ["Year"] = DateTime.Today.Year.ToString() })
            };

            for (int i = 0; i < reportsToTest.Length; i++)
            {
                var rpt = reportsToTest[i];
                int testNum = 10 + i;
                await RunTestAsync($"{testNum}. Execute Leave Report Preview: {rpt.Code}", async () =>
                {
                    var req = new ReportRequestDTO
                    {
                        ReportCode = rpt.Code,
                        RequestedScope = "ORGANIZATION",
                        Filters = rpt.Filters,
                        PageNumber = 1,
                        PageSize = 25
                    };

                    var res = await execService.ExecuteReportPreviewAsync(req, userAdmin, "127.0.0.1", "Verifier");
                    Assert(res != null, $"Execution result for {rpt.Code} must not be null.");
                    Assert(res.Columns != null && res.Columns.Count > 0, $"Columns for {rpt.Code} must be populated.");
                    Assert(res.Metadata.ReportCategory == "LEAVE", $"Category for {rpt.Code} must be 'LEAVE', got '{res.Metadata.ReportCategory}'");

                    if (rpt.Code == "EMPLOYEE_LEAVE_HISTORY")
                    {
                        var reqDaysCol = res.Columns.FirstOrDefault(c => c.Key == "RequestedDays");
                        Assert(reqDaysCol != null, "RequestedDays column must be present in EMPLOYEE_LEAVE_HISTORY.");
                        Assert(reqDaysCol.DataType == "days", $"RequestedDays DataType must be 'days', got '{reqDaysCol.DataType}'.");
                        Assert(reqDaysCol.Alignment == "right", $"RequestedDays Alignment must be 'right', got '{reqDaysCol.Alignment}'.");

                        Assert(res.SummaryTotals.ContainsKey("RequestedDays"), "RequestedDays must be present in SummaryTotals.");
                        decimal totalDays = res.SummaryTotals["RequestedDays"];
                        Assert(totalDays == 4.0m, $"RequestedDays total must equal 4.0, got {totalDays}");

                        // Assert formatting for representative values (1.0, 0.5, 2.5, total 4.0 and 24.5)
                        Assert(NumberFormatHelper.FormatDays(1.0m, true) == "1 day", "1.0 days must format as '1 day'.");
                        Assert(NumberFormatHelper.FormatDays(0.5m, true) == "0.5 day", "0.5 days must format as '0.5 day'.");
                        Assert(NumberFormatHelper.FormatDays(2.5m, true) == "2.5 days", "2.5 days must format as '2.5 days'.");
                        Assert(NumberFormatHelper.FormatDays(4.0m, true) == "4 days", "4.0 days total must format as '4 days'.");
                        Assert(NumberFormatHelper.FormatDays(24.5m, true) == "24.5 days", "24.5 days total must format as '24.5 days', NEVER 'LKR 24.50'.");
                    }
                });
            }

            // ================================================================
            // TEST 23: Inactive Historical Employees Remain Reportable
            // ================================================================
            await RunTestAsync("23. Inactive historical employees remain reportable when authorized", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userAdmin, roleAdminId, new[] { 3002, 3104, 3110, 3111, 3112 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var actionRes = await ctrl.GetScopedEmployees(search: pfx + "EMP_INACT", activeOnly: false);
                Assert(actionRes is OkObjectResult, "Scoped employee search with activeOnly=false must succeed.");
                var ok = (OkObjectResult)actionRes;
                Assert(ok.Value != null, "Scoped employee search with activeOnly=false returned null Value.");

                dynamic val = ok.Value;
                var items = (IEnumerable<object>)val.data.items;
                var empList = items.Cast<dynamic>().ToList();

                Assert(empList.Any(e => (int)e.employeeID == empInactiveId), "Inactive historical employee must be returned when activeOnly=false.");
            });

            // ================================================================
            // TEST 24: Inactive Leave Types Retain Historical Names
            // ================================================================
            await RunTestAsync("24. Inactive leave types retain historical names in report outputs", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create a temporary inactive leave type and assign a balance
                int inactLtId = 0;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_LeaveTypes] ([LeaveTypeCode], [LeaveTypeName], [DefaultDays], [IsActive], [CreatedBy])
                    VALUES (@C, @N, 10, 0, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@C", pfx + "INACT_LT");
                    cmd.Parameters.AddWithValue("@N", "Historical Sabbatical " + pfx);
                    inactLtId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_EmployeeLeaveBalances] (
                        [EmployeeID], [LeaveTypeID], [LeaveYear], [AllocatedDays], [CarriedDays],
                        [AdjustedDays], [UsedDays], [PendingDays], [IsActive], [CreatedBy]
                    ) VALUES (
                        @EmpID, @LT, @Year, 10, 0, 0, 5, 0, 1, 'Verifier'
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", empSubId);
                    cmd.Parameters.AddWithValue("@LT", inactLtId);
                    cmd.Parameters.AddWithValue("@Year", DateTime.Today.Year);
                    await cmd.ExecuteNonQueryAsync();
                }

                var req = new ReportRequestDTO
                {
                    ReportCode = "EMPLOYEE_LEAVE_BALANCE",
                    RequestedScope = "ORGANIZATION",
                    Filters = new() { ["EmployeeID"] = empSubId.ToString(), ["Year"] = DateTime.Today.Year.ToString() },
                    PageNumber = 1,
                    PageSize = 50
                };

                var res = await execService.ExecuteReportPreviewAsync(req, userAdmin, "127.0.0.1", "Verifier");
                Assert(res.Rows.Any(r => r.ContainsKey("LeaveTypeName") && r["LeaveTypeName"]?.ToString()?.Contains("Historical Sabbatical") == true),
                    "Historical sabbatical leave balance row must retain its historic leave type name.");
            });

            // ================================================================
            // TEST 25: Direct Cross-Scope Parameter Tampering Rejected with 403 / 59403
            // ================================================================
            await RunTestAsync("25. Direct cross-scope employee tampering is rejected by controller / proc", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userMgr, roleMgrId, new[] { 3002, 3102 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var entCtrl = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseReportsController>.Instance)
                {
                    ControllerContext = new ControllerContext { HttpContext = httpCtx }
                };

                var req = new ReportRequestDTO
                {
                    ReportCode = "TEAM_LEAVE",
                    RequestedScope = "DIRECT_REPORTS",
                    Filters = new() { ["EmployeeID"] = empOutsideId.ToString() }
                };

                var actionRes = await entCtrl.PreviewReport("TEAM_LEAVE", req);
                Assert(actionRes is ObjectResult obj && (obj.StatusCode == 400 || obj.StatusCode == 403),
                    "Manager requesting outside employee via controller must be rejected with 400/403.");
            });

            // ================================================================
            // TEST 26: Export Authorization Enforcement (3110, 3111, 3112)
            // ================================================================
            await RunTestAsync("26. Export authorization enforcement (PDF: 3110, Excel: 3111, CSV: 3112)", async () =>
            {
                // userHr has 3002 + 3104, but NO export permissions (3110, 3111, 3112)
                var httpCtx = CreateAuthenticatedContext(userHr, roleHrId, new[] { 3002, 3104 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var exportReq = new ReportExportRequestDTO
                {
                    ReportCode = "LEAVE_STATUS_SUMMARY",
                    RequestedScope = "ORGANIZATION"
                };

                // PDF without 3110 -> 403
                var pdfRes = await ctrl.ExportPdf(exportReq);
                Assert(pdfRes is ObjectResult pdfObj && pdfObj.StatusCode == 403, "PDF export without 3110 must return 403.");

                // Excel without 3111 -> 403
                var excelRes = await ctrl.ExportExcel(exportReq);
                Assert(excelRes is ObjectResult xlObj && xlObj.StatusCode == 403, "Excel export without 3111 must return 403.");

                // CSV without 3112 -> 403
                var csvRes = await ctrl.ExportCsv(exportReq);
                Assert(csvRes is ObjectResult csvObj && csvObj.StatusCode == 403, "CSV export without 3112 must return 403.");
            });

            // ================================================================
            // TEST 27: Export Generation Verification (PDF, Excel, CSV with Formula Defense)
            // ================================================================
            await RunTestAsync("27. Corporate Export Generation (QuestPDF %PDF, ClosedXML PK, CSV BOM & Formula Defense)", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userAdmin, roleAdminId, new[] { 3002, 3104, 3110, 3111, 3112 });
                var accessor = new HttpContextAccessor { HttpContext = httpCtx };
                var ctrl = new EnterpriseLeaveReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, accessor, NullLogger<EnterpriseLeaveReportsController>.Instance);

                var exportReq = new ReportExportRequestDTO
                {
                    ReportCode = "EMPLOYEE_LEAVE_HISTORY",
                    RequestedScope = "ORGANIZATION",
                    Filters = new() { ["EmployeeID"] = empSubId.ToString() }
                };

                // 1. PDF
                var pdfRes = await ctrl.ExportPdf(exportReq);
                Assert(pdfRes is FileContentResult, "Admin PDF export must return FileContentResult.");
                var pdfFile = (FileContentResult)pdfRes;
                Assert(pdfFile.ContentType == "application/pdf", "Content type must be application/pdf.");
                var pdfHeader = Encoding.ASCII.GetString(pdfFile.FileContents.Take(4).ToArray());
                Assert(pdfHeader.StartsWith("%PDF"), $"PDF must start with %PDF magic bytes, got '{pdfHeader}'");

                // 2. Excel
                var xlRes = await ctrl.ExportExcel(exportReq);
                Assert(xlRes is FileContentResult, "Admin Excel export must return FileContentResult.");
                var xlFile = (FileContentResult)xlRes;
                Assert(xlFile.ContentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Content type must be OpenXML sheet.");
                var xlHeader = Encoding.ASCII.GetString(xlFile.FileContents.Take(2).ToArray());
                Assert(xlHeader == "PK", $"Excel must start with PK zip header, got '{xlHeader}'");

                // 3. CSV
                var csvRes = await ctrl.ExportCsv(exportReq);
                Assert(csvRes is FileContentResult, "Admin CSV export must return FileContentResult.");
                var csvFile = (FileContentResult)csvRes;
                Assert(csvFile.ContentType.StartsWith("text/csv"), $"Content type must be text/csv, got {csvFile.ContentType}");

                // Validate UTF-8 BOM (\uFEFF -> 0xEF, 0xBB, 0xBF)
                Assert(csvFile.FileContents.Length >= 3 &&
                       csvFile.FileContents[0] == 0xEF &&
                       csvFile.FileContents[1] == 0xBB &&
                       csvFile.FileContents[2] == 0xBF,
                       "CSV must start with UTF-8 Byte Order Mark (BOM).");

                // Validate Formula Injection Defense
                var csvContent = Encoding.UTF8.GetString(csvFile.FileContents);
                Assert(csvContent.Contains("FormulaInjectionTest"), "CSV must include the test record.");
                Assert(!csvContent.Contains(",=FormulaInjectionTest"), "Formula prefix '=' must be sanitized to prevent execution in spreadsheet software.");
            });

            // ================================================================
            // TEST 28: Read-Only Database Guarantee & Audit Trail Logging
            // ================================================================
            await RunTestAsync("28. Read-only database guarantee, audit logging in GP_ReportExportHistory, no password leaks", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Check leave requests count before and after preview
                int reqCountBefore;
                using (var cmd = new SqlCommand("SELECT COUNT(1) FROM [dbo].[GP_LeaveRequests] WHERE [IsActive] = 1;", con))
                {
                    reqCountBefore = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Run preview
                var req = new ReportRequestDTO
                {
                    ReportCode = "LEAVE_STATUS_SUMMARY",
                    RequestedScope = "ORGANIZATION",
                    PageNumber = 1,
                    PageSize = 100
                };
                var previewRes = await execService.ExecuteReportPreviewAsync(req, userAdmin, "127.0.0.1", "Verifier");

                int reqCountAfter;
                using (var cmd = new SqlCommand("SELECT COUNT(1) FROM [dbo].[GP_LeaveRequests] WHERE [IsActive] = 1;", con))
                {
                    reqCountAfter = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                Assert(reqCountBefore == reqCountAfter, "Report execution must be strictly read-only and never mutate leave requests.");

                // 2. Check GP_ReportExportHistory
                using (var cmd = new SqlCommand("SELECT COUNT(1) FROM [dbo].[GP_ReportExportHistory] WHERE [ReportCode] = 'LEAVE_STATUS_SUMMARY' AND [RequestedBy] = @UID;", con))
                {
                    cmd.Parameters.AddWithValue("@UID", userAdmin);
                    int auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(auditCount > 0, "Report execution must write an audit record to GP_ReportExportHistory.");
                }

                // 3. Check that returned rows do NOT contain password hashes or internal sensitive secrets
                foreach (var row in previewRes.Rows)
                {
                    Assert(!row.ContainsKey("PasswordHash"), "Report results must never expose PasswordHash.");
                    Assert(!row.ContainsKey("Password"), "Report results must never expose Password.");
                }
            });
        }
        finally
        {
            // ----------------------------------------------------------------
            // Teardown / Cleanup
            // ----------------------------------------------------------------
            try
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean test data
                using (var cmd = new SqlCommand(@"
                    DELETE FROM [dbo].[GP_ReportExportHistory] WHERE [RequestedBy] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[GP_LeaveCancellationRequests] WHERE [CancellationReason] LIKE '%Travel rescheduled%';
                    DELETE FROM [dbo].[GP_LeaveRequestApprovals] WHERE [Comments] LIKE '%FormulaComments%';
                    DELETE FROM [dbo].[GP_LeaveRequests] WHERE [RequestNumber] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[GP_LeaveBalanceAdjustments] WHERE [EmployeeID] IN (SELECT [EmployeeID] FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] LIKE @Pfx + '%');
                    DELETE FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [EmployeeID] IN (SELECT [EmployeeID] FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] LIKE @Pfx + '%');
                    DELETE FROM [dbo].[GP_RoleWiseUsers] WHERE [UserID] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] IN (SELECT [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE 'Role_' + @Pfx + '%');
                    DELETE FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] IN (SELECT [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE 'Role_' + @Pfx + '%');
                    DELETE FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE 'Role_' + @Pfx + '%';
                    DELETE FROM [dbo].[GP_Users] WHERE [LoginID] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeCode] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[GP_Departments] WHERE [DepartmentCode] LIKE @Pfx + '%';
                    DELETE FROM [dbo].[GP_Designations] WHERE [DesignationCode] LIKE @Pfx + '%';", con))
                {
                    cmd.Parameters.AddWithValue("@Pfx", pfx);
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch (Exception cleanupEx)
            {
                Console.WriteLine($"[WARNING] Cleanup encountered non-fatal error: {cleanupEx.Message}");
            }
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Verification Complete. Passed: {_passedCount}, Failed: {_failedCount}");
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
}

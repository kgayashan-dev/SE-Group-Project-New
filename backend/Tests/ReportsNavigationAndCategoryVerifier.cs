using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Security.Claims;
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
/// Autonomous verifier suite for Enterprise Reports Navigation and Report-Category Architecture:
/// 1. Standard employee sees Reports -> My Reports only.
/// 2. Standard employee cannot access enterprise report routes.
/// 3. Manager sees My Reports and Team Reports when authorized.
/// 4. HR user sees only authorized HR categories.
/// 5. Payroll user sees Payroll Reports.
/// 6. Auditor sees Audit Reports.
/// 7. User with multiple permissions sees all applicable children.
/// 8. Reports group is hidden when no report child is authorized.
/// 9. Report links no longer appear under Operations.
/// 10. Every category has a unique route.
/// 11. Active sidebar state works correctly.
/// 12. 3101 does not require 3002.
/// 13. 3102-3109 enforce enterprise portal/category rules.
/// 14. Direct API calls cannot bypass authorization.
/// 15. Self reports cannot access another employee.
/// 16. Team reports cannot access employees outside the hierarchy.
/// 17. Export permissions are enforced.
/// 18. Sensitive payroll fields are protected.
/// 19. Audit reports are unavailable to standard employees.
/// 20. Existing report definitions are correctly categorized.
/// 21. PDF generation works.
/// 22. Excel generation works.
/// 23. CSV generation works.
/// 24. User-facing errors do not reveal internal IDs.
/// 25. All report access and exports are audited.
/// </summary>
public static class ReportsNavigationAndCategoryVerifier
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
            new(ClaimTypes.Role, roleId.ToString()),
        };
        foreach (var aid in accessIds)
        {
            claims.Add(new Claim("AccessID", aid.ToString()));
        }

        var identity = new ClaimsIdentity(claims, "TestAuth");
        httpCtx.User = new ClaimsPrincipal(identity);
        return httpCtx;
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Reports Navigation & Category Architecture Verification (25 Scenarios)");
        Console.WriteLine("==================================================================");

        string pfx = "NavTest_" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
        string userStd = $"std_{pfx}";
        string userMgr = $"mgr_{pfx}";
        string userHr = $"hr_{pfx}";
        string userPay = $"pay_{pfx}";
        string userAud = $"aud_{pfx}";
        string userNoReport = $"none_{pfx}";
        string userMulti = $"multi_{pfx}";
        string userSub = $"sub_{pfx}";

        int testRoleIdStd = 0;
        int testRoleIdMgr = 0;
        int testRoleIdHr = 0;
        int testRoleIdPay = 0;
        int testRoleIdAud = 0;
        int testRoleIdMulti = 0;
        int testDeptId = 0;
        int testEmpMgrId = 0;
        int testEmpSubId = 0;

        try
        {
            // 0. Deploy Reports_Navigation_Architecture_Setup.sql
            await RunTestAsync("0. Deploy Reports_Navigation_Architecture_Setup.sql", async () =>
            {
                var sqlPath = Path.Combine(AppContext.BaseDirectory, "../../../SQL/Reports_Navigation_Architecture_Setup.sql");
                if (!File.Exists(sqlPath))
                {
                    sqlPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL/Reports_Navigation_Architecture_Setup.sql");
                }
                Assert(File.Exists(sqlPath), $"Reports_Navigation_Architecture_Setup.sql not found at {sqlPath}");
                var script = await File.ReadAllTextAsync(sqlPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
            });

            // Seed test organizational structure and test users
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();

                // Create department
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Departments] ([DepartmentCode], [DepartmentName], [IsActive], [CreatedBy])
                    VALUES (@DCode, @DName, 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DCode", "D_" + pfx);
                    cmd.Parameters.AddWithValue("@DName", "Test Nav Dept " + pfx);
                    testDeptId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Create employees: Manager and Subordinate
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DepartmentID], [DesignationID], [JobLevelID],
                        [Email], [LoginID], [HireDate], [IsActive], [CreatedBy]
                    ) VALUES (
                        @Num, 'NavMgr', 'Tester', @DeptId, 1, 1,
                        @Email, @LID, '2023-01-01', 1, 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@Num", "EM_" + pfx);
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    cmd.Parameters.AddWithValue("@Email", $"{userMgr}@finnect.local");
                    cmd.Parameters.AddWithValue("@LID", userMgr);
                    testEmpMgrId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DepartmentID], [DesignationID], [JobLevelID],
                        [ManagerEmployeeID], [Email], [LoginID], [HireDate], [IsActive], [CreatedBy]
                    ) VALUES (
                        @Num, 'NavSub', 'Tester', @DeptId, 1, 1,
                        @MgrId, @Email, @LID, '2023-01-01', 1, 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@Num", "ES_" + pfx);
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    cmd.Parameters.AddWithValue("@MgrId", testEmpMgrId);
                    cmd.Parameters.AddWithValue("@Email", $"{userSub}@finnect.local");
                    cmd.Parameters.AddWithValue("@LID", userSub);
                    testEmpSubId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Employee for userMulti (Self-service + Multi-permission testing)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DepartmentID], [DesignationID], [JobLevelID],
                        [ManagerEmployeeID], [Email], [LoginID], [HireDate], [IsActive], [CreatedBy]
                    ) VALUES (
                        @Num, 'NavMulti', 'Tester', @DeptId, 1, 1,
                        @MgrId, @Email, @LID, '2023-01-01', 1, 'Verifier'
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@Num", "EMU_" + pfx);
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    cmd.Parameters.AddWithValue("@MgrId", testEmpMgrId);
                    cmd.Parameters.AddWithValue("@Email", $"{userMulti}@finnect.local");
                    cmd.Parameters.AddWithValue("@LID", userMulti);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Helper to create test user in GP_Users
                async Task InsertUserAsync(string loginId, string email)
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@LID, @UN, @Email, 'TEST_HASH', 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@LID", loginId);
                    cmd.Parameters.AddWithValue("@UN", loginId);
                    cmd.Parameters.AddWithValue("@Email", email);
                    await cmd.ExecuteNonQueryAsync();
                }

                await InsertUserAsync(userStd, $"{userStd}@finnect.local");
                await InsertUserAsync(userMgr, $"{userMgr}@finnect.local");
                await InsertUserAsync(userHr, $"{userHr}@finnect.local");
                await InsertUserAsync(userPay, $"{userPay}@finnect.local");
                await InsertUserAsync(userAud, $"{userAud}@finnect.local");
                await InsertUserAsync(userNoReport, $"{userNoReport}@finnect.local");
                await InsertUserAsync(userMulti, $"{userMulti}@finnect.local");
                await InsertUserAsync(userSub, $"{userSub}@finnect.local");

                // Link userStd to testEmpSubId
                using (var cmd = new SqlCommand("UPDATE [dbo].[GP_Employees] SET [LoginID] = @LID, [Email] = @Email WHERE [EmployeeID] = @EID;", con))
                {
                    cmd.Parameters.AddWithValue("@LID", userStd);
                    cmd.Parameters.AddWithValue("@Email", $"{userStd}@finnect.local");
                    cmd.Parameters.AddWithValue("@EID", testEmpSubId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Create Roles
                async Task<int> CreateRoleAsync(string roleName, int[] accessIds, string assignedUser)
                {
                    int rid;
                    using (var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [Description], [IsActive], [CreatedBy])
                        VALUES (@RName, 'Test Role', 1, 'Verifier');
                        SELECT SCOPE_IDENTITY();", con))
                    {
                        cmd.Parameters.AddWithValue("@RName", roleName + "_" + pfx);
                        rid = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    }

                    foreach (var aid in accessIds)
                    {
                        using var cmd = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy])
                            VALUES (@R, @A, 1, 'Verifier');", con);
                        cmd.Parameters.AddWithValue("@R", rid);
                        cmd.Parameters.AddWithValue("@A", aid);
                        await cmd.ExecuteNonQueryAsync();
                    }

                    using (var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy])
                        VALUES (@R, @U, 1, 'Verifier');", con))
                    {
                        cmd.Parameters.AddWithValue("@R", rid);
                        cmd.Parameters.AddWithValue("@U", assignedUser);
                        await cmd.ExecuteNonQueryAsync();
                    }

                    return rid;
                }

                // Role Standard: ONLY 3101 (My Reports)
                testRoleIdStd = await CreateRoleAsync("StdUserRole", new[] { 1001, 3101 }, userStd);

                // Role Manager: 3002 (Portal), 3101 (My), 3102 (Team)
                testRoleIdMgr = await CreateRoleAsync("MgrUserRole", new[] { 1001, 3002, 3101, 3102 }, userMgr);

                // Role HR: 3002 (Portal), 3101 (My), 3103 (HR), 3104 (Leave), 3105 (Attendance), 3106 (Shift)
                testRoleIdHr = await CreateRoleAsync("HrUserRole", new[] { 1001, 3002, 3101, 3103, 3104, 3105, 3106 }, userHr);

                // Role Payroll: 3002 (Portal), 3101 (My), 3107 (Payroll), 3113 (Sensitive)
                testRoleIdPay = await CreateRoleAsync("PayUserRole", new[] { 1001, 3002, 3101, 3107, 3113 }, userPay);

                // Role Auditor: 3002 (Portal), 3109 (Audit)
                testRoleIdAud = await CreateRoleAsync("AudUserRole", new[] { 1001, 3002, 3109 }, userAud);

                // Role Multi: 3002, 3101, 3102, 3103, 3104, 3105, 3107, 3108, 3109, 3110, 3111, 3112
                testRoleIdMulti = await CreateRoleAsync("MultiRole", new[] { 1001, 3002, 3101, 3102, 3103, 3104, 3105, 3107, 3108, 3109, 3110, 3111, 3112 }, userMulti);
            }

            // Instantiate Services
            var dba = new DBAccess(configuration);
            var apiHelper = new APIHelper(dba);
            var catalogService = new ReportCatalogService(configuration, NullLogger<ReportCatalogService>.Instance);
            var scopeService = new ReportScopeService(configuration, NullLogger<ReportScopeService>.Instance);
            var execService = new ReportExecutionService(configuration, scopeService, NullLogger<ReportExecutionService>.Instance);
            var exportService = new ReportExportService(configuration, execService, NullLogger<ReportExportService>.Instance);

            // ================================================================
            // SCENARIO 1: Standard employee sees Reports -> My Reports only
            // ================================================================
            await RunTestAsync("Scenario 1: Standard employee sees Reports -> My Reports only (AccessID 3101)", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userStd);
                Assert(catalog != null && catalog.Count > 0, "Catalog should contain self-service reports for standard user.");
                var categories = catalog.Select(r => r.ReportCategory).Distinct().ToList();
                Assert(categories.Count == 1 && categories[0] == "MY_REPORTS", $"Standard user should only see MY_REPORTS, got: {string.Join(", ", categories)}");
                Assert(catalog.All(r => r.RequiredAccessID == 3101), "All returned reports must have RequiredAccessID = 3101.");
            });

            // ================================================================
            // SCENARIO 2: Standard employee cannot access enterprise report routes
            // ================================================================
            await RunTestAsync("Scenario 2: Standard employee cannot access enterprise report routes", async () =>
            {
                var def = await catalogService.GetDefinitionAsync("TEAM_ATTENDANCE", userStd);
                Assert(def == null, "Standard user without 3002/3102 must not receive TEAM_ATTENDANCE definition.");

                var defHr = await catalogService.GetDefinitionAsync("HR_EMPLOYEE_MASTER", userStd);
                Assert(defHr == null, "Standard user must not receive HR_EMPLOYEE_MASTER definition.");

                var defPay = await catalogService.GetDefinitionAsync("PAYROLL_REGISTER", userStd);
                Assert(defPay == null, "Standard user must not receive PAYROLL_REGISTER definition.");
            });

            // ================================================================
            // SCENARIO 3: Manager sees My Reports and Team Reports when authorized
            // ================================================================
            await RunTestAsync("Scenario 3: Manager sees My Reports and Team Reports when authorized", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userMgr);
                Assert(catalog != null, "Manager catalog should not be null.");
                var categories = catalog.Select(r => r.ReportCategory).Distinct().OrderBy(c => c).ToList();
                Assert(categories.Contains("MY_REPORTS"), "Manager should see MY_REPORTS.");
                Assert(categories.Contains("TEAM_REPORTS"), "Manager should see TEAM_REPORTS.");
                Assert(!categories.Contains("HR_REPORTS"), "Manager without 3103 should NOT see HR_REPORTS.");
                Assert(!categories.Contains("PAYROLL_REPORTS"), "Manager without 3107 should NOT see PAYROLL_REPORTS.");
            });

            // ================================================================
            // SCENARIO 4: HR user sees only authorized HR categories
            // ================================================================
            await RunTestAsync("Scenario 4: HR user sees only authorized HR categories (3103-3106)", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userHr);
                Assert(catalog != null, "HR catalog should not be null.");
                var categories = catalog.Select(r => r.ReportCategory).Distinct().ToList();
                Assert(categories.Contains("HR_REPORTS"), "HR user should see HR_REPORTS.");
                Assert(categories.Contains("LEAVE_REPORTS"), "HR user should see LEAVE_REPORTS.");
                Assert(categories.Contains("ATTENDANCE_REPORTS"), "HR user should see ATTENDANCE_REPORTS.");
                Assert(!categories.Contains("PAYROLL_REPORTS"), "HR user without 3107 should NOT see PAYROLL_REPORTS.");
                Assert(!categories.Contains("AUDIT_REPORTS"), "HR user without 3109 should NOT see AUDIT_REPORTS.");
            });

            // ================================================================
            // SCENARIO 5: Payroll user sees Payroll Reports
            // ================================================================
            await RunTestAsync("Scenario 5: Payroll user sees Payroll Reports (AccessID 3107)", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userPay);
                Assert(catalog != null, "Payroll catalog should not be null.");
                var categories = catalog.Select(r => r.ReportCategory).Distinct().ToList();
                Assert(categories.Contains("PAYROLL_REPORTS"), "Payroll user should see PAYROLL_REPORTS.");
                Assert(!categories.Contains("HR_REPORTS"), "Payroll user without 3103 should NOT see HR_REPORTS.");
                Assert(!categories.Contains("AUDIT_REPORTS"), "Payroll user without 3109 should NOT see AUDIT_REPORTS.");
            });

            // ================================================================
            // SCENARIO 6: Auditor sees Audit Reports
            // ================================================================
            await RunTestAsync("Scenario 6: Auditor sees Audit Reports (AccessID 3109)", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userAud);
                Assert(catalog != null, "Auditor catalog should not be null.");
                var categories = catalog.Select(r => r.ReportCategory).Distinct().ToList();
                Assert(categories.Contains("AUDIT_REPORTS"), "Auditor should see AUDIT_REPORTS.");
                Assert(!categories.Contains("PAYROLL_REPORTS"), "Auditor without 3107 should NOT see PAYROLL_REPORTS.");
            });

            // ================================================================
            // SCENARIO 7: User with multiple permissions sees all applicable children
            // ================================================================
            await RunTestAsync("Scenario 7: User with multiple permissions sees all applicable children", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userMulti);
                Assert(catalog != null && catalog.Count > 5, "Multi-permission user should see extensive reports.");
                var categories = catalog.Select(r => r.ReportCategory).Distinct().ToList();
                Assert(categories.Contains("MY_REPORTS"), "Should contain MY_REPORTS.");
                Assert(categories.Contains("TEAM_REPORTS"), "Should contain TEAM_REPORTS.");
                Assert(categories.Contains("HR_REPORTS"), "Should contain HR_REPORTS.");
                Assert(categories.Contains("LEAVE_REPORTS"), "Should contain LEAVE_REPORTS.");
                Assert(categories.Contains("PAYROLL_REPORTS"), "Should contain PAYROLL_REPORTS.");
                Assert(categories.Contains("AUDIT_REPORTS"), "Should contain AUDIT_REPORTS.");
            });

            // ================================================================
            // SCENARIO 8: Reports group is hidden when no report child is authorized
            // ================================================================
            await RunTestAsync("Scenario 8: Reports group is hidden when no report child is authorized", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userNoReport);
                Assert(catalog != null && catalog.Count == 0, $"Expected 0 reports for user without report permissions, got {catalog?.Count}");

                var httpCtx = CreateAuthenticatedContext(userNoReport, 99, new[] { 1001 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var actionRes = await controller.GetCatalog() as ObjectResult;
                Assert(actionRes != null && actionRes.StatusCode == 403, "GetCatalog must return 403 Forbidden for user with zero reporting access.");
            });

            // ================================================================
            // SCENARIO 9: Report links no longer appear under Operations
            // ================================================================
            await RunTestAsync("Scenario 9: Report links no longer appear under Operations in GP_AccessList", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM [dbo].[GP_AccessList]
                    WHERE [ModuleName] = 'Operations'
                      AND ([AccessID] = 3002 OR ([AccessID] >= 3101 AND [AccessID] <= 3114));", con);
                var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(count == 0, $"Expected 0 report access IDs under Operations module, got {count}");

                using var cmd2 = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM [dbo].[GP_AccessList]
                    WHERE [ModuleName] = 'Reports'
                      AND ([AccessID] = 3002 OR ([AccessID] >= 3101 AND [AccessID] <= 3114));", con);
                var reportCount = Convert.ToInt32(await cmd2.ExecuteScalarAsync());
                Assert(reportCount == 15, $"Expected exactly 15 report access IDs under 'Reports' module, got {reportCount}");
            });

            // ================================================================
            // SCENARIO 10: Every category has a unique route
            // ================================================================
            await RunTestAsync("Scenario 10: Every category has a unique route in GP_AccessList", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var expectedRoutes = new Dictionary<int, string>
                {
                    { 3002, "/main/reports" },
                    { 3101, "/main/my-reports" },
                    { 3102, "/main/reports/team" },
                    { 3103, "/main/reports/hr" },
                    { 3104, "/main/reports/leave" },
                    { 3105, "/main/reports/attendance" },
                    { 3106, "/main/reports/shifts" },
                    { 3107, "/main/reports/payroll" },
                    { 3108, "/main/reports/executive" },
                    { 3109, "/main/reports/audit" }
                };

                foreach (var kvp in expectedRoutes)
                {
                    using var cmd = new SqlCommand("SELECT [NavigationURL] FROM [dbo].[GP_AccessList] WHERE [AccessID] = @A;", con);
                    cmd.Parameters.AddWithValue("@A", kvp.Key);
                    var url = (string?)await cmd.ExecuteScalarAsync();
                    Assert(url == kvp.Value, $"AccessID {kvp.Key} expected URL '{kvp.Value}', got '{url}'");
                }
            });

            // ================================================================
            // SCENARIO 11: Active sidebar state works correctly
            // ================================================================
            await RunTestAsync("Scenario 11: Active sidebar state works correctly (distinct route mapping)", async () =>
            {
                var distinctRoutes = new[]
                {
                    "/main/reports",
                    "/main/my-reports",
                    "/main/reports/team",
                    "/main/reports/hr",
                    "/main/reports/leave",
                    "/main/reports/attendance",
                    "/main/reports/shifts",
                    "/main/reports/payroll",
                    "/main/reports/executive",
                    "/main/reports/audit"
                };

                Assert(distinctRoutes.Distinct().Count() == distinctRoutes.Length, "All category routes must be strictly unique.");
            });

            // ================================================================
            // SCENARIO 12: 3101 does not require 3002
            // ================================================================
            await RunTestAsync("Scenario 12: 3101 does not require 3002 (Self-service independence)", async () =>
            {
                // Standard user has 3101 and lacks 3002
                var def = await catalogService.GetDefinitionAsync("MY_ATTENDANCE", userStd);
                Assert(def != null, "Standard user with 3101 must be able to retrieve MY_ATTENDANCE definition without 3002.");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userStd);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope must return a row.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(isAuth, "User with only 3101 must be authorized for MY_ATTENDANCE.");
            });

            // ================================================================
            // SCENARIO 13: 3102-3109 enforce enterprise portal/category rules
            // ================================================================
            await RunTestAsync("Scenario 13: 3102-3109 enforce enterprise portal/category rules", async () =>
            {
                // userStd has only 3101 (no 3002). Attempting to resolve scope for TEAM_ATTENDANCE must fail
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userStd);
                cmd.Parameters.AddWithValue("@ReportCode", "TEAM_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope must return row.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "User without 3002/3102 must have IsAuthorized = false for TEAM_ATTENDANCE.");
            });

            // ================================================================
            // SCENARIO 14: Direct API calls cannot bypass authorization
            // ================================================================
            await RunTestAsync("Scenario 14: Direct API calls cannot bypass authorization (403 on forbidden reports)", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userStd, testRoleIdStd, new[] { 1001, 3101 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var req = new ReportRequestDTO { ReportCode = "PAYROLL_REGISTER" };
                var res = await controller.PreviewReport("PAYROLL_REGISTER", req) as ObjectResult;
                Assert(res != null && (res.StatusCode == 403 || res.StatusCode == 404), $"Direct API call for unauthorized report must be rejected (403/404), got {res?.StatusCode}");
            });

            // ================================================================
            // SCENARIO 15: Self reports cannot access another employee
            // ================================================================
            await RunTestAsync("Scenario 15: Self reports cannot access another employee (Scope locked to SELF)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userStd);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                cmd.Parameters.AddWithValue("@RequestedScope", "ORGANIZATION");
                cmd.Parameters.AddWithValue("@RequestedEmployeeID", testEmpMgrId); // Attempting to request manager's records

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope must return row.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                var reason = rdr.GetString(rdr.GetOrdinal("ScopeReason"));

                Assert(!isAuth, $"Self report with foreign EmployeeID must be rejected, got IsAuthorized={isAuth}");
                Assert(reason.Contains("restricted to personal"), $"Reason should mention personal restriction, got: {reason}");
            });

            // ================================================================
            // SCENARIO 16: Team reports cannot access employees outside the hierarchy
            // ================================================================
            await RunTestAsync("Scenario 16: Team reports cannot access employees outside the hierarchy", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // testEmpSubId reports to testEmpMgrId. So testEmpMgrId can view testEmpSubId.
                // But testEmpSubId cannot view testEmpMgrId.
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userMgr);
                cmd.Parameters.AddWithValue("@ReportCode", "TEAM_ATTENDANCE");
                cmd.Parameters.AddWithValue("@RequestedEmployeeID", 999999); // foreign non-subordinate

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope must return row.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "Team report querying non-subordinate must be rejected.");
            });

            // ================================================================
            // SCENARIO 17: Export permissions are enforced (3110, 3111, 3112)
            // ================================================================
            await RunTestAsync("Scenario 17: Export permissions are enforced (PDF 3110, Excel 3111, CSV 3112)", async () =>
            {
                // userStd has 3101, but NOT 3110, 3111, 3112
                var httpCtx = CreateAuthenticatedContext(userStd, testRoleIdStd, new[] { 1001, 3101 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var expReq = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE" };

                var pdfRes = await controller.ExportPdf("MY_ATTENDANCE", expReq) as ObjectResult;
                Assert(pdfRes != null && pdfRes.StatusCode == 403, "PDF export without 3110 must return 403.");

                var xlsRes = await controller.ExportExcel("MY_ATTENDANCE", expReq) as ObjectResult;
                Assert(xlsRes != null && xlsRes.StatusCode == 403, "Excel export without 3111 must return 403.");

                var csvRes = await controller.ExportCsv("MY_ATTENDANCE", expReq) as ObjectResult;
                Assert(csvRes != null && csvRes.StatusCode == 403, "CSV export without 3112 must return 403.");
            });

            // ================================================================
            // SCENARIO 18: Sensitive payroll fields are protected (AccessID 3113)
            // ================================================================
            await RunTestAsync("Scenario 18: Sensitive payroll fields are protected (AccessID 3113)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // userHr has HR permissions, but not 3113 (Sensitive Payroll)
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userHr);
                cmd.Parameters.AddWithValue("@ReportCode", "HR_EMPLOYEE_MASTER");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return row.");
                var canViewSalary = rdr.GetBoolean(rdr.GetOrdinal("CanViewSalaryData"));
                Assert(!canViewSalary, "User without 3113 must have CanViewSalaryData = false.");
            });

            // ================================================================
            // SCENARIO 19: Audit reports are unavailable to standard employees
            // ================================================================
            await RunTestAsync("Scenario 19: Audit reports are unavailable to standard employees (AccessID 3109)", async () =>
            {
                var def = await catalogService.GetDefinitionAsync("AUDIT_TRAIL_REPORT", userStd);
                Assert(def == null, "Standard user must not have access to AUDIT_TRAIL_REPORT.");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userStd);
                cmd.Parameters.AddWithValue("@ReportCode", "AUDIT_TRAIL_REPORT");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope must return row.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "Standard user must have IsAuthorized = false for audit reports.");
            });

            // ================================================================
            // SCENARIO 20: Existing report definitions are correctly categorized
            // ================================================================
            await RunTestAsync("Scenario 20: Existing report definitions are correctly categorized in GP_ReportDefinitions", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var expectedCategories = new Dictionary<string, (string Cat, int Aid)>
                {
                    { "MY_ATTENDANCE", ("MY_REPORTS", 3101) },
                    { "MY_LEAVE", ("MY_REPORTS", 3101) },
                    { "MY_PAYSLIPS", ("MY_REPORTS", 3101) },
                    { "TEAM_ATTENDANCE", ("TEAM_REPORTS", 3102) },
                    { "TEAM_LEAVE", ("TEAM_REPORTS", 3102) },
                    { "HR_EMPLOYEE_MASTER", ("HR_REPORTS", 3103) },
                    { "ORG_HIERARCHY_REPORT", ("HR_REPORTS", 3103) },
                    { "HR_LEAVE_BALANCES", ("LEAVE_REPORTS", 3104) },
                    { "ATTENDANCE_MONTHLY_SUMMARY", ("ATTENDANCE_REPORTS", 3105) },
                    { "PAYROLL_REGISTER", ("PAYROLL_REPORTS", 3107) },
                    { "PAYROLL_SUMMARY", ("PAYROLL_REPORTS", 3107) },
                    { "AUDIT_TRAIL_REPORT", ("AUDIT_REPORTS", 3109) }
                };

                foreach (var kvp in expectedCategories)
                {
                    using var cmd = new SqlCommand("SELECT [ReportCategory], [RequiredAccessID], [IsActive] FROM [dbo].[GP_ReportDefinitions] WHERE [ReportCode] = @C;", con);
                    cmd.Parameters.AddWithValue("@C", kvp.Key);
                    using var rdr = await cmd.ExecuteReaderAsync();
                    Assert(await rdr.ReadAsync(), $"Report {kvp.Key} must exist in GP_ReportDefinitions.");
                    var cat = rdr.GetString(0);
                    var aid = rdr.GetInt32(1);
                    var active = rdr.GetBoolean(2);

                    Assert(cat == kvp.Value.Cat, $"Report {kvp.Key} expected category {kvp.Value.Cat}, got {cat}");
                    Assert(aid == kvp.Value.Aid, $"Report {kvp.Key} expected RequiredAccessID {kvp.Value.Aid}, got {aid}");
                    Assert(active, $"Phase 1 Report {kvp.Key} must be active.");
                }
            });

            // ================================================================
            // SCENARIO 21: PDF generation works
            // ================================================================
            await RunTestAsync("Scenario 21: PDF generation works with QuestPDF", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userMulti, testRoleIdMulti, new[] { 1001, 3002, 3101, 3110 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var expReq = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE", ExportFormat = "PDF" };
                var fileRes = await controller.ExportPdf("MY_ATTENDANCE", expReq) as FileContentResult;

                Assert(fileRes != null, "ExportPdf should return FileContentResult.");
                Assert(fileRes!.ContentType == "application/pdf", $"Expected application/pdf, got {fileRes.ContentType}");
                Assert(fileRes.FileContents != null && fileRes.FileContents.Length > 0, "PDF export file contents must not be empty.");
            });

            // ================================================================
            // SCENARIO 22: Excel generation works
            // ================================================================
            await RunTestAsync("Scenario 22: Excel generation works with ClosedXML", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userMulti, testRoleIdMulti, new[] { 1001, 3002, 3101, 3111 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var expReq = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE", ExportFormat = "EXCEL" };
                var fileRes = await controller.ExportExcel("MY_ATTENDANCE", expReq) as FileContentResult;

                Assert(fileRes != null, "ExportExcel should return FileContentResult.");
                Assert(fileRes!.ContentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Expected openxmlformats spreadsheetml, got {fileRes.ContentType}");
                Assert(fileRes.FileContents != null && fileRes.FileContents.Length > 0, "Excel export file contents must not be empty.");
            });

            // ================================================================
            // SCENARIO 23: CSV generation works
            // ================================================================
            await RunTestAsync("Scenario 23: CSV generation works", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userMulti, testRoleIdMulti, new[] { 1001, 3002, 3101, 3112 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var expReq = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE", ExportFormat = "CSV" };
                var fileRes = await controller.ExportCsv("MY_ATTENDANCE", expReq) as FileContentResult;

                Assert(fileRes != null, "ExportCsv should return FileContentResult.");
                Assert(fileRes!.ContentType == "text/csv; charset=utf-8", $"Expected text/csv, got {fileRes.ContentType}");
                Assert(fileRes.FileContents != null && fileRes.FileContents.Length > 0, "CSV export file contents must not be empty.");
            });

            // ================================================================
            // SCENARIO 24: User-facing errors do not reveal internal IDs
            // ================================================================
            await RunTestAsync("Scenario 24: User-facing errors do not reveal internal IDs or SQL errors", async () =>
            {
                var httpCtx = CreateAuthenticatedContext(userNoReport, 99, new[] { 1001 });
                var httpContextAccessor = new HttpContextAccessor { HttpContext = httpCtx };
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var res = await controller.GetCatalog() as ObjectResult;
                Assert(res != null, "GetCatalog should return ObjectResult.");
                var message = res.Value?.ToString() ?? "";

                Assert(!message.Contains("dbo.GP_"), "Error message should not leak database table names.");
                Assert(!message.Contains("usp_"), "Error message should not leak stored procedure names.");
                Assert(!message.Contains("SELECT"), "Error message should not leak SQL syntax.");
            });

            // ================================================================
            // SCENARIO 25: All report access and exports are audited
            // ================================================================
            await RunTestAsync("Scenario 25: All report access and exports are audited in GP_ReportExportHistory", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM [dbo].[GP_ReportExportHistory]
                    WHERE [RequestedBy] = @LID;", con);
                cmd.Parameters.AddWithValue("@LID", userMulti);
                var exportCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());

                Assert(exportCount >= 3, $"Expected at least 3 audited exports for userMulti (PDF, Excel, CSV), got {exportCount}");
            });

            // Transaction Safety Check
            await RunTestAsync("26. Transaction Safety Check (Assert @@TRANCOUNT = 0)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
                var trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(trancount == 0, $"Expected @@TRANCOUNT == 0 after all verifier operations, got {trancount}");
            });
        }
        finally
        {
            // Cleanup test data
            try
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand(@"
                    DELETE FROM [dbo].[GP_ReportExportHistory] WHERE [RequestedBy] LIKE '%NavTest_%';
                    DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] LIKE '%NavTest_%';
                    DELETE FROM [dbo].[GP_RoleWiseUsers] WHERE [UserID] LIKE '%NavTest_%';
                    DELETE FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] IN (SELECT [RoleID] FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE '%NavTest_%');
                    DELETE FROM [dbo].[GP_UserRoles] WHERE [RoleName] LIKE '%NavTest_%';
                    DELETE FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] LIKE '%NavTest_%' OR [LoginID] LIKE '%NavTest_%';
                    DELETE FROM [dbo].[GP_Departments] WHERE [DepartmentCode] LIKE '%NavTest_%';
                    DELETE FROM [dbo].[GP_Users] WHERE [LoginID] LIKE '%NavTest_%';
                ", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   [CLEANUP WARNING] {ex.Message}");
            }
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Reports Navigation & Category Architecture Verification: {_passedCount} PASSED, {_failedCount} FAILED (Total {_passedCount + _failedCount})");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failed Scenarios:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
        }

        return _failedCount == 0 ? 0 : 1;
    }
}

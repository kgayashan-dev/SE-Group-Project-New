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
/// Autonomous verifier suite for Enterprise Reports Authorization (Two-Level Model):
/// 1. User with no report access -> denied and menu hidden.
/// 2. User with only 3101 but no 3002 -> configuration detected as incomplete (portal required).
/// 3. User with 3002 but no category -> portal loads with no unauthorized reports.
/// 4. User with 3002 + 3101 -> own reports available.
/// 5. Self-service user cannot request another employee's data.
/// 6. User with 3002 + 3104 -> only authorized leave reports available.
/// 7. Team manager receives only reporting-hierarchy data.
/// 8. PDF export without 3110 -> denied.
/// 9. Excel export without 3111 -> denied.
/// 10. CSV export without 3112 -> denied.
/// 11. Sensitive payroll fields without 3113 -> masked or denied.
/// 12. Bank information without 3114 -> masked or denied.
/// 13. User-specific denial overrides the applicable grant according to established policy.
/// 14. Inactive role assignments grant nothing.
/// 15. Direct URL and direct API calls cannot bypass authorization.
/// </summary>
public static class ReportsAuthorizationVerifier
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
        Console.WriteLine("Starting Enterprise Reports Authorization Verification (15 Scenarios)");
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
        var correctionScriptPath = Path.GetFullPath(Path.Combine(scriptDir, "Reports_Authorization_Correction.sql"));

        // Dedicated unique test prefixes
        string pfx = "auth_test_" + Guid.NewGuid().ToString("N")[..6] + "_";
        string userNone = pfx + "none";
        string userOrphan = pfx + "orphan";
        string userPortalOnly = pfx + "portal";
        string userStd = pfx + "std";
        string userLeave = pfx + "leave";
        string userMgr = pfx + "mgr";
        string userDenied = pfx + "denied";
        string userInactRole = pfx + "inact";

        int testDeptId = 0;
        int testDesigId = 0;
        int testEmpMgrId = 0;
        int testEmpSubId = 0;
        int testRoleId = 888991;

        try
        {
            // ----------------------------------------------------------------
            // Step 0: Deploy Reports Authorization & Navigation Setup Scripts
            // ----------------------------------------------------------------
            await RunTestAsync("0. Deploy Reports_Authorization_Correction.sql and Reports_Navigation_Architecture_Setup.sql", async () =>
            {
                Assert(File.Exists(correctionScriptPath), $"Reports_Authorization_Correction.sql not found at {correctionScriptPath}");
                var script = await File.ReadAllTextAsync(correctionScriptPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);

                var navScriptPath = Path.GetFullPath(Path.Combine(scriptDir, "Reports_Navigation_Architecture_Setup.sql"));
                if (File.Exists(navScriptPath))
                {
                    var navScript = await File.ReadAllTextAsync(navScriptPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, navScript);
                }
            });

            // ----------------------------------------------------------------
            // Fixture Setup: Create Test Department, Employees, Users and Permissions
            // ----------------------------------------------------------------
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();

                // 1. Department
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Departments] ([DepartmentCode], [DepartmentName], [IsActive], [CreatedBy])
                    VALUES (@Code, 'Auth Test Department', 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@Code", pfx + "DPT");
                    testDeptId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 2. Designation
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Designations] ([DesignationCode], [DesignationName], [IsActive], [CreatedBy])
                    VALUES (@Code, 'Auth Test Specialist', 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@Code", pfx + "DSG");
                    testDesigId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 3. Manager Employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName], [Email],
                        [DepartmentID], [DesignationID], [EmploymentStatus], [IsActive], [CreatedBy], [UpdatedBy]
                    ) VALUES (
                        @EmpNum, @Login, 'AuthMgr', 'Test', 'Auth Manager', @Email,
                        @DeptID, @DesigID, 'Active', 1, 'Verifier', 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", pfx + "E_MGR");
                    cmd.Parameters.AddWithValue("@Login", userMgr);
                    cmd.Parameters.AddWithValue("@Email", userMgr + "@test.com");
                    cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                    cmd.Parameters.AddWithValue("@DesigID", testDesigId);
                    testEmpMgrId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 4. Subordinate Employee (Reports to Manager)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [LoginID], [FirstName], [LastName], [DisplayName], [Email],
                        [DepartmentID], [DesignationID], [ManagerEmployeeID], [EmploymentStatus], [IsActive], [CreatedBy], [UpdatedBy]
                    ) VALUES (
                        @EmpNum, @Login, 'AuthSub', 'Test', 'Auth Subordinate', @Email,
                        @DeptID, @DesigID, @ManagerID, 'Active', 1, 'Verifier', 'Verifier'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", pfx + "E_SUB");
                    cmd.Parameters.AddWithValue("@Login", userStd);
                    cmd.Parameters.AddWithValue("@Email", userStd + "@test.com");
                    cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                    cmd.Parameters.AddWithValue("@DesigID", testDesigId);
                    cmd.Parameters.AddWithValue("@ManagerID", testEmpMgrId);
                    testEmpSubId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 5. Test Users in GP_Users
                var testUsers = new[]
                {
                    (userNone, userNone + "@test.com"),
                    (userOrphan, userOrphan + "@test.com"),
                    (userPortalOnly, userPortalOnly + "@test.com"),
                    (userStd, userStd + "@test.com"),
                    (userLeave, userLeave + "@test.com"),
                    (userMgr, userMgr + "@test.com"),
                    (userDenied, userDenied + "@test.com"),
                    (userInactRole, userInactRole + "@test.com")
                };

                foreach (var (uName, uEmail) in testUsers)
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@Login, @Login, @Email, 'TEST_HASH', 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@Login", uName);
                    cmd.Parameters.AddWithValue("@Email", uEmail);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 6. Direct UserSpecificAccess Grants
                // userNone: No access
                // userOrphan: ONLY 3101 (orphan without 3002)
                using (var cmd = new SqlCommand("INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy]) VALUES (@L, 3101, 1, 'Verifier');", con))
                {
                    cmd.Parameters.AddWithValue("@L", userOrphan);
                    await cmd.ExecuteNonQueryAsync();
                }

                // userPortalOnly: ONLY 3002
                using (var cmd = new SqlCommand("INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy]) VALUES (@L, 3002, 1, 'Verifier');", con))
                {
                    cmd.Parameters.AddWithValue("@L", userPortalOnly);
                    await cmd.ExecuteNonQueryAsync();
                }

                // userStd: 3002 (Portal), 3101 (My Reports)
                foreach (var aid in new[] { 3002, 3101 })
                {
                    using var cmd = new SqlCommand("INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy]) VALUES (@L, @A, 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@L", userStd);
                    cmd.Parameters.AddWithValue("@A", aid);
                    await cmd.ExecuteNonQueryAsync();
                }

                // userLeave: 3002 (Portal), 3104 (Leave Reports)
                foreach (var aid in new[] { 3002, 3104 })
                {
                    using var cmd = new SqlCommand("INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy]) VALUES (@L, @A, 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@L", userLeave);
                    cmd.Parameters.AddWithValue("@A", aid);
                    await cmd.ExecuteNonQueryAsync();
                }

                // userMgr: 3002 (Portal), 3101 (My Reports), 3102 (Team Reports)
                foreach (var aid in new[] { 3002, 3101, 3102 })
                {
                    using var cmd = new SqlCommand("INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy]) VALUES (@L, @A, 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@L", userMgr);
                    cmd.Parameters.AddWithValue("@A", aid);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 7. Role & Inactive Role Fixtures
                // Create test role
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_UserRoles] ([RoleName], [IsActive], [CreatedBy]) VALUES (@RName, 1, 'Verifier');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@RName", "Auth Test Role " + pfx);
                    testRoleId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Grant 3002 and 3101 to test role
                foreach (var aid in new[] { 3002, 3101 })
                {
                    using var cmd = new SqlCommand("INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy]) VALUES (@R, @A, 1, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@R", testRoleId);
                    cmd.Parameters.AddWithValue("@A", aid);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Assign userDenied to role, BUT add user-specific denial for 3002 and 3101 (IsActive = 0)
                using (var cmd = new SqlCommand("INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy]) VALUES (@R, @U, 1, 'Verifier');", con))
                {
                    cmd.Parameters.AddWithValue("@R", testRoleId);
                    cmd.Parameters.AddWithValue("@U", userDenied);
                    await cmd.ExecuteNonQueryAsync();
                }
                foreach (var aid in new[] { 3002, 3101 })
                {
                    using var cmd = new SqlCommand("INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy]) VALUES (@U, @A, 0, 'Verifier');", con);
                    cmd.Parameters.AddWithValue("@U", userDenied);
                    cmd.Parameters.AddWithValue("@A", aid);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Assign userInactRole to role, BUT deactivate assignment (IsActive = 0)
                using (var cmd = new SqlCommand("INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy]) VALUES (@R, @U, 0, 'Verifier');", con))
                {
                    cmd.Parameters.AddWithValue("@R", testRoleId);
                    cmd.Parameters.AddWithValue("@U", userInactRole);
                    await cmd.ExecuteNonQueryAsync();
                }
            }

            // Services
            var dba = new DBAccess(configuration);
            var apiHelper = new APIHelper(dba);
            var catalogService = new ReportCatalogService(configuration, NullLogger<ReportCatalogService>.Instance);
            var scopeService = new ReportScopeService(configuration, NullLogger<ReportScopeService>.Instance);
            var execService = new ReportExecutionService(configuration, scopeService, NullLogger<ReportExecutionService>.Instance);
            var exportService = new ReportExportService(configuration, execService, NullLogger<ReportExportService>.Instance);

            // ================================================================
            // SCENARIO 1: User with no report access -> denied and menu hidden
            // ================================================================
            await RunTestAsync("Scenario 1: User with no report access -> denied and catalog empty", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userNone);
                Assert(catalog != null && catalog.Count == 0, $"Expected 0 catalog reports for user without report access, got {catalog?.Count}");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userNone);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "User with no report access must have IsAuthorized = false.");
            });

            // ================================================================
            // SCENARIO 2: User with only 3101 but no 3002 -> self-service reports accessible, enterprise blocked
            // ================================================================
            await RunTestAsync("Scenario 2: User with only 3101 but no 3002 -> self-service reports accessible, enterprise blocked", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userOrphan);
                Assert(catalog != null && catalog.Count >= 3, $"User with 3101 should receive self-service reports, got {catalog?.Count}");
                var codes = catalog.Select(c => c.ReportCode).ToList();
                Assert(codes.Contains("MY_ATTENDANCE"), "Self-service user should have MY_ATTENDANCE in catalog.");
                Assert(!codes.Contains("TEAM_ATTENDANCE"), "Self-service user without 3002 must NOT have TEAM_ATTENDANCE.");

                var def = await catalogService.GetDefinitionAsync("MY_ATTENDANCE", userOrphan);
                Assert(def != null, "User with 3101 should access self-service report definition.");

                var defEnterprise = await catalogService.GetDefinitionAsync("TEAM_ATTENDANCE", userOrphan);
                Assert(defEnterprise == null, "User with only 3101 (missing 3002) must not access enterprise report definition.");

                // Unlinked user cannot execute self report without linked employee profile
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userOrphan);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "User with no linked employee profile must have IsAuthorized = false.");
            });

            // ================================================================
            // SCENARIO 3: User with 3002 but no category -> portal loads with no unauthorized reports
            // ================================================================
            await RunTestAsync("Scenario 3: User with 3002 but no category -> portal allowed, zero unauthorized reports", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userPortalOnly);
                Assert(catalog != null && catalog.Count == 0, $"Expected 0 catalog reports for user with portal-only access, got {catalog?.Count}");

                // Controller endpoint: TryAuthenticate should succeed with 3002
                var httpContextAccessor = new HttpContextAccessor();
                var httpCtx = CreateAuthenticatedContext(userPortalOnly, 4, new[] { 3002 });
                httpContextAccessor.HttpContext = httpCtx;
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var res = await controller.GetCatalog() as ObjectResult;
                Assert(res != null && res.StatusCode == 200, "GetCatalog must return 200 OK for portal user.");
            });

            // ================================================================
            // SCENARIO 4: User with 3002 + 3101 -> own reports available
            // ================================================================
            await RunTestAsync("Scenario 4: User with 3002 + 3101 -> self-service reports available", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userStd);
                Assert(catalog != null && catalog.Count >= 3, $"Expected at least 3 self-service reports, got {catalog?.Count}");
                var codes = catalog.Select(c => c.ReportCode).ToList();
                Assert(codes.Contains("MY_ATTENDANCE"), "Catalog must contain MY_ATTENDANCE");
                Assert(codes.Contains("MY_LEAVE"), "Catalog must contain MY_LEAVE");
                Assert(codes.Contains("MY_PAYSLIPS"), "Catalog must contain MY_PAYSLIPS");

                // Unauthorized categories must NOT be in catalog
                Assert(!codes.Contains("TEAM_ATTENDANCE"), "Catalog must NOT contain TEAM_ATTENDANCE without 3102");
                Assert(!codes.Contains("HR_EMPLOYEE_MASTER"), "Catalog must NOT contain HR_EMPLOYEE_MASTER without 3103");
                Assert(!codes.Contains("PAYROLL_REGISTER"), "Catalog must NOT contain PAYROLL_REGISTER without 3107");
            });

            // ================================================================
            // SCENARIO 5: Self-service user cannot request another employee's data
            // ================================================================
            await RunTestAsync("Scenario 5: Self-service user cannot request another employee's data (Scope locked to SELF)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 5A: Scope escalation attempt (RequestedScope = 'ORGANIZATION') clamped to 'SELF'
                using (var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@LoginID", userStd);
                    cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                    cmd.Parameters.AddWithValue("@RequestedScope", "ORGANIZATION");

                    using var rdr = await cmd.ExecuteReaderAsync();
                    Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                    var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                    var resolvedScope = rdr.GetString(rdr.GetOrdinal("ResolvedScope"));
                    var resolvedEmpId = rdr.GetInt32(rdr.GetOrdinal("ResolvedEmployeeID"));

                    Assert(isAuth, "Self-service report should be authorized.");
                    Assert(resolvedScope == "SELF", $"Scope escalation must be clamped to SELF, got {resolvedScope}");
                    Assert(resolvedEmpId == testEmpSubId, $"ResolvedEmployeeID must strictly match logged-in employee {testEmpSubId}, got {resolvedEmpId}");
                }

                // 5B: Direct request for another employee's record under SELF scope is rejected
                using (var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@LoginID", userStd);
                    cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                    cmd.Parameters.AddWithValue("@RequestedEmployeeID", 999999);

                    using var rdr = await cmd.ExecuteReaderAsync();
                    Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                    var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                    Assert(!isAuth, "Self-service user requesting another employee's ID must be denied.");
                }
            });

            // ================================================================
            // SCENARIO 6: User with 3002 + 3104 -> only authorized leave reports available
            // ================================================================
            await RunTestAsync("Scenario 6: User with 3002 + 3104 -> only authorized leave reports available", async () =>
            {
                var catalog = await catalogService.GetCatalogAsync(userLeave);
                Assert(catalog != null && catalog.Count > 0, "Catalog should have leave reports.");
                var codes = catalog.Select(c => c.ReportCode).ToList();
                Assert(codes.Contains("HR_LEAVE_BALANCES"), "Catalog must contain HR_LEAVE_BALANCES");
                Assert(!codes.Contains("MY_ATTENDANCE"), "Catalog must NOT contain MY_ATTENDANCE without 3101");
                Assert(!codes.Contains("PAYROLL_REGISTER"), "Catalog must NOT contain PAYROLL_REGISTER without 3107");
            });

            // ================================================================
            // SCENARIO 7: Team manager receives only reporting-hierarchy data
            // ================================================================
            await RunTestAsync("Scenario 7: Team manager receives only reporting-hierarchy data", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userMgr);
                cmd.Parameters.AddWithValue("@ReportCode", "TEAM_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                var resolvedScope = rdr.GetString(rdr.GetOrdinal("ResolvedScope"));
                Assert(isAuth, "Team report must be authorized for manager.");
                Assert(resolvedScope == "DIRECT_REPORTS" || resolvedScope == "REPORTING_TREE",
                    $"Manager scope must be hierarchy-based, got {resolvedScope}");
            });

            // ================================================================
            // SCENARIO 8: PDF export without 3110 -> denied
            // ================================================================
            await RunTestAsync("Scenario 8: PDF export without 3110 -> 403 denied", async () =>
            {
                var httpContextAccessor = new HttpContextAccessor();
                // userStd has 3002, 3101 (NO 3110)
                var httpCtx = CreateAuthenticatedContext(userStd, 4, new[] { 3002, 3101 });
                httpContextAccessor.HttpContext = httpCtx;
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var req = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE", ExportFormat = "PDF" };
                var res = await controller.ExportPdf("MY_ATTENDANCE", req) as ObjectResult;
                Assert(res != null && res.StatusCode == 403, $"PDF export without 3110 must return 403, got {res?.StatusCode}");
            });

            // ================================================================
            // SCENARIO 9: Excel export without 3111 -> denied
            // ================================================================
            await RunTestAsync("Scenario 9: Excel export without 3111 -> 403 denied", async () =>
            {
                var httpContextAccessor = new HttpContextAccessor();
                // userStd has 3002, 3101 (NO 3111)
                var httpCtx = CreateAuthenticatedContext(userStd, 4, new[] { 3002, 3101 });
                httpContextAccessor.HttpContext = httpCtx;
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var req = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE", ExportFormat = "EXCEL" };
                var res = await controller.ExportExcel("MY_ATTENDANCE", req) as ObjectResult;
                Assert(res != null && res.StatusCode == 403, $"Excel export without 3111 must return 403, got {res?.StatusCode}");
            });

            // ================================================================
            // SCENARIO 10: CSV export without 3112 -> denied
            // ================================================================
            await RunTestAsync("Scenario 10: CSV export without 3112 -> 403 denied", async () =>
            {
                var httpContextAccessor = new HttpContextAccessor();
                // userStd has 3002, 3101 (NO 3112)
                var httpCtx = CreateAuthenticatedContext(userStd, 4, new[] { 3002, 3101 });
                httpContextAccessor.HttpContext = httpCtx;
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var req = new ReportExportRequestDTO { ReportCode = "MY_ATTENDANCE", ExportFormat = "CSV" };
                var res = await controller.ExportCsv("MY_ATTENDANCE", req) as ObjectResult;
                Assert(res != null && res.StatusCode == 403, $"CSV export without 3112 must return 403, got {res?.StatusCode}");
            });

            // ================================================================
            // SCENARIO 11: Sensitive payroll fields without 3113 -> masked or denied
            // ================================================================
            await RunTestAsync("Scenario 11: Sensitive payroll fields without 3113 -> CanViewSalaryData = false", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userStd);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var canViewSalary = rdr.GetBoolean(rdr.GetOrdinal("CanViewSalaryData"));
                Assert(!canViewSalary, "User without 3113 must have CanViewSalaryData = false.");
            });

            // ================================================================
            // SCENARIO 12: Bank information without 3114 -> masked or denied
            // ================================================================
            await RunTestAsync("Scenario 12: Bank information without 3114 -> CanViewBankData = false", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userStd);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var canViewBank = rdr.GetBoolean(rdr.GetOrdinal("CanViewBankData"));
                Assert(!canViewBank, "User without 3114 must have CanViewBankData = false.");
            });

            // ================================================================
            // SCENARIO 13: User-specific denial overrides the applicable grant
            // ================================================================
            await RunTestAsync("Scenario 13: User-specific denial override (IsActive = 0) revokes portal access", async () =>
            {
                // userDenied belongs to testRoleId which has 3002 & 3101, but user has GP_UserSpecificAccess (3002, IsActive = 0)
                var catalog = await catalogService.GetCatalogAsync(userDenied);
                Assert(catalog != null && catalog.Count == 0, $"Explicit user denial on 3002 must result in 0 catalog reports, got {catalog?.Count}");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userDenied);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "Explicit user denial must override role grant.");
            });

            // ================================================================
            // SCENARIO 14: Inactive role assignments grant nothing
            // ================================================================
            await RunTestAsync("Scenario 14: Inactive role assignments grant nothing", async () =>
            {
                // userInactRole belongs to testRoleId with IsActive = 0
                var catalog = await catalogService.GetCatalogAsync(userInactRole);
                Assert(catalog != null && catalog.Count == 0, $"Inactive role assignment must grant 0 reports, got {catalog?.Count}");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", userInactRole);
                cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ResolveReportDataScope should return record.");
                var isAuth = rdr.GetBoolean(rdr.GetOrdinal("IsAuthorized"));
                Assert(!isAuth, "Inactive role assignment must not grant report access.");
            });

            // ================================================================
            // SCENARIO 15: Direct URL and direct API calls cannot bypass authorization
            // ================================================================
            await RunTestAsync("Scenario 15: Direct API call without portal permission 3002 rejected with 403", async () =>
            {
                var httpContextAccessor = new HttpContextAccessor();
                // Context with NO portal access 3002 (only random access 1001)
                var httpCtx = CreateAuthenticatedContext(userNone, 4, new[] { 1001 });
                httpContextAccessor.HttpContext = httpCtx;
                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService, apiHelper, httpContextAccessor, NullLogger<EnterpriseReportsController>.Instance);

                var res = await controller.GetCatalog() as ObjectResult;
                Assert(res != null && res.StatusCode == 403, $"Direct call without 3002 must return 403, got {res?.StatusCode}");
            });

            // ----------------------------------------------------------------
            // Final Integrity Checks
            // ----------------------------------------------------------------
            await RunTestAsync("16. Transaction Safety Check (Assert @@TRANCOUNT = 0)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
                var tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Dangling transaction detected! @@TRANCOUNT = {tc}");
            });
        }
        finally
        {
            APIHelper.SetTestingMode(false);

            // Clean up dedicated test fixtures
            try
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cleanCmd = new SqlCommand(@"
                    DELETE FROM [dbo].[GP_ReportExportHistory] WHERE [RequestedBy] LIKE 'auth_test_%';
                    DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] LIKE 'auth_test_%';
                    DELETE FROM [dbo].[GP_RoleWiseUsers] WHERE [UserID] LIKE 'auth_test_%';
                    DELETE FROM [dbo].[GP_RoleWiseMenuAccess] WHERE [RoleID] = @TestRole;
                    DELETE FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = @TestRole;
                    DELETE FROM [dbo].[GP_UserRoles] WHERE [RoleID] = @TestRole;
                    DELETE FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] LIKE 'auth_test_%' OR [LoginID] LIKE 'auth_test_%';
                    DELETE FROM [dbo].[GP_Users] WHERE [LoginID] LIKE 'auth_test_%';
                    DELETE FROM [dbo].[GP_Designations] WHERE [DesignationCode] LIKE 'auth_test_%';
                    DELETE FROM [dbo].[GP_Departments] WHERE [DepartmentCode] LIKE 'auth_test_%';", con);
                cleanCmd.Parameters.AddWithValue("@TestRole", testRoleId);
                await cleanCmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Cleanup error: {ex.Message}");
            }
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Reports Authorization Verification Complete: {_passedCount} PASSED, {_failedCount} FAILED (Total {_passedCount + _failedCount})");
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

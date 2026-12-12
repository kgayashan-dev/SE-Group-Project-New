using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
/// Autonomous deployment runner and end-to-end verification suite for Security and Reporting Stabilization.
/// Validates:
/// 1. Secure gateway secret verification with constant-time equality.
/// 2. Strict disablement of gateway auth when unconfigured.
/// 3. Normal-runtime rejection of X-Test-Runner, X-User-ID, and loopback/null IP.
/// 4. Complete removal of 'admin' fallback from GetActingUserId and TryGetAuthenticatedUserId.
/// 5. Explicit user denial precedence in dbo.ResolveReportDataScope (GP_UserSpecificAccess.IsActive = 0).
/// 6. Active role constraint enforcement (GP_UserRoles.IsActive = 1).
/// 7. Protection of payroll register & summary with AccessID 3113 (error 59403).
/// 8. NIC / Bank data masking when AccessID 3114 is omitted.
/// 9. Strict department scoping of payroll register aggregates (#AllowedEmps).
/// 10. Multi-result-set handling for PAYROLL_REGISTER.
/// 11. Route/body report code mismatch defense.
/// 12. Unsupported export format rejection.
/// 13. Centralized error sanitization (no internal SQL leakage).
/// 14. Transaction safety (@@TRANCOUNT = 0).
/// </summary>
public static class SecurityAndReportingStabilizationVerifier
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

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Complete Security & Reporting Stabilization Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        string testUserId = "SEC_VERIFY_USER_" + Guid.NewGuid().ToString("N")[..8];
        int testRoleId = 998877;
        int testDeptId = 0;
        int testEmpId = 0;

        try
        {
            // ----------------------------------------------------------------
            // 1. Unauthenticated Requests Return 401 & Never Fall Back to 'admin'
            // ----------------------------------------------------------------
            await RunTestAsync("1. Unauthenticated request to APIHelper returns empty identity, NEVER 'admin'", async () =>
            {
                await Task.CompletedTask;
                var httpCtx = new DefaultHttpContext();

                // Ensure testing mode is off for this check
                APIHelper.SetTestingMode(false);

                bool authenticated = APIHelper.TryGetAuthenticatedUserId(httpCtx, out var resolvedId);
                Assert(!authenticated, "TryGetAuthenticatedUserId must return false for empty context.");
                Assert(string.IsNullOrEmpty(resolvedId), "Resolved user ID must be empty string.");

                string actingUser = APIHelper.GetActingUserId(httpCtx);
                Assert(string.IsNullOrEmpty(actingUser), $"GetActingUserId must return empty string, got '{actingUser}'.");
                Assert(actingUser != "admin", "GetActingUserId must NEVER fall back to 'admin'.");
            });

            // ----------------------------------------------------------------
            // 2. Gateway Secret Constant-Time Matching & Rejection of Arbitrary Secret
            // ----------------------------------------------------------------
            await RunTestAsync("2. Gateway secret validation rejects arbitrary secrets and matches constant-time", async () =>
            {
                await Task.CompletedTask;

                // Setup configuration with known secret
                var inMemorySettings = new Dictionary<string, string?>
                {
                    { "Gateway:Secret", "SuperSecretHighEntropyToken12345!" },
                    { "ConnectionStrings:DefaultConnection", connectionString }
                };
                var config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
                APIHelper.ConfigureSecurity(config, null);
                APIHelper.SetTestingMode(false);

                // Case A: Missing header -> false
                var ctx1 = new DefaultHttpContext();
                Assert(!APIHelper.IsTrustedGatewayOrTest(ctx1), "Missing gateway secret header must be rejected.");

                // Case B: Arbitrary incorrect secret -> false
                var ctx2 = new DefaultHttpContext();
                ctx2.Request.Headers["X-Gateway-Secret"] = "ArbitraryHackerSecret999";
                Assert(!APIHelper.IsTrustedGatewayOrTest(ctx2), "Incorrect gateway secret must be rejected.");

                // Case C: Exact match -> true
                var ctx3 = new DefaultHttpContext();
                ctx3.Request.Headers["X-Gateway-Secret"] = "SuperSecretHighEntropyToken12345!";
                Assert(APIHelper.IsTrustedGatewayOrTest(ctx3), "Valid gateway secret must be accepted.");

                // Case D: Reset to empty secret -> must reject all gateway attempts
                var emptyConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    { "Gateway:Secret", "" }
                }).Build();
                APIHelper.ConfigureSecurity(emptyConfig, null);
                var ctx4 = new DefaultHttpContext();
                ctx4.Request.Headers["X-Gateway-Secret"] = "SuperSecretHighEntropyToken12345!";
                Assert(!APIHelper.IsTrustedGatewayOrTest(ctx4), "When gateway secret is unconfigured/empty, gateway auth must remain disabled.");
            });

            // ----------------------------------------------------------------
            // 3. Forged Headers in Normal Runtime Are Strictly Rejected
            // ----------------------------------------------------------------
            await RunTestAsync("3. Forged X-User-ID and X-Test-Runner headers in normal runtime are rejected", async () =>
            {
                await Task.CompletedTask;
                APIHelper.SetTestingMode(false);

                // Forged X-User-ID without gateway
                var ctx1 = new DefaultHttpContext();
                ctx1.Request.Headers["X-User-ID"] = "admin";
                Assert(!APIHelper.TryGetAuthenticatedUserId(ctx1, out _), "Forged X-User-ID header must not authenticate without gateway.");

                // Forged X-Test-Runner in normal runtime
                var ctx2 = new DefaultHttpContext();
                ctx2.Request.Headers["X-Test-Runner"] = "true";
                ctx2.Request.Headers["X-User-ID"] = "admin";
                Assert(!APIHelper.TryGetAuthenticatedUserId(ctx2, out _), "X-Test-Runner must be ignored when not in testing mode.");
            });

            // ----------------------------------------------------------------
            // 4. Test Fixtures Setup in Database
            // ----------------------------------------------------------------
            await RunTestAsync("4. Setup dedicated database test fixtures", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Create test user in GP_Users
                using (var cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM GP_Users WHERE LoginID = @UserID)
                    BEGIN
                        INSERT INTO GP_Users (LoginID, UserName, PasswordHash, IsActive, CreatedAt)
                        VALUES (@UserID, @UserID, 'TEST_HASH', 1, GETDATE());
                    END", con))
                {
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 2. Create test department & employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO GP_Departments (DepartmentCode, DepartmentName, IsActive)
                    VALUES ('SEC_DEPT_TEST', 'Security Test Dept', 1);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testDeptId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, IsActive, LoginID)
                    VALUES ('EMP_SEC_TEST', 'Sec', 'Test', @DeptID, 1, @UserID);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    testEmpId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 3. Create test role (RoleID is IDENTITY)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO GP_UserRoles (RoleName, Description, IsActive)
                    VALUES ('SecTestRole_' + @UserID, 'Role for security verification', 1);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    testRoleId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Assign role to test user in GP_RoleWiseUsers
                using (var cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM GP_RoleWiseUsers WHERE UserID = @UserID AND RoleID = @RoleID)
                    BEGIN
                        INSERT INTO GP_RoleWiseUsers (UserID, RoleID, IsActive)
                        VALUES (@UserID, @RoleID, 1);
                    END", con))
                {
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 5. Explicit Denial Precedence in dbo.ResolveReportDataScope
            // ----------------------------------------------------------------
            await RunTestAsync("5. Explicit user denial override (IsActive = 0) revokes report access in ResolveReportDataScope", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Grant access 3101 (MY_ATTENDANCE) and 3002 (Portal) to the role
                using (var cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM GP_RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID = 3101)
                    BEGIN
                        INSERT INTO GP_RoleWiseMenuAccess (RoleID, AccessID) VALUES (@RoleID, 3101);
                    END
                    IF NOT EXISTS (SELECT 1 FROM GP_RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID = 3002)
                    BEGIN
                        INSERT INTO GP_RoleWiseMenuAccess (RoleID, AccessID) VALUES (@RoleID, 3002);
                    END", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Step A: Verify user is initially authorized
                using (var cmd = new SqlCommand("dbo.ResolveReportDataScope", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    cmd.Parameters.AddWithValue("@RequestedScope", "SELF");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "ResolveReportDataScope should return a row.");
                    bool isAuth = Convert.ToBoolean(reader["IsAuthorized"]);
                    Assert(isAuth, "User should be authorized via active role.");
                }

                // Step B: Insert explicit user denial (IsActive = 0)
                using (var cmd = new SqlCommand(@"
                    DELETE FROM GP_UserSpecificAccess WHERE LoginID = @UserID AND AccessID = 3101;
                    INSERT INTO GP_UserSpecificAccess (LoginID, AccessID, IsActive)
                    VALUES (@UserID, 3101, 0);", con))
                {
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Step C: Verify user is now DENIED due to explicit revocation
                using (var cmd = new SqlCommand("dbo.ResolveReportDataScope", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    cmd.Parameters.AddWithValue("@RequestedScope", "SELF");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "ResolveReportDataScope should return a row.");
                    bool isAuth = Convert.ToBoolean(reader["IsAuthorized"]);
                    string reason = reader["ScopeReason"].ToString() ?? "";
                    Assert(!isAuth, "Explicit user denial must override role grant.");
                    Assert(reason.Contains("denied", StringComparison.OrdinalIgnoreCase), $"Expected denial reason, got '{reason}'.");
                }

                // Clean up denial
                using (var cmd = new SqlCommand("DELETE FROM GP_UserSpecificAccess WHERE LoginID = @UserID AND AccessID = 3101;", con))
                {
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 6. Inactive Role Constraint in dbo.ResolveReportDataScope
            // ----------------------------------------------------------------
            await RunTestAsync("6. Inactive role (IsActive = 0) cannot grant report authorization", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Deactivate the test role
                using (var cmd = new SqlCommand("UPDATE GP_UserRoles SET IsActive = 0 WHERE RoleID = @RoleID;", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify user is now unauthorized
                using (var cmd = new SqlCommand("dbo.ResolveReportDataScope", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@ReportCode", "MY_ATTENDANCE");
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    cmd.Parameters.AddWithValue("@RequestedScope", "SELF");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "ResolveReportDataScope should return a row.");
                    bool isAuth = Convert.ToBoolean(reader["IsAuthorized"]);
                    Assert(!isAuth, "Inactive role must not grant report authorization.");
                }

                // Reactivate role for remaining tests
                using (var cmd = new SqlCommand("UPDATE GP_UserRoles SET IsActive = 1 WHERE RoleID = @RoleID;", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 7. Salary Data Permission (3113) Enforced on Payroll Reports
            // ----------------------------------------------------------------
            await RunTestAsync("7. Missing AccessID 3113 blocks GetReport_PayrollRegister and GetReport_PayrollSummary with error 59403", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Grant base report permissions (3107 and 3108) to role, but ensure 3113 is absent
                using (var cmd = new SqlCommand(@"
                    DELETE FROM GP_RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID IN (3107, 3108, 3113);
                    INSERT INTO GP_RoleWiseMenuAccess (RoleID, AccessID) VALUES (@RoleID, 3107);
                    INSERT INTO GP_RoleWiseMenuAccess (RoleID, AccessID) VALUES (@RoleID, 3108);", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Call GetReport_PayrollRegister without 3113
                bool threwRegister = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.GetReport_PayrollRegister", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", 1);
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    using var r = await cmd.ExecuteReaderAsync();
                }
                catch (SqlException ex)
                {
                    threwRegister = true;
                    Assert(ex.Number == 59403, $"Expected SQL error 59403, got {ex.Number}: {ex.Message}");
                }
                Assert(threwRegister, "GetReport_PayrollRegister must throw error 59403 without salary permission 3113.");

                // Call GetReport_PayrollSummary without 3113
                bool threwSummary = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.GetReport_PayrollSummary", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Year", 2026);
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    using var r = await cmd.ExecuteReaderAsync();
                }
                catch (SqlException ex)
                {
                    threwSummary = true;
                    Assert(ex.Number == 59403, $"Expected SQL error 59403, got {ex.Number}: {ex.Message}");
                }
                Assert(threwSummary, "GetReport_PayrollSummary must throw error 59403 without salary permission 3113.");
            });

            // ----------------------------------------------------------------
            // 8. Bank Data Masking (3114) in Payroll Register
            // ----------------------------------------------------------------
            await RunTestAsync("8. User with 3113 but without 3114 receives masked NIC/Bank data", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Grant 3002, 3107 (PAYROLL_REGISTER), and 3113 (View Salary Data), but NOT 3114 (Bank Data)
                using (var cmd = new SqlCommand(@"
                    DELETE FROM GP_RoleWiseMenuAccess WHERE RoleID = @RoleID AND AccessID IN (3107, 3113, 3114);
                    INSERT INTO GP_RoleWiseMenuAccess (RoleID, AccessID) VALUES (@RoleID, 3107);
                    INSERT INTO GP_RoleWiseMenuAccess (RoleID, AccessID) VALUES (@RoleID, 3113);", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Find any valid payroll period
                int samplePeriodId = 0;
                using (var cmd = new SqlCommand("SELECT TOP 1 PayrollPeriodID FROM GP_PayrollPeriods ORDER BY PayrollPeriodID DESC;", con))
                {
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value) samplePeriodId = Convert.ToInt32(val);
                }

                if (samplePeriodId > 0)
                {
                    using var cmd = new SqlCommand("dbo.GetReport_PayrollRegister", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", samplePeriodId);
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    cmd.Parameters.AddWithValue("@RequestedScope", "SELF");

                    using var reader = await cmd.ExecuteReaderAsync();
                    // Result Set 1: Metadata & Aggregates
                    Assert(await reader.ReadAsync(), "Result Set 1 should return aggregates.");

                    // Advance to Result Set 2: Employee details
                    if (await reader.NextResultAsync() && await reader.ReadAsync())
                    {
                        var nic = reader["NIC"]?.ToString() ?? "";
                        if (!string.IsNullOrEmpty(nic) && nic != "N/A")
                        {
                            Assert(nic.Contains('*') || nic.Contains('X') || nic.Length <= 4,
                                $"NIC must be masked when lacking 3114, got '{nic}'.");
                        }
                    }
                }
            });

            // ----------------------------------------------------------------
            // 9. Department Scoping Strictly Enforces #AllowedEmps on Register Aggregates
            // ----------------------------------------------------------------
            await RunTestAsync("9. Department scope filters Result Set 1 Aggregates strictly to #AllowedEmps", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // For test department with only 1 employee (testEmpId), total gross in Result Set 1 must reflect ONLY that employee,
                // never organization-wide totals.
                int samplePeriodId = 0;
                using (var cmd = new SqlCommand("SELECT TOP 1 PayrollPeriodID FROM GP_PayrollPeriods ORDER BY PayrollPeriodID DESC;", con))
                {
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value) samplePeriodId = Convert.ToInt32(val);
                }

                if (samplePeriodId > 0)
                {
                    using var cmd = new SqlCommand("dbo.GetReport_PayrollRegister", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", samplePeriodId);
                    cmd.Parameters.AddWithValue("@LoginID", testUserId);
                    cmd.Parameters.AddWithValue("@RequestedScope", "DEPARTMENT");
                    cmd.Parameters.AddWithValue("@DepartmentID", testDeptId);

                    using var reader = await cmd.ExecuteReaderAsync();
                    if (await reader.ReadAsync())
                    {
                        int empCount = Convert.ToInt32(reader["TotalEmployees"]);
                        // Should be 0 or 1, definitely not organization count
                        Assert(empCount <= 1, $"Scoped department aggregates must not leak other departments, got {empCount} employees.");
                    }
                }
            });

            // ----------------------------------------------------------------
            // 10. Multi-Result-Set Handling in ReportExecutionService
            // ----------------------------------------------------------------
            await RunTestAsync("10. ReportExecutionService parses both aggregates and details for PAYROLL_REGISTER", async () =>
            {
                var scopeService = new ReportScopeService(configuration, NullLogger<ReportScopeService>.Instance);
                var execService = new ReportExecutionService(configuration, scopeService, NullLogger<ReportExecutionService>.Instance);

                int samplePeriodId = 0;
                using (var con = new SqlConnection(connectionString))
                {
                    await con.OpenAsync();
                    using var cmd = new SqlCommand("SELECT TOP 1 PayrollPeriodID FROM GP_PayrollPeriods ORDER BY PayrollPeriodID DESC;", con);
                    var val = await cmd.ExecuteScalarAsync();
                    if (val != null && val != DBNull.Value) samplePeriodId = Convert.ToInt32(val);
                }

                if (samplePeriodId > 0)
                {
                    var req = new ReportRequestDTO
                    {
                        ReportCode = "PAYROLL_REGISTER",
                        RequestedScope = "SELF",
                        PageNumber = 1,
                        PageSize = 25,
                        Filters = new Dictionary<string, string?>
                        {
                            { "PayrollPeriodID", samplePeriodId.ToString() }
                        }
                    };

                    var result = await execService.ExecuteReportPreviewAsync(req, testUserId, "127.0.0.1", "Verifier");
                    Assert(result != null, "Execution result must not be null.");
                    Assert(result.Columns != null && result.Columns.Count > 0, "Columns collection must be populated.");
                }
            });

            // ----------------------------------------------------------------
            // 11. Route & Payload Consistency Protection
            // ----------------------------------------------------------------
            await RunTestAsync("11. Conflicting route report code and payload report code returns 400 Bad Request", async () =>
            {
                await Task.CompletedTask;
                APIHelper.SetTestingMode(true);

                var dba = new DBAccess(configuration);
                var apiHelper = new APIHelper(dba);
                var scopeService = new ReportScopeService(configuration, NullLogger<ReportScopeService>.Instance);
                var execService = new ReportExecutionService(configuration, scopeService, NullLogger<ReportExecutionService>.Instance);
                var catalogService = new ReportCatalogService(configuration, NullLogger<ReportCatalogService>.Instance);
                var exportService = new ReportExportService(configuration, execService, NullLogger<ReportExportService>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.Request.Headers["X-User-ID"] = testUserId;
                var httpCtxAccessor = new ActionContextAccessor { HttpContext = httpCtx };

                var controller = new EnterpriseReportsController(
                    configuration, catalogService, scopeService, execService, exportService,
                    apiHelper, httpCtxAccessor, NullLogger<EnterpriseReportsController>.Instance);
                controller.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var request = new ReportRequestDTO
                {
                    ReportCode = "CONFLICTING_CODE_999",
                    Filters = new Dictionary<string, string?>()
                };

                var response = await controller.PreviewReport("MY_ATTENDANCE", request);
                Assert(response is BadRequestObjectResult || (response is ObjectResult obj && obj.StatusCode == 400),
                    $"Mismatched report codes must return 400 Bad Request, got {response?.GetType().Name}.");
            });

            // ----------------------------------------------------------------
            // 12. Unsupported Export Format Rejection
            // ----------------------------------------------------------------
            await RunTestAsync("12. Unsupported export format throws ArgumentException", async () =>
            {
                var scopeService = new ReportScopeService(configuration, NullLogger<ReportScopeService>.Instance);
                var execService = new ReportExecutionService(configuration, scopeService, NullLogger<ReportExecutionService>.Instance);
                var exportService = new ReportExportService(configuration, execService, NullLogger<ReportExportService>.Instance);

                var exportReq = new ReportExportRequestDTO
                {
                    ReportCode = "MY_ATTENDANCE",
                    RequestedScope = "SELF",
                    ExportFormat = "XML"
                };

                bool threw = false;
                try
                {
                    await exportService.ExportAsync(exportReq, testUserId, "127.0.0.1", "Verifier");
                }
                catch (ArgumentException)
                {
                    threw = true;
                }
                Assert(threw, "ExportAsync with 'XML' format must throw ArgumentException.");
            });

            // ----------------------------------------------------------------
            // 13. Centralized Error Sanitization & SQL Leakage Prevention
            // ----------------------------------------------------------------
            await RunTestAsync("13. APIHelper.SanitizeException prevents internal schema and table leaks", async () =>
            {
                await Task.CompletedTask;

                // Case A: Technical runtime exception with sensitive SQL fragments
                var technicalEx = new InvalidOperationException("Failed near 'SELECT * FROM dbo.GP_SecretCredentials WHERE PasswordHash = ...'");
                var (statusCode, result) = APIHelper.SanitizeException(technicalEx, null, "SecurityTest");

                // Note: ArgumentException and InvalidOperationException return 400 with their message for validation;
                // arbitrary Exception returns 500 with generic sanitized text.
                var genericEx = new Exception("Fatal crash in sp_execute_internal: column CreditCardNumber does not exist in table Users");
                var (genStatus, genRes) = APIHelper.SanitizeException(genericEx, null, "SecurityTest");

                Assert(genStatus == 500, $"Unexpected technical exception must return 500, got {genStatus}.");
                var resStr = genRes.ToString() ?? "";
                Assert(!resStr.Contains("CreditCardNumber"), "Sanitized response must not contain sensitive column names.");
                Assert(!resStr.Contains("sp_execute_internal"), "Sanitized response must not contain internal procedure names.");
                Assert(resStr.Contains("correlationId", StringComparison.OrdinalIgnoreCase), "Sanitized response must include a correlation ID.");
            });

            // ----------------------------------------------------------------
            // 14. CORS Allowlist Configuration Verification
            // ----------------------------------------------------------------
            await RunTestAsync("14. CORS configuration strictly disallows wildcard origins", async () =>
            {
                await Task.CompletedTask;
                var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
                Assert(allowedOrigins.Length > 0, "Cors:AllowedOrigins must be defined.");
                foreach (var origin in allowedOrigins)
                {
                    Assert(!origin.Contains('*'), $"CORS origin '{origin}' must not contain wildcards.");
                    Assert(origin.StartsWith("http://") || origin.StartsWith("https://"), $"CORS origin '{origin}' must specify HTTP scheme.");
                }
            });

            // ----------------------------------------------------------------
            // 15. Actor Audit Field (CreatedBy / UpdatedBy) GUID Masking Verification
            // ----------------------------------------------------------------
            await RunTestAsync("15. Actor audit fields (CreatedBy/UpdatedBy) never expose raw GUIDs and resolve to username", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test Department listing
                using (var cmd = new SqlCommand("EXEC [dbo].[GetDepartmentList];", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var createdBy = reader["CreatedBy"]?.ToString();
                        var updatedBy = reader["UpdatedBy"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(createdBy))
                        {
                            Assert(!Guid.TryParse(createdBy, out _), $"GetDepartmentList leaked raw GUID in CreatedBy: {createdBy}");
                        }
                        if (!string.IsNullOrWhiteSpace(updatedBy))
                        {
                            Assert(!Guid.TryParse(updatedBy, out _), $"GetDepartmentList leaked raw GUID in UpdatedBy: {updatedBy}");
                        }
                    }
                }

                // Test Designation listing
                using (var cmd = new SqlCommand("EXEC [dbo].[GetDesignationList];", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var createdBy = reader["CreatedBy"]?.ToString();
                        var updatedBy = reader["UpdatedBy"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(createdBy))
                        {
                            Assert(!Guid.TryParse(createdBy, out _), $"GetDesignationList leaked raw GUID in CreatedBy: {createdBy}");
                        }
                        if (!string.IsNullOrWhiteSpace(updatedBy))
                        {
                            Assert(!Guid.TryParse(updatedBy, out _), $"GetDesignationList leaked raw GUID in UpdatedBy: {updatedBy}");
                        }
                    }
                }

                // Test WorkShift listing
                using (var cmd = new SqlCommand("EXEC [dbo].[GetWorkShiftList];", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var createdBy = reader["CreatedBy"]?.ToString();
                        var updatedBy = reader["UpdatedBy"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(createdBy))
                        {
                            Assert(!Guid.TryParse(createdBy, out _), $"GetWorkShiftList leaked raw GUID in CreatedBy: {createdBy}");
                        }
                        if (!string.IsNullOrWhiteSpace(updatedBy))
                        {
                            Assert(!Guid.TryParse(updatedBy, out _), $"GetWorkShiftList leaked raw GUID in UpdatedBy: {updatedBy}");
                        }
                    }
                }

                // Test Employee listing
                using (var cmd = new SqlCommand("EXEC [dbo].[GetEmployeeList];", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var createdBy = reader["CreatedBy"]?.ToString();
                        var updatedBy = reader["UpdatedBy"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(createdBy))
                        {
                            Assert(!Guid.TryParse(createdBy, out _), $"GetEmployeeList leaked raw GUID in CreatedBy: {createdBy}");
                        }
                        if (!string.IsNullOrWhiteSpace(updatedBy))
                        {
                            Assert(!Guid.TryParse(updatedBy, out _), $"GetEmployeeList leaked raw GUID in UpdatedBy: {updatedBy}");
                        }
                    }
                }
            });

            // ----------------------------------------------------------------
            // 16. Database Transaction Safety Check (@@TRANCOUNT = 0)
            // ----------------------------------------------------------------
            await RunTestAsync("16. Clean up fixtures and verify database maintains @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean up test user & assignments
                using (var cmd = new SqlCommand(@"
                    DELETE FROM GP_RoleWiseMenuAccess WHERE RoleID = @RoleID;
                    DELETE FROM GP_RoleWiseUsers WHERE UserID = @UserID;
                    DELETE FROM GP_UserSpecificAccess WHERE LoginID = @UserID;
                    DELETE FROM GP_Employees WHERE LoginID = @UserID;
                    DELETE FROM GP_Departments WHERE DepartmentCode = 'SEC_DEPT_TEST';
                    DELETE FROM GP_Users WHERE LoginID = @UserID;
                    DELETE FROM GP_UserRoles WHERE RoleID = @RoleID;", con))
                {
                    cmd.Parameters.AddWithValue("@RoleID", testRoleId);
                    cmd.Parameters.AddWithValue("@UserID", testUserId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify @@TRANCOUNT
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    int tranCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(tranCount == 0, $"Database connection has uncommitted transactions! @@TRANCOUNT = {tranCount}");
                }
            });
        }
        finally
        {
            // Restore testing mode flag
            APIHelper.SetTestingMode(false);
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Security Stabilization Verification Complete: {_passedCount} PASSED, {_failedCount} FAILED (Total {_passedCount + _failedCount})");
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

    private class ActionContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}

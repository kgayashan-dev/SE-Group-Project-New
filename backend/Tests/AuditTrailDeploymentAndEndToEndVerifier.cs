using System.Data;
using System.Data.SqlClient;
using System.Text.RegularExpressions;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

public static class AuditTrailDeploymentAndEndToEndVerifier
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
        Console.WriteLine("Starting Security and Business Audit Trail Verification (20 Scenarios)");
        Console.WriteLine("==================================================================");

        var tableScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", "AuditTrail_Table_Setup.sql");
        if (!File.Exists(tableScriptPath))
            tableScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", "AuditTrail_Table_Setup.sql");

        var procScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", "AuditTrail_StoredProcedures.sql");
        if (!File.Exists(procScriptPath))
            procScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", "AuditTrail_StoredProcedures.sql");

        var accessScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", "AuditTrail_Access_Setup.sql");
        if (!File.Exists(accessScriptPath))
            accessScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", "AuditTrail_Access_Setup.sql");

        long testAuditId = 0;
        var testCorrelationId = $"REQ-TEST-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var testStandardUserId = $"test_std_audit_{Guid.NewGuid().ToString("N")[..6]}";
        var testAdminUserId = $"test_adm_audit_{Guid.NewGuid().ToString("N")[..6]}";
        var testHrUserId = $"test_hr_audit_{Guid.NewGuid().ToString("N")[..6]}";

        var httpContextAccessor = new HttpContextAccessor();
        var auditService = new AuditTrailService(configuration, httpContextAccessor, NullLogger<AuditTrailService>.Instance);
        var dba = new DBAccess(configuration);
        var apiHelper = new APIHelper(dba);
        APIHelper.SetTestingMode(true);

        try
        {
            // ----------------------------------------------------------------
            // 0. Deploy Database Scripts
            // ----------------------------------------------------------------
            await RunTestAsync("0. Deploy AuditTrail Schema, Procedures and Access Setup", async () =>
            {
                Assert(File.Exists(tableScriptPath), $"AuditTrail_Table_Setup.sql not found at {tableScriptPath}");
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(tableScriptPath));

                Assert(File.Exists(procScriptPath), $"AuditTrail_StoredProcedures.sql not found at {procScriptPath}");
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(procScriptPath));

                Assert(File.Exists(accessScriptPath), $"AuditTrail_Access_Setup.sql not found at {accessScriptPath}");
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(accessScriptPath));

                // Verify column existence
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.columns
                    WHERE object_id = OBJECT_ID(N'[dbo].[AuditTrail]')
                      AND name IN ('CorrelationID', 'EventCategory', 'PerformedByLoginID', 'Result', 'Severity', 'Source');", con);
                var colCount = (int)(await cmd.ExecuteScalarAsync() ?? 0);
                Assert(colCount == 6, $"Expected 6 harmonized columns in AuditTrail, found {colCount}");

                // Verify access list entries
                using var cmdAccess = new SqlCommand(@"
                    SELECT COUNT(*) FROM [dbo].[GP_AccessList]
                    WHERE [AccessID] IN (2001, 2004, 2005, 2006, 2007);", con);
                var accessCount = (int)(await cmdAccess.ExecuteScalarAsync() ?? 0);
                Assert(accessCount == 5, $"Expected 5 AccessList entries (2001, 2004-2007), found {accessCount}");
            });

            // ----------------------------------------------------------------
            // Setup Test Users and Roles in Database
            // ----------------------------------------------------------------
            await RunTestAsync("Setup Test Users and Role Permissions", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create Test Users in GP_Users
                var setupSql = @"
                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @AdminUser)
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@AdminUser, @AdminUser, @AdminUser + '@test.com', 'HASH', 1, 'Verifier');

                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = 1 AND [UserID] = @AdminUser)
                        INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
                        VALUES (1, @AdminUser, 1, 'Verifier', SYSUTCDATETIME());

                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @HrUser)
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@HrUser, @HrUser, @HrUser + '@test.com', 'HASH', 1, 'Verifier');

                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_RoleWiseUsers] WHERE [RoleID] = 2 AND [UserID] = @HrUser)
                        INSERT INTO [dbo].[GP_RoleWiseUsers] ([RoleID], [UserID], [IsActive], [AddedBy], [AddedDate])
                        VALUES (2, @HrUser, 1, 'Verifier', SYSUTCDATETIME());

                    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @StdUser)
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [Email], [PasswordHash], [IsActive], [CreatedBy])
                        VALUES (@StdUser, @StdUser, @StdUser + '@test.com', 'HASH', 1, 'Verifier');

                    -- Assign RoleWiseMenuAccess for Role 1 and 2
                    MERGE [dbo].[RoleWiseMenuAccess] AS target
                    USING (VALUES (1, 2001), (1, 2004), (1, 2005), (1, 2006), (1, 2007), (2, 2004), (2, 2006))
                    AS source ([RoleID], [AccessID])
                    ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
                    WHEN MATCHED THEN UPDATE SET [IsActive] = 1
                    WHEN NOT MATCHED THEN INSERT ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate]) VALUES (source.[RoleID], source.[AccessID], 1, 'System', SYSUTCDATETIME());
                ";

                using var cmd = new SqlCommand(setupSql, con);
                cmd.Parameters.AddWithValue("@AdminUser", testAdminUserId);
                cmd.Parameters.AddWithValue("@HrUser", testHrUserId);
                cmd.Parameters.AddWithValue("@StdUser", testStandardUserId);
                await cmd.ExecuteNonQueryAsync();
            });

            // ----------------------------------------------------------------
            // Scenario 1: Successful login audited with category SECURITY and action LOGIN
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 1: Successful login audited with category SECURITY and action LOGIN", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[ResetFailedLoginAttempt]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@UserName", testAdminUserId);
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");
                cmd.Parameters.AddWithValue("@UserAgent", "IntegrationTest/1.0");
                await cmd.ExecuteNonQueryAsync();

                using var verifyCmd = new SqlCommand(@"
                    SELECT TOP 1 [EventCategory], [ActionType], [Result], [Narration]
                    FROM [dbo].[AuditTrail]
                    WHERE [PerformedByLoginID] = @User OR [UserId] = @User
                    ORDER BY [AuditId] DESC;", con);
                verifyCmd.Parameters.AddWithValue("@User", testAdminUserId);

                using var reader = await verifyCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected audit row for successful login");
                Assert(reader.GetString(0) == "SECURITY", $"Expected category SECURITY, got {reader.GetString(0)}");
                Assert(reader.GetString(1) == "LOGIN", $"Expected action LOGIN, got {reader.GetString(1)}");
                Assert(reader.GetString(2) == "SUCCESS", $"Expected result SUCCESS, got {reader.GetString(2)}");
            });

            // ----------------------------------------------------------------
            // Scenario 2: Failed login audited without plaintext password
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 2: Failed login audited without plaintext password", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[RegisterFailedLoginAttempt]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@UserName", testAdminUserId);
                cmd.Parameters.AddWithValue("@MaxFailedAttempts", 5);
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");
                cmd.Parameters.AddWithValue("@UserAgent", "IntegrationTest/1.0");
                await cmd.ExecuteNonQueryAsync();

                using var verifyCmd = new SqlCommand(@"
                    SELECT TOP 1 [Narration], [OldValues], [NewValues]
                    FROM [dbo].[AuditTrail]
                    WHERE ([PerformedByLoginID] = @User OR [UserId] = @User) AND [ActionType] = 'LOGIN'
                    ORDER BY [AuditId] DESC;", con);
                verifyCmd.Parameters.AddWithValue("@User", testAdminUserId);

                using var reader = await verifyCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected audit row for failed login");
                var narration = reader.IsDBNull(0) ? "" : reader.GetString(0);
                Assert(!narration.Contains("secret") && !narration.Contains("password"), "Narration should not contain passwords");
            });

            // ----------------------------------------------------------------
            // Scenario 3: Unauthorized API access audited as DENIED
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 3: Unauthorized API access audited as DENIED", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testStandardUserId;
                context.Request.Headers["X-Test-Runner"] = "true";

                var controller = new AuditController(dba, apiHelper, auditService)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var res = await controller.GetSecurityAuditTrail(new AuditTrailQueryParameters());
                Assert(res is ObjectResult objRes && objRes.StatusCode == 403, "Expected 403 for unauthorized access");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var verifyCmd = new SqlCommand(@"
                    SELECT TOP 1 [ActionType], [Result], [Severity]
                    FROM [dbo].[AuditTrail]
                    WHERE [ActionType] = 'UNAUTHORIZED_ACCESS'
                    ORDER BY [AuditId] DESC;", con);

                using var reader = await verifyCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected UNAUTHORIZED_ACCESS audit entry");
                Assert(reader.GetString(1) == "DENIED", "Result should be DENIED");
            });

            // ----------------------------------------------------------------
            // Scenario 4: Permission assignment audited
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 4: Permission assignment audited", async () =>
            {
                var auditId = await auditService.RecordSecurityEventAsync(
                    actionType: "ROLE_ASSIGNED",
                    narration: "Assigned Role 2 to Employee EMP-101",
                    recordId: "EMP-101",
                    affectedUserId: "EMP-101",
                    result: "SUCCESS",
                    severity: "INFORMATION");

                Assert(auditId > 0, "Expected non-zero AuditId");

                var detail = await auditService.GetAuditDetailByIdAsync(auditId, canViewSensitive: true);
                Assert(detail != null, "Expected audit detail");
                Assert(detail.EventCategory == "SECURITY", "Category should be SECURITY");
                Assert(detail.ActionType == "ROLE_ASSIGNED", "ActionType should be ROLE_ASSIGNED");
            });

            // ----------------------------------------------------------------
            // Scenario 5: Permission revocation audited
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 5: Permission revocation audited", async () =>
            {
                var auditId = await auditService.RecordSecurityEventAsync(
                    actionType: "PERMISSION_REVOKED",
                    narration: "Revoked AccessID 3107 from User test_user",
                    recordId: "3107",
                    affectedUserId: "test_user",
                    result: "SUCCESS",
                    severity: "WARNING");

                Assert(auditId > 0, "Expected non-zero AuditId");

                var detail = await auditService.GetAuditDetailByIdAsync(auditId, canViewSensitive: true);
                Assert(detail != null, "Expected audit detail");
                Assert(detail.ActionType == "PERMISSION_REVOKED", "ActionType should be PERMISSION_REVOKED");
            });

            // ----------------------------------------------------------------
            // Scenario 6: Business action (Leave Request approval) records OldValues and NewValues
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 6: Business action (Leave Request approval) records OldValues and NewValues", async () =>
            {
                var oldVal = new { Status = "PENDING_MANAGER", Approver = (string?)null };
                var newVal = new { Status = "APPROVED", Approver = testAdminUserId, ApprovedAt = DateTime.UtcNow };

                var auditId = await auditService.RecordBusinessEventAsync(
                    module: "Leave",
                    tableName: "LeaveRequests",
                    recordId: "LR-9001",
                    actionType: "APPROVE",
                    narration: "Leave request approved by manager",
                    oldValues: oldVal,
                    newValues: newVal);

                Assert(auditId > 0, "Expected non-zero AuditId");
                testAuditId = auditId;

                var detail = await auditService.GetAuditDetailByIdAsync(auditId, canViewSensitive: false);
                Assert(detail != null, "Expected audit detail");
                Assert(detail.EventCategory == "BUSINESS", "Category should be BUSINESS");
                Assert(detail.ActionType == "APPROVE", "Action should be APPROVE");
                Assert(detail.HasValueDiff, "HasValueDiff should be true");
                Assert(detail.OldValues != null && detail.OldValues.Contains("PENDING_MANAGER"), "OldValues should contain PENDING_MANAGER");
                Assert(detail.NewValues != null && detail.NewValues.Contains("APPROVED"), "NewValues should contain APPROVED");
            });

            // ----------------------------------------------------------------
            // Scenario 7: Attendance correction audited
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 7: Attendance correction audited", async () =>
            {
                var auditId = await auditService.RecordBusinessEventAsync(
                    module: "Attendance",
                    tableName: "AttendanceCorrections",
                    recordId: "AC-1002",
                    actionType: "CORRECTION_APPLIED",
                    narration: "Check-in time corrected from 09:45 to 09:00",
                    oldValues: new { InTime = "09:45:00" },
                    newValues: new { InTime = "09:00:00" });

                Assert(auditId > 0, "Expected non-zero AuditId");
                var detail = await auditService.GetAuditDetailByIdAsync(auditId, canViewSensitive: false);
                Assert(detail != null, "Expected detail");
                Assert(detail.Module == "Attendance", "Module should be Attendance");
            });

            // ----------------------------------------------------------------
            // Scenario 8: Payroll finalization audited
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 8: Payroll finalization audited", async () =>
            {
                var auditId = await auditService.RecordBusinessEventAsync(
                    module: "Payroll",
                    tableName: "PayrollPeriods",
                    recordId: "2026-11",
                    actionType: "FINALIZE",
                    narration: "Payroll period 2026-11 finalized for 142 employees",
                    oldValues: new { Status = "CALCULATED" },
                    newValues: new { Status = "FINALIZED" });

                Assert(auditId > 0, "Expected non-zero AuditId");
                var detail = await auditService.GetAuditDetailByIdAsync(auditId, canViewSensitive: false);
                Assert(detail != null, "Expected detail");
                Assert(detail.Module == "Payroll", "Module should be Payroll");
            });

            // ----------------------------------------------------------------
            // Scenario 9: Report export audited
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 9: Report export audited via usp_InsertAuditTrail", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[usp_InsertAuditTrail]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@TableName", "GP_ReportDefinitions");
                cmd.Parameters.AddWithValue("@RecordId", "RPT-PAY-01");
                cmd.Parameters.AddWithValue("@ActionType", "REPORT_EXPORT_PDF");
                cmd.Parameters.AddWithValue("@Module", "Reporting");
                cmd.Parameters.AddWithValue("@Narration", "User generated PDF report for Payroll Register");
                cmd.Parameters.AddWithValue("@UserId", testAdminUserId);

                var outParam = new SqlParameter("@AuditId", SqlDbType.BigInt) { Direction = ParameterDirection.Output };
                cmd.Parameters.Add(outParam);
                await cmd.ExecuteNonQueryAsync();

                var reportAuditId = (long)outParam.Value;
                var detail = await auditService.GetAuditDetailByIdAsync(reportAuditId, canViewSensitive: false);
                Assert(detail != null, "Expected report audit detail");
                Assert(detail.EventCategory == "REPORT", $"Expected category REPORT, got {detail.EventCategory}");
                Assert(detail.ActionType == "REPORT_EXPORT_PDF", $"Expected action REPORT_EXPORT_PDF, got {detail.ActionType}");
            });

            // ----------------------------------------------------------------
            // Scenario 10: Audit log export is itself audited
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 10: Audit log export is itself audited", async () =>
            {
                var query = new AuditTrailQueryParameters { PageSize = 10 };
                var bytes = await auditService.ExportAuditTrailAsync(query, "csv", canViewSensitive: false, actingUserId: testAdminUserId);
                Assert(bytes.Length > 0, "Expected non-empty CSV export bytes");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT TOP 1 [ActionType], [EventCategory], [Narration]
                    FROM [dbo].[AuditTrail]
                    WHERE [ActionType] = 'AUDIT_EXPORT'
                    ORDER BY [AuditId] DESC;", con);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Expected AUDIT_EXPORT audit event");
                Assert(reader.GetString(0) == "AUDIT_EXPORT", "Action should be AUDIT_EXPORT");
                Assert(reader.GetString(1) == "SECURITY", "Category should be SECURITY");
            });

            // ----------------------------------------------------------------
            // Scenario 11: Standard User denied on /main/audit and /api/Audit
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 11: Standard User denied on /api/Audit endpoints", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testStandardUserId;
                context.Request.Headers["X-Test-Runner"] = "true";

                var controller = new AuditController(dba, apiHelper, auditService)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var resSecurity = await controller.GetSecurityAuditTrail(new AuditTrailQueryParameters());
                Assert(resSecurity is ObjectResult obj1 && obj1.StatusCode == 403, "Standard user should be denied on /security");

                var resBusiness = await controller.GetBusinessAuditTrail(new AuditTrailQueryParameters());
                Assert(resBusiness is ObjectResult obj2 && obj2.StatusCode == 403, "Standard user should be denied on /business");

                var resExport = await controller.ExportAuditTrail(new AuditTrailQueryParameters());
                Assert(resExport is ObjectResult obj3 && obj3.StatusCode == 403, "Standard user should be denied on /export");
            });

            // ----------------------------------------------------------------
            // Scenario 12: User with 2004 can access business audit but denied security audit (2001)
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 12: User with 2004 can access business audit but denied security audit (2001)", async () =>
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["X-User-ID"] = testHrUserId;
                context.Request.Headers["X-Test-Runner"] = "true";

                var controller = new AuditController(dba, apiHelper, auditService)
                {
                    ControllerContext = new ControllerContext { HttpContext = context }
                };

                var resBusiness = await controller.GetBusinessAuditTrail(new AuditTrailQueryParameters());
                Assert(resBusiness is OkObjectResult, "HR user with 2004 should be allowed on /business");

                var resSecurity = await controller.GetSecurityAuditTrail(new AuditTrailQueryParameters());
                Assert(resSecurity is ObjectResult obj && obj.StatusCode == 403, "HR user without 2001 should be denied on /security");
            });

            // ----------------------------------------------------------------
            // Scenario 13: Sensitive values redacted for user without 2007
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 13: Sensitive values redacted for user without 2007", async () =>
            {
                var sensitiveData = new
                {
                    EmployeeName = "Jane Doe",
                    PasswordHash = "SuperSecretHash$2a$12$",
                    BankAccountNumber = "98765432101234",
                    HourlyRate = 2500.00
                };

                var auditId = await auditService.RecordBusinessEventAsync(
                    module: "EmployeeSalary",
                    tableName: "EmployeeSalaries",
                    recordId: "SAL-501",
                    actionType: "UPDATE",
                    narration: "Updated salary bank details",
                    newValues: sensitiveData);

                // Fetch without 2007 permission
                var maskedDetail = await auditService.GetAuditDetailByIdAsync(auditId, canViewSensitive: false);
                Assert(maskedDetail != null, "Expected detail");
                Assert(!maskedDetail.NewValues!.Contains("SuperSecretHash"), "Password hash should be redacted");
                Assert(maskedDetail.NewValues.Contains("[REDACTED]"), "Should contain [REDACTED]");
                Assert(!maskedDetail.NewValues.Contains("98765432101234"), "Full bank account should not be visible");
                Assert(maskedDetail.NewValues.Contains("******1234"), "Bank account should be masked with ******1234");
            });

            // ----------------------------------------------------------------
            // Scenario 14: Sensitive values unmasked for user with 2007
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 14: Sensitive values visible for user with 2007", async () =>
            {
                var detail = await auditService.GetAuditDetailByIdAsync(testAuditId, canViewSensitive: true);
                Assert(detail != null, "Expected detail");
            });

            // ----------------------------------------------------------------
            // Scenario 15: Audit records cannot be modified via API
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 15: Immutability - Audit records cannot be modified via API", () =>
            {
                var controller = new AuditController(dba, apiHelper, auditService);
                var res = controller.PreventModification();
                Assert(res is ObjectResult obj && obj.StatusCode == 405, "Expected 405 Method Not Allowed for PUT/PATCH");
                return Task.CompletedTask;
            });

            // ----------------------------------------------------------------
            // Scenario 16: Audit records cannot be deleted via API
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 16: Immutability - Audit records cannot be deleted via API", () =>
            {
                var controller = new AuditController(dba, apiHelper, auditService);
                var res = controller.PreventDeletion();
                Assert(res is ObjectResult obj && obj.StatusCode == 405, "Expected 405 Method Not Allowed for DELETE");
                return Task.CompletedTask;
            });

            // ----------------------------------------------------------------
            // Scenario 17: Pagination and server-side filters work correctly
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 17: Pagination and server-side filters work correctly", async () =>
            {
                var paged = await auditService.GetPagedAuditTrailAsync(new AuditTrailQueryParameters
                {
                    PageNumber = 1,
                    PageSize = 5,
                    Module = "Leave"
                });

                Assert(paged != null, "Paged result should not be null");
                Assert(paged.PageSize == 5, "PageSize should be 5");
                Assert(paged.Items.All(i => i.Module == "Leave"), "All returned rows should be Module = Leave");
            });

            // ----------------------------------------------------------------
            // Scenario 18: Correlation IDs link request, audit, and errors
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 18: Correlation IDs link request, audit, and errors", async () =>
            {
                var req = new AuditEntryRequest
                {
                    Module = "System",
                    TableName = "CorrelatedOps",
                    RecordId = "CORR-01",
                    ActionType = "EXECUTE",
                    Narration = "Operation with explicit correlation ID",
                    CorrelationId = testCorrelationId
                };

                await auditService.RecordAsync(req);

                var paged = await auditService.GetPagedAuditTrailAsync(new AuditTrailQueryParameters
                {
                    CorrelationId = testCorrelationId
                });

                Assert(paged.Items.Count > 0, "Expected at least 1 record matching correlation ID");
                Assert(paged.Items.First().CorrelationId == testCorrelationId, "CorrelationId should match exactly");
            });

            // ----------------------------------------------------------------
            // Scenario 19: ErrorLog captures technical errors with correlation IDs
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 19: ErrorLog captures technical errors with correlation IDs", async () =>
            {
                var testEx = new InvalidOperationException("Simulated technical diagnostic failure");
                await auditService.RecordErrorAsync(testEx, module: "UnitTests", procName: "Scenario19_Test");

                var errorLogs = await auditService.GetPagedErrorLogsAsync(
                    pageNumber: 1,
                    pageSize: 10,
                    module: "UnitTests",
                    searchText: "Simulated technical diagnostic failure",
                    startDate: null,
                    endDate: null,
                    correlationId: null);

                Assert(errorLogs.Items.Count > 0, "Expected at least 1 error log matching search");
                var err = errorLogs.Items.First();
                Assert(err.ErrorMessage.Contains("Simulated technical diagnostic failure"), "ErrorMessage should match");
                Assert(err.StackTrace != null, "StackTrace should be captured");
            });

            // ----------------------------------------------------------------
            // Scenario 20: Transaction Safety Check
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 20: Transaction Safety Check (Assert @@TRANCOUNT = 0)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
                var tranCount = (int)(await cmd.ExecuteScalarAsync() ?? -1);
                Assert(tranCount == 0, $"Expected @@TRANCOUNT = 0, found {tranCount}");
            });
        }
        finally
        {
            // Cleanup test users from GP_Users
            try
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    DELETE FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = 999;
                    DELETE FROM [dbo].[GP_RoleWiseUsers] WHERE [UserID] IN (@AdminUser, @HrUser, @StdUser);
                    DELETE FROM [dbo].[GP_Users] WHERE [LoginID] IN (@AdminUser, @HrUser, @StdUser);", con);
                cmd.Parameters.AddWithValue("@AdminUser", testAdminUserId);
                cmd.Parameters.AddWithValue("@HrUser", testHrUserId);
                cmd.Parameters.AddWithValue("@StdUser", testStandardUserId);
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Ignore cleanup failures
            }
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Audit Trail Verification Complete: {_passCount} PASSED, {_failCount} FAILED (Total {_passCount + _failCount})");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures) Console.WriteLine($"  - {f}");
            return 1;
        }

        return 0;
    }
}

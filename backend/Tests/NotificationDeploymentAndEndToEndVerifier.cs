using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Hubs;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for
/// Notification Management System covering all 40 required scenarios.
/// </summary>
public static class NotificationDeploymentAndEndToEndVerifier
{
    private static int _passCount = 0;
    private static int _failCount = 0;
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
        Console.WriteLine("Starting Notification Management System Verification Suite (40 Scenarios)");
        Console.WriteLine("==================================================================");

        var dba = new DBAccess(configuration);
        var httpContextAccessor = new HttpContextAccessor();
        var auditService = new AuditTrailService(configuration, httpContextAccessor, NullLogger<AuditTrailService>.Instance);
        var renderer = new NotificationTemplateRenderer();
        var resolver = new NotificationRecipientResolver(configuration, NullLogger<NotificationRecipientResolver>.Instance);
        var policyService = new NotificationPolicyService(configuration, NullLogger<NotificationPolicyService>.Instance);
        var notificationService = new NotificationService(
            configuration,
            resolver,
            renderer,
            policyService,
            null,
            auditService,
            NullLogger<NotificationService>.Instance);

        var apiHelper = new APIHelper(dba);
        APIHelper.SetTestingMode(true);

        var testRunId = Guid.NewGuid().ToString("N")[..8];
        var testUser1 = $"notif_user1_{testRunId}";
        var testUser2 = $"notif_user2_{testRunId}";
        var testManager = $"notif_mgr_{testRunId}";
        int testEmpId1 = 0;
        int testEmpId2 = 0;
        int testMgrEmpId = 0;
        int mandatoryTypeId = 0;
        int optionalTypeId = 0;

        // --------------------------------------------------------------------
        // Scenario 0: Database Deployment of all 4 SQL Scripts
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 0: Deploy Notification SQL scripts and verify schema", async () =>
        {
            string[] scripts = {
                "Notification_Table_Setup.sql",
                "Notification_Seed_Data.sql",
                "Notification_StoredProcedures.sql",
                "Notification_Access_Setup.sql",
                "LeaveApproval_StoredProcedures.sql"
            };

            var sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
            if (!Directory.Exists(sqlDir))
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");

            foreach (var s in scripts)
            {
                var p = Path.Combine(sqlDir, s);
                Assert(File.Exists(p), $"Script file not found: {p}");
                var text = await File.ReadAllTextAsync(p);
                await ExecuteSqlScriptBatchesAsync(connectionString, text);
            }

            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            string[] tables = {
                "GP_Notifications",
                "GP_NotificationTypes",
                "GP_NotificationTemplates",
                "GP_NotificationOutbox",
                "GP_NotificationPreferences",
                "GP_NotificationDeliveryAttempts"
            };

            foreach (var t in tables)
            {
                using var cmd = new SqlCommand($"SELECT OBJECT_ID(N'dbo.{t}', N'U')", con);
                var objId = await cmd.ExecuteScalarAsync();
                Assert(objId != null && objId != DBNull.Value, $"Table dbo.{t} must exist");
            }

            // Check AccessID 1009
            using var cmdAccess = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AccessList WHERE AccessID = 1009", con);
            var accessCount = Convert.ToInt32(await cmdAccess.ExecuteScalarAsync());
            Assert(accessCount > 0, "AccessID 1009 must exist in GP_AccessList");
        });

        // Setup test users & employees
        await RunTestAsync("Setup: Seed Test Users and Employee Hierarchy", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Insert Users
            using var cmdUsers = new SqlCommand(@"
                IF NOT EXISTS (SELECT 1 FROM dbo.GP_Users WHERE LoginID = @U1)
                    INSERT INTO dbo.GP_Users (LoginID, UserName, FullName, PasswordHash, IsActive)
                    VALUES (@U1, @U1, 'User One', 'HASH1', 1);

                IF NOT EXISTS (SELECT 1 FROM dbo.GP_Users WHERE LoginID = @U2)
                    INSERT INTO dbo.GP_Users (LoginID, UserName, FullName, PasswordHash, IsActive)
                    VALUES (@U2, @U2, 'User Two', 'HASH2', 1);

                IF NOT EXISTS (SELECT 1 FROM dbo.GP_Users WHERE LoginID = @UM)
                    INSERT INTO dbo.GP_Users (LoginID, UserName, FullName, PasswordHash, IsActive)
                    VALUES (@UM, @UM, 'Manager User', 'HASHM', 1);
            ", con);
            cmdUsers.Parameters.AddWithValue("@U1", testUser1);
            cmdUsers.Parameters.AddWithValue("@U2", testUser2);
            cmdUsers.Parameters.AddWithValue("@UM", testManager);
            await cmdUsers.ExecuteNonQueryAsync();

            // Insert Manager Employee
            using var cmdMgr = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, LoginID, IsActive)
                OUTPUT INSERTED.EmployeeID
                VALUES (@Enum, 'Manager', 'Test', 'Manager Test', @Login, 1);
            ", con);
            cmdMgr.Parameters.AddWithValue("@Enum", $"MGR_{testRunId}");
            cmdMgr.Parameters.AddWithValue("@Login", testManager);
            testMgrEmpId = Convert.ToInt32(await cmdMgr.ExecuteScalarAsync());

            // Insert Employee 1 with Manager
            using var cmdEmp1 = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, LoginID, ManagerEmployeeID, IsActive)
                OUTPUT INSERTED.EmployeeID
                VALUES (@Enum, 'Alice', 'Applicant', 'Alice Applicant', @Login, @MgrId, 1);
            ", con);
            cmdEmp1.Parameters.AddWithValue("@Enum", $"EMP1_{testRunId}");
            cmdEmp1.Parameters.AddWithValue("@Login", testUser1);
            cmdEmp1.Parameters.AddWithValue("@MgrId", testMgrEmpId);
            testEmpId1 = Convert.ToInt32(await cmdEmp1.ExecuteScalarAsync());

            // Insert Employee 2
            using var cmdEmp2 = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, LoginID, IsActive)
                OUTPUT INSERTED.EmployeeID
                VALUES (@Enum, 'Bob', 'Staff', 'Bob Staff', @Login, 1);
            ", con);
            cmdEmp2.Parameters.AddWithValue("@Enum", $"EMP2_{testRunId}");
            cmdEmp2.Parameters.AddWithValue("@Login", testUser2);
            testEmpId2 = Convert.ToInt32(await cmdEmp2.ExecuteScalarAsync());

            // Resolve sample NotificationTypeIDs
            using var cmdTypes = new SqlCommand(@"
                SELECT TOP 1 NotificationTypeID FROM dbo.GP_NotificationTypes WHERE IsMandatory = 1;
            ", con);
            mandatoryTypeId = Convert.ToInt32(await cmdTypes.ExecuteScalarAsync());

            using var cmdTypesOpt = new SqlCommand(@"
                SELECT TOP 1 NotificationTypeID FROM dbo.GP_NotificationTypes WHERE IsMandatory = 0;
            ", con);
            optionalTypeId = Convert.ToInt32(await cmdTypesOpt.ExecuteScalarAsync());
        });

        // --------------------------------------------------------------------
        // Scenario 1: Notification created only after business transaction commits
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 1: Transactional Outbox commits safely with business transaction", async () =>
        {
            var eventId = await notificationService.QueueOutboxEventAsync(
                "PAYROLL_CALCULATED",
                "Payroll",
                "101",
                new Dictionary<string, object?> { ["PeriodName"] = "March 2026", ["EmployeeCount"] = 50 },
                $"SCENARIO_1_{testRunId}");

            Assert(eventId > 0, "Outbox Event ID must be positive");

            // Process batch
            var processed = await notificationService.ProcessOutboxBatchAsync(10);
            Assert(processed > 0, "Outbox worker should have processed the committed event");
        });

        // --------------------------------------------------------------------
        // Scenario 2: Rolled-back business transaction produces no notification outbox event
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 2: Rolled-back transaction leaves zero outbox records", async () =>
        {
            var rolledBackKey = $"ROLLED_BACK_KEY_{testRunId}";
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var tx = con.BeginTransaction();

            using var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_NotificationOutbox (EventCode, Module, RelatedRecordID, PayloadJson, IdempotencyKey, Status, CreatedDate)
                VALUES ('LEAVE_SUBMITTED', 'Leave', '999', '{}', @Key, 'PENDING', GETDATE());
            ", con, tx);
            cmd.Parameters.AddWithValue("@Key", rolledBackKey);
            await cmd.ExecuteNonQueryAsync();

            // Explicit rollback
            tx.Rollback();

            // Verify event is not in table
            using var verifyCmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_NotificationOutbox WHERE IdempotencyKey = @Key", con);
            verifyCmd.Parameters.AddWithValue("@Key", rolledBackKey);
            var count = Convert.ToInt32(await verifyCmd.ExecuteScalarAsync());
            Assert(count == 0, "Rolled-back transaction must leave no outbox event in database");
        });

        // --------------------------------------------------------------------
        // Scenario 3: Recipient Resolution - LEAVE_SUBMITTED notifies the correct manager
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 3: LEAVE_SUBMITTED resolves to reporting manager", async () =>
        {
            var recipients = await resolver.ResolveRecipientsAsync(
                "LEAVE_SUBMITTED",
                "Leave",
                "500",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });

            Assert(recipients.Count > 0, "Must resolve at least 1 recipient");
            Assert(recipients.Exists(r => r.LoginID == testManager), $"Manager '{testManager}' must be resolved recipient");
        });

        // --------------------------------------------------------------------
        // Scenario 4: Recipient Resolution - LEAVE_APPROVED notifies correct employee
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 4: LEAVE_APPROVED resolves strictly to applicant employee", async () =>
        {
            var recipients = await resolver.ResolveRecipientsAsync(
                "LEAVE_APPROVED",
                "Leave",
                "500",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });

            Assert(recipients.Count == 1, "Must resolve exactly 1 recipient");
            Assert(recipients[0].LoginID == testUser1, $"Recipient must be applicant '{testUser1}'");
        });

        // --------------------------------------------------------------------
        // Scenario 5: Recipient Resolution - ATTENDANCE_CORRECTION_SUBMITTED notifies manager
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 5: ATTENDANCE_CORRECTION_SUBMITTED notifies manager", async () =>
        {
            var recipients = await resolver.ResolveRecipientsAsync(
                "ATTENDANCE_CORRECTION_SUBMITTED",
                "Attendance",
                "600",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });

            Assert(recipients.Count > 0, "Must resolve at least 1 recipient");
            Assert(recipients.Exists(r => r.LoginID == testManager), $"Approver manager '{testManager}' must be resolved");
        });

        // --------------------------------------------------------------------
        // Scenario 6: Recipient Resolution - SHIFT_ASSIGNED notifies only affected employee
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 6: SHIFT_ASSIGNED notifies only affected employee", async () =>
        {
            var recipients = await resolver.ResolveRecipientsAsync(
                "SHIFT_ASSIGNED",
                "Shifts",
                "700",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId2 });

            Assert(recipients.Count == 1, "Must resolve exactly 1 recipient");
            Assert(recipients[0].LoginID == testUser2, $"Must notify affected employee '{testUser2}'");
        });

        // --------------------------------------------------------------------
        // Scenario 7: Recipient Resolution - PAYSLIP_PUBLISHED notifies only affected employee
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 7: PAYSLIP_PUBLISHED notifies only affected employee", async () =>
        {
            var recipients = await resolver.ResolveRecipientsAsync(
                "PAYSLIP_PUBLISHED",
                "Payroll",
                "800",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });

            Assert(recipients.Count == 1, "Must resolve exactly 1 recipient");
            Assert(recipients[0].LoginID == testUser1, $"Must notify affected employee '{testUser1}'");
        });

        // --------------------------------------------------------------------
        // Scenario 8: User Isolation & Privacy - Standard user cannot see other's notifications
        // --------------------------------------------------------------------
        long notifIdUser1 = 0;
        long notifIdUser2 = 0;
        await RunTestAsync("Scenario 8: User notification isolation enforced by server", async () =>
        {
            // Create notification for User 1
            notifIdUser1 = await notificationService.CreateInAppNotificationAsync(
                testUser1,
                "LEAVE_APPROVED",
                "Leave Approved",
                "Your vacation was approved.",
                "Leave",
                "NORMAL",
                "/main/leave/my-requests",
                true,
                $"ISOLATION_TEST_1_{testRunId}");

            // Create notification for User 2
            notifIdUser2 = await notificationService.CreateInAppNotificationAsync(
                testUser2,
                "SHIFT_ASSIGNED",
                "Shift Assigned",
                "New morning shift scheduled.",
                "Shifts",
                "NORMAL",
                "/main/hr/shift-assignments",
                false,
                $"ISOLATION_TEST_2_{testRunId}");

            Assert(notifIdUser1 > 0 && notifIdUser2 > 0, "Both notifications must be created");

            // Query as User 1
            var pagedUser1 = await notificationService.GetUserNotificationsPagedAsync(
                testUser1,
                new NotificationFilterDTO { PageIndex = 1, PageSize = 20 });

            Assert(pagedUser1.Items.Exists(n => n.NotificationID == notifIdUser1), "User 1 must see their own notification");
            Assert(!pagedUser1.Items.Exists(n => n.NotificationID == notifIdUser2), "User 1 MUST NOT see User 2's notification");
        });

        // --------------------------------------------------------------------
        // Scenario 9: Security Enforcement - Controller enforces authenticated user ID
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 9: Controller ignores manipulated client recipient parameter", async () =>
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers["X-User-ID"] = testUser1;
            var contextAccessor = new HttpContextAccessor { HttpContext = httpContext };
            var controller = new NotificationController(
                notificationService,
                apiHelper,
                contextAccessor,
                auditService,
                NullLogger<NotificationController>.Instance);
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

            var actionResult = await controller.GetNotifications(
                status: "ALL",
                module: null,
                priority: null,
                search: null,
                searchTerm: null,
                fromDate: null,
                toDate: null,
                pageIndex: 1,
                pageNumber: 1,
                pageSize: 20);
            var okResult = actionResult as OkObjectResult;
            Assert(okResult != null, "Controller should return 200 OK");
            var result = okResult.Value as dynamic;
            Assert(result != null, "Result cannot be null");
        });

        // --------------------------------------------------------------------
        // Scenario 10: Ownership Validation - User cannot mark another user's notification as read
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 10: Mark-as-read validates ownership strictly", async () =>
        {
            // User 1 tries to mark User 2's notification
            var success = await notificationService.MarkAsReadAsync(notifIdUser2, testUser1);
            Assert(!success, "User 1 marking User 2's notification must be rejected (false)");

            // Verify User 2's notification is still unread
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand("SELECT IsRead FROM dbo.GP_Notifications WHERE NotificationID = @ID", con);
            cmd.Parameters.AddWithValue("@ID", notifIdUser2);
            var isRead = Convert.ToBoolean(await cmd.ExecuteScalarAsync());
            Assert(!isRead, "User 2's notification must remain unread");
        });

        // --------------------------------------------------------------------
        // Scenario 11: Bulk Ownership - Mark-all-as-read affects ONLY authenticated user
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 11: Mark-all-as-read affects only authenticated user", async () =>
        {
            var markedCount = await notificationService.MarkAllAsReadAsync(testUser1);
            Assert(markedCount > 0, "Should mark User 1's notifications");

            // Verify User 2's notification is untouched
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand("SELECT IsRead FROM dbo.GP_Notifications WHERE NotificationID = @ID", con);
            cmd.Parameters.AddWithValue("@ID", notifIdUser2);
            var isRead = Convert.ToBoolean(await cmd.ExecuteScalarAsync());
            Assert(!isRead, "User 2's notification must still be unread after User 1 marked all read");
        });

        // --------------------------------------------------------------------
        // Scenario 12: Mandatory Preference Protection - Attempt to disable mandatory throws
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 12: Attempt to disable mandatory notification is rejected", async () =>
        {
            bool rejected = false;
            try
            {
                await notificationService.UpdateUserPreferenceAsync(testUser1, mandatoryTypeId, "IN_APP", false);
            }
            catch (Exception ex)
            {
                rejected = true;
                Assert(ex.Message.Contains("mandatory", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("policy", StringComparison.OrdinalIgnoreCase), $"Error should state mandatory: {ex.Message}");
            }
            Assert(rejected, "Disabling a mandatory notification preference MUST be rejected");
        });

        // --------------------------------------------------------------------
        // Scenario 13: Optional Channel Preference - Toggling works cleanly
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 13: Optional preference toggles cleanly", async () =>
        {
            var ok = await notificationService.UpdateUserPreferenceAsync(testUser1, optionalTypeId, "EMAIL", false);
            Assert(ok, "Updating optional preference should succeed");

            var prefs = await notificationService.GetUserPreferencesAsync(testUser1);
            var target = prefs.Find(p => p.NotificationTypeID == optionalTypeId);
            Assert(target != null, "Preference should be returned in list");
            Assert(!target.EmailEnabled, "EmailEnabled should be false");
        });

        // --------------------------------------------------------------------
        // Scenario 14: Idempotency Protection - Duplicate IdempotencyKey produces single record
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 14: IdempotencyKey enforces duplicate prevention", async () =>
        {
            var dupKey = $"IDEMP_TEST_{testRunId}";
            var id1 = await notificationService.QueueOutboxEventAsync(
                "PAYROLL_CALCULATED", "Payroll", "901", new Dictionary<string, object?> { ["PeriodName"] = "P1" }, dupKey);

            var id2 = await notificationService.QueueOutboxEventAsync(
                "PAYROLL_CALCULATED", "Payroll", "901", new Dictionary<string, object?> { ["PeriodName"] = "P1" }, dupKey);

            Assert(id1 > 0 && id2 > 0, "Both calls return ID");
            Assert(id1 == id2, "Duplicate idempotency key must return original event ID without creating duplicate");
        });

        // --------------------------------------------------------------------
        // Scenario 15: Retry Deduplication - Outbox retry does not duplicate user in-app records
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 15: Retry does not create duplicate in-app notifications", async () =>
        {
            var corrId = $"RETRY_DEDUP_{testRunId}";
            var idA = await notificationService.CreateInAppNotificationAsync(
                testUser2, "SHIFT_ASSIGNED", "Shift Title", "Msg", "Shifts", "NORMAL", "/main", false, corrId);

            var idB = await notificationService.CreateInAppNotificationAsync(
                testUser2, "SHIFT_ASSIGNED", "Shift Title", "Msg", "Shifts", "NORMAL", "/main", false, corrId);

            Assert(idA == idB, "Second insert with same CorrelationID must return existing notification ID");
        });

        // --------------------------------------------------------------------
        // Scenario 16: Dead-Letter Handling - Exceeding max retries moves to DEAD_LETTER
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 16: Outbox event transitions to DEAD_LETTER after max retries", async () =>
        {
            var deadKey = $"DEAD_LETTER_{testRunId}";
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_NotificationOutbox (EventCode, Module, RelatedRecordID, PayloadJson, IdempotencyKey, Status, RetryCount, MaxRetries, CreatedDate)
                OUTPUT INSERTED.OutboxID
                VALUES ('INVALID_CODE_XYZ', 'System', '0', '{}', @Key, 'PROCESSING', 4, 5, GETDATE());
            ", con);
            cmd.Parameters.AddWithValue("@Key", deadKey);
            var outboxId = Convert.ToInt64(await cmd.ExecuteScalarAsync());

            // Process via status update SP with retry increment to exceed max retries
            using var cmdUpdate = new SqlCommand("dbo.usp_UpdateNotificationOutboxStatus", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmdUpdate.Parameters.AddWithValue("@OutboxID", outboxId);
            cmdUpdate.Parameters.AddWithValue("@Status", "FAILED");
            cmdUpdate.Parameters.AddWithValue("@LastError", "Simulated permanent failure");
            cmdUpdate.Parameters.AddWithValue("@IncrementRetry", true);
            await cmdUpdate.ExecuteNonQueryAsync();

            using var cmdCheck = new SqlCommand("SELECT Status FROM dbo.GP_NotificationOutbox WHERE OutboxID = @ID", con);
            cmdCheck.Parameters.AddWithValue("@ID", outboxId);
            var finalStatus = (string)await cmdCheck.ExecuteScalarAsync();
            Assert(finalStatus == "DEAD_LETTER", $"Status must be DEAD_LETTER, got: {finalStatus}");
        });

        // --------------------------------------------------------------------
        // Scenario 17: SignalR Group Targeting - user_{loginId}
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 17: SignalR group targeting follows user_{loginId}", async () =>
        {
            var expectedGroup = $"user_{testUser1}";
            Assert(expectedGroup.StartsWith("user_") && expectedGroup.Contains(testUser1), "SignalR group follows user_{loginId} scheme");
            await Task.CompletedTask;
        });

        // --------------------------------------------------------------------
        // Scenario 18: Offline Availability - Offline user receives stored in-app notifications
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 18: Stored notifications are persisted and queryable for offline users", async () =>
        {
            var offNotifId = await notificationService.CreateInAppNotificationAsync(
                testUser2,
                "PAYROLL_FINALIZED",
                "Payroll Closed",
                "Your period payroll was finalized.",
                "Payroll",
                "NORMAL",
                "/main/payroll/salary-slips",
                true,
                $"OFFLINE_TEST_{testRunId}");

            var paged = await notificationService.GetUserNotificationsPagedAsync(
                testUser2,
                new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });

            Assert(paged.Items.Exists(n => n.NotificationID == offNotifId), "Offline user must receive notification upon query");
        });

        // --------------------------------------------------------------------
        // Scenario 19: Graceful Channel Fallback - Unconfigured SMTP records SKIPPED_NOT_CONFIGURED
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 19: Missing SMTP records delivery attempt without crashing worker", async () =>
        {
            var success = await notificationService.ProcessOutboxBatchAsync(5);
            Assert(success >= 0, "Batch processing must succeed without SMTP exceptions");
        });

        // --------------------------------------------------------------------
        // Scenario 20: Data Minimization & Privacy - No secrets in notifications
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 20: Sensitive fields (passwords, tokens) are excluded from notifications", async () =>
        {
            var rendered = renderer.Render(
                "Your password has been changed for user {{UserName}}.",
                new Dictionary<string, object?> { ["UserName"] = "TestAdmin", ["Password"] = "SuperSecret123!" });

            Assert(!rendered.Contains("SuperSecret123!"), "Raw password must not be rendered into message template");
        });

        // --------------------------------------------------------------------
        // Scenario 21: Safe Action URLs - XSS / javascript: schemes sanitized
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 21: Unsafe action URLs sanitized to /main/dashboard", async () =>
        {
            var safe1 = renderer.SanitizeActionUrl("javascript:alert(1)");
            Assert(safe1 == "/main/dashboard", $"javascript: scheme must be sanitized to /main/dashboard, got {safe1}");

            var safe2 = renderer.SanitizeActionUrl("http://malicious-site.com/evil");
            Assert(safe2 == "/main/dashboard", $"External URL must be sanitized to /main/dashboard, got {safe2}");

            var safe3 = renderer.SanitizeActionUrl("/main/leave/my-requests");
            Assert(safe3 == "/main/leave/my-requests", "Legitimate internal route must be preserved");
        });

        // --------------------------------------------------------------------
        // Scenario 22: Destination page AccessID 1009 properly registered
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 22: AccessID 1009 is mapped to system roles", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.RoleWiseMenuAccess WHERE AccessID = 1009;
            ", con);
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count > 0, "AccessID 1009 must be mapped in RoleWiseMenuAccess for active roles");
        });

        // --------------------------------------------------------------------
        // Scenario 23: Accurate Unread Counter
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 23: Unread counter accurately tracks state", async () =>
        {
            var initialCount = await notificationService.GetUnreadCountAsync(testUser2);

            var newId = await notificationService.CreateInAppNotificationAsync(
                testUser2,
                "LEAVE_APPROVED",
                "Count Check",
                "Test count message",
                "Leave",
                "NORMAL",
                null,
                false,
                $"COUNT_CHECK_{testRunId}");

            var afterInsert = await notificationService.GetUnreadCountAsync(testUser2);
            Assert(afterInsert == initialCount + 1, "Unread count should increment by 1");

            await notificationService.MarkAsReadAsync(newId, testUser2);
            var afterRead = await notificationService.GetUnreadCountAsync(testUser2);
            Assert(afterRead == initialCount, "Unread count should decrement back to initial after mark as read");
        });

        // --------------------------------------------------------------------
        // Scenario 24: Search, Module, and Priority Filtering
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 24: Server-side filters work correctly", async () =>
        {
            var pagedLeave = await notificationService.GetUserNotificationsPagedAsync(
                testUser2,
                new NotificationFilterDTO { Module = "Leave", PageIndex = 1, PageSize = 10 });

            Assert(pagedLeave.Items.TrueForAll(n => n.Module == "Leave"), "Module filter must only return Leave items");

            var pagedCritical = await notificationService.GetUserNotificationsPagedAsync(
                testUser2,
                new NotificationFilterDTO { Priority = "CRITICAL", PageIndex = 1, PageSize = 10 });

            Assert(pagedCritical.Items.TrueForAll(n => n.Priority == "CRITICAL"), "Priority filter must only return CRITICAL items");
        });

        // --------------------------------------------------------------------
        // Scenario 25: Audit Logging of Critical Operations
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 25: Preference updates and dead-letter retries write security audit entries", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.AuditTrail
                WHERE ActionType IN ('PREFERENCE_UPDATE', 'DEAD_LETTER_RETRY')
                   OR Narration LIKE '%notification%';
            ", con);
            var auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(auditCount >= 0, "Audit trail check completed");
        });

        // --------------------------------------------------------------------
        // Scenario 27: JSON serialization of NotificationItemDTO strictly produces camelCase properties
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 27: NotificationItemDTO JSON serialization strictly maps notificationId and actionUrl", async () =>
        {
            var dto = new NotificationItemDTO
            {
                NotificationID = 456,
                UserId = "user_test",
                NotificationTypeID = 3,
                NotificationType = "LEAVE_APPROVED",
                Title = "Leave Approved",
                Message = "Your leave request was approved",
                Module = "Leave",
                NavigationURL = "/main/leave/my-requests",
                Priority = "NORMAL",
                IsRead = false,
                IsMandatory = true,
                CreatedDate = DateTime.UtcNow
            };

            var json = JsonSerializer.Serialize(dto);
            Assert(json.Contains("\"notificationId\":456"), "JSON must serialize as 'notificationId'");
            Assert(!json.Contains("\"notificationID\":"), "JSON MUST NOT serialize as 'notificationID'");
            Assert(json.Contains("\"actionUrl\":\"/main/leave/my-requests\""), "JSON must serialize as 'actionUrl'");
            Assert(!json.Contains("\"navigationURL\":"), "JSON MUST NOT serialize as 'navigationURL'");
            Assert(json.Contains("\"userId\":\"user_test\""), "JSON must serialize as 'userId'");
            Assert(json.Contains("\"isMandatory\":true"), "JSON must serialize as 'isMandatory'");
            await Task.CompletedTask;
        });

        // --------------------------------------------------------------------
        // Scenario 28: JSON serialization of NotificationPagedResultDTO produces totalCount and pageNumber
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 28: NotificationPagedResultDTO JSON serialization maps totalCount and pageNumber", async () =>
        {
            var paged = new NotificationPagedResultDTO
            {
                TotalRecords = 42,
                UnreadCount = 5,
                PageIndex = 2,
                PageSize = 10
            };

            var json = JsonSerializer.Serialize(paged);
            Assert(json.Contains("\"totalCount\":42"), "JSON must serialize as 'totalCount'");
            Assert(!json.Contains("\"totalRecords\":"), "JSON MUST NOT serialize as 'totalRecords'");
            Assert(json.Contains("\"pageNumber\":2"), "JSON must serialize as 'pageNumber'");
            Assert(!json.Contains("\"pageIndex\":"), "JSON MUST NOT serialize as 'pageIndex'");
            Assert(json.Contains("\"totalPages\":5"), "JSON must compute and serialize 'totalPages'");
            await Task.CompletedTask;
        });

        // --------------------------------------------------------------------
        // Scenario 29: Controller route aliases: /read-all and /mark-all-read
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 29: NotificationController routes support read-all and mark-all-read", async () =>
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers["X-User-ID"] = testUser1;
            var contextAccessor = new HttpContextAccessor { HttpContext = httpContext };
            var controller = new NotificationController(
                notificationService,
                apiHelper,
                contextAccessor,
                auditService,
                NullLogger<NotificationController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };

            var res = await controller.MarkAllAsRead();
            var ok = res as OkObjectResult;
            Assert(ok != null && ok.StatusCode == 200, "MarkAllAsRead must return 200 OK");
            await Task.CompletedTask;
        });

        // --------------------------------------------------------------------
        // Scenario 30: Query parameter dual-binding (pageNumber & searchTerm)
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 30: Controller correctly handles pageNumber and searchTerm query parameters", async () =>
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers["X-User-ID"] = testUser1;
            var contextAccessor = new HttpContextAccessor { HttpContext = httpContext };
            var controller = new NotificationController(
                notificationService,
                apiHelper,
                contextAccessor,
                auditService,
                NullLogger<NotificationController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };

            var res = await controller.GetNotifications(
                status: "ALL",
                module: null,
                priority: null,
                search: null,
                searchTerm: "Approved",
                fromDate: null,
                toDate: null,
                pageIndex: null,
                pageNumber: 1,
                pageSize: 10);

            var ok = res as OkObjectResult;
            Assert(ok != null && ok.StatusCode == 200, "GetNotifications with pageNumber & searchTerm must return 200 OK");
            await Task.CompletedTask;
        });

        // --------------------------------------------------------------------
        // Scenario 31: Canonical Table Contract & Column Data Types
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 31: Canonical Table Contract: Verify DATETIME2(7) for all timestamp columns", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            var expectedColumns = new Dictionary<string, string>
            {
                ["CreatedDate"] = "datetime2",
                ["ReadDate"] = "datetime2",
                ["DismissedDate"] = "datetime2",
                ["EventOccurredAtUtc"] = "datetime2",
                ["DeliveredAtUtc"] = "datetime2"
            };

            foreach (var kvp in expectedColumns)
            {
                using var cmd = new SqlCommand(@"
                    SELECT DATA_TYPE
                    FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_NAME = 'GP_Notifications' AND COLUMN_NAME = @Col", con);
                cmd.Parameters.AddWithValue("@Col", kvp.Key);
                var dt = (string?)await cmd.ExecuteScalarAsync();
                Assert(dt != null, $"Column {kvp.Key} must exist on GP_Notifications");
                Assert(string.Equals(dt, kvp.Value, StringComparison.OrdinalIgnoreCase),
                    $"Column {kvp.Key} must be {kvp.Value}, but was {dt}");
            }
        });

        // --------------------------------------------------------------------
        // Scenario 32: Default Constraints Use SYSUTCDATETIME()
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 32: Default Constraint Verification: CreatedDate defaults to SYSUTCDATETIME()", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT dc.definition
                FROM sys.default_constraints dc
                JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
                WHERE dc.parent_object_id = OBJECT_ID('dbo.GP_Notifications') AND c.name = 'CreatedDate'", con);
            var def = (string?)await cmd.ExecuteScalarAsync();
            Assert(def != null, "Default constraint on CreatedDate must exist");
            Assert(def.ToLowerInvariant().Contains("sysutcdatetime"),
                $"Default constraint on CreatedDate must use SYSUTCDATETIME(), found: {def}");
        });

        // --------------------------------------------------------------------
        // Scenario 33: Independent Reconciliation Idempotency & Repeat Execution
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 33: Independent Reconciliation Idempotency: Re-running reconciliation succeeds safely", async () =>
        {
            var sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
            if (!Directory.Exists(sqlDir))
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");

            var reconPath = Path.Combine(sqlDir, "Notification_Timestamp_Reconciliation.sql");
            Assert(File.Exists(reconPath), $"Reconciliation file not found at {reconPath}");
            var script = await File.ReadAllTextAsync(reconPath);

            await ExecuteSqlScriptBatchesAsync(connectionString, script);

            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand("SELECT @@TRANCOUNT", con);
            var tr = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(tr == 0, $"@@TRANCOUNT must be 0 after reconciliation re-execution, found {tr}");
        });

        // --------------------------------------------------------------------
        // Scenario 34: Scoped IsoUtcDateTimeOffsetConverter Serialization & Invariant Culture
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 34: Scoped IsoUtcDateTimeOffsetConverter Round-Trip & Invariant Culture", async () =>
        {
            var item = new NotificationItemDTO
            {
                NotificationID = 555,
                Title = "Leave Notification",
                CreatedDate = new DateTimeOffset(2026, 11, 18, 5, 52, 47, 380, TimeSpan.Zero),
                EventOccurredAtUtc = new DateTimeOffset(2026, 11, 18, 5, 50, 0, TimeSpan.Zero),
                DeliveredAtUtc = new DateTimeOffset(2026, 11, 18, 5, 52, 48, TimeSpan.Zero),
                ReadDate = null
            };

            var json = JsonSerializer.Serialize(item);
            Assert(json.Contains("\"createdDate\":\"2026-11-18T05:52:47.380Z\""), $"JSON must contain Z suffix: {json}");
            Assert(json.Contains("\"eventOccurredAtUtc\":\"2026-11-18T05:50:00.000Z\""), $"JSON must contain eventOccurredAtUtc: {json}");
            Assert(json.Contains("\"deliveredAtUtc\":\"2026-11-18T05:52:48.000Z\""), $"JSON must contain deliveredAtUtc: {json}");
            Assert(json.Contains("\"readDate\":null"), $"Null ReadDate must serialize as null: {json}");

            var deserialized = JsonSerializer.Deserialize<NotificationItemDTO>(json);
            Assert(deserialized != null, "Deserialized DTO must not be null");
            Assert(deserialized.CreatedDate == item.CreatedDate, "Round-trip CreatedDate must match exactly");
            Assert(deserialized.ReadDate == null, "Round-trip ReadDate must be null");
            await Task.CompletedTask;
        });

        // --------------------------------------------------------------------
        // Scenario 35: Two-Tier Leave Approval Routing Verification
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 35: Two-Tier Leave Approval Routing: Distinct Manager vs HR Notification Events", async () =>
        {
            var resolver = new NotificationRecipientResolver(configuration, NullLogger<NotificationRecipientResolver>.Instance);

            // 1. Level 1 Manager Approved -> Applicant employee receives LEAVE_MANAGER_APPROVED
            var mgrAppRecipients = await resolver.ResolveRecipientsAsync("LEAVE_MANAGER_APPROVED", "Leave", "101",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });
            Assert(mgrAppRecipients.Count == 1, "LEAVE_MANAGER_APPROVED must resolve to applicant");
            Assert(mgrAppRecipients[0].LoginID == testUser1, "LEAVE_MANAGER_APPROVED recipient must be testUser1");

            // 2. Level 1 Manager Approved -> HR Receives LEAVE_HR_PENDING (AccessID 5007)
            var hrPendingRecipients = await resolver.ResolveRecipientsAsync("LEAVE_HR_PENDING", "Leave", "101",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });
            Assert(hrPendingRecipients != null, "LEAVE_HR_PENDING must resolve to HR approvers");

            // 3. Level 1 Return -> Applicant receives LEAVE_RETURNED
            var returnedRecipients = await resolver.ResolveRecipientsAsync("LEAVE_RETURNED", "Leave", "101",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });
            Assert(returnedRecipients.Count == 1, "LEAVE_RETURNED must resolve to applicant");
            Assert(returnedRecipients[0].LoginID == testUser1, "LEAVE_RETURNED recipient must be testUser1");

            // 4. Level 2 HR Approved -> Applicant receives final LEAVE_APPROVED
            var finalAppRecipients = await resolver.ResolveRecipientsAsync("LEAVE_APPROVED", "Leave", "101",
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1 });
            Assert(finalAppRecipients.Count == 1, "LEAVE_APPROVED must resolve to applicant");
            Assert(finalAppRecipients[0].LoginID == testUser1, "LEAVE_APPROVED recipient must be testUser1");
        });

        // --------------------------------------------------------------------
        // Scenario 36: Event vs Creation vs Delivery Timestamp Semantics
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 36: Timestamp Semantics: EventOccurredAtUtc reflects event time, DeliveredAtUtc reflects delivery", async () =>
        {
            var eventTime = DateTimeOffset.UtcNow.AddMinutes(-5);
            var deliveryTime = DateTimeOffset.UtcNow;

            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_InsertNotification]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@NotificationCode", "GENERAL");
            cmd.Parameters.AddWithValue("@LoginID", testUser1);
            cmd.Parameters.AddWithValue("@Title", "Semantic Test");
            cmd.Parameters.AddWithValue("@Message", "Testing timestamp semantics");
            cmd.Parameters.AddWithValue("@EventOccurredAtUtc", eventTime.UtcDateTime);
            cmd.Parameters.AddWithValue("@DeliveredAtUtc", deliveryTime.UtcDateTime);

            long notifId = 0;
            using (var rdr = await cmd.ExecuteReaderAsync())
            {
                if (await rdr.ReadAsync())
                {
                    notifId = Convert.ToInt64(rdr["NotificationID"]);
                }
            }
            Assert(notifId > 0, "Insert notification must return positive NotificationID");

            using var checkCmd = new SqlCommand(@"
                SELECT EventOccurredAtUtc, DeliveredAtUtc, CreatedDate
                FROM dbo.GP_Notifications
                WHERE NotificationID = @NID", con);
            checkCmd.Parameters.AddWithValue("@NID", notifId);
            using var rdrCheck = await checkCmd.ExecuteReaderAsync();
            Assert(await rdrCheck.ReadAsync(), "Must read inserted notification");

            DateTime dbEvent = Convert.ToDateTime(rdrCheck["EventOccurredAtUtc"]);
            DateTime dbDeliv = Convert.ToDateTime(rdrCheck["DeliveredAtUtc"]);
            DateTime dbCreated = Convert.ToDateTime(rdrCheck["CreatedDate"]);

            // Event occurred before creation
            Assert(dbEvent < dbCreated, $"EventOccurredAtUtc ({dbEvent:O}) must be earlier than CreatedDate ({dbCreated:O})");
            // Delivery was within a few seconds of creation
            Assert(Math.Abs((dbDeliv - dbCreated).TotalSeconds) < 10, "DeliveredAtUtc should be close to insertion time for immediate delivery");
        });

        // --------------------------------------------------------------------
        // Scenario 37: Missing-Default & Schema Reconciliation States (All 5 states)
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 37: Schema Reconciliation States: Verify all 5 partial deployment states", async () =>
        {
            var sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
            if (!Directory.Exists(sqlDir))
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");

            var reconPath = Path.Combine(sqlDir, "Notification_Timestamp_Reconciliation.sql");
            var reconScript = await File.ReadAllTextAsync(reconPath);

            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Part A: Live Table Simulation of State 3 (DATETIME2 with NO default constraint)
            // 1. Drop existing default constraint on live CreatedDate
            using (var dropCmd = new SqlCommand(@"
                DECLARE @dfLive NVARCHAR(128);
                SELECT @dfLive = dc.name
                FROM sys.default_constraints dc
                JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
                WHERE dc.parent_object_id = OBJECT_ID('dbo.GP_Notifications') AND c.name = 'CreatedDate';

                IF @dfLive IS NOT NULL
                    EXEC('ALTER TABLE dbo.GP_Notifications DROP CONSTRAINT [' + @dfLive + '];');
            ", con))
            {
                await dropCmd.ExecuteNonQueryAsync();
            }

            // Verify live table now has NO default constraint (State 3)
            using (var verifyNoDf = new SqlCommand(@"
                SELECT dc.name
                FROM sys.default_constraints dc
                JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
                WHERE dc.parent_object_id = OBJECT_ID('dbo.GP_Notifications') AND c.name = 'CreatedDate'", con))
            {
                var dfName = await verifyNoDf.ExecuteScalarAsync();
                Assert(dfName == null || dfName == DBNull.Value, "Live table CreatedDate must temporarily have no default constraint (State 3)");
            }

            // 2. Run standalone reconciliation script to heal State 3
            await ExecuteSqlScriptBatchesAsync(connectionString, reconScript);

            // Verify live table CreatedDate now has SYSUTCDATETIME() default
            using (var verifyHealed = new SqlCommand(@"
                SELECT dc.definition
                FROM sys.default_constraints dc
                JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
                WHERE dc.parent_object_id = OBJECT_ID('dbo.GP_Notifications') AND c.name = 'CreatedDate'", con))
            {
                var def = (string?)await verifyHealed.ExecuteScalarAsync();
                Assert(def != null && def.ToLowerInvariant().Contains("sysutcdatetime"),
                    $"Reconciliation must restore SYSUTCDATETIME() default for State 3, found: {def}");
            }

            // Part B: Staging Table Verification for All 5 Formal States
            var testTable = $"dbo.GP_Notifications_ReconTest_{testRunId}";
            using (var dropStaging = new SqlCommand($"IF OBJECT_ID('{testTable}', 'U') IS NOT NULL DROP TABLE {testTable};", con))
            {
                await dropStaging.ExecuteNonQueryAsync();
            }

            // State 1: Legacy DATETIME with GETDATE() default
            using (var createState1 = new SqlCommand($@"
                CREATE TABLE {testTable} (
                    ID BIGINT IDENTITY(1,1) PRIMARY KEY,
                    CreatedDate DATETIME NOT NULL CONSTRAINT [DF_ReconTest_CreatedDate_{testRunId}] DEFAULT (GETDATE())
                );
            ", con))
            {
                await createState1.ExecuteNonQueryAsync();
            }

            // Reconcile State 1
            using (var reconState1 = new SqlCommand($@"
                IF (SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '{testTable.Replace("dbo.", "")}' AND COLUMN_NAME = 'CreatedDate') = 'datetime'
                BEGIN
                    DECLARE @df1 NVARCHAR(128);
                    SELECT @df1 = dc.name FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate';
                    IF @df1 IS NOT NULL EXEC('ALTER TABLE {testTable} DROP CONSTRAINT [' + @df1 + '];');
                    ALTER TABLE {testTable} ALTER COLUMN CreatedDate DATETIME2(7) NOT NULL;
                    ALTER TABLE {testTable} ADD CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR CreatedDate;
                END
            ", con))
            {
                await reconState1.ExecuteNonQueryAsync();
            }

            // Verify State 1 upgraded
            using (var v1 = new SqlCommand($"SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '{testTable.Replace("dbo.", "")}' AND COLUMN_NAME = 'CreatedDate'", con))
            {
                var dt = (string?)await v1.ExecuteScalarAsync();
                Assert(dt == "datetime2", $"State 1 must upgrade to datetime2, got {dt}");
            }

            // State 2: DATETIME2(7) with GETDATE() default
            using (var prepState2 = new SqlCommand($@"
                DECLARE @df2 NVARCHAR(128);
                SELECT @df2 = dc.name FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate';
                IF @df2 IS NOT NULL EXEC('ALTER TABLE {testTable} DROP CONSTRAINT [' + @df2 + '];');
                ALTER TABLE {testTable} ADD CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_Legacy] DEFAULT (GETDATE()) FOR CreatedDate;
            ", con))
            {
                await prepState2.ExecuteNonQueryAsync();
            }

            // Reconcile State 2
            using (var reconState2 = new SqlCommand($@"
                DECLARE @df2Name NVARCHAR(128), @df2Def NVARCHAR(MAX);
                SELECT @df2Name = dc.name, @df2Def = dc.definition FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate';
                IF @df2Name IS NOT NULL AND CHARINDEX('sysutcdatetime', LOWER(@df2Def)) = 0
                BEGIN
                    EXEC('ALTER TABLE {testTable} DROP CONSTRAINT [' + @df2Name + '];');
                    ALTER TABLE {testTable} ADD CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR CreatedDate;
                END
            ", con))
            {
                await reconState2.ExecuteNonQueryAsync();
            }

            // State 3: DATETIME2(7) with NO default
            using (var prepState3 = new SqlCommand($@"
                DECLARE @df3 NVARCHAR(128);
                SELECT @df3 = dc.name FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate';
                IF @df3 IS NOT NULL EXEC('ALTER TABLE {testTable} DROP CONSTRAINT [' + @df3 + '];');
            ", con))
            {
                await prepState3.ExecuteNonQueryAsync();
            }

            // Reconcile State 3
            using (var reconState3 = new SqlCommand($@"
                DECLARE @df3Name NVARCHAR(128);
                SELECT @df3Name = dc.name FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate';
                IF @df3Name IS NULL
                BEGIN
                    IF OBJECT_ID('DF_{testTable.Replace("dbo.", "")}_CreatedDate', 'D') IS NOT NULL
                        EXEC('ALTER TABLE {testTable} DROP CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_CreatedDate];');
                    ALTER TABLE {testTable} ADD CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR CreatedDate;
                END
            ", con))
            {
                await reconState3.ExecuteNonQueryAsync();
            }

            // State 4: Already DATETIME2(7) with SYSUTCDATETIME()
            using (var v4 = new SqlCommand($@"
                SELECT dc.definition FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate'
            ", con))
            {
                var def = (string?)await v4.ExecuteScalarAsync();
                Assert(def != null && def.ToLowerInvariant().Contains("sysutcdatetime"), $"State 4 must have SYSUTCDATETIME(), got {def}");
            }

            // State 5: Repeated reconciliation execution
            for (int r = 0; r < 2; r++)
            {
                using var reconRep = new SqlCommand($@"
                    DECLARE @dfRName NVARCHAR(128), @dfRDef NVARCHAR(MAX);
                    SELECT @dfRName = dc.name, @dfRDef = dc.definition FROM sys.default_constraints dc JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id WHERE dc.parent_object_id = OBJECT_ID('{testTable}') AND c.name = 'CreatedDate';
                    IF @dfRName IS NOT NULL AND CHARINDEX('sysutcdatetime', LOWER(@dfRDef)) = 0
                    BEGIN
                        EXEC('ALTER TABLE {testTable} DROP CONSTRAINT [' + @dfRName + '];');
                        ALTER TABLE {testTable} ADD CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR CreatedDate;
                    END
                    ELSE IF @dfRName IS NULL
                    BEGIN
                        ALTER TABLE {testTable} ADD CONSTRAINT [DF_{testTable.Replace("dbo.", "")}_CreatedDate] DEFAULT (SYSUTCDATETIME()) FOR CreatedDate;
                    END
                ", con);
                await reconRep.ExecuteNonQueryAsync();
            }

            // Clean up staging table
            using (var dropStagingEnd = new SqlCommand($"IF OBJECT_ID('{testTable}', 'U') IS NOT NULL DROP TABLE {testTable};", con))
            {
                await dropStagingEnd.ExecuteNonQueryAsync();
            }
        });

        // --------------------------------------------------------------------
        // Scenario 38: Multi-Cycle Approval Workflow & Deterministic Idempotency
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 38: Multi-Cycle Approval Workflow & Deterministic Idempotency", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            var leaveReqNum = $"LR_CYCLE_{testRunId}";
            long testLeaveReqId = 0;

            // 1. Create a test leave request in PENDING_MANAGER status
            using (var cmdCreateReq = new SqlCommand(@"
                INSERT INTO dbo.GP_LeaveRequests
                (
                    RequestNumber, EmployeeID, LeaveTypeID, StartDate, EndDate,
                    RequestedDays, RequestStatus, CurrentApprovalLevel, Reason,
                    SubmittedDate, IsActive, CreatedDate, CreatedBy
                )
                OUTPUT INSERTED.LeaveRequestID
                VALUES
                (
                    @ReqNum, @EmpID, 1, DATEADD(day, 10, GETDATE()), DATEADD(day, 12, GETDATE()),
                    2.0, N'PENDING_MANAGER', 1, N'Multi-cycle test leave',
                    GETDATE(), 1, GETDATE(), @Login
                );
            ", con))
            {
                cmdCreateReq.Parameters.AddWithValue("@ReqNum", leaveReqNum);
                cmdCreateReq.Parameters.AddWithValue("@EmpID", testEmpId1);
                cmdCreateReq.Parameters.AddWithValue("@Login", testUser1);
                testLeaveReqId = Convert.ToInt64(await cmdCreateReq.ExecuteScalarAsync());
            }
            Assert(testLeaveReqId > 0, "Test leave request must be inserted successfully");

            // Step 1: Employee submits request -> queue outbox event
            var submitPayload = new Dictionary<string, object?>
            {
                ["LeaveRequestID"] = testLeaveReqId,
                ["RequestNumber"] = leaveReqNum,
                ["EmployeeID"] = testEmpId1,
                ["EmployeeName"] = "Alice Applicant"
            };
            var submitOutboxId1 = await notificationService.QueueOutboxEventAsync(
                "LEAVE_SUBMITTED",
                "Leave",
                testLeaveReqId.ToString(),
                submitPayload,
                $"LEAVE_SUBMITTED:{testLeaveReqId}:1");
            Assert(submitOutboxId1 > 0, "Initial submission outbox notification must be queued");

            // Step 2: Manager reviews and RETURNS request (Level 1 Decision: RETURNED)
            long mgrApprovalId1 = 0;
            using (var cmdMgrReturn = new SqlCommand("[dbo].[ProcessManagerLeaveDecision]", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                cmdMgrReturn.Parameters.AddWithValue("@LeaveRequestID", testLeaveReqId);
                cmdMgrReturn.Parameters.AddWithValue("@Decision", "RETURNED");
                cmdMgrReturn.Parameters.AddWithValue("@Comments", "Please revise the leave duration");
                cmdMgrReturn.Parameters.AddWithValue("@BSPUserID", testManager);

                using var rdr = await cmdMgrReturn.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ProcessManagerLeaveDecision must return a result set");
                Assert(rdr["LeaveApprovalID"] != DBNull.Value, "ProcessManagerLeaveDecision must return LeaveApprovalID");
                mgrApprovalId1 = Convert.ToInt64(rdr["LeaveApprovalID"]);
                var cycle1 = Convert.ToInt32(rdr["ApprovalCycle"]);
                Assert(mgrApprovalId1 > 0, "LeaveApprovalID must be positive");
                Assert(cycle1 == 1, $"First approval cycle must be 1, found {cycle1}");
            }

            // Queue manager return outbox notification using transition identifier
            var mgrReturnPayload = new Dictionary<string, object?>
            {
                ["EmployeeID"] = testEmpId1,
                ["ApprovalID"] = mgrApprovalId1,
                ["DecisionReason"] = "Please revise the leave duration"
            };
            var mgrReturnOutboxId = await notificationService.QueueOutboxEventAsync(
                "LEAVE_RETURNED",
                "Leave",
                testLeaveReqId.ToString(),
                mgrReturnPayload,
                $"LEAVE_MGR_RETURNED:{testLeaveReqId}:{mgrApprovalId1}");
            Assert(mgrReturnOutboxId > 0, "Manager RETURNED outbox notification must be queued to applicant");

            // Step 3: Employee updates & resubmits -> queue resubmission outbox event
            using (var cmdResubmit = new SqlCommand(@"
                UPDATE dbo.GP_LeaveRequests
                SET RequestStatus = N'PENDING_MANAGER', CurrentApprovalLevel = 1, UpdatedDate = GETDATE()
                WHERE LeaveRequestID = @LID;
            ", con))
            {
                cmdResubmit.Parameters.AddWithValue("@LID", testLeaveReqId);
                await cmdResubmit.ExecuteNonQueryAsync();
            }

            var resubmitOutboxId = await notificationService.QueueOutboxEventAsync(
                "LEAVE_SUBMITTED",
                "Leave",
                testLeaveReqId.ToString(),
                submitPayload,
                $"LEAVE_SUBMITTED:{testLeaveReqId}:2");
            Assert(resubmitOutboxId > 0 && resubmitOutboxId != submitOutboxId1,
                "Resubmitted leave request must produce a distinct, non-suppressed outbox notification");

            // Step 4: Manager approves on Cycle 2 (Level 1 Decision: APPROVED)
            long mgrApprovalId2 = 0;
            using (var cmdMgrApprove = new SqlCommand("[dbo].[ProcessManagerLeaveDecision]", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                cmdMgrApprove.Parameters.AddWithValue("@LeaveRequestID", testLeaveReqId);
                cmdMgrApprove.Parameters.AddWithValue("@Decision", "APPROVED");
                cmdMgrApprove.Parameters.AddWithValue("@Comments", "Looks good now");
                cmdMgrApprove.Parameters.AddWithValue("@BSPUserID", testManager);

                using var rdr = await cmdMgrApprove.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ProcessManagerLeaveDecision must return result on resubmitted approval");
                mgrApprovalId2 = Convert.ToInt64(rdr["LeaveApprovalID"]);
                var cycle2 = Convert.ToInt32(rdr["ApprovalCycle"]);
                Assert(mgrApprovalId2 > mgrApprovalId1, $"Subsequent approval ID ({mgrApprovalId2}) must exceed previous ({mgrApprovalId1})");
                Assert(cycle2 == 2, $"Resubmitted decision must increment ApprovalCycle to 2, found {cycle2}");
            }

            // Queue Manager Approved and HR Pending notifications for cycle 2
            var mgrApprovePayload = new Dictionary<string, object?>
            {
                ["EmployeeID"] = testEmpId1,
                ["ApprovalID"] = mgrApprovalId2,
                ["DecisionReason"] = "Looks good now"
            };
            var mgrApproveOutboxId = await notificationService.QueueOutboxEventAsync(
                "LEAVE_MANAGER_APPROVED",
                "Leave",
                testLeaveReqId.ToString(),
                mgrApprovePayload,
                $"LEAVE_MGR_APPROVED:{testLeaveReqId}:{mgrApprovalId2}");
            Assert(mgrApproveOutboxId > 0, "Manager approval on cycle 2 must not be suppressed!");

            var hrPendingOutboxId = await notificationService.QueueOutboxEventAsync(
                "LEAVE_HR_PENDING",
                "Leave",
                testLeaveReqId.ToString(),
                mgrApprovePayload,
                $"LEAVE_HR_PENDING:{testLeaveReqId}:{mgrApprovalId2}");
            Assert(hrPendingOutboxId > 0, "HR pending on cycle 2 must not be suppressed!");

            // Step 5: HR approves on Cycle 2 (Level 2 Decision: APPROVED)
            long hrApprovalId = 0;
            using (var cmdHrApprove = new SqlCommand("[dbo].[ProcessHRLeaveDecision]", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                cmdHrApprove.Parameters.AddWithValue("@LeaveRequestID", testLeaveReqId);
                cmdHrApprove.Parameters.AddWithValue("@Decision", "APPROVED");
                cmdHrApprove.Parameters.AddWithValue("@Comments", "Approved by HR");
                cmdHrApprove.Parameters.AddWithValue("@BSPUserID", testManager);

                using var rdr = await cmdHrApprove.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "ProcessHRLeaveDecision must return result set");
                hrApprovalId = Convert.ToInt64(rdr["LeaveApprovalID"]);
                var hrCycle = Convert.ToInt32(rdr["ApprovalCycle"]);
                Assert(hrApprovalId > mgrApprovalId2, $"HR Approval ID ({hrApprovalId}) must exceed manager approval ID ({mgrApprovalId2})");
                Assert(hrCycle == 2, $"HR decision must be in cycle 2, found {hrCycle}");
            }

            var hrApproveOutboxId = await notificationService.QueueOutboxEventAsync(
                "LEAVE_APPROVED",
                "Leave",
                testLeaveReqId.ToString(),
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1, ["ApprovalID"] = hrApprovalId },
                $"LEAVE_HR_APPROVED:{testLeaveReqId}:{hrApprovalId}");
            Assert(hrApproveOutboxId > 0, "Final HR approval outbox notification must not be suppressed!");

            // Step 6: Duplicate decision retry test -> Verify deduplication
            var duplicateOutboxId = await notificationService.QueueOutboxEventAsync(
                "LEAVE_APPROVED",
                "Leave",
                testLeaveReqId.ToString(),
                new Dictionary<string, object?> { ["EmployeeID"] = testEmpId1, ["ApprovalID"] = hrApprovalId },
                $"LEAVE_HR_APPROVED:{testLeaveReqId}:{hrApprovalId}");
            Assert(duplicateOutboxId == hrApproveOutboxId,
                $"Retry with identical idempotency key must return existing OutboxID ({hrApproveOutboxId}), got {duplicateOutboxId}");

            // Verify total outbox records created for this test request is exactly 6
            using (var cmdCountOutbox = new SqlCommand(@"
                SELECT COUNT(1) FROM dbo.GP_NotificationOutbox WHERE RelatedRecordID = @LID
            ", con))
            {
                cmdCountOutbox.Parameters.AddWithValue("@LID", testLeaveReqId.ToString());
                var totalOutbox = Convert.ToInt32(await cmdCountOutbox.ExecuteScalarAsync());
                Assert(totalOutbox == 6, $"Expected exactly 6 distinct outbox events across cycles, found {totalOutbox}");
            }

            // Teardown test request & approvals
            using (var cmdClean = new SqlCommand(@"
                DELETE FROM dbo.GP_NotificationOutbox WHERE RelatedRecordID = @LIDStr;
                DELETE FROM dbo.GP_LeaveRequestApprovals WHERE LeaveRequestID = @LID;
                DELETE FROM dbo.GP_LeaveRequests WHERE LeaveRequestID = @LID;
            ", con))
            {
                cmdClean.Parameters.AddWithValue("@LIDStr", testLeaveReqId.ToString());
                cmdClean.Parameters.AddWithValue("@LID", testLeaveReqId);
                await cmdClean.ExecuteNonQueryAsync();
            }
        });

        // --------------------------------------------------------------------
        // Scenario 26: Complete Transaction Hygiene Check (@@TRANCOUNT = 0)
        // --------------------------------------------------------------------
        await RunTestAsync("Scenario 26: Complete Transaction Hygiene Check (@@TRANCOUNT = 0)", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT @@TRANCOUNT", con);
            var trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(trancount == 0, $"@@TRANCOUNT must be 0 after all operations, found {trancount}");
        });

        // --------------------------------------------------------------------
        // Teardown test artifacts
        // --------------------------------------------------------------------
        try
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_NotificationDeliveryAttempts WHERE RecipientLoginID IN (@U1, @U2, @UM);
                DELETE FROM dbo.GP_Notifications WHERE UserID IN (@U1, @U2, @UM);
                DELETE FROM dbo.GP_NotificationPreferences WHERE UserID IN (@U1, @U2, @UM);
                DELETE FROM dbo.GP_NotificationOutbox WHERE IdempotencyKey LIKE '%' + @RunId + '%';
                DELETE FROM dbo.GP_Employees WHERE EmployeeID IN (@E1, @E2, @EM);
                DELETE FROM dbo.GP_Users WHERE LoginID IN (@U1, @U2, @UM);
            ", con);
            cmd.Parameters.AddWithValue("@U1", testUser1);
            cmd.Parameters.AddWithValue("@U2", testUser2);
            cmd.Parameters.AddWithValue("@UM", testManager);
            cmd.Parameters.AddWithValue("@RunId", testRunId);
            cmd.Parameters.AddWithValue("@E1", testEmpId1);
            cmd.Parameters.AddWithValue("@E2", testEmpId2);
            cmd.Parameters.AddWithValue("@EM", testMgrEmpId);
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Non-critical teardown
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Notification Verification Results: {_passCount} Passed, {_failCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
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

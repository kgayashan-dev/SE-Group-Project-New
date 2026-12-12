using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Focused end-to-end verification suite for Payroll Workflow Notifications:
/// 1. Successful batch calculation (PAYROLL_CALCULATED)
/// 2. Calculation failure / error alert (PAYROLL_CALCULATION_FAILED)
/// 3. Attendance correction request (HR AccessID 6006 only) & approval/return (Employee LoginID)
/// 4. Payroll record finalization (PAYROLL_RECORD_FINALIZED)
/// 5. Period finalization (PAYROLL_FINALIZED)
/// 6. Unread count, paged delivery (Bell / Notifications page), read state, timestamps, and deep links.
/// Uses isolated test data and cleans up all artifacts without touching live payroll.
/// </summary>
public static class PayrollWorkflowNotificationVerifier
{
    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        int passed = 0;
        int failed = 0;
        var failures = new List<string>();

        void Pass(string name)
        {
            Console.WriteLine($"   [PASS] {name}");
            passed++;
        }

        void Fail(string name, string reason)
        {
            Console.WriteLine($"   [FAIL] {name} - {reason}");
            failed++;
            failures.Add($"{name}: {reason}");
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Payroll Workflow Notification Verification Suite");
        Console.WriteLine("==================================================================");

        var dba = new DBAccess(configuration);
        var auditService = new AuditTrailService(configuration, new Microsoft.AspNetCore.Http.HttpContextAccessor(), NullLogger<AuditTrailService>.Instance);
        var policyService = new NotificationPolicyService(configuration, NullLogger<NotificationPolicyService>.Instance);
        var resolver = new NotificationRecipientResolver(configuration, NullLogger<NotificationRecipientResolver>.Instance);
        var renderer = new NotificationTemplateRenderer();
        var notificationService = new NotificationService(
            configuration,
            resolver,
            renderer,
            policyService,
            null,
            auditService,
            NullLogger<NotificationService>.Instance);

        var runId = Guid.NewGuid().ToString("N")[..8];
        var payrollLoginId = Guid.NewGuid().ToString().ToUpperInvariant();
        var hrLoginId = Guid.NewGuid().ToString().ToUpperInvariant();
        var empLoginId = Guid.NewGuid().ToString().ToUpperInvariant();
        var mgrLoginId = Guid.NewGuid().ToString().ToUpperInvariant();
        var createdOutboxIds = new List<long>();
        var createdNotifIds = new List<long>();
        int? testEmpId = null;
        int? testMgrId = null;
        int? testHrEmpId = null;
        int? testPayrollEmpId = null;

        try
        {
            using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();

            // 1. Create isolated test users & employees (Payroll Officer 7001, HR Approver 6006, Manager without 6006, Employee)
            Console.WriteLine("-> Running: 1. Setup isolated test users and access grants...");
            try
            {
                async Task<(string LoginId, int EmpId)> CreateTestUserAsync(string prefix, int? managerEmpId, int? grantAccessId)
                {
                    var loginId = Guid.NewGuid().ToString().ToUpperInvariant();
                    var userName = $"{prefix}_{runId}";
                    var empNum = $"T{prefix[..2].ToUpperInvariant()}{runId[..5]}";

                    using (var cmdU = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Users] ([LoginID], [UserName], [FullName], [PasswordHash], [Email], [IsActive])
                        VALUES (@LoginID, @UserName, @FullName, 'TestHash!', @Email, 1);", conn))
                    {
                        cmdU.Parameters.AddWithValue("@LoginID", loginId);
                        cmdU.Parameters.AddWithValue("@UserName", userName);
                        cmdU.Parameters.AddWithValue("@FullName", $"{prefix} Test {runId}");
                        cmdU.Parameters.AddWithValue("@Email", $"{userName}@test.local");
                        await cmdU.ExecuteNonQueryAsync();
                    }

                    int empId;
                    using (var cmdE = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_Employees] ([EmployeeNumber], [FirstName], [LastName], [DisplayName], [Email], [LoginID], [ManagerEmployeeID], [IsActive])
                        OUTPUT INSERTED.[EmployeeID]
                        VALUES (@EmpNum, @Prefix, 'TestUser', @Display, @Email, @LoginID, @MgrID, 1);", conn))
                    {
                        cmdE.Parameters.AddWithValue("@EmpNum", empNum);
                        cmdE.Parameters.AddWithValue("@Prefix", prefix);
                        cmdE.Parameters.AddWithValue("@Display", $"{prefix} Test {runId}");
                        cmdE.Parameters.AddWithValue("@Email", $"{userName}@test.local");
                        cmdE.Parameters.AddWithValue("@LoginID", loginId);
                        cmdE.Parameters.AddWithValue("@MgrID", (object?)managerEmpId ?? DBNull.Value);
                        empId = Convert.ToInt32(await cmdE.ExecuteScalarAsync());
                    }

                    if (grantAccessId.HasValue)
                    {
                        using var cmdA = new SqlCommand(@"
                            INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive])
                            VALUES (@LoginID, @AccessID, 1);", conn);
                        cmdA.Parameters.AddWithValue("@LoginID", loginId);
                        cmdA.Parameters.AddWithValue("@AccessID", grantAccessId.Value);
                        await cmdA.ExecuteNonQueryAsync();
                    }

                    return (loginId, empId);
                }

                (payrollLoginId, testPayrollEmpId) = await CreateTestUserAsync("Payroll", null, 7001);
                (hrLoginId, testHrEmpId) = await CreateTestUserAsync("HRApprover", null, 6006);
                (mgrLoginId, testMgrId) = await CreateTestUserAsync("Manager", null, null);
                (empLoginId, testEmpId) = await CreateTestUserAsync("Employee", testMgrId, 6004);

                Pass("1. Setup isolated test users and access grants");
            }
            catch (Exception ex)
            {
                Fail("1. Setup isolated test users and access grants", ex.Message);
                return 1;
            }

            try
            {
                // 2. Successful Calculation (PAYROLL_CALCULATED)
                Console.WriteLine("-> Running: 2. Successful payroll calculation notification & delivery...");
                try
                {
                    int unreadBefore = await notificationService.GetUnreadCountAsync(payrollLoginId);
                    var outboxId = await notificationService.QueueOutboxEventAsync(
                        "PAYROLL_CALCULATED",
                        "Payroll",
                        "9901",
                        new Dictionary<string, object?>
                        {
                            ["PayrollPeriodID"] = 9901,
                            ["PeriodName"] = $"December 2099 Test ({runId})",
                            ["EmployeeCount"] = 5
                        },
                        $"TEST_PAYROLL_CALC_{runId}");
                    createdOutboxIds.Add(outboxId);

                    await notificationService.ProcessOutboxBatchAsync(50);

                    var paged = await notificationService.GetUserNotificationsPagedAsync(payrollLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    var item = paged.Items.FirstOrDefault(n => n.NotificationType == "PAYROLL_CALCULATED" && n.Message.Contains(runId));
                    if (item == null) throw new Exception("PAYROLL_CALCULATED notification was not delivered to payroll officer.");
                    createdNotifIds.Add(item.NotificationID);

                    if (!item.Message.Contains("5 employee(s)") || !item.Message.Contains($"December 2099 Test ({runId})"))
                        throw new Exception($"Unexpected message: {item.Message}");
                    if (item.NavigationURL != "/main/payroll/process?periodId=9901")
                        throw new Exception($"Unexpected NavigationURL: {item.NavigationURL}");
                    if (item.EventOccurredAtUtc == default)
                        throw new Exception("EventOccurredAtUtc was not populated.");

                    int unreadAfter = await notificationService.GetUnreadCountAsync(payrollLoginId);
                    if (unreadAfter != unreadBefore + 1)
                        throw new Exception($"Expected unread count {unreadBefore + 1}, got {unreadAfter}");

                    // Verify MarkAsRead updates read state and unread count
                    var marked = await notificationService.MarkAsReadAsync(item.NotificationID, payrollLoginId);
                    if (!marked) throw new Exception("MarkAsReadAsync returned false.");
                    int unreadAfterRead = await notificationService.GetUnreadCountAsync(payrollLoginId);
                    if (unreadAfterRead != unreadBefore)
                        throw new Exception($"Expected unread count to return to {unreadBefore} after read, got {unreadAfterRead}");

                    Pass("2. Successful payroll calculation notification & delivery");
                }
                catch (Exception ex)
                {
                    Fail("2. Successful payroll calculation notification & delivery", ex.Message);
                }

                // 3. Calculation Failure (PAYROLL_CALCULATION_FAILED)
                Console.WriteLine("-> Running: 3. Calculation failure notification...");
                try
                {
                    var outboxId = await notificationService.QueueOutboxEventAsync(
                        "PAYROLL_CALCULATION_FAILED",
                        "Payroll",
                        "9901",
                        new Dictionary<string, object?>
                        {
                            ["PayrollPeriodID"] = 9901,
                            ["PeriodName"] = $"December 2099 Test ({runId})",
                            ["ErrorSummary"] = $"2 employee(s) failed ({runId})."
                        },
                        $"TEST_PAYROLL_FAIL_{runId}");
                    createdOutboxIds.Add(outboxId);

                    await notificationService.ProcessOutboxBatchAsync(50);

                    var paged = await notificationService.GetUserNotificationsPagedAsync(payrollLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    var item = paged.Items.FirstOrDefault(n => n.NotificationType == "PAYROLL_CALCULATION_FAILED" && n.Message.Contains(runId));
                    if (item == null) throw new Exception("PAYROLL_CALCULATION_FAILED notification was not delivered.");
                    createdNotifIds.Add(item.NotificationID);

                    if (item.Priority != "HIGH") throw new Exception($"Expected HIGH priority, got {item.Priority}");
                    if (item.NavigationURL != "/main/payroll/process?periodId=9901")
                        throw new Exception($"Unexpected NavigationURL: {item.NavigationURL}");

                    Pass("3. Calculation failure notification");
                }
                catch (Exception ex)
                {
                    Fail("3. Calculation failure notification", ex.Message);
                }

                // 4. Attendance Correction Request & Approval (HR-only 6006 + Employee LoginID)
                Console.WriteLine("-> Running: 4. Attendance correction request & HR approval notifications...");
                try
                {
                    var submitOutboxId = await notificationService.QueueOutboxEventAsync(
                        "ATTENDANCE_CORRECTION_SUBMITTED",
                        "Attendance",
                        "88001",
                        new Dictionary<string, object?>
                        {
                            ["AttendanceCorrectionID"] = 88001,
                            ["CorrectionRequestNumber"] = $"ACR-TEST-{runId}",
                            ["EmployeeID"] = testEmpId!.Value,
                            ["EmployeeName"] = $"Employee Test {runId}",
                            ["AttendanceDate"] = "2099-01-10"
                        },
                        $"TEST_ATT_SUB_{runId}");
                    createdOutboxIds.Add(submitOutboxId);

                    var approveOutboxId = await notificationService.QueueOutboxEventAsync(
                        "ATTENDANCE_CORRECTION_APPROVED",
                        "Attendance",
                        "88001",
                        new Dictionary<string, object?>
                        {
                            ["AttendanceCorrectionID"] = 88001,
                            ["CorrectionRequestNumber"] = $"ACR-TEST-{runId}",
                            ["EmployeeID"] = testEmpId!.Value,
                            ["AttendanceDate"] = "2099-01-10"
                        },
                        $"TEST_ATT_APP_{runId}");
                    createdOutboxIds.Add(approveOutboxId);

                    await notificationService.ProcessOutboxBatchAsync(50);

                    // HR (6006) MUST receive SUBMITTED
                    var hrPaged = await notificationService.GetUserNotificationsPagedAsync(hrLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    var hrItem = hrPaged.Items.FirstOrDefault(n => n.NotificationType == "ATTENDANCE_CORRECTION_SUBMITTED" && n.Message.Contains(runId));
                    if (hrItem == null) throw new Exception("HR approver (AccessID 6006) did not receive ATTENDANCE_CORRECTION_SUBMITTED.");
                    createdNotifIds.Add(hrItem.NotificationID);
                    if (hrItem.NavigationURL != "/main/attendance/correction-approvals?requestId=88001")
                        throw new Exception($"Unexpected HR NavigationURL: {hrItem.NavigationURL}");

                    // Manager without 6006 MUST NOT receive SUBMITTED
                    var mgrPaged = await notificationService.GetUserNotificationsPagedAsync(mgrLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    if (mgrPaged.Items.Any(n => n.NotificationType == "ATTENDANCE_CORRECTION_SUBMITTED" && n.Message.Contains(runId)))
                        throw new Exception("Manager without AccessID 6006 should NOT receive ATTENDANCE_CORRECTION_SUBMITTED.");

                    // Employee MUST receive APPROVED with valid LoginID and deep link
                    var empPaged = await notificationService.GetUserNotificationsPagedAsync(empLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    var empItem = empPaged.Items.FirstOrDefault(n => n.NotificationType == "ATTENDANCE_CORRECTION_APPROVED" && n.Message.Contains(runId));
                    if (empItem == null) throw new Exception("Employee did not receive ATTENDANCE_CORRECTION_APPROVED.");
                    createdNotifIds.Add(empItem.NotificationID);
                    if (empItem.NavigationURL != "/main/attendance/my-corrections?requestId=88001")
                        throw new Exception($"Unexpected Employee NavigationURL: {empItem.NavigationURL}");

                    Pass("4. Attendance correction request & HR approval notifications");
                }
                catch (Exception ex)
                {
                    Fail("4. Attendance correction request & HR approval notifications", ex.Message);
                }

                // 5. Payroll Record Finalization (PAYROLL_RECORD_FINALIZED)
                Console.WriteLine("-> Running: 5. Payroll record finalization notification...");
                try
                {
                    var outboxId = await notificationService.QueueOutboxEventAsync(
                        "PAYROLL_RECORD_FINALIZED",
                        "Payroll",
                        "30872",
                        new Dictionary<string, object?>
                        {
                            ["PayrollPeriodID"] = 9901,
                            ["PayrollRecordID"] = 30872,
                            ["PeriodName"] = $"December 2099 Test ({runId})",
                            ["EmployeeName"] = "N. Perera",
                            ["EmployeeNumber"] = "EMP00002"
                        },
                        $"TEST_PAYROLL_REC_FIN_{runId}");
                    createdOutboxIds.Add(outboxId);

                    await notificationService.ProcessOutboxBatchAsync(50);

                    var paged = await notificationService.GetUserNotificationsPagedAsync(payrollLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    var item = paged.Items.FirstOrDefault(n => n.NotificationType == "PAYROLL_RECORD_FINALIZED" && n.Message.Contains(runId));
                    if (item == null) throw new Exception("PAYROLL_RECORD_FINALIZED notification was not delivered.");
                    createdNotifIds.Add(item.NotificationID);

                    if (!item.Message.Contains("#30872") || !item.Message.Contains("N. Perera"))
                        throw new Exception($"Unexpected message: {item.Message}");
                    if (item.NavigationURL != "/main/payroll/process?periodId=9901&recordId=30872")
                        throw new Exception($"Unexpected NavigationURL: {item.NavigationURL}");

                    Pass("5. Payroll record finalization notification");
                }
                catch (Exception ex)
                {
                    Fail("5. Payroll record finalization notification", ex.Message);
                }

                // 6. Period Finalization (PAYROLL_FINALIZED)
                Console.WriteLine("-> Running: 6. Payroll period finalization notification...");
                try
                {
                    var outboxId = await notificationService.QueueOutboxEventAsync(
                        "PAYROLL_FINALIZED",
                        "Payroll",
                        "9901",
                        new Dictionary<string, object?>
                        {
                            ["PayrollPeriodID"] = 9901,
                            ["PeriodName"] = $"December 2099 Test ({runId})"
                        },
                        $"TEST_PAYROLL_PERIOD_FIN_{runId}");
                    createdOutboxIds.Add(outboxId);

                    await notificationService.ProcessOutboxBatchAsync(50);

                    var paged = await notificationService.GetUserNotificationsPagedAsync(payrollLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 10 });
                    var item = paged.Items.FirstOrDefault(n => n.NotificationType == "PAYROLL_FINALIZED" && n.Message.Contains(runId));
                    if (item == null) throw new Exception("PAYROLL_FINALIZED notification was not delivered.");
                    createdNotifIds.Add(item.NotificationID);

                    if (item.NavigationURL != "/main/payroll/process?periodId=9901")
                        throw new Exception($"Unexpected NavigationURL: {item.NavigationURL}");

                    Pass("6. Payroll period finalization notification");
                }
                catch (Exception ex)
                {
                    Fail("6. Payroll period finalization notification", ex.Message);
                }
            }
            finally
            {
                // Cleanup all test notifications, delivery logs, outbox rows, and test accounts
                var testLogins = new[] { payrollLoginId, hrLoginId, empLoginId, mgrLoginId };
                foreach (var lid in testLogins)
                {
                    using var cmdDelLogs = new SqlCommand(@"
                        DELETE dl FROM [dbo].[GP_NotificationDeliveryAttempts] dl
                        INNER JOIN [dbo].[GP_Notifications] n ON dl.[NotificationID] = n.[NotificationID]
                        WHERE n.[LoginID] = @LoginID;", conn);
                    cmdDelLogs.Parameters.AddWithValue("@LoginID", lid);
                    await cmdDelLogs.ExecuteNonQueryAsync();

                    using var cmdDelNotifs = new SqlCommand("DELETE FROM [dbo].[GP_Notifications] WHERE [LoginID] = @LoginID;", conn);
                    cmdDelNotifs.Parameters.AddWithValue("@LoginID", lid);
                    await cmdDelNotifs.ExecuteNonQueryAsync();

                    using var cmdDelAccess = new SqlCommand("DELETE FROM [dbo].[GP_UserSpecificAccess] WHERE [LoginID] = @LoginID;", conn);
                    cmdDelAccess.Parameters.AddWithValue("@LoginID", lid);
                    await cmdDelAccess.ExecuteNonQueryAsync();
                }

                foreach (var oid in createdOutboxIds.Where(id => id > 0))
                {
                    using var cmdDelDL = new SqlCommand("DELETE FROM [dbo].[GP_NotificationDeliveryAttempts] WHERE [OutboxID] = @OutboxID;", conn);
                    cmdDelDL.Parameters.AddWithValue("@OutboxID", oid);
                    await cmdDelDL.ExecuteNonQueryAsync();

                    using var cmdDelO = new SqlCommand("DELETE FROM [dbo].[GP_NotificationOutbox] WHERE [OutboxID] = @OutboxID;", conn);
                    cmdDelO.Parameters.AddWithValue("@OutboxID", oid);
                    await cmdDelO.ExecuteNonQueryAsync();
                }

                // Also clean up any other notifications emitted to real users during this test run (matching runId)
                using (var cmdDelRun = new SqlCommand(@"
                    DELETE dl FROM [dbo].[GP_NotificationDeliveryAttempts] dl
                    INNER JOIN [dbo].[GP_Notifications] n ON dl.[NotificationID] = n.[NotificationID]
                    WHERE n.[Message] LIKE @Pattern;", conn))
                {
                    cmdDelRun.Parameters.AddWithValue("@Pattern", $"%{runId}%");
                    await cmdDelRun.ExecuteNonQueryAsync();
                }
                using (var cmdDelRunN = new SqlCommand("DELETE FROM [dbo].[GP_Notifications] WHERE [Message] LIKE @Pattern;", conn))
                {
                    cmdDelRunN.Parameters.AddWithValue("@Pattern", $"%{runId}%");
                    await cmdDelRunN.ExecuteNonQueryAsync();
                }

                foreach (var empId in new[] { testEmpId, testMgrId, testHrEmpId, testPayrollEmpId }.Where(id => id.HasValue))
                {
                    using var cmdDelE = new SqlCommand("DELETE FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmpID;", conn);
                    cmdDelE.Parameters.AddWithValue("@EmpID", empId!.Value);
                    await cmdDelE.ExecuteNonQueryAsync();
                }

                foreach (var lid in testLogins)
                {
                    using var cmdDelU = new SqlCommand("DELETE FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID;", conn);
                    cmdDelU.Parameters.AddWithValue("@LoginID", lid);
                    await cmdDelU.ExecuteNonQueryAsync();
                }
            }
        }
        catch (Exception ex)
        {
            Fail("Suite execution", ex.Message);
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Payroll Workflow Notification Suite Complete: {passed} Passed, {failed} Failed");
        Console.WriteLine("==================================================================");
        if (failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in failures) Console.WriteLine($"  - {f}");
        }

        return failed > 0 ? 1 : 0;
    }
}

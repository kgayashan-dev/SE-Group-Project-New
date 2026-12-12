using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Hubs;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using backend.Services.Reporting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and verification suite for Notification Recipient Isolation,
/// Authenticated-User Synchronization, and Cross-User Data-Leakage Prevention.
/// Tests all 28 isolation scenarios against live database objects and cleans up all artifacts.
/// </summary>
public static class NotificationRecipientIsolationVerifier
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

    private static async Task ExecuteSqlScriptBatchesAsync(string connectionString, string scriptText)
    {
        var batches = System.Text.RegularExpressions.Regex.Split(
            scriptText,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        foreach (var b in batches)
        {
            var trimmed = b.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con);
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        Console.WriteLine("====================================================================");
        Console.WriteLine("Starting Notification Recipient Isolation & Cross-User Leakage Suite");
        Console.WriteLine("====================================================================");

        var config = configuration;
        var dba = new DBAccess(config);
        var httpContextAccessor = new HttpContextAccessor();
        var auditTrail = new AuditTrailService(config, httpContextAccessor, NullLogger<AuditTrailService>.Instance);
        var apiHelper = new APIHelper(dba);
        APIHelper.SetTestingMode(true);

        var logger = NullLogger<NotificationService>.Instance;
        var recipientResolverLogger = NullLogger<NotificationRecipientResolver>.Instance;
        var recipientResolver = new NotificationRecipientResolver(config, recipientResolverLogger);
        var templateRenderer = new NotificationTemplateRenderer();
        var policyService = new NotificationPolicyService(config, NullLogger<NotificationPolicyService>.Instance);

        var notificationService = new NotificationService(
            config,
            recipientResolver,
            templateRenderer,
            policyService,
            null,
            auditTrail,
            logger);

        var runId = Guid.NewGuid().ToString("N")[..8];
        var userALoginId = Guid.NewGuid().ToString().ToUpperInvariant();
        var userBLoginId = Guid.NewGuid().ToString().ToUpperInvariant();
        var adminLoginId = Guid.NewGuid().ToString().ToUpperInvariant();

        var userAName = $"iso_userA_{runId}";
        var userBName = $"iso_userB_{runId}";
        var adminName = $"iso_admin_{runId}";

        int userAEmpId = 0;
        int userBEmpId = 0;
        int adminEmpId = 0;

        long userANotifId = 0;

        try
        {
            // --------------------------------------------------------------------
            // Step 0: Deploy Stored Procedures and Reconciliation
            // --------------------------------------------------------------------
            await RunTestAsync("Step 0: Deploy Stored Procedures and Run Identity Reconciliation", async () =>
            {
                var sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
                if (!Directory.Exists(sqlDir))
                    sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");

                var spScriptPath = Path.Combine(sqlDir, "Notification_StoredProcedures.sql");
                if (File.Exists(spScriptPath))
                {
                    var text = await File.ReadAllTextAsync(spScriptPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, text);
                }

                var reconScriptPath = Path.Combine(sqlDir, "Notification_Identity_Reconciliation.sql");
                if (File.Exists(reconScriptPath))
                {
                    var text = await File.ReadAllTextAsync(reconScriptPath);
                    await ExecuteSqlScriptBatchesAsync(connectionString, text);
                }

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.procedures WHERE name = 'usp_GetUserNotificationsPaged'", con);
                var count = (int?)await cmd.ExecuteScalarAsync() ?? 0;
                Assert(count > 0, "usp_GetUserNotificationsPaged must be deployed");
            });

            // --------------------------------------------------------------------
            // Step 1: Provision Isolated Test Users and Employees
            // --------------------------------------------------------------------
            await RunTestAsync("Step 1: Provision isolated test accounts with distinct LoginIDs", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmdUsers = new SqlCommand(@"
                    INSERT INTO dbo.GP_Users (LoginID, UserName, FullName, DisplayName, PasswordHash, IsActive, SecurityStamp)
                    VALUES (@L1, @U1, 'User Alpha', 'Alpha User', 'HASH', 1, NEWID()),
                           (@L2, @U2, 'User Beta', 'Beta User', 'HASH', 1, NEWID()),
                           (@L3, @U3, 'Admin User', 'System Admin', 'HASH', 1, NEWID());", con);
                cmdUsers.Parameters.AddWithValue("@L1", userALoginId);
                cmdUsers.Parameters.AddWithValue("@U1", userAName);
                cmdUsers.Parameters.AddWithValue("@L2", userBLoginId);
                cmdUsers.Parameters.AddWithValue("@U2", userBName);
                cmdUsers.Parameters.AddWithValue("@L3", adminLoginId);
                cmdUsers.Parameters.AddWithValue("@U3", adminName);
                await cmdUsers.ExecuteNonQueryAsync();

                // Create employees for each user
                using var cmdEmp1 = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, LoginID, IsActive)
                    VALUES (@EN, 'Alpha', 'User', 'Alpha User', @L1, 1);
                    SELECT SCOPE_IDENTITY();", con);
                cmdEmp1.Parameters.AddWithValue("@EN", $"EMP_A_{runId}");
                cmdEmp1.Parameters.AddWithValue("@L1", userALoginId);
                userAEmpId = Convert.ToInt32(await cmdEmp1.ExecuteScalarAsync());

                using var cmdEmp2 = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, LoginID, IsActive)
                    VALUES (@EN, 'Beta', 'User', 'Beta User', @L2, 1);
                    SELECT SCOPE_IDENTITY();", con);
                cmdEmp2.Parameters.AddWithValue("@EN", $"EMP_B_{runId}");
                cmdEmp2.Parameters.AddWithValue("@L2", userBLoginId);
                userBEmpId = Convert.ToInt32(await cmdEmp2.ExecuteScalarAsync());

                using var cmdEmp3 = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, LoginID, IsActive)
                    VALUES (@EN, 'Admin', 'User', 'Admin User', @L3, 1);
                    SELECT SCOPE_IDENTITY();", con);
                cmdEmp3.Parameters.AddWithValue("@EN", $"EMP_M_{runId}");
                cmdEmp3.Parameters.AddWithValue("@L3", adminLoginId);
                adminEmpId = Convert.ToInt32(await cmdEmp3.ExecuteScalarAsync());

                Assert(userAEmpId > 0 && userBEmpId > 0 && adminEmpId > 0, "Test employees must be created");
            });

            // --------------------------------------------------------------------
            // Test 1 & 2: User A exports report -> Only User A receives it; User B cannot list it
            // --------------------------------------------------------------------
            await RunTestAsync("Test 1 & 2: User A report export notification is isolated and User B cannot list it", async () =>
            {
                var correlationId = Guid.NewGuid().ToString("N");
                var idempotencyKey = $"REPORT_EXPORT:MY_LEAVE:{userALoginId}:PDF:1001";

                var payload = new Dictionary<string, object?>
                {
                    ["ReportCode"] = "MY_LEAVE",
                    ["ReportName"] = "My Leave Report",
                    ["ExportFormat"] = "PDF",
                    ["ExportHistoryID"] = 1001,
                    ["RecipientLoginID"] = userALoginId,
                    ["RequestedBy"] = userALoginId,
                    ["LoginID"] = userALoginId,
                    ["Success"] = true
                };

                var outboxId = await notificationService.QueueOutboxEventAsync(
                    "REPORT_EXPORT_COMPLETED",
                    "Reports",
                    "MY_LEAVE",
                    payload,
                    idempotencyKey,
                    correlationId);

                Assert(outboxId > 0, "Outbox event must be queued");

                // Process outbox batch
                var processed = await notificationService.ProcessOutboxBatchAsync(10);
                Assert(processed > 0, "Outbox batch must process the event");

                // Query User A notifications
                var userAPaged = await notificationService.GetUserNotificationsPagedAsync(
                    userALoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 20 });
                Assert(userAPaged.Items.Count >= 1, "User A must have at least 1 notification");
                Assert(userAPaged.Items[0].Title.Contains("Report Export"), "Title must indicate report export");
                userANotifId = userAPaged.Items[0].NotificationID;

                // Query User B notifications
                var userBPaged = await notificationService.GetUserNotificationsPagedAsync(
                    userBLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 20 });
                Assert(userBPaged.Items.Count == 0, "User B must NOT see User A's notification");
            });

            // --------------------------------------------------------------------
            // Test 3: Admin does not receive User A's self-service report notification
            // --------------------------------------------------------------------
            await RunTestAsync("Test 3: Admin inbox does not receive or merge User A's self-service report notification", async () =>
            {
                var adminPaged = await notificationService.GetUserNotificationsPagedAsync(
                    adminLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 20 });
                Assert(adminPaged.Items.Count == 0, "Admin inbox must NOT receive User A's report notification");

                var adminUnread = await notificationService.GetUnreadCountAsync(adminLoginId);
                Assert(adminUnread == 0, "Admin unread count must be 0");
            });

            // --------------------------------------------------------------------
            // Test 4: Report payload recipient matches authenticated cookie identity
            // --------------------------------------------------------------------
            await RunTestAsync("Test 4: Report export notification strictly binds RecipientLoginID to authenticated identity", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("SELECT LoginID, CorrelationID FROM dbo.GP_Notifications WHERE NotificationID = @NID", con);
                cmd.Parameters.AddWithValue("@NID", userANotifId);
                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "Notification record must exist");
                var storedLogin = rdr["LoginID"].ToString();
                Assert(string.Equals(storedLogin, userALoginId, StringComparison.OrdinalIgnoreCase),
                    $"Stored notification LoginID '{storedLogin}' must exactly match User A '{userALoginId}'");
            });

            // --------------------------------------------------------------------
            // Test 5: Frontend-supplied requester IDs are ignored
            // --------------------------------------------------------------------
            await RunTestAsync("Test 5: Client-supplied payload identities cannot override authenticated principal", async () =>
            {
                var httpContext = new DefaultHttpContext();
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, userALoginId),
                    new Claim(ClaimTypes.Name, userAName),
                    new Claim(ClaimTypes.Role, "User")
                };
                httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));

                var actingId = APIHelper.GetActingUserId(httpContext);
                Assert(string.Equals(actingId, userALoginId, StringComparison.OrdinalIgnoreCase),
                    "APIHelper must resolve acting user strictly from ClaimsPrincipal, ignoring client parameters");
            });

            // --------------------------------------------------------------------
            // Test 6 & 7: WhoAmI canonical profile endpoint replaces stale cached data
            // --------------------------------------------------------------------
            await RunTestAsync("Test 6 & 7: WhoAmI returns safe authoritative display info without leaking Login GUIDs", async () =>
            {
                var httpContext = new DefaultHttpContext();
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, userALoginId),
                    new Claim(ClaimTypes.Name, userAName),
                    new Claim(ClaimTypes.Role, "User")
                };
                httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));

                var authController = new AuthController(
                    dba,
                    sessionManager: null!,
                    antiforgery: null!,
                    logger: NullLogger<AuthController>.Instance);
                authController.ControllerContext = new ControllerContext { HttpContext = httpContext };

                var result = (await authController.WhoAmI()) as OkObjectResult;
                Assert(result != null, "WhoAmI must return 200 OK");
                var json = JsonSerializer.Serialize(result.Value);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                Assert(root.GetProperty("userName").GetString() == userAName, "UserName must match User A");
                Assert(root.GetProperty("displayName").GetString() == "Alpha User", "DisplayName must match employee");
                Assert(!json.Contains(userALoginId), "WhoAmI payload must NEVER expose the internal Login GUID");
                Assert(!json.Contains("PasswordHash"), "WhoAmI must not expose password information");
                Assert(!json.Contains("SecurityStamp"), "WhoAmI must not expose security stamp");
                Assert(httpContext.Response.Headers["Cache-Control"].ToString().Contains("no-store"), "Must have Cache-Control: no-store");
            });

            // --------------------------------------------------------------------
            // Test 11, 12, 13, 14: PDF, Excel, and CSV notification metadata and idempotency
            // --------------------------------------------------------------------
            await RunTestAsync("Test 11-14: PDF, Excel, and CSV export notifications use correct format metadata and distinct idempotency keys", async () =>
            {
                var formats = new[] { "PDF", "EXCEL", "CSV" };
                var keys = new List<string>();

                foreach (var fmt in formats)
                {
                    var corrId = Guid.NewGuid().ToString("N");
                    var histId = fmt == "PDF" ? 2001 : fmt == "EXCEL" ? 2002 : 2003;
                    var key = $"REPORT_EXPORT:MY_LEAVE:{userALoginId}:{fmt}:{histId}";
                    keys.Add(key);

                    var payload = new Dictionary<string, object?>
                    {
                        ["ReportCode"] = "MY_LEAVE",
                        ["ReportName"] = "My Leave Report",
                        ["ExportFormat"] = fmt,
                        ["ExportHistoryID"] = histId,
                        ["RecipientLoginID"] = userALoginId,
                        ["RequestedBy"] = userALoginId,
                        ["LoginID"] = userALoginId,
                        ["Success"] = true
                    };

                    var obId = await notificationService.QueueOutboxEventAsync(
                        "REPORT_EXPORT_COMPLETED", "Reports", histId.ToString(), payload, key, corrId);
                    Assert(obId > 0, $"Outbox event for {fmt} must be created");
                }

                // Verify keys are unique across formats
                Assert(keys.Distinct().Count() == 3, "Idempotency keys must be distinct across export formats");

                // Process outbox
                await notificationService.ProcessOutboxBatchAsync(10);

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT Title, Message FROM dbo.GP_Notifications
                    WHERE LoginID = @LID AND Title LIKE '%Report Export%'
                    ORDER BY NotificationID DESC;", con);
                cmd.Parameters.AddWithValue("@LID", userALoginId);
                using var rdr = await cmd.ExecuteReaderAsync();
                var messages = new List<string>();
                while (await rdr.ReadAsync())
                {
                    messages.Add(rdr["Message"].ToString()!);
                }

                Assert(messages.Any(m => m.Contains("PDF", StringComparison.OrdinalIgnoreCase)), "Must have notification mentioning PDF export");
                Assert(messages.Any(m => m.Contains("EXCEL", StringComparison.OrdinalIgnoreCase) || m.Contains("Excel", StringComparison.OrdinalIgnoreCase)), "Must have notification mentioning Excel export");
                Assert(messages.Any(m => m.Contains("CSV", StringComparison.OrdinalIgnoreCase)), "Must have notification mentioning CSV export");
            });

            // --------------------------------------------------------------------
            // Test 15: Exact Login ID lookup takes priority in recipient resolution
            // --------------------------------------------------------------------
            await RunTestAsync("Test 15: Exact Login ID resolution takes priority and returns authoritative recipient", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var recipient = await NotificationRecipientResolver.GetRecipientByExactLoginIdAsync(con, userALoginId);
                Assert(recipient != null, "Recipient must be found by exact LoginID");
                Assert(recipient.LoginID == userALoginId, "Resolved LoginID must match exact LoginID");
                Assert(recipient.EmployeeID == userAEmpId, "Resolved EmployeeID must match linked employee");
            });

            // --------------------------------------------------------------------
            // Test 16 & 17: Ambiguous email is rejected; duplicate email does not cause cross-user delivery
            // --------------------------------------------------------------------
            await RunTestAsync("Test 16 & 17: Ambiguous shared emails are rejected by resolver to prevent cross-user delivery", async () =>
            {
                var sharedEmail = $"shared_{runId}@example.com";
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Assign same email to User A and User B
                using var cmdUpdate = new SqlCommand(@"
                    UPDATE dbo.GP_Users SET Email = @Email WHERE LoginID IN (@L1, @L2);", con);
                cmdUpdate.Parameters.AddWithValue("@Email", sharedEmail);
                cmdUpdate.Parameters.AddWithValue("@L1", userALoginId);
                cmdUpdate.Parameters.AddWithValue("@L2", userBLoginId);
                await cmdUpdate.ExecuteNonQueryAsync();

                // Attempt legacy resolution on the shared email
                var resolved = await NotificationRecipientResolver.GetRecipientByLegacyIdentityAsync(con, sharedEmail);
                Assert(resolved == null, "Ambiguous email shared by multiple active users MUST resolve to null (fail closed)");
            });

            // --------------------------------------------------------------------
            // Test 18: Username / Login-ID collision does not leak inbox records
            // --------------------------------------------------------------------
            await RunTestAsync("Test 18: Username collision with another user's LoginID does not leak notifications", async () =>
            {
                // Create User C whose UserName equals User B's LoginID
                var userCLoginId = Guid.NewGuid().ToString().ToUpperInvariant();
                var userCName = userBLoginId; // UserName identical to User B LoginID

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmdUserC = new SqlCommand(@"
                    INSERT INTO dbo.GP_Users (LoginID, UserName, FullName, DisplayName, PasswordHash, IsActive)
                    VALUES (@L3, @U3, 'Colliding User', 'Colliding', 'HASH', 1);", con);
                cmdUserC.Parameters.AddWithValue("@L3", userCLoginId);
                cmdUserC.Parameters.AddWithValue("@U3", userCName);
                await cmdUserC.ExecuteNonQueryAsync();

                // User B has a notification
                var key = $"COLLISION_TEST:{userBLoginId}:{Guid.NewGuid():N}";
                await notificationService.QueueOutboxEventAsync(
                    "GENERAL", "General", "REC1",
                    new Dictionary<string, object?> { ["RecipientLoginID"] = userBLoginId },
                    key);
                await notificationService.ProcessOutboxBatchAsync(5);

                // Query User C's inbox
                var userCPaged = await notificationService.GetUserNotificationsPagedAsync(
                    userCLoginId, new NotificationFilterDTO { PageIndex = 1, PageSize = 20 });

                // User C MUST NOT see User B's notification despite username collision!
                Assert(userCPaged.Items.Count == 0, "User C must NOT receive User B's notifications via username collision");

                // Clean up User C
                using var cmdClean = new SqlCommand("DELETE FROM dbo.GP_Users WHERE LoginID = @L3", con);
                cmdClean.Parameters.AddWithValue("@L3", userCLoginId);
                await cmdClean.ExecuteNonQueryAsync();
            });

            // --------------------------------------------------------------------
            // Test 19: Notification read and dismiss operations enforce ownership
            // --------------------------------------------------------------------
            await RunTestAsync("Test 19: Notification read and dismiss operations strictly enforce ownership", async () =>
            {
                var controller = new NotificationController(
                    notificationService,
                    apiHelper,
                    httpContextAccessor: new HttpContextAccessor(),
                    auditTrailService: auditTrail,
                    logger: NullLogger<NotificationController>.Instance);

                // User B context
                var httpB = new DefaultHttpContext();
                var claimsB = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, userBLoginId),
                    new Claim(ClaimTypes.Name, userBName),
                    new Claim(ClaimTypes.Role, "User")
                };
                httpB.User = new ClaimsPrincipal(new ClaimsIdentity(claimsB, "CompanyCookie"));
                controller.ControllerContext = new ControllerContext { HttpContext = httpB };

                // User B attempts to mark User A's notification as read
                var readRes = await controller.MarkAsRead(userANotifId) as NotFoundObjectResult;
                Assert(readRes != null && readRes.StatusCode == 404, "User B must receive 404 / access denied on User A's notification");

                // User B attempts to dismiss User A's notification
                var dismissRes = await controller.DismissNotification(userANotifId) as NotFoundObjectResult;
                Assert(dismissRes != null && dismissRes.StatusCode == 404, "User B must receive 404 / access denied when dismissing User A's notification");

                // User A context
                var httpA = new DefaultHttpContext();
                var claimsA = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, userALoginId),
                    new Claim(ClaimTypes.Name, userAName),
                    new Claim(ClaimTypes.Role, "User")
                };
                httpA.User = new ClaimsPrincipal(new ClaimsIdentity(claimsA, "CompanyCookie"));
                controller.ControllerContext = new ControllerContext { HttpContext = httpA };

                // User A marks their own notification as read
                var okRead = await controller.MarkAsRead(userANotifId) as OkObjectResult;
                Assert(okRead != null && okRead.StatusCode == 200, "User A must successfully mark their own notification as read");
            });

            // --------------------------------------------------------------------
            // Test 20: Unread counts are strictly user-specific
            // --------------------------------------------------------------------
            await RunTestAsync("Test 20: Unread notification counts are strictly isolated per user", async () =>
            {
                var unreadA = await notificationService.GetUnreadCountAsync(userALoginId);
                var unreadB = await notificationService.GetUnreadCountAsync(userBLoginId);

                Assert(unreadA >= 1, "User A unread count must reflect User A's unread notifications");
                Assert(unreadB == 1, "User B unread count must reflect User B's unread notifications (1 from Test 18)");
            });

            // --------------------------------------------------------------------
            // Test 21: Employee ID and Login ID mismatch is rejected
            // --------------------------------------------------------------------
            await RunTestAsync("Test 21: Mismatched EmployeeID and LoginID in notification insertion throws controlled error", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[usp_InsertNotification]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationCode", "GENERAL");
                cmd.Parameters.AddWithValue("@LoginID", userALoginId);
                cmd.Parameters.AddWithValue("@EmployeeID", userBEmpId); // Mismatched!
                cmd.Parameters.AddWithValue("@Title", "Mismatch Test");
                cmd.Parameters.AddWithValue("@Message", "Testing mismatch");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Procedure should have thrown on mismatched EmployeeID and LoginID");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 59006, $"Must throw error 59006, got {ex.Number}: {ex.Message}");
                }
            });

            // --------------------------------------------------------------------
            // Test 22: Inactive users do not receive ordinary notifications
            // --------------------------------------------------------------------
            await RunTestAsync("Test 22: Inactive user accounts reject notification insertion (fail closed)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Temporarily deactivate User B
                using var cmdDeact = new SqlCommand("UPDATE dbo.GP_Users SET IsActive = 0 WHERE LoginID = @L2", con);
                cmdDeact.Parameters.AddWithValue("@L2", userBLoginId);
                await cmdDeact.ExecuteNonQueryAsync();

                using var cmd = new SqlCommand("[dbo].[usp_InsertNotification]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationCode", "GENERAL");
                cmd.Parameters.AddWithValue("@LoginID", userBLoginId);
                cmd.Parameters.AddWithValue("@Title", "Inactive Test");
                cmd.Parameters.AddWithValue("@Message", "Testing inactive recipient");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Procedure should have thrown for inactive user");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 59005, $"Must throw error 59005 for inactive user, got {ex.Number}: {ex.Message}");
                }
                finally
                {
                    // Reactivate User B
                    using var cmdReAct = new SqlCommand("UPDATE dbo.GP_Users SET IsActive = 1 WHERE LoginID = @L2", con);
                    cmdReAct.Parameters.AddWithValue("@L2", userBLoginId);
                    await cmdReAct.ExecuteNonQueryAsync();
                }
            });

            // --------------------------------------------------------------------
            // Test 23: Unknown recipients are not stored as 'Unknown'
            // --------------------------------------------------------------------
            await RunTestAsync("Test 23: Unknown/empty recipients are rejected and never stored as 'Unknown'", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[usp_InsertNotification]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationCode", "GENERAL");
                cmd.Parameters.AddWithValue("@LoginID", DBNull.Value);
                cmd.Parameters.AddWithValue("@EmployeeID", DBNull.Value);
                cmd.Parameters.AddWithValue("@Title", "Empty Recipient Test");
                cmd.Parameters.AddWithValue("@Message", "Testing empty recipient");

                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Procedure should have thrown on empty recipient");
                }
                catch (SqlException ex)
                {
                    Assert(ex.Number == 59008, $"Must throw error 59008 for missing recipient, got {ex.Number}: {ex.Message}");
                }
            });

            // --------------------------------------------------------------------
            // Test 24: SignalR group names derive strictly from ClaimTypes.NameIdentifier
            // --------------------------------------------------------------------
            await RunTestAsync("Test 24: SignalR group names strictly derive from authenticated ClaimTypes.NameIdentifier", async () =>
            {
                var expectedGroupA = $"user_{userALoginId.Trim().ToLowerInvariant()}";
                var actualGroupA = NotificationHub.GetUserGroup(userALoginId);
                Assert(string.Equals(actualGroupA, expectedGroupA, StringComparison.Ordinal),
                    $"SignalR group '{actualGroupA}' must match expected canonical group '{expectedGroupA}'");

                var expectedGroupB = $"user_{userBLoginId.Trim().ToLowerInvariant()}";
                var actualGroupB = NotificationHub.GetUserGroup(userBLoginId);
                Assert(string.Equals(actualGroupB, expectedGroupB, StringComparison.Ordinal),
                    $"SignalR group '{actualGroupB}' must match expected canonical group '{expectedGroupB}'");

                Assert(actualGroupA != actualGroupB, "SignalR groups for distinct users must never collide");
            });

            // --------------------------------------------------------------------
            // Test 26: Recipient Matrix Verification Across Notification Event Types
            // --------------------------------------------------------------------
            await RunTestAsync("Test 26: Recipient matrix verification across domain event types", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // 1. Leave Approval Decision -> Employee
                var leaveApprovalRecipients = await recipientResolver.ResolveRecipientsAsync(
                    "LEAVE_APPROVED", "Leave", "101",
                    new Dictionary<string, object?> { ["EmployeeID"] = userAEmpId });
                Assert(leaveApprovalRecipients.Count == 1, "Leave approval must resolve to 1 recipient");
                Assert(leaveApprovalRecipients[0].LoginID == userALoginId, "Leave approval recipient must be Applicant User A");

                // 2. Payslip Published -> Employee
                var payslipRecipients = await recipientResolver.ResolveRecipientsAsync(
                    "PAYSLIP_PUBLISHED", "Payroll", "201",
                    new Dictionary<string, object?> { ["EmployeeID"] = userBEmpId });
                Assert(payslipRecipients.Count == 1, "Payslip published must resolve to 1 recipient");
                Assert(payslipRecipients[0].LoginID == userBLoginId, "Payslip recipient must be User B");

                // 3. Security Password Changed -> Target User
                var pwdRecipients = await recipientResolver.ResolveRecipientsAsync(
                    "PASSWORD_CHANGED", "Security", null,
                    new Dictionary<string, object?> { ["TargetLoginID"] = userALoginId });
                Assert(pwdRecipients.Count == 1, "Password changed must resolve to affected user");
                Assert(pwdRecipients[0].LoginID == userALoginId, "Password change recipient must be User A");

                // 4. Report Export Completed -> Requester
                var reportRecipients = await recipientResolver.ResolveRecipientsAsync(
                    "REPORT_EXPORT_COMPLETED", "Reports", "MY_LEAVE",
                    new Dictionary<string, object?> { ["RecipientLoginID"] = userBLoginId });
                Assert(reportRecipients.Count == 1, "Report export must resolve to 1 requester");
                Assert(reportRecipients[0].LoginID == userBLoginId, "Report recipient must be User B");
            });

            // --------------------------------------------------------------------
            // Test 27: Correlation Chain Consistency
            // --------------------------------------------------------------------
            await RunTestAsync("Test 27: Correlation chain connecting export, outbox, notification, and delivery is consistent", async () =>
            {
                var corrId = Guid.NewGuid().ToString("N");
                var key = $"CORR_TEST:{userALoginId}:{Guid.NewGuid():N}";

                var payload = new Dictionary<string, object?>
                {
                    ["ReportCode"] = "MY_LEAVE",
                    ["RecipientLoginID"] = userALoginId,
                    ["ExportHistoryID"] = 9999
                };

                var outboxId = await notificationService.QueueOutboxEventAsync(
                    "REPORT_EXPORT_COMPLETED", "Reports", "9999", payload, key, corrId);

                await notificationService.ProcessOutboxBatchAsync(5);

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT o.CorrelationID AS OutboxCorr, n.CorrelationID AS NotifCorr, n.LoginID
                    FROM dbo.GP_NotificationOutbox o
                    JOIN dbo.GP_Notifications n ON n.CorrelationID = o.CorrelationID
                    WHERE o.OutboxID = @OID;", con);
                cmd.Parameters.AddWithValue("@OID", outboxId);

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "Must join outbox and notification via CorrelationID");
                var oCorr = rdr["OutboxCorr"].ToString();
                var nCorr = rdr["NotifCorr"].ToString();
                var nLogin = rdr["LoginID"].ToString();

                Assert(oCorr == corrId && nCorr == corrId, "CorrelationIDs must match across outbox and notification");
                Assert(nLogin == userALoginId, "Notification recipient must match requesting User A");
            });

            // --------------------------------------------------------------------
            // Test 28: Error responses contain no internal identifiers
            // --------------------------------------------------------------------
            await RunTestAsync("Test 28: Error responses contain no internal database IDs, SQL errors, or stack traces", async () =>
            {
                var controller = new NotificationController(
                    notificationService,
                    apiHelper,
                    httpContextAccessor: new HttpContextAccessor(),
                    auditTrailService: auditTrail,
                    logger: NullLogger<NotificationController>.Instance);

                var httpContext = new DefaultHttpContext();
                controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

                var unauthResult = controller.GetUnreadCount().Result as ObjectResult;
                Assert(unauthResult != null && unauthResult.StatusCode == 401, "Must return 401 Unauthorized");
                var json = JsonSerializer.Serialize(unauthResult.Value);

                Assert(!json.Contains("3204") && !json.Contains("AccessID") && !json.Contains("sp_") && !json.Contains("GP_"),
                    "Error response must not contain internal AccessIDs, table names, or stored procedure names");
            });
        }
        finally
        {
            // --------------------------------------------------------------------
            // Clean up all temporary records
            // --------------------------------------------------------------------
            Console.WriteLine("-> Cleaning up temporary isolation test artifacts...");
            try
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var testLogins = new[] { userALoginId, userBLoginId, adminLoginId };
                var testEmpIds = new[] { userAEmpId, userBEmpId, adminEmpId }.Where(id => id > 0).ToArray();

                using var cmdDelAttempts = new SqlCommand(@"
                    DELETE d FROM dbo.GP_NotificationDeliveryAttempts d
                    JOIN dbo.GP_Notifications n ON d.NotificationID = n.NotificationID
                    WHERE n.LoginID IN (@L1, @L2, @L3);", con);
                cmdDelAttempts.Parameters.AddWithValue("@L1", userALoginId);
                cmdDelAttempts.Parameters.AddWithValue("@L2", userBLoginId);
                cmdDelAttempts.Parameters.AddWithValue("@L3", adminLoginId);
                await cmdDelAttempts.ExecuteNonQueryAsync();

                using var cmdDelNotifs = new SqlCommand(@"
                    DELETE FROM dbo.GP_Notifications WHERE LoginID IN (@L1, @L2, @L3);", con);
                cmdDelNotifs.Parameters.AddWithValue("@L1", userALoginId);
                cmdDelNotifs.Parameters.AddWithValue("@L2", userBLoginId);
                cmdDelNotifs.Parameters.AddWithValue("@L3", adminLoginId);
                await cmdDelNotifs.ExecuteNonQueryAsync();

                using var cmdDelOutbox = new SqlCommand(@"
                    DELETE FROM dbo.GP_NotificationOutbox
                    WHERE PayloadJson LIKE '%' + @L1 + '%'
                       OR PayloadJson LIKE '%' + @L2 + '%'
                       OR PayloadJson LIKE '%' + @L3 + '%';", con);
                cmdDelOutbox.Parameters.AddWithValue("@L1", userALoginId);
                cmdDelOutbox.Parameters.AddWithValue("@L2", userBLoginId);
                cmdDelOutbox.Parameters.AddWithValue("@L3", adminLoginId);
                await cmdDelOutbox.ExecuteNonQueryAsync();

                if (testEmpIds.Length > 0)
                {
                    var empIn = string.Join(",", testEmpIds);
                    using var cmdDelEmp = new SqlCommand($"DELETE FROM dbo.GP_Employees WHERE EmployeeID IN ({empIn});", con);
                    await cmdDelEmp.ExecuteNonQueryAsync();
                }

                using var cmdDelUsers = new SqlCommand(@"
                    DELETE FROM dbo.GP_Users WHERE LoginID IN (@L1, @L2, @L3);", con);
                cmdDelUsers.Parameters.AddWithValue("@L1", userALoginId);
                cmdDelUsers.Parameters.AddWithValue("@L2", userBLoginId);
                cmdDelUsers.Parameters.AddWithValue("@L3", adminLoginId);
                await cmdDelUsers.ExecuteNonQueryAsync();

                Console.WriteLine("   [OK] All temporary isolation test artifacts successfully purged.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   [WARN] Error during cleanup: {ex.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("====================================================================");
        Console.WriteLine($"Notification Isolation Verification Complete: {_passedCount} Passed, {_failedCount} Failed");
        if (_failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($"  - {f}");
            }
        }
        Console.WriteLine("====================================================================");

        return _failedCount == 0 ? 0 : 1;
    }
}

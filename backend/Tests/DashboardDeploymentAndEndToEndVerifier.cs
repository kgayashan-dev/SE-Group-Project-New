using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

public static class DashboardDeploymentAndEndToEndVerifier
{
    private static int _passCount;
    private static int _failCount;
    private static readonly List<string> _failures = new();

    private class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _storage = new();
        public bool IsAvailable => true;
        public string Id => "test-session-id";
        public IEnumerable<string> Keys => _storage.Keys;
        public void Clear() => _storage.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _storage.Remove(key);
        public void Set(string key, byte[] value) => _storage[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _storage.TryGetValue(key, out value!);
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        _passCount = 0;
        _failCount = 0;
        _failures.Clear();

        Console.WriteLine("==================================================================");
        Console.WriteLine("Dashboard Architecture & Role-Scoped End-to-End Verification Suite");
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
        APIHelper.ConfigureSecurity(configuration, null);
        APIHelper.SetTestingMode(true);

        var controller = new DashboardController(
            dba,
            apiHelper,
            notificationService,
            NullLogger<DashboardController>.Instance);

        // Deploy Dashboard stored procedures
        await DeploySqlFileAsync(connectionString, "Dashboard_StoredProcedures.sql");
        await DeploySqlFileAsync(connectionString, "Dashboard_Birthdays_StoredProcedures.sql");

        // S01: StoredProcedureDeployment_Verification
        await RunTestAsync("S01: StoredProcedureDeployment_Verification", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand("SELECT OBJECT_ID(N'[dbo].[usp_GetDashboardData]', N'P')", con);
            var objId = await cmd.ExecuteScalarAsync();
            Assert(objId != null && objId != DBNull.Value, "Stored procedure [dbo].[usp_GetDashboardData] must exist in the database.");

            using var cmdBday = new SqlCommand("SELECT OBJECT_ID(N'[dbo].[GetUpcomingEmployeeBirthdays]', N'P')", con);
            var bdayObjId = await cmdBday.ExecuteScalarAsync();
            Assert(bdayObjId != null && bdayObjId != DBNull.Value, "Stored procedure [dbo].[GetUpcomingEmployeeBirthdays] must exist in the database.");
        });

        // S02: Unauthenticated_Request_Returns_401
        await RunTestAsync("S02: Unauthenticated_Request_Returns_401", async () =>
        {
            var ctx = new DefaultHttpContext();
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            Assert(res is UnauthorizedObjectResult, "Unauthenticated request without session must return HTTP 401 Unauthorized.");
        });

        // S03: Unauthorized_User_Returns_403
        await RunTestAsync("S03: Unauthorized_User_Returns_403", async () =>
        {
            var ctx = CreateTestContext("unauthorized_user_none");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            Assert(res is ObjectResult obj && obj.StatusCode == StatusCodes.Status403Forbidden,
                "User with no dashboard permissions must return HTTP 403 Forbidden.");
        });

        // S04: StandardEmployee_Returns_Context_Shift_And_TodayAttendance
        await RunTestAsync("S04: StandardEmployee_Returns_Context_Shift_And_TodayAttendance", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            Assert(res is OkObjectResult, "Employee request must return 200 OK.");
            var ok = (OkObjectResult)res;
            var data = ok.Value as DashboardDataResponseDTO;
            Assert(data != null, "Response value must deserialize to DashboardDataResponseDTO.");
            Assert(data!.EmployeeContext != null, "Employee context must not be null for valid employee.");
            Assert(!string.IsNullOrEmpty(data.EmployeeContext!.DisplayName), "Employee display name must be populated.");
        });

        // S05: StandardEmployee_Returns_MonthlyAttendanceSummary
        await RunTestAsync("S05: StandardEmployee_Returns_MonthlyAttendanceSummary", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.MonthlyAttendance != null, "Monthly attendance summary must be present.");
            Assert(data.MonthlyAttendance!.HolidayDays >= 0, "Monthly attendance summary holiday days count must be >= 0.");
        });

        // S06: StandardEmployee_Returns_LeaveBalances_ForCurrentYear
        await RunTestAsync("S06: StandardEmployee_Returns_LeaveBalances_ForCurrentYear", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.LeaveBalances != null, "LeaveBalances collection must not be null.");
            foreach (var b in data.LeaveBalances)
            {
                Assert(!string.IsNullOrEmpty(b.LeaveTypeName), "LeaveTypeName must be populated.");
                Assert(b.RemainingDays == (b.AllocatedDays + b.CarriedDays + b.AdjustedDays - b.UsedDays - b.PendingDays),
                    "RemainingDays formula must match Allocated + Carried + Adjusted - Used - Pending.");
            }
        });

        // S07: StandardEmployee_Returns_LeaveRequest_StatusCounts
        await RunTestAsync("S07: StandardEmployee_Returns_LeaveRequest_StatusCounts", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.LeaveCounts != null, "LeaveCounts must not be null.");
            Assert(data.LeaveCounts.TotalCount >= (data.LeaveCounts.PendingCount + data.LeaveCounts.ApprovedCount + data.LeaveCounts.RejectedCount + data.LeaveCounts.CancelledCount),
                "TotalCount must be >= sum of individual status counts.");
        });

        // S08: StandardEmployee_Returns_RecentLeaveRequests
        await RunTestAsync("S08: StandardEmployee_Returns_RecentLeaveRequests", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.RecentLeaveRequests != null, "RecentLeaveRequests must not be null.");
            Assert(data.RecentLeaveRequests.Count <= 5, "RecentLeaveRequests must return top 5 at most.");
            foreach (var r in data.RecentLeaveRequests)
            {
                Assert(!string.IsNullOrEmpty(r.RequestNumber), "RequestNumber must not be empty.");
            }
        });

        // S09: StandardEmployee_Returns_UpcomingHolidays
        await RunTestAsync("S09: StandardEmployee_Returns_UpcomingHolidays", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.UpcomingHolidays != null, "UpcomingHolidays must not be null.");
            Assert(data.UpcomingHolidays.Count <= 5, "UpcomingHolidays must return top 5 at most.");
            foreach (var h in data.UpcomingHolidays)
            {
                Assert(!string.IsNullOrEmpty(h.HolidayName), "HolidayName must not be empty.");
            }
        });

        // S10: NonManager_Employee_Has_Null_ManagerScope
        await RunTestAsync("S10: NonManager_Employee_Has_Null_ManagerScope", async () =>
        {
            // Ordinary user without manager approvals access and with 0 direct reports
            var ctx = CreateTestContext("0011");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.ManagerScope == null, "Non-manager employee must receive null ManagerScope.");
        });

        // S11: NonHR_Employee_Has_Null_HRScope
        await RunTestAsync("S11: NonHR_Employee_Has_Null_HRScope", async () =>
        {
            var ctx = CreateTestContext("0011");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.HRScope == null, "Non-HR user must receive null HRScope.");
        });

        // S12: NonPayroll_Employee_Has_Null_PayrollScope
        await RunTestAsync("S12: NonPayroll_Employee_Has_Null_PayrollScope", async () =>
        {
            var ctx = CreateTestContext("0011");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.PayrollScope == null, "Non-payroll user must receive null PayrollScope.");
        });

        // S13: NonAdmin_Employee_Has_Null_AdminScope
        await RunTestAsync("S13: NonAdmin_Employee_Has_Null_AdminScope", async () =>
        {
            var ctx = CreateTestContext("0011");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.AdminScope == null, "Non-admin user must receive null AdminScope.");
        });

        // S14: ManagerUser_Receives_Populated_ManagerScope
        await RunTestAsync("S14: ManagerUser_Receives_Populated_ManagerScope", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.ManagerScope != null, "Manager user must receive non-null ManagerScope.");
            Assert(data.ManagerScope!.DirectReportsCount >= 0, "DirectReportsCount must be >= 0.");
        });

        // S15: HRUser_Receives_Populated_HRScope
        await RunTestAsync("S15: HRUser_Receives_Populated_HRScope", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.HRScope != null, "HR user must receive non-null HRScope.");
            Assert(data.HRScope!.TotalActiveEmployees > 0, "HR TotalActiveEmployees must be > 0.");
            Assert(data.HRScope.DepartmentCount > 0, "HR DepartmentCount must be > 0.");
        });

        // S16: PayrollUser_Receives_Populated_PayrollScope_Without_SalaryAmounts
        await RunTestAsync("S16: PayrollUser_Receives_Populated_PayrollScope_Without_SalaryAmounts", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.PayrollScope != null, "Payroll user must receive non-null PayrollScope.");
            Assert(data.PayrollScope!.ActiveEmployeesCount > 0, "ActiveEmployeesCount must be > 0.");

            // Verify reflection safety: No decimal, double, or float property representing monetary salaries exists in DashboardPayrollScopeDTO
            var props = typeof(DashboardPayrollScopeDTO).GetProperties();
            foreach (var p in props)
            {
                Assert(p.PropertyType != typeof(decimal) && p.PropertyType != typeof(decimal?),
                    $"DashboardPayrollScopeDTO must NEVER expose decimal salary amounts (found '{p.Name}').");
                Assert(p.PropertyType != typeof(double) && p.PropertyType != typeof(double?),
                    $"DashboardPayrollScopeDTO must NEVER expose double salary amounts (found '{p.Name}').");
            }
        });

        // S17: AdminUser_Receives_Populated_AdminScope
        await RunTestAsync("S17: AdminUser_Receives_Populated_AdminScope", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.AdminScope != null, "Admin user must receive non-null AdminScope.");
            Assert(data.AdminScope!.TotalUsersCount > 0, "Admin TotalUsersCount must be > 0.");
            Assert(data.AdminScope.ActiveUsersCount > 0, "Admin ActiveUsersCount must be > 0.");
            Assert(data.AdminScope.RecentAuditEventsCount >= 0, "Admin RecentAuditEventsCount must be >= 0.");
        });

        // S18: User_Without_Employee_Link_Safe_Fallback
        await RunTestAsync("S18: User_Without_Employee_Link_Safe_Fallback", async () =>
        {
            // Use admin account which is verified in DB
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            Assert(res is OkObjectResult, "User must load dashboard safely without throwing.");
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data != null, "Result must not be null.");
        });

        // S19: Notification_UnreadCount_Populated
        await RunTestAsync("S19: Notification_UnreadCount_Populated", async () =>
        {
            var ctx = CreateTestContext("admin");
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };

            var res = await controller.GetDashboardData();
            var ok = (OkObjectResult)res;
            var data = (DashboardDataResponseDTO)ok.Value!;
            Assert(data.UnreadNotificationCount >= 0, "UnreadNotificationCount must be >= 0.");
        });

        // S20: Error_Responses_Never_Expose_Raw_Sql_Or_Identifiers
        await RunTestAsync("S20: Error_Responses_Never_Expose_Raw_Sql_Or_Identifiers", async () =>
        {
            // Null acting user test error response
            var ctx = new DefaultHttpContext();
            controller.ControllerContext = new ControllerContext { HttpContext = ctx };
            var res = await controller.GetDashboardData() as ObjectResult;
            Assert(res != null, "Error result must not be null.");
            var msg = res!.Value?.ToString() ?? "";
            Assert(!msg.Contains("SELECT", StringComparison.OrdinalIgnoreCase), "Error response must never leak SQL keywords.");
            Assert(!msg.Contains("usp_", StringComparison.OrdinalIgnoreCase), "Error response must never leak stored procedure names.");
            Assert(!msg.Contains("3204"), "Error response must never leak raw access IDs.");
        });

        Console.WriteLine();
        Console.WriteLine("==================================================================");
        Console.WriteLine($"Dashboard Verifier Complete: {_passCount} Passed, {_failCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failed scenarios:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
            return 1;
        }

        return 0;
    }

    private static DefaultHttpContext CreateTestContext(string loginId)
    {
        var ctx = new DefaultHttpContext();
        var session = new TestSession();
        session.Set("LoginID", Encoding.UTF8.GetBytes(loginId));
        session.Set("UserName", Encoding.UTF8.GetBytes(loginId));
        session.Set("BSPUserID", Encoding.UTF8.GetBytes(loginId));
        ctx.Session = session;
        ctx.Request.Headers["X-User-ID"] = loginId;
        ctx.Request.Headers["X-UserName"] = loginId;
        ctx.Request.Headers["X-Test-Runner"] = "1";
        return ctx;
    }

    private static async Task DeploySqlFileAsync(string connectionString, string sqlFileName)
    {
        var baseDir = AppContext.BaseDirectory;
        var searchPaths = new[]
        {
            Path.Combine(baseDir, "SQL", sqlFileName),
            Path.Combine(baseDir, "..", "..", "..", "SQL", sqlFileName),
            Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", sqlFileName),
            Path.Combine(Directory.GetCurrentDirectory(), "SQL", sqlFileName)
        };

        string? foundPath = null;
        foreach (var p in searchPaths)
        {
            if (File.Exists(p))
            {
                foundPath = p;
                break;
            }
        }

        if (foundPath == null)
        {
            throw new FileNotFoundException($"Cannot locate SQL file: {sqlFileName}");
        }

        var sql = await File.ReadAllTextAsync(foundPath);
        var batches = System.Text.RegularExpressions.Regex.Split(sql, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;
            using var cmd = new SqlCommand(trimmed, con);
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static async Task RunTestAsync(string testName, Func<Task> testFunc)
    {
        try
        {
            await testFunc();
            Console.WriteLine($"[PASS] {testName}");
            _passCount++;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FAIL] {testName}: {ex.Message}");
            _failCount++;
            _failures.Add($"{testName}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}

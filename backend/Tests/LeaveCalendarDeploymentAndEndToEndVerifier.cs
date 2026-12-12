using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for
/// My Leave & Holiday Calendar on Employee Dashboard covering all 26 required scenarios.
/// </summary>
public static class LeaveCalendarDeploymentAndEndToEndVerifier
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
            Console.WriteLine($"   [FAIL] {testName}: {ex.Message}");
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting My Leave & Holiday Calendar Verification Suite (26 Scenarios)");
        Console.WriteLine("==================================================================");

        var dba = new DBAccess(configuration);
        var apiHelper = new APIHelper(dba);

        // Mock WebHostEnvironment
        var envMock = new TestWebHostEnvironment();

        string prefix = $"CAL_E2E_{DateTime.UtcNow.Ticks}_";
        string userA = $"{prefix}USER_A";
        string userB = $"{prefix}USER_B";
        string unlinkedUser = $"{prefix}UNLINKED";
        int empAId = 0;
        int empBId = 0;
        int leaveTypeAnnualId = 0;
        int shiftId = 0;
        long reqHistoricalId = 0;
        long reqFutureId = 0;
        long reqPendingId = 0;
        long reqRejectedId = 0;
        long reqCancelledId = 0;
        long reqPendingCancelId = 0;
        long reqWeekendId = 0;
        long reqShiftId = 0;
        long reqHolidayOverlapId = 0;
        long reqHalfDayId = 0;
        int holPublicId = 0;
        int holCompanyId = 0;
        int holCbslId = 0;
        int holRecurringId = 0;
        int holHalfDayId = 0;

        try
        {
            // ----------------------------------------------------------------
            // Setup SQL deployment
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: Scenario 0: Deploy LeaveCalendar SQL scripts and verify stored procedure...");
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();
                var sqlScriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "SQL", "LeaveCalendar_StoredProcedures.sql");
                if (File.Exists(sqlScriptPath))
                {
                    var sqlContent = await File.ReadAllTextAsync(sqlScriptPath);
                    // Split batches by GO
                    var batches = System.Text.RegularExpressions.Regex.Split(sqlContent, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    foreach (var batch in batches)
                    {
                        var trimmed = batch.Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            using var cmd = new SqlCommand(trimmed, con);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                }

                // Verify dbo.GetMyDashboardCalendar exists
                using (var chk = new SqlCommand("SELECT OBJECT_ID('dbo.GetMyDashboardCalendar')", con))
                {
                    var objId = await chk.ExecuteScalarAsync();
                    Assert(objId != null && objId != DBNull.Value, "dbo.GetMyDashboardCalendar stored procedure was not deployed.");
                }
            }
            Console.WriteLine("   [PASS] Scenario 0: Stored procedure deployed successfully.");

            // ----------------------------------------------------------------
            // Seed Test Fixtures
            // ----------------------------------------------------------------
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();

                // 1. Leave Type
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveTypes (LeaveTypeCode, LeaveTypeName, DefaultDays, IsPaid, RequiresDocument, AllowHalfDay, CarryForwardDays, IsActive, CreatedDate)
                    OUTPUT INSERTED.LeaveTypeID
                    VALUES (@Code, @Name, 20.0, 1, 0, 1, 5.0, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@Code", $"{prefix}ANN");
                    cmd.Parameters.AddWithValue("@Name", "E2E Annual Leave");
                    leaveTypeAnnualId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // 2. Employees A and B
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, Email, LoginID, IsActive, CreatedDate)
                    OUTPUT INSERTED.EmployeeID
                    VALUES (@EmpNum, 'Calendar', 'UserA', 'Calendar User A', 'usera@example.com', @LoginId, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", $"{prefix}A");
                    cmd.Parameters.AddWithValue("@LoginId", userA);
                    empAId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, Email, LoginID, IsActive, CreatedDate)
                    OUTPUT INSERTED.EmployeeID
                    VALUES (@EmpNum, 'Calendar', 'UserB', 'Calendar User B', 'userb@example.com', @LoginId, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@EmpNum", $"{prefix}B");
                    cmd.Parameters.AddWithValue("@LoginId", userB);
                    empBId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // 3. User roles / access mapping
                // Map userA, userB, and unlinkedUser to role with Access 1001 & 5001
                using (var cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_Users WHERE LoginID = @LoginId)
                        INSERT INTO dbo.GP_Users (LoginID, UserName, PasswordHash, IsActive, CreatedAt)
                        VALUES (@LoginId, @LoginId, 'hash', 1, GETDATE());

                    INSERT INTO dbo.GP_UserSpecificAccess (LoginID, AccessID, IsActive, AddedDate)
                    VALUES (@LoginId, 1001, 1, GETDATE()), (@LoginId, 5001, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@LoginId", userA);
                    await cmd.ExecuteNonQueryAsync();
                }
                using (var cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_Users WHERE LoginID = @LoginId)
                        INSERT INTO dbo.GP_Users (LoginID, UserName, PasswordHash, IsActive, CreatedAt)
                        VALUES (@LoginId, @LoginId, 'hash', 1, GETDATE());

                    INSERT INTO dbo.GP_UserSpecificAccess (LoginID, AccessID, IsActive, AddedDate)
                    VALUES (@LoginId, 1001, 1, GETDATE()), (@LoginId, 5001, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@LoginId", userB);
                    await cmd.ExecuteNonQueryAsync();
                }
                using (var cmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.GP_Users WHERE LoginID = @LoginId)
                        INSERT INTO dbo.GP_Users (LoginID, UserName, PasswordHash, IsActive, CreatedAt)
                        VALUES (@LoginId, @LoginId, 'hash', 1, GETDATE());

                    INSERT INTO dbo.GP_UserSpecificAccess (LoginID, AccessID, IsActive, AddedDate)
                    VALUES (@LoginId, 1001, 1, GETDATE()), (@LoginId, 5001, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@LoginId", unlinkedUser);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 4. Custom Shift with Wednesday as non-working day
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_WorkShifts (ShiftCode, ShiftName, StartTime, EndTime, BreakMinutes, GracePeriodMinutes, IsActive, CreatedDate,
                        IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday)
                    OUTPUT INSERTED.ShiftID
                    VALUES (@Code, @Name, '08:30', '17:00', 60, 15, 1, GETDATE(),
                        1, 1, 0, 1, 1, 0, 0);", con)) // Wednesday is 0 (non-working shift day)
                {
                    cmd.Parameters.AddWithValue("@Code", $"{prefix}SFT");
                    cmd.Parameters.AddWithValue("@Name", "No-Wed Shift");
                    shiftId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // 5. Shift Assignment for Employee A on 2026-07-01 to 2026-07-31
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeShiftAssignments (EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, AssignmentType, IsActive, CreatedDate)
                    VALUES (@EmpId, @ShiftId, '2026-07-01', '2026-07-31', 'REGULAR', 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@ShiftId", shiftId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 6. Test Holidays
                // Public Holiday on 2026-05-13
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (HolidayName, HolidayDate, HolidayType, SourceType, IsHalfDay, IsRecurring, IsActive, CreatedDate, IsPublicHoliday)
                    OUTPUT INSERTED.HolidayID
                    VALUES ('E2E Public Vesak', '2026-05-13', 'PUBLIC', 'MANUAL', 0, 0, 1, GETDATE(), 1);", con))
                {
                    holPublicId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // Company Holiday on 2026-06-15
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (HolidayName, HolidayDate, HolidayType, SourceType, IsHalfDay, IsRecurring, IsActive, CreatedDate)
                    OUTPUT INSERTED.HolidayID
                    VALUES ('E2E Company Day', '2026-06-15', 'COMPANY', 'MANUAL', 0, 0, 1, GETDATE());", con))
                {
                    holCompanyId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // CBSL Imported Holiday on 2026-08-10
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (HolidayName, HolidayDate, HolidayType, SourceType, IsHalfDay, IsRecurring, IsActive, CreatedDate, IsBankHoliday)
                    OUTPUT INSERTED.HolidayID
                    VALUES ('E2E CBSL Poya', '2026-08-10', 'BANK', 'CBSL', 0, 0, 1, GETDATE(), 1);", con))
                {
                    holCbslId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // Recurring Holiday (New Year Day on Jan 01)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (HolidayName, HolidayDate, HolidayType, SourceType, IsHalfDay, IsRecurring, IsActive, CreatedDate, IsPublicHoliday)
                    OUTPUT INSERTED.HolidayID
                    VALUES ('E2E Recurring New Year', '2020-01-01', 'PUBLIC', 'MANUAL', 0, 1, 1, GETDATE(), 1);", con))
                {
                    holRecurringId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // Half-day Holiday on 2026-09-18 (FIRST_HALF)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (HolidayName, HolidayDate, HolidayType, SourceType, IsHalfDay, HalfDayPeriod, IsRecurring, IsActive, CreatedDate)
                    OUTPUT INSERTED.HolidayID
                    VALUES ('E2E Half Holiday', '2026-09-18', 'PUBLIC', 'MANUAL', 1, 'FIRST_HALF', 0, 1, GETDATE());", con))
                {
                    holHalfDayId = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // 7. Test Leave Requests for Employee A
                // Approved Historical Leave: 2026-01-12 (Monday)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-01-12', '2026-01-12', 1.0, 0, 'APPROVED', 2, '2026-01-10', 1, '2026-01-10', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqHistoricalId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Approved Future Leave: 2026-11-20 (Friday)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-11-20', '2026-11-20', 1.0, 0, 'APPROVED', 2, '2026-11-01', 1, '2026-11-01', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqFutureId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Pending Manager Leave: 2026-11-23 (Should be EXCLUDED)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-11-23', '2026-11-23', 1.0, 0, 'PENDING_MANAGER', 1, '2026-11-02', 1, '2026-11-02', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqPendingId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Rejected Leave: 2026-11-24 (Should be EXCLUDED)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-11-24', '2026-11-24', 1.0, 0, 'REJECTED', 1, '2026-11-02', 1, '2026-11-02', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqRejectedId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Cancelled Leave: 2026-11-25 (Should be EXCLUDED)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-11-25', '2026-11-25', 1.0, 0, 'CANCELLED', 2, '2026-11-02', 1, '2026-11-02', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqCancelledId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Approved leave with PENDING cancellation request: 2026-11-26
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-11-26', '2026-11-26', 1.0, 0, 'APPROVED', 2, '2026-11-02', 1, '2026-11-02', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqPendingCancelId = (long)(await cmd.ExecuteScalarAsync())!;
                }
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveCancellationRequests (LeaveRequestID, EmployeeID, CancellationReason, RequestDate, CancellationStatus, IsActive, CreatedDate)
                    VALUES (@ReqId, @EmpId, 'Need to work', GETDATE(), 'PENDING', 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@ReqId", reqPendingCancelId);
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Leave spanning a weekend: Friday 2026-06-05 to Monday 2026-06-08 (4 calendar days, Sat & Sun inside)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-06-05', '2026-06-08', 2.0, 0, 'APPROVED', 2, '2026-06-01', 1, '2026-06-01', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqWeekendId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Leave spanning non-working shift day: 2026-07-07 (Tue) to 2026-07-09 (Thu).
                // Shift has Wednesday 2026-07-08 as 0 (non-working).
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-07-07', '2026-07-09', 2.0, 0, 'APPROVED', 2, '2026-07-01', 1, '2026-07-01', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqShiftId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Leave overlapping holiday: 2026-05-13 (Vesak Full Day Holiday)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-05-12', '2026-05-14', 2.0, 0, 'APPROVED', 2, '2026-05-01', 1, '2026-05-01', 'FULL_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqHolidayOverlapId = (long)(await cmd.ExecuteScalarAsync())!;
                }

                // Half-day leave: 2026-10-15 (Thursday, SECOND_HALF)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, HalfDayPeriod, RequestStatus, CurrentApprovalLevel, SubmittedDate, IsActive, CreatedDate, DayType)
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (@EmpId, @LtId, '2026-10-15', '2026-10-15', 0.5, 1, 'SECOND_HALF', 'APPROVED', 2, '2026-10-01', 1, '2026-10-01', 'HALF_DAY');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpId", empAId);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    reqHalfDayId = (long)(await cmd.ExecuteScalarAsync())!;
                }
            }

            // Helper to create controller instance for a given user
            Func<string, LeaveRequestController> createControllerForUser = (userId) =>
            {
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Headers["X-User-ID"] = userId;
                httpContext.Request.Headers["X-User-Role"] = "Employee";
                var contextAccessor = new HttpContextAccessor { HttpContext = httpContext };
                var ctrl = new LeaveRequestController(
                    dba,
                    contextAccessor,
                    apiHelper,
                    envMock,
                    null,
                    NullLogger<LeaveRequestController>.Instance);
                ctrl.ControllerContext = new ControllerContext { HttpContext = httpContext };
                return ctrl;
            };

            // ----------------------------------------------------------------
            // Scenario 1: Standard employee retrieves own events
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 1: Standard employee retrieves own events", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                Assert(result != null, "Expected 200 OK from GetMyDashboardCalendar.");
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                Assert(root.GetProperty("success").GetBoolean(), "Expected success: true.");
                Assert(root.GetProperty("isLinkedToEmployee").GetBoolean(), "Expected isLinkedToEmployee: true.");
                var events = root.GetProperty("events").EnumerateArray().ToList();
                Assert(events.Count > 0, "Expected non-empty events array.");
                var hasOwnLeave = events.Any(e => e.TryGetProperty("leaveRequestId", out var idProp) && idProp.GetInt64() == reqHistoricalId);
                Assert(hasOwnLeave, "Expected historical leave request to be present in Employee A's calendar.");
            });

            // ----------------------------------------------------------------
            // Scenario 2: Another employee's events are never returned
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 2: Another employee's events are never returned", async () =>
            {
                var ctrl = createControllerForUser(userB);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                Assert(result != null, "Expected 200 OK.");
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                // Employee B has no leaves
                var hasUserALeave = events.Any(e => e.TryGetProperty("leaveRequestId", out var idProp) && idProp.GetInt64() == reqHistoricalId);
                Assert(!hasUserALeave, "Employee A's leave MUST NOT be returned in Employee B's calendar.");
            });

            // ----------------------------------------------------------------
            // Scenario 3: Approved historical leave appears
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 3: Approved historical leave appears in past totals", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var summary = doc.RootElement.GetProperty("summary");
                var pastDays = summary.GetProperty("pastLeaveDays").GetDecimal();
                Assert(pastDays >= 1.0m, $"Expected pastLeaveDays >= 1.0, found {pastDays}.");
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var histEvent = events.FirstOrDefault(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-01-12");
                Assert(histEvent.ValueKind != JsonValueKind.Undefined, "Expected leave event on 2026-01-12.");
                Assert(histEvent.GetProperty("status").GetString() == "APPROVED", "Expected status APPROVED.");
            });

            // ----------------------------------------------------------------
            // Scenario 4: Approved future leave appears
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 4: Approved future leave appears in upcoming totals", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var summary = doc.RootElement.GetProperty("summary");
                var upcomingDays = summary.GetProperty("upcomingLeaveDays").GetDecimal();
                Assert(upcomingDays >= 1.0m, $"Expected upcomingLeaveDays >= 1.0, found {upcomingDays}.");
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var futEvent = events.FirstOrDefault(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-11-20");
                Assert(futEvent.ValueKind != JsonValueKind.Undefined, "Expected future leave on 2026-11-20.");
            });

            // ----------------------------------------------------------------
            // Scenario 5: Pending leave is excluded from taken totals
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 5: Pending leave is excluded from taken totals", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var pendingEvent = events.Any(e => e.TryGetProperty("leaveRequestId", out var id) && id.GetInt64() == reqPendingId);
                Assert(!pendingEvent, "Pending leave request MUST NOT be included in active calendar events.");
            });

            // ----------------------------------------------------------------
            // Scenario 6: Rejected leave is excluded
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 6: Rejected leave is excluded", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var rejEvent = events.Any(e => e.TryGetProperty("leaveRequestId", out var id) && id.GetInt64() == reqRejectedId);
                Assert(!rejEvent, "Rejected leave request MUST NOT be included in calendar events.");
            });

            // ----------------------------------------------------------------
            // Scenario 7: Cancelled leave is excluded
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 7: Cancelled leave is excluded", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var cancEvent = events.Any(e => e.TryGetProperty("leaveRequestId", out var id) && id.GetInt64() == reqCancelledId);
                Assert(!cancEvent, "Cancelled leave request MUST NOT be included in calendar events.");
            });

            // ----------------------------------------------------------------
            // Scenario 8: Pending cancellation is labelled correctly
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 8: Pending cancellation is labelled correctly", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var item = events.FirstOrDefault(e => e.TryGetProperty("leaveRequestId", out var id) && id.GetInt64() == reqPendingCancelId);
                Assert(item.ValueKind != JsonValueKind.Undefined, "Pending cancellation leave MUST be present.");
                Assert(item.GetProperty("isCancellationPending").GetBoolean(), "Expected isCancellationPending == true.");
                Assert(item.GetProperty("cancellationStatus").GetString() == "PENDING", "Expected cancellationStatus == 'PENDING'.");
                Assert(item.GetProperty("colorKey").GetString() == "LEAVE_CANCELLATION_PENDING", "Expected colorKey == 'LEAVE_CANCELLATION_PENDING'.");
            });

            // ----------------------------------------------------------------
            // Scenario 9: Public holiday appears
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 9: Public holiday appears", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var hol = events.FirstOrDefault(e => e.TryGetProperty("holidayId", out var id) && id.GetInt32() == holPublicId);
                Assert(hol.ValueKind != JsonValueKind.Undefined, "Expected Public Holiday on 2026-05-13.");
                Assert(hol.GetProperty("eventType").GetString() == "HOLIDAY", "Expected eventType 'HOLIDAY'.");
                Assert(hol.GetProperty("colorKey").GetString() == "HOLIDAY_PUBLIC", "Expected colorKey 'HOLIDAY_PUBLIC'.");
            });

            // ----------------------------------------------------------------
            // Scenario 10: Company holiday appears
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 10: Company holiday appears", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var hol = events.FirstOrDefault(e => e.TryGetProperty("holidayId", out var id) && id.GetInt32() == holCompanyId);
                Assert(hol.ValueKind != JsonValueKind.Undefined, "Expected Company Holiday on 2026-06-15.");
                Assert(hol.GetProperty("holidayType").GetString() == "COMPANY", "Expected holidayType 'COMPANY'.");
                Assert(hol.GetProperty("colorKey").GetString() == "HOLIDAY_COMPANY", "Expected colorKey 'HOLIDAY_COMPANY'.");
            });

            // ----------------------------------------------------------------
            // Scenario 11: CBSL-imported holiday appears
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 11: CBSL-imported holiday appears", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var hol = events.FirstOrDefault(e => e.TryGetProperty("holidayId", out var id) && id.GetInt32() == holCbslId);
                Assert(hol.ValueKind != JsonValueKind.Undefined, "Expected CBSL Holiday on 2026-08-10.");
                Assert(hol.GetProperty("sourceType").GetString() == "CBSL", "Expected sourceType 'CBSL'.");
                Assert(hol.GetProperty("colorKey").GetString() == "HOLIDAY_CBSL", "Expected colorKey 'HOLIDAY_CBSL'.");
            });

            // ----------------------------------------------------------------
            // Scenario 12: Recurring holiday resolves for the selected year
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 12: Recurring holiday resolves for the selected year", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var hol = events.FirstOrDefault(e => e.TryGetProperty("holidayId", out var id) && id.GetInt32() == holRecurringId);
                Assert(hol.ValueKind != JsonValueKind.Undefined, "Expected recurring holiday to resolve for 2026.");
                Assert(hol.GetProperty("eventDate").GetString() == "2026-01-01", "Expected date resolved to '2026-01-01'.");
                Assert(hol.GetProperty("isRecurring").GetBoolean(), "Expected isRecurring == true.");
            });

            // ----------------------------------------------------------------
            // Scenario 13: Weekend inside leave range is not charged
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 13: Weekend inside leave range is not charged", async () =>
            {
                // Leave from 2026-06-05 (Fri) to 2026-06-08 (Mon) = 4 calendar days.
                // 2026-06-06 (Sat) & 2026-06-07 (Sun) are weekends.
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-06-01", "2026-06-30") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var satEvent = events.FirstOrDefault(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-06-06");
                if (satEvent.ValueKind != JsonValueKind.Undefined && satEvent.GetProperty("eventType").GetString() == "APPROVED_LEAVE")
                {
                    Assert(satEvent.GetProperty("duration").GetDecimal() == 0.0m, "Weekend leave duration must be 0.0m.");
                }
                var friEvent = events.First(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-06-05");
                var monEvent = events.First(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-06-08");
                Assert(friEvent.GetProperty("duration").GetDecimal() == 1.0m, "Friday duration must be 1.0m.");
                Assert(monEvent.GetProperty("duration").GetDecimal() == 1.0m, "Monday duration must be 1.0m.");
            });

            // ----------------------------------------------------------------
            // Scenario 14: Non-working shift day is not charged
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 14: Non-working shift day is not charged", async () =>
            {
                // Leave 2026-07-07 (Tue) to 2026-07-09 (Thu).
                // Shift has Wednesday 2026-07-08 as non-working.
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-07-01", "2026-07-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var wedEvent = events.FirstOrDefault(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-07-08");
                if (wedEvent.ValueKind != JsonValueKind.Undefined && wedEvent.GetProperty("eventType").GetString() == "APPROVED_LEAVE")
                {
                    Assert(wedEvent.GetProperty("duration").GetDecimal() == 0.0m, "Non-working shift day leave duration must be 0.0m.");
                }
                var tueEvent = events.First(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-07-07");
                var thuEvent = events.First(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-07-09");
                Assert(tueEvent.GetProperty("duration").GetDecimal() == 1.0m, "Tuesday working shift day duration must be 1.0m.");
                Assert(thuEvent.GetProperty("duration").GetDecimal() == 1.0m, "Thursday working shift day duration must be 1.0m.");
            });

            // ----------------------------------------------------------------
            // Scenario 15: Full holiday inside leave range is not charged
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 15: Full holiday inside leave range is not charged", async () =>
            {
                // Leave from 2026-05-12 to 2026-05-14. Holiday on 2026-05-13.
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-05-01", "2026-05-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var holLeave = events.FirstOrDefault(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-05-13" && e.GetProperty("eventType").GetString() == "APPROVED_LEAVE");
                Assert(holLeave.ValueKind != JsonValueKind.Undefined, "Expected leave event on 2026-05-13.");
                Assert(holLeave.GetProperty("duration").GetDecimal() == 0.0m, "Overlapping holiday leave duration MUST be 0.0m.");
                Assert(holLeave.GetProperty("isHolidayOverlap").GetBoolean(), "Expected isHolidayOverlap == true.");
                Assert(holLeave.GetProperty("isNonChargeable").GetBoolean(), "Expected isNonChargeable == true.");
            });

            // ----------------------------------------------------------------
            // Scenario 16: Half-day leave displays correctly
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 16: Half-day leave displays correctly", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-10-01", "2026-10-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var halfLeave = events.First(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-10-15");
                Assert(halfLeave.GetProperty("isHalfDay").GetBoolean(), "Expected isHalfDay == true.");
                Assert(halfLeave.GetProperty("duration").GetDecimal() == 0.5m, "Expected duration == 0.5.");
                Assert(halfLeave.GetProperty("halfDayPeriod").GetString() == "SECOND_HALF", "Expected halfDayPeriod == 'SECOND_HALF'.");
            });

            // ----------------------------------------------------------------
            // Scenario 17: Half-day holiday displays correctly
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 17: Half-day holiday displays correctly", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-09-01", "2026-09-30") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var halfHol = events.First(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-09-18");
                Assert(halfHol.GetProperty("isHalfDay").GetBoolean(), "Expected isHalfDay == true.");
                Assert(halfHol.GetProperty("halfDayPeriod").GetString() == "FIRST_HALF", "Expected halfDayPeriod == 'FIRST_HALF'.");
                Assert(halfHol.GetProperty("colorKey").GetString() == "HOLIDAY_HALF_DAY", "Expected colorKey == 'HOLIDAY_HALF_DAY'.");
            });

            // ----------------------------------------------------------------
            // Scenario 18: Leave and holiday overlap returns both events
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 18: Leave and holiday overlap returns both events", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-05-01", "2026-05-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var dayEvents = events.Where(e => e.TryGetProperty("eventDate", out var d) && d.GetString() == "2026-05-13").ToList();
                Assert(dayEvents.Count >= 2, $"Expected at least 2 events on 2026-05-13, found {dayEvents.Count}.");
                Assert(dayEvents.Any(e => e.GetProperty("eventType").GetString() == "APPROVED_LEAVE"), "Leave event must be present.");
                Assert(dayEvents.Any(e => e.GetProperty("eventType").GetString() == "HOLIDAY"), "Holiday event must be present.");
            });

            // ----------------------------------------------------------------
            // Scenario 19: Duplicate events are prevented
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 19: Duplicate events are prevented", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var eventIds = events.Select(e => e.GetProperty("eventId").GetString()).ToList();
                var distinctCount = eventIds.Distinct().Count();
                Assert(eventIds.Count == distinctCount, $"Found duplicate event IDs: total={eventIds.Count}, distinct={distinctCount}.");
            });

            // ----------------------------------------------------------------
            // Scenario 20: Date-only values do not shift by timezone
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 20: Date-only values do not shift by timezone", async () =>
            {
                var ctrl = createControllerForUser(userA);
                var result = ctrl.GetMyDashboardCalendar("2026-05-01", "2026-05-31") as OkObjectResult;
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
                var hol = events.First(e => e.TryGetProperty("holidayId", out var id) && id.GetInt32() == holPublicId);
                var dateStr = hol.GetProperty("eventDate").GetString();
                Assert(dateStr == "2026-05-13", $"Expected date '2026-05-13' without UTC day shifting, got '{dateStr}'.");
            });

            // ----------------------------------------------------------------
            // Scenario 21: Missing employee mapping returns a safe response
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 21: Missing employee mapping returns a safe response", async () =>
            {
                var ctrl = createControllerForUser(unlinkedUser);
                var result = ctrl.GetMyDashboardCalendar("2026-01-01", "2026-12-31") as OkObjectResult;
                Assert(result != null, "Expected 200 OK for unlinked employee self-calendar lookup.");
                var json = JsonSerializer.Serialize(result!.Value);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                Assert(root.GetProperty("isLinkedToEmployee").GetBoolean() == false, "Expected isLinkedToEmployee: false.");
                var message = root.GetProperty("message").GetString();
                Assert(message != null && message.Contains("not linked to an active employee profile"),
                    $"Expected sanitized employee unlinked message, got: {message}");
                var events = root.GetProperty("events").EnumerateArray().ToList();
                var anyLeaves = events.Any(e => e.GetProperty("eventType").GetString() == "APPROVED_LEAVE");
                Assert(!anyLeaves, "Unlinked user must not receive any leave events.");
                var anyHolidays = events.Any(e => e.GetProperty("eventType").GetString() == "HOLIDAY");
                Assert(anyHolidays, "Unlinked user still receives company holidays.");
            });

            // ----------------------------------------------------------------
            // Scenario 22: Range validation works
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 22: Range validation works", async () =>
            {
                var ctrl = createControllerForUser(userA);
                // Inverted range
                var badResult = ctrl.GetMyDashboardCalendar("2026-12-31", "2026-01-01") as BadRequestObjectResult;
                Assert(badResult != null, "Expected BadRequest for dateFrom > dateTo.");

                // Excessive range > 18 months
                var excessiveResult = ctrl.GetMyDashboardCalendar("2025-01-01", "2027-01-01") as BadRequestObjectResult;
                Assert(excessiveResult != null, "Expected BadRequest for range exceeding 18 months.");
            });

            // ----------------------------------------------------------------
            // Scenario 23: Standard user cannot manage holidays
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 23: Standard user cannot manage holidays", async () =>
            {
                // Standard employee without Access ID 4005 calling holiday management endpoint
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Headers["X-User-ID"] = userA;
                httpContext.Request.Headers["X-User-Role"] = "Employee";
                var contextAccessor = new HttpContextAccessor { HttpContext = httpContext };
                var holCtrl = new HolidayController(
                    dba,
                    contextAccessor,
                    apiHelper,
                    NullLogger<HolidayController>.Instance);
                holCtrl.ControllerContext = new ControllerContext { HttpContext = httpContext };

                var saveResult = holCtrl.InsertOrUpdateHoliday(new backend.Model.InsertOrUpdateHolidayRequest
                {
                    Action = "I",
                    HolidayName = "Illegal Holiday",
                    HolidayDate = DateTime.Today.ToString("yyyy-MM-dd"),
                    HolidayType = "COMPANY"
                }) as ObjectResult;

                Assert(saveResult != null && saveResult.StatusCode == 403, "Standard employee must be rejected with 403 Forbidden when mutating holidays.");
            });

            // ----------------------------------------------------------------
            // Scenario 24: Manager and HR dashboard approval links use 5006 and 5007
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 24: Manager and HR dashboard approval links use 5006 and 5007", async () =>
            {
                var pagePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "frontend", "src", "app", "main", "dashboard", "page.tsx");
                var pageCode = await File.ReadAllTextAsync(pagePath);
                Assert(pageCode.Contains("ACCESS_ID.MANAGER_LEAVE_APPROVALS"), "Dashboard must check ACCESS_ID.MANAGER_LEAVE_APPROVALS (5006).");
                Assert(pageCode.Contains("ACCESS_ID.HR_LEAVE_APPROVALS"), "Dashboard must check ACCESS_ID.HR_LEAVE_APPROVALS (5007).");
                Assert(pageCode.Contains("/main/leave/manager-approvals"), "Dashboard must link to /main/leave/manager-approvals.");
                Assert(pageCode.Contains("/main/leave/hr-approvals"), "Dashboard must link to /main/leave/hr-approvals.");
                Assert(!pageCode.Contains("ACCESS_ID.LEAVE_APPROVALS) &&"), "Legacy Access ID 5002 must not control dashboard approval routing.");
            });

            // ----------------------------------------------------------------
            // Scenario 25: @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 25: Complete Transaction Hygiene Check (@@TRANCOUNT = 0)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
                var tranCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(tranCount == 0, $"Expected @@TRANCOUNT == 0, but found {tranCount}.");
            });
        }
        finally
        {
            // ----------------------------------------------------------------
            // Scenario 26: Test fixtures are cleaned safely
            // ----------------------------------------------------------------
            await RunTestAsync("Scenario 26: Test fixtures are cleaned safely", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean cancellations
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_LeaveCancellationRequests WHERE EmployeeID IN (@A, @B);", con))
                {
                    cmd.Parameters.AddWithValue("@A", empAId);
                    cmd.Parameters.AddWithValue("@B", empBId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean leave requests
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_LeaveRequests WHERE EmployeeID IN (@A, @B);", con))
                {
                    cmd.Parameters.AddWithValue("@A", empAId);
                    cmd.Parameters.AddWithValue("@B", empBId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean shift assignments
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE EmployeeID IN (@A, @B);", con))
                {
                    cmd.Parameters.AddWithValue("@A", empAId);
                    cmd.Parameters.AddWithValue("@B", empBId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean work shift
                if (shiftId > 0)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_WorkShifts WHERE ShiftID = @ShiftId;", con);
                    cmd.Parameters.AddWithValue("@ShiftId", shiftId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean test holidays
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_Holidays WHERE HolidayName LIKE 'E2E %';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean users, user-specific access and employees
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_UserSpecificAccess WHERE LoginID IN (@UA, @UB, @UUnlinked);", con))
                {
                    cmd.Parameters.AddWithValue("@UA", userA);
                    cmd.Parameters.AddWithValue("@UB", userB);
                    cmd.Parameters.AddWithValue("@UUnlinked", unlinkedUser);
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_Users WHERE LoginID IN (@UA, @UB, @UUnlinked);", con))
                {
                    cmd.Parameters.AddWithValue("@UA", userA);
                    cmd.Parameters.AddWithValue("@UB", userB);
                    cmd.Parameters.AddWithValue("@UUnlinked", unlinkedUser);
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeID IN (@A, @B);", con))
                {
                    cmd.Parameters.AddWithValue("@A", empAId);
                    cmd.Parameters.AddWithValue("@B", empBId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean leave type
                if (leaveTypeAnnualId > 0)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_LeaveTypes WHERE LeaveTypeID = @LtId;", con);
                    cmd.Parameters.AddWithValue("@LtId", leaveTypeAnnualId);
                    await cmd.ExecuteNonQueryAsync();
                }
            });
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Leave Calendar Verification Results: {_passCount} Passed, {_failCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failCount > 0)
        {
            Console.WriteLine("FAILURES:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
            return 1;
        }

        return 0;
    }

    private class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Directory.GetCurrentDirectory();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string ApplicationName { get; set; } = "backend";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public string EnvironmentName { get; set; } = "Development";
    }
}

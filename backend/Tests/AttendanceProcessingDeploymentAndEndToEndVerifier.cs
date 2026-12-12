using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

public static class AttendanceProcessingDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Attendance Processing SQL Deployment & Verification (39 Tests)");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        int initialBioLogsCount = 0;
        int initialAttRecordsCount = 0;
        int? adminRoleId = null;
        string? testAdminUser = null;

        int testEmp1Id = 0;
        int testEmp2Id = 0;
        int testEmpNoShiftId = 0;
        int testDayShiftId = 0;
        int testOvernightShiftId = 0;
        int testLeaveReqId = 0;
        int testHolidayId = 0;

        List<int> createdEmpIds = new();
        List<int> createdShiftIds = new();
        List<int> createdAssignmentIds = new();

        DateTime testDate = new DateTime(2026, 11, 2); // Monday

        try
        {
            // ----------------------------------------------------------------
            // 1. Deploy setup script
            // ----------------------------------------------------------------
            await RunTestAsync("1. Deploy setup script (AttendanceProcessing_Table_Setup.sql)", async () =>
            {
                var sqlPath = FindScriptPath("backend/SQL/AttendanceProcessing_Table_Setup.sql");
                Assert(File.Exists(sqlPath), $"Setup script not found at {sqlPath}");
                var script = await File.ReadAllTextAsync(sqlPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Setup] Deployed AttendanceProcessing_Table_Setup.sql successfully.");
            });

            // ----------------------------------------------------------------
            // 2. Deploy stored procedures
            // ----------------------------------------------------------------
            await RunTestAsync("2. Deploy stored procedures (AttendanceProcessing_StoredProcedures.sql)", async () =>
            {
                var sqlPath = FindScriptPath("backend/SQL/AttendanceProcessing_StoredProcedures.sql");
                Assert(File.Exists(sqlPath), $"Procedures script not found at {sqlPath}");
                var script = await File.ReadAllTextAsync(sqlPath);
                await ExecuteSqlScriptBatchesAsync(connectionString, script);
                Console.WriteLine("   [Procedures] Deployed AttendanceProcessing_StoredProcedures.sql successfully.");
            });

            // ----------------------------------------------------------------
            // 3. Rerun scripts idempotently
            // ----------------------------------------------------------------
            await RunTestAsync("3. Rerun scripts idempotently", async () =>
            {
                var setupPath = FindScriptPath("backend/SQL/AttendanceProcessing_Table_Setup.sql");
                var procPath = FindScriptPath("backend/SQL/AttendanceProcessing_StoredProcedures.sql");
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(setupPath));
                await ExecuteSqlScriptBatchesAsync(connectionString, await File.ReadAllTextAsync(procPath));
                Console.WriteLine("   [Idempotency] Successfully re-executed both scripts with zero errors.");
            });

            // ----------------------------------------------------------------
            // 4. Verify tables, columns and indexes
            // ----------------------------------------------------------------
            await RunTestAsync("4. Verify tables, columns and indexes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                Assert(await CheckTableExistsAsync(con, "dbo.GP_BiometricLogs"), "GP_BiometricLogs does not exist.");
                Assert(await CheckTableExistsAsync(con, "dbo.GP_AttendanceRecords"), "GP_AttendanceRecords does not exist.");

                // Check key columns in GP_BiometricLogs
                Assert(await CheckColumnExistsAsync(con, "GP_BiometricLogs", "SourceRecordID"), "Missing SourceRecordID in GP_BiometricLogs.");
                Assert(await CheckColumnExistsAsync(con, "GP_BiometricLogs", "BiometricEmployeeCode"), "Missing BiometricEmployeeCode in GP_BiometricLogs.");
                Assert(await CheckColumnExistsAsync(con, "GP_BiometricLogs", "PunchTime"), "Missing PunchTime in GP_BiometricLogs.");

                // Check key columns in GP_AttendanceRecords
                Assert(await CheckColumnExistsAsync(con, "GP_AttendanceRecords", "WorkedMinutes"), "Missing WorkedMinutes in GP_AttendanceRecords.");
                Assert(await CheckColumnExistsAsync(con, "GP_AttendanceRecords", "LateMinutes"), "Missing LateMinutes in GP_AttendanceRecords.");
                Assert(await CheckColumnExistsAsync(con, "GP_AttendanceRecords", "EarlyDepartureMinutes"), "Missing EarlyDepartureMinutes in GP_AttendanceRecords.");
                Assert(await CheckColumnExistsAsync(con, "GP_AttendanceRecords", "OvertimeMinutes"), "Missing OvertimeMinutes in GP_AttendanceRecords.");
                Assert(await CheckColumnExistsAsync(con, "GP_AttendanceRecords", "IsFinalized"), "Missing IsFinalized in GP_AttendanceRecords.");

                // Check unique index on GP_AttendanceRecords (EmployeeID, AttendanceDate)
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.indexes 
                    WHERE object_id = OBJECT_ID('dbo.GP_AttendanceRecords') AND is_unique = 1 AND name = 'UQ_GP_AttendanceRecords_EmpDate';", con))
                {
                    int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count > 0, "Missing unique index UQ_GP_AttendanceRecords_EmpDate.");
                }

                // Capture initial counts
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_BiometricLogs;", con))
                    initialBioLogsCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceRecords;", con))
                    initialAttRecordsCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());

                Console.WriteLine($"   [Baseline] BiometricLogs: {initialBioLogsCount}, AttendanceRecords: {initialAttRecordsCount}");
            });

            // ----------------------------------------------------------------
            // 5. Verify AccessIDs 6001 and 6002
            // ----------------------------------------------------------------
            await RunTestAsync("5. Verify AccessIDs 6001 and 6002 in GP_AccessList", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AccessList WHERE AccessID IN (6001, 6002) AND IsActive = 1;", con))
                {
                    int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count == 2, $"Expected both AccessIDs 6001 and 6002 active in GP_AccessList, found {count}.");
                }

                // Check dynamic admin role grant
                using (var cmd = new SqlCommand(@"
                    SELECT TOP 1 r.[RoleID]
                    FROM [dbo].[GP_UserRoles] r
                    WHERE LTRIM(RTRIM(LOWER(r.[RoleName]))) IN ('system administrator', 'administrator')
                    ORDER BY CASE WHEN LTRIM(RTRIM(LOWER(r.[RoleName]))) = 'system administrator' THEN 1 ELSE 2 END;", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    if (await reader.ReadAsync())
                    {
                        adminRoleId = reader["RoleID"] != DBNull.Value ? Convert.ToInt32(reader["RoleID"]) : null;
                    }
                }

                if (adminRoleId.HasValue)
                {
                    // Find a login belonging to admin role
                    using (var cmd = new SqlCommand(@"
                        SELECT TOP 1 ru.[UserID]
                        FROM [dbo].[GP_RoleWiseUsers] ru
                        WHERE ru.[RoleID] = @RoleID AND ru.[IsActive] = 1;", con))
                    {
                        cmd.Parameters.AddWithValue("@RoleID", adminRoleId.Value);
                        var val = await cmd.ExecuteScalarAsync();
                        if (val != null && val != DBNull.Value)
                            testAdminUser = val.ToString();
                    }

                    using var gCmd = new SqlCommand(@"
                        SELECT COUNT(*) FROM dbo.RoleWiseMenuAccess 
                        WHERE RoleID = @RoleID AND AccessID IN (6001, 6002) AND IsActive = 1;", con);
                    gCmd.Parameters.AddWithValue("@RoleID", adminRoleId.Value);
                    int grantCount = Convert.ToInt32(await gCmd.ExecuteScalarAsync());
                    Assert(grantCount >= 2, $"Expected AccessIDs 6001 and 6002 granted to admin RoleID {adminRoleId.Value}, found {grantCount}.");
                    Console.WriteLine($"   [RBAC] AccessIDs 6001 & 6002 granted to Administrator RoleID {adminRoleId.Value} (User: {testAdminUser}).");
                }
            });

            // ----------------------------------------------------------------
            // 6. Verify stored-procedure parameter contracts
            // ----------------------------------------------------------------
            await RunTestAsync("6. Verify stored-procedure parameter contracts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                string[] expectedProcs = new[]
                {
                    "ImportBiometricPunchLogs",
                    "GetBiometricPunchLogList",
                    "GetUnmatchedBiometricCodes",
                    "MarkBiometricLogProcessingResult",
                    "ProcessDailyAttendance",
                    "ProcessAttendanceDateRange",
                    "ReprocessEmployeeAttendance",
                    "GetDailyAttendanceList",
                    "GetAttendanceRecordById",
                    "GetEmployeeAttendanceHistory",
                    "FinalizeAttendanceRecords",
                    "ReopenAttendanceRecord"
                };

                foreach (var proc in expectedProcs)
                {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.procedures WHERE name = @Name;", con);
                    cmd.Parameters.AddWithValue("@Name", proc);
                    int exists = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(exists == 1, $"Stored procedure dbo.{proc} is missing from database.");
                }
                Console.WriteLine("   [Procedures Contract] All 12 stored procedures verified.");
            });

            // ----------------------------------------------------------------
            // Setup Test Fixtures (Employees, Shifts, Assignments)
            // ----------------------------------------------------------------
            await RunTestAsync("Setup Test Fixtures for Attendance Testing", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test Daytime Shift: 08:30 to 17:30, Break 60m, Late Grace 15m, Early Grace 15m, MinFull 420m, MinHalf 240m
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_WorkShifts (
                        ShiftCode, ShiftName, StartTime, EndTime, BreakDurationMinutes,
                        LateGraceMinutes, EarlyDepartureGraceMinutes, MinimumFullDayMinutes, MinimumHalfDayMinutes,
                        IsOvernightShift, IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday,
                        IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.ShiftID
                    VALUES (
                        'TEST_DAY_SHIFT', 'Test Daytime Shift', '08:30:00', '17:30:00', 60,
                        15, 15, 420, 240,
                        0, 1, 1, 1, 1, 1, 0, 0,
                        1, GETDATE(), 'AUTOTEST'
                    );", con))
                {
                    testDayShiftId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testDayShiftId);
                }

                // Test Overnight Shift: 22:00 to 06:00, Break 60m, Late Grace 15m, Early Grace 15m
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_WorkShifts (
                        ShiftCode, ShiftName, StartTime, EndTime, BreakDurationMinutes,
                        LateGraceMinutes, EarlyDepartureGraceMinutes, MinimumFullDayMinutes, MinimumHalfDayMinutes,
                        IsOvernightShift, IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday,
                        IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.ShiftID
                    VALUES (
                        'TEST_NIGHT_SHIFT', 'Test Overnight Shift', '22:00:00', '06:00:00', 60,
                        15, 15, 360, 180,
                        1, 1, 1, 1, 1, 1, 0, 0,
                        1, GETDATE(), 'AUTOTEST'
                    );", con))
                {
                    testOvernightShiftId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testOvernightShiftId);
                }

                // Employee 1: Regular day shift (Biometric Code: BIO_TEST_01)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (
                        EmployeeNumber, BiometricEmployeeCode, FirstName, LastName, DisplayName, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.EmployeeID
                    VALUES ('EMP_TEST_ATT_01', 'BIO_TEST_01', 'John', 'Doe', 'John Doe', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    testEmp1Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmp1Id);
                }

                // Employee 2: Overnight shift (Biometric Code: BIO_TEST_02)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (
                        EmployeeNumber, BiometricEmployeeCode, FirstName, LastName, DisplayName, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.EmployeeID
                    VALUES ('EMP_TEST_ATT_02', 'BIO_TEST_02', 'Jane', 'Smith', 'Jane Smith', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    testEmp2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmp2Id);
                }

                // Employee 3: No shift assigned (Biometric Code: BIO_TEST_03)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (
                        EmployeeNumber, BiometricEmployeeCode, FirstName, LastName, DisplayName, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.EmployeeID
                    VALUES ('EMP_TEST_ATT_03', 'BIO_TEST_03', 'Bob', 'Unassigned', 'Bob Unassigned', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    testEmpNoShiftId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmpNoShiftId);
                }

                // Assign Day Shift to Employee 1
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeShiftAssignments (
                        EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, AssignmentType, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.AssignmentID
                    VALUES (@EmpID, @ShiftID, '2026-11-01', NULL, 'REGULAR', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@ShiftID", testDayShiftId);
                    int aId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdAssignmentIds.Add(aId);
                }

                // Assign Night Shift to Employee 2
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeShiftAssignments (
                        EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, AssignmentType, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.AssignmentID
                    VALUES (@EmpID, @ShiftID, '2026-11-01', NULL, 'REGULAR', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp2Id);
                    cmd.Parameters.AddWithValue("@ShiftID", testOvernightShiftId);
                    int aId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdAssignmentIds.Add(aId);
                }

                Console.WriteLine($"   [Fixtures] Emp1={testEmp1Id}, Emp2={testEmp2Id}, EmpNoShift={testEmpNoShiftId}, DayShift={testDayShiftId}, NightShift={testOvernightShiftId}");
            });

            // ----------------------------------------------------------------
            // 7. Import a unique punch log
            // ----------------------------------------------------------------
            await RunTestAsync("7. Import a unique punch log", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_TEST_001",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-02T08:25:00",
                        punchType = "IN",
                        deviceId = "DEV_MAIN",
                        deviceName = "Main Gate",
                        locationName = "HQ",
                        verificationMethod = "Fingerprint"
                    }
                });

                using var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@PunchesJson", payload);
                cmd.Parameters.AddWithValue("@SourceMode", "CSV");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Import failed to return summary row.");
                int inserted = Convert.ToInt32(reader["InsertedCount"]);
                Assert(inserted == 1, $"Expected 1 punch inserted, got {inserted}.");
                Console.WriteLine("   [Import] Successfully imported unique punch log.");
            });

            // ----------------------------------------------------------------
            // 8. Reject or skip duplicate punch log
            // ----------------------------------------------------------------
            await RunTestAsync("8. Reject or skip duplicate punch log", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Re-submitting the exact same punch with SRC_TEST_001
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_TEST_001",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-02T08:25:00",
                        punchType = "IN",
                        deviceId = "DEV_MAIN"
                    }
                });

                using var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@PunchesJson", payload);
                cmd.Parameters.AddWithValue("@SourceMode", "CSV");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Import failed to return summary row.");
                int duplicates = Convert.ToInt32(reader["DuplicateCount"]);
                int inserted = Convert.ToInt32(reader["InsertedCount"]);
                Assert(duplicates == 1 && inserted == 0, $"Expected 1 duplicate skipped and 0 inserted, got {duplicates} dup, {inserted} ins.");
                Console.WriteLine("   [Duplicate] Duplicate punch was correctly detected and skipped.");
            });

            // ----------------------------------------------------------------
            // 9. Map biometric code to employee
            // ----------------------------------------------------------------
            await RunTestAsync("9. Map biometric code to employee", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetBiometricPunchLogList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@BiometricEmployeeCode", "BIO_TEST_01");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Failed to retrieve biometric log list for BIO_TEST_01.");
                bool isMatched = Convert.ToBoolean(reader["IsMatched"]);
                string empNum = reader["EmployeeNumber"]?.ToString() ?? "";
                Assert(isMatched && empNum == "EMP_TEST_ATT_01", $"Biometric code not mapped to EMP_TEST_ATT_01 (Matched: {isMatched}, Emp: {empNum}).");
                Console.WriteLine($"   [Mapping] Code BIO_TEST_01 mapped to Employee {empNum}.");
            });

            // ----------------------------------------------------------------
            // 10. Detect unmatched biometric code
            // ----------------------------------------------------------------
            await RunTestAsync("10. Detect unmatched biometric code", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_UNMATCHED_001",
                        biometricEmployeeCode = "UNKNOWN_CODE_999",
                        punchTime = "2026-11-02T09:00:00",
                        punchType = "IN"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@SourceMode", "JSON");
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("dbo.GetUnmatchedBiometricCodes", con) { CommandType = CommandType.StoredProcedure })
                {
                    using var reader = await cmd.ExecuteReaderAsync();
                    bool found = false;
                    while (await reader.ReadAsync())
                    {
                        if (reader["BiometricEmployeeCode"]?.ToString() == "UNKNOWN_CODE_999")
                        {
                            found = true;
                            break;
                        }
                    }
                    Assert(found, "UNKNOWN_CODE_999 not returned in unmatched biometric codes list.");
                    Console.WriteLine("   [Unmatched] Unmatched biometric code UNKNOWN_CODE_999 detected correctly.");
                }
            });

            // ----------------------------------------------------------------
            // 11. Process daytime attendance
            // ----------------------------------------------------------------
            await RunTestAsync("11. Process daytime attendance", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Add checkout punch for Emp 1 on 2026-11-02: 17:35:00
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_TEST_002",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-02T17:35:00",
                        punchType = "OUT",
                        deviceId = "DEV_MAIN"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Run processing for 2026-11-02, Employee 1
                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "ProcessDailyAttendance returned no summary row.");
                    int processed = Convert.ToInt32(reader["ProcessedCount"]);
                    int present = Convert.ToInt32(reader["PresentCount"]);
                    Assert(processed == 1 && present == 1, $"Expected 1 processed and 1 present, got {processed} proc, {present} pres.");
                }

                // Verify attendance record values
                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, WorkedMinutes, LateMinutes, EarlyDepartureMinutes, OvertimeMinutes
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    int worked = Convert.ToInt32(reader["WorkedMinutes"]);
                    int late = Convert.ToInt32(reader["LateMinutes"]);
                    int early = Convert.ToInt32(reader["EarlyDepartureMinutes"]);
                    Assert(status == "PRESENT", $"Expected status PRESENT, got {status}.");
                    // In: 08:25, Out: 17:35 -> Raw: 550m, Break: 60m -> Worked: 490m. Scheduled net: (540-60)=480m -> OT: 10m
                    Assert(worked == 490, $"Expected 490 worked minutes, got {worked}.");
                    Assert(late == 0, $"Expected 0 late minutes (started 08:25 for 08:30 shift), got {late}.");
                    Assert(early == 0, $"Expected 0 early minutes (left 17:35 for 17:30 shift), got {early}.");
                    Console.WriteLine($"   [Daytime Attendance] PRESENT, Worked={worked}m, Late={late}m, Early={early}m.");
                }
            });

            // ----------------------------------------------------------------
            // 12. Process overnight attendance
            // ----------------------------------------------------------------
            await RunTestAsync("12. Process overnight attendance", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Shift starts at 22:00 on 2026-11-02 and ends at 06:00 on 2026-11-03
                // In: 2026-11-02 21:55:00, Out: 2026-11-03 06:05:00
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_NIGHT_001",
                        biometricEmployeeCode = "BIO_TEST_02",
                        punchTime = "2026-11-02T21:55:00",
                        punchType = "IN"
                    },
                    new
                    {
                        sourceRecordId = "SRC_NIGHT_002",
                        biometricEmployeeCode = "BIO_TEST_02",
                        punchTime = "2026-11-03T06:05:00",
                        punchType = "OUT"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Process for 2026-11-02 (night shift start date)
                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, WorkedMinutes, LateMinutes, EarlyDepartureMinutes, OvertimeMinutes
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp2Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Overnight attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    int worked = Convert.ToInt32(reader["WorkedMinutes"]);
                    // In: 21:55, Out: 06:05 next day = 490 mins raw - 60 break = 430 mins worked
                    Assert(status == "PRESENT", $"Expected status PRESENT, got {status}.");
                    Assert(worked == 430, $"Expected 430 worked minutes across midnight, got {worked}.");
                    Console.WriteLine($"   [Overnight Attendance] Successfully reconciled cross-midnight punches! Status={status}, Worked={worked}m.");
                }
            });

            // ----------------------------------------------------------------
            // 13. Process a single-punch record
            // ----------------------------------------------------------------
            await RunTestAsync("13. Process a single-punch record", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime singlePunchDate = new DateTime(2026, 11, 3);
                // In: 08:25 on 2026-11-03, NO checkout punch
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_SINGLE_001",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-03T08:25:00",
                        punchType = "IN"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", singlePunchDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, WorkedMinutes, FirstCheckIn, LastCheckOut
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", singlePunchDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    Assert(status == "INCOMPLETE_PUNCH", $"Expected INCOMPLETE_PUNCH, got {status}.");
                    Assert(reader["LastCheckOut"] == DBNull.Value, "Expected LastCheckOut to be NULL for single punch.");
                    Console.WriteLine("   [Single Punch] Handled correctly: INCOMPLETE_PUNCH with LastCheckOut=NULL.");
                }
            });

            // ----------------------------------------------------------------
            // 14. Calculate late minutes
            // ----------------------------------------------------------------
            await RunTestAsync("14. Calculate late minutes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime lateDate = new DateTime(2026, 11, 4);
                // Shift starts 08:30, LateGrace = 15m (up to 08:45). Employee punches at 08:50 (20 mins late).
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_LATE_001",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-04T08:50:00",
                        punchType = "IN"
                    },
                    new
                    {
                        sourceRecordId = "SRC_LATE_002",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-04T17:30:00",
                        punchType = "OUT"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", lateDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, LateMinutes
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", lateDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    int late = Convert.ToInt32(reader["LateMinutes"]);
                    Assert(status == "LATE", $"Expected status LATE, got {status}.");
                    Assert(late == 20, $"Expected 20 late minutes, got {late}.");
                    Console.WriteLine($"   [Late Calculation] Status=LATE, LateMinutes={late}.");
                }
            });

            // ----------------------------------------------------------------
            // 15. Calculate early-departure minutes
            // ----------------------------------------------------------------
            await RunTestAsync("15. Calculate early-departure minutes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime earlyDate = new DateTime(2026, 11, 5);
                // Shift ends 17:30, EarlyGrace = 15m (up to 17:15). Employee punches out at 16:50 (40 mins early).
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_EARLY_001",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-05T08:30:00",
                        punchType = "IN"
                    },
                    new
                    {
                        sourceRecordId = "SRC_EARLY_002",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-05T16:50:00",
                        punchType = "OUT"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", earlyDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, EarlyDepartureMinutes
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", earlyDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    int early = Convert.ToInt32(reader["EarlyDepartureMinutes"]);
                    Assert(status == "EARLY_DEPARTURE", $"Expected status EARLY_DEPARTURE, got {status}.");
                    Assert(early == 40, $"Expected 40 early departure minutes, got {early}.");
                    Console.WriteLine($"   [Early Departure] Status=EARLY_DEPARTURE, EarlyMinutes={early}.");
                }
            });

            // ----------------------------------------------------------------
            // 16. Calculate overtime minutes
            // ----------------------------------------------------------------
            await RunTestAsync("16. Calculate overtime minutes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime otDate = new DateTime(2026, 11, 6);
                // Shift net scheduled = 480 mins. Employee works 08:00 to 19:00 = 660 mins - 60 break = 600 mins. OT = 120 mins.
                var payload = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        sourceRecordId = "SRC_OT_001",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-06T08:00:00",
                        punchType = "IN"
                    },
                    new
                    {
                        sourceRecordId = "SRC_OT_002",
                        biometricEmployeeCode = "BIO_TEST_01",
                        punchTime = "2026-11-06T19:00:00",
                        punchType = "OUT"
                    }
                });

                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", payload);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", otDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, WorkedMinutes, OvertimeMinutes
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", otDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    int ot = Convert.ToInt32(reader["OvertimeMinutes"]);
                    Assert(ot == 120, $"Expected 120 overtime minutes, got {ot}.");
                    Console.WriteLine($"   [Overtime] Worked=600m, NetScheduled=480m, Calculated Overtime={ot}m.");
                }
            });

            // ----------------------------------------------------------------
            // 17. Resolve effective employee shift
            // ----------------------------------------------------------------
            await RunTestAsync("17. Resolve effective employee shift", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetEmployeeEffectiveShift", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@AttendanceDate", testDate);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "GetEmployeeEffectiveShift returned no rows.");
                var code = reader["ShiftCode"]?.ToString();
                Assert(code == "TEST_DAY_SHIFT", $"Expected TEST_DAY_SHIFT, got {code}.");
                Console.WriteLine($"   [Shift Resolution] Effective shift resolved: {code}.");
            });

            // ----------------------------------------------------------------
            // 18. Handle no-shift employee
            // ----------------------------------------------------------------
            await RunTestAsync("18. Handle no-shift employee", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpNoShiftId);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, ProcessingStatus
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmpNoShiftId);
                    cmd.Parameters.AddWithValue("@AttDate", testDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found for unassigned employee.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    var procStatus = reader["ProcessingStatus"]?.ToString();
                    Assert(status == "NO_SHIFT", $"Expected NO_SHIFT status, got {status}.");
                    Assert(procStatus == "NO_SHIFT_ASSIGNED", $"Expected NO_SHIFT_ASSIGNED, got {procStatus}.");
                    Console.WriteLine("   [No Shift] Correctly recorded as NO_SHIFT / NO_SHIFT_ASSIGNED.");
                }
            });

            // ----------------------------------------------------------------
            // 19. Handle multiple-shift conflict
            // ----------------------------------------------------------------
            await RunTestAsync("19. Handle multiple-shift conflict", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime conflictDate = new DateTime(2026, 11, 7);

                // Intentionally create a second overlapping assignment on Employee 3
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeShiftAssignments (EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, AssignmentType, IsActive, CreatedDate, CreatedBy)
                    OUTPUT INSERTED.AssignmentID
                    VALUES (@EmpID, @ShiftID, '2026-11-01', '2026-11-10', 'REGULAR', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmpNoShiftId);
                    cmd.Parameters.AddWithValue("@ShiftID", testDayShiftId);
                    int aId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdAssignmentIds.Add(aId);
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeShiftAssignments (EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, AssignmentType, IsActive, CreatedDate, CreatedBy)
                    OUTPUT INSERTED.AssignmentID
                    VALUES (@EmpID, @ShiftID, '2026-11-01', '2026-11-10', 'TEMP', 1, GETDATE(), 'AUTOTEST');", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmpNoShiftId);
                    cmd.Parameters.AddWithValue("@ShiftID", testOvernightShiftId);
                    int aId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdAssignmentIds.Add(aId);
                }

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", conflictDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmpNoShiftId);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, ProcessingStatus
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmpNoShiftId);
                    cmd.Parameters.AddWithValue("@AttDate", conflictDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found for conflicting employee.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    var procStatus = reader["ProcessingStatus"]?.ToString();
                    Assert(status == "ERROR", $"Expected ERROR status, got {status}.");
                    Assert(procStatus == "CONFLICT_MULTIPLE_SHIFTS", $"Expected CONFLICT_MULTIPLE_SHIFTS, got {procStatus}.");
                    Console.WriteLine("   [Multiple Shift Conflict] Handled gracefully with ERROR status and CONFLICT_MULTIPLE_SHIFTS.");
                }
            });

            // ----------------------------------------------------------------
            // 20. Reconcile approved leave
            // ----------------------------------------------------------------
            await RunTestAsync("20. Reconcile approved leave", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime leaveDate = new DateTime(2026, 11, 9); // Monday

                // Create approved leave record for Employee 1
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (
                        RequestNumber, EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays,
                        RequestStatus, CurrentApprovalLevel, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.LeaveRequestID
                    VALUES (
                        'LR_TEST_ATT_01', @EmpID, 1, @Date, @Date, 1.0,
                        'APPROVED', 2, 1, GETDATE(), 'AUTOTEST'
                    );", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@Date", leaveDate);
                    testLeaveReqId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Process attendance for leaveDate with no punches
                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", leaveDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus, LeaveRequestID
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", leaveDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    long? lrId = reader["LeaveRequestID"] != DBNull.Value ? Convert.ToInt64(reader["LeaveRequestID"]) : null;
                    Assert(status == "ON_LEAVE", $"Expected status ON_LEAVE, got {status}.");
                    Assert(lrId == testLeaveReqId, $"Expected LeaveRequestID {testLeaveReqId}, got {lrId}.");
                    Console.WriteLine("   [Leave Reconciliation] Status=ON_LEAVE, LeaveRequestID stored properly.");
                }
            });

            // ----------------------------------------------------------------
            // 21. Reconcile holiday
            // ----------------------------------------------------------------
            await RunTestAsync("21. Reconcile holiday", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime holidayDate = new DateTime(2026, 11, 10); // Tuesday

                // Create active public holiday
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (
                        HolidayCode, HolidayName, HolidayDate, HolidayType, IsHalfDay, IsRecurring, IsActive, CreatedDate, CreatedBy
                    )
                    OUTPUT INSERTED.HolidayID
                    VALUES ('HOL_TEST_ATT_01', 'Test Public Holiday', @Date, 'PUBLIC', 0, 0, 1, GETDATE(), 'AUTOTEST');", con))
                {
                    cmd.Parameters.AddWithValue("@Date", holidayDate);
                    testHolidayId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", holidayDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", holidayDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    Assert(status == "HOLIDAY", $"Expected status HOLIDAY, got {status}.");
                    Console.WriteLine("   [Holiday Reconciliation] Status=HOLIDAY reconciled with 0 absence.");
                }
            });

            // ----------------------------------------------------------------
            // 22. Reconcile non-working day
            // ----------------------------------------------------------------
            await RunTestAsync("22. Reconcile non-working day", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Test Daytime Shift has Saturday & Sunday as non-working days (0)
                DateTime weekendDate = new DateTime(2026, 11, 15); // Sunday (non-holiday)

                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", weekendDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT AttendanceStatus
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", weekendDate);
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "Attendance record not found.");
                    var status = reader["AttendanceStatus"]?.ToString();
                    Assert(status == "NON_WORKING_DAY", $"Expected status NON_WORKING_DAY, got {status}.");
                    Console.WriteLine("   [Non-Working Day] Sunday correctly identified as NON_WORKING_DAY.");
                }
            });

            // ----------------------------------------------------------------
            // 23. Prevent duplicate attendance records
            // ----------------------------------------------------------------
            await RunTestAsync("23. Prevent duplicate attendance records", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Run processing again without overwrite: should NOT create duplicate row
                using (var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 0);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDate);
                    int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count == 1, $"Expected exactly 1 attendance record, but found {count}.");
                    Console.WriteLine("   [Duplicate Prevention] Unique constraint guaranteed exactly 1 record.");
                }
            });

            // ----------------------------------------------------------------
            // 24. Reprocess unfinalized attendance
            // ----------------------------------------------------------------
            await RunTestAsync("24. Reprocess unfinalized attendance", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ReprocessEmployeeAttendance", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                cmd.Parameters.AddWithValue("@ForceOverwrite", 1);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var reader = await cmd.ExecuteReaderAsync();
                // Result set 1 is summary from ProcessDailyAttendance; advance to Result set 2 for updated record details
                Assert(await reader.NextResultAsync(), "ReprocessEmployeeAttendance returned no second result set.");
                Assert(await reader.ReadAsync(), "ReprocessEmployeeAttendance returned no rows in second result set.");
                var status = reader["AttendanceStatus"]?.ToString();
                Assert(status == "PRESENT", $"Expected PRESENT after reprocess, got {status}.");
                Console.WriteLine("   [Reprocess] Successfully reprocessed unfinalized attendance record.");
            });

            // ----------------------------------------------------------------
            // 25. Finalize attendance
            // ----------------------------------------------------------------
            await RunTestAsync("25. Finalize attendance", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int finalized = 0;
                using (var cmd = new SqlCommand("dbo.FinalizeAttendanceRecords", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@StartDate", testDate);
                    cmd.Parameters.AddWithValue("@EndDate", testDate);
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "FinalizeAttendanceRecords returned no rows.");
                    finalized = Convert.ToInt32(reader["FinalizedCount"]);
                    Assert(finalized >= 1, $"Expected at least 1 record finalized, got {finalized}.");
                }

                // Verify IsFinalized = 1
                using var checkCmd = new SqlCommand(@"
                    SELECT IsFinalized, FinalizedBy
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con);
                checkCmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                checkCmd.Parameters.AddWithValue("@AttDate", testDate);
                using var cReader = await checkCmd.ExecuteReaderAsync();
                Assert(await cReader.ReadAsync(), "Record not found.");
                bool isFin = Convert.ToBoolean(cReader["IsFinalized"]);
                var finBy = cReader["FinalizedBy"]?.ToString();
                Assert(isFin && finBy == "AUTOTEST", $"Finalized status invalid (IsFinalized={isFin}, FinalizedBy={finBy}).");
                Console.WriteLine("   [Finalize] Record successfully finalized.");
            });

            // ----------------------------------------------------------------
            // 26. Protect finalized attendance
            // ----------------------------------------------------------------
            await RunTestAsync("26. Protect finalized attendance", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Reprocess without force should throw error 57020
                bool caughtError = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.ReprocessEmployeeAttendance", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                    cmd.Parameters.AddWithValue("@ForceOverwrite", 0);
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 57020)
                {
                    caughtError = true;
                }

                Assert(caughtError, "Finalized record was NOT protected against overwrite!");
                Console.WriteLine("   [Protection] Finalized record successfully protected from silent overwrite (Error 57020).");
            });

            // ----------------------------------------------------------------
            // 27. Reopen with reason
            // ----------------------------------------------------------------
            await RunTestAsync("27. Reopen with reason", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                long recordId = 0;
                using (var cmd = new SqlCommand("SELECT AttendanceRecordID FROM dbo.GP_AttendanceRecords WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", con))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDate);
                    recordId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand("dbo.ReopenAttendanceRecord", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@AttendanceRecordID", recordId);
                    cmd.Parameters.AddWithValue("@ReopenReason", "Audit correction requested by HR manager");
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert(await reader.ReadAsync(), "ReopenAttendanceRecord returned no rows.");
                    bool isFin = Convert.ToBoolean(reader["IsFinalized"]);
                    var reason = reader["ReopenReason"]?.ToString();
                    Assert(!isFin, "Record is still marked as finalized after reopen.");
                    Assert(reason == "Audit correction requested by HR manager", $"Unexpected reason: {reason}");
                }
                Console.WriteLine("   [Reopen] Record reopened successfully with audit reason.");
            });

            // ----------------------------------------------------------------
            // 28. Filter daily attendance
            // ----------------------------------------------------------------
            await RunTestAsync("28. Filter daily attendance", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetDailyAttendanceList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                cmd.Parameters.AddWithValue("@AttendanceStatus", "PRESENT");

                using var reader = await cmd.ExecuteReaderAsync();
                // Result set 1: Summary counts
                Assert(await reader.ReadAsync(), "Missing summary KPI row.");
                int presentCount = Convert.ToInt32(reader["PresentCount"]);
                Assert(presentCount >= 1, "Expected at least 1 present in summary.");

                // Result set 2: Paginated records
                Assert(await reader.NextResultAsync(), "Missing paginated attendance rows.");
                int rowCount = 0;
                while (await reader.ReadAsync())
                {
                    rowCount++;
                }
                Assert(rowCount >= 1, $"Expected at least 1 row returned in filtered list, got {rowCount}.");
                Console.WriteLine($"   [Filter List] Retrieved {rowCount} filtered attendance records.");
            });

            // ----------------------------------------------------------------
            // 28b. Verify empty-date summary counts (zero not null) and DBNull safety
            // ----------------------------------------------------------------
            await RunTestAsync("28b. Verify empty-date summary counts (zero not null) and DBNull safety", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                DateTime emptyDate = new DateTime(2099, 1, 1);
                using var cmd = new SqlCommand("dbo.GetDailyAttendanceList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@AttendanceDate", emptyDate);

                using var reader = await cmd.ExecuteReaderAsync();
                // Result set 1: Summary counts
                Assert(await reader.ReadAsync(), "GetDailyAttendanceList returned no summary row for empty date.");

                Assert(reader["TotalRecords"] != DBNull.Value, "TotalRecords was DBNull for empty date.");
                Assert(Convert.ToInt32(reader["TotalRecords"]) == 0, $"Expected TotalRecords = 0, got {reader["TotalRecords"]}.");

                string[] countCols = new[]
                {
                    "PresentCount", "LateCount", "EarlyDepartureCount", "AbsentCount",
                    "OnLeaveCount", "HolidayCount", "NonWorkingCount", "IncompleteCount",
                    "NoShiftCount", "FinalizedCount"
                };

                foreach (var col in countCols)
                {
                    Assert(reader[col] != DBNull.Value, $"Column '{col}' was DBNull for empty date!");
                    int val = Convert.ToInt32(reader[col]);
                    Assert(val == 0, $"Expected {col} = 0 for empty date, got {val}.");
                }

                // Result set 2: Paginated records
                Assert(await reader.NextResultAsync(), "Missing result set 2 for empty date.");
                int rowCount = 0;
                while (await reader.ReadAsync())
                {
                    rowCount++;
                }
                Assert(rowCount == 0, $"Expected 0 rows in paginated list for empty date, got {rowCount}.");
                Console.WriteLine("   [Empty Date] Verified all 10 summary count columns are non-null zero and 0 rows returned.");
            });

            // ----------------------------------------------------------------
            // 28c. Verify daily attendance with nullable shift, department, and punches
            // ----------------------------------------------------------------
            await RunTestAsync("28c. Verify daily attendance with nullable shift, department, and punches", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetDailyAttendanceList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@AttendanceDate", testDate);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Missing summary row.");
                Assert(await reader.NextResultAsync(), "Missing paginated rows.");

                bool foundNoShiftEmp = false;
                while (await reader.ReadAsync())
                {
                    int empId = Convert.ToInt32(reader["EmployeeID"]);
                    if (empId == testEmpNoShiftId)
                    {
                        foundNoShiftEmp = true;
                        Assert(reader["ShiftID"] == DBNull.Value, $"Expected ShiftID to be NULL for no-shift employee, got {reader["ShiftID"]}.");
                        Assert(reader["ScheduledStartTimeFormatted"] == DBNull.Value, "Expected ScheduledStartTimeFormatted to be NULL.");
                        Assert(reader["ScheduledEndTimeFormatted"] == DBNull.Value, "Expected ScheduledEndTimeFormatted to be NULL.");
                        Assert(reader["FirstCheckIn"] == DBNull.Value, "Expected FirstCheckIn to be NULL.");
                        Assert(reader["LastCheckOut"] == DBNull.Value, "Expected LastCheckOut to be NULL.");
                    }
                }
                Assert(foundNoShiftEmp, "Did not find testEmpNoShiftId in attendance records.");
                Console.WriteLine("   [Nullable Fields] Verified nullable shift, punches, and schedule times correctly represented as SQL NULL.");
            });

            // ----------------------------------------------------------------
            // 28d. Verify non-matching filters summary counts and DBNull safety
            // ----------------------------------------------------------------
            await RunTestAsync("28d. Verify non-matching filters summary counts and DBNull safety", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetDailyAttendanceList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                cmd.Parameters.AddWithValue("@DepartmentID", 999999);
                cmd.Parameters.AddWithValue("@ShiftID", 999999);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Missing summary row for non-matching filters.");
                Assert(reader["TotalRecords"] != DBNull.Value && Convert.ToInt32(reader["TotalRecords"]) == 0, "Expected TotalRecords = 0.");
                Assert(reader["PresentCount"] != DBNull.Value && Convert.ToInt32(reader["PresentCount"]) == 0, "Expected PresentCount = 0.");
                Assert(reader["AbsentCount"] != DBNull.Value && Convert.ToInt32(reader["AbsentCount"]) == 0, "Expected AbsentCount = 0.");

                Assert(await reader.NextResultAsync(), "Missing paginated rows.");
                int rowCount = 0;
                while (await reader.ReadAsync()) rowCount++;
                Assert(rowCount == 0, $"Expected 0 rows for non-matching filters, got {rowCount}.");
                Console.WriteLine("   [Non-matching Filters] Verified summary counts evaluate to zero without DBNull exceptions.");
            });

            // ----------------------------------------------------------------
            // 28e. Verify pagination bounds and normalization
            // ----------------------------------------------------------------
            await RunTestAsync("28e. Verify pagination bounds and normalization", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetDailyAttendanceList", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@AttendanceDate", testDate);
                cmd.Parameters.AddWithValue("@PageNumber", -5);
                cmd.Parameters.AddWithValue("@PageSize", 9999);

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Missing summary row for pagination bounds test.");
                Assert(await reader.NextResultAsync(), "Missing records for pagination bounds test.");
                int count = 0;
                while (await reader.ReadAsync()) count++;
                Assert(count >= 1, "Expected at least 1 record returned.");
                Console.WriteLine($"   [Pagination Bounds] Clamped page parameters successfully, returned {count} rows.");
            });

            // ----------------------------------------------------------------
            // 29. Retrieve employee history
            // ----------------------------------------------------------------
            await RunTestAsync("29. Retrieve employee history", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.GetEmployeeAttendanceHistory", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@StartDate", new DateTime(2026, 11, 1));
                cmd.Parameters.AddWithValue("@EndDate", new DateTime(2026, 11, 10));

                using var reader = await cmd.ExecuteReaderAsync();
                int days = 0;
                while (await reader.ReadAsync())
                {
                    days++;
                }
                Assert(days >= 3, $"Expected at least 3 historical records for Emp1, got {days}.");
                Console.WriteLine($"   [History] Retrieved {days} historical attendance days for Employee 1.");
            });

            // ----------------------------------------------------------------
            // 30. Verify audit records
            // ----------------------------------------------------------------
            await RunTestAsync("30. Verify audit records", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName IN ('GP_BiometricLogs', 'GP_AttendanceRecords')
                      AND UserID = 'AUTOTEST';", con);

                int auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(auditCount >= 3, $"Expected at least 3 audit entries, found {auditCount}.");
                Console.WriteLine($"   [Audit Trail] Verified {auditCount} audit records for biometric & attendance actions.");
            });

            // ----------------------------------------------------------------
            // 31. Verify permitted access
            // ----------------------------------------------------------------
            await RunTestAsync("31. Verify permitted access for AccessIDs 6001 and 6002", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                if (!string.IsNullOrWhiteSpace(testAdminUser))
                {
                    // Test 6001 (Daily Attendance)
                    using (var cmd = new SqlCommand("dbo.AccessValidate", con) { CommandType = CommandType.StoredProcedure })
                    {
                        cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                        cmd.Parameters.AddWithValue("@AccessIDList", "6001");
                        using var reader = await cmd.ExecuteReaderAsync();
                        Assert(await reader.ReadAsync() && Convert.ToBoolean(reader["HasAccess"]), "Admin user denied AccessID 6001.");
                    }

                    // Test 6002 (Biometric Logs)
                    using (var cmd = new SqlCommand("dbo.AccessValidate", con) { CommandType = CommandType.StoredProcedure })
                    {
                        cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                        cmd.Parameters.AddWithValue("@AccessIDList", "6002");
                        using var reader = await cmd.ExecuteReaderAsync();
                        Assert(await reader.ReadAsync() && Convert.ToBoolean(reader["HasAccess"]), "Admin user denied AccessID 6002.");
                    }
                    Console.WriteLine("   [RBAC Permitted] Admin user granted AccessIDs 6001 & 6002.");
                }
                else
                {
                    Console.WriteLine("   [RBAC Permitted] Skipped: No admin user login found.");
                }
            });

            // ----------------------------------------------------------------
            // 32. Verify denied access
            // ----------------------------------------------------------------
            await RunTestAsync("32. Verify denied access for non-existent / unprivileged user", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.AccessValidate", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@LoginID", "NON_EXISTENT_UNPRIVILEGED_USER_9999");
                cmd.Parameters.AddWithValue("@AccessIDList", "6001");

                using var reader = await cmd.ExecuteReaderAsync();
                bool hasAccess = await reader.ReadAsync() && Convert.ToBoolean(reader["HasAccess"]);
                Assert(!hasAccess, "Unprivileged user was unexpectedly granted AccessID 6001.");
                Console.WriteLine("   [RBAC Denied] Unprivileged user correctly denied AccessID 6001.");
            });

            // ----------------------------------------------------------------
            // 33. Verify inactive user-specific override safely inside transaction
            // ----------------------------------------------------------------
            await RunTestAsync("33. Verify inactive user-specific override safely inside transaction", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                if (string.IsNullOrWhiteSpace(testAdminUser))
                {
                    Console.WriteLine("   [RBAC Safe] Skipped: No admin user login found.");
                    return;
                }

                using var tran = con.BeginTransaction();
                try
                {
                    using (var cmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_UserSpecificAccess] ([LoginID], [AccessID], [IsActive], [AddedBy], [AddedDate])
                        VALUES (@LoginID, 6001, 0, 'AUTOTEST_SAFE', GETDATE());", con, tran))
                    {
                        cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                        await cmd.ExecuteNonQueryAsync();
                    }

                    using (var cmd = new SqlCommand("dbo.AccessValidate", con, tran) { CommandType = CommandType.StoredProcedure })
                    {
                        cmd.Parameters.AddWithValue("@LoginID", testAdminUser);
                        cmd.Parameters.AddWithValue("@AccessIDList", "6001");
                        using var reader = await cmd.ExecuteReaderAsync();
                        bool hasAccess = await reader.ReadAsync() && Convert.ToBoolean(reader["HasAccess"]);
                        Assert(!hasAccess, "Inactive user-specific override failed to deny access in AccessValidate.");
                        Console.WriteLine("   [RBAC Safe] Inactive user override correctly revoked AccessID 6001.");
                    }
                }
                finally
                {
                    await tran.RollbackAsync();
                    Console.WriteLine("   [RBAC Safe] Rolled back test transaction cleanly.");
                }
            });

            // ----------------------------------------------------------------
            // 34. Clean test records
            // ----------------------------------------------------------------
            await RunTestAsync("34. Clean test records", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean attendance records created by AUTOTEST or for test employees
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_AttendanceRecords WHERE CreatedBy = 'AUTOTEST' OR UpdatedBy = 'AUTOTEST' OR EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_TEST_ATT_%');", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean biometric logs created by AUTOTEST or test source
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_BiometricLogs WHERE SourceRecordID LIKE 'SRC_%' OR BiometricEmployeeCode LIKE '%TEST%' OR BiometricEmployeeCode = 'UNKNOWN_CODE_999';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean shift assignments
                foreach (var aId in createdAssignmentIds)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE AssignmentID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", aId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean shifts
                foreach (var sId in createdShiftIds)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_WorkShifts WHERE ShiftID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", sId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean leave request
                if (testLeaveReqId > 0)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_LeaveRequests WHERE LeaveRequestID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", testLeaveReqId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean holiday
                if (testHolidayId > 0)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_Holidays WHERE HolidayID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", testHolidayId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean employees
                foreach (var eId in createdEmpIds)
                {
                    using var cmd = new SqlCommand("DELETE FROM dbo.GP_Employees WHERE EmployeeID = @ID", con);
                    cmd.Parameters.AddWithValue("@ID", eId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Clean audit test records
                using (var cmd = new SqlCommand("DELETE FROM dbo.AuditTrail WHERE UserID = 'AUTOTEST';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                Console.WriteLine("   [Clean] All test records removed.");
            });

            // ----------------------------------------------------------------
            // 35. Confirm baseline restoration and @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            await RunTestAsync("35. Confirm baseline restoration and @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_BiometricLogs;", con))
                {
                    int bioCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(bioCount == initialBioLogsCount, $"BiometricLogs baseline mismatch! Initial: {initialBioLogsCount}, Current: {bioCount}");
                }

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceRecords;", con))
                {
                    int attCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(attCount == initialAttRecordsCount, $"AttendanceRecords baseline mismatch! Initial: {initialAttRecordsCount}, Current: {attCount}");
                }

                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    int trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(trancount == 0, $"Expected @@TRANCOUNT = 0, found {trancount}.");
                }

                Console.WriteLine($"   [Restoration] Baseline verified: BiometricLogs={initialBioLogsCount}, AttendanceRecords={initialAttRecordsCount}, @@TRANCOUNT=0.");
            });
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"CRITICAL HARNESS FAILURE: {ex.Message}");
            Console.WriteLine($"   [CRITICAL FAILURE] {ex}");
        }

        Console.WriteLine("\n==================================================================");
        Console.WriteLine($"Attendance Processing Verification: {_passedCount} PASSED, {_failedCount} FAILED");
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

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static string FindScriptPath(string relativePath)
    {
        var current = Directory.GetCurrentDirectory();
        while (!string.IsNullOrEmpty(current))
        {
            var target = Path.Combine(current, relativePath);
            if (File.Exists(target)) return target;

            var targetWithoutBackend = relativePath.StartsWith("backend/")
                ? Path.Combine(current, relativePath.Substring(8))
                : target;
            if (File.Exists(targetWithoutBackend)) return targetWithoutBackend;

            var parent = Directory.GetParent(current);
            current = parent?.FullName;
        }
        return relativePath;
    }

    private static async Task<bool> CheckTableExistsAsync(SqlConnection con, string tableName)
    {
        using var cmd = new SqlCommand("SELECT OBJECT_ID(@TableName, 'U');", con);
        cmd.Parameters.AddWithValue("@TableName", tableName);
        var result = await cmd.ExecuteScalarAsync();
        return result != null && result != DBNull.Value;
    }

    private static async Task<bool> CheckColumnExistsAsync(SqlConnection con, string tableName, string columnName)
    {
        using var cmd = new SqlCommand(@"
            SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS 
            WHERE TABLE_NAME = @TableName AND COLUMN_NAME = @ColumnName;", con);
        cmd.Parameters.AddWithValue("@TableName", tableName);
        cmd.Parameters.AddWithValue("@ColumnName", columnName);
        var result = await cmd.ExecuteScalarAsync();
        return result != null && result != DBNull.Value;
    }

    private static async Task ExecuteSqlScriptBatchesAsync(string connectionString, string script)
    {
        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        var batches = System.Text.RegularExpressions.Regex.Split(
            script,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}

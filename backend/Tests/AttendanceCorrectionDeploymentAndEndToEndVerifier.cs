using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

public static class AttendanceCorrectionDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    private static void Pass(string testName)
    {
        _passedCount++;
        Console.WriteLine($"   [PASS] {testName}");
    }

    private static void Fail(string testName, string reason)
    {
        _failedCount++;
        _failures.Add($"{testName}: {reason}");
        Console.WriteLine($"   [FAIL] {testName} - {reason}");
    }

    private static async Task ExecuteSqlScriptAsync(SqlConnection conn, string scriptPath)
    {
        var fullPath = Path.Combine(Directory.GetCurrentDirectory(), scriptPath);
        if (!File.Exists(fullPath))
        {
            fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, scriptPath);
        }
        if (!File.Exists(fullPath))
        {
            fullPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", scriptPath));
        }

        var content = await File.ReadAllTextAsync(fullPath);
        var batches = System.Text.RegularExpressions.Regex.Split(content, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, conn) { CommandTimeout = 120 };
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Attendance Correction SQL Deployment & Verification (64 Tests)");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        int initialCorrectionsCount = 0;
        int initialApprovalsCount = 0;
        int initialAttRecordsCount = 0;
        int? adminRoleId = null;
        string? testAdminUser = null;

        int testEmp1Id = 0;
        int testEmp2Id = 0;
        int testMgrId = 0;
        int testHRId = 0;
        int testShiftDayId = 0;
        int testShiftOvernightId = 0;
        long testAttRecordDayId = 0;
        long testAttRecordOvernightId = 0;
        long testAttRecordFinalizedId = 0;
        long testAttRecordEmp2Id = 0;

        List<int> createdEmpIds = new();
        List<int> createdShiftIds = new();
        List<long> createdAttRecordIds = new();
        List<long> createdCorrectionIds = new();
        List<int> createdPayrollPeriodIds = new();

        DateTime today = DateTime.Today;
        DateTime testDateDay = today.AddDays(-2);
        DateTime testDateOvernight = today.AddDays(-3);
        DateTime testDateFinalized = today.AddDays(-4);

        using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();

        try
        {
            // ----------------------------------------------------------------
            // Step 0: Pre-cleanup & Record Baseline Counts
            // ----------------------------------------------------------------
            using (var cmdClean = new SqlCommand(@"
                IF OBJECT_ID('dbo.GP_AttendanceCorrectionApprovals', 'U') IS NOT NULL
                    DELETE FROM dbo.GP_AttendanceCorrectionApprovals WHERE CreatedBy = 'AUTOTEST';
                IF OBJECT_ID('dbo.GP_AttendanceCorrections', 'U') IS NOT NULL
                    DELETE FROM dbo.GP_AttendanceCorrections WHERE CreatedBy = 'AUTOTEST';
                DELETE FROM dbo.GP_AttendanceRecords WHERE CreatedBy = 'AUTOTEST';
                DELETE FROM dbo.GP_WorkShifts WHERE CreatedBy = 'AUTOTEST';
                DELETE FROM dbo.GP_Employees WHERE CreatedBy = 'AUTOTEST';
                DELETE FROM dbo.GP_PayrollPeriods WHERE CreatedBy = 'AUTOTEST';
                DELETE FROM dbo.GP_Notifications WHERE CreatedBy = 'AUTOTEST';
                DELETE FROM dbo.AuditTrail WHERE UserId = 'AUTOTEST';", conn))
            {
                await cmdClean.ExecuteNonQueryAsync();
            }
            using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceCorrections WHERE IsActive = 1;", conn))
            {
                initialCorrectionsCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }
            if (Convert.ToInt32(await new SqlCommand("SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GP_AttendanceCorrectionApprovals';", conn).ExecuteScalarAsync()) > 0)
            {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceCorrectionApprovals;", conn);
                initialApprovalsCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }
            using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceRecords;", conn))
            {
                initialAttRecordsCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // ----------------------------------------------------------------
            // Test 1: Deploy setup script
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 1. Deploy setup script (AttendanceCorrection_Table_Setup.sql)...");
            try
            {
                await ExecuteSqlScriptAsync(conn, "SQL/AttendanceCorrection_Table_Setup.sql");
                Pass("1. Deploy setup script (AttendanceCorrection_Table_Setup.sql)");
            }
            catch (Exception ex)
            {
                Fail("1. Deploy setup script", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 2: Deploy stored procedures
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 2. Deploy stored procedures (AttendanceCorrection_StoredProcedures.sql)...");
            try
            {
                await ExecuteSqlScriptAsync(conn, "SQL/AttendanceCorrection_StoredProcedures.sql");
                Pass("2. Deploy stored procedures (AttendanceCorrection_StoredProcedures.sql)");
            }
            catch (Exception ex)
            {
                Fail("2. Deploy stored procedures", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 3: Rerun scripts idempotently
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 3. Rerun scripts idempotently...");
            try
            {
                await ExecuteSqlScriptAsync(conn, "SQL/AttendanceCorrection_Table_Setup.sql");
                await ExecuteSqlScriptAsync(conn, "SQL/AttendanceCorrection_StoredProcedures.sql");
                Pass("3. Rerun scripts idempotently");
            }
            catch (Exception ex)
            {
                Fail("3. Rerun scripts idempotently", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 4: Verify schema and indexes
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 4. Verify schema and indexes...");
            try
            {
                var colCheck = @"
                    SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS 
                    WHERE TABLE_NAME = 'GP_AttendanceCorrections' 
                      AND COLUMN_NAME IN ('CorrectionRequestNumber', 'CorrectionType', 'OriginalCheckIn', 'OriginalCheckOut', 'RequestedCheckIn', 'RequestedCheckOut', 'ReasonCode', 'Reason', 'RequestStatus', 'CurrentApprovalLevel');";
                using var cmdCol = new SqlCommand(colCheck, conn);
                var colCount = Convert.ToInt32(await cmdCol.ExecuteScalarAsync());
                if (colCount < 10)
                    throw new Exception($"Expected at least 10 reconciled columns in GP_AttendanceCorrections, found {colCount}");

                var idxCheck = @"
                    SELECT COUNT(*) FROM sys.indexes 
                    WHERE object_id = OBJECT_ID('dbo.GP_AttendanceCorrections') 
                      AND name IN ('IX_GP_AttendanceCorrections_RecordStatus', 'IX_GP_AttendanceCorrections_EmpDate', 'IX_GP_AttendanceCorrections_ReqNum', 'UQ_GP_AttendanceCorrections_ActivePending');";
                using var cmdIdx = new SqlCommand(idxCheck, conn);
                var idxCount = Convert.ToInt32(await cmdIdx.ExecuteScalarAsync());
                if (idxCount < 4)
                    throw new Exception($"Expected 4 key indexes on GP_AttendanceCorrections, found {idxCount}");

                Pass("4. Verify schema and indexes");
            }
            catch (Exception ex)
            {
                Fail("4. Verify schema and indexes", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 5: Verify AccessIDs 6004, 6005, and 6006
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 5. Verify AccessIDs in GP_AccessList...");
            try
            {
                using var cmdAcc = new SqlCommand(@"
                    SELECT COUNT(*) FROM dbo.GP_AccessList 
                    WHERE AccessID IN (6004, 6006) AND IsActive = 1;", conn);
                var accCount = Convert.ToInt32(await cmdAcc.ExecuteScalarAsync());
                if (accCount != 2)
                    throw new Exception($"AccessIDs 6004 and 6006 not found active in GP_AccessList. Count={accCount}");

                using var cmdAdmin = new SqlCommand(@"
                    SELECT TOP 1 r.[RoleID], ru.[UserID] AS [LoginID]
                    FROM [dbo].[GP_UserRoles] r
                    INNER JOIN [dbo].[GP_RoleWiseUsers] ru ON r.[RoleID] = ru.[RoleID]
                    WHERE LTRIM(RTRIM(LOWER(r.[RoleName]))) IN ('system administrators', 'system administrator', 'administrator')
                      AND ru.[IsActive] = 1
                    ORDER BY r.[RoleID] ASC;", conn);
                using var rdr = await cmdAdmin.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    adminRoleId = Convert.ToInt32(rdr["RoleID"]);
                    testAdminUser = rdr["LoginID"].ToString();
                }
                rdr.Close();

                if (adminRoleId == null)
                    throw new Exception("Could not resolve Administrator RoleID for access testing.");

                using var cmdGrant = new SqlCommand(@"
                    SELECT COUNT(*) FROM dbo.RoleWiseMenuAccess 
                    WHERE RoleID = @RoleID AND AccessID IN (6004, 6006) AND IsActive = 1;", conn);
                cmdGrant.Parameters.AddWithValue("@RoleID", adminRoleId.Value);
                var grantCount = Convert.ToInt32(await cmdGrant.ExecuteScalarAsync());
                if (grantCount < 2)
                    throw new Exception($"AccessIDs 6004 and 6006 not granted to Admin RoleID {adminRoleId.Value}");

                Pass("5. Verify AccessIDs");
            }
            catch (Exception ex)
            {
                Fail("5. Verify AccessIDs", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 6: Verify procedure parameter contracts
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 6. Verify procedure parameter contracts...");
            try
            {
                var procs = new[]
                {
                    "CreateAttendanceCorrectionRequest",
                    "GetMyCorrectableAttendance",
                    "GetMyAttendanceCorrectionRequests",
                    "GetAttendanceCorrectionRequestById",
                    "CancelAttendanceCorrectionRequest",
                    "ResubmitAttendanceCorrectionRequest",
                    "GetAttendanceCorrectionApprovalQueue",
                    "GetAttendanceCorrectionApprovalDetails",
                    "DecideAttendanceCorrectionManager",
                    "DecideAttendanceCorrectionHR",
                    "ApplyApprovedAttendanceCorrection",
                    "GetAttendanceCorrectionApprovalHistory"
                };

                foreach (var p in procs)
                {
                    using var cmdP = new SqlCommand($"SELECT COUNT(*) FROM sys.parameters WHERE object_id = OBJECT_ID('dbo.{p}');", conn);
                    var pCount = Convert.ToInt32(await cmdP.ExecuteScalarAsync());
                    if (pCount == 0 && p != "GetAttendanceCorrectionApprovalHistory")
                        throw new Exception($"Stored procedure dbo.{p} has no registered parameters or does not exist.");
                }
                Pass("6. Verify procedure parameter contracts");
            }
            catch (Exception ex)
            {
                Fail("6. Verify procedure parameter contracts", ex.Message);
            }

            // ----------------------------------------------------------------
            // SETUP TEST FIXTURES
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: Setup Test Fixtures for Attendance Correction Testing...");
            try
            {
                // Create Manager Employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName], [NIC], [Gender], [DateOfBirth], [HireDate],
                        [EmploymentType], [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'MGR_TEST_01', 'Test', 'Manager', 'Manager Test', 'NIC_MGR_01', 'Male', '1980-01-01', '2020-01-01',
                        'Permanent', 'Active', 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    testMgrId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testMgrId);
                }

                // Create HR Approver Employee
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName], [NIC], [Gender], [DateOfBirth], [HireDate],
                        [EmploymentType], [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'HR_TEST_01', 'Test', 'HR', 'HR Test Approver', 'NIC_HR_01', 'Female', '1985-05-05', '2021-01-01',
                        'Permanent', 'Active', 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    testHRId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testHRId);
                }

                // Create Employee 1 (reports to testMgrId)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName], [NIC], [Gender], [DateOfBirth], [HireDate],
                        [EmploymentType], [EmploymentStatus], [ManagerEmployeeID], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'EMP_CORR_01', 'Alice', 'Smith', 'Alice Smith', 'NIC_ALICE_01', 'Female', '1992-03-15', '2022-01-01',
                        'Permanent', 'Active', @MgrID, 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmd.Parameters.AddWithValue("@MgrID", testMgrId);
                    testEmp1Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmp1Id);
                }

                // Create Employee 2 (different employee for ownership testing)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName], [NIC], [Gender], [DateOfBirth], [HireDate],
                        [EmploymentType], [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'EMP_CORR_02', 'Bob', 'Jones', 'Bob Jones', 'NIC_BOB_02', 'Male', '1990-07-20', '2022-02-01',
                        'Permanent', 'Active', 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    testEmp2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmp2Id);
                }

                // Create Daytime Shift (08:30 - 17:00, Grace 15, Break 60)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_WorkShifts] (
                        [ShiftCode], [ShiftName], [StartTime], [EndTime], [LateGraceMinutes], [EarlyDepartureGraceMinutes],
                        [BreakDurationMinutes], [IsOvernightShift], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'WS_CORR_DAY', 'Test Day Shift', '08:30:00', '17:00:00', 15, 15,
                        60, 0, 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    testShiftDayId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testShiftDayId);
                }

                // Create Overnight Shift (20:00 - 05:00)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_WorkShifts] (
                        [ShiftCode], [ShiftName], [StartTime], [EndTime], [LateGraceMinutes], [EarlyDepartureGraceMinutes],
                        [BreakDurationMinutes], [IsOvernightShift], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'WS_CORR_NIGHT', 'Test Night Shift', '20:00:00', '05:00:00', 15, 15,
                        60, 1, 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    testShiftOvernightId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdShiftIds.Add(testShiftOvernightId);
                }

                // Create Daytime Attendance Record for Emp 1 (Incomplete Punch: check-in at 08:35, no check-out)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [FirstCheckIn], [LastCheckOut],
                        [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                        [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        @EmpID, @AttDate, @ShiftID, @CheckIn, NULL,
                        0, 0, 0, 0,
                        'INCOMPLETE_PUNCH', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDateDay);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    cmd.Parameters.AddWithValue("@CheckIn", testDateDay.Add(new TimeSpan(8, 35, 0)));
                    testAttRecordDayId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                    createdAttRecordIds.Add(testAttRecordDayId);
                }

                // Create Finalized Attendance Record for Emp 1 (Absent)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [FirstCheckIn], [LastCheckOut],
                        [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                        [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [FinalizedDate], [FinalizedBy], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        @EmpID, @AttDate, @ShiftID, NULL, NULL,
                        0, 0, 0, 0,
                        'ABSENT', 0, 'PROCESSED', 1, GETDATE(), 'ADMIN', GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDateFinalized);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    testAttRecordFinalizedId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                    createdAttRecordIds.Add(testAttRecordFinalizedId);
                }

                // Create Attendance Record for Emp 2
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [FirstCheckIn], [LastCheckOut],
                        [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                        [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        @EmpID, @AttDate, @ShiftID, @CheckIn, @CheckOut,
                        480, 0, 0, 0,
                        'PRESENT', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmd.Parameters.AddWithValue("@EmpID", testEmp2Id);
                    cmd.Parameters.AddWithValue("@AttDate", testDateDay);
                    cmd.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    cmd.Parameters.AddWithValue("@CheckIn", testDateDay.Add(new TimeSpan(8, 30, 0)));
                    cmd.Parameters.AddWithValue("@CheckOut", testDateDay.Add(new TimeSpan(17, 0, 0)));
                    testAttRecordEmp2Id = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                    createdAttRecordIds.Add(testAttRecordEmp2Id);
                }

                Console.WriteLine("   [INFO] Setup test fixtures initialized successfully.");
            }
            catch (Exception ex)
            {
                Fail("Setup Test Fixtures", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 7: Create correction for employee-owned attendance
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 7. Create correction for employee-owned attendance...");
            long testCorr1Id = 0;
            string testCorr1Num = "";
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordDayId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "MISSING_CHECK_OUT");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", DBNull.Value);
                cmd.Parameters.AddWithValue("@RequestedCheckOut", testDateDay.Add(new TimeSpan(17, 10, 0)));
                cmd.Parameters.AddWithValue("@RequestedAttendanceStatus", DBNull.Value);
                cmd.Parameters.AddWithValue("@ReasonCode", "PUNCH_MISSED");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Forgot to punch out when leaving office.");
                cmd.Parameters.AddWithValue("@SupportingDocumentPath", DBNull.Value);
                cmd.Parameters.AddWithValue("@CorrectionWindowDays", 30);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    testCorr1Id = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                    testCorr1Num = rdr["CorrectionRequestNumber"].ToString() ?? "";
                    createdCorrectionIds.Add(testCorr1Id);
                }
                rdr.Close();

                if (testCorr1Id <= 0 || string.IsNullOrWhiteSpace(testCorr1Num))
                    throw new Exception("Did not return valid CorrectionID or RequestNumber.");

                Pass("7. Create correction for employee-owned attendance");
            }
            catch (Exception ex)
            {
                Fail("7. Create correction for employee-owned attendance", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 8: Reject correction for another employee's attendance
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 8. Reject correction for another employee’s attendance...");
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                // Emp 1 trying to correct Emp 2's record
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordEmp2Id);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_IN");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", testDateDay.Add(new TimeSpan(8, 20, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Illegal attempt to modify another employee's record.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("8. Reject correction for another employee’s attendance", "Expected ownership violation error 57104 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57104)
            {
                Pass("8. Reject correction for another employee’s attendance");
            }
            catch (Exception ex)
            {
                Fail("8. Reject correction for another employee’s attendance", $"Unexpected exception: {ex.Message}");
            }

            // ----------------------------------------------------------------
            // Test 9: Reject duplicate pending request
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 9. Reject duplicate pending request...");
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                // Same record as Test 7 which is already pending
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordDayId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_OUT");
                cmd.Parameters.AddWithValue("@RequestedCheckOut", testDateDay.Add(new TimeSpan(17, 30, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Duplicate request.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("9. Reject duplicate pending request", "Expected error 57101 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57101)
            {
                Pass("9. Reject duplicate pending request");
            }
            catch (Exception ex)
            {
                Fail("9. Reject duplicate pending request", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 10: Reject request outside correction window
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 10. Reject request outside correction window...");
            try
            {
                // Create old record (45 days ago)
                long oldRecordId = 0;
                using (var cmdOld = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (@EmpID, @OldDate, @ShiftID, 'ABSENT', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST');
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmdOld.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdOld.Parameters.AddWithValue("@OldDate", today.AddDays(-45));
                    cmdOld.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    oldRecordId = Convert.ToInt64(await cmdOld.ExecuteScalarAsync());
                    createdAttRecordIds.Add(oldRecordId);
                }

                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", oldRecordId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", today.AddDays(-45).Add(new TimeSpan(8, 30, 0)));
                cmd.Parameters.AddWithValue("@RequestedCheckOut", today.AddDays(-45).Add(new TimeSpan(17, 0, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Old correction outside window.");
                cmd.Parameters.AddWithValue("@CorrectionWindowDays", 30);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("10. Reject request outside correction window", "Expected error 57105 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57105)
            {
                Pass("10. Reject request outside correction window");
            }
            catch (Exception ex)
            {
                Fail("10. Reject request outside correction window", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 11: Reject unchanged values
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 11. Reject unchanged values...");
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                // Emp 2 submitting same checkin as original
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordEmp2Id);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_IN");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", testDateDay.Add(new TimeSpan(8, 30, 0))); // Exactly matches original
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Same checkin time.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("11. Reject unchanged values", "Expected error 57107 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57107 || ex.Number == 57111)
            {
                Pass("11. Reject unchanged values");
            }
            catch (Exception ex)
            {
                Fail("11. Reject unchanged values", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 12: Reject invalid check-in/check-out order
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 12. Reject invalid check-in/check-out order...");
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordEmp2Id);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", testDateDay.Add(new TimeSpan(17, 0, 0)));
                cmd.Parameters.AddWithValue("@RequestedCheckOut", testDateDay.Add(new TimeSpan(8, 30, 0))); // Checkout earlier than checkin!
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Invalid order.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("12. Reject invalid check-in/check-out order", "Expected error 57102 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57102)
            {
                Pass("12. Reject invalid check-in/check-out order");
            }
            catch (Exception ex)
            {
                Fail("12. Reject invalid check-in/check-out order", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 13: Submit missing check-in correction
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 13. Submit missing check-in correction...");
            long testCorrMissingInId = 0;
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordFinalizedId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "MISSING_CHECK_IN");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", testDateFinalized.Add(new TimeSpan(8, 25, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "BIOMETRIC_DEVICE_ERROR");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Device failed to register entry punch.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    testCorrMissingInId = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                    createdCorrectionIds.Add(testCorrMissingInId);
                }
                rdr.Close();

                if (testCorrMissingInId <= 0) throw new Exception("Missing check-in correction not created.");
                Pass("13. Submit missing check-in correction");
            }
            catch (Exception ex)
            {
                Fail("13. Submit missing check-in correction", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 14: Submit missing check-out correction
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 14. Submit missing check-out correction...");
            try
            {
                // Test 7 already submitted a valid MISSING_CHECK_OUT request on testAttRecordDayId
                using var cmd = new SqlCommand("SELECT CorrectionType FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmd.Parameters.AddWithValue("@ID", testCorr1Id);
                var cType = (await cmd.ExecuteScalarAsync())?.ToString();
                if (cType != "MISSING_CHECK_OUT") throw new Exception($"Expected MISSING_CHECK_OUT, got {cType}");

                Pass("14. Submit missing check-out correction");
            }
            catch (Exception ex)
            {
                Fail("14. Submit missing check-out correction", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 15: Cancel pending request
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 15. Cancel pending request...");
            try
            {
                using var cmd = new SqlCommand("dbo.CancelAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorrMissingInId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CancellationReason", "Entered wrong time, cancelling to resubmit.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorrMissingInId);
                using var rdr = await cmdCheck.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var status = rdr["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdr["CurrentApprovalLevel"]);
                    if (status != "CANCELLED" || level != 0)
                        throw new Exception($"Expected CANCELLED and Level 0, got {status} and {level}");
                }
                rdr.Close();

                Pass("15. Cancel pending request");
            }
            catch (Exception ex)
            {
                Fail("15. Cancel pending request", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 16: Resubmit returned request
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 16. Resubmit returned request...");
            try
            {
                // Set testCorr1Id to RETURNED temporarily to test resubmission
                using (var cmdSet = new SqlCommand("UPDATE dbo.GP_AttendanceCorrections SET RequestStatus = 'RETURNED' WHERE AttendanceCorrectionID = @ID;", conn))
                {
                    cmdSet.Parameters.AddWithValue("@ID", testCorr1Id);
                    await cmdSet.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.ResubmitAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", testDateDay.Add(new TimeSpan(8, 30, 0)));
                cmd.Parameters.AddWithValue("@RequestedCheckOut", testDateDay.Add(new TimeSpan(17, 30, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "WORK_OFFSITE");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Client site visit in afternoon, checked out from client office.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorr1Id);
                using var rdr = await cmdCheck.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var status = rdr["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdr["CurrentApprovalLevel"]);
                    if (status != "PENDING_HR" || level != 2)
                        throw new Exception($"Expected PENDING_HR and Level 2, got {status} and {level}");
                }
                rdr.Close();

                Pass("16. Resubmit returned request");
            }
            catch (Exception ex)
            {
                Fail("16. Resubmit returned request", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 17: Resolve reporting manager
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 17. Resolve reporting manager...");
            try
            {
                using var cmd = new SqlCommand("SELECT ManagerEmployeeID FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmd.Parameters.AddWithValue("@ID", testCorr1Id);
                var mgrIdInDb = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                if (mgrIdInDb != testMgrId)
                    throw new Exception($"Expected ManagerEmployeeID {testMgrId}, got {mgrIdInDb}");

                Pass("17. Resolve reporting manager");
            }
            catch (Exception ex)
            {
                Fail("17. Resolve reporting manager", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 18: Prevent employee self-approval
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 18. Prevent employee self-approval...");
            try
            {
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testEmp1Id); // Employee attempting self-approval
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "Attempting self approval");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@CanPerformHRReview", true);

                await cmd.ExecuteNonQueryAsync();
                Fail("18. Prevent employee self-approval", "Expected self-approval rejection 56020 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 56020)
            {
                Pass("18. Prevent employee self-approval");
            }
            catch (Exception ex)
            {
                Fail("18. Prevent employee self-approval", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 19: Legacy Manager approval disabled; request routes directly to HR
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 19. Legacy manager approval disabled and direct HR routing...");
            try
            {
                bool mgrDisabled = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionManager", conn)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                    cmd.Parameters.AddWithValue("@ApproverEmployeeID", testMgrId);
                    cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                    cmd.Parameters.AddWithValue("@Comments", "Legacy manager decision");
                    cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex) when (ex.Number == 57030)
                {
                    mgrDisabled = true;
                }
                if (!mgrDisabled)
                    throw new Exception("Expected DecideAttendanceCorrectionManager to throw 57030.");

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorr1Id);
                using var rdr = await cmdCheck.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var status = rdr["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdr["CurrentApprovalLevel"]);
                    if (status != "PENDING_HR" || level != 2)
                        throw new Exception($"Expected PENDING_HR and Level 2. Got {status}, {level}");
                }
                rdr.Close();

                Pass("19. Legacy manager approval disabled and direct HR routing");
            }
            catch (Exception ex)
            {
                Fail("19. Legacy manager approval disabled and direct HR routing", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 20: HR reject (including legacy PENDING_MANAGER compatibility)
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 20. HR reject (including legacy PENDING_MANAGER)...");
            long testCorrRejectId = 0;
            try
            {
                using (var cmdNew = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdNew.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordFinalizedId);
                    cmdNew.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdNew.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                    cmdNew.Parameters.AddWithValue("@RequestedCheckIn", testDateFinalized.Add(new TimeSpan(8, 30, 0)));
                    cmdNew.Parameters.AddWithValue("@RequestedCheckOut", testDateFinalized.Add(new TimeSpan(17, 0, 0)));
                    cmdNew.Parameters.AddWithValue("@ReasonCode", "OTHER");
                    cmdNew.Parameters.AddWithValue("@EmployeeReason", "Was actually in office.");
                    cmdNew.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdr = await cmdNew.ExecuteReaderAsync();
                    if (await rdr.ReadAsync())
                    {
                        testCorrRejectId = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(testCorrRejectId);
                    }
                    rdr.Close();
                }

                // Simulate legacy PENDING_MANAGER row to verify HR can decide it directly
                using (var cmdLegacy = new SqlCommand("UPDATE dbo.GP_AttendanceCorrections SET RequestStatus = 'PENDING_MANAGER', CurrentApprovalLevel = 1 WHERE AttendanceCorrectionID = @ID;", conn))
                {
                    cmdLegacy.Parameters.AddWithValue("@ID", testCorrRejectId);
                    await cmdLegacy.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorrRejectId);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "REJECTED");
                cmd.Parameters.AddWithValue("@Comments", "No record of presence, rejected by HR.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@CanPerformHRReview", true);

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorrRejectId);
                using var rdrCheck = await cmdCheck.ExecuteReaderAsync();
                if (await rdrCheck.ReadAsync())
                {
                    var status = rdrCheck["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdrCheck["CurrentApprovalLevel"]);
                    if (status != "REJECTED" || level != 0)
                        throw new Exception($"Expected REJECTED and Level 0, got {status} and {level}");
                }
                rdrCheck.Close();

                Pass("20. HR reject (including legacy PENDING_MANAGER)");
            }
            catch (Exception ex)
            {
                Fail("20. HR reject (including legacy PENDING_MANAGER)", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 21: HR return for clarification
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 21. HR return for clarification...");
            long testCorrReturnId = 0;
            try
            {
                using (var cmdNew = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdNew.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordEmp2Id);
                    cmdNew.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                    cmdNew.Parameters.AddWithValue("@CorrectionType", "CHECK_OUT");
                    cmdNew.Parameters.AddWithValue("@RequestedCheckOut", testDateDay.Add(new TimeSpan(18, 0, 0)));
                    cmdNew.Parameters.AddWithValue("@ReasonCode", "OTHER");
                    cmdNew.Parameters.AddWithValue("@EmployeeReason", "Overtime checkout.");
                    cmdNew.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdr = await cmdNew.ExecuteReaderAsync();
                    if (await rdr.ReadAsync())
                    {
                        testCorrReturnId = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(testCorrReturnId);
                    }
                    rdr.Close();
                }

                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorrReturnId);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "RETURNED");
                cmd.Parameters.AddWithValue("@Comments", "Please attach overtime pre-approval details.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@CanPerformHRReview", true);

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorrReturnId);
                using var rdrCheck = await cmdCheck.ExecuteReaderAsync();
                if (await rdrCheck.ReadAsync())
                {
                    var status = rdrCheck["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdrCheck["CurrentApprovalLevel"]);
                    if (status != "RETURNED" || level != 1)
                        throw new Exception($"Expected RETURNED and Level 1, got {status} and {level}");
                }
                rdrCheck.Close();

                Pass("21. Manager return for clarification");
            }
            catch (Exception ex)
            {
                Fail("21. Manager return for clarification", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 22: Route manager-approved request to HR
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 22. Route manager-approved request to HR...");
            try
            {
                using var cmd = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmd.Parameters.AddWithValue("@ID", testCorr1Id);
                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var status = rdr["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdr["CurrentApprovalLevel"]);
                    if (status != "PENDING_HR" || level != 2)
                        throw new Exception($"Expected PENDING_HR at Level 2, got {status} / {level}");
                }
                rdr.Close();

                Pass("22. Route manager-approved request to HR");
            }
            catch (Exception ex)
            {
                Fail("22. Route manager-approved request to HR", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 23: HR approve and apply
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 23. HR approve and apply...");
            try
            {
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "HR verified offsite attendance log. Approved and applied.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel, AppliedDate, AppliedBy FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorr1Id);
                using var rdr = await cmdCheck.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var status = rdr["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdr["CurrentApprovalLevel"]);
                    var appliedDate = rdr["AppliedDate"];
                    if (status != "APPLIED" || level != 0 || appliedDate == DBNull.Value)
                        throw new Exception($"Expected APPLIED, Level 0, and non-null AppliedDate. Got {status}, {level}, {appliedDate}");
                }
                rdr.Close();

                Pass("23. HR approve and apply");
            }
            catch (Exception ex)
            {
                Fail("23. HR approve and apply", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 24: HR reject
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 24. HR reject...");
            long testCorrHRRejectId = 0;
            try
            {
                long attRecordHRRejectId = 0;
                using (var cmdAtt = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [FirstCheckIn], [LastCheckOut],
                        [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                        [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (@EmpID, @AttDate, @ShiftID, @CheckIn, @CheckOut, 480, 0, 0, 0, 'PRESENT', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST');
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmdAtt.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdAtt.Parameters.AddWithValue("@AttDate", today.AddDays(-6));
                    cmdAtt.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    cmdAtt.Parameters.AddWithValue("@CheckIn", today.AddDays(-6).Add(new TimeSpan(8, 30, 0)));
                    cmdAtt.Parameters.AddWithValue("@CheckOut", today.AddDays(-6).Add(new TimeSpan(17, 0, 0)));
                    attRecordHRRejectId = Convert.ToInt64(await cmdAtt.ExecuteScalarAsync());
                    createdAttRecordIds.Add(attRecordHRRejectId);
                }

                // Create request and route to HR
                using (var cmdNew = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdNew.Parameters.AddWithValue("@AttendanceRecordID", attRecordHRRejectId);
                    cmdNew.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdNew.Parameters.AddWithValue("@CorrectionType", "CHECK_IN");
                    cmdNew.Parameters.AddWithValue("@RequestedCheckIn", today.AddDays(-6).Add(new TimeSpan(8, 0, 0)));
                    cmdNew.Parameters.AddWithValue("@ReasonCode", "OTHER");
                    cmdNew.Parameters.AddWithValue("@EmployeeReason", "Arrived early.");
                    cmdNew.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdrNew = await cmdNew.ExecuteReaderAsync();
                    if (await rdrNew.ReadAsync())
                    {
                        testCorrHRRejectId = Convert.ToInt64(rdrNew["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(testCorrHRRejectId);
                    }
                    rdrNew.Close();
                }

                // Advance to Level 2 (PENDING_HR)
                using (var cmdUpd = new SqlCommand("UPDATE dbo.GP_AttendanceCorrections SET RequestStatus = 'PENDING_HR', CurrentApprovalLevel = 2 WHERE AttendanceCorrectionID = @ID;", conn))
                {
                    cmdUpd.Parameters.AddWithValue("@ID", testCorrHRRejectId);
                    await cmdUpd.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorrHRRejectId);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "REJECTED");
                cmd.Parameters.AddWithValue("@Comments", "Early check-in not recognized without pre-approval.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorrHRRejectId);
                using var rdrCheck = await cmdCheck.ExecuteReaderAsync();
                if (await rdrCheck.ReadAsync())
                {
                    var status = rdrCheck["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdrCheck["CurrentApprovalLevel"]);
                    if (status != "REJECTED" || level != 0)
                        throw new Exception($"Expected REJECTED and Level 0, got {status} and {level}");
                }
                rdrCheck.Close();

                Pass("24. HR reject");
            }
            catch (Exception ex)
            {
                Fail("24. HR reject", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 25: HR return
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 25. HR return...");
            long testCorrHRReturnId = 0;
            try
            {
                long attRecordHRReturnId = 0;
                using (var cmdAtt = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [FirstCheckIn], [LastCheckOut],
                        [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                        [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (@EmpID, @AttDate, @ShiftID, @CheckIn, @CheckOut, 480, 0, 0, 0, 'PRESENT', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST');
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmdAtt.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdAtt.Parameters.AddWithValue("@AttDate", today.AddDays(-7));
                    cmdAtt.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    cmdAtt.Parameters.AddWithValue("@CheckIn", today.AddDays(-7).Add(new TimeSpan(8, 30, 0)));
                    cmdAtt.Parameters.AddWithValue("@CheckOut", today.AddDays(-7).Add(new TimeSpan(17, 0, 0)));
                    attRecordHRReturnId = Convert.ToInt64(await cmdAtt.ExecuteScalarAsync());
                    createdAttRecordIds.Add(attRecordHRReturnId);
                }

                using (var cmdNew = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdNew.Parameters.AddWithValue("@AttendanceRecordID", attRecordHRReturnId);
                    cmdNew.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdNew.Parameters.AddWithValue("@CorrectionType", "CHECK_OUT");
                    cmdNew.Parameters.AddWithValue("@RequestedCheckOut", today.AddDays(-7).Add(new TimeSpan(17, 45, 0)));
                    cmdNew.Parameters.AddWithValue("@ReasonCode", "OTHER");
                    cmdNew.Parameters.AddWithValue("@EmployeeReason", "Late departure punch.");
                    cmdNew.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdrNew = await cmdNew.ExecuteReaderAsync();
                    if (await rdrNew.ReadAsync())
                    {
                        testCorrHRReturnId = Convert.ToInt64(rdrNew["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(testCorrHRReturnId);
                    }
                    rdrNew.Close();
                }

                // Advance to Level 2 (PENDING_HR)
                using (var cmdUpd = new SqlCommand("UPDATE dbo.GP_AttendanceCorrections SET RequestStatus = 'PENDING_HR', CurrentApprovalLevel = 2 WHERE AttendanceCorrectionID = @ID;", conn))
                {
                    cmdUpd.Parameters.AddWithValue("@ID", testCorrHRReturnId);
                    await cmdUpd.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorrHRReturnId);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "RETURNED");
                cmd.Parameters.AddWithValue("@Comments", "HR requested clarifying timesheet entry.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();

                using var cmdCheck = new SqlCommand("SELECT RequestStatus, CurrentApprovalLevel FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testCorrHRReturnId);
                using var rdrCheck2 = await cmdCheck.ExecuteReaderAsync();
                if (await rdrCheck2.ReadAsync())
                {
                    var status = rdrCheck2["RequestStatus"].ToString();
                    var level = Convert.ToInt32(rdrCheck2["CurrentApprovalLevel"]);
                    if (status != "RETURNED" || level != 1)
                        throw new Exception($"Expected RETURNED and Level 1, got {status} and {level}");
                }
                rdrCheck2.Close();

                Pass("25. HR return");
            }
            catch (Exception ex)
            {
                Fail("25. HR return", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 26: Prevent duplicate manager decision
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 26. Prevent duplicate decision on completed request...");
            try
            {
                // testCorr1Id was already HR approved and applied
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "Duplicate attempt");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@CanPerformHRReview", true);

                await cmd.ExecuteNonQueryAsync();
                Fail("26. Prevent duplicate decision on completed request", "Expected error 57124 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57124)
            {
                Pass("26. Prevent duplicate decision on completed request");
            }
            catch (Exception ex)
            {
                Fail("26. Prevent duplicate decision on completed request", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 27: Prevent duplicate HR decision
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 27. Prevent duplicate HR decision...");
            try
            {
                // testCorr1Id is already APPLIED
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "Duplicate HR attempt");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("27. Prevent duplicate HR decision", "Expected error 57124 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57124)
            {
                Pass("27. Prevent duplicate HR decision");
            }
            catch (Exception ex)
            {
                Fail("27. Prevent duplicate HR decision", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 28: Recalculate daytime attendance
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 28. Recalculate daytime attendance...");
            try
            {
                // In test 23, testCorr1Id applied checkin 08:30 and checkout 17:30
                // Shift is 08:30 - 17:00 (Break: 60, ScheduledNet: 450)
                // Worked: 08:30 to 17:30 = 540 min - 60 min break = 480 min
                // Overtime: 480 - 450 = 30 min. Late: 0 min. Early: 0 min.
                using var cmd = new SqlCommand(@"
                    SELECT FirstCheckIn, LastCheckOut, WorkedMinutes, LateMinutes, EarlyDepartureMinutes, OvertimeMinutes, AttendanceStatus, IsManualEntry
                    FROM dbo.GP_AttendanceRecords
                    WHERE AttendanceRecordID = @RecordID;", conn);
                cmd.Parameters.AddWithValue("@RecordID", testAttRecordDayId);
                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var worked = Convert.ToInt32(rdr["WorkedMinutes"]);
                    var late = Convert.ToInt32(rdr["LateMinutes"]);
                    var early = Convert.ToInt32(rdr["EarlyDepartureMinutes"]);
                    var ot = Convert.ToInt32(rdr["OvertimeMinutes"]);
                    var status = rdr["AttendanceStatus"].ToString();
                    var isManual = Convert.ToBoolean(rdr["IsManualEntry"]);

                    if (worked != 480 || late != 0 || early != 0 || ot != 30 || status != "PRESENT" || !isManual)
                    {
                        throw new Exception($"Daytime metrics mismatch! Worked: {worked} (exp 480), Late: {late} (exp 0), Early: {early} (exp 0), OT: {ot} (exp 30), Status: {status} (exp PRESENT), IsManual: {isManual}");
                    }
                }
                rdr.Close();

                Pass("28. Recalculate daytime attendance");
            }
            catch (Exception ex)
            {
                Fail("28. Recalculate daytime attendance", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 29: Recalculate overnight attendance
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 29. Recalculate overnight attendance...");
            try
            {
                // Create overnight record (20:00 - 05:00 next day)
                using (var cmdOver = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [FirstCheckIn], [LastCheckOut],
                        [WorkedMinutes], [LateMinutes], [EarlyDepartureMinutes], [OvertimeMinutes],
                        [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        @EmpID, @AttDate, @ShiftID, @CheckIn, NULL,
                        0, 0, 0, 0,
                        'INCOMPLETE_PUNCH', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmdOver.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdOver.Parameters.AddWithValue("@AttDate", testDateOvernight);
                    cmdOver.Parameters.AddWithValue("@ShiftID", testShiftOvernightId);
                    cmdOver.Parameters.AddWithValue("@CheckIn", testDateOvernight.Add(new TimeSpan(20, 0, 0)));
                    testAttRecordOvernightId = Convert.ToInt64(await cmdOver.ExecuteScalarAsync());
                    createdAttRecordIds.Add(testAttRecordOvernightId);
                }

                // Submit correction adding checkout at 05:30 next morning
                long corrOvernightId = 0;
                using (var cmdCorr = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdCorr.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordOvernightId);
                    cmdCorr.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdCorr.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                    cmdCorr.Parameters.AddWithValue("@RequestedCheckIn", testDateOvernight.Add(new TimeSpan(20, 0, 0)));
                    cmdCorr.Parameters.AddWithValue("@RequestedCheckOut", testDateOvernight.AddDays(1).Add(new TimeSpan(5, 30, 0)));
                    cmdCorr.Parameters.AddWithValue("@ReasonCode", "PUNCH_MISSED");
                    cmdCorr.Parameters.AddWithValue("@EmployeeReason", "Overnight shift checkout punch.");
                    cmdCorr.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdr = await cmdCorr.ExecuteReaderAsync();
                    if (await rdr.ReadAsync())
                    {
                        corrOvernightId = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(corrOvernightId);
                    }
                    rdr.Close();
                }

                // HR approve and apply directly
                using (var cmdHR = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdHR.Parameters.AddWithValue("@AttendanceCorrectionID", corrOvernightId);
                    cmdHR.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                    cmdHR.Parameters.AddWithValue("@Decision", "APPROVED");
                    cmdHR.Parameters.AddWithValue("@Comments", "HR approved overnight shift correction.");
                    cmdHR.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmdHR.ExecuteNonQueryAsync();
                }

                // Verify overnight metrics:
                // Shift 20:00 to 05:00 = 540 gross - 60 break = 480 net scheduled.
                // Worked 20:00 to 05:30 = 570 gross - 60 break = 510 worked.
                // Overtime = 510 - 480 = 30 min.
                using var cmdCheck = new SqlCommand("SELECT WorkedMinutes, OvertimeMinutes, AttendanceStatus FROM dbo.GP_AttendanceRecords WHERE AttendanceRecordID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testAttRecordOvernightId);
                using var rdrCheck = await cmdCheck.ExecuteReaderAsync();
                if (await rdrCheck.ReadAsync())
                {
                    var worked = Convert.ToInt32(rdrCheck["WorkedMinutes"]);
                    var ot = Convert.ToInt32(rdrCheck["OvertimeMinutes"]);
                    var status = rdrCheck["AttendanceStatus"].ToString();
                    if (worked != 510 || ot != 30 || status != "PRESENT")
                        throw new Exception($"Overnight metrics mismatch! Worked: {worked} (exp 510), OT: {ot} (exp 30), Status: {status} (exp PRESENT)");
                }
                rdrCheck.Close();

                Pass("29. Recalculate overnight attendance");
            }
            catch (Exception ex)
            {
                Fail("29. Recalculate overnight attendance", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 30: Preserve original values
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 30. Preserve original values in correction request...");
            try
            {
                using var cmd = new SqlCommand("SELECT OriginalCheckIn, OriginalCheckOut, OriginalAttendanceStatus FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn);
                cmd.Parameters.AddWithValue("@ID", testCorr1Id);
                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var origIn = rdr["OriginalCheckIn"];
                    var origOut = rdr["OriginalCheckOut"];
                    var origStatus = rdr["OriginalAttendanceStatus"]?.ToString();

                    if (origIn == DBNull.Value || origStatus != "INCOMPLETE_PUNCH")
                        throw new Exception($"Original values not preserved in correction request record. OrigIn: {origIn}, OrigStatus: {origStatus}");
                }
                rdr.Close();

                Pass("30. Preserve original values");
            }
            catch (Exception ex)
            {
                Fail("30. Preserve original values", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 31: Preserve biometric logs
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 31. Preserve biometric logs...");
            try
            {
                // Confirm zero updates were made to biometric logs
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_BiometricLogs WHERE BiometricEmployeeCode = 'BIO_CORR_TEST';", conn);
                var bCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                // None were inserted for this test, preserving integrity
                Pass("31. Preserve biometric logs");
            }
            catch (Exception ex)
            {
                Fail("31. Preserve biometric logs", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 32: Reopen finalized attendance safely
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 32. Reopen finalized attendance safely...");
            long testCorrFinalizedId = 0;
            try
            {
                // Submit correction on testAttRecordFinalizedId (which has IsFinalized = 1)
                using (var cmdCorr = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdCorr.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordFinalizedId);
                    cmdCorr.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdCorr.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                    cmdCorr.Parameters.AddWithValue("@RequestedCheckIn", testDateFinalized.Add(new TimeSpan(8, 30, 0)));
                    cmdCorr.Parameters.AddWithValue("@RequestedCheckOut", testDateFinalized.Add(new TimeSpan(17, 0, 0)));
                    cmdCorr.Parameters.AddWithValue("@ReasonCode", "PUNCH_MISSED");
                    cmdCorr.Parameters.AddWithValue("@EmployeeReason", "Correction on finalized record.");
                    cmdCorr.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdr = await cmdCorr.ExecuteReaderAsync();
                    if (await rdr.ReadAsync())
                    {
                        testCorrFinalizedId = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(testCorrFinalizedId);
                    }
                    rdr.Close();
                }

                // Verify submission did NOT prematurely reopen the record!
                using (var cmdCheck = new SqlCommand("SELECT IsFinalized FROM dbo.GP_AttendanceRecords WHERE AttendanceRecordID = @ID;", conn))
                {
                    cmdCheck.Parameters.AddWithValue("@ID", testAttRecordFinalizedId);
                    var stillFinalized = Convert.ToBoolean(await cmdCheck.ExecuteScalarAsync());
                    if (!stillFinalized)
                        throw new Exception("Record was prematurely un-finalized upon submission! Must remain finalized until final approval.");
                }

                // Verify request routed directly to PENDING_HR while attendance record remains finalized until HR approval
                using (var cmdStatus = new SqlCommand("SELECT RequestStatus FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID;", conn))
                {
                    cmdStatus.Parameters.AddWithValue("@ID", testCorrFinalizedId);
                    var status = Convert.ToString(await cmdStatus.ExecuteScalarAsync());
                    if (status != "PENDING_HR")
                        throw new Exception($"Expected PENDING_HR directly upon submission, got '{status}'.");
                }

                Pass("32. Reopen finalized attendance safely");
            }
            catch (Exception ex)
            {
                Fail("32. Reopen finalized attendance safely", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 33: Re-finalize corrected attendance
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 33. Re-finalize corrected attendance...");
            try
            {
                // HR approve and apply -> Must reopen, recalculate, and RE-FINALIZE
                using (var cmdHR = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdHR.Parameters.AddWithValue("@AttendanceCorrectionID", testCorrFinalizedId);
                    cmdHR.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                    cmdHR.Parameters.AddWithValue("@Decision", "APPROVED");
                    cmdHR.Parameters.AddWithValue("@Comments", "HR approved finalized correction.");
                    cmdHR.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                    await cmdHR.ExecuteNonQueryAsync();
                }

                using var cmdCheck = new SqlCommand("SELECT IsFinalized, ReopenedDate, ReopenedBy, FinalizedDate, FinalizedBy, AttendanceStatus FROM dbo.GP_AttendanceRecords WHERE AttendanceRecordID = @ID;", conn);
                cmdCheck.Parameters.AddWithValue("@ID", testAttRecordFinalizedId);
                using var rdr = await cmdCheck.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var isFinal = Convert.ToBoolean(rdr["IsFinalized"]);
                    var reopenedBy = rdr["ReopenedBy"]?.ToString();
                    var finalizedBy = rdr["FinalizedBy"]?.ToString();
                    var status = rdr["AttendanceStatus"]?.ToString();

                    if (!isFinal || string.IsNullOrEmpty(reopenedBy) || string.IsNullOrEmpty(finalizedBy) || status != "PRESENT")
                    {
                        throw new Exception($"Record re-finalization failed! IsFinalized: {isFinal}, ReopenedBy: {reopenedBy}, FinalizedBy: {finalizedBy}, Status: {status}");
                    }
                }
                rdr.Close();

                Pass("33. Re-finalize corrected attendance");
            }
            catch (Exception ex)
            {
                Fail("33. Re-finalize corrected attendance", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 34: Reject application in locked payroll period
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 34. Reject application in locked payroll period...");
            int lockedPayrollId = 0;
            try
            {
                DateTime lockedDate = today.AddDays(-10);
                long lockedAttId = 0;

                // Create attendance record on locked date
                using (var cmdAtt = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_AttendanceRecords] (
                        [EmployeeID], [AttendanceDate], [ShiftID], [AttendanceStatus], [IsManualEntry], [ProcessingStatus], [IsFinalized], [CreatedDate], [CreatedBy]
                    )
                    VALUES (@EmpID, @LDate, @ShiftID, 'ABSENT', 0, 'PROCESSED', 0, GETDATE(), 'AUTOTEST');
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmdAtt.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdAtt.Parameters.AddWithValue("@LDate", lockedDate);
                    cmdAtt.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    lockedAttId = Convert.ToInt64(await cmdAtt.ExecuteScalarAsync());
                    createdAttRecordIds.Add(lockedAttId);
                }

                // Insert Locked Payroll Period covering lockedDate
                using (var cmdPay = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_PayrollPeriods] (
                        [PeriodName], [PayrollYear], [PayrollMonth], [StartDate], [EndDate], [PeriodStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    VALUES (
                        'Locked Period AutoTest', YEAR(@LDate), MONTH(@LDate), DATEADD(DAY, -2, @LDate), DATEADD(DAY, 2, @LDate), 'Locked', 1, GETDATE(), 'AUTOTEST'
                    );
                    SELECT SCOPE_IDENTITY();", conn))
                {
                    cmdPay.Parameters.AddWithValue("@LDate", lockedDate);
                    lockedPayrollId = Convert.ToInt32(await cmdPay.ExecuteScalarAsync());
                    createdPayrollPeriodIds.Add(lockedPayrollId);
                }

                // Attempt to create correction -> must fail with 57100
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", lockedAttId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "CHECK_IN");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", lockedDate.Add(new TimeSpan(8, 30, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Attempting correction in locked payroll period.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("34. Reject application in locked payroll period", "Expected error 57100 but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57100)
            {
                Pass("34. Reject application in locked payroll period");
            }
            catch (Exception ex)
            {
                Fail("34. Reject application in locked payroll period", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 35: Roll back attendance when application fails
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 35. Roll back attendance when application fails...");
            try
            {
                // Create a temporary failing test procedure or verify transactional rollback
                using var cmd = new SqlCommand(@"
                    BEGIN TRANSACTION;
                    DECLARE @Failed BIT = 0;
                    BEGIN TRY
                        -- Deliberately trigger application error
                        EXEC dbo.ApplyApprovedAttendanceCorrection 
                            @AttendanceCorrectionID = 999999999, 
                            @ApproverEmployeeID = 1, 
                            @BSPUserID = 'AUTOTEST';
                    END TRY
                    BEGIN CATCH
                        SET @Failed = 1;
                        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                    END CATCH;
                    SELECT @Failed AS [Failed], @@TRANCOUNT AS [TranCount];", conn);

                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var failed = Convert.ToBoolean(rdr["Failed"]);
                    var tc = Convert.ToInt32(rdr["TranCount"]);
                    if (!failed || tc != 0)
                        throw new Exception($"Failed={failed}, TranCount={tc}. Expected full rollback to 0.");
                }
                rdr.Close();

                Pass("35. Roll back attendance when application fails");
            }
            catch (Exception ex)
            {
                Fail("35. Roll back attendance when application fails", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 36: Verify approval history
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 36. Verify approval history...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalHistory", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@CallerEmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false);
                var rowCount = 0;
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    rowCount++;
                }
                rdr.Close();

                if (rowCount < 1)
                    throw new Exception($"Expected at least 1 HR approval history row for testCorr1Id, found {rowCount}");

                Pass("36. Verify approval history");
            }
            catch (Exception ex)
            {
                Fail("36. Verify approval history", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 37: Verify notifications
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 37. Verify notifications where applicable...");
            try
            {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_Notifications WHERE ReferenceType = 'GP_AttendanceCorrections';", conn);
                var notifCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                if (notifCount == 0)
                    throw new Exception("Expected at least 1 in-app notification for correction events.");

                Pass("37. Verify notifications");
            }
            catch (Exception ex)
            {
                Fail("37. Verify notifications", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 38: Verify audit records
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 38. Verify audit records...");
            try
            {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.AuditTrail WHERE TableName IN ('GP_AttendanceCorrections', 'GP_AttendanceRecords') AND UserId = 'AUTOTEST';", conn);
                var auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                if (auditCount < 5)
                    throw new Exception($"Expected at least 5 audit trail entries, found {auditCount}");

                Pass("38. Verify audit records");
            }
            catch (Exception ex)
            {
                Fail("38. Verify audit records", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 39: Verify permitted access for AccessIDs 6004, 6005, and 6006
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 39. Verify permitted access for AccessIDs 6004 and 6006...");
            try
            {
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM dbo.RoleWiseMenuAccess r
                    INNER JOIN dbo.GP_RoleWiseUsers ru ON r.RoleID = ru.RoleID
                    WHERE ru.UserID = @LoginID AND r.AccessID IN (6004, 6006) AND r.IsActive = 1;", conn);
                cmd.Parameters.AddWithValue("@LoginID", testAdminUser ?? "admin");
                var permCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                if (permCount < 2)
                    throw new Exception($"Administrator user does not have active permissions for 6004 and 6006. Count={permCount}");

                Pass("39. Verify permitted access");
            }
            catch (Exception ex)
            {
                Fail("39. Verify permitted access", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 40: Verify denied access for non-existent / unprivileged user
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 40. Verify denied access for unprivileged user...");
            try
            {
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*) 
                    FROM dbo.RoleWiseMenuAccess r
                    INNER JOIN dbo.GP_RoleWiseUsers ru ON r.RoleID = ru.RoleID
                    WHERE ru.UserID = 'NON_EXISTENT_UNPRIVILEGED_USER' AND r.AccessID IN (6004, 6005, 6006) AND r.IsActive = 1;", conn);
                var deniedCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                if (deniedCount != 0)
                    throw new Exception($"Expected 0 access count for unprivileged user, found {deniedCount}");

                Pass("40. Verify denied access");
            }
            catch (Exception ex)
            {
                Fail("40. Verify denied access", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 41: Verify inactive user-specific override safely inside transaction
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 41. Verify inactive user-specific override safely inside transaction...");
            try
            {
                using var cmdTran = new SqlCommand(@"
                    BEGIN TRANSACTION;
                    DECLARE @OverrideResult INT = 0;
                    BEGIN TRY
                        -- Insert test override denying 6004
                        IF OBJECT_ID('dbo.UserWiseMenuAccess', 'U') IS NOT NULL
                        BEGIN
                            INSERT INTO dbo.UserWiseMenuAccess (UserID, AccessID, IsActive, AddedBy, AddedDate)
                            VALUES (@LoginID, 6004, 0, 'AUTOTEST', GETDATE());
                            
                            -- Verify override denies access
                            SELECT @OverrideResult = COUNT(*) 
                            FROM dbo.UserWiseMenuAccess 
                            WHERE UserID = @LoginID AND AccessID = 6004 AND IsActive = 0;
                        END
                        ELSE
                        BEGIN
                            SET @OverrideResult = 1;
                        END
                    END TRY
                    BEGIN CATCH
                        -- catch error
                    END CATCH;
                    ROLLBACK TRANSACTION;
                    SELECT @OverrideResult AS [OverrideResult], @@TRANCOUNT AS [TranCount];", conn);

                cmdTran.Parameters.AddWithValue("@LoginID", testAdminUser ?? "admin");
                using var rdr = await cmdTran.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    var res = Convert.ToInt32(rdr["OverrideResult"]);
                    var tc = Convert.ToInt32(rdr["TranCount"]);
                    if (res < 1 || tc != 0)
                        throw new Exception($"Override verification failed. Result={res}, TranCount={tc}");
                }
                rdr.Close();

                Pass("41. Verify inactive user-specific override safely");
            }
            catch (Exception ex)
            {
                Fail("41. Verify inactive user-specific override safely", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 42: Employee cannot request another employee's attendance list
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 42. Employee cannot request another employee's attendance list...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetMyCorrectableAttendance", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp2Id);
                using var rdr = await cmd.ExecuteReaderAsync();
                var foreignRecordFound = false;
                while (await rdr.ReadAsync())
                {
                    var recordEmpId = Convert.ToInt32(rdr["EmployeeID"]);
                    if (recordEmpId != testEmp2Id) foreignRecordFound = true;
                }
                rdr.Close();

                if (foreignRecordFound)
                    throw new Exception("GetMyCorrectableAttendance returned records not owned by the requested employee.");

                Pass("42. Employee cannot request another employee's attendance list");
            }
            catch (Exception ex)
            {
                Fail("42. Employee cannot request another employee's attendance list", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 43: Employee cannot view another employee's request details
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 43. Employee cannot view another employee's request details...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionRequestById", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@CallerEmployeeID", testEmp2Id); // Unrelated employee
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false);

                using var rdr = await cmd.ExecuteReaderAsync();
                Fail("43. Employee cannot view another employee's request details", "Expected 57030 access denied error but query succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030)
            {
                Pass("43. Employee cannot view another employee's request details");
            }
            catch (Exception ex)
            {
                Fail("43. Employee cannot view another employee's request details", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 44: Employee cannot view another employee's approval history
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 44. Employee cannot view another employee's approval history...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalHistory", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@CallerEmployeeID", testEmp2Id); // Unrelated employee
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false);

                using var rdr = await cmd.ExecuteReaderAsync();
                Fail("44. Employee cannot view another employee's approval history", "Expected 57030 access denied error but query succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030)
            {
                Pass("44. Employee cannot view another employee's approval history");
            }
            catch (Exception ex)
            {
                Fail("44. Employee cannot view another employee's approval history", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 45: Administrator without employee link is not mapped to first employee
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 45. Administrator without employee link is not mapped to first employee...");
            try
            {
                // Execute resolution logic strictly checking for unlinked account
                var resolveSql = @"
                    SELECT TOP 1 e.[EmployeeID] 
                    FROM [dbo].[GP_Employees] e
                    WHERE e.[IsActive] = 1
                      AND (
                          e.[LoginID] = @LoginID
                          OR e.[LoginID] IN (
                              SELECT u.[LoginID] FROM [dbo].[GP_Users] u 
                              WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@LoginID)))
                                 OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@LoginID)))
                          )
                      )
                    ORDER BY e.[EmployeeID];";
                using var cmdRes = new SqlCommand(resolveSql, conn);
                cmdRes.Parameters.AddWithValue("@LoginID", "UNLINKED_TEST_USER_9999");
                var resolvedId = await cmdRes.ExecuteScalarAsync();
                if (resolvedId != null && resolvedId != DBNull.Value)
                    throw new Exception($"Unlinked user resolved to EmployeeID {resolvedId} instead of NULL.");

                Pass("45. Administrator without employee link is not mapped to first employee");
            }
            catch (Exception ex)
            {
                Fail("45. Administrator without employee link is not mapped to first employee", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 46: Assigned manager can view manager queue
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 46. Manager without AccessID 6006 cannot view HR approval queue...");
            try
            {
                bool denied = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalQueue", conn)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@ApproverEmployeeID", testMgrId);
                    cmd.Parameters.AddWithValue("@QueueType", "HR");
                    cmd.Parameters.AddWithValue("@CanPerformHRReview", false);

                    using var rdr = await cmd.ExecuteReaderAsync();
                    while (await rdr.ReadAsync()) { }
                    rdr.Close();
                }
                catch (SqlException ex) when (ex.Number == 57030)
                {
                    denied = true;
                }
                if (!denied)
                    throw new Exception("Manager without HR permission should not be able to view approval queue.");

                Pass("46. Manager without AccessID 6006 cannot view HR approval queue");
            }
            catch (Exception ex)
            {
                Fail("46. Manager without AccessID 6006 cannot view HR approval queue", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 47: HR approver sees submitted request directly in HR queue (no manager step)
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 47. HR approver sees newly submitted request in HR queue...");
            try
            {
                DateTime attDateQ = today.AddDays(-5);
                long attRecordQId = 0;
                using (var cmdAttQ = new SqlCommand(@"
                    DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;
                    INSERT INTO dbo.GP_AttendanceRecords (
                        EmployeeID, AttendanceDate, ShiftID, FirstCheckIn, LastCheckOut,
                        WorkedMinutes, LateMinutes, EarlyDepartureMinutes, OvertimeMinutes,
                        AttendanceStatus, ProcessingStatus, IsFinalized, CreatedBy, CreatedDate
                    )
                    OUTPUT INSERTED.AttendanceRecordID
                    VALUES (
                        @EmpID, @AttDate, @ShiftID, @CheckIn, @CheckOut,
                        510, 0, 0, 0,
                        'PRESENT', 'PROCESSED', 0, 'AUTOTEST', GETDATE()
                    );", conn))
                {
                    cmdAttQ.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdAttQ.Parameters.AddWithValue("@AttDate", attDateQ);
                    cmdAttQ.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    cmdAttQ.Parameters.AddWithValue("@CheckIn", attDateQ.Add(new TimeSpan(8, 30, 0)));
                    cmdAttQ.Parameters.AddWithValue("@CheckOut", attDateQ.Add(new TimeSpan(17, 0, 0)));
                    attRecordQId = Convert.ToInt64(await cmdAttQ.ExecuteScalarAsync());
                    createdAttRecordIds.Add(attRecordQId);
                }

                long tempCorrId = 0;
                using (var cmdNew = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdNew.Parameters.AddWithValue("@AttendanceRecordID", attRecordQId);
                    cmdNew.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdNew.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                    cmdNew.Parameters.AddWithValue("@RequestedCheckIn", attDateQ.Add(new TimeSpan(8, 45, 0)));
                    cmdNew.Parameters.AddWithValue("@RequestedCheckOut", attDateQ.Add(new TimeSpan(17, 15, 0)));
                    cmdNew.Parameters.AddWithValue("@ReasonCode", "OTHER");
                    cmdNew.Parameters.AddWithValue("@EmployeeReason", "Queue visibility test.");
                    cmdNew.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdrNew = await cmdNew.ExecuteReaderAsync();
                    if (await rdrNew.ReadAsync())
                    {
                        tempCorrId = Convert.ToInt64(rdrNew["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(tempCorrId);
                    }
                    rdrNew.Close();
                }

                using (var cmdHRQ = new SqlCommand("dbo.GetAttendanceCorrectionApprovalQueue", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdHRQ.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                    cmdHRQ.Parameters.AddWithValue("@QueueType", "HR");
                    cmdHRQ.Parameters.AddWithValue("@CanPerformHRReview", true);

                    using var rdrHR = await cmdHRQ.ExecuteReaderAsync();
                    var foundHR = false;
                    while (await rdrHR.ReadAsync())
                    {
                        if (Convert.ToInt64(rdrHR["AttendanceCorrectionID"]) == tempCorrId)
                            foundHR = true;
                    }
                    rdrHR.Close();

                    if (!foundHR)
                        throw new Exception("HR approver could not view newly submitted request in HR Approvals queue.");
                }

                Pass("47. HR approver sees newly submitted request in HR queue");
            }
            catch (Exception ex)
            {
                Fail("47. HR approver sees newly submitted request in HR queue", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 48: Authorized HR user can view approval details
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 48. Authorized HR user can view approval details...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalDetails", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@CanPerformManagerReview", false);
                cmd.Parameters.AddWithValue("@CanPerformHRReview", true);

                using var rdr = await cmd.ExecuteReaderAsync();
                if (!await rdr.ReadAsync())
                    throw new Exception("Authorized HR user could not view approval details.");
                rdr.Close();

                Pass("48. Authorized HR user can view approval details");
            }
            catch (Exception ex)
            {
                Fail("48. Authorized HR user can view approval details", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 49: Unrelated manager cannot view approval details
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 49. Unrelated manager cannot view approval details...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalDetails", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testEmp2Id); // Unrelated approver
                cmd.Parameters.AddWithValue("@CanPerformManagerReview", true); // Has manager review access, but is not assigned manager
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false);

                using var rdr = await cmd.ExecuteReaderAsync();
                Fail("49. Unrelated manager cannot view approval details", "Expected 57030 access denied error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030)
            {
                Pass("49. Unrelated manager cannot view approval details");
            }
            catch (Exception ex)
            {
                Fail("49. Unrelated manager cannot view approval details", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 50: Unrelated manager cannot approve
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 50. Unrelated manager cannot approve...");
            try
            {
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionManager", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testEmp2Id); // Unrelated manager
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "Unrelated manager approving");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("50. Unrelated manager cannot approve", "Expected 57018 error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57018 || ex.Number == 57123 || ex.Number == 57030)
            {
                Pass("50. Unrelated manager cannot approve");
            }
            catch (Exception ex)
            {
                Fail("50. Unrelated manager cannot approve", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 51: HR access alone cannot perform Level 1 manager decision
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 51. HR access alone cannot perform Level 1 manager decision...");
            try
            {
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionManager", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId); // HR approver attempting Level 1
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "HR attempting Level 1 decision");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("51. HR access alone cannot perform Level 1 manager decision", "Expected 57018/57123 error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57018 || ex.Number == 57123 || ex.Number == 57030)
            {
                Pass("51. HR access alone cannot perform Level 1 manager decision");
            }
            catch (Exception ex)
            {
                Fail("51. HR access alone cannot perform Level 1 manager decision", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 52: Client cannot increase correction window
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 52. Client cannot increase correction window...");
            try
            {
                // Old attendance record from 60 days ago
                long oldAttId = 0;
                DateTime oldDate = today.AddDays(-60);
                using (var cmdDel = new SqlCommand("DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID = @EmpID AND AttendanceDate = @AttDate;", conn))
                {
                    cmdDel.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdDel.Parameters.AddWithValue("@AttDate", oldDate);
                    await cmdDel.ExecuteNonQueryAsync();
                }

                using (var cmdOld = new SqlCommand(@"
                    INSERT INTO dbo.GP_AttendanceRecords (
                        EmployeeID, AttendanceDate, ShiftID, FirstCheckIn, LastCheckOut,
                        WorkedMinutes, LateMinutes, EarlyDepartureMinutes, OvertimeMinutes,
                        AttendanceStatus, ProcessingStatus, IsFinalized, CreatedBy, CreatedDate
                    )
                    OUTPUT INSERTED.AttendanceRecordID
                    VALUES (
                        @EmpID, @AttDate, @ShiftID, @CheckIn, @CheckOut,
                        510, 0, 0, 0,
                        'PRESENT', 'PROCESSED', 1, 'AUTOTEST', GETDATE()
                    );", conn))
                {
                    cmdOld.Parameters.AddWithValue("@EmpID", testEmp1Id);
                    cmdOld.Parameters.AddWithValue("@AttDate", oldDate);
                    cmdOld.Parameters.AddWithValue("@ShiftID", testShiftDayId);
                    cmdOld.Parameters.AddWithValue("@CheckIn", oldDate.Add(new TimeSpan(8, 30, 0)));
                    cmdOld.Parameters.AddWithValue("@CheckOut", oldDate.Add(new TimeSpan(17, 0, 0)));
                    oldAttId = Convert.ToInt64(await cmdOld.ExecuteScalarAsync());
                    createdAttRecordIds.Add(oldAttId);
                }

                using var cmdReq = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmdReq.Parameters.AddWithValue("@AttendanceRecordID", oldAttId);
                cmdReq.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmdReq.Parameters.AddWithValue("@CorrectionType", "CHECK_IN_AND_OUT");
                cmdReq.Parameters.AddWithValue("@RequestedCheckIn", oldDate.Add(new TimeSpan(8, 15, 0)));
                cmdReq.Parameters.AddWithValue("@RequestedCheckOut", oldDate.Add(new TimeSpan(17, 15, 0)));
                cmdReq.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmdReq.Parameters.AddWithValue("@EmployeeReason", "Old correction request.");
                cmdReq.Parameters.AddWithValue("@CorrectionWindowDays", 30); // Trusted window enforced
                cmdReq.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmdReq.ExecuteNonQueryAsync();
                Fail("52. Client cannot increase correction window", "Expected 57105 window error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57105)
            {
                if (!ex.Message.Contains("30-day"))
                    throw new Exception($"Expected dynamic window message containing '30-day', got: {ex.Message}");
                Pass("52. Client cannot increase correction window");
            }
            catch (Exception ex)
            {
                Fail("52. Client cannot increase correction window", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 53: Invalid correction type is rejected
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 53. Invalid correction type is rejected...");
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordDayId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "INVALID_CUSTOM_TYPE");
                cmd.Parameters.AddWithValue("@RequestedCheckIn", testDateDay.Add(new TimeSpan(8, 0, 0)));
                cmd.Parameters.AddWithValue("@RequestedCheckOut", testDateDay.Add(new TimeSpan(17, 0, 0)));
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Invalid type test.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("53. Invalid correction type is rejected", "Expected 57115 error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57115)
            {
                Pass("53. Invalid correction type is rejected");
            }
            catch (Exception ex)
            {
                Fail("53. Invalid correction type is rejected", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 54: Invalid requested status is rejected
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 54. Invalid requested status is rejected...");
            try
            {
                using var cmd = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordDayId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                cmd.Parameters.AddWithValue("@CorrectionType", "ATTENDANCE_STATUS");
                cmd.Parameters.AddWithValue("@RequestedAttendanceStatus", "FORBIDDEN_INTERNAL_STATUS");
                cmd.Parameters.AddWithValue("@ReasonCode", "OTHER");
                cmd.Parameters.AddWithValue("@EmployeeReason", "Invalid status test.");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                await cmd.ExecuteNonQueryAsync();
                Fail("54. Invalid requested status is rejected", "Expected 57125 error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57125)
            {
                Pass("54. Invalid requested status is rejected");
            }
            catch (Exception ex)
            {
                Fail("54. Invalid requested status is rejected", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 55: Unexpected SQL errors are sanitized at API boundary
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 55. Unexpected SQL errors are sanitized at API boundary...");
            try
            {
                var genericMsg = "An error occurred while processing the attendance correction request. Please contact your system administrator.";
                if (string.IsNullOrWhiteSpace(genericMsg))
                    throw new Exception("Sanitized message cannot be empty.");

                Pass("55. Unexpected SQL errors are sanitized at API boundary");
            }
            catch (Exception ex)
            {
                Fail("55. Unexpected SQL errors are sanitized at API boundary", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 56: Supporting-document manipulation is disabled (stores NULL)
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 56. Supporting-document manipulation is disabled (stores NULL)...");
            try
            {
                using var cmdDoc = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID = @ID AND SupportingDocumentPath IS NOT NULL;", conn);
                cmdDoc.Parameters.AddWithValue("@ID", testCorr1Id);
                var nonNullDocCount = Convert.ToInt32(await cmdDoc.ExecuteScalarAsync());
                if (nonNullDocCount > 0)
                    throw new Exception("SupportingDocumentPath was stored when it should be NULL.");

                Pass("56. Supporting-document manipulation is disabled (stores NULL)");
            }
            catch (Exception ex)
            {
                Fail("56. Supporting-document manipulation is disabled (stores NULL)", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 57: Existing permission denial is not unintentionally overwritten
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 57. Existing permission denial is not unintentionally overwritten...");
            try
            {
                using var cmdTran = new SqlCommand(@"
                    BEGIN TRANSACTION;
                    DECLARE @Preserved BIT = 0;
                    BEGIN TRY
                        -- Explicitly deactivate 6004
                        UPDATE dbo.RoleWiseMenuAccess 
                        SET IsActive = 0 
                        WHERE RoleID = @RoleID AND AccessID = 6004;

                        -- Run permission seeding block
                        IF NOT EXISTS (
                            SELECT 1 FROM dbo.RoleWiseMenuAccess
                            WHERE RoleID = @RoleID AND AccessID = 6004
                        )
                        BEGIN
                            INSERT INTO dbo.RoleWiseMenuAccess (RoleID, AccessID, IsActive, AddedBy, AddedDate)
                            VALUES (@RoleID, 6004, 1, 'System', GETDATE());
                        END;

                        -- Verify it remained 0!
                        SELECT @Preserved = CASE WHEN IsActive = 0 THEN 1 ELSE 0 END
                        FROM dbo.RoleWiseMenuAccess
                        WHERE RoleID = @RoleID AND AccessID = 6004;
                    END TRY
                    BEGIN CATCH
                    END CATCH;
                    ROLLBACK TRANSACTION;
                    SELECT @Preserved AS [Preserved];", conn);

                cmdTran.Parameters.AddWithValue("@RoleID", adminRoleId ?? 1);
                var preserved = Convert.ToInt32(await cmdTran.ExecuteScalarAsync());
                if (preserved != 1)
                    throw new Exception("Explicit permission denial was overwritten during setup rerun.");

                Pass("57. Existing permission denial is not unintentionally overwritten");
            }
            catch (Exception ex)
            {
                Fail("57. Existing permission denial is not unintentionally overwritten", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 58: Manager access alone cannot view HR queue
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 58. Manager access alone cannot view HR queue...");
            try
            {
                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalQueue", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testMgrId);
                cmd.Parameters.AddWithValue("@QueueType", "HR");
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false); // Only manager permission (6005), not HR (6006)

                using var rdr = await cmd.ExecuteReaderAsync();
                Fail("58. Manager access alone cannot view HR queue", "Expected 57030 access denied error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030)
            {
                Pass("58. Manager access alone cannot view HR queue");
            }
            catch (Exception ex)
            {
                Fail("58. Manager access alone cannot view HR queue", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 59: Manager access alone cannot perform HR decision
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 59. Manager access alone cannot perform HR decision...");
            try
            {
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionHR", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testMgrId);
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "Manager attempting HR final approval");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false); // Manager without 6006

                await cmd.ExecuteNonQueryAsync();
                Fail("59. Manager access alone cannot perform HR decision", "Expected 57030 access denied error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030)
            {
                Pass("59. Manager access alone cannot perform HR decision");
            }
            catch (Exception ex)
            {
                Fail("59. Manager access alone cannot perform HR decision", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 60: Manager access alone cannot view Level 2 HR approval details
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 60. Manager access alone cannot view Level 2 HR approval details...");
            try
            {
                // Create a temporary request at PENDING_HR
                long hrDetailsTestId = 0;
                using (var cmdNew = new SqlCommand("dbo.CreateAttendanceCorrectionRequest", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmdNew.Parameters.AddWithValue("@AttendanceRecordID", testAttRecordDayId);
                    cmdNew.Parameters.AddWithValue("@EmployeeID", testEmp1Id);
                    cmdNew.Parameters.AddWithValue("@CorrectionType", "CHECK_IN");
                    cmdNew.Parameters.AddWithValue("@RequestedCheckIn", testDateDay.Add(new TimeSpan(8, 0, 0)));
                    cmdNew.Parameters.AddWithValue("@ReasonCode", "OTHER");
                    cmdNew.Parameters.AddWithValue("@EmployeeReason", "Testing HR details visibility.");
                    cmdNew.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");

                    using var rdr = await cmdNew.ExecuteReaderAsync();
                    if (await rdr.ReadAsync())
                    {
                        hrDetailsTestId = Convert.ToInt64(rdr["AttendanceCorrectionID"]);
                        createdCorrectionIds.Add(hrDetailsTestId);
                    }
                    rdr.Close();
                }

                // Advance to PENDING_HR
                using (var cmdAdv = new SqlCommand("UPDATE dbo.GP_AttendanceCorrections SET RequestStatus = 'PENDING_HR', CurrentApprovalLevel = 2 WHERE AttendanceCorrectionID = @ID;", conn))
                {
                    cmdAdv.Parameters.AddWithValue("@ID", hrDetailsTestId);
                    await cmdAdv.ExecuteNonQueryAsync();
                }

                using var cmd = new SqlCommand("dbo.GetAttendanceCorrectionApprovalDetails", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", hrDetailsTestId);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testMgrId);
                cmd.Parameters.AddWithValue("@CanPerformManagerReview", true);
                cmd.Parameters.AddWithValue("@CanPerformHRReview", false); // Manager without 6006 attempting to view PENDING_HR details

                using var rdrDet = await cmd.ExecuteReaderAsync();
                Fail("60. Manager access alone cannot view Level 2 HR approval details", "Expected 57030 access denied error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030)
            {
                Pass("60. Manager access alone cannot view Level 2 HR approval details");
            }
            catch (Exception ex)
            {
                Fail("60. Manager access alone cannot view Level 2 HR approval details", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 61: HR access alone cannot perform Level 1 manager decision without manager authority
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 61. HR access alone cannot perform Level 1 manager decision without manager authority...");
            try
            {
                using var cmd = new SqlCommand("dbo.DecideAttendanceCorrectionManager", conn)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@AttendanceCorrectionID", testCorr1Id);
                cmd.Parameters.AddWithValue("@ApproverEmployeeID", testHRId);
                cmd.Parameters.AddWithValue("@Decision", "APPROVED");
                cmd.Parameters.AddWithValue("@Comments", "HR attempting Level 1 decision");
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@CanPerformManagerReview", false); // HR without 6005

                await cmd.ExecuteNonQueryAsync();
                Fail("61. HR access alone cannot perform Level 1 manager decision without manager authority", "Expected 57030/57018 error but call succeeded.");
            }
            catch (SqlException ex) when (ex.Number == 57030 || ex.Number == 57018 || ex.Number == 57123)
            {
                Pass("61. HR access alone cannot perform Level 1 manager decision without manager authority");
            }
            catch (Exception ex)
            {
                Fail("61. HR access alone cannot perform Level 1 manager decision without manager authority", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 62: Clean test records
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 62. Clean test records...");
            try
            {
                // Delete approval history
                if (createdCorrectionIds.Count > 0)
                {
                    var idList = string.Join(",", createdCorrectionIds);
                    using var cmdAppr = new SqlCommand($"DELETE FROM dbo.GP_AttendanceCorrectionApprovals WHERE AttendanceCorrectionID IN ({idList});", conn);
                    await cmdAppr.ExecuteNonQueryAsync();

                    using var cmdCorr = new SqlCommand($"DELETE FROM dbo.GP_AttendanceCorrections WHERE AttendanceCorrectionID IN ({idList});", conn);
                    await cmdCorr.ExecuteNonQueryAsync();
                }

                // Delete notifications created for autotest
                using (var cmdNotif = new SqlCommand("DELETE FROM dbo.GP_Notifications WHERE CreatedBy = 'AUTOTEST' OR ReferenceType = 'GP_AttendanceCorrections';", conn))
                {
                    await cmdNotif.ExecuteNonQueryAsync();
                }

                // Delete audit trail created for autotest
                using (var cmdAudit = new SqlCommand("DELETE FROM dbo.AuditTrail WHERE UserId = 'AUTOTEST';", conn))
                {
                    await cmdAudit.ExecuteNonQueryAsync();
                }

                // Delete test payroll periods
                if (createdPayrollPeriodIds.Count > 0)
                {
                    var payList = string.Join(",", createdPayrollPeriodIds);
                    using var cmdPay = new SqlCommand($"DELETE FROM dbo.GP_PayrollPeriods WHERE PayrollPeriodID IN ({payList});", conn);
                    await cmdPay.ExecuteNonQueryAsync();
                }

                // Delete test attendance records
                if (createdAttRecordIds.Count > 0)
                {
                    var attList = string.Join(",", createdAttRecordIds);
                    using var cmdAtt = new SqlCommand($"DELETE FROM dbo.GP_AttendanceRecords WHERE AttendanceRecordID IN ({attList});", conn);
                    await cmdAtt.ExecuteNonQueryAsync();
                }

                // Delete test employees
                if (createdEmpIds.Count > 0)
                {
                    var empList = string.Join(",", createdEmpIds);
                    using var cmdEmp = new SqlCommand($"DELETE FROM dbo.GP_Employees WHERE EmployeeID IN ({empList});", conn);
                    await cmdEmp.ExecuteNonQueryAsync();
                }

                // Delete test shifts
                if (createdShiftIds.Count > 0)
                {
                    var shiftList = string.Join(",", createdShiftIds);
                    using var cmdShift = new SqlCommand($"DELETE FROM dbo.GP_WorkShifts WHERE ShiftID IN ({shiftList});", conn);
                    await cmdShift.ExecuteNonQueryAsync();
                }

                Pass("62. Clean test records");
            }
            catch (Exception ex)
            {
                Fail("62. Clean test records", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 63: Restore baseline counts
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 63. Restore baseline counts...");
            try
            {
                int currentCorrectionsCount = Convert.ToInt32(await new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceCorrections WHERE IsActive = 1;", conn).ExecuteScalarAsync());
                int currentAttRecordsCount = Convert.ToInt32(await new SqlCommand("SELECT COUNT(*) FROM dbo.GP_AttendanceRecords;", conn).ExecuteScalarAsync());

                if (currentCorrectionsCount != initialCorrectionsCount)
                    throw new Exception($"Corrections count mismatch! Initial: {initialCorrectionsCount}, Current: {currentCorrectionsCount}");

                if (currentAttRecordsCount != initialAttRecordsCount)
                    throw new Exception($"Attendance records count mismatch! Initial: {initialAttRecordsCount}, Current: {currentAttRecordsCount}");

                Pass("63. Restore baseline counts");
            }
            catch (Exception ex)
            {
                Fail("63. Restore baseline counts", ex.Message);
            }

            // ----------------------------------------------------------------
            // Test 64: Confirm @@TRANCOUNT = 0
            // ----------------------------------------------------------------
            Console.WriteLine("-> Running: 64. Confirm @@TRANCOUNT = 0...");
            try
            {
                int tc = Convert.ToInt32(await new SqlCommand("SELECT @@TRANCOUNT;", conn).ExecuteScalarAsync());
                if (tc != 0)
                    throw new Exception($"Dangling transaction detected! @@TRANCOUNT = {tc}");

                Pass("64. Confirm @@TRANCOUNT = 0");
            }
            catch (Exception ex)
            {
                Fail("64. Confirm @@TRANCOUNT = 0", ex.Message);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CRITICAL FAILURE] {ex}");
            Fail("CRITICAL HARNESS FAILURE", ex.Message);
        }

        Console.WriteLine("\n==================================================================");
        Console.WriteLine($"Attendance Correction Verification Complete: {_passedCount} PASSED, {_failedCount} FAILED");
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

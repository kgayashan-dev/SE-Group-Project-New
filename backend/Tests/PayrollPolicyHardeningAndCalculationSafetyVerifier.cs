using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for
/// Payroll Policy Hardening, Readiness Validation, and Calculation Safety.
/// </summary>
public static class PayrollPolicyHardeningAndCalculationSafetyVerifier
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

        var batches = System.Text.RegularExpressions.Regex.Split(
            script,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con);
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Payroll Policy Hardening & Calculation Safety Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        var baseDir = AppContext.BaseDirectory;
        var sqlDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "SQL"));
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "SQL"));
        }

        var tableSettingsScript = Path.Combine(sqlDir, "PayrollSettings_Table_Setup.sql");
        var tableProcessingScript = Path.Combine(sqlDir, "PayrollProcessing_Table_Setup.sql");
        var salaryComponentScript = Path.Combine(sqlDir, "SalaryComponent_Table_Setup.sql");
        var reconciliationScript = Path.Combine(sqlDir, "PayrollPolicy_Reconciliation.sql");
        var spSettingsScript = Path.Combine(sqlDir, "PayrollSettings_StoredProcedures.sql");
        var spProcessingScript = Path.Combine(sqlDir, "PayrollProcessing_StoredProcedures.sql");

        int testDeptId = 0;
        int testShiftId = 0;
        int testOtCompId = 0;
        int testUnpaidCompId = 0;
        int testEmpReady = 0;
        int testEmpMissingAtt = 0;
        int testEmpPendingCorr = 0;
        int testEmpPendingLeave = 0;
        int testEmpMissingShift = 0;
        int testPolicyBlockEmpId = 0;
        int testPolicyBlockBatchId = 0;
        int testPeriodOpenId = 0;

        try
        {
            // ----------------------------------------------------------------
            // 1. Deploy Setup & Reconciliation Scripts
            // ----------------------------------------------------------------
            await RunTestAsync("1. Deploy Setup & Reconciliation Scripts", async () =>
            {
                Assert(File.Exists(salaryComponentScript), $"Missing {salaryComponentScript}");
                var scScript = await File.ReadAllTextAsync(salaryComponentScript);
                await ExecuteSqlScriptBatchesAsync(connectionString, scScript);

                Assert(File.Exists(tableProcessingScript), $"Missing {tableProcessingScript}");
                var tpScript = await File.ReadAllTextAsync(tableProcessingScript);
                await ExecuteSqlScriptBatchesAsync(connectionString, tpScript);

                if (File.Exists(reconciliationScript))
                {
                    var rcScript = await File.ReadAllTextAsync(reconciliationScript);
                    await ExecuteSqlScriptBatchesAsync(connectionString, rcScript);
                }

                Assert(File.Exists(spSettingsScript), $"Missing {spSettingsScript}");
                var spsScript = await File.ReadAllTextAsync(spSettingsScript);
                await ExecuteSqlScriptBatchesAsync(connectionString, spsScript);

                Assert(File.Exists(spProcessingScript), $"Missing {spProcessingScript}");
                var sppScript = await File.ReadAllTextAsync(spProcessingScript);
                await ExecuteSqlScriptBatchesAsync(connectionString, sppScript);
            });

            // ----------------------------------------------------------------
            // 2. Verify Schema Hardening & Extensions
            // ----------------------------------------------------------------
            await RunTestAsync("2. Verify Schema Hardening & Extensions", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Check GP_PayrollRecords
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.columns c
                    JOIN sys.tables t ON t.object_id = c.object_id
                    WHERE t.name = 'GP_PayrollRecords' AND c.name IN ('SettingID', 'ReadinessStatus', 'BlockingReason');", con))
                {
                    var cnt = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(cnt == 3, $"Expected 3 hardened columns on GP_PayrollRecords, found {cnt}");
                }

                // Check GP_PayrollSettings extended columns
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.columns c
                    JOIN sys.tables t ON t.object_id = c.object_id
                    WHERE t.name = 'GP_PayrollSettings' AND c.name IN (
                        'OvertimeMinimumMinutes', 'OvertimeRoundingMethod', 'OvertimeRoundingIntervalMinutes',
                        'OvertimeDailyThresholdMinutes', 'OvertimeWeeklyThresholdMinutes', 'ExcludeBreakMinutesFromOvertime',
                        'HolidayOvertimeMultiplier', 'RestDayOvertimeMultiplier', 'CurrencyRoundingScale', 'CurrencyRoundingMethod'
                    );", con))
                {
                    var cnt = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(cnt == 10, $"Expected 10 extended columns on GP_PayrollSettings, found {cnt}");
                }

                // Check GP_SalaryComponents basis flags
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.columns c
                    JOIN sys.tables t ON t.object_id = c.object_id
                    WHERE t.name = 'GP_SalaryComponents' AND c.name IN (
                        'IsOvertimeBasis', 'IsUnpaidLeaveBasis', 'IsEPFBase', 'IsETFBase', 'AffectsEmployerCost'
                    );", con))
                {
                    var cnt = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(cnt == 5, $"Expected 5 basis columns on GP_SalaryComponents, found {cnt}");
                }
            });

            // ----------------------------------------------------------------
            // 3. Harness Fixtures Setup
            // ----------------------------------------------------------------
            await RunTestAsync("3. Harness Fixtures Setup", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean up previous test artifacts
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_PayrollItems WHERE PayrollRecordID IN (SELECT PayrollRecordID FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE PeriodCode LIKE 'POL_TEST_%'));
                    DELETE FROM dbo.GP_PayrollValidationResults WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE PeriodCode LIKE 'POL_TEST_%');
                    DELETE FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE PeriodCode LIKE 'POL_TEST_%');
                    DELETE FROM dbo.GP_PayrollPeriods WHERE PeriodCode LIKE 'POL_TEST_%';
                    DELETE FROM dbo.GP_AttendanceCorrections WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_LeaveRequests WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_EmployeeSalaryComponents WHERE SalaryHistoryID IN (SELECT SalaryHistoryID FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%'));
                    DELETE FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%';
                    DELETE FROM dbo.GP_PayrollSettings WHERE SettingCode LIKE 'POL_SETT_%';
                    DELETE FROM dbo.GP_SalaryComponents WHERE ComponentCode LIKE 'POL_COMP_%';
                    DELETE FROM dbo.GP_WorkShifts WHERE ShiftCode = 'POL_SHIFT_MF';
                    DELETE FROM dbo.GP_Departments WHERE DepartmentCode = 'POL_DEPT_TEST';", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Create Department
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, IsActive, CreatedBy, CreatedDate)
                    VALUES ('POL_DEPT_TEST', 'Policy Test Department', 1, 'VERIFIER', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testDeptId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Create Shift
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_WorkShifts (
                        ShiftCode, ShiftName, StartTime, EndTime, IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday, IsActive, CreatedBy, CreatedDate
                    ) VALUES (
                        'POL_SHIFT_MF', 'Policy Mon-Fri Shift', '08:00', '17:00', 1, 1, 1, 1, 1, 0, 0, 1, 'VERIFIER', GETDATE()
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testShiftId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Create OT & Unpaid Leave Components
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_SalaryComponents (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, IsTaxable, AffectsGrossSalary, AffectsNetSalary, IsActive, CreatedBy, CreatedDate, IsOvertimeBasis, IsUnpaidLeaveBasis)
                    VALUES ('POL_COMP_OT', 'Policy Overtime Component', 'EARNING', 'FIXED', 0.00, 1, 1, 1, 1, 'VERIFIER', GETDATE(), 0, 0);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testOtCompId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_SalaryComponents (ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount, IsTaxable, AffectsGrossSalary, AffectsNetSalary, IsActive, CreatedBy, CreatedDate, IsOvertimeBasis, IsUnpaidLeaveBasis)
                    VALUES ('POL_COMP_UL', 'Policy Unpaid Leave Deduction', 'DEDUCTION', 'FIXED', 0.00, 0, 0, 1, 1, 'VERIFIER', GETDATE(), 0, 1);
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testUnpaidCompId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Create Period (2026-05-01 to 2026-05-31)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollPeriods (
                        PeriodCode, PeriodName, PayrollYear, PayrollMonth, StartDate, EndDate, Status, CreatedBy, CreatedDate
                    ) VALUES (
                        'POL_TEST_2026_05', 'Policy May 2026', 2026, 5, '2026-05-01', '2026-05-31', 'OPEN', 'VERIFIER', GETDATE()
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testPeriodOpenId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }
            });

            // ----------------------------------------------------------------
            // 4. Policy Creation: BLOCK_EMPLOYEE & Recommended Enterprise Defaults
            // ----------------------------------------------------------------
            await RunTestAsync("4. Policy Creation: BLOCK_EMPLOYEE & Recommended Enterprise Defaults", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@SettingCode", "POL_SETT_BE");
                cmd.Parameters.AddWithValue("@SettingName", "Block Employee Enterprise Policy");
                cmd.Parameters.AddWithValue("@Description", "Default Recommended Hardened Enterprise Policy");
                cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                cmd.Parameters.AddWithValue("@OvertimeMultiplier", 1.50m);
                cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "BASIC_HOURLY");
                cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "BASIC_FIXED_30_DAYS");
                cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK_EMPLOYEE");
                cmd.Parameters.AddWithValue("@RequireApprovedAttendance", 1);
                cmd.Parameters.AddWithValue("@RequireApprovedOvertime", 1);
                cmd.Parameters.AddWithValue("@OvertimeSalaryComponentID", testOtCompId);
                cmd.Parameters.AddWithValue("@UnpaidLeaveSalaryComponentID", testUnpaidCompId);
                cmd.Parameters.AddWithValue("@EffectiveFrom", "2026-01-01");
                cmd.Parameters.AddWithValue("@EffectiveTo", "2026-12-31");
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                cmd.Parameters.AddWithValue("@OvertimeMinimumMinutes", 15);
                cmd.Parameters.AddWithValue("@OvertimeRoundingMethod", "ROUND_NEAREST");
                cmd.Parameters.AddWithValue("@OvertimeRoundingIntervalMinutes", 15);
                cmd.Parameters.AddWithValue("@OvertimeDailyThresholdMinutes", 0);
                cmd.Parameters.AddWithValue("@OvertimeWeeklyThresholdMinutes", 0);
                cmd.Parameters.AddWithValue("@ExcludeBreakMinutesFromOvertime", 0);
                cmd.Parameters.AddWithValue("@HolidayOvertimeMultiplier", 2.00m);
                cmd.Parameters.AddWithValue("@RestDayOvertimeMultiplier", 1.50m);
                cmd.Parameters.AddWithValue("@CurrencyRoundingScale", 2);
                cmd.Parameters.AddWithValue("@CurrencyRoundingMethod", "AWAY_FROM_ZERO");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "InsertOrUpdatePayrollSettings must return the inserted record.");
                await rdr.ReadAsync();
                testPolicyBlockEmpId = Convert.ToInt32(rdr["SettingID"]);
                Assert(testPolicyBlockEmpId > 0, "Valid SettingID required.");
                Assert(rdr["MissingAttendancePolicy"].ToString() == "BLOCK_EMPLOYEE", "Expected BLOCK_EMPLOYEE");
                Assert(rdr["UnpaidLeaveCalculationPolicy"].ToString() == "BASIC_FIXED_30_DAYS", "Expected BASIC_FIXED_30_DAYS");
                Assert(rdr["OvertimeCalculationPolicy"].ToString() == "BASIC_HOURLY", "Expected BASIC_HOURLY");
            });

            // ----------------------------------------------------------------
            // 5. Policy Activation: Set Policy Active Transactionally
            // ----------------------------------------------------------------
            await RunTestAsync("5. Policy Activation: Set Policy Active Transactionally", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.SetPayrollSettingsActiveStatus", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@SettingID", testPolicyBlockEmpId);
                cmd.Parameters.AddWithValue("@IsActive", 1);
                cmd.Parameters.AddWithValue("@AllowDeactivationWithoutReplacement", 0);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "SetPayrollSettingsActiveStatus must return record.");
                await rdr.ReadAsync();
                Assert(Convert.ToBoolean(rdr["IsActive"]) == true, "Expected IsActive = true");
            });

            // ----------------------------------------------------------------
            // 6. Setup Test Employees With Different Readiness States
            // ----------------------------------------------------------------
            await RunTestAsync("6. Setup Test Employees With Different Readiness States", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Employee 1: READY (Has shift, salary, full finalized attendance)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, IsActive, CreatedBy, CreatedDate, HireDate)
                    VALUES ('POL_EMP_READY', 'Ready', 'Employee', @DeptId, 1, 'VERIFIER', GETDATE(), '2026-01-01');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    testEmpReady = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Employee 2: BLOCKED_MISSING_ATTENDANCE (Has shift, salary, NO attendance)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, IsActive, CreatedBy, CreatedDate, HireDate)
                    VALUES ('POL_EMP_NOATT', 'NoAtt', 'Employee', @DeptId, 1, 'VERIFIER', GETDATE(), '2026-01-01');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    testEmpMissingAtt = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Employee 3: BLOCKED_PENDING_ATTENDANCE_CORRECTION
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, IsActive, CreatedBy, CreatedDate, HireDate)
                    VALUES ('POL_EMP_CORR', 'PendingCorr', 'Employee', @DeptId, 1, 'VERIFIER', GETDATE(), '2026-01-01');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    testEmpPendingCorr = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Employee 4: BLOCKED_PENDING_LEAVE
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, IsActive, CreatedBy, CreatedDate, HireDate)
                    VALUES ('POL_EMP_LEAVE', 'PendingLeave', 'Employee', @DeptId, 1, 'VERIFIER', GETDATE(), '2026-01-01');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    testEmpPendingLeave = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Employee 5: BLOCKED_MISSING_SHIFT
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DepartmentID, IsActive, CreatedBy, CreatedDate, HireDate)
                    VALUES ('POL_EMP_NOSHIFT', 'NoShift', 'Employee', @DeptId, 1, 'VERIFIER', GETDATE(), '2026-01-01');
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@DeptId", testDeptId);
                    testEmpMissingShift = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Add Shifts & Salaries
                int[] employeesWithShift = { testEmpReady, testEmpMissingAtt, testEmpPendingCorr, testEmpPendingLeave };
                foreach (var empId in employeesWithShift)
                {
                    using var cmdShift = new SqlCommand(@"
                        INSERT INTO dbo.GP_EmployeeShiftAssignments (EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, IsActive, CreatedBy, CreatedDate)
                        VALUES (@EId, @SId, '2026-01-01', NULL, 1, 'VERIFIER', GETDATE());", con);
                    cmdShift.Parameters.AddWithValue("@EId", empId);
                    cmdShift.Parameters.AddWithValue("@SId", testShiftId);
                    await cmdShift.ExecuteNonQueryAsync();

                    using var cmdSal = new SqlCommand(@"
                        INSERT INTO dbo.GP_EmployeeSalaryHistory (EmployeeID, BasicSalary, EffectiveFrom, EffectiveTo, IsActive, IsCurrent, CreatedBy, CreatedDate)
                        VALUES (@EId, 60000.00, '2026-01-01', NULL, 1, 1, 'VERIFIER', GETDATE());", con);
                    cmdSal.Parameters.AddWithValue("@EId", empId);
                    await cmdSal.ExecuteNonQueryAsync();
                }

                // Shift-less employee gets salary only
                using (var cmdSal = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeSalaryHistory (EmployeeID, BasicSalary, EffectiveFrom, EffectiveTo, IsActive, IsCurrent, CreatedBy, CreatedDate)
                    VALUES (@EId, 50000.00, '2026-01-01', NULL, 1, 1, 'VERIFIER', GETDATE());", con))
                {
                    cmdSal.Parameters.AddWithValue("@EId", testEmpMissingShift);
                    await cmdSal.ExecuteNonQueryAsync();
                }

                // Finalized attendance for Ready employee (May 4th, 2026)
                using (var cmdAtt = new SqlCommand(@"
                    INSERT INTO dbo.GP_AttendanceRecords (EmployeeID, AttendanceDate, ShiftID, WorkedMinutes, OvertimeMinutes, AttendanceStatus, ProcessingStatus, IsFinalized, CreatedBy, CreatedDate)
                    VALUES (@EId, '2026-05-04', @ShiftId, 480, 60, 'PRESENT', 'PROCESSED', 1, 'VERIFIER', GETDATE());", con))
                {
                    cmdAtt.Parameters.AddWithValue("@EId", testEmpReady);
                    cmdAtt.Parameters.AddWithValue("@ShiftId", testShiftId);
                    await cmdAtt.ExecuteNonQueryAsync();
                }

                // Attendance + pending correction for Emp 3
                long attRecId = 0;
                using (var cmdAtt = new SqlCommand(@"
                    INSERT INTO dbo.GP_AttendanceRecords (EmployeeID, AttendanceDate, ShiftID, WorkedMinutes, OvertimeMinutes, AttendanceStatus, ProcessingStatus, IsFinalized, CreatedBy, CreatedDate)
                    VALUES (@EId, '2026-05-04', @ShiftId, 480, 0, 'PRESENT', 'PROCESSED', 1, 'VERIFIER', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmdAtt.Parameters.AddWithValue("@EId", testEmpPendingCorr);
                    cmdAtt.Parameters.AddWithValue("@ShiftId", testShiftId);
                    attRecId = Convert.ToInt64(await cmdAtt.ExecuteScalarAsync());
                }

                using (var cmdCorr = new SqlCommand(@"
                    INSERT INTO dbo.GP_AttendanceCorrections (AttendanceRecordID, EmployeeID, Reason, RequestStatus, RequestedCheckIn, RequestedCheckOut, CreatedBy, CreatedDate)
                    VALUES (@RecId, @EId, 'Late check in fix', 'PENDING_MANAGER', '2026-05-04 08:00:00', '2026-05-04 17:00:00', 'VERIFIER', GETDATE());", con))
                {
                    cmdCorr.Parameters.AddWithValue("@RecId", attRecId);
                    cmdCorr.Parameters.AddWithValue("@EId", testEmpPendingCorr);
                    await cmdCorr.ExecuteNonQueryAsync();
                }

                // Pending leave for Emp 4
                // Get or create leave type
                int leaveTypeId = 0;
                using (var cmdLt = new SqlCommand("SELECT TOP 1 LeaveTypeID FROM dbo.GP_LeaveTypes WHERE IsActive = 1", con))
                {
                    var val = await cmdLt.ExecuteScalarAsync();
                    if (val != null) leaveTypeId = Convert.ToInt32(val);
                }

                if (leaveTypeId == 0)
                {
                    using var cmdLt = new SqlCommand(@"
                        INSERT INTO dbo.GP_LeaveTypes (LeaveTypeCode, LeaveTypeName, IsPaid, IsActive, CreatedBy, CreatedDate)
                        VALUES ('POL_LT_ANNUAL', 'Annual Paid Leave', 1, 1, 'VERIFIER', GETDATE());
                        SELECT SCOPE_IDENTITY();", con);
                    leaveTypeId = Convert.ToInt32(await cmdLt.ExecuteScalarAsync());
                }

                using (var cmdLeave = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, IsActive, CreatedBy, CreatedDate)
                    VALUES (@EId, @LtId, '2026-05-10', '2026-05-12', 3.00, 0, 'PENDING_MANAGER', 1, 'VERIFIER', GETDATE());", con))
                {
                    cmdLeave.Parameters.AddWithValue("@EId", testEmpPendingLeave);
                    cmdLeave.Parameters.AddWithValue("@LtId", leaveTypeId);
                    await cmdLeave.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 7. Validate Readiness: Ready Employee Passes
            // ----------------------------------------------------------------
            await RunTestAsync("7. Validate Readiness: Ready Employee Passes", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpReady);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ValidateEmployeePayroll must return row.");
                await rdr.ReadAsync();
                var errorCount = Convert.ToInt32(rdr["ErrorCount"]);
                var readiness = rdr["ReadinessStatus"]?.ToString();
                Assert(errorCount == 0, $"Expected ErrorCount = 0 for ready employee, got {errorCount}");
                Assert(readiness == "READY", $"Expected ReadinessStatus 'READY', got '{readiness}'");
            });

            // ----------------------------------------------------------------
            // 8. Validate Readiness: Missing Attendance Blocked
            // ----------------------------------------------------------------
            await RunTestAsync("8. Validate Readiness: Missing Attendance Blocked", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpMissingAtt);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ValidateEmployeePayroll must return row.");
                await rdr.ReadAsync();
                var errorCount = Convert.ToInt32(rdr["ErrorCount"]);
                var readiness = rdr["ReadinessStatus"]?.ToString();
                Assert(errorCount > 0, "Expected ErrorCount > 0 for employee missing attendance");
                Assert(readiness == "BLOCKED_MISSING_ATTENDANCE", $"Expected BLOCKED_MISSING_ATTENDANCE, got '{readiness}'");
            });

            // ----------------------------------------------------------------
            // 9. Validate Readiness: Pending Attendance Correction Blocked
            // ----------------------------------------------------------------
            await RunTestAsync("9. Validate Readiness: Pending Attendance Correction Blocked", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpPendingCorr);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ValidateEmployeePayroll must return row.");
                await rdr.ReadAsync();
                var errorCount = Convert.ToInt32(rdr["ErrorCount"]);
                var readiness = rdr["ReadinessStatus"]?.ToString();
                Assert(errorCount > 0, "Expected ErrorCount > 0 for pending attendance correction");
                Assert(readiness == "BLOCKED_PENDING_ATTENDANCE_CORRECTION", $"Expected BLOCKED_PENDING_ATTENDANCE_CORRECTION, got '{readiness}'");
            });

            // ----------------------------------------------------------------
            // 10. Validate Readiness: Pending Leave Request Blocked
            // ----------------------------------------------------------------
            await RunTestAsync("10. Validate Readiness: Pending Leave Request Blocked", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpPendingLeave);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ValidateEmployeePayroll must return row.");
                await rdr.ReadAsync();
                var errorCount = Convert.ToInt32(rdr["ErrorCount"]);
                var readiness = rdr["ReadinessStatus"]?.ToString();
                Assert(errorCount > 0, "Expected ErrorCount > 0 for pending leave request");
                Assert(readiness == "BLOCKED_PENDING_LEAVE", $"Expected BLOCKED_PENDING_LEAVE, got '{readiness}'");
            });

            // ----------------------------------------------------------------
            // 11. Validate Readiness: Missing Shift Assignment Blocked
            // ----------------------------------------------------------------
            await RunTestAsync("11. Validate Readiness: Missing Shift Assignment Blocked", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpMissingShift);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ValidateEmployeePayroll must return row.");
                await rdr.ReadAsync();
                var errorCount = Convert.ToInt32(rdr["ErrorCount"]);
                var readiness = rdr["ReadinessStatus"]?.ToString();
                Assert(errorCount > 0, "Expected ErrorCount > 0 for missing shift");
                Assert(readiness == "BLOCKED_MISSING_SHIFT", $"Expected BLOCKED_MISSING_SHIFT, got '{readiness}'");
            });

            // ----------------------------------------------------------------
            // 12. Calculation Safety: Process Employee With BASIC_FIXED_30_DAYS
            // ----------------------------------------------------------------
            await RunTestAsync("12. Calculation Safety: Process Employee With BASIC_FIXED_30_DAYS", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Give Ready employee 1 day of approved unpaid leave
                int unpaidLtId = 0;
                using (var cmdLt = new SqlCommand("SELECT TOP 1 LeaveTypeID FROM dbo.GP_LeaveTypes WHERE IsPaid = 0 AND IsActive = 1", con))
                {
                    var val = await cmdLt.ExecuteScalarAsync();
                    if (val != null) unpaidLtId = Convert.ToInt32(val);
                }

                if (unpaidLtId == 0)
                {
                    using var cmdLt = new SqlCommand(@"
                        INSERT INTO dbo.GP_LeaveTypes (LeaveTypeCode, LeaveTypeName, IsPaid, IsActive, CreatedBy, CreatedDate)
                        VALUES ('POL_LT_UNPAID', 'Unpaid Leave Type', 0, 1, 'VERIFIER', GETDATE());
                        SELECT SCOPE_IDENTITY();", con);
                    unpaidLtId = Convert.ToInt32(await cmdLt.ExecuteScalarAsync());
                }

                using (var cmdLeave = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, IsActive, CreatedBy, CreatedDate)
                    VALUES (@EId, @LtId, '2026-05-18', '2026-05-18', 1.00, 0, 'APPROVED', 1, 'VERIFIER', GETDATE());", con))
                {
                    cmdLeave.Parameters.AddWithValue("@EId", testEmpReady);
                    cmdLeave.Parameters.AddWithValue("@LtId", unpaidLtId);
                    await cmdLeave.ExecuteNonQueryAsync();
                }

                // Process ready employee
                using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpReady);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ProcessEmployeePayroll must succeed.");
                await rdr.ReadAsync();

                var basic = Convert.ToDecimal(rdr["BasicSalary"]);
                var net = Convert.ToDecimal(rdr["NetSalary"]);
                var recId = Convert.ToInt64(rdr["PayrollRecordID"]);
                rdr.Close();

                // Daily rate under BASIC_FIXED_30_DAYS = Basic / 30.00 = 60000 / 30 = 2000.00
                using var cmdItem = new SqlCommand(@"
                    SELECT Amount, Remarks FROM dbo.GP_PayrollItems
                    WHERE PayrollRecordID = @RecId AND ComponentType = 'DEDUCTION' AND ComponentCode = 'POL_COMP_UL';", con);
                cmdItem.Parameters.AddWithValue("@RecId", recId);
                using var itemRdr = await cmdItem.ExecuteReaderAsync();
                Assert(itemRdr.HasRows, "Unpaid leave deduction line item must exist.");
                await itemRdr.ReadAsync();
                var deductionAmt = Convert.ToDecimal(itemRdr["Amount"]);
                var remarks = itemRdr["Remarks"]?.ToString();
                Assert(deductionAmt == 2000.00m, $"Expected 2000.00 unpaid leave deduction (60000/30), got {deductionAmt}");
                Assert(remarks != null && remarks.Contains("BASIC_FIXED_30_DAYS"), $"Remarks must cite policy, got '{remarks}'");
            });

            // ----------------------------------------------------------------
            // 13. Calculation Safety: Block Employee Setting on Batch (BLOCK_EMPLOYEE)
            // ----------------------------------------------------------------
            await RunTestAsync("13. Calculation Safety: Block Employee Setting on Batch (BLOCK_EMPLOYEE)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Process Batch under BLOCK_EMPLOYEE: Should process ready and skip blocked employees
                using var cmd = new SqlCommand("dbo.ProcessPayrollBatch", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await cmd.ExecuteReaderAsync();
                Assert(rdr.HasRows, "ProcessPayrollBatch must return summary.");
                await rdr.ReadAsync();
                var processed = Convert.ToInt32(rdr["ProcessedCount"]);
                var failureCount = Convert.ToInt32(rdr["FailureCount"]);
                Assert(processed >= 1, $"Ready employee must be processed, got {processed}");
                Assert(failureCount >= 4, $"Blocked employees must be flagged as failures, got {failureCount}");
            });

            // ----------------------------------------------------------------
            // 14. Calculation Safety: Batch Under BLOCK_BATCH Policy
            // ----------------------------------------------------------------
            await RunTestAsync("14. Calculation Safety: Batch Under BLOCK_BATCH Policy", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Create and activate BLOCK_BATCH policy
                using (var cmd = new SqlCommand("dbo.InsertOrUpdatePayrollSettings", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SettingCode", "POL_SETT_BB");
                    cmd.Parameters.AddWithValue("@SettingName", "Block Batch Enterprise Policy");
                    cmd.Parameters.AddWithValue("@StandardDailyHours", 8.00m);
                    cmd.Parameters.AddWithValue("@OvertimeMultiplier", 1.50m);
                    cmd.Parameters.AddWithValue("@OvertimeCalculationPolicy", "BASIC_HOURLY");
                    cmd.Parameters.AddWithValue("@UnpaidLeaveCalculationPolicy", "BASIC_FIXED_30_DAYS");
                    cmd.Parameters.AddWithValue("@MissingAttendancePolicy", "BLOCK_BATCH");
                    cmd.Parameters.AddWithValue("@RequireApprovedAttendance", 1);
                    cmd.Parameters.AddWithValue("@RequireApprovedOvertime", 1);
                    cmd.Parameters.AddWithValue("@OvertimeSalaryComponentID", testOtCompId);
                    cmd.Parameters.AddWithValue("@UnpaidLeaveSalaryComponentID", testUnpaidCompId);
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                    using var rdr = await cmd.ExecuteReaderAsync();
                    await rdr.ReadAsync();
                    testPolicyBlockBatchId = Convert.ToInt32(rdr["SettingID"]);
                }

                // Activate it
                using (var cmd = new SqlCommand("dbo.SetPayrollSettingsActiveStatus", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@SettingID", testPolicyBlockBatchId);
                    cmd.Parameters.AddWithValue("@IsActive", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Run batch - must THROW 59013 because blockers exist
                bool threw = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.ProcessPayrollBatch", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    threw = true;
                    Assert(ex.Number == 59013, $"Expected 59013 on BLOCK_BATCH, got {ex.Number}: {ex.Message}");
                }
                Assert(threw, "ProcessPayrollBatch under BLOCK_BATCH must throw 59013 when blockers exist.");
            });

            // ----------------------------------------------------------------
            // 15. Preview Endpoint: Non-Mutating Readiness & KPI Preview
            // ----------------------------------------------------------------
            await RunTestAsync("15. Preview Endpoint: Non-Mutating Readiness & KPI Preview", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Count records in GP_PayrollRecords before preview
                int countBefore = 0;
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @PId", con))
                {
                    cmd.Parameters.AddWithValue("@PId", testPeriodOpenId);
                    countBefore = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                using var da = new SqlDataAdapter("dbo.GetPayrollPreview", con);
                da.SelectCommand.CommandType = CommandType.StoredProcedure;
                da.SelectCommand.Parameters.AddWithValue("@PayrollPeriodID", testPeriodOpenId);
                da.SelectCommand.Parameters.AddWithValue("@PageNumber", 1);
                da.SelectCommand.Parameters.AddWithValue("@PageSize", 10);

                var ds = new DataSet();
                da.Fill(ds);

                Assert(ds.Tables.Count == 2, $"Expected 2 tables from GetPayrollPreview, got {ds.Tables.Count}");
                var kpiTable = ds.Tables[0];
                var rowsTable = ds.Tables[1];

                Assert(kpiTable.Rows.Count == 1, "KPI summary table must have 1 row.");
                var totalEligible = Convert.ToInt32(kpiTable.Rows[0]["TotalEligibleEmployees"]);
                var readyCount = Convert.ToInt32(kpiTable.Rows[0]["ReadyCount"]);
                var blockedCount = Convert.ToInt32(kpiTable.Rows[0]["BlockedCount"]);

                Assert(totalEligible >= 5, $"Expected at least 5 eligible employees in preview, got {totalEligible}");
                Assert(readyCount >= 1, $"Expected at least 1 ready employee, got {readyCount}");
                Assert(blockedCount >= 4, $"Expected at least 4 blocked employees, got {blockedCount}");

                // Confirm no database mutation occurred
                int countAfter = 0;
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @PId", con))
                {
                    cmd.Parameters.AddWithValue("@PId", testPeriodOpenId);
                    countAfter = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }
                Assert(countBefore == countAfter, "GetPayrollPreview must NOT insert or modify GP_PayrollRecords.");
            });

            // ----------------------------------------------------------------
            // 16. Cleanup Test Fixtures and Verify Baseline
            // ----------------------------------------------------------------
            await RunTestAsync("16. Cleanup Test Fixtures and Verify Baseline", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Remove test settings
                using (var cmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_PayrollItems WHERE PayrollRecordID IN (SELECT PayrollRecordID FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @PId);
                    DELETE FROM dbo.GP_PayrollValidationResults WHERE PayrollPeriodID = @PId;
                    DELETE FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @PId;
                    DELETE FROM dbo.GP_PayrollPeriods WHERE PayrollPeriodID = @PId;
                    DELETE FROM dbo.GP_AttendanceCorrections WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_LeaveRequests WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_EmployeeSalaryComponents WHERE SalaryHistoryID IN (SELECT SalaryHistoryID FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%'));
                    DELETE FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%');
                    DELETE FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'POL_EMP_%';
                    DELETE FROM dbo.GP_PayrollSettings WHERE SettingCode LIKE 'POL_SETT_%';
                    DELETE FROM dbo.GP_SalaryComponents WHERE ComponentCode LIKE 'POL_COMP_%';
                    DELETE FROM dbo.GP_WorkShifts WHERE ShiftCode = 'POL_SHIFT_MF';
                    DELETE FROM dbo.GP_Departments WHERE DepartmentCode = 'POL_DEPT_TEST';", con))
                {
                    cmd.Parameters.AddWithValue("@PId", testPeriodOpenId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify @@TRANCOUNT = 0
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT", con))
                {
                    var tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(tc == 0, $"Expected @@TRANCOUNT = 0, got {tc}");
                }
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Critical verifier exception: {ex.Message}");
            _failures.Add($"General: {ex.Message}");
            _failedCount++;
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Payroll Policy Verification Complete: {_passedCount} Passed, {_failedCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failedCount > 0)
        {
            Console.WriteLine("Failure Details:");
            foreach (var f in _failures)
            {
                Console.WriteLine($"  - {f}");
            }
            return 1;
        }

        return 0;
    }
}

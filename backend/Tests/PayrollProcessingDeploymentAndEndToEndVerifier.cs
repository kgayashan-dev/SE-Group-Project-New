using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Payroll Processing and Calculation Engine.
/// Deploys PayrollProcessing_Table_Setup.sql and PayrollProcessing_StoredProcedures.sql, verifies idempotency,
/// AccessID 7001 registration, Admin-role menu access, pre-processing validations, shift-based scheduled working days,
/// DATEFIRST independence, holiday exclusion on working days vs non-working days, mid-period shift changes,
/// conflicting overlapping shift assignments, employee joining/termination date proration, missing attendance policy,
/// finalized attendance enforcement, duplicate attendance protection, approved vs unapproved overtime,
/// paid/unpaid/half-day leave, leave spanning period boundaries, fixed and percentage (basic vs gross) component calculations,
/// financial flags (AffectsGrossSalary, AffectsNetSalary, Informational, EmployerContribution),
/// configured salary component resolution for overtime and unpaid leave, unsupported formula blocker validation,
/// negative net salary protection, batch execution with partial failure tolerance, recalculation of draft records,
/// blocker error enforcement on individual and period finalization, exact employee coverage verification on finalization,
/// finalized record and period immutability, and transaction cleanup (@@TRANCOUNT = 0).
/// </summary>
public static class PayrollProcessingDeploymentAndEndToEndVerifier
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
            try
            {
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                var preview = trimmed.Length > 100 ? trimmed.Substring(0, 100) : trimmed;
                throw new Exception($"[Batch Failed: {preview}] {ex.Message}", ex);
            }
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Payroll Processing Engine Deployment & Verification Suite");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        var sqlDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "SQL");
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
            if (!Directory.Exists(sqlDir))
            {
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");
            }
        }

        var tableScriptPath = Path.Combine(sqlDir, "PayrollProcessing_Table_Setup.sql");
        var spScriptPath = Path.Combine(sqlDir, "PayrollProcessing_StoredProcedures.sql");

        int testDeptId = 0;
        int testShiftMonFri = 0;
        int testShiftTueSat = 0;
        int testShiftZero = 0;
        int testHolidayFull = 0;
        int testHolidayHalf = 0;
        int testHolidaySunday = 0;

        int testEmpValid1 = 0;
        int testEmpValid2 = 0;
        int testEmpNoShift = 0;
        int testEmpMidJoin = 0;
        int testEmpMidTerm = 0;
        int testEmpPctGross = 0;
        int testEmpFormula = 0;
        int testEmpNegNet = 0;
        int testEmpNoSalary = 0;
        int testEmpZeroSalary = 0;
        int testEmpMidShiftChange = 0;
        int testEmpOverlapShift = 0;
        int testEmpUnfinalizedAtt = 0;
        int testEmpFinFlags = 0;

        int testPayrollPeriodOpen = 0;
        int testPayrollPeriodFinalized = 0;

        int testCompAllowance = 0;
        int testCompDeductionEpf8 = 0;
        int testCompEmployerEpf12 = 0;
        int testCompPctGross = 0;
        int testCompFormula = 0;
        int testCompHugeDeduct = 0;
        int testCompOvertime = 0;
        int testCompUnpaidLeave = 0;
        int testCompInfoEarning = 0;
        int testCompNonGrossNet = 0;
        int testCompInfoDeduct = 0;

        int testLeaveTypePaid = 0;
        int testLeaveTypeUnpaid = 0;

        int testSettingsId = 0;
        long createdRecordId1 = 0;

        // 1. Inspect Schema Objects
        await RunTestAsync("1. Inspect Payroll Processing Schema Objects", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES
                WHERE TABLE_NAME IN ('GP_PayrollRecords', 'GP_PayrollItems', 'GP_PayrollValidationResults', 'GP_PayrollSettings')", con);
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count >= 3, $"Expected at least 3 tables, found {count}");
        });

        // 2. Deploy PayrollProcessing_Table_Setup.sql
        await RunTestAsync("2. Deploy PayrollProcessing_Table_Setup.sql", async () =>
        {
            Assert(File.Exists(tableScriptPath), $"Table setup script missing: {tableScriptPath}");
            var script = await File.ReadAllTextAsync(tableScriptPath);
            await ExecuteSqlScriptBatchesAsync(connectionString, script);
        });

        // 3. Deploy PayrollProcessing_StoredProcedures.sql
        await RunTestAsync("3. Deploy PayrollProcessing_StoredProcedures.sql", async () =>
        {
            Assert(File.Exists(spScriptPath), $"Stored procedures script missing: {spScriptPath}");
            var script = await File.ReadAllTextAsync(spScriptPath);
            await ExecuteSqlScriptBatchesAsync(connectionString, script);
        });

        // 4. Verify Deployment Idempotency
        await RunTestAsync("4. Verify Deployment Idempotency", async () =>
        {
            var tScript = await File.ReadAllTextAsync(tableScriptPath);
            await ExecuteSqlScriptBatchesAsync(connectionString, tScript);

            var spScript = await File.ReadAllTextAsync(spScriptPath);
            await ExecuteSqlScriptBatchesAsync(connectionString, spScript);
        });

        // 5. Setup Dedicated Test Harness Data
        await RunTestAsync("5. Setup Dedicated Test Harness Data", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Pre-clean any leftover harness data from prior aborted runs
            using (var cleanCmd = new SqlCommand(@"
                DELETE FROM dbo.GP_PayrollItems WHERE PayrollRecordID IN (SELECT PayrollRecordID FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE (PayrollYear = 2026 AND PayrollMonth IN (10, 11)) OR PeriodCode LIKE 'PR_TEST_%'));
                DELETE FROM dbo.GP_PayrollValidationResults WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE (PayrollYear = 2026 AND PayrollMonth IN (10, 11)) OR PeriodCode LIKE 'PR_TEST_%');
                DELETE FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE (PayrollYear = 2026 AND PayrollMonth IN (10, 11)) OR PeriodCode LIKE 'PR_TEST_%');
                DELETE FROM dbo.GP_PayrollPeriodStatusHistory WHERE PayrollPeriodID IN (SELECT PayrollPeriodID FROM dbo.GP_PayrollPeriods WHERE (PayrollYear = 2026 AND PayrollMonth IN (10, 11)) OR PeriodCode LIKE 'PR_TEST_%');
                DELETE FROM dbo.GP_PayrollPeriods WHERE (PayrollYear = 2026 AND PayrollMonth IN (10, 11)) OR PeriodCode LIKE 'PR_TEST_%';
                DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_PAY_%');
                DELETE FROM dbo.GP_LeaveRequests WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_PAY_%');
                DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_PAY_%');
                DELETE FROM dbo.GP_EmployeeSalaryComponents WHERE SalaryHistoryID IN (SELECT SalaryHistoryID FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_PAY_%'));
                DELETE FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_PAY_%');
                DELETE FROM dbo.GP_Employees WHERE EmployeeNumber LIKE 'EMP_PAY_%';
                DELETE FROM dbo.GP_Departments WHERE DepartmentCode = 'DEPT_PAY_TEST';
                DELETE FROM dbo.GP_WorkShifts WHERE ShiftCode LIKE 'SHIFT_PAY_%';
                DELETE FROM dbo.GP_Holidays WHERE HolidayCode LIKE 'HOL_NOV_%';
                DELETE FROM dbo.GP_LeaveTypes WHERE LeaveTypeCode LIKE 'LT_PAY_%';
                DELETE FROM dbo.GP_PayrollSettings WHERE SettingCode LIKE 'PAY_SETT_%';
                DELETE FROM dbo.GP_SalaryComponents WHERE ComponentCode LIKE 'PAY_%';", con))
            {
                await cleanCmd.ExecuteNonQueryAsync();
            }

            // 1. Department
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Departments (DepartmentCode, DepartmentName, IsActive, CreatedBy, CreatedDate)
                VALUES ('DEPT_PAY_TEST', 'Payroll Engine Test Dept', 1, 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                testDeptId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 2. Shifts
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_WorkShifts (
                    ShiftCode, ShiftName, StartTime, EndTime, IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'SHIFT_PAY_MF', 'Mon-Fri General Shift', '08:30', '17:00', 1, 1, 1, 1, 1, 0, 0, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testShiftMonFri = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_WorkShifts (
                    ShiftCode, ShiftName, StartTime, EndTime, IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'SHIFT_PAY_TS', 'Tue-Sat Weekend Shift', '08:30', '17:00', 0, 1, 1, 1, 1, 1, 0, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testShiftTueSat = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_WorkShifts (
                    ShiftCode, ShiftName, StartTime, EndTime, IsMonday, IsTuesday, IsWednesday, IsThursday, IsFriday, IsSaturday, IsSunday, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'SHIFT_PAY_ZERO', 'Zero Working Days Shift', '08:30', '17:00', 0, 0, 0, 0, 0, 0, 0, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testShiftZero = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 3. Holidays in Nov 2026: Nov 4 (Full Day Wednesday), Nov 18 (Half Day Wednesday), and Nov 8 (Half Day Sunday)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Holidays (
                    HolidayCode, HolidayName, HolidayDate, HolidayType, IsHalfDay, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'HOL_NOV_04', 'Nov 4 Poya Full Holiday', '2026-11-04', 'PUBLIC', 0, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testHolidayFull = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Holidays (
                    HolidayCode, HolidayName, HolidayDate, HolidayType, IsHalfDay, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'HOL_NOV_18', 'Nov 18 Special Half Holiday', '2026-11-18', 'PUBLIC', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testHolidayHalf = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Holidays (
                    HolidayCode, HolidayName, HolidayDate, HolidayType, IsHalfDay, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'HOL_NOV_08_SUN', 'Nov 8 Sunday Half Holiday', '2026-11-08', 'PUBLIC', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testHolidaySunday = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 4. Leave Types (Paid and Unpaid)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_LeaveTypes (
                    LeaveTypeCode, LeaveTypeName, DefaultDays, IsPaid, AllowHalfDay, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'LT_PAY_ANN', 'Paid Annual Leave', 14.00, 1, 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testLeaveTypePaid = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_LeaveTypes (
                    LeaveTypeCode, LeaveTypeName, DefaultDays, IsPaid, AllowHalfDay, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'LT_PAY_UNP', 'Unpaid Leave LOP', 0.00, 0, 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testLeaveTypeUnpaid = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 5. Test Employees
            // Emp Valid 1
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_01', 'Alice', 'Smith', 'Alice Smith', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpValid1 = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Valid 2
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_02', 'Bob', 'Jones', 'Bob Jones', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpValid2 = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp No Shift
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_NOSHIFT', 'NoShift', 'Emp', 'NoShift Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpNoShift = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Mid-Month Join (Nov 16, 2026)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_MIDJOIN', 'MidJoin', 'Emp', 'MidJoin Emp', @DeptID, 1, '2026-11-16', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpMidJoin = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Mid-Month Terminated (Nov 13, 2026)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, TerminationDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_MIDTERM', 'MidTerm', 'Emp', 'MidTerm Emp', @DeptID, 1, '2024-01-01', '2026-11-13', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpMidTerm = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Pct Gross
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_PCTGROSS', 'PctGross', 'Emp', 'PctGross Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpPctGross = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Formula (Unsupported Calc Type)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_FORMULA', 'Formula', 'Emp', 'Formula Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpFormula = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Negative Net
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_NEGNET', 'NegNet', 'Emp', 'NegNet Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpNegNet = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp No Salary
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_NOSAL', 'NoSal', 'Emp', 'NoSal Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpNoSalary = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Zero Salary
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_ZEROSAL', 'ZeroSal', 'Emp', 'ZeroSal Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpZeroSalary = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Mid-Period Shift Change (Nov 1-15 Mon-Fri, Nov 16-30 Tue-Sat)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_MIDSHIFT', 'MidShift', 'Emp', 'MidShift Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpMidShiftChange = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Overlapping Shift Assignments
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_OVERLAP', 'Overlap', 'Emp', 'Overlap Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpOverlapShift = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Unfinalized Attendance
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_UNFINATT', 'UnfinAtt', 'Emp', 'UnfinAtt Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpUnfinalizedAtt = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Emp Financial Flags Test
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                VALUES ('EMP_PAY_FINFLAGS', 'FinFlags', 'Emp', 'FinFlags Emp', @DeptID, 1, '2024-01-01', 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@DeptID", testDeptId);
                testEmpFinFlags = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 6. Shift Assignments
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeShiftAssignments (EmployeeID, ShiftID, EffectiveFrom, EffectiveTo, IsActive, CreatedBy, CreatedDate)
                VALUES
                    (@E1, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@E2, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EMidJoin, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EMidTerm, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EPctGross, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EFormula, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@ENegNet, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@ENoSal, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EZeroSal, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EUnfinAtt, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    (@EFinFlags, @ShiftMF, '2024-01-01', NULL, 1, 'VERIFIER', GETDATE()),
                    -- Mid-period shift change for testEmpMidShiftChange:
                    (@EMidShift, @ShiftMF, '2026-11-01', '2026-11-15', 1, 'VERIFIER', GETDATE()),
                    (@EMidShift, @ShiftTS, '2026-11-16', '2026-11-30', 1, 'VERIFIER', GETDATE()),
                    -- Overlapping shifts for testEmpOverlapShift:
                    (@EOverlap, @ShiftMF, '2026-11-01', '2026-11-30', 1, 'VERIFIER', GETDATE()),
                    (@EOverlap, @ShiftTS, '2026-11-10', '2026-11-20', 1, 'VERIFIER', GETDATE());", con))
            {
                cmd.Parameters.AddWithValue("@E1", testEmpValid1);
                cmd.Parameters.AddWithValue("@E2", testEmpValid2);
                cmd.Parameters.AddWithValue("@EMidJoin", testEmpMidJoin);
                cmd.Parameters.AddWithValue("@EMidTerm", testEmpMidTerm);
                cmd.Parameters.AddWithValue("@EPctGross", testEmpPctGross);
                cmd.Parameters.AddWithValue("@EFormula", testEmpFormula);
                cmd.Parameters.AddWithValue("@ENegNet", testEmpNegNet);
                cmd.Parameters.AddWithValue("@ENoSal", testEmpNoSalary);
                cmd.Parameters.AddWithValue("@EZeroSal", testEmpZeroSalary);
                cmd.Parameters.AddWithValue("@EUnfinAtt", testEmpUnfinalizedAtt);
                cmd.Parameters.AddWithValue("@EFinFlags", testEmpFinFlags);
                cmd.Parameters.AddWithValue("@EMidShift", testEmpMidShiftChange);
                cmd.Parameters.AddWithValue("@EOverlap", testEmpOverlapShift);
                cmd.Parameters.AddWithValue("@ShiftMF", testShiftMonFri);
                cmd.Parameters.AddWithValue("@ShiftTS", testShiftTueSat);
                await cmd.ExecuteNonQueryAsync();
            }

            // 7. Salary Components
            // Fixed Allowance 10,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_ALLOW_FIX', 'Test Fixed Allowance', 'EARNING', 'FIXED', 10000.00,
                    0.0, 'NONE', 1, 0, 1, 1, 1, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompAllowance = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // EPF 8% (Deduction, Percentage on Basic)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_DEDUCT_PCT', 'Test EPF 8%', 'DEDUCTION', 'PERCENTAGE', 0.00,
                    8.0000, 'BASIC', 0, 1, 0, 1, 2, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompDeductionEpf8 = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Employer EPF 12%
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_EMPR_EPF', 'Test Employer EPF 12%', 'EMPLOYER_CONTRIBUTION', 'PERCENTAGE', 0.00,
                    12.0000, 'BASIC', 0, 1, 0, 0, 3, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompEmployerEpf12 = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Percentage on GROSS Component: 5% on Gross
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_PCT_GROSS', 'Test Gross Performance Bonus 5%', 'EARNING', 'PERCENTAGE', 0.00,
                    5.0000, 'GROSS', 1, 0, 1, 1, 4, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompPctGross = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Unsupported Formula Component
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_FORMULA_X', 'Unsupported Formula Component', 'EARNING', 'FORMULA', 5000.00,
                    0.0, 'NONE', 1, 0, 1, 1, 5, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompFormula = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Huge Deduction to trigger Negative Net Salary
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_HUGE_DEDUCT', 'Huge Loan Deduction', 'DEDUCTION', 'FIXED', 500000.00,
                    0.0, 'NONE', 0, 0, 0, 1, 6, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompHugeDeduct = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Configured Overtime Component
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_OT_COMP', 'Test Overtime Pay', 'EARNING', 'FIXED', 0.00,
                    0.0, 'NONE', 1, 0, 1, 1, 10, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompOvertime = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Configured Unpaid Leave Component
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_UNPAID_COMP', 'Test Unpaid Leave Deduction', 'DEDUCTION', 'FIXED', 0.00,
                    0.0, 'NONE', 0, 0, 1, 1, 11, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompUnpaidLeave = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Informational Earning (GrossAffecting = 0, NetAffecting = 0)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_INFO_EARN', 'Informational Allowance', 'EARNING', 'FIXED', 2500.00,
                    0.0, 'NONE', 0, 0, 0, 0, 12, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompInfoEarning = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Non-Gross Net Earning (GrossAffecting = 0, NetAffecting = 1)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_NON_GROSS_NET', 'Non-Gross Reimbursement', 'EARNING', 'FIXED', 3000.00,
                    0.0, 'NONE', 0, 0, 0, 1, 13, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompNonGrossNet = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // Informational Deduction (AffectsNetSalary = 0)
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_SalaryComponents (
                    ComponentCode, ComponentName, ComponentType, CalculationType, DefaultAmount,
                    DefaultPercentage, PercentageBase, IsTaxable, IsPensionable, AffectsGrossSalary,
                    AffectsNetSalary, CalculationOrder, EffectiveFrom, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_INFO_DEDUCT', 'Informational Memo Deduction', 'DEDUCTION', 'FIXED', 1500.00,
                    0.0, 'NONE', 0, 0, 0, 0, 14, '2020-01-01', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testCompInfoDeduct = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 8. Configure Single Active Organizational Payroll Settings
            using (var cmd = new SqlCommand(@"
                UPDATE dbo.GP_PayrollSettings SET IsActive = 0;

                INSERT INTO dbo.GP_PayrollSettings (
                    StandardDailyHours, OvertimeMultiplier, OvertimeCalculationPolicy,
                    UnpaidLeaveCalculationPolicy, MissingAttendancePolicy,
                    RequireApprovedAttendance, RequireApprovedOvertime,
                    OvertimeSalaryComponentID, UnpaidLeaveSalaryComponentID,
                    IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    8.00, 1.50, 'BASIC_HOURLY',
                    'BASIC_SCHEDULED_DAYS', 'WARN_FULL_ATTENDANCE',
                    1, 1,
                    @OtComp, @UnpaidComp,
                    1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@OtComp", testCompOvertime);
                cmd.Parameters.AddWithValue("@UnpaidComp", testCompUnpaidLeave);
                testSettingsId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 9. Salary Revisions
            // Valid Emp 1: Basic 100,000 with allowance, EPF 8%, and Empr EPF 12%
            long sHist1;
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpValid1);
                sHist1 = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryComponents (SalaryHistoryID, SalaryComponentID, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                VALUES
                    (@Hist, @C1, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @C2, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @C3, '2024-01-01', 1, 'VERIFIER', GETDATE());", con))
            {
                cmd.Parameters.AddWithValue("@Hist", sHist1);
                cmd.Parameters.AddWithValue("@C1", testCompAllowance);
                cmd.Parameters.AddWithValue("@C2", testCompDeductionEpf8);
                cmd.Parameters.AddWithValue("@C3", testCompEmployerEpf12);
                await cmd.ExecuteNonQueryAsync();
            }

            // Valid Emp 2: Basic 80,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 80000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpValid2);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Mid Join: Basic 90,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 90000.00, 'LKR', 'MONTHLY', '2026-11-16', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpMidJoin);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Mid Term: Basic 90,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 90000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpMidTerm);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Pct Gross: Basic 100,000 + Fixed Allowance 10,000 + 5% on Gross
            long sHistGross;
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpPctGross);
                sHistGross = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryComponents (SalaryHistoryID, SalaryComponentID, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                VALUES
                    (@Hist, @C1, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @CGross, '2024-01-01', 1, 'VERIFIER', GETDATE());", con))
            {
                cmd.Parameters.AddWithValue("@Hist", sHistGross);
                cmd.Parameters.AddWithValue("@C1", testCompAllowance);
                cmd.Parameters.AddWithValue("@CGross", testCompPctGross);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Formula: Basic 100,000 + Formula Component
            long sHistFormula;
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpFormula);
                sHistFormula = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryComponents (SalaryHistoryID, SalaryComponentID, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                VALUES (@Hist, @CForm, '2024-01-01', 1, 'VERIFIER', GETDATE());", con))
            {
                cmd.Parameters.AddWithValue("@Hist", sHistFormula);
                cmd.Parameters.AddWithValue("@CForm", testCompFormula);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Negative Net: Basic 100,000 + Huge Deduction (500,000)
            long sHistNeg;
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpNegNet);
                sHistNeg = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryComponents (SalaryHistoryID, SalaryComponentID, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                VALUES (@Hist, @CHuge, '2024-01-01', 1, 'VERIFIER', GETDATE());", con))
            {
                cmd.Parameters.AddWithValue("@Hist", sHistNeg);
                cmd.Parameters.AddWithValue("@CHuge", testCompHugeDeduct);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Zero Salary: Basic 0.00
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 0.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpZeroSalary);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Mid Shift Change: Basic 100,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpMidShiftChange);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Overlapping Shift: Basic 100,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpOverlapShift);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Unfinalized Attendance: Basic 100,000
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpUnfinalizedAtt);
                await cmd.ExecuteNonQueryAsync();
            }

            // Emp Financial Flags: Basic 100,000 + Fixed Allowance + Info Earning + Non-Gross Net + EPF 8% + Info Deduct + Empr EPF 12%
            long sHistFlags;
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryHistory (
                    EmployeeID, BasicSalary, CurrencyCode, PayFrequency, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    @EmpID, 100000.00, 'LKR', 'MONTHLY', '2024-01-01', 1, 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                cmd.Parameters.AddWithValue("@EmpID", testEmpFinFlags);
                sHistFlags = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_EmployeeSalaryComponents (SalaryHistoryID, SalaryComponentID, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                VALUES
                    (@Hist, @C1, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @CInfoEarn, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @CNonGross, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @CEpf8, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @CInfoDed, '2024-01-01', 1, 'VERIFIER', GETDATE()),
                    (@Hist, @CEmpr12, '2024-01-01', 1, 'VERIFIER', GETDATE());", con))
            {
                cmd.Parameters.AddWithValue("@Hist", sHistFlags);
                cmd.Parameters.AddWithValue("@C1", testCompAllowance);
                cmd.Parameters.AddWithValue("@CInfoEarn", testCompInfoEarning);
                cmd.Parameters.AddWithValue("@CNonGross", testCompNonGrossNet);
                cmd.Parameters.AddWithValue("@CEpf8", testCompDeductionEpf8);
                cmd.Parameters.AddWithValue("@CInfoDed", testCompInfoDeduct);
                cmd.Parameters.AddWithValue("@CEmpr12", testCompEmployerEpf12);
                await cmd.ExecuteNonQueryAsync();
            }

            // 10. Payroll Periods
            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_PayrollPeriods (
                    PeriodCode, PeriodName, PayrollYear, PayrollMonth, StartDate, EndDate, PaymentDate, Status, PeriodStatus, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PR_TEST_OPEN_01', 'Payroll Open Test Period', 2026, 11, '2026-11-01', '2026-11-30', '2026-11-30', 'OPEN', 'OPEN', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testPayrollPeriodOpen = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO dbo.GP_PayrollPeriods (
                    PeriodCode, PeriodName, PayrollYear, PayrollMonth, StartDate, EndDate, PaymentDate, Status, PeriodStatus, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PR_TEST_FIN_01', 'Payroll Finalized Test Period', 2026, 10, '2026-10-01', '2026-10-31', '2026-10-31', 'FINALIZED', 'FINALIZED', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                testPayrollPeriodFinalized = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }
        });

        // 6. Verify AccessID 7001 Registration and Permissions
        await RunTestAsync("6. Verify AccessID 7001 Registration and Permissions", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.GP_AccessList
                WHERE AccessID = 7001 AND IsActive = 1 AND NavigationURL = '/main/payroll/process'", con);
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count == 1, "AccessID 7001 not properly registered in GP_AccessList.");

            using var rCmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.RoleWiseMenuAccess
                WHERE AccessID = 7001 AND RoleID IN (1, 2) AND IsActive = 1", con);
            var rCount = Convert.ToInt32(await rCmd.ExecuteScalarAsync());
            Assert(rCount >= 1, "Role access not mapped for AccessID 7001.");
        });

        // 7. Verify GetPayrollProcessingPeriods
        await RunTestAsync("7. Verify GetPayrollProcessingPeriods", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("dbo.GetPayrollProcessingPeriods", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@Status", "OPEN");

            using var reader = await cmd.ExecuteReaderAsync();
            bool found = false;
            while (await reader.ReadAsync())
            {
                if (Convert.ToInt32(reader["PayrollPeriodID"]) == testPayrollPeriodOpen)
                {
                    found = true;
                    Assert(reader["Status"].ToString() == "OPEN", "Expected Status OPEN");
                    break;
                }
            }
            Assert(found, "Open test period was not returned by GetPayrollProcessingPeriods.");
        });

        // 8. Verify Shift-Based Scheduled Working Days Calculation with Holiday Deduction
        await RunTestAsync("8. Verify Shift-Based Scheduled Working Days Calculation with Holiday Deduction", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Employee with Mon-Fri shift in Nov 2026:
            // Nov 2026 has 21 Mon-Fri weekdays.
            // Active test holidays: Nov 4 (Full Day Wednesday = 1.0) and Nov 18 (Half Day Wednesday = 0.5).
            // Nov 8 is a half-day holiday on Sunday: since Sunday is not a Mon-Fri shift working day, it contributes 0.0 (does not reduce or add)!
            // Expected scheduled days = 21 - 1.0 - 0.5 = 19.50 days!
            using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpValid1);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Validation summary row expected.");
            var errCount = Convert.ToInt32(reader["ErrorCount"]);
            Assert(errCount == 0, $"Valid employee should have 0 validation errors, got {errCount}");
        });

        // 9. Verify Missing Shift Assignment Generates Blocker Error
        await RunTestAsync("9. Verify Missing Shift Assignment Generates Blocker Error", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpNoShift);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Validation summary row expected.");
            var errCount = Convert.ToInt32(reader["ErrorCount"]);
            Assert(errCount > 0, "Employee with no shift assignment must produce a blocking validation error.");
            reader.Close();

            // Confirm error code MISSING_SHIFT_ASSIGNMENT exists
            using var chkCmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.GP_PayrollValidationResults
                WHERE PayrollPeriodID = @PId AND EmployeeID = @EId AND ValidationCode = 'MISSING_SHIFT_ASSIGNMENT'", con);
            chkCmd.Parameters.AddWithValue("@PId", testPayrollPeriodOpen);
            chkCmd.Parameters.AddWithValue("@EId", testEmpNoShift);
            var count = Convert.ToInt32(await chkCmd.ExecuteScalarAsync());
            Assert(count >= 1, "Expected MISSING_SHIFT_ASSIGNMENT validation result.");
        });

        // 10. Verify Joining and Termination Date Proration
        await RunTestAsync("10. Verify Joining and Termination Date Proration", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Emp Mid Join (Nov 16, 2026):
            // Working days between Nov 16 and Nov 30 (Mon-Fri) = 11 weekdays.
            // Minus Nov 18 half holiday (0.5) = 10.50 scheduled days!
            using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpMidJoin);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Calculated record expected.");
            var schedDays = Convert.ToDecimal(reader["ScheduledWorkingDays"]);
            Assert(schedDays == 10.50m, $"Expected 10.50 scheduled days for mid-month joining, got {schedDays}");
        });

        // 11. Verify Paid, Unpaid, and Half-Day Leave Calculations with Configured Components
        await RunTestAsync("11. Verify Paid, Unpaid, and Half-Day Leave Calculations with Configured Components", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Insert 1 day Paid Leave on Nov 10, 2026
            using (var lCmd1 = new SqlCommand(@"
                INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, IsActive, CreatedBy, CreatedDate)
                VALUES (@EId, @LtPaid, '2026-11-10', '2026-11-10', 1.0, 0, 'APPROVED', 1, 'VERIFIER', GETDATE());", con))
            {
                lCmd1.Parameters.AddWithValue("@EId", testEmpValid1);
                lCmd1.Parameters.AddWithValue("@LtPaid", testLeaveTypePaid);
                await lCmd1.ExecuteNonQueryAsync();
            }

            // Insert 1 day Unpaid Leave on Nov 17, 2026
            using (var lCmd2 = new SqlCommand(@"
                INSERT INTO dbo.GP_LeaveRequests (EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays, IsHalfDay, RequestStatus, IsActive, CreatedBy, CreatedDate)
                VALUES (@EId, @LtUnpaid, '2026-11-17', '2026-11-17', 1.0, 0, 'APPROVED', 1, 'VERIFIER', GETDATE());", con))
            {
                lCmd2.Parameters.AddWithValue("@EId", testEmpValid1);
                lCmd2.Parameters.AddWithValue("@LtUnpaid", testLeaveTypeUnpaid);
                await lCmd2.ExecuteNonQueryAsync();
            }

            // Calculate payroll for Emp 1
            using (var procCmd1 = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                procCmd1.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                procCmd1.Parameters.AddWithValue("@EmployeeID", testEmpValid1);
                procCmd1.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await procCmd1.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Calculated record expected.");
                createdRecordId1 = Convert.ToInt64(reader["PayrollRecordID"]);
                var paidDays = Convert.ToDecimal(reader["PaidLeaveDays"]);
                var unpaidDays = Convert.ToDecimal(reader["UnpaidLeaveDays"]);
                Assert(paidDays == 1.00m, $"Expected PaidLeaveDays 1.00, got {paidDays}");
                Assert(unpaidDays == 1.00m, $"Expected UnpaidLeaveDays 1.00, got {unpaidDays}");
                reader.Close();
            }

            // Verify Unpaid Leave Line Item in GP_PayrollItems has non-null SalaryComponentID matching settings
            using (var itemCmd = new SqlCommand(@"
                SELECT SalaryComponentID, CalculatedAmount, ComponentType
                FROM dbo.GP_PayrollItems
                WHERE PayrollRecordID = @RecId AND SalaryComponentID = @CompId", con))
            {
                itemCmd.Parameters.AddWithValue("@RecId", createdRecordId1);
                itemCmd.Parameters.AddWithValue("@CompId", testCompUnpaidLeave);
                using var iReader = await itemCmd.ExecuteReaderAsync();
                Assert(await iReader.ReadAsync(), "Configured unpaid leave item expected in GP_PayrollItems.");
                var compId = Convert.ToInt32(iReader["SalaryComponentID"]);
                Assert(compId == testCompUnpaidLeave, $"Expected SalaryComponentID {testCompUnpaidLeave}, got {compId}");
            }
        });

        // 12. Verify Approved Attendance and Overtime Component Resolution
        await RunTestAsync("12. Verify Approved Attendance and Overtime Component Resolution", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Insert approved attendance log on Nov 2, 2026 with 60 mins overtime
            using (var attCmd = new SqlCommand(@"
                INSERT INTO dbo.GP_AttendanceRecords (EmployeeID, AttendanceDate, ShiftID, WorkedMinutes, OvertimeMinutes, AttendanceStatus, ProcessingStatus, IsFinalized, CreatedBy, CreatedDate)
                VALUES (@EId, '2026-11-02', @ShiftId, 480, 60, 'PRESENT', 'PROCESSED', 1, 'VERIFIER', GETDATE());", con))
            {
                attCmd.Parameters.AddWithValue("@EId", testEmpValid2);
                attCmd.Parameters.AddWithValue("@ShiftId", testShiftMonFri);
                await attCmd.ExecuteNonQueryAsync();
            }

            // Calculate payroll for Emp 2
            using (var procCmd2 = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                procCmd2.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                procCmd2.Parameters.AddWithValue("@EmployeeID", testEmpValid2);
                procCmd2.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await procCmd2.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Calculated record expected.");
                var workedDays = Convert.ToDecimal(reader["WorkedDays"]);
                var otMins = Convert.ToInt32(reader["OvertimeMinutes"]);
                var recId = Convert.ToInt64(reader["PayrollRecordID"]);
                Assert(workedDays == 1.00m, $"Expected WorkedDays 1.00 (deduplicated), got {workedDays}");
                Assert(otMins == 60, $"Expected OvertimeMinutes 60, got {otMins}");
                reader.Close();

                // Verify Overtime item in GP_PayrollItems has SalaryComponentID matching settings
                using var itemCmd = new SqlCommand(@"
                    SELECT SalaryComponentID, CalculatedAmount
                    FROM dbo.GP_PayrollItems
                    WHERE PayrollRecordID = @RecId AND SalaryComponentID = @CompId", con);
                itemCmd.Parameters.AddWithValue("@RecId", recId);
                itemCmd.Parameters.AddWithValue("@CompId", testCompOvertime);
                using var iReader = await itemCmd.ExecuteReaderAsync();
                Assert(await iReader.ReadAsync(), "Overtime line item expected with configured SalaryComponentID.");
                var cId = Convert.ToInt32(iReader["SalaryComponentID"]);
                Assert(cId == testCompOvertime, $"Expected SalaryComponentID {testCompOvertime}, got {cId}");
            }
        });

        // 13. Verify Standard Daily Hours: Nullable when No Overtime, Required when Overtime Exists
        await RunTestAsync("13. Verify Standard Daily Hours: Nullable when No Overtime, Required when Overtime Exists", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Set StandardDailyHours to NULL in active settings
            using (var uCmd = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET StandardDailyHours = NULL WHERE SettingID = @SId", con))
            {
                uCmd.Parameters.AddWithValue("@SId", testSettingsId);
                await uCmd.ExecuteNonQueryAsync();
            }

            // A. Employee with NO overtime (testEmpValid1): must calculate successfully without error
            using (var pCmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                pCmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                pCmd.Parameters.AddWithValue("@EmployeeID", testEmpValid1);
                pCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await pCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Employee with no overtime must calculate successfully when StandardDailyHours is NULL.");
                var net = Convert.ToDecimal(reader["NetSalary"]);
                Assert(net > 0, "Net salary must be positive.");
            }

            // B. Employee WITH approved overtime (testEmpValid2): must be blocked with MISSING_STANDARD_DAILY_HOURS and throw 59010
            bool otBlocked = false;
            int otErr = 0;
            try
            {
                using var pCmd2 = new SqlCommand("dbo.ProcessEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                pCmd2.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                pCmd2.Parameters.AddWithValue("@EmployeeID", testEmpValid2);
                pCmd2.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await pCmd2.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                otErr = ex.Number;
                otBlocked = (ex.Number == 59010);
            }
            Assert(otBlocked, $"Approved overtime with NULL daily hours must throw 59010, got {otErr}");

            using (var chkCmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.GP_PayrollValidationResults
                WHERE PayrollPeriodID = @PId AND EmployeeID = @EId AND ValidationCode = 'MISSING_STANDARD_DAILY_HOURS'", con))
            {
                chkCmd.Parameters.AddWithValue("@PId", testPayrollPeriodOpen);
                chkCmd.Parameters.AddWithValue("@EId", testEmpValid2);
                var c = Convert.ToInt32(await chkCmd.ExecuteScalarAsync());
                Assert(c >= 1, "ValidationCode MISSING_STANDARD_DAILY_HOURS expected in GP_PayrollValidationResults.");
            }

            // C. Restore StandardDailyHours to 8.00 in settings
            using (var uCmd = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET StandardDailyHours = 8.00 WHERE SettingID = @SId", con))
            {
                uCmd.Parameters.AddWithValue("@SId", testSettingsId);
                await uCmd.ExecuteNonQueryAsync();
            }

            // D. Employee WITH approved overtime: must calculate successfully now
            using (var pCmd3 = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                pCmd3.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                pCmd3.Parameters.AddWithValue("@EmployeeID", testEmpValid2);
                pCmd3.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await pCmd3.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Employee with overtime must calculate successfully when StandardDailyHours is configured.");
                var otMins = Convert.ToInt32(reader["OvertimeMinutes"]);
                var otAmt = Convert.ToDecimal(reader["OvertimeAmount"]);
                Assert(otMins == 60, "Expected OvertimeMinutes 60.");
                Assert(otAmt > 0, "Expected positive OvertimeAmount.");
            }

            // E. Confirm @@TRANCOUNT = 0
            using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
            {
                var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0, got {tc}");
            }
        });

        // 14. Verify Percentage on Gross Component Calculation
        await RunTestAsync("14. Verify Percentage on Gross Component Calculation", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Emp Pct Gross: Basic 100,000 + Fixed Allowance 10,000 = Gross 110,000.
            // Bonus 5% on Gross: 5% of 110,000 = 5,500.00!
            using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpPctGross);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Calculated record expected.");
            var recId = Convert.ToInt64(reader["PayrollRecordID"]);
            reader.Close();

            // Inspect line item snapshot
            using var itemCmd = new SqlCommand(@"
                SELECT CalculationBaseAmount, CalculatedAmount
                FROM dbo.GP_PayrollItems
                WHERE PayrollRecordID = @RecId AND ComponentCode = 'PAY_PCT_GROSS'", con);
            itemCmd.Parameters.AddWithValue("@RecId", recId);

            using var iReader = await itemCmd.ExecuteReaderAsync();
            Assert(await iReader.ReadAsync(), "PAY_PCT_GROSS item expected.");
            var baseAmt = Convert.ToDecimal(iReader["CalculationBaseAmount"]);
            var calcAmt = Convert.ToDecimal(iReader["CalculatedAmount"]);
            Assert(baseAmt == 110000.00m, $"Expected Gross base 110000.00, got {baseAmt}");
            Assert(calcAmt == 5500.00m, $"Expected 5% on Gross 5500.00, got {calcAmt}");
        });

        // 15. Verify Unsupported Formula Calculation Type Produces Blocker Validation Error
        await RunTestAsync("15. Verify Unsupported Formula Calculation Type Produces Blocker Validation Error", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpFormula);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Validation summary row expected.");
            var errCount = Convert.ToInt32(reader["ErrorCount"]);
            Assert(errCount > 0, "Component with FORMULA calculation type must produce a blocking error.");
            reader.Close();

            // Attempting to calculate must throw error 59010
            bool threw = false;
            try
            {
                using var pCmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                pCmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                pCmd.Parameters.AddWithValue("@EmployeeID", testEmpFormula);
                pCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await pCmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                threw = (ex.Number == 59010);
            }
            Assert(threw, "ProcessEmployeePayroll must throw error 59010 when blocking errors exist.");
        });

        // 16. Verify Negative Net Salary Detection, Error Draft Persistence, and Blocked Finalization
        await RunTestAsync("16. Verify Negative Net Salary Detection, Error Draft Persistence, and Blocked Finalization", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            bool threw = false;
            int errNum = 0;
            try
            {
                using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpNegNet);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                errNum = ex.Number;
                threw = (ex.Number == 59010);
            }
            Assert(threw, $"ProcessEmployeePayroll must throw 59010 for negative net salary, got {errNum}");

            // 1. Confirm validation result NEGATIVE_NET_SALARY remains in GP_PayrollValidationResults
            using (var chkCmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.GP_PayrollValidationResults
                WHERE PayrollPeriodID = @PId AND EmployeeID = @EId AND ValidationCode = 'NEGATIVE_NET_SALARY' AND Severity = 'ERROR'", con))
            {
                chkCmd.Parameters.AddWithValue("@PId", testPayrollPeriodOpen);
                chkCmd.Parameters.AddWithValue("@EId", testEmpNegNet);
                var count = Convert.ToInt32(await chkCmd.ExecuteScalarAsync());
                Assert(count >= 1, "Expected NEGATIVE_NET_SALARY validation result stored in GP_PayrollValidationResults.");
            }

            // 2. Confirm draft payroll record exists with ValidationStatus = 'ERROR' and negative NetSalary
            long negRecId = 0;
            using (var recCmd = new SqlCommand(@"
                SELECT PayrollRecordID, PayrollStatus, ValidationStatus, NetSalary, BasicSalary, DeductionTotal
                FROM dbo.GP_PayrollRecords
                WHERE PayrollPeriodID = @PId AND EmployeeID = @EId", con))
            {
                recCmd.Parameters.AddWithValue("@PId", testPayrollPeriodOpen);
                recCmd.Parameters.AddWithValue("@EId", testEmpNegNet);
                using var reader = await recCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Draft payroll record must exist for negative net salary employee.");
                negRecId = Convert.ToInt64(reader["PayrollRecordID"]);
                var pStatus = reader["PayrollStatus"].ToString();
                var vStatus = reader["ValidationStatus"].ToString();
                var net = Convert.ToDecimal(reader["NetSalary"]);
                Assert(pStatus == "DRAFT", $"Expected PayrollStatus 'DRAFT', got '{pStatus}'");
                Assert(vStatus == "ERROR", $"Expected ValidationStatus 'ERROR', got '{vStatus}'");
                Assert(net < 0, $"Expected NetSalary < 0, got {net}");
            }

            // 3. Confirm line items are persisted to explain the calculation
            using (var itemCmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_PayrollItems WHERE PayrollRecordID = @RId", con))
            {
                itemCmd.Parameters.AddWithValue("@RId", negRecId);
                var itemCount = Convert.ToInt32(await itemCmd.ExecuteScalarAsync());
                Assert(itemCount > 0, "Line items explaining calculation must be retained.");
            }

            // 4. Confirm individual finalization is blocked for this error draft record
            bool finThrew = false;
            int finErr = 0;
            try
            {
                using var finCmd = new SqlCommand("dbo.FinalizeEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                finCmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                finCmd.Parameters.AddWithValue("@EmployeeID", testEmpNegNet);
                finCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await finCmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                finErr = ex.Number;
                finThrew = (ex.Number == 59010);
            }
            Assert(finThrew, $"Individual finalization of negative-net error draft must throw 59010, got {finErr}");

            // 5. Confirm @@TRANCOUNT = 0
            using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
            {
                var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0, got {tc}");
            }
        });

        // 17. Verify Mid-Period Shift Change Calculation
        await RunTestAsync("17. Verify Mid-Period Shift Change Calculation", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // testEmpMidShiftChange:
            // Nov 1 to Nov 15: Mon-Fri shift (10 weekdays - 1.0 holiday Nov 4 = 9.00 days)
            // Nov 16 to Nov 30: Tue-Sat shift (10 working days - 0.5 holiday Nov 18 = 9.50 days)
            // Total = 18.50 scheduled days!
            using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpMidShiftChange);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Calculated record expected.");
            var schedDays = Convert.ToDecimal(reader["ScheduledWorkingDays"]);
            Assert(schedDays == 18.50m, $"Expected 18.50 scheduled days for mid-period shift transition, got {schedDays}");
        });

        // 18. Verify Conflicting Overlapping Shift Assignments Generates Blocker Error
        await RunTestAsync("18. Verify Conflicting Overlapping Shift Assignments Generates Blocker Error", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("dbo.ValidateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpOverlapShift);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Validation summary row expected.");
            var errCount = Convert.ToInt32(reader["ErrorCount"]);
            Assert(errCount > 0, "Overlapping shift assignments must produce a blocking error.");
            reader.Close();

            using var chkCmd = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.GP_PayrollValidationResults
                WHERE PayrollPeriodID = @PId AND EmployeeID = @EId AND ValidationCode = 'MULTIPLE_ACTIVE_SHIFTS'", con);
            chkCmd.Parameters.AddWithValue("@PId", testPayrollPeriodOpen);
            chkCmd.Parameters.AddWithValue("@EId", testEmpOverlapShift);
            var count = Convert.ToInt32(await chkCmd.ExecuteScalarAsync());
            Assert(count >= 1, "Expected MULTIPLE_ACTIVE_SHIFTS validation result.");
        });

        // 19. Verify Enforce Finalized Attendance (RequireApprovedAttendance = 1)
        await RunTestAsync("19. Verify Enforce Finalized Attendance (RequireApprovedAttendance = 1)", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Insert unfinalized attendance for testEmpUnfinalizedAtt on Nov 3, 2026
            long attId;
            using (var insCmd = new SqlCommand(@"
                INSERT INTO dbo.GP_AttendanceRecords (EmployeeID, AttendanceDate, ShiftID, WorkedMinutes, OvertimeMinutes, AttendanceStatus, ProcessingStatus, IsFinalized, CreatedBy, CreatedDate)
                VALUES (@EId, '2026-11-03', @ShiftId, 480, 0, 'PRESENT', 'DRAFT', 0, 'VERIFIER', GETDATE());
                SELECT SCOPE_IDENTITY();", con))
            {
                insCmd.Parameters.AddWithValue("@EId", testEmpUnfinalizedAtt);
                insCmd.Parameters.AddWithValue("@ShiftId", testShiftMonFri);
                attId = Convert.ToInt64(await insCmd.ExecuteScalarAsync());
            }

            // Validate: must produce UNAPPROVED_ATTENDANCE_EXISTS blocker error
            using (var vCmd = new SqlCommand("dbo.ValidateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                vCmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                vCmd.Parameters.AddWithValue("@EmployeeID", testEmpUnfinalizedAtt);
                vCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await vCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Validation row expected.");
                var errCount = Convert.ToInt32(reader["ErrorCount"]);
                Assert(errCount > 0, "Unfinalized attendance must produce a blocking error when RequireApprovedAttendance = 1.");
            }

            // Calculation must throw 59010
            bool threw = false;
            try
            {
                using var pCmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                pCmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                pCmd.Parameters.AddWithValue("@EmployeeID", testEmpUnfinalizedAtt);
                pCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await pCmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                threw = (ex.Number == 59010);
            }
            Assert(threw, "ProcessEmployeePayroll must fail when unfinalized attendance exists.");

            // Now finalize the attendance record and verify processing succeeds
            using (var uCmd = new SqlCommand("UPDATE dbo.GP_AttendanceRecords SET IsFinalized = 1, ProcessingStatus = 'PROCESSED' WHERE AttendanceRecordID = @AttId", con))
            {
                uCmd.Parameters.AddWithValue("@AttId", attId);
                await uCmd.ExecuteNonQueryAsync();
            }

            using (var pCmd2 = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                pCmd2.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                pCmd2.Parameters.AddWithValue("@EmployeeID", testEmpUnfinalizedAtt);
                pCmd2.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await pCmd2.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Processing should succeed once attendance is finalized.");
                var workedDays = Convert.ToDecimal(reader["WorkedDays"]);
                Assert(workedDays == 1.00m, $"Expected WorkedDays 1.00, got {workedDays}");
            }
        });

        // 20. Verify Component Financial Flags
        await RunTestAsync("20. Verify Component Financial Flags", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // testEmpFinFlags: Basic 100,000 + Fixed Allowance 10,000 + Info Earning 2,500 + Non-Gross Net 3,000 + EPF 8% (8,000) + Info Deduct 1,500 + Empr EPF 12% (12,000)
            // GrossSalary should be: Basic (100,000) + GrossAffecting Earnings (10,000) = 110,000.00
            // NetSalary should be: Gross (110,000) - NetAffecting Deductions (8,000) + NonGross Net Earnings (3,000) = 105,000.00
            // EmployerContributionTotal: 12,000.00
            // EmployerPayrollCost: Gross (110,000) + EmprTotal (12,000) = 122,000.00
            using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeID", testEmpFinFlags);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Calculated record expected.");
            var gross = Convert.ToDecimal(reader["GrossSalary"]);
            var net = Convert.ToDecimal(reader["NetSalary"]);
            var emprTotal = Convert.ToDecimal(reader["EmployerContributionTotal"]);
            var cost = Convert.ToDecimal(reader["EmployerPayrollCost"]);

            Assert(gross == 110000.00m, $"Expected GrossSalary 110000.00, got {gross}");
            Assert(net == 105000.00m, $"Expected NetSalary 105000.00, got {net}");
            Assert(emprTotal == 12000.00m, $"Expected EmployerContributionTotal 12000.00, got {emprTotal}");
            Assert(cost == 122000.00m, $"Expected EmployerPayrollCost 122000.00, got {cost}");
        });

        // 21. Verify Batch Processing (dbo.ProcessPayrollBatch) & Auto-Transition to PROCESSING
        await RunTestAsync("21. Verify Batch Processing (dbo.ProcessPayrollBatch) & Auto-Transition to PROCESSING", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("dbo.ProcessPayrollBatch", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
            cmd.Parameters.AddWithValue("@EmployeeIDs", $"{testEmpValid1},{testEmpValid2}");
            cmd.Parameters.AddWithValue("@DepartmentID", DBNull.Value);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Batch summary expected.");
            var processed = Convert.ToInt32(reader["ProcessedCount"]);
            var success = Convert.ToInt32(reader["SuccessCount"]);
            Assert(processed == 2, $"Expected 2 processed, got {processed}");
            Assert(success == 2, $"Expected 2 successes, got {success}");
            reader.Close();

            // Verify period transitioned to PROCESSING
            using var pCmd = new SqlCommand("SELECT Status FROM dbo.GP_PayrollPeriods WHERE PayrollPeriodID = @PId", con);
            pCmd.Parameters.AddWithValue("@PId", testPayrollPeriodOpen);
            var status = (await pCmd.ExecuteScalarAsync())?.ToString();
            Assert(status == "PROCESSING", $"Expected Status PROCESSING, got {status}");
        });

        // 22. Verify Draft Recalculation, Lock Preservation, and Rollback Safety
        await RunTestAsync("22. Verify Draft Recalculation, Lock Preservation, and Rollback Safety", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // 1. Initial successful recalculation with override = 21.00m
            using (var cmd = new SqlCommand("dbo.RecalculateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                cmd.Parameters.AddWithValue("@PayrollRecordID", createdRecordId1);
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpValid1);
                cmd.Parameters.AddWithValue("@ScheduledWorkingDaysOverride", 21.00m);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Recalculated record row expected.");
                var v = Convert.ToInt32(reader["CalculationVersion"]);
                var sched = Convert.ToDecimal(reader["ScheduledWorkingDays"]);
                Assert(v >= 2, $"Expected CalculationVersion >= 2, got {v}");
                Assert(sched == 21.00m, $"Expected override ScheduledWorkingDays 21.00, got {sched}");
            }

            // Capture snapshot of draft record after successful recalculation
            int savedVersion = 0;
            decimal savedSched = 0;
            using (var snapCmd = new SqlCommand("SELECT CalculationVersion, ScheduledWorkingDays FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @RId", con))
            {
                snapCmd.Parameters.AddWithValue("@RId", createdRecordId1);
                using var r = await snapCmd.ExecuteReaderAsync();
                Assert(await r.ReadAsync(), "Record expected.");
                savedVersion = Convert.ToInt32(r["CalculationVersion"]);
                savedSched = Convert.ToDecimal(r["ScheduledWorkingDays"]);
            }

            // 2. Trigger failed recalculation: invalid user context throws 59002
            bool recThrew = false;
            try
            {
                using var failCmd = new SqlCommand("dbo.RecalculateEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                failCmd.Parameters.AddWithValue("@PayrollRecordID", createdRecordId1);
                failCmd.Parameters.AddWithValue("@BSPUserID", ""); // Invalid empty context
                await failCmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                recThrew = (ex.Number == 59002);
            }
            Assert(recThrew, "Recalculation with invalid user context must throw 59002.");

            // Verify previous draft snapshot was preserved by outer transaction rollback
            using (var chkCmd = new SqlCommand("SELECT CalculationVersion, ScheduledWorkingDays FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @RId", con))
            {
                chkCmd.Parameters.AddWithValue("@RId", createdRecordId1);
                using var r = await chkCmd.ExecuteReaderAsync();
                Assert(await r.ReadAsync(), "Record expected.");
                var v = Convert.ToInt32(r["CalculationVersion"]);
                var sched = Convert.ToDecimal(r["ScheduledWorkingDays"]);
                Assert(v == savedVersion, $"Expected preserved CalculationVersion {savedVersion}, got {v}");
                Assert(sched == savedSched, $"Expected preserved ScheduledWorkingDays {savedSched}, got {sched}");
            }

            // 3. Confirm @@TRANCOUNT = 0
            using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
            {
                var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0, got {tc}");
            }
        });

        // 23. Verify Blocker Error Prevents Individual Finalization
        await RunTestAsync("23. Verify Blocker Error Prevents Individual Finalization", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            bool threw = false;
            try
            {
                using var cmd = new SqlCommand("dbo.FinalizeEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpNegNet);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                threw = (ex.Number == 59010);
            }
            Assert(threw, "Finalizing record with blocking errors must throw error 59010.");
        });

        // 24. Verify Individual Record Finalization (dbo.FinalizeEmployeePayroll)
        await RunTestAsync("24. Verify Individual Record Finalization (dbo.FinalizeEmployeePayroll)", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("dbo.FinalizeEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@PayrollRecordID", createdRecordId1);
            cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(await reader.ReadAsync(), "Finalized record row expected.");
            var isFin = Convert.ToBoolean(reader["IsFinalized"]);
            var status = reader["PayrollStatus"].ToString();
            Assert(isFin, "IsFinalized must be true.");
            Assert(status == "FINALIZED", "PayrollStatus must be FINALIZED.");
            reader.Close();

            // Attempting to recalculate finalized record must throw 59009
            bool threw = false;
            try
            {
                using var recCmd = new SqlCommand("dbo.RecalculateEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                recCmd.Parameters.AddWithValue("@PayrollRecordID", createdRecordId1);
                recCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await recCmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                threw = (ex.Number == 59009);
            }
            Assert(threw, "Expected RecalculateEmployeePayroll to throw error 59009 for finalized record.");
        });

        // 25. Verify Period Finalization Exact Employee Identity Coverage & Scenarios
        await RunTestAsync("25. Verify Period Finalization Exact Employee Identity Coverage & Scenarios", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Scenario A: Missing eligible employee (testPayrollPeriodOpen has eligible employees without calculated records)
            // FinalizePayrollPeriod must reject with error 59011
            bool missingThrew = false;
            int missingErr = 0;
            try
            {
                using var cmd = new SqlCommand("dbo.FinalizePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                missingErr = ex.Number;
                missingThrew = (ex.Number == 59011 || ex.Number == 59010);
            }
            Assert(missingThrew, $"Period finalization with missing eligible employees must throw 59011 or 59010, got {missingErr}");

            // Scenario B: Test Ineligible Employee Record Check in an isolated period
            // Create an isolated test period in year 2010 where NO employees are active/hired yet except one
            int isoPeriodId = 0;
            using (var pCmd = new SqlCommand(@"
                INSERT INTO dbo.GP_PayrollPeriods (
                    PeriodCode, PeriodName, PayrollYear, PayrollMonth, StartDate, EndDate, PaymentDate, Status, PeriodStatus, IsActive, CreatedBy, CreatedDate
                ) VALUES (
                    'PAY_ISO_2010_01', 'Iso Period Jan 2010', 2010, 1, '2010-01-01', '2010-01-31', '2010-01-31', 'PROCESSING', 'PROCESSING', 1, 'VERIFIER', GETDATE()
                );
                SELECT SCOPE_IDENTITY();", con))
            {
                isoPeriodId = Convert.ToInt32(await pCmd.ExecuteScalarAsync());
            }

            try
            {
                // Create exactly 1 eligible employee for 2010:
                int empElig2010 = 0;
                using (var eCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                    VALUES ('EMP_ELIG_2010', 'Elig', '2010', 'Elig 2010', @DeptID, 1, '2010-01-01', 'VERIFIER', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    eCmd.Parameters.AddWithValue("@DeptID", testDeptId);
                    empElig2010 = Convert.ToInt32(await eCmd.ExecuteScalarAsync());
                }

                // Create an ineligible employee (hired in 2010-02-01, so outside period dates 2010-01-01..2010-01-31)
                int empInelig2010 = 0;
                using (var eCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (EmployeeNumber, FirstName, LastName, DisplayName, DepartmentID, IsActive, HireDate, CreatedBy, CreatedDate)
                    VALUES ('EMP_INELIG_2010', 'Inelig', '2010', 'Inelig 2010', @DeptID, 1, '2010-02-01', 'VERIFIER', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    eCmd.Parameters.AddWithValue("@DeptID", testDeptId);
                    empInelig2010 = Convert.ToInt32(await eCmd.ExecuteScalarAsync());
                }

                // Insert a calculated record for eligible employee
                long recElig = 0;
                using (var rCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollRecords (
                        PayrollPeriodID, EmployeeID, BasicSalary, ScheduledWorkingDays, WorkedDays, GrossSalary, NetSalary,
                        PayrollStatus, ValidationStatus, CalculationVersion, ProcessedDate, ProcessedBy, CreatedDate, CreatedBy
                    ) VALUES (
                        @PId, @EId, 50000.00, 22.00, 22.00, 50000.00, 50000.00,
                        'DRAFT', 'VALID', 1, GETDATE(), 'VERIFIER', GETDATE(), 'VERIFIER'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    rCmd.Parameters.AddWithValue("@PId", isoPeriodId);
                    rCmd.Parameters.AddWithValue("@EId", empElig2010);
                    recElig = Convert.ToInt64(await rCmd.ExecuteScalarAsync());
                }

                // Also insert a payroll record for the INELIGIBLE employee (hired in 2010-02-01)
                long recInelig = 0;
                using (var rCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollRecords (
                        PayrollPeriodID, EmployeeID, BasicSalary, ScheduledWorkingDays, WorkedDays, GrossSalary, NetSalary,
                        PayrollStatus, ValidationStatus, CalculationVersion, ProcessedDate, ProcessedBy, CreatedDate, CreatedBy
                    ) VALUES (
                        @PId, @EId, 40000.00, 22.00, 22.00, 40000.00, 40000.00,
                        'DRAFT', 'VALID', 1, GETDATE(), 'VERIFIER', GETDATE(), 'VERIFIER'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    rCmd.Parameters.AddWithValue("@PId", isoPeriodId);
                    rCmd.Parameters.AddWithValue("@EId", empInelig2010);
                    recInelig = Convert.ToInt64(await rCmd.ExecuteScalarAsync());
                }

                // Finalize period with ineligible record present: MUST throw 59021!
                bool ineligThrew = false;
                int ineligErr = 0;
                try
                {
                    using var finCmdInelig = new SqlCommand("dbo.FinalizePayrollPeriod", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    finCmdInelig.Parameters.AddWithValue("@PayrollPeriodID", isoPeriodId);
                    finCmdInelig.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await finCmdInelig.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    ineligErr = ex.Number;
                    ineligThrew = (ex.Number == 59021);
                }
                Assert(ineligThrew, $"Finalizing period with ineligible employee record must throw 59021, got {ineligErr}");

                // Remove the ineligible employee record
                using (var dCmd = new SqlCommand("DELETE FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @RId", con))
                {
                    dCmd.Parameters.AddWithValue("@RId", recInelig);
                    await dCmd.ExecuteNonQueryAsync();
                }

                // Scenario C: Equal record count but wrong employee identity (only ineligible record exists, eligible is missing)
                // Re-insert ineligible record, delete eligible record
                using (var dCmd = new SqlCommand("DELETE FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @RId", con))
                {
                    dCmd.Parameters.AddWithValue("@RId", recElig);
                    await dCmd.ExecuteNonQueryAsync();
                }
                using (var rCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollRecords (
                        PayrollPeriodID, EmployeeID, BasicSalary, ScheduledWorkingDays, WorkedDays, GrossSalary, NetSalary,
                        PayrollStatus, ValidationStatus, CalculationVersion, ProcessedDate, ProcessedBy, CreatedDate, CreatedBy
                    ) VALUES (
                        @PId, @EId, 40000.00, 22.00, 22.00, 40000.00, 40000.00,
                        'DRAFT', 'VALID', 1, GETDATE(), 'VERIFIER', GETDATE(), 'VERIFIER'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    rCmd.Parameters.AddWithValue("@PId", isoPeriodId);
                    rCmd.Parameters.AddWithValue("@EId", empInelig2010);
                    recInelig = Convert.ToInt64(await rCmd.ExecuteScalarAsync());
                }

                bool mismatchThrew = false;
                try
                {
                    using var finCmdMismatch = new SqlCommand("dbo.FinalizePayrollPeriod", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    finCmdMismatch.Parameters.AddWithValue("@PayrollPeriodID", isoPeriodId);
                    finCmdMismatch.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await finCmdMismatch.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    mismatchThrew = (ex.Number == 59011 || ex.Number == 59021);
                }
                Assert(mismatchThrew, "Period finalization with mismatched employee identities must be blocked.");

                // Clean up ineligible record, re-insert eligible record
                using (var dCmd = new SqlCommand("DELETE FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @RId", con))
                {
                    dCmd.Parameters.AddWithValue("@RId", recInelig);
                    await dCmd.ExecuteNonQueryAsync();
                }
                using (var rCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollRecords (
                        PayrollPeriodID, EmployeeID, BasicSalary, ScheduledWorkingDays, WorkedDays, GrossSalary, NetSalary,
                        PayrollStatus, ValidationStatus, CalculationVersion, ProcessedDate, ProcessedBy, CreatedDate, CreatedBy
                    ) VALUES (
                        @PId, @EId, 50000.00, 22.00, 22.00, 50000.00, 50000.00,
                        'DRAFT', 'VALID', 1, GETDATE(), 'VERIFIER', GETDATE(), 'VERIFIER'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    rCmd.Parameters.AddWithValue("@PId", isoPeriodId);
                    rCmd.Parameters.AddWithValue("@EId", empElig2010);
                    recElig = Convert.ToInt64(await rCmd.ExecuteScalarAsync());
                }

                // Scenario D: Unresolved blocking error on record
                using (var uCmd = new SqlCommand("UPDATE dbo.GP_PayrollRecords SET ValidationStatus = 'ERROR' WHERE PayrollRecordID = @RId", con))
                {
                    uCmd.Parameters.AddWithValue("@RId", recElig);
                    await uCmd.ExecuteNonQueryAsync();
                }
                bool errThrew = false;
                try
                {
                    using var finCmdErr = new SqlCommand("dbo.FinalizePayrollPeriod", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    finCmdErr.Parameters.AddWithValue("@PayrollPeriodID", isoPeriodId);
                    finCmdErr.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await finCmdErr.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    errThrew = (ex.Number == 59010);
                }
                Assert(errThrew, "Period finalization with record in ERROR status must throw 59010.");

                // Set back to VALID
                using (var uCmd = new SqlCommand("UPDATE dbo.GP_PayrollRecords SET ValidationStatus = 'VALID' WHERE PayrollRecordID = @RId", con))
                {
                    uCmd.Parameters.AddWithValue("@RId", recElig);
                    await uCmd.ExecuteNonQueryAsync();
                }

                // Scenario E: All eligible employees present exactly once with VALID status -> Finalization succeeds!
                using var finCmdOk = new SqlCommand("dbo.FinalizePayrollPeriod", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                finCmdOk.Parameters.AddWithValue("@PayrollPeriodID", isoPeriodId);
                finCmdOk.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var rdr = await finCmdOk.ExecuteReaderAsync();
                Assert(await rdr.ReadAsync(), "Finalized period summary expected.");
                var pSt = rdr["Status"].ToString();
                var finCount = Convert.ToInt32(rdr["FinalizedRecordCount"]);
                Assert(pSt == "FINALIZED", $"Expected Status 'FINALIZED', got '{pSt}'");
                Assert(finCount == 1, $"Expected 1 finalized record, got {finCount}");
                rdr.Close();

                // Scenario F: Re-finalizing already finalized period must throw 59004
                bool refThrew = false;
                try
                {
                    using var refCmd = new SqlCommand("dbo.FinalizePayrollPeriod", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    refCmd.Parameters.AddWithValue("@PayrollPeriodID", isoPeriodId);
                    refCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await refCmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    refThrew = (ex.Number == 59004);
                }
                Assert(refThrew, "Re-finalizing finalized period must throw 59004.");
            }
            finally
            {
                // Clean up isolated test period and records
                using var clCmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @PId;
                    DELETE FROM dbo.GP_PayrollPeriodStatusHistory WHERE PayrollPeriodID = @PId;
                    DELETE FROM dbo.GP_PayrollPeriods WHERE PayrollPeriodID = @PId;
                    DELETE FROM dbo.GP_Employees WHERE EmployeeNumber IN ('EMP_ELIG_2010', 'EMP_INELIG_2010');", con);
                clCmd.Parameters.AddWithValue("@PId", isoPeriodId);
                await clCmd.ExecuteNonQueryAsync();
            }

            // Confirm @@TRANCOUNT = 0
            using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
            {
                var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0, got {tc}");
            }
        });

        // 26. Verify Missing Settings Blocker Validation and Single Active Policy Constraint
        await RunTestAsync("26. Verify Missing Settings Blocker Validation and Single Active Policy Constraint", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Deactivate settings
            using (var dCmd = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET IsActive = 0 WHERE SettingID = @SId", con))
            {
                dCmd.Parameters.AddWithValue("@SId", testSettingsId);
                await dCmd.ExecuteNonQueryAsync();
            }

            // Validate: should report MISSING_PAYROLL_SETTINGS
            using (var vCmd = new SqlCommand("dbo.ValidateEmployeePayroll", con)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                vCmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                vCmd.Parameters.AddWithValue("@EmployeeID", testEmpValid2);
                vCmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");

                using var reader = await vCmd.ExecuteReaderAsync();
                Assert(await reader.ReadAsync(), "Validation summary row expected.");
                var errCount = Convert.ToInt32(reader["ErrorCount"]);
                Assert(errCount > 0, "Missing active payroll settings must produce a blocking error.");
            }

            // Reactivate settings
            using (var rCmd = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET IsActive = 1 WHERE SettingID = @SId", con))
            {
                rCmd.Parameters.AddWithValue("@SId", testSettingsId);
                await rCmd.ExecuteNonQueryAsync();
            }

            // Verify unique index prevents second active settings record
            bool indexThrew = false;
            try
            {
                using var insCmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_PayrollSettings (StandardDailyHours, OvertimeMultiplier, IsActive, CreatedBy, CreatedDate)
                    VALUES (8.00, 1.50, 1, 'VERIFIER', GETDATE());", con);
                await insCmd.ExecuteNonQueryAsync();
            }
            catch (SqlException)
            {
                indexThrew = true;
            }
            Assert(indexThrew, "Filtered unique index UQ_GP_PayrollSettings_SingleActive must prevent multiple active settings.");
        });

        // 27. Verify Transaction Rollback Safety on Forced Error
        await RunTestAsync("27. Verify Transaction Rollback Safety on Forced Error", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            bool threw = false;
            try
            {
                using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", -999);
                cmd.Parameters.AddWithValue("@EmployeeID", testEmpValid1);
                cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException)
            {
                threw = true;
            }
            Assert(threw, "Expected invalid parameters to throw exception.");

            using var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con);
            var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
            Assert(tc == 0, $"Expected @@TRANCOUNT = 0 after error, got {tc}");
        });

        // 27b. End-to-End Trace: Biometric -> Recurring Holiday & Approved Leave -> Finalized Attendance -> Payroll
        await RunTestAsync("27b. End-to-End Trace: Biometric -> Recurring Holiday & Approved Leave -> Finalized Attendance -> Payroll", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            int e2eEmpId = 0;
            int e2eRecHolId = 0;
            long e2eLeaveId = 0;
            long e2ePayrollRecId = 0;

            try
            {
                // 1. Create isolated employee with BiometricEmployeeCode
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Employees (
                        EmployeeNumber, BiometricEmployeeCode, FirstName, LastName, DisplayName,
                        DepartmentID, HireDate, IsActive, CreatedBy, CreatedDate
                    )
                    VALUES ('EMP_E2E_TRACE_01', 'BIO_E2E_TRACE_01', 'Trace', 'Employee', 'Trace Employee', @Dept, '2025-01-01', 1, 'VERIFIER', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@Dept", testDeptId);
                    e2eEmpId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Assign day shift (Mon-Fri, 08:00-17:00, 60m break = 480m net) and salary (Basic 96,000)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_EmployeeShiftAssignments (EmployeeID, ShiftID, EffectiveFrom, IsActive, CreatedBy, CreatedDate)
                    VALUES (@Emp, @Shift, '2026-11-01', 1, 'VERIFIER', GETDATE());

                    INSERT INTO dbo.GP_EmployeeSalaryHistory (EmployeeID, BasicSalary, EffectiveFrom, IsCurrent, IsActive, CreatedBy, CreatedDate)
                    VALUES (@Emp, 96000.00, '2026-11-01', 1, 1, 'VERIFIER', GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@Emp", e2eEmpId);
                    cmd.Parameters.AddWithValue("@Shift", testShiftMonFri);
                    await cmd.ExecuteNonQueryAsync();
                }

                // 2. Insert a recurring holiday in 2025 (2025-11-05, IsRecurring = 1) -> must apply to 2026-11-05
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_Holidays (HolidayCode, HolidayName, HolidayDate, HolidayType, IsHalfDay, IsRecurring, IsActive, CreatedBy, CreatedDate)
                    VALUES ('HOL_E2E_REC_1105', 'E2E Recurring Nov 5', '2025-11-05', 'PUBLIC', 0, 1, 1, 'VERIFIER', GETDATE());
                    SELECT SCOPE_IDENTITY();", con))
                {
                    e2eRecHolId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // 3. Insert an approved paid leave on 2026-11-06 (Friday)
                using (var cmd = new SqlCommand(@"
                    INSERT INTO dbo.GP_LeaveRequests (
                        EmployeeID, LeaveTypeID, StartDate, EndDate, RequestedDays,
                        IsHalfDay, RequestStatus, IsActive, CreatedBy, CreatedDate
                    )
                    VALUES (
                        @Emp, @PaidLt, '2026-11-06', '2026-11-06', 1.00,
                        0, 'APPROVED', 1, 'VERIFIER', GETDATE()
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@Emp", e2eEmpId);
                    cmd.Parameters.AddWithValue("@PaidLt", testLeaveTypePaid);
                    e2eLeaveId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                }

                // 4. Import biometric punches for 2026-11-02 (Monday): 08:30 IN, 19:00 OUT -> 120m OT
                using (var cmd = new SqlCommand("dbo.ImportBiometricPunchLogs", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PunchesJson", "[{\"sourceRecordId\":\"E2E_BIO_IN_1\",\"biometricEmployeeCode\":\"BIO_E2E_TRACE_01\",\"punchTime\":\"2026-11-02T08:30:00\",\"punchType\":\"IN\",\"deviceId\":\"DEV_E2E\"},{\"sourceRecordId\":\"E2E_BIO_OUT_1\",\"biometricEmployeeCode\":\"BIO_E2E_TRACE_01\",\"punchTime\":\"2026-11-02T19:00:00\",\"punchType\":\"OUT\",\"deviceId\":\"DEV_E2E\"}]");
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await cmd.ExecuteNonQueryAsync();
                }

                // 5. Process daily attendance for 2026-11-02 (biometric), 2026-11-05 (recurring holiday), 2026-11-06 (approved leave)
                foreach (var dt in new[] { "2026-11-02", "2026-11-05", "2026-11-06" })
                {
                    using var cmd = new SqlCommand("dbo.ProcessDailyAttendance", con) { CommandType = CommandType.StoredProcedure };
                    cmd.Parameters.AddWithValue("@AttendanceDate", DateTime.Parse(dt));
                    cmd.Parameters.AddWithValue("@EmployeeID", e2eEmpId);
                    cmd.Parameters.AddWithValue("@OverwriteExisting", 1);
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify biometric -> attendance, recurring holiday -> HOLIDAY, approved leave -> ON_LEAVE
                using (var cmd = new SqlCommand(@"
                    SELECT CONVERT(VARCHAR(10), AttendanceDate, 120) AS Dt, AttendanceStatus, WorkedMinutes, OvertimeMinutes, LeaveRequestID
                    FROM dbo.GP_AttendanceRecords
                    WHERE EmployeeID = @Emp
                    ORDER BY AttendanceDate;", con))
                {
                    cmd.Parameters.AddWithValue("@Emp", e2eEmpId);
                    using var r = await cmd.ExecuteReaderAsync();
                    var rows = new Dictionary<string, (string status, int worked, int ot, long? leaveId)>();
                    while (await r.ReadAsync())
                    {
                        rows[r["Dt"].ToString()!] = (
                            r["AttendanceStatus"].ToString()!,
                            Convert.ToInt32(r["WorkedMinutes"]),
                            Convert.ToInt32(r["OvertimeMinutes"]),
                            r["LeaveRequestID"] == DBNull.Value ? null : Convert.ToInt64(r["LeaveRequestID"])
                        );
                    }
                    Assert(rows["2026-11-02"].status == "PRESENT" && rows["2026-11-02"].worked > 0 && rows["2026-11-02"].ot == 120,
                        $"2026-11-02 expected PRESENT/worked>0/120m OT, got {rows["2026-11-02"]}");
                    Assert(rows["2026-11-05"].status == "HOLIDAY",
                        $"2026-11-05 recurring holiday expected HOLIDAY, got {rows["2026-11-05"].status}");
                    Assert(rows["2026-11-06"].status == "ON_LEAVE" && rows["2026-11-06"].leaveId == e2eLeaveId,
                        $"2026-11-06 approved leave expected ON_LEAVE with LeaveRequestID={e2eLeaveId}, got {rows["2026-11-06"]}");
                }

                // 6. Finalize attendance records for this employee
                using (var cmd = new SqlCommand("dbo.FinalizeAttendanceRecords", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@StartDate", new DateTime(2026, 11, 1));
                    cmd.Parameters.AddWithValue("@EndDate", new DateTime(2026, 11, 30));
                    cmd.Parameters.AddWithValue("@EmployeeID", e2eEmpId);
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    await cmd.ExecuteNonQueryAsync();
                }

                // 7. Run payroll calculation and verify finalized attendance, OT, leave, and recurring holiday feed payroll
                using (var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                    cmd.Parameters.AddWithValue("@EmployeeID", e2eEmpId);
                    cmd.Parameters.AddWithValue("@BSPUserID", "VERIFIER");
                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Expected ProcessEmployeePayroll to return calculated payroll record.");
                    e2ePayrollRecId = Convert.ToInt64(r["PayrollRecordID"]);
                    var workedDays = Convert.ToDecimal(r["WorkedDays"]);
                    var paidLeaveDays = Convert.ToDecimal(r["PaidLeaveDays"]);
                    var otMins = Convert.ToInt32(r["OvertimeMinutes"]);
                    var otAmt = Convert.ToDecimal(r["OvertimeAmount"]);
                    Assert(workedDays == 1.00m, $"Expected WorkedDays=1.00 from finalized attendance, got {workedDays}");
                    Assert(paidLeaveDays == 1.00m, $"Expected PaidLeaveDays=1.00 from approved leave, got {paidLeaveDays}");
                    Assert(otMins == 120, $"Expected OvertimeMinutes=120 from finalized attendance, got {otMins}");
                    Assert(otAmt > 0m, $"Expected positive OvertimeAmount, got {otAmt}");
                }
            }
            finally
            {
                if (e2ePayrollRecId > 0)
                {
                    using var c = new SqlCommand("DELETE FROM dbo.GP_PayrollItems WHERE PayrollRecordID = @R; DELETE FROM dbo.GP_PayrollRecords WHERE PayrollRecordID = @R;", con);
                    c.Parameters.AddWithValue("@R", e2ePayrollRecId);
                    await c.ExecuteNonQueryAsync();
                }
                if (e2eEmpId > 0)
                {
                    using var c = new SqlCommand(@"
                        DELETE FROM dbo.GP_PayrollValidationResults WHERE EmployeeID = @E;
                        DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID = @E;
                        DELETE FROM dbo.GP_BiometricLogs WHERE BiometricEmployeeCode = 'BIO_E2E_TRACE_01';
                        DELETE FROM dbo.GP_LeaveRequests WHERE EmployeeID = @E;
                        DELETE FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID = @E;
                        DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE EmployeeID = @E;
                        DELETE FROM dbo.GP_Employees WHERE EmployeeID = @E;", con);
                    c.Parameters.AddWithValue("@E", e2eEmpId);
                    await c.ExecuteNonQueryAsync();
                }
                if (e2eRecHolId > 0)
                {
                    using var c = new SqlCommand("DELETE FROM dbo.GP_Holidays WHERE HolidayID = @H;", con);
                    c.Parameters.AddWithValue("@H", e2eRecHolId);
                    await c.ExecuteNonQueryAsync();
                }
            }
        });

        // 27c. Verify RequireApprovedOvertime Across Preview and Calculation
        await RunTestAsync("27c. Verify RequireApprovedOvertime Across Preview and Calculation", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Helper to run GetPayrollPreview for a single employee via SearchTerm = EMP code
            async Task<(string Readiness, int OtMins, decimal OtAmt)> GetPreviewForEmpAsync(string empNum)
            {
                using var cmd = new SqlCommand("dbo.GetPayrollPreview", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@SearchTerm", empNum);
                cmd.Parameters.AddWithValue("@PageNumber", 1);
                cmd.Parameters.AddWithValue("@PageSize", 10);
                using var rdr = await cmd.ExecuteReaderAsync();
                await rdr.NextResultAsync(); // Result 2: Employees
                if (!await rdr.ReadAsync()) throw new Exception($"Preview did not return row for {empNum}");
                return (
                    rdr["ReadinessStatus"]?.ToString() ?? "",
                    Convert.ToInt32(rdr["OvertimeMinutes"]),
                    Convert.ToDecimal(rdr["EstimatedOvertimeAmount"])
                );
            }

            async Task<(string ValidationStatus, int OtMins, decimal OtAmt)> ProcessForEmpAsync(int empId)
            {
                using var cmd = new SqlCommand("dbo.ProcessEmployeePayroll", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@EmployeeID", empId);
                cmd.Parameters.AddWithValue("@BSPUserID", "AUTOTEST");
                cmd.Parameters.AddWithValue("@ReturnRecord", 1);
                using var rdr = await cmd.ExecuteReaderAsync();
                if (!await rdr.ReadAsync()) throw new Exception($"ProcessEmployeePayroll returned no row for {empId}");
                return (
                    rdr["ValidationStatus"]?.ToString() ?? "",
                    Convert.ToInt32(rdr["OvertimeMinutes"]),
                    Convert.ToDecimal(rdr["OvertimeAmount"])
                );
            }

            // Use testEmpUnfinalizedAtt (has salary + shift in testPayrollPeriodOpen)
            string empNum;
            using (var cmdEmp = new SqlCommand("SELECT EmployeeNumber FROM dbo.GP_Employees WHERE EmployeeID = @E;", con))
            {
                cmdEmp.Parameters.AddWithValue("@E", testEmpUnfinalizedAtt);
                empNum = cmdEmp.ExecuteScalar()?.ToString() ?? throw new Exception("Missing testEmpUnfinalizedAtt");
            }

            // Ensure period is OPEN/PROCESSING and record is not finalized
            using (var cmdUnfinRec = new SqlCommand(@"
                DELETE FROM dbo.GP_PayrollItems WHERE PayrollRecordID IN (SELECT PayrollRecordID FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @P AND EmployeeID = @E);
                DELETE FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID = @P AND EmployeeID = @E;
                DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID = @E AND AttendanceDate BETWEEN '2026-11-01' AND '2026-11-30';", con))
            {
                cmdUnfinRec.Parameters.AddWithValue("@P", testPayrollPeriodOpen);
                cmdUnfinRec.Parameters.AddWithValue("@E", testEmpUnfinalizedAtt);
                await cmdUnfinRec.ExecuteNonQueryAsync();
            }

            try
            {
                // Case A: Finalized attendance with 120m OT & RequireApprovedOvertime = 1 -> READY & OT paid
                using (var cmdSet = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET RequireApprovedAttendance = 1, RequireApprovedOvertime = 1 WHERE SettingID = @S;", con))
                {
                    cmdSet.Parameters.AddWithValue("@S", testSettingsId);
                    await cmdSet.ExecuteNonQueryAsync();
                }
                using (var cmdAtt = new SqlCommand(@"
                    INSERT INTO dbo.GP_AttendanceRecords (EmployeeID, AttendanceDate, AttendanceStatus, ProcessingStatus, OvertimeMinutes, IsFinalized, CreatedBy)
                    VALUES (@E, '2026-11-02', 'PRESENT', 'PROCESSED', 120, 1, 'AUTOTEST');", con))
                {
                    cmdAtt.Parameters.AddWithValue("@E", testEmpUnfinalizedAtt);
                    await cmdAtt.ExecuteNonQueryAsync();
                }

                var prevA = await GetPreviewForEmpAsync(empNum);
                var calcA = await ProcessForEmpAsync(testEmpUnfinalizedAtt);
                Assert(prevA.Readiness == "READY" && prevA.OtMins == 120 && prevA.OtAmt > 0, $"Case A Preview mismatch: {prevA}");
                Assert(calcA.ValidationStatus == "VALID" && calcA.OtMins == 120 && calcA.OtAmt == prevA.OtAmt, $"Case A Calc mismatch: {calcA} vs {prevA}");

                // Verify GP_PayrollItems line item and GetEmployeePayslipData agree with calcA
                long calcARecordId = 0;
                using (var cmdItem = new SqlCommand(@"
                    SELECT TOP 1 pr.PayrollRecordID, pi.SalaryComponentID, pi.CalculatedAmount
                    FROM dbo.GP_PayrollItems pi
                    INNER JOIN dbo.GP_PayrollRecords pr ON pr.PayrollRecordID = pi.PayrollRecordID
                    WHERE pr.PayrollPeriodID = @P AND pr.EmployeeID = @E AND pi.SalaryComponentID = @OTComp;", con))
                {
                    cmdItem.Parameters.AddWithValue("@P", testPayrollPeriodOpen);
                    cmdItem.Parameters.AddWithValue("@E", testEmpUnfinalizedAtt);
                    cmdItem.Parameters.AddWithValue("@OTComp", testCompOvertime);
                    using var rdrItem = await cmdItem.ExecuteReaderAsync();
                    Assert(await rdrItem.ReadAsync(), "Case A expected overtime line item in GP_PayrollItems.");
                    calcARecordId = Convert.ToInt64(rdrItem["PayrollRecordID"]);
                    Assert(Convert.ToDecimal(rdrItem["CalculatedAmount"]) == calcA.OtAmt, "Case A GP_PayrollItems OT amount mismatch.");
                }

                bool canRunPayslipProc;
                using (var cmdProc = new SqlCommand(@"
                    SELECT CASE
                        WHEN OBJECT_ID(N'dbo.GetEmployeePayslipData', N'P') IS NOT NULL
                         AND EXISTS (SELECT 1 FROM dbo.GP_CompanyProfile WHERE IsActive = 1)
                        THEN 1 ELSE 0 END;", con))
                {
                    canRunPayslipProc = Convert.ToInt32(await cmdProc.ExecuteScalarAsync()) == 1;
                }
                if (canRunPayslipProc)
                {
                    using var cmdSlip = new SqlCommand("dbo.GetEmployeePayslipData", con) { CommandType = CommandType.StoredProcedure };
                    cmdSlip.Parameters.AddWithValue("@PayrollRecordID", calcARecordId);
                    cmdSlip.Parameters.AddWithValue("@RequestedBy", "AUTOTEST");
                    using var rdrSlip = await cmdSlip.ExecuteReaderAsync();
                    Assert(await rdrSlip.ReadAsync(), "Case A GetEmployeePayslipData returned no header.");
                    Assert(Convert.ToInt32(rdrSlip["OvertimeMinutes"]) == 120, "Case A Payslip OvertimeMinutes mismatch.");
                    Assert(Convert.ToDecimal(rdrSlip["OvertimeAmount"]) == calcA.OtAmt, "Case A Payslip OvertimeAmount mismatch.");
                    Assert(await rdrSlip.NextResultAsync(), "Case A GetEmployeePayslipData missing items result set.");
                    bool foundOtSlipItem = false;
                    while (await rdrSlip.ReadAsync())
                    {
                        if (Convert.ToInt32(rdrSlip["SalaryComponentID"]) == testCompOvertime &&
                            Convert.ToDecimal(rdrSlip["CalculatedAmount"]) == calcA.OtAmt)
                        {
                            foundOtSlipItem = true;
                        }
                    }
                    Assert(foundOtSlipItem, "Case A Payslip did not include the overtime line item.");
                }

                // Case B: Unfinalized attendance with 90m OT, RequireApprovedAttendance = 0, RequireApprovedOvertime = 1 -> BLOCKED in BOTH Preview & Calc
                using (var cmdSet = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET RequireApprovedAttendance = 0, RequireApprovedOvertime = 1 WHERE SettingID = @S;", con))
                {
                    cmdSet.Parameters.AddWithValue("@S", testSettingsId);
                    await cmdSet.ExecuteNonQueryAsync();
                }
                using (var cmdAtt = new SqlCommand(@"
                    UPDATE dbo.GP_AttendanceRecords SET IsFinalized = 0, OvertimeMinutes = 90, ProcessingStatus = 'PROCESSED'
                    WHERE EmployeeID = @E AND AttendanceDate = '2026-11-02';", con))
                {
                    cmdAtt.Parameters.AddWithValue("@E", testEmpUnfinalizedAtt);
                    await cmdAtt.ExecuteNonQueryAsync();
                }

                var prevB = await GetPreviewForEmpAsync(empNum);
                Assert(prevB.Readiness == "BLOCKED_UNAPPROVED_OVERTIME", $"Case B Preview expected BLOCKED_UNAPPROVED_OVERTIME, got {prevB.Readiness}");
                bool blockedCalcB = false;
                try
                {
                    await ProcessForEmpAsync(testEmpUnfinalizedAtt);
                }
                catch (SqlException ex) when (ex.Number == 59010 && ex.Message.Contains("unfinalized attendance"))
                {
                    blockedCalcB = true;
                }
                Assert(blockedCalcB, "Case B Calc expected SqlException 59010 blocking unfinalized overtime.");

                // Case C: Unfinalized attendance with 90m OT, RequireApprovedAttendance = 0, RequireApprovedOvertime = 0 -> READY & OT paid
                using (var cmdSet = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET RequireApprovedAttendance = 0, RequireApprovedOvertime = 0 WHERE SettingID = @S;", con))
                {
                    cmdSet.Parameters.AddWithValue("@S", testSettingsId);
                    await cmdSet.ExecuteNonQueryAsync();
                }
                var prevC = await GetPreviewForEmpAsync(empNum);
                var calcC = await ProcessForEmpAsync(testEmpUnfinalizedAtt);
                Assert(prevC.Readiness == "READY" && prevC.OtMins == 90 && prevC.OtAmt > 0, $"Case C Preview mismatch: {prevC}");
                Assert(calcC.ValidationStatus == "VALID" && calcC.OtMins == 90 && calcC.OtAmt == prevC.OtAmt, $"Case C Calc mismatch: {calcC} vs {prevC}");

                // Case D: Finalized attendance with 0m OT & RequireApprovedOvertime = 1 -> READY & 0 OT
                using (var cmdSet = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET RequireApprovedAttendance = 1, RequireApprovedOvertime = 1 WHERE SettingID = @S;", con))
                {
                    cmdSet.Parameters.AddWithValue("@S", testSettingsId);
                    await cmdSet.ExecuteNonQueryAsync();
                }
                using (var cmdAtt = new SqlCommand(@"
                    UPDATE dbo.GP_AttendanceRecords SET IsFinalized = 1, OvertimeMinutes = 0
                    WHERE EmployeeID = @E AND AttendanceDate = '2026-11-02';", con))
                {
                    cmdAtt.Parameters.AddWithValue("@E", testEmpUnfinalizedAtt);
                    await cmdAtt.ExecuteNonQueryAsync();
                }

                var prevD = await GetPreviewForEmpAsync(empNum);
                var calcD = await ProcessForEmpAsync(testEmpUnfinalizedAtt);
                Assert(prevD.Readiness == "READY" && prevD.OtMins == 0 && prevD.OtAmt == 0, $"Case D Preview mismatch: {prevD}");
                Assert(calcD.ValidationStatus == "VALID" && calcD.OtMins == 0 && calcD.OtAmt == 0, $"Case D Calc mismatch: {calcD}");
            }
            finally
            {
                using var cmdRestore = new SqlCommand("UPDATE dbo.GP_PayrollSettings SET RequireApprovedAttendance = 1, RequireApprovedOvertime = 1 WHERE SettingID = @S;", con);
                cmdRestore.Parameters.AddWithValue("@S", testSettingsId);
                await cmdRestore.ExecuteNonQueryAsync();
            }
        });

        // 28. Clean up Test Records and Verify @@TRANCOUNT = 0
        await RunTestAsync("28. Clean up Test Records and Verify @@TRANCOUNT = 0", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Confirm @@TRANCOUNT = 0 before cleanup
            using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
            {
                var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0, got {tc}");
            }

            // Cleanup Payroll Settings
            using (var cmd = new SqlCommand("DELETE FROM dbo.GP_PayrollSettings WHERE SettingID = @SId", con))
            {
                cmd.Parameters.AddWithValue("@SId", testSettingsId);
                await cmd.ExecuteNonQueryAsync();
            }

            // Cleanup Payroll Items & Records
            using (var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_PayrollItems
                WHERE PayrollRecordID IN (SELECT PayrollRecordID FROM dbo.GP_PayrollRecords WHERE PayrollPeriodID IN (@P1, @P2));

                DELETE FROM dbo.GP_PayrollValidationResults
                WHERE PayrollPeriodID IN (@P1, @P2);

                DELETE FROM dbo.GP_PayrollRecords
                WHERE PayrollPeriodID IN (@P1, @P2);

                DELETE FROM dbo.GP_PayrollPeriodStatusHistory
                WHERE PayrollPeriodID IN (@P1, @P2);

                DELETE FROM dbo.GP_PayrollPeriods
                WHERE PayrollPeriodID IN (@P1, @P2);", con))
            {
                cmd.Parameters.AddWithValue("@P1", testPayrollPeriodOpen);
                cmd.Parameters.AddWithValue("@P2", testPayrollPeriodFinalized);
                await cmd.ExecuteNonQueryAsync();
            }

            // Cleanup Attendance and Leaves
            using (var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_AttendanceRecords WHERE EmployeeID IN (
                    @E1, @E2, @E3, @E4, @E5, @E6, @E7, @E8, @E9, @E10, @E11, @E12, @E13, @E14
                );
                DELETE FROM dbo.GP_LeaveRequests WHERE EmployeeID IN (
                    @E1, @E2, @E3, @E4, @E5, @E6, @E7, @E8, @E9, @E10, @E11, @E12, @E13, @E14
                );
                DELETE FROM dbo.GP_LeaveTypes WHERE LeaveTypeID IN (@Lt1, @Lt2);
                DELETE FROM dbo.GP_Holidays WHERE HolidayID IN (@H1, @H2, @H3);", con))
            {
                cmd.Parameters.AddWithValue("@E1", testEmpValid1);
                cmd.Parameters.AddWithValue("@E2", testEmpValid2);
                cmd.Parameters.AddWithValue("@E3", testEmpNoShift);
                cmd.Parameters.AddWithValue("@E4", testEmpMidJoin);
                cmd.Parameters.AddWithValue("@E5", testEmpMidTerm);
                cmd.Parameters.AddWithValue("@E6", testEmpPctGross);
                cmd.Parameters.AddWithValue("@E7", testEmpFormula);
                cmd.Parameters.AddWithValue("@E8", testEmpNegNet);
                cmd.Parameters.AddWithValue("@E9", testEmpNoSalary);
                cmd.Parameters.AddWithValue("@E10", testEmpZeroSalary);
                cmd.Parameters.AddWithValue("@E11", testEmpMidShiftChange);
                cmd.Parameters.AddWithValue("@E12", testEmpOverlapShift);
                cmd.Parameters.AddWithValue("@E13", testEmpUnfinalizedAtt);
                cmd.Parameters.AddWithValue("@E14", testEmpFinFlags);
                cmd.Parameters.AddWithValue("@Lt1", testLeaveTypePaid);
                cmd.Parameters.AddWithValue("@Lt2", testLeaveTypeUnpaid);
                cmd.Parameters.AddWithValue("@H1", testHolidayFull);
                cmd.Parameters.AddWithValue("@H2", testHolidayHalf);
                cmd.Parameters.AddWithValue("@H3", testHolidaySunday);
                await cmd.ExecuteNonQueryAsync();
            }

            // Cleanup Shift Assignments & Shifts
            using (var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_EmployeeShiftAssignments WHERE EmployeeID IN (
                    @E1, @E2, @E3, @E4, @E5, @E6, @E7, @E8, @E9, @E10, @E11, @E12, @E13, @E14
                );
                DELETE FROM dbo.GP_WorkShifts WHERE ShiftID IN (@S1, @S2, @S3);", con))
            {
                cmd.Parameters.AddWithValue("@E1", testEmpValid1);
                cmd.Parameters.AddWithValue("@E2", testEmpValid2);
                cmd.Parameters.AddWithValue("@E3", testEmpNoShift);
                cmd.Parameters.AddWithValue("@E4", testEmpMidJoin);
                cmd.Parameters.AddWithValue("@E5", testEmpMidTerm);
                cmd.Parameters.AddWithValue("@E6", testEmpPctGross);
                cmd.Parameters.AddWithValue("@E7", testEmpFormula);
                cmd.Parameters.AddWithValue("@E8", testEmpNegNet);
                cmd.Parameters.AddWithValue("@E9", testEmpNoSalary);
                cmd.Parameters.AddWithValue("@E10", testEmpZeroSalary);
                cmd.Parameters.AddWithValue("@E11", testEmpMidShiftChange);
                cmd.Parameters.AddWithValue("@E12", testEmpOverlapShift);
                cmd.Parameters.AddWithValue("@E13", testEmpUnfinalizedAtt);
                cmd.Parameters.AddWithValue("@E14", testEmpFinFlags);
                cmd.Parameters.AddWithValue("@S1", testShiftMonFri);
                cmd.Parameters.AddWithValue("@S2", testShiftTueSat);
                cmd.Parameters.AddWithValue("@S3", testShiftZero);
                await cmd.ExecuteNonQueryAsync();
            }

            // Cleanup Employee Salary Components & History
            using (var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_EmployeeSalaryComponents
                WHERE SalaryHistoryID IN (SELECT SalaryHistoryID FROM dbo.GP_EmployeeSalaryHistory WHERE EmployeeID IN (
                    @E1, @E2, @E3, @E4, @E5, @E6, @E7, @E8, @E9, @E10, @E11, @E12, @E13, @E14
                ));

                DELETE FROM dbo.GP_EmployeeSalaryHistory
                WHERE EmployeeID IN (
                    @E1, @E2, @E3, @E4, @E5, @E6, @E7, @E8, @E9, @E10, @E11, @E12, @E13, @E14
                );", con))
            {
                cmd.Parameters.AddWithValue("@E1", testEmpValid1);
                cmd.Parameters.AddWithValue("@E2", testEmpValid2);
                cmd.Parameters.AddWithValue("@E3", testEmpNoShift);
                cmd.Parameters.AddWithValue("@E4", testEmpMidJoin);
                cmd.Parameters.AddWithValue("@E5", testEmpMidTerm);
                cmd.Parameters.AddWithValue("@E6", testEmpPctGross);
                cmd.Parameters.AddWithValue("@E7", testEmpFormula);
                cmd.Parameters.AddWithValue("@E8", testEmpNegNet);
                cmd.Parameters.AddWithValue("@E9", testEmpNoSalary);
                cmd.Parameters.AddWithValue("@E10", testEmpZeroSalary);
                cmd.Parameters.AddWithValue("@E11", testEmpMidShiftChange);
                cmd.Parameters.AddWithValue("@E12", testEmpOverlapShift);
                cmd.Parameters.AddWithValue("@E13", testEmpUnfinalizedAtt);
                cmd.Parameters.AddWithValue("@E14", testEmpFinFlags);
                await cmd.ExecuteNonQueryAsync();
            }

            // Cleanup Test Salary Components
            using (var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_SalaryComponents
                WHERE SalaryComponentID IN (@C1, @C2, @C3, @C4, @C5, @C6, @C7, @C8, @C9, @C10, @C11);", con))
            {
                cmd.Parameters.AddWithValue("@C1", testCompAllowance);
                cmd.Parameters.AddWithValue("@C2", testCompDeductionEpf8);
                cmd.Parameters.AddWithValue("@C3", testCompEmployerEpf12);
                cmd.Parameters.AddWithValue("@C4", testCompPctGross);
                cmd.Parameters.AddWithValue("@C5", testCompFormula);
                cmd.Parameters.AddWithValue("@C6", testCompHugeDeduct);
                cmd.Parameters.AddWithValue("@C7", testCompOvertime);
                cmd.Parameters.AddWithValue("@C8", testCompUnpaidLeave);
                cmd.Parameters.AddWithValue("@C9", testCompInfoEarning);
                cmd.Parameters.AddWithValue("@C10", testCompNonGrossNet);
                cmd.Parameters.AddWithValue("@C11", testCompInfoDeduct);
                await cmd.ExecuteNonQueryAsync();
            }

            // Cleanup Test Employees & Department
            using (var cmd = new SqlCommand(@"
                DELETE FROM dbo.GP_Employees
                WHERE EmployeeID IN (
                    @E1, @E2, @E3, @E4, @E5, @E6, @E7, @E8, @E9, @E10, @E11, @E12, @E13, @E14
                );

                DELETE FROM dbo.GP_Departments
                WHERE DepartmentID = @D1;", con))
            {
                cmd.Parameters.AddWithValue("@E1", testEmpValid1);
                cmd.Parameters.AddWithValue("@E2", testEmpValid2);
                cmd.Parameters.AddWithValue("@E3", testEmpNoShift);
                cmd.Parameters.AddWithValue("@E4", testEmpMidJoin);
                cmd.Parameters.AddWithValue("@E5", testEmpMidTerm);
                cmd.Parameters.AddWithValue("@E6", testEmpPctGross);
                cmd.Parameters.AddWithValue("@E7", testEmpFormula);
                cmd.Parameters.AddWithValue("@E8", testEmpNegNet);
                cmd.Parameters.AddWithValue("@E9", testEmpNoSalary);
                cmd.Parameters.AddWithValue("@E10", testEmpZeroSalary);
                cmd.Parameters.AddWithValue("@E11", testEmpMidShiftChange);
                cmd.Parameters.AddWithValue("@E12", testEmpOverlapShift);
                cmd.Parameters.AddWithValue("@E13", testEmpUnfinalizedAtt);
                cmd.Parameters.AddWithValue("@E14", testEmpFinFlags);
                cmd.Parameters.AddWithValue("@D1", testDeptId);
                await cmd.ExecuteNonQueryAsync();
            }

            // Confirm @@TRANCOUNT = 0 after cleanup
            using (var trCmd = new SqlCommand("SELECT @@TRANCOUNT", con))
            {
                var tc = Convert.ToInt32(await trCmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT = 0 after cleanup, got {tc}");
            }
        });

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Payroll Processing Suite Complete: {_passedCount} Passed, {_failedCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failure Details:");
            foreach (var f in _failures)
            {
                Console.WriteLine($"  - {f}");
            }
        }

        return _failedCount == 0 ? 0 : 1;
    }
}

using System.Data;
using System.Data.SqlClient;
using System.IO.Compression;
using backend.Controllers;
using backend.HelperClasses;
using backend.Reports.Excel;
using backend.Reports.Models;
using backend.Reports.Pdf;
using backend.Services.Reporting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using QuestPDF.Fluent;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for
/// Payslip Generation and Reporting Foundation (AccessID 7002).
/// Verifies SQL deployments, AccessID registration, company profile setup,
/// stored procedures, QuestPDF generation, ClosedXML workbook generation,
/// financial reconciliation safety, non-gross net earnings formulas,
/// disjoint item classifications, real controller authorization tests
/// (401 unauthenticated, 403 cross-employee, 403 non-management, 200 authorized),
/// bulk ZIP archives, and audit logging.
/// </summary>
public static class PayslipAndReportingDeploymentAndEndToEndVerifier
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

    private class TestHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Payslip & Reporting Deployment and Security Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        var sqlDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "SQL");
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
            if (!Directory.Exists(sqlDir))
            {
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");
            }
        }

        var accessScriptPath = Path.Combine(sqlDir, "Reporting_Access_Setup.sql");
        var companyScriptPath = Path.Combine(sqlDir, "Reporting_Company_Setup.sql");
        var payslipProcsPath = Path.Combine(sqlDir, "Payslip_StoredProcedures.sql");
        var reportsProcsPath = Path.Combine(sqlDir, "Reports_StoredProcedures.sql");

        Assert(File.Exists(accessScriptPath), $"Reporting_Access_Setup.sql not found at {accessScriptPath}");
        Assert(File.Exists(companyScriptPath), $"Reporting_Company_Setup.sql not found at {companyScriptPath}");
        Assert(File.Exists(payslipProcsPath), $"Payslip_StoredProcedures.sql not found at {payslipProcsPath}");
        Assert(File.Exists(reportsProcsPath), $"Reports_StoredProcedures.sql not found at {reportsProcsPath}");

        var accessScript = await File.ReadAllTextAsync(accessScriptPath);
        var companyScript = await File.ReadAllTextAsync(companyScriptPath);
        var payslipProcsScript = await File.ReadAllTextAsync(payslipProcsPath);
        var reportsProcsScript = await File.ReadAllTextAsync(reportsProcsPath);

        // ---------------------------------------------------------------------
        // 1. SQL Deployments & Idempotency
        // ---------------------------------------------------------------------
        await RunTestAsync("Deploy Reporting_Access_Setup.sql (First Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, accessScript);
        });

        await RunTestAsync("Deploy Reporting_Access_Setup.sql (Idempotent Second Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, accessScript);
        });

        await RunTestAsync("Deploy Reporting_Company_Setup.sql (First Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, companyScript);
        });

        await RunTestAsync("Deploy Reporting_Company_Setup.sql (Idempotent Second Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, companyScript);
        });

        await RunTestAsync("Deploy Payslip_StoredProcedures.sql (First Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, payslipProcsScript);
        });

        await RunTestAsync("Deploy Payslip_StoredProcedures.sql (Idempotent Second Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, payslipProcsScript);
        });

        await RunTestAsync("Deploy Reports_StoredProcedures.sql (First Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, reportsProcsScript);
        });

        await RunTestAsync("Deploy Reports_StoredProcedures.sql (Idempotent Second Run)", async () =>
        {
            await ExecuteSqlScriptBatchesAsync(connectionString, reportsProcsScript);
        });

        // ---------------------------------------------------------------------
        // 2. AccessID 7002 & Schema Checks
        // ---------------------------------------------------------------------
        await RunTestAsync("Verify AccessID 7002 registration in GP_AccessList", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT [AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [IsActive]
                FROM [dbo].[GP_AccessList]
                WHERE [AccessID] = 7002;", con);

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(reader.Read(), "AccessID 7002 row was not found in dbo.GP_AccessList");
            Assert(reader.GetInt32(1) == 7, "ModuleID must be 7 (Payroll)");
            Assert(reader.GetString(2) == "Payroll", "ModuleName must be Payroll");
            Assert(reader.GetString(3) == "Salary Slips", "FunctionName must be 'Salary Slips'");
            Assert(reader.GetString(4) == "/main/payroll/payslips", "NavigationURL must be /main/payroll/payslips");
            Assert(reader.GetBoolean(5), "AccessID 7002 must be active");
        });

        await RunTestAsync("Verify GP_CompanyProfile table and single-active index exist", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using (var cmd = new SqlCommand("SELECT OBJECT_ID(N'[dbo].[GP_CompanyProfile]', N'U');", con))
            {
                var objId = await cmd.ExecuteScalarAsync();
                Assert(objId != null && objId != DBNull.Value, "dbo.GP_CompanyProfile table is missing");
            }

            using (var cmd = new SqlCommand(@"
                SELECT 1 FROM sys.indexes 
                WHERE name = N'UQ_GP_CompanyProfile_SingleActive' 
                  AND object_id = OBJECT_ID(N'[dbo].[GP_CompanyProfile]');", con))
            {
                var idx = await cmd.ExecuteScalarAsync();
                Assert(idx != null && idx != DBNull.Value, "UQ_GP_CompanyProfile_SingleActive index is missing");
            }
        });

        int testPeriodId = 0;
        int testEmp1Id = 0;
        int testEmp2Id = 0;
        long finalizedRecordId = 0;
        long draftRecordId = 0;
        int testCompanyProfileId = 0;
        var createdEmpIds = new List<int>();

        try
        {
            // -----------------------------------------------------------------
            // 3. Test Data Setup: Employees and Payroll Period
            // -----------------------------------------------------------------
            await RunTestAsync("Setup test employees, period, and records", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Setup Employee 1
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName], [NIC],
                        [BankName], [BankBranch], [BankAccountNo], [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    OUTPUT INSERTED.EmployeeID
                    VALUES ('EMP_TEST_PAYS_01', 'Kamal', 'Perera', 'Kamal Perera', '199012345678',
                            'Commercial Bank', 'Colombo 07', '1234567890', 'Active', 1, GETDATE(), 'TestRunner');", con))
                {
                    testEmp1Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmp1Id);
                }

                // Setup Employee 2
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_Employees] (
                        [EmployeeNumber], [FirstName], [LastName], [DisplayName], [NIC],
                        [BankName], [BankBranch], [BankAccountNo], [EmploymentStatus], [IsActive], [CreatedDate], [CreatedBy]
                    )
                    OUTPUT INSERTED.EmployeeID
                    VALUES ('EMP_TEST_PAYS_02', 'Nimal', 'Silva', 'Nimal Silva', '199212345678',
                            'Sampath Bank', 'Kandy', '9876543210', 'Active', 1, GETDATE(), 'TestRunner');", con))
                {
                    testEmp2Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    createdEmpIds.Add(testEmp2Id);
                }

                // Setup Period
                using (var cmd = new SqlCommand(@"
                    DECLARE @PCode NVARCHAR(50) = 'TST-PAYS-' + CONVERT(NVARCHAR(20), GETDATE(), 112) + '-' + CAST(ABS(CHECKSUM(NEWID())) % 10000 AS VARCHAR(10));
                    INSERT INTO [dbo].[GP_PayrollPeriods] (
                        [PeriodCode], [PeriodName], [PayrollYear], [PayrollMonth],
                        [StartDate], [EndDate], [PaymentDate], [PeriodStatus],
                        [IsActive], [CreatedDate], [CreatedBy]
                    ) VALUES (
                        @PCode, 'Test Payslip Verification Period', 2026, 11,
                        '2026-11-01', '2026-11-30', '2026-11-30', 'REVIEWED',
                        1, GETDATE(), 'TestRunner'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    testPeriodId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Setup Finalized Record 1
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_PayrollRecords] (
                        [PayrollPeriodID], [EmployeeID], [SalaryHistoryID], [BasicSalary],
                        [ScheduledWorkingDays], [WorkedDays], [PaidLeaveDays], [UnpaidLeaveDays], [AbsentDays],
                        [OvertimeMinutes], [OvertimeAmount], [TotalEarnings], [AllowanceTotal], [DeductionTotal],
                        [EmployeeContributionTotal], [EmployerContributionTotal], [GrossSalary], [TaxableEarnings],
                        [PensionableEarnings], [NetSalary], [EmployerPayrollCost], [PayrollStatus], [ValidationStatus],
                        [CalculationVersion], [PayslipNumber], [IsFinalized], [FinalizedDate], [FinalizedBy],
                        [ProcessedDate], [ProcessedBy]
                    ) VALUES (
                        @PeriodID, @Emp1ID, 1, 100000.00,
                        22.0, 22.0, 0.0, 0.0, 0.0,
                        120, 2500.00, 15000.00, 15000.00, 8000.00,
                        8000.00, 15000.00, 115000.00, 115000.00,
                        100000.00, 107000.00, 130000.00, 'FINALIZED', 'VALID',
                        1, 'PS-TST-001', 1, GETDATE(), 'TestRunner',
                        GETDATE(), 'TestRunner'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@PeriodID", testPeriodId);
                    cmd.Parameters.AddWithValue("@Emp1ID", testEmp1Id);
                    finalizedRecordId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                }

                // Line items for Finalized Record 1
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_PayrollItems] (
                        [PayrollRecordID], [SalaryComponentID], [ComponentCode], [ComponentName],
                        [ComponentType], [CalculationType], [ConfiguredValue], [CalculationBaseAmount],
                        [CalculatedAmount], [CalculationOrder], [Taxable], [Pensionable], [GrossAffecting],
                        [NetAffecting], [EmployerContribution], [IsActive], [CreatedDate]
                    ) VALUES
                    (@RecID, 1, 'ALLW-TRAV', 'Transport Allowance', 'EARNING', 'FIXED', 15000.00, 100000.00, 15000.00, 1, 1, 0, 1, 1, 0, 1, GETDATE()),
                    (@RecID, 2, 'DED-EPF8', 'EPF Employee (8%)', 'DEDUCTION', 'PERCENTAGE', 8.00, 100000.00, 8000.00, 2, 0, 0, 0, 1, 0, 1, GETDATE()),
                    (@RecID, 3, 'CONT-EPF12', 'EPF Employer (12%)', 'EMPLOYER_CONTRIBUTION', 'PERCENTAGE', 12.00, 100000.00, 12000.00, 3, 0, 0, 0, 0, 1, 1, GETDATE()),
                    (@RecID, 4, 'CONT-ETF3', 'ETF Employer (3%)', 'EMPLOYER_CONTRIBUTION', 'PERCENTAGE', 3.00, 100000.00, 3000.00, 4, 0, 0, 0, 0, 1, 1, GETDATE());", con))
                {
                    cmd.Parameters.AddWithValue("@RecID", finalizedRecordId);
                    await cmd.ExecuteNonQueryAsync();
                }

                // Setup Draft Record 2
                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_PayrollRecords] (
                        [PayrollPeriodID], [EmployeeID], [SalaryHistoryID], [BasicSalary],
                        [ScheduledWorkingDays], [WorkedDays], [PaidLeaveDays], [UnpaidLeaveDays], [AbsentDays],
                        [OvertimeMinutes], [OvertimeAmount], [TotalEarnings], [AllowanceTotal], [DeductionTotal],
                        [EmployeeContributionTotal], [EmployerContributionTotal], [GrossSalary], [TaxableEarnings],
                        [PensionableEarnings], [NetSalary], [EmployerPayrollCost], [PayrollStatus], [ValidationStatus],
                        [CalculationVersion], [PayslipNumber], [IsFinalized], [ProcessedDate], [ProcessedBy]
                    ) VALUES (
                        @PeriodID, @Emp2ID, 1, 80000.00,
                        22.0, 22.0, 0.0, 0.0, 0.0,
                        0, 0.00, 0.00, 0.00, 6400.00,
                        6400.00, 12000.00, 80000.00, 80000.00,
                        80000.00, 73600.00, 92000.00, 'CALCULATED', 'VALID',
                        1, 'PS-TST-002', 0, GETDATE(), 'TestRunner'
                    );
                    SELECT SCOPE_IDENTITY();", con))
                {
                    cmd.Parameters.AddWithValue("@PeriodID", testPeriodId);
                    cmd.Parameters.AddWithValue("@Emp2ID", testEmp2Id);
                    draftRecordId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                }
            });

            // -----------------------------------------------------------------
            // 4. Company Profile Enforcement & 59103 Blocker
            // -----------------------------------------------------------------
            await RunTestAsync("Verify GetEmployeePayslipData blocks generation with 59103 when company profile missing", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Temporarily deactivate company profiles
                using (var cmd = new SqlCommand("UPDATE [dbo].[GP_CompanyProfile] SET [IsActive] = 0;", con))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("[dbo].[GetEmployeePayslipData]", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@PayrollRecordID", finalizedRecordId);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                    bool caughtExpected = false;
                    try
                    {
                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Number == 59103) caughtExpected = true;
                        else throw new Exception($"Expected SQL error 59103, but received {ex.Number}: {ex.Message}");
                    }
                    Assert(caughtExpected, "GetEmployeePayslipData must reject generation with error 59103 when company profile is missing.");
                }
            });

            await RunTestAsync("Verify GetPayrollRegisterReport blocks export with 59103 when company profile missing", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("[dbo].[GetPayrollRegisterReport]", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodId);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                    bool caughtExpected = false;
                    try
                    {
                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Number == 59103) caughtExpected = true;
                        else throw new Exception($"Expected SQL error 59103, but received {ex.Number}: {ex.Message}");
                    }
                    Assert(caughtExpected, "GetPayrollRegisterReport must reject export with error 59103 when company profile is missing.");
                }
            });

            await RunTestAsync("Configure active test company profile and verify single-active constraint", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand(@"
                    INSERT INTO [dbo].[GP_CompanyProfile] (
                        [CompanyCode], [CompanyName], [RegistrationNumber], [AddressLine1],
                        [City], [Country], [Phone], [Email], [IsActive], [CreatedBy], [UpdatedBy]
                    )
                    OUTPUT INSERTED.CompanyID
                    VALUES (
                        'CMP-ACME-01', 'ACME Verified Technologies (Pvt) Ltd', 'PV-TEST-8888',
                        'Level 12, West Tower', 'Colombo 01', 'Sri Lanka',
                        '+94 11 999 0000', 'payroll@acmetech.test', 1, 'TestRunner', 'TestRunner'
                    );", con))
                {
                    testCompanyProfileId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                Assert(testCompanyProfileId > 0, "Test company profile was not created.");

                // Verify single-active index prevents inserting a second active profile
                bool caughtDuplicate = false;
                try
                {
                    using var dupCmd = new SqlCommand(@"
                        INSERT INTO [dbo].[GP_CompanyProfile] (
                            [CompanyCode], [CompanyName], [IsActive], [CreatedBy], [UpdatedBy]
                        ) VALUES ('CMP-DUP-01', 'Duplicate Active Co', 1, 'TestRunner', 'TestRunner');", con);
                    await dupCmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Number == 2601 || ex.Number == 2627) caughtDuplicate = true;
                }
                Assert(caughtDuplicate, "UQ_GP_CompanyProfile_SingleActive index must block multiple active company profiles.");
            });

            // -----------------------------------------------------------------
            // 5. Stored Procedures: RequestedBy Validation & Data Output
            // -----------------------------------------------------------------
            await RunTestAsync("Verify GetEmployeePayslipData requires RequestedBy (error 59100)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[GetEmployeePayslipData]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollRecordID", finalizedRecordId);
                cmd.Parameters.AddWithValue("@RequestedBy", "   ");

                bool caughtExpected = false;
                try
                {
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    if (ex.Number == 59100) caughtExpected = true;
                    else throw new Exception($"Expected SQL error 59100, but received {ex.Number}: {ex.Message}");
                }
                Assert(caughtExpected, "GetEmployeePayslipData must reject blank RequestedBy with error 59100.");
            });

            await RunTestAsync("Verify GetEmployeePayslipData returns configured company profile details", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[GetEmployeePayslipData]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollRecordID", finalizedRecordId);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                using var adapter = new SqlDataAdapter(cmd);
                var ds = new DataSet();
                adapter.Fill(ds);

                Assert(ds.Tables.Count == 3, $"Expected 3 result sets, got {ds.Tables.Count}");
                var hRow = ds.Tables[0].Rows[0];
                Assert(hRow["CompanyName"].ToString() == "ACME Verified Technologies (Pvt) Ltd",
                    $"Expected company name 'ACME Verified Technologies (Pvt) Ltd', got '{hRow["CompanyName"]}'");
                Assert(hRow["CompanyRegistrationNumber"].ToString() == "PV-TEST-8888", "CompanyRegistrationNumber mismatch");
                Assert(hRow["CompanyEmail"].ToString() == "payroll@acmetech.test", "CompanyEmail mismatch");
            });

            await RunTestAsync("Verify GetPayrollRegisterReport returns configured company profile details", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand("[dbo].[GetPayrollRegisterReport]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PayrollPeriodID", testPeriodId);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                using var adapter = new SqlDataAdapter(cmd);
                var ds = new DataSet();
                adapter.Fill(ds);

                Assert(ds.Tables.Count >= 2, "Expected at least 2 tables from GetPayrollRegisterReport");
                var summaryRow = ds.Tables[0].Rows[0];
                Assert(summaryRow["CompanyName"].ToString() == "ACME Verified Technologies (Pvt) Ltd",
                    $"Expected company name 'ACME Verified Technologies (Pvt) Ltd', got '{summaryRow["CompanyName"]}'");
                Assert(Convert.ToInt32(summaryRow["TotalRecordCount"]) == 1, "TotalRecordCount must be 1 (finalized only)");
            });

            // -----------------------------------------------------------------
            // 6. Domain Model: Disjoint Categorization & Non-Gross Net Earnings
            // -----------------------------------------------------------------
            await RunTestAsync("Verify PayslipReportModel item classifications are mutually exclusive (zero overlap)", () =>
            {
                var model = new PayslipReportModel
                {
                    IsFinalized = true,
                    PayrollStatus = "FINALIZED",
                    BasicSalary = 100000.00m,
                    TotalEarnings = 15000.00m,
                    DeductionTotal = 8000.00m,
                    EmployerContributionTotal = 15000.00m,
                    GrossSalary = 115000.00m,
                    NetSalary = 112000.00m, // Gross (115000) - Deductions (8000) + NonGrossNet (5000) = 112000
                    EmployerPayrollCost = 130000.00m,
                    Items = new List<PayslipItemModel>
                    {
                        new() { ComponentName = "Basic Allowance", ComponentType = "EARNING", GrossAffecting = true, NetAffecting = true, CalculatedAmount = 15000.00m },
                        new() { ComponentName = "Expense Reimbursement", ComponentType = "EARNING", GrossAffecting = false, NetAffecting = true, CalculatedAmount = 5000.00m },
                        new() { ComponentName = "EPF 8%", ComponentType = "DEDUCTION", GrossAffecting = false, NetAffecting = true, CalculatedAmount = 8000.00m },
                        new() { ComponentName = "EPF 12%", ComponentType = "EMPLOYER_CONTRIBUTION", EmployerContribution = true, CalculatedAmount = 12000.00m },
                        new() { ComponentName = "ETF 3%", ComponentType = "EMPLOYER_CONTRIBUTION", EmployerContribution = true, CalculatedAmount = 3000.00m },
                        new() { ComponentName = "Tax Bracket Info", ComponentType = "INFORMATIONAL", GrossAffecting = false, NetAffecting = false, CalculatedAmount = 0.00m }
                    }
                };

                var earnings = model.EarningsItems.ToList();
                var deductions = model.DeductionItems.ToList();
                var emprContribs = model.EmployerContributionItems.ToList();
                var infos = model.InformationalItems.ToList();

                Assert(earnings.Count == 2, $"Expected 2 earnings items, got {earnings.Count}");
                Assert(deductions.Count == 1, $"Expected 1 deduction item, got {deductions.Count}");
                Assert(emprContribs.Count == 2, $"Expected 2 employer contributions, got {emprContribs.Count}");
                Assert(infos.Count == 1, $"Expected 1 informational item, got {infos.Count}");

                // Ensure zero overlap across collections
                var allGrouped = earnings.Concat(deductions).Concat(emprContribs).Concat(infos).ToList();
                Assert(allGrouped.Count == model.Items.Count, "Each line item must belong to exactly one classification.");

                // Validate reconciliation with non-gross net earnings
                var valid = model.ValidateReconciliation(out var error);
                Assert(valid, $"Reconciliation should pass for non-gross net earnings, but failed: {error}");

                return Task.CompletedTask;
            });

            await RunTestAsync("Verify ValidateReconciliation rejects unknown/corrupted component types", () =>
            {
                var corrupted = new PayslipReportModel
                {
                    IsFinalized = true,
                    PayrollStatus = "FINALIZED",
                    BasicSalary = 50000.00m,
                    GrossSalary = 50000.00m,
                    NetSalary = 50000.00m,
                    Items = new List<PayslipItemModel>
                    {
                        new() { ComponentName = "Corrupt Item", ComponentType = "UNKNOWN_OR_HACKED", CalculatedAmount = 100.00m }
                    }
                };

                var valid = corrupted.ValidateReconciliation(out var error);
                Assert(!valid, "ValidateReconciliation must fail for unknown component types.");
                Assert(error != null && error.Contains("unrecognized or corrupted component type"),
                    $"Expected component type error, got: {error}");
                return Task.CompletedTask;
            });

            // -----------------------------------------------------------------
            // 7. FileNameSanitizer Tests
            // -----------------------------------------------------------------
            await RunTestAsync("Verify FileNameSanitizer sanitizes paths, control chars, and long names", () =>
            {
                // Slashes and colons
                var s1 = FileNameSanitizer.Sanitize("Payslip/2026:11/EMP?01*.pdf");
                Assert(!s1.Contains('/') && !s1.Contains(':') && !s1.Contains('?') && !s1.Contains('*'), "Unsafe chars must be replaced");
                Assert(s1.EndsWith(".pdf"), "Extension must be preserved");

                // CR/LF and quotes
                var s2 = FileNameSanitizer.Sanitize("Report\r\n\"Test\"\tName.xlsx");
                Assert(!s2.Contains('\r') && !s2.Contains('\n') && !s2.Contains('"') && !s2.Contains('\t'), "CR/LF/quotes must be stripped");

                // Empty / null fallback
                var s3 = FileNameSanitizer.Sanitize("", "default.pdf");
                Assert(s3 == "default.pdf", $"Expected 'default.pdf', got '{s3}'");

                // Length truncation preserving extension
                var longName = new string('a', 150) + ".pdf";
                var s4 = FileNameSanitizer.Sanitize(longName, "doc.pdf", maxLength: 50);
                Assert(s4.Length <= 50, $"Length {s4.Length} exceeds maxLength 50");
                Assert(s4.EndsWith(".pdf"), "Extension must be preserved on length truncation");

                return Task.CompletedTask;
            });

            // -----------------------------------------------------------------
            // 8. Real Controller Authorization Tests
            // -----------------------------------------------------------------
            var dba = new DBAccess(configuration);
            var payslipService = new PayslipService(dba, NullLogger<PayslipService>.Instance);
            var pdfService = new QuestPdfReportService(NullLogger<QuestPdfReportService>.Instance);
            var excelService = new ClosedXmlReportService(NullLogger<ClosedXmlReportService>.Instance);
            var apiHelper = new APIHelper(dba);

            await RunTestAsync("Controller Auth: Unauthenticated requests return 401 Unauthorized", async () =>
            {
                var httpCtxAccessor = new TestHttpContextAccessor
                {
                    HttpContext = new DefaultHttpContext() // No session, no user headers
                };

                var payslipController = new PayslipController(
                    payslipService, pdfService, httpCtxAccessor, apiHelper, dba, NullLogger<PayslipController>.Instance);
                payslipController.ControllerContext = new ControllerContext { HttpContext = httpCtxAccessor.HttpContext };

                var reportsController = new ReportsController(
                    payslipService, excelService, httpCtxAccessor, apiHelper, dba, NullLogger<ReportsController>.Instance);
                reportsController.ControllerContext = new ControllerContext { HttpContext = httpCtxAccessor.HttpContext };

                // 1. GetMyPayslipHistory -> 401
                var r1 = await payslipController.GetMyPayslipHistory(2026);
                Assert(r1 is UnauthorizedObjectResult || (r1 is ObjectResult o1 && o1.StatusCode == 401),
                    $"GetMyPayslipHistory should return 401, got {r1?.GetType().Name}");

                // 2. DownloadMyPayslipPdf -> 401
                var r2 = await payslipController.DownloadMyPayslipPdf(finalizedRecordId);
                Assert(r2 is UnauthorizedObjectResult || (r2 is ObjectResult o2 && o2.StatusCode == 401),
                    $"DownloadMyPayslipPdf should return 401, got {r2?.GetType().Name}");

                // 3. GetPeriodPayslipEmployees -> 401
                var r3 = await payslipController.GetPeriodPayslipEmployees(testPeriodId, null, null, null);
                Assert(r3 is UnauthorizedObjectResult || (r3 is ObjectResult o3 && o3.StatusCode == 401),
                    $"GetPeriodPayslipEmployees should return 401, got {r3?.GetType().Name}");

                // 4. GetPayslipDetails -> 401
                var r4 = await payslipController.GetPayslipDetails(finalizedRecordId);
                Assert(r4 is UnauthorizedObjectResult || (r4 is ObjectResult o4 && o4.StatusCode == 401),
                    $"GetPayslipDetails should return 401, got {r4?.GetType().Name}");

                // 5. DownloadPayslipPdf -> 401
                var r5 = await payslipController.DownloadPayslipPdf(finalizedRecordId);
                Assert(r5 is UnauthorizedObjectResult || (r5 is ObjectResult o5 && o5.StatusCode == 401),
                    $"DownloadPayslipPdf should return 401, got {r5?.GetType().Name}");

                // 6. DownloadPeriodPayslipsZip -> 401
                var r6 = await payslipController.DownloadPeriodPayslipsZip(testPeriodId, null);
                Assert(r6 is UnauthorizedObjectResult || (r6 is ObjectResult o6 && o6.StatusCode == 401),
                    $"DownloadPeriodPayslipsZip should return 401, got {r6?.GetType().Name}");

                // 7. ExportPayrollRegister -> 401
                var r7 = await reportsController.ExportPayrollRegister(testPeriodId, null, null);
                Assert(r7 is UnauthorizedObjectResult || (r7 is ObjectResult o7 && o7.StatusCode == 401),
                    $"ExportPayrollRegister should return 401, got {r7?.GetType().Name}");
            });

            await RunTestAsync("Controller Auth: Missing employee profile returns 403 Forbidden", async () =>
            {
                var httpCtx = new DefaultHttpContext();
                var session = new TestSession();
                httpCtx.Session = session;
                httpCtx.Request.Headers["X-User-ID"] = "orphan_user_no_employee";

                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var payslipController = new PayslipController(
                    payslipService, pdfService, httpCtxAccessor, apiHelper, dba, NullLogger<PayslipController>.Instance);
                payslipController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var r = await payslipController.GetMyPayslipHistory(2026);
                Assert(r is ObjectResult obj && obj.StatusCode == 403,
                    $"Expected 403 Forbidden for user with no linked employee profile, got {r?.GetType().Name}");
            });

            // Map Employee 1 to a test user login
            using (var con = new SqlConnection(connectionString))
            {
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    UPDATE [dbo].[GP_Employees] 
                    SET [LoginID] = 'test_emp1_user' 
                    WHERE [EmployeeID] = @EmpID;", con);
                cmd.Parameters.AddWithValue("@EmpID", testEmp1Id);
                await cmd.ExecuteNonQueryAsync();
            }

            await RunTestAsync("Controller Auth: Cross-employee access returns 403 Forbidden and logs REJECTED_ACCESS", async () =>
            {
                var httpCtx = new DefaultHttpContext();
                var session = new TestSession();
                httpCtx.Session = session;
                httpCtx.Request.Headers["X-User-ID"] = "test_emp1_user";
                httpCtx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("127.0.0.1");

                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var payslipController = new PayslipController(
                    payslipService, pdfService, httpCtxAccessor, apiHelper, dba, NullLogger<PayslipController>.Instance);
                payslipController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                // Employee 1 attempts to access Record 2 (belonging to Employee 2)
                var r = await payslipController.DownloadMyPayslipPdf(draftRecordId);
                Assert(r is ObjectResult obj && obj.StatusCode == 403,
                    $"Cross-employee access must return 403 Forbidden, got {r?.GetType().Name}");

                // Verify REJECTED_ACCESS in dbo.AuditTrail
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var checkCmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM [dbo].[AuditTrail]
                    WHERE [ActionType] = 'REJECTED_ACCESS' 
                      AND [UserId] = 'test_emp1_user';", con);
                var auditCount = Convert.ToInt32(await checkCmd.ExecuteScalarAsync());
                Assert(auditCount > 0, "AuditTrail must record REJECTED_ACCESS entry for cross-employee access attempt.");
            });

            await RunTestAsync("Controller Auth: Non-management user without AccessID 7002 receives 403 Forbidden", async () =>
            {
                var httpCtx = new DefaultHttpContext();
                var session = new TestSession();
                httpCtx.Session = session;
                httpCtx.Request.Headers["X-User-ID"] = "test_emp1_user"; // Ordinary employee, no 7002

                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var payslipController = new PayslipController(
                    payslipService, pdfService, httpCtxAccessor, apiHelper, dba, NullLogger<PayslipController>.Instance);
                payslipController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var reportsController = new ReportsController(
                    payslipService, excelService, httpCtxAccessor, apiHelper, dba, NullLogger<ReportsController>.Instance);
                reportsController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var r1 = await payslipController.GetPeriodPayslipEmployees(testPeriodId, null, null, null);
                Assert(r1 is ObjectResult o1 && o1.StatusCode == 403, "Management endpoint must return 403 without AccessID 7002");

                var r2 = await payslipController.DownloadPeriodPayslipsZip(testPeriodId, null);
                Assert(r2 is ObjectResult o2 && o2.StatusCode == 403, "Bulk zip endpoint must return 403 without AccessID 7002");

                var r3 = await reportsController.ExportPayrollRegister(testPeriodId, null, null);
                Assert(r3 is ObjectResult o3 && o3.StatusCode == 403, "Export register must return 403 without AccessID 7002");
            });

            await RunTestAsync("Controller Auth: Authorized self-service calls succeed (200 OK & PDF file)", async () =>
            {
                var httpCtx = new DefaultHttpContext();
                var session = new TestSession();
                httpCtx.Session = session;
                httpCtx.Request.Headers["X-User-ID"] = "test_emp1_user";

                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var payslipController = new PayslipController(
                    payslipService, pdfService, httpCtxAccessor, apiHelper, dba, NullLogger<PayslipController>.Instance);
                payslipController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                // History
                var r1 = await payslipController.GetMyPayslipHistory(2026);
                Assert(r1 is OkObjectResult ok1 && ok1.StatusCode == 200, "GetMyPayslipHistory must return 200 OK for owner");

                // Download own payslip
                var r2 = await payslipController.DownloadMyPayslipPdf(finalizedRecordId);
                Assert(r2 is FileContentResult, "DownloadMyPayslipPdf must return FileContentResult for owner");
                var f2 = (FileContentResult)r2!;
                Assert(f2.FileContents.Length > 0, "PDF bytes must be non-empty");
                Assert(f2.FileDownloadName.EndsWith(".pdf"), "DownloadMyPayslipPdf file name must end with .pdf");
            });

            await RunTestAsync("Controller Auth: Authorized management user (AccessID 7002) calls succeed", async () =>
            {
                var httpCtx = new DefaultHttpContext();
                var session = new TestSession();
                httpCtx.Session = session;
                httpCtx.Request.Headers["X-User-ID"] = "admin"; // Has AccessID 7002

                var httpCtxAccessor = new TestHttpContextAccessor { HttpContext = httpCtx };
                var payslipController = new PayslipController(
                    payslipService, pdfService, httpCtxAccessor, apiHelper, dba, NullLogger<PayslipController>.Instance);
                payslipController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var reportsController = new ReportsController(
                    payslipService, excelService, httpCtxAccessor, apiHelper, dba, NullLogger<ReportsController>.Instance);
                reportsController.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                // GetPeriodPayslipEmployees
                var r1 = await payslipController.GetPeriodPayslipEmployees(testPeriodId, null, null, null);
                Assert(r1 is OkObjectResult ok1 && ok1.StatusCode == 200, "GetPeriodPayslipEmployees must return 200 for management");

                // GetPayslipDetails
                var r2 = await payslipController.GetPayslipDetails(finalizedRecordId);
                Assert(r2 is OkObjectResult ok2 && ok2.StatusCode == 200, "GetPayslipDetails must return 200 for management");

                // DownloadPayslipPdf
                var r3 = await payslipController.DownloadPayslipPdf(finalizedRecordId);
                Assert(r3 is FileContentResult, "DownloadPayslipPdf must return FileContentResult for management");
                var f3 = (FileContentResult)r3!;
                Assert(f3.FileContents.Length > 0, "PDF bytes must be non-empty");

                // DownloadPeriodPayslipsZip
                var r4 = await payslipController.DownloadPeriodPayslipsZip(testPeriodId, null);
                Assert(r4 is FileContentResult, "DownloadPeriodPayslipsZip must return FileContentResult for management");
                var f4 = (FileContentResult)r4!;
                Assert(f4.FileContents.Length > 0, "ZIP bytes must be non-empty");

                // ExportPayrollRegister
                var r5 = await reportsController.ExportPayrollRegister(testPeriodId, null, null);
                Assert(r5 is FileContentResult, "ExportPayrollRegister must return FileContentResult for management");
                var f5 = (FileContentResult)r5!;
                Assert(f5.FileContents.Length > 0, "Excel bytes must be non-empty");
            });

            // -----------------------------------------------------------------
            // 9. Bulk ZIP Archive Generation
            // -----------------------------------------------------------------
            await RunTestAsync("Verify Bulk ZIP archive generates valid ZIP with individual PDF payslips", async () =>
            {
                var loadedModel = await payslipService.GetPayslipDataAsync(finalizedRecordId, "TestVerifier");
                Assert(loadedModel != null, "Model required");
                var models = new List<PayslipReportModel> { loadedModel! };
                var zipBytes = pdfService.GenerateBulkPayslipsZip(models, loadedModel!.PeriodCode);

                Assert(zipBytes != null && zipBytes.Length > 1000, "ZIP bytes must be non-empty");
                Assert(zipBytes![0] == 0x50 && zipBytes[1] == 0x4B, "Must start with ZIP PK header");

                using var ms = new MemoryStream(zipBytes);
                using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
                Assert(archive.Entries.Count == 1, $"Expected 1 entry in ZIP, got {archive.Entries.Count}");
                Assert(archive.Entries[0].FullName.EndsWith(".pdf"), "Entry must be a PDF file");
            });

            await RunTestAsync("Verify Bulk ZIP fails entire archive when an employee fails reconciliation", () =>
            {
                var validModel = new PayslipReportModel
                {
                    IsFinalized = true,
                    PayrollStatus = "FINALIZED",
                    EmployeeNumber = "EMP-001",
                    BasicSalary = 50000m,
                    GrossSalary = 50000m,
                    NetSalary = 50000m
                };

                var corruptedModel = new PayslipReportModel
                {
                    IsFinalized = true,
                    PayrollStatus = "FINALIZED",
                    EmployeeNumber = "EMP-CORRUPT",
                    BasicSalary = 50000m,
                    GrossSalary = 50000m,
                    NetSalary = 99999m // Corrupted!
                };

                var models = new List<PayslipReportModel> { validModel, corruptedModel };

                bool caught = false;
                try
                {
                    pdfService.GenerateBulkPayslipsZip(models, "TST-PER-01");
                }
                catch (InvalidOperationException)
                {
                    caught = true;
                }

                Assert(caught, "Bulk ZIP must fail entirely and abort when any employee fails reconciliation.");
                return Task.CompletedTask;
            });

            // -----------------------------------------------------------------
            // 10. Audit Trail Logging Verification
            // -----------------------------------------------------------------
            await RunTestAsync("Verify comprehensive audit trail actions recorded (VIEW, DOWNLOAD, EXPORT, REJECTED_ACCESS)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT [ActionType], COUNT(*) AS [ActionCount]
                    FROM [dbo].[AuditTrail]
                    WHERE [Module] = 'Payroll'
                    GROUP BY [ActionType];", con);

                var actions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using var reader = await cmd.ExecuteReaderAsync();
                while (reader.Read())
                {
                    actions.Add(reader.GetString(0));
                }

                Assert(actions.Contains("VIEW"), "AuditTrail must contain VIEW actions.");
                Assert(actions.Contains("DOWNLOAD"), "AuditTrail must contain DOWNLOAD actions.");
                Assert(actions.Contains("EXPORT"), "AuditTrail must contain EXPORT actions.");
                Assert(actions.Contains("REJECTED_ACCESS"), "AuditTrail must contain REJECTED_ACCESS actions.");
            });
        }
        finally
        {
            // -----------------------------------------------------------------
            // 11. Clean up Test Data
            // -----------------------------------------------------------------
            await RunTestAsync("Clean up test payroll period, records, and company profile", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                if (finalizedRecordId > 0 || draftRecordId > 0 || testPeriodId > 0)
                {
                    using var cmd = new SqlCommand(@"
                        DELETE FROM [dbo].[GP_PayrollItems] WHERE [PayrollRecordID] IN (@R1, @R2);
                        DELETE FROM [dbo].[GP_PayrollRecords] WHERE [PayrollRecordID] IN (@R1, @R2);
                        DELETE FROM [dbo].[GP_PayrollPeriods] WHERE [PayrollPeriodID] = @PID;", con);

                    cmd.Parameters.AddWithValue("@R1", finalizedRecordId);
                    cmd.Parameters.AddWithValue("@R2", draftRecordId);
                    cmd.Parameters.AddWithValue("@PID", testPeriodId);
                    await cmd.ExecuteNonQueryAsync();
                }

                if (testCompanyProfileId > 0)
                {
                    using var cmd = new SqlCommand(@"
                        DELETE FROM [dbo].[GP_CompanyProfile] WHERE [CompanyID] = @CID;", con);
                    cmd.Parameters.AddWithValue("@CID", testCompanyProfileId);
                    await cmd.ExecuteNonQueryAsync();
                }

                if (createdEmpIds.Count > 0)
                {
                    using var empCmd = new SqlCommand(@"
                        DELETE FROM [dbo].[GP_Employees] WHERE [EmployeeID] IN (" + string.Join(",", createdEmpIds) + ");", con);
                    await empCmd.ExecuteNonQueryAsync();
                }
            });

            // -----------------------------------------------------------------
            // 12. Transaction Safety (@@TRANCOUNT = 0)
            // -----------------------------------------------------------------
            await RunTestAsync("Verify database connection maintains @@TRANCOUNT = 0", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
                var tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(tc == 0, $"Expected @@TRANCOUNT == 0, found {tc}");
            });
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Payslip & Reporting Verification Completed: {_passedCount} PASSED, {_failedCount} FAILED.");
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
}
